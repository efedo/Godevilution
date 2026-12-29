using System.Security.Cryptography;
using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using Google.Protobuf;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record CatacombsQuestCheckpoint(uint Pedestal, uint Stone, uint Seed, uint Frame, string Pieces);

    private async Task VerifyNativeCampaignCatacombsAsync(Main main, string directory, string phase, Evidence? previous)
    {
        var identity = main.ObservedIdentity!;
        var player = main.ObservedSnapshot!.Players.Single();
        CatacombsQuestCheckpoint checkpoint;
        if (previous is null) {
            Require(player.LevelId == 0 && !Quest(3010).Unavailable && !Quest(3004).Unavailable,
                "The Catacombs quest stage requires all quests selected and a fresh Town hero.");
            for (uint depth = 1; depth <= 4; depth++)
                await TravelNativeWarriorAsync(main, directory, depth);
            await CompleteBannerForCatacombsDescentAsync(main);
            await TravelNativeWarriorAsync(main, directory, 5);

            await CatacombsQuestPickupAsync(main, FindItem(9));
            await TravelNativeWarriorAsync(main, directory, 0);
            var smith = main.ObservedSnapshot!.NativeTownResidents.Single(resident => resident.TownerId == 0);
            await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                LevelId = 0, PositionX = smith.PositionX, PositionY = smith.PositionY,
            });
            await SpeakToSmith(115);
            await SpeakToSmith(117);
            Require(Quest(3001).Completed, "Griswold's native Magic Rock turn-in did not complete.");
            await CatacombsQuestPickupAsync(main, FindItem(8));

            await TravelNativeWarriorAsync(main, directory, 5);
            await TravelNativeWarriorAsync(main, directory, 6);
            await CatacombsQuestOperateAsync(main, FindObject(41), 3015, 235);
            Require(Quest(3015).Logged && !Quest(3015).Completed, "The Chamber of Bone entrance did not open.");

            await TravelNativeWarriorAsync(main, directory, 7);
            var closed = GeometryDigest(main.ObservedSnapshot!, 7);
            await CatacombsQuestOperateAsync(main, FindObject(71), 3009, 237);
            Require(closed != GeometryDigest(main.ObservedSnapshot!, 7), "The native Halls of the Blind geometry did not open.");
            await CatacombsQuestPickupAsync(main, FindItem(10));
            Require(Quest(3009).Completed, "Picking up the Optic Amulet did not complete the native quest.");

            await TravelNativeWarriorAsync(main, directory, 8);
            var zhar = main.ObservedSnapshot!.Monsters.SingleOrDefault(target => target.UniqueIdentity == "native-catacombs-unique-002");
            Require(zhar is not null, "The selected Catacombs seed did not generate Zhar's library.");
            var zharTile = new ObjectSnapshot { EntityId = zhar!.EntityId, LevelId = 8, PositionX = zhar.PositionX, PositionY = zhar.PositionY };
            await MoveAdjacentToNativePosition(main, _ => zharTile, NativeObjectObstruction(main, zharTile));
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, zharTile.PositionX, zharTile.PositionY);
            await AcceptedAndSettled(main, sequence, "Talk to Zhar");
            await VerifyCatacombsQuestTextAsync(main, 3004, 148);
            Require(Quest(3004).Variable1 == 1, "Zhar's first conversation did not release his book.");
            var gift = main.ObservedSnapshot!.WorldItems.Single(item => item.LevelId == 8 && item.State.MiscId == 24
                && Math.Abs(item.PositionX - zharTile.PositionX - 1) <= 1 && Math.Abs(item.PositionY - zharTile.PositionY - 1) <= 1);
            await CatacombsQuestPickupAsync(main, gift);

            // ZharAi sets the second line after losing sight, then turns hostile after saying it.
            await TravelNativeWarriorAsync(main, directory, 7);
            await TravelNativeWarriorAsync(main, directory, 8);
            await MoveAdjacentToNativePosition(main, _ => zharTile, NativeObjectObstruction(main, zharTile));
            sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, zharTile.PositionX, zharTile.PositionY);
            await AcceptedAndSettled(main, sequence, "Provoke Zhar after returning to his library");
            await VerifyCatacombsQuestTextAsync(main, 3004, 149);
            await Until(() => Quest(3004).Variable1 == 3, "Zhar did not become hostile after his second line.", 15);
            // CounselorAi fades Zhar out and away below half life; wait for him instead of ending the fight.
            var fight = new NativeZharEncounter(zhar.EntityId, (int)NativeWarriorAttacksPerFloor, main.ObservedIdentity?.TickRateHz ?? 20);
            for (var step = fight.Next(main.ObservedSnapshot!); step != NativeZharEncounter.Step.Completed;
                step = fight.Next(main.ObservedSnapshot!)) {
                Require(step != NativeZharEncounter.Step.Failed, fight.Failure!);
                if (step == NativeZharEncounter.Step.Wait) {
                    GD.Print($"Native L8 Zhar encounter: waiting for Zhar; {fight.State}.");
                    await WaitForNativeDeepCombatAsync(main, "Native L8 wait for Zhar to fade in or his quest to complete",
                        reached: current => fight.Next(current) != NativeZharEncounter.Step.Wait,
                        seconds: NativeZharEncounter.HiddenSeconds + 10);
                    continue;
                }
                var attacks = 0;
                await WithNativeQuestFightRecoveryAsync(main, async () =>
                    (_, attacks) = await AttackNativeWarriorTargetAsync(main, 8, zhar.EntityId, fight.RemainingAttacks));
                fight.Record(attacks);
                GD.Print($"Native L8 Zhar encounter: round ended after {attacks} swings; {fight.State}.");
            }

            for (uint depth = 7; depth >= 5; depth--)
                await TravelNativeWarriorAsync(main, directory, depth);
            await CatacombsQuestOperateAsync(main, FindObject(72), 3010, 236);
            await CatacombsQuestPickupAsync(main, FindItem(21));
            var untouched = GeometryDigest(main.ObservedSnapshot!, 5);
            await CatacombsQuestOperateAsync(main, FindObject(73));
            var pedestal = FindObject(73);
            var stone = FindItem(21);
            checkpoint = new(pedestal.EntityId, stone.EntityId, stone.ItemSeed, pedestal.AnimationFrame,
                GeometryDigest(main.ObservedSnapshot!, 5));
            Require(checkpoint.Frame == 2 && checkpoint.Pieces != untouched,
                "The first Blood Stone did not open its native chamber and release the next stone.");
            WriteEvidence(directory, "catacombs-quest-checkpoint.json", checkpoint);
            GD.Print("Native quest Catacombs: Rock, Chamber entrance, Blind and Zhar verified. Checkpointing after the first Blood Stone.");
        } else {
            Require(identity.ContentManifestHash == previous.ContentHash && identity.RulesetIdentityHash == previous.RulesetHash
                && player.EntityId == previous.EntityId && player.LevelId == previous.LevelId
                && player.PositionX == previous.X && player.PositionY == previous.Y,
                "The fresh host changed the saved Catacombs campaign or hero position.");
            checkpoint = JsonSerializer.Deserialize<CatacombsQuestCheckpoint>(
                System.IO.File.ReadAllText(System.IO.Path.Combine(directory, "catacombs-quest-checkpoint.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            var pedestal = FindObject(73);
            var retained = FindItem(21);
            Require(pedestal.EntityId == checkpoint.Pedestal && pedestal.AnimationFrame == checkpoint.Frame && !pedestal.Activated
                && retained.EntityId == checkpoint.Stone && retained.ItemSeed == checkpoint.Seed
                && GeometryDigest(main.ObservedSnapshot!, 5) == checkpoint.Pieces,
                "Resume lost the first pedestal use, the exact remaining stone or its room geometry.");
            await CatacombsQuestPickupAsync(main, retained);
            await CatacombsQuestOperateAsync(main, pedestal);
            var secondRoom = GeometryDigest(main.ObservedSnapshot!, 5);
            Require(secondRoom != checkpoint.Pieces && FindObject(73).AnimationFrame == 3, "The second Blood Stone did not open its chamber.");
            await CatacombsQuestPickupAsync(main, FindItem(21));
            await CatacombsQuestOperateAsync(main, FindObject(73));
            Require(FindObject(73) is { Activated: true, AnimationFrame: 4 }
                && GeometryDigest(main.ObservedSnapshot!, 5) != secondRoom
                && main.ObservedSnapshot!.WorldItems.All(item => item.State.ItemIndex != 21), "The final Blood Stone did not open Valor's room.");
            await CatacombsQuestPickupAsync(main, FindItem(28));
            Require(Quest(3010).Completed && main.ObservedSnapshot!.WorldItems.All(item => item.State.ItemIndex != 28),
                "The Warrior did not obtain the sole Arkaine's Valor reward.");
            GD.Print("Native quest Catacombs: fresh host retained the pedestal and completed Valor with one reward.");
        }

        player = main.ObservedSnapshot!.Players.Single();
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, player.EntityId, ClassId = player.CharacterClassId,
            player.LevelId, X = player.PositionX, Y = player.PositionY, Sequence = main.ObservedLastQueuedSequence,
        });

        QuestSnapshot Quest(uint id) => main.ObservedSnapshot!.Quests.Single(value => value.QuestId == id);
        ObjectSnapshot FindObject(uint type) => main.ObservedSnapshot!.Objects.Single(value => value.NativeObjectId == type
            && value.LevelId == main.ObservedSnapshot!.Players.Single().LevelId);
        WorldItemSnapshot FindItem(int nativeIndex) => main.ObservedSnapshot!.WorldItems.Single(value => value.State.ItemIndex == nativeIndex
            && value.LevelId == main.ObservedSnapshot!.Players.Single().LevelId);

        async Task SpeakToSmith(int message)
        {
            var smith = main.ObservedSnapshot!.NativeTownResidents.Single(value => value.TownerId == 0);
            var sequence = main.ObservedLastQueuedSequence;
            await Click(() => CaptureResidentPoint(main, smith.PositionX, smith.PositionY));
            await AcceptedAndSettled(main, sequence, "Talk to Griswold about the Magic Rock");
            await VerifyCatacombsQuestTextAsync(main, 3001, message);
        }
    }

    private async Task CatacombsQuestOperateAsync(Main main, ObjectSnapshot target, uint quest = 0, int message = 0)
    {
        for (var attempt = 1; ; attempt++) {
            await MoveAdjacentToNativePosition(main, current => current.Objects.Single(value => value.EntityId == target.EntityId),
                NativeObjectObstruction(main, target, allowClosedDoors: true));
            await PrepareNativeObjectAsync(main, "Before operating a native quest object");
            var clicked = main.ObservedSnapshot!.Players.Single();
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, target.PositionX, target.PositionY);
            try {
                await AcceptedObjectOperationAndSettled(main, sequence, target.EntityId, $"Operate native quest object {target.NativeObjectId}");
                break;
            } catch (InvalidOperationException failure) when (main.ObservedCommandResult is { Status: CommandStatus.Rejected,
                    RejectReason: CommandRejectReason.InvalidTarget or CommandRejectReason.NotAllowed }) {
                // A hit can move the hero off the operating tile between the click and its tick. Walk back and click again.
                var hero = main.ObservedSnapshot!.Players.Single();
                var detail = $"{failure.Message} Object at ({target.PositionX},{target.PositionY}); hero clicked at "
                    + $"({clicked.PositionX},{clicked.PositionY}) {clicked.CombatMode}, now ({hero.PositionX},{hero.PositionY}) {hero.CombatMode} life {hero.Life}; attempt {attempt}.";
                if (attempt == 4 || hero.Life <= 0 || !NativeApproachStep.HitSinceClick(clicked, hero)) throw new InvalidOperationException(detail, failure);
                GD.Print($"Native quest object retry: {detail}");
            }
        }
        if (quest != 0)
            await VerifyCatacombsQuestTextAsync(main, quest, message);
    }

    private async Task CatacombsQuestPickupAsync(Main main, WorldItemSnapshot item)
    {
        var target = new ObjectSnapshot { EntityId = item.EntityId, LevelId = item.LevelId,
            PositionX = item.PositionX, PositionY = item.PositionY };
        await MoveAdjacentToNativePosition(main, _ => target,
            NativeObjectObstruction(main, target, allowClosedDoors: true, pickup: true), pickup: true);
        var sequence = main.ObservedLastQueuedSequence;
        await ClickWorld(main, target.PositionX, target.PositionY);
        try {
            await AcceptedAndSettled(main, sequence, $"Pick up native item {item.State.ItemIndex}");
        } catch (InvalidOperationException failure) when (main.ObservedCommandResult?.Status == CommandStatus.Rejected) {
            var hero = main.ObservedSnapshot!.Players.Single();
            var layout = InventoryLayout.Build(hero.Inventory, hero.InventoryGrid);
            throw new InvalidOperationException($"{failure.Message} Hero {hero.CombatMode} at ({hero.PositionX},{hero.PositionY}), item at "
                + $"({target.PositionX},{target.PositionY}); held={hero.HeldItem is not null}; belt={hero.Belt.Count}; "
                + $"backpack free cells {string.Join(',', layout.Occupants.Select((value, cell) => (value, cell)).Where(entry => entry.value < 0).Select(entry => entry.cell))}.", failure);
        }
        var player = main.ObservedSnapshot!.Players.Single();
        Require(!main.ObservedSnapshot!.WorldItems.Any(value => value.EntityId == item.EntityId)
            && CountNativeItemOccurrences(main, player, item.State.StableItemId, item.ItemSeed) == 1,
            $"Picking up native quest item {item.State.ItemIndex} did not transfer exactly one item.");
    }

    private async Task VerifyCatacombsQuestTextAsync(Main main, uint questId, int message)
    {
        var line = NativeTownDialogue.Speech(message)!;
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        await Until(() => main.ObservedRecentEvents.Any(value => value.Dialogue is { } dialogue
                && dialogue.QuestId == questId && dialogue.MessageId == message && dialogue.Text == line.Text)
                && hud.NativeDialogueTextPaints,
            $"Native Catacombs quest {questId} did not display message {message}.", 10);
        await ClickPresentationControl(main, "CloseNativeDialogue");
    }

    private static string GeometryDigest(Snapshot snapshot, uint level)
    {
        var geometry = snapshot.LevelGeometry.Single(row => row.LevelId == level);
        var parts = new LevelGeometrySnapshot { LevelId = level };
        parts.NativePieceLayer.Add(geometry.NativePieceLayer);
        parts.NativeSpecialLayer.Add(geometry.NativeSpecialLayer);
        parts.NativeTransparency.Add(geometry.NativeTransparency);
        parts.NativeAutomapTiles.Add(geometry.NativeAutomapTiles);
        return Convert.ToHexString(SHA256.HashData(parts.ToByteArray()));
    }
}
