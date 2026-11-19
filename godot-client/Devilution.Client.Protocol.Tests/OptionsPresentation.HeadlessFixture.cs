namespace Godot;

public class Node
{
    public string Name { get; set; } = "";
    public List<Node> Children { get; } = [];
    public bool IsProcessing { get; private set; }
    public void AddChild(Node node) => Children.Add(node);
    public IReadOnlyList<Node> GetChildren() => Children.ToArray();
    public void RemoveChild(Node node) => Children.Remove(node);
    public void QueueFree() { }
    public void SetProcess(bool active) => IsProcessing = active;
    public virtual void _Ready() { }
    public virtual void _Process(double delta) { }
    public virtual void _ExitTree() { }
}

public class CanvasLayer : Node
{
    public int Layer { get; set; }
    public bool Visible { get; private set; } = true;
    public void Show() => Visible = true;
    public void Hide() => Visible = false;
}

public partial class Control
{
    public enum LayoutPreset { FullRect }
    public enum SizeFlags { ExpandFill }
    public Vector2 CustomMinimumSize { get; set; }
    public SizeFlags SizeFlagsHorizontal { get; set; }
    public MouseFilterEnum MouseFilter { get; set; }
    public string TooltipText { get; set; } = "";
    public void SetAnchorsAndOffsetsPreset(LayoutPreset preset) { }
    public void AddThemeConstantOverride(string name, int value) { }
}

public enum HorizontalAlignment { Center, Right }
public class Color(float r, float g, float b, float a) { }
public class ColorRect : Control { public Color? Color { get; set; } }
public class CenterContainer : Control { }
public class PanelContainer : Control { }
public class VBoxContainer : Control { }
public class HBoxContainer : Control { }
public class HSeparator : Control { }
public class ScrollContainer : Control
{
    public enum ScrollMode { Disabled }
    public ScrollMode HorizontalScrollMode { get; set; }
    public bool FollowFocus { get; set; }
}

public class Label : Control
{
    public string Text { get; set; } = "";
    public HorizontalAlignment HorizontalAlignment { get; set; }
}

public class HSlider : Control
{
    public double MinValue { get; set; }
    public double MaxValue { get; set; }
    public double Step { get; set; }
    public double Value { get; private set; }
    public event Action? DragStarted;
    public event Action<bool>? DragEnded;
    public event Action<double>? ValueChanged;
    public void SetValueNoSignal(double value) => Value = value;
    public void DragTo(double value) {
        DragStarted?.Invoke();
        Value = value;
        ValueChanged?.Invoke(value);
        DragEnded?.Invoke(true);
    }
}

public class CheckButton : Control
{
    public bool ButtonPressed { get; private set; }
    public bool Disabled { get; set; }
    public event Action<bool>? Toggled;
    public void SetPressedNoSignal(bool enabled) => ButtonPressed = enabled;
    public void Toggle(bool enabled) {
        ButtonPressed = enabled;
        Toggled?.Invoke(enabled);
    }
}

public class OptionButton : Control
{
    private readonly List<int> ids = [];
    public bool AllowReselect { get; set; }
    public bool Disabled { get; set; }
    public string Text { get; set; } = "";
    public event Action<long>? ItemSelected;
    public void AddItem(string text, int id) => ids.Add(id);
    public void Clear() => ids.Clear();
    public void SetItemDisabled(int index, bool disabled) { }
    public int GetItemId(int index) => ids[index];
    public int GetItemIndex(int id) => ids.IndexOf(id);
    public void Select(int index) { }
    public void Pick(int index) => ItemSelected?.Invoke(index);
}
