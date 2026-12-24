using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The hero list's stat block, kept in a side file so heroes.json and older rosters are unchanged. */
public sealed class LocalHeroStatsTests
{
    [Fact]
    public void StatsRoundTripWithoutChangingTheRosterFile()
    {
        var root = Directory.CreateTempSubdirectory("shops-stats-").FullName;
        try {
            var roster = new LocalHeroRoster(root);
            var hero = roster.Create("Aidan", 0, GameMode.SinglePlayer);
            var other = roster.Create("Bryn", 2, GameMode.Multiplayer);
            var rosterBytes = File.ReadAllBytes(Path.Combine(root, "heroes.json"));
            Assert.Null(roster.Stats(hero));

            roster.RecordStats(hero, new(12, 60, 20, 35, 40));
            roster.RecordStats(other, new(3, 15, 35, 20, 25));
            var reopened = new LocalHeroRoster(root);
            Assert.Equal(new LocalHeroStats(12, 60, 20, 35, 40), reopened.Stats(hero));
            Assert.Equal(new LocalHeroStats(3, 15, 35, 20, 25), reopened.Stats(other));
            Assert.Equal(rosterBytes, File.ReadAllBytes(Path.Combine(root, "heroes.json")));
            Assert.Equal(hero, Assert.Single(reopened.List(GameMode.SinglePlayer)));

            // Invalid values are not recorded; a deleted hero's entry is dropped at the next write.
            roster.RecordStats(hero, new(0, 60, 20, 35, 40));
            Assert.Equal(12U, roster.Stats(hero)!.Level);
            roster.Delete(other);
            roster.RecordStats(hero, new(13, 61, 20, 35, 40));
            Assert.DoesNotContain(other.Id.ToString(), File.ReadAllText(Path.Combine(root, "hero-stats.json")), StringComparison.OrdinalIgnoreCase);
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AnUnreadableSideFileShowsNoStatsAndIsReplacedOnTheNextRecord()
    {
        var root = Directory.CreateTempSubdirectory("shops-stats-corrupt-").FullName;
        try {
            var roster = new LocalHeroRoster(root);
            var hero = roster.Create("Aidan", 1, GameMode.SinglePlayer);
            File.WriteAllText(Path.Combine(root, "hero-stats.json"), "{not json");
            Assert.Null(roster.Stats(hero));
            Assert.Single(roster.List(GameMode.SinglePlayer));
            roster.RecordStats(hero, new(2, 25, 25, 25, 20));
            Assert.Equal(new LocalHeroStats(2, 25, 25, 25, 20), roster.Stats(hero));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }
}
