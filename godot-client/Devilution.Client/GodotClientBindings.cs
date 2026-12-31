using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** Godot input translation shared by gameplay and the editor. */
internal sealed class GodotClientBindings
{
    private readonly Dictionary<Key, ClientAction> keys = new();
    private readonly Key[] heldKeys = new Key[ClientBindings.Actions.Count];
    private readonly (PadInput Button, PadInput Modifier)[] pad = new (PadInput, PadInput)[ClientBindings.Actions.Count];
    private readonly Dictionary<(int, JoyAxis), bool> triggerStates = new();
    private readonly Dictionary<(int, PadInput), ClientAction> pressedPadActions = new();
    private int device = -1;
    private bool physicalToggle;
    // While the talk panel is open nothing reads as held (keymapper.cpp KeymapperPress returns while ChatFlag, and
    // InGameMenu stops pad movement). Keys, pad buttons and the stick still down when it closes stay latched until
    // they are released, so typing never turns into walking, running or standing ground.
    private bool suspended;
    private readonly HashSet<Key> latchedKeys = [];
    private bool stickLatched;
    private const float StickDeadZone = 0.4f;

    /** The talk panel opened: every held binding, Shift and the stick read as released. */
    public void Suspend() => suspended = true;

    /** The talk panel closed: whatever is still down acts only after it is released and pressed again. */
    public void Resume()
    {
        if (!suspended) return;
        suspended = false;
        latchedKeys.Clear();
        foreach (var key in heldKeys)
            if (key != Key.None && Input.IsKeyPressed(key)) latchedKeys.Add(key);
        if (Input.IsKeyPressed(Key.Shift)) latchedKeys.Add(Key.Shift);
        pressedPadActions.Clear();
        stickLatched = StickDeflected();
    }

    public bool Suspended => suspended;

    private static readonly ClientAction[] WalkActions = [ClientAction.WalkUp, ClientAction.WalkDown, ClientAction.WalkLeft, ClientAction.WalkRight];

    /**
     * The speedbook closed: a walk key, pad direction or stick still held from moving its cursor walks only after it is
     * released and pressed again (the native speedbook handler owns the stick and D-pad while it is open).
     */
    public void LatchWalk()
    {
        foreach (var action in WalkActions) {
            var key = heldKeys[(int)action];
            if (key != Key.None && Input.IsKeyPressed(key)) latchedKeys.Add(key);
        }
        foreach (var slot in pressedPadActions.Where(entry => WalkActions.Contains(entry.Value)).Select(entry => entry.Key).ToArray())
            pressedPadActions.Remove(slot);
        stickLatched = StickDeflected();
    }

    /**
     * GetLeftStickOrDpadDirection(false): the left stick or the raw D-pad, for game UI such as the speedbook. The walk
     * latch does not apply; the talk-panel suspension does.
     */
    public (int X, int Y) PadUiDirection() => suspended ? (0, 0) : PadUiDirection(device);

    /** The same for a menu that knows its own pad. */
    internal static (int X, int Y) PadUiDirection(int device)
    {
        if (device < 0) return (0, 0);
        var x = Input.GetJoyAxis(device, JoyAxis.LeftX);
        var y = Input.GetJoyAxis(device, JoyAxis.LeftY);
        var up = y < -StickDeadZone || Input.IsJoyButtonPressed(device, JoyButton.DpadUp);
        var down = y > StickDeadZone || Input.IsJoyButtonPressed(device, JoyButton.DpadDown);
        var left = x < -StickDeadZone || Input.IsJoyButtonPressed(device, JoyButton.DpadLeft);
        var right = x > StickDeadZone || Input.IsJoyButtonPressed(device, JoyButton.DpadRight);
        return (left ? -1 : right ? 1 : 0, up ? -1 : down ? 1 : 0);
    }

    /** Input.IsKeyPressed for a held modifier such as Shift, with the talk-panel suspension and latch. */
    public bool HeldKey(Key key)
    {
        if (suspended) return false;
        if (!Input.IsKeyPressed(key)) {
            latchedKeys.Remove(key);
            return false;
        }
        return !latchedKeys.Contains(key);
    }

    /** The default switch key is the key under Esc on any layout; ` there is a dead key or needs AltGr on many. */
    internal const Key InterfaceTogglePhysicalKey = Key.Quoteleft;

    internal const float TriggerThreshold = 0.5f;

