using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class SmoothLightingMathTests
{
    [Fact]
    public void FourTapInterpolationUsesTileCentresAndInterpolatesTheAdjacentLuminanceLevels()
    {
        byte[] map = [0, 4, 8, 12];
        Assert.Equal(5, NativeSmoothLighting.Sample(map, [], [], 2, 2, 0.25, 0.5));
        for (var i = 0; i < 4; i++) Assert.Equal(map[i], NativeSmoothLighting.Sample(map, [], [], 2, 2, i % 2, i / 2));
        var expected = (NativeDungeonLighting.ShadeChannel(5, 255) * 0.75f + NativeDungeonLighting.ShadeChannel(6, 255) * 0.25f) / 255f;
        Assert.Equal(expected, NativeSmoothLighting.Luminance(5.25f), 6);
        Assert.NotEqual(NativeSmoothLighting.Luminance(5), NativeSmoothLighting.Luminance(5.25f));
        Assert.Equal(NativeSmoothLighting.Luminance(0.25f), NativeSmoothLighting.Luminance(5.25f, -5));
        Assert.Equal(1, NativeSmoothLighting.Luminance(2, -5));
        for (var brightness = 0; brightness <= 100; brightness += 5) {
            var shaded = (byte)(200 * expected + 0.5f);
            Assert.True(NativeBrightness.MapTone(brightness, shaded) >= shaded);
        }
    }

    [Fact]
    public void OffMapTapsStayDarkRatherThanClampingTheEdgeTexel()
    {
        byte[] map = [0, 0];
        Assert.Equal(3.75f, NativeSmoothLighting.Sample(map, [], [], 2, 1, -0.25, 0));
        Assert.Equal(3.75f, NativeSmoothLighting.Sample(map, [], [], 2, 1, 1.25, 0));
        Assert.Equal(15, NativeSmoothLighting.Sample(map, [], [], 2, 1, -0.75, 0));
        Assert.Equal(15, NativeSmoothLighting.Sample(map, [], [], 2, 1, 1.75, 0));
        Assert.Equal(15, NativeSmoothLighting.Sample(map, [], [], 2, 1, double.NaN, 0));
    }

    [Fact]
    public void BrightWallsAndDiagonalBlockedCornersCannotLeakIntoADarkOpenCell()
    {
        byte[] map = [15, 0, 0, 0]; byte[] walls = [0, 255, 255, 0];
        Assert.Equal(15, NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.25, 0.25));
        Assert.Equal(15, NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.25, 0));
        Assert.Equal(0, NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.75, 0)); // The wall itself keeps its native level.
        Assert.True(NativeSmoothLighting.Sample(map, [], [], 2, 2, 0.25, 0.25) < 15);
    }

    [Fact]
    public void ConnectedOpenCellsBesideAWallStayContinuousWhenTheNearestCellChanges()
    {
        byte[] map = [15, 3, 0, 0]; byte[] walls = [0, 0, 255, 0];
        var left = NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.5 - 0.00001, 0.25);
        var right = NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.5 + 0.00001, 0.25);
        Assert.True(Math.Abs(left - right) < 0.001, $"Open-side seam: {left} -> {right}");
        Assert.Equal((15 * 0.375f + 3 * 0.375f) / 0.875f,
            NativeSmoothLighting.Sample(map, [], walls, 2, 2, 0.5, 0.25), 5);
    }

    [Fact]
    public void ASecondSourceUpdateRetargetsFromTheDisplayedLevelWithoutAPop()
    {
        var blend = new NativeLightmapTransition(1); blend.Reset([15], 100);
        blend.Retarget([0], 101);
        Assert.Equal(15, Sample(101)); Assert.Equal(7.5f, Sample(101.5)); Assert.Equal(0, Sample(102));
        var displayed = Sample(101.5); blend.Retarget([10], 101.5);
        Assert.Equal(displayed, Sample(101.5)); Assert.Equal(8.75f, Sample(102)); Assert.Equal(10, Sample(102.5));
        Assert.False(blend.Advance(103)); Assert.True(blend.Advance(20)); Assert.Equal(10, Sample(20));
        blend.Reset([3], 21); Assert.Equal(3, Sample(21));
        float Sample(double tick) => NativeSmoothLighting.Sample(blend.Target, blend.Previous, [], 1, 1, 0, 0, blend.Progress(tick));
    }

    [Fact]
    public void WarmSamplingAndRetargetingHaveZeroManagedAllocations()
    {
        byte[] map = [0,4,8,12]; byte[] walls = [0,0,0,0];
        var blend = new NativeLightmapTransition(4); blend.Reset(map, 0);
        Action<int> frame = i => {
            map[1] = (byte)(i % 15); blend.Retarget(map, i);
            NativeSmoothLighting.Sample(blend.Target, blend.Previous, walls, 2, 2, 0.25, 0.5, blend.Progress(i + 0.5));
        };
        HotPathAllocation.Warm(frame); Assert.Equal(0, HotPathAllocation.Measure(frame, 1024).Bytes);
    }
}
