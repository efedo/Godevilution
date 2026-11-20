# Near-term work plan

Updated 2026-11-19. The playable-first recovery plan began on 2026-10-23.
This file owns the execution order. [Working status](migration-status.md) owns
current facts, the [feature inventory](feature-gap-inventory.md) owns completion
states, and the [completion plan](completion-plan.md) keeps the full M0–M5 exits.
Workers follow the [worker guide](ai/worker-guide.md).

## Why the reset

Backend infrastructure is substantial, but nothing a person can launch shows a
playable native Diablo world. The normal client draws authored content with SVG
stand-ins. Native Town/Cathedral routes run only as headless scripted journeys on
profiles compiled by hand from extracted retail files, and a stale local profile
is already rejected by the current launcher. Each native feature was rebuilt
inside bespoke owner/registry/fingerprint/admission plumbing (Catacombs: about 10k
C# lines plus 10k test lines against the 2.9k-line native `level_l2.cpp`, with no
playable floor). CI had been red since 2026-08-01.

## Adopted decisions

1. **Parity bar.** Keep exact parity where players or saves can observe it:
   seeded generation, combat numbers and item rolls. Obtain it by close
   translation of the native source, verified by a small CI-run set of seed and
   replay comparisons, not per-feature RNG trace suites.
2. **Scope order.** Diablo single-player, all classes, Town through L16 and
   Diablo first. Multiplayer stays on the same protocol with a smoke check at
   each phase exit. Hellfire follows complete Diablo.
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
| 3 | Complete client | Every panel, quest, store and effect needed for Town to Diablo, plus audio and menus; a human plays Town to Diablo | Pending |
| 4 | Finish and harden | Hellfire, multiplayer/recovery hardening, packaging, M5 legacy retirement | Pending |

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
| 2.3 Render the Catacombs | Setup imports the native L2 tiles, walls, palette and objects; the client draws L5–L8 natively, including doors. Lighting, palette cycling and wall blending stay Phase 3 for every level. | Headless draw checks per floor; a visible capture run with the user's approval. | Done (headless); visible capture awaits approval |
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
| 2.6e Native monster art | Setup imports every L1–L8 monster's native sprites (with unique and colour-variant remaps); the client draws them standing, walking, attacking, hit, special and dying in all eight directions, and corpses as their last death frame, instead of coloured squares. | Importer, catalog and presentation unit tests; server projection tests for the action cursor; the headless L8 journey requires native monster draws on L1–L8 and resumes; an automated windowed capture; suites green. | Done: all seven headless journeys pass with native monster draws required; a visible L8 run captures each fight and corpse |
| 2.6f Bot chase against ranged monsters | The journey bot closes on retreating archers and casters instead of trailing them: it predicts their retreat, cuts corners, and switches to reachable targets. | Unit tests for target choice and interception; journeys after 2.6i. | Done: all seven journeys pass |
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

Bot tactics, potion reserves and Town Portal escape are Done: ranged pursuit and boxed-in recovery
(`bacecd8c1`, `501cd3892`, `a735209e2`), shared healing/reserve checks (`e5d7af647`,
`862f7e0dd`, `408688e66`), and native portal escape/restock/return (`801ee7cc2`, `7db3fa6a9`).

### Feature-gap 4.21: Adria stock and paid recharge

Done (`79eea7092`, `c8546dd4a`, `47cb48152`, `cd91bcda8`, `0fdf58476`): native Diablo stock, prices, buy/sell and paid recharge; 360 native cases. Purchases bind hydrated offers when supported; legacy peers retain the opening-sequence guard. Stock refreshes on stairs, warp, Town Portal and death restart, never host checkpoint resume. Visual shop check and Hellfire stock remain open.

Acceptance: nine headless journeys (normal, door, shrine, theme, sarc, micro10, micro20, caves, hell) on master: all passed at 200 Hz on d21a4d2f8 (batch 28ao), with kills on L9–L12 and L13–L16 and Town Portal escape and restock round trips. QA on db97c7dd1: Diablo 4,957, server 2,721 (one known flaky trap test passed alone), client 3,192, native parity 5 + 564.

