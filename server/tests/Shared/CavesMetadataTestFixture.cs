using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;
using Godevilution.Tools;

namespace Devilution.Tests;

/** All archive-shaped inputs are synthetic; shared population rows are repository-owned native tables. */
internal static class CavesMetadataTestFixture
{
    internal static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "assets/txtdata/levels/level_generation.tsv"))) return dir.FullName;
        throw new DirectoryNotFoundException("Repository-owned metadata was not found.");
    }
    internal static IReadOnlyList<TsvTable> CreateTables(int paletteChange = 0, bool population = false)
    {
        var til = new byte[156 * 8];
        for (var i = 0; i < til.Length / 2; i++) BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan(i * 2), (ushort)(i % 500));
        var sol = new byte[560]; sol[0] = 0x40; sol[1] = 0xBF;
        var amp = new byte[312];
        for (var i = 0; i < 156; i++) BinaryPrimitives.WriteUInt16LittleEndian(amp.AsSpan(i * 2), (ushort)(i * 17));
        if (population) {
            // Authored synthetic TIL/SOL: ceiling, open floor, native stairs and both door orientations.
            for (var id = 1; id <= 156; id++) for (var quadrant = 0; quadrant < 4; quadrant++) {
                ushort piece = id == 8 ? (ushort)9 : (ushort)10;
                if (id == 25 && quadrant == 0) piece = 55;
                if (id == 48 && quadrant == 1) piece = 170;
                if (id == 46 && quadrant == 1) piece = 167;
                if (id == 153 && quadrant == 1) piece = 548;
                if (id == 146 && quadrant == 0) piece = 530;
                if (id == 147 && quadrant == 0) piece = 533;
                BinaryPrimitives.WriteUInt16LittleEndian(til.AsSpan((id - 1) * 8 + quadrant * 2), piece);
            }
            Array.Clear(sol); sol[9] = 0x87; sol[55] = 7; sol[530] = 7; sol[533] = 7;
            Array.Clear(amp);
        }
        var palettes = AuthoritativeCavesPopulationMetadata.PalettePaths.Select((p, index) => (p, bytes: Enumerable.Range(0, 768)
            .Select(i => (byte)((i + index + paletteChange) % 256)).ToArray())).ToDictionary(p => p.p, p => p.bytes);
        var root = RepositoryRoot(); var text = Path.Combine(root, "assets/txtdata");
        var story = File.ReadAllBytes(Path.Combine(text, "text/textdat.tsv"));
        var tables = AuthoritativeCavesPopulationMetadata.SharedTableNames.Select(n => TsvTable.Parse(n,
            File.ReadAllText(Path.Combine(root, "test/fixtures/native-open-metadata", n), Encoding.UTF8)));
        return AuthoritativeCavesPopulationMetadata.CreateTables(til, sol, amp, palettes, tables,
            NativeSourceRuleExport.CavesDepthRules(text), NativeSourceRuleExport.CavesStoryMessages(text),
            story.Length, Convert.ToHexString(SHA256.HashData(story)).ToLowerInvariant());
    }
    private static readonly Lazy<AuthoritativeCavesPopulationMetadata> Cached = new(() => Load(CreateTables()));
    internal static AuthoritativeCavesPopulationMetadata Metadata => Cached.Value;
    internal static AuthoritativeCavesPopulationMetadata Load(IEnumerable<TsvTable> tables)
        => AuthoritativeCavesPopulationMetadata.Load(new(AuthoritativeCavesPopulationMetadata.CatalogId,
            AuthoritativeCavesPopulationMetadata.SchemaVersion, tables.ToArray(),
            schema: new(AuthoritativeCavesPopulationMetadata.SchemaId, AuthoritativeCavesPopulationMetadata.SchemaVersion)));
    internal static void WriteSidecar(string profile, AuthoritativeCavesPopulationMetadata? metadata = null)
    {
        var pack = (metadata ?? Metadata).ToProfileSidecar();
        var root = Path.Combine(profile, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
        foreach (var table in pack.Tables) {
            var path = Path.Combine(root, table.SourcePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, table.ToCanonicalTsv().Replace("\n", "\r\n", StringComparison.Ordinal), new UTF8Encoding(false));
        }
        File.WriteAllText(Path.Combine(root, ContentPackLoader.ManifestFileName), JsonSerializer.Serialize(new { formatVersion = 1, id = pack.Id, version = pack.Version }));
    }
}
