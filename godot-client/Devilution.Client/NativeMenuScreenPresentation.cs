using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

internal sealed partial class NativeMenuScreenPresentation : CanvasLayer
{
    private NativeUiAssets assets = null!;
    private Control scene = null!;
    private ColorRect shade = null!;
    internal Func<InputEvent, bool>? HelpToggleKey { get; set; }
    private TextureRect wide = null!, background = null!, logo = null!;
    private Control creditViewport = null!;
    private VBoxContainer creditLines = null!;
    private PanelContainer help = null!;
    private RichTextLabel helpText = null!;
    private Button back = null!;
    private NativeMenuScreen screen;
    /** The title, credits and support screens come up from black (UiFadeIn) while this is true. */
    internal Func<bool>? FadesIn { get; set; }
    private ColorRect fadeCover = null!;
    private NativeMenuFade? fade;
    private double elapsed;

    public override void _Ready()
    {
        Layer = 96;
        assets = new NativeUiAssets();
        shade = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        scene = new Control { Size = new(640, 480), TextureFilter = Control.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        shade.AddChild(scene);
        wide = AddTexture();
        background = AddTexture();
        logo = AddTexture();
        creditViewport = new Control { Position = new(0, 114), Size = new(640, 251), ClipContents = true,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        scene.AddChild(creditViewport);
        creditLines = new VBoxContainer { Size = new(578, 0), MouseFilter = Control.MouseFilterEnum.Ignore };
        creditLines.AddThemeConstantOverride("separation", 0);
        creditViewport.AddChild(creditLines);
        help = new PanelContainer { Position = new(24, 22), Size = new(592, 436) };
        scene.AddChild(help);
        var content = new VBoxContainer();
        help.AddChild(content);
        content.AddChild(new Label { Text = "Diablo Help", HorizontalAlignment = HorizontalAlignment.Center });
        helpText = new RichTextLabel { SizeFlagsVertical = Control.SizeFlags.ExpandFill, ScrollActive = true };
        content.AddChild(helpText);
        content.AddChild(new Label { Text = "Press ESC to end or the arrow keys to scroll.",
            HorizontalAlignment = HorizontalAlignment.Center });
        back = new Button { Text = "Back" };
        content.AddChild(back);
        back.Pressed += Hide;
        fadeCover = new ColorRect { Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        AddChild(fadeCover);
        fadeCover.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        Hide();
    }

    internal bool CanDrawTitle()
        => assets.Frame("ui_art/title", 0) is not null
            && assets.Frame("ui_art/logo", 0, "ui_art/title.pcx") is not null;

    internal void Open(NativeMenuScreen page, string? currentBindings = null)
    {
        screen = page;
        shade.Color = page == NativeMenuScreen.Help ? new Color(0, 0, 0, 0.35f) : Colors.Black;
        elapsed = 0;
        creditViewport.Visible = page is NativeMenuScreen.Credits or NativeMenuScreen.Support;
        help.Visible = page == NativeMenuScreen.Help;
        logo.Visible = page == NativeMenuScreen.Title;
        var sheet = NativeMenuScreenRules.Background(page, assets.Catalog?.TryGetSheet("ui_art/supportw", out _) == true);
        SetTexture(wide, sheet is null ? null : assets.Frame(sheet + "w", 0));
        SetTexture(background, sheet is null ? null : assets.Frame(sheet, 0));
        if (logo.Visible) SetTitleFrame(0);
        if (creditViewport.Visible) FillCredits(page, sheet + ".pcx");
        if (help.Visible) FillHelp(currentBindings);
        fade = page != NativeMenuScreen.Help && FadesIn?.Invoke() == true ? new NativeMenuFade() : null;
        ApplyFade();
        Show();
        if (help.Visible) back.GrabFocus();
        Layout();
    }

    private void ApplyFade()
    {
        var darkness = fade?.Darkness(Time.GetTicksMsec()) ?? 0;
        fadeCover.Visible = darkness > 0;
        if (darkness > 0) fadeCover.Color = new Color(0, 0, 0, darkness / 256f);
        else fade = null;
    }

    private void FillCredits(NativeMenuScreen page, string palette)
    {
        foreach (var child in creditLines.GetChildren()) {
            creditLines.RemoveChild(child);
            child.QueueFree();
        }
        var font = assets.Font(12, palette);
        foreach (var line in NativeMenuText.Lines(page)) {
            var text = line.TrimStart('\t');
            var indent = new MarginContainer();
            indent.AddThemeConstantOverride("margin_left", (line.Length - text.Length) * 40);
            creditLines.AddChild(indent);
            var label = new Label { Text = Tr(text), CustomMinimumSize = new(0, 22),
                AutowrapMode = TextServer.AutowrapMode.WordSmart };
            if (font is not null) label.AddThemeFontOverride("font", font);
            label.AddThemeFontSizeOverride("font_size", 16);
            indent.AddChild(label);
        }
        creditLines.ResetSize();
        creditLines.Position = new(31, creditViewport.Size.Y);
    }

    private void FillHelp(string? bindings)
    {
        helpText.Clear();
        // Native shortcut names can differ from the current client bindings.
        if (bindings is not null) {
            helpText.AppendText(Tr("Current controls") + "\n" + bindings + "\n\n");
        }
        foreach (var line in NativeMenuText.Lines(NativeMenuScreen.Help)) {
            var text = Tr(line);
            if (text.StartsWith('$')) {
                helpText.PushColor(new Color(0.46f, 0.62f, 1));
                helpText.AddText(text[1..] + "\n");
                helpText.Pop();
            } else {
                helpText.AddText(text + "\n");
            }
        }
        helpText.ScrollToLine(0);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        elapsed += delta;
        ApplyFade();
        if (screen == NativeMenuScreen.Title) {
            if (elapsed >= NativeMenuScreenRules.TitleSeconds) { Hide(); return; }
            SetTitleFrame(NativeMenuScreenRules.TitleLogoFrame(Time.GetTicksMsec()));
        } else if (creditViewport.Visible) {
            var y = creditViewport.Size.Y - (int)(elapsed * NativeMenuScreenRules.CreditsPixelsPerSecond);
            creditLines.Position = new(31, y);
            if (y + creditLines.Size.Y < 0) { Hide(); return; }
        }
        Layout();
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible) return;
        if (screen == NativeMenuScreen.Help && HelpToggleKey?.Invoke(input) == true) {
            GetViewport().SetInputAsHandled();
            Hide();
            return;
        }
        if (screen == NativeMenuScreen.Help && ScrollHelp(input)) return;
        var action = input switch {
            InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when screen == NativeMenuScreen.Help
                => NativeMenuScreenInput.ControllerBack,
            InputEventKey { Pressed: true, Echo: false } => NativeMenuScreenInput.Key,
            InputEventMouseButton { Pressed: false } click when (int)click.ButtonIndex is >= 1 and <= 3
                => NativeMenuScreenInput.MouseUp,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.B or JoyButton.Back }
                => NativeMenuScreenInput.ControllerBack,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.A or JoyButton.Start }
                => NativeMenuScreenInput.ControllerSelect,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown or JoyButton.DpadLeft or JoyButton.DpadRight }
                => NativeMenuScreenInput.ControllerNavigation,
            _ => NativeMenuScreenInput.Other,
        };
        if (NativeMenuScreenRules.Dismisses(screen, action)) {
            GetViewport().SetInputAsHandled();
            Hide();
        } else if (screen != NativeMenuScreen.Help) {
            GetViewport().SetInputAsHandled();
        }
    }

    private bool ScrollHelp(InputEvent input)
    {
        var direction = input switch {
            InputEventKey { Pressed: true, Keycode: Key.Up } => -1,
            InputEventKey { Pressed: true, Keycode: Key.Down } => 1,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp } => -1,
            InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadDown } => 1,
            _ => 0,
        };
        if (direction == 0) return false;
        var scroll = helpText.GetVScrollBar();
        scroll.Value = Math.Clamp(scroll.Value + direction * 22, scroll.MinValue, scroll.MaxValue);
        GetViewport().SetInputAsHandled();
        return true;
    }

    private void Layout()
    {
        var viewport = GetViewport().GetVisibleRect().Size;
        var scale = Math.Min(viewport.X / 640, viewport.Y / 480);
        scene.Scale = new(scale, scale);
        scene.Position = (viewport - scene.Size * scale) / 2;
    }

    private void SetTitleFrame(int frame) => SetTexture(logo, assets.Frame("ui_art/logo", frame, "ui_art/title.pcx"), 182);

    private TextureRect AddTexture()
    {
        var texture = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            MouseFilter = Control.MouseFilterEnum.Ignore };
        scene.AddChild(texture);
        return texture;
    }

    private static void SetTexture(TextureRect target, Texture2D? texture, float y = 0)
    {
        if (ReferenceEquals(target.Texture, texture)) return;
        target.Texture = texture;
        if (texture is null) return;
        target.Size = texture.GetSize();
        target.Position = new((640 - target.Size.X) / 2, y);
    }
}
