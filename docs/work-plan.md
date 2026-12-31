# Near-term work plan

Updated 2026-11-20 against master `37dbf26b7`. The playable-first recovery plan began on 2026-10-23.
This file owns the execution order. [Working status](migration-status.md) owns
current facts, the [feature inventory](feature-gap-inventory.md) owns completion
states, and the [completion plan](completion-plan.md) keeps the full M0–M5 exits.
Workers follow the [worker guide](ai/worker-guide.md).

## Why the reset

At the reset, the normal launcher opened authored content with SVG stand-ins. Native
Town/Cathedral ran as headless journeys on manually compiled profiles. Separate
owners and registries made each new native family costly to integrate, and CI
had been red since 2026-08-01.

## Adopted decisions

1. **Parity bar.** Keep exact parity where players or saves can observe it:
   seeded generation, combat numbers and item rolls. Obtain it by close
   translation of the native source, verified by a small CI-run set of seed and
   replay comparisons, not per-feature RNG trace suites.
2. **Scope order.** Diablo single-player, all classes, Town through L16 and
   Diablo first. Multiplayer stays on the same protocol with a smoke check at
   each phase exit. Hellfire is out of scope (2026-11-21); existing Hellfire code stays only for compatibility.
3. **Art.** User-supplied original-asset import is the primary visual path; the
   server never requires MPQs and SVG remains the fallback.
4. **Playable early.** A rendered, human-playable slice comes before refactors and
   before further dungeon families, then grows floor by floor.
5. **Unfinished work.** Pre-reset drafts are shelved on `wip/phase0-shelf` and
   recovered piecemeal only when a batch needs them.
6. **Crash durability (2026-11-01).** A host crash may lose play since the last
   timed checkpoint; acknowledgements do not imply a disk write. Cohort format 1
   saves are discarded, not migrated (a user exception to save compatibility).
   Debug builds keep append-only command logs so crashes can be replayed.

## Phases

| Phase | Deliverable | Exit | State |
| --- | --- | --- | --- |
| 0 | Stabilize | CI green on `master`, clean tree, CI-runnable parity tests in CI | Done |
| 1 | Playable native Cathedral | A human plays Town→L4→Town in a window through `run-godot-client.ps1` with native art, any supported class, save/resume and a two-player smoke | Done except the user's 1.4 playtest |
| 2 | Faithful native port, by family | Each dungeon family is playable the same way (rendered, all classes, resumable), with CI-run parity for its ported modules | Family lines implemented; Caves/Hell user playtests pending |
| 3 | Complete client | Every panel, quest, store and effect needed for Town to Diablo, plus audio and menus. A human plays Town to Diablo. | Native art, audio and original menu options implemented. Campaign exit pending. |
| 4 | Finish and harden | Multiplayer/recovery hardening, packaging, M5 legacy retirement | Pending |

### Phase 0: Stabilize (done 2026-10-23)

CI is green with native replay, server-backed native suites, all six managed
suites and 137 CI-generated native oracle comparisons. Stale tests, a host
failure-reporting race, Linux portability and the dropped Cathedral chest
capture lane were fixed; the client renders with Vulkan. Retail-archive oracles
stay local (public repository). See the [changelog](CHANGELOG.md) for detail.
Catacombs-only parity work stays frozen until Phase 2 reaches that family.

### Phase 1: Playable native Cathedral

Work this queue in order, one batch at a time. Refine details in each batch
contract; do not add, drop or reorder batches without the orchestrator.

| Batch | Player-visible outcome | Exit | State |
| --- | --- | --- | --- |
| 1.1a C# MPQ reader | Client-side tools read `DIABDAT.MPQ` (and `spawn.mpq`) directly with a faithful C# port of DevilutionX's `mpqfs` reader and PKWARE explode; no external extractor. | Native `mpqfs` digests of synthetic archives and of every `spawn.mpq` file match the C# reader in CI; a local run matches every needed `DIABDAT.MPQ` file. | Done |
| 1.1b C# semantic table export | The profile's semantic tables are built in C# from the open `txtdata`, source constants and archive level files, replacing the native capture and export steps. | Output equals the existing native-exported tables exactly (local retail check); the profile compilers accept it unchanged. | Done |
| 1.1c First-run setup | `run-godot-client.ps1` finds the player's archive (configured path or known installs), builds the profile and art once under `.local/godot`, rebuilds when inputs, tools or schemas change, and starts a windowed game in native Town. | Scripted create-game journey reaches native Town and L1 from a clean `.local/godot`; a second launch reuses the profile; a changed fingerprint rebuilds; with no archive the launcher explains and keeps authored content. The server still opens no MPQ. | Done |
| 1.2 One profile, all supported classes | The default native profile admits Rogue, Warrior and Sorcerer, replacing class-bound profiles and launchers. | Create each class through the normal launch, play L1, save and resume; existing class-profile saves still load. | Done |
| 1.3 Cathedral L1–L4 by default | The existing native depth owners are part of the default profile, so a normal game reaches L4. | Scripted Town→L4→Town journey with fresh-host resume through the normal launch; obsolete Cathedral playtest launchers removed. | Done |
| 1.4 Rendered slice | Town→L4 renders with native players, scenes, residents and objects, and the existing inventory, character, spellbook and store panels work with real controls. | A visible scripted journey captures each floor; the user plays Town→L4→Town and reports it playable. | Awaiting user playtest (first-playtest darkness and movement fixes in) |
| 1.5a Multiplayer native Cathedral | The native profile hosts a multiplayer game: Town and Cathedral L1-L4 generate and play with native multiplayer rules (monster life, item pools, uniques, Healer stock, level re-entry) instead of rejecting the mode. | Native multiplayer oracles for L1-L4 population match the C# generators; the server suites pass; a headless two-client create on the native profile reaches L1. | Done (gaps: Healer Resurrect scroll and multiplayer Town warps; see the feature inventory) |
| 1.5b Two-player smoke | Two windowed clients join one host on the native profile and fight together on L1. | Scripted two-client journey with cold resume; both clients render each other. | Done 2026-10-27: headless and windowed journey and cold resume pass; both clients draw each other |
| 1.6 Shared per-level state | Cathedral and Catacombs owner registries collapse into one per-level state model with no behavior change. | All suites and CI oracle comparisons green; save bytes unchanged; net reduction in owner/registry code. | Done 2026-10-27: one `LevelState` per level; both floor admissions share adoption and item merging |
| 1.7 Split the combat processor | `DiabloCombatCommandProcessor.cs` splits into player, monster AI, missile and spell files mirroring the native modules, with no behavior change. | No file over about 2,000 lines; all suites and CI green. | Done 2026-10-27: twelve module partials, none over 1,900 lines; member text unchanged |

