using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** ProcessPlayers checks hasNoLife before the next action, not inside PlrHitMonst's signed steal. */
public sealed partial class NativeCombatBoundaryCases
{
    [Fact]
    public void SignedStealDeathCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(SignedStealBelowOneHpDiesOnTheNextPlayerPass), new (bool timed, bool commands)[] {
                (false, false),
                (false, true),
                (true, false),
                (true, true),
            }, row => SignedStealBelowOneHpDiesOnTheNextPlayerPass(row.timed, row.commands)),
            .. NativeOracleCaseTable.Rows(nameof(ExactlyOneHpAfterSignedStealRemainsAlive), new bool[] {
                false,
                true,
            }, row => ExactlyOneHpAfterSignedStealRemainsAlive(row)),
            .. NativeOracleCaseTable.Rows(nameof(NativeTownAndDeathModeExemptionsKeepTheirFractionalLife), new (uint level, DiabloPlayerCombatMode mode)[] {
                (0U, DiabloPlayerCombatMode.Stand),
                (5U, DiabloPlayerCombatMode.NewLevel),
                (5U, DiabloPlayerCombatMode.Quit),
            }, row => NativeTownAndDeathModeExemptionsKeepTheirFractionalLife(row.level, row.mode)),
        ]);

    private static void SignedStealBelowOneHpDiesOnTheNextPlayerPass(bool timed, bool commands)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 85);
        var player = f.Player;
        var processor = CreateProcessor(f, timed);
        player.Life = 64;
        player.RestoreNativeResourceBases(64, player.Mana);
        var equipment = player.Equipment.ToArray();
        var targetLife = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 1, [player]).Succeeded);
        var effectTick = timed ? player.CurrentAction!.EffectTick : 1;
        if (timed) Advance(effectTick);
        Assert.Equal(targetLife + 64, f.Target.HitPointsQ6);
        Assert.Equal(61, player.Life);
        Assert.Equal(61, player.NativeLifeBase);
        Assert.NotEqual(DiabloPlayerCombatMode.Death, player.CombatMode);
        var manaBase = player.NativeManaBase;

        Advance(effectTick + 1, checkDeathInCallback: true);
        Assert.Equal(0, player.Life);
        Assert.Equal(player.BaseLifeMaximum - player.LifeMaximum, player.NativeLifeBase);
        Assert.Equal(manaBase, player.NativeManaBase);
        Assert.Equal(DiabloPlayerCombatMode.Death, player.CombatMode);
        Assert.Equal(equipment, player.Equipment); // Native Unknown death keeps equipment and creates no ear.
        Assert.Empty(f.Simulation.WorldState.WorldItems);
        if (timed) Assert.Equal(DiabloPlayerActionKind.Death, player.CurrentAction!.Kind);
        Advance(effectTick + 2);
        Assert.Equal(0, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Death, player.CombatMode);
        Assert.Equal(equipment, player.Equipment);

        void Advance(ulong tick, bool checkDeathInCallback = false)
        {
            if (!commands) {
                processor.AdvanceTick(tick, [player]);
                return;
            }
            var callbacks = 0;
            processor.AdvanceTickWithCommands(tick, [player], current => {
                callbacks++;
                Assert.Same(player, current);
                if (checkDeathInCallback) {
                    Assert.Equal(0, current.Life);
                    Assert.Equal(DiabloPlayerCombatMode.Death, current.CombatMode);
                }
                return [];
            });
            Assert.Equal(1, callbacks); // Death must not discard the Engine command/receipt slot.
        }
    }

    private static void ExactlyOneHpAfterSignedStealRemainsAlive(bool commands)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 85);
        var processor = CreateProcessor(f, timed: false);
        f.Player.Life = 67;
        f.Player.RestoreNativeResourceBases(67, f.Player.Mana);
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1, [f.Player]).Succeeded);
        Assert.Equal(64, f.Player.Life);
        if (commands) processor.AdvanceTickWithCommands(2, [f.Player], _ => []);
        else processor.AdvanceTick(2, [f.Player]);
        Assert.Equal(64, f.Player.Life);
        Assert.NotEqual(DiabloPlayerCombatMode.Death, f.Player.CombatMode);
    }

    private static void NativeTownAndDeathModeExemptionsKeepTheirFractionalLife(uint level, DiabloPlayerCombatMode mode)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 85);
        var processor = CreateProcessor(f, timed: false);
        f.Player.LevelId = level;
        f.Player.Life = 61;
        f.Player.RestoreNativeResourceBases(61, f.Player.Mana);
        f.Player.CombatMode = mode;
        processor.AdvanceTick(2, [f.Player]);
        Assert.Equal(61, f.Player.Life);
        Assert.NotEqual(DiabloPlayerCombatMode.Death, f.Player.CombatMode);
    }

    private static DiabloCombatCommandProcessor CreateProcessor(NativeMonsterAnimationFixture f, bool timed)
    {
        f.Target.ArmorClass = 0;
        f.Target.IsPetrified = true; // Keep the real native floor owner without unrelated monster attacks or RNG.
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 20, MaxDamage = 20, StatFlag = true,
            Magical = 1, Identified = true,
            HellfireDamageArmorFlags = AuthoritativeEquipmentIncomingDamageRules.JestersFlag,
            Flags = AuthoritativeEquipmentAttackEffectRules.StealLife5Flag,
        }));
        var rules = new AuthoritativeCombatRules(10, 1, 100, gameVariant: DiabloGameVariant.Hellfire);
        var animations = timed ? AuthoritativePlayerAnimationCatalog.LoadTsv("class_animations.tsv",
            CatacombsAiNativeOracle.ReadShipped("class_animations.tsv"), f.NativeWorld.Classes) : null;
        return new(f.Simulation.WorldState, f.NativeWorld.Spells, rules, new DeterministicLegacyRandom(2557708932),
            playerClasses: f.NativeWorld.Classes, playerAnimations: animations, useNativePlayerActionTiming: timed);
    }
}
