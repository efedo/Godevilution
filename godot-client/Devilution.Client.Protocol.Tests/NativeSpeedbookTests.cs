using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The speedbook from legacy-native/ui/panel/spell_list.cpp, in main-panel coordinates. */
public sealed class NativeSpeedbookTests
{
    private static ulong Bits(params uint[] spells) => spells.Aggregate(0UL, (mask, spell) => mask | NativeSpeedbook.Bit(spell));

    private static (int X, int Y, int Type, uint Spell)[] Layout(ulong[] masks, int mouseX = -1000, int mouseY = -1000)
    {
        var items = new List<NativeSpeedbookItem>();
        NativeSpeedbook.Layout(masks, mouseX, mouseY, items);
        return items.Select(item => (item.X, item.Y, (int)item.Type, item.SpellId)).ToArray();
    }

    [Fact]
    public void IconsRunRightToLeftByTypeWithAOneIconGapBetweenTypes()
    {
        // Skill (Item Repair), three spells, one scroll; no staff. GetSpellListItems starts at panel + (12 + 560, -17).
        var items = Layout([Bits(26), Bits(3, 1, 2), Bits(7), 0]);

        Assert.Equal([
            (572, -17, 0, 26u),
            (460, -17, 1, 1u), (404, -17, 1, 2u), (348, -17, 1, 3u),
            (236, -17, 2, 7u),
        ], items);
    }

    [Fact]
    public void ARowOfTenWrapsUpwardsAndARowEndingTypeLeavesNoGap()
    {
        // Skill, gap, then nine spells fill the row; the row ends with the type, so the scroll starts the next row.
        var items = Layout([Bits(26), Bits(1, 2, 3, 4, 6, 8, 9, 10, 11), Bits(7), 0]);

        Assert.Equal((12, -17, 1, 11u), items[9]);
        Assert.Equal((572, -73, 2, 7u), items[10]);
    }

    [Fact]
    public void AGapThatReachesTheRowEndWrapsAndAnIconAfterTheWrapContinuesTheNewRow()
    {
        // Eight spells end at x = 68; the gap reaches the wrap column, so the scroll starts the next row.
        var gapWrap = Layout([Bits(26), Bits(1, 2, 3, 4, 6, 8, 9, 10), Bits(7), 0]);
        Assert.Equal((572, -73, 2, 7u), gapWrap[^1]);

        // Ten spells: the tenth wraps to the start of the second row and the scroll follows after a gap.
        var tenth = Layout([Bits(26), Bits(1, 2, 3, 4, 6, 8, 9, 10, 11, 12), Bits(7), 0]);
        Assert.Equal((572, -73, 1, 12u), tenth[10]);
        Assert.Equal((460, -73, 2, 7u), tenth[11]);
    }

    [Fact]
    public void TheSameSpellAppearsOncePerTypeInSpellIdOrder()
    {
        var items = Layout([0, Bits(12, 1), Bits(12), Bits(1)]);

        Assert.Equal([(572, -17, 1, 1u), (516, -17, 1, 12u), (404, -17, 2, 12u), (292, -17, 3, 1u)], items);
    }

    [Theory]
    [InlineData(572, -73, true)]  // ly = y - 56 is inside
    [InlineData(627, -18, true)]
    [InlineData(628, -40, false)] // lx + 56 is outside
    [InlineData(600, -17, false)] // y itself is outside
    [InlineData(571, -40, false)]
    public void TheHoverRectangleIsTheFiftySixSquareAboveTheAnchor(int mouseX, int mouseY, bool selected)
    {
        var items = new List<NativeSpeedbookItem>();
        NativeSpeedbook.Layout([Bits(26), 0, 0, 0], mouseX, mouseY, items);

        Assert.Equal(selected, items[0].Selected);
        Assert.Equal(new NativeUiRect(572, -73, 56, 56), items[0].Hover);
    }

    [Fact]
    public void OnlyOneIconIsSelected()
    {
        var items = new List<NativeSpeedbookItem>();
        NativeSpeedbook.Layout([Bits(26), Bits(1, 2), 0, 0], 410, -20, items);

        Assert.Equal([false, false, true], items.Select(item => item.Selected));
    }

