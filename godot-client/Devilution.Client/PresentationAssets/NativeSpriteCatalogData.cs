using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

// Shared raw-atlas format for item and missile packs. No archive bytes or gameplay state.
public sealed record NativeSpriteBinding(string ContentManifestHash, uint LevelId, string Location);
public sealed record NativeSpriteSource(string Path, string Sha256);
public sealed record NativeSpriteAtlas(int Id, string Path, int Width, int Height, string Sha256);
public sealed record NativeSpriteFrame(int Direction, int Frame, int AtlasId, int X, int Y, int Width, int Height, int AnchorX, int AnchorY);
public sealed record NativeSpriteClip(string Kind, int Id, string Location, int[] Delays, string Blend, IReadOnlyList<NativeSpriteFrame> Frames);
public sealed record NativeSpriteAlias(string Kind, int Id, string TargetKind, int TargetId);
public sealed record NativeSpriteCatalogData(int SchemaVersion, string PackId, string PackKind,
    IReadOnlyList<NativeSpriteBinding> ProfileBindings, IReadOnlyList<NativeSpriteSource> Sources,
    IReadOnlyList<NativeSpriteAtlas> Atlases, IReadOnlyList<NativeSpriteClip> Clips, IReadOnlyList<NativeSpriteAlias> Aliases);

public static class NativeSpriteCatalogFormat
{
    public const int SchemaVersion = 1;
    public static JsonSerializerOptions Json { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 24,
    };
    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    public static string PackId(NativeSpriteCatalogData data)
        => "native-" + data.PackKind + "-" + Sha256(JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "" }, Json));
    public static bool IsHash(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    public static bool IsPath(string? value) => !string.IsNullOrEmpty(value) && value.Length <= 256
        && !value.Contains('\\') && !value.Contains(':') && !value.StartsWith('/')
        && value.Split('/').All(part => part.Length > 0 && part is not ("." or "..") && !part.Any(char.IsControl));
}
