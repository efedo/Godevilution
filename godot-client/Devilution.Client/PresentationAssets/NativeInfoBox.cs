using System.Globalization;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** InfoString and InfoColor: the first line is the title, AddInfoBoxString appends the rest. */
internal sealed record NativeInfoBoxText(string Title, NativeUiFlags TitleColor, IReadOnlyList<string> Lines)
{
    internal static NativeInfoBoxText Of(string title, NativeUiFlags color = NativeUiFlags.ColorWhite, params string[] lines)
        => new(title, color, lines);

    /** The whole InfoString, lines joined with '\n'; one line may itself contain '\n'. */
    internal string Text => Lines.Count == 0 ? Title : Title.Length == 0 ? string.Join('\n', Lines) : Title + "\n" + string.Join('\n', Lines);
    internal NativeUiFlags Color => TitleColor;
    internal bool IsEmpty => Text.Length == 0;
}

/** The readied spell type, as SpellType in tables/spelldat.h. */
internal enum NativeSpellHoverType { Skill, Spell, Scroll, Charges, Invalid }

/**
 * control_infobox.cpp (PrintInfo, CheckPanelInfo, DrawInfoBox) with the item text of items.cpp
 * (GetItemStr, PrintItemDetails, PrintItemDur, PrintItemPower, PrintItemInfo, PrintItemMisc, PrintItemOil)
 * and the hover names of monsters, towners, objects and players. Strings are the untranslated native ones.
 */
internal static class NativeInfoBox
{
    /** InfoBoxRect from control.hpp, relative to the main panel. */
    internal static readonly NativeUiRect Rect = new(177, 46, 288, 64);
    internal const NativeUiFlags LayoutFlags = NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.KerningFitSpacing;
    internal const int Spacing = 2;
    private static readonly int[] LineSpaces = [18, 12, 6, 3, 0];

    internal const int DurIndestructible = 255;
    internal const int MaxResistance = 75;
    internal const int MiscType = 0, GoldType = 11, RingType = 12, AmuletType = 13;
    internal const int ClassWeapon = 1, ClassArmor = 2;
    internal const int QualityNormal = 0, QualityMagic = 1, QualityUnique = 2;

    // item_misc_id from tables/itemdat.h.
    internal const int MiscUseFirst = 1, MiscFullHeal = 2, MiscHeal = 3, MiscMana = 6, MiscFullMana = 7,
        MiscElixStr = 10, MiscElixMag = 11, MiscElixDex = 12, MiscElixVit = 13, MiscRejuv = 18, MiscFullRejuv = 19,
        MiscUseLast = 20, MiscScroll = 21, MiscScrollT = 22, MiscStaff = 23, MiscBook = 24, MiscOilFirst = 29,
        MiscOilAcc = 31, MiscOilMast = 32, MiscOilSharp = 33, MiscOilDeath = 34, MiscOilSkill = 35, MiscOilBsmth = 36,
        MiscOilFort = 37, MiscOilPerm = 38, MiscOilHard = 39, MiscOilImp = 40, MiscOilLast = 41, MiscMapOfDoom = 42,
        MiscEar = 43, MiscRuneFirst = 46, MiscRuneF = 47, MiscRuneL = 48, MiscGrRuneL = 49, MiscGrRuneF = 50,
        MiscRuneS = 51, MiscRuneLast = 52, MiscAuric = 53, MiscNote = 54, MiscArenaPot = 55;
    // SpellID values used by PrintItemMisc.
    private const int SpellFlash = 4, SpellIdentify = 5, SpellTownPortal = 7;

    /** PanBtnStr and PanBtnHotKey from control_panel.cpp. */
    internal static readonly string[] PanelButtonNames = [
        "Character Information", "Quests log", "Automap", "Main Menu", "Inventory", "Spell book", "Send Message", "",
    ];
    internal static readonly string?[] PanelButtonHotkeys = ["'c'", "'q'", "Tab", "Esc", "'i'", "'b'", "Enter", null];

    /** PrintInfo: the rectangle shifts down by half the spacing that the newline count selects. */
    internal static (NativeUiRect Rect, int LineHeight) Layout(string text)
    {
        var newlines = text.Count(c => c == '\n');
        var spacing = LineSpaces[Math.Min(4, newlines)];
        return (Rect with { Y = Rect.Y + spacing / 2 }, 12 + spacing);
    }

