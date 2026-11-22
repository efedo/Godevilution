using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Healing is allowed during native actions; retain the action's receipt when a potion admits a newer one. */
internal static class NativeDeepCombatWait
{
    internal static async Task<CommandResult?> WaitAsync(Func<AcceptanceCommandBoundary.Observation> observe,
        Func<Task> nextFrame, Func<Task> heal, Func<PlayerSnapshot, bool> healingDue,
        Func<AcceptanceCommandBoundary.Observation, bool> expired, string context, ulong expectedIntent = 0,
        Func<Snapshot, bool>? reached = null, Action? afterHealing = null, Action? onAdmitted = null,
        Func<Snapshot, bool>? interrupt = null, Action<AcceptanceCommandBoundary.Observation>? consult = null,
        bool returnOnRejection = false)
    {
        CommandResult? actionReceipt = null;
        ulong? lastHealingAttempt = null;
        while (true) {
            var state = observe();
            AcceptanceCommandBoundary.RequireAlive(state, context);
            consult?.Invoke(state); // Observe even while receipt admission prevents another command.
            if (actionReceipt is null && expectedIntent != 0 && state.Snapshot is { } admitted
                && state.Receipt is { } receipt && admitted.Tick >= receipt.AppliedTick
                && AuthoritativeCommandOutcome.IsForIntent(receipt, state.ReceiptIntentSequence, expectedIntent))
                actionReceipt = receipt.Clone();
            if ((expectedIntent == 0 || actionReceipt is not null) && state.CommandsAdmitted) {
                onAdmitted?.Invoke();
                if (interrupt?.Invoke(state.Snapshot!) == true) return actionReceipt;
                if (state.Player is { } player && healingDue(player) && lastHealingAttempt != state.Snapshot!.Tick) {
                    // Readiness may win a deadline tie; starting another heal may not extend an expired wait.
                    if (expired(state))
                        throw new InvalidOperationException($"{context} timed out; expectedIntent={expectedIntent}; {state.Describe()}.");
                    lastHealingAttempt = state.Snapshot.Tick;
                    await heal();
                    var healed = observe();
                    AcceptanceCommandBoundary.RequireAlive(healed, context);
                    // A newly closed gap needs combat before an exhausted walking/potion guard can abort it.
                    if (healed.CommandsAdmitted && interrupt?.Invoke(healed.Snapshot!) == true) return actionReceipt;
                    afterHealing?.Invoke();
                    // Pump even if no potion was queued: an unchanged observation must not spin.
                    await nextFrame();
                    continue;
                }
                // A refused intent cannot start an action. Waiting for Stand can strand the bot in successive hit recoveries.
                if ((returnOnRejection && actionReceipt?.Status == CommandStatus.Rejected)
                    || (reached?.Invoke(state.Snapshot!) ?? state.PlayerSettled)) return actionReceipt;
            }
            if (expired(state))
                throw new InvalidOperationException($"{context} timed out; expectedIntent={expectedIntent}; {state.Describe()}.");
            await nextFrame();
        }
    }
}
