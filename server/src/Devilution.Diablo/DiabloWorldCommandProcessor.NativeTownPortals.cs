using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    /** players.cpp Player::syncInitialPosition, including the native eight-entry fast search. */
    private (int X, int Y)? NativePortalArrival(uint level, int x, int y, IReadOnlyList<AuthoritativePlayerState> players)
    {
        foreach (var offset in new[] { (0, 0), (1, 0), (0, 1), (1, 1), (2, 0), (0, 2), (1, 2), (2, 1) })
            if (world.CanArriveThroughNativePortal(level, x + offset.Item1, y + offset.Item2, players)) return (x + offset.Item1, y + offset.Item2);
        return DeterministicGridCrawl.FindClosestValidPosition(x, y, 1, 50, (px, py) =>
            world.CanArriveThroughNativePortal(level, px, py, players)
            && world.World?.WarpTargets.Any(trigger => trigger.SourceLevelId == level && trigger.TriggerX == px && trigger.TriggerY == py) != true
            && !world.Portals.Values.Any(portal => portal.RemainingTicks > 0 && portal.SourceLevelId == level
                && (portal.SourcePositionX == px && portal.SourcePositionY == py
                    || portal.SourcePositionX + 1 == px && portal.SourcePositionY + 1 == py)));
    }
}
