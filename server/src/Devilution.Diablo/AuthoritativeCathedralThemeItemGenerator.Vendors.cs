namespace Devilution.Diablo;

/** Wirt's new offer and its boyItemLevel. */
public sealed record NativeBoyStockResult(
    AuthoritativeCathedralInitialItemState Item,
    int ItemLevel,
    uint FinalRandomState);

/** Griswold's premium items in their native slots and premiumItemLevel. */
public sealed record NativePremiumStockResult<T>(
    IReadOnlyList<T> Items,
    int ItemLevel,
    uint FinalRandomState);

public static partial class AuthoritativeCathedralThemeItemGenerator
{
    /** Native items.hpp MaxBoyValue (original Diablo). */
    public const int MaxBoyValue = 90000;
    /** Native items.hpp MaxVendorValue (original Diablo). */
    public const int MaxVendorValue = 140000;
    /** Native stores.hpp NumSmithItems: Griswold's premium slots. */
    public const int NumSmithPremiumItems = 6;
    /** Native items.hpp CF_SMITHPREMIUM and CF_BOY. */
    public const ushort CreateFlagSmithPremium = 1 << 11, CreateFlagBoy = 1 << 12;

    /** Native items.cpp itemLevelAdd: the quality level delta of each premium slot. */
    internal static readonly int[] ItemLevelAdd = [-1, -1, 0, 0, 1, 2];

    /** Native items.cpp PremiumItemOk (original Diablo, so staves are never premium). */
    internal static bool PremiumItemOk(AuthoritativeCathedralNativeItemDefinition item, DiabloGameMode mode)
        => item.ItemType is not (ItemTypeMisc or ItemTypeGold or ItemTypeStaff)
            && (mode != DiabloGameMode.Multiplayer || item.ItemType is not (ItemTypeRing or ItemTypeAmulet));

    /** Native items.cpp RndVendorItem with PremiumItemOk: equal weights over the native table order. */
    private static int RndPremiumItem(AuthoritativeLegacyRandom random, AuthoritativeCathedralThemeItemCatalog catalog,
        DiabloGameMode mode, int minimumLevel, int maximumLevel)
    {
        var candidates = catalog.Items.Where(item => item.Available && item.DropRate != 0
            && item.MinimumMonsterLevel >= minimumLevel && item.MinimumMonsterLevel <= maximumLevel
            && PremiumItemOk(item, mode)).ToArray();
        if (candidates.Length == 0)
            throw new InvalidDataException("Native vendor stock has no eligible item rows.");
        return candidates[random.RandomIntLessThan(candidates.Length)].NativeItemIndex;
    }

    /**
     * Native items.cpp SpawnBoy (original Diablo): Wirt's single offer. Null when native returns early because
     * the current offer is still there and boyItemLevel is at least half the character level.
     */
    public static NativeBoyStockResult? SpawnBoy(uint seed, int level, bool hasItem, int currentLevel,
        AuthoritativeCathedralThemeItemCatalog catalog, DiabloGameMode gameMode,
        AuthoritativeCathedralThemeItemPlayerContext? player = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (level is < 1 or > 50 || !Enum.IsDefined(gameMode))
            throw new ArgumentOutOfRangeException(nameof(level));
        if (currentLevel >= level / 2 && hasItem)
            return null;
        var random = new AuthoritativeLegacyRandom(seed);
        var policy = new AuthoritativeCathedralThemeItemPolicy(1, gameMode);
        AuthoritativeCathedralInitialItemState item;
        var attempts = 0;
        do {
            // Native loops until the value fits; reject malformed metadata instead of hanging forever.
            if (++attempts > 10000)
                throw new InvalidDataException("Native Wirt stock could not generate an affordable offer.");
            var itemSeed = unchecked((uint)random.AdvanceRndSeed());
            random.Restore(itemSeed);
            var itemIndex = RndPremiumItem(random, catalog, gameMode, 0, level);
            item = GetItemAttrs(new() { Seed = itemSeed }, itemIndex, level, random, catalog, policy);
            item = GetItemBonus(item, level, 2 * level, true, random, catalog, player,
                gameMode == DiabloGameMode.Multiplayer);
        } while (item.IdentifiedValue > MaxBoyValue);
        item = item with { CreateInfo = checked((ushort)(level | CreateFlagBoy)), Identified = true };
        return new(item, level / 2, random.State);
    }

