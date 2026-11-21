using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeCombatBoundaryCases
{
    [Fact]
    public void DeathAndKnockbackCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(SkeletonFractionalLethalHitKillsImmediatelyAndDropsEquipment), new (uint level, bool commands)[] {
                (1U, false),
                (1U, true),
                (5U, false),
                (5U, true),
            }, row => SkeletonFractionalLethalHitKillsImmediatelyAndDropsEquipment(row.level, row.commands)),
            new(nameof(FractionalLifeFromThePlayerPhaseIsNotReattributedToAMonster), FractionalLifeFromThePlayerPhaseIsNotReattributedToAMonster),
            .. NativeOracleCaseTable.Rows(nameof(RealMeleeAndArrowHitsUseNativeRelativeMoveCorners), Corners(),
                row => RealMeleeAndArrowHitsUseNativeRelativeMoveCorners(row.arrow, row.dx, row.dy, row.wallX, row.wallY, row.moves)),
        ]);

    private static void SkeletonFractionalLethalHitKillsImmediatelyAndDropsEquipment(uint level, bool commands)
    {
        var f = new NativeMonsterAnimationFixture(level, nativeType: 8, combatStats: true, exactNativeStats: true);
        var player = f.Player;
        var sword = f.NativeWorld.Items.Definitions.First(value => value.ItemType == 1).Generate(1234) with { Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag, StatFlag = true };
        player.Equipment.Add(new(4, 1234, sword));
        player.Life = 256;
        player.RestoreNativeResourceBases(256, player.Mana);
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var events = commands ? processor.AdvanceTickWithCommands(1, [player], _ => [])
            : processor.AdvanceTick(1, [player]);
        Assert.Equal(217, Assert.Single(events, e => e.Event.Kind == DiabloGameplayEventKind.Damage).Event.AmountQ6);
        Assert.Equal(0, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Death, player.CombatMode);
        Assert.Equal(player.BaseLifeMaximum - player.LifeMaximum, player.NativeLifeBase);
        Assert.Empty(player.Equipment);
        if (level == 5)
            Assert.Equal(2156045615U, random.State); // Native cursor: hit, damage, Attack sound; no Thorns or player Hit voice.
        Assert.Equal(6400, f.Target.HitPointsQ6);
        var drop = Assert.Single(f.Simulation.WorldState.WorldItems.Values);
        Assert.Equal(1234U, drop.ItemSeed);
        Assert.Equal(sword with { PositionX = drop.PositionX, PositionY = drop.PositionY }, drop.State);
        processor.AdvanceTick(2, [player]);
        Assert.Single(f.Simulation.WorldState.WorldItems);
    }

    private static void FractionalLifeFromThePlayerPhaseIsNotReattributedToAMonster()
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 8, combatStats: true, exactNativeStats: true);
        var player = f.Player;
        player.Life = 64;
        var sword = f.NativeWorld.Items.Definitions.First(value => value.ItemType == 1).Generate(1234);
        player.Equipment.Add(new(4, 1234, sword));
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes);
        var events = processor.AdvanceTickWithCommands(1, [player], _ => {
            player.Life = 61; // Signed steal after ProcessPlayers' pre-action death check.
            return [];
        });
        Assert.DoesNotContain(events, e => e.Event.Kind == DiabloGameplayEventKind.Damage);
        Assert.Equal(61, player.Life);
        Assert.NotEqual(DiabloPlayerCombatMode.Death, player.CombatMode);
        processor.AdvanceTick(2, [player]);
        Assert.Equal(0, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Death, player.CombatMode);
        Assert.Single(player.Equipment); // Native Unknown at the next ProcessPlayers pass, with no monster equipment drops.
        Assert.Empty(f.Simulation.WorldState.WorldItems);
    }

    private static IEnumerable<(bool arrow, int dx, int dy, int wallX, int wallY, bool moves)> Corners()
    {
        // Native IsRelativeMoveOK's asymmetric South/North and East/West corner checks.
        (int dx, int dy, int wx, int wy, bool moves)[] cases = [
            (1, 1, 1, 0, false), (1, 1, 0, 1, false),
            (-1, -1, -1, 0, false), (-1, -1, 0, -1, false),
            (1, -1, 1, 0, false), (1, -1, 0, -1, true),
            (-1, 1, 0, 1, false), (-1, 1, -1, 0, true),
        ];
        foreach (var arrow in new[] { false, true })
            foreach (var row in cases) yield return (arrow, row.dx, row.dy, row.wx, row.wy, row.moves);
    }

    private static void RealMeleeAndArrowHitsUseNativeRelativeMoveCorners(bool arrow, int dx, int dy, int wallX, int wallY, bool moves)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 0, nativeSolidCells: [(40 + wallY) * 112 + 40 + wallX]);
        var world = f.Simulation.WorldState;
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.PositionX = 40 - dx;
        f.Player.PositionY = 40 - dy;
        f.Player.Equipment.Add(new(4, 1234, AuthoritativeItemState.Empty with {
            ItemClass = 1, ItemType = arrow ? 3 : 1, StatFlag = true, MinDamage = 1, MaxDamage = 1,
            Flags = AuthoritativeEquipmentAttackEffectRules.KnockbackFlag,
        }));
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        if (arrow) DiabloCombatCommandProcessor.BeginNativeHitRecovery(f.Target);
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1, [f.Player]).Succeeded);
        for (ulong tick = 1; arrow && tick <= 8 && f.Target.HitPointsQ6 == before; tick++)
            processor.AdvanceTick(tick, [f.Player]);
        Assert.True(f.Target.HitPointsQ6 < before, "The production attack must land before checking knockback.");
        Assert.Equal(moves ? (40 + dx, 40 + dy) : (40, 40), (f.Target.PositionX, f.Target.PositionY));
    }
}
