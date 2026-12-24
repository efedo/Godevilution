using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Classic speedbook input: the S key, Esc and the quick-spell hotkeys and wheel (spell_list.cpp, diablo.cpp). */
public partial class Main
{
    private readonly ulong[] quickSpellMasks = new ulong[NativeSpeedbook.TypeCount];
    private readonly NativeAxisRepeater speedbookRepeater = new();
    private bool speedbookHoldsPad;

    /**
     * Movement and ProcessLeftStickOrDPadGameUI: while the speedbook is open the left stick and D-pad move its cursor
     * (HotSpellMove, repeating every 200 ms) and nothing walks. When it closes, a direction still held stays latched.
     */
    private bool UpdateSpeedbookPad()
    {
        var open = hud?.SpeedbookOpen == true;
        if (open != speedbookHoldsPad) {
            speedbookHoldsPad = open;
            heldMouseWalk = false;
            if (!open) clientBindings.LatchWalk();
        }
        if (!open) return false;
        var (dx, dy) = clientBindings.PadUiDirection();
        var (x, y) = speedbookRepeater.Get(dx, dy, (long)Time.GetTicksMsec());
        if (x != 0 || y != 0) hud!.MoveNativeSpeedbookCursor(x, y);
        return true;
    }

    // DisplaySpellsKeyPressed for the key; the readied-spell button opens without closing panels.
    private void ToggleNativeSpeedbook(bool closePanels = true) => hud?.ToggleNativeSpeedbook(closePanels);

    private string? SpeedbookHotkeyName(uint spellId, CastSourceKind kind)
    {
        var slot = CurrentQuickSpells(out _).SlotOf(spellId, kind);
        return slot < 0 ? null : options.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Spell1 + slot).ToString();
    }

    /** CycleSpellHotkeys: ToggleSpell on the next valid hotkey after the readied spell's. */
    private void CycleNativeQuickSpell(bool next)
    {
        if (client?.IsConnected != true || AuthorityBlocksGameplayInput) return;
        var hotkeys = CurrentQuickSpells(out _);
        var sources = frameSpellSources.GetSources(model.Snapshot);
        NativeSpeedbook.Masks(model.Snapshot?.Players.FirstOrDefault(), sources, quickSpellMasks);
        var readied = ResolveReadiedPointerSpell(sources) ?? SelectedSpellSource(sources);
        var slot = hotkeys.Cycle(next, IsValidSpeedSpell, readied?.SpellId ?? 0, readied?.Kind ?? CastSourceKind.Unspecified);
        if (slot >= 0) hotkeys.Activate(slot, sources, quickCast: false, ReadySpellSource, static _ => { });
    }

    // IsValidSpeedSpell: the hotkey's spell is in the mask of its type.
    private bool IsValidSpeedSpell(uint spellId, CastSourceKind kind)
        => NativeSpeedbook.Type(kind) is var type && type != NativeSpellColor.Invalid
            && (quickSpellMasks[(int)type] & NativeSpeedbook.Bit(spellId)) != 0;

    // The keymapper's mouse-wheel QuickSpellPrevious/QuickSpellNext; Debug keeps the wheel for itself.
    private bool HandleNativeQuickSpellWheel(InputEventMouseButton mouse)
    {
        if (!ClassicInterface || mouse.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown)) return false;
        CycleNativeQuickSpell(mouse.ButtonIndex == MouseButton.WheelDown);
        return true;
    }

    /**
     * SDL_MOUSEWHEEL in diablo.cpp, before any control sees it: stores, the quest log and the stash scroll; Ctrl
     * zooms the automap; otherwise the wheel cycles the quick spells wherever the pointer is.
     */
    private bool HandleClassicWheel(InputEvent input)
    {
        if (!ClassicInterface || input is not InputEventMouseButton {
                Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown,
            } mouse
            || client?.IsConnected != true || NativeMenuScreenOpen || NativeScreensBlockGameplay || OptionsOpen
            || SessionMenuBlocksGameInput || sessionMenus?.Visible == true || hud is not { } view || view.NativeWheelScrollsPanel)
            return false;
        if (mouse.CtrlPressed) return view.HandleNativeMapWheel(mouse);
        return HandleNativeQuickSpellWheel(mouse);
    }
}
