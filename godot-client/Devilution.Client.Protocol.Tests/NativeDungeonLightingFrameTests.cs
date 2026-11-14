using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeDungeonLightingFrameTests
{
    [Fact]
    public void MissileLightUsesTheNativeServerOffsetWithoutCameraOrSpriteAnchorOffsets()
    {
        var state = Scene(); var world = new WorldPresentation(); world.BeginLightTest(state);
        var view = View(15, 15);
        world.AdvanceLightTest(view);
        // The server light offset (3,-1) normalizes to tile (30,29), offset (3,7).
        var reference = new NativeDungeonLighting(48, 48);
        reference.Update([new(NativeLightSourceKind.Missile, 30, 29, 8, 3, 7)]);
        Assert.Equal(reference.At(36, 29), world.LightTestLevelAt(36, 29));
        Assert.Equal(reference.At(30, 30), world.LightTestLevelAt(30, 30));
        Assert.Equal(new Godot.Vector2((float)view.OriginX + 20, (float)view.OriginY + 30), world.LightTestOrigin);
    }

    [Theory]
    [InlineData(-12, 12, 40, 41, -4, 4)] // Elemental: sprite (41,40), native light still (40,41), native offset (-4,4).
    [InlineData(-4, 4, 41, 40, -4, 4)] // Ordinary Firebolt: native light and sprite share the new tile.
    [InlineData(-6, 11, 40, 41, 2, 3)] // A faster Holy Bolt overshoots the boundary before entering impact.
    public void RebasedMissileOffsetsMatchTheNativeAbsoluteLightAndTheEntireRenderedLightGrid(int offsetX, int offsetY, int lightX, int lightY, int nativeOffsetX, int nativeOffsetY)
    {
        var state = Scene(); var missile = state.Projectiles[0];
        missile.PositionX = 41; missile.PositionY = 40;
        missile.NativeAnimation.LightOffsetX = offsetX; missile.NativeAnimation.LightOffsetY = offsetY;
        var sources = new List<NativeLightSource>(); NativeDungeonLightSources.CollectKnown(state, 5, state.Tick, sources);
        var actual = Assert.Single(sources, source => source.Kind == NativeLightSourceKind.Missile);
        var expected = new NativeLightSource(NativeLightSourceKind.Missile, lightX, lightY, 8, nativeOffsetX, nativeOffsetY);
        Assert.Equal(expected, actual);
        Assert.Equal((lightX * 8 + nativeOffsetX, lightY * 8 + nativeOffsetY), (actual.X * 8 + actual.OffsetX, actual.Y * 8 + actual.OffsetY));
        var world = new WorldPresentation(); world.BeginLightTest(state); world.AdvanceLightTest(View(30, 30));
        var reference = new NativeDungeonLighting(48, 48);
        reference.Update([new(NativeLightSourceKind.Player, 10, 10, 7), expected]);
        Assert.Equal(reference.Levels.ToArray().Select(value => (byte)(value * 17)).ToArray(), world.LightTestPixels.ToArray());
        // A wall on the sprite tile must not suppress Elemental's light on the previous, open native light tile.
        var blocked = new HashSet<int> { 40 * 48 + 41 };
        NativeDungeonLightSources.CollectKnown(state, 5, state.Tick, sources, solidCells: blocked, width: 48);
        Assert.Equal(lightX == 40 ? 1 : 0, sources.Count(value => value.Kind == NativeLightSourceKind.Missile));
    }
    [Fact]
    public void EveryAdmittedSignedByteOffsetNormalizesWithoutChangingAbsoluteLightPositionOrAllocating()
    {
        var state = Scene(); var missile = state.Projectiles[0];
        var sources = new List<NativeLightSource>(16);
        for (var offset = -128; offset <= 127; offset++) {
            missile.NativeAnimation.LightOffsetX = offset; missile.NativeAnimation.LightOffsetY = -offset - 1;
            NativeDungeonLightSources.CollectKnown(state, 5, state.Tick, sources);
            var value = Assert.Single(sources, value => value.Kind == NativeLightSourceKind.Missile);
            Assert.Equal((30 * 8 + offset, 30 * 8 - offset - 1), (value.X * 8 + value.OffsetX, value.Y * 8 + value.OffsetY));
            Assert.InRange(value.OffsetX, -4, 4); Assert.InRange(value.OffsetY, -4, 4);
        }
        Action<int> sample = _ => NativeDungeonLightSources.CollectKnown(state, 5, state.Tick, sources);
        HotPathAllocation.Warm(sample); Assert.Equal(0, HotPathAllocation.Measure(sample, 1024).Bytes);
    }
    [Fact]
    public void IdleFramesAndCameraOnlyScrollingReuseTheLightmapAndRetainedTerrain()
    {
        var state = Scene(); var world = new WorldPresentation(); world.BeginLightTest(state);
        var first = View(15, 15); world.AdvanceLightTest(first);
        Assert.True(world.LightTestRetention(first).HasFlag(NativeSceneRefresh.Geometry));
        var uploads = world.LightTestUploads; var origins = world.LightTestOriginUpdates; var pixels = world.LightTestPixels.ToArray();
        for (var i = 1; i <= 64; i++) {
            var view = View(15 + i / 64d, 15 + i / 128d);
            world.AdvanceLightTest(view);
            Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
        }
        Assert.Equal(uploads, world.LightTestUploads); Assert.Equal(pixels, world.LightTestPixels.ToArray());
        Assert.True(world.LightTestOriginUpdates > origins);
        var afterScroll = world.LightTestOriginUpdates;
        for (var i = 0; i < 32; i++) world.AdvanceLightTest(View(16, 15.5));
        Assert.Equal(afterScroll, world.LightTestOriginUpdates); Assert.Equal(uploads, world.LightTestUploads);
    }

    [Fact]
    public void MovingAndExpiredMissilesUpdateOnlyTheLightTextureAndNeverLeaveAGhostLight()
    {
        var state = Scene(); var world = new WorldPresentation(); world.BeginLightTest(state);
        var view = View(15, 15); var missile = state.Projectiles[0]; missile.TraveledX = 0; missile.TraveledY = 0;
        missile.NativeAnimation.LightOffsetX = 0; missile.NativeAnimation.LightOffsetY = 0;
        missile.PositionX = 30; missile.PositionY = 30;
        world.AdvanceLightTest(view); world.LightTestRetention(view);
        Assert.Equal(0, world.LightTestLevelAt(30, 30)); var uploads = world.LightTestUploads;
        missile.TraveledX = 64 << 16; missile.TraveledY = 64 << 16;
        world.AdvanceLightTest(view); Assert.Equal(uploads, world.LightTestUploads); // Sprite-only movement cannot move a retained native light.
        missile.PositionX = 33; missile.PositionY = 31; missile.NativeAnimation.LightOffsetX = 0; missile.NativeAnimation.LightOffsetY = 0;
        world.AdvanceLightTest(view); Assert.True(world.LightTestUploads > uploads);
        Assert.Equal(0, world.LightTestLevelAt(33, 31));
        Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
        state.Projectiles.Clear(); world.AdvanceLightTest(view);
        Assert.Equal(15, world.LightTestLevelAt(33, 31)); Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
    }

    [Fact]
    public void PortalGrowthAndRemovalUpdateTheLightTextureWithoutRebuildingTerrain()
    {
        var state = Scene(); state.Projectiles.Clear();
        var portal = new PortalSnapshot { PortalId = 100, OwnerEntityId = 1, Bidirectional = true, RemainingTicks = 100,
            SourceLevelId = 5, SourcePositionX = 30, SourcePositionY = 30, DestinationLevelId = 0 };
        state.Portals.Add(portal);
        var world = new WorldPresentation(); world.BeginLightTest(state); var view = View(15, 15);
        world.AdvanceLightTest(view); world.LightTestRetention(view);
        Assert.Equal(15, world.LightTestLevelAt(30, 30)); var uploads = world.LightTestUploads;
        portal.RemainingTicks = 99; world.AdvanceLightTest(view);
        Assert.True(world.LightTestUploads > uploads); Assert.Equal(0, world.LightTestLevelAt(30, 30));
        Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
        portal.RemainingTicks = 1; world.AdvanceLightTest(view);
        Assert.True(world.LightTestLevelAt(40, 30) < 15); uploads = world.LightTestUploads;
        world.AdvanceLightTest(view); Assert.Equal(uploads, world.LightTestUploads);
        state.Portals.Clear(); world.AdvanceLightTest(view);
        Assert.Equal(15, world.LightTestLevelAt(30, 30));
        Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
    }

    [Fact]
    public void TownHasNoShadingMaterialAndReturningToADungeonRestoresTheLightmap()
    {
        var state = Scene(); var world = new WorldPresentation(); world.BeginLightTest(state);
        world.AdvanceLightTest(View(15, 15)); Assert.True(world.HasLightTestMaterial);
        world.SwitchLightTestLevel(0); world.AdvanceLightTest(null); Assert.False(world.HasLightTestMaterial);
        world.SwitchLightTestLevel(5); world.AdvanceLightTest(View(15, 15)); Assert.True(world.HasLightTestMaterial);
        state.Players[0].LevelId = 0; var town = new WorldPresentation(); town.BeginLightTest(state);
        town.AdvanceLightTest(null); Assert.False(town.HasLightTestMaterial); Assert.Equal(0, town.LightTestUploads);
    }

    [Fact]
    public void RetainedContentAndActorsShadeAtTheirNativeCellRatherThanTheTopOfTheirSprite()
    {
        // Every retained actor kind uses its native cell, independently of its sprite height.
        // Height and animation offsets change sprite pixels, never the native cell's light-table selection.
        Assert.Equal(new Godot.Vector2(30, 29), WorldPresentation.LightTestCell(30, 29));
        var field = new NativeDungeonLighting(48, 48); field.Update([new(NativeLightSourceKind.Player, 30, 29, 8)]);
        var cell = WorldPresentation.LightTestCell(30, 29);
        Assert.Equal(200, NativeDungeonLighting.ShadeChannel(field.At((int)cell.X, (int)cell.Y), 200));
        Assert.Equal(0, NativeDungeonLighting.ShadeChannel(field.At(30, 15), 200));
    }

    [Fact]
    public void WarmIdleAndMovingLightingFramesAllocateNoManagedBytes()
    {
        var state = Scene(); var world = new WorldPresentation(); world.BeginLightTest(state);
        var view = View(15, 15);
        state.Portals.Add(new PortalSnapshot { PortalId = 100, OwnerEntityId = 1, Bidirectional = true, RemainingTicks = 99,
            SourceLevelId = 5, SourcePositionX = 30, SourcePositionY = 30, DestinationLevelId = 0 });
        Action<int> idle = _ => world.AdvanceLightTest(view);
        HotPathAllocation.Warm(idle); Assert.Equal(0, HotPathAllocation.Measure(idle, 1024).Bytes);
        Action<int> moving = i => {
            var step = (i % 8) / 8d;
            var movingView = View(15 + step, 15 + step);
            state.Projectiles[0].TraveledX = (16 + i % 8) << 16;
            state.Portals[0].RemainingTicks = (uint)(99 - i % 16);
            world.AdvanceLightTest(movingView, new ClientPresentationPosition(10 + step, 10));
        };
        HotPathAllocation.Warm(moving); Assert.Equal(0, HotPathAllocation.Measure(moving, 128).Bytes);
    }

    private static NativeSceneViewport View(double x, double y) => NativeSceneViewport.Create(808, 520, 48, 48, x, y);
    private static Snapshot Scene() => new() {
        Tick = 1, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10, LightRadius = 7 } },
        Projectiles = { new ProjectileSnapshot { EntityId = 20, LevelId = 5, PositionX = 30, PositionY = 30,
            StartX = 30, StartY = 30, TraveledX = 16 << 16, TraveledY = 4 << 16,
            NativeAnimation = new() { LightRadius = 8, LightOffsetX = 3, LightOffsetY = -1 } } },
    };
}
