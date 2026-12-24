using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHudReviewTests
{
    [Theory]
    [InlineData(1U, false, 2, Command.IntentOneofCase.CloseStoreRequested)]
    [InlineData(0U, true, 3, Command.IntentOneofCase.CloseStashRequested)]
    public void EscapeClosesTheSessionBeforeDismissingItsPanel(uint store, bool stash, int page, Command.IntentOneofCase intent)
    {
        var opened = new NativeHudService(store, stash);
        Assert.Equal(intent, opened.CloseIntent);
        Assert.False(opened.DismissesPage(opened, page));
        Assert.False(opened.DismissesPage(default, 0));
        Assert.True(opened.DismissesPage(default, page));
        Assert.Equal(Command.IntentOneofCase.None, default(NativeHudService).CloseIntent);
    }

    [Fact]
    public void NativeInfoOnlyShowsTransportStatusDuringAReconnect()
    {
        Assert.Null(NativeHudGeometry.ReconnectInfo(hasWorld: false, connected: false, leaving: false));
        Assert.Null(NativeHudGeometry.ReconnectInfo(hasWorld: true, connected: null, leaving: false));
        Assert.Null(NativeHudGeometry.ReconnectInfo(hasWorld: true, connected: false, leaving: true));
        Assert.Contains("reconnecting", NativeHudGeometry.ReconnectInfo(hasWorld: true, connected: false, leaving: false));
        Assert.Null(NativeHudGeometry.ReconnectInfo(hasWorld: true, connected: true, leaving: false));
    }

    [Fact]
    public void OpenNativeMapClaimsKeypadZoomBeforeGameSpeed()
    {
        Assert.True(NativeHudInput.ZoomsMap(open: true, keypad: true, editingText: false, modified: false));
        Assert.False(NativeHudInput.ZoomsMap(open: false, keypad: true, editingText: false, modified: false));
        Assert.False(NativeHudInput.ZoomsMap(open: true, keypad: false, editingText: false, modified: false));
        Assert.False(NativeHudInput.ZoomsMap(open: true, keypad: true, editingText: true, modified: false));
        Assert.False(NativeHudInput.ZoomsMap(open: true, keypad: true, editingText: false, modified: true));
    }

    [Fact]
    public void LootLabelTargetsItsExactItemEvenOverAResidentOrStack()
    {
        var itemTile = new MapPoint(56, 40);
        var residentTile = new MapPoint(62, 28);
        var hit = new NativeLootLabelHit(itemTile, 812);
        Assert.Equal((itemTile, (uint?)812, (uint?)null), NativeHudInput.WorldClick(hit,
            () => throw new InvalidOperationException("Label must bypass resident picking."),
            _ => throw new InvalidOperationException("Label must bypass tile item lookup."), _ => 42));
        Assert.Equal((residentTile, (uint?)914, (uint?)null), NativeHudInput.WorldClick(null, () => residentTile, _ => 914));
    }

    [Fact]
    public void NativeBareTileClickAttacksASelectedMonsterOverLootAndFallsBackToPickup()
    {
        var tile = new MapPoint(52, 48);
        Assert.Equal((tile, (uint?)null, (uint?)22), NativeHudInput.WorldClick(null, () => tile,
            _ => throw new InvalidOperationException("The selected monster owns this click."), _ => 22));
        Assert.Equal((tile, (uint?)35, (uint?)null), NativeHudInput.WorldClick(null, () => tile, _ => 35, _ => null));
    }

    [Fact]
    public void ABeltKeyUsesNothingWhileTheCursorCarriesAnItem()
    {
        var player = new PlayerSnapshot { Life = 64 };
        player.Belt.Add(new BeltItemSnapshot { Slot = 2, State = new() { StableItemId = 22, ItemActionKind = ItemActionKind.RestorePartialLife } });
        Assert.False(NativeHudInput.BeltKeyBlockedByCursor(null, player));
        var lifted = new NativeLocatedItem(default, new NativeItemPlace(PlayerItemLocation.Belt, 2), player.Belt[0].State);
        Assert.True(NativeHudInput.BeltKeyBlockedByCursor(lifted, player));
        player.HeldItem = new ItemSnapshot { State = new() { StableItemId = 33 } };
        Assert.True(NativeHudInput.BeltKeyBlockedByCursor(null, player));
    }

    [Fact]
    public void NativeBeltLeftClickCanSwapAnOccupiedSlotWithoutUsingItsPotion()
    {
        Assert.False(NativeHudInput.BeltPressUsesItem(nativeHud: true));
        Assert.True(NativeHudInput.BeltPressUsesItem(nativeHud: false));
        var player = new PlayerSnapshot { Life = 64 };
        player.Inventory.Add(new ItemSnapshot { State = new() { StableItemId = 11 } });
        player.Belt.Add(new BeltItemSnapshot { Slot = 2, State = new() { StableItemId = 22, ItemActionKind = ItemActionKind.RestorePartialLife } });
        var carried = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0, StableItemId = 11 };
        Assert.Same(carried, NativeHudInput.BeltTransferSource(player, carried, 2));
        Assert.Same(carried, NativeHudInput.BeltTransferSource(player, carried, 4));
        Assert.Null(NativeHudInput.BeltTransferSource(player,
            new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 2, StableItemId = 22 }, 2));
        player.Inventory[0].State.StableItemId = 33;
        Assert.Null(NativeHudInput.BeltTransferSource(player, carried, 2));
    }

    [Theory]
    [InlineData(PlayerItemLocation.Inventory)]
    [InlineData(PlayerItemLocation.Belt)]
    public void IdentifyCursorUsesTheExactReadScrollAndCancelsIfItWasReplaced(PlayerItemLocation location)
    {
        var state = new ItemStateSnapshot { StableItemId = 25, CreateInfo = 17, ItemActionKind = ItemActionKind.Identify };
        var player = new PlayerSnapshot { Life = 64 };
        player.Inventory.Add(new ItemSnapshot { State = state.Clone(), ItemSeed = 41 });
        player.Belt.Add(new BeltItemSnapshot { Slot = 0, State = state.Clone(), ItemSeed = 41 });
        var reference = new PlayerItemReference { Location = location, Slot = 0, StableItemId = 25 };
        var scroll = Assert.IsType<NativeIdentifyScroll>(NativeIdentifyScroll.Arm(reference, 41, state));
        Assert.True(scroll.IsCurrent(player));
        var target = new PlayerItemReference { Location = PlayerItemLocation.Equipment, Slot = 4, StableItemId = 66 };
        var request = NativeIdentifyScroll.Request(target, ItemServiceSourceKind.ConsumableItem, scroll.Reference);
        Assert.Equal(target, request.Item);
        Assert.Equal(ItemServiceSourceKind.ConsumableItem, request.Source);
        Assert.Equal(reference, request.SourceItem);
        Assert.NotSame(reference, request.SourceItem);
        player.Inventory[0].ItemSeed = 42;
        player.Belt[0].ItemSeed = 42;
        Assert.False(scroll.IsCurrent(player));
        state.ItemActionKind = ItemActionKind.RestorePartialLife;
        Assert.Null(NativeIdentifyScroll.Arm(reference, 41, state));
    }

    [Fact]
    public void DurabilityWarningsShiftAwayFromTheRightPanelWhenVerticalClearanceIsInsufficient()
    {
        var (main, left, right) = NativeHudGeometry.Calculate(960, 600);
        Assert.Equal(592, NativeHudGeometry.DurabilityStart(main, left, right, leftOpen: false, rightOpen: false));
        Assert.Equal(432, NativeHudGeometry.DurabilityStart(main, left, right, leftOpen: false, rightOpen: true));
        Assert.Equal(432, NativeHudGeometry.DurabilityStart(main, left, right, leftOpen: true, rightOpen: true));
        (main, left, right) = NativeHudGeometry.Calculate(800, 600);
        Assert.Null(NativeHudGeometry.DurabilityStart(main, left, right, leftOpen: true, rightOpen: true));
        (main, left, right) = NativeHudGeometry.Calculate(960, 720);
        Assert.Equal(592, NativeHudGeometry.DurabilityStart(main, left, right, leftOpen: false, rightOpen: true));
    }

    [Fact]
    public void WideHudOverlaysItsOwnRectanglesWithoutCroppingTheWorld()
    {
        Assert.Equal(new NativeUiRect(0, 0, 960, 600), NativeHudGeometry.Viewport(960, 600, leftOpen: true, rightOpen: true));
        Assert.Equal(new NativeUiRect(0, 0, 320, 352), NativeHudGeometry.Viewport(640, 480, leftOpen: false, rightOpen: true));
        var (main, _, _) = NativeHudGeometry.Calculate(960, 600);
        Assert.True(main.Contains(480, 520));
        Assert.False(main.Contains(80, 520));
        Assert.True(NativeHudGeometry.CoversFlaskDome(main, 267, 465));
        Assert.False(NativeHudGeometry.CoversFlaskDome(main, 480, 465));
    }

    [Fact]
    public void AutomapArrowUsesPresentedWalkingOffsetNativeLinesAndParticipantColor()
    {
        var player = new PlayerSnapshot { EntityId = 2, PositionX = 41, PositionY = 40, FacingDirection = PlayerDirection.North };
        var walking = NativeAutomapPainter.PlayerWalkOffset(player, new ClientPresentationPosition(41.25, 40));
        Assert.Equal(new MapPoint(8, 4), walking);
        var strokes = new List<NativeMapStroke>();
        var painter = new NativeAutomapPainter(strokes, 1, scale: 50);
        var center = painter.PlayerMarkerOrigin(new(100, 100), new(40, 40), new(41, 40), default, walking, default);
        Assert.Equal(new MapPoint(110, 105), center);
        Assert.Equal(new MapPoint(108, 104), painter.PlayerMarkerOrigin(new(100, 100), new(40, 40), new(41, 40), default, walking, walking));
        painter.DrawPlayerMarker(center, player.FacingDirection, NativePlayerIds.Preferred(player.EntityId));
        Assert.Equal(28, strokes.Count);
        Assert.Contains(new NativeMapStroke(new(110, 97), new(110, 97), 145), strokes);
        Assert.Contains(new NativeMapStroke(new(108, 101), new(108, 101), 145), strokes);
        Assert.Contains(new NativeMapStroke(new(108, 102), new(108, 102), 0), strokes);
        Assert.Equal(new byte[] { 153, 145, 137, 129 }, Enumerable.Range(1, 4).Select(id => NativeAutomapPainter.PlayerColor((uint)id)));
    }

    [Fact]
    public void NativeItemOutlineIgnoresOpaqueIndexZero()
    {
        // An opaque black entry at index 0 is excluded while an identical black entry at index 7 is included.
        var mask = NativeItemOutlineRaster.Mask([0, 7], [255, 255], 2, 1);
        Assert.Equal(new byte[] { 0, 0, 255, 0, 0, 255, 0, 255, 0, 0, 255, 0 }, mask);
    }

    [Theory]
    [InlineData(CastSourceKind.Ability, (int)NativeSpellColor.Skill, 160)]
    [InlineData(CastSourceKind.MemorizedSpell, (int)NativeSpellColor.Spell, 176)]
    [InlineData(CastSourceKind.ConsumableItem, (int)NativeSpellColor.Scroll, 160)]
    [InlineData(CastSourceKind.ChargedItem, (int)NativeSpellColor.Charges, 208)]
    public void SpellIconsUseNativeSourceRampsAndGrayWhenForbiddenInTown(CastSourceKind kind, int expected, int beigeBase)
    {
        var source = new AuthoritativeSpellSource("firebolt", "Firebolt", 1, 1, kind, null);
        var player = new PlayerSnapshot { LevelId = 1, NativeMana = 6 * 64 };
        var spell = new NativeUiSpellInfo(false, 6, 1, 3);
        Assert.Equal((NativeSpellColor)expected, NativeSpellIconPresentation.Color(source, player, spell));
        var translation = NativeUiSpellColor.Find(NativeUiSpellColor.Id((NativeSpellColor)expected)).Span;
        Assert.Equal(beigeBase, translation[160]);
        Assert.Equal(0, translation[255]);
        player.LevelId = 0;
        var unavailable = NativeSpellIconPresentation.Color(source, player, spell);
        Assert.Equal(NativeSpellColor.Invalid, unavailable);
        var gray = NativeUiSpellColor.Find(NativeUiSpellColor.Id(unavailable)).Span;
        Assert.Equal(240, gray[160]);
        Assert.Equal(243, gray[145]);
        Assert.Equal(0, gray[175]);
        player.LevelId = 1;
        player.NativeMana--;
        if (kind == CastSourceKind.MemorizedSpell)
            Assert.Equal(NativeSpellColor.Invalid, NativeSpellIconPresentation.Color(source, player, spell));
    }

    [Fact]
    public void SharedWorldPaletteRefreshesTheHudWithoutAnotherSnapshot()
    {
        var hud = new HudPresentation();
        Assert.True(hud.NeedsHeadlessHudUpdate());
        Assert.False(hud.NeedsHeadlessHudUpdate());
        const string selected = "levels/l3data/l3_2.pal";
        Assert.True(hud.NeedsHeadlessHudUpdate(selected));
        Assert.False(hud.NeedsHeadlessHudUpdate(selected));
        Assert.True(hud.NeedsHeadlessHudUpdate());
    }

    [Fact]
    public void DepthEvidenceRejectsGenericControlsAndAnOpenMapThatRenderedNothing()
    {
        Assert.Throws<InvalidOperationException>(() => NativeHudJourneyEvidence.Capture(false, true, true, true, true, 19));
        Assert.Throws<InvalidOperationException>(() => NativeHudJourneyEvidence.Capture(true, true, true, true, true, 0));
        Assert.Throws<InvalidOperationException>(() => NativeHudJourneyEvidence.Capture(true, true, true, true, false, 19));
        Assert.Equal(19, NativeHudJourneyEvidence.Capture(true, true, true, true, true, 19).MapDraws);
    }
}
