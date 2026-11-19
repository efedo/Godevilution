using Devilution.Protocol.V1;
using Devilution.Shared;

namespace Devilution.Client.Protocol;

/** Shared projected native-vision boundary for world presentation entities. */
public static class AuthoritativeNativeVisionVisibility
{
    /** Applies the server-projected native light radius and ray table to a tile. */
    public static bool IsVisible(
        uint entityLevelId,
        int entityX,
        int entityY,
        uint currentLevelId,
        LevelGeometrySnapshot? geometry,
        int viewerX,
        int viewerY,
        int viewerLightRadius)
    {
        if (!AuthoritativeLevelVisibility.IsVisible(entityLevelId, currentLevelId))
            return false;
        if (geometry is null
            || geometry.NativeTransparency.Count == 0
                && geometry.NativeVisionBlockedCells.Count == 0)
            return true;

        var nativeVisionRadius = viewerLightRadius is >= 2 and <= 15
            ? viewerLightRadius
            : 10;
        var deltaX = (long)entityX - viewerX;
        var deltaY = (long)entityY - viewerY;
        if (Math.Abs(deltaX) > nativeVisionRadius
            || Math.Abs(deltaY) > nativeVisionRadius
            || deltaX * deltaX + deltaY * deltaY
                > (long)nativeVisionRadius * nativeVisionRadius)
            return false;
        if (!Contains(geometry, viewerX, viewerY)
            || !Contains(geometry, entityX, entityY))
            return false;

        return NativeVision.IsVisibleOnTargetRays(
            viewerX,
            viewerY,
            entityX,
            entityY,
            nativeVisionRadius,
            (x, y) => !IsBlocked(geometry, x, y),
            (x, y) => Contains(geometry, x, y));
    }

    /** Enumerates admitted native visibility using the caller's cached blocker index. */
    public static void VisitVisibleCells(LevelGeometrySnapshot geometry, int viewerX, int viewerY,
        int viewerLightRadius, IReadOnlySet<int> blockers, Action<int, int> visit)
    {
        if (!Contains(geometry, viewerX, viewerY)) return;
        var radius = viewerLightRadius is >= 2 and <= 15 ? viewerLightRadius : 10;
        bool InBounds(int x, int y) => Contains(geometry, x, y);
        bool PassesLight(int x, int y) => InBounds(x, y) && !blockers.Contains(y * geometry.Width + x);
        Func<int, int, bool> bounds = InBounds;
        Func<int, int, bool> passesLight = PassesLight;
        for (var y = Math.Max(0, viewerY - radius); y < Math.Min(geometry.Height, viewerY + radius + 1); y++) {
            for (var x = Math.Max(0, viewerX - radius); x < Math.Min(geometry.Width, viewerX + radius + 1); x++) {
                if (NativeVision.IsVisibleOnTargetRays(viewerX, viewerY, x, y, radius, passesLight, bounds))
                    visit(x, y);
            }
        }
    }

    private static bool Contains(LevelGeometrySnapshot geometry, int x, int y)
        => x >= 0 && y >= 0 && x < geometry.Width && y < geometry.Height;

    private static bool IsBlocked(LevelGeometrySnapshot geometry, int x, int y)
        => !Contains(geometry, x, y)
            || (geometry.NativeVisionBlockedCells.Count != 0
                ? geometry.NativeVisionBlockedCells.Contains(y * geometry.Width + x)
                : geometry.BlockedCells.Contains(y * geometry.Width + x));
}
