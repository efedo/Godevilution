using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

internal enum NativeApproachStepOutcome
{
    /** The hero stands on the planned cell. */
    Reached,
    /** Native movement left the hero beside the plan: a knockback, a hit's fixLocation or a push. Replan from there. */
    Displaced,
    /** Death, a level change or a jump no native walk or hit can make. */
    Fault,
}

/** How a single ordinary approach step ended, and which refusals a fresh plan can answer. */
internal static class NativeApproachStep
{
    /** More pushed tiles than this in one step is a position fault, however many chargers are near. */
    internal const int ChargerLimit = 2;

    /** Living Rhino-type monsters close enough to have just charged the hero, up to ChargerLimit. */
    internal static int ChargersNear(Snapshot snapshot, PlayerSnapshot hero)
        => Math.Min(ChargerLimit, snapshot.Monsters.Count(value => value.Alive && value.LevelId == hero.LevelId && value.NativeAi == "Rhino"
            && Distance(value.PositionX, value.PositionY, hero.PositionX, hero.PositionY) <= 3));

    /** Native MissToMonst pushes the hero one tile per landed charge, so each nearby charger allows one more tile. */
    internal static NativeApproachStepOutcome Classify(PlayerSnapshot before, PlayerSnapshot after, int stepX, int stepY,
        int chargers = 0)
    {
        if (after.Life <= 0 || after.LevelId != before.LevelId) return NativeApproachStepOutcome.Fault;
        if (after.PositionX == stepX && after.PositionY == stepY) return NativeApproachStepOutcome.Reached;
        return Distance(after.PositionX, after.PositionY, stepX, stepY) <= 1
            || Distance(after.PositionX, after.PositionY, before.PositionX, before.PositionY) <= 1 + chargers
            ? NativeApproachStepOutcome.Displaced : NativeApproachStepOutcome.Fault;
    }

    /**
     * A displaced step that settled on its start tile: an accepted move that never walked. It shares the
     * combat path's interruption count and ends in NativeObjectApproachPath.UnwalkedStepsExhausted (q-zc).
     */
    internal static bool EndedOnStartTile(PlayerSnapshot before, PlayerSnapshot after)
        => after.LevelId == before.LevelId && after.PositionX == before.PositionX && after.PositionY == before.PositionY;

    /**
     * The host refuses a step whose cell an actor took or that a hit turned into a wall (NotAllowed, InvalidTarget),
     * or that arrived late (TooLate). The living hero is still on the floor, so a fresh plan answers it.
     * Malformed or resource refusals are client faults and stay fatal.
     */
    internal static bool ReplannableRefusal(CommandResult receipt, PlayerSnapshot before, PlayerSnapshot after)
        => receipt.Status == CommandStatus.Rejected
            && receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate
            && after.Life > 0 && after.LevelId == before.LevelId;

    /** A refused click on an adjacent object is only excused when a hit reached the hero between the click and its tick. */
    internal static bool HitSinceClick(PlayerSnapshot clicked, PlayerSnapshot now)
        => now.PositionX != clicked.PositionX || now.PositionY != clicked.PositionY || now.Life < clicked.Life;

    internal static int Distance(int x, int y, int otherX, int otherY) => Math.Max(Math.Abs(x - otherX), Math.Abs(y - otherY));
}

/**
 * Bounds an approach by progress, not by input count. Progress is a shorter actor-free route to the target,
 * a shorter remaining walk on the planned way round, a new death on the floor or a newly opened door. The run ends after StalledLimit attempts in a row without
 * progress, or TotalLimit attempts in all, and Describe names what held it.
 */
