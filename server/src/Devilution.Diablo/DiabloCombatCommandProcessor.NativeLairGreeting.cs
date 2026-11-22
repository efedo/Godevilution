using static Devilution.Diablo.AuthoritativeBetrayer;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    // monsters.cpp LazarusAi, MonsterTalk, and LazarusMinionAi. The native
    // movie precedes the speech; only single-player inserts the movie interval.
    private bool AdvanceNativeBetrayerDialogue(AuthoritativeCombatTarget target,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        if (target.DialogueMessageId != Greeting || !world.IsNativeBetrayerActor(target)
            || world.NativeBetrayerQuest is not { } quest)
            return false;
        if (target.IsPetrified || target.IsMoving || target.NativeMeleeCursor is not null)
            return true;
        var visible = IsMonsterVisibleToAnyPlayer(target, players);
        if (target.NativeInitialization!.Binding.NativeUniqueId != Lazarus) {
            if (!visible || quest.Variable1 <= 5) return true;
            ReadyForCombat(target);
            return false;
        }
        if (world.NativeCampaign!.Mode == Devilution.Domain.NativeQuestMode.Multiplayer) {
            if (!visible) return true;
            Speak();
            quest.Variable1 = 6;
            ReadyForCombat(target);
            return false;
        }

        var timing = world.NativeCampaign.Betrayer!;
        if (quest.Variable1 == 4) {
            if (!visible || !players.Any(player => player.Life > 0 && player.LevelId == target.LevelId
                    && (player.PositionX, player.PositionY) == (35, 46)))
                return true;
            quest.Variable1 = 5;
            target.StartAvoidanceDelay(gameMode == DiabloGameMode.SinglePlayer ? timing.MovieTicks : 0);
        }
        if (quest.Variable1 != 5) return true;
        if (target.AdvanceAvoidanceDelay()) return true;
        if (target.DialogueState == AuthoritativeMonsterDialogueState.Inquiring) {
            Speak();
            target.DialogueState = AuthoritativeMonsterDialogueState.Unspecified; // Talking
            target.StartAvoidanceDelay(timing.GreetingTicks);
            return true;
        }
        if (!visible) return true;
        quest.Variable1 = 6;
        world.RefreshSetLevel(target.LevelId);
        ReadyForCombat(target);
        return false;

        void Speak()
        {
            foreach (var player in players.Where(player => player.LevelId == target.LevelId && player.Life > 0))
                events.Add(new(player, new(DiabloGameplayEventKind.Dialogue, player.EntityId, target.EntityId, 0) {
                    QuestId = QuestId, MessageId = Greeting,
                }));
        }

        static void ReadyForCombat(AuthoritativeCombatTarget actor)
        {
            actor.DialogueMessageId = 0;
            actor.DialogueState = AuthoritativeMonsterDialogueState.Combat;
            if (actor.NativeAi == "Lazarus")
                actor.RestoreNativeAiVars(NativeCounselorVars(actor) with { Goal = NativeNormalGoal });
            actor.RestoreActiveForTicks(byte.MaxValue);
        }
    }

    // LazarusAi plays Fprst3 and waits for LazarusGreeting to finish before opening
    // the room and setting stage 6. Keep authored, pre-campaign fixtures peaceful.
    private bool IsPendingNativeLairGreeting(AuthoritativeCombatTarget target)
        => gameMode == DiabloGameMode.SinglePlayer && target.IsUnique && target.NativeAi == "Lazarus"
            && target.LevelId == AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(5, activeMap: true)
            && target.DialogueMessageId == Greeting
            && target.DialogueState != AuthoritativeMonsterDialogueState.Combat
            && world.Quests.TryGetValue(QuestId, out var quest)
            && quest is { Active: true, Unavailable: false, Completed: false, Variable1: 4 or 5, DialogueVariable1: 6 }
            && quest.CompletionUniqueIdentity == target.UniqueIdentity;
}
