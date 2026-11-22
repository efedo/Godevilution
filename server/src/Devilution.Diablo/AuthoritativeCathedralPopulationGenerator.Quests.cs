namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralPopulationGenerator
{
    private sealed partial class Population
    {
        // objects.cpp InitObjects calls AddTortures, AddCandles and AddObject(OBJ_SIGNCHEST)
        // in this order before the ordinary Cathedral objects.
        private void AddCathedralQuestObjects(AuthoritativeCathedralQuestSites quests)
        {
            if (quests.Floor.Butcher is not null) {
                ReadOnlySpan<(int Type, int X, int Y)> objects = [
                    (36, 0, 1), (38, 2, -1), (37, 0, 3), (39, 4, -1), (40, 0, 5),
                    (29, 1, 3), (30, 4, 5), (31, 2, 0), (32, 3, 2), (33, 2, 4), (34, 2, 1), (35, 4, 2),
                ];
                for (var y = 0; y < Width; y++) {
                    for (var x = 0; x < Width; x++) {
                        if (pieces[Index(new(x, y))] != 366) continue;
                        foreach (var (type, dx, dy) in objects)
                            AddObject(type, new(x + dx, y + dy));
                    }
                }
            }
            if (quests.Floor.Water && quests.Entrance is { } water) {
                AddObject(StoryCandle, new(water.X - 2, water.Y + 1));
                AddObject(StoryCandle, new(water.X + 3, water.Y + 1));
                AddObject(StoryCandle, new(water.X - 1, water.Y + 2));
                AddObject(StoryCandle, new(water.X + 2, water.Y + 2));
            }
            if (quests.Floor.Sign is not null)
                AddObject(97, quests.RoomWorld(10, 3));
        }
    }
}
