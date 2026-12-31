# Godevilution Changelog

Notable implementation milestones are summarized here. Current work and open
acceptance gates are tracked in [working status](migration-status.md); verification
is summarized in [test history](test-history.md). Protocol and architecture
contracts stay in their existing guides.

- Agent rules add a tiered test schedule (focused checks per batch, full suites per merge, live Godot runs only at milestones) and disk hygiene: temporary and staging data must be deleted after every run.
- Native startup and ending movies, cutscene loading progress, palette fades and the death/restart screen use private setup schema 18.

## 2026-12-31

- The bundled libpng is 1.6.58 (was 1.6.38), the version upstream DevilutionX uses. The old one looked for the classic Mac OS header `fp.h`, which stopped the iOS build with current Xcode.
- Killing a pack's leader no longer drops the connection. Its followers kept pointing at the dead leader until their next move, which snapshots refuse; as in the original, they are now released at once. A dead follower also leaves its leader's count, so the leader keeps walking, and a wounded Scavenger leaves its pack to feed (command-log version 13).
- Gold in the wallet always matches the piles in the backpack. Dropping a pile and then depositing the same gold, stash transfers and repeated deaths could duplicate it. A save whose totals disagree keeps the larger one, settled at the hero's first item, store or gold command (command-log version 13; older logs replay unchanged).
- Floor pickups try an empty weapon hand and the belt before the backpack, or go to the cursor while the Classic inventory is open. A held item is kept on a crowded death and when changing games. Stable-catalog items roll the original affix dice.
- Spellbook, speedbook, spell icons, mana costs and item text show the right spell for the 11 base spells whose host and native IDs differ, among them Town Portal, Golem, Guardian and Inferno.
- Scrolls cast from the inventory and belt; before, only Identify did. A spell used while walking stops the hero and then casts, a held right button repeats it, and Heal Other, Resurrect, Telekinesis and class skills use their target cursors.
- Classic shows monster kill history, item outlines and slot colours, hero speech for refused actions, and shrine messages to the right players. It adds `/inspect`, `/seedinfo`, `/ping`, party-portrait inspection, automap types on M, menu fades, cursor and pad repeat. New heroes reuse freed slots, and the ending returns to the main menu even without playable movies.
- The Classic speedbook draws its spell icons. Their position above the panel overflowed the clip calculation, so only the hovered label and border showed.
- Automated windowed runs no longer read or move the real mouse, make no sound and take no focus. `tools/run-hidden-desktop.ps1` runs them on a hidden Windows desktop.
- `test-godot-native-depth-progression.ps1 -QuestStage Diablo -QuestClass Rogue|Sorcerer` plays that class's ending with its own test hero.

## 2026-12-30

- Item generation rolls the original dice again. `cd31ffb0e` (July) had replaced the prefix, suffix, only-good and gold rolls with percent rolls of nearly the same odds, so a seed gave a different item than Diablo, and it dropped the lower-case always-magic list, so plain rings, amulets and staves could drop. The C++ game and the C# native generators are both corrected. Setup schema 27 builds a new profile with the list filled; older profiles have it empty and keep the rolls their saves were made with.
- `LoadObjectData` registers the object behaviors itself, so the recorded Warrior demo replays again.
- macOS and iOS: `fmt/format.h` is included where `fmt::format` is used, which current Homebrew fmt needs, and the arm64 workflows run on `macos-15`.
- Stopping the server on Linux no longer reports an accept that the shutdown itself interrupted as a failure. A simulation turn that was waiting when shutdown began no longer uses the cancelled command scheduler.
- The client pending-command recovery test starts its hero in Town. On level 1 the zombie beside the start could hit the hero just as the second move ran, and the host rightly refused it.
- The level 26 and 32 test heroes use new item seeds that give the same magic gear under the original dice.
- Casting Nova, Immolation or Flame Wave near the edge of a map no longer ends the session. Their missiles stored an aim tile outside the map, which snapshots and saves refuse. The stored aim now stops at the last tile on the map; flight direction and speed are unchanged.
- Walls in front of the hero's room stay see-through after the camera scrolls. Godot reads a `BackBufferCopy` rectangle in screen space, but the client gave scene coordinates, so scrolled walls blended with an outdated, usually black, background and hid what stood behind them. The rectangles of see-through walls and arches now follow the camera.

## 2026-12-29

- Tiles on large floors no longer turn fully bright. Godot's per-instance shader buffer held about 4,096 canvases, two retained floors can need more, and a tile without a slot ignored the light. The buffer is now 8 MB (about 32,000 canvases). Ordinary floors from L3 down logged the same overflow.
- `test-godot-native-depth-progression.ps1 -QuestStage SetLevels -QuestSetLevel <name> -Visible` runs a quest set level in a window and keeps its latest pictures in `.local/captures/set-level-<name>-<stamp>`. The reload check names each difference it finds.
- Quest journey bot: after operating an object it heals and strikes back while a neighbour's hits keep the hero from standing; it used to wait, and died in the Chamber of Bone. In a window it clicks Connect again when the setup form is still open.
- `--hold-clock-until-join true` starts a single-player cohort host with game time held until the first participant is admitted, as menu games already do. Quest journeys use it, so monsters no longer act between a restore and the client's first snapshot.
- Floor pickups fill the backpack in native `FindSlotForItem` order (bottom row, then the right-hand columns). They scanned from the top left, so a few small quest items could leave no room for armor such as Arkaine's Valor. Replay version 12 keeps the old order for older command logs.
- Leoric's tomb places one Skeleton King. Eight extra copies were created around him, and killing one ended the session with a server error. In saves that already hold the extras they drop nothing.
- Leoric's tomb, the Chamber of Bone and the Poisoned Water Supply are lit; they were drawn black, which hid their doors and objects. The Poisoned Water Supply gets its lava light.
- The server logs a failed client's full exception with its stack to stderr. The client still receives only the message.
- Quest journey bot: it expects the saved command number after a reload, counts progress along a detour, allows up to two extra tiles for charging monsters, waits out Zhar's retreats, and retries a refused object click only after a hit. The Catacombs stage uses `warrior-lair.json`.

## 2026-12-27

- The Debug interface's victory banner reads "Victory — Diablo defeated". It printed the hero's difficulty rank as a dungeon level ("defeated on level 1" on Normal).
- `test-godot-native-depth-progression.ps1 -QuestStage Diablo -Visible` runs the Diablo fight in a window, plays the ending movies and credits, checks their length, sound and picture, and keeps the latest frames in `.local/captures/diablo-ending-<stamp>`.

## 2026-12-26

- Saves after a dropped unique: a single-player save was refused on load when a monster dropped a unique item before the hero first entered another L5-L16 floor ("generated without the run's complete prior unique history"). The rebuild now accepts the floor's saved history. Existing refused saves load; the save format is unchanged.
- The Diablo quest stage runs in three launches: open the L16 seals and save in Town, defeat Diablo from that save, reload the victory. `test-godot-native-depth-progression.ps1 -QuestCheckpoint <directory under .local>` keeps the seals save or starts from it, which skips the 15-minute lead-in; delete it after the batch.
- Quest journey bot: it walks to a boss after any attempt without progress (before every attempt for Diablo) instead of only after one without a swing, and it fights monsters that block the way out of Lazarus's lair.

## 2026-12-24

- Set-level arrivals: entering or leaving a set level onto an occupied tile now places the hero on the nearest free tile. An L15 monster on the return tile made the lair's exit refuse silently. Replay version 11 keeps the refusal for older command logs.
- Quest journey bot: Diablo uses the shared boss loop, bounded by kills and damage. The two-restock limit resets after each seal and on fight progress, and potions, belt moves and restocks overtaken by his death no longer fail the run.
- Quest journey bot: the walks to the L16 seals restock in Town at the potion reserve, as the Diablo fight already did.
- Set-level art binding: monster, item and missile art bind through one method on the floor's art depth. Two callers disagreed on set levels (Lazarus's lair, Leoric's tomb, the Chamber of Bone, the Poisoned Water Supply), so every monster sheet was discarded and reloaded each frame; the lair fight measured 65 ms a frame before and 7 ms after.
- The Betrayer and Diablo quest stages use `warrior-lair.json`: the level 32 Hell Warrior with luckier native gear rolls. The Betrayer stage clears the copied write-once evidence before its third launch.

## 2026-12-23

- Chat fixes from the live capture: the Classic chat log (L) is built after its painter, so it exists and the send buttons take clicks, and the belt is hidden while the talk panel is open. The Classic capture reports every failed screen in one run.
- Vendor follow-ups (shops3): a paid Wirt look is saved with the open store (`StorePlayerSnapshot.StoreLookPaid`, omitted when false), so a checkpoint replays the purchase live accepted; vendor rows a floor profile does not bind now drop, restore and pick up on floors through one binding rule; multiplayer premium jewelry is refused even in a catalog restored before vendors are configured; the Classic client waits for the look's own result and returns to Wirt's menu on a timeout.
- Equip displacement (shops2): a two-handed weapon dropped on either hand lands in the left hand and displaces the other hand (ChangeTwoHandItem), and belt or stash items equip into occupied slots (ChangeEquippedItem); displaced items are planned into the inventory before anything moves, or the move is refused unchanged (replay version 10). Wirt's item stays hidden (`StoreSnapshot.item_withheld`) and unbuyable until the visit's 50-gold look is accepted, charged once per visit; rows above the floor profile's bindings resolve through validated content.

- Town vendors and item moves (shops): Wirt's stock follows SpawnBoy (refreshed on Town entry, half-again price) and costs 50 gold to see; Griswold's six premium items follow SpawnPremium, SmithBuyPItem and ReplacePremium and persist with the store (replay version 10 keeps older logs on the old rules). Gold dropped on gold merges, belt moves use CanBePlacedOnBelt, a held item blocks the belt keys, and the hero list shows recorded stats from a new `hero-stats.json`.

## 2026-12-20

