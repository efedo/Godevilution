namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralPopulationGenerator
{
    private sealed partial class Population
    {
        // objects.cpp InitObjects: AddBookLever followed by LoadMapObjects, before barrels.
        private void AddWarlordArmory()
        {
            if (input.HellLayout is not { Warlord: true } layout) return;
            for (var attempt = 0; attempt <= 20000; attempt++) {
                var tile = RandomCandidate();
                if (!AreaAllowed(tile, -2, 2, -2, 2)) continue;
                if (AddObject(AuthoritativeHellQuests.SteelTome, tile) is { } id) {
                    var room = layout.Generation.SetPiece;
                    var book = objects[id];
                    objects[id] = book with { Var1 = room.X, Var2 = room.Y,
                        Var3 = room.X + room.Width, Var4 = room.Y + room.Height, Var6 = book.AnimFrame + 1, Var8 = 1 };
                }
                break;
            }
            foreach (var (type, tile) in layout.ArmoryObjects())
                AddObject(type, tile);
        }

        /** objects.cpp AddL4Goodies, after InitRndBarrels and before the ordinary chests. */
        private void AddL4Goodies()
        {
            AddHookedBodies(6);
            foreach (var type in new[] { 29, 30, 31, 32, 33, 34, 35, 67 }) AddRandomObjects(2, 6, type, -1, 1, -1, 1);
            AddRandomObjects(1, 3, 80, -1, 1, -1, 1);
        }
        /** objects.cpp AddHookedBodies; dungeon_common.cpp IsNearThemeRoom uses expanded coarse rooms. */
        private void AddHookedBodies(int frequency)
        {
            var g = input.HellLayout?.Generation ?? throw new InvalidDataException("Hell objects need the generated coarse layout.");
            for (var y = 0; y < 40; y++) for (var x = 0; x < 40; x++) {
                var tile = g.GetMegaTile(x, y);
                if (tile is not (1 or 2) || !random.FlipCoin((uint)frequency)) continue;
                if (g.Themes.Any(r => x >= r.X - 2 && y >= r.Y - 2 && x < r.X + r.Width + 3 && y < r.Y + r.Height + 3)) continue;
                if (tile == 1 && x + 1 < 40 && g.GetMegaTile(x + 1, y) == 6) {
                    var type = random.GenerateRnd(3) switch { 0 => 36, 1 => 37, 2 => 40, _ => -1 };
                    if (type >= 0) AddObject(type, new(17 + 2 * x, 16 + 2 * y));
                    continue;
                }
                if (tile == 2 && y + 1 < 40 && g.GetMegaTile(x, y + 1) == 6)
                    AddObject(random.FlipCoin(2) ? 38 : 39, new(16 + 2 * x, 16 + 2 * y));
            }
        }
        /** objects.cpp AddDiabObjs/LoadMapObjects/InitializeLoadedObject: exact quad ranges and lever ids. */
        private void AddDiabObjs()
        {
            var layout = input.HellLayout ?? throw new InvalidDataException("Diablo objects require native quad layers.");
            foreach (var p in layout.Objects()) {
                var slot = AddObject(p.Type, p.Tile);
                if (slot is { } id) objects[id] = objects[id] with { Var1 = p.RangeX, Var2 = p.RangeY,
                    Var3 = p.RangeX + p.RangeWidth, Var4 = p.RangeY + p.RangeHeight, Var8 = p.Lever };
            }
        }
    }
}
