using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeAiBoundaryCases
{
    [Fact]
    public void GargoyleHealingCases()
        => NativeOracleCaseTable.Run([
            new(nameof(HittingAHeldHealingGargoyleLiftsItAndTheNextSwingCanDamageIt), HittingAHeldHealingGargoyleLiftsItAndTheNextSwingCanDamageIt),
            new(nameof(OlderCursorBytesDoNotGainADefaultHealingFlag), OlderCursorBytesDoNotGainADefaultHealingFlag),
            .. NativeOracleCaseTable.Rows(nameof(HealingCursorRejectsUnrelatedModesAndMissingHealRate), new string[] {
                "hit",
                "attack",
                "frame",
                "vars",
            }, row => HealingCursorRejectsUnrelatedModesAndMissingHealRate(row)),
            new(nameof(Var1AcceptsTheNativeQ6HealingRateOnlyForGargoyles), Var1AcceptsTheNativeQ6HealingRateOnlyForGargoyles),
        ]);

    private static void HittingAHeldHealingGargoyleLiftsItAndTheNextSwingCanDamageIt()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 83);
        var world = f.Simulation.WorldState;
        Assert.True(world.TryWakeNativeCatacombsGargoyle(f.Target));
        for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
        f.Target.RestoreHitPointsQ6(3000, 6400);
        f.Target.RestoreNativeAiVars(new(25, 0, false, 1, 0, 0));
        f.Target.RestoreNativeMeleeCursor(new(0, 0) { Healing = true });
        f.Target.GargoyleSpecialActive = true;
        Assert.True(f.Simulation.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 1, [f.Player]).Succeeded);
        Assert.Equal(3000, f.Target.HitPointsQ6); // Native tryLiftGargoyle consumes this hit.
        Assert.False(f.Target.GargoyleSpecialActive);
        Assert.True(f.Target.NativeMeleeCursor is { Healing: false, UsesSpecialAttack: true, FrameIndex: 0 });
        for (ulong tick = 100; tick <= 3200 && f.Target.HitPointsQ6 == 3000; tick += 100)
            Assert.True(f.Simulation.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), tick, [f.Player]).Succeeded);
        Assert.True(f.Target.HitPointsQ6 < 3000);
    }

    private static void OlderCursorBytesDoNotGainADefaultHealingFlag()
        => Assert.Equal("{\"FrameIndex\":0,\"TickCounter\":0,\"HitRecovery\":false}",
            JsonSerializer.Serialize(new AuthoritativeNativeMeleeCursor(0, 0)));

    private static void HealingCursorRejectsUnrelatedModesAndMissingHealRate(string fault)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 83);
        f.Target.RestoreNativeAiVars(new(25, 0, false, 1, 0, 0));
        var cursor = new AuthoritativeNativeMeleeCursor(0, 0) { Healing = true };
        switch (fault) {
        case "hit": cursor = cursor with { HitRecovery = true }; break;
        case "attack": cursor = cursor with { UsesSpecialAttack = true }; break;
        case "frame": cursor = cursor with { FrameIndex = 14 }; break;
        case "vars": f.Target.RestoreNativeAiVars(null); break;
        }
        Assert.Throws<InvalidDataException>(() => f.Target.RestoreNativeMeleeCursor(cursor));
    }

    private static void Var1AcceptsTheNativeQ6HealingRateOnlyForGargoyles()
    {
        var gargoyle = new AuthoritativeCombatTarget(1, 1, 1, 100, nativeAi: "Gargoyle");
        gargoyle.RestoreNativeAiVars(new(25, 0, false, 1, 0, 0));
        Assert.Equal(25, gargoyle.NativeAiVars!.Var1);
        // GenerateRnd(5) is -3 for the native INT_MIN seed: StartHeal divides by 16.
        var random = new DeterministicLegacyRandom(1457187811);
        Assert.Equal(-3, random.GenerateRnd(5));
        gargoyle.RestoreNativeAiVars(new(400, 0, false, 1, 0, 0));
        Assert.Throws<InvalidDataException>(() => gargoyle.RestoreNativeAiVars(new(401, 0, false, 1, 0, 0)));
        var bat = new AuthoritativeCombatTarget(2, 1, 1, 100, nativeAi: "Bat");
        Assert.Throws<InvalidDataException>(() => bat.RestoreNativeAiVars(new(25, 0, false, 1, 0, 0)));
    }
}