- Multiplayer chat and Classic gaps (social): clocked multiplayer hosts relay chat (ChatSend/ChatMessage, proto fields 60-61, hello supports_chat 60) with host-set senders, recipients, a 79-byte valid-text limit and a 5-message burst rate limit; chat is transient and never saved, logged, replayed or hashed. Classic gets the native talk panel (Enter, send toggles, history), player messages, the L chat log, V game info and F9-F12 quick messages, and typing suppresses game keys; Debug shows recent messages. The Classic hero list follows save-slot order, the local game list refreshes every 5 s keeping its highlight, and clicks on stairs, portals and entrances walk to the trigger tile (not under the acceptance harness).
- Classic gaps (social2): held keys, the pad stick and held mouse actions stop while the talk panel is open and a key held through typing acts only after a new press; chat text rejects U+2028/U+2029; send toggles follow the player id. Classic adds the native party portraits (Show Party Information, off by default, Y toggles, multiplayer only; monstertags from open assets, textslid and the player sprites from the setup import), pad movement in the speedbook (HotSpellMove), a level-0 readied spell that stays readied and greyed in human play (scripted runs keep the old selector), the infravision tint on unusable items and the two-handed ghost, and the native `/help` with `/arena` and `/arenapot` refused as unsupported. The Classic capture adds Adria's pages, Wirt's and Griswold's premium pages (Skipped while the host lacks them), Debug at 75% and 200%, the presented 1280x720 window, a held-Run step check (8 then 4 ticks, the one acceptance phase that may run) and the multiplayer talk panel and chat log.
- Classic gaps review (social3): while the speedbook is open the left stick and D-pad only move its cursor (HotSpellMove with the native 200 ms repeat) and nothing walks; a direction held when it closes walks only after a new press. Native player ids come from one function over all players in entity order, so the automap colours, talk buttons and party portraits agree on every client. Store item graphics tint unusable items as stores.cpp does (the belt already did), and atlas palette indices are decoded only for icons that are tinted. The Classic capture fails on any failed screen; the Adria, premium, Wirt (50 gold look fee checked), run, 16:9 window and Debug zoom screens are required, and talk and the chat log are required when the host offers multiplayer.
- Hold-to-run (run): a new rebindable Run action (default T, pad RightStick; free in both profiles and natively, so Shift stays stand-ground) makes every walk run while held: MoveRequested.run asks the host for half the walk ticks per step (8 to 4), kept through native paths, shown by a doubled walk animation with the second footstep at the halved frame four, and pressing or releasing the key mid-walk resends the walk once so the speed changes on the path. Saves omit a false run flag, so walking saves keep their old bytes and older saves load. Single player always allows it; multiplayer follows the host's --allow-run (default true), advertised as ServerHello.run_allowed, and refused commands are rejected as not allowed. Scripted runs never send it. Gameplay settings and the Debug options show the binding.
- Switch key on any layout (play1b): the default interface switch also matches the physical key under Esc, so it works where ` is a dead key or needs AltGr, and the settings text names that key as the layout prints it; an explicit rebind still matches by keycode. The Debug zoom minimum is now 75%, which bounds the zoomed-out view to 4/3 of the frame.
- Play fixes (play2): world hover and clicks follow native cursor selection (sprite pixels first, then the CheckCursorActions tile offsets and selection regions), so doors, sarcophagi, barrels, chests, monsters and floor items are picked on their visible body and outlined; hover outlines in dungeons write palette indices for the indexed world; a press anywhere on the quest text box closes it; Shift+left click attacks in place toward the cursor (a monster under it is attacked, a breakable object next to the player is broken) and repeats while held, never walking. Headless and acceptance runs keep exact-tile clicks (native skips sprite picking there); not modelled: pcurstemp stickiness and the Resurrect/dead-player cases, and the client's light-radius vision stands in for IsTileLit.
- Classic playtest fixes (play1): the window title is plain "Godevilution" (the client is a thin client of the authoritative host; config/name and the user data folder are unchanged). Classic's 640x480 frame keeps its 4:3 aspect, letterboxed on black, and is drawn by a presenter through a new Scaling Filter option (Sharp area-sampling by default, Nearest, Smooth; shrinking always area-samples), which the Debug world zoom shares. Debug gains a world zoom about the hero (50% to 300%, wheel over the world, Page Up/Down, Home resets, saved in the options). ` replaces Insert as the default interface switch in both profiles. The Options page's Previous Menu, pushed over the panel top by the Speed row, takes its click again, and a game menu closed with Esc while its pause is still in flight stays closed.

## 2026-12-17

- Interface switch (cswitch): Classic is now the default interface. Insert (rebindable, same key in both profiles) switches between Classic and Debug at runtime, in game and in the front end, and saves the choice; the settings menu's Interface entry switches at once through the same path. Open panels of the old interface close first, a lifted Classic item returns to its slot, and the open menu is redrawn by the new interface. Overrides, acceptance runs, headless runs and a missing UI pack keep the switch disabled.
- Classic capture switch (capswitch): the windowed Classic capture, the one acceptance run allowed to switch, presses Insert in Town to capture `switch-to-debug` and `switch-to-classic` (frame, Classic canvases, HUD and tooltips checked each way) and the game menu redrawn by Debug; the saved choice lands only in the run's isolated, deleted user data.

- Classic capture harness (C8 prep): `tools/run-classic-capture.ps1` drives a windowed `ClassicCapture` run (the one acceptance phase that may use Classic; headless still forces Debug) through the Classic menus and in-game screens and keeps the PNGs, outlined native-layout references and manifest in `.local/captures/classic-<stamp>`, latest only. Fixes: the Classic menu canvas no longer takes the keys that skip a startup or attract movie drawn over it, and the letters a, c, x and v type into Classic text fields again (only Ctrl makes them edit keys, as in `text_input.cpp`). Classic store buy lists colour each offer by the player's own `CanUseItem`, as `stores.cpp` sets `_iStatFlag`, so usable stock is no longer red, and the belt shows no slot labels besides `DrawInvBelt`'s key over usable items.
- Classic multiplayer front end (C7): native connection list, multiplayer hero screens, selgame (create, join, difficulty, game name, password, address) and the connecting progress dialog. Classic death follows the original 1.09: no death text, and the game menu opens in place of the restart. Save Game stays enabled while an item is held.
- Classic open items (cgaps): native F/G brightness and F2/F3 quick save and load keys; stair, warp, quest entrance and portal hover text in the info box; pad Start opens the game menu while paused; shrine messages only for the local player's shrines; a test keeps the info-box name tables equal to `assets/txtdata`.

## 2026-12-16

- Classic interface (C5b): the original in-game menus (Save Game, Options, New Game, Load Game and Quit Diablo; in multiplayer Options, New Game, Restart In Town and Quit Diablo) with Music, Sound, Gamma, Color Cycling and an added Speed slider; a native settings menu from the main menu; Classic quits without a confirmation.
- Classic text panels (C6): the native stores.cpp store text, gold split prompt, quest log, F1 help, automap caption and character sheet values. Debug keeps its controls.
- Classic speedbook follow-ups: the speedbook has its own canvas layer above the HUD, caches its hotkey names, label widths and town flags per open, the mouse wheel cycles the quick spells anywhere (stores, the quest log and the stash keep it; Ctrl+wheel zooms the automap), Shift+click on the readied-spell button clears the readied spell, and opening the speedbook from the button closes the game menu.
- Host fix: a stash MoveItem uses native CheckStashPaste (the one item under the held item's footprint, refusing two or more); a drop onto a cell covered by a larger item (not its anchor) swaps with that item and places the held item at the requested cell, as native does, instead of throwing after the inventory had changed; every swap is validated before the first change (stale references, displaced items that cannot take the held item's belt (CanBePlacedOnBelt), equipment (a two-handed weapon needs the other hand empty) or stash place), a stash item dropped over its own cells moves, and the Classic cursor now sends these swaps. Native.UiArt links NativeHudGeometry.cs so a clean build compiles.
- Classic interface front end: the native main menu (with DevilutionX's Settings entry and the 30-second attract intro), the single-player hero screens (select with stats, class, name, Save File Exists, delete), the selgame difficulty step and a quest campaign step drawn on the native menu toolkit, all ending in the Debug panel's session actions; the Classic death prompt is plain text and Esc restarts without a confirmation.
- Classic item cursor (C4): click to lift an item onto the native item cursor and click to place, swap or equip it under the native inventory, belt, two-handed and stash rules (the item stays in its host slot until the final move is sent, so a rejected or timed-out move returns it), right-click use, belt digits, Shift/Ctrl transfers, TryDropItem on a world click and when closing the stash, the native stash panel with page buttons and the gold withdrawal dialog, and the GrabItem and item flip cues. Hover outlines now keep bounded per-frame masks instead of atlas images and skip palette index 0.
- Classic control panel: the native info box (item names, colours, stat and power lines, gold, panel and spell buttons, monster, towner, object and player hover text), hover outlines for monsters, towners, objects and players, the level-up button, P/Pause with the host session pause and the native "Pause" text and RedBack tint, and diablo_msg notifications for shrines.
- Classic interface (C0): a new `Interface` client option (Classic or Debug) is saved in settings.cfg and defaults to Debug until the Classic menus land (C5); `GODEVILUTION_INTERFACE` and `run-godot-client.ps1 -Interface` override it for one run, and the client falls back to Debug without the native UI pack. Classic renders world and HUD into one 640x480 frame upscaled by Fit or Integer, hides the Debug tabs, warnings, tooltips, helper overlays and legacy sounds, opens the in-game menu from the panel's Menu button, and uses the native keymap (Q quest log, S speedbook, M automap type, P/Pause pause; the speedbook, pause and automap type keys are placeholders). Acceptance runs force Debug.
- Classic interface: a native menu toolkit (C1) ports DiabloUI and gmenu to Godot components: a 640x480 menu canvas with background and logo art, DrawString text layout (font sizes, colour translations, alignment, spacing, wrapping, caret and PentaCursor), focus spinners at 60 ms, lists with native focus, wrap, paging, scrolling and double click, the scrollbar, the text edit with its byte limit, OK and yes/no dialogs, MenuMove and MenuSelect cues, and the in-game menu with data/pentspin spinners and optbar sliders. Missing art fails with the sheet names.
- Classic interface: the speedbook (C3) ports spell_list.cpp: S, pad A or the readied-spell button open it with the cursor on the readied spell; skill, spell, scroll and staff icons are laid out by type with the town and level-0 grey, the hovered border, label and hotkey names, and the hovered text goes to the info box. A click readies the hovered spell and closes it (as do Esc, Space and help); F5-F8 over an icon assign, move or clear that hotkey, and the mouse wheel cycles the quick spells. Outlined DrawString text gains its black outline.
- Quest journey bot: object approaches replan when a step settles beside its plan or the host refuses it, and are bounded by progress (a shorter route, a kill or an opened door) with a report of the last steps, refusals and nearby monsters; the Betrayer walks to and from the lair use the Warrior's retrying travel, and a lair circle walk retries a stopped click.
- Quest journey bot: Lazarus's lair uses the Hell combat margins (potion pressure, the four-potion escape reserve and pursuit withdrawal) and leaves by Town Portal to restock, since it has no other exit before Lazarus dies. The Zhar, lair and Diablo fights and the lair book and circle walks restock instead of fighting on with an empty belt. Server: Town Portals from set levels (the lair, Leoric's tomb) use the native arrival both ways, as portal.cpp does: the Town arrival shifts one tile southeast and a blocked tile searches for a free one, so a return to an occupied cast tile is no longer refused.

