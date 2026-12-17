using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeJourneySafetyTests
{
    [Theory]
    [InlineData("receipt=9/100/Rejected/NotAllowed", CommandStatus.Accepted, CommandRejectReason.Unspecified, true)]
    [InlineData("Server-controlled approach and interaction failed for towner:1.", CommandStatus.Rejected, CommandRejectReason.NotAllowed, true)]
    [InlineData("Server-controlled approach and interaction failed for towner:1.", CommandStatus.Rejected, CommandRejectReason.InvalidTarget, false)]
    [InlineData("Server-controlled approach and interaction failed for towner:1.", CommandStatus.Accepted, CommandRejectReason.Unspecified, false)]
    public void OnlyARefusedTownTalkIsRepeated(string message, CommandStatus status, CommandRejectReason reason, bool refused)
        => Assert.Equal(refused, NativeJourneySafety.TownTalkRefused(new InvalidOperationException(message),
            new CommandResult { Status = status, RejectReason = reason }));

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(3)] [InlineData(4)]
    public void RecordedL12ArrivalRestocksBeforeEnteringHellAtFullLifeWithAnInsufficientEscapeReserve(int supply)
    {
        var snapshot = Scene(12, supply);
        var safety = new NativeJourneySafety();
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(snapshot, false, false));
        Assert.Equal(NativeJourneySafety.Decision.Restock, safety.Observe(snapshot, false, false, destination: 13));
    }

    [Theory]
    [InlineData(12, 13)] [InlineData(13, 14)] [InlineData(16, 0)]
    public void FivePotionsAtFullLifeDoNotStartAnUnnecessaryTownTrip(uint level, uint destination)
    {
        Assert.Equal(NativeJourneySafety.Decision.Continue, new NativeJourneySafety().Observe(Scene(level, 5), false, false, destination: destination));
    }

    [Theory]
    [InlineData(15488, 0)]
    [InlineData(11000, 0)]
    [InlineData(9000, 2)]
    public void ShallowReservedPotionsDoNotForceAHealthyTownTrip(int life, int expected)
    {
        var snapshot = Scene(8, 6); snapshot.Players[0].Life = life;
        Assert.Equal((NativeJourneySafety.Decision)expected, new NativeJourneySafety().Observe(snapshot, false, false, reserve: 6));
    }

    [Theory]
    [InlineData(1U, 6)] [InlineData(4U, 6)] [InlineData(5U, 6)] [InlineData(8U, 6)]
    [InlineData(9U, 2)] [InlineData(12U, 2)] [InlineData(13U, 4)] [InlineData(16U, 4)]
    public void ExplicitCombatReservesRequestRecoveryAndAllowHealingDuringEscape(uint level, int expected)
    {
        Assert.Equal(expected, NativeJourneySafety.WarriorReserve(level));
        var snapshot = Scene(level, expected); snapshot.Players[0].Life = 7000;
        Assert.Equal(NativeJourneySafety.Decision.Restock, new NativeJourneySafety().Observe(snapshot, false, false,
            reserve: NativeJourneySafety.WarriorReserve(level)));
        Assert.Equal(NativeJourneySafety.Decision.Heal, new NativeJourneySafety().Observe(snapshot, false, true,
            reserve: NativeJourneySafety.WarriorReserve(level)));
    }

    [Theory]
    [InlineData(4U, 6, 7808, 7808, false)]
    [InlineData(4U, 6, 4283, 7808, false)]
    [InlineData(7U, 6, 10853, 11648, true)]
    [InlineData(7U, 6, 3929, 11648, true)]
    public void SectionCombatKeepsEnoughPotionsToRegroupEvenWhenFightingAnAdjacentBlocker(
        uint level, int reserve, int life, int maximum, bool adjacentOnly)
    {
        var scene = Scene(level, reserve);
        var player = scene.Players.Single();
        player.Life = life;
        player.LifeMaximum = maximum;
        var safety = new NativeJourneySafety();
        var ordinaryHealing = life * 3 <= maximum * 2 ? NativeJourneySafety.Decision.Heal : NativeJourneySafety.Decision.Continue;
        Assert.Equal(ordinaryHealing, safety.Observe(scene, false, false, adjacentOnly: adjacentOnly, warriorJourney: true));
        using var objective = safety.ProtectShallowReserve();
        Assert.Equal(NativeJourneySafety.Decision.Restock,
            safety.Observe(scene, false, false, adjacentOnly: adjacentOnly, warriorJourney: true));
        Assert.Equal(ordinaryHealing, safety.Observe(scene, false, true, adjacentOnly: adjacentOnly, warriorJourney: true));
        Assert.Equal(reserve, NativeHealingBeltRefill.Supply(player));
    }

    [Theory]
    [InlineData(4U, 6, 4718, 7808)]
    [InlineData(7U, 6, 7115, 11648)]
    public async Task ASettlingSwingCannotDrinkThroughTheShallowSectionReserve(uint level, int reserve, int life, int maximum)
    {
        var scene = Scene(level, reserve + 1);
        var player = scene.Players.Single();
        player.Life = life;
        player.LifeMaximum = maximum;
        player.CombatMode = PlayerCombatMode.GotHit;
        var state = new AcceptanceCommandBoundary.Observation(scene, new() {
            ClientSequence = 560, AppliedTick = scene.Tick, Status = CommandStatus.Accepted,
        }, 560, 0);
        var safety = new NativeJourneySafety();
        using var objective = safety.ProtectShallowReserve();
        var decision = NativeJourneySafety.Decision.Continue;
        var healed = 0;
        var frames = 0;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeDeepCombatWait.WaitAsync(
            () => state, () => { frames++; scene.Tick++; return Task.CompletedTask; },
            () => { healed++; player.Inventory.RemoveAt(0); player.Life = maximum; return Task.CompletedTask; },
            _ => decision == NativeJourneySafety.Decision.Heal, _ => frames >= 3, "shallow swing", 560,
            onAdmitted: () => {
                if (decision == NativeJourneySafety.Decision.Restock) throw new InvalidOperationException("Regroup at Town");
            }, consult: _ => decision = safety.Observe(scene, false, false, adjacentOnly: true, warriorJourney: true)));

        Assert.Equal("Regroup at Town", error.Message);
        Assert.Equal(1, healed);
        Assert.Equal(reserve, NativeHealingBeltRefill.Supply(player));
    }

    [Fact]
    public void RecordedShrineDescentRegroupsFromTheCorridorBeforeThePackSurroundsThePortal()
    {
        // The third L7->L8 walk at 20937 had ten heals and three Familiars already in range.
        var scene = Scene(7, 10);
        scene.Tick = 20937;
        var player = scene.Players[0];
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (64, 55, 8640, 11648);
        player.LightRadius = 10;
        player.Inventory.Add(new ItemSnapshot { State = new() {
            SpellId = (int)NativeTownPortalRetreat.SpellId, SpellSourceKind = ItemSpellSourceKind.ConsumableItem,
        } });
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 7, Width = 112, Height = 112 });
        scene.Monsters.Clear();
        foreach (var (id, x, y, life) in new[] { (151392301U, 63, 56, 1056), (151392304U, 65, 57, 704), (151392338U, 64, 57, 640) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = id, LevelId = 7, Alive = true, NativeMonsterType = 41,
                NativeAi = "Bat", PositionX = x, PositionY = y, HitPointsQ6 = life });

        var safety = new NativeJourneySafety();
        using var objective = safety.ProtectShallowReserve();
        var guard = new NativeCavesTravelGuard(protectShallow: true);
        Assert.True(NativeTownPortalRetreat.Scrolls(player) > 0);
        Assert.Equal(10, NativeHealingBeltRefill.Supply(player));
        Assert.Equal(NativeJourneySafety.TravelPause.Restock, NativeJourneySafety.ObserveTravel(scene, guard,
            () => safety.Observe(scene, false, false, destination: 8, warriorJourney: true)));
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, true, destination: 8, warriorJourney: true));
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, destination: 6, warriorJourney: true));
        player.Life = player.LifeMaximum;
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, destination: 8, warriorJourney: true));
    }

    [Fact]
    public void AcidVolleyAtTheReservedTileLeavesTimeForATownEscape()
    {
        var scene = Scene(7, 9);
        var player = scene.Players.Single();
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (48, 52, 10063, 11648);
        player.CurrentAction = new() { Kind = PlayerActionKind.Move, DirectionX = 1 };
        scene.Projectiles.Add(new[] {
            new ProjectileSnapshot { LevelId = 7, PositionX = 49, PositionY = 52,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle },
            new ProjectileSnapshot { LevelId = 7, PositionX = 46, PositionY = 52, TargetX = 49, TargetY = 52,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.Acid },
        });
        var safety = new NativeJourneySafety();
        using var objective = safety.ProtectShallowReserve();

        Assert.Equal(NativeJourneySafety.Decision.Restock, safety.Observe(scene, false, false, warriorJourney: true));
        Assert.Equal(NativeJourneySafety.Decision.Heal, safety.Observe(scene, false, true, warriorJourney: true));
        scene.Projectiles[1].TargetY++;
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, warriorJourney: true));
    }

    [Fact]
    public void RecordedLastPotionWasGoneRatherThanSuppressedWhileEscaping()
    {
        var snapshot = Scene(13, 1); var player = snapshot.Players[0]; var safety = new NativeJourneySafety();
        snapshot.Tick = 23926; player.Life = 9654;
        Assert.Equal(NativeJourneySafety.Decision.Heal, safety.Observe(snapshot, false, escaping: true, reserve: 4));
        player.Inventory.Clear(); snapshot.Tick = 24002; player.Life = 15488;
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(snapshot, false, escaping: true));
        snapshot.Tick = 24238; player.Life = 9248;
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(snapshot, false, escaping: true));
        snapshot.Tick = 24555; player.Life = 0;
        var failure = Assert.Throws<InvalidOperationException>(() => safety.Observe(snapshot, false, true));
        Assert.Contains("the character died on L13 at tick 24555", failure.Message);
    }

    [Fact]
    public void TheSharedAttackInputFenceRejectsAnyLoopThatSwingsAgainWithoutConsultingSafety()
    {
        var safety = new NativeJourneySafety(); var snapshot = Scene(13, 16);
        safety.Observe(snapshot, false, false);
        safety.RequireAttackCheck();
        var failure = Assert.Throws<InvalidOperationException>(() => {
            for (var swing = 0; swing < 8; swing++) safety.RequireAttackCheck();
        });
        Assert.Contains("without consulting journey safety", failure.Message);
        // The same fence accepts arbitrary numbers of checked swings; it does not consume a gameplay budget.
        for (var swing = 0; swing < 64; swing++) {
            safety.Observe(snapshot, false, false); safety.RequireAttackCheck();
        }
    }

    [Fact]
    public async Task FocusedExitDefenseConsultsAndHealsBetweenEverySwingIncludingHitRecovery()
    {
        var snapshot = Scene(13, 2); var player = snapshot.Players[0];
        var target = snapshot.Monsters[0]; target.EntityId = 151785533; target.HitPointsQ6 = 10000;
        var safety = new NativeJourneySafety(); var swings = 0; var checks = 0; var heals = 0; var checkedSinceSwing = false;
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => snapshot, true, true, () => {
            checks++; checkedSinceSwing = true;
            if (safety.Observe(snapshot, false, escaping: true) == NativeJourneySafety.Decision.Heal) {
                Assert.Equal(PlayerCombatMode.GotHit, player.CombatMode);
                heals++; player.Inventory.RemoveAt(0); player.Life = player.LifeMaximum;
                safety.Observe(snapshot, false, true);
            }
            return Task.CompletedTask;
        }, (id, budget) => {
            Assert.True(checkedSinceSwing, "A focused swing bypassed the shared healing/reserve check");
            checkedSinceSwing = false; safety.RequireAttackCheck();
            Assert.Equal(target.EntityId, id); Assert.Equal(1, budget);
            swings++; player.Life -= 4000; snapshot.Tick += 80; player.CombatMode = PlayerCombatMode.GotHit;
            target.HitPointsQ6 -= 100;
            if (swings == 5) target.Alive = false;
            return Task.FromResult(1);
        }));
        Assert.Equal(5, swings); Assert.Equal(2, heals); Assert.Equal(swings + 1, checks);
    }

    [Fact]
    public async Task EveryActionWaitPollConsultsSafetyWhileWaitingForItsOwnReceipt()
    {
        var snapshot = Scene(13, 8);
        var state = new AcceptanceCommandBoundary.Observation(snapshot, new() { ClientSequence = 250,
            AppliedTick = 24002, Status = CommandStatus.Accepted }, 255, 1);
        snapshot.Tick = 24002; var frames = 0; var checks = 0;
        var safety = new NativeJourneySafety(); var decision = NativeJourneySafety.Decision.Continue; var heals = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            frames++; snapshot.Tick += 20;
            if (frames == 1) snapshot.Players[0].Life = 9000;
            if (frames == 3) state = state with { PendingCount = 0,
                Receipt = new() { ClientSequence = 255, AppliedTick = snapshot.Tick, Status = CommandStatus.Accepted } };
            return Task.CompletedTask;
        }, () => {
            Assert.Equal(3, frames); heals++; snapshot.Players[0].Life = 15488;
            return Task.CompletedTask;
        }, _ => decision == NativeJourneySafety.Decision.Heal, _ => frames > 6, "recorded exit swing", 255,
            consult: observed => { checks++; decision = safety.Observe(observed.Snapshot!, false, true); });
        Assert.Equal(255UL, receipt!.ClientSequence); Assert.Equal(1, heals); Assert.Equal(frames + 1, checks);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void EscapeCanSpendItsReservedInventoryItemsButANewFightCannot(bool escaping)
    {
        var scene = Scene(13, 2); scene.Players[0].Life = 9000;
        Assert.Equal(escaping ? NativeJourneySafety.Decision.Heal : NativeJourneySafety.Decision.Restock,
            new NativeJourneySafety().Observe(scene, false, escaping, reserve: 4));
    }

    [Theory]
    [InlineData(4, true)] [InlineData(5, false)]
    public void LazarussLairKeepsTheHellEscapeReserve(int supply, bool restock)
    {
        // qb8 Betrayer: the lair kept no reserve, so the Warrior drank every potion and died in melee pursuit.
        var decision = new NativeJourneySafety().Observe(Scene(2147483659U, supply), false, false);
        Assert.Equal(restock ? NativeJourneySafety.Decision.Restock : NativeJourneySafety.Decision.Continue, decision);
    }

    [Theory]
    [InlineData(5U, true, false, false, (int)NativeJourneySafety.QuestFightRecovery.ShallowRegroup)]
    [InlineData(8U, true, true, false, (int)NativeJourneySafety.QuestFightRecovery.None)]
    [InlineData(2U, false, false, false, (int)NativeJourneySafety.QuestFightRecovery.None)]
    [InlineData(13U, false, false, false, (int)NativeJourneySafety.QuestFightRecovery.None)]
    [InlineData(16U, false, false, true, (int)NativeJourneySafety.QuestFightRecovery.DeepRestock)]
    [InlineData(2147483659U, false, false, false, (int)NativeJourneySafety.QuestFightRecovery.TownPortal)]
    [InlineData(2147483651U, true, false, false, (int)NativeJourneySafety.QuestFightRecovery.None)]
    public void QuestFightsKeepTheirFloorsRestockPath(uint level, bool shallowQuest, bool escaping, bool deepRestock,
        int expected)
        => Assert.Equal((NativeJourneySafety.QuestFightRecovery)expected, NativeJourneySafety.ForQuestFight(level, shallowQuest, escaping, deepRestock));

    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 1)]
    public async Task ALairWalkRetreatRestocksAndReplaysOnlyAnUnfinishedWalk(bool circle, int expectedWalks)
    {
        // qb8: the lair's four-potion reserve ended a book walk unhandled; the circle phases on the retreating walk.
        var (walks, restocks, variable1, hero) = (0, 0, 3, (X: 30, Y: 40));
        var goal = circle ? (35, 46) : (26, 46);
        await NativeJourneySafety.FinishObjectiveAsync(
            () => NativeJourneySafety.LairWalkDone(hero, goal, circle, variable1) ? Task.CompletedTask : Walk(),
            () => true, _ => { restocks++; return Task.CompletedTask; }, 8);
        Assert.Equal((expectedWalks, 1), (walks, restocks));

        Task Walk()
        {
            if (++walks > 1) return Task.CompletedTask;
            if (circle) variable1 = 4;
            throw new NativeWarriorRetreatException("4 potions left");
        }
    }

    [Theory]
    [InlineData(26, 46, false, 3, true)]
    [InlineData(35, 36, true, 3, false)]
    [InlineData(35, 36, true, 4, true)]
    [InlineData(27, 29, false, 6, false)]
    public void LairWalksAreDoneOnTheirGoalOrAfterTheCirclePhases(int x, int y, bool circle, int variable1, bool done)
        => Assert.Equal(done, NativeJourneySafety.LairWalkDone((x, y), circle ? (35, 46) : (26, 46), circle, variable1));

    private static Snapshot Scene(uint level, int supply)
    {
        var scene = new Snapshot { Tick = 24002, Players = { new PlayerSnapshot { EntityId = 1, LevelId = level,
            PositionX = 20, PositionY = 67, Life = 15488, LifeMaximum = 15488, CombatMode = PlayerCombatMode.Stand } } };
        for (var i = 0; i < supply; i++) scene.Players[0].Inventory.Add(new ItemSnapshot { ItemSeed = (uint)(i + 1),
            State = new() { StableItemId = 2181, ItemActionKind = ItemActionKind.RestoreFullLife } });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151785533, NativeMonsterType = 94, Alive = true,
            LevelId = level, PositionX = 20, PositionY = 68, HitPointsQ6 = 83 * 64 });
        return scene;
    }
}
