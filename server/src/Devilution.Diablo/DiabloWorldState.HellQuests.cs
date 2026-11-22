using Devilution.Engine;
using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo;

internal sealed record AuthoritativeHellArmory(uint BookId, int OpenFrame, int Message, AuthoritativeLevel OpenLevel);

internal sealed partial class AuthoritativeNativePopulationBindings
{
    internal AuthoritativeHellArmory? HellArmory { get; init; }
    internal uint? RetainedElixirRandomState { get; init; }
}

public sealed partial class DiabloWorldState
{
    internal AuthoritativeQuestState? NativeHellQuest(uint id)
        => NativeCampaign?.HellQuestSpeech is not null && Quests.TryGetValue(id, out var quest) && !quest.Unavailable ? quest : null;

    internal bool IsNativeHellQuestActor(AuthoritativeCombatTarget target)
        => target.NativeInitialization?.Binding.NativeUniqueId switch {
            WarlordUnique => target.LevelId == 13 && NativeHellQuest(Warlord) is not null,
            LachdananUnique => target.LevelId == 14 && NativeHellQuest(Lachdanan) is not null,
            _ => false,
        };

    internal bool IsHellArmoryOpen(AuthoritativeHellArmory armory)
        => Objects.TryGetValue(armory.BookId, out var book) && book.AnimationFrame == armory.OpenFrame;

    internal void RefreshHellQuestGeometry()
    {
        if (NativePopulationForLevel(13)?.HellArmory is { } armory && IsHellArmoryOpen(armory))
            projectedLevels[13] = armory.OpenLevel;
        RefreshDiabloQuadGeometry();
    }

    internal void SpawnGoldenElixir(AuthoritativePlayerState player, DeterministicLegacyRandom random,
        Func<uint> allocateEntityId)
    {
        // Shared SpawnQuestItem path used by the Tome: roll a 5x5 area, settle on its last frame.
        var spawn = new AuthoritativeCavesQuestSpawn(GoldenElixir, 0, 0, CavesQuestItemPlacement.RandomArea, Settled: true);
        // ResyncQuests runs before LoadGameLevelSyncPlayerEntry marks the hero's tile.
        var loot = PrepareCavesQuestItem(player.LevelId, spawn, random.State, player, []);
        random.Restore(CommitCathedralDeathLoot(loot, allocateEntityId));
    }

    internal void SpawnVeilOfSteel(AuthoritativeCombatTarget target, AuthoritativePlayerState player,
        IReadOnlyList<AuthoritativePlayerState> participants, DeterministicLegacyRandom random, Func<uint> allocateEntityId)
    {
        var runtime = cathedralItems!;
        ValidateCathedralItemProjection();
        var occupancy = BuildCathedralItemOccupancy(runtime.Profile, target.LevelId, participants);
        if (runtime.CreateLachdananReward(target.LevelId, target.PositionX + 1, target.PositionY + 1,
                player, occupancy, allocateEntityId, random) is { } reward)
            WorldItems.Add(reward.EntityId, ToWorldItem(target.LevelId, reward));
    }
}