    /** Native items.cpp SpawnOnePremium (original Diablo). StatFlag is set by the store from the buyer's stats. */
    private static AuthoritativeCathedralInitialItemState SpawnOnePremium(AuthoritativeLegacyRandom random, int level,
        AuthoritativeCathedralThemeItemCatalog catalog, DiabloGameMode gameMode,
        AuthoritativeCathedralThemeItemPlayerContext? player)
    {
        level = Math.Clamp(level, 1, 30);
        var policy = new AuthoritativeCathedralThemeItemPolicy(1, gameMode);
        AuthoritativeCathedralInitialItemState item;
        var attempts = 0;
        do {
            if (++attempts > 10000)
                throw new InvalidDataException("Native premium stock could not generate an affordable offer.");
            var itemSeed = unchecked((uint)random.AdvanceRndSeed());
            random.Restore(itemSeed);
            var itemIndex = RndPremiumItem(random, catalog, gameMode, level / 4, level);
            item = GetItemAttrs(new() { Seed = itemSeed }, itemIndex, level, random, catalog, policy);
            item = GetItemBonus(item, level / 2, level, true, random, catalog, player,
                gameMode == DiabloGameMode.Multiplayer);
        } while (item.IdentifiedValue > MaxVendorValue);
        return item with { CreateInfo = checked((ushort)(level | CreateFlagSmithPremium)), Identified = true };
    }

    /**
     * Native items.cpp SpawnPremium (original Diablo): fills the six slots at premiumItemLevel, then for each
     * character level gained shifts slots 2-4 down to 0-2, moves 5 to 4 and spawns new items in 3 and 5.
     */
    public static NativePremiumStockResult<T> SpawnPremium<T>(uint seed, int characterLevel,
        IReadOnlyList<T> current, int currentLevel, Func<AuthoritativeCathedralInitialItemState, T> project,
        AuthoritativeCathedralThemeItemCatalog catalog, DiabloGameMode gameMode,
        AuthoritativeCathedralThemeItemPlayerContext? player = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(project);
        if (characterLevel is < 1 or > 50 || currentLevel < 1 || current.Count > NumSmithPremiumItems
            || !Enum.IsDefined(gameMode))
            throw new ArgumentOutOfRangeException(nameof(characterLevel));
        var random = new AuthoritativeLegacyRandom(seed);
        var items = current.ToList();
        var level = currentLevel;
        while (items.Count < NumSmithPremiumItems)
            items.Add(project(SpawnOnePremium(random, level + ItemLevelAdd[items.Count], catalog, gameMode, player)));
        while (level < characterLevel) {
            level++;
            // std::move(ptr + 2, ptr + 5, ptr), then premiumItems[4] = premiumItems[5].
            items[0] = items[2];
            items[1] = items[3];
            items[2] = items[4];
            items[4] = items[5];
            items[3] = project(SpawnOnePremium(random, level + ItemLevelAdd[3], catalog, gameMode, player));
            items[5] = project(SpawnOnePremium(random, level + ItemLevelAdd[5], catalog, gameMode, player));
        }
        return new(items, level, random.State);
    }

    /** Native items.cpp ReplacePremium: a sold slot is respawned at the buyer's character level. */
    public static (AuthoritativeCathedralInitialItemState Item, uint FinalRandomState) ReplacePremium(uint seed,
        int slot, int characterLevel, AuthoritativeCathedralThemeItemCatalog catalog, DiabloGameMode gameMode,
        AuthoritativeCathedralThemeItemPlayerContext? player = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (slot is < 0 or >= NumSmithPremiumItems)
            throw new ArgumentOutOfRangeException(nameof(slot));
        var random = new AuthoritativeLegacyRandom(seed);
        var item = SpawnOnePremium(random, ItemLevelAdd[slot] + characterLevel, catalog, gameMode, player);
        return (item, random.State);
    }
}
