using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic front end on the native menu toolkit: the main menu (mainmenu.cpp), the hero screens
 * (hero_selection.cpp) and the single-player difficulty and quest campaign steps (game_selection.cpp); the
 * multiplayer screens are in Main.ClassicMultiplayer.cs. Every choice ends in the same session actions as the Debug panel.
 */
public partial class Main
{
    private enum ClassicHeroStep { List, Class, Name, Load, Difficulty, Campaign }

    private static readonly GameDifficulty[] ClassicDifficulties = [GameDifficulty.Normal, GameDifficulty.Nightmare, GameDifficulty.Hell];
    private ClassicHeroStep classicStep;
    private uint classicClass;
    private int classicDifficulty;
    private string classicPalette = NativeUiCatalogFormat.MenuPalette;
    private bool classicMenuArtMissing;
    private readonly Random classicNames = new();

    /** Renders the page natively in Classic; false leaves it to the Debug panel. */
    private bool RenderClassicSessionMenu(SessionMenuPresentation view, LocalHeroRoster roster, string? message)
    {
        if (!ClassicInterface || classicMenuArtMissing) {
            classicSettings = null;
            return false;
        }
        var canvas = view.ShowNative();
        canvas.InterfaceCue = PlayInterfaceCue;
        // A multiplayer connection that ended before the game returns to its selgame step.
        if (menuFlow.Page == SessionMenuPage.Main && classicMulti.Step == NativeMultiplayerStep.Connecting) {
            RestoreClassicMultiplayer(message);
            return true;
        }
        try {
            switch (menuFlow.Page) {
            // A create, join or Resume Session waits in the progress dialog whatever page chose it.
            case var page when classicMulti.ShowsProgress(page):
                OpenClassicProgress(canvas);
                break;
            case SessionMenuPage.Main when classicSettings is not null:
                // The settings menu is not the main menu: no attract timeout.
                view.AtMain = false;
                OpenClassicSettingsScreen(canvas);
                break;
            case SessionMenuPage.Main: OpenClassicMainMenu(canvas); break;
            case SessionMenuPage.Heroes when ClassicMultiplayer && classicMulti.Step == NativeMultiplayerStep.Connection:
                OpenClassicConnection(canvas);
                break;
            case SessionMenuPage.Heroes: OpenClassicHeroList(canvas, roster); break;
            case SessionMenuPage.CreateHero:
                if (classicStep == ClassicHeroStep.Name) OpenClassicName(canvas, roster);
                else OpenClassicClasses(canvas, roster);
                break;
            case SessionMenuPage.SinglePlayerGame:
                switch (classicStep) {
                case ClassicHeroStep.Load: OpenClassicLoad(canvas, roster); break;
                case ClassicHeroStep.Campaign: OpenClassicCampaign(canvas); break;
                default: OpenClassicDifficulty(canvas); break;
                }
                break;
            case SessionMenuPage.MultiplayerGame:
                OpenClassicGameSelection(canvas, roster);
                break;
            default:
                // CreateGame and JoinGame are the Debug panel's pages; Classic never opens them.
                menuFlow.OpenMain();
                OpenClassicMainMenu(canvas);
                break;
            }
        } catch (InvalidOperationException error) {
            // Missing menu art: the Debug panel stays usable for the rest of the run.
            GD.PushError(error.Message);
            classicMenuArtMissing = true;
            return false;
        }
        if (!string.IsNullOrEmpty(message)) ShowClassicMenuError(message);
        return true;
    }

    private NativeMenuNavigation OpenClassic(NativeMenuCanvas canvas, IReadOnlyList<NativeMenuElement> elements, string palette,
        Action<int>? focus, Action<int>? select, Action? escape, bool itemsWraps = false, Func<bool>? yesNo = null,
        int selectedItem = 0)
    {
        classicPalette = palette;
        return canvas.Open(elements, palette, focus, select, escape, itemsWraps, yesNo, selectedItem);
    }

