using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Classic speedbook input: the S key, Esc and the quick-spell hotkeys and wheel (spell_list.cpp, diablo.cpp). */
public partial class Main
{
    private readonly ulong[] quickSpellMasks = new ulong[NativeSpeedbook.TypeCount];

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
        var readied = ResolveReadiedPointerSpell(sources) ?? AuthoritativeSpellSourceSelector.Select(sources, selectedSpellSourceKey);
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
}
