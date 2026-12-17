using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** control_infobox.cpp, the item text of items.cpp, the level-up button, diablo_msg and the hover order. */
public sealed class NativeClassicPanelTests
{
    private static ItemStateSnapshot Weapon(int magical = 0, bool identified = true) => new() {
        ItemClass = 1, ItemType = 1, Magical = magical, Identified = identified, CreateInfo = 1, MinDamage = 2, MaxDamage = 6,
        Durability = 18, MaxDurability = 24, PrefixPower = -1, SuffixPower = -1, BaseName = "Short Sword",
        IdentifiedName = "Jagged Short Sword of the Fox", StatFlag = true, MinimumStrength = 18,
    };

    private static ItemStateSnapshot With(ItemStateSnapshot item, Action<ItemStateSnapshot> change)
    {
        change(item);
        return item;
    }

    [Theory]
    [InlineData(1, "1 gold piece")]
    [InlineData(999, "999 gold pieces")]
    [InlineData(1000, "1,000 gold pieces")]
    [InlineData(1234567, "1,234,567 gold pieces")]
    public void GoldUsesFormatIntegerAndNgettext(int value, string expected)
    {
        Assert.Equal(expected, NativeInfoBox.GoldPieces(value));
        var gold = new ItemStateSnapshot { ItemType = 11, Value = value };
        Assert.Equal(expected, NativeInfoBox.FloorItem(gold).Text);
        Assert.Equal(expected, NativeInfoBox.HeldItem(gold).Text);
        Assert.Equal(expected, NativeInfoBox.CarriedItem(gold).Text);
    }

    [Fact]
    public void ItemColoursFollowQualityAndTheStatFlag()
    {
        Assert.Equal(NativeUiFlags.ColorWhite, NativeInfoBox.TextColor(Weapon()));
        Assert.Equal(NativeUiFlags.ColorBlue, NativeInfoBox.TextColor(Weapon(1)));
        Assert.Equal(NativeUiFlags.ColorWhitegold, NativeInfoBox.TextColor(Weapon(2)));
        Assert.Equal(NativeUiFlags.ColorRed, NativeInfoBox.TextColorWithStatCheck(new ItemStateSnapshot { Magical = 1 }));
        // The floor name keeps the quality colour whether or not the item can be used.
        Assert.Equal(NativeUiFlags.ColorBlue, NativeInfoBox.FloorItem(new ItemStateSnapshot { Magical = 1, BaseName = "Ring" }).Color);
    }

    [Fact]
    public void NamesStayBaseUntilAMagicalItemIsIdentified()
    {
        Assert.Equal("Short Sword", NativeInfoBox.Name(Weapon(1, identified: false)));
        Assert.Equal("Jagged Short Sword of the Fox", NativeInfoBox.Name(Weapon(1)));
        Assert.Equal("Short Sword", NativeInfoBox.Name(Weapon(0)));
        Assert.Equal("Short Sword", NativeInfoBox.Name(With(Weapon(1), s => { s.CreateInfo = 0; })));
    }

    [Fact]
    public void AHeldItemShowsRequirementsNotMetWhenUnusable()
    {
        Assert.Equal("Requirements not met", NativeInfoBox.HeldItem(With(Weapon(), s => { s.StatFlag = false; })).Text);
        Assert.Equal(NativeUiFlags.ColorWhite, NativeInfoBox.HeldItem(With(Weapon(2), s => { s.StatFlag = false; })).Color);
        var usable = NativeInfoBox.HeldItem(Weapon(2));
        Assert.Equal(("Jagged Short Sword of the Fox", NativeUiFlags.ColorWhitegold), (usable.Text, usable.Color));
    }

