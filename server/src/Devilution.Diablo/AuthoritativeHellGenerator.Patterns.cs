namespace Devilution.Diablo;

public static partial class AuthoritativeHellGenerator
{
    private sealed partial class GenerationState
    {
        /** level_l4.cpp FixTilesPatterns. */
        private void FixTilesPatterns()
        {
            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 6)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 13);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 14);
                }
            }

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 6)
                        SetMega(i + 1, j, 2);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 9 && GetMega(i + 1, j) == 6)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 13);
                    if (GetMega(i, j) == 6 && GetMega(i + 1, j) == 14)
                        SetMega(i + 1, j, 15);
                    if (GetMega(i, j) == 6 && GetMega(i, j + 1) == 13)
                        SetMega(i, j + 1, 16);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 6 && GetMega(i, j - 1) == 1)
                        SetMega(i, j - 1, 1);
                }
            }

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 27);
                    if (GetMega(i, j) == 27 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 27);
                    if (GetMega(i, j) == 27 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 27)
                        SetMega(i + 1, j, 26);
                    if (GetMega(i, j) == 27 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 15)
                        SetMega(i + 1, j, 14);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 15)
                        SetMega(i + 1, j, 14);
                    if (GetMega(i, j) == 22 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 27 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 6 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) != 0) /* check */
                        SetMega(i + 1, j, 22);
                    if (GetMega(i, j) == 22 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 1 && GetMega(i + 1, j - 1) == 1)
                        SetMega(i + 1, j, 13);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 30 && GetMega(i, j + 1) == 6)
                        SetMega(i + 1, j, 28);
                    if (GetMega(i, j) == 16 && GetMega(i + 1, j) == 6 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 27);
                    if (GetMega(i, j) == 16 && GetMega(i, j + 1) == 30 && GetMega(i + 1, j + 1) == 30)
                        SetMega(i, j + 1, 27);
                    if (GetMega(i, j) == 6 && GetMega(i + 1, j) == 30 && GetMega(i + 1, j - 1) == 6)
                        SetMega(i + 1, j, 21);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) == 9)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 9 && GetMega(i + 1, j) == 15)
                        SetMega(i + 1, j, 14);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) == 2)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 18)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 9 && GetMega(i + 1, j) == 15)
                        SetMega(i + 1, j, 14);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 19 && GetMega(i + 1, j - 1) == 30)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 24 && GetMega(i, j - 1) == 30 && GetMega(i, j - 2) == 6)
                        SetMega(i, j - 1, 21);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 28);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 28);
                    if (GetMega(i, j) == 28 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 28 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 19 && GetMega(i + 2, j) == 2 && GetMega(i + 1, j - 1) == 18 && GetMega(i + 1, j + 1) == 1)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 19 && GetMega(i + 2, j) == 2 && GetMega(i + 1, j - 1) == 22 && GetMega(i + 1, j + 1) == 1)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 19 && GetMega(i + 2, j) == 2 && GetMega(i + 1, j - 1) == 18 && GetMega(i + 1, j + 1) == 13)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 21 && GetMega(i + 2, j) == 2 && GetMega(i + 1, j - 1) == 18 && GetMega(i + 1, j + 1) == 1)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j + 1) == 1 && GetMega(i + 1, j - 1) == 22 && GetMega(i + 2, j) == 3)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 28 && GetMega(i + 2, j) == 30 && GetMega(i + 1, j - 1) == 6)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 28 && GetMega(i + 2, j) == 1)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) == 30)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 28 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j - 1) == 21)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) == 30)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 18)
                        SetMega(i + 1, j, 25);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 9 && GetMega(i + 2, j) == 2)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 10)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 15 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 22 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 18 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 24 && GetMega(i - 1, j) == 30)
                        SetMega(i - 1, j, 19);
                    if (GetMega(i, j) == 21 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 21 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 22 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 21 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 16 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 22 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 18 && GetMega(i + 2, j) == 30)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 9 && GetMega(i + 1, j + 1) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 27 && GetMega(i + 1, j + 1) == 2)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 23 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 23 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 25 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 22 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 23 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 11 && GetMega(i + 1, j) == 15)
                        SetMega(i + 1, j, 14);
                    if (GetMega(i, j) == 23 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 27)
                        SetMega(i + 1, j, 26);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 18)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 26 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 29 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 29 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 1 && GetMega(i, j - 1) == 15)
                        SetMega(i, j - 1, 10);
                    if (GetMega(i, j) == 18 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 23 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 18 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 30 && GetMega(i + 1, j + 1) == 30)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 28 && GetMega(i + 1, j - 1) == 6)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 23 && GetMega(i + 1, j) == 18 && GetMega(i, j - 1) == 6)
                        SetMega(i + 1, j, 24);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 23 && GetMega(i + 2, j) == 30)
                        SetMega(i + 1, j, 28);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 28 && GetMega(i + 2, j) == 30 && GetMega(i + 1, j - 1) == 6)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 23 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 29 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 29 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 26 && GetMega(i + 1, j) == 30)
                        SetMega(i + 1, j, 19);
                    if (GetMega(i, j) == 16 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 25 && GetMega(i, j + 1) == 30)
                        SetMega(i, j + 1, 18);
                    if (GetMega(i, j) == 18 && GetMega(i, j + 1) == 2)
                        SetMega(i, j + 1, 15);
                    if (GetMega(i, j) == 11 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 13);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 13 && GetMega(i + 1, j - 1) == 6)
                        SetMega(i + 1, j, 16);
                }
            }

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 21 && GetMega(i, j + 1) == 24 && GetMega(i, j + 2) == 1)
                        SetMega(i, j + 1, 17);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j + 1) == 9 && GetMega(i + 1, j - 1) == 1 && GetMega(i + 2, j) == 16)
                        SetMega(i + 1, j, 29);
                    if (GetMega(i, j) == 2 && GetMega(i - 1, j) == 6)
                        SetMega(i - 1, j, 8);
                    if (GetMega(i, j) == 1 && GetMega(i, j - 1) == 6)
                        SetMega(i, j - 1, 7);
                    if (GetMega(i, j) == 6 && GetMega(i + 1, j) == 15 && GetMega(i + 1, j + 1) == 4)
                        SetMega(i + 1, j, 10);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 6)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 9 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 10 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 16)
                        SetMega(i, j + 1, 13);
                    if (GetMega(i, j) == 6 && GetMega(i, j + 1) == 13)
                        SetMega(i, j + 1, 16);
                    if (GetMega(i, j) == 25 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 28 && GetMega(i, j - 1) == 6 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 10)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 11 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 10 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 27 && GetMega(i + 1, j) == 9)
                        SetMega(i + 1, j, 11);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 1)
                        SetMega(i + 1, j, 16);
                    if (GetMega(i, j) == 11 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 9 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 14 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 3)
                        SetMega(i + 1, j, 5);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 5 && GetMega(i + 1, j - 1) == 16)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 2 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 9 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 1 && GetMega(i, j - 1) == 8)
                        SetMega(i, j - 1, 9);
                    if (GetMega(i, j) == 28 && GetMega(i + 1, j) == 23 && GetMega(i + 1, j + 1) == 3)
                        SetMega(i + 1, j, 16);
                }
            }

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 10)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 17 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 10 && GetMega(i + 1, j) == 4)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 17 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 29 && GetMega(i, j + 1) == 9)
                        SetMega(i, j + 1, 10);
                    if (GetMega(i, j) == 13 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 9 && GetMega(i, j + 1) == 16)
                        SetMega(i, j + 1, 13);
                    if (GetMega(i, j) == 10 && GetMega(i, j + 1) == 16)
                        SetMega(i, j + 1, 13);
                    if (GetMega(i, j) == 16 && GetMega(i, j + 1) == 3)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 11 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 10 && GetMega(i + 1, j) == 3 && GetMega(i + 1, j - 1) == 16)
                        SetMega(i + 1, j, 12);
                    if (GetMega(i, j) == 16 && GetMega(i, j + 1) == 5)
                        SetMega(i, j + 1, 12);
                    if (GetMega(i, j) == 1 && GetMega(i, j + 1) == 6)
                        SetMega(i, j + 1, 4);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j) == 13 && GetMega(i, j + 1) == 10)
                        SetMega(i + 1, j + 1, 12);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 10)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 22 && GetMega(i, j + 1) == 11)
                        SetMega(i, j + 1, 17);
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 28 && GetMega(i + 2, j) == 16)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 28 && GetMega(i + 1, j) == 23 && GetMega(i + 1, j + 1) == 1 && GetMega(i + 2, j) == 6)
                        SetMega(i + 1, j, 16);
                }
            }

            for (int j = 0; j < MegaHeight; j++) {
                for (int i = 0; i < MegaWidth; i++) {
                    if (GetMega(i, j) == 15 && GetMega(i + 1, j) == 28 && GetMega(i + 2, j) == 16)
                        SetMega(i + 1, j, 23);
                    if (GetMega(i, j) == 21 && GetMega(i + 1, j - 1) == 21 && GetMega(i + 1, j + 1) == 13 && GetMega(i + 2, j) == 2)
                        SetMega(i + 1, j, 17);
                    if (GetMega(i, j) == 19 && GetMega(i + 1, j) == 15 && GetMega(i + 1, j + 1) == 12)
                        SetMega(i + 1, j, 17);
                }
            }
        }

        /** level_l4.cpp Substitution. */
        private void Substitution()
        {
            for (int y = 0; y < MegaHeight; y++) {
                for (int x = 0; x < MegaWidth; x++) {
                    if (random.FlipCoin(3)) {
                        var c = L4BTYPES[GetMega(x, y)];
                        if (c != 0 && !IsProtected(x, y)) {
                            int rv = random.GenerateRnd(16);
                            int i = -1;
                            while (rv >= 0) {
                                i++;
                                if (i == L4BTYPES.Length) {
                                    i = 0;
                                }
                                if (c == L4BTYPES[i]) {
                                    rv--;
                                }
                            }

                            SetMega(x, y, i);
                        }
                    }
                }
            }
            for (int y = 0; y < MegaHeight; y++) {
                for (int x = 0; x < MegaWidth; x++) {
                    if (random.FlipCoin(10)) {
                        var c = GetMega(x, y);
                        if (L4BTYPES[c] == 6 && !IsProtected(x, y)) {
                            SetMega(x, y, 95 + random.GenerateRnd(3));
                        }
                    }
                }
            }
        }
    }
}
