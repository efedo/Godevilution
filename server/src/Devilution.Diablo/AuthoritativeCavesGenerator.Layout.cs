namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l3.cpp: InitDungeonFlags. */
        private void InitDungeonFlags()
        {
            Array.Clear(megaTiles);
            Array.Clear(protectedTiles);
        }

        /** level_l3.cpp: FillRoom. */
        private bool FillRoom(int x1, int y1, int x2, int y2)
        {
            if (x1 <= 1 || x2 >= 34 || y1 <= 1 || y2 >= 38) {
                return false;
            }

            int v = 0;
            for (int j = y1; j <= y2; j++) {
                for (int i = x1; i <= x2; i++) {
                    v += GetMega(i, j);
                }
            }

            if (v != 0) {
                return false;
            }

            for (int j = y1 + 1; j < y2; j++) {
                for (int i = x1 + 1; i < x2; i++) {
                    SetMega(i, j, 1);
                }
            }
            for (int j = y1; j <= y2; j++) {
                if (!random.FlipCoin(2)) {
                    SetMega(x1, j, 1);
                }
                if (!random.FlipCoin(2)) {
                    SetMega(x2, j, 1);
                }
            }
            for (int i = x1; i <= x2; i++) {
                if (!random.FlipCoin(2)) {
                    SetMega(i, y1, 1);
                }
                if (!random.FlipCoin(2)) {
                    SetMega(i, y2, 1);
                }
            }

            return true;
        }

        /** level_l3.cpp: CreateBlock. */
        private void CreateBlock(NativePoint point, int obs, int dir)
        {
            int x1 = 0;
            int y1 = 0;
            int x2 = 0;
            int y2 = 0;

            int blksizex = random.RandomIntBetween(3, 4);
            int blksizey = random.RandomIntBetween(3, 4);

            if (dir == 0) {
                y2 = point.Y - 1;
                y1 = y2 - blksizey;
                if (blksizex < obs) {
                    x1 = random.GenerateRnd(blksizex) + point.X;
                }
                if (blksizex == obs) {
                    x1 = point.X;
                }
                if (blksizex > obs) {
                    x1 = point.X - random.GenerateRnd(blksizex);
                }
                x2 = blksizex + x1;
            }
            if (dir == 1) {
                x1 = point.X + 1;
                x2 = x1 + blksizex;
                if (blksizey < obs) {
                    y1 = random.GenerateRnd(blksizey) + point.Y;
                }
                if (blksizey == obs) {
                    y1 = point.Y;
                }
                if (blksizey > obs) {
                    y1 = point.Y - random.GenerateRnd(blksizey);
                }
                y2 = y1 + blksizey;
            }
            if (dir == 2) {
                y1 = point.Y + 1;
                y2 = y1 + blksizey;
                if (blksizex < obs) {
                    x1 = random.GenerateRnd(blksizex) + point.X;
                }
                if (blksizex == obs) {
                    x1 = point.X;
                }
                if (blksizex > obs) {
                    x1 = point.X - random.GenerateRnd(blksizex);
                }
                x2 = blksizex + x1;
            }
            if (dir == 3) {
                x2 = point.X - 1;
                x1 = x2 - blksizex;
                if (blksizey < obs) {
                    y1 = random.GenerateRnd(blksizey) + point.Y;
                }
                if (blksizey == obs) {
                    y1 = point.Y;
                }
                if (blksizey > obs) {
                    y1 = point.Y - random.GenerateRnd(blksizey);
                }
                y2 = y1 + blksizey;
            }

            if (FillRoom(x1, y1, x2, y2)) {
                if (random.FlipCoin(4))
                    return;

                if (dir != 2) {
                    CreateBlock(new(x1, y1), blksizey, 0);
                }
                if (dir != 3) {
                    CreateBlock(new(x2, y1), blksizex, 1);
                }
                if (dir != 0) {
                    CreateBlock(new(x1, y2), blksizey, 2);
                }
                if (dir != 1) {
                    CreateBlock(new(x1, y1), blksizex, 3);
                }
            }
        }

        /** level_l3.cpp: FloorArea. */
        private void FloorArea(int x1, int y1, int x2, int y2)
        {
            for (int j = y1; j <= y2; j++) {
                for (int i = x1; i <= x2; i++) {
                    SetMega(i, j, 1);
                }
            }
        }

        /** level_l3.cpp: FillDiagonals. */
        private void FillDiagonals()
        {
            for (int j = 0; j < MegaHeight - 1; j++) {
                for (int i = 0; i < MegaWidth - 1; i++) {
                    int v = GetMega(i + 1, j + 1) + (2 * GetMega(i, j + 1)) + (4 * GetMega(i + 1, j)) + (8 * GetMega(i, j));
                    if (v == 6) {
                        if (random.FlipCoin(2)) {
                            SetMega(i, j, 1);
                        } else {
                            SetMega(i + 1, j + 1, 1);
                        }
                    }
                    if (v == 9) {
                        if (random.FlipCoin(2)) {
                            SetMega(i + 1, j, 1);
                        } else {
                            SetMega(i, j + 1, 1);
                        }
                    }
                }
            }
        }

        /** level_l3.cpp: FillSingles. */
        private void FillSingles()
        {
            for (int j = 1; j < MegaHeight - 1; j++) {
                for (int i = 1; i < MegaWidth - 1; i++) {
                    if (GetMega(i, j) == 0
                        && GetMega(i, j - 1) + GetMega(i - 1, j - 1) + GetMega(i + 1, j - 1) == 3
                        && GetMega(i + 1, j) + GetMega(i - 1, j) == 2
                        && GetMega(i, j + 1) + GetMega(i - 1, j + 1) + GetMega(i + 1, j + 1) == 3) {
                        SetMega(i, j, 1);
                    }
                }
            }
        }

        /** level_l3.cpp: FillStraights. */
        private void FillStraights()
        {
            int xc = 0;
            int yc = 0;

            for (int j = 0; j < MegaHeight - 1; j++) {
                int xs = 0;
                for (int i = 0; i < 37; i++) {
                    if (GetMega(i, j) == 0 && GetMega(i, j + 1) == 1) {
                        if (xs == 0) {
                            xc = i;
                        }
                        xs++;
                    } else {
                        if (xs > 3 && !random.FlipCoin(2)) {
                            for (int k = xc; k < i; k++) {
                                int rv = random.GenerateRnd(2);
                                SetMega(k, j, rv);
                            }
                        }
                        xs = 0;
                    }
                }
            }
            for (int j = 0; j < MegaHeight - 1; j++) {
                int xs = 0;
                for (int i = 0; i < 37; i++) {
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 0) {
                        if (xs == 0) {
                            xc = i;
                        }
                        xs++;
                    } else {
                        if (xs > 3 && !random.FlipCoin(2)) {
                            for (int k = xc; k < i; k++) {
                                int rv = random.GenerateRnd(2);
                                SetMega(k, j + 1, rv);
                            }
                        }
                        xs = 0;
                    }
                }
            }
            for (int i = 0; i < MegaWidth - 1; i++) {
                int ys = 0;
                for (int j = 0; j < 37; j++) {
                    if (GetMega(i, j) == 0 && GetMega(i + 1, j) == 1) {
                        if (ys == 0) {
                            yc = j;
                        }
                        ys++;
                    } else {
                        if (ys > 3 && !random.FlipCoin(2)) {
                            for (int k = yc; k < j; k++) {
                                int rv = random.GenerateRnd(2);
                                SetMega(i, k, rv);
                            }
                        }
                        ys = 0;
                    }
                }
            }
            for (int i = 0; i < MegaWidth - 1; i++) {
                int ys = 0;
                for (int j = 0; j < 37; j++) {
                    if (GetMega(i, j) == 1 && GetMega(i + 1, j) == 0) {
                        if (ys == 0) {
                            yc = j;
                        }
                        ys++;
                    } else {
                        if (ys > 3 && !random.FlipCoin(2)) {
                            for (int k = yc; k < j; k++) {
                                int rv = random.GenerateRnd(2);
                                SetMega(i + 1, k, rv);
                            }
                        }
                        ys = 0;
                    }
                }
            }
        }

        /** level_l3.cpp: Edges. */
        private void Edges()
        {
            for (int j = 0; j < MegaHeight; j++) {
                SetMega(MegaWidth - 1, j, 0);
            }
            for (int i = 0; i < MegaWidth; i++) { // NOLINT(modernize-loop-convert)
                SetMega(i, MegaHeight - 1, 0);
            }
        }

        /** level_l3.cpp: GetFloorArea. */
        private int GetFloorArea()
        {
            int gfa = 0;

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) { // NOLINT(modernize-loop-convert)
                    gfa += GetMega(i, j);
                }
            }

            return gfa;
        }

        /** level_l3.cpp: MakeMegas. */
        private void MakeMegas()
        {
            for (int j = 0; j < MegaHeight - 1; j++) {
                for (int i = 0; i < MegaWidth - 1; i++) {
                    int v = GetMega(i + 1, j + 1) + (2 * GetMega(i, j + 1)) + (4 * GetMega(i + 1, j)) + (8 * GetMega(i, j));
                    if (v == 6) {
                        v = (random.RandomIntLessThan(2) == 0 ? 12 : 5);
                    }
                    if (v == 9) {
                        v = (random.RandomIntLessThan(2) == 0 ? 13 : 14);
                    }
                    SetMega(i, j, L3ConvTbl[v]);
                }
                SetMega(MegaWidth - 1, j, 8);
            }
            for (int i = 0; i < MegaWidth; i++) { // NOLINT(modernize-loop-convert)
                SetMega(i, MegaHeight - 1, 8);
            }
        }

        /** level_l3.cpp: Warp. */
        private void Warp()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 125 && GetMega(i + 1, j) == 125 && GetMega(i, j + 1) == 125 && GetMega(i + 1, j + 1) == 125) {
                        SetMega(i, j, 156);
                        SetMega(i + 1, j, 155);
                        SetMega(i, j + 1, 153);
                        SetMega(i + 1, j + 1, 154);
                        return;
                    }
                    if (GetMega(i, j) == 5 && GetMega(i + 1, j + 1) == 7) {
                        SetMega(i, j, 7);
                    }
                }
            }
        }

        /** level_l3.cpp: HallOfHeroes. */
        private void HallOfHeroes()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 5 && GetMega(i + 1, j + 1) == 7) {
                        SetMega(i, j, 7);
                    }
                }
            }
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 5 && GetMega(i + 1, j + 1) == 12 && GetMega(i + 1, j) == 7) {
                        SetMega(i, j, 7);
                        SetMega(i, j + 1, 7);
                        SetMega(i + 1, j + 1, 7);
                    }
                    if (GetMega(i, j) == 5 && GetMega(i + 1, j + 1) == 12 && GetMega(i, j + 1) == 7) {
                        SetMega(i, j, 7);
                        SetMega(i + 1, j, 7);
                        SetMega(i + 1, j + 1, 7);
                    }
                }
            }
        }

        /** level_l3.cpp: LockRectangle. */
        private void LockRectangle(int x, int y)
        {
            if (!GetMask(x, y)) {
                return;
            }

            SetMask(x, y, false);
            lockoutcnt++;
            LockRectangle(x, y - 1);
            LockRectangle(x, y + 1);
            LockRectangle(x - 1, y);
            LockRectangle(x + 1, y);
        }

        /** level_l3.cpp: Lockout. */
        private bool Lockout()
        {
            Array.Clear(dungeonMask);

            int fx = 0;
            int fy = 0;

            int t = 0;
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) != 0) {
                        SetMask(i, j, true);
                        fx = i;
                        fy = j;
                        t++;
                    }
                }
            }

            lockoutcnt = 0;
            LockRectangle(fx, fy);

            return t == lockoutcnt;
        }
    }
}
