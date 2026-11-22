# Quest campaign plan (temporary planning file; delete when Q8 lands)


### What drives the native campaign

- **New game and quest selection.** `legacy-native/network/protocol/multi.cpp` derives dungeon seeds from the game seed and seeds Town separately. `legacy-native/game/quests/quests.cpp` initializes quest state, variables and journal flags. `InitialiseQuestPools` uses the **L15 dungeon seed**, including the historical special-seed draw. Full quests, randomized pools and standard multiplayer quest rules have distinct behavior.
- **Generation and population.** `legacy-native/game/levels/level_l1.cpp` through `level_l4.cpp` choose quest rooms, minisets and stair variants during generation. `DRLG_CheckQuests`, `InitMonsters`, `PlaceUniques`, `InitObjects` and `InitItems` consume those choices and origins. `ResyncQuests` restores map changes and quest-dependent placement on re-entry.
- **Progress and travel.** `legacy-native/game/towners/towners.cpp`, `objects/objects.cpp`, `items/items.cpp` and `monsters/monsters.cpp` drive conversations, turn-ins, rewards and encounters. `CheckQuests`, `levels/setmaps.cpp` and `levels/triggers.cpp` own standing entry, set-map loading, exact return tiles, portals and the L15 gate. `LazarusAi`, `DiabloDeath`, `PrepDoEnding` and `DoEnding` own the final encounter and ending sequence.

### What exists and what blocks launch

Paths below use `D` for `server/src/Devilution.Diablo` and `C` for `godot-client/Devilution.Client`. Native batch references are under `legacy-native/game`.

- **Quest state and dialogue exist.** `D/AuthoritativeQuestState.cs`, `AuthoritativeQuestTypeCatalog.cs` and `AuthoritativeQuestMetadataCatalogs.cs` load and select quests. `D/DiabloWorldCommandProcessor.Quests.cs` handles authored stages, turn-ins and rewards. `D/DiabloSimulationCohort.cs` retains quest state. `C/HudPresentation.NativePages.cs` and `godot-client/Devilution.Client.Protocol/NativeTownDialogue.cs` already present the journal and dialogue.
- **Map and roster foundations exist.** `D/AuthoritativeNativeDunFragment{,Object}Catalog.cs`, `AuthoritativeProcedural{Quest,Set}PieceOriginCatalog.cs` and `AuthoritativeSetLevel{Map,Object}Catalog.cs` cover fragments, origins and supplied maps. `server/content/base/set_level_maps.tsv` catalogues Leoric, Bone Chamber and Vile Betrayer. Poisoned Water has an identity but lacks a map row. `D/AuthoritativeNativeTown{Catalog,Roster}.cs` supplies the current Town.
- **Setup and initial admission block quests.** `tools/Cathedral.Playtest/CathedralDepthPlaytestCompiler.cs:247` strips quest and set-level content from the normal profile. `D/DiabloContentBootstrap.cs:257` requires the quest-disabled Town context, and `:614` rejects generated Cathedral quest fragments. Its authored pool selection at `:1188` runs after geometry preparation and uses the generic seed. The native campaign must select quests before generation.
- **Live floors need quest-aware ownership.** Family generators and item/object policies hard-code quest-disabled inputs. `D/DiabloWorldState.CathedralDoors.cs:151` guards map replacement. Authored fragment anchors cannot stand in for generated origins. Set floors need explicit parent depth, render family and return links through existing level admission and restore. Setup also excludes quest-only unique art in `tools/Native.MonsterArt/NativeMonsterArtProfiles.Selection.cs:25`.
- **The ending is partly wired.** Hell already has L16 quad geometry and fixed population. `D/AuthoritativeHellGenerator.cs` uses the quest-disabled L15 shortcut, `D/DiabloCombatCommandProcessor.PlayerDeath.cs` raises victory immediately, and `C/Main.NativeScreens.cs` has ending playback with the automatic Lazarus sequence still gated.

### Shared exit checks

Use the existing launcher, profile and depth journey. Q1 adds the proposed `-QuestStage` selector for seeded, headless runs through real controls. Stages prove the authoritative outcome and any required fresh-host retention. Existing saves keep their original mode, seeds and replay outcomes. Setup imports private assets from the player’s MPQ. The host uses the resulting profile files.

```powershell
.\run-godot-client.ps1 -SetupOnly
$p = (Get-Content .\.local\godot\native\current.json -Raw | ConvertFrom-Json).profileDirectory
function Check-Quest($Stage) {
    dotnet run --project .\server\tests\Devilution.Diablo.Tests -- `
        --filter-class "*.NativeCampaign${Stage}Tests" `
        --filter-not-method '*.PrivateArchiveSetPiecesRunThroughProductionOwners' '*.SetMapImportsAcceptStockArchiveGeometryAndPlacements' --fail-skips on
}
function Play-Quest($Stage, $SetLevel) {
    $map = if ($SetLevel) { @{ QuestSetLevel = $SetLevel } } else { @{} }
    .\tools\test-godot-native-depth-progression.ps1 -ProfileDirectory $p -QuestStage $Stage @map
}
```

