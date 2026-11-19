using Devilution.Protocol.V1;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests
{
    public sealed class NativeDialogueInputTests
    {
        [Theory]
        [InlineData("escape")]
        [InlineData("mapped-key")]
        [InlineData("controller-start")]
        [InlineData("left")]
        [InlineData("right")]
        public async Task EscapeAndWorldClicksUseTheSameSpeechDismissal(string gesture)
        {
            await using var client = new Main();
            var calls = 0;
            client.OpenTestDialogue(() => calls++);
            var input = gesture switch {
                "escape" => (InputEvent)new InputEventKey { Keycode = Key.Escape, Pressed = true },
                "mapped-key" => new InputEventKey { Keycode = Key.U, Pressed = true },
                "controller-start" => new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true },
                "left" => new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true },
                _ => new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true },
            };

            Assert.False(client.HandleTestDialogue(new InputEventKey { Keycode = Key.Escape, Pressed = true, Echo = true }));
            Assert.False(client.HandleTestDialogue(new InputEventKey { Keycode = Key.Q, Pressed = true }));
            Assert.Equal(0, calls);
            Assert.True(client.HandleTestDialogue(input));
            Assert.False(client.HandleTestDialogue(input));
            Assert.Equal(1, calls);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ControllerAttackAndSecondaryInteractionSendTheQuestDialogue(bool secondary)
        {
            await using var scene = new Main();
            var snapshot = new Snapshot {
                Tick = 20,
                Players = { new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 64, LifeMaximum = 64 } },
                Monsters = { new MonsterSnapshot {
                    EntityId = 18, LevelId = 1, PositionX = 1, PositionY = 0, Alive = true,
                    HitPoints = 10, MaxHitPoints = 10, IsUnique = true,
                    UniqueIdentity = "QUEST_MONSTER", DialogueMessageId = 42,
                } },
                Quests = { new QuestSnapshot {
                    QuestId = 3, LevelId = 1, RequiredProgress = 1, CompletionUniqueIdentity = "QUEST_MONSTER",
                } },
            };
            scene.StageTestQuestMonster(snapshot);
            Assert.True(scene.InteractWithTestQuestMonster(secondary));
            Assert.Equal(0, scene.TestAttackCount);
            Assert.Equal(18U, scene.TestInteraction!.TalkToQuestRequested.TargetEntityId);
            Assert.Equal(3U, scene.TestInteraction.TalkToQuestRequested.QuestId);

            snapshot.Quests[0].Completed = true;
            snapshot.Quests[0].Progress = 1;
            snapshot.Tick++;
            scene.StageTestQuestMonster(snapshot);
            Assert.Equal(!secondary, scene.InteractWithTestQuestMonster(secondary));
            Assert.Null(scene.TestInteraction);
            Assert.Equal(secondary ? 0 : 1, scene.TestAttackCount);
        }
    }
}

namespace Devilution.Client
{
    public partial class Main
    {
        internal bool HandleTestDialogue(InputEvent input)
        {
            var bindings = new GodotClientBindings();
            bindings.Apply(Protocol.ClientBindings.Default.Rebind(Protocol.ClientInputDevice.Keyboard,
                Protocol.ClientAction.GameMenu, new("U")));
            return TryDismissQuestText(input, bindings.Press(input));
        }

        internal int TestAttackCount { get; private set; }
        internal Command? TestInteraction { get; private set; }

        internal void StageTestQuestMonster(Snapshot snapshot)
        {
            TestInteraction = null;
            model.Apply(new(Snapshot: snapshot));
            world = new HeadlessWorld();
        }

        internal bool InteractWithTestQuestMonster(bool secondary)
            => secondary ? TryTalkToAdjacentQuestMonster(model.Snapshot!, model.Snapshot!.Players[0])
                : BeginBoundAttack(1, 0, controller: true);

        private void QueueInteractionAfterMove(Vector2I _, Command command) => TestInteraction = command;

        private bool BeginCombatTargetAttack(uint? entity, bool viaBinding, bool pad)
        {
            if (entity is null || !viaBinding || !pad) return false;
            TestAttackCount++;
            return true;
        }

        internal void OpenTestDialogue(Action stopSpeech) => hud.DialogueDismissed = stopSpeech;

        private sealed partial class HeadlessHud
        {
            internal Action? DialogueDismissed { get; set; }

            internal bool TryDismissNativeDialogue()
            {
                if (DialogueDismissed is not { } dismiss)
                    return false;
                DialogueDismissed = null;
                dismiss();
                return true;
            }
        }
    }
}

