using Devilution.Protocol;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Short real walk steps avoid remembered enemies; only the receiving player's visible actors update that memory. */
internal sealed class NativeRetreatRoute
{
    /**
     * Shallow return travel clears an actual obstruction before it walks to the exit. Lazarus's lair is numbered above
     * every floor, so leaving it reads as a return too, but its casters hold the corridors until they are fought.
     */
    internal static bool ClearBeforeTravel(uint level, uint destination, bool escaping)
        => !escaping && (destination >= level || NativeCavesCombatRecovery.SupportsLevel(level)
            || level == NativeSetLevelPresentation.BetrayerLevelId);

    internal static bool UseForTransit(uint origin, uint destination, bool escaping, bool wholePathRejected = false)
        => origin > 0 && (destination > origin && NativeHellTravelPolicy.Applies(origin)
            || destination < origin && (escaping || wholePathRejected && origin <= 8));

    // Native OperateBookLever opens the Warlord set piece, including the enclosed L13 down stairs.
    internal static ObjectSnapshot? ClosedHellArmoryTome(Snapshot snapshot, uint destination)
    {
        const uint warlord = 3012;
        if (snapshot.Players.Single().LevelId != 13 || destination != 14
            || !snapshot.Quests.Any(quest => quest.QuestId == warlord && !quest.Unavailable && !quest.Completed && quest.Variable1 == 0))
            return null;
        return snapshot.Objects.SingleOrDefault(item => item.LevelId == 13 && item.NativeObjectId == 88 && item.QuestId == warlord)
            ?? throw new InvalidOperationException("The closed L13 armory has no native Steel Tome.");
    }

    internal sealed record Plan(WarpTriggerSnapshot Exit, IReadOnlyList<(int X, int Y)> Path, long ThreatCost, long Cost,
        bool ReachesExit = true);

    /** A new tile on a reachable exit leg is progress even when a pack forces a longer path. */
    internal sealed class Progress(PlayerSnapshot initial)
    {
        private readonly HashSet<(int X, int Y)> traversed = [(initial.PositionX, initial.PositionY)];

        internal bool Advanced(PlayerSnapshot player, Plan? remaining)
            => remaining is not null && traversed.Add((player.PositionX, player.PositionY));
    }
    private readonly record struct Threat(int X, int Y, bool Ranged);
    private static readonly (int X, int Y)[] Steps = [(0, 1), (1, 0), (0, -1), (-1, 0)];
    private readonly Dictionary<uint, Threat> known = [];
    private uint? level;
    private int bestRemaining = int.MaxValue;
    /** Settled steps without progress before a stalled Hell stair search stops steering around threats. */
    internal const int CommitAfterStalledSteps = 8;

    /**
     * A stalled Hell stair search follows the shortest terrain route and ignores threat exposure until it leaves the level.
     * Avoiding a threat that moves between the routes, or one remembered out of sight, can otherwise turn the hero
     * back and forth over walked tiles; switching back after progress would only restart that. Escapes and shallow
     * returns keep steering around remembered packs.
     */
    internal bool Committed { get; private set; }

