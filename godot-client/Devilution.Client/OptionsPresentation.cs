using Devilution.Client.Protocol;
using Devilution.Protocol;
using Godot;

namespace Devilution.Client;

/** The temporary game-menu options screen. Authoritative settings are shown only when backed by a capability. */
internal sealed partial class OptionsPresentation : CanvasLayer
{
    private readonly List<Action<ClientOptions>> reflect = [];
    private readonly OptionButton speed = new() { Name = "GameSpeed", AllowReselect = true };
    private readonly Button previousMenu = new() { Name = "PreviousMenu", Text = "Previous Menu" };
    private ClientOptions options = new();
    private ClientSpeedOption? observedSpeed;

    internal event Action<ClientOptions>? Changed;
    internal event Action<uint>? SpeedRequested;
    internal event Action<string, bool>? EffectPreviewRequested;

    public override void _Ready()
    {
        Name = "GameOptions";
        Layer = 100;
        Hide();
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.72f), MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer();
        shade.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(510, 490) };
        center.AddChild(panel);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(rows);

        rows.AddChild(new Label { Text = "Options", HorizontalAlignment = HorizontalAlignment.Center });
        AddVolume(rows, "Music volume", o => o.Audio.MusicVolume, (o, v) => o with { Audio = o.Audio with { MusicVolume = v } });
        AddFlag(rows, "Music off", o => o.Audio.MusicMuted, (o, v) => o with { Audio = o.Audio with { MusicMuted = v } });
        AddVolume(rows, "Sound volume", o => o.Audio.SfxVolume, (o, v) => o with { Audio = o.Audio with { SfxVolume = v } });
        AddFlag(rows, "Sound off", o => o.Audio.SfxMuted, (o, v) => o with { Audio = o.Audio with { SfxMuted = v } });
        AddSlider(rows, "Gamma", NativeBrightness.Minimum, NativeBrightness.Maximum, NativeBrightness.Step,
            o => o.Brightness, (o, v) => o with { Brightness = v });
        foreach (var step in GameSpeedLimits.Steps) speed.AddItem($"{step}x", (int)step);
        speed.ItemSelected += index => {
            var request = (uint)speed.GetItemId((int)index);
            if (observedSpeed is { } capability) ReflectAppliedSpeed(capability.Applied);
            SpeedRequested?.Invoke(request);
        };
        Row(rows, "Speed", speed);
        rows.AddChild(previousMenu);
        previousMenu.Pressed += Hide;

        rows.AddChild(new HSeparator());
        AddFlag(rows, "Fullscreen", o => o.Fullscreen, (o, v) => o with { Fullscreen = v });
        AddChoice(rows, "Window resolution", [("Default", 0), ("960 x 600", 960), ("1280 x 720", 1280), ("1600 x 900", 1600), ("1920 x 1080", 1920)],
            o => o.ResolutionWidth, (o, v) => o with { ResolutionWidth = v });
        AddChoice(rows, "Scaling", [("Responsive", 0), ("Fit", 1), ("Integer", 2)],
            o => (int)o.Scaling, (o, v) => o with { Scaling = (ClientScaling)v });
        AddFlag(rows, "VSync", o => o.VSync, (o, v) => o with { VSync = v });
        AddSlider(rows, "FPS limit (0 = unlimited)", 0, 360, 1, o => o.FrameLimit, (o, v) => o with { FrameLimit = v });
        AddVolume(rows, "Walking volume", o => o.WalkingVolume, (o, v) => o with { WalkingVolume = v },
            () => EffectPreviewRequested?.Invoke("sfx/Walk", false));
        AddVolume(rows, "Auto-equip volume", o => o.AutoEquipVolume, (o, v) => o with { AutoEquipVolume = v },
            () => EffectPreviewRequested?.Invoke("sfx/ItemSword", true));
        AddFlag(rows, "Mute audio when unfocused", o => o.MuteOnFocusLoss, (o, v) => o with { MuteOnFocusLoss = v });
        AddFlag(rows, "Floating item info", o => o.FloatingItemInfo, (o, v) => o with { FloatingItemInfo = v });
        AddFlag(rows, "Ground labels", o => o.GroundLabels, (o, v) => o with { GroundLabels = v });
        AddFlag(rows, "Show monster type", o => o.MonsterType, (o, v) => o with { MonsterType = v });
        AddFlag(rows, "Enemy health bar", o => o.EnemyHealthBar, (o, v) => o with { EnemyHealthBar = v });
        AddFlag(rows, "Life and mana values", o => o.ResourceValues, (o, v) => o with { ResourceValues = v });
        AddFlag(rows, "Experience bar", o => o.ExperienceBar, (o, v) => o with { ExperienceBar = v });
        AddFlag(rows, "High contrast", o => o.HighContrast, (o, v) => o with { HighContrast = v });
        AddFlag(rows, "Smooth lighting", o => o.SmoothLighting, (o, v) => o with { SmoothLighting = v });
        AddFlag(rows, "Show helper overlays", o => o.HelperOverlays, (o, v) => o with { HelperOverlays = v });
        AddFlag(rows, "Diagnostics", o => o.Diagnostics, (o, v) => o with { Diagnostics = v });
    }

    internal void Open(ClientOptions value, ClientSpeedOption capability)
    {
        Show();
        Reflect(value);
        ObserveSpeed(capability);
        previousMenu.GrabFocus();
    }

    internal void Reflect(ClientOptions value)
    {
        options = value;
        if (!Visible) return;
        foreach (var update in reflect) update(value);
    }

    internal void ObserveSpeed(ClientSpeedOption capability)
    {
        if (observedSpeed == capability) return;
        observedSpeed = capability;
        speed.Disabled = !capability.Editable;
        speed.TooltipText = capability.Editable ? "Authoritative single-player speed" : "Speed is controlled by the host";
        ReflectAppliedSpeed(capability.Applied);
    }

    private void ReflectAppliedSpeed(uint applied)
    {
        var index = speed.GetItemIndex((int)applied);
        if (index >= 0) speed.Select(index);
        speed.Text = $"{applied}x";
    }

    private void AddVolume(VBoxContainer rows, string label, Func<ClientOptions, int> get,
        Func<ClientOptions, int, ClientOptions> set, Action? preview = null)
        => AddSlider(rows, label, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume, 100, get, set, preview);

    private void AddSlider(VBoxContainer rows, string label, int min, int max, int step,
        Func<ClientOptions, int> get, Func<ClientOptions, int, ClientOptions> set, Action? preview = null)
    {
        var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, CustomMinimumSize = new Vector2(145, 0) };
        var value = new Label { CustomMinimumSize = new Vector2(48, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var controls = new HBoxContainer();
        controls.AddChild(slider);
        controls.AddChild(value);
        Row(rows, label, controls);
        var dragging = false;
        if (preview is not null) {
            slider.DragStarted += () => dragging = true;
            slider.DragEnded += changed => {
                dragging = false;
                if (changed) preview();
            };
        }
        slider.ValueChanged += number => {
            Changed?.Invoke(set(options, (int)number));
            Update(options);
            if (!dragging) preview?.Invoke();
        };
        reflect.Add(Update);
        void Update(ClientOptions current)
        {
            var number = get(current);
            slider.SetValueNoSignal(number);
            value.Text = number.ToString();
        }
    }

    private void AddFlag(VBoxContainer rows, string label, Func<ClientOptions, bool> get, Func<ClientOptions, bool, ClientOptions> set)
    {
        var flag = new CheckButton();
        Row(rows, label, flag);
        flag.Toggled += enabled => Changed?.Invoke(set(options, enabled));
        reflect.Add(current => flag.SetPressedNoSignal(get(current)));
    }

    private void AddChoice(VBoxContainer rows, string label, (string Name, int Id)[] choices,
        Func<ClientOptions, int> get, Func<ClientOptions, int, ClientOptions> set)
    {
        var values = new OptionButton();
        foreach (var (name, id) in choices) values.AddItem(name, id);
        Row(rows, label, values);
        values.ItemSelected += index => Changed?.Invoke(set(options, values.GetItemId((int)index)));
        reflect.Add(current => values.Select(values.GetItemIndex(get(current))));
    }

    private static void Row(VBoxContainer rows, string label, Control control)
    {
        var row = new HBoxContainer();
        row.AddChild(new Label { Text = label, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill });
        row.AddChild(control);
        rows.AddChild(row);
    }
}
