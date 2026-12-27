using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private const string SettingsPath = "user://settings.cfg";
    private ClientOptions options = new();
    private ClientOptions savedOptions = new();
    private OptionsPresentation? optionsPanel;
    private ClientBindingsPresentation? bindingsPanel;
    private Translation? clientTranslation;
    private Label? fpsLabel;
    private int displayedFps = -1;
    private bool BindingsOpen => bindingsPanel?.Visible == true;
    private AuthoritativeClient? focusPauseClient;
    private NativeFocusPause focusPause = new();
    private long? focusPauseEpoch;
    private bool persistentOptions;
    private double optionsSaveDelay;
    // The saved interface choice, which may differ from this run's (an override, acceptance or a missing UI pack).
    private ClientInterface interfaceChoice = ClientInterfaceSelection.DefaultInterface;
    private bool interfaceChoiceChanged;
    // An override, an acceptance run or headless decides this run's interface; the runtime switch does nothing then.
    private bool interfaceForced;

    private void LoadClientOptions()
    {
        var acceptancePhase = System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE");
        var classicCapture = acceptancePhase == Acceptance.ClassicCapturePlan.Phase;
        var presentationCapture = acceptancePhase == Acceptance.PresentationCaptureEvidence.Phase || classicCapture;
        persistentOptions = DisplayServer.GetName() != "headless"
            && (string.IsNullOrEmpty(acceptancePhase) || presentationCapture);
        if (persistentOptions) {
            using var config = new ConfigFile();
            if (config.Load(SettingsPath) == Error.Ok)
                options = ClientOptions.Load(new ConfigFileSettingsStore(config));
        }
        // The presentation capture gets fresh, launcher-isolated user data.
        // A focus change must not mute the evidence while the scenario runs unattended.
        if (presentationCapture || DiabloAcceptance) options = options with { MuteOnFocusLoss = false };
        interfaceChoice = options.Interface;
        // An override, an acceptance run or a missing UI pack changes this run only, never the saved choice.
        var effective = ResolveInterface(!string.IsNullOrEmpty(acceptancePhase), classicCapture);
        interfaceForced = ClientInterfaceSelection.IsForced(System.Environment.GetEnvironmentVariable(ClientInterfaceSelection.EnvironmentVariable),
            !string.IsNullOrEmpty(acceptancePhase), DisplayServer.GetName() == "headless", classicCapture);
        if (effective != options.Interface) options = (options with { Interface = effective }).Normalize();
        savedOptions = options;
        ApplyLocalOptions(null);
        LoadGameSpeed();
    }

    private void InstallOptionsPanel(HudPresentation presentation)
    {
        optionsPanel = new OptionsPresentation();
        AddChild(optionsPanel);
        optionsPanel.BindingsRequested += OpenBindingsPanel;
        optionsPanel.Changed += SetClientOptions;
        optionsPanel.SpeedRequested += SetOptionsGameSpeed;
        optionsPanel.VisibilityChanged += () => {
            presentation.OptionsOpen = OptionsOpen;
            if (!OptionsOpen) {
                bindingsPanel?.Close();
                RestoreMenuAfterOptions();
            }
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

    private void OpenBindingsPanel()
    {
        if (bindingsPanel is null) {
            bindingsPanel = new ClientBindingsPresentation();
            AddChild(bindingsPanel);
            bindingsPanel.Changed += bindings => SetClientOptions(options with { Bindings = bindings });
        }
        bindingsPanel.Open(options.Bindings);
    }

    private void OpenOptionsPanel()
    {
        heldMouseWalk = false;
        heldEntityAttack.Release();
        CancelTravel("Travel cancelled by the options menu.");
        optionsPanel!.Open(options, CurrentSpeedOption(), CurrentNativeOptionAvailability(), AudioServer.GetOutputDeviceList());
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
        ApplyInterface(before);
        if (options.Bindings != before?.Bindings) clientBindings.Apply(options.Bindings);
        if (options.Language != before?.Language && persistentOptions) ApplyClientLanguage();
        if (world is not null) world.NativeColorCycling = options.ColorCycling;
        if (options.ShowFps != before?.ShowFps) SetFpsVisible(options.ShowFps);
        if (options.Brightness != before?.Brightness) {
            screenBrightness.SetBrightness(options.Brightness);
            hud?.SetBrightness(options.Brightness);
        }
        if (options.SmoothLighting != before?.SmoothLighting) {
            world?.SetSmoothLighting(options.SmoothLighting);
            hud?.SetSmoothLighting(options.SmoothLighting);
        }
        if (options.HelperOverlays != before?.HelperOverlays || options.Interface != before?.Interface) {
            // Classic hides the Debug world overlays until its settings menu offers them.
            if (world is not null) world.ShowHelperOverlays = options.HelperOverlays && !ClassicInterface;
            hud?.SetHelperOverlays(options.HelperOverlays);
        }
        if (options.HighContrast != before?.HighContrast || options.Diagnostics != before?.Diagnostics)
            hud?.SetAccessibility(options.HighContrast, options.Diagnostics);
        hud?.ApplyInformationOptions(options);
        if (Audio is not null) {
            if (options.Audio != before?.Audio) Audio.SetSettings(options.Audio);
            if (options.WalkingVolume != before?.WalkingVolume || options.WalkingSound != before?.WalkingSound
                || options.AutoEquipVolume != before?.AutoEquipVolume)
                ApplyEffectVolumes();
            if (options.MuteOnFocusLoss != before?.MuteOnFocusLoss) UpdateNativeAudioScene();
        }
        if (persistentOptions) ApplyDisplayOptions(before);
    }

    private void ApplyDisplayOptions(ClientOptions? before)
    {
        var window = GetWindow();
        if (options.AudioDevice != before?.AudioDevice && (before is not null || options.AudioDevice.Length > 0)) {
            var outputs = AudioServer.GetOutputDeviceList();
            AudioServer.OutputDevice = outputs.Contains(options.AudioDevice, StringComparer.Ordinal) ? options.AudioDevice : "Default";
        }
        if (options.Fullscreen != before?.Fullscreen && (before is not null || options.Fullscreen))
            window.Mode = options.Fullscreen ? Window.ModeEnum.Fullscreen : Window.ModeEnum.Windowed;
        if (!options.Fullscreen && (options.ResolutionWidth != before?.ResolutionWidth || before?.Fullscreen == true)
            && (before is not null || options.ResolutionWidth != 0)) {
            window.Size = options.ResolutionWidth == 0
                ? new Vector2I(1280, 720) : new Vector2I(options.ResolutionWidth, options.ResolutionHeight);
        }
        ApplyFrame(window);
        if (options.VSync != before?.VSync && (before is not null || !options.VSync))
            DisplayServer.WindowSetVsyncMode(options.VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        if (options.FrameLimit != before?.FrameLimit && (before is not null || options.FrameLimit != 60))
            Engine.MaxFps = options.FrameLimit;
    }

    private void UpdateOptions(double delta)
    {
        UpdateNativeTitle();
        ObserveClassicGameMenu();
        ObserveClassicMultiplayer();
        UpdateClassicSettingsTimer();
        if (persistentOptions) {
            UpdateWindowInput();
            UpdateFocusPause(delta);
        }
        if (fpsLabel?.Visible == true) {
            var fps = (int)Engine.GetFramesPerSecond();
            if (displayedFps != fps) {
                displayedFps = fps;
                fpsLabel.Text = $"{fps} FPS";
            }
        }
        if (OptionsOpen) {
            if (sessionTransition || characterSetup?.Visible == true) optionsPanel!.Hide();
            else {
                optionsPanel!.ObserveSpeed(CurrentSpeedOption());
                optionsPanel.ObserveOptions(CurrentNativeOptionAvailability());
            }
        }
        if (optionsSaveDelay <= 0) return;
        optionsSaveDelay -= delta;
        if (optionsSaveDelay <= 0) FlushOptions();
    }

    private void FlushOptions(bool exiting = false)
    {
        optionsSaveDelay = 0;
        if (options == savedOptions && changedSpellHotkeys.Count == 0 && !interfaceChoiceChanged) return;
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
            var store = new ConfigFileSettingsStore(config);
            if (!options.Save(store, savedOptions)) return;
            foreach (var (key, hotkeys) in changedSpellHotkeys)
                hotkeys.Save(store, key);
            if (interfaceChoiceChanged) store.SetInt("interface", "mode", (int)interfaceChoice);
            var temporary = path + ".tmp";
            try {
                var error = config.Save(temporary);
                if (error != Error.Ok) {
                    GD.PushWarning($"Client options could not save settings: {error}.");
                    return;
                }
                File.Move(temporary, path, overwrite: true);
                savedOptions = options;
                changedSpellHotkeys.Clear();
                interfaceChoiceChanged = false;
            } finally {
                File.Delete(temporary);
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            GD.PushWarning($"Client options could not save settings: {error.Message}");
        }
    }

    private void ApplyClientLanguage()
    {
        if (clientTranslation is not null) {
            TranslationServer.RemoveTranslation(clientTranslation);
            clientTranslation.Dispose();
            clientTranslation = null;
        }
        if (options.Language != "en") {
            clientTranslation = new Translation { Locale = options.Language };
            foreach (var (source, translated) in NativeClientLanguage.Load(options.Language))
                clientTranslation.AddMessage(source, translated);
            TranslationServer.AddTranslation(clientTranslation);
        }
        // Use the neutral setting for missing messages, regardless of the OS language.
        TranslationServer.SetLocale(options.Language);
    }

    private void ApplyWorldZoom()
    {
        if (world is null) return;
        var transform = WorldZoomTransform.Resolve(options.Zoom, ClassicInterface ? DebugWorldZoom.Default : options.DebugZoom,
            worldFrame.Size.X, worldFrame.Size.Y);
        var offset = new Vector2(transform.OffsetX, transform.OffsetY);
        var scale = new Vector2(transform.Scale, transform.Scale);
        if (world.Position != offset) world.Position = offset;
        if (world.Scale != scale) world.Scale = scale;
        world.ViewSize = new Vector2(transform.ViewWidth, transform.ViewHeight);
        world.ScalingFilter = options.ScalingFilter;
    }

    /** The Debug zoom keys and wheel: one DebugWorldZoom step, saved with the options. */
    private void StepDebugZoom(int direction)
    {
        if (ClassicInterface) return;
        SetClientOptions(options with { DebugZoom = DebugWorldZoom.Step(options.DebugZoom, direction) });
    }

    private void SetFpsVisible(bool visible)
    {
        if (fpsLabel is null && visible) {
            var layer = new CanvasLayer { Layer = 31 };
            AddChild(layer);
            fpsLabel = new Label { Position = new(8, 4), MouseFilter = Control.MouseFilterEnum.Ignore };
            layer.AddChild(fpsLabel);
        }
        if (fpsLabel is not null) fpsLabel.Visible = visible;
    }

    private void UpdateWindowInput()
    {
        var confine = options.GrabInput && audioFocused && !NativeScreensBlockGameplay;
        var current = Input.MouseMode;
        var next = current switch {
            Input.MouseModeEnum.Visible when confine => Input.MouseModeEnum.Confined,
            Input.MouseModeEnum.Hidden when confine => Input.MouseModeEnum.ConfinedHidden,
            Input.MouseModeEnum.Confined when !confine => Input.MouseModeEnum.Visible,
            Input.MouseModeEnum.ConfinedHidden when !confine => Input.MouseModeEnum.Hidden,
            _ => current,
        };
        if (next != current) Input.MouseMode = next;
    }

    private NativeOptionAvailability CurrentNativeOptionAvailability()
        => new(client?.ServerGameMode ?? Devilution.Protocol.V1.GameMode.Unspecified,
            client?.IsConnected == true, client?.CanPauseSession == true);

    private void UpdateFocusPause(double delta)
    {
        var active = client;
        if (!ReferenceEquals(focusPauseClient, active)) {
            focusPauseClient = active;
            focusPause = new NativeFocusPause();
            focusPauseEpoch = null;
        }
        if (active?.IsConnected != true || sessionTransition) return;

        var controller = focusPause;
        var epoch = active.InitialConnectionObservation?.AttemptEpoch;
        if (focusPauseEpoch != epoch && !menuBusy) {
            focusPauseEpoch = epoch;
            controller.Reconnected(active.SessionPaused);
        }
        if (gameplayPaused != active.SessionPaused) SetNativeGameplayPaused(active.SessionPaused);
        var action = controller.Observe(delta, options.PauseOnFocusLoss, audioFocused,
            menuBusy || active.SessionMenuRequestPending || NativeScreensBlockGameplay,
            CurrentNativeOptionAvailability().CanPauseOnFocusLoss, active.SessionPaused, menuFlow.InGameMenu);
        if (action == NativeFocusPauseAction.None) return;

        var operation = action == NativeFocusPauseAction.Pause
            ? Devilution.Protocol.V1.SessionMenuOperation.Pause : Devilution.Protocol.V1.SessionMenuOperation.Resume;
        RunMenuOperation(async () => {
            var accepted = false;
            try {
                await ApplyMenuOperationAsync(operation);
                accepted = true;
            } finally {
                controller.Complete(active.IsConnected, accepted, active.SessionPaused, active.SessionMenuRequestPending);
            }
        });
    }

    /**
     * The settings menu's Interface entry: the same runtime switch as the hotkey, after the menu has finished its
     * select. A forced run (an override) only saves the choice for the next start, as before.
     */
    private void ChooseInterfaceFromSettings(ClientInterface choice)
    {
        if (interfaceForced) {
            if (choice == interfaceChoice) return;
            interfaceChoice = choice;
            interfaceChoiceChanged = true;
            if (persistentOptions) optionsSaveDelay = 0.25;
            return;
        }
        Callable.From(() => SwitchInterface(choice)).CallDeferred();
    }

    private void ApplyBrightness(int brightness) => SetClientOptions(options with { Brightness = brightness });
}
