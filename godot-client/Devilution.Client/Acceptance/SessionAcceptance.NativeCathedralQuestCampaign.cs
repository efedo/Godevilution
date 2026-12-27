using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record CathedralQuestEvidence(bool Snotspill, uint Chest, string GeometryHash, uint RewardSeed);

    private async Task VerifyNativeCampaignCathedralAsync(Main main, string directory, string phase, Evidence? previous)
    {
        const uint butcher = 3007, signQuest = 3008, gharbad = 3003;
        var initial = main.ObservedSnapshot!;
        var identity = main.ObservedIdentity!;
        var hero = initial.Players.Single();
        using var stage = NativeObjectStage(new AcceptanceStageBudget("Cathedral quests",
            AcceptanceTickBudget.QuestWallSeconds(previous is null ? 600 : 60, main.ObservedIdentity?.TickRateHz)));
        CathedralQuestEvidence evidence;
        if (previous is null) {
            var seed = uint.Parse(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_QUEST_SEED")!,
                System.Globalization.CultureInfo.InvariantCulture);
            var snotspill = seed % 2 != 0;
            Require(hero.LevelId == 0 && new[] { butcher, signQuest, gharbad }.All(id => initial.Quests.Any(q => q.QuestId == id && !q.Unavailable)),
                "The Cathedral stage needs a campaign with the Butcher, Ogden's Sign and Gharbad selected.");
            for (uint depth = 1; depth <= 2; depth++) await TravelNativeWarriorAsync(main, directory, depth);
            await DefeatNativeCampaignUnique(main, 2, 9);
            Require(Quest(butcher).Completed, "The Butcher's kill did not complete his quest.");
            await TravelNativeWarriorAsync(main, directory, 3);
            await TravelNativeWarriorAsync(main, directory, 4);

            var closed = DepthGeometry(main, 4);
            await SpeakToCathedralQuestMonster(main, 0, gharbad, 144);
            await LeaveCathedralQuestMonsterSight(main, 0, 145);
            var oldSeeds = main.ObservedSnapshot!.WorldItems.Select(item => (item.ItemSeed, item.State.StableItemId)).ToHashSet();
            await SpeakToCathedralQuestMonster(main, 0, gharbad, 145);
            Require(main.ObservedSnapshot!.WorldItems.Any(item => item.LevelId == 4
                && !oldSeeds.Contains((item.ItemSeed, item.State.StableItemId))), "Gharbad did not place his gift.");
            await LeaveCathedralQuestMonsterSight(main, 0, 146);
            await SpeakToCathedralQuestMonster(main, 0, gharbad, 146);
            await LeaveCathedralQuestMonsterSight(main, 0, 147);
            await SpeakToCathedralQuestMonster(main, 0, gharbad, 147);
            await Until(() => CathedralQuestMonster(main.ObservedSnapshot!, 4, 0).DialogueMessageId == 0,
                "Gharbad never became hostile after his final speech.", 20);
            await DefeatNativeCampaignUnique(main, 4, 0);
            Require(Quest(gharbad).Completed, "Gharbad's kill did not complete his quest.");

            var chest = await PickUpNativeBannerSignAsync(main);

            uint reward = 0;
            if (snotspill) {
                await HandNativeBannerSignToSnotspillAsync(main);
            } else {
                for (var depth = 3; depth >= 0; depth--) await TravelNativeWarriorAsync(main, directory, (uint)depth);
                var ogden = main.ObservedSnapshot!.NativeTownResidents.Single(towner => towner.TownerId == 3);
                await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                    LevelId = 0, PositionX = ogden.PositionX, PositionY = ogden.PositionY,
                });
                // towners.cpp TalkToBarOwner: King Leoric's curse precedes the sign lines while that quest is selected.
                if (!Quest(3013).Unavailable)
                    await HearNativeQuestSpeech(main, 3013, 1, () => CaptureResidentPoint(main, ogden.PositionX, ogden.PositionY));
                await HearNativeQuestSpeech(main, signQuest, 12, () => CaptureResidentPoint(main, ogden.PositionX, ogden.PositionY));
                await HearNativeQuestSpeech(main, signQuest, 13, () => CaptureResidentPoint(main, ogden.PositionX, ogden.PositionY));
                var crest = main.ObservedSnapshot!.WorldItems.Single(item => item.LevelId == 0 && item.State.StableItemId == 116);
                await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                    LevelId = 0, PositionX = crest.PositionX, PositionY = crest.PositionY,
                }, pickup: true);
                var before = main.ObservedLastQueuedSequence;
                await ClickWorld(main, crest.PositionX, crest.PositionY);
                await AcceptedAndSettled(main, before, "Pick up Ogden's Harlequin Crest");
                reward = crest.ItemSeed;
                for (uint depth = 1; depth <= 4; depth++) await TravelNativeWarriorAsync(main, directory, depth);
            }
            var opened = DepthGeometry(main, 4);
            Require(!opened.NativePieceLayer.SequenceEqual(closed.NativePieceLayer), "The completed sign quest did not change the native room.");
            evidence = new(snotspill, chest.EntityId, HashProto(opened), reward);
            WriteEvidence(directory, "cathedral-quests.json", evidence);
        } else {
            RequireNativeQuestResume(main, "Cathedral", previous);
            evidence = JsonSerializer.Deserialize<CathedralQuestEvidence>(System.IO.File.ReadAllText(
                System.IO.Path.Combine(directory, "cathedral-quests.json")))!;
            Require(HashProto(DepthGeometry(main, 4)) == evidence.GeometryHash, "The fresh host changed the opened sign room.");
        }

        Require(Quest(butcher).Completed && Quest(gharbad).Completed && Quest(signQuest) is { Completed: true, Variable1: 3 },
            "The Cathedral journal lost a completed quest.");
        (hero, var checkpoint) = await SettleNativeQuestCheckpointAsync(main, "Cathedral");
        var final = main.ObservedSnapshot!;
        Require(final.Objects.Single(item => item.EntityId == evidence.Chest).Activated
            && !final.WorldItems.Any(item => item.LevelId == 4 && item.State.StableItemId == 2136)
            && !hero.Inventory.Any(item => item.State.StableItemId == 2136), "The spent sign or its chest came back.");
        Require(evidence.Snotspill || hero.Inventory.Count(item => item.State.StableItemId == 116
                && item.ItemSeed == evidence.RewardSeed) == 1, "Ogden's single Harlequin Crest was not retained.");
        Require(!evidence.Snotspill || CathedralQuestMonster(final, 4, 3).DialogueMessageId == 0,
            "Snotspill remained available for a second hand-in.");
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = hero.EntityId, ClassId = hero.CharacterClassId,
            hero.LevelId, X = hero.PositionX, Y = hero.PositionY, Sequence = checkpoint,
        });
        GD.Print($"Native Cathedral quests: Butcher, Gharbad and {(evidence.Snotspill ? "Snotspill" : "Ogden")} sign branch verified in {phase}.");

        QuestSnapshot Quest(uint id) => main.ObservedSnapshot!.Quests.Single(quest => quest.QuestId == id);
    }

    private static MonsterSnapshot CathedralQuestMonster(Snapshot snapshot, uint levelId, uint unique)
        => snapshot.Monsters.Single(monster => monster.LevelId == levelId && monster.Alive
            && monster.HasNativeUniqueType && monster.NativeUniqueType == unique);

    private Task DefeatNativeCampaignUnique(Main main, uint depth, uint unique)
        => DefeatNativeCampaignBossAsync(main, depth, $"unique {unique}",
            monster => monster.HasNativeUniqueType && monster.NativeUniqueType == unique,
            snapshot => snapshot.Corpses.Any(corpse => corpse.LevelId == depth && corpse.HasNativeUniqueType && corpse.NativeUniqueType == unique));

    /**
     * Fight one boss through its pack until it is defeated, walking to it when no swing reached it or an attempt made no
     * progress: a pack that keeps drawing swings otherwise holds the hero away from the boss. walkFirst walks before
     * every attempt, for the large L16 packs.
     */
    private async Task DefeatNativeCampaignBossAsync(Main main, uint depth, string name, Func<MonsterSnapshot, bool> isBoss,
        Func<Snapshot, bool> defeated, int totalLimit = 40, bool deepRestock = false, bool walkFirst = false)
    {
        var fight = new NativeUniqueFightBudget(depth, isBoss, totalLimit: totalLimit);
        var doorAttempts = 0;
        while (true) {
            var snapshot = main.ObservedSnapshot!;
            if (defeated(snapshot)) return;
            var target = snapshot.Monsters.Single(monster => monster.LevelId == depth && monster.Alive && isBoss(monster));
            if (depth is > 0 and <= 4) {
                var goal = new ObjectSnapshot { LevelId = depth, PositionX = target.PositionX, PositionY = target.PositionY };
                if (NativeObjectApproachPath.CathedralApproachDoor(snapshot, DepthGeometry(main, depth), goal, pickup: true) is { } door) {
                    if (++doorAttempts > NativeWarriorTravelAttempts)
                        throw new InvalidOperationException($"The route to native L{depth} {name} exceeded its door approach limit.");
                    await OpenNativeCathedralApproachDoorAsync(main, door, name);
                    continue;
                }
            }
            if (!fight.Next(snapshot))
                throw new InvalidOperationException($"The native L{depth} {name} survived {fight.Idle} combat attempts "
                    + $"without damage or a kill ({fight.Total} in all).");
            // Idle 1 follows new damage or a kill, so a later restock is not a repeated failure.
            if (deepRestock && fight.Idle == 1) nativeCavesCombatRecovery.Progressed(depth);
            if ((walkFirst || fight.Idle > 1) && NativeObjectApproachPath.NeedsUniqueApproach(snapshot.Players.Single(), target, attacks: 0)) {
                var hero = snapshot.Players.Single();
                GD.Print($"Native L{depth} {name}: walking from ({hero.PositionX},{hero.PositionY}) to ({target.PositionX},{target.PositionY}) "
                    + $"before attempt {fight.Total} (idle {fight.Idle}).");
                await WalkToBossAsync();
                if (defeated(main.ObservedSnapshot!)) return;
                // Kills on the way count as progress before the attack may need its own restock.
                if (deepRestock && NativeCavesCombatBudget.Dead(main.ObservedSnapshot!, depth)
                    .Except(NativeCavesCombatBudget.Dead(snapshot, depth)).Any()) nativeCavesCombatRecovery.Progressed(depth);
            }
            var attacks = 0;
            await UnlessDiabloDiesAsync(main, () => WithNativeQuestFightRecoveryAsync(main, async () => {
                if (main.ObservedSnapshot!.Monsters.Any(monster => monster.EntityId == target.EntityId && monster.Alive))
                    (_, attacks) = await AttackNativeWarriorTargetAsync(main, depth, target.EntityId, NativeWarriorAttacksPerFloor);
            }, deepRestock));
            var after = main.ObservedSnapshot!;
            var boss = after.Monsters.FirstOrDefault(monster => monster.LevelId == depth && monster.Alive && isBoss(monster));
            if (walkFirst || !NativeObjectApproachPath.NeedsUniqueApproach(after.Players.Single(), boss, attacks)) continue;
            // Melee pursuit only follows visible actors over its own blocked-cell map. Walk the ordinary
            // object route to the unique's current tile, clearing route blockers and opening route doors.
            GD.Print($"Native L{depth} {name} drew no swing on attempt {fight.Total}; approaching it at "
                + $"({boss!.PositionX},{boss.PositionY}) by ordinary walk.");
            await WalkToBossAsync();
        }

        async Task WalkToBossAsync()
        {
            Task Walk() => ApproachNativeCampaignBossAsync(main, depth, name, isBoss);
            try {
                // In Lazarus's lair the walk to a unique meets the same packs; it keeps the Town Portal restock too.
                if (NativeJourneySafety.ForQuestFight(depth, nativeShallowQuest, nativeCavesCombatRecovery.IsEscaping, deepRestock)
                    is NativeJourneySafety.QuestFightRecovery.TownPortal or NativeJourneySafety.QuestFightRecovery.DeepRestock)
                    await UnlessDiabloDiesAsync(main, () => WithNativeQuestFightRecoveryAsync(main, Walk, deepRestock));
                else
                    await Walk();
            } catch (InvalidOperationException failure) when (failure is not NativeWarriorRetreatException
                && main.ObservedSnapshot!.Players.Single() is { Life: > 0 } hero && hero.LevelId == depth) {
                GD.Print($"Native L{depth} {name} approach ended: {failure.Message}"); // The idle limit bounds these.
            }
        }
    }

    private async Task ApproachNativeCampaignBossAsync(Main main, uint depth, string name, Func<MonsterSnapshot, bool> isBoss)
    {
        ObjectSnapshot Spot(Snapshot snapshot)
        {
            var player = snapshot.Players.Single();
            // A unique that died or left reach during the walk ends it at the hero's own tile.
            return snapshot.Monsters.FirstOrDefault(monster => monster.LevelId == depth && monster.Alive
                    && isBoss(monster)) is { } target
                ? new ObjectSnapshot { LevelId = depth, PositionX = target.PositionX, PositionY = target.PositionY }
                : new ObjectSnapshot { LevelId = player.LevelId, PositionX = player.PositionX, PositionY = player.PositionY };
        }
        var spot = Spot(main.ObservedSnapshot!);
        try {
            await MoveAdjacentToNativePosition(main, Spot, ResolveObstruction(main, spot, pickup: true), pickup: true);
        } catch (NativeObjectApproachUnavailableException unavailable) {
            GD.Print($"Native L{depth} {name} approach unavailable: {unavailable.Message}");
        }
    }

    private async Task OpenNativeCathedralApproachDoorAsync(Main main, ObjectSnapshot door, string objective)
    {
        await MoveAdjacentToNativePosition(main, _ => door, ResolveObstruction(main, door, openDoors: false));
        ObjectSnapshot Door() => main.ObservedSnapshot!.Objects.Single(item => item.EntityId == door.EntityId);
        if (!Door().MissilePassable) {
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, door.PositionX, door.PositionY);
            await AcceptedObjectOperationAndSettled(main, sequence, door.EntityId, "Open the native approach door");
        }
        Require(Door().MissilePassable, $"The native L{door.LevelId} approach door {door.EntityId} did not open.");
        GD.Print($"Native Warrior opened L{door.LevelId} door {door.EntityId} at ({door.PositionX},{door.PositionY}) toward {objective}.");
    }

    private async Task CompleteBannerForCatacombsDescentAsync(Main main)
    {
        var quest = main.ObservedSnapshot!.Quests.SingleOrDefault(value => value.QuestId == 3008);
        if (quest is null || quest.Unavailable || quest.Completed) return;
        using var stage = NativeObjectStage(new AcceptanceStageBudget("Tavern Sign before the Catacombs descent",
            AcceptanceTickBudget.QuestWallSeconds(200, main.ObservedIdentity?.TickRateHz)));
        await PickUpNativeBannerSignAsync(main);
        await HandNativeBannerSignToSnotspillAsync(main);
    }

    private async Task<ObjectSnapshot> PickUpNativeBannerSignAsync(Main main)
    {
        const uint signQuest = 3008;
        await SpeakToCathedralQuestMonster(main, 3, signQuest, 20);
        Require(main.ObservedSnapshot!.Quests.Single(quest => quest.QuestId == signQuest).Variable1 == 2,
            "Snotspill did not reveal the sign chamber.");
        var chest = main.ObservedSnapshot.Objects.Single(item => item.LevelId == 4 && item.NativeObjectId == 97);
        await MoveAdjacentToNativePosition(main, _ => chest, NativeObjectObstruction(main, chest));
        var before = main.ObservedLastQueuedSequence;
        await ClickWorld(main, chest.PositionX, chest.PositionY);
        await AcceptedObjectOperationAndSettled(main, before, chest.EntityId, "Open the Tavern Sign chest");
        var sign = main.ObservedSnapshot!.WorldItems.Single(item => item.LevelId == 4 && item.State.StableItemId == 2136);
        await CatacombsQuestPickupAsync(main, sign);
        Require(main.ObservedSnapshot!.Players.Single().Inventory.Any(item => item.State.StableItemId == 2136),
            "The Tavern Sign was not carried.");
        return chest;
    }

    private async Task HandNativeBannerSignToSnotspillAsync(Main main)
    {
        await SpeakToCathedralQuestMonster(main, 3, 3008, 22);
        await Until(() => main.ObservedSnapshot!.Quests.Single(quest => quest.QuestId == 3008) is { Variable1: 3, Completed: true },
            "Snotspill did not open the room after taking the Tavern Sign.", 20);
    }

    private async Task SpeakToCathedralQuestMonster(Main main, uint unique, uint quest, int message)
    {
        var monster = CathedralQuestMonster(main.ObservedSnapshot!, 4, unique);
        var spot = new ObjectSnapshot { LevelId = 4, PositionX = monster.PositionX, PositionY = monster.PositionY };
        await MoveAdjacentToNativePosition(main, _ => spot, NativeObjectObstruction(main, spot, pickup: true), pickup: true);
        var start = main.ObservedRecentEventSequenceEnd;
        var previous = main.ObservedLastQueuedSequence;
        await ClickWorld(main, monster.PositionX, monster.PositionY);
        await FinishNativeQuestSpeech(main, quest, message, start, previous);
    }

    private async Task HearNativeQuestSpeech(Main main, uint quest, int message, Func<Vector2> position)
    {
        var start = main.ObservedRecentEventSequenceEnd;
        var previous = main.ObservedLastQueuedSequence;
        await Click(position);
        await FinishNativeQuestSpeech(main, quest, message, start, previous);
    }

    private async Task FinishNativeQuestSpeech(Main main, uint quest, int message, ulong start, ulong previous)
    {
        await AcceptedAndSettled(main, previous, $"Speak quest line {message}");
        try {
            await Until(() => main.ObservedRecentEventSequenceEnd > start
                && main.ObservedRecentEvents.Any(item => item.Dialogue is { } speech && speech.QuestId == quest && speech.MessageId == message),
                $"Quest {quest} omitted native speech {message}.", 10);
        } catch (InvalidOperationException exception) {
            var heard = string.Join(", ", main.ObservedRecentEvents.Where(item => item.Dialogue is not null)
                .Select(item => $"{item.Dialogue.QuestId}/{item.Dialogue.MessageId}"));
            throw new InvalidOperationException($"{exception.Message} Recent quest/line pairs: {(heard.Length == 0 ? "none" : heard)}.", exception);
        }
        await ClickPresentationControl(main, "CloseNativeDialogue");
    }

    private async Task LeaveCathedralQuestMonsterSight(Main main, uint unique, int nextSpeech)
    {
        var snapshot = main.ObservedSnapshot!;
        var player = snapshot.Players.Single();
        var target = CathedralQuestMonster(snapshot, 4, unique);
        var geometry = DepthGeometry(main, 4);
        // Walk toward the farthest reachable stair, which leaves the actor's sight without changing floors. Stop as soon as
        // the actor offers its next line: on seed 0 the whole way is 82 tiles each way, three times over.
        var escape = NativeObjectApproachPath.FarthestReachableStair(snapshot, geometry, target.PositionX, target.PositionY)
            ?? throw new NativeObjectApproachUnavailableException($"No L4 stair is reachable to leave the sight of unique {unique}.");
        var spot = new ObjectSnapshot { LevelId = player.LevelId, PositionX = escape.TriggerX, PositionY = escape.TriggerY };
        await MoveAdjacentToNativePosition(main, current => NativeObjectApproachPath.UntilReached(current, spot,
            CathedralQuestMonster(current, 4, unique).DialogueMessageId == nextSpeech),
            ResolveObstruction(main, spot, pickup: true), pickup: true);
        GD.Print($"Native L4 unique {unique}: left its sight for speech {nextSpeech} at tick {main.ObservedSnapshot!.Tick}, "
            + $"hero ({main.ObservedSnapshot.Players.Single().PositionX},{main.ObservedSnapshot.Players.Single().PositionY}).");
        await Until(() => CathedralQuestMonster(main.ObservedSnapshot!, 4, unique).DialogueMessageId == nextSpeech,
            $"Unique {unique} never offered speech {nextSpeech} after the Warrior left its sight.", 10);
    }

    private Func<bool, Task<bool>> ResolveObstruction(Main main, ObjectSnapshot spot, bool openDoors = true, bool pickup = false) => async blocked => {
        if (!blocked) return false;
        var snapshot = main.ObservedSnapshot!;
        var geometry = DepthGeometry(main, spot.LevelId);
        // Open only a closed door on the route; an interrupted step must not detour to the nearest unrelated door.
        if (openDoors && NativeObjectApproachPath.ApproachDoor(snapshot, geometry, spot, pickup) is { } door) {
            await OpenNativeCathedralApproachDoorAsync(main, door, "the quest approach");
            return true;
        }
        if (NativeObjectApproachPath.FirstRouteBlocker(snapshot, geometry, spot.PositionX, spot.PositionY) is not { DialogueMessageId: 0 } monster)
            return false;
        var (killed, _) = await AttackNativeWarriorTargetAsync(main, spot.LevelId, monster.EntityId, NativeWarriorAttacksPerFloor);
        return killed is not null;
    };
}
