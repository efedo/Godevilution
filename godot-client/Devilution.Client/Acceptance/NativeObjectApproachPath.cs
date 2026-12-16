using Devilution.Protocol.V1;
using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

/** Ordinary cardinal input reaches objects, or any native pickup cell including a diagonal. */
internal static class NativeObjectApproachPath
{
    private static readonly (int X, int Y)[] Offsets = [(0, 1), (1, 0), (0, -1), (-1, 0)];

    /** Native players.cpp CheckNewPath, ACTION_PICKUPITEM/ACTION_PICKUPAITEM: both offsets <= 1. */
    internal static bool IsInRange(int x, int y, int targetX, int targetY, bool pickup)
        => pickup ? Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY)) <= 1
            : Math.Abs((long)x - targetX) + Math.Abs((long)y - targetY) == 1;

    internal static bool CanInteractFrom(PlayerSnapshot player, LevelGeometrySnapshot geometry,
        ObjectSnapshot target, int x, int y, bool pickup, bool requireVisiblePickup)
        => CanInteractFrom(player, geometry, target, x, y, pickup, requireVisiblePickup,
            !pickup && CardinalSidesSealed(geometry, target, TerrainBlocked(geometry)));

    private static HashSet<int> TerrainBlocked(LevelGeometrySnapshot geometry)
        => geometry.BlockedCells.Concat(geometry.StaticObjectBlockedCells).ToHashSet();

    /**
     * Native IsPlayerAdjacentToObject and the host accept any neighbouring tile. Cardinal sides stay preferred;
     * a diagonal one is used only when terrain seals every cardinal side.
     */
    internal static bool CardinalSidesSealed(LevelGeometrySnapshot geometry, ObjectSnapshot target, HashSet<int> terrain)
        => Offsets.All(offset => {
            var x = target.PositionX + offset.X;
            var y = target.PositionY + offset.Y;
            return (uint)x >= geometry.Width || (uint)y >= geometry.Height || terrain.Contains(y * geometry.Width + x);
        });

    private static bool CanInteractFrom(PlayerSnapshot player, LevelGeometrySnapshot geometry,
        ObjectSnapshot target, int x, int y, bool pickup, bool requireVisiblePickup, bool diagonal)
        => IsInRange(x, y, target.PositionX, target.PositionY, pickup || diagonal)
            && (pickup || x != target.PositionX || y != target.PositionY)
            && (!requireVisiblePickup || AuthoritativeNativeVisionVisibility.IsVisible(target.LevelId,
                target.PositionX, target.PositionY, player.LevelId, geometry, x, y, player.LightRadius));

    internal static List<(int X, int Y)>? Find(
        Snapshot snapshot,
        LevelGeometrySnapshot geometry,
        ObjectSnapshot chest, bool pickup = false, bool allowClosedDoors = false, bool ignoreActors = false, bool visibleActorsOnly = false,
        bool preferCover = false, bool requireVisiblePickup = false)
    {
        var player = snapshot.Players.Single();
        var blocked = TerrainBlocked(geometry);
        var diagonal = !pickup && CardinalSidesSealed(geometry, chest, blocked);
        foreach (var trigger in geometry.WarpTriggers)
            blocked.Add(trigger.TriggerY * geometry.Width + trigger.TriggerX);
        foreach (var door in snapshot.Objects.Where(value => value.LevelId == player.LevelId && IsSupportedClosedDoor(value))) {
            var cell = door.PositionY * geometry.Width + door.PositionX;
            if (allowClosedDoors) blocked.Remove(cell);
            else blocked.Add(cell);
        }
        foreach (var monster in snapshot.Monsters.Where(value => !ignoreActors && value.LevelId == player.LevelId && value.Alive
                && (!visibleActorsOnly || AuthoritativeMonsterPresentationVisibility.IsVisible(value, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)))) {
            blocked.Add(monster.PositionY * geometry.Width + monster.PositionX);
            if (monster.Moving)
                blocked.Add(monster.FuturePositionY * geometry.Width + monster.FuturePositionX);
        }
        var origin = player.PositionY * geometry.Width + player.PositionX;
        if ((uint)player.PositionX >= geometry.Width || (uint)player.PositionY >= geometry.Height)
            return null;
        var exposure = preferCover ? ExposedCells(snapshot, player, geometry) : null;
        var parents = new Dictionary<int, int> { [origin] = -1 };
        var distances = new Dictionary<int, int> { [origin] = 0 };
        var queue = new PriorityQueue<int, (int Cost, int Order)>();
        var order = 0;
        queue.Enqueue(origin, (0, order++));
        while (queue.TryDequeue(out var cell, out var priority)) {
            if (priority.Cost != distances[cell]) continue;
            var x = cell % geometry.Width;
            var y = cell / geometry.Width;
            if (CanInteractFrom(player, geometry, chest, x, y, pickup, requireVisiblePickup, diagonal)) {
                var path = new List<(int X, int Y)>();
                for (var cursor = cell; cursor != origin; cursor = parents[cursor])
                    path.Add((cursor % geometry.Width, cursor / geometry.Width));
                path.Reverse();
                return path;
            }
            foreach (var offset in Offsets) {
                var nextX = x + offset.X;
                var nextY = y + offset.Y;
                if ((uint)nextX >= geometry.Width || (uint)nextY >= geometry.Height)
                    continue;
                var next = nextY * geometry.Width + nextX;
                if (blocked.Contains(next)) continue;
                var cost = priority.Cost + 1 + (exposure?.GetValueOrDefault(next) ?? 0);
                if (distances.TryGetValue(next, out var currentCost) && currentCost <= cost) continue;
                parents[next] = cell;
                distances[next] = cost;
                queue.Enqueue(next, (cost, order++));
            }
        }
        return null;
    }

    /**
     * Plan around every actor, or, when one seals the only way, walk on past the actors the hero cannot see.
     * Snapshots carry the whole floor's monsters, so one idling in a distant one-tile corridor is not a wall;
     * it is cleared as a route blocker once it comes into view. A lit actor beyond the ten-tile blocker range
     * is approached the same way.
     */
    internal static List<(int X, int Y)>? FindPastUnseenActors(Snapshot snapshot, LevelGeometrySnapshot geometry,
        ObjectSnapshot target, bool pickup = false, bool preferCover = false, bool requireVisiblePickup = false)
        => Find(snapshot, geometry, target, pickup, preferCover: preferCover, requireVisiblePickup: requireVisiblePickup)
            ?? Find(snapshot, geometry, target, pickup, visibleActorsOnly: true, preferCover: preferCover,
                requireVisiblePickup: requireVisiblePickup)
            ?? (Find(snapshot, geometry, target, pickup, ignoreActors: true, preferCover: preferCover,
                requireVisiblePickup: requireVisiblePickup) is { } route && FirstActorIsBeyondBlockerRange(snapshot, route) ? route : null);

    private static bool FirstActorIsBeyondBlockerRange(Snapshot snapshot, List<(int X, int Y)> route)
    {
        var player = snapshot.Players.Single();
        return route.FirstOrDefault(cell => IsActorOccupied(snapshot, player.LevelId, cell.X, cell.Y)) is var cell && cell != default
            && Math.Max(Math.Abs((long)cell.X - player.PositionX), Math.Abs((long)cell.Y - player.PositionY)) > 10;
    }

    /** Keep a longer sheltered approach available while the direct route crosses a visible pack. */
    private static Dictionary<int, int> ExposedCells(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        var costs = new Dictionary<int, int>();
        foreach (var monster in snapshot.Monsters) {
            if (!monster.Alive || monster.IsPlayerMinion || monster.SneakHidden || monster.LevelId != player.LevelId
                || !AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)) continue;
            var tile = monster.Moving
                ? (X: monster.FuturePositionX, Y: monster.FuturePositionY)
                : (X: monster.PositionX, Y: monster.PositionY);
            for (var y = Math.Max(0, tile.Y - 2); y <= Math.Min(geometry.Height - 1, tile.Y + 2); y++)
                for (var x = Math.Max(0, tile.X - 2); x <= Math.Min(geometry.Width - 1, tile.X + 2); x++) {
                    var cell = y * geometry.Width + x;
                    costs[cell] = costs.GetValueOrDefault(cell) + 8;
                }
        }
        return costs;
    }

    /** Reveal a distant stair approach with short ordinary walks, without consulting unseen monster rows. */
    internal static (int X, int Y)? RouteWaypoint(Snapshot snapshot, LevelGeometrySnapshot geometry,
        int targetX, int targetY, Func<int, int, bool>? visible = null)
    {
        var player = snapshot.Players.Single();
        var path = Find(snapshot, geometry, new ObjectSnapshot { LevelId = player.LevelId, PositionX = targetX, PositionY = targetY },
            visibleActorsOnly: true);
        if (path is null && FirstRouteBlocker(snapshot, geometry, targetX, targetY) is { } blocker)
            path = Find(snapshot, geometry, new ObjectSnapshot { LevelId = player.LevelId,
                PositionX = blocker.PositionX, PositionY = blocker.PositionY }, pickup: true, visibleActorsOnly: true);
        if (path is null) return null;
        (int X, int Y)? waypoint = null;
        foreach (var cell in path.Take(6)) {
            if (visible?.Invoke(cell.X, cell.Y) == false
                || !AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, cell.X, cell.Y, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)) break;
            waypoint = cell;
        }
        return waypoint;
    }

    /** After a rejected stair walk, clear the first visible actor sealing its route, beyond the local four-tile fight radius. */
    internal static MonsterSnapshot? FirstRouteBlocker(Snapshot snapshot, LevelGeometrySnapshot geometry, int targetX, int targetY)
    {
        var player = snapshot.Players.Single();
        var target = new ObjectSnapshot { LevelId = player.LevelId, PositionX = targetX, PositionY = targetY };
        if (Find(snapshot, geometry, target) is not null) return null;
        var path = Find(snapshot, geometry, target, ignoreActors: true);
        // Terrain or an unopened door may prevent even an actor-free route.
        return path is null ? null : FirstRouteBlocker(snapshot, geometry, path);
    }

    internal static MonsterSnapshot? FirstRouteBlocker(Snapshot snapshot, LevelGeometrySnapshot geometry,
        IReadOnlyList<(int X, int Y)> path)
    {
        var player = snapshot.Players.Single();
        foreach (var cell in path) {
            var blocker = snapshot.Monsters.Where(value => value.Alive && value.LevelId == player.LevelId
                    && (value.PositionX == cell.X && value.PositionY == cell.Y
                        || value.Moving && value.FuturePositionX == cell.X && value.FuturePositionY == cell.Y))
                .OrderBy(value => value.EntityId).FirstOrDefault();
            if (blocker is null) continue;
            // Never use the off-screen rows in a level snapshot to pursue an unseen blocker,
            // or chase through the first blocker to another monster farther down the route.
            return !blocker.IsPlayerMinion && !blocker.SneakHidden
                && Math.Max(Math.Abs((long)player.PositionX - blocker.PositionX), Math.Abs((long)player.PositionY - blocker.PositionY)) <= 10
                && AuthoritativeMonsterPresentationVisibility.IsVisible(blocker, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius) ? blocker : null;
        }
        return null;
    }

    /** Selection and availability use the same route; required runs clear actors and open only route doors. */
    internal static List<(int X, int Y)>? FindForShrine(Snapshot snapshot, LevelGeometrySnapshot geometry,
        ObjectSnapshot shrine, bool required)
        => Find(snapshot, geometry, shrine, allowClosedDoors: required, ignoreActors: required);

    internal static ObjectSnapshot? FirstClosedDoorOnRoute(Snapshot snapshot, uint levelId, IReadOnlyList<(int X, int Y)> path)
        => path.Select(cell => snapshot.Objects.FirstOrDefault(value => value.LevelId == levelId
                && IsSupportedClosedDoor(value)
                && value.PositionX == cell.X && value.PositionY == cell.Y)).FirstOrDefault(value => value is not null);

    /**
     * Native Object::isDoor: Cathedral (1/2), Catacombs (42/43) and Caves (74/75) doors; open ones pass missiles.
     * Set-level L1 doors, such as the lair's, carry no Cathedral door state but are the same native doors.
     */
    private static bool IsSupportedClosedDoor(ObjectSnapshot value)
        => !value.MissilePassable && (value.CathedralDoor is not null || value.NativeObjectId is 1 or 2 or 42 or 43 or 74 or 75);

    internal static ObjectSnapshot? CathedralStairDoor(Snapshot snapshot, LevelGeometrySnapshot geometry, WarpTriggerSnapshot stair)
        => CathedralApproachDoor(snapshot, geometry,
            new ObjectSnapshot { LevelId = geometry.LevelId, PositionX = stair.TriggerX, PositionY = stair.TriggerY });

    /** Open a Cathedral (L1-L4) door only when the objective is cut off by closed doors in the terrain. */
    internal static ObjectSnapshot? CathedralApproachDoor(Snapshot snapshot, LevelGeometrySnapshot geometry,
        ObjectSnapshot target, bool pickup = false)
        => geometry.LevelId is 0 or > 4 ? null : ApproachDoor(snapshot, geometry, target, pickup);

    /**
     * The first closed door on the actor-free route, only when closed doors alone cut the objective off.
     * A monster in the way or an interrupted step is not a reason to open an unrelated nearby door.
     */
    internal static ObjectSnapshot? ApproachDoor(Snapshot snapshot, LevelGeometrySnapshot geometry,
        ObjectSnapshot target, bool pickup = false)
    {
        if (geometry.LevelId == 0 || Find(snapshot, geometry, target, pickup, ignoreActors: true) is not null)
            return null;
        var path = Find(snapshot, geometry, target, pickup, allowClosedDoors: true, ignoreActors: true);
        return path is null ? null : FirstClosedDoorOnRoute(snapshot, geometry.LevelId, path);
    }

    /**
     * The stair farthest from a point that ordinary walking can reach, opening doors on the way. The Tavern Sign
     * piece walls in the L4 down stair until Snotspill takes the sign, so the farthest stair alone can be unreachable.
     */
    internal static WarpTriggerSnapshot? FarthestReachableStair(Snapshot snapshot, LevelGeometrySnapshot geometry, int x, int y)
        => geometry.WarpTriggers.Where(warp => warp.Available)
            .OrderByDescending(warp => Math.Max(Math.Abs((long)warp.TriggerX - x), Math.Abs((long)warp.TriggerY - y)))
            .FirstOrDefault(warp => Find(snapshot, geometry, new ObjectSnapshot {
                LevelId = geometry.LevelId, PositionX = warp.TriggerX, PositionY = warp.TriggerY,
            }, pickup: true, allowClosedDoors: true, ignoreActors: true) is not null);

    /** End a pickup-range walk early by naming the hero's own tile as its destination. */
    internal static ObjectSnapshot UntilReached(Snapshot snapshot, ObjectSnapshot spot, bool reached)
    {
        if (!reached) return spot;
        var player = snapshot.Players.Single();
        return new() { LevelId = player.LevelId, PositionX = player.PositionX, PositionY = player.PositionY };
    }

    /** A quest walk step ends when its single-tile walk stops, including hit recovery after a strike. */
    internal static bool QuestStepEnded(PlayerSnapshot player)
        => player.CurrentAction?.Kind != PlayerActionKind.Move && !player.NativeWalkPathPending;

    /** Approach a unique monster again only when the last combat attempt could not swing at it. */
    internal static bool NeedsUniqueApproach(PlayerSnapshot player, MonsterSnapshot? unique, int attacks)
        => attacks == 0 && unique is { Alive: true } && unique.LevelId == player.LevelId
            && Math.Max(Math.Abs((long)unique.PositionX - player.PositionX), Math.Abs((long)unique.PositionY - player.PositionY)) > 1;

    /** Native players.cpp Player::positionIsAvailable refuses occupied and negative future-cell monster refs. */
    internal static bool IsActorOccupied(Snapshot snapshot, uint levelId, int x, int y)
        => snapshot.Monsters.Any(value => value.Alive && value.LevelId == levelId
            && (value.PositionX == x && value.PositionY == y
                || value.Moving && value.FuturePositionX == x && value.FuturePositionY == y));

    /** Native actors can enter and leave a clear step between planning, command application and publication. */
    internal static bool RetryRejectedStep(Snapshot before, Snapshot after, CommandResult receipt, int x, int y)
    {
        var old = before.Players.Single(); var player = after.Players.Single();
        if (receipt.Status != CommandStatus.Rejected || player.Life <= 0 || player.LevelId != old.LevelId
            || receipt.AppliedTick < before.Tick || receipt.AppliedTick > after.Tick
            || Math.Abs((long)x - old.PositionX) + Math.Abs((long)y - old.PositionY) != 1) return false;
        if (player.PositionX != old.PositionX || player.PositionY != old.PositionY)
            // The key names a direction, not a cell: a hit that knocked the hero one tile before the step applied
            // aims it from the new tile, where the host refuses a wall or an actor. Replan from there.
            return receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget
                && Math.Max(Math.Abs((long)player.PositionX - old.PositionX), Math.Abs((long)player.PositionY - old.PositionY)) == 1
                && (player.Life < old.Life || old.ManaShieldActive && player.Mana < old.Mana
                    || after.Monsters.Any(monster => monster.Alive && monster.LevelId == player.LevelId
                        && (monster.HasKnockback || monster.NativeAi == "Rhino")
                        && Math.Max(Math.Abs((long)monster.PositionX - old.PositionX), Math.Abs((long)monster.PositionY - old.PositionY)) <= 1));
        if (receipt.RejectReason == CommandRejectReason.NotAllowed) return true;
        if (receipt.RejectReason != CommandRejectReason.InvalidTarget) return false;
        if (IsActorOccupied(after, old.LevelId, x, y)) return true;
        bool StaticClear(Snapshot scene) => scene.LevelGeometry.FirstOrDefault(value => value.LevelId == old.LevelId) is { } geometry
            && (uint)x < geometry.Width && (uint)y < geometry.Height
            && !geometry.BlockedCells.Contains(y * geometry.Width + x) && !geometry.StaticObjectBlockedCells.Contains(y * geometry.Width + x);
        return StaticClear(before) && StaticClear(after); // The caller still bounds retries and requires an accepted move.
    }

    /** An accepted step left the living hero on its start tile without a visible life loss. */
    internal static bool NeverLeftStartTile(Snapshot before, Snapshot after)
    {
        var oldPlayer = before.Players.Single();
        var player = after.Players.Single();
        return player.Life > 0 && player.LevelId == oldPlayer.LevelId && player.Life >= oldPlayer.Life
            && player.PositionX == oldPlayer.PositionX && player.PositionY == oldPlayer.PositionY;
    }

    /**
     * Retries exhausted on accepted steps that never left their start tile. This stays fatal, not
     * NativeObjectApproachUnavailableException, so a host that accepts moves it never walks cannot pass
     * as an unreachable object that a caller skips.
     */
    internal static InvalidOperationException UnwalkedStepsExhausted(uint target, int targetX, int targetY,
        int fromX, int fromY, int stepX, int stepY, ulong tick, int retries)
        => new($"Native target {target}@({targetX},{targetY}) approach: an accepted step never left its start tile "
            + $"({fromX},{fromY}) toward ({stepX},{stepY}) after {retries} retries, tick {tick}.");

    /** Native MissToMonst/MonsterAttackPlayer can cancel a walk or knock its completed position one tile away. */
    internal static bool WasCombatInterruptedMove(Snapshot before, Snapshot after, int requestedX, int requestedY)
    {
        var oldPlayer = before.Players.Single();
        var player = after.Players.Single();
        if (player.Life <= 0 || player.LevelId != oldPlayer.LevelId
            || player.PositionX == requestedX && player.PositionY == requestedY
            || Math.Max(Math.Abs((long)player.PositionX - requestedX), Math.Abs((long)player.PositionY - requestedY)) > 1)
            return false;
        if (player.Life < oldPlayer.Life || oldPlayer.ManaShieldActive && player.Mana < oldPlayer.Mana)
            return true;
        // Player::startHit's fixLocation returns a walking hero to its start tile. A potion drunk while the
        // step's wait heals can hide that hit's life loss, so an accepted step that never left is retried too.
        if (NeverLeftStartTile(before, after))
            return true;
        // A blocked Rhino hit can still displace the player. Require the exact
        // one-tile direction away from a native knockback source beside the requested cell.
        return after.Monsters.Any(monster => monster.Alive && monster.LevelId == player.LevelId
            && (monster.HasKnockback || monster.NativeAi == "Rhino")
            && Math.Max(Math.Abs((long)monster.PositionX - requestedX), Math.Abs((long)monster.PositionY - requestedY)) == 1
            && player.PositionX == requestedX + Math.Sign(requestedX - monster.PositionX)
            && player.PositionY == requestedY + Math.Sign(requestedY - monster.PositionY));
    }
}

/** Availability failures can try another candidate; command, planner and evidence faults propagate. */
internal sealed class NativeObjectApproachUnavailableException(string message) : InvalidOperationException(message);
