using Devilution.Client.PresentationAssets;

namespace Devilution.Client.Acceptance;

public sealed record NativeSpriteLevelEvidence(uint LevelId, int Entities, int NativeDraws, int Fallbacks);

/** Continuous real draw evidence: a single on-screen marker fallback latches failure. */
public sealed class NativeSpriteJourneyEvidence(string kind)
{
    private readonly Dictionary<uint, HashSet<uint>> drawn = [];
    private readonly Dictionary<uint, HashSet<uint>> fallback = [];
    private string? failure;
    public void Observe(IReadOnlyList<NativeSpriteDrawObservation> observations, string? iconFailure = null)
    {
        failure ??= iconFailure;
        for (var i = 0; i < observations.Count; i++) {
            var row = observations[i]; if (!row.OnScreen) continue;
            var set = row.Native ? drawn : fallback;
            if (!set.TryGetValue(row.LevelId, out var entities)) set.Add(row.LevelId, entities = []);
            entities.Add(row.EntityId);
            if (!row.Native) failure ??= $"Native {kind} fallback on L{row.LevelId}, entity {row.EntityId}, graphic {row.Graphic}: {row.Diagnostic}";
        }
    }
    public void ThrowIfFailed() { if (failure is not null) throw new InvalidOperationException(failure); }
    public IReadOnlyList<NativeSpriteLevelEvidence> Capture(bool requireAny = false)
    {
        ThrowIfFailed();
        if (requireAny && drawn.Count == 0) throw new InvalidOperationException($"No native {kind} draws were observed during the journey.");
        return drawn.Keys.Union(fallback.Keys).Order().Select(l => new NativeSpriteLevelEvidence(l,
            drawn.GetValueOrDefault(l)?.Count ?? 0, drawn.GetValueOrDefault(l)?.Count ?? 0, fallback.GetValueOrDefault(l)?.Count ?? 0)).ToArray();
    }
}
