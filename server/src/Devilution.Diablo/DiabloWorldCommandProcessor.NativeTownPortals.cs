namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    private (int X, int Y)? NativeLevelArrival(DiabloWorldState floor, uint level, int x, int y,
        IReadOnlyList<AuthoritativePlayerState> players)
        => AuthoritativeNativeDungeonStairs.FindArrival(x, y,
            (px, py) => floor.IsNativePlayerPositionAvailable(level, px, py, players),
            (px, py) => world.World?.IsWarpTrigger(level, px, py) != true
                && !world.Portals.Values.Any(portal => portal.RemainingTicks > 0 && portal.SourceLevelId == level
                    && (portal.SourcePositionX == px && portal.SourcePositionY == py
                        || portal.SourcePositionX + 1 == px && portal.SourcePositionY + 1 == py)));
}
