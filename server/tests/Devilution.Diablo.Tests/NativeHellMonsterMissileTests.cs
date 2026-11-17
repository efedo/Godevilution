using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeHellMonsterMissileTests
{
    [Theory] [InlineData(1, 0, 640)] [InlineData(1, 75, 160)] [InlineData(1, 100, 0)]
    [InlineData(2, 0, 0)] [InlineData(4, 0, 0)]
    public void NativeFireboltUsesCounselorGoalGatesMonsterResistanceAndImmunity(int goal, int resistance, int expected)
    {
        var f = NativeHellMonsterAiTests.Fixture(105);
        f.Target.IsPetrified = true; f.Target.FireResistance = resistance;
        f.Target.RestoreNativeAiVars(new(0, 0, false, goal, 0, 0));
        f.Player.PositionX = f.Player.PositionY = 60;
        var p = Projectile(f, 105, 39, 40, 45, 40, 10);
        p.NativeMonsterMissile = p.NativeMonsterMissile! with { SourceIsBerserked = true };
        p.NativeMonsterMissile.ValidateShape(p);
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112, combatTargets: [f.Target]);
        world.Projectiles.Add(p.EntityId, p);
        var processor = Processor(f, world);
        var hp = f.Target.HitPointsQ6;
        for (ulong tick = 1; tick <= 8 && f.Target.HitPointsQ6 >= hp; tick++) processor.AdvanceTick(tick, [f.Player]);
        Assert.Equal(expected, hp - f.Target.HitPointsQ6);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void ChargedBoltExplodesForEightTicksOnlyOnAnActorHit(bool wall)
    {
        var f = NativeHellMonsterAiTests.Fixture(106);
        f.Player.PositionX = wall ? 80 : 42;
        var cells = wall ? new[] { 40 * 112 + 42 } : [];
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112, fallbackBlockedCells: cells, fallbackMissileBlockedCells: cells);
        var p = Projectile(f, 106, 40, 40, 48, 40, 15);
        world.Projectiles.Add(p.EntityId, p); var processor = Processor(f, world);
        var life = f.Player.Life; ulong tick = 0;
        while (world.Projectiles.ContainsKey(p.EntityId) && p.Phase != AuthoritativeProjectilePhase.Impact)
            { Assert.True(tick < 40); processor.AdvanceTick(++tick, [f.Player]); }
        if (wall) { Assert.Empty(world.Projectiles); Assert.Equal(life, f.Player.Life); return; }
        Assert.Equal(960, life - f.Player.Life); Assert.Equal(8U, p.RemainingTicks);
        var animation = p.CaptureNativeAnimation()!;
        Assert.Equal((int)NativeMissileGraphic.Lightning, animation.Graphic); Assert.Equal(8, animation.LightRadius);
        var hitLife = f.Player.Life;
        for (var update = 0; update < 8; update++) processor.AdvanceTick(++tick, [f.Player]);
        Assert.Empty(world.Projectiles); Assert.Equal(hitLife, f.Player.Life);
    }

    [Theory]
    [InlineData(DiabloDifficulty.Normal, 640)]
    [InlineData(DiabloDifficulty.Nightmare, 1536)]
    [InlineData(DiabloDifficulty.Hell, 2944)]
    public void FireballBlastCannotHitThroughASolidWallButHitsAnExposedAdjacentCell(DiabloDifficulty difficulty, int expectedDamage)
    {
        var f = NativeHellMonsterAiTests.Fixture(108);
        f.Player.PositionX = 44; f.Player.PositionY = 40;
        var exposed = DiabloPlayerTemplate.CreateDefault(0, 128000, 0, 5).CreatePlayer();
        exposed.EntityId = 8; exposed.PositionX = 43; exposed.PositionY = 41;
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112,
            fallbackBlockedCells: [40 * 112 + 43], fallbackMissileBlockedCells: [40 * 112 + 43]);
        var p = Projectile(f, 108, 40, 40, 48, 40, 10);
        world.Projectiles.Add(p.EntityId, p); var processor = Processor(f, world, difficulty);
        var behindLife = f.Player.Life; var exposedLife = exposed.Life;
        for (ulong tick = 1; tick <= 20 && p.Phase != AuthoritativeProjectilePhase.Impact; tick++)
            processor.AdvanceTick(tick, [f.Player, exposed]);
        Assert.Equal(AuthoritativeProjectilePhase.Impact, p.Phase); Assert.Equal(14U, p.RemainingTicks);
        Assert.Equal((43, 40), (p.PositionX, p.PositionY));
        Assert.Equal(behindLife, f.Player.Life); Assert.Equal(expectedDamage, exposedLife - exposed.Life);
        p.NativeMonsterMissile!.ValidateShape(p);
    }

    [Theory]
    [InlineData(DiabloDifficulty.Normal, 20)]
    [InlineData(DiabloDifficulty.Nightmare, 48)]
    [InlineData(DiabloDifficulty.Hell, 92)]
    public void CounselorLightningScalesDamageWithoutChangingItsFrozenBaseSource(DiabloDifficulty difficulty, int expectedDamage)
    {
        var f = NativeHellMonsterAiTests.Fixture(107); f.Player.PositionX = f.Player.PositionY = 60;
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112);
        var velocity = DeterministicGridVelocity.CalculateNative(40, 40, 48, 40, 32);
        var p = new AuthoritativeProjectile(1000, 900, f.Player.EntityId, f.Missile!.SpellId, 5, 40, 40, 48, 40,
            10, AuthoritativeDamageType.Lightning, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.Lightning, NativeMissileId = "LightningControl", Speed = 32,
            VelocityX = velocity.X, VelocityY = velocity.Y, ImpactLifetime = 0,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.LightningControl, f.Target)
                with { SourceMinimumDamage = 10, SourceMaximumDamage = 10 },
        };
        world.Projectiles.Add(p.EntityId, p); var processor = Processor(f, world, difficulty);
        for (ulong tick = 1; tick <= 8 && world.Projectiles.Count == 1; tick++) processor.AdvanceTick(tick, [f.Player]);
        var segment = Assert.Single(world.Projectiles.Values, projectile => projectile.Behavior == AuthoritativeProjectileBehavior.LightningSegment);
        Assert.Equal(expectedDamage, segment.Damage);
        Assert.Equal(10, segment.NativeMonsterMissile!.SourceMinimumDamage);
        Assert.Equal(10, segment.NativeMonsterMissile.SourceMaximumDamage);
    }

    private static DiabloCombatCommandProcessor Processor(NativeMonsterAnimationFixture f, DiabloWorldState world,
        DiabloDifficulty difficulty = DiabloDifficulty.Normal)
        => new(world, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(1), difficulty: difficulty);

    private static AuthoritativeProjectile Projectile(NativeMonsterAnimationFixture f, int type, int x, int y, int tx, int ty, int damage)
    {
        var kind = type switch { 105 => AuthoritativeNativeMonsterMissileKind.Firebolt,
            106 => AuthoritativeNativeMonsterMissileKind.ChargedBolt, _ => AuthoritativeNativeMonsterMissileKind.Fireball };
        var speed = type == 105 ? 26 : type == 106 ? 8 : 16;
        var v = DeterministicGridVelocity.CalculateNative(x, y, tx, ty, speed);
        return new(1000, 900, f.Player.EntityId, f.Missile!.SpellId, 5, x, y, tx, ty, damage,
            type == 106 ? AuthoritativeDamageType.Lightning : AuthoritativeDamageType.Fire, 0, 256) {
            NativeMissileId = kind.ToString(), NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(kind, f.Target) with {
                SourceMonsterLevel = 33, SourceMinimumDamage = 10, SourceMaximumDamage = 10,
            },
            Behavior = type == 105 ? AuthoritativeProjectileBehavior.Firebolt
                : type == 106 ? AuthoritativeProjectileBehavior.MonsterChargedBolt : AuthoritativeProjectileBehavior.Fireball,
            Speed = speed, ImpactLifetime = 0, VelocityX = v.X, VelocityY = v.Y,
            PathIndex = type == 106 ? 1 : 0,
            OriginalDirection = (int)DeterministicGridDirections.Toward(x, y, tx, ty),
        };
    }
}
