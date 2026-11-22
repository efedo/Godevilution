using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAudioSettingsTests
{
    [Fact]
    public void OldSettingsHaveNativeDefaultsAndIndependentMusicAndSfxRoundTrip()
    {
        var store = new MemorySettings();
        store.SetInt("graphics", "brightness", 60);
        Assert.Equal(NativeAudioSettings.Default, NativeAudioSettings.Load(store));
        var chosen = new NativeAudioSettings(-720, -988, MusicMuted: true, SfxMuted: false);
        chosen.Save(store);
        Assert.Equal(chosen, NativeAudioSettings.Load(store));
        Assert.True(store.TryGetInt("graphics", "brightness", out var brightness));
        Assert.Equal(60, brightness);
        Assert.Equal(-720, store.Values[("audio", "music_volume")]);
        Assert.Equal(-988, store.Values[("audio", "sfx_volume")]);
        Assert.Equal(1, store.Values[("audio", "music_muted")]);
        Assert.Equal(0, store.Values[("audio", "sfx_muted")]);
    }

    [Fact]
    public void PersistedValuesClampAndMuteDoesNotOverwriteTheSlider()
    {
        var store = new MemorySettings();
        store.SetInt("audio", "music_volume", int.MinValue);
        store.SetInt("audio", "sfx_volume", int.MaxValue);
        store.SetInt("audio", "music_muted", 2);
        store.SetInt("audio", "sfx_muted", 1);
        var loaded = NativeAudioSettings.Load(store);
        Assert.Equal(new NativeAudioSettings(-1600, 0, false, true), loaded);
        var updated = loaded with { SfxVolume = -500 };
        updated.Save(store);
        (updated with { SfxMuted = false }).Save(store);
        Assert.Equal(-500, NativeAudioSettings.Load(store).SfxVolume);
    }

    [Fact]
    public void SliderMinimumDisablesPlaybackWithoutChangingTheSavedMuteSwitches()
    {
        var minimum = NativeAudioSettings.MinVolume;
        var store = new MemorySettings();
        new NativeAudioSettings(minimum, minimum, MusicMuted: false, SfxMuted: true).Save(store);
        var saved = NativeAudioSettings.Load(store);
        Assert.True(saved.MusicOff);
        Assert.True(saved.SfxOff);
        Assert.True((saved with { SfxMuted = false }).SfxOff);
        Assert.False(saved.MusicMuted);
        Assert.True(saved.SfxMuted);
        var raised = saved with { MusicVolume = -400, SfxVolume = -400 };
        Assert.False(raised.MusicOff);
        Assert.True(raised.SfxOff);
        Assert.False((raised with { SfxMuted = false }).SfxOff);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-160, -6.0206f)]
    [InlineData(-800, -30.103f)]
    [InlineData(-1600, -60.206f)]
    public void BusGainMatchesTheNativeLogarithmicVolumeSlider(int volume, float decibels)
        => Assert.Equal(decibels, NativeAudioSettings.BusDecibels(volume), precision: 4);

    [Fact]
    public void CreditsTemporarilyForceOnlyMusicOnAtNativeFullVolume()
    {
        var original = new NativeAudioSettings(-1200, -840, MusicMuted: true, SfxMuted: true);
        var credits = original.WithCreditsMusic(playing: true);
        Assert.False(credits.MusicOff);
        Assert.Equal(0f, NativeAudioSettings.BusDecibels(credits.MusicVolume));
        Assert.Equal((original.SfxVolume, original.SfxMuted), (credits.SfxVolume, credits.SfxMuted));
        Assert.Equal(original, original.WithCreditsMusic(playing: false));
        Assert.True(original.MusicOff);
    }

    private sealed class MemorySettings : IClientSettingsStore
    {
        public Dictionary<(string Section, string Key), int> Values { get; } = [];
        public bool TryGetInt(string section, string key, out int value) => Values.TryGetValue((section, key), out value);
        public void SetInt(string section, string key, int value) => Values[(section, key)] = value;
    }
}
