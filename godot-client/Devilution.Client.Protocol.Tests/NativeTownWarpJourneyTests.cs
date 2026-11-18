using Devilution.Client.Acceptance;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeTownWarpJourneyTests
{
    [Theory]
    [InlineData(0U)] [InlineData(8U)] [InlineData(13U)]
    public async Task AClosedCavesWarpCannotUseAMissingOrWrongFamilyPortalReturn(uint returnedLevel)
    {
        var state = new NativeTownWarpJourney.Observation(0, false, 80, 21);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.ReachFloorAsync(9,
            () => state, _ => throw new Exception("No route may be invented from the wrong portal floor"),
            () => { state = state with { Level = returnedLevel }; return Task.CompletedTask; }));
        Assert.Contains("owned portal did not return within L9-L12", error.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task PortalRestockWarpApproachStillRequiresTheExactArrival(bool open)
    {
        var state = new NativeTownWarpJourney.Observation(0, open, 80, 21);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.ReachFloorAsync(9,
            () => state, _ => Task.CompletedTask,
            () => { state = state with { Level = 12 }; return Task.CompletedTask; }));
        Assert.Contains(open ? "open Town warp did not reach L9" : "up stairs did not reach L11", error.Message);
    }

    [Theory]
    [InlineData(5U, 49, 22)] [InlineData(9U, 18, 69)] [InlineData(13U, 41, 81)]
    public async Task AClosedWarpMustOpenAndCompleteTheRealRoundTrip(uint depth, int x, int y)
    {
        var state = new NativeTownWarpJourney.Observation(depth, false, 60, 40);
        var trips = new List<uint>();
        Task Travel(uint destination) {
            trips.Add(destination);
            state = new(destination, state.TownWarpOpen || destination == 0, destination == 0 ? x : 60, destination == 0 ? y : 40);
            return Task.CompletedTask;
        }
        var result = await NativeTownWarpJourney.RunAsync(depth, () => state, Travel);
        Assert.Equal(new uint[] { 0, depth, 0 }, trips);
        Assert.Equal(new(true, x, y, false, true), result);
    }

    [Theory]
    [InlineData(5U, 49, 22)] [InlineData(9U, 18, 69)] [InlineData(13U, 41, 81)]
    public async Task EarlierResupplyPermanentlyOpensTheWarpWithoutInvalidatingTheLaterLeg(uint depth, int x, int y)
    {
        var state = new NativeTownWarpJourney.Observation(depth, false, 60, 40);
        var trips = new List<uint>();
        Task Travel(uint destination) {
            trips.Add(destination);
            state = new(destination, state.TownWarpOpen || destination == 0, destination == 0 ? x : 60, destination == 0 ? y : 40);
            return Task.CompletedTask;
        }
        // Recorded Caves failure: L10 -> L9 -> Town to restock, then back to L9/L10,
        // and a later descent return to L9. Native never clears the earlier warp-up bit.
        await Travel(0); await Travel(depth); trips.Clear();
        var result = await NativeTownWarpJourney.RunAsync(depth, () => state, Travel);
        Assert.Equal(new uint[] { 0, depth, 0 }, trips);
        Assert.Equal(new(true, x, y, true, false), result);
    }

    [Theory]
    [InlineData(0U)] [InlineData(8U)] [InlineData(10U)]
    public async Task AnOpenWarpDoesNotPermitStartingOnTheWrongFloor(uint level)
    {
        var moves = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.RunAsync(9,
            () => new(level, true, 18, 69), _ => { moves++; return Task.CompletedTask; }));
        Assert.Contains("must start on L9", error.Message);
        Assert.Equal(0, moves);
    }

    [Theory]
    [InlineData(0U, false, 18, 69)]
    [InlineData(0U, true, 49, 22)]
    [InlineData(9U, true, 18, 69)]
    public async Task ArrivalMustReallyBeInTownWithTheNativeCoordinatesAndAnOpenWarp(uint arrivalLevel, bool open, int x, int y)
    {
        var state = new NativeTownWarpJourney.Observation(9, false, 60, 40);
        var moves = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.RunAsync(9, () => state,
            _ => { moves++; state = new(arrivalLevel, open, x, y); return Task.CompletedTask; }));
        Assert.Equal(1, moves);
    }

    [Fact]
    public async Task APreviouslyOpenWarpCannotHideAFailedTripOrAClosedWarpAfterReturning()
    {
        var state = new NativeTownWarpJourney.Observation(9, true, 60, 40);
        var moves = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.RunAsync(9, () => state,
            _ => throw new InvalidOperationException("Rejected/NotAllowed")));
        Assert.Equal("Rejected/NotAllowed", error.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownWarpJourney.RunAsync(9, () => state, destination => {
            moves++;
            state = new(destination, moves < 3, destination == 0 ? 18 : 60, destination == 0 ? 69 : 40);
            return Task.CompletedTask;
        }));
        Assert.Equal(3, moves);
    }
}
