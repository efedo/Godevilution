# Verification history

This is a curated record of accepted, scoped verification and material open
limits. It is not a release-readiness claim or a replacement for the current
[migration status](migration-status.md) and [feature inventory](feature-gap-inventory.md).
Commit IDs identify the source change; a pass applies only to the scope stated
here. Git history preserves older document versions; detailed assertions remain in
the referenced test sources. Do not copy raw outputs into historical archives.

## Client and host verification

### 2026-12-31 — Classic gaps, item rules and the other class endings

Master `7b32d21f5` plus this batch, on a schema 27 profile and a hidden desktop, 50 Hz, seed 0. Rogue: Town through Diablo, her movie and the credits passed; the reload after them timed out waiting for the server (180 s, machine at full load), and a rerun from the seals checkpoint passed with its reload (775 s). Sorcerer: the first run ended on the pack-leader fault, the second on the hero's death; with a level 45 test hero it passed whole (1,835 s). The heroes fight hand to hand with lucky gear, so this is no evidence of balance. The Classic capture passed with 36 screens and two skipped, with spell icons in the speedbook. Non-slow suites: client 4,648, server 2,225 and Diablo 4,437 passed; one Diablo file-lock test failed under load and passed alone. Not run: slow suites, `/inspect` and portrait inspection with two live clients, and picking up to the cursor in a live game.

### 2026-12-30 — Original item dice and the failing GitHub checks

Brings in the October branch `fix/timedemo-parity` (pull requests 2 and 3). Native on Windows: `pack_test` 55, `writehero_test` 1, `store_transaction_test` 33, `vendor_test` 12 and `objects_test` 23 passed; `replay_test` passed except for three stale fixture copies in the local build folder. `timedemo_test` cannot run in the local build. Native/C# comparisons: Domain 5, Diablo 185, client 3 and server 10 passed. C# non-slow: Diablo 4,353, server 2,211 and client 4,431 passed. C# slow: Diablo 207 passed; server 227 passed and 6 timed out beside the Diablo run, and their three classes passed alone (107). Nine original save seeds give their original items, and eight give their recorded items on an older profile. No live journey was run on a schema 27 profile.

### 2026-12-30 — Nova near the map edge

Master `6b13da6f5` plus this fix. Fifteen edge and corner casts of Nova, Immolation and Flame Wave failed before the fix and pass after it; Nova and Immolation bolts fly exactly as in the middle of a large map. The two live tests now wait for the bolts to reach the client; both ended the session with the reported error before the fix and pass after it. Non-slow suites: Diablo 4,334 passed; client 4,431 passed; server 2,210 passed and 1 failed (`CreateGameRecoversTheOriginalCohortsInterruptedArchive(committed: True)`, a known load-sensitive test, 3/3 alone). Slow tests and a windowed run were not done.

### 2026-12-30 — See-through walls after scrolling

Master `7dece3618` plus this fix. The Chamber of Bone passed in a window at 50 Hz, seed 10, with a fresh-host resume (1,268 s) and no shader buffer overflow. All four book-room candles show behind the front walls both before the save and after the reload; before the fix only the back one showed before the save. A separate small Godot 4.7.2 project reproduced the fault with a scroll of 100 pixels and measured the correct copies at about 1.4 ms per frame more for 400 see-through walls. The PC was locked, which held windows to about 4 frames per second, so this run says nothing about frame rate. Client: 4,431 non-slow passed, 22 skipped. Not run: slow tests, server suites (no server change), and other levels in a window with the fix.

### 2026-12-29 — Chamber reload with a held clock

Master `10e369413` plus the held clock, windowed at 50 Hz, seed 10: Chamber of Bone passed in 940 s with its fresh-host resume. The first restored snapshot was 13 ticks after the saved evidence; without the hold it was at least 348 ticks after the save. The earlier reload mismatch was never reproduced with a named difference, so its cause (a Horned Demon pushing the hero) stays an inference. Server: 2,209 non-slow passed and 2 failed. `PickupTransfersAnAuthoritativeWorldItemIntoTheInventory` still expected the top-left cell from before the native pickup order of `8b5ef1e64`; it is corrected and its class passes (104). The other is a shutdown race, listed in the work plan. The Betrayer, Diablo and other quest stages were not rerun with the held clock.

### 2026-12-29 — Chamber of Bone passes in a window

Master `614d7df6d` plus the bot fixes, windowed at 50 Hz, seed 10: Chamber of Bone passed in 849 s, including its fresh-host resume, with no shader buffer overflow. All five pictures, one of them after the reload, look right by eye. The run before it completed the level but lost the Connect click of its second launch, so it never reached the reload. Neither the strike-back after an object nor the Connect retry was needed in the passing run; the strike-back choice has unit tests, the retry has none. Client: 4,430 non-slow passed; an earlier run had one Nova failure, recorded in the work plan. A comment in the reload check changed after the run. Not run: slow tests, server suites (no server change), and the other quest stages with these bot changes.

### 2026-12-29 — Quest set levels watched in a window

Master `8b5ef1e64` plus this batch, windowed at 50 Hz, seed 10. Pictures were checked by eye, not against retail frames. Before the shader buffer fix: Poisoned Water passed (1,074 s) and looks right; Chamber of Bone passed (888 s) but drew tiles fully bright and logged 4,114 buffer overflows; Leoric's fight passed but its reload timed out waiting for the server. After the fix, with no overflow logged: Leoric passed (658 s) and looks right before and after its reload. Chamber looks right, but its two runs failed: one at the check after its reload, one when the bot let the hero die after the first lever. Neither failure is a lighting fault; both are open items in the work plan. No Chamber picture after a reload exists with the fix, and Water was not repeated. Client: 4,423 non-slow passed; `OwnedPortalOpensOnceAndKeepsLoopingAcrossIdleAdmissionsAndFreshHost` and `FloorAndIconSelectionAllocateNothingPerFrame` each failed once on an allocation limit in earlier runs and pass alone. Launcher tests 90 passed, set-level server tests 5 passed. Not run: slow tests, the full Server and Diablo suites.

### 2026-12-29 — Catacombs and Chamber of Bone pass

Master `bf56c7112` plus this batch, headless at 50 Hz, seed 10, each with a fresh-host resume. Leoric (471 s) and Poisoned Water (426 s) passed on 2026-12-28; Chamber of Bone (710 s) and Catacombs (1,127 s, final source) on 2026-12-29. The first three ran before the pickup order changed. The Catacombs run before that change was refused Arkaine's Valor at its last step; `PickedUpQuestItemsLeaveNativeRoomForBodyArmor` reproduces a refusal with a comparable backpack, but that run did not record its own. Client: 4,422 non-slow passed. Diablo: 4,318 non-slow passed and one failed on the old backpack cell; its corrected class passes. Server: 245 passed in the replay, save, item and launcher classes. Not run: slow tests, the full Server suite, and the Betrayer and Diablo stages with these bot changes.

### 2026-12-27 — Diablo ending watched in a window

Master `2040ecdc3` plus the visible ending capture. From a saved L16 at 50 Hz, the windowed fight passed and the ending played: `Diabvic2` 74.5 of 74.5 s and `Diabend` 55.0 of 55.0 s, both with sound throughout, then the credits loop with its music for 45 s until Escape. Frames taken every 5 s show the expected pictures. The reload launch passed. The headless stage then passed from the same save in 344 s on the same source. The first headless attempt never started its fight: the server did not finish restoring the save within 180 s (about 65 s the day before) while another project was using the computer. Not covered: the return to the main menu after the credits, and the Rogue and Sorcerer endings. Client: 4,407 non-slow passed; launcher tests 94 passed.

### 2026-12-26 — Diablo and Betrayer pass; saves after a dropped unique

Master `2226ee0de` plus this batch. At 50 Hz, headless, seed 0, on the same source: Diablo passed for the first time in 1,668 s (seals, Town save, fresh-host fight over a 44-step route, victory archive, queued ending, fresh-host reload), and Betrayer passed in 1,072 s. The ending movies were not watched. Earlier runs the same day stopped on a lair boss, on a refused save, and on casters in the lair's corridor. The refused save is reproduced by `AUniqueDroppedBetweenTwoFirstEntriesStillLoads`, which fails on the old source; the original save then loaded and its fight passed in 321 s. Suites including slow tests: Diablo 4,523 passed; Server 2,435 passed and 1 timed out while both ran in parallel (`RecreatingLocalMultiplayerKeepsBothHeroesAndStashesInAFreshWorld`, passes alone). Client: 4,407 non-slow passed on the final source; full runs including slow tests each had one or two timing failures that pass alone.

### 2026-12-24 — Diablo with the shared boss loop

Master `b193fab60` plus the shared boss loop. Diablo ran once at 50 Hz, headless, seed 0, for 1,302 s: it opened all four seals, then stopped alive with "The native L16 Diablo survived 5 combat attempts without damage or a kill (64 in all)" without walking to him. Client suite 4,406 passed, 0 failed. Server code did not change. The handling of refusals after his death has not been exercised.

### 2026-12-24 — Diablo seals and the lair exit

Master `86765426b` plus the seal-walk restock and set-level arrival fix. Diablo ran twice at 50 Hz, headless, seed 0. The first run (771 s, before the arrival fix) killed Lazarus but could not leave the lair: the exit refused while the hero stood on it. An occupied L15 return tile reproduces the refusal in `LairReturnPortalSearchesPastAnOccupiedL15Tile`; the live tile was not recorded. The second run (1,082 s) left the lair, restocked twice on L16 and opened all four seals, then stopped alive when the bot's four attack calls ended before Diablo died. Non-slow suites, run in parallel: Client 4,405 and Diablo 4,315 passed; Server passed 2,203 and failed `SnapshotAndTimingProbeRecordsCorrelateOutsideAuthorityLock` on a timeout, whose class then passed three of three alone.

### 2026-12-24 — Betrayer and Diablo with the lair hero

Master `ed697f567` plus the lair hero and set-level art binding. At 50 Hz, headless, seed 0: Betrayer passed for the first time in 867 s with 21 potions, including Lazarus's death, both fresh-host resumes and the pentagram to L16. Diablo passed the lair, reached L16 for the first time and stopped alive at full life: the walk to a seal has no Town restock and met the four-potion reserve. An earlier run the same day, before the art fix, killed Lazarus but stopped on duplicate evidence, and died in the lair in Diablo at 67 ms a frame; frames there now average 7.5 ms. Client suite 4,438 passed, 0 failed; the hero and launcher contract classes passed 40 of 40; the binding test was corrected after review and fails on the old source. Leoric's tomb, the Chamber of Bone and the Poisoned Water Supply were not measured after the fix. The hero's gear is deliberately lucky, so these runs are no evidence of combat balance.

### 2026-12-24 — Classic gaps, shops and Caves/Hell playtests

Master `009e4a499`. Non-slow suites on the merged tree: Client 4,404, Diablo 4,314 and Server 2,201 passed with 0 failed. The server suite failed two timing tests while all three ran in parallel and passed in full alone; the later one-line new-game fix ran its focused classes. `tools/run-classic-capture.ps1` passed with 36 screens: Adria's menu, stock and recharge pages, Wirt's 50 gold look, Griswold's premium list, a first walk step of 9 ticks against 5 while running, the letterboxed 1280x720 window, Debug zoom at 75% and 200%, and the talk panel and chat log. Earlier runs found the chat log never being built and the belt drawing over the talk panel, both fixed. Windowed `test-godot-native-depth-progression.ps1 -Section Caves` and `-Section Hell` (`-Visible -TickRateHz 200`) passed: a Warrior kill and native draws on each of L9-L12 and L13-L16, return to Town and fresh-host resume. Quests were off and the dungeon runs used the Debug interface. Not run: other classes, Classic in a dungeon, chat between two live clients.

### 2026-12-20 — Playtest fixes and Run key

