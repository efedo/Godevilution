# Godevilution Working Status and Memory

Native art, sound, music and original menu options are implemented. Native New Game enables the base-game quest campaign by default with setup schema 27, which restores the original item dice; older profiles keep their saves and their old rolls. Existing multiplayer heroes default to their saved campaign mode.
Scripted windowed Caves and Hell playtests pass; the human exit reports remain open. Test-suite consolidation is done. Quest milestone journeys are tracked in the [work plan](work-plan.md).

This file contains current facts, unresolved limits and session memory. It is
revised in place. Git history preserves superseded versions; do not add archive
copies, per-run diaries or repeated verification transcripts here.

## Current delivery position and verification limits

- A1–A3 import private indexed art and fonts and draw the native inventory, spellbook, character sheet,
  store and dialogue text boxes, and automap, including the Cathedral layer. Native cursors and loot labels are also available.
  Per-viewer discovery survives a cold resume.

- B1 imports and validates native audio. Schema 17 binds the published pack ID and checks required clips.
  Primed, driver-sized queues keep effects, speech, music and movie audio refilling independently of rendering. Clip IDs are case-sensitive `sfx/<SfxID>` (symbol from `effects.tsv`),
  `monster/<zero-based monstdat row>/<attack|hit|death|special>/<1|2>`, and `music/<intro|town|cathedral|catacombs|caves|hell|nest|crypt>`.
  Dialogue resolves `TEXT_*` to the native sample through `textdat.tsv`. Town greetings and separately rolled resident gossip play natively.
  B2/B3 pass the already chosen variant.
- B4 selects music from the menu or admitted level, stops it before known cross-family loads and retries failed tracks
  on the next floor admission. Same-family floors and focus mute preserve the stream. Native local interface cues are bound,
  and A4 can suspend music during movies.
- Classic, a port of the original 640x480 interface, is the default; ` switches to the Debug interface. It covers the front end,
  control panel, stores, stash, game menus, multiplayer chat and an optional party panel. Open gaps are in the [work plan](work-plan.md).
- The Debug interface implements the original Music and Sound volume/off controls, Gamma, Speed and Previous Menu.
  C1 persists display and HUD preferences alongside them. The host authorizes single-player speed.
  Normal windowed launches migrate staged settings when no user file exists. Windowed clients merge individual edits
  into versioned `user://settings.cfg`, retaining legacy keys. Shift+Alt saves the Ground Labels preference.
  Walking volume controls B3 footsteps. Run-in-Town, friendly-fire and pickup rules await host support.
- C2 supplies temporary roster, difficulty, host/join and game menus. A local single-player Save Game captures the
  authoritative cohort and viewer map. Load starts a fresh host from that save, and New Game retains the saved hero.
  Multiplayer saves heroes and stash between local games and between dedicated hosts in a configured trust group.
  Roster key pinning is trust-on-first-use. Gameplay frames use unauthenticated plain TCP.
  Rejoining refreshes proven descendants. Divergent legacy receipts are kept as conflicts. Create Game recovers
  pending archives from the original cohort. The menu can keep an unavailable game's interrupted copy separately.
  Save history keeps recent links and an older checkpoint within the receipt budget. Command logs retain packed arrivals.
  Nightmare and Hell require hero levels 20 and 30
  where the profile supports them. The native Town profile offers Normal only.
  The direct-connect form retains existing session bookmarks.
- C3 uses A4's persisted startup movie options and native title, and replays the intro after 30 seconds
  of idle main-menu time. Help, Support and Credits use the existing native text and private UI art.
  Keyboard and gamepad bindings save through C1, with clear, conflict transfer and per-device defaults.
  Quick-spell assignments save per hero. Language displays native UTF-8 labels and uses the public gettext catalogs with English fallback. Added local options cover
  quick cast, zoom, palette cycling, FPS, mouse confinement, store icons, footsteps, pickup sound and audio output.
  Optional focus pause holds gameplay input through the Resume acknowledgement and retries refusals with a bound.
  Remaining host rules are shown disabled.
