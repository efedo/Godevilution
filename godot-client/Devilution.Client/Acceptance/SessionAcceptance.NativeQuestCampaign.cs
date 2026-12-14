using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    // Quest objective approaches fight back and heal during their single-tile walks (see MoveAdjacentToNativePosition).
    private bool nativeQuestTactics;
    // Cathedral, Catacombs and set-level quests restock in Town before spending the last healing potions.
    private bool nativeShallowQuest;
    /** Shallow quests buy ordinary potions and a spare scroll, whatever floors their setup profile allows. */
    private uint NativeWarriorRestockDepth => nativeShallowQuest ? 8U : NativeWarriorDeepestFloor;

    private async Task RunNativeQuestStageAsync(Main main, string directory, string phase, Evidence? previous)
    {
        nativeQuestTactics = true;
        nativeCombatPace = new();
        nativeShallowQuest = NativeJourneySafety.IsShallowQuestStage(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_QUEST_STAGE"));
        try {
            if (nativeShallowQuest && previous is null) {
                Require(main.ObservedSnapshot!.Players.Single().LevelId == 0, "A shallow quest stage must start in Town.");
                await VisitNativeWarriorTownAsync(main);
            }
            await RunNativeQuestStageCoreAsync(main, directory, phase, previous);
        } finally {
            nativeQuestTactics = false;
            nativeShallowQuest = false;
        }
    }

    private async Task RunNativeQuestStageCoreAsync(Main main, string directory, string phase, Evidence? previous)
    {
        var stage = System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_QUEST_STAGE");
        switch (stage?.ToLowerInvariant()) {
        case "town":
            await VerifyNativeCampaignTownAsync(main, directory, phase, previous);
            break;
        case "cathedral":
            await VerifyNativeCampaignCathedralAsync(main, directory, phase, previous);
            break;
        case "catacombs":
            await VerifyNativeCampaignCatacombsAsync(main, directory, phase, previous);
            break;
        case "setlevels":
            await VerifyNativeQuestSetLevelAsync(main, directory, phase, previous);
            break;
        case "caves":
            await VerifyNativeCampaignCavesAsync(main, directory, phase, previous);
            break;
        case "hell":
            await VerifyNativeCampaignHellAsync(main, directory, phase, previous);
            break;
        case "betrayer":
            await VerifyNativeBetrayerAsync(main, directory, phase, previous);
            break;
        case "diablo":
            await VerifyNativeCampaignDiabloAsync(main, directory, phase, previous);
            break;
        default:
            throw new InvalidOperationException($"Unsupported native quest stage '{stage}'.");
        }
    }

    /** The command cursor a resumed session received in its admitted ServerHello; null for a new session. */
    private static ulong? RestoredNativeQuestSequence(Main main)
        => main.ObservedInitialConnection is {
            AdmissionCompleted: true, ServerHello: { ResumedSessionMatched: true } hello,
        } ? hello.LastClientSequence : null;

    private static void RequireNativeQuestResume(Main main, string stage, Evidence saved, params NativeQuestResume.Value[] progress)
    {
        var identity = main.ObservedIdentity!;
        var hero = main.ObservedSnapshot!.Players.Single();
        var changed = NativeQuestResume.Differences(ObserveNativeCommandBoundary(main), RestoredNativeQuestSequence(main), saved.Sequence, [
            new("content", saved.ContentHash, identity.ContentManifestHash),
            new("ruleset", saved.RulesetHash, identity.RulesetIdentityHash),
            new("hero", saved.EntityId, hero.EntityId),
            new("level", saved.LevelId, hero.LevelId),
            new("position", (saved.X, saved.Y), (hero.PositionX, hero.PositionY)),
            .. progress,
        ]);
        Require(changed is null, $"The fresh host changed the {stage} checkpoint before input: {changed}.");
    }

    /** Save evidence only from a settled boundary: later receipts or steps would move the cursor or the hero. */
    private async Task<(PlayerSnapshot Hero, ulong Sequence)> SettleNativeQuestCheckpointAsync(Main main, string stage,
        bool settlePlayer = true)
    {
        AcceptanceCommandBoundary.Observation checkpoint = default;
        await Until(() => {
            checkpoint = ObserveNativeCommandBoundary(main);
            AcceptanceCommandBoundary.RequireAlive(checkpoint, $"The {stage} checkpoint");
            return checkpoint.CommandsAdmitted && (!settlePlayer || checkpoint.PlayerSettled);
        }, $"The {stage} stage did not reach a settled checkpoint.", stageSeconds: 10);
        return (checkpoint.Player!, checkpoint.Receipt?.ClientSequence ?? RestoredNativeQuestSequence(main) ?? 0);
    }

    private async Task VerifyNativeCampaignTownAsync(Main main, string directory, string phase, Evidence? previous)
    {
        const uint butcherId = 3007;
        const int woundedSpeech = 63; // TEXT_BUTCH9, zero-based row in textdat.tsv.
        var initial = main.ObservedSnapshot!;
        var player = initial.Players.Single();
        var identity = main.ObservedIdentity!;
        Require(player.LevelId == 0 && initial.Quests.Any(quest => quest.QuestId == butcherId),
            "The quest campaign did not start in Town.");
        var wounded = initial.NativeTownResidents.SingleOrDefault(towner => towner.TownerId == 2);
        Require(wounded is { PositionX: 24, PositionY: 32 }, "This campaign seed did not select the Butcher.");
        var firstSequence = main.ObservedLastQueuedSequence;
        var heard = false;
        if (previous is null) {
            Require(initial.Quests.Single(quest => quest.QuestId == butcherId) is { Initial: true, Logged: false },
                "The Butcher must be unlogged before the Wounded Townsman speaks.");
            await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                LevelId = 0, PositionX = wounded!.PositionX, PositionY = wounded.PositionY,
            });
            await Until(() => main.ObservedNativeTownerDrawing.Any(draw => draw.TownerId == 2 && draw.NativeArt),
                "The Wounded Townsman did not draw with native art.", 5);
            var mixer = main.GetNode<NativeAudioMixer>("NativeAudio");
            var speech = NativeTownDialogue.Speech(woundedSpeech)!;
            Require(mixer.Catalog?.TryGetDialogue(speech.Symbol, out _) == true, "The Wounded Townsman speech is missing.");
            var priorEvent = main.ObservedRecentEventSequenceEnd;
            var sequence = main.ObservedLastQueuedSequence;
            await Click(() => CaptureResidentPoint(main, wounded!.PositionX, wounded.PositionY));
            await AcceptedAndSettled(main, sequence, "Talk to the Wounded Townsman");
            var hud = main.GetChildren().OfType<HudPresentation>().Single();
            await Until(() => main.ObservedRecentEventSequenceEnd > priorEvent
                && main.ObservedRecentEvents.Any(message => message.Dialogue is { } line
                    && line.QuestId == butcherId && line.MessageId == woundedSpeech && line.Text == speech.Text)
                && hud.NativeDialogueTextPaints && mixer.Catalog!.TryGetDialogue(speech.Symbol, out var clip)
                && mixer.IsEffectPlaying(clip.Id), "The Wounded Townsman's native text and speech did not play.", 15);
            heard = true;
            await ClickPresentationControl(main, "CloseNativeDialogue");
        } else {
            Require(identity.ContentManifestHash == previous.ContentHash && identity.RulesetIdentityHash == previous.RulesetHash
                && player.EntityId == previous.EntityId && player.PositionX == previous.X && player.PositionY == previous.Y,
                "The fresh host changed the saved quest campaign or hero position.");
            Require(main.ObservedRecentEvents.All(message => message.Dialogue?.MessageId != woundedSpeech),
                "The fresh host replayed the Wounded Townsman's speech.");
        }
        // Both phases must observe the exact Town introduction before reporting Passed.
        var quest = main.ObservedSnapshot!.Quests.Single(state => state.QuestId == butcherId);
        Require(quest is { Unavailable: false, Initial: false, Completed: false, Logged: true, Variable1: 1, MessageId: woundedSpeech },
            "The Butcher journal does not contain the authoritative introduction.");
        await ClickPresentationControl(main, "NativeQuestsButton");
        var journal = (Control)main.FindChild("NativeQuestLog", true, false);
        await Until(() => journal.IsVisibleInTree() && journal.GetChildren().OfType<Label>()
            .Any(label => label.Text.Contains("The Butcher", StringComparison.Ordinal)), "The native journal omitted The Butcher.", 5);
        if (previous is not null)
            Require(main.ObservedLastQueuedSequence == firstSequence, "The fresh-host quest check sent gameplay input.");
        player = main.ObservedSnapshot!.Players.Single();
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = player.EntityId, ClassId = player.CharacterClassId,
            player.LevelId, X = player.PositionX, Y = player.PositionY, Sequence = main.ObservedLastQueuedSequence,
            Heard = heard, quest.Logged, quest.Variable1, quest.MessageId,
        });
        GD.Print(previous is null ? "Native quest Town: heard the Wounded Townsman and opened The Butcher journal."
            : "Native quest Town: fresh host retained The Butcher journal.");
    }
}
