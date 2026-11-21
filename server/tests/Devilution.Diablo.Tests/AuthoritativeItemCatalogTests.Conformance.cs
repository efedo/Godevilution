using Devilution.Data;
using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class AuthoritativeItemCatalogTests
{
    internal static void ShippedItemsUseTheProductionSchema()
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base",
            "items.tsv");
        var table = TsvTable.Parse("items.tsv", File.ReadAllText(path));

        AuthoritativeItemCatalog.ValidateExternalizedProduction(table);
    }

    internal static void ShippedItemGenerationUsesTheProductionSchema()
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base",
            "item_generation.tsv");
        var table = TsvTable.Parse("item_generation.tsv", File.ReadAllText(path));

        AuthoritativeItemGenerationRules.ValidateExternalizedProduction(table);
    }

    internal static void ResolvesNormalizedItemIdsThroughStableContentIds()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);
        var catalog = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_symbol\titem_type\tvalue\tidentified_value\n"
                + "7\tshort_sword\t1\t75\t100\n",
            stableIds: stableIds);

        Assert.Equal(7U, catalog.GetRequired(7).ItemId);
        Assert.Equal("short_sword", catalog.GetRequired(7).StableSymbol);
    }

    internal static void RejectsNormalizedItemIdNumericMismatch()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);

        Assert.Throws<InvalidDataException>(() => AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_symbol\titem_type\tvalue\tidentified_value\n"
                + "8\tshort_sword\t1\t75\t100\n",
            stableIds: stableIds));
    }

    internal static void RejectsDuplicateItemDefinitions()
    {
        Assert.Throws<InvalidDataException>(() => new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 1, 1, 0, 0, 0, 0, 0, 1, 1, true),
            new AuthoritativeItemDefinition(7, 1, 1, 1, 0, 0, 0, 0, 0, 1, 1, true),
        ]));
    }

    internal static void ResolvesNormalizedItemSpellIdsThroughStableContentIds()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("spell", "charged_bolt", 30),
        ]);
        var catalog = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_type\tvalue\tidentified_value\tspell_id\tspell_symbol\n"
                + "7\t1\t75\t100\t30\tcharged_bolt\n",
            stableIds: stableIds);

        Assert.Equal(30, catalog.GetRequired(7).SpellId);
    }

    internal static void RejectsNormalizedItemSpellIdNumericMismatch()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("spell", "charged_bolt", 30),
        ]);

        Assert.Throws<InvalidDataException>(() => AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_type\tvalue\tidentified_value\tspell_id\tspell_symbol\n"
                + "7\t1\t75\t100\t3\tcharged_bolt\n",
            stableIds: stableIds));
    }

    internal static void NormalizedItemSpellReferencesMustResolveInTheActiveCatalog()
    {
        var spells = new AuthoritativeSpellCatalog([
            new AuthoritativeSpellDefinition(7, 50, 0, 0, 0, 0),
        ]);
        var validItems = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                7,
                10,
                75,
                75,
                0,
                0,
                0,
                20,
                20,
                1,
                1,
                true)
            {
                SpellId = 7,
                SpellSourceKind = DiabloItemSpellSourceKind.ConsumableItem,
            },
        ]);

        validItems.ValidateSpellReferences(spells);

        var invalidItems = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                8,
                10,
                75,
                75,
                0,
                0,
                0,
                20,
                20,
                1,
                1,
                true)
            {
                SpellId = 8,
                SpellSourceKind = DiabloItemSpellSourceKind.ConsumableItem,
            },
        ]);

        var exception = Assert.Throws<InvalidDataException>(() =>
            invalidItems.ValidateSpellReferences(spells));
        Assert.Contains("Item 8 references unknown spell 8", exception.Message, StringComparison.Ordinal);
    }

    internal static void ResolvesNormalizedCursorSymbolsThroughTheExternalCatalog()
    {
        var cursors = AuthoritativeItemCursorCatalog.LoadTsv(
            "item_cursor_graphics.tsv",
            "symbol\tnative_cursor_graphic\nSHORT_SWORD\t64\n");
        var catalog = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_type\tvalue\tidentified_value\tcursor_graphic\n"
                + "7\t1\t75\t100\tSHORT_SWORD\n",
            cursorCatalog: cursors);

        Assert.Equal(64, catalog.Generate(7, 42).NativeCursorGraphic);
    }

    internal static void RejectsUnknownNormalizedCursorSymbols()
    {
        var cursors = AuthoritativeItemCursorCatalog.LoadTsv(
            "item_cursor_graphics.tsv",
            "symbol\tnative_cursor_graphic\nSHORT_SWORD\t64\n");

        Assert.Throws<InvalidDataException>(() => AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_type\tvalue\tidentified_value\tcursor_graphic\n"
                + "7\t1\t75\t100\tUNKNOWN\n",
            cursorCatalog: cursors));
    }

    internal static void ShippedItemAffixesUseTheProductionSchema()
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base",
            "item_affixes.tsv");
        var table = TsvTable.Parse("item_affixes.tsv", File.ReadAllText(path));

        AuthoritativeItemAffixCatalog.ValidateExternalizedProduction(table);
    }

    internal static void ShippedUniqueItemsUseTheProductionSchema()
    {
        var path = Path.Combine(
            FindRepositoryRoot(),
            "server",
            "content",
            "base",
            "unique_items.tsv");
        var table = TsvTable.Parse("unique_items.tsv", File.ReadAllText(path));

        AuthoritativeUniqueItemCatalog.ValidateExternalizedProduction(table);
    }

    internal static void UniqueItemsResolveStableUniqueSymbols()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("unique", "ember_blade", 1001),
            new StableContentId("item", "short_sword", 7),
        ]);
        var uniques = AuthoritativeUniqueItemCatalog.LoadTsv(
            "unique_items.tsv",
            "unique_id\tunique_symbol\tname\tbase_item_id\tbase_item_symbol\tmin_level\tvalue\tpower\tvalue1\tvalue2\n"
                + "1001\tember_blade\tEmber Blade\t7\tshort_sword\t1\t3650\tTOHIT\t10\t10\n",
            stableIds: stableIds);

        var definition = Assert.Single(uniques.Definitions);
        Assert.Equal(1001U, definition.UniqueId);
        Assert.Equal("ember_blade", definition.StableSymbol);
    }

    internal static void UniqueItemsRejectStableUniqueNumericMismatch()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("unique", "ember_blade", 1001),
        ]);

        Assert.Throws<InvalidDataException>(() => AuthoritativeUniqueItemCatalog.LoadTsv(
            "unique_items.tsv",
            "unique_id\tunique_symbol\tname\tbase_item_id\tmin_level\tvalue\tpower\tvalue1\tvalue2\n"
                + "1002\tember_blade\tEmber Blade\t7\t1\t3650\tTOHIT\t10\t10\n",
            stableIds: stableIds));
    }

    internal static void UniqueItemsResolveStableBaseItemSymbols()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);
        var uniques = AuthoritativeUniqueItemCatalog.LoadTsv(
            "unique_items.tsv",
            "unique_id\tname\tbase_item_id\tbase_item_symbol\tmin_level\tvalue\tpower\tvalue1\tvalue2\n"
                + "1001\tEmber Blade\t7\tshort_sword\t1\t3650\tTOHIT\t10\t10\n",
            stableIds: stableIds);

        Assert.Equal(7U, Assert.Single(uniques.Definitions).BaseItemId);
    }

    internal static void UniqueItemsRejectStableBaseItemNumericMismatch()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);

        Assert.Throws<InvalidDataException>(() => AuthoritativeUniqueItemCatalog.LoadTsv(
            "unique_items.tsv",
            "unique_id\tname\tbase_item_id\tbase_item_symbol\tmin_level\tvalue\tpower\tvalue1\tvalue2\n"
                + "1001\tEmber Blade\t8\tshort_sword\t1\t3650\tTOHIT\t10\t10\n",
            stableIds: stableIds));
    }

    internal static void UniqueItemBaseReferencesMustResolveInTheActiveCatalog()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 75, 4, 8, 0, 20, 20, 1, 1, true),
        ]);
        var validUniques = new AuthoritativeUniqueItemCatalog([
            new AuthoritativeUniqueItemDefinition(1001, "Ember Blade", 7, 1, 3650, []),
        ]);

        validUniques.ValidateBaseItems(items);

        var invalidUniques = new AuthoritativeUniqueItemCatalog([
            new AuthoritativeUniqueItemDefinition(1002, "Missing Base", 8, 1, 3650, []),
        ]);
        var exception = Assert.Throws<InvalidDataException>(() =>
            invalidUniques.ValidateBaseItems(items));
        Assert.Contains("Unique item 1002 references unknown base item 8", exception.Message, StringComparison.Ordinal);
    }

    internal static void StoreRowsMayReferenceExternalItemDefinitions()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 100, 0, 0, 0, 3, 9, 2, 1, true),
        ]);
        var catalog = StoreCatalog.LoadTsv(
            "stores.tsv",
            "store_id\tstore_slot\titem_seed\tprice\titem_id\n1\t0\t42\t75\t7\n",
            items);

        var item = Assert.Single(catalog.GetItems(1));
        Assert.Equal(7, item.State.ItemIndex);
        Assert.Equal(2, item.State.InventoryWidth);
    }

    internal static void StoreRowsResolveStableItemSymbols()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 100, 0, 0, 0, 3, 9, 1, 1, true),
        ]);
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);
        var catalog = StoreCatalog.LoadTsv(
            "stores.tsv",
            "store_id\tstore_slot\titem_seed\tprice\titem_id\titem_symbol\n"
                + "1\t0\t42\t75\t7\tshort_sword\n",
            items,
            stableIds: stableIds);

        Assert.Equal(7, Assert.Single(catalog.GetItems(1)).State.ItemIndex);
    }

    internal static void StoreRowsRejectStableItemSymbolNumericMismatch()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 100, 0, 0, 0, 3, 9, 1, 1, true),
        ]);
        var stableIds = new StableContentIdCatalog([
            new StableContentId("item", "short_sword", 7),
        ]);

        Assert.Throws<InvalidDataException>(() => StoreCatalog.LoadTsv(
            "stores.tsv",
            "store_id\tstore_slot\titem_seed\tprice\titem_id\titem_symbol\n"
                + "1\t0\t42\t75\t8\tshort_sword\n",
            items,
            stableIds: stableIds));
    }

    internal static void StoreRowsMayReferenceUniqueDefinitions()
    {
        var uniques = new AuthoritativeUniqueItemCatalog([
            new AuthoritativeUniqueItemDefinition(1001, "Ember Blade", 7, 1, 3650, []),
        ]);
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 75, 4, 8, 0, 20, 20, 1, 1, true),
        ], uniqueItems: uniques);
        var stores = StoreCatalog.LoadTsv(
            "stores.tsv",
            "store_id\tstore_slot\titem_seed\tprice\tunique_item_id\titem_level\n1\t0\t42\t3650\t1001\t1\n",
            items,
            uniques);

        Assert.Equal(1001, Assert.Single(stores.GetItems(1)).State.UniqueId);
    }

    internal static void StoreRowsResolveStableUniqueItemSymbols()
    {
        var stableIds = new StableContentIdCatalog([
            new StableContentId("unique", "ember_blade", 1001),
        ]);
        var uniques = new AuthoritativeUniqueItemCatalog([
            new AuthoritativeUniqueItemDefinition(1001, "Ember Blade", 7, 1, 3650, []),
        ]);
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 1, 75, 75, 4, 8, 0, 20, 20, 1, 1, true),
        ], uniqueItems: uniques);
        var stores = StoreCatalog.LoadTsv(
            "stores.tsv",
            "store_id\tstore_slot\titem_seed\tprice\tunique_item_id\tunique_item_symbol\titem_level\n"
                + "1\t0\t42\t3650\t\tember_blade\t1\n",
            items,
            uniques,
            stableIds);

        Assert.Equal(1001, Assert.Single(stores.GetItems(1)).State.UniqueId);
    }
}
