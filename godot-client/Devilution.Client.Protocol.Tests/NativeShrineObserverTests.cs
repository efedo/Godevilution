using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** OperateShrine shows its message only to the player who operated the shrine. */
public sealed class NativeShrineObserverTests
{
    private static ObjectSnapshot Shrine(uint id, bool usable, uint level = 2, uint type = 3)
        => new() { EntityId = id, LevelId = level, NativeObjectId = 59, NativeShrineInteractable = usable, NativeShrineType = type };

    [Fact]
    public void OnlyTheLocalPlayersOwnShrineShowsItsMessage()
    {
        var observer = new NativeShrineObserver();
        Assert.Empty(observer.Observe(2, [Shrine(1, true), Shrine(2, true)]));
        observer.Requested(1);
        // Another player uses shrine 2: no message here.
        Assert.Empty(observer.Observe(2, [Shrine(1, true), Shrine(2, false)]));
        Assert.Equal([3], observer.Observe(2, [Shrine(1, false), Shrine(2, false)]));
        Assert.Empty(observer.Observe(2, [Shrine(1, false), Shrine(2, false)]));
    }

    [Fact]
    public void StaleRequestsExpire()
    {
        var observer = new NativeShrineObserver();
        observer.Observe(2, [Shrine(1, true), Shrine(2, false)]);
        // A request for a used shrine, a door or another object lapses at once.
        observer.Requested(2);
        observer.Requested(99);
        Assert.Empty(observer.Observe(2, [Shrine(1, true), Shrine(2, false)]));
        // A request survives until its shrine flips, but not a level change.
        observer.Requested(1);
        Assert.Empty(observer.Observe(2, [Shrine(1, true)]));
        Assert.Empty(observer.Observe(3, [Shrine(7, true, level: 3)]));
        Assert.Empty(observer.Observe(2, [Shrine(1, true)]));
        Assert.Empty(observer.Observe(2, [Shrine(1, false)]));
    }
}
