namespace Devilution.Client.Protocol;

/** User volumes use native slider units from -1600 through 0. Muting preserves those volumes. */
public readonly record struct NativeAudioSettings(int MusicVolume, int SfxVolume, bool MusicMuted, bool SfxMuted)
{
    public const string Section = "audio";
    public const int MinVolume = -1600;
    public const int MaxVolume = 0;
    public static NativeAudioSettings Default => new(MaxVolume, MaxVolume, false, false);

    // GamemenuMusicVolume and GamemenuSoundVolume stop playback at VOLUME_MIN.
    // The saved mute flags still describe the independent user switches.
    public bool MusicOff => MusicMuted || MusicVolume <= MinVolume;
    public bool SfxOff => SfxMuted || SfxVolume <= MinVolume;

    // GamemenuMusicVolume/GamemenuSoundVolume enable playback when a slider rises above VOLUME_MIN.
    public NativeAudioSettings AdjustMusicSlider(int volume)
        => this with { MusicVolume = ClampVolume(volume), MusicMuted = volume <= MinVolume && MusicMuted };

    // monsters.cpp DoEnding overrides only music for the looped credits.
    public NativeAudioSettings WithCreditsMusic(bool playing)
        => playing ? this with { MusicVolume = MaxVolume, MusicMuted = false } : this;

    public NativeAudioSettings AdjustSoundSlider(int volume)
        => this with { SfxVolume = ClampVolume(volume), SfxMuted = volume <= MinVolume && SfxMuted };

    public NativeAudioSettings Normalize()
        => this with { MusicVolume = ClampVolume(MusicVolume), SfxVolume = ClampVolume(SfxVolume) };

    public static NativeAudioSettings Load(IClientSettingsStore store)
        => new NativeAudioSettings(Read(store, "music_volume"), Read(store, "sfx_volume"), Read(store, "music_muted") == 1, Read(store, "sfx_muted") == 1).Normalize();

    public void Save(IClientSettingsStore store, NativeAudioSettings? previous = null)
    {
        var settings = Normalize();
        var before = previous?.Normalize();
        if (settings.MusicVolume != before?.MusicVolume) store.SetInt(Section, "music_volume", settings.MusicVolume);
        if (settings.SfxVolume != before?.SfxVolume) store.SetInt(Section, "sfx_volume", settings.SfxVolume);
        if (settings.MusicMuted != before?.MusicMuted) store.SetInt(Section, "music_muted", settings.MusicMuted ? 1 : 0);
        if (settings.SfxMuted != before?.SfxMuted) store.SetInt(Section, "sfx_muted", settings.SfxMuted ? 1 : 0);
    }

    // SoundSample::VolumeLogToLinear remaps the user slider to [-10000, 0] before applying pow(10, level/3321.9281).
    public static float BusDecibels(int volume) => 20f * (ClampVolume(volume) * (10000f / -MinVolume) / 3321.9281f);

    private static int ClampVolume(int volume) => Math.Clamp(volume, MinVolume, MaxVolume);

    private static int Read(IClientSettingsStore store, string key) => store.TryGetInt(Section, key, out var value) ? value : 0;
}
