using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Devilution.Tools.NativeMonsterArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeStoneArtTests
{
    [Fact]
    public void StoneFramesUseTheNativeTrnAfterTheBaseRemapAndOverrideUniqueColours()
    {
        using var f = new NativeMonsterArtFixture(); var o = f.Options();
        NativeMonsterArtCompiler.Import(o, NativeMonsterArtFixture.Selection());
        var json = File.ReadAllText(Path.Combine(o.OutputRoot, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var c, out var errors), string.Join(" ", errors));
        foreach (var location in new[] { "cathedral", "catacombs" }) {
            Assert.True(c!.TryGetClip(0, null, location, 1, out var clip, petrified: true));
            Assert.True(clip.Key.Petrified); Assert.True(c.TryGetAtlas(clip.AtlasId, out var atlas));
            var png = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(o.OutputRoot, atlas.Path)));
            var region = clip.Frame(0, 0); var channel = location == "cathedral" ? 0 : 1;
            Assert.Equal(33, png.Rgba[((region.Y + 1) * png.Width + region.X) * 4 + channel]);
            Assert.False(c.TryGetClip(0, 0, location, 1, out _, petrified: true));
        }
        var presentation = new NativeMonsterPresentation();
        var state = new MonsterSnapshot { EntityId = 8, LevelId = 1, NativeMonsterType = 0, NativeUniqueType = 0, Direction = 3, Moving = true, MovementStartedTick = 100, MovementEffectTick = 104 };
        Assert.True(presentation.TryResolve(c, state, NativeMonsterArtFixture.Hash, 1, 100, 102, out var walking, out _));
        state.Petrified = true;
        Assert.True(presentation.TryResolve(c, state, NativeMonsterArtFixture.Hash, 1, 103, 110, out var frozen, out _));
        Assert.True(frozen.Clip.Key.Petrified); Assert.Equal((walking.Graphic, walking.Frame, walking.Direction), (frozen.Graphic, frozen.Frame, frozen.Direction));
        Assert.True(presentation.TryResolve(c, state, NativeMonsterArtFixture.Hash, 1, 120, 150, out var still, out _));
        Assert.Equal(frozen, still);
        state.Petrified = false; Assert.True(presentation.TryResolve(c, state, NativeMonsterArtFixture.Hash, 1, 160, 160, out var restored, out _));
        Assert.False(restored.Clip.Key.Petrified); Assert.Equal(0, restored.Clip.Key.Unique);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void NewCatalogsRejectMissingStoneClipsOrTranslationIdentity(bool removeSource)
    {
        using var f = new NativeMonsterArtFixture(); var data = f.Import();
        data = removeSource ? data with { SourceHashes = data.SourceHashes.Where(s => s.Path != "plrgfx/stone.trn").ToArray() }
            : data with { Clips = data.Clips.Where(c => !c.Petrified).ToArray(), Atlases = data.Atlases.Where(a => data.Clips.Any(c => !c.Petrified && c.AtlasId == a.Id)).ToArray() };
        data = data with { PackId = NativeMonsterCatalogFormat.PackId(data) };
        Assert.False(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(data, NativeMonsterCatalogFormat.Json), out _, out _));
    }
    [Fact]
    public void MissingOrMalformedStoneTranslationAbortsPublicationAndOldCatalogsStillLoad()
    {
        using var f = new NativeMonsterArtFixture(); f.Write("plrgfx/stone.trn", new byte[255]);
        var o = f.Options(); Assert.Throws<InvalidDataException>(() => NativeMonsterArtCompiler.Import(o, NativeMonsterArtFixture.Selection()));
        Assert.False(Directory.Exists(o.OutputRoot));
        var old = NativeMonsterPresentationTests.Data(); Assert.Equal(1, old.SchemaVersion);
        Assert.True(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(old, NativeMonsterCatalogFormat.Json), out _, out _));
    }
}
