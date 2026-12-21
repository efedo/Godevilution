namespace Godot;

public enum Key
{
    None, A = 'A', B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
    Key0 = '0', Key1, Key2, Key3, Key4, Key5, Key6, Key7, Key8, Key9,
    Up = 0x400000, Down, Left, Right, Tab, F1, F2, F3, F4, F5, F6, F7, F8, Alt, Enter, Space, Escape,
    Kp0, Kp1, Kp2, Kp3, Kp4, Kp5, Kp6, Kp7, Kp8, Kp9, Pause,
    // GodotSharp 4.7 names for the key capture tests.
    KpEnter, Backspace, Insert, Delete, Home, End, Pageup, Pagedown, Shift, Ctrl, F9, F10, F11, F12,
    Apostrophe = '\'', Comma = ',', Period = '.', Slash = '/', Semicolon = ';',
    Bracketleft = '[', Backslash = '\\', Bracketright = ']', Quoteleft = '`', Equal = '=',
}

public readonly record struct Vector2I(int X, int Y);

public enum JoyButton
{
    Invalid = -1, A, B, X, Y, Back, Guide, Start, LeftStick, RightStick,
    LeftShoulder, RightShoulder, DpadUp, DpadDown, DpadLeft, DpadRight,
}

public enum MouseButton { None, Left, Right }

public enum JoyAxis { Invalid = -1, LeftX, LeftY, TriggerLeft, TriggerRight }

public abstract class InputEvent { public int Device { get; init; } }
public sealed class InputEventKey : InputEvent
{
    public Key Keycode { get; init; }
    public Key PhysicalKeycode { get; init; }
    public uint Unicode { get; init; }
    public bool Pressed { get; init; }
    public bool Echo { get; init; }
    public bool CtrlPressed { get; init; }
    public bool MetaPressed { get; init; }
}

public sealed class InputEventMouseButton : InputEvent
{
    public MouseButton ButtonIndex { get; init; }
    public bool Pressed { get; init; }
}

public sealed class InputEventJoypadButton : InputEvent
{
    public JoyButton ButtonIndex { get; init; }
    public bool Pressed { get; init; }
}

public sealed class InputEventJoypadMotion : InputEvent
{
    public JoyAxis Axis { get; init; }
    public float AxisValue { get; init; }
}

public static partial class Input
{
    [ThreadStatic] internal static HashSet<Key>? HeldKeys;
    [ThreadStatic] internal static HashSet<(int, JoyButton)>? HeldButtons;
    [ThreadStatic] internal static Dictionary<(int, JoyAxis), float>? Axes;
    public static bool IsKeyPressed(Key key) => HeldKeys?.Contains(key) == true;
    public static bool IsJoyButtonPressed(int device, JoyButton button) => HeldButtons?.Contains((device, button)) == true;
    public static float GetJoyAxis(int device, JoyAxis axis) => Axes?.GetValueOrDefault((device, axis)) ?? 0;
}