    [Fact]
    public void OpeningJumpsToTheReadiedSpellOfTheReadiedType()
    {
        ulong[] masks = [Bits(26), Bits(1, 2, 3), Bits(2), 0];

        Assert.Equal((432, -45), NativeSpeedbook.Cursor(masks, 2, NativeSpellColor.Spell));
        Assert.Equal((264, -45), NativeSpeedbook.Cursor(masks, 2, NativeSpellColor.Scroll));
        Assert.Equal((600, -45), NativeSpeedbook.Cursor(masks, 26, NativeSpellColor.Skill));
    }

    [Theory]
    [InlineData(0u, 1)]  // SpellID::Null is not valid
    [InlineData(4u, 1)]  // not listed: the first slot
    [InlineData(2u, 3)]  // listed under another type only
    [InlineData(37u, 1)] // past SpellsData
    public void OpeningWithoutAListedReadiedSpellCentresOnTheFirstSlot(uint readied, int type)
    {
        Assert.Equal((600, -45), NativeSpeedbook.Cursor([Bits(26), Bits(1, 2), 0, 0], readied, (NativeSpellColor)type));
    }

    [Fact]
    public void TheCursorFollowsWrapsIntoUpperRows()
    {
        ulong[] masks = [Bits(26), Bits(1, 2, 3, 4, 6, 8, 9, 10, 11, 12), 0, 0];

        Assert.Equal((600, -101), NativeSpeedbook.Cursor(masks, 12, NativeSpellColor.Spell));
    }

    [Theory]
    [InlineData(1, false, false, 3, 1)]   // a spell outside town keeps its colour even when not allowed in town
    [InlineData(1, true, false, 3, 4)]    // town greys spells not allowed there
    [InlineData(1, false, true, 0, 4)]    // level 0 spells are unusable
    [InlineData(0, true, true, 0, 0)]     // the skill ignores spell level
    [InlineData(2, false, true, 0, 2)]    // scrolls ignore spell level
    [InlineData(3, true, false, 0, 4)]
    public void TheIconTranslationGreysTownBlockedAndLevelZeroSpells(int type, bool town, bool townAllowed, long level, int trans)
    {
        Assert.Equal((NativeSpellColor)trans, NativeSpeedbook.Trans((NativeSpellColor)type, town, townAllowed, level));
    }

    [Theory]
    [InlineData(0, false, 146)] // PAL16_YELLOW - 46
    [InlineData(0, true, 146)]
    [InlineData(1, false, 181)] // PAL16_BLUE + 5
    [InlineData(2, false, 165)] // PAL16_RED - 59
    [InlineData(3, false, 213)] // PAL16_ORANGE + 5
    [InlineData(1, true, 245)]  // PAL16_GRAY + 5 in town
    [InlineData(2, true, 245)]
    [InlineData(3, true, 245)]
    public void TheHoverBorderColourDependsOnTypeAndTown(int type, bool town, int color)
    {
        Assert.Equal(color, NativeSpeedbook.BorderColor((NativeSpellColor)type, town));
    }

    [Fact]
    public void LabelsAndTextPositionsMatchPrintSBook()
    {
        Assert.Equal(["Skill", "Spell", "Scroll", "Staff", null], Enum.GetValues<NativeSpellColor>().Select(NativeSpeedbook.Label));
        var item = new NativeSpeedbookItem(572, -17, NativeSpellColor.Spell, 1, true);
        Assert.Equal((572 + 28 - 12, -32), NativeSpeedbook.LabelPosition(item, 24));
        Assert.Equal((572 + 28 - 12, -36), NativeSpeedbook.LabelPosition(item, 25, tallFont: true));
        Assert.Equal((572 + 56 - 15, -68), NativeSpeedbook.HotkeyPosition(572, -17, 10));
    }

    [Fact]
    public void TheClassSkillIsAlwaysSelectedAsASkill()
    {
        var staff = new NativeSpeedbookItem(0, 0, NativeSpellColor.Charges, 27, true);

        Assert.Equal(NativeSpellColor.Skill, NativeSpeedbook.SelectionType(staff, 27));
        Assert.Equal(NativeSpellColor.Charges, NativeSpeedbook.SelectionType(staff, 26));
    }

