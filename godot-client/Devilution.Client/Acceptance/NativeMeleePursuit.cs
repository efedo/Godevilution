using Devilution.Protocol.V1;
using Devilution.Client.Protocol;
using Devilution.Protocol;

namespace Devilution.Client.Acceptance;

/** Snapshot-only melee pursuit. A decision is one ordinary click or an immediately available attack. */
internal sealed class NativeMeleePursuit(uint tickRate = 20, uint? preferredTarget = null, int maximumChaseSteps = 12, bool exploreShallow = false)
{
    private static readonly (int X, int Y)[] Steps = [(0, 1), (1, 0), (0, -1), (-1, 0), (1, 1), (1, -1), (-1, -1), (-1, 1)];
    private readonly Dictionary<uint, Chase> chases = [];
    private readonly Dictionary<uint, Observation> previous = [];
    private uint? following = preferredTarget;
    private uint? woundedGargoyle;
    private uint? level;
    private readonly HashSet<(int X, int Y)> explored = [];
    private readonly HashSet<(int X, int Y)> surveyed = [];
    private (int X, int Y)? explorationGoal;
    private (int X, int Y)? explorationOrigin;
    private int stationaryExplorations;
    private readonly HashSet<(int X, int Y)> searchedGoals = [];
    private readonly HashSet<((int X, int Y) Goal, (int X, int Y) Position)> advancedGoalPositions = [];
    private Dictionary<(int X, int Y), Reach> explorationRoute = [];
    private int accountedReveals;
    private int unproductiveExplorations;
    private bool searchedDownStairs;
    private (int X, int Y)? lastMapPosition;
    private (int X, int Y)? lastAcidOrigin;
    private (int Width, int Height, int Radius, bool Full, bool NoFog)? mapSightKey;
    private int[] mapSightBlockers = [];
    internal const int MaximumExplorationSteps = 512;
    internal const int MaximumUnproductiveExplorations = 12;
    internal const int ExplorationWaypointLength = 6;
    internal int RevealedTiles => surveyed.Count;
    internal (int X, int Y)? ExplorationGoal => explorationGoal;
    internal string ExplorationProgress => $"commands={ExplorationSteps}/{MaximumExplorationSteps}, revealed={RevealedTiles}, "
        + $"goal={explorationGoal}, idle={unproductiveExplorations}/{MaximumUnproductiveExplorations}";
    internal int ExplorationSteps { get; private set; }
    internal bool LastSearchExhausted { get; private set; }
    internal int MaximumChaseSteps { get; } = maximumChaseSteps > 0 ? maximumChaseSteps : throw new ArgumentOutOfRangeException(nameof(maximumChaseSteps));
    private readonly ulong maximumChaseTicks = Math.Max(1U, tickRate) * 6UL;
    private sealed class Chase(ulong tick, int distance) { internal ulong Started = tick; internal readonly int InitialDistance = distance; internal int Steps; }
    private readonly record struct Observation(ulong Tick, int X, int Y, int PlayerX, int PlayerY, int Dx, int Dy);
    internal readonly record struct Reach(int Distance, (int X, int Y) First);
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

    /** A missed click or InvalidTarget only excludes the position that was actually refused. */
    internal sealed class AttackRefusals
    {
        private readonly Dictionary<uint, AttackPose> last = [];
        private readonly record struct AttackPose(ClientPosition Attacker, int X, int Y, (int X, int Y) Future);

        internal bool CanRetry(PlayerSnapshot attacker, MonsterSnapshot target)
            => !last.TryGetValue(target.EntityId, out var pose) || pose != At(attacker, target);

        internal void Record(PlayerSnapshot attacker, MonsterSnapshot target) => last[target.EntityId] = At(attacker, target);

        private static AttackPose At(PlayerSnapshot attacker, MonsterSnapshot target)
            => new(AuthoritativePlayerPositionProjection.Resolve(attacker), target.PositionX, target.PositionY, Future(target));
    }

