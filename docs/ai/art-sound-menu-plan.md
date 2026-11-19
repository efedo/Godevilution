# Art, sound and menus plan (temporary)

User order 2026-11-19: (1) all remaining artwork, (2) full sound and music, (3) all original menu options in the temporary interface. No journeys/QA until all three are done; unit tests per batch. Delete this file when complete.

Sequence: A1 (impl2) and A3 (impl1, after section journeys) -> A2 -> B1/B2 -> B3/B4 -> C1/C2 -> C3 -> A4 (needs B1, C2).

Audited **master `1ff5325de`**, read-only. Native sources are under `legacy-native/`, rather than `Source/`. Below, `C/` means `godot-client/Devilution.Client/`; asset paths refer to archive contents.

Setup schema 12 already publishes seven packs: players, scenes, towners, objects, monsters, items and missiles. Town–L16 world art is substantially implemented. The largest omissions are UI artwork, native screen flows, audio/music and movies. Some older documentation rows predate the completed world-art batches.

**A. Artwork**

| Remaining category | Current implementation / fallback chooser | Native source |
|---|---|---|
| Resource HUD, globes, belt surround and buttons | Godot labels/buttons in `C/HudPresentation.Layout.cs:28–65`; item icons exist, native panel artwork does not | `ctrlpan/panel8.cel`, `p8bulbs.cel`, `panel8bu.cel`, `p8but2.cel`, `talkpanl.cel`, `talkbutt.cel`; `items/duricons.cel` |
| Character, inventory and spellbook presentation | Generic tabs, grids and lists in `HudPresentation.Layout.cs:72–93`; native item icons already work through `HudPresentation.NativeItems.cs` | `data/charbg.*`, `data/charbut.cel`, `data/inv/{inv,inv_rog,inv_sor}.cel`, `data/spellbk.cel`, `spellbkb.cel`, `spelicon.cel` |
| Stores, dialogue, quest log/text, stash, information boxes and gold splitting | Functional controls and text in `HudPresentation.Layout.cs:95–143` and `HudPresentation.cs`; native frames, typography and scrolling presentation missing | Native panel/textbox assets, `data/textbox2.cel`, `textslid.cel`, `quest.cel`, `ctrlpan/golddrop.cel`; inspect `legacy-native/game/stores/`, `qol/stash.cpp`, `ui/panel/` |
| Fonts, decorative glyphs, spell/status icons | Default Godot text/control styling; presentation-pack localization is not native typography | `fonts/*` and native/open CLX replacements; `data/pentspn2.cel`, spell-icon sheets and native font metrics |
| Normal/action/menu cursors, selection outlines and loot labels | Held items already use native icons in `HudPresentation.NativeItems.cs:56–76`; other pointer modes retain ordinary UI cursors; native outlines/labels incomplete | Remaining `data/inv/objcurs.cel` frames; `ui_art/cursor.pcx`; native outline/label drawing is procedural |
| Visible automap | No native map renderer; `HudPresentation.cs:1134` reports a map-open event as text | Procedural drawing from `levels/{towndata,l1data,l2data,l3data,l4data}/*.amp`; discovery, markers, zoom and pan from `legacy-native/ui/automap.cpp` |
| Title/main/hero/network/settings/help/credits screens | Plain setup form in `CharacterSetupPresentation.cs:77–117`; generic HUD thereafter | `ui_art/{title,mainmenu,swmmenu,logo,smlogo,selhero,selgame,selconn,heros,credits,focus*,*popup,but_sml,prog_*,sb_*}.pcx`; native/open widescreen CLX where available |
| Loading screens, fades, death/victory presentation | State changes and text, rather than native sequences; victory is a Godot label in `HudPresentation.Layout.cs:59–65` | `gendata/{cutstart,cuttt,cutl1d,cut2,cut3,cut4,cutportl,cutportr,cutgate}.{cel,pal}`; native text overlays and fade logic |
| Intro, quest and ending movies | No Godot movie playback/import pipeline found | `gendata/{logo,diablo1,fprst3,diabvic1,diabvic2,diabvic3,diabend,loopdend}.smk`, including embedded audio |
| Remaining world fidelity | Palette cycling/random palette selection, indexed light translations, wall transparency, native foreground phases and some visibility transitions remain incomplete; see `WorldPresentation.NativeScene*`, `NativeLighting*` and `legacy-native/engine/render/` | Existing CEL/CL2 plus `levels/*data/*.pal`, TRNs and native render/light rules; these are mostly rendering work, not additional sprite sheets |
| Special/content-dependent coverage | Quest/set-level and Hellfire/Nest/Crypt coverage is incomplete; exact NPC talk/quest phases and corpse variants still need qualification. Spectral Arrow retains the ordinary-arrow path: `AuthoritativeNativeMissilePresentation.Lighting.cs:48` | Quest-specific `levels/*`, `objects/*.cel`, `monsters/*/*.cl2`, `missiles/*.cl2`, `towners/*`; expansion assets only when that mode/content is supported |

