using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** connection_selection.cpp, game_selection.cpp and progress.cpp: layouts, strings, steps, Esc rules and field limits. */
public sealed class NativeMultiplayerFrontEndTests
{
    private static readonly Action None = () => { };

    [Fact]
    public void CreatingWalksDifficultyCampaignNameAndPasswordAndEscapesBackwards()
    {
        var flow = new NativeMultiplayerFlow();
        flow.Start();
        Assert.Equal(NativeMultiplayerStep.Connection, flow.Step);
        flow.ChooseConnection();
        Assert.Equal(NativeMultiplayerStep.Heroes, flow.Step);
        flow.HeroesEscape(); // SelheroListEsc: the connection list reloads
        Assert.Equal(NativeMultiplayerStep.Connection, flow.Step);
        flow.ChooseConnection();
        flow.ChooseHero();
        Assert.Equal(NativeMultiplayerStep.Actions, flow.Step);

        flow.ChooseAction(NativeGameAction.Create);
        Assert.Equal(NativeMultiplayerStep.Difficulty, flow.Step);
        flow.ChooseDifficulty(campaignStep: true);
        Assert.Equal(NativeMultiplayerStep.Campaign, flow.Step);
        flow.ChooseCampaign();
        Assert.Equal(NativeMultiplayerStep.GameName, flow.Step);
        flow.ChooseGameName();
        Assert.Equal(NativeMultiplayerStep.Password, flow.Step);
        Assert.False(flow.PasswordAllowsEmpty); // Create Game needs a password

        flow.PasswordEscape();
        Assert.Equal(NativeMultiplayerStep.GameName, flow.Step);
        flow.GameNameEscape();
        Assert.Equal(NativeMultiplayerStep.Campaign, flow.Step);
        flow.CampaignEscape();
        Assert.Equal(NativeMultiplayerStep.Difficulty, flow.Step);
        flow.HighlightedAction = 2;
        flow.DifficultyEscape(); // selgame_Diff_Esc: HighlightedItem = 0
        Assert.Equal((NativeMultiplayerStep.Actions, 0), (flow.Step, flow.HighlightedAction));
        flow.ActionsEscape(); // UiSelectGame fails: the provider list again
        Assert.Equal(NativeMultiplayerStep.Connection, flow.Step);
    }

    [Fact]
    public void APublicGameHasNoPasswordAndNoCampaignStepWhenTheHostLacksIt()
    {
        var flow = new NativeMultiplayerFlow();
        flow.ChooseAction(NativeGameAction.CreatePublic);
        flow.ChooseDifficulty(campaignStep: false);
        Assert.Equal(NativeMultiplayerStep.GameName, flow.Step);
        flow.GameNameEscape();
        Assert.Equal(NativeMultiplayerStep.Difficulty, flow.Step);
        flow.ChooseDifficulty(campaignStep: false);
        flow.ChooseGameName();
        Assert.Equal(NativeMultiplayerStep.Connecting, flow.Step);
        flow.ConnectionEnded(cancelled: false);
        Assert.Equal(NativeMultiplayerStep.GameName, flow.Step);
    }

    [Fact]
    public void JoiningAsksTheAddressThenAnOptionalPassword()
    {
        var flow = new NativeMultiplayerFlow();
        flow.ChooseAction(NativeGameAction.Join);
        Assert.Equal(NativeMultiplayerStep.Address, flow.Step);
        flow.AddressEscape();
        Assert.Equal(NativeMultiplayerStep.Actions, flow.Step);
        flow.ChooseAction(NativeGameAction.Join);
        flow.ChooseAddress();
        Assert.Equal(NativeMultiplayerStep.Password, flow.Step);
        Assert.True(flow.PasswordAllowsEmpty);
        flow.PasswordEscape();
        Assert.Equal(NativeMultiplayerStep.Address, flow.Step);
        flow.ChooseAddress();
        flow.ChoosePassword();
        Assert.Equal(NativeMultiplayerStep.Connecting, flow.Step);
        flow.ConnectionEnded(cancelled: false); // a failed join: the password screen again
        Assert.Equal(NativeMultiplayerStep.Password, flow.Step);
        flow.ChoosePassword();
        flow.ConnectionEnded(cancelled: true); // Cancel in the progress dialog: the action list
        Assert.Equal(NativeMultiplayerStep.Actions, flow.Step);
        flow.ChooseAction(NativeGameAction.Join);
        flow.ChooseAddress();
        flow.ChoosePassword();
        flow.Connected();
        Assert.Equal(NativeMultiplayerStep.None, flow.Step);
    }

