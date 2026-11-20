namespace Devilution.Protocol;

public enum MultiplayerHeroProgress
{
    Same,
    Earlier,
    Later,
    Conflict,
}

/** Content-based commits shared by roster handoffs and local recovery saves. */
public sealed record MultiplayerHeroHistory(string Head, IReadOnlyList<string> Ancestors)
{
    internal const int RecentAncestorLimit = 256;
    internal const int AncestorJsonBytes = 67; // One SHA-256 string and its JSON punctuation.
    private const int SavedAncestorLimit = 4096;
    // Accept older receipts that stored as many ancestors as would fit in the envelope.
    private const int MaximumAncestors = AuthoritativeProtocolLimits.MaximumEnvelopeBytes / AncestorJsonBytes;
    public const string ConflictMessage = "This multiplayer hero has conflicting saved progress. Both copies were kept.";

    public MultiplayerHeroProgress CompareIncoming(MultiplayerHeroHistory incoming)
    {
        if (Head == incoming.Head) return MultiplayerHeroProgress.Same;
        if (Ancestors.Contains(incoming.Head)) return MultiplayerHeroProgress.Earlier;
        if (incoming.Ancestors.Contains(Head)) return MultiplayerHeroProgress.Later;
        return MultiplayerHeroProgress.Conflict;
    }

    public IReadOnlyList<string> ChildAncestors()
        => [Head, .. KeepRecentAndAnchor(Ancestors, SavedAncestorLimit - 1)];

    internal static IReadOnlyList<string> KeepRecentAndAnchor(IReadOnlyList<string> ancestors, int limit)
    {
        if (ancestors.Count <= limit) return ancestors;
        if (limit <= 1) return ancestors.Take(limit).ToArray();
        // Keep the oldest known checkpoint as well as the newest links, including the immediate parent.
        return [.. ancestors.Take(limit - 1), ancestors[^1]];
    }

    public MultiplayerHeroHistory WithEarlierAncestors(IReadOnlyList<string>? earlier)
    {
        if (earlier is not { Count: > 0 }) return this;
        if (earlier.Count > MaximumAncestors - Ancestors.Count)
            throw new InvalidDataException("The multiplayer hero history exceeds the handoff size limit.");
        var extended = this with { Ancestors = [.. Ancestors, .. earlier] };
        if (!extended.IsValid())
            throw new InvalidDataException("The multiplayer hero history contains invalid ancestors.");
        return extended;
    }

    public bool IsValid() => LocalMultiplayerHeroCheckpoint.IsDigest(Head)
        && ValidAncestors(Ancestors) && !Ancestors.Contains(Head);

    internal static bool ValidAncestors(IReadOnlyList<string>? ancestors, int limit = MaximumAncestors)
        => ancestors is not null && ancestors.Count <= limit && ancestors.All(LocalMultiplayerHeroCheckpoint.IsDigest)
            && ancestors.Distinct(StringComparer.Ordinal).Count() == ancestors.Count;
}
