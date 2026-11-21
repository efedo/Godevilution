using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCampaignClientTests
{
    [Theory]
    [InlineData(GameMode.SinglePlayer)]
    [InlineData(GameMode.Multiplayer)]
    public void PreparedProfileStartsNewGamesWithQuestsOffByDefault(GameMode mode)
    {
        var recipe = new LocalMenuHostRecipe("server", ".", "", ".", false, true) { SupportsNativeCampaign = true };
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.New, mode));
    }

    [Theory]
    [InlineData(GameMode.SinglePlayer, "pooled")]
    [InlineData(GameMode.Multiplayer, "multiplayer")]
    public void CampaignOptInRequiresACompatibleProfileAndDoesNotOverrideLoad(GameMode mode, string questMode)
    {
        var recipe = new LocalMenuHostRecipe("server", ".", "", ".", false, true);
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.New, mode, enableNativeCampaign: true));
        recipe = recipe with { SupportsNativeCampaign = true };
        Assert.Equal($" --native-quests {questMode}",
            recipe.NewGameCampaignArguments(LocalGameStart.New, mode, enableNativeCampaign: true));
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.Load, mode, enableNativeCampaign: true));
    }

    [Fact]
    public void WoundedPoseHoldsTheSpeakingFrameAndResumesDirectlyAsSlain()
    {
        var pose = new NativeWoundedTownsmanPose();
        Assert.Equal(17, pose.Advance(17, spoke: false, questTextOpen: false));
        Assert.Equal(18, pose.Advance(18, spoke: true, questTextOpen: true));
        Assert.Equal(18, pose.Advance(42, spoke: true, questTextOpen: true));
        Assert.Equal(0, pose.Advance(43, spoke: true, questTextOpen: false));
        Assert.Equal(0, pose.Advance(67, spoke: true, questTextOpen: true));
        var freshHost = new NativeWoundedTownsmanPose();
        Assert.Equal(0, freshHost.Advance(99, spoke: true, questTextOpen: false));
    }
}
