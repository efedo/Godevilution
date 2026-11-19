using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Vanilla values displayed by charpanel.cpp, from CalcPlrItemVals and the admitted attributes. */
internal readonly record struct NativeCharacterSheetStats(int Armor, int Hit, int MinimumDamage, int MaximumDamage,
    int MagicResistance, int FireResistance, int LightningResistance)
{
    internal static NativeCharacterSheetStats From(PlayerSnapshot player)
    {
        var level = (int)player.CharacterLevel;
        var dexterity = player.Attributes?.Dexterity?.Current ?? 0;
        var strength = player.Attributes?.Strength?.Current ?? 0;
        var armor = dexterity / 5 + level * 2;
        int hit = 0, min = 0, max = 0, percent = 0, flat = 0, magic = 0, fire = 0, lightning = 0;
        uint flags = 0;
        bool bow = false, shield = false;
        foreach (var gear in player.Equipment) {
            if (gear.State is not { StatFlag: true } item) continue;
            if (gear.Slot == 4 && item.ItemType == 3) bow = true;
            if (item.ItemType == 5) shield = true;
            armor += item.ArmorClass;
            min += item.MinDamage;
            max += item.MaxDamage;
            if (item.Magical != 0 && !item.Identified) continue;
            var armorBonus = item.ArmorClass * item.PlusArmorClass / 100;
            armor += armorBonus == 0 ? Math.Sign(item.PlusArmorClass) : armorBonus;
            hit += item.PlusToHit;
            percent += item.PlusDamage;
            flat += item.PlusDamageModifier;
            magic += item.PlusMagicResistance;
            fire += item.PlusFireResistance;
            lightning += item.PlusLightningResistance;
            flags |= item.Flags;
        }
        if (min == 0 && max == 0) {
            min = 1;
            max = shield ? 3 : 1;
        }
        var rogue = player.CharacterClassId == 1;
        var warrior = player.CharacterClassId == 0;
        var modifier = rogue ? level * (strength + dexterity) / 200 : level * strength / 100;
        if (bow && !rogue) modifier /= 2;
        hit += level + (bow ? dexterity + (rogue ? 70 : warrior ? 60 : 50) : dexterity / 2 + (warrior ? 70 : 50));
        if ((flags & (1U << 31)) != 0) magic = fire = lightning = 0;
        return new(armor, hit, min + percent * min / 100 + flat + modifier,
            max + percent * max / 100 + flat + modifier,
            Math.Clamp(magic, 0, 75), Math.Clamp(fire, 0, 75), Math.Clamp(lightning, 0, 75));
    }
}
