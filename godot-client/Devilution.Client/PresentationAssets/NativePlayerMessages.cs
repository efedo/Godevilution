namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativePlayerMessage(ulong Time, NativeUiFlags Style, string Text, int PrefixLength);

/**
 * The chat lines above the main panel from ui/player_messages.cpp: the eight newest messages, each shown for
 * ten seconds, or all of them while the talk panel is open. A player's message starts with a gold
 * "name (lvl N): " prefix.
 */
internal sealed class NativePlayerMessages
{
    internal const int Capacity = 8;
    internal const ulong Lifetime = 10000;
    /** GetLineHeight(text, GameFont12) + 3. */
    internal const int LineHeight = 15;
    internal const int X = 10, BottomOffset = 13, MinimumWidth = 300, MaximumWidth = 540;

    private readonly List<NativePlayerMessage> messages = [];

    /** Newest first. */
    internal IReadOnlyList<NativePlayerMessage> Messages => messages;

    /** EventPlrMsg. */
    internal void Event(string text, NativeUiFlags style, ulong now) => Push(new(now, style, text, 0));

    /** SendPlrMsg. */
    internal void Player(string name, uint level, string text, ulong now)
    {
        var from = Prefix(name, level);
        Push(new(now, NativeUiFlags.ColorWhite, from + text, from.Length));
    }

    internal static string Prefix(string name, uint level) => $"{name} (lvl {level}): ";

    /** DelayPlrMessages: a pause does not use up display time. */
    internal void Delay(ulong delay)
    {
        for (var i = 0; i < messages.Count; i++)
            messages[i] = messages[i] with { Time = messages[i].Time + delay };
    }

    internal void Clear() => messages.Clear();

    /** DrawPlrMsg's loop: newest first, stopping at the first expired message unless the talk panel is open. */
    internal IEnumerable<NativePlayerMessage> Visible(ulong now, bool talkOpen)
    {
        foreach (var message in messages) {
            if (!talkOpen && now - message.Time >= Lifetime) yield break;
            yield return message;
        }
    }

    /**
     * DrawPlrMsg's area on a screen `screenWidth` wide: open side panels narrow it unless the talk panel is open,
     * and nothing is drawn below 300 pixels. Side panels are 320 pixels wide at each edge.
     */
    internal static (int X, int Width)? Area(int screenWidth, bool talkOpen, bool leftPanelOpen, bool rightPanelOpen)
    {
        const int panelWidth = 320;
        var x = X;
        var width = screenWidth - 20;
        if (!talkOpen && leftPanelOpen) {
            x += panelWidth;
            width -= panelWidth;
        }
        if (!talkOpen && rightPanelOpen) width -= panelWidth;
        if (width < MinimumWidth) return null;
        return (x, Math.Min(MaximumWidth, width));
    }

    private void Push(NativePlayerMessage message)
    {
        messages.Insert(0, message);
        if (messages.Count > Capacity) messages.RemoveAt(Capacity);
    }
}
