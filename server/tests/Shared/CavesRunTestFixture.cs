using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Devilution.Data;
using Devilution.Diablo;
using Godevilution.Tools;

namespace Devilution.Tests;

/** Archive-free production activation: native public tables, authored TIL/SOL/AMP and Town maps. */
internal static class CavesRunTestFixture
{
    private static readonly Lazy<ComposedContent> Cached = new(Build);
    internal static ComposedContent Content => Cached.Value;
    internal static DiabloContentActivation Activate(uint classId = 0, DiabloGameMode mode = DiabloGameMode.SinglePlayer, bool legacy = false, uint cavesSeed = 2588)
        => new DiabloContentBootstrap(DiabloSimulationFactory.Instance,
            AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1, enableCaves: !legacy, cavesSeed: cavesSeed)
            .ActivateNativeTownClass(Content, classId, 2588, mode);

    private static ComposedContent Build()
    {
        var root = Directory.CreateTempSubdirectory("caves-run-").FullName;
        try {
            var repo = CavesMetadataTestFixture.RepositoryRoot();
            var basePack = ContentPackLoader.LoadManifestDirectory(Path.Combine(repo, "server/content/base"));
            var raw = NativeShrineTestFixture.CreateCathedralMetadata().ToContentPack();
            var pieces = "mega_tile_id\tpiece_north_west\tpiece_north_east\tpiece_south_west\tpiece_south_east\n"
                + string.Concat(Enumerable.Range(0, 206).Select(id => $"{id}\t{(id == 63 ? 128 : id == 58 ? 114 : id == 21 ? 1 : 2)}\t{(id == 21 ? 1 : id == 63 ? 43 : 2)}\t{(id == 21 ? 1 : 2)}\t{(id == 21 ? 1 : 2)}\n"));
            var rows = raw.Tables.Select(t => t.SourcePath == AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath
                ? TsvTable.Parse(t.SourcePath, pieces)
                : t.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath
                    ? TsvTable.Parse(t.SourcePath, t.ToCanonicalTsv().Replace("\n1\tfalse", "\n1\ttrue", StringComparison.Ordinal))
                    : t.SourcePath == AuthoritativeCathedralPopulationMetadata.EffectiveSolTableName
                        ? TsvTable.Parse(t.SourcePath, t.ToCanonicalTsv().Replace("\n1\t0\n", "\n1\t1\n", StringComparison.Ordinal)) : t).ToArray();
            var metadata = AuthoritativeCathedralPopulationMetadata.Load(new(raw.Id, raw.Version, rows, schema: raw.Schema));
            var props = rows.Single(t => t.SourcePath == AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath).ToCanonicalTsv()
                .Replace("\n1\tfalse", "\n1\ttrue", StringComparison.Ordinal);
            var runtime = AuthoritativeCathedralMonsterRuntimeCatalog.LoadTable(TsvTable.Parse(AuthoritativeCathedralMonsterRuntimeCatalog.TableName,
                File.ReadAllText(Path.Combine(repo, "test/fixtures/native-open-metadata", AuthoritativeCathedralMonsterRuntimeCatalog.TableName))));
            var footprints = NativeShrineTestFixture.CreateProductionItemContent(true).Sidecars.Footprints.Values;
            var footprintTable = TsvTable.Parse("native-rogue-l1-inventory.tsv",
                "native_item_index\tnative_cursor_id\tpixel_width\tpixel_height\tinventory_width\tinventory_height\n"
                + string.Concat(footprints.Select(f => $"{f.NativeItemIndex}\t{f.NativeCursorId}\t{f.PixelWidth}\t{f.PixelHeight}\t{f.InventoryWidth}\t{f.InventoryHeight}\n")));
            var classRoot = Path.Combine(root, "class");
            CathedralNativePopulationPlaytestCompiler.CompileAllClassProgression(new(basePack, metadata, runtime, footprintTable,
                classRoot, pieces, props, [2588, 2588, 1, uint.MaxValue]));
            var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime" }
                .Select(n => ContentPackLoader.LoadManifestDirectory(Path.Combine(classRoot, n))).ToList();
            packs.Add(Town(root, repo));
            packs.Add(Catacombs(metadata));
            packs.Add(CavesMetadataTestFixture.Load(CavesMetadataTestFixture.CreateTables(population: true)).ToProfileSidecar());
            return ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs));
        } finally { Directory.Delete(root, true); }
    }

    internal static ContentPack Catacombs(AuthoritativeCathedralPopulationMetadata cathedral,
        IEnumerable<AuthoritativeCatacombsGenerationResult>? questFloors = null)
    {
        var til = new byte[160 * 8];
        var definitions = new List<AuthoritativeDunPieceDefinition>();
        var arrivalTiles = new HashSet<int> { 3, 13, 17, 18, 72, 76, 77, 48, 50, 71, 78, 158, 159, 160 };
        var floors = Enumerable.Range(5, 4).Select(depth =>
            AuthoritativeCatacombsGenerator.Generate(depth, 2588, AuthoritativeCatacombsEntry.Main));
        foreach (var g in floors.Concat(questFloors ?? [])) {
            var arrivals = new List<AuthoritativeCathedralPoint> { g.EntryPosition,
                new(16 + 2 * g.StairsDown.X + 4, 16 + 2 * g.StairsDown.Y + 6) };
            if (g.TownWarpStairs is { } warp) arrivals.Add(new(16 + 2 * warp.X + 5, 16 + 2 * warp.Y + 4));
            foreach (var p in arrivals) arrivalTiles.Add(g.GetMegaTile((p.X - 16) / 2, (p.Y - 16) / 2));
        }
        for (var id = 1; id <= 160; id++) {
            var walkable = arrivalTiles.Contains(id);
            var piece = id switch { 72 => 266, 78 => 270, 158 => 558, _ => walkable ? 10 : 9 };
            definitions.Add(new((uint)(id - 1), (uint)piece, walkable ? 10U : 9U, walkable ? 10U : 9U, walkable ? 10U : 9U));
            for (var q = 0; q < 4; q++) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan((id - 1) * 8 + q * 2), (ushort)(q == 0 ? piece : walkable ? 10 : 9));
        }
        var properties = new AuthoritativeDunTilePropertyCatalog(Enumerable.Range(0, 1379)
            .Select(i => new AuthoritativeDunTileProperty((uint)i, i == 9 ? (AuthoritativeDunTileFlags)7 : AuthoritativeDunTileFlags.None)));
        var sol = new byte[1379]; sol[9] = 7;
        var tables = AuthoritativeCatacombsPopulationMetadata.CreateTables(new(new(definitions), properties), sol,
            Hash(til), Hash(sol.Take(AuthoritativeCatacombsPopulationMetadata.NativeSolSourceByteCount).ToArray()), cathedral.Population.Monsters, cathedral.Population.Objects, cathedral.UniqueMonsters.Definitions,
            cathedral.Items.Catalog, Enumerable.Range(5, 4).Select(d => new AuthoritativeCatacombsPopulationDepthRule(d, 30, 150, d < 7 ? 20 : 25, 190)).ToArray(),
            [250, 253, 256], 1, Hash([0]), cathedral.ShrineAvailable);
        var native = AuthoritativeCatacombsPopulationMetadata.Load(new(AuthoritativeCatacombsPopulationMetadata.CatalogId,
            "1.0.0", tables, schema: new(AuthoritativeCatacombsPopulationMetadata.SchemaId, AuthoritativeCatacombsPopulationMetadata.SchemaVersion)));
        var automap = AuthoritativeCatacombsAutomapMetadata.Load(new(AuthoritativeCatacombsAutomapMetadata.CatalogId, "1.0.0",
            AuthoritativeCatacombsAutomapMetadata.CreateTables(new ushort[160], Hash(new byte[320])),
            schema: new(AuthoritativeCatacombsAutomapMetadata.SchemaId, AuthoritativeCatacombsAutomapMetadata.SchemaVersion)));
        return native.ToProfileSidecar(automap);
    }

    private static ContentPack Town(string root, string repo)
    {
        var source = Directory.CreateDirectory(Path.Combine(root, "town")).FullName;
        foreach (var (name, width, height) in new[] { ("sector1s.dun", 25, 25), ("sector2s.dun", 25, 23),
            ("sector3s.dun", 23, 25), ("sector4s.dun", 23, 23), ("automap.dun", 40, 40) }) {
            var bytes = new byte[4 + width * height * 2];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)width);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)height);
            for (var i = 4; i < bytes.Length; i += 2) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i), 1);
            if (name == "sector1s.dun") {
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + (8 * width + 8) * 2), 2);
                BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4 + (9 * width + 8) * 2), 3);
            }
            File.WriteAllBytes(Path.Combine(source, name), bytes);
        }
        var til = new byte[400 * 8];
        for (var i = 0; i < til.Length; i += 2) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(i), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(8 + 4), 923);
        for (var q = 0; q < 4; q++) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(16 + q * 2), 909);
        File.WriteAllBytes(Path.Combine(source, "town.til"), til);
        var sol = new byte[1379]; sol[923] = 1;
        File.WriteAllBytes(Path.Combine(source, "town.sol"), sol);
        return CathedralNativeTownPlaytestCompiler.CompileTownPack(source, Path.Combine(repo, "assets/txtdata/towners/towners.tsv"), 2588);
    }
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
