namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private static uint CathedralDialogueQuestId(AuthoritativeCombatTarget target)
        => target.NativeInitialization?.Binding.NativeUniqueId switch {
            AuthoritativeCathedralQuestFloor.GharbadUnique => AuthoritativeCathedralQuestFloor.GharbadId,
            AuthoritativeCathedralQuestFloor.SnotspillUnique => AuthoritativeCathedralQuestFloor.SignId,
            _ => 0,
        };

    private bool IsNativeCathedralDialogueTarget(AuthoritativeCombatTarget target)
        => target.DialogueMessageId > 0 && CathedralDialogueQuestId(target) != 0
            && world.CathedralQuestSites(target.LevelId) is not null;

    // monsters.cpp GharbadAi and SnotSpilAi. Leaving the actor out of sight
    // advances the first speeches. The last speech ends in visible combat.
    private bool AdvanceCathedralQuestDialogue(AuthoritativeCombatTarget target, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!IsNativeCathedralDialogueTarget(target)) return false;
        var questId = CathedralDialogueQuestId(target);
        var quest = world.Quests[questId];
        var message = target.DialogueMessageId;
        if (message == 21 && quest.Variable1 == 3) {
            StartCombat();
            return false;
        }
        if (target.DialogueState != AuthoritativeMonsterDialogueState.Unspecified) return true;
        var visible = IsMonsterVisibleToAnyPlayer(target, players);
        if (message is 22 or 147) {
            var stillSpeaking = target.AdvanceAvoidanceDelay();
            if (!visible || stillSpeaking) return true;
            quest.Variable1 = message == 22 ? 3 : 5;
            if (message == 22) world.ResyncNativeBanner();
            StartCombat();
            return false;
        }
        if (visible) return true;
        switch (message) {
        case 20: break; // TEXT_BANNER10 -> TEXT_BANNER11
        case 144: quest.Variable1 = 1; break;
        case 145: quest.Variable1 = 3; break;
        case 146: quest.Variable1 = 4; break;
        default: return true;
        }
        target.DialogueMessageId++;
        target.DialogueState = AuthoritativeMonsterDialogueState.Inquiring;
        return true;

        void StartCombat()
        {
            target.DialogueMessageId = 0;
            target.DialogueState = AuthoritativeMonsterDialogueState.Combat;
            target.RestoreActiveForTicks(byte.MaxValue);
        }
    }

    // quests.cpp CheckQuestKill.
    private void CompleteCathedralQuestOnDeath(AuthoritativeCombatTarget target)
    {
        if (world.CathedralQuestSites(target.LevelId) is null) return;
        var questId = target.NativeInitialization?.Binding.NativeUniqueId switch {
            AuthoritativeCathedralQuestFloor.ButcherUnique => AuthoritativeNativeCampaign.Butcher,
            AuthoritativeCathedralQuestFloor.GharbadUnique => AuthoritativeCathedralQuestFloor.GharbadId,
            _ => 0U,
        };
        if (questId == 0 || !world.Quests.TryGetValue(questId, out var quest) || quest.Unavailable) return;
        quest.Progress = quest.RequiredProgress;
        quest.Active = false;
        quest.Completed = true;
    }
}
