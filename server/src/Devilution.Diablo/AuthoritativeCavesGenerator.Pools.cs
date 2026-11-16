namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l3.cpp: SpawnEdge. */
        private bool SpawnEdge(int x, int y, ref int totarea)
        {
            ReadOnlySpan<byte> spawntable = [0x00, 0x0A, 0x43, 0x05, 0x2c, 0x06, 0x09, 0x00, 0x00, 0x1c, 0x83, 0x06, 0x09, 0x0A, 0x05];

            if (totarea > 40) {
                return true;
            }
            if (x < 0 || y < 0 || x >= MegaWidth || y >= MegaHeight) {
                return true;
            }
            if ((GetMega(x, y) & 0x80) != 0) {
                return false;
            }
            if (GetMega(x, y) > 15) {
                return true;
            }

            byte i = GetMega(x, y);
            SetMega(x, y, GetMega(x, y) | (0x80));
            totarea += 1;

            if ((spawntable[i] & 8) != 0 && SpawnEdge(x, y - 1, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 4) != 0 && SpawnEdge(x, y + 1, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 2) != 0 && SpawnEdge(x + 1, y, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 1) != 0 && SpawnEdge(x - 1, y, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 0x80) != 0 && Spawn(x, y - 1, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 0x40) != 0 && Spawn(x, y + 1, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 0x20) != 0 && Spawn(x + 1, y, ref totarea)) {
                return true;
            }
            if ((spawntable[i] & 0x10) != 0 && Spawn(x - 1, y, ref totarea)) {
                return true;
            }

            return false;
        }

        /** level_l3.cpp: Spawn. */
        private bool Spawn(int x, int y, ref int totarea)
        {
            ReadOnlySpan<byte> spawntable = [0x00, 0x0A, 0x03, 0x05, 0x0C, 0x06, 0x09, 0x00, 0x00, 0x0C, 0x03, 0x06, 0x09, 0x0A, 0x05];

            if (totarea > 40) {
                return true;
            }
            if (x < 0 || y < 0 || x >= MegaWidth || y >= MegaHeight) {
                return true;
            }
            if ((GetMega(x, y) & 0x80) != 0) {
                return false;
            }
            if (GetMega(x, y) > 15) {
                return true;
            }

            byte i = GetMega(x, y);
            SetMega(x, y, GetMega(x, y) | (0x80));
            totarea += 1;

            if (i != 8) {
                if ((spawntable[i] & 8) != 0 && SpawnEdge(x, y - 1, ref totarea)) {
                    return true;
                }
                if ((spawntable[i] & 4) != 0 && SpawnEdge(x, y + 1, ref totarea)) {
                    return true;
                }
                if ((spawntable[i] & 2) != 0 && SpawnEdge(x + 1, y, ref totarea)) {
                    return true;
                }
                if ((spawntable[i] & 1) != 0 && SpawnEdge(x - 1, y, ref totarea)) {
                    return true;
                }
            } else {
                if (Spawn(x + 1, y, ref totarea)) {
                    return true;
                }
                if (Spawn(x - 1, y, ref totarea)) {
                    return true;
                }
                if (Spawn(x, y + 1, ref totarea)) {
                    return true;
                }
                if (Spawn(x, y - 1, ref totarea)) {
                    return true;
                }
            }

            return false;
        }

        /** level_l3.cpp: PlaceSlimePool. */
        private bool PlaceSlimePool()
        {
            int lavapool = 0;

            if (PlaceMiniSetRandom(HivePattern41, 30))
                lavapool++;
            if (PlaceMiniSetRandom(HivePattern42, 40))
                lavapool++;
            if (PlaceMiniSetRandom(HivePattern39, 50))
                lavapool++;
            if (PlaceMiniSetRandom(HivePattern40, 60))
                lavapool++;

            return lavapool >= 3;
        }

        /** level_l3.cpp: PlaceLavaPool. */
        private bool PlaceLavaPool()
        {
            ReadOnlySpan<byte> Poolsub = [0, 35, 26, 36, 25, 29, 34, 7, 33, 28, 27, 37, 32, 31, 30];

            bool lavePoolPlaced = false;

            for (int duny = 0; duny < MegaHeight; duny++) {
                for (int dunx = 0; dunx < MegaHeight; dunx++) {
                    if (GetMega(dunx, duny) != 8) {
                        continue;
                    }
                    SetMega(dunx, duny, GetMega(dunx, duny) | (0x80));
                    int totarea = 1;
                    bool found = true;
                    if (dunx + 1 < MegaWidth) {
                        found = Spawn(dunx + 1, duny, ref totarea);
                    }
                    if (dunx - 1 > 0 && !found) {
                        found = Spawn(dunx - 1, duny, ref totarea);
                    } else {
                        found = true;
                    }
                    if (duny + 1 < MegaHeight && !found) {
                        found = Spawn(dunx, duny + 1, ref totarea);
                    } else {
                        found = true;
                    }
                    if (duny - 1 > 0 && !found) {
                        found = Spawn(dunx, duny - 1, ref totarea);
                    } else {
                        found = true;
                    }
                    bool placePool = random.GenerateRnd(100) < 25;
                    for (int j = Math.Max(duny - totarea, 0); j < Math.Min(duny + totarea, MegaHeight); j++) {
                        for (int i = Math.Max(dunx - totarea, 0); i < Math.Min(dunx + totarea, MegaWidth); i++) {
                            // BUGFIX: In the following swap the order to first do the
                            // index checks and only then access the current megatile (fixed)
                            if ((GetMega(i, j) & 0x80) != 0) {
                                SetMega(i, j, GetMega(i, j) & (~0x80));
                                if (totarea > 4 && placePool && !found) {
                                    byte k = Poolsub[GetMega(i, j)];
                                    if (k != 0 && k <= 37) {
                                        SetMega(i, j, k);
                                    }
                                    lavePoolPlaced = true;
                                }
                            }
                        }
                    }
                }
            }

            return lavePoolPlaced;
        }
    }
}
