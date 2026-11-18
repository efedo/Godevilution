using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class AuthoritativeWitchStoreTests
{
    [Fact]
    public void HudAndKeyboardOpenTheWitchShopRatherThanTheLegacyManaOnlyService()
    {
        var command = Command.Parser.ParseFrom(AuthoritativeWitchStore.OpenCommand().ToByteArray());
        Assert.Equal(2U, command.OpenStoreRequested.StoreId);
        Assert.NotEqual(AuthoritativeWitchStore.LegacyManaServiceId, command.OpenStoreRequested.StoreId);
    }

    [Theory]
    [InlineData(0, 3, 6, 25, PlayerItemLocation.Inventory, true)]
    [InlineData(0, 3, 21, 98, PlayerItemLocation.Belt, true)]
    [InlineData(10, 1, 23, 36, PlayerItemLocation.Inventory, true)]
    [InlineData(10, 1, 23, 36, PlayerItemLocation.Equipment, false)]
    [InlineData(0, 3, 6, 25, PlayerItemLocation.Stash, false)]
    [InlineData(1, 1, 0, 1, PlayerItemLocation.Inventory, false)]
    [InlineData(0, 5, 0, 20, PlayerItemLocation.Inventory, false)]
    [InlineData(0, 3, 31, 35, PlayerItemLocation.Inventory, false)]
    public void ShopSaleControlUsesNativeWitchClassesAndCarriedLocations(int type, int itemClass, int misc, int index,
        PlayerItemLocation location, bool expected)
    {
        var store = new StoreSnapshot { StoreId = 2, Services = new() { Recharge = true } };
        Assert.Equal(expected, AuthoritativeWitchStore.CanSell(store, new() { Location = location },
            new() { ItemType = type, ItemClass = itemClass, MiscId = misc, ItemIndex = index }));
    }

    [Theory]
    [InlineData(2U)] [InlineData(10U)]
    public void PublishedWitchStockKeepsPaidRechargeAndManaServiceAvailable(uint storeId)
    {
        var store = new StoreSnapshot { StoreId = storeId, Services = new() { Recharge = true, RefillMana = true } };
        store.Items.Add(new StoreItemSnapshot { StoreSlot = 0, ItemSeed = 5, Price = 50 });
        var availability = AuthoritativeStoreServicePresentation.Evaluate(true, store, true, false, false, false, false);
        Assert.True(availability.CanRecharge);
        Assert.True(availability.CanRefillMana);
        Assert.False(availability.CanRepair);
        Assert.False(availability.CanIdentify);
    }
}
