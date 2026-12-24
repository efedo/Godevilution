namespace Devilution.Diablo;

public sealed partial class DiabloStoreCommandProcessor
{
    private Func<AuthoritativeCathedralItemRuntime?>? nativeWitchItems;
    private DiabloGameMode nativeWitchGameMode;
    internal uint NativeWitchStoreId { get; private set; } = 2;
    private bool HasNativeWitch => nativeWitchItems?.Invoke() is not null
        && catalog.TryGetRole(NativeWitchStoreId, out var role) && role == AuthoritativeStoreRole.Witch;

    internal void ConfigureNativeWitch(Func<AuthoritativeCathedralItemRuntime?> items, DiabloGameMode gameMode)
    {
        NativeWitchStoreId = catalog.CaptureAll().FirstOrDefault(row => row.Role == AuthoritativeStoreRole.Witch)?.StoreId ?? 2;
        nativeWitchItems = items;
        nativeWitchGameMode = gameMode;
        ConfigureNativeVendors();
    }

    internal uint StockStoreId(uint storeId) => HasNativeWitch && storeId == adriaStoreId ? NativeWitchStoreId : storeId;

    internal void EnsureNativeWitchStock(AuthoritativePlayerState player, bool refresh = false)
    {
        if (player.EntityId == 0 || player.LevelId != townLevelId || !HasNativeWitch
            || !refresh && catalog.HasPersonalStock(NativeWitchStoreId, player.EntityId)) return;
        var runtime = nativeWitchItems!()!;
        var profile = runtime.Profile;
        var level = AuthoritativeCathedralThemeItemGenerator.WitchStoreLevel(
            checked((int)player.CharacterLevel), player.VisitedLevelIds, nativeWitchGameMode);
        var result = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(random.State, level,
            profile.ItemCatalog, nativeWitchGameMode,
            new(MaximumManaBase: player.BaseManaMaximum, MaximumLifeBase: player.BaseLifeMaximum));
        var stock = result.Items.Select((raw, index) => {
            var binding = runtime.GetContentBinding(raw.ItemIndex);
            var projection = runtime.ProjectNativeItem(index, 0, raw.Seed, checked((uint)raw.IdentifiedValue), raw,
                binding, profile.ContentInventoryDimensions);
            return new StoreItem(checked((uint)index), raw.Seed, projection.Price, projection.State);
        }).ToArray();
        var wasOpen = IsNativeWitchSession(player);
        catalog.SetPersonalStock(NativeWitchStoreId, new(player.EntityId, level, stock));
        // Native InitStores closes the menu on load; saved open sessions have no runtime lease yet.
        if (wasOpen) player.ActiveStoreId = null;
        random.Restore(result.FinalRandomState);
    }

    internal IReadOnlyList<StoreItem> CaptureStoreItems(AuthoritativePlayerState player, uint storeId)
        => catalog.GetItems(StockStoreId(storeId), player.EntityId).Select(item => {
            item = AdjustWitchBook(player, storeId, item);
            if (IsNativeBoyPurchase(player, storeId)) item = WithStatFlag(player, item);
            // Legacy stock must use the same hydrated state for publication, quote checks and placement.
            var state = items?.ResolveAuthoredMetadata(item.State, item.ItemSeed) ?? item.State;
            return ReferenceEquals(state, item.State) ? item : item with { State = state };
        }).ToArray();

    /** Native stores.cpp WitchBookLevel and StartWitchBuy; buying does not require usable stats. */
    private StoreItem AdjustWitchBook(AuthoritativePlayerState player, uint storeId, StoreItem item)
    {
        if (!HasNativeWitch || StockStoreId(storeId) != NativeWitchStoreId) return item;
        var state = item.State;
        if (state.MiscId == 24 && spells is not null && spells.TryGet((uint)state.SpellId, out var spell)) {
            var raw = nativeWitchItems!()!.Profile.ItemCatalog.Spells.Single(row => row.NativeSpellId == spell.NativeSpellId);
            var known = player.MemorizedSpells.FirstOrDefault(row => row.SpellId == (uint)state.SpellId)?.Level ?? 0;
            var minimum = ResolveBookMinimumMagic(raw.MinimumMagic, known);
            state = state with { MinimumMagic = minimum };
        }
        return item with { State = state with { StatFlag = player.Attributes.Strength.Current >= state.MinimumStrength
            && player.Attributes.Magic.Current >= state.MinimumMagic
            && player.Attributes.Dexterity.Current >= state.MinimumDexterity } };
    }

    /** Native inventory.cpp CanBePlacedOnBelt, before StoreAutoPlace's inventory fallback. */
    private bool CanPlaceWitchItemOnBelt(AuthoritativeItemState item)
        => item.InventoryWidth == 1 && item.InventoryHeight == 1 && item.StatFlag && item.ItemType != 11
            && nativeWitchItems!()!.Profile.ItemCatalog.Items.Single(row => row.NativeItemIndex == item.ItemIndex).Usable;

    private static bool IsNativeRechargeLocation(DiabloPlayerItemReference? reference)
        => reference is null || reference.Value.Location == DiabloPlayerItemLocation.Inventory
            || reference.Value.Location == DiabloPlayerItemLocation.Equipment
                && reference.Value.Slot == DiabloCastSourceRules.LeftHandEquipmentSlot;

    private bool IsManaService(AuthoritativePlayerState player)
        => player.LevelId == townLevelId && (player.ActiveStoreId == adriaStoreId
            || HasNativeWitch && player.ActiveStoreId == NativeWitchStoreId);

    private bool IsNativeWitchSession(AuthoritativePlayerState player)
        => player.ActiveStoreId is { } storeId && HasNativeWitch && StockStoreId(storeId) == NativeWitchStoreId;

    private bool IsNativeWitchPurchase(AuthoritativePlayerState player, uint storeId)
        => HasNativeWitch && StockStoreId(storeId) == NativeWitchStoreId
            && catalog.HasPersonalStock(NativeWitchStoreId, player.EntityId);
}
