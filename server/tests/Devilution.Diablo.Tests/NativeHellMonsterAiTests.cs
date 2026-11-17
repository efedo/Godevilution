using Devilution.Domain;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeHellMonsterAiTests
{
    [Theory] [InlineData(13)] [InlineData(14)] [InlineData(15)] [InlineData(16)]
    public void HellActorTimingRemainsAdmittedAfterPopulationAndRoutingAreInstalled(int depth)
    {
        var f = Fixture(105);
        var native = f.Target.NativeInitialization! with {
            CatacombsDepth = depth, Binding = f.Target.NativeInitialization.Binding with { LevelId = (uint)depth },
        };
        native.Validate();
        Assert.True(native.IsDungeonMonster);
        Assert.True(NativeDungeonFamilies.Hell.Available);
    }

    [Theory]
    [InlineData(105, AuthoritativeNativeMonsterMissileKind.Firebolt)]
    [InlineData(106, AuthoritativeNativeMonsterMissileKind.ChargedBolt)]
    [InlineData(107, AuthoritativeNativeMonsterMissileKind.LightningControl)]
    [InlineData(108, AuthoritativeNativeMonsterMissileKind.Fireball)]
    public void NativeCounselorsReleaseTheirIntelligenceSelectedMissile(int type, AuthoritativeNativeMonsterMissileKind kind)
    {
        var f = Fixture(type);
        f.Player.PositionX = 45;
        for (ulong tick = 1; tick <= 300 && !f.Simulation.WorldState.Projectiles.Values.Any(p => p.NativeMonsterMissile?.Kind == kind); tick++)
            f.Simulation.AdvanceTick(tick, [f.Player]);
        var shots = f.Simulation.WorldState.Projectiles.Values.Where(p => p.NativeMonsterMissile?.Kind == kind).ToArray();
        Assert.NotEmpty(shots);
        if (kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt) Assert.Equal(3, shots.Length);
        foreach (var shot in shots) { shot.NativeMonsterMissile!.ValidateShape(shot); Assert.NotNull(shot.CaptureNativeAnimation()); }
        Assert.NotNull(f.Target.NativeAiVars);
        Assert.Equal(0, f.Target.CounselorDelayTicks);
        Assert.Equal(0, f.Target.CounselorRetreatTicks);
    }

    [Theory] [InlineData(105, 2)] [InlineData(106, 2)] [InlineData(107, 2)] [InlineData(108, 2)]
    [InlineData(105, 4)] [InlineData(106, 4)] [InlineData(107, 4)] [InlineData(108, 4)]
    public void NonNormalCounselorGoalsRejectRealPlayerMeleeBeforeDrawingHitRandomness(int type, int goal)
    {
        var f = Fixture(type);
        f.Player.PositionX = 41;
        f.Target.RestoreNativeAiVars(new(0, 0, false, goal, 0, 0));
        var random = new DeterministicLegacyRandom(2588);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), random);
        var hp = f.Target.HitPointsQ6;
        var result = processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1);
        Assert.False(result.Succeeded); Assert.Equal(DiabloRuleFailure.InvalidTarget, result.Failure);
        Assert.Equal(hp, f.Target.HitPointsQ6); Assert.Equal(2588U, random.State);
    }

    [Theory] [InlineData(105)] [InlineData(106)] [InlineData(107)] [InlineData(108)]
    public void WoundedCounselorUsesFourAdjacentRetreatWalksThenReverseFadeIn(int type)
    {
        var f = Fixture(type); f.Player.PositionX = 41;
        f.Target.RestoreHitPointsQ6(f.Target.MaxHitPointsQ6 / 4, f.Target.MaxHitPointsQ6);
        var last = (X: f.Target.PositionX, Y: f.Target.PositionY);
        var moves = 0; var fadedOut = false; var seenHidden = false; var reverseFrames = new List<int>();
        for (ulong tick = 1; tick <= 200; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            var tile = (X: f.Target.PositionX, Y: f.Target.PositionY);
            if (tile != last) {
                Assert.Equal(1, Math.Max(Math.Abs(tile.X - last.X), Math.Abs(tile.Y - last.Y)));
                moves++; last = tile;
            }
            fadedOut |= f.Target.NativeMeleeCursor?.Fade == AuthoritativeNativeFade.Out;
            seenHidden |= f.Target.SneakHidden;
            if (f.Target.NativeMeleeCursor?.Fade != AuthoritativeNativeFade.In) continue;
            var animation = f.Simulation.WorldState.CaptureNativeMonsterAnimation(f.Target, tick)!;
            Assert.True(animation.Reverse); Assert.False(f.Target.SneakHidden);
            reverseFrames.Add(animation.Frame);
            if (animation.Frame == 0) break;
        }
        Assert.True(fadedOut); Assert.True(seenHidden); Assert.Equal(4, moves);
        Assert.Equal(Enumerable.Range(0, f.Target.NativeInitialization!.NativeSpecialAttackFrameCount - 1).Reverse(), reverseFrames);
        Assert.Equal(1, f.Target.NativeAiVars!.Goal); Assert.Equal(5, f.Target.NativeAiVars.GoalVar1);
    }

    [Theory] [InlineData(105)] [InlineData(106)] [InlineData(107)] [InlineData(108)]
    public void AdjacentFlashOwnsTwoNineteenTickLayersWithNativeDamageUnits(int type)
    {
        var f = Fixture(type); f.Player.PositionX = 41;
        for (ulong tick = 1; tick <= 100 && f.Simulation.WorldState.Projectiles.Count == 0; tick++)
            f.Simulation.AdvanceTick(tick, [f.Player]);
        Assert.Equal("Null", f.Target.NativeMeleeCursor!.RangedMissile);
        var shots = f.Simulation.WorldState.Projectiles.Values.ToArray();
        Assert.Equal(2, shots.Length);
        Assert.Equal(new[] { 2 * f.Target.MonsterLevel, 4 }, shots.Select(p => p.Damage));
        Assert.All(shots, p => { Assert.Equal(18U, p.RemainingTicks); p.NativeMonsterMissile!.ValidateShape(p); });
    }

    [Fact]
    public void AnUnseenCounselorRetreatsFromItsRememberedEnemyTile()
    {
        var f = Fixture(105); f.Player.PositionX = 60; f.Player.PositionY = 60;
        f.Target.SetSneakHidden(true); f.Target.RestoreActiveForTicks(255);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 2, 0, 0) { LastSeenEnemy = new(60, 40) });
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new(5, 112, 112, blockedCells: [0]));
        var world = new DiabloWorldState(geometry, combatTargets: [f.Target]);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100),
            new DeterministicLegacyRandom(2588), monsterMissiles: new([f.Missile!]));
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal((39, 40), (f.Target.FuturePositionX, f.Target.FuturePositionY));
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(60, 40), f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Throws<InvalidDataException>(() => f.Target.RestoreNativeAiVars(f.Target.NativeAiVars with { LastSeenEnemy = new(112, 40) }));
    }

    [Fact]
    public void LastSeenEnemyUpdatesDuringFadeAndSurvivesLossOfVisibilityBeforeTheFadeEnds()
    {
        var f = Fixture(105); f.Player.PositionX = 41;
        f.Target.RestoreHitPointsQ6(f.Target.MaxHitPointsQ6 / 4, f.Target.MaxHitPointsQ6);
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new(5, 112, 112, blockedCells: [0]));
        var world = new DiabloWorldState(geometry, combatTargets: [f.Target]);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100),
            new DeterministicLegacyRandom(2588), monsterMissiles: new([f.Missile!]));
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(AuthoritativeNativeFade.Out, f.Target.NativeMeleeCursor!.Fade);
        f.Player.PositionY = 39; processor.AdvanceTick(2, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(41, 39), f.Target.NativeAiVars!.LastSeenEnemy);
        f.Player.PositionX = f.Player.PositionY = 70;
        for (ulong tick = 3; tick <= 30 && !f.Target.IsMoving; tick++) processor.AdvanceTick(tick, [f.Player]);
        Assert.True(f.Target.IsMoving);
        Assert.Equal((39, 41), (f.Target.FuturePositionX, f.Target.FuturePositionY));
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(41, 39), f.Target.NativeAiVars!.LastSeenEnemy);
    }

    [Theory] [InlineData(105)] [InlineData(106)] [InlineData(107)] [InlineData(108)]
    public void PetrifiedCounselorRemembersVisibleEnemyMovementBeforeAnUnseenRetreat(int type)
    {
        // Native ProcessMonsters updates position.last before the Petrified mode stops AI.
        var f = Fixture(type); f.Player.PositionX = 41;
        f.Target.IsPetrified = true; f.Target.SetSneakHidden(true); f.Target.RestoreActiveForTicks(255);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 2, 0, 0) { LastSeenEnemy = new(60, 40) });
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new(5, 112, 112, blockedCells: [0]));
        var world = new DiabloWorldState(geometry, combatTargets: [f.Target]);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells, new(10, 1, 100),
            new DeterministicLegacyRandom(2588), monsterMissiles: new([f.Missile!]));
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(41, 40), f.Target.NativeAiVars!.LastSeenEnemy);
        f.Player.PositionX = 40; f.Player.PositionY = 39;
        processor.AdvanceTick(2, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, 39), f.Target.NativeAiVars!.LastSeenEnemy);
        f.Player.PositionX = f.Player.PositionY = 70;
        processor.AdvanceTick(3, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, 39), f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Equal((40, 40), (f.Target.PositionX, f.Target.PositionY));
        f.Target.IsPetrified = false;
        processor.AdvanceTick(4, [f.Player]);
        Assert.Equal((40, 41), (f.Target.FuturePositionX, f.Target.FuturePositionY));
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, 39), f.Target.NativeAiVars!.LastSeenEnemy);
    }

    internal static NativeMonsterAnimationFixture Fixture(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, combatStats: true, exactNativeStats: true);
        f.Player.PositionY = 40;
        f.Player.BaseLifeMaximum = 128000; f.Player.RecalculateEquipmentResources(); f.Player.Life = 128000;
        return f;
    }
}