## 2026-12-15

- Quest journey bot: lair walks open the set level's closed L1 doors, which carry no Cathedral door state, and a quest approach at full life fights the pack that seals its only open route instead of giving up.
- Quest journey bot: a Hell stair search that makes no progress for eight settled steps stops steering around threats and takes the shortest route to its stair for the rest of the floor. The stall report lists nearby monsters and each stalled step's tile, path length and first step.
- Quest journey bot: Zhar's fight waits while CounselorAi fades him out and engages again, and a failed fight names the condition that ended it (death, leaving L8, swing budget, out of reach, a fade that never ends, or a kill without quest completion). A quest walk step that a hit sends back to its start tile is retried even when a potion hid the life loss, and an approach that ends on any cell from which the target can be operated is accepted.
- Quest journey bot: a Town Portal is cast only on a tile one native step away (native CanStep refuses a diagonal past a wall corner), and such a portal no longer counts as enterable, so the bot fights for a cardinal route instead of spending its twelve entries. A step refused after a hit knocked the hero one tile is replanned from the new tile.

## 2026-12-14

- Quest journey bot: a fresh-host resume compares the saved command cursor with the server's, not with the new client's empty queue, and names every value that changed, saved and restored (Caves, Cathedral, Betrayer, Diablo and Hell). Ogden's first line is expected under King Leoric's quest. The Leoric journey opens the tomb's south door and its gate lever before seeking him. A potion click no longer fails when its command is acknowledged before the receipt reaches the main thread.
- Quest journey bot: leaving Gharbad uses the farthest reachable stair, since the Tavern Sign room seals the L4 down stair; walks to Zhar open the doors on the way; a retreat whose fight is declined retries its refused step instead of spending the no-progress guard on one tick, and that guard now reports why it ended.

## 2026-12-13

- Quest journey bot: repeats a melee swing once a snapshot shows the hit and the click would apply at the server's `ReadyTick`, instead of waiting for a later snapshot to show Stand. Quest and depth journey logs end with a bounded per-level combat pace record, also after a failure or death. Quest wall limits keep their 200 Hz values and scale up to four times on slower servers; `-QuitAfterSeconds` accepts 7200.
- Fixed a Godot access violation when the client quits, or changes a stream's sample rate, while audio plays: each generator playback now keeps its generator alive through the audio thread's fade-out.

## 2026-12-12

- Quest journey bot: the Cathedral, Catacombs and set-level quests visit Town first and, on L1–L8, return by Town Portal at the section journeys' six-potion reserve instead of fighting on with an empty belt. Deep portal escapes fight the monster on the portal tile and step in as soon as it opens. Kills refund the stalled-walk guard and unique-fight attempts, within hard caps.
- Quest journey bot: Gharbad's walks stop once he offers his next line instead of crossing L4 to the farthest stair; object approaches walk towards a distant monster in a one-tile corridor instead of reporting no path (the L9 Mushroom Patch is open on real seed 0 data); the Hell stage accepts a Warlord killed during the armory rack approach and describes a missing unique; a refused potion reports whether the hero had died.

## 2026-12-11

- Quest journey bot: objects walled on every cardinal side (the L9 Mushroom Patch) are operated from a diagonal, as native allows; stair reveal walks track their own move; kills and closer approaches refund stair-travel attempts (cap 48); Poisoned Water holds for a regrouping pack after a spent chase (at most three holds without a kill); the Hell quest stage restocks potions and Town Portal scrolls first.
- Quest journeys: the Cathedral, Catacombs and set-level runs get 360 s instead of 130 s, since fighting approaches used the whole budget. A run-deadline timeout now names the deadline instead of only the waiting step.
- Quest-chamber healing waits for the applied potion, not for Stand. The potion check accepts an identical potion when a scroll's cast-frame consumption compacted the inventory under the click.

## 2026-12-09

- Worker policy: implementers and reviewer move from Sol 6.2 (`max`, Codex CLI) to Claude Opus 5.5 at
  `medium` effort, run as Claude Code subagents from `.claude/agents/`; no ChatGPT workers for now.
- Native quest campaigns publish InitQTextMsg text and speech for every quest line from the native text table, so Pepin's Ring of Truth reward shows TEXT_POISON5 instead of a numeric placeholder.
- Quest journey bot: approaches open only route doors, fight back and heal while walking, re-approach uniques that drew no swing, and close in on actor-sealed stairs; Hell packs raise the healing margin.

## 2026-11-22

- The live Barbarian Rage test controls startup time and checks the controller at the cast effect tick with passive monsters.
- Catacombs generation retries unreachable hallway layouts, allowing quest seed 44 to start in every campaign mode.
- Native Hell quests resolve solid stair and Town warp view origins through native player placement, preserving generated layouts and save identities.
- The Hell quest journey records a settled checkpoint and verifies the restored command cursor from the fresh host's handshake.
- The base-game quest campaign (D1, Q1–Q8) is implemented. The Town quest journey passes; remaining live quest-journey gaps are recorded as limitations in the work plan.
- Restart tests package the selected host build, isolate Town Portal lifetime from combat, and show stdout and stderr on startup refusal.
- Quest journeys wait for the exact Warlord kill, use the Caves stage budget, recheck occupied Hell stairs, and stock escape supplies for Betrayer and Diablo.
- Cathedral checkpoints retain ranged skeleton emergence. Banner room resync follows native quest phases (command-log v9), and quest journeys open route doors and complete the sign hand-in before descending to L5.
- Cathedral entry admits native ranged skeleton emergence and banner monsters. The quest bot opens blocked stair doors,
  restocks during Hell objectives and verifies exact quest-item pickups.
- The Caves quest journey stages native missile art. The Betrayer and Diablo journeys open the Warlord's armory before descending, and Hell floor admission preserves native overlapping object anchors.
- Quest journeys stage native missile art, and setup schema 26 imports every monster placed by the Cathedral Banner quest map.
- Quest campaigns bind Town residents to the published art pack using the compiled Town fingerprint.
- The Diablo quest journey clears inherited multiplayer settings when starting its solo Save Game host, including on PowerShell 7.

- Snapshot references preserve the native Diablo ending tick. Portal restart and shield-roll tests retain the native v7 combat rules and cover legacy replay.

- Betrayer replay retains the saved lair reveal. Live movie cues precede the greeting, the acceptance run has a matching deadline, and staff placement accounts for the consumed stand.

- Native Betrayer campaigns support Cain's staff hand-in, the Vile Betrayer lair and greeting, and the L15 pentagram unlock. Setup schema 25 adds the private maps and timing.
- Native New Game enables quests by default. The L16 seals unlock Diablo's encounter, class ending and retained kill rank.
- Command-log v8 isolates the native Diablo encounter from older replays. L16 victory preserves other floors and saves the winning hero before the ending.
- Poisoned Water replaces one palette color per game update, with the corresponding transparency colors. Cold resume loads the purified palette.
- Quest-enabled startup and the Anvil of Fury reward use the native Griswold's Edge item and footprint already present in setup schema 23.
- Native quest launches verify the current campaign manifest on New Game and the exact checkpoint manifest on resume.

## 2026-11-21

- Native Hell campaigns include the Warlord's Steel Tome and armory, and Lachdanan's Golden Elixir and Veil of Steel. Setup schema 24 adds private speech timings.
- The game adapter owns campaign-pack validation. Ground-item and restart tests account for native death and shield-block transitions, and portal restart tests clean up failed runs.
- Native set levels support Leoric's tomb, Poisoned Water and the Chamber of Bone with exact returns, retained encounters and loot. Setup schema 23 adds the private set maps and water palettes.

- Native Caves campaigns generate the Anvil of Fury and advance the Black Mushroom chain through Town, combat loot and the Spectral Elixir. Setup schema 22 adds the private Anvil data.
- Opt-in Cathedral campaigns generate native quest rooms, support the Butcher, both sign hand-ins and Gharbad, and retain quest changes on resume. Setup schema 20 supplies the private room data.
- Opt-in Catacombs campaigns use native Magic Rock, Blind, Valor and Zhar rules and generate the Chamber of Bone entrance.
  Setup schema 21 publishes the private maps. Valor resumes from the saved pedestal frame and native item pool.
