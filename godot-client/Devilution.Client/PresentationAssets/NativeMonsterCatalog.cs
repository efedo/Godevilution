using Devilution.Protocol;
using System.Collections.Frozen;
using System.Text.Json;

namespace Devilution.Client.PresentationAssets;

public readonly record struct NativeMonsterClipKey(int Type, int? Unique, string Location, int Graphic, bool Petrified = false);

public sealed class NativeMonsterClip
{
    private readonly NativeMonsterFrameRegion[] frames;
    internal NativeMonsterClip(NativeMonsterClipData data)
    {
        Key = new(data.NativeMonsterType, data.NativeUniqueType, data.Location, data.Graphic, data.Petrified);
        NativeWidth = data.NativeWidth; FrameCount = data.FrameCount; TicksPerFrame = data.TicksPerFrame; AtlasId = data.AtlasId;
        frames = data.Frames.ToArray();
    }
    public NativeMonsterClipKey Key { get; }
    public int NativeWidth { get; }
    public int FrameCount { get; }
    public int TicksPerFrame { get; }
    public int AtlasId { get; }
    public NativeMonsterFrameRegion Frame(int direction, int frame) => frames[direction * FrameCount + frame];
}

/** Bounded profile-bound atlas index; no archive or simulation dependency. */
public sealed class NativeMonsterCatalog
{
    public const int MaximumDocumentCharacters = 64 * 1024 * 1024;
    public const int MaximumAtlasFileBytes = 128 * 1024 * 1024;
    public const long MaximumAggregateAtlasPixels = 2L * 1024 * 1024 * 1024;
    private readonly FrozenDictionary<NativeMonsterClipKey, NativeMonsterClip> clips;
    private readonly FrozenDictionary<int, NativeMonsterAtlas> atlases;
    private readonly FrozenDictionary<(string Hash, uint Level), string> locations;
    private NativeMonsterCatalog(NativeMonsterCatalogData data)
    {
        PackId = data.PackId;
        clips = data.Clips.ToFrozenDictionary(c => new NativeMonsterClipKey(c.NativeMonsterType, c.NativeUniqueType, c.Location, c.Graphic, c.Petrified), c => new NativeMonsterClip(c));
        atlases = data.Atlases.ToFrozenDictionary(a => a.Id);
        locations = data.ProfileBindings.ToFrozenDictionary(b => (b.ContentManifestHash, b.LevelId), b => b.Location);
        Atlases = Array.AsReadOnly(data.Atlases.ToArray()); MissingAssets = Array.AsReadOnly(data.MissingAssets.ToArray());
    }
    public string PackId { get; }
    public IReadOnlyList<NativeMonsterAtlas> Atlases { get; }
    public IReadOnlyList<string> MissingAssets { get; }
    public bool SupportsBinding(string? contentHash, uint level) => contentHash is not null && locations.ContainsKey((contentHash, level));
    public bool TryGetLocation(string? contentHash, uint level, out string location)
    {
        if (contentHash is not null && locations.TryGetValue((contentHash, level), out location!)) return true;
        location = ""; return false;
    }
    public bool TryGetClip(uint type, int? unique, string location, int graphic, out NativeMonsterClip clip, bool petrified = false)
        {
        clip = null!;
        return type <= 137 && clips.TryGetValue(new((int)type, unique, location, graphic, petrified), out clip!);
    }
    public bool TryGetAtlas(int id, out NativeMonsterAtlas atlas) => atlases.TryGetValue(id, out atlas!);

