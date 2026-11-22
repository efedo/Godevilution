namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativePopulationBindings
{
    /** Immutable initialization is sufficient only for objects whose animation never changes on operation. */
    internal DiabloObjectAnimationState? CaptureObjectAnimation(uint entityId, ulong tick)
        => objectRows.TryGetValue(entityId, out var initial) ? DiabloObjectAnimationState.FromInitial(initial, tick) : null;

    internal void StartObjectOperationAnimation(AuthoritativeWorldObject value, ulong tick)
    {
        // Native OperateShrine starts delay one, OperateGoatShrine changes it to two; cauldrons stop at frame three.
        if (value.NativeObjectId is not (59 or 60 or 79) || !objectRows.TryGetValue(value.EntityId, out var raw)) return;
        var current = CaptureObjectAnimation(value.EntityId, tick);
        var cursor = DiabloObjectAnimationState.FromLive(1, current is { } live ? (uint)live.Frame : raw.AnimFrame,
            current?.Counter ?? raw.AnimCount, value.NativeObjectId == 79 ? 2 : 1, raw.AnimLength);
        if (cursor is { } start) value.NativeOperationAnimation = new(start, tick, value.NativeObjectId != 79);
    }
}

public sealed partial class DiabloWorldState
{
    internal void StartNativeObjectOperationAnimation(AuthoritativeWorldObject value, ulong tick)
    {
        if (value.Activated) NativePopulationForLevel(value.LevelId)?.StartObjectOperationAnimation(value, tick);
    }

    internal DiabloObjectAnimationState? CaptureNativeObjectAnimation(AuthoritativeWorldObject value, ulong tick)
    {
        if (NativePopulationForLevel(value.LevelId) is not { } owner) return null;
        // Native OperateSarcophagus/BreakBarrel mutate these retained live cursors, not the generated rows.
        if (nativeSarcophagiByEntityId.TryGetValue(value.EntityId, out var sarc))
            return DiabloObjectAnimationState.FromLive(sarc.AnimationFlag, sarc.AnimationFrame, sarc.AnimationCount, sarc.AnimationDelay, sarc.InitialAnimationLength);
        if (nativeBarrelsByEntityId.TryGetValue(value.EntityId, out var barrel))
            return DiabloObjectAnimationState.FromLive(barrel.AnimationFlag, barrel.AnimationFrame, barrel.AnimationCount, barrel.AnimationDelay, barrel.InitialAnimationLength);
        if (value.Activated && value.NativeObjectId == 80) return null; // Native OperateCauldron disables its ambient animation.
        if (value.Activated && value.NativeOperationAnimation is { } operation) return operation.At(tick);
        if (owner.CatacombsQuests?.IsDeferredObject(value.NativeObjectId, value.PositionX, value.PositionY) == true)
            return ProjectsCatacombsQuestObject(value)
                ? DiabloObjectAnimationState.FromLive(1, (uint)value.AnimationFrame, 0, 1, 9)?.Advance(tick) : null;
        return value.Destroyed ? null : owner.CaptureObjectAnimation(value.EntityId, tick);
    }
}
