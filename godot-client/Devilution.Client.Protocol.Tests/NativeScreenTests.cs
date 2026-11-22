using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeScreenTests
{
    // Native load_screens.cpp PickCutscene and LoadCutsceneBackground.
    [Theory]
    [InlineData(NativeLoadKind.Start, 0, 0, "cutstart", 421, 43)]
    [InlineData(NativeLoadKind.Next, 0, 1, "cuttt", 421, 43)]
    [InlineData(NativeLoadKind.Next, 1, 2, "cutl1d", 37, 138)]
    [InlineData(NativeLoadKind.Previous, 5, 4, "cutl1d", 37, 138)]
    [InlineData(NativeLoadKind.TownWarp, 0, 5, "cut2", 37, 254)]
    [InlineData(NativeLoadKind.Next, 8, 9, "cut3", 421, 43)]
    [InlineData(NativeLoadKind.TownWarp, 0, 9, "cut3", 421, 43)]
    [InlineData(NativeLoadKind.Next, 12, 13, "cut4", 421, 43)]
    [InlineData(NativeLoadKind.Next, 15, 16, "cutgate", 421, 43)]
    [InlineData(NativeLoadKind.TownWarp, 0, 13, "cut4", 421, 43)]
    [InlineData(NativeLoadKind.TownWarpUp, 13, 0, "cuttt", 421, 43)]
    [InlineData(NativeLoadKind.RestartTown, 12, 0, "cuttt", 421, 43)]
    [InlineData(NativeLoadKind.Portal, 12, 0, "cutportl", 421, 43)]
    [InlineData(NativeLoadKind.Portal, 0, 12, "cutportl", 421, 43)]
    [InlineData(NativeLoadKind.SetLevel, 6, 0x80000005U, "cut2", 37, 254)]
    [InlineData(NativeLoadKind.ReturnFromSet, 0x80000005U, 6, "cut2", 37, 254)]
    [InlineData(NativeLoadKind.SetLevel, 15, 0x8000000bU, "cutportr", 421, 43)]
    [InlineData(NativeLoadKind.ReturnFromSet, 0x8000000bU, 15, "cutportr", 421, 43)]
    [InlineData(NativeLoadKind.SetLevel, 3, 0x80000003U, "cutl1d", 37, 138)]
    [InlineData(NativeLoadKind.SetLevel, 0, 0x8000000fU, "cut4", 421, 43)]
    [InlineData(NativeLoadKind.ReturnFromSet, 0x8000000fU, 0, "cuttt", 421, 43)]
    public void CutsceneAndProgressBarMatchTheNativeSelectionTable(object kind, uint oldLevel, uint level,
        string sheet, int y, int color)
    {
        Assert.Equal(new NativeCutscene(sheet, y, color), NativeCutscene.Select(new((NativeLoadKind)kind, oldLevel, level)));
        Assert.Equal((53, 22, 534), (NativeCutscene.BarX, NativeCutscene.BarHeight, NativeCutscene.MaxProgress));
    }

    [Theory]
    [InlineData(NativeMovieInput.KeyDown, false, true)]
    [InlineData(NativeMovieInput.EscapeDown, true, true)]
    [InlineData(NativeMovieInput.MouseUp, false, true)]
    [InlineData(NativeMovieInput.ControllerButton, false, true)]
    [InlineData(NativeMovieInput.Other, false, false)]
    public void SkipsMoviesInNativeInputPhases(object input, bool locked, bool skippable)
    {
        Assert.Equal(locked, new NativeMovieStep(NativeMovie.Fprst3).CanSkip((NativeMovieInput)input));
        Assert.Equal(skippable, new NativeMovieStep(NativeMovie.Logo, UserCanClose: true).CanSkip((NativeMovieInput)input));
    }

    [Fact]
    public void LogoUsesSplashAndOnceIsConsumedByTheDiabloIntroOnly()
    {
        var defaults = new ClientOptions();
        Assert.Equal([NativeMovie.Logo, NativeMovie.Diablo1], NativeMoviePrograms.Intro(defaults).Select(step => step.Id));
        Assert.Equal(ClientIntro.Once, NativeMoviePrograms.AfterMovie(defaults.Intro, NativeMovie.Logo));
        Assert.Equal(ClientIntro.Off, NativeMoviePrograms.AfterMovie(defaults.Intro, NativeMovie.Diablo1));
        Assert.Equal(ClientIntro.On, NativeMoviePrograms.AfterMovie(ClientIntro.On, NativeMovie.Diablo1));
        Assert.Equal([NativeMovie.Logo], NativeMoviePrograms.Intro(defaults with { Intro = ClientIntro.Off }).Select(step => step.Id));
        Assert.Equal([NativeMovie.Diablo1], NativeMoviePrograms.Intro(defaults with { Splash = ClientSplash.Title }).Select(step => step.Id));
        Assert.Empty(NativeMoviePrograms.Intro(defaults with { Intro = ClientIntro.Off, Splash = ClientSplash.None }));
    }

    [Fact]
    public void PaletteFadeAndProgressWaitForAdmittedDestination()
    {
        Assert.Equal(0, NativeLoadFade.Light(0));
        Assert.Equal(24, NativeLoadFade.Light(0.05));
        Assert.Equal(255, NativeLoadFade.Light(0.533));
        Assert.Equal(256, NativeLoadFade.Light(0.534));
        var fade = new NativeLoadFade();
        fade.Start(new(NativeLoadKind.Next, 8, 9), alreadyAdmitted: false);
        Assert.Equal(23, fade.Progress);
        fade.Acknowledge();
        Assert.Equal(92, fade.Progress);
        fade.Advance(NativeLoadFade.FadeSeconds);
        Assert.Equal(NativeLoadPhase.CutsceneIn, fade.Phase);
        Assert.Equal(1, fade.Darkness);
        fade.Advance(NativeLoadFade.FadeSeconds);
        fade.Advance(60);
        Assert.Equal(NativeLoadPhase.Wait, fade.Phase);
        Assert.Equal(0, fade.Darkness);
        Assert.Equal(92, fade.Progress);
        fade.Admit();
        Assert.Equal(534, fade.Progress);
        fade.Advance(0);
        Assert.Equal(NativeLoadPhase.CutsceneOut, fade.Phase);
        fade.Advance(NativeLoadFade.FadeSeconds);
        Assert.Equal(NativeLoadPhase.SceneIn, fade.Phase);
        Assert.Equal(1, fade.Darkness);
        fade.Advance(NativeLoadFade.FadeSeconds);
        Assert.Equal(NativeLoadPhase.Idle, fade.Phase);
    }

    [Fact]
    public void AcknowledgedStairsWaitForTheNewLevelAndRejectedRoutesFadeBack()
    {
        var travel = new NativeScreenTravel();
        Assert.Equal(NativeLoadRoute.Start, travel.Observe(null, joining: true).Pending);
        var source = SnapshotOn(4);
        source.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 4, WarpTriggers = {
            new WarpTriggerSnapshot { WarpId = 1, TriggerX = 11, TriggerY = 10, Available = true, TargetLevelId = 5 },
        } });
        Assert.Equal(NativeLoadRoute.Start, travel.Observe(source, joining: false).Admitted);
        travel.Queue(source, 3, new Command { MoveRequested = new MoveRequested { DirectionX = 1 } });
        var planned = new NativeLoadRoute(NativeLoadKind.Next, 4, 5);
        Assert.Equal(planned, travel.Observe(source, joining: false).Pending);
        travel.Complete(new CommandResult { ClientSequence = 3, Status = CommandStatus.Rejected }, retryPending: true);
        travel.Retry(3, 4);
        travel.Complete(new CommandResult { ClientSequence = 4, Status = CommandStatus.Accepted, AppliedTick = 10 }, retryPending: false);
        Assert.Equal(new NativeLoadObservation(planned, null, true), travel.Observe(source, joining: false));
        Assert.Equal(planned, travel.Observe(SnapshotOn(5), joining: false).Admitted);
        Assert.Equal(default, travel.Observe(SnapshotOn(5), joining: false));
        var fade = new NativeLoadFade();
        fade.Start(planned, alreadyAdmitted: false);
        fade.Advance(0.1);
        fade.Cancel();
        Assert.Equal(NativeLoadPhase.SceneIn, fade.Phase);
        fade.Advance(0.2);
        Assert.Equal(NativeLoadPhase.Idle, fade.Phase);
    }

    [Fact]
    public void PortalAdmissionKeepsItsOwnLoadingArtEvenWhenTheDestinationIsTown()
    {
        var travel = new NativeScreenTravel();
        var before = SnapshotOn(5);
        before.Portals.Add(new PortalSnapshot { PortalId = 9, SourceLevelId = 5, SourcePositionX = 10,
            SourcePositionY = 10, DestinationLevelId = 0, DestinationPositionX = 19, DestinationPositionY = 20,
            Bidirectional = true, RemainingTicks = 1, OwnerEntityId = 1 });
        travel.Observe(before, joining: false);
        travel.Queue(before, 2, new Command { UsePortalRequested = new UsePortalRequested { PortalId = 9 } });
        var expected = new NativeLoadRoute(NativeLoadKind.Portal, 5, 0);
        Assert.Equal(expected, travel.Observe(before, joining: false).Pending);
        Assert.Equal(expected, travel.Observe(SnapshotOn(0), joining: false).Admitted);

        travel.Observe(before, joining: false);
        travel.Queue(before, 3, new Command { UsePortalRequested = new UsePortalRequested { PortalId = 9 } });
        Assert.Equal(expected, travel.Observe(before, joining: false).Pending);
        Assert.Equal(default, travel.Observe(before, joining: false, connected: false));
        Assert.Equal(default, travel.Observe(before, joining: false));
    }

    [Theory]
    [InlineData(0, NativeMovie.Diabvic2)]
    [InlineData(1, NativeMovie.Diabvic3)]
    [InlineData(2, NativeMovie.Diabvic1)]
    [InlineData(3, NativeMovie.Diabvic1)]
    [InlineData(4, NativeMovie.Diabvic3)]
    [InlineData(5, NativeMovie.Diabvic2)]
    public void EndingOrdersTheHeroMovieAndOnlyLoopsSkippableCredits(uint heroClass, NativeMovie first)
    {
        var ending = NativeMoviePrograms.Ending(heroClass);
        Assert.Equal(new NativeMovieStep[] { new(first), new(NativeMovie.Diabend), new(NativeMovie.Loopdend, true, true) }, ending);
        Assert.Equal(new NativeMusicTrack?[] { null, null, NativeMusicTrack.Catacombs }, ending.Select(step => step.Music));
    }

    [Fact]
    public void DeathAndVictoryAreDrivenByAdmittedStateAndRestoredVictoryDoesNotReplay()
    {
        var before = SnapshotOn(16);
        var flow = new NativeScreenOutcomes();
        Assert.Equal(default, flow.Observe(before));
        before.Players[0].Life = 0;
        before.Players[0].CombatMode = PlayerCombatMode.Death;
        Assert.False(flow.Observe(before).Death);
        Assert.True(new NativeScreenOutcomes().Observe(before).Death); // Settled checkpoint.
        Assert.False(flow.Observe(SnapshotOn(0)).Death);
        before.VictoryTriggered = true;
        Assert.False(flow.Observe(before).Ending);
        before.Tick = 140;
        Assert.False(flow.Observe(before).Ending);
        before.Tick = 141;
        Assert.True(flow.Observe(before).Ending);
        Assert.False(flow.Observe(before).Ending);
        var restored = new NativeScreenOutcomes();
        Assert.False(restored.Observe(before).Ending);
        before.Tick = 300;
        Assert.False(restored.Observe(before).Ending);
        var trn = Enumerable.Range(0, 256).Select(index => (byte)(255 - index)).ToArray();
        Assert.Equal(223, NativeScreenOutcomes.DeathIndex(32, hell: true, trn));
        Assert.Equal(31, NativeScreenOutcomes.DeathIndex(31, hell: true, trn));
        Assert.Equal(224, NativeScreenOutcomes.DeathIndex(31, hell: false, trn));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoritativeDiabloEndTickSurvivesWireAndAReconnectDuringDeathStillCuesTheEnding(bool reconnecting)
    {
        var snapshot = SnapshotOn(16);
        var flow = new NativeScreenOutcomes();
        flow.Observe(snapshot);
        snapshot.Tick = 80;
        snapshot.VictoryTriggered = true;
        snapshot.NativeDiabloEndingTick = 160; // The client first observes victory well after Diablo died.
        var wire = Snapshot.Parser.ParseFrom(Google.Protobuf.MessageExtensions.ToByteArray(snapshot));
        Devilution.Protocol.AuthoritativeNativeDiabloVictoryState.Validate(wire);
        if (reconnecting) flow.ObserveConnectionBaseline(wire);
        Assert.False(flow.Observe(wire).Ending);
        wire.Tick = 159;
        Assert.False(flow.Observe(wire).Ending);
        wire.Tick = 160;
        Assert.True(flow.Observe(wire).Ending);
        Assert.False(flow.Observe(wire).Ending);
        flow.ObserveConnectionBaseline(wire);
        Assert.False(flow.Observe(wire).Ending);
        var cold = new NativeScreenOutcomes();
        cold.ObserveConnectionBaseline(wire);
        Assert.False(cold.Observe(wire).Ending);
        wire.VictoryTriggered = false;
        Assert.Throws<InvalidDataException>(() => Devilution.Protocol.AuthoritativeNativeDiabloVictoryState.Validate(wire));
        wire.VictoryTriggered = true;
        wire.NativeDiabloEndingTick = 301;
        Assert.Throws<InvalidDataException>(() => Devilution.Protocol.AuthoritativeNativeDiabloVictoryState.Validate(wire));
    }

    [Fact]
    public async Task RejectedVictoryArchiveLeavesTheEndingPendingUntilSaveSucceeds()
    {
        var now = DateTimeOffset.UnixEpoch;
        var ending = new NativeEndingSequence();
        ending.Observe(true);
        Assert.True(ending.CanPrepare(now));
        await Assert.ThrowsAsync<IOException>(() => ending.PrepareAsync(0,
            () => Task.FromException(new IOException("Save Game failed")), now));
        Assert.True(ending.Pending);
        Assert.False(ending.CanPrepare(now));
        var later = now.AddSeconds(1);
        Assert.True(ending.CanPrepare(later));
        var sequence = await ending.PrepareAsync(0, () => Task.CompletedTask, later);
        Assert.Equal([NativeMovie.Diabvic2, NativeMovie.Diabend, NativeMovie.Loopdend], sequence.Select(step => step.Id));
        Assert.False(ending.Pending);
    }

    [Fact]
    public async Task HeadlessEndingCuesWaitForArchiveOrHandoffAcknowledgement()
    {
        var acknowledgement = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ending = new NativeEndingSequence();
        ending.Observe(true);
        var program = ending.PrepareAsync(2, () => acknowledgement.Task, DateTimeOffset.UnixEpoch);
        Assert.False(program.IsCompleted);
        Assert.True(ending.Pending);
        acknowledgement.SetResult();
        Assert.Equal(NativeMovie.Diabvic1, (await program)[0].Id);
        Assert.False(ending.Pending);
    }

    [Fact]
    public void RestartPromptWaitsForThirtyNativeUpdatesOnTheLastDeathFrame()
    {
        var flow = new NativeScreenOutcomes();
        var snapshot = SnapshotOn(9);
        flow.Observe(snapshot);
        var player = snapshot.Players[0];
        player.Life = 0;
        player.CombatMode = PlayerCombatMode.Death;
        player.CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Death, EndTick = 61 };
        Assert.False(flow.Observe(snapshot).Death);
        player.CurrentAction = null;
        snapshot.Tick = 89;
        Assert.False(flow.Observe(snapshot).Death);
        snapshot.Tick = 90;
        Assert.True(flow.Observe(snapshot).Death);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FastStairsAndPortalsCoverTheDestinationBeforeItCanBeDrawn(bool portal)
    {
        var travel = new NativeScreenTravel();
        var fade = new NativeLoadFade();
        var origin = SnapshotOn(4);
        var destination = portal ? 0U : 5U;
        travel.Observe(origin, joining: false);
        if (portal) {
            origin.Portals.Add(new PortalSnapshot { PortalId = 9, OwnerEntityId = 1, SourceLevelId = 4,
                SourcePositionX = 10, SourcePositionY = 10, DestinationLevelId = destination, RemainingTicks = 20 });
            travel.Queue(origin, 3, new() { UsePortalRequested = new() { PortalId = 9 } });
        } else {
            origin.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 4, WarpTriggers = {
                new WarpTriggerSnapshot { WarpId = 1, TriggerX = 11, TriggerY = 10, Available = true, TargetLevelId = destination },
            } });
            travel.Queue(origin, 3, new() { MoveRequested = new() { DirectionX = 1 } });
        }
        fade.Observe(travel.Observe(origin, joining: false));
        fade.Advance(0.05);
        Assert.Equal(NativeLoadPhase.SceneOut, fade.Phase);
        Assert.InRange(fade.Darkness, 0.01f, 0.99f);

        var admitted = SnapshotOn(destination);
        fade.Observe(travel.Observe(admitted, joining: false));
        Assert.Equal(NativeLoadPhase.CutsceneIn, fade.Phase);
        Assert.Equal(1, fade.Darkness);
        Assert.True(fade.ShowsArt); // The opaque cutscene backdrop covers the entire viewport.
        Assert.Equal(NativeCutscene.MaxProgress, fade.Progress);
        Assert.Equal(portal ? "cutportl" : "cut2", fade.Cutscene.Art);
    }

    [Fact]
    public void APeerWithoutDeathAnimationStillWaitsAfterLiveDeath()
    {
        var flow = new NativeScreenOutcomes();
        var snapshot = SnapshotOn(9);
        flow.Observe(snapshot);
        snapshot.Tick = 10;
        snapshot.Players[0].Life = 0;
        snapshot.Players[0].CombatMode = PlayerCombatMode.Death;
        Assert.False(flow.Observe(snapshot).Death);
        snapshot.Tick = 39;
        Assert.False(flow.Observe(snapshot).Death);
        snapshot.Tick = 40;
        Assert.True(flow.Observe(snapshot).Death);
    }

    private static Snapshot SnapshotOn(uint level) => new() { Tick = 1, Players = {
        new PlayerSnapshot { EntityId = 1, PositionX = 10, PositionY = 10, Life = 64, LevelId = level, CombatMode = PlayerCombatMode.Stand },
    } };
}
