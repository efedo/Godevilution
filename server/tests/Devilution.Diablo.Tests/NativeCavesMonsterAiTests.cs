using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeCavesMonsterAiTests
{
    [Theory]
    [InlineData(76, "ThinLightningControl", "ThinLightning")]
    [InlineData(85, "InfernoControl", "Inferno")]
    [InlineData(89, "Rhino", "Rhino")]
    [InlineData(101, "BloodStar", "BloodStarExplosion")]
    public void NativeProfileOwnsItsAnimationAndMissileUntilExpiry(int type, string controller, string effect)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true);
        f.Player.PositionX = type == 89 ? 42 : 45; f.Player.PositionY = 40;
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        var seen = new HashSet<string>();
        for (ulong tick = 1; tick <= 300; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            foreach (var projectile in f.Simulation.WorldState.Projectiles.Values) {
                var state = Assert.IsType<AuthoritativeNativeMonsterMissileState>(projectile.NativeMonsterMissile);
                state.ValidateShape(projectile);
                seen.Add(state.Kind.ToString());
            }
        }
        Assert.Contains(controller, seen); Assert.Contains(effect, seen);
        Assert.NotNull(f.Target.NativeAiVars);
        // The compatibility controllers carry their own delays/movement counters. Native-profile play bypasses them.
        Assert.Equal(0, f.Target.SnakeDelayTicks); Assert.Equal(0, f.Target.MegaDelayTicks);
    }

    [Theory]
    [InlineData(44, 47, "BloodStar", "BloodStarExplosion", "BloodStarExplosion", 7)]
    public void UniqueAiOverridesKeepTheNativeBaseTypesMissileGraphics(int type, int uniqueId,
        string controller, string missileId, string effect, int frames)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, nativeUniqueId: uniqueId, combatStats: true);
        f.Player.PositionX = 50; f.Player.PositionY = 40;
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        var seenController = false; var seenEffect = false;
        for (ulong tick = 1; tick <= 300; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            foreach (var p in f.Simulation.WorldState.Projectiles.Values) {
                var state = Assert.IsType<AuthoritativeNativeMonsterMissileState>(p.NativeMonsterMissile);
                state.ValidateShape(p);
                seenController |= state.Kind.ToString() == controller;
                if (state.Kind.ToString() != effect) continue;
                seenEffect = true;
                Assert.Equal(type, state.SourceNativeTypeId);
                Assert.Equal(missileId, p.NativeMissileId);
                Assert.Equal(frames, p.CaptureNativeAnimation()!.FrameCount);
            }
        }
        Assert.True(seenController); Assert.True(seenEffect);
    }

    [Theory]
    [InlineData(69, 56)] [InlineData(73, 57)] [InlineData(70, 58)] [InlineData(71, 71)]
    public void NativeStormUniqueOverridesWithEffectFrameZeroNeverReleaseAMissile(int type, int uniqueId)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, nativeUniqueId: uniqueId, combatStats: true);
        f.Player.PositionX = 50; f.Player.PositionY = 40;
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        Assert.Equal("Storm", f.Target.NativeAi);
        Assert.Equal(0, f.Target.NativeInitialization!.SpecialAttackEffectFrame);
        for (ulong tick = 1; tick <= 300; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            Assert.Empty(f.Simulation.WorldState.Projectiles);
        }
        Assert.NotNull(f.Target.NativeAiVars);
    }

    [Theory]
    [InlineData(3U, false)]
    [InlineData(4U, true)]
    [InlineData(6U, true)]
    public void ArmedDeathspitReleasesAfterItsOnlyTargetDies(uint replayVersion, bool releases)
    {
        var f = new NativeMonsterAnimationFixture(level: 6, nativeType: 46, nativeUniqueId: 42, combatStats: true);
        Assert.Equal("AcidUnique", f.Target.NativeAi);
        (f.Player.PositionX, f.Player.PositionY) = (50, 40);
        var random = new DeterministicLegacyRandom(2588);
        var expected = new DeterministicLegacyRandom(random.State);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), random,
            monsterMissiles: new AuthoritativeMonsterMissileCatalog([f.Missile!])) { SoundRandomReplayVersion = replayVersion };
        processor.AdvanceTick(1, [f.Player]);
        Assert.True(f.Target.NativeMeleeCursor is { RangedMissile: "Acid", UsesSpecialAttack: true });
        Assert.Empty(f.Simulation.WorldState.Projectiles);
        Assert.Equal(expected.State, random.State);

        // ProcessMonsters still updates enemyPosition from the dead player's future tile.
        (f.Player.PositionX, f.Player.PositionY) = (49, 43);
        f.Player.Life = 0;
        f.Player.CombatMode = DiabloPlayerCombatMode.Death;
        for (ulong tick = 2; tick <= 64 && f.Target.NativeMeleeCursor is not null; tick++)
            processor.AdvanceTick(tick, [f.Player]);
        Assert.Null(f.Target.NativeMeleeCursor);
        if (releases) {
            var acid = Assert.Single(f.Simulation.WorldState.Projectiles.Values);
            Assert.Equal(AuthoritativeNativeMonsterMissileKind.Acid, acid.NativeMonsterMissile?.Kind);
            Assert.Equal((f.Player.EntityId, 49, 43), (acid.TargetEntityId, acid.TargetX, acid.TargetY));
            expected.GenerateRnd(2); // AddMissile: Acid cast sound.
            Assert.Equal(expected.RandomIntBetween(f.Target.MinDamage, f.Target.MaxDamage), acid.Damage);
            expected.GenerateRnd(2); // MonsterRangedSpecialAttack: special sound.
        } else {
            Assert.Empty(f.Simulation.WorldState.Projectiles);
        }
        Assert.Equal(expected.State, random.State);
    }

    [Theory]
    [InlineData(5U, false)]
    [InlineData(6U, true)]
    public void ArmedDeathspitFollowsItsSelectedPlayerWhileAnotherPlayerMovesCloser(uint replayVersion, bool retainsEnemy)
    {
        var f = new NativeMonsterAnimationFixture(6, nativeType: 46, nativeUniqueId: 42, combatStats: true, mode: DiabloGameMode.Multiplayer);
        (f.Player.PositionX, f.Player.PositionY) = (50, 40);
        var closer = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 6).CreatePlayer();
        (closer.EntityId, closer.PositionX, closer.PositionY) = (8U, 55, 42);
        AuthoritativePlayerState[] players = [f.Player, closer];
        var random = new DeterministicLegacyRandom(2588);
        var expected = new DeterministicLegacyRandom(random.State);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), random,
            monsterMissiles: new AuthoritativeMonsterMissileCatalog([f.Missile!])) { SoundRandomReplayVersion = replayVersion };

        processor.AdvanceTick(1, players);
        Assert.Equal(new AuthoritativeNativeRangedAim(f.Player.EntityId, 50, 40), f.Target.NativeMeleeCursor?.RangedAim);
        (f.Player.PositionX, f.Player.PositionY) = (51, 43);
        (closer.PositionX, closer.PositionY) = (45, 40);

        for (ulong tick = 2; tick <= 64 && f.Simulation.WorldState.Projectiles.Count == 0; tick++)
            processor.AdvanceTick(tick, players);
        var missile = Assert.Single(f.Simulation.WorldState.Projectiles.Values);
        Assert.Equal(AuthoritativeNativeMonsterMissileKind.Acid, missile.NativeMonsterMissile?.Kind);
        Assert.Equal(retainsEnemy ? (f.Player.EntityId, 51, 43) : (closer.EntityId, 45, 40),
            (missile.TargetEntityId, missile.TargetX, missile.TargetY));
        expected.GenerateRnd(2); // Acid cast sound.
        Assert.Equal(expected.RandomIntBetween(f.Target.MinDamage, f.Target.MaxDamage), missile.Damage);
        expected.GenerateRnd(2); // Ranged special sound.
        Assert.Equal(expected.State, random.State);
    }

    [Fact]
    public void MegaReleasesOnceAndHoldsTheNativeSpecialEffectFrameForFourteenUpdates()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 85);
        DiabloCombatCommandProcessor.BeginNativeRangedAttack(f.Target, "InfernoControl", 0, true);
        var releases = 0; var held = 0; var updates = 0;
        while (f.Target.NativeMeleeCursor is { } before) {
            Assert.True(updates++ < 32);
            var step = DiabloCombatCommandProcessor.AdvanceNativeMelee(f.Target);
            if (step.EffectFrame) releases++;
            if (f.Target.NativeMeleeCursor?.SpecialHoldTicks is > 0 and < 15) {
                held++;
                var cursor = Assert.Single(f.Capture().Monsters).Animation!;
                Assert.Equal(AuthoritativeMonsterGraphic.Special, cursor.Graphic);
                Assert.Equal(0, cursor.TicksPerFrame);
                Assert.Equal(f.Target.NativeInitialization!.SpecialAttackEffectFrame - 1, cursor.Frame);
            }
        }
        Assert.Equal(1, releases); Assert.Equal(14, held);
        Assert.Equal(f.Target.NativeInitialization!.NativeSpecialAttackFrameCount + 14, updates);
    }

    [Fact]
    public void DelayedNativeInfernoKeepsItsLightAtTheParentStartUntilVar2Expires()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 85);
        var p = new AuthoritativeProjectile(1000, f.Target.EntityId, 0, f.Missile!.SpellId,
            5, 42, 40, 40, 40, 1, AuthoritativeDamageType.Fire, 0, 25) {
            Behavior = AuthoritativeProjectileBehavior.InfernoSegment, NativeMissileId = "Inferno", ImpactLifetime = 0,
            StartX = 40, StartY = 40, TraveledX = 64 << 16, TraveledY = 32 << 16,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Inferno, f.Target),
        };
        Assert.Equal((1, -16, 0), Light());
        for (ulong tick = 1; tick <= 5; tick++) {
            p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; p.NativePresentation.AfterProcess(p, tick);
            Assert.Equal(tick < 5 ? (1, -16, 0) : (4, 0, 0), Light());
        }
        (int Radius, int X, int Y) Light() {
            var animation = p.CaptureNativeAnimation()!;
            return (animation.LightRadius, animation.LightOffsetX, animation.LightOffsetY);
        }
    }

    [Fact]
    public void SnakeChargeIgnoresThePlayerGridMarkerClearedByDeath()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 89, combatStats: true);
        f.Player.PositionX = 42; f.Player.PositionY = 40;
        var dead = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 5).CreatePlayer();
        dead.EntityId = 8; dead.PositionX = 41; dead.PositionY = 40; dead.Life = 0; dead.CombatMode = DiabloPlayerCombatMode.Death;
        f.Simulation.AdvanceTick(1, [f.Player, dead]);
        Assert.True(f.Target.NativeAiVars!.Charging);
        Assert.Equal(AuthoritativeNativeMonsterMissileKind.Rhino, Assert.Single(f.Simulation.WorldState.Projectiles.Values).NativeMonsterMissile!.Kind);
    }

    [Fact]
    public void HardHitCancelsTheSnakeChargeAndItsMissileCannotKeepMovingTheRecoveringActor()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 89, combatStats: true);
        f.Player.PositionX = 42; f.Player.PositionY = 40;
        f.Simulation.AdvanceTick(1, [f.Player]);
        Assert.True(f.Target.NativeAiVars!.Charging);
        Assert.Single(f.Simulation.WorldState.Projectiles);
        var position = (f.Target.PositionX, f.Target.PositionY);
        DiabloCombatCommandProcessor.BeginNativeHitRecovery(f.Target);
        Assert.False(f.Target.NativeAiVars.Charging);
        f.Simulation.AdvanceTick(2, [f.Player]);
        Assert.Empty(f.Simulation.WorldState.Projectiles);
        Assert.Equal(position, (f.Target.PositionX, f.Target.PositionY));
        Assert.True(f.Target.NativeMeleeCursor!.HitRecovery);
    }

    [Fact]
    public void SnakeDirectionAndMegaGoalStateAreBoundedAndOlderStateDefaultsStayNeutral()
    {
        var snake = new NativeMonsterAnimationFixture(nativeType: 89).Target;
        snake.RestoreNativeAiVars(new(0, 0, false, 1, 5, 7) { Charging = true });
        Assert.Throws<InvalidDataException>(() => snake.RestoreNativeAiVars(new(0, 0, false, 1, 5, 8)));
        var mega = new NativeMonsterAnimationFixture(nativeType: 85).Target;
        mega.RestoreNativeAiVars(new(0, 0, false, 4, 4, 1) { GoalVar3 = 4 });
        Assert.Throws<InvalidDataException>(() => mega.RestoreNativeAiVars(new(0, 0, false, 4, 4, 2)));
        Assert.Throws<InvalidDataException>(() => mega.RestoreNativeAiVars(new(0, 0, false, 4, 4, 1) { Charging = true }));
        Assert.Equal(0, new AuthoritativeNativeAiVars(0, 0, false, 1, 0, 0).GoalVar3);
    }
}
