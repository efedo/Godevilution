using Devilution.Protocol;

namespace Devilution.Client.Acceptance;

/** A Caves frame has no compatibility art exemptions; loading readiness is checked by the bounded floor stage. */
internal static class NativeCavesArtEvidence
{
    internal static bool IsCaves(uint level) => NativeDungeonFamilies.Caves.Contains(level);
    internal static bool RequiresCompleteArt(uint level) => PresentationAssets.NativeDungeonArtScope.RequiresCompleteEvidence(level);
    internal static uint FirstMonsterEvidenceDepth(uint firstFightDepth, bool includeEarlierFamilies)
        => includeEarlierFamilies ? firstFightDepth : Math.Max(firstFightDepth, (uint)NativeDungeonFamilies.Caves.FirstDepth);
    internal static void RequireObject(uint level, uint entity, uint type, bool native, bool fallback, bool onScreen)
    {
        if (RequiresCompleteArt(level) && onScreen && (!native || fallback))
            throw new InvalidOperationException($"{NativeDungeonFamilies.Location(level)} object {entity}, native type {type}, on L{level} used a placeholder or fallback.");
    }
    internal static bool MatchesScene(uint level, string? location)
        => location == NativeDungeonFamilies.Location(level);
}
