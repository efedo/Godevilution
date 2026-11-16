using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Native mode, LineClear, controller/segment and signed-grid boundaries from monsters.cpp/missiles.cpp/players.cpp. */
public sealed class NativeCavesMonsterBoundaryTests
{
    [Fact]
    public void ChargingSnakeCannotBeHitByPlayerMelee()
    {
        var f = Snake();
        var life = f.Target.HitPointsQ6;
        var result = Processor(f).Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1);
        Assert.False(result.Succeeded);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, result.Failure);
        Assert.Equal(life, f.Target.HitPointsQ6);
        Assert.True(f.Target.NativeAiVars!.Charging);
    }

    [Fact]
    public void StoneCurseFizzlesAgainstChargingSnakeWithoutSpendingItsSource()
    {
        var f = Snake();
        var spell = f.NativeWorld.Spells.Definitions.Single(value => value.ProjectileBehavior == AuthoritativeProjectileBehavior.StoneCurse);
        f.Player.MemorizedSpells.Add(new(spell.SpellId, 3));
        f.Player.BaseManaMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Mana = f.Player.ManaMaximum;
        var mana = f.Player.Mana;
        var result = Processor(f).Execute(f.Player,
            new DiabloCastIntent(spell.SpellId, f.Target.EntityId, 40, 40, DiabloCastSourceKind.MemorizedSpell), 1);
        Assert.True(result.Succeeded); // AddStoneCurse fizzles; it does not reject the cast command.
        Assert.False(f.Target.IsPetrified);
        Assert.Empty(f.Simulation.WorldState.Projectiles);
        Assert.Equal(mana, f.Player.Mana);
        Assert.True(f.Target.NativeAiVars!.Charging);
    }

    [Fact]
    public void RhinoStopsWhenItsMonsterModeIsNoLongerCharge()
    {
        var f = Snake();
        var p = Charge(f);
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        f.Target.IsPetrified = true;
        f.Player.PositionX = 60; f.Player.PositionY = 40;
        var position = (f.Target.PositionX, f.Target.PositionY);
        for (ulong tick = 1; tick <= 3; tick++) Processor(f).AdvanceTick(tick, [f.Player]);
        Assert.Equal(position, (f.Target.PositionX, f.Target.PositionY));
        Assert.True(f.Target.IsPetrified); Assert.False(f.Target.NativeAiVars!.Charging);
        Assert.DoesNotContain(f.Simulation.WorldState.Projectiles.Values, value => value.NativeMissileId == "Rhino");
    }

    [Theory]
    [InlineData(89, 41, 40, false)] [InlineData(89, 41, 41, true)]
    [InlineData(85, 41, 40, false)] [InlineData(85, 41, 41, true)]
    public void SnakeAndMegaUseTheNativeNormalizedLineClearTie(int type, int blockX, int blockY, bool clear)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type);
        f.Target.ApplyKnockback(42, 41); f.Player.PositionX = 40; f.Player.PositionY = 40;
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112, blockedCells: [blockY * 112 + blockX], missileBlockedCells: [blockY * 112 + blockX]));
        var world = new DiabloWorldState(geometry, combatTargets: [f.Target]);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100),
            new DeterministicLegacyRandom(2588), monsterMissiles: new([f.Missile!]));
        if (type == 85) {
            f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { GoalVar3 = 4 });
            f.Target.RestoreActiveForTicks(1); // Mega stays in Normal and GoalVar3 forces the native ranged branch.
        }
        processor.AdvanceTick(1, [f.Player]);
        if (type == 89) Assert.Equal(clear, f.Target.NativeAiVars is { Charging: true } or { Var1: 14 });
        else Assert.Equal(clear, f.Target.NativeMeleeCursor?.RangedMissile == "InfernoControl");
    }

    [Theory]
    [InlineData(40, 40, 42, 40)] [InlineData(42, 40, 40, 40)]
    [InlineData(40, 40, 40, 42)] [InlineData(40, 42, 40, 40)]
    public void SnakeLineClearDoesNotTreatItsOccupiedEndpointAsAnInteriorBlocker(int x, int y, int ex, int ey)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 89);
        f.Target.ApplyKnockback(x, y); f.Player.PositionX = ex; f.Player.PositionY = ey;
        f.Simulation.AdvanceTick(1, [f.Player]);
        Assert.True(f.Target.NativeAiVars!.Charging);
    }

    [Theory]
    [InlineData(76)] [InlineData(85)]
    public void ControllerCreatesACollidingChildAtABarrelWithTheNativeRandomDraws(int type)
    {
        var source = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true);
        var f = new NativeShrineTestFixture(5, 0, nativeObjectType: 57);
        var barrel = f.Simulation.WorldState.Objects[NativeShrineTestFixture.ShrineEntityId];
        var kind = type == 76 ? AuthoritativeNativeMonsterMissileKind.ThinLightningControl : AuthoritativeNativeMonsterMissileKind.InfernoControl;
        var state = AuthoritativeNativeMonsterMissileState.Create(kind, source.Target);
        var velocity = DeterministicGridVelocity.CalculateNative(49, 50, 55, 50, 32);
        var p = new AuthoritativeProjectile(1000, source.Target.EntityId, 0, source.Missile!.SpellId,
            5, 49, 50, 55, 50, 0, source.Missile.DamageType!.Value, 0, 256) {
            Behavior = source.Missile.ProjectileBehavior, NativeMissileId = state.MissileId,
            NativeMonsterMissile = state, NativePresentationInitialFrame = type == 76 ? 0 : null,
            Speed = 32, VelocityX = velocity.X, VelocityY = velocity.Y, ImpactLifetime = 0,
        };
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var random = new DeterministicLegacyRandom(2588);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.Spells, new(10, 1, 100), random);
        var player = source.Player; player.PositionX = 80; player.PositionY = 80;
        var updates = 0;
        for (ulong tick = 1; tick <= 6 && p.PositionX != barrel.PositionX; tick++) { processor.AdvanceTick(tick, [player]); updates++; }
        Assert.Equal((barrel.PositionX, barrel.PositionY), (p.PositionX, p.PositionY));
        Assert.False(barrel.Destroyed); Assert.False(barrel.Activated); // BreakObjectMissile breaks cruxes, never barrels.
        var expected = new DeterministicLegacyRandom(2588);
        for (var tick = 0; tick < updates; tick++)
            if (type == 76) expected.RandomIntBetween(state.SourceMinimumDamage, state.SourceMaximumDamage);
        if (type == 76) expected.RandomIntBetween(1, 8); // AddLightning child animation frame.
        else expected.RandomIntBetween(state.SourceMinimumDamage, state.SourceMaximumDamage); // AddInferno child damage.
        Assert.Equal(expected.State, random.State);
        // A blocking object consumes a child, not the controller. Native continues producing segments beyond it.
        Assert.Same(p, Assert.Single(f.Simulation.WorldState.Projectiles.Values));
        Assert.Equal(type == 76 ? 256U - (uint)(2 * updates) : 256U - (uint)updates, p.RemainingTicks);
    }

    [Theory]
    [InlineData(AuthoritativeDamageType.Fire, 0, false)] [InlineData(AuthoritativeDamageType.Fire, 75, false)]
    [InlineData(AuthoritativeDamageType.Fire, 100, true)] [InlineData(AuthoritativeDamageType.Lightning, 0, false)]
    [InlineData(AuthoritativeDamageType.Lightning, 75, false)] [InlineData(AuthoritativeDamageType.Lightning, 100, true)]
    public void SnakeChargeProbesAvoidOnlyWallsItIsNotImmuneTo(AuthoritativeDamageType damage, int resistance, bool safe)
    {
        var f = Snake();
        f.Player.PositionX = 60; f.Player.PositionY = 40;
        if (damage == AuthoritativeDamageType.Fire) f.Target.FireResistance = resistance;
        else f.Target.LightningResistance = resistance;
        f.Simulation.WorldState.Projectiles.Add(900, new(900, f.Player.EntityId, 0, 1, 5, 41, 40, 41, 40, 0, damage, 0, 100) {
            Behavior = AuthoritativeProjectileBehavior.FireWallSegment,
        });
        var p = Charge(f); f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var advanced = false;
        var processor = Processor(f);
        for (ulong tick = 1; tick <= 8 && f.Target.NativeAiVars!.Charging; tick++) {
            processor.AdvanceTick(tick, [f.Player]);
            advanced |= f.Target.PositionX > 40;
        }
        Assert.Equal(safe, advanced);
    }

    [Theory]
    [InlineData(false, false)] [InlineData(false, true)] [InlineData(true, true)]
    public void ChargeCollisionUsesPositivePlayerMarkersAndTheNativeZeroDamageFloor(bool futureTile, bool walking)
    {
        var f = Snake();
        f.Player.PositionX = 41; f.Player.PositionY = futureTile ? 39 : 40;
        if (walking) {
            f.Player.CurrentAction = new(DiabloPlayerActionKind.Move, 0, 100, 101, 102) {
                DirectionX = futureTile ? 0 : 1, DirectionY = futureTile ? 1 : 0,
            };
            f.Player.CombatMode = DiabloPlayerCombatMode.WalkSideways;
        }
        var p = Charge(f);
        // The previous native charge update reached the approach half-tile. The next one-step tile is (41,40),
        // so MissToMonst tests that tile, rather than stopping earlier on its two-step lookahead.
        p.TraveledX = p.VelocityX; p.TraveledY = p.VelocityY; p.PathTicks = 1;
        p.NativeMonsterMissile = p.NativeMonsterMissile! with { MissileDistance = 1 };
        f.Simulation.WorldState.Projectiles.Add(p.EntityId, p);
        var life = f.Player.Life;
        var processor = Processor(f);
        for (ulong tick = 1; tick <= 6 && f.Simulation.WorldState.Projectiles.ContainsKey(p.EntityId); tick++)
            processor.AdvanceTick(tick, [f.Player]);
        Assert.Equal(futureTile ? 0 : 64, life - f.Player.Life);
    }

    private static NativeMonsterAnimationFixture Snake()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 89, combatStats: true);
        f.Player.PositionX = 41; f.Player.PositionY = 40;
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { Charging = true });
        return f;
    }

    private static DiabloCombatCommandProcessor Processor(NativeMonsterAnimationFixture f)
        => new(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), new DeterministicLegacyRandom(2588),
            monsterMissiles: new([f.Missile!]));

    private static AuthoritativeProjectile Charge(NativeMonsterAnimationFixture f)
    {
        var velocity = DeterministicGridVelocity.CalculateNative(40, 40, 60, 40, 18);
        return new(1000, f.Target.EntityId, f.Player.EntityId, f.Missile!.SpellId,
            5, 40, 40, 60, 40, 0, AuthoritativeDamageType.Physical, 0, 256) {
            Behavior = AuthoritativeProjectileBehavior.SnakeCharge, NativeMissileId = "Rhino",
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Rhino, f.Target),
            Speed = 18, VelocityX = velocity.X, VelocityY = velocity.Y, ImpactLifetime = 0, OriginalDirection = 3,
        };
    }
}
