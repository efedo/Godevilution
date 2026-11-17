using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Devilution.Tools.NativeItemArt;
using Devilution.Tools.NativeMissileArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHellSpriteCoverageTests
{
    private static NativeSpriteBinding[] Bindings => Enumerable.Range(13, 4)
        .Select(level => new NativeSpriteBinding(ItemArtFixture.Hash, (uint)level, "hell")).ToArray();

    [Fact]
    public void EveryHellDropFloorAliasAndHudIconUsesL4PaletteAndResolvesThroughPresentation()
    {
        using var f = new ItemArtFixture(); f.Write("levels/l4data/l4_1.pal", Palette());
        NativeItemArtCompiler.Import(f.Options, Bindings);
        var data = JsonSerializer.Deserialize<NativeSpriteCatalogData>(File.ReadAllText(Path.Combine(f.Output, NativeItemArtCompiler.CatalogFileName)), NativeSpriteCatalogFormat.Json)!;
        var catalog = NativeItemArtTests.Parse(data); var presentation = new NativeItemPresentation();
        Assert.Contains(data.Sources, value => value.Path == "levels/l4data/l4_1.pal");
        Assert.DoesNotContain(data.Sources, value => value.Path == "levels/l2data/l2_1.pal");
        for (uint level = 13; level <= 16; level++) {
            for (var drop = 0; drop < 35; drop++) Assert.True(catalog.TryGetClip("drop", drop, ItemArtFixture.Hash, level, out _));
            for (var cursor = 0; cursor < 168; cursor++) {
                var state = new ItemStateSnapshot { NativeCursorGraphic = cursor };
                Assert.True(NativeItemPresentation.TryIcon(catalog, state, ItemArtFixture.Hash, level, out _));
                if (f.Mapping[cursor] < 35) Assert.True(presentation.TryFloor(catalog,
                    new WorldItemSnapshot { EntityId = (uint)cursor + 1, LevelId = level, State = state }, ItemArtFixture.Hash, level, 100, out _));
            }
        }
    }

    [Fact]
    public void EveryHellMissileDirectionAndPhaseResolvesThroughTheRealCursorSelectorWithL4Palette()
    {
        using var f = new MissileArtFixture(); f.Write("levels/l4data/l4_1.pal", Palette());
        NativeMissileArtCompiler.Import(new(f.Root, f.Metadata, [], f.Output), Bindings);
        var data = JsonSerializer.Deserialize<NativeSpriteCatalogData>(File.ReadAllText(Path.Combine(f.Output, NativeMissileArtCompiler.CatalogFileName)), NativeSpriteCatalogFormat.Json)!;
        var catalog = NativeItemArtTests.Parse(data);
        Assert.Contains(data.Sources, value => value.Path == "levels/l4data/l4_1.pal");
        Assert.DoesNotContain(data.Sources, value => value.Path == "levels/l2data/l2_1.pal");
        foreach (var d in NativeMissileGraphics.All.Where(value => value.Name.Length != 0))
            for (uint level = 13; level <= 16; level++)
                for (var direction = 0; direction < d.Groups; direction++)
                    for (var frame = 0; frame < d.Lengths[direction]; frame++) {
                        var state = new ProjectileSnapshot { RemainingTicks = 99, NativeAnimation = new() {
                            Graphic = (uint)d.Id, Direction = (uint)direction, Frame = (uint)frame, FrameCount = (uint)d.Lengths[direction],
                            TicksPerFrame = (uint)(d.Animated ? Math.Max(1, d.Delays[direction]) : 0), Loop = true,
                        } };
                        Assert.True(NativeMissilePresentation.TryResolve(catalog, state, ItemArtFixture.Hash, level, 100, 100, out var selected));
                        Assert.Equal((direction, frame), (selected.Region.Direction, selected.Region.Frame));
                    }
    }

    private static byte[] Palette()
    {
        var palette = new byte[768]; for (var i = 0; i < 256; i++) palette[i * 3 + 2] = (byte)i;
        return palette;
    }
}