Reuse the existing native generation, population and replay comparisons where affected. Register any added archive-free rows in `tools/run-native-oracle-parity.sh`. Run the existing `-TownSmoke` before milestones that change shared Town controls. Keep live runs at milestones and clean up their sessions on failure as well as success.

### Q1. New game and quest-enabled Town

- **Player-visible outcome** Start a quest-enabled New Game in the normal menu, hear the Wounded Townsman, see the Butcher journal entry and resume it on a fresh host.
- **Native source** `InitQuests`, `InitialiseQuestPools`, `UseMultiplayerQuests`, `CreateTown`, `InitTowners` and `TalkToDeadguy`.
- **Files and contracts owned** `C/Main.SessionMenus.cs`, existing local-host launch, `DiabloContentBootstrap*`, shared cohort/level context, Town catalog and renderer, `tools/Native.Setup`, profile compiler and common journey dispatch. Own campaign seed/mode, roster poses, initial water state and private quest asset import. Establish shared family inputs here.
- **Exit check** `Check-Quest Town`, `Play-Quest Town`. Compare pooled and full selection, including the historical special seed. Play the introduction, cold-resume the journal and verify a legacy save still opens.
- **Out of scope** Dungeon quest completion and set-level entry.
- **Size** 4–5 days, roughly 1,200–1,800 changed lines including tests.

### Q2. Cathedral quests on the main floors

- **Player-visible outcome** Fight the Butcher on L2, follow either native Ogden’s Sign branch and finish Gharbad’s gift-to-combat sequence on L4. Generate the selected Leoric or Poisoned Water entrance.
- **Native source** `level_l1.cpp`, `DRLG_CheckQuests`, `ResyncQuests`, `InitMonsters`, `GharbadAi`, Snotspill and Ogden dialogue.
- **Files and contracts owned** `D/AuthoritativeCathedral{Level1,Depth,FreshLevel}Generator.cs`, Cathedral population inputs and Cathedral quest partials for encounters, NPCs and map changes. Own L1–L4 generated quest origins.
- **Exit check** `Check-Quest Cathedral`, `Play-Quest Cathedral`. Exercise both sign hand-ins across seeded runs and prove a cold resume keeps the changed room and prevents a second reward.
- **Out of scope** Combat and return inside Leoric’s tomb or the water cave.
- **Size** 4–5 days, roughly 1,000–1,700 lines.

### Q3. Catacombs quests on the main floors

- **Player-visible outcome** Return the Magic Rock, reveal Halls of the Blind, complete Valor’s three Blood Stone placements and survive Zhar’s encounter. Generate the Chamber of Bone entrance.
- **Native source** `level_l2.cpp`, `DRLG_CheckQuests`, `InitItems`, `OperateBookLever`, `OperatePedestal`, `ZharAi` and `TalkToBlackSmith`.
- **Files and contracts owned** `D/AuthoritativeCatacombs{Generator,FreshLevelGenerator,NativePopulationPolicy}.cs` and Catacombs quest partials for item placement, books, pedestal and Zhar. Own L5–L8 generated quest origins.
- **Exit check** `Check-Quest Catacombs`, `Play-Quest Catacombs`. Save between pedestal uses and verify the remaining stones, room geometry and one-copy reward after resume. Cover Zhar’s missing-library rule in the focused check.
- **Out of scope** Chamber interior and Caves quest items.
- **Size** 4–5 days, roughly 1,000–1,600 lines.

### Q4. Leoric, Poisoned Water and Chamber of Bone

- **Player-visible outcome** Enter and return from all three set levels, defeat Leoric, purify the water and collect Pepin’s reward, and operate the Chamber’s levers and Guardian book.
- **Native source** `setmaps.cpp::LoadSetMap`, `CheckQuests`, `GetMapReturnLevel`, `GetMapReturnPosition`, set-map trigger initializers and linked object operations.
- **Files and contracts owned** `D/AuthoritativeSetLevel{Map,Object}Catalog.cs`, set-level admission and cohort partials, set-map rows, travel and explicit render-family projection. Use the shared floor owner for maps, linked objects and palette state. Establish the route and restore contract that Q7 reuses.
- **Exit check** `Check-Quest SetLevels`, `Play-Quest SetLevels Leoric`, `Play-Quest SetLevels Water` and `Play-Quest SetLevels Chamber`. Resume inside each supplied map and return to its exact parent tile. Prove purification and its reward survive another Town visit. Exercise standard multiplayer Leoric on L3.
- **Out of scope** Lazarus’s lair, unused Maze and arenas.
- **Size** 4–5 days, roughly 1,300–1,900 lines.

