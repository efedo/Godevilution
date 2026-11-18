using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Withdrawal owns a fresh manual move after stopping the client route; an old accepted long walk is not its receipt. */
internal static class NativePackWithdrawal
{
    internal readonly record struct Observation(AcceptanceCommandBoundary.Observation Boundary, Command.IntentOneofCase Intent, ulong IntentSequence = 0);

    internal static bool NeedsServerStop(PlayerSnapshot player)
        => player.Life > 0 && (player.CurrentAction?.Kind == PlayerActionKind.Move || player.NativeWalkPathPending);

    /** NativeSceneViewport can project a cleared tile into the HUD while the walking camera advances. */
    internal static (int X, int Y) VisiblePoint((int X, int Y)? cleared, (int X, int Y) future,
        Func<(int X, int Y), bool> insideWorld)
    {
        if (cleared is { } target && insideWorld(target)) return target;
        if (insideWorld(future)) return future;
        throw new InvalidOperationException($"Native pack withdrawal stop tile ({future.X},{future.Y}) is outside the world controls.");
    }

    internal static async Task<ulong?> QueueAsync(Func<Observation> observe, Func<Task> stopClientTravel,
        Func<bool, Task<ulong>> click, Func<Task> nextFrame)
    {
        var origin = observe().Boundary.Player?.LevelId;
        await stopClientTravel();
        for (var attempt = 0; attempt < 3; attempt++) {
            var initial = observe().Boundary;
            AcceptanceCommandBoundary.RequireAlive(initial, "Native pack withdrawal");
            if (initial.Player?.LevelId != origin || initial.CommandsAdmitted && initial.PlayerSettled) return null;
            var beforePress = await click(attempt != 0); // Returns the cursor captured after hover, immediately before pressing.
            for (var frame = 0; frame < 4; frame++) {
                var current = observe(); var state = current.Boundary;
                AcceptanceCommandBoundary.RequireAlive(state, "Native pack withdrawal");
                if (state.Player?.LevelId != origin) return null;
                if (state.LastQueuedSequence > beforePress) {
                    if (current.Intent != Command.IntentOneofCase.MoveRequested)
                        throw new InvalidOperationException($"Native pack withdrawal queued {current.Intent} instead of movement; {state.Describe()}.");
                    var expectedIntent = checked(beforePress + 1);
                    if (current.IntentSequence != 0 ? current.IntentSequence != expectedIntent : state.LastQueuedSequence != expectedIntent)
                        break; // A retry of the old route is still not this manual click. Re-observe and click the stop tile.
                    return expectedIntent;
                }
                if (state.CommandsAdmitted && state.PlayerSettled) return null;
                if (frame < 3) await nextFrame();
            }
            // GUI capture or a delayed input cycle must not abandon a server-owned long walk.
            // Retry on the visible reserved player tile, not the off-screen cleared point.
        }
        throw new InvalidOperationException($"Native pack withdrawal failed to queue movement after 3 real clicks; {observe().Boundary.Describe()}.");
    }
}
