using System.Globalization;
using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

internal sealed partial class NativeUiAssets
{
    private readonly Dictionary<(int Size, string Palette, string Translation, string Language), FontFile> fonts = [];
    private readonly Dictionary<(string Sheet, int Frame, string? Palette, string? Translation), AtlasTexture> regions = [];

    public Texture2D? Frame(string sheet, int frame, string? palette = null, string? translation = null)
    {
        var key = (sheet, frame, palette, translation);
        if (regions.TryGetValue(key, out var cached)) return cached;
        if (!TryGetFrame(sheet, frame, out var texture, out var region, palette, translation)) return null;
        var atlas = new AtlasTexture { Atlas = texture, Region = region, FilterClip = true };
        regions.Add(key, atlas);
        return atlas;
    }

    public FontFile? Font(int size, string palette, string translation = "fonts/white.trn")
    {
        if (pack is null || !pack.Catalog.TryGetFont(size, out var metrics)) return null;
        var language = TranslationServer.GetLocale().Split('_', '-')[0].ToLowerInvariant();
        var key = (size, palette, translation, language);
        if (fonts.TryGetValue(key, out var cached)) return cached;

        var font = new FontFile {
            FixedSize = size, FixedSizeScaleMode = TextServer.FixedSizeScaleMode.Enabled,
            Antialiasing = TextServer.FontAntialiasing.None, DisableEmbeddedBitmaps = false,
        };
        var cacheSize = new Vector2I(size, 0);
        var ascent = NativeUiTextMetrics.Ascent(metrics);
        font.SetCacheAscent(0, size, ascent);
        font.SetCacheDescent(0, size, metrics.LineHeight - ascent);
        var prefix = $"fonts/{size}-";
        var localPrefix = $"fonts/{language}/{size}-";
        var page = 0;
        // Base pages first. Nonempty locale glyphs replace the corresponding base glyphs.
        foreach (var localized in new[] { false, true }) {
            var pagePrefix = localized ? localPrefix : prefix;
            foreach (var sheet in pack.Catalog.Data.Sheets) {
                if (!sheet.Id.StartsWith(pagePrefix, StringComparison.Ordinal)
                    || !int.TryParse(sheet.Id.AsSpan(pagePrefix.Length), NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture, out var highByte)
                    || highByte > 0x10ff)
                    continue;
                using var image = Image.CreateFromData(sheet.Atlas.Width, sheet.Atlas.Height, false, Image.Format.Rgba8,
                    pack.LoadRgba(sheet.Id, palette, translation));
                font.SetTextureImage(0, cacheSize, page, image);
                for (var i = 0; i < sheet.Frames.Count; i++) {
                    var frame = sheet.Frames[i];
                    if (localized && frame.Width == 0) continue;
                    var codepoint = (highByte << 8) | i;
                    if (!System.Text.Rune.IsValid(codepoint)) continue;
                    font.SetGlyphAdvance(0, size, codepoint, new Vector2(NativeUiTextMetrics.Advance(frame, metrics), 0));
                    font.SetGlyphOffset(0, cacheSize, codepoint, new Vector2(0, NativeUiTextMetrics.GlyphOffsetY(metrics)));
                    font.SetGlyphSize(0, cacheSize, codepoint, new Vector2(frame.Width, frame.Height));
                    font.SetGlyphUVRect(0, cacheSize, codepoint, new Rect2(frame.X, frame.Y, frame.Width, frame.Height));
                    font.SetGlyphTextureIdx(0, cacheSize, codepoint, page);
                }
                page++;
            }
        }
        fonts.Add(key, font);
        return font;
    }

    public static string PreviewPalette(uint level) => level switch {
        0 => NativeUiCatalogFormat.TownPalette,
        <= 16 => $"levels/l{(level - 1) / 4 + 1}data/l{(level - 1) / 4 + 1}_1.pal",
        _ => NativeUiCatalogFormat.TownPalette,
    };

    public Color PaletteColor(string palette, int index)
    {
        if (Catalog is null || Catalog.Palette(palette).Span is not { Length: 768 } rgb) return Colors.White;
        var i = index * 3;
        return Color.Color8(rgb[i], rgb[i + 1], rgb[i + 2]);
    }
}
