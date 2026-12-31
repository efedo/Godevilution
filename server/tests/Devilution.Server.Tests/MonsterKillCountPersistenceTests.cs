using System.Text.Json.Nodes;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** Native MonsterKillCounts in cohort saves and on the wire: additive, and private to the receiving player. */
public sealed class MonsterKillCountPersistenceTests
{
    private static readonly MonsterKillCountState[] Counts = [new(0, 31), new(85, 2)];

    [Fact]
    public void CohortSavesRoundTripTheCountsAndOmitThemWhenEmpty()
    {
        var codec = new DiabloCohortCodec();
        var (counted, hero, fixture) = Checkpoint(Counts);
        var bytes = codec.Serialize(counted);
        var decoded = codec.Deserialize(bytes);
        Assert.Equal(Counts, Assert.Single(decoded.Participants).Player.MonsterKillCounts);
        Assert.Equal(bytes, codec.Serialize(decoded));

        var (empty, _, _) = Checkpoint([]);
        var emptyBytes = codec.Serialize(empty);
        Assert.DoesNotContain("MonsterKillCounts", emptyBytes);

        // A save without the field loads and starts from zero.
        var old = JsonNode.Parse(bytes)!;
        Assert.True(RemoveCounts(old));
        var restored = codec.Deserialize(old.ToJsonString());
        Assert.Null(Assert.Single(restored.Participants).Player.MonsterKillCounts);
        Assert.Equal(emptyBytes, codec.Serialize(restored));

        var fresh = new NativeShrineTestFixture(5, 13);
        var loaded = NativeShrineHostPublicationTests.Player(fresh, 5);
        var saved = fixture.Simulation.CaptureSnapshot(hero, 0);
        fresh.Simulation.RestoreSnapshot(loaded, saved with { Player = decoded.Participants[0].Player });
        Assert.Equal(Counts, loaded.CaptureMonsterKillCounts());
        fresh.Simulation.RestoreSnapshot(loaded, saved with { Player = restored.Participants[0].Player });
        Assert.Null(loaded.CaptureMonsterKillCounts());
        Assert.Throws<InvalidDataException>(() => fresh.Simulation.RestoreSnapshot(loaded,
            saved with { Player = saved.Player with { MonsterKillCounts = [new(200, 1)] } }));
    }

    [Fact]
    public void OnlyTheReceivingPlayerSeesItsOwnCounts()
    {
        var fixture = new NativeShrineTestFixture(5, 13, mode: DiabloGameMode.Multiplayer);
        var hero = NativeShrineHostPublicationTests.Player(fixture, 5);
        var peer = NativeShrineHostPublicationTests.Player(fixture, 5);
        (peer.EntityId, peer.PositionX) = (2, peer.PositionX + 1);
        Snapshot View(AuthoritativePlayerState receiver) => DiabloProtocolMapper.ToProtocolSnapshot(
            fixture.Simulation.CapturePresentationSnapshot(receiver, 0), [Player(hero), Player(peer)], spells: fixture.Spells);
        StorePlayerSnapshot Player(AuthoritativePlayerState player) => fixture.Simulation.CapturePlayerState(player);
        var before = View(hero);
        Assert.All(before.Players, player => Assert.Empty(player.MonsterKillCounts));

        hero.RestoreMonsterKillCounts(Counts);
        var own = View(hero);
        Assert.Equal([(0U, 31U), (85U, 2U)], own.Players[0].MonsterKillCounts.Select(count => (count.MonsterType, count.Kills)));
        Assert.Empty(own.Players[1].MonsterKillCounts);
        Assert.All(View(peer).Players, player => Assert.Empty(player.MonsterKillCounts));
        Assert.Equal(SnapshotStateHasher.Compute(before), SnapshotStateHasher.Compute(own));
        Admit(own);

        foreach (var corrupt in new Action<PlayerSnapshot>[] {
            value => value.MonsterKillCounts[0].Kills = 0,
            value => value.MonsterKillCounts[1].MonsterType = 0,
            value => value.MonsterKillCounts[1].MonsterType = 138,
            value => value.MonsterKillCounts[1].Kills = 0x80000000,
        }) {
            var invalid = own.Clone();
            corrupt(invalid.Players[0]);
            Assert.Throws<InvalidDataException>(() => Admit(invalid));
            Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: invalid)));
        }
    }

    private static void Admit(Snapshot snapshot) => AuthoritativeSnapshotValidator.Validate(snapshot);

    private static (DiabloCohortState State, AuthoritativePlayerState Hero, NativeShrineTestFixture Fixture) Checkpoint(
        IReadOnlyList<MonsterKillCountState> counts)
    {
        var fixture = new NativeShrineTestFixture(5, 13);
        var hero = NativeShrineHostPublicationTests.Player(fixture, 5);
        hero.RestoreMonsterKillCounts(counts);
        return (NativeShrineHostPublicationTests.Checkpoint(fixture, hero, fixture.Simulation.CaptureSnapshot(hero, 0), 5), hero, fixture);
    }

    private static bool RemoveCounts(JsonNode node) => node switch {
        JsonObject value => value.Remove("MonsterKillCounts") | value.ToArray().Count(child => child.Value is not null && RemoveCounts(child.Value)) != 0,
        JsonArray array => array.Count(child => child is not null && RemoveCounts(child)) != 0,
        _ => false,
    };
}
