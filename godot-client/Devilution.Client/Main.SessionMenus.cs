using System.ComponentModel;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private readonly SessionMenuFlow menuFlow = new();
    private SessionMenuPresentation? sessionMenus;
    private LocalMenuHostRecipe? menuHostRecipe;
    private LocalHeroRoster? heroRoster;
    private LocalMenuHost? ownedMenuHost;
    private IDisposable? heroLease;
    private LocalMenuHero? selectedHero, activeMenuHero;
    private bool menuBusy;
    private long? pauseAttempt;
    private bool SessionMenuBlocksGameInput => menuBusy || menuFlow.BlocksGameInput;
    private string LocalDiscoveryDirectory => ProjectSettings.GlobalizePath("user://local-games");
    private readonly NativeMenuStartup menuStartup = new();
    private NativeMenuScreenPresentation? nativeMenuScreen;
    private Func<bool>? titleArtworkAvailable;
    private bool NativeMenuScreenOpen => nativeMenuScreen?.Visible == true;

    private void InstallSessionMenus()
    {
        if (!persistentOptions) return;
        var recipe = System.Environment.GetEnvironmentVariable(LocalMenuHostRecipe.EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(recipe))
            menuHostRecipe = JsonSerializer.Deserialize<LocalMenuHostRecipe>(recipe);
        var rosterDirectory = menuHostRecipe?.StorageDirectory ?? ProjectSettings.GlobalizePath("user://hero-roster");
        heroRoster = new LocalHeroRoster(rosterDirectory);
        sessionMenus = new SessionMenuPresentation();
        AddChild(sessionMenus);
        // The movie layer is an earlier child, so the menu canvas would otherwise take the keys that skip it.
        sessionMenus.NativeInputSuspended = () => nativeScreens?.BlocksGameplay == true;
        sessionMenus.NativePassThrough = IsInterfaceToggleInput;
        sessionMenus.NativeCovered = () => NativeMenuScreenOpen;
        nativeMenuScreen = new NativeMenuScreenPresentation { FadesIn = () => ClassicInterface };
        titleArtworkAvailable = nativeMenuScreen.CanDrawTitle;
        AddChild(nativeMenuScreen);
        sessionMenus.CanAttract = () => nativeScreens is { HasMovies: true, BlocksGameplay: false }
            && !NativeMenuScreenOpen && !OptionsOpen && GetWindow().HasFocus();
        sessionMenus.AttractRequested += () => {
            var movie = NativeMoviePrograms.Attract;
            _ = PlayMovie(movie.Id, movie.UserCanClose);
        };
        characterSetup!.BackRequested += () => {
            characterSetup.HideSetup();
            menuFlow.OpenMain();
            RenderSessionMenu();
        };
        characterSetup.ShowBack = true;
        GetTree().AutoAcceptQuit = false;
        GetWindow().CloseRequested += ConfirmQuitGame;
    }

    partial void PresentSessionEntry(ClientConnectionOptions defaults, string? message, ref bool handled)
    {
        if (sessionMenus is null) return;
        handled = true;
        // Returning from either a local roster game or a remote roster join
        // leaves the direct-connect endpoint and its original bookmark intact.
        var returningFromRoster = ownedMenuHost is not null || activeMenuHero is not null;
        menuFlow.RememberDirectConnection(returningFromRoster ? connectionOptions! : defaults, returningFromRoster);
        hud!.Visible = false;
        characterSetup!.HideSetup();
        menuFlow.OpenMain();
        RenderSessionMenu(message);
        menuStartup.Start(PlayIntro);
        UpdateNativeTitle();
    }

    private void UpdateNativeTitle()
    {
        if (nativeMenuScreen is null || !menuStartup.TakeTitle(ShowNativeTitleSplash, titleArtworkAvailable!)) return;
        nativeMenuScreen.Open(NativeMenuScreen.Title);
    }

    private void RenderSessionMenu(string? message = null)
    {
        if (sessionMenus is not { } view || heroRoster is not { } roster) return;
        view.AtMain = !menuFlow.InGameMenu && menuFlow.Page == SessionMenuPage.Main;
        if (menuFlow.InGameMenu) {
            RenderInGameMenu();
            view.SetStatus(message);
            return;
        }
        if (RenderClassicSessionMenu(view, roster, message)) return;
        try {
            switch (menuFlow.Page) {
            case SessionMenuPage.Main:
                view.Begin("Godevilution");
                view.AddButton("Single Player", () => ChooseMenuMode(GameMode.SinglePlayer));
                view.AddButton("Multi Player", () => ChooseMenuMode(GameMode.Multiplayer));
                view.AddButton("Settings", OpenMenuOptions);
                view.AddButton("Support", () => nativeMenuScreen!.Open(NativeMenuScreen.Support));
                view.AddButton("Show Credits", () => nativeMenuScreen!.Open(NativeMenuScreen.Credits));
                if (menuFlow.DirectConnection?.ResumeToken.Length > 0)
                    view.AddButton("Resume Existing Session", OpenDirectConnect);
                else
                    view.AddButton("Direct Connect", OpenDirectConnect);
                view.AddButton("Exit", ConfirmQuitGame);
                break;
            case SessionMenuPage.Heroes:
                view.Begin(menuFlow.Mode == GameMode.SinglePlayer ? "Single Player Characters" : "Multi Player Characters");
                foreach (var hero in roster.List(menuFlow.Mode)) {
                    var kind = ClientCharacterSetupPolicy.AllClasses.Single(choice => choice.Id == hero.ClassId);
                    view.AddButton($"{hero.Name}  ({kind.Name})", () => {
                        selectedHero = hero;
                        menuFlow.ChooseHero();
                        RenderSessionMenu();
                    });
                }
                view.AddButton("New Hero", () => { menuFlow.CreateHero(); RenderSessionMenu(); });
                AddMenuBack(view);
                break;
            case SessionMenuPage.CreateHero:
                RenderCreateHero(view, roster);
                break;
            case SessionMenuPage.SinglePlayerGame:
                RenderSinglePlayerGame(view, roster);
                break;
            case SessionMenuPage.MultiplayerGame:
                view.Begin(selectedHero!.Name);
                view.AddButton("Create Game", () => { menuFlow.MultiplayerSetup(true); RenderSessionMenu(); }, menuHostRecipe?.SupportsMultiplayer == true);
                view.AddButton("Join Game", () => { menuFlow.MultiplayerSetup(false); RenderSessionMenu(); });
                view.AddButton("Delete Hero", ConfirmDeleteHero);
                AddMenuBack(view);
                break;
            case SessionMenuPage.CreateGame:
                RenderMultiplayerCreate(view);
                break;
            case SessionMenuPage.JoinGame:
                RenderMultiplayerJoin(view);
                break;
            }
            view.SetStatus(message);
        } catch (Exception error) when (IsMenuError(error)) {
            view.SetStatus(error.Message);
        }
    }

    private void ChooseMenuMode(GameMode mode)
    {
        menuFlow.ChooseMode(mode);
        RenderSessionMenu();
    }

    private void AddMenuBack(SessionMenuPresentation view) => view.AddButton("Back", BackFromSessionMenu);

    private void BackFromSessionMenu()
    {
        if (menuBusy) return;
        if (menuFlow.InGameMenu) {
            RunMenuOperation(CloseGameMenuAsync);
            return;
        }
        if (menuFlow.Page == SessionMenuPage.Main) {
            ConfirmQuitGame();
            return;
        }
        menuFlow.Back();
        RenderSessionMenu();
    }

    private void OpenDirectConnect()
    {
        sessionMenus!.Hide();
        characterSetup!.ShowSetup(menuFlow.DirectConnection ?? connectionOptions!);
    }

    private void RenderCreateHero(SessionMenuPresentation view, LocalHeroRoster roster)
    {
        view.Begin("New Hero");
        var name = view.AddField("Name", "", Devilution.Protocol.NativeHeroNameRules.MaximumCreationLength);
        var classes = view.AddChoices("Class");
        foreach (var choice in AvailableHeroClasses())
            classes.AddItem(choice.Name, (int)choice.Id);
        classes.Selected = 0;
        view.AddButton("Create Hero", () => RunMenuOperation(() => {
            var hero = roster.Create(name.Text, (uint)classes.GetSelectedId(), menuFlow.Mode);
            selectedHero = hero;
            menuFlow.ChooseHero();
            RenderSessionMenu();
            return Task.CompletedTask;
        }));
        AddMenuBack(view);
    }

    private void RenderSinglePlayerGame(SessionMenuPresentation view, LocalHeroRoster roster)
    {
        var hero = selectedHero!;
        view.Begin(hero.Name);
        view.AddButton("Load Game", () => StartRosterGame(LocalGameStart.Load, GameDifficulty.Normal),
            menuHostRecipe is not null && roster.HasSave(hero));
        var difficulty = AddDifficulties(view, GameMode.SinglePlayer);
        var quests = AddQuestCampaignChoice(view, hero);
        view.AddButton("New Game", () => StartRosterGame(LocalGameStart.New, (GameDifficulty)difficulty.GetSelectedId(),
            enableNativeCampaign: quests?.GetSelectedId() == 1), menuHostRecipe is not null);
        view.AddButton("Delete Hero", ConfirmDeleteHero);
        AddMenuBack(view);
    }

    private OptionButton AddDifficulties(SessionMenuPresentation view, GameMode mode)
    {
        var list = view.AddChoices("Difficulty");
        var heroLevel = selectedHero is { } hero ? menuHostRecipe?.GetHeroLevel(hero) ?? 1 : 1;
        foreach (var level in new[] { GameDifficulty.Normal, GameDifficulty.Nightmare, GameDifficulty.Hell }) {
            var enabled = menuHostRecipe?.Allows(level, mode, heroLevel) == true;
            list.AddItem(level.ToString(), (int)level);
            list.SetItemDisabled(list.ItemCount - 1, !enabled);
        }
        return list;
    }

    private OptionButton? AddQuestCampaignChoice(SessionMenuPresentation view, LocalMenuHero hero)
    {
        if (menuHostRecipe is not { SupportsNativeCampaign: true } recipe) return null;
        var quests = view.AddChoices("Quest campaign");
        quests.AddItem("Off", 0);
        quests.AddItem("On", 1);
        quests.Select(recipe.DefaultNativeCampaignFor(hero, connectionOptions?.ContentManifestHash) ? 1 : 0);
        return quests;
    }

    private void RenderMultiplayerCreate(SessionMenuPresentation view)
    {
        view.Begin("Create Game");
        var hero = selectedHero!;
        var title = $"{hero.Name}'s Game";
        var name = view.AddField("Game name", title[..Math.Min(title.Length, 31)], 31);
        var difficulty = AddDifficulties(view, GameMode.Multiplayer);
        var password = view.AddField("Password (optional)", "", 15, secret: true);
        var quests = AddQuestCampaignChoice(view, hero);
        view.AddButton("Create Game", () => StartRosterGame(LocalGameStart.New, (GameDifficulty)difficulty.GetSelectedId(),
            name.Text, password.Text, enableNativeCampaign: quests?.GetSelectedId() == 1),
            menuHostRecipe?.SupportsMultiplayer == true);
        if (menuHostRecipe is { SupportsMultiplayer: true } recipe && recipe.HasInterruptedSave(hero))
            view.AddButton("Use Last Saved Hero", () => ConfirmMenuAction(SessionMenuConfirmation.UseLastSavedHero,
                "Use Last Saved Hero",
                "Keep the interrupted copy separately and use the last available save? A hero without an earlier save starts fresh.", () => {
                    using var lease = activeMenuHero == hero ? null : heroRoster!.Lease(hero);
                    recipe.KeepInterruptedSave(hero);
                    RenderSessionMenu();
                    sessionMenus!.SetStatus("Interrupted copy kept. Create Game will use the last available save.");
                    return Task.CompletedTask;
                }));
        AddMenuBack(view);
    }

    private void RenderMultiplayerJoin(SessionMenuPresentation view)
    {
        view.Begin("Join Game");
        var defaults = menuFlow.DirectConnection ?? connectionOptions!;
        var host = view.AddField("Server address", defaults.Host, 253);
        var port = view.AddField("Port", defaults.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), 5);
        var password = view.AddField("Password (optional)", "", 15, secret: true);
        var listed = view.AddChoices("Local games");
        listed.AddItem("Enter address", 0);
        var games = LocalMenuHost.Browse(LocalDiscoveryDirectory, defaults.ContentManifestHash);
        foreach (var game in games) listed.AddItem($"{game.Name} ({game.Difficulty}{(game.Private ? ", private" : "")})");
        listed.ItemSelected += index => {
            if (index <= 0) return;
            host.Text = "127.0.0.1";
            port.Text = games[(int)index - 1].Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        };
        view.AddButton("Refresh Local Games", () => RenderSessionMenu());
        view.AddButton("Join Game", () => RunMenuOperation(() => {
            var address = host.Text.Trim();
            var number = int.TryParse(port.Text, out var parsed) ? parsed : 0;
            if (!ClientConnectionOptions.TryValidateEndpoint(address, number, out var error))
                throw new InvalidDataException(error);
            if (!LocalMenuHost.IsPassword(password.Text))
                throw new InvalidDataException("Enter at most 15 printable password characters.");
            var hero = selectedHero!;
            heroLease = heroRoster!.Lease(hero);
            activeMenuHero = hero;
            var matchingGame = games.FirstOrDefault(game => game.Port == number);
            StartConnection(LocalMenuHost.JoinOptions(defaults, hero, address, number, password.Text, matchingGame, heroRoster!));
            return Task.CompletedTask;
        }));
        AddMenuBack(view);
    }

    private void ConfirmDeleteHero()
    {
        var hero = selectedHero!;
        ConfirmMenuAction(SessionMenuConfirmation.DeleteHero, "Delete Hero", $"Delete {hero.Name} and their saved game?",
            () => DeleteMenuHeroAsync(hero));
    }

    private Task DeleteMenuHeroAsync(LocalMenuHero hero)
    {
        heroRoster!.Delete(hero);
        menuFlow.ShowHeroes();
        selectedHero = null;
        RenderSessionMenu();
        return Task.CompletedTask;
    }

    private void StartRosterGame(LocalGameStart start, GameDifficulty difficulty, string name = "", string password = "",
        bool enableNativeCampaign = false)
        => RunMenuOperation(() => LaunchRosterGameAsync(selectedHero!, start, difficulty, name, password, enableNativeCampaign));

    private async Task LaunchRosterGameAsync(LocalMenuHero hero, LocalGameStart start, GameDifficulty difficulty,
        string name = "", string password = "", bool enableNativeCampaign = false, CancellationToken? cancellation = null)
    {
        var recipe = menuHostRecipe ?? throw new InvalidOperationException("Start from the normal launcher to host a local game.");
        var roster = heroRoster!;
        var lease = activeMenuHero == hero ? null : roster.Lease(hero);
        LocalMenuHost? replacement = null;
        try {
            sessionMenus!.SetStatus(start == LocalGameStart.Load ? "Loading game..." : "Starting game...");
            replacement = await LocalMenuHost.StartAsync(recipe, connectionOptions!, hero,
                hero.Mode == GameMode.SinglePlayer ? roster.SavePath(hero) : null, start, difficulty, name, password,
                LocalDiscoveryDirectory, enableNativeCampaign, cancellation ?? lifetime.Token);
            if (client is not null) {
                await BeginTrackedSessionReturn();
                if (client is not null || cleanupClient is not null)
                    throw new InvalidOperationException("The previous session has not finished closing.");
            }
            if (ownedMenuHost is not null) await ownedMenuHost.DisposeAsync();
            ownedMenuHost = replacement;
            replacement = null;
            if (lease is not null) {
                heroLease?.Dispose();
                heroLease = lease;
                lease = null;
            }
            activeMenuHero = hero;
            // A Cancel while the old session closed must not be lost: the new host closes before any connection.
            if (cancellation is { IsCancellationRequested: true } cancelled) {
                await CloseOwnedMenuHostAsync();
                cancelled.ThrowIfCancellationRequested();
            }
            StartConnection(ownedMenuHost.Connection);
        } finally {
            lease?.Dispose();
            if (replacement is not null) await replacement.DisposeAsync();
        }
    }

    private GameMenuAvailability CurrentSessionMenuAvailability()
    {
        var local = model.Snapshot?.Players.FirstOrDefault();
        return new(client?.ServerGameMode ?? GameMode.Unspecified, client?.CanPauseSession == true,
            client?.CanSaveGame == true, activeMenuHero is { } hero && heroRoster!.HasSave(hero),
            local is { Life: > 0 } && local.CombatMode != PlayerCombatMode.Death,
            local?.HeldItem is null && !spellSourceArmed && hud?.NativeOwnedItemTargeting != true);
    }

    private void ShowGameHelp()
    {
        if (ClassicInterface && hud?.ClassicHelpOpen == true) {
            hud.ToggleClassicHelp();
            return;
        }
        if (nativeMenuScreen is null) return;
        if (model.Snapshot?.ActiveStore is not null || ClassicInterface && hud?.NativeTownStoreVisible == true) {
            hud?.SetStatus("No help available while in stores.");
            return;
        }
        heldMouseWalk = false;
        heldEntityAttack.Release();
        CancelTravel("Travel cancelled by Help.");
        // Classic F1 shows the native "Diablo Help" text; the key bindings stay in the game menu.
        if (ClassicInterface) hud?.ToggleClassicHelp();
        else {
            hud?.ClosePanelsForHelp();
            OpenNativeHelp();
        }
    }

    private void OpenNativeHelp()
    {
        var bindings = string.Join("\n", ClientBindings.Actions.Select(row => (
                row.Label, Key: options.Bindings.Get(ClientInputDevice.Keyboard, row.Action),
                Button: options.Bindings.Get(ClientInputDevice.Gamepad, row.Action)))
            .Where(row => row.Key.Bound || row.Button.Bound)
            .Select(row => $"{Tr(row.Label)}   {row.Key}   {row.Button}".TrimEnd()));
        nativeMenuScreen!.HelpToggleKey = input => clientBindings.IsKeyboardAction(input, ClientAction.Help);
        nativeMenuScreen.Open(NativeMenuScreen.Help, bindings);
    }

    private void OpenGameMenu(bool optionsFirst = false)
    {
        if (sessionMenus is null || client?.IsConnected != true
            || (LocalPlayerIsDead && !CanRequestTownRestart()))
            return;
        RunMenuOperation(async () => {
            heldMouseWalk = false;
            heldEntityAttack.Release();
            CancelTravel("Travel cancelled by the game menu.");
            var capability = CurrentSessionMenuAvailability();
            // gmenu_set_items clears PauseMode; the menu's own pause takes over.
            nativePauseMode = false;
            menuFlow.OpenGameMenu(capability.Mode);
            RenderSessionMenu();
            if (capability.PauseAuthority) {
                pauseAttempt = client?.InitialConnectionObservation?.AttemptEpoch;
                try { await ApplyMenuOperationAsync(SessionMenuOperation.Pause); }
                catch {
                    if (client is { IsConnected: true, SessionPaused: false, SessionMenuRequestPending: false }) {
                        menuFlow.CloseGameMenu();
                        sessionMenus.Hide();
                    }
                    throw;
                }
            } else if (capability.ShowPersistence) {
                sessionMenus.SetStatus("This host does not support pausing.");
            }
            if (optionsFirst && capability.Living && !ShowClassicGameOptions()) OpenMenuOptions();
        });
    }

    private void RenderInGameMenu()
    {
        if (RenderClassicGameMenu()) return;
        var view = sessionMenus!;
        var policy = CurrentSessionMenuAvailability();
        view.Begin("Game Menu");
        view.AddButton("Options", OpenMenuOptions, policy.Living);
        view.AddButton("Help", OpenNativeHelp);
        if (policy.ShowPersistence) {
            view.AddButton("Save Game", () => RunMenuOperation(async () => {
                hud?.FlushNativeMapForSave();
                await ApplyMenuOperationAsync(SessionMenuOperation.SaveGame);
                await CloseGameMenuAsync();
                hud?.SetStatus("Game saved.");
            }), policy.SaveEnabled);
            view.AddButton("Load Game", () => ConfirmMenuAction(SessionMenuConfirmation.LoadGame, "Load Game",
                "Load the saved game and discard unsaved world progress?",
                () => LaunchRosterGameAsync(activeMenuHero!, LocalGameStart.Load, GameDifficulty.Normal)), policy.LoadEnabled);
        }
        view.AddButton("Exit to Main Menu", () => ConfirmMenuAction(SessionMenuConfirmation.ExitToMainMenu,
            "Exit to Main Menu", "Leave this game?", ExitCurrentGameAsync));
        view.AddButton("Quit Game", ConfirmQuitGame);
        view.AddButton("Resume", BackFromSessionMenu);
    }

    private async Task ApplyMenuOperationAsync(SessionMenuOperation operation)
    {
        var active = client ?? throw new InvalidOperationException("The authoritative session is disconnected.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(operation == SessionMenuOperation.SaveGame ? 90 : 15));
        if (operation == SessionMenuOperation.LeaveGame) RecordActiveHeroStats();
        var ack = await active.RequestSessionMenuAsync(operation, timeout.Token);
        if (!ack.Accepted) throw new InvalidOperationException(ack.Detail);
        if (operation == SessionMenuOperation.SaveGame) RecordActiveHeroStats();
        SetNativeGameplayPaused(ack.Paused);
    }

    private void RestoreGameMenuPauseAfterReconnect()
    {
        if (!menuFlow.InGameMenu || menuBusy || model.Snapshot is null
            || client is not { IsConnected: true, CanPauseSession: true, SessionPaused: false } active
            || active.InitialConnectionObservation?.AttemptEpoch is not { } attempt || attempt == pauseAttempt)
            return;
        pauseAttempt = attempt;
        RunMenuOperation(() => ApplyMenuOperationAsync(SessionMenuOperation.Pause));
    }

    private bool ReturnAfterMenuConnectFailure(string detail)
    {
        // A Classic resume has no roster hero but returns to its connection list too.
        if (activeMenuHero is null && !ClassicMultiplayerConnecting || model.Snapshot is not null || menuBusy) return false;
        RunMenuOperation(async () => {
            await BeginTrackedSessionReturn(detail);
            await CloseOwnedMenuHostAsync();
        });
        return true;
    }

    private async Task CloseGameMenuAsync()
    {
        if (pauseAttempt is not null && client?.IsConnected != true)
            throw new InvalidOperationException("Reconnect to the paused game before resuming.");
        if (client?.SessionMenuRequestPending == true)
            throw new InvalidOperationException("Waiting for the host to finish the menu operation.");
        if (client is { CanPauseSession: true, SessionPaused: true })
            await ApplyMenuOperationAsync(SessionMenuOperation.Resume);
        SetNativeGameplayPaused(false);
        pauseAttempt = null;
        menuFlow.CloseGameMenu();
        CloseClassicGameMenu();
        sessionMenus!.Hide();
    }

    private void OpenMenuOptions()
    {
        menuFlow.OpenOptions();
        sessionMenus!.Hide();
        OpenOptionsPanel();
    }

    private void RestoreMenuAfterOptions()
    {
        if (!menuFlow.InOptions) return;
        menuFlow.CloseOptions();
        RenderSessionMenu();
    }

    private void OnHudSessionMenu()
    {
        if (sessionMenus is null) {
            BeginReturnToSessionMenu();
        } else if (model.Snapshot is null || client?.IsConnected != true) {
            RunMenuOperation(ExitCurrentGameAsync);
        } else {
            OpenGameMenu();
        }
    }

    private void ConfirmQuitGame()
    {
        // Classic: SDL_QUIT and Exit Diablo end the program without a prompt.
        if (ClassicInterface) RunMenuOperation(QuitGameAsync);
        else ConfirmMenuAction(SessionMenuConfirmation.QuitGame, "Quit Game", "Quit Godevilution?", QuitGameAsync);
    }

    private async Task QuitGameAsync()
    {
        if (client is not null || cleanupClient is not null) await ExitCurrentGameAsync();
        GetTree().Quit();
    }

    private void ConfirmMenuAction(SessionMenuConfirmation action, string title, string message, Func<Task> execute)
    {
        if (sessionMenus is null || menuBusy || sessionMenus.Confirming) return;
        menuFlow.RequestConfirmation(action);
        sessionMenus.Confirm(title, message, confirmed => {
            if (menuFlow.ResolveConfirmation(confirmed) == action) RunMenuOperation(execute);
        });
    }

    /** failed, when given, takes a menu error in place of the status and error popup. */
    private async void RunMenuOperation(Func<Task> operation, Action<Exception>? failed = null)
    {
        if (menuBusy) return;
        menuBusy = true;
        try {
            await operation();
        } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) {
        } catch (Exception error) when (IsMenuError(error) && failed is not null) {
            menuBusy = false;
            failed(error);
        } catch (Exception error) when (IsMenuError(error)) {
            var message = error is OperationCanceledException ? "The session menu operation timed out." : error.Message;
            sessionMenus?.SetStatus(message);
            hud?.SetStatus(message);
            ShowClassicMenuError(message);
            if (ClassicInterface && sessionMenus?.Visible != true) hud?.ShowDiabloMessage(message);
        } finally {
            menuBusy = false;
        }
    }

    private static bool IsMenuError(Exception error) => error is IOException or InvalidDataException
        or UnauthorizedAccessException or InvalidOperationException or TimeoutException or OperationCanceledException
        or JsonException or Win32Exception;
}
