namespace Devilution.Diablo;

public enum AuthoritativeCavesEntry { Main, Previous, TownWarpDown }
public enum AuthoritativeCavesGenerationPolicy { QuestDisabledOriginalDiabloStairs }
public readonly record struct AuthoritativeCavesRectangle(int X, int Y, int Width, int Height);
public sealed record AuthoritativeCavesThemeRoom(int X, int Y, int Width, int Height, int Transparency);

/** Owned L3 generation layers, independent of routing, population and archive access. Stair anchors are coarse miniset origins. */
public sealed record AuthoritativeCavesGenerationResult(
    int Depth, AuthoritativeCavesEntry Entry, uint InputSeed, uint? InitialLevelSeed, uint AttemptSeed, uint FinalRandomState,
    IReadOnlyList<ushort> MegaTiles, IReadOnlyList<ushort> ReplacementMegaTiles, IReadOnlyList<bool> ProtectedMegaTiles,
    IReadOnlyList<byte> NativeTransparency, IReadOnlyList<byte> NativeTileFlags, IReadOnlyList<AuthoritativeCavesThemeRoom> Themes,
    AuthoritativeCathedralPoint StairsUp, AuthoritativeCathedralPoint StairsDown, AuthoritativeCathedralPoint? TownWarpStairs,
    AuthoritativeCathedralPoint EntryPosition, AuthoritativeCathedralPoint MinimumBounds, AuthoritativeCathedralPoint MaximumBounds,
    AuthoritativeCavesRectangle SetPieceRoom, AuthoritativeCavesRectangle SetPiece, int NextTransparencyValue,
    bool AnvilAvailable = false)
{
    // Stock L3 TIL has 156 eight-byte records; level_l3.cpp Warp emits the last four one-based IDs, 153-156.
    public const int NativeMegaTileCount = 156;
    public const int MegaWidth = 40, MegaHeight = 40, FineWidth = 112, FineHeight = 112;
    public ushort GetMegaTile(int x, int y) => MegaTiles[Cell(x, y, MegaWidth, MegaHeight)];
    public byte GetTransparency(int x, int y) => NativeTransparency[Cell(x, y, FineWidth, FineHeight)];

    internal void Validate()
    {
        if (Depth is < 9 or > 12 || !Enum.IsDefined(Entry) || Entry == AuthoritativeCavesEntry.TownWarpDown && Depth != 9)
            throw new InvalidDataException("Caves generation requires an L9-L12 depth and its native entry.");
        if (MegaTiles.Count != 1600 || ReplacementMegaTiles.Count != 1600 || ProtectedMegaTiles.Count != 1600
            || NativeTransparency.Count != 112 * 112 || NativeTileFlags.Count != 112 * 112
            || MegaTiles.Any(v => v is 0 or > NativeMegaTileCount) || ReplacementMegaTiles.Any(v => v is 0 or > NativeMegaTileCount))
            throw new InvalidDataException("Caves generation layers are incomplete or outside the native L3 tile range.");
        if (!MegaTiles.SequenceEqual(ReplacementMegaTiles) || SetPieceRoom != default || NextTransparencyValue is < 1 or > 51
            || MinimumBounds != new AuthoritativeCathedralPoint(16, 16) || MaximumBounds != new AuthoritativeCathedralPoint(96, 96)
            || Themes.Count > 50 || Themes.Any(r => r.X < 0 || r.Y < 0 || r.Width < 3 || r.Height < 3
                || r.X + r.Width > 40 || r.Y + r.Height > 40 || r.Transparency < 1 || r.Transparency >= NextTransparencyValue))
            throw new InvalidDataException("Caves generation has invalid native replacement/theme/bounds state.");
        if (AnvilAvailable ? Depth != 10 || SetPiece.Width != 11 || SetPiece.Height != 11
            : SetPiece != default || ProtectedMegaTiles.Any(v => v) || NativeTileFlags.Any(v => v != 0))
            throw new InvalidDataException("Quest-disabled Caves must not reserve an Anvil set piece or populated flags.");
        Anchor(StairsUp); Anchor(StairsDown);
        if ((Depth == 9) != TownWarpStairs.HasValue) throw new InvalidDataException("Only L9 has Caves Town warp stairs.");
        if (TownWarpStairs is { } warp) Anchor(warp);
        var a = Entry == AuthoritativeCavesEntry.Main ? StairsUp : Entry == AuthoritativeCavesEntry.Previous ? StairsDown : TownWarpStairs!.Value;
        var expected = new AuthoritativeCathedralPoint(16 + 2 * a.X + (Entry == AuthoritativeCavesEntry.Previous ? 3 : 1),
            16 + 2 * a.Y + (Entry == AuthoritativeCavesEntry.Previous ? 1 : 3));
        if (EntryPosition != expected) throw new InvalidDataException("Caves entry does not match its native stair origin.");
    }
    private static void Anchor(AuthoritativeCathedralPoint p)
    {
        if (p.X < 0 || p.Y < 0 || p.X > 36 || p.Y > 36) throw new InvalidDataException("Caves stair miniset is outside its native scan bounds.");
    }
    private static int Cell(int x, int y, int width, int height)
    {
        if ((uint)x >= width || (uint)y >= height) throw new ArgumentOutOfRangeException();
        return y * width + x;
    }
}

/** level_l3.cpp Pass3 / dungeon_common.cpp DRLG_LPass3. TIL pieces are supplied by setup, never opened from an archive here. */
public static class AuthoritativeCavesPieceMaterializer
{
    public static IReadOnlyList<ushort> Materialize(AuthoritativeCavesGenerationResult result, AuthoritativeDunPieceCatalog pieces)
    {
        ArgumentNullException.ThrowIfNull(result); ArgumentNullException.ThrowIfNull(pieces); result.Validate();
        var definitions = pieces.Definitions;
        if (definitions.Count != AuthoritativeCavesGenerationResult.NativeMegaTileCount || definitions.Where((value, index) => value.MegaTileId != index).Any())
            throw new InvalidDataException($"Caves Pass3 requires the ordered {AuthoritativeCavesGenerationResult.NativeMegaTileCount}-record L3 TIL catalog.");
        var fine = new ushort[112 * 112];
        for (var y = 0; y < 112; y += 2)
            for (var x = 0; x < 112; x += 2) Expand(x, y, 8);
        for (var y = 0; y < 40; y++)
            for (var x = 0; x < 40; x++) Expand(16 + 2 * x, 16 + 2 * y, result.GetMegaTile(x, y));
        return Array.AsReadOnly(fine);
        void Expand(int x, int y, int id)
        {
            var d = definitions[id - 1];
            fine[y * 112 + x] = checked((ushort)d.NorthWestPieceId);
            fine[y * 112 + x + 1] = checked((ushort)d.NorthEastPieceId);
            fine[(y + 1) * 112 + x] = checked((ushort)d.SouthWestPieceId);
            fine[(y + 1) * 112 + x + 1] = checked((ushort)d.SouthEastPieceId);
        }
    }
}
