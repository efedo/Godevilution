namespace Devilution.Diablo;

public sealed partial class DiabloSimulation
{
    internal const uint NativeSeededRollReplayVersion = 7;
    private const uint NativeDiabloReplayVersion = 8;
    private const uint NativeBannerReplayVersion = 9;
    /** Wirt's SpawnBoy offer and Griswold's premium items. */
    internal const uint NativeTownVendorReplayVersion = 10;
    /** Set-level routes arrive beside an occupied tile instead of refusing. */
    internal const uint SetLevelArrivalReplayVersion = 11;
    /** Floor pickups fill the backpack in native FindSlotForItem order. */
    internal const uint NativePickupPlacementReplayVersion = 12;
    /**
     * Floor pickups try an empty weapon hand and the belt first or go to the cursor on request, the cursor item can be
     * placed and is never discarded. Stable-catalog items with an item level and monster drops roll their affixes with the
     * native dice, applying the prefix before the suffix is chosen. Deaths count toward each player's monster history.
     * The wallet is the sum of the backpack's gold piles. A death updates its pack at once.
     */
    internal const uint NativeAutoGetItemReplayVersion = 13;

    internal static bool UsesRecordedItemRolls(DiabloGameVariant variant, uint? version)
        => variant == DiabloGameVariant.Hellfire || version is < NativeSeededRollReplayVersion;

    internal static bool UsesPercentAffixRolls(uint? version) => version is < NativeAutoGetItemReplayVersion;

    /** A replay of an older command log uses the combat stream recorded by that host. */
    public void UseLegacySoundRandomForReplay() => UseSoundRandomForReplay(0);

    public void UseSoundRandomForReplay(uint version)
    {
        combatCommands.SoundRandomReplayVersion = version;
        worldCommands.SoundRandomReplayVersion = version;
        WorldState.UseNativeDiabloRules = version >= NativeDiabloReplayVersion;
        WorldState.UseNativeBannerRules = version >= NativeBannerReplayVersion;
        storeCommands.UseNativeTownVendorStock = version >= NativeTownVendorReplayVersion;
        storeCommands.UseNativeItemMoveRules = version >= NativeTownVendorReplayVersion;
        storeCommands.PlacesHeldItem = version >= NativeAutoGetItemReplayVersion;
        storeCommands.KeepsGoldInPiles = version >= NativeAutoGetItemReplayVersion;
        monsterSpawnPlanner = monsterSpawnPlanner?.WithItemRolls(CombatRules.GameVariant, version);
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

    /** Native InitQTextMsg routes speech to the participant receiving the dialogue. */
    private void CollectNativeDialogue(AuthoritativePlayerState player, IEnumerable<DiabloGameplayEvent> events,
        int? townerId = null)
    {
        if (WorldState.NativeAudio is not { } audio || DialogueMessages is null)
            return;
        var recipient = player.EntityId;
        foreach (var dialogue in events) {
            // Events with their own text (shrines, objects.cpp InitDiabloMsg) use EMSG numbering and have no speech.
            if (dialogue.Kind != DiabloGameplayEventKind.Dialogue || !string.IsNullOrEmpty(dialogue.Text)
                || !DialogueMessages.TryGet(dialogue.MessageId, out var message))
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
