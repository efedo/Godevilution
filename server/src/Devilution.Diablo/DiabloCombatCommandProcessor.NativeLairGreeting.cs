using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private const uint LazarusQuestId = 3016;
    private const int LazarusGreetingMessage = 35; // TEXT_VILE13

    // LazarusAi starts TEXT_VILE13 when the Book of Vileness has delivered the
    // local player to (35,46). The managed dialogue boundary advances directly
    // to stage 6; the directed event preserves the native start of the greeting.
    private bool AdvanceNativeLairGreeting(
        AuthoritativeCombatTarget target,
        IReadOnlyList<AuthoritativePlayerState> players,
        ICollection<DiabloDirectedGameplayEvent> events)
    {
        if (!TryGetPendingLairGreeting(target, out var quest)) return false;
        if (target.IsMoving || target.IsPetrified || target.NativeMeleeCursor is not null)
            return true;
        var geometry = world.FindLevelGeometry(target.LevelId);
        foreach (var player in players) {
            if (player.LevelId != target.LevelId || player.Life <= 0
                || player.CombatMode is DiabloPlayerCombatMode.NewLevel or DiabloPlayerCombatMode.Quit
                || player.PositionX != 35 || player.PositionY != 46
                || geometry is null || !IsWithinNativeVision(geometry, target, player))
                continue;

            quest.Variable1 = quest.DialogueVariable1;
            quest.Logged = true;
            target.DialogueMessageId = 0;
            target.DialogueState = AuthoritativeMonsterDialogueState.Combat;
            target.RestoreActiveForTicks(byte.MaxValue);
            events.Add(new DiabloDirectedGameplayEvent(player, new DiabloGameplayEvent(
                DiabloGameplayEventKind.Dialogue, player.EntityId, target.EntityId, 0) {
                QuestId = quest.QuestId,
                MessageId = LazarusGreetingMessage,
            }));
            break;
        }
        return true;
    }

    private bool TryGetPendingLairGreeting(AuthoritativeCombatTarget target, out AuthoritativeQuestState quest)
    {
        if (gameMode == DiabloGameMode.SinglePlayer && target.IsUnique && target.NativeAi == "Lazarus"
            && target.LevelId == AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(5, activeMap: true)
            && target.DialogueMessageId == LazarusGreetingMessage
            && target.DialogueState != AuthoritativeMonsterDialogueState.Combat
            && world.Quests.TryGetValue(LazarusQuestId, out var candidate)
            && candidate is { Active: true, Unavailable: false, Completed: false, Variable1: 4, DialogueVariable1: 6 }
            && candidate.CompletionUniqueIdentity == target.UniqueIdentity) {
            quest = candidate;
            return true;
        }
        quest = null!;
        return false;
    }
}
