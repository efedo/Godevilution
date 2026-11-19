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
    private static readonly Lazy<Dictionary<string, string>> DialogueSounds = new(() => Load("Dialogue.tsv").Rows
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

    internal static string? Hero(uint classId, string speech) => classId < ClassNames.Length
        ? HeroSounds.Value[classId].GetValueOrDefault(speech) : null;

    internal static string? Missile(string nativeId, bool impact)
        => MissileSounds.Value.TryGetValue(nativeId, out var sounds) ? impact ? sounds.Hit : sounds.Cast : null;

    // A few sound-only draws (e.g. the hero's swing) are absent from the gameplay port.
    // Preview RndSFX's choice on the current seed without advancing that gameplay stream.
    internal static string? PreviewVariant(string? sound, uint state, int variants)
    {
        if (sound is null)
            return null;
        return Variant(sound, PreviewChoice(state, variants));
    }

    internal static int PreviewChoice(uint state, int variants)
    {
        var next = unchecked((int)(0x015A4E35U * state + 1U));
        return next == int.MinValue ? 0 : (Math.Abs(next) >> 16) % variants;
    }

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
