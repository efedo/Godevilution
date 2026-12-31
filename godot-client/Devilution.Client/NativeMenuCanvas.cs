using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/**
 * The 640x480 DiabloUI surface: renders native menu elements (UiRenderItems) and routes keys, wheel and
 * mouse buttons through NativeMenuNavigation (UiFocusNavigation). Popups stack above the menu below them.
 * The owner scales this control; all coordinates here are native UI pixels.
 */
internal sealed partial class NativeMenuCanvas : Control
{
    private readonly NativeMenuLayers layers = new();
    // GetMenuHeldUpDownAction's repeater lives on across screens, so a held direction keeps its pace.
    private readonly NativeAxisRepeater padRepeater = new();
    private readonly NativeMenuFade fade = new();
    private int padDevice;
    // ControlDevice: the cursor shows only while the keyboard and mouse are in use.
    private bool padInUse;
    private bool covered;
    private NativeMenuPainter painter = null!;

    /** MenuMove and MenuSelect; the owner plays them through NativeInterfaceAudio.Effect. */
    public Action<NativeInterfaceCue>? InterfaceCue { get; set; }
    public Func<string?>? ReadClipboard { get; set; }
    public Action<string>? WriteClipboard { get; set; }
    public NativeMenuNavigation? Navigation => layers.Navigation;
    /** Any input while visible; the main menu restarts its attract timeout (mainmenu_restart_repintro). */
    public Action? Activity { get; set; }
    /** UiPollAndRender's eventHandler: sees input before the navigation; true consumes it. Open clears it. */
    public Func<InputEvent, bool>? EventHandler { get; set; }
    /** True while a screen drawn over the canvas (a startup or attract movie) owns the input. */
    public Func<bool>? InputSuspended { get; set; }
    /** Input the owner handles above every screen (the interface switch); it passes unless a text field is active. */
    public Func<InputEvent, bool>? PassThrough { get; set; }
    /** True while an opaque screen (credits) hides the canvas; it fades in again afterwards, as native reloads it. */
    public Func<bool>? Covered { get; set; }
    internal NativeMenuPainter Painter => painter;
    /** The last drawn frame was still coming up from black. */
    internal bool Fading { get; private set; }

    public override void _Ready()
    {
        painter ??= new NativeMenuPainter(new NativeUiAssets());
        Size = new(NativeMenuCanvasLayout.Width, NativeMenuCanvasLayout.Height);
        TextureFilter = TextureFilterEnum.Nearest;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
    }

    /** Lets several canvases share one cached pack. */
    internal void UseAssets(NativeUiAssets assets) => painter = new NativeMenuPainter(assets);

    /** UiInitList for a new screen. Throws when the pack lacks any art the elements need. */
    public NativeMenuNavigation Open(IReadOnlyList<NativeMenuElement> elements, string palette, Action<int>? focus,
        Action<int>? select, Action? escape, bool itemsWraps = false, Func<bool>? yesNo = null, int selectedItem = 0)
    {
        layers.Clear();
        EventHandler = null;
        fade.Open(elements.OfType<NativeMenuImage>().FirstOrDefault(image => image.Sheet != NativeMenuCanvasLayout.Logo)
            is { Rect: { X: 0, Y: 0 } } background ? background.Sheet : "");
        return Push(elements, palette, focus, select, escape, itemsWraps, yesNo, selectedItem, playSounds: true);
    }

    /** A dialog drawn over the current layers, as with renderBehind. */
    public NativeMenuNavigation Push(IReadOnlyList<NativeMenuElement> elements, string palette, Action<int>? focus,
        Action<int>? select, Action? escape, bool itemsWraps = false, Func<bool>? yesNo = null, int selectedItem = 0,
        bool playSounds = true)
    {
        painter ??= new NativeMenuPainter(new NativeUiAssets());
        painter.RequireArt(NativeMenuArt.Missing(elements, painter.FrameCount));
        foreach (var bar in elements.OfType<NativeMenuScrollbar>()) {
            bar.ArrowHeight = painter.FrameSize(NativeMenuArt.ScrollBarArrow, 0).Height;
            bar.ThumbHeight = painter.FrameSize(NativeMenuArt.ScrollBarThumb, 0).Height;
        }
        var navigation = new NativeMenuNavigation(elements, focus, select, escape, itemsWraps, yesNo, selectedItem,
            playSounds ? cue => InterfaceCue?.Invoke(cue) : null);
        layers.Push(elements, navigation, palette);
        Show();
        QueueRedraw();
        return navigation;
    }

    public void Pop()
    {
        if (!layers.Pop()) Hide();
        QueueRedraw();
    }

