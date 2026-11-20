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
    private const int MaximumAncestors = 256;
    public const string ConflictMessage = "This multiplayer hero has conflicting saved progress. Both copies were kept.";

    public MultiplayerHeroProgress CompareIncoming(MultiplayerHeroHistory incoming)
    {
        if (Head == incoming.Head) return MultiplayerHeroProgress.Same;
        if (Ancestors.Contains(incoming.Head)) return MultiplayerHeroProgress.Earlier;
        if (incoming.Ancestors.Contains(Head)) return MultiplayerHeroProgress.Later;
        return MultiplayerHeroProgress.Conflict;
    }

    public IReadOnlyList<string> ChildAncestors() => [Head, .. Ancestors.Take(MaximumAncestors - 1)];

    public bool IsValid() => LocalMultiplayerHeroCheckpoint.IsDigest(Head)
        && ValidAncestors(Ancestors) && !Ancestors.Contains(Head);

    internal static bool ValidAncestors(IReadOnlyList<string>? ancestors)
        => ancestors is { Count: <= MaximumAncestors } && ancestors.All(LocalMultiplayerHeroCheckpoint.IsDigest)
            && ancestors.Distinct(StringComparer.Ordinal).Count() == ancestors.Count;
}
