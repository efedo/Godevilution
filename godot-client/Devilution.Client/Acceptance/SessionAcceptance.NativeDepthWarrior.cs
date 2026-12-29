using Devilution.Protocol;
using System.Text.Json;
using Devilution.Protocol.V1;
using Godot;
using Google.Protobuf;

namespace Devilution.Client.Acceptance;

/**
 * The default profile's Town to L4 journey as the Warrior: one ordinary melee kill
 * on each Cathedral floor, back to Town, then a fresh-host resume that revisits
 * every retained floor.
 */
public partial class SessionAcceptance
{
    private sealed record NativeWarriorFloor(uint LevelId, string GeometryHash, uint MonsterEntityId,
        ulong ExperienceBefore, ulong ExperienceAfter, int Attacks);

    private sealed record NativeWarriorDepthCheckpoint(string PlayerPayload, uint RandomState, ulong Sequence,
        string WorldHash, NativeWarriorFloor[] Floors, NativeCatacombsObjectCheckpoint? Objects = null, NativeShrineCheckpoint? Shrine = null,
        NativeThemeObjectCheckpoint? ThemeObject = null, NativeTrappedSarcophagusCheckpoint? TrappedSarcophagus = null, uint StartDepth = 1);

    private const int NativeWarriorAttacksPerFloor = 160;
    // L5-L8 melee families fight as native since batch 2.4a, so every floor records a kill.
    private static uint NativeWarriorDeepestFloor => NativeDepthResumeEvidence.MaximumJourneyDepth(
        System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_CAVES") == "1");
    private static uint NativeWarriorFoughtFloor => NativeWarriorDeepestFloor;
    private const uint NativeWarriorTownWarpDepth = 5;
    private const int NativeWarriorTravelAttempts = 16;
    // Kills and closer approaches refund attempts on crowded floors; this caps the whole stair walk.
    private const int NativeWarriorTravelAttemptLimit = 48;
    private int nativeWarriorRouteCount;
    private readonly NativeCavesCombatRecovery nativeCavesCombatRecovery = new();
    // One-time evidence run: clear floors as a player would and record the Warrior entering each one.
    private const string GrindEnvironmentVariable = "GODEVILUTION_NATIVE_DEPTH_GRIND";
    private const string TargetEnvironmentVariable = "GODEVILUTION_NATIVE_DEPTH_TARGET";
    // Development runs may fight only from this floor down; shallower floors are traversed without a kill.
    private const string FirstFightEnvironmentVariable = "GODEVILUTION_NATIVE_DEPTH_FIRST_FIGHT";

    private static uint NativeWarriorFirstFightFloor
        => uint.TryParse(System.Environment.GetEnvironmentVariable(FirstFightEnvironmentVariable), out var first)
            && first >= 1 && first <= NativeWarriorDeepestFloor ? Math.Max(first, NativeWarriorFirstFloor) : NativeWarriorFirstFloor;
    private const int NativeWarriorGrindKillsPerFloor = 40;
    // Single ordinary steps toward the nearest reachable monster on a whole floor.
    private const int NativeWarriorSearchMoves = 200;
    private const int NativeWarriorDoorOperations = 16;
    private const int NativeWarriorDoorApproachAttempts = 3;
    private const int NativeWarriorDoorObstructionTries = 6;
    private const int NativeWarriorPackRadius = 6;
    // Below this many potions the Warrior restocks in Town before the next floor.
    private const int NativeWarriorPotionRestock = 6;
    private const int NativeWarriorTargetApproaches = 8;
    // An L6-L8 kill can cost a dozen potions, so the Catacombs restock comes back with a near-full stock.
    private const int NativeWarriorCatacombsPotionRestock = 12;
    private const int NativeWarriorPackSize = 3;
    // Surrounded, hurt and out of potions, a player walks back to the Town healer and returns.
    private const int NativeWarriorRetreats = 8;
    // A full belt plus a row of inventory; the retreat keeps a reserve for the walk out.
    private const int NativeWarriorPotionSupply = 16;
    private static int NativeWarriorPotionReserveOn(uint levelId) => NativeJourneySafety.WarriorReserve(levelId);


    private async Task VerifyNativeWarriorDepthsAsync(Main main, string directory, string phase, Evidence? previous)
    {
        nativeWarriorTiming = new(main);
        nativeCombatPace = new();
        var passed = false;
        try {
            await RunNativeWarriorDepthsAsync(main, directory, phase, previous);
            passed = true;
        } finally {
            StopNativeFightCaptures();
            try {
                nativeWarriorTiming.Write(directory, phase, passed);
            } catch (Exception exception) when (!passed) {
                GD.PrintErr($"Native Warrior timing was not written: {exception.Message}");
            }
            nativeWarriorTiming = null;
            main.AcceptanceSnapshotObserver = null;
        }
    }

    private async Task RunNativeWarriorDepthsAsync(Main main, string directory, string phase, Evidence? previous)
    {
        var identity = main.ObservedIdentity!;
        var profilePath = System.Environment.GetEnvironmentVariable("GODEVILUTION_CATHEDRAL_NATIVE_PROFILE");
        using var profileDocument = JsonDocument.Parse(System.IO.File.ReadAllText(profilePath
            ?? throw new InvalidDataException("The default four-floor journey requires its native profile.")));
        ValidateNativeTownClassProfile(profileDocument.RootElement, identity.ContentManifestHash, 0);
        Require(nativeTownClassProfile && profileDocument.RootElement.GetProperty("nativeDepth").GetInt32() == 4,
            "The default four-floor journey requires the all-class native Town profile.");

        if (phase == "TownSmoke") {
            Require(previous is null && identity.TickRateHz == 200, "Town Smoke requires a fresh 200 Hz session.");
            var town = await VerifyNativeWarriorTownOpeningAsync(main, directory, smoke: true);
            var player = main.ObservedSnapshot!.Players.Single();
            Require(player.LevelId == 0 && player.Life > 0, "Town Smoke must finish alive in Town.");
            WriteEvidence(directory, "townsmoke.json", new {
                Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
                RulesetHash = identity.RulesetIdentityHash, EntityId = player.EntityId, ClassId = player.CharacterClassId,
                LevelId = player.LevelId, TickRateHz = identity.TickRateHz, NativePanels = town.Panels,
                NativeDraw = town.Draw, NativeControls = town.Controls,
            });
            GD.Print("Native Warrior Town Smoke passed.");
            return;
        }

        // A per-floor test descends to its target floor (default L4) with a test hero of matching strength.
        var target = uint.TryParse(System.Environment.GetEnvironmentVariable(TargetEnvironmentVariable), out var requested)
            && requested >= 1 && requested <= NativeWarriorDeepestFloor ? requested : 4U;
        var start = NativeWarriorFirstFloor;
        var section = NativeDepthJourneySection.NameForDepth(start);
        NativeDepthJourneySection.Resolve(section, target, true, NativeWarriorFirstFightFloor, true,
            NativeWarriorRequiresTrappedSarcophagus, NativeWarriorRequiresTrappedDoor, NativeWarriorRequiresShrine, NativeWarriorRequiresThemeObject);
        if (phase == "NativeDepthJourney" && System.Environment.GetEnvironmentVariable(GrindEnvironmentVariable) == "1") {
            Require(start == 1, "The legacy Cathedral grind requires the Cathedral section.");
            await GrindNativeWarriorAsync(main, directory);
            return;
        }
        if (phase == "NativeDepthJourney") {
            Require(previous is null, "The depth journey requires a fresh session.");
            ConfigureNativeCatacombsRequiredDoor();
            StartNativeFightCaptures(main, directory, NativeWarriorFirstFightFloor, target);
            var (townDraw, panels, controls) = await VerifyNativeWarriorTownOpeningAsync(main, directory);
            var draws = new List<NativeWarriorFloorDraw> { townDraw };
            var floors = new List<NativeWarriorFloor>();
            var sectionEntry = await EnterNativeWarriorSectionAsync(main, directory);
            for (uint depth = start; depth <= target; depth++) {
                await TravelNativeWarriorAsync(main, directory, depth);
                draws.Add(await VerifyNativeWarriorFloorDrawAsync(main, directory, depth));
                await WithNativeObjectRecoveryAsync(main, directory, async () => {
                    await TryNativeTrappedSarcophagusAsync(main);
                    await TryNativeThemeObjectAsync(main);
                    await TryNativeShrineAsync(main);
                });
                if (depth > NativeWarriorFoughtFloor || depth < NativeWarriorFirstFightFloor) {
                    if (depth is >= 5 and <= 8)
                        await WithNativeObjectRecoveryAsync(main, directory,
                            async () => nativeCatacombsObjects = await TryNativeCatacombsObjectsAsync(main));
                    var entered = main.ObservedSnapshot!.Players.Single();
                    floors.Add(new(depth, string.Empty, 0, entered.Experience, entered.Experience, 0));
                    GD.Print($"Native Warrior entered L{depth}; life={entered.Life}");
                    continue;
                }
                var floor = await DefeatNativeWarriorFloorAsync(main, directory, depth);
                await RequireNativeMonsterCorpseAfterKillAsync(main, depth, floor.MonsterEntityId);
                floors.Add(floor);
                if (depth is >= 5 and <= 8)
                    await WithNativeObjectRecoveryAsync(main, directory,
                        async () => nativeCatacombsObjects = await TryNativeCatacombsObjectsAsync(main));
                var afterKill = main.ObservedSnapshot!.Players.Single();
                GD.Print($"Native Warrior L{depth} kill; XP={floor.ExperienceBefore}->{floor.ExperienceAfter}; life={afterKill.Life}");
                if (depth < target && (NativeHellTravelPolicy.Applies(depth)
                    ? NativeHellTravelPolicy.RestockAfterKill(afterKill, NativeHealingSupply(afterKill))
                    : (long)afterKill.Life * 2 < afterKill.LifeMaximum
                        || NativeHealingSupply(afterKill) < (depth >= NativeWarriorTownWarpDepth
                            ? NativeWarriorCatacombsPotionRestock : NativeWarriorPotionRestock))) {
                    if (NativeCavesCombatRecovery.SupportsLevel(depth)) {
                        await nativeCavesCombatRecovery.RestockAsync(depth,
                            (level, escaping) => TravelNativeWarriorAsync(main, directory, level, escaping),
                            () => VisitNativeWarriorTownAsync(main),
                            () => RetreatNativeWarriorToTownAsync(main, directory), () => RestockViaNativeTownPortalAsync(main));
                        continue;
                    }
                    // Back up to the Town healer and potion stock, then down again; the retained floors keep their state.
                    await ReturnNativeWarriorSectionToTownAsync(main, directory);
                    await VisitNativeWarriorTownAsync(main);
                    await ReturnNativeWarriorToSectionFloorAsync(main, directory, depth);
                    GD.Print($"Native Warrior healed in Town and returned to L{depth}");
                }
            }
            NativeCatacombsChestStage.VerifyAvailability(target,
                System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CATACOMBS_SEED"), nativeCatacombsObjects?.ChestEntity > 0, start);
            Require(!NativeWarriorRequiresShrine || nativeShrine is not null,
                "No visited section floor offered a reachable native shrine with a lasting effect. " + string.Join("; ", nativeShrineApproaches));
            Require(!NativeWarriorRequiresThemeObject || nativeThemeObject is not null,
                "No visited section floor offered a reachable native theme object with a demonstrable effect. " + string.Join("; ", nativeThemeObjectApproaches));
            // From L5 and below, the way home is L5's warp-up, which opens the Town warp (batch 2.2c).
            var stairsUpTo = target >= NativeWarriorTownWarpDepth ? (int)NativeDepthResumeEvidence.ReturnWarpDepth(target) : 0;
            if (NativeCavesCombatRecovery.SupportsLevel(target) && await EscapeViaNativeTownPortalAsync(main)) {
                var returnPortal = NativeTownPortalRetreat.OwnedPortal(main.ObservedSnapshot!, target)?.Clone()
                    ?? throw new InvalidOperationException("The final portal escape lost its exact owned return before restocking.");
                await VisitNativeWarriorTownAsync(main);
                using var warpApproachEscape = nativeCavesCombatRecovery.BeginEscape(true);
                await NativeTownWarpJourney.ReachFloorAsync((uint)stairsUpTo,
                    () => ObserveNativeWarriorTownWarp(main, (uint)stairsUpTo),
                    destination => TravelNativeWarriorAsync(main, directory, destination, flee: true),
                    () => NativeTownPortalRetreat.ReturnAsync(returnPortal, () => main.ObservedSnapshot!,
                        () => CheckNativeJourneySafetyAsync(main), portal => EnterNativeEscapePortalAsync(main, portal)));
            } else {
                for (var destination = (int)target - 1; destination >= stairsUpTo; destination--)
                    await TravelNativeWarriorAsync(main, directory, (uint)destination, flee: NativeHellTravelPolicy.Applies(target));
            }
            // Count actual draws on arrival and while operating visible objects along the route.
            Require(!NativeDepthJourneySection.IncludesCatacombs(start, target) || nativeWarriorCatacombsDoorDraws + nativeWarriorCatacombsOperatedObjectDraws
                    + draws.Where(draw => draw.LevelId >= NativeWarriorTownWarpDepth).Sum(draw => draw.NativeObjects) > 0,
                "No Catacombs object was drawn with native art on L5-L8.");
            var townWarp = target >= NativeWarriorTownWarpDepth ? await NativeWarriorTownWarpLegAsync(main, directory, NativeDepthResumeEvidence.ReturnWarpDepth(target)) : null;
            await HealNativeWarriorInTownAsync(main);
            await Until(() => Settled(main), "The four-floor journey did not settle in Town.");
            draws.Add(await VerifyNativeWarriorFloorDrawAsync(main, directory, 0));
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            nativeCatacombsObjects = WithNativeCatacombsDoor(nativeCatacombsObjects);
            Require(!NativeWarriorRequiresTrappedDoor || nativeCatacombsRequiredDoorFiring is not null,
                "The required seeded run did not fire a reachable Catacombs door trap.");
            var checkpoint = new NativeWarriorDepthCheckpoint(Convert.ToBase64String(player.ToByteArray()),
                snapshot.RandomState, main.ObservedLastQueuedSequence, HashNativeProgressionWorld(snapshot),
                floors.Select(floor => floor with { GeometryHash = HashProto(DepthGeometry(main, floor.LevelId)) }).ToArray(),
                nativeCatacombsObjects, nativeShrine, nativeThemeObject, nativeTrappedSarcophagus, start);
            VerifyNativeWarriorRetention(main, checkpoint);
            WriteEvidence(directory, "nativedepthjourney.json", new {
                Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
                RulesetHash = identity.RulesetIdentityHash, EntityId = player.EntityId, ClassId = player.CharacterClassId,
                LevelId = player.LevelId, X = player.PositionX, Y = player.PositionY,
                Sequence = checkpoint.Sequence, Visible = NativeWarriorVisible, NativeDepthWarrior = checkpoint,
                Section = section, StartDepth = start, TargetDepth = target, SectionEntry = sectionEntry,
                RequiredChest = NativeDepthJourneySection.IncludesCatacombs(start, target) && NativeCatacombsChestStage.RequiresEvidence(System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CATACOMBS_SEED")),
                ChestPickedUp = checkpoint.Objects?.ChestEntity > 0,
                ShrineApproaches = nativeShrineApproaches, RequiredShrine = NativeWarriorRequiresShrine,
                ShrineOperated = checkpoint.Shrine is not null,
                RequiredThemeObject = NativeWarriorRequiresThemeObject, ThemeObjectOperated = checkpoint.ThemeObject is not null,
                ThemeObjectApproaches = nativeThemeObjectApproaches,
                RequiredTrappedSarcophagus = NativeWarriorRequiresTrappedSarcophagus, TrappedSarcophagusOpened = checkpoint.TrappedSarcophagus is not null,
                RequiredTrappedDoor = NativeWarriorRequiresTrappedDoor, TrappedDoorOperated = checkpoint.Objects?.DoorEntity > 0,
                RequiredDoorTarget = nativeCatacombsRequiredDoor,
                UnreachableNativeObjects = nativeCatacombsUnreachableObjects,
                NativeDraws = draws.ToArray(), NativePanels = panels, NativeControls = controls, TownWarp = townWarp,
                NativeMissileArt = (RequiresNativeMissileArt || cavesArtObserved) ? nativeMissileJourneyEvidence.Capture() : null,
                NativeMissileArtExpectedLevels = (RequiresNativeMissileArt || cavesArtObserved) ? nativeMissileJourneyEvidence.ExpectedLevels : null,
                NativeWorldArt = main.CaptureNativeWorldDraws(),
                NativeObjectArt = RequiresNativeObjectArt ? nativeObjectJourneyEvidence.Capture(requireAny: true) : null,
                NativeItemArt = (RequiresNativeItemArt || cavesArtObserved) ? nativeItemJourneyEvidence.Capture(requireAny: true) : null,
                NativeMonsterArt = (RequiresNativeMonsterArt || cavesArtObserved) ? nativeMonsterJourneyEvidence.Capture(NativeCavesArtEvidence.FirstMonsterEvidenceDepth(NativeWarriorFirstFightFloor, RequiresNativeMonsterArt), target) : null,
                NativeFightCaptures = nativeFightCaptures?.Capture(),
            });
            GD.Print($"Native Warrior {section} L{start}-L{target} checkpoint passed; sequence={checkpoint.Sequence}");
            return;
        }

        Require(phase == "NativeDepthResume" && previous is { Passed: true },
            "The four-floor resume requires its completed journey.");
        using var saved = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(directory, "nativedepthjourney.json")));
        var expected = saved.RootElement.GetProperty("NativeDepthWarrior").Deserialize<NativeWarriorDepthCheckpoint>()!;
        Require(expected.StartDepth == start, "The resume targets a different section than its journey.");
        NativeDepthJourneySection.VerifyFloors(start, target, expected.Floors.Select(floor => floor.LevelId).ToArray());
        using (NativeWarriorStep("checks", "cold Town readiness"))
            await AwaitNativeTownerColdReadinessAsync(main);
        var initial = main.ObservedSnapshot!;
        var hello = main.ObservedInitialConnection?.ServerHello;
        Require(Convert.ToBase64String(initial.Players.Single().ToByteArray()) == expected.PlayerPayload
            && initial.RandomState == expected.RandomState && HashNativeProgressionWorld(initial) == expected.WorldHash
            && main.ObservedInitialConnection is { AdmissionCompleted: true }
            && hello is { ResumedSessionMatched: true } && hello.LastClientSequence == expected.Sequence
            && main.ObservedLastQueuedSequence == 0 && main.ObservedPendingCommandCount == 0 && Settled(main),
            "The fresh host changed the saved Warrior, RNG, four-floor world or command cursor before input.");
        VerifyNativeWarriorRetention(main, expected);
        Require(target < NativeWarriorTownWarpDepth || NativeWarriorTownWarpOpen(main, NativeDepthResumeEvidence.ReturnWarpDepth(target)),
            "The fresh host did not restore the open Town warp.");
        // Retention revisits and the way home are transit, not another clearing attempt.
        var hellTransit = NativeHellTravelPolicy.Applies(target);
        await EnterNativeWarriorSectionAsync(main, directory);
        for (uint depth = start; depth <= target; depth++) {
            await TravelNativeWarriorAsync(main, directory, depth, flee: hellTransit);
            Require(main.ObservedSnapshot!.Players.Single().LevelId == depth,
                $"The retained native revisit did not publish L{depth}'s actual receiving view.");
            VerifyNativeWarriorRetention(main, expected);
            await VerifyNativeThemeObjectReuseAsync(main, expected.ThemeObject);
        }
        if (!NativeCavesCombatRecovery.SupportsLevel(target) || !await EscapeViaNativeTownPortalAsync(main)) {
            await ReturnNativeWarriorSectionToTownAsync(main, directory, () => VerifyNativeWarriorRetention(main, expected), flee: hellTransit);
        } else VerifyNativeWarriorRetention(main, expected);
        if (target >= NativeWarriorTownWarpDepth) {
            await TravelNativeWarriorAsync(main, directory, NativeDepthResumeEvidence.ReturnWarpDepth(target), flee: hellTransit);
            await TravelNativeWarriorAsync(main, directory, 0, flee: hellTransit);
        }
        Require(expected.ThemeObject is null || !NativeThemeObjectJourneyEvidence.IsReusable(expected.ThemeObject.Type)
                || nativeThemeObjectReuseVerified, "The fresh host did not reoperate the required reusable theme fountain.");
        var final = main.ObservedSnapshot!.Players.Single();
        Require(final.LevelId == 0 && final.Life > 0, "The resumed four-floor journey did not return alive to Town.");
        WriteEvidence(directory, "nativedepthresume.json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = final.EntityId, ClassId = final.CharacterClassId,
            LevelId = final.LevelId, X = final.PositionX, Y = final.PositionY,
            Sequence = main.ObservedLastQueuedSequence, Visible = false, ExactColdBaseline = true, AllFloorsRetained = true,
            Section = section, StartDepth = start, TargetDepth = target, RevisitedFloors = expected.Floors.Select(floor => floor.LevelId).ToArray(),
            TrappedSarcophagusRetained = expected.TrappedSarcophagus is not null,
            ThemeObjectRetained = expected.ThemeObject is not null, ThemeObjectReusableVerified = nativeThemeObjectReuseVerified,
        });
        GD.Print($"Native Warrior {section} L{start}-L{target} fresh-host resume and retained revisit passed");
    }

