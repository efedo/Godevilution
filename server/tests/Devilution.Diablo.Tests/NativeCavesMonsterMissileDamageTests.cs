using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** missiles.cpp CheckMissileCol/PlayerMHit/MonsterTrapHit: Lightning and Inferno carry Q6, Blood Star whole HP. */
public sealed class NativeCavesMonsterMissileDamageTests
{
    [Fact]
    public void RecordedThemeAcidStackRollsEachPuddleForOneQ6HpEvenWithoutTheCaster()
    {
        var f = new NativeMonsterAnimationFixture(6, nativeType: 46, nativeUniqueId: 42, exactNativeStats: true);
        var player = DiabloPlayerTemplate.CreateDefault(0, 11776, 0, 6).CreatePlayer();
        player.CharacterLevel = 18;
        (player.EntityId, player.PositionX, player.PositionY, player.Life) = (7U, 49, 47, 6498);
        var world = f.Simulation.WorldState;
        world.CombatTargets.Clear();
        var state = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.AcidPuddle, f.Target);
        var index = 0U;
        foreach (var duration in new[] { 5U, 14U, 25U, 40U, 34U }) {
            var p = new AuthoritativeProjectile(2147485089U + index++, 151326730, 0, 1, 6, 49, 47, 49, 47,
                2, AuthoritativeDamageType.Acid, 0, duration) {
                Behavior = AuthoritativeProjectileBehavior.AcidPuddle, NativeMissileId = "AcidPuddle",
                NativeMonsterMissile = state,
            };
            world.Projectiles.Add(p.EntityId, p);
        }
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new AuthoritativeCombatRules(10, 1, 100),
            new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes);
        var damage = processor.AdvanceTick(43361, [player]).Where(e => e.Event.Kind == DiabloGameplayEventKind.Damage).ToArray();
        // With actor updates removed, the native hit rolls are 0, 85, 90, 11, 15.
        Assert.Equal(3, damage.Length);
        Assert.All(damage, hit => Assert.Equal(64, hit.Event.AmountQ6));
        Assert.Equal(6306, player.Life);
        Assert.Equal(5, world.Projectiles.Count);
    }

    [Theory]
    [InlineData(76)] [InlineData(85)] [InlineData(101)]
    public void FrozenMonsterSourceStillHitsAPlayerUsingTheNativeDamageUnit(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type);
        f.Player.PositionX = 42; f.Player.PositionY = 40;
        var p = Projectile(f, 42, 40);
        f.Simulation.WorldState.CombatTargets.Clear();
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var seed = Enumerable.Range(0, 1000).Select(value => (uint)value)
            .First(value => new DeterministicLegacyRandom(value).GenerateRnd(100) < 38);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(seed));
        var life = f.Player.Life;
        var events = processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(128, life - f.Player.Life);
        Assert.Contains(events, e => e.Event.Kind == DiabloGameplayEventKind.Damage && e.Event.AmountQ6 == 128);
    }

    [Theory]
    [InlineData(76, 0, 128)] [InlineData(76, 75, 32)] [InlineData(76, 100, 0)]
    [InlineData(85, 0, 128)] [InlineData(85, 75, 32)] [InlineData(85, 100, 0)]
    [InlineData(101, 0, 128)] [InlineData(101, 75, 32)] [InlineData(101, 100, 0)]
    public void BerserkSourceHitsMonstersWithNativeQuarterResistanceAndImmunity(int type, int resistance, int expectedQ6)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type);
        var target = f.Target; target.IsPetrified = true;
        target.FireResistance = target.LightningResistance = target.MagicResistance = resistance;
        f.Player.PositionX = 50; f.Player.PositionY = 50;
        var p = Projectile(f, target.PositionX, target.PositionY);
        p.NativeMonsterMissile = p.NativeMonsterMissile! with { SourceIsBerserked = true };
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(1));
        var life = target.HitPointsQ6;
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(expectedQ6, life - target.HitPointsQ6);
    }

    private static AuthoritativeProjectile Projectile(NativeMonsterAnimationFixture f, int x, int y)
    {
        var type = f.Target.NativeInitialization!.Binding.NativeTypeId;
        var kind = type switch { 76 => AuthoritativeNativeMonsterMissileKind.ThinLightning,
            85 => AuthoritativeNativeMonsterMissileKind.Inferno, _ => AuthoritativeNativeMonsterMissileKind.BloodStar };
        var state = AuthoritativeNativeMonsterMissileState.Create(kind, f.Target);
        var blood = type == 101;
        var startX = x - 1; var startY = y;
        var targetX = blood ? x + 1 : startX; var targetY = startY;
        var velocity = blood ? DeterministicGridVelocity.CalculateNative(startX, startY, targetX, targetY, 16) : (X: 0, Y: 0);
        var p = new AuthoritativeProjectile(1000, 900, 0, f.Missile!.SpellId, 5, startX, startY,
            targetX, targetY, blood ? 2 : 128, f.Missile.DamageType!.Value, 0, blood ? 253U : type == 76 ? 10U : 20U) {
            Behavior = blood ? AuthoritativeProjectileBehavior.BloodStar : type == 76
                ? AuthoritativeProjectileBehavior.LightningSegment : AuthoritativeProjectileBehavior.InfernoSegment,
            NativeMissileId = state.MissileId, NativeMonsterMissile = state, ImpactLifetime = 0,
            Speed = blood ? 16 : 0, VelocityX = velocity.X, VelocityY = velocity.Y,
            TraveledX = blood ? 3 * velocity.X : 32 << 16, TraveledY = blood ? 3 * velocity.Y : 16 << 16,
        };
        p.PositionX = x; p.PositionY = y; state.ValidateShape(p);
        return p;
    }
}