    [Fact]
    public void InfoTextFollowsDrawSpellList()
    {
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Skill, 26, "Item Repair", 0, 0, null), "Item Repair Skill");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Spell, 1, "Firebolt", 3, 0, "F5"), "Firebolt Spell",
            "Spell Level 3", "Spell Hotkey F5");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Spell, 31, "Holy Bolt", 0, 0, null), "Holy Bolt Spell",
            "Damages undead only", "Spell Level 0 - Unusable");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Scroll, 7, "Town Portal", 0, 1, null), "Scroll of Town Portal", "1 Scroll");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Scroll, 7, "Town Portal", 0, 3, "F8"), "Scroll of Town Portal",
            "3 Scrolls", "Spell Hotkey F8");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Charges, 1, "Firebolt", 0, 1, null), "Staff of Firebolt", "1 Charge");
        AssertInfo(NativeSpeedbook.Info(NativeSpellColor.Charges, 1, "Firebolt", 0, 0, null), "Staff of Firebolt", "0 Charges");

        static void AssertInfo(NativeSpeedbookInfo info, string title, params string[] lines)
        {
            Assert.Equal(title, info.Title);
            Assert.Equal(lines, info.Lines);
        }
    }

    [Fact]
    public void MasksComeFromTheSkillKnownSpellsAndItemSources()
    {
        var player = new PlayerSnapshot { AbilitySpellId = 26, LevelId = 1 };
        player.MemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 1, Level = 2 });
        player.ZeroLevelMemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 3, Level = 0 });
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 4, State = new() { SpellLevelAdd = 1, StatFlag = true } });
        AuthoritativeSpellSource[] sources = [
            new("memorized:1:2", "Firebolt (level 2)", 1, 2, CastSourceKind.MemorizedSpell, null),
            new("inventory:0", "Town Portal (inventory)", 39, 1, CastSourceKind.ConsumableItem, null),
            new("belt:1", "Healing (belt)", 2, 1, CastSourceKind.ConsumableItem, null),
            new("equipment:4:1", "Lightning (staff, 5 charges)", 3, 1, CastSourceKind.ChargedItem, null),
            new("ability:26", "Ability Repair", 26, 1, CastSourceKind.Ability, null),
        ];
        var masks = new ulong[4];

        NativeSpeedbook.Masks(player, sources, masks);

        Assert.Equal([Bits(26), Bits(1, 3), Bits(2, 7), Bits(3)], masks);
        Assert.Equal(3, NativeSpeedbook.SpellLevel(player, 1));
        Assert.Equal(1, NativeSpeedbook.SpellLevel(player, 3));
        NativeSpeedbook.Masks(null, sources, masks);
        Assert.Equal([0UL, 0UL, 0UL, 0UL], masks);
    }

    [Fact]
    public void SpellLevelNeverDropsBelowZero()
    {
        var player = new PlayerSnapshot();
        player.MemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 1, Level = 1 });
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 0, State = new() { SpellLevelAdd = -2, StatFlag = true } });

        Assert.Equal(0, NativeSpeedbook.SpellLevel(player, 1));
    }

    [Theory]
    [InlineData(1, 0)] // Ability: Skill
    [InlineData(2, 1)] // MemorizedSpell: Spell
    [InlineData(4, 2)] // ConsumableItem: Scroll
    [InlineData(3, 3)] // ChargedItem: Charges
    [InlineData(0, 4)]
    public void SourceKindsMapToNativeSpellTypes(int kind, int type)
    {
        Assert.Equal((NativeSpellColor)type, NativeSpeedbook.Type((CastSourceKind)kind));
        if (type != 4) Assert.Equal((CastSourceKind)kind, NativeSpeedbook.Kind((NativeSpellColor)type));
    }

    /** The speedbook stands above the panel whose coordinates it uses, so its sprites start at a negative y. */
    [Theory]
    [InlineData(56, -72, int.MaxValue, 56)] [InlineData(56, 400, int.MaxValue, 56)] [InlineData(56, -72, 0, 56)]
    [InlineData(56, -20, 10, 30)] [InlineData(56, 10, 10, 0)] [InlineData(56, 20, 10, 0)] [InlineData(56, int.MinValue, int.MaxValue, 56)]
    public void SpritesAboveThePanelKeepTheirFullSize(int length, int start, int clip, int visible)
        => Assert.Equal(visible, NativeUiRect.ClipLength(length, start, clip));
}
