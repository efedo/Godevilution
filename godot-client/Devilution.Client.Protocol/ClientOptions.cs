using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public enum ClientScaling { Responsive, Fit, Integer }

/**
 * How scaled pixels are sampled, in Classic's frame upscale and the Debug world zoom alike. Sharp keeps whole native
 * pixels and blends only the one screen pixel where two meet (area sampling); Nearest repeats pixels; Smooth blends
 * them. Shrinking always averages the covered pixels, so nothing is dropped.
 */
public enum ClientScalingFilter { Sharp, Nearest, Smooth }

/** The Debug world zoom about the hero, in percent steps; Classic keeps the native view. */
public static class DebugWorldZoom
{
    public const int Default = 100;
    // Zoomed out the world lays out a larger view; 75% bounds it (and its index SubViewport) to 4/3 of the frame.
    public static IReadOnlyList<int> Steps { get; } = [75, 100, 150, 200, 250, 300];
    public static int Min => Steps[0];
    public static int Max => Steps[^1];

    /** The step nearest to a saved or requested value, within the limits. */
    public static int Normalize(int percent)
    {
        var clamped = Math.Clamp(percent, Min, Max);
        return Steps.MinBy(step => Math.Abs(step - clamped));
    }

    /** One step in (positive) or out (negative), stopping at the limits. */
    public static int Step(int percent, int direction)
    {
        var index = Steps.ToList().IndexOf(Normalize(percent));
        return Steps[Math.Clamp(index + Math.Sign(direction), 0, Steps.Count - 1)];
    }
}
public enum ClientIntro { Off, Once, On }
public enum ClientSplash { None, Title, LogoAndTitle }

/** Settings belong to the client account. Server capabilities are supplied separately by the live connection. */
public sealed record ClientOptions
{
    public const string VersionSection = "settings";
    public const string VersionKey = "version";
    public const int Version = 1;
    public NativeAudioSettings Audio { get; init; } = NativeAudioSettings.Default;
    public ClientIntro Intro { get; init; } = ClientIntro.Once;
    public ClientSplash Splash { get; init; } = ClientSplash.LogoAndTitle;
    public int Brightness { get; init; } = NativeBrightnessSetting.Default;
    public uint GameSpeed { get; init; } = GameSpeedLimits.Minimum;
    public bool SmoothLighting { get; init; } = SmoothLightingSetting.Default;
    public bool HelperOverlays { get; init; } = HelperOverlaySetting.Default;
    public bool HighContrast { get; init; }
    public bool Diagnostics { get; init; }
    public bool Fullscreen { get; init; }
    public int ResolutionWidth { get; init; }
    public ClientScaling Scaling { get; init; }
    public ClientScalingFilter ScalingFilter { get; init; }
    /** Debug only: the world zoom in percent (DebugWorldZoom). */
    public int DebugZoom { get; init; } = DebugWorldZoom.Default;
    public bool VSync { get; init; } = true;
    public int FrameLimit { get; init; } = 60;
    public int WalkingVolume { get; init; }
    public int AutoEquipVolume { get; init; }
    public bool MuteOnFocusLoss { get; init; } = true;
    public bool FloatingItemInfo { get; init; }
    public bool GroundLabels { get; init; }
    public bool MonsterType { get; init; }
    public bool EnemyHealthBar { get; init; }
    public bool ResourceValues { get; init; }
    public bool ExperienceBar { get; init; }
    /** showMultiplayerPartyInfo: Classic multiplayer party portraits, off by default as in DevilutionX. */
    public bool PartyInfo { get; init; }
    // Missing in older settings files, which therefore open in the default interface.
    public ClientInterface Interface { get; init; } = ClientInterfaceSelection.DefaultInterface;
    public ClientBindings Bindings { get; init; } = ClientBindings.For(ClientInterfaceSelection.DefaultInterface);
    public string Language { get; init; } = "en";
    public bool QuickCast { get; init; }
    public bool Zoom { get; init; }
    public bool ColorCycling { get; init; } = true;
    public bool ShowFps { get; init; }
    public bool GrabInput { get; init; }
    public bool PauseOnFocusLoss { get; init; }
    public bool ShowStoreItemGraphics { get; init; } = true;
    public bool WalkingSound { get; init; } = true;
    public bool ItemPickupSound { get; init; }
    public string AudioDevice { get; init; } = "";

    public int ResolutionHeight => ResolutionWidth switch { 960 => 600, 1280 => 720, 1600 => 900, 1920 => 1080, _ => 0 };

