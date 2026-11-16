using Devilution.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

internal sealed record NativeMonsterFloorEvidence(uint LevelId, int Entities, int NativeDraws, int Fallbacks,
    uint[] NativeTypes, uint[] ExemptedTypes, int Kills, int NativeCorpseDraws);

/** Samples every presentation frame, including actions/death; a native corpse must belong to an observed kill. */
internal sealed class NativeMonsterJourneyEvidence
{
    private sealed class Floor
    {
        public HashSet<uint> Entities { get; } = [];
        public HashSet<uint> Types { get; } = [];
        public HashSet<uint> ExemptedEntities { get; } = [];
        public HashSet<uint> ExemptedTypes { get; } = [];
        public Dictionary<uint, uint?> LivingTypes { get; } = [];
        public HashSet<uint> Kills { get; } = [];
        public HashSet<uint> NativeCorpses { get; } = [];
        public int Draws, CorpseDraws;
    }
    private readonly Dictionary<uint, Floor> floors = [];
    private InvalidOperationException? failure;

    /** Called by _Process. Latch draw failures for the async journey instead of throwing out of a Godot callback. */
    internal void ObserveFrame(Snapshot? snapshot, IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        if (snapshot is null || snapshot.Players.Count == 0) return;
        ObserveFrame(snapshot.Players[0].LevelId, snapshot.Monsters, snapshot.Corpses, draws);
    }

    /** Borrows only these admitted collections for this call; retains primitive evidence, never mutable snapshot rows. */
    internal void ObserveFrame(uint level, IReadOnlyList<MonsterSnapshot> monsters, IReadOnlyList<CorpseSnapshot> corpses,
        IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        if (failure is not null || !NativeDungeonArtScope.Contains(level)) return;
        try {
            var floor = ForLevel(level);
            for (var index = 0; index < monsters.Count; index++) {
                var monster = monsters[index];
                if (!AuthoritativeLevelVisibility.IsVisible(monster.LevelId, level)) continue;
                if (monster.Alive) floor.LivingTypes[monster.EntityId] = monster.HasNativeMonsterType ? monster.NativeMonsterType : null;
                else if (floor.LivingTypes.ContainsKey(monster.EntityId)) RecordKill(level, monster.EntityId);
            }
            for (var index = 0; index < corpses.Count; index++) {
                var corpse = corpses[index];
                if (AuthoritativeLevelVisibility.IsVisible(corpse.LevelId, level) && floor.LivingTypes.ContainsKey(corpse.EntityId))
                    RecordKill(level, corpse.EntityId);
            }
            ObserveDraws(level, null, 0, draws);
        } catch (InvalidOperationException exception) {
            failure = exception;
        }
    }

    internal void ThrowIfFailed()
    {
        if (failure is not null) throw new InvalidOperationException(failure.Message, failure);
    }

    internal void RecordKill(uint level, uint entity)
    {
        var floor = ForLevel(level);
        if (IsExempt(floor, entity)) return;
        floor.Kills.Add(entity);
    }

    internal bool Observe(uint level, uint target, ulong minimumTick, IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        ThrowIfFailed();
        try { return ObserveDraws(level, target, minimumTick, draws); }
        catch (InvalidOperationException exception) { failure = exception; throw; }
    }

    private bool ObserveDraws(uint level, uint? target, ulong minimumTick, IReadOnlyList<NativeMonsterDrawObservation> draws)
    {
        var found = false;
        for (var index = 0; index < draws.Count; index++) {
            var draw = draws[index];
            if (draw.LevelId != level || draw.SnapshotTick < minimumTick || !draw.AnchorInsideViewport) continue;
            // The original archive has no Worm sheets; native never spawns these types.
            // Do not label their allowed fallback as native drawing evidence.
            if (draw.NativeMonsterType is >= 56 and <= 59 && !NativeCavesArtEvidence.RequiresCompleteArt(level)) {
                if (!draw.Corpse && draw.EntityId == target) {
                    var exempted = ForLevel(level);
                    exempted.ExemptedEntities.Add(draw.EntityId); exempted.ExemptedTypes.Add(draw.NativeMonsterType.Value);
                    found = true;
                }
                continue;
            }
            if (!draw.NativeArt || draw.GenericFallback || draw.NativeMonsterType is null || string.IsNullOrEmpty(draw.AtlasPath)
                || draw.Corpse && draw.Graphic != MonsterGraphic.Death)
                throw new InvalidOperationException($"Native monster {draw.EntityId} type {draw.NativeMonsterType} on L{level} "
                    + $"used a fallback or invalid {(draw.Corpse ? "corpse" : "square")} during {draw.Graphic} "
                    + $"at tick {draw.SnapshotTick}: {draw.Diagnostic}");
            var floor = ForLevel(level);
            if (draw.Corpse) {
                floor.NativeCorpses.Add(draw.EntityId); floor.CorpseDraws++;
            } else {
                floor.Entities.Add(draw.EntityId); floor.Types.Add(draw.NativeMonsterType.Value); floor.Draws++;
                found |= draw.EntityId == target;
            }
        }
        return found;
    }

    internal bool HasRequiredCorpseDraw(uint level)
    {
        ThrowIfFailed();
        return floors.TryGetValue(level, out var floor) && floor.Kills.IsSubsetOf(floor.NativeCorpses);
    }

    internal bool HasRequiredCorpseDraw(uint level, uint entity)
    {
        ThrowIfFailed();
        return floors.TryGetValue(level, out var floor) && (IsExempt(floor, entity)
            || floor.Kills.Contains(entity) && floor.NativeCorpses.Contains(entity));
    }

    private static bool IsExempt(Floor floor, uint entity) => floor.ExemptedEntities.Contains(entity)
        || floor.LivingTypes.TryGetValue(entity, out var type) && type is >= 56 and <= 59;

    internal NativeMonsterFloorEvidence[] Capture(uint first, uint last)
    {
        ThrowIfFailed();
        if (!NativeDungeonArtScope.Contains(first) || last < first || !NativeDungeonArtScope.Contains(last)) throw new InvalidOperationException("Native monster art evidence has an invalid floor range.");
        for (var level = first; level <= last; level++) {
            if (!floors.TryGetValue(level, out var floor) || floor.Entities.Count == 0 && floor.ExemptedEntities.Count == 0)
                throw new InvalidOperationException($"L{level} has no native monster fight draw evidence.");
        }
        foreach (var (level, floor) in floors)
            foreach (var entity in floor.Kills)
                if (!floor.NativeCorpses.Contains(entity))
                    throw new InvalidOperationException($"L{level} has no native Death corpse draw for killed monster {entity}.");
        return floors.Where(pair => pair.Value.Entities.Count != 0 || pair.Value.ExemptedEntities.Count != 0)
            .OrderBy(pair => pair.Key).Select(pair => new NativeMonsterFloorEvidence(pair.Key,
                pair.Value.Entities.Union(pair.Value.ExemptedEntities).Count(), pair.Value.Draws, 0, pair.Value.Types.Order().ToArray(),
                pair.Value.ExemptedTypes.Order().ToArray(), pair.Value.Kills.Count, pair.Value.CorpseDraws)).ToArray();
    }

    private Floor ForLevel(uint level)
    {
        if (!floors.TryGetValue(level, out var floor)) floors.Add(level, floor = new());
        return floor;
    }
}