internal sealed class NativeApproachBudget(int stalledLimit = NativeApproachBudget.StalledLimit,
    int totalLimit = NativeApproachBudget.TotalLimit)
{
    internal const int StalledLimit = 64;
    internal const int TotalLimit = 512;
    internal const int TrailLength = 8;
    internal const int DetourLimit = 4;
    private readonly HashSet<uint> dead = [];
    private readonly HashSet<uint> opened = [];
    private readonly Queue<string> trail = new();
    private uint? level;
    private int best = int.MaxValue;
    private int bestWalk = int.MaxValue;
    private int detours;
    /** A walk this much longer than the best one is another way round, with its own distance to count down. */
    internal const int DetourLength = 8;
    internal int Total { get; private set; }
    internal int Stalled { get; private set; }
    internal int Refusals { get; private set; }

    /** Call once per attempt with the actor-free route length (null when none); false means the budget is spent. */
    internal bool Next(Snapshot snapshot, int? routeLength)
    {
        Total++;
        var player = snapshot.Players.Single();
        var progress = false;
        if (level != player.LevelId) {
            level = player.LevelId;
            best = int.MaxValue;
            bestWalk = int.MaxValue;
            detours = 0;
            Stalled = 0;
            dead.Clear();
            opened.Clear();
            dead.UnionWith(Dead(snapshot, player.LevelId));
            opened.UnionWith(OpenDoors(snapshot, player.LevelId));
        } else {
            foreach (var entity in Dead(snapshot, player.LevelId)) progress |= dead.Add(entity);
            foreach (var entity in OpenDoors(snapshot, player.LevelId)) progress |= opened.Add(entity);
        }
        if (routeLength is { } length) {
            progress |= best != int.MaxValue && length < best;
            best = Math.Min(best, length);
        }
        Stalled = progress ? 0 : Stalled + 1;
        return Stalled <= stalledLimit && Total <= totalLimit;
    }

    /**
     * The walk planned for this attempt. A closed door or a pack can force a way round that first leads away from the
     * target, so the direct route alone would call it stalled. Only DetourLimit such restarts count (zc7 Catacombs L7).
     */
    internal void Walk(int? length)
    {
        if (length is not { } steps) return;
        if (steps < bestWalk) {
            if (bestWalk != int.MaxValue) Stalled = 0;
            bestWalk = steps;
        } else if (steps - bestWalk > DetourLength && detours < DetourLimit) {
            detours++;
            bestWalk = steps;
        }
    }

    internal void Note(ulong tick, string text)
    {
        trail.Enqueue($"{tick}:{text}");
        while (trail.Count > TrailLength) trail.Dequeue();
    }

    internal void Refused(ulong tick, string text)
    {
        Refusals++;
        Note(tick, text);
    }

    internal string Describe(Snapshot snapshot, ObjectSnapshot target)
    {
        var player = snapshot.Players.Single();
        var near = snapshot.Monsters.Where(value => value.Alive && value.LevelId == player.LevelId && !value.IsPlayerMinion
                && NativeApproachStep.Distance(value.PositionX, value.PositionY, player.PositionX, player.PositionY) <= 4)
            .OrderBy(value => value.EntityId)
            .Select(value => $"{value.EntityId}:hp{value.HitPoints}@({value.PositionX},{value.PositionY})");
        return $"The native approach to {target.EntityId}@({target.PositionX},{target.PositionY})/L{target.LevelId} made no progress: "
            + $"{Total} attempts, {Stalled} in a row without a shorter route, a kill or an opened door "
            + $"(limits {stalledLimit}/{totalLimit}); best route {(best == int.MaxValue ? "none" : best.ToString())}; "
            + $"best walk {(bestWalk == int.MaxValue ? "none" : bestWalk.ToString())} after {detours} detours; "
            + $"refusals {Refusals}; hero L{player.LevelId} ({player.PositionX},{player.PositionY}) life {player.Life}/{player.LifeMaximum}, "
            + $"tick {snapshot.Tick}; last [{string.Join("; ", trail)}]; near [{string.Join("; ", near)}].";
    }

    private static IEnumerable<uint> Dead(Snapshot snapshot, uint levelId)
        => snapshot.Corpses.Where(value => value.LevelId == levelId).Select(value => value.EntityId)
            .Concat(snapshot.Monsters.Where(value => value.LevelId == levelId && !value.Alive && !value.IsPlayerMinion)
                .Select(value => value.EntityId));

    private static IEnumerable<uint> OpenDoors(Snapshot snapshot, uint levelId)
        => snapshot.Objects.Where(value => value.LevelId == levelId && value.MissilePassable
                && (value.CathedralDoor is not null || Devilution.Protocol.NativeSetLevelPresentation.IsDoor(value.NativeObjectId)))
            .Select(value => value.EntityId);
}
