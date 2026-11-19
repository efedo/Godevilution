using Devilution.Diablo;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeHeroTownWarpEntryTests
{
    [Theory] [InlineData(5U, 1)] [InlineData(9U, 3)] [InlineData(13U, 7)]
    public void SavedFlagsEnterTheFamilyThroughItsNativeTownTriggerWithoutGeneratingEarlierFloors(uint start, int bits)
    {
        var content = HellRoutingTestFixture.Activate();
        var simulation = content.Simulation; var world = simulation.WorldState;
        var rng = simulation.RandomState;
        world.RestoreNativeHeroTownWarpUnlocks((AuthoritativeTownWarpUnlocks)bits);
        Assert.Equal(rng, simulation.RandomState);
        var trigger = world.PublishedWarpTargets!.Single(route => route.SourceLevelId == 0 && route.TargetLevelId == start);
        var player = content.PlayerLoadouts.CreateTemplate("section", 0, null, null, null, 0,
            startingPositionX: trigger.TriggerX, startingPositionY: trigger.TriggerY).CreatePlayer();
        player.EntityId = 17;
        var processor = AuthoritativeCavesRoutingTests.Commands(simulation);
        Assert.True(processor.ExecuteLevelTrigger(player, 1, [player]).Succeeded);
        Assert.Equal(start, player.LevelId);
        Assert.True(world.OwnsNativePopulationLevel(start));
        for (uint floor = 2; floor < start; floor++) Assert.False(world.OwnsNativePopulationLevel(floor));
        Assert.Equal((AuthoritativeTownWarpUnlocks)bits, world.NativeTownCatalog!.Settings.WarpUnlocks);
    }

    [Theory] [InlineData(8U, 47, 26, 55, 56)] [InlineData(98U, 49, 64, 81, 76)]
    public void RequiredObjectSeedsUseTheNativeTownWarpEntryRatherThanTheOlderStairMeasurement(uint seed, int x, int y, int stairX, int stairY)
    {
        var warp = AuthoritativeCatacombsGenerator.Generate(5, seed, AuthoritativeCatacombsEntry.TownWarpDown);
        var stairs = AuthoritativeCatacombsGenerator.Generate(5, seed, AuthoritativeCatacombsEntry.Main);
        Assert.Equal((x, y), (warp.EntryPosition.X, warp.EntryPosition.Y));
        Assert.Equal((stairX, stairY), (stairs.EntryPosition.X, stairs.EntryPosition.Y));
        Assert.Equal(stairs.MegaTiles, warp.MegaTiles);
    }

    [Fact]
    public void LoadingSavedHeroFlagsReplacesThePreviousTownFlagsWithoutChangingGameplayRng()
    {
        var simulation = HellRoutingTestFixture.Activate().Simulation;
        var world = simulation.WorldState; var rng = simulation.RandomState;
        world.RestoreNativeHeroTownWarpUnlocks((AuthoritativeTownWarpUnlocks)7);
        world.RestoreNativeHeroTownWarpUnlocks(AuthoritativeTownWarpUnlocks.Catacombs);
        Assert.Equal(AuthoritativeTownWarpUnlocks.Catacombs, world.NativeTownCatalog!.Settings.WarpUnlocks);
        Assert.False(world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Caves));
        Assert.False(world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Hell));
        world.RestoreNativeHeroTownWarpUnlocks(AuthoritativeTownWarpUnlocks.None);
        Assert.False(world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Catacombs));
        Assert.Equal(rng, simulation.RandomState);
    }

    [Fact]
    public void MultiplayerIgnoresSavedBitsAsNativeIsWarpOpenDoes()
    {
        var world = HellRoutingTestFixture.Activate(mode: DiabloGameMode.Multiplayer).Simulation.WorldState;
        world.RestoreNativeHeroTownWarpUnlocks(AuthoritativeTownWarpUnlocks.Catacombs);
        Assert.True(world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Hell));
        Assert.Equal(AuthoritativeTownWarpUnlocks.None, world.NativeTownCatalog!.Settings.WarpUnlocks);
        Assert.Throws<InvalidDataException>(() => world.RestoreNativeHeroTownWarpUnlocks((AuthoritativeTownWarpUnlocks)8));
    }
}
