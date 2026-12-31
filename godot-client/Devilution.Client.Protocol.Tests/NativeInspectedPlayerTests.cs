using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** InspectPlayer over level-scoped snapshots. */
public sealed class NativeInspectedPlayerTests
{
    private static Snapshot View(uint[] onLevel, params uint[] elsewhere)
    {
        var snapshot = new Snapshot();
        snapshot.Players.Add(onLevel.Select(id => new PlayerSnapshot { EntityId = id, CharacterName = $"P{id}" }));
        snapshot.PlayerRoster.Add(onLevel.Concat(elsewhere).Select(id => new PlayerRosterEntry { EntityId = id, CharacterName = $"P{id}" }));
        return snapshot;
    }

    [Fact]
    public void APlayerStaysInspectedOnAnotherLevelUntilItLeavesTheGame()
    {
        var inspected = new NativeInspectedPlayer();
        inspected.Observe(View([1, 2], 3));
        Assert.False(inspected.CanInspect(3, 1));
        inspected.Inspect(3, 1);
        Assert.Null(inspected.Player);
        inspected.Inspect(2, 1);
        Assert.Equal(2U, inspected.Player!.EntityId);
        var moved = View([1, 2], 3);
        moved.Players[1].Gold = 7;
        inspected.Observe(moved);
        Assert.Equal(7U, inspected.Player!.Gold);
        inspected.Observe(View([1], 2, 3));
        Assert.Equal(7U, inspected.Player!.Gold);
        inspected.Observe(View([1], 3));
        Assert.Null(inspected.Player);
    }

    [Fact]
    public void InspectingOneselfOrANewSessionEndsIt()
    {
        var inspected = new NativeInspectedPlayer();
        inspected.Observe(View([1, 2]));
        inspected.Inspect(2, 1);
        inspected.Inspect(1, 1);
        Assert.False(inspected.Stop());
        inspected.Inspect(2, 1);
        Assert.True(inspected.Stop());
        inspected.Inspect(2, 1);
        inspected.Observe(null);
        Assert.Null(inspected.Player);
        Assert.False(inspected.CanInspect(2, 1));
    }

    [Fact]
    public void TheRosterNamesPlayersOnEveryLevelInPlayerOrder()
    {
        Assert.Equal([(1U, "P1"), (2U, "P2"), (3U, "P3")], NativeInspectedPlayer.Roster(View([3, 1], 2)));
        var older = View([1, 2], 3);
        foreach (var entry in older.PlayerRoster) entry.CharacterName = "";
        Assert.Equal([(1U, "P1"), (2U, "P2")], NativeInspectedPlayer.Roster(older));
        Assert.Empty(NativeInspectedPlayer.Roster(null));
    }
}