- The opt-in Town quest preview selects native quest pools before generation. Setup schema 19 supplies the Wounded Townsman, and the Butcher journal survives host restore.
- Hellfire is out of scope; the work plan, status and inventory no longer list it as open work.
- Native streams replace seeded hit and item-power rolls in command-log v7 and replay fixture v2. Quote-capable peers must bind purchases. Authored replay stock and drops use the recorded rules from activation. V7 rolls authored arrows at contact, rolls eligible melee shields even on misses, applies drop affixes in native order, and completes signed-steal deaths on authored floors.

## 2026-11-20

- Test class fixtures share compiled Cathedral depth content and PowerShell startup for data guards. Process and restart checks retain independent runs.
- The bound store offer test reads basic-buy.json from the replay fixture tree the shared manifest now copies.
- Table-driven catalog conformance preserves all 408 shape, ID, reference, round-trip and schema-version cases and retains focused catalog-specific mutation tests.
- Shared snapshot admission tests exercise the host validator and client model with named monster cases.
- Launcher and acceptance tests use named behavior cases for launch routing, receipts, and evidence. Documentation checks validate local links and published inventories.
- Archive-free tests reproduce historical movement, trap, item and checkpoint regressions.
- One replay manifest drives both test runners and names each fixture and its additional checks in failures.

- Native panel, dialogue, automap and movie art, full sound and music, and original options in the temporary menus are implemented.
  The Release presentation capture, Godot audio underrun probe and Town smoke passed. See [milestone verification](test-history.md#2026-11-20--art-audio-and-menu-milestone).

- Depth journeys refresh melee aim before spending a swing, credit new ground on detours, and fight from cover instead of advancing into packs or incoming acid.
- Cached Godot imports cut repeat staging imports from 56 s to about 6 s. `-TownSmoke` exercises the shared Town controls at 200 Hz.
- Launches delete staged projects and retain bounded logs. Test projects fail on temp leaks and `tools/check-temp-leaks.ps1` checks captures, journeys and CI tests.

- Replay versions 3–6 cover Deathspit's native `AiRanged` acid with retained aim and target,
  reserved-tile melee and standing-player Town Portal entry before missiles. Older versions use their recorded rules.
- Native melee aim publishes during swings and survives cohort restore. Blocked short returns resume stair recovery.

- Shallow journeys explore quiet floors, regroup before pursuing new packs, and reach rejected long return routes through bounded steps to the same stairs.

- Shallow descent stops for emergency defense. Movie capture measures decoded playback through the mixer.
- Shallow journeys disengage earlier, keep Town Portal scrolls and route around visible acid.

- Native inventory, spellbook and Town shop panels use the imported artwork and drive authoritative item and trade actions. The character sheet wraps labels beside their native stat fields.

- Depth journeys reserve healing for Town recovery, clear object-route blockers one at a time, and replan Hell revisits as they walk.
- Presentation capture waits for visible movie frames and sustained audio. Town greetings use the native text and voice lookup, and the native HUD shows connection status only during reconnects.

- Depth journeys disarm item targeting before transfers, dismiss native dialogue before the next control, and restore the HUD after quick use.

- Native HUD tabs stay inside the viewport, and depth journeys verify stats on the visible character sheet.
- Native missile setup imports translated Acid Puddles, Inferno segments and Counselor Flash effects spawned by unique monsters.
- Effects, speech, music and movie audio start with primed, driver-sized queues and refill independently of rendering.

- Native panels use the original character fields, show spell power and shop prices, confirm sales, and open resident topics in a dedicated scrolling dialogue. Generated dungeon automaps receive their tile grid.

- Presentation capture seeks native monster damage with a bounded passive walk, records life samples, and verifies the Town restart before opening menus.

- The native spellbook shows learned level-zero spells as Unusable, and each Town resident rolls their own gossip.

- Native vendor sell lists match server quotes to the carried item's location, slot and stable ID.

## 2026-11-19

- The opt-in presentation capture drives the native roster and Town/L1 UI, saving private step screenshots and mixer playback counts.

- The art, sound and menu batches (A1–A4, B1–B4, C1–C3) and their review fixes are merged. The temporary batch plan is removed.

- A4 keeps restored victory banners on reconnect, protects the death countdown from menu pause, and primes movie audio at handoff. The Lazarus movie awaits the quest encounter and greeting completion.

- The front end plays the native intro, title and attract movie, opens Help, Support and Credits, and saves remapped keyboard/gamepad controls, language and additional local options.
- C3 review fixes focus-pause input and retries, controller dialogue and keypad bindings, spell readiness and persistence,
  item pickup audio, UTF-8 language labels and startup without title art.
- Setup reclaims obsolete art generations after current markers and running client leases release them.
- B2 publishes native gameplay sound cues to a transient client stream with unchanged checkpoints.
- B3 plays admitted native world sounds, variants, footsteps and speech through the client mixer.
- B2 review aligns combat sound draws with native, preserves old command-log replay and leases capture packs.
- B2/B3 follow-up verifies the Magma strike, PvP, Fire Wall, protected charge and full-inventory pickup RNG boundaries,
  preserves feedback across reconnects, and leases depth journey packs through staging.
- C2 adds roster, host/join and game menus with authoritative single-player pause and save/load.
  Options expose walking volume now that B3 plays footsteps.
- C2 review keeps multiplayer hero and stash progress across local games, applies native entry levels and name
  rules, and preserves single-player menu pause through reconnects and partial ticks.
- Menu verification adds trusted dedicated hero transfers, refreshes newer progress on rejoin, and fixes packed join
  replay, legacy name projection, spell and controller targeting, and authored pickup audio.
- Hero handoffs now authenticate the trust group and roster, preserve newer shutdown saves, and keep endpoint resume.
  Single-player New Game reconnects from existing saves and a spent scroll clears spell readiness.
- Roster reconnects require a pinned host key and owner proof. Multiplayer saves use their ancestry to detect and retain divergent progress.
- Cohort commits recover interrupted multiplayer archive writes.
- Legacy handoffs require ancestry proof to replace progress, and bounded histories leave room for hero saves.
- Create Game recovers interrupted multiplayer archives. The menu can keep an unavailable game's copy separately and use the last save.

- Worker policy: implementers and reviewer move from Sol 6.1 to Sol 6.2, still at `max`
  reasoning through the Codex CLI.
- Depth journeys select Cathedral, Catacombs, Caves or Hell, enter through native saved-hero Town
  entrances and check only that section's combat, draws and fresh-host retained floors.
- A1: setup imports native UI panels, cursors, menu and loading-screen art and bitmap fonts
  into a private catalog. Repair publishes a complete new generation before retiring the old packs.
- Setup schema 15 combines A2's AMP tables and HUD labels with A3's indexed world art and TRNs.
  A3 applies native shading and dungeon color cycling.
  Native vision enables wall masks, foreground follows native ordering, and petrified corpses draw shatter art.
- A3 review fixes keep published art readable, fingerprint infravision overrides, replay older cohorts,
  and match native shatter timing, palette rolls, cycling and indexed wall blending.
- Setup schema 16 adds B1's validated native audio and repairs earlier builds through staged publication.
- B1 review: schema 17 binds and checks the required audio pack, fingerprints loose WAVs and uses the
  native intro to select the soundtrack. Effects refill independently of rendering.
- B4 binds native music to the menu and admitted dungeon family, and adds native interface cues.
- C1 adds persisted game-menu Options with shared gamma/brightness and negotiated single-player speed.
- B4/C1 review aligns music load and retry, volume controls and the ground-label toggle with native behavior.
  Normal launches import legacy staged settings once, and each window saves only its own edits.

## 2026-11-18

- Caves and Hell lines (2.8a–f): combat parity fixes, bot healing, potion reserves and
  Town Portal escape; shallow travel checks heal and continue instead of retreating.
- Native Adria stock (4.21): offer-bound purchases; stock refreshes on stairs, warp, Town
  Portal and death restart, and is preserved across host resume.
- Carried Witch scrolls accept trusted legacy item aliases; connection closes log the
  original fencing cause; reconnects keep the displayed snapshot's art identity; cohort
  restore allowance raised to 180 s.
- Journey bot hardening for Town Portal escapes, route blockers, chests and melee chases; all
  nine headless journeys pass, including Town→L16 Hell.

## 2026-11-16

- The Caves (2.7a–2.7g): the dungeon chain is parameterised by family; setup builds L9–L12
  inputs; a port of `level_l3.cpp` generates the Caves, which populate as native with Caves
  doors and Nova chest traps; L8 leads to L9–L12, the Caves Town warp and the multiplayer
  clvl 13 gate work, and floors resume on a fresh host. Snakes, Storm, Mega and Succubus
  families fight as native, and the client draws L9–L12 with native art and lava light
  (setup schema 10). A clvl 24 Warrior drives the new Town→L12 journey.

- Solid objects, object art, portals and smooth lighting (2.6j–2.6m): chests, sarcophagi and
  other solid objects block walking, pathing and client prediction whether opened or not,
  and objects draw at their native anchor. Setup imports art for every object L1–L8 can
  place (braziers, candles, banners, books, wall torches and the rest), animated from a
  presentation-only server cursor (protocol ObjectSnapshot.native_animation, field 51).
  Town Portals, mana shield, reflect and etherealize use native art; non-native helper
  overlays (action rings, target lines, life bars, floating numbers) are off by default
  under one setting. An optional smooth lighting mode blends light per pixel; the native
  per-tile look stays the default. Player art picks its armour, weapon and shield by the
  native item type. Held walking and attacking follow pointer events, and scripted visible
  runs ignore the physical mouse.
## 2026-11-14

- Items, missiles and lighting (2.6f–2.6i): setup imports native item drop animations and
  icons and native missile sheets; floor items, panels and the cursor show native item art,
  and missiles draw with native frames, directions and impacts from presentation-only
  server cursors (protocol `ProjectileSnapshot.native_animation`, field 58). L1–L8 are lit
  from native player, object, monster, missile and Town Portal lights; Town stays lit. The
  journey bot intercepts retreating ranged monsters and attacks anything adjacent.

- Native monster art (2.6e): setup imports a fifth pack with every L1–L8 monster's native
  sprites and colour variants, and the client draws monsters standing, walking, attacking,
  hit, using specials and dying in eight directions, with corpses on their last death
  frame, instead of coloured squares. Snapshots gain presentation-only monster and corpse
  art identity and action cursors (protocol fields 101–103 and corpse 5–8), outside
  canonical hashes. Existing setups rebuild once.

## 2026-11-12

- Bounded late-input retry (2.6d): when the host refuses a still-valid, ledger-backed intent as
  `TooLate`, the client retries the latest one at most twice with a raised adaptive lead;
  cancelling or choosing a new route drops it, and acceptance correlates outcomes by intent.
  A death during acceptance route selection is now reported as a death. An experimental
  in-fight healing policy for the journey bot was reverted because it lost more journeys.

## 2026-11-10

- Game speed (2.6c): `+`/`-` run a single-player host at 1x–20x through an additive, negotiated
  `GameSpeedRequest`/`GameSpeedAck`; multiplayer speed is fixed by `--game-speed`. The host clock,
  late tolerances, command lead, polling and presentation follow the scaled rate; ticks, saves and
  checkpoints are unchanged, and hosts above 1x refuse clients without game-speed support.

- Lighter, steadier client (2.6a): negotiated snapshot references skip unchanged geometry and
  idle bodies, and snapshots carry only the receiving player's level (walking in Town:
  33 KB to 1.6 KB per snapshot; idle allocation 30 MB/s to 0.2 MB/s). The presentation clock
  corrects excess lead, so walks no longer freeze on their last frame after the server drops
  ticks. Faster native path searches (mean 14.5 to 2.3 ms per command) and bounded, cached
  client prediction (unreachable clicks 844 ms to 4 ms) remove stalls. Town residents and
  cows draw at their native offset and are selected as native does. Using a potion clears
  the item selection. Skipped checkpoints are retried. `run-godot-client.ps1
  -ClientBuildConfiguration Release` and `tools/run-auto-capture.ps1` (an automated windowed
  Town capture) support measurement. Older peers keep complete snapshots; saves are unchanged.

