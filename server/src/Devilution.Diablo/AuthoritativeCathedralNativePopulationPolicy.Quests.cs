namespace Devilution.Diablo;

public sealed partial class AuthoritativeCathedralNativePopulationPolicy
{
    // quests.cpp ResyncQuests and objects.cpp ObjChangeMapResync apply the back,
    // then the front, then the whole Banner room after the sign is handed in.
    internal AuthoritativeLevel ResyncBanner(AuthoritativeLevel level, int phase, bool nativeRectangles = true)
    {
        if (phase < (nativeRectangles ? 1 : 2) || QuestSites is not { Floor.SignReplacement: { } replacement } sites)
            return level;
        var origin = sites.RoomWorld(0, 0);
        var transparency = level.NativeTransparency.ToArray();
        for (var y = 1; phase >= 2 && y <= replacement.MegaHeight; y++)
            Array.Fill(transparency, (ushort)9, (origin.Y + y) * level.Width + origin.X + 1,
                replacement.MegaWidth + 8);
        if (!nativeRectangles && phase == 2)
            return AuthoritativeCathedralDoors.CopyLevel(level, transparency: transparency);

        var pieces = level.NativePieceLayer.ToArray();
        var special = level.NativeSpecialLayer.ToArray();
        var blocked = level.BlockedCells.ToHashSet();
        var missiles = level.MissileBlockedCells.ToHashSet();
        var nativeBlocked = level.NativePieceCollisionCells.ToHashSet();
        var nativeMissiles = level.NativePieceMissileBlockedCells.ToHashSet();
        var vision = level.NativeVisionBlockedCells.ToHashSet();
        foreach (var (x, y, tile) in BannerReplacements(replacement, phase)) {
            if (!QuestGeometry!.Pieces.TryGet((uint)tile - 1, out var four))
                throw new InvalidDataException("Native banner replacement lacks its TIL entry.");
            var top = (origin.Y + y * 2) * level.Width + origin.X + x * 2;
            Write(top, four.NorthWestPieceId);
            Write(top + 1, four.NorthEastPieceId);
            Write(top + level.Width, four.SouthWestPieceId);
            Write(top + level.Width + 1, four.SouthEastPieceId);
        }
        return AuthoritativeCathedralDoors.CopyLevel(level, pieces, special, blocked, missiles,
            nativeBlocked, nativeMissiles, vision, transparency: transparency,
            automapTiles: BannerAutomap(Bindings.AutomapTiles, phase, replacement, sites.Room!.Value));

        void Write(int cell, uint pieceId)
        {
            var piece = checked((ushort)pieceId);
            pieces[cell] = piece;
            special[cell] = AuthoritativeCathedralFreshLevelGenerator.InitialSpecial(piece);
            var flags = level.NativePieceProperties[piece];
            Set(blocked, cell, flags.HasFlag(AuthoritativeDunTileFlags.Solid));
            Set(nativeBlocked, cell, flags.HasFlag(AuthoritativeDunTileFlags.Solid));
            Set(missiles, cell, flags.HasFlag(AuthoritativeDunTileFlags.BlockMissile));
            Set(nativeMissiles, cell, flags.HasFlag(AuthoritativeDunTileFlags.BlockMissile));
            Set(vision, cell, flags.HasFlag(AuthoritativeDunTileFlags.BlockLight));
        }

        static void Set(HashSet<int> cells, int cell, bool present)
        {
            if (present) cells.Add(cell);
            else cells.Remove(cell);
        }
    }

    private static IReadOnlyList<ushort> BannerAutomap(IReadOnlyList<ushort> tiles, int phase,
        AuthoritativeDunMapAsset replacement, AuthoritativeCathedralPoint room)
    {
        if (tiles.Count == 0) return tiles;
        var opened = tiles.ToArray();
        foreach (var (x, y, tile) in BannerReplacements(replacement, phase))
            opened[(room.Y + y) * 40 + room.X + x] = tile;
        return opened;
    }

    private static IEnumerable<(int X, int Y, ushort Tile)> BannerReplacements(AuthoritativeDunMapAsset replacement, int phase)
    {
        var width = replacement.MegaWidth;
        var height = replacement.MegaHeight;
        for (var y = 0; y < height; y++) {
            for (var x = 0; x < width; x++) {
                var back = x >= width - 2 && y >= height - 2;
                var front = x <= width / 2 + 2 && y <= height / 2 - 2;
                var tile = replacement.TileLayer[y * width + x];
                if (tile != 0 && (phase >= 3 || back || phase == 2 && front))
                    yield return (x, y, tile);
            }
        }
    }
}
