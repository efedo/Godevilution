namespace Devilution.Client.PresentationAssets;

/** Something on a tile that a gamepad action may select. */
internal readonly record struct NativePadCandidate(uint Id, int X, int Y);

/** The nearest target a gamepad spell takes (player_controls.cpp CheckPlayerNearby and FindItemOrObject). */
internal static class NativePadTargets
{
    /** Direction as native numbers it: south 0, then clockwise to south-east 7. */
    internal static int DirectionTo(int fromX, int fromY, int toX, int toY)
    {
        int mx = toX - fromX, my = toY - fromY, x = Math.Abs(mx), y = Math.Abs(my);
        if (5 * x <= y * 2) return my >= 0 ? 1 : 5;
        if (5 * y <= x * 2) return mx >= 0 ? 7 : 3;
        return mx >= 0 ? my >= 0 ? 0 : 6 : my >= 0 ? 2 : 4;
    }

    /** GetRotaryDistance: how far the hero must turn; -1 for his own tile. */
    internal static int Turns(int x, int y, int facing, int toX, int toY)
    {
        if (x == toX && y == toY) return -1;
        var turns = Math.Abs(facing - DirectionTo(x, y, toX, toY));
        return turns > 4 ? 4 - turns % 4 : turns;
    }

    /** CheckPlayerNearby for Heal Other: the closest player by GetDistanceRanged, then the one needing the least turning. */
    internal static NativePadCandidate? Player(int x, int y, int facing, IEnumerable<NativePadCandidate> players)
    {
        NativePadCandidate? best = null;
        int distance = 0, turns = 0;
        foreach (var other in players) {
            var away = (int)Math.Sqrt((long)(other.X - x) * (other.X - x) + (long)(other.Y - y) * (other.Y - y));
            var turn = Turns(x, y, facing, other.X, other.Y);
            if (best is not null && (distance < away || distance == away && turns < turn)) continue;
            (best, distance, turns) = (other, away, turn);
        }
        return best;
    }

    /** FindItemOrObject's object: on the nine tiles around the hero, the last one needing the least turning. */
    internal static NativePadCandidate? Object(int x, int y, int facing, Func<int, int, uint?> objectAt)
    {
        NativePadCandidate? best = null;
        var turns = 5;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++) {
            if (objectAt(x + dx, y + dy) is not { } id) continue;
            var turn = Turns(x, y, facing, x + dx, y + dy);
            if (turns < turn) continue;
            (best, turns) = (new(id, x + dx, y + dy), turn);
        }
        return best;
    }
}
