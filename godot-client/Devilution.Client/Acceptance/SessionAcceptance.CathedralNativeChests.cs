using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using Google.Protobuf;

namespace Devilution.Client.Acceptance;

/** Resumes a passed native Town cohort, opens ordinary Cathedral chests, then proves cold retention. */
public partial class SessionAcceptance
{
    private async Task VerifyCathedralNativeChestsAsync(
        Main main,
        string directory,
        string phase,
        bool visible,
        Evidence? previous)
    {
        var profilePath = System.Environment.GetEnvironmentVariable("GODEVILUTION_CATHEDRAL_NATIVE_PROFILE");
        Require(!string.IsNullOrWhiteSpace(profilePath) && System.IO.File.Exists(profilePath),
            "Native chest acceptance requires the pinned native Cathedral profile.");
        using var profileDocument = JsonDocument.Parse(System.IO.File.ReadAllText(profilePath!));
        var profile = profileDocument.RootElement;
        Require(profile.GetProperty("adapterId").GetString() == "devilution.diablo.cathedral-native-population.v1"
            && profile.GetProperty("nativePopulation").GetBoolean()
            && !profile.GetProperty("nativePopulationClaim").GetBoolean()
            && profile.GetProperty("populationPolicy").GetString() == "original-diablo-single-player-normal-rogue-l1-main",
            "The selected profile is not the pinned, non-claimed native L1 population.");
        var identity = main.ObservedIdentity
            ?? throw new InvalidDataException("Native chest acceptance has no admitted server identity.");
        var rulesetHash = identity.RulesetIdentityHash
            ?? throw new InvalidDataException("Native chest acceptance has no admitted ruleset identity.");
        var previousEvidence = previous
            ?? throw new InvalidDataException("Native chest acceptance requires its prior checkpoint evidence.");
        Require(identity.GameMode == GameMode.SinglePlayer
            && identity.ContentManifestHash == profile.GetProperty("contentManifestHash").GetString(),
            "The native chest host did not admit the pinned content manifest.");

        var routeEvidenceDirectory = System.IO.Path.Combine(directory, phase.ToLowerInvariant());
        System.IO.Directory.CreateDirectory(routeEvidenceDirectory);

        if (phase == "CathedralNativeChestJourney") {
            Require(previousEvidence is { Passed: true, LevelId: 0 },
                "Native chest journey must resume the passed Town checkpoint.");
            using var priorDocument = JsonDocument.Parse(System.IO.File.ReadAllText(
                System.IO.Path.Combine(directory, "cathedralnativeresume.json")));
            var priorEvidence = priorDocument.RootElement;
            var prior = priorEvidence.GetProperty("NativePopulation");
            var player = main.ObservedSnapshot!.Players.Single();
            var savedSequence = priorEvidence.GetProperty("Sequence").GetUInt64();
            var priorLife = prior.GetProperty("HealerService").GetProperty("LifeAfter").GetInt32();
            var priorMana = prior.GetProperty("RestoredBaseline").GetProperty("Mana").GetInt32();
            var priorExperience = prior.GetProperty("RestoredBaseline").GetProperty("Experience").GetUInt32();
            var priorGold = prior.GetProperty("Gold").GetUInt32();
            var priorStashGold = prior.GetProperty("StashGold").GetUInt32();
            var priorSeed = prior.GetProperty("RepairItemSeed").GetUInt32();
            var priorStableItem = prior.GetProperty("StableItemId").GetUInt32();
            var priorItemSlot = prior.GetProperty("EquipmentSlot").GetUInt32();
            var priorItemHash = prior.GetProperty("FinalItemStateSha256").GetString()
                ?? throw new InvalidDataException("The prior native Town checkpoint has no final equipment hash.");
            var priorGeometryHash = prior.GetProperty("L1GeometrySha256").GetString();
            var hello = main.ObservedInitialConnection?.ServerHello;
            Require(priorEvidence.GetProperty("Passed").GetBoolean()
                && prior.GetProperty("Passed").GetBoolean()
                && previousEvidence.Sequence == savedSequence
                && prior.GetProperty("FinalSequence").GetUInt64() == savedSequence
                && prior.GetProperty("AdapterId").GetString() == profile.GetProperty("adapterId").GetString()
                && prior.GetProperty("PopulationPolicy").GetString() == profile.GetProperty("populationPolicy").GetString()
                && prior.GetProperty("PopulationMetadataFingerprint").GetString() == profile.GetProperty("populationMetadataFingerprint").GetString()
                && prior.GetProperty("ProfileContentManifestHash").GetString() == identity.ContentManifestHash
                && hello is { ResumedSessionMatched: true, LastClientSequence: var journeyObservedSequence }
                && journeyObservedSequence == savedSequence
                && main.ObservedLastQueuedSequence == 0 && main.ObservedPendingCommandCount == 0 && Settled(main)
                && player.EntityId == priorEvidence.GetProperty("EntityId").GetUInt32()
                && player.CharacterClassId == 1 && player.CharacterLevel == prior.GetProperty("RestoredBaseline").GetProperty("CharacterLevel").GetUInt32()
                && player.LevelId == 0 && player.PositionX == priorEvidence.GetProperty("X").GetInt32()
                && player.PositionY == priorEvidence.GetProperty("Y").GetInt32()
                && player.Life == priorLife && player.LifeMaximum == prior.GetProperty("HealerService").GetProperty("LifeMaximum").GetInt32()
                && player.Mana == priorMana && player.ManaMaximum == prior.GetProperty("RestoredBaseline").GetProperty("ManaMaximum").GetInt32()
                && player.Experience == priorExperience && player.Gold == priorGold && player.StashGold == priorStashGold,
                "The prior passed R3 Town cohort did not restore its final identity, sequence, resources, or location.");
            var earnedItem = player.Equipment.Single(item => item.Slot == priorItemSlot
                && item.ItemSeed == priorSeed && item.State.StableItemId == priorStableItem);
            Require(HashProto(earnedItem.State) == priorItemHash
                && CountNativeItemOccurrences(main, player, priorStableItem, priorSeed) == 1,
                "The prior Town checkpoint did not retain the exact repaired native-earned equipment.");
            var retainedGeometry = main.ObservedSnapshot.LevelGeometry.Single(level => level.LevelId == 1);
            Require(HashProto(retainedGeometry) == priorGeometryHash,
                "The old native L1 geometry did not restore before the chest journey began.");

            await TravelNativeCathedralRoute(main, routeEvidenceDirectory, 1);
            Require(HashProto(DepthGeometry(main, 1)) == priorGeometryHash,
                "The ordinary Town-to-L1 route changed the restored Cathedral geometry.");
            var preChestWorldItems = main.ObservedSnapshot!.WorldItems
                .Where(item => item.LevelId == 1).Select(item => item.EntityId).ToHashSet();
            var openChests = new List<NativeChestOpenEvidence>();
            var openedEntityIds = new HashSet<uint>();
            while (true) {
                var candidate = FindReachableNativeChest(main.ObservedSnapshot!, openedEntityIds);
                if (candidate is null)
                    break;
                await MoveAdjacentToNativeChest(main, candidate.EntityId);
                await PrepareNativeObjectAsync(main, "Before opening a native Cathedral chest");
                var chestBefore = FindNativeChest(main.ObservedSnapshot!, candidate.EntityId);
                Require(chestBefore.NativeChestInteractable && !chestBefore.Activated
                    && !chestBefore.Destroyed && !chestBefore.TrapArmed,
                    "The selected native ordinary chest lost its untrapped closed capability before operation.");
                var beforeRandomState = main.ObservedSnapshot!.RandomState;
                var beforeSequence = main.ObservedCommandResult?.ClientSequence ?? savedSequence;
                GetViewport().GuiReleaseFocus();
                await ClickWorld(main, chestBefore.PositionX, chestBefore.PositionY);
                await AcceptedObjectOperationAndSettled(main, beforeSequence, chestBefore.EntityId, "Open an ordinary native Cathedral chest");
                var result = main.ObservedCommandResult!;
                var chestAfter = main.ObservedSnapshot!.Objects.Single(item => item.EntityId == chestBefore.EntityId);
                Require(AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(result)
                    && chestAfter.Activated && !chestAfter.NativeChestInteractable
                    && chestAfter.AnimationFrame == checked(chestBefore.AnimationFrame + 2)
                    && chestAfter.NativeObjectId == chestBefore.NativeObjectId
                    && chestAfter.PositionX == chestBefore.PositionX && chestAfter.PositionY == chestBefore.PositionY,
                    "The ordinary chest command did not publish its one-way opened animation state.");
                var generated = main.ObservedSnapshot.WorldItems
                    .Where(item => item.LevelId == 1 && !preChestWorldItems.Contains(item.EntityId))
                    .OrderBy(item => item.EntityId)
                    .Select(CaptureNativeChestLoot).ToArray();
                openChests.Add(new NativeChestOpenEvidence(
                    chestAfter.EntityId, chestAfter.NativeObjectId, chestAfter.PositionX, chestAfter.PositionY,
                    chestBefore.AnimationFrame, chestAfter.AnimationFrame, beforeRandomState,
                    main.ObservedSnapshot.RandomState, result.ClientSequence, result.AppliedTick, generated));
                openedEntityIds.Add(chestAfter.EntityId);
                foreach (var item in generated)
                    preChestWorldItems.Add(item.EntityId);
                if (generated.Length > 0)
                    break;
            }
            Require(openChests.Count > 0 && openChests.Any(chest => chest.Loot.Length > 0),
                "No reachable ordinary untrapped Cathedral chest produced visible native loot.");
            var l1GeometryHash = HashProto(DepthGeometry(main, 1));
            Require(l1GeometryHash == priorGeometryHash,
                "Opening the ordinary native chest changed the Cathedral collision geometry.");
            var l1ItemsHash = HashNativeChestWorldItems(main.ObservedSnapshot!);
            await TravelNativeCathedralRoute(main, routeEvidenceDirectory, 0);
            var town = main.ObservedSnapshot!.Players.Single();
            Require(town.LevelId == 0 && main.ObservedSnapshot.RandomState != 0,
                "The native chest route did not return to Town with a retained gameplay RNG state.");
            var checkpoint = new NativeChestJourneyEvidence(
                profile.GetProperty("adapterId").GetString()!, profile.GetProperty("populationPolicy").GetString()!,
                profile.GetProperty("populationMetadataFingerprint").GetString()!, identity.ContentManifestHash,
                rulesetHash, savedSequence, priorSeed, priorStableItem, priorItemHash,
                town.EntityId, town.CharacterName, town.CharacterClassId, town.CharacterLevel, town.LevelId,
                town.PositionX, town.PositionY, town.Life, town.LifeMaximum, town.Mana, town.ManaMaximum,
                town.Experience, town.Gold, town.StashGold,
                HashProtoCollection(town.Inventory.OrderBy(item => item.ItemSeed)
                    .ThenBy(item => item.State.StableItemId).Select(item => item.ToByteArray())),
                HashProtoCollection(town.Belt.OrderBy(item => item.Slot).Select(item => item.ToByteArray())),
                HashProtoCollection(town.Equipment.OrderBy(item => item.Slot).Select(item => item.ToByteArray())),
                HashProto(main.ObservedSnapshot.LevelGeometry.Single(level => level.LevelId == 1)),
                l1ItemsHash, main.ObservedSnapshot.RandomState, openChests.ToArray(),
                main.ObservedCommandResult!.ClientSequence);
            Require(checkpoint.L1GeometrySha256 == priorGeometryHash,
                "The L1 geometry changed while returning the chest checkpoint to Town.");
            WriteEvidence(directory, "cathedralnativechestjourney.json", new {
                Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
                RulesetHash = rulesetHash, EntityId = town.EntityId,
                ClassId = town.CharacterClassId, LevelId = town.LevelId, X = town.PositionX, Y = town.PositionY,
                Sequence = checkpoint.Sequence, Visible = visible, JourneyReturnedToTown = true,
                NativeChest = checkpoint,
            });
            GD.Print($"Native Cathedral chest Town checkpoint passed; sequence={checkpoint.Sequence}; opened={openChests.Count}; visibleLoot={openChests.Sum(chest => chest.Loot.Length)}");
            return;
        }

        Require(phase == "CathedralNativeChestResume" && previousEvidence is { Passed: true, LevelId: 0 },
            "Native chest cold resume requires its Town checkpoint.");
        using var journeyDocument = JsonDocument.Parse(System.IO.File.ReadAllText(
            System.IO.Path.Combine(directory, "cathedralnativechestjourney.json")));
        var journeyRoot = journeyDocument.RootElement;
        var expected = journeyRoot.GetProperty("NativeChest").Deserialize<NativeChestJourneyEvidence>()
            ?? throw new InvalidDataException("The native chest checkpoint is empty.");
        var resumed = main.ObservedSnapshot!.Players.Single();
        var resumeHello = main.ObservedInitialConnection?.ServerHello;
        Require(journeyRoot.GetProperty("Passed").GetBoolean()
            && previousEvidence.Sequence == expected.Sequence && expected.LevelId == 0
            && expected.AdapterId == profile.GetProperty("adapterId").GetString()
            && expected.PopulationPolicy == profile.GetProperty("populationPolicy").GetString()
            && expected.PopulationMetadataFingerprint == profile.GetProperty("populationMetadataFingerprint").GetString()
            && expected.ContentHash == identity.ContentManifestHash && expected.RulesetHash == rulesetHash
            && resumeHello is { ResumedSessionMatched: true, LastClientSequence: var resumeObservedSequence }
            && resumeObservedSequence == expected.Sequence
            && main.ObservedLastQueuedSequence == 0 && main.ObservedPendingCommandCount == 0 && Settled(main)
            && resumed.EntityId == expected.EntityId && resumed.CharacterName == expected.CharacterName
            && resumed.CharacterClassId == expected.ClassId && resumed.CharacterLevel == expected.CharacterLevel
            && resumed.LevelId == expected.LevelId && resumed.PositionX == expected.X && resumed.PositionY == expected.Y
            && resumed.Life == expected.Life && resumed.LifeMaximum == expected.LifeMaximum
            && resumed.Mana == expected.Mana && resumed.ManaMaximum == expected.ManaMaximum
            && resumed.Experience == expected.Experience && resumed.Gold == expected.Gold && resumed.StashGold == expected.StashGold
            && HashProtoCollection(resumed.Inventory.OrderBy(item => item.ItemSeed)
                .ThenBy(item => item.State.StableItemId).Select(item => item.ToByteArray())) == expected.InventorySha256
            && HashProtoCollection(resumed.Belt.OrderBy(item => item.Slot).Select(item => item.ToByteArray())) == expected.BeltSha256
            && HashProtoCollection(resumed.Equipment.OrderBy(item => item.Slot).Select(item => item.ToByteArray())) == expected.EquipmentSha256
            && main.ObservedSnapshot.RandomState == expected.RandomStateAtTown,
            "Fresh-host chest resume changed the Town checkpoint, exact command cursor, items, or persisted native RNG.");
        var retainedEquipment = resumed.Equipment.Single(item => item.ItemSeed == expected.EquipmentSeed
            && item.State.StableItemId == expected.EquipmentStableItemId);
        Require(HashProto(retainedEquipment.State) == expected.EquipmentStateSha256,
            "Fresh-host chest resume changed the native-earned Town equipment.");
        Require(HashProto(main.ObservedSnapshot.LevelGeometry.Single(level => level.LevelId == 1)) == expected.L1GeometrySha256,
            "Fresh-host chest resume changed the retained L1 geometry before re-entry.");

        await TravelNativeCathedralRoute(main, routeEvidenceDirectory, 1);
        Require(HashProto(DepthGeometry(main, 1)) == expected.L1GeometrySha256
            && HashNativeChestWorldItems(main.ObservedSnapshot!) == expected.L1WorldItemsSha256,
            "The native chest return route failed to retain L1 geometry or world-item projections.");
        foreach (var operation in expected.OpenedChests) {
            var chest = main.ObservedSnapshot!.Objects.Single(item => item.EntityId == operation.EntityId);
            Require(chest.LevelId == 1 && chest.NativeObjectId == operation.NativeObjectId
                && chest.PositionX == operation.X && chest.PositionY == operation.Y
                && chest.Activated && !chest.NativeChestInteractable
                && chest.AnimationFrame == operation.AnimationFrameAfter,
                "Fresh-host restore changed an opened native chest identity or one-way animation state.");
            foreach (var loot in operation.Loot)
                VerifyNativeChestLoot(main.ObservedSnapshot, loot);
        }
        var visibleLoot = expected.OpenedChests.SelectMany(chest => chest.Loot).ToArray();
        Require(visibleLoot.Length > 0 && visibleLoot.Select(item => item.EntityId).Distinct().Count() == visibleLoot.Length,
            "The checkpoint did not retain at least one distinct chest-generated world item.");
        var targetEvidence = expected.OpenedChests.First(chest => chest.Loot.Length > 0);
        await MoveAdjacentToNativeChest(main, targetEvidence.EntityId);
        var beforeRepeat = main.ObservedSnapshot!;
        var beforeRepeatChest = beforeRepeat.Objects.Single(item => item.EntityId == targetEvidence.EntityId);
        var beforeRepeatItemsHash = HashNativeChestWorldItems(beforeRepeat);
        var beforeRepeatRandomState = beforeRepeat.RandomState;
        var beforeRepeatTick = beforeRepeat.Tick;
        var priorQueued = main.ObservedLastQueuedSequence;
        var priorResultSequence = main.ObservedCommandResult?.ClientSequence ?? 0;
        Require(!AuthoritativeObjectSelector.HasAuthoritativeInteraction(beforeRepeatChest)
            && AuthoritativeObjectSelector.SelectAt(beforeRepeat, beforeRepeatChest.PositionX, beforeRepeatChest.PositionY)?.EntityId != beforeRepeatChest.EntityId
            && !beforeRepeat.WorldItems.Any(item => item.LevelId == 1
                && item.PositionX == beforeRepeatChest.PositionX && item.PositionY == beforeRepeatChest.PositionY),
            "The repeated chest click requires an unselectable opened chest without an overlapping selectable item.");
        GetViewport().GuiReleaseFocus();
        await ClickWorld(main, beforeRepeatChest.PositionX, beforeRepeatChest.PositionY);
        var queuedAfterClick = main.ObservedLastQueuedSequence;
        string repeatDisposition;
        var repeatStatus = "NotQueued";
        var repeatRejectReason = CommandRejectReason.Unspecified.ToString();
        ulong repeatSequence = priorResultSequence;
        if (queuedAfterClick > priorQueued) {
            await Until(() => AcceptanceCommandBoundary.CommandSettled(ObserveNativeCommandBoundary(main), queuedAfterClick,
                    "The duplicate native chest request"),
                "The duplicate native chest request did not settle.", stageSeconds: 12);
            var repeatResult = main.ObservedCommandResult!;
            Require(queuedAfterClick == checked(priorQueued + 1)
                && main.ObservedReceiptMatchesIntent(repeatResult, queuedAfterClick)
                && (AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(repeatResult)
                    || (repeatResult.Status == CommandStatus.Rejected
                        && repeatResult.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget)),
                "The ordinary click on an opened chest did not receive a valid settled fallback receipt.");
            repeatSequence = repeatResult.ClientSequence;
            repeatStatus = repeatResult.Status.ToString();
            repeatRejectReason = repeatResult.RejectReason.ToString();
            repeatDisposition = "QueuedOrdinaryClick";
        } else {
            Require(main.ObservedCommandResult?.ClientSequence == priorResultSequence,
                "The ordinary repeat click changed the last authoritative command receipt without queuing input.");
            repeatDisposition = "ClientDidNotQueueOpenedChest";
        }
        var afterRepeat = main.ObservedSnapshot!;
        var afterRepeatChest = afterRepeat.Objects.Single(item => item.EntityId == targetEvidence.EntityId);
        var afterRepeatTick = afterRepeat.Tick;
        var repeatRandomStateCheckPassed = afterRepeatTick != beforeRepeatTick
            || afterRepeat.RandomState == beforeRepeatRandomState;
        Require(afterRepeatChest.Activated && !afterRepeatChest.NativeChestInteractable
            && !AuthoritativeObjectSelector.HasAuthoritativeInteraction(afterRepeatChest)
            && afterRepeatChest.AnimationFrame == targetEvidence.AnimationFrameAfter
            && repeatRandomStateCheckPassed
            && HashNativeChestWorldItems(afterRepeat) == beforeRepeatItemsHash,
            "A repeated open attempt changed the chest state, generated duplicate loot, or consumed RNG without advancing a world tick.");
        foreach (var loot in targetEvidence.Loot)
            VerifyNativeChestLoot(afterRepeat, loot);
        var repeatEvidence = new NativeChestRepeatEvidence(
            repeatDisposition, repeatStatus, repeatRejectReason, repeatSequence, beforeRepeatTick, afterRepeatTick,
            beforeRepeatRandomState, afterRepeat.RandomState, repeatRandomStateCheckPassed,
            HashNativeChestWorldItems(afterRepeat), afterRepeatChest.Activated, afterRepeatChest.AnimationFrame);

        await TravelNativeCathedralRoute(main, routeEvidenceDirectory, 0);
        var finalTown = main.ObservedSnapshot!.Players.Single();
        Require(finalTown.LevelId == 0 && finalTown.EntityId == expected.EntityId
            && finalTown.PositionX >= 0 && finalTown.PositionX < 112
            && finalTown.PositionY >= 0 && finalTown.PositionY < 112
            && finalTown.Life == expected.Life && finalTown.LifeMaximum == expected.LifeMaximum
            && finalTown.Mana == expected.Mana && finalTown.ManaMaximum == expected.ManaMaximum
            && finalTown.Experience == expected.Experience && finalTown.Gold == expected.Gold
            && finalTown.StashGold == expected.StashGold
            && HashProtoCollection(finalTown.Inventory.OrderBy(item => item.ItemSeed)
                .ThenBy(item => item.State.StableItemId).Select(item => item.ToByteArray())) == expected.InventorySha256
            && HashProtoCollection(finalTown.Belt.OrderBy(item => item.Slot).Select(item => item.ToByteArray())) == expected.BeltSha256
            && HashProtoCollection(finalTown.Equipment.OrderBy(item => item.Slot).Select(item => item.ToByteArray())) == expected.EquipmentSha256
            && HashNativeChestWorldItems(main.ObservedSnapshot!) == expected.L1WorldItemsSha256,
            "The resumed native chest route changed Town resources/equipment or returned without the retained L1 item pool.");
        var finalEquipment = finalTown.Equipment.Single(item => item.ItemSeed == expected.EquipmentSeed
            && item.State.StableItemId == expected.EquipmentStableItemId);
        Require(HashProto(finalEquipment.State) == expected.EquipmentStateSha256
            && CountNativeItemOccurrences(main, finalTown, expected.EquipmentStableItemId, expected.EquipmentSeed) == 1,
            "The native-earned equipment changed or duplicated during the chest return route.");
        var finalIdentity = main.ObservedIdentity
            ?? throw new InvalidDataException("Native chest resume lost its admitted server identity.");
        var finalRulesetHash = finalIdentity.RulesetIdentityHash
            ?? throw new InvalidDataException("Native chest resume lost its admitted ruleset identity.");
        var finalSequence = main.ObservedCommandResult!.ClientSequence;
        var finalEvidence = new {
            Passed = true, Mode = finalIdentity.GameMode.ToString(), ContentHash = finalIdentity.ContentManifestHash,
            RulesetHash = finalRulesetHash, EntityId = finalTown.EntityId,
            ClassId = finalTown.CharacterClassId, LevelId = finalTown.LevelId, X = finalTown.PositionX, Y = finalTown.PositionY,
            Sequence = finalSequence, Visible = visible,
            NativeChest = new {
                Passed = true, ResumedSessionMatched = true, SavedSequence = expected.Sequence,
                OpenedChestsRetained = expected.OpenedChests.Length, VisibleLootRetainedExactlyOnce = visibleLoot.Length,
                L1RetentionVerified = true, L1GeometrySha256 = expected.L1GeometrySha256,
                L1WorldItemsSha256 = expected.L1WorldItemsSha256,
                RepeatClickDidNotReopen = true, RepeatDisposition = repeatEvidence.Disposition,
                RepeatClickStatus = repeatEvidence.Status, RepeatClickRejectReason = repeatEvidence.RejectReason,
                RepeatSequence = repeatEvidence.Sequence, RepeatTickBefore = repeatEvidence.TickBefore,
                RepeatTickAfter = repeatEvidence.TickAfter,
                RepeatRandomStateBefore = repeatEvidence.RandomStateBefore,
                RepeatRandomStateAfter = repeatEvidence.RandomStateAfter,
                RepeatRandomStateCheckPassed = repeatEvidence.RandomStateCheckPassed,
                RepeatWorldItemsSha256 = repeatEvidence.WorldItemsSha256,
                RepeatChestActivated = repeatEvidence.Activated, RepeatChestAnimationFrame = repeatEvidence.AnimationFrame,
                TownReturned = true, FinalSequence = finalSequence,
                FinalLife = finalTown.Life, FinalMana = finalTown.Mana, FinalExperience = finalTown.Experience,
                FinalGold = finalTown.Gold, FinalStashGold = finalTown.StashGold,
                FinalInventorySha256 = HashProtoCollection(finalTown.Inventory.OrderBy(item => item.ItemSeed)
                    .ThenBy(item => item.State.StableItemId).Select(item => item.ToByteArray())),
                FinalBeltSha256 = HashProtoCollection(finalTown.Belt.OrderBy(item => item.Slot)
                    .Select(item => item.ToByteArray())),
                FinalEquipmentSha256 = HashProtoCollection(finalTown.Equipment.OrderBy(item => item.Slot)
                    .Select(item => item.ToByteArray())),
                FinalEquipmentStateSha256 = HashProto(finalEquipment.State),
                FinalL1WorldItemsSha256 = HashNativeChestWorldItems(main.ObservedSnapshot!),
                FinalRandomState = main.ObservedSnapshot.RandomState,
            },
        };
        WriteEvidence(directory, "cathedralnativechestresume.json", finalEvidence);
        GD.Print($"Native Cathedral chest cold resume passed; saved={expected.Sequence}; resumed={resumeHello!.LastClientSequence}; loot={visibleLoot.Length}; repeat={repeatDisposition}");
    }

