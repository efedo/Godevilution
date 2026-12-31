namespace Devilution.Client.PresentationAssets;

/** A ClxDraw position: X is the left edge and Bottom the last sprite row. */
internal readonly record struct NativeClxAnchor(int X, int Bottom)
{
    public int Top(int spriteHeight) => Bottom - spriteHeight + 1;
}

internal enum NativeGameMenuKey { Return, KeypadEnter, Escape, Space, Left, Right, Up, Down, Other }

/** TMenuItem from legacy-native/ui/menu_framework.h: dwFlags holds enable, slider, step and step count. */
internal sealed class NativeGameMenuItem(string text, Action<bool> activate, uint flags = NativeGameMenuItem.EnabledFlag)
{
    internal const uint SliderFlag = 0x40000000;
    internal const uint EnabledFlag = 0x80000000;

    public uint Flags { get; set; } = flags;
    public string Text { get; set; } = text;

    /** fnMenu: true for activation, false after a slider change. */
    public void Activate(bool activated) => activate(activated);

    public bool Enabled {
        get => (Flags & EnabledFlag) != 0;
        set => Flags = value ? Flags | EnabledFlag : Flags & ~EnabledFlag;
    }

    public bool IsSlider => (Flags & SliderFlag) != 0;

    public int SliderStep {
        get => (int)(Flags & 0xFFF);
        set => Flags = (Flags & 0xFFFFF000) | (uint)(ushort)value;
    }

    /** setSliderSteps ORs into the field; gmenu_slider_steps clears it first. */
    public int SliderSteps {
        get => (int)((Flags & 0xFFF000) >> 12);
        set => Flags |= ((uint)value << 12) & 0xFFF000;
    }
}

/**
 * The in-game menu of legacy-native/ui/menu_framework.cpp: data/diabsmal logo, font 46 gold text with spacing 2,
 * data/pentspin spinners, data/optbar and data/option sliders. Coordinates are screen pixels.
 */
internal sealed class NativeGameMenu
{
    internal const int SliderItemWidth = 490;
    internal const int SliderValueBoxLeft = 16 + SliderItemWidth / 2;
    internal const int SliderValueBoxWidth = 287;
    internal const int SliderValueBorderWidth = 2;
    internal const int SliderValueLeft = SliderValueBoxLeft + SliderValueBorderWidth;
    internal const int SliderValueWidth = SliderValueBoxWidth - 2 * SliderValueBorderWidth;
    internal const int SliderValueHeight = 29;
    internal const int SliderValuePaddingTop = 10;
    internal const int SliderMarkerWidth = 27;
    internal const int SliderFillMin = SliderMarkerWidth / 2;
    internal const int SliderFillMax = SliderValueWidth - SliderMarkerWidth / 2 - 1;
    internal const int GMenuTop = 117;
    internal const int GMenuItemHeight = 45;
    internal const int SliderFillColor = 205;
    internal const int TextSpacing = 2;
    internal const NativeUiFlags TextSize = NativeUiFlags.FontSize46;
    internal const string LogoSheet = "data/diabsmal";
    internal const string SpinnerSheet = "data/pentspin";
    internal const string OptionBarSheet = "data/optbar";
    internal const string OptionMarkerSheet = "data/option";

    private readonly Func<string, int> lineWidth;
    private readonly Action<NativeInterfaceCue>? cue;
    private IReadOnlyList<NativeGameMenuItem> items = [];
    private Action? currentOption;

    /** lineWidth is GetLineWidth(text, GameFont46, 2) for the current language. */
    public NativeGameMenu(Func<string, int> lineWidth, int screenWidth = 640, int mainPanelY = 352,
        Action<NativeInterfaceCue>? cue = null)
    {
        this.lineWidth = lineWidth;
        this.cue = cue;
        ScreenWidth = screenWidth;
        MainPanelY = mainPanelY;
    }

    public int ScreenWidth { get; set; }
    /** GetMainPanel().position.y: clicks at or below it belong to the panel. */
    public int MainPanelY { get; set; }
    public int UiX => (ScreenWidth - NativeMenuCanvasLayout.Width) / 2;
    public int UiY { get; set; }
    public IReadOnlyList<NativeGameMenuItem> Items => items;
    public int Current { get; private set; } = -1;
    public bool IsActive => items.Count > 0;
    public bool IsDraggingSlider { get; private set; }
    /** SaveOptions when the menu closes (gmenu_set_items with no items). */
    public Action? OptionsSaved { get; set; }

