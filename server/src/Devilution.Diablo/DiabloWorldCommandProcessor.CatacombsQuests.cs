using Devilution.Domain.Inventory;
using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    private bool TryOperateCatacombsQuestObject(AuthoritativePlayerState player, AuthoritativeWorldObject source,
        IReadOnlyList<AuthoritativePlayerState> participants, bool applyEffects, ulong appliedTick, out DiabloWorldIntentResult result)
    {
        result = DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (world.NativePopulationForLevel(source.LevelId)?.CatacombsQuests is not { } layout
            || !world.Quests.TryGetValue(source.QuestId, out var quest) || quest.Unavailable)
            return false;

        if (source.NativeObjectId != ChamberBook && !world.HasWorldItemCapacity(source.LevelId))
            return true;
        if (source.NativeObjectId == Pedestal) {
            var stone = FindCatacombsQuestInventoryItem(player, BloodStone);
            if (stone < 0)
                return true;
            if (!applyEffects) {
                result = DiabloWorldIntentResult.Accepted;
                return true;
            }
            var stage = source.AnimationFrame; // Pedestal's native first frame is one.
            var release = stage switch {
                1 => WorldPoint(layout.Area, 3, 10),
                2 => WorldPoint(layout.Area, 15, 10),
                3 => WorldPoint(layout.Area, 9, 3),
                _ => throw new InvalidDataException("Invalid native Valor pedestal state."),
            };
            if (stage < 3 && HasItemAt(source.LevelId, release.X, release.Y))
                return true;
            InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, stone);
            player.Inventory.RemoveAt(stone);
            source.AnimationFrame++;
            source.Activated = stage == 3;
            world.PlayNativeEffect(stage == 3 ? "SpellBloodStar" : "SpellPuddle", source);
            world.UpdateCatacombsQuestGeometry(source.LevelId);
            if (stage == 3) world.StartCatacombsQuestTorches(source.LevelId, appliedTick, random);
            SpawnCatacombsQuestItem(player, participants, release, stage != 3 ? NativeStone : -1,
                stage == 3 ? NativeValorUnique : -1);
            result = DiabloWorldIntentResult.Accepted;
            return true;
        }

        var message = CatacombsBookMessage(source.NativeObjectId, player.CharacterClassId);
        var firstRead = source.AnimationFrame == (source.NativeObjectId == ChamberBook ? 4 : source.NativeObjectId == BloodBook ? 4 : 1);
        if (firstRead && source.NativeObjectId == BloodBook) {
            var release = WorldPoint(layout.Area, 9, 17);
            if (HasItemAt(source.LevelId, release.X, release.Y))
                return true;
        }
        if (applyEffects) {
            if (firstRead) {
                if (!quest.Completed)
                    quest.Active = true;
                quest.Logged = true;
                if (quest.QuestId != Chamber) quest.Variable1 = 1;
                source.AnimationFrame++;
                if (source.NativeObjectId != BloodBook)
                    world.UpdateCatacombsQuestGeometry(source.LevelId);
                if (source.NativeObjectId == BlindBook)
                    SpawnCatacombsQuestItem(player, participants, WorldPoint(layout.Area, 5, 5), -1, NativeOpticUnique);
                else if (source.NativeObjectId == BloodBook)
                    SpawnCatacombsQuestItem(player, participants, WorldPoint(layout.Area, 9, 17), NativeStone, -1);
            }
            quest.MessageId = message;
        }
        result = applyEffects ? CatacombsDialogue(player, source.EntityId, quest.QuestId, message) : DiabloWorldIntentResult.Accepted;
        return true;
    }

    private bool HasItemAt(uint levelId, int x, int y)
        => world.WorldItems.Values.Any(item => item.LevelId == levelId && item.PositionX == x && item.PositionY == y);

    private static int CatacombsBookMessage(uint type, uint heroClass)
        => (type switch { ChamberBook => 235, BloodBook => 236, BlindBook => 237,
            _ => throw new InvalidDataException("Invalid Catacombs quest book.") })
            + (heroClass switch { 0 => 0, 1 => 8, 2 => 4, _ => throw new InvalidDataException("Invalid Catacombs quest class.") });

    private DiabloWorldIntentResult? TalkToCatacombsBlacksmith(AuthoritativePlayerState player,
        AuthoritativeTownerGreetingDefinition greeting)
    {
        if (world.NativeCampaign?.CatacombsQuestsEnabled != true
            || !world.Quests.TryGetValue(MagicRock, out var quest) || quest.Unavailable || quest.Completed
            || !player.HasVisitedLevel(4) && !player.HasVisitedLevel(5))
            return null;
        if (quest.Variable2 == 0) {
            quest.Variable2 = 1;
            quest.Active = quest.Logged = true;
            return CatacombsDialogue(player, 0, MagicRock, 115); // TEXT_INFRA5
        }
        var rock = FindCatacombsQuestInventoryItem(player, RockItem);
        if (quest.Variable2 != 1 || rock < 0)
            return null;
        InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, rock);
        player.Inventory.RemoveAt(rock);
        CompleteCatacombsQuest(quest);
        world.SpawnCatacombsQuestItem(player, [player], player.LevelId, greeting.PositionX, greeting.PositionY + 1,
            -1, NativeEmpyreanUnique, () => AllocateWorldItemEntityId([player]), random, generationDepth: (int)quest.LevelId);
        return CatacombsDialogue(player, 0, MagicRock, 117); // TEXT_INFRA7
    }

    // inventory.cpp CheckQuestItem: pickup activates the Rock; talking to Griswold logs it.
    private void ApplyCatacombsQuestPickup(AuthoritativePlayerState player, AuthoritativeItemState item)
    {
        if (world.NativeCampaign?.CatacombsQuestsEnabled != true)
            return;
        if (item.ItemIndex == NativeRock && item.StableItemId == RockItem
            && world.Quests.TryGetValue(MagicRock, out var rock) && !rock.Unavailable) {
            if (!rock.Completed) rock.Active = true;
            if (rock.Logged)
                world.NativeAudio?.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId,
                    "ThisMustBeWhatGriswoldWanted"), player, 10);
        }
        var questId = item.ItemIndex switch { 10 => Blind, 28 => Valor, _ => 0U };
        if (questId != 0 && world.Quests.TryGetValue(questId, out var quest)
            && quest.Active && !quest.Unavailable && !quest.Completed)
            CompleteCatacombsQuest(quest);
    }

    private static void CompleteCatacombsQuest(AuthoritativeQuestState quest)
    {
        quest.Progress = quest.RequiredProgress;
        quest.Active = false;
        quest.Completed = true;
    }

    private int FindCatacombsQuestInventoryItem(AuthoritativePlayerState player, uint itemId)
        => items is not null && items.TryGet(itemId, out var definition)
            ? player.Inventory.ToList().FindIndex(item => items.IsStateForDefinition(item.State, definition)) : -1;

    private void SpawnCatacombsQuestItem(AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants,
        AuthoritativeCathedralPopulationPoint tile, int nativeIndex, int uniqueIndex)
        => world.SpawnCatacombsQuestItem(player, participants, player.LevelId, tile.X, tile.Y, nativeIndex, uniqueIndex,
            () => AllocateWorldItemEntityId(participants), random);

    private static DiabloWorldIntentResult CatacombsDialogue(AuthoritativePlayerState player, uint source, uint questId, int message)
        => DiabloWorldIntentResult.AcceptedWith(new DiabloGameplayEvent(DiabloGameplayEventKind.Dialogue,
            player.EntityId, source, 0) { QuestId = questId, MessageId = message });

    private DiabloWorldIntentResult TalkToCatacombsZhar(AuthoritativePlayerState player, AuthoritativeCombatTarget target,
        AuthoritativeQuestState quest, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (target.DialogueState != AuthoritativeMonsterDialogueState.Inquiring
            || target.DialogueMessageId is not (148 or 149))
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (target.DialogueMessageId == 149)
            return BeginCatacombsZharAnger(player, target);
        if (quest.Variable1 == 0) {
            quest.Active = quest.Logged = true;
            quest.Variable1 = 1;
            random.Restore(target.MonsterItemSeed);
            random.Discard(10);
            world.SpawnCatacombsZharBook(player, target, participants, () => AllocateWorldItemEntityId(participants), random);
        }
        return CatacombsDialogue(player, target.EntityId, Zhar, 148);
    }

    private DiabloWorldIntentResult? ProvokeCatacombsZhar(AuthoritativePlayerState player)
    {
        if (player.LevelId != 8 || world.NativeCampaign?.CatacombsQuestsEnabled != true
            || !world.Quests.TryGetValue(Zhar, out var quest) || quest.Unavailable || quest.Completed || quest.Variable1 >= 3)
            return null;
        var target = world.CombatTargets.Values.SingleOrDefault(monster => world.IsNativeCatacombsZhar(monster)
            && monster.HitPointsQ6 > 0 && monster.ActiveForTicks == byte.MaxValue
            && !monster.IsMoving && monster.NativeMeleeCursor is null && monster.NativeAiVars?.Delaying != true);
        return target is null ? null : BeginCatacombsZharAnger(player, target);
    }

    private DiabloWorldIntentResult BeginCatacombsZharAnger(AuthoritativePlayerState player, AuthoritativeCombatTarget target)
    {
        if (target.NativeAiVars?.Delaying == true)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var duration = world.NativePopulationForLevel(target.LevelId)!.CatacombsQuests!.ZharSpeechTicks;
        target.DialogueMessageId = 149;
        target.RestoreNativeAiVars(new(0, duration, true, 1, 0, 0));
        return CatacombsDialogue(player, target.EntityId, Zhar, 149);
    }
}
