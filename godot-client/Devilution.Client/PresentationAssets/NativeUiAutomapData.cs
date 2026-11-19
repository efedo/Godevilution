using System.Buffers.Binary;

namespace Devilution.Client.PresentationAssets;

public sealed record NativeUiAutomapData(int Family, string Source, byte[] Definitions, byte[]? TownTiles = null);

internal enum NativeMapType : byte
{
    None, Diamond, Vertical, Horizontal, Cross, FenceVertical, FenceHorizontal, Corner,
    CaveHorizontalCross, CaveVerticalCross, CaveHorizontal, CaveVertical, CaveCross, Bridge, River,
    RiverCornerEast, RiverCornerNorth, RiverCornerSouth, RiverCornerWest, RiverForkIn, RiverForkOut,
    RiverLeftIn, RiverLeftOut, RiverRightIn, RiverRightOut, CaveHorizontalWoodCross, CaveVerticalWoodCross,
    CaveLeftCorner, CaveRightCorner, CaveBottomCorner, CaveHorizontalWood, CaveVerticalWood, CaveWoodCross,
    CaveRightWoodCross, CaveLeftWoodCross, HorizontalLavaThin, VerticalLavaThin, BendSouthLavaThin,
    BendWestLavaThin, BendEastLavaThin, BendNorthLavaThin, VerticalWallLava, HorizontalWallLava, SELava,
    SWLava, NELava, NWLava, SLava, WLava, ELava, NLava, Lava, CaveHorizontalWallLava,
    CaveVerticalWallLava, HorizontalBridgeLava, VerticalBridgeLava, VerticalDiamond, HorizontalDiamond,
    PentagramClosed, PentagramOpen,
}

[Flags]
internal enum NativeMapFlags : byte
{
    None = 0, VerticalDoor = 1, HorizontalDoor = 2, VerticalArch = 4, HorizontalArch = 8,
    VerticalGrate = 16, HorizontalGrate = 32, Dirt = 64, Stairs = 128,
    VerticalPassage = VerticalDoor | VerticalArch | VerticalGrate,
    HorizontalPassage = HorizontalDoor | HorizontalArch | HorizontalGrate,
}

internal readonly record struct NativeMapTile(NativeMapType Type, NativeMapFlags Flags)
{
    internal bool Has(NativeMapFlags flags) => (Flags & flags) != 0;
}

internal static class NativeAutomapTables
{
    internal const int Width = 40, CellCount = Width * Width, DefinitionBytes = 512;

    internal static int FamilyFor(uint level) => level == 0 ? 0 : level <= 16 ? 1 + (int)(level - 1) / 4 : -1;
    internal static string AmpPath(int family) => family == 0 ? "levels/towndata/automap.amp" : $"levels/l{family}data/l{family}.amp";
    internal const string TownLayoutPath = "levels/towndata/automap.dun";

    /** InitAutomap uses one-based mega tile IDs and applies native corrections to the raw table. */
    internal static byte[] DecodeAmp(ReadOnlySpan<byte> source, int family)
    {
        if (family is < 0 or > 4 || source.Length is < 2 or > 510 || (source.Length & 1) != 0)
            throw new InvalidDataException("Invalid native automap .amp size or family.");
        var minimumRecords = family switch { 0 => 14, 2 => 42, 3 => 152, 4 => 112, _ => 1 };
        if (source.Length / 2 < minimumRecords)
            throw new InvalidDataException("Truncated native automap definitions.");
        var table = new byte[DefinitionBytes];
        for (var at = 0; at < source.Length; at += 2) {
            if (source[at] > (byte)NativeMapType.PentagramOpen)
                throw new InvalidDataException($"Invalid native automap type at record {at / 2}.");
        }
        source.CopyTo(table.AsSpan(2));
        void Fix(int index, NativeMapType type, NativeMapFlags flags = NativeMapFlags.None)
        {
            // Native fixes external (zero-based) records before installing them at ID + 1.
            table[(index + 1) * 2] = (byte)type;
            table[(index + 1) * 2 + 1] = (byte)flags;
        }

        if (family == 2) Fix(41, NativeMapType.FenceHorizontal);
        if (family is 0 or 3) {
            Fix(4, NativeMapType.CaveBottomCorner);
            Fix(12, NativeMapType.CaveRightCorner);
            Fix(13, NativeMapType.CaveLeftCorner);
        }
        if (family == 3) {
            foreach (var index in new[] { 129, 131 }) Fix(index, NativeMapType.CaveHorizontalWoodCross);
            foreach (var index in new[] { 133, 135, 150 }) Fix(index, NativeMapType.CaveHorizontalWood);
            foreach (var index in new[] { 145, 147 }) Fix(index, NativeMapType.CaveHorizontalWood, NativeMapFlags.VerticalDoor);
            foreach (var index in new[] { 130, 132 }) Fix(index, NativeMapType.CaveVerticalWoodCross);
            foreach (var index in new[] { 134, 136, 151 }) Fix(index, NativeMapType.CaveVerticalWood);
            foreach (var index in new[] { 146, 148 }) Fix(index, NativeMapType.CaveVerticalWood, NativeMapFlags.HorizontalDoor);
            foreach (var index in new[] { 137, 140, 141, 142 }) Fix(index, NativeMapType.CaveWoodCross);
            Fix(138, NativeMapType.CaveRightWoodCross);
            Fix(139, NativeMapType.CaveLeftWoodCross);
            Fix(14, NativeMapType.HorizontalLavaThin);
            Fix(15, NativeMapType.HorizontalLavaThin);
            Fix(16, NativeMapType.VerticalLavaThin);
            Fix(17, NativeMapType.VerticalLavaThin);
            for (var index = 18; index <= 32; index++)
                Fix(index, (NativeMapType)((int)NativeMapType.BendSouthLavaThin + index - 18));
            for (var index = 33; index <= 40; index++) Fix(index, NativeMapType.Lava);
            Fix(41, NativeMapType.CaveHorizontalWallLava);
            Fix(42, NativeMapType.CaveVerticalWallLava);
            Fix(43, NativeMapType.HorizontalBridgeLava);
            Fix(44, NativeMapType.VerticalBridgeLava);
        }
        if (family == 4) {
            Fix(51, NativeMapType.VerticalDiamond);
            Fix(55, NativeMapType.HorizontalDiamond);
            Fix(102, NativeMapType.PentagramClosed);
            Fix(111, NativeMapType.PentagramOpen);
        }
        return table;
    }

    /** Town uses its own open automap.dun rather than Town terrain mega tile numbers. */
    internal static byte[] DecodeTownLayout(ReadOnlySpan<byte> source)
    {
        if (source.Length < 4 + CellCount * 2 || BinaryPrimitives.ReadUInt16LittleEndian(source) != Width
            || BinaryPrimitives.ReadUInt16LittleEndian(source[2..]) != Width)
            throw new InvalidDataException("Invalid native Town automap.dun dimensions.");
        var tiles = new byte[CellCount];
        for (var i = 0; i < tiles.Length; i++) {
            var id = BinaryPrimitives.ReadUInt16LittleEndian(source[(4 + i * 2)..]);
            if (id > byte.MaxValue) throw new InvalidDataException("Invalid native Town automap tile ID.");
            tiles[i] = (byte)id;
        }
        return tiles;
    }

    internal static bool IsInside(int x, int y) => (uint)x < Width && (uint)y < Width;

    internal static NativeMapTile Tile(byte[] definitions, uint id)
        => id > byte.MaxValue ? default : new((NativeMapType)definitions[id * 2], (NativeMapFlags)definitions[id * 2 + 1]);
}
