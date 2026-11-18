using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class StoreOfferBindingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReopeningAnAlreadyOpenStorePreventsPurchaseUntilAcknowledged(bool quotes)
    {
        await using var client = Client(); var model = new AuthoritativeClientModel();
        var view = View();
        if (!quotes) view.ActiveStore.Items.Single().ClearOfferId();
        client.ApplyMessageToModel(model, new(Snapshot: view));
        Assert.True(client.CanPurchase);
        var open = client.QueueRealtime(new() { OpenStoreRequested = new() { StoreId = 3 } }, 1);
        var buy = new Command { PurchaseRequested = new() { StoreId = 3, StoreSlot = 0, OfferId = new string('a', 64) } };
        Assert.False(client.CanPurchase); Assert.Equal(0UL, client.QueueRealtime(buy, 1));
        Assert.Equal(1, client.PendingCommandCount);
        Assert.Equal(open + 1, client.QueueRealtime(new() { MoveRequested = new() { DirectionX = 1 } }, 1));
    }

    [Fact]
    public async Task NormalPurchaseFreezesTheExactDisplayedOfferAndDoesNotRewriteAnExplicitQuote()
    {
        await using var client = Client(); var model = new AuthoritativeClientModel();
        client.ApplyMessageToModel(model, new(Snapshot: View()));
        var command = new Command { PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 } };
        Assert.NotEqual(0UL, client.QueueRealtime(command, 1));
        Assert.Equal(new string('a', 64), command.PurchaseRequested.OfferId);
        var other = View(); other.Tick = 2; other.ActiveStore.Items[0].OfferId = new string('b', 64);
        client.ApplyMessageToModel(model, new(Snapshot: other));
        Assert.Equal(new string('a', 64), command.PurchaseRequested.OfferId);
        var explicitQuote = new Command { PurchaseRequested = new() {
            StoreId = 3, StoreSlot = 0, OfferId = command.PurchaseRequested.OfferId,
        } };
        Assert.NotEqual(0UL, client.QueueRealtime(explicitQuote, 2));
        Assert.Equal(new string('a', 64), explicitQuote.PurchaseRequested.OfferId);
    }

    [Fact]
    public async Task OlderSnapshotWithoutAnOfferIdUsesTheLegacyPurchasePath()
    {
        await using var client = Client(); var model = new AuthoritativeClientModel();
        var view = View(); view.ActiveStore.Items[0].ClearOfferId();
        client.ApplyMessageToModel(model, new(Snapshot: view));
        Assert.True(client.CanPurchase);
        var purchase = new Command { PurchaseRequested = new() { StoreId = 3, StoreSlot = 0 } };
        Assert.NotEqual(0UL, client.QueueRealtime(purchase, 1));
        Assert.False(purchase.PurchaseRequested.HasOfferId);
        Assert.Equal(1, client.PendingCommandCount);
    }

    [Fact]
    public async Task MissingQuoteInAModernStoreCannotDowngradeTheSelectedOffer()
    {
        await using var client = Client();
        var model = new AuthoritativeClientModel();
        var view = View();
        view.ActiveStore.Items.Add(new StoreItemSnapshot { StoreSlot = 1, ItemSeed = 12, Price = 20, State = new() });
        client.ApplyMessageToModel(model, new(Snapshot: view));
        Assert.Equal(0UL, client.QueueRealtime(new() { PurchaseRequested = new() { StoreId = 3, StoreSlot = 1 } }, 1));
        Assert.Equal(0, client.PendingCommandCount);
    }

    [Fact]
    public async Task AnExplicitEmptyPurchaseQuoteIsNotTreatedAsALegacyRequest()
    {
        await using var client = Client();
        var model = new AuthoritativeClientModel();
        client.ApplyMessageToModel(model, new(Snapshot: View()));
        Assert.Equal(0UL, client.QueueRealtime(new() { PurchaseRequested = new() {
            StoreId = 3, StoreSlot = 0, OfferId = string.Empty,
        } }, 1));
        Assert.Equal(0, client.PendingCommandCount);
    }

    private static AuthoritativeClient Client() => new(new("127.0.0.1", 1, "offers", "0.1.0", "content"));
    private static Snapshot View() => new() { Tick = 1,
        Players = { new PlayerSnapshot { EntityId = 1, Life = 100, LifeMaximum = 100, ActiveStoreId = 3 } },
        ActiveStore = new() { StoreId = 3, Items = { new StoreItemSnapshot {
            StoreSlot = 0, ItemSeed = 11, Price = 20, State = new ItemStateSnapshot(), OfferId = new string('a', 64),
        } } },
    };
}
