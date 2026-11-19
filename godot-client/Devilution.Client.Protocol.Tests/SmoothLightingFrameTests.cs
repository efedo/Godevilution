using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class SmoothLightingFrameTests
{
    [Fact]
    public void DefaultOffKeepsDiscreteTileSamplingAndLegacyLuminanceAcrossModeSwitches()
    {
        var world = new WorldPresentation(); world.BeginLightTest(Scene()); world.AdvanceLightTest(View());
        Assert.False(world.SmoothLighting);
        // A3 extends the stepped shader with an indexed path. With legacy RGBA packs it must
        // still use the original tile-centre lookup and luminance, without any previous-map sampling.
        Assert.False(world.PaletteBinding.Active);
        Assert.Equal((false, false), world.LightTestSmoothTexturesBound);
        Assert.Contains("floor(cell + vec2(0.5))", world.LightTestActiveShader);
        Assert.DoesNotContain("native_light_previous", world.LightTestActiveShader);
        var expectedLuminance = Enumerable.Range(0, 16).Select(shade => NativeDungeonLighting.ShadeChannel((byte)shade, 255)).ToArray();
        Assert.Equal(expectedLuminance, world.LightTestLuminance.ToArray());
        var pixels = world.LightTestPixels.ToArray(); var native = world.LightTestActiveShader;
        world.SetSmoothLighting(true); world.AdvanceLightTest(View());
        Assert.NotEqual(native, world.LightTestActiveShader); Assert.Equal(pixels, world.LightTestPixels.ToArray());
        Assert.Equal((true, true, true), world.LightTestBindings);
        world.SetSmoothLighting(false); world.AdvanceLightTest(View());
        Assert.Equal(native, world.LightTestActiveShader); Assert.Equal(pixels, world.LightTestPixels.ToArray());
        Assert.Equal(expectedLuminance, world.LightTestLuminance.ToArray());
        Assert.Equal((false, false), world.LightTestSmoothTexturesBound);
    }

    [Fact]
    public void MovingLightSourcesBlendPreviousAndCurrentMapsAcrossOnePresentationTick()
    {
        var scene = Scene(); var world = new WorldPresentation(); world.BeginLightTest(scene); world.SetSmoothLighting(true);
        world.AdvanceLightTest(View(), tick: 100); Assert.Equal(0, world.LightTestSample(30, 30));
        scene.Projectiles[0].PositionX = 31;
        world.AdvanceLightTest(View(), tick: 101);
        Assert.Equal(2, world.LightTestLevelAt(30, 30)); Assert.Equal(0, world.LightTestBlend);
        Assert.Equal(0, world.LightTestSample(30, 30)); Assert.Equal(0, world.LightTestPrevious[30 * 48 + 30]);
        var uploads = world.LightTestPreviousUploads;
        world.AdvanceLightTest(View(), tick: 101.5);
        Assert.Equal(0.5f, world.LightTestBlend); Assert.Equal(1f, world.LightTestSample(30, 30));
        Assert.Equal(uploads, world.LightTestPreviousUploads);
        scene.Projectiles[0].PositionX = 30; // An interrupted blend must retain its current appearance.
        world.AdvanceLightTest(View(), tick: 101.5); Assert.Equal(1f, world.LightTestSample(30, 30));
        world.AdvanceLightTest(View(), tick: 102); Assert.Equal(0.5f, world.LightTestSample(30, 30));
        world.AdvanceLightTest(View(), tick: 102.5); Assert.Equal(0, world.LightTestSample(30, 30));
        scene.Projectiles.Clear(); world.AdvanceLightTest(View(), tick: 103);
        Assert.Equal(1, world.LightTestBlend); Assert.Equal(15, world.LightTestSample(30, 30));
        world.AdvanceLightTest(View(), tick: 104); Assert.Equal(15, world.LightTestSample(30, 30));
        world.AdvanceLightTest(View(), tick: 20); Assert.Equal(1, world.LightTestBlend); Assert.Equal(15, world.LightTestSample(30, 30));
    }

    [Fact]
    public void WallMasksIncludeSolAndVisionBlockersAndCameraScrollingOnlyChangesTheTransform()
    {
        var world = new WorldPresentation(); var scene = Scene();
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 5, Width = 48, Height = 48, NativeVisionBlockedCells = { 30 * 48 + 35 } });
        world.BeginLightTest(scene); world.SetLightTestSolids(31 * 48 + 35); world.SetSmoothLighting(true);
        world.AdvanceLightTest(View()); world.LightTestRetention(View());
        Assert.Equal(255, world.LightTestWalls[30 * 48 + 35]); Assert.Equal(255, world.LightTestWalls[31 * 48 + 35]);
        var current = world.LightTestUploads; var previous = world.LightTestPreviousUploads; var walls = world.LightTestWallUploads;
        var origins = world.LightTestOriginUpdates;
        for (var i = 1; i <= 64; i++) {
            var view = View(15 + i / 64d, 15 + i / 128d); world.AdvanceLightTest(view, tick: 100 + i / 64d);
            Assert.False(world.LightTestRetention(view).HasFlag(NativeSceneRefresh.Geometry));
        }
        Assert.Equal(current, world.LightTestUploads); Assert.Equal(previous, world.LightTestPreviousUploads);
        Assert.Equal(walls, world.LightTestWallUploads); Assert.True(world.LightTestOriginUpdates > origins);
        scene.LevelGeometry[0].NativeVisionBlockedCells.Clear(); world.AdvanceLightTest(View(), tick: 102);
        // Geometry is immutable in production; replace the list to model the next admitted geometry body.
        scene.LevelGeometry[0] = scene.LevelGeometry[0].Clone(); world.AdvanceLightTest(View(), tick: 103);
        Assert.Equal(0, world.LightTestWalls[30 * 48 + 35]); Assert.Equal(255, world.LightTestWalls[31 * 48 + 35]);
    }

    [Fact]
    public void EveryActorKindUsesThePresentedPositionWhileKeepingNativeFullLightAndBiasRules()
    {
        var scene = Scene(); var world = new WorldPresentation(); world.BeginLightTest(scene); world.SetSmoothLighting(true);
        world.AdvanceLightTest(View(), new ClientPresentationPosition(10.375, 10.125));
        world.AddLightPlayerProbe(scene.Players[0]);
        world.AddLightPlayerProbe(new PlayerSnapshot { EntityId = 2, PositionX = 33, PositionY = 30 });
        world.AddLightMonsterProbe(new MonsterSnapshot { EntityId = 3, PositionX = 33, PositionY = 30, Alive = true });
        world.AddLightItemProbe(new WorldItemSnapshot { EntityId = 4, PositionX = 33, PositionY = 30 });
        world.AddLightProbeAt(5, NativeActorLighting.Corpse(new CorpseSnapshot()), 33, 30);
        world.AddLightProbeAt(6, NativeActorLighting.Object(5), 33, 30);
        world.AddLightMissileProbe(new ProjectileSnapshot { EntityId = 7, PositionX = 31, PositionY = 30,
            StartX = 30, StartY = 30, TraveledX = 24 << 16, TraveledY = 4 << 16, NativeMissileId = "Rhino" });
        world.SetLightProbePresentedPosition(2, new(33.375, 30.125));
        world.SetLightProbePresentedPosition(3, new(33.625, 30.25));
        world.RefreshLightProbePositions(); world.AdvanceLightProbes(15);
        Assert.True(world.LightProbe(1).FullBright); Assert.Equal(-5, world.LightProbe(2).Bias);
        Assert.Equal(new Godot.Vector2(10.375f, 10.125f), world.LightProbePosition(1));
        Assert.Equal(new Godot.Vector2(33.375f, 30.125f), world.LightProbePosition(2));
        Assert.Equal(new Godot.Vector2(33.625f, 30.25f), world.LightProbePosition(3));
        foreach (var id in new uint[] { 4, 5, 6 }) Assert.Equal(new Godot.Vector2(33, 30), world.LightProbePosition(id));
        Assert.Equal(new Godot.Vector2(30.5f, 29.75f), world.LightProbePosition(7));
        Assert.True(world.LightProbeIsActor(7));
        Assert.Equal(world.LightTestSample(33.375, 30.125), world.LightProbeLevel(2));
        Assert.NotEqual(world.LightTestLevelAt(33, 30), world.LightProbeLevel(2));
        Assert.True(world.LightProbe(5).Visible); Assert.True(world.LightProbe(6).Visible); // Smooth light, not the supplied integer-15 probe.
    }

    [Fact]
    public void TownIsUnshadedAndDungeonReentryDoesNotBlendFromTheOldFloor()
    {
        var world = new WorldPresentation(); world.BeginLightTest(Scene()); world.SetSmoothLighting(true); world.AdvanceLightTest(View());
        world.SwitchLightTestLevel(0); world.AdvanceLightTest(null); Assert.False(world.HasLightTestMaterial);
        world.SwitchLightTestLevel(5); world.AdvanceLightTest(View(), tick: 1000);
        Assert.True(world.HasLightTestMaterial); Assert.Equal(1, world.LightTestBlend); Assert.Equal(0, world.LightTestSample(30, 30));
    }

    [Fact]
    public void WarmMovingAndIdleSmoothFramesAndActorBindingsAllocateNothing()
    {
        var scene = Scene(); var world = new WorldPresentation(); world.BeginLightTest(scene); world.SetSmoothLighting(true);
        world.AdvanceLightTest(View()); world.AddLightItemProbe(new WorldItemSnapshot { EntityId = 4, PositionX = 33, PositionY = 30 });
        var view = View(); Action<int> idle = _ => { world.AdvanceLightTest(view); world.AdvanceLightProbes(0); };
        HotPathAllocation.Warm(idle); Assert.Equal(0, HotPathAllocation.Measure(idle, 1024).Bytes);
        Action<int> moving = i => {
            var part = i % 8 / 8d; scene.Projectiles[0].PositionX = 30 + i % 2;
            world.AdvanceLightTest(View(15 + part, 15), new ClientPresentationPosition(10 + part, 10), 100 + i / 8d);
            world.AdvanceLightProbes(0);
        };
        HotPathAllocation.Warm(moving); Assert.Equal(0, HotPathAllocation.Measure(moving, 128).Bytes);
    }

    private static NativeSceneViewport View(double x = 15, double y = 15) => NativeSceneViewport.Create(808, 520, 48, 48, x, y);
    private static Snapshot Scene() => new() { Tick = 100,
        Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10, LightRadius = 7 } },
        Projectiles = { new ProjectileSnapshot { EntityId = 100, LevelId = 5, PositionX = 30, PositionY = 30, NativeAnimation = new() { LightRadius = 8 } } },
    };
}
