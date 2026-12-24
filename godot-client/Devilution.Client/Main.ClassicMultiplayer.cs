using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic multiplayer front end: connection_selection.cpp, the multiplayer hero screens (shared with single
 * player), game_selection.cpp's create and join steps and progress.cpp while the game starts. Creating hosts a local
 * game and joining connects to an address, as the Debug panel's Create Game and Join Game do.
 */
public partial class Main
{
    private readonly NativeMultiplayerFlow classicMulti = new();
    private IReadOnlyList<LocalListedGame> classicListedGames = [];
    private LocalListedGame? classicJoinGame;
    private string classicJoinAddress = "";
    private string classicJoinHost = "";
    private int classicJoinPort;
    private string classicGameName = "";
    private string classicDescription = "";
    private bool classicCampaign;
    private bool classicCancelling;
    private CancellationTokenSource? classicLaunch;
    private NativeProgressDialog.Screen? classicProgress;

    private bool ClassicMultiplayerConnecting => ClassicInterface && classicMulti.Step == NativeMultiplayerStep.Connecting;

    private bool HasWidescreen(NativeMenuCanvas canvas, string background) => canvas.Painter.FrameCount(background + "w") > 0;

    /** SelconnLoad; Esc returns to the main menu (UiSelectProvider fails). */
    private void OpenClassicConnection(NativeMenuCanvas canvas)
    {
        var direct = menuFlow.DirectConnection;
        var resumable = direct?.ResumeToken.Length > 0;
        NativeMenuNavigation? navigation = null;
        var screen = NativeConnectionSelection.Build(resumable, HasWidescreen(canvas, NativeConnectionSelection.Background),
            () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeConnectionSelection.Background + ".pcx", index => {
            var (players, description) = NativeConnectionSelection.Focus(screen.List.Items[index].Value,
                direct is null ? null : $"{direct.Host}:{direct.Port}");
            screen.MaxPlayers.Text = players;
            screen.Description.Text = WrapClassicDescription(canvas, description);
        }, index => {
            if (screen.List.Items[index].Value == NativeConnectionSelection.ResumeValue) {
                ResumeClassicSession();
                return;
            }
            classicMulti.ChooseConnection();
            RenderSessionMenu();
        }, () => {
            classicMulti.Connected();
            menuFlow.OpenMain();
            RenderSessionMenu();
        }, itemsWraps: true);
    }

    /** The remembered direct session, entered as the Debug panel's Resume Existing Session does. */
    private void ResumeClassicSession()
    {
        if (menuFlow.DirectConnection is not { } direct || connectionOptions is null || menuBusy) return;
        ReleaseClassicLaunch();
        classicMulti.Resume();
        RenderSessionMenu();
        StartConnection(connectionOptions with {
            Host = direct.Host, Port = direct.Port, ResumeToken = direct.ResumeToken,
            RequestedCharacterClassId = null, RequestedCharacterName = null,
        });
    }

    private void OpenClassicGameSelection(NativeMenuCanvas canvas, LocalHeroRoster roster)
    {
        if (selectedHero is null) {
            classicMulti.HeroesEscape();
            menuFlow.ShowHeroes();
            OpenClassicConnection(canvas);
            return;
        }
        switch (classicMulti.Step) {
        case NativeMultiplayerStep.Difficulty: OpenClassicMultiplayerDifficulty(canvas); break;
        case NativeMultiplayerStep.Campaign: OpenClassicMultiplayerCampaign(canvas); break;
        case NativeMultiplayerStep.GameName: OpenClassicGameName(canvas); break;
        case NativeMultiplayerStep.Password: OpenClassicPassword(canvas); break;
        case NativeMultiplayerStep.Address: OpenClassicAddress(canvas); break;
        case NativeMultiplayerStep.Connecting: OpenClassicProgress(canvas); break;
        default: OpenClassicActions(canvas); break;
        }
    }

    private IReadOnlyList<NativeListedGame> ClassicListedGames()
        => classicListedGames.Select(game => new NativeListedGame(game.Name, game.Difficulty, game.Private)).ToArray();

    private NativeMenuCanvas? classicActionsCanvas;
    private NativeMenuNavigation? classicActionsNavigation;
    private ulong classicActionsRefreshAt;
    private int[] classicActionsValues = [];

