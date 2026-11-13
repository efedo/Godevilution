namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private ulong presentationTick;
    private bool presentationMonsterStepPending;
    // Borrow the already ordered gameplay traversal; no second owner, copied state, or per-tick allocation.
    private AuthoritativeCombatTarget[]? presentationMonsterSteps;
    private int presentationMonsterStepIndex;

    private void AdvanceMonstersWithPresentation(ulong tick, IReadOnlyList<AuthoritativePlayerState> players,
        ICollection<DiabloDirectedGameplayEvent> events)
    {
        try { AdvanceMonsters(tick, players, events); }
        finally { presentationMonsterStepPending = false; presentationMonsterSteps = null; }
    }

    private void BeginNativeDeathPresentation(AuthoritativeCombatTarget target)
    {
        target.ClearNativePresentationCursor();
        var pending = presentationMonsterStepPending;
        if (presentationMonsterSteps is { } steps) {
            // ProcessMonsters animates after each actor's update: self/thorns and later victims advance, earlier victims wait.
            pending = false;
            for (var index = presentationMonsterStepIndex; index < steps.Length; index++) {
                if (!ReferenceEquals(steps[index], target)) continue;
                pending = true;
                break;
            }
        }
        target.SetNativeDeathPresentation(world.CreateNativeMonsterDeathPresentation(target, presentationTick, pending));
    }
}
