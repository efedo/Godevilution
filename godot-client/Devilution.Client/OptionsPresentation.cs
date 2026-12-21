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
    private readonly CheckButton focusPause = new();
    private readonly VBoxContainer hostSettings = new();
    private readonly OptionButton audioDevice = new();
    private string[] devices = [];
    private NativeOptionAvailability? observedOptions;
    internal event Action? BindingsRequested;

    internal event Action<ClientOptions>? Changed;
    internal event Action<uint>? SpeedRequested;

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
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true };
        panel.AddChild(scroll);
        var rows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rows.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(rows);

        rows.AddChild(new Label { Text = "Options", HorizontalAlignment = HorizontalAlignment.Center });
        AddVolume(rows, "Music volume", o => o.Audio.MusicVolume, (o, v) => o with { Audio = o.Audio.AdjustMusicSlider(v) });
        AddFlag(rows, "Music off", o => o.Audio.MusicMuted, (o, v) => o with { Audio = o.Audio with { MusicMuted = v } });
        AddVolume(rows, "Sound volume", o => o.Audio.SfxVolume, (o, v) => o with { Audio = o.Audio.AdjustSoundSlider(v) });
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
        var bindings = new Button { Text = "Keyboard and Gamepad" };
        rows.AddChild(bindings);
        bindings.Pressed += () => BindingsRequested?.Invoke();
        AddLanguage(rows);
        AddChoice(rows, "Intro movie", [("Off", 0), ("Once", 1), ("On", 2)],
            o => (int)o.Intro, (o, v) => o with { Intro = (ClientIntro)v });
        AddChoice(rows, "Startup splash", [("None", 0), ("Title", 1), ("Logo and title", 2)],
            o => (int)o.Splash, (o, v) => o with { Splash = (ClientSplash)v });
        AddFlag(rows, "Fullscreen", o => o.Fullscreen, (o, v) => o with { Fullscreen = v });
        AddChoice(rows, "Window resolution", [("Default", 0), ("960 x 600", 960), ("1280 x 720", 1280), ("1600 x 900", 1600), ("1920 x 1080", 1920)],
            o => o.ResolutionWidth, (o, v) => o with { ResolutionWidth = v });
        AddChoice(rows, "Scaling", [("Responsive", 0), ("Fit", 1), ("Integer", 2)],
            o => (int)o.Scaling, (o, v) => o with { Scaling = (ClientScaling)v });
        AddChoice(rows, "Scaling filter", [("Sharp", 0), ("Nearest", 1), ("Smooth", 2)],
            o => (int)o.ScalingFilter, (o, v) => o with { ScalingFilter = (ClientScalingFilter)v });
        AddChoice(rows, "World zoom (wheel, Page Up/Down, Home)", DebugWorldZoom.Steps.Select(step => ($"{step}%", step)).ToArray(),
            o => o.DebugZoom, (o, v) => o with { DebugZoom = v });
        AddFlag(rows, "VSync", o => o.VSync, (o, v) => o with { VSync = v });
        AddSlider(rows, "FPS limit (0 = unlimited)", 0, 360, 1, o => o.FrameLimit, (o, v) => o with { FrameLimit = v });
        AddFlag(rows, "Zoom", o => o.Zoom, (o, v) => o with { Zoom = v });
        AddFlag(rows, "Color Cycling", o => o.ColorCycling, (o, v) => o with { ColorCycling = v });
        AddFlag(rows, "Show FPS", o => o.ShowFps, (o, v) => o with { ShowFps = v });
        AddFlag(rows, "Grab Input", o => o.GrabInput, (o, v) => o with { GrabInput = v });
        AddFlag(rows, "Quick Cast", o => o.QuickCast, (o, v) => o with { QuickCast = v });
        // Hold-to-run shows its binding; Keyboard and Gamepad rebinds it.
        var run = new Label();
        Row(rows, "Run (hold)", run);
        reflect.Add(current => run.Text = RunBindingText(current.Bindings));
        Row(rows, "Pause Game When Window Loses Focus", focusPause);
        focusPause.Toggled += value => {
            if (observedOptions?.CanPauseOnFocusLoss == true)
                Changed?.Invoke(options with { PauseOnFocusLoss = value });
        };
        reflect.Add(value => focusPause.SetPressedNoSignal(value.PauseOnFocusLoss));

        AddFlag(rows, "Walking Sound", o => o.WalkingSound, (o, v) => o with { WalkingSound = v });
        AddFlag(rows, "Item Pickup Sound", o => o.ItemPickupSound, (o, v) => o with { ItemPickupSound = v });
        AddVolume(rows, "Walking volume", o => o.WalkingVolume, (o, v) => o with { WalkingVolume = v });
        Row(rows, "Audio Device", audioDevice);
        audioDevice.ItemSelected += index => Changed?.Invoke(options with { AudioDevice = devices[(int)index] });
        reflect.Add(value => audioDevice.Select(Math.Max(0, Array.IndexOf(devices, value.AudioDevice))));
        AddFlag(rows, "Show Item Graphics in Stores", o => o.ShowStoreItemGraphics, (o, v) => o with { ShowStoreItemGraphics = v });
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
        rows.AddChild(new HSeparator());
        rows.AddChild(new Label { Text = NativeOptionAvailability.HostUnavailableReason });
        rows.AddChild(hostSettings);
    }

    private void AddLanguage(VBoxContainer rows)
    {
        var values = new OptionButton();
        var locales = NativeClientLanguage.Choices;
        for (var index = 0; index < locales.Count; index++) {
            var locale = locales[index];
            values.AddItem(locale.Available ? locale.Name : locale.Name + " (translation unavailable)", index);
            values.SetItemDisabled(index, !locale.Available);
        }
        Row(rows, "Language", values);
        values.ItemSelected += index => {
            var locale = locales[(int)index];
            if (locale.Available) Changed?.Invoke(options with { Language = locale.Code });
        };
        reflect.Add(current => {
            for (var index = 0; index < locales.Count; index++) {
                if (locales[index].Code == current.Language) { values.Select(index); break; }
            }
        });
    }

    internal void Open(ClientOptions value, ClientSpeedOption capability,
        NativeOptionAvailability availability = default, IEnumerable<string>? outputs = null)
    {
        devices = outputs is null ? [""] : ["", .. outputs.Where(device => device != "Default").Distinct(StringComparer.Ordinal)];
        audioDevice.Clear();
        for (var index = 0; index < devices.Length; index++)
            audioDevice.AddItem(index == 0 ? "Default" : devices[index], index);
        ObserveOptions(availability);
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

    internal void ObserveOptions(NativeOptionAvailability availability)
    {
        if (observedOptions == availability) return;
        if (observedOptions?.Hellfire != availability.Hellfire) {
            foreach (var child in hostSettings.GetChildren()) {
                hostSettings.RemoveChild(child);
                child.QueueFree();
            }
            foreach (var label in availability.HostSettings())
                Row(hostSettings, label, new Button { Text = "Host controlled", Disabled = true,
                    TooltipText = NativeOptionAvailability.HostUnavailableReason });
        }
        observedOptions = availability;
        focusPause.Disabled = !availability.CanPauseOnFocusLoss;
        focusPause.TooltipText = availability.PauseUnavailableReason ?? "Pause the authoritative session while unfocused.";
    }

    private void ReflectAppliedSpeed(uint applied)
    {
        var index = speed.GetItemIndex((int)applied);
        if (index >= 0) speed.Select(index);
        speed.Text = $"{applied}x";
    }

    private void AddVolume(VBoxContainer rows, string label, Func<ClientOptions, int> get,
        Func<ClientOptions, int, ClientOptions> set)
        => AddSlider(rows, label, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume, 100, get, set);

    private void AddSlider(VBoxContainer rows, string label, int min, int max, int step,
        Func<ClientOptions, int> get, Func<ClientOptions, int, ClientOptions> set)
    {
        var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, CustomMinimumSize = new Vector2(145, 0) };
        var value = new Label { CustomMinimumSize = new Vector2(48, 0), HorizontalAlignment = HorizontalAlignment.Right };
        var controls = new HBoxContainer();
        controls.AddChild(slider);
        controls.AddChild(value);
        Row(rows, label, controls);
        slider.ValueChanged += number => {
            Changed?.Invoke(set(options, (int)number));
            Update(options);
        };
        reflect.Add(Update);
        void Update(ClientOptions current)
        {
            var number = get(current);
            slider.SetValueNoSignal(number);
            value.Text = number.ToString();
        }
    }

    internal static string RunBindingText(ClientBindings bindings)
    {
        var key = bindings.Get(ClientInputDevice.Keyboard, ClientAction.Run);
        var pad = bindings.Get(ClientInputDevice.Gamepad, ClientAction.Run);
        return string.Join(" / ", new[] { key, pad }.Where(binding => binding.Bound).Select(binding => binding.ToString()))
            is { Length: > 0 } text ? text : "Unbound";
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