    /** utils/string/format_int.cpp FormatInteger with the untranslated "," separator. */
    internal static string FormatInteger(long value) => value.ToString("#,0", CultureInfo.InvariantCulture);

    internal static string GoldPieces(long count)
        => string.Format(CultureInfo.InvariantCulture, count == 1 ? "{0} gold piece" : "{0} gold pieces", FormatInteger(count));

    internal static bool IsGold(ItemStateSnapshot item)
        => item.ItemType == GoldType || item.PresentationKind == ItemPresentationKind.Gold;

    /** Item::getTextColor. */
    internal static NativeUiFlags TextColor(ItemStateSnapshot item) => item.Magical switch {
        QualityMagic => NativeUiFlags.ColorBlue,
        QualityUnique => NativeUiFlags.ColorWhitegold,
        _ => NativeUiFlags.ColorWhite,
    };

    /** Item::getTextColorWithStatCheck. */
    internal static NativeUiFlags TextColorWithStatCheck(ItemStateSnapshot item)
        => item.StatFlag ? TextColor(item) : NativeUiFlags.ColorRed;

    /** Item::getName: the magical or unique name only once identified. */
    internal static string Name(ItemStateSnapshot item)
    {
        if (item.Identified && item.CreateInfo != 0 && item.Magical != QualityNormal && item.IdentifiedName.Length != 0)
            return item.IdentifiedName;
        return item.BaseName.Length != 0 ? item.BaseName : item.IdentifiedName;
    }

    /** GetItemStr: a floor item shows its name only. */
    internal static NativeInfoBoxText FloorItem(ItemStateSnapshot item)
        => IsGold(item) ? NativeInfoBoxText.Of(GoldPieces(item.Value)) : NativeInfoBoxText.Of(Name(item), TextColor(item));

    /** DrawInfoBox with an item on the cursor; CanUseItem is the item's stat flag. */
    internal static NativeInfoBoxText HeldItem(ItemStateSnapshot item)
    {
        if (IsGold(item)) return NativeInfoBoxText.Of(GoldPieces(item.Value));
        if (!item.StatFlag) return NativeInfoBoxText.Of("Requirements not met");
        return NativeInfoBoxText.Of(Name(item), TextColor(item));
    }

    /**
     * CheckInvHLight for a belt, inventory or equipment cell. With the floating info box enabled,
     * AddItemInfoBoxString sends the detail lines to FloatingInfoString instead.
     */
    internal static NativeInfoBoxText CarriedItem(ItemStateSnapshot item, bool floatingInfoBox = false)
    {
        if (IsGold(item)) return NativeInfoBoxText.Of(GoldPieces(item.Value));
        var lines = floatingInfoBox ? [] : item.Identified ? ItemDetails(item) : ItemDurability(item);
        return new(Name(item), TextColor(item), lines);
    }

    /** PrintItemDetails. Unique items also open the unique info window, which is not ported here. */
    internal static List<string> ItemDetails(ItemStateSnapshot item)
    {
        var lines = new List<string>();
        if (item.ItemClass == ClassWeapon) lines.Add(WeaponLine(item));
        if (item.ItemClass == ClassArmor) lines.Add(ArmorLine(item));
        if (item.MiscId == MiscStaff && item.MaxCharges != 0) lines.Add(ChargesLine(item));
        if (item.PrefixPower != -1) lines.Add(Power(item.PrefixPower, item));
        if (item.SuffixPower != -1) lines.Add(Power(item.SuffixPower, item));
        if (item.Magical == QualityUnique) lines.Add("unique item");
        ItemInfo(item, lines);
        return lines;
    }

    /** PrintItemDur: unidentified items. */
    internal static List<string> ItemDurability(ItemStateSnapshot item)
    {
        var lines = new List<string>();
        if (item.ItemClass == ClassWeapon) {
            lines.Add(WeaponLine(item));
            if (item.MiscId == MiscStaff && item.MaxCharges > 0) lines.Add(ChargesLine(item));
            if (item.Magical != QualityNormal) lines.Add("Not Identified");
        }
        if (item.ItemClass == ClassArmor) {
            lines.Add(ArmorLine(item));
            if (item.Magical != QualityNormal) lines.Add("Not Identified");
            if (item.MiscId == MiscStaff && item.MaxCharges > 0) lines.Add(ChargesLine(item));
        }
        if (item.ItemType is RingType or AmuletType) lines.Add("Not Identified");
        ItemInfo(item, lines);
        return lines;
    }

