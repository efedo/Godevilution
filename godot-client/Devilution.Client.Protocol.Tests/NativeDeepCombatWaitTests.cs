using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeDeepCombatWaitTests
{
    [Theory]
    [InlineData(PlayerCombatMode.Attack)]
    [InlineData(PlayerCombatMode.GotHit)]
    [InlineData(PlayerCombatMode.WalkNorthwards)]
    public async Task RecordedThreeQuarterCrossingHealsDuringTheActionAndRetainsItsReceipt(PlayerCombatMode mode)
    {
        var state = State();
        var player = state.Player!;
        player.CombatMode = mode;
        player.CurrentAction = new() { Kind = PlayerActionKind.Attack };
        var frames = 0; var heals = 0; ulong healedAt = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            state.Snapshot!.Tick = frames++ == 0 ? 7996UL : 8040UL;
            if (frames == 1) player.Life = 6912; // Original observed 7976:8256 -> late request 8106:832.
            else { player.CombatMode = PlayerCombatMode.Stand; player.CurrentAction = null; }
            return Task.CompletedTask;
        }, () => {
            heals++; healedAt = state.Snapshot!.Tick;
            Assert.NotEqual(PlayerCombatMode.Stand, player.CombatMode);
            player.Life = player.LifeMaximum;
            state = state with { LastQueuedSequence = 85, Receipt = new() {
                ClientSequence = 85, AppliedTick = healedAt, Status = CommandStatus.Accepted,
            } };
            return Task.CompletedTask;
        }, player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => frames > 4,
            "deep attack or approach", expectedIntent: 84);
        Assert.Equal(1, heals);
        Assert.Equal(7996UL, healedAt);
        Assert.Equal(84UL, receipt!.ClientSequence);
        Assert.Equal(85UL, state.Receipt!.ClientSequence);
        Assert.True(frames <= 3);
    }

    [Fact]
    public async Task TooLateRetryReceiptIsPreservedAcrossARealLaterPotionReceipt()
    {
        var state = State() with { LastQueuedSequence = 86, ReceiptIntentSequence = 84,
            Receipt = new() { ClientSequence = 86, AppliedTick = 7976, Status = CommandStatus.Accepted } };
        state.Player!.Life = 6400;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => Task.CompletedTask, () => {
            state.Player!.Life = 9344;
            state = state with { LastQueuedSequence = 87, ReceiptIntentSequence = 87,
                Receipt = new() { ClientSequence = 87, AppliedTick = 7976, Status = CommandStatus.Accepted } };
            return Task.CompletedTask;
        }, player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => false, "retry", 84);
        Assert.Equal(86UL, receipt!.ClientSequence);
    }

    [Fact]
    public async Task PendingAdmissionDoesNotDrinkOrCompleteAndSnapshotMustCoverTheReceipt()
    {
        var state = State() with { PendingCount = 1 };
        state.Player!.Life = 6400;
        var frames = 0; var heals = 0;
        await NativeDeepCombatWait.WaitAsync(() => state, () => {
            frames++;
            state = state with { PendingCount = 0, Receipt = new() {
                ClientSequence = 84, AppliedTick = 7978, Status = CommandStatus.Accepted,
            } };
            if (frames >= 2) state.Snapshot!.Tick = 7978;
            return Task.CompletedTask;
        }, () => { Assert.Equal(2, frames); heals++; state.Player!.Life = 9344; return Task.CompletedTask; },
            player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => frames > 4, "admission", 84);
        Assert.Equal(1, heals);
    }

    [Fact]
    public async Task AWalkAttackBoundaryCanFinishBeforeStandAfterHealing()
    {
        var state = State(); state.Player!.CombatMode = PlayerCombatMode.WalkNorthwards;
        state.Player.Life = 6400;
        var healed = false;
        await NativeDeepCombatWait.WaitAsync(() => state, () => Task.CompletedTask,
            () => { healed = true; state.Player.Life = 9344; return Task.CompletedTask; },
            player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => false, "adjacent target", 84,
            reached: _ => true);
        Assert.True(healed);
        Assert.Equal(PlayerCombatMode.WalkNorthwards, state.Player.CombatMode);
    }

    [Fact]
    public async Task RecordedL12BoundaryThatSettlesOnTheDeadlineIsAccepted()
    {
        var state = State() with { LastQueuedSequence = 182, Receipt = new() {
            ClientSequence = 182, AppliedTick = 17463, Status = CommandStatus.Accepted,
        } };
        state.Snapshot!.Tick = 17832;
        state.Player!.LevelId = 12; state.Player.PositionX = 63; state.Player.PositionY = 60;
        state.Player.Life = 12249; state.Player.LifeMaximum = 15488;
        await NativeDeepCombatWait.WaitAsync(() => state, () => throw new Exception("Already settled"),
            () => throw new Exception("No healing needed"), _ => false, _ => true, "L12 boundary");
        state.Player.NativeWalkPathPending = true;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => throw new Exception("Expired walking boundary"), () => Task.CompletedTask, _ => false,
            _ => true, "L12 unfinished walk"));
        Assert.Contains("timed out", error.Message);
    }

    [Fact]
    public async Task MovingTheDeadlineCheckAfterReadinessCannotCreateAnUnlimitedHealingWait()
    {
        var state = State(); state.Player!.Life = 6400;
        var heals = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => Task.CompletedTask, () => { heals++; return Task.CompletedTask; }, _ => true,
            _ => true, "expired healing"));
        Assert.Contains("timed out", error.Message); Assert.Equal(0, heals);
    }

    [Fact]
    public async Task UnchangedRecoveryCannotSpinOrWaitForeverAndDeathIsImmediate()
    {
        var state = State(); state.Player!.Life = 6400; state.Player.CombatMode = PlayerCombatMode.GotHit;
        var frames = 0; var heals = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => { frames++; return Task.CompletedTask; }, () => { heals++; return Task.CompletedTask; },
            _ => true, _ => frames >= 3, "stalled hit recovery", 84));
        Assert.Equal(1, heals);
        Assert.Contains("timed out", error.Message);
        Assert.Contains("queued=84", error.Message);
        state.Player.Life = 0;
        error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => throw new Exception("must not wait"), () => throw new Exception("must not drink"),
            _ => true, _ => false, "dead Warrior", 84));
        Assert.Contains("character died", error.Message);
    }

    [Fact]
    public async Task PotionBudgetStillStopsStunLockedSettlementWithoutProgress()
    {
        var state = State(); state.Player!.Life = 6400; state.Player.CombatMode = PlayerCombatMode.GotHit;
        var budget = new NativeCavesCombatBudget(state.Snapshot!, 16);
        var remaining = 16;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => { state.Snapshot!.Tick++; return Task.CompletedTask; },
            () => { remaining--; return Task.CompletedTask; }, _ => true,
            _ => state.Snapshot!.Tick > 8000, "bounded recovery", 84, afterHealing: () => {
                if (budget.Exhausted(state.Snapshot!, remaining)) throw new InvalidOperationException("three potions without progress");
            }));
        Assert.Equal(13, remaining);
        Assert.Contains("three potions", error.Message);
    }

    [Fact]
    public async Task RecordedSnowWitchChipHitsDoNotDrainThreeFullHealsWhileTheHeroIsHealthy()
    {
        var state = State(); state.Player!.LevelId = 13; state.Player.LifeMaximum = 15488;
        state.Player.Life = 11584; state.Player.CombatMode = PlayerCombatMode.WalkNorthwards;
        var frames = 0; var heals = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            state.Snapshot!.Tick++;
            if (++frames == 1) state.Player!.Life = 10576;
            else if (frames == 2) state.Player!.Life = 7000;
            else { state.Player!.Life = 15488; state.Player.CombatMode = PlayerCombatMode.Stand; }
            return Task.CompletedTask;
        }, () => {
            Assert.Equal(7000, state.Player!.Life);
            heals++; state.Player.Life = 15488;
            return Task.CompletedTask;
        }, player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => frames > 5, "Hell chip damage", 84);
        Assert.Equal(1, heals);
        Assert.Equal(84UL, receipt!.ClientSequence);
        Assert.Equal(3, frames);
    }

    private static AcceptanceCommandBoundary.Observation State()
    {
        var snapshot = new Snapshot { Tick = 7976 };
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 10, Life = 8256, LifeMaximum = 9344,
            CombatMode = PlayerCombatMode.Stand });
        return new(snapshot, new() { ClientSequence = 84, AppliedTick = 7956, Status = CommandStatus.Accepted }, 84, 0);
    }
}
