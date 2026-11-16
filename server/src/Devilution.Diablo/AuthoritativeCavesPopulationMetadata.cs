using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Devilution.Data;
using Devilution.Domain;

namespace Devilution.Diablo;

public sealed record AuthoritativeCavesPopulationDepthRule(int Depth, int MonsterDensityDivisor,
    int MultiplayerMonsterMultiplierPercent, int TrapPercent, int OrdinaryMonsterCapacity);
public sealed record AuthoritativeCavesSourceAsset(string SourcePath, int SourceByteCount, string Sha256);

/** Detached L9-L12 inputs. Loading these tables does not install a Caves generator, pipeline or route. */
public sealed partial class AuthoritativeCavesPopulationMetadata
{
    public const string CatalogId = "godevilution.caves-population-metadata", SchemaId = CatalogId, SchemaVersion = "1.0.0";
    public const string ProfileSidecarDirectory = "native_caves_population", ProfileSidecarPrefix = ProfileSidecarDirectory + "/";
    public const string ProfileSidecarPackId = "godevilution.caves-native-population-metadata";
    public const string Policy = "quest-disabled-original-diablo-single-player-normal-caves";
    // The stock L3 TIL/AMP contain 156 entries (the native test's 206-slot allocation is only spare capacity).
    public const int NativeTilRecordCount = 156, NativeTilSourceByteCount = 1248, NativeSolSourceByteCount = 560, AutomapWordCount = 156;
    public const string DepthTableName = "caves_population_depth_rules.tsv", SourceTableName = "caves_population_sources.tsv";
    public const string EffectiveSolTableName = "caves_population_sol_properties.tsv", SolSourceTableName = "caves_population_sol_source.tsv";
    public const string AutomapTableName = "caves_automap_source_words.tsv", PalettesTableName = "caves_palettes.tsv", StoryTableName = "caves_population_story.tsv";
    public const string TilPath = "levels/l3data/l3.til", SolPath = "levels/l3data/l3.sol", AutomapPath = "levels/l3data/l3.amp";
    public const string StorySourcePath = "txtdata/text/textdat.tsv";
    public static IReadOnlyList<string> PalettePaths { get; } = Array.AsReadOnly(Enumerable.Range(1, 4).Select(i => $"levels/l3data/l3_{i}.pal").ToArray());
    private static readonly string[] SourcePaths = [TilPath, SolPath, AutomapPath, .. PalettePaths, StorySourcePath];
    private static readonly string[] SourceColumns = ["source_path", "source_byte_count", "sha256"];
    private static readonly string[] DepthColumns = ["depth", "policy", "monster_density_divisor", "mp_monster_multiplier_percent", "trap_percent", "ordinary_monster_capacity"];
    public static IReadOnlyList<string> SharedTableNames { get; } = Array.AsReadOnly(new[] {
        AuthoritativeCathedralPopulationCatalog.MonsterTableName, AuthoritativeCathedralPopulationCatalog.ObjectTableName,
        AuthoritativeCathedralUniqueMonsterCatalog.TableName, AuthoritativeCathedralPopulationMetadata.ShrineTableName,
    }.Concat(AuthoritativeCathedralThemeItemMetadata.TableNames).Order(StringComparer.Ordinal).ToArray());
    public static IReadOnlyList<string> TableNames { get; } = Array.AsReadOnly(SharedTableNames.Concat(new[] {
        AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath, AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath,
        DepthTableName, SourceTableName, EffectiveSolTableName, SolSourceTableName, AutomapTableName, PalettesTableName, StoryTableName,
    }).Order(StringComparer.Ordinal).ToArray());
    private readonly TsvTable[] tables;
    private AuthoritativeCavesPopulationMetadata(ContentPack pack, AuthoritativeNativeDunGeometryCatalog geometry,
        byte[] effective, ushort[] amp, Dictionary<string, IReadOnlyList<byte>> palettes, AuthoritativeCavesPopulationDepthRule[] rules,
        AuthoritativeCavesSourceAsset[] sources)
    {
        tables = pack.Tables.OrderBy(t => t.SourcePath, StringComparer.Ordinal).Select(Clone).ToArray();
        Geometry = geometry; EffectivePieceProperties = Array.AsReadOnly(effective); AutomapSourceWords = Array.AsReadOnly(amp);
        Palettes = new ReadOnlyDictionary<string, IReadOnlyList<byte>>(palettes); DepthRules = Array.AsReadOnly(rules); SourceAssets = Array.AsReadOnly(sources);
        var by = tables.ToDictionary(t => t.SourcePath, StringComparer.Ordinal);
        Population = AuthoritativeCathedralPopulationCatalog.LoadTables(by[AuthoritativeCathedralPopulationCatalog.MonsterTableName], by[AuthoritativeCathedralPopulationCatalog.ObjectTableName]);
        UniqueMonsters = AuthoritativeCathedralUniqueMonsterCatalog.LoadTable(by[AuthoritativeCathedralUniqueMonsterCatalog.TableName]);
        Items = AuthoritativeCathedralThemeItemMetadata.LoadTables(AuthoritativeCathedralThemeItemMetadata.TableNames.Select(n => by[n]));
        var shrine = by[AuthoritativeCathedralPopulationMetadata.ShrineTableName];
        Require(shrine, ["native_shrine_id", "single_player_available"], 26, "native_shrine_id");
        ShrineAvailable = Array.AsReadOnly(shrine.Rows.Select(r => r.RequiredBoolean("single_player_available")).ToArray());
        if (!ShrineAvailable.Any(v => v)) throw new InvalidDataException("Caves metadata requires an available native shrine.");
        var story = by[StoryTableName]; Require(story, ["story_index", "message_id"], 3, "story_index");
        StoryMessages = Array.AsReadOnly(story.Rows.Select(r => r.RequiredInt32("message_id")).ToArray());
        if (!StoryMessages.SequenceEqual(new[] { 251, 254, 257 })) throw new InvalidDataException("Caves story books require native L12 text IDs 251, 254, 257.");
        Fingerprint = Sha(Encoding.UTF8.GetBytes(string.Concat(tables.Select(t => t.SourcePath + "\n" + t.ToCanonicalTsv()))));
        ManifestHash = new ContentManifest(CatalogId, SchemaVersion, [ToContentPack()]).Sha256;
    }
    public NativeDungeonFamilyDescriptor Descriptor => NativeDungeonFamilies.Caves;
    public string Fingerprint { get; }
    public string ManifestHash { get; }
    public IReadOnlyList<TsvTable> Tables => Array.AsReadOnly(tables.Select(Clone).ToArray());
    public AuthoritativeNativeDunGeometryCatalog Geometry { get; }
    public AuthoritativeCathedralPopulationCatalog Population { get; }
    public AuthoritativeCathedralUniqueMonsterCatalog UniqueMonsters { get; }
    public AuthoritativeCathedralThemeItemMetadata Items { get; }
    public IReadOnlyList<byte> EffectivePieceProperties { get; }
    public IReadOnlyList<ushort> AutomapSourceWords { get; }
    public IReadOnlyDictionary<string, IReadOnlyList<byte>> Palettes { get; }
    public IReadOnlyList<AuthoritativeCavesPopulationDepthRule> DepthRules { get; }
    public IReadOnlyList<int> StoryMessages { get; }
    public IReadOnlyList<bool> ShrineAvailable { get; }
    public IReadOnlyList<AuthoritativeCavesSourceAsset> SourceAssets { get; }
    public AuthoritativeCavesPopulationDepthRule RuleForDepth(int depth) => DepthRules.SingleOrDefault(r => r.Depth == depth)
        ?? throw new InvalidDataException("Caves population depth must be L9-L12.");
    public ContentPack ToContentPack() => new(CatalogId, SchemaVersion, tables.Select(Clone).ToArray(), schema: new(SchemaId, SchemaVersion));
    public ContentPack ToProfileSidecar() => new(ProfileSidecarPackId, SchemaVersion,
        tables.Select(t => Clone(t) with { SourcePath = ProfileSidecarPrefix + t.SourcePath }).ToArray());

