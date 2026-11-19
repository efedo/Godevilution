using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeSpellIconPresentation
{
    internal static NativeSpellColor Color(AuthoritativeSpellSource? source, PlayerSnapshot? player,
        NativeUiSpellInfo? data, bool spellbook = false)
    {
        if (source is null || player is null) return NativeSpellColor.Invalid;
        var spellId = source.SpellId;
        if (spellbook && source.Kind == CastSourceKind.Ability && player.AbilitySpellId == spellId)
            return NativeSpellColor.Skill; // GetSBookTrans's starting skill.
        var townAllowed = data?.TownAllowed ?? spellId is 2 or 5 or 26 or 27 or 32 or 34;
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
        var level = (long)source.Level;
        const uint noMana = 0x08000000;
        foreach (var slot in player.Equipment) {
            if (slot.State is not { StatFlag: true } state || state.Magical != 0 && !state.Identified) continue;
            if ((state.Flags & noMana) != 0) return false;
            level += state.SpellLevelAdd;
        }
        if (level <= 0) return false;
        if (data is not { } spell) return true; // A1 catalog compatibility.

        // spells.cpp GetManaAmount for the base Diablo rules.
        var extraLevels = Math.Max(0, level - 1);
        var adjustment = extraLevels * spell.ManaAdjustment;
        if (source.SpellId == 1) adjustment /= 2;
        if (source.SpellId == 32) adjustment = extraLevels * (spell.Mana / 8);
        var mana = source.SpellId is 2 or 34 ? 5 + 2L * player.CharacterLevel : spell.Mana;
        var cost = Math.Max(0, mana - adjustment) * 64;
        if (player.CharacterClassId is 1 or 3 or 4) cost -= cost / 4;
        cost = Math.Max(cost, spell.MinimumMana * 64L);
        var current = player.HasNativeMana ? player.NativeMana : player.Mana;
        return current >= cost;
    }
}
