using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

public readonly record struct NativeWaveFormat(int SampleRate, int Channels, int BitsPerSample, int Frames)
{
    internal int FrameBytes => Channels * (BitsPerSample / 8);
    internal bool IsValid => SampleRate is >= 8000 and <= 192000 && Channels is 1 or 2
        && BitsPerSample is 8 or 16 && Frames > 0;
    [JsonIgnore]
    public double DurationSeconds => (double)Frames / SampleRate;
}

/** The archive uses integer PCM. Preserve its sample rate and signedness through import. */
public sealed class NativeWaveReader : IDisposable
{
    public const int MaximumFileBytes = 64 * 1024 * 1024;
    public const int MaximumResidentBytes = 4 * 1024 * 1024;
    private const int BufferBytes = 4096;

    private readonly Stream stream;
    private readonly long dataOffset;
    private byte[]? buffer;
    public NativeWaveFormat Format { get; }

    private NativeWaveReader(Stream stream, NativeWaveFormat format, long dataOffset)
    {
        this.stream = stream;
        this.dataOffset = dataOffset;
        Format = format;
    }
    public int Position => (int)((stream.Position - dataOffset) / Format.FrameBytes);
    public bool AtEnd => Position >= Format.Frames;

    internal void SeekFrame(int frame)
        => stream.Position = dataOffset + (long)Math.Clamp(frame, 0, Format.Frames) * Format.FrameBytes;

    public static NativeWaveReader Open(Stream input)
    {
        try {
            var (format, offset) = ReadHeader(input);
            input.Position = offset;
            return new NativeWaveReader(input, format, offset);
        } catch {
            input.Dispose();
            throw;
        }
    }

    /** Reads just the RIFF chunks' headers and format data. No PCM is decoded until requested. */
    public static (NativeWaveFormat Format, long DataOffset) ReadHeader(Stream input)
    {
        if (!input.CanRead || !input.CanSeek || input.Length is < 44 or > MaximumFileBytes)
            throw new InvalidDataException("Invalid native WAV size or input stream.");
        input.Position = 0;
        Span<byte> header = stackalloc byte[12];
        input.ReadExactly(header);
        var riffEnd = 8L + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..].SequenceEqual("WAVE"u8)
            || riffEnd < 44 || riffEnd > input.Length || input.Length - riffEnd > 1)
            throw new InvalidDataException("Invalid RIFF/WAVE header or length.");

        NativeWaveFormat format = default;
        Span<byte> chunk = stackalloc byte[8];
        Span<byte> pcm = stackalloc byte[16];
        for (var count = 0; input.Position < riffEnd; count++) {
            if (count >= 256 || riffEnd - input.Position < chunk.Length)
                throw new InvalidDataException("Invalid WAV chunk table.");
            input.ReadExactly(chunk);
            var length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var end = input.Position + length;
            if (end > riffEnd) throw new InvalidDataException("WAV chunk exceeds the RIFF length.");
            if (chunk[..4].SequenceEqual("fmt "u8)) {
                if (format.FrameBytes != 0 || length < pcm.Length)
                    throw new InvalidDataException("WAV must have a single PCM format chunk.");
                input.ReadExactly(pcm);
                format = new NativeWaveFormat(BinaryPrimitives.ReadInt32LittleEndian(pcm[4..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(pcm[2..]), BinaryPrimitives.ReadUInt16LittleEndian(pcm[14..]), 1);
                if (BinaryPrimitives.ReadUInt16LittleEndian(pcm) != 1 || !format.IsValid
                    || BinaryPrimitives.ReadUInt16LittleEndian(pcm[12..]) != format.FrameBytes
                    || BinaryPrimitives.ReadUInt32LittleEndian(pcm[8..]) != format.SampleRate * format.FrameBytes)
                    throw new InvalidDataException("Expected mono or stereo 8-bit or 16-bit PCM WAV.");
            } else if (chunk[..4].SequenceEqual("data"u8)) {
                if (!format.IsValid || length == 0 || length % format.FrameBytes != 0)
                    throw new InvalidDataException("WAV data must follow the format chunk and contain whole PCM frames.");
                // Sequential WAV playback stops at the end of PCM. Some retail LIST tags after
                // odd-sized PCM omit the alignment byte; they need not be parsed to play the clip.
                return (format with { Frames = (int)(length / format.FrameBytes) }, input.Position);
            }
            input.Position = end == riffEnd ? end : end + (length & 1);
        }
        throw new InvalidDataException("WAV has no PCM data chunk.");
    }

    /** Decodes one bounded block at a time. Looping seeks back to the data chunk, including within a block. */
    public int ReadFrames(Span<Vector2> output, bool loop)
    {
        var written = 0;
        var frameBytes = Format.FrameBytes;
        buffer ??= new byte[BufferBytes];
        while (written < output.Length) {
            if (AtEnd) {
                if (!loop) break;
                stream.Position = dataOffset;
            }
            var remaining = Format.Frames - (stream.Position - dataOffset) / frameBytes;
            var count = (int)Math.Min(remaining, Math.Min(output.Length - written, buffer.Length / frameBytes));
            stream.ReadExactly(buffer.AsSpan(0, count * frameBytes));
            for (var i = 0; i < count; i++)
                output[written + i] = ReadFrame(buffer.AsSpan(i * frameBytes), Format);
            written += count;
        }
        return written;
    }

    internal NativeWaveSample ReadSample()
    {
        var bytes = checked(Format.Frames * Format.FrameBytes);
        if (bytes > MaximumResidentBytes)
            throw new InvalidDataException("Native audio sample exceeds the resident clip bound.");
        stream.Position = dataOffset;
        var pcm = new byte[bytes];
        stream.ReadExactly(pcm);
        return new NativeWaveSample(Format, pcm);
    }

    internal static Vector2 ReadFrame(ReadOnlySpan<byte> pcm, NativeWaveFormat format)
    {
        var left = ReadChannel(pcm, format.BitsPerSample);
        var right = format.Channels == 1 ? left : ReadChannel(pcm[(format.FrameBytes / 2)..], format.BitsPerSample);
        return new Vector2(left, right);
    }

    private static float ReadChannel(ReadOnlySpan<byte> pcm, int bits)
        => bits == 8 ? (pcm[0] - 128) / 128f : BinaryPrimitives.ReadInt16LittleEndian(pcm) / 32768f;

    public void Dispose() => stream.Dispose();
}

internal sealed record NativeWaveSample(NativeWaveFormat Format, byte[] Pcm)
{
    public Vector2 Frame(int index) => NativeWaveReader.ReadFrame(Pcm.AsSpan(index * Format.FrameBytes), Format);
}
