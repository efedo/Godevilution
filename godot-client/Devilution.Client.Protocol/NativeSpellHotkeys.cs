using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Native hotkeys remember spell and source kind even when the source is temporarily unavailable. */
public sealed class NativeSpellHotkeys
{
    public const string Section = "spell_hotkeys";
    private readonly (uint SpellId, CastSourceKind Source)[] slots = new (uint, CastSourceKind)[12];

    public static string? SettingsKey(Guid? heroId, string? host, int port, string? resumeToken)
    {
        if (heroId is { } hero) return hero.ToString("N");
        if (string.IsNullOrEmpty(resumeToken)) return null;
        var session = FormattableString.Invariant($"{host?.Trim().ToUpperInvariant()}:{port}\n{resumeToken}");
        return "session_" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(session)));
    }

    public bool Assign(int slot, AuthoritativeSpellSource spell)
    {
        var identity = (spell.SpellId, spell.Kind);
        if (slots[slot] == identity) return false;
        var previous = Array.IndexOf(slots, identity);
        if (previous >= 0) slots[previous] = default;
        slots[slot] = identity;
        return true;
    }

    public (uint SpellId, CastSourceKind Source) this[int slot] => slots[slot];

    public int Count => slots.Length;

    /** GetHotkeyName: the first slot holding this spell and type, or -1. */
    public int SlotOf(uint spellId, CastSourceKind kind) => spellId == 0 ? -1 : Array.IndexOf(slots, (spellId, kind));

    /** spell_list.cpp SetSpeedSpell: the same spell on the same slot unsets it; otherwise the spell moves to the slot. */
    public void SetSpeedSpell(int slot, uint spellId, CastSourceKind kind)
    {
        var identity = (spellId, kind);
        if (slots[slot] == identity) {
            slots[slot] = default;
            return;
        }
        for (var i = 0; i < slots.Length; i++)
            if (slots[i] == identity) slots[i] = default;
        slots[slot] = identity;
    }

    /**
     * diablo.cpp CycleSpellHotkeys: the next (or previous) valid slot after the one holding the readied spell, wrapping;
     * the first (or last) valid slot when none holds it. Returns -1 when no slot is valid.
     */
    public int Cycle(bool next, Func<uint, CastSourceKind, bool> valid, uint readiedSpell, CastSourceKind readiedKind)
    {
        Span<int> validSlots = stackalloc int[slots.Length];
        var count = 0;
        var current = -1;
        for (var slot = 0; slot < slots.Length; slot++) {
            var (spell, kind) = slots[slot];
            if (spell == 0 || !valid(spell, kind)) continue;
            if (spell == readiedSpell && kind == readiedKind) current = count;
            validSlots[count++] = slot;
        }
        if (count == 0) return -1;
        var index = current < 0 ? (next ? 0 : count - 1)
            : next ? (current == count - 1 ? 0 : current + 1)
            : (current == 0 ? count - 1 : current - 1);
        return validSlots[index];
    }

    /** ToggleSpell readies; native QuickCast casts without changing the readied spell. */
    public void Activate(int slot, IReadOnlyList<AuthoritativeSpellSource> sources, bool quickCast,
        Action<AuthoritativeSpellSource, bool> ready, Action<AuthoritativeSpellSource> cast)
    {
        var identity = slots[slot];
        var spell = sources.FirstOrDefault(source => (source.SpellId, source.Kind) == identity);
        if (spell is null) return;
        if (quickCast) cast(spell);
        else ready(spell, false);
    }

    public static NativeSpellHotkeys Load(IClientSettingsStore store, string key)
    {
        var hotkeys = new NativeSpellHotkeys();
        if (!store.TryGetString(Section, key, out var saved) || string.IsNullOrEmpty(saved)) return hotkeys;
        var values = saved.Split(',', hotkeys.slots.Length + 1);
        if (values.Length != hotkeys.slots.Length) return hotkeys;

        for (var slot = 0; slot < values.Length; slot++) {
            var fields = values[slot].Split(':', 2);
            if (fields.Length == 2 && uint.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out var spell)
                && spell != 0 && int.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out var kind)
                && kind is >= (int)CastSourceKind.Ability and <= (int)CastSourceKind.ConsumableItem)
                hotkeys.slots[slot] = (spell, (CastSourceKind)kind);
        }
        return hotkeys;
    }

    public void Save(IClientSettingsStore store, string key)
        => store.SetString(Section, key, string.Join(',', slots.Select(slot => slot.SpellId == 0 ? ""
            : FormattableString.Invariant($"{slot.SpellId}:{(int)slot.Source}"))));
}
