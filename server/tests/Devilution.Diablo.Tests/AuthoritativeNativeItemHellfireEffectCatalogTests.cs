using Devilution.Data;
using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeNativeItemHellfireEffectCatalogTests
{
    internal static void LoadsHellfireEffectFlagsAndAliases()
    {
        var catalog = AuthoritativeNativeItemHellfireEffectCatalog.LoadTsv(
            "native_item_hellfire_effects.tsv",
            "symbol\tnative_flag\n"
                + "Doppelganger\t16\n"
                + "ACAgainstDemons\t32\n"
                + "ACDEMON\t32\n");

        Assert.Equal(3, catalog.Definitions.Count);
        Assert.Equal(16, catalog.GetRequiredFlag(" doppelganger "));
        Assert.Equal(32, catalog.GetRequiredFlag("ACDEMON"));
        Assert.False(catalog.TryGetFlag("MissingEffect", out _));
    }

    [Fact]
    public void RejectsDuplicateSymbolsAndOutOfRangeFlags()
    {
        Assert.Throws<InvalidDataException>(() =>
            new AuthoritativeNativeItemHellfireEffectCatalog([
                new("Doppelganger", 16),
                new("doppelganger", 32),
            ]));
        Assert.Throws<InvalidDataException>(() =>
            new AuthoritativeNativeItemHellfireEffectCatalog([
                new("TooLarge", 128),
            ]));
    }

    internal static void NormalizedItemLoadingUsesExternalHellfireEffectNamespaceWhenProvided()
    {
        var catalog = new AuthoritativeNativeItemHellfireEffectCatalog([
            new("CustomEffect", 8),
        ]);
        var items = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            "item_id\titem_type\tvalue\tidentified_value\thellfire_effects\n"
                + "7\t1\t1\t1\tCustomEffect\n",
            nativeItemHellfireEffectCatalog: catalog);

        Assert.Equal(8, items.GetRequired(7).HellfireDamageArmorFlags);
    }

    internal static void UniqueItemHellfirePowersUseTheExternalEffectNamespaceWhenProvided()
    {
        var effects = new AuthoritativeNativeItemHellfireEffectCatalog([
            new("ACDEMON", 2),
            new("ACUNDEAD", 4),
        ]);
        var uniques = new AuthoritativeUniqueItemCatalog(
            [
                new AuthoritativeUniqueItemDefinition(
                    1001,
                    "Ward",
                    7,
                    1,
                    1,
                    [
                        new AuthoritativeUniqueItemPower("ACDEMON", 0, 0),
                        new AuthoritativeUniqueItemPower("ACUNDEAD", 0, 0),
                    ]),
            ],
            nativeItemHellfireEffectCatalog: effects);
        var items = new AuthoritativeItemCatalog(
            [new AuthoritativeItemDefinition(7, 1, 1, 1, 0, 0, 0, 1, 1, 1, 1, true)],
            uniqueItems: uniques);

        var state = uniques.Generate(items, 1001, 42, 1);

        Assert.Equal(6, state.HellfireDamageArmorFlags);
    }

    internal static void UniqueHellfireModifierPowersUseTheExternalEffectNamespaceWhenProvided()
    {
        var effects = new AuthoritativeNativeItemHellfireEffectCatalog([
            new("DEVASTATION", 2),
            new("DECAY", 4),
            new("PERIL", 8),
            new("JESTERS", 16),
            new("DOPPELGANGER", 32),
        ]);
        var uniques = new AuthoritativeUniqueItemCatalog(
            [
                new AuthoritativeUniqueItemDefinition(
                    1001,
                    "Ward",
                    7,
                    1,
                    1,
                    [
                        new AuthoritativeUniqueItemPower("DEVASTATION", 0, 0),
                        new AuthoritativeUniqueItemPower("DECAY", 3, 3),
                        new AuthoritativeUniqueItemPower("PERIL", 0, 0),
                        new AuthoritativeUniqueItemPower("JESTERS", 0, 0),
                        new AuthoritativeUniqueItemPower("DOPPELGANGER", 0, 0),
                    ]),
            ],
            nativeItemHellfireEffectCatalog: effects);
        var items = new AuthoritativeItemCatalog(
            [new AuthoritativeItemDefinition(7, 1, 1, 1, 0, 0, 0, 1, 1, 1, 1, true)],
            uniqueItems: uniques);

        var state = uniques.Generate(items, 1001, 42, 1);

        Assert.Equal(62, state.HellfireDamageArmorFlags);
        Assert.Equal(3, state.PlusDamage);
    }
}
