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

    [Theory]
    [InlineData(false, false, 44, 0, 13)]
    [InlineData(false, true, 91, 0, 9)]
    [InlineData(true, false, 0, 91, 9)]
    [InlineData(true, true, 0, 91, 9)]
    public void NormalizedDropAffixesApplyThePrefixBeforeSelectingTheSuffix(
        bool recorded, bool onlyGood, int vitality, int dexterity, int durability)
    {
        var rules = AuthoritativeItemGenerationRules.Default with {
            MagicChanceBase = 100, PrefixPercent = 100, SuffixPercent = 100, OnlyGoodChance = 0,
        };
        var affixes = new AuthoritativeItemAffixCatalog(
            [new("Stout", "STR", 2, 2, 0, new HashSet<string>(), 1, true)],
            [
                new("of Life", "VIT", 1, 100, 0, new HashSet<string>(), 1, true),
                new("of Agility", "DEX", 1, 100, 0, new HashSet<string>(), 1, false),
            ],
            rules, usesLegacyRandom: true);
        var catalog = new AuthoritativeItemCatalog([BaseItem()], affixes).WithRecordedSeededRolls(recorded);

        // After the base item and quality rolls, native rolls the prefix's fixed
        // power before the suffix chooser. onlyGood skips a draw and excludes the non-useful suffix.
        var drop = catalog.GenerateDrop(1, 9, 5, onlyGood);

        Assert.Equal(2, drop.PlusStrength);
        Assert.Equal(vitality, drop.PlusVitality);
        Assert.Equal(dexterity, drop.PlusDexterity);
        Assert.Equal(durability, drop.Durability);
    }

    private static AuthoritativeItemDefinition BaseItem()
        => new(1, 7, 50, 50, 0, 0, 1, 20, 20, 2, 2, false) {
            Name = "Test Helm", MinArmorClass = 1, MaxArmorClass = 10,
        };
}
