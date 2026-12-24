using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic speedbook (spell_list.cpp): DoSpeedBook opens it with the cursor on the readied spell, DrawSpellList
 * draws the icons by type with the hovered border, label and info text, and SetSpell readies the clicked icon.
 * The hovered text goes to the info box through SetExternalInfoBoxHover; the info box itself is drawn elsewhere.
 */
public partial class HudPresentation
{
    private const string SpeedbookIcons = "data/spelicon";
    private static readonly NativeInfoBoxText EmptySpeedbookInfo = new("", NativeUiFlags.ColorWhite, []);
    private NativeSpeedbookCanvas? nativeSpeedbook;
    private CanvasLayer? nativeSpeedbookLayer;
    // Per-open caches, so a frame draws every icon without allocating: hotkey names and widths by type and spell,
    // label widths by type and the town flag by spell. UseQuickSpell invalidates the hotkeys after F5-F8.
    private const int SpeedbookCacheSize = NativeSpeedbook.TypeCount * NativeSpeedbook.SpellCount;
    private readonly string?[] speedbookHotkeys = new string?[SpeedbookCacheSize];
    private readonly int[] speedbookHotkeyWidths = new int[SpeedbookCacheSize];
    private readonly bool[] speedbookHotkeyKnown = new bool[SpeedbookCacheSize];
    private readonly sbyte[] speedbookTownAllowed = new sbyte[NativeSpeedbook.SpellCount];
    private readonly int[] speedbookLabelWidths = new int[NativeSpeedbook.TypeCount];
    private NativeMenuPainter? speedbookPainter;
    private readonly List<NativeSpeedbookItem> speedbookItems = [];
    private readonly ulong[] speedbookMasks = new ulong[NativeSpeedbook.TypeCount];
    private (uint SpellId, NativeSpellColor Type, long Level, int Count, string? Hotkey, string Name)? speedbookInfoKey;
    private bool speedbookInfoShown;

    internal bool NativeSpeedbookOpen => nativeSpeedbook?.Visible == true;
    /** GetHotkeyName: the key bound to the quick-spell slot holding this spell and type, or null. */
    internal Func<uint, CastSourceKind, string?>? NativeSpeedbookHotkeyName { get; set; }
    /** Shift+click on the readied-spell button: no readied spell. */
    internal event Action? NativeReadiedSpellCleared;

    /** GetSpellListSelection for SetSpeedSpell: the hovered icon, the class skill always as a skill. */
    internal (uint SpellId, CastSourceKind Kind)? NativeSpeedbookSelection
    {
        get {
            if (!NativeSpeedbookOpen || currentPlayer is not { } player) return null;
            foreach (var item in speedbookItems)
                if (item.Selected)
                    return (item.SpellId, NativeSpeedbook.Kind(NativeSpeedbook.SelectionType(item, player.AbilitySpellId)));
            return null;
        }
    }

    /**
     * DisplaySpellsKeyPressed (closePanels) or the readied-spell button: DoSpeedBook when closed, else close.
     * The key also closes the character, quest, inventory and spell book panels; a store blocks both.
     */
    internal void ToggleNativeSpeedbook(bool closePanels)
    {
        if (!ClassicInterface || nativePanel is null || nativeUi is null || NativeTownStoreVisible) return;
        if (closePanels) {
            HideNativeRightPanel();
            if (nativeLeftPanel!.Visible) { nativeLeftPanel.Hide(); layoutDirty = true; }
        }
        if (NativeSpeedbookOpen) {
            CloseNativeSpeedbook();
            return;
        }
        if (nativeSpeedbook is null) {
            // Its own layer above the HUD takes the pointer before every HUD control, whatever their order.
            nativeSpeedbookLayer = new CanvasLayer { Name = "NativeSpeedbookLayer", Layer = Layer + 1 };
            AddChild(nativeSpeedbookLayer);
            nativeSpeedbook = new NativeSpeedbookCanvas {
                Name = "NativeSpeedbook", MouseFilter = Control.MouseFilterEnum.Stop,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, Visible = false,
            };
            nativeSpeedbook.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            nativeSpeedbook.Draw += DrawNativeSpeedbook;
            nativeSpeedbook.GuiInput += HandleNativeSpeedbookInput;
            nativeSpeedbookLayer.AddChild(nativeSpeedbook);
        }
        Array.Clear(speedbookHotkeyKnown);
        Array.Clear(speedbookTownAllowed);
        Array.Clear(speedbookLabelWidths);
        speedbookInfoKey = null;
        speedbookInfoShown = false;
        nativeSpeedbook.Show();

        NativeSpeedbook.Masks(currentPlayer, nativeSpellSources, speedbookMasks);
        var readied = nativeSelectedSpell;
        var (x, y) = NativeSpeedbook.Cursor(speedbookMasks, readied?.SpellId ?? 0,
            readied is null ? NativeSpellColor.Invalid : NativeSpeedbook.Type(readied.Kind));
        GetViewport().WarpMouse(nativePanel.GetGlobalTransformWithCanvas() * new Vector2(x, y));
    }