    public ClientOptions Normalize() => this with {
        Audio = Audio.Normalize(),
        Interface = Enum.IsDefined(Interface) ? Interface : ClientInterfaceSelection.DefaultInterface,
        Bindings = Bindings.WithProfile(Enum.IsDefined(Interface) ? Interface : ClientInterfaceSelection.DefaultInterface),
        Language = NativeClientLanguage.Resolve(Language),
        Intro = Enum.IsDefined(Intro) ? Intro : ClientIntro.Once,
        Splash = Enum.IsDefined(Splash) ? Splash : ClientSplash.LogoAndTitle,
        Brightness = NativeBrightness.Normalize(Brightness),
        GameSpeed = GameSpeedLimits.NearestStep(Math.Clamp(GameSpeed, GameSpeedLimits.Minimum, GameSpeedLimits.Maximum)),
        ResolutionWidth = ResolutionHeight != 0 ? ResolutionWidth : 0,
        Scaling = Enum.IsDefined(Scaling) ? Scaling : ClientScaling.Responsive,
        ScalingFilter = Enum.IsDefined(ScalingFilter) ? ScalingFilter : ClientScalingFilter.Sharp,
        DebugZoom = DebugWorldZoom.Normalize(DebugZoom),
        FrameLimit = Math.Clamp(FrameLimit, 0, 360),
        WalkingVolume = Math.Clamp(WalkingVolume, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume),
        AutoEquipVolume = Math.Clamp(AutoEquipVolume, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume),
    };

    public static ClientOptions Load(IClientSettingsStore store)
    {
        int Read(string section, string key, int fallback = 0) => store.TryGetInt(section, key, out var value) ? value : fallback;
        bool Flag(string section, string key, bool fallback = false) => Read(section, key, fallback ? 1 : 0) != 0;
        var ui = (ClientInterface)Read("interface", "mode", (int)ClientInterfaceSelection.DefaultInterface);
        if (!Enum.IsDefined(ui)) ui = ClientInterfaceSelection.DefaultInterface;
        return new ClientOptions {
            Audio = NativeAudioSettings.Load(store),
            Interface = ui,
            Intro = (ClientIntro)Read("startup", "diablo_intro", (int)ClientIntro.Once),
            Splash = (ClientSplash)Read("startup", "splash", (int)ClientSplash.LogoAndTitle),
            Brightness = NativeBrightnessSetting.Load(store),
            GameSpeed = (uint)Math.Max(1, Read("gameplay", "game_speed", 1)),
            SmoothLighting = SmoothLightingSetting.Load(store),
            HelperOverlays = HelperOverlaySetting.Load(store),
            HighContrast = Flag("interface", "high_contrast"),
            Diagnostics = Flag("interface", "diagnostics"),
            Fullscreen = Flag("graphics", "fullscreen"),
            ResolutionWidth = Read("graphics", "resolution_width"),
            Scaling = (ClientScaling)Read("graphics", "scaling"),
            ScalingFilter = (ClientScalingFilter)Read("graphics", "scaling_filter"),
            DebugZoom = Read("graphics", "debug_zoom", DebugWorldZoom.Default),
            VSync = Flag("graphics", "vsync", true),
            FrameLimit = Read("graphics", "frame_limit", 60),
            WalkingVolume = Read("audio", "walking_volume"),
            AutoEquipVolume = Read("audio", "auto_equip_volume"),
            MuteOnFocusLoss = Flag("audio", "mute_on_focus_loss", true),
            FloatingItemInfo = Flag("interface", "floating_item_info"),
            GroundLabels = Flag("interface", "ground_labels"),
            MonsterType = Flag("interface", "monster_type"),
            EnemyHealthBar = Flag("interface", "enemy_health_bar"),
            ResourceValues = Flag("interface", "resource_values"),
            ExperienceBar = Flag("interface", "experience_bar"),
            PartyInfo = Flag("interface", "party_info"),
            Bindings = ClientBindings.Load(store, ui),
            Language = store.TryGetString("language", "code", out var language) ? language : "en",
            QuickCast = Flag("gameplay", "quick_cast"),
            Zoom = Flag("graphics", "zoom"),
            ColorCycling = Flag("graphics", "color_cycling", true),
            ShowFps = Flag("graphics", "show_fps"),
            GrabInput = Flag("gameplay", "grab_input"),
            PauseOnFocusLoss = Flag("gameplay", "pause_on_focus_loss"),
            ShowStoreItemGraphics = Flag("interface", "store_item_graphics", true),
            WalkingSound = Flag("audio", "walking_sound", true),
            ItemPickupSound = Flag("audio", "item_pickup_sound"),
            AudioDevice = store.TryGetString("audio", "device", out var device) ? device : "",
        }.Normalize();
    }