### Phase 2: Faithful native port, by family

- Translate native gameplay modules close to line for line, one module or
  function family per batch, keeping native structure, names and RNG order.
- Order: Catacombs (L5–L8), Caves (L9–L12), Hell (L13–L16), then quests, set
  levels and the Diablo fight. Each family ends playable like the Phase 1 exit.
- Catacombs reuses what is already proven by native comparisons (generation,
  population, actor admission, doors, chests, ranged clocks, Arrow flight) and
  translates the rest; the shelved Magma/Acid caster chains are reviewed for
  reuse, not merged wholesale.
- Every new native comparison must be CI-runnable (see the worker guide).
- Replace the legacy seeded `(seed * 1664525 + 1013904223) % N` rolls (PvP melee
  hit, item affix/unique rolls, C++ replay model) with the native RNG stream as
  part of the combat and item ports; see inventory 2.8.

#### Catacombs queue (L5–L8, quest-disabled)

Existing C2 generation, population, actor admission, doors, chests, ranged clocks
and Arrow flight pass their comparisons but sit behind class-bound,
one-participant admission that no normal launch reaches. These batches join them
to the default profile through the shared per-level state (1.6), then fill what
play needs. Quests and set levels stay out until their own phase.

| Batch | Player-visible outcome | Exit | State |
| --- | --- | --- | --- |
| 2.1 Catacombs in the profile | First-run setup builds L5–L8 generation and population inputs into the all-class profile from the archive; the server loads them without opening an MPQ. | Clean setup produces them; a changed input rebuilds; existing profiles and saves still load; C2 comparisons stay green. | Done: archive-built tables match the native export; older profiles still activate, with saves kept in their folders. |
| 2.2a Descend to L5–L8 | Any class walks L4→L5 and on to L8 and back; floors generate on first entry into the shared level state, save and resume on a fresh host. | Headless Town→L8→Town journey with fresh-host resume (test heroes for depth); Diablo/Server suites green. | Done |
| 2.2a+ Cohort checkpoint cost | Polls no longer save the cohort; it saves every 20 ticks or on a due command, with geometry written once. | L8 poll median well below 250 ms; headless L8 journey and resume on the Debug server; suites green. | Done |
| 2.2b Multiplayer Catacombs | Native multiplayer rules on L5–L8; the clvl 8 Town warp reaches L5. | Two-client L5 smoke with resume; Diablo/Server suites green. | Done |
| 2.2c Single-player Town warp | L5's warp-up returns to Town and unlocks the Catacombs Town warp, which then leads back to L5; the unlock survives resume. | Headless single-player journey L5→Town→L5 by the warps with fresh-host resume; Diablo/Server suites green. | Done |
| 2.3 Render the Catacombs | Setup imports the native L2 tiles, walls, palette and objects; the client draws L5–L8 natively, including doors. Lighting, palette cycling and wall blending stay Phase 3 for every level. | Headless draw checks per floor; a visible capture run with the user's approval. | Done. Headless and visible L8 render evidence is in [test history](test-history.md). |
| 2.4a Catacombs melee monsters | Sneak, Gargoyle, Goat melee, Fat, Bat and the C1 families fight as native on L5–L8. | Per-tick native AI traces in CI; a Warrior kill on each of L1–L8 with resume; suites green. | Done |
| 2.4b Catacombs ranged and missile monsters | Acid spit and puddles, Magma bolts, the shelved Magma/Acid chains and Familiar lightning fight as native; archers rechecked. | CI-run native comparisons for each family; journey fights against them. | Done |
| 2.5a Traps, chests and drops | Trapped doors and chests fire natively on L1–L8; chests and monster drops give native items at the right item level, with legacy seeded item rolls replaced where these paths reach them. | CI-run comparisons for traps, chests, drops and item levels; the journey opens a chest on a Catacombs floor, picks up a drop and resumes on a fresh host, and `-CatacombsSeed 0 -RequireTrappedDoor` fires the armed L7 door at (68,74), since a Warrior cannot see which doors are armed. | Done |
| 2.5b Vanilla shrines | Every non-Hellfire shrine works on L1–L8 with its native effect and message, and is used up afterwards. | CI-run comparison per shrine type, including multiplayer scope; `-CatacombsSeed 98 -RequireShrine -TargetDepth 5` operates the L5 Mysterious shrine and its effect survives a fresh-host resume. | Done |
| T1 Fast test suites | The default client, server and Diablo suites each finish in about a minute: most live-host client tests run in-process, the remaining test hosts start cheaply at 200 Hz, timing tests use a fake clock, and live-host, launcher and matrix tests move to a slower tier. | Measured suite times before and after; every moved test still runs in its tier and passes; no coverage dropped. | Done: default client 950→14 s, server 113→37 s, Diablo 82→30 s; 149 `Category=Slow` tests run in their own CI step. |
| 2.5c Theme room objects | Fountains, goat shrines, cauldrons, bookcases, book stands, decapitated bodies, armor stands and weapon racks work on L1–L8, and burning crosses run their native effect. Goat shrines and cauldrons need 2.5b. | CI-run comparisons per family; a journey operates reachable objects and their one-use state survives a resume; only quest, set-level and Hellfire objects stay refused. | Done: `-CatacombsSeed 8 -RequireThemeObject -TargetDepth 5` operates the L5 book stand at (61,57). |
| 2.5d Trapped sarcophagi | Opening a trapped L1–L4 sarcophagus fires its linked native wall trap, with native loot and skeleton release, and both survive a resume. | CI-run comparison of trapped sarcophagus operation; a seeded journey opens one and resumes on a fresh host. | Done: `-RequireTrappedSarcophagus -TargetDepth 4` opens the default L4 sarcophagus at (33,62); its Firebolt trap fires one tick later. |
| 2.6a Responsive, smooth play | Walking by click or held keys starts on the next frame; the player, camera and other actors move smoothly between tiles; a static Town costs a small fraction of a core. | Unit tests for prediction, camera, presentation clock, command lead, retained terrain and HUD change gating; 200 Hz and 10/20 Hz journeys; an automated windowed Town capture (`tools/run-auto-capture.ps1`); user re-playtest. | Done; user re-playtest pending |
| 2.6c Game speed | A single-player host runs 1x–20x (`+`/`-` in the client, saved); multiplayer speed is fixed by the host's `--game-speed`. Results per tick are unchanged. | Server/client xUnit for negotiation, clock scaling, policy and 1x/20x determinism; explicit headless 20x budget run. | Done (headless); windowed check with the user pending |
| 2.6d Bounded late-input retry | The client resubmits a still-valid, ledger-backed `TooLate` intent at most twice with fresh identities and adaptive ticks. | Unit tests for bounds, identity, stale targets and outcome correlation; a real-host refusal/retry/deduplication test; client/server suites green. | Done (headless); real-host checks pass at 20/200 Hz |
| 2.6e Native monster art | Setup imports every L1–L8 monster's native sprites (with unique and colour-variant remaps); the client draws them standing, walking, attacking, hit, special and dying in all eight directions, and corpses as their last death frame, instead of coloured squares. | Importer, catalog and presentation unit tests; server projection tests for the action cursor; the headless L8 journey requires native monster draws on L1–L8 and resumes; an automated windowed capture; suites green. | Done. Seven headless journeys passed at 2.6e, and a visible L8 run captured each fight and corpse. |
| 2.6f Bot chase against ranged monsters | The journey bot closes on retreating archers and casters instead of trailing them: it predicts their retreat, cuts corners, and switches to reachable targets. | Unit tests for target choice and interception; journeys after 2.6i. | Done. All seven journeys passed at 2.6i. |
| 2.6g Native item graphics | Setup imports native item art: floor items show their native drop animation and resting frame, and inventory, belt, stash, store and cursor items show their native icons. | Importer, catalog and presentation unit tests; journeys and a visible capture after 2.6i. | Done: journeys require native item draws |
| 2.6h Native missile graphics | Setup imports native missile art; arrows, bolts, fire, lightning, acid and the other projectiles and impacts draw with their native animations and directions instead of coloured shapes. | Importer, catalog and presentation unit tests; journeys and a visible capture after 2.6i. | Done (Spectral Arrow keeps plain flight art) |
| 2.6i Dungeon lighting | L1–L8 are dark outside native light: the player's light radius, object and missile lights shade tiles, actors and items with native falloff; Town stays lit. | Light computation unit tests against native lighting; journeys and a visible capture after this batch. | Done (RGBA luminance approximation of native light tables) |
| 2.6j Solid objects | The player cannot walk through chests, sarcophagi or other solid objects on any level, opened or not, and the client never predicts a step into one. | First reproduce: end-to-end `Move`, `MoveTo` and native `FollowPath` tests into a chest and a sarcophagus on L1, L2–4 and the Catacombs, opened and unopened, plus an automated windowed capture walking into each. Then fix what fails: authored objects gain an explicit solid flag that survives opening (`IsOccupied`, presentation geometry and `PredictionCollisionIndex`); if the server already blocks, the object or player draw anchor. | Done: authored objects block when solid, opened or not; native draw anchor fixed |
| 2.6k Remaining native object art | Every object L1–L8 can place draws its native sprite, removing the purple "+" fallback: L1 braziers, candles, banners, skull fires, levers, books, bookcases, crucifixes and the other missing Cathedral objects, and the Catacombs wall torches. | Importer and catalog tests covering every objdat entry L1–L8 can place; journeys fail on any generic object fallback; a visible capture. | Done: journeys fail on any object fallback per presented level |
| 2.6l Native portal art and non-native overlays | Town portals draw their native animation. Overlays with no native counterpart (action rings and target lines, remote-player and status rings, the target diamond, overhead life bars, floating numbers) are off by default under one setting; native mana shield, reflect and etherealize use their native art. | Presentation and settings tests; journeys fail on any placeholder draw; a visible capture. | Done: journeys fail on any placeholder draw |
| 2.6m Smooth lighting | An optional smooth mode blends light between tile centres per pixel and fades actor light with sub-tile movement; the default stays the native per-tile look. Native per-tile lighting is unchanged. | Shader and setting tests; zero-allocation frame checks; native and smooth visible captures. | Done (optional; native per-tile stays the default) |
| 2.6 Catacombs exit | A human plays Town→L8→Town in a window with any class, saves and resumes; two players fight on L5. | User playtest report; windowed two-client run with approval. | Pending |

