using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeAiBoundaryCases
{
    internal static readonly int[] PetrifiedMemoryTypes = [39, 52, 76, 83, 85, 89, 93, 105];

    [Fact]
    public void EnemyMemoryCases()
        => NativeOracleCaseTable.Run([
            new(nameof(UnseenAwakeGargoyleUsesTheLegacyInitialLastTileWhenNewMemoryIsAbsent), UnseenAwakeGargoyleUsesTheLegacyInitialLastTileWhenNewMemoryIsAbsent),
            .. NativeOracleCaseTable.Rows(nameof(NativeActorsRememberVisibleMovesAndKeepTheirLastTileWhenSightIsLost),
                PetrifiedMemoryTypes, NativeActorsRememberVisibleMovesAndKeepTheirLastTileWhenSightIsLost),
        ]);

    private static void UnseenAwakeGargoyleUsesTheLegacyInitialLastTileWhenNewMemoryIsAbsent()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 83, nativeVision: true);
        var world = f.Simulation.WorldState;
        Assert.True(world.TryWakeNativeCatacombsGargoyle(f.Target));
        for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
        var initial = f.Target.NativeInitialization!;
        f.Target.RestoreNativeInitialization(initial with {
            InitialState = initial.InitialState with { Last = new(44, 40) },
        }, 17, 29);
        f.Target.RestoreNativeAiVars(new(1, 0, false, 1, 0, 0));
        f.Target.RestoreActiveForTicks(255);
        f.Target.GargoyleSpecialActive = false;
        f.Player.PositionX = 80; f.Player.PositionY = 80;
        f.Simulation.AdvanceTick(1, [f.Player]);
        Assert.Null(f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.True((41, 40) == (f.Target.FuturePositionX, f.Target.FuturePositionY),
            $"future=({f.Target.FuturePositionX},{f.Target.FuturePositionY}), direction={f.Target.Direction}, active={f.Target.ActiveForTicks}, vars={f.Target.NativeAiVars}");
    }

    private static void NativeActorsRememberVisibleMovesAndKeepTheirLastTileWhenSightIsLost(int type)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: type, nativeVision: true);
        f.Target.IsPetrified = true;
        f.Player.PositionX = 44; f.Player.PositionY = 40;
        f.Simulation.AdvanceTick(1, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 40), f.Target.NativeAiVars?.LastSeenEnemy);
        f.Player.PositionY = 42;
        f.Simulation.AdvanceTick(2, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 42), f.Target.NativeAiVars?.LastSeenEnemy);
        f.Player.PositionX = 80; f.Player.PositionY = 80;
        f.Simulation.AdvanceTick(3, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 42), f.Target.NativeAiVars?.LastSeenEnemy);
        Assert.Equal((40, 40), (f.Target.PositionX, f.Target.PositionY));
    }
}
