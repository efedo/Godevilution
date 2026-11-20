using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal enum NativeStoreAction { Menu, Talk, Buy, Sell, Repair, Identify, Recharge, RefillMana, Stash }

internal readonly record struct NativeResidentMenu(int Towner, string Name, string Title, uint StoreId);

internal static class NativeTownStorePresentation
{
    internal static NativeResidentMenu? ForGreeting(Snapshot? snapshot, PlayerSnapshot player, DialogueEvent dialogue)
    {
        if (player.LevelId != 0 || dialogue.QuestId != 0 || dialogue.MessageId == 0
            || dialogue.SourceEntityId != player.EntityId) return null;
        var row = snapshot?.TownerGreetings.FirstOrDefault(greeting => greeting.LevelId == player.LevelId
            && greeting.MessageId == dialogue.MessageId
            && AuthoritativeInteractionRange.IsAdjacent(player, greeting.PositionX, greeting.PositionY));
        return row is null ? null : ForResident(row.TownerId);
    }

    // StartSmith, StartHealer, StartStoryteller, StartWitch and StartBoy in stores.cpp.
    internal static NativeResidentMenu? ForResident(int towner) => towner switch {
        0 => new(towner, "Griswold", "Blacksmith's shop", 1),
        1 => new(towner, "Pepin", "Healer's home", 4),
        3 => new(towner, "Ogden", "Tavern", 0),
        4 => new(towner, "Cain", "The Town Elder", 11),
        5 => new(towner, "Farnham", "Farnham the Drunk", 0),
        6 => new(towner, "Adria", "Witch's shack", AuthoritativeWitchStore.StoreId),
        7 => new(towner, "Gillian", "Gillian the Barmaid", 0),
        8 => new(towner, "Wirt", "Wirt the Peg-legged boy", 3),
        _ => null,
    };

    internal static NativeResidentMenu? ForStore(uint id) => id switch {
        1 => ForResident(0),
        4 => ForResident(1),
        11 => ForResident(4),
        AuthoritativeWitchStore.StoreId or AuthoritativeWitchStore.LegacyManaServiceId => ForResident(6),
        3 => ForResident(8),
        _ => null,
    };

    internal static IEnumerable<NativeStoreAction> Actions(NativeResidentMenu? resident, uint storeId, StoreSnapshot? store)
    {
        if (resident is not null) yield return NativeStoreAction.Talk;
        if (storeId == 0) {
            if (resident?.Towner == 7) yield return NativeStoreAction.Stash;
            yield break;
        }
        var services = store?.Services;
        if (storeId != 11 && (storeId != AuthoritativeWitchStore.LegacyManaServiceId || store?.Items.Count > 0))
            yield return NativeStoreAction.Buy;
        if (storeId is 1 or AuthoritativeWitchStore.StoreId
            || storeId == AuthoritativeWitchStore.LegacyManaServiceId && services?.Recharge == true)
            yield return NativeStoreAction.Sell;
        if (services?.Repair ?? storeId == 1) yield return NativeStoreAction.Repair;
        if (services?.Recharge ?? storeId == AuthoritativeWitchStore.StoreId) yield return NativeStoreAction.Recharge;
        if (services?.Identify ?? storeId == 11) yield return NativeStoreAction.Identify;
        if (services?.RefillMana ?? storeId is AuthoritativeWitchStore.StoreId or AuthoritativeWitchStore.LegacyManaServiceId)
            yield return NativeStoreAction.RefillMana;
    }

    internal static bool AcceptsSale(StoreSnapshot store, PlayerItemReference reference, ItemStateSnapshot item)
    {
        if (item.Deleted || item.ItemType < 0 || ItemPresentationStyle.Resolve(item) == Protocol.ItemPresentationKind.Gold) return false;
        if (store.StoreId != 1) return AuthoritativeWitchStore.CanSell(store, reference, item);
        // The vanilla smith takes weapons, armor and jewelry, plus oils.
        return item.ItemActionKind is ItemActionKind.ApplyBlacksmithOil or ItemActionKind.ApplyAccuracyOil
            or ItemActionKind.ApplySharpnessOil or ItemActionKind.ApplyFortitudeOil
            || item.ItemType is not (0 or 10 or 11) && item.ItemClass is not (3 or 4 or 5);
    }

    internal static bool ShowAdmittedStore(bool connected, uint activeStore, uint displayedStore,
        bool nativeStoreOpen, bool temporaryTrade)
        => connected && activeStore != 0 && !temporaryTrade
            && (!nativeStoreOpen || activeStore != displayedStore);

    internal static uint? SalePrice(StoreSnapshot stock, PlayerItemReference reference, ItemStateSnapshot item)
    {
        if (stock.Quotes?.Items.Any(row => row.Sell is not null) == true) {
            var price = stock.Quotes.Items.FirstOrDefault(row => row.Item is { } quotedItem
                && quotedItem.Page == reference.Page
                && AuthoritativeItemActionRules.AreSameReference(quotedItem, reference))?.Sell;
            return price is { RejectReason: CommandRejectReason.Unspecified } ? price.Price : null;
        }
        // Older servers have no sale quote. The vanilla store uses base or identified value divided by four.
        if (!AcceptsSale(stock, reference, item)) return null;
        var value = item.Magical != 0 && item.Identified ? item.IdentifiedValue : item.Value;
        return (uint)Math.Max(1, value / 4);
    }

    internal static NativeUiRect PriceColumn(NativeUiRect row, int scrollBarWidth)
        => new(row.Right - scrollBarWidth - 94, row.Y, 86, row.Height);

    internal static NativeUiRect Place(int width, int playHeight, bool list)
    {
        // DrawSTextBack is the narrow right-hand frame; item lists use DrawQTextBack.
        var boxWidth = list ? 591 : 271;
        return new(width / 2 + (list ? -boxWidth / 2 : 24), Math.Max(0, (playHeight - 303) / 2), boxWidth, 303);
    }
}

internal readonly record struct NativeSaleOffer(uint StoreId, PlayerItemLocation Location, uint Slot,
    uint Seed, uint ItemId, uint CreateInfo, int ItemIndex, uint Price);

internal sealed class NativeSaleConfirmation
{
    internal NativeSaleOffer? Offer { get; private set; }
    internal void Open(NativeSaleOffer offer) => Offer = offer;
    internal void Cancel() => Offer = null;

    internal bool TryConfirm(NativeSaleOffer? current)
    {
        var accepted = Offer is not null && Offer == current;
        Cancel();
        return accepted;
    }
}
