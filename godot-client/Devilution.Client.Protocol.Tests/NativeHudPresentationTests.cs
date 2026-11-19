using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHudPresentationTests
{
    [Theory]
    [InlineData(640, 480, 0, 352, 0, 320, 0)]
    [InlineData(1280, 720, 320, 592, 0, 960, 120)]
    [InlineData(1920, 1080, 640, 952, 320, 1280, 300)]
    public void ControlPanelAndSideSheetsUseNativeAnchors(int width, int height, int panelX, int panelY,
        int leftX, int rightX, int sheetY)
    {
        var layout = NativeHudGeometry.Calculate(width, height);
        Assert.Equal(new NativeUiRect(panelX, panelY, 640, 128), layout.Main);
        Assert.Equal(new NativeUiRect(leftX, sheetY, 320, 352), layout.Left);
        Assert.Equal(new NativeUiRect(rightX, sheetY, 320, 352), layout.Right);
        Assert.Equal(new NativeUiRect(205, 5, 232, 29), NativeHudGeometry.Belt);
        Assert.Equal(new NativeUiRect(565, 64, 56, 56), NativeHudGeometry.Spell);
    }

    [Fact]
    public void ItemAndStatHitboxesMatchNativeCoordinates()
    {
        Assert.Equal(new NativeUiRect(17, 222, 29, 29), NativeHudGeometry.InventoryCell(0));
        Assert.Equal(new NativeUiRect(278, 309, 29, 29), NativeHudGeometry.InventoryCell(39));
        Assert.Equal(new NativeUiRect(17, 75, 58, 86), NativeHudGeometry.Equipment[4]);
        Assert.Equal(new NativeUiRect(137, 223, 41, 22), NativeHudGeometry.StatButtons[3]);
        Assert.Equal("data/inv/inv", NativeHudGeometry.InventorySheet(0));
        Assert.Equal("data/inv/inv_rog", NativeHudGeometry.InventorySheet(1));
        Assert.Equal("data/inv/inv_sor", NativeHudGeometry.InventorySheet(2));
    }

    [Theory]
    [InlineData(0, 64, 69, 13)]
    [InlineData(32, 64, 29, 13)]
    [InlineData(68, 81, 1, 13)]
    [InlineData(69, 81, 0, 12)]
    [InlineData(80, 81, 0, 1)]
    [InlineData(64, 64, 0, 0)]
    [InlineData(1, 0, 69, 13)]
    [InlineData(-64, 640, 69, 13)]
    public void GlobeRowsUseTheUnroundedQ6Ratio(int current, int maximum, int lowerEmpty, int upperEmpty)
        => Assert.Equal((lowerEmpty, upperEmpty), NativeHudGeometry.FlaskRows(current, maximum));

    [Theory]
    [InlineData(0, 0)] [InlineData(2, 0)] [InlineData(3, 10)]
    [InlineData(4, 21)] [InlineData(5, 32)]
    public void DurabilityIconFillsWithGoldAtNativeThresholds(int durability, int rows)
        => Assert.Equal(rows, NativeHudGeometry.DurabilityGoldRows(32, durability));

    [Theory]
    [InlineData(0, 26)] [InlineData(7, 6)] [InlineData(10, 27)] [InlineData(11, 12)]
    [InlineData(13, 17)] [InlineData(34, 9)] [InlineData(999, 26)]
    public void SpellIconsUseTheNativeNonSequentialIndex(uint spell, int frame)
        => Assert.Equal(frame, NativeHudGeometry.SpellFrame(spell, 51));

    [Theory]
    [InlineData(5, (int)NativePointerMode.Identify, 1)]
    [InlineData(23, (int)NativePointerMode.Teleport, 8)]
    [InlineData(26, (int)NativePointerMode.Repair, 2)]
    [InlineData(27, (int)NativePointerMode.Recharge, 3)]
    [InlineData(28, (int)NativePointerMode.Disarm, 4)]
    [InlineData(32, (int)NativePointerMode.Resurrect, 7)]
    [InlineData(33, (int)NativePointerMode.Telekinesis, 6)]
    [InlineData(34, (int)NativePointerMode.HealOther, 9)]
    [InlineData(12, (int)NativePointerMode.Hand, 0)]
    public void CursorModeResolvesToTheNativeOneBasedCursorId(uint spell, int cursor, int frame)
    {
        var mode = (NativePointerMode)cursor;
        Assert.Equal(mode, NativeCursorSelection.ForSpell(spell));
        Assert.Equal(("data/inv/objcurs", frame), NativeCursorSelection.Sprite(mode));
        Assert.Equal(("ui_art/cursor", 0), NativeCursorSelection.Sprite(NativePointerMode.Menu));
        Assert.Null(NativeCursorSelection.Sprite(NativePointerMode.Hidden));
    }

    [Fact]
    public void WidgetBitmapMetricsUseNativeAdvanceAndTopOfLineOffset()
    {
        var font = new NativeUiFontMetrics(12, 12, 16, -3, 1);
        var glyph = new NativeUiFrame(7, 11, 5, 9);
        Assert.Equal(6, NativeUiTextMetrics.Advance(glyph, font));
        Assert.Equal(12, NativeUiTextMetrics.Ascent(font) + (font.LineHeight - NativeUiTextMetrics.Ascent(font)));
        Assert.Equal(-3, NativeUiTextMetrics.GlyphOffsetY(font) + NativeUiTextMetrics.Ascent(font));
    }

    [Fact]
    public void CharacterSheetUsesVanillaEquipmentMathAndIdentification()
    {
        var player = new PlayerSnapshot {
            CharacterClassId = 0, CharacterLevel = 10,
            Attributes = new() { Strength = new() { Current = 40 }, Dexterity = new() { Current = 30 } },
            Equipment = { new EquippedItemSnapshot { Slot = 4, State = new() {
                StatFlag = true, Magical = 1, Identified = true, MinDamage = 4, MaxDamage = 6, ArmorClass = 8,
                PlusArmorClass = 1, PlusToHit = 4, PlusDamage = 50, PlusDamageModifier = 2, PlusFireResistance = 85,
            } } },
        };
        Assert.Equal(new NativeCharacterSheetStats(35, 99, 12, 15, 0, 75, 0), NativeCharacterSheetStats.From(player));
        player.Equipment[0].State.Identified = false;
        Assert.Equal(new NativeCharacterSheetStats(34, 95, 8, 10, 0, 0, 0), NativeCharacterSheetStats.From(player));
    }

    [Fact]
    public void ItemOutlineMarksOnlyTheFourEdgesWithNativeQualityColors()
    {
        var outline = NativeItemHighlight.Outline([255, 255, 255, 255], 1, 1);
        Assert.Equal(new byte[] { 0, 255, 0, 255, 0, 255, 0, 255, 0 },
            Enumerable.Range(0, 9).Select(index => outline[4 * index + 3]));
        Assert.Equal(245, NativeItemHighlight.ColorIndex(new()));
        Assert.Equal(181, NativeItemHighlight.ColorIndex(new() { Magical = 1 }));
        Assert.Equal(197, NativeItemHighlight.ColorIndex(new() { Magical = 2 }));
    }
}