- Brightness slider: the Hero panel shows a Brightness slider below High contrast with
  DevilutionX's brightness range (0–100, step 5, default 0). It applies live and stays in
  step with G / Shift+G; the tone curve is now a full-screen pass over the world, HUD and
  menus, hidden at 0 so the default frame is unchanged. Settings files without the value
  load 0.

## 2026-11-07

- Responsive, smooth play (2.6a): the local player and both cameras share one fractional
  position with bounded click and keyboard prediction; walking actors keep native cell
  occlusion; known actions render through their interval; snapshots poll every 100 ms while
  moving; the command lead adapts to measured round trip and jitter with a 50 ms floor; held
  walking no longer waits on unrelated commands. Atlas paths are cached, terrain drawing is
  retained, HUD panels update on change, per-frame cloning moved to snapshot time and the
  client runs at 60 FPS with VSync (headless acceptance stays uncapped). An opt-in frame
  capture (`GODEVILUTION_CLIENT_FRAME_CAPTURE`) records per-second costs. Wire and saves are
  unchanged.

## 2026-11-06

- Trapped sarcophagi (2.5d): opening a trapped L1–L4 sarcophagus keeps its native loot or skeleton
  release and fires the linked wall trap on the next object update, one-shot across resume. Clients
  accept armed sarcophagi and type-48 trap triggers; older clients refuse them. The journey gains
  `-RequireTrappedSarcophagus`.
- Theme room objects (2.5c): fountains, goat shrines, cauldrons, bookcases, book stands, decapitated
  bodies, armor stands and weapon racks work natively on L1–L8 and burning crosses burn; tick-end Mana
  Shield cleanup now follows missiles as native. Identify scrolls from theme objects publish instead of
  fencing the cohort. Trap firing carries its tick in two additive wire fields so short trap missiles
  are provable at 200 Hz. The journey gains `-RequireThemeObject`.
- Fast test suites (T1): most live-host client tests run against an in-process host, in parallel at
  200 Hz; client timing tests use a fake clock through a new `TimeProvider` connection option; slow
  live-host, launcher and matrix tests carry `Category=Slow` and run in their own CI step. Default
  client, server and Diablo runs now take about 14, 37 and 30 s. Test hosts may pass the additive
  `--skip-floor-entry-warmup` option.

## 2026-11-05

- Vanilla shrines (2.5b): all 25 non-Hellfire shrine effects run natively on L1–L8 with their
  messages, multiplayer scope and resume retention. A rejected snapshot now ends the session at
  once instead of stalling, and the journey gains `-RequireShrine` and a startup stall detector.
- Traps, chests and drops (2.5a): trapped doors and chests fire native missiles on L1–L8 and survive
  resume; drops keep native item levels. Host and client now admit every legal trap missile, and a
  Familiar's Lightning no longer fences the host. Mechanical file splits are included.

## 2026-11-04

- Cheaper capture (P5): a timed checkpoint builds a detached state graph under the lock and validates
  and encodes it on the writer thread, taking the Debug L8 lock hold from 174 ms to about 9 ms. File
  bytes are unchanged, and a failed encode is reported and retried without fencing the host.
- Debug command logs (P3, P4): Debug hosts and clients log commands, receipts and checkpoints on a
  background thread. `--replay-command-log` reproduces a later checkpoint byte for byte and
  `--compare-client-command-log` checks a client log against the host's.
- Worker policy: Opus 5.5 plans and orchestrates a reusable pool of two Sol 6.1 implementers and
  one Sol 6.1 reviewer at `max` reasoning, run through the Codex CLI.

## 2026-11-03

- Clock-gated command lead: the client's tick projection is pulled back by each snapshot to what
  the snapshot's age allows and stops 1 s past the last server evidence, and the round-trip lead
  stops at 500 ms, so a slowed server cannot leave a command waiting seconds ahead.
- Level-entry ticks: the server compiles its code fully optimized at first use, enters every
  floor once on a throwaway run at startup on a background thread, and the live warp no longer
  re-checks state that cannot have changed between prepare and commit. On a Release server at
  200 Hz, L2 entry went from 343 to about 120 ms and L5 from 570 to 186-242 ms.
- Acceptance bot no longer starves the client's main thread: a failed target search stops
  and yields instead of repeating on one snapshot (485 ms a pass to 25 ms), door retries wait
  for a frame, and above 20 Hz tick budgets cannot end a stage within 3 s of wall time.
- 200 Hz journeys: the server clock is paced by the tick rate. One read grants at most 50 ms
  of game time, and time spent executing ticks counts against the next read, so a stalled host
  slows the game instead of catching up in a burst. Live hosts accept a late gameplay command
  on the current tick for up to 2 s; store and stash commands keep their rescheduling window.
  The client corrects its clock backward from probe replies, polls snapshots proportionally
  faster above 20 Hz, and takes its command lead from the median probe rather than the largest,
  so one slow probe cannot schedule a command seconds ahead. The bot accepts a successful
  duplicate receipt from a retransmitted command.

## 2026-11-02

- Background checkpoint writes (batch P2): timed cohort checkpoints capture under the
  authority lock and write on their own thread, one at a time. A failed timed write
  is logged and retried next interval instead of fencing the host. Admission, the
  last disconnect, reload and shutdown wait for it and still publish synchronously.
  On the L8 cohort this moves 72 ms off the lock; 174 ms of capture stays (P5).

## 2026-11-01

- 60 Hz fight hitch (batch P1b): native vision rays looked up each cell in a sorted
  list of every wall and blocker on the level, for every monster on every tick. A
  hash set now answers that lookup, and monster visibility finds its level without
  copying the level list. L3 monster ticks over 15 ms went from 762 to 5 in a
  60 Hz journey, which now passes with resume on the Debug server.
- Timed cohort checkpoints (persistence batch P1): clock-gated cohort hosts advance
  every tick in memory and acknowledge commands and serve polls without writing. The
  cohort checkpoints every `--checkpoint-interval-seconds` (default 30), on clean
  shutdown and when the last player leaves; a crash loses play since the last one.
  Cohort format 2 keeps each participant's retired client sequence and its last 256
  receipts; format 1 saves are refused with the folder to delete. `ServerHello`
  carries `host_instance_id`; after a host restart the client reschedules pending
  commands the host never received from the restored tick.
- Tick-rate synchronization test: `ClockGatedPlayStaysSynchronizedAtTheHostTickRate`
  plays three clock-gated steps against a live host at 9, 20 and 41 Hz and checks the
  advertised rate, the host clock and that each step lands on its scheduled tick.
- Clock-gated command lead: the client schedules each command ahead by the largest
  timing-probe round trip of the last 10 s (at least 100 ms) instead of the largest
  ever seen, so one server stall (1.3 s while L5 generated) no longer delays every
  later input. Retransmission keeps the largest round trip, so slow acks are still
  waited for. The Warrior's L5 melee went from 36 to 10 ticks per swing at 20 Hz;
  a TooLate swing is retried.
- Depth journey speed-up: `test-godot-native-depth-progression.ps1 -TickRateHz` runs
  the server faster than real time (automated non-performance phases only).
  Acceptance waits count game ticks when the rate is not 20 Hz, with a wall-clock
  backstop, and the timing file records melee reactions. Draw and melee-receipt
  failures now report their state.

## 2026-10-31

