using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf.Collections;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private readonly List<Button> nativeInventoryCells = [], nativeEquipmentButtons = [];
    private readonly PresentationChangeGate<(RepeatedField<ItemSnapshot>?, RepeatedField<int>?, int)> nativeGridChanges = new();
    private readonly PresentationChangeGate<(RepeatedField<EquippedItemSnapshot>?, bool, uint)> nativeEquipmentChanges = new();
    private NativeInventoryDrag? nativeInventoryDrag;
    private Label? nativeInventoryGold;

    private void BuildNativeInventory()
    {
        nativeInventorySheet = AddNativeBoard(nativeRightPanel!, "NativeInventorySheet", null);
        nativeInventorySheet.Draw += () => {
            DrawNativeFrame(nativeInventorySheet, NativeHudGeometry.InventorySheet(SheetPlayer?.CharacterClassId ?? 0), 0, Vector2.Zero);
            DrawClassicSlotBacks(nativeInventorySheet);
        };
        var grid = new Control { Name = "NativeInventoryGrid", MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(grid, new(0, 0, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight));
        nativeInventorySheet.AddChild(grid);
        for (var i = 0; i < InventoryColumns * VisibleInventoryRows; i++) {
            var index = i;
            var button = AddNativeItemSlot(grid, $"NativeInventoryCell{i}", NativeHudGeometry.InventoryCell(i),
                PlayerItemLocation.Inventory, (uint)i);
            button.Pressed += () => SelectOrMoveInventoryItem(index);
            button.GuiInput += input => HandleNativeInventoryPointer(button, index, input);
            nativeInventoryCells.Add(button);
        }
        for (var i = 0; i < NativeHudGeometry.Equipment.Length; i++) {
            var slot = (uint)i;
            var button = AddNativeItemSlot(nativeInventorySheet, $"NativeEquipment{i}", NativeHudGeometry.Equipment[i],
                PlayerItemLocation.Equipment, slot);
            button.Pressed += () => SelectEquipmentSlot(slot);
            nativeEquipmentButtons.Add(button);
        }
        nativeInventoryGold = NativeField(nativeInventorySheet, new(90, 183, 140, 24));
        nativeInventoryGold.Name = "NativeInventoryGold";
    }

    private Button AddNativeItemSlot(Control parent, string name, NativeUiRect bounds, PlayerItemLocation location, uint slot)
    {
        var button = new Button { Name = name, Flat = true, FocusMode = Control.FocusModeEnum.None };
        Place(button, bounds);
        parent.AddChild(button);
        button.SetDragForwarding(
            Callable.From<Vector2, Variant>(_ => BeginNativeInventoryDrag(button, location, slot)),
            Callable.From<Vector2, Variant, bool>((_, data) => CanDropNativeInventory(location, slot, data)),
            Callable.From<Vector2, Variant>((_, data) => DropNativeInventory(location, slot, data)));
        return button;
    }

    private Variant BeginNativeInventoryDrag(Button button, PlayerItemLocation location, uint slot)
    {
        // Classic lifts items with a click instead (HudPresentation.ClassicCursor.cs).
        if (!currentClientConnected || ClassicInterface || InspectingPlayer || NativeInventoryToolActive || currentPlayer is not { } player) return default;
        var index = location == PlayerItemLocation.Inventory ? inventoryLayout.Occupants[(int)slot] : (int)slot;
        if (index < 0 || NativeInventoryDrag.Begin(player, location, (uint)index) is not { } drag) return default;
        var item = location == PlayerItemLocation.Inventory ? player.Inventory[index].State
            : player.Equipment.FirstOrDefault(item => item.Slot == slot)?.State;
        ClearSelectedItem();
        nativeInventoryDrag = drag;
        if (NativeIcon(item) is { } icon)
            button.SetDragPreview(new TextureRect { Texture = icon, Size = icon.GetSize(),
                MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest });
        return Variant.From(button);
    }

    private bool CanDropNativeInventory(PlayerItemLocation location, uint slot, Variant data)
        => currentClientConnected && nativeInventorySheet?.IsVisibleInTree() == true && currentPlayer is { } player
            && data.VariantType == Variant.Type.Object && data.AsGodotObject() is Button source
            && (nativeInventoryCells.Contains(source) || nativeEquipmentButtons.Contains(source))
            && nativeInventoryDrag is { } drag && drag.CanDrop(player, location, slot,
                drag.Location == PlayerItemLocation.Inventory && drag.Slot < inventoryLayout.Anchors.Count
                    ? inventoryLayout.Anchors[(int)drag.Slot] : -1);

    private void DropNativeInventory(PlayerItemLocation location, uint slot, Variant data)
    {
        if (!CanDropNativeInventory(location, slot, data) || nativeInventoryDrag is not { } drag) return;
        nativeInventoryDrag = null;
        MoveItemRequested?.Invoke(drag.Source(), new PlayerItemReference { Location = location, Slot = slot });
    }

    private void ApplyNativeInventoryEquipment(PlayerSnapshot? player)
    {
        if (nativeInventorySheet?.IsVisibleInTree() != true) {
            nativeEquipmentChanges.ShouldUpdate(false, default);
            return;
        }
        nativeInventoryGold!.Text = player is null ? "" : $"Gold {player.Gold:N0}";
        var canUse = currentClientConnected && player is { Life: > 0 };
        if (!nativeEquipmentChanges.ShouldUpdate(true, (player?.Equipment, canUse, player?.CharacterClassId ?? 0))) return;
        for (var i = 0; i < nativeEquipmentButtons.Count; i++) {
            var button = nativeEquipmentButtons[i];
            var item = player?.Equipment.FirstOrDefault(item => item.Slot == i)?.State;
            button.Disabled = !canUse;
            button.TooltipText = Tip(item is null ? "Empty equipment slot" : DescribeItem(item));
            NativeCellIcon(button, item);
            if (itemCellIcons.TryGetValue(button, out var icon)) {
                var (x, y) = NativeInventoryRaster.BodySprite(i, (int)icon.Size.X, (int)icon.Size.Y);
                icon.Position = ClassicInterface ? new Vector2(x, y) - button.Position : (button.Size - icon.Size) / 2;
            }
        }
        ApplyTwoHandedGhost(player);
        nativeInventorySheet.QueueRedraw();
    }

    private TextureRect? twoHandedGhost;
    private (string Palette, bool Caves, byte[] Lookup)? twoHandedBlend;
    private (NativeSpriteFrame Icon, string Palette, string Sheet, int Magical, Texture2D Texture)? twoHandedCopy;

    /** DrawInv's ClxDrawBlended copy of a two-handed weapon in the right-hand slot, one pixel to the left. */
    private void ApplyTwoHandedGhost(PlayerSnapshot? player)
    {
        if ((int)NativeItemTint.RightHandSlot >= nativeEquipmentButtons.Count) return;
        var right = nativeEquipmentButtons[(int)NativeItemTint.RightHandSlot];
        if (twoHandedGhost is null) {
            twoHandedGhost = new TextureRect { Name = "TwoHandedGhost", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 1,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, Visible = false };
            right.AddChild(twoHandedGhost);
        }
        var weapon = NativeItemTint.TwoHandedGhost(player);
        var blended = ClassicInterface && weapon is not null ? BlendedTwoHandedCopy(player!, weapon) : null;
        var texture = blended ?? NativeIcon(weapon);
        twoHandedGhost.Texture = texture;
        // Debug, and an item pack without palette indices, keep the even mix.
        twoHandedGhost.Modulate = blended is null ? new Color(1, 1, 1, 0.5f) : Colors.White;
        twoHandedGhost.Visible = texture is not null && !TwoHandedGhostLifted();
        if (texture is null) return;
        twoHandedGhost.Size = texture.GetSize();
        var (x, y) = NativeInventoryRaster.GhostSprite((int)twoHandedGhost.Size.X, (int)twoHandedGhost.Size.Y);
        twoHandedGhost.Position = ClassicInterface ? new Vector2(x, y) - right.Position
            : (right.Size - twoHandedGhost.Size) / 2 - new Vector2(1, 0);
    }

    private Texture2D? BlendedTwoHandedCopy(PlayerSnapshot player, ItemStateSnapshot weapon)
    {
        if (nativeUi?.Catalog?.Palette(nativePalette) is not { Length: 768 } palette
            || !NativeItemPresentation.TryIcon(nativeItemIcons.Catalog, weapon, nativeItemIcons.Hash, nativeItemIcons.Level, out var selection))
            return null;
        var sheet = NativeHudGeometry.InventorySheet(player.CharacterClassId);
        if (twoHandedCopy is { } kept && kept.Icon == selection.Region && kept.Palette == nativePalette && kept.Sheet == sheet
            && kept.Magical == weapon.Magical) return kept.Texture;
        if (nativeItemIcons.IconIndices(selection.Region) is not { } sprite || nativeUi.SheetIndices(sheet) is not { } behind) return null;
        // LoadPaletteAndInitBlending leaves the cycling lava colours out of the Caves table.
        var caves = nativePalette.StartsWith("levels/l3data/", StringComparison.Ordinal);
        if (twoHandedBlend is not { } blend || blend.Palette != nativePalette)
            twoHandedBlend = blend = (nativePalette, caves,
                new NativeWallPaletteBlend(caves ? NativeSceneLocation.Caves : NativeSceneLocation.Cathedral, palette.Span).Indices);
        var (width, height) = (selection.Region.Width, selection.Region.Height);
        var pixels = NativeInventoryRaster.Blend(width, height, sprite, behind, weapon.Magical, blend.Lookup, palette.Span);
        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
        var texture = ImageTexture.CreateFromImage(image);
        twoHandedCopy = (selection.Region, nativePalette, sheet, weapon.Magical, texture);
        return texture;
    }

    /** InvDrawSlotBack for every occupied slot of the open inventory. */
    private void DrawClassicSlotBacks(CanvasItem canvas)
    {
        if (!ClassicInterface || SheetPlayer is not { } player) return;
        var sheet = NativeHudGeometry.InventorySheet(player.CharacterClassId);
        foreach (var (rect, magical) in NativeInventoryRaster.Backs(player, inventoryLayout.Occupants, classicCursor.HiddenPlace))
            DrawNativePart(canvas, sheet, 0, rect, new Vector2(rect.X, rect.Y), translation: NativeInventoryRaster.SlotBack(magical));
    }

    /** DrawInvBelt's slot backs, over the belt of the main panel. */
    private void DrawClassicBeltBacks(CanvasItem canvas, string panelSheet)
    {
        if (!ClassicInterface || talk.Open || SheetPlayer is not { } player) return;
        var hidden = classicCursor.HiddenPlace;
        foreach (var item in player.Belt) {
            if (item.Slot >= 8 || item.State is not { Deleted: false } state
                || hidden is { Location: PlayerItemLocation.Belt } place && place.Slot == item.Slot) continue;
            var rect = NativeInventoryRaster.BeltBack((int)item.Slot);
            DrawNativePart(canvas, panelSheet, 0, rect with { Y = rect.Y + NativeHudGeometry.PanelPadding },
                new Vector2(rect.X, rect.Y), translation: NativeInventoryRaster.SlotBack(state.Magical));
        }
    }

    /** DrawItem hangs a grid or belt sprite from its lowest cell; Debug keeps it at the top. */
    partial void PlaceNativeCellIcon(Button cell, TextureRect icon, ItemStateSnapshot? item)
    {
        if (!nativeInventoryCells.Contains(cell) && !combatBeltQuickUseButtons.Contains(cell)) return;
        icon.Position = ClassicInterface
            ? new Vector2(0, NativeInventoryRaster.CellSpriteTop((int)(item?.InventoryHeight ?? 1), (int)icon.Size.Y)) : Vector2.Zero;
    }

    private bool TwoHandedGhostLifted()
        => (int)NativeItemTint.LeftHandSlot < nativeEquipmentButtons.Count
            && ReferenceEquals(classicHiddenButton, nativeEquipmentButtons[(int)NativeItemTint.LeftHandSlot]);

    partial void InvalidateNativeInventoryIcons()
    {
        nativeGridChanges.Invalidate();
        nativeEquipmentChanges.Invalidate();
    }
}