    /** Absent in existing profiles; a present sidecar must be complete and bound to the descriptor's metadata prefix. */
    public static AuthoritativeCavesPopulationMetadata? LoadProfileSidecar(ContentManifest manifest)
    {
        var packs = manifest.Packs.Where(p => p.Id == ProfileSidecarPackId || p.Tables.Any(t => t.SourcePath.StartsWith(ProfileSidecarPrefix, StringComparison.Ordinal))).ToArray();
        if (packs.Length == 0) return null;
        if (packs.Length != 1) throw new InvalidDataException("Only one Caves metadata sidecar is allowed.");
        return FromProfileSidecar(packs[0]);
    }
    public static AuthoritativeCavesPopulationMetadata FromProfileSidecar(ContentPack pack)
    {
        if (pack.Id != ProfileSidecarPackId || pack.Version != SchemaVersion || pack.Schema is not null
            || pack.Dependencies.Count != 0 || pack.DependencyConstraints.Count != 0 || pack.Assets.Count != 0 || pack.Overlays.Count != 0
            || !pack.Tables.All(t => t.SourcePath.StartsWith(ProfileSidecarPrefix, StringComparison.Ordinal))
            || NativeDungeonFamilies.Caves.MetadataSource != ProfileSidecarPrefix)
            throw new InvalidDataException("Caves metadata must be one schema-neutral, canonically prefixed profile sidecar.");
        return Load(new(CatalogId, SchemaVersion, pack.Tables.Select(t => Clone(t) with { SourcePath = t.SourcePath[ProfileSidecarPrefix.Length..] }).ToArray(), schema: new(SchemaId, SchemaVersion)));
    }

