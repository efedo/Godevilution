using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

internal sealed partial class ClientBindingsPresentation : CanvasLayer
{
    private readonly GodotClientBindings capture = new();
    private readonly Dictionary<ClientAction, Button> buttons = new();
    private ClientBindings bindings = ClientBindings.Default;
    private ClientInputDevice device;
    private ClientAction? listening;
    private string? firstPadButton;
    private int padDevice;
    private Label status = null!;
    private Button back = null!;

    public event Action<ClientBindings>? Changed;

    public override void _Ready()
    {
        Layer = 102;
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.88f), MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = new(540, 480) };
        center.AddChild(panel);
        var body = new VBoxContainer();
        panel.AddChild(body);
        var devices = new OptionButton();
        devices.AddItem("Keyboard");
        devices.AddItem("Gamepad");
        body.AddChild(devices);
        devices.ItemSelected += value => {
            device = (ClientInputDevice)value;
            StopListening();
            Reflect();
        };
        status = new Label();
        body.AddChild(status);
        var scroll = new ScrollContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        body.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        scroll.AddChild(rows);

        foreach (var action in ClientBindings.Actions) {
            var row = new HBoxContainer();
            rows.AddChild(row);
            row.AddChild(new Label { Text = action.Label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
            var rebind = new Button { CustomMinimumSize = new(130, 0) };
            row.AddChild(rebind);
            buttons.Add(action.Action, rebind);
            rebind.Pressed += () => {
                listening = action.Action;
                firstPadButton = null;
                status.Text = device == ClientInputDevice.Keyboard ? "Press a key. Escape cancels."
                    : "Press a button, or hold one and press a second. Escape cancels.";
            };
            var clear = new Button { Text = "Clear" };
            row.AddChild(clear);
            clear.Pressed += () => Commit(bindings.Rebind(device, action.Action, ClientBinding.None));
            var reset = new Button { Text = "Default" };
            row.AddChild(reset);
            reset.Pressed += () => Bind(action.Action, bindings.DefaultFor(device, action.Action));
        }

        var defaults = new Button { Text = "Restore Defaults" };
        body.AddChild(defaults);
        defaults.Pressed += () => Commit(bindings.Reset(device));
        back = new Button { Text = "Back" };
        body.AddChild(back);
        back.Pressed += Close;
        Hide();
    }

    public void Open(ClientBindings current)
    {
        bindings = current;
        StopListening();
        Reflect();
        Show();
        back.GrabFocus();
    }

    public void Close()
    {
        StopListening();
        Hide();
    }

    public override void _Input(InputEvent input)
    {
        if (!Visible) return;
        if (input is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }) {
            if (listening is null) Close();
            else StopListening();
            GetViewport().SetInputAsHandled();
            return;
        }
        var edge = capture.PadEdge(input);
        if (listening is not { } action) {
            if (input is InputEventJoypadButton { ButtonIndex: JoyButton.B, Pressed: true }) {
                Close();
                GetViewport().SetInputAsHandled();
            }
            return;
        }
        if (input is InputEventMouse) return;
        GetViewport().SetInputAsHandled();

        if (device == ClientInputDevice.Keyboard && input is InputEventKey { Pressed: true, Echo: false } key) {
            var code = key.Keycode;
            var name = code is >= Key.Key0 and <= Key.Key9 ? ((char)code).ToString() : code.ToString();
            if (ClientBindings.ValidKey(device, name)) Bind(action, new(name));
            else status.Text = "That key is reserved or unsupported. Press a different key.";
        }
        if (device != ClientInputDevice.Gamepad || edge is not { } pad || !ClientBindings.ValidKey(device, pad.Name))
            return;
        if (firstPadButton is null && pad.Down) {
            firstPadButton = pad.Name;
            padDevice = input.Device;
        } else if (padDevice == input.Device) {
            if (pad.Down && firstPadButton != pad.Name) Bind(action, new(pad.Name, firstPadButton));
            else if (!pad.Down && firstPadButton == pad.Name) Bind(action, new(pad.Name));
        }
    }

    private void Bind(ClientAction action, ClientBinding control)
    {
        var conflict = bindings.Find(device, control);
        Commit(bindings.Rebind(device, action, control));
        if (conflict is { } previous && previous != action) {
            var name = ClientBindings.Actions[(int)previous].Label;
            status.Text = $"{control} was cleared from {Tr(name)}.";
        }
    }

    private void Commit(ClientBindings value)
    {
        bindings = value;
        StopListening();
        Reflect();
        Changed?.Invoke(bindings);
    }

    private void StopListening()
    {
        listening = null;
        firstPadButton = null;
        status.Text = "";
    }

    private void Reflect()
    {
        foreach (var (action, button) in buttons) {
            var binding = bindings.Get(device, action);
            button.Text = binding.Bound ? binding.ToString() : Tr("None");
        }
    }
}
