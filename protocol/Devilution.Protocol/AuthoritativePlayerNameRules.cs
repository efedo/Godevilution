namespace Devilution.Protocol;

/** Shared wire-level shape rules for optional authoritative player names. */
public static class AuthoritativePlayerNameRules
{
    public const int MaximumLength = NativeHeroNameRules.MaximumLength;

    /** The optional wire name is empty or a valid saved name. New multiplayer names have additional rules. */
    public static bool IsValidShape(string? name, bool multiplayer = false)
        => name == "" || NativeHeroNameRules.IsValidSavedName(name)
            && (!multiplayer || name!.All(character => character is >= '!' and <= '~'));
}
