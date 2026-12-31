using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal static class NativeSpellbookDetails
{
    /** spell_book.cpp SpellPages for the base game, by native SpellID; Null is the class skill. */
    internal static readonly uint[][] Pages = [
        [0, 1, 30, 31, 2, 34, 20], [32, 6, 33, 3, 7, 4, 8],
        [10, 11, 29, 12, 15, 14, 13], [18, 21, 23, 24, 36, 35, 25],
    ];

    /** The host's ID of the spell on a book row. */
    internal static uint PageSpell(int page, int row) => NativeSpellIds.ToHost(Pages[page][row]);

    internal static (NativeUiRect Icon, NativeUiRect Title, NativeUiRect Detail) Row(int row)
    {
        // spell_book.cpp: 43-pixel rows, an icon at (11, 18) and text at the two native baselines.
        var y = 12 + row * 43;
        return (new(11, y + 6, 37, 38), new(58, y + 7, 246, 16), new(58, y + 25, 246, 16));
    }

    internal static NativeUiRect Tab(int page) => new(7 + page * 76 + (page >= 2 ? 1 : 0), 320, 76, 29);

    internal static string Title(AuthoritativeSpellSource source)
    {
        if (source.Kind == CastSourceKind.Ability)
            return source.SpellId switch {
                5 => "Identify", 26 => "Item Repair", 27 => "Staff Recharge", 28 => "Trap Disarm", _ => source.DisplayName,
            };
        // The projected cast source appends its source/level in parentheses.
        var suffix = source.DisplayName.LastIndexOf(" (", StringComparison.Ordinal);
        return suffix > 0 ? source.DisplayName[..suffix] : source.DisplayName;
    }

    internal static (string Detail, string Level, string Power) Describe(AuthoritativeSpellSource source,
        PlayerSnapshot player, NativeUiSpellInfo? spell)
    {
        if (source.Kind == CastSourceKind.Ability) return ("Skill", "", "");
        if (source.Kind == CastSourceKind.ChargedItem) {
            var charges = player.Equipment.FirstOrDefault(slot => slot.Slot == source.SourceItem?.Slot)?.State?.Charges ?? 0;
            return ($"Staff ({charges} {(charges == 1 ? "charge" : "charges")})", "", "");
        }
        if (source.Kind != CastSourceKind.MemorizedSpell) return ("", "", "");
        var level = EffectiveLevel(source, player);
        var mana = spell is { } info ? $"Mana: {ManaCost(source, player, info) >> 6}" : "";
        return (mana, $"Level {level}", Power(NativeSpellIds.ToNative(source), player, level));
    }

    // By native SpellID. missiles.cpp::GetDamageAmt. These are the native book's displayed ranges, with no damage rolls.
    internal static string Power(uint spell, PlayerSnapshot player, long level)
    {
        if (level <= 0) return "Unusable";
        if (spell == 36) return "Dmg: 1/3 target hp";
        var rank = (long)player.CharacterLevel;
        var magic = (long)(player.Attributes?.Magic?.Current ?? 0);
        var fire = rank * 2 + 4;
        var guardian = rank / 2 + 1;
        var flash = Scale(rank);
        flash += flash / 2;
        var bloodStar = magic / 2 + 3 * level - magic / 8;
        var (min, max) = spell switch {
            1 => (magic / 8 + level + 1, magic / 8 + level + 10),
            2 or 34 => (Heal(rank + level + 1) - 1, Heal(rank * 4 + level * 6 + 10) - 1),
            3 => (2, 2 + rank),
            4 => (flash, flash * 2),
            6 => (fire, fire + 36),
            12 or 29 => (Scale(fire), Scale(fire + 36)),
            13 => (Scale(guardian), Scale(guardian + 9)),
            14 => (4, 4 + rank * 2),
            15 => (6 * (rank + 1), 6 * (rank + 1) + 54),
            18 => (5 * Scale((rank + 5) / 2), 5 * Scale((rank + 30) / 2)),
            20 => (3, rank + 4 + (rank + 4) / 2),
            21 => (11L, 17L),
            24 => (rank, rank * 6),
            30 => (1, 1 + magic / 4),
            31 => (rank + 9, rank + 18),
            35 => (bloodStar, bloodStar),
            _ => (-1L, -1L),
        };
        return min < 0 ? "" : $"{(spell is 2 or 34 ? "Heals" : "Damage")}: {min} - {max}";

        long Heal(long hp) => player.CharacterClassId switch {
            0 or 3 or 5 => 2 * hp,
            1 or 4 => hp + hp / 2,
            _ => hp,
        };

        long Scale(long value)
        {
            for (var i = 0L; i < level && value is >= 8 and < int.MaxValue; i++)
                value = Math.Min(int.MaxValue, value + value / 8);
            return value;
        }
    }

    internal static bool IsUsableEquipment(ItemStateSnapshot? item)
        => item is { StatFlag: true } && (item.Magical == 0 || item.Identified);

    internal static long EffectiveLevel(AuthoritativeSpellSource source, PlayerSnapshot player)
    {
        var level = (long)source.Level;
        foreach (var slot in player.Equipment)
            if (IsUsableEquipment(slot.State)) level += slot.State.SpellLevelAdd;
        return Math.Max(0, level);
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
