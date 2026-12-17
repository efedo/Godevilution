# Classic UI survey: front end and menus

Temporary planning file (docs/ai). Read-only survey of master 5d278cb00 by implementer A; nothing was built or run.

Effort: S is up to 1 day, M is 2-4 days, L is 1-2 weeks. Estimates include focused tests but no live captures.

"Native" means DevilutionX's replica of the original screen in `legacy-native/ui`. All menu art is in the private UI pack (`GODEVILUTION_NATIVE_UI_PACK`, loaded by `NativeUiAssets`). DevilutionX menus use these fonts:

- `fonts/{12,24,30,42,46}-*` with the `ColorUiGold`/`ColorUiSilver`/`SilverDark` translations;
- `ui_art/focus16/focus/focus42` spinning pentagrams for list focus;
- `ui_art/smlogo` for the small logo;
- `SfxID::MenuMove`/`MenuSelect` for menu sounds (`UiPlayMoveSound`, `UiPlaySelectSound`).

`NativeUiAssets.Font(size, palette, translation)` can already render these fonts. No menu uses the focus sheets, the `smlogo` logo or the popup and scrollbar art yet.

| Screen | Native source and art | Godot today | Gap to an exact replica | Effort |
|---|---|---|---|---|
| Startup and intro movies | `application/diablo.cpp` startup, `ui/movie.cpp` `play_movie`; `gendata/logo.smk`, `diablo1.smk` | Native. `NativeScreenPresentation` with `NativeMoviePrograms.Intro` (Splash and Intro options), attract movie from the idle timer in `SessionMenuPresentation` | Mostly done. Check the skip keys (any key or click) and the fade into the title. The Intro and Splash settings must move into a settings menu. | S |
| Title | `ui/menu/title.cpp` `UiTitleDialog`; `ui_art/title`, `ui_art/logo` (animated), copyright line in font 24 | Native art. `NativeMenuScreenPresentation` (`NativeMenuScreen.Title`, logo frames, 7 s timeout) | The copyright text line is missing or unverified. Check that any key or click dismisses it to the main menu, not over a temporary panel. | S |
| Main menu (Single Player, Multi Player, Replay Intro, Show Credits, Exit; Support in DevilutionX) | `ui/menu/mainmenu.cpp` `UiMainMenuDialog`/`MainmenuLoad`; `ui_art/mainmenu` (+`w`), `smlogo`, `UiList` font 42 gold with `focus42`, version string font 12 silver-dark, attract timeout | Temporary. `SessionMenuPresentation` panel built in `Main.SessionMenus.cs` `RenderSessionMenu`: Single Player, Multi Player, Settings, Support, Show Credits, Direct Connect, Exit. There is no Replay Intro. | Needs the whole screen: background, logo, gold list with the pentagram focus, menu sounds, keyboard, mouse and pad navigation, and the version string. Add Replay Intro. Move Settings and Direct Connect to DevilutionX-style extra entries (Settings sits after Show Credits in DevilutionX). | M |
| Hero select (list, stats, Delete, OK, Cancel) | `ui/menu/hero/hero_selection.cpp` `selhero_List_Init`, `SelheroListFocus`, `SelheroSetStats`; `ui_art/selhero`, `ui_art/heros` portraits, stats in font 12, title font 30, list font 24, `UiArtTextButton` OK/Delete/Cancel | Temporary. A Heroes page of plain buttons (`Name (Class)`) plus New Hero | Needs the portrait and stat block (level, strength, magic, dexterity, vitality), the six-row list with "New Hero" first, OK/Delete/Cancel, the delete yes/no dialog (`ui/menu/yes_no_dialog.cpp` with `ui_art/lrpopup` or `spopup`) and the difficulty indicators. | M |
| Hero create (class, name) | `SelheroClassSelectorFocus/Select`, `SelheroNameSelect`; "Choose Class" list, "Enter Name" `UiEdit` font 24, name generator (`SelheroGenerateName`), class portrait from `heros` | Temporary. New Hero page with a text field and a class OptionButton. `CharacterSetupPresentation` is a separate temporary direct-connect form. | Needs the class list with the portrait and base stats shown on focus, the native text edit (caret, 15 characters, allowed characters), the name prefill rule and the error popup (`ui/menu/ok_dialog.cpp`). | M |
| Load or New Game ("Save File Exists") | `SelheroLoadSelect`/`SelheroLoadFocus`, `ui_art/selgame` | Temporary. A SinglePlayerGame page with Load Game, a Difficulty choice, a Quest campaign On/Off choice, New Game and Delete Hero | Needs the two-entry native list. Difficulty and the quest campaign are additions and belong in a DevilutionX-style setting or a selgame difficulty step; original single player had no difficulty choice. | S-M |
| Difficulty and speed | `ui/menu/multi/game_selection.cpp` `selgame_Diff_*`, `selgame_GameSpeedSelection`/`selgame_Speed_*`; `selgame` background, description text in font 12 | Temporary OptionButtons (`AddDifficulties`); speed only in Options | Needs the list screens with descriptions, `IsDifficultyAllowed` (character level), and the speed step for multiplayer games created by the host. | M |
| Multiplayer connection and game selection (Create, Join, password) | `ui/menu/multi/connection_selection.cpp` (`selconn`), `game_selection.cpp` `UiInitGameSelectionList`, `selgame_Password_*`; `selconn`/`selgame` art, game list | Temporary. MultiplayerGame, CreateGame and JoinGame pages: game name, difficulty, password; Direct Connect page with endpoint and resume token | The host supports local roster games and direct connect only. A classic flow can map Create and Join to `selgame` and the password edit. The connection choice (`selconn`) maps to Local, Direct and later Online; the providers and their descriptions are new text. A game list needs host discovery (`LocalDiscoveryDirectory` exists for local games). | L |
| Credits (and Support) | `ui/menu/credits.cpp` `UiCreditsDialog`/`UiSupportDialog`, `CreditsRenderer::Render`; `ui_art/credits` (+`w`), `support`, dialog font with white translation, scroll | Native. `NativeMenuScreenPresentation` Credits and Support (font 12, scrolling clip) | Check the scroll speed, clip box and font against `CreditsRenderer` (it uses `FontSizeDialog`; the client uses font 12 at size 16). Small. | S |
| In-game Esc menu (Save Game, Options, New Game, Load Game, Quit Game) | `ui/gamemenu.cpp` `gamemenu_on`, items list; drawn by `ui/menu_framework.cpp` (`gmenu_*`): `data/bigtgold` font 46, `data/pentspn2` spinners, `data/option`/`optbar` sliders, item sounds | Temporary. `RenderInGameMenu` in `SessionMenuPresentation`: Options, Help, Save Game, Load Game, Exit to Main Menu, Quit Game, Resume | Needs the native overlay over the dimmed world: the big gold font, pentagram spinners, the native item order and enable rules (multiplayer omits Save and Load), New Game (= Exit to Main Menu), Esc and Enter handling, and the gmenu sounds. Help is an addition. | M |
| Options submenu (Music, Sound, Gamma, Speed, Previous Menu) | `gamemenu.cpp` `GamemenuOptions`, `GamemenuMusicVolume`/`SoundVolume`/`Brightness`/`Speed`, sliders via `optbar`/`option`, on/off text toggles | Temporary. `OptionsPresentation` mixes the native five rows with about 30 added settings in one scroll list | Split it: a native five-item gmenu with sliders (the audio, brightness and speed rules already exist in `NativeAudioSettings`, `NativeBrightness`, `GameSpeedLimits`), and a separate DevilutionX-style settings menu for the rest. | M |
| Death screen and restart | `ui/panel/control_panel.cpp` `DrawDeathText` (font 42/30 gold, red `pause.trn` world tint); restart through `gamemenu`/Esc (`gamemenu_restart_town`) | Mostly native. `NativeScreenPresentation` death tint (`pause.trn`, red fallback), text in native fonts 42/30, restart Button | Make the restart prompt a plain native text plus the Esc key rather than a Button. In single player the native game menu opens with only the Load Game and New Game style items. | S |
| Victory and ending | `diablo.cpp`/`movie.cpp`: `diabvic1-3`, `diabend`, `loopdend` movies, then the main menu | Native. `NativeMoviePrograms.Ending(class)` | Verify the return to the classic main menu after the loop is dismissed. | S |
| Loading screens | `ui/load_screens.cpp` `LoadCutsceneBackground`, `DrawCutsceneForeground`, `PickCutscene`; `gendata/cut*` art, palette progress bar; `ui/menu/progress.cpp` `prog_bg`/`prog_fil` for the connection dialog | Native. `NativeScreenPresentation` cutscene and bar (`NativeScreenRules.Select`, `NativeLoadFade`) | Missing: the connection or network progress dialog (`UiProgressDialog`, `ui_art/prog_bg` and `prog_fil` with a Cancel button), which is a status text today. | S-M |
| Shared widgets | `ui/menu/diabloui.cpp` (lists, focus, `UiPlayMoveSound`/`SelectSound`, `UiAddLogo`), `scrollbar.cpp` (`sb_bg`, `sb_thumb`, `sb_arrow`), `text_input.cpp`, `dialogs.cpp`, `ok_dialog.cpp`, `yes_no_dialog.cpp`, `ui_art/cursor` | Partial. The cursor and fonts are available, and Godot buttons play native interface cues (`NativeInterfaceCue` Focus, Select, Back); nothing else exists. | Build these once: a 640x480 scaled menu canvas with art list items and focus spinners, a scrollbar, text edit, popups and the menu sounds. All the screens above depend on it. | M-L |

