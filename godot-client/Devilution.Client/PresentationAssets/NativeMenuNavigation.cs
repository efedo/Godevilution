namespace Devilution.Client.PresentationAssets;

internal enum NativeMenuAction { None, Select, Back, Delete, Up, Down, PageUp, PageDown, Left, Right }

internal enum NativeMenuKey { Up, Down, Tab, PageUp, PageDown, Return, KeypadEnter, Space, Delete, Left, Right, Escape }

internal enum NativeMenuPadButton { A, B, X, Y, Start, Back, DpadUp, DpadDown, DpadLeft, DpadRight, LeftShoulder, RightShoulder }

/** GetMenuActions from legacy-native/controls/menu_controls.cpp. */
internal static class NativeMenuInput
{
    internal static NativeMenuAction Action(NativeMenuKey key, bool shift, bool alt, bool textInputActive) => key switch {
        NativeMenuKey.Up => NativeMenuAction.Up,
        NativeMenuKey.Down => NativeMenuAction.Down,
        NativeMenuKey.Tab => shift ? NativeMenuAction.Up : NativeMenuAction.Down,
        NativeMenuKey.PageUp => NativeMenuAction.PageUp,
        NativeMenuKey.PageDown => NativeMenuAction.PageDown,
        NativeMenuKey.Return => alt ? NativeMenuAction.None : NativeMenuAction.Select,
        NativeMenuKey.KeypadEnter => NativeMenuAction.Select,
        NativeMenuKey.Space => textInputActive ? NativeMenuAction.None : NativeMenuAction.Select,
        NativeMenuKey.Delete => textInputActive ? NativeMenuAction.None : NativeMenuAction.Delete,
        NativeMenuKey.Left => textInputActive ? NativeMenuAction.None : NativeMenuAction.Left,
        NativeMenuKey.Right => textInputActive ? NativeMenuAction.None : NativeMenuAction.Right,
        NativeMenuKey.Escape => NativeMenuAction.Back,
        _ => NativeMenuAction.None,
    };

    internal static NativeMenuAction Action(NativeMenuPadButton button) => button switch {
        NativeMenuPadButton.A or NativeMenuPadButton.Start => NativeMenuAction.Select,
        NativeMenuPadButton.B or NativeMenuPadButton.Back => NativeMenuAction.Back,
        NativeMenuPadButton.X => NativeMenuAction.Delete,
        NativeMenuPadButton.DpadUp => NativeMenuAction.Up,
        NativeMenuPadButton.DpadDown => NativeMenuAction.Down,
        NativeMenuPadButton.DpadLeft => NativeMenuAction.Left,
        NativeMenuPadButton.DpadRight => NativeMenuAction.Right,
        NativeMenuPadButton.LeftShoulder => NativeMenuAction.PageUp,
        NativeMenuPadButton.RightShoulder => NativeMenuAction.PageDown,
        _ => NativeMenuAction.None,
    };
}

/**
 * UiInitList state and the focus, select, scroll and mouse rules of legacy-native/ui/menu/diabloui.cpp.
 * MenuMove plays as NativeInterfaceCue.Focus and MenuSelect as NativeInterfaceCue.Select.
 */
internal sealed class NativeMenuNavigation
{
    internal const ulong ListDoubleClickMilliseconds = 500;

    private readonly Action<int>? focus;
    private readonly Action<int>? select;
    private readonly Action? escape;
    private readonly Func<bool>? yesNo;
    private readonly Action<NativeInterfaceCue>? cue;
    private readonly bool allowEmptyTextInput;
    private int lastListClickIndex = -1;
    private ulong lastListClickTicks;

    public NativeMenuNavigation(IReadOnlyList<NativeMenuElement> items, Action<int>? focus, Action<int>? select, Action? escape,
        bool itemsWraps = false, Func<bool>? yesNo = null, int selectedItem = 0, Action<NativeInterfaceCue>? cue = null)
    {
        Items = items;
        this.focus = focus;
        this.select = select;
        this.escape = escape;
        this.yesNo = yesNo;
        this.cue = cue;
        ItemsWraps = itemsWraps;
        SelectedItem = selectedItem;
        focus?.Invoke(selectedItem);

        NativeMenuScrollbar? scrollbar = null;
        foreach (var item in items) {
            switch (item) {
            case NativeMenuEdit edit:
                Edit = edit;
                allowEmptyTextInput = edit.AllowEmpty;
                TextInput = edit.State;
                break;
            case NativeMenuList list:
                SelectedItemMax = Math.Max(list.Items.Count - 1, 0);
                ListViewportSize = list.ViewportSize;
                List = list;
                if (selectedItem <= SelectedItemMax && list.Items.Count > selectedItem
                    && NativeUiFonts.Has(list.Items[selectedItem].Flags, NativeUiFlags.NeedsNextElement))
                    AdjustListOffset(selectedItem + 1);
                break;
            case NativeMenuScrollbar bar:
                scrollbar = bar;
                break;
            }
        }
        AdjustListOffset(selectedItem);
        Scrollbar = scrollbar;
        if (scrollbar is not null) {
            if (ListViewportSize >= SelectedItemMax + 1) scrollbar.Hide();
            else scrollbar.Show();
        }
    }

