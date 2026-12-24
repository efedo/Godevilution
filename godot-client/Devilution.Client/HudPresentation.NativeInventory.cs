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
        nativeInventorySheet.Draw += () => DrawNativeFrame(nativeInventorySheet,
            NativeHudGeometry.InventorySheet(currentPlayer?.CharacterClassId ?? 0), 0, Vector2.Zero);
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
        if (!currentClientConnected || ClassicInterface || NativeInventoryToolActive || currentPlayer is not { } player) return default;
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
            if (itemCellIcons.TryGetValue(button, out var icon))
                icon.Position = (button.Size - icon.Size) / 2;
        }
        ApplyTwoHandedGhost(player);
        nativeInventorySheet.QueueRedraw();
    }

    private TextureRect? twoHandedGhost;

    /** DrawInv's ClxDrawBlended copy of a two-handed weapon in the right-hand slot, one pixel to the left. */
    private void ApplyTwoHandedGhost(PlayerSnapshot? player)
    {
        if ((int)NativeItemTint.RightHandSlot >= nativeEquipmentButtons.Count) return;
        var right = nativeEquipmentButtons[(int)NativeItemTint.RightHandSlot];
        if (twoHandedGhost is null) {
            twoHandedGhost = new TextureRect { Name = "TwoHandedGhost", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 1,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, Modulate = new Color(1, 1, 1, 0.5f), Visible = false };
            right.AddChild(twoHandedGhost);
        }
        var texture = NativeIcon(NativeItemTint.TwoHandedGhost(player));
        twoHandedGhost.Texture = texture;
        twoHandedGhost.Visible = texture is not null && !TwoHandedGhostLifted();
        if (texture is not null) {
            twoHandedGhost.Size = texture.GetSize();
            twoHandedGhost.Position = (right.Size - twoHandedGhost.Size) / 2 - new Vector2(1, 0);
        }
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
