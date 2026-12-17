using System.Text;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeUiGlyphSize(int Width, int Height);

/** Returns the CLX frame size of a codepoint in one font size, or null when the font has no glyph. */
internal delegate NativeUiGlyphSize? NativeUiGlyphMetrics(int codepoint);

/** A glyph to draw with its top-left corner at X, Y. TextIndex is the UTF-16 index in the source text. */
internal readonly record struct NativeUiPlacedGlyph(int Codepoint, int TextIndex, int X, int Y, int Width, int Height);

internal sealed class NativeUiTextRun
{
    public List<NativeUiPlacedGlyph> Glyphs { get; } = [];
    public List<NativeUiRect> Highlights { get; } = [];
    /** Top-left of the '|' caret glyph; draw it while NativeMenuAnimation.CaretVisible holds. */
    public (int X, int Y)? Caret { get; set; }
    /** Bottom-left anchor (ClxDraw) of the pentspn2 cursor for UiFlags::PentaCursor. */
    public (int X, int Y)? PentaCursor { get; set; }
    /** ClipSurface keeps the area left of ClipRight and above ClipBottom. */
    public int ClipRight { get; init; }
    public int ClipBottom { get; init; }
    public int Consumed { get; set; }
}

/** DrawString, DoDrawString, DrawLine, GetLineWidth and WordWrapString from engine/render/text_render.cpp. */
internal static class NativeUiTextLayout
{
    internal const int Zwsp = 0x200B;
    internal const int PentSpn2Width = 12;

    internal static int LineStartX(NativeUiFlags flags, NativeUiRect rect, int lineWidth)
    {
        if (NativeUiFonts.Has(flags, NativeUiFlags.AlignCenter))
            return Math.Max(rect.X, rect.X + (rect.Width - lineWidth) / 2);
        if (NativeUiFonts.Has(flags, NativeUiFlags.AlignRight))
            return rect.X + rect.Width - lineWidth;
        return rect.X;
    }

    internal static int AdjustSpacingToFitHorizontally(ref int lineWidth, int maxSpacing, int charactersInLine, int availableWidth)
    {
        if (lineWidth <= availableWidth || charactersInLine < 2)
            return maxSpacing;
        var overhang = lineWidth - availableWidth;
        var spacingRedux = (overhang + charactersInLine - 2) / (charactersInLine - 1);
        lineWidth -= spacingRedux * (charactersInLine - 1);
        return maxSpacing - spacingRedux;
    }

    internal static int LineWidth(string text, NativeUiGlyphMetrics metrics, int spacing = 1)
        => LineWidth(text, 0, metrics, spacing, out _);

    /** GetLineWidth: stops at the first newline and subtracts the trailing spacing. */
    internal static int LineWidth(string text, int start, NativeUiGlyphMetrics metrics, int spacing, out int charactersInLine)
    {
        var lineWidth = 0;
        charactersInLine = 0;
        for (var i = start; i < text.Length;) {
            var cp = Decode(text, i, out var length);
            i += length;
            if (cp == Zwsp) continue;
            if (cp == '\n') break;
            lineWidth += Resolve(metrics, cp).Size.Width + spacing;
            charactersInLine++;
        }
        return lineWidth != 0 ? lineWidth - spacing : 0;
    }

    /** UiList render: drops trailing code points while the text is wider than the rectangle (spacing 1). */
    internal static string TruncateToWidth(string text, int width, NativeUiGlyphMetrics metrics)
    {
        while (text.Length > 0 && LineWidth(text, metrics) > width)
            text = text[..LastCodepointStart(text)];
        return text;
    }

