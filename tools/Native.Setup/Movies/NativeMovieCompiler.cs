using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

/** Convert the archive privately while the enclosing setup generation has its build lease. */
internal static class NativeMovieCompiler
{
    public static NativeMovieCatalogData Build(string directory, NativeArchiveSource source)
        => Build(directory, id => source.ReadBounded("gendata/" + NativeMovieCatalogFormat.Stem(id) + ".smk",
            SmackerDecoder.MaximumSourceBytes, "Native movie"));

    internal static NativeMovieCatalogData Build(string directory, Func<NativeMovie, byte[]> read)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, ".gdignore"), []);
        var movies = new List<NativeMovieEntry>();
        foreach (var id in NativeMovieCatalogFormat.Inventory) {
            var stem = Path.Combine(directory, NativeMovieCatalogFormat.Stem(id));
            try {
                movies.Add(WriteMovie(id, stem, new SmackerDecoder(read(id))));
            } catch (InvalidDataException error) {
                throw new InvalidDataException($"Cannot convert native movie {id}: {error.Message}", error);
            }
        }
        var data = new NativeMovieCatalogData(NativeMovieCatalogFormat.SchemaVersion, "", movies);
        data = data with { PackId = NativeMovieCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeMovieCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeMovieCatalogFormat.Json));
        return data;
    }

    private static NativeMovieEntry WriteMovie(NativeMovie id, string stem, SmackerDecoder decoder)
    {
        using var video = File.Create(stem + ".nvm");
        using var frames = new BinaryWriter(video, Encoding.UTF8, leaveOpen: true);
        using var compressed = new MemoryStream();
        using var wave = decoder.Audio.Channels == 0 ? null : File.Create(stem + ".wav");
        if (wave is not null) wave.Position = 44;
        var format = decoder.Video;
        frames.Write(NativeMovieCatalogFormat.Magic);
        frames.Write(format.Width);
        frames.Write(format.Height);
        frames.Write(format.Frames);
        frames.Write(format.FrameTime);
        while (decoder.Advance()) {
            compressed.Position = 0;
            compressed.SetLength(0);
            using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) {
                zlib.Write(decoder.Palette);
                zlib.Write(decoder.Pixels);
            }
            frames.Write((int)compressed.Length);
            compressed.WriteTo(video);
            if (video.Length > NativeMovieCatalogFormat.MaximumVideoBytes)
                throw new InvalidDataException("Movie exceeds the private video size bound.");
            if (!decoder.AudioPacket.IsEmpty)
                wave!.Write(decoder.AudioPacket);
            if (wave?.Length > NativeWaveReader.MaximumFileBytes)
                throw new InvalidDataException("Movie exceeds the private PCM size bound.");
        }

        NativeMovieFile? audio = null;
        if (wave is not null && wave.Length > 44) {
            WriteWaveHeader(wave, decoder.Audio);
            audio = NativeMovieFile.Measure(wave);
        } else if (wave is not null) {
            wave.Dispose();
            File.Delete(stem + ".wav");
        }
        return new(id, format, NativeMovieFile.Measure(video), audio);
    }

    private static void WriteWaveHeader(Stream wave, NativeWaveFormat audio)
    {
        var dataLength = checked((int)wave.Length - 44);
        var frameBytes = audio.Channels * audio.BitsPerSample / 8;
        wave.Position = 0;
        using var writer = new BinaryWriter(wave, Encoding.ASCII, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(dataLength + 36);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)audio.Channels);
        writer.Write(audio.SampleRate);
        writer.Write(audio.SampleRate * frameBytes);
        writer.Write((short)frameBytes);
        writer.Write((short)audio.BitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataLength);
    }
}
