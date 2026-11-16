using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

// Shared importer/client format; contains client art metadata, never game rules or archive bytes.
public sealed record NativeMonsterProfileBinding(string ContentManifestHash, uint LevelId, string Location);
public sealed record NativeMonsterSourceHash(string Path, string Sha256);
public sealed record NativeMonsterAtlas(int Id, string Path, int Width, int Height, string Sha256);
public sealed record NativeMonsterFrameRegion(int Direction, int Frame, int X, int Y, int Width, int Height, int AnchorX, int AnchorY)
{
    // Oversized native sheets keep the same clip and anchors while frames use bounded atlas pages.
    // Absent on every historical single-atlas clip, preserving its JSON and pack id.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? AtlasId { get; init; }
}
public sealed record NativeMonsterClipData(int NativeMonsterType, int? NativeUniqueType, string Location,
    int Graphic, int NativeWidth, int FrameCount, int TicksPerFrame, int AtlasId, IReadOnlyList<NativeMonsterFrameRegion> Frames, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Petrified = false);
public sealed record NativeMonsterCatalogData(int SchemaVersion, string PackId,
    IReadOnlyList<NativeMonsterProfileBinding> ProfileBindings, IReadOnlyList<NativeMonsterSourceHash> SourceHashes,
    IReadOnlyList<NativeMonsterAtlas> Atlases, IReadOnlyList<NativeMonsterClipData> Clips, IReadOnlyList<string> MissingAssets);

public static class NativeMonsterCatalogFormat
{
    public const int SchemaVersion = 2;
    public const string FileName = "native-monster-catalog.json";
    public static JsonSerializerOptions Json { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 24,
    };
    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public static string PackId(NativeMonsterCatalogData data)
        => "native-monsters-" + Sha256(JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "" }, Json));
    public static bool IsPath(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 256
        && !value.Contains('\\') && !value.Contains(':') && !value.StartsWith('/')
        && value.Split('/').All(part => part.Length > 0 && part is not ("." or "..") && !part.Any(char.IsControl));
    public static bool IsHash(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
