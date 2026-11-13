using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeMonsterArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterArtImporterTests
{
    [Fact]
    public void ImportsSixGraphicsEightDirectionsBothPalettesAndUniqueVariantsWithNativeTrnComposition()
    {
        using var fixture = new NativeMonsterArtFixture();
        var options = fixture.Options();
        var result = NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection());
        Assert.Empty(result.MissingAssets);
        var json = File.ReadAllText(Path.Combine(result.OutputDirectory, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        Assert.True(catalog!.SupportsBinding(NativeMonsterArtFixture.Hash, 1));
        Assert.True(catalog.SupportsBinding(NativeMonsterArtFixture.Hash, 5));
        Assert.Equal(24, result.ClipCount);
        Assert.True(catalog.Atlases.Count < result.ClipCount); // Byte-identical atlases share storage.
        foreach (var location in new[] { "cathedral", "catacombs" }) {
            foreach (var unique in new int?[] { null, 0 })
                for (var graphic = 1; graphic <= 6; graphic++) {
                    Assert.True(catalog.TryGetClip(0, unique, location, graphic, out var clip));
                    Assert.Equal(new[] { 2, 3, 2, 1, 2, 3 }[graphic - 1], clip.FrameCount);
                    Assert.Equal(new[] { 4, 1, 2, 1, 2, 3 }[graphic - 1], clip.TicksPerFrame);
                    Assert.True(catalog.TryGetAtlas(clip.AtlasId, out var atlas));
                    var png = NativeMonsterArtFixture.Png(File.ReadAllBytes(Path.Combine(result.OutputDirectory, atlas.Path)));
                    Assert.Equal((atlas.Width, atlas.Height), (png.Width, png.Height));
                    for (var direction = 0; direction < 8; direction++)
                        for (var frame = 0; frame < clip.FrameCount; frame++) {
                            var region = clip.Frame(direction, frame);
                            Assert.Equal((-1, -1, 4, 2), (region.AnchorX, region.AnchorY, region.Width, region.Height));
                            // The source's first row is bottom-up. Base 5->7, 7->255->0; unique then maps 7->10 and 0->12.
                            var first = ((region.Y + 1) * png.Width + region.X) * 4;
                            var channel = location == "cathedral" ? 0 : 1;
                            Assert.Equal(unique is null ? 7 : 10, png.Rgba[first + channel]);
                            Assert.Equal(unique is null ? 0 : 12, png.Rgba[first + 4 + channel]);
                            Assert.Equal(255, png.Rgba[first + 3]); Assert.Equal(255, png.Rgba[first + 7]);
                        }
                }
        }
    }

    [Fact]
    public void MissingCl2AndUniqueTranslationAreRecordedWithoutInventingAnUntranslatedVariant()
    {
        using var fixture = new NativeMonsterArtFixture();
        File.Delete(Path.Combine(fixture.Source, "monsters/test/testa.cl2"));
        File.Delete(Path.Combine(fixture.Source, "monsters/monsters/unique.trn"));
        var data = fixture.Import();
        Assert.Contains("monsters/test/testa.cl2", data.MissingAssets);
        Assert.Contains("monsters/monsters/unique.trn", data.MissingAssets);
        Assert.DoesNotContain(data.Clips, c => c.Graphic == 3 || c.NativeUniqueType is not null);
        Assert.Contains(data.Clips, c => c.NativeUniqueType is null && c.Graphic == 1);
    }

    [Fact]
    public void ASourceWithUnusedTrailingFramesPublishesOnlyTheNativeCycle()
    {
        using var fixture = new NativeMonsterArtFixture();
        fixture.Write("monsters/test/testn.cl2", NativeMonsterArtFixture.Sheet(4));
        var data = fixture.Import();
        Assert.All(data.Clips.Where(c => c.Graphic == 1), c => Assert.Equal(2, c.FrameCount));
        Assert.True(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(data, NativeMonsterCatalogFormat.Json), out _, out _));
    }

    [Fact]
    public void StandingGolemUsesItsWalkCycleWithoutRequiringMissingStandOrHitArt()
    {
        using var fixture = new NativeMonsterArtFixture(); fixture.WriteMetadata(golem: true);
        var data = fixture.Import(unique: false, golem: true);
        var stand = Assert.Single(data.Clips.Where(c => c.Location == "cathedral" && c.Graphic == 1));
        var walk = Assert.Single(data.Clips.Where(c => c.Location == "cathedral" && c.Graphic == 2));
        Assert.Equal(walk.FrameCount, stand.FrameCount); Assert.Equal(walk.TicksPerFrame, stand.TicksPerFrame);
        Assert.Equal(walk.AtlasId, stand.AtlasId); Assert.Equal(walk.Frames, stand.Frames);
        Assert.DoesNotContain(data.Clips, c => c.Graphic == 4);
        Assert.True(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(data, NativeMonsterCatalogFormat.Json), out _, out _));
    }

    [Fact]
    public void SingleDirectionGolemDeathUsesTheSharedCl2DecoderForAllEightDirections()
    {
        var sheet = NativeMonsterArtFixture.Sheet(2);
        var start = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(sheet);
        var end = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(sheet.AsSpan(4));
        var list = sheet[start..end];
        var decoded = Devilution.Tools.NativePlayerArt.NativeCl2SpriteSheetDecoder.DecodeSingleDirection(list, 2, 2);
        Assert.Equal(8, decoded.Directions.Count);
        foreach (var direction in decoded.Directions) {
            Assert.Equal(2, direction.Count);
            Assert.Equal(decoded.Directions[0][0].Indices, direction[0].Indices);
            Assert.Equal(decoded.Directions[0][0].Opacity, direction[0].Opacity);
        }
        Assert.Throws<InvalidDataException>(() => Devilution.Tools.NativePlayerArt.NativeCl2SpriteSheetDecoder.DecodeSingleDirection(list[..8], 2, 2));
        Assert.Throws<InvalidDataException>(() => Devilution.Tools.NativePlayerArt.NativeCl2SpriteSheetDecoder.DecodeSingleDirection(list, 2, 3));
    }

    [Theory]
    [InlineData("cl2")]
    [InlineData("trn")]
    [InlineData("palette")]
    [InlineData("short-cycle")]
    [InlineData("width")]
    [InlineData("path")]
    [InlineData("rates")]
    public void MalformedInputsAbortWithoutPublishingAPartialPack(string kind)
    {
        using var fixture = new NativeMonsterArtFixture();
        switch (kind) {
        case "cl2": fixture.Write("monsters/test/testn.cl2", new byte[32]); break;
        case "trn": fixture.Write("monsters/test/base.trn", new byte[255]); break;
        case "palette": fixture.Write("levels/l1data/l1_1.pal", new byte[767]); break;
        case "short-cycle": fixture.Write("monsters/test/testw.cl2", NativeMonsterArtFixture.Sheet(1)); break;
        case "width": fixture.WriteMetadata(width: 513); break;
        case "path": fixture.WriteMetadata(suffix: "../escape"); break;
        case "rates":
            var metadata = Path.Combine(fixture.Metadata, "monsters/monstdat.tsv");
            File.WriteAllText(metadata, File.ReadAllText(metadata).Replace("4,1,2,1,2,3", "4,0,2,1,2,3", StringComparison.Ordinal)); break;
        }
        var options = fixture.Options();
        Assert.Throws<InvalidDataException>(() => NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection()));
        Assert.False(Directory.Exists(options.OutputRoot));
        Assert.Empty(Directory.EnumerateDirectories(fixture.Root, ".*.staging-*"));
    }

    [Fact]
    public void AnExistingOutputIsNeverOverwritten()
    {
        using var fixture = new NativeMonsterArtFixture();
        Assert.Throws<IOException>(() => NativeMonsterArtCompiler.Import(fixture.Options(fixture.Root), NativeMonsterArtFixture.Selection()));
    }
    [Fact]
    public void MissingWormSheetsStillPublishAValidOptionalPackForSetup()
    {
        using var fixture = new NativeMonsterArtFixture();
        var metadata = Path.Combine(fixture.Metadata, "monsters/monstdat.tsv");
        var lines = File.ReadAllLines(metadata);
        var row = lines[1].Split('\t'); row[1] = "worm/worm"; row[2] = ""; row[4] = "2,3,2,1,2,0"; row[6] = "false";
        File.WriteAllLines(metadata, new[] { lines[0] }.Concat(Enumerable.Range(0, 60).Select(_ => string.Join('\t', row))));
        var selection = NativeMonsterArtFixture.Selection(unique: false) with {
            Types = Enumerable.Range(56, 4).Select(type => new NativeMonsterTypeBinding(type, "catacombs")).ToArray(),
        };
        var result = NativeMonsterArtCompiler.Import(fixture.Options(), selection);
        Assert.Equal(0, result.ClipCount); Assert.Equal(5, result.MissingAssets.Count);
        Assert.True(NativeMonsterCatalog.TryParse(File.ReadAllText(Path.Combine(result.OutputDirectory, NativeMonsterArtCompiler.CatalogFileName)),
            out var catalog, out var errors), string.Join(" ", errors));
        Assert.Equal(result.MissingAssets, catalog!.MissingAssets);
    }

}
