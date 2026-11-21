using System.Text.Json;
using Devilution.Engine;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class SeededAuthoredCombatTests
{
    [Theory]
    [InlineData(6, false)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    [InlineData(7, true)]
    public void AuthoredPlayerArrowRollsOnContactAndResumesWithoutRerollingAtLaunch(uint version, bool wall)
    {
        var monster = new AuthoritativeCombatTarget(9, 5, 1, 100, levelId: 1);
        var player = Player(1, 7, 100, [new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 3, ItemClass = 1, StatFlag = true,
        })]);
        var options = new DiabloSimulationOptions(new(), new DiabloStoreRules()) {
            World = CreateFloor(), CombatTargets = [monster],
            CombatRules = new(10, 1, 100),
        };
        var simulation = DiabloSimulationFactory.Instance.Create(options);
        simulation.UseSoundRandomForReplay(version);

        Assert.True(simulation.Execute(player, new DiabloAttackIntent(9), 1, [player]).Succeeded);
        var launch = simulation.CaptureSnapshot(player, 1);
        var arrow = Assert.Single(launch.Projectiles);
        Assert.Equal(0U, launch.RandomState);
        Assert.Equal(version < 7, arrow.AttackHit);
        Assert.Equal(version < 7 ? 10 : 0, arrow.Damage);

        var json = JsonSerializer.Serialize(launch.Projectiles);
        Assert.Equal(version == 7, json.Contains("AuthoredArrowDistance", StringComparison.Ordinal));
        var resumed = DiabloSimulationFactory.Instance.Create(options);
        resumed.UseSoundRandomForReplay(version);
        var restoredPlayer = Player(1, 7, 100, player.Equipment);
        resumed.RestoreSnapshot(restoredPlayer, launch with {
            Projectiles = JsonSerializer.Deserialize<DiabloProjectileState[]>(json)!,
        });
        if (wall)
            resumed.WorldState.Objects.Add(20, new AuthoritativeWorldObject(20, 4, 1, 4, 1));

        for (var tick = 2UL; tick <= 6; tick++)
            resumed.AdvanceTick(tick, [restoredPlayer]);

        var after = resumed.CaptureSnapshot(restoredPlayer, 6);
        Assert.Empty(after.Projectiles);
        Assert.Equal(wall ? 100 : 90, Assert.Single(after.Monsters).HitPoints);
        Assert.Equal(version == 7 && !wall ? 22695478U : 0U, after.RandomState);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AuthoredMonsterArrowSkipsTheSharedHitRollWhenStoppedByAWall(bool wall)
    {
        var monster = new AuthoritativeCombatTarget(9, 1, 1, 20, levelId: 1, attackDamage: 10,
            aggroRange: 8, minDamage: 10, maxDamage: 10, toHit: 95, nativeAi: "SkeletonRanged", intelligence: 3);
        var world = new DiabloWorldState(CreateFloor(), combatTargets: [monster]);
        var random = new DeterministicLegacyRandom(1);
        var processor = new DiabloCombatCommandProcessor(world, new([new(1, 5, 20, 0, 0, 0)]), new(10, 1, 100), random,
            monsterMissiles: new([new("SkeletonRanged", "Arrow", AuthoritativeProjectileBehavior.MonsterArrow)]));
        var victim = Player(7, 7, 100, []);

        // The zero-seed AI admits a shot at tick 14. The shared RNG belongs to PlayerMHit.
        Assert.Empty(processor.AdvanceTick(14, [victim]));
        Assert.Equal(1U, random.State);
        Assert.Equal(1, Assert.Single(world.Projectiles.Values).AuthoredArrowDistance);
        if (wall)
            world.Objects.Add(20, new AuthoritativeWorldObject(20, 4, 1, 3, 1));

        for (var tick = 15UL; tick <= 20 && world.Projectiles.Count != 0; tick++)
            processor.AdvanceTick(tick, [victim]);

        Assert.Empty(world.Projectiles);
        Assert.Equal(wall ? 100 : 90, victim.Life);
        // Hit, fixed Q6 damage and the surviving hero's hit voice.
        Assert.Equal(wall ? 1U : 2867233980U, random.State);
    }

    [Theory]
    [InlineData(6, DiabloGameMode.SinglePlayer, 200, 1U, 22695478U, 100, DiabloPlayerCombatMode.Stand)]
    [InlineData(7, DiabloGameMode.SinglePlayer, 200, 1U, 2156045615U, 100, DiabloPlayerCombatMode.Stand)]
    [InlineData(6, DiabloGameMode.Multiplayer, 0, 0U, 0U, 90, DiabloPlayerCombatMode.Stand)]
    [InlineData(7, DiabloGameMode.Multiplayer, 0, 0U, 22695478U, 100, DiabloPlayerCombatMode.Block)]
    public void AuthoredMeleeDrawsAnEligibleShieldAfterHitEvenOnAMiss(
        uint version, DiabloGameMode mode, int armor, uint seed, uint finalRandomState, int life, DiabloPlayerCombatMode combatMode)
    {
        var monster = new AuthoritativeCombatTarget(9, 1, 1, 20, levelId: 1, attackDamage: 10,
            aggroRange: 1, minDamage: 10, maxDamage: 10, monsterLevel: 1, toHit: 95);
        var world = new DiabloWorldState(CreateFloor(), combatTargets: [monster]);
        var random = new DeterministicLegacyRandom(seed);
        var processor = new DiabloCombatCommandProcessor(world, new([new(1, 5, 20, 0, 0, 0)]), new(10, 1, 100), random,
            gameMode: mode) { SoundRandomReplayVersion = version };
        var victim = Player(2, 7, 100, [new(5, 1, AuthoritativeItemState.Empty with {
            ItemType = 5, StatFlag = true,
        })], armor, dexterity: 100);

        processor.AdvanceTick(1, [victim]);

        Assert.Equal(life, victim.Life);
        Assert.Equal(combatMode, victim.CombatMode);
        Assert.Equal(finalRandomState, random.State);
    }

    private static AuthoritativePlayerState Player(
        int x, uint id, int life, IReadOnlyList<EquippedStoreItem> equipment, int armor = 0, int dexterity = 0)
        => new(0, 0, life, 0, 0, PlayerAttributesState.Zero with { Dexterity = new(dexterity, dexterity) },
            equipment, [], [], x, 1, life, 1, 1, armor) { EntityId = id };

    private static AuthoritativeWorld CreateFloor()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new(1, 12, 12, isDefaultStart: true));
        return world;
    }
}
