using System.Text.Json;

namespace Devilution.Client.Protocol;

public readonly record struct NativeClientLocale(string Code, string Name, bool Available);

/** The locale choices in options.cpp, backed by the project's open translation catalogs. */
public static class NativeClientLanguage
{
    private const string ResourcePrefix = "NativeLocale.";
    private static readonly HashSet<string> Catalogs = typeof(NativeClientLanguage).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal))
        .Select(name => name[ResourcePrefix.Length..]).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<NativeClientLocale> Choices { get; } = Array.AsReadOnly(new (string Code, string Name)[] {
        ("da", "Dansk"), ("de", "Deutsch"), ("et", "Eesti"), ("en", "English"),
        ("es", "Espa?ol"), ("fr", "Fran?ais"), ("hr", "Hrvatski"), ("it", "Italiano"),
        ("hu", "Magyar"), ("pl", "Polski"), ("pt_BR", "Portugu?s do Brasil"), ("ro", "Rom?n?"),
        ("fi", "Suomi"), ("sv", "Svenska"), ("tr", "T?rk?e"), ("cs", "?e?tina"),
        ("el", "????????"), ("be", "??????????"), ("bg", "?????????"), ("ru", "???????"),
        ("uk", "??????????"), ("ja", "???"), ("ko", "???"), ("zh_CN", "????"),
        ("zh_TW", "????"),
    }.Select(locale => new NativeClientLocale(locale.Code, locale.Name, Available(locale.Code))).ToArray());

    public static string Resolve(string? requested, Func<string, bool>? available = null)
    {
        if (string.IsNullOrWhiteSpace(requested)) return "en";
        available ??= Available;
        var code = requested.Trim().Replace('-', '_');
        var exact = Choices.FirstOrDefault(choice => string.Equals(choice.Code, code, StringComparison.OrdinalIgnoreCase));
        if (exact.Code is not null && available(exact.Code)) return exact.Code;
        var split = code.IndexOf('_');
        if (split < 0) return "en";
        var neutral = Choices.FirstOrDefault(choice =>
            string.Equals(choice.Code, code[..split], StringComparison.OrdinalIgnoreCase));
        return neutral.Code is not null && available(neutral.Code) ? neutral.Code : "en";
    }

    public static IReadOnlyDictionary<string, string> Load(string requested)
    {
        using var stream = typeof(NativeClientLanguage).Assembly.GetManifestResourceStream(ResourcePrefix + Resolve(requested));
        if (stream is null) return new Dictionary<string, string>();
        using var reader = new StreamReader(stream);
        return ReadMessages(reader);
    }

    /** UI labels use the ordinary singular gettext entries, with English fallback. */
    public static IReadOnlyDictionary<string, string> ReadMessages(TextReader reader)
    {
        var messages = new Dictionary<string, string>(StringComparer.Ordinal);
        string? id = null, translation = null;
        var contextual = false;
        var fuzzy = false;
        var part = 0;
        void Finish()
        {
            if (!contextual && !fuzzy && id is { Length: > 0 } && translation is { Length: > 0 })
                messages[id] = translation;
            id = translation = null;
            contextual = fuzzy = false;
            part = 0;
        }
        while (reader.ReadLine() is { } raw) {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) {
                if (id is not null || line.Length == 0) Finish();
                if (line.StartsWith("#,", StringComparison.Ordinal) && line.Contains("fuzzy", StringComparison.Ordinal))
                    fuzzy = true;
                continue;
            }
            if (line.StartsWith("msgctxt ", StringComparison.Ordinal)) {
                if (id is not null) Finish();
                contextual = true;
                part = 0;
            } else if (line.StartsWith("msgid ", StringComparison.Ordinal)) {
                if (id is not null) Finish();
                id = Unquote(line[6..]);
                part = 1;
            } else if (line.StartsWith("msgstr ", StringComparison.Ordinal)) {
                translation = Unquote(line[7..]);
                part = 2;
            } else if (line.StartsWith('"')) {
                if (part == 1) id += Unquote(line);
                if (part == 2) translation += Unquote(line);
            } else {
                part = 0;
            }
        }
        Finish();
        return messages;
    }

    private static string? Unquote(string line)
    {
        try { return JsonSerializer.Deserialize<string>(line); }
        catch (JsonException) { return null; }
    }

    private static bool Available(string code) => code == "en" || Catalogs.Contains(code);
}