    internal Decision? Choose(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<int, int, bool> open, Func<MonsterSnapshot, bool> attackable, bool avoidPacks = false)
    {
        ObserveLevel(player.LevelId);
        LastSearchExhausted = false;
        var nativePath = NativeCavesCombatRecovery.SupportsLevel(player.LevelId);
        var preferPackEdge = nativePath || avoidPacks;
        if (CanExplore(player.LevelId)) ObserveMap(snapshot, player, geometry);
        var monsters = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden && monster.LevelId == player.LevelId
            && (!preferPackEdge || AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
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
            var future = Future(monster);
            var goals = Steps.Select(offset => (X: future.X + offset.X, Y: future.Y + offset.Y))
                .Where(cell => reached.TryGetValue(cell, out var entry) && entry.Distance > 0).OrderBy(cell => reached[cell].Distance).ThenBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray();
            if (goals.Length == 0) continue;
            if (chases.TryGetValue(monster.EntityId, out var chase)
                && (chase.Steps >= MaximumChaseSteps + (retreating ? 0 : chase.InitialDistance)
                    || snapshot.Tick >= chase.Started && snapshot.Tick - chase.Started >= maximumChaseTicks
                        + (retreating ? 0UL : (ulong)chase.InitialDistance * Math.Max(1U, tickRate) / 2))) { LastSearchExhausted = true; continue; }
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
            if (preferPackEdge) {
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
        var best = candidates.OrderBy(Tier).ThenBy(choice => preferPackEdge ? Exposure(choice.Goal, choice.Target.EntityId) : 0)
            .ThenBy(choice => choice.Distance).ThenBy(choice => choice.Target.EntityId).FirstOrDefault();
        if (best is null) return null;
        // Keep a short detour stable, but abandon it when a materially closer or less evasive target appears.
        var retained = candidates.FirstOrDefault(choice => choice.Target.EntityId == following && Tier(choice) == Tier(best)
            && choice.Distance <= best.Distance + 2
            && (!preferPackEdge || Exposure(choice.Goal, choice.Target.EntityId) <= Exposure(best.Goal, best.Target.EntityId)));
        best = focused ?? retained ?? best;
        following = best.Target.EntityId;
        if (!chases.ContainsKey(following.Value)) chases.Add(following.Value, new(snapshot.Tick, best.Distance));
        return best;
    }

    internal bool CanExplore(uint levelId, uint? requiredTarget = null) => NativeCavesCombatRecovery.SupportsLevel(levelId)
        || NativeSetLevelPresentation.IsSetLevel(levelId) || exploreShallow && requiredTarget is null && levelId is > 0 and <= 8;

    /** Remember only native-visible terrain (or a legitimately revealed automap), never hidden actor positions. */
    internal void ObserveMap(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        ObserveLevel(player.LevelId);
        if (!CanExplore(player.LevelId)) return;
        var position = (X: player.PositionX, Y: player.PositionY);
        var moved = lastMapPosition != position;
        if (lastMapPosition is { } oldPosition && Distance(position.X, position.Y, oldPosition.X, oldPosition.Y) > ExplorationWaypointLength) {
            // A separate chase, knockback or Town-warp return moved the hero outside the
            // exploration walk. Rebase its goal, retaining discovered terrain and the hard budget.
            explorationGoal = null; explorationRoute.Clear();
            unproductiveExplorations = 0; stationaryExplorations = 0;
        }
        lastMapPosition = position;
        var noFog = geometry.NativeVisionBlockedCells.Count == 0 && geometry.NativeTransparency.Count == 0;
        var full = player.FullyExploredLevelIds.Contains(player.LevelId) || noFog;
        var radius = player.LightRadius is >= 2 and <= 15 ? player.LightRadius : 10;
        var sightKey = (geometry.Width, geometry.Height, radius, full, noFog);
        var blockers = geometry.NativeVisionBlockedCells.Count != 0 ? geometry.NativeVisionBlockedCells : geometry.BlockedCells;
        var unchanged = !moved && mapSightKey == sightKey && blockers.Count == mapSightBlockers.Length;
        for (var index = 0; unchanged && index < blockers.Count; index++) unchanged = blockers[index] == mapSightBlockers[index];
        if (unchanged) return;
        mapSightKey = sightKey; mapSightBlockers = blockers.ToArray();
        if (full && explored.Count != (long)geometry.Width * geometry.Height)
            for (var y = 0; y < geometry.Height; y++)
                for (var x = 0; x < geometry.Width; x++) explored.Add((x, y));
        if (noFog) { surveyed.UnionWith(explored); return; }
        // An automap reveals terrain, not the actors in rooms the player has not inspected.
        for (var y = Math.Max(0, player.PositionY - radius); y < Math.Min(geometry.Height, player.PositionY + radius + 1); y++)
            for (var x = Math.Max(0, player.PositionX - radius); x < Math.Min(geometry.Width, player.PositionX + radius + 1); x++)
                if (AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, x, y, player.LevelId,
                    geometry, player.PositionX, player.PositionY, radius)) { explored.Add((x, y)); surveyed.Add((x, y)); }
    }

    /** Search failure is terminal only after the bounded map search has no useful frontier left. */
    internal (int X, int Y)? ExploreAfterSearch(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<(int X, int Y), bool>? visible = null, uint? requiredTarget = null)
    {
        // A named target behind a closed door must not restart the floor-wide survey during door recovery.
        if (!CanExplore(player.LevelId, requiredTarget)) return null;
        var exploration = Explore(snapshot, player, geometry, visible);
        if (exploration is null && LastSearchExhausted)
            throw new NativeMeleeChaseBudgetException("All reachable native melee targets exhausted their bounded chases and no other frontier remains.");
        return exploration;
    }

    /** A newly admitted walk at its origin has not completed its exploratory waypoint. */
    internal static bool WalkBoundary(PlayerSnapshot player, int pending, bool attackAvailable, bool withdraw,
        (int X, int Y)? explorationOrigin)
        => AuthoritativePlayerSettlement.IsSettled(player, pending) || withdraw
            || attackAvailable && (explorationOrigin is null || explorationOrigin.Value != (player.PositionX, player.PositionY));

    /** Stop a server-owned walk and replan from its settled position before targeting an adjacent monster. */
    internal static async Task<bool> PrepareAttackAsync(PlayerSnapshot player, int pending, Func<Task> stopWalk, Func<Task> settle)
    {
        if (AuthoritativePlayerSettlement.IsSettled(player, pending)) return true;
        if (NativePackWithdrawal.NeedsServerStop(player)) await stopWalk();
        await settle();
        return false; // Target identity, position and visibility must be selected again after settlement.
    }

    /** Persist a real route toward the known down stairs or a useful frontier; a newly seen goal is not a reason to turn back. */
    internal (int X, int Y)? Explore(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<(int X, int Y), bool>? visible = null)
    {
        ObserveMap(snapshot, player, geometry);
        if (!CanExplore(player.LevelId)) return null;
        if (ExplorationSteps >= MaximumExplorationSteps)
            throw ExplorationFailure(player, "hard command limit reached");

        var shallow = !NativeCavesCombatRecovery.SupportsLevel(player.LevelId);
        var hazards = shallow && snapshot.Projectiles.Any(missile => IsAcidHazard(missile, player.LevelId));
        return ExploreReachable(snapshot, player, geometry, visible, avoidAcid: hazards)
            ?? (hazards ? ExploreReachable(snapshot, player, geometry, visible, avoidAcid: false) : null);
    }

    private (int X, int Y)? ExploreReachable(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<(int X, int Y), bool>? visible, bool avoidAcid)
    {
        var blocked = BlockedCells(snapshot, player, geometry, visibleActorsOnly: true, includeItems: false, avoidAcid: avoidAcid);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height
            && explored.Contains((x, y)) && !blocked.Contains(y * geometry.Width + x);
        bool Clickable((int X, int Y) point) => visible?.Invoke(point) != false
            && AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, point.X, point.Y, player.LevelId,
                geometry, player.PositionX, player.PositionY, player.LightRadius);
        var origin = (X: player.PositionX, Y: player.PositionY);
        var reached = Reachable(origin, geometry, Open, Clickable);
        var down = geometry.WarpTriggers.FirstOrDefault(trigger => trigger.Available && trigger.TargetLevelId > player.LevelId);
        if (down is not null && Distance(origin.X, origin.Y, down.TriggerX, down.TriggerY) <= 2) searchedDownStairs = true;
        if (explorationGoal == origin) { searchedGoals.Add(origin); explorationGoal = null; }
        if (explorationGoal is { } oldGoal && !reached.ContainsKey(oldGoal)) {
            explorationGoal = null; // A visible actor can temporarily block the old route; it has not been searched.
        }
        if (explorationGoal is null) {
            var casters = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
                && IsOpenGroundCaster(monster, player, geometry)
                && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)).ToArray();
            long Exposure((int X, int Y) point) => casters.Sum(monster => Math.Max(0L, 5 - Distance(point.X, point.Y, monster.PositionX, monster.PositionY)));
            bool Frontier((int X, int Y) cell) => Steps.Any(offset => (uint)(cell.X + offset.X) < geometry.Width
                && (uint)(cell.Y + offset.Y) < geometry.Height && !explored.Contains((cell.X + offset.X, cell.Y + offset.Y)));
            explorationGoal = reached.Keys.Where(cell => cell != origin && !searchedGoals.Contains(cell)
                    && (Frontier(cell) || !surveyed.Contains(cell) || !searchedDownStairs && down is not null && Distance(cell.X, cell.Y, down.TriggerX, down.TriggerY) <= 2))
                .OrderBy(cell => Exposure(reached[cell].First)).ThenBy(Exposure)
                .ThenBy(cell => down is null ? reached[cell].Distance : Distance(cell.X, cell.Y, down.TriggerX, down.TriggerY))
                .ThenBy(cell => reached[cell].Distance).ThenBy(cell => cell.Y).ThenBy(cell => cell.X)
                .Select(cell => ((int X, int Y)?)cell).FirstOrDefault();
        }
        if (explorationGoal is not { } goal) return null;
        explorationRoute = Reachable(goal, geometry, Open);
        if (!explorationRoute.ContainsKey(origin)) return null;
        explorationOrigin = origin;
        var waypoint = origin;
        // Native FindPath does not avoid stair triggers. Use adjacent clicks near a known
        // trigger so its shorter path cannot take an unintended level transition.
        var waypointLength = !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)
            || geometry.WarpTriggers.Any(trigger => Distance(origin.X, origin.Y, trigger.TriggerX, trigger.TriggerY) <= ExplorationWaypointLength + 1)
            ? 1 : ExplorationWaypointLength;
        for (var length = 0; length < waypointLength && waypoint != goal; length++) {
            var current = waypoint;
            var next = Steps.Select(offset => (X: current.X + offset.X, Y: current.Y + offset.Y))
                .Where(cell => Open(cell.X, cell.Y) && explorationRoute.TryGetValue(cell, out var entry)
                    && entry.Distance == explorationRoute[current].Distance - 1 && Clickable(cell)
                    && (cell.X == current.X || cell.Y == current.Y || Open(cell.X, current.Y) && Open(current.X, cell.Y)))
                .Select(cell => ((int X, int Y)?)cell).FirstOrDefault();
            if (next is not { } point) break;
            waypoint = point;
        }
        return waypoint == origin ? reached[goal].First : waypoint;
    }

    internal void ExploredStep(PlayerSnapshot player)
    {
        ExplorationSteps++;
        stationaryExplorations = explorationOrigin == (player.PositionX, player.PositionY) ? stationaryExplorations + 1 : 0;
        if (stationaryExplorations >= 3)
            throw ExplorationFailure(player, $"no progress after 3 accepted steps at ({player.PositionX},{player.PositionY})");
        var progress = surveyed.Count > accountedReveals;
        accountedReveals = surveyed.Count;
        // A fight can leave us farther from the goal. Credit progress from the
        // walk's actual origin, and count each arrival toward this goal only once.
        var arrival = (player.PositionX, player.PositionY);
        if (explorationGoal is { } goal && explorationOrigin is { } origin
            && explorationRoute.TryGetValue(origin, out var start)
            && explorationRoute.TryGetValue(arrival, out var entry) && entry.Distance < start.Distance)
            progress |= advancedGoalPositions.Add((goal, arrival));
        unproductiveExplorations = progress ? 0 : unproductiveExplorations + 1;
        if (unproductiveExplorations >= MaximumUnproductiveExplorations)
            throw ExplorationFailure(player, "no new terrain or shorter goal route");
    }

    private NativeMeleeChaseBudgetException ExplorationFailure(PlayerSnapshot player, string reason)
        => new($"Native L{player.LevelId} directed exploration: {reason}; position=({player.PositionX},{player.PositionY}), {ExplorationProgress}.");

    private void ObserveLevel(uint currentLevel)
    {
        if (level is not null && level != currentLevel) {
            chases.Clear(); previous.Clear(); following = null; woundedGargoyle = null;
            explored.Clear(); surveyed.Clear(); searchedGoals.Clear(); advancedGoalPositions.Clear(); explorationRoute.Clear();
            explorationGoal = null; explorationOrigin = null; ExplorationSteps = 0; stationaryExplorations = 0;
            accountedReveals = 0; unproductiveExplorations = 0; searchedDownStairs = false; lastMapPosition = null;
            mapSightKey = null; mapSightBlockers = []; lastAcidOrigin = null;
        }
        level = currentLevel;
    }

    internal static Dictionary<(int X, int Y), Reach> Reachable((int X, int Y) origin, LevelGeometrySnapshot geometry,
        Func<int, int, bool> open, Func<(int X, int Y), bool>? firstStepAllowed = null)
    {
        var reached = new Dictionary<(int X, int Y), Reach> { [origin] = new(0, origin) };
        var queue = new Queue<(int X, int Y)>(); queue.Enqueue(origin);
        while (queue.TryDequeue(out var cell)) {
            var entry = reached[cell];
            foreach (var offset in Steps) {
                var next = (X: cell.X + offset.X, Y: cell.Y + offset.Y);
                if ((uint)next.X >= geometry.Width || (uint)next.Y >= geometry.Height || reached.ContainsKey(next)
                    || !open(next.X, next.Y) || cell == origin && firstStepAllowed?.Invoke(next) == false
                    || offset.X != 0 && offset.Y != 0
                        && (!open(cell.X + offset.X, cell.Y) || !open(cell.X, cell.Y + offset.Y))) continue;
                reached.Add(next, new(entry.Distance + 1, cell == origin ? next : entry.First));
                queue.Enqueue(next);
            }
        }
        return reached;
    }

    /** Healthy no-potion melee can still fight. Walking after evasive ranged packs needs an escape reserve. */
    internal static bool ShouldWithdraw(PlayerSnapshot player, int supply, int visibleRanged, bool attackAvailable)
        => (NativeCavesCombatRecovery.SupportsLevel(player.LevelId) || NativeHellTravelPolicy.AppliesToCombat(player.LevelId))
            && player.Life > 0 && player.LifeMaximum > 0 && !attackAvailable && ((long)player.Life * 2 <= player.LifeMaximum
                || supply <= 2 && (long)player.Life * 4 <= (long)player.LifeMaximum * 3
                || supply == 0 && visibleRanged >= 3);

    private static Decision Attack(MonsterSnapshot monster)
        => new(monster, true, null, (monster.PositionX, monster.PositionY), false, false, 0);

    /** Same conservative click-walk occupancy as the acceptance approach, materialized once per snapshot search. */
    internal static HashSet<int> BlockedCells(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        bool visibleActorsOnly = false, bool includeItems = true, bool avoidAcid = false, uint? walkableWarpId = null,
        bool ignoreActors = false)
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
        foreach (var item in snapshot.WorldItems.Where(value => includeItems && value.LevelId == player.LevelId)) blocked.Add(item.PositionY * geometry.Width + item.PositionX);
        foreach (var value in snapshot.Monsters.Where(value => !ignoreActors && value.Alive && value.LevelId == player.LevelId
            && (!visibleActorsOnly || AuthoritativeMonsterPresentationVisibility.IsVisible(value, player.LevelId,
                geometry, player.PositionX, player.PositionY, player.LightRadius)))) {
            blocked.Add(value.PositionY * geometry.Width + value.PositionX);
            if (value.Moving) blocked.Add(value.FuturePositionY * geometry.Width + value.FuturePositionX);
        }
        foreach (var value in snapshot.Players.Where(value => !ignoreActors
            && value.EntityId != player.EntityId && value.Life > 0 && value.LevelId == player.LevelId
            && (!visibleActorsOnly || AuthoritativeNativeVisionVisibility.IsVisible(value.LevelId, value.PositionX, value.PositionY,
                player.LevelId, geometry, player.PositionX, player.PositionY, player.LightRadius)))) {
            blocked.Add(value.PositionY * geometry.Width + value.PositionX);
            if (value.CurrentAction is { Kind: PlayerActionKind.Move } move) {
                var sign = move.EffectApplied ? -1 : 1;
                blocked.Add((value.PositionY + sign * move.DirectionY) * geometry.Width + value.PositionX + sign * move.DirectionX);
            }
        }
        foreach (var trigger in geometry.WarpTriggers)
            if (trigger.WarpId != walkableWarpId) blocked.Add(trigger.TriggerY * geometry.Width + trigger.TriggerX);
        if (avoidAcid)
            foreach (var missile in snapshot.Projectiles)
                if (IsAcidHazard(missile, player.LevelId) && (uint)missile.PositionX < geometry.Width && (uint)missile.PositionY < geometry.Height
                    && AuthoritativeNativeVisionVisibility.IsVisible(missile.LevelId, missile.PositionX, missile.PositionY,
                        player.LevelId, geometry, player.PositionX, player.PositionY, player.LightRadius))
                    blocked.Add(missile.PositionY * geometry.Width + missile.PositionX);
        return blocked;
    }

    internal (int X, int Y)? TryLeaveShallowAcid(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<(int X, int Y), bool>? visible = null)
    {
        if (!exploreShallow || player.LevelId is 0 or > 8)
            return null;
        var origin = (X: player.PositionX, Y: player.PositionY);
        if (!NativeRouteHealingPolicy.AcidAt(snapshot, player, origin).RequiresSidestep)
            return null;
        ObserveMap(snapshot, player, geometry);
        var blocked = BlockedCells(snapshot, player, geometry, visibleActorsOnly: true, includeItems: false, avoidAcid: true);
        var spitters = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && monster.NativeAi == "Acid" && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId,
                geometry, player.PositionX, player.PositionY, player.LightRadius)).ToArray();
        int ExposedTo((int X, int Y) point) => spitters.Count(monster =>
            Distance(point.X, point.Y, monster.PositionX, monster.PositionY) <= 8
            && AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, point.X, point.Y, player.LevelId,
                geometry, monster.PositionX, monster.PositionY, 10));
        // Prefer cover over another tile in the same firing lane. When exposure is equal, don't step back into the old refuge.
        var exit = Steps.Take(4).Select(step => (X: origin.X + step.X, Y: origin.Y + step.Y))
            .Where(point => (uint)point.X < geometry.Width && (uint)point.Y < geometry.Height
                && !blocked.Contains(point.Y * geometry.Width + point.X)
                && NativeRouteHealingPolicy.AcidAt(snapshot, player, point) == default
                && visible?.Invoke(point) != false
                && AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, point.X, point.Y, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius))
            .OrderBy(ExposedTo).ThenBy(point => point == lastAcidOrigin)
            .Select(point => ((int X, int Y)?)point).FirstOrDefault();
        if (exit is not null) {
            lastAcidOrigin = origin;
            explorationOrigin = origin;
            explorationGoal = null;
            explorationRoute.Clear();
        }
        return exit;
    }

    internal static int AcidAt(Snapshot snapshot, uint level, int x, int y)
        => snapshot.Projectiles.Count(missile => missile.PositionX == x && missile.PositionY == y && IsAcidHazard(missile, level));

    /** AcidSplat stays in place and becomes a damaging AcidPuddle in ProcessAcidSplat. */
    internal static bool IsAcidHazard(ProjectileSnapshot missile, uint level)
        => missile.LevelId == level && (AuthoritativeProjectileBehavior)missile.Behavior
            is AuthoritativeProjectileBehavior.AcidPuddle or AuthoritativeProjectileBehavior.AcidSplat;

    /** Shopping/escape is not an active chase. Preserve elapsed chase time, per-target steps and exploration bounds. */
    internal void ResumeAfterTown(ulong departedTick, ulong returnedTick)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(returnedTick, departedTick);
        var pausedTicks = returnedTick - departedTick;
        foreach (var chase in chases.Values) chase.Started = checked(chase.Started + pausedTicks);
        previous.Clear(); // Do not infer a retreat vector from positions separated by the Town intermission.
        lastAcidOrigin = null;
    }

    internal void Stepped(uint target) { if (chases.TryGetValue(target, out var chase)) chase.Steps++; }

    internal bool AcceptsAttackBoundary(uint entityId) => woundedGargoyle is null || woundedGargoyle == entityId;

    internal static (int X, int Y) Future(MonsterSnapshot monster)
        => monster.Moving ? (monster.FuturePositionX, monster.FuturePositionY) : (monster.PositionX, monster.PositionY);

    internal static bool IsAttackInRange(PlayerSnapshot player, MonsterSnapshot monster)
    {
        var (x, y) = Future(monster);
        return Distance(player.PositionX, player.PositionY, x, y) <= 1;
    }

    /** A quest talker (DialogueMessageId != 0) speaks on click; it becomes a target once its last line clears the message. */
    internal static bool CanClickAttack(Snapshot snapshot, PlayerSnapshot player, MonsterSnapshot monster)
        => monster.Alive && !monster.IsPlayerMinion && monster.DialogueMessageId == 0 && monster.LevelId == player.LevelId && IsAttackInRange(player, monster)
            && AuthoritativeTargetSelector.SelectMonsterTarget(snapshot, player.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId;

    /**
     * A command applied at `tick` may repeat the swing, as the server and held attacks allow. The hit must
     * already show in the snapshot: until then the bot cannot know whether the swing killed its target.
     */
    internal static bool SwingReady(PlayerSnapshot player, ulong tick)
        => player is { Life: > 0, CombatMode: PlayerCombatMode.Attack,
                CurrentAction: { Kind: PlayerActionKind.Attack, EffectApplied: true } action }
            && tick >= action.ReadyTick;

    /** Another swing can follow at once: an attacker is in reach and no earlier target has just died. */
    internal static bool CanRepeatSwing(Snapshot snapshot, IReadOnlySet<uint> attacked, ulong commandTick)
        => snapshot.Players.Single() is var player && SwingReady(player, commandTick)
            && !snapshot.Corpses.Any(corpse => attacked.Contains(corpse.EntityId))
            && snapshot.Monsters.Any(monster => CanClickAttack(snapshot, player, monster));

    internal static bool SwingComplete(Snapshot snapshot, IReadOnlySet<uint> attacked, ulong commandTick)
        => AuthoritativePlayerSettlement.IsSettled(snapshot.Players.Single(), 0) || CanRepeatSwing(snapshot, attacked, commandTick);

    // Native Fallen and Goat packs scatter and regroup. After a spent chase, hold this long for them to come back.
    internal const double RegroupHoldSeconds = 3;

    /** A regroup hold ends on any strikeable attacker, or after the hold in game ticks. */
    internal static bool RegroupHoldEnded(Snapshot snapshot, ulong startTick)
    {
        var player = snapshot.Players.Single();
        return player.Life <= 0 || snapshot.Tick >= startTick + AcceptanceTickBudget.Ticks(RegroupHoldSeconds)
            || snapshot.Monsters.Any(monster => CanClickAttack(snapshot, player, monster));
    }

    /** Input preparation can span render frames. Aim at the same actor's fresh, selectable tile. */
    internal static MonsterSnapshot? RefreshAttackAim(Snapshot snapshot, PlayerSnapshot player, uint target)
        => snapshot.Monsters.FirstOrDefault(monster => monster.EntityId == target && CanClickAttack(snapshot, player, monster));

    private static bool IsHellCaster(MonsterSnapshot monster, PlayerSnapshot player)
        => NativeHellTravelPolicy.Applies(player.LevelId) && monster.LevelId == player.LevelId
            && (monster.NativeAi is "Succubus" or "LazarusSuccubus" || monster.NativeMonsterType is >= 101 and <= 104);

    /** A temporary ring of other witches is not a terrain corner. Adjacent targets can always be struck. */
    internal static bool IsOpenGroundCaster(MonsterSnapshot monster, PlayerSnapshot player, LevelGeometrySnapshot geometry)
    {
        if (!IsHellCaster(monster, player) || Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 1)
            return false;
        var future = Future(monster);
        bool Open(int x, int y)
        {
            if ((uint)x >= geometry.Width || (uint)y >= geometry.Height) return false;
            // Unseen terrain cannot prove a corner; allow a possible escape until it is known.
            if (!player.FullyExploredLevelIds.Contains(player.LevelId)
                && !AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, x, y, player.LevelId,
                    geometry, player.PositionX, player.PositionY, player.LightRadius)) return true;
            return !geometry.BlockedCells.Contains(y * geometry.Width + x) && !geometry.StaticObjectBlockedCells.Contains(y * geometry.Width + x);
        }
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

/** Regroup holds after spent chases need a kill in between; an unreachable monster must not cycle hold and chase. */
internal sealed class NativeRegroupBudget
{
    internal const int MaximumIdleRegroups = 3;
    private readonly uint level;
    private readonly HashSet<uint> dead;
    private int alive;
    internal int Idle { get; private set; }

    internal NativeRegroupBudget(Snapshot initial, uint level)
    {
        this.level = level;
        dead = NativeCavesCombatBudget.Dead(initial, level).ToHashSet();
        alive = Alive(initial);
    }

    /** Records one spent chase; false once more than the limit follow each other without a kill. */
    internal bool Allow(Snapshot snapshot)
    {
        var killed = false;
        foreach (var entity in NativeCavesCombatBudget.Dead(snapshot, level)) killed |= dead.Add(entity);
        var now = Alive(snapshot);
        killed |= now < alive;
        alive = now;
        Idle = killed ? 1 : Idle + 1;
        return Idle <= MaximumIdleRegroups;
    }

    private int Alive(Snapshot snapshot) => snapshot.Monsters.Count(monster => monster.LevelId == level && monster.Alive && !monster.IsPlayerMinion);
}
