namespace Devilution.Diablo;

public static partial class AuthoritativeHellGenerator
{
    private sealed partial class GenerationState
    {
        // dungeon_common.cpp FloodTransparencyValues / FindTransparencyValues, unchanged scanline order.
        private void FloodTransparencyValues(byte floorId)
        {
            var y = FineOffset;
            for (var megaY = 0; megaY < MegaHeight; megaY++) {
                var x = FineOffset;
                for (var megaX = 0; megaX < MegaWidth; megaX++) {
                    if (GetMega(megaX, megaY) == floorId && GetTransparency(x, y) == 0) {
                        FindTransparencyValues(x, y, floorId);
                        IncrementTransparencyValue();
                    }
                    x += 2;
                }
                y += 2;
            }
        }

        private void FindTransparencyValues(int floorX, int floorY, byte floorId)
        {
            var seeds = new Stack<TransparencySeed>();
            seeds.Push(new(floorX, floorX + 1, floorY, 1));
            while (seeds.Count != 0) {
                var seed = seeds.Pop();
                var scanLeft = seed.ScanStart;
                if (IsInside(scanLeft, seed.Y, floorId)) {
                    while (IsInside(scanLeft - 1, seed.Y, floorId)) {
                        FillTransparency(scanLeft - 1, seed.Y, floorId);
                        scanLeft--;
                    }
                    CheckDiagonals(scanLeft, seed.Y, -1, floorId, seeds);
                }
                if (scanLeft < seed.ScanStart)
                    seeds.Push(new(scanLeft, seed.ScanStart - 1, seed.Y - seed.Dy, -seed.Dy));

                var scanRight = seed.ScanStart;
                while (scanRight < seed.ScanEnd) {
                    while (IsInside(scanRight, seed.Y, floorId)) {
                        FillTransparency(scanRight, seed.Y, floorId);
                        scanRight++;
                    }
                    seeds.Push(new(scanLeft, scanRight - 1, seed.Y + seed.Dy, seed.Dy));
                    if (scanRight - 1 > seed.ScanEnd)
                        seeds.Push(new(seed.ScanEnd + 1, scanRight - 1, seed.Y - seed.Dy, -seed.Dy));
                    if (scanLeft < scanRight)
                        CheckDiagonals(scanRight - 1, seed.Y, 1, floorId, seeds);
                    while (scanRight < seed.ScanEnd && !IsInside(scanRight, seed.Y, floorId))
                        scanRight++;
                    scanLeft = scanRight;
                    if (scanLeft < seed.ScanEnd)
                        CheckDiagonals(scanLeft, seed.Y, -1, floorId, seeds);
                }
            }
        }

        private void CheckDiagonals(int x, int y, int direction, byte floorId, Stack<TransparencySeed> seeds)
        {
            var upY = y - 1;
            var upX = x + direction;
            if (!IsInside(x, upY, floorId) && IsInside(upX, upY, floorId))
                seeds.Push(new(upX, upX + 1, upY, -1));
            var downY = y + 1;
            var downX = x + direction;
            if (!IsInside(x, downY, floorId) && IsInside(downX, downY, floorId))
                seeds.Push(new(downX, downX + 1, downY, 1));
        }

        private bool IsInside(int x, int y, byte floorId)
            => GetTransparency(x, y) == 0 && IsFloorWorld(x, y, floorId);

        private bool IsFloorWorld(int x, int y, byte floorId)
        {
            var megaX = (x - FineOffset) / 2;
            var megaY = (y - FineOffset) / 2;
            return (uint)megaX < MegaWidth && (uint)megaY < MegaHeight && GetMega(megaX, megaY) == floorId;
        }

        private void FillTransparency(int x, int y, byte floorId)
        {
            ReadOnlySpan<(int X, int Y)> directions =
            [
                (-1, -1), (1, 1), (1, -1), (-1, 1), (0, -1), (-1, 0), (1, 0), (0, 1),
            ];
            foreach (var direction in directions)
                if (!IsFloorWorld(x + direction.X, y + direction.Y, floorId))
                    SetTransparency(x + direction.X, y + direction.Y, unchecked((sbyte)nextTransparencyValue));
            SetTransparency(x, y, unchecked((sbyte)nextTransparencyValue));
        }

    }
}
