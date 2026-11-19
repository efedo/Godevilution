using Devilution.Client.Acceptance;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeDepthSectionTests
{
    [Theory]
    [InlineData("Cathedral", 1U, 4U, 0U)] [InlineData("Catacombs", 5U, 8U, 1U)]
    [InlineData("Caves", 9U, 12U, 2U)] [InlineData("Hell", 13U, 16U, 4U)]
    public async Task SectionDefaultsEnterOnlyTheRealTownEntranceAndRetainTheirOwnFourFloors(string section, uint start, uint target, uint bit)
    {
        var plan = NativeDepthJourneySection.Resolve(section, 4, false, 1, false, false, false, false, false);
        Assert.Equal((start, target, start, bit), (plan.StartDepth, plan.TargetDepth, plan.FirstFightDepth, plan.RequiredTownWarp));
        Assert.Equal($"warrior-l{target}.json", plan.HeroFile);
        var state = new NativeTownWarpJourney.Observation(0, true, 75, 68);
        var steps = new List<uint>();
        await NativeTownWarpJourney.EnterSectionAsync(start, () => state, level => {
            steps.Add(level); state = new(level, true, 40, 40); return Task.CompletedTask;
        });
        Assert.Equal(new[] { start }, steps); // No L1 stair walk for deeper sections.
        var floors = Enumerable.Range((int)start, 4).Select(n => (uint)n).ToArray();
        NativeDepthJourneySection.VerifyFloors(start, target, floors);
        Assert.Throws<InvalidOperationException>(() => NativeDepthJourneySection.VerifyFloors(start, target, floors[..3]));
        if (start != 1)
            Assert.Throws<InvalidOperationException>(() => NativeDepthJourneySection.VerifyFloors(start, target, [1, 2, 3, 4]));
        floors[2] = floors[1];
        Assert.Throws<InvalidOperationException>(() => NativeDepthJourneySection.VerifyFloors(start, target, floors));
    }

    [Theory] [InlineData(1U, "Cathedral", 1U)] [InlineData(5U, "Catacombs", 5U)]
    [InlineData(8U, "Catacombs", 5U)] [InlineData(12U, "Caves", 9U)] [InlineData(16U, "Hell", 13U)]
    public void LegacyDepthArgumentsInferTheSectionAndClampOnlyTheObsoleteShallowFightStart(uint target, string name, uint start)
    {
        var plan = NativeDepthJourneySection.Resolve(null!, target, true, 1, true, false, false, false, false);
        Assert.Equal((name, start, target, start), (plan.Name, plan.StartDepth, plan.TargetDepth, plan.FirstFightDepth));
    }

    [Theory] [InlineData("Cathedral", false, true, false, false)] [InlineData("Hell", true, false, false, false)]
    [InlineData("Caves", false, false, true, false)] [InlineData("Hell", false, false, false, true)]
    public void RequiredObjectsCannotBeSatisfiedByAnotherSection(string section, bool sarc, bool door, bool shrine, bool theme)
        => Assert.Throws<ArgumentException>(() => NativeDepthJourneySection.Resolve(section, 4, false, 1, false, sarc, door, shrine, theme));

    [Fact]
    public void RequiredSeedsMapToTheirOwningSectionAndLegacyShortTargetsStillWork()
    {
        Assert.Equal("Cathedral", NativeDepthJourneySection.Resolve(null!, 4, false, 1, false, true, false, false, false).Name);
        foreach (var kind in new[] { 0, 1, 2 }) {
            var plan = NativeDepthJourneySection.Resolve(null!, 4, false, 1, false, false, kind == 0, kind == 1, kind == 2);
            Assert.Equal(("Catacombs", 5U, 8U), (plan.Name, plan.StartDepth, plan.TargetDepth));
        }
        var theme = NativeDepthJourneySection.Resolve("Catacombs", 5, true, 5, true, false, false, false, true);
        Assert.Equal((5U, 5U), (theme.StartDepth, theme.TargetDepth));
        Assert.Throws<ArgumentException>(() => NativeDepthJourneySection.Resolve("Catacombs", 4, true, 1, false, false, false, false, false));
    }

    [Theory] [InlineData(1U)] [InlineData(5U)] [InlineData(9U)] [InlineData(13U)]
    public async Task MissingEntranceOrWrongArrivalFailsWithoutFallingBackThroughEarlierFloors(uint start)
    {
        var calls = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.EnterSectionAsync(start,
            () => new(0, false, 0, 0), _ => { calls++; return Task.CompletedTask; }));
        Assert.Equal(0, calls);
        await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.EnterSectionAsync(start,
            () => new(0, true, 0, 0), _ => { calls++; return Task.CompletedTask; }));
        Assert.Equal(1, calls);
    }

    [Theory] [InlineData(0)] [InlineData(24)] [InlineData(32)] [InlineData(45)]
    public void RequiredSeedApproachesUseTheStageDeadlineInsteadOfTheOldStairProximityFilter(int steps)
    {
        Assert.True(NativeDepthJourneySection.CanAttemptObjectApproach(steps, required: true));
        Assert.Equal(steps <= 24, NativeDepthJourneySection.CanAttemptObjectApproach(steps, required: false));
        Assert.False(NativeDepthJourneySection.CanAttemptObjectApproach(null, required: true));
    }

    [Theory] [InlineData(9U, 12U)] [InlineData(13U, 16U)]
    public void DeeperSectionsDoNotRequireAnUnvisitedCatacombsChest(uint start, uint target)
    {
        Assert.False(NativeDepthJourneySection.IncludesCatacombs(start, target));
        NativeCatacombsChestStage.VerifyAvailability(target, null, false, start);
        Assert.Throws<InvalidOperationException>(() => NativeCatacombsChestStage.VerifyAvailability(8, null, false, 5));
    }
}
