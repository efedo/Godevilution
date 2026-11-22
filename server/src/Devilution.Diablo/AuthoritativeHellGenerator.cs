using Devilution.Domain;

namespace Devilution.Diablo;

/** Quest-disabled Original Diablo CreateL4Dungeon. Archive-owned set pieces are explicit immutable inputs. */
public static partial class AuthoritativeHellGenerator
{
    public static NativeDungeonFamilyDescriptor Descriptor => NativeDungeonFamilies.Hell;
    private const int MegaWidth = 40, MegaHeight = 40, FineWidth = 112, FineHeight = 112, FineOffset = 16;
    private readonly record struct NativePoint(int X, int Y);
    private readonly record struct NativeRect(int X, int Y, int Width, int Height) {
        internal bool Contains(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
    }
    private sealed record MiniSet(int Width, int Height, byte[] Search, byte[] Replace);
    private readonly record struct TransparencySeed(int ScanStart, int ScanEnd, int Y, int Dy);
    public static AuthoritativeHellGenerationResult Generate(int depth, uint dungeonSeed, AuthoritativeHellEntry entry,
        AuthoritativeHellSetPieceCatalog? setPieces = null, uint? retainedLevelSeed = null,
        AuthoritativeHellGenerationPolicy policy = AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs)
        => GenerateCampaign(depth, dungeonSeed, entry, setPieces, retainedLevelSeed, policy, warlord: false);

    internal static AuthoritativeHellGenerationResult GenerateCampaign(int depth, uint dungeonSeed, AuthoritativeHellEntry entry,
        AuthoritativeHellSetPieceCatalog? setPieces, uint? retainedLevelSeed, AuthoritativeHellGenerationPolicy policy, bool warlord, bool multiplayerQuests = false)
    {
        ValidateInputs(depth, entry, policy);
        if (depth == 16 && setPieces is null) throw new InvalidDataException("L16 requires setup-owned Diablo quad inputs.");
        // Playable quest-disabled runs open the L15 pentagram without completing Betrayer.
        // Literal native comparisons retain the original quest-gated default policy.
        return new GenerationState(depth, dungeonSeed, entry, setPieces, retainedLevelSeed, warlord, multiplayerQuests,
            policy == AuthoritativeHellGenerationPolicy.QuestDisabledOpenHellStairs).Run();
    }

    // Bundled level_l4_test.cpp includes Warlord, original multiplayer Lazarus and open-gate fixtures.
    // These comparison-only switches never alter the quest-disabled profile's generation policy.
    internal static AuthoritativeHellGenerationResult GenerateFixture(int depth, uint seed, AuthoritativeHellEntry entry,
        AuthoritativeHellSetPieceCatalog setPieces, bool warlord = false, bool multiplayerQuests = false, bool gateOpen = false)
    {
        ValidateInputs(depth, entry, AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs);
        return new GenerationState(depth, seed, entry, setPieces, null, warlord, multiplayerQuests, gateOpen).Run();
    }
    private static void ValidateInputs(int depth, AuthoritativeHellEntry entry, AuthoritativeHellGenerationPolicy policy)
    {
        if (!NativeDungeonFamilies.Hell.Contains(depth)) throw new ArgumentOutOfRangeException(nameof(depth));
        if (!Enum.IsDefined(entry) || entry == AuthoritativeHellEntry.TownWarpDown && depth != 13
            || entry == AuthoritativeHellEntry.Previous && depth == 16) throw new ArgumentOutOfRangeException(nameof(entry));
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
    }
    private sealed class GenerationRandom(uint seed)
    {
        private readonly AuthoritativeLegacyRandom random = new(seed);
        internal uint State => random.State;
        internal int Count { get; private set; }
        internal int GenerateRnd(int limit) { if (limit > 0) Count++; return random.GenerateRnd(limit); }
        internal bool FlipCoin(int frequency = 2) => GenerateRnd(frequency) == 0;
        internal void Discard(int count) { Count += count; random.Discard(count); }
    }
    private sealed partial class GenerationState(int depth, uint inputSeed, AuthoritativeHellEntry entry,
        AuthoritativeHellSetPieceCatalog? setPieces, uint? retainedLevelSeed, bool warlord, bool multiplayerQuests, bool gateOpen)
    {
        private readonly GenerationRandom random = new(retainedLevelSeed ?? inputSeed);
        private readonly byte[] megaTiles = new byte[1600], transparency = new byte[12544], nativeTileFlags = new byte[12544];
        private readonly bool[] protectedTiles = new bool[1600], dungeonMask = new bool[1600], hallok = new bool[20];
        private readonly List<AuthoritativeHellThemeRoom> themes = [];
        private NativePoint hold, stairsUp, viewPosition;
        private NativePoint? stairsDown, townWarp, gate;
        private NativeRect setPieceRoom, setPiece;
        private readonly List<AuthoritativeCathedralPoint> quads = [];
        private int nextTransparencyValue = 1;
        private uint attemptSeed;

        /** level_l4.cpp GenerateLevel, followed by CreateDungeon's Make_SetPC. */
        internal AuthoritativeHellGenerationResult Run()
        {
            while (true) {
                Array.Clear(transparency); nextTransparencyValue = 1;
                do {
                    attemptSeed = random.State;
                    InitDungeonFlags(); FirstRoom(); CloseOuterBorders();
                } while (FindArea() < 692);
                PrepareInnerBorders(); MirrorDungeonLayout(); MakeDmt(); FixTilesPatterns();
                if (depth == 16) ProtectQuads();
                if (warlord || depth == 15 && multiplayerQuests)
                    for (var x = setPieceRoom.X; x < setPieceRoom.X + setPieceRoom.Width - 1; x++)
                        for (var y = setPieceRoom.Y; y < setPieceRoom.Y + setPieceRoom.Height - 1; y++) Protect(x, y);
                AddWall(); FloodTransparencyValues(6); FixTransparency(); InitSetPiece();
                if (depth == 16) LoadDiabQuads(true);
                if (PlaceStairs()) break;
            }
            GeneralFix();
            if (depth != 16) PlaceThemeRooms();
            ApplyShadowsPatterns(); FixCornerTiles(); Substitution();
            var replacement = megaTiles.Select(v => (ushort)v).ToArray();
            // quests.cpp DrawWarLord: keep the open armory in the replacement layer.
            if (warlord) PlaceDun("warlord2", new(setPieceRoom.X, setPieceRoom.Y), updateSetPiece: true);
            if (depth == 15) {
                if (!multiplayerQuests && !gateOpen) Place(L4PENTA, gate!.Value);
                for (var y = 1; y < 40; y++) for (var x = 1; x < 40; x++)
                    if (GetMega(x, y) is 98 or 107) MakeSetPc(new(x - 1, y - 1, 5, 5));
            }
            if (depth == 16) LoadDiabQuads(false);
            MakeSetPc(setPiece);
            var result = new AuthoritativeHellGenerationResult(depth, entry, inputSeed, retainedLevelSeed, attemptSeed, random.State, random.Count,
                Array.AsReadOnly(megaTiles.Select(v => (ushort)v).ToArray()), Array.AsReadOnly(replacement), Array.AsReadOnly(protectedTiles),
                Array.AsReadOnly(transparency), Array.AsReadOnly(nativeTileFlags), Array.AsReadOnly(themes.ToArray()),
                new(stairsUp.X, stairsUp.Y), stairsDown is { } down ? new(down.X, down.Y) : null,
                townWarp is { } warp ? new(warp.X, warp.Y) : null, new(viewPosition.X, viewPosition.Y),
                Rect(setPieceRoom), Rect(setPiece), Array.AsReadOnly(quads.ToArray()), nextTransparencyValue);
            result.Validate(); return result;
        }
        private static AuthoritativeHellRectangle Rect(NativeRect r) => new(r.X, r.Y, r.Width, r.Height);
        private static NativePoint World(NativePoint p, int dx, int dy) => new(16 + p.X * 2 + dx, 16 + p.Y * 2 + dy);
        private byte GetMega(int x, int y) => (uint)x < 40 && (uint)y < 40 ? megaTiles[y * 40 + x] : (byte)0;
        private void SetMega(int x, int y, int value) { if ((uint)x < 40 && (uint)y < 40) megaTiles[y * 40 + x] = checked((byte)value); }
        private bool GetMask(int x, int y) => (uint)x < 40 && (uint)y < 40 && dungeonMask[y * 40 + x];
        private void SetMask(int x, int y, bool value) => dungeonMask[y * 40 + x] = value;
        private bool IsProtected(int x, int y) => protectedTiles[y * 40 + x];
        private void Protect(int x, int y) => protectedTiles[y * 40 + x] = true;
        private sbyte GetTransparency(int x, int y) => (uint)x < 112 && (uint)y < 112 ? unchecked((sbyte)transparency[y * 112 + x]) : (sbyte)0;
        private void SetTransparency(int x, int y, sbyte value) { if ((uint)x < 112 && (uint)y < 112) transparency[y * 112 + x] = unchecked((byte)value); }
        private void IncrementTransparencyValue() => nextTransparencyValue = unchecked((sbyte)(nextTransparencyValue + 1));

        /** level_l4.cpp FindArea: generation accepts the first quadrant before mirroring. */
        private int FindArea() => dungeonMask.Count(v => v) * 4;

        /** level_l4.cpp MapRoom. The original first-quadrant clipping is retained. */
        private void MapRoom(NativeRect room)
        {
            for (var y = 0; y < room.Height && y + room.Y < 20; y++)
                for (var x = 0; x < room.Width && x + room.X < 20; x++) SetMask(room.X + x, room.Y + y, true);
        }
        /** level_l4.cpp CheckRoom. */
        private bool CheckRoom(NativeRect room)
        {
            if (room.X <= 0 || room.Y <= 0) return false;
            for (var y = 0; y < room.Height; y++) for (var x = 0; x < room.Width; x++)
                if (x + room.X < 0 || x + room.X >= 20 || y + room.Y < 0 || y + room.Y >= 20 || GetMask(room.X + x, room.Y + y)) return false;
            return true;
        }
        /** level_l4.cpp GenerateRoom, including the native width/height swap compatibility quirk. */
        private void GenerateRoom(NativeRect area, bool verticalLayout)
        {
            var rotate = !random.FlipCoin(4);
            verticalLayout = !verticalLayout && rotate || verticalLayout && !rotate;
            var placeRoom1 = false; NativeRect room1 = default;
            for (var num = 0; num < 20; num++) {
                var width = (random.GenerateRnd(5) + 2) & ~1;
                var height = (random.GenerateRnd(5) + 2) & ~1;
                room1 = new(area.X, area.Y, width, height);
                if (verticalLayout) {
                    room1 = room1 with { X = area.X - width, Y = area.Y + area.Height / 2 - height / 2 };
                    placeRoom1 = CheckRoom(new(room1.X - 1, room1.Y - 1, height + 2, width + 1));
                } else {
                    room1 = room1 with { X = area.X + area.Width / 2 - width / 2, Y = area.Y - height };
                    placeRoom1 = CheckRoom(new(room1.X - 1, room1.Y - 1, width + 2, height + 1));
                }
                if (placeRoom1) break;
            }
            if (placeRoom1) MapRoom(room1 with { Width = Math.Min(40 - room1.X, room1.Width), Height = Math.Min(40 - room1.Y, room1.Height) });
            NativeRect room2; bool placeRoom2;
            if (verticalLayout) {
                room2 = room1 with { X = area.X + area.Width };
                placeRoom2 = CheckRoom(new(room2.X, room2.Y - 1, room2.Width + 1, room2.Height + 2));
            } else {
                room2 = room1 with { Y = area.Y + area.Height };
                placeRoom2 = CheckRoom(new(room2.X - 1, room2.Y, room2.Width + 2, room2.Height + 1));
            }
            if (placeRoom2) MapRoom(room2);
            if (placeRoom1) GenerateRoom(room1, verticalLayout);
            if (placeRoom2) GenerateRoom(room2, verticalLayout);
        }
        /** level_l4.cpp FirstRoom; runtime never enables Warlord or original multiplayer Lazarus. */
        private void FirstRoom()
        {
            var width = 14; var height = 14;
            if (depth != 16) {
                if (warlord || depth == 15 && multiplayerQuests) width = height = 11;
                else { width = random.GenerateRnd(5) + 2; height = random.GenerateRnd(5) + 2; }
            }
            var xmin = (20 - width) / 2; var xmax = 19 - width;
            var ymin = (20 - height) / 2; var ymax = 19 - height;
            var x = random.GenerateRnd(xmax - xmin + 1) + xmin;
            var y = random.GenerateRnd(ymax - ymin + 1) + ymin;
            var room = new NativeRect(x, y, width, height);
            if (depth == 16) hold = new(x, y);
            setPieceRoom = warlord || depth == 15 && multiplayerQuests ? new(x + 1, y + 1, width + 1, height + 1) : default;
            MapRoom(room); GenerateRoom(room, !random.FlipCoin());
        }
        /** level_l4.cpp InitSetPiece. */
        private void InitSetPiece()
        {
            if (warlord) PlaceDun("warlord", new(setPieceRoom.X, setPieceRoom.Y), true);
            else if (depth == 15 && multiplayerQuests) PlaceDun("vile1", new(setPieceRoom.X, setPieceRoom.Y), true);
        }
        /** level_l4.cpp LoadDiabQuads, preserving the B-before-snapshot/A-after-snapshot distinction. */
        private void LoadDiabQuads(bool preflag)
        {
            quads.Clear();
            Add("diab1", new(hold.X + 4, hold.Y + 4));
            Add(preflag ? "diab2b" : "diab2a", new(27 - hold.X, 1 + hold.Y));
            Add(preflag ? "diab3b" : "diab3a", new(1 + hold.X, 27 - hold.Y));
            Add(preflag ? "diab4b" : "diab4a", new(28 - hold.X, 28 - hold.Y));
            void Add(string name, NativePoint point) { PlaceDun(name, point); quads.Add(new(point.X, point.Y)); }
        }
        /** dungeon_common.cpp PlaceDunTiles. Nonzero source cells are protected; zero cells become floor. */
        private void PlaceDun(string name, NativePoint origin, bool updateSetPiece = false)
        {
            var words = setPieces!.Get(name); var width = words[0]; var height = words[1];
            if (origin.X < 0 || origin.Y < 0 || origin.X + width > 40 || origin.Y + height > 40)
                throw new InvalidDataException("A Hell set piece extends outside its native dungeon.");
            for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) {
                var tile = unchecked((byte)words[2 + y * width + x]);
                if (tile != 0) { SetMega(origin.X + x, origin.Y + y, tile); Protect(origin.X + x, origin.Y + y); }
                else SetMega(origin.X + x, origin.Y + y, 6);
            }
            if (updateSetPiece) setPiece = new(origin.X, origin.Y, width, height);
        }
        /** dungeon_common.cpp Make_SetPC. */
        private void MakeSetPc(NativeRect room)
        {
            for (var y = 16 + room.Y * 2; y < 16 + (room.Y + room.Height) * 2; y++)
                for (var x = 16 + room.X * 2; x < 16 + (room.X + room.Width) * 2; x++) nativeTileFlags[y * 112 + x] |= 8;
        }
        /** dungeon_common.cpp PlaceMiniSet (199 tries). */
        private NativePoint? PlaceMiniSet(MiniSet set)
        {
            var x = random.GenerateRnd(40 - set.Width); var y = random.GenerateRnd(40 - set.Height);
            for (var i = 0; i < 199; i++, x++) {
                if (x == 40 - set.Width) { x = 0; y++; if (y == 40 - set.Height) y = 0; }
                if (setPieceRoom.Contains(x, y)) continue;
                var matches = true;
                for (var yy = 0; yy < set.Height && matches; yy++) for (var xx = 0; xx < set.Width; xx++)
                    if (IsProtected(x + xx, y + yy) || set.Search[yy * set.Width + xx] != 0 && GetMega(x + xx, y + yy) != set.Search[yy * set.Width + xx]) { matches = false; break; }
                if (!matches) continue;
                var point = new NativePoint(x, y); Place(set, point); return point;
            }
            return null;
        }
        /** Miniset::place. */
        private void Place(MiniSet set, NativePoint origin)
        {
            for (var y = 0; y < set.Height; y++) for (var x = 0; x < set.Width; x++)
                if (set.Replace[y * set.Width + x] != 0) SetMega(origin.X + x, origin.Y + y, set.Replace[y * set.Width + x]);
        }
        /** level_l4.cpp PlaceStairs. L15 uses the native pentagram; L16 has no down stair. */
        private bool PlaceStairs()
        {
            var position = PlaceMiniSet(L4USTAIRS); if (position is null) return false;
            stairsUp = position.Value;
            if (entry == AuthoritativeHellEntry.Main) viewPosition = World(position.Value, 6, 6);
            if (depth != 15) {
                if (depth != 16) {
                    if (warlord) { if (entry == AuthoritativeHellEntry.Previous) viewPosition = World(new(setPiece.X, setPiece.Y), 7, 7); stairsDown = new(setPiece.X, setPiece.Y); }
                    else { position = PlaceMiniSet(L4DSTAIRS); if (position is null) return false; stairsDown = position.Value;
                        if (entry == AuthoritativeHellEntry.Previous) viewPosition = World(position.Value, 7, 5); }
                }
                if (depth == 13) {
                    position = PlaceMiniSet(L4TWARP); if (position is null) return false; townWarp = position.Value;
                    if (entry == AuthoritativeHellEntry.TownWarpDown) viewPosition = World(position.Value, 6, 6);
                }
            } else {
                position = PlaceMiniSet(L4PENTA2); if (position is null) return false; gate = stairsDown = position.Value;
                if (entry == AuthoritativeHellEntry.Previous) viewPosition = World(position.Value, 6, 5);
            }
            return true;
        }
    }
}
