using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeWitchStoreTests
{
    [Theory]
    [InlineData(2U)] [InlineData(10U)]
    public void RegenerationClosesTheWitchSessionAndRefusesItsPendingPurchase(uint alias)
    {
        var (_, catalog, p, hero, random) = Create();
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(alias), 0).Succeeded);
        var before = p.CaptureStoreItems(hero, alias).Single(item => item.StoreSlot == 3);
        hero.MarkLevelVisited(8);
        p.EnsureNativeWitchStock(hero, refresh: true);
        Assert.Null(hero.ActiveStoreId);
        var after = catalog.GetItems(2, hero.EntityId).Single(item => item.StoreSlot == 3);
        Assert.NotEqual((before.ItemSeed, before.Price), (after.ItemSeed, after.Price));
        var seed = random.State; var gold = hero.Gold;
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(hero, new DiabloPurchaseIntent(alias, 3), 1).Failure);
        Assert.Equal(gold, hero.Gold); Assert.Empty(hero.Inventory); Assert.Empty(hero.Belt);
        Assert.Equal(seed, random.State); Assert.Contains(after, catalog.GetItems(2, hero.EntityId));
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(alias), 2).Succeeded);
        Assert.Equal(after.ItemSeed, p.CaptureStoreItems(hero, alias).Single(item => item.StoreSlot == 3).ItemSeed);
    }

    [Fact]
    public void PersonalReplacementInvalidatesOnlyItsOwnerAndFinitePurchasesKeepTheSession()
    {
        var (_, catalog, p, hero, _) = Create();
        var (_, _, _, peer, _) = Create(); peer.EntityId = 2;
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        Assert.True(p.Execute(peer, new DiabloOpenStoreIntent(2), 0).Succeeded);
        var retained = catalog.CaptureAll().Single().PersonalStocks!.Single(row => row.PlayerEntityId == 1);
        catalog.SetPersonalStock(2, retained);
        Assert.Null(hero.ActiveStoreId); Assert.Equal(2U, peer.ActiveStoreId);
        Assert.True(p.Execute(peer, new DiabloPurchaseIntent(2, 3), 1).Succeeded);
        Assert.Equal(2U, peer.ActiveStoreId);
        Assert.True(p.Execute(peer, new DiabloPurchaseIntent(2, 0), 2).Succeeded);
    }
    [Theory]
    [InlineData(AuthoritativeStoreRole.Smith)] [InlineData(AuthoritativeStoreRole.Healer)] [InlineData(AuthoritativeStoreRole.Wirt)]
    public void RealNativeLevelLoadClearsOtherSavedVendorMenusToo(AuthoritativeStoreRole role)
    {
        var (f, _, _, hero, _) = Create();
        f.Stores.AddStore(3, [new(0, 11, 20)], role);
        Assert.True(f.Simulation.Execute(hero, new DiabloOpenStoreIntent(3), 0).Succeeded);
        f.Simulation.LoadParticipantLevel(hero);
        Assert.Null(hero.ActiveStoreId);
        Assert.Equal(DiabloRuleFailure.NotAllowed, f.Simulation.Execute(hero, new DiabloPurchaseIntent(3, 0), 0).Failure);
        Assert.Equal(10000U, hero.Gold);
    }

}