## Settings to expose through a DevilutionX-style settings menu

Source: `godot-client/Devilution.Client.Protocol/ClientOptions.cs`, edited in `OptionsPresentation.cs` and persisted in `user://settings.cfg` (`Main.ClientOptions.cs`).

- Native gmenu Options: music volume and mute, sound volume and mute, gamma (brightness), game speed.
- Start-up: Intro (Off, Once, On) and Splash (None, Title, LogoAndTitle). These are not editable in the menu today.
- Display: fullscreen, resolution width, scaling (Responsive, Fit, Integer), VSync, FPS limit, zoom, color cycling, show FPS, smooth lighting.
- Gameplay: quick cast, grab input, pause on focus loss, mute on focus loss, show store item graphics.
- Audio: walking sound and its volume, item pickup sound, auto-equip volume, audio device.
- Interface additions: floating item info, ground labels, monster type, enemy health bar, life and mana values, experience bar, high contrast, helper overlays, diagnostics.
- Language.
- Key and pad bindings (`ClientBindingsPresentation`).

`settingsmenu.cpp` (`UiSettingsMenu`) is the model to follow: categories, then entries, a description line, list values and pad timers. It uses the same `UiList` widgets as the other menus.

## How the interface is chosen today

There is no interface option, setting or launcher flag.

