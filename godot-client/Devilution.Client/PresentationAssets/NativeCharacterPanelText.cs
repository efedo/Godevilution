using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** One DrawChr value: its text, the field's inner rectangle and the native colour. */
internal readonly record struct NativeCharacterValue(string Text, NativeUiRect Rect, NativeUiFlags Color)
{
    internal NativeUiFlags Flags => NativeUiFlags.KerningFitSpacing | NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | Color;
}

/** The value column of panelEntries in ui/panel/charpanel.cpp with its GetXxxColor rules (Diablo classes only). */
internal static class NativeCharacterPanelText
{
    private const uint NoManaFlag = 1u << 27;
    private const int PaddingSide = 5, PaddingTop = 3, InnerHeight = 24 - 3 - 3;
    // attributes.tsv maxStr, maxMag, maxDex and maxVit for the Warrior, Rogue and Sorcerer.
    private static readonly int[][] MaximumAttributes = [[250, 50, 60, 100], [55, 70, 250, 80], [45, 250, 85, 80]];
    private static readonly int[] AttributeRows = [135, 163, 191, 219];

    private static NativeCharacterValue Field(int x, int y, int length, string text, NativeUiFlags color)
        => new(text, new NativeUiRect(x + PaddingSide, y + PaddingTop, length - PaddingSide * 2, InnerHeight), color);

    /** Points left below the class maximum, or none for a class without a table. */
    private static int Room(PlayerSnapshot player, int attribute)
    {
        var cls = player.CharacterClassId;
        if (cls >= MaximumAttributes.Length) return int.MaxValue / 8;
        var value = attribute switch {
            0 => player.Attributes?.Strength, 1 => player.Attributes?.Magic, 2 => player.Attributes?.Dexterity, _ => player.Attributes?.Vitality,
        };
        return MaximumAttributes[cls][attribute] - (value?.Base ?? 0);
    }

    /** CapStatPointsToAdd; DrawStatButtons shows a button only while this is positive. */
    internal static int SpendablePoints(PlayerSnapshot player, int attribute)
        => Math.Max(0, Math.Min((int)player.StatPoints, Room(player, attribute)));

    /** _pStatPts is never shown above calculateStatDifference. */
    internal static int ShownPoints(PlayerSnapshot player)
    {
        var room = 0;
        for (var i = 0; i < 4; i++) room += Room(player, i);
        return Math.Max(0, Math.Min((int)player.StatPoints, room));
    }

    /** GetValueColor. */
    internal static NativeUiFlags ValueColor(int value) => value > 0 ? NativeUiFlags.ColorBlue : value < 0 ? NativeUiFlags.ColorRed : NativeUiFlags.ColorWhite;

    /** GetResistInfo's colour; the value is already clamped to [0, MaxResistance]. */
    internal static NativeUiFlags ResistColor(int resist) => resist == 0 ? NativeUiFlags.ColorWhite : resist < 0 ? NativeUiFlags.ColorRed
        : resist >= NativeInfoBox.MaxResistance ? NativeUiFlags.ColorWhitegold : NativeUiFlags.ColorBlue;

    /** GetBaseStatColor: white-gold once the base reaches the class maximum. */
    internal static NativeUiFlags BaseStatColor(int characterClass, int attribute, int value)
        => (uint)characterClass < MaximumAttributes.Length && value == MaximumAttributes[characterClass][attribute]
            ? NativeUiFlags.ColorWhitegold : NativeUiFlags.ColorWhite;

    /** GetCurrentStatColor: blue above the base, red below it. */
    internal static NativeUiFlags CurrentStatColor(int current, int baseValue)
        => current > baseValue ? NativeUiFlags.ColorBlue : current < baseValue ? NativeUiFlags.ColorRed : NativeUiFlags.ColorWhite;

    /** _pIBonusAC, _pIBonusToHit and damageBonuses.percent from CalcPlrItemVals. */
    internal static (int Armor, int ToHit, int Damage) Bonuses(PlayerSnapshot player)
    {
        int armor = 0, hit = 0, damage = 0;
        foreach (var gear in player.Equipment) {
            if (gear.State is not { StatFlag: true } item || item.Magical != 0 && !item.Identified) continue;
            armor += item.PlusArmorClass;
            hit += item.PlusToHit;
            damage += item.PlusDamage;
        }
        return (armor, hit, damage);
    }

