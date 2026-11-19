using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

public enum NativeMovie { Logo, Diablo1, Fprst3, Diabvic1, Diabvic2, Diabvic3, Diabend, Loopdend }

public readonly record struct NativeMovieVideo(int Width, int Height, int Frames, int FrameTime)
{
    public const int MaximumFrames = 30000;
    [JsonIgnore] public int PixelCount => checked(Width * Height);
    [JsonIgnore] public double FrameSeconds => FrameTime / 100000.0;
    [JsonIgnore] public bool IsValid => Width is >= 4 and <= 1024 && Height is >= 4 and <= 1024
        && Frames is >= 1 and <= MaximumFrames && FrameTime is >= 100 and <= 100000;
}

public sealed record NativeMovieFile(long Bytes, string Sha256)
{
    internal static NativeMovieFile Measure(Stream file)
    {
        file.Position = 0;
        return new(file.Length, Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant());
    }
}

public sealed record NativeMovieEntry(NativeMovie Id, NativeMovieVideo Video, NativeMovieFile Frames, NativeMovieFile? Audio);
public sealed record NativeMovieCatalogData(int SchemaVersion, string PackId, IReadOnlyList<NativeMovieEntry> Movies);

public static class NativeMovieCatalogFormat
{
    public const int SchemaVersion = 1;
    public const string Folder = "native-movies";
    public const string FileName = "native-movie-catalog.json";
    public const int MaximumCatalogBytes = 32 * 1024;
    public const long MaximumVideoBytes = 512 * 1024 * 1024;
    internal static ReadOnlySpan<byte> Magic => "GDVM0001"u8;
    public static IReadOnlyList<NativeMovie> Inventory { get; } = Array.AsReadOnly(Enum.GetValues<NativeMovie>());
    public static JsonSerializerOptions Json { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 8,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<NativeMovie>(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static string Stem(NativeMovie movie) => movie.ToString().ToLowerInvariant();

    public static string PackId(NativeMovieCatalogData data) => "native-movies-" + Convert.ToHexString(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "" }, Json))).ToLowerInvariant();
}

/** Setup and playback share one private catalog for the complete vanilla movie inventory. */
public sealed class NativeMoviePack
{
    private readonly string directory;
    public NativeMovieCatalogData Data { get; }

    private NativeMoviePack(string directory, NativeMovieCatalogData data)
        => (this.directory, Data) = (directory, data);

    public static NativeMoviePack Open(string catalogPath)
    {
        var path = Path.GetFullPath(catalogPath);
        using var input = OpenFile(path);
        if (input.Length is < 1 or > NativeMovieCatalogFormat.MaximumCatalogBytes)
            throw new InvalidDataException("Native movie catalog exceeds its size bound.");
        NativeMovieCatalogData? data;
        try {
            data = JsonSerializer.Deserialize<NativeMovieCatalogData>(input, NativeMovieCatalogFormat.Json);
        } catch (JsonException error) {
            throw new InvalidDataException("Invalid native movie catalog JSON.", error);
        }
        var inventory = NativeMovieCatalogFormat.Inventory;
        if (data?.SchemaVersion != NativeMovieCatalogFormat.SchemaVersion || data.Movies?.Count != inventory.Count)
            throw new InvalidDataException("Native movie catalog is missing its complete inventory.");
        for (var i = 0; i < inventory.Count; i++) {
            var entry = data.Movies[i];
            if (entry is null || entry.Id != inventory[i] || !entry.Video.IsValid
                || !IsFile(entry.Frames, 29, NativeMovieCatalogFormat.MaximumVideoBytes)
                || entry.Audio is { } audio && !IsFile(audio, 45, NativeWaveReader.MaximumFileBytes))
                throw new InvalidDataException($"Invalid native movie entry for {inventory[i]}.");
        }
        if (data.PackId != NativeMovieCatalogFormat.PackId(data))
            throw new InvalidDataException("Native movie catalog identity does not match.");
        return new(Path.GetDirectoryName(path)!, data);
    }

    public void Preflight()
    {
        foreach (var entry in Data.Movies) {
            using var video = ReadFile(entry, entry.Frames, ".nvm");
            if (NativeMovieReader.ReadHeader(video) != entry.Video || NativeMovieFile.Measure(video) != entry.Frames)
                throw new InvalidDataException($"Native movie frames for {entry.Id} failed integrity validation.");
            if (entry.Audio is not { } audio) continue;
            using var wave = ReadFile(entry, audio, ".wav");
            NativeWaveReader.ReadHeader(wave);
            if (NativeMovieFile.Measure(wave) != audio)
                throw new InvalidDataException($"Native movie audio for {entry.Id} failed integrity validation.");
        }
    }

