namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    private DiabloWorldIntentResult OperateSetLevelDoor(AuthoritativeWorldObject door,
        IReadOnlyList<AuthoritativePlayerState> players, bool applyEffects)
    {
        if (door.Activated && (world.IsOccupied(door.LevelId, door.PositionX, door.PositionY, players, door.EntityId)
                || world.WorldItems.Values.Any(item => item.LevelId == door.LevelId
                    && item.PositionX == door.PositionX && item.PositionY == door.PositionY)))
            return DiabloWorldIntentResult.Accepted;
        if (!applyEffects) return DiabloWorldIntentResult.Accepted;
        world.ToggleSetLevelDoor(door);
        return DiabloWorldIntentResult.Accepted;
    }

    private DiabloWorldIntentResult OperateSetLevelChest(NativeSetLevelBuild map, AuthoritativeWorldObject chest,
        AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> players, bool applyEffects)
    {
        if (!applyEffects) return DiabloWorldIntentResult.Accepted;
        var loot = world.PrepareSetLevelChest(map, chest, player, players);
        chest.Activated = true;
        chest.AnimationFrame += 2;
        world.PlayNativeEffect("ChestOpen", chest);
        random.Restore(world.CommitSetLevelLoot(chest.LevelId, loot, () => AllocateWorldItemEntityId(players)));
        return DiabloWorldIntentResult.Accepted;
    }

    // towners.cpp TalkToHealer: introduction precedes the one-time Ring of Truth.
    private DiabloWorldIntentResult? TalkToPoisonedWaterHealer(AuthoritativePlayerState player,
        AuthoritativeTownerGreetingDefinition greeting, IReadOnlyList<AuthoritativePlayerState> players)
    {
        const uint questId = AuthoritativeNativeCampaign.PoisonedWater;
        if (world.NativeSetLevel(Devilution.Domain.NativeSetLevelPresentation.PoisonedWaterLevelId) is null
            || !world.Quests.TryGetValue(questId, out var quest) || quest.Unavailable || quest.Variable1 == 2)
            return null;
        if (quest.Completed) {
            quest.Variable1 = 2;
            quest.MessageId = 41; // TEXT_POISON5
            world.SpawnCatacombsQuestItem(player, players, 0, greeting.PositionX, greeting.PositionY + 1, 11, 4,
                () => AllocateWorldItemEntityId(players), random, generationDepth: (int)quest.LevelId);
            return CatacombsDialogue(player, 0, questId, quest.MessageId);
        }
        if (quest.Logged || !(quest.Active || player.HasVisitedLevel(1) || player.HasVisitedLevel(5)))
            return null;
        quest.Active = quest.Logged = true;
        quest.MessageId = 39; // TEXT_POISON3
        return CatacombsDialogue(player, 0, questId, quest.MessageId);
    }
}
