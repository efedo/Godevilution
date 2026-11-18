using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class StorePurchaseInteroperabilityTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OldAndNewPeersCanPurchaseAcrossTheRealWireAndSimulationBoundary(bool newClient, bool newHost)
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)]);
        var host = new StoreSimulationExecutor(catalog, 100, startingLife: 100, startingLifeMaximum: 100);
        Assert.True(host.Execute("buyer", new() { OpenStoreRequested = new() { StoreId = 3 } }, 0).Succeeded);
        var published = host.CreateSnapshot("buyer", 1, 0);
        if (!newHost) published.ActiveStore.Items.Single().ClearOfferId();
        var received = Snapshot.Parser.ParseFrom(published.ToByteArray());
        Assert.Equal(newHost, received.ActiveStore.Items.Single().HasOfferId);
        AuthoritativeSnapshotValidator.Validate(received);
        var purchase = new Command { ClientSequence = 1, RequestedTick = 1,
            PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 } };
        await using var client = new AuthoritativeClient(new("127.0.0.1", 1, "store-compat", "0.1.0", "content"));
        if (newClient) {
            var model = new AuthoritativeClientModel();
            client.ApplyMessageToModel(model, new(Snapshot: received));
            Assert.True(client.CanPurchase);
            Assert.NotEqual(0UL, client.QueueRealtime(purchase, received.Tick));
        }
        // An old client writes only fields 1/2; an old host publishes only fields 1..4.
        var decoded = Command.Parser.ParseFrom(purchase.ToByteArray());
        Assert.Equal(newClient && newHost, decoded.PurchaseRequested.HasOfferId);
        if (decoded.PurchaseRequested.HasOfferId)
            Assert.Equal(received.ActiveStore.Items.Single().OfferId, decoded.PurchaseRequested.OfferId);
        var commands = new AuthoritativeCommandServer(host);
        var receipt = commands.Process("buyer", decoded, decoded.RequestedTick);
        Assert.Equal(CommandStatus.Accepted, receipt.Status);
        Assert.Equal(80U, host.GetPlayerState("buyer").Gold);
        Assert.Equal(11U, Assert.Single(host.GetPlayerState("buyer").Inventory).ItemSeed);
        Assert.Equal(CommandStatus.Duplicate, commands.Process("buyer", decoded, decoded.RequestedTick).Status);
        Assert.Equal(80U, host.GetPlayerState("buyer").Gold);
    }

    [Fact]
    public void LegacyRequestsStillCannotBorrowALaterOpening()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)]);
        var host = new StoreSimulationExecutor(catalog, 100);
        var commands = new AuthoritativeCommandServer(host);
        Assert.Equal(CommandStatus.Accepted, commands.Process("buyer", new() { ClientSequence = 10,
            OpenStoreRequested = new() { StoreId = 3 } }, 0).Status);
        var stale = new Command { ClientSequence = 9, PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 } };
        Assert.False(stale.PurchaseRequested.HasOfferId);
        Assert.Equal(CommandRejectReason.NotAllowed, commands.Process("buyer", stale, 0).RejectReason);
        Assert.Equal(100U, host.GetPlayerState("buyer").Gold);
        var fresh = stale.Clone(); fresh.ClientSequence = 11;
        Assert.Equal(CommandStatus.Accepted, commands.Process("buyer", fresh, 0).Status);
    }

    [Fact]
    public void PresentButEmptyQuotesNeverFallBackToTheLegacyPath()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)]);
        var host = new StoreSimulationExecutor(catalog, 100, startingLife: 100, startingLifeMaximum: 100);
        Assert.True(host.Execute("buyer", new() { OpenStoreRequested = new() { StoreId = 3 } }, 0).Succeeded);
        var command = Command.Parser.ParseFrom(new Command { ClientSequence = 1,
            PurchaseRequested = new() { StoreId = 3, StoreSlot = 0, OfferId = string.Empty } }.ToByteArray());
        Assert.True(command.PurchaseRequested.HasOfferId);
        Assert.Equal(CommandRejectReason.NotAllowed, new AuthoritativeCommandServer(host).Process("buyer", command, 0).RejectReason);
        var snapshot = host.CreateSnapshot("buyer", 1, 0);
        snapshot.ActiveStore.Items.Single().OfferId = string.Empty;
        snapshot = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        Assert.True(snapshot.ActiveStore.Items.Single().HasOfferId);
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(snapshot));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new(Snapshot: snapshot)));
        Assert.Equal(100U, host.GetPlayerState("buyer").Gold);
    }
}
