namespace Devilution.Diablo;

/** Live animation cannot change gameplay record identity. */
public sealed partial record DiabloObjectState
{
    public bool Equals(DiabloObjectState? other)
        => ReferenceEquals(this, other) || other is not null
            && EntityId == other.EntityId
            && ObjectId == other.ObjectId
            && LevelId == other.LevelId
            && PositionX == other.PositionX
            && PositionY == other.PositionY
            && Activated == other.Activated
            && QuestId == other.QuestId
            && EffectKind == other.EffectKind
            && EffectAmount == other.EffectAmount
            && QuestProgressAmount == other.QuestProgressAmount
            && MissilePassable == other.MissilePassable
            && Breakable == other.Breakable
            && Destroyed == other.Destroyed
            && TrapArmed == other.TrapArmed
            && IsShrine == other.IsShrine
            && QuestTransitionKind == other.QuestTransitionKind
            && QuestTransitionAmount == other.QuestTransitionAmount
            && QuestTransitionRequiredVariable1 == other.QuestTransitionRequiredVariable1
            && QuestTransitionRequiredVariable2 == other.QuestTransitionRequiredVariable2
            && RewardKind == other.RewardKind
            && RewardId == other.RewardId
            && RewardItemLevel == other.RewardItemLevel
            && RewardOffsetX == other.RewardOffsetX
            && RewardOffsetY == other.RewardOffsetY
            && RewardOriginKind == other.RewardOriginKind
            && RewardSetLevelId == other.RewardSetLevelId
            && ProjectileTargetOffsetX == other.ProjectileTargetOffsetX
            && ProjectileTargetOffsetY == other.ProjectileTargetOffsetY
            && QuestSequenceFollowUpKind == other.QuestSequenceFollowUpKind
            && QuestSequenceFollowUpAmount == other.QuestSequenceFollowUpAmount
            && QuestSequenceFollowUpOffsetX == other.QuestSequenceFollowUpOffsetX
            && QuestSequenceFollowUpOffsetY == other.QuestSequenceFollowUpOffsetY
            && ProjectileSourceKind == other.ProjectileSourceKind
            && QuestSequenceFollowUpWorldMutationId == other.QuestSequenceFollowUpWorldMutationId
            && ActivateOnOccupancy == other.ActivateOnOccupancy
            && RequiredActivatedLinkedObjects == other.RequiredActivatedLinkedObjects
            && NativeObjectId == other.NativeObjectId
            && PresentationKind == other.PresentationKind
            && HideWhenActivated == other.HideWhenActivated
            && AnimationFrame == other.AnimationFrame
            && ActivatedAnimationFrame == other.ActivatedAnimationFrame
            && NativeRandomSeed == other.NativeRandomSeed
            && DialogueMessageId == other.DialogueMessageId;

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EntityId);
        hash.Add(ObjectId);
        hash.Add(LevelId);
        hash.Add(PositionX);
        hash.Add(PositionY);
        hash.Add(Activated);
        hash.Add(QuestId);
        hash.Add(EffectKind);
        hash.Add(EffectAmount);
        hash.Add(QuestProgressAmount);
        hash.Add(MissilePassable);
        hash.Add(Breakable);
        hash.Add(Destroyed);
        hash.Add(TrapArmed);
        hash.Add(IsShrine);
        hash.Add(QuestTransitionKind);
        hash.Add(QuestTransitionAmount);
        hash.Add(QuestTransitionRequiredVariable1);
        hash.Add(QuestTransitionRequiredVariable2);
        hash.Add(RewardKind);
        hash.Add(RewardId);
        hash.Add(RewardItemLevel);
        hash.Add(RewardOffsetX);
        hash.Add(RewardOffsetY);
        hash.Add(RewardOriginKind);
        hash.Add(RewardSetLevelId);
        hash.Add(ProjectileTargetOffsetX);
        hash.Add(ProjectileTargetOffsetY);
        hash.Add(QuestSequenceFollowUpKind);
        hash.Add(QuestSequenceFollowUpAmount);
        hash.Add(QuestSequenceFollowUpOffsetX);
        hash.Add(QuestSequenceFollowUpOffsetY);
        hash.Add(ProjectileSourceKind);
        hash.Add(QuestSequenceFollowUpWorldMutationId);
        hash.Add(ActivateOnOccupancy);
        hash.Add(RequiredActivatedLinkedObjects);
        hash.Add(NativeObjectId);
        hash.Add(PresentationKind);
        hash.Add(HideWhenActivated);
        hash.Add(AnimationFrame);
        hash.Add(ActivatedAnimationFrame);
        hash.Add(NativeRandomSeed);
        hash.Add(DialogueMessageId);
        return hash.ToHashCode();
    }
}
