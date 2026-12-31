using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    // Main.Chat.cs ObserveTalkPanel: the talk panel is open, so held input does not repeat.
    private bool talkSuspendsHeldInput;

    private bool AuthorityBlocksGameplayInput
        => client is { SessionMenuRequestPending: true } or { SessionPaused: true };

    private void DriveAutomaticGameplayInput(double delta)
    {
        if (SessionMenuBlocksGameInput || AuthorityBlocksGameplayInput) return;
        UpdateWaitingCast();
        if (!talkSuspendsHeldInput) DriveHeldEntityAttack();
        TrySubmitPendingWorldInteraction();
        if (!talkSuspendsHeldInput) UpdateHeldWalk(delta);
        if (routeTravel.Next(model.Snapshot, model.LastCommandResult,
                client?.IsConnected == true, client?.PendingCommandCount ?? 0) is { } routeStep) {
            var sequence = Queue(routeStep, automaticInput: true);
            if (sequence != 0) routeTravel.Submitted(sequence, model.Snapshot!.Players.First());
        }
    }

    private void TrySubmitPendingWorldInteraction()
    {
        if (AuthorityBlocksGameplayInput || interactionTravel.Interaction is not { } interaction)
            return;
        var target = new Vector2I(interactionTravel.Target.X, interactionTravel.Target.Y);
        var player = model.Snapshot?.Players.FirstOrDefault();
        var command = interactionTravel.Next(model.Snapshot, model.LastCommandResult,
            client?.IsConnected == true, client?.PendingCommandCount ?? 0,
            IsPendingTargetPresent(target, interaction),
            player is not null && IsInteractionInRange(player, interaction, target));
        if (command is not null) {
            var sequence = Queue(command, automaticInput: true);
            if (sequence != 0 && interactionTravel.Active)
                interactionTravel.Submitted(sequence, player!);
        }
    }

    private void CancelTravel(string reason = "Travel cancelled.")
    {
        client?.CancelRetainedIntentRetries();
        routeTravel.Cancel(reason);
        interactionTravel.Cancel();
    }

    private void SelectTravelRoute(uint warpId)
    {
        CancelTravel();
        routeTravel.Start(model.Snapshot, warpId, client?.IsConnected == true);
    }

    private void SelectInteractionTravel(int x, int y, Command command)
    {
        CancelTravel("Travel cancelled by an interaction.");
        interactionTravel.Start(model.Snapshot, x, y, command, client?.IsConnected == true);
    }

    internal bool ObservedQueuedCommandMatchesIntent(ulong sequence)
        => AuthoritativeCommandOutcome.IsQueuedForIntent(ObservedLastQueuedSequence,
            ObservedLastQueuedIntentSequence, sequence);
}
