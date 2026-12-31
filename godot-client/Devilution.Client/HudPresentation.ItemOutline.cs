using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * ClxDrawOutline around the item under the cursor (DrawInv, DrawInvBelt, DrawStash) and around the item on the cursor
 * (DrawCursor), in GetOutlineColor's colour. The outline of an icon is cut once from its atlas mask and then kept.
 */
public partial class HudPresentation
{
    private readonly NativeHoverMaskCache<ImageTexture> itemOutlines = new();
    private TextureRect? classicItemOutline, heldItemOutline;
    private (Button? Anchor, ItemStateSnapshot? State, string Palette) shownItemOutline = (null, null, "");
    // The stash cell under the cursor and the entry that covers it, found again only when one of its inputs changes.
    private (int Cell, uint Page, object? Stash) stashHoverKey = (-1, 0, null);
    private int stashHoverEntry = -1;

    private static TextureRect NewItemOutline(string name) => new() {
        Name = name, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
    };

    /** The white outline of an item's icon, two pixels larger than it each way; null without the native item pack. */
    private ImageTexture? ItemOutline(ItemStateSnapshot item)
    {
        if (!NativeItemPresentation.TryIcon(nativeItemIcons.Catalog, item, nativeItemIcons.Hash, nativeItemIcons.Level, out var selection)
            || !nativeItemIcons.TryTexture(selection.Region.AtlasId, out var atlas)) return null;
        var icon = selection.Region;
        var id = atlas.GetRid().Id;
        if (itemOutlines.TryGet(id, icon.X, icon.Y, icon.Width, icon.Height, out var kept)) return kept;
        // ClxDrawOutline follows every opaque pixel, colour 0 included.
        if (NativeWorldAtlasTexture.Opacity(atlas)?.Outline(icon.X, icon.Y, icon.Width, icon.Height, skipColorZero: false)
            is not { } outline) return null;
        var texture = NativeWorldAtlasTexture.OutlineTexture(outline, icon.Width, icon.Height);
        itemOutlines.Add(id, icon.X, icon.Y, icon.Width, icon.Height, texture);
        return texture;
    }

    private Color ItemOutlineColor(ItemStateSnapshot item)
        => nativeUi!.PaletteColor(nativePalette, NativeItemHighlight.OutlineColor(item, checkRequirements: true));

    /** Per frame: pcursinvitem and pcursstashitem. CheckPlayerState leaves both empty while an item is on the cursor. */
    private void UpdateClassicItemOutline(PlayerSnapshot? player, Control? hovered)
    {
        Button? anchor = null;
        ItemStateSnapshot? state = null;
        var free = ClassicInterface && player is { HeldItem: null } && !classicCursor.Active;
        if (free && hovered is Button { Visible: true } button) (anchor, state) = HoveredItem(SheetPlayer ?? player!, button); // CheckInvHLight reads InspectPlayer.
        ShowItemOutline(anchor, state);
        var entry = free && ReferenceEquals(hovered, classicStashBoard) ? HoveredStashEntry(player!) : -1;
        if (entry == stashHoverEntry) return;
        stashHoverEntry = entry;
        classicStashBoard?.QueueRedraw();
    }

    private (Button? Anchor, ItemStateSnapshot? State) HoveredItem(PlayerSnapshot player, Button button)
    {
        var cell = nativeInventoryCells.IndexOf(button);
        if (cell >= 0) {
            var index = cell < inventoryLayout.Occupants.Count ? inventoryLayout.Occupants[cell] : -1;
            return index >= 0 && index < player.Inventory.Count && index < inventoryLayout.Anchors.Count
                && inventoryLayout.Anchors[index] is >= 0 and var first && first < nativeInventoryCells.Count
                ? (nativeInventoryCells[first], player.Inventory[index].State) : default;
        }
        var slot = nativeEquipmentButtons.IndexOf(button);
        if (slot >= 0) {
            var worn = NativeItemRules.At(player, NativeInvSlots.HandLeft);
            // CheckInvHLight: the right hand under a two-handed weapon highlights the weapon itself.
            if (slot == NativeInvSlots.HandRight && worn is { EquipLocation: NativeItemRules.LocTwoHand }) slot = NativeInvSlots.HandLeft;
            return (nativeEquipmentButtons[slot], NativeItemRules.At(player, slot));
        }
        var belt = combatBeltQuickUseButtons.IndexOf(button);
        if (belt >= 0)
            for (var i = 0; i < player.Belt.Count; i++)
                if (player.Belt[i].Slot == belt) return (button, player.Belt[i].State);
        return default;
    }

    private void ShowItemOutline(Button? anchor, ItemStateSnapshot? state)
    {
        if (state is not { Deleted: false }) (anchor, state) = (null, null);
        if (ReferenceEquals(shownItemOutline.Anchor, anchor) && ReferenceEquals(shownItemOutline.State, state)
            && shownItemOutline.Palette == nativePalette) return;
        shownItemOutline = (anchor, state, nativePalette);
        var texture = state is null ? null : ItemOutline(state);
        if (texture is null || anchor is null || !itemCellIcons.TryGetValue(anchor, out var icon)) {
            if (classicItemOutline is not null) classicItemOutline.Visible = false;
            return;
        }
        classicItemOutline ??= NewItemOutline("NativeItemOutline");
        if (!ReferenceEquals(classicItemOutline.GetParent(), anchor)) {
            classicItemOutline.GetParent()?.RemoveChild(classicItemOutline);
            anchor.AddChild(classicItemOutline);
        }
        // The icons stand one layer above, so the outline lies under every sprite.
        classicItemOutline.Texture = texture;
        classicItemOutline.Size = texture.GetSize();
        classicItemOutline.Position = icon.Position - Vector2.One;
        classicItemOutline.Modulate = ItemOutlineColor(state!);
        classicItemOutline.Visible = true;
    }

    private int HoveredStashEntry(PlayerSnapshot player)
    {
        var point = ClientPointer.In(classicStashBoard!);
        var cell = NativeInvSlots.StashCellUnder((int)Math.Floor(point.X), (int)Math.Floor(point.Y)) ?? -1;
        if (stashHoverKey.Cell == cell && stashHoverKey.Page == classicStashPage && ReferenceEquals(stashHoverKey.Stash, player.Stash))
            return stashHoverEntry;
        stashHoverKey = (cell, classicStashPage, player.Stash);
        return cell < 0 ? -1 : StashLayout.Build(player.Stash, classicStashPage).Occupants[cell];
    }

    /** DrawStash's outline, before the item's own sprite. */
    private void DrawStashItemOutline(CanvasItem board, ItemStateSnapshot state, Vector2 icon)
    {
        if (ItemOutline(state) is { } outline) board.DrawTexture(outline, icon - Vector2.One, ItemOutlineColor(state));
    }

    partial void OutlineHeldItem(TextureRect held, ItemStateSnapshot? item)
    {
        var texture = ClassicInterface && item is not null && held.Texture is not null ? ItemOutline(item) : null;
        if (texture is null) {
            if (heldItemOutline is not null) heldItemOutline.Visible = false;
            return;
        }
        if (heldItemOutline is null) {
            heldItemOutline = NewItemOutline("NativeHeldItemOutline");
            heldItemOutline.ShowBehindParent = true;
            heldItemOutline.Position = -Vector2.One;
            held.AddChild(heldItemOutline);
        }
        heldItemOutline.Texture = texture;
        heldItemOutline.Size = texture.GetSize();
        heldItemOutline.Modulate = ItemOutlineColor(item!);
        heldItemOutline.Visible = true;
    }
}