    /** Upgrade legacy settings in place. Only write changes when given this window's last saved values. */
    public bool Save(IClientSettingsStore store, ClientOptions? previous = null)
    {
        if (store.TryGetInt(VersionSection, VersionKey, out var version) && version > Version)
            return false;
        var value = Normalize();
        var before = previous?.Normalize();
        void Int(string section, string key, int current, int? prior)
        {
            if (current != prior) store.SetInt(section, key, current);
        }
        void Flag(string section, string key, bool current, bool? prior)
        {
            if (current != prior) store.SetInt(section, key, current ? 1 : 0);
        }
        value.Audio.Save(store, before?.Audio);
        Int("interface", "mode", (int)value.Interface, (int?)before?.Interface);
        Int("startup", "diablo_intro", (int)value.Intro, (int?)before?.Intro);
        Int("startup", "splash", (int)value.Splash, (int?)before?.Splash);
        if (value.Brightness != before?.Brightness) NativeBrightnessSetting.Save(store, value.Brightness);
        if (value.SmoothLighting != before?.SmoothLighting) SmoothLightingSetting.Save(store, value.SmoothLighting);
        if (value.HelperOverlays != before?.HelperOverlays) HelperOverlaySetting.Save(store, value.HelperOverlays);
        Int("gameplay", "game_speed", (int)value.GameSpeed, (int?)before?.GameSpeed);
        Flag("interface", "high_contrast", value.HighContrast, before?.HighContrast);
        Flag("interface", "diagnostics", value.Diagnostics, before?.Diagnostics);
        Flag("graphics", "fullscreen", value.Fullscreen, before?.Fullscreen);
        Int("graphics", "resolution_width", value.ResolutionWidth, before?.ResolutionWidth);
        Int("graphics", "scaling", (int)value.Scaling, (int?)before?.Scaling);
        Int("graphics", "scaling_filter", (int)value.ScalingFilter, (int?)before?.ScalingFilter);
        Int("graphics", "debug_zoom", value.DebugZoom, before?.DebugZoom);
        Flag("graphics", "vsync", value.VSync, before?.VSync);
        Int("graphics", "frame_limit", value.FrameLimit, before?.FrameLimit);
        Int("audio", "walking_volume", value.WalkingVolume, before?.WalkingVolume);
        Int("audio", "auto_equip_volume", value.AutoEquipVolume, before?.AutoEquipVolume);
        Flag("audio", "mute_on_focus_loss", value.MuteOnFocusLoss, before?.MuteOnFocusLoss);
        Flag("interface", "floating_item_info", value.FloatingItemInfo, before?.FloatingItemInfo);
        Flag("interface", "ground_labels", value.GroundLabels, before?.GroundLabels);
        Flag("interface", "monster_type", value.MonsterType, before?.MonsterType);
        Flag("interface", "enemy_health_bar", value.EnemyHealthBar, before?.EnemyHealthBar);
        Flag("interface", "resource_values", value.ResourceValues, before?.ResourceValues);
        Flag("interface", "experience_bar", value.ExperienceBar, before?.ExperienceBar);
        Flag("interface", "party_info", value.PartyInfo, before?.PartyInfo);
        value.Bindings.Save(store, before?.Bindings);
        if (value.Language != before?.Language) store.SetString("language", "code", value.Language);
        Flag("gameplay", "quick_cast", value.QuickCast, before?.QuickCast);
        Flag("graphics", "zoom", value.Zoom, before?.Zoom);
        Flag("graphics", "color_cycling", value.ColorCycling, before?.ColorCycling);
        Flag("graphics", "show_fps", value.ShowFps, before?.ShowFps);
        Flag("gameplay", "grab_input", value.GrabInput, before?.GrabInput);
        Flag("gameplay", "pause_on_focus_loss", value.PauseOnFocusLoss, before?.PauseOnFocusLoss);
        Flag("interface", "store_item_graphics", value.ShowStoreItemGraphics, before?.ShowStoreItemGraphics);
        Flag("audio", "walking_sound", value.WalkingSound, before?.WalkingSound);
        Flag("audio", "item_pickup_sound", value.ItemPickupSound, before?.ItemPickupSound);
        if (value.AudioDevice != before?.AudioDevice) store.SetString("audio", "device", value.AudioDevice);
        store.SetInt(VersionSection, VersionKey, Version);
        return true;
    }
}

/** A saved preference is distinct from the host's currently applied speed. */
public readonly record struct ClientSpeedOption(GameMode Mode, bool Connected, bool HostCanControl, uint Applied)
{
    public bool Editable => Connected && HostCanControl && Mode == GameMode.SinglePlayer;
    public bool TryRequest(uint step, out uint request)
    {
        request = step;
        return Editable && GameSpeedLimits.IsValid(step);
    }
}
