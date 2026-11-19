using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativePlayerArt;
using Godevilution.Tools.Archive;

namespace Devilution.Tools.NativeTownerArt;

/** Atomic raw-atlas publisher shared by item and missile importers. Every requested source is required. */
public sealed class NativeSpritePackWriter : IDisposable
{
    private readonly string sourceRoot, output, staging, kind;
    private readonly NativeArchiveSource? archive;
    private readonly IReadOnlyList<NativeSpriteBinding> bindings;
    private readonly SortedDictionary<string, NativeSpriteSource> sources = new(StringComparer.Ordinal);
    private readonly List<NativeSpriteAtlas> atlases = [];
    private readonly List<NativeSpriteClip> clips = [];
    private readonly List<NativeSpriteAlias> aliases = [];
    private readonly Dictionary<string, NativeSpriteAtlas> hashes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NativePlayerPalette> palettes = new(StringComparer.Ordinal);
    private long pixels;
    private static readonly NativePlayerPalette White = NativePlayerPalette.Parse(Enumerable.Repeat((byte)255, 768).ToArray(), "outline mask");
    public NativeSpritePackWriter(string sourceRoot, string output, string kind, IReadOnlyList<NativeSpriteBinding> bindings, NativeArchiveSource? archive)
    {
        this.sourceRoot = sourceRoot; this.output = Path.GetFullPath(output); this.kind = kind; this.bindings = bindings; this.archive = archive;
        if (File.Exists(this.output) || Directory.Exists(this.output)) throw new IOException("Sprite output already exists.");
        var parent = Path.GetDirectoryName(this.output)!; Directory.CreateDirectory(parent);
        staging = Path.Combine(parent, $".{Path.GetFileName(output)}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(staging, "sprites"));
        File.WriteAllText(Path.Combine(staging, ".gdignore"), "");
    }
    public byte[] Read(string path)
    {
        NativeArchiveSource.ToArchiveName(path);
        var file = Path.Combine(sourceRoot, path);
        if (!(archive?.Exists(path) ?? File.Exists(file))) throw new InvalidDataException($"Required {kind} art source is missing: {path}");
        var length = archive?.Length(path) ?? new FileInfo(file).Length;
        if (length is < 1 or > NativeTownerCelDecoder.MaximumInputBytes) throw new InvalidDataException($"Invalid {kind} input size: {path}");
        var bytes = archive?.Read(path) ?? File.ReadAllBytes(file); Track(path, bytes); return bytes;
    }
    public void Track(string path, ReadOnlySpan<byte> bytes) => sources[path] = new(path, NativeSpriteCatalogFormat.Sha256(bytes));
    public void Alias(string kind, int id, string targetKind, int targetId) => aliases.Add(new(kind, id, targetKind, targetId));
    public void Clip(string clipKind, int id, string location, IReadOnlyList<IReadOnlyList<NativeTownerCelFrame>> directions,
        int[] delays, bool icon = false, string blend = "opaque", int? anchorX = null, byte[]? translation = null, bool outline = false)
    {
        if (!palettes.TryGetValue(location, out var palette)) {
            var path = location switch { "town" => "levels/towndata/town.pal", "cathedral" => "levels/l1data/l1_1.pal", "caves" => "levels/l3data/l3_1.pal", "hell" => "levels/l4data/l4_1.pal", _ => "levels/l2data/l2_1.pal" };
            palettes.Add(location, palette = NativePlayerPalette.Parse(Read(path), path));
        }
        var regions = new List<NativeSpriteFrame>();
        for (var d = 0; d < directions.Count; d++) {
            var frames = directions[d]; var sheet = new NativeTownerCelSheet([frames]);
            var png = NativeTownerArtPng.EncodeAtlas(sheet, outline ? White : palette, translation); var hash = NativeSpriteCatalogFormat.Sha256(png.Png);
            if (!hashes.TryGetValue(hash, out var atlas)) {
                pixels += (long)png.Width * png.Height;
                if (pixels > 256L * 1024 * 1024 || atlases.Count >= 4096) throw new InvalidDataException("Sprite pack exceeds its pixel/count bound.");
                atlas = new(atlases.Count, $"sprites/{atlases.Count}.png", png.Width, png.Height, hash);
                File.WriteAllBytes(Path.Combine(staging, atlas.Path), png.Png); atlases.Add(atlas); hashes.Add(hash, atlas);
            }
            var cellWidth = png.Width / frames.Count;
            for (var f = 0; f < frames.Count; f++) {
                var raster = frames[f];
                regions.Add(new(d, f, atlas.Id, cellWidth * f, png.Height - raster.Height, raster.Width, raster.Height,
                    icon ? 0 : anchorX ?? -raster.Width / 2, icon ? 0 : (outline ? 2 : 1) - raster.Height));
            }
        }
        clips.Add(new(clipKind, id, location, delays, blend, regions));
    }
    public string Publish(string fileName)
    {
        var data = new NativeSpriteCatalogData(1, "", kind, bindings, sources.Values.ToArray(), atlases, clips, aliases);
        data = data with { PackId = NativeSpriteCatalogFormat.PackId(data) };
        var json = JsonSerializer.Serialize(data, NativeSpriteCatalogFormat.Json);
        if (!NativeSpriteCatalog.TryParse(json, kind, out _, out var error)) throw new InvalidDataException(error);
        File.WriteAllText(Path.Combine(staging, fileName), json);
        Directory.Move(staging, output); return data.PackId;
    }
    public void Dispose() { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
    public static IReadOnlyList<NativeSpriteBinding> Bindings(IReadOnlyList<string> profiles) => NativePlayerArtProfiles.LoadDirectories(profiles).LevelBindings
        .Select(b => new NativeSpriteBinding(b.ContentManifestHash, b.LevelId, b.Location)).ToArray();
}