    private static NativeChestCandidate? FindReachableNativeChest(Snapshot snapshot, HashSet<uint> excluded)
    {
        var player = snapshot.Players.Single();
        var geometry = DepthGeometryFromSnapshot(snapshot, player.LevelId);
        var candidates = snapshot.Objects.Where(value => value.LevelId == player.LevelId
                && !excluded.Contains(value.EntityId) && value.NativeChestInteractable
                && AuthoritativeObjectSelector.HasAuthoritativeInteraction(value)
                && !value.Activated && !value.Destroyed && !value.TrapArmed
                && value.NativeObjectId is >= 5 and <= 7)
            .Select(value => (Object: value, Path: FindNativeChestApproachPath(snapshot, geometry, value)))
            .Where(pair => pair.Path is not null)
            .OrderBy(pair => pair.Path!.Count)
            .ThenBy(pair => pair.Object.EntityId)
            .FirstOrDefault();
        return candidates.Object is null ? null : new NativeChestCandidate(candidates.Object.EntityId, candidates.Path!);
    }

    private static LevelGeometrySnapshot DepthGeometryFromSnapshot(Snapshot snapshot, uint levelId)
        => snapshot.LevelGeometry.Single(level => level.LevelId == levelId);

    private static List<(int X, int Y)>? FindNativeChestApproachPath(
        Snapshot snapshot, LevelGeometrySnapshot geometry, ObjectSnapshot chest)
        => NativeObjectApproachPath.Find(snapshot, geometry, chest);