#### Persistence queue (before 2.5)

Clock-gated cohort hosts rewrite the whole 9–14 MB cohort every 20 ticks and on
every due command, and only advance the world at a save. At 60 Hz this saturates
the host. These batches run in order before 2.5; legacy per-session persistence
and immediate scheduling are unchanged.

| Batch | Player-visible outcome | Exit | State |
| --- | --- | --- | --- |
| P1 Live world, timed checkpoints | The host advances every tick in memory, serves snapshots from live state and acknowledges commands without a disk write. It checkpoints every `--checkpoint-interval-seconds` (default 30), on clean shutdown and when the last player leaves. Cohort format 2 keeps each participant's highest acknowledged client sequence plus a bounded recent receipt window; format 1 files are refused at startup with a message naming the folder (never deleted automatically). The handshake carries a host instance ID; when it changes, the client takes the restored snapshot and reschedules its pending commands the host never received from the restored tick. | Killed-host test: restart from the last checkpoint, client reconnects to the rolled-back state and plays on. L5 journey and resume at 20 Hz and 60 Hz with probe p90 near the 20 Hz figure (a remaining 60 Hz poll stall is fixed here or split out). Server/client suites green. | Done; the 60 Hz L3 fight stall is split out as P1b |
| P1b 60 Hz fight hitch | On L3 at 60 Hz the host stalls for 1 s (Release) to 4 s (Debug) while the Warrior fights; a swing comes back TooLate and the journey fails before L4. The same leg failed at 40 Hz before P1. Find what holds the authority lock and bring it under a tick. | `-TargetDepth 5 -FirstFightDepth 5` journey and resume pass at 60 Hz on the Debug server. | Done; level entry still takes one 0.3–1.3 s tick |
| P1c 200 Hz clock | A stalled host slows the game instead of catching up in a burst; one clock read grants at most 50 ms of game time. Live hosts accept gameplay commands up to 2 s late. The client tolerates a slowing server clock. | `-TargetDepth 5 -FirstFightDepth 5` journey and resume pass at 200 Hz on Debug and Release servers. | Done; the 60 s Godot import timeout still loses runs under machine load, and immediate scheduling can still step to a future applied tick |
| P1d Level-entry ticks | First floor entry stops paying for JIT and redundant state re-checks under the lock: the server compiles optimized at first use and warms every floor on a throwaway run at startup. | Release 200 Hz journeys: L2 343 to about 120 ms, L5 570 to 186-242 ms. | Done; floor build (60-75 ms) and admission (40-50 ms) still run in one tick |
| P2 Background checkpoint writes | Capture stays under the state lock; serialization of the captured document, hashing, staging and rename run on a writer thread. One write in flight; a due checkpoint while busy is skipped. A failed write is logged and retried next interval without fencing the host. | Lock hold per checkpoint and its write time recorded by the performance recorder on the saved L8 cohort; interrupted-write and failure tests; journey and resume. | Done; on L8 capture still holds the lock 174 ms (Debug), write 72 ms off it, so P5 is due |
| P3 Server command log (Debug) | Debug server builds (or `--command-log`) append every admitted command, its applied tick and result, joins/leaves and checkpoint markers to a per-run length-delimited protobuf log through a background appender (flushed at least every 100 ms and on unhandled exceptions). A replay tool loads a checkpoint and applies the logged commands from its tick. | Replaying a recorded L5 journey from a mid-run checkpoint reproduces its final checkpoint bytes; the appender never blocks the simulation thread. | Done; `--replay-command-log` reproduced the bytes on 200 Hz journey and resume runs |
| P4 Client command log (Debug) | Debug client builds append each queued and sent command (client sequence, requested tick, payload) and each receipt to a per-run log through the same background appender. | A journey's client log matches the server log's sequences, payloads and results. | Done; `--compare-client-command-log` matched 140 and 33 commands with no unconfirmed sends |
| P5 Cheaper capture (P2 showed the hitch) | Capture under the lock drops below one tick at 60 Hz on L8. It serializes the whole module state to JSON and takes 174 ms on the 14.6 MB Debug L8 cohort. | Measured on the saved L8 cohort. | Done; lock hold 8.9 ms mean, 10.6 ms worst on Debug, with validation and encoding on the writer |

