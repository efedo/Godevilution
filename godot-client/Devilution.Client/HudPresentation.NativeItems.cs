using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private readonly NativeSpriteAssets nativeItemIcons = new("GODEVILUTION_NATIVE_ITEM_PACK", "items");
    private readonly Dictionary<Button, TextureRect> itemCellIcons = [];
    private TextureRect? heldNativeIcon;
    private ItemStateSnapshot? heldNativeState;
    private bool heldNativeNeedsRefresh = true;
    private bool hidItemPointer;
    private bool nativePointerManaged;
    private bool nativeHideHeldCursor;
    internal string? NativeItemIconFailure { get; private set; }
    private (string? Hash, uint Level)? nativeItemIconBinding;
    private void BindNativeItemIcons(string? hash, uint level)
    {
        if (nativeItemIconBinding == (hash, level)) return;
        nativeItemIconBinding = (hash, level); nativeItemIcons.Bind(hash, level);
        inventoryChanges.Invalidate(); InvalidateNativeInventoryIcons(); beltChanges.Invalidate(); equipmentChanges.Invalidate();
        storeChanges.Invalidate(); stashChanges.Invalidate(); quickBeltChanges.Invalidate();
        heldNativeNeedsRefresh = true;
    }
    partial void InvalidateNativeInventoryIcons();

    private void UpdateNativeHeldPosition()
    {
        if (heldNativeIcon is { Visible: true }) {
            var offset = NativeItemPresentation.CursorOffset((int)heldNativeIcon.Size.X, (int)heldNativeIcon.Size.Y);
            var mouse = ClientPointer.In(GetViewport()) + new Vector2(offset.X, offset.Y);
            if (heldNativeIcon.Position != mouse) heldNativeIcon.Position = mouse;
        }
    }
    private Texture2D? NativeIcon(ItemStateSnapshot? item)
    {
        if (item is null) return null;
        var texture = NativeItemPresentation.TryIcon(nativeItemIcons.Catalog, item, nativeItemIcons.Hash, nativeItemIcons.Level, out var selection)
            ? nativeItemIcons.Icon(selection.Region) : null;
        // Automatic Caves/Hell evidence includes HUD icons; earlier journeys retain their explicit opt-in.
        if (texture is null && (System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART") == "1"
            || NativeDungeonArtScope.RequiresCompleteEvidence(nativeItemIcons.Level)))
            NativeItemIconFailure ??= $"Native item icon fallback: cursor {(item.HasNativeCursorGraphic ? item.NativeCursorGraphic : -1)}; {nativeItemIcons.Diagnostic}";
        return texture;
    }
    /** DrawItem: an unusable item (no StatFlag) through the infravision translation, otherwise the plain icon. */
    private Texture2D? NativeDrawnIcon(ItemStateSnapshot? item)
    {
        var texture = NativeIcon(item);
        if (item is { StatFlag: false } && texture is not null) TintUnusableIcon(item, ref texture);
        return texture;
    }

    partial void TintUnusableIcon(ItemStateSnapshot item, ref Texture2D? texture);

    private void NativeCellIcon(Button cell, ItemStateSnapshot? item)
    {
        if (!itemCellIcons.TryGetValue(cell, out var icon)) {
            icon = new TextureRect { MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 1, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            cell.AddChild(icon); itemCellIcons.Add(cell, icon);
        }
        var texture = NativeDrawnIcon(item);
        if (icon.Texture != texture) icon.Texture = texture;
        icon.Visible = texture is not null;
        if (texture is null) return;
        icon.Size = texture.GetSize();
        PlaceNativeCellIcon(cell, icon, item);
    }

    partial void PlaceNativeCellIcon(Button cell, TextureRect icon, ItemStateSnapshot? item);
    private void ApplyNativeHeldItem(PlayerSnapshot? player)
    {
        if (heldNativeIcon is null) {
            heldNativeIcon = new TextureRect { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 100,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Keep };
            AddChild(heldNativeIcon);
        }
        // Classic carries its own cursor item; the server's cursor item (split gold, floor pickups) still wins.
        var item = ClassicInterface ? ObserveClassicCursor(player) ?? player?.HeldItem?.State
            : NativeItemPresentation.HeldIconState(player, selectedItemReference);
        if (heldNativeNeedsRefresh || !ReferenceEquals(heldNativeState, item)) {
            heldNativeNeedsRefresh = false; heldNativeState = item; heldNativeIcon.Texture = NativeDrawnIcon(item);
            if (heldNativeIcon.Texture is { } texture) heldNativeIcon.Size = texture.GetSize();
            OutlineHeldItem(heldNativeIcon, item);
        }
        heldNativeIcon.Visible = heldNativeIcon.Texture is not null && !nativeHideHeldCursor;
        if (!nativePointerManaged) SetSoftwarePointer(heldNativeIcon.Visible);
        UpdateNativeHeldPosition();
    }

    /** DrawCursor's outline around the carried item. */
    partial void OutlineHeldItem(TextureRect held, ItemStateSnapshot? item);

    private void SetSoftwarePointer(bool softwareVisible)
    {
        var mode = Input.MouseMode;
        if (softwareVisible && mode is Input.MouseModeEnum.Visible or Input.MouseModeEnum.Confined) {
            Input.MouseMode = mode == Input.MouseModeEnum.Confined ? Input.MouseModeEnum.ConfinedHidden : Input.MouseModeEnum.Hidden;
            hidItemPointer = true;
        } else if (!softwareVisible && hidItemPointer) {
            if (mode == Input.MouseModeEnum.Hidden) Input.MouseMode = Input.MouseModeEnum.Visible;
            if (mode == Input.MouseModeEnum.ConfinedHidden) Input.MouseMode = Input.MouseModeEnum.Confined;
            hidItemPointer = false;
        }
    }

    partial void ReleaseNativeMenuCursor();
    partial void SaveNativeDiscovery();

    public override void _ExitTree()
    {
        SetSoftwarePointer(false);
        ReleaseNativeMenuCursor();
        SaveNativeDiscovery();
    }
}
