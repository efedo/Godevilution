using Devilution.Protocol;
using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Text.Json;

namespace Devilution.Client.PresentationAssets;

/** Validates once and indexes runtime sprite bindings; drawing performs no path normalization or scans. */
public sealed class NativeSpriteCatalog
{
    public const int MaximumDocumentBytes = 32 * 1024 * 1024;
    public const int MaximumAtlasBytes = 32 * 1024 * 1024;
    private readonly FrozenDictionary<(string, uint), string> bindings;
    private readonly FrozenDictionary<(string, int, string), NativeSpriteClip> clips;
    private readonly FrozenDictionary<(string, int), (string, int)> aliases;
    private readonly FrozenDictionary<int, NativeSpriteAtlas> atlases;
    public NativeSpriteCatalogData Data { get; }
    private NativeSpriteCatalog(NativeSpriteCatalogData data)
    {
        Data = data;
        bindings = data.ProfileBindings.ToFrozenDictionary(b => (b.ContentManifestHash, b.LevelId), b => b.Location);
        clips = data.Clips.ToFrozenDictionary(c => (c.Kind, c.Id, c.Location));
        aliases = data.Aliases.ToFrozenDictionary(a => (a.Kind, a.Id), a => (a.TargetKind, a.TargetId));
        atlases = data.Atlases.ToFrozenDictionary(a => a.Id);
    }
    public bool SupportsBinding(string? hash, uint level) => hash is not null && bindings.ContainsKey((hash, level));
    public bool TryGetClip(string kind, int id, string? hash, uint level, out NativeSpriteClip clip)
    {
        clip = null!;
        if (hash is null || !bindings.TryGetValue((hash, level), out var location)) return false;
        if (aliases.TryGetValue((kind, id), out var alias)) (kind, id) = alias;
        return clips.TryGetValue((kind, id, location), out clip!);
    }
    public bool TryGetAtlas(int id, out NativeSpriteAtlas atlas) => atlases.TryGetValue(id, out atlas!);
    public static bool TryParse(string json, string kind, out NativeSpriteCatalog? catalog, out string error)
    {
        catalog = null; error = "";
        try {
            if (json.Length is < 1 or > MaximumDocumentBytes) throw new InvalidDataException("Sprite catalog exceeds its size bound.");
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 24 });
            RejectDuplicateProperties(document.RootElement);
            var data = JsonSerializer.Deserialize<NativeSpriteCatalogData>(json, NativeSpriteCatalogFormat.Json)
                ?? throw new InvalidDataException("Empty sprite catalog.");
            if (data.SchemaVersion != NativeSpriteCatalogFormat.SchemaVersion || data.PackKind != kind
                || data.ProfileBindings is null || data.Clips is null || data.Atlases is null || data.Aliases is null || data.Sources is null
                || data.ProfileBindings.Count is < 1 or > 4096 || data.Clips.Count is < 1 or > 8192
                || data.Atlases.Count is < 1 or > 4096 || data.Aliases.Count > 4096 || data.Sources.Count > 4096
                || data.PackId != NativeSpriteCatalogFormat.PackId(data)) throw new InvalidDataException("Invalid sprite pack identity or bounds.");
            foreach (var b in data.ProfileBindings)
                if (!NativeSpriteCatalogFormat.IsHash(b.ContentManifestHash) || (b.LevelId != 0 && !NativeDungeonArtScope.Contains(b.LevelId)) || b.Location != Location(b.LevelId))
                    throw new InvalidDataException("Invalid sprite profile binding.");
            var ids = new HashSet<int>(); var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var a in data.Atlases)
                if (!ids.Add(a.Id) || a.Id < 0 || !paths.Add(a.Path) || !NativeSpriteCatalogFormat.IsPath(a.Path)
                    || a.Width is < 1 or > 8192 || a.Height is < 1 or > 8192 || (long)a.Width * a.Height > 4L * 1024 * 1024
                    || !NativeSpriteCatalogFormat.IsHash(a.Sha256)) throw new InvalidDataException("Invalid sprite atlas.");
            foreach (var s in data.Sources)
                if (!NativeSpriteCatalogFormat.IsPath(s.Path) || !NativeSpriteCatalogFormat.IsHash(s.Sha256)) throw new InvalidDataException("Invalid sprite source identity.");
            var byId = data.Atlases.ToDictionary(a => a.Id);
            foreach (var c in data.Clips) {
                if (c.Kind is not ("drop" or "drop-outline" or "icon" or "missile" or "missile-unique" or "player-status" or "player-status-infra") || c.Id < 0 || !NativeDungeonArtScope.ContainsLocation(c.Location)
                    || c.Blend is not ("opaque" or "additive" or "translucent") || c.Delays is null || c.Delays.Length is < 1 or > 16
                    || c.Delays.Any(d => d is < 0 or > 255) || c.Frames is null || c.Frames.Count is < 1 or > 1024)
                    throw new InvalidDataException("Invalid sprite clip.");
                for (var direction = 0; direction < c.Delays.Length; direction++) {
                    var frames = c.Frames.Where(f => f.Direction == direction).ToArray();
                    if (frames.Length is < 1 or > 64) throw new InvalidDataException("Invalid sprite direction frame count.");
                    for (var index = 0; index < frames.Length; index++) {
                        var f = frames[index];
                        if (f.Frame != index || !byId.TryGetValue(f.AtlasId, out var a) || f.X < 0 || f.Y < 0 || f.Width is < 1 or > 512
                            || f.Height is < 1 or > 1024 || (long)f.X + f.Width > a.Width || (long)f.Y + f.Height > a.Height
                            || f.AnchorX is < -1024 or > 1024 || f.AnchorY is < -1024 or > 1024) throw new InvalidDataException("Invalid sprite frame region.");
                    }
                }
                if (c.Frames.Any(f => f.Direction < 0 || f.Direction >= c.Delays.Length)) throw new InvalidDataException("Invalid sprite direction.");
            }
            foreach (var a in data.Aliases)
                if (a.Id < 0 || !data.ProfileBindings.Select(b => b.Location).Distinct().All(location => data.Clips.Any(c => c.Kind == a.TargetKind && c.Id == a.TargetId && c.Location == location)))
                    throw new InvalidDataException("Sprite alias has no target.");
            catalog = new(data); return true;
        } catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or NullReferenceException or OverflowException) { error = ex.Message; return false; }
    }
    public static string Location(uint level) => NativeDungeonFamilies.Location(level);
    public static bool ValidatePng(ReadOnlySpan<byte> png, NativeSpriteAtlas a) => png.Length is >= 33 and <= MaximumAtlasBytes
        && png[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
        && png.Slice(12, 4).SequenceEqual("IHDR"u8) && BinaryPrimitives.ReadUInt32BigEndian(png[16..]) == a.Width
        && BinaryPrimitives.ReadUInt32BigEndian(png[20..]) == a.Height && NativeSpriteCatalogFormat.Sha256(png) == a.Sha256;
    private static void RejectDuplicateProperties(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object) {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in e.EnumerateObject()) { if (!names.Add(p.Name)) throw new InvalidDataException("Duplicate sprite catalog property."); RejectDuplicateProperties(p.Value); }
        } else if (e.ValueKind == JsonValueKind.Array) foreach (var child in e.EnumerateArray()) RejectDuplicateProperties(child);
    }
}
