using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterAnimationProjectionTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public void NewMonsterAnimProjectsTheNativeAttackOrHitSheetOnEveryTick(bool hit, bool special, bool ranged)
    {
        var fixture = new NativeMonsterAnimationFixture();
        var target = fixture.Target;
        if (hit) DiabloCombatCommandProcessor.BeginNativeHitRecovery(target);
        else if (ranged) DiabloCombatCommandProcessor.BeginNativeRangedAttack(target, "Firebolt", 1, special);
        else DiabloCombatCommandProcessor.BeginNativeMelee(target, special);
        var native = target.NativeInitialization!;
        var frames = hit ? native.NativeHitRecoveryFrameCount : special ? native.NativeSpecialAttackFrameCount : native.NativeAttackFrameCount;
        var graphic = hit ? AuthoritativeMonsterGraphic.GotHit : special ? AuthoritativeMonsterGraphic.Special : AuthoritativeMonsterGraphic.Attack;
        for (var frame = 0; frame < frames; frame++) {
            var actual = Assert.Single(fixture.Capture((ulong)frame).Monsters).Animation;
            Assert.Equal(new DiabloMonsterAnimationState(graphic, frame, 0, 1, frames), actual);
            _ = DiabloCombatCommandProcessor.AdvanceNativeMelee(target);
        }
        Assert.Null(Assert.Single(fixture.Capture((ulong)frames).Monsters).Animation);
    }

    [Theory]
    [InlineData(29, AuthoritativeNativeFade.In, false)]
    [InlineData(29, AuthoritativeNativeFade.Out, true)]
    [InlineData(105, AuthoritativeNativeFade.In, true)]
    [InlineData(105, AuthoritativeNativeFade.Out, false)]
    public void NativeFadeUsesItsAiPlaybackDirectionWithoutChangingTheElapsedGameplayCursor(int type, AuthoritativeNativeFade fade, bool reverse)
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: type);
        var target = fixture.Target;
        DiabloCombatCommandProcessor.BeginNativeFade(target, fade);
        var frames = target.NativeInitialization!.NativeSpecialAttackFrameCount;
        while (target.NativeMeleeCursor is { } cursor) {
            var before = target.CaptureCohortState();
            var animation = Assert.Single(fixture.Capture().Monsters).Animation!;
            Assert.Equal(AuthoritativeMonsterGraphic.Special, animation.Graphic);
            Assert.Equal(reverse ? frames - 1 - cursor.FrameIndex : cursor.FrameIndex, animation.Frame);
            Assert.Equal(reverse, animation.Reverse);
            Assert.Equal(before, target.CaptureCohortState());
            _ = DiabloCombatCommandProcessor.AdvanceNativeMelee(target);
        }
    }

    [Fact]
    public void GargoyleStatueFreezesAndThenPlaysItsSpecialFramesAtTheNativeTwoTickRate()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        var world = fixture.Simulation.WorldState;
        Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, 0, 0, 0, 14),
            Assert.Single(fixture.Capture().Monsters).Animation);
        Assert.True(world.AdvanceNativeCatacombsGargoyle(fixture.Target));
        Assert.Equal(0, Assert.Single(fixture.Capture(1).Monsters).Animation!.FrameTick);
        Assert.True(world.TryWakeNativeCatacombsGargoyle(fixture.Target));
        for (var tick = 0; tick <= 26; tick++) {
            Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, tick / 2, tick % 2, 2, 14),
                Assert.Single(fixture.Capture((ulong)tick).Monsters).Animation);
            _ = world.AdvanceNativeCatacombsGargoyle(fixture.Target);
        }
        Assert.Null(Assert.Single(fixture.Capture(27).Monsters).Animation);
    }

    [Fact]
    public void NativeSkeletonEmergenceUsesItsCursorAndOrdinaryStandingHasNoCursor()
    {
        var skeleton = new NativeMonsterAnimationFixture(level: 1, nativeType: 8, emerging: true);
        var first = Assert.Single(skeleton.Capture().Monsters).Animation!;
        Assert.Equal(AuthoritativeMonsterGraphic.Special, first.Graphic);
        Assert.Equal((0, 0), (first.Frame, first.FrameTick));
        Assert.True(skeleton.Simulation.WorldState.AdvanceNativeInitialSpecialStand(skeleton.Target));
        var next = Assert.Single(skeleton.Capture(1).Monsters).Animation!;
        Assert.Equal((1, 0), (next.Frame, next.FrameTick));
        var fallen = new NativeMonsterAnimationFixture(level: 1, nativeType: 4);
        Assert.Null(Assert.Single(fallen.Capture().Monsters).Animation);
        _ = fallen.Target.AdvanceFallenStandAnimation(11, 3);
        Assert.Equal(1, fallen.Target.FallenStandAnimationTick);
        Assert.Null(Assert.Single(fallen.Capture(1).Monsters).Animation);
        fallen.Target.BeginMovement(41, 40);
        Assert.Null(Assert.Single(fallen.Capture(2).Monsters).Animation);
    }

    [Fact]
    public void LegacyAuthoredActorsKeepNoNativeArtOrActionProjection()
    {
        var fixture = new NativeMonsterAnimationFixture();
        fixture.Simulation.WorldState.CombatTargets.Clear();
        fixture.Simulation.WorldState.CombatTargets.Add(11, new(11, 11, 10, 100, monsterId: 999));
        var target = Assert.Single(fixture.Capture().Monsters);
        Assert.Null(target.NativeMonsterType); Assert.Null(target.NativeUniqueType); Assert.Null(target.Animation);
    }
}
