using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** Temporary controls. Native screens can replace the skin without owning session state. */
internal sealed partial class SessionMenuPresentation : CanvasLayer
{
    private readonly PanelContainer panel = new();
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

    public override void _Ready()
    {
        Name = "SessionMenus";
        Layer = 95;
        var shade = new ColorRect { Color = new Color(0.06f, 0.045f, 0.04f, 0.96f),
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
        Hide();
    }

    internal void Begin(string title)
    {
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
        if (idle.Advance(delta, Visible && AtMain && !Confirming && CanAttract?.Invoke() == true))
            AttractRequested?.Invoke();
    }
}
