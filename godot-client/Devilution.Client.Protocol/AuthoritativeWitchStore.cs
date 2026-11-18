using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public static class AuthoritativeWitchStore
{
    public const uint StoreId = 2;
    public const uint LegacyManaServiceId = 10;

    /** Native stores.cpp StartWitchSell/WitchWillBuy: carried miscellaneous items and staves only. */
    public static bool CanSell(StoreSnapshot? store, PlayerItemReference? reference, ItemStateSnapshot? item)
    {
        if (store?.StoreId is not (StoreId or LegacyManaServiceId)) return true;
        if (store.StoreId == LegacyManaServiceId && store.Services?.Recharge != true) return false;
        return reference?.Location is PlayerItemLocation.Inventory or PlayerItemLocation.Belt
            && item is { Deleted: false, ItemType: 0 or 10 }
            && item.ItemClass != 5 && !(item.MiscId > 29 && item.MiscId < 41)
            && item.ItemIndex is not (>= 6 and <= 22) and not 33;
    }

    public static Command OpenCommand() => new() { OpenStoreRequested = new() { StoreId = StoreId } };
}