    public void CloseAll()
    {
        layers.Clear();
        fade.Restart();
        Hide();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTranslationChanged) painter?.RefreshLanguage();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        QueueRedraw();
        var hidden = InputSuspended?.Invoke() == true || Covered?.Invoke() == true;
        if (hidden) fade.Restart();
        covered = hidden;
        if (hidden || layers.InputTarget(IsVisibleInTree()) is not { } navigation) return;
        // UiPollAndRender: HandleMenuAction(GetMenuHeldUpDownAction()), for the left stick and the D-pad.
        var (dx, dy) = GodotClientBindings.PadUiDirection(padDevice);
        var (_, y) = padRepeater.Get(dx, dy, (long)Time.GetTicksMsec());
        if (y == 0) return;
        Activity?.Invoke();
        navigation.HandleAction(y < 0 ? NativeMenuAction.Up : NativeMenuAction.Down);
    }

    public override void _Draw()
    {
        // UiClearScreen: black under art that does not cover the surface.
        DrawRect(new Rect2(0, 0, NativeMenuCanvasLayout.Width, NativeMenuCanvasLayout.Height), Colors.Black);
        var ticks = Time.GetTicksMsec();
        // Indexed loops: foreach over IReadOnlyList would allocate an enumerator every frame.
        for (var layer = 0; layer < layers.Count; layer++) {
            var (elements, navigation, palette) = layers[layer];
            painter.Palette = palette;
            for (var i = 0; i < elements.Count; i++)
                Render(elements[i], navigation, ticks);
        }
        // DrawMouse, in the UI's own pixels and under the fade like everything else.
        if (!padInUse && !covered && painter.FrameCount(NativeMenuCanvasLayout.Cursor) > 0) {
            var mouse = ClientPointer.In(this);
            painter.DrawSprite(this, NativeMenuCanvasLayout.Cursor, 0, (int)Math.Floor(mouse.X), (int)Math.Floor(mouse.Y));
        }
        var darkness = fade.Darkness(ticks);
        Fading = darkness > 0;
        if (Fading)
            DrawRect(new Rect2(0, 0, NativeMenuCanvasLayout.Width, NativeMenuCanvasLayout.Height), new Color(0, 0, 0, darkness / 256f));
    }

    private void Render(NativeMenuElement element, NativeMenuNavigation navigation, ulong ticks)
    {
        if (element.IsHidden) return;
        const int w = NativeMenuCanvasLayout.Width, h = NativeMenuCanvasLayout.Height;
        switch (element) {
        case NativeMenuImage image: {
            var frame = image.CurrentFrame(ticks);
            var (width, _) = painter.FrameSize(image.Sheet, frame);
            painter.DrawSprite(this, image.Sheet, frame, image.X(width), image.Rect.Y, clipRight: image.ClipRight);
            break;
        }
        case NativeMenuArtText text:
            painter.DrawText(this, text.Text, text.Rect, text.Flags, w, h, text.Spacing, text.LineHeight, ticks: ticks);
            break;
        case NativeMenuDialogText text:
            painter.DrawText(this, text.Text, text.Rect, text.DrawFlags, w, h, ticks: ticks);
            break;
        case NativeMenuArtTextButton button:
            painter.DrawText(this, button.Text, button.Rect, button.Flags, w, h, ticks: ticks);
            break;
        case NativeMenuButton button: {
            var sheet = painter.FrameCount(NativeMenuArt.ButtonClx) >= 2 ? NativeMenuArt.ButtonClx : NativeMenuArt.ButtonPcx;
            painter.DrawSprite(this, sheet, button.IsPressed ? 1 : 0, button.Rect.X, button.Rect.Y, null,
                button.Rect.Right, button.Rect.Bottom);
            painter.DrawText(this, button.Text, button.TextRect, NativeMenuButton.TextFlags, w, h, ticks: ticks);
            break;
        }
        case NativeMenuList list:
            RenderList(list, navigation, ticks);
            break;
        case NativeMenuScrollbar bar:
            RenderScrollbar(bar, navigation);
            break;
        case NativeMenuEdit edit:
            DrawSelector(edit.Rect, ticks);
            painter.DrawText(this, edit.State.Value, edit.TextRect, edit.Flags, w, h, cursorPosition: edit.State.Cursor,
                highlightBegin: edit.State.SelectionBegin, highlightEnd: edit.State.SelectionEnd, ticks: ticks);
            break;
        }
    }

    /** DrawSelector: one spinner at each end, vertically centred in the rectangle. */
    private void DrawSelector(NativeUiRect rect, ulong ticks)
    {
        var sheet = NativeMenuAnimation.FocusSheet(rect.Height);
        var frame = NativeMenuAnimation.FocusFrame(ticks, painter.FrameCount(sheet));
        var (width, height) = painter.FrameSize(sheet, frame);
        var y = rect.Y + (rect.Height - height) / 2;
        painter.DrawSprite(this, sheet, frame, rect.X, y);
        painter.DrawSprite(this, sheet, frame, rect.X + rect.Width - width, y);
    }

    private void RenderList(NativeMenuList list, NativeMenuNavigation navigation, ulong ticks)
    {
        var selectorWidth = painter.FrameSize(NativeMenuAnimation.FocusSheet(list.ItemHeight), 0).Width;
        for (var i = navigation.ListOffset; i < list.Items.Count && i - navigation.ListOffset < navigation.ListViewportSize; i++) {
            var row = i - navigation.ListOffset;
            if (i == navigation.SelectedItem)
                DrawSelector(list.ItemRect(row), ticks);
            var rect = list.TextRect(row, selectorWidth);
            var flags = list.ItemFlags(i);
            if (NativeUiFonts.Has(flags, NativeUiFlags.ElementHidden)) continue;
            if (list.Items[i].Segments is { } segments) {
                RenderSegments(segments, list.Items[i].Text, rect, flags, list.Spacing, ticks);
                continue;
            }
            var text = painter.TruncateToWidth(list.Items[i].Text, rect.Width, NativeUiFonts.Size(flags));
            painter.DrawText(this, text, rect, flags, NativeMenuCanvasLayout.Width, NativeMenuCanvasLayout.Height, list.Spacing,
                ticks: ticks);
        }
    }

    /** DrawStringWithColors on one line: each part in its colour, the whole aligned as one string. */
    private void RenderSegments(IReadOnlyList<(string Text, NativeUiFlags Color)> segments, string whole, NativeUiRect rect,
        NativeUiFlags flags, int spacing, ulong ticks)
    {
        var metrics = painter.Metrics(NativeUiFonts.Size(flags));
        var x = NativeUiTextLayout.LineStartX(flags, rect, NativeUiTextLayout.LineWidth(whole, metrics, spacing));
        var plain = flags & ~(NativeMenuSegments.ColorMask | NativeUiFlags.AlignCenter | NativeUiFlags.AlignRight);
        foreach (var (text, color) in segments) {
            painter.DrawText(this, text, new NativeUiRect(x, rect.Y, rect.X + rect.Width - x, rect.Height), plain | color,
                NativeMenuCanvasLayout.Width, NativeMenuCanvasLayout.Height, spacing, ticks: ticks);
            x += NativeMenuSegments.Advance(text, metrics, spacing);
        }
    }

    private void RenderScrollbar(NativeMenuScrollbar bar, NativeMenuNavigation navigation)
    {
        var tileHeight = painter.FrameSize(NativeMenuArt.ScrollBarBackground, 0).Height;
        var bottom = bar.DownArrowRect.Y;
        var top = bar.Rect.Y + bar.ArrowHeight;
        for (var y = top; tileHeight > 0 && y < bottom; y += tileHeight)
            painter.DrawSprite(this, NativeMenuArt.ScrollBarBackground, 0, bar.Rect.X, y, null,
                bar.Rect.X + NativeMenuScrollbar.BackgroundWidth, bottom);
        var up = navigation.UpArrowPressed ? NativeMenuScrollbar.UpActiveFrame : NativeMenuScrollbar.UpFrame;
        var down = navigation.DownArrowPressed ? NativeMenuScrollbar.DownActiveFrame : NativeMenuScrollbar.DownFrame;
        painter.DrawSprite(this, NativeMenuArt.ScrollBarArrow, up, bar.UpArrowRect.X, bar.UpArrowRect.Y, null,
            bar.Rect.X + NativeMenuScrollbar.ArrowWidth);
        painter.DrawSprite(this, NativeMenuArt.ScrollBarArrow, down, bar.DownArrowRect.X, bar.DownArrowRect.Y, null,
            bar.Rect.X + NativeMenuScrollbar.ArrowWidth);
        if (navigation.SelectedItemMax > 0) {
            var thumb = bar.ThumbRect(navigation.SelectedItem, navigation.SelectedItemMax + 1);
            painter.DrawSprite(this, NativeMenuArt.ScrollBarThumb, 0, thumb.X, thumb.Y);
        }
    }

    public override void _Input(InputEvent input)
    {
        ObserveDevice(input);
        // A hidden CanvasLayer neither clears Visible nor stops _Input, so check the whole tree.
        if (layers.InputTarget(IsVisibleInTree()) is not { } navigation || InputSuspended?.Invoke() == true) return;
        Activity?.Invoke();
        if (NativeInterfaceSwitch.PassesThroughMenu(navigation.TextInput is not null, PassThrough?.Invoke(input) == true)) return;
        if (EventHandler?.Invoke(input) == true || HandleInput(navigation, input))
            GetViewport().SetInputAsHandled();
    }

    /** DetectInputMethod: the last device used, and the pad whose held direction moves the focus. */
    private void ObserveDevice(InputEvent input)
    {
        switch (input) {
        case InputEventJoypadButton { Pressed: true } or InputEventJoypadMotion { AxisValue: > 0.4f or < -0.4f }:
            padDevice = input.Device;
            padInUse = true;
            break;
        case InputEventKey { Pressed: true } or InputEventMouse:
            padInUse = false;
            break;
        }
    }

    /** UiFocusNavigation: menu actions first, then the wheel, then text input, then item mouse events. */
    private bool HandleInput(NativeMenuNavigation navigation, InputEvent input)
    {
        switch (input) {
        case InputEventKey { Pressed: true } key:
            if (MenuKey(key.Keycode) is { } menuKey) {
                var action = NativeMenuInput.Action(menuKey, key.ShiftPressed, key.AltPressed, navigation.TextInput is not null);
                if (navigation.HandleAction(action)) return true;
            }
            if (navigation.TextInput is { } text) {
                var ctrl = key.CtrlPressed || key.MetaPressed;
                if (TextKey(key.Keycode) is { } textKey) {
                    var handled = text.HandleKey(textKey, ctrl, key.AltPressed, key.ShiftPressed, ReadClipboard, WriteClipboard);
                    if (!NativeTextInputState.AlsoTypes(textKey, ctrl)) return handled;
                }
                if (!ctrl && !key.AltPressed && key.Unicode >= ' ') {
                    text.Type(char.ConvertFromUtf32((int)key.Unicode));
                    return true;
                }
            }
            return true;
        case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown }:
            // The held-direction repeater moves the focus, including for this first press.
            return true;
        case InputEventJoypadButton { Pressed: true } pad when PadButton(pad.ButtonIndex) is { } button:
            navigation.HandleAction(NativeMenuInput.Action(button));
            return true;
        case InputEventMouseButton mouse: {
            var local = MakeInputLocal(mouse) as InputEventMouseButton ?? mouse;
            var x = (int)local.Position.X;
            var y = (int)local.Position.Y;
            if (mouse.Pressed && mouse.ButtonIndex == MouseButton.Xbutton1)
                return navigation.HandleAction(NativeMenuAction.Back);
            if (mouse.Pressed && mouse.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown) {
                navigation.Wheel(mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                return true;
            }
            if (mouse.ButtonIndex != MouseButton.Left) return false;
            if (mouse.Pressed) navigation.MouseDown(x, y);
            else navigation.MouseUp(x, y, Time.GetTicksMsec(), mouse.DoubleClick ? 2 : 1);
            return true;
        }
        default:
            return false;
        }
    }

    private static NativeMenuKey? MenuKey(Key key) => key switch {
        Key.Up => NativeMenuKey.Up,
        Key.Down => NativeMenuKey.Down,
        Key.Tab => NativeMenuKey.Tab,
        Key.Pageup => NativeMenuKey.PageUp,
        Key.Pagedown => NativeMenuKey.PageDown,
        Key.Enter => NativeMenuKey.Return,
        Key.KpEnter => NativeMenuKey.KeypadEnter,
        Key.Space => NativeMenuKey.Space,
        Key.Delete => NativeMenuKey.Delete,
        Key.Left => NativeMenuKey.Left,
        Key.Right => NativeMenuKey.Right,
        Key.Escape => NativeMenuKey.Escape,
        _ => null,
    };

    private static NativeTextKey? TextKey(Key key) => key switch {
        Key.A => NativeTextKey.A,
        Key.C => NativeTextKey.C,
        Key.X => NativeTextKey.X,
        Key.V => NativeTextKey.V,
        Key.Backspace => NativeTextKey.Backspace,
        Key.Delete => NativeTextKey.Delete,
        Key.Left => NativeTextKey.Left,
        Key.Right => NativeTextKey.Right,
        Key.Home => NativeTextKey.Home,
        Key.End => NativeTextKey.End,
        _ => null,
    };

    private static NativeMenuPadButton? PadButton(JoyButton button) => button switch {
        JoyButton.A => NativeMenuPadButton.A,
        JoyButton.B => NativeMenuPadButton.B,
        JoyButton.X => NativeMenuPadButton.X,
        JoyButton.Start => NativeMenuPadButton.Start,
        JoyButton.Back => NativeMenuPadButton.Back,
        JoyButton.DpadUp => NativeMenuPadButton.DpadUp,
        JoyButton.DpadDown => NativeMenuPadButton.DpadDown,
        JoyButton.DpadLeft => NativeMenuPadButton.DpadLeft,
        JoyButton.DpadRight => NativeMenuPadButton.DpadRight,
        JoyButton.LeftShoulder => NativeMenuPadButton.LeftShoulder,
        JoyButton.RightShoulder => NativeMenuPadButton.RightShoulder,
        _ => null,
    };
}
