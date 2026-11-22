using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Recorded L13 knight kills must not refund the four full heals needed to escape Snow Witch fire. */
public sealed class NativeHellTravelPolicyTests
{
    [Theory]
    [InlineData(13U)] [InlineData(14U)] [InlineData(15U)] [InlineData(16U)]
    public void HealthyCombatStopsAtFourPotionsButEscapingMayUseThem(uint level)
    {
        var player = new PlayerSnapshot { LevelId = level, Life = 15488, LifeMaximum = 15488 };
        Assert.True(NativeHellTravelPolicy.MustRegroup(player, 4, escaping: false));
        Assert.True(NativeHellTravelPolicy.MustRegroup(player, 0, escaping: false));
        Assert.False(NativeHellTravelPolicy.MustRegroup(player, 5, escaping: false));
        Assert.False(NativeHellTravelPolicy.MustRegroup(player, 4, escaping: true));
    }

    [Theory]
    [InlineData(0U)] [InlineData(4U)] [InlineData(8U)] [InlineData(9U)] [InlineData(12U)]
    public void ExistingShallowAndCavesJourneysKeepTheirPolicy(uint level)
    {
        Assert.False(NativeHellTravelPolicy.Applies(level));
        Assert.False(NativeHellTravelPolicy.MustRegroup(new() { LevelId = level, Life = 64 }, 0, escaping: false));
        NativeCavesHealingStock.RequireDepartureSupply(3, 0, level);
    }

    [Theory]
    [InlineData(10, 14656, false)] // First kill: walking all the way out just to refill six slots caused the pack engagement.
    [InlineData(8, 14656, false)]
    [InlineData(7, 14656, false)]
    [InlineData(5, 15488, false)]
    [InlineData(4, 15488, true)]
    [InlineData(16, 6224, true)]
    public void RestockOnlyWhenAnotherBoundedEngagementOrHealthNeedsIt(int supply, int life, bool restock)
        => Assert.Equal(restock, NativeHellTravelPolicy.RestockAfterKill(new() { Life = life, LifeMaximum = 15488 }, supply));

    [Theory]
    [InlineData(13U, false, true)] [InlineData(16U, false, true)]
    [InlineData(13U, true, false)] [InlineData(16U, true, false)]
    [InlineData(12U, false, false)] [InlineData(8U, false, false)]
    public void TransitAvoidsIncidentalRangedPacksButAnActualBlockerCanStillBeCleared(uint level, bool routeBlocked, bool adjacentOnly)
        => Assert.Equal(adjacentOnly, NativeHellTravelPolicy.AdjacentOnlyBeforeTravel(level, routeBlocked));

    [Theory]
    [InlineData(13U, true, CommandRejectReason.Unspecified, false)]
    [InlineData(16U, true, CommandRejectReason.Unspecified, false)]
    [InlineData(13U, true, CommandRejectReason.InvalidTarget, true)]
    [InlineData(13U, false, CommandRejectReason.InvalidTarget, true)]
    [InlineData(13U, false, CommandRejectReason.Unspecified, true)]
    [InlineData(12U, true, CommandRejectReason.Unspecified, true)]
    [InlineData(8U, true, CommandRejectReason.Unspecified, true)]
    public void AHealingPauseDoesNotTurnHellTransitIntoADistantThreatChase(
        uint level, bool healing, CommandRejectReason reason, bool blocked)
    {
        var receipt = new CommandResult { Status = reason == CommandRejectReason.Unspecified ? CommandStatus.Accepted : CommandStatus.Rejected,
            RejectReason = reason };
        Assert.Equal(blocked, NativeHellTravelPolicy.RouteBlockedAfterInterrupt(level, healing, receipt));
        if (healing && NativeHellTravelPolicy.Applies(level) && reason != CommandRejectReason.InvalidTarget)
            Assert.True(NativeHellTravelPolicy.AdjacentOnlyBeforeTravel(level, blocked));
    }