    /**
     * RefreshGameList: every five seconds while the game list is open, the local game list is read again and, when
     * it changed, rebuilt with the highlight kept on the same game (UiInitGameSelectionList(gameSearch)).
     */
    private void RefreshClassicGameList()
    {
        if (classicActionsCanvas is not { } canvas || classicActionsNavigation is null) return;
        if (!ReferenceEquals(canvas.Navigation, classicActionsNavigation) || menuBusy || !canvas.IsVisibleInTree()) {
            if (!ReferenceEquals(canvas.Navigation, classicActionsNavigation)) classicActionsNavigation = null;
            return;
        }
        var now = Time.GetTicksMsec();
        if (now < classicActionsRefreshAt) return;
        classicActionsRefreshAt = now + NativeGameSelection.RefreshInterval;
        var defaults = menuFlow.DirectConnection ?? connectionOptions;
        if (defaults is null) return;
        var listed = LocalMenuHost.Browse(LocalDiscoveryDirectory, defaults.ContentManifestHash);
        if (listed.SequenceEqual(classicListedGames)) return;
        var item = classicActionsNavigation.SelectedItem;
        var highlighted = item >= 0 && item < classicActionsValues.Length ? classicActionsValues[item] - (int)NativeGameAction.Listed : -1;
        var search = highlighted >= 0 && highlighted < classicListedGames.Count ? classicListedGames[highlighted].Name : null;
        classicMulti.HighlightedAction = item;
        OpenClassicActions(canvas, listed, search);
    }

