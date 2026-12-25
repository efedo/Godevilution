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
        var identity = main.ObservedIdentity!;
        var warrior = Hero();
        if (previous is null) {
            Require(warrior.LevelId == 0, "The Diablo campaign must start in Town.");
            await VerifyNativeBetrayerAsync(main, directory, phase, previous: null, continueToL16: true);
            Require(Hero().LevelId == floor, "The Betrayer pentagram did not admit the Diablo journey to L16.");

            using var stage = NativeObjectStage(new AcceptanceStageBudget("Diablo seals and fight",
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
            var boss = Snapshot().Monsters.Single(value => value.LevelId == floor
                && value.HasNativeMonsterType && value.NativeMonsterType == NativeDiabloPresentation.MonsterType);
            GD.Print($"L16 seals open; fighting Diablo at ({boss.PositionX},{boss.PositionY}) from ({Hero().PositionX},{Hero().PositionY}).");
            // His quads hold large packs and each attempt ends with one kill, so the total allows more than a lair unique's.
            await DefeatNativeCampaignBossAsync(main, floor, "Diablo", monster => monster.EntityId == boss.EntityId,
                snapshot => snapshot.VictoryTriggered, totalLimit: 120, deepRestock: true);
            Require(Snapshot().VictoryTriggered && NativeDiabloPresentation.DyingBoss(Snapshot(), floor)?.EntityId == boss.EntityId,
                "The Warrior did not defeat native Diablo.");
            await Until(() => Snapshot().Tick >= Snapshot().NativeDiabloEndingTick && Hero().CombatMode == PlayerCombatMode.Quit,
                "The host did not finish the native Diablo death sequence.", 15);
        } else {
            RequireNativeQuestResume(main, "Diablo", previous);
        }

        if (previous is null) {
            await Until(() => main.ObservedHeadlessDiabloEnding is not null,
                "The native ending did not archive victory and admit the movie program.", 100);
            var movies = main.ObservedHeadlessDiabloEnding!.Select(step => step.Id.ToString());
            Require(movies.SequenceEqual(new[] { "Diabvic2", "Diabend", "Loopdend" }),
                "The archived Warrior victory did not queue its class ending and credits.");
        } else {
            Require(main.ObservedHeadlessDiabloEnding is null,
                "Loading completed victory queued a second ending.");
        }
        var savedPath = Path.Combine(directory, "diablo-victory.zip");
        Require(File.Exists(savedPath), "Save Game did not publish the solo victory archive.");
        using (var saved = ZipFile.OpenRead(savedPath))
            Require(saved.GetEntry("authoritative-cohort.json") is { Length: > 0 },
                "The solo victory archive has no checkpoint.");
        using var archive = File.OpenRead(savedPath);
        var archiveHash = Convert.ToHexString(SHA256.HashData(archive));
        if (previous is not null)
            Require(archiveHash == previous.DiabloArchiveSha256, "The fresh host changed the solo victory archive.");

        // The victorious hero stays in Quit mode, so only the command cursor can settle.
        (warrior, var checkpoint) = await SettleNativeQuestCheckpointAsync(main, "Diablo", settlePlayer: false);
        Require(warrior.LevelId == floor && warrior.DiabloKillLevel >= 1
            && Snapshot().NativeDiabloEndingTick > 0 && Snapshot().Tick >= Snapshot().NativeDiabloEndingTick
            && Snapshot().Quests.Single(value => value.QuestId == questId).Completed
            && Seals().ToArray() is { Length: nativeSealCount } seals && seals.All(value => value.Activated),
            "The ending boundary, Diablo kill rank or activated seals were missing.");
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = warrior.EntityId, ClassId = warrior.CharacterClassId,
            warrior.LevelId, X = warrior.PositionX, Y = warrior.PositionY, Sequence = checkpoint,
            warrior.DiabloKillLevel, Snapshot().NativeDiabloEndingTick, DiabloArchiveSha256 = archiveHash,
            EndingProgram = main.ObservedHeadlessDiabloEnding?.Select(step => step.Id.ToString()).ToArray(),
            WindowedPlaybackVerified = false,
        });

        Snapshot Snapshot() => main.ObservedSnapshot!;
        PlayerSnapshot Hero() => Snapshot().Players.Single();
        IEnumerable<ObjectSnapshot> Seals() => Snapshot().Objects.Where(value => value.LevelId == floor
            && value.NativeObjectId == sealType && value.QuestId == questId);
    }
}
