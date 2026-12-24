namespace Devilution.Diablo;

/**
 * Griswold's premium items (stores.cpp premiumItems and premiumItemLevel), kept per player beside his basic stock.
 * Replacing a sold slot keeps the open Smith session; the slot's new offer id refuses a stale request.
 */
public sealed partial class StoreCatalog
{
    private readonly Dictionary<(uint StoreId, uint PlayerId), DiabloPersonalStoreState> premiumStocks = [];

    internal DiabloPersonalStoreState? GetPremiumStock(uint storeId, uint playerId)
        => premiumStocks.TryGetValue((storeId, playerId), out var stock)
            ? stock with { Items = stock.Items.Select(CloneStoreItem).ToArray() }
            : null;

    internal void SetPremiumStock(uint storeId, DiabloPersonalStoreState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!roles.TryGetValue(storeId, out var role) || role != AuthoritativeStoreRole.Smith)
            throw new InvalidDataException("Premium stock requires a registered Smith.");
        if (!IsValidNativePremiumStock(state, NativeVendorGameMode))
            throw new InvalidDataException("Invalid native premium stock.");
        premiumStocks[(storeId, state.PlayerEntityId)] = state with { Items = state.Items.Select(CloneStoreItem).ToArray() };
    }

    private IReadOnlyList<DiabloPersonalStoreState>? CapturePremiumStocks(uint storeId)
    {
        var rows = premiumStocks.Where(pair => pair.Key.StoreId == storeId).OrderBy(pair => pair.Key.PlayerId)
            .Select(pair => pair.Value with { Items = pair.Value.Items.Select(CloneStoreItem).ToArray() }).ToArray();
        return rows.Length == 0 ? null : rows;
    }

    private Dictionary<(uint StoreId, uint PlayerId), DiabloPersonalStoreState> ValidatePremiumStocks(
        IReadOnlyList<DiabloStoreCatalogState> states)
    {
        var result = new Dictionary<(uint StoreId, uint PlayerId), DiabloPersonalStoreState>();
        foreach (var store in states) {
            if (store?.PremiumStocks is not { } stocks) continue;
            if (!roles.TryGetValue(store.StoreId, out var role) || role != AuthoritativeStoreRole.Smith)
                throw new InvalidDataException("Premium stock has an invalid vendor.");
            foreach (var stock in stocks) {
                if (!IsValidNativePremiumStock(stock, NativeVendorGameMode))
                    throw new InvalidDataException("Invalid retained native premium stock.");
                if (!result.TryAdd((store.StoreId, stock!.PlayerEntityId), stock with { Items = stock.Items.Select(CloneStoreItem).ToArray() }))
                    throw new InvalidDataException("Duplicate premium stock owner.");
            }
        }
        return result;
    }

    internal bool IsValidPremiumStock(DiabloPersonalStoreState stock) => IsValidNativePremiumStock(stock, NativeVendorGameMode);

    /** The game mode of the native vendor stock, set by the store processor; multiplayer premium items are never jewelry. */
    internal DiabloGameMode? NativeVendorGameMode
    {
        get => nativeVendorGameMode;
        set {
            // A catalog restored before the processor configured its vendors is checked once the mode is known.
            if (premiumStocks.Values.Any(stock => !IsValidNativePremiumStock(stock, value)))
                throw new InvalidDataException("Retained native premium stock does not fit the game mode.");
            nativeVendorGameMode = value;
        }
    }

    private DiabloGameMode? nativeVendorGameMode;

    /**
     * Six slots in native order, each a premium item priced at its value (SmithBuyPItem). A slot's create level is at
     * least premiumItemLevel + itemLevelAdd (SpawnPremium and its level shift); ReplacePremium uses the character level,
     * which is never lower in Town.
     */
    private static bool IsValidNativePremiumStock(DiabloPersonalStoreState? stock, DiabloGameMode? mode)
        => stock is { PlayerEntityId: not 0, GenerationLevel: >= 1 and <= 50, Items: { } items }
            && items.Count == AuthoritativeCathedralThemeItemGenerator.NumSmithPremiumItems
            && items.Select((item, index) => item is { State: { } state } && item.StoreSlot == index
                && (state.CreateInfo & 0x3F) is var level
                && level >= Math.Clamp(stock.GenerationLevel + AuthoritativeCathedralThemeItemGenerator.ItemLevelAdd[index], 1, 30)
                && level <= 30
                && !(mode == DiabloGameMode.Multiplayer && state.ItemType is 12 or 13)
                && !state.Deleted && state.ItemType is not (0 or 10 or 11)
                && state.IdentifiedValue is >= 0 and <= AuthoritativeCathedralThemeItemGenerator.MaxVendorValue
                && item.Price == (uint)state.IdentifiedValue
                && (state.CreateInfo & AuthoritativeCathedralThemeItemGenerator.CreateFlagSmithPremium) != 0).All(valid => valid);
}
