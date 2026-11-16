using Devilution.Diablo;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Commands and native walk continuations must respect the same complete object footprint. */
public sealed class SolidObjectMovementTests
{
    public static IEnumerable<object[]> NativeCases =>
        from depth in new[] { 1, 2, 3, 4, 5, 8 }
        from type in new[] { 5, 48 }
        from opened in new[] { false, true }
        from dy in type == 48 ? new[] { 0, -1 } : new[] { 0 }
        select new object[] { depth, type, opened, dy };

    [Theory]
    [MemberData(nameof(NativeCases))]
    public void NativeMoveMoveToAndFollowPathNeverEnterEitherSolidCell(int depth, int type, bool opened, int dy)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: type, nativeMovement: true);
        var player = Player(depth, 49, 50);
        if (opened) Assert.True(fixture.Simulation.Execute(player, new DiabloOperateObjectIntent(fixture.Shrine.EntityId), 0, [player]).Succeeded);
        player.PositionY = 50 + dy;
        var origin = (player.PositionX, player.PositionY);
        Assert.True(fixture.World.IsOccupied((uint)depth, 50, 50 + dy, [player], player.EntityId));
        ulong tick = 1;
        foreach (var intent in new DiabloWorldIntent[] {
            new DiabloMoveIntent(1, 0), new DiabloMoveToIntent(50, 50 + dy), new DiabloMoveToIntent(50, 50 + dy, FollowPath: true),
        }) {
            fixture.Simulation.Execute(player, intent, tick, [player]);
            for (var step = 0; step < 25; step++) {
                fixture.Simulation.AdvanceTick(tick++, [player]);
                Assert.Equal(origin, (player.PositionX, player.PositionY));
                Assert.Equal(origin, (player.FuturePositionX, player.FuturePositionY));
            }
            Assert.Null(player.CurrentAction); Assert.Null(player.NativeWalkPath);
        }
    }

    [Theory]
    [InlineData(1, 5)] [InlineData(2, 48)] [InlineData(3, 48)] [InlineData(4, 48)] [InlineData(5, 5)] [InlineData(8, 5)]
    public void NativeFollowPathRoutesAroundAnOpenedObjectAndStopsAtItsRealTarget(int depth, int type)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: type, nativeMovement: true);
        var player = Player(depth, 49, 50);
        Assert.True(fixture.Simulation.Execute(player, new DiabloOperateObjectIntent(fixture.Shrine.EntityId), 0, [player]).Succeeded);
        player.PositionX = 48;
        Assert.True(fixture.Simulation.Execute(player, new DiabloMoveToIntent(52, 50, FollowPath: true), 1, [player]).Succeeded);
        for (ulong tick = 1; tick <= 200; tick++) {
            fixture.Simulation.AdvanceTick(tick, [player]);
            Assert.False(fixture.World.IsOccupied((uint)depth, player.FuturePositionX, player.FuturePositionY, [], player.EntityId));
            if (player.CurrentAction is null && player.NativeWalkPath is null) break;
        }
        Assert.Equal((52, 50), (player.PositionX, player.PositionY));
        Assert.Null(player.CurrentAction); Assert.Null(player.NativeWalkPath);
    }

    [Theory]
    [InlineData(1)] [InlineData(3)] [InlineData(5)] [InlineData(8)]
    public void NativeAllowsADiagonalPastAnObjectWhenTheDestinationAndStaticCornerAreOpen(int depth)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: 5, nativeMovement: true);
        var player = Player(depth, 49, 50);
        Assert.True(fixture.Simulation.Execute(player, new DiabloMoveIntent(1, -1), 1, [player]).Succeeded);
        for (ulong tick = 1; tick <= 20; tick++) fixture.Simulation.AdvanceTick(tick, [player]);
        Assert.Equal((50, 49), (player.PositionX, player.PositionY));
        player.PositionX = 49; player.PositionY = 50;
        Assert.True(fixture.Simulation.Execute(player, new DiabloMoveToIntent(50, 49, FollowPath: true), 21, [player]).Succeeded);
        for (ulong tick = 21; tick <= 60; tick++) fixture.Simulation.AdvanceTick(tick, [player]);
        Assert.Equal((50, 49), (player.PositionX, player.PositionY));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(8)]
    public void AuthoredChestAndBothSarcophagusCellsStaySolidAfterOperate(int depth)
    {
        foreach (var type in new uint[] { 5, 6, 7, 48, 68, 69, 70 })
        foreach (var opened in new[] { false, true })
        foreach (var dy in type == 48 ? new[] { 0, -1 } : new[] { 0 }) {
            var value = new AuthoritativeWorldObject(2, type, (uint)depth, 5, 5,
                nativeObjectId: type, hideWhenActivated: false, effectKind: AuthoritativeObjectEffectKind.Heal, effectAmount: 1);
            var world = new AuthoritativeWorld(); world.AddLevel(new((uint)depth, 12, 12));
            var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) { World = world, Objects = [value] });
            var player = Player(depth, 4, 5);
            if (opened) Assert.True(simulation.Execute(player, new DiabloOperateObjectIntent(value.EntityId), 0, [player]).Succeeded);
            player.PositionY = 5 + dy;
            Assert.True(simulation.WorldState.IsOccupied((uint)depth, 5, 5 + dy, [player], player.EntityId), $"L{depth} type {type} opened={opened} cell dy={dy}");
            Assert.False(simulation.Execute(player, new DiabloMoveIntent(1, 0), 1, [player]).Succeeded);
            simulation.Execute(player, new DiabloMoveToIntent(5, 5 + dy), 2, [player]);
            Assert.Equal((4, 5 + dy), (player.PositionX, player.PositionY));
        }
    }

    internal static AuthoritativePlayerState Player(int depth, int x, int y)
    {
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0).CreatePlayer();
        player.EntityId = 1; player.LevelId = (uint)depth; player.PositionX = x; player.PositionY = y;
        return player;
    }
}
