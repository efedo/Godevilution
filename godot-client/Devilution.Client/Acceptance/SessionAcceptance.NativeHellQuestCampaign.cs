using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record HellQuestEvidence(uint Book, uint OpenFrame, uint Rack, uint RewardSeed);

    private async Task VerifyNativeCampaignHellAsync(Main main, string directory, string phase, Evidence? previous)
    {
        const uint warlord = 3012, lachdanan = 3005, elixir = 2137, veil = 117;
        const uint warlordUnique = 8, lachdananUnique = 7;
        const string stateFile = "hell-quests.json";
        using var stage = NativeObjectStage(new AcceptanceStageBudget("Hell quests",
            AcceptanceTickBudget.QuestWallSeconds(AcceptanceTickBudget.HellQuestStageSeconds, main.ObservedIdentity?.TickRateHz)));
        var identity = main.ObservedIdentity!;
        var restoredSequence = main.ObservedInitialConnection is {
            AdmissionCompleted: true, ServerHello: { ResumedSessionMatched: true } hello,
        } ? hello.LastClientSequence : (ulong?)null;
        var hero = Hero();
        var hasWarlord = !Quest(warlord).Unavailable;
        var hasLachdanan = !Quest(lachdanan).Unavailable;
        Require(hasWarlord || hasLachdanan, "The campaign did not select a Hell side quest.");
        if (previous is null) {
            Require(hero.LevelId == 0, "The Hell quest journey must start in Town.");
            // Like the Betrayer stage: a full belt and Town Portal scrolls, so an L13 escape need not walk through packs.
            await VisitNativeWarriorTownAsync(main);
            await Travel(13);
            var evidence = new HellQuestEvidence(0, 0, 0, 0);
            if (hasWarlord) {
                evidence = await ReadTomeAndFight();
                VerifyArmory(evidence);
            }
            if (hasLachdanan) {
                await Travel(14);
                await Speak(lachdanan, 81, Tile(Monster(lachdananUnique, lachdanan)));
                await Travel(15);
                await PickUp(elixir);
                await Travel(14);
                await Speak(lachdanan, 83, Tile(Monster(lachdananUnique, lachdanan)));
                await Until(() => Quest(lachdanan).Completed && Gone(lachdananUnique),
                    "Lachdanan did not depart after his native thanks.", SpeechCompletionSeconds(83));
                evidence = evidence with { RewardSeed = await PickUp(veil) };
                VerifyReward(evidence);
            }
            WriteEvidence(directory, stateFile, evidence);
        } else {
            var boundary = ObserveNativeCommandBoundary(main);
            Require(identity.ContentManifestHash == previous.ContentHash && identity.RulesetIdentityHash == previous.RulesetHash
                && hero.EntityId == previous.EntityId && hero.LevelId == previous.LevelId
                && hero.PositionX == previous.X && hero.PositionY == previous.Y
                && AcceptanceCommandBoundary.MatchesColdResume(boundary, restoredSequence, previous.Sequence),
                $"The fresh host changed the Hell quest checkpoint before input. Expected content={previous.ContentHash}, "
                + $"ruleset={previous.RulesetHash}, hero={previous.EntityId}/L{previous.LevelId}/({previous.X},{previous.Y}), "
                + $"cursor={previous.Sequence}; observed content={identity.ContentManifestHash}, ruleset={identity.RulesetIdentityHash}, "
                + $"hero={hero.EntityId}/L{hero.LevelId}/({hero.PositionX},{hero.PositionY}), ServerHello cursor={restoredSequence}; "
                + boundary.Describe());
            var evidence = JsonSerializer.Deserialize<HellQuestEvidence>(System.IO.File.ReadAllText(
                System.IO.Path.Combine(directory, stateFile)))!;
            if (hasLachdanan)
                VerifyReward(evidence);
            if (hasWarlord) {
                if (hero.LevelId != 13)
                    await Travel(13);
                VerifyArmory(evidence);
            }
        }

        AcceptanceCommandBoundary.Observation checkpoint = default;
        await Until(() => {
            checkpoint = ObserveNativeCommandBoundary(main);
            AcceptanceCommandBoundary.RequireAlive(checkpoint, "The Hell quest checkpoint");
            return checkpoint.CommandsAdmitted && checkpoint.PlayerSettled;
        }, "The Hell quest did not reach a settled checkpoint.", stageSeconds: 10);
        hero = checkpoint.Player!;
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = hero.EntityId, ClassId = hero.CharacterClassId,
            hero.LevelId, X = hero.PositionX, Y = hero.PositionY,
            Sequence = checkpoint.Receipt?.ClientSequence ?? restoredSequence ?? 0,
            WarlordComplete = Quest(warlord).Completed, LachdananComplete = Quest(lachdanan).Completed,
        });

        Snapshot Snapshot() => main.ObservedSnapshot!;
        QuestSnapshot Quest(uint id) => Snapshot().Quests.Single(value => value.QuestId == id);
        PlayerSnapshot Hero() => Snapshot().Players.Single();
        MonsterSnapshot Monster(uint unique, uint quest) => NativeQuestUniqueState.Require(Snapshot(), Hero().LevelId, unique, quest);
        bool Gone(uint unique) => Snapshot().Monsters.All(value =>
            value.LevelId != Hero().LevelId || !value.HasNativeUniqueType || value.NativeUniqueType != unique || value.HitPoints == 0);
        static ObjectSnapshot Tile(MonsterSnapshot target) => new() {
            LevelId = target.LevelId, PositionX = target.PositionX, PositionY = target.PositionY,
        };
        Task Travel(uint depth) => TravelNativeWarriorAsync(main, directory, depth, flee: Hero().LevelId == 0 || depth < Hero().LevelId);
        Task Approach(ObjectSnapshot spot)
            => WithNativeObjectRecoveryAsync(main, directory,
                () => MoveAdjacentToNativePosition(main, _ => spot, ResolveObstruction(main, spot)));

        async Task Speak(uint quest, int message, ObjectSnapshot spot)
        {
            await Approach(spot);
            var events = main.ObservedRecentEventSequenceEnd;
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, spot.PositionX, spot.PositionY);
            await FinishNativeQuestSpeech(main, quest, message, events, sequence);
        }

        double SpeechCompletionSeconds(int message)
        {
            var symbol = NativeTownDialogue.Speech(message)?.Symbol;
            var catalog = main.GetNode<NativeAudioMixer>("NativeAudio").Catalog;
            if (symbol is null || catalog is null || !catalog.TryGetDialogue(symbol, out var clip))
                throw new InvalidOperationException($"The native audio pack lacks Hell quest speech {message}.");
            return AcceptanceTickBudget.NativeSpeechCompletionSeconds(catalog.DurationSeconds(clip));
        }

        async Task<HellQuestEvidence> ReadTomeAndFight()
        {
            var book = Snapshot().Objects.Single(value => value.LevelId == 13 && value.NativeObjectId == 88);
            await Speak(warlord, 238, book);
            var opened = Snapshot().Objects.Single(value => value.EntityId == book.EntityId);
            Require(opened.AnimationFrame == book.AnimationFrame + 1 && Quest(warlord).Logged,
                "The Steel Tome did not open the Warlord's armory.");
            var rack = Snapshot().Objects.Where(value => value.LevelId == 13 && value.NativeObjectId is 89 or 90
                    && value.NativeThemeObjectInteractable && !value.Activated)
                .OrderBy(value => NativeDistance(Hero().PositionX, Hero().PositionY, value.PositionX, value.PositionY)).First();
            await Approach(rack);
            var before = Snapshot().WorldItems.Where(value => value.LevelId == 13).Select(value => value.EntityId).ToHashSet();
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, rack.PositionX, rack.PositionY);
            await AcceptedObjectOperationAndSettled(main, sequence, rack.EntityId, "Loot the Warlord's armory");
            Require(Snapshot().WorldItems.Any(value => value.LevelId == 13 && !before.Contains(value.EntityId)),
                "The armory rack did not produce native loot.");
            // The tome frees the Warlord. Once his taunt ends he can reach the hero during the rack approach,
            // and that walk's fight-back may already have killed him.
            if (WarlordDefeated()) return Finished();
            var boss = Monster(warlordUnique, warlord);
            if (boss.DialogueMessageId != 0) {
                await Approach(Tile(boss));
                await Until(() => WarlordDefeated()
                        || Quest(warlord).Variable1 == 3 && Monster(warlordUnique, warlord).DialogueMessageId == 0,
                    "The Warlord did not finish his native taunt and become hostile.", SpeechCompletionSeconds(110));
            }
            // An ordinary combat attempt can kill a surrounding attacker before the Warlord.
            if (!WarlordDefeated())
                await WithNativeObjectRecoveryAsync(main, directory, () => DefeatNativeCampaignUnique(main, 13, warlordUnique));
            return Finished();

            bool WarlordDefeated() => NativeQuestUniqueState.Defeated(Snapshot(), 13, warlordUnique, warlord);
            HellQuestEvidence Finished() => new(opened.EntityId, opened.AnimationFrame, rack.EntityId, 0);
        }

        void VerifyArmory(HellQuestEvidence evidence)
        {
            var snapshot = Snapshot();
            Require(snapshot.Players.Single().LevelId == 13 && Quest(warlord).Completed && Gone(warlordUnique),
                "The L13 armory check did not see the Warlord's defeat.");
            Require(snapshot.Objects.Any(value => value.EntityId == evidence.Book && value.AnimationFrame == evidence.OpenFrame),
                "The Steel Tome and its open armory state were lost.");
            Require(snapshot.Objects.Any(value => value.EntityId == evidence.Rack && value.Activated),
                "The exact used armory rack was lost or became usable again.");
        }

        void VerifyReward(HellQuestEvidence evidence)
            => Require(Hero().LevelId == 14 && Quest(lachdanan).Completed && Gone(lachdananUnique)
                && Hero().Inventory.All(value => value.State.StableItemId != elixir)
                && Hero().Inventory.Count(value => value.State.StableItemId == veil && value.ItemSeed == evidence.RewardSeed) == 1,
                "Lachdanan's departure or his exact reward did not survive.");

        async Task<uint> PickUp(uint stableId)
        {
            var level = Hero().LevelId;
            WorldItemSnapshot? item = null;
            await Until(() => (item = Snapshot().WorldItems.SingleOrDefault(value =>
                value.LevelId == level && value.State.StableItemId == stableId)) is not null,
                $"L{level} did not place Hell quest item {stableId}.", 10);
            var drop = item!;
            var spot = new ObjectSnapshot { LevelId = level, PositionX = drop.PositionX, PositionY = drop.PositionY };
            await WithNativeObjectRecoveryAsync(main, directory, () => MoveAdjacentToNativePosition(main, _ => spot,
                ResolveObstruction(main, spot, pickup: true), pickup: true, requireVisiblePickup: true));
            await ClickNativeQuestItemLabelAsync(main, drop.EntityId, $"Pick up Hell quest item {stableId}");
            Require(Hero().Inventory.Count(value => value.State.StableItemId == stableId && value.ItemSeed == drop.ItemSeed) == 1
                && !NativePickedUpItemIdentity.IsOnFloor(Snapshot(), drop.ItemSeed, stableId),
                $"Hell quest item {stableId} did not move from the floor to the inventory exactly once.");
            return drop.ItemSeed;
        }
    }

    private async Task ClickNativeQuestItemLabelAsync(Main main, uint entityId, string action)
    {
        await PrepareNativeDepthWorldInputAsync(main);
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        var holdAlt = !hud.GroundLabelsVisible(altPressed: false, shiftPressed: false);
        if (holdAlt) SetAlt(true);
        try {
            await Until(() => hud.NativeGroundLabelCenter(entityId) is { } center && main.IsWorldPointer(center),
                $"{action}: the exact ground label did not become clickable.", 5);
            var point = hud.NativeGroundLabelCenter(entityId)!.Value;
            var sequence = main.ObservedLastQueuedSequence;
            PressWorldPointerClick(point, MouseButton.Left);
            await AcceptedWorldInteractionAndSettled(main, sequence, entityId, action,
                Command.IntentOneofCase.PickupWorldItemRequested);
        } finally {
            if (holdAlt) SetAlt(false);
        }

        static void SetAlt(bool pressed)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Alt, PhysicalKeycode = Key.Alt, Pressed = pressed });
            Input.FlushBufferedEvents();
        }
    }
}
