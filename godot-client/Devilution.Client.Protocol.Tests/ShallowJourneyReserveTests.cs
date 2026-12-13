using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class ShallowJourneyReserveTests
{
    [Theory]
    [InlineData(5U, 8128, 11776, 16, 65, 22)] // normal
    [InlineData(7U, 8111, 11776, 11, 49, 77)] // door
    [InlineData(5U, 7915, 11648, 16, 59, 58)] // shrine
    [InlineData(5U, 8107, 11776, 14, 56, 64)] // theme
    [InlineData(4U, 7984, 11776, 14, 39, 59)] // sarcophagus
    public void RecordedShallowPacksDoNotRequestAReserveRetreatWithElevenToSixteenPotions(
        uint level, int life, int maximum, int supply, int x, int y)
    {
        var scene = Scene(level, supply, life, maximum, x, y); var safety = new NativeJourneySafety();
        var reserve = NativeJourneySafety.WarriorReserve(level);
        Assert.Equal(supply, NativeHealingBeltRefill.Supply(scene.Players[0]));
        Assert.False(NativeCavesExitDefense.MustRetreat(scene.Players[0], 3, supply, reserve, adjacentOnly: false));
        Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, reserve));
        safety.RequireAttackCheck(); // Continuing the fight still requires the shared consultation.
    }

    [Theory]
    [InlineData("Cathedral", 4U, true)] [InlineData("Catacombs", 8U, true)] [InlineData("SetLevels", 4U, true)]
    [InlineData("SetLevels", 0x8000_0003U, false)] // No Town Portal leaves a set level.
    [InlineData("SetLevels", 0U, false)] [InlineData("Caves", 4U, false)] [InlineData("Hell", 4U, false)] [InlineData(null, 4U, false)]
    public void ShallowQuestObjectivesRestockAtTheSectionReserve(string? stage, uint level, bool restocks)
    {
        // qb2: the Cathedral, Catacombs and Chamber quests drank all eight potions on L3-L4 and died without a Town visit.
        var scene = Scene(level, supply: 6, life: 6354); var safety = new NativeJourneySafety();
        var warrior = NativeJourneySafety.IsWarriorJourney(sectionJourney: false, NativeJourneySafety.IsShallowQuestStage(stage), level);
        Assert.Equal(restocks, warrior);
        using (safety.ProtectShallowReserve()) {
            Assert.Equal(restocks, safety.Observe(scene, false, false, warriorJourney: warrior) == NativeJourneySafety.Decision.Restock);
            // The return trip itself may spend the reserve.
            Assert.NotEqual(NativeJourneySafety.Decision.Restock, safety.Observe(scene, false, escaping: true, warriorJourney: warrior));
        }
    }

    [Theory]
    [InlineData(1U)] [InlineData(2U)] [InlineData(3U)] [InlineData(4U)]
    [InlineData(5U)] [InlineData(6U)] [InlineData(7U)] [InlineData(8U)]
    public void EveryWarriorL8FloorKeepsItsShallowHealingThresholdAndContinuesAboveItsReserve(uint level)
    {
        foreach (var supply in new[] { 11, 16 }) {
            var scene = Scene(level, supply, 8128); var player = scene.Players[0];
            var safety = new NativeJourneySafety(); var reserve = NativeJourneySafety.WarriorReserve(level);
            Assert.Equal(NativeJourneySafety.Decision.Continue, safety.Observe(scene, false, false, reserve, destination: level == 8 ? 0 : level + 1));
            player.Life = 7000; // Old shallow two-thirds rule heals, rather than requesting a deep-floor escape.
            Assert.Equal(NativeJourneySafety.Decision.Heal, safety.Observe(scene, false, false, reserve));
            Assert.Equal(NativeJourneySafety.Decision.Heal, safety.Observe(scene, true, false, reserve));
        }
        var atReserve = Scene(level, NativeJourneySafety.WarriorReserve(level), 6000);
        Assert.Equal(NativeJourneySafety.Decision.Restock, new NativeJourneySafety().Observe(atReserve, false, false,
            NativeJourneySafety.WarriorReserve(level)));
        atReserve.Players[0].Inventory.Add(Potion(ItemActionKind.RestorePartialLife, 99));
        Assert.Equal(NativeJourneySafety.Decision.Heal, new NativeJourneySafety().Observe(atReserve, false, false,
            NativeJourneySafety.WarriorReserve(level)));
    }

    [Fact]
    public void OnlyCarriedHealingPotionsCountTowardTheReserve()
    {
        var player = new PlayerSnapshot();
        player.Inventory.Add(Potion(ItemActionKind.RestorePartialLife, 1));
        player.Inventory.Add(Potion(ItemActionKind.RestoreFullLife, 2));
        player.Belt.Add(new BeltItemSnapshot { Slot = 0, State = new() { ItemActionKind = ItemActionKind.RestorePartialLifeAndMana } });
        player.Belt.Add(new BeltItemSnapshot { Slot = 1, State = new() { ItemActionKind = ItemActionKind.RestoreFullLifeAndMana } });
        player.Inventory.Add(new ItemSnapshot { State = new() { StableItemId = 2127, ItemIndex = 27, MiscId = 21, SpellId = 39,
            SpellSourceKind = ItemSpellSourceKind.ConsumableItem } }); // Adria's real Town Portal identity.
        player.Belt.Add(new BeltItemSnapshot { Slot = 2, State = new() { SpellId = 39, SpellSourceKind = ItemSpellSourceKind.ConsumableItem } });
        player.Inventory.Add(new ItemSnapshot { State = new() { ItemActionKind = ItemActionKind.RestorePartialMana } });
        player.Inventory.Add(new ItemSnapshot { State = new() { ItemActionKind = ItemActionKind.ReadBook } });
        player.Inventory.Add(new ItemSnapshot { State = new() { ItemType = 1 } });
        player.HeldItem = new() { State = new() { ItemActionKind = ItemActionKind.RestoreFullLife } };
        Assert.Equal(4, NativeHealingBeltRefill.Supply(player));
        var deleted = Potion(ItemActionKind.RestoreFullLife, 3); deleted.State.Deleted = true; player.Inventory.Add(deleted);
        Assert.Equal(4, NativeHealingBeltRefill.Supply(player));
    }

    [Theory]
    [InlineData(8U)] [InlineData(12U)] [InlineData(13U)]
    public void TownPortalScrollsCannotHideAnActualPotionReserve(uint level)
    {
        var reserve = NativeJourneySafety.WarriorReserve(level);
        var scene = Scene(level, reserve, 6000);
        for (var i = 0; i < 5; i++) scene.Players[0].Inventory.Add(new ItemSnapshot { State = new() { SpellId = 39,
            SpellSourceKind = ItemSpellSourceKind.ConsumableItem } });
        Assert.Equal(reserve, NativeHealingBeltRefill.Supply(scene.Players[0]));
        Assert.Equal(NativeJourneySafety.Decision.Restock, new NativeJourneySafety().Observe(scene, false, false, reserve));
    }

    [Theory]
    [InlineData(1U)] [InlineData(5U)] [InlineData(8U)]
    public async Task ShallowAttackSettlementKeepsHealingWithoutInventingAnEscape(uint level)
    {
        var scene = Scene(level, 16, 8128); var player = scene.Players[0];
        player.CombatMode = PlayerCombatMode.Attack; player.CurrentAction = new() { Kind = PlayerActionKind.Attack };
        var state = new AcceptanceCommandBoundary.Observation(scene, new() { ClientSequence = 50, AppliedTick = 100, Status = CommandStatus.Accepted }, 50, 0);
        var safety = new NativeJourneySafety(); var decision = NativeJourneySafety.Decision.Continue; var frames = 0; var heals = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            scene.Tick++; frames++;
            if (frames == 1) player.Life = 7000;
            else { player.CombatMode = PlayerCombatMode.Stand; player.CurrentAction = null; }
            return Task.CompletedTask;
        }, () => { heals++; player.Inventory.RemoveAt(0); player.Life = player.LifeMaximum; return Task.CompletedTask; },
            _ => decision == NativeJourneySafety.Decision.Heal, _ => frames > 4, "shallow swing", 50,
            consult: observed => {
                decision = safety.Observe(observed.Snapshot!, false, false, NativeJourneySafety.WarriorReserve(level));
                Assert.NotEqual(NativeJourneySafety.Decision.Restock, decision);
            });
        Assert.Equal(50UL, receipt!.ClientSequence); Assert.Equal(1, heals); Assert.Equal(15, NativeHealingBeltRefill.Supply(player));
    }

    [Fact]
    public async Task RecordedSixPotionTownReturnHealsBeforeContinuingItsDoorApproach()
    {
        var scene = Scene(5, 6, 6338, x: 63, y: 36); var player = scene.Players[0];
        scene.Monsters.Clear();
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151261200, NativeMonsterType = 27, Alive = true,
            LevelId = 5, PositionX = 65, PositionY = 36, HitPoints = 22, HitPointsQ6 = 22 * 64 });
        var state = new AcceptanceCommandBoundary.Observation(scene, new() { ClientSequence = 504, AppliedTick = 100,
            Status = CommandStatus.Accepted }, 504, 0);
        var safety = new NativeJourneySafety(); var decision = NativeJourneySafety.Decision.Continue;
        var heals = 0; var frames = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            frames++; scene.Tick++; return Task.CompletedTask;
        }, () => {
            Assert.Equal(6, NativeHealingBeltRefill.Supply(player));
            heals++; player.Belt.RemoveAt(0); player.Life += 4500;
            state = state with { LastQueuedSequence = 505, Receipt = new() {
                ClientSequence = 505, AppliedTick = scene.Tick, Status = CommandStatus.Accepted,
            } };
            return Task.CompletedTask;
        }, _ => decision == NativeJourneySafety.Decision.Heal, _ => frames > 3, "L5 Town-return door approach", 504,
            consult: observed => {
                decision = safety.Observe(observed.Snapshot!, false, false, destination: 0, warriorJourney: true);
                Assert.NotEqual(NativeJourneySafety.Decision.Restock, decision);
            });
        Assert.Equal(1, heals); Assert.Equal(1, frames);
        Assert.Equal(504UL, receipt!.ClientSequence); Assert.Equal(505UL, state.Receipt!.ClientSequence);
        Assert.Equal(5, NativeHealingBeltRefill.Supply(player));
        Assert.Equal(NativeJourneySafety.Decision.Continue, decision);
    }

    [Theory]
    [InlineData(1U)] [InlineData(2U)] [InlineData(3U)] [InlineData(4U)]
    [InlineData(5U)] [InlineData(6U)] [InlineData(7U)] [InlineData(8U)]
    public void GeneralShallowWarriorChecksCanSpendTheirRemainingHealingPotions(uint level)
    {
        foreach (var supply in new[] { 1, 2, 6 }) {
            var scene = Scene(level, supply, 6338); var safety = new NativeJourneySafety();
            Assert.Equal(NativeJourneySafety.Decision.Heal,
                safety.Observe(scene, false, false, destination: 0, warriorJourney: true));
        }
        // The general potion check must not raise an uncaught combat-reserve request while walking home.
        var empty = Scene(level, 0, 6338);
        Assert.Equal(NativeJourneySafety.Decision.Continue,
            new NativeJourneySafety().Observe(empty, false, false, destination: 0, warriorJourney: true));
        // An explicit fight reserve still reaches the existing bounded Town-restock handler.
        var combat = Scene(level, NativeJourneySafety.WarriorReserve(level), 6338);
        Assert.Equal(NativeJourneySafety.Decision.Restock, new NativeJourneySafety().Observe(combat, false, false,
            reserve: NativeJourneySafety.WarriorReserve(level), warriorJourney: true));
    }

    [Theory]
    [InlineData(9U, 2)] [InlineData(12U, 2)] [InlineData(13U, 4)] [InlineData(16U, 4)]
    public void DeepWarriorChecksStillProtectTheirAutomaticEscapeReserve(uint level, int reserve)
    {
        var scene = Scene(level, reserve, 6338);
        Assert.Equal(NativeJourneySafety.Decision.Restock,
            new NativeJourneySafety().Observe(scene, false, false, warriorJourney: true));
        Assert.Equal(NativeJourneySafety.Decision.Heal,
            new NativeJourneySafety().Observe(scene, false, true, warriorJourney: true));
    }

    private static ItemSnapshot Potion(ItemActionKind action, uint seed)
        => new() { ItemSeed = seed, State = new() { StableItemId = action == ItemActionKind.RestorePartialLife ? 2180U : 2181U, ItemActionKind = action } };

    private static Snapshot Scene(uint level, int supply, int life, int maximum = 11776, int x = 65, int y = 22)
    {
        var scene = new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, CharacterClassId = 0,
            CharacterLevel = 18, LevelId = level, PositionX = x, PositionY = y, Life = life, LifeMaximum = maximum } } };
        // Match the real belt/inventory split after Town restocking.
        for (var i = 0; i < supply; i++) {
            var item = Potion(ItemActionKind.RestorePartialLife, (uint)i + 1);
            if (i < 8) scene.Players[0].Belt.Add(new BeltItemSnapshot { Slot = (uint)i, ItemSeed = item.ItemSeed, State = item.State });
            else scene.Players[0].Inventory.Add(item);
        }
        foreach (var offset in new[] { (1, 1), (1, 0), (-1, 1) }) scene.Monsters.Add(new MonsterSnapshot {
            EntityId = (uint)scene.Monsters.Count + 2, LevelId = level, Alive = true, NativeMonsterType = 30,
            PositionX = x + offset.Item1, PositionY = y + offset.Item2, HitPoints = 21, HitPointsQ6 = 21 * 64,
        });
        return scene;
    }
}
