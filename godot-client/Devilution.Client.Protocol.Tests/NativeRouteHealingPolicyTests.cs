using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeRouteHealingPolicyTests
{
    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void DeepDungeonHealingStartsBeforeTheRecordedSecondAttack(uint level)
    {
        // Recorded L10 return: the last belt heal was accepted at 19954, then the
        // next swing at 20061 delayed inventory healing until 20111 (25% life).
        var afterFirstSwing = Player(level, 10688);
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(afterFirstSwing, false));
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(Player(level, 10304), false));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void CavesThresholdIsThreeQuartersWithoutDrinkingAboveIt(uint level)
    {
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(Player(level, 10848), false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(level, 10849), false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(level, 14464), false));
    }

    [Fact]
    public void RecordedCommandLeadHasRoomBeforeDeathOnlyWhenHealingStartsEarlier()
    {
        const ulong deathTick = 20175;
        const ulong inventoryInputAndCommandTicks = 65;
        var observations = new[] { (Tick: 19998UL, Life: 10688), (Tick: 20020UL, Life: 10304),
            (Tick: 20111UL, Life: 3648) };
        var first = observations.First(row => NativeRouteHealingPolicy.ThresholdReached(Player(10, row.Life), false));
        Assert.Equal(19998UL, first.Tick);
        Assert.True(first.Tick + inventoryInputAndCommandTicks < deathTick);
        Assert.True(20111UL + inventoryInputAndCommandTicks > deathTick);
    }

    [Fact]
    public void SarcophagusPackRequiresHealingBeforeTheNextRecordedSwing()
    {
        var player = new PlayerSnapshot { LevelId = 4, PositionX = 35, PositionY = 75, Life = 5406, LifeMaximum = 7808 };
        var scene = new Snapshot { Tick = 29416, Players = { player } };
        scene.Monsters.Add(new[] {
            new MonsterSnapshot { EntityId = 151195705, LevelId = 4, Alive = true, PositionX = 36, PositionY = 75,
                Animation = new MonsterAnimationSnapshot { Graphic = MonsterGraphic.Attack, Frame = 8, FrameCount = 12, TicksPerFrame = 1 } },
            new MonsterSnapshot { EntityId = 151195708, LevelId = 4, Alive = true, PositionX = 36, PositionY = 76 },
            new MonsterSnapshot { EntityId = 151195751, LevelId = 4, Alive = true, PositionX = 35, PositionY = 76 },
        });
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false));
        Assert.True(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
        player.Life = 5911; // The prior hit was still above 75%.
        Assert.False(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
        player.Life = 5406;
        var swing = scene.Monsters[0].Animation;
        scene.Monsters[0].Animation = null;
        Assert.False(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
        scene.Monsters[0].Animation = swing;
        scene.Monsters.RemoveAt(1);
        Assert.False(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
    }

    [Fact]
    public void ThemeAcidPressureMakesTheRealHealingThresholdEarlyEnoughBeforeTheRecordedDeath()
    {
        var player = new PlayerSnapshot { LevelId = 6, PositionX = 49, PositionY = 48, Life = 8866, LifeMaximum = 11776 };
        var scene = new Snapshot { Tick = 43324, Players = { player } };
        scene.Projectiles.Add(Enumerable.Range(0, 2).Select(_ => new ProjectileSnapshot {
            LevelId = 6, PositionX = 49, PositionY = 48, Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle,
        }));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false));
        Assert.True(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
        const ulong recordedInputLead = 43410 - 43360;
        Assert.True(scene.Tick + recordedInputLead < 43409);
        scene.Projectiles.RemoveAt(1);
        Assert.False(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    public void OtherFloorsKeepTheirExistingTwoThirdsThreshold(uint level)
    {
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(level, 10688), false));
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(Player(level, 9642), false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(level, 9643), false));
    }

    [Fact]
    public void ExistingProgressionCombatThresholdAndInvalidResourcesArePreserved()
    {
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(Player(4, 13017), true));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(4, 13018), true));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(10, 0), false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(10, -1), false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(new() { Life = 1 }, false));
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(Player(10, int.MaxValue), false));
    }

    [Theory]
    [InlineData(13U)] [InlineData(14U)] [InlineData(15U)] [InlineData(16U)]
    public void HellUsesHalfLifeForChipDamageAndSixtyFivePercentForCloseThreats(uint level)
    {
        var player = new PlayerSnapshot { LevelId = level, LifeMaximum = 15488 };
        foreach (var life in new[] { 15488, 11584, 11024, 10576, 10192 }) {
            player.Life = life;
            Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false));
            Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false, closeThreat: true));
        }
        player.Life = 7744;
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(player, false));
        player.Life++;
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false));
        player.Life = 10067;
        Assert.True(NativeRouteHealingPolicy.ThresholdReached(player, false, closeThreat: true));
        player.Life++;
        Assert.False(NativeRouteHealingPolicy.ThresholdReached(player, false, closeThreat: true));
    }

    [Theory]
    [InlineData(0U, true, false, false, 1, true)]
    [InlineData(13U, true, false, false, 1, true)]
    [InlineData(13U, true, false, false, 2, false)]
    [InlineData(14U, true, false, false, 1, false)]
    [InlineData(13U, false, false, false, 1, false)]
    [InlineData(13U, true, true, false, 1, false)]
    [InlineData(13U, true, false, true, 1, false)]
    public void OnlyALiveCloseVisibleHostileOnTheCurrentFloorRaisesTheHealingMargin(
        uint level, bool alive, bool minion, bool hidden, int distance, bool due)
    {
        var snapshot = new Snapshot();
        snapshot.Players.Add(new PlayerSnapshot { LevelId = 13, PositionX = 20, PositionY = 20, Life = 10000, LifeMaximum = 15488 });
        snapshot.Monsters.Add(new MonsterSnapshot { LevelId = level, PositionX = 20 + distance, PositionY = 20,
            Alive = alive, IsPlayerMinion = minion, SneakHidden = hidden });
        Assert.Equal(due, NativeRouteHealingPolicy.ThresholdReachedInSnapshot(snapshot, false));
        // A prepared potion must be rechecked after a level-up or other admitted recovery.
        snapshot.Players[0].Life = 15488;
        Assert.False(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(snapshot, false));
    }

    [Theory]
    [InlineData(14U, 1, 11000, false)]
    [InlineData(14U, 2, 11616, true)]
    [InlineData(14U, 2, 11617, false)]
    [InlineData(14U, 3, 13164, true)]
    [InlineData(14U, 5, 13165, false)]
    [InlineData(8U, 3, 11000, false)]
    public void HellPacksInReachRaiseTheHealingMarginBeforeThePotionLead(uint level, int attackers, int life, bool due)
    {
        // qm4 Betrayer and Diablo: L14 packs killed the Warrior before a potion queued at 25% or 0.4% applied.
        var snapshot = new Snapshot();
        snapshot.Players.Add(new PlayerSnapshot { LevelId = level, PositionX = 20, PositionY = 20, Life = life, LifeMaximum = 15488 });
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1) }.Take(attackers))
            snapshot.Monsters.Add(new MonsterSnapshot { LevelId = level, Alive = true, PositionX = 20 + dx, PositionY = 20 + dy });
        Assert.Equal(due, NativeRouteHealingPolicy.HellPackPressure(snapshot.Players[0], attackers));
        Assert.Equal(due, NativeRouteHealingPolicy.ThresholdReachedInSnapshot(snapshot, false));
    }

    [Fact]
    public void ExactPotionConsumptionIsAccepted()
    {
        var before = Carrying((2181, 10), (2181, 11));
        Assert.True(NativeRouteHealingPolicy.ConsumedHealingItem(before, Carrying((2181, 11)), 2181, 10));
    }

    [Fact]
    public void ScrollCompactionMayConsumeAnIdenticalPotionInstead()
    {
        // Diablo L14 2026-12-09: a Town Portal scroll left at its cast frame, the clicked full potion
        // (seed 337418324) stayed and the next one at the stale slot was drunk.
        var before = Carrying((2181, 851829746), (2181, 337418324), (2181, 478155495));
        Assert.True(NativeRouteHealingPolicy.ConsumedHealingItem(before,
            Carrying((2181, 851829746), (2181, 337418324)), 2181, 337418324));
    }

    [Fact]
    public void UnconsumedOrOverConsumedPotionsAreRejected()
    {
        var before = Carrying((2181, 10), (2181, 11), (2181, 13), (2179, 12));
        Assert.False(NativeRouteHealingPolicy.ConsumedHealingItem(before, before, 2181, 10));
        // Another potion type does not stand in for the clicked one.
        Assert.False(NativeRouteHealingPolicy.ConsumedHealingItem(before, Carrying((2181, 10), (2181, 11), (2181, 13)), 2181, 10));
        // Two identical potions gone for one click is not one consumption.
        Assert.False(NativeRouteHealingPolicy.ConsumedHealingItem(before, Carrying((2181, 10), (2179, 12)), 2181, 10));
    }

    [Fact]
    public void BeltPotionsCountTowardsConsumption()
    {
        var before = Carrying((2181, 10));
        before.Belt.Add(new BeltItemSnapshot { Slot = 0, ItemSeed = 20, State = new ItemStateSnapshot { StableItemId = 2181 } });
        Assert.Equal(2, NativeRouteHealingPolicy.HealingItemsOfType(before, 2181));
        var after = before.Clone();
        after.Belt.Clear();
        Assert.True(NativeRouteHealingPolicy.ConsumedHealingItem(before, after, 2181, 20));
    }

    [Fact]
    public void LazarussLairHealsAtTheHellPackMargin()
    {
        // qb8: lair potions waited for two thirds of life while two or more Hell attackers were in reach.
        var hero = new PlayerSnapshot { LevelId = Devilution.Protocol.NativeSetLevelPresentation.BetrayerLevelId, Life = 11000, LifeMaximum = 15488 };
        Assert.True(NativeRouteHealingPolicy.HellPackPressure(hero, 2));
        Assert.False(NativeRouteHealingPolicy.HellPackPressure(hero, 1));
        hero.LevelId = Devilution.Protocol.NativeSetLevelPresentation.LeoricLevelId;
        Assert.False(NativeRouteHealingPolicy.HellPackPressure(hero, 2));
    }

    private static PlayerSnapshot Carrying(params (uint StableId, uint Seed)[] items)
    {
        var player = Player(14, 7974);
        foreach (var (stable, seed) in items)
            player.Inventory.Add(new ItemSnapshot { ItemSeed = seed, State = new ItemStateSnapshot { StableItemId = stable } });
        return player;
    }

    private static PlayerSnapshot Player(uint level, int life)
        => new() { LevelId = level, Life = life, LifeMaximum = 14464 };
}
