using Point = Devilution.Diablo.AuthoritativeCathedralPopulationPoint;
using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralPopulationGenerator
{
    private sealed partial class Population
    {
        private void AddCatacombsQuestObjectsBeforeDoors()
        {
            if (input.CatacombsQuests?.Rock == true && FindCatacombsQuestObjectPosition() is { } stand)
                AddObject(RockStand, stand);
            if (input.CatacombsQuests?.SetPieceQuest == Chamber && FindCatacombsQuestObjectPosition() is { } book)
                AddObject(ChamberBook, book);
        }

        private void AddCatacombsQuestObjectsAfterTorches()
        {
            if (input.CatacombsQuests is not { } quests)
                return;
            var area = input.CatacombsSetPiece;
            if (quests.SetPieceQuest == Blind) {
                if (FindCatacombsQuestObjectPosition() is { } book)
                    AddObject(BlindBook, book);
                foreach (var (type, tile) in quests.Objects(area))
                    AddObject(type, tile);
            }
            if (quests.SetPieceQuest == Valor) {
                var origin = new Point(16 + 2 * area.X, 16 + 2 * area.Y);
                // AddBookLever searches for a valid spot before overriding it for Blood.
                if (FindCatacombsQuestObjectPosition() is not null)
                    AddObject(BloodBook, new(origin.X + 9, origin.Y + 24));
                AddObject(Pedestal, new(origin.X + 9, origin.Y + 16));
            }
        }

        private Point? FindCatacombsQuestObjectPosition()
        {
            for (var attempt = 0; attempt <= 20000; attempt++) {
                var position = RandomCandidate();
                if (AreaAllowed(position, -2, 2, -2, 2))
                    return position;
            }
            return null;
        }
    }
}