    private void OpenClassicMainMenu(NativeMenuCanvas canvas)
    {
        var elements = NativeMainMenu.Elements("Godevilution", canvas.Painter.FrameCount(NativeMainMenu.Background + "w") > 0);
        var list = elements.OfType<NativeMenuList>().Single();
        NativeMenuNavigation? navigation = null;
        navigation = OpenClassic(canvas, elements, NativeMainMenu.Background + ".pcx", null,
            index => ChooseClassicMainMenu(NativeMainMenu.Choice(list, index)), () => {
                if (NativeMainMenu.EscapeSelects(navigation!.SelectedItem)) ChooseClassicMainMenu(NativeMainMenuChoice.ExitDiablo);
                else navigation.SetSelectedItem(NativeMainMenu.Items.Count - 1);
            }, itemsWraps: true);
    }

    private void ChooseClassicMainMenu(NativeMainMenuChoice choice)
    {
        if (menuBusy) return;
        switch (choice) {
        case NativeMainMenuChoice.SinglePlayer:
            classicStep = ClassicHeroStep.List;
            ChooseMenuMode(GameMode.SinglePlayer);
            break;
        case NativeMainMenuChoice.MultiPlayer:
            classicStep = ClassicHeroStep.List;
            classicMulti.Start();
            ChooseMenuMode(GameMode.Multiplayer);
            break;
        case NativeMainMenuChoice.Settings: OpenClassicSettings(); break;
        case NativeMainMenuChoice.ReplayIntro:
            var intro = NativeMoviePrograms.Attract;
            _ = PlayMovie(intro.Id, intro.UserCanClose);
            break;
        case NativeMainMenuChoice.ShowCredits: nativeMenuScreen?.Open(NativeMenuScreen.Credits); break;
        case NativeMainMenuChoice.ExitDiablo:
            // MAINMENU_EXIT_DIABLO quits without a confirmation.
            RunMenuOperation(QuitGameAsync);
            break;
        }
    }

    private NativeHeroDialog ClassicHeroDialog(NativeMenuCanvas canvas, string title, uint? classId, NativeHeroStats? stats)
    {
        var dialog = NativeHeroSelection.Dialog(0);
        dialog.Title.Text = title;
        SetClassicPortrait(canvas, dialog, classId);
        dialog.SetStats(stats);
        return dialog;
    }

    private static void SetClassicPortrait(NativeMenuCanvas canvas, NativeHeroDialog dialog, uint? classId)
    {
        var index = (int)(classId ?? 6);
        var custom = NativeHeroSelection.PortraitOverride(index);
        if (canvas.Painter.FrameCount(custom) > 0) dialog.SetPortrait(custom, 0);
        else dialog.SetPortrait(NativeHeroSelection.Portraits,
            NativeHeroSelection.PortraitFrame(classId, canvas.Painter.FrameCount(NativeHeroSelection.Portraits)));
    }

    private bool ClassicMultiplayer => menuFlow.Mode == GameMode.Multiplayer;

    // The stats recorded at the hero's last save or exit; without them, a hero that has never been saved or levelled
    // is still at its class's level-1 values, and an older saved hero shows "--".
    private NativeHeroStats? ClassicHeroStats(LocalHeroRoster roster, LocalMenuHero hero)
        => roster.Stats(hero) is { } stats
            ? new NativeHeroStats((int)stats.Level, stats.Strength, stats.Magic, stats.Dexterity, stats.Vitality)
            : roster.HasSave(hero) || ClassicHeroLevel(hero) > 1 ? null : NativeHeroSelection.DefaultStats(hero.ClassId);

    private uint ClassicHeroLevel(LocalMenuHero hero)
        => hero.Mode == GameMode.Multiplayer ? menuHostRecipe?.GetHeroLevel(hero) ?? 1 : 1;

    private static List<NativeMenuElement> Combine(NativeHeroDialog dialog, NativeHeroScreen screen)
        => [.. dialog.Elements, .. screen.Elements];

