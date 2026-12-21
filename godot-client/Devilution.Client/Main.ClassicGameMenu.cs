using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic in-game menu (ui/gamemenu.cpp): gmenu over the game view in place of the Debug panel's Game Menu,
 * wired to the same session operations. Opening still pauses the host as the Debug menu does.
 */
public partial class Main
{
    private NativeGameMenus? classicGameMenus;
    private NativeGameMenu? classicGameMenuModel;
    private bool classicGameMenuShown;

    /** RenderInGameMenu for Classic: the menu keeps its page when the session menu re-renders. */
    private bool RenderClassicGameMenu()
    {
        if (!ClassicInterface || hud?.PrepareNativeGameMenu(PlayInterfaceCue) is not { } menu) return false;
        sessionMenus?.Hide();
        if (!ReferenceEquals(menu, classicGameMenuModel)) {
            classicGameMenuModel = menu;
            menu.OptionsSaved = () => {
                if (persistentOptions) FlushOptions();
            };
            classicGameMenus = new NativeGameMenus(menu, new NativeGameMenuHost {
                Multiplayer = () => CurrentSessionMenuAvailability().Mode == GameMode.Multiplayer,
                ValidSave = () => CurrentSessionMenuAvailability().LoadEnabled,
                Living = () => CurrentSessionMenuAvailability().Living,
                // deathflag, once the server accepts CMD_RETOWN: the item never offers a refused restart.
                Dead = () => LocalPlayerIsDead && CanRequestTownRestart(),
                SoundAvailable = () => Audio is not null,
                Options = () => options,
                SetOptions = SetClientOptions,
                Speed = () => CurrentSpeedOption() is var speed ? (speed.Editable, speed.Applied) : default,
                SetSpeed = SetOptionsGameSpeed,
                Save = SaveFromClassicGameMenu,
                Load = LoadFromClassicGameMenu,
                NewGame = () => {
                    classicGameMenus!.Off();
                    RunMenuOperation(ExitCurrentGameAsync);
                },
                RestartInTown = () => {
                    // gamemenu_restart_town sends CMD_RETOWN; the menu closes so the restarted hero is not paused.
                    classicGameMenus!.Off();
                    RequestTownRestart();
                },
                Quit = () => {
                    classicGameMenus!.Off();
                    RunMenuOperation(QuitGameAsync);
                },
                Cue = PlayInterfaceCue,
            });
        }
        // A menu the player closed while its pause was still in flight stays closed; ObserveClassicGameMenu ends it.
        if (!menu.IsActive && NativeGameMenus.CloseStep(classicGameMenuShown, false, menuFlow.InGameMenu, true)
            != NativeGameMenuClose.Wait)
            classicGameMenus!.On();
        classicGameMenuShown = true;
        return true;
    }

    /** GamemenuOptions directly, for the panel's options request. */
    private bool ShowClassicGameOptions()
    {
        if (!RenderClassicGameMenu()) return false;
        classicGameMenus!.ShowOptions();
        return true;
    }

    /** gamemenu_save_game: nothing while the cursor holds something; a dead hero only closes the menu. */
    private void SaveFromClassicGameMenu() => SaveClassicGame(fromMenu: true);

    /** The QuickSave key: gamemenu_save_game(false) with no menu open. */
    private void QuickSaveClassicGame()
    {
        var policy = CurrentSessionMenuAvailability();
        if (!NativeGameMenus.QuickSaveAllowed(policy.Mode == GameMode.Multiplayer, policy.Living, menuFlow.InGameMenu || menuBusy))
            return;
        SaveClassicGame(fromMenu: false);
    }

    /** The QuickLoad key: gamemenu_load_game(false), the same load as the menu's Load Game. */
    private void QuickLoadClassicGame()
    {
        var policy = CurrentSessionMenuAvailability();
        if (activeMenuHero is not { } hero || !NativeGameMenus.QuickLoadAllowed(policy.Mode == GameMode.Multiplayer,
                policy.LoadEnabled, hud?.NativeTownStoreVisible == true, menuFlow.InGameMenu || menuBusy))
            return;
        hud?.ShowDiabloMessage("Loading...");
        RunMenuOperation(() => LaunchRosterGameAsync(hero, LocalGameStart.Load, GameDifficulty.Normal));
    }

    private void SaveClassicGame(bool fromMenu)
    {
        var policy = CurrentSessionMenuAvailability();
        // gamemenu_save_game: pcurs != CURSOR_HAND ignores the click and leaves the menu open.
        if (!policy.EmptyCursor) return;
        if (fromMenu) classicGameMenus!.Off();
        if (!policy.Living) return;
        if (!policy.PauseAuthority || !policy.CanSave) {
            // A deliberate addition: the original always saves locally; a host without saves says why.
            hud?.ShowDiabloMessage("This host cannot save the game.");
            return;
        }
        hud?.ShowDiabloMessage("Saving...");
        RunMenuOperation(async () => {
            hud?.FlushNativeMapForSave();
            if (fromMenu) {
                await ApplyMenuOperationAsync(SessionMenuOperation.SaveGame);
                await CloseGameMenuAsync();
            } else {
                await NativeGameMenus.SaveOutsideMenuAsync(client?.SessionPaused == true, ApplyMenuOperationAsync);
            }
            hud?.ShowDiabloMessage("Game saved");
        });
    }

    /** gamemenu_load_game: no confirmation, as native. */
    private void LoadFromClassicGameMenu()
    {
        if (activeMenuHero is not { } hero || !CurrentSessionMenuAvailability().LoadEnabled) return;
        classicGameMenus!.Off();
        hud?.ShowDiabloMessage("Loading...");
        RunMenuOperation(() => LaunchRosterGameAsync(hero, LocalGameStart.Load, GameDifficulty.Normal));
    }

    /**
     * Input for the open menu, ahead of the GUI and the game keys. When the menu closes itself (Esc, or a handler that
     * called gamemenu_off), the session menu closes too and the host resumes.
     */
    private bool HandleClassicGameMenuInput(InputEvent input)
    {
        if (!ClassicInterface || !menuFlow.InGameMenu || hud is not { } view) return false;
        var handled = view.HandleNativeGameMenuInput(input);
        ObserveClassicGameMenu();
        return handled;
    }

    /** Per frame and after input: a menu that closed itself ends the session menu once no operation is running. */
    private void ObserveClassicGameMenu()
    {
        switch (NativeGameMenus.CloseStep(classicGameMenuShown, hud?.NativeGameMenuActive == true, menuFlow.InGameMenu,
                    menuBusy || client?.SessionMenuRequestPending == true)) {
        case NativeGameMenuClose.Forget:
            classicGameMenuShown = false;
            break;
        case NativeGameMenuClose.Close:
            classicGameMenuShown = false;
            RunMenuOperation(CloseGameMenuAsync);
            break;
        }
    }

    /** gamemenu_handle_previous: the Menu button and the menu key close an open game menu. */
    private bool ToggleClassicGameMenuOff()
    {
        if (!ClassicInterface || !menuFlow.InGameMenu || hud?.NativeGameMenuActive != true) return false;
        classicGameMenus?.Off();
        ObserveClassicGameMenu();
        return true;
    }

    /** Leaving the menu by any path clears gmenu without a second options save. */
    private void CloseClassicGameMenu()
    {
        classicGameMenuShown = false;
        if (classicGameMenuModel?.IsActive == true) classicGameMenus?.Off();
    }
}
