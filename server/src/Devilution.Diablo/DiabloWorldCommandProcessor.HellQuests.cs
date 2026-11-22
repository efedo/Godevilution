using Devilution.Domain.Inventory;
using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    // objects.cpp OperateBookLever: the Steel Tome remains selectable for rereading.
    private DiabloWorldIntentResult OperateSteelTome(AuthoritativePlayerState player, AuthoritativeWorldObject book, bool applyEffects)
    {
        if (world.NativePopulationForLevel(book.LevelId)?.HellArmory is not { } armory
            || armory.BookId != book.EntityId
            || world.NativeHellQuest(Warlord) is not { } quest)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!applyEffects)
            return DiabloWorldIntentResult.Accepted;
        if (quest.Variable1 == 0) {
            quest.Active = quest.Logged = true;
            quest.Variable1 = TomeRead;
        }
        quest.MessageId = armory.Message;
        if (book.AnimationFrame != armory.OpenFrame) {
            book.AnimationFrame = armory.OpenFrame;
            world.RefreshHellQuestGeometry();
        }
        return QuestSpeech(player, book.EntityId, quest, armory.Message);
    }

    // monsters.cpp TalktoMonster and MonsterTalk: the Elixir is exchanged before the thanks.
    private DiabloWorldIntentResult TalkToLachdanan(AuthoritativePlayerState player, AuthoritativeCombatTarget target,
        AuthoritativeQuestState quest, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (target.DialogueMessageId is not (LachdananRequest or LachdananReminder or LachdananThanks))
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var index = player.Inventory.FindIndex(item => IsElixir(item.State));
        if (index >= 0 && quest.Variable2 != VeilSpawned) {
            InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, index);
            player.Inventory.RemoveAt(index);
            world.SpawnVeilOfSteel(target, player, participants, random, () => AllocateWorldItemEntityId(participants));
            target.DialogueMessageId = LachdananThanks;
            target.DialogueState = AuthoritativeMonsterDialogueState.Inquiring;
            quest.Variable2 = VeilSpawned;
        }
        if (target.DialogueState != AuthoritativeMonsterDialogueState.Inquiring)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (target.DialogueMessageId == LachdananRequest)
            quest.Active = quest.Logged = true;
        if (target.DialogueMessageId == LachdananThanks)
            target.StartAvoidanceDelay(world.NativeCampaign!.HellQuestSpeech!.LachdananTicks);
        target.DialogueState = AuthoritativeMonsterDialogueState.Unspecified; // Talking
        return QuestSpeech(player, target.EntityId, quest, target.DialogueMessageId);
    }

    // quests.cpp ResyncQuests: SP creates the Elixir after entry initialization and after the request.
    private void ResyncNativeLachdanan(AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants,
        bool firstVisit)
    {
        if (gameMode == DiabloGameMode.Multiplayer || player.LevelId != 15 || !world.HasNativeItemLevel(15)
            || world.NativeHellQuest(Lachdanan) is not { Active: true, Completed: false, Variable1: 0 } quest)
            return;
        // diablo.cpp LoadGameLevelStandardLevel and LoadGameLevelDungeon run the retained
        // level's initialization before LoadLevel restores the occupants and calls ResyncQuests.
        if (!firstVisit)
            random.Restore(world.NativePopulationForLevel(15)?.RetainedElixirRandomState
                ?? throw new InvalidDataException("Retained L15 lacks its native pre-Elixir RNG state."));
        quest.Variable1 = 1;
        world.SpawnGoldenElixir(player, random, () => AllocateWorldItemEntityId(participants));
    }

    // inventory.cpp CheckQuestItem: a successful pickup of the Golden Elixir queues the hero's reply.
    private void PickUpNativeHellQuestItem(AuthoritativePlayerState player, AuthoritativeItemState item)
    {
        if (IsElixir(item) && world.NativeHellQuest(Lachdanan) is not null)
            world.NativeAudio?.ScheduleLocal(
                DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "INeedToGetThisToLachdanan"), player, 30);
    }
}
