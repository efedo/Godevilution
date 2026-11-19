namespace Devilution.Client.PresentationAssets;

/** text_render.cpp applies a top-of-line offset before drawing top-aligned CLX glyphs. */
internal static class NativeUiTextMetrics
{
    internal static int Advance(NativeUiFrame frame, NativeUiFontMetrics font) => frame.Width + font.Spacing;
    internal static int Ascent(NativeUiFontMetrics font) => Math.Clamp(font.LineHeight + font.BaselineOffset - 2, 0, font.LineHeight);
    internal static int GlyphOffsetY(NativeUiFontMetrics font) => font.BaselineOffset - Ascent(font);

    internal static int Measure(NativeUiCatalog catalog, string text, int size, string? language = null)
    {
        if (!catalog.TryGetFont(size, out var font)) return 0;
        var line = 0;
        var max = 0;
        foreach (var rune in text.EnumerateRunes()) {
            if (rune.Value == '\n') {
                max = Math.Max(max, line);
                line = 0;
            } else if (catalog.Glyph(size, rune.Value, language) is { } glyph) {
                line += Advance(glyph.Frame, font);
            }
        }
        return Math.Max(0, Math.Max(max, line) - font.Spacing);
    }
}
