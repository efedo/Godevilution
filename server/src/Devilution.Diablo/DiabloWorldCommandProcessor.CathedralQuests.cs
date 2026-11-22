using Devilution.Domain.Inventory;
using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    // towners.cpp TalkToBarOwner: Ogden opens the journal after L4 entry and
    // only rewards the sign in the second conversation.
    private DiabloWorldIntentResult? TalkToOgden(AuthoritativePlayerState player,
        AuthoritativeTownerGreetingDefinition greeting, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (world.NativeCampaign?.CathedralQuestsEnabled != true
            || !world.Quests.TryGetValue(AuthoritativeCathedralQuestFloor.SignId, out var sign)
            || string.IsNullOrEmpty(sign.CompletionUniqueIdentity))
            return null;
        if (!player.HasVisitedLevel(1))
            return DiabloWorldIntentResult.AcceptedWith(new DiabloGameplayEvent(DiabloGameplayEventKind.Dialogue,
                player.EntityId, 0, 0) { MessageId = 258 }); // TEXT_INTRO
        if ((player.HasVisitedLevel(3) || player.HasVisitedLevel(5))
            && world.Quests.TryGetValue(world.NativeCampaign.LeoricQuestId, out var king) && !king.Unavailable) {
            if (king.Variable2 == 0) {
                king.Variable2 = 1;
                king.Logged = true;
                if (!king.Active && !king.Completed) {
                    king.Active = true;
                    king.Variable1 = 1;
                }
                return QuestSpeech(player, 0, king, 1); // TEXT_KING2
            }
            if (king.Completed && king.Variable2 == 1) {
                king.Variable2 = 2;
                king.Variable1 = 2;
                return QuestSpeech(player, 0, king, 3); // TEXT_KING4
            }
        }
        if (sign.Unavailable || sign.Completed || (!player.HasVisitedLevel(4) && !player.HasVisitedLevel(5)))
            return null;
        if (sign.Variable2 == 0) {
            sign.Variable2 = 1;
            sign.Logged = true;
            sign.Active = true;
            return QuestSpeech(player, 0, sign, 12); // TEXT_BANNER2
        }

        var index = FindTavernSign(player);
        if (index < 0) return null;
        // SpawnUnique uses GetSuperItemSpace at Ogden.position + SouthWest.
        var lootRandom = new AuthoritativeLegacyRandom(random.State);
        var position = FindTownQuestUniquePosition(greeting.PositionX, greeting.PositionY + 1, participants, lootRandom);
        if (position is { } drop) {
            var (seed, crest) = world.CreateNativeOgdenCrest(drop.X, drop.Y, lootRandom, player);
            world.SetWorldItem(new(AllocateWorldItemEntityId(participants), player.LevelId, drop.X, drop.Y, seed,
                checked((uint)Math.Max(0, crest.IdentifiedValue)), crest));
        }
        random.Restore(lootRandom.State);
        RemoveTavernSign(player, index);
        CompleteCathedralQuest(sign);
        sign.Variable1 = 3;
        world.ResyncNativeBanner();
        return QuestSpeech(player, 0, sign, 13); // TEXT_BANNER3
    }

    // items.cpp GetItemSpace and GetSuperItemSpace: draw once even if the
    // surrounding nine cells are blocked, then search successive squares in row order.
    private (int X, int Y)? FindTownQuestUniquePosition(int x, int y,
        IReadOnlyList<AuthoritativePlayerState> participants, AuthoritativeLegacyRandom random)
    {
        var candidates = new List<(int X, int Y)>();
        for (var dy = -1; dy <= 1; dy++)
            for (var dx = -1; dx <= 1; dx++)
                if (CanPlaceWorldItemReward(0, x + dx, y + dy, participants))
                    candidates.Add((x + dx, y + dy));
        var index = random.GenerateRnd(15);
        if (candidates.Count != 0)
            return index < 0 ? (x - 1, y - 1) : candidates[index % candidates.Count];
        for (var radius = 2; radius < 50; radius++)
            for (var dy = -radius; dy <= radius; dy++)
                for (var dx = -radius; dx <= radius; dx++)
                    if (CanPlaceWorldItemReward(0, x + dx, y + dy, participants))
                        return (x + dx, y + dy);
        return null;
    }

    // objects.cpp OperateInnSignChest.
    private DiabloWorldIntentResult OperateInnSignChest(AuthoritativePlayerState player, AuthoritativeWorldObject chest,
        IReadOnlyList<AuthoritativePlayerState> participants, bool applyEffects)
    {
        if (world.NativeBannerPhase != 2 || chest.Activated || !world.HasWorldItemCapacity(chest.LevelId))
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!applyEffects) return DiabloWorldIntentResult.Accepted;
        var loot = world.PrepareNativeSignLoot(chest, player, participants, random.State);
        if (!loot.Loot.PlacementSucceeded)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        chest.Activated = true;
        chest.AnimationFrame += 2;
        world.PlayNativeEffect("ChestOpen", chest);
        random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(participants)));
        return DiabloWorldIntentResult.Accepted;
    }

    // monsters.cpp TalktoMonster and MonsterTalk: inquiring actors only advance
    // after a conversation. Snotspill may take the sign as soon as it is carried.
    private DiabloWorldIntentResult TalkToCathedralQuestMonster(AuthoritativePlayerState player,
        AuthoritativeCombatTarget target, AuthoritativeQuestState quest, AuthoritativeCathedralQuestSites sites,
        IReadOnlyList<AuthoritativePlayerState> participants)
    {
        var message = target.DialogueMessageId;
        if (quest.QuestId == AuthoritativeCathedralQuestFloor.SignId && quest.Variable1 == 2
            && FindTavernSign(player) is var index && index >= 0) {
            RemoveTavernSign(player, index);
            CompleteCathedralQuest(quest);
            message = 22; // TEXT_BANNER12
        } else if (target.DialogueState != AuthoritativeMonsterDialogueState.Inquiring
            || message == 0) {
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        if (quest.QuestId == AuthoritativeCathedralQuestFloor.SignId && message == 20) { // TEXT_BANNER10
            quest.Active = true;
            quest.Variable1 = 2;
            world.ResyncNativeBanner();
        } else if (quest.QuestId == AuthoritativeCathedralQuestFloor.GharbadId) {
            if (message == 144) { // TEXT_GARBUD1
                quest.Active = true;
                quest.Logged = true;
            } else if (message == 145 && quest.Variable1 == 1) { // TEXT_GARBUD2
                var loot = world.PrepareCathedralDeathLoot(target, player, participants, gharbadGift: true)!;
                random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(participants)));
                quest.Variable1 = 2;
            }
        }
        target.DialogueMessageId = message;
        target.DialogueState = AuthoritativeMonsterDialogueState.Unspecified; // native Talking
        // The authority consumes the installed voice duration using the saved actor
        // timer. A replay or a muted client does not have to report audio playback.
        if (message is 22 or 147)
            target.StartAvoidanceDelay(message == 22 ? sites.Floor.SnotspillSpeechTicks : sites.Floor.GharbadSpeechTicks);
        return QuestSpeech(player, target.EntityId, quest, message);
    }

    private static int FindTavernSign(AuthoritativePlayerState player)
        => player.Inventory.FindIndex(item => item.State.StableItemId == AuthoritativeCathedralQuestItems.SignStableId
            && item.State.ItemIndex == AuthoritativeCathedralQuestItems.Sign);

    private static void RemoveTavernSign(AuthoritativePlayerState player, int index)
    {
        InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, index);
        player.Inventory.RemoveAt(index);
    }

    private static DiabloWorldIntentResult QuestSpeech(AuthoritativePlayerState player, uint target,
        AuthoritativeQuestState quest, int message)
        => DiabloWorldIntentResult.AcceptedWith(new DiabloGameplayEvent(DiabloGameplayEventKind.Dialogue,
            player.EntityId, target, 0) { QuestId = quest.QuestId, MessageId = message });

    private static void CompleteCathedralQuest(AuthoritativeQuestState quest)
    {
        quest.Progress = quest.RequiredProgress;
        quest.Active = false;
        quest.Completed = true;
    }
}
