namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralPopulationGenerator
{
    private sealed partial class Population
    {
        // objects.cpp AddLazStand: reserve a six-by-seven clear area, then add the stand and decorations in order.
        private void AddBetrayerStand()
        {
            if (input.HellLayout is not { StaffStand: true }) return;
            for (var attempt = 0; attempt <= 10000; attempt++) {
                var tile = RandomCandidate();
                if (!AreaAllowed(tile, -2, 3, -3, 3)) continue;
                AddObject(AuthoritativeBetrayer.StaffStand, tile);
                AddObject(30, new(tile.X, tile.Y + 2));
                AddObject(87, new(tile.X + 1, tile.Y + 2));
                AddObject(31, new(tile.X + 2, tile.Y + 2));
                AddObject(33, new(tile.X, tile.Y - 2));
                AddObject(87, new(tile.X + 1, tile.Y - 2));
                AddObject(34, new(tile.X + 2, tile.Y - 2));
                AddObject(87, new(tile.X - 1, tile.Y - 1));
                AddObject(35, new(tile.X - 1, tile.Y));
                AddObject(87, new(tile.X - 1, tile.Y + 1));
                return;
            }
            AddRandomObjects(1, 1, AuthoritativeBetrayer.StaffStand, -1, 1, -1, 1);
        }

        // quests.cpp ResyncMPQuests adds the altar at the generated set piece.
        private void AddBetrayerAltar()
        {
            if (input.HellLayout is { BetrayerMultiplayer: true } layout)
                AddObject(83, layout.BetrayerTile(4, 6));
        }
    }
}
