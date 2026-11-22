namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    internal AuthoritativeQuestState? NativeMushroomQuest =>
        NativeCampaign?.CavesQuests?.HasMushroom == true && Quests.TryGetValue(AuthoritativeCavesQuests.Mushroom, out var quest)
            && !quest.Unavailable ? quest : null;

    internal bool IsNativeSpectralElixirLocked(AuthoritativeItemState item)
        => NativeMushroomQuest is { Completed: false }
            && AuthoritativeCavesQuestItems.Is(item, AuthoritativeCavesQuests.SpectralElixir);

    internal AuthoritativeQuestState? MushroomBrainFor(AuthoritativeCombatTarget target)
        => NativeMushroomQuest is { Active: true, Completed: false, Variable1: AuthoritativeCavesQuests.MushroomGiven } quest
            && cathedralItems!.IsOrdinaryBrainSource(target) ? quest : null;

    internal AuthoritativeCathedralItemDeathTransaction PrepareCavesQuestItem(uint levelId, AuthoritativeCavesQuestSpawn spawn,
        uint seed, AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants)
        => cathedralItems!.PrepareCavesQuestItem(levelId, spawn, seed, BuildCathedralItemOccupancy(cathedralItems.Profile, levelId, participants),
            new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum));

    internal (uint Seed, AuthoritativeItemState State) CreateTownCavesQuestReward(int itemIndex, int uniqueId,
        int x, int y, AuthoritativeLegacyRandom random, AuthoritativePlayerState player)
        => cathedralItems!.CreateTownCavesQuestReward(itemIndex, uniqueId, x, y, random,
            new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum));
}
