using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/**
 * Hold-to-run, a Godevilution addition: while the Run binding is held, every walk the player sends asks the host to
 * run (half the walk ticks per step). Hosts that refuse running, and scripted runs, never get the flag.
 */
public static class ClientRun
{
    public static bool Active(bool allowed, bool held, bool scripted) => allowed && held && !scripted;

    /** Sets or clears the run flag on a walk; other commands are left alone. */
    public static Command Apply(Command command, bool active)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.MoveRequested is { } move) move.Run = active;
        return command;
    }

    /**
     * The walk to send again when the run key is pressed or released mid-walk, so the speed changes on the path:
     * the player's last target walk, while a step is under way and the target is not reached yet.
     */
    public static Command? Reissue(MoveRequested? lastTargetWalk, bool walking, int x, int y)
        => lastTargetWalk is { TargetCell: true } walk && walking && (walk.TargetX, walk.TargetY) != (x, y)
            ? new Command { MoveRequested = new MoveRequested {
                TargetCell = true, TargetX = walk.TargetX, TargetY = walk.TargetY, FollowPath = walk.FollowPath,
            } }
            : null;
}

/** Run-key edges: one per press or release; the first observation is not an edge. */
public sealed class ClientRunEdge
{
    private bool? last;

    public bool Observe(bool active)
    {
        var edge = last is { } previous && previous != active;
        last = active;
        return edge;
    }
}