    /** DrawString with TextRenderOptions; rect.Height 0 means unbounded, as for the Point overload. */
    internal static NativeUiTextRun Layout(string text, NativeUiRect rect, NativeUiFlags flags, NativeUiGlyphMetrics metrics,
        int surfaceWidth, int surfaceHeight, int spacing = 1, int lineHeight = -1, int cursorPosition = -1,
        int highlightBegin = 0, int highlightEnd = 0, int pentaCursorWidth = PentSpn2Width)
    {
        var baseLine = NativeUiFonts.BaseLineOffset(flags);
        var charactersInLine = 0;
        var lineWidth = 0;
        if (NativeUiFonts.Has(flags, NativeUiFlags.AlignCenter | NativeUiFlags.AlignRight | NativeUiFlags.KerningFitSpacing))
            lineWidth = LineWidth(text, 0, metrics, spacing, out charactersInLine);

        var x = LineStartX(flags, rect, lineWidth);
        var y = rect.Y;
        var initialX = x;
        var rightMargin = rect.X + rect.Width;
        var bottomMargin = rect.Height != 0 ? Math.Min(rect.Y + rect.Height + baseLine, surfaceHeight) : surfaceHeight;
        if (lineHeight == -1)
            lineHeight = NativeUiFonts.LineHeight(flags);
        if (NativeUiFonts.Has(flags, NativeUiFlags.VerticalCenter)) {
            var textHeight = (text.Count(c => c == '\n') + 1) * lineHeight;
            y += Math.Max(0, (rect.Height - textHeight) / 2);
        }
        y += baseLine;

        var run = new NativeUiTextRun {
            ClipRight = Math.Min(rect.X + rect.Width, surfaceWidth),
            ClipBottom = rect.Height == 0 ? surfaceHeight : Math.Min(rect.Y + rect.Height, surfaceHeight),
        };
        // Only draw the caret for PentaCursor text if it is not at the end.
        if (NativeUiFonts.Has(flags, NativeUiFlags.PentaCursor) && cursorPosition == text.Length)
            cursorPosition = -1;

        // DoDrawString
        var curSpacing = spacing;
        if (NativeUiFonts.Has(flags, NativeUiFlags.KerningFitSpacing)) {
            curSpacing = AdjustSpacingToFitHorizontally(ref lineWidth, spacing, charactersInLine, rect.Width);
            if (curSpacing != spacing && NativeUiFonts.Has(flags, NativeUiFlags.AlignCenter | NativeUiFlags.AlignRight))
                x = LineStartX(flags, rect, LineWidth(text, 0, metrics, curSpacing, out charactersInLine));
        }

        var lineStart = 0;
        var lineEnd = 0;
        var position = 0;
        for (; position < text.Length && text[position] != '\0';) {
            var next = Decode(text, position, out var length);
            if (next == Zwsp) {
                position += length;
                continue;
            }
            var width = Resolve(metrics, next).Size.Width;
            if (next == '\n' || x + width > rightMargin) {
                lineEnd = position;
                DrawLine(run, text, lineStart, lineEnd, y, rect, flags, curSpacing, lineWidth, metrics, cursorPosition,
                    highlightBegin, highlightEnd);
                var nextLineY = y + lineHeight;
                if (nextLineY >= bottomMargin)
                    break;
                y = nextLineY;
                if (NativeUiFonts.Has(flags, NativeUiFlags.KerningFitSpacing)) {
                    var nextLineWidth = LineWidth(text, position + length, metrics, spacing, out charactersInLine);
                    curSpacing = AdjustSpacingToFitHorizontally(ref nextLineWidth, spacing, charactersInLine, rect.Width);
                }
                if (NativeUiFonts.Has(flags, NativeUiFlags.AlignCenter | NativeUiFlags.AlignRight)) {
                    lineWidth = width;
                    if (text.Length - position > length)
                        lineWidth += curSpacing + LineWidth(text, position + length, metrics, curSpacing, out _);
                }
                x = LineStartX(flags, rect, lineWidth);
                lineStart = next == '\n' ? position + length : position;
                lineEnd = lineStart;
                if (next == '\n') {
                    position += length;
                    continue;
                }
            }
            lineEnd = position + length;
            x += width + curSpacing;
            position += length;
        }
        if (lineStart < lineEnd)
            DrawLine(run, text, lineStart, lineEnd, y, rect, flags, curSpacing, lineWidth, metrics, cursorPosition,
                highlightBegin, highlightEnd);
        run.Consumed = position;

        if (NativeUiFonts.Has(flags, NativeUiFlags.PentaCursor)) {
            if (x + pentaCursorWidth > rightMargin) {
                x = initialX;
                y += lineHeight;
            }
            run.PentaCursor = (x, y + lineHeight - baseLine);
        }
        return run;
    }