    public IReadOnlyList<NativeMenuElement> Items { get; }
    public NativeMenuList? List { get; }
    public NativeMenuScrollbar? Scrollbar { get; }
    public NativeMenuEdit? Edit { get; }
    /** Non-null while SDL text input is active; Select and Back end it. */
    public NativeTextInputState? TextInput { get; private set; }
    public bool ItemsWraps { get; }
    public int SelectedItem { get; private set; }
    public int SelectedItemMax { get; }
    public int ListViewportSize { get; }
    public int ListOffset { get; private set; }
    public bool UpArrowPressed { get; private set; }
    public bool DownArrowPressed { get; private set; }

    private void AdjustListOffset(int itemIndex)
    {
        if (itemIndex >= ListOffset + ListViewportSize)
            ListOffset = Math.Max(0, itemIndex - (ListViewportSize - 1));
        if (itemIndex < ListOffset)
            ListOffset = itemIndex;
    }

    public void Focus(int itemIndex, bool checkUp, bool ignoreItemsWraps = false)
    {
        if (SelectedItem == itemIndex || List is null)
            return;
        AdjustListOffset(itemIndex);
        var item = List.Items[itemIndex];
        // An all-disabled list would spin forever in native too; stop after visiting every item twice.
        for (var guard = 0; NativeUiFonts.Has(item.Flags, NativeUiFlags.ElementHidden | NativeUiFlags.ElementDisabled)
            && guard <= 2 * List.Items.Count; guard++) {
            if (checkUp) {
                if (itemIndex > 0) itemIndex--;
                else if (ItemsWraps && !ignoreItemsWraps) itemIndex = SelectedItemMax;
                else checkUp = false;
            } else {
                if (itemIndex < SelectedItemMax) itemIndex++;
                else if (ItemsWraps && !ignoreItemsWraps) itemIndex = 0;
                else checkUp = true;
            }
            item = List.Items[itemIndex];
        }
        if (NativeUiFonts.Has(item.Flags, NativeUiFlags.NeedsNextElement))
            AdjustListOffset(itemIndex + 1);
        AdjustListOffset(itemIndex);
        SelectedItem = itemIndex;
        cue?.Invoke(NativeInterfaceCue.Focus);
        focus?.Invoke(itemIndex);
    }

    /** A direct SelectedItem assignment, as MainmenuEsc does: no focus callback and no sound. */
    public void SetSelectedItem(int itemIndex)
    {
        AdjustListOffset(itemIndex);
        SelectedItem = itemIndex;
    }

    public void FocusUp()
    {
        if (SelectedItem > 0) Focus(SelectedItem - 1, true);
        else if (ItemsWraps) Focus(SelectedItemMax, true);
    }

    public void FocusDown()
    {
        if (SelectedItem < SelectedItemMax) Focus(SelectedItem + 1, false);
        else if (ItemsWraps) Focus(0, false);
    }

    /** UiFocusPageUp mimics the slightly odd paging of the original game. */
    public void FocusPageUp()
    {
        if (ListOffset == 0) {
            Focus(0, true, true);
            return;
        }
        var relpos = SelectedItem - ListOffset;
        var prevPageStart = SelectedItem - relpos;
        prevPageStart = prevPageStart >= ListViewportSize ? prevPageStart - ListViewportSize : 0;
        AdjustListOffset(prevPageStart);
        Focus(ListOffset + relpos, true, true);
    }

    public void FocusPageDown()
    {
        if (ListOffset + ListViewportSize > SelectedItemMax) {
            Focus(SelectedItemMax, false, true);
            return;
        }
        var relpos = SelectedItem - ListOffset;
        var nextPageEnd = SelectedItem + (ListViewportSize - relpos - 1);
        nextPageEnd = nextPageEnd + ListViewportSize <= SelectedItemMax ? nextPageEnd + ListViewportSize : SelectedItemMax;
        AdjustListOffset(nextPageEnd);
        Focus(ListOffset + relpos, false, true);
    }

    /** HandleMenuAction: Left and Right are not list actions and fall through to the caller. */
    public bool HandleAction(NativeMenuAction action)
    {
        switch (action) {
        case NativeMenuAction.Select: Select(); return true;
        case NativeMenuAction.Up: FocusUp(); return true;
        case NativeMenuAction.Down: FocusDown(); return true;
        case NativeMenuAction.PageUp: FocusPageUp(); return true;
        case NativeMenuAction.PageDown: FocusPageDown(); return true;
        case NativeMenuAction.Delete: YesNo(); return true;
        case NativeMenuAction.Back:
            if (escape is null) return false;
            Escape();
            return true;
        default: return false;
        }
    }