    /** GetLeftStickOrDPadGameUIHandler: while the speedbook is open the pad directions run HotSpellMove. */
    internal bool MoveNativeSpeedbookCursor(int dx, int dy)
    {
        if (!NativeSpeedbookOpen || nativePanel is null || currentPlayer is not { } player) return false;
        var panel = nativePanel.GetGlobalTransformWithCanvas();
        var mouse = panel.AffineInverse() * nativeSpeedbook!.GetLocalMousePosition();
        var (mx, my) = ((int)Math.Floor(mouse.X), (int)Math.Floor(mouse.Y));
        NativeSpeedbook.Masks(player, nativeSpellSources, speedbookMasks);
        NativeSpeedbook.Layout(speedbookMasks, mx, my, speedbookItems);
        var (x, y) = NativeSpeedbook.Move(speedbookItems, mx, my, dx, dy);
        if ((x, y) != (mx, my)) {
            GetViewport().WarpMouse(panel * new Vector2(x, y));
            nativeSpeedbook.QueueRedraw();
        }
        return true;
    }

    /** Esc, Space, help and the SetSpell click clear SpellSelectFlag. Returns whether it was open. */
    internal bool CloseNativeSpeedbook()
    {
        if (!NativeSpeedbookOpen) return false;
        nativeSpeedbook!.Hide();
        speedbookItems.Clear();
        speedbookInfoKey = null;
        speedbookInfoShown = false;
        SetExternalInfoBoxHover(null);
        return true;
    }

    /** SetSpeedSpell changed a hotkey while the speedbook is open. */
    internal void InvalidateNativeSpeedbookHotkeys() => Array.Clear(speedbookHotkeyKnown);

    /**
     * The quick-spell wheel yields to the panels that scroll with it (diablo.cpp's SDL_MOUSEWHEEL order). Help is a
     * native menu screen, which Main already excludes; Classic has no chat log.
     */
    internal bool NativeWheelScrollsPanel
        => NativeTownStoreVisible || currentPlayer is { ActiveStoreId: not 0 } or { StashOpen: true }
            || nativeQuestLog?.IsVisibleInTree() == true;

    private (string? Text, int Width) SpeedbookHotkey(NativeSpeedbookItem item, NativeUiGlyphMetrics metrics)
    {
        var index = (int)item.Type * NativeSpeedbook.SpellCount + (int)item.SpellId;
        if (!speedbookHotkeyKnown[index]) {
            var text = NativeSpeedbookHotkeyName?.Invoke(item.SpellId, NativeSpeedbook.Kind(item.Type));
            speedbookHotkeys[index] = text;
            speedbookHotkeyWidths[index] = text is null ? 0 : NativeUiTextLayout.LineWidth(text, metrics);
            speedbookHotkeyKnown[index] = true;
        }
        return (speedbookHotkeys[index], speedbookHotkeyWidths[index]);
    }

