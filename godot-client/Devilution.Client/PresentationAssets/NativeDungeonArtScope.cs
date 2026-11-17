using Devilution.Protocol;

namespace Devilution.Client.PresentationAssets;

/** Art can be staged with detached family inputs before that family's server descent is enabled. */
public static class NativeDungeonArtScope
{
    /** New dungeon art has no legacy fallback exemptions, including inventory/belt/held icons. */
    public static bool RequiresCompleteEvidence(uint level) => NativeDungeonFamilies.Caves.Contains(level) || NativeDungeonFamilies.Hell.Contains(level);
    public static bool Contains(uint level) => NativeDungeonFamilies.IsAvailable(level)
        || NativeDungeonFamilies.Caves.Contains(level) || NativeDungeonFamilies.Hell.Contains(level);
    public static bool ContainsLocation(string? location) => NativeDungeonFamilies.IsAvailableLocation(location)
        || location == NativeDungeonFamilies.Caves.Location || location == NativeDungeonFamilies.Hell.Location;
}
