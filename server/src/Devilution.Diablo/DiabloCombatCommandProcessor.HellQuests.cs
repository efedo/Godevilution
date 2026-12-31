using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    // monsters.cpp WarlordAi and LachdananAi, with the native sound durations retained on the actor.
    private bool AdvanceHellQuestDialogue(AuthoritativeCombatTarget target, IReadOnlyList<AuthoritativePlayerState> players,
        ICollection<DiabloDirectedGameplayEvent> events)
    {
        if (target.DialogueMessageId <= 0 || !world.IsNativeHellQuestActor(target))
            return false;
        // WarlordAi and LachdananAi only advance their goals in Stand. Speech already
        // playing still elapses during Stone Curse or another active animation.
        if (target.IsPetrified || target.IsMoving || target.NativeMeleeCursor is not null) {
            if (target.DialogueState == AuthoritativeMonsterDialogueState.Unspecified
                && target.DialogueMessageId is WarlordTaunt or LachdananThanks)
                target.AdvanceAvoidanceDelay();
            return false;
        }
        var visible = IsMonsterVisibleToAnyPlayer(target, players);
        if (target.DialogueMessageId == WarlordTaunt) {
            var quest = world.NativeHellQuest(Warlord)!;
            if (target.DialogueState == AuthoritativeMonsterDialogueState.Inquiring) {
                if (visible) {
                    target.DialogueState = AuthoritativeMonsterDialogueState.Unspecified;
                    target.StartAvoidanceDelay(world.NativeCampaign!.HellQuestSpeech!.WarlordTicks);
                    quest.Variable1 = WarlordTalking;
                    foreach (var player in players.Where(player => player.LevelId == target.LevelId && player.Life > 0))
                        events.Add(new(player, new DiabloGameplayEvent(DiabloGameplayEventKind.Dialogue, player.EntityId, target.EntityId, 0) {
                            QuestId = Warlord, MessageId = WarlordTaunt,
                        }));
                }
                return true;
            }
            if (target.AdvanceAvoidanceDelay() || !visible)
                return true;
            target.DialogueMessageId = 0;
            target.DialogueState = AuthoritativeMonsterDialogueState.Combat;
            target.RestoreActiveForTicks(byte.MaxValue);
            quest.Variable1 = WarlordAttacking;
            return false;
        }

        var veil = world.NativeHellQuest(Lachdanan)!;
        if (target.DialogueState != AuthoritativeMonsterDialogueState.Unspecified)
            return true;
        if (target.DialogueMessageId == LachdananRequest && !visible) {
            target.DialogueMessageId = LachdananReminder;
            target.DialogueState = AuthoritativeMonsterDialogueState.Inquiring;
            veil.Variable2 = EarlyReturn;
        } else if (target.DialogueMessageId == LachdananThanks && !target.AdvanceAvoidanceDelay() && visible) {
            CompleteHellQuest(veil);
            DepartLachdanan(target, players);
        }
        return true;
    }

    // monsters.cpp MonsterDeath: he has no tagged attackers, but ordinary loot and the death sound still run.
    private void DepartLachdanan(AuthoritativeCombatTarget target, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var witness = players.First(player => player.Life > 0 && player.LevelId == target.LevelId);
        var loot = world.PrepareCathedralDeathLoot(target, witness, players)!;
        random.Restore(world.CommitCathedralDeathLoot(loot, () => AllocateWorldItemEntityId(players)));
        world.PlayNativeMonsterSound(target, "death", random.GenerateRnd(2));
        target.RestoreHitPointsQ6(0, target.MaxHitPointsQ6);
        target.DialogueMessageId = 0;
        target.DialogueState = AuthoritativeMonsterDialogueState.Unspecified;
        BeginNativeDeathPresentation(target);
        target.BeginDeathAnimation();
        CountMonsterDeath(target, players);
        UpdatePackOnDeath(target);
        TriggerFallenFear(target);
    }

    // quests.cpp CheckQuestKill.
    private void CompleteWarlordQuest(AuthoritativeCombatTarget target, AuthoritativePlayerState player)
    {
        if (target.NativeInitialization?.Binding.NativeUniqueId != WarlordUnique || !world.IsNativeHellQuestActor(target))
            return;
        CompleteHellQuest(world.NativeHellQuest(Warlord)!);
        world.NativeAudio?.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, "YourReignOfPainHasEnded"), player, 30);
    }

    private static void CompleteHellQuest(AuthoritativeQuestState quest)
    {
        quest.Progress = quest.RequiredProgress;
        quest.Active = false;
        quest.Completed = true;
    }
}