    /** Find the least exposed path to the requested trigger. A Town escape only considers upward routes. */
    internal Plan? Choose(Snapshot snapshot, uint? destination = null, uint minimumLevel = 1, bool approachBlockedStair = false,
        IReadOnlySet<(int X, int Y)>? failedFirstSteps = null)
    {
        var player = snapshot.Players.Single();
        var geometry = snapshot.LevelGeometry.Single(row => row.LevelId == player.LevelId);
        if (level != player.LevelId) { known.Clear(); level = player.LevelId; }
        foreach (var corpse in snapshot.Corpses) known.Remove(corpse.EntityId);
        foreach (var monster in snapshot.Monsters) {
            if (!monster.Alive) { known.Remove(monster.EntityId); continue; }
            if (monster.IsPlayerMinion || monster.SneakHidden || monster.LevelId != player.LevelId
                || !AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)) continue;
            var tile = NativeMeleePursuit.Future(monster);
            known[monster.EntityId] = new(tile.X, tile.Y, NativeMeleePursuit.IsRanged(monster));
        }
        var exits = geometry.WarpTriggers.Where(route => route.Available
            && (route.TargetLevelId == 0 || route.TargetLevelId >= minimumLevel)
            && (destination is { } target ? route.TargetLevelId == target : route.TargetLevelId < player.LevelId))
            .OrderBy(route => route.WarpId).ToArray();
        if (exits.Length == 0) return null;
        var size = checked(geometry.Width * geometry.Height);
        var danger = new long[size];
        foreach (var threat in Committed ? Enumerable.Empty<Threat>() : known.Values) {
            var radius = threat.Ranged ? 8 : 5;
            for (var y = Math.Max(0, threat.Y - radius); y <= Math.Min(geometry.Height - 1, threat.Y + radius); y++)
                for (var x = Math.Max(0, threat.X - radius); x <= Math.Min(geometry.Width - 1, threat.X + radius); x++) {
                    var distance = Math.Max(Math.Abs(x - threat.X), Math.Abs(y - threat.Y));
                    danger[y * geometry.Width + x] += distance <= 1 ? 128 : distance <= 3 ? 24 : distance <= 5 ? 8 : 4;
                }
        }
        var hazards = player.LevelId is > 0 and <= 8 && snapshot.Projectiles.Any(missile => NativeMeleePursuit.IsAcidHazard(missile, player.LevelId));
        return FindPlan(snapshot, player, geometry, exits, danger, hazards, approachBlockedStair, failedFirstSteps)
            ?? (hazards ? FindPlan(snapshot, player, geometry, exits, danger, false, approachBlockedStair, failedFirstSteps) : null);
    }

    private static Plan? FindPlan(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        WarpTriggerSnapshot[] exits, long[] danger, bool avoidAcid, bool approachBlockedStair,
        IReadOnlySet<(int X, int Y)>? failedFirstSteps)
    {
        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry, visibleActorsOnly: true, includeItems: false, avoidAcid: avoidAcid);
        // Other stair triggers stay blocked, even if they offer a shorter path.
        foreach (var exit in exits) {
            var cell = exit.TriggerY * geometry.Width + exit.TriggerX;
            if (!geometry.BlockedCells.Contains(cell) && !geometry.StaticObjectBlockedCells.Contains(cell)
                && (!avoidAcid || !snapshot.Projectiles.Any(missile => NativeMeleePursuit.IsAcidHazard(missile, player.LevelId)
                    && missile.PositionX == exit.TriggerX && missile.PositionY == exit.TriggerY
                    && AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, exit.TriggerX, exit.TriggerY, player.LevelId,
                        geometry, player.PositionX, player.PositionY, player.LightRadius)))
                && !snapshot.Monsters.Any(monster => monster.Alive && monster.LevelId == player.LevelId
                    && (monster.PositionX == exit.TriggerX && monster.PositionY == exit.TriggerY
                        || monster.Moving && monster.FuturePositionX == exit.TriggerX && monster.FuturePositionY == exit.TriggerY)
                    && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                        player.PositionX, player.PositionY, player.LightRadius))) blocked.Remove(cell);
        }
        var origin = player.PositionY * geometry.Width + player.PositionX;
        var size = danger.Length;
        var costs = new long[size]; Array.Fill(costs, long.MaxValue); costs[origin] = 0;
        var parents = new int[size]; Array.Fill(parents, -1);
        var queue = new PriorityQueue<int, (long Cost, int Order)>();
        var order = 0;
        queue.Enqueue(origin, (0, order++));
        while (queue.TryDequeue(out var cell, out var priority)) {
            if (priority.Cost != costs[cell]) continue;
            var x = cell % geometry.Width; var y = cell / geometry.Width;
            // Every nonselected exit is a terminal, so no path crosses another trigger first.
            if (cell != origin && exits.Any(exit => exit.TriggerX == x && exit.TriggerY == y)) continue;
            foreach (var step in Steps) {
                var nx = x + step.X; var ny = y + step.Y;
                if ((uint)nx >= geometry.Width || (uint)ny >= geometry.Height) continue;
                var next = ny * geometry.Width + nx;
                if (blocked.Contains(next) || cell == origin && failedFirstSteps?.Contains((nx, ny)) == true) continue;
                var cost = priority.Cost + 1 + danger[next];
                if (cost >= costs[next]) continue;
                costs[next] = cost; parents[next] = cell;
                queue.Enqueue(next, (cost, order++));
            }
        }
        var plans = new List<Plan>();
        foreach (var exit in exits) {
            var cell = exit.TriggerY * geometry.Width + exit.TriggerX;
            var reachesExit = costs[cell] != long.MaxValue;
            if (!reachesExit) {
                if (!approachBlockedStair) continue;
                var terrain = NativeMeleePursuit.BlockedCells(snapshot, player, geometry, includeItems: false,
                    avoidAcid: avoidAcid, walkableWarpId: exit.WarpId, ignoreActors: true);
                cell = ClosestReachableApproach(geometry, terrain, costs, cell, origin);
                if (cell < 0) continue;
            }
            var path = new List<(int X, int Y)>(); long exposure = 0;
            for (var cursor = cell; cursor != origin; cursor = parents[cursor]) {
                if (cursor < 0) throw new InvalidOperationException("Native retreat route lost its walk parent.");
                path.Add((cursor % geometry.Width, cursor / geometry.Width)); exposure += danger[cursor];
            }
            path.Reverse(); plans.Add(new(exit, path, exposure, costs[cell], reachesExit));
        }
        return plans.OrderBy(plan => !plan.ReachesExit)
            .ThenBy(plan => plan.Exit.TargetLevelId == 0 && plan.ThreatCost == 0 ? 0 : 1)
            .ThenBy(plan => plan.Cost).ThenBy(plan => plan.Exit.WarpId).FirstOrDefault();
    }

    /** Search back from the exact stair through terrain. Stop at the nearest reachable edge of an occupied corridor. */
    private static int ClosestReachableApproach(LevelGeometrySnapshot geometry, HashSet<int> blocked, long[] costs, int stair, int origin)
    {
        if (blocked.Contains(stair)) return -1;
        var visited = new HashSet<int> { stair };
        var queue = new Queue<int>();
        queue.Enqueue(stair);
        while (queue.Count != 0) {
            var candidate = -1;
            for (var layer = queue.Count; layer > 0; layer--) {
                var cell = queue.Dequeue();
                // The origin is already the closest reachable tile, but the terrain still connects.
                // Keep this distinct from a stair on the other side of a wall.
                if (cell == origin) return origin;
                if (costs[cell] != long.MaxValue && (candidate < 0 || costs[cell] < costs[candidate])) candidate = cell;
                foreach (var offset in Steps) {
                    var x = cell % geometry.Width + offset.X;
                    var y = cell / geometry.Width + offset.Y;
                    if ((uint)x >= geometry.Width || (uint)y >= geometry.Height) continue;
                    var next = y * geometry.Width + x;
                    if (!blocked.Contains(next) && visited.Add(next)) queue.Enqueue(next);
                }
            }
            if (candidate >= 0) return candidate;
        }
        return -1;
    }

    /** A straight, clear segment retains native walking cadence instead of paying command lead for every tile. */
    internal static (int X, int Y) Waypoint(Plan plan, PlayerSnapshot player)
    {
        var first = plan.Path[0];
        var direction = (X: first.X - player.PositionX, Y: first.Y - player.PositionY);
        var last = first;
        for (var index = 1; index < Math.Min(6, plan.Path.Count); index++) {
            var next = plan.Path[index];
            if (next.X - last.X != direction.X || next.Y - last.Y != direction.Y) break;
            last = next;
        }
        return last;
    }

    /** Interrupt new/closing threats; a known unavoidable corridor gets a single step, rather than cancelling forever. */
    internal static bool NeedsReplan(Snapshot snapshot, (int X, int Y) waypoint, Snapshot? before = null)
    {
        var player = snapshot.Players.Single();
        if (player.CurrentAction?.Kind != PlayerActionKind.Move && !player.NativeWalkPathPending) return false;
        return snapshot.Monsters.Any(monster => ThreatensSegment(snapshot, monster, waypoint)
            && (before is null || before.Monsters.FirstOrDefault(old => old.EntityId == monster.EntityId) is not { } old
                || !ThreatensSegment(before, old, waypoint)));
    }

    private static bool ThreatensSegment(Snapshot snapshot, MonsterSnapshot monster, (int X, int Y) waypoint)
    {
        var player = snapshot.Players.Single();
        var geometry = snapshot.LevelGeometry.Single(row => row.LevelId == player.LevelId);
        return monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden && monster.LevelId == player.LevelId
            && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius)
            && Math.Max(Math.Abs(monster.PositionX - waypoint.X), Math.Abs(monster.PositionY - waypoint.Y)) <= 3
            && Math.Max(Math.Abs(monster.PositionX - waypoint.X), Math.Abs(monster.PositionY - waypoint.Y))
                < Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY));
    }

    /** A route on the map is insufficient when its first step remains boxed or pursuers force a longer loop. */
    internal bool NeedsDefense(Snapshot snapshot, uint destination, bool exhausted = false)
        => NeedsDefense(snapshot, Choose(snapshot, destination), exhausted);

    internal bool NeedsDefense(Snapshot snapshot, Plan? plan, bool exhausted = false)
    {
        var player = snapshot.Players.Single();
        if (NativeCavesExitDefense.Target(snapshot, player, true) is null) return false;
        if (plan is null || exhausted || plan is { ReachesExit: false, Path.Count: 0 }) return true;
        var adjacent = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && monster.LevelId == player.LevelId
            && Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 1).ToArray();
        if (adjacent.Length < 3 || plan.Path.Count == 0) return false;
        // A freshly opened gap can take two steps to leave diagonal attackers, or end on the exit itself.
        var leavesMelee = plan.Path.Count <= 3 || plan.Path.Take(3).Any(step => adjacent.All(monster =>
            Math.Max(Math.Abs(monster.PositionX - step.X), Math.Abs(monster.PositionY - step.Y)) > 1));
        return !leavesMelee || plan.Path.Count > bestRemaining;
    }

    /** Heal and settle each step. An optional short return can defer a blocked corridor to the stair approach. */
    internal async Task<uint?> WalkAsync(Func<Snapshot> observe, Func<Task> settle,
        Func<(int X, int Y), Task> walk, Func<Task<bool>> clearBlocker, uint destination, bool allowStairApproach = false,
        bool approachBlockedStair = false, Func<ulong, Task>? waitForPassage = null)
    {
        var origin = observe().Players.Single().LevelId;
        var visited = new HashSet<(int X, int Y)>();
        var failedFirstSteps = new HashSet<(int X, int Y)>();
        (int X, int Y)? failedFrom = null;
        var shortest = int.MaxValue;
        var committedShortest = int.MaxValue;
        var stalled = 0;
        var stalledTick = 0UL;
        var trail = new Queue<string>();
        Committed = false;
        var dead = NativeCavesCombatBudget.Dead(observe(), origin).ToHashSet();
        for (var attempts = 0; attempts < 1024; attempts++) {
            await settle();
            var snapshot = observe(); var player = snapshot.Players.Single();
            if (player.Life <= 0)
                throw new InvalidOperationException($"Native retreat: the character died on L{player.LevelId} at tick {snapshot.Tick}.");
            if (player.LevelId != origin) {
                if (player.LevelId != destination)
                    throw new InvalidOperationException($"Native retreat reached unexpected L{player.LevelId}; expected L{destination}.");
                return player.LevelId;
            }
            // Cutting a blocker out of the way is progress, as it is for ordinary stair travel.
            var killed = false;
            foreach (var entity in NativeCavesCombatBudget.Dead(snapshot, origin)) killed |= dead.Add(entity);
            var position = (player.PositionX, player.PositionY);
            if (failedFrom != position) failedFirstSteps.Clear();
            var plan = Choose(snapshot, destination, approachBlockedStair: approachBlockedStair, failedFirstSteps: failedFirstSteps);
            // Visible actors can seal every route to the stair. Fight an adjacent blocker first; if that makes
            // no progress, close in on the occupied corridor through the terrain so its blockers become adjacent.
            // A caller that owns its own stair approach (allowStairApproach) still receives null.
            var approaching = approachBlockedStair;
            if (plan is null && !approachBlockedStair && !allowStairApproach) {
                if (NativeCavesExitDefense.Target(snapshot, player, true) is not null && await clearBlocker()) {
                    failedFirstSteps.Clear();
                    continue;
                }
                if (Choose(snapshot, destination, approachBlockedStair: true, failedFirstSteps: failedFirstSteps) is { } approach) {
                    plan = approach;
                    approaching = true;
                }
            }
            var reaches = plan is { ReachesExit: true };
            if (visited.Add(position) || killed || reaches && plan!.Path.Count < shortest
                || Committed && reaches && plan!.Path.Count < committedShortest) stalled = 0;
            else if (stalled++ == 0) stalledTick = snapshot.Tick;
            if (reaches) {
                shortest = Math.Min(shortest, plan!.Path.Count);
                if (Committed) committedShortest = Math.Min(committedShortest, plan.Path.Count);
            }
            if (stalled == 0) trail.Clear();
            else {
                trail.Enqueue($"{snapshot.Tick}@({player.PositionX},{player.PositionY}):{plan?.Path.Count}{(plan?.Path.Count > 0 ? $">{plan.Path[0]}" : "")}");
                if (trail.Count > 24) trail.Dequeue();
            }
            if (stalled >= 24)
                throw new InvalidOperationException($"Native retreat made no route progress over 24 settled steps on L{origin}; "
                    + $"at ({player.PositionX},{player.PositionY}), target=L{destination}, tick={snapshot.Tick}; stalled since tick {stalledTick}, "
                    + $"path={plan?.Path.Count}/{(shortest == int.MaxValue ? null : shortest)}, reaches={plan?.ReachesExit}, "
                    + $"committed={Committed}, refused steps={failedFirstSteps.Count}, near=[{string.Join(", ", snapshot.Monsters
                        .Where(monster => monster.Alive && !monster.IsPlayerMinion && monster.LevelId == origin
                            && Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 3)
                        .Take(8).Select(monster => $"{monster.EntityId}:{monster.NativeAi}:hp{monster.HitPoints}@({monster.PositionX},{monster.PositionY})"))}], "
                    + $"known threats={known.Count}; steps since the stall (tick@tile:path>first step): {string.Join(" ", trail)}.");
            if (approachBlockedStair && !Committed && stalled >= CommitAfterStalledSteps && reaches) {
                Committed = true;
                plan = Choose(snapshot, destination, approachBlockedStair: approachBlockedStair, failedFirstSteps: failedFirstSteps) ?? plan;
                committedShortest = plan.ReachesExit ? plan.Path.Count : int.MaxValue;
            }
            var blockedAtOrigin = plan is { ReachesExit: false, Path.Count: 0 };
            if (plan is null || blockedAtOrigin || NeedsDefense(snapshot, plan)) {
                if (await clearBlocker()) {
                    failedFirstSteps.Clear();
                    continue;
                }
                if (plan is not null && !blockedAtOrigin) {
                    // The fighter judges the whole route and can decline because only our refused first steps made it
                    // look blocked. Retry those steps; repeating both answers on one tick would spend the stall guard.
                    failedFirstSteps.Clear();
                    continue; // Re-observe after cancellation.
                }
                if (failedFirstSteps.Count != 0) {
                    // No alternate first step exists. Recheck transient occupancy within the existing stall bound.
                    failedFirstSteps.Clear();
                    continue;
                }
                if (blockedAtOrigin && waitForPassage is not null) {
                    await waitForPassage(snapshot.Tick);
                    continue;
                }
                if (allowStairApproach) return null;
                throw new InvalidOperationException($"Native transit has no reachable route on L{origin} to L{destination}; "
                    + $"at ({player.PositionX},{player.PositionY}), tick={snapshot.Tick}.");
            }
            if (plan.Path.Count == 0)
                throw new InvalidOperationException($"Native retreat trigger did not transition from L{origin} to L{destination}.");
            if (plan.ReachesExit) bestRemaining = Math.Min(bestRemaining, plan.Path.Count);
            var waypoint = Waypoint(plan, player);
            if (snapshot.Monsters.Any(monster => ThreatensSegment(snapshot, monster, waypoint))) waypoint = plan.Path[0];
            await walk(waypoint);
            var after = observe(); var current = after.Players.Single();
            // An accepted path can still be interrupted before taking its first step.
            if (current.LevelId == origin && (current.PositionX, current.PositionY) == position) {
                if (approaching) {
                    failedFrom = position;
                    failedFirstSteps.Add(plan.Path[0]);
                } else if (NativeCavesExitDefense.Target(after, current, true) is not null) {
                    await clearBlocker();
                }
            }
        }
        throw new InvalidOperationException($"Native retreat exceeded 1024 settled steps on L{origin} to L{destination}.");
    }
}

