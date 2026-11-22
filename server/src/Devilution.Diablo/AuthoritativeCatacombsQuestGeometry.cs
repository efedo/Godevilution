using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo;

/** ObjChangeMap copies the replacement layer. The native book and pedestal frames retain progress. */
internal sealed class AuthoritativeCatacombsQuestGeometry(
    AuthoritativeCatacombsGenerationResult generation,
    AuthoritativeDunPieceCatalog til,
    AuthoritativeCatacombsQuestLayout layout,
    bool zharHasLibrary)
{
    private readonly HashSet<(int Type, int X, int Y)> lateObjects = layout.SetPieceQuest == Valor
        ? layout.Objects(generation.SetPiece).Select(entry => (entry.Type, entry.Tile.X, entry.Tile.Y)).ToHashSet() : [];

    internal AuthoritativeCatacombsRectangle Area => generation.SetPiece;
    internal bool IsDeferredObject(uint type, int x, int y)
        => lateObjects.Count != 0 && lateObjects.Contains(((int)type, x, y));
    internal bool NoZharLibrary => layout.Zhar && !zharHasLibrary;
    internal int ZharSpeechTicks => layout.ZharSpeechTicks;
    internal uint SetPieceQuest => layout.SetPieceQuest;

    internal AuthoritativeLevel Apply(AuthoritativeLevel source, int stage, IReadOnlySet<int> doorCells)
    {
        if (stage == 0 || SetPieceQuest is not (Blind or Chamber or Valor))
            return source;
        var pieces = source.NativePieceLayer.ToArray();
        var special = source.NativeSpecialLayer.ToArray();
        var transparency = source.NativeTransparency.ToArray();
        var mega = generation.MegaTiles.ToArray();
        var area = Area;
        if (SetPieceQuest != Valor || stage == 3) {
            var bookBorder = SetPieceQuest == Valor ? 0 : 1;
            Change(area.X, area.Y, area.Width + bookBorder, area.Height + bookBorder);
        } else {
            Change(area.X, area.Y + 3, 2, 4);
            if (stage >= 2)
                Change(area.X + 6, area.Y + 3, area.Width - 6, 4);
        }

        if (SetPieceQuest == Blind) {
            // DRLG_MRectTrans excludes the outer fine border.
            for (var y = 16 + 2 * area.Y + 1; y < 16 + 2 * (area.Y + area.Height + 1); y++)
                for (var x = 16 + 2 * area.X + 1; x < 16 + 2 * (area.X + area.Width + 1); x++)
                    transparency[y * source.Width + x] = 9;
        }
        var blocked = new List<int>();
        var missile = new List<int>();
        var vision = new List<int>();
        for (var cell = 0; cell < pieces.Length; cell++) {
            var flags = source.NativePieceProperties[pieces[cell]];
            if ((flags & AuthoritativeDunTileFlags.Solid) != 0) blocked.Add(cell);
            if ((flags & AuthoritativeDunTileFlags.BlockMissile) != 0) missile.Add(cell);
            if ((flags & AuthoritativeDunTileFlags.BlockLight) != 0) vision.Add(cell);
        }
        return AuthoritativeCathedralDoors.CopyLevel(source, pieces: pieces, special: special,
            blocked: blocked, missile: missile, nativeBlocked: blocked, nativeMissile: missile,
            vision: vision, transparency: transparency, automapTiles: mega);

        void Change(int x0, int y0, int dx, int dy)
        {
            var width = source.Width;
            for (var y = y0; y <= y0 + dy; y++)
                for (var x = x0; x <= x0 + dx; x++) {
                    var coarse = y * AuthoritativeCatacombsGenerationResult.MegaWidth + x;
                    var tile = generation.ReplacementMegaTiles[coarse];
                    mega[coarse] = tile;
                    if (!til.TryGet((uint)(tile - 1), out var row))
                        throw new InvalidDataException("Catacombs quest replacement references a missing L2 tile.");
                    var top = (16 + 2 * y) * width + 16 + 2 * x;
                    SetPiece(top, row.NorthWestPieceId);
                    SetPiece(top + 1, row.NorthEastPieceId);
                    SetPiece(top + width, row.SouthWestPieceId);
                    SetPiece(top + width + 1, row.SouthEastPieceId);
                }
            // ObjL2Special's second pass writes the overhangs in neighbouring cells.
            for (var y = 16 + 2 * y0; y <= 17 + 2 * (y0 + dy); y++)
                for (var x = 16 + 2 * x0; x <= 17 + 2 * (x0 + dx); x++) {
                    var cell = y * width + x;
                    if (pieces[cell] == 131) {
                        special[cell + width] = 2;
                        special[cell + 2 * width] = 1;
                    } else if (pieces[cell] is 134 or 138) {
                        special[cell + 1] = 3;
                        special[cell + 2] = 4;
                    }
                }
        }
        void SetPiece(int cell, uint piece)
        {
            // ResyncDoors restores the admitted door's live state.
            if (doorCells.Contains(cell))
                return;
            pieces[cell] = checked((ushort)piece);
            special[cell] = piece switch {
                540 or 177 or 550 => 5,
                541 or 552 => 6,
                _ => 0,
            };
        }
    }
}
