using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativePlayerArt;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterPagedAtlasTests
{
    [Fact]
    public void OversizedNativeSheetsKeepEveryFrameAnchorAndUseBoundedDirectionPages()
    {
        using var f = new NativeMonsterArtFixture(); f.WriteMetadata(width: 256, frames: "20,20,20,20,20,20");
        var sheet = NativeMonsterArtFixture.Sheet(20, 256, 256);
        foreach (var suffix in "nwahds") f.Write($"monsters/test/test{suffix}.cl2", sheet);
        var options = f.Options(); NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection());
        var json = File.ReadAllText(Path.Combine(options.OutputRoot, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        Assert.True(catalog!.TryGetClip(0, null, "cathedral", 1, out var clip));
        Assert.All(catalog.Atlases, atlas => Assert.InRange((long)atlas.Width * atlas.Height, 1, NativePlayerArtPng.MaximumAtlasPixels));
        Assert.Equal(20, clip.FrameCount);
        for (var direction = 0; direction < 8; direction++) for (var frame = 0; frame < 20; frame++) {
            var region = clip.Frame(direction, frame); Assert.NotNull(region.AtlasId);
            Assert.Equal((-128, -255), (region.AnchorX, region.AnchorY));
            Assert.True(catalog.TryGetAtlas(region.AtlasId!.Value, out var page));
            Assert.InRange(region.X + region.Width, 1, page.Width); Assert.InRange(region.Y + region.Height, 1, page.Height);
            var state = new MonsterSnapshot { EntityId = 1, LevelId = 1, NativeMonsterType = 0, Direction = direction,
                Animation = new() { Graphic = MonsterGraphic.Stand, Frame = (uint)frame, FrameCount = 20, TicksPerFrame = 4 } };
            Assert.True(new NativeMonsterPresentation().TryResolve(catalog, state, NativeMonsterArtFixture.Hash, 1, 0, 0, out var draw, out var why), why);
            Assert.Equal(region.AtlasId, draw.AtlasId);
        }
        var data = JsonSerializer.Deserialize<NativeMonsterCatalogData>(json, NativeMonsterCatalogFormat.Json)!;
        var first = data.Clips[0]; var badFrames = first.Frames.ToArray(); badFrames[0] = badFrames[0] with { AtlasId = int.MaxValue };
        var badClips = data.Clips.ToArray(); badClips[0] = first with { Frames = badFrames };
        var bad = data with { Clips = badClips }; bad = bad with { PackId = NativeMonsterCatalogFormat.PackId(bad) };
        Assert.False(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(bad, NativeMonsterCatalogFormat.Json), out _, out _));
    }

    [Fact]
    public void HistoricalSmallClipsRetainTheirSingleAtlasPayload()
    {
        using var f = new NativeMonsterArtFixture(); var options = f.Options();
        NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection());
        var json = File.ReadAllText(Path.Combine(options.OutputRoot, NativeMonsterArtCompiler.CatalogFileName));
        var data = JsonSerializer.Deserialize<NativeMonsterCatalogData>(json, NativeMonsterCatalogFormat.Json)!;
        Assert.All(data.Clips.SelectMany(clip => clip.Frames), frame => Assert.Null(frame.AtlasId));
        Assert.True(NativeMonsterCatalog.TryParse(json, out _, out _));
    }
}
