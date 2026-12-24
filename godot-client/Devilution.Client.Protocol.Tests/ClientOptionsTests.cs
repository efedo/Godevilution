using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class ClientOptionsTests
{
    [Fact]
    public void LegacyKeysMigrateInPlaceAndGammaReadsTheSameBrightnessAsTheHudHotkey()
    {
        var old = new MemorySettings();
        NativeBrightnessSetting.Save(old, 70);
        SmoothLightingSetting.Save(old, true);
        HelperOverlaySetting.Save(old, true);
        new NativeAudioSettings(-700, -300, true, false).Save(old);
        old.SetInt("gameplay", "game_speed", 3);
        old.SetInt("other", "preserve_me", 42);
        var loaded = ClientOptions.Load(old);
        Assert.Equal(new ClientOptions {
            Brightness = 70, SmoothLighting = true, HelperOverlays = true, GameSpeed = 3,
            Audio = new NativeAudioSettings(-700, -300, true, false),
        }, loaded);

        var changed = loaded with { Brightness = NativeBrightness.Adjust(loaded.Brightness, 1), Fullscreen = true,
            ResolutionWidth = 1600, Scaling = ClientScaling.Integer, VSync = false, FrameLimit = 120,
            GroundLabels = true, FloatingItemInfo = true, MonsterType = true, EnemyHealthBar = true,
            ResourceValues = true, ExperienceBar = true, PartyInfo = true, WalkingVolume = -600, AutoEquipVolume = -200,
            MuteOnFocusLoss = false, HighContrast = true, Diagnostics = true,
            Intro = ClientIntro.On, Splash = ClientSplash.Title };
        Assert.True(changed.Save(old));
        Assert.Equal(changed, ClientOptions.Load(old));
        Assert.Equal(changed.Brightness, NativeBrightnessSetting.Load(old));
        Assert.True(old.Values.ContainsKey(("interface", "party_info")));
        Assert.DoesNotContain(old.Values.Keys, key => key.Key == "gamma");
        Assert.Equal(42, old.Values[("other", "preserve_me")]);
        Assert.Equal(ClientOptions.Version, old.Values[(ClientOptions.VersionSection, ClientOptions.VersionKey)]);
    }

    [Fact]
    public void DefaultsAndBadValuesHaveSafeDisplayAndAudioSettings()
    {
        var old = new MemorySettings();
        Assert.Equal(new ClientOptions(), ClientOptions.Load(old));
        old.SetInt("graphics", "resolution_width", 2);
        old.SetInt("graphics", "scaling", 99);
        old.SetInt("graphics", "frame_limit", -10);
        old.SetInt("audio", "walking_volume", -9000);
        old.SetInt("audio", "auto_equip_volume", 50);
        old.SetInt("gameplay", "game_speed", 19);
        var loaded = ClientOptions.Load(old);
        Assert.Equal(0, loaded.ResolutionWidth);
        Assert.Equal(ClientScaling.Responsive, loaded.Scaling);
        Assert.Equal(0, loaded.FrameLimit);
        Assert.Equal(NativeAudioSettings.MinVolume, loaded.WalkingVolume);
        Assert.Equal(NativeAudioSettings.MaxVolume, loaded.AutoEquipVolume);
        Assert.Equal(10u, loaded.GameSpeed);
        Assert.False(loaded.HelperOverlays);
    }

    [Fact]
    public void OlderWriterDoesNotOverwriteAFutureSettingsVersion()
    {
        var store = new MemorySettings();
        store.SetInt(ClientOptions.VersionSection, ClientOptions.VersionKey, ClientOptions.Version + 1);
        Assert.False(new ClientOptions { Fullscreen = true }.Save(store));
        Assert.Single(store.Values);
    }

    [Theory]
    [InlineData(GameMode.SinglePlayer, true, true, true)]
    [InlineData(GameMode.SinglePlayer, true, false, false)]
    [InlineData(GameMode.SinglePlayer, false, true, false)]
    [InlineData(GameMode.Multiplayer, true, true, false)]
    [InlineData(GameMode.Unspecified, true, true, false)]
    public void SpeedOnlySubmitsAnExistingServerCommandWhenControlWasNegotiated(GameMode mode, bool connected, bool control, bool allowed)
    {
        var speed = new ClientSpeedOption(mode, connected, control, Applied: 3);
        Assert.Equal(allowed, speed.Editable);
        Assert.Equal(allowed, speed.TryRequest(5, out var request));
        Assert.Equal(5u, request);
        Assert.False(speed.TryRequest(21, out _));
        Assert.Equal(3u, speed.Applied);
    }

    [Fact]
    public void NativeInformationOptionsPreserveAltAndUseAdmittedClassAndExperience()
    {
        var idle = new NativeHudPreferences();
        Assert.False(idle.LabelsVisible(false));
        Assert.True(idle.LabelsVisible(true));
        var enabled = idle with { GroundLabels = true };
        Assert.True(enabled.LabelsVisible(false));
        Assert.False(enabled.LabelsVisible(true));
        Assert.Equal("Demon", NativeHudPreferences.MonsterClass(new MonsterSnapshot { IsDemon = true }));
        Assert.Equal("Undead", NativeHudPreferences.MonsterClass(new MonsterSnapshot { IsUndead = true }));
        Assert.Equal("Animal", NativeHudPreferences.MonsterClass(new MonsterSnapshot { IsAnimal = true }));
        Assert.Equal(0.5f, NativeHudPreferences.Fraction(2400, 2000, 2800));
        Assert.Equal(1, NativeHudPreferences.Fraction(100, 0, 80));
    }

    [Fact]
    public void AStaleWindowWritesOnlyItsOwnOptionsAndAudioFields()
    {
        var settings = new MemorySettings();
        settings.SetInt("other", "preserved", 42);
        var firstWindow = ClientOptions.Load(settings);
        var otherWindow = ClientOptions.Load(settings);
        var newer = firstWindow with {
            Brightness = 75,
            Audio = new NativeAudioSettings(-400, -900, true, true),
        };
        Assert.True(newer.Save(settings, firstWindow));
        Assert.True((otherWindow with { Diagnostics = true }).Save(settings, otherWindow));
        Assert.Equal(newer with { Diagnostics = true }, ClientOptions.Load(settings));

        // Changing music independently also keeps the other window's sound volume and mute.
        var firstAfterEdit = otherWindow with { Diagnostics = true };
        var changedMusic = firstAfterEdit with { Audio = firstAfterEdit.Audio.AdjustMusicSlider(-500) };
        Assert.True(changedMusic.Save(settings, firstAfterEdit));
        Assert.Equal(-500, ClientOptions.Load(settings).Audio.MusicVolume);
        Assert.Equal(-900, ClientOptions.Load(settings).Audio.SfxVolume);
        Assert.True(ClientOptions.Load(settings).Audio.MusicMuted);
        Assert.True(ClientOptions.Load(settings).Audio.SfxMuted);
        Assert.Equal(42, settings.Values[("other", "preserved")]);
    }

    [Fact]
    public void SettingsFileAllowsOnlyOneConcurrentWriterAndReleasesTheLease()
    {
        var directory = Directory.CreateTempSubdirectory("settings-lease-");
        try {
            var settings = Path.Combine(directory.FullName, "settings.cfg");
            using (var first = ClientSettingsWriteLease.Acquire(settings, TimeSpan.Zero)) {
                Assert.NotNull(first);
                Assert.Null(ClientSettingsWriteLease.Acquire(settings, TimeSpan.Zero));
            }
            using var second = ClientSettingsWriteLease.Acquire(settings, TimeSpan.Zero);
            Assert.NotNull(second);
        } finally {
            directory.Delete(recursive: true);
        }
    }

    internal sealed class MemorySettings : IClientSettingsStore
    {
        public Dictionary<(string Section, string Key), int> Values { get; } = [];
        public bool TryGetInt(string section, string key, out int value) => Values.TryGetValue((section, key), out value);
        public void SetInt(string section, string key, int value) => Values[(section, key)] = value;
        public Dictionary<(string Section, string Key), string> Strings { get; } = [];
        public bool TryGetString(string section, string key, out string value) => Strings.TryGetValue((section, key), out value!);
        public void SetString(string section, string key, string value) => Strings[(section, key)] = value;
    }
}