    /** selhero_List_Init; with no heroes SelheroListSelect goes straight to the class choice. */
    private void OpenClassicHeroList(NativeMenuCanvas canvas, LocalHeroRoster roster)
    {
        var heroes = roster.ListByNativeSlot(menuFlow.Mode);
        if (heroes.Count == 0) {
            classicStep = ClassicHeroStep.Class;
            menuFlow.CreateHero();
            OpenClassicClasses(canvas, roster);
            return;
        }
        var dialog = ClassicHeroDialog(canvas, NativeHeroSelection.ListTitle(ClassicMultiplayer), null, null);
        NativeMenuNavigation? navigation = null;
        var screen = NativeHeroSelection.List(heroes.Select(hero => hero.Name).ToArray(), () => navigation!.Select(),
            () => navigation!.YesNo(), () => navigation!.Escape());
        var selected = Math.Max(0, heroes.ToList().FindIndex(hero => hero.Id == selectedHero?.Id));
        navigation = OpenClassic(canvas, Combine(dialog, screen), NativeHeroSelection.Background + ".pcx", index => {
            var saved = index < heroes.Count;
            SetClassicPortrait(canvas, dialog, saved ? heroes[index].ClassId : null);
            dialog.SetStats(saved ? ClassicHeroStats(roster, heroes[index]) : null);
            NativeHeroSelection.SetDeleteEnabled(screen.Delete!, saved);
        }, index => {
            if (index >= heroes.Count) {
                classicStep = ClassicHeroStep.Class;
                menuFlow.CreateHero();
            } else {
                selectedHero = heroes[index];
                menuFlow.ChooseHero();
                // Multiplayer heroes have no Save File Exists step: the hero dialog ends into selgame.
                if (ClassicMultiplayer) classicMulti.ChooseHero();
                else classicStep = roster.HasSave(heroes[index]) ? ClassicHeroStep.Load : ClassicHeroStep.Difficulty;
            }
            RenderSessionMenu();
        }, LeaveClassicHeroScreens, yesNo: () => {
            if (navigation!.SelectedItem >= heroes.Count) return false;
            ConfirmClassicDelete(canvas, heroes[navigation.SelectedItem]);
            return true;
        }, selectedItem: selected);
    }

    /** UiSelHeroYesNoDialog over a black background; Yes deletes through the Debug panel's action. */
    private void ConfirmClassicDelete(NativeMenuCanvas canvas, LocalMenuHero hero)
    {
        var (title, text) = NativeHeroSelection.DeleteQuestion(ClassicMultiplayer, hero.Name);
        var dialog = NativeMenuDialogs.SelYesNo(title, NativeMenuDialogs.WrapBody(text, canvas.Painter.Metrics(24)));
        var list = dialog.Elements.OfType<NativeMenuList>().Single();
        void Finish(bool yes)
        {
            if (yes) RunMenuOperation(() => DeleteMenuHeroAsync(hero));
            else RenderSessionMenu();
        }
        // The yes/no dialog runs after the hero screen has ended, so it replaces it rather than stacking.
        Callable.From(() => {
            OpenClassic(canvas, dialog.Elements, NativeUiCatalogFormat.MenuPalette, null,
                index => Finish(NativeMenuDialogs.YesNoValue(list, index)), () => Finish(false), dialog.ItemsWraps);
        }).CallDeferred();
    }

    private IReadOnlyList<CharacterClassChoice> AvailableHeroClasses()
    {
        var configured = connectionOptions!;
        return ClientCharacterSetupPolicy.GetAvailableClasses(configured.Host, configured.Port, configured.Host, configured.Port,
            System.Environment.GetEnvironmentVariable(ClientCharacterSetupPolicy.SupportedClassIdsEnvironmentVariable));
    }

