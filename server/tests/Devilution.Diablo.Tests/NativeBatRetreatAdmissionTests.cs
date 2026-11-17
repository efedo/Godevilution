using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeBatRetreatAdmissionTests
{
    [Fact]
    public void NativeBatQueuesRetreatAtAttackAdmissionAndRetreatsAfterAMiss()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 39, combatStats: true);
        var rules = new AuthoritativeCombatRules(10, 1, 100);
        var hitChance = rules.ResolveMonsterAttackHitChance(f.Target.ToHit, f.Target.MonsterLevel,
            f.Player.CharacterLevel, f.Target.LevelId, f.Player.ArmorClass);
        var seed = Enumerable.Range(0, 10000).Select(value => (uint)value).First(value => {
            var r = new DeterministicLegacyRandom(value); return r.GenerateRnd(100) < 8 && r.GenerateRnd(100) >= hitChance;
        });
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules, new(seed));
        var life = f.Player.Life;
        processor.AdvanceTick(1, [f.Player]);
        Assert.NotNull(f.Target.NativeMeleeCursor); Assert.Equal(2, f.Target.BatRetreatTicks);
        for (ulong tick = 2; tick <= 64 && f.Target.NativeMeleeCursor is not null; tick++) processor.AdvanceTick(tick, [f.Player]);
        Assert.Null(f.Target.NativeMeleeCursor); Assert.Equal(life, f.Player.Life);
        Assert.True(f.Target.IsMoving); Assert.Equal(1, f.Target.BatRetreatTicks);
    }
}
