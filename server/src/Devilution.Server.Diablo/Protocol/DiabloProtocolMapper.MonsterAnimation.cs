using Devilution.Diablo;
using Devilution.Protocol.V1;

namespace Devilution.Server.Protocol;

internal static partial class DiabloProtocolMapper
{
    private static void ApplyNativeMonsterPresentation(DiabloMonsterState source, MonsterSnapshot target)
    {
        if (source.NativeMonsterType is { } type) target.NativeMonsterType = type;
        if (source.NativeUniqueType is { } unique) target.NativeUniqueType = unique;
        if (source.Animation is { } animation) {
            animation.Validate();
            if (source.NativeMonsterType is null)
                throw new InvalidDataException("A native monster animation requires its native type.");
            target.Animation = ToNativeMonsterAnimation(animation);
        }
        AuthoritativeMonsterPresentationValidator.Validate(target);
    }

    private static MonsterAnimationSnapshot ToNativeMonsterAnimation(DiabloMonsterAnimationState animation)
    {
        animation.Validate();
        return new() {
            Graphic = (MonsterGraphic)animation.Graphic, Frame = (uint)animation.Frame,
            FrameTick = (uint)animation.FrameTick, TicksPerFrame = (uint)animation.TicksPerFrame,
            FrameCount = (uint)animation.FrameCount, Reverse = animation.Reverse,
        };
    }

    private static DiabloMonsterAnimationState? ReadNativeCorpseAnimation(CorpseSnapshot source)
    {
        AuthoritativeMonsterPresentationValidator.Validate(source);
        return source.Animation is { } value ? new DiabloMonsterAnimationState((AuthoritativeMonsterGraphic)value.Graphic,
            (int)value.Frame, (int)value.FrameTick, (int)value.TicksPerFrame, (int)value.FrameCount) { Reverse = value.Reverse } : null;
    }

    private static DiabloCorpseNativeArt? ReadNativeCorpseArt(CorpseSnapshot source)
    {
        AuthoritativeMonsterPresentationValidator.Validate(source);
        return source.HasNativeMonsterType ? new DiabloCorpseNativeArt(source.NativeMonsterType,
            source.HasNativeUniqueType ? source.NativeUniqueType : null, source.Direction) { StoneShatter = source.NativeStoneShatter } : null;
    }

    private static DiabloMonsterAnimationState? ReadNativeMonsterAnimation(MonsterSnapshot source)
    {
        AuthoritativeMonsterPresentationValidator.Validate(source);
        return source.Animation is { } value ? new DiabloMonsterAnimationState((AuthoritativeMonsterGraphic)value.Graphic,
            (int)value.Frame, (int)value.FrameTick, (int)value.TicksPerFrame, (int)value.FrameCount) { Reverse = value.Reverse } : null;
    }
}
