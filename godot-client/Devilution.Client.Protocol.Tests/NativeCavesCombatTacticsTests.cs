using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCavesCombatTacticsTests
{
    [Theory]
    [InlineData(true, 150U, 1)]
    [InlineData(true, 100U, 0)]
    [InlineData(false, 150U, 0)]
    [InlineData(true, 0U, -1)]
    public void CavesRestocksPreferAffordableFullHealingRatherThanAWeakerInventoryFallback(bool caves, uint gold, int selected)
    {
        var stock = new[] {
            new StoreItemSnapshot { Price = 50, State = new() { StableItemId = 2180, ItemActionKind = ItemActionKind.RestorePartialLife } },
            new StoreItemSnapshot { Price = 150, State = new() { StableItemId = 2181, ItemActionKind = ItemActionKind.RestoreFullLife } },
        };
        Assert.Equal(selected, NativeCavesHealingStock.Select(stock, gold, caves));
    }

    [Fact]
    public void RecordedNoKillClearingMustRetreatAfterThreePotionsRatherThanSpendingSixteen()
    {
        var scene = Scene(); var player = scene.Players[0];
        player.Experience = 3179764; player.Life = 10048; player.LifeMaximum = 14464;
        var budget = new NativeCavesCombatBudget(scene, 15);
        Assert.False(budget.Exhausted(scene, 14));
        Assert.False(budget.Exhausted(scene, 13));
        Assert.True(budget.Exhausted(scene, 12));
        // Observations, target changes and a transient retry do not refund expenditure.
        Assert.True(budget.Exhausted(scene, 12));
        player.Experience += 1873;
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 151654417, LevelId = 11 });
        Assert.False(budget.Exhausted(scene, 12));
        Assert.Equal(0, budget.Spent);
        Assert.False(budget.Exhausted(scene, 11));
    }

    [Fact]
    public void PickingUpMorePotionsDoesNotRefundTheNoKillBudget()
    {
        var scene = Scene();
        var budget = new NativeCavesCombatBudget(scene, 8);
        Assert.False(budget.Exhausted(scene, 7));
        Assert.False(budget.Exhausted(scene, 8));
        Assert.False(budget.Exhausted(scene, 7));
        Assert.True(budget.Exhausted(scene, 6));
    }

    [Fact]
    public void RetryingTravelAndChangingFloorsCannotResetPotionExpenditureWithoutAKillOrRestock()
    {
        var recovery = new NativeCavesCombatRecovery();
        var scene = Scene(); var player = scene.Players[0];
        Assert.False(recovery.ClearingBudget(scene, player, 16).Exhausted(scene, 15));
        Assert.False(recovery.ClearingBudget(scene, player, 15).Exhausted(scene, 14));
        player.LevelId = 10;
        Assert.False(recovery.ClearingBudget(scene, player, 14).Exhausted(scene, 14));
        player.LevelId = 11;
        Assert.True(recovery.ClearingBudget(scene, player, 14).Exhausted(scene, 13));
        recovery.Restocked();
        Assert.False(recovery.ClearingBudget(scene, player, 16).Exhausted(scene, 15));
    }

    [Fact]
    public void ForeignFloorExperienceAndRepeatedCorpsesCannotPretendToClearThisPack()
    {
        var scene = Scene();
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 10, LevelId = 11 });
        var budget = new NativeCavesCombatBudget(scene, 8);
        Assert.False(budget.Exhausted(scene, 7));
        scene.Players[0].Experience += 1873;
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 11, LevelId = 12 });
        Assert.False(budget.Exhausted(scene, 6));
        Assert.True(budget.Exhausted(scene, 5));
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 12, LevelId = 11 });
        Assert.False(budget.Exhausted(scene, 5));
        Assert.False(budget.Exhausted(scene, 4));
        Assert.Equal(1, budget.Spent);
    }

    [Fact]
    public void PackGuardPullsBackToAnObservedFreeCellBeforeTheRecordedCulDeSac()
    {
        var scene = Scene(); var player = scene.Players[0]; var guard = new NativeCavesTravelGuard();
        player.PositionX = 10; player.PositionY = 5;
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 7;
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 9;
        scene.Monsters.Add(Enumerable.Range(0, 10).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = 11, NativeMonsterType = 83, MonsterId = 85,
            NativeAi = "Gargoyle", Alive = true, PositionX = 9 + index % 3, PositionY = 12 + index / 3,
        }));
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 5), guard.Retreat);
        scene.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { TriggerX = 10, TriggerY = 5 });
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 7), guard.Retreat);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 100, LevelId = 11, Alive = true, PositionX = 10, PositionY = 7 });
        Assert.True(guard.Observe(scene, player));
        Assert.Null(guard.Retreat);
    }

    [Fact]
    public void ShallowDescentWithdrawsBeforeTheRangedCrossfireAroundTheCorner()
    {
        var scene = Scene(); var player = scene.Players[0]; var guard = new NativeCavesTravelGuard(protectShallow: true);
        player.LevelId = scene.LevelGeometry[0].LevelId = 7;
        (player.PositionX, player.PositionY) = (10, 5);
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 9;
        for (var index = 0; index < 6; index++) {
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(100 + index), LevelId = 7, Alive = true,
                NativeAi = "GoatRanged", PositionX = 9 + index % 3, PositionY = 14 + index / 3 });
        }
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 5), guard.Retreat);
        Assert.Null(NativeCavesExitDefense.Target(scene, player, true)); // Still has room to leave.
        scene.Monsters.RemoveAt(5); scene.Monsters.RemoveAt(4);
        Assert.False(guard.Observe(scene, player)); // Do not pull back from every shallow encounter.
    }

    [Fact]
    public async Task RecordedShrineRetreatTakesTheReachedPortalWithoutSpendingAnotherSwing()
    {
        var scene = Scene(7); scene.Tick = 20319;
        var player = scene.Players[0];
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (55, 55, 9261, 11648);
        scene.LevelGeometry[0].Width = scene.LevelGeometry[0].Height = 112;
        var portal = new PortalSnapshot { PortalId = 536870912, SourceLevelId = 7, SourcePositionX = 55, SourcePositionY = 55,
            DestinationPositionX = 57, DestinationPositionY = 40, OwnerEntityId = player.EntityId, Bidirectional = true, RemainingTicks = 1 };
        scene.Portals.Add(portal);
        var adjacent = new MonsterSnapshot { EntityId = 151392325, NativeMonsterType = 41, LevelId = 7, Alive = true,
            PositionX = 55, PositionY = 54, HitPoints = 18 };
        var drifting = new MonsterSnapshot { EntityId = 151392328, NativeMonsterType = 41, LevelId = 7, Alive = true,
            PositionX = 57, PositionY = 57, Moving = true, FuturePositionX = 56, FuturePositionY = 57, HitPoints = 12 };
        scene.Monsters.Add([adjacent, drifting]);
        Assert.True(NativeTownPortalRetreat.CanEnterAdjacentPortal(scene, portal));
        Assert.False(NativeCavesExitDefense.RemainsAdjacent(player, drifting));
        var approaching = new MonsterSnapshot { EntityId = 151392326, NativeMonsterType = 41, LevelId = 7, Alive = true,
            PositionX = 54, PositionY = 57, Moving = true, FuturePositionX = 55, FuturePositionY = 56, HitPoints = 23 };
        Assert.True(NativeMeleePursuit.IsAttackInRange(player, approaching));
        // The old attack uses the now-out-of-range reservation, even while the monster's old tile is adjacent.
        (approaching.PositionX, approaching.PositionY, approaching.FuturePositionY) = (55, 56, 57);
        Assert.False(NativeMeleePursuit.IsAttackInRange(player, approaching));
        await NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask,
            (_, _) => throw new InvalidOperationException("The open exit must be taken before another melee."),
            canWalk: snapshot => NativeTownPortalRetreat.CanEnterAdjacentPortal(snapshot, portal));
        string? destination = null;
        await NativeTownPortalRetreat.RequestEntryAsync(scene, portal,
            (_, _, _) => throw new InvalidOperationException("The Warrior has already walked onto the exact endpoint."),
            key => { destination = key; return Task.CompletedTask; });
        Assert.Equal($"portal:{portal.PortalId}", destination);
    }

    [Fact]
    public void ShallowWithdrawalRevalidatesTheRecordedClearedPointAtTheActualClickBoundary()
    {
        var scene = Scene(7);
        var player = scene.Players[0];
        var geometry = scene.LevelGeometry[0];
        geometry.Width = geometry.Height = 112;
        var guard = new NativeCavesTravelGuard(protectShallow: true);
        (player.PositionX, player.PositionY) = (55, 54);
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 51;
        scene.Monsters.Add(Enumerable.Range(0, 5).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 100, LevelId = 7, Alive = true, PositionX = 53 + index, PositionY = 47,
        }));
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((55, 54), guard.RetreatFrom(scene, player));

        // At 21078 the long walk had already reached (53,50), so following the old pull-back turns
        // into the approaching pack. Use the current stop tile rather than asking for that detour.
        scene.Tick = 21078;
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (53, 50, 8098, 11648);
        scene.Monsters.Clear();
        foreach (var (id, x, y) in new[] { (151392325U, 49, 54), (151392326U, 50, 55), (151392327U, 49, 52),
            (151392328U, 50, 50), (151392329U, 51, 52), (151392377U, 52, 47) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = id, LevelId = 7, Alive = true, PositionX = x, PositionY = y });
        Assert.Equal((55, 54), guard.Retreat);
        Assert.Null(guard.RetreatFrom(scene, player));
        Assert.Equal((53, 50), NativePackWithdrawal.VisiblePoint(guard.RetreatFrom(scene, player), (53, 50), _ => true));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void ExhaustedShallowDescentChoosesEmergencyCancellationBeforeThePackGuard(int nearby)
    {
        var scene = Scene(); var player = scene.Players[0];
        player.LevelId = scene.LevelGeometry[0].LevelId = 7;
        (player.PositionX, player.PositionY) = (10, 9);
        player.Life = 5999; player.LifeMaximum = 10000;
        player.NativeWalkPathPending = true;
        for (var index = 0; index < nearby; index++)
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(100 + index), LevelId = 7, Alive = true,
                PositionX = 10, PositionY = 10 + index });

        var guard = new NativeCavesTravelGuard(protectShallow: true);
        Assert.Equal(NativeJourneySafety.TravelPause.Emergency,
            NativeJourneySafety.ObserveTravel(scene, guard, () => throw new InvalidOperationException("Emergency must win.")));
        Assert.Null(guard.Encounter);

        player.Life = 6000;
        Assert.Equal(nearby == 5 ? NativeJourneySafety.TravelPause.Pack : NativeJourneySafety.TravelPause.None,
            NativeJourneySafety.ObserveTravel(scene, guard, () => NativeJourneySafety.Decision.Continue));
    }

    [Fact]
    public void AConvergingPackMustBeFoughtBeforeTakingTheNextObjectApproachStep()
    {
        var scene = Scene(); var player = scene.Players[0];
        player.LevelId = scene.LevelGeometry[0].LevelId = 4;
        (player.PositionX, player.PositionY) = (10, 10);
        player.Life = 5902; player.LifeMaximum = 7808;
        scene.Monsters.Add(new[] {
            new MonsterSnapshot { EntityId = 200, LevelId = 4, Alive = true, PositionX = 10, PositionY = 11, HitPoints = 8 },
            new MonsterSnapshot { EntityId = 201, LevelId = 4, Alive = true, PositionX = 12, PositionY = 12, HitPoints = 22 },
            new MonsterSnapshot { EntityId = 202, LevelId = 4, Alive = true, PositionX = 13, PositionY = 10, HitPoints = 24 },
        });
        Assert.True(NativeCavesExitDefense.FightBeforeShallowApproach(scene, player, [(11, 10)]));
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 203, LevelId = 4, Alive = true, PositionX = 12, PositionY = 9 });
        Assert.True(NativeCavesExitDefense.FightBeforeShallowApproach(scene, player, [(11, 10)]));
        Assert.False(NativeCavesExitDefense.FightBeforeShallowApproach(scene, player, [(10, 9)]));

        // The first step still has a pursuer, but the sheltered path leaves the pack within three steps.
        Assert.False(NativeCavesExitDefense.FightBeforeShallowApproach(scene, player, [(11, 10), (11, 9), (11, 8)], preferCover: true));
    }

    [Fact]
    public void SuppliedShrineApproachFightsAtItsFootholdWithoutRegrouping()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 5, Life = 9359, LifeMaximum = 11776,
            PositionX = 47, PositionY = 56 };
        var scene = new Snapshot { Tick = 5253, Players = { player } };
        scene.Monsters.Add(new[] {
            new MonsterSnapshot { EntityId = 151261212, LevelId = 5, Alive = true, PositionX = 48, PositionY = 57, HitPoints = 12 },
            new MonsterSnapshot { EntityId = 151261221, LevelId = 5, Alive = true, PositionX = 46, PositionY = 56, HitPoints = 15 },
            new MonsterSnapshot { EntityId = 151261222, LevelId = 5, Alive = true, PositionX = 47, PositionY = 57, HitPoints = 14 },
            new MonsterSnapshot { EntityId = 151261260, LevelId = 5, Alive = true, PositionX = 48, PositionY = 56, HitPoints = 40 },
        });
        player.Inventory.Add(Enumerable.Range(1, 16).Select(seed => new ItemSnapshot { ItemSeed = (uint)seed,
            State = new ItemStateSnapshot { ItemActionKind = ItemActionKind.RestorePartialLife } }));
        var safety = new NativeJourneySafety();
        using var objective = safety.ProtectShallowReserve();
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, warriorJourney: true));
        Assert.True(NativeCavesExitDefense.FightBeforeShallowApproach(scene, player, [(47, 55)]));
        Assert.Equal(151261212U, NativeCavesExitDefense.Target(scene, player, true, fleeing: false));
    }

    [Fact]
    public void GuardDoesNotInventClearedGroundOrUseAnotherFloorsHistory()
    {
        var scene = Scene(); var player = scene.Players[0]; var guard = new NativeCavesTravelGuard();
        player.PositionX = player.PositionY = 5;
        Assert.False(guard.Observe(scene, player));
        player.LevelId = scene.LevelGeometry[0].LevelId = 12;
        player.PositionY = 7;
        scene.Monsters.Add(Enumerable.Range(0, 3).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = 12, Alive = true, PositionX = 6 + index, PositionY = 9,
        }));
        Assert.True(guard.Observe(scene, player));
        Assert.Null(guard.Retreat);
    }

    [Fact]
    public void GuardRetainsTheLastClearCellAcrossTwoEnemyObservationsBeforeThePackAppears()
    {
        // Recorded route: two enemies appeared between the last clear tile and the
        // third attacker. A four-cell history window lost every safe retreat tile.
        var scene = Scene(); var player = scene.Players[0]; var guard = new NativeCavesTravelGuard();
        player.PositionX = 10; player.PositionY = 1;
        Assert.False(guard.Observe(scene, player));
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 11, Alive = true, PositionX = 14, PositionY = 7 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 11, Alive = true, PositionX = 13, PositionY = 7 });
        player.PositionY = 5;
        Assert.False(guard.Observe(scene, player));
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 12, LevelId = 11, Alive = true, PositionX = 11, PositionY = 10 });
        player.PositionY = 7;
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 1), guard.Retreat);
        Assert.Equal(11U, guard.ThreatEntityId);
    }

    [Fact]
    public void GuardIgnoresAPackBehindTheNativeVisionWall()
    {
        var scene = Scene(); var player = scene.Players[0]; var guard = new NativeCavesTravelGuard();
        player.PositionX = 10; player.PositionY = 5;
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 9;
        scene.LevelGeometry[0].NativeVisionBlockedCells.Add(Enumerable.Range(0, 30).Select(x => 10 * 30 + x));
        scene.Monsters.Add(Enumerable.Range(0, 3).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = 11, Alive = true, PositionX = 9 + index, PositionY = 12,
        }));
        Assert.False(guard.Observe(scene, player));
        Assert.Null(guard.Retreat);
    }

    [Fact]
    public async Task RestockUsesVisitedCavesWarpAndReturnsToTheBlockedFloorWithABoundedCumulativeBudget()
    {
        var recovery = new NativeCavesCombatRecovery();
        var actions = new List<string>();
        Task Travel(uint level, bool flee) { actions.Add($"{level}/{flee}"); return Task.CompletedTask; }
        Task Restock() { actions.Add("restock"); return Task.CompletedTask; }
        await recovery.RestockAsync(11, Travel, Restock);
        Assert.Equal(new[] { "10/True", "9/True", "0/True", "restock", "9/False", "10/False", "11/False" }, actions);
        actions.Clear();
        await recovery.RestockAsync(11, Travel, Restock);
        var count = actions.Count;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => recovery.RestockAsync(11, Travel, Restock));
        Assert.Contains("two retreat/restock", error.Message);
        Assert.Equal(count, actions.Count);
    }

    [Fact]
    public async Task FailedDisengagementDoesNotPretendToRestockOrWalkDeeper()
    {
        var recovery = new NativeCavesCombatRecovery();
        var restocked = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => recovery.RestockAsync(11,
            (_, _) => throw new InvalidOperationException("blocked retreat"),
            () => { restocked = true; return Task.CompletedTask; }));
        Assert.False(restocked);
    }

    [Theory]
    [InlineData(13U)] [InlineData(14U)] [InlineData(15U)] [InlineData(16U)]
    public void HellPackGuardAndPotionBudgetUseTheSameBounds(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0];
        var guard = new NativeCavesTravelGuard();
        player.PositionX = 10; player.PositionY = 5;
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 9;
        scene.Monsters.Add(Enumerable.Range(0, 3).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = level, Alive = true,
            NativeAi = "Counselor", PositionX = 9 + index, PositionY = 12,
        }));
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 5), guard.Retreat);
        var recovery = new NativeCavesCombatRecovery();
        var budget = recovery.ClearingBudget(scene, player, 16);
        Assert.False(budget.Exhausted(scene, 15));
        Assert.False(budget.Exhausted(scene, 14));
        Assert.True(recovery.ClearingBudget(scene, player, 14).Exhausted(scene, 13));
    }

    [Theory]
    [InlineData(13U)] [InlineData(14U)] [InlineData(15U)] [InlineData(16U)]
    public async Task HellResupplyUsesTheVisitedL13WarpAndReturnsToTheSameFloor(uint level)
    {
        var recovery = new NativeCavesCombatRecovery(); var actions = new List<string>();
        await recovery.RestockAsync(level,
            (destination, flee) => { actions.Add($"{destination}/{flee}"); return Task.CompletedTask; },
            () => { actions.Add("restock"); return Task.CompletedTask; });
        var expected = Enumerable.Range(13, (int)level - 13).Reverse().Select(up => $"{up}/True")
            .Concat(new[] { "0/True", "restock", "13/False" })
            .Concat(Enumerable.Range(14, Math.Max(0, (int)level - 13)).Select(down => $"{down}/False"));
        Assert.Equal(expected, actions);
    }

    [Theory]
    [InlineData(0U)] [InlineData(4U)] [InlineData(5U)] [InlineData(8U)] [InlineData(17U)]
    public void DeepTacticsDoNotChangeTownEarlierFloorsOrHellfire(uint level)
        => Assert.False(NativeCavesCombatRecovery.SupportsLevel(level));

    [Fact]
    public void LandedDamageCountsAsProgressButRegenerationCannotRefundPotions()
    {
        var scene = Scene();
        var target = new MonsterSnapshot { EntityId = 10, LevelId = 11, Alive = true, HitPointsQ6 = 6400 };
        scene.Monsters.Add(target);
        var budget = new NativeCavesCombatBudget(scene, 16);
        Assert.False(budget.Exhausted(scene, 15));
        Assert.False(budget.Exhausted(scene, 14));
        target.HitPointsQ6 = 4000;
        Assert.False(budget.Exhausted(scene, 13));
        Assert.Equal(0, budget.Spent);
        target.HitPointsQ6 = 6400;
        Assert.False(budget.Exhausted(scene, 12));
        target.HitPointsQ6 = 4000;
        Assert.False(budget.Exhausted(scene, 11));
        Assert.True(budget.Exhausted(scene, 10));
        target.HitPointsQ6 = 3999;
        Assert.False(budget.Exhausted(scene, 9));
    }

    [Fact]
    public void NewAndForeignMonstersDoNotPretendTheObservedPackIsTakingDamage()
    {
        var scene = Scene();
        var foreign = new MonsterSnapshot { EntityId = 10, LevelId = 12, Alive = true, HitPointsQ6 = 6400 };
        scene.Monsters.Add(foreign);
        var budget = new NativeCavesCombatBudget(scene, 16);
        Assert.False(budget.Exhausted(scene, 15));
        Assert.False(budget.Exhausted(scene, 14));
        foreign.HitPointsQ6 = 4000;
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 11, Alive = true, HitPointsQ6 = 1000 });
        Assert.True(budget.Exhausted(scene, 13));
    }

    [Fact]
    public async Task TownTripsOnlyResetTheirLimitForANewHealthLowWhichSurvivesRestocking()
    {
        var scene = Scene(); var player = scene.Players[0];
        var target = new MonsterSnapshot { EntityId = 10, LevelId = 11, Alive = true, HitPointsQ6 = 6400 };
        scene.Monsters.Add(target);
        var recovery = new NativeCavesCombatRecovery();
        var budget = recovery.ClearingBudget(scene, player, 16);
        Task Trip() => recovery.RestockAsync(11, (_, _) => Task.CompletedTask, () => Task.CompletedTask);
        await Trip(); await Trip();
        target.HitPointsQ6 = 4000;
        Assert.False(budget.Exhausted(scene, 15));
        await Trip();
        target.HitPointsQ6 = 6400;
        Assert.False(budget.Exhausted(scene, 14));
        target.HitPointsQ6 = 4000;
        Assert.False(budget.Exhausted(scene, 13));
        await Trip();
        await Assert.ThrowsAsync<InvalidOperationException>(Trip);
    }

    [Fact]
    public void GuardStopsAtTheVisiblePackBeforeItEntersTheOldSixTileBoundary()
    {
        var scene = Scene(10); var player = scene.Players[0]; player.LightRadius = 10;
        player.PositionX = 10; player.PositionY = 2;
        var guard = new NativeCavesTravelGuard();
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 3;
        scene.Monsters.Add(Enumerable.Range(0, 8).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = 10, NativeMonsterType = 85,
            Alive = true, PositionX = 9 + index % 3, PositionY = 10 + index / 3,
        }));
        Assert.True(guard.Observe(scene, player));
        Assert.Equal((10, 2), guard.Retreat);
        Assert.NotNull(guard.ThreatEntityId);
    }

    [Theory]
    [InlineData(10U)] [InlineData(14U)]
    public void BlockedRetreatFightsAReachableAdjacentAttackerWithoutChasingOrRemovingItsBudget(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0]; player.PositionX = player.PositionY = 10;
        player.Life = 12480; player.LifeMaximum = 13952;
        scene.Monsters.Add(Enumerable.Range(0, 8).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 10, LevelId = level, NativeMonsterType = 85,
            Alive = true, HitPointsQ6 = (64 + index) * 64, PositionX = 9 + index % 3, PositionY = 9 + index / 3,
        }));
        scene.Monsters.RemoveAt(4); // The centre is occupied by the player.
        Assert.Null(NativeCavesExitDefense.Target(scene, player, routeBlocked: false));
        Assert.Equal(10U, NativeCavesExitDefense.Target(scene, player, routeBlocked: true));
        var budget = new NativeCavesCombatBudget(scene, 8);
        Assert.False(budget.Exhausted(scene, 7));
        Assert.False(budget.Exhausted(scene, 6));
        Assert.True(budget.Exhausted(scene, 5));
        scene.Monsters.Clear();
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 100, LevelId = level, Alive = true, PositionX = 16, PositionY = 10 });
        Assert.Null(NativeCavesExitDefense.Target(scene, player, routeBlocked: true));
    }

    [Fact]
    public async Task FailedThirtyGoldRestockStaysInTownInsteadOfReenteringL13WithoutPotions()
    {
        var actions = new List<string>();
        var recovery = new NativeCavesCombatRecovery();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => recovery.RestockAsync(13,
            (level, _) => { actions.Add($"L{level}"); return Task.CompletedTask; },
            () => { NativeCavesHealingStock.RequireDepartureSupply(0, 30); return Task.CompletedTask; }));
        Assert.Equal(new[] { "L0" }, actions);
        Assert.Contains("potions=0, Gold=30", failure.Message);
        NativeCavesHealingStock.RequireDepartureSupply(3, 0);
    }

    [Fact]
    public async Task PursuitCannotSpendElevenPotionsBetweenObservationsOfTheSharedFloorBudget()
    {
        var scene = Scene(13); var player = scene.Players[0]; player.LifeMaximum = 15488;
        player.CombatMode = PlayerCombatMode.WalkNorthwards;
        var recovery = new NativeCavesCombatRecovery();
        var budget = recovery.ClearingBudget(scene, player, 16);
        var supply = 16; var completedMoves = 0;
        async Task Move()
        {
            player.Life = 7000;
            var state = new AcceptanceCommandBoundary.Observation(scene, null, 0, 0);
            await NativeDeepCombatWait.WaitAsync(() => state, () => { scene.Tick++; return Task.CompletedTask; },
                () => { supply--; player.Life = player.LifeMaximum; return Task.CompletedTask; },
                actor => NativeRouteHealingPolicy.ThresholdReached(actor, false), _ => false, "ranged pursuit", reached: _ => true,
                afterHealing: () => {
                    if (budget.Exhausted(scene, supply)) throw new InvalidOperationException("three potions without a hit during pursuit");
                });
            completedMoves++;
        }
        await Move(); await Move();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(Move);
        Assert.Contains("three potions", error.Message);
        Assert.Equal(2, completedMoves);
        Assert.Equal(13, supply);
        Assert.Equal(3, budget.Spent);
    }

    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public async Task RecordedStationaryPackDoesNotFollowSoTheBotRevealsAndFightsItsEdge(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0];
        scene.LevelGeometry[0].Width = scene.LevelGeometry[0].Height = 112;
        scene.LevelGeometry[0].NativeVisionBlockedCells.Add(0);
        player.PositionX = 60; player.PositionY = 39; player.LightRadius = 10;
        player.Life = 14798; player.LifeMaximum = 15488;
        var guard = new NativeCavesTravelGuard();
        Assert.False(guard.Observe(scene, player));
        player.PositionY = 44;
        scene.Monsters.Add(Enumerable.Range(0, 6).Select(index => new MonsterSnapshot {
            EntityId = (uint)index + 151523357, LevelId = level, NativeMonsterType = 37,
            Alive = true, PositionX = 59 + index % 3, PositionY = 51 + index / 3, HitPointsQ6 = 35 * 64,
        }));
        Assert.True(guard.Observe(scene, player));
        var encounter = Assert.IsType<NativeCavesPackEncounter>(guard.Encounter);
        Assert.Equal((60, 39), encounter.Cleared);
        player.PositionY = 39;
        Assert.False(guard.Observe(scene, player)); // The pack is outside native sight at the cleared point.
        Assert.Same(encounter, guard.Encounter);
        Assert.False(encounter.Following(scene));
        var budget = new NativeCavesCombatBudget(scene, 16);
        var frames = 0; var approaches = 0; uint? attacked = null;
        await encounter.EngageAsync(() => scene, () => {
            var tick = scene.Tick;
            while (!encounter.FollowerWaitComplete(scene, tick, frames / 200.0)) {
                Assert.False(encounter.Following(scene));
                scene.Tick++; frames++;
            }
            return Task.CompletedTask;
        }, contact => {
            Assert.Equal((60, 44), contact); // Last observed contact, never the unseen pack's new position.
            approaches++;
            player.PositionY++;
            scene.Tick += 8;
            return Task.FromResult(true);
        }, target => {
            attacked = target;
            scene.Monsters.Single(monster => monster.EntityId == target).HitPointsQ6--;
            return Task.CompletedTask;
        }, () => 16, budget);
        Assert.Equal(40, frames);
        Assert.InRange(approaches, 1, 5);
        Assert.NotNull(attacked);
        Assert.Equal(0, budget.UnproductivePullbacks);
    }

    [Fact]
    public async Task FollowingPackIsFoughtFromClearedGroundWithoutAnotherApproach()
    {
        var scene = PackScene(); var encounter = PackEncounter();
        var fights = 0;
        await encounter.EngageAsync(() => scene, () => {
            Assert.False(encounter.Following(scene));
            scene.Monsters[0].PositionY = 6;
            Assert.True(encounter.Following(scene));
            return Task.CompletedTask;
        }, _ => throw new InvalidOperationException("A follower needs no advance"), target => {
            fights++;
            scene.Monsters.Single(monster => monster.EntityId == target).HitPointsQ6--;
            return Task.CompletedTask;
        }, () => 16, new(scene, 16));
        Assert.Equal(1, fights);
        Assert.Equal(5, scene.Players[0].PositionY);
    }

    [Fact]
    public async Task RepeatedHealthyPullbacksCountAgainstTheFloorBudgetDespiteRestockAndChangedVisibility()
    {
        var scene = PackScene(); var encounter = PackEncounter(); var recovery = new NativeCavesCombatRecovery();
        var budget = recovery.ClearingBudget(scene, scene.Players[0], 16);
        var attempts = 0;
        Task FollowUp() => encounter.EngageAsync(() => scene, () => Task.CompletedTask,
            _ => Task.FromResult(false), _ => { attempts++; return Task.CompletedTask; }, () => 16,
            recovery.ClearingBudget(scene, scene.Players[0], 16));
        await FollowUp();
        Assert.Equal(1, budget.UnproductivePullbacks);
        recovery.Restocked(16);
        scene.Monsters[0].SneakHidden = true;
        await FollowUp();
        Assert.Equal(2, budget.UnproductivePullbacks);
        scene.Monsters[0].SneakHidden = false;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(FollowUp);
        Assert.Contains("Native L11 pack made no progress after 3 pull-backs to cleared (10,5)", error.Message);
        Assert.Equal(2, attempts);
        Assert.Equal(0, budget.Spent); // Full life and sixteen potions never made the old guard count these cycles.
    }

    [Fact]
    public async Task DamageAndKillsResetPullbackFailuresButRegenerationAndTargetChangesDoNot()
    {
        var scene = PackScene(); var encounter = PackEncounter(); var budget = new NativeCavesCombatBudget(scene, 16);
        Task FollowUp(Action? hit = null) => encounter.EngageAsync(() => scene, () => Task.CompletedTask,
            _ => Task.FromResult(false), _ => { hit?.Invoke(); return Task.CompletedTask; }, () => 16, budget);
        await FollowUp(); await FollowUp();
        await FollowUp(() => scene.Monsters[0].HitPointsQ6--);
        Assert.Equal(0, budget.UnproductivePullbacks);
        scene.Monsters[0].HitPointsQ6++;
        await FollowUp(); await FollowUp();
        Assert.Equal(2, budget.UnproductivePullbacks);
        await FollowUp(() => {
            scene.Monsters[0].Alive = false;
            scene.Corpses.Add(new CorpseSnapshot { EntityId = 10, LevelId = 11 });
        });
        Assert.Equal(0, budget.UnproductivePullbacks);
    }

    [Fact]
    public async Task UnseenPackReapproachIsBoundedEvenIfMovementMakesNoProgress()
    {
        var scene = PackScene(); scene.Monsters[0].SneakHidden = true;
        var moves = 0; var budget = new NativeCavesCombatBudget(scene, 16);
        await PackEncounter().EngageAsync(() => scene, () => Task.CompletedTask,
            _ => { moves++; return Task.FromResult(true); }, _ => throw new InvalidOperationException("Hidden pack cannot be attacked"), () => 16, budget);
        Assert.Equal(8, moves);
        Assert.Equal(1, budget.UnproductivePullbacks);
    }

    [Fact]
    public void FollowerWaitHasATickLimitAndAWallBackstopForAStalledSnapshot()
    {
        var scene = PackScene(); var encounter = PackEncounter();
        Assert.False(encounter.FollowerWaitComplete(scene, scene.Tick, 0));
        Assert.True(encounter.FollowerWaitComplete(scene, scene.Tick, 2));
        var tick = scene.Tick;
        scene.Tick += 40;
        Assert.True(encounter.FollowerWaitComplete(scene, tick, 0.2));
    }

    private static Snapshot PackScene()
    {
        var scene = Scene(); var player = scene.Players[0];
        player.PositionX = 10; player.PositionY = 5; player.LightRadius = 10;
        player.Life = player.LifeMaximum = 15488;
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 11, Alive = true,
            PositionX = 10, PositionY = 11, HitPointsQ6 = 6400 });
        return scene;
    }

    private static NativeCavesPackEncounter PackEncounter() => new(11, [10], (10, 9), (10, 5));

    private static Snapshot Scene(uint level = 11)
    {
        var scene = new Snapshot { Tick = 1 };
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, Life = 14464 });
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = level, Width = 30, Height = 30 });
        return scene;
    }
}