The remaining **runtime fallback branches** are explicit: `C/WorldPresentation.cs:583` terrain/grid, `:823` player circles, `:1010` monster squares, `:1041` item squares, `:1060` object symbols, `:1153` corpse marks, `:1166` portal arcs and `:1189` projectile shapes; `WorldPresentation.NativeTowners.cs:127` resident circles; `WorldPresentation.NativePortals.cs:32` missing-status-art rings. Their native replacements already exist for most supported Town–L16 content; audit missing bindings before commissioning duplicate importers.

Mana Shield and Town Portal art already exist. Reflect is optional Hellfire art; **Etherealize has no native graphic**. Default-off helper rings/bars are optional overlays, not missing native artwork.

| Batch | Scope/files and dependencies |
|---|---|
| A1 — UI asset pipeline | New `tools/Native.UiArt` and client catalog/loader: panels, fonts, cursors, menu/loading art. Extend `NativeSetupBuilder`, fingerprint, preflight and launcher pack discovery. Produce assets independently of menu behavior. |
| A2 — Native HUD and automap | `HudPresentation*`, cursor/hover presentation and new automap renderer; consume A1 while retaining authoritative commands and existing inventory icons. Require actual native draws, not successful catalog lookup. |
| A3 — World presentation completion | `WorldPresentation*`, scene/light/palette catalogs: transparency, palette cycling, foreground ordering, unsupported variants and remaining bindings. Separate unavailable quest/expansion content from current vanilla coverage. |
| A4 — Screens and movies | Native loading/title/death/victory sequences and private SMK conversion/playback. Depends on A1 assets, C2 lifecycle contracts and B1 audio import support. |

**Parallel boundary:** implementer 1 owns A1 then A4; implementer 2 can start A3, then A2. One owner integrates setup/schema changes; avoid simultaneous edits to `Main.cs` and `HudPresentation.cs` by using dedicated partials.

**B. Sound and music**

- **Today:** `C/PresentationFeedback.cs:17–32` creates three non-positional players: damage, healing and command rejection. `AssetPalette.cs:353–392` loads optional pack audio. The sample manifest names three `.ogg` files, but does not supply them. There is no complete native audio importer, positional mixer, soundtrack player or audio-settings UI.
- **Native effects registry:** `assets/txtdata/sound/effects.tsv` contains **814 entries**, with loading/category/stream flags consumed by `legacy-native/engine/audio/effects.cpp`. It covers player voices, combat, spells, items, objects, UI, towners and narration.
- **Monster sounds are additional:** `legacy-native/engine/bestiary.cpp:134–150` loads `monsters/<soundSuffix>{a,h,d,s}{1,2}.wav`, with special sounds conditional on monster metadata.
- **Spatial model:** `sound_position.cpp:14` uses listener/player tiles, pan `clamp((dx-dy)*256, -6400, 6400)` and attenuation `-64*ApproxDistance`, culled at `-6400`. Reproduce this isometric model rather than generic Godot 3D falloff.
- **Playback rules:** preserve native variant selection, overlapping/repeated-sample restrictions, the 80 ms sample throttle, speech-stream replacement, dialogue delays and stop conditions. Towner/quest speech mapping comes from `assets/txtdata/text/textdat.tsv` and native dialogue callers.
- **Music:** stream and loop `music/{dintro,dtowne,dlvla,dlvlb,dlvlc,dlvld}.wav` for menu, Town and the four dungeon families. Shareware has alternate names; Hellfire adds `dlvle`/`dlvlf`. Select by family, not individual floor; avoid decoding entire tracks to resident PCM.
- **Import:** privately extract/decode MPQ WAVs, monster samples, speech and music into validated catalogs and Godot-supported playback formats; include movie audio. Support missing optional expansion archives without making vanilla setup fail.
- **Settings:** separate persisted music and SFX/movie volume/mute; DevilutionX additionally exposes walking, auto-equip/pickup sounds, accessibility-cue volume and backend device/rate/channel/buffer/resampler controls.

**Authority boundary:** server-confirmed attacks, misses/blocks, hits/deaths, casts, missile impacts, object operations/breakage, item transfers and quest/voice events need reliable identity, position/level, recipient scope and any selected variant. Existing `GameEvent` covers damage/healing/dialogue/victory, not the complete sound-event set. Native sound-variant RNG draws already affect server determinism: publish existing choices without adding or reordering draws.

Client-local sounds cover menu focus/clicks, cursor/panel interactions and local notifications. Music follows admitted level/menu state. Walking/animation sounds may derive from admitted motion where reliable; never claim an unacknowledged predicted action happened. Deduplicate transient events across batches/reconnects and suppress historical sound replay after restore.

