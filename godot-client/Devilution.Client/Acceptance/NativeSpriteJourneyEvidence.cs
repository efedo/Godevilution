using Devilution.Client.PresentationAssets;

namespace Devilution.Client.Acceptance;

public sealed record NativeSpriteLevelEvidence(uint LevelId, int Entities, int NativeDraws, int Fallbacks);

/** Continuous real draw evidence: a single on-screen marker fallback latches failure. */
public sealed class NativeSpriteJourneyEvidence(string kind)
{
    private readonly Dictionary<uint, HashSet<uint>> expected = [];
    private readonly Dictionary<uint, HashSet<uint>> drawn = [];
    private readonly Dictionary<uint, HashSet<uint>> fallback = [];
    private string? failure;
    public IReadOnlyList<uint> ExpectedLevels => expected.Keys.Order().ToArray();
    /** Observe an on-screen published sprite independently of its draw callback, so zero draws cannot pass. */
    public void ExpectDraw(uint level, uint entity)
    {
        if (!expected.TryGetValue(level, out var entities)) expected.Add(level, entities = []);
        entities.Add(entity);
    }
    public void Observe(IReadOnlyList<NativeSpriteDrawObservation> observations, string? iconFailure = null)
    {
        failure ??= iconFailure;
        for (var i = 0; i < observations.Count; i++) {
            Observe(observations[i]);
        }
    }
    public void Observe(NativeSpriteDrawObservation row)
    {
        if (!row.OnScreen) return;
        var set = row.Native ? drawn : fallback;
        if (!set.TryGetValue(row.LevelId, out var entities)) set.Add(row.LevelId, entities = []);
        entities.Add(row.EntityId);
        if (!row.Native) failure ??= $"Native {kind} fallback on L{row.LevelId}, entity {row.EntityId}, graphic {row.Graphic}: {row.Diagnostic}";
    }
    /** Object draw rows are emitted only for intersecting raster/fallback bounds; an offscreen anchor does not exclude them. */
    public void ObserveObjectDraw(ulong tick, uint entity, uint type, uint presentedLevel, bool native, bool genericFallback, string? diagnostic)
        => ObserveObjectDraw(tick, entity, type, presentedLevel, presentedLevel, native, genericFallback, diagnostic);

    /** Level zero on the object is a compatibility wildcard, not its render destination. Town itself is presented level zero. */
    public void ObserveObjectDraw(ulong tick, uint entity, uint type, uint sourceLevel, uint presentedLevel,
        bool native, bool genericFallback, string? diagnostic)
    {
        if (presentedLevel != 0 && !NativeDungeonArtScope.Contains(presentedLevel)) return;
        Observe(new NativeSpriteDrawObservation(tick, entity, presentedLevel, (int)type, native && !genericFallback, true, diagnostic));
    }
    public void ThrowIfFailed() { if (failure is not null) throw new InvalidOperationException(failure); }
    public IReadOnlyList<NativeSpriteLevelEvidence> Capture(bool requireAny = false)
    {
        ThrowIfFailed();
        foreach (var level in expected.Keys)
            if (drawn.GetValueOrDefault(level)?.Count is not > 0)
                throw new InvalidOperationException($"No native {kind} draws were observed on L{level}, despite an on-screen published {kind}.");
        if (requireAny && drawn.Count == 0) throw new InvalidOperationException($"No native {kind} draws were observed during the journey.");
        return drawn.Keys.Union(fallback.Keys).Order().Select(l => new NativeSpriteLevelEvidence(l,
            drawn.GetValueOrDefault(l)?.Count ?? 0, drawn.GetValueOrDefault(l)?.Count ?? 0, fallback.GetValueOrDefault(l)?.Count ?? 0)).ToArray();
    }
}
