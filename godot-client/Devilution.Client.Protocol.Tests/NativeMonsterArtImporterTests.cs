using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterArtImporterTests
{
    [Fact]
    public void QuestArtIncludesTheForcedCathedralTypesAndUniqueTranslations()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        var metadata = Path.Combine(directory!.FullName, "test", "fixtures", "native-open-metadata");
        string Read(string name) => File.ReadAllText(Path.Combine(metadata, name));
        var pool = AuthoritativeCathedralPopulationCatalog.LoadTsv(
            Read(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
            Read(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
        var uniques = AuthoritativeCathedralUniqueMonsterCatalog.Load(Read(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
        NativeMonsterProfileBinding[] floors = [
            new(NativeMonsterArtFixture.Hash, 2, "cathedral"), new(NativeMonsterArtFixture.Hash, 4, "cathedral"),
        ];
        using var fixture = new NativeMonsterArtFixture();
        var ordinary = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, floors);
        var campaign = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, floors, fixture.CathedralQuests());
        foreach (var (unique, type) in new[] { (9, 51), (3, 7), (0, 34) }) {
            var variant = new NativeMonsterUniqueBinding(unique, type, "cathedral");
            Assert.DoesNotContain(variant, ordinary.UniqueTypes);
            Assert.Contains(variant, campaign.UniqueTypes);
        }
        foreach (var type in new[] { 12, 15, 31, 52 })
            Assert.Contains(new NativeMonsterTypeBinding(type, "cathedral"), campaign.Types);
        Assert.DoesNotContain(new NativeMonsterTypeBinding(52, "cathedral"), ordinary.Types);
    }

    [Fact]
    public void ImportsSixGraphicsEightDirectionsBothPalettesAndUniqueVariantsWithNativeTrnComposition()
    {
        using var fixture = new NativeMonsterArtFixture();
        var options = fixture.Options();
        var result = NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection());
        Assert.Empty(result.MissingAssets);
        Assert.Empty(File.ReadAllBytes(Path.Combine(result.OutputDirectory, ".gdignore")));
        var json = File.ReadAllText(Path.Combine(result.OutputDirectory, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        Assert.True(catalog!.SupportsBinding(NativeMonsterArtFixture.Hash, 1));
        Assert.True(catalog.SupportsBinding(NativeMonsterArtFixture.Hash, 5));
        Assert.Equal(36, result.ClipCount);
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

    [Theory]
    [InlineData("monsters/test/testn.cl2")] [InlineData("monsters/test/testw.cl2")]
    [InlineData("monsters/test/testa.cl2")] [InlineData("monsters/test/testh.cl2")]
    [InlineData("monsters/test/testd.cl2")] [InlineData("monsters/test/tests.cl2")]
    [InlineData("plrgfx/stone.trn")]
    [InlineData("monsters/test/base.trn")] [InlineData("monsters/monsters/unique.trn")]
    public void MissingRequiredSheetsAndTranslationsAbortInsteadOfPublishingAReusableIncompletePack(string path)
    {
        using var fixture = new NativeMonsterArtFixture();
        File.Delete(Path.Combine(fixture.Source, path));
        var options = fixture.Options();
        var error = Assert.Throws<InvalidDataException>(() => NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection()));
        Assert.Contains(path, error.Message);
        Assert.False(Directory.Exists(options.OutputRoot));
        Assert.Empty(Directory.EnumerateDirectories(fixture.Root, ".*.staging-*"));
    }

    [Fact]
    public void ZeroFrameAndDisabledSpecialSheetsAreNotRequired()
    {
        using var fixture = new NativeMonsterArtFixture();
        fixture.WriteMetadata(frames: "2,3,2,0,2,3");
        var metadata = Path.Combine(fixture.Metadata, "monsters/monstdat.tsv");
        File.WriteAllText(metadata, File.ReadAllText(metadata).Replace("\ttrue\n", "\tfalse\n", StringComparison.Ordinal));
        File.Delete(Path.Combine(fixture.Source, "monsters/test/testh.cl2"));
        File.Delete(Path.Combine(fixture.Source, "monsters/test/tests.cl2"));
        var data = fixture.Import();
        Assert.Empty(data.MissingAssets); Assert.DoesNotContain(data.Clips, c => c.Graphic is 4 or 6);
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
        var stand = Assert.Single(data.Clips.Where(c => !c.Petrified && c.Location == "cathedral" && c.Graphic == 1));
        var walk = Assert.Single(data.Clips.Where(c => !c.Petrified && c.Location == "cathedral" && c.Graphic == 2));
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
    [Theory]
    [InlineData(55, false)] [InlineData(56, true)] [InlineData(57, true)]
    [InlineData(58, true)] [InlineData(59, true)] [InlineData(60, false)]
    public void OnlyExplicitUnusedWormTypesMayPublishWithMissingSheets(int type, bool optional)
    {
        using var fixture = new NativeMonsterArtFixture();
        var metadata = Path.Combine(fixture.Metadata, "monsters/monstdat.tsv");
        var lines = File.ReadAllLines(metadata);
        var row = lines[1].Split('\t'); row[1] = "worm/worm"; row[2] = ""; row[4] = "2,3,2,1,2,0"; row[6] = "false";
        File.WriteAllLines(metadata, new[] { lines[0] }.Concat(Enumerable.Range(0, 61).Select(_ => string.Join('\t', row))));
        var selection = NativeMonsterArtFixture.Selection(unique: false) with {
            Types = [new NativeMonsterTypeBinding(type, "catacombs")],
        };
        var options = fixture.Options();
        if (!optional) {
            Assert.Throws<InvalidDataException>(() => NativeMonsterArtCompiler.Import(options, selection));
            Assert.False(Directory.Exists(options.OutputRoot)); return;
        }
        var result = NativeMonsterArtCompiler.Import(options, selection);
        Assert.Equal(0, result.ClipCount); Assert.Equal(5, result.MissingAssets.Count);
        Assert.True(NativeMonsterCatalog.TryParse(File.ReadAllText(Path.Combine(result.OutputDirectory, NativeMonsterArtCompiler.CatalogFileName)),
            out var catalog, out var errors), string.Join(" ", errors));
        Assert.Equal(result.MissingAssets, catalog!.MissingAssets);
    }

}
