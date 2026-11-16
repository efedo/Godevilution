using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeDungeonFamilyAvailabilityTests
{
    [Theory]
    [InlineData(1U, "cathedral", true)] [InlineData(4U, "cathedral", true)]
    [InlineData(5U, "catacombs", true)] [InlineData(8U, "catacombs", true)]
    [InlineData(9U, "caves", true)] [InlineData(12U, "caves", true)]
    [InlineData(13U, "hell", false)] [InlineData(16U, "hell", false)]
    public void ClientArtCanBeStagedBeforeItsProgressionFamilyBecomesAvailable(uint depth, string location, bool available)
    {
        Assert.Equal(location, NativeSpriteCatalog.Location(depth));
        Assert.Equal(available, NativeDungeonFamilies.IsAvailable(depth));
        Assert.Equal(available, NativeDungeonFamilies.IsAvailableLocation(location));
        var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(new() { Players = { new Devilution.Protocol.V1.PlayerSnapshot { EntityId = 1, LevelId = depth, LightRadius = 10 } } }, depth, 0, sources);
        // 2.8f stages all vanilla art; progression still deliberately ends at Caves.
        Assert.True(NativeDungeonArtScope.Contains(depth));
        Assert.Single(sources);
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
    }
}