    private bool SpeedbookTownAllowed(NativeUiCatalog catalog, uint spellId)
    {
        ref var known = ref speedbookTownAllowed[spellId];
        if (known == 0)
            known = (catalog.SpellInfo(spellId)?.TownAllowed ?? spellId is 2 or 5 or 26 or 27 or 32 or 34) ? (sbyte)1 : (sbyte)-1;
        return known > 0;
    }

    private void HandleNativeSpeedbookInput(InputEvent input)
    {
        // The wheel never arrives here: Main cycles the quick spells before the GUI sees it.
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right }) return;
        // LeftMouseDown and RightMouseDown: SetSpell readies the hovered icon and always closes.
        var selection = NativeSpeedbookSelection;
        CloseNativeSpeedbook();
        if (selection is { } chosen && SpeedbookSource(chosen.SpellId, chosen.Kind) is { } source)
            NativeSpellReadied?.Invoke(source);
        nativeSpeedbook!.AcceptEvent();
    }

    private AuthoritativeSpellSource? SpeedbookSource(uint spellId, CastSourceKind kind)
    {
        foreach (var source in nativeSpellSources)
            if (source.SpellId == spellId && source.Kind == kind) return source;
        // A known spell at effective level 0 has no cast source, but native still readies it.
        return kind == CastSourceKind.MemorizedSpell
            ? AuthoritativeSpellSourceSelector.GetSpellbookSource(currentPlayer, [], spellId) : null;
    }

    private void DrawNativeSpeedbook()
    {
        if (!ClassicInterface || !Visible || currentPlayer is not { } player || nativePanel is null
            || nativeUi?.Catalog is not { } catalog) {
            CloseNativeSpeedbook();
            return;
        }
        var canvas = nativeSpeedbook!;
        speedbookPainter ??= new NativeMenuPainter(nativeUi) { InGame = true };
        var painter = speedbookPainter;
        painter.Palette = nativePalette;
        // Main-panel coordinates, as GetMainPanel().position is the origin of every speedbook position.
        var panel = nativePanel.GetGlobalTransformWithCanvas();
        canvas.DrawSetTransformMatrix(panel);
        var mouse = panel.AffineInverse() * canvas.GetLocalMousePosition();
        NativeSpeedbook.Masks(player, nativeSpellSources, speedbookMasks);
        NativeSpeedbook.Layout(speedbookMasks, (int)Math.Floor(mouse.X), (int)Math.Floor(mouse.Y), speedbookItems);

        var inTown = player.LevelId == 0;
        var frames = painter.FrameCount(SpeedbookIcons);
        var metrics = painter.Metrics(12);
        var hovered = false;
        foreach (var item in speedbookItems) {
            var level = item.Type == NativeSpellColor.Spell ? NativeSpeedbook.SpellLevel(player, item.SpellId) : 0;
            var trans = NativeSpeedbook.Trans(item.Type, inTown, SpeedbookTownAllowed(catalog, item.SpellId), level);
            var frame = NativeHudGeometry.SpellFrame(item.SpellId, frames);
            var (_, height) = painter.FrameSize(SpeedbookIcons, frame);
            painter.DrawSprite(canvas, SpeedbookIcons, frame, item.X, new NativeClxAnchor(item.X, item.Y).Top(height),
                NativeUiSpellColor.Id(trans));

            var (hotkey, hotkeyWidth) = SpeedbookHotkey(item, metrics);
            if (hotkey is not null) {
                var (hx, hy) = NativeSpeedbook.HotkeyPosition(item.X, item.Y, hotkeyWidth);
                DrawSpeedbookText(painter, canvas, hotkey, hx, hy);
            }
            if (!item.Selected || NativeSpeedbook.Label(item.Type) is not { } label) continue;

            hovered = true;
            DrawSpeedbookBorder(painter, canvas, item, NativeSpeedbook.BorderColor(item.Type, inTown));
            ref var labelWidth = ref speedbookLabelWidths[(int)item.Type];
            if (labelWidth == 0) labelWidth = NativeUiTextLayout.LineWidth(label, metrics);
            var (lx, ly) = NativeSpeedbook.LabelPosition(item, labelWidth);
            DrawSpeedbookText(painter, canvas, label, lx, ly);
            var count = item.Type switch {
                NativeSpellColor.Scroll => CountSpeedbookScrolls(item.SpellId),
                NativeSpellColor.Charges => SpeedbookStaffCharges(player),
                _ => 0,
            };
            ShowSpeedbookInfo(item, level, count, hotkey);
        }
        if (!hovered && (speedbookInfoKey is not null || !speedbookInfoShown)) {
            // DrawSpellList clears InfoString, so nothing else shows while the speedbook is open.
            speedbookInfoKey = null;
            speedbookInfoShown = true;
            SetExternalInfoBoxHover(EmptySpeedbookInfo);
        }
    }

    private void ShowSpeedbookInfo(NativeSpeedbookItem item, long level, int count, string? hotkey)
    {
        var name = SpeedbookSpellName(item.SpellId);
        var key = (item.SpellId, item.Type, level, count, hotkey, name);
        if (speedbookInfoKey == key) return;
        speedbookInfoKey = key;
        speedbookInfoShown = true;
        var info = NativeSpeedbook.Info(item.Type, item.SpellId, name, level, count, hotkey);
        SetExternalInfoBoxHover(new NativeInfoBoxText(info.Title, NativeUiFlags.ColorWhite, info.Lines));
    }

    // The right hand (slot 4) holds the staff whose charges the speedbook shows.
    private static int SpeedbookStaffCharges(PlayerSnapshot player)
    {
        foreach (var slot in player.Equipment)
            if (slot.Slot == 4) return (int)(slot.State?.Charges ?? 0);
        return 0;
    }

    // CountAvailableScrolls: inventory and belt scrolls, plus the stash while it is open, as the sources list them.
    private int CountSpeedbookScrolls(uint spellId)
    {
        var count = 0;
        foreach (var source in nativeSpellSources)
            if (source.Kind == CastSourceKind.ConsumableItem && source.SpellId == spellId) count++;
        return count;
    }

    private string SpeedbookSpellName(uint spellId)
    {
        AuthoritativeSpellSource? ability = null;
        foreach (var source in nativeSpellSources) {
            if (source.SpellId != spellId) continue;
            if (source.Kind != CastSourceKind.Ability) return NativeSpellbookDetails.Title(source);
            ability = source;
        }
        if (ability is not null) return NativeSpellbookDetails.Title(ability);
        foreach (var spell in currentPlayer!.MemorizedSpells)
            if (spell.SpellId == spellId && !string.IsNullOrWhiteSpace(spell.DisplayName)) return spell.DisplayName;
        foreach (var spell in currentPlayer.ZeroLevelMemorizedSpells)
            if (spell.SpellId == spellId && !string.IsNullOrWhiteSpace(spell.DisplayName)) return spell.DisplayName;
        return $"Spell {spellId}";
    }

    // DrawString(out, text, position, ColorWhite | Outlined): the rect runs to the surface's right edge.
    private static void DrawSpeedbookText(NativeMenuPainter painter, CanvasItem canvas, string text, int x, int y)
        => painter.DrawText(canvas, text, new NativeUiRect(x, y, NativeHudGeometry.PanelWidth - x, 0),
            NativeUiFlags.ColorWhite | NativeUiFlags.Outlined, NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight);

    // DrawLargeSpellIconBorder: UnsafeDrawBorder2px over the icon's rectangle.
    private static void DrawSpeedbookBorder(NativeMenuPainter painter, CanvasItem canvas, NativeSpeedbookItem item, int color)
    {
        var rect = item.Hover with { Y = item.Y - NativeSpeedbook.IconSize + 1 };
        painter.Fill(canvas, rect with { Height = 2 }, color);
        painter.Fill(canvas, rect with { Y = rect.Bottom - 2, Height = 2 }, color);
        painter.Fill(canvas, new NativeUiRect(rect.X, rect.Y + 2, 2, rect.Height - 4), color);
        painter.Fill(canvas, new NativeUiRect(rect.Right - 2, rect.Y + 2, 2, rect.Height - 4), color);
    }
}
