using System.Text.Json;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeObjectAnimationPhaseTests
{
    [Theory]
    [InlineData(1, 0, 26, 13)]
    [InlineData(2, 0, 4, 2)] [InlineData(2, 1, 4, 2)]
    [InlineData(3, 0, 6, 4)] [InlineData(3, 1, 6, 4)] [InlineData(3, 2, 6, 4)]
    [InlineData(0, 0, 10, 8)]
    public void PhaseMatchesNativeProcessObjectsWithEveryInitialCounter(int delay, int count, uint length, uint frame)
    {
        var raw = new AuthoritativeCathedralPopulationObjectState { AnimFlag = 1, AnimDelay = delay, AnimCount = count, AnimLength = length, AnimFrame = frame };
        var nativeFrame = frame; var nativeCount = count;
        for (ulong tick = 0; tick < 200; tick++) {
            var cursor = DiabloObjectAnimationState.FromInitial(raw, tick)!.Value;
            Assert.Equal(((int)nativeFrame, nativeCount, delay, (int)length),
                (cursor.Frame, cursor.Counter, cursor.Delay, cursor.Length));
            nativeCount++;
            if (nativeCount < delay) continue;
            nativeCount = 0; nativeFrame++;
            if (nativeFrame > length) nativeFrame = 1;
        }
        // Repeated captures and clients entering later use the same immutable native initialization.
        Assert.Equal(DiabloObjectAnimationState.FromInitial(raw, 99), DiabloObjectAnimationState.FromInitial(raw with { }, 99));
        Assert.Equal(count, raw.AnimCount); Assert.Equal(frame, raw.AnimFrame);
    }
    [Theory]
    [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(8)]
    public void BoundOwnersReconstructTheSameReadOnlyPhaseAfterCheckpointOnAFreshHost(int depth)
    {
        var first = new NativeShrineTestFixture(depth, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var player = NativeThemeEffectTests.Player(first, depth);
        var saved = first.Simulation.CaptureSnapshot(player, 17);
        var bytes = JsonSerializer.Serialize(saved); var random = first.Random.State;
        var phase = first.World.CaptureNativeObjectAnimation(first.Shrine, 17)!.Value;
        Assert.Equal((2, 0), (phase.Frame, phase.Counter));
        Assert.All(saved.Objects, value => Assert.Null(value.NativeAnimation));
        var live = first.Simulation.CapturePresentationSnapshot(player, 17);
        Assert.Equal(phase, live.Objects.Single(value => value.EntityId == first.Shrine.EntityId).NativeAnimation);
        Assert.Equal(JsonSerializer.Serialize(saved.Objects), JsonSerializer.Serialize(live.Objects));
        Assert.Equal(saved.Objects, live.Objects);
        Assert.Equal(saved.Objects[0].GetHashCode(), live.Objects[0].GetHashCode());
        Assert.Equal(bytes, JsonSerializer.Serialize(first.Simulation.CaptureSnapshot(player, 17)));
        Assert.Equal(random, first.Random.State);
        Assert.Null(first.World.CaptureNativeObjectAnimation(first.World.Objects[0x09003000], 17));
        var fresh = new NativeShrineTestFixture(depth, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var resumed = NativeThemeEffectTests.Player(fresh, depth);
        fresh.Simulation.RestoreSnapshot(resumed, saved);
        Assert.Equal(phase, fresh.World.CaptureNativeObjectAnimation(fresh.Shrine, saved.Tick));
        Assert.Equal(bytes, JsonSerializer.Serialize(fresh.Simulation.CaptureSnapshot(resumed, saved.Tick)));
    }

    [Fact]
    public void DelayTwoCountOneAdvancesOnTheFirstNativeTickAndHandlesLargeAuthoritativeTicks()
    {
        var raw = new AuthoritativeCathedralPopulationObjectState { AnimFlag = 1, AnimDelay = 2, AnimCount = 1, AnimLength = 4, AnimFrame = 3 };
        Assert.Equal(new(3, 1, 2, 4), DiabloObjectAnimationState.FromInitial(raw, 0));
        Assert.Equal(new(4, 0, 2, 4), DiabloObjectAnimationState.FromInitial(raw, 1));
        Assert.Equal(new(3, 0, 2, 4), DiabloObjectAnimationState.FromInitial(raw, ulong.MaxValue));
        Assert.Null(DiabloObjectAnimationState.FromInitial(raw with { AnimFlag = 0 }, 10));
        Assert.Null(DiabloObjectAnimationState.FromInitial(raw with { AnimLength = 0 }, 10));
    }
    [Fact]
    public void WarmNativeCursorCalculationDoesNotAllocateOrMutateItsOwner()
    {
        var fixture = new NativeShrineTestFixture(4, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var sum = 0;
        for (ulong i = 0; i < 10000; i++) sum += fixture.World.CaptureNativeObjectAnimation(fixture.Shrine, i)!.Value.Frame;
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (ulong i = 0; i < 10000; i++) sum += fixture.World.CaptureNativeObjectAnimation(fixture.Shrine, i)!.Value.Frame;
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - bytes);
        Assert.True(sum > 0);
    }

}
