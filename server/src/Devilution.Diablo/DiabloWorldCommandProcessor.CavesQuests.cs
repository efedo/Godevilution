using Devilution.Domain.Inventory;

namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    // quests.cpp ResyncQuests: single-player places the Tome after first entry.
    private void ResyncNativeMushroom(AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (player.LevelId != 9 || !world.HasNativeItemLevel(9)
            || world.NativeMushroomQuest is not { Active: false, Completed: false, Variable1: 0 } quest)
            return;
        var spawn = new AuthoritativeCavesQuestSpawn(AuthoritativeCavesQuests.FungalTome, 0, 0,
            CavesQuestItemPlacement.RandomArea, Settled: true);
        var loot = world.PrepareCavesQuestItem(9, spawn, random.State, player, participants);
        random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(participants)));
        quest.Variable1 = AuthoritativeCavesQuests.TomeSpawned;
    }

    // objects.cpp OperateMushroomPatch.
    private DiabloWorldIntentResult OperateMushroomPatch(AuthoritativePlayerState player, AuthoritativeWorldObject patch,
        IReadOnlyList<AuthoritativePlayerState> participants, bool applyEffects)
    {
        if (patch.Activated || !world.HasWorldItemCapacity(patch.LevelId))
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (world.NativeMushroomQuest is not { Active: true, Variable1: AuthoritativeCavesQuests.TomeGiven } quest) {
            if (applyEffects)
                world.PlayNativeEffect(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "ICantUseThisYet"),
                    player.LevelId, player.PositionX, player.PositionY, player.EntityId, player.EntityId);
            return DiabloWorldIntentResult.Accepted;
        }
        if (!applyEffects) return DiabloWorldIntentResult.Accepted;
        var spawn = new AuthoritativeCavesQuestSpawn(AuthoritativeCavesQuests.MushroomItem, patch.PositionX, patch.PositionY,
            CavesQuestItemPlacement.Nearby);
        var loot = world.PrepareCavesQuestItem(patch.LevelId, spawn, random.State, player, participants);
        if (!loot.Loot.PlacementSucceeded)
            return DiabloWorldIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        patch.Activated = true;
        patch.AnimationFrame++;
        world.PlayNativeEffect("ChestOpen", patch);
        random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(participants)));
        quest.Variable1 = AuthoritativeCavesQuests.MushroomSpawned;
        return DiabloWorldIntentResult.Accepted;
    }

    // inventory.cpp CheckQuestItem.
    private void PickUpNativeCavesQuestItem(AuthoritativePlayerState player, AuthoritativeItemState item)
    {
        if (world.NativeMushroomQuest is { Active: true, Variable1: AuthoritativeCavesQuests.MushroomSpawned } quest
            && AuthoritativeCavesQuestItems.Is(item, AuthoritativeCavesQuests.MushroomItem)) {
            quest.Variable1 = AuthoritativeCavesQuests.MushroomPicked;
            world.NativeAudio?.ScheduleLocal(
                DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "NowThatsOneBigMushroom"), player, 10);
        }
        if (world.NativeCampaign?.CavesQuests?.HasAnvil == true
            && AuthoritativeCavesQuestItems.Is(item, AuthoritativeCavesQuests.AnvilItem)
            && world.Quests.TryGetValue(AuthoritativeCavesQuests.Anvil, out var anvil) && !anvil.Completed) {
            anvil.Active = true;
            if (anvil.Logged)
                world.NativeAudio?.ScheduleLocal(
                    DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "INeedToGetThisToGriswold"), player, 10);
        }
    }

    private DiabloWorldIntentResult? TalkToCavesQuestTowner(AuthoritativePlayerState player, int townerId,
        AuthoritativeTownerGreetingDefinition greeting, IReadOnlyList<AuthoritativePlayerState> participants)
        => townerId switch {
            0 => TalkToBlacksmithAboutAnvil(player, greeting, participants),
            1 => TalkToHealerAboutBrain(player, greeting, participants),
            6 => TalkToWitchAboutMushroom(player),
            _ => null,
        };

    // towners.cpp TalkToWitch.
    private DiabloWorldIntentResult? TalkToWitchAboutMushroom(AuthoritativePlayerState player)
    {
        if (world.NativeMushroomQuest is not { Unavailable: false, Completed: false } quest)
            return null;
        if (!quest.Active && RemoveCavesQuestItem(player, AuthoritativeCavesQuests.FungalTome)) {
            quest.Active = quest.Logged = true;
            quest.Variable1 = AuthoritativeCavesQuests.TomeGiven;
            return QuestSpeech(player, 0, quest, 128); // TEXT_MUSH8
        }
        if (!quest.Active) return null;
        if (quest.Variable1 is >= AuthoritativeCavesQuests.TomeGiven and < AuthoritativeCavesQuests.MushroomGiven) {
            if (RemoveCavesQuestItem(player, AuthoritativeCavesQuests.MushroomItem)) {
                quest.Variable1 = AuthoritativeCavesQuests.MushroomGiven;
                quest.MessageId = 130; // TEXT_MUSH10
                return QuestSpeech(player, 0, quest, quest.MessageId);
            }
            if (quest.MessageId != 129) {
                quest.MessageId = 129; // TEXT_MUSH9
                return QuestSpeech(player, 0, quest, quest.MessageId);
            }
        }
        if (quest.Variable1 >= AuthoritativeCavesQuests.MushroomGiven) {
            if (FindCavesQuestItem(player, AuthoritativeCavesQuests.Brain) >= 0) {
                quest.MessageId = 131; // TEXT_MUSH11
                return QuestSpeech(player, 0, quest, quest.MessageId);
            }
            if (FindCavesQuestItem(player, AuthoritativeCavesQuests.SpectralElixir) >= 0
                || player.Belt.Any(item => item is not null && AuthoritativeCavesQuestItems.Is(item.State, AuthoritativeCavesQuests.SpectralElixir))) {
                CompleteCathedralQuest(quest);
                return QuestSpeech(player, 0, quest, 132); // TEXT_MUSH12
            }
        }
        return null;
    }

    // towners.cpp TalkToHealer, after the Poisoned Water branch when installed.
    private DiabloWorldIntentResult? TalkToHealerAboutBrain(AuthoritativePlayerState player,
        AuthoritativeTownerGreetingDefinition healer, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (world.NativeMushroomQuest is not { Active: true,
                Variable1: >= AuthoritativeCavesQuests.MushroomGiven and < AuthoritativeCavesQuests.BrainGiven } quest
            || !RemoveCavesQuestItem(player, AuthoritativeCavesQuests.Brain))
            return null;
        DropCavesTownReward(player, participants, AuthoritativeCavesQuests.SpectralElixir, -1, healer.PositionX, healer.PositionY + 1);
        quest.Variable1 = AuthoritativeCavesQuests.BrainGiven;
        return QuestSpeech(player, 0, quest, 124); // TEXT_MUSH4
    }

    // towners.cpp TalkToBlackSmith, after the Magic Rock branch when installed.
    private DiabloWorldIntentResult? TalkToBlacksmithAboutAnvil(AuthoritativePlayerState player,
        AuthoritativeTownerGreetingDefinition smith, IReadOnlyList<AuthoritativePlayerState> participants)
    {
        if (world.NativeCampaign?.CavesQuests?.HasAnvil != true
            || !world.Quests.TryGetValue(AuthoritativeCavesQuests.Anvil, out var quest) || quest.Completed)
            return null;
        if ((player.HasVisitedLevel(10) || player.HasVisitedLevel(11)) && quest.Variable2 == 0) {
            quest.Variable2 = 1;
            quest.Active = quest.Logged = true;
            return QuestSpeech(player, 0, quest, 88); // TEXT_ANVIL5
        }
        if (quest.Variable2 != 1 || !RemoveCavesQuestItem(player, AuthoritativeCavesQuests.AnvilItem))
            return null;
        var lootRandom = new AuthoritativeLegacyRandom(random.State);
        if (FindTownQuestUniquePosition(smith.PositionX, smith.PositionY + 1, participants, lootRandom) is { } position)
            DropCavesTownReward(player, participants, AuthoritativeCavesQuests.GriswoldEdgeItem,
                AuthoritativeCavesQuests.GriswoldEdge, position.X, position.Y, lootRandom);
        random.Restore(lootRandom.State);
        CompleteCathedralQuest(quest);
        return QuestSpeech(player, 0, quest, 90); // TEXT_ANVIL7
    }

    private void DropCavesTownReward(AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants,
        int itemIndex, int uniqueId, int x, int y, AuthoritativeLegacyRandom? lootRandom = null)
    {
        lootRandom ??= new(random.State);
        var (seed, item) = world.CreateTownCavesQuestReward(itemIndex, uniqueId, x, y, lootRandom, player);
        random.Restore(lootRandom.State);
        world.SetWorldItem(new(AllocateWorldItemEntityId(participants), 0, x, y, seed,
            checked((uint)Math.Max(0, item.IdentifiedValue)), item));
    }

    private static int FindCavesQuestItem(AuthoritativePlayerState player, int index)
        => player.Inventory.FindIndex(item => AuthoritativeCavesQuestItems.Is(item.State, index));

    private static bool RemoveCavesQuestItem(AuthoritativePlayerState player, int index)
    {
        var carried = FindCavesQuestItem(player, index);
        if (carried < 0) return false;
        InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, carried);
        player.Inventory.RemoveAt(carried);
        return true;
    }
}