- Catacombs ranged and missile monsters (batch 2.4b): on L5–L8 Skeleton and Goat
  archers, Acid Beast and Poison Spitter, Magma Demon and Blood Stone, and the
  Familiar run the native SkeletonBowAi, AiRanged, AiRangedAvoidance and BatAi with
  their Stand, Delay and ranged-attack modes. Their AI state (var1/var2, goal) lives on
  the actor and the ranged attack on its native animation cursor; Arrow, Acid,
  AcidSplat, AcidPuddle, MagmaBall, MagmaBallExplosion and Lightning are native
  missiles on their projectiles, with native CheckMissileCol, PlayerMHit and
  MonsterTrapHit. The new state is saved only in the Catacombs cohort format; saved C2
  ranged actions and Arrow flights still finish under their old owners. A seven-lane
  native ranged AI trace joins `tools/run-native-oracle-parity.sh`. The mapper,
  validator and client keep the AcidSplat and AcidPuddle identities; MagmaBallExplosion
  draws as generic monster magic until its art lands. Cohort capture no longer asks a
  native monster Arrow for a C2 flight owner.
- Depth journey timing: `test-godot-native-depth-progression.ps1` prints, per launcher
  run, the time outside the Warrior journey and the journey's wall time against server
  ticks by step kind (travel, fight, Town, checks), from a `<phase>-timing.json` the
  acceptance writes even on failure. The first L5–L8 runs were fully clock-bound (clock
  share 1.00). A Warrior that steps onto stairs while clearing a pack now walks back.
- Catacombs melee monsters (batch 2.4a): on L5–L8 Zombie, Fallen, Skeleton, Scavenger,
  Sneak (Stalker/Unseen), Goat melee, Fat, Bat, Gargoyle and Horned Demon fight with
  native AI: Sneak fade in/out and its Retreat goal, Delay timing, var1/var2 stand
  records, and the hit and attack sound draws. Fade and Sneak state are saved only in
  the Catacombs cohort format; older formats refuse them. Live Acid flights keep their
  native missile identity in the mapper, validator and client. A ten-lane native AI
  trace joins `tools/run-native-oracle-parity.sh`. The depth journey kills on every
  floor to L8 (trapped Catacombs doors are skipped until 2.5) and gains
  `-FirstFightDepth` for development runs. `warrior-l8` is now clvl 18 in Catacombs
  plate: in breast plate it ran out of potions against L6–L8 packs.

## 2026-10-29

- Render the Catacombs (batch 2.3): with the native packs, L5–L8 draw native L2 floors,
  walls and specials under `l2_1.pal`, the player's dungeon animations, and chests,
  L2 doors (42/43), traps and barrels from a new `native-object-catalog-catacombs.json`
  beside the Cathedral object catalog. Profiles carrying the Catacombs pack bind L5–L8 to
  the `catacombs` location; the scene pack gains a third family. Existing two-family
  scene packs and Cathedral object catalogs still load. The native scene capture also
  exports the L2 art. The depth journey requires native draws on every floor down to
  its target. Lighting, palette cycling and wall blending stay open for every level.

- Single-player Town warp (batch 2.2c): L5's warp-up (piece 558) returns to Town at
  (49,22) and sets the Town's `WarpUnlocks` Catacombs bit, as native `WM_DIABTWARPUP`;
  the Town is rebuilt with its warp opening (same closed-Hell choices and catalog
  fingerprint), and (49,21) then leads to L5 at any clvl. The unlock is saved in the
  existing Town checkpoint; older single-player saves without the warp pair restore
  with it closed. Warp gates (clvl, first entry, Town warp) now come from trusted
  content on restore, which also fixes 2.2b multiplayer restores losing the clvl 8 gate.
  The client can click native Catacombs doors (42/43). Live C2 Arrow flights no longer
  fail snapshot validation, and a floor with a killed Catacombs archer restores on a
  fresh host. The headless depth journey at `-TargetDepth 5` opens L5's doors, takes
  the warp-up and the Town warp, and resumes with the warp open.

## 2026-10-28

- Multiplayer Catacombs (batch 2.2b): with the Catacombs pack, native multiplayer runs
  L1–L8 with native multiplayer rules on L5–L8 (full monster life, 150% scatter,
  multiplayer shrine, item and spell pools). The multiplayer Town opens its warp tiles;
  the warp at (49,21) takes clvl 8+ players to L5 (entered first by `TownWarpDown`),
  lower levels are turned back one tile south, and L5's warp-up returns to (49,22).
  Floor entries may now skip levels; the optional cohort field `CatacombsEntry`
  records a Town-warp entry. `tools/run-native-oracle-parity.sh` adds multiplayer
  Catacombs theme-pass and chest captures; `test-godot-native-multiplayer.ps1
  -TargetLevel 5 -TestParticipant` sends two clvl 8+ Warriors through the warp.

- Cohort checkpoints off the poll path: clock-gated cohort polls serve the last durable
  tick, saving every 20 ticks or on a due command; format 13 writes geometry once (24→14 MB
  at L8). L8 poll median drops from about 1.6 s to 60 ms; older formats still load.

- Descend to L5–L8 (batch 2.2a, server): the Catacombs pack (1.1.0) adds the `l2.amp`
  automap; the native Town run continues by stairs to L8 under run identity
  `native-town-l1-l8-v1`, generating Catacombs floors on first entry for all three
  classes. Cohort format 12 saves their doors, Gargoyle phases, ranged actions and
  Arrows. 1.0.0 profiles keep the L1–L4 run and format 11. A stair crossed mid-path
  no longer changes level: like native CheckTriggers, it fires only once the walk
  stops there. The protocol envelope cap is 4 MiB, since snapshots carry every
  entered level's geometry (about 1.2 MB at L8).

- Catacombs in the profile (batch 2.1): setup builds the L5–L8 metadata (L2 geometry,
  levels 5–8 rules, L8 books) from the archive into the all-class profile as a fifth
  pack; the server exposes it as `NativeCatacombsMetadata`. Older profiles still load.

## 2026-10-27

- Combat processor split (batch 1.7): `DiabloCombatCommandProcessor.cs` (18,387 lines) moves
  whole members, in order and unchanged, into twelve partials for player attacks, spells,
  monster AI, missiles and player death; the main file keeps state and entry points.

- Shared per-level state (batch 1.6): ten level-keyed registries in `DiabloWorldState`
  (population owners, door levels and owners, monster phases, ranged mappings, floor
  entries) are one `LevelState` per level; both floor admissions share adoption and item merging.

- Two-player native smoke closed (batch 1.5b): both multiplayer phases wait until
  L1 draws both participants natively, and `test-godot-native-multiplayer.ps1
  -Windowed` runs the pair windowed, saving each client's capture of its peer.

- Two-player native smoke (batch 1.5b, headless): `tools/test-godot-native-multiplayer.ps1`
  runs `NativeMultiplayerJourney` (a Warrior and a Rogue each kill on shared L1) and
  `NativeMultiplayerResume` (both restore on a fresh host and take their next
  command). Native item occupancy now marks every participant on a level (native
  `dPlayer` index + 1) instead of refusing a second player, and barrel collision
  resolves the player by that index.

## 2026-10-26

- Multiplayer native Cathedral (batch 1.5a): the all-class native profile hosts
  multiplayer. The first participant's class generates the run; others pick any
  class. Cathedral generation follows native multiplayer rules: no monster life
  halving, 150% scatter counts, the multiplayer shrine list, and Resurrect/Heal
  Other in the spell, staff and item pools. Monster AI reseeds per tick as native
  `MonsterSeeds`. The native fresh-population oracle gains a multiplayer capture
  (`test-cathedral-fresh-population.ps1 -Multiplayer`), and the launcher accepts
  `-Multiplayer` with the native Town profile and the `NativeMultiplayerCreate`
  phase. Healer Resurrect stock and multiplayer Town warps stay open.

- Playtest controls (batch 1.4): left click on the floor walks instead of casting
  the class skill (the spell selector's fallback made every floor click a cast);
  holding the button or a WASD key keeps walking (WASD are now screen-relative);
  left click attacks monsters and right click casts the readied spell on empty
  tiles. G / Shift+G add DevilutionX's brightness tone curve, saved per user.
  World art samples nearest-pixel. The launcher reads the server log as one string
  so a partly written log no longer fails port detection.

- Native CI repair: format `legacy-native/` and `test/` with clang-format 18;
  build `replay_fixture.cpp` only into `replay_test` (3DS); fall back to
  `app_fatal` in the content manifest without exceptions (Switch); fix stale test
  includes, the `pack_test` rename, `path_test` matchers and SDL3 fills. Delete
  the workflows whose packaging `2fe67d708` removed (Linux cross, MinGW, Win9x,
  XP, MSVC, PS4, PS5, Xbox, Xbox One, Amiga, Vita, Miyoo, OpenDingux, RetroFW);
  Linux SDL1 and macOS now build without packaging. Six pre-existing native test
  failures (pack, writehero, Wirt purchase, timedemo) remain open.

## 2026-10-25

- Rendered slice (batch 1.4): the Warrior depth Journey checks native scene,
  player and resident draws in Town and on each of L1-L4, and drives the Hero,
  Items and Trade panels with real controls (class skill, weapon to the
  inventory and back, Smith buy and sell). `test-godot-native-depth-progression.ps1
  -Visible` runs it windowed with a capture per floor and panel; the launcher
  allows a window for that phase only. Route travel takes an optional caller
  interrupt.

- Cathedral L1-L4 by default (batch 1.3): the all-class profile's new
  `NativeDepthJourney`/`NativeDepthResume` phases take an ordinary-melee Warrior
  from Town to a target floor (one XP kill per floor, Town healer and Pepin's
  potions between floors) and back, then prove every floor retained on a fresh
  host. `test-godot-native-depth-progression.ps1` accepts the all-class profile
  with `-TargetDepth` and `-TestParticipant`; acceptance-only
  `--test-participant` starts a played hero (level, attributes, gear) from
  `tools/native-test-heroes/`. Remove the `run-godot-cathedral-playtest.ps1`,
  `-depths-` and `-doors-` launchers; their profiles stay available through
  `run-local-client.ps1` parameters.

## 2026-10-24

- One native profile for all supported classes (batch 1.2): native setup now
  builds a format-6 all-class Town profile whose class progression has one start
  row each for Warrior, Rogue and Sorcerer. The new all-class adapter activates
  one native run per class and keeps the run the first participant picks or a
  resumed cohort validates against; the setup screen offers all three. Add a
  headless Rogue Journey/Resume (`test-godot-native-classes.ps1 -Class`). Class-bound
  profiles, adapters and saves are unchanged.
- Fix the 1.1c default launch, which put saves outside the profile's `sessions`
  folder that the Town launcher requires: setup now keeps each profile at
  `profile-<content hash>` with its saves, reused while its content is unchanged.
- First-run native setup (batch 1.1c): `run-godot-client.ps1` now finds the
  player's `DIABDAT.MPQ` (remembered `-DiabloArchive`, `GODEVILUTION_DIABDAT`, the
  DevilutionX data folder, the GOG registry, usual install folders), builds the
  Warrior and Sorcerer Town profiles and all four art packs once per input
  fingerprint with the new `tools/Native.Setup`, and starts native Town; without
  an archive it explains and starts the authored content. The art importers take
  `--archive` (with the open `assets` layered in as native does) instead of an
  extracted tree. Fix two launcher profile checks that split CRLF rows wrongly on
  Windows PowerShell 5.1.
