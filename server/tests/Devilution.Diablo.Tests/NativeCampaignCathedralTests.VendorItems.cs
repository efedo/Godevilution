using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Wirt's and Griswold's premium rows that a floor profile does not bind, carried through a native Cathedral floor. */
public sealed partial class NativeCampaignCathedralTests
{
    [Fact]
    public void VendorRowsTheFloorProfileDoesNotBindSurviveTheFloorLifecycle()
    {
        // A game without the campaign binds fewer rows; Wirt's item for this hero is one it does not bind.
        var active = ActivateCathedral(0, null);
        var sim = active.Simulation;
        var runtime = StartWithGold(active, 40000);
        var hero = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        runtime.AdvanceTo(tick);
        var profile = sim.WorldState.NativeItemRuntime!.Profile;
        var stores = sim.CaptureCohortState(runtime).Stores;
        var wirt = stores.Single(row => row.Role == AuthoritativeStoreRole.Wirt).StoreId;
        var smith = stores.Single(row => row.Role == AuthoritativeStoreRole.Smith).StoreId;
        var boyRow = Assert.Single(Assert.Single(stores.Single(row => row.StoreId == wirt).PersonalStocks!).Items);
        Assert.False(profile.ItemBindings.ContainsKey(boyRow.State.ItemIndex));
        var premium = Assert.Single(stores.Single(row => row.StoreId == smith).PremiumStocks!).Items
            .First(item => !profile.ItemBindings.ContainsKey(item.State.ItemIndex) && item.Price <= 40000 - boyRow.Price - 50);

        StandByTowner(sim, hero, 8);
        Assert.True(sim.Execute(hero, new DiabloOpenStoreIntent(wirt), ++tick).Succeeded);
        Assert.True(sim.Execute(hero, new DiabloViewStoreItemIntent(wirt), ++tick).Succeeded);
        var bought = sim.Execute(hero, new DiabloPurchaseIntent(wirt, 0), ++tick);
        Assert.True(bought.Succeeded, bought.Failure?.ToString());
        StandByTowner(sim, hero, 0);
        Assert.True(sim.Execute(hero, new DiabloOpenStoreIntent(smith), ++tick).Succeeded);
        bought = sim.Execute(hero, new DiabloPurchaseIntent(smith, premium.StoreSlot) { Premium = true }, ++tick);
        Assert.True(bought.Succeeded, bought.Failure?.ToString());
        Assert.True(sim.Execute(hero, new DiabloCloseStoreIntent(), ++tick).Succeeded);
        var seeds = new[] { boyRow.ItemSeed, premium.ItemSeed };
        Assert.All(seeds, seed => Assert.Contains(hero.Inventory, item => item.ItemSeed == seed));

        // Enter a floor and drop both.
        Enter(sim, runtime, hero, 1, ref tick);
        foreach (var seed in seeds) {
            var slot = (uint)hero.Inventory.FindIndex(item => item.ItemSeed == seed);
            var item = new DiabloPlayerItemReference(DiabloPlayerItemLocation.Inventory, slot, hero.Inventory[(int)slot].State.StableItemId);
            ++tick;
            Assert.Contains(from dx in new[] { 1, 0, -1 } from dy in new[] { 1, 0, -1 } select (dx, dy), offset => sim.Execute(hero,
                new DiabloDropItemIntent(item, hero.FuturePositionX + offset.dx, hero.FuturePositionY + offset.dy), tick, [hero]).Succeeded);
            runtime.AdvanceTo(++tick);
        }
        Assert.All(seeds, seed => Assert.Contains(sim.WorldState.WorldItems.Values, item => item.ItemSeed == seed));
        ValidatePublication(sim, hero, tick);

        // Save and resume: the floor's item checkpoint restores both.
        var resumed = DiabloSimulationFactory.Instance.CreateCohortCandidate(active.TrustedOptions!, sim.CaptureCohortState(runtime));
        var resumedRuntime = resumed.CreateRuntime();
        Assert.All(seeds, seed => Assert.Contains(resumed.Simulation.WorldState.WorldItems.Values, item => item.ItemSeed == seed));
        Assert.Equal(new DiabloCohortCodec().Serialize(sim.CaptureCohortState(runtime)),
            new DiabloCohortCodec().Serialize(resumed.Simulation.CaptureCohortState(resumedRuntime)));

        // Leave and return: the level checkpoint restores both.
        Enter(sim, runtime, hero, 0, ref tick);
        Enter(sim, runtime, hero, 1, ref tick);
        foreach (var seed in seeds) {
            var item = Assert.Single(sim.WorldState.WorldItems.Values, value => value.ItemSeed == seed);
            StandBy(sim, hero, item.PositionX, item.PositionY);
            var pickup = sim.Execute(hero, new DiabloPickupWorldItemIntent(item.EntityId), ++tick, [hero]);
            Assert.True(pickup.Succeeded, pickup.Failure?.ToString());
            runtime.AdvanceTo(++tick);
            Assert.Contains(hero.Inventory, value => value.ItemSeed == seed);
        }

        // Equip one, then die holding the other: the held item drops onto the floor.
        var equipSlot = hero.Inventory.FindIndex(item => item.ItemSeed == premium.ItemSeed);
        var equip = sim.Execute(hero, new DiabloAutoEquipItemIntent(new(DiabloPlayerItemLocation.Inventory, (uint)equipSlot,
            hero.Inventory[equipSlot].State.StableItemId)), ++tick);
        Assert.True(equip.Succeeded, equip.Failure?.ToString());
        Assert.Contains(hero.Equipment, item => item.ItemSeed == premium.ItemSeed);
        var heldIndex = hero.Inventory.FindIndex(item => item.ItemSeed == boyRow.ItemSeed);
        var held = hero.Inventory[heldIndex];
        hero.Inventory.RemoveAt(heldIndex);
        for (var cell = 0; cell < hero.InventoryGrid.Count; cell++)
            hero.InventoryGrid[cell] = hero.InventoryGrid[cell] == heldIndex ? -1
                : hero.InventoryGrid[cell] > heldIndex ? hero.InventoryGrid[cell] - 1 : hero.InventoryGrid[cell];
        hero.HeldItem = held;
        hero.Life = 0;
        runtime.AdvanceTo(++tick);
        Assert.Contains(sim.WorldState.WorldItems.Values, item => item.ItemSeed == boyRow.ItemSeed);
        ValidatePublication(sim, hero, tick);
        _ = sim.WorldState.CaptureCathedralItems();

        // A saved hero carrying the equipped row starts a new game and enters a floor.
        var saved = sim.CapturePlayerState(hero);
        var next = ActivateCathedral(0, null);
        var nextRuntime = Start(next);
        var nextHero = nextRuntime.Read("quest-cathedral", value => value);
        next.Simulation.RestoreNewGameHero(nextHero, saved);
        var nextTick = 1UL;
        Enter(next.Simulation, nextRuntime, nextHero, 1, ref nextTick);
        Assert.Contains(nextHero.Equipment, item => item.ItemSeed == premium.ItemSeed);
        ValidatePublication(next.Simulation, nextHero, nextTick);
    }