Known gap: a crash can undo one side of a multiplayer trade or drop; forcing a
checkpoint on those is left for Phase 4.

#### Caves queue (L9–L12, quest-disabled)

The shared family chain now supplies native profile inputs, generation, population, routing, AI and art through L16. Caves and Hell user exit playtests remain open.

| Batch | Player-visible outcome | Exit | State |
| --- | --- | --- | --- |
| 2.7a Family-parameterised dungeon chain | The `AuthoritativeCatacombs*` generator, population, depth, door and admission chain becomes one chain parameterised by dungeon family, with Caves and Hell family values. No behaviour change. | Save bytes and canonical hashes unchanged; all suites and CI native comparisons green. | Done (`24323d449`) |
| 2.7b Caves in the profile | First-run setup builds L9–L12 inputs (L3 TIL/SOL/AMP, palettes, population metadata) into the profile; the server loads them without opening an MPQ. | Clean setup produces them; a changed input rebuilds; existing profiles and saves still load. | Done (`f2e5a1775`, `b731ff6b7`) |
| 2.7c Caves generation | A faithful C# port of `level_l3.cpp`: caves, rivers, lava and slime pools, minisets. | Every bundled L9–L12 `.dun` fixture matches in CI. | Done: bundled fixtures match (`7678facea`, `eafeaac04`) |
| 2.7d Caves population | L9–L12 floors populate as native: monsters, uniques, items, themes, barrels, traps, shrines and the Caves doors. | CI-run native population comparisons for L9–L12. | Done: 32 SP/MP populations and 32 Nova comparisons (`2ba3cdb48`, `12dc4f0cc`) |
| 2.7e Descend to L9–L12 | Any class walks L8→L9 to L12 and back; the single-player Caves Town warp and the multiplayer clvl 13 gate work; floors save and resume on a fresh host. | Headless Town→L12→Town journey with fresh-host resume; suites green. | Done (`6d3587d2a`, `ba6e5195c`) |
| 2.7f Caves monsters | Storm (Thin Lightning), Mega (Inferno), Snake (charge) and Succubus (Blood Star) fight as native; legacy AIs retire; black knights traced. | CI-run per-tick native AI traces for each family; journey fights against them. | Done: 41 per-tick native AI lanes (`cdc61588d`, `2c5f13a97`) |
| 2.7g Render the Caves | Setup imports L3 tiles, palettes, objects and L9–L12 monster and missile art; the client draws and lights L9–L12 natively. | Headless draw checks per floor; journeys fail on any fallback; a visible capture. | Done: native-art fallback checks (`2fb01681d`, `a68e6328a`) |
| 2.7 Caves exit | A human plays Town→L12→Town in a window with any class, saves and resumes. | Visible L12 run; user playtest report. | Pending |