    [Fact]
    public void IdentifiedItemsListDetailsPowersAndRequirements()
    {
        var item = With(Weapon(1), s => { s.PrefixPower = 2; s.PlusDamage = 45; s.SuffixPower = 23; s.PlusDexterity = 3; s.MinimumDexterity = 0; });
        Assert.Equal(["damage: 2-6  Dur: 18/24", "+45% damage", "+3 to dexterity", "Required: 18 Str"],
            NativeInfoBox.CarriedItem(item).Lines);
        Assert.Equal("Jagged Short Sword of the Fox\ndamage: 2-6  Dur: 18/24\n+45% damage\n+3 to dexterity\nRequired: 18 Str",
            NativeInfoBox.CarriedItem(item).Text);
        var unique = With(Weapon(2), s => { s.MinDamage = 5; s.MaxDamage = 5; s.MaxDurability = 255; s.MinimumStrength = 0; s.MinimumMagic = 15; });
        Assert.Equal(["damage: 5  Indestructible", "unique item", "Required: 15 Mag"], NativeInfoBox.ItemDetails(unique));
        Assert.Empty(NativeInfoBox.CarriedItem(item, floatingInfoBox: true).Lines);
    }

    [Fact]
    public void UnidentifiedItemsShowDurabilityAndNotIdentifiedInNativeOrder()
    {
        var staff = With(Weapon(1, identified: false), s => { s.MiscId = NativeInfoBox.MiscStaff; s.Charges = 3; s.MaxCharges = 40; s.MinimumStrength = 0; });
        Assert.Equal(["damage: 2-6  Dur: 18/24", "Charges: 3/40", "Not Identified"], NativeInfoBox.CarriedItem(staff).Lines);
        var armor = new ItemStateSnapshot {
            ItemClass = 2, ItemType = 6, Magical = 1, ArmorClass = 12, Durability = 20, MaxDurability = 30,
            MiscId = NativeInfoBox.MiscStaff, Charges = 1, MaxCharges = 2,
        };
        Assert.Equal(["armor: 12  Dur: 20/30", "Not Identified", "Charges: 1/2"], NativeInfoBox.ItemDurability(armor));
        Assert.Equal(["Not Identified"], NativeInfoBox.ItemDurability(new ItemStateSnapshot { ItemType = 12, ItemClass = 3 }));
        Assert.Equal(["armor: 4  Indestructible"],
            NativeInfoBox.ItemDurability(new ItemStateSnapshot { ItemClass = 2, ArmorClass = 4, MaxDurability = 255 }));
    }

    [Theory]
    [InlineData(NativeInfoBox.MiscHeal, 0, "restore some life|Right-click to use")]
    [InlineData(NativeInfoBox.MiscFullRejuv, 0, "restore all life and mana|Right-click to use")]
    [InlineData(NativeInfoBox.MiscElixVit, 0, "increase vitality|Right-click to use")]
    [InlineData(NativeInfoBox.MiscOilSharp, 0, "increases a weapon's|damage potential|Right-click to use")]
    [InlineData(NativeInfoBox.MiscRuneF, 0, "sets fire trap|Right-click to use")]
    [InlineData(NativeInfoBox.MiscScrollT, 3, "Right-click to read, then\nleft-click to target")]
    [InlineData(NativeInfoBox.MiscScrollT, 4, "Right-click to read")]
    [InlineData(NativeInfoBox.MiscScroll, 7, "Right-click to read, then\nleft-click to target")]
    [InlineData(NativeInfoBox.MiscScroll, 2, "Right-click to read")]
    [InlineData(NativeInfoBox.MiscBook, 1, "Right-click to read")]
    [InlineData(NativeInfoBox.MiscMapOfDoom, 0, "Right-click to view")]
    [InlineData(NativeInfoBox.MiscAuric, 0, "Doubles gold capacity")]
    [InlineData(NativeInfoBox.MiscOilFirst, 0, "")]
    public void MiscLinesFollowPrintItemMiscForKeyboardAndMouse(int misc, int spell, string expected)
    {
        var lines = new List<string>();
        NativeInfoBox.ItemMisc(new ItemStateSnapshot { MiscId = misc, SpellId = spell }, lines);
        Assert.Equal(expected, string.Join('|', lines));
    }

    [Fact]
    public void EarsShowTheLevelAndRequirementsJoinOnOneLine()
    {
        var lines = new List<string>();
        NativeInfoBox.ItemInfo(new ItemStateSnapshot { MiscId = NativeInfoBox.MiscEar, Value = 12, MinimumStrength = 20,
            MinimumMagic = 10, MinimumDexterity = 30 }, lines);
        Assert.Equal(["Level: 12", "Required: 20 Str 10 Mag 30 Dex"], lines);
    }