/** Portal detours preserve the exact floor and mandatory warp walk instead of spending every reserved potion in transit. */
internal sealed class NativeRetreatSupplies(NativeCavesCombatBudget budget, NativeCavesCombatRecovery recovery)
{
    private bool active;
    private bool unavailable;

    internal bool Due(Snapshot snapshot)
    {
        var player = snapshot.Players.Single();
        if (active || unavailable || player.Life <= 0 || !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return false;
        var supply = NativeHealingBeltRefill.Supply(player);
        budget.Exhausted(snapshot, supply);
        return (supply <= NativeJourneySafety.WarriorReserve(player.LevelId)
                || budget.Spent >= NativeCavesCombatBudget.PotionsWithoutProgress - 1)
            && (NativeTownPortalRetreat.Scrolls(player) > 0 || NativeTownPortalRetreat.OwnedPortal(snapshot, player.LevelId) is not null);
    }

    internal async Task<bool> CheckAsync(Func<Snapshot> observe, Func<Task<bool>> portalRestock)
    {
        var before = observe();
        if (!Due(before)) return false;
        var player = before.Players.Single();
        var level = player.LevelId;
        var supply = NativeHealingBeltRefill.Supply(player);
        active = true;
        try {
            if (!await recovery.TryPortalRestockAsync(level, portalRestock)) { unavailable = true; return false; }
            var after = observe().Players.Single();
            var replenished = NativeHealingBeltRefill.Supply(after);
            if (after.Life <= 0 || after.LevelId != level || replenished <= supply
                || replenished <= NativeJourneySafety.WarriorReserve(level))
                throw new InvalidOperationException($"Native L{level} retreat portal restock did not return to its floor with replenished healing supplies.");
            budget.Restocked(replenished); // Only an actual bounded Town round trip refunds the walking stock.
            return true;
        } finally { active = false; }
    }
}
