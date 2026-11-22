using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCampaignClientTests
{
    [Theory]
    [InlineData(GameMode.SinglePlayer, "pooled")]
    [InlineData(GameMode.Multiplayer, "multiplayer")]
    public void PreparedProfileStartsNewGamesWithQuestsOnByDefault(GameMode mode, string questMode)
    {
        var recipe = new LocalMenuHostRecipe("server", ".", "", ".", false, true) { SupportsNativeCampaign = true };
        Assert.Equal($" --native-quests {questMode}", recipe.NewGameCampaignArguments(LocalGameStart.New, mode));
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.New, mode, enableNativeCampaign: false));
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.Load, mode));
    }

    [Theory]
    [InlineData(GameMode.SinglePlayer, "pooled")]
    [InlineData(GameMode.Multiplayer, "multiplayer")]
    public void CampaignChoiceRequiresACompatibleProfileAndDoesNotOverrideLoad(GameMode mode, string questMode)
    {
        var recipe = new LocalMenuHostRecipe("server", ".", "", ".", false, true);
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.New, mode));
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.New, mode, enableNativeCampaign: true));
        recipe = recipe with { SupportsNativeCampaign = true };
        Assert.Equal($" --native-quests {questMode}",
            recipe.NewGameCampaignArguments(LocalGameStart.New, mode, enableNativeCampaign: true));
        Assert.Empty(recipe.NewGameCampaignArguments(LocalGameStart.Load, mode, enableNativeCampaign: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MultiplayerNewGameDefaultsToTheArchivedHerosContentIdentity(bool questHero)
    {
        const string ordinaryHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var directory = Directory.CreateTempSubdirectory("campaign-menu-choice-");
        try {
            var recipe = new LocalMenuHostRecipe("server", ".", "", directory.FullName, false, true) { SupportsNativeCampaign = true };
            var hero = new LocalHeroRoster(directory.FullName).Create("Saved", 0, GameMode.Multiplayer);
            Assert.True(recipe.DefaultNativeCampaignFor(hero, ordinaryHash));
            var session = LocalMultiplayerHeroCheckpoint.Hash(hero.TokenForLocalMultiplayer(recipe.MultiplayerRealm));
            var archive = LocalMultiplayerHeroCheckpoint.PathForSession(
                LocalMultiplayerHeroCheckpoint.DirectoryFor(directory.FullName), session);
            Directory.CreateDirectory(Path.GetDirectoryName(archive)!);
            var contentHash = questHero ? new string('b', 64) : ordinaryHash;
            var saved = new LocalMultiplayerHeroCheckpoint(Guid.NewGuid(), "devilution.diablo", contentHash,
                new string('c', 64), 1, "packed");
            File.WriteAllText(archive, System.Text.Json.JsonSerializer.Serialize(saved));

            var enable = recipe.DefaultNativeCampaignFor(hero, ordinaryHash);
            Assert.Equal(questHero, enable);
            Assert.Equal(questHero ? " --native-quests multiplayer" : "",
                recipe.NewGameCampaignArguments(LocalGameStart.New, hero.Mode, enable));
        } finally {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(116U, 13, 5, -3)]
    [InlineData(144U, 141, 48, -8)]
    [InlineData(2164U, 139, 50, -10)]
    [InlineData(2165U, 140, 50, -10)]
    [InlineData(162U, 65, 75, -10)]
    [InlineData(162U, 65, 75, -6)]
    public void NativeUniqueArmorCurseIsAdmittedWithItsExactIdentity(uint stableId, int itemIndex, int uniqueId, int armorClass)
    {
        var frame = new Snapshot {
            Tick = 1, Players = { new PlayerSnapshot { EntityId = 7 } },
            WorldItems = { new WorldItemSnapshot {
                EntityId = 10, State = new ItemStateSnapshot {
                    ItemIndex = itemIndex, StableItemId = stableId, Magical = 2, UniqueId = uniqueId, ArmorClass = armorClass,
                    BaseName = "Item", IdentifiedName = "Unique Item", NativeCursorGraphic = 81,
                    InventoryWidth = 2, InventoryHeight = 2,
                },
            } },
        };
        var model = new AuthoritativeClientModel();
        model.Apply(new AuthoritativeClientMessage(Snapshot: frame));
        Assert.Equal(armorClass, Assert.Single(model.Snapshot!.WorldItems).State.ArmorClass);
        foreach (var corrupt in new Action<ItemStateSnapshot>[] {
            item => item.ArmorClass = -11, item => item.ItemIndex = itemIndex + 1,
            item => item.UniqueId = uniqueId + 1, item => item.StableItemId = stableId + 1, item => item.Magical = 1,
        }) {
            var invalid = frame.Clone();
            invalid.Tick++;
            corrupt(invalid.WorldItems[0].State);
            Assert.Throws<InvalidDataException>(() => model.Apply(new AuthoritativeClientMessage(Snapshot: invalid)));
        }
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
