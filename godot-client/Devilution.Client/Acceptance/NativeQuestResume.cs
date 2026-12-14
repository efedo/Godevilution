namespace Devilution.Client.Acceptance;

/** Compares a fresh quest host with its saved checkpoint before any input, naming every value that differs. */
internal static class NativeQuestResume
{
    internal sealed record Value(string Name, object? Saved, object? Restored);

    /** The fresh client has queued nothing, so its command cursor can only come from the admitted ServerHello. */
    internal static string? Differences(AcceptanceCommandBoundary.Observation boundary, ulong? restoredSequence,
        ulong savedSequence, IEnumerable<Value> values)
    {
        var changed = values.Where(value => !Equals(value.Saved, value.Restored))
            .Select(value => $"{value.Name} saved={value.Saved}, restored={value.Restored}").ToList();
        if (!AcceptanceCommandBoundary.MatchesColdResume(boundary, restoredSequence, savedSequence))
            changed.Add($"command cursor saved={savedSequence}, restored={restoredSequence?.ToString() ?? "none"} ({boundary.Describe()})");
        return changed.Count == 0 ? null : string.Join("; ", changed);
    }
}