    public NativeMovieReader OpenVideo(NativeMovie id)
    {
        var entry = Entry(id);
        return new(ReadFile(entry, entry.Frames, ".nvm"), entry.Video);
    }

    public NativeWaveReader? OpenAudio(NativeMovie id)
    {
        var entry = Entry(id);
        return entry.Audio is { } audio ? NativeWaveReader.Open(ReadFile(entry, audio, ".wav")) : null;
    }

    private NativeMovieEntry Entry(NativeMovie id)
        => Enum.IsDefined(id) ? Data.Movies[(int)id] : throw new ArgumentOutOfRangeException(nameof(id));

    private FileStream ReadFile(NativeMovieEntry entry, NativeMovieFile expected, string extension)
    {
        var stream = OpenFile(Path.Combine(directory, NativeMovieCatalogFormat.Stem(entry.Id) + extension));
        if (stream.Length == expected.Bytes) return stream;
        stream.Dispose();
        throw new InvalidDataException($"Native movie asset for {entry.Id} has the wrong length.");
    }

    private static FileStream OpenFile(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

    private static bool IsFile(NativeMovieFile? file, long minimum, long maximum)
        => file is { Sha256.Length: 64 } && file.Bytes >= minimum && file.Bytes <= maximum
            && file.Sha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/** One independently compressed palette/index frame at a time. Seeking to the start also restarts a loop. */
public sealed class NativeMovieReader : IDisposable
{
    internal const int HeaderBytes = 24;
    private readonly Stream input;
    private readonly byte[] frame, compressed;
    public NativeMovieVideo Video { get; }
    public int Position { get; private set; }

    internal NativeMovieReader(Stream input, NativeMovieVideo expected)
    {
        try {
            Video = ReadHeader(input);
            if (Video != expected)
                throw new InvalidDataException("Native movie frame header disagrees with the catalog.");
            frame = new byte[768 + Video.PixelCount];
            compressed = new byte[frame.Length + 64 * 1024];
            this.input = input;
        } catch {
            input.Dispose();
            throw;
        }
    }

    public ReadOnlySpan<byte> Palette => frame.AsSpan(0, 768);
    public ReadOnlySpan<byte> Pixels => frame.AsSpan(768);

    public bool Advance()
    {
        if (Position == Video.Frames) return false;
        Span<byte> size = stackalloc byte[4];
        input.ReadExactly(size);
        var count = BinaryPrimitives.ReadInt32LittleEndian(size);
        if (count < 1 || count > compressed.Length || count > input.Length - input.Position)
            throw new InvalidDataException("Native movie frame exceeds its compressed size bound.");
        input.ReadExactly(compressed.AsSpan(0, count));
        using var frameStream = new MemoryStream(compressed, 0, count, writable: false);
        using var decoder = new ZLibStream(frameStream, CompressionMode.Decompress);
        decoder.ReadExactly(frame);
        if (decoder.ReadByte() != -1 || (++Position == Video.Frames && input.Position != input.Length))
            throw new InvalidDataException("Native movie contains excess frame data.");
        return true;
    }

    public void Rewind()
    {
        input.Position = HeaderBytes;
        Position = 0;
    }

    public void CopyRgb(Span<byte> rgb)
    {
        if (Position == 0 || rgb.Length != Video.PixelCount * 3)
            throw new ArgumentException("Expected an admitted movie frame and an RGB888 destination.", nameof(rgb));
        var pixels = Pixels;
        var palette = Palette;
        for (var i = 0; i < pixels.Length; i++)
            palette.Slice(pixels[i] * 3, 3).CopyTo(rgb.Slice(i * 3, 3));
    }

    internal static NativeMovieVideo ReadHeader(Stream input)
    {
        Span<byte> header = stackalloc byte[HeaderBytes];
        input.ReadExactly(header);
        var video = new NativeMovieVideo(BinaryPrimitives.ReadInt32LittleEndian(header[8..]),
            BinaryPrimitives.ReadInt32LittleEndian(header[12..]), BinaryPrimitives.ReadInt32LittleEndian(header[16..]),
            BinaryPrimitives.ReadInt32LittleEndian(header[20..]));
        if (!header[..8].SequenceEqual(NativeMovieCatalogFormat.Magic) || !video.IsValid)
            throw new InvalidDataException("Invalid native movie frame header.");
        return video;
    }

    public void Dispose() => input.Dispose();
}
