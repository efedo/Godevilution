using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class LegacyStoreOfferHydrationTests
{
    private static readonly (uint Id, AuthoritativeStoreRole Role)[] Stores = [
        (1, AuthoritativeStoreRole.Smith), (2, AuthoritativeStoreRole.Witch),
        (3, AuthoritativeStoreRole.Wirt), (4, AuthoritativeStoreRole.Healer),
        (5, AuthoritativeStoreRole.Generic), (6, AuthoritativeStoreRole.Adria),
    ];
    private static readonly AuthoritativeItemDefinition Definition = new(500, 1, 20, 20, 0, 0, 0, 20, 20, 2, 2, true) {
        Name = "Legacy Buckler", IdentifiedName = "Legacy Buckler", NativeItemIndex = 2, NativeCursorGraphic = 83,
    };

    [Theory]
    [InlineData("names")]
    [InlineData("cursor")]
    [InlineData("footprint")]
    [InlineData("all")]
    public void OlderSerializedStockInEveryStoreCanBeBoughtFromItsHydratedQuote(string omitted)
    {
        var root = Path.Combine(NativeShrineTestFixture.RepositoryRoot(), "server", "content", "base");
        var cursors = AuthoritativeItemCursorCatalog.LoadTsv("item_cursor_graphics.tsv",
            File.ReadAllText(Path.Combine(root, "item_cursor_graphics.tsv")));
        var baseItems = AuthoritativeItemCatalog.LoadTsv("items.tsv", File.ReadAllText(Path.Combine(root, "items.tsv")), cursorCatalog: cursors);
        var items = new AuthoritativeItemCatalog(baseItems.Definitions.Append(Definition));
        var catalog = new StoreCatalog();
        foreach (var store in Stores) {
            var seed = 100U + store.Id;
            var state = Definition.Generate(seed);
            if (omitted is "names" or "all") state = state with { BaseName = string.Empty, IdentifiedName = string.Empty };
            if (omitted is "cursor" or "all") state = state with { NativeCursorGraphic = null };
            if (omitted is "footprint" or "all") state = state with { InventoryWidth = 1, InventoryHeight = 1 };
            catalog.AddStore(store.Id, [new(0, seed, 20, state)], store.Role);
        }
        var source = Executor(catalog, items);
        source.InitializeParticipant("buyer", new AuthoritativeParticipantSelection(null) { EntityId = 1 });
        // Real serialized older state retains raw stock and has no quote or opening-sequence fields.
        var save = source.CaptureCohortState();
        Assert.DoesNotContain("OfferId", save.SerializedState);
        Assert.DoesNotContain("ActiveStoreOpeningSequence", save.SerializedState);
        var codec = new DiabloCohortCodec();
        var older = codec.Deserialize(save.SerializedState);
        Assert.Equal(Stores.Length, older.Stores.Count);
        var rawOffers = older.Stores.ToDictionary(store => store.StoreId, store => store.Items.Single());
        foreach (var raw in rawOffers.Values) {
            if (omitted is "names" or "all") Assert.Empty(raw.State.BaseName);
            if (omitted is "cursor" or "all") Assert.Null(raw.State.NativeCursorGraphic);
            if (omitted is "footprint" or "all") Assert.Equal(1, raw.State.InventoryWidth);
        }
        var freshDefinitions = new StoreCatalog();
        foreach (var store in Stores) freshDefinitions.AddStore(store.Id, [], store.Role);
        var restored = Executor(freshDefinitions, items);
        using (var prepared = restored.PrepareCohortRestore(save)) restored.CommitCohortRestore(prepared);
        Assert.Equal(save.SerializedState, restored.CaptureCohortState().SerializedState);
        var commands = new AuthoritativeCommandServer(restored);
        ulong sequence = 0;
        foreach (var store in Stores) {
            Assert.Equal(CommandStatus.Accepted, commands.Process("buyer", new() { ClientSequence = ++sequence,
                OpenStoreRequested = new() { StoreId = store.Id } }, 0).Status);
            var wire = Snapshot.Parser.ParseFrom(restored.CreateSnapshot("buyer", 1, 0).ToByteArray());
            AuthoritativeSnapshotValidator.Validate(wire);
            var model = new AuthoritativeClientModel(); model.Apply(new(Snapshot: wire));
            var quote = model.Snapshot!.ActiveStore.Items.Single();
            Assert.Equal(Definition.Name, quote.State.BaseName);
            Assert.Equal(Definition.IdentifiedName, quote.State.IdentifiedName);
            Assert.Equal(83, quote.State.NativeCursorGraphic);
            Assert.Equal(2U, quote.State.InventoryWidth);
            Assert.Equal(2U, quote.State.InventoryHeight);
            Assert.NotEqual(rawOffers[store.Id].OfferId, quote.OfferId);
            var before = restored.GetPlayerState("buyer").Gold;
            var purchase = new Command { ClientSequence = ++sequence, PurchaseRequested = new() {
                StoreId = store.Id, StoreSlot = quote.StoreSlot, OfferId = quote.OfferId,
            } };
            Assert.Equal(CommandStatus.Accepted, commands.Process("buyer", Command.Parser.ParseFrom(purchase.ToByteArray()), 0).Status);
            Assert.Equal(before - quote.Price, restored.GetPlayerState("buyer").Gold);
            var bought = restored.GetPlayerState("buyer").Inventory.Last();
            Assert.Equal(quote.ItemSeed, bought.ItemSeed);
            Assert.Equal(2, bought.State.InventoryWidth);
            Assert.Equal(2, bought.State.InventoryHeight);
            Assert.Equal(Definition.Name, bought.State.BaseName);
            Assert.Equal(83, bought.State.NativeCursorGraphic);
        }
        var player = restored.GetPlayerState("buyer");
        Assert.Equal(Stores.Length * 4, player.InventoryGrid.Count(cell => cell >= 0));
        var afterPurchase = restored.CaptureCohortState();
        var nextDefinitions = new StoreCatalog();
        foreach (var store in Stores) nextDefinitions.AddStore(store.Id, [], store.Role);
        var resumed = Executor(nextDefinitions, items);
        using (var prepared = resumed.PrepareCohortRestore(afterPurchase)) resumed.CommitCohortRestore(prepared);
        Assert.Equal(afterPurchase.SerializedState, resumed.CaptureCohortState().SerializedState);
        AuthoritativeSnapshotValidator.Validate(resumed.CreateSnapshot("buyer", 1, 0));
    }

    private static StoreSimulationExecutor Executor(StoreCatalog catalog, AuthoritativeItemCatalog items)
        => new(catalog, 1000, startingLife: 100, startingLifeMaximum: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(), startingItems: items);
}