    /** SelheroListSelect for New Hero: the class list; focus shows the class portrait and level-1 attributes. */
    private void OpenClassicClasses(NativeMenuCanvas canvas, LocalHeroRoster roster)
    {
        var classes = AvailableHeroClasses();
        var dialog = ClassicHeroDialog(canvas, NativeHeroSelection.NewHeroTitle(ClassicMultiplayer), null, null);
        NativeMenuNavigation? navigation = null;
        var screen = NativeHeroSelection.Classes(classes.Select(choice => (choice.Name, choice.Id)).ToArray(),
            () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, Combine(dialog, screen), NativeHeroSelection.Background + ".pcx", index => {
            classicClass = classes[index].Id;
            SetClassicPortrait(canvas, dialog, classicClass);
            dialog.SetStats(NativeHeroSelection.DefaultStats(classicClass));
        }, index => {
            classicClass = classes[index].Id;
            classicStep = ClassicHeroStep.Name;
            RenderSessionMenu();
        }, () => {
            // SelheroClassSelectorEsc: back to the list, or out of the hero screens when there are no heroes.
            classicStep = ClassicHeroStep.List;
            if (roster.List(menuFlow.Mode).Count > 0) {
                menuFlow.ShowHeroes();
                RenderSessionMenu();
            } else {
                LeaveClassicHeroScreens();
            }
        }, itemsWraps: true);
    }

    /** SelheroListEsc: single player returns to the main menu, multiplayer to the connection list. */
    private void LeaveClassicHeroScreens()
    {
        classicStep = ClassicHeroStep.List;
        if (ClassicMultiplayer) {
            menuFlow.ShowHeroes();
            classicMulti.HeroesEscape();
        } else {
            menuFlow.OpenMain();
        }
        RenderSessionMenu();
    }

    /** SelheroClassSelectorSelect: the name edit; OK creates the hero through the roster, as the Debug panel does. */
    private void OpenClassicName(NativeMenuCanvas canvas, LocalHeroRoster roster)
    {
        var multiplayer = ClassicMultiplayer;
        var dialog = ClassicHeroDialog(canvas, NativeHeroSelection.NewHeroTitle(multiplayer), classicClass,
            NativeHeroSelection.DefaultStats(classicClass));
        NativeMenuNavigation? navigation = null;
        // ShouldPrefillHeroName: keyboard and mouse start empty.
        var screen = NativeHeroSelection.Name("", () => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, Combine(dialog, screen), NativeHeroSelection.Background + ".pcx", null, _ => {
            var name = screen.Edit!.Applied ?? "";
            if (NativeHeroSelection.NameError(name, multiplayer) is { } error) {
                // SelheroNameSelect: UiSelOkDialog over black, then the name screen again, emptied.
                ShowClassicSelOk(NativeHeroSelection.NewHeroTitle(multiplayer), error, () => RenderSessionMenu());
                return;
            }
            RunMenuOperation(() => {
                var hero = roster.Create(name, classicClass, menuFlow.Mode);
                selectedHero = hero;
                menuFlow.ChooseHero();
                if (multiplayer) classicMulti.ChooseHero();
                else classicStep = ClassicHeroStep.Difficulty;
                RenderSessionMenu();
                return Task.CompletedTask;
            });
        }, () => {
            classicStep = ClassicHeroStep.Class;
            RenderSessionMenu();
        });
    }

    /** "Save File Exists": Load Game loads the save; New Game goes on to the difficulty. */
    private void OpenClassicLoad(NativeMenuCanvas canvas, LocalHeroRoster roster)
    {
        var hero = selectedHero!;
        var dialog = ClassicHeroDialog(canvas, NativeHeroSelection.ListTitle(false), hero.ClassId, ClassicHeroStats(roster, hero));
        NativeMenuNavigation? navigation = null;
        var screen = NativeHeroSelection.Load(() => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, Combine(dialog, screen), NativeHeroSelection.Background + ".pcx", null, index => {
            if (screen.List!.Items[index].Value == 0) {
                StartRosterGame(LocalGameStart.Load, GameDifficulty.Normal);
                return;
            }
            classicStep = ClassicHeroStep.Difficulty;
            RenderSessionMenu();
        }, BackToClassicHeroList, itemsWraps: true);
    }

    private void BackToClassicHeroList()
    {
        classicStep = ClassicHeroStep.List;
        menuFlow.ShowHeroes();
        RenderSessionMenu();
    }

