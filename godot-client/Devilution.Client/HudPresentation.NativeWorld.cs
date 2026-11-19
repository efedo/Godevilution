using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private Control? nativeMapCanvas, nativeLootCanvas;
    private TextureRect? nativePointer;
    private NativePointerMode? nativePointerMode;
    private string? nativeCursorPalette;
    private bool nativeMenuCursor;
    private readonly NativeAutomapView nativeMap = new();
    private readonly List<NativeMapStroke> nativeMapStrokes = [];
    private Snapshot? nativeWorldSnapshot;
    private LevelGeometrySnapshot? nativeMapGeometry;
    private PlayerSnapshot? nativeMapPlayer;
    private long nativeWorldGeneration = -1;
    private bool nativeGroundLabels;
    private bool nativeGroundLabelsToggle;
    private readonly List<NativeGroundLabel> nativeGround = [];
    private uint? nativeHoverItem;

    private readonly record struct NativeGroundLabel(uint EntityId, int X, int Y, Rect2 Bounds, string Text, ItemStateSnapshot State);

    private void InstallNativeMapAndPointer()
    {
        nativeMapCanvas = new Control { Name = "NativeAutomap", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        nativeMapCanvas.Draw += DrawNativeAutomap;
        AddChild(nativeMapCanvas);
        nativeLootCanvas = new Control { Name = "NativeGroundLabels", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        nativeLootCanvas.Draw += DrawNativeGroundLabels;
        AddChild(nativeLootCanvas);
        nativePointer = new TextureRect {
            Name = "NativePointer", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false, ZIndex = 101,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Keep,
        };
        AddChild(nativePointer);
    }

    internal void UpdateNativeWorld(Snapshot? snapshot, WorldPresentation? world, long generation,
        bool menu, bool busy, NativePointerMode pointerMode)
    {
        if (nativeUi?.Catalog is not { } catalog || nativePanel is null) return;
        if (nativeWorldGeneration != generation) {
            nativeWorldGeneration = generation;
            nativeMap.Reset();
            nativeWorldSnapshot = null;
            nativeMapPlayer = null;
            nativeMapGeometry = null;
            nativeLastDialogue = null;
            nativeEventEnd = 0;
            nativeDialogue?.Hide();
            CloseNativeGoldSplit();
        }
        if (!ReferenceEquals(nativeWorldSnapshot, snapshot)) {
            nativeWorldSnapshot = snapshot;
            var player = snapshot?.Players.FirstOrDefault();
            var geometry = player is not null ? snapshot!.LevelGeometry.FirstOrDefault(row => row.LevelId == player.LevelId) : null;
            var changed = nativeMap.Observe(geometry, player is null ? null : catalog.Automap(player.LevelId),
                player, snapshot?.Players ?? []);
            if (nativeMap.Open && (changed || !SameMarker(nativeMapPlayer, player)
                || snapshot?.Players.Count > 1)) nativeMapCanvas!.QueueRedraw();
            nativeMapGeometry = geometry;
            nativeMapPlayer = player;
        }

        nativeMapCanvas!.Visible = Visible && !menu && nativeMap.Open && nativeMap.HasMap;
        UpdateNativePointer(menu || !Visible, busy ? NativePointerMode.Busy : NativeItemTool(pointerMode));
        UpdateNativeGround(world, snapshot, menu || !Visible);
    }

    private static bool SameMarker(PlayerSnapshot? before, PlayerSnapshot? after)
        => before is not null && after is not null && before.LevelId == after.LevelId && before.PositionX == after.PositionX
            && before.PositionY == after.PositionY && before.FacingDirection == after.FacingDirection;

    internal bool HandleNativeHudKey(InputEventKey key)
    {
        if (!HasNativeHud || !Visible || key.CtrlPressed || key.MetaPressed) return false;
        if (key.Keycode == Key.Escape) {
            if (NativeOilAiming) { ClearSelectedItem(); return true; }
            if (nativeGoldSplit?.Visible == true) { CloseNativeGoldSplit(); return true; }
            if (nativeDialogue?.Visible == true) { nativeDialogue.Hide(); return true; }
            if (nativeTalkOpen) { ActivateNativePanelButton(6); return true; }
            if (nativeMap.Open) { nativeMap.Close(); nativeMapCanvas!.Hide(); return true; }
            if (sidePanel!.Visible) { sidePanel.Hide(); layoutDirty = true; return true; }
            if (nativeLeftPanel!.Visible) { nativeLeftPanel.Hide(); layoutDirty = true; return true; }
            return false;
        }
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        if (nativeMap.Open && nativeMapPlayer is { } player) {
            var delta = key.Keycode switch {
                Key.Up => new MapPoint(-1, -1), Key.Down => new MapPoint(1, 1),
                Key.Left => new MapPoint(-1, 1), Key.Right => new MapPoint(1, -1), _ => default,
            };
            if (delta != default) {
                nativeMap.Move(delta, player.PositionX, player.PositionY);
                nativeMapCanvas!.QueueRedraw();
                return true;
            }
            if (key.Keycode is Key.KpAdd or Key.KpSubtract) {
                ZoomNativeAutomap(key.Keycode == Key.KpAdd ? 1 : -1);
                return true;
            }
        }
        switch (key.Keycode) {
        case Key.Tab: ToggleNativeAutomap(); return true;
        case Key.C: ActivateNativePanelButton(0); return true;
        case Key.I: ActivateNativePanelButton(4); return true;
        case Key.B: ActivateNativePanelButton(5); return true;
        case Key.L: ActivateNativePanelButton(1); return true;
        case Key.Enter: ActivateNativePanelButton(6); return true;
        case Key.Alt when key.ShiftPressed: nativeGroundLabelsToggle = !nativeGroundLabelsToggle; return true;
        default: return false;
        }
    }

    internal bool HandleNativeMapWheel(InputEventMouseButton mouse)
    {
        if (nativeMapCanvas?.Visible != true || !PlayArea.HasPoint(mouse.Position)
            || mouse.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown)) return false;
        ZoomNativeAutomap(mouse.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
        return true;
    }

    private void ToggleNativeAutomap()
    {
        if (!nativeMap.HasMap) return;
        nativeMap.Toggle();
        nativeMapCanvas!.Visible = nativeMap.Open;
        nativeMapCanvas.QueueRedraw();
    }

    private void ZoomNativeAutomap(int direction)
    {
        nativeMap.Zoom(direction);
        nativeMapCanvas!.QueueRedraw();
    }

    private void DrawNativeAutomap()
    {
        if (nativeMapPlayer is not { } local || nativeMapCanvas is not { } canvas) return;
        var center = PlayArea.GetCenter();
        var isTown = local.LevelId == 0;
        var viewCell = NativeAutomapView.WorldCell(local.PositionX, local.PositionY, isTown) + nativeMap.Pan;
        var scale = nativeMap.Scale;
        var stepX = 16 * scale / 100;
        var stepY = 8 * scale / 100;
        center.X -= ((local.PositionX & 1) - (local.PositionY & 1)) * stepX;
        center.Y -= ((local.PositionX & 1) + (local.PositionY & 1)) * stepY;
        var bounds = PlayArea.Grow(64 * scale / 100);
        nativeMapStrokes.Clear();
        var painter = new NativeAutomapPainter(nativeMapStrokes, NativeAutomapTables.FamilyFor(local.LevelId), scale);
        for (var row = -2; row <= 78; row++) {
            for (var x = Math.Max(-1, row - 39); x <= Math.Min(39, row + 1); x++) {
                var y = row - x;
                var offset = NativeAutomapView.Project(x - viewCell.X, y - viewCell.Y, scale);
                var at = center + new Vector2(offset.X, offset.Y);
                if (!bounds.HasPoint(at)) continue;
                painter.DrawTile(nativeMap, new((int)at.X, (int)at.Y), new(x, y));
            }
        }
        foreach (var stroke in nativeMapStrokes) {
            var from = new Vector2(stroke.From.X, stroke.From.Y);
            var to = new Vector2(stroke.To.X, stroke.To.Y);
            var color = nativeUi!.PaletteColor(nativePalette, stroke.Color);
            if (from == to) canvas.DrawRect(new Rect2(from, Vector2.One), color);
            else canvas.DrawLine(from, to, color);
        }

        foreach (var player in nativeWorldSnapshot!.Players) {
            if (player.LevelId != local.LevelId || player.CombatMode is PlayerCombatMode.NewLevel or PlayerCombatMode.Quit
                || player.EntityId != local.EntityId && player.HostileMode) continue;
            var worldX = player.PositionX - (isTown ? 8 : 16) - viewCell.X * 2;
            var worldY = player.PositionY - (isTown ? 8 : 16) - viewCell.Y * 2;
            var position = center + new Vector2((worldX - worldY) * stepX, (worldX + worldY) * stepY - stepY);
            DrawNativeMapArrow(canvas, position, player, player.EntityId == local.EntityId);
        }
        if (nativeGroundLabels || StatusPresentationStyle.ResolvePlayer(local).Contains(StatusPresentationKind.Search)) {
            foreach (var item in nativeWorldSnapshot.WorldItems) {
                if (!AuthoritativeWorldItemPresentationVisibility.IsVisible(item, local.LevelId, nativeMapGeometry,
                        local.PositionX, local.PositionY, local.LightRadius)) continue;
                var worldX = item.PositionX - (isTown ? 8 : 16) - viewCell.X * 2;
                var worldY = item.PositionY - (isTown ? 8 : 16) - viewCell.Y * 2;
                var at = center + new Vector2((worldX - worldY) * stepX, (worldX + worldY) * stepY - stepY);
                canvas.DrawRect(new Rect2(at - new Vector2(1, 1), new Vector2(3, 3)), nativeUi!.PaletteColor(nativePalette, 129));
            }
        }
        if (nativeFont is not null)
            canvas.DrawString(nativeFont, PlayArea.Position + new Vector2(8, 20), isTown ? "Town" : $"Level {local.LevelId}",
                HorizontalAlignment.Left, -1, 12, Colors.White);
    }

    private void DrawNativeMapArrow(CanvasItem canvas, Vector2 position, PlayerSnapshot player, bool local)
    {
        var direction = player.FacingDirection switch {
            PlayerDirection.SouthWest => new Vector2(-2, 1), PlayerDirection.West => Vector2.Left,
            PlayerDirection.NorthWest => new Vector2(-2, -1), PlayerDirection.North => Vector2.Up,
            PlayerDirection.NorthEast => new Vector2(2, -1), PlayerDirection.East => Vector2.Right,
            PlayerDirection.SouthEast => new Vector2(2, 1), _ => Vector2.Down,
        };
        var length = Math.Max(2, nativeMap.Scale * 8 / 100);
        var forward = direction.Normalized() * length;
        var flank = new Vector2(-forward.Y, forward.X) / 2;
        var tip = position + forward;
        var index = local ? 153 : (player.EntityId % 4) switch { 0 => 153, 1 => 145, 2 => 137, _ => 129 };
        var color = nativeUi!.PaletteColor(nativePalette, index);
        canvas.DrawLine(position - forward, tip, color);
        canvas.DrawLine(tip, position + flank, color);
        canvas.DrawLine(tip, position - flank, color);
    }

    partial void ReleaseNativeMenuCursor()
    {
        if (nativeMenuCursor) Input.SetCustomMouseCursor(null);
    }

    private void UpdateNativePointer(bool menu, NativePointerMode mode)
    {
        var pointer = nativePointer!;
        if (menu != nativeMenuCursor) {
            nativeMenuCursor = menu;
            var texture = menu ? nativeUi!.Frame("ui_art/cursor", 0, NativeUiCatalogFormat.MenuPalette) : null;
            Input.SetCustomMouseCursor(texture);
            nativePointerMode = null;
        }
        if (nativePointerMode != mode || nativeCursorPalette != nativePalette) {
            nativeCursorPalette = nativePalette;
            nativePointerMode = mode;
            var sprite = NativeCursorSelection.Sprite(mode);
            pointer.Texture = sprite is { } source ? nativeUi!.Frame(source.Sheet, source.Frame, nativePalette) : null;
            pointer.Size = pointer.Texture?.GetSize() ?? Vector2.Zero;
        }
        pointer.Visible = !menu && heldNativeIcon?.Visible != true && pointer.Texture is not null;
        if (pointer.Visible) {
            var mouse = GetViewport().GetMousePosition();
            if (pointer.Position != mouse) pointer.Position = mouse;
        }
        SetSoftwarePointer(!menu && (pointer.Visible || heldNativeIcon?.Visible == true));
    }

    private void UpdateNativeGround(WorldPresentation? world, Snapshot? snapshot, bool menu)
    {
        if (world is null) return;
        var previousLabels = nativeGroundLabels;
        var previousHover = nativeHoverItem;
        nativeGroundLabels = !menu && nativeFont is not null && nativeMapPlayer is { Life: > 0, ActiveStoreId: 0, StashOpen: false }
            && nativeDialogue?.Visible != true && (nativeGroundLabelsToggle != Input.IsKeyPressed(Key.Alt));
        nativeHoverItem = null;
        var mouse = GetViewport().GetMousePosition();
        var ownsPointer = !menu && nativeMapPlayer is { Life: > 0, ActiveStoreId: 0, StashOpen: false }
            && PlayArea.HasPoint(mouse) && nativeDialogue?.Visible != true;
        nativeGround.Clear();
        if (ownsPointer && snapshot is { WorldItems.Count: > 0 }) {
            var tile = world.ScreenToTile(mouse);
            nativeHoverItem = world.NativeLootAt(tile, nativeMapPlayer!, nativeMapGeometry);
        }
        if (nativeGroundLabels && snapshot is not null && nativeMapPlayer is { } player && nativeUi!.Catalog is { } catalog) {
            foreach (var item in snapshot.WorldItems) {
                if (item.State is not { } state || !AuthoritativeWorldItemPresentationVisibility.IsVisible(item, player.LevelId,
                        nativeMapGeometry, player.PositionX, player.PositionY, player.LightRadius)) continue;
                var anchor = world.ScreenPositionForTile(item.PositionX, item.PositionY);
                if (!PlayArea.HasPoint(anchor)) continue;
                var text = ItemPresentationStyle.Resolve(state) == Protocol.ItemPresentationKind.Gold
                    ? $"{state.Value:N0} gold" : ItemPresentationStyle.ResolveName(state);
                if (text.Length == 0) continue;
                var width = NativeUiTextMetrics.Measure(catalog, text, 12) + 4;
                var position = new Vector2(Mathf.Clamp(anchor.X - width / 2f, PlayArea.Position.X,
                    Math.Max(PlayArea.Position.X, PlayArea.End.X - width)), anchor.Y - 32 - 13);
                var rect = new Rect2(position, new Vector2(width, 13));
                for (var i = 0; i < nativeGround.Count; i++)
                    if (rect.Grow(2).Intersects(nativeGround[i].Bounds)) {
                        rect.Position = new Vector2(rect.Position.X, nativeGround[i].Bounds.Position.Y - 15);
                        i = -1;
                    }
                if (!PlayArea.Encloses(rect)) continue;
                nativeGround.Add(new(item.EntityId, item.PositionX, item.PositionY, rect, text, state));
                if (ownsPointer && rect.HasPoint(mouse)) nativeHoverItem = item.EntityId;
            }
            nativeLootCanvas!.QueueRedraw();
        }
        nativeLootCanvas!.Visible = nativeGroundLabels;
        if (nativeMap.Open && (previousLabels != nativeGroundLabels || previousHover != nativeHoverItem))
            nativeMapCanvas?.QueueRedraw();
        world.SetNativeLootOutline(nativeHoverItem, nativeGroundLabels, nativeUi!, nativePalette);
    }

    internal Vector2I? NativeGroundTileAt(Vector2 position)
    {
        if (!nativeGroundLabels || !PlayArea.HasPoint(position)) return null;
        foreach (var label in nativeGround)
            if (label.Bounds.HasPoint(position)) return new(label.X, label.Y);
        return null;
    }

    private void DrawNativeGroundLabels()
    {
        foreach (var label in nativeGround) {
            var color = highContrastToggle.ButtonPressed ? Colors.White
                : nativeUi!.PaletteColor(nativePalette, NativeItemHighlight.ColorIndex(label.State));
            nativeLootCanvas!.DrawRect(label.Bounds, label.EntityId == nativeHoverItem
                ? nativeUi!.PaletteColor(nativePalette, 134) : new Color(0, 0, 0, 0.55f));
            nativeLootCanvas.DrawString(nativeFont!, label.Bounds.Position + new Vector2(2, 10), label.Text,
                HorizontalAlignment.Left, -1, 12, color);
        }
    }
}
