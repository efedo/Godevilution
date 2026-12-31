using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** One speedbook icon, with its native SpellID. (X, Y) is the bottom-left ClxDraw anchor in main-panel coordinates. */
internal readonly record struct NativeSpeedbookItem(int X, int Y, NativeSpellColor Type, uint SpellId, bool Selected)
{
    internal NativeUiRect Hover => new(X, Y - NativeSpeedbook.IconSize, NativeSpeedbook.IconSize, NativeSpeedbook.IconSize);
}

/** The hovered icon's info box: InfoString and the AddInfoBoxString lines of DrawSpellList. */
internal sealed record NativeSpeedbookInfo(string Title, IReadOnlyList<string> Lines);

/**
 * spell_list.cpp: GetSpellListItems, DoSpeedBook, DrawSpellList's colours and info text, and GetSpellListSelection.
 * NativeSpellColor doubles as SpellType (Skill, Spell, Scroll, Charges, Invalid share the native order).
 * Coordinates are relative to the main panel, so its native position (0, 0) is GetMainPanel().position.
 */
/** AxisDirectionRepeater (controls/axis_direction.cpp): a held direction repeats at most every 200 ms. */
internal sealed class NativeAxisRepeater(int minimumIntervalMs = 200)
{
    // 0 is "not held", as native's zeroed timestamps; a held direction stores now + 1 so time 0 still counts.
    private long left, right, up, down;

    internal (int X, int Y) Get(int x, int y, long nowMs)
    {
        var stamp = nowMs + 1;
        switch (x) {
        case < 0:
            right = 0;
            if (left != 0 && stamp - left < minimumIntervalMs) x = 0;
            else left = stamp;
            break;
        case > 0:
            left = 0;
            if (right != 0 && stamp - right < minimumIntervalMs) x = 0;
            else right = stamp;
            break;
        default: left = right = 0; break;
        }
        switch (y) {
        case < 0:
            down = 0;
            if (up != 0 && stamp - up < minimumIntervalMs) y = 0;
            else up = stamp;
            break;
        case > 0:
            up = 0;
            if (down != 0 && stamp - down < minimumIntervalMs) y = 0;
            else down = stamp;
            break;
        default: up = down = 0; break;
        }
        return (x, y);
    }
}

internal static class NativeSpeedbook
{
    internal const int IconSize = 56; // SPLICONLENGTH
    internal const int RowIcons = 10; // SPLROWICONLS
    internal const int SpellCount = 37; // SpellsData.size(): Null plus the 36 spells of spelldat.tsv
    internal const int TypeCount = 4;
    private const int StartX = 12 + IconSize * RowIcons;
    private const int StartY = -17;
    private const int WrapX = 12 - IconSize;

    // engine/gfx/palette.h
    private const int Pal16Blue = 176, Pal16Yellow = 192, Pal16Orange = 208, Pal16Red = 224, Pal16Gray = 240;

    internal static bool IsValidSpell(uint spellId) => spellId is > 0 and < SpellCount;

    internal static ulong Bit(uint spellId) => IsValidSpell(spellId) ? 1UL << (int)(spellId - 1) : 0;

    internal static NativeSpellColor Type(CastSourceKind kind) => kind switch {
        CastSourceKind.Ability => NativeSpellColor.Skill,
        CastSourceKind.MemorizedSpell => NativeSpellColor.Spell,
        CastSourceKind.ConsumableItem => NativeSpellColor.Scroll,
        CastSourceKind.ChargedItem => NativeSpellColor.Charges,
        _ => NativeSpellColor.Invalid,
    };

    internal static CastSourceKind Kind(NativeSpellColor type) => type switch {
        NativeSpellColor.Skill => CastSourceKind.Ability,
        NativeSpellColor.Spell => CastSourceKind.MemorizedSpell,
        NativeSpellColor.Scroll => CastSourceKind.ConsumableItem,
        NativeSpellColor.Charges => CastSourceKind.ChargedItem,
        _ => CastSourceKind.Unspecified,
    };

    /**
     * _pAblSpells, _pMemSpells, _pScrlSpells and _pISpells from the projected player: the class skill, every known
     * spell (level 0 included), and the scroll and staff sources the player can cast from. The bits are native SpellIDs.
     */
    internal static void Masks(PlayerSnapshot? player, IReadOnlyList<AuthoritativeSpellSource> sources, Span<ulong> masks)
    {
        masks[..TypeCount].Clear();
        if (player is null) return;
        masks[(int)NativeSpellColor.Skill] = Bit(NativeSpellIds.ToNative(player.AbilitySpellId, CastSourceKind.Ability));
        for (var i = 0; i < player.MemorizedSpells.Count; i++)
            masks[(int)NativeSpellColor.Spell] |= Bit(NativeSpellIds.ToNative(player.MemorizedSpells[i].SpellId));
        for (var i = 0; i < player.ZeroLevelMemorizedSpells.Count; i++)
            masks[(int)NativeSpellColor.Spell] |= Bit(NativeSpellIds.ToNative(player.ZeroLevelMemorizedSpells[i].SpellId));
        for (var i = 0; i < sources.Count; i++) {
            var source = sources[i];
            if (source.Kind is CastSourceKind.ConsumableItem or CastSourceKind.ChargedItem)
                masks[(int)Type(source.Kind)] |= Bit(NativeSpellIds.ToNative(source));
        }
    }