    [Fact]
    public void ACheckpointTakenAfterWirtsLookReplaysThePurchaseLiveAccepted()
    {
        var active = ActivateCathedral(0, NativeQuestMode.Full);
        var sim = active.Simulation;
        var runtime = StartWithGold(active, 40000);
        var hero = runtime.Read("quest-cathedral", value => value);
        runtime.AdvanceTo(1);
        var wirt = sim.CaptureCohortState(runtime).Stores.Single(row => row.Role == AuthoritativeStoreRole.Wirt).StoreId;
        StandByTowner(sim, hero, 8);
        Assert.True(sim.Execute(hero, new DiabloOpenStoreIntent(wirt), 2).Succeeded);
        Assert.True(sim.Execute(hero, new DiabloViewStoreItemIntent(wirt), 3).Succeeded);
        Assert.True(hero.StoreLookPaid);

        // A hero packed with the paid look open enters its next game with the store closed and the look unpaid.
        var next = ActivateCathedral(0, NativeQuestMode.Full);
        var nextRuntime = Start(next);
        var nextHero = nextRuntime.Read("quest-cathedral", value => value);
        next.Simulation.RestoreNewGameHero(nextHero, sim.CapturePlayerState(hero));
        Assert.Null(nextHero.ActiveStoreId);
        Assert.False(nextHero.StoreLookPaid);

        // Save between the paid look and the purchase, then replay the purchase from the restored checkpoint.
        var codec = new DiabloCohortCodec();
        var text = codec.Serialize(sim.CaptureCohortState(runtime));
        Assert.Contains("\"StoreLookPaid\":true", text, StringComparison.Ordinal);
        var candidate = DiabloSimulationFactory.Instance.CreateCohortCandidate(active.TrustedOptions!, codec.Deserialize(text));
        var restored = candidate.CreateRuntime();
        var resumed = restored.Read("quest-cathedral", value => value);
        Assert.True(resumed.StoreLookPaid);
        Assert.Equal(text, codec.Serialize(candidate.Simulation.CaptureCohortState(restored)));

        var purchase = new DiabloPurchaseIntent(wirt, 0);
        var live = sim.Execute(hero, purchase, 4);
        var replay = candidate.Simulation.Execute(resumed, purchase, 4);
        Assert.True(live.Succeeded, live.Failure?.ToString());
        Assert.True(replay.Succeeded, replay.Failure?.ToString());
        Assert.Equal(codec.Serialize(sim.CaptureCohortState(runtime)), codec.Serialize(candidate.Simulation.CaptureCohortState(restored)));

        // Leaving the store ends the look; the flag is then omitted, so older bytes are unchanged.
        Assert.True(sim.Execute(hero, new DiabloCloseStoreIntent(), 5).Succeeded);
        Assert.False(hero.StoreLookPaid);
        Assert.DoesNotContain("StoreLookPaid", codec.Serialize(sim.CaptureCohortState(runtime)), StringComparison.Ordinal);

        // A genuine resume that closes the store, as native InitStores does, also ends the look.
        var reopened = codec.Deserialize(text);
        var closed = reopened with { Participants = reopened.Participants.Select(participant => participant with {
            Player = participant.Player with { ActiveStoreId = null, ActiveStoreOpeningSequence = 0, StoreLookPaid = false } }).ToArray() };
        var closedRuntime = DiabloSimulationFactory.Instance.CreateCohortCandidate(active.TrustedOptions!, closed).CreateRuntime();
        var closedHero = closedRuntime.Read("quest-cathedral", value => value);
        Assert.False(closedHero.StoreLookPaid);
        closedHero.ActiveStoreId = wirt;
        Assert.False(closedHero.StoreLookPaid);
    }

    // stores.cpp towner ids: Griswold 0, Wirt 8.
    private static void StandByTowner(DiabloSimulation sim, AuthoritativePlayerState player, int townerId)
    {
        Assert.True(sim.TownerGreetings!.TryGet(townerId, out var towner));
        StandBy(sim, player, towner.PositionX, towner.PositionY);
    }

    private static AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> StartWithGold(
        DiabloContentActivation active, int gold)
    {
        var heroPath = Path.GetFullPath(Path.Combine(Fixtures, "..", "..", "tools", "native-test-heroes", "warrior-l8.json"));
        var text = File.ReadAllText(heroPath).Replace("\"gold\": 5000", $"\"gold\": {gold}", StringComparison.Ordinal);
        var hero = NativeTestParticipant.Parse(text).ToTestStart(active.Simulation.Items!, active);
        var template = active.PlayerLoadouts.CreateTemplate("quest-cathedral", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: hero);
        var runtime = active.Simulation.CreateRuntime(template);
        runtime.Write("quest-cathedral", player => player.EntityId = 0x70000001);
        return runtime;
    }
}
