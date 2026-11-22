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

    private const uint BannerLevel = 4;
    internal bool UseNativeBannerRules { get; set; } = true;

    // diablo.cpp LoadGameLevelStandardLevel resyncs quests after the floor is loaded.
    internal void ResyncNativeBannerOnArrival(uint levelId)
    {
        if (UseNativeBannerRules && levelId == BannerLevel && CathedralQuestSites(levelId)?.Floor.Sign is not null)
            ResyncNativeBanner();
    }

    internal void ResyncNativeBanner()
    {
        var policy = NativePopulationForLevel(BannerLevel)?.CathedralPolicy;
        if (policy?.QuestSites?.Floor.Sign is null || FindLevelState(BannerLevel) is not { CathedralDoorLevel: { } level } floor)
            throw new InvalidOperationException("The native banner room is not active.");
        var updated = policy.ResyncBanner(level, NativeBannerPhase, UseNativeBannerRules);
        if (UseNativeBannerRules) {
            // objects.cpp ResyncDoors reapplies the state of doors in the replaced region.
            foreach (var (levelId, door) in cathedralDoors.Values.OrderBy(value => value.Door.PositionY).ThenBy(value => value.Door.PositionX)) {
                if (levelId != BannerLevel) continue;
                var cell = door.PositionY * level.Width + door.PositionX;
                var frame = cell - (door.Kind == AuthoritativeCathedralDoorKind.Left ? level.Width : 1);
                if (updated.NativePieceLayer[cell] != level.NativePieceLayer[cell]
                    || updated.NativePieceLayer[frame] != level.NativePieceLayer[frame]
                    || updated.NativeSpecialLayer[cell] != level.NativeSpecialLayer[cell])
                    updated = AuthoritativeCathedralDoors.Synchronize(updated, door).Level;
            }
        }
        floor.CathedralDoorLevel = updated;
        projectedLevels[BannerLevel] = updated;
        ResetNativeVision();
    }
}
