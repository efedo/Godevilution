using System.Buffers.Binary;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeSceneArt;
using Devilution.Tools.NativeTownerArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeWorldPaletteTests
{
    [Theory]
    [InlineData(0, 255, 0)]
    [InlineData(15, 128, 0)]
    [InlineData(14, 0, 0)]
    [InlineData(14, 1, 15)]
    [InlineData(14, 2, 0)]
    [InlineData(7, 128, 131)]
    [InlineData(7, 133, 0)]
    [InlineData(4, 160, 164)]
    public void LightTableUsesNativeRampWidthsBlackAndTerminalWhite(int level, byte index, byte expected)
        => Assert.Equal(expected, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Cathedral, level, index, 0));

    [Fact]
    public void CavesCyclesPaletteOutputAndHellCyclesLightTableInput()
    {
        Assert.Equal(2, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, 0, 1, 1));
        Assert.Equal(1, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, 0, 31, 1));
        Assert.Equal(32, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, 0, 32, 1));
        Assert.Equal(31, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, 14, 16, 1));
        Assert.Equal(15, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, 0, 15, 0));
        Assert.Equal(16, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, 0, 15, 1));
        Assert.Equal(9, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, 7, 15, 1));
        Assert.Equal(0, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, 15, 15, 1));
        Assert.Equal(15, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, NativeWorldPalette.FullBrightRow, 15, 1));
        Assert.Equal(0, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, 15, 31, 1));
        Assert.Equal(31, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Town, 15, 31, 10));
        Assert.Equal(31, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Catacombs, 0, 31, 10));

        var trn = new byte[256]; trn[4] = 31;
        Assert.Equal(1, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Caves, NativeWorldPalette.InfravisionRow, 4, 1, trn));
        Assert.Equal(31, NativeWorldPalette.ResolveIndex(NativeSceneLocation.Hell, NativeWorldPalette.InfravisionRow, 4, 1, trn));
    }

    [Fact]
    public void CycleAdvancesOncePerPresentedTickAndStopsAtEpochBoundaries()
    {
        var clock = new NativeWorldPaletteCycle();
        Assert.Equal(0, clock.Advance(9, NativeSceneLocation.Caves, 800.9));
        Assert.Equal(0, clock.Advance(9, NativeSceneLocation.Caves, 800.99));
        Assert.Equal(1, clock.Advance(9, NativeSceneLocation.Caves, 801.01));
        Assert.Equal(30, clock.Advance(9, NativeSceneLocation.Caves, 830.4));
        Assert.Equal(0, clock.Advance(9, NativeSceneLocation.Caves, 831));
        Assert.Equal(0, clock.Advance(13, NativeSceneLocation.Hell, 832));
        Assert.Equal(2, clock.Advance(13, NativeSceneLocation.Hell, 834.2));
        Assert.Equal(0, clock.Advance(13, NativeSceneLocation.Hell, 800));
        clock.Reset();
        Assert.Equal(0, clock.Advance(13, NativeSceneLocation.Hell, 1500));
        Assert.Equal(0, clock.Advance(0, NativeSceneLocation.Town, 1501));
        Assert.Equal(0, clock.Advance(0, NativeSceneLocation.Town, 1532));
    }

    [Fact]
    public void VariantSelectionIsStablePerLayoutAndCanReachEveryNativePalette()
    {
        var variants = Enumerable.Range(1, 500)
            .Select(tile => NativeWorldPalette.SelectVariant(9, [1, 2, (uint)tile])).Distinct().Order().ToArray();
        Assert.Equal(new[] { 1, 2, 3, 4 }, variants);
        Assert.Equal(NativeWorldPalette.SelectVariant(9, [1, 2, 3]), NativeWorldPalette.SelectVariant(9, new uint[] { 1, 2, 3 }));
        Assert.Equal("levels/l3data/l3_4.pal", NativeWorldPalette.Path(NativeSceneLocation.Caves, 4));
        Assert.Equal("levels/l4data/l4_2.pal", NativeWorldPalette.Path(NativeSceneLocation.Hell, 2));
        Assert.Equal("levels/towndata/town.pal", NativeWorldPalette.Path(NativeSceneLocation.Town, 2));
    }

    [Fact]
    public void RetainedMaterialsSharePalettePhaseAcrossSmoothToggleAndCutItOnLevelChange()
    {
        var world = new WorldPresentation();
        var state = new Snapshot { Tick = 800, Players = { new PlayerSnapshot {
            EntityId = 7, LevelId = 9, PositionX = 20, PositionY = 20, Life = 6400, LightRadius = 10,
        } } };
        var view = NativeSceneViewport.Create(808, 520, 48, 48, 20, 20);
        world.ProvideTestPalettes(Catalog());
        world.BeginLightTest(state);
        world.AdvanceLightTest(view, tick: 800.5);
        Assert.Equal((true, 0, 31 * 18 * 768), world.PaletteBinding);
        var selected = NativeWorldPalette.Path(NativeSceneLocation.Caves, NativeWorldPalette.SelectVariant(9, []));
        Assert.Equal(selected, world.ActiveNativeDungeonPalette);
        world.AdvanceLightTest(view, tick: 803.25);
        Assert.Equal(3, world.PaletteBinding.Phase);
        world.SetSmoothLighting(true);
        world.AdvanceLightTest(view, tick: 803.5);
        Assert.Equal((true, 3, 31 * 18 * 768), world.PaletteBinding);
        world.AdvanceLightTest(null, tick: 803.75);
        Assert.False(world.PaletteBinding.Active);
        Assert.Null(world.ActiveNativeDungeonPalette);
        world.AdvanceLightTest(view, tick: 804.25);
        Assert.Equal((true, 4, 31 * 18 * 768), world.PaletteBinding);
        Assert.Equal(selected, world.ActiveNativeDungeonPalette);
        world.SwitchLightTestLevel(13);
        world.AdvanceLightTest(view, tick: 810.25);
        Assert.Equal((true, 0, 31 * 18 * 768), world.PaletteBinding);
        world.SwitchLightTestLevel(0);
        world.AdvanceLightTest(view, tick: 813);
        Assert.False(world.HasLightTestMaterial);
        Assert.Null(world.ActiveNativeDungeonPalette);
    }

    [Fact]
    public void WarmIndexedFramesAdvanceThePhaseWithoutAllocatingOrRebindingTheLookup()
    {
        var world = new WorldPresentation();
        var state = new Snapshot { Tick = 800, Players = { new PlayerSnapshot {
            EntityId = 7, LevelId = 9, PositionX = 20, PositionY = 20, Life = 6400, LightRadius = 10,
        } } };
        var view = NativeSceneViewport.Create(808, 520, 48, 48, 20, 20);
        world.ProvideTestPalettes(Catalog());
        world.BeginLightTest(state);
        world.SetSmoothLighting(true);
        world.AdvanceLightTest(view, tick: 800);
        var texture = world.PaletteTexture;
        var tick = 800;
        Action<int> advance = _ => world.AdvanceLightTest(view, tick: ++tick);
        HotPathAllocation.Warm(advance);
        Assert.Equal(0, HotPathAllocation.Measure(advance, 1000).Bytes);
        Assert.Same(texture, world.PaletteTexture);
        Assert.Equal((tick - 800) % 31, world.PaletteBinding.Phase);
    }

    private static NativeUiCatalog Catalog()
    {
        var rgb = new byte[768];
        for (var i = 0; i < 256; i++) rgb[i * 3] = (byte)i;
        var palettes = new[] { NativeSceneLocation.Caves, NativeSceneLocation.Hell }
            .SelectMany(location => Enumerable.Range(1, 4).Select(variant => new NativeUiPalette(NativeWorldPalette.Path(location, variant), rgb)))
            .ToArray();
        var infra = new NativeUiTranslation(NativeWorldPalette.InfraTranslation, new byte[256]);
        var data = new NativeUiCatalogData(1, "", [
            ..palettes.Select(value => new NativeSpriteSource(value.Id, NativeSpriteCatalogFormat.Sha256(rgb))),
            new(infra.Id, NativeSpriteCatalogFormat.Sha256(infra.Indices)),
        ], palettes, [infra], [], []);
        // UI reader permits zero fonts for standalone packs, but requires a raster for runtime catalog admission.
        var sheet = new NativeUiSheet("test", palettes[0].Id, palettes[0].Id, true,
            new("atlases/000.idx", 1, 1, 1, new string('a', 64)), [new(0, 0, 1, 1)]);
        data = data with { Sheets = [sheet] };
        data = data with { PackId = NativeUiCatalogFormat.PackId(data) };
        Assert.True(NativeUiCatalog.TryParse(JsonSerializer.SerializeToUtf8Bytes(data, NativeUiCatalogFormat.Json), out var catalog, out var error), error);
        return catalog!;
    }

    [Fact]
    public void AllWorldAtlasWritersPreserveTheExactIndicesAfterTheirTrnsAndPadding()
    {
        var palette = new NativePlayerPalette(new byte[768]); // Different indices intentionally have the same RGB.
        var first = Enumerable.Range(0, 256).Select(index => (byte)index).ToArray();
        first[1] = 31;
        var second = (byte[])first.Clone(); second[31] = 73;
        var player = NativePlayerArtPng.EncodeAtlas(new NativeCl2Sheet([[new NativeCl2Frame(2, 2, [32, 1, 1, 32], [255, 255, 255, 255])]]),
            palette, first, second, allowPartialDirections: true);
        var sprite = NativeTownerArtPng.EncodeAtlas(new NativeTownerCelSheet([[new NativeTownerCelFrame(2, 1, [1, 32], [255, 255])]]), palette, first);
        var scene = NativeSceneArtPng.EncodeAtlas([new NativeSceneRaster(2, 1, [31, 32], [255, 255])], 1, 2, 1, 0, palette.Rgb);
        Assert.Equal(new byte[] { 73, 32, 32, 73 }, NativeWorldAtlasIndices.Decode(player, 2, 2));
        Assert.Equal(new byte[] { 31, 32 }, NativeWorldAtlasIndices.Decode(sprite.Png, 2, 1));
        Assert.Equal(new byte[] { 31, 32 }, NativeWorldAtlasIndices.Decode(scene, 2, 1));
        Assert.Null(NativeWorldAtlasIndices.Decode(scene, 1, 1));
        Assert.Null(NativeWorldAtlasIndices.Decode(scene, 3, 1));
        var positions = scene.AsSpan().IndexOf(NativeWorldAtlasIndices.ChunkName);
        Assert.True(positions >= 12);
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(scene.AsSpan(positions - 4));
        var legacyPng = scene[..(positions - 4)].Concat(scene[(positions + length + 8)..]).ToArray();
        Assert.Null(NativeWorldAtlasIndices.Decode(legacyPng, 2, 1));
        BinaryPrimitives.WriteUInt32BigEndian(scene.AsSpan(positions - 4), uint.MaxValue);
        Assert.Null(NativeWorldAtlasIndices.Decode(scene, 2, 1));
    }
}
