using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    // CheckQuestKill completes Zhar even if the player attacked after a bookcase provocation.
    private void CompleteNativeZharQuest(AuthoritativeCombatTarget target, AuthoritativePlayerState player)
    {
        if (!world.IsNativeCatacombsZhar(target) || !world.Quests.TryGetValue(Zhar, out var quest) || quest.Completed)
            return;
        quest.Active = false;
        quest.Completed = true;
        quest.Progress = quest.RequiredProgress;
        world.NativeAudio?.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId,
            "ImSorryDidIBreakYourConcentration"), player, 30);
    }

    private bool AdvanceCatacombsZharDialogue(AuthoritativeCombatTarget target,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (target.UniqueIdentity != ZharIdentity || target.DialogueMessageId == 0
            || !world.Quests.TryGetValue(Zhar, out var quest) || quest.Unavailable)
            return false;

        var visible = IsMonsterVisibleToAnyPlayer(target, players);
        if (visible) target.RestoreActiveForTicks(byte.MaxValue);
        else if (target.ActiveForTicks > 0) target.RestoreActiveForTicks(target.ActiveForTicks - 1);
        if (target.DialogueMessageId == 148 && quest.Variable1 == 1 && !visible) {
            // ZharAi changes Talking to Inquiring when the player leaves sight.
            quest.Variable1 = 2;
            target.DialogueMessageId = quest.MessageId = 149;
        }
        if (target.NativeAiVars is not { Delaying: true } speech)
            return true;
        if (speech.Var2 > 0) {
            target.RestoreNativeAiVars(speech with { Var2 = speech.Var2 - 1 });
            return true;
        }
        if (!visible)
            return true;
        target.RestoreNativeAiVars(InitialNativeAiVars);
        target.DialogueMessageId = 0;
        target.DialogueState = AuthoritativeMonsterDialogueState.Combat;
        quest.Variable1 = 3;
        return false;
    }
}