    [Fact]
    public async Task HealthyRepeatedReserveEscapesWithoutAKillOrDamageStillHaveABoundedRestockGuard()
    {
        var recovery = new NativeCavesCombatRecovery(); var actions = new List<string>();
        Task Travel(uint level, bool flee) { actions.Add($"{level}/{flee}"); return Task.CompletedTask; }
        Task Restock() { actions.Add("restock"); return Task.CompletedTask; }
        await recovery.RestockAsync(13, Travel, Restock);
        await recovery.RestockAsync(13, Travel, Restock);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => recovery.RestockAsync(13, Travel, Restock));
        Assert.Contains("two retreat/restock", error.Message);
        Assert.Equal(new[] { "0/True", "restock", "13/False", "0/True", "restock", "13/False" }, actions);
    }

    [Fact]
    public async Task FullLifeAtTheEscapeReserveRestocksThenRetriesTheBlockedQuestApproach()
    {
        var player = new PlayerSnapshot { LevelId = 13, Life = 15488, LifeMaximum = 15488 };
        var recovery = new NativeCavesCombatRecovery();
        var supply = 4;
        var steps = new List<string>();
        await NativeJourneySafety.FinishObjectiveAsync(() => {
            steps.Add("approach Steel Tome");
            if (NativeHellTravelPolicy.MustRegroup(player, supply, recovery.IsEscaping))
                throw new NativeWarriorRetreatException("Potion reserve reached.");
            return Task.CompletedTask;
        }, () => player.Life > 0, _ => recovery.RestockAsync(player.LevelId,
            (level, flee) => {
                steps.Add($"L{level}/{flee}");
                player.LevelId = level;
                return Task.CompletedTask;
            }, () => {
                steps.Add("restock");
                supply = 8;
                return Task.CompletedTask;
            }), maximumRetreats: 2);
        Assert.Equal(new[] { "approach Steel Tome", "L0/True", "restock", "L13/False", "approach Steel Tome" }, steps);
        Assert.Equal(13U, player.LevelId);
        Assert.Equal(15488, player.Life);
    }

    [Fact]
    public async Task AnObjectiveCannotRetryAfterSpendingItsRetreatBudget()
    {
        var attempts = 0;
        var restocks = 0;
        await Assert.ThrowsAsync<NativeWarriorRetreatException>(() => NativeJourneySafety.FinishObjectiveAsync(
            () => { attempts++; throw new NativeWarriorRetreatException("Potion reserve reached."); }, () => true,
            _ => { restocks++; return Task.CompletedTask; }, maximumRetreats: 2));
        Assert.Equal(3, attempts);
        Assert.Equal(2, restocks);
    }

    [Fact]
    public void TownCannotSendTheHeroBackWithOnlyTheEscapeReserve()
    {
        var error = Assert.Throws<InvalidOperationException>(() => NativeCavesHealingStock.RequireDepartureSupply(4, 0, 16));
        Assert.Contains("need at least 5", error.Message);
        NativeCavesHealingStock.RequireDepartureSupply(5, 0, 16);
    }

    [Fact]
    public void NestedEscapeAndResumeTransitScopesUnwindEvenWhenTravelFails()
    {
        var recovery = new NativeCavesCombatRecovery();
        Assert.False(recovery.IsEscaping);
        using (recovery.BeginEscape(false)) Assert.False(recovery.IsEscaping);
        Assert.Throws<InvalidOperationException>((Action)(() => {
            using var resume = recovery.BeginEscape(true);
            using (recovery.BeginEscape(true)) Assert.True(recovery.IsEscaping);
            Assert.True(recovery.IsEscaping);
            throw new InvalidOperationException("blocked retreat");
        }));
        Assert.False(recovery.IsEscaping);
    }

    [Fact]
    public async Task InActionHealingCannotSpendTheEscapeReserveEvenAfterThePotionRestoresFullLife()
    {
        var state = State(); var remaining = 5; var heals = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state,
            () => { state.Snapshot!.Tick++; return Task.CompletedTask; },
            () => { remaining--; heals++; state.Player!.Life = state.Player.LifeMaximum; return Task.CompletedTask; },
            player => NativeRouteHealingPolicy.ThresholdReached(player, false), s => s.Snapshot!.Tick > 30020,
            "Snow Witch hit recovery", 560, onAdmitted: () => RequireReserve(state.Player!, remaining, false)));
        Assert.Equal(1, heals);
        Assert.Equal(4, remaining);
        Assert.Equal(15488, state.Player!.Life);
        Assert.Contains("escape reserve", error.Message);
    }

    [Fact]
    public async Task ReserveIsCheckedOnlyAfterReceiptAndSnapshotAdmission()
    {
        var state = State() with { PendingCount = 1 }; var frames = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(() => state, () => {
            frames++;
            state = state with { PendingCount = 0, Receipt = new() { ClientSequence = 560, AppliedTick = 30008, Status = CommandStatus.Accepted } };
            if (frames == 2) state.Snapshot!.Tick = 30008;
            return Task.CompletedTask;
        }, () => throw new InvalidOperationException("must regroup before drinking"), _ => true,
            _ => frames > 4, "admitted escape boundary", 560, onAdmitted: () => RequireReserve(state.Player!, 4, false)));
        Assert.Equal(2, frames);
        Assert.Contains("escape reserve", error.Message);
    }

    [Fact]
    public async Task EscapeWaitCanDrinkTheReservedPotionAndStillPreservesTheWalkReceipt()
    {
        var state = State(); var remaining = 4; var recovery = new NativeCavesCombatRecovery();
        using (recovery.BeginEscape(true)) {
            var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => Task.CompletedTask, () => {
                remaining--; state.Player!.Life = 15488; state.Player.CombatMode = PlayerCombatMode.Stand;
                state = state with { LastQueuedSequence = 561, Receipt = new() { ClientSequence = 561, AppliedTick = 30007, Status = CommandStatus.Accepted } };
                return Task.CompletedTask;
            }, player => NativeRouteHealingPolicy.ThresholdReached(player, false), _ => false, "L13 Town warp", 560,
                onAdmitted: () => RequireReserve(state.Player!, remaining, recovery.IsEscaping));
            Assert.Equal(560UL, receipt!.ClientSequence);
        }
        Assert.Equal(3, remaining);
        Assert.False(recovery.IsEscaping);
        Assert.Throws<InvalidOperationException>(() => RequireReserve(state.Player!, remaining, recovery.IsEscaping));
    }

    private static void RequireReserve(PlayerSnapshot player, int remaining, bool escaping)
    {
        if (NativeHellTravelPolicy.MustRegroup(player, remaining, escaping))
            throw new InvalidOperationException("Hell escape reserve reached");
    }

    private static AcceptanceCommandBoundary.Observation State()
    {
        var snapshot = new Snapshot { Tick = 30007 };
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 13, Life = 7000, LifeMaximum = 15488,
            CombatMode = PlayerCombatMode.GotHit });
        return new(snapshot, new() { ClientSequence = 560, AppliedTick = 29990, Status = CommandStatus.Accepted }, 560, 0);
    }
}
