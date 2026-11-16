namespace Devilution.Diablo;

/** Runtime disposition of a generated Gargoyle statue's native special animation. */
public enum AuthoritativeNativeMonsterPhaseState : byte
{
    Frozen = 0,
    Playing = 1,
    Completed = 2,
    Interrupted = 3,
}

/** Detached, identity-bound cursor for one generated L5-L8 Gargoyle. */
public sealed record AuthoritativeNativeMonsterPhase(
    int NativeSlot,
    uint EntityId,
    uint LevelId,
    int NativeTypeId,
    string MetadataFingerprint,
    int FrameCount,
    int TicksPerFrame,
    int FrameIndex,
    int TickCounter,
    AuthoritativeNativeMonsterPhaseState State)
{
    public void ValidateShape()
    {
        if (NativeSlot is < 0 or >= AuthoritativeCathedralThemeRoomState.MonsterCapacity
            || EntityId == 0 || LevelId == 0
            || NativeTypeId is < 0 or >= AuthoritativeCathedralRawMonsterDefinition.RawCatalogCount
            || !AuthoritativeNativeMonsterInitialization.IsFingerprint(MetadataFingerprint)
            || FrameCount is < 1 or > sbyte.MaxValue
            || TicksPerFrame is < 1 or > sbyte.MaxValue
            || FrameIndex < 0 || FrameIndex >= FrameCount
            || TickCounter < 0 || TickCounter >= TicksPerFrame
            || !Enum.IsDefined(State)
            || (State is AuthoritativeNativeMonsterPhaseState.Frozen
                or AuthoritativeNativeMonsterPhaseState.Completed
                or AuthoritativeNativeMonsterPhaseState.Interrupted)
                && (FrameIndex != 0 || TickCounter != 0))
            throw new InvalidDataException("A Catacombs monster animation phase is outside its bound native identity or cursor.");
    }

    internal AuthoritativeNativeMonsterPhase Advance()
    {
        ValidateShape();
        if (State != AuthoritativeNativeMonsterPhaseState.Playing)
            return this;
        if (FrameIndex == FrameCount - 1)
            return this with {
                FrameIndex = 0,
                TickCounter = 0,
                State = AuthoritativeNativeMonsterPhaseState.Completed,
            };
        if (TickCounter + 1 < TicksPerFrame)
            return this with { TickCounter = TickCounter + 1 };
        if (FrameIndex + 1 < FrameCount)
            return this with { FrameIndex = FrameIndex + 1, TickCounter = 0 };
        throw new InvalidOperationException("A Catacombs special cursor exceeded its native terminal frame.");
    }

    internal AuthoritativeNativeMonsterPhase Start()
    {
        ValidateShape();
        return State == AuthoritativeNativeMonsterPhaseState.Frozen
            ? this with { State = AuthoritativeNativeMonsterPhaseState.Playing }
            : this;
    }

    internal AuthoritativeNativeMonsterPhase Interrupt()
    {
        ValidateShape();
        return State is AuthoritativeNativeMonsterPhaseState.Frozen
                or AuthoritativeNativeMonsterPhaseState.Playing
            ? this with {
                FrameIndex = 0,
                TickCounter = 0,
                State = AuthoritativeNativeMonsterPhaseState.Interrupted,
            }
            : this;
    }
}