    /**
     * gmenu_set_items: the current-option function runs once now and again on every draw (Refresh), then the menu
     * starts from the last item and moves down to the first enabled one. Closing saves the options.
     */
    public void SetItems(IReadOnlyList<NativeGameMenuItem>? menu, Action? currentOption = null)
    {
        IsDraggingSlider = false;
        items = menu ?? [];
        this.currentOption = menu is null ? null : currentOption;
        this.currentOption?.Invoke();
        Current = items.Count > 0 ? items.Count - 1 : -1;
        UpDown(true);
        if (menu is null) OptionsSaved?.Invoke();
    }

    /** gmenu_draw: gmenu_current_option before the items are drawn. */
    public void Refresh()
    {
        if (IsActive) currentOption?.Invoke();
    }

    public void Close() => SetItems(null);

    /** GmenuUpDown: wraps, skips disabled items, and plays MenuMove unless the search used every step. */
    public void UpDown(bool isDown)
    {
        if (Current < 0) return;
        IsDraggingSlider = false;
        var i = items.Count;
        while (i != 0) {
            i--;
            Current = isDown ? (Current + 1) % items.Count : (Current == 0 ? items.Count : Current) - 1;
            if (items[Current].Enabled) {
                if (i != 0) cue?.Invoke(NativeInterfaceCue.Focus);
                return;
            }
        }
    }

    public void LeftRight(bool isRight)
    {
        if (Current < 0) return;
        var item = items[Current];
        if (!item.IsSlider) return;
        var step = item.SliderStep;
        if (isRight) {
            if (step == item.SliderSteps) return;
            step++;
        } else {
            if (step == 0) return;
            step--;
        }
        item.SliderStep = step;
        item.Activate(false);
    }

    /** gmenu_presskeys: true when the menu consumed the key; Space is left for the game. */
    public bool PressKey(NativeGameMenuKey key)
    {
        if (!IsActive) return false;
        switch (key) {
        case NativeGameMenuKey.Return:
        case NativeGameMenuKey.KeypadEnter:
            if (items[Current].Enabled) {
                cue?.Invoke(NativeInterfaceCue.Focus);
                items[Current].Activate(true);
            }
            break;
        case NativeGameMenuKey.Escape:
            cue?.Invoke(NativeInterfaceCue.Focus);
            Close();
            break;
        case NativeGameMenuKey.Space:
            return false;
        case NativeGameMenuKey.Left: LeftRight(false); break;
        case NativeGameMenuKey.Right: LeftRight(true); break;
        case NativeGameMenuKey.Up: UpDown(false); break;
        case NativeGameMenuKey.Down: UpDown(true); break;
        }
        return true;
    }

    /** GameMenuMove: the held stick or D-pad direction, already limited by the repeater. */
    public void Move(int x, int y)
    {
        if (!IsActive) return;
        if (x != 0) LeftRight(x > 0);
        if (y != 0) UpDown(y > 0);
    }

    /** TranslateControllerButtonToGameMenuKey (game_controls.cpp). */
    internal static NativeGameMenuKey PadKey(NativeMenuPadButton? button) => button switch {
        NativeMenuPadButton.A or NativeMenuPadButton.Y => NativeGameMenuKey.Return,
        NativeMenuPadButton.B or NativeMenuPadButton.Back or NativeMenuPadButton.Start => NativeGameMenuKey.Escape,
        _ => NativeGameMenuKey.Other,
    };

    public int ItemWidth(NativeGameMenuItem item) => item.IsSlider ? SliderItemWidth : lineWidth(item.Text);

    /** gmenu_left_mouse */
    public bool LeftMouse(bool isDown, int mouseX, int mouseY)
    {
        if (!isDown) {
            if (!IsDraggingSlider) return false;
            IsDraggingSlider = false;
            return true;
        }
        if (!IsActive) return false;
        if (mouseY >= MainPanelY && !OverlapsMainPanel(mouseY)) return false;
        if (mouseY - (GMenuTop + UiY) < 0) return true;
        var i = (mouseY - (GMenuTop + UiY)) / GMenuItemHeight;
        if (i >= items.Count) return true;
        var item = items[i];
        if (!item.Enabled) return true;
        var w = ItemWidth(item);
        if (mouseX < ScreenWidth / 2 - w / 2) return true;
        if (mouseX > ScreenWidth / 2 + w / 2) return true;
        Current = i;
        cue?.Invoke(NativeInterfaceCue.Focus);
        if (item.IsSlider) {
            IsDraggingSlider = mouseX >= SliderValueLeft + UiX && mouseX < SliderValueLeft + SliderValueWidth + UiX;
            MouseMove(mouseX);
        } else {
            item.Activate(true);
        }
        return true;
    }

