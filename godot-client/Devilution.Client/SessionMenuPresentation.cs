using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** Temporary controls. Native screens can replace the skin without owning session state. */
internal sealed partial class SessionMenuPresentation : CanvasLayer
{
    private readonly PanelContainer panel = new();
    private ColorRect shade = null!;
    private Control? nativeHost;
    private NativeMenuCanvas? nativeCanvas;
    private VBoxContainer rows = null!;
    private Label status = null!;
    private readonly ConfirmationDialog confirmation = new();
    private Action<bool>? confirmed;
    private bool focusFirstButton;
    internal bool Confirming => confirmation.Visible;
    internal event Action? AttractRequested;
    private readonly NativeMenuIdle idle = new();
    internal Func<bool>? CanAttract { get; set; }
    internal bool AtMain { get; set; }
    /** The Classic canvas ignores input while this is true, so a movie above it receives its skip keys. */
    internal Func<bool>? NativeInputSuspended { get; set; }
    /** True while an opaque menu screen (title, credits) covers the Classic canvas. */
    internal Func<bool>? NativeCovered { get; set; }
    /** Keys the Classic screens leave to the owner, such as the interface switch. */
    internal Func<InputEvent, bool>? NativePassThrough { get; set; }

    public override void _Ready()
    {
        Name = "SessionMenus";
        Layer = 95;
        shade = new ColorRect { Color = new Color(0.06f, 0.045f, 0.04f, 0.96f),
            MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        center.AddChild(panel);
        panel.CustomMinimumSize = new Vector2(460, 510);
        AddChild(confirmation);
        confirmation.Confirmed += () => Resolve(true);
        confirmation.Canceled += () => Resolve(false);
        // Every Hide() of the session layer ends the Classic screen, so a hidden menu keeps no input.
        VisibilityChanged += () => {
            if (!Visible) CloseNative();
        };
        Hide();
    }

    private void CloseNative()
    {
        nativeCanvas?.CloseAll();
        nativeHost?.Hide();
    }

    /**
     * The Classic front end: a black backdrop and the 640x480 DiabloUI canvas, scaled to fit, in place of the
     * temporary panel. The caller opens screens on the returned canvas.
     */
    internal NativeMenuCanvas ShowNative()
    {
        if (nativeHost is null) {
            nativeHost = new ColorRect { Name = "NativeFrontEnd", Color = Colors.Black, MouseFilter = Control.MouseFilterEnum.Stop };
            AddChild(nativeHost);
            nativeHost.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
            nativeCanvas = new NativeMenuCanvas { Name = "NativeMenuCanvas" };
            nativeCanvas.Activity = idle.Reset;
            nativeCanvas.InputSuspended = () => NativeInputSuspended?.Invoke() == true;
            nativeCanvas.Covered = () => NativeCovered?.Invoke() == true;
            nativeCanvas.PassThrough = input => NativePassThrough?.Invoke(input) == true;
            nativeHost.AddChild(nativeCanvas);
        }
        shade.Hide();
        nativeHost.Show();
        idle.Reset();
        Show();
        LayoutNative();
        return nativeCanvas!;
    }

    internal bool NativeVisible => Visible && nativeHost?.Visible == true;

    /** The Classic canvas draws the pointer itself, unless the pack lacks its art. */
    internal bool NativeDrawsPointer => NativeVisible && nativeCanvas!.Painter.FrameCount(PresentationAssets.NativeMenuCanvasLayout.Cursor) > 0;

    private void LayoutNative()
    {
        if (nativeHost?.Visible != true || nativeCanvas is null) return;
        var size = GetViewport().GetVisibleRect().Size;
        var scale = Math.Min(size.X / 640, size.Y / 480);
        nativeCanvas.Scale = new(scale, scale);
        nativeCanvas.Position = ((size - new Vector2(640, 480) * scale) / 2).Floor();
    }

    internal void Begin(string title)
    {
        CloseNative();
        shade.Show();
        foreach (var child in panel.GetChildren()) {
            panel.RemoveChild(child);
            child.QueueFree();
        }
        var margin = new MarginContainer();
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            margin.AddThemeConstantOverride("margin_" + side, 16);
        panel.AddChild(margin);
        var container = new VBoxContainer();
        margin.AddChild(container);
        var heading = new Label { Text = title, HorizontalAlignment = HorizontalAlignment.Center };
        heading.AddThemeFontSizeOverride("font_size", 26);
        container.AddChild(heading);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        container.AddChild(scroll);
        rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 7);
        scroll.AddChild(rows);
        status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        container.AddChild(status);
        idle.Reset();
        focusFirstButton = true;
        Show();
    }

    internal void SetStatus(string? message)
    {
        if (status is not null) status.Text = message ?? "";
    }

    internal Button AddButton(string label, Action action, bool enabled = true)
    {
        var button = new Button { Text = label, Disabled = !enabled, CustomMinimumSize = new Vector2(0, 32) };
        rows.AddChild(button);
        button.Pressed += action;
        if (focusFirstButton && enabled) {
            focusFirstButton = false;
            button.GrabFocus();
        }
        return button;
    }

    internal LineEdit AddField(string label, string value, int maximum, bool secret = false)
    {
        rows.AddChild(new Label { Text = label });
        var input = new LineEdit { Text = value, MaxLength = maximum, Secret = secret };
        rows.AddChild(input);
        return input;
    }

    internal OptionButton AddChoices(string label)
    {
        rows.AddChild(new Label { Text = label });
        var control = new OptionButton();
        rows.AddChild(control);
        return control;
    }

    internal void Confirm(string title, string message, Action<bool> callback)
    {
        confirmed = callback;
        confirmation.Title = title;
        confirmation.DialogText = message;
        confirmation.PopupCentered();
    }

    private void Resolve(bool accepted)
    {
        var callback = confirmed;
        confirmed = null;
        callback?.Invoke(accepted);
    }

    public override void _Input(InputEvent input)
    {
        // UiHandleEvents resets attract on releases, mouse motion/wheel and controller axes.
        if (Visible && input is (InputEventMouseMotion or InputEventJoypadMotion
            or InputEventKey { Pressed: false } or InputEventJoypadButton { Pressed: false }
            or InputEventMouseButton { Pressed: false } or InputEventMouseButton {
                ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown or MouseButton.WheelLeft or MouseButton.WheelRight,
            }))
            idle.Reset();
    }

    public override void _Process(double delta)
    {
        LayoutNative();
        if (idle.Advance(delta, Visible && AtMain && !Confirming && CanAttract?.Invoke() == true))
            AttractRequested?.Invoke();
    }
}