#### Hell queue (L13–L16, quest-disabled; the Diablo fight is Phase 3)

| Batch | Player-visible outcome | Exit | State |
| --- | --- | --- | --- |
| 2.8a Hell in the profile | Setup builds L13–L16 inputs (L4 TIL/SOL/AMP, palettes, Diablo quad `.dun` files, population metadata). | As 2.7b. | Done (`c03f5f547`) |
| 2.8b Hell generation | A faithful C# port of `level_l4.cpp`, including the L15 gate and L16 quads. | Every bundled L13–L16 `.dun` fixture matches in CI. | Done (`c03f5f547`) |
| 2.8c Hell population | L13–L16 populate as native with `AddL4Goodies`, no object traps, Hell themes and Hell gold. | CI-run native population comparisons for L13–L16. | Done (`7885e52c3`, `166cb3c5d`) |
| 2.8d Descend to L13–L16 | Any class walks L12→L16 and back; the Hell Town warp and the clvl 17 multiplayer gate work; fresh-host resume. With quests inactive the L15 gate and pentagram open once Hell routing is enabled (documented policy; native comparisons keep the literal quest-gated behaviour). | Headless Town→L16→Town journey with resume; suites green. | Done (`cac83db5b`) |
| 2.8e Hell monsters | Counselor-family casters (Firebolt, Charged Bolt, Lightning, Fireball, Flash) and the remaining L13–L16 monsters fight as native. | CI-run per-tick native AI traces; journey fights. | Done (`fc38854a8`, `c41590b00`) |
| 2.8f Render Hell | Setup imports L4 tiles, palettes, objects and L13–L16 monster art; Hell's light table; the client draws and lights L13–L16 natively. | Headless draw checks; journeys fail on any fallback; a visible capture. | Done (`09ed96bdf`) |
| 2.8 Hell exit | A human plays Town→L16→Town in a window with any class, saves and resumes. | Visible L16 run; user playtest report. | Pending |

Journey tactics, potion reserves and Town Portal escape are implemented: ranged pursuit and boxed-in recovery
(`bacecd8c1`, `501cd3892`, `a735209e2`), shared healing/reserve checks (`e5d7af647`,
`862f7e0dd`, `408688e66`), and native portal escape/restock/return (`801ee7cc2`, `7db3fa6a9`).

### Feature-gap 4.21: Adria stock and paid recharge

Done (`79eea7092`, `c8546dd4a`, `47cb48152`, `cd91bcda8`, `0fdf58476`): native Diablo stock, prices, buy/sell and paid recharge; 360 native cases. Purchases bind hydrated offers when supported; legacy peers retain the opening-sequence guard. Stock refreshes on stairs, warp, Town Portal and death restart, never host checkpoint resume. The visual shop check remains open.