    public void Apply(ClientBindings bindings)
    {
        keys.Clear();
        pressedPadActions.Clear();
        physicalToggle = UsesPhysicalToggle(bindings);
        foreach (var row in ClientBindings.Actions) {
            var code = KeyCode(bindings.Get(ClientInputDevice.Keyboard, row.Action).Key);
            heldKeys[(int)row.Action] = code;
            if (code != Key.None) keys.Add(code, row.Action);
            var control = bindings.Get(ClientInputDevice.Gamepad, row.Action);
            pad[(int)row.Action] = (PadInput.For(control.Key), PadInput.For(control.Modifier));
        }
    }

    public bool IsKeyboardAction(InputEvent input, ClientAction action) => KeyboardAction(input) == action;

    /** A pad button press bound to the action without a modifier; the edge and modifier state are left alone. */
    public bool IsPadButtonAction(InputEvent input, ClientAction action)
        => input is InputEventJoypadButton { Pressed: true } button && pad[(int)action] is { Modifier.Present: false } binding
            && binding.Button.Present && binding.Button == PadInput.For(button.ButtonIndex.ToString());

    private ClientAction? KeyboardAction(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, MetaPressed: false } key)
            return null;
        if (physicalToggle && key.PhysicalKeycode == InterfaceTogglePhysicalKey)
            return ClientAction.InterfaceToggle;
        if (keys.TryGetValue(key.Keycode, out var action))
            return action;
        // Num Lock keypad digits alias the default belt binding. A remapped number
        // row key or a keypad navigation event must not use a belt item.
        if (key.Keycode is >= Key.Kp1 and <= Key.Kp8 && key.Unicode == '1' + (int)(key.Keycode - Key.Kp1)
            && keys.TryGetValue((Key)key.Unicode, out action)
            && ClientBindings.BeltSlot(action) == key.Unicode - '1')
            return action;
        return null;
    }

    public ClientAction? Press(InputEvent input)
    {
        if (input is InputEventKey) return KeyboardAction(input);

        if (input is InputEventJoypadButton or InputEventJoypadMotion)
            device = input.Device;
        if (PadEdge(input) is not { } edge) return null;
        var action = MatchPadEdge(edge);
        return action;
    }

    public void ObserveRelease(InputEvent input)
    {
        if (input is InputEventKey { Pressed: false } released) latchedKeys.Remove(released.Keycode);
        if (input is InputEventJoypadButton { Pressed: false }
            || input is InputEventJoypadMotion { AxisValue: < TriggerThreshold })
            if (PadEdge(input) is { Down: false } edge)
                pressedPadActions.Remove((input.Device, PadInput.For(edge.Name)));
    }

    private ClientAction? MatchPadEdge((string Name, bool Down) edge)
    {
        var button = PadInput.For(edge.Name);
        if (!button.Present) return null;
        var slot = (device, button);
        if (!edge.Down) {
            pressedPadActions.Remove(slot);
            return null;
        }
        ClientAction? match = null;
        for (var index = 0; index < pad.Length; index++) {
            var binding = pad[index];
            if (binding.Button != button) continue;
            if (binding.Modifier.Present) {
                if (!binding.Modifier.Held(device)) continue;
                match = (ClientAction)index;
                break;
            }
            match = (ClientAction)index;
        }
        // Native padmapper releases the action chosen at press, even if the modifier changed.
        if (match is { } action) pressedPadActions[slot] = action;
        return match;
    }

    public bool Held(ClientAction action) => !suspended && (HeldOnKeyboard(action) || HeldOnPad(action));

    private bool HeldOnKeyboard(ClientAction action)
    {
        var key = heldKeys[(int)action];
        return key != Key.None && HeldKey(key);
    }

    private bool HeldOnPad(ClientAction action)
    {
        if (suspended || device < 0) return false;
        var binding = pad[(int)action];
        return binding.Button.Held(device)
            && pressedPadActions.TryGetValue((device, binding.Button), out var pressed) && pressed == action;
    }

    private bool StickDeflected()
        => device >= 0 && (Math.Abs(Input.GetJoyAxis(device, JoyAxis.LeftX)) > StickDeadZone
            || Math.Abs(Input.GetJoyAxis(device, JoyAxis.LeftY)) > StickDeadZone);

    public (int X, int Y) Walk(ClientAction? pressed = null)
    {
        if (suspended) return (0, 0);
        const float stickDeadZone = StickDeadZone;
        if (stickLatched && !StickDeflected()) stickLatched = false;
        var x = device >= 0 && !stickLatched ? Input.GetJoyAxis(device, JoyAxis.LeftX) : 0;
        var y = device >= 0 && !stickLatched ? Input.GetJoyAxis(device, JoyAxis.LeftY) : 0;
        return ScreenDirectionMovement.Resolve(
            pressed == ClientAction.WalkUp || Held(ClientAction.WalkUp) || y < -stickDeadZone,
            pressed == ClientAction.WalkDown || Held(ClientAction.WalkDown) || y > stickDeadZone,
            pressed == ClientAction.WalkLeft || Held(ClientAction.WalkLeft) || x < -stickDeadZone,
            pressed == ClientAction.WalkRight || Held(ClientAction.WalkRight) || x > stickDeadZone);
    }

    /** The default switch binding matches by physical key too; an explicit rebind to another key matches by keycode only. */
    internal static bool UsesPhysicalToggle(ClientBindings bindings)
    {
        var binding = bindings.Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle);
        return binding.Bound && binding == ClientBindings.DefaultFor(bindings.Profile, ClientInputDevice.Keyboard, ClientAction.InterfaceToggle);
    }

    /**
     * The switch key as the player's layout prints it: for the default, the layout's key at the physical position
     * (DisplayServer.KeyboardGetKeycodeFromPhysical, passed in); a rebind shows its own key.
     */
    internal static string InterfaceToggleLabel(ClientBindings bindings, Func<Key, Key> keycodeFromPhysical)
    {
        var binding = bindings.Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle);
        if (!UsesPhysicalToggle(bindings)) return binding.Label;
        var layout = keycodeFromPhysical(InterfaceTogglePhysicalKey);
        if (layout == Key.None) return binding.Label;
        var code = (long)layout;
        return code is > ' ' and < 0x7F and not (>= 'A' and <= 'Z') || code is >= 0xA0 and < 0x400000
            ? char.ConvertFromUtf32((int)code)
            : new ClientBinding(KeyName(layout)).Label;
    }

    /** The binding name of a key: digits as themselves, other keys by their Godot name (KpEnter, Quoteleft, F5). */
    public static string KeyName(Key code) => code is >= Key.Key0 and <= Key.Key9 ? ((char)code).ToString() : code.ToString();

    public (string Name, bool Down)? PadEdge(InputEvent input)
    {
        if (input is InputEventJoypadButton button)
            return (button.ButtonIndex.ToString(), button.Pressed);

        if (input is not InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft or JoyAxis.TriggerRight } motion)
            return null;
        var id = (motion.Device, motion.Axis);
        var down = motion.AxisValue >= TriggerThreshold;
        if (triggerStates.GetValueOrDefault(id) == down) return null;
        if (down) triggerStates[id] = true;
        else triggerStates.Remove(id);
        return (motion.Axis == JoyAxis.TriggerLeft ? "LeftTrigger" : "RightTrigger", down);
    }

    /** The Godot key of a keyboard binding; Key.None when unbound or not a key name. */
    internal static Key KeyFor(ClientBinding binding) => binding.Bound ? KeyCode(binding.Key) : Key.None;

    private static Key KeyCode(string? name)
    {
        if (name is null) return Key.None;
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) return Key.Key0 + (name[0] - '0');
        return Enum.TryParse<Key>(name, out var key) ? key : Key.None;
    }

    private readonly record struct PadInput(JoyButton Button, JoyAxis Axis)
    {
        public bool Present => Button != JoyButton.Invalid || Axis != JoyAxis.Invalid;
        public bool Held(int device) => Axis != JoyAxis.Invalid ? Input.GetJoyAxis(device, Axis) >= TriggerThreshold
            : Button != JoyButton.Invalid && Input.IsJoyButtonPressed(device, Button);
        public static PadInput For(string? name) => name switch {
            "LeftTrigger" => new(JoyButton.Invalid, JoyAxis.TriggerLeft),
            "RightTrigger" => new(JoyButton.Invalid, JoyAxis.TriggerRight),
            _ => new(name is not null && Enum.TryParse<JoyButton>(name, out var button) ? button : JoyButton.Invalid, JoyAxis.Invalid),
        };
    }
}