    private string WrapClassicDescription(NativeMenuCanvas canvas, string text)
        => NativeUiTextLayout.WordWrap(text, NativeGameSetup.DescriptionWidth, canvas.Painter.Metrics(12));

    /** selgame_GameSelection_Select(0) in single player; Esc returns to the hero list (selgame_Diff_Esc). */
    private void OpenClassicDifficulty(NativeMenuCanvas canvas)
    {
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSetup.Difficulty(() => navigation!.Select(), () => navigation!.Escape());
        navigation = OpenClassic(canvas, screen.Elements, NativeHeroSelection.GameBackground + ".pcx", index => {
            var (name, description) = NativeGameSetup.Difficulties[index];
            NativeGameSetup.Focus(screen, name, description, text => WrapClassicDescription(canvas, text));
        }, index => {
            classicDifficulty = index;
            var heroLevel = selectedHero is { } chosen ? menuHostRecipe?.GetHeroLevel(chosen) ?? 1 : 1;
            // Not native: single player never gates difficulty there, but a host without Nightmare and Hell refuses them.
            if (menuHostRecipe is { } recipe && !recipe.Allows(ClassicDifficulties[index], GameMode.SinglePlayer, heroLevel)) {
                ShowClassicSelOk(NativeGameSelection.CreateTitle, "The game settings are not supported.", () => RenderSessionMenu());
                return;
            }
            if (menuHostRecipe is { SupportsNativeCampaign: true }) {
                classicStep = ClassicHeroStep.Campaign;
                RenderSessionMenu();
            } else {
                StartRosterGame(LocalGameStart.New, ClassicDifficulties[index]);
            }
        }, BackToClassicHeroList, itemsWraps: true, selectedItem: classicDifficulty);
    }

    /** The quest campaign step, in the style of selgame's speed step; Esc returns to the difficulty. */
    private void OpenClassicCampaign(NativeMenuCanvas canvas)
    {
        var hero = selectedHero!;
        NativeMenuNavigation? navigation = null;
        var screen = NativeGameSetup.QuestCampaign(() => navigation!.Select(), () => navigation!.Escape());
        var on = menuHostRecipe?.DefaultNativeCampaignFor(hero, connectionOptions?.ContentManifestHash) == true;
        navigation = OpenClassic(canvas, screen.Elements, NativeHeroSelection.GameBackground + ".pcx", index => {
            var (name, description, _) = NativeGameSetup.Campaign[index];
            NativeGameSetup.Focus(screen, name, description, text => WrapClassicDescription(canvas, text));
        }, index => StartRosterGame(LocalGameStart.New, ClassicDifficulties[classicDifficulty],
            enableNativeCampaign: screen.List.Items[index].Value == 1), () => {
            classicStep = ClassicHeroStep.Difficulty;
            RenderSessionMenu();
        }, itemsWraps: true, selectedItem: on ? 0 : 1);
    }

    /** UiErrorOkDialog over the current screen; closing it rebuilds the screen, as native does after its dialogs. */
    private void ShowClassicMenuError(string message)
    {
        if (sessionMenus is not { NativeVisible: true } view) return;
        var canvas = view.ShowNative();
        var painter = canvas.Painter;
        var sheet = NativeMenuDialogs.PopupSheet(hasCaption: false, error: true, painter.FrameCount("ui_art/dvl_lrpopup") > 0);
        var (width, height) = painter.FrameSize(sheet, 0);
        var text = NativeUiTextLayout.WordWrap(message, NativeMenuDialogs.PopupTextWidth(width),
            painter.Metrics(NativeUiFonts.Size(NativeUiFlags.FontSizeDialog)));
        var closed = false;
        void Close()
        {
            if (closed) return;
            closed = true;
            canvas.Pop();
            RenderSessionMenu();
        }
        var popup = NativeMenuDialogs.OkPopup(null, text, sheet, width, height, Close);
        try {
            canvas.Push(popup.Elements, classicPalette, null, _ => Close(), Close, playSounds: false);
        } catch (InvalidOperationException error) {
            GD.PushError(error.Message);
        }
    }
}