    private async Task MoveAdjacentToNativeChest(Main main, uint entityId,
        Func<bool, Task<bool>>? resolveObstruction = null)
        => await MoveAdjacentToNativePosition(main, snapshot => FindNativeChest(snapshot, entityId), resolveObstruction);

    // Consecutive fight-backs before one quest approach step; a monster that cannot be hurt must not hold the walk.
    private const int NativeQuestApproachFights = 4;
    // Strikes per walk step against a pack that seals the only open route; NativeApproachBudget still bounds the walk.
    private const int NativeQuestSealedApproachFights = 8;

    private Task MoveAdjacentToNativePosition(Main main, Func<Snapshot, ObjectSnapshot> destination,
        Func<bool, Task<bool>>? resolveObstruction = null, bool pickup = false, bool preferCover = false, bool requireVisiblePickup = false)
        => WithShallowQuestRecoveryAsync(main, () => ApproachNativePositionAsync(main, destination, resolveObstruction, pickup,
            preferCover, requireVisiblePickup));

    private async Task ApproachNativePositionAsync(Main main, Func<Snapshot, ObjectSnapshot> destination,
        Func<bool, Task<bool>>? resolveObstruction, bool pickup, bool preferCover, bool requireVisiblePickup)
    {
        var interruptions = 0;
        var questFights = 0;
        var sealedFights = 0;
        // Bounded by progress: a fight that kills, an opened door or a shorter route renews it; idle input does not.
        var budget = new NativeApproachBudget();
        while (true) {
            await PrepareNativeObjectAsync(main, "Native object approach before planning a walk");
            var snapshot = main.ObservedSnapshot!;
            var player = snapshot.Players.Single();
            var chest = destination(snapshot);
            var geometry = DepthGeometryFromSnapshot(snapshot, chest.LevelId);
            if (player.LevelId == chest.LevelId && NativeObjectApproachPath.CanInteractFrom(player, geometry,
                    chest, player.PositionX, player.PositionY, pickup, requireVisiblePickup))
                return;
            var routeLength = player.LevelId != chest.LevelId ? null : NativeObjectApproachPath.Find(snapshot, geometry, chest, pickup,
                allowClosedDoors: true, ignoreActors: true, requireVisiblePickup: requireVisiblePickup)?.Count;
            if (!budget.Next(snapshot, routeLength))
                throw new InvalidOperationException(budget.Describe(snapshot, chest));
            var path = NativeObjectApproachPath.Find(snapshot, geometry, chest, pickup, preferCover: preferCover,
                requireVisiblePickup: requireVisiblePickup);
            if (resolveObstruction is not null) {
                if (await resolveObstruction(path is null)) {
                    budget.Note(snapshot.Tick, $"resolver at ({player.PositionX},{player.PositionY}) path={(path is null ? "sealed" : "open")}");
                    continue;
                }
                // A resolver can await combat and still return false (for example, no actor remains).
                await WaitForNativeCommandBoundaryAsync(main, "Native object approach after resolving an obstruction");
                snapshot = main.ObservedSnapshot!;
                player = snapshot.Players.Single();
                chest = destination(snapshot);
                geometry = DepthGeometryFromSnapshot(snapshot, chest.LevelId);
                if (player.LevelId == chest.LevelId && NativeObjectApproachPath.CanInteractFrom(player, geometry,
                        chest, player.PositionX, player.PositionY, pickup, requireVisiblePickup))
                    return;
                path = NativeObjectApproachPath.Find(snapshot, geometry, chest, pickup, preferCover: preferCover,
                    requireVisiblePickup: requireVisiblePickup);
            }
            path ??= NativeObjectApproachPath.FindPastUnseenActors(snapshot, geometry, chest, pickup, preferCover, requireVisiblePickup);
            budget.Walk(path?.Count);
            if (path is not { Count: > 0 }) {
                if (nativeQuestTactics && nativeWarriorTiming is null && !nativeCavesCombatRecovery.IsEscaping
                    && sealedFights < NativeQuestSealedApproachFights
                    && NativeQuestFightBack.SealedTarget(snapshot, geometry, chest, pickup, requireVisiblePickup) is { } sealer) {
                    sealedFights++;
                    budget.Note(snapshot.Tick, $"sealed fight at ({player.PositionX},{player.PositionY})");
                    GD.Print($"Native L{player.LevelId} quest approach: actors seal the route to ({chest.PositionX},{chest.PositionY}); "
                        + $"fighting at ({player.PositionX},{player.PositionY}), {sealedFights}/{NativeQuestSealedApproachFights}.");
                    await ClearNativeWarriorThreatsAsync(main, player.LevelId, preferredThreat: sealer, adjacentOnly: true, killLimit: 1);
                    continue;
                }
                throw new NativeObjectApproachUnavailableException($"No ordinary walk path reaches native target {chest.PositionX},{chest.PositionY}.");
            }
            var step = path![0];
            if (nativeWarriorTiming is not null && !nativeCavesCombatRecovery.IsEscaping
                && NativeCavesExitDefense.FightBeforeShallowApproach(snapshot, player, path, preferCover)) {
                GD.Print($"Native L{player.LevelId} object approach: fighting at ({player.PositionX},{player.PositionY}) before entering a pack.");
                await ClearNativeWarriorThreatsAsync(main, player.LevelId, adjacentOnly: true, killLimit: 1,
                    attackLimit: preferCover ? 1 : NativeWarriorAttacksPerFloor);
                continue;
            }
            // Quest chambers are full of attackers. Strike back from the current tile while hurt instead of
            // walking on through hit recovery; each fight still consumes one of this loop's bounded attempts.
            if (nativeQuestTactics && nativeWarriorTiming is null && !nativeCavesCombatRecovery.IsEscaping
                && questFights < NativeQuestApproachFights && NativeQuestFightBack.Target(snapshot, player) is { } attacker) {
                questFights++;
                budget.Note(snapshot.Tick, $"fight back at ({player.PositionX},{player.PositionY})");
                GD.Print($"Native L{player.LevelId} quest approach: fighting back at ({player.PositionX},{player.PositionY}) before stepping.");
                // Strike the selector's hostile neighbour, never an adjacent quest talker.
                await ClearNativeWarriorThreatsAsync(main, player.LevelId, preferredThreat: attacker, adjacentOnly: true, killLimit: 1);
                continue;
            }
            var dx = step.X - player.PositionX;
            var dy = step.Y - player.PositionY;
            Require(Math.Abs(dx) + Math.Abs(dy) == 1,
                "The native chest route planner produced a non-cardinal ordinary walk step.");
            var key = dx switch {
                1 => Key.Right,
                -1 => Key.Left,
                _ => dy > 0 ? Key.Down : Key.Up,
            };
            var previousSequence = NativeLastQueuedSequence(main);
            GetViewport().GuiReleaseFocus();
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
            Input.FlushBufferedEvents();
            ulong sequence;
            try {
                await Frame();
                sequence = main.ObservedLastQueuedSequence;
                Require(sequence == checked(previousSequence + 1),
                    "The cardinal chest-approach key did not queue exactly one fresh movement command.");
            } finally {
                Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
                Input.FlushBufferedEvents();
            }
            CommandResult receipt;
            if (nativeWarriorTiming is not null || NativeCavesCombatRecovery.SupportsLevel(player.LevelId))
                receipt = (await WaitForNativeDeepCombatAsync(main, "The cardinal native chest approach command", sequence))!;
            else if (nativeQuestTactics && player.LevelId != 0)
                // Heal during the walk, and stop at its end even in hit recovery: a pack's strikes can
                // keep Stand from ever being published, and the checks below classify the interruption.
                receipt = (await WaitForNativeDeepCombatAsync(main, "The cardinal native quest approach command", sequence,
                    reached: current => NativeObjectApproachPath.QuestStepEnded(current.Players.Single()), returnOnRejection: true))!;
            else {
                await Until(() => AcceptanceCommandBoundary.CommandSettled(ObserveNativeCommandBoundary(main), sequence,
                        "The cardinal native chest approach command"),
                    "The cardinal native chest approach command did not settle.", stageSeconds: 10);
                receipt = main.ObservedCommandResult!;
            }
            // A wall trap can start Block/GetHit after the standing snapshot that
            // queued this key. Keep the target and retry from a fresh settled boundary.
            if (NativeObjectApproachPath.RetryRejectedStep(snapshot, main.ObservedSnapshot!, receipt, step.X, step.Y)) {
                if (++interruptions > 8)
                    throw new NativeObjectApproachUnavailableException($"Native target {chest.EntityId} approach stayed interrupted by combat after 8 retries.");
                budget.Refused(receipt.AppliedTick, $"{receipt.RejectReason} toward ({step.X},{step.Y})");
                GD.Print($"Native target {chest.EntityId} approach interrupted by {receipt.RejectReason} at ({step.X},{step.Y}), tick {receipt.AppliedTick}; retry {interruptions}.");
                await WaitForNativeCommandBoundaryAsync(main, "Interrupted native target approach");
                if (resolveObstruction is not null) await resolveObstruction(true);
                continue; // Replan from the fresh snapshot, including the blocking actor's future cell.
            }
            if (NativeApproachStep.ReplannableRefusal(receipt, player, main.ObservedSnapshot!.Players.Single())) {
                // Any other refusal of a step from the living hero on its floor: replan from the fresh snapshot.
                var refused = main.ObservedSnapshot!.Players.Single();
                budget.Refused(receipt.AppliedTick, $"{receipt.RejectReason} toward ({step.X},{step.Y}) from ({refused.PositionX},{refused.PositionY})");
                GD.Print($"Native target {chest.EntityId} step to ({step.X},{step.Y}) refused: {receipt.RejectReason} at "
                    + $"({refused.PositionX},{refused.PositionY}), tick {receipt.AppliedTick}; replanning ({budget.Refusals} refusals).");
                await WaitForNativeCommandBoundaryAsync(main, "Refused native target approach step");
                continue;
            }
            Require(AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt),
                $"The cardinal native chest approach was rejected: {receipt.Status}/{receipt.RejectReason}; "
                + $"step=({step.X},{step.Y}); targetEntity={chest.EntityId}@({chest.PositionX},{chest.PositionY})/L{chest.LevelId}; "
                + $"observedTick={snapshot.Tick}; appliedTick={receipt.AppliedTick}; "
                + $"before[{DescribeNativeAttackSnapshot(snapshot, 0)}]; "
                + $"after[{DescribeNativeAttackSnapshot(main.ObservedSnapshot!, 0)}].");
            var afterSnapshot = main.ObservedSnapshot!;
            var after = afterSnapshot.Players.Single();
            if (NativeObjectApproachPath.WasCombatInterruptedMove(snapshot, afterSnapshot, step.X, step.Y)) {
                if (++interruptions > 8)
                    throw NativeObjectApproachPath.NeverLeftStartTile(snapshot, afterSnapshot)
                        ? NativeObjectApproachPath.UnwalkedStepsExhausted(chest.EntityId, chest.PositionX, chest.PositionY,
                            player.PositionX, player.PositionY, step.X, step.Y, afterSnapshot.Tick, 8)
                        : new NativeObjectApproachUnavailableException($"Native target {chest.EntityId} approach stayed interrupted by combat after 8 retries.");
                budget.Note(afterSnapshot.Tick, $"hit toward ({step.X},{step.Y}), now ({after.PositionX},{after.PositionY})");
                GD.Print($"Native target {chest.EntityId} walk to ({step.X},{step.Y}) interrupted by combat at "
                    + $"({after.PositionX},{after.PositionY}), tick {afterSnapshot.Tick}; retry {interruptions}.");
                if (resolveObstruction is not null) await resolveObstruction(true);
                continue;
            }
            // Native operation needs only an adjacent tile, not the planned one.
            if (after.Life > 0 && after.LevelId == chest.LevelId && (after.PositionX != step.X || after.PositionY != step.Y)
                && NativeObjectApproachPath.CanInteractFrom(after, geometry, chest, after.PositionX, after.PositionY, pickup, requireVisiblePickup))
                return;
            var outcome = NativeApproachStep.Classify(player, after, step.X, step.Y,
                NativeApproachStep.ChargersNear(afterSnapshot, after));
            Require(outcome != NativeApproachStepOutcome.Fault,
                $"The ordinary native chest approach left the hero where no native step or hit can: "
                    + $"expected ({step.X},{step.Y}), actual L{after.LevelId} ({after.PositionX},{after.PositionY}) from L{player.LevelId} "
                    + $"({player.PositionX},{player.PositionY}), life {player.Life}->{after.Life}, "
                    + $"target {chest.EntityId}@({chest.PositionX},{chest.PositionY}), tick {afterSnapshot.Tick}; "
                    + $"after[{DescribeNativeAttackSnapshot(afterSnapshot, 0)}].");
            if (outcome == NativeApproachStepOutcome.Displaced) {
                if (NativeApproachStep.EndedOnStartTile(player, after) && ++interruptions > 8)
                    throw NativeObjectApproachPath.UnwalkedStepsExhausted(chest.EntityId, chest.PositionX, chest.PositionY,
                        player.PositionX, player.PositionY, step.X, step.Y, afterSnapshot.Tick, 8);
                // qb8 Chamber of Bone: a step west from (45,45) settled at (44,44) while a potion hid the hit. Replan.
                budget.Note(afterSnapshot.Tick, $"displaced toward ({step.X},{step.Y}) to ({after.PositionX},{after.PositionY})");
                GD.Print($"Native target {chest.EntityId} step to ({step.X},{step.Y}) settled at ({after.PositionX},{after.PositionY}) "
                    + $"from ({player.PositionX},{player.PositionY}), tick {afterSnapshot.Tick}; replanning.");
                continue;
            }
            interruptions = 0;
            questFights = 0;
            sealedFights = 0;
        }
    }

    /** Whether the client can queue a fresh walk: no command is pending and the last queued one has its receipt. */
    private static bool NativeWalkBoundarySettled(Main main)
    {
        var state = ObserveNativeCommandBoundary(main);
        return state.CommandsAdmitted && state.PlayerSettled;
    }

    private static AcceptanceCommandBoundary.Observation ObserveNativeCommandBoundary(Main main)
        => new(main.ObservedSnapshot, main.ObservedCommandResult, main.ObservedLastQueuedSequence, main.ObservedPendingCommandCount,
            main.ObservedCommandIntentSequence);

    private Task PrepareNativeObjectAsync(Main main, string context)
        => AcceptanceCommandBoundary.PrepareObjectAsync(
            () => WaitForNativeCommandBoundaryAsync(main, context), () => UseNativeHealingPotionIfNeeded(main));

    /** Wait before reading the next route snapshot; recovery or admission can change its starting cell. */
    private Task WaitForNativeCommandBoundaryAsync(Main main, string context, bool settlePlayer = true)
    {
        // This boundary has no particular action receipt to validate; callers plan from its latest snapshot.
        // Potion preparation passes false, so it cannot recursively request another heal.
        // Quest approaches also heal while waiting out hit recovery on any dungeon floor.
        if (settlePlayer && main.ObservedSnapshot?.Players.SingleOrDefault() is { } player
            && (NativeCavesCombatRecovery.SupportsLevel(player.LevelId) || nativeQuestTactics && player.LevelId != 0))
            return WaitForNativeDeepCombatAsync(main, context);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var startTick = main.ObservedSnapshot?.Tick;
        return AcceptanceCommandBoundary.WaitAsync(() => ObserveNativeCommandBoundary(main), Frame,
            state => AcceptanceTickBudget.StageExpired(10, clock.Elapsed.TotalSeconds,
                main.ObservedIdentity?.TickRateHz, startTick, state.Snapshot?.Tick), context, settlePlayer);
    }

    private static ObjectSnapshot FindNativeChest(Snapshot snapshot, uint entityId)
        => snapshot.Objects.Single(value => value.EntityId == entityId && value.LevelId == 1);

    private static NativeChestLootEvidence CaptureNativeChestLoot(WorldItemSnapshot item)
        => new(item.EntityId, item.ItemSeed, item.State.StableItemId, item.State.ItemIndex,
            item.PositionX, item.PositionY, item.Price, HashProto(item.State), HashProto(item));

    private static void VerifyNativeChestLoot(Snapshot snapshot, NativeChestLootEvidence expected)
    {
        var matches = snapshot.WorldItems.Where(item => item.EntityId == expected.EntityId && item.LevelId == 1).ToArray();
        Require(matches.Length == 1, $"Native chest loot entity {expected.EntityId} was lost or duplicated after cold restore.");
        var actual = CaptureNativeChestLoot(matches[0]);
        Require(actual == expected,
            $"Native chest loot identity/state changed or duplicated for entity {expected.EntityId}.");
    }

    private static string HashNativeChestWorldItems(Snapshot snapshot)
        => HashProtoCollection(snapshot.WorldItems.Where(item => item.LevelId == 1)
            .OrderBy(item => item.EntityId).Select(item => item.ToByteArray()));

    private sealed record NativeChestCandidate(uint EntityId, List<(int X, int Y)> Path);
    private sealed record NativeChestLootEvidence(uint EntityId, uint ItemSeed, uint StableItemId, int NativeItemIndex,
        int X, int Y, uint Price, string ItemStateSha256, string WorldItemSha256);
    private sealed record NativeChestOpenEvidence(uint EntityId, uint NativeObjectId, int X, int Y,
        uint AnimationFrameBefore, uint AnimationFrameAfter, uint RandomStateBefore, uint RandomStateAfter,
        ulong Sequence, ulong AppliedTick, NativeChestLootEvidence[] Loot);
    private sealed record NativeChestJourneyEvidence(string AdapterId, string PopulationPolicy,
        string PopulationMetadataFingerprint, string ContentHash, string RulesetHash, ulong PriorTownSequence,
        uint EquipmentSeed, uint EquipmentStableItemId, string EquipmentStateSha256,
        uint EntityId, string CharacterName, uint ClassId, uint CharacterLevel, uint LevelId, int X, int Y,
        int Life, int LifeMaximum, int Mana, int ManaMaximum, uint Experience, uint Gold, uint StashGold,
        string InventorySha256, string BeltSha256, string EquipmentSha256, string L1GeometrySha256,
        string L1WorldItemsSha256, uint RandomStateAtTown, NativeChestOpenEvidence[] OpenedChests, ulong Sequence);
    private sealed record NativeChestRepeatEvidence(string Disposition, string Status, string RejectReason, ulong Sequence,
        ulong TickBefore, ulong TickAfter, uint RandomStateBefore, uint RandomStateAfter,
        bool RandomStateCheckPassed, string WorldItemsSha256, bool Activated, uint AnimationFrame);
}