    private static string WeaponLine(ItemStateSnapshot item)
    {
        var damage = item.MinDamage == item.MaxDamage ? F("{0}", item.MinDamage) : F("{0}-{1}", item.MinDamage, item.MaxDamage);
        return item.MaxDurability == DurIndestructible
            ? $"damage: {damage}  Indestructible" : F("damage: {0}  Dur: {1}/{2}", damage, item.Durability, item.MaxDurability);
    }

    private static string ArmorLine(ItemStateSnapshot item) => item.MaxDurability == DurIndestructible
        ? F("armor: {0}  Indestructible", item.ArmorClass) : F("armor: {0}  Dur: {1}/{2}", item.ArmorClass, item.Durability, item.MaxDurability);

    private static string ChargesLine(ItemStateSnapshot item) => F("Charges: {0}/{1}", item.Charges, item.MaxCharges);

    /** PrintItemInfo: PrintItemMisc (keyboard and mouse) and the requirement line. */
    internal static void ItemInfo(ItemStateSnapshot item, List<string> lines)
    {
        ItemMisc(item, lines);
        int str = (byte)item.MinimumStrength, mag = (byte)item.MinimumMagic, dex = (byte)item.MinimumDexterity;
        if (str == 0 && mag == 0 && dex == 0) return;
        var text = "Required:";
        if (str != 0) text += F(" {0} Str", str);
        if (mag != 0) text += F(" {0} Mag", mag);
        if (dex != 0) text += F(" {0} Dex", dex);
        lines.Add(text);
    }

    /** PrintItemMisc with ControlTypes::KeyboardAndMouse (printItemMiscKBM). */
    internal static void ItemMisc(ItemStateSnapshot item, List<string> lines)
    {
        var misc = item.MiscId;
        if (misc == MiscEar) {
            lines.Add(F("Level: {0}", item.Value));
            return;
        }
        if (misc == MiscAuric) {
            lines.Add("Doubles gold capacity");
            return;
        }
        var isOil = misc is >= MiscUseFirst and <= MiscUseLast || misc is > MiscOilFirst and < MiscOilLast
            || misc is > MiscRuneFirst and < MiscRuneLast || misc == MiscArenaPot;
        var castOnTarget = misc == MiscScrollT && NativeSpellIds.ToNative(item) != SpellFlash
            || misc == MiscScroll && NativeSpellIds.ToNative(item) is SpellTownPortal or SpellIdentify;
        if (misc == MiscMapOfDoom) {
            lines.Add("Right-click to view");
        } else if (isOil) {
            lines.AddRange(OilLines(misc));
            lines.Add("Right-click to use");
        } else if (castOnTarget) {
            lines.Add("Right-click to read, then\nleft-click to target");
        } else if (misc is MiscBook or MiscNote or MiscScroll or MiscScrollT) {
            lines.Add("Right-click to read");
        }
    }

    /** PrintItemOil. */
    internal static string[] OilLines(int misc) => misc switch {
        MiscOilAcc => ["increases a weapon's", "chance to hit"],
        MiscOilMast => ["greatly increases a", "weapon's chance to hit"],
        MiscOilSharp => ["increases a weapon's", "damage potential"],
        MiscOilDeath => ["greatly increases a weapon's", "damage potential - not bows"],
        MiscOilSkill => ["reduces attributes needed", "to use armor or weapons"],
        MiscOilBsmth => ["restores 20% of an", "item's durability"],
        MiscOilFort => ["increases an item's", "current and max durability"],
        MiscOilPerm => ["makes an item indestructible"],
        MiscOilHard => ["increases the armor class", "of armor and shields"],
        MiscOilImp => ["greatly increases the armor", "class of armor and shields"],
        MiscRuneF or MiscGrRuneF => ["sets fire trap"],
        MiscRuneL or MiscGrRuneL => ["sets lightning trap"],
        MiscRuneS => ["sets petrification trap"],
        MiscFullHeal => ["restore all life"],
        MiscHeal => ["restore some life"],
        MiscMana => ["restore some mana"],
        MiscFullMana => ["restore all mana"],
        MiscElixStr => ["increase strength"],
        MiscElixMag => ["increase magic"],
        MiscElixDex => ["increase dexterity"],
        MiscElixVit => ["increase vitality"],
        MiscRejuv => ["restore some life and mana"],
        MiscFullRejuv => ["restore all life and mana"],
        MiscArenaPot => ["restore all life and mana", "(works only in arenas)"],
        _ => [],
    };

