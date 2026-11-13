namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private ulong presentationTick;
    private bool presentationMonsterStepPending;

    private void BeginNativeDeathPresentation(AuthoritativeCombatTarget target)
    {
        target.ClearNativePresentationCursor();
        target.SetNativeDeathPresentation(world.CreateNativeMonsterDeathPresentation(
            target, presentationTick, presentationMonsterStepPending));
    }
}
