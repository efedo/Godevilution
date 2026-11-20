namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private const uint LazarusQuestId = 3016;
    private const int LazarusGreetingMessage = 35; // TEXT_VILE13

    // LazarusAi plays Fprst3 and waits for LazarusGreeting to finish before opening
    // the room and setting stage 6. The shipped profile lacks the native Lair
    // encounter and that completion boundary; keep a supplied pending actor peaceful.
    private bool IsPendingNativeLairGreeting(AuthoritativeCombatTarget target)
        => gameMode == DiabloGameMode.SinglePlayer && target.IsUnique && target.NativeAi == "Lazarus"
            && target.LevelId == AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(5, activeMap: true)
            && target.DialogueMessageId == LazarusGreetingMessage
            && target.DialogueState != AuthoritativeMonsterDialogueState.Combat
            && world.Quests.TryGetValue(LazarusQuestId, out var quest)
            && quest is { Active: true, Unavailable: false, Completed: false, Variable1: 4 or 5, DialogueVariable1: 6 }
            && quest.CompletionUniqueIdentity == target.UniqueIdentity;
}
