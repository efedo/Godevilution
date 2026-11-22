using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeHellLightingTests
{
    [Fact]
    public void EveryHellPaletteEntryMatchesNativeMakeLightTableIncludingTheLavaRamps()
    {
        for (byte shade = 0; shade < 16; shade++) for (var index = 0; index < 256; index++) {
            var expected = NativeDungeonLighting.Remap(shade, (byte)index);
            // lighting.cpp DTYPE_HELL: both halves of entries 1..31 are written in native loop order.
            if (shade < 15) for (var j = 0; j < 16; j++) {
                var color = (byte)(16 * (15 - shade) / 16 * (j + 1));
                if (index == j + 1 || index == 31 - j) expected = (byte)(1 + (color >> 4));
            }
            Assert.Equal(expected, NativeDungeonLighting.Remap(shade, (byte)index, hell: true));
        }
        Assert.Equal(1, NativeDungeonLighting.Remap(0, 1, hell: true));
        Assert.Equal(16, NativeDungeonLighting.Remap(0, 16, hell: true));
        Assert.Equal(1, NativeDungeonLighting.Remap(14, 31, hell: true));
        Assert.Equal(0, NativeDungeonLighting.Remap(15, 16, hell: true));
    }

    [Theory]
    [InlineData(13U, false)] [InlineData(14U, false)] [InlineData(15U, true)] [InlineData(16U, true)]
    public void HellUsesItsOwnLuminanceForEveryCanvasAndNeverUsesCavesLavaPieceNumbers(uint level, bool smooth)
    {
        var state = Scene(level);
        state.Objects.Add(new ObjectSnapshot { EntityId = 2, LevelId = level, PositionX = 25, PositionY = 25, NativeObjectId = 44 });
        state.Corpses.Add(new CorpseSnapshot { EntityId = 3, LevelId = level, PositionX = 32, PositionY = 32, NativeUniqueType = 1 });
        state.Projectiles.Add(new ProjectileSnapshot { EntityId = 4, LevelId = level, PositionX = 36, PositionY = 36,
            NativeAnimation = new() { LightRadius = 8 } });
        var pieces = new uint[48 * 48]; pieces[12 * 48 + 24] = 55; // L3's lava number has no Hell terrain meaning.
        var world = new WorldPresentation(); world.BeginLightTest(state, pieces: pieces); world.SetSmoothLighting(smooth);
        world.AdvanceLightTest(View());
        Assert.Equal(15, world.LightTestLevelAt(24, 12));
        Assert.Equal(0, world.LightTestLevelAt(25, 25));
        Assert.Equal(0, world.LightTestLevelAt(32, 32));
        Assert.Equal(0, world.LightTestLevelAt(36, 36));
        Assert.Equal(Enumerable.Range(0, 16).Select(shade => NativeDungeonLighting.ShadeChannel((byte)shade, 255, hell: true)), world.LightTestLuminance.ToArray());
        Assert.Contains("native_light_luminance", world.LightTestActiveShader);
        world.SwitchLightTestLevel(9); world.AdvanceLightTest(View());
        Assert.Equal(Enumerable.Range(0, 16).Select(shade => NativeDungeonLighting.ShadeChannel((byte)shade, 255)), world.LightTestLuminance.ToArray());
        world.SwitchLightTestLevel(level); world.AdvanceLightTest(View());
        Assert.Equal(Enumerable.Range(0, 16).Select(shade => NativeDungeonLighting.ShadeChannel((byte)shade, 255, hell: true)), world.LightTestLuminance.ToArray());
        world.SwitchLightTestLevel(0); world.AdvanceLightTest(View()); Assert.False(world.HasLightTestMaterial);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void WarmedHellFramesAndFractionalCameraScrollingReuseTerrainAndAllocateZero(bool smooth)
    {
        var state = Scene(13); var world = new WorldPresentation(); world.BeginLightTest(state); world.SetSmoothLighting(smooth);
        var view = View(); world.AdvanceLightTest(view); world.LightTestRetention(view);
        var uploads = world.LightTestUploads;
        Action<int> sample = _ => world.AdvanceLightTest(view);
        HotPathAllocation.Warm(sample); Assert.Equal(0, HotPathAllocation.Measure(sample, 1024).Bytes);
        for (var i = 1; i <= 32; i++) {
            var next = NativeSceneViewport.Create(808, 520, 48, 48, 15 + i / 64d, 15 + i / 128d);
            world.AdvanceLightTest(next);
            Assert.False(world.LightTestRetention(next).HasFlag(NativeSceneRefresh.Geometry));
        }
        Assert.Equal(uploads, world.LightTestUploads);
    }

    [Fact]
    public void WarmedBetrayerPortalLightingCollectsThePortalWithoutAllocating()
    {
        var state = Scene(15);
        state.LevelGeometry.Add(new LevelGeometrySnapshot {
            LevelId = 15, WarpTriggers = { new WarpTriggerSnapshot {
                WarpId = Devilution.Protocol.NativeSetLevelPresentation.BetrayerEntrance,
                Available = true, TriggerX = 15, TriggerY = 18,
            } },
        });
        var sources = new List<NativeLightSource>();
        var portals = new NativePortalPresentation();
        Action<int> sample = _ => NativeDungeonLightSources.CollectKnown(state, 15, 20, sources,
            localVisual: null, solidCells: null, width: 48, identities: null, portalPresentation: portals);
        HotPathAllocation.Warm(sample);
        Assert.Contains(sources, source => source.Kind == NativeLightSourceKind.Portal && source.X == 15 && source.Y == 18);
        Assert.Equal(0, HotPathAllocation.Measure(sample, 1024).Bytes);
    }

    private static NativeSceneViewport View() => NativeSceneViewport.Create(808, 520, 48, 48, 15, 15);
    private static Snapshot Scene(uint level) => new() { Tick = 20, Players = { new PlayerSnapshot {
        EntityId = 1, LevelId = level, PositionX = 4, PositionY = 4, LightRadius = 2 } } };
}
