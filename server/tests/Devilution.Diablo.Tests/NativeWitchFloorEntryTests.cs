using Devilution.Diablo;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeWitchFloorEntryTests
{
    [Theory]
    [InlineData(2U, false)] [InlineData(5U, false)] [InlineData(9U, false)] [InlineData(13U, false)]
    [InlineData(2U, true)] [InlineData(5U, true)] [InlineData(9U, true)] [InlineData(13U, true)]
    public void BoughtFixedWitchRowsEnterEveryNativeFamilyWithoutChangingTheirIdentity(uint depth, bool fixedPortalIdentity)
    {
        var activation = HellRoutingTestFixture.Activate();
        var simulation = activation.Simulation;
        var hero = activation.PlayerLoadouts.CreateTemplate("witch-entry", 0, 10000, null, null, 0,
            startingPositionX: 79, startingPositionY: 20).CreatePlayer();
        hero.EntityId = 17;
        Assert.True(simulation.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        var offers = simulation.CapturePresentationSnapshot(hero, 0).ActiveStore!.Items;
        foreach (var slot in new uint[] { 0, 1, 2 })
            Assert.True(simulation.Execute(hero, new DiabloPurchaseIntent(2, slot), 0).Succeeded);
        Assert.True(simulation.Execute(hero, new DiabloCloseStoreIntent(), 0).Succeeded);
        if (fixedPortalIdentity) {
            var portal = Assert.Single(hero.Belt, item => item.State.ItemIndex == 27);
            var fixedId = simulation.Items!.Definitions.Single(item => item.NativeItemIndex == 27).ItemId;
            hero.Belt[hero.Belt.IndexOf(portal)] = portal with { State = portal.State with { StableItemId = fixedId } };
        }
        var carried = hero.Inventory.Select(item => item.State).Concat(hero.Belt.Select(item => item.State)).ToArray();
        Assert.Equal(new[] { 25, 27, 30 }, carried.Where(item => item.ItemIndex is 25 or 27 or 30).Select(item => item.ItemIndex).Order());
        var world = simulation.WorldState;
        Assert.DoesNotContain(27, world.NativeItemRuntime!.Profile.ItemBindings.Keys);
        if (depth == 2) {
            var stairs = world.PublishedWarpTargets!.Single(route => route.SourceLevelId == 1 && route.TargetLevelId == 2);
            hero.LevelId = 1; hero.PositionX = stairs.TriggerX; hero.PositionY = stairs.TriggerY;
        }
        var prepared = world.PrepareNativeProgressionEntry(hero, depth, [hero], simulation.Items!, simulation.Spells,
            depth == 2 ? null : AuthoritativeCatacombsEntry.TownWarpDown)!.Value;
        world.CommitNativeProgressionEntry(prepared.Admission, prepared.Entry);
        Assert.True(world.OwnsNativePopulationLevel(depth));
        Assert.Equal(carried, hero.Inventory.Select(item => item.State).Concat(hero.Belt.Select(item => item.State)));
        foreach (var item in carried)
            Assert.Equal(item.StableItemId, world.NativeItemRuntime!.GetContentBinding(item.ItemIndex, item.StableItemId).StableItemId);
        // A later Town entry must still resolve fixed and random vendor rows from the admitted content.
        foreach (var row in offers)
            Assert.Equal(row.State.StableItemId, world.NativeItemRuntime!.GetContentBinding(row.State.ItemIndex, row.State.StableItemId).StableItemId);
    }

    [Theory]
    [InlineData(2U)] [InlineData(5U)]
    public void ForgedCarriedBindingsAreStillRejectedBeforePublishingAFloor(uint depth)
    {
        var activation = CavesRunTestFixture.Activate();
        var simulation = activation.Simulation;
        var hero = activation.PlayerLoadouts.CreateTemplate("forged-witch-entry", 0, 10000, null, null, 0,
            startingPositionX: 79, startingPositionY: 20).CreatePlayer();
        hero.EntityId = 17;
        Assert.True(simulation.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        Assert.True(simulation.Execute(hero, new DiabloPurchaseIntent(2, 2), 0).Succeeded);
        var item = Assert.Single(hero.Belt, item => item.State.ItemIndex == 27);
        hero.Belt[hero.Belt.IndexOf(item)] = item with { State = item.State with { StableItemId = item.State.StableItemId + 1 } };
        var before = simulation.RandomState;
        if (depth == 2) hero.LevelId = 1;
        var failure = Assert.Throws<InvalidDataException>(() => simulation.WorldState.PrepareNativeProgressionEntry(
            hero, depth, [hero], simulation.Items!, simulation.Spells,
            depth == 2 ? null : AuthoritativeCatacombsEntry.TownWarpDown));
        Assert.Contains("carried item", failure.Message);
        Assert.False(simulation.WorldState.OwnsNativePopulationLevel(depth));
        Assert.Equal(before, simulation.RandomState);
    }
}