Section journeys use `-Section Cathedral|Catacombs|Caves|Hell` with native Town entrances and fresh-host revisits.
Current results are in [milestone verification](test-history.md#2026-11-20--art-audio-and-menu-milestone).

### Test-suite consolidation (done 2026-11-20)

Behavior coverage and both CI tiers were preserved:

1. Done. Shared replay manifest and runners cover all 394 fixtures in both models.
2. Done. Shared generation/population runners preserve all 771 native phase/case IDs.
3. Done. Shared combat, AI and missile oracle tables cover the crafted RNG seeds and per-case regressions.
4. Done. Shared catalog conformance preserves all 408 case rows and the catalog-specific mutations.
5. Done. One shared host/client admission corpus preserves all 108 cases and 159 checks.
6. Done. Launcher and evidence guards use named behavioral tables.
7. Done. Reproducible fixtures cover historical regressions and preserve legacy save checks.
8. Done. Class fixtures reuse compiled Cathedral depth inputs and PowerShell startup for data guards.

### Base-game quest campaign (implemented 2026-11-22)

D1 and Q1–Q8 are merged and reviewed. Native New Game enables all 16 base quests with setup schema 27 and command-log v13. The startup check passes all eight quest stages. Seed sweeps over every native family and quest mode found no New Game startup failures after the Hell arrival and Catacombs L8 hallway fixes. Live results are in [the quest campaign milestone](test-history.md#2026-11-22--base-game-quest-campaign).

- D1. Native hit/item rolls with replay compatibility (2.8), store quote admission (4.19, 12.9) and Crown `INT_MIN` life publication (2.10).
- Q1–Q4. Town introduction; Cathedral, Catacombs and set-level quests with exact returns and cold resume.
- Q5–Q6. Caves (Anvil, Black Mushroom) and Hell (Warlord, Lachdanan) quests.
- Q7–Q8. Lazarus, the L15 gate, L16 seals, Diablo, the ending and the normal-launch exit.

### Quest journey limitations

Every quest journey passes at 50 Hz; Catacombs and Chamber of Bone were the last, on 2026-12-29. Limits of that evidence:

- Betrayer: passed on 2026-12-24 and 2026-12-26 at 50 Hz with `warrior-lair.json`, after the set-level art fix ended 65 to 150 ms lair frames.
- Diablo: passed on 2026-12-26 at 50 Hz, seed 0, from Town through the ending checks and a fresh-host reload. The hero's gear is deliberately lucky, so this is no evidence of balance. The Warrior ending movies and credits played in a window on 2026-12-27 (`-Visible`); the Rogue and Sorcerer endings, with their own class movies and a fresh-host reload, passed on a hidden desktop on 2026-12-31 (`-QuestClass`, one test hero per class). The return to the menu after the movies is only unit-tested. `-QuestCheckpoint` starts from a saved L16.
- Catacombs: passed on 2026-12-29, seed 10, with its resume. It uses the level 32 `warrior-lair.json` hero, so it is no evidence that L5-L8 quest fights are survivable at the usual level.
- Chamber of Bone: passed on 2026-12-29, seed 10, with its resume. Leoric and Poisoned Water passed again on 2026-12-28. The three set levels were looked at in a window on 2026-12-29 and are lit correctly. Chamber passed again that day in a window, with its resume, after the bot fixes.

2026-12-16 audit, recorded in the [changelog](CHANGELOG.md):

- Walking: an approach step that a hit displaces by one tile, or that the host refuses, is replanned under a progress budget (64 attempts without progress, 512 in all) that reports what blocked it. An accepted step that never leaves its start tile still fails after eight. Betrayer's portal, lair-exit and pentagram walks use the Warrior travel helper.
- Fighting: Lazarus's lair had none of the Hell safety rules, so the Warrior spent its belt and died. The lair now keeps the Hell potion reserve, heal margins and pursuit withdrawal, and escapes by Town Portal. Lair walks and the Zhar, lair and Diablo fights restock instead of fighting on.
- Server: Town Portals cast on a set level now use the native arrival both ways (Town arrival one tile southeast, free-tile search on return), proven by server tests for the lair and Leoric's tomb. Remaining difference: walking onto a set-level portal does not enter it; the client must send the portal command, as the bot does.

Earlier findings, recorded rather than looped on:

- **Bot pace is the main cause of pack losses.** The same Catacombs stage reached L7 at both rates in about the same wall time. At 50 Hz the bot drank 4 potions in 15,700 ticks with no restock trip; at 200 Hz it drank 56 in 67,400 ticks. The median gap between commands in melee was 17–22 ticks against 63–73, because the 5–8 ms frames, command lead and snapshot age are wall time. Run quest journeys at 50 Hz; add tactics only for stops that remain there. Every quest log ends with a `Native combat pace` record. Wall limits scale below 200 Hz, capped at 4x, so a 20 Hz run can still be cut off.
- **Godot crash (fixed 2026-12-13).** A stopped `AudioStreamGeneratorPlayback` reads its generator through a raw pointer on the audio thread, and the mixer let Godot free that generator first. Each playback now references it. Both dumps faulted while the client was quitting. A headless stress run crashed at the same address before the fix and passed after it, and no client crashed in the 2026-12-13 rerun, including three exits after a bot failure. The fault was never reproduced through quitting itself.
- Confirmed fixed: the Cathedral seed 0 deadline and Ogden speech, the Cathedral seed 1 exit from Gharbad, the Caves resume, the Leoric gate, the Caves Mushroom Patch approach and L10 pickup, and both Hell seeds with their fresh-host resume.
- Hell packs raise the healing margin (75%/85% with two/three or more attackers); watch the Hell section journey for earlier potion-budget retreats.
### Open items

- Of the journeys that rely on seeded loot, only the Diablo stage has run on a schema 27 profile, whose drops differ from schema 26.
- Remaining Classic differences, all small: `/inspect` shows a player on another level as last seen; closing the stash with a lifted item leaves it on the cursor (a server-held one drops, as native); the native Auto Refill Belt option is absent; gamepad Heal Other uses the nearest visible monster and ignores nearby towners; on a link slower than one walking step a cast waits for the walk to end.
- An authored-content save (not a native campaign) whose old stash deposit left its gold pile behind is refused further stash gold until the pile is dropped and picked up again.
- Slow client test `LiveServerRestoresSorcererRechargeAfterProcessRestart` failed in two of four full runs on 2026-12-26 and passed alone. It sends one real-time command, which a loaded host refuses.
- `NativeShrineHostPublicationTests` type 10 (Cryptic, which casts Nova) takes 15 s alone and passes its 30 s limit only on an unloaded PC.
- `NativeMissileArtTests.ThirtyNativeMissileSelectionsAllocateNothingPerFrame` failed once in the 2026-12-14 client suite and passed alone. Cause unknown.
- `MenuHeroContinuityTests.CreateGameRecoversTheOriginalCohortsInterruptedArchive(committed: False)` failed once under full-suite load (no `.pending` file) and passed five isolated class runs; a routine save may take the injected fault first. Unconfirmed. The `committed: True` case failed the same way on 2026-12-30 with two suites running at once, and passed three class runs alone.
- Journey-bot fixes await a milestone rerun. L4 sarcophagus uses a lower-exposure approach and a Town refill budget, L7 shrine combat re-aims after a refused attack, L6 theme pursuit avoids incoming acid, and Hell descent searches toward its exact stair in short steps.
- Scripted windowed playtests of Caves, Hell and Adria's shop passed 2026-12-24 (Warrior, quest-disabled, Debug interface in the dungeons). The human Town-to-L12 and Town-to-L16 reports remain open.
- Parity/robustness: Crown `INT_MIN` life steal and persistent `WeaponExplosion` (inventory 2.10);
  quote omission/empty-quote replay (4.19, 12.9); profile existing-cohort restores (27–35 s, 180 s allowance; 12.7).

### Phase 3: Complete client

- **Remaining native artwork. Implemented.** Native inventory, spellbook, character sheet, store and dialogue text boxes, Cathedral automap layer and movies.
- **Sound and music. Implemented.** Native gameplay and interface cues, streamed music, movie audio, Town greetings and per-resident gossip.
- **Original menu options. Implemented.** The temporary interface supports the original Options, main, hero and game flows. Host-dependent settings follow their advertised capabilities.

The full Town-to-Diablo playthrough, paired native/Godot rendering comparisons and final native menu styling remain open.

#### Classic interface queue (started 2026-12-16)

A selectable Classic interface replicates the original UI exactly; the current interface stays as Debug. Classic adds a DevilutionX-style settings menu for the client's extra options; the native five-item in-game Options menu is unchanged. Surveys: `docs/ai/classic-ui-survey-frontend.md` and `docs/ai/classic-ui-survey-ingame.md` (temporary).

- C0. Interface switch and frame: `Interface` option (Classic default, Debug fallback when the UI pack is missing, launcher override), 640x480 logical render with upscaling, debug overlays hidden, native key defaults in Classic. Acceptance bots force Debug.
- C1. Native menu toolkit: 640x480 menu canvas, art lists, pentagram spinners, bigtgold font, sliders, scrollbar, text edit, popups, menu sounds.
- C2. Control panel behaviour: info box (`control_infobox.cpp`), level-up button, pause overlay, `diablo_msg` notifications, hover outlines for actors and objects.
- C3. Speedbook (S, right-click) and F5–F8 assignment from it.
- C4. Native cursor item model for inventory, belt (1–8) and stash.
- C5. Front-end screens on the toolkit: main menu (with Replay Intro), hero select/create/load/delete, difficulty, Esc menu, native Options, settings menu with interface mode and key bindings.
- C6. Native text panels: store rows and pentagram cursor, gold split prompt, quest log list, F1 help text, automap captions, font colours.
- C7. Multiplayer front end within host support, connection progress, native system messages. Multiplayer chat merged with the social batch.
- C8. Paired native/Godot captures of every Classic screen.

Closed 2026-12-31 (cg batch), superseding the matching notes below: menu cursor, fade and held pad repeat; native player, dead-player, Resurrect and lit-tile picking with `pcurstemp`; spell target cursors, held right-button repeat and casting while walking; scroll use from the inventory and belt; hero speech; hover outlines without texture readback, and item outlines; freed hero slots reused with the highest slot first; the two-handed ghost, slot backs and sprite anchors; automap types on M; monster history; shrine messages by player; `/inspect`, `/seedinfo`, `/ping` and portrait inspection; pickup to the cursor while the inventory is open, held by the host; the native dialog for a refused difficulty; no pause overlay on a host that cannot pause; the ending returns to the main menu without a movie pack.

C0 merged 2026-12-16. Until C2/C3 land, Classic pause, automap type and the speedbook are no-op hooks. Not yet mapped in Classic: native F/G brightness, F2/F3 quick save and load, V, Y and the L chat log; (native uses the wheel). Build-time tooltips stay cleared after a runtime switch back to Debug. C1 merged 2026-12-16; known gaps: the gmenu current-option refresh and save-on-close (needed by C5), held D-pad/stick repeat, no software cursor, fade palette or RedBack tint yet; accepted deviations are UTF-16 edit indices, '?' for invalid UTF-8, bounded loops where native loops forever, no DrawStringWithColors or CJK tall line height, and per-menu double-click memory. C2 and C3 merged 2026-12-16. Open from their reviews: the hover-outline atlas readback (`GetImage` of whole atlases, cache thrash on overflow; index-0 pixels outlined); normal monsters lack PrintMonstHistory kill and resistance lines (needs kill counts in the snapshot); shrine messages also fire for other players' shrines; Heal Other/Resurrect hover is not wired; a host without pause shows the overlay only, and pad Start cannot leave pause; the info-box name tables have no test against `assets/txtdata`; the speedbook keeps input by being the HUD's last child and allocates per icon each frame; the wheel cycles spells only over the world. C5a merged 2026-12-16 (main menu with a Settings row in DevilutionX's place, hero select/create/delete, difficulty and a quest campaign step). Open: the death prompt always restarts in town (native single player loads the save or exits); a host that refuses a difficulty shows a non-native popup; Multi Player and resumable direct sessions still use the Debug pages. C4 merged 2026-12-16 (native item cursor, Classic stash, outline mask cache). The cursor is local until the final placement; the host has no held-item state. Open: the outline index-0 skip assumes palette indices in `SpecularTexture`; hero speech is not ported. The stash swap host crash found in review is fixed (2026-12-17): the host uses the native stash footprint rule and validates every swap before mutating. C5b merged 2026-12-17: the original in-game menu (Save Game, Options, New Game, Load Game, Quit Diablo; multiplayer Restart In Town), Options with Color Cycling plus an added Speed slider, a DevilutionX-style settings menu from the main menu, and Classic quit without confirmation. Open: Restart In Town also needs the host to allow the restart. C7 merged 2026-12-17: the Classic multiplayer front end (TCP connection list, multiplayer hero screens, Create/Create Public/Join with the 20/30 level gate, native failure dialogs and the progress dialog with Cancel) and the 1.09 death behaviour (single-player game menu opens on death; Esc while dead opens the menu). Not native, recorded: Resume Session, the game name step, Local Games, the "Connecting..." caption and phase percentages. Open: Classic has no Direct Connect without a roster hero. C6 merged 2026-12-17: native store text pages (StoreManager port with native list orders, prices and offer ids), the gold split prompt, the quest log, F1 Diablo Help, automap captions and character-sheet colours. Additions kept: Adria's "Restore mana", Gillian's "Access Storage" and the finished-quest block (DevilutionX). Open: the character sheet labels still come from the data/char art. cgaps merged 2026-12-17: Classic F/G brightness, F2 quick save (pauses, saves, resumes) and F3 quick load, stair and trigger hover text, pad Start leaving pause, a name-table test against assets/txtdata, and shrine messages only after a local request. Open: a shrine message can show if another player uses a shrine while this client's request is pending. C8 merged 2026-12-17: `tools/run-classic-capture.ps1` drives a windowed Classic run through 22 screens with native-layout outlines (run 4 passed; the death menu and campaign step are skipped). Live runs found and fixed: movies could not be skipped because the hidden Classic menu took their keys; a, c, x and v could not be typed; store buy lists coloured usable items red; the Godot belt labels showed over empty slots. cswitch merged 2026-12-17 (user decision): Classic is the default interface; Insert (rebindable `InterfaceToggle`) and the settings entry switch Classic and Debug at runtime, closing interface-only panels and returning a held Classic item. Headless, acceptance and overrides stay forced except the Classic capture. play2 merged 2026-12-20 (user playtest): native cursor picking (CheckCursMove port with objdat/monstdat selection regions and sprite opacity masks) for human play in both interfaces, off when headless or in acceptance runs; barrels hover; dungeon outlines write palette indices; Shift stand-ground with held repeat; a click closes NPC and quest text. Recorded deviations: light-radius visibility stands in for IsTileLit, no pcurstemp stickiness, no Resurrect or dead-player picking. play1 merged 2026-12-20 (user playtest): window title "Godevilution"; Classic keeps 4:3 letterboxed through a frame presenter; a ScalingFilter option (Sharp area sampling by default, Nearest, Smooth, area downsampling); Previous Menu over the panel works; Esc closes the Classic game menu during a pending pause; ` (Quoteleft) is the default interface switch; Debug world zoom 75-300% (wheel over the world, PageUp/PageDown/Home), saved. The shaders, letterbox and zoom were seen live 2026-12-23. play1b: the default switch also matches the physical key under Esc on any layout and labels it from the layout; Debug zoom minimum 75%. run merged 2026-12-20 (user choice: separate key): hold T (pad RightStick) to run; the host halves the per-tile walk time (4 ticks), plays both footsteps, allows it always in single player and per game in multiplayer (`--allow-run`, default on); pressing or releasing T mid-walk re-issues the walk once; the Running fields are omitted from saves when false, so old saves load and legacy bytes are unchanged. Bots and acceptance runs never run. social merged 2026-12-23: host-relayed multiplayer chat (native talk panel, player messages, L chat log, V version, F9-F12 quick messages, `/help`), never saved, logged or hashed; the hero list in slot order; a refreshing local game list; trigger click snap for human Classic play; the party panel as an option (off by default, Y); gamepad speedbook movement; a level-0 readied spell kept greyed for human Classic play; the unusable-item tint and two-handed ghost; one player-id rule for automap, chat and party colours. The Classic capture now requires the Adria, Wirt and Griswold pages, a timed run step, a 16:9 window shot and Debug zoom, and fails on any failed shot. Open: `/inspect`, `/seedinfo` and `/ping` need host data; a new hero is appended instead of reusing a deleted slot; the ghost is a plain 50% blend. shops (2026-12-23): Wirt's SpawnBoy stock and 50-gold look, Griswold's premium items (SpawnPremium/ReplacePremium, Smith-row persistence, protocol fields 900+), gold merging, CanBePlacedOnBelt belt moves and the belt-key guard behind replay version 10; hero-list stats in a `hero-stats.json` side file. shops2: two-handed moves between hands and equipping from the belt or stash into occupied slots go through the host's planned displacement (refused unchanged when the inventory has no room); the host enforces Wirt's look per visit. Open: no seeded native trace yet for the vendor generators. shops3: the paid look is saved while his store is open, and vendor items the floor profile does not bind can be dropped, restored and carried.

## Working rules

The [worker guide](ai/worker-guide.md) expands these into batch contracts,
porting rules, tiered verification, a documentation budget and a reviewer checklist.

- **Done means playable.** Each batch ends with a gameplay demonstration through
  the normal launch, not only a scoped check.
- **CI stays green.** Do not commit on red; skipped parity tests are reported.
- **Lean documentation.** Record facts once, briefly. Do not add tests that
  assert documentation wording; prefer link and heading checks.
- **Refactor on contact.** Split any file over about 2k lines when it is next
  changed.
- **Fewer, larger batches** organised around a playable family and reviewed
  against the native source.

## Keep the plan current

Update this file, [working status](migration-status.md) and the affected
[inventory subitems](feature-gap-inventory.md) together when a phase or batch
starts or finishes, or when scope, evidence or blockers change. Keep history in
the [changelog](CHANGELOG.md), [test history](test-history.md) and Git.
