using System.Text;

namespace Devilution.Client.PresentationAssets;

internal enum NativeTextKey { A, C, X, V, Backspace, Delete, Left, Right, Home, End }

/**
 * TextInputState from legacy-native/ui/menu/text_input.hpp. The limit counts UTF-8 bytes as in native;
 * cursor and selection are UTF-16 indices that always sit on code point boundaries.
 */
internal sealed class NativeTextInputState
{
    private string value;

    public NativeTextInputState(string initial, int maxLength)
    {
        MaxLength = maxLength;
        value = TruncateUtf8(initial, maxLength);
        Cursor = value.Length;
    }

    public int MaxLength { get; }
    public string Value => value;
    public int Cursor { get; private set; }
    public int SelectionBegin { get; private set; }
    public int SelectionEnd { get; private set; }
    public bool Empty => value.Length == 0;
    public bool HasSelection => SelectionBegin != SelectionEnd;
    public string SelectedText => value.Substring(SelectionBegin, SelectionEnd - SelectionBegin);

    /** UiEdit::ApplyEdit copies at most maxLength - 1 bytes into the destination buffer. */
    public string Applied => TruncateUtf8(value, Math.Max(0, MaxLength - 1));

    public void Assign(string text)
    {
        value = TruncateUtf8(text, MaxLength);
        Cursor = value.Length;
    }

    public void Clear()
    {
        value = "";
        Cursor = 0;
    }

    public void Truncate(int length)
    {
        if (length >= value.Length) return;
        value = value[..length];
        Cursor = Math.Min(Cursor, value.Length);
    }

    public void EraseSelection()
    {
        value = value.Remove(SelectionBegin, SelectionEnd - SelectionBegin);
        Cursor = SelectionBegin;
        SelectionBegin = SelectionEnd = 0;
    }

    public void Type(string text)
    {
        if (HasSelection)
            EraseSelection();
        var prevSize = value.Length;
        var room = MaxLength - Encoding.UTF8.GetByteCount(value);
        value = value.Insert(Cursor, TruncateUtf8(text, Math.Max(0, room)));
        Cursor += value.Length - prevSize;
    }

    public void Backspace(bool word)
    {
        if (!HasSelection) {
            if (Cursor == 0) return;
            SelectionBegin = PrevPosition(word);
            SelectionEnd = Cursor;
        }
        EraseSelection();
    }

    public void Delete(bool word)
    {
        if (!HasSelection) {
            if (Cursor == value.Length) return;
            SelectionBegin = Cursor;
            SelectionEnd = NextPosition(word);
        }
        EraseSelection();
    }

    public void SetCursorToStart()
    {
        Cursor = 0;
        SelectionBegin = SelectionEnd = 0;
    }

    public void SetSelectCursorToStart()
    {
        if (!HasSelection)
            SelectionEnd = Cursor;
        else if (SelectionEnd == Cursor)
            SelectionEnd = SelectionBegin;
        SelectionBegin = Cursor = 0;
    }

    public void SetCursorToEnd()
    {
        Cursor = value.Length;
        SelectionBegin = SelectionEnd = 0;
    }

    public void SetSelectCursorToEnd()
    {
        if (!HasSelection)
            SelectionBegin = Cursor;
        else if (SelectionBegin == Cursor)
            SelectionBegin = SelectionEnd;
        SelectionEnd = Cursor = value.Length;
    }

    public void MoveCursorLeft(bool word)
    {
        SelectionBegin = SelectionEnd = 0;
        if (Cursor == 0) return;
        Cursor = PrevPosition(word);
    }

    public void MoveSelectCursorLeft(bool word)
    {
        if (Cursor == 0) return;
        var newPosition = PrevPosition(word);
        if (!HasSelection) {
            SelectionBegin = newPosition;
            SelectionEnd = Cursor;
        } else if (SelectionEnd == Cursor) {
            SelectionEnd = newPosition;
        } else {
            SelectionBegin = newPosition;
        }
        Cursor = newPosition;
    }

    public void MoveCursorRight(bool word)
    {
        SelectionBegin = SelectionEnd = 0;
        if (Cursor == value.Length) return;
        Cursor = NextPosition(word);
    }

    public void MoveSelectCursorRight(bool word)
    {
        if (Cursor == value.Length) return;
        var newPosition = NextPosition(word);
        if (!HasSelection) {
            SelectionBegin = Cursor;
            SelectionEnd = newPosition;
        } else if (SelectionBegin == Cursor) {
            SelectionBegin = newPosition;
        } else {
            SelectionEnd = newPosition;
        }
        Cursor = newPosition;
    }

