# Test consolidation audit (master 5c12bab89, temporary planning file)

Audited master `5c12bab89`, using source and existing reports. No files changed or suites run.

There is substantial consolidation potential, especially in replay wrappers, native regressions and repeated validation scaffolding. A reasonable first target is **1,500–2,500 fewer reported test entries**, while preserving every native comparison input. Converting Facts into Theory rows alone reduces boilerplate, not test count.

Counts include explicit and conditional tests; they are source estimates rather than fresh runner discovery.

| Project | Facts | Expanded Theory rows | Total | Largest files/classes |
|---|---:|---:|---:|---|
| Diablo | 3,258 | ≈2,603 | **≈5,861** | [DiabloCombatCommandProcessorTests.cs](server/tests/Devilution.Diablo.Tests/DiabloCombatCommandProcessorTests.cs): 672 cases, **29,075 lines**; [ShippedContentTests.cs](server/tests/Devilution.Diablo.Tests/ShippedContentTests.cs): 160 cases, 9,037 lines |
| Server | 1,454 | ≈1,242 | **≈2,696** | [ReplayFixtureTests.cs](server/tests/Devilution.Server.Tests/ReplayFixtureTests.cs): 368 cases, **16,571 lines**; DialogueProtocolProjectionTests.cs: 113; StoreSimulationExecutorTests.cs: 104 |
| Client.Protocol | 1,230 | ≈1,602 | **≈2,832** | [ClientModelTests partials](godot-client/Devilution.Client.Protocol.Tests/ClientModelTests.cs): 133 cases, 4,609 lines; PresentationAssetPackTests.cs: 54. LiveAuthoritativeServerTests file family: 108 cases across 23 files |
| Engine | 135 | 77 | **212** | [OrderedSimulationTickTests.cs](server/tests/Devilution.Engine.Tests/OrderedSimulationTickTests.cs): 58; CohortRuntimeTests.cs: 26 |
| Data | 34 | 9 | **43** | [ContentRuntimeTests.cs](server/tests/Devilution.Data.Tests/ContentRuntimeTests.cs): 33 |
| Domain | 39 | 34 | **73** | [NativeAnimationStateTests.cs](server/tests/Devilution.Domain.Tests/NativeAnimationStateTests.cs): 20; InventoryGridLayoutTests.cs: 19 |
| **Managed total** | **6,150** | **≈5,567** | **≈11,717** | **7,105 test methods** |

Native sources contain 1,545 test declarations. Expanding parameters gives approximately **1,270 cases normally, or 1,610 with server-backed-client tests enabled**, subject to platform/build options in [CMake/Tests.cmake](CMake/Tests.cmake). Largest: [replay_test.cpp](test/replay_test.cpp), 423 tests/17,597 lines; server_backed_player_snapshot_test.cpp, 152 tests; pack_test.cpp, 54.

Engine, Data and Domain together have only **328 cases**. They are poor targets for substantial cuts.

The strongest handwritten-native consolidation candidates are below. Filenames in this table are under `server/tests/Devilution.Diablo.Tests/`.

| Candidates | Approximate cases | Shared target |
|---|---:|---|
| NativePlayerMeleeHitTests.cs, NativeRawCombatRandomTests.cs, NativeSignedStealDeathTests.cs, NativeMonsterShieldMissTests.cs, NativeMeleeDeathAndKnockbackTests.cs | **95** | Extend **NativeMonsterHitSoundOracleTests** and its compiled-native capture into a shared combat case table |
| NativeBatFacingTests.cs, NativeMonsterEnemyMemoryTests.cs, NativeMonsterPackEnemyMemoryTests.cs, NativeGargoyleHealingStateTests.cs, NativeCavesMonsterDoorTests.cs | **54** | **CatacombsAiNativeOracle.Arena**, consumed by the existing Catacombs/Caves/Hell per-tick oracle suites |
| NativeMissileAnimationProjectionTests.cs, NativeMissileLightProjectionTests.cs, NativeMissileLightOffsetTests.cs | **124** | Proposed **NativeMissileOracleCases**, extending existing native ranged/trap captures with cursor, position and light observations |
| AuthoritativeCathedralBarrelOperationTests.cs, AuthoritativeCathedralSarcophagusOperationTests.cs, NativeThemeEffectTests.cs | **47** | Existing barrel, sarcophagus and **NativeThemeEffectsPartBNativeOracleTests** corpora |

