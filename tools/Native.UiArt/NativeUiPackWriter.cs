using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeTownerArt;
using Godevilution.Tools.Archive;
using static Devilution.Client.PresentationAssets.NativeUiCatalogFormat;

namespace Devilution.Tools.NativeUiArt;

/** Writes and verifies a complete private pack in a sibling staging directory before publishing it. */
internal sealed class NativeUiPackWriter : IDisposable
{
    private readonly NativeUiImportOptions options;
    private readonly string output;
    private readonly string staging;
    private readonly SortedDictionary<string, NativeSpriteSource> sources = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, NativeUiPalette> palettes = new(StringComparer.Ordinal);
    private readonly List<NativeUiTranslation> translations = [];
    private readonly List<NativeUiSheet> sheets = [];
    private long totalPixels;

    public NativeUiPackWriter(NativeUiImportOptions options)
    {
        this.options = options;
        output = Path.GetFullPath(options.OutputDirectory);
        var parent = Path.GetDirectoryName(output) ?? throw new ArgumentException("Native UI output needs a parent directory.");
        if (File.Exists(output) || Directory.Exists(output))
            throw new IOException($"Native UI output already exists: {output}");
        staging = Path.Combine(parent, $".{Path.GetFileName(output)}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(staging, "atlases"));
        File.WriteAllText(Path.Combine(staging, ".gdignore"), string.Empty);
    }

    // This same-named file has different widths in the base and expansion archives.
    public bool HasExpansionFile(string path) => options.Expansion?.Archive.Contains(NativeArchiveSource.ToArchiveName(path)) == true;

    public bool Exists(string path, bool expansion = false)
        => File.Exists(LocalPath(path)) || Source(path, expansion) is not null;

    public (string Id, byte[] Bytes) Read(string path, bool expansion = false)
    {
        var id = expansion ? $"hellfire/{path}" : path;
        var local = LocalPath(path);
        var archive = Source(path, expansion);
        var userFile = File.Exists(local) && (!expansion || archive is null);
        var length = userFile ? new FileInfo(local).Length : archive?.Length(path) ?? 0;
        if (length is < 1 or > NativeTownerCelDecoder.MaximumInputBytes)
            throw new InvalidDataException($"Required native UI input '{id}' is missing, empty or too large.");
        var bytes = userFile ? File.ReadAllBytes(local) : archive!.Read(path);
        sources[id] = new(id, NativeSpriteCatalogFormat.Sha256(bytes));
        return (id, bytes);
    }

    public IEnumerable<string> LocalFonts() => LocalFonts(options.AssetsDirectory);

    internal static IEnumerable<string> LocalFonts(string assetsDirectory)
    {
        var directory = Path.Combine(assetsDirectory, "fonts");
        if (!Directory.Exists(directory)) yield break;
        foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            if (Path.GetExtension(path) is ".clx" or ".pcx")
                yield return Path.GetRelativePath(assetsDirectory, path).Replace('\\', '/');
    }

    private string LocalPath(string path) => Path.Combine(options.AssetsDirectory, NativeArchiveSource.ToArchiveName(path).Replace('\\', '/'));
    private NativeArchiveSource? Source(string path, bool expansion)
    {
        var source = expansion ? options.Expansion : options.Archive;
        return source?.Exists(path) == true ? source : null;
    }

    public string Palette(string path, bool expansion = false)
    {
        var input = Read(path, expansion);
        Palette(input.Id, input.Bytes);
        return input.Id;
    }

    public bool HasPalette(string id) => palettes.ContainsKey(id);

    public void Palette(string id, byte[] rgb)
    {
        if (rgb.Length != 768) throw new InvalidDataException($"Palette '{id}' must contain 256 RGB triples.");
        palettes.Add(id, new(id, rgb));
    }

    public void Translation(string path)
    {
        var input = Read(path);
        if (input.Bytes.Length != 256) throw new InvalidDataException($"Font translation '{path}' must contain 256 entries.");
        translations.Add(new(input.Id, input.Bytes));
    }

    public static T Decode<T>(string path, Func<T> decode)
    {
        try {
            return decode();
        } catch (InvalidDataException exception) {
            throw new InvalidDataException($"Native UI source '{path}': {exception.Message}", exception);
        }
    }

    public void Sheet(string id, string source, string palette, bool activePalette, Func<IReadOnlyList<NativeTownerCelFrame>> decode)
    {
        var frames = Decode(source, decode);
        var cellWidth = Math.Max(1, frames.Max(frame => frame.Width));
        var cellHeight = Math.Max(1, frames.Max(frame => frame.Height));
        var columns = Math.Min(frames.Count, Math.Min(16, MaximumDimension / cellWidth));
        var width = columns * cellWidth;
        var height = ((frames.Count + columns - 1) / columns) * cellHeight;
        var pixels = (long)width * height;
        totalPixels += pixels;
        if (height > MaximumDimension || pixels > MaximumAtlasPixels || totalPixels > MaximumPackPixels)
            throw new InvalidDataException($"Native UI sheet '{id}' exceeds its atlas bounds.");
        var indices = new byte[(int)pixels * 2];
        var regions = new NativeUiFrame[frames.Count];
        for (var i = 0; i < frames.Count; i++) {
            var frame = frames[i];
            var x = i % columns * cellWidth;
            var y = i / columns * cellHeight;
            regions[i] = new(x, y, frame.Width, frame.Height);
            for (var line = 0; line < frame.Height; line++) {
                for (var column = 0; column < frame.Width; column++) {
                    var from = line * frame.Width + column;
                    var to = ((y + line) * width + x + column) * 2;
                    indices[to] = frame.Indices[from];
                    indices[to + 1] = frame.Opacity[from];
                }
            }
        }

        using var encoded = new MemoryStream();
        using (var zlib = new ZLibStream(encoded, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(indices);
        var bytes = encoded.ToArray();
        var path = string.Create(CultureInfo.InvariantCulture, $"atlases/{sheets.Count:D3}.idx");
        File.WriteAllBytes(Path.Combine(staging, path), bytes);
        sheets.Add(new(id, source, palette, activePalette,
            new(path, width, height, bytes.Length, NativeSpriteCatalogFormat.Sha256(bytes)), regions));
    }

    public NativeUiImportResult Publish(IReadOnlyList<NativeUiFontMetrics> fonts, IReadOnlyList<NativeUiAutomapData> maps,
        NativeUiHudLabels labels)
    {
        var data = new NativeUiCatalogData(SchemaVersion, string.Empty, sources.Values.ToArray(),
            palettes.Values.ToArray(), translations, sheets, fonts, maps, labels);
        data = data with { PackId = PackId(data) };
        File.WriteAllBytes(Path.Combine(staging, FileName), JsonSerializer.SerializeToUtf8Bytes(data, Json));
        var pack = NativeUiPack.OpenDirectory(staging);
        NativeUiArtCompiler.ValidateInventory(pack.Catalog, options.AssetsDirectory);
        pack.Preflight();
        Directory.Move(staging, output);
        return new(output, data.PackId, sheets.Count, palettes.Count, sheets.Count(sheet => sheet.Id.StartsWith("fonts/", StringComparison.Ordinal)));
    }

    public void Dispose()
    {
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
    }
}
