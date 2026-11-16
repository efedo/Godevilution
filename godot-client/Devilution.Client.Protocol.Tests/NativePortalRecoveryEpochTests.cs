using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePortalRecoveryEpochTests
{
    [Theory]
    [InlineData(0U, false, false)] [InlineData(0U, true, false)]
    [InlineData(5U, false, false)] [InlineData(5U, true, false)]
    [InlineData(0U, false, true)] [InlineData(5U, true, true)]
    public void SameFloorReadmissionSyncsExistingPortalsEvenWhenContentAndArtBindingsAreRetained(uint level, bool rollback, bool changed)
    {
        using var assets = new MissileArtFixture(); var data = assets.Import();
        data = data with { PackId = NativeSpriteCatalogFormat.PackId(data) };
        Assert.True(NativeSpriteCatalog.TryParse(JsonSerializer.Serialize(data, NativeSpriteCatalogFormat.Json), "missiles", out var catalog, out var error), error);
        var world = new WorldPresentation();
        var state = new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, LevelId = level } } };
        world.ApplyPortalEpochTest(state, true, 1, true);
        state.Tick = 110;
        state.Portals.Add(new PortalSnapshot { PortalId = 7, OwnerEntityId = 1, SourceLevelId = 5, DestinationLevelId = 0,
            Bidirectional = true, RemainingTicks = 100 });
        world.ApplyPortalEpochTest(state, true, 2, true);
        Assert.Equal((0, 0), Pose(world.ResolvePortalEpochTest(catalog!, state)));
        state.Tick = 114; state.Portals[0].RemainingTicks = 96;
        world.ApplyPortalEpochTest(state, true, 3, true);
        Assert.Equal((0, 4), Pose(world.ResolvePortalEpochTest(catalog!, state)));
        world.MarkPresentationEpochPending(3);
        world.ApplyPortalEpochTest(state, false, 3, false);
        Assert.Equal(0UL, world.PresentationEpochResetCount);
        if (rollback) { state.Tick = 111; state.Portals[0].RemainingTicks = 99; }
        // A reconnect admission is new even if its retained body/content revision did not change.
        world.ApplyPortalEpochTest(state, true, 4, changed);
        Assert.Equal(1UL, world.PresentationEpochResetCount);
        Assert.Equal((1, 0), Pose(world.ResolvePortalEpochTest(catalog!, state)));
        state.Tick++;
        world.ApplyPortalEpochTest(state, true, 5, false);
        Assert.Equal((1, 1), Pose(world.ResolvePortalEpochTest(catalog!, state)));
    }
    private static (int, int) Pose(NativeSpriteSelection selection) => (selection.Region.Direction, selection.Region.Frame);
}
