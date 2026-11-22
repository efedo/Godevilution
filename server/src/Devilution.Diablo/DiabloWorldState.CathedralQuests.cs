namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    internal AuthoritativeCathedralQuestSites? CathedralQuestSites(uint levelId)
        => NativePopulationForLevel(levelId)?.CathedralPolicy?.QuestSites;

    internal AuthoritativeCathedralItemDeathTransaction PrepareNativeSignLoot(AuthoritativeWorldObject chest,
        AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> participants, uint randomState)
        => cathedralItems!.PrepareQuestSign(chest.LevelId, chest.PositionX, chest.PositionY, randomState,
            BuildCathedralItemOccupancy(cathedralItems.Profile, chest.LevelId, participants),
            new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum));

    internal (uint Seed, AuthoritativeItemState State) CreateNativeOgdenCrest(int x, int y,
        AuthoritativeLegacyRandom random, AuthoritativePlayerState player)
        => cathedralItems!.CreateOgdenCrest(x, y, random, new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum));

    internal int NativeBannerPhase => Quests.TryGetValue(AuthoritativeCathedralQuestFloor.SignId, out var sign)
        ? sign.Variable1 : 0;

    internal void ResyncNativeBanner()
    {
        const uint levelId = 4;
        var policy = NativePopulationForLevel(levelId)?.CathedralPolicy;
        if (policy?.QuestSites?.Floor.Sign is null || FindLevelState(levelId) is not { CathedralDoorLevel: { } level } floor)
            throw new InvalidOperationException("The native banner room is not active.");
        floor.CathedralDoorLevel = policy.ResyncBanner(level, NativeBannerPhase);
        projectedLevels[levelId] = floor.CathedralDoorLevel;
        ResetNativeVision();
    }
}
