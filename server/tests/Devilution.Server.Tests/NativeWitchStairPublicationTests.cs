using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeWitchStairPublicationTests
{
    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task BoughtPortalScrollsCrossL1StairsThroughPeriodicAdvancePublicationAndFreshRestore(bool fixedPortalIdentity)
    {
        const string session = "witch-stair";
        var activation = CavesRunTestFixture.Activate();
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(session, 0, 10000, null, null, 0,
            startingPositionX: 79, startingPositionY: 20));
        runtime.Write(session, player => player.EntityId = 1);
        var player = runtime.Read(session, player => player);
        Assert.True(simulation.Execute(player, new DiabloOpenStoreIntent(2), 0).Succeeded);
        for (var n = 0; n < 5; n++) Assert.True(simulation.Execute(player, new DiabloPurchaseIntent(2, 2), 0).Succeeded);
        Assert.True(simulation.Execute(player, new DiabloCloseStoreIntent(), 0).Succeeded);
        var world = simulation.WorldState;
        var first = world.PublishedWarpTargets!.Single(w => w.SourceLevelId == 0 && w.TargetLevelId == 1);
        player.PositionX = first.TriggerX; player.PositionY = first.TriggerY;
        Assert.True(new DiabloWorldCommandProcessor(world, simulation.PlayerAnimations, true)
            .ExecuteLevelTrigger(player, 0, [player]).Succeeded);
        var stairs = world.PublishedWarpTargets.Single(w => w.SourceLevelId == 1 && w.TargetLevelId == 2);
        var adjacent = new[] { (X: stairs.TriggerX, Y: stairs.TriggerY + 1), (X: stairs.TriggerX + 1, Y: stairs.TriggerY),
            (X: stairs.TriggerX, Y: stairs.TriggerY - 1), (X: stairs.TriggerX - 1, Y: stairs.TriggerY) }
            .First(p => world.IsWalkable(1, p.X, p.Y) && !world.IsOccupied(1, p.X, p.Y, [player], player.EntityId));
        player.CurrentAction = null; player.NativeWalkPath = null;
        player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
        player.PositionX = adjacent.X; player.PositionY = adjacent.Y;
        if (fixedPortalIdentity) {
            var fixedId = simulation.Items!.Definitions.Single(item => item.NativeItemIndex == 27).ItemId;
            for (var i = 0; i < player.Belt.Count; i++)
                if (player.Belt[i].State.ItemIndex == 27)
                    player.Belt[i] = player.Belt[i] with { State = player.Belt[i].State with { StableItemId = fixedId } };
            for (var i = 0; i < player.Inventory.Count; i++)
                if (player.Inventory[i].State.ItemIndex == 27)
                    player.Inventory[i] = player.Inventory[i] with { State = player.Inventory[i].State with { StableItemId = fixedId } };
        }
        var carried = player.Inventory.Select(item => item.State).Concat(player.Belt.Select(item => item.State)).ToArray();
        Assert.Equal(5, carried.Count(item => item.ItemIndex == 27));
        Assert.True(simulation.Execute(player, new DiabloMoveToIntent(stairs.TriggerX, stairs.TriggerY, FollowPath: true), 0, [player]).Succeeded);
        Assert.NotNull(player.NativeWalkPath);
        Snapshot Build(DiabloSimulation source, AuthoritativePlayerState hero, ulong tick)
            => DiabloProtocolMapper.ToProtocolSnapshot(source.CapturePresentationSnapshot(hero, tick), items: source.Items!, spells: source.Spells);
        await using (var host = new NativeTrapHostPublicationTests.SnapshotHost(0, tick => Build(simulation, player, tick), runtime.AdvanceTo)) {
            await host.ConnectAsync();
            var snapshot = await host.PollAsync(32);
            Assert.Equal(2U, Assert.Single(snapshot.Players).LevelId);
            Assert.Equal(carried, player.Inventory.Select(item => item.State).Concat(player.Belt.Select(item => item.State)));
            Assert.Null(host.Server.LastClientFailure);
            Assert.False(host.Server.Completion.IsCompleted);
        }
        var codec = new DiabloCohortCodec();
        var saved = codec.Serialize(simulation.CaptureCohortState(runtime));
        var candidate = CavesRunTestFixture.Activate().CohortCandidateFactory!(codec.Deserialize(saved));
        var restored = candidate.CreateRuntime();
        var hero = restored.Read(session, hero => hero);
        Assert.Equal(saved, codec.Serialize(candidate.Simulation.CaptureCohortState(restored)));
        await using var freshHost = new NativeTrapHostPublicationTests.SnapshotHost(32,
            tick => Build(candidate.Simulation, hero, tick), restored.AdvanceTo);
        await freshHost.ConnectAsync();
        Assert.Equal(2U, freshHost.Model.Snapshot!.Players.Single().LevelId);
        Assert.Equal(5, hero.Inventory.Count(item => item.State.ItemIndex == 27) + hero.Belt.Count(item => item.State.ItemIndex == 27));
    }
}
