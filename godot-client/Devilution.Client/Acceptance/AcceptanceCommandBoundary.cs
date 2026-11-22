using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** A drained transport ledger can precede main-thread admission of its receipt and snapshot. */
internal static class AcceptanceCommandBoundary
{
    internal static bool QueuedCommandMatchesIntent(ulong queuedSequence, ulong queuedIntentSequence, ulong expectedSequence)
        => AuthoritativeCommandOutcome.IsQueuedForIntent(queuedSequence, queuedIntentSequence, expectedSequence);

    internal static void RequireExpectedQueuedIntent(ulong queuedSequence, ulong queuedIntentSequence,
        ulong expectedSequence, string context)
    {
        if (queuedSequence > expectedSequence && !QueuedCommandMatchesIntent(queuedSequence, queuedIntentSequence, expectedSequence))
            throw new InvalidOperationException($"An unexpected command overtook {context} sequence {expectedSequence}; queued={queuedSequence}, intent={queuedIntentSequence}.");
    }

    /** A carried-item cursor can turn a world click into a drop; its receipt cannot prove an opening. */
    internal static void RequireWorldInteraction(ulong previousSequence, ulong queuedSequence,
        Command.IntentOneofCase intent, uint queuedEntityId, uint expectedEntityId, string context,
        Command.IntentOneofCase expectedIntent = Command.IntentOneofCase.OperateObjectRequested)
    {
        var kind = expectedIntent == Command.IntentOneofCase.PickupWorldItemRequested ? "item" : "object";
        if (queuedSequence <= previousSequence || intent != expectedIntent
            || queuedEntityId != expectedEntityId || expectedEntityId == 0)
            throw new InvalidOperationException($"{context}: queued {intent} for {kind} {queuedEntityId}, "
                + $"expected {expectedIntent} for {kind} {expectedEntityId}; "
                + $"previousSequence={previousSequence}, queuedSequence={queuedSequence}.");
    }

    internal readonly record struct QueuedCommandObservation(Observation Boundary, Command.IntentOneofCase Intent, uint TargetEntityId);

    /** Knockback can make the ordinary click approach first; only its exact world interaction completes this wait. */
    internal static async Task WaitForWorldInteractionAsync(Func<QueuedCommandObservation> observe, Func<Task> nextFrame,
        Func<Observation, bool> expired, ulong previousSequence, uint expectedEntityId, string context,
        Command.IntentOneofCase expectedIntent = Command.IntentOneofCase.OperateObjectRequested)
    {
        while (true) {
            var queued = observe();
            var state = queued.Boundary;
            RequireAlive(state, context);
            if (state.LastQueuedSequence > previousSequence && queued.Intent != Command.IntentOneofCase.MoveRequested) {
                RequireWorldInteraction(previousSequence, state.LastQueuedSequence, queued.Intent,
                    queued.TargetEntityId, expectedEntityId, context, expectedIntent);
                return;
            }
            if (expired(state)) {
                var kind = expectedIntent == Command.IntentOneofCase.PickupWorldItemRequested ? "item" : "object";
                throw new InvalidOperationException($"{context} timed out waiting for {expectedIntent} for {kind} {expectedEntityId}; "
                    + $"intent={queued.Intent}, {kind}={queued.TargetEntityId}; {state.Describe()}.");
            }
            await nextFrame();
        }
    }

    // Callers retain their success/rejection rules and player-settlement checks.
    internal static bool HasLatestAppliedReceipt(ulong snapshotTick, CommandResult? receipt, ulong lastQueuedSequence)
        => receipt is {ClientSequence: > 0} && receipt.ClientSequence == lastQueuedSequence
            && snapshotTick >= receipt.AppliedTick;

    /** Exact input admission, independent of action settlement; the model validates the sent command's receipt. */
    internal static bool CommandApplied(Observation state, ulong queuedIntentSequence, ulong expectedSequence,
        bool commandWasApplied, string context)
    {
        if (state.Snapshot is null) return false;
        RequireExpectedQueuedIntent(state.LastQueuedSequence, queuedIntentSequence, expectedSequence, context);
        var result = state.Receipt;
        if (result is null || result.ClientSequence < expectedSequence) return false;
        if (!AuthoritativeCommandOutcome.IsForIntent(result, state.ReceiptIntentSequence, expectedSequence)
            || !QueuedCommandMatchesIntent(state.LastQueuedSequence, queuedIntentSequence, expectedSequence))
            throw new InvalidOperationException($"{context} did not produce exact sequence {expectedSequence}; "
                + $"receipt={result.ClientSequence}, queued={state.LastQueuedSequence}.");
        // Rescheduled is success only with the model's matching sent-command evidence and bounded UI tolerance.
        if (!commandWasApplied)
            throw new InvalidOperationException($"{context} sequence {expectedSequence} was {result.Status}/{result.RejectReason}.");
        if (state.PendingCount != 0 || state.Snapshot.Tick < result.AppliedTick) return false;
        RequireAlive(state, context);
        return true;
    }

