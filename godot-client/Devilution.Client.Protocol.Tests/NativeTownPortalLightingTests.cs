using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeTownPortalLightingTests
{
    [Fact]
    public void NativeOpeningCounterGrowsThroughExpLightAndStaysAtFifteenInIdle()
    {
        var portal = Portal();
        // ProcessTownPortal first decrements 100 to 99, then uses expLight[0]=1.
        for (var remaining = 100; remaining >= 1; remaining--) {
            portal.RemainingTicks = (uint)remaining;
            Assert.Equal(Math.Min(100-remaining,15), NativeDungeonLightSources.TownPortalRadius(portal, 200, 200));
        }
        portal.RemainingTicks = 99;
        Assert.Equal(2, NativeDungeonLightSources.TownPortalRadius(portal, 200, 201.75));
        Assert.Equal(1, NativeDungeonLightSources.TownPortalRadius(portal, 200, 199));
    }

    [Fact]
    public void DungeonEndpointLightsBothSourceOrientationsButTownAndStaticRoutesDoNotEmit()
    {
        var scene = Scene(); var portal = Portal(); scene.Portals.Add(portal); var sources = new List<NativeLightSource>();
        NativeDungeonLightSources.CollectKnown(scene, 5, 200, sources);
        Assert.Contains(new(NativeLightSourceKind.Portal, 30, 30, 1), sources);
        (portal.SourceLevelId, portal.DestinationLevelId) = (portal.DestinationLevelId, portal.SourceLevelId);
        (portal.SourcePositionX, portal.DestinationPositionX) = (portal.DestinationPositionX, portal.SourcePositionX);
        (portal.SourcePositionY, portal.DestinationPositionY) = (portal.DestinationPositionY, portal.SourcePositionY);
        NativeDungeonLightSources.CollectKnown(scene, 5, 200, sources);
        Assert.Contains(new(NativeLightSourceKind.Portal, 30, 30, 1), sources);
        NativeDungeonLightSources.CollectKnown(scene, 0, 200, sources); Assert.Empty(sources);
        portal.OwnerEntityId = 0;
        NativeDungeonLightSources.CollectKnown(scene, 5, 200, sources); Assert.DoesNotContain(sources, source => source.Kind == NativeLightSourceKind.Portal);
    }

    [Fact]
    public void ASerializedIdlePortalKeepsItsLightAfterResumeAndRemovalRestoresTheField()
    {
        var scene = Scene(); var portal = Portal(); portal.RemainingTicks = 1; scene.Portals.Add(portal);
        var sources = new List<NativeLightSource>(); var field = new NativeDungeonLighting(48,48);
        scene = Snapshot.Parser.ParseFrom(scene.ToByteArray());
        NativeDungeonLightSources.CollectKnown(scene, 5, 10000, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(0, field.At(30,30)); Assert.True(field.At(40,30)<15);
        scene.Portals.Clear();
        NativeDungeonLightSources.CollectKnown(scene, 5, 10001, sources); field.Update(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(sources));
        Assert.Equal(15, field.At(30,30));
    }

    private static PortalSnapshot Portal() => new() { PortalId = 100, OwnerEntityId = 1, Bidirectional = true, RemainingTicks = 99,
        SourceLevelId = 5, SourcePositionX = 30, SourcePositionY = 30, DestinationLevelId = 0, DestinationPositionX = 57, DestinationPositionY = 40 };
    private static Snapshot Scene() => new() { Tick = 200, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 10, PositionY = 10, LightRadius = 7 } } };
}
