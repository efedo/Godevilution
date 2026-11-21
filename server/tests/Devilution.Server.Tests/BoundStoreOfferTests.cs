using System.Text.Json.Nodes;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Devilution.Server.Snapshots;
using Devilution.Server.Protocol;
using Devilution.Server.Replay;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class BoundStoreOfferTests
{
    [Theory]
    [InlineData("seed", false)] [InlineData("price", false)] [InlineData("state", false)]
    [InlineData("seed", true)] [InlineData("price", true)] [InlineData("state", true)]
    public void QueuedReopenThenPurchaseCannotRetargetAChangedOfferEvenAcrossResume(string change, bool resumeBetweenCommands)
    {
        var catalog = new StoreCatalog(); var original = new StoreItem(0, 11, 20);
        catalog.AddStore(3, [original]);
        var source = new StoreSimulationExecutor(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
        const string session = "buyer";
        source.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = 1 });
        var commands = new AuthoritativeCommandServer(source);
        Command Open(ulong n) => new() { ClientSequence = n, OpenStoreRequested = new() { StoreId = 3 } };
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, Open(1), 0).Status);
        var chosen = source.CreateSnapshot(session, 1, 0).ActiveStore.Items.Single();
        var stale = new Command { ClientSequence = 11,
            PurchaseRequested = new() { StoreId = 3, StoreSlot = 0, OfferId = chosen.OfferId } };
        var replacement = change switch {
            "seed" => original with { ItemSeed = 99 },
            "price" => original with { Price = 120 },
            _ => original with { State = original.State with { Flags = 1 } },
        };
        catalog.ReplaceStore(3, [replacement]);
        // Both commands were chosen from the old UI. The later purchase passes the old sequence guard.
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, Open(10), 0).Status);
        if (resumeBetweenCommands) {
            var checkpoint = source.CaptureCohortState();
            var definitions = new StoreCatalog(); definitions.AddStore(3, []);
            var fresh = new StoreSimulationExecutor(definitions, 1000, startingLife: 100, startingLifeMaximum: 100);
            using (var prepared = fresh.PrepareCohortRestore(checkpoint)) fresh.CommitCohortRestore(prepared);
            Assert.Equal(checkpoint.SerializedState, fresh.CaptureCohortState().SerializedState);
            var ledger = commands.CaptureCohortState();
            source = fresh; commands = new(source); commands.InitializeCohortState(ledger);
        }
        var before = source.CaptureCohortState();
        Assert.Equal(CommandRejectReason.NotAllowed, commands.Process(session, stale, 0).RejectReason);
        Assert.Equal(before.SerializedState, source.CaptureCohortState().SerializedState);
        Assert.Equal(1000U, source.GetPlayerState(session).Gold); Assert.Empty(source.GetPlayerState(session).Inventory);
        var freshOffer = source.CreateSnapshot(session, 1, 0).ActiveStore.Items.Single();
        Assert.NotEqual(chosen.OfferId, freshOffer.OfferId);
        var buy = new Command { ClientSequence = 12,
            PurchaseRequested = new() { StoreId = 3, StoreSlot = 0, OfferId = freshOffer.OfferId } };
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, buy, 0).Status);
        Assert.Equal(CommandStatus.Duplicate, commands.Process(session, buy, 0).Status);
        Assert.Equal(1000U - replacement.Price, source.GetPlayerState(session).Gold);
        Assert.Equal(replacement.ItemSeed, Assert.Single(source.GetPlayerState(session).Inventory).ItemSeed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FrozenSlotOnlyReplayAndExplicitlyBoundCopyKeepTheirOriginalResults(bool bound)
    {
        var catalog = new StoreCatalog();
        var offer = new StoreItem(0, 42, 75);
        catalog.AddStore(1, [offer]);
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "replay", "stores", "basic-buy.json")))!;
        if (bound) {
            var purchase = json["commands"]!.AsArray().Single(row => row!["kind"]!.GetValue<string>() == "BuyItem")!;
            purchase["payload"]!["offer_id"] = offer.OfferId;
        }
        var fixture = ReplayFixtureLoader.Load(json.ToJsonString());
        Assert.Equal(bound ? offer.OfferId : null, fixture.Commands.Single(row => row.Kind == "BuyItem").OfferId);
        var executor = new StoreSimulationExecutor(catalog, fixture.InitialState.Gold, fixture.InitialState.Experience,
            fixture.InitialState.Life, fixture.InitialState.Mana, startingRandomSeed: checked((uint)fixture.RngSeed));
        var replay = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        Assert.Equal(CommandStatus.Accepted, replay.Results[0].Status);
        Assert.Equal(CommandStatus.Accepted, replay.Results[1].Status);
        Assert.Equal(CommandRejectReason.Unspecified, replay.Results[1].RejectReason);
        Assert.Equal(25U, replay.FinalSnapshot.Players.Single().Gold);
        Assert.Single(replay.FinalSnapshot.Players.Single().Inventory);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void ExplicitInvalidQuoteInReplayGetsTheSameReceiptAsOnTheWire(string quote)
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(1, [new(0, 42, 75)]);
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "replay", "stores", "basic-buy.json");
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        var purchase = json["commands"]!.AsArray().Single(row => row!["kind"]!.GetValue<string>() == "BuyItem")!;
        purchase["payload"]!["offer_id"] = quote;
        var fixture = ReplayFixtureLoader.Load(json.ToJsonString());
        Assert.Equal(quote, fixture.Commands.Single(row => row.Kind == "BuyItem").OfferId);

        var wireCatalog = new StoreCatalog();
        wireCatalog.AddStore(1, [new(0, 42, 75)]);
        var wireStore = new StoreSimulationExecutor(wireCatalog, 100);
        var wireCommands = new AuthoritativeCommandServer(wireStore);
        Assert.Equal(CommandStatus.Accepted, wireCommands.Process("A", new() {
            ClientSequence = 1, RequestedTick = 10, OpenStoreRequested = new() { StoreId = 1 },
        }, 10).Status);
        var wirePurchase = Command.Parser.ParseFrom(new Command {
            ClientSequence = 2, RequestedTick = 12,
            PurchaseRequested = new() { StoreId = 1, StoreSlot = 0, OfferId = quote },
        }.ToByteArray());
        var expected = wireCommands.Process("A", wirePurchase, 12);
        Assert.Equal(CommandRejectReason.NotAllowed, expected.RejectReason);

        var executor = new StoreSimulationExecutor(catalog, fixture.InitialState.Gold, fixture.InitialState.Experience,
            fixture.InitialState.Life, fixture.InitialState.Mana, startingRandomSeed: checked((uint)fixture.RngSeed));
        var replay = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        Assert.Equal(expected, replay.Results[1]);
        var player = Assert.Single(replay.FinalSnapshot.Players);
        Assert.Equal(100U, player.Gold);
        Assert.Empty(player.Inventory);
    }

    [Fact]
    public void OfferMetadataRoundTripsButDoesNotEnterGameplayHashesAndMalformedQuotesAreRefused()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)]);
        var source = new StoreSimulationExecutor(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
        source.Execute("buyer", new() { OpenStoreRequested = new() { StoreId = 3 } }, 0);
        var wire = Snapshot.Parser.ParseFrom(source.CreateSnapshot("buyer", 1, 0).ToByteArray());
        var quoted = wire.ActiveStore.Items.Single();
        Assert.Matches("^[0-9a-f]{64}$", quoted.OfferId);
        AuthoritativeSnapshotValidator.Validate(wire);
        var model = new AuthoritativeClientModel();
        model.Apply(new(Snapshot: wire));
        Assert.Equal(quoted.OfferId, model.Snapshot!.ActiveStore.Items.Single().OfferId);
        var hash = SnapshotStateHasher.Compute(wire);
        quoted.ClearOfferId();
        Assert.Equal(hash, SnapshotStateHasher.Compute(wire));
        AuthoritativeSnapshotValidator.Validate(wire); // Old snapshots remain readable.
        new AuthoritativeClientModel().Apply(new(Snapshot: wire));
        quoted.OfferId = "malformed";
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new(Snapshot: wire)));
    }

    [Fact]
    public void LegacyUnboundPurchaseUsesThePreviousStoreSlotPath()
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20)]);
        var source = new StoreSimulationExecutor(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
        var commands = new AuthoritativeCommandServer(source);
        Assert.Equal(CommandStatus.Accepted, commands.Process("buyer", new() { ClientSequence = 1,
            OpenStoreRequested = new() { StoreId = 3 } }, 0).Status);
        var result = commands.Process("buyer", new() { ClientSequence = 2,
            PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 } }, 0);
        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(980U, source.GetPlayerState("buyer").Gold);
        Assert.Equal(11U, Assert.Single(source.GetPlayerState("buyer").Inventory).ItemSeed);
        Assert.Empty(catalog.GetItems(3));
    }
}
