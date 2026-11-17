using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativePlayerMeleeHitTests
{
    [Fact]
    public void NativeAttackCommandUsesAnRngMissEvenWhenTheLegacyTickHashWouldHit()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 60;
        var player = f.Player; player.CharacterLevel = 24;
        player.Attributes = new(new(95, 95), new(10, 10), new(30, 30), new(80, 80));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        Assert.True(rules.ResolveAttackHit(49, 2U ^ f.Target.EntityId ^ player.EntityId));
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.GenerateRnd(100));
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 2, [player]).Succeeded);
        Assert.Equal(before, f.Target.HitPointsQ6);
        Assert.Equal(expected.State, random.State);
    }

    [Fact]
    public void NativeMeleeKeepsTheOnePointMinimumAfterANegativeWeaponBonus()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 1, MaxDamage = 1, PlusDamageModifier = -1, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes);
        object[] args = [f.Player, f.Target, true, false, false, 1, false, 0U, 0, false, false, false, false];
        var damage = typeof(DiabloCombatCommandProcessor).GetMethod("ResolvePlayerAttackDamageQ6",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(processor, args);
        Assert.Equal(64, damage);
        Assert.Equal(true, args[11]);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void NativeMeleeCommandConsumesTheHitRollBeforeDamageOrGargoyleLift(bool statue)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: statue ? 83 : 85);
        f.Target.ArmorClass = 60;
        f.Player.CharacterLevel = 24;
        f.Player.Attributes = new(new(95, 95), new(10, 10), new(30, 30), new(80, 80));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.GenerateRnd(100)); // Misses at 49%; a statue still consumes this roll before lifting.
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var hp = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2).Succeeded);
        Assert.Equal(hp, f.Target.HitPointsQ6);
        Assert.Equal(expected.State, random.State);
    }

    [Theory]
    [InlineData(24U, 95, 30, 85, 60, 49)]
    [InlineData(30U, 110, 40, 85, 60, 60)]
    [InlineData(24U, 95, 30, 83, 50, 59)]
    [InlineData(30U, 110, 40, 83, 50, 70)]
    [InlineData(24U, 90, 60, 85, 60, 64)]
    [InlineData(30U, 90, 60, 85, 60, 70)]
    [InlineData(24U, 90, 60, 83, 50, 74)]
    [InlineData(30U, 90, 60, 83, 50, 80)]
    public void NativeHeroMeleeUsesTheNativeHitThenDamageAndCriticalStream(
        uint level, int strength, int dexterity, int type, int armor, int chance)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: type);
        if (type == 83) {
            Assert.True(f.Simulation.WorldState.TryWakeNativeCatacombsGargoyle(f.Target));
            for (var step = 0; step < 128 && f.Simulation.WorldState.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
        }
        var target = f.Target; target.ArmorClass = armor;
        var player = f.Player; player.CharacterLevel = level;
        player.Attributes = new(new(strength, strength), new(10, 10), new(dexterity, dexterity), new(40, 40));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        Assert.Equal(chance, rules.ResolvePhysicalHitChance(f.NativeWorld.Classes.GetRequired(0).CalculatePhysicalToHit(level, dexterity, false), armor));
        // players.cpp PlrHitMonst: GenerateRnd(100), damage on a hit, then Warrior critical.
        foreach (var seed in new uint[] { 0, 1, 17, 2588, 10000 }) {
            var random = new DeterministicLegacyRandom(seed); var expected = new DeterministicLegacyRandom(seed);
            var hit = expected.GenerateRnd(100) < chance;
            var damage = hit ? expected.RandomIntBetween(6, 15) + strength * (int)level / 100 : 0;
            if (hit && expected.GenerateRnd(100) < level) damage *= 2;
            var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
                random, playerClasses: f.NativeWorld.Classes);
            object[] args = [player, target, true, false, false, 1, false, 0U, 0, false, false, false, false];
            var observed = (int)typeof(DiabloCombatCommandProcessor).GetMethod("ResolvePlayerAttackDamageQ6",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(processor, args)!;
            Assert.Equal(hit, args[11]);
            Assert.Equal(damage * 64, observed);
            Assert.Equal(expected.State, random.State);
        }
    }
}