These migrations require matching inputs and assertions before retiring a regression. Oracle equivalence does **not** replace host/client admission, corrupt-save rejection or fresh-host restore tests.

The clearest duplication is:

- **Replay wrappers:** Server ReplayFixtureTests and BaseContentReplayTests contain **449 cases**; native replay_test.cpp contains **423 tests**. Their fixture references cover the same **394 replay JSON fixtures**: 320 appear in ReplayFixtureTests, all 81 BaseContentReplay fixtures appear natively, and seven overlap between the managed classes. Generate both runners from one fixture manifest and shared expectation schema. Keep execution through both implementations. The native replay executor is a separate replay model; it must not replace real game-code oracle captures.
- **Hit sounds:** [NativeMonsterHitSoundOracleTests.cs](server/tests/Devilution.Diablo.Tests/NativeMonsterHitSoundOracleTests.cs) has the same **67 named scenarios twice**: native-corpus comparisons and hard-coded `SoundCases`. Keep the compiled-native comparisons and a small default smoke set; retire duplicated expected-result tables once coverage is matched.
- **Admission mutations:** [AuthoritativeSnapshotValidatorTests.cs](server/tests/Devilution.Server.Tests/AuthoritativeSnapshotValidatorTests.cs) and [ClientModelTests.Prediction.cs](godot-client/Devilution.Client.Protocol.Tests/ClientModelTests.Prediction.cs) repeat at least six monster-boundary test groups, including identical timer mutation lists. One mutation corpus should exercise **both** admission layers.
- **Catalog scaffolding:** approximately **1,215 cases across 78 catalog/content/compiler files** repeat schema, version, missing-table and boundary setup. Item, monster, missile and experience catalogs can share conformance tables while retaining catalog-specific rules.

Several tests primarily maintain implementation or historical wording:

- [ProjectDocumentationConsistencyTests.cs](server/tests/Devilution.Diablo.Tests/ProjectDocumentationConsistencyTests.cs): **14 tests**, including exact orchestrator/model names and prose. Replace with one documentation/link validation command; remove obsolete historical wording requirements.
- [LocalLauncherContractTests.cs](server/tests/Devilution.Server.Tests/LocalLauncherContractTests.cs): **23 cases** pin script fragments, variable names and expression layout. Prefer execution of the production argument/evidence guards.
- [SavedTownWalkReplayTests.Prediction.cs](server/tests/Devilution.Server.Tests/SavedTownWalkReplayTests.Prediction.cs) loads an old client assembly and reflects private predictor methods. This is an optimization qualification tool, not a sustainable regression contract.
- NativeCavesMonsterDoorTests.cs invokes private `NativeCavesAiPlanPath`/`FindStepInDirection`; publication tests also reflect private fields and restore helpers. Move construction behind shared fixtures and assert public tick/restore results.
- [NativeObjectAcceptanceControlTests.cs](godot-client/Devilution.Client.Protocol.Tests/NativeObjectAcceptanceControlTests.cs) pins diagnostic strings such as `snapshotTick=21386`, `pending=0` and `life=241`. One diagnostic-format test is sufficient alongside behavioral death/receipt checks.

The client acceptance/evidence bucket contains approximately **346 cases**. Its stale-evidence, wrong-target, missing-receipt and missing-resume-proof tests are valuable observable contracts; they should survive consolidation.

Skipped tests fall into distinct groups:

