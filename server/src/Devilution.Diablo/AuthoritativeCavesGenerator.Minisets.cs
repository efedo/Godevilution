namespace Devilution.Diablo;

/** Compiled-in level_l3.cpp search/replacement tables, not archive-derived data. */
public static partial class AuthoritativeCavesGenerator
{
    private static readonly byte[] L3ConvTbl = [8, 11, 3, 10, 1, 9, 12, 12, 6, 13, 4, 13, 2, 14, 5, 7];
    private static readonly MiniSet L3UP = new(3, 3,
        [
            8, 8, 0,
            10, 10, 0,
            7, 7, 0,
        ],
        [
            51, 50, 0,
            48, 49, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3DOWN = new(3, 3,
        [
            8, 9, 7,
            8, 9, 7,
            0, 0, 0,
        ],
        [
            0, 47, 0,
            0, 46, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3HOLDWARP = new(3, 3,
        [
            8, 8, 0,
            10, 10, 0,
            7, 7, 0,
        ],
        [
            125, 125, 0,
            125, 125, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE1 = new(4, 4,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            0, 0, 0, 0,
            0, 57, 58, 0,
            0, 56, 55, 0,
            0, 0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE2 = new(4, 4,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            0, 0, 0, 0,
            0, 61, 62, 0,
            0, 60, 59, 0,
            0, 0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE3 = new(4, 4,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            0, 0, 0, 0,
            0, 65, 66, 0,
            0, 64, 63, 0,
            0, 0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE6 = new(5, 4,
        [
            7, 7, 7, 7, 7,
            7, 7, 7, 0, 7,
            7, 7, 7, 0, 7,
            7, 7, 7, 7, 7,
        ],
        [
            0, 0, 0, 0, 0,
            0, 77, 78, 0, 0,
            0, 76, 74, 75, 0,
            0, 0, 0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE7 = new(4, 5,
        [
            7, 7, 7, 7,
            7, 7, 0, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            0, 0, 0, 0,
            0, 83, 0, 0,
            0, 82, 80, 0,
            0, 81, 79, 0,
            0, 0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE8 = new(3, 3,
        [
            7, 7, 7,
            7, 7, 7,
            7, 7, 7,
        ],
        [
            0, 0, 0,
            0, 52, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE9 = new(3, 3,
        [
            7, 7, 7,
            7, 7, 7,
            7, 7, 7,
        ],
        [
            0, 0, 0,
            0, 53, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE10 = new(3, 3,
        [
            7, 7, 7,
            7, 7, 7,
            7, 7, 7,
        ],
        [
            0, 0, 0,
            0, 54, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE11 = new(3, 3,
        [
            7, 7, 7,
            7, 7, 7,
            7, 7, 7,
        ],
        [
            0, 0, 0,
            0, 67, 0,
            0, 0, 0,
        ]);
    private static readonly MiniSet L3TITE12 = new(2, 1,
        [
            9, 7,
        ],
        [
            68, 0,
        ]);
    private static readonly MiniSet L3TITE13 = new(1, 2,
        [
            10,
            7,
        ],
        [
            69,
            0,
        ]);
    private static readonly MiniSet L3CREV1 = new(2, 1,
        [
            8, 7,
        ],
        [
            84, 85,
        ]);
    private static readonly MiniSet L3CREV2 = new(2, 1,
        [
            8, 11,
        ],
        [
            86, 87,
        ]);
    private static readonly MiniSet L3CREV3 = new(1, 2,
        [
            8,
            10,
        ],
        [
            89,
            88,
        ]);
    private static readonly MiniSet L3CREV4 = new(2, 1,
        [
            8, 7,
        ],
        [
            90, 91,
        ]);
    private static readonly MiniSet L3CREV5 = new(1, 2,
        [
            8,
            11,
        ],
        [
            92,
            93,
        ]);
    private static readonly MiniSet L3CREV6 = new(1, 2,
        [
            8,
            10,
        ],
        [
            95,
            94,
        ]);
    private static readonly MiniSet L3CREV7 = new(2, 1,
        [
            8, 7,
        ],
        [
            96, 101,
        ]);
    private static readonly MiniSet L3CREV8 = new(1, 2,
        [
            2,
            8,
        ],
        [
            102,
            97,
        ]);
    private static readonly MiniSet L3CREV9 = new(2, 1,
        [
            3, 8,
        ],
        [
            103, 98,
        ]);
    private static readonly MiniSet L3CREV10 = new(2, 1,
        [
            4, 8,
        ],
        [
            104, 99,
        ]);
    private static readonly MiniSet L3CREV11 = new(1, 2,
        [
            6,
            8,
        ],
        [
            105,
            100,
        ]);
    private static readonly MiniSet L3ISLE1 = new(2, 3,
        [
            5, 14,
            4, 9,
            13, 12,
        ],
        [
            7, 7,
            7, 7,
            7, 7,
        ]);
    private static readonly MiniSet L3ISLE2 = new(3, 2,
        [
            5, 2, 14,
            13, 10, 12,
        ],
        [
            7, 7, 7,
            7, 7, 7,
        ]);
    private static readonly MiniSet L3ISLE3 = new(2, 3,
        [
            5, 14,
            4, 9,
            13, 12,
        ],
        [
            29, 30,
            25, 28,
            31, 32,
        ]);
    private static readonly MiniSet L3ISLE4 = new(3, 2,
        [
            5, 2, 14,
            13, 10, 12,
        ],
        [
            29, 26, 30,
            31, 27, 32,
        ]);
    private static readonly MiniSet L3ISLE5 = new(2, 2,
        [
            5, 14,
            13, 12,
        ],
        [
            7, 7,
            7, 7,
        ]);
    private static readonly MiniSet HivePattern39 = new(4, 4,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            7, 7, 7, 7,
            7, 107, 115, 7,
            7, 131, 123, 7,
            7, 7, 7, 7,
        ]);
    private static readonly MiniSet HivePattern40 = new(4, 4,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            7, 7, 7, 7,
            7, 7, 108, 7,
            7, 109, 112, 7,
            7, 7, 7, 7,
        ]);
    private static readonly MiniSet HivePattern41 = new(4, 5,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            7, 7, 7, 7,
            7, 107, 115, 7,
            7, 119, 122, 7,
            7, 131, 123, 7,
            7, 7, 7, 7,
        ]);
    private static readonly MiniSet HivePattern42 = new(4, 5,
        [
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
            7, 7, 7, 7,
        ],
        [
            7, 7, 7, 7,
            7, 126, 108, 7,
            7, 7, 117, 7,
            7, 109, 112, 7,
            7, 7, 7, 7,
        ]);
}