    public static bool TryParse(string? json, out NativeMonsterCatalog? catalog, out IReadOnlyList<string> errors)
    {
        catalog = null;
        try {
            if (string.IsNullOrEmpty(json) || json.Length > MaximumDocumentCharacters) throw new InvalidDataException("Native monster catalog exceeds its document bound or is empty.");
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
            ValidateShape(document.RootElement);
            var data = JsonSerializer.Deserialize<NativeMonsterCatalogData>(json, NativeMonsterCatalogFormat.Json)
                ?? throw new InvalidDataException("Native monster catalog must be an object.");
            Validate(data);
            catalog = new(data); errors = []; return true;
        } catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException or OverflowException) {
            errors = [error.Message]; return false;
        }
    }

    private static void Validate(NativeMonsterCatalogData data)
    {
        if (data.SchemaVersion is not (1 or NativeMonsterCatalogFormat.SchemaVersion) || data.PackId != NativeMonsterCatalogFormat.PackId(data))
            throw new InvalidDataException("Native monster catalog schema/pack identity is invalid.");
        if (data.ProfileBindings is null || data.ProfileBindings.Count is < 1 or > 4096
            || data.Atlases is null || data.Atlases.Count > 2048 || data.Clips is null || data.Clips.Count > 4096
            || data.SourceHashes is null || data.SourceHashes.Count is < 2 or > 4096
            || data.MissingAssets is null || data.MissingAssets.Count > 4096)
            throw new InvalidDataException("Native monster catalog collections exceed their bounds.");
        var bindings = new HashSet<(string, uint)>();
        foreach (var binding in data.ProfileBindings) {
            if (binding is null || !NativeMonsterCatalogFormat.IsHash(binding.ContentManifestHash) || (binding.LevelId != 0 && !NativeDungeonArtScope.Contains(binding.LevelId))
                || binding.Location != NativeDungeonFamilies.Location(binding.LevelId)
                || !bindings.Add((binding.ContentManifestHash, binding.LevelId))) throw new InvalidDataException("Invalid or duplicate native monster profile binding.");
        }
        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in data.SourceHashes)
            if (source is null || !NativeMonsterCatalogFormat.IsPath(source.Path) || !NativeMonsterCatalogFormat.IsHash(source.Sha256)
                || !sources.Add(source.Path)) throw new InvalidDataException("Invalid or duplicate native monster source hash.");
        if (!sources.Contains("monsters/monstdat.tsv") || !sources.Contains("monsters/unique_monstdat.tsv")) throw new InvalidDataException("Native monster metadata source hashes are missing.");
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in data.MissingAssets)
            if (!NativeMonsterCatalogFormat.IsPath(path) || !missing.Add(path) || sources.Contains(path)) throw new InvalidDataException("Invalid/ambiguous native monster missing asset.");
        var atlases = new Dictionary<int, NativeMonsterAtlas>(); var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long pixels = 0;
        foreach (var atlas in data.Atlases) {
            if (atlas is null || atlas.Id < 0 || !NativeMonsterCatalogFormat.IsPath(atlas.Path) || !atlas.Path.EndsWith(".png", StringComparison.Ordinal)
                || !NativeMonsterCatalogFormat.IsHash(atlas.Sha256) || atlas.Width is < 1 or > 8192 || atlas.Height is < 1 or > 8192
                || (long)atlas.Width * atlas.Height > 4L * 1024 * 1024 || !atlases.TryAdd(atlas.Id, atlas) || !paths.Add(atlas.Path))
                throw new InvalidDataException("Invalid or duplicate native monster atlas.");
            pixels += (long)atlas.Width * atlas.Height;
        }
        if (pixels > MaximumAggregateAtlasPixels) throw new InvalidDataException("Native monster pack exceeds its aggregate pixel bound.");
        var keys = new HashSet<NativeMonsterClipKey>(); var referenced = new HashSet<int>();
        foreach (var clip in data.Clips) {
            if (clip is null || clip.NativeMonsterType is < 0 or > 137 || clip.NativeUniqueType is < 0 or > 99
                || clip.Petrified && (data.SchemaVersion == 1 || clip.NativeUniqueType is not null)
                || clip.Graphic is < 1 or > 6 || clip.NativeWidth is < 1 or > 512 || clip.FrameCount is < 1 or > 64 || clip.TicksPerFrame is < 1 or > 64
                || !data.ProfileBindings.Any(b => b.Location == clip.Location) || !atlases.TryGetValue(clip.AtlasId, out var atlas)
                || clip.Frames is null || clip.Frames.Count != 8 * clip.FrameCount
                || !keys.Add(new(clip.NativeMonsterType, clip.NativeUniqueType, clip.Location, clip.Graphic, clip.Petrified))) throw new InvalidDataException("Invalid or duplicate native monster clip.");
            referenced.Add(clip.AtlasId);
            for (var index = 0; index < clip.Frames.Count; index++) {
                var frame = clip.Frames[index];
                var frameAtlas = atlas;
                if (frame?.AtlasId is { } page) {
                    if (!atlases.TryGetValue(page, out frameAtlas)) throw new InvalidDataException("A native monster frame references a missing atlas page.");
                    referenced.Add(page);
                }
                if (frame is null || frame.Direction != index / clip.FrameCount || frame.Frame != index % clip.FrameCount
                    || frame.X < 0 || frame.Y < 0 || frame.Width is < 1 or > 576 || frame.Height is < 1 or > 2048
                    || (long)frame.X + frame.Width > frameAtlas.Width || (long)frame.Y + frame.Height > frameAtlas.Height
                    || frame.AnchorX != -(clip.NativeWidth / 2) || frame.AnchorY != 1 - frame.Height)
                    throw new InvalidDataException("Native monster frame bounds, order or anchor is invalid.");
            }
        }
        if (data.SchemaVersion >= 2 && data.Clips.Any(c => c.Petrified) && !sources.Contains("plrgfx/stone.trn"))
            throw new InvalidDataException("Native stone translation source hash is missing.");
        if (data.SchemaVersion >= 2) {
            var indexed = data.Clips.ToDictionary(c => new NativeMonsterClipKey(c.NativeMonsterType, c.NativeUniqueType, c.Location, c.Graphic, c.Petrified));
            foreach (var c in data.Clips.Where(c => !c.Petrified && c.NativeUniqueType is null))
                if (!indexed.TryGetValue(new(c.NativeMonsterType, null, c.Location, c.Graphic, true), out var stone)
                    || stone.FrameCount != c.FrameCount || stone.NativeWidth != c.NativeWidth)
                    throw new InvalidDataException("Native monster stone variant is missing or inconsistent.");
        }
        if (referenced.Count != atlases.Count) throw new InvalidDataException("Native monster pack contains unreferenced atlases.");
    }

    private static void ValidateShape(JsonElement root)
    {
        Shape(root, "schemaVersion", "packId", "profileBindings", "sourceHashes", "atlases", "clips", "missingAssets");
        foreach (var b in ReadArray(root, "profileBindings")) Shape(b, "contentManifestHash", "levelId", "location");
        foreach (var s in ReadArray(root, "sourceHashes")) Shape(s, "path", "sha256");
        foreach (var a in ReadArray(root, "atlases")) Shape(a, "id", "path", "width", "height", "sha256");
        foreach (var c in ReadArray(root, "clips")) {
            var fields = new[] { "nativeMonsterType", "nativeUniqueType", "location", "graphic", "nativeWidth", "frameCount", "ticksPerFrame", "atlasId", "frames" };
            Shape(c, c.TryGetProperty("petrified", out _) ? [.. fields, "petrified"] : fields);
            foreach (var f in ReadArray(c, "frames")) {
                if (f.ValueKind == JsonValueKind.Object && f.TryGetProperty("atlasId", out _)) Shape(f, "direction", "frame", "x", "y", "width", "height", "anchorX", "anchorY", "atlasId");
                else Shape(f, "direction", "frame", "x", "y", "width", "height", "anchorX", "anchorY");
            }
        }
    }
    private static JsonElement.ArrayEnumerator ReadArray(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array) throw new InvalidDataException($"Native monster {name} must be an array.");
        return array.EnumerateArray();
    }
    private static void Shape(JsonElement item, params string[] properties)
    {
        if (item.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Native monster catalog member must be an object.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in item.EnumerateObject())
            if (!properties.Contains(property.Name, StringComparer.Ordinal) || !seen.Add(property.Name)) throw new InvalidDataException($"Unknown or repeated native monster property: {property.Name}");
        if (seen.Count != properties.Length) throw new InvalidDataException("Native monster catalog member is incomplete.");
    }
}
