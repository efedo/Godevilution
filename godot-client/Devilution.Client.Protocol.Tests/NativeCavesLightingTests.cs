using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeCavesLightingTests
{
    [Theory]
    [InlineData(54, 0)] [InlineData(55, 7)] [InlineData(146, 7)] [InlineData(147, 0)]
    [InlineData(148, 0)] [InlineData(149, 7)] [InlineData(150, 0)] [InlineData(151, 7)]
    [InlineData(152, 0)] [InlineData(153, 7)] [InlineData(160, 7)] [InlineData(161, 0)]
    public void NativePlaceCaveLightsUsesExactPieceRanges(uint piece, int radius)
        => Assert.Equal(radius, NativeDungeonLightSources.CaveLavaRadius(piece));

    [Theory]
    [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    public void LavaPreLightMatchesNativeSevenRadiusAndSurvivesDynamicLightRemoval(uint level)
    {
        var state = Scene(level); var pieces = new uint[48 * 48]; pieces[24 * 48 + 24] = 55;
        var world = new WorldPresentation(); world.BeginLightTest(state, pieces: pieces); world.AdvanceLightTest(View());
        var reference = new NativeDungeonLighting(48, 48);
        reference.Update([new(NativeLightSourceKind.Terrain, 24, 24, 7), new(NativeLightSourceKind.Player, 4, 4, 2)]);
        Assert.Equal(reference.Levels.ToArray().Select(value => (byte)(value * 17)), world.LightTestPixels.ToArray());
        Assert.Equal(0, world.LightTestLevelAt(24, 24)); Assert.Equal(15, world.LightTestLevelAt(40, 40));
        state.Projectiles.Add(new ProjectileSnapshot { EntityId = 2, LevelId = level, PositionX = 36, PositionY = 36,
            NativeAnimation = new() { LightRadius = 8 } });
        world.AdvanceLightTest(View()); Assert.Equal(0, world.LightTestLevelAt(36, 36));
        state.Projectiles.Clear(); world.AdvanceLightTest(View());
        Assert.Equal(15, world.LightTestLevelAt(36, 36)); Assert.Equal(0, world.LightTestLevelAt(24, 24));
        world.SwitchLightTestLevel(0); world.AdvanceLightTest(View()); Assert.False(world.HasLightTestMaterial);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void WarmedCavesFramesAndCameraScrollingDoNotAllocateUploadOrRebuildTerrain(bool smooth)
    {
        var state = Scene(9); var pieces = new uint[48 * 48]; pieces[24 * 48 + 24] = 160;
        var world = new WorldPresentation(); world.BeginLightTest(state, pieces: pieces); world.SetSmoothLighting(smooth);
        var view = View(); world.AdvanceLightTest(view); world.LightTestRetention(view);
        var uploads = world.LightTestUploads;
        Action<int> sample = _ => world.AdvanceLightTest(view);
        HotPathAllocation.Warm(sample); Assert.Equal(0, HotPathAllocation.Measure(sample, 1024).Bytes);
        for (var i = 1; i <= 32; i++) {
            var next = NativeSceneViewport.Create(808, 520, 48, 48, 15 + i / 64d, 15 + i / 128d);
            world.AdvanceLightTest(next);
            Assert.False(world.LightTestRetention(next).HasFlag(NativeSceneRefresh.Geometry));
        }
        Assert.Equal(uploads, world.LightTestUploads); Assert.Equal(0, world.LightTestLevelAt(24, 24));
    }

    private static NativeSceneViewport View() => NativeSceneViewport.Create(808, 520, 48, 48, 15, 15);
    private static Snapshot Scene(uint level)
    {
        var state = new Snapshot { Tick = 20 };
        state.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = 4, PositionY = 4, LightRadius = 2 });
        return state;
    }
}
