using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Server.Protocol;

internal static partial class DiabloProtocolMapper
{
    internal static void ClearLiveObjectPresentation(Snapshot snapshot)
    {
        foreach (var value in snapshot.Objects) value.NativeAnimation = null;
    }

    private static ObjectAnimationSnapshot? ProjectObjectAnimation(DiabloObjectAnimationState? value)
        => value is { } cursor ? new() { Frame = checked((uint)cursor.Frame), Counter = checked((uint)cursor.Counter),
            Delay = checked((uint)cursor.Delay), Length = checked((uint)cursor.Length) } : null;

    private static DiabloObjectAnimationState? RestoreObjectAnimation(ObjectAnimationSnapshot? value)
    {
        AuthoritativeObjectAnimationState.Validate(value);
        return value is null ? null : new((int)value.Frame, (int)value.Counter, (int)value.Delay, (int)value.Length);
    }
}
