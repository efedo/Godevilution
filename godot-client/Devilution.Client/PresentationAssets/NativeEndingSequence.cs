namespace Devilution.Client.PresentationAssets;

/** Keep victory pending until the save or multiplayer hero handoff is acknowledged. */
internal sealed class NativeEndingSequence
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);
    private DateTimeOffset retryAt;

    public bool Pending { get; private set; }
    public void Observe(bool ending) => Pending |= ending;

    public bool CanPrepare(DateTimeOffset now) => Pending && now >= retryAt;

    public async Task<NativeMovieStep[]> PrepareAsync(uint classId, Func<Task> persist, DateTimeOffset now)
    {
        try {
            await persist();
        } catch {
            retryAt = now + RetryDelay;
            throw;
        }
        Pending = false;
        return NativeMoviePrograms.Ending(classId);
    }
}
