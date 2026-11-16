namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativePopulationBindings
{
    /** Read-only projection of the retained generator fields: drawing never consumes native RNG or mutates this owner. */
    internal DiabloObjectAnimationState? CaptureObjectAnimation(uint entityId, ulong tick)
        => objectRows.TryGetValue(entityId, out var initial) ? DiabloObjectAnimationState.FromInitial(initial, tick) : null;
}

public sealed partial class DiabloWorldState
{
    internal DiabloObjectAnimationState? CaptureNativeObjectAnimation(AuthoritativeWorldObject value, ulong tick)
        => value.Destroyed ? null : NativePopulationForLevel(value.LevelId)?.CaptureObjectAnimation(value.EntityId, tick);
}
