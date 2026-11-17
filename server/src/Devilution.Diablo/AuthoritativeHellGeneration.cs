namespace Devilution.Diablo;

public enum AuthoritativeHellEntry { Main, Previous, TownWarpDown }
public enum AuthoritativeHellGenerationPolicy { QuestDisabledOriginalDiabloStairs, QuestDisabledOpenHellStairs }
public readonly record struct AuthoritativeHellRectangle(int X, int Y, int Width, int Height);
public sealed record AuthoritativeHellThemeRoom(int X, int Y, int Width, int Height, int Transparency);

/** Native CreateL4Dungeon channels, before population. L15 gate and L16 quads intentionally differ from replacement tiles. */
public sealed record AuthoritativeHellGenerationResult(
    int Depth, AuthoritativeHellEntry Entry, uint InputSeed, uint? InitialLevelSeed, uint AttemptSeed, uint FinalRandomState, int RandomDrawCount,
    IReadOnlyList<ushort> MegaTiles, IReadOnlyList<ushort> ReplacementMegaTiles, IReadOnlyList<bool> ProtectedMegaTiles,
    IReadOnlyList<byte> NativeTransparency, IReadOnlyList<byte> NativeTileFlags, IReadOnlyList<AuthoritativeHellThemeRoom> Themes,
    AuthoritativeCathedralPoint StairsUp, AuthoritativeCathedralPoint? StairsDown, AuthoritativeCathedralPoint? TownWarpStairs,
    AuthoritativeCathedralPoint EntryPosition, AuthoritativeHellRectangle SetPieceRoom, AuthoritativeHellRectangle SetPiece,
    IReadOnlyList<AuthoritativeCathedralPoint> DiabloQuads, int NextTransparencyValue)
{
    public const int NativeMegaTileCount = 137;
    public ushort GetMegaTile(int x, int y) => MegaTiles[Cell(x, y, 40)];
    public byte GetTransparency(int x, int y) => NativeTransparency[Cell(x, y, 112)];
    private static int Cell(int x, int y, int width) {
        if ((uint)x >= width || (uint)y >= width) throw new ArgumentOutOfRangeException();
        return y * width + x;
    }
    internal void Validate() {
        if (Depth is < 13 or > 16 || !Enum.IsDefined(Entry) || Entry == AuthoritativeHellEntry.TownWarpDown && Depth != 13
            || MegaTiles.Count != 1600 || ReplacementMegaTiles.Count != 1600 || ProtectedMegaTiles.Count != 1600
            || NativeTransparency.Count != 12544 || NativeTileFlags.Count != 12544 || RandomDrawCount < 0
            || MegaTiles.Concat(ReplacementMegaTiles).Any(t => t is 0 or > NativeMegaTileCount)
            || (Depth == 13) != TownWarpStairs.HasValue || (Depth < 16) != StairsDown.HasValue
            || DiabloQuads.Count != (Depth == 16 ? 4 : 0) || Themes.Count > 50)
            throw new InvalidDataException("Invalid native Hell generation layers or entry.");
    }
}

/** level_l4.cpp Pass3 / DRLG_LPass3(29); source TIL data is detached by setup. */
public static class AuthoritativeHellPieceMaterializer
{
    public static IReadOnlyList<ushort> Materialize(AuthoritativeHellGenerationResult result, AuthoritativeDunPieceCatalog pieces)
    {
        result.Validate();
        if (pieces.Definitions.Count != 137 || pieces.Definitions.Where((d, i) => d.MegaTileId != i).Any())
            throw new InvalidDataException("Hell Pass3 requires the complete native 137-entry TIL.");
        var fine = new ushort[112 * 112];
        for (var y = 0; y < 112; y += 2) for (var x = 0; x < 112; x += 2) {
            var id = x is >= 16 and < 96 && y is >= 16 and < 96 ? result.GetMegaTile((x - 16) / 2, (y - 16) / 2) : 30;
            var d = pieces.Definitions[id - 1];
            fine[y * 112 + x] = checked((ushort)d.NorthWestPieceId); fine[y * 112 + x + 1] = checked((ushort)d.NorthEastPieceId);
            fine[(y + 1) * 112 + x] = checked((ushort)d.SouthWestPieceId); fine[(y + 1) * 112 + x + 1] = checked((ushort)d.SouthEastPieceId);
        }
        return Array.AsReadOnly(fine);
    }
}
