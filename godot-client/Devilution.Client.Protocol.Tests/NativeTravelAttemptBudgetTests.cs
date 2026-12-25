using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeTravelAttemptBudgetTests
{
    [Fact]
    public void KillsAndCloserApproachesRefundStairAttemptsUpToTheTotalCap()
    {
        // qb1 Cathedral seed 1: L3 packs rejected the L4 route sixteen times while the Warrior killed one blocker per attempt.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 3, PositionX = 71, PositionY = 75 };
        var floor = new LevelGeometrySnapshot { LevelId = 3, Width = 112, Height = 112,
            WarpTriggers = { new WarpTriggerSnapshot { Available = true, TargetLevelId = 4, TriggerX = 83, TriggerY = 44 } } };
        var scene = new Snapshot { Players = { player }, LevelGeometry = { floor } };
        var budget = new NativeTravelAttemptBudget(stalledLimit: 2, totalLimit: 6);

        Assert.True(budget.Next(scene, 4));
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 10, LevelId = 3 });
        Assert.True(budget.Next(scene, 4));
        player.PositionY = 70;
        Assert.True(budget.Next(scene, 4));
        Assert.Equal(1, budget.Stalled);
        Assert.True(budget.Next(scene, 4));
        Assert.False(budget.Next(scene, 4)); // The third attempt without progress.
        Assert.Equal(3, budget.Stalled);
        Assert.Equal(2, budget.StalledAttempts);

        var capped = new NativeTravelAttemptBudget(stalledLimit: 16, totalLimit: 3);
        for (var kill = 0U; kill < 3; kill++) {
            scene.Corpses.Add(new CorpseSnapshot { EntityId = 100 + kill, LevelId = 3 });
            Assert.True(capped.Next(scene, 4));
        }
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 200, LevelId = 3 });
        Assert.False(capped.Next(scene, 4));
        Assert.Equal(1, capped.StalledAttempts); // Only the first attempt stalled; the capped check made progress.
    }

    [Fact]
    public void ANewFloorStartsWithoutCreditForItsExistingCorpses()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 3, PositionX = 10, PositionY = 10 };
        var scene = new Snapshot { Players = { player }, Corpses = { new CorpseSnapshot { EntityId = 5, LevelId = 4 } } };
        var budget = new NativeTravelAttemptBudget(stalledLimit: 2, totalLimit: 10);
        Assert.True(budget.Next(scene, 5));
        player.LevelId = 4;
        Assert.True(budget.Next(scene, 5));
        Assert.Equal(2, budget.Stalled); // L4's earlier corpse is not a kill made by this walk.
        Assert.False(budget.Next(scene, 5));
    }

    [Fact]
    public void AUniqueFightCountsOnlyAttemptsWithoutAKillOrNewDamageAndKeepsATotalCap()
    {
        // qb2 Leoric: each attempt ends with the first kill, so his skeletons could use up five fixed attempts.
        const uint tomb = 0x8000_0003;
        var boss = new MonsterSnapshot { EntityId = 9, LevelId = tomb, Alive = true, NativeUniqueType = 1, HitPointsQ6 = 9000 };
        var scene = new Snapshot { Monsters = { boss }, Corpses = { new CorpseSnapshot { EntityId = 5, LevelId = tomb } } };
        var fight = new NativeUniqueFightBudget(tomb, 1);
        for (var skeleton = 0U; skeleton < 8; skeleton++) {
            Assert.True(fight.Next(scene));
            Assert.Equal(1, fight.Idle);
            scene.Corpses.Add(new CorpseSnapshot { EntityId = 100 + skeleton, LevelId = tomb });
        }
        boss.HitPointsQ6 = 8000;
        Assert.True(fight.Next(scene));
        boss.HitPointsQ6 = 8500; // Healing back is not progress.
        for (var attempt = 0; attempt < 4; attempt++) Assert.True(fight.Next(scene));
        Assert.False(fight.Next(scene));
        Assert.Equal((5, 13), (fight.Idle, fight.Total));

        var capped = new NativeUniqueFightBudget(tomb, 1, idleLimit: 5, totalLimit: 3);
        for (var attempt = 0; attempt < 3; attempt++) { Assert.True(capped.Next(scene)); boss.HitPointsQ6 -= 100; }
        Assert.False(capped.Next(scene));
    }

    [Fact]
    public void ADiabloFightOutlastsItsPackAndCountsOnlyHisDamage()
    {
        // seal2 Diablo: four attempts ended on pack kills before he took a swing. He has no unique type.
        var diablo = new MonsterSnapshot { EntityId = 9, LevelId = 16, Alive = true, NativeMonsterType = 110, HitPointsQ6 = 9000 };
        var guard = new MonsterSnapshot { EntityId = 10, LevelId = 16, Alive = true, NativeMonsterType = 98, HitPointsQ6 = 900 };
        var scene = new Snapshot { Monsters = { guard, diablo } };
        var fight = new NativeUniqueFightBudget(16, monster => monster.EntityId == 9, totalLimit: 120);
        for (var kill = 0U; kill < 60; kill++) {
            Assert.True(fight.Next(scene));
            Assert.Equal(1, fight.Idle);
            scene.Corpses.Add(new CorpseSnapshot { EntityId = 100 + kill, LevelId = 16 });
        }
        Assert.True(fight.Next(scene));
        for (var attempt = 0; attempt < 4; attempt++) { guard.HitPointsQ6 -= 100; Assert.True(fight.Next(scene)); }
        Assert.False(fight.Next(scene));
        diablo.HitPointsQ6 -= 100;
        Assert.True(fight.Next(scene));
        Assert.Equal(1, fight.Idle);
    }

    [Fact]
    public void PoisonedWaterRegroupsStopAfterThreeWithoutAKill()
    {
        const uint water = 0x8000_0009;
        var player = new PlayerSnapshot { EntityId = 1, LevelId = water, PositionX = 30, PositionY = 30, Life = 100 };
        var scene = new Snapshot { Players = { player }, Monsters = {
            new MonsterSnapshot { EntityId = 7, LevelId = water, Alive = true },
            new MonsterSnapshot { EntityId = 8, LevelId = water, Alive = true },
            new MonsterSnapshot { EntityId = 9, LevelId = water, Alive = true } } };
        var regroups = new NativeRegroupBudget(scene, water);
        Assert.True(regroups.Allow(scene));
        Assert.True(regroups.Allow(scene));
        Assert.True(regroups.Allow(scene));
        Assert.False(regroups.Allow(scene)); // An unreachable monster: rethrow the chase exception.

        var counted = new NativeRegroupBudget(scene, water);
        for (var spent = 0; spent < 3; spent++) Assert.True(counted.Allow(scene));
        scene.Corpses.Add(new CorpseSnapshot { EntityId = 9, LevelId = water });
        Assert.True(counted.Allow(scene)); // A new corpse resets the run.
        Assert.Equal(1, counted.Idle);
        scene.Monsters.RemoveAt(0);
        for (var spent = 0; spent < 3; spent++) Assert.True(counted.Allow(scene)); // Fewer live monsters is a kill too.
        Assert.False(counted.Allow(scene));
    }

    [Fact]
    public void APoisonedWaterRegroupHoldEndsOnDeathOrItsGameTime()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 0x8000_0009, PositionX = 30, PositionY = 30, Life = 100 };
        var scene = new Snapshot { Tick = 1000, Players = { player } };
        Assert.False(NativeMeleePursuit.RegroupHoldEnded(scene, 1000));
        scene.Tick = 1000 + AcceptanceTickBudget.Ticks(NativeMeleePursuit.RegroupHoldSeconds);
        Assert.True(NativeMeleePursuit.RegroupHoldEnded(scene, 1000));
        scene.Tick = 1001;
        player.Life = 0;
        Assert.True(NativeMeleePursuit.RegroupHoldEnded(scene, 1000));
    }
}