- Menus are temporary whenever the client runs with persistent options (`Main.InstallSessionMenus` returns early unless `persistentOptions`). Persistent options are off headless and during acceptance phases other than presentation capture.
- Native art screens (title, credits, support, help, movies, loading, death, HUD panels) appear only when their packs are configured (`GODEVILUTION_NATIVE_UI_PACK`, `GODEVILUTION_NATIVE_MOVIE_PACK`; `NativeUiAssets.Catalog` is null otherwise). The temporary controls remain as the fallback.
- Hook points for a classic/debug switch:
  - a new `ClientOptions.Interface` (Classic, Debug) persisted in `settings.cfg`;
  - an override such as `GODEVILUTION_INTERFACE` with a `run-godot-client.ps1 -Interface` parameter;
  - a choice in `InstallSessionMenus`: classic menus need the UI pack and fall back to Debug when it is missing.
- Acceptance and journey bots drive the temporary controls by node name (`HudSections`, `Routes`, `Travel`, `CancelTravel`, `SessionMenus`, `GameOptions`, `PreviousMenu`, `CharacterClass`, `Connect` and others; see `Acceptance/AcceptanceControlLayout.cs`). The debug interface must keep those names, and the bots should run with Debug forced.

## Headline gaps

1. All menu screens with choices (main menu, hero select and create, load/new, difficulty, multiplayer, Esc game menu and its options) are temporary Godot panels. Only the non-interactive screens (movies, title, credits, support, help, loading, death text, ending) use native art.
2. There is no shared native menu toolkit: art lists with pentagram focus, big gold gmenu font, sliders, scrollbar, text edit, popups and menu sounds. It is the prerequisite for every interactive screen. This is the largest single item.
3. Options are one mixed list. The classic interface needs the native five-item gmenu plus a separate DevilutionX-style categorised settings menu for the roughly 30 extras and the bindings.
4. Multiplayer in classic form is limited by the host: local roster games and direct connect only, with no game list or provider selection.
5. There is no classic/debug switch yet. It must default bots to Debug and keep the debug interface's node names stable.

Total rough estimate: about 5-7 weeks of implementer time for the front end. The toolkit is about 1.5 weeks; the screens are about 3-4 weeks; the settings menu is about 1 week.
