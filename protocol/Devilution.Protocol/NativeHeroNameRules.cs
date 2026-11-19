#if DEVILUTION_DOMAIN
namespace Devilution.Domain.Protocol;
#else
namespace Devilution.Protocol;
#endif

/** DiabloUI UiValidPlayerName, bounded by the saved name's terminating byte. */
public static class NativeHeroNameRules
{
    public const int MaximumLength = 31;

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