- Assign planning to Claude Opus 5.5 and supervision to Astra 5 (medium), with
  a fixed pool of two Sol 5.6 implementers and one Sol 5.6 reviewer at
  extra-high effort. Workers run focused checks only; the supervisor runs the
  broad suites once per batch.
- Add `Cathedral.Playtest --export-native-sources` (batch 1.1b): C# ports of the
  native item, spell, monster, object, unique-monster, level-rule, Cathedral SOL
  and cursor-footprint loaders build every native profile compiler input from the
  player's archive, the open assets and source constants, with no native engine.
  Warrior and Sorcerer profiles compiled from it are byte-identical to the
  native-built ones. Open-data tables are pinned in
  `test/fixtures/native-open-metadata` and checked in CI.

## 2026-10-21

- Fix the native Cathedral barrel useful-item test fixture: its canonical
  healing/mana potion rows now carry no spell, matching the native IDI rows
  required by useful-item selection since 2026-10-16. Production behavior is unchanged.
- Restore the authoritative-parity CI gate: the content-contract validator accepts
  live overlays that derive their schema from the base manifest (still rejecting
  stale literals), keeps the schema wording check in the content README only, and
  CI installs both the .NET 8 and .NET 10 runtimes the managed projects target.
- Fix two store consumable tests that used a dead default player (refused since
  `17b114a54`) and two launcher contract expectations stale after script refactors;
  move the Trap Disarm launcher test to the shelf with its launcher.
- Align the C++ replay model's seeded HorkDemon action roll with the managed
  native stream (one GenerateRnd(100) draw), restoring the autonomous multiplayer
  fixture that diverged when `60287c872` updated only the managed side.
- Make CI's Linux build and tests portable: pass the proto3-optional flag to protoc
  older than 3.15, run the standalone-host package test against the matching
  build configuration.
- Report a poisoned clock-gated lane's failure when host cancellation ends the
  connection before its writer observes it, and make the observer-fault test fail
  only the command's publication so it no longer races a periodic checkpoint fault.
- Lengthen the Warrior block window in the live PvP shield-block test's content
  overlay so loaded runners cannot sample snapshots on either side of it.
- Render the Godot client with Forward+ on Vulkan by default and disable the
  OpenGL compatibility fallback; a client test pins the project settings.
- Regenerate the archive-free native oracle corpora in CI and run their managed
  parity comparisons; restore the Cathedral chest capture's dropped sixth lane.
- Add the worker guide (batch contracts, porting, verification, documentation
  budget, stop rules, reviewer checklist), a Phase 1 batch queue, and a current
  session handoff that no longer points at frozen Catacombs work.
- Switch the worker pool to two GPT-6.1 Sol implementers plus a separate GPT-6.1
  Sol reviewer that never reviews its own work.
- Run the Sol implementers at medium reasoning effort and the reviewer at
  extra-high effort.
- Fix the intermittent live PvP shield-block test: the legacy seeded hit roll
  depends only on `(tick ^ ids) mod 4` early in a game, so attempts that kept
  landing on one tick residue could all miss. Attempts now cycle residues, and
  failures report per-attempt state. The roll itself is an open defect
  (inventory 2.8). The live towner-travel helper now retries a move rejected
  `TooLate` after catching its model up to the host tick.
- Revise the work plan: mark Phase 0 done, move a rendered human-playable
  Town→L4 slice and a two-player smoke into Phase 1 ahead of the refactors,
  specify first-run setup end to end with automatic profile rebuilds, and record
  which proven Catacombs pieces Phase 2 reuses.
- Split Phase 1 batch 1.1 into the C# MPQ reader (1.1a), C# semantic table export
  (1.1b) and first-run setup (1.1c). Add `tools/Native.Archive`, a faithful C# port
  of the pinned `mpqfs` read side (crypto, sector streams, PKWARE explode), with a
  native `mpqfs` oracle run in CI against a synthetic archive and `spawn.mpq`.
  The redistributable `spawn.mpq` uses multi-method zlib sectors, so the reader
  decodes PKWARE and zlib sectors as `mpqfs` does; bzip2 sectors are refused.
- Poll the legacy snapshot-timing client test until its fake server observes the
  snapshot request instead of assuming the ACK arrives within 20 ms.
- Adopt the playable-first recovery plan in the work plan, status and inventory.
  Shelve all unfinished drafts on `wip/phase0-shelf` (one commit per group), move
  root clutter to `.local/` and ignore the runtime files that created it.

## 2026-10-20

- Add distinct C2 monster Arrow owners with native fixed-point flight, collision-
  time Q6 hit/block/RNG, lifetime and current/retained source facts. Preserve
  pending flight across detached floor admission and pause it off-floor.
- Add repeated native Arrow traces, scoped movement/player comparisons and owned
  processor/monster-impact checks. Existing C1/profile contracts remain unchanged;
  complete missile families, live chest/wall effects, travel and additive C2 cold
  restore remain open.

- Add C2 ranged release clocks for Skeleton/Goat and Magma/Acid/Deathspit, bound to
  exact floor, actor and missile identities. Preserve pending modes across detached
  floor admission; advance actual reserved-archer emergence before ranged admission.
- Compare nine repeated native controller traces and verify processor pause/resume,
  native Acid sound/damage RNG and stale-owner refusal. Native Arrow flight/impact, live
  chest/wall effects, family profiles, travel and additive cold restore remain open.

- Add class-bound C2 initial owners, source-bound door registries and detached
  multi-floor admission. Admit all 32 qualified Warrior/Sorcerer inputs and pass
  63 focused owner, command, item, phase and Cathedral continuation checks.
- Retain armed C2 door links and bridge four native elixir identities explicitly.
  Preserve old Cathedral semantics and refuse live C2 chest/armed-door effects
  until their owners exist; family profiles, travel and cold restore remain open.

- Add explicit internal item-family ownership for Catacombs pools and operation
  generation while preserving public Cathedral guards and existing save formats.
- Add C2 ordinary/TCHEST loot and intrinsic trap plans, disarmed-chest behavior,
  linked-wall flag preservation and complete native object classification. Compare
  30 prepared native operations; live floor/effect ownership and cold restore stay open.

- Extract immutable native population bindings behind the existing Cathedral API.
  Preserve C1 generation fingerprints, object lifecycles and retained-floor restore
  while preparing separate Catacombs owners; 25 focused C1 integration cases pass.

- Add distinct Catacombs actor admission, frozen Gargoyle wake/animation phases,
  active-order pack wake, bounded ranged-skeleton emergence admission and native
  Fat Special cursors. Preserve effective unique
  AI and refuse the new fields in existing cohort formats.
- Add source-bound L2 door operations, occupied-close and sync/frame behavior;
  preserve independent collision blockers. Keep floor owners, trapped-chest
  operations, ranged timing, family profiles, travel and cold restore open.

- Compose complete native Catacombs fresh encounters, items, themes and level-ready
  light/vision/automap state through shared internal phases and distinct C2 APIs.
- Preserve Cathedral contracts and derive class inputs/history independently;
  compare all 32 native cases, 44 controlled theme branches and saturated pools.
  Keep playable actor behavior, profile/travel integration and cold restore open.

- Add distinct Catacombs population/automap metadata and offline compilation,
  verified semantic-source hashes, L8 story bindings and unchanged Cathedral schemas.
- Extend shared initial phases through explicit internal family contexts: generated
  theme ordering/reservations, L2 doors/torches, L8 books, barrels and trapped chests.
  Compare all 32 native initial stages; retain separate version-1 reference bytes.

- Add pure seeded Catacombs L5–L8 generation and semantic TIL/SOL materialization,
  preserving retained retry seeds, theme ordering, entries and generated L8 stairs.
- Add repeated native geometry and complete prepared-class population references,
  with explicit hero/history inputs and test-only same-process restoration guards.
  Keep managed population, playable family activation, travel and cold restore open.

- Add the optional original Cathedral L1 object family: eight CEL sheets and ten
  native IDs, complete atlas preflight and exact current authoritative frames.
  Preserve generic controls, native centering and visible broken-barrel residue.
- Qualify all 48 source frames, published atlas pixels and production native draw
  anchors. Add ordinary Warrior chest before/after draw evidence and exact cold
  object/collision retention; keep other live lifecycle art and rendered parity open.
- Project all 11 original Town residents from the active authoritative catalog,
  with stable cow instances, strict wire validation and unchanged save/hash contracts.
- Import optional original human/cow CEL art into a content/Town-bound catalog;
  preserve every native pixel, direction, anchor and prepared frame-order/delay edge.
  Draw residents with whole-family atlas preflight and bounded cosmetic Town time.
