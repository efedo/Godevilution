using Devilution.Domain.Protocol;

namespace Devilution.Diablo;

/** Native-compatible character-name validation and PvP-ear identity encoding. */
public static class DiabloPlayerName
{
    public const int MaximumLength = NativeHeroNameRules.MaximumLength;

    public static bool IsValid(string? name) => NativeHeroNameRules.IsValid(name);

    public static string RequireValid(string? name, string parameterName)
    {
        if (!IsValid(name)) {
            throw new InvalidDataException(
                $"Character name '{name}' is outside the native multiplayer name rules ({parameterName}).");
        }
        return name!;
    }

    internal static string RequireValidSavedName(string name, string parameterName)
        => NativeHeroNameRules.IsValidSavedName(name) ? name
            : throw new InvalidDataException($"Character name is outside the saved-name limit ({parameterName}).");

    public static (uint CreateInfo, uint Seed) EncodeEarIdentity(string name)
    {
        RequireValid(name, nameof(name));
        Span<byte> bytes = stackalloc byte[6];
        for (var index = 0; index < Math.Min(name.Length, bytes.Length); index++)
            bytes[index] = checked((byte)name[index]);
        return (
            checked((uint)(bytes[0] << 8 | bytes[1])),
            (uint)bytes[2] << 24
                | (uint)bytes[3] << 16
                | (uint)bytes[4] << 8
                | bytes[5]);
    }
}