Depth journeys now use `-Section Cathedral|Catacombs|Caves|Hell`: native saved-hero Town entrances,
section-only combat and fresh-host retained revisits. Unit/suite verification is recorded in the handoff;
section-scoped Godot journeys await the orchestrator (no change to queue order).

### Test-suite consolidation (next queued work)

Preserve behavior coverage and both CI tiers; consolidate in this order:

1. Replay manifest.
2. Generation/population runners.
3. Combat/AI/missile oracle tables.
4. Catalog conformance.
5. Admission mutation corpus.
6. Launcher/evidence tables.
7. Private reproducers.
8. Runtime amortization.

### Open items

- User checks: Caves exit, Hell exit and Adria normal-launch visual shop check; Hellfire stock stays deferred.
- Parity/robustness: Crown `INT_MIN` life steal and persistent `WeaponExplosion` (inventory 2.10);
  quote omission/empty-quote replay (4.19, 12.9); profile existing-cohort restores (27–35 s, 180 s allowance; 12.7).

### Phase 3: Complete client

- A1 publishes an indexed UI pack with palettes and font metrics.
- A2 uses the pack for the native HUD, automap, character sheet, inventory, spellbook and Town shop menus. The windowed capture and depth journeys exercise the native controls.
  Discovery survives a cold resume. Depth journeys require the UI pack and exercise the native controls.
- A3 uses indexed world palettes and lighting, Caves/Hell cycling, vision-driven wall masks, native
  foreground order and stone shatter. Palette selection copies generation RNG, and walls blend indices.
  Setup schema 15 combines A2 and A3. GPU comparison awaits the
  art/audio/menu pass.
- B1 adds positional effects, streamed speech/music and persisted bus settings. Schema 17 validates the
  published audio identity and inventory alongside the art packs. One worker refills all four audio outputs.
  Launches stage selected packs, and setup reclaims art once all current markers and leases release it.
- B2 publishes scoped native cues with the chosen variant. B3 plays live, admitted cues and footsteps
  through the native mixer and stops speech on dismissal or scene change. B2 review aligned shared
  combat RNG and added an initial audio sequence watermark. Audible verification remains.
- B4 binds streamed music to the title and admitted dungeon family, stops before known cross-family loads
  and retries failed streams on floor admission. Same-family playback, focus mute and native interface cues are supported.
- A4 adds private schema-18 Smacker conversion, native loading art and progress, palette fades, death/restart and ending screens.
  C3 wires startup movies, title and 30-second attract playback. Lazarus playback awaits the native Lair encounter and greeting completion. Windowed playback evidence remains open.
- C1 adds the temporary game-menu Options screen, migrates staged preferences once and merges edits from shared clients.
  Gamma uses the existing brightness value, and speed uses negotiated single-player control.
  Walking volume controls B3 footsteps. Run-in-Town, friendly-fire, quest and pickup rules await host support.
- C2 adds the temporary title/menu flow, hero roster, local hosting and direct join, and authority-paused single-player
  Save and Load. Review checks cover multiplayer hero and stash persistence, difficulty gates and pause through reconnect.
  C3 adds native Help, Support and Credits, persistent keyboard/gamepad bindings,
  language selection from the public catalogs and additional local settings. Unsupported rules display
  their host requirement. C3 review covers focus-pause recovery, spell hotkeys and native input, audio and startup edge cases.
  Menu verification covers legacy receipt conflicts, archive recovery from Create Game, bounded save history, roster proof, replay and legacy names.
  Multiplayer transport limitations are recorded in the [feature-gap inventory](feature-gap-inventory.md).
  Full menu styling and live Godot checks remain open.

- Remaining UI work includes quest and store flows, belt and spellbook details, live HUD and automap
  parity and native menus.
- Move the acceptance harness out of the shipped client assembly or behind a
  build flag; stop adding a root launcher per scenario.

## Working rules

The [worker guide](ai/worker-guide.md) expands these into batch contracts,
porting and verification rules, a documentation budget, stop conditions and
a reviewer checklist.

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