    // ItemSpecialEffect flags read by PrintItemPower.
    private const uint StealMana3 = 1u << 13, StealMana5 = 1u << 14, StealLife3 = 1u << 15, StealLife5 = 1u << 16,
        QuickAttack = 1u << 17, FastAttack = 1u << 18, FasterAttack = 1u << 19, FastestAttack = 1u << 20,
        FastHitRecovery = 1u << 21, FasterHitRecovery = 1u << 22, FastestHitRecovery = 1u << 23;

    /** PrintItemPower: item_effect_type from tables/itemdat.h. Life and mana bonuses are 26.6 fixed point. */
    internal static string Power(int power, ItemStateSnapshot item) => power switch {
        0 or 1 => F("chance to hit: {0}%", Signed(item.PlusToHit)),
        2 or 3 => F("{0}% damage", Signed(item.PlusDamage)),
        4 or 5 => F("to hit: {0}%, {1}% damage", Signed(item.PlusToHit), Signed(item.PlusDamage)),
        6 or 7 => F("{0}% armor", Signed(item.PlusArmorClass)),
        75 or 79 => F("armor class: {0}", item.ArmorClass),
        8 or 80 => Resist("Resist Fire", item.PlusFireResistance),
        9 or 81 => Resist("Resist Lightning", item.PlusLightningResistance),
        10 or 82 => Resist("Resist Magic", item.PlusMagicResistance),
        11 => Resist("Resist All", item.PlusFireResistance),
        14 => item.SpellLevelAdd > 0 ? F(item.SpellLevelAdd == 1 ? "spells are increased {0} level" : "spells are increased {0} levels", item.SpellLevelAdd)
            : item.SpellLevelAdd < 0 ? F(item.SpellLevelAdd == -1 ? "spells are decreased {0} level" : "spells are decreased {0} levels", -item.SpellLevelAdd)
            : "spell levels unchanged (?)",
        15 => "Extra charges",
        66 => F(item.MaxCharges == 1 ? "{0} {1} charge" : "{0} {1} charges", item.MaxCharges,
            NativeInfoBoxNames.At(NativeInfoBoxNames.Spells, NativeSpellIds.ToNative(item))),
        16 => Range("Fire hit damage: {0}", item.FireMinDamage, item.FireMaxDamage),
        17 => Range("Lightning hit damage: {0}", item.LightningMinDamage, item.LightningMaxDamage),
        19 or 20 => F("{0} to strength", Signed(item.PlusStrength)),
        21 or 22 => F("{0} to magic", Signed(item.PlusMagic)),
        23 or 24 => F("{0} to dexterity", Signed(item.PlusDexterity)),
        25 or 26 => F("{0} to vitality", Signed(item.PlusVitality)),
        27 or 28 => F("{0} to all attributes", Signed(item.PlusStrength)),
        29 or 30 => F("{0} damage from enemies", Signed(item.PlusGetHit)),
        31 or 32 => F("Hit Points: {0}", Signed(item.PlusHitPoints >> 6)),
        33 or 34 => F("Mana: {0}", Signed(item.PlusMana >> 6)),
        35 => "high durability",
        36 => "decreased durability",
        37 => "indestructible",
        38 => F("+{0}% light radius", 10 * item.PlusLight),
        39 => F("-{0}% light radius", -10 * item.PlusLight),
        41 => "multiple arrows per shot",
        42 => Range("fire arrows damage: {0}", item.FireMinDamage, item.FireMaxDamage),
        43 => Range("lightning arrows damage {0}", item.LightningMinDamage, item.LightningMaxDamage),
        50 => Range("fireball damage: {0}", item.FireMinDamage, item.FireMaxDamage),
        45 => "attacker takes 1-3 damage",
        46 => "user loses all mana",
        52 => "absorbs half of trap damage",
        53 => "knocks target back",
        69 => "+200% damage vs. demons",
        70 => "All Resistance equals 0",
        55 => (item.Flags & StealMana3) != 0 ? "hit steals 3% mana" : (item.Flags & StealMana5) != 0 ? "hit steals 5% mana" : "",
        56 => (item.Flags & StealLife3) != 0 ? "hit steals 3% life" : (item.Flags & StealLife5) != 0 ? "hit steals 5% life" : "",
        57 => "penetrates target's armor",
        58 => (item.Flags & QuickAttack) != 0 ? "quick attack" : (item.Flags & FastAttack) != 0 ? "fast attack"
            : (item.Flags & FasterAttack) != 0 ? "faster attack" : (item.Flags & FastestAttack) != 0 ? "fastest attack" : "Another ability (NW)",
        59 => (item.Flags & FastHitRecovery) != 0 ? "fast hit recovery" : (item.Flags & FasterHitRecovery) != 0 ? "faster hit recovery"
            : (item.Flags & FastestHitRecovery) != 0 ? "fastest hit recovery" : "Another ability (NW)",
        60 => "fast block",
        61 => F(item.PlusDamageModifier == 1 ? "adds {0} point to damage" : "adds {0} points to damage", item.PlusDamageModifier),
        62 => "fires random speed arrows",
        63 => "unusual item damage",
        64 => "altered durability",
        68 => "one handed sword",
        72 => "constantly lose hit points",
        73 => "life stealing",
        65 => "no strength requirement",
        76 => Range("lightning damage: {0}", item.FireMinDamage, item.FireMaxDamage),
        77 => "charged bolts on hits",
        _ => "Another ability (NW)",
    };

