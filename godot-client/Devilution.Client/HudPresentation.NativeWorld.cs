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
    private string? nativeMapFile;
    private long nextDiscoverySave;
    private WorldPresentation? nativeMapWorld;
    private readonly Dictionary<uint, MapPoint> nativeMarkerWalking = [];
    private int nativeMapDrawCount;

    internal bool NativeAutomapVisible => nativeMapCanvas?.IsVisibleInTree() == true;
    internal int NativeAutomapDrawCount => nativeMapDrawCount;
    private bool nativeGroundLabels;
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

    internal void UpdateNativeWorld(Snapshot? snapshot, WorldPresentation? world, long generation, string? mapFile,
        bool menu, bool busy, NativePointerMode pointerMode, bool menuPointer, bool menuDrawsPointer)
    {
        if (nativeUi?.Catalog is not { } catalog || nativePanel is null) return;
        AnimateClassicText();
        nativeMapWorld = world;
        if (nativeWorldGeneration != generation || nativeMapFile != mapFile) {
            nativeWorldGeneration = generation;
            if (nativeMapFile != mapFile || mapFile is null) {
                SaveNativeDiscovery();
                nativeMapFile = mapFile;
                try { nativeMap.Restore(mapFile); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                    GD.PushWarning($"Could not read native automap discovery: {error.Message}");
                }
                nextDiscoverySave = 0;
            } else {
                nativeMap.Close();
            }
            nativeMarkerWalking.Clear();
            nativeWorldSnapshot = null;
            nativeMapPlayer = null;
            nativeMapGeometry = null;
            nativeLastDialogue = null;
            nativeEventEnd = 0;
            ResetNativeTownStore();
            CloseClassicHelp();
            nativeDialogue?.Hide();
            CloseNativeGoldSplit();
            nativeService = default;
            hudChanges.Invalidate();
            HideNativeRightPanel();
        }
        if (!ReferenceEquals(nativeWorldSnapshot, snapshot)) {
            nativeWorldSnapshot = snapshot;
            var player = snapshot?.Players.FirstOrDefault();
            var geometry = player is not null ? snapshot!.LevelGeometry.FirstOrDefault(row => row.LevelId == player.LevelId) : null;
            var changed = nativeMap.Observe(geometry, player is null ? null : catalog.Automap(geometry?.NativeSetLevel?.RenderDepth ?? player.LevelId),
                player, snapshot?.Players ?? []);
            if (nativeMap.Open && (changed || !SameMarker(nativeMapPlayer, player)
                || snapshot?.Players.Count > 1)) nativeMapCanvas!.QueueRedraw();
            nativeMapGeometry = geometry;
            nativeMapPlayer = player;
        }

        nativeMapCanvas!.Visible = Visible && !menu && nativeMap.Open && nativeMap.HasMap;
        if (nativeMap.HasUnsavedDiscovery && System.Environment.TickCount64 >= nextDiscoverySave) {
            nextDiscoverySave = System.Environment.TickCount64 + 2000;
            SaveNativeDiscovery();
        }
        if (NativeAutomapVisible && snapshot is not null && nativeMapPlayer is { } viewer) {
            foreach (var player in snapshot.Players) {
                if (player.LevelId != viewer.LevelId) continue;
                var offset = MapWalkOffset(player);
                if (nativeMarkerWalking.TryGetValue(player.EntityId, out var previous) && previous == offset) continue;
                nativeMarkerWalking[player.EntityId] = offset;
                nativeMapCanvas.QueueRedraw();
            }
        }
        UpdateNativeDialogueScroll();
        UpdateNativePointer(menuPointer || !Visible, menuDrawsPointer, busy ? NativePointerMode.Busy : NativeItemTool(pointerMode));
        UpdateNativeGround(world, snapshot, menu || !Visible);
    }

    internal void FlushNativeMapForSave() => SaveNativeDiscovery();

    partial void SaveNativeDiscovery()
    {
        try { nativeMap.Save(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            GD.PushWarning($"Could not save native automap discovery: {error.Message}");
        }
    }

    private MapPoint MapWalkOffset(PlayerSnapshot player)
        => NativeAutomapPainter.PlayerWalkOffset(player, nativeMapWorld?.NativeMapPlayerPosition(player)
            ?? new ClientPresentationPosition(player.PositionX, player.PositionY));

    private static bool SameMarker(PlayerSnapshot? before, PlayerSnapshot? after)
        => before is not null && after is not null && before.LevelId == after.LevelId && before.PositionX == after.PositionX
            && before.PositionY == after.PositionY && before.FacingDirection == after.FacingDirection;

    internal bool DismissNativeHud()
    {
        if (!HasNativeHud || !Visible) return false;
        if (ClassicHelpOpen || ChatLogOpen) {
            // PressEscKey closes help and the chat log without a sound.
            CloseClassicHelp();
            CloseChatLog();
            return true;
        }
        if (NativeOwnedItemTargeting) ClearSelectedItem();
        else if (nativeGoldSplit?.Visible == true) CloseNativeGoldSplit();
        else if (nativeDialogue?.Visible == true) nativeDialogue.Hide();
        else if (nativeTownStore?.Visible == true) {
            BackNativeTownStore();
            // StoreESC plays no sound.
            if (ClassicInterface) return true;
        }
        else if (talk.Open) { ResetTalk(); return true; }
        else if (nativeMap.Open) { nativeMap.Close(); nativeMapCanvas!.Hide(); }
        else if (nativeRightPanel?.Visible == true) HideNativeRightPanel();
        else if (sidePanel!.Visible) CloseNativeSidePanel();
        else if (nativeLeftPanel!.Visible) { nativeLeftPanel.Hide(); layoutDirty = true; }
        else return false;
        InterfaceCue?.Invoke(NativeInterfaceCue.Back);
        return true;
    }

    internal void ClosePanelsForHelp()
    {
        if (!HasNativeHud) return;
        CloseNativeSpeedbook();
        TryDismissNativeDialogue();
        if (nativeTownStore?.Visible == true) DismissNativeTownStore();
        HideNativeRightPanel();
        if (sidePanel!.Visible) HideNativeSidePanel();
        if (nativeLeftPanel!.Visible) { nativeLeftPanel.Hide(); layoutDirty = true; }
    }

    internal bool NativeSpellSelectionOpen => HasNativeHud && nativeSpellbook?.IsVisibleInTree() == true;

    internal bool HandleBoundHudAction(ClientAction action, bool shift)
    {
        if (!HasNativeHud || !Visible || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return false;
        if (NativeTownStoreVisible) return true;
        if (nativeMap.Open && nativeMapPlayer is { } player) {
            var delta = action switch {
                ClientAction.StepUp => new MapPoint(-1, -1), ClientAction.StepDown => new MapPoint(1, 1),
                ClientAction.StepLeft => new MapPoint(-1, 1), ClientAction.StepRight => new MapPoint(1, -1), _ => default,
            };
            if (delta != default) {
                nativeMap.Move(delta, player.PositionX, player.PositionY);
                nativeMapCanvas!.QueueRedraw();
                return true;
            }
        }
        switch (action) {
        case ClientAction.Automap: ToggleNativeAutomap(); return true;
        case ClientAction.Character: ActivateNativePanelButton(0); return true;
        case ClientAction.Inventory: ActivateNativePanelButton(4); return true;
        case ClientAction.Spellbook: ActivateNativePanelButton(5); return true;
        case ClientAction.Speedbook:
            // Cancel an open panel first, as the native padmapper does with its shared button.
            if (!DismissNativeHud()) ActivateNativePanelButton(5);
            return true;
        case ClientAction.QuestLog: ActivateNativePanelButton(1); return true;
        case ClientAction.Chat: StartTalk(); return true;
        case ClientAction.GroundLabels: return TryToggleGroundLabels(shift);
        case ClientAction.HidePanels:
            CloseNativeSpeedbook();
            CloseChatLog();
            if (nativeMap.Open) { nativeMap.Close(); nativeMapCanvas!.Hide(); }
            if (nativeTownStore?.Visible == true) DismissNativeTownStore();
            HideNativeRightPanel();
            if (sidePanel!.Visible) CloseNativeSidePanel();
            if (nativeLeftPanel!.Visible) { nativeLeftPanel.Hide(); layoutDirty = true; }
            return true;
        default: return false;
        }
    }

    internal bool TryZoomNativeAutomapKey(InputEventKey key, int direction)
    {
        if (!NativeHudInput.ZoomsMap(nativeMapCanvas?.IsVisibleInTree() == true, key.Keycode is Key.KpAdd or Key.KpSubtract,
            GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit, key.CtrlPressed || key.MetaPressed)) return false;
        ZoomNativeAutomap(direction);
        return true;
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

    /** CycleAutomapType, for the Classic interface. */
    internal void CycleNativeAutomapType()
    {
        if (!ClassicInterface || !nativeMap.HasMap) return;
        nativeMap.CycleType();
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
        var center = new Vector2(PlayArea.GetCenter().X, nativePanel!.Position.Y / 2);
        // The minimap box lies in the screen's corner whatever panels are open.
        var minimap = nativeMap.Type == NativeAutomapType.Minimap ? NativeMinimap.Rect((int)canvas.Size.X) : (NativeUiRect?)null;
        if (minimap is { } box) {
            center = new Vector2(box.X + box.Width / 2, box.Y + box.Height / 2);
            canvas.DrawRect(ToRect(box, 1), new Color(0, 0, 0, 0.5f));
            foreach (var (line, color) in NativeMinimap.Border(box)) canvas.DrawRect(ToRect(line, 1), nativeUi!.PaletteColor(nativePalette, color));
        }
        var markerCenter = new MapPoint((int)center.X, (int)center.Y);
        var isTown = local.LevelId == 0;
        var viewCell = NativeAutomapView.WorldCell(local.PositionX, local.PositionY, isTown) + nativeMap.Pan;
        var scale = nativeMap.Scale;
        var stepX = 16 * scale / 100;
        var stepY = 8 * scale / 100;
        center.X -= ((local.PositionX & 1) - (local.PositionY & 1)) * stepX;
        center.Y -= ((local.PositionX & 1) + (local.PositionY & 1)) * stepY;
        var bounds = (minimap is { } area ? ToRect(area, 1) : PlayArea).Grow(64 * scale / 100);
        nativeMapStrokes.Clear();
        var painter = new NativeAutomapPainter(nativeMapStrokes, NativeAutomapTables.FamilyFor(local.LevelId), scale);
        var viewerWalking = MapWalkOffset(local);
        var cameraOffset = painter.ScaleWalking(new(-viewerWalking.X, -viewerWalking.Y));
        center += new Vector2(cameraOffset.X, cameraOffset.Y);
        for (var row = -2; row <= 78; row++) {
            for (var x = Math.Max(-1, row - 39); x <= Math.Min(39, row + 1); x++) {
                var y = row - x;
                var offset = NativeAutomapView.Project(x - viewCell.X, y - viewCell.Y, scale);
                var at = center + new Vector2(offset.X, offset.Y);
                if (!bounds.HasPoint(at)) continue;
                painter.DrawTile(nativeMap, new((int)at.X, (int)at.Y), new(x, y));
            }
        }
        if (nativeMapStrokes.Count > 0) nativeMapDrawCount++;
        var viewer = new MapPoint(local.PositionX, local.PositionY);
        var playerIds = NativePlayerIds.Assign(nativeWorldSnapshot!.Players.Select(player => player.EntityId));
        foreach (var player in nativeWorldSnapshot.Players) {
            if (player.LevelId != local.LevelId || player.CombatMode is PlayerCombatMode.NewLevel or PlayerCombatMode.Quit
                || player.EntityId != local.EntityId && player.HostileMode) continue;
            var origin = painter.PlayerMarkerOrigin(markerCenter, viewer, new(player.PositionX, player.PositionY),
                nativeMap.Pan, MapWalkOffset(player), viewerWalking);
            painter.DrawPlayerMarker(origin, player.FacingDirection, playerIds.GetValueOrDefault(player.EntityId));
        }

        foreach (var stroke in nativeMapStrokes) {
            var from = new Vector2(stroke.From.X, stroke.From.Y);
            var to = new Vector2(stroke.To.X, stroke.To.Y);
            if (minimap is { } clip) {
                if (NativeMinimap.Clip(stroke.From, stroke.To, clip) is not { } part) continue;
                from = new Vector2((float)part.X0, (float)part.Y0);
                to = new Vector2((float)part.X1, (float)part.Y1);
            }
            var color = nativeUi!.PaletteColor(nativePalette, stroke.Color);
            // SetHalfTransparentPixel: an even mix with the world behind.
            if (nativeMap.Type == NativeAutomapType.Transparent) color.A = 0.5f;
            if (from == to) canvas.DrawRect(new Rect2(from, Vector2.One), color);
            else canvas.DrawLine(from, to, color);
        }
        if (nativeGroundLabels || StatusPresentationStyle.ResolvePlayer(local).Contains(StatusPresentationKind.Search)) {
            foreach (var item in nativeWorldSnapshot.WorldItems) {
                if (!AuthoritativeWorldItemPresentationVisibility.IsVisible(item, local.LevelId, nativeMapGeometry,
                        local.PositionX, local.PositionY, local.LightRadius)) continue;
                var worldX = item.PositionX - (isTown ? 8 : 16) - viewCell.X * 2;
                var worldY = item.PositionY - (isTown ? 8 : 16) - viewCell.Y * 2;
                var at = center + new Vector2((worldX - worldY) * stepX, (worldX + worldY) * stepY - stepY);
                if (minimap is { } within && !within.Contains(at.X, at.Y)) continue;
                canvas.DrawRect(new Rect2(at - new Vector2(1, 1), new Vector2(3, 3)), nativeUi!.PaletteColor(nativePalette, 129));
            }
        }
        if (ClassicInterface)
            DrawClassicAutomapText(canvas, local, nativePanel!.Scale.X);
        else if (nativeFont is not null)
            canvas.DrawString(nativeFont, PlayArea.Position + new Vector2(8, 20), isTown ? "Town" : $"Level {local.LevelId}",
                HorizontalAlignment.Left, -1, 12, Colors.White);
    }

    partial void ReleaseNativeMenuCursor()
    {
        if (nativeMenuCursor) Input.SetCustomMouseCursor(null);
    }

    /** drawnByMenu: the Classic menu canvas draws ui_art/cursor in its own pixels, so no other pointer shows. */
    private void UpdateNativePointer(bool menu, bool drawnByMenu, NativePointerMode mode)
    {
        var pointer = nativePointer!;
        var system = menu && !drawnByMenu;
        if (system != nativeMenuCursor) {
            nativeMenuCursor = system;
            var texture = system ? nativeUi!.Frame("ui_art/cursor", 0, NativeUiCatalogFormat.MenuPalette) : null;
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
            var mouse = ClientPointer.In(GetViewport());
            if (pointer.Position != mouse) pointer.Position = mouse;
        }
        SetSoftwarePointer(drawnByMenu || !menu && (pointer.Visible || heldNativeIcon?.Visible == true));
    }

    private void UpdateNativeGround(WorldPresentation? world, Snapshot? snapshot, bool menu)
    {
        if (world is null) return;
        var previousLabels = nativeGroundLabels;
        var previousHover = nativeHoverItem;
        nativeGroundLabels = !menu && nativeFont is not null && nativeMapPlayer is { Life: > 0, ActiveStoreId: 0, StashOpen: false }
            && nativeDialogue?.Visible != true && GroundLabelsVisible(Input.IsKeyPressed(Key.Alt), Input.IsKeyPressed(Key.Shift));
        nativeHoverItem = null;
        var labelHover = false;
        var mouse = ClientPointer.In(GetViewport());
        var ownsPointer = !menu && nativeMapPlayer is { Life: > 0, ActiveStoreId: 0, StashOpen: false }
            && PlayArea.HasPoint(mouse) && !BlocksNativeWorldPointer(mouse);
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
                if (!PlayArea.Encloses(rect) || BlocksNativeWorldPointer(rect.GetCenter())) continue;
                nativeGround.Add(new(item.EntityId, item.PositionX, item.PositionY, rect, text, state));
                if (ownsPointer && rect.HasPoint(mouse)) {
                    nativeHoverItem = item.EntityId;
                    labelHover = true;
                }
            }
            nativeLootCanvas!.QueueRedraw();
        }
        nativeHoverItem = UpdateClassicHover(world, snapshot, ownsPointer, mouse, nativeHoverItem, labelHover);
        UpdateHoverInformation(world, ownsPointer, mouse);
        nativeLootCanvas!.Visible = nativeGroundLabels || hoverInformation is not null;
        if (nativeMap.Open && (previousLabels != nativeGroundLabels || previousHover != nativeHoverItem))
            nativeMapCanvas?.QueueRedraw();
        world.SetNativeLootOutline(nativeHoverItem, nativeGroundLabels, nativeUi!, nativePalette);
    }

    internal Vector2? NativeGroundLabelCenter(uint entityId)
    {
        if (nativeGroundLabels)
            foreach (var label in nativeGround)
                if (label.EntityId == entityId) return label.Bounds.GetCenter();
        return null;
    }

    internal NativeLootLabelHit? NativeGroundItemAt(Vector2 position)
    {
        if (!nativeGroundLabels || !PlayArea.HasPoint(position)) return null;
        foreach (var label in nativeGround)
            if (label.Bounds.HasPoint(position)) return new(new MapPoint(label.X, label.Y), label.EntityId);
        return null;
    }

    private void DrawNativeGroundLabels()
    {
        DrawHoverInformation();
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