### Q5. Caves quests and Town turn-ins

- **Player-visible outcome** Retrieve the Anvil of Fury from its L10 island and trade it for Griswold’s Edge. Complete the L9 Black Mushroom chain through Adria, the brain drop, Pepin and the usable Spectral Elixir.
- **Native source** `level_l3.cpp::CreateL3Dungeon/PlaceAnvil`, `items.cpp::InitItems/SpawnLoot`, `ResyncQuests` and the Witch, Healer and Smith handlers.
- **Files and contracts owned** `D/AuthoritativeCavesGenerator*`, `AuthoritativeCavesPopulationGenerator.cs` and Caves quest partials for turn-ins, quest drops and item use. Use the shared drop hook for the first eligible brain drop, including kills off L9.
- **Exit check** `Check-Quest Caves`, `Play-Quest Caves`. Compare Anvil placement and RNG order. Cold-resume between Mushroom stages and prove exactly one brain, one elixir, one permanent bonus and one Anvil reward.
- **Out of scope** General vendor stock and Hell quest mechanics.
- **Size** 3–4 days, roughly 700–1,200 lines.

### Q6. Hell side quests

- **Player-visible outcome** Read the Warlord’s book, open his armory and defeat him on L13. Meet Lachdanan on L14, recover the Golden Elixir on L15 and return it for his reward.
- **Native source** `level_l4.cpp::CreateL4Dungeon`, `DrawWarLord`, `OperateBook`, `WarlordAi`, `LachdananAi` and `InitItems`.
- **Files and contracts owned** `D/AuthoritativeHellGenerator*`, `AuthoritativeHellPopulationGenerator.cs` and Hell side-quest partials for book, armory, actors and elixir.
- **Exit check** `Check-Quest Hell`, `Play-Quest Hell`. Exercise both pool choices and verify the opened armory, departed Lachdanan and reward after a cold resume.
- **Out of scope** Lazarus, the L15-to-L16 unlock and Diablo’s arena.
- **Size** 3–4 days, roughly 700–1,200 lines.

### Q7. Lazarus and the L15 gate

- **Player-visible outcome** Bring Lazarus’s staff to Cain, enter the red portal, see the movie and hear the greeting, fight Lazarus and his guards, return to L15 and unlock the pentagram.
- **Native source** `TalkToStoryteller`, `OperateLazStand`, `CheckQuests`, Vile Betrayer `LoadSetMap`, `LazarusAi`, `LazarusMinionAi`, `CheckQuestKill` and `InitL4Triggers`.
- **Files and contracts owned** Betrayer quest and encounter partials in `D`, existing Hell stair/portal admission and `C/Main.NativeScreens.cs`. Reuse Q4’s set-level implementation. Authority owns the encounter and map transitions. Standard multiplayer uses the L15 encounter. Movie playback follows native multiplayer suppression.
- **Exit check** `Check-Quest Betrayer`, `Play-Quest Betrayer`. Resume before the greeting and after the kill. Verify the peaceful phase, exact return portal and pentagram refusal before completion and admission afterward.
- **Out of scope** L16 seals and victory.
- **Size** 4–5 days, roughly 1,000–1,600 lines.

### Q8. Diablo, ending and normal-launch exit

- **Player-visible outcome** Start a new quest campaign through the normal launch, operate L16 seals, defeat Diablo, see the class ending and credits, and retain the earned Diablo kill level.
- **Native source** `LoadDiabQuads`, `AddDiabObjs`, `OperateLever`, Diablo’s `AiRangedAvoidance`, `DiabloDeath`, `MonsterDeath`, `PrepDoEnding` and `DoEnding`.
- **Files and contracts owned** `D/AuthoritativeHellPopulationLayout.cs`, quad object and Diablo combat partials, existing victory/cohort publication and `C/Main.NativeScreens.cs`. Own final menu enablement and difficulty progression for host-supported modes.
- **Exit check** `Check-Quest Diablo`, `Play-Quest Diablo`. Drive Town to victory from a new hero, resume inside L16 and verify durable victory. Repeat class-ending selection in focused tests and run a two-client quest join/re-entry smoke.
- **Out of scope** Hellfire, higher-difficulty balance work and general multiplayer hardening.
- **Size** 4–5 days, roughly 900–1,500 lines.

**Parallel worktrees.** Land Q1 first. Q2 and Q3 can implement in parallel on separate family files, with their traversal demonstrations after the combined merge. Then run Q4 and Q5 in parallel on set-level and Caves files. Q6 → Q7 → Q8 are serial because they share Hell generation, routing and finale boundaries. Q1 owns common dispatch and format changes, and the parallel workers own separate family partials and test classes.