using System.Text;

#if DEVILUTION_DOMAIN
namespace Devilution.Domain.Protocol;
#else
namespace Devilution.Protocol;
#endif

/** DiabloUI UiValidPlayerName, bounded by the saved name's terminating byte. */
public static class NativeHeroNameRules
{
    public const int MaximumLength = 31;
    // hero_selection.cpp limits UiEdit to the 15 bytes available to the original hero selector.
    public const int MaximumCreationLength = 15;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool IsValidCreationName(string? name, bool multiplayer)
        => IsValidSavedName(name, MaximumCreationLength) && (!multiplayer || IsValid(name));

    /** Single-player names bypass UiValidPlayerName but must fit and render as saved text. */
    public static bool IsValidSavedName(string? name) => IsValidSavedName(name, MaximumLength);

    private static bool IsValidSavedName(string? name, int limit)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Any(char.IsControl)) return false;
        try { return StrictUtf8.GetByteCount(name) <= limit; }
        catch (EncoderFallbackException) { return false; }
    }

    private const string ForbiddenCharacters = ",<>%&\\\"?*#/: ";

    private static readonly string[] EncodedForbiddenNames = [
        "gvdl",
        "dvou",
        "tiju",
        "cjudi",
        "bttipmf",
        "ojhhfs",
        "cmj{{bse",
        "benjo",
    ];

    public static bool IsValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaximumLength)
            return false;
        if (name.Any(character => character is < (char)0x21 or > (char)0x7e
                || ForbiddenCharacters.Contains(character))) {
            return false;
        }

        var shifted = string.Create(name.Length, name, static (characters, source) => {
            for (var index = 0; index < source.Length; index++)
                characters[index] = checked((char)(source[index] + 1));
        });
        return !EncodedForbiddenNames.Any(forbidden =>
            shifted.Contains(forbidden, StringComparison.Ordinal));
    }
}
