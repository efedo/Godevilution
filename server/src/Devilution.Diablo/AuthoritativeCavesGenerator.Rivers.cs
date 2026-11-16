namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l3.cpp: River. */
        private void River()
        {
            int dir = 0;
            int nodir = 0;
            // Native writes one terminal cell after its 100 walk cells. Reserve that cell explicitly.
            int[,] river = new int[3, 101];
            int riveramt = 0;

            int rivercnt = 0;
            int tries = 0;
            /// BUGFIX: pdir is uninitialized, add code `pdir = -1;`(fixed)
            int pdir = -1;

            while (tries < 200 && rivercnt < 4) {
                bool bail = false;
                while (!bail && tries < 200) {
                    tries++;
                    int rx = 0;
                    int ry = 0;
                    int i = 0;
                    // BUGFIX: Check the y bound before reading the current megatile. (fixed)
                    while ((ry >= MegaHeight || GetMega(rx, ry) < 25 || GetMega(rx, ry) > 28) && i < 100) {
                        rx = random.GenerateRnd(MegaWidth);
                        ry = random.GenerateRnd(MegaHeight);
                        i++;
                        // BUGFIX: Move `ry < MegaHeight` check before dungeon checks (fixed)
                        while (ry < MegaHeight && (GetMega(rx, ry) < 25 || GetMega(rx, ry) > 28)) {
                            rx++;
                            if (rx >= MegaWidth) {
                                rx = 0;
                                ry++;
                            }
                        }
                    }
                    // BUGFIX: Continue if `ry >= MegaHeight` (fixed)
                    if (ry >= MegaHeight)
                        continue;
                    if (i >= 100) {
                        return;
                    }
                    switch (GetMega(rx, ry)) {
                    case 25:
                        dir = 3;
                        nodir = 2;
                        river[2, 0] = 40;
                        break;
                    case 26:
                        dir = 0;
                        nodir = 1;
                        river[2, 0] = 38;
                        break;
                    case 27:
                        dir = 1;
                        nodir = 0;
                        river[2, 0] = 41;
                        break;
                    case 28:
                        dir = 2;
                        nodir = 3;
                        river[2, 0] = 39;
                        break;
                    }
                    river[0, 0] = rx;
                    river[1, 0] = ry;
                    riveramt = 1;
                    int nodir2 = 4;
                    int dircheck = 0;
                    while (dircheck < 4 && riveramt < 100) {
                        int px = rx;
                        int py = ry;
                        if (dircheck == 0) {
                            dir = random.GenerateRnd(4);
                        } else {
                            dir = (dir + 1) & 3;
                        }
                        dircheck++;
                        while (dir == nodir || dir == nodir2) {
                            dir = (dir + 1) & 3;
                            dircheck++;
                        }
                        if (dir == 0 && ry > 0) {
                            ry--;
                        }
                        if (dir == 1 && ry < MegaHeight) {
                            ry++;
                        }
                        if (dir == 2 && rx < MegaWidth) {
                            rx++;
                        }
                        if (dir == 3 && rx > 0) {
                            rx--;
                        }
                        if (GetMega(rx, ry) == 7) {
                            dircheck = 0;
                            if (dir < 2) {
                                river[2, riveramt] = (random.RandomIntLessThan(2) == 0 ? 17 : 18);
                            }
                            if (dir > 1) {
                                river[2, riveramt] = (random.RandomIntLessThan(2) == 0 ? 15 : 16);
                            }
                            river[0, riveramt] = rx;
                            river[1, riveramt] = ry;
                            riveramt++;
                            if ((dir == 0 && pdir == 2) || (dir == 3 && pdir == 1)) {
                                if (riveramt > 2) {
                                    river[2, riveramt - 2] = 22;
                                }
                                if (dir == 0) {
                                    nodir2 = 1;
                                } else {
                                    nodir2 = 2;
                                }
                            }
                            if ((dir == 0 && pdir == 3) || (dir == 2 && pdir == 1)) {
                                if (riveramt > 2) {
                                    river[2, riveramt - 2] = 21;
                                }
                                if (dir == 0) {
                                    nodir2 = 1;
                                } else {
                                    nodir2 = 3;
                                }
                            }
                            if ((dir == 1 && pdir == 2) || (dir == 3 && pdir == 0)) {
                                if (riveramt > 2) {
                                    river[2, riveramt - 2] = 20;
                                }
                                if (dir == 1) {
                                    nodir2 = 0;
                                } else {
                                    nodir2 = 2;
                                }
                            }
                            if ((dir == 1 && pdir == 3) || (dir == 2 && pdir == 0)) {
                                if (riveramt > 2) {
                                    river[2, riveramt - 2] = 19;
                                }
                                if (dir == 1) {
                                    nodir2 = 0;
                                } else {
                                    nodir2 = 3;
                                }
                            }
                            pdir = dir;
                        } else {
                            rx = px;
                            ry = py;
                        }
                    }
                    // BUGFIX: Check `ry >= 2` (fixed)
                    if (dir == 0 && ry >= 2 && GetMega(rx, ry - 1) == 10 && GetMega(rx, ry - 2) == 8) {
                        river[0, riveramt] = rx;
                        river[1, riveramt] = ry - 1;
                        river[2, riveramt] = 24;
                        if (pdir == 2) {
                            river[2, riveramt - 1] = 22;
                        }
                        if (pdir == 3) {
                            river[2, riveramt - 1] = 21;
                        }
                        bail = true;
                    }
                    // BUGFIX: Check `ry + 2 < MegaHeight` (fixed)
                    if (dir == 1 && ry + 2 < MegaHeight && GetMega(rx, ry + 1) == 2 && GetMega(rx, ry + 2) == 8) {
                        river[0, riveramt] = rx;
                        river[1, riveramt] = ry + 1;
                        river[2, riveramt] = 42;
                        if (pdir == 2) {
                            river[2, riveramt - 1] = 20;
                        }
                        if (pdir == 3) {
                            river[2, riveramt - 1] = 19;
                        }
                        bail = true;
                    }
                    // BUGFIX: Check `rx + 2 < MegaWidth` (fixed)
                    if (dir == 2 && rx + 2 < MegaWidth && GetMega(rx + 1, ry) == 4 && GetMega(rx + 2, ry) == 8) {
                        river[0, riveramt] = rx + 1;
                        river[1, riveramt] = ry;
                        river[2, riveramt] = 43;
                        if (pdir == 0) {
                            river[2, riveramt - 1] = 19;
                        }
                        if (pdir == 1) {
                            river[2, riveramt - 1] = 21;
                        }
                        bail = true;
                    }
                    // BUGFIX: Check `rx >= 2` (fixed)
                    if (dir == 3 && rx >= 2 && GetMega(rx - 1, ry) == 9 && GetMega(rx - 2, ry) == 8) {
                        river[0, riveramt] = rx - 1;
                        river[1, riveramt] = ry;
                        river[2, riveramt] = 23;
                        if (pdir == 0) {
                            river[2, riveramt - 1] = 20;
                        }
                        if (pdir == 1) {
                            river[2, riveramt - 1] = 22;
                        }
                        bail = true;
                    }
                }
                if (bail && riveramt < 7) {
                    bail = false;
                }
                if (bail) {
                    int found = 0;
                    int lpcnt = 0;
                    int bridge = 0;
                    while (found == 0 && lpcnt < 30) {
                        lpcnt++;
                        bridge = random.GenerateRnd(riveramt);
                        if ((river[2, bridge] == 15 || river[2, bridge] == 16)
                            && GetMega(river[0, bridge], river[1, bridge] - 1) == 7
                            && GetMega(river[0, bridge], river[1, bridge] + 1) == 7) {
                            found = 1;
                        }
                        if ((river[2, bridge] == 17 || river[2, bridge] == 18)
                            && GetMega(river[0, bridge] - 1, river[1, bridge]) == 7
                            && GetMega(river[0, bridge] + 1, river[1, bridge]) == 7) {
                            found = 2;
                        }
                        for (int i = 0; i < riveramt && found != 0; i++) {
                            if (found == 1
                                && (river[1, bridge] - 1 == river[1, i] || river[1, bridge] + 1 == river[1, i])
                                && river[0, bridge] == river[0, i]) {
                                found = 0;
                            }
                            if (found == 2
                                && (river[0, bridge] - 1 == river[0, i] || river[0, bridge] + 1 == river[0, i])
                                && river[1, bridge] == river[1, i]) {
                                found = 0;
                            }
                        }
                    }
                    if (found != 0) {
                        if (found == 1) {
                            river[2, bridge] = 44;
                        } else {
                            river[2, bridge] = 45;
                        }
                        rivercnt++;
                        for (bridge = 0; bridge <= riveramt; bridge++) {
                            SetMega(river[0, bridge], river[1, bridge], river[2, bridge]);
                        }
                    } else {
                        bail = false;
                    }
                }
            }
        }
    }
}