    /**
     * SDL sends a letter both as SDL_KEYDOWN (where only Ctrl+A/C/X/V act) and as SDL_TEXTINPUT. A Godot key event
     * carries both, so without Ctrl these letter keys must still be typed after HandleKey.
     */
    public static bool AlsoTypes(NativeTextKey key, bool ctrl)
        => !ctrl && key is NativeTextKey.A or NativeTextKey.C or NativeTextKey.X or NativeTextKey.V;

    /** HandleInputEvent key handling from text_input.cpp. Typed characters arrive through Type. */
    public bool HandleKey(NativeTextKey key, bool ctrl, bool alt, bool shift,
        Func<string?>? readClipboard = null, Action<string>? writeClipboard = null)
    {
        var word = ctrl || alt;
        switch (key) {
        case NativeTextKey.A:
            if (ctrl) {
                SetCursorToStart();
                SetSelectCursorToEnd();
            }
            return true;
        case NativeTextKey.C:
            if (ctrl) writeClipboard?.Invoke(SelectedText);
            return true;
        case NativeTextKey.X:
            if (ctrl && writeClipboard is not null) {
                writeClipboard(SelectedText);
                EraseSelection();
            }
            return true;
        case NativeTextKey.V:
            if (ctrl && readClipboard?.Invoke() is { Length: > 0 } clipboard)
                Type(clipboard);
            return true;
        case NativeTextKey.Backspace:
            Backspace(word);
            return true;
        case NativeTextKey.Delete:
            Delete(word);
            return true;
        case NativeTextKey.Left:
            if (shift) MoveSelectCursorLeft(word); else MoveCursorLeft(word);
            return true;
        case NativeTextKey.Right:
            if (shift) MoveSelectCursorRight(word); else MoveCursorRight(word);
            return true;
        case NativeTextKey.Home:
            if (shift) SetSelectCursorToStart(); else SetCursorToStart();
            return true;
        case NativeTextKey.End:
            if (shift) SetSelectCursorToEnd(); else SetCursorToEnd();
            return true;
        default:
            return false;
        }
    }

    private static bool IsWordSeparator(char c)
    {
        var isAsciiWordChar = c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_';
        return c <= '\x7E' && !isAsciiWordChar;
    }

    private int PrevPosition(bool word)
    {
        var str = value[..Cursor];
        var pos = LastCodepointStart(str, str.Length);
        if (!word) return pos;
        while (pos > 0 && IsWordSeparator(str[pos]))
            pos = LastCodepointStart(str, pos);
        while (pos > 0) {
            var prevPos = LastCodepointStart(str, pos);
            if (IsWordSeparator(str[prevPos])) break;
            pos = prevPos;
        }
        return pos;
    }

    private int NextPosition(bool word)
    {
        var str = value[Cursor..];
        var pos = CodepointLength(str, 0);
        if (!word) return Cursor + pos;
        while (pos < str.Length && IsWordSeparator(str[pos]))
            pos += CodepointLength(str, pos);
        while (pos < str.Length) {
            pos += CodepointLength(str, pos);
            // The native buffer is NUL-terminated, and NUL is a separator.
            if (pos >= str.Length || IsWordSeparator(str[pos])) break;
        }
        return Cursor + pos;
    }

    private static int LastCodepointStart(string text, int end)
        => end >= 2 && char.IsLowSurrogate(text[end - 1]) && char.IsHighSurrogate(text[end - 2]) ? end - 2 : Math.Max(0, end - 1);

    private static int CodepointLength(string text, int index)
        => index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;

    /** TruncateUtf8: the longest prefix of whole code points that fits in maxBytes UTF-8 bytes. */
    internal static string TruncateUtf8(string text, int maxBytes)
    {
        var bytes = 0;
        var end = 0;
        foreach (var rune in text.EnumerateRunes()) {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes) break;
            end += rune.Utf16SequenceLength;
        }
        return text[..end];
    }

    /** UiValidPlayerName from diabloui.cpp. */
    internal static bool ValidPlayerName(string name, int playerNameLength = 32)
    {
        if (name.Length == 0) return false;
        if (Encoding.UTF8.GetByteCount(name) > playerNameLength) return false;
        if (name.IndexOfAny(",<>%&\\\"?*#/: ".ToCharArray()) >= 0) return false;
        if (name.Any(c => c is < '\x20' or > '\x7E')) return false;
        string[] bannedNames = ["gvdl", "dvou", "tiju", "cjudi", "bttipmf", "ojhhfs", "cmj{{bse", "benjo"];
        var shifted = new string(name.Select(c => (char)(c + 1)).ToArray());
        return !bannedNames.Any(banned => shifted.Contains(banned, StringComparison.Ordinal));
    }
}
