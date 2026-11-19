using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

// UI rasters retain an index and a separate opacity byte per pixel. A zero index can be opaque.
public sealed record NativeUiAtlas(string Path, int Width, int Height, int ByteLength, string Sha256);
public sealed record NativeUiFrame(int X, int Y, int Width, int Height);
public sealed record NativeUiSheet(string Id, string Source, string Palette, bool UsesActivePalette,
    NativeUiAtlas Atlas, IReadOnlyList<NativeUiFrame> Frames);
public sealed record NativeUiPalette(string Id, byte[] Rgb);
public sealed record NativeUiTranslation(string Id, byte[] Indices);

// text_render.cpp uses the CLX frame width as advance, plus caller spacing. There is no pair kerning table.
public sealed record NativeUiFontMetrics(int Size, int LineHeight, int TallLineHeight, int BaselineOffset, int Spacing);
public sealed record NativeUiGlyph(NativeUiSheet Sheet, NativeUiFrame Frame)
{
    public int Advance => Frame.Width;
}

public readonly record struct NativeUiSpellInfo(bool TownAllowed, int Mana, int ManaAdjustment, int MinimumMana);
public sealed record NativeUiHudLabels(IReadOnlyList<uint> NextLevelExperience, IReadOnlyList<string> QuestTitles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<NativeUiSpellInfo>? Spells = null);

public sealed record NativeUiCatalogData(int SchemaVersion, string PackId, IReadOnlyList<NativeSpriteSource> Sources,
    IReadOnlyList<NativeUiPalette> Palettes, IReadOnlyList<NativeUiTranslation> Translations,
    IReadOnlyList<NativeUiSheet> Sheets, IReadOnlyList<NativeUiFontMetrics> Fonts,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<NativeUiAutomapData>? Automaps = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NativeUiHudLabels? HudLabels = null);

public static class NativeUiCatalogFormat
{
    public const int SchemaVersion = 1;
    public const string FileName = "native-ui-catalog.json";
    public const string TownPalette = "levels/towndata/town.pal";
    public const string MenuPalette = "ui_art/diablo.pal";
    public const int MaximumDimension = 4096;
    public const int MaximumFrames = 512;
    public const int MaximumAtlasPixels = 16 * 1024 * 1024;
    public const int MaximumAtlasBytes = 2 * MaximumAtlasPixels + 65536;
    public const long MaximumPackPixels = 96L * 1024 * 1024;
    public const int MaximumDocumentBytes = 8 * 1024 * 1024;

    public static JsonSerializerOptions Json { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 16,
    };

    public static string PackId(NativeUiCatalogData data)
        => "native-ui-" + NativeSpriteCatalogFormat.Sha256(JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "" }, Json));
}
