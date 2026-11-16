using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeOperatedObjectAnimationTests
{
    [Theory]
    [InlineData(48U)] [InlineData(57U)] [InlineData(58U)] [InlineData(59U)] [InlineData(60U)]
    public void AnOpenedObjectCannotWrapBackToItsClosedFrameBetweenSnapshots(uint type)
    {
        var state = new ObjectSnapshot { EntityId = 7, LevelId = 1, NativeObjectId = type, Activated = true, AnimationFrame = 3,
            NativeAnimation = new ObjectAnimationSnapshot { Frame = 2, Counter = 0, Delay = 3, Length = 3 } };
        var clock = new NativeObjectAnimationClock();
        Assert.True(NativeObjectCatalog.TryParse(NativeObjectCatalogTestData.CreateJson(), out var catalog, out _));
        Assert.True(catalog!.TryGetObject(48, out var definition));
        Assert.Equal(2U, clock.Frame(definition!, state, 10, 10));
        Assert.Equal(3U, clock.Frame(definition!, state, 10, 16));
        Assert.Equal(3U, clock.Frame(definition!, state, 10, 10000));
    }
    [Fact]
    public void CauldronsStayAtTheirConsumedPoseButGoatShrinesKeepTheirNativeLoop()
    {
        var state = new ObjectSnapshot { EntityId = 7, LevelId = 1, NativeObjectId = 80, Activated = true, AnimationFrame = 3 };
        var clock = new NativeObjectAnimationClock();
        Assert.True(NativeObjectCatalog.TryParse(NativeObjectCatalogTestData.CreateJson(), out var catalog, out _));
        Assert.True(catalog!.TryGetObject(48, out var definition));
        definition = definition! with { Animated = true, AnimLen = 4, AnimDelay = 2 };
        Assert.Equal(3U, clock.Frame(definition!, state, 10, 10000));
        state.NativeObjectId = 79; state.NativeAnimation = new() { Frame = 3, Counter = 0, Delay = 2, Length = 3 };
        Assert.Equal(1U, clock.Frame(definition!, state, 10, 12));
    }
}