    /** ItemSpecialEffect::NoMana in _pIFlags, gathered as CalcPlrItemVals gathers item flags. */
    internal static bool NoMana(PlayerSnapshot player)
        => player.Equipment.Any(gear => gear.State is { StatFlag: true } item && (item.Magical == 0 || item.Identified)
            && (item.Flags & NoManaFlag) != 0);

    internal static IReadOnlyList<NativeCharacterValue> Values(PlayerSnapshot player, string className, ulong? nextExperience)
    {
        var stats = NativeCharacterSheetStats.From(player);
        var bonus = Bonuses(player);
        var cls = (int)player.CharacterClassId;
        var values = new List<NativeCharacterValue> {
            Field(9, 14, 150, player.CharacterName, NativeUiFlags.ColorWhite),
            Field(161, 14, 149, className, NativeUiFlags.ColorWhite),
            Field(57, 52, 57, player.CharacterLevel.ToString(), NativeUiFlags.ColorWhite),
            Field(211, 52, 99, NativeInfoBox.FormatInteger(player.Experience), NativeUiFlags.ColorWhite),
            player.CharacterLevel >= 50 || nextExperience is null
                ? Field(211, 80, 99, "None", NativeUiFlags.ColorWhitegold)
                : Field(211, 80, 99, NativeInfoBox.FormatInteger((long)nextExperience.Value), NativeUiFlags.ColorWhite),
        };
        var attributes = new[] { player.Attributes?.Strength, player.Attributes?.Magic, player.Attributes?.Dexterity, player.Attributes?.Vitality };
        for (var i = 0; i < attributes.Length; i++) {
            int baseValue = attributes[i]?.Base ?? 0, current = attributes[i]?.Current ?? 0;
            values.Add(Field(88, AttributeRows[i], 45, baseValue.ToString(), BaseStatColor(cls, i, baseValue)));
            values.Add(Field(135, AttributeRows[i], 45, current.ToString(), CurrentStatColor(current, baseValue)));
        }
        values.Add(Field(88, 248, 45, ShownPoints(player) is > 0 and var points ? points.ToString() : "", NativeUiFlags.ColorRed));
        values.Add(Field(211, 127, 99, NativeInfoBox.FormatInteger(player.Gold), NativeUiFlags.ColorWhite));
        values.Add(Field(253, 163, 57, stats.Armor.ToString(), ValueColor(bonus.Armor)));
        values.Add(Field(253, 191, 57, $"{stats.Hit}%", ValueColor(bonus.ToHit)));
        values.Add(Field(253, 219, 57, $"{stats.MinimumDamage}-{stats.MaximumDamage}", ValueColor(bonus.Damage)));
        // GetMaxHealthColor and GetMaxManaColor; a zero base is a legacy snapshot without the base maximum.
        var lifeBase = player.BaseLifeMaximum != 0 ? player.BaseLifeMaximum : player.LifeMaximum;
        var lifeColor = player.LifeMaximum > lifeBase ? NativeUiFlags.ColorBlue : NativeUiFlags.ColorWhite;
        values.Add(Field(88, 284, 45, (player.LifeMaximum >> 6).ToString(), lifeColor));
        values.Add(Field(135, 284, 45, (Math.Max(player.Life, 0) >> 6).ToString(),
            player.Life != player.LifeMaximum ? NativeUiFlags.ColorRed : lifeColor));
        var manaMaximum = player.HasNativeManaMaximum ? player.NativeManaMaximum : player.ManaMaximum;
        var mana = player.HasNativeMana ? player.NativeMana : player.Mana;
        var manaBase = player.BaseManaMaximum != 0 ? player.BaseManaMaximum : manaMaximum;
        var noMana = NoMana(player);
        var manaColor = noMana ? NativeUiFlags.ColorRed : manaMaximum > manaBase ? NativeUiFlags.ColorBlue : NativeUiFlags.ColorWhite;
        values.Add(Field(88, 312, 45, (noMana ? 0 : manaMaximum >> 6).ToString(), manaColor));
        // hasNoMana: (mana >> 6) <= 0 shows 0.
        values.Add(Field(135, 312, 45, (noMana || mana >> 6 <= 0 ? 0 : mana >> 6).ToString(),
            mana != manaMaximum ? NativeUiFlags.ColorRed : manaColor));
        values.Add(Field(253, 256, 57, $"{stats.MagicResistance}%", ResistColor(stats.MagicResistance)));
        values.Add(Field(253, 284, 57, $"{stats.FireResistance}%", ResistColor(stats.FireResistance)));
        values.Add(Field(253, 313, 57, $"{stats.LightningResistance}%", ResistColor(stats.LightningResistance)));
        return values;
    }
}
