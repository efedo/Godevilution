using Devilution.Domain.Inventory;

namespace Devilution.Diablo;

/**
 * Wirt's offer (SpawnBoy) and Griswold's premium items (SpawnPremium), generated on Town entry in native
 * SetupTownStores order after the Witch, kept per player and saved with the store catalog.
 */
public sealed partial class DiabloStoreCommandProcessor
{
    /** Native BoyEnter: the price of a look at Wirt's item. */
    public const uint NativeBoyViewFee = 50;

    /**
     * Older command logs were recorded before these stocks existed; their replays keep the authored Wirt stock and
     * no premium items, so the shared random stream is unchanged for them.
     */
    internal bool UseNativeTownVendorStock { get; set; } = true;

    private uint? configuredWirtStoreId, configuredSmithStoreId;

    private void ConfigureNativeVendors()
    {
        var rows = catalog.CaptureAll();
        configuredWirtStoreId = rows.FirstOrDefault(row => row.Role == AuthoritativeStoreRole.Wirt)?.StoreId;
        configuredSmithStoreId = rows.FirstOrDefault(row => row.Role == AuthoritativeStoreRole.Smith)?.StoreId;
        catalog.NativeVendorGameMode = nativeWitchGameMode;
    }

    private bool HasNativeVendorItems => UseNativeTownVendorStock && nativeWitchItems?.Invoke() is not null;

    internal uint? NativeWirtStoreId => HasNativeVendorItems ? configuredWirtStoreId : null;

    internal uint? NativeSmithStoreId => HasNativeVendorItems ? configuredSmithStoreId : null;

    /** Native SetupTownStores: SpawnWitch, then SpawnBoy and SpawnPremium (Smith and Healer stock stay authored). */
    internal void EnsureNativeTownStores(AuthoritativePlayerState player, bool refresh = false)
    {
        EnsureNativeWitchStock(player, refresh);
        EnsureNativeBoyStock(player, refresh);
        EnsureNativePremiumStock(player, refresh);
    }

    private AuthoritativeCathedralThemeItemPlayerContext VendorPlayerContext(AuthoritativePlayerState player)
        => new(MaximumManaBase: player.BaseManaMaximum, MaximumLifeBase: player.BaseLifeMaximum);

    private static int NativeCharacterLevel(AuthoritativePlayerState player)
        => (int)Math.Clamp(player.CharacterLevel, 1U, 50U);

    private StoreItem ProjectVendorItem(AuthoritativeCathedralInitialItemState raw, uint slot, uint price)
    {
        var runtime = nativeWitchItems!()!;
        var projection = runtime.ProjectNativeItem(0, 0, raw.Seed, price, raw, runtime.GetVendorContentBinding(raw.ItemIndex),
            runtime.Profile.ContentInventoryDimensions);
        return new StoreItem(slot, raw.Seed, price, projection.State);
    }

    /** Native items.cpp SpawnBoy on Town entry; the first look also creates it for a hero without one. */
    internal void EnsureNativeBoyStock(AuthoritativePlayerState player, bool refresh = false)
    {
        if (player.EntityId == 0 || player.LevelId != townLevelId || NativeWirtStoreId is not { } storeId
            || !refresh && catalog.HasPersonalStock(storeId, player.EntityId)) return;
        var current = catalog.GetPersonalStock(storeId, player.EntityId);
        var runtime = nativeWitchItems!()!;
        var result = AuthoritativeCathedralThemeItemGenerator.SpawnBoy(random.State, NativeCharacterLevel(player),
            current is { Items.Count: > 0 }, current?.GenerationLevel ?? 0, runtime.Profile.ItemCatalog,
            nativeWitchGameMode, VendorPlayerContext(player));
        if (result is null) return;
        var value = (uint)result.Item.IdentifiedValue;
        var offer = ProjectVendorItem(result.Item, 0, value + value / 2);
        var wasOpen = player.ActiveStoreId == storeId;
        catalog.SetPersonalStock(storeId, new(player.EntityId, result.ItemLevel, [offer]));
        // Native InitStores closes the menu on load; saved open sessions have no runtime lease yet.
        if (wasOpen) player.ActiveStoreId = null;
        random.Restore(result.FinalRandomState);
    }

    /** Native items.cpp SpawnPremium on Town entry, from premiumItemLevel 1 for a hero without premium stock. */
    internal void EnsureNativePremiumStock(AuthoritativePlayerState player, bool refresh = false)
    {
        if (player.EntityId == 0 || player.LevelId != townLevelId || NativeSmithStoreId is not { } storeId) return;
        var current = catalog.GetPremiumStock(storeId, player.EntityId);
        if (!refresh && current is not null) return;
        var runtime = nativeWitchItems!()!;
        var level = NativeCharacterLevel(player);
        if (current is not null && current.GenerationLevel >= level) return;
        var result = AuthoritativeCathedralThemeItemGenerator.SpawnPremium(random.State, level,
            current?.Items ?? [], current?.GenerationLevel ?? 1,
            raw => ProjectVendorItem(raw, 0, (uint)raw.IdentifiedValue), runtime.Profile.ItemCatalog,
            nativeWitchGameMode, VendorPlayerContext(player));
        catalog.SetPremiumStock(storeId, new(player.EntityId, result.ItemLevel,
            result.Items.Select((item, slot) => item with { StoreSlot = (uint)slot }).ToArray()));
        random.Restore(result.FinalRandomState);
    }

