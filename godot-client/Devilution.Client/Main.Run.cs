using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

/** Hold-to-run: the Run binding makes every walk run when the host allows it; scripted runs never run. */
public partial class Main
{
    private bool? runScripted;
    private readonly ClientRunEdge runEdge = new();
    // The player's last target walk; any other command clears it.
    private MoveRequested? runWalk;

    // The windowed Classic capture (Acceptance.ClassicCapturePlan.Phase) presses the Run key for real, so it may run.
    private bool RunActive => ClientRun.Active(client?.RunAllowed == true, clientBindings.Held(ClientAction.Run),
        runScripted ??= System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE") is { Length: > 0 } phase
            && phase != Acceptance.ClassicCapturePlan.Phase);

    private void RememberRunWalk(Command command, bool automaticInput)
        => runWalk = !automaticInput && command.MoveRequested is { TargetCell: true } walk ? walk.Clone() : null;

    /** A run-key press or release mid-walk sends the walk once more, so the new speed applies to the rest of the path. */
    private void ReissueWalkOnRunEdge()
    {
        // A resent walk would replace a cast that is waiting for the hero to stop.
        if (!runEdge.Observe(RunActive) || waitingCast is not null || model.Snapshot?.Players.FirstOrDefault() is not { } player) return;
        if (ClientRun.Reissue(runWalk, player.CurrentAction?.Kind == PlayerActionKind.Move, player.PositionX, player.PositionY) is { } walk)
            QueueIfConnected(walk);
    }
}