Master `2ffb58c67` (play2, play1, play1b, run). Non-slow suites: Client 4,339 and Server 2,179 passed with 0 failed; Diablo 4,273 passed with 4 failed, all `ClassProgressionAdapterDefaultsToItsBoundClassAtTownOrL1` cases expecting the feature set without the new Running flag. The expectation was updated and the class passes 5 of 5. One windowed `tools/run-classic-capture.ps1` run passed with 25 screens, including the six-row Options menu, the ` switch to Debug and back, and the switch over the game menu; Debug draws through the new scaling shader and the Godot log has no shader errors. The captures read the 640x480 root texture, so the Classic letterbox presenter, Debug zoom and Run were not seen on screen.

### 2026-12-17 — Classic default and Insert switch capture

Master `d35feebce` plus capswitch. One windowed `tools/run-classic-capture.ps1` run passed with 25 screens captured: the 22 Classic screens plus Insert switching to Debug (1280x720 Debug layout, tooltips restored, no Classic canvas visible), back to Classic, and over the open game menu (the Classic gmenu became the Debug game menu and returned). The death menu and campaign step were skipped. Unit suites were not rerun for this entry.

### 2026-12-17 — Classic interface capture

Master `bc34b61ce` plus C8. Client 4,157, Diablo 4,277 and Server 2,165 tests passed with 0 failed on `361f315de`; later batches ran focused classes only. One windowed `tools/run-classic-capture.ps1` run captured 22 Classic screens at 640x480 (front end, Town panels, stores, stash, game menu, Options, multiplayer front end) and passed; the death menu and campaign step were skipped. The shots were checked by eye against native layouts; no retail frames were diffed.

### 2026-12-16 — Bot audit run at 50 Hz

Master `6b88d59dc`. Client 3,819, Diablo 4,269 and Server 2,165 tests passed with 0 failed (22, 315 and 28 skipped). Catacombs, Chamber of Bone, Betrayer and Diablo ran once at 50 Hz and stopped further than before, as listed in [quest journey limitations](work-plan.md#quest-journey-limitations). The Warrior reached Zhar, passed both Chamber levers and made eight Town Portal restocks from Lazarus's lair; it died in the lair in Betrayer and Diablo. No client crashed.

### 2026-12-16 — Remaining quest journeys at 50 Hz, second rerun

Master `b7e9dc058`. Client 3,782, Diablo 4,266 and Server 2,165 tests passed with 0 failed (22, 315 and 28 skipped). Catacombs, Chamber of Bone, Betrayer and Diablo ran at 50 Hz and stopped again. Betrayer reached Lazarus's lair and the Warrior died there. No client crashed.

### 2026-12-15 — Remaining quest journeys at 50 Hz

Master `c552d33ac`. Client 3,769, Diablo 4,266 and Server 2,165 tests passed with 0 failed (22, 315 and 28 skipped). Catacombs, Chamber of Bone, Betrayer and Diablo ran at 50 Hz. All four got further than on 2026-12-14 and stopped at new points. Betrayer and Diablo cleared L14. No client crashed.

### 2026-12-14 — Quest journey fixes at 50 Hz

Master `08a3df2ba`. Diablo 4,266 and Server 2,165 tests passed with 0 failed (315 and 28 skipped). Client: 3,761 passed, 22 skipped and 1 failed; that allocation test passed when run alone, and the suite was not repeated. Of eight quest journeys at 50 Hz, Cathedral seeds 0 and 1, Caves and Leoric passed with their fresh-host resume. Catacombs, Chamber of Bone, Betrayer and Diablo stopped. No client crashed.

### 2026-12-13 — Stopped quest journeys at 50 Hz

Master `b9c571ffb`, nine quest journeys at 50 Hz. Hell seed 1 passed with its resume; the other eight stopped. No hero died and no client crashed. Unit suites were not rerun; no code changed.

### 2026-12-13 — Audio crash fix and bot pace at 50 Hz

Master `1aacc9856`. Unit suites (default tier): client 3,778, Diablo 4,581, server 2,193, no failures.
The Hell seed 0 quest journey and its resume passed at 200 Hz. The Catacombs stopped on L7 at 50 Hz and at 200 Hz, and Hell seed 1 stopped on L14; see [quest journey limitations](work-plan.md#quest-journey-limitations). No Godot crash occurred.

### 2026-12-12 — Quest restocking, routing and Godot crash dumps

Master `b643440af`. Unit suites (default tier): client 3,755 and Diablo 4,581, no failures; server 2,193 with one load-sensitive failure that passed five isolated class runs.
At 200 Hz the Poisoned Water quest journey passed again; the other ten stopped, as listed in [quest journey limitations](work-plan.md#quest-journey-limitations). Godot crashed in both Hell runs with one shared fault address.

### 2026-12-11 — Quest run budget, healing and routing

Master `dbbb92efb`. Unit suites (default tier): client 3,729, Diablo 4,581, server 2,193, no failures.
At 200 Hz the Poisoned Water quest journey passed for the first time; the other ten rerun quest journeys stopped early, as listed in [quest journey limitations](work-plan.md#quest-journey-limitations). Correction (2026-12-12): the Catacombs run also ended in a native Godot access violation (exit 0xC0000005); its dump was deleted unread.

### 2026-12-09 — Quest bot and campaign dialogue

Master `00ddfd795`. Unit suites (default tier): client 3,719, Diablo 4,581, server 2,193, no failures.
The Town smoke and the Town quest journey passed at 200 Hz; the other eleven quest journeys stopped early, as listed in [quest journey limitations](work-plan.md#quest-journey-limitations). No Godot crash occurred.
### 2026-11-22 — Quest New Game seeds and art follow-up

Master `5a366db49`, setup schema 26. Unit suites: client 3,741, Diablo 4,826 and server 2,427, with load-sensitive tests passing in isolation; a Barbarian Rage fixture race (ambient combat before the cast) was fixed and passed 10 fresh-process runs.
All eight quest startup stages and the Town smoke check passed. Seed sweeps (2,048 per mode for every family, 4,096 per mode for Catacombs) found no startup failures.
The Cathedral, Catacombs and Chamber of Bone quest journeys no longer draw placeholders and stop later on bot combat or chest approaches.

### 2026-11-22 — Base-game quest campaign

Master `9be3b36a1`. Unit suites: client 3,738, Diablo 4,813 and server 2,427. The load-sensitive tests passed in isolation; two client restart tests failed deterministically and were fixed separately.
`tools/test-quest-startup.ps1` passed all eight stages (Town to Diablo). The Town smoke check and the Town quest journey passed at 200 Hz.
The other eleven quest journeys stopped early after three fix passes; the causes are listed in [quest journey limitations](work-plan.md#quest-journey-limitations).

### 2026-11-20 — Art, audio and menu milestone

Master `37dbf26b7`. Unit suites passed (client 3,836, Diablo 6,053, server about 2,804, with known load-sensitive tests passing in isolation).
Native parity passed 32 corpora and 606 comparisons. The Godot audio underrun probe and Town smoke check passed.
The windowed Release presentation capture passed through movies with audio, Town panels, stores, gossip, Cathedral, death, menus and exit.
Cathedral, Catacombs and Catacombs door passed at 200 Hz. Caves passed at 200 Hz on `de5ae9708`. `micro10` and `micro20` passed.

### 2026-11-18 — Caves/Hell, Adria and journey recovery

Master `85edd274b`: trusted fixed-Witch carried-item aliases (`7db3fa6a9`) admit L2 and later families;
reconnect keeps the displayed snapshot's admitted art identity (`711e437fb`). Reserve fixes count only
healing supplies and let shallow travel/door checks heal and continue (`862f7e0dd`, `408688e66`).
Existing-cohort startup has a bounded 180 s restore allowance (`bacecd8c1`); 27–35 s restores need profiling.
Journey bot hardening (`03f494ab1`–`d21a4d2f8`): owned-portal returns, queued-walk settlement, route-blocker
reveal and clearing, exact portal entry, chest-step collision retries, chases that survive expired targets,
fresh-state cast targeting and confirmed tab/belt controls.
Acceptance: nine headless journeys (normal, door, shrine, theme, sarc, micro10, micro20, caves, hell) on master: all passed at 200 Hz on d21a4d2f8 (batch 28ao), with kills on L9–L12 and L13–L16 and Town Portal escape and restock round trips. QA on db97c7dd1: Diablo 4,957, server 2,721 (one known flaky trap test passed alone), client 3,192, native parity 5 + 564.

### 2026-11-16 — The Caves (2.7a–2.7g)

On `3b2b24792` (master with the Caves line merged): server 2576, Diablo 4419 and client 2698
passed; native comparisons 5 Domain and 317 Diablo cases, including 41 per-tick Caves AI lanes,
32 L9–L12 population and 32 Nova trap captures. A fresh setup (schema 10) imports L9–L12 art.
All seven standard headless journeys passed first time, and the new Town→L12→Town journey (a
clvl 24 Warrior, `warrior-l12.json`) killed on each of L9–L12, drew native Caves art and resumed
on a fresh host, once the PowerShell evidence checks accepted floors past L8 (`ba6e5195c`).
Two visible L12 runs captured native Caves terrain, objects and fights on every floor, then the
bot died retreating after emptying its belt (it carries no inventory potions); the fight capture
range and an inventory-potion race were fixed on the way.
### 2026-11-16 — Solid objects, object art, portals, smooth lighting (2.6j–2.6m)

On `b0a5dbf64`: server 2538, Diablo 4194 and client 2594 passed; native comparisons 5 Domain
and 261 Diablo cases. One client allocation test (`NativeMonsterFrameSamplingTests`) failed in
the full run and passes alone. Journeys then exposed a shield hidden by its authored item type;
player art now uses the native item type (`e9cff032c`). A visible L8 run on `e767cfec8`
passed and its captures show native braziers and wall torches with no fallback marker; its
fresh-host resume died in a fight on L6. Headless on `e767cfec8`: normal L8, door, shrine,
theme and 10 Hz micro passed first time; 20 Hz micro passed on rerun after an asset import
timeout; sarcophagus passed on the third run after two journey-bot deaths.
### 2026-11-15 — Bot chase, item and missile art, lighting (2.6f–2.6i)

On `0b95704b8`: server 2461, Diablo 4097 and client 2444 passed; native comparisons 5 Domain
and 261 Diablo cases. A rebuilt setup imports 609 item clips and 145 missile clips beside
the monster pack. All seven headless journeys passed (normal L8, door, shrine, theme,
sarcophagus, 10 Hz and 20 Hz micro), requiring native monster, item and missile draws with
no fallback marker. A visible L8 run passed including its fresh-host resume; captures show
dark rooms outside the light radius, native belt icons and native arrows. The last light
offset fix (`1964802b6`) was merged on its unit tests without a separate review.

### 2026-11-14 — Native monster art (2.6e)

Suites after merging `b0e098fbd`: server 2397, Diablo 3968 and client 2249 passed; native
comparisons 5 Domain and 261 Diablo cases. A fresh setup imports 695 monster clips (574
atlases; only the unused Worm 56–59 sheets missing). On `07ae1f245` all seven headless
journeys passed, each requiring native monster and corpse draws with no fallback marker;
before the `.gdignore` fix two timed out importing the atlases and two died in fights. A
visible L8 run on `7e899ef81` drew and captured a native fight and corpse on each of L5–L8,
then died in its fresh-host resume fight. Native pixel comparison of monster frames is open:
the native capture cannot export isolated monster frames (synthetic CL2/TRN tests only).

### 2026-11-12 — Bounded late-input retry (2.6d)

Suites on `d64531dd8`: server 2319, Diablo 3939 and client 2113 passed; native comparisons
5 Domain and 261 Diablo cases. All seven headless journeys passed (normal L8, door, shrine,
theme, sarcophagus, 10 Hz and 20 Hz micro). A journey-bot healing experiment (merged as
`59def2ebb`, reverted in `d64531dd8`) passed normal and sarcophagus 3 of 6, against 6 of 6
before 2.6d; its failures were deaths without potions on L4 and L6.

### 2026-11-10 — Game speed (2.6c)

After merging master `519569ef2`: Diablo 3939, client 2061 and server 2318 passed. One server
failure, `CommandTimingLauncherContractTests` on `TownCaptureSmoke`, is already on master. Same
script on seed 7, L1: 1x and 20x states match at tick 400. Explicit headless 20 s walk at 20x of
20 Hz with level-scoped references: host 397–398 of 400 ticks/s (Town and L1), snapshot admission
p95 ≤ 0.16 ms, no `TooLate`, 181 of 183 Town steps on their tick (2 accepted 6 and 27 ticks late).
Release windowed Town smoke capture (1x) passed. Not run: Godot journeys at speed.

### 2026-11-10 — Lighter, steadier client (2.6a)

Suites on `de8a160ab`: Diablo 3939, client 2006 and server 2293 passed; native comparisons
5 Domain and 261 Diablo cases. One server concurrency test timed out under load and passed
5 of 5 in isolation. All seven headless journeys passed (normal L8, door, shrine, theme,
sarcophagus, 10 Hz and 20 Hz micro). In-memory replays matched every receipt and state
hash for the optimised path search (268 commands) and the cached prediction (153 clicks;
all 12,544 Town cells). Offline Town pipeline allocation: 32.6 to 0.014 MB/s idle.
Automated windowed capture (`tools/run-auto-capture.ps1`, 60 FPS + VSync, RTX 3070) on
`aa1aaccda`: Release idle 62 ms CPU/s and 0.16 MB/s, walking 123 ms/s and 2.2 MB/s,
p99 frame 17.8 ms; Debug idle 138 ms/s, walking 186 ms/s, p99 19.2 ms.

### 2026-11-07 — Responsive, smooth play (2.6a)

Suites on `d739bbfc6`: server 2289, Diablo 3927, client 1779, all passing; native comparisons 5
Domain and 261 Diablo cases. Later fixes kept the client suite green (1802). Under six CPU-load
workers a fixed 50 ms command lead failed 2 of 4 cohort-portal runs with `Rescheduled`; the
adaptive lead failed 0 of 4 with all 624 receipts accepted. A one-tick lead (5 ms at 200 Hz)
made a store close `TooLate` by 15 ms; the 50 ms floor fixed it. Headless journeys on
`252a53b13`: normal L8, shrine, theme, sarcophagus (twice), 10 Hz and 20 Hz micro passed; door
passed 3 of 4 (plus 2 of 2 on `e02c8e501`). The door failure was a death at an L7 door: an
in-memory replay matched every receipt, and the bot's object approach never heals (unchanged
since before 2.6a). Offline: 20,000 atlas lookups 1.9 ms/0 bytes versus 32.7 ms/34 MB; Town
culling visits 662 of 12,544 cells. Windowed CPU measurement is pending.

### 2026-11-06 — Trapped sarcophagi (2.5d)

`-RequireTrappedSarcophagus -TargetDepth 4` at 200 Hz passed twice: the L4 sarcophagus at (33,62)
opened at tick 6592 and its Firebolt trap fired at 6593, releasing one skeleton, retained after
fresh-host resume. Door, shrine, theme and 10/20 Hz micro journeys passed. The normal L8 journey
passed 1 of 4; the failures were L6 potion exhaustion (two deaths, one stalled climb). Replaying both
failed command logs against 2.5c and 2.5d gave identical outcomes, so this is existing bot
instability, not a regression. Suites: server 2278 (one load-only PowerShell harness timeout, 16 of
16 alone), Diablo 3927, client 1505. Native comparisons: 5 Domain and 261 Diablo cases.

### 2026-11-06 — Theme room objects (2.5c)

200 Hz Debug journeys and resumes passed: normal L8, seed 0 trapped door L8 (L7 trap fired at tick
16975), seed 98 shrine L5, and `-CatacombsSeed 8 -RequireThemeObject -TargetDepth 5` (L5 book stand
at (61,57), one drop). 10 Hz and 20 Hz L1 micro journeys passed. Full suites: server 2229 (one
load-only failure in `ClockGatedCohortSnapshotPollTests`, which passed three times alone), Diablo 3927,
client 1430. Native comparisons passed locally (261 managed cases) except the CI-only MPQ capture. The
journeys found an Identify publication fence and a missed 150 ms trap missile; both fixed with tests.
Sol 6.1 review accepted every package.

### 2026-11-06 — Fast test suites (T1)

Default tiers (`--filter-not-trait Category=Slow`), three runs each: client 14 s, server 37 s, Diablo
30 s, all passing; slow tiers (`--filter-trait Category=Slow`) passed once at 68, 89 and 57 s. Client
suite before T1: 950 s. All 8,212 baseline cases kept, 149 moved to the slow tier; each converted family
failed against a deliberate production fault (in-process hosts, 200 Hz, fake clock). Sol 6.1 review
accepted every step. The town-travel receipt timeout seen once during step 4 did not recur.

### 2026-11-05 — Vanilla shrines (2.5b)

200 Hz Debug journeys and resumes passed: normal L8, seed 0 trapped door L8, and `-CatacombsSeed 98
-RequireShrine -TargetDepth 5` (Mysterious shrine, native art, effect retained). 10 Hz and 20 Hz L1
micro journeys passed. Suites: server 2137, Diablo 3873, client 1380 passed, none failed. Native
comparisons passed locally (257 managed cases) except the CI-only MPQ capture. Sol 6.1 review: findings
fixed, then accepted. Seed 98 to L8 died twice on L7 to Familiars, confirmed native-correct.

### 2026-11-05 — Traps, chests and drops (2.5a)

Debug L8 Warrior journey and resume passed: chest and pickup 15.3 s; `-CatacombsSeed 0
-RequireTrappedDoor` 39.6 s, firing the L7 door. Suites: server 2055, Diablo 3865, client 1336 passed,
none failed; explicit trap matrix passed. Native comparisons passed locally (231 managed cases) except
the MPQ reader capture, which needs `spawn.mpq` and is left to CI. Sol 6.1 review: findings fixed,
then accepted. Trapped sarcophagi stay refused.

### 2026-11-04 — Cheaper capture (P5)

Saved 14.6 MB L8 cohort, full timed lock hold with a command log attached: Debug 8.86 ms mean, 10.58
worst over 17 captures; a worker's Release run measured 6.13 mean, 13.00 worst over 18. Deferred bytes
match the synchronous path on that cohort after live door mutation. 200 Hz Debug journey and resume
passed; replay gave the same 8997266 and 8937985 bytes. Suites: server 1924, Diablo 3855, client 1267
passed, none failed. Independent Sol 6.1 review: two findings fixed, then accepted.

### 2026-11-04 — Debug command logs

200 Hz `-TargetDepth 5 -FirstFightDepth 5` Debug journey and resume passed. Replay from each run's
first checkpoint with a participant: generations 2 to 4, 140 commands, same 9007180 bytes; 5 to 7,
33 commands, same 8975639 bytes. Client logs against server logs: 140 and 33 commands matched, 0
sends unconfirmed. Suites: server 1911 passed, client 1267 passed, Diablo 3853 passed. Capture
still runs under the lock, so log capture cost stays with P5.

### 2026-11-03 — Clock-gated command lead bound

200 Hz `-TargetDepth 5 -FirstFightDepth 5` journey and resume: Debug 3 of 3, Release 2 of 2, no
TooLate in any receipt. Journey leads are unchanged, p50 36-43 and largest 68-81 ticks against
76-81 in earlier journeys; these runs held clock share 0.96-0.98, so they did not reproduce the
slowed fight, which only tests cover. Client suite 1266 passed, 18 skipped. Across the two Release
resumes NotAllowed receipts rose to 9 and 15 (1-5 before); they carry the normal lead of about 21
ticks and fall in fight stretches, as before the fix, so they look like longer fights. The trace
does not record command intents, so this is not proven.

### 2026-11-03 — Level-entry ticks

Slowest tick per first entry, `-TargetDepth 5 -FirstFightDepth 5` at 200 Hz on a Release server
with the machine under other load. Before: L2 343 ms, L3 133, L4 162, L5 570. After, two runs:
L2 118-121, L3 112-117, L4 124-136, L5 186-242, of which JIT is a few ms. Cathedral entries now
spend 60-75 ms building and 40-50 ms admitting. Warm-up takes about 2 s on Release and 6 s on
Debug. Debug entries stay slow (one run: L2 435 ms, L3 549 ms).

Journeys: Release 1 of 1 on the final code, and 2 of 2 with temporary timers. Debug 3 of 3 on
the final code; one earlier Debug run with temporary
timers failed on L3 when a heal was refused: the client scheduled it 884 ticks ahead, and it ran
too late. Probe samples stop at 2 s, so most of that was the clock projection outrunning a slowed
server, since bounded; the rate of this failure is unmeasured. Fight-tick cost of losing tiered PGO could not be told from noise on this machine.

Server suite 1896 passed (17 skipped), Diablo suite 3853 passed. The native progression tests
pass with the local all-class profile (19 of 19). `AuthoritativeCatacombsFloorAdmissionTests`
and the native population integration tests need private oracle inputs absent here and did not run.

### 2026-11-03 — 200 Hz journeys on the paced clock

`-TargetDepth 5 -FirstFightDepth 5` journey and resume, with the machine under other load:
200 Hz Debug server 4 of 4 played, Release 2 of 2, 60 Hz Debug 2 of 2. A fifth Debug run
stopped before play because the source was edited during its import. Clock share at 200 Hz:
Debug 0.96–0.97 journey, 0.91–0.93 resume; Release 0.97–0.98, 0.96–0.99. Snapshot materialize
including tick execution: p50 8–23 ms, largest 0.82 s. Snapshot gap p90 about 200 ms at 200 Hz.
An earlier batch also passed 20 Hz, but lost several runs to the 60 s Godot import timeout under
load, which remains. Server suite 1895 passed, 17 skipped; client suite 1259 passed, 18 skipped.
Both ran before the final bot-only receipt change. Immediate scheduling, the
`ServerHostOptions` default, can still advance to a future applied tick in one step.

### 2026-11-03 — Acceptance bot main-thread stall

`-TargetDepth 5 -FirstFightDepth 5` journey and resume, Debug server: 20 Hz and 60 Hz pass;
200 Hz passes 2 of 4, both failures character deaths (L3 melee; a potion refused while dying).
The stall, WASD and duplicate `TooLate` failures did not recur. Client suite 1255 passed,
18 skipped, 1 failed: `TimingProbeCorrelationAndExpiryIgnoreOldReplies` (connection aborted),
which passes alone 8 of 8 and with its class 3 of 3.

### 2026-11-02 — Background checkpoint writes (P2)

On a fresh 14.6 MB L8 cohort, Debug server, 17 checkpoints: capture under the lock
p50 173 ms, max 193 ms; write off the lock p50 74 ms, max 89 ms. A traced 60 Hz
`-TargetDepth 5 -FirstFightDepth 5` journey and resume pass (probe p90 1 ms, no
retransmission), as does a 20 Hz L8 journey and resume. New tests park a write to
show polls and ticks continue, a due checkpoint is skipped and forced boundaries
wait; injected failures before and after the rename keep the host running and the
generation chain valid. The cohort poll tests passed 20 of 20 repeats. Eight repeat
full Server runs each had 0–2 timeouts in existing tests that have no timed cohort
(PowerShell launcher harnesses, session restore), on a loaded machine; a passing
clean run had 1885 passed, 18 skipped. Diablo suite 3852 passed (708 skipped) except the known `WorkerDelegation` check against an uncommitted plan; client suite 1250 passed (18 skipped).

### 2026-11-01 — 60 Hz fight hitch (P1b)

Temporary timers placed the L3 stall in monster AI, mostly native visibility and
pack line of sight: 27–45 ms per tick in Release against a 16.7 ms budget. The fix
uses a hash set for the vision-blocked cells. Afterwards a traced 60 Hz `-TargetDepth 5
-FirstFightDepth 5` journey and resume pass on the Debug server. Probe p90 is 1–2 ms
with no retransmission, and melee reactions average 14.6 ticks (0.24 s). Each level
entry still takes one 0.3–1.3 s tick. Results: Diablo suite 3852 passed (708
skipped) except the known `WorkerDelegation` check against an uncommitted plan,
Server suite 1881 passed (17 skipped), client suite 1250 passed (18 skipped).

### 2026-11-01 — Timed cohort checkpoints (P1)

Server suite 1881 passed (17 skipped). Client suite 1249 passed (18 skipped) with
one failure, `LiveCohortRestoresOwnedTownPortalAndNonOwnerUseAfterProcessRestart`:
it killed the host and expected the last acknowledgement saved. It now quits cleanly
and passes. `CohortPendingCommandRecoveryTests` kills the host after an applied but
unacknowledged move. The replacement host resumes from the admission checkpoint and
the client reschedules the move, which lands once. A traced 20 Hz `-TargetDepth 5
-FirstFightDepth 5` journey and resume pass: probe p90 1 ms (15 ms before) and melee
reactions 5.6 ticks (9.9). At 60 Hz probe p90 is 2 ms (325 ms), but the journey fails
in an L3 fight on both the Debug and Release servers. The authority lock is held for
1–4 s with one timed checkpoint in the run, and a TooLate swing never lands (split
out as P1b).

### 2026-11-01 — Tick-rate synchronization and rates above 40 Hz

`ClockGatedPlayStaysSynchronizedAtTheHostTickRate` passes at 9, 20 and 41 Hz (about
17 s); a one-off run also passed at 60, 80, 100, 150 and 200 Hz. A traced 60 Hz
`-TargetDepth 5` journey failed: probe round trips rose to 325 ms at p90 (15 ms at
20 Hz) as the 20-tick cohort checkpoint ran three times a second, melee reactions
averaged 69 ticks, and after 205 s the client stopped polling (no probe, snapshot or
command afterwards) while its view froze, as in the earlier 40 Hz L6 run. Journeys
above 20 Hz are not yet reliable.

### 2026-11-01 — Clock-gated command lead

`ClockGatedRoundTripWindowTests` (7) and `AcceptanceTickBudgetTests` (16) cover the
recent-maximum lead and the tick budgets; the client protocol suites, including the
live-server tests, pass (185, 4 skipped), and the launcher contract tests pass (48).
A traced 20 Hz `-TargetDepth 5 -FirstFightDepth 5` journey and resume pass: melee
reactions average 9.9 ticks (36.4 before), with no retransmission or TooLate in 177
commands. Before the fix, one 1,320 ms probe during L5 generation held the lead at
about 36 ticks for the rest of the session. A 40 Hz journey with tick-counted waits
froze its L6 view for about 23 minutes with no command pending; that remains open.

### 2026-10-31 — Catacombs ranged and missile monsters

`ThemeRoomGenerationTest.CaptureNativeCatacombsRangedAi`, now in
`tools/run-native-oracle-parity.sh`, free-runs seven lanes (Skeleton and Goat archers,
Acid Beast, Poison Spitter, Magma Demon, Blood Stone, Familiar) for 300 ticks;
`AuthoritativeCatacombsRangedAiNativeOracleTests` matches RNG, player life, tile, hit
points and every live missile each tick (7 of 7), and the ten melee lanes still match.
The full parity script passes locally against `build/x64-Debug` (19 captures; the MPQ
digest read a private archive through `GODEVILUTION_MPQ_ORACLE_ARCHIVE`). New tests
bound the actor AI vars, ranged cursor and missile state, refuse them in older cohort
formats, restore them on a fresh host, and keep the AcidSplat, AcidPuddle and
MagmaBallExplosion identities through the mapper, validator and client. A replay of a
stalled L6 save captured the cohort on all 1,174 ticks with a native Arrow in flight.
With the native packs, the `-FirstFightDepth 5` Warrior journey kills on each of L5–L8
and resumes (Debug server); its new timing shows 2,142 s for 42,823 ticks, clock share
1.00. Diablo.Tests (3850), Server.Tests (1876) and client protocol tests pass apart
from the expected worker-pool documentation test. Both multiplayer smokes pass with
resume.

### 2026-10-31 — Catacombs melee monsters

`ThemeRoomGenerationTest.CaptureNativeCatacombsMeleeAi`, now in
`tools/run-native-oracle-parity.sh`, free-runs ten lanes (Zombie, Fallen, Skeleton,
Scavenger, Sneak, Goat melee, Fat, Bat, Gargoyle, Horned Demon) for 300 ticks;
`AuthoritativeCatacombsMeleeAiNativeOracleTests` admits each actor through the
production Catacombs adapter and matches RNG, player life, tile, hit points and the
hidden flag every tick (10 of 10). New codec tests refuse Fade and Sneak state in
older cohort formats; the mapper, host
validator and client model keep the Acid missile identity. With the native packs,
`test-godot-native-depth-progression.ps1 -TargetDepth 8 -TestParticipant warrior-l8`
(clvl 18) kills on each of L1–L8, draws natively through L8 and resumes (Debug
server). All ten explicit progression tests pass; Diablo.Tests (3841), Server.Tests
(1872) and client protocol tests (1224) pass apart from the expected worker-pool
documentation test. Both multiplayer smokes pass with resume.

### 2026-10-29 — Render the Catacombs

The headless native scene capture now exports the L2 art; the explicit
`NativeSceneArtImporterTests` match every Town, Cathedral and Catacombs piece, special
and published pixel (16 of 16, scene pack imported from the capture). New unit tests
cover the Catacombs scene family and its missing-family refusal, the Catacombs object
catalog (levels 5–8, L2 palette and doors, refusing Cathedral levels and L1 art), its
import beside an unchanged Cathedral catalog, L2 door presentation, and the player
pack's dungeon mapping. A rebuilt setup writes both packs. With them,
`test-godot-native-depth-progression.ps1 -TargetDepth 8 -TestParticipant warrior-l8`
draws the Catacombs scene, native player and bound object catalog on each of L5–L8
(2, 3, 3 and 9 native objects on arrival; opened L5 doors draw natively) and resumes
(Debug server). Diablo.Tests (3841) and Server.Tests (1870) pass apart from the
expected worker-pool documentation test; client protocol tests pass 1223, with
`DeferredCommandTimingTests.TimingProbeCorrelationAndExpiryIgnoreOldReplies` failing
once under full-suite load and passing 3 of 3 alone. Both multiplayer smokes pass.

### 2026-10-29 — Single-player Town warp

Explicit progression tests: `SinglePlayerL5WarpUpOpensTheTownWarpAndRestoresCold`
(unlock, unchanged closed-Hell choices and fingerprint, ungated warp-down, byte-identical
restore on a fresh activation), `PreTownWarpSinglePlayerSaveRestoresWithClosedTownWarp`,
`OpenedDoorsReachTheL5WarpUpAndWalkingOntoItReturnsToTown` (three doors, then Town
(49,22)), `KilledCatacombsArcherRestoresOnAFreshHost` (failed before the fix), and the
multiplayer restore keeping the clvl 8 gate (failed before the fix). New unit tests cover
the Town catalog unlock, Catacombs door selection, and the MonsterArrow "Arrow" identity in
the server mapper, host validator and client model. With the native packs,
`test-godot-native-depth-progression.ps1 -TargetDepth 5 -TestParticipant warrior-l8`
passes: the Warrior opens three L5 doors, arrives in Town at (49,22), takes the Town warp
to L5 and back, and the fresh-host resume takes it again (Debug server).
Both multiplayer smokes (L1 fight and the clvl 8 warp to L5) still pass with resume.
All nine explicit progression tests pass; Diablo.Tests (3841), Server.Tests (1870) and
client protocol tests (1217) pass apart from the expected worker-pool documentation test.

### 2026-10-28 — Multiplayer Catacombs

The multiplayer Catacombs theme-pass (44) and chest (4) captures, now in
`tools/run-native-oracle-parity.sh`, match their consumers alongside the
single-player cases (96 of 96). The archive-backed fresh and ready population
oracle matches all 32 multiplayer cases (and the 32 single-player ones). The
explicit `MultiplayerTownWarpGatesCharacterLevelEntersL5AndRestoresCold` refuses
the warp at clvl 1 with a one-tile turn-back, enters L5 at clvl 8, round-trips
the cohort byte-identically and returns to Town at (49,22). With the native packs,
`test-godot-native-multiplayer.ps1 -TargetLevel 5 -TestParticipant warrior-l8`
takes two clvl 13 Warriors through the warp to L5 and resumes both there on a
fresh host; the default L1 Warrior/Rogue fight and resume still pass (Release
server). Diablo.Tests (3840), Server.Tests (1854) and client protocol tests (1213)
pass apart from the expected worker-pool documentation test. L5 has no fight until Catacombs AI (2.4).
After merging the checkpoint-cost work both multiplayer smokes pass on the Debug
server; Server.Tests (1868) pass apart from `ConnectedSessionsReceiveDistinctEntityIds`,
a load flake that passes alone.

### 2026-10-28 — Cohort checkpoints off the poll path

Headless `-TargetDepth 8` with `warrior-l8` passed its Journey and fresh-host Resume
on the Debug server (checkpoint interval 20). The explicit `CohortPublicationCostTests`
on the saved L8 cohort: poll median 55–69 ms, materialize P50 27–33 ms (was about
1.6 s); the file is 13.7 MB (was 24.4 MB). Server and Diablo suites pass apart from
load-only flakes that pass alone and also occur on 52500163a.

### 2026-10-28 — Descend to L5–L8 (server)

The explicit `AuthoritativeCatacombsNativeProgressionTests` took a Warrior, Rogue
and Sorcerer from L1 to L8 by stairs on the rebuilt all-class profile, saved
format 12, restored on a fresh candidate with byte-identical recapture and climbed
back to L1. `PathThroughTheUpStairReachesTheNextCatacombsDepth` fails without the
mid-path stair fix. Diablo.Tests and Server.Tests pass apart from the expected
worker-pool documentation test and a timing flake that passes alone; client
protocol tests and the 132 oracle consumers pass (the MPQ capture needs
`spawn.mpq`, run in CI); `NativeSourceExportReferenceTests` (explicit, 6) pass.

Headless `-TargetDepth 8` with `warrior-l8` passed its Journey (Town→L8→Town) on
the Debug server. Its fresh-host Resume was refused `TooLate` on every command with
the Debug server and passed with `-ServerBuildConfiguration Release`. The command
timing trace showed snapshots every 1–2 s: the host captures and saves the whole
cohort (6.7 MB at activation, 18 MB at L8, about 0.4 s to capture and serialize in
Debug) on every snapshot poll. The same delay makes the Town held-WASD step fail
about half the time (commands are scheduled 1–2.4 s ahead).

### 2026-10-28 — Catacombs inputs in the profile

`NativeSourceExportReferenceTests` (explicit) matched the archive-built L5–L8 tables
byte for byte against the native-exported pack. `run-godot-client.ps1 -SetupOnly`
rebuilt the profile with the fifth pack and reused it on rerun; the headless Town–L4
journey (`warrior-l4`) and fresh-host resume passed on it. The pre-2.1 profile still
activates on the host, but its replaced art packs fail the journey draw checks.

### 2026-10-27 — Two-player native smoke (windowed)

With the user's approval, `tools/test-godot-native-multiplayer.ps1 -Windowed`
passed twice with the setup-built player, scene, Towner and object packs: in
Journey and Resume each client drew its peer with native art (no fallback) and
saved a capture showing both players on L1; the Warrior and the Rogue earned 90
and 54 XP. The first windowed attempt timed out waiting for that draw on both
clients before the failure reported draw state; its cause is unknown. The headless
run with the same check also passes.

### 2026-10-27 — Two-player native smoke (headless)

`tools/test-godot-native-multiplayer.ps1` passed twice on the setup-built
all-class profile: the Warrior and the Rogue each killed on shared L1 (90 and 64
XP on the first run), then both clients restored entity, L1 position, experience
and command cursor on a fresh host and took the next command (a clock-gated
`TooLate` refusal is repeated). The first attempts found the host refusing any
kill with two players on a level; the explicit server test
`MultiplayerWarriorKillsWithRogueOnSharedL1` fails without the occupancy fix and
passes with it. The windowed run, where both clients draw each other, was not run.

### 2026-10-26 — Multiplayer native Cathedral

`test-cathedral-fresh-population.ps1 -Multiplayer` captured 16 fresh native
multiplayer Cathedral populations (repeated byte for byte) and the C# generators
matched all 16; the single-player corpus is unchanged and its pipeline still
passes. The explicit `TwoMultiplayerParticipantsEnterCathedralL1` server theory
passes for class pairs (0,0), (0,1) and (2,1), with more and fuller-life L1
monsters than single-player on the same seed. On the setup-built all-class
profile, `NativeMultiplayerCreate` passed headless: a Warrior created the run and
walked to L1, a Rogue joined and walked there, and both clients saw the pair on
L1 (146 L1 monsters). Diablo.Tests (except the known worker-delegation document
check), Server.Tests and the client protocol tests pass, and the single-player
`-TargetDepth 1` Journey/Resume still passes. Healer Resurrect stock, Town warps,
fighting together and resume (1.5b) were not covered.

### 2026-10-26 — Playtest controls and brightness

After the user's first playtest found Town too dark and movement unreliable, the
Warrior Journey plays the Town controls. `test-godot-native-depth-progression.ps1
-TargetDepth 1` passed headless and with `-Visible`: Escape disarmed the readied
Repair skill, a floor click walked to (60, 67), holding W walked 4 tiles, and
brightness 50 raised the world's mean luminance from 0.12 to 0.22. New
`NativeBrightnessTests` pin the native tone curve and `ScreenDirectionMovementTests`
the WASD directions; the client protocol suite passes. Native brightness 0 stays
the default; the user playtest is pending.

### 2026-10-25 — Rendered Town to L4

`test-godot-native-depth-progression.ps1 -TargetDepth 4 -TestParticipant
tools/native-test-heroes/warrior-l4.json -Visible` passed windowed on the local
Vulkan GPU, with fresh-host Resume; `-TargetDepth 1 -Visible` also passed.
Captures of Town, L1-L4 and Town again show native Town and Cathedral tiles, the
native Warrior and L1 objects; the Hero, Items and Trade panels worked with real
clicks (Repair skill, weapon round trip, Smith buy at 25 and sell at 7, native
residents drawn at the Smith). Headless `-TargetDepth` 1 to 4 pass. One earlier
headless L4 run failed when the Town Healer refused `NotAllowed` after the
return to Town; the journey now logs the Warrior's state and retries that
refusal, and the refusal did not recur. Monsters use generic art; lighting,
palette cycling and wall transparency are not native; the Smith offers only its
pinned rows. The user playtest is pending.

### 2026-10-25 — Cathedral L1-L4 on the default profile

On the setup-built all-class profile, `test-godot-native-depth-progression.ps1
-TargetDepth n` passed headless Journey and fresh-host Resume for each floor:
L1 with a new Warrior, L2-L4 with `warrior-l2`..`warrior-l4` (clvl 3/5/7). Each
run earned one XP kill per floor through the target, restocked at Pepin, returned
to Town and resumed with an exact cold baseline and every floor retained; L4
passed twice. One grind run (clvl 1, 826 XP after L1, death on L2) is the only
measured hero basis; deeper heroes follow native progression. Combat stays as
native allows: a level-7 Warrior is hit-recovery-locked by L4 Hidden packs, so
the bot retreats to Town at 60% life with two potions left. Looting, Rogue and
Sorcerer four-floor journeys and the windowed launch were not run.

### 2026-10-24 — One profile, all supported classes

On the setup-built all-class Town profile, `test-godot-native-classes.ps1
-NativeTown -Class` passed headless Journey/Resume for Warrior (Repair), Rogue
(bow combat, no class ability step) and Sorcerer (staff cast, Recharge) with all
four art packs: generated kill, XP, Town services, exact cold resume and the
next receipt. An explicit server test restored each class's saved cohort into
only that class run. The 2026-10-19 class-bound Warrior Town profile still
passed its own pair with art rebuilt through the importers' `--archive` option.
The windowed default launch was not run.

### 2026-10-24 — First-run native setup

From an empty `.local/godot/native`, `Native.Setup` found the GOG archive through
the registry and built both Town profiles (Warrior byte-identical to the native
build) and four art packs in about three minutes; an unchanged second run reused
them in under a second and a tool-source change rebuilt them. Player art matched
the earlier extracted-tree import byte for byte; Town foliage differs only where
that tree carried Hellfire `nlevels` files. `test-godot-native-classes.ps1
-NativeTown` passed Journey/Resume headless on the built profile with all four
packs. The no-archive path is covered by unit tests only (this machine always
finds the GOG install); the windowed default launch was not run.

### 2026-10-24 — C# native-source export

Against a private `DIABDAT.MPQ` and the 2026-10-19 native-built profiles, the C#
export reproduced all 19 population metadata tables, the monster runtime table
and the inventory footprints byte for byte; recompiled Warrior and Sorcerer Town
profiles were byte-identical apart from runtime `sessions`. CI checks the 17
open-data tables against committed fixtures, plus synthetic SOL, CEL and CLX cases.

### 2026-10-24 — C# MPQ reader

`tools/Native.Archive` passed 28 unit cases (crypto constants, explode in both
modes and all dictionary sizes, zlib sectors, container edge cases and refusals)
and matched
native `mpqfs` on hashes for 80 curated names, all 12 synthetic-archive entries
and all 76 curated files present in a private `DIABDAT.MPQ`, byte for byte. CI
repeats the synthetic and real-archive comparison with `spawn.mpq`.

### 2026-10-22 — Archive-free native oracles in CI

`tools/run-native-oracle-parity.sh` regenerated all 14 archive-free corpora with
no retail archive opened and passed 5 Domain and 132 Diablo managed comparisons
(no skips) against `build/x64-Debug`. The Cathedral chest capture again emits its
36 cases. Retail-archive and retail-metadata comparisons remain local-only.

### 2026-10-20 — C2 Arrow flight and impact

Distinct internal C2 monster Arrow owners retain native 16.16 velocity/travel,
launch direction, distance, the 256-tick lifetime and signed collision hash.
Arrows travel beyond the requested endpoint; crossed cells resolve monster,
player, then blocker. Misses/protection and ineligible occupants pass through.
Final-tick collision precedes expiry; leaving the floor deletes the Arrow.
Impact reads current source facts while the source exists and sealed last facts
after corpse replacement. Pure capture does not advance owners or RNG. Pending
flight pauses off-floor and survives detached admission with stale-state refusal.

The MPQ-free `ThemeRoomGenerationTest.CaptureNativeCatacombsArrowFlightAndImpact`
uses `GODEVILUTION_CATACOMBS_ARROW_FLIGHT_ORACLE_DIRECTORY`. Two qualified 48-case
captures repeat byte-identically. They cover all 16 directions, ordered/reversed
bursts, endpoint/skipped-cell/edge travel, a prepared stationary 256-tick boundary,
player and monster interception, signed occupancy, blockers, source changes,
final-tick collision and lethal/nonlethal fractional monster HP. Launch direction
comes from native AddArrow's animation frame; the GraphicNone frame-group field
is recorded separately. Earlier frame-group direction captures are superseded.
The existing native target is used; a test-only kill-count export lets the fixture
verify and restore lethal state without changing production behavior.

The managed reader compares the actual movement/velocity/direction primitive for
18 natural traces plus the map edge. Sixteen prepared player-impact comparisons
invoke the production C2 leaf in native missile-list order and compare exact life,
mode, facing and shared RNG, including low-damage speech and block-before-hit
eligibility changes. This is prepared leaf evidence, separate from generated
owner/public-tick tests. Native synthetic monster loot and Crux mutation rows are
native postconditions; they are not managed loot/object parity comparisons.
Supplied-map Crux placement is outside the admitted quest-disabled C2 generator.

Generated-owner checks cover exact launch ownership, pure source projection,
stale/tampered refusal, both classes' detached-floor retention, public player
impact, source removal and paused flight. A prepared private collision projection
exercises public-tick edge deletion while preserving/restoring trusted geometry.
Five prepared monster-impact contracts use real C2 owners to check faction
filtering, sound draws, hard-hit action cancellation, Scavenger goal reset and
fractional lethal HP with the shared raw item-pool/loot transaction and exact XP.
Death assertions follow the imported duration, including immediate corpse
replacement when it is zero. These are production-leaf contracts, not complete
native monster-output equality or Golem/Hellfire corpse-consumption qualification.

All 48 unique Arrow checks pass: eight owner, thirteen state, five public-tick,
sixteen native player-impact, one native structure/movement and five monster-leaf
cases. The final full run passes 47; the fatal test then passes a focused rerun
after correcting its generation-versus-shared RNG assertion. All source outside
that test is hash-identical. The floor checkpoint keeps its generation seed;
shared combat RNG restores the loot transaction output and consumes one death-
sound draw. Seventy-two fresh integration/compatibility checks also pass: three
builder checks covering all 32 class inputs, thirteen floor admission, 23 ranged
and 33 targeted C1 AI cases. This is 120 unique managed passes with no qualified
skips. The checked x64 native and bounded managed builds pass; managed builds use
the exact committed geometry source to isolate unrelated preserved vision WIP.
The 21 existing compiler/analyzer warnings remain; no new warning is introduced.

Existing C1/profile/save contracts remain unchanged. Native release/door/actor
references and unaffected retained-floor evidence are reused within their scopes.
The internal Original single-player Warrior/Sorcerer scope does not activate a C2
profile. Complete missile families, live chest/wall effects, mixed-run lazy entry,
reciprocal travel, additive cold restore and ordinary headless C2 class journeys
remain required family gates; normal-profile adoption stays held.

### 2026-10-20 — C2 ranged release clocks and retained owners

Distinct C2 actions bind native slot/type, metadata/population fingerprints, the
complete trusted missile row, target identity/future endpoint and graphic clock.
Skeleton/Goat use normal attack graphics; Magma/Acid/Deathspit use Special graphics.
Effect metadata remains independent of graphic length. Normal attacks release on
every effect-frame tick; Special releases only at counter zero. Terminal graphic
frames complete before their remaining counters, then GroupUnity/eligible AI run
in the same update. Acid also consumes the native cast-sound selection draw before
its shared damage draw, including headless operation; Magma consumes damage only.

The MPQ-free `ThemeRoomGenerationTest.CaptureNativeCatacombsRangedReleases` uses
`GODEVILUTION_CATACOMBS_RANGED_ORACLE_DIRECTORY`. Its nine cases cover five natural
AI-selected modes, held normal-frame repeat, Special counter gating, petrification
and hard-hit interruption. Two qualified captures repeat byte-identically. The
managed native reader compares every selected action frame/counter, release and
completion, plus nonterminal construction RNG/damage. Terminal AI RNG is outside
that comparison; the fixture never advances missile flight.

All 99 unique selected managed cases pass without skips: 23 ranged model/owner/
native-reader cases, three builder checks (all 32 qualified inputs), thirteen floor
admission checks, three door-command checks, eighteen actor-phase checks, 33 C1
ranged compatibility checks and six retained Cathedral floor/class continuations.
The final bounded build passes with 21 existing warnings. Earlier admission,
door/phase and C1 results are reused after source/behavior comparison; final ranged
and linked-owner builder runs cover the corrections. The candidate replaces only
unrelated world-vision WIP with its HEAD source. Earlier fixture/compiler refusals
and the native Acid RNG mismatch were corrected and rerun; none remains open.

Actual generated-owner checks cover both classes' off-floor/petrified pause and
resume, processor death/hit-recovery cancellation, offscreen completion without
AI rerolls, current future-position aim and exact Special payload. The Sorcerer
L5 slot-77 barrel case refuses an Emerging archer, advances its native emergence
to Active, then starts/captures the ranged action under full owner validation.
Linked skeletons use their barrel/sarcophagus reservation APIs; the general
reservation list holds golems. Mapping coverage is checked before activation.
Detached publication retains existing clocks and refuses stale live/detached
clocks, changed missile rows, unknown spells, duplicate actions and actor clones.

This qualifies internal release clocks and owned retention. Native Arrow flight
still needs fixed-point traversal, the 256-tick lifetime, impact-time PlayerMHit
and source-stat retention after death. Complete missile payload/flight parity,
live chest/wall effects, mixed-run lazy entry, reciprocal travel, additive cold
restore and ordinary headless C2 class journeys remain required family gates.
Existing profiles/cohort formats remain unchanged; normal adoption stays held.

### 2026-10-20 — C2 initial owners and detached floor admission

Distinct class-bound C2 owners bind complete prepared pools, raw object variants,
source/door identities, dormant reservations and per-floor Gargoyle phases. All 32
qualified Warrior/Sorcerer input cases build and admit without normalizing native
state. Four attribute elixirs use an explicit C2 semantic bridge; the existing
Cathedral semantic table and default binding path remain unchanged.

All 63 selected managed cases pass without skips: three builder/semantic checks
(including the 32-case matrix), three live door/command checks, ten detached
admission checks, 41 portable item/phase/door checks and six retained C1 floor/class
continuations. The bounded final build passes with 21 existing warnings. The
portable report is reused from the preceding build because its tested item,
phase and door sources remain unchanged; the final C2 bridge and C1 wrapper run
through the later builder/admission/continuation checks. The candidate excludes
the frozen ranged package and unrelated world-vision WIP. Native references are
reused; this batch changes no native source and requires no new capture.

Admission checks cover mixed C1/C2 owners, a second C2 floor, earned hero resources,
exact prior unique history, carried item identities and stale participant/object/
actor refusal before publication. Door checks cover raw entity binding, actual
world commands, frame/piece/special changes, living/moving/death/corpse/item
occupancy, inactive-floor status retention and tampered state refusal. Armed door
links retain their raw flag and refuse both typed and generic operation.

This qualifies initial ownership and detached publication. Live C2 chest/wall
missiles, ranged controllers, mixed-run lazy entry, family activation, reciprocal
travel, additive persistence and headless class journeys remain open. Existing
save formats continue refusing C2 state; normal profile adoption remains held.

### 2026-10-20 — Catacombs item families and prepared chest operations

An explicit internal per-floor family/depth map admits C2 item pools while public
Cathedral constructors and DTO shape checks retain depths 1–4. Mixed-floor checks
cover complete pool tails, global unique history, exact context coverage, detached
restore, contextual death/chest/barrel/sarcophagus transactions and stale refusal.
Public C1 generation entry points retain their guards; only explicit internal C2
paths receive depths 5–8. No existing cohort/profile format admits C2 state.

All 114 unique selected managed cases pass without skips. The scope includes
49 C2 object-policy
checks, four depth comparisons covering 30 actual native chest operations, three
retained Cathedral operation corpora and six retained-floor/class restore checks.
The checked x64 MSVC capture and bounded managed builds/tests exit cleanly; the
managed build retains 21 existing warnings. Source and native fixture review pass.

The MPQ-free 30-case corpus covers all 24 depth/type pairs, three disarmed TCHEST
identities, zero seed/count, full pool and failed placement; every row repeats the
native operation to prove no second mutation. One ordinary chest retains its linked
wall-trap flag. Comparison includes every item slot, pool order, references, unique
history, RNG and raw object mutation. Intrinsic Arrow/FireArrow plans match native
source/target/direction arguments, target kind, owner and damage. Native graphic
direction is captured separately; retained missile flight/impact is not qualified.

This is prepared-operation and item-runtime evidence. Live C2 chest/trap ownership,
per-floor admission, ranged controllers, travel, additive persistence and headless
class journeys remain required before playable family qualification. Decorative
classification does not qualify dynamic object lighting or animation.

### 2026-10-20 — Shared native population bindings

The Cathedral policy now delegates immutable pool, footprint, identity and object
lifecycle validation to one stable internal binding core. Independent source review
confirms unchanged generation fingerprint payloads and lifecycle bodies. Twenty-five
focused integration cases pass: sparse slot refusal, L1 object/actor/door retention,
Gold, linked and ordinary sarcophagi/barrels, traps, Town purchases, two/four-floor
retention, later-floor object mutations and Warrior/Sorcerer cold continuation.
The bounded managed build passes with 21 existing warnings. Two fixture setup
refusals were rerun successfully after supplying the retained sarcophagus corpus;
no selected case remains skipped or failed. Existing gameplay WIP is unchanged.

This is a compatibility refactor. C2 item/door ownership, family profile activation,
travel and additive cold persistence remain open.

### 2026-10-20 — Catacombs actor admission and L2 door operations

Seventy-six focused cases pass: fourteen native prepared class/Fat/Gargoyle
traces, two native pack-order comparisons, 32 native L2 door operation cases and
28 portable boundary regressions. All 32 fresh/ready native cases also pass
complete ordered actor admission, including explicit Golem/pre-spawn reservations,
Gargoyle phases and melee/ranged skeleton SpecialStand records. Forty-one Cathedral
adapter/group cases, 36 existing Fat/Gargoyle cases and 175 cohort codec cases pass
without skips. Checked headless x64 MSVC and bounded managed builds/tests exit
with confirmed cleanup; unrelated vision WIP remains isolated in verification.

C2 admission is separate from existing public Cathedral policies. It preserves
raw initialization, stable entity/floor bindings and effective unique AI; exact
AI3 skeleton emergence is admitted only with trusted source frame/rate metadata.
Gargoyle statues retain an independent frozen/playing/terminal cursor. Native
per-follower wake observes current leader mode in active order; converse GroupUnity
wake runs after mode completion. The prepared native pack trace checks both orders
through actual production ticks. Hard-hit/death interruption and detached cursor/
corpse validation have focused regressions; these are not cohort12 cold proofs.

All four native Fat types52–55 use their Special graphic/rate and native roll
band. The first production AI admission, RNG and animation step match for both
prepared class scalars. Their canonical special action frame is zero, so these
sequences cause no damage; constructed nonzero-frame tests cover cursor mechanics
only. Ordinary attack damage is outside this new native trace. Unique Bat overrides
retain ordinary regeneration and do not inherit base Gargoyle healing/attack/move
tuning. Existing C1/authored special admission remains unchanged.

Actual native AddObject/SyncOpObject/ProcessObjects/SyncObjectAnim/DeltaSyncOpObject
calls cover L5–L8, both hands and corpse/player/monster/item occupancy, thirteen
states each. Managed comparisons preserve all25 nearby piece/special/transparency/
SOL cells, animation/selection/passability and RNG. Static object setup uses delay
1000 despite table delays1/2. Repeated delta-open advances frames; ordinary sync
normalizes blocked to open without advancing frames. Opening retains an independent
same-cell static blocker. SOL and occupancy are controlled seam inputs; deriving
live occupancy and owning complete generated-floor geometry remain open.

Independent review closed missing follower dispatch/order, terminal frame timing,
effective unique AI, zero-action Fat admission, ranged-skeleton initial admission,
static door delay and overlapping collision ownership findings. Existing cohort
formats1–11 reject nondefault C2 state and explicitly written new default fields;
legacy bytes retain their frozen compatibility checks. No C2 save format is enabled.
Original tracked/untracked WIP is preserved.
Per-floor phase/door owners, TCHEST operations, ranged controllers, additive profile/
persistence, travel and full headless family acceptance remain open.

### 2026-10-20 — complete Catacombs fresh population and ready state

All 32 explicit prepared-class native comparisons pass through encounters,
InitItems, CreateThemeRooms and the pre-join level-ready seam. Sixteen focused
contracts pass. Cathedral compatibility has 183 passes and six explicit external-
fixture cases intentionally not run, with no failures. Checked headless x64 MSVC
and bounded managed builds/tests exit with confirmed cleanup; the managed build
retains 21 existing analyzer warnings and isolates unrelated vision WIP.

Distinct C2 full/fresh/ready contracts use shared internal phases and family
contexts. The factory derives exact depth-specific stair cardinality, 5×5 trigger
reservations, cleared monster pools, player animation/light/vision and independent
population reseeding. Retained unique history starts with the prepared flag7 and
uses actual earlier managed floors' outputs; captured worlds remain comparison-
only. Complete post-item/theme/ready worlds compare all pools and eleven tile
channels, scratch/flags/RNG, lighting allocators, corpse/bestiary state, player
coordinates, vision and native L2 automap exploration. Existing public Cathedral
APIs, positional records, metadata identities and save/profile formats are unchanged.

A separate MPQ-free native controlled fixture and 44 managed comparisons cover
all 16 admitted theme types at L5/L8, repeated armor/weapon racks, exhausted object
pools and saturated item pools. Usable rack IDs77/92 consume their native seed and
availability state; decorative IDs78/93 retain generic initialization. Treasure
preserves the native unrelated previous-last-item Gold halving, minimum1 clamp
and non-Gold preservation. Native gold lanes bind IDI_GOLD explicitly and verify
99→1 plus unchanged identity/charges/buff. These are controlled theme seams, not
additional generated-map selection or preceding-floor campaign qualification.

Independent review found and closed the missing rack initializer, controlled
Gold identity and distinct ready-facade issues before approval. Shared automap
projection preserves native rounding/neighbor correction and C1 identity while
C2 refuses hot-tail IDs above160 before writes. Original tracked/untracked WIP is
unchanged. Generated actor mode/special/ranged behavior, L2 object operations,
profile activation, travel and cold restore remain open; no playable Catacombs
family or full rendered parity is claimed.

### 2026-10-20 — Catacombs metadata and initial population

Fifty-five focused managed cases and all 32 explicit native initial-phase
comparisons pass without skips. The source-qualified metadata also compiles
through the actual offline CLI into a standalone 20-table pack. Cathedral
compatibility has 124 passes; its unchanged symbolic-link privilege test is
unavailable in the sandbox. A workspace junction probe is likewise denied before
creation. No link-refusal runtime qualification is added from those attempts.

The distinct metadata validates 160 TIL rows, 1379 raw/named SOL rows including
opaque 0x40 and the 559-byte source prefix/zero tail, source-derived depth rules,
canonical global catalogs and the separate L8 story column. TIL, SOL and L2 AMP
hashes must match reconstructed bytes. The complete text-table hash is declared
provenance. All three actual native L8 storybook branches pass the MPQ-free
regression, including IDs 250/253/256, frames/vars and unchanged RNG. L2 automap
checks source row 41→effective ID 42, clears its flags and preserves the bounded
cold-tail contract; generated family IDs cannot reach stale native tail slots.

Two version-2 native captures pass all 32 cases and repeat byte-identically
across 35 artifacts. They add exact post-InitObjects, post-InitMonsters and
post-InitItems worlds. A separate version-1 capture retains all 35 original
artifact bytes, and stripping the staged additions reproduces every original
case. The managed comparison derives geometry, Freeupstairs trigger reservations,
cleared monster slots and prepared hero inputs independently. It compares full
127-slot object pools, all 200 monster slots/IDs, all eleven tile channels,
bestiary order/animations, ordered themes, flags/scratch, physical torch lighting
and RNG through initial objects. Native before/after item/history/allocator checks
are preservation checks, not managed later-phase parity.

Independent review passes after correcting source-hash validation and fixture
reader/build issues. Checked x64 MSVC and bounded managed builds/captures exit
cleanly; managed builds isolate the unrelated preserved vision WIP. Current
compiler/analyzer warnings remain. Complete managed encounters, items, theme
creation and level-ready parity are pending, followed by generated actor behavior,
profile activation, travel and cold restore. No playable Catacombs family or
preceding-floor campaign qualification is claimed.

### 2026-10-20 — native Catacombs generation and population reference

The MPQ-free Catacombs generator/materializer passes 75 focused managed cases
without skips: 66 full native entry comparisons, four existing ordinary DUN
coarse/transparency goldens and five validation/ownership/materializer cases.
Each comparison checks coarse/replacement/protected, fine/special/transparency,
theme order, bounds, triggers, view, retained attempt seeds and final RNG. The
66 comparisons include retained-zero cases; nine unsupported-entry view sentinel
cases are native-only.
Both 75-case native captures repeat byte-identically across all 78 artifacts.
The new generation guard and shared Bestiary count/entry guard each pass their
MPQ-free same-process restoration regression.

The new native population fixture passes twice; all 35 artifacts are byte-
identical across 32 cases. The matrix covers Warrior L5–L8 Main/Previous at two
seeds, Sorcerer Main, both L5 Town-warp entries, two nonempty retained unique-
history chains and two labeled L8 Rhino/Magma eligibility cases. Actual selected
actors include Fat, Rhino, Gargoyle, Magma and Acid, alongside earlier families;
Storm is outside ordinary quest-disabled Catacombs eligibility. Complete object,
monster and item pools, allocator tails, eleven signed tile channels, light/vision,
raw SOL, L2 TIL/AMP semantics, theme scratch and RNG boundaries are retained.
Independent validation checks prepared hero inputs, history chaining and pool
structure; generated population remains native comparison output only.

Canonical native hero creation uses clock-derived starter-item identity seeds.
The fixture assigns a versioned class/storage/slot seed only to nonempty hero
items before generation, asserts no RNG consumption and exports the full prepared
hero input. Native InitPlayer runs unchanged and preserves these item states.
Birth-clock seed parity and preceding-floor gameplay are not qualified. Native
builds resolve cl/rc/mt in the x64 developer environment and retain the child-only
/Z7 workaround. Focused builds and all owned captures exit with confirmed cleanup.
Independent source review passes. Licensed references remain private under
`.local/native-catacombs-20261020`; existing gameplay WIP remains excluded.

This prerequisite adds runtime seeded geometry and native characterization.
Complete managed population, generated actor cursor/special/ranged behavior,
L2 object operation, semantic profile activation, travel and cold restore remain
open within the active playable Catacombs batch. No server MPQ dependency or
Cathedral/profile/save contract changes are introduced.

### 2026-10-20 — original Cathedral object art

Thirteen focused importer/catalog/current-frame/placement cases, three explicit
object reference comparisons, three affected resident reference cases, two
existing object-layer compatibility cases, one actual PowerShell validator
mutation case, one native fixture and eight real Godot preflights pass without
skips. The MSVC x64 environment resolves cl/rc/mt; the
existing child-only `/Z7` workaround remains unchanged. Isolated client and managed
builds pass with existing package-audit/nullability warnings.

The original eight CEL sheets contain 48 unique frames, shared across ten native
IDs (54 ID/frame combinations). Every native indexed/opacity pixel and published
RGBA atlas/padding pixel matches; palette zero remains opaque. Loaded native table
bindings/widths and all 208 production unlit `DrawObject` owner/NorthEast offset
probes match, including 108 complete source-frame probes. Actual door/chest
operations and prepared sarcophagus/barrel/trap probes retain their documented
scope; they do not qualify `ProcessObjects` scheduling or lighting.

Both class content bindings pass real texture loading. Missing, corrupt and
undecodable final atlases refuse after seven loads with zero textures accessible.
Wrong content, level and disabled-pack cases refuse, and healthy L1/Town/L1
rebinding hides/restores all eight textures. Review findings for incomplete sheets,
native door-neighbor restoration, ID/source binding and evidence cross-fields
were resolved; the synthetic fixture expectations were corrected without relaxing
production validation.

The ordinary headless Warrior pair uses native player/scene/resident/object art
with the existing format-5 profile. It passes generated L1 combat, Repair, Town
services/roaming and fresh-host continuity. Six object samples cover native IDs
5, 48 and 57; chest 151003204 opens frame 4→6 with receipt 16 at tick1467,
with actual draws at ticks1458/1467. All 58 supported L1 object protobufs and L1
collision geometry match before cold input; exact next receipt is 40→41. The
unchanged full-world/player/RNG/cursor checks pass, both timing reports record
AcceptancePassed with zero dropped records, and owned host/client processes exit.

Operational evidence is `.local/native-objects-20261020`; the class session is
`.local/native-town-20261019/profiles/warrior/sessions/native-class-warrior-368bedc18af748b595be6afe5c4ed553`.
Gameplay WIP remains separate. This run proves an untrapped chest transition and
incidental art plus retained inactive L1 state. Live door close/refusal,
sarcophagus/barrel cadence, linked trap consumption and L1 redraw after cold
restore remain open, as do later-level TCHEST admission, native scene phases,
lighting/palette/transparency, missiles and matched rendered parity. The prior
Town authority-lock lateness remains unresolved; normal-profile adoption is held.

### 2026-10-20 — original Town resident art

Twenty focused managed resident cases, 160 snapshot/protocol cases, one detached
resident cold-restore case, one acceptance-wrapper mutation case, 26 timing-writer
cases, two native fixtures and six real Godot texture preflights pass without skips
(216 checks). The three
explicit native-reference comparisons cover every indexed/opacity pixel of all
248 human/cow frames, every published RGBA/padding pixel, and all 11 prepared
frame/counter/order cursors through 852 actual `ProcessTowners` updates.
The explicit oversized-family import test proves refusal leaves no published or
staging output. The preflights cover healthy, missing/corrupt atlas, content,
Town fingerprint and wrong-level bindings. Legacy-known wire bytes and unknown
field preservation pass; resident capture/restore consumes no gameplay RNG.

The optional catalog binds each format-5 class content identity to its matching
semantic Town catalog fingerprint. Native drawing uses eight human lists and one shared
eight-direction cow sheet, unlit bottom anchors and one sprite per cow instance.
A bounded relative cosmetic clock freezes offline and resets on Town/connection
entry, identity changes or rewind. No simulation cursor or checkpoint version is
added. Existing player/scene/geometry and codec evidence is reused.

Both isolated SDK4.7.1/Godot4.7.2 headless Warrior/Sorcerer Journey/Resume pairs
pass generated L1 combat, Repair/Recharge, Smith/Pepin controls and all 11 resident
anchors with at least two distinct actual native frames each. Journeys record
173 and 171 resident samples; every sampled anchor is inside the viewport.
Fresh hosts preserve the exact player/items/world/RNG/hello/cursor baseline and
complete Town checkpoint, then accept the first movement at sequence 37→38 in
both cases. Each Resume records six actual native resident draws. The bounded
readiness gate observes a post-draw-start calibrated probe reply and two subsequent
received/consumed snapshots without sending input; exact baseline and receipt
checks remain unchanged. Both timing captures have no drops.

The initial clipped-anchor pair and rejected `TooLate` attempts remain diagnostics.
A per-cell cow-roaming trial waited about 640 ms for the authority lock, becoming
late before admission. The final harness uses ordinary visible destination-walk
waypoints, with exact receipt/arrival and bounded route/leg checks. This reduces
the artificial per-cell command/checkpoint workload; it does not repair or qualify
host scheduling/load latency. `TooLate` remains fatal and failed checkpoints were
not retried or rewritten.

Private evidence is under `.local/native-towners-20261019`; final sessions are
`native-class-warrior-90b2f4168330434596dbbdf3ac24754d` and
`native-class-sorcerer-a567a01abc7f4df7863351f4b4dd489f` beneath each class's
`.local/native-town-20261019/profiles/<class>/sessions` directory.

Builds retain existing warnings. The checked native environment needed the
already documented child `_CL_=/Z7` override after C1902; CMake defaults remain
unchanged. Source qualification excludes unrelated vision/preview/ACK/L3 WIP.
Native NPC initialization RNG, persisted/cold animation phase, quest-dependent
residents, native scene phases/lighting/palette/transparency and matched rendered
qualification remain open. Normal cohort/profile adoption stays held.

### 2026-10-19 — explicit native Town integration

Sixteen focused catalog/construction/compiler cases, four explicit compiled-
profile/native/codec/restore cases and 181 codec/launcher cases pass without skips.
The compiled original-SP Town matches the retained native capture in every fine,
special, SOL, transparency, coarse/protected and final-RNG value. Changed Hive/
Grave/fountain history survives detached restore plus fresh Cathedral floor
admission. Pending native Town destination walks retain exact path/action state
through codec/cold restore and settle identically. Forged state refuses without
changing the live cohort. An independently
qualified 5,803,388-byte v10 payload remains byte-identical, with older schemas
rejecting the new Town field. All 83 retained class files per new profile and
909 player/10 scene PNGs remain byte-identical after identity rebinding.

Both isolated SDK4.7.1/Godot4.7.2 headless Warrior and Sorcerer Journey/Resume pairs
pass generated L1 combat, Repair/Recharge, ordinary native Town travel, solid-Smith
adjacent service approach, Smith/Pepin controls and actual Town/Cathedral draws.
Each Journey records 66 Town draw samples, including native specials; Cathedral
samples number 17 and 7 respectively. Fresh hosts preserve exact player/world/
RNG/cursor baselines, the entire persisted Town object and its wire geometry,
then accept sequences 20→21 and 13→14. Both Resume legs draw native Town.
The host/client builds retain existing warnings. The first duplicate-pack import
exceeded the existing 60-second limit and was discarded; selected-pack staging
passed with that limit unchanged.

Qualification excludes unrelated gameplay WIP and uses the reviewed launcher/
contract sources. Native geometry/pixel oracles are reused; no C++ changes or
native rebuild were needed. This admits only explicit Original Diablo single-
player Normal, quest-disabled Town profiles. NPC art/initialization, full vendor
stock, native draw phases/lighting/palette cycling/wall transparency, matched
rendered play and full campaigns remain open. Normal cohort adoption remains held.

### 2026-10-19 — native scene drawing and input

All eight scene-catalog/placement cases and thirteen viewport cases pass without
skips. They cover identity/atlas/slot/layer refusal, native diagonal traversal,
Town's delayed special lookup, Cathedral special anchors, inclusive raster bounds,
edge culling, fractional positions, inverse mapping, camera clamps and candidate
camera visibility. The isolated SDK4.7.1 client builds with six existing warnings
and no errors. Actual headless Godot missing/hash-mismatch atlas probes both exit
zero after refusing family activation with a stable diagnostic and matched
catalog identity. These probes exercise asset preflight, not `_Draw`.

Both final Warrior/Sorcerer Journey/Resume pairs pass with the qualified native
player/scene packs. Journeys record 19/15 distinct active Cathedral draw samples,
actual floor/content/actor/texture calls, loaded atlas paths, zero missing assets
and pointer round trips. The existing generated kill/XP, Repair/Recharge,
player/world/RNG/cursor equality before resumed input, exact next receipt,
profile/hash and fresh-process lifecycle checks remain required. Town restores
use the explicit generic fallback because these profiles have no native Town
layers; this does not prove native Town scene restoration.

The first Sorcerer scene run exposed an offscreen ranged target in the harness.
The reviewed fix approaches a camera-visible target without changing gameplay
rules or the guarded click; the final full Sorcerer pair passes. Unchanged Warrior
melee/render behavior reuses its passing pair. Earlier interrupted/failed runs
are not acceptance evidence. Actor/wall phase order remains approximate; native
lighting, palette cycling, wall transparency, full Town profile integration and
matched rendered parity remain open.

Evidence: `.local/native-scene-20261019/runtime-verified.log`,
`target-verified.log`, `candidate-target-build.log`, `probe-*.stdout.log`,
`preflight-processes.json`, `warrior-scene-final-app.log` and
`sorcerer-scene-target-app.log`. Final class sessions end in
`warrior-a83a50dfd24947febc2550443fb8d117` and
`sorcerer-49515ba77acb4475ae8200c22dcc5e14` beneath the retained class profiles.

### 2026-10-19 — optional native scene art import

The offline scene importer builds without warnings. All 15 focused importer
cases pass without skips, including both explicit original-data comparisons.
Every Town/Cathedral source slot, remapped word, effective first-use frame type,
SOL role and TIL binding matches the native export. All 1,711 d-pieces, 24,658
MIN slots, 4,666 referenced frames and 26 special sprites match native unlit
indices/opacity and the selected static-palette PNG pixels, including all atlas
padding. Ten atlases and ten exact content/level bindings are checked. A native
foliage transition regression preserves the production pointer-copy behavior,
including opaque literal zero after encoding.

Publication validates bounded source/group/frame dimensions, all source/PNG
hashes and atomic new-directory output. Malformed, truncated and oversized
sources reject without partial output. Inputs and generated packs remain private;
the server and existing profiles have no new asset dependency. Independent
review has no remaining importer findings. Client placement/input, Town profile
integration, lighting/cycling/transparency blending and rendered parity remain
open; these pixel comparisons do not establish scene composition.

Evidence: `.local/native-scene-20261019/scene-build.log`, `scene-import-v2.log`
and `scene-verified-v2.log`; use the `original-reference-v2` capture and private
`assets/native-scenes/v2` pack (`native-scene-d0614a50c80dabf656c62c98`). All
importer cases in that combined run passed. Do not reuse the earlier pack or
failed captures as acceptance evidence.

### 2026-10-19 — native Town geometry prerequisite

The checked MSVC x64 `native_scene_art_test` passes 2/2 without skips. Its actual
native warp predicate covers 8,960 mode/bit/level/quest contexts. An isolated
private export runs production `CreateDungeon`/`CreateTown` over 191 cases:
160 gate/water/Hellfire combinations at two seeds, all eight entry kinds with
fresh/dirty channels, remaining warp entries, retained mutations and all four
water states. Every fine piece, special, SOL flag, transparency byte, coarse
mega/protected cell, bound, view and final RNG matches the managed builder.
All 22 focused xUnit cases pass without skips, including the explicit oracle,
exact fine-grid boundary, malformed inputs and detached state.

Native inputs are original base DIABDAT assets plus the bundled Town automap.
SOL loads into an explicitly zeroed 1,379-entry table; Town's partial sector4
DUN tail is ignored only by the bounded Town channel reader. General DUN/SOL
validation is unchanged. The fixture restores generator, lookup and blitter
state; canonical player tables remain loaded under the native table-test
convention. Original sources and captures stay private.

The same export captures every original Town/Cathedral MIN slot and full-piece
floor/content pass through production conversion/blitters, plus special CEL
sprites. Managed scene pixels and client binding are subsequent gates. Existing
profiles still have empty Town layers; profile/persistence integration, Hellfire
art, shared isometric client input and rendered parity remain open. Independent
review has no remaining findings for this prerequisite.

Evidence: `.local/native-scene-20261019/original-reference-v2`,
`native-capture-v2.log`, `native-capture-v2.xml` and `town-verified.log` under that
batch's `.local` root. Earlier failed captures are not acceptance evidence.

### 2026-10-19 — optional native player art

The checked MSVC native fixture passes 3/3, including opaque index zero and a
cross-row opaque-run regression. All 765 original base-class CL2 files (255 per
class; 78,016 directional frames) match native converted/blitted indices and
opacity. All 909 published Town/Cathedral atlas clips (96,672 cells) match native
pixels through the selected static palettes, including every padding pixel.
Both explicit comparisons pass without skips. Seven extra-source-frame cases
retain native animation-cycle metadata; 44 clips retain a wider native footprint.

The importer, existing protocol-test project and isolated SDK4.7.1 client build.
All 144 focused importer/catalog/selection/generic-pack cases pass without skips.
Synthetic atomic-publication checks use workspace-local TEMP because the sandbox
refuses directory rename in its default package temp directory. Original data and
generated art remain private. Both final native-pack Warrior/Sorcerer Journey/
Resume pairs pass with actual identity-bound Town/Cathedral standing, walking,
attack or lightning/fire clips, frame advance and unscaled bottom anchoring.
Repair/Recharge, exact pre-input cold state and next receipt/fresh host checks
also pass. Rendered scenes, complete native animation cursors and lighting parity
remain open. Independent review has no remaining findings.

Evidence: `.local/native-presentation-20261019/original-reference-footprint`,
`native-managed-pixel-comparison-final.log` and `focused-tests-final.log` under
that batch's `.local` root. Qualified sessions under the class profile roots:
Warrior `native-class-warrior-2e7ec8d2c70c40bd91768bf5dc3ff6ae`;
Sorcerer `native-class-sorcerer-c26b11b825a24677b82e148cda15c7f7`.
The isolated candidate excludes the preserved visibility/preview experiments;
headless draw evidence explicitly retains `RenderedParity=false`.

### 2026-10-19 — native class admission

Both canonical native class captures repeat byte-for-byte. Their two managed
full-world/RNG comparisons pass; the compatible Rogue fixture also passes.
The checked MSVC target, module/server projects and staged Godot client build.
All 43 focused C# cases pass: parser/factory/CLI, class-bound floor/restore,
route/settlement and launcher/evidence checks. Both staged positional contracts
pass. Legacy Rogue compilation matches all 82 retained profile files exactly.

The staged candidate's headless Warrior and Sorcerer Journey/Resume pairs pass
with Godot 4.7.2, excluding the preserved vision/preview experiments. They prove
generated kills/XP, natural buckler wear/Repair or staff charge/learned mana use
and Recharge, then exact pre-input player/items/grid/resources/world/RNG/cursor
restore, the next accepted receipt, distinct fresh hosts and terminal owned exits.
Independent review has no remaining findings. Full campaigns/rendering stay open.

Evidence: native `D:\Programming\Godevilution-evidence-native-classes-a0942ed598104a3fa7b39aaf373f743e`;
class profiles `.local/native-classes-20261019/{warrior,sorcerer}`;
Warrior session `native-class-warrior-0aeffeac50e54c4887ceafd519c31acf`;
Sorcerer session `native-class-sorcerer-2da1fdc7f0de433f8bc62dc9517dc986`.
Earlier working-tree bot diagnostics are not acceptance of the staged candidate.

### 2026-10-19 — session-flow consolidation

The server test project, protocol-test project and isolated Godot client build.
All 56 focused lifecycle/setup/boundary/model/launcher cases pass; the final
16-case setup run includes empty launcher-cleared hints, malformed metadata,
local/remote endpoint selection and resume bypass. Independent review has no
remaining static findings.

The actual headless `-PersistenceMode cohort -SessionMenu` Create/Resume pair
passes with Godot 4.7.2: ordinary controls, pending/bookmark refusal, profile-aware
setup, confirmed-token cancellation, joined scene exit, repeated current-model
event clearing, same-host rejoin and exact next-command fresh-host continuity.
Owned engine/client/host exits and typed parent evidence checks pass. The sandbox
blocked loopback sockets before identity; the approved unsandboxed run supplies
application evidence. The real form also exposed and corrected empty-hint refusal.

This is scoped session-flow acceptance in the existing working tree, not rendered
usability, a full campaign or normal cohort adoption. See the
[menu procedure](ai/godot-build.md#session-menu) and
[actual-control fixture](../godot-client/Devilution.Client/Acceptance/SessionAcceptance.Menu.cs).

### 2026-10-18 — repository directory rename

The Godot solution and protocol-test project build under `godot-client/` with
SDK 4.7.1 unchanged. Native authoritative `devilutionx`, `content_manifest_test`
and `cathedral_population_test` rebuild under `legacy-native/`; MSVC requires
the documented child-only `/Z7` workaround for the existing C1902 PDB error.
Client boundary tests pass 3/3, content-manifest tests 4/4 and the changed
repository-output path guard 1/1. Focused launcher/assembly checks pass 36/39;
the three existing positional-parameter/ProfileKind contract mismatches are
unchanged baseline/WIP drift, confirmed by independent comparison.

All 257 local Markdown links, 56 project references, 36 PowerShell parses and
three Python parses pass. Independent index comparison excludes gameplay WIP;
relocated WIP content is preserved. These are rename checks, not new gameplay
acceptance.

### 2026-10-18 — held entity attacks (`3af2a51cc`)

Negotiated native-depth clients can repeat ordinary entity attacks through the
Godot input path, with one outstanding action and server-ready pacing. The 15
focused lifecycle cases and clean committed-source client build pass. Headless
R12 produced three accepted held-attack pairs and then died on L3: no L3 kill,
living checkpoint, cold resume, or four-floor pass is established. See the
[native-depth acceptance wrapper](../tools/test-godot-native-depth-progression.ps1) and
[current delivery record](migration-status.md#current-delivery-position-and-verification-limits).

### 2026-10-18 — native-depth owners and resumable movement (`45c556a6c`)

The opt-in L1–L4 profile has lazy floor owners, versioned cohort state, and
native destination-walk continuation. Native timing/path checks, focused
managed compatibility cases, and a TCP cold-host mid-walk continuation pass.
These verify the backend and save boundary; the complete four-floor gameplay
journey remains unpassed. See [walk resume tests](../server/tests/Devilution.Server.Tests/NativeDepthWalkResumeTests.cs).

### 2026-10-18 — durable response and geometry costs (`8a1519984`, `365b3441f`, `132291d44`)

The opted-in host captures eligible command responses at the durable commit
boundary, reuses only exact in-flight duplicate snapshots, encodes checkpoint
payloads once, and reuses immutable geometry projections. Focused host/store,
cold-resume, fallback, and mutation cases pass. Passive-host measurements show
lower periodic publication cost after one-pass encoding; they are observational,
not a matched benchmark or a gameplay improvement claim. See
[cohort-store tests](../server/tests/Devilution.Server.Tests/AuthoritativeCohortStoreTests.cs)
and [clock-gated host tests](../server/tests/Devilution.Server.Tests/ClockGatedCohortSnapshotPollTests.cs).

### 2026-10-17 — clocked cohort fairness and client cadence (`0bc5cc5d1`, `909ab6d14`, `a766d0a41`)

Clock-only calibration is separate from full snapshots; command admission and
periodic work use fair authority turns; validated delivered snapshots inform
client polling cadence. Focused host/client regressions pass, including live
admission and retry boundaries. This does not guarantee every full-game command
will avoid rejection under combat load. See the relevant clock-gated host and
client protocol test classes: [host poll tests](../server/tests/Devilution.Server.Tests/ClockGatedCohortSnapshotPollTests.cs),
[clock-only client tests](../godot-client/Devilution.Client.Protocol.Tests/AuthoritativeClientClockOnlyProbeTests.cs),
and [client admission tests](../godot-client/Devilution.Client.Protocol.Tests/AuthoritativeClientSchedulingClockAdmissionTests.cs).

## Native Cathedral baselines

### 2026-10-16 — native Town/L1/L2 journey and cold resume (`17b114a54`)

Headless R24 earns and equips L1 gear, collects earned Gold, buys standard
healing potions, kills an L2 actor, saves in Town, and resumes through a fresh
host/client. The resumed player, RNG, cursor, and two-floor world match before
input; L1 gear and L1/L2 corpses remain on revisit, and the character returns
alive to Town. L2 produced no observed drop; no L2 loot is claimed. See the
[two-floor native route wrapper](../tools/test-godot-native-progression.ps1)
and [depth resume tests](../server/tests/Devilution.Server.Tests/NativeDepthWalkResumeTests.cs).

### 2026-10-14–15 — generated Cathedral object operations and retention

| Commit | Verified scope |
| --- | --- |
| `ef2935781` | Ordinary chest operation, loot/empty outcomes, repeat refusal, and fresh-host retention; native oracle and managed operation tests cover loading and live-animation branches. |
| `9ffa457a7` | Untrapped sarcophagus operation, loot/empty outcome, opened state, and cold continuation; the headless seed did not exercise linked-spawn emergence, which is covered by focused native/shared-owner tests. |
| `9ee01bd19` | Ordinary and explosive barrel interaction, collision/animation retention, and cold restore; the app run did not claim loot or blast-victim branches. |
| `6d756f268` | Actual Arrow-trap disarm interaction and door operation, one-shot firing/flight coverage, and retained cold state. |

Evidence is in the corresponding Cathedral operation/oracle test classes and
the [native-depth acceptance wrapper](../tools/test-godot-native-depth-progression.ps1).
These are scoped object families, not full native object parity.

## Authored and recovery verification

### 2026-10-13 — authored Cathedral loot, portal, and stash route (`ea5ecce98`, `778a5ae6b`)

The headless route buys and uses authored items, equips earned loot, opens its
server-owned portal, deposits/withdraws and re-equips stash items, and cold
resumes with the same authoritative state. A full-durability repair is refused
without changing the item or Gold. This is an authored progression slice, not
native generated population or campaign completion. See
[authored generated-depth guide](ai/godot-build.md#generated-cathedral-depths-playtest).

### 2026-10-07–12 — exported headless recovery and Performance (`265de3665`, `cff967af6`)

Committed-source exported Legacy runs verify graceful cold recovery and a
single-client Create/Resume workload, including the first admitted snapshot and
next command. They qualify those explicit exported workloads only; rendered
parity, distribution readiness, and the full platform/performance matrix remain
open. The explicit single-client PerformanceCreate/Resume pair at `c6c7f543b`
restores before input, admits the exact next move and exits both Release hosts
naturally. A separate exported one/four-client Performance lane has optimized
runtime-image and graceful Release-host shutdown coverage; it does not establish
cold restore of those Performance profiles, GPU/whole-frame costs or release
budgets. See [Godot build and export notes](ai/godot-build.md).

### 2026-10-07 — portal counter/ownership recovery (`afeada4ac`, `8383fc7b4`)

Focused TCP cases preserve tick-derived portal opening counters, canonical
command receipts, owner/guest use and owner-return closure across fresh hosts.
The two-client case rejoins in reverse order. Forced stops exercise restart;
these cases do not establish graceful shutdown, rendered controls or a full
native campaign. See [counter restart tests](../godot-client/Devilution.Client.Protocol.Tests/LiveAuthoritativeServerTests.TownPortalLifetimeRestart.cs)
and [cohort portal tests](../godot-client/Devilution.Client.Protocol.Tests/LiveAuthoritativeServerTests.CohortTownPortalRestart.cs).

### 2026-10-04 — two-client authored combat and cohort resume (`5e8389c03`)

A scoped two-client Godot/server journey exercises authored combat and loot,
then restores the cohort through a fresh host while preserving participant
identity and state. This verifies that scenario’s multiplayer boundary, not a
general multiplayer campaign or long-running soak. See the
[two-client recovery acceptance](../tools/test-godot-session.ps1).

### 2026-10-02 — complete-cohort recovery and Windows staging

`915a4f0b9` integrated complete simulation-cohort capture/restore;
`60f60c8a1` added Godot cohort recovery acceptance; `9da79c159` hardened
cohort initialization and Windows checkpoint staging. Focused tests cover
atomic publication, interrupted first publication, durable command receipts,
and fresh-process restoration. These results do not qualify every filesystem or power-loss scenario.
Relevant fixtures: [complete-cohort recovery](../server/tests/Devilution.Server.Tests/CompleteCohortRecoveryTests.cs)
and [publication failure coverage](../server/tests/Devilution.Server.Tests/CompleteCohortFailureTests.cs).

## Material open limits

- The four-floor native-depth gameplay gate is open. R12 verifies held input but
  ends in L3 death; it does not prove an L3 kill or living checkpoint. Do not
  combine backend/cold-walk tests with the passed R24 L1/L2 route into a claimed
  L1–L4 journey.
- Native seed-driven Catacombs/Caves/Hell and Hellfire Hive/Crypt generation and
  population are not established by the Cathedral generator or supplied-map
  loaders.
- Native initial Town stock/RNG parity, broad quest/set-level progression,
  remaining generated object families, and full multiplayer campaign behavior
  remain incomplete or unqualified.
- Full native/Godot rendered parity, normal-profile adoption, all-class campaign
  play, and release/platform qualification remain open. See the
  [completion plan](completion-plan.md) for acceptance gates.
