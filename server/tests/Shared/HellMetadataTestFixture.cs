using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;
using Godevilution.Tools;

namespace Devilution.Tests;

/** All archive-shaped inputs are synthetic; shared population rows are repository-owned native tables. */
internal static class HellMetadataTestFixture
{
    internal static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "assets/txtdata/levels/level_generation.tsv"))) return dir.FullName;
        throw new DirectoryNotFoundException("Repository-owned metadata was not found.");
    }
    internal static IReadOnlyList<TsvTable> CreateTables(int paletteChange = 0)
    {
        var til = new byte[137 * 8];
        for (var i = 0; i < til.Length / 2; i++) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(i * 2), (ushort)(i % 450));
        var sol = new byte[456]; sol[0] = 0x40; sol[1] = 0xBF; sol[210] = 0xFF;
        var amp = new byte[274];
        for (var i = 0; i < 137; i++) BinaryPrimitives.WriteUInt16LittleEndian(amp.AsSpan(i * 2), (ushort)(i * 17));
        var dungeons = AuthoritativeHellSetPieceCatalog.SourcePaths.ToDictionary(p => p, p => {
            var bytes = new byte[12];
            ushort[] words = [2, 2, 6, 0, 6, 6];
            for (var i = 0; i < words.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), words[i]);
            return bytes;
        });
        var palettes = AuthoritativeHellPopulationMetadata.PalettePaths.Select((p, index) => (p, bytes: Enumerable.Range(0, 768)
            .Select(i => (byte)((i + index + paletteChange) % 256)).ToArray())).ToDictionary(p => p.p, p => p.bytes);
        var root = RepositoryRoot(); var text = Path.Combine(root, "assets/txtdata");
        var tables = AuthoritativeHellPopulationMetadata.SharedTableNames.Select(n => TsvTable.Parse(n,
            File.ReadAllText(Path.Combine(root, "test/fixtures/native-open-metadata", n), Encoding.UTF8)));
        return AuthoritativeHellPopulationMetadata.CreateTables(til, sol, amp, palettes, tables,
            NativeSourceRuleExport.HellDepthRules(text), dungeons);
    }
    private static readonly Lazy<AuthoritativeHellPopulationMetadata> Population = new(() => CreatePopulationMetadata(false));
    internal static AuthoritativeHellPopulationMetadata PopulationMetadata => Population.Value;
    private static readonly Lazy<AuthoritativeHellPopulationMetadata> Routing = new(() => CreatePopulationMetadata(true));
    internal static AuthoritativeHellPopulationMetadata RoutingMetadata => Routing.Value;
    private static readonly Lazy<AuthoritativeHellPopulationMetadata> QuestRouting = new(() => CreatePopulationMetadata(true, armory: true));
    internal static AuthoritativeHellPopulationMetadata QuestRoutingMetadata => QuestRouting.Value;
    private static readonly Lazy<AuthoritativeHellPopulationMetadata> ArrivalRouting = new(() => CreatePopulationMetadata(true, arrivalWalls: true));
    internal static AuthoritativeHellPopulationMetadata ArrivalRoutingMetadata => ArrivalRouting.Value;

    private static AuthoritativeHellPopulationMetadata CreatePopulationMetadata(bool routing, bool armory = false, bool arrivalWalls = false)
    {
        var til = new byte[137 * 8];
        for (var id = 1; id <= 137; id++) for (var q = 0; q < 4; q++) {
            // Stock L4 floor substitutions 95 and 96 have a solid northwest piece.
            var wall = id == 30 || armory && (id is 95 or 96 || (id, q) is (1, 1) or (2, 0))
                || arrivalWalls && (id is 95 or 96) && q == 0;
            var piece = wall ? 9 : 10;
            if (id == 34 && q == 0) piece = 82;
            if (id == 43 && q == 0) piece = 119;
            if (routing && id == 111 && q == 0) piece = 369;
            if (id == 132 && q == 0) piece = 421;
            BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan((id - 1) * 8 + q * 2), (ushort)piece);
        }
        var sol = new byte[456]; sol[9] = 7;
        var dungeons = AuthoritativeHellSetPieceCatalog.SourcePaths.ToDictionary(p => p,
            p => File.ReadAllBytes(Path.Combine(RepositoryRoot(), "test/fixtures", p)));
        var palettes = AuthoritativeHellPopulationMetadata.PalettePaths.ToDictionary(p => p, _ => new byte[768]);
        var text = Path.Combine(RepositoryRoot(), "assets/txtdata");
        return Load(AuthoritativeHellPopulationMetadata.CreateTables(til, sol, new byte[274], palettes,
            AuthoritativeHellPopulationMetadata.SharedTableNames.Select(n => TsvTable.Parse(n,
                File.ReadAllText(Path.Combine(RepositoryRoot(), "test/fixtures/native-open-metadata", n), Encoding.UTF8))), NativeSourceRuleExport.HellDepthRules(text), dungeons));
    }
    private static readonly Lazy<AuthoritativeHellPopulationMetadata> Cached = new(() => Load(CreateTables()));
    internal static AuthoritativeHellPopulationMetadata Metadata => Cached.Value;
    internal static AuthoritativeHellPopulationMetadata Load(IEnumerable<TsvTable> tables)
        => AuthoritativeHellPopulationMetadata.Load(new(AuthoritativeHellPopulationMetadata.CatalogId,
            AuthoritativeHellPopulationMetadata.SchemaVersion, tables.ToArray(),
            schema: new(AuthoritativeHellPopulationMetadata.SchemaId, AuthoritativeHellPopulationMetadata.SchemaVersion)));
    internal static void WriteSidecar(string profile, AuthoritativeHellPopulationMetadata? metadata = null)
    {
        var pack = (metadata ?? Metadata).ToProfileSidecar();
        var root = Path.Combine(profile, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory);
        foreach (var table in pack.Tables) {
            var path = Path.Combine(root, table.SourcePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, table.ToCanonicalTsv().Replace("\n", "\r\n", StringComparison.Ordinal), new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(root, ContentPackLoader.ManifestFileName), JsonSerializer.Serialize(new { formatVersion = 1, id = pack.Id, version = pack.Version }));
    }
}
