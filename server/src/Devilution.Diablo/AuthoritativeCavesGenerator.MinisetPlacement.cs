namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** Miniset::matches / place, dungeon_common.h; matches respects protected cells even for search wildcards. */
        private bool Matches(MiniSet miniset, NativePoint origin)
        {
            for (var y = 0; y < miniset.Height; y++)
                for (var x = 0; x < miniset.Width; x++) {
                    var tile = miniset.Search[y * miniset.Width + x];
                    if (tile != 0 && GetMega(origin.X + x, origin.Y + y) != tile) return false;
                    if (protectedTiles[(origin.Y + y) * MegaWidth + origin.X + x]) return false;
                }
            return true;
        }
        private void Place(MiniSet miniset, NativePoint origin)
        {
            for (var y = 0; y < miniset.Height; y++)
                for (var x = 0; x < miniset.Width; x++) {
                    var tile = miniset.Replace[y * miniset.Width + x];
                    if (tile != 0) SetMega(origin.X + x, origin.Y + y, tile);
                }
        }

        /** dungeon_common.cpp: PlaceMiniSet, native 199 tries and pre-incremented scan wrap. */
        private NativePoint? PlaceMiniSet(MiniSet miniset)
        {
            var x = random.GenerateRnd(MegaWidth - miniset.Width);
            var y = random.GenerateRnd(MegaHeight - miniset.Height);
            for (var i = 0; i < 199; i++, x++) {
                if (x == MegaWidth - miniset.Width) {
                    x = 0; y++;
                    if (y == MegaHeight - miniset.Height) y = 0;
                }
                // setPieceRoom is empty for both the Caves profile and native Anvil placement.
                var position = new NativePoint(x, y);
                if (!Matches(miniset, position)) continue;
                Place(miniset, position); return position;
            }
            return null;
        }

        /** level_l3.cpp: PlaceCaveStairs. Anchors are coarse miniset origins, as in the Catacombs result. */
        private bool PlaceCaveStairs()
        {
            var position = PlaceMiniSet(L3UP);
            if (position is null) return false;
            stairsUp = position.Value;
            if (entry == AuthoritativeCavesEntry.Main) viewPosition = World(position.Value, 1, 3);
            position = PlaceMiniSet(L3DOWN);
            if (position is null) return false;
            stairsDown = position.Value;
            if (entry == AuthoritativeCavesEntry.Previous) viewPosition = World(position.Value, 3, 1);
            if (depth == 9) {
                position = PlaceMiniSet(L3HOLDWARP);
                if (position is null) return false;
                townWarpStairs = position.Value;
                if (entry == AuthoritativeCavesEntry.TownWarpDown) viewPosition = World(position.Value, 1, 3);
            }
            return true;
        }
        private static NativePoint World(NativePoint p, int x, int y) => new(FineOffset + 2 * p.X + x, FineOffset + 2 * p.Y + y);

        /** level_l3.cpp: CanReplaceTile. Keep the native p2/NorthWest compatibility bug. */
        private bool CanReplaceTile(byte replacement, NativePoint tile)
        {
            if (replacement is < 84 or > 100) return true;
            bool Compare(int x1, int y1) => (uint)x1 < MegaWidth && (uint)y1 < MegaHeight
                && (uint)(tile.X - 1) < MegaWidth && (uint)tile.Y < MegaHeight
                && GetMega(x1, y1) >= 84 && GetMega(tile.X - 1, tile.Y) <= 100;
            return !(Compare(tile.X - 1, tile.Y) || Compare(tile.X + 1, tile.Y)
                || Compare(tile.X, tile.Y + 1) || Compare(tile.X, tile.Y - 1));
        }

        /** level_l3.cpp: PlaceMiniSetRandom; notably omits the final possible origin in each axis. */
        private bool PlaceMiniSetRandom(MiniSet miniset, int percent)
        {
            var placed = false;
            for (var y = 0; y < MegaHeight - miniset.Height; y++)
                for (var x = 0; x < MegaWidth - miniset.Width; x++) {
                    var p = new NativePoint(x, y);
                    if (!Matches(miniset, p) || !CanReplaceTile(miniset.Replace[0], p)) continue;
                    if (random.GenerateRnd(100) >= percent) continue;
                    Place(miniset, p); placed = true;
                }
            return placed;
        }
        private void PlaceMiniSetRandom1x1(byte search, byte replace, int percent) => PlaceMiniSetRandom(new(1, 1, [search], [replace]), percent);

        /** level_l3.cpp: PoolFix; rectangle and neighbour traversal are row-major. */
        private void PoolFix()
        {
            for (var y = 1; y < MegaHeight - 1; y++)
                for (var x = 1; x < MegaWidth - 1; x++) {
                    if (GetMega(x, y) != 8) continue;
                    var found = false;
                    for (var yy = y - 1; yy <= y + 1 && !found; yy++)
                        for (var xx = x - 1; xx <= x + 1; xx++)
                            if (GetMega(xx, yy) is >= 25 and <= 41) { SetMega(x, y, 33); found = true; break; }
                }
        }

        /** level_l3.cpp: PlaceAnvil. Called only by the internal native quest-enabled fixture comparison. */
        private bool PlaceAnvil()
        {
            const int width = 11, height = 11;
            var sx = random.GenerateRnd(MegaWidth - width); var sy = random.GenerateRnd(MegaHeight - height);
            for (var tries = 0; ; tries++, sx++) {
                if (tries > 198) return false;
                if (sx == MegaWidth - width) { sx = 0; sy++; if (sy == MegaHeight - height) sy = 0; }
                var found = true;
                for (var y = sy; y < sy + height && found; y++)
                    for (var x = sx; x < sx + width; x++)
                        if (protectedTiles[y * MegaWidth + x] || GetMega(x, y) != 7) { found = false; break; }
                if (found) break;
            }
            for (var y = 0; y < 9; y++)
                for (var x = 0; x < 9; x++) {
                    var tile = unchecked((byte)anvilData![y * 9 + x]);
                    SetMega(sx + 1 + x, sy + 1 + y, tile != 0 ? tile : 7);
                    if (tile != 0) protectedTiles[(sy + 1 + y) * MegaWidth + sx + 1 + x] = true;
                }
            setPiece = new(sx, sy, width, height);
            for (var y = sy; y < sy + height; y++)
                for (var x = sx; x < sx + width; x++) protectedTiles[y * MegaWidth + x] = true;
            SetMega(sx + 7, sy + 5, 2); SetMega(sx + 8, sy + 5, 2); SetMega(sx + 9, sy + 5, 2);
            return true;
        }
    }
}
