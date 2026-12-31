using Devilution.Engine;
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

    /** items.cpp RollAffixChance: FlipCoin(4) for a prefix, !FlipCoin(3) for a suffix and for onlygood. */
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShippedAffixChancesRollTheNativeDiceAndOlderLogsKeepPercentRolls(bool percent)
    {
        var affixes = new AuthoritativeItemAffixCatalog(
            [new("Stout", "STR", 2, 2, 0, new HashSet<string>(), 1, true), new("Weak", "MAG", 2, 2, 0, new HashSet<string>(), 1, false)],
            [new("of Life", "VIT", 3, 3, 0, new HashSet<string>(), 1, true)],
            AuthoritativeItemGenerationRules.Default with { PrefixPercent = 25, SuffixPercent = 66, OnlyGoodChance = 66 });
        var catalog = new AuthoritativeItemCatalog([BaseItem()], affixes)
            .WithItemRolls(DiabloGameVariant.Diablo, percent ? 12U : 13U);
        var differs = 0;
        for (uint seed = 1; seed <= 200; seed++) {
            (bool Prefix, bool Suffix, bool Good) Roll(bool percentRolls)
            {
                var random = new DeterministicLegacyRandom(seed);
                random.Discard(1); // GetItemAttrs armor.
                var prefix = percentRolls ? random.GenerateRnd(100) < 25 : random.GenerateRnd(4) == 0;
                var suffix = percentRolls ? random.GenerateRnd(100) < 66 : random.GenerateRnd(3) != 0;
                if (!prefix && !suffix) prefix = !(suffix = random.GenerateRnd(2) != 0);
                return (prefix, suffix, percentRolls ? random.GenerateRnd(100) < 66 : random.GenerateRnd(3) != 0);
            }
            var expected = Roll(percent);
            if (expected != Roll(!percent)) differs++;
            var item = catalog.Generate(1, seed, 5);
            Assert.Equal(expected.Prefix, item.PlusStrength + item.PlusMagic != 0);
            Assert.Equal(expected.Suffix, item.PlusVitality != 0);
            if (expected is { Prefix: true, Good: true }) Assert.Equal(0, item.PlusMagic);
        }
        Assert.NotEqual(0, differs);
    }

    /**
     * The shipped affix tables are legacy random. Monster drops then roll the native dice from log version 13 and percent
     * rolls before it. onlyGood (a unique monster) skips its own roll. A fixed-power prefix is rolled before the suffix.
     */
    [Theory]
    [InlineData(12u, false)]
    [InlineData(12u, true)]
    [InlineData(13u, false)]
    [InlineData(13u, true)]
    public void ShippedAffixChancesOfADropFollowTheLogVersion(uint version, bool onlyGood)
    {
        var percent = version < 13;
        var catalog = LegacyCatalog(version);
        var differs = 0;
        for (uint seed = 1; seed <= 300; seed++) {
            DeterministicLegacyRandom AfterMagicRoll()
            {
                var random = new DeterministicLegacyRandom(seed);
                random.Discard(2); // GetItemAttrs armor and the always successful magic roll.
                return random;
            }
            var expected = RollAffixes(AfterMagicRoll(), percent, onlyGood);
            if (expected != RollAffixes(AfterMagicRoll(), !percent, onlyGood)) differs++;
            RequireAffixes(expected, catalog.GenerateDrop(1, seed, 5, onlyGood, uniqueChancePercent: 0));
        }
        Assert.NotEqual(0, differs);
    }

    /** Store rows and quest or object rewards with an item level: native from version 13, the recorded order before it. */
    [Fact]
    public void ShippedAffixesOfAnItemLevelRowAreNativeFromVersionThirteen()
    {
        AuthoritativeItemCatalog live = LegacyCatalog(13), older = LegacyCatalog(12);
        var affixes = LegacyAffixes();
        var differs = 0;
        for (uint seed = 1; seed <= 300; seed++) {
            var random = new DeterministicLegacyRandom(seed);
            random.Discard(1);
            var item = live.Generate(1, seed, 5);
            RequireAffixes(RollAffixes(random, percent: false, onlyGood: false), item);

            var recorded = new DeterministicLegacyRandom(seed);
            var legacy = affixes.Apply(BaseItem().Generate(seed, recorded), recorded, 5, BaseItem().GenerationTags);
            Assert.Equal(legacy, older.Generate(1, seed, 5));
            if (legacy != item) differs++;
        }
        Assert.NotEqual(0, differs);
        Assert.Same(live, live.WithItemRolls(DiabloGameVariant.Diablo, null));
        Assert.Equal(older.Generate(1, 7, 5), live.WithItemRolls(DiabloGameVariant.Hellfire, 13).Generate(1, 7, 5));
    }

    private static AuthoritativeItemAffixCatalog LegacyAffixes() => new(
        [new("Stout", "STR", 2, 2, 0, new HashSet<string>(), 1, true), new("Weak", "MAG", 2, 2, 0, new HashSet<string>(), 1, false)],
        [new("of Life", "VIT", 3, 3, 0, new HashSet<string>(), 1, true), new("of Agility", "DEX", 3, 3, 0, new HashSet<string>(), 1, true)],
        AuthoritativeItemGenerationRules.Default with {
            MagicChanceBase = 100, PrefixPercent = 25, SuffixPercent = 66, OnlyGoodChance = 66,
        }, usesLegacyRandom: true);

    private static AuthoritativeItemCatalog LegacyCatalog(uint version)
        => new AuthoritativeItemCatalog([BaseItem()], LegacyAffixes()).WithItemRolls(DiabloGameVariant.Diablo, version);

    /** items.cpp GetItemPowerPrefixAndSuffix over LegacyAffixes: which of Stout, Weak, Life and Agility are applied. */
    private static (bool Stout, bool Weak, bool Life, bool Agility) RollAffixes(DeterministicLegacyRandom random, bool percent, bool onlyGood)
    {
        var prefix = percent ? random.GenerateRnd(100) < 25 : random.GenerateRnd(4) == 0;
        var suffix = percent ? random.GenerateRnd(100) < 66 : random.GenerateRnd(3) != 0;
        if (!prefix && !suffix) prefix = !(suffix = random.GenerateRnd(2) != 0);
        if (!onlyGood) onlyGood = percent ? random.GenerateRnd(100) < 66 : random.GenerateRnd(3) != 0;
        var (stout, weak, life) = (false, false, false);
        if (prefix) {
            stout = random.GenerateRnd(onlyGood ? 1 : 2) == 0;
            weak = !stout;
            _ = random.GenerateRnd(1); // The prefix's power, before the suffix is chosen.
        }
        if (suffix) life = random.GenerateRnd(2) == 0;
        return (stout, weak, life, suffix && !life);
    }

    private static void RequireAffixes((bool Stout, bool Weak, bool Life, bool Agility) expected, AuthoritativeItemState item)
        => Assert.Equal(expected, (item.PlusStrength != 0, item.PlusMagic != 0, item.PlusVitality != 0, item.PlusDexterity != 0));

    [Fact]
    public void OtherConfiguredChancesStayPercentages()
    {
        var affixes = new AuthoritativeItemAffixCatalog(
            [new("Stout", "STR", 2, 2, 0, new HashSet<string>(), 1, true)],
            [new("of Life", "VIT", 3, 3, 0, new HashSet<string>(), 1, true)],
            AuthoritativeItemGenerationRules.Default with { PrefixPercent = 40, SuffixPercent = 10, OnlyGoodChance = 0 });
        var catalog = new AuthoritativeItemCatalog([BaseItem()], affixes);
        for (uint seed = 1; seed <= 50; seed++)
            Assert.Equal(catalog.WithItemRolls(DiabloGameVariant.Diablo, 12).Generate(1, seed, 5), catalog.Generate(1, seed, 5));
    }

    private static AuthoritativeItemDefinition BaseItem()
        => new(1, 7, 50, 50, 0, 0, 1, 20, 20, 2, 2, false) {
            Name = "Test Helm", MinArmorClass = 1, MaxArmorClass = 10,
        };
}
