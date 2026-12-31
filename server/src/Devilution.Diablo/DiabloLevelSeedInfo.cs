using Devilution.Domain;

namespace Devilution.Diablo;

/** The run facts native control_chat_commands.cpp TextCmdLevelSeed prints for the current level. */
public sealed record DiabloLevelSeedInfo(uint Level, bool SetLevel, uint DungeonSeed, uint StorybookSeed, uint QuestFlags, bool FullQuests)
{
    // Quests holds MAXQUESTS entries; IsQuestEnabled is false for the Hellfire rows from Q_GRAVE on.
    private const int QuestCount = 24, DiabloQuestCount = 16;

    internal static DiabloLevelSeedInfo? Create(DiabloWorldState world, uint levelId)
    {
        // Native chat commands need a multiplayer game.
        if (world.NativeCampaign is not { GameMode: DiabloGameMode.Multiplayer } campaign)
            return null;
        var setLevel = world.NativeSetLevel(levelId)?.Dungeon.Rule.Id;
        return Create(campaign, world.Quests, setLevel ?? checked((int)levelId), setLevel is not null);
    }

    internal static DiabloLevelSeedInfo? Create(AuthoritativeNativeCampaign campaign,
        IReadOnlyDictionary<uint, AuthoritativeQuestState> quests, int level, bool setLevel)
    {
        if (level > NativeDungeonFamilies.Hell.LastDepth)
            return null;
        var flags = 0U;
        foreach (var quest in campaign.QuestTypes.Definitions)
            if (quest.NativeQuestId < DiabloQuestCount && quests.TryGetValue(quest.QuestId, out var state) && !state.Unavailable)
                flags |= 1U << (QuestCount - 1 - (int)quest.NativeQuestId);
        return new((uint)level, setLevel, campaign.SeedForDepth(level),
            campaign.SeedForDepth(NativeDungeonFamilies.Hell.LastDepth), flags, campaign.Mode != NativeQuestMode.Multiplayer);
    }
}
