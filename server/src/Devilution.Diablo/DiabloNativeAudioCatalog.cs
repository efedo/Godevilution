using Devilution.Data;

namespace Devilution.Diablo;

/** Presentation-only lookups from the same public tables the native game loads. */
internal static partial class DiabloNativeAudioCatalog
{
    private static readonly Lazy<string[]> Effects = new(() => Load("Effects.tsv").Rows
        .Select(row => row.Required("id")).ToArray());
    private static readonly Lazy<string[]> SpellSounds = new(() => Load("Spells.tsv").Rows
        .Select(row => Optional(row, "soundId")).ToArray());
    private static readonly Lazy<Dictionary<string, (string Cast, string Hit)>> MissileSounds = new(() =>
        Load("Missiles.tsv").Rows.ToDictionary(row => row.Required("id"),
            row => (Optional(row, "castSound"), Optional(row, "hitSound")), StringComparer.Ordinal));
    private static readonly Lazy<TsvTable> DialogueTable = new(() => Load("Dialogue.tsv"));
    private static readonly Lazy<Dictionary<string, string>> DialogueSounds = new(() => DialogueTable.Value.Rows
        .ToDictionary(row => row.Required("txtstrid"), row => Optional(row, "sfxnr"), StringComparer.Ordinal));
    private static readonly string[] ClassNames = ["warrior", "rogue", "sorcerer", "monk", "bard", "barbarian"];
    private static readonly Lazy<Dictionary<string, string>[]> HeroSounds = new(() => ClassNames
        .Select(name => Load(name + "\\sounds.tsv").Rows
            .ToDictionary(row => row.Required("speech"), row => row.Required("sfx"), StringComparer.Ordinal))
        .ToArray());

    internal static string? Spell(uint nativeSpellId) => nativeSpellId != 0 && nativeSpellId <= SpellSounds.Value.Length
        ? SpellSounds.Value[nativeSpellId - 1] : null;

    internal static string? Dialogue(string symbol, uint? classId = null)
    {
        var sound = DialogueSounds.Value.GetValueOrDefault(symbol);
        if (classId is not { } nativeClass)
            return sound;

        // Native InitQTextMsg recasts lore books in the hearing hero's voice.
        var speech = sound switch {
            "Warrior1" => "ChamberOfBoneLore",
            "Warrior10" => "ValorLore",
            "Warrior11" => "HallsOfTheBlindLore",
            "Warrior12" => "WarlordOfBloodLore",
            "Warrior54" => "InSpirituSanctum",
            "Warrior55" => "PraedictumOtium",
            "Warrior56" => "EfficioObitusUtInimicus",
            _ => null,
        };
        return speech is null ? sound : Hero(nativeClass, speech);
    }

    /** towner.cpp TownerTalk supplies these native greetings. The public text table is in _speech_id order. */
    internal static AuthoritativeDialogueMessage? TownerGreeting(int towner, int messageId)
    {
        var expected = towner switch {
            0 => "TEXT_GRISWOLD1",
            1 => "TEXT_PEPIN1",
            3 => "TEXT_OGDEN1",
            4 => "TEXT_STORY1",
            5 => "TEXT_FARNHAM1",
            6 => "TEXT_ADRIA1",
            7 => "TEXT_GILLIAN1",
            8 => "TEXT_WIRT1",
            _ => null,
        };
        if (expected is null || (uint)messageId >= DialogueTable.Value.Rows.Count) return null;
        var row = DialogueTable.Value.Rows[messageId];
        return row.Required("txtstrid") == expected
            ? new(messageId, expected, row.Required("txtstr").Replace("\\n", "\n", StringComparison.Ordinal))
            : null;
    }

    internal static string? Hero(uint classId, string speech) => classId < ClassNames.Length
        ? HeroSounds.Value[classId].GetValueOrDefault(speech) : null;

    internal static string? Missile(string nativeId, bool impact)
        => MissileSounds.Value.TryGetValue(nativeId, out var sounds) ? impact ? sounds.Hit : sounds.Cast : null;

    internal static string? Variant(string? sound, int choice)
    {
        if (sound is null)
            return null;
        var index = Array.IndexOf(Effects.Value, sound);
        return index >= 0 && index + choice < Effects.Value.Length ? Effects.Value[index + choice] : sound;
    }

    private static string Optional(TsvRow row, string column)
        => row.TryGet(column, out var value) ? value : "";

    private static TsvTable Load(string name)
    {
        var assembly = typeof(DiabloNativeAudioCatalog).Assembly;
        using var stream = assembly.GetManifestResourceStream("NativeAudio." + name)
            ?? assembly.GetManifestResourceStream("NativeAudio." + name.Replace('\\', '/'))
            ?? throw new InvalidDataException($"Missing native audio metadata '{name}'.");
        using var reader = new StreamReader(stream);
        return TsvTable.Parse(name, reader.ReadToEnd());
    }
}
