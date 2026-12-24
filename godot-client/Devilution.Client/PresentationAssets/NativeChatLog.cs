namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeChatLogSegment(string Text, NativeUiFlags Color);

/**
 * DevilutionX's chat log (qol/chatlog.cpp), toggled with L: every chat line and message of the session with a
 * "[#n] hh:mm:ss" stamp, newest at the top, drawn in the help screen's box. The help layout constants apply,
 * with the wider content width.
 */
internal sealed class NativeChatLog
{
    internal const int ContentTextWidth = 577;
    internal const string Footer = "Press ESC to end or the arrow keys to scroll.";

    private readonly List<NativeChatLogSegment[]> lines = [];
    private readonly Func<string, string> wrap;

    internal NativeChatLog(Func<string, string> wrap) => this.wrap = wrap;

    internal bool Open { get; private set; }
    internal int SkipLines { get; private set; }
    internal bool Unread { get; private set; }
    internal int MessageCounter { get; private set; }
    internal int LineCount => lines.Count;

    internal static string Title(int count) => $"Chat History (Messages: {count})";
    internal static string Clock(DateTime time) => time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

    /** ToggleChatLog; the caller closes the other panels when it opens. */
    internal void Toggle()
    {
        if (Open) {
            Open = false;
            return;
        }
        SkipLines = 0;
        Open = true;
    }

    internal void Close() => Open = false;

    /** AddMessageToChatLog: `player` is (name, level, local) for a player's message, null for an event message. */
    internal void Add(string message, (string Name, uint Level, bool Local)? player, NativeUiFlags flags, DateTime time)
    {
        MessageCounter++;
        var timestamp = $"[#{MessageCounter}] {Clock(time)}";
        var oldSize = lines.Count;
        if (player is not { } sender) {
            lines.Add([new(timestamp, NativeUiFlags.ColorRed), new(" ", NativeUiFlags.ColorWhite), new(message, flags)]);
        } else {
            var info = NativePlayerMessages.Prefix(sender.Name, sender.Level);
            var nameColor = sender.Local ? NativeUiFlags.ColorWhitegold : NativeUiFlags.ColorBlue;
            var prefix = timestamp + " - " + info;
            var wrapped = wrap(prefix + message).Split('\n');
            for (var i = wrapped.Length - 1; i >= 1; i--)
                lines.Add([new(wrapped[i], NativeUiFlags.ColorWhite)]);
            var first = wrapped[0].Length >= prefix.Length ? wrapped[0][prefix.Length..] : "";
            lines.Add([new(timestamp, NativeUiFlags.ColorRed), new(" - ", NativeUiFlags.ColorWhite), new(info, nameColor),
                new(first, NativeUiFlags.ColorWhite)]);
        }
        // Only autoscroll when on top of the log.
        if (SkipLines != 0) {
            SkipLines += lines.Count - oldSize;
            Unread = true;
        }
    }

    /** The visible line i, newest first. */
    internal IReadOnlyList<NativeChatLogSegment>? Visible(int i)
    {
        if (i + SkipLines >= lines.Count) return null;
        return lines[lines.Count - (i + SkipLines + 1)];
    }

    /** DrawChatLog clears the unread mark at the top. */
    internal void ObserveDrawn()
    {
        if (SkipLines == 0) Unread = false;
    }

    internal void ScrollUp()
    {
        if (SkipLines > 0) SkipLines--;
    }

    internal void ScrollDown()
    {
        if (SkipLines + NativeHelp.NumVisibleLines < lines.Count) SkipLines++;
    }

    internal void ScrollTop() => SkipLines = 0;

    internal void ScrollBottom() => SkipLines = Math.Max(0, lines.Count - NativeHelp.NumVisibleLines);
}
