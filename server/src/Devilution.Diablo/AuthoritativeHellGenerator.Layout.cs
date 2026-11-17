namespace Devilution.Diablo;

public static partial class AuthoritativeHellGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l4.cpp ApplyShadowsPatterns. */
        private void ApplyShadowsPatterns()
        {
            for (int y = 1; y < MegaHeight; y++) {
                for (int x = 1; x < MegaHeight; x++) {
                    if (!(GetMega(x, y) is 3 or 4 or 8 or 15)) {
                        continue;
                    }
                    if (GetMega(x - 1, y) == 6) {
                        SetMega(x - 1, y, 47);
                    }
                    if (GetMega(x - 1, y - 1) == 6) {
                        SetMega(x - 1, y - 1, 48);
                    }
                }
            }
        }

        /** level_l4.cpp InitDungeonFlags. */
        private void InitDungeonFlags()
        {
            Array.Clear(dungeonMask);
            Array.Clear(protectedTiles);
            Array.Fill(megaTiles, (byte)30);
        }

        /** level_l4.cpp MirrorDungeonLayout. */
        private void MirrorDungeonLayout()
        {
            for (int y = 0; y < MegaHeight / 2; y++) {
                for (int x = 0; x < MegaWidth / 2; x++) {
                    if (GetMask(x, y)) {
                        SetMask(x, MegaHeight - 1 - y, true);
                        SetMask(MegaWidth - 1 - x, y, true);
                        SetMask(MegaWidth - 1 - x, MegaHeight - 1 - y, true);
                    }
                }
            }
        }

        /** level_l4.cpp MakeDmt. */
        private void MakeDmt()
        {
            for (int y = 0; y < MegaHeight - 1; y++) {
                for (int x = 0; x < MegaWidth - 1; x++) {
                    var val = ((GetMask(x + 1, y + 1) ? 1 : 0) << 3) | ((GetMask(x, y + 1) ? 1 : 0) << 2) | ((GetMask(x + 1, y) ? 1 : 0) << 1) | ((GetMask(x, y) ? 1 : 0) << 0);
                    SetMega(x, y, L4ConvTbl[val]);
                }
            }
        }

        /** level_l4.cpp HorizontalWallOk. */
        private int HorizontalWallOk(int i, int j)
        {
            int x;
            for (x = 1; GetMega(i + x, j) == 6; x++) {
                if (IsProtected(i + x, j)) {
                    break;
                }
                if (GetMega(i + x, j - 1) != 6) {
                    break;
                }
                if (GetMega(i + x, j + 1) != 6) {
                    break;
                }
            }

            if ((GetMega(i + x, j) is 10 or 12 or 13 or 15 or 16 or 21 or 22) && x > 3)
                return x;

            return -1;
        }

        /** level_l4.cpp VerticalWallOk. */
        private int VerticalWallOk(int i, int j)
        {
            int y;
            for (y = 1; GetMega(i, j + y) == 6; y++) {
                if (IsProtected(i, j + y)) {
                    break;
                }
                if (GetMega(i - 1, j + y) != 6) {
                    break;
                }
                if (GetMega(i + 1, j + y) != 6) {
                    break;
                }
            }

            if ((GetMega(i, j + y) is 8 or 9 or 11 or 14 or 15 or 16 or 21 or 23) && y > 3)
                return y;

            return -1;
        }

        /** level_l4.cpp HorizontalWall. */
        private void HorizontalWall(int i, int j, int dx)
        {
            if (GetMega(i, j) == 13) {
                SetMega(i, j, 17);
            }
            if (GetMega(i, j) == 16) {
                SetMega(i, j, 11);
            }
            if (GetMega(i, j) == 12) {
                SetMega(i, j, 14);
            }

            for (int xx = 1; xx < dx; xx++) {
                SetMega(i + xx, j, 2);
            }

            if (GetMega(i + dx, j) == 15) {
                SetMega(i + dx, j, 14);
            }
            if (GetMega(i + dx, j) == 10) {
                SetMega(i + dx, j, 17);
            }
            if (GetMega(i + dx, j) == 21) {
                SetMega(i + dx, j, 23);
            }
            if (GetMega(i + dx, j) == 22) {
                SetMega(i + dx, j, 29);
            }

            var opening = random.GenerateRnd(dx - 3) + 1;
            SetMega(i + opening, j, 57);
            SetMega(i + opening + 2, j, 56);
            SetMega(i + opening + 1, j, 60);

            if (GetMega(i + opening, j - 1) == 6) {
                SetMega(i + opening, j - 1, 58);
            }
            if (GetMega(i + opening + 1, j - 1) == 6) {
                SetMega(i + opening + 1, j - 1, 59);
            }
        }

        /** level_l4.cpp VerticalWall. */
        private void VerticalWall(int i, int j, int dy)
        {
            if (GetMega(i, j) == 14) {
                SetMega(i, j, 17);
            }
            if (GetMega(i, j) == 8) {
                SetMega(i, j, 9);
            }
            if (GetMega(i, j) == 15) {
                SetMega(i, j, 10);
            }

            for (int yy = 1; yy < dy; yy++) {
                SetMega(i, j + yy, 1);
            }

            if (GetMega(i, j + dy) == 11) {
                SetMega(i, j + dy, 17);
            }
            if (GetMega(i, j + dy) == 9) {
                SetMega(i, j + dy, 10);
            }
            if (GetMega(i, j + dy) == 16) {
                SetMega(i, j + dy, 13);
            }
            if (GetMega(i, j + dy) == 21) {
                SetMega(i, j + dy, 22);
            }
            if (GetMega(i, j + dy) == 23) {
                SetMega(i, j + dy, 29);
            }

            var opening = random.GenerateRnd(dy - 3) + 1;
            SetMega(i, j + opening, 53);
            SetMega(i, j + opening + 2, 52);
            SetMega(i, j + opening + 1, 6);

            if (GetMega(i - 1, j + opening) == 6) {
                SetMega(i - 1, j + opening, 54);
            }
            if (GetMega(i - 1, j + opening - 1) == 6) {
                SetMega(i - 1, j + opening - 1, 55);
            }
        }

        /** level_l4.cpp AddWall. */
        private void AddWall()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (IsProtected(i, j)) {
                        continue;
                    }
                    foreach (var d in new[] { 10, 12, 13, 15, 16, 21, 22 }) {
                        if (d == GetMega(i, j)) {
                            random.Discard(1);
                            var x = HorizontalWallOk(i, j);
                            if (x != -1) {
                                HorizontalWall(i, j, x);
                            }
                        }
                    }
                    foreach (var d in new[] { 8, 9, 11, 14, 15, 16, 21, 23 }) {
                        if (d == GetMega(i, j)) {
                            random.Discard(1);
                            var y = VerticalWallOk(i, j);
                            if (y != -1) {
                                VerticalWall(i, j, y);
                            }
                        }
                    }
                }
            }
        }
    }
}
