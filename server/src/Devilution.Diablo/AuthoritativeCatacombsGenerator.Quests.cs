namespace Devilution.Diablo;

public static partial class AuthoritativeCatacombsGenerator
{
    private sealed partial class GenerationState
    {
        private NativeSize? QuestRoomSize() => quests?.SetPieceQuest switch {
            AuthoritativeCatacombsQuestAssets.Valor => new(14, 20),
            AuthoritativeCatacombsQuestAssets.Chamber => new(10, 10),
            AuthoritativeCatacombsQuestAssets.Blind => new(15, 15),
            _ => null,
        };

        private void InitSetPiece()
        {
            if (quests is { HasSetPiece: true, InitialMap: { } map })
                PlaceDunTiles(map, FloorMega);
        }

        private void CheckQuests()
        {
            if (quests?.SetPieceQuest == AuthoritativeCatacombsQuestAssets.Blind) {
                megaTiles[At(setPiece.X, setPiece.Y + 1)] = 154;
                megaTiles[At(setPiece.X + 10, setPiece.Y + 8)] = 154;
            } else if (quests is { HasSetPiece: true, QuestMap: { } map }) {
                PlaceDunTiles(map, quests.SetPieceQuest == AuthoritativeCatacombsQuestAssets.Chamber ? FloorMega : 0);
            }
        }

        private void PlaceDunTiles(AuthoritativeDunMapAsset map, int floor)
        {
            setPiece = new(setPieceRoom.X, setPieceRoom.Y, map.MegaWidth, map.MegaHeight);
            for (var dy = 0; dy < map.MegaHeight; dy++) {
                for (var dx = 0; dx < map.MegaWidth; dx++) {
                    var tile = (byte)map.TileLayer[dy * map.MegaWidth + dx];
                    var cell = At(setPiece.X + dx, setPiece.Y + dy);
                    if (tile != 0) {
                        megaTiles[cell] = tile;
                        protectedTiles[cell] = true;
                    } else if (floor != 0) {
                        megaTiles[cell] = (byte)floor;
                    }
                }
            }
        }
    }
}
