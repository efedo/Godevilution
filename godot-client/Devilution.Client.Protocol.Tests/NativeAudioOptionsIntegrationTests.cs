using System.Text.Json;
using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAudioOptionsIntegrationTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("music-options-").FullName;
    private readonly NativeAudioMixer mixer = new(automaticRefill: false);

    [Fact]
    public void OpeningFailureRetriesOnTheNextFloorOfTheSameFamily()
    {
        var (wave, bytes) = InstallPack();
        File.Delete(wave);
        mixer.SetScene(Scene(1));
        Tick();
        Assert.False(Music.Playing);
        Assert.Contains("Cannot stream", mixer.Diagnostic);

        File.WriteAllBytes(wave, bytes);
        mixer.SetScene(Scene(1) with { Focused = false });
        Tick();
        Assert.False(Music.Playing);
        mixer.SetScene(Scene(2));
        Tick();
        Assert.True(Music.Playing);
        Assert.Equal(1, Music.Starts);
    }

    [Fact]
    public void FailedFeedClearsTheActiveTrackAndRetriesOnNextFloor()
    {
        InstallPack();
        mixer.SetScene(Scene(5));
        Tick();
        Assert.True(Music.Playing);
        Music.Playback!.RejectPush = true;
        Tick();
        Assert.False(Music.Playing);
        Assert.False(mixer.IsProcessing);
        mixer.SetScene(Scene(6));
        Tick();
        Assert.True(Music.Playing);
        Assert.Equal(2, Music.Starts);
    }

    [Fact]
    public void EachPlaybackReferencesItsGeneratorSoTheFadeOutCannotOutliveIt()
    {
        InstallPack();
        foreach (var level in new[] { 1, 5 }) {
            mixer.SetScene(Scene(level));
            Tick();
            Assert.Same(Music.Stream, Music.Playback!.Metadata["generator"]);
        }
        Assert.Equal(2, Music.Starts);
    }

    [Fact]
    public void CrossFamilyAdmissionStopsTheOutgoingTrackImmediately()
    {
        InstallPack();
        mixer.SetScene(Scene(1));
        Tick();
        mixer.SetScene(Scene(2));
        Assert.True(Music.Playing);
        Assert.Equal(1, Music.Starts);
        mixer.SetScene(Scene(5));
        Assert.False(Music.Playing);
        Tick();
        Assert.True(Music.Playing);
        Assert.Equal(2, Music.Starts);
    }

    [Fact]
    public void MoviePcmStreamsThroughTheMixerWhileMusicYieldsAndRespectsFocusAndSoundMute()
    {
        var (wave, _) = InstallPack();
        var town = Scene(0);
        mixer.SetScene(town);
        Tick();
        Assert.True(Music.Playing);
        var movie = town with { Movie = true };
        mixer.SetScene(movie);
        Assert.False(Music.Playing);
        var clock = new NativeMovieClock(new(4, 4, 9, 10000), loop: true, new ManualTimeProvider());
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(File.OpenRead(wave)), clock));
        var output = mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "MovieAudio");
        Tick();
        Assert.True(output.Playing);
        var bus = AudioServer.GetBusIndex(output.Bus);
        Assert.False(AudioServer.IsBusMute(bus));
        mixer.SetScene(movie with { Focused = false });
        Assert.True(AudioServer.IsBusMute(bus));
        Assert.True(output.Playing);
        mixer.SetScene(movie);
        Assert.False(AudioServer.IsBusMute(bus));
        mixer.SetSettings(mixer.Settings with { SfxMuted = true });
        Assert.True(AudioServer.IsBusMute(bus));
        Assert.True(output.Playing);
        mixer.StopMovieStream();
        mixer.SetScene(town);
        Tick();
        Assert.False(output.Playing);
        Assert.True(Music.Playing);
    }

    [Fact]
    public void MovieVolumeUsesNativeLinearGainOnItsOwnBus()
    {
        InstallPack();
        mixer.SetSettings(mixer.Settings with { SfxVolume = -800 });
        var movie = AudioServer.GetBusIndex("Movies");
        var sfx = AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus);
        Assert.Equal(-6.0206f, AudioServer.GetBusVolumeDb(movie), 4);
        Assert.Equal(NativeAudioSettings.BusDecibels(-800), AudioServer.GetBusVolumeDb(sfx));
        Assert.False(AudioServer.IsBusMute(movie));
        mixer.SetSettings(mixer.Settings with { SfxVolume = NativeAudioSettings.MinVolume });
        Assert.True(AudioServer.IsBusMute(movie));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MoviePcmDiscardsStaleAudioAfterSkippingVideoAndWrapsOnTheVideoClock(bool drained)
    {
        InstallPack();
        var output = mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "MovieAudio");
        output.TrackBuffer = true;
        var time = new ManualTimeProvider();
        var clock = new NativeMovieClock(new(4, 4, 10, 10000), loop: true, time);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(MovieWave()), clock));
        Tick();
        Assert.InRange(output.Playback!.BufferedFrames, 2400, 2999);
        Assert.Equal(0f, output.Playback.FirstPushed!.Value.X);
        var initial = mixer.ObserveMoviePlayback()!.Value;

        if (drained) output.Playback.Consume(output.Playback.BufferedFrames);
        time.AdvanceMilliseconds(375); // Frame 4 and PCM frame 3000, past the old buffer.
        Assert.Equal(4, clock.Position()!.Value.Frame);
        mixer._Process(0);
        Assert.Equal(3000 / 32768f, output.Playback!.FirstPushed!.Value.X);
        Assert.Equal(2, output.Starts);
        var restarted = mixer.ObserveMoviePlayback()!.Value;
        Assert.NotEqual(initial.OutputGeneration, restarted.OutputGeneration);
        Assert.Equal(0, restarted.DecodedSeconds); // Submitting the seek buffer earns no playback credit.

        time.AdvanceMilliseconds(750); // The video is 1 s long, the PCM track is longer.
        Assert.Equal(new NativeMoviePosition(1, 2, 12500), clock.Position());
        Tick();
        Assert.Equal(1000 / 32768f, output.Playback!.FirstPushed!.Value.X);
    }

    [Fact]
    public void MovieHandoffStartsTheTimelineWhenThePcmIsPrimed()
    {
        InstallPack();
        var output = mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "MovieAudio");
        output.TrackBuffer = true;
        var time = new ManualTimeProvider();
        time.AdvanceMilliseconds(30000); // Menu uptime is not movie time.
        var logo = new NativeMovieClock(new(4, 4, 10, 10000), loop: false, time);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(MovieWave()), logo));
        Tick();

        Assert.Equal(1, logo.Position()!.Value.Frame);
        Assert.True(output.Playing);

        // Screen processing starts the next movie after the mixer's turn in this frame.
        var intro = new NativeMovieClock(new(4, 4, 10, 10000), loop: false, time);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(MovieWave()), intro));
        time.AdvanceMilliseconds(25);
        Tick();

        Assert.Equal(1, intro.Position()!.Value.Frame);
        Assert.True(output.Playing);
        Assert.Equal(0f, output.Playback!.FirstPushed!.Value.X);
        Assert.Equal(2, output.Starts);
    }

    private static MemoryStream MovieWave()
    {
        const int frames = 12000;
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write("RIFF"u8);
        writer.Write(36 + frames * 2);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(frames * 2);
        for (var index = 0; index < frames; index++) writer.Write((short)index);
        return stream;
    }

    [Fact]
    public void ProducerPrimesAndRefillsAllOutputsAcrossDummyBurstsWithoutRenderFrames()
    {
        InstallPack();
        var players = mixer.Children.OfType<AudioStreamPlayer>().ToArray();
        const int driverBurst = 4096;
        foreach (var player in players) player.TrackBuffer = true;
        Assert.Equal(Timeout.Infinite, mixer.RefillAudio());
        Assert.True(mixer.PlayEffect("sfx/Walk"));
        Assert.True(mixer.PlayDialogue("TEXT_SPEECH"));
        Assert.True(mixer.PlayMusic(NativeMusicTrack.Town));
        var time = new ManualTimeProvider();
        var clock = new NativeMovieClock(new(4, 4, 10, 10000), loop: false, time);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(MovieWave()), clock));

        for (var pass = 0; pass < 3; pass++) {
            // The audio driver can mix immediately and the worker can then
            // miss two wakes' worth of driver callbacks under load.
            foreach (var player in players) {
                var playback = player.Playback!;
                var sourceFrames = (int)Math.Ceiling(3 * driverBurst * player.Stream!.MixRate / AudioServer.GetMixRate() / 128) * 128;
                playback.Consume(sourceFrames + (pass == 0 ? 128 : 0));
                Assert.Equal(0, playback.Skips);
            }
            time.AdvanceMilliseconds(280);
            Assert.Equal(NativeAudioRefillPlan.WakeMilliseconds, mixer.RefillAudio());
        }
        // The one-shot streams end while the render thread is still stalled.
        // Their silence pad lasts until normal scene processing retires them.
        foreach (var player in players) Assert.Equal(1, player.Starts);
        Assert.True(mixer.IsEffectPlaying("sfx/Speech"));
        foreach (var player in players) player.Playback!.Consume(player.Playback.BufferedFrames);
        mixer.RefillAudio();
        Assert.False(mixer.IsEffectPlaying("sfx/Speech"));
        mixer._Process(0);
        Assert.False(Speech.Playing);
        Assert.False(players.Single(player => player.Name == "Effects").Playing);
        Assert.True(Music.Playing);
    }

    [Fact]
    public void MovieWorkerPadsShortAudioAndWrapsOnVideoLengthWithoutRestartingAfterASkippedFrame()
    {
        InstallPack();
        var output = mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "MovieAudio");
        output.TrackBuffer = true;
        var time = new ManualTimeProvider();
        // A 200 ms video at 8 kHz, with only two samples of audio.
        var clock = new NativeMovieClock(new(4, 4, 5, 4000), loop: true, time);
        var wave = NativeAudioTestWave.Pcm([160, 192], rate: 8000);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(new MemoryStream(wave)), clock));
        var playback = output.Playback!;
        Assert.Equal(0.25f, playback.Submitted[0].X);
        Assert.Equal(0.50f, playback.Submitted[1].X);
        Assert.Equal(0, playback.Submitted[1599].X);
        Assert.Equal(0.25f, playback.Submitted[1600].X);

        playback.Consume(2016);
        mixer.RefillAudio();
        Assert.Equal(4d / 8000, mixer.ObserveMoviePlayback()!.Value.DecodedSeconds);
        Assert.Equal(0.25f, playback.Submitted[3200].X);
        Assert.Equal(0, playback.Skips);
        time.AdvanceMilliseconds(250);
        mixer._Process(0);
        Assert.Same(playback, output.Playback);
        Assert.Equal(1, output.Starts);
    }

    [Fact]
    public void ASecondOfMoviePaddingCannotSatisfyTheCaptureAudioRequirement()
    {
        InstallPack();
        var output = mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "MovieAudio");
        output.TrackBuffer = true;
        var clock = new NativeMovieClock(new(4, 4, 20, 10000), loop: false, new ManualTimeProvider());
        var wave = NativeAudioTestWave.Pcm([160, 192], rate: 8000);
        Assert.True(mixer.StartMovieStream(NativeWaveReader.Open(new MemoryStream(wave)), clock));
        var playback = output.Playback!;
        var evidence = new PresentationCaptureEvidence.Playback();
        void Sample() {
            var observed = mixer.ObserveMoviePlayback()!.Value;
            evidence.Observe(true, observed.DecodedSeconds, observed.OutputGeneration);
        }

        Sample(); // Only primed, nothing has played.
        Assert.Equal(0, mixer.ObserveMoviePlayback()!.Value.DecodedSeconds);
        playback.Consume(2);
        Sample();
        for (var quarter = 0; quarter < 4; quarter++) {
            playback.Consume(2000);
            mixer.RefillAudio();
            Sample();
        }
        Assert.Equal(0, playback.Skips);
        Assert.Equal(2d / 8000, evidence.AdvancingSeconds);
        Assert.Equal(1, evidence.AdvancingSamples);
        Assert.False(PresentationCaptureEvidence.CanCaptureMovie(true, 0, evidence));
    }

    [Fact]
    public void OptionsOnlyShowsVolumesWithGameplayBindings()
    {
        var menu = OpenOptions();
        var titles = Descendants(menu).OfType<Label>().Select(label => label.Text).ToList();
        Assert.Contains("Music volume", titles);
        Assert.Contains("Sound volume", titles);
        Assert.Contains("Walking volume", titles);
        Assert.DoesNotContain("Auto-equip volume", titles);
    }

    [Fact]
    public void WalkingSliderMutesAdmittedFootstepsWithoutMutingOtherEffects()
    {
        InstallPack();
        var menu = OpenOptions();
        menu.Changed += options => {
            mixer.SetEffectVolumes(options.WalkingVolume, options.AutoEquipVolume);
            menu.Reflect(options);
        };
        var tiles = new NativeSoundTiles(8, 8, 8, 8);
        Slider(menu, "Walking volume").DragTo(NativeAudioSettings.MinVolume);
        Assert.False(mixer.PlayEffect("sfx/Walk", tiles));
        Assert.True(mixer.PlayDialogue("TEXT_SPEECH"));
        Slider(menu, "Walking volume").DragTo(-700);
        Assert.True(mixer.PlayEffect("sfx/Walk", tiles));
    }

    [Fact]
    public void BothVolumeSlidersTurnPlaybackOffAtMinimumAndBackOnAboveMinimum()
    {
        InstallPack();
        var menu = OpenOptions();
        menu.Changed += options => {
            mixer.SetSettings(options.Audio);
            menu.Reflect(options);
        };
        mixer.SetScene(Scene(0));
        Tick();
        Assert.True(Music.Playing);
        Assert.True(mixer.PlayDialogue("TEXT_SPEECH"));

        Slider(menu, "Music volume").DragTo(NativeAudioSettings.MinVolume);
        Slider(menu, "Sound volume").DragTo(NativeAudioSettings.MinVolume);
        Assert.False(Music.Playing);
        Assert.False(Speech.Playing);
        Assert.True(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.MusicBus)));
        Assert.True(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus)));
        Assert.False(mixer.Settings.MusicMuted);
        Assert.False(mixer.Settings.SfxMuted);
        Flag(menu, "Music off").Toggle(true);
        Flag(menu, "Sound off").Toggle(true);

        Slider(menu, "Music volume").DragTo(-800);
        Slider(menu, "Sound volume").DragTo(-600);
        Tick();
        Assert.True(Music.Playing);
        Assert.True(mixer.PlayDialogue("TEXT_SPEECH"));
        Assert.False(Flag(menu, "Music off").ButtonPressed);
        Assert.False(Flag(menu, "Sound off").ButtonPressed);
        Assert.False(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.MusicBus)));
        Assert.False(AudioServer.IsBusMute(AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus)));
    }

    [Fact]
    public void PortalTransitionCutsMusicBeforeDestinationAdmissionAndHandlesRetryOrRejection()
    {
        InstallPack();
        var travel = new NativeMusicTravel();
        var scene = Scene(9);
        var floor = new Snapshot {
            Tick = 10,
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9, PositionX = 8, PositionY = 9, Life = 64 } },
            Portals = { new PortalSnapshot { PortalId = 2, SourceLevelId = 9, SourcePositionX = 8, SourcePositionY = 9,
                DestinationLevelId = 0, DestinationPositionX = 57, DestinationPositionY = 40, Bidirectional = true, RemainingTicks = 100 } },
        };
        var use = new Command { UsePortalRequested = new UsePortalRequested { PortalId = 2 } };
        mixer.SetScene(scene);
        Tick();
        Assert.True(Music.Playing);
        Assert.True(travel.Queue(floor, 1, use));
        mixer.SetScene(scene with { DestinationLevel = travel.Destination(floor, connected: true) });
        Assert.False(Music.Playing);
        Tick();
        Assert.Equal(1, Music.Starts);

        travel.Complete(new CommandResult { ClientSequence = 1, Status = CommandStatus.Rejected,
            RejectReason = CommandRejectReason.TooLate }, retryPending: true);
        travel.Retry(1, 2);
        travel.Complete(new CommandResult { ClientSequence = 2, Status = CommandStatus.Rejected,
            RejectReason = CommandRejectReason.InvalidTarget }, retryPending: false);
        Assert.Null(travel.Destination(floor, connected: true));
        mixer.SetScene(scene);
        Tick();
        Assert.Equal(2, Music.Starts);

        Assert.True(travel.Queue(floor, 3, use));
        travel.Complete(new CommandResult { ClientSequence = 3, Status = CommandStatus.Accepted, AppliedTick = 12 },
            retryPending: false);
        mixer.SetScene(scene with { DestinationLevel = travel.Destination(floor, connected: true) });
        Assert.False(Music.Playing);
        var town = floor.Clone();
        town.Tick = 12;
        town.Players[0].LevelId = 0;
        town.Players[0].PositionX = 57;
        town.Players[0].PositionY = 40;
        Assert.Null(travel.Destination(town, connected: true));
        mixer.SetScene(Scene(0));
        Tick();
        Assert.True(Music.Playing);
        Assert.Equal(3, Music.Starts);
        Assert.True(travel.Queue(town, 4, use));
        Assert.Equal(9, travel.Destination(town, connected: true));
    }

    [Fact]
    public void StairMusicWaitsForTheFinalReservedStepAndKeepsSameFamilyPlayback()
    {
        InstallPack();
        var travel = new NativeMusicTravel();
        var scene = Scene(4);
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 9, PositionY = 9, Life = 64,
            CombatMode = PlayerCombatMode.Stand };
        var warp = new WarpTriggerSnapshot { WarpId = 2, TargetLevelId = 5, TriggerX = 12, TriggerY = 9, Available = true };
        var floor = new Snapshot {
            Tick = 10, Players = { player },
            LevelGeometry = { new LevelGeometrySnapshot { LevelId = 4, WarpTriggers = { warp } } },
        };
        mixer.SetScene(scene);
        Tick();
        var approach = new Command { MoveRequested = new MoveRequested { TargetCell = true, TargetX = 12, TargetY = 9 } };
        Assert.False(travel.Queue(floor, 1, approach));
        Assert.Null(travel.Destination(floor, connected: true));
        player.PositionX = 11;
        player.CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Move, DirectionX = 1 };
        player.NativeWalkPathPending = true;
        Assert.Null(travel.Destination(floor, connected: true));
        player.NativeWalkPathPending = false;
        warp.TargetLevelId = 3;
        mixer.SetScene(scene with { DestinationLevel = travel.Destination(floor, connected: true) });
        Assert.True(Music.Playing);
        Assert.Equal(1, Music.Starts);
        warp.TargetLevelId = 5;
        var portal = new PortalSnapshot { PortalId = 3, SourceLevelId = 4, SourcePositionX = 12, SourcePositionY = 9,
            DestinationLevelId = 0, OwnerEntityId = 1, RemainingTicks = 80, Bidirectional = true };
        floor.Portals.Add(portal);
        Assert.Null(travel.Destination(floor, connected: true));
        floor.Portals.Clear();
        mixer.SetScene(scene with { DestinationLevel = travel.Destination(floor, connected: true) });
        Assert.False(Music.Playing);
        Tick();
        Assert.Equal(1, Music.Starts);
        mixer.SetScene(Scene(5));
        Tick();
        Assert.True(Music.Playing);
        Assert.Equal(2, Music.Starts);
    }

    [Fact]
    public void ShiftAltAndGroundLabelsCheckboxShareTheSavedValue()
    {
        var menu = OpenOptions();
        var hud = new HudPresentation();
        var settings = new ClientOptionsTests.MemorySettings();
        var current = ClientOptions.Load(settings);
        void Change(ClientOptions next) {
            Assert.True(next.Save(settings, current));
            current = next;
            hud.ApplyInformationOptions(current);
            menu.Reflect(current);
        }
        menu.Changed += Change;
        hud.GroundLabelsChanged += enabled => Change(current with { GroundLabels = enabled });

        Assert.False(hud.TryToggleGroundLabels(shiftPressed: false));
        Assert.False(Flag(menu, "Ground labels").ButtonPressed);
        Assert.True(hud.GroundLabelsVisible(altPressed: true, shiftPressed: false));
        Assert.False(ClientOptions.Load(settings).GroundLabels);

        Assert.True(hud.TryToggleGroundLabels(shiftPressed: true));
        Assert.True(Flag(menu, "Ground labels").ButtonPressed);
        Assert.True(ClientOptions.Load(settings).GroundLabels);
        Assert.True(hud.GroundLabelsVisible(altPressed: true, shiftPressed: true));

        Flag(menu, "Ground labels").Toggle(false);
        Assert.False(ClientOptions.Load(settings).GroundLabels);
        Assert.False(hud.GroundLabelsVisible(altPressed: false, shiftPressed: false));
    }

    private static OptionsPresentation OpenOptions()
    {
        var menu = new OptionsPresentation();
        menu._Ready();
        menu.Open(new ClientOptions(), default);
        return menu;
    }

    private AudioStreamPlayer Music => mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "Music");
    private AudioStreamPlayer Speech => mixer.Children.OfType<AudioStreamPlayer>().Single(player => player.Name == "Speech");
    private void Tick()
    {
        mixer.RefillAudio();
        if (mixer.IsProcessing) mixer._Process(NativeMusicTransition.FadeSeconds);
    }
    private static NativeMusicScene Scene(int level) => new(level, GameMode.SinglePlayer, false, false, false, true, true);
    private static Node Row(Node menu, string title) => Descendants(menu)
        .OfType<HBoxContainer>().Single(row => row.Children.OfType<Label>().Any(label => label.Text == title));
    private static HSlider Slider(Node menu, string title) => Descendants(Row(menu, title)).OfType<HSlider>().Single();
    private static CheckButton Flag(Node menu, string title) => Row(menu, title).Children.OfType<CheckButton>().Single();

    private static IEnumerable<Node> Descendants(Node node)
        => node.Children.SelectMany(child => new[] { child }.Concat(Descendants(child)));

    private (string Path, byte[] Bytes) InstallPack()
    {
        var wav = NativeAudioTestWave.Pcm(Enumerable.Repeat((byte)160, 22050).ToArray());
        var hash = NativeAudioCatalogFormat.Sha256(wav);
        var path = Path.Combine(root, NativeAudioCatalogFormat.WaveFile(hash));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, wav);
        var data = new NativeAudioCatalogData(NativeAudioCatalogFormat.SchemaVersion, "",
            [new(hash, wav.Length, new(22050, 1, 8, 22050))],
            [new("music/town", NativeSoundFlags.Stream, hash), new("music/cathedral", NativeSoundFlags.Stream, hash),
                new("music/catacombs", NativeSoundFlags.Stream, hash), new("music/caves", NativeSoundFlags.Stream, hash),
                new("sfx/Speech", NativeSoundFlags.Stream, hash), new("sfx/Walk", NativeSoundFlags.Misc, hash)],
            [new("TEXT_SPEECH", "sfx/Speech")]);
        data = data with { PackId = NativeAudioCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(root, NativeAudioCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeAudioCatalogFormat.Json));
        ProjectSettings.ResourceRoot = root;
        var prior = Environment.GetEnvironmentVariable(NativeAudioMixer.EnvironmentVariable);
        try {
            Environment.SetEnvironmentVariable(NativeAudioMixer.EnvironmentVariable, "res://" + NativeAudioCatalogFormat.FileName);
            mixer._Ready();
        } finally {
            Environment.SetEnvironmentVariable(NativeAudioMixer.EnvironmentVariable, prior);
        }
        return (path, wav);
    }

    public void Dispose()
    {
        mixer._ExitTree();
        Directory.Delete(root, recursive: true);
    }
}