| Condition | Approximate extent | Where they run / assessment |
|---|---|---|
| `Explicit=true` | Diablo **910 rows**, Server 35, Client 25, Domain 1 | **329 explicit rows** are selected by [run-native-oracle-parity.sh](tools/run-native-oracle-parity.sh), which enables explicit tests and fails on skips |
| Missing generated native corpus | Additional runtime skips; Hell population alone has 32 conditional rows | Active coverage in [authoritative-parity.yml](.github/workflows/authoritative-parity.yml). These are not dead |
| Retail archive/private profile required | Much of the remaining ≈640 explicit rows | Local qualification through `tools/test-cathedral-*.ps1` and documented native workflows; retain native comparisons |
| Windows/PowerShell/filesystem capability | ≈54 conditional Server rows, two Client rows, plus privilege-dependent skips | Run where supported; the Ubuntu managed CI job does not cover the Windows-only portion |
| Historical private failed sessions/logs | Roughly 20–30 reproducers | Candidates for replacement or retirement: NativeShrineStartupTests*, NativeCatacombsJourneyRegressionTests, SavedTownWalkReplayTests*, NativeObjectLegacyCohortTests |
| Native assets/capture opt-in | **66 `GTEST_SKIP` sites**, not 66 cases | Capture cases run explicitly in parity CI or local archive qualification; shared fixture skips can affect many UI tests |

The strongest **dead-looking** candidates require an old private session **and a captured pre-fix client assembly**, or environment variables with no tracked launcher/CI caller. That does not prove they never run manually. Extract a durable regression before deleting them.

Eight native store/pagination tests can also skip because their seed supplies insufficient stock. Give them deterministic qualifying fixtures rather than counting those skips as coverage. I found no native `DISABLED_` declarations.

For rare RNG states, consolidate the Thorns, blocked Reflect, Mana, Jester, clamped damage and signed-steal cases in NativeRawCombatRandomTests, NativePlayerMeleeHitTests and NativeSignedStealDeathTests into a compiled-native combat seed-sweep harness. **Include the crafted seeds explicitly**—`1457187811`, `988045466`, `4203210069`, `2557708932`. Random sampling alone will not reliably reach `INT_MIN`. Compare final RNG state and observable life/mana/damage/death/loot results across flags and entry points.

Existing reports identify these slow tests:

| Test | Seconds |
|---|---:|
| NativeTrapHostPublicationTests.EveryNativeMissileBoundaryCrossesHostClientAndCheckpointForItsEntireLife | 67.55 |
| LiveAuthoritativeStoreDefinitionTests.LiveBaseStoreUsesNormalizedShippedItemDefinitions | 53.78 |
| LiveAuthoritativePurchaseReconnectTests.GodotClientReconnectPreservesPurchasedStateAndSecondParticipant | 41.40 |
| CathedralPopulationOracleLauncherTests.CaseValidatorUsesExactNativePoolsAndRejectsCoercions | 34.33 |
| LiveAuthoritativeCohortPortalRestartTests.LiveCohortRestoresOwnedTownPortalAndNonOwnerUseAfterProcessRestart | 33.86 |

These are **November 6 historical timings**, from [server-slow-1.xml](.local/sol/t1-step5/server-slow-1.xml) and [client-slow-1.xml](.local/sol/t1-step5/client-slow-1.xml), not current benchmarks.

The prioritized batch plan is below. Estimates mean fewer framework entries through duplicate removal and bounded corpus runners; every retained input must remain individually identified in failure output.

| Priority | Scope | Estimated entries removed/merged | Risk |
|---|---|---:|---|
| 1 | Shared replay manifest/runners; preserve all 394 fixtures and every additional expectation | **500–700** managed/native | Medium–high: bespoke expectations must be mapped |
| 2 | Unified generation/population phase runners across native families; preserve every seed, entry, mode and phase | **350–550** | High: enforce native case-ID/count equality before and after |
| 3 | Combat/AI/missile regressions into shared native oracle tables, including crafted RNG seeds; remove duplicated hit-sound expectations | **180–250** | Medium–high |
| 4 | Catalog/schema conformance harness; retain catalog-specific mutations | **250–400** | Medium |
| 5 | Shared host/client admission mutation corpus, exercising both layers | **20–60** | Medium |
| 6 | Launcher/evidence behavioral tables; retire source-text and repeated diagnostic-format assertions | **70–120** | Low–medium; preserve all false-pass guards |
| 7 | Replace private historical reproducers with reproducible cases; retain old-save/version coverage | **15–30** | Medium; delete only after replacement coverage exists |
| 8 | Amortize content compilation and PowerShell startup within fixture families; preserve genuinely independent process/restart tests | **0–20**, primarily runtime savings | Medium |