    /** Real potion input can admit another command; plan or operate only from its settled snapshot. */
    internal static async Task PrepareObjectAsync(Func<Task> waitForBoundary, Func<Task> heal)
    {
        await waitForBoundary();
        await heal();
        await waitForBoundary();
    }

    internal static void RequireAlive(Observation state, string context)
    {
        if (state.Player is { Life: <= 0 })
            throw new InvalidOperationException($"{context}: the character died; {state.Describe()}.");
    }

    /** The fresh client's queue is empty. Its resumable cursor comes from the admitted ServerHello. */
    internal static bool MatchesColdResume(Observation state, ulong? restoredSequence, ulong checkpointSequence)
        => state.LastQueuedSequence == 0 && state.CommandsAdmitted && restoredSequence == checkpointSequence;

    /** A rejected movement can precede death; it must not wait forever for Stand. */
    internal static bool CommandSettled(Observation state, ulong sequence, string context)
    {
        RequireAlive(state, context);
        return (state.LastQueuedSequence == sequence || AuthoritativeCommandOutcome.IsForIntent(state.Receipt,
                state.ReceiptIntentSequence, sequence)) && state.CommandsAdmitted && state.PlayerSettled;
    }

    /** Keeps command admission separate from animation settlement: native quick-use can run during an action. */
    internal readonly record struct Observation(Snapshot? Snapshot, CommandResult? Receipt, ulong LastQueuedSequence, int PendingCount,
        ulong ReceiptIntentSequence = 0)
    {
        internal PlayerSnapshot? Player => Snapshot?.ParticipantCount == 1 ? Snapshot.Players[0] : null;
        internal bool CommandsAdmitted => Snapshot is not null && PendingCount == 0
            && (LastQueuedSequence == 0 ? Receipt is null : HasLatestAppliedReceipt(Snapshot.Tick, Receipt, LastQueuedSequence));
        internal bool PlayerSettled => Player is { } player && AuthoritativePlayerSettlement.IsSettled(player, PendingCount);
        internal string Describe()
            => $"queued={LastQueuedSequence}, receipt={Receipt?.ClientSequence}/{Receipt?.AppliedTick}/{Receipt?.Status}/{Receipt?.RejectReason}, "
                + $"snapshotTick={Snapshot?.Tick}, pending={PendingCount}, level={Player?.LevelId}, "
                + $"position=({Player?.PositionX},{Player?.PositionY}), life={Player?.Life}, mode={Player?.CombatMode}, "
                + $"action={Player?.CurrentAction?.Kind}, walkPending={Player?.NativeWalkPathPending}";
    }

    /** Cancellation can finish on the route trigger while its real UI input is being revealed. */
    internal static async Task<bool> ArrivedAfterTravelCancellationAsync(Func<Task> cancelTravel,
        Func<Task> waitForBoundary, Func<Observation> observe, uint destinationLevel)
    {
        await cancelTravel();
        await waitForBoundary();
        return observe().Player?.LevelId == destinationLevel;
    }

    /** Polls the live boundary; the caller supplies the existing tick/wall budget and real frame pump. */
    internal static async Task WaitAsync(Func<Observation> observe, Func<Task> nextFrame,
        Func<Observation, bool> expired, string context, bool settlePlayer = true)
    {
        while (true) {
            var state = observe();
            RequireAlive(state, context);
            if (state.PendingCount < 0)
                throw new InvalidOperationException($"{context} has an invalid player boundary; {state.Describe()}.");
            if (state.CommandsAdmitted && (!settlePlayer || state.PlayerSettled))
                return;
            if (expired(state))
                throw new InvalidOperationException($"{context} timed out waiting for the client command boundary to settle; {state.Describe()}.");
            await nextFrame();
        }
    }
}