| Batch | Scope/files and dependencies |
|---|---|
| B1 — Import and playback foundation | New `tools/Native.Audio`, sound catalog, Godot mixer/voice pool, spatial math and volume interface; setup fingerprint/publication integration. Freeze sound IDs before B2. |
| B2 — Authoritative audio events | `protocol/devilution.proto`, Diablo combat/object/item/dialogue callers, server projection and client admission. Preserve RNG, hashes, saves and old-peer behavior; test recipient scope and duplicate delivery. |
| B3 — World effects and speech | Bind B1+B2 to player/monster/spell/object/item sounds, ambient loops and dialogue scheduling; replace generic feedback cues where native equivalents apply. |
| B4 — Music, UI and movie audio | Menu/family music lifecycle, UI cues, focus/mute/volume behavior and movie-audio integration; consumes B1 and C1 settings contracts. |

**Parallel boundary:** implementer 1 owns B1/B4; implementer 2 owns B2/B3. Separate server event generation from client audio resources; one owner edits protobuf and setup integration.

**C. Menus and options**

Native behavior is defined by `legacy-native/ui/menu/`, `ui/gamemenu.cpp`, `ui/help.cpp` and `persistence/options.{h,cpp}`. Distinguish original Diablo flows from DevilutionX additions.

| Native menu/flow | Temporary interface today |
|---|---|
| Main: Single Player, Multi Player, Settings, Support, Show Credits, Exit; startup/title and intro attract replay | New-character/resume-session form, endpoint and resume token; no equivalent main-menu hierarchy |
| Hero list/create/class/name/delete; existing-save Load Game versus New Game; difficulty selection | Class/name creation and token resume; no native hero roster, delete or same-hero/new-world flow |
| Multiplayer connection/provider, create/join, game selection, password and difficulty | Direct authoritative host/port connection; no equivalent create/join browser |
| SP game menu: Options, Save Game, Load Game, Exit to Main Menu, Quit Game; MP omits Save/Load | Return-to-session menu and restart-in-Town controls; automatic server persistence is not a native Save/Load UI |
| Original in-game Options: Music volume/off, Sound volume/off, Gamma, Speed, Previous Menu | Brightness slider/G keys and persisted server-paced SP speed `+/-`; no sound/music controls or options submenu |
| Help, credits/support, quit confirmations; death/restart and ending flows | Instruction caption, diagnostics/event text, restart button and victory label |
| Character, inventory, spellbook, quest log, automap, chat/talk and friendly-mode controls | Functional Hero/Items/Trade/Stash/World tabs and spell-source list; incomplete native panel/navigation equivalents |

**DevilutionX extended settings inventory:**

- **Startup/display:** intro Off/Once/On; splash Logo+Title/Title/None; resolution, fullscreen, fit-to-screen, scaling filter, integer scaling, frame-rate/VSync policy, zoom, FPS, per-pixel lighting, color cycling, hardware cursor/item cursor/max size; expansion-specific alternate Nest art.
- **Audio:** controls listed in B, including device/sample-rate/channels/buffer/resampler where supported by the backend.
- **Gameplay/input:** run in Town, input capture, pause on focus loss, quick cast; experience/health/mana/party/enemy bars, store item pictures/grid UI, floating item info, monster types and ground labels; belt refill; auto-equip by equipment category; gold/elixir/oil/potion pickup limits and Town pickup; crippling-shrine protection.
- **Session/content:** friendly fire, full multiplayer quests, quest randomization; Hellfire quest/class toggles. These require authoritative support and mode gating, not client-only switches.
- **Other categories:** language, mods, keyboard/mouse bindings and gamepad mappings. Network/chat/controller categories also contain hidden/configuration-only fields: reproduce native visibility conditions rather than exposing every stored member.
- **Already present:** brightness, SP game speed, high-contrast control, diagnostics, persisted smooth lighting and default-off helper overlays. Preserve these; do not silently replace their settings keys or existing resume behavior.

| Batch | Scope/files and dependencies |
|---|---|
| C1 — Options model and temporary settings UI | `Main.*Settings*`, `HudPresentation*`, `user://settings.cfg`: original four options first, then applicable display/audio preferences. Bind sound controls to B1; retain authoritative SP speed and existing accessibility settings. |
| C2 — Main/game/session flows | `CharacterSetupPresentation`, `Main.Session*`, local-host lifecycle and authorized server persistence/session operations: hero roster, new/load/save, difficulty, multiplayer creation/join, pause/resume, exit/quit and confirmations. SP pause must pause authority; MP menus must not pause the host. |
| C3 — Help, bindings and extended options | Help/credits/support, keyboard/gamepad remapping, language and remaining applicable gameplay options. Server-backed behavior and expansion options stay explicitly capability/mode gated. Native artwork can arrive later through A1/A2/A4. |

**Parallel boundary:** implementer 1 owns C1 settings/persistence; implementer 2 owns C2 lifecycle, then C3. Freeze settings/session interfaces before shared `Main` wiring. Menu functionality can ship in temporary controls independently of native skins.

Across all batches: import retail assets only from the user’s archive into ignored private outputs; commit code/catalog schemas only. Keep archive-free comparison tests, add private-archive import checks and real-draw/playback evidence, and update `feature-gap-inventory.md` 10.18/10.19/10.24 and 11.x alongside `work-plan.md` and `migration-status.md`.