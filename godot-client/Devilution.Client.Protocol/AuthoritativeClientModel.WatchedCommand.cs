using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** One command whose own result a presenter waits for, even when a later result supersedes LastCommandResult. */
public sealed partial class AuthoritativeClientModel
{
    private ulong watchedCommandSequence;
    private CommandResult? watchedCommandResult;

    /** Starts waiting for the result of this client sequence; 0 stops waiting. */
    public void WatchCommandResult(ulong clientSequence)
    {
        watchedCommandSequence = clientSequence;
        watchedCommandResult = null;
    }

    /** The watched command's final result once it has arrived, which also ends the watch. */
    public CommandResult? TakeWatchedCommandResult()
    {
        var result = watchedCommandResult;
        if (result is not null) watchedCommandSequence = 0;
        watchedCommandResult = null;
        return result;
    }

    private void RemapWatchedCommand(AuthoritativeCommandRetry retry)
    {
        if (watchedCommandSequence != 0 && watchedCommandSequence == retry.PreviousSequence)
            watchedCommandSequence = retry.ClientSequence;
    }

    private void ObserveWatchedCommandResult(CommandResult result)
    {
        if (watchedCommandSequence != 0 && result.ClientSequence == watchedCommandSequence && watchedCommandResult is null)
            watchedCommandResult = result.Clone();
    }
}
