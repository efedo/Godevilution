using Devilution.Domain.Inventory;
using Devilution.Engine;

namespace Devilution.Diablo;

/**
 * Applies Diablo store and owned-item intents without transport, host, or
 * persistence dependencies.
 */
public sealed partial class DiabloStoreCommandProcessor
{
    /** Reserved service-only store used by Adria's mana refill action. */
    public const uint AdriaStoreId = 10;
    /** Reserved service-only store used by Cain's paid identification action. */
    public const uint StorytellerStoreId = 11;
    /** Native compatibility message used by older packs for Na-Krul notes. */
    private const int LegacyQuestNoteDialogueMessageId = 322;

    private readonly StoreCatalog catalog;
    private readonly IDiabloStoreRules rules;
    private readonly AuthoritativeCombatRules combatRules;
    private readonly DeterministicLegacyRandom random;
    private readonly uint identifyAbilitySpellId;
    private readonly uint repairAbilitySpellId;
    private readonly uint rechargeAbilitySpellId;
    private readonly uint adriaStoreId;
    private readonly uint storytellerStoreId;
    private readonly AuthoritativeSpellCatalog? spells;
    private readonly AuthoritativeItemCatalog? items;
    private readonly AuthoritativeTownerGreetingCatalog? townerGreetings;
    private readonly uint townLevelId;
    internal DiabloWorldState? AudioWorld { get; set; }

    // These IDs mirror _talker_id in legacy-native/game/towners/towners.hpp. They are
    // only used to connect validated greeting locations to native store roles.
    private const int SmithTownerId = 0;
    private const int HealerTownerId = 1;
    private const int StorytellerTownerId = 4;
    private const int WitchTownerId = 6;
    private const int BarmaidTownerId = 7;
    private const int WirtTownerId = 8;