    /** By host spell ID. Player::GetSpellLevel: the known level plus the spell levels of usable equipment, never below 0. */
    internal static long SpellLevel(PlayerSnapshot player, uint spellId)
    {
        // Indexed loops: the open speedbook asks for every spell icon in every frame, and enumerators would allocate.
        if (!TryLevel(player.MemorizedSpells, spellId, out var level)) TryLevel(player.ZeroLevelMemorizedSpells, spellId, out level);
        for (var i = 0; i < player.Equipment.Count; i++)
            if (NativeSpellbookDetails.IsUsableEquipment(player.Equipment[i].State)) level += player.Equipment[i].State.SpellLevelAdd;
        return Math.Max(0, level);
    }

    private static bool TryLevel(Google.Protobuf.Collections.RepeatedField<PlayerSpellLevelSnapshot> spells, uint spellId, out long level)
    {
        for (var i = 0; i < spells.Count; i++)
            if (spells[i].SpellId == spellId) {
                level = spells[i].Level;
                return true;
            }
        level = 0;
        return false;
    }

    /** GetSpellListItems. The mouse position selects at most one icon. */
    internal static void Layout(ReadOnlySpan<ulong> masks, int mouseX, int mouseY, List<NativeSpeedbookItem> items)
    {
        items.Clear();
        var x = StartX;
        var y = StartY;
        for (var type = 0; type < TypeCount; type++) {
            var mask = masks[type];
            ulong bit = 1;
            for (uint spell = 1; spell < SpellCount; spell++, bit <<= 1) {
                if ((mask & bit) == 0) continue;
                var selected = mouseX >= x && mouseX < x + IconSize && mouseY >= y - IconSize && mouseY < y;
                items.Add(new(x, y, (NativeSpellColor)type, spell, selected));
                Advance(ref x, ref y);
            }
            EndType(mask, ref x, ref y);
        }
    }

    /**
     * HotSpellMove: the gamepad moves the cursor to the next icon centre in a direction (dx, dy each -1, 0 or 1; y
     * grows downwards). The cursor first counts as on the nearest icon; vertical moves keep the column and horizontal
     * moves keep the row, searching from the far end towards the cursor as native does.
     */
    internal static (int X, int Y) Move(IReadOnlyList<NativeSpeedbookItem> items, int mouseX, int mouseY, int dx, int dy)
    {
        if (dx == 0 && dy == 0) return (mouseX, mouseY);
        var position = (X: mouseX, Y: mouseY);
        var shortest = int.MaxValue;
        foreach (var item in items) {
            var center = Center(item);
            var distance = Math.Abs(mouseX - center.X) + Math.Abs(mouseY - center.Y);
            if (distance < shortest) {
                position = center;
                shortest = distance;
            }
        }
        void Search(int sx, int sy, bool forward)
        {
            if (sx == 0 && sy == 0) return;
            for (var i = 0; i < items.Count; i++) {
                var item = items[forward ? items.Count - i - 1 : i];
                if (item.Selected) continue;
                var center = Center(item);
                if (sx < 0 && center.X >= mouseX) continue;
                if (sx > 0 && center.X <= mouseX) continue;
                if (sx == 0 && center.X != position.X) continue;
                if (sy < 0 && center.Y >= mouseY) continue;
                if (sy > 0 && center.Y <= mouseY) continue;
                if (sy == 0 && center.Y != position.Y) continue;
                position = center;
                break;
            }
        }
        Search(0, dy, dy > 0);
        Search(dx, 0, dx > 0);
        return position;
    }

    private static (int X, int Y) Center(NativeSpeedbookItem item) => (item.X + IconSize / 2, item.Y - IconSize / 2);

    /** DoSpeedBook: the cursor centre of the readied spell's icon, or of the first slot when it is not listed. */
    internal static (int X, int Y) Cursor(ReadOnlySpan<ulong> masks, uint readied, NativeSpellColor readiedType)
    {
        var xo = StartX;
        var yo = StartY;
        var cursor = (X: xo + IconSize / 2, Y: yo - IconSize / 2);
        if (!IsValidSpell(readied)) return cursor;
        for (var type = 0; type < TypeCount; type++) {
            var mask = masks[type];
            ulong bit = 1;
            for (uint spell = 1; spell < SpellCount; spell++, bit <<= 1) {
                if ((mask & bit) == 0) continue;
                if (spell == readied && (NativeSpellColor)type == readiedType)
                    cursor = (xo + IconSize / 2, yo - IconSize / 2);
                Advance(ref xo, ref yo);
            }
            EndType(mask, ref xo, ref yo);
        }
        return cursor;
    }

