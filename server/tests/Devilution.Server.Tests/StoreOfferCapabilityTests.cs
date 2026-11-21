using System.Net;
using System.Net.Sockets;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class StoreOfferCapabilityTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task OmissionCannotBuyAReplacementForAQuoteCapablePeer(bool clockGated, bool quoteCapable)
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)]);
        var executor = new StoreSimulationExecutor(catalog, 100, startingLife: 100, startingLifeMaximum: 100);
        ulong clock = 10;
        await using var host = new AuthoritativeTcpServer(
            new AuthoritativeCommandServer(executor),
            new ProtocolHandshake(new("server-build", "0.1.0", "content-hash", 20)),
            () => Volatile.Read(ref clock), snapshotProvider: executor, participantInitializer: executor) {
            UseClockGatedCommandScheduling = clockGated,
        };
        host.Start();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, host.Port, token);
        await using var stream = client.GetStream();
        await EnvelopeCodec.WriteAsync(stream, new Envelope { ClientHello = new() {
            ClientBuildId = "buyer", ProtocolSchemaVersion = "0.1.0", ContentManifestHash = "content-hash",
            SupportsClockGatedCommands = clockGated, SupportsStoreOfferQuotes = quoteCapable,
        } }, token);
        Assert.NotNull((await ReadAsync()).ServerHello);
        Assert.NotNull((await ReadAsync()).Snapshot);

        var opened = await SendAsync(new() { ClientSequence = 1, OpenStoreRequested = new() { StoreId = 3 } });
        Assert.Equal(CommandStatus.Accepted, opened.Receipt.Status);
        var original = Assert.Single(opened.Snapshot.ActiveStore.Items);
        catalog.ReplaceStore(3, [new(0, 19, 75)]);
        var reopened = await SendAsync(new() { ClientSequence = 2, OpenStoreRequested = new() { StoreId = 3 } });
        var replacement = Assert.Single(reopened.Snapshot.ActiveStore.Items);
        Assert.NotEqual(original.OfferId, replacement.OfferId);
        Assert.Equal(0U, replacement.StoreSlot);

        var omitted = await SendAsync(new() {
            ClientSequence = 3, PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 },
        });
        if (!quoteCapable) {
            Assert.Equal(CommandStatus.Accepted, omitted.Receipt.Status);
            Assert.Equal(19U, Assert.Single(Assert.Single(omitted.Snapshot.Players).Inventory).ItemSeed);
            return;
        }

        Assert.Equal(CommandStatus.Rejected, omitted.Receipt.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, omitted.Receipt.RejectReason);
        var beforeBuy = Assert.Single(omitted.Snapshot.Players);
        Assert.Empty(beforeBuy.Inventory);
        Assert.Equal(100U, beforeBuy.Gold);
        var quoted = await SendAsync(new() {
            ClientSequence = 4, PurchaseRequested = new() { StoreId = 3, StoreSlot = 0, OfferId = replacement.OfferId },
        });
        Assert.Equal(CommandStatus.Accepted, quoted.Receipt.Status);
        Assert.Equal(19U, Assert.Single(Assert.Single(quoted.Snapshot.Players).Inventory).ItemSeed);

        async Task<Envelope> ReadAsync()
            => (await EnvelopeCodec.ReadAsync(stream, token)) ?? throw new EndOfStreamException();

        async Task<(CommandResult Receipt, Snapshot Snapshot)> SendAsync(Command command)
        {
            command.RequestedTick = Volatile.Read(ref clock) + 2;
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                CommandBatch = new() { Commands = { command } },
            }, token);
            if (clockGated) {
                while (host.PendingCommandCount == 0)
                    await Task.Delay(5, token);
                Volatile.Write(ref clock, command.RequestedTick);
            }

            CommandResult? receipt = null;
            while (true) {
                var response = await ReadAsync();
                Assert.Null(response.Error);
                if (response.CommandAck is { } ack)
                    receipt = Assert.Single(ack.Results);
                if (response.Snapshot is { } snapshot && receipt is not null)
                    return (receipt, snapshot);
            }
        }
    }
}
