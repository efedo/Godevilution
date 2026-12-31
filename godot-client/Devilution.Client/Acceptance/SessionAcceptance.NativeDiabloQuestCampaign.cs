using System.IO.Compression;
using System.Security.Cryptography;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task VerifyNativeCampaignDiabloAsync(Main main, string directory, string phase, Evidence? previous)
    {
        const uint questId = 3006, sealType = 28, floor = NativeDiabloPresentation.Level;
        const int nativeSealCount = 4;
        // Three launches: open the seals and save in Town, defeat Diablo from that save, then reload the victory.
        var fight = previous is { DiabloArchiveSha256: null };
        // The launcher's -Visible opens a window for the fight only.
        var windowed = fight && DisplayServer.GetName() != "headless";
        var identity = main.ObservedIdentity!;
        var warrior = Hero();
        if (previous is null) {
            Require(warrior.LevelId == 0, "The Diablo campaign must start in Town.");
            await VerifyNativeBetrayerAsync(main, directory, phase, previous: null, continueToL16: true);
            Require(Hero().LevelId == floor, "The Betrayer pentagram did not admit the Diablo journey to L16.");

            using var stage = NativeObjectStage(new AcceptanceStageBudget("Diablo seals",
                AcceptanceTickBudget.QuestWallSeconds(AcceptanceTickBudget.DiabloQuestFloorSeconds, main.ObservedIdentity?.TickRateHz)));
            var pending = Seals().Where(value => !value.Activated).ToDictionary(value => value.EntityId);
            Require(pending.Count == nativeSealCount, "L16 did not start with all four native seals.");
            while (pending.Count > 0) {
                var operated = false;
                foreach (var candidate in pending.Values.OrderBy(value => NativeDistance(Hero().PositionX, Hero().PositionY,
                             value.PositionX, value.PositionY)).ToArray()) {
                    try {
                        // Only the walk is replayed after a Town restock, never the seal operation.
                        await WithNativeQuestFightRecoveryAsync(main,
                            () => MoveAdjacentToNativePosition(main, _ => candidate, ResolveObstruction(main, candidate)), deepRestock: true);
                    } catch (InvalidOperationException failure) when (failure is not NativeWarriorRetreatException
                        && Hero() is { Life: > 0, LevelId: floor }) {
                        GD.Print($"L16 seal {candidate.EntityId} is not reachable yet: {failure.Message}");
                        continue;
                    }
                    var sequence = main.ObservedLastQueuedSequence;
                    await ClickWorld(main, candidate.PositionX, candidate.PositionY);
                    await AcceptedObjectOperationAndSettled(main, sequence, candidate.EntityId, "Operate the L16 seal");
                    var current = Seals().Single(value => value.EntityId == candidate.EntityId);
                    Require(current.Activated && current.AnimationFrame == candidate.AnimationFrame + 1,
                        $"L16 seal {candidate.EntityId} did not change to its native activated frame.");
                    pending.Remove(candidate.EntityId);
                    nativeCavesCombatRecovery.Progressed(floor); // The two-restock limit applies per seal.
                    operated = true;
                    break;
                }
                Require(operated, "None of the remaining native L16 seals was reachable.");
            }
            // Town is the one place where the next host restores a hero that nothing has attacked in between.
            Require(await EscapeViaNativeTownPortalAsync(main), "The Warrior could not leave L16 by Town Portal after the seals.");
            await VisitNativeWarriorTownAsync(main);
            var (saved, sequenceAtSave) = await SettleNativeQuestCheckpointAsync(main, "Diablo");
            Require(saved.LevelId == 0 && NativeTownPortalRetreat.OwnedPortal(Snapshot(), floor) is not null,
                "The Diablo checkpoint lost its L16 return portal.");
            WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
                Passed = true, Step = "seals-open", Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
                RulesetHash = identity.RulesetIdentityHash, saved.EntityId, ClassId = saved.CharacterClassId,
                saved.LevelId, X = saved.PositionX, Y = saved.PositionY, Sequence = sequenceAtSave,
            });
            GD.Print("Native Diablo checkpoint: seals-open");
            return;
        }
        RequireNativeQuestResume(main, "Diablo", previous);
        if (fight) {
            using var stage = NativeObjectStage(new AcceptanceStageBudget("Diablo fight",
                AcceptanceTickBudget.QuestWallSeconds(AcceptanceTickBudget.DiabloQuestFloorSeconds, main.ObservedIdentity?.TickRateHz)));
            var portal = NativeTownPortalRetreat.OwnedPortal(Snapshot(), floor)
                ?? throw new InvalidOperationException("The fresh host lost the L16 return portal.");
            await NativeTownPortalRetreat.ReturnAsync(portal, Snapshot, () => CheckNativeJourneySafetyAsync(main),
                value => EnterNativeEscapePortalAsync(main, value));
            Require(Seals().Count(value => value.Activated) == nativeSealCount, "The fresh host closed an L16 seal.");
            var boss = Snapshot().Monsters.Single(value => value.LevelId == floor
                && value.HasNativeMonsterType && value.NativeMonsterType == NativeDiabloPresentation.MonsterType);
            GD.Print($"L16 seals open; fighting Diablo at ({boss.PositionX},{boss.PositionY}) from ({Hero().PositionX},{Hero().PositionY}).");
            var route = NativeObjectApproachPath.Find(Snapshot(), DepthGeometry(main, floor),
                new ObjectSnapshot { LevelId = floor, PositionX = boss.PositionX, PositionY = boss.PositionY },
                pickup: true, allowClosedDoors: true, ignoreActors: true);
            Require(route is not null, "All four L16 seals are open, but no ordinary route reaches Diablo.");
            GD.Print($"L16 route to Diablo: {route!.Count} steps.");
            if (windowed) await Capture(Path.Combine(directory, "ending-00-lair.png"));
            // His quads hold large packs and each attempt ends with one kill, so the total allows more than a lair unique's.
            await DefeatNativeCampaignBossAsync(main, floor, "Diablo", monster => monster.EntityId == boss.EntityId,
                snapshot => snapshot.VictoryTriggered, totalLimit: 120, deepRestock: true, walkFirst: true);
            Require(Snapshot().VictoryTriggered && NativeDiabloPresentation.DyingBoss(Snapshot(), floor)?.EntityId == boss.EntityId,
                "The Warrior did not defeat native Diablo.");
            if (windowed) await Capture(Path.Combine(directory, "ending-00-diablo-dying.png"));
            await Until(() => Snapshot().Tick >= Snapshot().NativeDiabloEndingTick && Hero().CombatMode == PlayerCombatMode.Quit,
                "The host did not finish the native Diablo death sequence.", 15);
        }

        EndingMovieCapture[]? playback = null;
        if (fight) {
            await Until(() => main.ObservedDiabloEnding is not null,
                "The native ending did not archive victory and admit the movie program.", 100);
            var movies = main.ObservedDiabloEnding!.Select(step => step.Id.ToString());
            var classMovie = Hero().CharacterClassId switch { 0 => "Diabvic2", 1 => "Diabvic3", 2 => "Diabvic1", _ => "" };
            Require(movies.SequenceEqual(new[] { classMovie, "Diabend", "Loopdend" }),
                "The archived victory did not queue its class ending and credits.");
            if (windowed) playback = await CaptureNativeEndingAsync(main, directory);
        } else {
            Require(main.ObservedDiabloEnding is null,
                "Loading completed victory queued a second ending.");
        }
        var savedPath = Path.Combine(directory, "diablo-victory.zip");
        Require(File.Exists(savedPath), "Save Game did not publish the solo victory archive.");
        using (var saved = ZipFile.OpenRead(savedPath))
            Require(saved.GetEntry("authoritative-cohort.json") is { Length: > 0 },
                "The solo victory archive has no checkpoint.");
        using var archive = File.OpenRead(savedPath);
        var archiveHash = Convert.ToHexString(SHA256.HashData(archive));
        if (!fight)
            Require(archiveHash == previous.DiabloArchiveSha256, "The fresh host changed the solo victory archive.");

        // The victorious hero stays in Quit mode, so only the command cursor can settle.
        (warrior, var checkpoint) = await SettleNativeQuestCheckpointAsync(main, "Diablo", settlePlayer: false);
        Require(warrior.LevelId == floor && warrior.DiabloKillLevel >= 1
            && Snapshot().NativeDiabloEndingTick > 0 && Snapshot().Tick >= Snapshot().NativeDiabloEndingTick
            && Snapshot().Quests.Single(value => value.QuestId == questId).Completed
            && Seals().ToArray() is { Length: nativeSealCount } seals && seals.All(value => value.Activated),
            "The ending boundary, Diablo kill rank or activated seals were missing.");
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Step = fight ? "victory" : "victory-reload", Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = warrior.EntityId, ClassId = warrior.CharacterClassId,
            warrior.LevelId, X = warrior.PositionX, Y = warrior.PositionY, Sequence = checkpoint,
            warrior.DiabloKillLevel, Snapshot().NativeDiabloEndingTick, DiabloArchiveSha256 = archiveHash,
            EndingProgram = main.ObservedDiabloEnding?.Select(step => step.Id.ToString()).ToArray(),
            WindowedPlaybackVerified = playback is not null, Movies = playback,
        });

        Snapshot Snapshot() => main.ObservedSnapshot!;
        PlayerSnapshot Hero() => Snapshot().Players.Single();
        IEnumerable<ObjectSnapshot> Seals() => Snapshot().Objects.Where(value => value.LevelId == floor
            && value.NativeObjectId == sealType && value.QuestId == questId);
    }
}