    private static void Advance(ref int x, ref int y)
    {
        x -= IconSize;
        if (x != WrapX) return;
        x = StartX;
        y -= IconSize;
    }

    // A type with icons leaves a one-icon gap unless it ended a row.
    private static void EndType(ulong mask, ref int x, ref int y)
    {
        if (mask != 0 && x != StartX) x -= IconSize;
        if (x != WrapX) return;
        x = StartX;
        y -= IconSize;
    }

    /** GetSpellListSelection: the class skill (a host ID) is always readied as a skill. */
    internal static NativeSpellColor SelectionType(NativeSpeedbookItem item, uint abilitySpellId)
        => item.SpellId == NativeSpellIds.ToNative(abilitySpellId, CastSourceKind.Ability) ? NativeSpellColor.Skill : item.Type;

    /** The hovered icon as the host's spell ID and source kind, which cast sources and quick spells hold; null without one. */
    internal static (uint SpellId, CastSourceKind Kind)? Selection(IReadOnlyList<NativeSpeedbookItem> items, uint abilitySpellId)
    {
        for (var i = 0; i < items.Count; i++)
            if (items[i].Selected) {
                var kind = Kind(SelectionType(items[i], abilitySpellId));
                return (HostSpell(items[i], kind), kind);
            }
        return null;
    }

    internal static uint HostSpell(NativeSpeedbookItem item) => HostSpell(item, Kind(item.Type));
    private static uint HostSpell(NativeSpeedbookItem item, CastSourceKind kind) => NativeSpellIds.ToHost(item.SpellId, kind);

    /** DrawSpellList's SetSpellTrans choice: grey in town when the spell is not allowed there, and for level 0 spells. */
    internal static NativeSpellColor Trans(NativeSpellColor type, bool inTown, bool townAllowed, long spellLevel)
    {
        var trans = type;
        if (inTown && !townAllowed) trans = NativeSpellColor.Invalid;
        if (type == NativeSpellColor.Spell && spellLevel == 0) trans = NativeSpellColor.Invalid;
        return trans;
    }

    /** The hovered icon's DrawLargeSpellIconBorder colour, a raw palette index. */
    internal static int BorderColor(NativeSpellColor type, bool inTown) => type switch {
        NativeSpellColor.Skill => Pal16Yellow - 46,
        NativeSpellColor.Spell when !inTown => Pal16Blue + 5,
        NativeSpellColor.Scroll when !inTown => Pal16Red - 59,
        NativeSpellColor.Charges when !inTown => Pal16Orange + 5,
        _ => Pal16Gray + 5,
    };

    /** PrintSBookSpellType's label; Invalid draws none. */
    internal static string? Label(NativeSpellColor type) => type switch {
        NativeSpellColor.Skill => "Skill",
        NativeSpellColor.Spell => "Spell",
        NativeSpellColor.Scroll => "Scroll",
        NativeSpellColor.Charges => "Staff",
        _ => null,
    };

    /** PrintSBookSpellType: centred on the icon, aligned with its bottom. IsSmallFontTall uses -19. */
    internal static (int X, int Y) LabelPosition(NativeSpeedbookItem item, int lineWidth, bool tallFont = false)
        => (item.X + IconSize / 2 - lineWidth / 2, item.Y + (tallFont ? -19 : -15));

    /** PrintSBookHotkey: the icon's top-right corner. */
    internal static (int X, int Y) HotkeyPosition(int x, int y, int lineWidth)
        => (x + IconSize - (lineWidth + 5), y + 5 - IconSize);

    /** DrawSpellList's InfoString and AddInfoBoxString lines for the hovered icon. */
    internal static NativeSpeedbookInfo Info(NativeSpellColor type, uint spellId, string name, long spellLevel,
        int count, string? hotkeyName)
    {
        var lines = new List<string>(3);
        var title = "";
        switch (type) {
        case NativeSpellColor.Skill:
            title = $"{name} Skill";
            break;
        case NativeSpellColor.Spell:
            title = $"{name} Spell";
            if (spellId == 31) lines.Add("Damages undead only"); // SpellID::HolyBolt
            lines.Add(spellLevel == 0 ? "Spell Level 0 - Unusable" : $"Spell Level {spellLevel}");
            break;
        case NativeSpellColor.Scroll:
            title = $"Scroll of {name}";
            lines.Add(count == 1 ? $"{count} Scroll" : $"{count} Scrolls");
            break;
        case NativeSpellColor.Charges:
            title = $"Staff of {name}";
            lines.Add(count == 1 ? $"{count} Charge" : $"{count} Charges");
            break;
        }
        if (hotkeyName is not null) lines.Add($"Spell Hotkey {hotkeyName}");
        return new(title, lines);
    }
}
