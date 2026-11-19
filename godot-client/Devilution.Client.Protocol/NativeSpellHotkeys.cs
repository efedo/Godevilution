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
