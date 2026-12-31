using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class MainSnapshotAdmissionTests
{
    [Fact]
    public async Task SkippingEndingCreditsClosesTheOwnedHostAndReleasesTheActualRosterLease()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false);
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();

        var root = Directory.CreateTempSubdirectory("credits-roster-");
        try {
            var roster = new LocalHeroRoster(root.FullName);
            var hero = roster.Create("Warrior", 0, GameMode.SinglePlayer);
            using var lease = roster.Lease(hero);
            var host = new EndingOwnedHost();
            scene.AttachRosterOwnership(host, hero, lease);
            Assert.Throws<IOException>(() => roster.Delete(hero));

            var victory = scene.AdmissionModel.Snapshot!.Clone();
            victory.Tick++;
            victory.VictoryTriggered = true;
            Assert.True(scene.PumpAdmissionScene([new(Snapshot: victory)]));
            scene.ObserveNativeFrame();
            var ready = victory.Clone();
            ready.Tick += 140;
            Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
            scene.ObserveNativeFrame();
            Assert.Equal(NativeMovie.Loopdend, screens.Program[^1].Id);
            Assert.True(scene.LegacyVictoryHidden);

            screens.CompleteMovie();
            scene.ObserveNativeFrame();
            var exit = Assert.IsAssignableFrom<Task>(scene.ScreenMenuOperation);
            await host.Closing.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            Assert.False(exit.IsCompleted);
            Assert.Throws<IOException>(() => roster.Delete(hero));
            host.Finish();
            await exit;
            Assert.False(client.IsConnected);
            Assert.False(scene.HasOwnedHero);
            Assert.True(scene.AdmissionMenuVisible);
            roster.Delete(hero);
            Assert.Empty(roster.List(GameMode.SinglePlayer));
        } finally {
            root.Delete(recursive: true);
        }
    }

    /** DoEnding for each class in both game modes, then the end of StartGame: the movies end at the main menu. */
    [Theory]
    [InlineData(0U, NativeMovie.Diabvic2, GameMode.SinglePlayer)]
    [InlineData(1U, NativeMovie.Diabvic3, GameMode.SinglePlayer)]
    [InlineData(2U, NativeMovie.Diabvic1, GameMode.SinglePlayer)]
    [InlineData(0U, NativeMovie.Diabvic2, GameMode.Multiplayer)]
    [InlineData(1U, NativeMovie.Diabvic3, GameMode.Multiplayer)]
    [InlineData(2U, NativeMovie.Diabvic1, GameMode.Multiplayer)]
    public async Task DiabloEndingPlaysTheHeroMovieThenReturnsToTheMenu(uint heroClass, NativeMovie heroMovie, GameMode mode)
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => DiabloSnapshot(tick, heroClass), mode: mode);
        peer.Start();
        await using var scene = new Main { ClassicInterface = true };
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        scene.ObserveNativeFrame();
        KillDiablo(scene);

        await Assert.IsAssignableFrom<Task>(scene.ScreenMenuOperation);
        Assert.Equal([heroMovie, NativeMovie.Diabend, NativeMovie.Loopdend], screens.Program.Select(step => step.Id));
        Assert.True(screens.IsPlayingMovie);
        // Multiplayer leaves the game before the movies (SNetLeaveGame); single player leaves after them.
        Assert.Equal(mode == GameMode.Multiplayer, scene.AdmissionMenuVisible);
        scene.ObserveNativeFrame();
        Assert.True(screens.IsPlayingMovie);

        screens.CompleteMovie();
        scene.ObserveNativeFrame();
        await Assert.IsAssignableFrom<Task>(scene.ScreenMenuOperation);
        Assert.False(client.IsConnected);
        Assert.True(scene.AdmissionMenuVisible);
        // The ending runs once.
        var finished = scene.ScreenMenuOperation;
        scene.ObserveNativeFrame();
        Assert.Same(finished, scene.ScreenMenuOperation);
    }

    /** play_movie returns at once without its file, so the Classic ending still reaches the main menu. */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnEndingWithoutMoviesReturnsToTheMenuOnlyInClassic(bool classic)
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => DiabloSnapshot(tick, 0));
        peer.Start();
        await using var scene = new Main { ClassicInterface = classic };
        var screens = scene.AttachNativeScreens();
        screens.HasMovies = false;
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        scene.ObserveNativeFrame();
        KillDiablo(scene);
        if (scene.ScreenMenuOperation is { } ending) await ending;
        scene.ObserveNativeFrame();
        if (scene.ScreenMenuOperation is { } exit) await exit;

        Assert.False(screens.IsPlayingMovie);
        Assert.Equal(classic, scene.AdmissionMenuVisible);
        Assert.Equal(!classic, client.IsConnected);
    }

    private static Snapshot DiabloSnapshot(ulong tick, uint heroClass)
    {
        var snapshot = FullSnapshot(tick);
        snapshot.Players[0].LevelId = snapshot.LevelGeometry[0].LevelId = NativeDiabloPresentation.Level;
        snapshot.Players[0].CharacterClassId = heroClass;
        return snapshot;
    }

    private static void KillDiablo(Main scene)
    {
        var victory = scene.AdmissionModel.Snapshot!.Clone();
        victory.Tick++;
        victory.VictoryTriggered = true;
        victory.NativeDiabloEndingTick = victory.Tick + 140;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: victory)]), scene.AdmissionStatus);
        scene.ObserveNativeFrame();
        var ready = victory.Clone();
        ready.Tick = victory.NativeDiabloEndingTick;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]), scene.AdmissionStatus);
        scene.ObserveNativeFrame();
    }

    [Fact]
    public async Task RestoredVictoryRetainsTheLegacyBannerThroughLaterSnapshots()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => {
            var snapshot = FullSnapshot(tick);
            snapshot.VictoryTriggered = true;
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();
        var later = scene.AdmissionModel.Snapshot!.Clone();
        later.Tick += 160;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: later)]));
        scene.ObserveNativeFrame();
        Assert.Empty(screens.Program);
        Assert.False(scene.LegacyVictoryHidden);
        Assert.Null(scene.ScreenMenuOperation);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ReconnectBaselineDoesNotScheduleAnEndingButLiveVictoryStillDoes(bool restoredVictory, bool observedLiveVictory)
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => {
            var snapshot = FullSnapshot(tick);
            snapshot.VictoryTriggered = restoredVictory && tick > 12;
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();
        Assert.False(scene.AdmissionModel.Snapshot!.VictoryTriggered);
        if (observedLiveVictory) ObserveLiveWin();

        await client.DisconnectAsync();
        scene.PumpAdmissionScene();
        await scene.AdmissionReconnectTask!.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(scene.PumpAdmissionScene());
        Assert.Equal(restoredVictory, scene.AdmissionModel.Snapshot!.VictoryTriggered);
        Assert.Equal(2, peer.Handshakes);
        scene.ObserveNativeFrame();

        if (!restoredVictory) ObserveLiveWin();

        var ready = scene.AdmissionModel.Snapshot!.Clone();
        ready.Tick += 140;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
        scene.ObserveNativeFrame();
        var playsEnding = observedLiveVictory || !restoredVictory;
        Assert.Equal(playsEnding, screens.IsPlayingMovie);
        Assert.Equal(playsEnding, scene.LegacyVictoryHidden);
        if (playsEnding)
            await Assert.IsAssignableFrom<Task>(scene.ScreenMenuOperation);
        else
            Assert.Null(scene.ScreenMenuOperation);
        Assert.Null(scene.AdmissionReturnTask);
        Assert.True(client.IsConnected);
        Assert.False(scene.AdmissionMenuVisible);

        void ObserveLiveWin()
        {
            var liveWin = scene.AdmissionModel.Snapshot!.Clone();
            liveWin.Tick++;
            liveWin.VictoryTriggered = true;
            Assert.True(scene.PumpAdmissionScene([new(Snapshot: liveWin)]));
            scene.ObserveNativeFrame();
        }
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public async Task OldLairGreetingWithoutAnAuthoritativeHoldDoesNotBlockInput(int stage)
    {
        const uint lair = 0x8000_000b;
        await using var peer = new RecoveryPeer(rejectRecovery: false, snapshotFactory: tick => {
            var snapshot = FullSnapshot(tick);
            snapshot.Players[0].LevelId = lair;
            snapshot.LevelGeometry[0].LevelId = lair;
            snapshot.Quests.Add(new QuestSnapshot { QuestId = 3016, RequiredProgress = 1,
                Variable1 = 4, LevelId = 15 });
            return snapshot;
        });
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        scene.ObserveNativeFrame();

        var greeting = scene.AdmissionModel.Snapshot!.Clone();
        greeting.Tick++;
        greeting.Quests[0].Variable1 = stage;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: greeting), new(Events: new EventBatch {
            Tick = greeting.Tick,
            Events = { new GameEvent { Dialogue = new DialogueEvent {
                QuestId = 3016, MessageId = 35, SourceEntityId = 1, TargetEntityId = 20,
            } } },
        })]), scene.AdmissionStatus);
        scene.ObserveNativeFrame();

        Assert.Empty(screens.Program);
        Assert.False(screens.BlocksGameplay);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AdmittedBetrayerMovieCuePrecedesGreetingWithOrWithoutMovieView(bool showMovieView)
    {
        const uint quest = NativeSetLevelPresentation.BetrayerQuestId;
        await using var peer = new RecoveryPeer(rejectRecovery: false,
            snapshotFactory: tick => BetrayerSnapshot(tick, 3, MonsterDialogueState.Inquiring));
        peer.Start();
        await using var scene = new Main();
        var screens = showMovieView ? scene.AttachNativeScreens() : null;
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        Assert.Null(scene.ObservedBetrayerMovieCueTick);
        var events = scene.AdmissionModel.RecentEventsEndSequence;

        var movie = scene.AdmissionModel.Snapshot!.Clone();
        movie.Tick++;
        movie.Quests[0].Variable1 = 5;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: movie)]), scene.AdmissionStatus);
        Assert.Equal(movie.Tick, scene.ObservedBetrayerMovieCueTick);
        Assert.Null(scene.ObservedBetrayerGreetingTickSince(events));
        if (screens is not null) {
            scene.ObserveNativeFrame();
            Assert.Equal(NativeMovie.Fprst3, Assert.Single(screens.Program).Id);
            screens.CompleteMovie();
        }

        var greeting = movie.Clone();
        greeting.Tick++;
        greeting.Monsters[0].DialogueState = MonsterDialogueState.Unspecified;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: greeting), new(Events: new EventBatch {
            Tick = greeting.Tick,
            Events = { new GameEvent { Dialogue = new DialogueEvent {
                QuestId = quest, MessageId = 35, SourceEntityId = 1, TargetEntityId = 20,
            } } },
        })]), scene.AdmissionStatus);
        scene.ObserveNativeFrame();

        Assert.False(screens?.IsPlayingMovie ?? false);
        var greetingTick = scene.ObservedBetrayerGreetingTickSince(events);
        Assert.Equal(greeting.Tick, greetingTick);
        Assert.True(NativeBetrayerMovieCue.PrecedesGreeting(scene.ObservedBetrayerMovieCueTick, greetingTick));
        Assert.Null(scene.ObservedBetrayerGreetingTickSince(events + 1));
    }

    [Fact]
    public async Task RestoredBetrayerGreetingKeepsControlsAvailable()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false,
            snapshotFactory: tick => BetrayerSnapshot(tick, 5, MonsterDialogueState.Unspecified));
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        await scene.ConnectAdmissionSceneAsync(new AuthoritativeClient(peer.Options), peer.Options);
        Assert.True(scene.PumpAdmissionScene(), scene.AdmissionStatus);
        scene.ObserveNativeFrame();

        Assert.Empty(screens.Program);
        Assert.False(screens.BlocksGameplay);
        Assert.Null(scene.ObservedBetrayerMovieCueTick);
    }

    private static Snapshot BetrayerSnapshot(ulong tick, int stage, MonsterDialogueState dialogue)
    {
        const uint lair = NativeSetLevelPresentation.BetrayerLevelId;
        var snapshot = FullSnapshot(tick);
        snapshot.Players[0].LevelId = lair;
        var geometry = snapshot.LevelGeometry[0];
        geometry.LevelId = lair;
        geometry.Width = geometry.Height = 112;
        geometry.NativePieceLayer.Add(Enumerable.Repeat(1U, 112 * 112));
        geometry.NativeSetLevel = new() { RenderDepth = 1, PaletteVariant = 2 };
        geometry.NativeSetLevel.AutomapTiles.Add(Enumerable.Repeat(0U, 1600));
        snapshot.Quests.Add(new QuestSnapshot {
            QuestId = NativeSetLevelPresentation.BetrayerQuestId, RequiredProgress = 1, Variable1 = stage, LevelId = 15,
        });
        snapshot.Monsters.Add(new MonsterSnapshot {
            EntityId = 20, LevelId = lair, IsUnique = true, Alive = true, PositionX = 32, PositionY = 46,
            HitPoints = 10, MaxHitPoints = 10, NativeUniqueType = 4, DialogueMessageId = 35, DialogueState = dialogue,
        });
        return snapshot;
    }

    [Fact]
    public async Task EscapeAndBothRestartButtonsWaitForTheSameDeathBoundaryAsThePrompt()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false);
        peer.Start();
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        scene.ObserveNativeFrame();

        Assert.False(scene.AttemptDeathEscape()); // A living hero can fall through to the game menu.
        var death = scene.AdmissionModel.Snapshot!.Clone();
        death.Tick++;
        death.Players[0].Life = 0;
        death.Players[0].CombatMode = PlayerCombatMode.Death;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: death)]));
        scene.ObserveNativeFrame();
        Assert.True(scene.LegacyRestartHidden);
        Assert.False(screens.RestartReady);
        // An unhandled Escape falls through to OpenGameMenu, which can pause the host.
        Assert.True(scene.AttemptDeathEscape());
        Assert.True(scene.AttemptLegacyRestart());
        screens.RestartPressed();
        Assert.Null(scene.RestartConfirmation);
        Assert.Null(scene.ScreenCommand);

        var ready = death.Clone();
        ready.Tick += 30;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
        scene.ObserveNativeFrame();
        Assert.True(screens.RestartReady);
        Assert.True(scene.AttemptDeathEscape());
        await scene.RestartConfirmation!();
        Assert.NotNull(scene.ScreenCommand?.RestartTownRequested);
        Assert.True(scene.AttemptLegacyRestart());
    }

    [Fact]
    public async Task ClassicDeathOpensTheGameMenuInsteadOfRestarting()
    {
        await using var peer = new RecoveryPeer(rejectRecovery: false);
        peer.Start();
        await using var scene = new Main { ClassicInterface = true };
        var screens = scene.AttachNativeScreens();
        var client = new AuthoritativeClient(peer.Options);
        await scene.ConnectAdmissionSceneAsync(client, peer.Options);
        Assert.True(scene.PumpAdmissionScene());
        var death = scene.AdmissionModel.Snapshot!.Clone();
        death.Tick += 31;
        death.Players[0].Life = 0;
        death.Players[0].CombatMode = PlayerCombatMode.Death;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: death)]));
        scene.ObserveNativeFrame();
        var ready = death.Clone();
        ready.Tick += 30;
        Assert.True(scene.PumpAdmissionScene([new(Snapshot: ready)]));
        scene.ObserveNativeFrame();

        Assert.True(screens.Classic);
        Assert.True(screens.RestartReady);
        // Single player: the menu opens once when the death delay ends.
        Assert.Equal(1, scene.GameMenuOpens);
        scene.ObserveNativeFrame();
        Assert.Equal(1, scene.GameMenuOpens);
        // Esc opens the menu again; it never restarts directly.
        Assert.True(scene.AttemptDeathEscape());
        Assert.Equal(2, scene.GameMenuOpens);
        Assert.Null(scene.RestartConfirmation);
        Assert.Null(scene.ScreenCommand);
    }

    [Theory]
    [InlineData(ClientSplash.None, false, false)]
    [InlineData(ClientSplash.Title, false, true)]
    [InlineData(ClientSplash.LogoAndTitle, true, true)]
    public async Task IntroOffStillShowsTheSelectedTitleAfterTheOptionalLogo(ClientSplash splash, bool logo, bool title)
    {
        await using var scene = new Main();
        var screens = scene.AttachNativeScreens(new() { Intro = ClientIntro.Off, Splash = splash });
        var startup = new NativeMenuStartup();
        startup.Start(scene.PlayIntro);
        Assert.Equal(logo, screens.Program.Any(step => step.Id == NativeMovie.Logo));
        Assert.DoesNotContain(screens.Program, step => step.Id == NativeMovie.Diablo1);
        if (logo) {
            Assert.False(startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
            screens.CompleteMovie();
        }
        Assert.Equal(title, startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
        Assert.False(startup.TakeTitle(scene.ShowNativeTitleSplash, () => true));
    }

    private sealed class EndingOwnedHost : IAsyncDisposable
    {
        private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource closing = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Closing => closing.Task;
        public ValueTask DisposeAsync()
        {
            closing.SetResult();
            return new(closed.Task);
        }
        public void Finish() => closed.SetResult();
    }
}
