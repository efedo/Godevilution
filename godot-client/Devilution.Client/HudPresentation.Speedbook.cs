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
    private NativeMenuPainter? speedbookPainter;
    private readonly List<NativeSpeedbookItem> speedbookItems = [];
    private readonly ulong[] speedbookMasks = new ulong[NativeSpeedbook.TypeCount];
    private (uint SpellId, NativeSpellColor Type, long Level, int Count, string? Hotkey, string Name)? speedbookInfoKey;
    private bool speedbookInfoShown;

    internal bool NativeSpeedbookOpen => nativeSpeedbook?.Visible == true;
    /** GetHotkeyName: the key bound to the quick-spell slot holding this spell and type, or null. */
    internal Func<uint, CastSourceKind, string?>? NativeSpeedbookHotkeyName { get; set; }
    /** The wheel while the speedbook holds the pointer: CycleSpellHotkeys(next). */
    internal event Action<bool>? NativeQuickSpellCycleRequested;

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
            nativeSpeedbook = new NativeSpeedbookCanvas {
                Name = "NativeSpeedbook", MouseFilter = Control.MouseFilterEnum.Stop,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ZIndex = 3, Visible = false,
            };
            nativeSpeedbook.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            nativeSpeedbook.Draw += DrawNativeSpeedbook;
            nativeSpeedbook.GuiInput += HandleNativeSpeedbookInput;
            AddChild(nativeSpeedbook);
        }
        // The last child takes the pointer before every other HUD control.
        MoveChild(nativeSpeedbook, -1);
        speedbookInfoKey = null;
        speedbookInfoShown = false;
        nativeSpeedbook.Show();

        NativeSpeedbook.Masks(currentPlayer, nativeSpellSources, speedbookMasks);
        var readied = nativeSelectedSpell;
        var (x, y) = NativeSpeedbook.Cursor(speedbookMasks, readied?.SpellId ?? 0,
            readied is null ? NativeSpellColor.Invalid : NativeSpeedbook.Type(readied.Kind));
        GetViewport().WarpMouse(nativePanel.GetGlobalTransformWithCanvas() * new Vector2(x, y));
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

    private void HandleNativeSpeedbookInput(InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true } mouse) return;
        switch (mouse.ButtonIndex) {
        case MouseButton.Left or MouseButton.Right:
            // LeftMouseDown and RightMouseDown: SetSpell readies the hovered icon and always closes.
            var selection = NativeSpeedbookSelection;
            CloseNativeSpeedbook();
            if (selection is { } chosen && SpeedbookSource(chosen.SpellId, chosen.Kind) is { } source)
                NativeSpellReadied?.Invoke(source);
            break;
        case MouseButton.WheelUp or MouseButton.WheelDown:
            // The keymapper's QuickSpellPrevious/Next stay live while the speedbook is open.
            NativeQuickSpellCycleRequested?.Invoke(mouse.ButtonIndex == MouseButton.WheelDown);
            break;
        default: return;
        }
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
        if (!ClassicInterface || currentPlayer is not { } player || nativePanel is null || nativeUi?.Catalog is not { } catalog) {
            CloseNativeSpeedbook();
            return;
        }
        var canvas = nativeSpeedbook!;
        speedbookPainter ??= new NativeMenuPainter(nativeUi) { InGame = true };
        var painter = speedbookPainter;
        painter.Palette = nativePalette;
        // Main-panel coordinates, as GetMainPanel().position is the origin of every speedbook position.
        var panel = nativePanel.GetTransform();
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
            var townAllowed = catalog.SpellInfo(item.SpellId)?.TownAllowed ?? item.SpellId is 2 or 5 or 26 or 27 or 32 or 34;
            var trans = NativeSpeedbook.Trans(item.Type, inTown, townAllowed, level);
            var frame = NativeHudGeometry.SpellFrame(item.SpellId, frames);
            var (_, height) = painter.FrameSize(SpeedbookIcons, frame);
            painter.DrawSprite(canvas, SpeedbookIcons, frame, item.X, new NativeClxAnchor(item.X, item.Y).Top(height),
                NativeUiSpellColor.Id(trans));

            var hotkey = NativeSpeedbookHotkeyName?.Invoke(item.SpellId, NativeSpeedbook.Kind(item.Type));
            if (hotkey is not null) {
                var (hx, hy) = NativeSpeedbook.HotkeyPosition(item.X, item.Y, NativeUiTextLayout.LineWidth(hotkey, metrics));
                DrawSpeedbookText(painter, canvas, hotkey, hx, hy);
            }
            if (!item.Selected || NativeSpeedbook.Label(item.Type) is not { } label) continue;

            hovered = true;
            DrawSpeedbookBorder(painter, canvas, item, NativeSpeedbook.BorderColor(item.Type, inTown));
            var (lx, ly) = NativeSpeedbook.LabelPosition(item, NativeUiTextLayout.LineWidth(label, metrics));
            DrawSpeedbookText(painter, canvas, label, lx, ly);
            var count = item.Type switch {
                NativeSpellColor.Scroll => CountSpeedbookScrolls(item.SpellId),
                NativeSpellColor.Charges => (int)(player.Equipment.FirstOrDefault(slot => slot.Slot == 4)?.State?.Charges ?? 0),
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
        foreach (var spell in currentPlayer!.MemorizedSpells.Concat(currentPlayer.ZeroLevelMemorizedSpells))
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