    private static void DrawLine(NativeUiTextRun run, string text, int start, int end, int y, NativeUiRect rect,
        NativeUiFlags flags, int curSpacing, int totalWidth, NativeUiGlyphMetrics metrics, int cursorPosition,
        int highlightBegin, int highlightEnd)
    {
        if (start >= end) return;
        var x = LineStartX(flags, rect, totalWidth);
        for (var i = start; i < end;) {
            var cp = Decode(text, i, out var length);
            if (cp == Zwsp) {
                i += length;
                continue;
            }
            var (glyph, size) = Resolve(metrics, cp);
            if (i >= highlightBegin && i < highlightEnd) {
                var lastInRange = i + length == highlightEnd;
                run.Highlights.Add(new(x, y, size.Width + (lastInRange ? 0 : curSpacing), size.Height));
            }
            run.Glyphs.Add(new(glyph, i, x, y, size.Width, size.Height));
            if (cursorPosition == i)
                run.Caret = (x, y);
            x += size.Width + curSpacing;
            i += length;
        }
        if (cursorPosition == end)
            run.Caret = (x, y);
    }

    /** WordWrapString: breaks at spaces, ideographic spaces and zero-width spaces, or inside an overlong word. */
    internal static string WordWrap(string text, int width, NativeUiGlyphMetrics metrics, int spacing = 1)
    {
        if (text.Length == 0 || text[0] == '\0')
            return "";
        var output = new StringBuilder(text.Length);
        var processedEnd = 0;
        var lastBreakablePos = -1;
        var lastBreakableLen = 0;
        var lineWidth = 0;
        var position = 0;
        var nextCodepoint = Decode(text, 0, out var nextLength);
        do {
            var codepoint = nextCodepoint;
            var codepointLength = nextLength;
            position += codepointLength;
            nextCodepoint = position < text.Length ? Decode(text, position, out nextLength) : 0;

            if (codepoint == '\n') {
                lastBreakablePos = -1;
                lineWidth = 0;
                output.Append(text, processedEnd, position - processedEnd);
                processedEnd = position;
                continue;
            }
            if (codepoint != Zwsp)
                lineWidth += Resolve(metrics, codepoint).Size.Width + spacing;
            if (codepoint is ' ' or 0x3000 or Zwsp) {
                lastBreakablePos = position - codepointLength;
                lastBreakableLen = codepointLength;
                continue;
            }
            if (lineWidth - spacing <= width) {
                if (IsFullWidthPunct(codepoint) && !IsFullWidthPunct(nextCodepoint)) {
                    lastBreakablePos = position;
                    lastBreakableLen = 0;
                }
                continue;
            }
            if (lastBreakablePos == -1) {
                lastBreakablePos = position - codepointLength;
                lastBreakableLen = 0;
                // Native loops forever on a single glyph wider than the line; keep that glyph on its own line.
                if (lastBreakablePos == processedEnd)
                    lastBreakablePos = position;
            }
            output.Append(text, processedEnd, lastBreakablePos - processedEnd);
            output.Append('\n');
            position = lastBreakablePos + lastBreakableLen;
            processedEnd = position;
            lastBreakablePos = -1;
            lineWidth = 0;
            nextCodepoint = position < text.Length ? Decode(text, position, out nextLength) : 0;
        } while (position < text.Length && text[position] != '\0');
        output.Append(text, processedEnd, position - processedEnd);
        return output.ToString();
    }

    private static bool IsFullWidthPunct(int c) => c is 0xFF0C or 0x3001 or 0x3002 or 0xFF1F or 0xFF01;

    /** CurrentFont::load falls back to '?' and is fatal when that is missing too. */
    private static (int Codepoint, NativeUiGlyphSize Size) Resolve(NativeUiGlyphMetrics metrics, int codepoint)
    {
        if (metrics(codepoint) is { } size) return (codepoint, size);
        if (metrics('?') is { } fallback) return ('?', fallback);
        throw new InvalidDataException("Missing fonts");
    }

    internal static int Decode(string text, int index, out int length)
    {
        if (Rune.DecodeFromUtf16(text.AsSpan(index), out var rune, out length) == System.Buffers.OperationStatus.Done)
            return rune.Value;
        length = 1;
        return '?';
    }

    internal static int LastCodepointStart(string text)
        => text.Length >= 2 && char.IsLowSurrogate(text[^1]) && char.IsHighSurrogate(text[^2]) ? text.Length - 2 : text.Length - 1;
}
