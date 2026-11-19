using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterCosmeticCursorTests
{
    [Theory]
    [InlineData(0, 81, 5U)]
    [InlineData(1, 16, 1U)]
    [InlineData(2, 64, 5U)]
    [InlineData(3, 4, 1U)]
    public void CosmeticFramesUseNativeMetadataWithoutChangingGameplayOrRng(int kind, int type, uint depth)
    {
        var fixture = new NativeMonsterAnimationFixture(depth, nativeType: type);
        var world = fixture.Simulation.WorldState;
        WakeStatue(fixture);
        var action = (NativeMonsterPresentationAction)kind;
        if (action == NativeMonsterPresentationAction.Heal) fixture.Target.GargoyleSpecialActive = true;
        var original = fixture.Target.CaptureCohortState();
        var random = fixture.Capture(10).RandomState;
        world.BeginNativeMonsterPresentation(fixture.Target, action, 10);
        var cursor = fixture.Target.NativePresentationCursor!;
        var end = (cursor.FrameCount - 1) * cursor.TicksPerFrame;
        var firstPass = action == NativeMonsterPresentationAction.Charge ? 0 : 1;
        for (var step = 0; step <= end - firstPass; step++) {
            var elapsed = step + firstPass;
            var animation = Assert.Single(fixture.Capture((ulong)(10 + step)).Monsters).Animation!;
            var frame = action == NativeMonsterPresentationAction.Heal
                ? cursor.FrameCount - 1 - elapsed / cursor.TicksPerFrame : elapsed / cursor.TicksPerFrame;
            Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, frame,
                elapsed % cursor.TicksPerFrame, cursor.TicksPerFrame, cursor.FrameCount) {
                    Reverse = action == NativeMonsterPresentationAction.Heal,
                }, animation);
            Assert.Equal(original, fixture.Target.CaptureCohortState());
            Assert.Equal(random, fixture.Capture((ulong)(10 + step)).RandomState);
            world.AdvanceNativeMonsterPresentation(fixture.Target, (ulong)(11 + step));
            if (action == NativeMonsterPresentationAction.Heal)
                world.BeginNativeMonsterPresentation(fixture.Target, action, (ulong)(11 + step));
        }
        if (action != NativeMonsterPresentationAction.Heal)
            Assert.Null(Assert.Single(fixture.Capture((ulong)(11 + end)).Monsters).Animation);
        else
            Assert.Equal(0, Assert.Single(fixture.Capture((ulong)(11 + end)).Monsters).Animation!.Frame);
    }

    [Fact]
    public void HealingHoldsAtZeroThenUnfoldsWithoutChangingTheLegacyHealingFlag()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        var world = fixture.Simulation.WorldState;
        WakeStatue(fixture);
        fixture.Target.GargoyleSpecialActive = true;
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, 10);
        for (ulong tick = 11; tick <= 50; tick++) {
            world.AdvanceNativeMonsterPresentation(fixture.Target, tick);
            world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, tick);
        }
        Assert.Equal((0, 0), Pose(fixture.Capture(50)));
        var held = Assert.Single(fixture.Capture(50).Monsters).Animation!;
        Assert.Equal(0, held.TicksPerFrame);
        Assert.False(held.Reverse);
        fixture.Target.GargoyleSpecialActive = false; // The existing controller decides when healing ends.
        world.AdvanceNativeMonsterPresentation(fixture.Target, 51);
        Assert.Equal((0, 1), Pose(fixture.Capture(51)));
        world.AdvanceNativeMonsterPresentation(fixture.Target, 52);
        Assert.Equal((1, 0), Pose(fixture.Capture(52)));
        var unfolding = Assert.Single(fixture.Capture(52).Monsters).Animation!;
        Assert.Equal(2, unfolding.TicksPerFrame);
        Assert.False(unfolding.Reverse);
        Assert.False(fixture.Target.GargoyleSpecialActive);
    }

    [Fact]
    public void PetrificationAndInactiveFloorsFreezeTheCursorAndRealMovementOrHitRecoveryInterruptsIt()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 64);
        var world = fixture.Simulation.WorldState;
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Charge, 10);
        fixture.Target.IsPetrified = true;
        world.AdvanceNativeMonsterPresentation(fixture.Target, 30);
        Assert.Equal((0, 0), Pose(fixture.Capture(30)));
        fixture.Target.IsPetrified = false;
        world.PauseNativeMonsterPresentation(fixture.Target, 100);
        world.AdvanceNativeMonsterPresentation(fixture.Target, 101);
        Assert.Equal((1, 0), Pose(fixture.Capture(101)));
        fixture.Target.BeginMovement(41, 40);
        Assert.Null(fixture.Target.NativePresentationCursor);
        fixture.Target.CancelMovement();
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Charge, 102);
        DiabloCombatCommandProcessor.BeginNativeHitRecovery(fixture.Target);
        Assert.Null(fixture.Target.NativePresentationCursor);
        Assert.Equal(AuthoritativeMonsterGraphic.GotHit, Assert.Single(fixture.Capture(102).Monsters).Animation!.Graphic);
    }

    [Fact]
    public void TheRealScavengerControllerStartsEatingWithTheSameHealingCountdownAndNoExtraRng()
    {
        var fixture = new NativeMonsterAnimationFixture(1, nativeType: 16);
        var target = fixture.Target;
        target.RestoreHitPointsQ6(30 * 64, 100 * 64);
        fixture.Simulation.WorldState.Corpses.Add(77, new(77, 1, 40, 40));
        var random = new DeterministicLegacyRandom(1234);
        var expected = new DeterministicLegacyRandom(1234);
        expected.FlipCoin(2); // ScavengerFindCorpse chooses its scan order when healing starts.
        var processor = Processor(fixture, random);
        Assert.True(Invoke(processor, "TryAdvanceScavengerAi", target, 10UL, new[] { fixture.Player }));
        Assert.Equal(31 * 64, target.HitPointsQ6);
        Assert.Equal(9, target.ScavengerHealingTicks);
        Assert.Equal(expected.State, random.State);
        Assert.Equal(NativeMonsterPresentationAction.Eat, target.NativePresentationCursor!.Action);
        Assert.Equal(11, target.NativePresentationCursor.FrameCount);
        Assert.Equal((1, 0), Pose(fixture.Capture(10)));
    }

    [Fact]
    public void TheRealGargoyleControllerStartsItsReverseSheetWithoutMovingTheHealOrItsRngDraw()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        WakeStatue(fixture);
        fixture.Target.RestoreHitPointsQ6(100 * 64, 1000 * 64);
        var random = new DeterministicLegacyRandom(1234);
        var expected = new DeterministicLegacyRandom(1234);
        var roll = expected.RandomIntLessThan(5);
        var healing = 64 * (1000 / (16 * (roll + 4)));
        var events = new List<DiabloDirectedGameplayEvent>();
        Assert.True(Invoke(Processor(fixture, random), "TryAdvanceGargoyleHealing", fixture.Target,
            fixture.Player, 10UL, new[] { fixture.Player }, events, 20));
        Assert.Equal(100 * 64 + healing, fixture.Target.HitPointsQ6);
        Assert.Equal(expected.State, random.State);
        Assert.True(fixture.Target.GargoyleSpecialActive);
        Assert.Equal((13, 1), Pose(fixture.Capture(10)));
        Assert.True(Assert.Single(fixture.Capture(10).Monsters).Animation!.Reverse);
    }

    [Fact]
    public void TheRealRhinoChargeKeepsItsInstantMoveDamageAndRngWhileUsingTheVisibleSpecialSheet()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 64, combatStats: true);
        fixture.Player.PositionX = 45; fixture.Player.PositionY = 45;
        uint seed = 0;
        DeterministicLegacyRandom expected;
        do {
            expected = new DeterministicLegacyRandom(++seed);
        } while ((expected.RandomIntLessThan(100) >= 43 || expected.RandomIntLessThan(4) != 0) && seed < 10000);
        Assert.True(seed < 10000);
        var soundVariant = new DeterministicLegacyRandom(expected.State).GenerateRnd(2) + 1;
        var damage = expected.RandomIntBetween(fixture.Target.MinDamageSpecial * 64, fixture.Target.MaxDamageSpecial * 64);
        var beforeLife = fixture.Player.Life;
        var random = new DeterministicLegacyRandom(seed);
        var events = new List<DiabloDirectedGameplayEvent>();
        fixture.Simulation.WorldState.EnableNativeAudio();
        using var audio = fixture.Simulation.WorldState.NativeAudio!.Begin(10, [fixture.Player]);
        Assert.True(Invoke(Processor(fixture, random), "TryAdvanceRhinoCharge", fixture.Target,
            fixture.Player, 10UL, new[] { fixture.Player }, events, 5));
        Assert.Equal((44, 44), (fixture.Target.PositionX, fixture.Target.PositionY));
        Assert.False(fixture.Target.IsMoving);
        Assert.Equal(beforeLife - damage, fixture.Player.Life);
        Assert.Equal(expected.State, random.State);
        var cue = Assert.Single(fixture.Simulation.WorldState.DrainNativeAudio(fixture.Player.EntityId));
        Assert.Equal($"monster/64/special/{soundVariant}", cue.SoundId);
        Assert.Equal((40, 40), (cue.X, cue.Y));
        Assert.Equal(6, fixture.Target.NativePresentationCursor!.FrameCount);
        Assert.Equal(AuthoritativeMonsterGraphic.Special, Assert.Single(fixture.Capture(10).Monsters).Animation!.Graphic);
    }

    private static (int, int) Pose(DiabloSimulationSnapshot snapshot)
    {
        var animation = Assert.Single(snapshot.Monsters).Animation!;
        return (animation.Frame, animation.FrameTick);
    }

    private static void WakeStatue(NativeMonsterAnimationFixture fixture)
    {
        var world = fixture.Simulation.WorldState;
        if (!world.TryWakeNativeCatacombsGargoyle(fixture.Target)) return;
        for (var tick = 0; tick < 128 && world.AdvanceNativeCatacombsGargoyle(fixture.Target); tick++) { }
        Assert.False(world.HasNativeMonsterPhase(fixture.Target.EntityId));
    }

    private static DiabloCombatCommandProcessor Processor(NativeMonsterAnimationFixture fixture, DeterministicLegacyRandom random)
        => new(fixture.Simulation.WorldState, fixture.Simulation.Spells, new AuthoritativeCombatRules(10, 1, 100), random);

    private static bool Invoke(DiabloCombatCommandProcessor processor, string method, params object[] arguments)
        => (bool)typeof(DiabloCombatCommandProcessor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(processor, arguments)!;
}
