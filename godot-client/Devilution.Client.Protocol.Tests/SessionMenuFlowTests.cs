using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class SessionMenuFlowTests
{
    [Fact]
    public void RosterSelectionAndBackFollowTheSelectedGameMode()
    {
        var flow = new SessionMenuFlow();
        flow.OpenMain();
        Assert.Equal(SessionMenuPage.Main, flow.Page);
        flow.ChooseMode(GameMode.SinglePlayer);
        Assert.Equal(SessionMenuPage.Heroes, flow.Page);
        flow.CreateHero();
        Assert.Equal(SessionMenuPage.CreateHero, flow.Page);
        flow.ChooseHero();
        Assert.Equal(SessionMenuPage.SinglePlayerGame, flow.Page);
        flow.Back();
        Assert.Equal(SessionMenuPage.Heroes, flow.Page);
        flow.Back();
        Assert.Equal(SessionMenuPage.Main, flow.Page);

        flow.ChooseMode(GameMode.Multiplayer);
        flow.ChooseHero();
        Assert.Equal(SessionMenuPage.MultiplayerGame, flow.Page);
        flow.MultiplayerSetup(create: true);
        Assert.Equal(SessionMenuPage.CreateGame, flow.Page);
        flow.Back();
        flow.MultiplayerSetup(create: false);
        Assert.Equal(SessionMenuPage.JoinGame, flow.Page);
        flow.Back();
        Assert.Equal(SessionMenuPage.MultiplayerGame, flow.Page);
    }

    [Theory]
    [InlineData(SessionMenuConfirmation.DeleteHero)]
    [InlineData(SessionMenuConfirmation.RestartTown)]
    [InlineData(SessionMenuConfirmation.LoadGame)]
    [InlineData(SessionMenuConfirmation.ExitToMainMenu)]
    [InlineData(SessionMenuConfirmation.QuitGame)]
    public void ConfirmationsCanBeCancelledAndExecuteAtMostOnce(SessionMenuConfirmation action)
    {
        var flow = new SessionMenuFlow();
        flow.RequestConfirmation(action);
        Assert.True(flow.BlocksGameInput);
        Assert.Equal(SessionMenuConfirmation.None, flow.ResolveConfirmation(false));
        Assert.False(flow.BlocksGameInput);
        flow.RequestConfirmation(action);
        Assert.Equal(action, flow.ResolveConfirmation(true));
        Assert.Equal(SessionMenuConfirmation.None, flow.ResolveConfirmation(true));
    }

    [Fact]
    public void ReturningFromAnyRosterGamePreservesTheExistingDirectResume()
    {
        var flow = new SessionMenuFlow();
        var original = new ClientConnectionOptions("127.0.0.1", 6113, "direct", "0.2.0", "") {
            ResumeToken = "legacy-bookmark",
        };
        var join = original with { Host = "example.invalid", Port = 6120, ResumeToken = "roster-token" };
        flow.RememberDirectConnection(original, returningFromRoster: false);
        flow.RememberDirectConnection(join, returningFromRoster: true);
        Assert.Same(original, flow.DirectConnection);
        flow.OpenMain();
        Assert.Equal("legacy-bookmark", flow.DirectConnection!.ResumeToken);

        var updated = original with { ResumeToken = "newly-confirmed-bookmark" };
        flow.RememberDirectConnection(updated, returningFromRoster: false);
        Assert.Same(updated, flow.DirectConnection);
    }

    [Fact]
    public void LeavingOptionsReturnsToTheStillOpenGameMenu()
    {
        var flow = new SessionMenuFlow();
        flow.OpenGameMenu(GameMode.SinglePlayer);
        flow.OpenOptions();
        Assert.True(flow.InOptions);
        flow.CloseOptions();
        Assert.True(flow.BlocksGameInput);
        Assert.True(flow.InGameMenu);
        flow.CloseGameMenu();
        Assert.False(flow.BlocksGameInput);
    }

    [Fact]
    public void MultiplayerAndUnnegotiatedHostsCannotPauseOrExposeUnsupportedPersistence()
    {
        var solo = new GameMenuAvailability(GameMode.SinglePlayer, true, true, true, true, true);
        Assert.True(solo.PauseAuthority);
        Assert.True(solo.SaveEnabled);
        Assert.True(solo.LoadEnabled);
        Assert.False((solo with { Living = false }).SaveEnabled);
        Assert.False((solo with { EmptyCursor = false }).SaveEnabled);
        Assert.False((solo with { HasSave = false }).LoadEnabled);
        Assert.False((solo with { CanPause = false }).PauseAuthority);
        var multi = solo with { Mode = GameMode.Multiplayer };
        Assert.False(multi.ShowPersistence);
        Assert.False(multi.PauseAuthority);
        Assert.False(multi.SaveEnabled);
        Assert.False(multi.LoadEnabled);
    }

    [Theory]
    [InlineData(GameDifficulty.Normal, GameMode.SinglePlayer, 1U, false, false)]
    [InlineData(GameDifficulty.Hell, GameMode.SinglePlayer, 1U, true, true)]
    [InlineData(GameDifficulty.Nightmare, GameMode.Multiplayer, 19U, true, false)]
    [InlineData(GameDifficulty.Nightmare, GameMode.Multiplayer, 20U, true, true)]
    [InlineData(GameDifficulty.Hell, GameMode.Multiplayer, 29U, true, false)]
    [InlineData(GameDifficulty.Hell, GameMode.Multiplayer, 30U, true, true)]
    public void DifficultyFollowsNativeSelectionAndHostAvailability(GameDifficulty which, GameMode mode,
        uint heroLevel, bool supported, bool expected)
        => Assert.Equal(expected, SessionMenuFlow.AllowsDifficulty(which, mode, heroLevel, supported));

    [Theory]
    [InlineData("Warrior-2", true)]
    [InlineData("", false)]
    [InlineData("With Space", false)]
    [InlineData("Name/Path", false)]
    [InlineData("?ric", false)]
    [InlineData("admin", false)]
    [InlineData("1234567890123456789012345678901", true)]
    [InlineData("12345678901234567890123456789012", false)]
    public void HeroNameFollowsNativeValidation(string name, bool expected)
        => Assert.Equal(expected, NativeHeroNameRules.IsValid(name));

    [Fact]
    public void NativeProfileLeavesUnsupportedNightmareAndHellDisabled()
    {
        var native = new LocalMenuHostRecipe("", "", "", "", SupportsHigherDifficulties: false, SupportsMultiplayer: true);
        Assert.True(native.Allows(GameDifficulty.Normal, GameMode.SinglePlayer));
        Assert.True(native.Allows(GameDifficulty.Normal, GameMode.Multiplayer));
        Assert.False(native.Allows(GameDifficulty.Nightmare, GameMode.SinglePlayer));
        Assert.False(native.Allows(GameDifficulty.Hell, GameMode.SinglePlayer));
        var authored = native with { SupportsHigherDifficulties = true };
        Assert.True(authored.Allows(GameDifficulty.Hell, GameMode.SinglePlayer));
        Assert.False(authored.Allows(GameDifficulty.Hell, GameMode.Multiplayer));
    }

    [Fact]
    public void RosterCrudPreservesIndependentModeAndSaveSlots()
    {
        var root = Directory.CreateTempSubdirectory("c2-roster-").FullName;
        try {
            var roster = new LocalHeroRoster(root);
            Assert.Throws<InvalidDataException>(() => roster.Create("No Spaces", 0, GameMode.SinglePlayer));
            var hero = roster.Create("Warrior", 0, GameMode.SinglePlayer);
            var joiner = roster.Create("Warrior", 2, GameMode.Multiplayer);
            Assert.Throws<InvalidDataException>(() => roster.Create("warrior", 1, GameMode.SinglePlayer));

            var reopened = new LocalHeroRoster(root);
            Assert.Equal(hero, Assert.Single(reopened.List(GameMode.SinglePlayer)));
            Assert.Equal(joiner, Assert.Single(reopened.List(GameMode.Multiplayer)));
            Assert.Equal(joiner.TokenForMultiplayerHost("LOCALHOST", 6113),
                Assert.Single(roster.List(GameMode.Multiplayer)).TokenForMultiplayerHost("localhost", 6113));
            Assert.NotEqual(joiner.TokenForMultiplayerHost("localhost", 6113), joiner.TokenForMultiplayerHost("localhost", 6114));
            Assert.NotEqual(joiner.TokenForMultiplayerHost("localhost", 6113), joiner.TokenForMultiplayerHost("example.invalid", 6113));
            Assert.False(reopened.HasSave(hero));
            using (reopened.Lease(hero)) {
                File.WriteAllText(reopened.SavePath(hero), "fixture");
                Assert.True(roster.HasSave(hero));
                Assert.Throws<IOException>(() => roster.Delete(hero));
            }

            Assert.Equal("fixture", File.ReadAllText(reopened.SavePath(hero)));
            reopened.Delete(hero);
            Assert.Empty(roster.List(GameMode.SinglePlayer));
            Assert.False(File.Exists(roster.SavePath(hero)));
            Assert.Equal(joiner, Assert.Single(roster.List(GameMode.Multiplayer)));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }
}
