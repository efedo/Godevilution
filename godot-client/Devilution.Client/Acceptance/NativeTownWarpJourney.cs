namespace Devilution.Client.Acceptance;

/** players.cpp StartNewLvl(WM_DIABTWARPUP) only sets warp bits; an earlier resupply may already have opened this one. */
internal static class NativeTownWarpJourney
{
    internal readonly record struct Observation(uint Level, bool TownWarpOpen, int X, int Y);
    internal sealed record Evidence(bool Opened, int ArrivalX, int ArrivalY, bool AlreadyOpenBefore, bool OpenedDuringLeg);

    /** Portal travel does not set pTownWarps. Reach the warp-up floor before proving its real round trip. */
    internal static async Task ReachFloorAsync(uint depth, Func<Observation> observe, Func<uint, Task> travel,
        Func<Task> returnThroughPortal)
    {
        if (depth is not (5 or 9 or 13)) throw new ArgumentOutOfRangeException(nameof(depth));
        var state = observe();
        if (state.Level != 0)
            throw new InvalidOperationException($"The portal restock warp approach must start in Town; observed L{state.Level}.");
        if (state.TownWarpOpen) {
            await travel(depth);
            if (observe().Level != depth)
                throw new InvalidOperationException($"The open Town warp did not reach L{depth} after portal restock.");
            return;
        }
        await returnThroughPortal();
        var level = observe().Level;
        if (level < depth || level > depth + 3)
            throw new InvalidOperationException($"The owned portal did not return within L{depth}-L{depth + 3}; observed L{level}.");
        while (level > depth) {
            var destination = level - 1;
            await travel(destination);
            level = observe().Level;
            if (level != destination)
                throw new InvalidOperationException($"The portal return's up stairs did not reach L{destination}; observed L{level}.");
        }
    }

    internal static async Task<Evidence> RunAsync(uint depth, Func<Observation> observe, Func<uint, Task> travel)
    {
        if (depth is not (5 or 9 or 13)) throw new ArgumentOutOfRangeException(nameof(depth));
        var before = observe();
        if (before.Level != depth)
            throw new InvalidOperationException($"The Town warp leg must start on L{depth}; observed L{before.Level}.");
        await travel(0);
        var arrival = observe();
        RequireTown(depth, arrival);
        await travel(depth);
        if (observe().Level != depth)
            throw new InvalidOperationException($"The Town warp did not return to L{depth}.");
        await travel(0);
        RequireTown(depth, observe());
        return new(true, arrival.X, arrival.Y, before.TownWarpOpen, !before.TownWarpOpen);
    }

    private static void RequireTown(uint depth, Observation state)
    {
        if (state.Level != 0)
            throw new InvalidOperationException($"L{depth}'s warp did not reach Town; observed L{state.Level}.");
        NativeDepthResumeEvidence.VerifyReturnWarp(depth, state.TownWarpOpen, state.X, state.Y);
    }
}