- B2 publishes transient scoped gameplay cues. B3 plays them at their admitted tick, spatializes
  world effects around the presented player, and stops speech on dismissal, scene change or recovery.
  Footsteps come from admitted walk frames. Native fountains play on operation and have no ambient loop.
  Native effect and monster variants advance the shared RNG in `effects.cpp:105–123, 208–220`
  and `monsters.cpp:4575–4585`. Live combat consumes them at the native frames even with audio disabled.
  Unversioned command logs and format-1 replay fixtures retain their recorded RNG order.
  Existing saves resume under live rules.
- A4 publishes eight private movies as compressed indexed frames plus streamed PCM, under setup schema 18.
  The logo and intro show decoded frames with streamed audio. Native loading follows admitted travel, and death uses the pause palette and restart command.
  Intro Once is consumed after the Diablo movie. Restored victory on reconnect keeps its banner.
  The imported Lazarus movie awaits the Lair portal, encounter placement and authoritative greeting completion.
- Launches copy selected packs and reuse a locked Godot import cache (56 s cold, about 6 s on a hit).
  The launcher deletes its stages, C# test projects fail on temp leaks, and `tools/check-temp-leaks.ps1` checks runs.
  The [worker guide](ai/worker-guide.md#verification) defines focused batch checks, full suites per merge and milestone-only live verification.
- The windowed Release capture, Godot audio underrun probe and `-TownSmoke` passed. Section journeys use native Town entrances and fresh-host revisits.
  Current results are in [milestone verification](test-history.md#2026-11-20--art-audio-and-menu-milestone). Open bot gaps are tracked in [the work plan](work-plan.md#open-items).
- Command-log replay v3 enables Deathspit's native `AiRanged` acid and v4 retains its aim through target death.
  V5 adds reserved-tile melee and standing-player Town Portal entry. V6 retains Deathspit's chosen target and
  orders portal entry before missiles. Each older log uses its recorded rules.
- Native sell rows match quoted item references by location, slot and stable ID.
- 4.21 — Implemented: native Diablo Adria stock, prices, buy/sell and paid recharge; 360 native cases.
  Purchases bind hydrated offers when supported; legacy peers retain the opening-sequence guard.
  Stairs, warp, Town Portal and death restart refresh stock; host checkpoint resume preserves it and RNG.
  The visual shop check passed in the 2026-12-23 Classic capture; recharging an actual staff on screen was not shown.
- Caves/Hell (2.7a–2.7g, 2.8a–2.8f) — Implemented: native profile inputs, generation, population,
  routing/warps, AI, art and lighting through L16; quest-disabled L15 routing opens the gate/pentagram.

The migration is incomplete. The C# authority, content, protocol and persistence
infrastructure are substantial, while full native campaigns and the complete
Godot presentation client remain unfinished. The server does not require MPQs.

- The native Original Diablo, single-player Normal Rogue route passes Town ->
  L1 earned equipment/Gold -> Pepin purchase/healing -> actual L2 combat -> Town,
  followed by exact fresh-host restore and retained two-floor revisit.
- The default native profile supports Cathedral L1–L4 generation, walking and retained floors.
  The Cathedral section journey verifies the route and fresh-host revisit.
- Explicit Warrior/Sorcerer profiles pass canonical native preparation, generated
  L1 combat, Repair/Recharge and exact fresh-host player/items/world/RNG/cursor
  continuity. Their later-floor class campaigns remain unqualified.
- Native chests, sarcophagi, ordinary/explosive barrels and Arrow wall traps have
  scoped operation and retained-mutation evidence. Other required object families
  remain open in the inventory.
- Held entity attacks are committed. Focused lifecycle tests, a clean client
  build and three actual held-input pairs pass. Repeat cadence is snapshot/ACK
  paced. The latest L3 run then dies before a kill or living checkpoint; no L3
  fresh-host or complete four-floor pass is claimed.
- Authored Godot combat, equipment, services, portals and scoped multiplayer/
  recovery journeys have evidence. They do not establish equivalent native
  generated-world campaigns or all class/difficulty combinations.
- The reviewed session batch passes headless create/return/rejoin and exact
  fresh-host resume, including current-model event clearing, confirmed-token
  retention and joined scene cleanup. Legacy native setup offers Rogue; explicit
  Warrior/Sorcerer profiles offer their bound class. Remote/default setup retains
  its existing choices. Rendered flow remains open.
- Optional original-player and Town/Cathedral scene imports pass full native
  frame/piece/special and published-atlas comparisons. Both class pairs issue
  actual native Town/Cathedral draws through shared isometric input, including
  native Town specials and exact cold restore. Native animation cursors, complete
  actor/object/effect coverage and rendered graphical parity remain open.
- Native profile inputs (Cathedral population metadata, monster runtime, item
  footprints, Town sources) are now built in C# from the player's archive and the
  open assets; the resulting class profiles are byte-identical to native-built ones.
  `run-godot-client.ps1` builds them, with the art, on first launch and starts native Town.
  One all-class profile offers Warrior, Rogue and Sorcerer; class-bound profiles still load.
  Its headless Warrior journeys reach L1-L4 and back with fresh-host resume (batch 1.3);
  a windowed run draws Town and L1-L4 natively and uses the Hero, Items and Trade panels (batch 1.4);
  click and held WASD walking and the DevilutionX brightness option followed the first playtest.
  The profile also hosts multiplayer with native multiplayer generation rules; two headless
  clients of different classes meet, draw each other and fight on L1, and resume on a fresh host,
  headless and windowed (1.5a, 1.5b).
- The pure MPQ-free Town family matches all 191 native cases. Additive format-5
  Warrior/Sorcerer profiles now compile semantic Town inputs and canonical
  residents, retain separate 112x112 fine/special and 40x40 coarse/protected
  channels in v11, and validate detached mutation replay without advancing shared
  RNG. Both headless pairs pass Smith/Pepin controls and full checkpoint retention.
  These checks cover Original Diablo single-player Normal with quests disabled. Exact NPC
  initialization and animation phase and complete vendor stock remain open.
- Original Town residents now have immutable 11-instance projection, optional
  native CEL/PAL import and isometric drawing. All 248 frames and prepared native
  frame-order/delay traces compare exactly; both headless class pairs cover all
  anchors and exact cold retention. Live animation remains cosmetic, with native
  initialization RNG and persisted/cold animation phase still open.
- Optional Cathedral L1 object art now covers eight CEL sheets and ten native
  IDs using current authoritative frames. Source/atlas/anchor comparisons, an
  ordinary Warrior chest opening and exact inactive L1 object/collision retention
  pass. Other live lifecycle art checks and cold L1 redraw remain open.
- The Godot client is still a presentation prototype. Full native graphical
  parity, complete asset coverage and final rendered playability are open.

The [numbered inventory](feature-gap-inventory.md) owns feature-level completion
status and graphical-parity criteria. [Test history](test-history.md) records the
relevant verification scope; [implementation history](CHANGELOG.md) records
meaningful delivered changes. There is no calibrated overall percentage.

## Milestone status

| Gate | Status | Current position / remaining exit requirement |
| --- | --- | --- |
| M0: Launch and acceptance | Partial | Normal native profile launch, scoped transport, cohort recovery and shutdown checks pass. C++ compatibility-client cold resume after movement and broader platform, fault and budget coverage remain open. |
| M1: Usable Godot loop | Partial | Windowed Release capture verifies the native panels, audio, menus and Town-to-Cathedral flow through death/restart and exit. Broader class, quest, service and multiplayer acceptance remains open. |
| M2: Native world | Partial | Native Cathedral, Catacombs, Caves, Hell and base quest set levels generate, populate and route through L16. Caves and Hell user exit playtests remain open. Hellfire is out of scope. |
| M3: Base campaign | Partial | The native campaign reaches Diablo, the class ending and durable victory. Live quest journeys, class and difficulty coverage and campaign-wide multiplayer retention remain open. |
| M4: Release client and operation | Partial | Private art and audio packs, scoped Release presentation and packaging foundations exist. Matched rendering, input/accessibility, clean installs and release performance/soaks remain open. |
| M5: Legacy retirement | Partial | Authoritative execution is Lua-free. Production C++/SDL retirement and physical Lua removal still depend on replacement and compatibility closure. |

The [completion plan](completion-plan.md) defines dependencies and exit criteria.
Passing a scoped test or adding a schema version does not close a milestone.

## Material limits and next decision

- Normal launch builds native profile/art packs from the user archive; the server stays MPQ-free.
  The human Caves and Hell exit reports remain open; their scripted windowed runs pass.
- Legacy native profiles admit canonical Rogue; class-bound profiles admit
  Warrior/Sorcerer in single-player Normal. Remaining classes, modes,
  difficulties and full campaigns stay open. See item 1.
- The native quest campaign includes the Betrayer route to L16, Diablo's ending and a retained kill rank. All quest journeys (Town, Cathedral, Catacombs, Caves, Hell, the three quest set levels, Betrayer and Diablo) and all eight startup quest stages pass (see the work plan for limits). All three classes have reached their own ending movie and the credits (Warrior 2026-12-27; Rogue and Sorcerer 2026-12-31, with stronger test heroes), and the lit quest set levels were checked in a window on 2026-12-29. See inventory areas 5 and 7.
- Catacombs generation, population, actors, doors, items and native missiles are active in the
  default profile (2.1–2.6). Since 2.2a the server run
  descends to L8 and saves it (format 12, written as compact format 13). The headless
  L8 journey and fresh-host resume pass on the Debug server. Since P1 the cohort
  advances in memory and checkpoints every 30 s, on clean shutdown and when the
  last player leaves; format 1 cohorts are refused. Since P1b the L5 journey and
  resume also pass at 60 Hz on the Debug server. Since P1d first entry to a level
  costs one tick of about 120 ms (Cathedral) to 240 ms (Catacombs) on Release, and
  still about 0.5 s on Debug. Since P2 timed checkpoints write on their own thread, and a failed
  write is logged and retried. Since P5 a timed checkpoint holds the lock about 9 ms on the
  Debug L8 cohort, and validates and encodes on that thread too. Since P3–P4 Debug builds keep command logs that the host can replay and
  compare (client against server). Since P1c the clock is
  paced by the tick rate, stalls slow the game rather than jump it, late gameplay
  commands are accepted for up to 2 s, and the L5 journey and resume pass at 200 Hz
  on Debug and Release servers.
  Since 2.2b native multiplayer also runs L1–L8 with native multiplayer rules, and
  clvl 8+ players reach L5 by the Town warp; two headless clients meet on L5 and
  resume there. Since 2.2c single-player L5's warp-up opens the Catacombs Town warp
  (kept in the save); the headless journey opens L5's doors, takes both warps and resumes.
  Since 2.3 setup also imports the L2 tiles, specials and objects under `l2_1.pal`,
  and the client draws L5–L8 natively (headless journey checks every floor).
  Since 2.4a the L5–L8 melee families fight with native AI (per-tick native traces)
  and the headless Warrior journey kills on every floor to L8. Since 2.4b the ranged
  and missile families (archers, Acid, Magma, Familiar) do too, with native Acid,
  splat, puddle, magma ball, explosion and lightning missiles. Since 2.5a trapped doors
  and chests fire native Arrow, Firebolt, FireArrow and Lightning traps on L1–L8, retained
  across resume, and the journey opens a chest, picks up a drop and (when seeded) fires a door.
  Since 2.5b every non-Hellfire shrine runs its native effect and message on L1–L8 and stays
  used across resume. Since 2.5c fountains, goat shrines, cauldrons, bookcases, book stands,
  decapitated bodies, armor stands and weapon racks work natively and burning crosses burn.
  Since 2.5d trapped L1–L4 sarcophagi fire their linked wall trap after opening.
- Since 2.6a the local player and camera move smoothly between tiles with bounded
  prediction, known actions render through their interval, the command lead adapts
  to measured latency (minimum 50 ms), terrain drawing is retained per level and the
  client is capped at 60 FPS with VSync. `GODEVILUTION_CLIENT_FRAME_CAPTURE` records
  per-second frame costs. Snapshots carry only the receiving player's level and reuse
  unchanged geometry and idle bodies by reference. `tools/run-auto-capture.ps1` drives a
  windowed Town capture: in Release, standing costs about 6% of one core and walking
  about 12%. The user re-playtest is pending.
- Since 2.6c a single-player session can run the host at 1x–20x (`+`/`-`); multiplayer
  speed is fixed by `--game-speed`. Headless 20x of 20 Hz keeps 394–399 of 400 ticks/s
  on Town and L1, with snapshot admission p95 under 1.2 ms.
  See [Arrow verification](test-history.md#2026-10-20--c2-arrow-flight-and-impact).
- CI now regenerates 24 archive-free native oracle corpora and runs their
  managed comparisons (2.2b added 48 multiplayer Catacombs theme and chest cases;
  2.4a the ten-lane melee AI trace; 2.4b the seven-lane ranged AI trace; 2.5a door and chest traps; 2.5b vanilla shrines; 2.5c theme item objects and theme effects; 2.5d trapped sarcophagi). Retail-archive corpora stay local by design (public
  repository), so those comparisons still skip in CI.
- Since T1 the default client, server and Diablo suites run in about 14, 37 and 30 s;
  149 `Category=Slow` live-host, launcher and matrix tests run in a separate CI step.
- Legacy per-participant cold import can overwrite shared world/RNG. Explicit
  cohort mode has scoped recovery proof; normal cohort adoption is separate.
- L3 player death is a failed bot scenario, not an established transport/combat
  bug. Do not change native rules merely to make a bot pass.
- A per-cell Town roaming trial reached `TooLate` after about 640 ms waiting for
  the authority lock. Host admission latency remains unresolved.
- Since 2.6d the client retries the latest eligible `TooLate` intent at most twice,
  with fresh sequences and adaptive ticks, after model-admitted state confirms its
  actor and target are unchanged; uncertain, superseded and final refusals stay failures.
- Since 2.6e monsters and corpses draw with native art and server-owned animation
  frames on Town and L1–L8; the coloured marker remains only when art is missing.
- Since 2.6g–2.6i items, item icons and missiles draw with native art and animation, and
  L1–L8 are lit from native player, object, missile and portal lights; Town stays lit.
- Since 2.6j–2.6m solid objects block movement opened or not, every L1–L8 object and Town
  Portal draws native art, non-native helper overlays are off by default, and an optional
  smooth lighting mode blends light per pixel; journeys fail on any placeholder draw.
- Caves and Hell (2.7a–2.7g, 2.8a–2.8f) share the family chain through L16, native art/lighting,
  fresh-host retention and Town warps with multiplayer clvl 13/17 gates. User exit playtests remain open.
- Deep-floor bot tactics now bound pursuit/recovery, preserve healing supplies and escape/restock
  by Town Portal; shallow travel heals and continues at its reserve. Reserve/pursuit policies belong to the bot.
- Open parity/robustness work is tracked in inventory 2.10, 4.19, 12.7 and 12.9: Crown life steal,
  persistent WeaponExplosion, omitted/empty offer IDs and profiling 27–35 s restores (180 s allowance).
- Setup schema 15 combines A2 AMP tables and HUD labels with A3 indexed world art and TRNs.
  A3 applies native light tables and Caves/Hell cycling.
  Native palette variants use a copy of post-generation RNG and cycles use completed ticks. Wall masks
  blend retained indices, and petrified kills play 11 shatter ticks. GPU comparisons remain open.

## Shelved work

Branch `wip/phase0-shelf` holds the uncommitted drafts from before the reset, one
commit per group: Catacombs Magma/Acid caster chains with the shared vision
line-of-sight change; native weapon-completion GTest fixtures; Godot Bard
Identify, Monk Search, Trap Disarm and Warrior Repair previews, experimental
four-floor scenarios and held-ACK relay support; and their documentation. None
was reviewed for merge. Recover individual pieces when a phase needs them.

Root clutter from earlier runs (`16`, `Microsoft/`, `diablo.ini`,
`single_0.hsv`, the prompt notes, logs and temporary files) was moved to
`.local/root-cleanup-2026-10-21/`.

## Working environment and authority

Use the existing `D:\Programming\Godevilution` tree. Preserve backward
compatibility, CRLF and SDK pins. Source Godot SDK is 4.7.1; the locally qualified
isolated engine/stage is 4.7.2. Use the [Godot](ai/godot-build.md) and
[MSVC](ai/msvc-build.md) guides; initialize matching VS tools and verify cl/rc/mt
before native builds. Serialize shared builds and run commands/write outputs
under `D:\Programming`.

The repository trees are `godot-client/` and `legacy-native/` after rename
commit `aea715e63`; native compatibility work remains active. The rename build
and its three pre-existing launcher-contract mismatches are recorded in
[test history](test-history.md#2026-10-18--repository-directory-rename).

Cleanup reclaimed about 17.2 GiB of old runs, exports, reports and generated
build output. `.managed-test` was removed; `.tmp` retains loose source/script/
patch files. `.devcontainer`, current profile/environment inputs, reusable
Godot export templates and unique experimental sources were retained.
The retained native caches are `build/x64-Debug` and
`build/x64-Debug-authoritative-vcpkg`. Reconfigure `build/x64-Debug` for the new
source paths before its next build; the authoritative-vcpkg cache already
passed the rename build. Historical local run paths may no longer exist; use
the current input entry points below and existing source-based verification.

Continue headlessly. No computer-use tools, GUI, visible applications or renewed
overnight schedule are requested. Do not reset, bulk commit, expose tokens or
change security settings. Push only on explicit user instruction. Ordinary source work, including Main.cs and
Main.Session.cs, is authorized; there is no Main edit hold or per-patch approval
requirement and no game-save privacy approval check.

The separately retained user-directed holds are limited to R7-r2 proof4ACC
source/metadata/hash reads, normal cohort/profile adoption, ordered weapon-break
implementation and inactive native Gold changes beyond the previously approved
correction. Do not broaden them to ordinary gameplay work. If a conflict arises,
identify the exact human instruction rather than creating a new restriction.

The [worker policy](completion-plan.md#worker-delegation) has Claude Opus 5.5 plan and
orchestrate two Opus 5.5/medium implementers and one separate Opus 5.5/medium independent
reviewer, run as Claude Code subagents; no ChatGPT/Codex workers. Create the pool once per
orchestrator session and reuse it. No model substitution, replacement per package or
nested delegation. The orchestrator owns final verification and selective cohesive
commits.

## Useful entry points

The passed two-floor profile is `.local/nd2`, with
`tools/test-godot-native-progression.ps1 -ProfileDirectory .local/nd2` as its
existing reproduction entry. Do not replay unchanged evidence by default.
The four-floor experimental profile is `.local/nr16-f4b1`; its matching local
build/oracle environment is
`.local/native-cathedral-run-20261016/native-walk-environment.ps1`.
Use the matching profile, engine and guide when an affected verification is needed.

The class-bound profiles are `.local/native-classes-20261019/warrior` and
`.local/native-classes-20261019/sorcerer`; use
`tools/test-godot-native-classes.ps1 -ProfileDirectory <class profile>`.
The accepted pairs used an isolated staged host/client to exclude unrelated
vision/preview WIP. See test history for the retained class-scoped sessions.

Current reports are linked from test history. Keep historical outputs and old
file versions out of active documentation; Git is the archive. Technical rules
belong in the existing architecture, protocol, replay and build documents.