    [Theory]
    [InlineData(false, (int)NativeMultiplayerStep.Connecting, (int)NativeMultiplayerStep.Actions)]
    [InlineData(true, (int)NativeMultiplayerStep.Password, (int)NativeMultiplayerStep.Password)]
    public void ListedGamesJoinAtOnceUnlessPrivate(bool isPrivate, int nextStep, int failedStep)
    {
        var (next, failed) = ((NativeMultiplayerStep)nextStep, (NativeMultiplayerStep)failedStep);
        var flow = new NativeMultiplayerFlow();
        flow.ChooseAction(NativeGameAction.Listed, isPrivate);
        Assert.Equal(next, flow.Step);
        Assert.True(flow.PasswordAllowsEmpty);
        if (isPrivate) {
            flow.PasswordEscape();
            Assert.Equal(NativeMultiplayerStep.Actions, flow.Step);
            flow.ChooseAction(NativeGameAction.Listed, isPrivate);
            flow.ChoosePassword();
        }
        flow.ConnectionEnded(cancelled: false);
        Assert.Equal(failed, flow.Step);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AResumedSessionReturnsToTheConnectionList(bool cancelled)
    {
        var flow = new NativeMultiplayerFlow();
        flow.Start();
        flow.Resume();
        Assert.Equal(NativeMultiplayerStep.Connecting, flow.Step);
        // Resume Session starts from the connection list, still on the hero page: the progress dialog wins.
        var pages = new SessionMenuFlow();
        pages.ChooseMode(GameMode.Multiplayer);
        Assert.Equal(SessionMenuPage.Heroes, pages.Page);
        Assert.True(flow.ShowsProgress(pages.Page));
        Assert.True(flow.ShowsProgress(SessionMenuPage.MultiplayerGame));
        Assert.False(flow.ShowsProgress(SessionMenuPage.Main));
        flow.ConnectionEnded(cancelled);
        Assert.False(flow.ShowsProgress(SessionMenuPage.Heroes));
        Assert.Equal(NativeMultiplayerStep.Connection, flow.Step);
    }

    [Fact]
    public void ConnectionScreenIsSelconnWithTheClientsConnections()
    {
        var screen = NativeConnectionSelection.Build(resumable: false, hasWidescreen: false, None, None);
        Assert.Equal([NativeConnectionSelection.TcpName], screen.List.Items.Select(item => item.Text));
        Assert.Equal("Client-Server (TCP)", NativeConnectionSelection.TcpName);
        Assert.Equal((305, 256, 285, 26), (screen.List.Rect.X, screen.List.Rect.Y, screen.List.Rect.Width, screen.List.ItemHeight));
        Assert.True(NativeUiFonts.Has(screen.List.Flags, NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiGoldDark));
        var texts = screen.Elements.OfType<NativeMenuArtText>().Select(text => text.Text).ToArray();
        Assert.Contains("Multi Player Game", texts);
        Assert.Contains("Requirements:", texts);
        Assert.Contains("no gateway needed", texts);
        Assert.Contains("Select Connection", texts);
        var buttons = screen.Elements.OfType<NativeMenuArtTextButton>().ToArray();
        Assert.Equal(["Change Gateway", "OK", "Cancel"], buttons.Select(button => button.Text));
        Assert.True(buttons[0].IsHidden);
        Assert.Equal((454, 427), (buttons[2].Rect.X, buttons[2].Rect.Y));
        Assert.Equal(NativeConnectionSelection.Background, screen.Elements.OfType<NativeMenuImage>().First().Sheet);

        var (players, description) = NativeConnectionSelection.Focus(NativeConnectionSelection.Tcp, null);
        Assert.Equal("Players Supported: 4", players);
        Assert.Equal("All computers must be connected to a TCP-compatible network.", description);

        var resumable = NativeConnectionSelection.Build(resumable: true, hasWidescreen: true, None, None);
        Assert.Equal(["Client-Server (TCP)", "Resume Session"], resumable.List.Items.Select(item => item.Text));
        Assert.Equal("ui_art/selconnw", resumable.Elements.OfType<NativeMenuImage>().First().Sheet);
        Assert.Contains("127.0.0.1:6113",
            NativeConnectionSelection.Focus(NativeConnectionSelection.ResumeValue, "127.0.0.1:6113").Description);
    }

    [Fact]
    public void ActionListHasTheNativeActionsThenTheLocalGames()
    {
        var games = new NativeListedGame[] { new("Aidan's Game", GameDifficulty.Nightmare, false), new("Locked", GameDifficulty.Normal, true) };
        var screen = NativeGameSelection.Actions(games, false, None, None);
        var list = screen.List!;
        Assert.Equal(["Create Game", "Create Public Game", "Join Game", "", "Local Games", "Aidan's Game", "Locked"],
            list.Items.Select(item => item.Text));
        Assert.Equal([0, 1, 2, -1, -1, 3, 4], list.Items.Select(item => item.Value));
        Assert.True(NativeUiFonts.Has(list.Items[3].Flags, NativeUiFlags.ElementDisabled));
        Assert.True(NativeUiFonts.Has(list.Items[4].Flags, NativeUiFlags.ElementDisabled | NativeUiFlags.ColorWhitegold));
        Assert.Equal((305, 255, 6, 26), (list.Rect.X, list.Rect.Y, list.ViewportSize, list.ItemHeight));
        var bar = screen.Elements.OfType<NativeMenuScrollbar>().Single();
        Assert.Equal((590, 244, 25, 178), (bar.Rect.X, bar.Rect.Y, bar.Rect.Width, bar.Rect.Height));
        var texts = screen.Elements.OfType<NativeMenuArtText>().Select(text => text.Text).ToArray();
        Assert.Contains("Client-Server (TCP)", texts);
        Assert.Contains("Description:", texts);
        Assert.Contains("Select Action", texts);
        Assert.Equal(["OK", "CANCEL"], screen.Elements.OfType<NativeMenuArtTextButton>().Select(button => button.Text));

        Assert.Equal("Create a new game with a difficulty setting of your choice.", NativeGameSelection.ActionDescription(0, games));
        Assert.Equal("Create a new public game that anyone can join with a difficulty setting of your choice.",
            NativeGameSelection.ActionDescription(1, games));
        Assert.Equal("Enter an IP or a hostname to join a game already in progress.", NativeGameSelection.ActionDescription(2, games));
        Assert.Equal("Join the public game already in progress.\n\nDifficulty: Nightmare", NativeGameSelection.ActionDescription(3, games));
        Assert.StartsWith("Join the private game", NativeGameSelection.ActionDescription(4, games));

        var empty = NativeGameSelection.Actions([], false, None, None).List!;
        Assert.Equal("None", empty.Items[^1].Text);
        Assert.True(NativeUiFonts.Has(empty.Items[^1].Flags, NativeUiFlags.ElementDisabled));
        Assert.Equal(3, NativeGameSelection.Actions(null, false, None, None).List!.Items.Count);
    }

    [Fact]
    public void EntryScreensKeepTheNativeFieldLimits()
    {
        var address = NativeGameSelection.Address("localhost", "", false, None, None);
        Assert.Equal("Join Client-Server (TCP) Games", NativeGameSelection.JoinTitle);
        Assert.Contains(NativeGameSelection.JoinTitle, address.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        Assert.Contains("Enter address", address.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        Assert.Equal((305, 314, 285, 33), (address.Edit!.Rect.X, address.Edit.Rect.Y, address.Edit.Rect.Width, address.Edit.Rect.Height));
        Assert.Equal("localhost", address.Edit.State.Value);
        Assert.False(address.Edit.AllowEmpty);
        address.Edit.State.Assign(new string('a', 300));
        Assert.Equal(127, address.Edit.State.Applied.Length);

        var password = NativeGameSelection.Password(allowEmpty: true, "", false, None, None);
        Assert.True(password.Edit!.AllowEmpty);
        Assert.Contains("Enter Password", password.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        password.Edit.State.Type("0123456789abcdefghij");
        Assert.Equal("0123456789abcd", password.Edit.State.Applied); // selgame_Password[16] holds 15 bytes and its terminator

        var name = NativeGameSelection.GameName(NativeGameSelection.DefaultGameName("Aidan"), "", false, None, None);
        Assert.Equal("Aidan's Game", name.Edit!.State.Value);
        Assert.Contains("Create Game", name.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        name.Edit.State.Assign(new string('n', 40));
        Assert.Equal(31, name.Edit.State.Applied.Length);
        Assert.Equal(31, NativeGameSelection.DefaultGameName(new string('x', 40)).Length);
    }

    [Theory]
    [InlineData(GameDifficulty.Normal, 1u, null)]
    [InlineData(GameDifficulty.Nightmare, 19u, "Your character must reach level 20 before you can enter a multiplayer game of Nightmare difficulty.")]
    [InlineData(GameDifficulty.Nightmare, 20u, null)]
    [InlineData(GameDifficulty.Hell, 29u, "Your character must reach level 30 before you can enter a multiplayer game of Hell difficulty.")]
    [InlineData(GameDifficulty.Hell, 30u, null)]
    public void DifficultiesKeepTheNativeLevelGate(GameDifficulty difficulty, uint level, string? message)
        => Assert.Equal(message, NativeGameSelection.LevelGate(difficulty, level));

    [Theory]
    [InlineData("example.org", true, "example.org", 6113)]
    [InlineData(" 10.0.0.2:7000 ", true, "10.0.0.2", 7000)]
    [InlineData("[::1]:7000", true, "::1", 7000)]
    [InlineData("[::1]", true, "::1", 6113)]
    [InlineData("::1", true, "::1", 6113)]
    [InlineData("host:", false, "host", 6113)]
    [InlineData("host:70000", false, "host", 70000)]
    [InlineData("host:-1", false, "host", 6113)]
    [InlineData("two words", false, "two words", 6113)]
    [InlineData("", false, "", 6113)]
    [InlineData("[::1]x", false, "::1", 6113)]
    public void AddressesNameAHostAndAnOptionalPort(string text, bool valid, string host, int port)
    {
        Assert.Equal(valid, NativeGameSelection.TryParseAddress(text, 6113, out var parsedHost, out var parsedPort));
        if (!valid) return;
        Assert.Equal((host, port), (parsedHost, parsedPort));
        Assert.True(NativeGameSelection.TryParseAddress(NativeGameSelection.FormatAddress(parsedHost, parsedPort, 6113), 6113,
            out var again, out var againPort));
        Assert.Equal((host, port), (again, againPort));
    }

    [Fact]
    public void ProgressDialogIsProgressCppOverBlack()
    {
        var cancelled = 0;
        var screen = NativeProgressDialog.Build(NativeProgressDialog.Connecting, () => cancelled++);
        var images = screen.Elements.OfType<NativeMenuImage>().ToArray();
        Assert.Equal([("ui_art/progress-popup", 180, 168), ("ui_art/prog_bg", 206, 220), ("ui_art/prog_fil", 206, 220)],
            images.Select(image => (image.Sheet, image.Rect.X, image.Rect.Y)));
        Assert.Equal("Connecting...", screen.Elements.OfType<NativeMenuDialogText>().Single().Text);
        var button = screen.Elements.OfType<NativeMenuButton>().Single();
        Assert.Equal(("Cancel", 265, 267, 110, 28), (button.Text, button.Rect.X, button.Rect.Y, button.Rect.Width, button.Rect.Height));
        button.Activate();
        Assert.Equal(1, cancelled);

        Assert.Equal(206, screen.Fill.ClipRight); // progress 0 draws no fill
        NativeProgressDialog.SetProgress(screen, NativeProgressDialog.Progress(NativeProgressDialog.Phase.Admitting));
        Assert.Equal(206 + 227 * 80 / 100, screen.Fill.ClipRight);
        NativeProgressDialog.SetProgress(screen, 150);
        Assert.Equal(206 + 227, screen.Fill.ClipRight);
        Assert.True(NativeProgressDialog.Progress(NativeProgressDialog.Phase.StartingHost)
            < NativeProgressDialog.Progress(NativeProgressDialog.Phase.Connecting));
    }
}
