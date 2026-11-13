using Devilution.Client.PresentationAssets;

namespace Devilution.Client.Acceptance;

internal sealed record NativeMonsterFloorEvidence(uint LevelId, int Entities, int NativeDraws, int Fallbacks, uint[] NativeTypes, uint[] ExemptedTypes);

/** A fight must have real native canvas evidence; a nearby square cannot silently pass on another monster's sprite. */
internal sealed class NativeMonsterJourneyEvidence
{
    private sealed class Floor
    {
        public HashSet<uint> Entities { get; } = [];
        public HashSet<uint> Types { get; } = [];
        public HashSet<uint> ExemptedEntities { get; } = [];
        public HashSet<uint> ExemptedTypes { get; } = [];
        public int Draws;
    }
    private readonly Dictionary<uint, Floor> floors = [];
    internal bool Observe(uint level, uint target, ulong minimumTick, IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        var found = false;
        foreach (var draw in draws) {
            if (draw.Corpse || draw.LevelId != level || draw.SnapshotTick < minimumTick || !draw.AnchorInsideViewport) continue;
            // The original archive has no Worm sheets; native never spawns these types.
            // Do not label their allowed fallback as native drawing evidence.
            if (draw.NativeMonsterType is >= 56 and <= 59) {
                if (draw.EntityId == target) {
                    if (!floors.TryGetValue(level, out var exempted)) floors.Add(level, exempted = new());
                    exempted.ExemptedEntities.Add(draw.EntityId); exempted.ExemptedTypes.Add(draw.NativeMonsterType.Value);
                    found = true;
                }
                continue;
            }
            if (!draw.NativeArt || draw.GenericFallback || draw.NativeMonsterType is null || string.IsNullOrEmpty(draw.AtlasPath))
                throw new InvalidOperationException($"Native monster {draw.EntityId} type {draw.NativeMonsterType} on L{level} fell back to a square: {draw.Diagnostic}");
            if (!floors.TryGetValue(level, out var floor)) floors.Add(level, floor = new());
            floor.Entities.Add(draw.EntityId); floor.Types.Add(draw.NativeMonsterType.Value); floor.Draws++;
            found |= draw.EntityId == target;
        }
        return found;
    }
    internal NativeMonsterFloorEvidence[] Capture(uint first, uint last)
    {
        if (first is < 1 or > 8 || last < first || last > 8) throw new InvalidOperationException("Native monster art evidence has an invalid floor range.");
        for (var level = first; level <= last; level++)
            if (!floors.TryGetValue(level, out var floor) || floor.Entities.Count == 0 && floor.ExemptedEntities.Count == 0)
                throw new InvalidOperationException($"L{level} has no native monster fight draw evidence.");
        return floors.OrderBy(pair => pair.Key).Select(pair => new NativeMonsterFloorEvidence(pair.Key,
            pair.Value.Entities.Union(pair.Value.ExemptedEntities).Count(), pair.Value.Draws, 0, pair.Value.Types.Order().ToArray(),
            pair.Value.ExemptedTypes.Order().ToArray())).ToArray();
    }
}
