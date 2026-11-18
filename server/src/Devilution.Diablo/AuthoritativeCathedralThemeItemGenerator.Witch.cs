namespace Devilution.Diablo;

public sealed record NativeWitchStockResult(
    IReadOnlyList<AuthoritativeCathedralInitialItemState> Items,
    uint FinalRandomState);

public static partial class AuthoritativeCathedralThemeItemGenerator
{
    /** Native items.cpp SpawnWitch (original Diablo; Hellfire's pinned books are separate). */
    public static NativeWitchStockResult SpawnWitch(uint seed, int level,
        AuthoritativeCathedralThemeItemCatalog catalog, DiabloGameMode gameMode,
        AuthoritativeCathedralThemeItemPlayerContext? player = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (level is < 6 or > 16 || !Enum.IsDefined(gameMode))
            throw new ArgumentOutOfRangeException(nameof(level));
        var random = new AuthoritativeLegacyRandom(seed);
        var count = random.RandomIntBetween(10, 17);
        var stock = new List<AuthoritativeCathedralInitialItemState>(count);
        var policy = new AuthoritativeCathedralThemeItemPolicy(1, gameMode);
        var candidates = catalog.Items.Where(item => item.Available && item.DropRate != 0
            && item.MinimumMonsterLevel <= level && WitchItemOk(item, gameMode)).ToArray();
        if (candidates.Length == 0)
            throw new InvalidDataException("Native Witch stock has no eligible item rows.");
        int[] pinned = [25, 30, 27]; // IDI_MANA, IDI_FULLMANA, IDI_PORTAL.
        for (var i = 0; i < count; i++) {
            AuthoritativeCathedralInitialItemState item;
            if (i < pinned.Length) {
                item = new() { Seed = unchecked((uint)random.AdvanceRndSeed()) };
                item = GetItemAttrs(item, pinned[i], 1, random, catalog, policy) with {
                    CreateInfo = checked((ushort)level), StatFlag = true,
                };
            } else {
                // Native retries an over-priced item; reject malformed metadata instead of hanging forever.
                var attempts = 0;
                do {
                    if (++attempts > 10000)
                        throw new InvalidDataException("Native Witch stock could not generate an affordable offer.");
                    var itemSeed = unchecked((uint)random.AdvanceRndSeed());
                    random.Restore(itemSeed);
                    var selected = candidates[random.RandomIntLessThan(candidates.Length)];
                    item = GetItemAttrs(new() { Seed = itemSeed }, selected.NativeItemIndex,
                        level, random, catalog, policy);
                    var maxLevel = random.GenerateRnd(100) <= 5 ? 2 * level : -1;
                    if (maxLevel == -1 && item.MiscId == 23) maxLevel = 2 * level;
                    if (maxLevel != -1)
                        item = GetItemBonus(item, maxLevel / 2, maxLevel, true, random, catalog,
                            player, gameMode == DiabloGameMode.Multiplayer);
                } while (item.IdentifiedValue > 140000);
                item = item with { CreateInfo = checked((ushort)(level | 0x2000)), Identified = true };
            }
            stock.Add(item);
        }
        // Native SortVendor compares IDidx only; ties have no specified ordering.
        return new(stock.Take(3).Concat(stock.Skip(3).OrderBy(item => item.ItemIndex)).ToArray(), random.State);
    }

    /** Native items.cpp WitchItemOk and RndVendorItem (equal weights, native table order). */
    internal static bool WitchItemOk(AuthoritativeCathedralNativeItemDefinition item, DiabloGameMode mode)
        => item.ItemType is ItemTypeMisc or ItemTypeStaff
            && item.MiscId is not (MiscMana or 7 or MiscHeal or 2)
            && item.SpellId != 7
            && !(item.MiscId > 29 && item.MiscId < 41)
            && (mode == DiabloGameMode.Multiplayer || item.SpellId is not (32 or 34));

    /** Native stores.cpp SetupTownStores: visited depth in SP, character level in MP. */
    public static int WitchStoreLevel(int characterLevel, IEnumerable<uint> visitedLevels, DiabloGameMode mode)
        => Math.Clamp((mode == DiabloGameMode.Multiplayer ? characterLevel / 2
            : (int)visitedLevels.Where(id => id <= 16).DefaultIfEmpty(0U).Max()) + 2, 6, 16);
}
