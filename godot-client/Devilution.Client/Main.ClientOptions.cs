using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private const string SettingsPath = "user://settings.cfg";
    private ClientOptions options = new();
    private ClientOptions savedOptions = new();
    private OptionsPresentation? optionsPanel;
    private bool persistentOptions;
    private double optionsSaveDelay;

    private void LoadClientOptions()
    {
        persistentOptions = DisplayServer.GetName() != "headless"
            && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"));
        if (persistentOptions) {
            using var config = new ConfigFile();
            if (config.Load(SettingsPath) == Error.Ok)
                options = ClientOptions.Load(new ConfigFileSettingsStore(config));
        }
        savedOptions = options;
        ApplyLocalOptions(null);
        LoadGameSpeed();
    }

    private void InstallOptionsPanel(HudPresentation presentation)
    {
        optionsPanel = new OptionsPresentation();
        AddChild(optionsPanel);
        optionsPanel.Changed += SetClientOptions;
        optionsPanel.SpeedRequested += SetOptionsGameSpeed;
        optionsPanel.VisibilityChanged += () => {
            presentation.OptionsOpen = OptionsOpen;
            if (!OptionsOpen) RestoreMenuAfterOptions();
        };
        presentation.OptionsRequested += () => {
            if (sessionMenus is not null && client?.IsConnected == true) OpenGameMenu(optionsFirst: true);
            else OpenOptionsPanel();
        };
        presentation.GroundLabelsChanged += enabled => SetClientOptions(options with { GroundLabels = enabled });
        presentation.BrightnessChanged += ApplyBrightness;
        presentation.SmoothLightingChanged += enabled => SetClientOptions(options with { SmoothLighting = enabled });
        presentation.HelperOverlaysChanged += enabled => SetClientOptions(options with { HelperOverlays = enabled });
        presentation.AccessibilityChanged += (contrast, diagnostics) =>
            SetClientOptions(options with { HighContrast = contrast, Diagnostics = diagnostics });
    }

    private bool OptionsOpen => optionsPanel?.Visible == true;

    private void OpenOptionsPanel()
    {
        heldMouseWalk = false;
        heldEntityAttack.Release();
        CancelTravel("Travel cancelled by the options menu.");
        optionsPanel!.Open(options, CurrentSpeedOption());
    }

    private void SetClientOptions(ClientOptions value)
    {
        value = value.Normalize();
        if (value == options) return;
        var previous = options;
        options = value;
        ApplyLocalOptions(previous);
        optionsPanel?.Reflect(options);
        if (persistentOptions) optionsSaveDelay = 0.25;
    }

    private void ApplyLocalOptions(ClientOptions? before)
    {
        if (options.Brightness != before?.Brightness) {
            screenBrightness.SetBrightness(options.Brightness);
            hud?.SetBrightness(options.Brightness);
        }
        if (options.SmoothLighting != before?.SmoothLighting) {
            world?.SetSmoothLighting(options.SmoothLighting);
            hud?.SetSmoothLighting(options.SmoothLighting);
        }
        if (options.HelperOverlays != before?.HelperOverlays) {
            if (world is not null) world.ShowHelperOverlays = options.HelperOverlays;
            hud?.SetHelperOverlays(options.HelperOverlays);
        }
        if (options.HighContrast != before?.HighContrast || options.Diagnostics != before?.Diagnostics)
            hud?.SetAccessibility(options.HighContrast, options.Diagnostics);
        hud?.ApplyInformationOptions(options);
        if (Audio is not null) {
            if (options.Audio != before?.Audio) Audio.SetSettings(options.Audio);
            if (options.WalkingVolume != before?.WalkingVolume || options.AutoEquipVolume != before?.AutoEquipVolume)
                Audio.SetEffectVolumes(options.WalkingVolume, options.AutoEquipVolume);
            if (options.MuteOnFocusLoss != before?.MuteOnFocusLoss) UpdateNativeAudioScene();
        }
        if (persistentOptions) ApplyDisplayOptions(before);
    }

    private void ApplyDisplayOptions(ClientOptions? before)
    {
        var window = GetWindow();
        if (options.Fullscreen != before?.Fullscreen && (before is not null || options.Fullscreen))
            window.Mode = options.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        if (!options.Fullscreen && (options.ResolutionWidth != before?.ResolutionWidth || before?.Fullscreen == true)
            && (before is not null || options.ResolutionWidth != 0)) {
            window.Size = options.ResolutionWidth == 0
                ? new Vector2I(1280, 720) : new Vector2I(options.ResolutionWidth, options.ResolutionHeight);
        }
        if (options.Scaling != before?.Scaling && (before is not null || options.Scaling != ClientScaling.Responsive)) {
            window.ContentScaleSize = options.Scaling == ClientScaling.Responsive ? Vector2I.Zero : new Vector2I(960, 600);
            window.ContentScaleMode = options.Scaling == ClientScaling.Responsive
                ? Window.ContentScaleModeEnum.Disabled : Window.ContentScaleModeEnum.CanvasItems;
            window.ContentScaleStretch = options.Scaling == ClientScaling.Integer
                ? Window.ContentScaleStretchEnum.Integer : Window.ContentScaleStretchEnum.Fractional;
            window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        }
        if (options.VSync != before?.VSync && (before is not null || !options.VSync))
            DisplayServer.WindowSetVsyncMode(options.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        if (options.FrameLimit != before?.FrameLimit && (before is not null || options.FrameLimit != 60))
            Engine.MaxFps = options.FrameLimit;
    }

    private void UpdateOptions(double delta)
    {
        if (OptionsOpen) {
            if (sessionTransition || characterSetup?.Visible == true) optionsPanel!.Hide();
            else optionsPanel!.ObserveSpeed(CurrentSpeedOption());
        }
        if (optionsSaveDelay <= 0) return;
        optionsSaveDelay -= delta;
        if (optionsSaveDelay <= 0) FlushOptions();
    }

    private void FlushOptions(bool exiting = false)
    {
        optionsSaveDelay = 0;
        if (options == savedOptions) return;
        var path = ProjectSettings.GlobalizePath(SettingsPath);
        try {
            using var lease = ClientSettingsWriteLease.Acquire(path, exiting ? TimeSpan.FromMilliseconds(250) : TimeSpan.Zero);
            if (lease is null) {
                if (exiting) GD.PushWarning("Client options could not acquire the settings file before exit.");
                else optionsSaveDelay = 0.25;
                return;
            }

            using var config = new ConfigFile();
            var load = config.Load(path);
            if (load is not (Error.Ok or Error.FileNotFound)) {
                GD.PushWarning($"Client options could not read the current settings file: {load}.");
                return;
            }
            if (!options.Save(new ConfigFileSettingsStore(config), savedOptions)) return;
            var temporary = path + ".tmp";
            try {
                var error = config.Save(temporary);
                if (error != Error.Ok) {
                    GD.PushWarning($"Client options could not save settings: {error}.");
                    return;
                }
                File.Move(temporary, path, overwrite: true);
                savedOptions = options;
            } finally {
                File.Delete(temporary);
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            GD.PushWarning($"Client options could not save settings: {error.Message}");
        }
    }

    private void ApplyBrightness(int brightness) => SetClientOptions(options with { Brightness = brightness });
}