    /** UiFocusNavigationSelect: MenuSelect plays even when an empty edit refuses the selection. */
    public void Select()
    {
        cue?.Invoke(NativeInterfaceCue.Select);
        if (TextInput is not null) {
            if (!allowEmptyTextInput && TextInput.Empty)
                return;
            Edit?.ApplyEdit();
            TextInput = null;
        }
        select?.Invoke(SelectedItem);
    }

    public void Escape()
    {
        cue?.Invoke(NativeInterfaceCue.Select);
        TextInput = null;
        escape?.Invoke();
    }

    public void YesNo()
    {
        if (yesNo is null) return;
        if (yesNo()) cue?.Invoke(NativeInterfaceCue.Select);
    }

    /** SDL mouse wheel: positive y focuses up. */
    public void Wheel(int y)
    {
        if (y > 0) FocusUp();
        else if (y < 0) FocusDown();
    }

    /** UiItemMouseEvents for a left button press. */
    public bool MouseDown(int x, int y) => MouseEvent(x, y, down: true, 0, 1);

    /** UiItemMouseEvents for a left button release, then the global release of lists, buttons and arrows. */
    public bool MouseUp(int x, int y, ulong ticks, int clicks = 1)
    {
        var handled = MouseEvent(x, y, down: false, ticks, clicks);
        UpArrowPressed = DownArrowPressed = false;
        foreach (var item in Items) {
            if (item is NativeMenuButton button) button.Release();
            else if (item is NativeMenuList list) list.Release();
        }
        return handled;
    }

    private bool MouseEvent(int x, int y, bool down, ulong ticks, int clicks)
    {
        foreach (var item in Items) {
            if (item.IsNotInteractive || !item.Rect.Contains(x, y)) continue;
            var handled = item switch {
                NativeMenuArtTextButton button => ArtTextButton(button, down),
                NativeMenuButton button => Button(button, down),
                NativeMenuList list => ListMouse(list, y, down, ticks, clicks),
                NativeMenuScrollbar bar => ScrollbarMouse(bar, x, y, down),
                _ => false,
            };
            if (handled) return true;
        }
        return false;
    }

    private static bool ArtTextButton(NativeMenuArtTextButton button, bool down)
    {
        if (down) return false;
        button.Activate();
        return true;
    }

    private static bool Button(NativeMenuButton button, bool down)
    {
        if (down) {
            button.Press();
            return true;
        }
        if (!button.IsPressed) return false;
        button.Activate();
        return true;
    }

    private bool ListMouse(NativeMenuList list, int y, bool down, ulong ticks, int clicks)
    {
        var index = list.IndexAt(y);
        if (down) {
            list.Press(index);
            return true;
        }
        if (!list.IsPressed(index))
            return false;

        index += ListOffset;
        var hasFocusCallback = focus is not null;
        var recentlyClickedSameItem = hasFocusCallback && lastListClickIndex == index
            && ticks - lastListClickTicks <= ListDoubleClickMilliseconds;
        var doubleClicked = recentlyClickedSameItem || clicks >= 2;
        lastListClickIndex = index;
        lastListClickTicks = ticks;

        if (hasFocusCallback && SelectedItem != index) {
            Focus(index, true);
            return true;
        }
        if (hasFocusCallback && !doubleClicked)
            return true;
        if (index >= list.Items.Count
            || NativeUiFonts.Has(list.Items[index].Flags, NativeUiFlags.ElementHidden | NativeUiFlags.ElementDisabled))
            return false;
        SelectedItem = index;
        Select();
        return true;
    }

    private bool ScrollbarMouse(NativeMenuScrollbar bar, int x, int y, bool down)
    {
        if (!down) {
            if (UpArrowPressed && bar.UpArrowRect.Contains(x, y)) {
                FocusUp();
                return true;
            }
            if (DownArrowPressed && bar.DownArrowRect.Contains(x, y)) {
                FocusDown();
                return true;
            }
            return false;
        }
        if (bar.BarRect.Contains(x, y)) {
            var thumb = bar.ThumbRect(SelectedItem, SelectedItemMax + 1);
            if (y < thumb.Y) FocusPageUp();
            else if (y > thumb.Y + thumb.Height) FocusPageDown();
            return true;
        }
        if (bar.UpArrowRect.Contains(x, y)) {
            UpArrowPressed = true;
            return true;
        }
        if (bar.DownArrowRect.Contains(x, y)) {
            DownArrowPressed = true;
            return true;
        }
        return false;
    }
}