    public DiabloStoreCommandProcessor(
        StoreCatalog catalog,
        IDiabloStoreRules? rules = null,
        AuthoritativeCombatRules? combatRules = null,
        DeterministicLegacyRandom? random = null,
        uint identifyAbilitySpellId = 0,
        uint repairAbilitySpellId = 0,
        uint rechargeAbilitySpellId = 0,
        AuthoritativeSpellCatalog? spells = null,
        AuthoritativeItemCatalog? items = null,
        uint adriaStoreId = AdriaStoreId,
        uint townLevelId = AuthoritativePortalRules.TownLevelId,
        uint storytellerStoreId = StorytellerStoreId,
        AuthoritativeTownerGreetingCatalog? townerGreetings = null)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.rules = rules ?? new DiabloStoreRules();
        this.combatRules = combatRules ?? new AuthoritativeCombatRules(10, 1, 100);
        this.random = random ?? new DeterministicLegacyRandom(0);
        this.identifyAbilitySpellId = identifyAbilitySpellId;
        this.repairAbilitySpellId = repairAbilitySpellId;
        this.rechargeAbilitySpellId = rechargeAbilitySpellId;
        if (adriaStoreId == 0)
            throw new ArgumentOutOfRangeException(nameof(adriaStoreId));
        if (storytellerStoreId == 0 || storytellerStoreId == adriaStoreId)
            throw new ArgumentOutOfRangeException(nameof(storytellerStoreId));
        this.adriaStoreId = adriaStoreId;
        this.storytellerStoreId = storytellerStoreId;
        this.townLevelId = townLevelId;
        this.spells = spells;
        this.items = items;
        this.townerGreetings = townerGreetings;
    }

    public DiabloIntentResult Execute(
        AuthoritativePlayerState player,
        DiabloStoreIntent intent,
        ulong appliedTick)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(intent);

        // Native menu admission is a transaction boundary. When validated
        // greeting metadata is active, preflight entry before hydration so a
        // rejected request cannot change item dimensions. The metadata-free
        // path intentionally retains the historical hydration order.
        if (townerGreetings is not null) {
            DiabloIntentResult? preflight = intent switch {
                DiabloOpenStoreIntent open => ValidateOpenStore(player, open.StoreId),
                DiabloOpenStashIntent => ValidateOpenStash(player),
                _ => null,
            };
            if (preflight is { Succeeded: false })
                return preflight.Value;
        }

        // A queued potion can arrive after lethal damage. Consumption is not
        // resurrection, and refusal must precede even metadata hydration.
        if (intent is DiabloUseConsumableIntent
            && (player.Life <= 0 || player.CombatMode == DiabloPlayerCombatMode.Death
                || player.CurrentAction?.Kind == DiabloPlayerActionKind.Death))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        HydrateInventoryDimensions(player);
        if (KeepsGoldInPiles)
            DiabloGoldInventory.SettleWallet(player, combatRules, AllocateGoldStackSeed, items);

        return intent switch {
            DiabloOpenStoreIntent open => OpenStore(player, open.StoreId),
            DiabloCloseStoreIntent => CloseStore(player),
            DiabloOpenStashIntent => OpenStash(player),
            DiabloCloseStashIntent => CloseStash(player),
            DiabloDepositStashGoldIntent deposit => DepositStashGold(player, deposit.Amount),
            DiabloWithdrawStashGoldIntent withdraw => WithdrawStashGold(player, withdraw.Amount),
            DiabloSplitGoldIntent split => SplitGold(player, split),
            DiabloSortInventoryIntent => SortInventory(player),
            DiabloPurchaseIntent { Premium: true } premium => PurchasePremium(player, premium, appliedTick),
            DiabloPurchaseIntent purchase => Purchase(player, purchase, appliedTick),
            DiabloViewStoreItemIntent view => ViewStoreItem(player, view),
            DiabloSellItemIntent sale => Sell(player, sale.Item, sale.LegacyInventoryIndex),
            DiabloRepairItemIntent repair => Repair(player, repair),
            DiabloRechargeItemIntent recharge => Recharge(player, recharge),
            DiabloIdentifyItemIntent identify => Identify(player, identify),
            DiabloReadBookIntent readBook => ReadBook(player, readBook),
            DiabloUseConsumableIntent useConsumable => UseConsumable(player, useConsumable),
            DiabloRefillManaIntent => RefillMana(player),
            DiabloMoveInventoryItemIntent moveInventory => MoveInventoryItem(
                player,
                moveInventory.Item,
                moveInventory.InventoryIndex,
                moveInventory.TargetCell),
            DiabloMoveItemIntent move => MoveItem(player, move),
            DiabloAutoEquipItemIntent autoEquip => AutoEquipItem(player, autoEquip),
            _ => DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed),
        };
    }

    private void HydrateInventoryDimensions(AuthoritativePlayerState player)
    {
        if (items is null)
            return;

        for (var index = 0; index < player.Inventory.Count; index++) {
            var item = player.Inventory[index];
            var state = ResolveInventoryDimensions(item.State);
            if (!ReferenceEquals(state, item.State))
                player.Inventory[index] = item with { State = state };
        }
        for (var index = 0; index < player.Belt.Count; index++) {
            var item = player.Belt[index];
            var state = ResolveInventoryDimensions(item.State);
            if (!ReferenceEquals(state, item.State))
                player.Belt[index] = item with { State = state };
        }
        for (var index = 0; index < player.Equipment.Count; index++) {
            var item = player.Equipment[index];
            var state = ResolveInventoryDimensions(item.State);
            if (!ReferenceEquals(state, item.State))
                player.Equipment[index] = item with { State = state };
        }
        for (var index = 0; index < player.Stash.Count; index++) {
            var item = player.Stash[index];
            var state = ResolveInventoryDimensions(item.State);
            if (!ReferenceEquals(state, item.State))
                player.Stash[index] = item with { State = state };
        }
        if (player.HeldItem is { } heldItem) {
            var state = ResolveInventoryDimensions(heldItem.State);
            if (!ReferenceEquals(state, heldItem.State))
                player.HeldItem = heldItem with { State = state };
        }
    }

    private AuthoritativeItemState ResolveInventoryDimensions(AuthoritativeItemState state)
    {
        return items!.ResolveInventoryDimensions(state);
    }

    private DiabloIntentResult OpenStore(AuthoritativePlayerState player, uint storeId)
    {
        var admission = ValidateOpenStore(player, storeId);
        if (!admission.Succeeded)
            return admission;

        EnsureNativeTownStores(player);
        player.ActiveStoreId = storeId;
        BindStoreSession(player);
        return DiabloIntentResult.Accepted;
    }

    internal void BindStoreSession(AuthoritativePlayerState player)
    {
        if (player.ActiveStoreId is { } storeId)
            player.BindStoreSession(catalog.CaptureSession(StockStoreId(storeId), player.EntityId));
    }

    private DiabloIntentResult ValidateOpenStore(AuthoritativePlayerState player, uint storeId)
    {
        if (player.StashOpen)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if ((storeId == adriaStoreId || storeId == storytellerStoreId)
            && player.LevelId != townLevelId)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (storeId != adriaStoreId
            && storeId != storytellerStoreId
            && !catalog.ContainsStore(storeId))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (!AllowsNativeStoreEntry(player, storeId))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);

        return DiabloIntentResult.Accepted;
    }

    private static DiabloIntentResult CloseStore(AuthoritativePlayerState player)
    {
        player.ActiveStoreId = null;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult OpenStash(AuthoritativePlayerState player)
    {
        var admission = ValidateOpenStash(player);
        if (!admission.Succeeded)
            return admission;

        player.StashOpen = true;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult ValidateOpenStash(AuthoritativePlayerState player)
    {
        if (player.ActiveStoreId is not null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!AllowsNativeStashEntry(player))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        return DiabloIntentResult.Accepted;
    }

    private static DiabloIntentResult CloseStash(AuthoritativePlayerState player)
    {
        player.StashOpen = false;
        return DiabloIntentResult.Accepted;
    }

    /**
     * Resolves only native store roles. Generic stores intentionally remain
     * usable by direct callers even when greeting metadata is active.
     */
    private bool TryGetNativeStoreTownerId(uint storeId, out int townerId)
    {
        if (storeId == adriaStoreId) {
            townerId = WitchTownerId;
            return true;
        }
        if (storeId == storytellerStoreId) {
            townerId = StorytellerTownerId;
            return true;
        }
        if (!catalog.TryGetRole(storeId, out var role)) {
            townerId = default;
            return false;
        }

        var binding = role switch {
            AuthoritativeStoreRole.Smith => (TownerId: SmithTownerId, IsNative: true),
            AuthoritativeStoreRole.Healer => (TownerId: HealerTownerId, IsNative: true),
            AuthoritativeStoreRole.Witch => (TownerId: WitchTownerId, IsNative: true),
            AuthoritativeStoreRole.Wirt => (TownerId: WirtTownerId, IsNative: true),
            AuthoritativeStoreRole.Adria => (TownerId: WitchTownerId, IsNative: true),
            _ => (TownerId: default, IsNative: false),
        };
        townerId = binding.TownerId;
        return binding.IsNative;
    }

    /** Native TalkToTowner admission used only when production metadata exists. */
    private bool AllowsNativeStoreEntry(
        AuthoritativePlayerState player,
        uint storeId)
    {
        if (townerGreetings is null
            || !TryGetNativeStoreTownerId(storeId, out var townerId)) {
            return true;
        }
        return townerGreetings.TryGet(townerId, out var greeting)
            && greeting.LevelId == player.LevelId
            && player.HeldItem is null
            && DeterministicGridMetrics.ChebyshevDistance(
                greeting.PositionX,
                greeting.PositionY,
                player.PositionX,
                player.PositionY) <= 1;
    }

    /** Applies the native store lifecycle after a committed level entry. */
    internal void InvalidateNativeStoreAfterCrossLevelTransition(
        AuthoritativePlayerState player,
        uint sourceLevelId,
        uint destinationLevelId)
    {
        // Native LoadGameLevelStores -> SetupTownStores, including a restart within Town.
        if (destinationLevelId == townLevelId)
            EnsureNativeTownStores(player, refresh: true);
        if (townerGreetings is null
            || sourceLevelId == destinationLevelId
            || destinationLevelId == townLevelId
            || player.ActiveStoreId is not uint storeId
            || !TryGetNativeStoreTownerId(storeId, out _)) {
            return;
        }

        player.ActiveStoreId = null;
    }

    /** Native Gillian admission for opening the server-owned stash. */
    private bool AllowsNativeStashEntry(AuthoritativePlayerState player)
    {
        if (townerGreetings is null)
            return true;
        return townerGreetings.TryGet(BarmaidTownerId, out var greeting)
            && greeting.LevelId == player.LevelId
            && player.HeldItem is null
            && DeterministicGridMetrics.ChebyshevDistance(
                greeting.PositionX,
                greeting.PositionY,
                player.PositionX,
                player.PositionY) <= 1;
    }

    /** Off for command logs older than replay version 13, whose stash transfers changed only the wallet. */
    internal bool KeepsGoldInPiles { get; set; } = true;

    private DiabloIntentResult DepositStashGold(
        AuthoritativePlayerState player,
        uint amount)
    {
        if (!player.StashOpen || amount == 0)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (amount > player.Gold)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        if (amount > uint.MaxValue - player.StashGold)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        if (KeepsGoldInPiles) {
            if (!TryResolveGoldTopology(player, out var hasPiles))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
            // CheckStashPaste takes the held pile. The command names only its amount, so a pile of that size goes first.
            var pile = hasPiles ? player.Inventory.FindIndex(item => item.Price == amount
                && DiabloGoldInventory.IsValidStack(item, combatRules, items)) : -1;
            if (pile >= 0) {
                RemoveTransfer(player, new(DiabloPlayerItemLocation.Inventory, (uint)pile));
                player.Gold -= amount;
            } else if (!SpendGold(player, amount, hasPiles)) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
            }
        } else {
            player.Gold -= amount;
        }
        player.StashGold += amount;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult WithdrawStashGold(
        AuthoritativePlayerState player,
        uint amount)
    {
        if (!player.StashOpen || amount == 0)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (amount > player.StashGold)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        if (amount > uint.MaxValue - player.Gold)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        if (KeepsGoldInPiles) {
            if (!TryResolveGoldTopology(player, out var hasPiles))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
            // qol/stash.cpp limits the withdrawal to RoomForGold.
            if (hasPiles && !DiabloGoldInventory.TryAdd(player, amount, combatRules, AllocateGoldStackSeed,
                    allowTruncatedWalletRemainder: true, recalculateWalletFromTopology: true, items))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            if (!hasPiles)
                player.Gold += amount;
        } else {
            player.Gold += amount;
        }
        player.StashGold -= amount;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult SplitGold(
        AuthoritativePlayerState player,
        DiabloSplitGoldIntent intent)
    {
        if (intent.Amount == 0 || player.HeldItem is not null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (intent.Item.Location is not (DiabloPlayerItemLocation.Inventory
            or DiabloPlayerItemLocation.Belt)
            || !DiabloPlayerItemAccess.TryGet(player, intent.Item, out var source)
            || !DiabloGoldInventory.IsValidStack(source, combatRules, items)
            || intent.Amount > source.Price) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (intent.Amount > player.Gold)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);

        if (intent.Amount == source.Price) {
            DiabloPlayerItemAccess.Remove(player, intent.Item);
        } else {
            DiabloPlayerItemAccess.Replace(
                player,
                intent.Item,
                DiabloGoldInventory.WithValue(
                    source,
                    source.Price - intent.Amount,
                    combatRules,
                    items));
        }

        var held = DiabloGoldInventory.CreateStack(
            AllocateNonzeroGoldStackSeed(),
            intent.Amount,
            combatRules,
            items) with {
                PurchasedAtTick = 0,
            };
        player.Gold -= intent.Amount;
        player.HeldItem = held;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult SortInventory(AuthoritativePlayerState player)
    {
        if (player.HeldItem is not null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (player.Inventory.Count == 0)
            return DiabloIntentResult.Accepted;

        var sortedItems = player.Inventory
            .Select((item, index) => (Item: item, Index: index))
            .OrderByDescending(entry => entry.Item.State.InventoryHeight)
            .ThenByDescending(entry => entry.Item.State.InventoryWidth)
            .ThenBy(entry => entry.Index)
            .Select(entry => entry.Item)
            .ToArray();
        var sortedGrid = Enumerable.Repeat(-1, player.InventoryGrid.Count).ToArray();
        for (var index = 0; index < sortedItems.Length; index++) {
            var state = sortedItems[index].State;
            var targetCell = InventoryGridLayout.FindNativePlacement(
                sortedGrid,
                state.InventoryWidth,
                state.InventoryHeight);
            if (targetCell < 0)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            InventoryGridLayout.Fill(
                sortedGrid,
                targetCell,
                index,
                state.InventoryWidth,
                state.InventoryHeight);
        }

        player.Inventory.Clear();
        player.Inventory.AddRange(sortedItems);
        for (var cell = 0; cell < player.InventoryGrid.Count; cell++)
            player.InventoryGrid[cell] = sortedGrid[cell];
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult Purchase(
        AuthoritativePlayerState player,
        DiabloPurchaseIntent intent,
        ulong appliedTick)
    {
        if (player.ActiveStoreId != intent.StoreId)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var item = CaptureStoreItems(player, intent.StoreId).FirstOrDefault(row => row.StoreSlot == intent.StoreSlot);
        if (item is null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        // Native BoyBuy is reached only through the paid look.
        if (WithholdsBoyItem(player, intent.StoreId))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (intent.ExpectedOfferId is { } expected && (expected.Length != 64 || !string.Equals(expected, item.OfferId, StringComparison.Ordinal)))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var rejection = rules.ValidatePurchase(item, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);

        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        var witchPurchase = IsNativeWitchPurchase(player, intent.StoreId);
        var boyPurchase = IsNativeBoyPurchase(player, intent.StoreId);
        var hasPinnedStock = catalog.TryGetNativePinnedStoreItem(intent.StoreId, intent.StoreSlot, out var pinnedItem);
        if (witchPurchase && intent.StoreSlot < 3) { hasPinnedStock = true; pinnedItem = item; }
        var nativeBeltSlot = witchPurchase
            ? CanPlaceWitchItemOnBelt(item.State) ? FindFreeNativeBeltSlot(player) : null
            : hasPinnedStock ? FindFreeNativeBeltSlot(player) : null;
        if (witchPurchase && nativeBeltSlot is null && player.Inventory.Count >= 40)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var targetCell = -1;
        // Gold topology controls wallet mutation; it does not determine whether
        // a supplied inventory grid must receive the purchased item.
        if (hasPinnedStock && nativeBeltSlot is null) {
            if (player.Inventory.Count >= 40)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            if (player.InventoryGrid.Count > 0) {
                targetCell = InventoryGridLayout.FindNativePlacement(
                    player.InventoryGrid,
                    pinnedItem.State.InventoryWidth,
                    pinnedItem.State.InventoryHeight);
                if (targetCell < 0)
                    return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
        } else if (!hasPinnedStock && nativeBeltSlot is null && player.InventoryGrid.Count > 0) {
            targetCell = InventoryGridLayout.FindNativePlacement(
                player.InventoryGrid,
                item.State.InventoryWidth,
                item.State.InventoryHeight);
            if (targetCell < 0 || player.Inventory.Count >= 40)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        if (hasPinnedStock) {
            if (!SpendGold(player, pinnedItem.Price, hasGoldTopology))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
            var itemSeed = unchecked((uint)random.AdvanceRndSeed());
            StoreItem purchasedItem;
            if (witchPurchase) purchasedItem = item with { ItemSeed = itemSeed };
            else if (!catalog.TryCreateNativePinnedPurchaseItem(
                    intent.StoreId,
                    intent.StoreSlot,
                    itemSeed,
                    out purchasedItem))
                throw new InvalidOperationException("Validated native pinned stock could not be copied for purchase.");
            if (nativeBeltSlot is { } beltSlot) {
                player.Belt.Add(new BeltStoreItem(beltSlot, purchasedItem.ItemSeed, purchasedItem.State));
                return DiabloIntentResult.Accepted;
            }

            var nativeInventoryIndex = player.Inventory.Count;
            player.Inventory.Add(new OwnedStoreItem(
                intent.StoreId,
                pinnedItem.StoreSlot,
                purchasedItem.ItemSeed,
                pinnedItem.Price,
                appliedTick,
                purchasedItem.State));
            if (targetCell >= 0) {
                InventoryGridLayout.Fill(
                    player.InventoryGrid,
                    targetCell,
                    nativeInventoryIndex,
                    purchasedItem.State.InventoryWidth,
                    purchasedItem.State.InventoryHeight);
            }
            return DiabloIntentResult.Accepted;
        }

        if (!(witchPurchase || boyPurchase ? catalog.RemovePersonalItem(StockStoreId(intent.StoreId), player.EntityId, intent.StoreSlot)
                : catalog.RemoveItem(intent.StoreId, intent.StoreSlot)))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);

        if (!SpendGold(player, item.Price, hasGoldTopology))
            throw new InvalidOperationException("Validated purchase Gold could not be removed.");
        if (witchPurchase && nativeBeltSlot is { } finiteBeltSlot) {
            player.Belt.Add(new(finiteBeltSlot, item.ItemSeed, item.State));
            return DiabloIntentResult.Accepted;
        }
        var inventoryIndex = player.Inventory.Count;
        player.Inventory.Add(new OwnedStoreItem(
            intent.StoreId,
            item.StoreSlot,
            item.ItemSeed,
            item.Price,
            appliedTick,
            item.State));
        if (targetCell >= 0) {
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                targetCell,
                inventoryIndex,
                item.State.InventoryWidth,
                item.State.InventoryHeight);
        }
        return DiabloIntentResult.Accepted;
    }

    private static uint? FindFreeNativeBeltSlot(AuthoritativePlayerState player)
    {
        for (uint slot = 0; slot < 8; slot++) {
            if (player.Belt.All(item => item.Slot != slot))
                return slot;
        }
        return null;
    }

    private DiabloIntentResult Sell(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference,
        uint inventoryIndex)
    {
        if (player.ActiveStoreId is null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!TryGetItem(player, reference, inventoryIndex, out var item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (ValidateSaleItem(player.ActiveStoreId.Value, reference, item) is { } rejection)
            return DiabloIntentResult.Rejected(rejection);

        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (hasGoldTopology && DiabloGoldInventory.HasGoldIdentity(item.State, combatRules, items))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        var salePrice = rules.GetSalePrice(item);
        if (uint.MaxValue - player.Gold < salePrice)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);

        if (hasGoldTopology) {
            var topology = CaptureItemTopology(player);
            RemoveItem(player, reference, inventoryIndex);
            if (!DiabloGoldInventory.TryAdd(
                    player,
                    salePrice,
                    combatRules,
                    AllocateGoldStackSeed,
                    allowTruncatedWalletRemainder: true,
                    recalculateWalletFromTopology: false,
                    items)) {
                RestoreItemTopology(player, topology);
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
            return DiabloIntentResult.Accepted;
        }

        player.Gold = checked(player.Gold + salePrice);
        RemoveItem(player, reference, inventoryIndex);
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult Repair(
        AuthoritativePlayerState player,
        DiabloRepairItemIntent intent)
    {
        if (!Enum.IsDefined(intent.Source))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (IsClosedStashTarget(player, intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var isClassAbility = intent.Source == DiabloItemServiceSourceKind.ClassAbility;
        if (isClassAbility) {
            if (!player.HasAbility(
                    DiabloPlayerAbilityKind.Repair,
                    repairAbilitySpellId)) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
        } else if (!AllowsVendorService(player, AuthoritativeStoreRole.Smith)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        if (!TryGetItem(
                player,
                intent.Item,
                intent.LegacyInventoryIndex,
                out var item)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (isClassAbility) {
            if (item.State.Deleted)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            AudioWorld?.PlayNativeEffect("SpellRepair", player, local: true);
            return RepairWithClassAbility(player, intent, item);
        }
        var rejection = rules.ValidateRepair(item, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);

        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        var maximumDurability = ResolveMaximumDurability(item.State);
        ReplaceItem(
            player,
            intent.Item,
            intent.LegacyInventoryIndex,
            item with {
                State = item.State with {
                    Durability = maximumDurability,
                    MaxDurability = maximumDurability == 0
                        ? item.State.MaxDurability
                        : maximumDurability,
                },
            });
        if (!SpendGold(player, rules.GetRepairPrice(item), hasGoldTopology))
            throw new InvalidOperationException("Validated repair Gold could not be removed.");
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult RepairWithClassAbility(
        AuthoritativePlayerState player,
        DiabloRepairItemIntent intent,
        OwnedStoreItem item)
    {
        var durability = item.State.Durability;
        var maximumDurability = ResolveMaximumDurability(item.State);
        if (durability == maximumDurability)
            return DiabloIntentResult.Accepted;
        if (maximumDurability <= 0) {
            RemoveItem(player, intent.Item, intent.LegacyInventoryIndex);
            return DiabloIntentResult.Accepted;
        }

        var level = checked((int)player.CharacterLevel);
        var durabilityLevelOffset = player.PlayerClass?.RepairAbilityDurabilityLevelOffset > 0
            ? player.PlayerClass.RepairAbilityDurabilityLevelOffset
            : 9;
        var repaired = 0;
        do {
            repaired = checked(repaired + level + random.GenerateRnd(level));
            maximumDurability -= Math.Max(
                maximumDurability / (level + durabilityLevelOffset),
                1);
            if (maximumDurability == 0) {
                RemoveItem(player, intent.Item, intent.LegacyInventoryIndex);
                return DiabloIntentResult.Accepted;
            }
        } while (repaired + durability < maximumDurability);

        ReplaceItem(
            player,
            intent.Item,
            intent.LegacyInventoryIndex,
            item with {
                State = item.State with {
                    Durability = Math.Min(durability + repaired, maximumDurability),
                    MaxDurability = maximumDurability,
                },
            });
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult Recharge(
        AuthoritativePlayerState player,
        DiabloRechargeItemIntent intent)
    {
        if (!Enum.IsDefined(intent.Source))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (IsClosedStashTarget(player, intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var isClassAbility = intent.Source == DiabloItemServiceSourceKind.ClassAbility;
        if (isClassAbility) {
            if (!player.HasAbility(
                    DiabloPlayerAbilityKind.Recharge,
                    rechargeAbilitySpellId)) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
        } else if (!AllowsVendorService(player, AuthoritativeStoreRole.Witch)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        if (!TryGetItem(
                player,
                intent.Item,
                intent.LegacyInventoryIndex,
                out var item)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (isClassAbility)
            return RechargeWithClassAbility(player, intent, item);
        if (IsNativeWitchSession(player) && !IsNativeRechargeLocation(intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var rejection = rules.ValidateRecharge(item, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);

        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        var maximumCharges = ResolveChargedMaximumCharges(item.State);
        ReplaceItem(
            player,
            intent.Item,
            intent.LegacyInventoryIndex,
            item with {
                State = item.State with {
                    Charges = maximumCharges,
                    MaxCharges = maximumCharges == 0
                        ? item.State.MaxCharges
                        : maximumCharges,
                },
            });
        if (!SpendGold(player, rules.GetRechargePrice(item), hasGoldTopology))
            throw new InvalidOperationException("Validated recharge Gold could not be removed.");
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult RechargeWithClassAbility(
        AuthoritativePlayerState player,
        DiabloRechargeItemIntent intent,
        OwnedStoreItem item)
    {
        if (item.State.Deleted)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var spellId = ResolveChargedSpellId(item.State);
        var maximumCharges = ResolveChargedMaximumCharges(item.State);
        if (!IsStaff(item.State)
            || spellId <= 0
            || spells is null
            || !spells.TryGet(checked((uint)spellId), out var spell)
            || spell.StaffLevel <= 0
            || item.State.Charges == maximumCharges) {
            return DiabloIntentResult.Accepted;
        }

        var rechargeStrength = checked(
            1 + random.GenerateRnd(checked((int)player.CharacterLevel) / spell.StaffLevel));
        var charges = item.State.Charges;
        do {
            maximumCharges--;
            if (maximumCharges == 0) {
                ReplaceItem(
                    player,
                    intent.Item,
                    intent.LegacyInventoryIndex,
                    item with {
                        State = item.State with { MaxCharges = 0 },
                    });
                return DiabloIntentResult.Accepted;
            }
            charges = checked(charges + rechargeStrength);
        } while (charges < maximumCharges);

        ReplaceItem(
            player,
            intent.Item,
            intent.LegacyInventoryIndex,
            item with {
                State = item.State with {
                    Charges = Math.Min(charges, maximumCharges),
                    MaxCharges = maximumCharges,
                },
            });
        return DiabloIntentResult.Accepted;
    }

    private bool IsStaff(AuthoritativeItemState state)
        => AuthoritativeItemClassification.IsStaff(state, items);

    private DiabloRuleFailure? ValidateSaleItem(uint storeId, DiabloPlayerItemReference? reference, OwnedStoreItem item)
    {
        if (HasNativeWitch && StockStoreId(storeId) == NativeWitchStoreId
            && reference is { Location: not (DiabloPlayerItemLocation.Inventory or DiabloPlayerItemLocation.Belt) })
            return DiabloRuleFailure.NotAllowed;
        if (storeId == adriaStoreId && !HasNativeWitch)
            return DiabloRuleFailure.NotAllowed;
        if (catalog.TryGetRole(StockStoreId(storeId), out var role)
            && !AuthoritativeStoreSalePolicy.Accepts(
                role,
                item.State,
                items,
                spells,
                combatRules.GameVariant)) {
            return DiabloRuleFailure.NotAllowed;
        }
        return rules.ValidateSale(item);
    }

    /** Captures informational service availability without evaluating transaction affordability. */
    internal DiabloStoreServices CaptureStoreServices(AuthoritativePlayerState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return new DiabloStoreServices(
            AllowsVendorService(player, AuthoritativeStoreRole.Smith),
            AllowsVendorService(player, AuthoritativeStoreRole.Witch),
            AllowsPaidIdentification(player),
            IsManaService(player));
    }

    /** Captures paid service quotes without hydrating, mutating, or rolling player state. */
    internal DiabloStoreQuotes? CaptureStoreQuotes(AuthoritativePlayerState player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (player.ActiveStoreId is null || rules is not IDiabloStoreQuoteRules quoteRules)
            return null;

        var services = CaptureStoreServices(player);
        var storeId = player.ActiveStoreId.Value;
        var nativeBuyer = catalog.TryGetRole(StockStoreId(storeId), out var role)
            && role is AuthoritativeStoreRole.Smith or AuthoritativeStoreRole.Witch;
        var itemQuotes = new List<DiabloStoreItemServiceQuotes>();

        void AddItem(DiabloPlayerItemReference reference, OwnedStoreItem item)
        {
            var quotes = new DiabloStoreItemServiceQuotes(
                reference,
                services.Repair ? quoteRules.GetRepairQuote(item, player.Gold) : null,
                services.Recharge ? IsNativeWitchSession(player) && !IsNativeRechargeLocation(reference)
                    ? new DiabloStoreServiceQuote(0, DiabloRuleFailure.InvalidTarget)
                    : quoteRules.GetRechargeQuote(item, player.Gold) : null,
                services.Identify ? quoteRules.GetIdentificationQuote(item, player.Gold) : null) {
                Sell = nativeBuyer ? QuoteSaleItem(storeId, reference, item) : null,
            };
            if (quotes.Repair is not null
                || quotes.Recharge is not null
                || quotes.Identify is not null || quotes.Sell is not null) {
                itemQuotes.Add(quotes);
            }
        }

        for (var index = 0; index < player.Inventory.Count; index++) {
            var item = player.Inventory[index];
            AddItem(
                new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Inventory,
                    checked((uint)index),
                    item.State.StableItemId),
                item);
        }

        foreach (var item in player.Belt) {
            AddItem(
                new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Belt,
                    item.Slot,
                    item.State.StableItemId),
                new OwnedStoreItem(0, item.Slot, item.ItemSeed, 0, 0, item.State));
        }

        foreach (var item in player.Equipment) {
            AddItem(
                new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Equipment,
                    item.Slot,
                    item.State.StableItemId),
                new OwnedStoreItem(0, item.Slot, item.ItemSeed, 0, 0, item.State));
        }

        var refillMana = services.RefillMana
            ? quoteRules.GetManaRefillQuote(player.Mana, player.ManaMaximum, player.Gold)
            : null;
        return new DiabloStoreQuotes(itemQuotes, refillMana);
    }

    private DiabloStoreServiceQuote QuoteSaleItem(uint storeId, DiabloPlayerItemReference reference, OwnedStoreItem item)
        => ValidateSaleItem(storeId, reference, item) is { } refusal
            ? new(0, refusal) : new(rules.GetSalePrice(item), null);

    /** Allows legacy generic catalogs while constraining declared native vendors. */
    private bool AllowsVendorService(
        AuthoritativePlayerState player,
        AuthoritativeStoreRole requiredRole)
    {
        if (player.ActiveStoreId is not uint storeId || storeId == adriaStoreId && !HasNativeWitch)
            return false;
        if (!catalog.TryGetRole(StockStoreId(storeId), out var role))
            return false;
        return role is AuthoritativeStoreRole.Generic || role == requiredRole;
    }

    private int ResolveMaximumDurability(AuthoritativeItemState state)
    {
        if (state.MaxDurability != 0)
            return state.MaxDurability;
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.MaxDurability > 0)
                return definition.MaxDurability;
            if (items.TryGetDurabilityMetadataByMiscId(
                    state.MiscId,
                    out _,
                    out var maximumDurability))
                return maximumDurability;
        }
        return 0;
    }

    private (int MinimumDamage, int MaximumDamage) ResolveBaseDamage(
        AuthoritativeItemState state)
    {
        if (state.MaxDamage > 0)
            return (state.MinDamage, state.MaxDamage);
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.MaxDamage > 0)
                return (definition.MinDamage, definition.MaxDamage);
            if (items.TryGetBaseDamageByMiscId(
                    state.MiscId,
                    out var minimumDamage,
                    out var maximumDamage))
                return (minimumDamage, maximumDamage);
        }
        return (state.MinDamage, state.MaxDamage);
    }

    private int ResolveChargedSpellId(AuthoritativeItemState state)
    {
        if (state.SpellId != 0)
            return state.SpellId;
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.SpellSourceKind == DiabloItemSpellSourceKind.ChargedItem
                && definition.SpellId > 0)
                return definition.SpellId;
            if (items.TryGetChargedItemMetadataByMiscId(
                    state.MiscId,
                    out _,
                    out var spellId))
                return spellId;
        }
        return 0;
    }

    private int ResolveChargedMaximumCharges(AuthoritativeItemState state)
    {
        if (state.MaxCharges != 0)
            return state.MaxCharges;
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.SpellSourceKind == DiabloItemSpellSourceKind.ChargedItem
                && definition.MaxCharges > 0)
                return definition.MaxCharges;
            if (items.TryGetChargedItemMetadataByMiscId(
                    state.MiscId,
                    out var maximumCharges,
                    out _))
                return maximumCharges;
        }
        return 0;
    }

    private DiabloIntentResult ReadBook(
        AuthoritativePlayerState player,
        DiabloReadBookIntent intent)
    {
        var reference = intent.Item ?? new DiabloPlayerItemReference(
            DiabloPlayerItemLocation.Inventory,
            intent.LegacyInventoryIndex);
        if (IsClosedStashTarget(player, reference))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!TryGetItem(
                player,
                reference,
                intent.LegacyInventoryIndex,
                out var item)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (reference.Location is not (DiabloPlayerItemLocation.Inventory
            or DiabloPlayerItemLocation.Belt
            or DiabloPlayerItemLocation.Stash)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        var state = item.State;
        AuthoritativeItemDefinition? definition = null;
        if (items is not null)
            items.TryGetByState(state, out definition);
        var action = ResolveItemActionKind(state);
        var spellId = state.SpellId != 0 ? state.SpellId : definition?.SpellId ?? 0;
        var minimumMagic = state.MinimumMagic != 0
            ? state.MinimumMagic
            : definition?.MinimumMagic ?? 0;
        if (items is not null
            && (spellId <= 0 || minimumMagic == 0)
            && items.TryGetBookMetadataByMiscId(
                state.MiscId,
                out var contentSpellId,
                out var contentMinimumMagic)) {
            if (spellId <= 0)
                spellId = contentSpellId;
            if (minimumMagic == 0)
                minimumMagic = contentMinimumMagic;
        }
        if (state.Deleted
            || action != DiabloItemActionKind.ReadBook
            || !IsBookItem(state)
            || spellId <= 0
            || spells is null
            || !spells.TryGet(checked((uint)spellId), out var spell)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        var previousLevel = player.MemorizedSpells
            .FirstOrDefault(candidate => candidate.SpellId == spell.SpellId)
            ?.Level
            ?? 0;
        var requiredMagic = ResolveBookMinimumMagic(minimumMagic, previousLevel);
        if (player.Attributes.Magic.Current < requiredMagic)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        var nextLevel = checked(previousLevel + 1);
        var memorizedIndex = player.MemorizedSpells.FindIndex(
            candidate => candidate.SpellId == spell.SpellId);
        if (nextLevel <= AuthoritativePlayerLoadoutCatalog.MaximumNativeSpellLevel) {
            var learned = new MemorizedSpellState(spell.SpellId, nextLevel);
            if (memorizedIndex >= 0)
                player.MemorizedSpells[memorizedIndex] = learned;
            else
                player.MemorizedSpells.Add(learned);
        }

        if (!AuthoritativeEquipmentManaRules.HasNoManaItem(player.Equipment)) {
            var manaGain = checked(spell.ManaCost * spell.ManaCostScale);
            player.Mana = Math.Min(player.ManaMaximum, checked(player.Mana + manaGain));
        }
        DiabloPlayerItemAccess.Remove(player, reference);
        AudioWorld?.PlayNativeEffect("ReadBook", player, local: true);
        return DiabloIntentResult.Accepted;
    }

    private bool IsBookItem(AuthoritativeItemState state)
    {
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.GenerationTags.Count > 0)
                return definition.GenerationTags.Contains("Book", StringComparer.OrdinalIgnoreCase);
            if (items.TryGetGenerationTagsByMiscId(state.MiscId, out var tags)
                && tags.Count > 0)
                return tags.Contains("Book", StringComparer.OrdinalIgnoreCase);
        }
        return state.MiscId == 25;
    }

    /** Mirrors Item::updateRequiredStatsCacheForPlayer for the current spell level. */
    internal static int ResolveBookMinimumMagic(int baseMinimumMagic, uint spellLevel)
    {
        var minimumMagic = Math.Max(baseMinimumMagic, 0);
        while (spellLevel > 0) {
            minimumMagic = checked(minimumMagic + 20 * minimumMagic / 100);
            spellLevel--;
            if (minimumMagic + 20 * minimumMagic / 100 > byte.MaxValue)
                return byte.MaxValue;
        }
        return minimumMagic;
    }

    private DiabloIntentResult UseConsumable(
        AuthoritativePlayerState player,
        DiabloUseConsumableIntent intent)
    {
        if (IsClosedStashTarget(player, intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (intent.Item.Location is not (DiabloPlayerItemLocation.Inventory
            or DiabloPlayerItemLocation.Belt
            or DiabloPlayerItemLocation.Stash)
            || !DiabloPlayerItemAccess.TryGet(player, intent.Item, out var item)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }

        // items.cpp Item::isUsable enables the Spectral Elixir after Adria has seen it.
        if (!IsConsumableUsable(item.State) || AudioWorld?.IsNativeSpectralElixirLocked(item.State) == true)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        var action = ResolveItemActionKind(item.State);
        if (item.State.Deleted
            || action is not (DiabloItemActionKind.RestorePartialLife
                or DiabloItemActionKind.RestoreFullLife
                or DiabloItemActionKind.RestorePartialMana
                or DiabloItemActionKind.RestoreFullMana
                or DiabloItemActionKind.RestorePartialLifeAndMana
                or DiabloItemActionKind.RestoreFullLifeAndMana
                or DiabloItemActionKind.IncreaseStrength
                or DiabloItemActionKind.IncreaseMagic
                or DiabloItemActionKind.IncreaseDexterity
                or DiabloItemActionKind.IncreaseVitality
                or DiabloItemActionKind.IncreaseAllAttributes
                or DiabloItemActionKind.ApplyBlacksmithOil
                or DiabloItemActionKind.ApplyAccuracyOil
                or DiabloItemActionKind.ApplySharpnessOil
                or DiabloItemActionKind.ApplyFortitudeOil
                or DiabloItemActionKind.OpenCathedralMap
                or DiabloItemActionKind.ReadQuestNote)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        if (IsArenaOnlyItem(item.State)
            && !AuthoritativeSetLevelMapCatalog.IsArenaRuntimeLevel(player.LevelId)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }

        if (IsOilAction(action))
            return ApplyOil(player, intent, action);

        if (AudioWorld?.NativeAudio is not null)
            AudioWorld.PlayNativeEffect(DiabloNativeAudioCatalog.Item(item.State.NativeCursorGraphic, drop: false),
                player, local: true);

        if (action == DiabloItemActionKind.OpenCathedralMap) {
            return DiabloIntentResult.Accepted with {
                Events = [new DiabloGameplayEvent(
                    DiabloGameplayEventKind.MapOpened,
                    0,
                    player.EntityId,
                    0)],
            };
        }

        if (action == DiabloItemActionKind.ReadQuestNote) {
            return DiabloIntentResult.Accepted with {
                Events = [new DiabloGameplayEvent(
                    DiabloGameplayEventKind.Dialogue,
                    player.EntityId,
                    player.EntityId,
                    0) {
                    MessageId = ResolveItemActionMessageId(item.State, action),
                }],
            };
        }

        switch (action) {
        case DiabloItemActionKind.RestorePartialLife:
            player.Life = Math.Min(
                player.LifeMaximum,
                checked(player.Life + ResolvePartialResource(player.LifeMaximum, player)));
            break;
        case DiabloItemActionKind.RestoreFullLife:
            player.Life = player.LifeMaximum;
            break;
        case DiabloItemActionKind.RestorePartialMana:
            RestorePartialMana(player);
            break;
        case DiabloItemActionKind.RestoreFullMana:
            RestoreFullMana(player);
            break;
        case DiabloItemActionKind.RestorePartialLifeAndMana:
            player.Life = Math.Min(
                player.LifeMaximum,
                checked(player.Life + ResolvePartialResource(player.LifeMaximum, player)));
            RestorePartialMana(player);
            break;
        case DiabloItemActionKind.RestoreFullLifeAndMana:
            player.Life = player.LifeMaximum;
            RestoreFullMana(player);
            break;
        case DiabloItemActionKind.IncreaseStrength:
        case DiabloItemActionKind.IncreaseMagic:
        case DiabloItemActionKind.IncreaseDexterity:
        case DiabloItemActionKind.IncreaseVitality:
            player.ApplyElixir(
                action,
                combatRules.GameVariant == DiabloGameVariant.Hellfire);
            break;
        case DiabloItemActionKind.IncreaseAllAttributes:
            for (var i = 0; i < ResolveItemActionAmount(item.State, action); i++) {
                player.ApplyElixir(DiabloItemActionKind.IncreaseStrength, false);
                player.ApplyElixir(DiabloItemActionKind.IncreaseMagic, false);
                player.ApplyElixir(DiabloItemActionKind.IncreaseDexterity, false);
                player.ApplyElixir(DiabloItemActionKind.IncreaseVitality, false);
            }
            break;
        default:
            throw new InvalidOperationException("Validated item action was not handled.");
        }

        DiabloPlayerItemAccess.Remove(player, intent.Item);
        return DiabloIntentResult.Accepted;
    }

    private int ResolveItemActionAmount(
        AuthoritativeItemState state,
        DiabloItemActionKind action)
    {
        if (items is not null) {
            var hasDefinition = items.TryGetByState(state, out var definition);
            if (hasDefinition)
                return definition.ItemActionAmount;
            if (items.TryGetItemActionMetadataByMiscId(
                    state.MiscId,
                    out var contentAction,
                    out var contentAmount)
                && contentAction == action)
                return contentAmount;
        }

        // Preserve the native Spectral Elixir behavior for states that cannot
        // resolve a stable or native content identity.
        return action == DiabloItemActionKind.IncreaseAllAttributes ? 3 : 1;
    }

    private int ResolveItemActionMessageId(
        AuthoritativeItemState state,
        DiabloItemActionKind action)
    {
        if (action != DiabloItemActionKind.ReadQuestNote)
            return 0;
        if (items is not null
            && items.TryGetByState(state, out var definition)
            && definition.ItemActionMessageId != 0) {
            return definition.ItemActionMessageId;
        }
        return LegacyQuestNoteDialogueMessageId;
    }

    private DiabloItemActionKind ResolveItemActionKind(AuthoritativeItemState state)
    {
        if (state.ItemActionKind != DiabloItemActionKind.None)
            return state.ItemActionKind;
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.ItemActionKind != DiabloItemActionKind.None)
                return definition.ItemActionKind;
            if (items.TryGetItemActionMetadataByMiscId(
                    state.MiscId,
                    out var contentAction,
                    out _))
                return contentAction;
        }
        return DiabloItemActionKind.None;
    }

    private DiabloIntentResult ApplyOil(
        AuthoritativePlayerState player,
        DiabloUseConsumableIntent intent,
        DiabloItemActionKind action)
    {
        if (IsClosedStashTarget(player, intent.Target))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (intent.Target is not { } targetReference
            || targetReference.Location is not (DiabloPlayerItemLocation.Inventory
                or DiabloPlayerItemLocation.Equipment
                or DiabloPlayerItemLocation.Stash)
            || SameLocation(intent.Item, targetReference)
            || !DiabloPlayerItemAccess.TryGet(player, targetReference, out var target)
            || target.State.Deleted
            || IsOilTargetClass(target.State)
            || (action is DiabloItemActionKind.ApplyAccuracyOil
                or DiabloItemActionKind.ApplySharpnessOil)
                && IsArmor(target.State)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }

        var state = target.State;
        var maximumDurability = ResolveMaximumDurability(state);
        if (state.MaxDurability == 0 && maximumDurability > 0)
            state = state with { MaxDurability = maximumDurability };
        if (action == DiabloItemActionKind.ApplySharpnessOil) {
            var baseDamage = ResolveBaseDamage(state);
            if (state.MinDamage == 0
                && state.MaxDamage == 0
                && baseDamage.MaximumDamage > 0) {
                state = state with {
                    MinDamage = baseDamage.MinimumDamage,
                    MaxDamage = baseDamage.MaximumDamage,
                };
            }
        }
        switch (action) {
        case DiabloItemActionKind.ApplyBlacksmithOil:
            if (state.MaxDurability != byte.MaxValue) {
                if (state.Durability < state.MaxDurability) {
                    state = state with {
                        Durability = Math.Min(
                            checked(state.Durability + (state.MaxDurability + 4) / 5),
                            state.MaxDurability),
                    };
                } else if (state.MaxDurability < 100) {
                    state = state with {
                        Durability = state.MaxDurability + 1,
                        MaxDurability = state.MaxDurability + 1,
                    };
                }
            }
            break;
        case DiabloItemActionKind.ApplyAccuracyOil:
            if (state.PlusToHit < 50)
                state = state with { PlusToHit = checked(state.PlusToHit + random.RandomIntBetween(1, 2)) };
            break;
        case DiabloItemActionKind.ApplySharpnessOil:
            if (state.MaxDamage - state.MinDamage < 30 && state.MaxDamage < byte.MaxValue)
                state = state with { MaxDamage = state.MaxDamage + 1 };
            break;
        case DiabloItemActionKind.ApplyFortitudeOil:
            if (state.MaxDurability != byte.MaxValue && state.MaxDurability < 200) {
                var increase = random.RandomIntBetween(10, 50);
                state = state with {
                    MaxDurability = checked(state.MaxDurability + increase),
                    Durability = checked(state.Durability + increase),
                };
            }
            break;
        default:
            throw new InvalidOperationException("Validated item action was not an oil action.");
        }

        DiabloPlayerItemAccess.Replace(player, targetReference, target with { State = state });
        DiabloPlayerItemAccess.Remove(player, intent.Item);
        if (targetReference.Location == DiabloPlayerItemLocation.Equipment)
            player.RecalculateEquipmentResources();
        return DiabloIntentResult.Accepted;
    }

    private static bool IsOilAction(DiabloItemActionKind action)
    {
        return action is DiabloItemActionKind.ApplyBlacksmithOil
            or DiabloItemActionKind.ApplyAccuracyOil
            or DiabloItemActionKind.ApplySharpnessOil
            or DiabloItemActionKind.ApplyFortitudeOil;
    }

    private bool IsArenaOnlyItem(AuthoritativeItemState state)
    {
        if (items is not null) {
            var hasDefinition = items.TryGetByState(state, out var definition);
            if (hasDefinition) {
                if (definition.ArenaOnly.HasValue)
                    return definition.ArenaOnly.Value;
                if (string.Equals(definition.StableSymbol, "arena_potion", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            var miscId = state.MiscId != 0
                ? state.MiscId
                : hasDefinition
                    ? definition.MiscId
                    : 0;
            if (items.TryGetArenaOnlyByMiscId(miscId, out var arenaOnly))
                return arenaOnly;
        }
        if (state.MiscId == 55)
            return true;
        return false;
    }

    /** Enforces authored iUsable metadata before applying a consumable action. */
    private bool IsConsumableUsable(AuthoritativeItemState state)
    {
        if (items is null)
            return true;

        if (items.TryGetByState(state, out var definition))
            return definition.Usable ?? true;
        return items.TryGetUsableByMiscId(state.MiscId, out var usable)
            ? usable
            : true;
    }

    private bool IsOilTargetClass(AuthoritativeItemState state)
    {
        if (items is not null) {
            if (items.TryGetByState(state, out var definition)
                && definition.GenerationTags.Count > 0)
                return HasOilTargetTag(definition.GenerationTags);
            if (items.TryGetGenerationTagsByMiscId(state.MiscId, out var tags)
                && tags.Count > 0)
                return HasOilTargetTag(tags);
        }
        return state.ItemClass is 3 or 4 or 5;
    }

    private static bool HasOilTargetTag(IReadOnlySet<string> tags)
        => tags.Contains("Misc", StringComparer.OrdinalIgnoreCase)
            || tags.Contains("Gold", StringComparer.OrdinalIgnoreCase)
            || tags.Contains("Quest", StringComparer.OrdinalIgnoreCase);

    private bool IsArmor(AuthoritativeItemState state)
        => AuthoritativeItemClassification.IsArmor(state, items);

    private void RestorePartialMana(AuthoritativePlayerState player)
    {
        if (AuthoritativeEquipmentManaRules.HasNoManaItem(player.Equipment))
            return;
        player.Mana = Math.Min(
            player.ManaMaximum,
            checked(player.Mana + ResolvePartialResource(player.ManaMaximum, player, mana: true)));
    }

    private void RestoreFullMana(AuthoritativePlayerState player)
    {
        if (!AuthoritativeEquipmentManaRules.HasNoManaItem(player.Equipment))
            player.Mana = player.ManaMaximum;
    }

    private int ResolvePartialResource(
        int maximumQ6,
        AuthoritativePlayerState player,
        bool mana = false)
    {
        var wholePoints = Math.Max(maximumQ6, 0) >> 6;
        var amount = checked((wholePoints / 8 + random.RandomIntLessThan(wholePoints / 4)) << 6);
        var classSymbol = player.PlayerClass?.Symbol;
        if (mana) {
            if (string.Equals(classSymbol, "sorcerer", StringComparison.OrdinalIgnoreCase))
                amount = checked(amount * 2);
        } else if (string.Equals(classSymbol, "warrior", StringComparison.OrdinalIgnoreCase)
            || string.Equals(classSymbol, "barbarian", StringComparison.OrdinalIgnoreCase)) {
            amount = checked(amount * 2);
        }
        if (string.Equals(classSymbol, "rogue", StringComparison.OrdinalIgnoreCase)
            || string.Equals(classSymbol, "monk", StringComparison.OrdinalIgnoreCase)
            || string.Equals(classSymbol, "bard", StringComparison.OrdinalIgnoreCase)) {
            amount = checked(amount + amount / 2);
        }
        return amount;
    }

    private DiabloIntentResult Identify(
        AuthoritativePlayerState player,
        DiabloIdentifyItemIntent intent)
    {
        if (!Enum.IsDefined(intent.Source))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (IsClosedStashTarget(player, intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var isClassAbility = intent.Source == DiabloItemServiceSourceKind.ClassAbility;
        var isConsumableItem = intent.Source == DiabloItemServiceSourceKind.ConsumableItem;
        if (isClassAbility) {
            if (!player.HasAbility(
                    DiabloPlayerAbilityKind.Identify,
                    identifyAbilitySpellId)) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
        } else if (!isConsumableItem && !AllowsPaidIdentification(player)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        if (!TryGetItem(
                player,
                intent.Item,
                intent.LegacyInventoryIndex,
                out var item)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        var rejection = isClassAbility
            ? item.State.Deleted
                ? DiabloRuleFailure.InvalidTarget
                : (DiabloRuleFailure?)null
            : isConsumableItem
                ? ValidateConsumableIdentification(player, intent, item)
                : rules.ValidateIdentification(item, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);
        if (isConsumableItem
            && intent.SourceItem is { } sourceReference
            && SameLocation(sourceReference, intent.Item ?? new DiabloPlayerItemReference(
                DiabloPlayerItemLocation.Inventory,
                intent.LegacyInventoryIndex))) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        var hasGoldTopology = false;
        if (!isClassAbility
            && !isConsumableItem
            && !TryResolveGoldTopology(player, out hasGoldTopology)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        }

        ReplaceItem(
            player,
            intent.Item,
            intent.LegacyInventoryIndex,
            item with { State = item.State with { Identified = true } });
        if (isClassAbility)
            return DiabloIntentResult.Accepted;

        if (isConsumableItem) {
            RemoveItem(
                player,
                intent.SourceItem,
                uint.MaxValue);
            return DiabloIntentResult.Accepted;
        }

        if (!SpendGold(player, rules.GetIdentificationPrice(item), hasGoldTopology))
            throw new InvalidOperationException("Validated identification Gold could not be removed.");
        return DiabloIntentResult.Accepted;
    }

    private DiabloRuleFailure? ValidateConsumableIdentification(
        AuthoritativePlayerState player,
        DiabloIdentifyItemIntent intent,
        OwnedStoreItem target)
    {
        if (intent.SourceItem is not { } sourceReference
            || !DiabloPlayerItemAccess.TryGet(player, sourceReference, out var source)
            || source.State.Deleted
            || !IsConsumableUsable(source.State)
            || ResolveItemActionKind(source.State) != DiabloItemActionKind.Identify
            || sourceReference.Location is not (DiabloPlayerItemLocation.Inventory
                or DiabloPlayerItemLocation.Belt))
            return DiabloRuleFailure.NotAllowed;
        if (target.State.Deleted || target.State.Magical == 0)
            return DiabloRuleFailure.InvalidTarget;
        return target.State.Identified
            ? DiabloRuleFailure.NotAllowed
            : null;
    }

    private DiabloIntentResult RefillMana(AuthoritativePlayerState player)
    {
        if (!IsManaService(player))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var rejection = rules.ValidateManaRefill(player.Mana, player.ManaMaximum, player.Gold);
        if (rejection.HasValue)
            return DiabloIntentResult.Rejected(rejection.Value);

        if (!TryResolveGoldTopology(player, out var hasGoldTopology))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.Malformed);
        if (!SpendGold(
                player,
                rules.GetManaRefillPrice(player.Mana, player.ManaMaximum),
                hasGoldTopology)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InsufficientResources);
        }
        player.Mana = player.ManaMaximum;
        return DiabloIntentResult.Accepted;
    }

    /** Allows paid Identify only through Cain or legacy generic fixtures. */
    private bool AllowsPaidIdentification(AuthoritativePlayerState player)
    {
        if (player.ActiveStoreId is not uint storeId
            || storeId == adriaStoreId
            || player.LevelId != townLevelId)
            return false;
        if (storeId == storytellerStoreId)
            return true;
        return catalog.TryGetRole(storeId, out var role)
            && role == AuthoritativeStoreRole.Generic;
    }

    private static bool TryGetInventoryItem(
        AuthoritativePlayerState player,
        uint inventoryIndex,
        out OwnedStoreItem item)
    {
        return DiabloPlayerItemAccess.TryGet(
            player,
            new DiabloPlayerItemReference(
                DiabloPlayerItemLocation.Inventory,
                inventoryIndex),
            out item);
    }

    private static bool TryGetItem(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference,
        uint inventoryIndex,
        out OwnedStoreItem item)
    {
        if (reference is null)
            return TryGetInventoryItem(player, inventoryIndex, out item);
        return DiabloPlayerItemAccess.TryGet(player, reference.Value, out item);
    }

    private static void ReplaceItem(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference,
        uint inventoryIndex,
        OwnedStoreItem item)
    {
        DiabloPlayerItemAccess.Replace(
            player,
            reference ?? new DiabloPlayerItemReference(
                DiabloPlayerItemLocation.Inventory,
                inventoryIndex),
            item);
    }

    private static void RemoveItem(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference,
        uint inventoryIndex)
    {
        DiabloPlayerItemAccess.Remove(
            player,
            reference ?? new DiabloPlayerItemReference(
                DiabloPlayerItemLocation.Inventory,
                inventoryIndex));
    }

    private static uint GetReferencePrice(AuthoritativeItemState state)
    {
        var value = state.Identified && state.IdentifiedValue > 0
            ? state.IdentifiedValue
            : state.Value;
        return (uint)Math.Max(1, value);
    }

    private bool TryResolveGoldTopology(
        AuthoritativePlayerState player,
        out bool hasGoldTopology)
    {
        hasGoldTopology = DiabloGoldInventory.TryGetTopologyTotal(
            player,
            combatRules,
            allowTruncatedWalletRemainder: true,
            out _,
            items);
        return hasGoldTopology || !player.Inventory.Any(
            item => DiabloGoldInventory.HasGoldIdentity(item.State, combatRules, items));
    }

    private bool SpendGold(
        AuthoritativePlayerState player,
        uint value,
        bool hasGoldTopology)
    {
        if (hasGoldTopology)
            return DiabloGoldInventory.TrySpend(
                player,
                value,
                combatRules,
                allowTruncatedWalletRemainder: true,
                items);
        if (value > player.Gold)
            return false;
        player.Gold -= value;
        return true;
    }

    private uint AllocateGoldStackSeed()
    {
        return unchecked((uint)random.AdvanceRndSeed());
    }

    private uint AllocateNonzeroGoldStackSeed()
    {
        uint seed;
        do {
            seed = AllocateGoldStackSeed();
        } while (seed == 0);
        return seed;
    }

    private static ItemTopologySnapshot CaptureItemTopology(
        AuthoritativePlayerState player)
    {
        return new ItemTopologySnapshot(
            player.Inventory.ToArray(),
            player.InventoryGrid.ToArray(),
            player.Belt.ToArray(),
            player.Equipment.ToArray());
    }

    private static void RestoreItemTopology(
        AuthoritativePlayerState player,
        ItemTopologySnapshot topology)
    {
        player.Inventory.Clear();
        player.Inventory.AddRange(topology.Inventory);
        for (var index = 0; index < player.InventoryGrid.Count; index++)
            player.InventoryGrid[index] = topology.InventoryGrid[index];
        player.Belt.Clear();
        player.Belt.AddRange(topology.Belt);
        player.Equipment.Clear();
        player.Equipment.AddRange(topology.Equipment);
    }

    private readonly record struct TransferItem(
        uint ItemSeed,
        AuthoritativeItemState State,
        uint StoreId,
        uint StoreSlot,
        uint Price,
        ulong PurchasedAtTick);

    private sealed record ItemTopologySnapshot(
        OwnedStoreItem[] Inventory,
        int[] InventoryGrid,
        BeltStoreItem[] Belt,
        EquippedStoreItem[] Equipment);
}
