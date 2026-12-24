using Devilution.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.PresentationAssets;

/** The keys CheckKeypress in control_chat.cpp distinguishes; Other covers text and editing keys. */
internal enum NativeChatKey { Escape, Enter, Up, Down, Other }

/**
 * The talk panel from ui/panel/control_chat.cpp: the message being typed, the eight-entry history (TalkSave),
 * and the send toggles (WhisperList), kept per native player id (0-3, NativePlayerIds). The three
 * button slots are the ids other than the local one, in order, so a toggle stays with its player when another
 * player leaves or ids have gaps. While the panel is open it owns the keyboard.
 */
internal sealed class NativeChatPanel
{
    internal const int OtherPlayerSlots = 3, HistorySize = 8, MaximumPlayers = 4;

    /** The default QuickMessages (ui/quick_messages.cpp) for F9-F12. */
    internal static readonly string[] QuickMessages = ["I need help! Come here!", "Follow me.", "Here's something for you.", "Now you DIE!"];

    /** MuteButtonRect and the 18 pixel button pitch, relative to the main panel. */
    internal static readonly NativeUiRect MuteButtons = new(172, 69, 61, 3 * 16 + 2 * 2);
    internal const int ButtonPitch = 18;

    private readonly string[] talkSave = Enumerable.Repeat("", HistorySize).ToArray();
    private readonly bool[] whisper = [true, true, true, true];
    private readonly bool[] buttonsDown = new bool[OtherPlayerSlots];
    private int talkSaveIndex;
    private int nextTalkSave;

    internal bool Open { get; private set; }

    /** TalkMessage: at most MAX_SEND_STR_LEN - 1 UTF-8 bytes. */
    internal NativeTextInputState Input { get; private set; } = new("", ChatLimits.MaximumUtf8Bytes);

    /** MyPlayerId: the local player's native id, which has no button. */
    internal int LocalPlayerId { get; set; }

    /** The native player id shown on a button slot (CheckMuteButton's id walk). */
    internal int SlotPlayer(int slot) => slot < LocalPlayerId ? slot : slot + 1;

    internal bool Whisper(int slot) => whisper[SlotPlayer(slot)];
    internal bool WhisperPlayer(int playerId) => whisper[playerId];
    internal bool ButtonDown(int slot) => buttonsDown[slot];
    internal IReadOnlyList<string> History => talkSave;

    /** TypeChatMessage. */
    internal void Start()
    {
        Open = true;
        Input = new NativeTextInputState("", ChatLimits.MaximumUtf8Bytes);
        Array.Clear(buttonsDown);
        talkSaveIndex = nextTalkSave;
    }

    /** ResetChat. */
    internal void Reset()
    {
        Open = false;
        Input = new NativeTextInputState("", ChatLimits.MaximumUtf8Bytes);
    }

    /** InitControlPan: every player starts selected. */
    internal void ResetWhispers()
    {
        Array.Fill(whisper, true);
        Array.Clear(buttonsDown);
    }

    /**
     * CheckKeypress: while the panel is open it consumes every key press, so no game binding fires (the interface
     * switch, T, the belt digits and the rest). Enter returns the text to send. The caller types Other keys into Input.
     */
    internal (bool Consumed, string? Sent) Act(NativeChatKey key)
    {
        if (!Open) return (false, null);
        switch (key) {
        case NativeChatKey.Escape: Reset(); break;
        case NativeChatKey.Enter: return (true, PressEnter());
        case NativeChatKey.Up: UpDown(-1); break;
        case NativeChatKey.Down: UpDown(1); break;
        }
        return (true, null);
    }

