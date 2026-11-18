using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePackWithdrawalTests
{
    [Fact]
    public void RecordedClearedPointCanRemainInTheWindowButMoveOverTheHudDuringHover()
    {
        var camera = NativeSceneViewport.Create(592, 531, 112, 112, 62, 35);
        bool World((int X, int Y) tile) { var point = camera.WorldToScreen(tile.X, tile.Y); return point.X >= 4 && point.X < 588 && point.Y >= 4 && point.Y < 527; }
        var cleared = (64, 29); var future = (62, 36);
        Assert.Equal(cleared, NativePackWithdrawal.VisiblePoint(cleared, future, World));
        camera = NativeSceneViewport.Create(592, 531, 112, 112, 62, 37);
        Assert.InRange(camera.WorldToScreen(cleared.Item1, cleared.Item2).X, 592, 1028); // Inside the window, outside Main.WorldArea.
        Assert.Equal(future, NativePackWithdrawal.VisiblePoint(cleared, future, World));
    }

    [Fact]
    public void AnAcceptedLongWalkStillNeedsAServerStopAfterTheClientRouteUiWasCancelled()
    {
        var state = State(); var player = state.Boundary.Player!;
        Assert.True(state.Boundary.CommandsAdmitted);
        Assert.True(NativePackWithdrawal.NeedsServerStop(player));
        player.CurrentAction = null; player.CombatMode = PlayerCombatMode.Stand;
        Assert.True(NativePackWithdrawal.NeedsServerStop(player)); // Between native steps.
        player.NativeWalkPathPending = false;
        Assert.False(NativePackWithdrawal.NeedsServerStop(player));
    }

    [Fact]
    public async Task StopTheAutomaticRouteBeforeHoverThenWaitForTheFreshMovementDispatch()
    {
        var state = State(); var automatic = true; var frames = 0; var clicked = false;
        var result = await NativePackWithdrawal.QueueAsync(() => state,
            () => { automatic = false; return Task.CompletedTask; }, fallback => {
                Assert.False(automatic); Assert.False(fallback); clicked = true; return Task.FromResult(182UL);
            }, () => {
                Assert.True(clicked);
                if (++frames == 2) state = state with { Boundary = state.Boundary with { LastQueuedSequence = 183, PendingCount = 1 } };
                return Task.CompletedTask;
            });
        Assert.Equal(183UL, result); Assert.Equal(2, frames);
    }

    [Fact]
    public async Task AnIgnoredClearedCellClickRetriesTheVisiblePlayerTileRatherThanAbandoningTheLongWalk()
    {
        var state = State(); var attempts = new List<bool>(); var stops = 0;
        var result = await NativePackWithdrawal.QueueAsync(() => state,
            () => { stops++; return Task.CompletedTask; }, fallback => {
                attempts.Add(fallback);
                if (fallback) state = state with { Boundary = state.Boundary with { LastQueuedSequence = 183, PendingCount = 1 } };
                return Task.FromResult(182UL);
            }, () => Task.CompletedTask);
        Assert.Equal(183UL, result); Assert.Equal(new[] { false, true }, attempts); Assert.Equal(1, stops);
    }

    [Fact]
    public async Task TheCursorIsCapturedAfterHoverAndCorrelatedRetryReceiptsCanAdvanceItAgain()
    {
        var state = State();
        var result = await NativePackWithdrawal.QueueAsync(() => state, () => Task.CompletedTask, _ => {
            state = state with { Boundary = state.Boundary with { LastQueuedSequence = 184, PendingCount = 1 } };
            return Task.FromResult(183UL); // Hover admitted the preceding route command; the manual move is 184.
        }, () => Task.CompletedTask);
        Assert.Equal(184UL, result);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task ATooLateRetryOfTheOldRouteCannotMasqueradeAsTheWithdrawal(bool ownRetry)
    {
        var state = State(); var attempts = 0;
        var result = await NativePackWithdrawal.QueueAsync(() => state, () => Task.CompletedTask, _ => {
            attempts++;
            var before = state.Boundary.LastQueuedSequence;
            if (attempts == 1) {
                state = state with { IntentSequence = ownRetry ? 183UL : 182UL,
                    Boundary = state.Boundary with { LastQueuedSequence = ownRetry ? 184UL : 183UL } };
            } else {
                state = state with { IntentSequence = before + 1,
                    Boundary = state.Boundary with { LastQueuedSequence = before + 1 } };
            }
            return Task.FromResult(before);
        }, () => Task.CompletedTask);
        Assert.Equal(ownRetry ? 183UL : 184UL, result);
        Assert.Equal(ownRetry ? 1 : 2, attempts);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task AWalkThatAlreadyStoppedOrArrivedDuringUiCancellationNeedsNoNewCommand(bool arrived)
    {
        var state = State();
        var result = await NativePackWithdrawal.QueueAsync(() => state, () => {
            var player = state.Boundary.Player!;
            player.NativeWalkPathPending = false; player.CurrentAction = null; player.CombatMode = PlayerCombatMode.Stand;
            if (arrived) player.LevelId = 13;
            return Task.CompletedTask;
        }, _ => throw new Exception("No extra input at a completed boundary"), () => Task.CompletedTask);
        Assert.Null(result);
    }

    [Fact]
    public async Task RepeatedMissedInputHasABoundedNamedFailureWithTheActualBoundary()
    {
        var state = State(); var clicks = 0; var frames = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativePackWithdrawal.QueueAsync(() => state,
            () => Task.CompletedTask, _ => { clicks++; return Task.FromResult(182UL); },
            () => { frames++; return Task.CompletedTask; }));
        Assert.Equal(3, clicks); Assert.Equal(9, frames);
        Assert.Contains("after 3 real clicks", error.Message); Assert.Contains("queued=182", error.Message);
        Assert.Contains("receipt=182/17463/Accepted", error.Message);
    }

    [Fact]
    public async Task WrongIntentAndDeathRemainFailuresInsteadOfPretendingTheWithdrawalSucceeded()
    {
        var state = State();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativePackWithdrawal.QueueAsync(() => state,
            () => Task.CompletedTask, _ => {
                state = state with { Intent = Command.IntentOneofCase.DropItemRequested,
                    Boundary = state.Boundary with { LastQueuedSequence = 183 } };
                return Task.FromResult(182UL);
            }, () => Task.CompletedTask));
        Assert.Contains("DropItemRequested instead of movement", error.Message);
        state.Boundary.Player!.Life = 0;
        error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativePackWithdrawal.QueueAsync(() => state,
            () => Task.CompletedTask, _ => throw new Exception("No input after death"), () => Task.CompletedTask));
        Assert.Contains("character died", error.Message);
    }

    private static NativePackWithdrawal.Observation State()
    {
        var snapshot = new Snapshot { Tick = 17612 };
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 12, PositionX = 62, PositionY = 35,
            Life = 13414, LifeMaximum = 15488, CombatMode = PlayerCombatMode.WalkSouthwards,
            CurrentAction = new() { Kind = PlayerActionKind.Move }, NativeWalkPathPending = true });
        return new(new(snapshot, new() { ClientSequence = 182, AppliedTick = 17463, Status = CommandStatus.Accepted }, 182, 0),
            Command.IntentOneofCase.MoveRequested);
    }
}
