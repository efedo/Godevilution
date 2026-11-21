using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class SeededItemRollTests
{
    [Theory]
    [InlineData(false, 78)]
    [InlineData(true, 38)]
    public void PrefixPowerRollPrecedesSuffixSelectionOnTheItemStream(bool recorded, int vitality)
    {
        var affixes = new AuthoritativeItemAffixCatalog(
            [new("Stout", "STR", 2, 2, 0, new HashSet<string>(), 1, true)],
            [
                new("of Life", "VIT", 1, 100, 0, new HashSet<string>(), 1, true),
                new("of Agility", "DEX", 1, 100, 0, new HashSet<string>(), 1, true),
            ],
            AuthoritativeItemGenerationRules.Default with { PrefixPercent = 100, SuffixPercent = 100, OnlyGoodChance = 0 });
        var catalog = new AuthoritativeItemCatalog([BaseItem()], affixes);
        var item = catalog.WithRecordedSeededRolls(recorded).Generate(1, 42, 5);

        // GetItemAttrs consumes the first roll. The fixed prefix then consumes
        // a draw before the suffix chooser, whose next power roll is 6777 % 100.
        Assert.Equal(5, item.ArmorClass);
        Assert.Equal(2, item.PlusStrength);
        Assert.Equal(vitality, item.PlusVitality);
        Assert.Equal(0, item.PlusDexterity);
    }

    [Theory]
    [InlineData(false, 26)]
    [InlineData(true, 68)]
    public void UniquePowersShareTheBaseItemsStreamAndKeepTheirListedOrder(bool recorded, int vitality)
    {
        var uniques = new AuthoritativeUniqueItemCatalog([
            new(1, "Test Crown", 1, 0, 100, [new("STR", 2, 2), new("VIT", 1, 100)]),
        ]);
        var catalog = new AuthoritativeItemCatalog([BaseItem()], uniqueItems: uniques);
        var item = catalog.WithRecordedSeededRolls(recorded).GenerateUnique(1, 42, 5);

        // GetItemAttrs rolls armor, then the fixed first power consumes a
        // draw and SaveItemPower rolls 29925 % 100 for the second power.
        Assert.Equal(5, item.ArmorClass);
        Assert.Equal(2, item.PlusStrength);
        Assert.Equal(vitality, item.PlusVitality);
        Assert.Equal(26, catalog.GenerateUnique(1, 42, 5).PlusVitality);
    }

    private static AuthoritativeItemDefinition BaseItem()
        => new(1, 7, 50, 50, 0, 0, 1, 20, 20, 2, 2, false) {
            Name = "Test Helm", MinArmorClass = 1, MaxArmorClass = 10,
        };
}
