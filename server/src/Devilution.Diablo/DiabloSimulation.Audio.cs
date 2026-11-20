namespace Devilution.Diablo;

public sealed partial class DiabloSimulation
{
    /** A replay of an older command log uses the combat stream recorded by that host. */
    public void UseLegacySoundRandomForReplay() => UseSoundRandomForReplay(0);

    public void UseSoundRandomForReplay(uint version)
    {
        combatCommands.SoundRandomReplayVersion = version;
        worldCommands.SoundRandomReplayVersion = version;
    }

    private IReadOnlyList<DiabloDirectedGameplayEvent> CollectDirectedNativeDialogue(
        IReadOnlyList<DiabloDirectedGameplayEvent> events)
    {
        if (WorldState.NativeAudio is not null && DialogueMessages is not null) {
            foreach (var delivery in events)
                if (delivery.Event.Kind == DiabloGameplayEventKind.Dialogue)
                    CollectNativeDialogue(delivery.Recipient, [delivery.Event]);
        }
        return events;
    }

    private AuthoritativeDialogueMessage? ResolveDialogueMessage(int messageId, int? townerId)
    {
        if (DialogueMessages?.TryGet(messageId, out var message) == true) return message;
        return townerId is { } resident ? DiabloNativeAudioCatalog.TownerGreeting(resident, messageId) : null;
    }

    private DiabloWorldIntentResult SupplyTownerGreetingText(DiabloWorldIntentResult result, int? townerId)
    {
        // The authored catalog can override the native greeting. Only fill the missing presentation text.
        if (townerId is { } resident && result.Events is [var dialogue] && dialogue.Kind == DiabloGameplayEventKind.Dialogue
            && string.IsNullOrEmpty(dialogue.Text) && DialogueMessages?.TryGet(dialogue.MessageId, out _) != true
            && DiabloNativeAudioCatalog.TownerGreeting(resident, dialogue.MessageId) is { } message)
            return result with { Events = [dialogue with { Text = message.Text }] };
        return result;
    }

    /** Native InitQTextMsg routes speech to the participant receiving the dialogue. */
    private void CollectNativeDialogue(AuthoritativePlayerState player, IEnumerable<DiabloGameplayEvent> events,
        int? townerId = null)
    {
        if (WorldState.NativeAudio is not { } audio)
            return;
        var recipient = player.EntityId;
        foreach (var dialogue in events) {
            if (dialogue.Kind != DiabloGameplayEventKind.Dialogue
                || ResolveDialogueMessage(dialogue.MessageId, townerId) is not { } message)
                continue;

            var source = dialogue.SourceEntityId == 0 ? recipient : dialogue.SourceEntityId;
            if (!audio.IsNewDialogue(recipient, source, dialogue.MessageId))
                continue;
            var x = player.PositionX;
            var y = player.PositionY;
            if (WorldState.Objects.TryGetValue(source, out var obj) && obj.LevelId == player.LevelId) {
                x = obj.PositionX;
                y = obj.PositionY;
            } else if (WorldState.CombatTargets.TryGetValue(source, out var target) && target.LevelId == player.LevelId) {
                x = target.PositionX;
                y = target.PositionY;
            } else if (townerId is { } id && TownerGreetings is { } greetings
                && greetings.TryGet(id, out var greeting)) {
                x = greeting.PositionX;
                y = greeting.PositionY;
            }
            WorldState.PlayNativeEffect(DiabloNativeAudioCatalog.Dialogue(message.Symbol, player.CharacterClassId),
                player.LevelId, x, y, source, recipient);
        }
    }
}