    /** UiInitGameSelectionList; Esc goes back to the connection list. */
    private void OpenClassicActions(NativeMenuCanvas canvas, IReadOnlyList<LocalListedGame>? listed = null, string? gameSearch = null)
    {
        var defaults = menuFlow.DirectConnection ?? connectionOptions!;
        classicListedGames = listed ?? LocalMenuHost.Browse(LocalDiscoveryDirectory, defaults.ContentManifestHash);
        var games = ClassicListedGames();
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSelection.Actions(games, HasWidescreen(canvas, NativeGameSelection.Background),
            () => navigation!.Select(), () => navigation!.Escape());
        var list = screen.List!;
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", index => {
            classicMulti.HighlightedAction = index;
            classicDescription = NativeGameSelection.ActionDescription(list.Items[index].Value, games);
            screen.Description.Text = WrapClassicDescription(canvas, classicDescription);
        }, index => ChooseClassicAction(canvas, list.Items[index].Value), () => {
            classicMulti.ActionsEscape();
            menuFlow.ShowHeroes();
            RenderSessionMenu();
        }, itemsWraps: true, selectedItem: NativeGameSelection.SelectedItem(
            classicActionsValues = list.Items.Select(item => item.Value).ToArray(), games, gameSearch, classicMulti.HighlightedAction));
        classicActionsCanvas = canvas;
        classicActionsNavigation = navigation;
        classicActionsRefreshAt = Time.GetTicksMsec() + NativeGameSelection.RefreshInterval;
    }

    private void ChooseClassicAction(NativeMenuCanvas canvas, int value)
    {
        if (value >= (int)NativeGameAction.Listed) {
            var game = classicListedGames[value - (int)NativeGameAction.Listed];
            var level = ClassicHeroLevel(selectedHero!);
            // IsGameCompatibleWithErrorMessage checks the difficulty after joining; the list knows it before.
            if (NativeGameSelection.LevelGate(game.Difficulty, level) is { } gate) {
                ShowClassicSelOk(NativeGameSelection.JoinTitle, gate, () => RenderSessionMenu());
                return;
            }
            classicJoinGame = game;
            classicJoinHost = "127.0.0.1";
            classicJoinPort = game.Port;
            classicMulti.ChooseAction(NativeGameAction.Listed, game.Private);
            if (game.Private) RenderSessionMenu();
            else JoinClassicGame("");
            return;
        }
        var action = (NativeGameAction)value;
        if (action != NativeGameAction.Join && ClassicHostError() is { } error) {
            ShowClassicSelOk(NativeGameSelection.ErrorTitle, error, () => RenderSessionMenu());
            return;
        }
        classicJoinGame = null;
        classicMulti.ChooseAction(action);
        RenderSessionMenu();
    }

    /** The Debug panel disables Create Game without a multiplayer host; Classic says why. */
    private string? ClassicHostError()
        => menuHostRecipe is null ? "Start from the normal launcher to host a local game."
            : !menuHostRecipe.SupportsMultiplayer ? "The game settings are not supported." : null;

    /** selgame_GameSelection_Select(0): the difficulty, with the multiplayer level gate (IsDifficultyAllowed). */
    private void OpenClassicMultiplayerDifficulty(NativeMenuCanvas canvas)
    {
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSetup.Difficulty(() => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", index => {
            var (name, description) = NativeGameSetup.Difficulties[index];
            classicDescription = description;
            NativeGameSetup.Focus(screen, name, description, text => WrapClassicDescription(canvas, text));
        }, index => {
            var difficulty = ClassicDifficulties[index];
            var level = ClassicHeroLevel(selectedHero!);
            if (NativeGameSelection.LevelGate(difficulty, level) is { } gate) {
                ShowClassicSelOk(NativeGameSelection.CreateTitle, gate, () => RenderSessionMenu());
                return;
            }
            // Not native: a host without Nightmare and Hell refuses them.
            if (menuHostRecipe?.Allows(difficulty, GameMode.Multiplayer, level) != true) {
                ShowClassicSelOk(NativeGameSelection.CreateTitle, "The game settings are not supported.", () => RenderSessionMenu());
                return;
            }
            classicDifficulty = index;
            classicCampaign = menuHostRecipe.SupportsNativeCampaign
                && menuHostRecipe.DefaultNativeCampaignFor(selectedHero!, connectionOptions?.ContentManifestHash);
            classicGameName = NativeGameSelection.DefaultGameName(selectedHero!.Name);
            classicMulti.ChooseDifficulty(menuHostRecipe.SupportsNativeCampaign);
            RenderSessionMenu();
        }, () => {
            classicMulti.DifficultyEscape();
            RenderSessionMenu();
        }, itemsWraps: true, selectedItem: classicDifficulty);
    }

    /** The quest campaign step in the place of selgame's speed step; Esc returns to the difficulty. */
    private void OpenClassicMultiplayerCampaign(NativeMenuCanvas canvas)
    {
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSetup.QuestCampaign(() => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", index => {
            var (name, description, _) = NativeGameSetup.Campaign[index];
            classicDescription = description;
            NativeGameSetup.Focus(screen, name, description, text => WrapClassicDescription(canvas, text));
        }, index => {
            classicCampaign = screen.List.Items[index].Value == 1;
            classicMulti.ChooseCampaign();
            RenderSessionMenu();
        }, () => {
            classicMulti.CampaignEscape();
            RenderSessionMenu();
        }, itemsWraps: true, selectedItem: classicCampaign ? 0 : 1);
    }

    private void OpenClassicGameName(NativeMenuCanvas canvas)
    {
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSelection.GameName(classicGameName, WrapClassicDescription(canvas, classicDescription),
            HasWidescreen(canvas, NativeGameSelection.Background), () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", null, _ => {
            var name = (screen.Edit!.Applied ?? "").Trim();
            if (!LocalMenuHost.IsGameName(name)) {
                ShowClassicSelOk(NativeGameSelection.CreateTitle, "A game name is 1 to 31 printable characters.", () => RenderSessionMenu());
                return;
            }
            classicGameName = name;
            classicMulti.ChooseGameName();
            if (classicMulti.Step == NativeMultiplayerStep.Connecting) CreateClassicGame("");
            else RenderSessionMenu();
        }, () => {
            classicMulti.GameNameEscape();
            RenderSessionMenu();
        });
    }

    /** The Join Game address; the previous address is prefilled, as szPreviousHost is. */
    private void OpenClassicAddress(NativeMenuCanvas canvas)
    {
        var defaults = menuFlow.DirectConnection ?? connectionOptions!;
        if (classicJoinAddress.Length == 0)
            classicJoinAddress = NativeGameSelection.FormatAddress(defaults.Host, defaults.Port, defaults.Port);
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSelection.Address(classicJoinAddress, WrapClassicDescription(canvas, classicDescription),
            HasWidescreen(canvas, NativeGameSelection.Background), () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", null, _ => {
            var text = screen.Edit!.Applied ?? "";
            if (!NativeGameSelection.TryParseAddress(text, defaults.Port, out var host, out var port)
                || !ClientConnectionOptions.TryValidateEndpoint(host, port, out var endpointError)) {
                ShowClassicSelOk(NativeGameSelection.ErrorTitle, $"\"{text.Trim()}\" is not an address.", () => RenderSessionMenu());
                return;
            }
            classicJoinAddress = text.Trim();
            classicJoinHost = host;
            classicJoinPort = port;
            classicJoinGame = classicListedGames.FirstOrDefault(game => game.Port == port);
            classicMulti.ChooseAddress();
            RenderSessionMenu();
        }, () => {
            classicMulti.AddressEscape();
            RenderSessionMenu();
        });
    }

    /** selgame_Password_Init: required for Create Game, optional when joining. */
    private void OpenClassicPassword(NativeMenuCanvas canvas)
    {
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSelection.Password(classicMulti.PasswordAllowsEmpty, WrapClassicDescription(canvas, classicDescription),
            HasWidescreen(canvas, NativeGameSelection.Background), () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeGameSelection.Background + ".pcx", null, _ => {
            var password = screen.Edit!.Applied ?? "";
            if (!LocalMenuHost.IsPassword(password)) {
                ShowClassicSelOk(NativeGameSelection.ErrorTitle, "A password is up to 15 printable characters.", () => RenderSessionMenu());
                return;
            }
            classicMulti.ChoosePassword();
            if (classicMulti.Action == NativeGameAction.Create) CreateClassicGame(password);
            else JoinClassicGame(password);
        }, () => {
            classicMulti.PasswordEscape();
            RenderSessionMenu();
        });
    }

    /** SNetJoinGame: the hero joins the address through the roster, as the Debug panel's Join Game does. */
    private void JoinClassicGame(string password)
    {
        if (menuBusy || selectedHero is not { } hero) return;
        ReleaseClassicLaunch();
        RenderSessionMenu();
        RunMenuOperation(() => {
            var defaults = menuFlow.DirectConnection ?? connectionOptions!;
            heroLease = heroRoster!.Lease(hero);
            activeMenuHero = hero;
            StartConnection(LocalMenuHost.JoinOptions(defaults, hero, classicJoinHost, classicJoinPort, password, classicJoinGame,
                heroRoster!));
            return Task.CompletedTask;
        }, ClassicConnectFailed);
    }

    /** SNetCreateGame: a local host for the hero, then the same connection as Join Game. */
    private void CreateClassicGame(string password)
    {
        if (menuBusy || selectedHero is not { } hero) return;
        classicLaunch?.Dispose();
        classicLaunch = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = classicLaunch.Token;
        RenderSessionMenu();
        RunMenuOperation(() => LaunchRosterGameAsync(hero, LocalGameStart.New, ClassicDifficulties[classicDifficulty],
            classicGameName, password, classicCampaign, token), ClassicConnectFailed);
    }

    /** A failure before the game: UiSelOkDialog("Multi Player Game", error), then the step selgame returns to. */
    private void ClassicConnectFailed(Exception error)
    {
        var cancelled = classicCancelling || error is OperationCanceledException && classicLaunch?.IsCancellationRequested == true;
        classicCancelling = false;
        classicMulti.ConnectionEnded(cancelled);
        if (cancelled) {
            RenderSessionMenu();
            return;
        }
        var message = string.IsNullOrWhiteSpace(error.Message) ? NativeGameSelection.UnknownError : error.Message;
        ShowClassicSelOk(NativeGameSelection.ErrorTitle, message, OfferClassicLastSavedHero);
    }

    /** The Debug panel's Use Last Saved Hero, asked after a create fails on an interrupted save. */
    private void OfferClassicLastSavedHero()
    {
        if (classicMulti.Action is not (NativeGameAction.Create or NativeGameAction.CreatePublic)
            || menuHostRecipe is not { SupportsMultiplayer: true } recipe || selectedHero is not { } hero
            || !recipe.HasInterruptedSave(hero) || sessionMenus is not { } view) {
            RenderSessionMenu();
            return;
        }
        var canvas = view.ShowNative();
        var dialog = NativeMenuDialogs.SelYesNo("Use Last Saved Hero", NativeMenuDialogs.WrapBody(
            "Keep the interrupted copy separately and use the last available save? A hero without an earlier save starts fresh.",
            canvas.Painter.Metrics(24)));
        var list = dialog.Elements.OfType<NativeMenuList>().Single();
        void Finish(bool yes)
        {
            if (yes) {
                using var lease = activeMenuHero == hero ? null : heroRoster!.Lease(hero);
                recipe.KeepInterruptedSave(hero);
            }
            RenderSessionMenu();
        }
        OpenClassic(canvas, dialog.Elements, NativeUiCatalogFormat.MenuPalette, null,
            index => Finish(NativeMenuDialogs.YesNoValue(list, index)), () => Finish(false), dialog.ItemsWraps);
    }

    /** progress.cpp: Esc, Enter, Space and the Cancel button end the wait. */
    private void OpenClassicProgress(NativeMenuCanvas canvas)
    {
        classicProgress = NativeProgressDialog.Build(NativeProgressDialog.Connecting, CancelClassicConnection);
        UpdateClassicProgress();
        OpenClassic(canvas, classicProgress.Elements, NativeUiCatalogFormat.MenuPalette, null, _ => CancelClassicConnection(),
            CancelClassicConnection);
    }

    private void CancelClassicConnection()
    {
        if (classicMulti.Step != NativeMultiplayerStep.Connecting || classicCancelling) return;
        if (client is null && cleanupClient is null) {
            // The local host is still starting: its start is cancelled and the failure path returns to selgame.
            if (classicLaunch is null) return;
            classicCancelling = true;
            classicLaunch.Cancel();
            return;
        }
        if (menuBusy || sessionTransition) return;
        classicCancelling = true;
        RunMenuOperation(async () => {
            await BeginTrackedSessionReturn();
            await CloseOwnedMenuHostAsync();
        });
    }

    private void ReleaseClassicLaunch()
    {
        classicLaunch?.Dispose();
        classicLaunch = null;
    }

    private void UpdateClassicProgress()
    {
        if (classicProgress is null) return;
        var phase = client is null ? NativeProgressDialog.Phase.StartingHost
            : client.IsConnected ? NativeProgressDialog.Phase.Admitting : NativeProgressDialog.Phase.Connecting;
        NativeProgressDialog.SetProgress(classicProgress, NativeProgressDialog.Progress(phase));
    }

    /** Each frame: the progress dialog stays over the starting game until its first snapshot. */
    private void ObserveClassicMultiplayer()
    {
        if (!ClassicMultiplayerConnecting || sessionTransition) return;
        if (client is { IsConnected: true } && model.Snapshot is not null) {
            classicMulti.Connected();
            classicProgress = null;
            classicCancelling = false;
            ReleaseClassicLaunch();
            sessionMenus?.Hide();
            return;
        }
        // StartConnection hides the session layer; the dialog comes back over the connecting game.
        if (sessionMenus is { NativeVisible: false } && !menuBusy) RenderSessionMenu();
        UpdateClassicProgress();
    }

    /**
     * The connection ended before the game and the session menu came back: selgame's step again, and for a
     * failure the native error dialog first.
     */
    private void RestoreClassicMultiplayer(string? message)
    {
        var cancelled = classicCancelling;
        classicCancelling = false;
        classicProgress = null;
        classicMulti.ConnectionEnded(cancelled);
        menuFlow.ChooseMode(GameMode.Multiplayer);
        if (classicMulti.Step != NativeMultiplayerStep.Connection && selectedHero is not null) menuFlow.ChooseHero();
        else classicMulti.HeroesEscape();
        if (cancelled) {
            RenderSessionMenu();
            return;
        }
        ShowClassicSelOk(NativeGameSelection.ErrorTitle, string.IsNullOrWhiteSpace(message) ? NativeGameSelection.UnknownError : message,
            () => RenderSessionMenu());
    }

    /** UiSelOkDialog over black (background false): it replaces the screen, and OK or Esc continue. */
    private void ShowClassicSelOk(string title, string text, Action then)
    {
        if (sessionMenus is not { } view) return;
        var canvas = view.ShowNative();
        var dialog = NativeMenuDialogs.SelOk(title, NativeMenuDialogs.WrapBody(text, canvas.Painter.Metrics(24)), null, false);
        var done = false;
        void Close()
        {
            if (done) return;
            done = true;
            then();
        }
        // The dialog runs after the screen's handler returns, as native's nested loop does.
        Callable.From(() => OpenClassic(canvas, dialog.Elements, NativeUiCatalogFormat.MenuPalette, null, _ => Close(), Close,
            dialog.ItemsWraps)).CallDeferred();
    }
}
