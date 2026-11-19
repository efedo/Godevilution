using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public enum ClientScaling { Responsive, Fit, Integer }

/** Settings belong to the client account. Server capabilities are supplied separately by the live connection. */
public sealed record ClientOptions
{
    public const string VersionSection = "settings";
    public const string VersionKey = "version";
    public const int Version = 1;
    public NativeAudioSettings Audio { get; init; } = NativeAudioSettings.Default;
    public int Brightness { get; init; } = NativeBrightnessSetting.Default;
    public uint GameSpeed { get; init; } = GameSpeedLimits.Minimum;
    public bool SmoothLighting { get; init; } = SmoothLightingSetting.Default;
    public bool HelperOverlays { get; init; } = HelperOverlaySetting.Default;
    public bool HighContrast { get; init; }
    public bool Diagnostics { get; init; }
    public bool Fullscreen { get; init; }
    public int ResolutionWidth { get; init; }
    public ClientScaling Scaling { get; init; }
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

    public int ResolutionHeight => ResolutionWidth switch { 960 => 600, 1280 => 720, 1600 => 900, 1920 => 1080, _ => 0 };

    public ClientOptions Normalize() => this with {
        Audio = Audio.Normalize(),
        Brightness = NativeBrightness.Normalize(Brightness),
        GameSpeed = GameSpeedLimits.NearestStep(Math.Clamp(GameSpeed, GameSpeedLimits.Minimum, GameSpeedLimits.Maximum)),
        ResolutionWidth = ResolutionHeight != 0 ? ResolutionWidth : 0,
        Scaling = Enum.IsDefined(Scaling) ? Scaling : ClientScaling.Responsive,
        FrameLimit = Math.Clamp(FrameLimit, 0, 360),
        WalkingVolume = Math.Clamp(WalkingVolume, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume),
        AutoEquipVolume = Math.Clamp(AutoEquipVolume, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume),
    };

    public static ClientOptions Load(IClientSettingsStore store)
    {
        int Read(string section, string key, int fallback = 0) => store.TryGetInt(section, key, out var value) ? value : fallback;
        bool Flag(string section, string key, bool fallback = false) => Read(section, key, fallback ? 1 : 0) != 0;
        return new ClientOptions {
            Audio = NativeAudioSettings.Load(store),
            Brightness = NativeBrightnessSetting.Load(store),
            GameSpeed = (uint)Math.Max(1, Read("gameplay", "game_speed", 1)),
            SmoothLighting = SmoothLightingSetting.Load(store),
            HelperOverlays = HelperOverlaySetting.Load(store),
            HighContrast = Flag("interface", "high_contrast"),
            Diagnostics = Flag("interface", "diagnostics"),
            Fullscreen = Flag("graphics", "fullscreen"),
            ResolutionWidth = Read("graphics", "resolution_width"),
            Scaling = (ClientScaling)Read("graphics", "scaling"),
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
        }.Normalize();
    }

    /** Upgrade legacy settings in place. A newer writer's schema stays intact. */
    public bool Save(IClientSettingsStore store)
    {
        if (store.TryGetInt(VersionSection, VersionKey, out var version) && version > Version)
            return false;
        var value = Normalize();
        void Flag(string section, string key, bool enabled) => store.SetInt(section, key, enabled ? 1 : 0);
        value.Audio.Save(store);
        NativeBrightnessSetting.Save(store, value.Brightness);
        SmoothLightingSetting.Save(store, value.SmoothLighting);
        HelperOverlaySetting.Save(store, value.HelperOverlays);
        store.SetInt("gameplay", "game_speed", (int)value.GameSpeed);
        Flag("interface", "high_contrast", value.HighContrast);
        Flag("interface", "diagnostics", value.Diagnostics);
        Flag("graphics", "fullscreen", value.Fullscreen);
        store.SetInt("graphics", "resolution_width", value.ResolutionWidth);
        store.SetInt("graphics", "scaling", (int)value.Scaling);
        Flag("graphics", "vsync", value.VSync);
        store.SetInt("graphics", "frame_limit", value.FrameLimit);
        store.SetInt("audio", "walking_volume", value.WalkingVolume);
        store.SetInt("audio", "auto_equip_volume", value.AutoEquipVolume);
        Flag("audio", "mute_on_focus_loss", value.MuteOnFocusLoss);
        Flag("interface", "floating_item_info", value.FloatingItemInfo);
        Flag("interface", "ground_labels", value.GroundLabels);
        Flag("interface", "monster_type", value.MonsterType);
        Flag("interface", "enemy_health_bar", value.EnemyHealthBar);
        Flag("interface", "resource_values", value.ResourceValues);
        Flag("interface", "experience_bar", value.ExperienceBar);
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
