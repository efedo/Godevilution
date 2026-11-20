using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeAutomapPublicationTests
{
    [Fact]
    public async Task CathedralAutomapPublishesTheGeneratedLayerWithoutChangingSavedGeometryOrHash()
    {
        var fixture = new NativeShrineTestFixture(1, 0);
        var hero = NativeShrineHostPublicationTests.Player(fixture, 1);
        Snapshot Capture(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(
            fixture.Simulation.CapturePresentationSnapshot(hero, tick), spells: fixture.Spells,
            levelGeometry: fixture.World.CapturePresentationLevelGeometry());
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(0, Capture, _ => { });
        await host.ConnectAsync();
        var frame = host.Model.Snapshot!;
        var geometry = frame.LevelGeometry.Single(level => level.LevelId == 1);
        Assert.Empty(geometry.NativeMegaTileLayer);
        Assert.Equal(1600, geometry.NativeAutomapTiles.Count);
        Assert.Contains(geometry.NativeAutomapTiles, tile => tile != 0);
        var saved = fixture.World.World!.CaptureGeometryState().Levels!.Single(level => level.LevelId == 1);
        Assert.Empty(saved.NativeMegaTileLayer);
        var withoutAutomap = frame.Clone();
        withoutAutomap.LevelGeometry.Single(level => level.LevelId == 1).NativeAutomapTiles.Clear();
        Assert.Equal(SnapshotStateHasher.Compute(withoutAutomap),
            SnapshotStateHasher.Compute(frame));
    }
}
