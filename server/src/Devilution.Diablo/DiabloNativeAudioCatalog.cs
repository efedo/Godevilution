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

    // Town greetings carry native _speech_id values even in quest-disabled profiles.
    // Fill the runtime message catalog from the ordered native table so the same row owns text and speech.
    internal static AuthoritativeDialogueMessageCatalog? IncludeTownGreetings(
        AuthoritativeDialogueMessageCatalog? authored, AuthoritativeTownerGreetingCatalog? greetings)
    {
        if (greetings is null) return authored;

        var rows = DialogueTable.Value.Rows;
        var definitions = authored?.Definitions ?? [];
        var symbols = definitions.Select(message => message.Symbol).ToHashSet(StringComparer.Ordinal);
        var missing = new List<AuthoritativeDialogueMessage>();
        foreach (var id in greetings.Definitions.Where(greeting => greeting.LevelId == AuthoritativeNativeTownCatalog.TownLevelId)
            .Select(greeting => greeting.MessageId).Distinct()) {
            if (id >= rows.Count || authored?.TryGet(id, out _) == true)
                continue;

            var symbol = rows[id].Required("txtstrid");
            var text = Optional(rows[id], "txtstr");
            if (!string.IsNullOrWhiteSpace(text) && symbols.Add(symbol))
                missing.Add(new(id, symbol, text.Replace("\\n", "\n", StringComparison.Ordinal)));
        }
        return missing.Count == 0 ? authored : new(definitions.Concat(missing));
    }

    internal static AuthoritativeDialogueMessageCatalog WithBetrayerDialogue(AuthoritativeDialogueMessageCatalog? authored)
    {
        int[] messages = [AuthoritativeBetrayer.CainIntroduction, AuthoritativeBetrayer.CainCompletion, AuthoritativeBetrayer.Greeting];
        return new((authored?.Definitions ?? []).Where(row => !messages.Contains(row.MessageId))
            .Concat(messages.Select(id => {
                var row = DialogueTable.Value.Rows[id];
                return new AuthoritativeDialogueMessage(id, row.Required("txtstrid"),
                    row.Required("txtstr").Replace("\\n", "\n", StringComparison.Ordinal));
            })));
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
