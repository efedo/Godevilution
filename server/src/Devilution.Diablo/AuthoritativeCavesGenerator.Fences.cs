namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l3.cpp: FenceVerticalUp. */
        private bool FenceVerticalUp(int i, int y)
        {
            if ((GetMega(i + 1, y) > 152 || GetMega(i + 1, y) < 130)
                && (GetMega(i - 1, y) > 152 || GetMega(i - 1, y) < 130)) {
                if ((GetMega(i, y) is 7 or 10 or 126 or 129 or 134 or 136)) {
                    return true;
                }
            }

            return false;
        }

        /** level_l3.cpp: FenceVerticalDown. */
        private bool FenceVerticalDown(int i, int y)
        {
            if ((GetMega(i + 1, y) > 152 || GetMega(i + 1, y) < 130)
                && (GetMega(i - 1, y) > 152 || GetMega(i - 1, y) < 130)) {
                if ((GetMega(i, y) is 2 or 7 or 134 or 136)) {
                    return true;
                }
            }

            return false;
        }

        /** level_l3.cpp: FenceHorizontalLeft. */
        private bool FenceHorizontalLeft(int x, int j)
        {
            if ((GetMega(x, j + 1) > 152 || GetMega(x, j + 1) < 130)
                && (GetMega(x, j - 1) > 152 || GetMega(x, j - 1) < 130)) {
                if ((GetMega(x, j) is 7 or 9 or 121 or 124 or 135 or 137)) {
                    return true;
                }
            }

            return false;
        }

        /** level_l3.cpp: FenceHorizontalRight. */
        private bool FenceHorizontalRight(int x, int j)
        {
            if ((GetMega(x, j + 1) > 152 || GetMega(x, j + 1) < 130)
                && (GetMega(x, j - 1) > 152 || GetMega(x, j - 1) < 130)) {
                if ((GetMega(x, j) is 4 or 7 or 135 or 137)) {
                    return true;
                }
            }

            return false;
        }

        /** level_l3.cpp: AddFenceDoors. */
        private void AddFenceDoors()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 7) {
                        if (GetMega(i - 1, j) <= 152 && GetMega(i - 1, j) >= 130
                            && GetMega(i + 1, j) <= 152 && GetMega(i + 1, j) >= 130) {
                            SetMega(i, j, 146);
                            continue;
                        }
                    }
                    if (GetMega(i, j) == 7) {
                        if (GetMega(i, j - 1) <= 152 && GetMega(i, j - 1) >= 130
                            && GetMega(i, j + 1) <= 152 && GetMega(i, j + 1) >= 130) {
                            SetMega(i, j, 147);
                            continue;
                        }
                    }
                }
            }
        }

        /** level_l3.cpp: FenceDoorFix. */
        private void FenceDoorFix()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 146) {
                        if (GetMega(i + 1, j) > 152 || GetMega(i + 1, j) < 130
                            || GetMega(i - 1, j) > 152 || GetMega(i - 1, j) < 130) {
                            SetMega(i, j, 7);
                            continue;
                        }
                    }
                    if (GetMega(i, j) == 146) {
                        if ((GetMega(i + 1, j) is not (130 or 132 or 133 or 134 or 136 or 138 or 140)) && (GetMega(i - 1, j) is not (130 or 132 or 133 or 134 or 136 or 138 or 140))) {
                            SetMega(i, j, 7);
                            continue;
                        }
                    }
                    if (GetMega(i, j) == 147) {
                        if (GetMega(i, j + 1) > 152 || GetMega(i, j + 1) < 130
                            || GetMega(i, j - 1) > 152 || GetMega(i, j - 1) < 130) {
                            SetMega(i, j, 7);
                            continue;
                        }
                    }
                    if (GetMega(i, j) == 147) {
                        if ((GetMega(i, j + 1) is not (131 or 132 or 133 or 135 or 137 or 138 or 139)) && (GetMega(i, j - 1) is not (131 or 132 or 133 or 135 or 137 or 138 or 139))) {
                            SetMega(i, j, 7);
                            continue;
                        }
                    }
                }
            }
        }

        /** level_l3.cpp: Fence. */
        private void Fence()
        {
            for (int j = 1; j < MegaHeight - 1; j++) {     // BUGFIX: Change '0' to '1' (fixed)
                for (int i = 1; i < MegaWidth - 1; i++) { // BUGFIX: Change '0' to '1' (fixed)
                    if (GetMega(i, j) == 10 && !random.FlipCoin(2)) {
                        int x = i;
                        while (GetMega(x, j) == 10) {
                            x++;
                        }
                        x--;
                        if (x - i > 0) {
                            SetMega(i, j, 127);
                            for (int xx = i + 1; xx < x; xx++) {
                                SetMega(xx, j, (random.RandomIntLessThan(2) == 0 ? 129 : 126));
                            }
                            SetMega(x, j, 128);
                        }
                    }
                    if (GetMega(i, j) == 9 && !random.FlipCoin(2)) {
                        int y = j;
                        while (GetMega(i, y) == 9) {
                            y++;
                        }
                        y--;
                        if (y - j > 0) {
                            SetMega(i, j, 123);
                            for (int yy = j + 1; yy < y; yy++) {
                                SetMega(i, yy, (random.RandomIntLessThan(2) == 0 ? 124 : 121));
                            }
                            SetMega(i, y, 122);
                        }
                    }
                    if (GetMega(i, j) == 11 && GetMega(i + 1, j) == 10 && GetMega(i, j + 1) == 9 && !random.FlipCoin(2)) {
                        SetMega(i, j, 125);
                        int x = i + 1;
                        while (GetMega(x, j) == 10) {
                            x++;
                        }
                        x--;
                        for (int xx = i + 1; xx < x; xx++) {
                            SetMega(xx, j, (random.RandomIntLessThan(2) == 0 ? 129 : 126));
                        }
                        SetMega(x, j, 128);
                        int y = j + 1;
                        while (GetMega(i, y) == 9) {
                            y++;
                        }
                        y--;
                        for (int yy = j + 1; yy < y; yy++) {
                            SetMega(i, yy, (random.RandomIntLessThan(2) == 0 ? 124 : 121));
                        }
                        SetMega(i, y, 122);
                    }
                }
            }

            for (int j = 1; j < MegaHeight; j++) {     // BUGFIX: Change '0' to '1' (fixed)
                for (int i = 1; i < MegaWidth; i++) { // BUGFIX: Change '0' to '1' (fixed)
                    // note the comma operator is used here to advance the RNG state
                    if (GetMega(i, j) == 7 && AdvanceFenceRandomAndNotNearTheme(i, j)) {
                        if (random.FlipCoin(2)) {
                            int y1 = j;
                            // BUGFIX: Check `y1 >= 0` first (fixed)
                            while (y1 >= 0 && FenceVerticalUp(i, y1)) {
                                y1--;
                            }
                            y1++;
                            int y2 = j;
                            // BUGFIX: Check `y2 < MegaHeight` first (fixed)
                            while (y2 < MegaHeight && FenceVerticalDown(i, y2)) {
                                y2++;
                            }
                            y2--;
                            bool skip = true;
                            if (GetMega(i, y1) == 7) {
                                skip = false;
                            }
                            if (GetMega(i, y2) == 7) {
                                skip = false;
                            }
                            if (y2 - y1 > 1 && skip) {
                                int rp = random.GenerateRnd(y2 - y1 - 1) + y1 + 1;
                                for (int y = y1; y <= y2; y++) {
                                    if (y == rp) {
                                        continue;
                                    }
                                    if (GetMega(i, y) == 7) {
                                        SetMega(i, y, (random.RandomIntLessThan(2) == 0 ? 137 : 135));
                                    }
                                    if (GetMega(i, y) == 10) {
                                        SetMega(i, y, 131);
                                    }
                                    if (GetMega(i, y) == 126) {
                                        SetMega(i, y, 133);
                                    }
                                    if (GetMega(i, y) == 129) {
                                        SetMega(i, y, 133);
                                    }
                                    if (GetMega(i, y) == 2) {
                                        SetMega(i, y, 139);
                                    }
                                    if (GetMega(i, y) == 134) {
                                        SetMega(i, y, 138);
                                    }
                                    if (GetMega(i, y) == 136) {
                                        SetMega(i, y, 138);
                                    }
                                }
                            }
                        } else {
                            int x1 = i;
                            // BUGFIX: Check `x1 >= 0` first (fixed)
                            while (x1 >= 0 && FenceHorizontalLeft(x1, j)) {
                                x1--;
                            }
                            x1++;
                            int x2 = i;
                            // BUGFIX: Check `x2 < MegaWidth` first (fixed)
                            while (x2 < MegaWidth && FenceHorizontalRight(x2, j)) {
                                x2++;
                            }
                            x2--;
                            bool skip = true;
                            if (GetMega(x1, j) == 7) {
                                skip = false;
                            }
                            if (GetMega(x2, j) == 7) {
                                skip = false;
                            }
                            if (x2 - x1 > 1 && skip) {
                                int rp = random.GenerateRnd(x2 - x1 - 1) + x1 + 1;
                                for (int x = x1; x <= x2; x++) {
                                    if (x == rp) {
                                        continue;
                                    }
                                    if (GetMega(x, j) == 7) {
                                        SetMega(x, j, (random.RandomIntLessThan(2) == 0 ? 136 : 134));
                                    }
                                    if (GetMega(x, j) == 9) {
                                        SetMega(x, j, 130);
                                    }
                                    if (GetMega(x, j) == 121) {
                                        SetMega(x, j, 132);
                                    }
                                    if (GetMega(x, j) == 124) {
                                        SetMega(x, j, 132);
                                    }
                                    if (GetMega(x, j) == 4) {
                                        SetMega(x, j, 140);
                                    }
                                    if (GetMega(x, j) == 135) {
                                        SetMega(x, j, 138);
                                    }
                                    if (GetMega(x, j) == 137) {
                                        SetMega(x, j, 138);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            AddFenceDoors();
            FenceDoorFix();
        }
    }
}
