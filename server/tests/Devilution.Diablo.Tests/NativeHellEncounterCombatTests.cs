using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** L13 Snow Witches and Doom Guards: players.cpp PlrHitMonst, monsters.cpp MonsterAttackPlayer and PlayerMHit. */
public sealed class NativeHellEncounterCombatTests
{
    [Theory]
    [InlineData(94, 75, 19U, 79, true)] [InlineData(94, 75, 73U, 80, false)]
    [InlineData(102, 65, 30U, 89, true)] [InlineData(102, 65, 96U, 90, false)]
    [InlineData(94, 75, 0U, 0, true)] [InlineData(102, 65, 0U, 0, true)]
    public void LegalJourneySwordHitsKnightsAtEightyAndWitchesAtNinetyPercent(int type, int armor, uint seed, int roll, bool hit)
    {
        var f = new NativeMonsterAnimationFixture(13, nativeType: type, combatStats: true, exactNativeStats: true);
        f.Target.ArmorClass = armor;
        var player = f.Player; player.CharacterLevel = 32;
        player.Attributes = new(new(90, 90), new(10, 10), new(60, 60), new(80, 80));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, PlusDamage = 94, PlusToHit = 23,
            Magical = 1, Identified = true, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(seed); var expected = new DeterministicLegacyRandom(seed);
        Assert.Equal(roll, expected.GenerateRnd(100));
        var damage = 0;
        if (hit) {
            var weapon = expected.RandomIntBetween(6, 15);
            damage = weapon + weapon * 94 / 100 + 90 * 32 / 100;
            Assert.InRange(damage, 39, 57);
            if (expected.GenerateRnd(100) < 32) damage *= 2;
            expected.GenerateRnd(2); // Surviving startHit's sound, not a second hit roll.
        }
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var life = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 1, [player]).Succeeded);
        Assert.Equal(damage * 64, life - f.Target.HitPointsQ6);
        Assert.Equal(expected.State, random.State);
    }

    [Theory]
    [InlineData(94, 18, 25, 143U, true)] [InlineData(94, 18, 25, 50U, false)]
    [InlineData(102, 1, 24, 143U, true)] [InlineData(102, 1, 24, 50U, false)]
    public void NativeMeleeAtL13HasTheFifteenPercentFloorAgainstJourneyArmor(int type, int minimum, int maximum, uint seed, bool hit)
    {
        var f = new NativeMonsterAnimationFixture(13, nativeType: type, combatStats: true, exactNativeStats: true);
        Assert.Equal(26, f.Target.MonsterLevel);
        Assert.Equal((minimum, maximum), (f.Target.MinDamage, f.Target.MaxDamage));
        f.Player.CharacterLevel = 32;
        f.Player.RestoreCohortDerivedState(164, default);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(seed); var expected = new DeterministicLegacyRandom(seed);
        Assert.Equal(hit ? 14 : 15, expected.GenerateRnd(100));
        var damage = hit ? expected.RandomIntBetween(minimum * 64, maximum * 64) : 0;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var life = f.Player.Life;
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(damage, life - f.Player.Life);
    }

    [Theory]
    [InlineData(1, 106U, 16)] [InlineData(24, 106U, 384)] [InlineData(24, 33U, 0)]
    public void SnowWitchBloodStarsUseTwentyEightPercentAndSeventyFivePercentMagicResistance(int damage, uint seed, int expectedQ6)
    {
        var f = new NativeMonsterAnimationFixture(13, nativeType: 102, combatStats: true, exactNativeStats: true);
        f.Player.CharacterLevel = 32; f.Player.PositionX = 42; f.Player.PositionY = 40;
        f.Player.Equipment.Add(new(6, 1, AuthoritativeItemState.Empty with { ItemType = 12, ItemClass = 2,
            Magical = 1, Identified = true, StatFlag = true, PlusMagicResistance = 75 }));
        var state = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.BloodStar, f.Target);
        var velocity = DeterministicGridVelocity.CalculateNative(41, 40, 43, 40, 16);
        var projectile = new AuthoritativeProjectile(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId, 13,
            41, 40, 43, 40, damage, AuthoritativeDamageType.Magic, 0, 253) {
            Behavior = AuthoritativeProjectileBehavior.BloodStar, NativeMissileId = "BloodStarBlue", NativeMonsterMissile = state,
            PositionX = 42, PositionY = 40, Speed = 16, VelocityX = velocity.X, VelocityY = velocity.Y,
            TraveledX = 3 * velocity.X, TraveledY = 3 * velocity.Y, ImpactLifetime = 0,
        };
        f.Simulation.WorldState.CombatTargets.Clear(); // Frozen source still has native level 26; no AI draws before PlayerMHit.
        f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
        var expected = new DeterministicLegacyRandom(seed);
        Assert.Equal(expectedQ6 == 0 ? 28 : 27, expected.GenerateRnd(100));
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(seed), playerClasses: f.NativeWorld.Classes);
        var life = f.Player.Life;
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(expectedQ6, life - f.Player.Life);
    }
}
