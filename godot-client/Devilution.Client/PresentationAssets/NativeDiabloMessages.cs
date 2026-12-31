namespace Devilution.Client.PresentationAssets;

/** Where DrawDiabloMsg puts the textslid border sprites, the half-transparent inner box and each centred line. */
/** One textslid frame with its top-left corner, cut at ClipRight and ClipBottom like the native subregions. */
internal readonly record struct NativeDiabloMessageBorder(int Frame, int X, int Y, int ClipRight, int ClipBottom);

internal sealed record NativeDiabloMessageLayout(
    NativeUiRect Outer, NativeUiRect Inner, IReadOnlyList<NativeDiabloMessageBorder> Border, IReadOnlyList<NativeUiRect> Lines)
{
    internal const string Sheet = "data/textslid";
}

/**
 * ui/diablo_msg.cpp: a queue of centred notifications over the game view. Duplicate texts are ignored, the front
 * message shows for its duration (3500 ms by default) from the moment it reached the front, then the next one starts.
 */
internal sealed class NativeDiabloMessages
{
    internal const uint DefaultDuration = 3500;
    internal const int WrapWidth = 418, BorderPart = 12, BorderThickness = 3, TextPaddingX = 5, LineHeight = 12;

    private readonly LinkedList<(string Text, uint Duration)> messages = [];
    private readonly Func<string, int, string> wrap;
    private readonly Func<string, int> measure;
    private ulong start;

    /** wrap is WordWrapString(text, width, GameFont12); measure is GetLineWidth(text, GameFont12). */
    internal NativeDiabloMessages(Func<string, int, string> wrap, Func<string, int> measure)
    {
        this.wrap = wrap;
        this.measure = measure;
    }

    internal NativeDiabloMessages(NativeUiGlyphMetrics font12)
        : this((text, width) => NativeUiTextLayout.WordWrap(text, width, font12), text => NativeUiTextLayout.LineWidth(text, font12))
    {
    }

    internal bool Available => messages.Count != 0;
    internal string? Current => messages.First?.Value.Text;
    internal IReadOnlyList<string> Lines { get; private set; } = [];
    internal int LineWidth { get; private set; }
    internal int OuterHeight { get; private set; }

    /** InitDiabloMsg(msg, duration). */
    internal void Add(string text, ulong nowMs, uint duration = DefaultDuration)
    {
        if (messages.Any(entry => entry.Text == text)) return;
        messages.AddLast((text, duration));
        if (messages.Count == 1) Begin(nowMs);
    }

    /** CancelCurrentDiabloMsg. */
    internal void CancelCurrent(ulong nowMs)
    {
        if (messages.Count == 0) return;
        messages.RemoveFirst();
        Begin(nowMs);
    }

    /** ClrDiabloMsg. */
    internal void Clear()
    {
        messages.Clear();
        Lines = [];
    }

    /** The end of DrawDiabloMsg: after a frame is drawn, a message whose time has passed gives way to the next. */
    internal bool Expire(ulong nowMs)
    {
        if (messages.First is not { } front || nowMs - start < front.Value.Duration) return false;
        messages.RemoveFirst();
        Begin(nowMs);
        return true;
    }

    private void Begin(ulong nowMs)
    {
        Lines = [];
        if (messages.First is not { } front) return;
        var text = front.Value.Text;
        // Native widens the box to the whole message's width, not the widest wrapped line.
        LineWidth = WrapWidth;
        var lines = wrap(text, WrapWidth).Split('\n');
        foreach (var _ in lines) LineWidth = Math.Max(LineWidth, measure(text));
        Lines = lines;
        start = nowMs;
        OuterHeight = lines.Length * LineHeight + 42;
    }

    /** DrawDiabloMsg on a surface of the screen width and the height above the main panel. */
    internal NativeDiabloMessageLayout? Layout(int surfaceWidth, int surfaceHeight)
    {
        if (Lines.Count == 0) return null;
        var outerHeight = Math.Min(surfaceHeight, OuterHeight);
        var outerWidth = Math.Min(surfaceWidth, LineWidth + 2 * BorderThickness + TextPaddingX);
        var innerWidth = outerWidth - 2 * BorderThickness;
        var lineWidth = innerWidth - TextPaddingX;
        var innerHeight = outerHeight - 2 * BorderThickness;
        var left = (surfaceWidth - outerWidth) / 2;
        var top = (surfaceHeight - outerHeight) / 2;
        var innerX = left + BorderThickness;
        var innerY = top + BorderThickness;
        var borderRight = innerX + innerWidth - (BorderPart - BorderThickness);
        var borderBottom = innerY + innerHeight - (BorderPart - BorderThickness);
        var open = int.MaxValue;
        var border = new List<NativeDiabloMessageBorder> {
            new(0, left, top, open, open), new(1, left, borderBottom, open, open),
            new(2, borderRight, borderBottom, open, open), new(3, borderRight, top, open, open),
        };
        // The edge pieces are clipped to subregions that stop one part short of the far edge.
        var clipRight = left + outerWidth - BorderPart;
        var clipBottom = top + outerHeight - BorderPart;
        for (var x = BorderPart; x < outerWidth - BorderPart; x += BorderPart) {
            border.Add(new(4, left + x, top, clipRight, open));
            border.Add(new(6, left + x, borderBottom, clipRight, open));
        }
        for (var y = BorderPart; y < outerHeight - BorderPart; y += BorderPart) {
            border.Add(new(5, left, top + y, open, clipBottom));
            border.Add(new(7, borderRight, top + y, open, clipBottom));
        }
        var textY = innerY + (innerHeight - LineHeight * Lines.Count) / 2;
        var rows = new List<NativeUiRect>();
        foreach (var _ in Lines) {
            rows.Add(new(innerX + TextPaddingX, textY, lineWidth, LineHeight));
            textY += LineHeight;
        }
        return new(new(left, top, outerWidth, outerHeight), new(innerX, innerY, innerWidth, innerHeight), border, rows);
    }
}
