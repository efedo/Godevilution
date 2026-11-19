using Devilution.Client.PresentationAssets;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Devilution.Client;

internal sealed record NativeMonsterPackObservation(string? CatalogPath, bool IsLoaded, string? PackId,
    bool IdentityMatched, string? Diagnostic, IReadOnlyList<string> LoadedAtlasPaths, IReadOnlyList<string> MissingAtlasPaths);

/** Resolves resource paths once; textures are validated/uploaded once, only for clips actually drawn. */
internal sealed class NativeMonsterAssets
{
    private readonly Dictionary<int, string> paths = [];
    private readonly Dictionary<int, Texture2D> textures = [];
    private readonly HashSet<int> failed = [];
    private string? catalogPath;
    private string? diagnostic;
    private bool bound;
    private uint? boundLevel;
    public NativeMonsterCatalog? Catalog { get; private set; }
    public NativeMonsterAssets()
    {
        var configured = System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_MONSTER_PACK");
        if (string.IsNullOrWhiteSpace(configured)) { diagnostic = "Native monster pack is not configured."; return; }
        if (!PresentationAssetPath.TryNormalizeResourcePath(configured, out var path, out diagnostic)) return;
        catalogPath = path;
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null || file.GetLength() > NativeMonsterCatalog.MaximumDocumentCharacters) { diagnostic = "Native monster catalog is missing or exceeds its bound."; return; }
        if (!NativeMonsterCatalog.TryParse(file.GetAsText(), out var catalog, out var errors)) { diagnostic = string.Join(" ", errors); return; }
        foreach (var atlas in catalog!.Atlases) {
            if (!PresentationAssetPath.TryCombineResourcePath(path, atlas.Path, out var atlasPath, out diagnostic)) return;
            paths.Add(atlas.Id, atlasPath);
        }
        Catalog = catalog;
    }
    public bool Bind(string? hash, uint level)
    {
        if (boundLevel != level) {
            foreach (var texture in textures.Values) texture.Dispose();
            textures.Clear(); failed.Clear(); boundLevel = level;
        }
        bound = Catalog?.SupportsBinding(hash, level) == true;
        if (Catalog is not null) diagnostic = bound ? null : "Native monster pack is not bound to the admitted profile and level.";
        return bound;
    }
    public bool TryGetTexture(int atlasId, out Texture2D texture)
    {
        texture = null!;
        if (!bound || Catalog is null || !Catalog.TryGetAtlas(atlasId, out var atlas) || failed.Contains(atlasId)) return false;
        if (textures.TryGetValue(atlasId, out texture!)) return true;
        var path = paths[atlasId];
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null || file.GetLength() is <= 0 or > NativeMonsterCatalog.MaximumAtlasFileBytes) return Fail();
        var bytes = file.GetBuffer(checked((long)file.GetLength()));
        if (!NativeMonsterAtlasValidation.HasExpectedPng(bytes, atlas)) return Fail();
        using var image = new Image();
        if (image.LoadPngFromBuffer(bytes) != Error.Ok || image.GetWidth() != atlas.Width || image.GetHeight() != atlas.Height) return Fail();
        texture = NativeWorldAtlasTexture.Bind(ImageTexture.CreateFromImage(image), bytes);
        if (texture is null) return Fail();
        textures.Add(atlasId, texture); return true;

        bool Fail() { failed.Add(atlasId); diagnostic = $"Native monster atlas is missing, corrupt or cannot be uploaded: {path}"; return false; }
    }
    public NativeMonsterPackObservation ObservePack() => new(catalogPath, Catalog is not null, Catalog?.PackId, bound,
        diagnostic, textures.Keys.Select(id => paths[id]).ToArray(), failed.Select(id => paths[id]).ToArray());
}
