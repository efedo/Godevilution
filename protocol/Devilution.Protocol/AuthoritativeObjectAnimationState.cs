using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** Structural admission for the live native _oAnimFrame/_oAnimCnt cursor. Native delay zero advances each tick. */
public static class AuthoritativeObjectAnimationState
{
    public static bool IsValid(ObjectAnimationSnapshot? value) => value is null || value.Length is >= 1 and <= 64
        && value.Frame >= 1 && value.Frame <= value.Length && value.Delay <= 1000
        && value.Counter < Math.Max(1U, value.Delay);

    public static void Validate(ObjectAnimationSnapshot? value)
    {
        if (!IsValid(value)) throw new InvalidDataException("The authoritative snapshot contains an invalid native object animation cursor.");
    }
}
