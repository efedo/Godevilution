namespace Devilution.Client.PresentationAssets;

/**
 * Nova and Chain Lightning cast at any tile in the original (AddNova, AddChainLightning), but the host wants a clear
 * line to it. The first wall on the way gives the same direction and passes: the host never tests a line's end.
 */
internal static class NativeSpellAim
{
    internal static bool AnyTile(uint nativeSpellId) => nativeSpellId is NativeSpellIds.ChainLightning or NativeSpellIds.Nova;

    internal static (int X, int Y) Reach((int X, int Y) from, (int X, int Y) to, Func<int, int, bool> onLevel, Func<int, int, bool> blocked)
    {
        (int X, int Y)? first = null;
        var last = from;
        foreach (var cell in Line(from, to)) {
            if (!onLevel(cell.X, cell.Y)) break;
            first ??= cell;
            last = cell;
            if (blocked(cell.X, cell.Y)) break;
        }
        // A shorter line may take other tiles; the tile beside the hero always passes.
        return Clear(from, last, blocked) ? last : first ?? from;
    }

    /** DeterministicGridLineTraversal.HasLineOfSight: every tile between the two ends is clear. */
    internal static bool Clear((int X, int Y) from, (int X, int Y) to, Func<int, int, bool> blocked)
    {
        foreach (var cell in Line(from, to))
            if (cell != to && blocked(cell.X, cell.Y)) return false;
        return true;
    }

    private static IEnumerable<(int X, int Y)> Line((int X, int Y) from, (int X, int Y) to)
    {
        int deltaX = Math.Abs(to.X - from.X), deltaY = Math.Abs(to.Y - from.Y);
        int stepX = from.X < to.X ? 1 : -1, stepY = from.Y < to.Y ? 1 : -1, error = deltaX - deltaY;
        var (x, y) = from;
        while ((x, y) != to) {
            var doubled = 2 * error;
            if (doubled > -deltaY) {
                error -= deltaY;
                x += stepX;
            }
            if (doubled < deltaX) {
                error += deltaX;
                y += stepY;
            }
            yield return (x, y);
        }
    }
}
