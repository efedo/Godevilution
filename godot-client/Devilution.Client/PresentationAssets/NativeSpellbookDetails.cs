using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeSpellbookDetails
{
    internal static (NativeUiRect Icon, NativeUiRect Title, NativeUiRect Detail) Row(int row)
    {
        // spell_book.cpp: 43-pixel rows, an icon at (11, 18) and text at the two native baselines.
        var y = 12 + row * 43;
        return (new(11, y + 6, 37, 38), new(50, y + 7, 251, 16), new(50, y + 25, 251, 16));
    }

    internal static NativeUiRect Tab(int page) => new(7 + page * 76 + (page >= 2 ? 1 : 0), 320, 76, 29);

    internal static string Title(AuthoritativeSpellSource source)
    {
        // The projected cast source appends its source/level in parentheses.
        var suffix = source.DisplayName.LastIndexOf(" (", StringComparison.Ordinal);
        return suffix > 0 ? source.DisplayName[..suffix] : source.DisplayName;
    }

    internal static string Describe(AuthoritativeSpellSource source, PlayerSnapshot player, NativeUiSpellInfo? spell)
        => source.Kind switch {
            CastSourceKind.Ability => "Skill",
            CastSourceKind.ChargedItem => $"Staff ({player.Equipment.FirstOrDefault(slot => slot.Slot == source.SourceItem?.Slot)?.State?.Charges ?? 0} charges)",
            CastSourceKind.MemorizedSpell when spell is { } info => $"Level {EffectiveLevel(source, player)}   Mana {ManaCost(source, player, info) >> 6}",
            CastSourceKind.MemorizedSpell => $"Level {EffectiveLevel(source, player)}",
            _ => "",
        };

    internal static bool IsUsableEquipment(ItemStateSnapshot? item)
        => item is { StatFlag: true } && (item.Magical == 0 || item.Identified);

    internal static long EffectiveLevel(AuthoritativeSpellSource source, PlayerSnapshot player)
    {
        var level = (long)source.Level;
        foreach (var slot in player.Equipment)
            if (IsUsableEquipment(slot.State)) level += slot.State.SpellLevelAdd;
        return level;
    }

    // spells.cpp::GetManaAmount, in native Q6 so the icon and the displayed cost use the same calculation.
    internal static long ManaCost(AuthoritativeSpellSource source, PlayerSnapshot player, NativeUiSpellInfo spell)
    {
        var extraLevels = Math.Max(0, EffectiveLevel(source, player) - 1);
        var adjustment = extraLevels * spell.ManaAdjustment;
        if (source.SpellId == 1) adjustment /= 2;
        if (source.SpellId == 32) adjustment = extraLevels * (spell.Mana / 8);
        var mana = source.SpellId is 2 or 34 ? 5 + 2L * player.CharacterLevel : spell.Mana;
        var cost = Math.Max(0, mana - adjustment) * 64;
        if (player.CharacterClassId is 1 or 3 or 4) cost -= cost / 4;
        return Math.Max(cost, spell.MinimumMana * 64L);
    }
}
