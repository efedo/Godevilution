using Devilution.Protocol.V1;

namespace Devilution.Server.Protocol;

/** Presentation-only metadata is bounded independently of canonical gameplay hashing. */
public static class AuthoritativeMonsterPresentationValidator
{
    public static void Validate(MonsterSnapshot monster)
    {
        if (monster.HasNativeMonsterType && (monster.NativeMonsterType > 137 || !monster.NativeInitializationPresent)
            || monster.HasNativeUniqueType && (!monster.HasNativeMonsterType || monster.NativeUniqueType > 99 || !monster.IsUnique)
            || monster.Animation is not null && !monster.HasNativeMonsterType)
            throw new InvalidDataException("Native monster presentation identity is outside its native catalog or initialization.");
        if (monster.Animation is { } animation) ValidateAnimation(animation);
    }

    public static void Validate(CorpseSnapshot corpse)
    {
        if (corpse.HasNativeMonsterType != corpse.HasDirection || corpse.HasNativeMonsterType && corpse.NativeMonsterType > 137
            || corpse.HasDirection && corpse.Direction is < 0 or > 7
            || corpse.HasNativeUniqueType && (!corpse.HasNativeMonsterType || corpse.NativeUniqueType > 99)
            || corpse.NativeStoneShatter && (!corpse.HasNativeMonsterType || corpse.Animation is not null)
            || corpse.NativeShatter is { } shatter && (!corpse.NativeStoneShatter || shatter.Frame > 11
                || shatter.PositionX is < 0 or >= 112 || shatter.PositionY is < 0 or >= 112))
            throw new InvalidDataException("Native corpse presentation is outside its native catalog or direction.");
        if (corpse.Animation is { } animation) {
            ValidateAnimation(animation);
            if (!corpse.HasNativeMonsterType || animation.Graphic != MonsterGraphic.Death
                || animation.Frame == animation.FrameCount - 1 || animation.TicksPerFrame == 0 || animation.Reverse)
                throw new InvalidDataException("A native corpse death cursor requires its art identity and an unfinished Death frame.");
        }
    }

    public static void ValidateAnimation(MonsterAnimationSnapshot animation)
    {
        if (animation.Graphic is < MonsterGraphic.Stand or > MonsterGraphic.Special || !Enum.IsDefined(animation.Graphic)
            || animation.FrameCount is < 1 or > 127U || animation.TicksPerFrame > 127U
            || animation.Frame >= animation.FrameCount
            || (animation.TicksPerFrame == 0 ? animation.FrameTick != 0 : animation.FrameTick >= animation.TicksPerFrame))
            throw new InvalidDataException("Native monster presentation animation is outside its graphic or cursor bounds.");
    }
}