    /**
     * Native menus end above the main panel. Godevilution's Speed item gives Options a sixth row, which reaches over the
     * panel top; its Previous Menu row there still takes the click instead of the panel under it.
     */
    private bool OverlapsMainPanel(int mouseY) => mouseY < GMenuTop + UiY + items.Count * GMenuItemHeight;

    /** gmenu_on_mouse_move: the dragged fill maps linearly onto the raw step count. */
    public bool MouseMove(int mouseX)
    {
        if (!IsDraggingSlider) return false;
        var fill = Math.Clamp(mouseX - SliderValueLeft - UiX, SliderFillMin, SliderFillMax);
        var item = items[Current];
        item.SliderStep = item.SliderSteps * (fill - SliderFillMin) / (SliderFillMax - SliderFillMin);
        item.Activate(false);
        return true;
    }

    public int ItemY(int index) => 110 + UiY + index * GMenuItemHeight;

    public int ItemX(NativeGameMenuItem item) => (ScreenWidth - ItemWidth(item)) / 2;

    /** DrawString at Point {x, y}: unbounded height, ColorGold when enabled and ColorBlack when disabled. */
    public static NativeUiFlags TextFlags(NativeGameMenuItem item)
        => TextSize | (item.Enabled ? NativeUiFlags.ColorGold : NativeUiFlags.ColorBlack);

    public NativeUiRect TextRect(int index) => new(ItemX(items[index]), ItemY(index), ScreenWidth - ItemX(items[index]), 0);

    public NativeClxAnchor Logo(int logoWidth) => new((ScreenWidth - logoWidth) / 2, 102 + UiY);

    public (NativeClxAnchor Left, NativeClxAnchor Right) Spinners(int index)
    {
        var item = items[index];
        var x = ItemX(item);
        var y = ItemY(index);
        return (new(x - 54, y + 51), new(x + 4 + ItemWidth(item), y + 51));
    }

    public NativeClxAnchor OptionBar(int index) => new(SliderValueBoxLeft + UiX, ItemY(index) + 40);

    public static int SliderFillWidth(NativeGameMenuItem item)
    {
        var steps = Math.Max(item.SliderSteps, 2);
        return SliderFillMin + item.SliderStep * (SliderFillMax - SliderFillMin) / steps;
    }

    /** Filled with palette index 205. */
    public NativeUiRect SliderFill(int index)
        => new(SliderValueLeft + UiX, ItemY(index) + SliderValuePaddingTop, SliderFillWidth(items[index]), SliderValueHeight);

    public NativeClxAnchor SliderMarker(int index)
        => new(SliderValueLeft + SliderFillWidth(items[index]) - SliderMarkerWidth / 2 + UiX,
            ItemY(index) + SliderValuePaddingTop + SliderValueHeight - 1);

    /** gmenu_draw_pause: "Pause" centred above the main panel when no menu is open. */
    public NativeUiRect PauseRect => new(0, 0, ScreenWidth, MainPanelY);
    internal const NativeUiFlags PauseFlags = NativeUiFlags.FontSize46 | NativeUiFlags.ColorGold | NativeUiFlags.AlignCenter
        | NativeUiFlags.VerticalCenter;

    public static void SliderSet(NativeGameMenuItem item, int min, int max, int value)
    {
        var steps = Math.Max(item.SliderSteps, 2);
        item.SliderStep = ((max - min - 1) / 2 + (value - min) * steps) / (max - min);
    }

    public static int SliderGet(NativeGameMenuItem item, int min, int max)
    {
        var steps = Math.Max(item.SliderSteps, 2);
        return min + (item.SliderStep * (max - min) + (steps - 1) / 2) / steps;
    }

    public static void SliderSetSteps(NativeGameMenuItem item, int steps)
    {
        item.Flags &= 0xFF000FFF;
        item.SliderSteps = steps;
    }
}
