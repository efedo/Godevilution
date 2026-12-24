using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests
{
    /**
     * A level-0 readied spell (CheckSpell refuses it): human Classic play keeps it readied but every cast path refuses
     * it; scripted play keeps the old behaviour, where the spell is dropped and the click attacks.
     */
    public sealed class NativeZeroLevelSpellTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ALevelZeroReadiedSpellIsNeverCast(bool human)
        {
            await using var scene = new Main { ClassicInterface = true, TestHumanPlay = human };
            var snapshot = Scene();
            snapshot.Players[0].MemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 2, Level = 1, TargetingKind = SpellTargetingKind.Tile });
            scene.StageTestQuestMonster(snapshot);
            scene.ReadyTestScroll();

            // The spell drops to level 0: it is known but no longer castable.
            snapshot.Tick++;
            snapshot.Players[0].MemorizedSpells.Clear();
            snapshot.Players[0].ZeroLevelMemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 2, Level = 0 });
            scene.StageTestQuestMonster(snapshot);
            Assert.True(scene.DisarmTestScroll());

            // The right click (RightMouseDown) and the generic cast used by the bound Cast action, the armed left
            // click and the quick-spell cast all refuse it.
            scene.RightClickWithReadiedTestSpell(ready: false);
            Assert.Null(scene.ScreenCommand);
            Assert.Null(scene.TestGenericCast());
            Assert.Null(scene.ReadiedSpell(AuthoritativeSpellSourceSelector.GetSources(scene.TestSnapshot)));
            // Human Classic play keeps it readied (greyed) and the click does nothing; scripted play drops it and attacks.
            Assert.Equal(human, scene.HasTestReadiedSpell);
            Assert.Equal(human, scene.TestZeroLevelSpell?.SpellId == 2);
            Assert.Equal(human ? 0 : 1, scene.TestAttackCount);
        }

        private static Snapshot Scene()
            => new() {
                Tick = 20,
                Players = { new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 64, LifeMaximum = 64 } },
                Monsters = { new MonsterSnapshot {
                    EntityId = 18, LevelId = 1, PositionX = 1, PositionY = 0, Alive = true, HitPoints = 10, MaxHitPoints = 10,
                } },
            };
    }
}

namespace Devilution.Client
{
    public partial class Main
    {
        internal bool TestHumanPlay { get; set; }
        partial void ObserveHumanPlay(ref bool human) => human = TestHumanPlay;
        internal CastRequested? TestGenericCast() => CreateCastRequest(new Vector2I(1, 0));
        internal Snapshot? TestSnapshot => model.Snapshot;
        internal AuthoritativeSpellSource? TestZeroLevelSpell => zeroLevelReadied;
    }
}
