using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** InitMonster scales the source before ProcessLightningControl/AddInferno roll; frozen sources retain base save facts. */
[Trait("Category", "Slow")]
public sealed class NativeMonsterMissileDifficultyTests
{
    public static TheoryData<int, DiabloDifficulty, int, int, bool> Controllers
    {
        get {
            var data = new TheoryData<int, DiabloDifficulty, int, int, bool>();
            // Public monstdat ranges, including native lightning's factor of two after the roll.
            (int Type, int[] Min, int[] Max)[] ranges = [
                (76, [16, 40, 76], [36, 80, 156]), (77, [16, 40, 76], [36, 80, 156]),
                (78, [24, 56, 108], [48, 104, 204]), (79, [24, 56, 108], [56, 120, 236]),
                (85, [12, 28, 54], [20, 44, 86]), (86, [14, 32, 62], [22, 48, 94]),
                (87, [18, 40, 78], [24, 52, 102]), (88, [22, 48, 94], [30, 64, 126]),
                (107, [28, 64, 124], [60, 128, 252]), // Cabalist uses the same controller with its native damage scaling.
            ];
            foreach (var row in ranges)
                for (var difficulty = 0; difficulty < 3; difficulty++)
                    foreach (var removed in new[] { false, true })
                        data.Add(row.Type, (DiabloDifficulty)difficulty, row.Min[difficulty], row.Max[difficulty], removed);
            return data;
        }
    }

    [Theory] [MemberData(nameof(Controllers))]
    public void ControllersRollTheNativeDifficultyRangeWithLiveAndFrozenSources(int type, DiabloDifficulty difficulty,
        int minimum, int maximum, bool removed)
    {
        foreach (var seed in new uint[] { 0, 1, 2588, 786 }) {
            var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, exactNativeStats: type == 107);
            f.Target.IsPetrified = true; f.Player.PositionX = 60; f.Player.PositionY = 40;
            var random = new DeterministicLegacyRandom(seed); var expected = new DeterministicLegacyRandom(seed);
            var processor = Processor(f, random, difficulty);
            var lightning = type is >= 76 and <= 79 or 107;
            var missile = type == 107 ? "LightningControl" : lightning ? "ThinLightningControl" : "InfernoControl";
            Assert.Equal(true, Invoke(processor, "AddNativeMonsterMissile", f.Target, f.Player, missile, 0));
            if (lightning) expected.RandomIntBetween(1, 8); // AddLightningControl's initial animation frame.
            if (removed) f.Simulation.WorldState.CombatTargets.Clear();
            AuthoritativeProjectile? child = null;
            for (ulong tick = 1; tick <= 8 && child is null; tick++) {
                var damage = lightning ? 2 * expected.RandomIntBetween(minimum / 2, maximum / 2) : 0;
                processor.AdvanceTick(tick, [f.Player]);
                child = f.Simulation.WorldState.Projectiles.Values.SingleOrDefault(p =>
                    p.NativeMonsterMissile?.Kind == (type == 107 ? AuthoritativeNativeMonsterMissileKind.CounselorLightning
                        : lightning ? AuthoritativeNativeMonsterMissileKind.ThinLightning : AuthoritativeNativeMonsterMissileKind.Inferno));
                if (child is null) { Assert.Equal(expected.State, random.State); continue; }
                if (lightning) expected.RandomIntBetween(1, 8); // AddLightning child frame, after its damage roll.
                else damage = expected.RandomIntBetween(minimum, maximum);
                Assert.Equal(damage, child.Damage); Assert.InRange(child.Damage, minimum, maximum);
                Assert.Equal(f.Target.MinDamage, child.NativeMonsterMissile!.SourceMinimumDamage);
                Assert.Equal(f.Target.MaxDamage, child.NativeMonsterMissile.SourceMaximumDamage);
                Assert.Equal(expected.State, random.State);
            }
            Assert.NotNull(child);
        }
    }

    [Theory]
    [InlineData(47, DiabloDifficulty.Normal, 4, 16)] [InlineData(47, DiabloDifficulty.Nightmare, 12, 36)] [InlineData(47, DiabloDifficulty.Hell, 22, 70)]
    [InlineData(60, DiabloDifficulty.Normal, 2, 10)] [InlineData(60, DiabloDifficulty.Nightmare, 8, 24)] [InlineData(60, DiabloDifficulty.Hell, 14, 46)]
    [InlineData(101, DiabloDifficulty.Normal, 1, 20)] [InlineData(101, DiabloDifficulty.Nightmare, 6, 44)] [InlineData(101, DiabloDifficulty.Hell, 10, 86)]
    public void OtherSourceDamageOwnersScaleExactlyOnceAtCreation(int type, DiabloDifficulty difficulty, int minimum, int maximum)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true);
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        var processor = Processor(f, random, difficulty);
        if (type == 47) expected.AdvanceRndSeed(); // Acid's cast sound precedes ProjectileMonsterDamage.
        var damage = expected.RandomIntBetween(minimum, maximum);
        Assert.Equal(true, Invoke(processor, "AddNativeMonsterMissile", f.Target, f.Player, f.Missile!.MissileId, 0));
        var projectile = Assert.Single(f.Simulation.WorldState.Projectiles.Values);
        Assert.Equal(damage, projectile.Damage); Assert.Equal(expected.State, random.State);
    }

    [Theory] [InlineData(DiabloDifficulty.Normal)] [InlineData(DiabloDifficulty.Nightmare)] [InlineData(DiabloDifficulty.Hell)]
    public void FamiliarExplicitLightningDamageIsNotScaled(DiabloDifficulty difficulty)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 41, combatStats: true);
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        var damage = expected.GenerateRnd(10) + 1; expected.RandomIntBetween(1, 8);
        Invoke(Processor(f, random, difficulty), "CreateNativeFamiliarLightning", f.Target, f.Player);
        Assert.Equal(damage, Assert.Single(f.Simulation.WorldState.Projectiles.Values).Damage);
        Assert.Equal(expected.State, random.State);
    }

    private static DiabloCombatCommandProcessor Processor(NativeMonsterAnimationFixture f, DeterministicLegacyRandom random,
        DiabloDifficulty difficulty) => new(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), random,
            monsterMissiles: f.Missile is null ? null : new AuthoritativeMonsterMissileCatalog([f.Missile]), difficulty: difficulty);

    private static object? Invoke(DiabloCombatCommandProcessor processor, string name, params object[] arguments)
        => typeof(DiabloCombatCommandProcessor).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(processor, arguments);
}
