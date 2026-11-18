using System.Text.Json.Nodes;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeWitchStorePublicationTests
{
    [Fact]
    public async Task AdriaInteractionPublishesRealStockAndPurchasesSurviveFreshHostRestore()
    {
        var source = CavesRunTestFixture.Activate(2);
        const string session = "adria";
        var runtime = source.Simulation.CreateRuntime(source.PlayerLoadouts.CreateTemplate(session, 2, 10000, null, null,
            0, startingPositionX: 79, startingPositionY: 20));
        runtime.Write(session, player => player.EntityId = 17);
        var hero = runtime.Read(session, player => player);
        Assert.True(source.Simulation.Execute(hero, new DiabloTalkToTownerIntent(6), 1, [hero]).Succeeded);
        Assert.Equal(2U, hero.ActiveStoreId);
        var stock = source.Simulation.CapturePresentationSnapshot(hero, 1).ActiveStore!;
        Assert.InRange(stock.Items.Count, 10, 17);
        Assert.Equal(new[] {25, 30, 27}, stock.Items.Take(3).Select(item => item.State.ItemIndex));
        Assert.True(stock.Services!.Recharge); Assert.True(stock.Services.RefillMana);
        var finite = stock.Items.First(item => item.StoreSlot >= 3);
        Assert.True(source.Simulation.Execute(hero, new DiabloPurchaseIntent(2, finite.StoreSlot) { ExpectedOfferId = finite.OfferId }, 2).Succeeded);
        var staff = hero.Equipment.Single(item => item.Slot == DiabloCastSourceRules.LeftHandEquipmentSlot);
        hero.Equipment[hero.Equipment.IndexOf(staff)] = staff with { State = staff.State with { Charges = 0 } };
        var quote = source.Simulation.CapturePresentationSnapshot(hero, 2).ActiveStore!.Quotes!.Items
            .Single(item => item.Item.Location == DiabloPlayerItemLocation.Equipment
                && item.Item.Slot == DiabloCastSourceRules.LeftHandEquipmentSlot).Recharge!;
        var beforeGold = hero.Gold;
        Assert.True(source.Simulation.Execute(hero, new DiabloRechargeItemIntent(
            new(DiabloPlayerItemLocation.Equipment, staff.Slot, staff.State.StableItemId), 0), 3).Succeeded);
        Assert.Equal(beforeGold - quote.Price, hero.Gold);
        Assert.Equal(staff.State.MaxCharges, hero.Equipment.Single(item => item.Slot == staff.Slot).State.Charges);
        Assert.Equal(staff.State.MaxCharges, hero.Equipment.Single(item => item.Slot == staff.Slot).State.MaxCharges);
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(
            source.Simulation.CapturePresentationSnapshot(hero, tick), items: source.Simulation.Items!, spells: source.Simulation.Spells);
        await using (var connection = new NativeTrapHostPublicationTests.SnapshotHost(32, Build, _ => { })) {
            await connection.ConnectAsync();
            Assert.DoesNotContain(connection.Model.Snapshot!.ActiveStore.Items, item => item.StoreSlot == finite.StoreSlot);
            Assert.True(connection.Model.Snapshot.ActiveStore.Services.Recharge);
        }
        var state = source.Simulation.CaptureCohortState(runtime);
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(state);
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, state.Tick, [new(session, hero.EntityId)], bytes);
        var fresh = CavesRunTestFixture.Activate(2);
        var host = new StoreSimulationExecutor(fresh, (id, _) => fresh.PlayerLoadouts.CreateTemplate(id, 2, null, null, null, 0));
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(bytes, host.CaptureCohortState().SerializedState);
        var wire = host.CreateSnapshot(session, hero.EntityId, state.Tick);
        AuthoritativeSnapshotValidator.Validate(wire);
        var client = new AuthoritativeClientModel();
        client.Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
        Assert.DoesNotContain(client.Snapshot!.ActiveStore.Items, item => item.StoreSlot == finite.StoreSlot);
        Assert.Equal(hero.Gold, client.Snapshot.Players.Single().Gold);
        var quoted = client.Snapshot.ActiveStore.Items.First(item => item.StoreSlot == 0);
        var boundPurchase = new Command { ClientSequence = 1, PurchaseRequested = new() {
            StoreId = 2, StoreSlot = 0, OfferId = quoted.OfferId,
        } };
        Assert.True(host.Execute(session, boundPurchase, state.Tick).Succeeded);
        Assert.Equal(hero.Gold - quoted.Price, host.GetPlayerState(session).Gold);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void EveryWitchStockProjectsThroughHostProtocolAndClientAdmission(bool multiplayer)
    {
        var mode = multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
        var fixture = new NativeShrineTestFixture(1, 0, productionItemBindings: true, mode: mode);
        fixture.Stores.AddStore(2, [], AuthoritativeStoreRole.Witch);
        var hero = NativeShrineHostPublicationTests.Player(fixture, 1);
        hero.LevelId = 0; hero.ActiveStoreId = 2;
        hero.Inventory.Clear();
        for (var cell = 0; cell < hero.InventoryGrid.Count; cell++) hero.InventoryGrid[cell] = -1;
        var runtime = fixture.World.NativeItemRuntime!;
        foreach (var level in Enumerable.Range(6, 11)) {
            foreach (var seed in new uint[] {0, 1, 2588, 743271966, 0x80000000, uint.MaxValue}) {
                var generated = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(seed, level,
                    fixture.ItemProfile.ItemCatalog, mode);
                var offers = generated.Items.Select((raw, index) => {
                    var item = runtime.ProjectNativeItem(index, 0, raw.Seed, (uint)raw.IdentifiedValue, raw,
                        runtime.GetContentBinding(raw.ItemIndex), fixture.ItemProfile.ContentInventoryDimensions);
                    return new StoreItem((uint)index, item.ItemSeed, item.Price, item.State);
                }).ToArray();
                fixture.Stores.SetPersonalStock(2, new(hero.EntityId, level, offers));
                var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(fixture.Simulation.CapturePresentationSnapshot(hero, 32),
                    items: fixture.Items, spells: fixture.Spells);
                AuthoritativeSnapshotValidator.Validate(snapshot);
                var client = new AuthoritativeClientModel();
                client.Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(snapshot.ToByteArray())));
                Assert.Equal(offers.Length, client.Snapshot!.ActiveStore.Items.Count);
                Assert.Equal(offers.Select(item => item.ItemSeed), client.Snapshot.ActiveStore.Items.Select(item => item.ItemSeed));
            }
        }
    }

    [Fact]
    public void OldSerializedCohortWithoutWitchStockStillLoadsAndInitializesOnOpening()
    {
        var source = CavesRunTestFixture.Activate();
        const string session = "old-witch";
        var runtime = source.Simulation.CreateRuntime(source.PlayerLoadouts.CreateTemplate(session, 0, null, null, null,
            0, startingPositionX: 79, startingPositionY: 20));
        runtime.Write(session, player => player.EntityId = 19);
        var codec = new DiabloCohortCodec();
        var legacy = JsonNode.Parse(codec.Serialize(source.Simulation.CaptureCohortState(runtime)))!;
        foreach (var store in legacy["Stores"]!.AsArray()) store!.AsObject().Remove("PersonalStocks");
        var decoded = codec.Deserialize(legacy.ToJsonString());
        var candidate = source.CohortCandidateFactory!(decoded);
        var restored = candidate.CreateRuntime();
        var hero = restored.Read(session, player => player);
        Assert.True(candidate.Simulation.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var offers = candidate.Simulation.CapturePresentationSnapshot(hero, 1).ActiveStore!.Items;
        Assert.Equal(new[] {25, 30, 27}, offers.Take(3).Select(item => item.State.ItemIndex));
    }
}