    [Theory]
    [InlineData(0, "chance to hit: +12%")]
    [InlineData(8, "Resist Fire: +30%")]
    [InlineData(11, "Resist All: +75% MAX")]
    [InlineData(31, "Hit Points: +20")]
    [InlineData(32, "Hit Points: -5")]
    [InlineData(33, "Mana: +8")]
    [InlineData(38, "+20% light radius")]
    [InlineData(39, "-20% light radius")]
    [InlineData(14, "spells are increased 1 level")]
    [InlineData(16, "Fire hit damage: 1-6")]
    [InlineData(17, "Lightning hit damage: 4")]
    [InlineData(56, "hit steals 5% life")]
    [InlineData(58, "fastest attack")]
    [InlineData(61, "adds 1 point to damage")]
    [InlineData(66, "40 Firebolt charges")]
    [InlineData(75, "armor class: 9")]
    [InlineData(99, "Another ability (NW)")]
    public void PowersPortPrintItemPower(int power, string expected)
    {
        var item = new ItemStateSnapshot {
            PlusToHit = 12, PlusFireResistance = power == 11 ? 80 : 30, PlusHitPoints = power == 32 ? -5 << 6 : 20 << 6,
            PlusMana = 8 << 6, PlusLight = power == 39 ? -2 : 2, SpellLevelAdd = 1, FireMinDamage = 1, FireMaxDamage = 6,
            LightningMinDamage = 4, LightningMaxDamage = 4, Flags = (1u << 16) | (1u << 20), PlusDamageModifier = 1,
            MaxCharges = 40, SpellId = 1, ArmorClass = 9,
        };
        Assert.Equal(expected, NativeInfoBox.Power(power, item));
    }