    /** Proves the native family warp round trip even when bounded resupply already unlocked it. */
    private async Task<object> NativeWarriorTownWarpLegAsync(Main main, string directory, uint warpDepth)
    {
        using var timed = NativeWarriorStep("travel", "Town warp leg");
        var evidence = await NativeTownWarpJourney.RunAsync(warpDepth, () => ObserveNativeWarriorTownWarp(main, warpDepth),
            destination => TravelNativeWarriorAsync(main, directory, destination, flee: NativeHellTravelPolicy.Applies(warpDepth)));
        GD.Print($"Native Warrior {(evidence.AlreadyOpenBefore ? "reused the previously opened" : "opened the")} Town warp "
            + $"at ({evidence.ArrivalX},{evidence.ArrivalY}) and took it to L{warpDepth} and back");
        return evidence;
    }

    private static NativeTownWarpJourney.Observation ObserveNativeWarriorTownWarp(Main main, uint warpDepth)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        return new(player.LevelId, NativeWarriorTownWarpOpen(main, warpDepth), player.PositionX, player.PositionY);
    }

    private static bool NativeWarriorTownWarpOpen(Main main, uint warpDepth)
        => DepthGeometry(main, 0).WarpTriggers.Any(route => route.Available && route.TargetLevelId == warpDepth);

    private async Task GrindNativeWarriorAsync(Main main, string directory)
    {
        Require(main.ObservedSnapshot!.Players.Single() is { LevelId: 0, CharacterClassId: 0 },
            "The grind must start with a fresh Warrior in Town.");
        var floors = new List<object>();
        void Record(uint depth)
            => WriteEvidence(directory, $"native-warrior-grind-l{depth}.json", new { Passed = false, Floors = floors.ToArray() });
        for (uint depth = 1; depth <= 4; depth++) {
            await TravelNativeWarriorAsync(main, directory, depth);
            var entry = DescribeNativeWarrior(main);
            var kills = 0;
            string stop = "kill limit";
            while (kills < NativeWarriorGrindKillsPerFloor) {
                var player = main.ObservedSnapshot!.Players.Single();
                if ((long)player.Life * 2 < player.LifeMaximum) {
                    for (var up = (int)depth - 1; up >= 0; up--)
                        await TravelNativeWarriorAsync(main, directory, (uint)up);
                    await UseNativeTownHealer(main);
                    for (uint down = 1; down <= depth; down++)
                        await TravelNativeWarriorAsync(main, directory, down);
                }
                try {
                    await DefeatNativeWarriorFloorAsync(main, directory, depth);
                    kills++;
                } catch (InvalidOperationException failure) when (main.ObservedSnapshot!.Players.Single().Life > 0) {
                    stop = failure.Message;
                    break;
                }
            }
            floors.Add(new { Depth = depth, Entry = entry, Exit = DescribeNativeWarrior(main), Kills = kills, Stop = stop });
            Record(depth);
            GD.Print($"Native Warrior grind L{depth}: kills={kills}; stop={stop}");
        }
        WriteEvidence(directory, "native-warrior-grind.json", new { Passed = true, Floors = floors.ToArray() });
    }

    /** Pepin's healing; a refusal while the Warrior is still entering Town changes nothing, so it is repeated. */
    private async Task HealNativeWarriorInTownAsync(Main main)
    {
        using var timed = NativeWarriorStep("town", "healer");
        for (var attempt = 1; ; attempt++) {
            try {
                // Native Pepin first gives the Poisoned Water speech to a hero who has seen the dungeon, and does not heal on that visit.
                if (nativeShallowQuest && main.ObservedSnapshot!.Quests.Any(quest => quest is { QuestId: 3014, Unavailable: false, Logged: false, Completed: false })) {
                    await ApproachDeclaredDestination(main, "towner:1", distanceBoundedApproachDeadline: true);
                    await DismissNativeDialogueForInputAsync(main);
                }
                await UseNativeTownHealer(main);
                return;
            } catch (InvalidOperationException failure) when (attempt < 4 && NativeJourneySafety.TownTalkRefused(failure, main.ObservedCommandResult)) {
                var player = main.ObservedSnapshot!.Players.Single();
                GD.Print($"Native Warrior healer refused (attempt {attempt}): mode={player.CombatMode}; action={player.CurrentAction}; "
                    + $"at=({player.PositionX},{player.PositionY}); held={player.HeldItem is not null}; store={main.ObservedSnapshot.ActiveStore?.StoreId}");
                var tick = main.ObservedSnapshot.Tick;
                await Until(() => main.ObservedSnapshot!.Tick >= tick + 20 && Settled(main), "The refused healer visit did not settle.", 10);
            }
        }
    }

    private async Task<(NativeWarriorFloorDraw Draw, NativeWarriorPanels Panels, NativeWarriorControls Controls)>
        VerifyNativeWarriorTownOpeningAsync(Main main, string directory, bool smoke = false)
    {
        Require(main.ObservedSnapshot!.Players.Single() is { LevelId: 0, CharacterClassId: 0 },
            "The journey must start with a new Warrior in Town.");
        StartNativeWarriorDrawCapture(main);
        var draw = await VerifyNativeWarriorFloorDrawAsync(main, directory, 0);
        var panels = await VerifyNativeWarriorPanelsAsync(main, directory, smoke);
        var controls = await VerifyNativeWarriorControlsAsync(main, directory);
        if (smoke) await UseNativeHealingPotionAsync(main, verifyTownBelt: true);
        await VisitNativeWarriorTownAsync(main);
        return (draw, panels, controls);
    }

    /** Pepin heals, then supplies ordinary potions (or affordable full healing for Caves trips). */
    private async Task VisitNativeWarriorTownAsync(Main main, uint? regroupDepth = null)
    {
        using var timed = NativeWarriorStep("town", "healer and restock");
        await HealNativeWarriorInTownAsync(main);
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        await OpenNativeJourneyShopAsync(main, sections, 1, 4, "OpenHealer4");
        for (var purchases = 0; purchases < 2 * NativeWarriorPotionSupply; purchases++) {
            var player = main.ObservedSnapshot!.Players.Single();
            var rows = main.ObservedSnapshot!.ActiveStore!.Items.OrderBy(item => item.StoreSlot).ToArray();
            var index = NativeCavesHealingStock.Select(rows, player.Gold, NativeWarriorRestockDepth >= 9);
            var supply = NativeHealingSupply(player);
            if (supply >= NativeWarriorPotionSupply || index < 0 || player.Gold < rows[index].Price)
                break;
            var sequence = main.ObservedCommandResult?.ClientSequence ?? 0;
            await SelectNativeJourneyOfferAsync(main, sections, index);
            sequence = main.ObservedCommandResult?.ClientSequence ?? sequence;
            await SubmitNativeJourneyOfferAsync(main, sections);
            await Until(() => main.ObservedCommandResult is { } result && result.ClientSequence > sequence
                && main.ObservedSnapshot!.Tick >= result.AppliedTick && Settled(main),
                "Pepin's healing potion purchase did not settle.", 10);
            // A clock-gated purchase can arrive after its tick; that refusal changes nothing, so buy again.
            if (main.ObservedCommandResult is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.TooLate })
                continue;
            Require(Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(main.ObservedCommandResult!),
                $"Buy a healing potion from Pepin: {main.ObservedCommandResult!.Status}/{main.ObservedCommandResult.RejectReason}.");
            await Until(() => NativeHealingSupply(main.ObservedSnapshot!.Players.Single()) == supply + 1,
                "Pepin's healing potion purchase did not add a potion.", 5);
        }
        var refillBudget = NativeCavesHealingStock.ShallowRefillBudget(regroupDepth ?? NativeWarriorRestockDepth,
            main.ObservedSnapshot!.ActiveStore!.Items);
        var closeSequence = main.ObservedCommandResult?.ClientSequence ?? 0;
        await CloseNativeJourneyShopAsync(main, sections);
        await AcceptedAndSettled(main, closeSequence, "Close Pepin's Healer store");
        var restocked = main.ObservedSnapshot!.Players.Single();
        var supplyAfter = NativeHealingSupply(restocked);
        GD.Print($"Native Warrior restocked in Town: potions={supplyAfter}; gold={restocked.Gold}");
        if (regroupDepth is { } depth)
            NativeCavesHealingStock.RequireDepartureSupply(supplyAfter, restocked.Gold, depth, regroupingShallow: true);
        else if (NativeWarriorRestockDepth >= 9)
            NativeCavesHealingStock.RequireDepartureSupply(supplyAfter, restocked.Gold, NativeWarriorRestockDepth);
        nativeCavesCombatRecovery.Restocked(supplyAfter);
        await BuyNativeTownPortalScrollsAsync(main, refillBudget);
    }

    /** The played-character facts a per-floor test hero reproduces. */
    private static object DescribeNativeWarrior(Main main)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        return new {
            player.CharacterLevel, player.Experience, player.Life, player.LifeMaximum, player.BaseLifeMaximum,
            player.Mana, player.ManaMaximum, player.Gold,
            Attributes = player.Attributes?.ToString(),
            Equipment = player.Equipment.Select(item => new { item.Slot, item.State.BaseName, item.State.StableItemId,
                item.State.Durability, item.State.MaxDurability }).ToArray(),
            Belt = player.Belt.Select(item => new { item.Slot, item.State.BaseName }).ToArray(),
            Inventory = player.Inventory.Select(item => item.State.BaseName).ToArray(),
        };
    }

    /** Ordinary route travel; an interrupted walk clears the nearby attackers and retries. */
    private async Task TravelNativeWarriorAsync(Main main, string directory, uint destination, bool flee = false)
    {
        var origin = main.ObservedSnapshot!.Players.Single().LevelId;
        if (flee && NativeRetreatRoute.UseForTransit(origin, destination, flee)) {
            await TravelNativeRetreatRouteAsync(main, destination);
            return;
        }
        var shallowReturn = destination < origin && !NativeCavesCombatRecovery.SupportsLevel(origin);
        using var escape = nativeCavesCombatRecovery.BeginEscape(flee || shallowReturn);
        using var objective = nativeJourneySafety.ProtectShallowReserve(!flee && destination > origin);
        using var timed = NativeWarriorStep("travel", $"L{origin}->L{destination}");
        var fleeBudget = flee && NativeCavesCombatRecovery.SupportsLevel(origin)
            ? new NativeCavesCombatBudget(main.ObservedSnapshot,
                NativeHealingSupply(main.ObservedSnapshot.Players.Single())) : null;
        NativeCavesPackEncounter? cavesEncounter = null;
        var routeBlocked = false;
        var wholePathRejected = false;
        var attempts = new NativeTravelAttemptBudget(NativeWarriorTravelAttempts, NativeWarriorTravelAttemptLimit);
        for (var attempt = 0; attempts.Next(main.ObservedSnapshot!, destination); attempt++) {
            try {
                await CheckNativeJourneySafetyAsync(main, destination: destination);
                // An interrupted walk can still finish on the trigger; let a pending transition land first.
                await WaitForNativeDeepCombatAsync(main, "Native travel action boundary");
                var player = main.ObservedSnapshot!.Players.Single();
                if (player.LevelId == destination) {
                    await WaitForNativeDeepCombatAsync(main, $"The final arrival command on L{destination} was not admitted.");
                    await UseNativeHealingPotionIfNeeded(main);
                    return;
                }
                if (player.LevelId != origin) {
                    // Fighting a pack stepped onto the floor's other stairs: walk back and go on.
                    GD.Print($"Native Warrior stepped from L{origin} to L{player.LevelId} while clearing; returning");
                    await TravelNativeWarriorAsync(main, directory, origin, flee);
                    continue;
                }
                // Native FindPath caps a command at 100 directions. Keep the same exit and settle each shorter walk.
                if (NativeRetreatRoute.UseForTransit(origin, destination, flee, wholePathRejected)) {
                    if (await TravelNativeRetreatRouteAsync(main, destination, allowStairApproach: shallowReturn && !flee,
                        escaping: flee || shallowReturn))
                        return;
                    // A distant monster may block the corridor before it reaches exit-defense range.
                    // Continue to the normal stair approach and retain the enclosing attempt budget.
                    routeBlocked = true;
                    wholePathRejected = false;
                    player = main.ObservedSnapshot!.Players.Single();
                }
                if ((routeBlocked || NativeCavesExitDefense.InterruptShallowTravel(main.ObservedSnapshot!, player, NativeHealingSupply(player)))
                    && await NativeCavesExitDefense.ClearAsync(() => main.ObservedSnapshot!, true, flee, () => CheckNativeJourneySafetyAsync(main, adjacentOnly: true), async (blocker, budget) => {
                    GD.Print($"Native L{origin} exit blocked: fighting adjacent monster {blocker} until a hole opens; next attack budget {budget}.");
                    // No chasing or new pack pull. Shallow pursuers can refill the gap after one kill.
                    var (_, used) = await AttackNativeWarriorTargetAsync(main, origin, blocker, budget, cavesBudget: fleeBudget, adjacentOnly: true);
                    return used;
                })) {
                    routeBlocked = false;
                    player = main.ObservedSnapshot!.Players.Single();
                }
                if (fleeBudget?.Exhausted(main.ObservedSnapshot!, NativeHealingSupply(player)) == true)
                    throw new InvalidOperationException($"Native L{origin}: cannot disengage; "
                        + $"{fleeBudget.Spent} potions spent without damage or a kill while retreating; {DescribeNativeWarriorSurroundings(main)}.");
                if (player.LevelId != 0 && NativeRetreatRoute.ClearBeforeTravel(player.LevelId, destination, flee)) {
                    if (cavesEncounter is not null) {
                        await EngageNativeCavesPackAsync(main, cavesEncounter);
                        cavesEncounter = null;
                    }
                    uint? routeBlocker = null;
                    if (routeBlocked && !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
                        var current = main.ObservedSnapshot!;
                        var geometry = DepthGeometryFromSnapshot(current, player.LevelId);
                        if (current.Players.Single().LevelId == player.LevelId
                            && geometry.WarpTriggers.SingleOrDefault(item => item.Available && item.TargetLevelId == destination) is { } blockedRoute)
                            routeBlocker = NativeObjectApproachPath.FirstRouteBlocker(current, geometry, blockedRoute.TriggerX, blockedRoute.TriggerY)?.EntityId;
                        if (routeBlocker is { } entity)
                            GD.Print($"Native L{player.LevelId} rejected route: clearing visible corridor blocker {entity} before retrying.");
                    }
                    await ClearNativeWarriorThreatsAsync(main, player.LevelId, preferredThreat: routeBlocker,
                        adjacentOnly: NativeHellTravelPolicy.AdjacentOnlyBeforeTravel(player.LevelId, routeBlocked)
                            || !NativeCavesCombatRecovery.SupportsLevel(player.LevelId) && routeBlocker is null,
                        killLimit: NativeCavesCombatRecovery.SupportsLevel(player.LevelId) ? int.MaxValue : 1);
                }
                await UseNativeHealingPotionIfNeeded(main);
                if (player.LevelId >= NativeWarriorTownWarpDepth)
                    await OpenNativeWarriorCatacombsDoorsAsync(main, destination);
                await WaitForNativeDeepCombatAsync(main, "Native travel action boundary");
                if (main.ObservedSnapshot!.Players.Single().LevelId != player.LevelId)
                    continue; // Clearing finished an interrupted walk onto a trigger.
                if (routeBlocked && !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
                    await ApproachRejectedNativeWarriorRouteAsync(main, destination);
                    if (main.ObservedSnapshot!.Players.Single().LevelId != player.LevelId) continue;
                }
                // Journey and resume run in separate processes, so the phase keeps their route evidence apart.
                var routeDirectory = System.IO.Path.Combine(directory, "native-warrior-routes",
                    System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE") ?? "phase",
                    $"{++nativeWarriorRouteCount:D4}-{player.LevelId}-to-{destination}");
                System.IO.Directory.CreateDirectory(routeDirectory);
                var route = DepthGeometry(main, player.LevelId).WarpTriggers.Single(item => item.Available && item.TargetLevelId == destination);
                var position = main.ObservedSnapshot!.Players.Single();
                GD.Print($"Native Warrior route L{player.LevelId}->L{destination} attempt {attempt + 1} from ({position.PositionX},{position.PositionY}) "
                    + $"to ({route.TriggerX},{route.TriggerY})");
                var shallowDescent = player.LevelId is > 0 and <= 8 && destination > player.LevelId;
                var cavesGuard = !flee && !NativeHellTravelPolicy.Applies(player.LevelId)
                    && (NativeCavesCombatRecovery.SupportsLevel(player.LevelId) || shallowDescent)
                    ? new NativeCavesTravelGuard(protectShallow: shallowDescent) : null;
                cavesGuard?.Observe(main.ObservedSnapshot!, position);
                var pause = NativeJourneySafety.TravelPause.None;
                if (await AcceptanceRouteRecovery.TryAsync(async () => {
                    // Walking continuity is the route tests' concern; the journey needs only the transition.
                    await TravelCathedralRoute(main, routeDirectory, route.WarpId, destination, stopEarly: false,
                        minimumDistinctPositions: 1, distanceBoundedApproachDeadline: true,
                        interrupt: () => {
                            var current = main.ObservedSnapshot!;
                            pause = NativeJourneySafety.ObserveTravel(current, cavesGuard,
                                () => ObserveNativeJourneySafety(main, current, destination: destination));
                            return pause != NativeJourneySafety.TravelPause.None;
                        }, cancelInterruptedTravel: () => CancelNativeCavesRouteAsync(main,
                            pause == NativeJourneySafety.TravelPause.Pack ? cavesGuard : null,
                            stopShallowWalk: pause is NativeJourneySafety.TravelPause.Emergency
                                or NativeJourneySafety.TravelPause.Pack or NativeJourneySafety.TravelPause.Restock));
                    Require(main.ObservedSnapshot!.Players.Single().LevelId == destination,
                        $"The ordinary route did not reach level {destination}.");
                    // An interrupt can finish on the trigger; still perform the healing it requested.
                    await UseNativeHealingPotionIfNeeded(main);
                }, () => ObserveNativeCommandBoundary(main), async failure => {
                    wholePathRejected = main.ObservedCommandResult is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.InvalidTarget };
                    // Healing is a deliberate pause, not evidence that a distant pack blocks the route.
                    routeBlocked = NativeHellTravelPolicy.RouteBlockedAfterInterrupt(player.LevelId,
                        pause == NativeJourneySafety.TravelPause.Heal, main.ObservedCommandResult);
                    cavesEncounter = pause == NativeJourneySafety.TravelPause.Pack ? cavesGuard?.Encounter : null;
                    GD.Print($"Native Warrior travel to L{destination} interrupted on L{main.ObservedSnapshot!.Players.Single().LevelId} "
                        + $"({failure.Message}); clearing and retrying; "
                        + DescribeNativeWarriorSurroundings(main));
                    var interruptedPlayer = main.ObservedSnapshot!.Players.Single();
                    if (NativeCavesCombatRecovery.SupportsLevel(interruptedPlayer.LevelId)
                        && NativePackWithdrawal.NeedsServerStop(interruptedPlayer))
                        await CancelNativeCavesRouteAsync(main, guard: null);
                    else
                        await StopNativeTravelAsync(main);
                    if (pause == NativeJourneySafety.TravelPause.Restock && main.ObservedSnapshot!.Players.Single().LevelId == origin)
                        RequireNativeJourneyReserve(main, NativeJourneySafety.Decision.Restock);
                    // Repeated hits can hold the Warrior out of Stand; the retry's clearing fights them.
                    await WaitForNativeDeepCombatAsync(main, "Native travel action boundary");
                    // Give the interrupted walk's last queued command time to return its receipt.
                    await WaitTicksWhile(main, () => main.ObservedCommandResult?.ClientSequence != main.ObservedLastQueuedSequence, 2);
                })) return;
            } catch (NativeWarriorRetreatException retreat) when (!flee && !shallowReturn
                && main.ObservedSnapshot!.Players.Single().LevelId > 0) {
                var regroupLevel = main.ObservedSnapshot!.Players.Single().LevelId;
                if (!NativeCavesCombatRecovery.SupportsLevel(regroupLevel)) {
                    await RegroupNativeShallowWarriorAsync(main, directory, regroupLevel, retreat.Message);
                    continue;
                }
                GD.Print($"Native deep-floor clearing L{regroupLevel}: {retreat.Message}; retreating to Town to restock.");
                if (NativeHellTravelPolicy.Applies(regroupLevel))
                    await CancelNativeCavesRouteAsync(main, guard: null);
                await nativeCavesCombatRecovery.RestockAsync(regroupLevel,
                    (level, escaping) => TravelNativeWarriorAsync(main, directory, level, escaping),
                    () => VisitNativeWarriorTownAsync(main),
                    () => RetreatNativeWarriorToTownAsync(main, directory), () => RestockViaNativeTownPortalAsync(main));
            }
        }
        throw new InvalidOperationException($"The Warrior could not reach level {destination} within {attempts.Total - 1} attempts "
            + $"({attempts.StalledAttempts} without a kill or a closer approach).");
    }

    /** Already-stopped travel is stopped; reveal and hover can also finish a prior cancellation. */
    /** A far unseen actor can seal a stair throat; approach with visible waypoints before retrying its full native path. */
    private async Task ApproachRejectedNativeWarriorRouteAsync(Main main, uint destination)
    {
        var snapshot = main.ObservedSnapshot!;
        var player = snapshot.Players.Single();
        var geometry = DepthGeometryFromSnapshot(snapshot, player.LevelId);
        var route = geometry.WarpTriggers.SingleOrDefault(value => value.Available && value.TargetLevelId == destination);
        if (route is null) return;
        var door = NativeObjectApproachPath.CathedralStairDoor(snapshot, geometry, route);
        if (door is not null) {
            try {
                await OpenNativeCathedralApproachDoorAsync(main, door, $"L{destination} travel");
                return;
            } catch (NativeObjectApproachUnavailableException) {
                // An unseen actor can cut off the door. Reveal the corridor with the same short walks used for stairs.
                snapshot = main.ObservedSnapshot!;
                player = snapshot.Players.Single();
                if (player.LevelId != geometry.LevelId) return;
                geometry = DepthGeometryFromSnapshot(snapshot, player.LevelId);
            }
        }
        if (NativeObjectApproachPath.RouteWaypoint(snapshot, geometry, door?.PositionX ?? route.TriggerX,
                door?.PositionY ?? route.TriggerY, (x, y) => IsRenderedWorldTileVisible(main, x, y)) is not { } waypoint) return;
        GD.Print($"Native L{player.LevelId} rejected route: revealing the stair approach via ({waypoint.X},{waypoint.Y}) before retrying L{destination}.");
        var sequence = main.ObservedLastQueuedSequence;
        await ClickNativePlayfieldAsync(main, waypoint.X, waypoint.Y, walk: true);
        await Until(() => main.ObservedLastQueuedSequence > sequence, "Native stair approach did not queue its ordinary walk.", 5);
        // A late generated-route step or a held-walk repeat can take sequence + 1; the click's own walk is the last one.
        var walk = main.ObservedLastQueuedSequence;
        if (main.ObservedLastQueuedIntent != Command.IntentOneofCase.MoveRequested) {
            GD.Print($"Native L{player.LevelId} stair approach: the reveal click queued {main.ObservedLastQueuedIntent} at {walk}; retrying travel.");
            await WaitForNativeDeepCombatAsync(main, "Native rejected-route approach", walk);
            return;
        }
        var receipt = await WaitForNativeDeepCombatAsync(main, "Native rejected-route approach", walk);
        Require(receipt is not null && (Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
            || receipt.Status == CommandStatus.Rejected && receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate),
            $"Native stair approach failed: {receipt?.Status}/{receipt?.RejectReason}.");
    }

    private async Task StopNativeTravelAsync(Main main)
    {
        var control = (Button)main.FindChild("CancelTravel", true, false);
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        await AcceptanceControlClick.WhenEnabled(() => !control.Disabled, async () => {
            await RevealControl(sections, 4, control);
            var position = control.GetGlobalRect().GetCenter();
            Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
            await Frame();
        }, async () => {
            var position = control.GetGlobalRect().GetCenter();
            Input.ParseInputEvent(new InputEventMouseButton {
                ButtonIndex = MouseButton.Left, Position = position, GlobalPosition = position, Pressed = true,
            });
            try { await Frame(); }
            finally {
                Input.ParseInputEvent(new InputEventMouseButton {
                    ButtonIndex = MouseButton.Left, Position = position, GlobalPosition = position, Pressed = false,
                });
            }
            await Frame();
        });
        if (NativeCavesCombatRecovery.SupportsLevel(main.ObservedSnapshot!.Players.Single().LevelId))
            await WaitForNativeDeepCombatAsync(main, "Interrupted native Warrior travel did not stop", reached: _ => control.Disabled, seconds: 15);
        else
            await Until(() => control.Disabled, "Interrupted native Warrior travel did not stop.", 15);
    }

    /**
     * Catacombs doors (native 42/43) close off rooms such as L5's warp-up; until the route's
     * trigger is reachable, the Warrior opens the closed door it reaches nearest the trigger.
     */
    private async Task OpenNativeWarriorCatacombsDoorsAsync(Main main, uint destination)
    {
        var refusals = new Dictionary<uint, int>();
        for (var opened = 0; opened < NativeWarriorTravelAttempts; opened++) {
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            var geometry = DepthGeometryFromSnapshot(snapshot, player.LevelId);
            // A walk interrupted on its trigger can arrive while clearing.
            if (player.LevelId == destination
                || geometry.WarpTriggers.SingleOrDefault(item => item.Available && item.TargetLevelId == destination) is not { } route)
                return;
            var reach = NativeWarriorReach(geometry, player, route.TriggerX, route.TriggerY);
            if (reach.Contains((route.TriggerX, route.TriggerY)))
                return;
            var door = snapshot.Objects
                .Where(item => item.LevelId == player.LevelId && item.NativeObjectId is 42 or 43 or 74 or 75 && !item.MissilePassable
                    && refusals.GetValueOrDefault(item.EntityId) < 3
                    && reach.Any(cell => Math.Abs(cell.X - item.PositionX) + Math.Abs(cell.Y - item.PositionY) == 1))
                .OrderBy(item => NativeDistance(item.PositionX, item.PositionY, route.TriggerX, route.TriggerY))
                .ThenBy(item => item.EntityId).FirstOrDefault();
            // The route planner decides what remains; a door is opened only while one stands in reach.
            if (door is null)
                return;
            try {
                // Clearing can fail too when monsters crowd the door; both retry with the next plan.
                await ClearNativeWarriorThreatsAsync(main, player.LevelId);
                await MoveAdjacentToNativePosition(main, current => current.Objects.Single(item => item.EntityId == door.EntityId),
                    NativeWarriorDoorObstruction(main, player.LevelId));
            } catch (InvalidOperationException failure) when (main.ObservedSnapshot!.Players.Single() is { Life: > 0 } alive
                && alive.LevelId == player.LevelId) {
                // A monster stepped into the walk or kept hitting the Warrior; fight it and plan again.
                GD.Print($"Native Warrior door approach interrupted ({failure.Message[..Math.Min(failure.Message.Length, 120)]}); "
                    + DescribeNativeWarriorSurroundings(main) + $"; mode={alive.CombatMode}; action={alive.CurrentAction}; "
                    + $"walkPending={alive.NativeWalkPathPending}; pending={main.ObservedPendingCommandCount}; "
                    + $"queued={main.ObservedLastQueuedSequence}; result={main.ObservedCommandResult?.ClientSequence}/"
                    + $"{main.ObservedCommandResult?.Status}/{main.ObservedCommandResult?.RejectReason}");
                await SettleInterruptedNativeDoorApproachAsync(main);
                await UseNativeHealingPotionIfNeeded(main);
                continue;
            }
            try {
                await OperateNativeWarriorCatacombsDoorAsync(main, door);
            } catch (InvalidOperationException refused) when (main.ObservedSnapshot!.Players.Single() is { Life: > 0 } alive
                && alive.LevelId == player.LevelId) {
                // A hit or a monster in the doorway can refuse the operate; retry it, then skip it.
                refusals[door.EntityId] = refusals.GetValueOrDefault(door.EntityId) + 1;
                GD.Print($"Native Warrior door {door.EntityId} refused ({refused.Message[..Math.Min(refused.Message.Length, 120)]}); "
                    + DescribeNativeWarriorSurroundings(main));
                if (NativeCavesCombatRecovery.SupportsLevel(player.LevelId))
                    await WaitForNativeDeepCombatAsync(main, "The refused native Caves/Hell door operate did not settle", seconds: 15);
                else
                    await Until(() => Settled(main) || main.ObservedSnapshot!.Players.Single().Life <= 0,
                        "The refused native Catacombs door operate did not settle.", 15);
                continue;
            }
            GD.Print($"Native Warrior opened Catacombs door {door.EntityId} at ({door.PositionX},{door.PositionY}) toward L{destination}");
        }
        throw new InvalidOperationException($"The Warrior opened {NativeWarriorTravelAttempts} Catacombs doors without reaching the L{destination} route.");
    }

    /**
     * An approach can fail on a snapshot that frames have not refreshed, so a retry needs a frame
     * and the interrupted walk's end; without them every retry fails on the same snapshot.
     */
    private async Task SettleInterruptedNativeDoorApproachAsync(Main main)
    {
        await Frame();
        if (NativeCavesCombatRecovery.SupportsLevel(main.ObservedSnapshot!.Players.Single().LevelId))
            await WaitForNativeDeepCombatAsync(main, "Interrupted native door approach", seconds: 2);
        else
            await WaitTicksWhile(main, () => !NativeWalkBoundarySettled(main) && main.ObservedSnapshot!.Players.Single().Life > 0, 2);
    }

    /**
     * A door walk is blocked by monsters on its path: fight those nearby, then the nearest one, and
     * stop after a bounded number of tries rather than waiting on a monster that never moves.
     */
    private Func<bool, Task<bool>> NativeWarriorDoorObstruction(Main main, uint levelId)
    {
        var tries = 0;
        return async blocked => {
            if (!blocked)
                return false;
            Require(++tries <= NativeWarriorDoorObstructionTries,
                $"The Warrior's L{levelId} door walk stayed blocked; " + DescribeNativeWarriorSurroundings(main));
            var startTick = main.ObservedSnapshot!.Tick;
            await UseNativeHealingPotionIfNeeded(main);
            await ClearNativeWarriorThreatsAsync(main, levelId);
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            var nearest = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && monster.LevelId == levelId
                    && !monster.SneakHidden)
                .OrderBy(monster => NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY))
                .ThenBy(monster => monster.EntityId).FirstOrDefault();
            if (nearest is null)
                return false;
            try {
                await AttackNativeWarriorTargetAsync(main, levelId, nearest.EntityId, NativeWarriorAttacksPerFloor / 4);
            } catch (NativeWarriorRetreatException) {
                await UseNativeHealingPotionIfNeeded(main);
            }
            // Nothing could act: let the world run until the blocking monsters move or reach the Warrior.
            var waitLife = main.ObservedSnapshot!.Players.Single().Life;
            var waitTick = main.ObservedSnapshot!.Tick;
            for (var frame = 0; frame < 240 && main.ObservedSnapshot!.Tick < Math.Max(startTick + 40, waitTick + 10); frame++) {
                var current = main.ObservedSnapshot!;
                var warrior = current.Players.Single();
                if (warrior.Life < waitLife || current.Tick >= waitTick + 10 && current.Monsters.Any(monster => monster.Alive && !monster.IsPlayerMinion
                        && monster.LevelId == levelId
                        && NativeDistance(warrior.PositionX, warrior.PositionY, monster.PositionX, monster.PositionY) <= 1))
                    break;
                await Frame();
            }
            return true;
        };
    }

    private async Task<NativeCatacombsDoorTrapObservation.Opened> OperateNativeWarriorCatacombsDoorAsync(Main main, ObjectSnapshot door)
    {
        await PrepareNativeObjectAsync(main, "Before operating a native Catacombs door");
        var baseline = new NativeCatacombsDoorTrapObservation.Opening(main.ObservedSnapshot!, door.EntityId);
        if (nativeCatacombsRequiredDoor?.Matches(door) == true) {
            nativeCatacombsRequiredDoorEntity = door.EntityId;
            nativeCatacombsRequiredDoorFiring = null;
        }
        var sequence = main.ObservedCommandResult?.ClientSequence ?? 0;
        await ClickWorld(main, door.PositionX, door.PositionY);
        await AcceptedObjectOperationAndSettled(main, sequence, door.EntityId, "Operate a native Catacombs door");
        var operatedTick = main.ObservedCommandResult!.AppliedTick;
        var opening = new NativeCatacombsDoorTrapObservation.Opened(baseline, operatedTick,
            checked(operatedTick + 5UL * (main.ObservedIdentity?.TickRateHz ?? 20)));
        await Until(() => main.ObservedSnapshot!.Objects.Single(item => item.EntityId == door.EntityId).MissilePassable,
            $"Native Catacombs door {door.EntityId} did not open.", 5);
        try {
            await Until(() => main.ObservedNativeObjectDrawing.Any(item => item.EntityId == door.EntityId && item.NativeArt),
                $"Opened native Catacombs door {door.EntityId} was not drawn with native art.", 5);
        } catch (InvalidOperationException failure) {
            var state = main.ObservedSnapshot!.Objects.Single(item => item.EntityId == door.EntityId);
            var hero = main.ObservedSnapshot!.Players.Single();
            var draws = main.ObservedNativeObjectDrawing;
            var draw = draws.LastOrDefault(item => item.EntityId == door.EntityId);
            throw new InvalidOperationException($"{failure.Message} Door {state}; hero at ({hero.PositionX},{hero.PositionY}) L{hero.LevelId}, "
                + $"light {hero.LightRadius}, life {hero.Life}; {draws.Count} objects drawn; "
                + (draw is null ? "this door was not submitted." : $"fallback: {draw.Diagnostic}"), failure);
        }
        nativeWarriorCatacombsDoorDraws++;
        await Until(() => main.ObservedSnapshot!.Tick > operatedTick,
            "The opened Catacombs door did not receive its native object tick.", 5);
        if (door.TrapArmed) {
            await Until(() => !main.ObservedSnapshot!.Objects.Single(item => item.EntityId == door.EntityId).TrapArmed,
                "The opened native Catacombs door did not consume its linked trap.");
        }
        if (opening.Find(main.ObservedSnapshot!) is { } firing) RecordNativeCatacombsDoorFiring(firing);
        return opening;
    }

    /**
     * L5-L8 kill search: opens the closed Catacombs door nearest the Warrior within its walking reach,
     * preferring doors without a pack behind them (several attackers stun-lock a lone Warrior, as native
     * hit recovery does). An approach a monster interrupts is retried a few times before that door is given up.
     */
    private async Task<bool> OpenNearestNativeWarriorCatacombsDoorAsync(Main main, uint levelId, HashSet<uint> operated,
        Dictionary<uint, int> approaches)
    {
        var snapshot = main.ObservedSnapshot!;
        var player = snapshot.Players.Single();
        var reach = NativeWarriorReach(DepthGeometryFromSnapshot(snapshot, levelId), player, -1, -1);
        var door = snapshot.Objects
            .Where(item => item.LevelId == levelId && item.NativeObjectId is 42 or 43 or 74 or 75 && !item.MissilePassable
                && !operated.Contains(item.EntityId)
                && reach.Any(cell => Math.Abs(cell.X - item.PositionX) + Math.Abs(cell.Y - item.PositionY) == 1))
            .OrderBy(item => snapshot.Monsters.Count(monster => monster.Alive && !monster.IsPlayerMinion
                    && monster.LevelId == levelId
                    && NativeDistance(item.PositionX, item.PositionY, monster.PositionX, monster.PositionY) <= NativeWarriorPackRadius)
                >= NativeWarriorPackSize ? 1 : 0)
            .ThenBy(item => NativeDistance(player.PositionX, player.PositionY, item.PositionX, item.PositionY))
            .ThenBy(item => item.EntityId).FirstOrDefault();
        if (door is null)
            return false;
        var attempts = approaches[door.EntityId] = approaches.GetValueOrDefault(door.EntityId) + 1;
        if (attempts >= NativeWarriorDoorApproachAttempts)
            operated.Add(door.EntityId);
        try {
            await MoveAdjacentToNativePosition(main, current => current.Objects.Single(item => item.EntityId == door.EntityId),
                NativeWarriorDoorObstruction(main, levelId));
        } catch (InvalidOperationException failure) {
            GD.Print($"Native Warrior L{levelId} door approach interrupted ({failure.Message[..Math.Min(failure.Message.Length, 120)]}); "
                + DescribeNativeWarriorSurroundings(main) + $"; mode={main.ObservedSnapshot!.Players.Single().CombatMode}; "
                + $"pending={main.ObservedPendingCommandCount}; queued={main.ObservedLastQueuedSequence}; "
                + $"result={main.ObservedCommandResult?.ClientSequence}/{main.ObservedCommandResult?.Status}");
            if (main.ObservedSnapshot!.Players.Single() is not { Life: > 0 } alive || alive.LevelId != levelId)
                throw;
            // Monsters pouring through an opened door block the walk; the kill loop fights them (and may retreat).
            await SettleInterruptedNativeDoorApproachAsync(main);
            await UseNativeHealingPotionIfNeeded(main);
            return true;
        }
        operated.Add(door.EntityId);
        try {
            await OperateNativeWarriorCatacombsDoorAsync(main, door);
        } catch (InvalidOperationException failure) when (main.ObservedSnapshot!.Players.Single() is { Life: > 0 } alive
            && alive.LevelId == levelId) {
            // The server refuses some door operations (for example an occupied doorway); try another door.
            GD.Print($"Native Warrior L{levelId} door {door.EntityId} refused ({failure.Message[..Math.Min(failure.Message.Length, 120)]}); "
                + DescribeNativeWarriorSurroundings(main));
            return true;
        }
        GD.Print($"Native Warrior opened L{levelId} Catacombs door {door.EntityId} to reach a monster");
        return true;
    }

    /** Cardinal walking reach over the projected blocked cells; the goal trigger counts as reached. */
    private static HashSet<(int X, int Y)> NativeWarriorReach(LevelGeometrySnapshot geometry, PlayerSnapshot player, int goalX, int goalY)
    {
        var blocked = geometry.BlockedCells.Concat(geometry.StaticObjectBlockedCells).ToHashSet();
        var reach = new HashSet<(int X, int Y)> { (player.PositionX, player.PositionY) };
        var queue = new Queue<(int X, int Y)>(reach);
        while (queue.TryDequeue(out var cell)) {
            if (cell == (goalX, goalY))
                continue;
            foreach (var offset in CardinalOffsets) {
                var next = (X: cell.X + offset.X, Y: cell.Y + offset.Y);
                if ((uint)next.X >= geometry.Width || (uint)next.Y >= geometry.Height
                    || blocked.Contains(next.Y * (int)geometry.Width + next.X)
                    || next != (goalX, goalY) && geometry.WarpTriggers.Any(trigger => (trigger.TriggerX, trigger.TriggerY) == next)
                    || !reach.Add(next))
                    continue;
                queue.Enqueue(next);
            }
        }
        return reach;
    }

    private static string DescribeNativeWarriorSurroundings(Main main)
    {
        var snapshot = main.ObservedSnapshot!;
        var player = snapshot.Players.Single();
        return $"life {player.Life}/{player.LifeMaximum} at ({player.PositionX},{player.PositionY}) potions {NativeHealingSupply(player)}; nearby ["
            + string.Join("; ", snapshot.Monsters.Where(monster => monster.Alive && monster.LevelId == player.LevelId
                    && NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 8)
                .Select(monster => $"{monster.EntityId}:type{monster.MonsterId}/native{monster.NativeMonsterType}:({monster.PositionX},{monster.PositionY}):hp{monster.HitPoints}"))
            + "]";
    }

    /** Bounded cleanup of nearby attackers or the observed actor blocking the requested route. */
    private async Task ClearNativeWarriorThreatsAsync(Main main, uint levelId, uint? preferredThreat = null,
        bool adjacentOnly = false, int killLimit = 12, int attackLimit = NativeWarriorAttacksPerFloor)
    {
        RequireNativeHellEscapeReserve(main);
        var skipped = new HashSet<uint>();
        var initial = main.ObservedSnapshot!.Players.Single();
        var cavesBudget = NativeCavesCombatRecovery.SupportsLevel(levelId)
            ? nativeCavesCombatRecovery.ClearingBudget(main.ObservedSnapshot!, initial, NativeHealingSupply(initial)) : null;
        for (var kills = 0; kills < killLimit; kills++) {
            await CheckNativeJourneySafetyAsync(main);
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            // Fighting can step onto stairs; the caller's travel loop takes the Warrior back.
            if (player.LevelId != levelId)
                return;
            // A click on a quest talker speaks instead of attacking; never choose one as a threat.
            var threat = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && monster.LevelId == levelId
                    && monster.DialogueMessageId == 0 && !skipped.Contains(monster.EntityId)
                    && !NativeMeleePursuit.IsOpenGroundCaster(monster, player, DepthGeometryFromSnapshot(snapshot, player.LevelId))
                    && (NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= (adjacentOnly ? 1 : 4)
                        || !adjacentOnly && monster.EntityId == preferredThreat
                            && NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 10))
                .OrderBy(monster => monster.EntityId == preferredThreat ? 0 : 1)
                .ThenBy(monster => NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY))
                .ThenBy(monster => monster.EntityId).FirstOrDefault();
            if (threat is null || skipped.Contains(threat.EntityId))
                return;
            uint? killed;
            try {
                (killed, _) = await AttackNativeWarriorTargetAsync(main, levelId, threat.EntityId, attackLimit,
                    reserve: cavesBudget is null ? 0 : 2, cavesBudget: cavesBudget, adjacentOnly: adjacentOnly);
            } catch (InvalidOperationException) when (main.ObservedSnapshot!.Players.Single() is { Life: > 0 } alive
                && alive.LevelId != levelId) {
                return;
            } catch (NativeWarriorRetreatException) when (cavesBudget is null && nativeWarriorTiming is null && !nativeShallowQuest) {
                // The older class journey uses its own recovery. Section journeys regroup before spending their reserve.
                if (NativeHealingSupply(main.ObservedSnapshot!.Players.Single()) == 0)
                    return;
                await UseNativeHealingPotionIfNeeded(main);
                continue;
            }
            if (killed is null)
                skipped.Add(threat.EntityId);
        }
    }

    /** One generated kill that earns XP on the current floor. */
    private async Task<NativeWarriorFloor> DefeatNativeWarriorFloorAsync(Main main, string directory, uint levelId)
    {
        using var timed = NativeWarriorStep("fight", $"L{levelId}");
        using var objective = nativeJourneySafety.ProtectShallowReserve();
        var retreats = 0;
        var experienceBefore = main.ObservedSnapshot!.Players.Single().Experience;
        var attacks = 0;
        var searchesWithoutSwings = 0;
        var doors = new HashSet<uint>();
        var doorEvidence = new List<NativeDoorOperationEvidence>();
        var doorCommands = new Dictionary<uint, int>();
        var work = new NativeCombatWorkBudget();
        var pursuit = new NativeMeleePursuit(main.ObservedIdentity?.TickRateHz ?? 20, exploreShallow: true);
        while (attacks < NativeWarriorAttacksPerFloor) {
            try {
                await CheckNativeJourneySafetyAsync(main, NativeWarriorPotionReserveOn(levelId));
                MonsterSnapshot target;
                try {
                    target = await FindNativeClassTargetAsync(main, ranged: false, levelId, NativeWarriorSearchMoves, meleePursuit: pursuit);
                } catch (InvalidOperationException exception) when (exception is not NativeMeleeChaseBudgetException and not NativeWarriorRetreatException && main.ObservedSnapshot!.Players.Single().Life > 0
                    && doors.Count < NativeWarriorDoorOperations) {
                    // Every nearby monster is behind a closed door: open the nearest reachable one and search again.
                    if (levelId >= NativeWarriorTownWarpDepth) {
                        await ClearNativeWarriorThreatsAsync(main, levelId);
                        await UseNativeHealingPotionIfNeeded(main);
                        if (!await OpenNearestNativeWarriorCatacombsDoorAsync(main, levelId, doors, doorCommands))
                            throw;
                        continue;
                    }
                    var opened = doors.Count;
                    do {
                        await ClearNativeWarriorThreatsAsync(main, levelId);
                        await UseNativeHealingPotionIfNeeded(main);
                    } while (doors.Count == opened && await AdvanceTowardReachableNativeDoor(main, doorCommands, doors, doorEvidence, work));
                    if (doors.Count == opened)
                        throw;
                    GD.Print($"Native Warrior opened L{levelId} door {doorEvidence[^1].EntityId} to reach a monster");
                    continue;
                }
                uint? killed;
                int used;
                (killed, used) = await AttackNativeWarriorTargetAsync(main, levelId, target.EntityId, NativeWarriorAttacksPerFloor - attacks,
                    NativeWarriorPotionReserveOn(levelId), pursuit);
                attacks += used;
                searchesWithoutSwings = used == 0 ? searchesWithoutSwings + 1 : 0;
                if (searchesWithoutSwings >= NativeWarriorTargetApproaches)
                    throw new NativeMeleeChaseBudgetException($"Native L{levelId} combat submitted no swing after {searchesWithoutSwings} target searches.");
                var player = main.ObservedSnapshot!.Players.Single();
                if (killed is { } monster && player.Experience > experienceBefore)
                    return new(levelId, string.Empty, monster, experienceBefore, player.Experience, attacks);
            } catch (NativeWarriorRetreatException retreat) when (retreats < NativeWarriorRetreats) {
                retreats++;
                var departedForTown = main.ObservedSnapshot!.Tick;
                if (NativeCavesCombatRecovery.SupportsLevel(levelId)) {
                    GD.Print($"Native deep floor L{levelId}: {retreat.Message}; regrouping with escape supplies.");
                    await CancelNativeCavesRouteAsync(main, guard: null);
                    await nativeCavesCombatRecovery.RestockAsync(levelId,
                        (level, escaping) => TravelNativeWarriorAsync(main, directory, level, escaping),
                        () => VisitNativeWarriorTownAsync(main),
                    () => RetreatNativeWarriorToTownAsync(main, directory), () => RestockViaNativeTownPortalAsync(main));
                    pursuit.ResumeAfterTown(departedForTown, main.ObservedSnapshot!.Tick);
                    continue;
                }
                await RegroupNativeShallowWarriorAsync(main, directory, levelId, retreat.Message);
                pursuit.ResumeAfterTown(departedForTown, main.ObservedSnapshot!.Tick);
                continue;
            }
        }
        throw new InvalidOperationException($"The Warrior earned no L{levelId} kill within {NativeWarriorAttacksPerFloor} attacks.");
    }

    /**
     * Ordinary primary-click melee: strike the weakest monster already adjacent (the ones
     * hitting the Warrior), and otherwise close in on the target. In melee below 60% life with
     * only `reserve` potions left (kept undrunk for the walk out), or below 70% surrounded by three
     * or more attackers, it throws NativeWarriorRetreatException. Returns the
     * first attacked monster that dies, or null when the target escapes, is unreachable, or the
     * budget ends.
     */
    private async Task<(uint? Killed, int Attacks)> AttackNativeWarriorTargetAsync(Main main, uint levelId, uint targetId, int budget,
        int reserve = 0, NativeMeleePursuit? pursuit = null, NativeCavesCombatBudget? cavesBudget = null, bool adjacentOnly = false)
    {
        pursuit ??= new NativeMeleePursuit(main.ObservedIdentity?.TickRateHz ?? 20, targetId,
            exploreShallow: nativeWarriorTiming is not null);
        var attacks = 0;
        var approaches = 0;
        var attacked = new HashSet<uint>();
        var refusedAims = new NativeMeleePursuit.AttackRefusals();
        var swings = new List<string>();
        // True while the hero still swings but another swing may already be clicked; anything else waits for Stand.
        var swingReady = false;
        ulong NextCommandTick() => main.ObservedSuggestedCommandTick ?? main.ObservedSnapshot!.Tick;
        async Task FinishSwingAsync()
        {
            swingReady = false;
            await WaitForNativeDeepCombatAsync(main, "Native Warrior swing recovery", seconds: 30, reserve: reserve, adjacentOnly: adjacentOnly);
        }
        // Approaches are bounded so a fading, retreating or unreachable monster cannot hold the loop.
        while (attacks < budget && approaches < NativeWarriorTargetApproaches) {
            if (swingReady && !NativeMeleePursuit.CanRepeatSwing(main.ObservedSnapshot!, attacked, NextCommandTick())) await FinishSwingAsync();
            var checkedSequence = main.ObservedLastQueuedSequence;
            await CheckNativeJourneySafetyAsync(main, reserve, adjacentOnly: adjacentOnly);
            if (main.ObservedLastQueuedSequence != checkedSequence) continue;
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            Require(player.Life > 0, $"The Warrior died on L{levelId} during combat; last swings [{string.Join("; ", swings.TakeLast(12))}]; "
                + $"nearby [{string.Join("; ", snapshot.Monsters.Where(monster => monster.Alive && monster.LevelId == levelId
                    && NativeDistance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 3)
                    .Select(monster => $"{monster.EntityId}:type{monster.MonsterId}:lvl{monster.MonsterLevel}:hp{monster.HitPoints}/{monster.MaxHitPoints}:ac{monster.ArmorClass}:dmg{monster.AttackDamage}"))}].");
            Require(player.LevelId == levelId, $"The Warrior left L{levelId} during combat.");
            if (cavesBudget?.Exhausted(snapshot, NativeHealingSupply(player)) == true)
                throw new NativeWarriorRetreatException($"no deep-floor damage or kill after spending {cavesBudget.Spent} potions; "
                    + DescribeNativeWarriorSurroundings(main));
            if (snapshot.Corpses.FirstOrDefault(corpse => attacked.Contains(corpse.EntityId)) is { } corpse) {
                await FinishSwingAsync(); // The caller loots or walks next, so the hero must stand.
                return (corpse.EntityId, attacks);
            }
            var adjacentMonsters = snapshot.Monsters.Where(monster =>
                NativeMeleePursuit.CanClickAttack(snapshot, player, monster));
            // Focus the weakest attacker so a pack loses members before its regeneration catches up.
            MonsterSnapshot? adjacent;
            if (adjacentOnly && NativeCavesCombatRecovery.SupportsLevel(levelId))
                adjacent = NativeCavesExitDefense.FocusedTarget(snapshot, player, targetId);
            else if (NativeCavesCombatRecovery.SupportsLevel(levelId)) {
                // A transient out-of-range refusal must not blacklist a wounded Gargoyle.
                var planned = PlanNativeMeleePursuit(main, snapshot, player, pursuit);
                adjacent = planned is { Attack: true } ? planned.Target : null;
                if (planned is not null) targetId = planned.Target.EntityId;
            } else
                adjacent = adjacentMonsters.Where(monster => refusedAims.CanRetry(player, monster)
                        && (!adjacentOnly || NativeCavesExitDefense.FocusedTarget(snapshot, player, monster.EntityId) is not null))
                    .OrderBy(monster => adjacentOnly && monster.Moving).ThenBy(monster => monster.HitPointsQ6)
                    .ThenBy(monster => monster.EntityId == targetId ? 0 : 1).ThenBy(monster => monster.EntityId).FirstOrDefault();
            if (adjacent is not null && !refusedAims.CanRetry(player, adjacent)) adjacent = null;
            if (adjacent is null && swingReady) {
                await FinishSwingAsync();
                continue;
            }
            if (adjacent is null) {
                if (adjacentOnly) return (null, attacks);
                var target = snapshot.Monsters.SingleOrDefault(monster => monster.EntityId == targetId && monster.Alive);
                if (target is null || !refusedAims.CanRetry(player, target)
                    && NativeMeleePursuit.CanClickAttack(snapshot, player, target))
                    return (null, attacks);
                approaches++;
                MonsterSnapshot approached;
                try {
                    approached = await FindNativeClassTargetAsync(main, ranged: false, levelId, requiredTarget: targetId, meleePursuit: pursuit);
                } catch (InvalidOperationException failure) when (failure is not NativeWarriorRetreatException
                    && main.ObservedSnapshot!.Players.Single().Life > 0) {
                    GD.Print($"Native L{levelId} target {targetId} pursuit ended after {attacks} attacks: {failure.Message}");
                    return (null, attacks); // Not reachable from here (for example behind a wall).
                }
                targetId = approached.EntityId;
                continue;
            }
            await PrepareNativeDepthWorldInputAsync(main);
            await RequireNativeMonsterArtBeforeClickAsync(main, adjacent.PositionX, adjacent.PositionY);
            var aiming = main.ObservedSnapshot!;
            var attacker = aiming.Players.Single();
            if (NativeMeleePursuit.RefreshAttackAim(aiming, attacker, adjacent.EntityId) is not { } aimed
                || !refusedAims.CanRetry(attacker, aimed)) {
                approaches++;
                continue;
            }
            Require(!main.ObservedSpellSourceArmed && attacker.HeldItem is null
                && main.GetChildren().OfType<HudPresentation>().Single().SelectedItemReference is null,
                "Native melee requires the ordinary primary pointer and empty hands.");
            var sequence = main.ObservedLastQueuedSequence;
            var intent = checked(NativeLastQueuedSequence(main) + 1);
            PressWorldClick(main, aimed.PositionX, aimed.PositionY, MouseButton.Left);
            await Frame();
            await Frame();
            // A monster that stepped off the clicked tile yields no attack command; re-observe and retry.
            for (var frame = 0; frame < 3 && main.ObservedLastQueuedSequence == sequence; frame++)
                await Frame();
            if (main.ObservedLastQueuedSequence == sequence) {
                refusedAims.Record(attacker, aimed);
                approaches++;
                continue;
            }
            Require(main.ObservedLastQueuedIntent == Command.IntentOneofCase.AttackRequested,
                $"The native melee click queued {main.ObservedLastQueuedIntent}.");
            attacks++;
            attacked.Add(aimed.EntityId);
            const string receiptFailure = "Native Warrior melee did not reach its authoritative receipt.";
            var clickTick = main.ObservedSnapshot!.Tick;
            var clickClock = System.Diagnostics.Stopwatch.StartNew();
            CommandResult? attackReceipt = null;
            try {
                // Once a snapshot shows the hit, click as soon as that command would apply at the server's repeat
                // boundary (ReadyTick), instead of waiting for a later snapshot to show Stand.
                attackReceipt = await WaitForNativeDeepCombatAsync(main, receiptFailure, intent,
                    reached: current => NativeMeleePursuit.SwingComplete(current, attacked, NextCommandTick()), seconds: 30, reserve: reserve, adjacentOnly: adjacentOnly,
                    returnOnRejection: true, afterHealing: () => {
                        if (cavesBudget?.Exhausted(main.ObservedSnapshot!, NativeHealingSupply(main.ObservedSnapshot!.Players.Single())) == true)
                            throw new NativeWarriorRetreatException($"no deep-floor damage or kill after spending {cavesBudget.Spent} potions; "
                                + DescribeNativeWarriorSurroundings(main));
                    });
            } catch (InvalidOperationException exception) when (exception.Message == receiptFailure) {
                var last = main.ObservedCommandResult;
                throw new InvalidOperationException($"{receiptFailure} Clicked at tick {clickTick}; now tick {main.ObservedSnapshot!.Tick} "
                    + $"after {clickClock.Elapsed.TotalSeconds:0.0}s at {main.ObservedIdentity?.TickRateHz} Hz; queued {main.ObservedLastQueuedSequence} "
                    + $"pending {main.ObservedPendingCommandCount}; next command tick {main.ObservedSuggestedCommandTick} (round trip {main.ObservedRoundTripMilliseconds:0} ms); last receipt "
                    + $"{last?.ClientSequence}/{last?.AppliedTick}/{last?.Status}/{last?.RejectReason}.", exception);
            }
            var receipt = attackReceipt ?? main.ObservedCommandResult!;
            var after = main.ObservedSnapshot!;
            swingReady = NativeMeleePursuit.SwingReady(after.Players.Single(), NextCommandTick());
            swings.Add($"{aimed.EntityId}:hp{aimed.HitPoints}->{after.Monsters.SingleOrDefault(monster => monster.EntityId == aimed.EntityId)?.HitPoints}"
                + $":{receipt.Status}/{receipt.RejectReason}:life{after.Players.Single().Life}");
            // A live monster can move or recover before the clocked attack applies; re-observe and retry.
            if (Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
                && receipt.AppliedTick >= snapshot.Tick)
                nativeWarriorTiming?.Reaction(receipt.AppliedTick - snapshot.Tick);
            // A clocked swing that reaches the host after its tick changes nothing, and a resend
            // of it returns the same refusal as a duplicate; swing again.
            if (receipt.RejectReason == CommandRejectReason.TooLate)
                continue;
            if (!Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)) {
                Require(receipt.Status == CommandStatus.Rejected
                    && receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget,
                    $"Unexpected native Warrior attack refusal: {receipt.Status}/{receipt.RejectReason}.");
                if (receipt.RejectReason == CommandRejectReason.InvalidTarget) refusedAims.Record(attacker, aimed);
            }
        }
        if (swingReady) await FinishSwingAsync();
        return (null, attacks);
    }

    private static void VerifyNativeWarriorRetention(Main main, NativeWarriorDepthCheckpoint expected)
    {
        var snapshot = main.ObservedSnapshot!;
        NativeCatacombsChestStage.VerifyAvailability(expected.Floors.Last().LevelId,
            System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CATACOMBS_SEED"), expected.Objects?.ChestEntity > 0, expected.StartDepth);
        NativeDepthResumeEvidence.Verify(NativeWarriorRequiresShrine, expected.Shrine is not null,
            NativeWarriorRequiresTrappedDoor, expected.Objects?.DoorEntity ?? 0,
            expected.Objects?.DoorTrapSource ?? 0, expected.Objects?.DoorTrapTick ?? 0);
        NativeDepthResumeEvidence.VerifyThemeObject(NativeWarriorRequiresThemeObject, expected.ThemeObject is not null);
        var sarcophagus = expected.TrappedSarcophagus;
        NativeDepthResumeEvidence.VerifyTrappedSarcophagus(NativeWarriorRequiresTrappedSarcophagus, sarcophagus is not null,
            sarcophagus?.Level ?? 0, sarcophagus?.Entity ?? 0, sarcophagus?.TrapSource ?? 0,
            sarcophagus?.OpeningTick ?? 0, sarcophagus?.FiringTick ?? 0,
            sarcophagus is not null && (sarcophagus.Drops?.Length ?? 0) + (sarcophagus.Skeletons?.Length ?? 0) > 0);
        if (sarcophagus is not null && LevelScopedSnapshotEvidence.IncludesLevel(snapshot, sarcophagus.Level))
            NativeTrappedSarcophagusJourneyEvidence.VerifyRetained(snapshot, sarcophagus);
        if (expected.ThemeObject is not null) VerifyNativeThemeObjectRetention(snapshot, expected.ThemeObject);
        if (expected.Objects is not null)
            VerifyNativeCatacombsObjects(snapshot, expected.Objects);
        if (expected.Shrine is not null) VerifyNativeShrineRetention(snapshot, expected.Shrine);
        Require(expected.StartDepth == NativeWarriorFirstFloor && expected.Floors.Length > 0,
            "The depth checkpoint belongs to a different section or omitted its floors.");
        NativeDepthJourneySection.VerifyFloors(expected.StartDepth, expected.Floors.Last().LevelId,
            expected.Floors.Select(floor => floor.LevelId).ToArray());
        foreach (var floor in expected.Floors) {
            Require(HashProto(DepthGeometry(main, floor.LevelId)) == floor.GeometryHash,
                $"Retained native floor {floor.LevelId} changed its generated geometry or door state.");
            if (floor.LevelId > NativeWarriorFoughtFloor || floor.LevelId < NativeWarriorFirstFightFloor) {
                Require(floor.MonsterEntityId == 0, $"Traversed native floor {floor.LevelId} recorded a kill.");
                continue;
            }
            Require(floor.ExperienceAfter > floor.ExperienceBefore, $"Retained L{floor.LevelId} omitted its combat XP proof.");
            if (!LevelScopedSnapshotEvidence.IncludesLevel(snapshot, floor.LevelId)) continue;
            Require(snapshot.Corpses.Count(corpse => corpse.EntityId == floor.MonsterEntityId && corpse.LevelId == floor.LevelId) == 1
                && !snapshot.Monsters.Any(monster => monster.EntityId == floor.MonsterEntityId && monster.Alive),
                $"Retained native floor {floor.LevelId} revived or lost its combat corpse {floor.MonsterEntityId}.");
        }
    }
}
