using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeSpellIconPresentation
{
    /** GetSpellIconFrame; the empty icon without a spell. */
    internal static int Frame(AuthoritativeSpellSource? source, int count)
        => NativeHudGeometry.SpellFrame(source is null ? 0 : NativeSpellIds.ToNative(source), count);

    internal static NativeSpellColor Color(AuthoritativeSpellSource? source, PlayerSnapshot? player,
        NativeUiSpellInfo? data, bool spellbook = false)
    {
        if (source is null || player is null) return NativeSpellColor.Invalid;
        var spellId = source.SpellId;
        if (spellbook && source.Kind == CastSourceKind.Ability && player.AbilitySpellId == spellId)
            return NativeSpellColor.Skill; // GetSBookTrans's starting skill.
        var townAllowed = data?.TownAllowed ?? NativeSpellIds.ToNative(source) is 2 or 5 or 26 or 27 or 32 or 34;
        if (player.LevelId == 0 && !townAllowed) return NativeSpellColor.Invalid;
        if (source.Kind == CastSourceKind.MemorizedSpell && !HasMana(source, player, data))
            return NativeSpellColor.Invalid;
        return source.Kind switch {
            CastSourceKind.Ability => NativeSpellColor.Skill,
            CastSourceKind.ChargedItem => NativeSpellColor.Charges,
            CastSourceKind.ConsumableItem => NativeSpellColor.Scroll,
            CastSourceKind.MemorizedSpell => NativeSpellColor.Spell,
            _ => NativeSpellColor.Invalid,
        };
    }

    private static bool HasMana(AuthoritativeSpellSource source, PlayerSnapshot player, NativeUiSpellInfo? data)
    {
        if (NativeSpellbookDetails.EffectiveLevel(source, player) <= 0
            || player.Equipment.Any(slot => NativeSpellbookDetails.IsUsableEquipment(slot.State)
                && (slot.State.Flags & 0x08000000) != 0)) return false;
        var current = player.HasNativeMana ? player.NativeMana : player.Mana;
        return data is not { } spell || current >= NativeSpellbookDetails.ManaCost(source, player, spell);
    }
}
