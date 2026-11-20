using Devilution.Client.Protocol;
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
            var snapshot = QuestMonsterScene();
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

        [Fact]
        public async Task ControllerSecondaryUsesTheDoorWhenAQuestMonsterIsAlsoAdjacent()
        {
            await using var scene = new Main();
            scene.StageTestQuestMonster(QuestMonsterScene());

            Assert.Equal(new Vector2I(0, 1), scene.ControllerDoorWithQuestMonster());
            Assert.Null(scene.TestInteraction);
        }

        [Theory]
        [InlineData(false, SpellTargetingKind.CombatEntity)]
        [InlineData(true, SpellTargetingKind.CombatEntity)]
        [InlineData(true, SpellTargetingKind.WorldEntity)]
        public async Task RightClickTargetsTheMonsterWithAnExplicitlyReadiedSpell(bool ready, SpellTargetingKind targeting)
        {
            await using var scene = new Main();
            var snapshot = QuestMonsterScene();
            snapshot.Monsters[0].DialogueMessageId = 0;
            snapshot.Players[0].MemorizedSpells.Add(new PlayerSpellLevelSnapshot {
                SpellId = 2, Level = 1, TargetingKind = targeting,
            });
            scene.StageTestQuestMonster(snapshot);

            scene.RightClickWithReadiedTestSpell(ready);

            Assert.Equal(ready ? 0 : 1, scene.TestAttackCount);
            if (ready) {
                var cast = Assert.IsType<CastRequested>(scene.ScreenCommand?.CastRequested);
                Assert.Equal(2U, cast.SpellId);
                Assert.Equal(18U, cast.TargetEntityId);
                Assert.Equal(CastSourceKind.MemorizedSpell, cast.Source);
            } else {
                Assert.Null(scene.ScreenCommand);
            }
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public async Task SpentTownPortalNoLongerConsumesCombatClicks(bool escape, bool anotherPortalScroll)
        {
            await using var scene = new Main();
            var snapshot = QuestMonsterScene();
            snapshot.Monsters[0].DialogueMessageId = 0;
            snapshot.Players[0].Belt.Add(Scroll(0, 2, Acceptance.NativeTownPortalRetreat.SpellId));
            scene.StageTestQuestMonster(snapshot);
            scene.ReadyTestScroll();

            snapshot.Tick++;
            snapshot.Players[0].Belt.Clear();
            // The first slot may now contain a different spell. Another portal in a different slot stays usable.
            snapshot.Players[0].Belt.Add(Scroll(0, 3, 1));
            if (anotherPortalScroll)
                snapshot.Players[0].Belt.Add(Scroll(1, 4, Acceptance.NativeTownPortalRetreat.SpellId));
            scene.StageTestQuestMonster(snapshot);
            if (escape) Assert.True(scene.DisarmTestScroll());
            scene.RightClickWithReadiedTestSpell(ready: false);

            if (anotherPortalScroll) {
                Assert.Equal(0, scene.TestAttackCount);
                Assert.Equal(Acceptance.NativeTownPortalRetreat.SpellId, scene.ScreenCommand!.CastRequested.SpellId);
                Assert.Equal(4U, scene.ScreenCommand.CastRequested.SourceItem.StableItemId);
            } else {
                Assert.Equal(1, scene.TestAttackCount);
                Assert.Null(scene.ScreenCommand);
                Assert.False(scene.HasTestReadiedSpell);
            }
        }

        private static BeltItemSnapshot Scroll(uint slot, uint id, uint spell)
            => new() {
                Slot = slot, ItemSeed = id,
                State = new ItemStateSnapshot {
                    StableItemId = id, ItemType = 1, InventoryWidth = 1, InventoryHeight = 1,
                    SpellId = (int)spell, SpellSourceKind = ItemSpellSourceKind.ConsumableItem,
                    SpellTargetingKind = SpellTargetingKind.Tile,
                },
            };

        private static Snapshot QuestMonsterScene()
            => new() {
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
            => secondary ? TrySelectControllerSecondary(model.Snapshot!, model.Snapshot!.Players[0], out _) || TestInteraction is not null
                : BeginBoundAttack(1, 0, controller: true);

        internal Vector2I? ControllerDoorWithQuestMonster()
        {
            world!.TestDoor = new(0, 1);
            return TrySelectControllerSecondary(model.Snapshot!, model.Snapshot!.Players[0], out var result) ? result : null;
        }

        internal void ReadyTestScroll()
            => ReadySpellSource(AuthoritativeSpellSourceSelector.GetSources(model.Snapshot).Single(), armLeftClick: true);

        internal bool DisarmTestScroll() => TryDisarmPointerSpell();
        internal bool HasTestReadiedSpell => readiedPointerSpell is not null;

        internal void RightClickWithReadiedTestSpell(bool ready)
        {
            if (ready) ReadySpellSource(AuthoritativeSpellSourceSelector.GetSources(model.Snapshot).Single(), armLeftClick: false);
            HandleRightWorldClick(new Vector2I(1, 0));
        }

        private void QueueInteractionAfterMove(Vector2I _, Command command) => TestInteraction = command;

        private bool BeginCombatTargetAttack(uint? entity, bool viaBinding = false, bool pad = false)
        {
            if (entity is null) return false;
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

