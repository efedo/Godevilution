using Devilution.Protocol.V1;
using Devilution.Client.Protocol;
using Devilution.Protocol;

namespace Devilution.Client.Acceptance;

/** Snapshot-only melee pursuit. A decision is one ordinary click or an immediately available attack. */
internal sealed class NativeMeleePursuit(uint tickRate = 20, uint? preferredTarget = null, int maximumChaseSteps = 12)
{
    private static readonly (int X, int Y)[] Steps = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, -1), (-1, 1)];
    private readonly Dictionary<uint, Chase> chases = [];
    private readonly Dictionary<uint, Observation> previous = [];
    private uint? following = preferredTarget;
    private uint? woundedGargoyle;
    private uint? level;
    private readonly HashSet<(int X, int Y)> explored = [];
    private (int X, int Y)? explorationGoal;
    private (int X, int Y)? explorationOrigin;
    private int stationaryExplorations;
    internal const int MaximumExplorationSteps = 64;
    internal int ExplorationSteps { get; private set; }
    internal bool LastSearchExhausted { get; private set; }
    internal int MaximumChaseSteps { get; } = maximumChaseSteps > 0 ? maximumChaseSteps : throw new ArgumentOutOfRangeException(nameof(maximumChaseSteps));
    private readonly ulong maximumChaseTicks = Math.Max(1U, tickRate) * 6UL;
    private sealed class Chase(ulong tick, int distance) { internal readonly ulong Started = tick; internal readonly int InitialDistance = distance; internal int Steps; }
    private readonly record struct Observation(ulong Tick, int X, int Y, int PlayerX, int PlayerY, int Dx, int Dy);
    private readonly record struct Reach(int Distance, (int X, int Y) First);
    internal sealed record Decision(MonsterSnapshot Target, bool Attack, (int X, int Y)? Step, (int X, int Y) Goal, bool Retreating, bool Cornered, int Distance)
    {
        internal (int X, int Y)? FirstStep { get; init; }
        internal (int X, int Y) ClickPoint(Func<(int X, int Y), bool> visible)
        {
            if (Step is { } goal && visible(goal)) return goal;
            // A native-visible target can still lie outside the actual world control, beside the HUD.
            if (FirstStep is { } first && visible(first)) return first;
            throw new InvalidOperationException("No native melee pursuit waypoint lies inside the world controls.");
        }
    }

    internal Decision? Choose(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<int, int, bool> open, Func<MonsterSnapshot, bool> attackable)
    {
        ObserveLevel(player.LevelId);
        LastSearchExhausted = false;
        var nativePath = NativeCavesCombatRecovery.SupportsLevel(player.LevelId);
        var monsters = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden && monster.LevelId == player.LevelId
            && (!nativePath || AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius))).ToArray();
        int Exposure((int X, int Y) point, uint target) => monsters.Count(other => other.EntityId != target
            && Distance(point.X, point.Y, other.PositionX, other.PositionY) <= 2);
        // Native GargoyleAi retreats below half life and heals out of range. Finish a
        // wounded Caves Gargoyle instead of spreading damage over its healthy pack.
        var focus = monsters.FirstOrDefault(monster => monster.EntityId == woundedGargoyle);
        if (focus is null && NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
            focus = monsters.Where(monster => monster.NativeAi == "Gargoyle" && monster.HitPointsQ6 > 0
                    && (long)monster.HitPointsQ6 * 2 < monster.MaxHitPointsQ6
                    && Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 4)
                .OrderBy(monster => monster.EntityId == following ? 0 : 1)
                .ThenBy(monster => monster.HitPointsQ6).ThenBy(monster => monster.EntityId).FirstOrDefault();
        }
        woundedGargoyle = focus?.EntityId;
        var adjacent = monsters.Where(attackable).OrderBy(monster => monster.HitPointsQ6).ThenBy(monster => monster.EntityId).FirstOrDefault();
        if (focus is not null && attackable(focus)) return Attack(focus);
        if (adjacent is not null && focus is null) return Attack(adjacent);
        var origin = (X: player.PositionX, Y: player.PositionY);
        var reached = Reachable(origin, geometry, open);
        var candidates = new List<Decision>();
        foreach (var monster in monsters) {
            // AiRanged retreats inside four tiles. Do not spend a melee search chasing
            // an open-ground Succubus, even while it pauses to shoot or is the preferred target.
            if (IsOpenGroundCaster(monster, player, geometry)) continue;
            var (dx, dy, retreating) = Observe(monster, player, snapshot.Tick);
            if (chases.TryGetValue(monster.EntityId, out var chase)
                && (chase.Steps >= MaximumChaseSteps + (retreating ? 0 : chase.InitialDistance)
                    || snapshot.Tick >= chase.Started && snapshot.Tick - chase.Started >= maximumChaseTicks
                        + (retreating ? 0UL : (ulong)chase.InitialDistance * Math.Max(1U, tickRate) / 2))) { LastSearchExhausted = true; continue; }
            var future = Future(monster);
            var goals = Steps.Select(offset => (X: future.X + offset.X, Y: future.Y + offset.Y))
                .Where(cell => reached.TryGetValue(cell, out var entry) && entry.Distance > 0).OrderBy(cell => reached[cell].Distance).ThenBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray();
            if (goals.Length == 0) continue;
            var nearest = goals[0];
            var cornered = (retreating || IsHellCaster(monster, player)) && !Steps.Any(offset => open(future.X + offset.X, future.Y + offset.Y)
                && Distance(player.PositionX, player.PositionY, future.X + offset.X, future.Y + offset.Y)
                    > Distance(player.PositionX, player.PositionY, future.X, future.Y)
                && (offset.X == 0 || offset.Y == 0 || open(future.X + offset.X, future.Y) && open(future.X, future.Y + offset.Y)));
            var goal = nearest;
            if (retreating && !cornered) {
                // Cut off the observed retreat, accepting a short flank instead of staying on the trailing edge.
                goal = goals.Where(cell => reached[cell].Distance <= reached[nearest].Distance + 3
                        && (cell.X - future.X) * dx + (cell.Y - future.Y) * dy > 0)
                    .OrderByDescending(cell => (cell.X - future.X) * dx + (cell.Y - future.Y) * dy)
                    .ThenBy(cell => reached[cell].Distance).ThenBy(cell => cell.Y).ThenBy(cell => cell.X).DefaultIfEmpty(nearest).First();
            }
            if (nativePath) {
                // Approach the edge of a visible pack rather than a cell surrounded by its other members.
                goal = goals.Where(cell => reached[cell].Distance <= reached[nearest].Distance + 2)
                    .OrderBy(cell => Exposure(cell, monster.EntityId)).ThenBy(cell => cell == goal ? 0 : 1)
                    .ThenBy(cell => reached[cell].Distance).ThenBy(cell => cell.Y).ThenBy(cell => cell.X).First();
            }
            // One-tile commands pay another network lead after every seven/eight-frame walk.
            // Native target-cell paths walk continuously; interrupt them as soon as an attack is available.
            candidates.Add(new(monster, false, nativePath ? goal : reached[goal].First, goal, retreating, cornered, reached[nearest].Distance) {
                FirstStep = reached[goal].First,
            });
        }
        int Tier(Decision choice) => IsHellCaster(choice.Target, player) ? 2 : choice.Retreating && !choice.Cornered ? 1 : 0;
        var focused = candidates.FirstOrDefault(choice => choice.Target.EntityId == woundedGargoyle);
        // An occupied escape path or exhausted chase must still allow a reachable attacker.
        if (focused is null && adjacent is not null) return Attack(adjacent);
        var best = candidates.OrderBy(Tier).ThenBy(choice => nativePath ? Exposure(choice.Goal, choice.Target.EntityId) : 0)
            .ThenBy(choice => choice.Distance).ThenBy(choice => choice.Target.EntityId).FirstOrDefault();
        if (best is null) return null;
        // Keep a short detour stable, but abandon it when a materially closer or less evasive target appears.
        var retained = candidates.FirstOrDefault(choice => choice.Target.EntityId == following && Tier(choice) == Tier(best)
            && choice.Distance <= best.Distance + 2
            && (!nativePath || Exposure(choice.Goal, choice.Target.EntityId) <= Exposure(best.Goal, best.Target.EntityId)));
        best = focused ?? retained ?? best;
        following = best.Target.EntityId;
        if (!chases.ContainsKey(following.Value)) chases.Add(following.Value, new(snapshot.Tick, best.Distance));
        return best;
    }

    /** No visible/reachable target is not a dead end: reveal a reachable frontier instead of targeting unseen monsters. */
    internal (int X, int Y)? Explore(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        ObserveLevel(player.LevelId);
        if (!NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return null;
        if (ExplorationSteps >= MaximumExplorationSteps)
            throw new NativeMeleeChaseBudgetException($"Native L{player.LevelId} exploration exceeded {MaximumExplorationSteps} steps without a reachable visible target.");
        var blocked = BlockedCells(snapshot, player, geometry);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        var radius = player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10;
        for (var y = Math.Max(0, player.PositionY - radius); y <= Math.Min(geometry.Height - 1, player.PositionY + radius); y++)
            for (var x = Math.Max(0, player.PositionX - radius); x <= Math.Min(geometry.Width - 1, player.PositionX + radius); x++)
                if (Open(x, y) && AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, x, y, player.LevelId,
                    geometry, player.PositionX, player.PositionY, radius)) explored.Add((x, y));
        var origin = (X: player.PositionX, Y: player.PositionY);
        var reached = Reachable(origin, geometry, Open);
        var casters = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && IsOpenGroundCaster(monster, player, geometry)
            && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius)).ToArray();
        long Exposure((int X, int Y) point) => casters.Sum(monster => Math.Max(0L, 8 - Distance(point.X, point.Y, monster.PositionX, monster.PositionY)));
        if (explorationGoal is not { } goal || explored.Contains(goal) || !reached.ContainsKey(goal) || casters.Length != 0) {
            // Stairs guide equal-distance frontiers; their trigger cells remain blocked so the required kill stays on this floor.
            var down = geometry.WarpTriggers.FirstOrDefault(trigger => trigger.Available && trigger.TargetLevelId > player.LevelId);
            explorationGoal = reached.Keys.Where(cell => cell != origin && !explored.Contains(cell))
                .OrderBy(cell => Exposure(reached[cell].First)).ThenBy(Exposure)
                .ThenBy(cell => reached[cell].Distance)
                .ThenBy(cell => down is null ? 0 : Distance(cell.X, cell.Y, down.TriggerX, down.TriggerY))
                .ThenBy(cell => cell.Y).ThenBy(cell => cell.X).Select(cell => ((int X, int Y)?)cell).FirstOrDefault();
        }
        if (explorationGoal is not { } target) return null;
        explorationOrigin = origin;
        // Reveal one step at a time rather than committing a long path through a newly visible pack.
        return reached[target].First;
    }

    internal void ExploredStep(PlayerSnapshot player)
    {
        ExplorationSteps++;
        stationaryExplorations = explorationOrigin == (player.PositionX, player.PositionY) ? stationaryExplorations + 1 : 0;
        if (stationaryExplorations >= 3)
            throw new NativeMeleeChaseBudgetException($"Native L{player.LevelId} exploration made no progress after 3 accepted steps at ({player.PositionX},{player.PositionY}).");
    }

    private void ObserveLevel(uint currentLevel)
    {
        if (level is not null && level != currentLevel) {
            chases.Clear(); previous.Clear(); following = null; woundedGargoyle = null;
            explored.Clear(); explorationGoal = null; explorationOrigin = null; ExplorationSteps = 0; stationaryExplorations = 0;
        }
        level = currentLevel;
    }

    private static Dictionary<(int X, int Y), Reach> Reachable((int X, int Y) origin, LevelGeometrySnapshot geometry, Func<int, int, bool> open)
    {
        var reached = new Dictionary<(int X, int Y), Reach> { [origin] = new(0, origin) };
        var queue = new Queue<(int X, int Y)>(); queue.Enqueue(origin);
        while (queue.TryDequeue(out var cell)) {
            var entry = reached[cell];
            foreach (var offset in Steps) {
                var next = (X: cell.X + offset.X, Y: cell.Y + offset.Y);
                if ((uint)next.X >= geometry.Width || (uint)next.Y >= geometry.Height || reached.ContainsKey(next)
                    || !open(next.X, next.Y) || offset.X != 0 && offset.Y != 0
                        && (!open(cell.X + offset.X, cell.Y) || !open(cell.X, cell.Y + offset.Y))) continue;
                reached.Add(next, new(entry.Distance + 1, cell == origin ? next : entry.First));
                queue.Enqueue(next);
            }
        }
        return reached;
    }

    /** Healthy no-potion melee can still fight. Walking after evasive ranged packs needs an escape reserve. */
    internal static bool ShouldWithdraw(PlayerSnapshot player, int supply, int visibleRanged, bool attackAvailable)
        => NativeCavesCombatRecovery.SupportsLevel(player.LevelId) && player.Life > 0 && player.LifeMaximum > 0
            && !attackAvailable && ((long)player.Life * 2 <= player.LifeMaximum
                || supply <= 2 && (long)player.Life * 4 <= (long)player.LifeMaximum * 3
                || supply == 0 && visibleRanged >= 3);

    private static Decision Attack(MonsterSnapshot monster)
        => new(monster, true, null, (monster.PositionX, monster.PositionY), false, false, 0);

    /** Same conservative click-walk occupancy as the acceptance approach, materialized once per snapshot search. */
    internal static HashSet<int> BlockedCells(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        var blocked = geometry.BlockedCells.Concat(geometry.StaticObjectBlockedCells).ToHashSet();
        bool Door(ObjectSnapshot value) => value.CathedralDoor is { DoorState: 1 or 2 }
                && AuthoritativeObjectSelector.HasAuthoritativeInteraction(value)
            || value.NativeObjectId is 42 or 43 or 74 or 75 && value.MissilePassable;
        var objects = snapshot.Objects.Where(value => value.LevelId == player.LevelId && !value.Destroyed).ToArray();
        foreach (var value in objects.Where(Door)) blocked.Remove(value.PositionY * geometry.Width + value.PositionX);
        foreach (var value in objects)
            if (!Door(value) || objects.Any(other => other.EntityId != value.EntityId && other.PositionX == value.PositionX && other.PositionY == value.PositionY))
                blocked.Add(value.PositionY * geometry.Width + value.PositionX);
        foreach (var item in snapshot.WorldItems.Where(value => value.LevelId == player.LevelId)) blocked.Add(item.PositionY * geometry.Width + item.PositionX);
        foreach (var value in snapshot.Monsters.Where(value => value.Alive && value.LevelId == player.LevelId)) {
            blocked.Add(value.PositionY * geometry.Width + value.PositionX);
            if (value.Moving) blocked.Add(value.FuturePositionY * geometry.Width + value.FuturePositionX);
        }
        foreach (var value in snapshot.Players.Where(value => value.EntityId != player.EntityId && value.Life > 0 && value.LevelId == player.LevelId)) {
            blocked.Add(value.PositionY * geometry.Width + value.PositionX);
            if (value.CurrentAction is { Kind: PlayerActionKind.Move } move) {
                var sign = move.EffectApplied ? -1 : 1;
                blocked.Add((value.PositionY + sign * move.DirectionY) * geometry.Width + value.PositionX + sign * move.DirectionX);
            }
        }
        foreach (var trigger in geometry.WarpTriggers) blocked.Add(trigger.TriggerY * geometry.Width + trigger.TriggerX);
        return blocked;
    }

    internal void Stepped(uint target) { if (chases.TryGetValue(target, out var chase)) chase.Steps++; }

    internal bool AcceptsAttackBoundary(uint entityId) => woundedGargoyle is null || woundedGargoyle == entityId;

    internal static (int X, int Y) Future(MonsterSnapshot monster)
        => monster.Moving ? (monster.FuturePositionX, monster.FuturePositionY) : (monster.PositionX, monster.PositionY);

    private static bool IsHellCaster(MonsterSnapshot monster, PlayerSnapshot player)
        => NativeHellTravelPolicy.Applies(player.LevelId) && monster.LevelId == player.LevelId
            && (monster.NativeAi is "Succubus" or "LazarusSuccubus" || monster.NativeMonsterType is >= 101 and <= 104);

    /** A temporary ring of other witches is not a terrain corner. Adjacent targets can always be struck. */
    internal static bool IsOpenGroundCaster(MonsterSnapshot monster, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        if (!IsHellCaster(monster, player) || Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 1)
            return false;
        var future = Future(monster);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height
            && !geometry.BlockedCells.Contains(y * geometry.Width + x) && !geometry.StaticObjectBlockedCells.Contains(y * geometry.Width + x);
        return Steps.Any(offset => Open(future.X + offset.X, future.Y + offset.Y)
            && Distance(player.PositionX, player.PositionY, future.X + offset.X, future.Y + offset.Y)
                >= Distance(player.PositionX, player.PositionY, future.X, future.Y)
            && (offset.X == 0 || offset.Y == 0 || Open(future.X + offset.X, future.Y) && Open(future.X, future.Y + offset.Y)));
    }

    internal static bool IsRanged(MonsterSnapshot monster)
        => monster.NativeAi is "SkeletonRanged" or "GoatRanged" or "Succubus" or "LazarusSuccubus" or "Magma" or "Acid" or "Mega"
            or "Counselor" or "Zhar" or "Lazarus";

    private (int Dx, int Dy, bool Retreating) Observe(MonsterSnapshot monster, PlayerSnapshot player, ulong tick)
    {
        var dx = monster.Moving ? Math.Sign(monster.FuturePositionX - monster.PositionX) : 0;
        var dy = monster.Moving ? Math.Sign(monster.FuturePositionY - monster.PositionY) : 0;
        var retreating = monster.Moving && Distance(player.PositionX, player.PositionY, monster.FuturePositionX, monster.FuturePositionY)
            > Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY);
        if (previous.TryGetValue(monster.EntityId, out var old)) {
            if (old.Tick == tick) return (old.Dx, old.Dy, (IsRanged(monster) || monster.EntityId == woundedGargoyle)
                && (retreating || old.Dx != 0 || old.Dy != 0));
            if (!monster.Moving && (monster.PositionX != old.X || monster.PositionY != old.Y)) {
                dx = Math.Sign(monster.PositionX - old.X); dy = Math.Sign(monster.PositionY - old.Y);
                retreating = Distance(old.PlayerX, old.PlayerY, monster.PositionX, monster.PositionY) > Distance(old.PlayerX, old.PlayerY, old.X, old.Y);
            }
        }
        if (!retreating) { dx = 0; dy = 0; }
        previous[monster.EntityId] = new(tick, monster.PositionX, monster.PositionY, player.PositionX, player.PositionY, dx, dy);
        return (dx, dy, (IsRanged(monster) || monster.EntityId == woundedGargoyle) && retreating);
    }

    private static long Distance(int x, int y, int targetX, int targetY) => Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY));
}

internal sealed class NativeMeleeChaseBudgetException(string message) : InvalidOperationException(message);