- Verify complete resident anchor roaming through actual class controls, retain
  explicit fallback and keep native initialization RNG/cold animation phase open.
  Use ordinary destination waypoints and bounded post-draw clock/snapshot readiness
  before unchanged cold-state/receipt checks; export native-class timing diagnostics.

## 2026-10-19

- Add distinct format-5 Warrior/Sorcerer Town profiles and a strict v11 owner for
  semantic fine/coarse/special/protected geometry, native provenance and typed
  mutation replay. Preserve older profile/save bytes and shared simulation RNG.
- Bind canonical human/cow collision without changing Smith scenery, and qualify
  Town/Cathedral drawing, Smith/Pepin controls and exact cold retention through
  both headless class journeys. Keep default adoption and full rendered parity open.
- Draw optional identity-bound native scenes with one isometric camera/pointer
  transform, native diagonal traversal and special placement, bounded textures
  and whole-family atlas preflight. Keep explicit fallback and parity limits.
- Record actual Cathedral raster/entity draws in class journeys and explicit
  Town fallback on cold restore. Walk toward ranged targets until they are visible
  before ordinary clicks; retain combat, resource and exact-resume gates.
- Add a bounded optional client-only Town/Cathedral CEL/MIN/TIL/SOL importer,
  explicit palettes, content/level bindings and hashed PNG atlases. Preserve native
  MIN remapping, first-use frame types, floor/foliage masks and special anchors;
  compare every native piece/special and published pixel before client adoption.
- Add an MPQ-free Town geometry builder with separate fine/coarse channels,
  native warp policy, conditional Hive/Grave/fountain changes and exact generation
  RNG. Keep general DUN validation and existing runtime profiles unchanged.
- Add an isolated headless native Town/scene oracle and a 191-case managed
  composition comparison, including retained state and all native entry kinds.
- Add an optional client-only original-player CL2/PAL/TRN importer and validated
  native catalog. Preserve native run spill, opaque palette zero, original anchors
  and source-frame/playback-cycle differences in ordinary PNG atlases.
- Bind native class/equipment/facing/action art to admitted content and explicit
  Town/Cathedral levels, with bounded texture residency and observable fallback.
  Retain generic packs and add native pixel/atlas comparisons and class draw checks.
- Add explicit class-bound native Warrior/Sorcerer profiles, canonical preparation
  validation, starter-item bindings and class-safe admission/cohort restoration.
  Preserve legacy Rogue compiler bytes and profile/save identities.
- Add native birth-tuple comparisons and ordinary-control class journeys with
  Repair/Recharge, spell sources and exact cold checkpoints. Keep route travel
  active while a server-owned native walk path remains pending between actions.
- Consolidate Godot session return/rejoin, joined cancellation/scene cleanup,
  confirmed resume credentials and current-model HUD callbacks. Preserve pending
  command and bookmark refusal before returning to setup.
- Scope local native setup to admitted Rogue identity using client-only endpoint
  class hints; preserve remote/default choices, empty launcher-cleared hints and
  resume identity. Add focused regressions and headless menu/cold-resume checks.

## 2026-10-18

- Refresh the clean-session handoff for the renamed trees and completed local
  artifact cleanup (about 17.2 GiB); retain current inputs, build caches and
  unique sources while preserving gameplay WIP.
- Rename `godot/` to `godot-client/` and `Source/` to `legacy-native/`; update
  build, launcher, CI, test, translation and documentation paths. Keep runtime
  identities, session directories and existing gameplay work unchanged.
- Reconcile contributor, protocol, client, content and build documentation with
  current profile scope, versioned state and the synchronized plan/status/inventory.
  Remove superseded run dossiers from guides; keep concise outcomes in test history.
- Add a brief near-term work plan and require synchronized updates with working
  status and the numbered feature inventory at meaningful work changes.
- Expand the feature/gap inventory into stable numbered subitems with individual
  status, current scope and remaining work, including full graphical and release closure.
- Separate current working memory, numbered feature gaps, implementation history
  and scoped test history; remove obsolete archives and use Git for past versions.
- Add opt-in held entity attacks for the native-depth client. Repeats follow
  authoritative receipts and action readiness; release, focus loss and identity
  changes stop new inputs without rewriting queued commands or retries.
- Add native-depth buffered ranged follow-ups during movement and an active bow
  attack. Preserve the in-progress action, latest valid target and cold-resume
  state; legacy commands and saves retain their prior behavior.
- Add four-floor native Cathedral owners, content activation and cohort v10,
  including native destination walking and fresh-host retention. Focused native
  and managed coverage is in place; full L3/L4 combat acceptance remains open.
- Reduce clock-gated response work while preserving durable receipts, FIFO order,
  publication fences and exact retry behavior. Add negotiated physical clock
  samples, command-boundary snapshots and in-flight duplicate snapshot reuse.
- Cache immutable presentation geometry and encode checkpoints once, preserving
  canonical snapshot/save bytes and invalidating on door or barrel mutations.
- Match native TCP latency settings on both endpoints without changing framing,
  cancellation or reconnect semantics.

## 2026-10-14 to 2026-10-17

- Add native Cathedral chests, sarcophagi, barrels and linked arrow traps to the
  opt-in progression profile. Preserve native object mutation, loot, reserved
  actor release and trap timing through cohort cold restore.
- Complete the scoped native Rogue L1 Town/combat/earned-equipment route and the
  first L2 combat/XP continuation. Keep this profile separate from legacy launch
  defaults and older cohort formats.
- Add explicit Pepin healing purchases, native pinned shop stock, and atomic
  refusal of consumable use by dead players.
- Add clock-only timing probes and FIFO authority turns for periodic saves,
  response capture and command admission, retaining legacy transport behavior.

## 2026-10-12 to 2026-10-13

- Add native-derived movement, attack/cast timing and action-phase contracts
  while preserving default profile behavior. Full native tick/frame integration
  remains a separate parity requirement.
- Add authored Cathedral combat and loot content, actual-control equipment and
  Town service flows, and fresh-host retention checks for the opt-in profile.
- Add command-phase observations for acceptance and diagnostics without changing
  serialized gameplay state or using observations as simulation authority.

## 2026-10-07 to 2026-10-08

- Add validated native quest-pool selection and level-entry policy with explicit
  profile identity, preserving existing constructors, packs and save defaults.
- Harden ruleset-bound restore and host recovery; keep compatibility loaders and
  legacy sessions available while rejecting mismatched opt-in checkpoints.
- Add isolated headless performance and gameplay workloads with process ownership,
  bounded evidence and clean shutdown checks. These workloads do not certify
  broader release budgets or full campaign acceptance.

## 2026-10-04 to 2026-10-06

- Add ordered authoritative command ticks and actor-scoped execution while
  retaining legacy APIs and strict durable-before-acknowledgement behavior.
- Add native Cathedral object, trap-disarm, loot and combat characterization with
  explicit opt-in activation. Keep incomplete gameplay routes out of accepted
  completion claims.
- Improve Godot scene lifecycle, reconnect, menu and process cleanup, with
  isolated headless checks and explicit limits on rendered acceptance.

## 2026-09-29 to 2026-09-30

- Add the Godot 4 client vertical slice for authoritative movement, combat, loot,
  inventory, Town services, save/resume and server recovery.
- Add optional multiplayer sessions, reverse-order fresh-host resume and shared
  world state while preserving single-player and preview defaults.
- Introduce negotiated clock-gated command scheduling, correlated timing probes,
  immutable retries and server sequence floors. Keep admission rules and existing
  wire/save compatibility intact.
- Add explicit Cathedral level-one generation and content-owned entry metadata;
  authored replacements are validated and isolated from base content.
- Add bounded performance recording and improve checkpoint publication while
  retaining durability and failure fences. Measurements remain workload-specific.

## 2026-08-10 to 2026-08-13

- Establish the .NET 8 Domain, Data, Diablo, Engine and Server.Host boundaries.
  Move gameplay rules and state out of the executable host; keep Protobuf mapping
  and transport adapters at the server boundary.
- Add validated content packs, stable catalogs, canonical identity and semantic
  compatibility checks, with legacy manifests and native golden identities kept
  readable.
- Externalize native player classes, starting loadouts, spells, items, monsters,
  quests, level generation and object behavior into validated content catalogs.
- Expand server-owned combat, projectiles, status effects, player resources and
  monster AI with native-derived RNG, damage, timing and blocking behavior.
- Preserve `LICENSE.md` unchanged while replacing inherited project guidance with
  Godevilution-specific architecture, build and migration documentation.

## 2026-07-28 to 2026-07-31

- Build the first authoritative gameplay boundary for movement, resources, combat,
  experience, events, portals and vendor operations.
- Add server-owned world entities, monster movement and attacks, drops, object
  activation and quest progress, with native client projection and save/restore.
- Complete the initial Godot client vertical slice with Protobuf transport,
  acknowledged controls, snapshots, events, procedural presentation and HUD flows.
- Add shared C++/C# replay fixtures for movement, combat, stores and objects to
  keep deterministic state and content identity aligned.

## 2026-07-20 to 2026-07-26

- Establish authoritative sessions, bounded Protobuf transport, command retry and
  deduplication, durable saves, canonical state hashes and reconnect handling.
- Add external content catalogs and module-owned store transactions, inventory,
  equipment, belt and wallet state; preserve native item identity and pricing.
- Begin moving native gameplay data and behavior behind validated tables and
  registries, including monsters, portals, item generation, quests and objects.

## 2026-06-13 to 2026-07-02

- Introduce `World`, `Level`, `Player`, `Monster`, `Actor` and `Bestiary` state
  boundaries, moving global gameplay ownership into explicit domain objects.
- Replace legacy dungeon entity arrays and tile storage with level-owned pools and
  a unified Tile API; migrate lighting, automap, stores and related managers.
- Reorganize source domains and utilities, remove compatibility shims, and move
  active-mod and game-data reload ownership behind managers and typed events.
