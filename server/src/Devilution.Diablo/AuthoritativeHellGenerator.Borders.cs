namespace Devilution.Diablo;

public static partial class AuthoritativeHellGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l4.cpp PrepareInnerBorders. */
        private void PrepareInnerBorders()
        {
            for (int y = (MegaHeight / 2) - 1; y >= 0; y--) {
                for (int x = (MegaWidth / 2) - 1; x >= 0; x--) {
                    if (!GetMask(x, y)) {
                        hallok[y] = false;
                    } else {
                        var hasSouthWestRoom = y + 1 < MegaHeight / 2 && GetMask(x, y + 1);
                        var hasSouthRoom = x + 1 < MegaWidth / 2 && y + 1 < MegaHeight / 2 && GetMask(x + 1, y + 1);
                        hallok[y] = hasSouthWestRoom && !hasSouthRoom;
                        x = 0;
                    }
                }
            }

            int ry = random.GenerateRnd((MegaHeight / 2) - 1) + 1;
            do {
                if (hallok[ry]) {
                    for (int x = (MegaWidth / 2) - 1; x >= 0; x--) {
                        if (GetMask(x, ry)) {
                            x = -1;
                            ry = 0;
                        } else {
                            SetMask(x, ry, true);
                            SetMask(x, ry + 1, true);
                        }
                    }
                } else {
                    ry++;
                    if (ry == MegaHeight / 2) {
                        ry = 1;
                    }
                }
            } while (ry != 0);

            for (int x = (MegaWidth / 2) - 1; x >= 0; x--) {
                for (int y = (MegaHeight / 2) - 1; y >= 0; y--) {
                    if (!GetMask(x, y)) {
                        hallok[x] = false;
                    } else {
                        var hasSouthEastRoom = x + 1 < MegaWidth / 2 && GetMask(x + 1, y);
                        var hasSouthRoom = x + 1 < MegaWidth / 2 && y + 1 < MegaHeight / 2 && GetMask(x + 1, y + 1);
                        hallok[x] = hasSouthEastRoom && !hasSouthRoom;
                        y = 0;
                    }
                }
            }

            int rx = random.GenerateRnd((MegaWidth / 2) - 1) + 1;
            do {
                if (hallok[rx]) {
                    for (int y = (MegaHeight / 2) - 1; y >= 0; y--) {
                        if (GetMask(rx, y)) {
                            y = -1;
                            rx = 0;
                        } else {
                            SetMask(rx, y, true);
                            SetMask(rx + 1, y, true);
                        }
                    }
                } else {
                    rx++;
                    if (rx == MegaWidth / 2) {
                        rx = 1;
                    }
                }
            } while (rx != 0);
        }

        /** level_l4.cpp ProtectQuads. */
        private void ProtectQuads()
        {
            for (int y = 0; y < 14; y++) {
                for (int x = 0; x < 14; x++) {
                    Protect(hold.X + x, hold.Y + y);
                    Protect(MegaWidth - 1 - x - hold.X, hold.Y + y);
                    Protect(hold.X + x, MegaHeight - 1 - y - hold.Y);
                    Protect(MegaWidth - 1 - x - hold.X, MegaHeight - 1 - y - hold.Y);
                }
            }
        }

        /** level_l4.cpp IsDURightWall. */
        private bool IsDURightWall(int d)
        {
            if (d == 25) {
                return true;
            }
            if (d == 28) {
                return true;
            }
            if (d == 23) {
                return true;
            }

            return false;
        }

        /** level_l4.cpp IsDLLeftWall. */
        private bool IsDLLeftWall(int dd)
        {
            if (dd == 27) {
                return true;
            }
            if (dd == 26) {
                return true;
            }
            if (dd == 22) {
                return true;
            }

            return false;
        }

        /** level_l4.cpp FixTransparency. */
        private void FixTransparency()
        {
            int yy = 16;
            for (int j = 0; j < MegaHeight; j++) {
                int xx = 16;
                for (int i = 0; i < MegaWidth; i++) {
                    var transVal = GetTransparency(xx, yy);
                    // BUGFIX: Should check for `j > 0` first.
                    if (IsDURightWall(GetMega(i, j)) && GetMega(i, j - 1) == 18) {
                        SetTransparency(xx + 1, yy, transVal);
                        SetTransparency(xx + 1, yy + 1, transVal);
                    }
                    // BUGFIX: Should check for `i + 1 < MegaHeight` first.
                    if (IsDLLeftWall(GetMega(i, j)) && GetMega(i + 1, j) == 19) {
                        SetTransparency(xx, yy + 1, transVal);
                        SetTransparency(xx + 1, yy + 1, transVal);
                    }
                    if (GetMega(i, j) == 18) {
                        SetTransparency(xx + 1, yy, transVal);
                        SetTransparency(xx + 1, yy + 1, transVal);
                    }
                    if (GetMega(i, j) == 19) {
                        SetTransparency(xx, yy + 1, transVal);
                        SetTransparency(xx + 1, yy + 1, transVal);
                    }
                    if (GetMega(i, j) == 24) {
                        SetTransparency(xx + 1, yy, transVal);
                        SetTransparency(xx, yy + 1, transVal);
                        SetTransparency(xx + 1, yy + 1, transVal);
                    }
                    if (GetMega(i, j) == 57) {
                        var lowerTransVal = GetTransparency(xx, yy + 1);
                        SetTransparency(xx - 1, yy, lowerTransVal);
                        SetTransparency(xx, yy, lowerTransVal);
                    }
                    if (GetMega(i, j) == 53) {
                        var rightTransVal = GetTransparency(xx + 1, yy);
                        SetTransparency(xx, yy - 1, rightTransVal);
                        SetTransparency(xx, yy, rightTransVal);
                    }
                    xx += 2;
                }
                yy += 2;
            }
        }

        /** level_l4.cpp FixCornerTiles. */
        private void FixCornerTiles()
        {
            for (int j = 1; j < MegaHeight - 1; j++) {
                for (int i = 1; i < MegaWidth - 1; i++) {
                    if (GetMega(i, j) >= 18 && GetMega(i, j) <= 30) {
                        if (GetMega(i + 1, j) < 18 || GetMega(i, j + 1) < 18) {
                            SetMega(i, j, GetMega(i, j) + (98));
                        }
                    }
                }
            }
        }

        /** level_l4.cpp CloseOuterBorders. */
        private void CloseOuterBorders()
        {
            for (int x = 0; x < MegaWidth / 2; x++) { // NOLINT(modernize-loop-convert)
                SetMask(x, 0, false);
            }
            for (int y = 0; y < MegaHeight / 2; y++) {
                SetMask(0, y, false);
            }
        }

        /** level_l4.cpp GeneralFix. */
        private void GeneralFix()
        {
            for (int j = 0; j < MegaHeight - 1; j++) {
                for (int i = 0; i < MegaWidth - 1; i++) {
                    if ((GetMega(i, j) == 24 || GetMega(i, j) == 122) && GetMega(i + 1, j) == 2 && GetMega(i, j + 1) == 5) {
                        SetMega(i, j, 17);
                    }
                }
            }
        }
    }
}
