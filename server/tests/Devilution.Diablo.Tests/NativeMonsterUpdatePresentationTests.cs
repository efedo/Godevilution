using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterUpdatePresentationTests
{
    [Fact]
    public void StandingFallenAndAnAttackGoalWithoutASpecialModeHaveNoAnimationCursor()
    {
        var fixture = new NativeMonsterAnimationFixture(1, nativeType: 4);
        Assert.Null(Assert.Single(fixture.Capture().Monsters).Animation);
        fixture.Target.StartFallenRally(105); // A nearby Fallen receives the Attack goal, not StartSpecialStand.
        Assert.Null(Assert.Single(fixture.Capture().Monsters).Animation);
    }

    [Fact]
    public void SuccessfulFallenRallyStartsTheNativeSpecialSheetAndAdvancesItThatUpdate()
    {
        var fixture = new NativeMonsterAnimationFixture(1, nativeType: 4);
        fixture.Target.RestoreFallenAnimation(10, 2);
        uint seed = 0;
        while (!new DeterministicLegacyRandom(++seed).FlipCoin(4)) Assert.True(seed < 1000);
        var random = new DeterministicLegacyRandom(seed);
        var expected = new DeterministicLegacyRandom(seed);
        Assert.True(expected.FlipCoin(4));
        var processor = new DiabloCombatCommandProcessor(fixture.Simulation.WorldState, fixture.Simulation.Spells,
            new AuthoritativeCombatRules(10, 1, 100), random);
        var rally = typeof(DiabloCombatCommandProcessor).GetMethod("TryStartFallenRally", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.True((bool)rally.Invoke(processor, [fixture.Target, 10UL])!);
        Assert.True(fixture.Target.FallenRallyTicks > 0);
        Assert.Equal(expected.State, random.State);
        var animation = Assert.Single(fixture.Capture(10).Monsters).Animation;
        // monstdat Fallen: Special has 13 frames at rate 1. FallenAi calls StartSpecialStand before processAnimation.
        Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, 1, 0, 1, 13), animation);
    }

    [Theory]
    [InlineData(81, 0, 13, 1, 2, true)]
    [InlineData(16, 1, 1, 0, 1, false)]
    public void ANewHealOrEatAlreadyIncludesItsFirstNativeAnimationPass(int type, int action, int frame, int frameTick, int rate, bool reverse)
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: type);
        var world = fixture.Simulation.WorldState;
        Wake(fixture);
        var before = fixture.Target.CaptureCohortState();
        world.BeginNativeMonsterPresentation(fixture.Target, (NativeMonsterPresentationAction)action, 10);
        var animation = Assert.Single(fixture.Capture(10).Monsters).Animation!;
        Assert.Equal((frame, frameTick, rate, reverse), (animation.Frame, animation.FrameTick, animation.TicksPerFrame, animation.Reverse));
        world.BeginNativeMonsterPresentation(fixture.Target, (NativeMonsterPresentationAction)action, 10);
        world.AdvanceNativeMonsterPresentation(fixture.Target, 10);
        Assert.Equal(animation, Assert.Single(fixture.Capture(10).Monsters).Animation); // Same-tick marking is idempotent.
        Assert.Equal(before, fixture.Target.CaptureCohortState());
    }

    [Fact]
    public void AMonsterKilledByItsOwnThornsHitShowsTheEndOfItsNativeAnimationPass()
    {
        var fixture = new NativeMonsterAnimationFixture(1, combatStats: true);
        fixture.Target.RestoreHitPointsQ6(1, 1);
        fixture.Player.Equipment.Add(new(4, 42, AuthoritativeItemState.Empty with {
            StatFlag = true, Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
        }));
        ulong deathTick = 0;
        for (ulong tick = 1; tick <= 256 && deathTick == 0; tick++) {
            var events = fixture.Simulation.AdvanceTick(tick, [fixture.Player]);
            if (fixture.Target.HitPointsQ6 > 0) continue;
            deathTick = tick;
            Assert.Contains(events, delivery => delivery.Event.SourceEntityId == fixture.Player.EntityId
                && delivery.Event.TargetEntityId == fixture.Target.EntityId && delivery.Event.Kind == DiabloGameplayEventKind.Damage);
        }
        Assert.NotEqual(0UL, deathTick);
        Assert.Equal(1, Assert.Single(fixture.Capture(deathTick).Corpses).Animation!.Frame);
    }

    [Theory]
    [InlineData(true, 1)] [InlineData(false, 0)]
    public void MinionDeathsAdvanceOnlyIfTheVictimStillHasAMonsterUpdate(bool minionFirst, int frame)
    {
        var fixture = new NativeMonsterAnimationFixture(1);
        fixture.Target.RestoreHitPointsQ6(1, 1);
        var id = minionFirst ? 8U : fixture.Target.EntityId + 1000;
        var minion = new AuthoritativeCombatTarget(id, 39, 40, 100, levelId: 1,
            playerMinion: true, ownerPlayerId: fixture.Player.EntityId, minDamage: 10, maxDamage: 10);
        var world = new DiabloWorldState(combatTargets: [fixture.Target, minion]);
        // Reuse the real native animation metadata owner, without an item-placement runtime for this legacy minion.
        typeof(DiabloWorldState).GetField("nativePopulationPolicy", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(world, fixture.Simulation.WorldState.NativePopulationForLevel(1));
        var processor = new DiabloCombatCommandProcessor(world, fixture.Simulation.Spells, new AuthoritativeCombatRules(10, 1, 100));
        var events = processor.AdvanceTick(1, [fixture.Player]);
        Assert.Equal(0, fixture.Target.HitPointsQ6);
        Assert.Contains(events, delivery => delivery.Event.TargetEntityId == fixture.Target.EntityId && delivery.Event.Kind == DiabloGameplayEventKind.Damage);
        Assert.Equal(frame, Assert.Single(world.Corpses.Values).DeathPresentation!.Capture(1)!.Frame);
    }

    [Fact]
    public void CapturedAnimationValuesStayImmutableWhileTheOwnedCursorAdvances()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        Wake(fixture);
        var world = fixture.Simulation.WorldState;
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, 10);
        var captured = fixture.Capture(10);
        world.AdvanceNativeMonsterPresentation(fixture.Target, 11);
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, 11);
        Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, 13, 1, 2, 14) { Reverse = true },
            Assert.Single(captured.Monsters).Animation);
        Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, 12, 0, 2, 14) { Reverse = true },
            Assert.Single(fixture.Capture(11).Monsters).Animation);
    }

    [Fact]
    public void AdvancingAndMarkingActiveCosmeticCursorsDoesNotAllocate()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        Wake(fixture);
        var world = fixture.Simulation.WorldState;
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, 0);
        for (ulong tick = 1; tick <= 2048; tick++) {
            world.AdvanceNativeMonsterPresentation(fixture.Target, tick);
            world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, tick);
        }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (ulong tick = 2049; tick <= 4096; tick++) {
            world.AdvanceNativeMonsterPresentation(fixture.Target, tick);
            world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, tick);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.NotNull(fixture.Target.NativePresentationCursor);
        GC.KeepAlive(fixture);
    }

    private static void Wake(NativeMonsterAnimationFixture fixture)
    {
        var world = fixture.Simulation.WorldState;
        if (world.TryWakeNativeCatacombsGargoyle(fixture.Target))
            for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(fixture.Target); step++) { }
    }
}
