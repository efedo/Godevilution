using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private sealed record CavesQuestEvidence(uint Patch, uint RewardSeed);

    private async Task VerifyNativeCampaignCavesAsync(Main main, string directory, string phase, Evidence? previous)
    {
        const uint mushroom = 3002, anvil = 3011;
        const uint tome = 2141, fungus = 2139, brain = 2140, elixir = 2142, edge = 119;
        var identity = main.ObservedIdentity!;
        using var stage = NativeObjectStage(new AcceptanceStageBudget("Caves quests",
            AcceptanceTickBudget.QuestWallSeconds(AcceptanceTickBudget.CavesQuestStageSeconds, main.ObservedIdentity?.TickRateHz)));
        var hero = Hero();
        Require(hero.LevelId == 0 && !Quest(mushroom).Unavailable && !Quest(anvil).Unavailable,
            "The Caves stage needs Town and a campaign with Black Mushroom and Anvil of Fury selected.");
        CavesQuestEvidence evidence;
        if (previous is null) {
            await Travel(9);
            await PickUp(tome);
            await Travel(0);
            await Speak(6, mushroom, 128);
            await Travel(9);
            Require(!main.ObservedSnapshot!.WorldItems.Any(item => item.State.StableItemId == tome),
                "The Fungal Tome respawned on returning to L9.");
            var patch = main.ObservedSnapshot!.Objects.Single(item => item.LevelId == 9 && item.NativeObjectId == 94);
            await MoveAdjacentToNativePosition(main, _ => patch, ResolveObstruction(main, patch));
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, patch.PositionX, patch.PositionY);
            await AcceptedObjectOperationAndSettled(main, sequence, patch.EntityId, "Harvest the native Mushroom Patch");
            Require(Quest(mushroom).Variable1 == 3, "Operating the Mushroom Patch did not spawn the quest item.");
            await PickUp(fungus);
            await Travel(10);
            await PickUp(2138);
            await Travel(9);
            await Travel(0);
            await Speak(0, anvil, 88);
            await Speak(0, anvil, 90);
            var reward = await PickUp(edge);
            await Speak(6, mushroom, 130);
            Require(Quest(anvil).Completed && Quest(mushroom).Variable1 == 5,
                "The Town checkpoint must contain the claimed Anvil reward and Adria's request for a Brain.");
            evidence = new(patch.EntityId, reward.ItemSeed);
            WriteEvidence(directory, "caves-quests.json", evidence);
        } else {
            Require(identity.ContentManifestHash == previous.ContentHash && identity.RulesetIdentityHash == previous.RulesetHash
                && hero.EntityId == previous.EntityId && hero.PositionX == previous.X && hero.PositionY == previous.Y
                && main.ObservedLastQueuedSequence == previous.Sequence && Quest(mushroom).Variable1 == 5
                && Quest(anvil).Completed, "The fresh host changed the Caves checkpoint before input.");
            evidence = JsonSerializer.Deserialize<CavesQuestEvidence>(System.IO.File.ReadAllText(
                System.IO.Path.Combine(directory, "caves-quests.json")))!;
            Require(OwnsEdge(evidence), "The fresh host lost or duplicated Griswold's Edge.");
            await Travel(9);
            Require(main.ObservedSnapshot!.Objects.Single(item => item.EntityId == evidence.Patch).Activated,
                "The harvested Mushroom Patch became usable again.");
            for (var attempt = 0; attempt < 4 && Quest(mushroom).Variable1 == 5; attempt++) {
                var target = await FindNativeClassTargetAsync(main, ranged: false, levelId: 9);
                await AttackNativeWarriorTargetAsync(main, 9, target.EntityId, NativeWarriorAttacksPerFloor);
            }
            Require(Quest(mushroom).Variable1 == 6, "The first eligible native kill did not drop the Brain.");
            await PickUp(brain);
            await Travel(0);
            await Speak(1, mushroom, 124);
            await PickUp(elixir);
            await Speak(6, mushroom, 132);
            Require(Quest(mushroom).Completed && Quest(mushroom).Variable1 == 7,
                "Adria did not enable the Spectral Elixir after Pepin's Brain hand-in.");
            await DrinkSpectralElixir(main, elixir);
            Require(Hero().Inventory.All(item => item.State.StableItemId != elixir)
                && main.ObservedSnapshot!.WorldItems.All(item => item.State.StableItemId != elixir || item.LevelId != 0),
                "The Spectral Elixir was not consumed exactly once.");
        }
        hero = Hero();
        Require(OwnsEdge(evidence), "The Caves quest sequence lost or duplicated Griswold's Edge.");
        WriteEvidence(directory, phase.ToLowerInvariant() + ".json", new {
            Passed = true, Mode = identity.GameMode.ToString(), ContentHash = identity.ContentManifestHash,
            RulesetHash = identity.RulesetIdentityHash, EntityId = hero.EntityId, ClassId = hero.CharacterClassId,
            hero.LevelId, X = hero.PositionX, Y = hero.PositionY, Sequence = main.ObservedLastQueuedSequence,
            MushroomPhase = Quest(mushroom).Variable1, MushroomComplete = Quest(mushroom).Completed, AnvilComplete = Quest(anvil).Completed,
        });

        QuestSnapshot Quest(uint id) => main.ObservedSnapshot!.Quests.Single(item => item.QuestId == id);
        PlayerSnapshot Hero() => main.ObservedSnapshot!.Players.Single();
        bool OwnsEdge(CavesQuestEvidence result)
            => Hero().Inventory.Count(item => item.State.StableItemId == edge && item.ItemSeed == result.RewardSeed) == 1;
        Task Travel(uint depth) => TravelNativeWarriorAsync(main, directory, depth);

        async Task Speak(uint towner, uint quest, int message)
        {
            var resident = main.ObservedSnapshot!.NativeTownResidents.Single(item => item.TownerId == towner);
            await MoveAdjacentToNativePosition(main, _ => new ObjectSnapshot {
                LevelId = 0, PositionX = resident.PositionX, PositionY = resident.PositionY,
            });
            await HearNativeQuestSpeech(main, quest, message, () => CaptureResidentPoint(main, resident.PositionX, resident.PositionY));
        }

        async Task<WorldItemSnapshot> PickUp(uint stableId)
        {
            var level = Hero().LevelId;
            WorldItemSnapshot? item = null;
            await Until(() => (item = main.ObservedSnapshot!.WorldItems.SingleOrDefault(
                value => value.LevelId == level && value.State.StableItemId == stableId)) is not null,
                $"L{level} did not place quest item {stableId}.", 5);
            var drop = item!;
            var spot = new ObjectSnapshot { LevelId = level, PositionX = drop.PositionX, PositionY = drop.PositionY };
            await MoveAdjacentToNativePosition(main, _ => spot, level == 0 ? null : ResolveObstruction(main, spot, pickup: true), pickup: true);
            var sequence = main.ObservedLastQueuedSequence;
            await ClickWorld(main, spot.PositionX, spot.PositionY);
            await AcceptedAndSettled(main, sequence, $"Pick up quest item {stableId}");
            Require(Hero().Inventory.Count(value => value.State.StableItemId == stableId && value.ItemSeed == drop.ItemSeed) == 1,
                $"Quest item {stableId} did not reach the inventory once.");
            return drop;
        }
    }

    private async Task DrinkSpectralElixir(Main main, uint stableId)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        var slot = player.Inventory.Select((item, index) => (item, index)).Single(value => value.item.State.StableItemId == stableId).index;
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        var cell = await RevealNativeInventoryCellAsync(main, layout.Anchors[slot]);
        var sequence = main.ObservedLastQueuedSequence;
        await Click(() => cell.GetGlobalRect().GetCenter(), button: MouseButton.Right);
        await AcceptedAndSettled(main, sequence, "Drink the Spectral Elixir");
        var current = main.ObservedSnapshot!.Players.Single().Attributes;
        var before = player.Attributes;
        // The native Warrior's maximum dexterity is already reached by warrior-l12.
        Require(current.Strength.Base == before.Strength.Base + 3 && current.Magic.Base == before.Magic.Base + 3
            && current.Dexterity.Base == Math.Min(60, before.Dexterity.Base + 3)
            && current.Vitality.Base == before.Vitality.Base + 3, "The Elixir did not grant one native attribute increase.");
    }
}
