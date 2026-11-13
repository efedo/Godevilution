namespace Devilution.Diablo;

/** Native MonsterGraphic sheet numbers; this cursor is presentation-only. */
public enum AuthoritativeMonsterGraphic
{
    Stand = 1,
    Walk = 2,
    Attack = 3,
    GotHit = 4,
    Death = 5,
    Special = 6,
}

public sealed record DiabloMonsterAnimationState(
    AuthoritativeMonsterGraphic Graphic, int Frame, int FrameTick, int TicksPerFrame, int FrameCount)
{
    /** Native LOCK_ANIMATION playback; the frame already counts down when this is true. */
    public bool Reverse { get; init; }

    public void Validate()
    {
        if (!Enum.IsDefined(Graphic) || FrameCount is < 1 or > sbyte.MaxValue
            || TicksPerFrame is < 0 or > sbyte.MaxValue || Frame < 0 || Frame >= FrameCount
            || FrameTick < 0 || (TicksPerFrame == 0 ? FrameTick != 0 : FrameTick >= TicksPerFrame))
            throw new InvalidDataException("Native monster presentation animation is outside its graphic or cursor bounds.");
    }
}