    /** Native StartSmithPremiumBuy and StartBoyBuy: CanUseItem against the buyer's current stats. */
    private static StoreItem WithStatFlag(AuthoritativePlayerState player, StoreItem item)
        => item with { State = item.State with { StatFlag = player.Attributes.Strength.Current >= item.State.MinimumStrength
            && player.Attributes.Magic.Current >= item.State.MinimumMagic
            && player.Attributes.Dexterity.Current >= item.State.MinimumDexterity } };

    /** Griswold's premium items for an open Smith session, in their native slots. */
    internal IReadOnlyList<StoreItem> CapturePremiumItems(AuthoritativePlayerState player, uint storeId)
        => NativeSmithStoreId == storeId && catalog.GetPremiumStock(storeId, player.EntityId) is { } stock
            ? stock.Items.Select(item => WithStatFlag(player, item)).ToArray()
            : [];

    private bool IsNativeBoyStore(uint storeId) => NativeWirtStoreId == storeId;

    private bool IsNativeBoyPurchase(AuthoritativePlayerState player, uint storeId)
        => IsNativeBoyStore(storeId) && catalog.HasPersonalStock(storeId, player.EntityId);

    /** Native BoyEnter: "What have you got?" takes 50 gold (TakePlrsMoney) or shows the not-enough-gold page. */
    private DiabloIntentResult ViewStoreItem(AuthoritativePlayerState player, DiabloViewStoreItemIntent intent)
    {
        if (player.ActiveStoreId != intent.StoreId || !IsNativeBoyPurchase(player, intent.StoreId))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (catalog.GetItems(intent.StoreId, player.EntityId).Count == 0)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        // One BoyEnter per visit: native leaves his menu only by closing the store, so a repeat costs nothing.
        if (player.StoreLookPaid) return DiabloIntentResult.Accepted;
        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        BindStoreSession(player);
        if (!SpendGold(player, NativeBoyViewFee, hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        player.RecordStoreLookPaid();
        return DiabloIntentResult.Accepted;
    }

    /** Wirt's item stays out of the presentation snapshot until this visit's look is paid. */
    internal bool WithholdsBoyItem(AuthoritativePlayerState player, uint storeId)
        => IsNativeBoyPurchase(player, storeId) && !player.StoreLookPaid
            && catalog.GetItems(storeId, player.EntityId).Count > 0;

    /** Native stores.cpp SmithBuyPItem: pay the value, unidentify a normal item, place it, then ReplacePremium. */
    private DiabloIntentResult PurchasePremium(AuthoritativePlayerState player, DiabloPurchaseIntent intent,
        ulong appliedTick)
    {
        if (player.ActiveStoreId != intent.StoreId || NativeSmithStoreId != intent.StoreId)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var stock = catalog.GetPremiumStock(intent.StoreId, player.EntityId);
        var item = CapturePremiumItems(player, intent.StoreId).FirstOrDefault(row => row.StoreSlot == intent.StoreSlot);
        if (stock is null || item is null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (intent.ExpectedOfferId is { } expected
            && (expected.Length != 64 || !string.Equals(expected, item.OfferId, StringComparison.Ordinal)))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var rejection = rules.ValidatePurchase(item, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);
        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        var targetCell = -1;
        if (player.Inventory.Count >= 40)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (player.InventoryGrid.Count > 0) {
            targetCell = InventoryGridLayout.FindNativePlacement(player.InventoryGrid,
                item.State.InventoryWidth, item.State.InventoryHeight);
            if (targetCell < 0)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        // The replacement is generated before anything changes, so a generator failure leaves the hero untouched.
        // Native takes the money first and then StoreAutoPlace; the room was already checked (SmithPremiumBuyEnter's
        // NoRoom), so the order cannot change the outcome. Like the other host purchases it never auto-equips.
        var runtime = nativeWitchItems!()!;
        var (raw, finalState) = AuthoritativeCathedralThemeItemGenerator.ReplacePremium(random.State,
            (int)intent.StoreSlot, NativeCharacterLevel(player), runtime.Profile.ItemCatalog, nativeWitchGameMode,
            VendorPlayerContext(player));
        var replacement = ProjectVendorItem(raw, intent.StoreSlot, (uint)raw.IdentifiedValue);
        var replaced = stock with {
            Items = stock.Items.Select(row => row.StoreSlot == intent.StoreSlot ? replacement : row).ToArray(),
        };
        if (!catalog.IsValidPremiumStock(replaced))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (!SpendGold(player, item.Price, hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        var owned = item.State.Magical == 0 ? item.State with { Identified = false } : item.State;
        var inventoryIndex = player.Inventory.Count;
        player.Inventory.Add(new OwnedStoreItem(intent.StoreId, item.StoreSlot, item.ItemSeed, item.Price, appliedTick, owned));
        if (targetCell >= 0)
            InventoryGridLayout.Fill(player.InventoryGrid, targetCell, inventoryIndex,
                owned.InventoryWidth, owned.InventoryHeight);
        catalog.SetPremiumStock(intent.StoreId, replaced);
        random.Restore(finalState);
        return DiabloIntentResult.Accepted;
    }
}
