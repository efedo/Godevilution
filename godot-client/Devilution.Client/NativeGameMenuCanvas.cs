using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/**
 * gmenu_draw over the game view: the data/diabsmal logo, font 46 items with spacing 2, data/pentspin spinners and
 * the optbar/option sliders. The owner forwards input through HandleInput, before its own game keys, as
 * gmenu_presskeys and gmenu_left_mouse run first in native. Coordinates are screen pixels of the game surface.
 */
internal sealed partial class NativeGameMenuCanvas : Control
{
    private readonly NativeGameMenuLogoClock logoClock = new();
    private NativeMenuPainter painter = null!;
    private NativeGameMenu menu = null!;
    private readonly NativeAxisRepeater padRepeater = new();
    private int padDevice;

    public Action<NativeInterfaceCue>? InterfaceCue { get; set; }
    public NativeGameMenu Menu => menu;
    /** gmenu_draw_pause draws "Pause" when the game is paused and no menu is open. */
    public bool Paused { get; set; }
    public string PauseText { get; set; } = "Pause";

    public override void _Ready()
    {
        painter ??= new NativeMenuPainter(new NativeUiAssets()) { InGame = true };
        menu ??= new NativeGameMenu(text => NativeUiTextLayout.LineWidth(text, painter.Metrics(46), NativeGameMenu.TextSpacing),
            cue: cue => InterfaceCue?.Invoke(cue));
        TextureFilter = TextureFilterEnum.Nearest;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    internal void UseAssets(NativeUiAssets assets) => painter = new NativeMenuPainter(assets) { InGame = true };

    /** gmenu_set_items with the level palette. Throws when the pack lacks gmenu art. */
    public void SetItems(IReadOnlyList<NativeGameMenuItem>? items, string palette, int screenWidth, int mainPanelY,
        Action? currentOption = null)
    {
        Prepare(palette, screenWidth, mainPanelY);
        menu.SetItems(items, currentOption);
    }

    /** The surface for gmenu_set_items: art check, palette and size; the owner then sets the items on Menu. */
    public void Prepare(string palette, int screenWidth, int mainPanelY)
    {
        if (menu is null) _Ready();
        painter.RequireArt(NativeMenuArt.MissingGameMenu(painter.FrameCount));
        painter.Palette = palette;
        menu.ScreenWidth = screenWidth;
        menu.MainPanelY = mainPanelY;
        logoClock.Reset();
        Size = new(screenWidth, NativeMenuCanvasLayout.Height);
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged) painter?.RefreshLanguage();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (menu?.IsActive == true || Paused) QueueRedraw();
        if (menu?.IsActive != true || !IsVisibleInTree()) return;
        var (dx, dy) = GodotClientBindings.PadUiDirection(padDevice);
        var (x, y) = padRepeater.Get(dx, dy, (long)Time.GetTicksMsec());
        menu.Move(x, y);
    }

    public override void _Draw()
    {
        if (menu is null) return;
        var ticks = Time.GetTicksMsec();
        if (Paused && !menu.IsActive)
            painter.DrawText(this, PauseText, menu.PauseRect, NativeGameMenu.PauseFlags, menu.ScreenWidth,
                NativeMenuCanvasLayout.Height, NativeGameMenu.TextSpacing, ticks: ticks);
        if (!menu.IsActive) return;
        menu.Refresh();
        var logoFrame = logoClock.Advance(ticks, painter.FrameCount(NativeGameMenu.LogoSheet));
        var (logoWidth, _) = painter.FrameSize(NativeGameMenu.LogoSheet, logoFrame);
        painter.DrawClx(this, NativeGameMenu.LogoSheet, logoFrame, menu.Logo(logoWidth));
        for (var i = 0; i < menu.Items.Count; i++) {
            var item = menu.Items[i];
            if (item.IsSlider) {
                painter.DrawClx(this, NativeGameMenu.OptionBarSheet, 0, menu.OptionBar(i));
                painter.Fill(this, menu.SliderFill(i), NativeGameMenu.SliderFillColor);
                painter.DrawClx(this, NativeGameMenu.OptionMarkerSheet, 0, menu.SliderMarker(i));
            }
            painter.DrawText(this, item.Text, menu.TextRect(i), NativeGameMenu.TextFlags(item), menu.ScreenWidth,
                NativeMenuCanvasLayout.Height, NativeGameMenu.TextSpacing, ticks: ticks);
            if (i == menu.Current) {
                var frame = NativeMenuAnimation.PentSpinFrame(ticks);
                var (left, right) = menu.Spinners(i);
                painter.DrawClx(this, NativeGameMenu.SpinnerSheet, frame, left);
                painter.DrawClx(this, NativeGameMenu.SpinnerSheet, frame, right);
            }
        }
    }

    /** Returns true when the menu consumed the event. Mouse positions are local to this control. */
    public bool HandleInput(InputEvent input)
    {
        // The owner's layer can hide without clearing Visible here, so check the whole tree.
        if (menu is null || !IsVisibleInTree()) return false;
        switch (input) {
        case InputEventKey { Pressed: true } key:
            return menu.PressKey(key.Keycode switch {
                Key.Enter => NativeGameMenuKey.Return,
                Key.KpEnter => NativeGameMenuKey.KeypadEnter,
                Key.Escape => NativeGameMenuKey.Escape,
                Key.Space => NativeGameMenuKey.Space,
                Key.Left => NativeGameMenuKey.Left,
                Key.Right => NativeGameMenuKey.Right,
                Key.Up => NativeGameMenuKey.Up,
                Key.Down => NativeGameMenuKey.Down,
                _ => NativeGameMenuKey.Other,
            });
        case InputEventJoypadMotion stick:
            if (Math.Abs(stick.AxisValue) > 0.4f) padDevice = stick.Device;
            return true;
        case InputEventJoypadButton pad:
            padDevice = pad.Device;
            // TranslateControllerButtonToGameMenuKey; the held direction moves the focus by itself.
            return !pad.Pressed || menu.PressKey(NativeGameMenu.PadKey(pad.ButtonIndex switch {
                JoyButton.A => NativeMenuPadButton.A,
                JoyButton.B => NativeMenuPadButton.B,
                JoyButton.Y => NativeMenuPadButton.Y,
                JoyButton.Back => NativeMenuPadButton.Back,
                JoyButton.Start => NativeMenuPadButton.Start,
                _ => (NativeMenuPadButton?)null,
            }));
        case InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse: {
            var local = MakeInputLocal(mouse) as InputEventMouseButton ?? mouse;
            return menu.LeftMouse(mouse.Pressed, (int)local.Position.X, (int)local.Position.Y);
        }
        case InputEventMouseMotion motion: {
            var local = MakeInputLocal(motion) as InputEventMouseMotion ?? motion;
            return menu.MouseMove((int)local.Position.X);
        }
        default:
            return false;
        }
    }
}
