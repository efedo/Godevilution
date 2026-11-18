using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed partial class AuthoritativeClient
{
    public bool CanPurchase
    {
        get {
            lock (pendingLock) {
                if (HasPendingStoreContextChange() || retrySnapshot?.ActiveStore is not { } store) return false;
                if (!HasStoreQuotes(store)) return store.Items.Count != 0;
                foreach (var item in store.Items)
                    if (item.HasOfferId && Devilution.Protocol.AuthoritativeStoreOfferIdentity.IsValid(item.OfferId)) return true;
                return false;
            }
        }
    }

    private static bool HasStoreQuotes(StoreSnapshot store)
    {
        foreach (var item in store.Items)
            if (item.HasOfferId) return true;
        return false;
    }

    private bool HasPendingStoreContextChange()
    {
        foreach (var entry in pending.Values)
            if (entry.Command.IntentCase is Command.IntentOneofCase.OpenStoreRequested or Command.IntentOneofCase.CloseStoreRequested
                || entry.Command.TalkToTownerRequested is { TownerId: 6 }) return true;
        return false;
    }

    /** A zero sequence means no purchase was queued. Never assign a new identity to an old transmitted quote. */
    private bool BindPurchase(Command command)
    {
        if (command.PurchaseRequested is not { } purchase) return true;
        if (HasPendingStoreContextChange()) return false;
        if (purchase.HasOfferId)
            return Devilution.Protocol.AuthoritativeStoreOfferIdentity.IsValid(purchase.OfferId);
        if (retrySnapshot?.ActiveStore is not { } store || store.StoreId != purchase.StoreId) return false;
        foreach (var item in store.Items) {
            if (item.StoreSlot != purchase.StoreSlot) continue;
            // Field absence, not an empty/invalid quote, explicitly identifies an older host.
            if (!HasStoreQuotes(store)) return true;
            if (!item.HasOfferId || !Devilution.Protocol.AuthoritativeStoreOfferIdentity.IsValid(item.OfferId)) return false;
            purchase.OfferId = item.OfferId;
            return true;
        }
        return false;
    }
}
