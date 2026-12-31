using Devilution.Domain;
using Xunit;

namespace Devilution.Diablo.Tests;

/** The host half of control_chat_commands.cpp TextCmdLevelSeed. */
public sealed class DiabloLevelSeedInfoTests
{
    // Q_DIABLO, Q_BUTCHER, Q_SKELKING and Q_BETRAYER of 24 quests, Q_ROCK highest.
    private const uint MultiplayerQuests = 1U << 18 | 1U << 17 | 1U << 11 | 1U << 8;

    private static AuthoritativeNativeCampaign Campaign(NativeQuestMode mode) => new(44, mode, DiabloGameMode.Multiplayer);

    private static Dictionary<uint, AuthoritativeQuestState> Quests(AuthoritativeNativeCampaign campaign)
        => campaign.CreateInitialQuests().ToDictionary(quest => quest.QuestId);

    [Fact]
    public void ReportsTheCurrentLevelSeedTheStorybookSeedAndTheEnabledQuests()
    {
        var campaign = Campaign(NativeQuestMode.Multiplayer);
        var seeds = AuthoritativeNativeCampaign.CreateDungeonSeeds(44);
        var info = DiabloLevelSeedInfo.Create(campaign, Quests(campaign), 3, setLevel: false);
        Assert.Equal(new DiabloLevelSeedInfo(3, false, seeds[3], seeds[16], MultiplayerQuests, FullQuests: false), info);
        Assert.Equal(seeds[0], DiabloLevelSeedInfo.Create(campaign, Quests(campaign), 0, setLevel: false)!.DungeonSeed);
    }

    [Fact]
    public void FullQuestsSetEveryDiabloQuestBitExceptUnavailableOnes()
    {
        var campaign = Campaign(NativeQuestMode.Full);
        var info = DiabloLevelSeedInfo.Create(campaign, Quests(campaign), 4, setLevel: true)!;
        Assert.Equal((0xFFFF00U, true, true), (info.QuestFlags, info.FullQuests, info.SetLevel));
        Assert.Equal(0U, DiabloLevelSeedInfo.Create(campaign, new Dictionary<uint, AuthoritativeQuestState>(), 4, setLevel: false)!.QuestFlags);
        Assert.Null(DiabloLevelSeedInfo.Create(campaign, Quests(campaign), 17, setLevel: false));
    }

    [Fact]
    public void AWorldWithoutAMultiplayerCampaignReportsNothing()
        => Assert.Null(DiabloLevelSeedInfo.Create(new DiabloWorldState(fallbackWidth: 10, fallbackHeight: 10), 1));
}
