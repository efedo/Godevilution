using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task VerifyNativeBetrayerAsync(Main main, string directory, string phase, Evidence? previous,
        bool continueToL16 = false)
    {
        const uint questId = NativeSetLevelPresentation.BetrayerQuestId;
        const uint lair = NativeSetLevelPresentation.BetrayerLevelId;
        const uint enter = NativeSetLevelPresentation.BetrayerEntrance;
        const uint exit = NativeSetLevelPresentation.BetrayerReturn;
        using var budget = NativeObjectStage(new AcceptanceStageBudget("The Betrayer",
            AcceptanceTickBudget.QuestWallSeconds(AcceptanceTickBudget.HellQuestStageSeconds, main.ObservedIdentity?.TickRateHz)));
        var identity = main.ObservedIdentity!;
        string step;
        ulong? movieCueTick = null, greetingTick = null;
        if (previous is null) {
            Require(Hero().LevelId == 0, "Start the Betrayer journey in Town.");
            await VisitNativeWarriorTownAsync(main);
            await FromTownToL15();
            Require(!Gate().Available && !Warp(15, enter).Available,
                "L15 offered the pentagram or the red portal before Cain received the staff.");
            var stand = FindObject(95);
            await Approach(stand, pickup: true);
            var operation = main.ObservedLastQueuedSequence;
            await ClickWorld(main, stand.PositionX, stand.PositionY);
            await AcceptedObjectOperationAndSettled(main, operation, stand.EntityId, "Operate Lazarus's stand");
            var staff = View().WorldItems.Single(item => item.LevelId == 15 && item.State.ItemIndex == 33);
            await WithNativeObjectRecoveryAsync(main, directory, () => CatacombsQuestPickupAsync(main, staff));
            var returnPortal = await EscapeViaNativeTownPortalAsync(main)
                ? NativeTownPortalRetreat.OwnedPortal(View(), 15)
                    ?? throw new InvalidOperationException("Lazarus's staff trip lost the L15 return portal.")
                : null;
            if (returnPortal is null)
                await RetreatNativeWarriorToTownAsync(main, directory);
            var cain = View().NativeTownResidents.Single(value => value.TownerId == 4);
            var cainTile = Spot(cain.PositionX, cain.PositionY);
            await MoveAdjacentToNativePosition(main, _ => cainTile);
            await HearNativeQuestSpeech(main, questId, 23, () => CaptureResidentPoint(main, cain.PositionX, cain.PositionY));
            Require(Hero().Inventory.All(item => item.State.ItemIndex != 33) && Quest() is { Initial: false, Unavailable: false, Logged: true, Variable1: 2 },
                "Cain did not consume the staff and activate the Betrayer quest.");
            await VisitNativeWarriorTownAsync(main);
            if (returnPortal is null)
                await FromTownToL15();
            else
                await NativeTownPortalRetreat.ReturnAsync(returnPortal, View, () => CheckNativeJourneySafetyAsync(main),
                    portal => EnterNativeEscapePortalAsync(main, portal));
            Require(!Gate().Available && Warp(15, enter).Available, "Cain's turn-in opened the wrong L15 route.");
            await TravelCathedralRoute(main, directory, enter, lair, stopEarly: false, minimumDistinctPositions: 1);
            Require((Hero().PositionX, Hero().PositionY) == (35, 36) && Geometry(lair).NativeSetLevel?.RenderDepth == 1,
                "The red portal did not enter the native lair.");
            Require(!Warp(lair, exit).Available, "The peaceful lair already offered a return portal.");
            foreach (var (x, y, targetX, targetY) in new[] { (26, 45, 27, 29), (45, 46, 43, 29) }) {
                await WalkTo(x, y + 1);
                var book = View().Objects.Single(value => value.LevelId == lair && (value.PositionX, value.PositionY) == (x, y));
                var sequence = main.ObservedLastQueuedSequence;
                await ClickWorld(main, x, y);
                await AcceptedObjectOperationAndSettled(main, sequence, book.EntityId, "Read the Book of Vileness");
                await Until(() => (Hero().PositionX, Hero().PositionY) == (targetX, targetY),
                    "A Book of Vileness did not phase the player to its native alcove.");
            }
            VerifyPeacefulLair();
            if (continueToL16) {
                await DefeatLairAsync();
                await ReturnThroughPentagramAsync();
                return;
            }
            step = "before-greeting";
        } else {
            Require(identity.ContentManifestHash == previous.ContentHash && identity.RulesetIdentityHash == previous.RulesetHash
                && (Hero().EntityId, Hero().LevelId, Hero().PositionX, Hero().PositionY, main.ObservedLastQueuedSequence)
                    == (previous.EntityId, previous.LevelId, previous.X, previous.Y, previous.Sequence),
                "The fresh host changed the Betrayer checkpoint before input.");
            if (!Quest().Completed) {
                VerifyPeacefulLair();
                Require(View().Objects.Count(value => value.LevelId == lair && value.NativeObjectId == 25 && value.Activated) == 2,
                    "Fresh-host resume lost a Book of Vileness operation.");
                await DefeatLairAsync();
                step = "after-kill";
            } else {
                await ReturnThroughPentagramAsync();
                step = "pentagram";
            }
        }
        var hero = Hero();
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Step = step, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, hero.EntityId, ClassId = hero.CharacterClassId,
            MovieCueTick = movieCueTick, GreetingTick = greetingTick,
            hero.LevelId, X = hero.PositionX, Y = hero.PositionY, Sequence = main.ObservedLastQueuedSequence,
        });
        GD.Print("Native Betrayer checkpoint: " + step);

        Snapshot View() => main.ObservedSnapshot!;
        PlayerSnapshot Hero() => View().Players.Single();
        QuestSnapshot Quest() => View().Quests.Single(value => value.QuestId == questId);
        LevelGeometrySnapshot Geometry(uint id) => View().LevelGeometry.Single(value => value.LevelId == id);
        WarpTriggerSnapshot Warp(uint level, uint id) => Geometry(level).WarpTriggers.Single(value => value.WarpId == id);
        WarpTriggerSnapshot Gate() => Geometry(15).WarpTriggers.Single(value => value.TargetLevelId == 16);
        MonsterSnapshot Monster(uint unique) => View().Monsters.Single(value => value.LevelId == lair
            && value.HasNativeUniqueType && value.NativeUniqueType == unique && value.Alive);
        ObjectSnapshot FindObject(uint id) => View().Objects.Single(value =>
            value.NativeObjectId == id && value.LevelId == Hero().LevelId);
        ObjectSnapshot Spot(int x, int y) => new() { LevelId = Hero().LevelId, PositionX = x, PositionY = y };
        Task Travel(uint level) => TravelNativeWarriorAsync(main, directory, level, flee: Hero().LevelId == 0);
        Task Approach(ObjectSnapshot spot, bool pickup = false)
            => WithNativeObjectRecoveryAsync(main, directory,
                () => MoveAdjacentToNativePosition(main, _ => spot, ResolveObstruction(main, spot), pickup: pickup));

        async Task FromTownToL15()
        {
            await Travel(13);
            if (NativeRetreatRoute.ClosedHellArmoryTome(View(), 14) is { } tome) {
                await Approach(tome);
                var events = main.ObservedRecentEventSequenceEnd;
                var sequence = main.ObservedLastQueuedSequence;
                await ClickWorld(main, tome.PositionX, tome.PositionY);
                await FinishNativeQuestSpeech(main, tome.QuestId, 238, events, sequence);
                var opened = View();
                Require(opened.Quests.Single(value => value.QuestId == tome.QuestId) is { Logged: true, Variable1: >= 1 }
                    && opened.Objects.Single(value => value.EntityId == tome.EntityId).AnimationFrame == tome.AnimationFrame + 1,
                    "The Steel Tome did not open the Warlord's armory for descent to L14.");
            }
            await Travel(14);
            await Travel(15);
        }

        void VerifyPeacefulLair()
        {
            Require(Quest() is { Initial: false, Unavailable: false, Variable1: 3 } && !Warp(lair, exit).Available,
                "The native lair left its peaceful phase before both books and the middle circle.");
            foreach (var unique in new uint[] { 4, 5, 6 })
                Require(Monster(unique).DialogueMessageId == 35, $"The Betrayer actor {unique} was already hostile.");
        }

        async Task DefeatLairAsync()
        {
            Require(main.ObservedBetrayerMovieCueTick is null, "The Fprst3 cue preceded the middle circle.");
            var events = main.ObservedRecentEventSequenceEnd;
            await WalkTo(35, 36, phaseDestination: (35, 46));
            await Until(() => (greetingTick = main.ObservedBetrayerGreetingTickSince(events)).HasValue,
                "Lazarus did not speak his native greeting.", 30);
            movieCueTick = main.ObservedBetrayerMovieCueTick;
            Require(NativeBetrayerMovieCue.PrecedesGreeting(movieCueTick, greetingTick),
                $"The authoritative Fprst3 cue ({movieCueTick}) did not precede Lazarus's greeting ({greetingTick}).");
            await Until(() => Quest().Variable1 == 6 && Monster(4).DialogueMessageId == 0,
                "Lazarus did not open the fight after his greeting.", 30);
            foreach (var unique in new uint[] { 4, 5, 6 })
                await DefeatNativeCampaignUnique(main, lair, unique);
            Require(Quest().Completed && Warp(lair, exit).Available, "Defeating Lazarus did not open the return portal.");
        }

        async Task ReturnThroughPentagramAsync()
        {
            Require(Quest().Variable1 == 7 && Warp(lair, exit).Available
                && View().Monsters.All(value => value.LevelId != lair || !value.HasNativeUniqueType
                    || value.NativeUniqueType is not (4 or 5 or 6) || !value.Alive),
                "The lair victory or its return portal was missing.");
            var route = Warp(lair, exit);
            await TravelCathedralRoute(main, directory, exit, 15, stopEarly: false, minimumDistinctPositions: 1);
            Require((Hero().PositionX, Hero().PositionY) == (route.TargetX, route.TargetY) && Gate().Available,
                "Lazarus's portal did not return to the native L15 tile or unlock the pentagram.");
            await TravelCathedralRoute(main, directory, Gate().WarpId, 16, stopEarly: false, minimumDistinctPositions: 1);
        }

        async Task WalkTo(int x, int y, (int X, int Y)? phaseDestination = null)
        {
            if ((Hero().PositionX, Hero().PositionY) == (x, y) && phaseDestination is null) return;
            var spot = Spot(x, y);
            await MoveAdjacentToNativePosition(main, _ => spot, ResolveObstruction(main, spot, pickup: true), pickup: true);
            await ClickWorld(main, x, y);
            await Until(() => Hero().Life > 0 && (Hero().PositionX, Hero().PositionY) == (phaseDestination ?? (x, y)),
                $"The Warrior did not walk to the Betrayer circle at ({x},{y}).");
        }
    }
}