    private static string Resist(string name, int value)
        => value < MaxResistance ? F("{0}: {1}%", name, Signed(value)) : F("{0}: {1}% MAX", name, Signed(MaxResistance));

    private static string Range(string format, int min, int max) => F(format, min == max ? F("{0}", min) : F("{0}-{1}", min, max));

    /** fmt "{:+d}". */
    private static string Signed(int value) => value.ToString("+0;-0;+0", CultureInfo.InvariantCulture);

    private static string F(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

    /** CheckPanelInfo for MainPanelButtonRect[index]; button 7 is the friendly-mode toggle. */
    internal static NativeInfoBoxText PanelButton(int index, bool friendlyMode)
    {
        var title = index != 7 ? PanelButtonNames[index] : friendlyMode ? "Player friendly" : "Player attack";
        return PanelButtonHotkeys[index] is { } key
            ? NativeInfoBoxText.Of(title, NativeUiFlags.ColorWhite, F("Hotkey: {0}", key)) : NativeInfoBoxText.Of(title);
    }

    /** The readied-spell lines of CheckPanelInfo, also usable for the speedbook. */
    internal static string[] SpellLines(NativeSpellHoverType type, string name, int spellLevel, int count) => type switch {
        NativeSpellHoverType.Skill => [F("{0} Skill", name)],
        NativeSpellHoverType.Spell => [F("{0} Spell", name), spellLevel == 0 ? "Spell Level 0 - Unusable" : F("Spell Level {0}", spellLevel)],
        NativeSpellHoverType.Scroll => [F("Scroll of {0}", name), F(count == 1 ? "{0} Scroll" : "{0} Scrolls", count)],
        NativeSpellHoverType.Charges => [F("Staff of {0}", name), F(count == 1 ? "{0} Charge" : "{0} Charges", count)],
        _ => [],
    };

    /** CheckPanelInfo over SpellButtonRect; a null type means no valid readied spell. */
    internal static NativeInfoBoxText SpellButton(NativeSpellHoverType? type, string name, int spellLevel, int count)
    {
        var lines = new List<string> { "Hotkey: 's'" };
        if (type is { } readied) lines.AddRange(SpellLines(readied, name, spellLevel, count));
        return new("Select current spell button", NativeUiFlags.ColorWhite, lines);
    }

    /** DrawInfoBox for PlayerUnderCursor; life is 26.6 fixed point. */
    internal static NativeInfoBoxText Player(string name, string className, uint level, int life, int lifeMaximum)
        => NativeInfoBoxText.Of(name, NativeUiFlags.ColorWhitegold, F("{0}, Level: {1}", className, level),
            F("Hit Points {0} of {1}", life >> 6, lifeMaximum >> 6));

    internal static string ClassName(uint classId) => classId switch {
        0 => "Warrior", 1 => "Rogue", 2 => "Sorcerer", 3 => "Monk", 4 => "Bard", 5 => "Barbarian", _ => "",
    };

    /** Monster::name. */
    internal static string MonsterName(MonsterSnapshot monster)
    {
        if (monster.HasNativeUniqueType) return NativeInfoBoxNames.At(NativeInfoBoxNames.UniqueMonsters, monster.NativeUniqueType);
        return monster.HasNativeMonsterType ? NativeInfoBoxNames.At(NativeInfoBoxNames.Monsters, monster.NativeMonsterType) : "";
    }

    /**
     * DrawInfoBox for a dungeon monster. Uniques add PrintUniqueHistory; other monsters add PrintMonstHistory from the
     * player's kill counts, or the name alone without a player whose host keeps them. Snapshot resistances are percentages: 75 resists and 100 is immune.
     */
    internal static NativeInfoBoxText Monster(MonsterSnapshot monster, bool showMonsterType, PlayerSnapshot? player = null,
        GameDifficulty difficulty = GameDifficulty.Normal, bool multiplayer = false)
    {
        var name = MonsterName(monster);
        if (!monster.IsUnique && !monster.HasNativeUniqueType)
            return !monster.HasNativeMonsterType || player is null ? NativeInfoBoxText.Of(name) : new(name, NativeUiFlags.ColorWhite,
                NativeMonsterHistory.Lines(monster.NativeMonsterType,
                    player.MonsterKillCounts.FirstOrDefault(count => count.MonsterType == monster.NativeMonsterType)?.Kills ?? 0,
                    showMonsterType ? NativeHudPreferences.MonsterClass(monster) : null, difficulty, multiplayer));
        var lines = new List<string>();
        if (showMonsterType) lines.Add(F("Type: {0}", NativeHudPreferences.MonsterClass(monster)));
        int[] resistances = [monster.MagicResistance, monster.FireResistance, monster.LightningResistance];
        var resists = resistances.Any(value => value is > 0 and < 100);
        var immune = resistances.Any(value => value >= 100);
        lines.Add(resists ? "Some Magic Resistances" : "No resistances");
        lines.Add(immune ? "Some Magic Immunities" : "No Immunities");
        return new(name, NativeUiFlags.ColorWhitegold, lines);
    }

    /** Towner::name; in town the hovered towner shows its name only. */
    internal static NativeInfoBoxText Towner(int townerId)
        => NativeInfoBoxText.Of(NativeInfoBoxNames.At(NativeInfoBoxNames.Towners, townerId));

    /** ShrineNames from objects.cpp, indexed by _oVar1. */
    internal static readonly string[] ShrineNames = [
        "Mysterious", "Hidden", "Gloomy", "Weird", "Magical", "Stone", "Religious", "Enchanted", "Thaumaturgic",
        "Fascinating", "Cryptic", "Magical", "Eldritch", "Eerie", "Divine", "Holy", "Sacred", "Spiritual", "Spooky",
        "Abandoned", "Creepy", "Quiet", "Secluded", "Ornate", "Glimmering", "Tainted", "Oily", "Glowing", "Mendicant's",
        "Sparkling", "Town", "Shimmering", "Solar", "Murphy's",
    ];

    // _object_id from tables/objdat.h.
    private const int ObjL1LDoor = 1, ObjL1RDoor = 2, ObjLever = 4, ObjChest1 = 5, ObjChest2 = 6, ObjChest3 = 7,
        ObjCrux1 = 20, ObjCrux2 = 21, ObjCrux3 = 22, ObjBook2L = 25, ObjSwitchSkl = 28, ObjBook2R = 41, ObjL2LDoor = 42,
        ObjL2RDoor = 43, ObjSarc = 48, ObjFlameLvr = 50, ObjBookshelf = 55, ObjBarrel = 57, ObjBarrelEx = 58,
        ObjShrineL = 59, ObjShrineR = 60, ObjSkelBook = 61, ObjBookcaseL = 62, ObjBookcaseR = 63, ObjBookstand = 64,
        ObjBloodFtn = 66, ObjDecap = 67, ObjTChest1 = 68, ObjTChest2 = 69, ObjTChest3 = 70, ObjBlindBook = 71,
        ObjBloodBook = 72, ObjPedestal = 73, ObjL3LDoor = 74, ObjL3RDoor = 75, ObjPurifyingFtn = 76, ObjArmorStand = 77,
        ObjGoatShrine = 79, ObjCauldron = 80, ObjMurkyFtn = 81, ObjTearFtn = 82, ObjStoryBook = 86, ObjSteelTome = 88,
        ObjWarArmor = 89, ObjWarWeap = 90, ObjWeaponRack = 92, ObjMushPatch = 94, ObjLazStand = 95, ObjSlainHero = 96,
        ObjSignChest = 97, ObjPod = 99, ObjPodEx = 100, ObjUrn = 101, ObjUrnEx = 102, ObjL5Books = 103, ObjL5LDoor = 105,
        ObjL5RDoor = 106, ObjL5Lever = 107, ObjL5Sarc = 108;
    // DOOR_OPEN, DOOR_CLOSED and DOOR_BLOCKED from objects.h.
    private const int DoorClosed = 0, DoorOpen = 1, DoorBlocked = 2;

    /**
     * Object::name. Story books and the set-level Book2L need _oVar3 and the set level, which the
     * snapshot does not carry; they return an empty name, so the info box stays empty like an unnamed object.
     */
    internal static string ObjectName(int objectId, int doorState, int shrineType) => objectId switch {
        ObjCrux1 or ObjCrux2 or ObjCrux3 => "Crucified Skeleton",
        ObjLever or ObjL5Lever or ObjFlameLvr => "Lever",
        ObjL1LDoor or ObjL1RDoor or ObjL2LDoor or ObjL2RDoor or ObjL3LDoor or ObjL3RDoor or ObjL5LDoor or ObjL5RDoor => doorState switch {
            DoorOpen => "Open Door", DoorClosed => "Closed Door", DoorBlocked => "Blocked Door", _ => "",
        },
        ObjSwitchSkl => "Skull Lever",
        ObjBook2R => "Mythical Book",
        ObjChest1 or ObjTChest1 => "Small Chest",
        ObjChest2 or ObjTChest2 => "Chest",
        ObjChest3 or ObjTChest3 or ObjSignChest => "Large Chest",
        ObjSarc or ObjL5Sarc => "Sarcophagus",
        ObjBookshelf => "Bookshelf",
        ObjBookcaseL or ObjBookcaseR => "Bookcase",
        ObjBarrel or ObjBarrelEx => "Barrel",
        ObjPod or ObjPodEx => "Pod",
        ObjUrn or ObjUrnEx => "Urn",
        ObjShrineL or ObjShrineR => (uint)shrineType < ShrineNames.Length ? F("{0} Shrine", ShrineNames[shrineType]) : "",
        ObjSkelBook => "Skeleton Tome",
        ObjBookstand => "Library Book",
        ObjBloodFtn => "Blood Fountain",
        ObjDecap => "Decapitated Body",
        ObjBlindBook => "Book of the Blind",
        ObjBloodBook => "Book of Blood",
        ObjPurifyingFtn => "Purifying Spring",
        ObjArmorStand or ObjWarArmor => "Armor",
        ObjWarWeap => "Weapon Rack",
        ObjGoatShrine => "Goat Shrine",
        ObjCauldron => "Cauldron",
        ObjMurkyFtn => "Murky Pool",
        ObjTearFtn => "Fountain of Tears",
        ObjSteelTome => "Steel Tome",
        ObjPedestal => "Pedestal of Blood",
        ObjWeaponRack => "Weapon Rack",
        ObjMushPatch => "Mushroom Patch",
        ObjLazStand => "Vile Stand",
        ObjSlainHero => "Slain Hero",
        ObjBook2L or ObjStoryBook or ObjL5Books => "",
        _ => "",
    };

    /** GetObjectStr: trap-sensing classes see "Trapped", and disabled objects are marked; both turn red. */
    internal static NativeInfoBoxText Object(string name, bool trapSense, bool trapped, bool disabled)
    {
        var color = NativeUiFlags.ColorWhite;
        if (trapSense && trapped) {
            name = F("Trapped {0}", name);
            color = NativeUiFlags.ColorRed;
        }
        if (disabled) {
            name = F("{0} (disabled)", name);
            color = NativeUiFlags.ColorRed;
        }
        return NativeInfoBoxText.Of(name, color);
    }
}