    public static AuthoritativeCavesPopulationMetadata Load(ContentPack pack)
    {
        if (pack.Id != CatalogId || pack.Version != SchemaVersion || pack.Schema?.Id != SchemaId || pack.Schema.Version.ToString() != SchemaVersion
            || pack.Dependencies.Count != 0 || pack.DependencyConstraints.Count != 0 || pack.Overlays.Count != 0 || pack.Assets.Count != 0
            || !pack.Tables.Select(t => t.SourcePath).Order(StringComparer.Ordinal).SequenceEqual(TableNames, StringComparer.Ordinal))
            throw new InvalidDataException("A complete standalone version-1 Caves metadata pack is required.");
        pack = new(CatalogId, SchemaVersion, pack.Tables.Select(Clone).ToArray(), schema: new(SchemaId, SchemaVersion));
        var by = pack.Tables.ToDictionary(t => t.SourcePath, StringComparer.Ordinal);
        var pieceTable = by[AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath];
        var propertyTable = by[AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath];
        AuthoritativeDunPieceCatalog.ValidateExternalizedProduction(pieceTable); AuthoritativeDunTilePropertyCatalog.ValidateExternalizedProduction(propertyTable);
        RequireIds(pieceTable, "mega_tile_id", NativeTilRecordCount); RequireIds(propertyTable, "piece_id", 1379);
        foreach (var r in propertyTable.Rows) foreach (var c in propertyTable.Columns.Skip(1)) _ = r.RequiredBoolean(c);
        var geometry = AuthoritativeNativeDunGeometryCatalog.LoadTsv(pieceTable.SourcePath, pieceTable.ToCanonicalTsv(), propertyTable.SourcePath, propertyTable.ToCanonicalTsv());
        var rawSolTable = by[SolSourceTableName]; Require(rawSolTable, ["piece_id", "source_flags"], NativeSolSourceByteCount, "piece_id");
        var rawSol = rawSolTable.Rows.Select(r => Byte(r, "source_flags")).ToArray();
        var effective = ApplySolFixes(rawSol);
        var solTable = by[EffectiveSolTableName]; Require(solTable, ["piece_id", "effective_flags"], 1379, "piece_id");
        if (!solTable.Rows.Select(r => Byte(r, "effective_flags")).SequenceEqual(effective)
            || !geometry.TileProperties.Definitions.Select(d => (byte)d.Flags).SequenceEqual(effective.Select(v => (byte)(v & 0xBF))))
            throw new InvalidDataException("Caves SOL projection must exactly preserve padding, opaque bits and native fixes.");
        var ampTable = by[AutomapTableName]; Require(ampTable, ["source_index", "packed_word"], AutomapWordCount, "source_index");
        var amp = ampTable.Rows.Select(r => {
            var word = r.RequiredUInt32("packed_word");
            if (word > ushort.MaxValue) throw new InvalidDataException("Caves automap word exceeds the native 16-bit range.");
            return (ushort)word;
        }).ToArray();
        var paletteTable = by[PalettesTableName]; Require(paletteTable, ["palette", "color_index", "red", "green", "blue"], 1024);
        var palettes = new Dictionary<string, IReadOnlyList<byte>>(StringComparer.Ordinal);
        for (var p = 0; p < 4; p++) {
            var rgb = new byte[768];
            for (var i = 0; i < 256; i++) {
                var row = paletteTable.Rows[p * 256 + i];
                if (row.Required("palette") != PalettePaths[p] || row.RequiredInt32("color_index") != i) throw new InvalidDataException("Caves palettes require canonical source/color ordering.");
                rgb[i * 3] = Byte(row, "red"); rgb[i * 3 + 1] = Byte(row, "green"); rgb[i * 3 + 2] = Byte(row, "blue");
            }
            palettes.Add(PalettePaths[p], Array.AsReadOnly(rgb));
        }
        var depths = by[DepthTableName]; Require(depths, DepthColumns, 4, "depth", NativeDungeonFamilies.Caves.FirstDepth);
        var rules = depths.Rows.Select(r => {
            var rule = new AuthoritativeCavesPopulationDepthRule(r.RequiredInt32("depth"), r.RequiredInt32("monster_density_divisor"),
                r.RequiredInt32("mp_monster_multiplier_percent"), r.RequiredInt32("trap_percent"), r.RequiredInt32("ordinary_monster_capacity"));
            if (r.Required("policy") != Policy || rule.MonsterDensityDivisor != 30 || rule.MultiplayerMonsterMultiplierPercent != 150
                || rule.TrapPercent != 25 || rule.OrdinaryMonsterCapacity != 190) throw new InvalidDataException("Unsupported quest-disabled Caves population rules.");
            return rule;
        }).ToArray();
        var sourceTable = by[SourceTableName]; Require(sourceTable, SourceColumns, SourcePaths.Length);
        var sources = sourceTable.Rows.Select((r, i) => {
            var size = r.RequiredInt32("source_byte_count"); var hash = r.Required("sha256");
            var expected = i == 0 ? NativeTilSourceByteCount : i == 1 ? NativeSolSourceByteCount : i == 2 ? AutomapWordCount * 2 : i < 7 ? 768 : size;
            if (r.Required("source_path") != SourcePaths[i] || size != expected || size <= 0 || hash.Length != 64 || hash.Any(c => !char.IsAsciiHexDigit(c) || char.IsUpper(c)))
                throw new InvalidDataException("Caves source manifest has an invalid path, byte count or hash.");
            return new AuthoritativeCavesSourceAsset(SourcePaths[i], size, hash);
        }).ToArray();
        var til = EncodeTil(geometry.Pieces); var ampBytes = new byte[AutomapWordCount * 2];
        for (var i = 0; i < amp.Length; i++) BinaryPrimitives.WriteUInt16LittleEndian(ampBytes.AsSpan(i * 2), amp[i]);
        byte[][] data = [til, rawSol, ampBytes, .. PalettePaths.Select(p => palettes[p].ToArray())];
        for (var i = 0; i < data.Length; i++) if (Sha(data[i]) != sources[i].Sha256) throw new InvalidDataException("Caves projected data does not match its archive source hash.");
        return new(pack, geometry, effective, amp, palettes, rules, sources);
    }

