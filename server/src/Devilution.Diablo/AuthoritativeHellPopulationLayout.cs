namespace Devilution.Diablo;

/** Immutable generation inputs, discarded after the shared raw pools are populated. */
internal sealed record AuthoritativeHellPopulationLayout(AuthoritativeHellGenerationResult Generation, AuthoritativeHellSetPieceCatalog SetPieces,
    bool Warlord = false, bool Lachdanan = false)
{
    internal bool StaffStand { get; init; }
    internal bool BetrayerMultiplayer { get; init; }

    internal AuthoritativeCathedralPopulationPoint BetrayerTile(int x, int y)
        => new(16 + 2 * Generation.SetPiece.X + x, 16 + 2 * Generation.SetPiece.Y + y);

    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> BetrayerMonsters()
        => MonstersAt("vile1", new(Generation.SetPiece.X, Generation.SetPiece.Y));

    // monsters.cpp SetMapMonsters/AddMonsterType extends the bestiary in DUN scan order.
    // This has no RNG or pool effects, so resolve it before constructing the detached population inputs.
    internal AuthoritativeCathedralBestiaryResult AddMapTypes(AuthoritativeCathedralBestiaryResult initial,
        IReadOnlyList<AuthoritativeCathedralRawMonsterDefinition> catalog)
    {
        var entries = initial.Entries.ToList();
        var imageCost = initial.ImageCost;
        var mapTypes = Monsters().Select(placement => placement.Type);
        if (BetrayerMultiplayer)
            mapTypes = mapTypes.Concat(new[] { AuthoritativeBetrayer.LazarusType, AuthoritativeBetrayer.GuardType })
                .Concat(BetrayerMonsters().Select(placement => placement.Type));
        foreach (var type in mapTypes) {
            var index = entries.FindIndex(e => e.NativeType == type);
            if (index >= 0) entries[index] = entries[index] with { PlaceFlags = entries[index].PlaceFlags | 2 };
            else {
                if ((uint)type >= catalog.Count || entries.Count >= AuthoritativeCathedralBestiaryGenerator.MaxLevelMonsterTypes)
                    throw new InvalidDataException("Diablo quad exceeds the native bestiary.");
                var raw = catalog[type];
                entries.Add(new(entries.Count, raw, AuthoritativeCathedralBestiaryGenerator.PlaceSpecial));
                imageCost += raw.Image;
            }
        }
        // PlaceQuestMonsters adds the quest's already-selected unique type to scatter.
        if (Warlord || Lachdanan) {
            var nativeType = Warlord ? AuthoritativeHellQuests.WarlordType : AuthoritativeHellQuests.LachdananType;
            var index = entries.FindIndex(entry => entry.NativeType == nativeType);
            entries[index] = entries[index] with { PlaceFlags = entries[index].PlaceFlags | AuthoritativeCathedralBestiaryGenerator.PlaceScatter };
        }
        return new(entries, initial.FinalRandomState, imageCost);
    }

    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile, int RangeX, int RangeY, int RangeWidth, int RangeHeight, int Lever)> Objects()
    {
        var names = new[] { "diab1", "diab2a", "diab3a" };
        for (var q = 0; q < names.Length; q++) {
            var words = SetPieces.Get(names[q]); var width = words[0]; var height = words[1]; var cells = width * height;
            if (words.Count < 2 + 13 * cells) throw new InvalidDataException("Diablo quad is missing its native object layer.");
            var origin = Generation.DiabloQuads[q]; var range = Generation.DiabloQuads[q + 1];
            for (var y = 0; y < 2 * height; y++) for (var x = 0; x < 2 * width; x++) {
                var id = (byte)words[2 + 9 * cells + y * 2 * width + x]; if (id == 0) continue;
                if (id >= ObjTypeConv.Length || ObjTypeConv[id] < 0) throw new InvalidDataException("Invalid native Diablo DUN object id.");
                yield return (ObjTypeConv[id], new(16 + 2 * origin.X + x, 16 + 2 * origin.Y + y),
                    range.X, range.Y, q == 2 ? 9 : 11, q == 0 ? 12 : q == 1 ? 11 : 9, q + 1);
            }
        }
    }
    internal AuthoritativeCathedralPopulationPoint ArmoryTile(int x, int y)
        => new(16 + 2 * Generation.SetPiece.X + x, 16 + 2 * Generation.SetPiece.Y + y);

    // objects.cpp LoadMapObjects uses the open room's object layer even while its walls are closed.
    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> ArmoryObjects()
    {
        var words = SetPieces.Get("warlord");
        var width = words[0] * 2;
        var height = words[1] * 2;
        var cells = width * height / 4;
        if (words.Count < 2 + 13 * cells)
            throw new InvalidDataException("The native armory is missing its object layer.");
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) {
            var id = (byte)words[2 + 9 * cells + y * width + x];
            if (id == 0) continue;
            if (id >= ObjTypeConv.Length || ObjTypeConv[id] < 0)
                throw new InvalidDataException("Invalid native armory object id.");
            yield return (ObjTypeConv[id], ArmoryTile(x, y));
        }
    }

    internal IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> Monsters()
    {
        if (Warlord) {
            foreach (var actor in MonstersAt("warlord", new(Generation.SetPiece.X, Generation.SetPiece.Y)))
                yield return actor;
        }
        if (Generation.Depth != 16) yield break;
        var names = new[] { "diab1", "diab2a", "diab3a", "diab4a" };
        for (var q = 0; q < names.Length; q++)
            foreach (var actor in MonstersAt(names[q], Generation.DiabloQuads[q]))
                yield return actor;
    }

    private IEnumerable<(int Type, AuthoritativeCathedralPopulationPoint Tile)> MonstersAt(string map, AuthoritativeCathedralPoint origin)
    {
        var words = SetPieces.Get(map);
        var width = words[0] * 2;
        var height = words[1] * 2;
        var cells = width * height / 4;
        if (words.Count < 2 + 9 * cells) throw new InvalidDataException("Hell DUN is missing its native monster layer.");
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) {
            var id = (byte)words[2 + 5 * cells + y * width + x];
            if (id == 0) continue;
            if (id > MonstConvTbl.Length || MonstConvTbl[id - 1] < 0)
                throw new InvalidDataException("Invalid native Hell DUN monster id.");
            yield return (MonstConvTbl[id - 1], new(16 + 2 * origin.X + x, 16 + 2 * origin.Y + y));
        }
    }
    // legacy-native/tables/objdat.cpp ObjTypeConv; native DUN ids are distinct from native type ids.
    internal static readonly int[] ObjTypeConv = [
        -1, 4, 20, 21, 22, 24, 11, 12, 13, -1, -1, -1, -1, -1, 25, 41, 26, -1, 8, 9,
        10, 80, -1, -1, -1, -1, -1, -1, -1, -1, 49, -1, -1, -1, -1, -1, 84, 85, 3, 14,
        15, 16, 17, 18, 19, -1, -1, -1, -1, -1, -1, 28, -1, 53, 54, 36, 37, 38, 39, 40,
        -1, -1, -1, -1, -1, 27, -1, -1, -1, -1, 29, 30, 31, 32, 33, 34, 35, 5, 5, 5,
        6, 6, 6, 7, 7, 7, -1, -1, -1, -1, -1, 73, -1, -1, -1, -1, -1, -1, -1, -1,
        -1, -1, -1, -1, -1, 83, -1, -1, 89, 90, 47, 46, 94, 23, 44, 45, 50, 48, 57, 58,
        55, 62, 63, 78, 93, 66, 76, 59, 60, 79, 81, 82, 67, 68, 69, 70, 95, 64, 98, 99,
        100, 101, 102, 103, 104, 107, 108,
    ];
    // legacy-native/tables/monstdat.cpp MonstConvTbl; native DUN ids are distinct from native type ids.
    internal static readonly int[] MonstConvTbl = [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19,
        20, 21, 22, 23, 24, 25, 26, 27, 29, 30, 31, 32, 34, 35, 36, 37, 38, 40, 39, 41,
        42, 43, 44, 45, 46, 47, 48, 49, 50, 52, 53, 54, 55, 56, 57, 59, 58, 60, 61, 62,
        63, 64, 65, 66, 67, 68, 69, 70, 71, -1, -1, -1, -1, 72, 73, 74, 75, -1, -1, -1,
        -1, 77, 76, 78, 79, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 92, 91, 93, 94, 95,
        96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 108, -1, 110, -1, 109, -1, -1, -1,
        -1, -1, -1, -1, -1, -1, 80, 111, 112, 113, 114, 115, 116, 117, 118, 119, 120, 121, 122, 123,
        124, 125, 126, 127, 128, 129, 130, 131, 132, 129, 134, 135, 136, 137, 51, 28, 33,
    ];
}
