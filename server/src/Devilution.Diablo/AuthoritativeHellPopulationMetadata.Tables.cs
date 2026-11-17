using System.Buffers.Binary;
using Devilution.Data;

namespace Devilution.Diablo;

public sealed partial class AuthoritativeHellPopulationMetadata
{
    /** Archive bytes become detached semantic tables; shared population rows retain their existing native identities. */
    public static IReadOnlyList<TsvTable> CreateTables(byte[] til, byte[] sol, byte[] amp,
        IReadOnlyDictionary<string, byte[]> palettes, IEnumerable<TsvTable> sharedPopulationTables,
        IReadOnlyList<AuthoritativeHellPopulationDepthRule> rules, IReadOnlyDictionary<string, byte[]> setDungeons)
    {
        if (til.Length != NativeTilSourceByteCount || amp.Length != AutomapWordCount * 2
            || palettes.Count != PalettePaths.Count || PalettePaths.Any(p => !palettes.TryGetValue(p, out var rgb) || rgb.Length != 768))
            throw new InvalidDataException("Hell geometry, automap or palette input dimensions are not native.");
        var result = sharedPopulationTables.Where(t => SharedTableNames.Contains(t.SourcePath, StringComparer.Ordinal)).Select(Clone).ToList();
        var pieces = AuthoritativeDunPieceCatalog.LoadTil("l4.til", til);
        var effective = ApplySolFixes(sol);
        var flags = AuthoritativeDunTilePropertyCatalog.LoadSol("l4.sol", effective.Select(v => (byte)(v & 0xBF)).ToArray());
        result.Add(Table(AuthoritativeNativeDunGeometryCatalog.PieceDefinitionsTablePath,
            ["mega_tile_id", "piece_north_west", "piece_north_east", "piece_south_west", "piece_south_east"],
            pieces.Definitions.Select(d => new object[] { d.MegaTileId, d.NorthWestPieceId, d.NorthEastPieceId, d.SouthWestPieceId, d.SouthEastPieceId })));
        result.Add(Table(AuthoritativeNativeDunGeometryCatalog.TilePropertiesTablePath,
            ["piece_id", "solid", "block_light", "block_missile", "transparent", "transparent_left", "transparent_right", "trap"],
            flags.Definitions.Select(d => new object[] { d.PieceId, d.Flags.HasFlag(AuthoritativeDunTileFlags.Solid),
                d.Flags.HasFlag(AuthoritativeDunTileFlags.BlockLight), d.Flags.HasFlag(AuthoritativeDunTileFlags.BlockMissile),
                d.Flags.HasFlag(AuthoritativeDunTileFlags.Transparent), d.Flags.HasFlag(AuthoritativeDunTileFlags.TransparentLeft),
                d.Flags.HasFlag(AuthoritativeDunTileFlags.TransparentRight), d.Flags.HasFlag(AuthoritativeDunTileFlags.Trap) })));
        result.Add(Table(SolSourceTableName, ["piece_id", "source_flags"], sol.Select((v, i) => new object[] { i, v })));
        result.Add(Table(EffectiveSolTableName, ["piece_id", "effective_flags"], effective.Select((v, i) => new object[] { i, v })));
        result.Add(Table(AutomapTableName, ["source_index", "packed_word"], Enumerable.Range(0, AutomapWordCount)
            .Select(i => new object[] { i, BinaryPrimitives.ReadUInt16LittleEndian(amp.AsSpan(i * 2)) })));
        result.Add(Table(PalettesTableName, ["palette", "color_index", "red", "green", "blue"], PalettePaths.SelectMany(p =>
            Enumerable.Range(0, 256).Select(i => new object[] { p, i, palettes[p][i * 3], palettes[p][i * 3 + 1], palettes[p][i * 3 + 2] }))));
        result.Add(Table(DepthTableName, DepthColumns, rules.Select(r => new object[] { r.Depth, Policy, r.MonsterDensityDivisor,
            r.MultiplayerMonsterMultiplierPercent, r.TrapPercent, r.OrdinaryMonsterCapacity })));
        _ = new AuthoritativeHellSetPieceCatalog(setDungeons.ToDictionary(p => p.Key, p => (IReadOnlyList<ushort>)Decode(p.Value)));
        result.Add(Table(SetPiecesTableName, ["source_path", "word_index", "word"], AuthoritativeHellSetPieceCatalog.SourcePaths.SelectMany(p =>
            Decode(setDungeons[p]).Select((word, index) => new object[] { p, index, word }))));
        byte[][] data = [til, sol, amp, .. PalettePaths.Select(p => palettes[p]), .. AuthoritativeHellSetPieceCatalog.SourcePaths.Select(p => setDungeons[p])];
        result.Add(Table(SourceTableName, SourceColumns, data.Select((bytes, i) => new object[] { SourcePaths[i], bytes.Length, Sha(bytes) })));
        return Load(new(CatalogId, SchemaVersion, result, schema: new(SchemaId, SchemaVersion))).Tables;
    }
    private static ushort[] Decode(byte[] bytes)
    {
        if (bytes.Length % 2 != 0) throw new InvalidDataException("Hell DUN data requires 16-bit words.");
        return Enumerable.Range(0, bytes.Length / 2).Select(i => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(i * 2))).ToArray();
    }
}
