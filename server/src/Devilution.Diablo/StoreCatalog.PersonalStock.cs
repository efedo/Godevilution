namespace Devilution.Diablo;

public sealed partial class StoreCatalog
{
    private readonly Dictionary<(uint StoreId, uint PlayerId), PersonalStock> personalStocks = [];

    public IReadOnlyList<StoreItem> GetItems(uint storeId, uint playerId)
        => personalStocks.TryGetValue((storeId, playerId), out var stock) ? stock.State.Items.ToArray() : GetItems(storeId);

    internal bool HasPersonalStock(uint storeId, uint playerId) => personalStocks.ContainsKey((storeId, playerId));

    internal DiabloPersonalStoreState? GetPersonalStock(uint storeId, uint playerId)
        => personalStocks.TryGetValue((storeId, playerId), out var stock)
            ? stock.State with { Items = stock.State.Items.Select(CloneStoreItem).ToArray() }
            : null;

    internal void SetPersonalStock(uint storeId, DiabloPersonalStoreState state)
    {
        if (!stores.ContainsKey(storeId)) throw new InvalidDataException("Personal stock requires a registered store.");
        var replacement = new PersonalStock(state with { Items = state.Items.Select(CloneStoreItem).ToArray() });
        if (personalStocks.TryGetValue((storeId, state.PlayerEntityId), out var previous)) previous.Session.Invalidate();
        personalStocks[(storeId, state.PlayerEntityId)] = replacement;
    }

    internal bool RemovePersonalItem(uint storeId, uint playerId, uint slot)
    {
        if (!personalStocks.TryGetValue((storeId, playerId), out var stock)
            || !stock.State.Items.Any(item => item.StoreSlot == slot)) return false;
        personalStocks[(storeId, playerId)] = stock with { State = stock.State with { Items = stock.State.Items.Where(item => item.StoreSlot != slot).ToArray() } };
        return true;
    }

    private IReadOnlyList<DiabloPersonalStoreState>? CapturePersonalStocks(uint storeId)
    {
        var rows = personalStocks.Where(pair => pair.Key.StoreId == storeId).OrderBy(pair => pair.Key.PlayerId)
            .Select(pair => pair.Value.State with { Items = pair.Value.State.Items.Select(CloneStoreItem).ToArray() }).ToArray();
        return rows.Length == 0 ? null : rows;
    }

    private Dictionary<(uint StoreId, uint PlayerId), PersonalStock> ValidatePersonalStocks(
        IReadOnlyList<DiabloStoreCatalogState> states)
    {
        var result = new Dictionary<(uint StoreId, uint PlayerId), PersonalStock>();
        foreach (var store in states) {
            if (store?.PersonalStocks is not { } stocks) continue;
            if (!roles.TryGetValue(store.StoreId, out var role) || role is not (AuthoritativeStoreRole.Witch or AuthoritativeStoreRole.Wirt))
                throw new InvalidDataException("Personal Witch stock has an invalid vendor.");
            foreach (var stock in stocks) {
                if (role == AuthoritativeStoreRole.Wirt) {
                    if (!IsValidNativeBoyStock(stock))
                        throw new InvalidDataException("Invalid retained native Wirt stock.");
                } else if (stock is null || stock.PlayerEntityId == 0 || stock.GenerationLevel is < 6 or > 16
                    || stock.Items is null || stock.Items.Count is < 3 or > 17
                    || stock.Items.Any(item => item is null || item.State is null || item.StoreSlot >= 17 || item.Price != item.State.IdentifiedValue
                        || item.State.Deleted || item.State.ItemType is not (0 or 10)
                        || item.State.Magical is < 0 or > 1 || item.Price > 140000)
                    || stock.Items.Select(item => item.StoreSlot).Distinct().Count() != stock.Items.Count
                    || Enumerable.Range(0, 3).Any(slot => !stock.Items.Any(item => item.StoreSlot == slot
                        && item.State.ItemIndex == new[] { 25, 30, 27 }[slot]
                        && item.State.CreateInfo == stock.GenerationLevel))
                    || stock.Items.Any(item => item.StoreSlot >= 3
                        && item.State.CreateInfo != (stock.GenerationLevel | 0x2000)))
                    throw new InvalidDataException("Invalid retained native Witch stock.");
                if (!result.TryAdd((store.StoreId, stock.PlayerEntityId), new PersonalStock(stock with { Items = stock.Items.Select(CloneStoreItem).ToArray() })))
                    throw new InvalidDataException("Duplicate personal store stock owner.");
            }
        }
        return result;
    }

    /** Native SpawnBoy state: boyItemLevel and at most one offer, priced at its value plus half. */
    private static bool IsValidNativeBoyStock(DiabloPersonalStoreState? stock)
        => stock is { PlayerEntityId: not 0, GenerationLevel: >= 0 and <= 25, Items: { Count: <= 1 } items }
            && items.All(item => item is { StoreSlot: 0, State: { } state }
                && !state.Deleted && state.ItemType is not (0 or 10 or 11)
                && state.IdentifiedValue is >= 0 and <= AuthoritativeCathedralThemeItemGenerator.MaxBoyValue
                && item.Price == checked((uint)(state.IdentifiedValue + state.IdentifiedValue / 2))
                && (state.CreateInfo & AuthoritativeCathedralThemeItemGenerator.CreateFlagBoy) != 0);
}
