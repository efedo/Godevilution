namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** monsters.cpp NewMonsterAnim: select the graphic without changing the gameplay cursor. */
    internal DiabloMonsterAnimationState? CaptureNativeMonsterAnimation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativeInitialization is not { } native) return null;
        if (target.HitPointsQ6 <= 0) return target.NativeDeathPresentation?.Capture(tick);
        var owner = NativePopulationForLevel(target.LevelId);
        var definition = owner?.MonsterAnimationDefinition(native.Binding.NativeTypeId);
        if (target.NativeMeleeCursor is { } cursor) {
            var special = cursor.UsesSpecialAttack || cursor.Fade != AuthoritativeNativeFade.None;
            var graphic = cursor.HitRecovery ? AuthoritativeMonsterGraphic.GotHit
                : special ? AuthoritativeMonsterGraphic.Special : AuthoritativeMonsterGraphic.Attack;
            var count = cursor.HitRecovery ? native.NativeHitRecoveryFrameCount
                : special ? native.NativeSpecialAttackFrameCount : native.NativeAttackFrameCount;
            var rate = cursor.HitRecovery ? native.NativeHitRecoveryTicksPerFrame
                : special ? native.NativeSpecialAttackTicksPerFrame : native.NativeAttackTicksPerFrame;
            // SneakAi starts FadeOut backwards and FadeIn forwards. The gameplay cursor counts elapsed frames.
            var frame = cursor.Fade == AuthoritativeNativeFade.Out ? count - 1 - cursor.FrameIndex : cursor.FrameIndex;
            return Animation(graphic, frame, cursor.TickCounter, count, rate);
        }
        if (nativeCatacombsRangedActions.TryGetValue(target.EntityId, out var ranged))
            return Animation(ranged.UsesSpecialAttack ? AuthoritativeMonsterGraphic.Special : AuthoritativeMonsterGraphic.Attack,
                ranged.FrameIndex, ranged.TickCounter, ranged.ActionFrameCount, ranged.TicksPerFrame);
        if (nativeCatacombsMonsterPhases.TryGetValue(target.EntityId, out var gargoyle)
            && gargoyle.State is AuthoritativeNativeCatacombsMonsterPhaseState.Frozen or AuthoritativeNativeCatacombsMonsterPhaseState.Playing)
            return Animation(AuthoritativeMonsterGraphic.Special, gargoyle.FrameIndex, gargoyle.TickCounter,
                gargoyle.FrameCount, gargoyle.TicksPerFrame);
        if (nativeInitialSpecialStand.TryGetValue(target.EntityId, out var initial) && !initial.Completed)
            return Animation(AuthoritativeMonsterGraphic.Special, initial.FrameIndex, initial.TickCounter,
                initial.FrameCount, initial.TicksPerFrame);
        if (owner?.OwnsSarcophagusActor(target.EntityId) == true
            && nativeSarcophagiByEntityId.Values.Single(value => value.LinkedMonsterEntityId == target.EntityId)
                is { ActorState: DiabloNativeSarcophagusActorState.Emerging } sarcophagus) {
            var facts = owner.GetSarcophagusOperationFacts(sarcophagus.ObjectSlot);
            return Animation(AuthoritativeMonsterGraphic.Special, sarcophagus.SpecialFrameIndex, sarcophagus.SpecialTickCounter,
                facts.NativeSpecialFrameCount, facts.NativeSpecialTicksPerFrame);
        }
        if (owner?.OwnsNativeBarrelActor(target.EntityId) == true
            && nativeBarrelsByEntityId.Values.Single(value => value.LinkedMonsterEntityId == target.EntityId)
                is { ActorState: DiabloNativeBarrelActorState.Emerging } barrel) {
            var facts = owner.GetNativeBarrelFacts(barrel.ObjectSlot);
            return Animation(AuthoritativeMonsterGraphic.Special, barrel.SpecialFrameIndex, barrel.SpecialTickCounter,
                facts.NativeSpecialFrameCount, facts.NativeSpecialTicksPerFrame);
        }
        if (target.IsMoving) return null;
        if (target.NativePresentationCursor?.Capture() is { } cosmetic) return cosmetic;
        // FallenAi's standing cursor is already updated by the native process loop.
        if (target.NativeAi == "Fallen" && definition is not null)
            return Animation(AuthoritativeMonsterGraphic.Stand, target.FallenStandAnimationFrame, target.FallenStandAnimationTick,
                definition.Frames[0], definition.Rates[0]);
        return null;
    }

    internal void BeginNativeMonsterPresentation(AuthoritativeCombatTarget target, NativeMonsterPresentationAction action, ulong tick)
    {
        if (target.NativeInitialization is not { } native || target.HitPointsQ6 <= 0) return;
        var definition = NativePopulationForLevel(target.LevelId)?.MonsterAnimationDefinition(native.Binding.NativeTypeId);
        var graphic = action != NativeMonsterPresentationAction.Charge || native.Binding.NativeTypeId is >= 64 and <= 67
            ? AuthoritativeMonsterGraphic.Special : native.Binding.NativeTypeId is >= 89 and <= 92
                ? AuthoritativeMonsterGraphic.Attack : AuthoritativeMonsterGraphic.Walk;
        var graphicIndex = (int)graphic - 1;
        if (definition is null || definition.Frames[graphicIndex] <= 0) return;
        var prior = target.NativePresentationCursor;
        if (prior is not null && prior.Action == action && tick >= prior.LastActiveTick && tick - prior.LastActiveTick <= 1)
            target.SetNativePresentationCursor(prior with { LastActiveTick = tick, LastActiveElapsedTicks = prior.ElapsedTicks });
        else
            target.SetNativePresentationCursor(new(action, graphic, tick, tick, 0, tick, 0,
                definition.Frames[graphicIndex], Math.Max(1, definition.Rates[graphicIndex])));
    }

    internal void AdvanceNativeMonsterPresentation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativePresentationCursor is not { } cursor) return;
        var next = cursor.Advance(tick, target.IsPetrified);
        target.SetNativePresentationCursor(next.Capture() is null ? null : next);
    }

    internal void PauseNativeMonsterPresentation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativePresentationCursor is { } cursor)
            target.SetNativePresentationCursor(cursor.Advance(tick, petrified: true));
    }

    internal AuthoritativeNativeMonsterDeathPresentation? CreateNativeMonsterDeathPresentation(
        AuthoritativeCombatTarget target, ulong tick, bool processAnimationPending)
    {
        if (target.NativeInitialization is not { } native) return null;
        var definition = NativePopulationForLevel(target.LevelId)?.MonsterAnimationDefinition(native.Binding.NativeTypeId);
        return definition is not null && definition.Frames[4] > 0
            ? new(tick, definition.Frames[4], Math.Max(1, definition.Rates[4]), processAnimationPending) : null;
    }

    internal DiabloCorpseNativeArt? CaptureNativeCorpseArt(AuthoritativeCombatTarget target, int? deathDirection = null)
        => target.NativeInitialization is { } native ? new((uint)native.Binding.NativeTypeId,
            native.Binding.NativeUniqueId == 255 ? null : (uint)native.Binding.NativeUniqueId, deathDirection ?? target.Direction) : null;

    private static DiabloMonsterAnimationState Animation(AuthoritativeMonsterGraphic graphic, int frame, int tick, int count, int rate)
    {
        var result = new DiabloMonsterAnimationState(graphic, frame, tick, Math.Max(1, rate), count);
        result.Validate();
        return result;
    }
}
