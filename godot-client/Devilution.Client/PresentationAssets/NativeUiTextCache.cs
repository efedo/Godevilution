namespace Devilution.Client.PresentationAssets;

/** A resolved font glyph: the sheet and frame to draw and its CLX size. */
internal readonly record struct NativeUiGlyphEntry(string Sheet, int Frame, NativeUiGlyphSize Size);

/**
 * Caches glyph lookups by size, language and codepoint, and keeps one metrics delegate per size, so that
 * drawing a frame does not build font sheet names. Clear it when the language changes.
 */
internal sealed class NativeUiGlyphCache(Func<int, string?, int, NativeUiGlyphEntry?> resolve)
{
    private readonly Dictionary<(int Size, string? Language, int Codepoint), NativeUiGlyphEntry?> glyphs = [];
    private readonly Dictionary<int, NativeUiGlyphMetrics> metrics = [];

    public string? Language { get; private set; }

    /** Returns true when the language changed and the caches were dropped. */
    public bool SetLanguage(string? language)
    {
        if (Language == language) return false;
        Language = language;
        glyphs.Clear();
        metrics.Clear();
        return true;
    }

    public NativeUiGlyphEntry? Glyph(int size, int codepoint)
    {
        var key = (size, Language, codepoint);
        if (!glyphs.TryGetValue(key, out var entry)) {
            entry = resolve(size, Language, codepoint);
            glyphs.Add(key, entry);
        }
        return entry;
    }

    public NativeUiGlyphMetrics Metrics(int size)
    {
        if (!metrics.TryGetValue(size, out var result)) {
            result = codepoint => Glyph(size, codepoint)?.Size;
            metrics.Add(size, result);
        }
        return result;
    }
}

/** Reuses laid-out runs and list truncations while the text, rectangle, flags and options are unchanged. */
internal sealed class NativeUiTextRunCache
{
    private const int Capacity = 512;

    private readonly record struct Key(string Text, NativeUiRect Rect, NativeUiFlags Flags, NativeUiGlyphMetrics Metrics,
        int SurfaceWidth, int SurfaceHeight, int Spacing, int LineHeight, int Cursor, int HighlightBegin, int HighlightEnd,
        int PentaCursorWidth);

    private readonly Dictionary<Key, NativeUiTextRun> runs = [];
    private readonly Dictionary<(string Text, int Width, NativeUiGlyphMetrics Metrics), string> truncations = [];

    public int Count => runs.Count;

    public void Clear()
    {
        runs.Clear();
        truncations.Clear();
    }

    public NativeUiTextRun Layout(string text, NativeUiRect rect, NativeUiFlags flags, NativeUiGlyphMetrics metrics,
        int surfaceWidth, int surfaceHeight, int spacing = 1, int lineHeight = -1, int cursorPosition = -1,
        int highlightBegin = 0, int highlightEnd = 0, int pentaCursorWidth = NativeUiTextLayout.PentSpn2Width)
    {
        var key = new Key(text, rect, flags, metrics, surfaceWidth, surfaceHeight, spacing, lineHeight, cursorPosition,
            highlightBegin, highlightEnd, pentaCursorWidth);
        if (runs.TryGetValue(key, out var run)) return run;
        if (runs.Count >= Capacity) runs.Clear();
        run = NativeUiTextLayout.Layout(text, rect, flags, metrics, surfaceWidth, surfaceHeight, spacing, lineHeight,
            cursorPosition, highlightBegin, highlightEnd, pentaCursorWidth);
        runs.Add(key, run);
        return run;
    }

    public string TruncateToWidth(string text, int width, NativeUiGlyphMetrics metrics)
    {
        var key = (text, width, metrics);
        if (truncations.TryGetValue(key, out var truncated)) return truncated;
        if (truncations.Count >= Capacity) truncations.Clear();
        truncated = NativeUiTextLayout.TruncateToWidth(text, width, metrics);
        truncations.Add(key, truncated);
        return truncated;
    }
}
