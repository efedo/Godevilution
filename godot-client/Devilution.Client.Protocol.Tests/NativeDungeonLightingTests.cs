using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeDungeonLightingTests
{
    [Fact]
    public void EveryVanillaFalloffEntryMatchesNativeFloatRounding()
    {
        for (var radius = 0; radius < 16; radius++) for (var distance = 0; distance < 160; distance++) {
            var native = distance >= 128 || distance > (radius + 1) * 8 ? 15 : (int)((float)distance / ((radius + 1) * 8) * 15f + 0.5f);
            Assert.Equal(native, NativeDungeonLighting.Falloff(radius, distance));
        }
    }
    [Fact]
    public void NativeQuadrantsMatchTheQuantizedEightSubtileDistanceAcrossRadiiAndOffsets()
    {
        var field = new NativeDungeonLighting(40, 40);
        foreach (var offset in new[] { (0,0), (7,7), (-7,3), (3,-7) }) for (var radius = 0; radius < 16; radius++) {
            field.Update([new(NativeLightSourceKind.Player, 20, 20, radius, offset.Item1, offset.Item2)]);
            var originX = offset.Item1 < 0 ? 19 : 20; var originY = offset.Item2 < 0 ? 19 : 20;
            for (var y = originY - 14; y <= originY + 14; y++) for (var x = originX - 14; x <= originX + 14; x++) {
                var dx = (x - 20) * 8 - offset.Item1; var dy = (y - 20) * 8 - offset.Item2;
                var expected = x == originX && y == originY ? 0 : NativeDungeonLighting.Falloff(radius, (int)Math.Sqrt(dx * dx + dy * dy));
                Assert.Equal(expected, field.At(x, y));
            }
        }
    }
    [Fact]
    public void OverlapUsesTheBrighterMinimumAndRemovingALightRestoresPreLight()
    {
        var field = new NativeDungeonLighting(32, 32);
        var first = new NativeLightSource(NativeLightSourceKind.Player, 10, 10, 10);
        var second = new NativeLightSource(NativeLightSourceKind.Object, 18, 10, 5);
        field.Update([first]); var original = field.At(16, 10);
        field.Update([first, second]); Assert.True(field.At(16, 10) < original);
        field.Update([first]); Assert.Equal(original, field.At(16, 10));
        var baseline = Enumerable.Repeat((byte)15, 32 * 32).ToArray(); baseline[0] = 3;
        field.Update([], preLight: baseline); Assert.Equal(3, field.At(0, 0)); Assert.Equal(15, field.At(10, 10));
    }
    [Fact]
    public void TownStaysFullyLitAndLightSourcesAtLevelEdgesStayBounded()
    {
        var field = new NativeDungeonLighting(32, 32);
        field.Update([new(NativeLightSourceKind.Missile, 0, 0, 15, -7, -7), new(NativeLightSourceKind.Missile, -2, 0, 8)]);
        Assert.InRange(field.At(0, 0), (byte)0, (byte)15);
        field.Update([], town: true);
        foreach (var light in field.Levels) Assert.Equal(0, light);
    }
    [Fact]
    public void NativePaletteRampsAndBlackSpecialCasesMatchMakeLightTable()
    {
        Assert.Equal(0, NativeDungeonLighting.Remap(0, 0)); Assert.Equal(0, NativeDungeonLighting.Remap(0, 255));
        Assert.Equal(14, NativeDungeonLighting.Remap(1, 13)); Assert.Equal(0, NativeDungeonLighting.Remap(2, 14));
        Assert.Equal(128, NativeDungeonLighting.Remap(1, 128)); Assert.Equal(129, NativeDungeonLighting.Remap(2, 128));
        for (var index = 0; index < 256; index++) Assert.Equal(0, NativeDungeonLighting.Remap(15, (byte)index));
        for (byte level = 1; level < 16; level++) Assert.True(NativeDungeonLighting.Luminance(level) <= NativeDungeonLighting.Luminance((byte)(level - 1)));
    }
    [Fact]
    public void BrightnessStillUsesTheExistingToneCurveAfterLightingAndCannotRevealBlack()
    {
        Assert.Equal(200, NativeDungeonLighting.ShadeChannel(0, 200));
        Assert.Equal(0, NativeBrightness.MapTone(100, NativeDungeonLighting.ShadeChannel(15, 200)));
        var shaded = NativeDungeonLighting.ShadeChannel(7, 200);
        Assert.True(shaded < 200);
        Assert.True(NativeBrightness.MapTone(100, shaded) > NativeBrightness.MapTone(0, shaded));
    }
    [Fact]
    public void WarmLightUpdatesAndSamplingDoNotAllocate()
    {
        var field = new NativeDungeonLighting(40, 40);
        NativeLightSource[] sources = [new(NativeLightSourceKind.Player, 20, 20, 10), new(NativeLightSourceKind.Object, 25, 20, 8)];
        Action<int> update = _ => { field.Update(sources); field.At(20, 20); };
        HotPathAllocation.Warm(update);
        Assert.Equal(0, HotPathAllocation.Measure(update, 128).Bytes);
    }
}