    /** LoadLevelSOLData, DTYPE_CAVES: preserve all raw bits, zero MAXTILES tail, then apply its three native corrections. */
    public static byte[] ApplySolFixes(ReadOnlySpan<byte> sol)
    {
        if (sol.Length != NativeSolSourceByteCount) throw new InvalidDataException("Original Caves l3.sol requires exactly 560 bytes.");
        var flags = new byte[1379]; sol.CopyTo(flags);
        flags[170] |= (byte)AuthoritativeDunTileFlags.BlockMissile;
        flags[481] |= (byte)AuthoritativeDunTileFlags.Solid; flags[487] |= (byte)AuthoritativeDunTileFlags.Solid;
        return flags;
    }
    private static byte Byte(TsvRow row, string column)
    {
        var value = row.RequiredInt32(column);
        if (value is < 0 or > 255) throw new InvalidDataException("Native Caves byte data is out of range.");
        return (byte)value;
    }
    private static void Require(TsvTable table, string[] columns, int count, string? id = null, int first = 0)
    {
        if (!table.Columns.SequenceEqual(columns, StringComparer.Ordinal)) throw new InvalidDataException("Invalid Caves metadata columns.");
        if (id is null) { if (table.Rows.Count != count) throw new InvalidDataException("Invalid Caves metadata row count."); }
        else RequireIds(table, id, count, first);
    }
    private static void RequireIds(TsvTable table, string id, int count, int first = 0)
    {
        if (table.Rows.Count != count || table.Rows.Where((r, i) => r.RequiredInt32(id) != first + i).Any()) throw new InvalidDataException("Invalid native Caves row identities/count.");
    }
    private static TsvTable Clone(TsvTable table) => TsvTable.Parse(table.SourcePath, table.ToCanonicalTsv());
    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static byte[] EncodeTil(AuthoritativeDunPieceCatalog pieces)
    {
        var bytes = new byte[NativeTilSourceByteCount]; var offset = 0;
        foreach (var d in pieces.Definitions) foreach (var v in new[] { d.NorthWestPieceId, d.NorthEastPieceId, d.SouthWestPieceId, d.SouthEastPieceId }) {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), checked((ushort)v)); offset += 2;
        }
        return bytes;
    }
    private static TsvTable Table(string name, string[] columns, IEnumerable<object[]> rows)
        => TsvTable.Parse(name, string.Join('\t', columns) + "\n" + string.Concat(rows.Select(r => string.Join('\t', r.Select(v => v is bool b ? b ? "true" : "false" : Convert.ToString(v, CultureInfo.InvariantCulture))) + "\n")));
}