    /**
     * One key press while open: Enter, Esc and the arrows act, editing keys edit, other keys type their character,
     * and the press is consumed either way. A held Enter or Esc repeats nothing.
     */
    internal (bool Consumed, string? Sent) Press(Godot.Key keycode, long unicode, bool ctrl, bool alt, bool shift, bool echo,
        Func<string?>? readClipboard = null, Action<string>? writeClipboard = null)
    {
        if (!Open) return (false, null);
        var key = keycode switch {
            Godot.Key.Escape => NativeChatKey.Escape,
            Godot.Key.Enter or Godot.Key.KpEnter => NativeChatKey.Enter,
            Godot.Key.Up => NativeChatKey.Up,
            Godot.Key.Down => NativeChatKey.Down,
            _ => NativeChatKey.Other,
        };
        if (echo && key is NativeChatKey.Enter or NativeChatKey.Escape) return (true, null);
        if (key == NativeChatKey.Other) {
            NativeTextKey? textKey = keycode switch {
                Godot.Key.A => NativeTextKey.A, Godot.Key.C => NativeTextKey.C, Godot.Key.X => NativeTextKey.X,
                Godot.Key.V => NativeTextKey.V, Godot.Key.Backspace => NativeTextKey.Backspace, Godot.Key.Delete => NativeTextKey.Delete,
                Godot.Key.Left => NativeTextKey.Left, Godot.Key.Right => NativeTextKey.Right,
                Godot.Key.Home => NativeTextKey.Home, Godot.Key.End => NativeTextKey.End,
                _ => null,
            };
            var types = textKey is not { } edit || NativeTextInputState.AlsoTypes(edit, ctrl)
                || !Input.HandleKey(edit, ctrl, alt, shift, readClipboard, writeClipboard);
            if (types && !ctrl && !alt && unicode >= ' ')
                Input.Type(char.ConvertFromUtf32((int)unicode));
        }
        return Act(key);
    }

    /**
     * ControlPressEnter: returns the text to send, records it in the history (moving a repeated entry to the
     * newest place) and closes the panel. Empty input just closes it.
     */
    internal string? PressEnter()
    {
        var message = Input.Value;
        string? sent = null;
        if (message.Length != 0) {
            sent = message;
            var i = Array.IndexOf(talkSave, message);
            if (i < 0) {
                talkSave[nextTalkSave] = message;
                nextTalkSave = (nextTalkSave + 1) & 7;
            } else {
                var newest = (nextTalkSave - 1) & 7;
                if (i != newest) {
                    talkSave[i] = talkSave[newest];
                    talkSave[newest] = message;
                }
            }
            talkSaveIndex = nextTalkSave;
        }
        Reset();
        return sent;
    }

    /** ControlUpDown: the previous (-1) or next (+1) non-empty history entry. */
    internal void UpDown(int v)
    {
        for (var i = 0; i < HistorySize; i++) {
            talkSaveIndex = (v + talkSaveIndex) & 7;
            if (talkSave[talkSaveIndex].Length != 0) {
                Input.Assign(talkSave[talkSaveIndex]);
                return;
            }
        }
    }

    /** CheckMuteButton: a press inside the buttons holds the slot under the pointer. Coordinates are panel-relative. */
    internal bool MouseDown(int x, int y)
    {
        if (!Open || !Inside(x, y)) return false;
        Array.Clear(buttonsDown);
        buttonsDown[Math.Min(OtherPlayerSlots - 1, (y - MuteButtons.Y) / ButtonPitch)] = true;
        return true;
    }

    /** CheckMuteButtonUp: releasing over a button toggles that slot's send flag. */
    internal bool MouseUp(int x, int y)
    {
        if (!Open) return false;
        var held = Array.IndexOf(buttonsDown, true) >= 0;
        Array.Clear(buttonsDown);
        if (!Inside(x, y)) return held;
        var slot = (y - MuteButtons.Y) / (16 + 2);
        if (slot is >= 0 and < OtherPlayerSlots) whisper[SlotPlayer(slot)] = !whisper[SlotPlayer(slot)];
        return true;
    }

    private static bool Inside(int x, int y)
        => x >= MuteButtons.X && x < MuteButtons.X + MuteButtons.Width && y >= MuteButtons.Y && y < MuteButtons.Y + MuteButtons.Height;

    /**
     * ResetChatMessage's pmask: everyone when every other player id is selected (native's all-ones mask), otherwise
     * the selected players present, by id. The host always returns the message to its sender.
     */
    internal ChatSend Send(string text, IReadOnlyDictionary<int, uint> playersById)
    {
        var send = new ChatSend { Text = text };
        var all = true;
        for (var id = 0; id < MaximumPlayers; id++)
            if (id != LocalPlayerId && !whisper[id]) all = false;
        if (all) {
            send.Broadcast = true;
            return send;
        }
        for (var id = 0; id < MaximumPlayers; id++)
            if (id != LocalPlayerId && whisper[id] && playersById.TryGetValue(id, out var entity)) send.RecipientEntityIds.Add(entity);
        return send;
    }
}
