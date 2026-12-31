using Devilution.Client.PresentationAssets;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Devilution.Client;

/** Raw packs carry .gdignore: FileAccess reads them without duplicating PNGs in Godot's import cache. */
internal sealed class NativeSpriteAssets
{
    private readonly Dictionary<int, string> paths = [];
    private readonly Dictionary<int, Texture2D> textures = [];
    private readonly Dictionary<(int, int, int, int, int), AtlasTexture> regions = [];
    private readonly HashSet<int> failed = [];
    private readonly Dictionary<int, byte[]?> indices = [];
    private readonly Dictionary<(int, int, int, int, int, string), Texture2D?> translated = [];
    public NativeSpriteCatalog? Catalog { get; }
    public string? Hash { get; private set; }
    public uint Level { get; private set; }
    public string? Diagnostic { get; private set; }
    public NativeSpriteAssets(string environment, string kind)
    {
        var configured = System.Environment.GetEnvironmentVariable(environment);
        if (string.IsNullOrWhiteSpace(configured)) { Diagnostic = $"Native {kind} pack is not configured."; return; }
        if (!PresentationAssetPath.TryNormalizeResourcePath(configured, out var path, out var error)) { Diagnostic = error; return; }
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null || file.GetLength() > NativeSpriteCatalog.MaximumDocumentBytes) { Diagnostic = $"Native {kind} catalog is missing or too large."; return; }
        if (!NativeSpriteCatalog.TryParse(file.GetAsText(), kind, out var catalog, out error)) { Diagnostic = error; return; }
        foreach (var atlas in catalog!.Data.Atlases) {
            if (!PresentationAssetPath.TryCombineResourcePath(path, atlas.Path, out var resource, out error)) { Diagnostic = error; return; }
            paths.Add(atlas.Id, resource);
        }
        Catalog = catalog;
    }
    public void Bind(string? hash, uint level) { Hash = hash; Level = level; }
    public bool TryTexture(int id, out Texture2D texture)
    {
        texture = null!;
        if (Catalog?.SupportsBinding(Hash, Level) != true || failed.Contains(id) || !Catalog.TryGetAtlas(id, out var atlas)) return false;
        if (textures.TryGetValue(id, out texture!)) return true;
        var path = paths[id];
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null || file.GetLength() is <= 0 or > NativeSpriteCatalog.MaximumAtlasBytes) return Fail();
        var bytes = file.GetBuffer(checked((long)file.GetLength()));
        if (!NativeSpriteCatalog.ValidatePng(bytes, atlas)) return Fail();
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok || image.GetWidth() != atlas.Width || image.GetHeight() != atlas.Height) return Fail();
        texture = NativeWorldAtlasTexture.Bind(image, bytes); textures.Add(id, texture);
        return true;
        bool Fail() { failed.Add(id); Diagnostic = $"Native atlas is missing, corrupt or cannot be uploaded: {path}"; return false; }
    }
    public Texture2D? Icon(NativeSpriteFrame f)
    {
        var key = (f.AtlasId, f.X, f.Y, f.Width, f.Height);
        if (regions.TryGetValue(key, out var result)) return result;
        if (!TryTexture(f.AtlasId, out var texture)) return null;
        result = new AtlasTexture { Atlas = texture, Region = new Rect2(f.X, f.Y, f.Width, f.Height) };
        regions.Add(key, result); return result;
    }

    /**
     * The icon redrawn through a translation table and palette (NativeItemTint), cached per palette; null when the
     * atlas carries no palette indices.
     */
    public Texture2D? TranslatedIcon(NativeSpriteFrame f, string paletteId, ReadOnlySpan<byte> translation, ReadOnlySpan<byte> rgb)
    {
        var key = (f.AtlasId, f.X, f.Y, f.Width, f.Height, paletteId);
        if (translated.TryGetValue(key, out var cached)) return cached;
        Texture2D? result = null;
        if (TryTexture(f.AtlasId, out var texture) && AtlasIndices(f.AtlasId) is { } atlasIndices
            && NativeWorldAtlasTexture.Opacity(texture) is { } opacity && translation.Length == 256 && rgb.Length >= 768) {
            var pixels = NativeItemTint.Translate(atlasIndices, texture.GetWidth(), opacity.IsOpaque, f.X, f.Y, f.Width, f.Height,
                translation, rgb);
            result = ImageTexture.CreateFromImage(Image.CreateFromData(f.Width, f.Height, false, Image.Format.Rgba8, pixels));
        }
        translated.Add(key, result);
        return result;
    }

    /** The palette index of an icon pixel, null where it is transparent; null when the atlas carries no indices. */
    public Func<int, int, byte?>? IconIndices(NativeSpriteFrame f)
    {
        if (!TryTexture(f.AtlasId, out var texture) || AtlasIndices(f.AtlasId) is not { } atlasIndices
            || NativeWorldAtlasTexture.Opacity(texture) is not { } opacity) return null;
        var stride = texture.GetWidth();
        return (x, y) => opacity.IsOpaque(f.X + x, f.Y + y) ? atlasIndices[(f.Y + y) * stride + f.X + x] : null;
    }

    // Decoded on the first tinted icon of an atlas only, so atlases never drawn tinted keep no index copy.
    private byte[]? AtlasIndices(int id)
    {
        if (indices.TryGetValue(id, out var cached)) return cached;
        byte[]? result = null;
        if (Catalog?.TryGetAtlas(id, out var atlas) == true) {
            using var file = FileAccess.Open(paths[id], FileAccess.ModeFlags.Read);
            if (file is not null && file.GetLength() is > 0 and <= NativeSpriteCatalog.MaximumAtlasBytes)
                result = NativeWorldAtlasIndices.Decode(file.GetBuffer(checked((long)file.GetLength())), atlas.Width, atlas.Height);
        }
        indices[id] = result;
        return result;
    }
}
