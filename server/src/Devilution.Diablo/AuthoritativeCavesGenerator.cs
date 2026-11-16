namespace Devilution.Diablo;

/**
 * Quest-disabled Original Diablo L3 generation, following level_l3.cpp. Native minisets are compiled constants;
 * generation opens no archive and needs no TIL/SOL. Pass3 expands the result separately with setup-owned TIL data.
 * Anvil is always unavailable through Generate: none of its three quest branches consumes RNG or reserves tiles.
 */
public static partial class AuthoritativeCavesGenerator
{
    private const int MegaWidth = 40, MegaHeight = 40, FineWidth = 112, FineHeight = 112, FineOffset = 16;
    private readonly record struct NativePoint(int X, int Y);
    private readonly record struct NativeSize(int Width, int Height);
    private readonly record struct NativeRect(int X, int Y, int Width, int Height)
    {
        public bool Contains(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    }
    private sealed record MiniSet(int Width, int Height, byte[] Search, byte[] Replace);

    public static AuthoritativeCavesGenerationResult Generate(int depth, uint dungeonSeed, AuthoritativeCavesEntry entry,
        uint? retainedLevelSeed = null,
        AuthoritativeCavesGenerationPolicy policy = AuthoritativeCavesGenerationPolicy.QuestDisabledOriginalDiabloStairs)
    {
        ValidateInputs(depth, entry, policy);
        return new GenerationState(depth, dungeonSeed, entry, retainedLevelSeed, null).Run();
    }

    /** The existing native 10-879635115 fixture enables Anvil. This internal comparison entry is never a runtime quest policy. */
    internal static AuthoritativeCavesGenerationResult GenerateAnvilFixture(uint dungeonSeed, AuthoritativeCavesEntry entry,
        ReadOnlySpan<ushort> anvilDun)
    {
        ValidateInputs(10, entry, AuthoritativeCavesGenerationPolicy.QuestDisabledOriginalDiabloStairs);
        if (anvilDun.Length < 83 || anvilDun[0] != 9 || anvilDun[1] != 9 || anvilDun.Slice(2, 81).ContainsAnyExceptInRange((ushort)0, (ushort)AuthoritativeCavesGenerationResult.NativeMegaTileCount))
            throw new InvalidDataException("The native Anvil fixture requires its bounded 9x9 coarse DUN layer.");
        return new GenerationState(10, dungeonSeed, entry, null, anvilDun.Slice(2, 81).ToArray()).Run();
    }

    private static void ValidateInputs(int depth, AuthoritativeCavesEntry entry, AuthoritativeCavesGenerationPolicy policy)
    {
        if (depth is < 9 or > 12) throw new ArgumentOutOfRangeException(nameof(depth), "Caves depth must be between 9 and 12.");
        if (!Enum.IsDefined(entry) || entry == AuthoritativeCavesEntry.TownWarpDown && depth != 9)
            throw new ArgumentOutOfRangeException(nameof(entry), "Town warp entry is only available on Caves level 9.");
        if (policy != AuthoritativeCavesGenerationPolicy.QuestDisabledOriginalDiabloStairs)
            throw new ArgumentOutOfRangeException(nameof(policy));
    }

    private sealed partial class GenerationState
    {
        private readonly int depth;
        private readonly uint inputSeed;
        private readonly uint? retainedLevelSeed;
        private readonly AuthoritativeCavesEntry entry;
        private readonly AuthoritativeLegacyRandom random;
        private readonly ushort[]? anvilData;
        private readonly byte[] megaTiles = new byte[MegaWidth * MegaHeight];
        private readonly bool[] protectedTiles = new bool[MegaWidth * MegaHeight];
        private readonly bool[] dungeonMask = new bool[MegaWidth * MegaHeight];
        private readonly byte[] transparency = new byte[FineWidth * FineHeight];
        private readonly byte[] nativeTileFlags = new byte[FineWidth * FineHeight];
        private readonly List<AuthoritativeCavesThemeRoom> themes = [];
        private int lockoutcnt;
        private int nextTransparencyValue = 1;
        private NativeRect setPiece;
        private NativePoint stairsUp, stairsDown, viewPosition;
        private NativePoint? townWarpStairs;
        private uint attemptSeed;

        internal GenerationState(int depth, uint inputSeed, AuthoritativeCavesEntry entry, uint? retainedLevelSeed, ushort[]? anvilData)
        {
            this.depth = depth; this.inputSeed = inputSeed; this.entry = entry; this.retainedLevelSeed = retainedLevelSeed;
            this.anvilData = anvilData; random = new(retainedLevelSeed ?? inputSeed);
        }

        /** CreateL3Dungeon / GenerateLevel, restricted to the original Caves branch; no Nest/Hellfire generation policy. */
        internal AuthoritativeCavesGenerationResult Run()
        {
            while (true) {
                attemptSeed = random.State;
                InitDungeonFlags();
                var x1 = random.GenerateRnd(20) + 10;
                var y1 = random.GenerateRnd(20) + 10;
                var x2 = x1 + 2;
                var y2 = y1 + 2;
                FillRoom(x1, y1, x2, y2);
                CreateBlock(new(x1, y1), 2, 0);
                CreateBlock(new(x2, y1), 2, 1);
                CreateBlock(new(x1, y2), 2, 2);
                CreateBlock(new(x1, y1), 2, 3);
                if (anvilData is not null) {
                    x1 = random.GenerateRnd(10) + 10;
                    y1 = random.GenerateRnd(10) + 10;
                    x2 = x1 + 12;
                    y2 = y1 + 12;
                    FloorArea(x1, y1, x2, y2);
                }
                FillDiagonals();
                FillSingles();
                FillStraights();
                FillDiagonals();
                Edges();
                if (GetFloorArea() < 600 || !Lockout()) continue;
                MakeMegas();
                if (!PlaceCaveStairs()) continue;
                if (anvilData is not null && !PlaceAnvil()) continue;
                // PlacePool selects lava for Caves. PlaceSlimePool below is the native Nest-only helper.
                if (PlaceLavaPool()) break;
            }
            PoolFix();
            Warp();
            PlaceMiniSetRandom(L3ISLE1, 70);
            PlaceMiniSetRandom(L3ISLE2, 70);
            PlaceMiniSetRandom(L3ISLE3, 30);
            PlaceMiniSetRandom(L3ISLE4, 30);
            PlaceMiniSetRandom(L3ISLE1, 100);
            PlaceMiniSetRandom(L3ISLE2, 100);
            PlaceMiniSetRandom(L3ISLE5, 90);
            HallOfHeroes();
            River();
            if (anvilData is not null) {
                SetMega(setPiece.X + 7, setPiece.Y + 5, 7);
                SetMega(setPiece.X + 8, setPiece.Y + 5, 7);
                SetMega(setPiece.X + 9, setPiece.Y + 5, 7);
                if (GetMega(setPiece.X + 10, setPiece.Y + 5) is 17 or 18)
                    SetMega(setPiece.X + 10, setPiece.Y + 5, 45);
            }
            PlaceThemeRooms();
            Fence();
            PlaceMiniSetRandom(L3TITE1, 10);
            PlaceMiniSetRandom(L3TITE2, 10);
            PlaceMiniSetRandom(L3TITE3, 10);
            PlaceMiniSetRandom(L3TITE6, 20);
            PlaceMiniSetRandom(L3TITE7, 20);
            PlaceMiniSetRandom(L3TITE8, 20);
            PlaceMiniSetRandom(L3TITE9, 20);
            PlaceMiniSetRandom(L3TITE10, 20);
            PlaceMiniSetRandom(L3TITE11, 30);
            PlaceMiniSetRandom(L3TITE12, 20);
            PlaceMiniSetRandom(L3TITE13, 20);
            PlaceMiniSetRandom(L3CREV1, 30);
            PlaceMiniSetRandom(L3CREV2, 30);
            PlaceMiniSetRandom(L3CREV3, 30);
            PlaceMiniSetRandom(L3CREV4, 30);
            PlaceMiniSetRandom(L3CREV5, 30);
            PlaceMiniSetRandom(L3CREV6, 30);
            PlaceMiniSetRandom(L3CREV7, 30);
            PlaceMiniSetRandom(L3CREV8, 30);
            PlaceMiniSetRandom(L3CREV9, 30);
            PlaceMiniSetRandom(L3CREV10, 30);
            PlaceMiniSetRandom(L3CREV11, 30);
            PlaceMiniSetRandom1x1(7, 106, 25);
            PlaceMiniSetRandom1x1(7, 107, 25);
            PlaceMiniSetRandom1x1(7, 108, 25);
            PlaceMiniSetRandom1x1(9, 109, 25);
            PlaceMiniSetRandom1x1(10, 110, 25);
            // SnapshotReplacementMegaTiles: pdungeon holds the final coarse tiles, not the binary room mask.
            var current = megaTiles.Select(v => (ushort)v).ToArray();
            // CreateDungeon calls Make_SetPC after L3 generation. Theme population flags belong to population, later.
            if (anvilData is not null)
                for (var y = 16 + setPiece.Y * 2; y < 16 + (setPiece.Y + setPiece.Height) * 2; y++)
                    for (var x = 16 + setPiece.X * 2; x < 16 + (setPiece.X + setPiece.Width) * 2; x++) nativeTileFlags[y * FineWidth + x] |= 1 << 3;
            var result = new AuthoritativeCavesGenerationResult(depth, entry, inputSeed, retainedLevelSeed, attemptSeed, random.State,
                Array.AsReadOnly(current), Array.AsReadOnly(current.ToArray()), Array.AsReadOnly(protectedTiles),
                Array.AsReadOnly(transparency), Array.AsReadOnly(nativeTileFlags), Array.AsReadOnly(themes.ToArray()),
                new(stairsUp.X, stairsUp.Y), new(stairsDown.X, stairsDown.Y),
                townWarpStairs is { } warp ? new(warp.X, warp.Y) : null, new(viewPosition.X, viewPosition.Y),
                new(16, 16), new(96, 96), default, new(setPiece.X, setPiece.Y, setPiece.Width, setPiece.Height), nextTransparencyValue,
                anvilData is not null);
            result.Validate();
            return result;
        }

        private byte GetMega(int x, int y) => (uint)x < MegaWidth && (uint)y < MegaHeight ? megaTiles[y * MegaWidth + x] : (byte)0;
        private void SetMega(int x, int y, int value) { if ((uint)x < MegaWidth && (uint)y < MegaHeight) megaTiles[y * MegaWidth + x] = unchecked((byte)value); }
        private bool GetMask(int x, int y) => (uint)x < MegaWidth && (uint)y < MegaHeight && dungeonMask[y * MegaWidth + x];
        private void SetMask(int x, int y, bool value) { if ((uint)x < MegaWidth && (uint)y < MegaHeight) dungeonMask[y * MegaWidth + x] = value; }
    }
}
