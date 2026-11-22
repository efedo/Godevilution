using System.Buffers.Binary;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeMissileArt;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Complete public metadata with synthetic one-row CL2/TRN inputs; no archive or captured pixels. */
public sealed class NativeCavesMonsterArtCoverageTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, "cathedral", "levels/l1data/l1_1.pal")]
    [InlineData(5, "catacombs", "levels/l2data/l2_1.pal")]
    [InlineData(9, "caves", "levels/l3data/l3_1.pal")]
    [InlineData(13, "hell", "levels/l4data/l4_1.pal")]
    public void EveryDungeonPoolAndQuestTypeHasItsNativeGraphicsDirectionsFramesAndCorpse(int firstDepth, string location, string palettePath)
    {
        using var f = new NativeMonsterArtFixture();
        var root = RepositoryRoot();
        var publicMetadata = Path.Combine(root, "assets/txtdata");
        var metadata = Path.Combine(root, "test/fixtures/native-open-metadata");
        string Table(string name) => File.ReadAllText(Path.Combine(metadata, name));
        var pool = AuthoritativeCathedralPopulationCatalog.LoadTsv(Table(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
            Table(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
        var uniques = AuthoritativeCathedralUniqueMonsterCatalog.Load(Table(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
        var bindings = Enumerable.Range(firstDepth, 4).Select(level => new NativeMonsterProfileBinding(NativeMonsterArtFixture.Hash, (uint)level, location)).ToArray();
        var ordinary = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, bindings);
        var selection = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, bindings,
            cathedralQuests: firstDepth == 1 ? f.CathedralQuests() : null,
            catacombsQuests: firstDepth == 5 ? f.CatacombsQuests() : null,
            hellQuests: firstDepth == 13);
        Assert.All(ordinary.Types, type => Assert.Contains(type, selection.Types));
        Assert.All(ordinary.UniqueTypes, unique => Assert.Contains(unique, selection.UniqueTypes));
        var monsters = TsvTable.Parse("monstdat.tsv", File.ReadAllText(Path.Combine(publicMetadata, "monsters/monstdat.tsv"))).Rows;
        var uniqueRows = TsvTable.Parse("unique_monstdat.tsv", File.ReadAllText(Path.Combine(publicMetadata, "monsters/unique_monstdat.tsv"))).Rows;
        foreach (var name in new[] { "monstdat.tsv", "unique_monstdat.tsv" })
            File.Copy(Path.Combine(publicMetadata, "monsters", name), Path.Combine(f.Metadata, "monsters", name), overwrite: true);
        var sources = new Dictionary<string, (int Width, int Frames, bool Single)>();
        foreach (var binding in selection.Types) {
            var row = monsters[binding.Type]; var frames = row.Required("frames[6]").Split(',').Select(int.Parse).ToArray();
            var width = row.RequiredInt32("width");
            for (var graphic = 0; graphic < (row.RequiredBoolean("hasSpecial") ? 6 : 5); graphic++) {
                if (frames[graphic] == 0) continue;
                var path = $"monsters/{row.Required("assetsSuffix").Replace('\\', '/')}{"nwahds"[graphic]}.cl2";
                var count = Math.Max(frames[graphic], sources.GetValueOrDefault(path).Frames);
                sources[path] = (width, count, row.Required("_monster_id") == "MT_GOLEM" && graphic is 4 or 5);
            }
            if (row["trnFile"] is { Length: > 0 } trn)
                f.Write($"monsters/{trn.Replace('\\', '/')}.trn", Enumerable.Range(0, 256).Select(v => (byte)v).ToArray());
        }
        foreach (var (path, spec) in sources) f.Write(path, Sheet(spec.Width, spec.Frames, spec.Single));
        foreach (var unique in selection.UniqueTypes) {
            var trn = Enumerable.Range(0, 256).Select(v => (byte)v).ToArray(); trn[5] = (byte)(16 + unique.UniqueType);
            f.Write($"monsters/monsters/{uniqueRows[unique.UniqueType].Required("trn")}.trn", trn);
        }
        var palette = new byte[768]; for (var i = 0; i < 256; i++) { palette[i * 3] = (byte)i; palette[i * 3 + 2] = (byte)i; }
        f.Write(palettePath, palette);
        var options = f.Options(); NativeMonsterArtCompiler.Import(options, selection);
        var json = File.ReadAllText(Path.Combine(options.OutputRoot, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        if (firstDepth == 9) {
            Assert.Contains(selection.Types, value => value.Type == 76); Assert.Contains(selection.Types, value => value.Type == 85);
            Assert.Contains(selection.Types, value => value.Type == 89); Assert.Contains(selection.Types, value => value.Type == 93);
            Assert.Contains(selection.Types, value => value.Type == 101);
        } else if (firstDepth == 13) {
            Assert.Contains(selection.Types, value => value.Type == 96); Assert.Contains(selection.Types, value => value.Type == 108);
            Assert.Contains(selection.Types, value => value.Type == 110); // GetLevelMTypes explicitly loads Diablo on L16.
        }
        Assert.NotEmpty(selection.UniqueTypes);
        Assert.DoesNotContain(selection.Types, value => value.Type == 97); // unused MT_UNRAV
        Assert.DoesNotContain(selection.UniqueTypes, value => value.UniqueType == 79); // Soulslash has no eligible base type
        foreach (var unique in ordinary.UniqueTypes) {
            var definition = pool.Monsters.Single(row => row.NativeMonsterId == unique.Type);
            var level = uniques.Definitions.Single(row => row.NativeUniqueId == unique.UniqueType).DungeonLevel;
            Assert.NotEqual(AuthoritativeCathedralMonsterAvailability.Never, definition.Availability);
            if (level == 16) { Assert.Equal(96, unique.Type); Assert.Equal(92, unique.UniqueType); } // Sir Gorash
            else Assert.InRange(level, definition.MinDungeonLevel, definition.MaxDungeonLevel);
        }
        if (firstDepth == 1)
            Assert.Contains(new NativeMonsterTypeBinding(52, location), selection.Types);
        if (firstDepth == 5) {
            var mapMonster = new NativeMonsterTypeBinding(12, location);
            Assert.DoesNotContain(mapMonster, ordinary.Types);
            Assert.Contains(mapMonster, selection.Types);
            Assert.Contains(selection.UniqueTypes, type => type.UniqueType == AuthoritativeCatacombsQuestAssets.ZharUnique);
        }
        foreach (var variant in selection.Types.Select(t => (t.Type, Unique: (int?)null))
                     .Concat(selection.UniqueTypes.Select(t => (t.Type, Unique: (int?)t.UniqueType)))) {
            var row = monsters[variant.Type]; var frames = row.Required("frames[6]").Split(',').Select(int.Parse).ToArray();
            for (var graphic = 1; graphic <= (row.RequiredBoolean("hasSpecial") ? 6 : 5); graphic++) {
                if (frames[graphic - 1] == 0) continue;
                Assert.True(catalog!.TryGetClip((uint)variant.Type, variant.Unique, location, graphic, out var clip));
                for (uint level = (uint)firstDepth; level < firstDepth + 4; level++) {
                    var state = new MonsterSnapshot { EntityId = 1, LevelId = level, NativeMonsterType = (uint)variant.Type, Direction = 7, Alive = true };
                    if (variant.Unique is { } unique) state.NativeUniqueType = (uint)unique;
                    if (graphic == 2) { state.Moving = true; state.MovementStartedTick = 100; state.MovementEffectTick = 120; }
                    else if (graphic > 2) state.Animation = new() { Graphic = (MonsterGraphic)graphic, FrameCount = (uint)clip.FrameCount, TicksPerFrame = (uint)clip.TicksPerFrame };
                    Assert.True(new NativeMonsterPresentation().TryResolve(catalog, state, NativeMonsterArtFixture.Hash, level, 100, 100, out var selected, out var error), error);
                    Assert.Equal((MonsterGraphic)graphic, selected.Graphic);
                }
                for (var direction = 0; direction < 8; direction++) for (var frame = 0; frame < frames[graphic - 1]; frame++) {
                    var region = clip.Frame(direction, frame); Assert.Equal(direction, region.Direction); Assert.Equal(frame, region.Frame);
                }
            }
            for (uint level = (uint)firstDepth; level < firstDepth + 4; level++) {
                var corpse = new CorpseSnapshot { EntityId = 1, LevelId = level, NativeMonsterType = (uint)variant.Type, Direction = 7 };
                if (variant.Unique is { } unique) corpse.NativeUniqueType = (uint)unique;
                Assert.True(NativeMonsterPresentation.TryResolveCorpse(catalog, corpse, NativeMonsterArtFixture.Hash, level, out var draw, out var diagnostic), diagnostic);
                Assert.Equal(MonsterGraphic.Death, draw.Graphic);
                Assert.Equal(frames[4] - 1, draw.Frame);
            }
        }
    }

    [Fact]
    public void DiabloFloorUsesTheNativeFixedPoolInsteadOfOrdinaryAvailabilityOrDepthRanges()
    {
        var metadata = Path.Combine(RepositoryRoot(), "test/fixtures/native-open-metadata");
        string Table(string name) => File.ReadAllText(Path.Combine(metadata, name));
        var pool = AuthoritativeCathedralPopulationCatalog.LoadTsv(Table(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
            Table(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
        var uniques = AuthoritativeCathedralUniqueMonsterCatalog.Load(Table(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
        var selected = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, [new(NativeMonsterArtFixture.Hash, 16, "hell")]);
        // GetLevelMTypes returns immediately after Advocate, Blood Knight, Diablo and the reserved Golem.
        Assert.Equal(new[] { 96, 108, 109, 110 }, selected.Types.Select(value => value.Type));
        Assert.Equal(new NativeMonsterUniqueBinding(92, 96, "hell"), Assert.Single(selected.UniqueTypes));
    }

    [Fact(Explicit = true)]
    public void RealArchiveCavesMonstersImportWithoutIncreasingTheAtlasBounds()
    {
        using var f = new NativeMonsterArtFixture(); var root = RepositoryRoot();
        var archivePath = Environment.GetEnvironmentVariable("GODEVILUTION_CAVES_ART_ARCHIVE");
        Assert.False(string.IsNullOrWhiteSpace(archivePath));
        var metadata = Path.Combine(root, "test/fixtures/native-open-metadata");
        string Table(string name) => File.ReadAllText(Path.Combine(metadata, name));
        var pool = AuthoritativeCathedralPopulationCatalog.LoadTsv(Table(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
            Table(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
        var uniques = AuthoritativeCathedralUniqueMonsterCatalog.Load(Table(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
        var bindings = Enumerable.Range(9, 4).Select(level => new NativeMonsterProfileBinding(NativeMonsterArtFixture.Hash, (uint)level, "caves")).ToArray();
        var selected = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, bindings);
        using var archive = Godevilution.Tools.Archive.MpqArchive.Open(archivePath!);
        var source = new Godevilution.Tools.Archive.NativeArchiveSource(archive, Path.Combine(root, "assets"));
        var target = Path.Combine(f.Root, "real-caves");
        NativeMonsterArtCompiler.Import(new("", Path.Combine(root, "assets/txtdata"), [], target, source), selected);
        var json = File.ReadAllText(Path.Combine(target, NativeMonsterArtCompiler.CatalogFileName));
        Assert.True(NativeMonsterCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        var data = JsonSerializer.Deserialize<NativeMonsterCatalogData>(json, NativeMonsterCatalogFormat.Json)!;
        Assert.All(data.Atlases, atlas => Assert.InRange((long)atlas.Width * atlas.Height, 1, NativePlayerArtPng.MaximumAtlasPixels));
        foreach (var clip in data.Clips.Where(clip => clip.Frames.Any(frame => frame.AtlasId is not null)))
            output.WriteLine($"Paged native type {clip.NativeMonsterType}, unique {clip.NativeUniqueType}, graphic {clip.Graphic}, {clip.FrameCount} frames.");
        output.WriteLine($"Real Caves monster import: {selected.Types.Count} types, {selected.UniqueTypes.Count} uniques, {data.Clips.Count} clips, {data.Atlases.Count} bounded PNG atlases.");
    }

    [Theory]
    [InlineData(101, "BloodStar", "BloodStar")]
    [InlineData(102, "BloodStar", "BloodStarBlue")]
    [InlineData(103, "BloodStarExplosion", "BloodStarRedExplosion")]
    [InlineData(104, "BloodStarExplosion", "BloodStarYellowExplosion")]
    [InlineData(44, "BloodStar", "BloodStar")]
    [InlineData(76, "ThinLightning", "ThinLightning")]
    public void MonsterOwnedMissileTranslationsUseTheNativeBaseTypesColour(int type, string source, string expected)
        => Assert.Equal(expected, NativeMissileArtCompiler.NativeMonsterGraphic(type, source));

    private static byte[] Sheet(int width, int count, bool single)
    {
        var pixels = new List<byte> { 10, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
        for (var remaining = width - 1; remaining > 0;) { var n = Math.Min(127, remaining); pixels.Add((byte)n); remaining -= n; }
        pixels.Add(255); pixels.Add(5);
        using var group = new MemoryStream(); using var writer = new BinaryWriter(group);
        writer.Write((uint)count); var header = (count + 2) * 4;
        for (var i = 0; i <= count; i++) writer.Write((uint)(header + i * pixels.Count));
        for (var i = 0; i < count; i++) writer.Write(pixels.ToArray());
        if (single) return group.ToArray();
        var bytes = group.ToArray(); var sheet = new byte[32 + 8 * bytes.Length];
        for (var i = 0; i < 8; i++) {
            BinaryPrimitives.WriteUInt32LittleEndian(sheet.AsSpan(i * 4), (uint)(32 + i * bytes.Length));
            bytes.CopyTo(sheet, 32 + i * bytes.Length);
        }
        return sheet;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv"))) return directory.FullName;
        throw new DirectoryNotFoundException("Public native tables were not found.");
    }
}