    [Theory]
    [InlineData("A", 46 + 9, 30)]
    [InlineData("A\nB", 46 + 6, 24)]
    [InlineData("A\nB\nC", 46 + 3, 18)]
    [InlineData("A\nB\nC\nD", 46 + 1, 15)]
    [InlineData("A\nB\nC\nD\nE\nF", 46, 12)]
    public void PrintInfoSpacesLinesByTheirCount(string text, int y, int lineHeight)
    {
        var (rect, height) = NativeInfoBox.Layout(text);
        Assert.Equal(new NativeUiRect(177, y, 288, 64), rect);
        Assert.Equal(lineHeight, height);
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.KerningFitSpacing, NativeInfoBox.LayoutFlags);
        Assert.Equal(2, NativeInfoBox.Spacing);
    }

    [Fact]
    public void PanelButtonsShowTheirNameAndHotkey()
    {
        Assert.Equal("Character Information\nHotkey: 'c'", NativeInfoBox.PanelButton(0, true).Text);
        Assert.Equal("Automap\nHotkey: Tab", NativeInfoBox.PanelButton(2, true).Text);
        Assert.Equal("Send Message\nHotkey: Enter", NativeInfoBox.PanelButton(6, true).Text);
        Assert.Equal("Player friendly", NativeInfoBox.PanelButton(7, true).Text);
        Assert.Equal("Player attack", NativeInfoBox.PanelButton(7, false).Text);
        Assert.Equal(NativeUiFlags.ColorWhite, NativeInfoBox.PanelButton(3, true).Color);
    }

    [Fact]
    public void TheSpellButtonDescribesTheReadiedSpell()
    {
        Assert.Equal("Select current spell button\nHotkey: 's'", NativeInfoBox.SpellButton(null, "", 0, 0).Text);
        Assert.Equal(["Hotkey: 's'", "Firebolt Spell", "Spell Level 0 - Unusable"],
            NativeInfoBox.SpellButton(NativeSpellHoverType.Spell, "Firebolt", 0, 0).Lines);
        Assert.Equal(["Firebolt Spell", "Spell Level 3"], NativeInfoBox.SpellLines(NativeSpellHoverType.Spell, "Firebolt", 3, 0));
        Assert.Equal(["Repair Skill"], NativeInfoBox.SpellLines(NativeSpellHoverType.Skill, "Repair", 0, 0));
        Assert.Equal(["Scroll of Healing", "1 Scroll"], NativeInfoBox.SpellLines(NativeSpellHoverType.Scroll, "Healing", 0, 1));
        Assert.Equal(["Scroll of Healing", "2 Scrolls"], NativeInfoBox.SpellLines(NativeSpellHoverType.Scroll, "Healing", 0, 2));
        Assert.Equal(["Staff of Lightning", "1 Charge"], NativeInfoBox.SpellLines(NativeSpellHoverType.Charges, "Lightning", 0, 1));
        Assert.Equal(["Staff of Lightning", "0 Charges"], NativeInfoBox.SpellLines(NativeSpellHoverType.Charges, "Lightning", 0, 0));
    }

    [Fact]
    public void PlayersShowClassLevelAndWholeHitPoints()
    {
        var text = NativeInfoBox.Player("Aidan", NativeInfoBox.ClassName(0), 7, 45 << 6 | 63, 70 << 6);
        Assert.Equal("Aidan\nWarrior, Level: 7\nHit Points 45 of 70", text.Text);
        Assert.Equal(NativeUiFlags.ColorWhitegold, text.Color);
    }

    [Fact]
    public void MonstersAndUniquesUseTheTextDataNames()
    {
        Assert.Equal("Zombie", NativeInfoBoxNames.Monsters[0]);
        Assert.Equal("Gharbad the Weak", NativeInfoBoxNames.UniqueMonsters[0]);
        Assert.Equal("Cow", NativeInfoBoxNames.Towners[9]);
        Assert.Equal("Griswold the Blacksmith", NativeInfoBox.Towner(0).Text);
        Assert.Equal("Firebolt", NativeInfoBoxNames.Spells[1]);
        Assert.Equal("", NativeInfoBoxNames.At(NativeInfoBoxNames.Spells, 500));
        var ghoul = new MonsterSnapshot { NativeMonsterType = 1 };
        Assert.Equal(("Ghoul", NativeUiFlags.ColorWhite), (NativeInfoBox.Monster(ghoul, false).Text, NativeInfoBox.Monster(ghoul, false).Color));
        var king = new MonsterSnapshot { NativeMonsterType = 1, NativeUniqueType = 1, IsUnique = true, MagicResistance = 100,
            FireResistance = 75, IsUndead = true };
        var unique = NativeInfoBox.Monster(king, showMonsterType: true);
        Assert.Equal("Skeleton King\nType: Undead\nSome Magic Resistances\nSome Magic Immunities", unique.Text);
        Assert.Equal(NativeUiFlags.ColorWhitegold, unique.Color);
        Assert.Equal("Skeleton King\nNo resistances\nNo Immunities",
            NativeInfoBox.Monster(new MonsterSnapshot { NativeUniqueType = 1, IsUnique = true }, false).Text);
    }

    [Theory]
    [InlineData(1, 0, 0, "Closed Door")]
    [InlineData(43, 1, 0, "Open Door")]
    [InlineData(106, 2, 0, "Blocked Door")]
    [InlineData(5, 0, 0, "Small Chest")]
    [InlineData(70, 0, 0, "Large Chest")]
    [InlineData(59, 0, 3, "Weird Shrine")]
    [InlineData(60, 0, 33, "Murphy's Shrine")]
    [InlineData(57, 0, 0, "Barrel")]
    [InlineData(48, 0, 0, "Sarcophagus")]
    [InlineData(73, 0, 0, "Pedestal of Blood")]
    [InlineData(0, 0, 0, "")]
    public void ObjectNamesFollowObjectName(int objectId, int door, int shrine, string expected)
        => Assert.Equal(expected, NativeInfoBox.ObjectName(objectId, door, shrine));

    [Fact]
    public void TrapsOnlyShowToTrapSenseAndTurnRed()
    {
        Assert.Equal(("Chest", NativeUiFlags.ColorWhite), Pair(NativeInfoBox.Object("Chest", false, true, false)));
        Assert.Equal(("Trapped Chest", NativeUiFlags.ColorRed), Pair(NativeInfoBox.Object("Chest", true, true, false)));
        Assert.Equal(("Lever (disabled)", NativeUiFlags.ColorRed), Pair(NativeInfoBox.Object("Lever", false, false, true)));
        static (string, NativeUiFlags) Pair(NativeInfoBoxText text) => (text.Text, text.Color);
    }

    [Fact]
    public void ExternalHoverTextJoinsTitleAndLines()
    {
        var text = NativeInfoBoxText.Of("Firebolt", NativeUiFlags.ColorWhite, NativeInfoBox.SpellLines(NativeSpellHoverType.Spell, "Firebolt", 2, 0));
        Assert.Equal("Firebolt\nFirebolt Spell\nSpell Level 2", text.Text);
        Assert.True(NativeInfoBoxText.Of("").IsEmpty);
    }

    [Fact]
    public void HoverTargetsFollowCheckCursorActions()
    {
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Towner, 3),
            NativeHoverTargets.Select(town: true, false, false, towner: 3, monster: 9, player: 4, worldObject: 5, item: 6));
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Player, 4),
            NativeHoverTargets.Select(town: true, false, false, towner: null, monster: 9, player: 4, worldObject: 5, item: 6));
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Monster, 9),
            NativeHoverTargets.Select(town: false, false, false, towner: 3, monster: 9, player: 4, worldObject: 5, item: 6));
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Player, 4),
            NativeHoverTargets.Select(town: false, false, playerOnlySpell: true, null, monster: 9, player: 4, worldObject: 5, item: 6));
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Object, 5),
            NativeHoverTargets.Select(town: false, false, false, null, null, null, worldObject: 5, item: 6));
        Assert.Equal(new NativeHoverTarget(NativeHoverKind.Item, 6),
            NativeHoverTargets.Select(town: false, false, false, null, null, null, null, item: 6));
        Assert.Equal(NativeHoverTarget.None, NativeHoverTargets.Select(false, identifyCursor: true, false, 1, 2, 3, 4, 5));
    }

    [Fact]
    public void OutlinesUseTheNativePaletteColours()
    {
        Assert.Equal(233, NativeHoverTargets.OutlineColor(NativeHoverKind.Monster));
        Assert.Equal(166, NativeHoverTargets.OutlineColor(NativeHoverKind.Towner));
        Assert.Equal(194, NativeHoverTargets.OutlineColor(NativeHoverKind.Object));
        Assert.Equal([215, 199, 231, 183, 215],
            Enumerable.Range(0, 5).Select(slot => NativeHoverTargets.OutlineColor(NativeHoverKind.Player, slot)!.Value));
        Assert.Null(NativeHoverTargets.OutlineColor(NativeHoverKind.Item));
        Assert.Null(NativeHoverTargets.OutlineColor(NativeHoverKind.None));
    }

    [Fact]
    public void PlayerSelectionPrefersTheSouthEastNeighbour()
    {
        (uint, int, int, bool)[] others = [(7, 10, 10, true), (8, 11, 11, true)];
        Assert.Equal(8u, NativeHoverTargets.SelectPlayer(others, 10, 10));
        Assert.Equal(7u, NativeHoverTargets.SelectPlayer([(7, 10, 10, false), (8, 11, 11, false)], 10, 10));
        Assert.Null(NativeHoverTargets.SelectPlayer(others, 3, 3));
    }

    [Fact]
    public void TheLevelButtonShowsOnlyWithUnspentPoints()
    {
        var (main, left, _) = NativeHudGeometry.Calculate(640, 480);
        Assert.True(NativeLevelButton.Visible(5, false, false, false, false, left, main));
        Assert.False(NativeLevelButton.Visible(0, false, false, false, false, left, main));
        Assert.False(NativeLevelButton.Visible(5, speedbookOpen: true, false, false, false, left, main));
        Assert.False(NativeLevelButton.Visible(5, false, characterSheetOpen: true, false, false, left, main));
        Assert.False(NativeLevelButton.Visible(5, false, false, storeOrStashOpen: true, false, left, main));
        Assert.False(NativeLevelButton.Visible(5, false, false, false, questLogOpen: true, left, main));
        // At wide resolutions the quest log no longer covers the point above the panel.
        var (wideMain, wideLeft, _) = NativeHudGeometry.Calculate(1920, 1080);
        Assert.True(NativeLevelButton.Visible(5, false, false, false, questLogOpen: true, wideLeft, wideMain));
        Assert.Equal(new NativeUiRect(40, -39, 41, 22), NativeLevelButton.Rect);
        Assert.Equal(new NativeUiRect(0, -62, 120, 0), NativeLevelButton.TextRect);
        Assert.Equal((1, 2), (NativeLevelButton.Frame(false), NativeLevelButton.Frame(true)));
    }

    private static NativeDiabloMessages Messages()
        => new((text, width) => text.Replace(" | ", "\n"), text => text.Length * 10);

    [Fact]
    public void DiabloMessagesQueueIgnoreDuplicatesAndExpireOnTime()
    {
        var messages = Messages();
        messages.Add("Game saved", 1000);
        messages.Add("Game saved", 1100);
        messages.Add("Knowledge is power.", 1200, 500);
        Assert.Equal("Game saved", messages.Current);
        Assert.False(messages.Expire(1000 + 3499));
        Assert.True(messages.Expire(1000 + 3500));
        Assert.Equal("Knowledge is power.", messages.Current);
        // The next message's time starts when it reaches the front.
        Assert.False(messages.Expire(4500 + 499));
        Assert.True(messages.Expire(4500 + 500));
        Assert.False(messages.Available);
        messages.Add("Game saved", 9000);
        messages.CancelCurrent(9001);
        Assert.Null(messages.Current);
    }

    [Fact]
    public void DiabloMessageBoxesFollowDrawDiabloMsg()
    {
        var messages = Messages();
        messages.Add("Short", 0);
        Assert.Equal((418, 54), (messages.LineWidth, messages.OuterHeight));
        var layout = messages.Layout(640, 352)!;
        Assert.Equal(new NativeUiRect(105, 149, 429, 54), layout.Outer);
        Assert.Equal(new NativeUiRect(108, 152, 423, 48), layout.Inner);
        Assert.Equal(new NativeUiRect(113, 170, 418, 12), Assert.Single(layout.Lines));
        Assert.Equal(new NativeDiabloMessageBorder(2, 105 + 429 - 12, 149 + 54 - 12, int.MaxValue, int.MaxValue), layout.Border[2]);
        Assert.All(layout.Border.Where(part => part.Frame is 4 or 6), part => Assert.Equal(105 + 429 - 12, part.ClipRight));
        Assert.All(layout.Border.Where(part => part.Frame is 5 or 7), part => Assert.Equal(149 + 54 - 12, part.ClipBottom));
        messages.Clear();
        // A wrapped message is as wide as the whole text and as tall as its lines.
        messages.Add(new string('x', 30) + " | " + new string('y', 30), 0);
        Assert.Equal((630, 2 * 12 + 42), (messages.LineWidth, messages.OuterHeight));
        Assert.Equal(2, messages.Layout(640, 352)!.Lines.Count);
        Assert.Equal(640, messages.Layout(640, 352)!.Outer.Width);
    }

    [Theory]
    [InlineData(0, 12, "Some are weakened as one grows strong")]
    [InlineData(11, 12, "While the spirit is vigilant the body thrives")]
    [InlineData(18, 12, "Where avarice fails, patience gains reward")]
    [InlineData(25, 12, "Those who are last may yet be first")]
    [InlineData(32, 3, "You feel refreshed.")]
    [InlineData(32, 21, "You feel refreshed.")]
    [InlineData(32, 19, "You feel wiser.")]
    [InlineData(32, 12, "You feel stronger.")]
    [InlineData(32, 4, "You feel more agile.")]
    [InlineData(33, 12, "That which can break will.")]
    public void ShrinesRaiseTheirNativeMessage(int shrine, int hour, string expected)
        => Assert.Equal(expected, NativeDiabloMessages.ShrineMessage(shrine, hour));
}
