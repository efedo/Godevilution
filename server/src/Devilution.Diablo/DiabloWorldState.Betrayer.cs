using Devilution.Domain;
using static Devilution.Diablo.AuthoritativeBetrayer;

namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativePopulationBindings
{
    internal AuthoritativeLevel? BetrayerOpenGate { get; init; }
}

public sealed partial class DiabloWorldState
{
    internal AuthoritativeQuestState? NativeBetrayerQuest
        => NativeCampaign?.UsesBetrayer == true ? Quests.GetValueOrDefault(QuestId) : null;

    internal bool IsNativeBetrayerActor(AuthoritativeCombatTarget target)
        => NativeCampaign?.UsesBetrayer == true && IsLairActor(target, NativeCampaign.Mode);

    // A checkpoint can hold either the live UpdateCircle reveal or the wider
    // ResyncQuests map. Restore that exact phase before the normal geometry fence.
    private void RestoreBetrayerMapPhase(AuthoritativeLevel saved)
    {
        if (NativeBetrayerQuest is not { Variable1: >= 4 }
            || FindLevelState(saved.LevelId) is not { SetLevel: { } build } state)
            return;
        state.BetrayerMapResynced = true;
        state.BetrayerMapResynced = saved.NativePieceLayer.SequenceEqual(ProjectSetLevel(build).NativePieceLayer);
    }

    // InitL4Triggers and ResyncQuests: all floor state remains with the normal owner.
    internal void RefreshBetrayerGate()
    {
        if (NativeBetrayerQuest is { Completed: true }
            && NativePopulationForLevel(15)?.BetrayerOpenGate is { } open) {
            projectedLevels[15] = open;
            LevelStateFor(15).NativeVision = null;
        }
    }

    internal AuthoritativeCathedralItemDeathTransaction PrepareBetrayerStaff(AuthoritativeWorldObject stand,
        AuthoritativePlayerState player, IReadOnlyList<AuthoritativePlayerState> players, uint seed)
        => cathedralItems!.PrepareFixedQuestDrop(stand.LevelId, stand.PositionX, stand.PositionY, seed,
            BuildCathedralItemOccupancy(cathedralItems.Profile, stand.LevelId, players, nonselectableObjectId: stand.EntityId),
            new(true, false, player.BaseManaMaximum, player.BaseLifeMaximum), StaffIndex,
            AuthoritativeNativeDungeonFamilyContext.Hell(15));

    // quests.cpp CheckQuests: publish the L15 portal even when another player
    // stays on that floor during the hand-in, and acknowledge the opened exit.
    internal void CheckBetrayerPortals(IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (NativeBetrayerQuest is not { } quest || NativeCampaign!.Mode == NativeQuestMode.Multiplayer)
            return;
        if (quest is { Active: true, Variable1: 2 } && players.Any(player => player.LevelId == 15)) {
            quest.Variable1 = 3;
            quest.Variable2 = 1;
        }
        if (quest is { Completed: true, Variable2: 4 }
            && players.Any(player => player.LevelId == NativeSetLevelPresentation.BetrayerLevelId))
            quest.Variable2 = 3;
    }

    // quests.cpp CheckQuestKill: the exact encounter boss opens L16 and the lair's return portal.
    internal void CompleteNativeBetrayer(AuthoritativeCombatTarget monster, AuthoritativePlayerState player)
    {
        if (!IsNativeBetrayerActor(monster) || monster.NativeInitialization!.Binding.NativeUniqueId != Lazarus
            || NativeBetrayerQuest is not { Completed: false } quest)
            return;
        CompleteSetLevelQuest(quest);
        quest.Variable1 = 7;
        if (NativeCampaign!.Mode != NativeQuestMode.Multiplayer)
            quest.Variable2 = 4;
        Quests[DiabloQuestId].Active = true;
        NativeAudio?.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "YourMadnessEndsHereBetrayer"), player, 30);
        RefreshBetrayerGate();
    }
}
