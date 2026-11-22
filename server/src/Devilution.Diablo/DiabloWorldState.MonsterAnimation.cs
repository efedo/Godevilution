namespace Devilution.Diablo;

public sealed partial class DiabloWorldState
{
    /** monsters.cpp NewMonsterAnim: select the graphic without changing the gameplay cursor. */
    internal DiabloMonsterAnimationState? CaptureNativeMonsterAnimation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativeInitialization is not { } native) return null;
        if (target.HitPointsQ6 <= 0) {
            if (IsNativeDiablo(target) && NativeDiabloEndingTick is > 0
                && CreateNativeMonsterDeathPresentation(target, 0, false) is { } ending) {
                var elapsed = AuthoritativeDiabloQuads.DeathUpdates - (int)Math.Min((ulong)AuthoritativeDiabloQuads.DeathUpdates,
                    NativeDiabloEndingTick > tick ? NativeDiabloEndingTick - tick : 0);
                return Animation(AuthoritativeMonsterGraphic.Death, elapsed / ending.TicksPerFrame % ending.FrameCount,
                    elapsed % ending.TicksPerFrame, ending.FrameCount, ending.TicksPerFrame, held: tick >= NativeDiabloEndingTick);
            }
            return target.NativeDeathPresentation?.Capture(tick);
        }
        var owner = NativePopulationForLevel(target.LevelId);
        if (target.NativeMeleeCursor is { } cursor) {
            var special = cursor.UsesSpecialGraphic;
            var graphic = cursor.HitRecovery ? AuthoritativeMonsterGraphic.GotHit
                : special ? AuthoritativeMonsterGraphic.Special : AuthoritativeMonsterGraphic.Attack;
            var count = cursor.HitRecovery ? native.NativeHitRecoveryFrameCount
                : special ? native.NativeSpecialAttackFrameCount : native.NativeAttackFrameCount;
            var rate = cursor.HitRecovery ? native.NativeHitRecoveryTicksPerFrame
                : special ? native.NativeSpecialAttackTicksPerFrame : native.NativeAttackTicksPerFrame;
            // monsters.cpp SneakAi reverses FadeOut; CounselorAi (also Zhar/Lazarus) reverses FadeIn.
            // The gameplay cursor counts elapsed frames in either direction.
            var reverse = cursor.Fade switch {
                AuthoritativeNativeFade.Out => target.NativeAi == "Sneak",
                AuthoritativeNativeFade.In => target.NativeAi is "Counselor" or "Zhar" or "Lazarus",
                _ => false,
            };
            var frame = reverse ? count - 1 - cursor.FrameIndex : cursor.FrameIndex;
            return Animation(graphic, frame, cursor.TickCounter, count, rate, reverse: reverse || cursor.Healing,
                held: cursor.Healing && target.GargoyleSpecialActive
                    || target.NativeAi == "Mega" && cursor.SpecialHoldTicks is > 0 and < 15);
        }
        if (nativeRangedActions.TryGetValue(target.EntityId, out var ranged))
            return Animation(ranged.UsesSpecialAttack ? AuthoritativeMonsterGraphic.Special : AuthoritativeMonsterGraphic.Attack,
                ranged.FrameIndex, ranged.TickCounter, ranged.ActionFrameCount, ranged.TicksPerFrame);
        if (nativeMonsterPhases.TryGetValue(target.EntityId, out var gargoyle)
            && gargoyle.State is AuthoritativeNativeMonsterPhaseState.Frozen or AuthoritativeNativeMonsterPhaseState.Playing)
            return Animation(AuthoritativeMonsterGraphic.Special, gargoyle.FrameIndex, gargoyle.TickCounter,
                gargoyle.FrameCount, gargoyle.TicksPerFrame,
                held: gargoyle.State == AuthoritativeNativeMonsterPhaseState.Frozen);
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
        if (target.NativeAiVars is { Charging: true }) {
            var charge = Projectiles.Values.SingleOrDefault(p => p.SourceEntityId == target.EntityId
                && p.NativeMonsterMissile?.Kind == AuthoritativeNativeMonsterMissileKind.Rhino);
            if (charge is not null) {
                if (target.NativeAi == "Rhino") {
                    var specialRate = Math.Max(1, native.NativeSpecialAttackTicksPerFrame);
                    var specialFrames = native.NativeSpecialAttackFrameCount;
                    return Animation(AuthoritativeMonsterGraphic.Special, charge.PathTicks / specialRate % specialFrames,
                        charge.PathTicks % specialRate, specialFrames, specialRate);
                }
                var rate = Math.Max(1, native.NativeAttackTicksPerFrame);
                return Animation(AuthoritativeMonsterGraphic.Attack, 6 + charge.PathTicks / rate,
                    charge.PathTicks % rate, native.NativeAttackFrameCount, rate);
            }
        }
        if (target.IsMoving) return null;
        if (target.NativePresentationCursor?.Capture() is { } cosmetic) return cosmetic;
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
            prior.MarkActive(tick);
        else {
            // ProcessMonsters calls processAnimation after the AI starts Heal/Eat/SpecialStand in this same update.
            var elapsed = action is NativeMonsterPresentationAction.Heal or NativeMonsterPresentationAction.Eat or NativeMonsterPresentationAction.Rally ? 1UL : 0UL;
            target.SetNativePresentationCursor(new(action, graphic, tick, tick, elapsed, tick, elapsed,
                definition.Frames[graphicIndex], Math.Max(1, definition.Rates[graphicIndex])));
        }
    }

    internal void AdvanceNativeMonsterPresentation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativePresentationCursor is not { } cursor) return;
        cursor.Advance(tick, target.IsPetrified);
        if (cursor.IsExpired) target.ClearNativePresentationCursor();
    }

    internal void PauseNativeMonsterPresentation(AuthoritativeCombatTarget target, ulong tick)
    {
        if (target.NativePresentationCursor is { } cursor)
            cursor.Advance(tick, petrified: true);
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
            native.Binding.NativeUniqueId == 255 ? null : (uint)native.Binding.NativeUniqueId, deathDirection ?? target.Direction) {
                StoneShatter = target.IsPetrified,
            } : null;

    private static DiabloMonsterAnimationState Animation(AuthoritativeMonsterGraphic graphic, int frame, int tick, int count, int rate,
        bool reverse = false, bool held = false)
    {
        var result = new DiabloMonsterAnimationState(graphic, frame, held ? 0 : tick, held ? 0 : Math.Max(1, rate), count) { Reverse = reverse };
        result.Validate();
        return result;
    }
}
