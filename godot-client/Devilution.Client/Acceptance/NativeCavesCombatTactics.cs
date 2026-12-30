using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

/** Pepin's quoted prices determine which healing and escape supplies a journey can afford. */
internal static class NativeCavesHealingStock
{
    internal static void RequireDepartureSupply(int supply, uint gold, uint depth = 0, bool regroupingShallow = false)
    {
        var minimum = regroupingShallow || NativeHellTravelPolicy.Applies(depth)
            ? NativeJourneySafety.WarriorReserve(depth) + 1 : NativeCavesCombatBudget.PotionsWithoutProgress;
        if (supply < minimum)
            throw new InvalidOperationException($"Town restock cannot support another L{depth} objective: potions={supply}, Gold={gold}; "
                + $"need at least {minimum} healing items before leaving Town.");
    }

    internal static uint ShallowRefillBudget(uint depth, IReadOnlyList<StoreItemSnapshot> offers)
    {
        var potion = Select(offers, uint.MaxValue, caves: false);
        return depth is > 0 and <= 8 && potion >= 0
            ? checked((uint)(NativeJourneySafety.WarriorReserve(depth) + 1) * offers[potion].Price) : 0;
    }

    internal static int Select(IReadOnlyList<StoreItemSnapshot> rows, uint gold, bool caves)
    {
        if (caves)
            for (var index = 0; index < rows.Count; index++)
                if (rows[index].State.ItemActionKind == ItemActionKind.RestoreFullLife && rows[index].Price <= gold)
                    return index;
        for (var index = 0; index < rows.Count; index++)
            if (rows[index].State.ItemActionKind == ItemActionKind.RestorePartialLife && rows[index].Price <= gold)
                return index;
        return -1;
    }
}

/** Hell travel should reach its stairs, without chasing a screen of knights into unblocked Snow Witch fire. */
internal static class NativeHellTravelPolicy
{
    internal const int EscapeReserve = 4;
    internal static bool Applies(uint depth) => depth is >= 13 and <= 16;
    /**
     * Combat margins also hold in Lazarus's lair, a set level entered from L15 whose packs are Hell monsters.
     * Route and travel rules keep Applies: the lair has no stairs.
     */
    internal static bool AppliesToCombat(uint level) => Applies(level) || level == NativeSetLevelPresentation.BetrayerLevelId;
    internal static bool AdjacentOnlyBeforeTravel(uint depth, bool routeBlocked) => Applies(depth) && !routeBlocked;
    internal static bool RouteBlockedAfterInterrupt(uint depth, bool healingInterrupted, CommandResult? receipt)
        => !Applies(depth) || !healingInterrupted
            || receipt is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.InvalidTarget };
    internal static bool MustRegroup(PlayerSnapshot player, int supply, bool escaping)
        => !escaping && Applies(player.LevelId) && player.Life > 0 && supply <= EscapeReserve;
    internal static bool RestockAfterKill(PlayerSnapshot player, int supply)
        => (long)player.Life * 2 < player.LifeMaximum || supply <= EscapeReserve;
}

/** A fight requires a kill or a new per-monster health low. Transit can also report verified movement progress. */
internal sealed class NativeCavesCombatBudget(Snapshot initial, int supply, Action? progress = null)
{
    internal const int PotionsWithoutProgress = 3;
    private readonly uint level = initial.Players.Single().LevelId;
    private readonly HashSet<uint> dead = Dead(initial, initial.Players.Single().LevelId).ToHashSet();
    private readonly Dictionary<uint, long> lowestLife = initial.Monsters
        .Where(monster => monster.LevelId == initial.Players.Single().LevelId && monster.Alive && !monster.IsPlayerMinion)
        .ToDictionary(monster => monster.EntityId, Life);
    private int previousSupply = supply;
    internal int Spent { get; private set; }
    internal int ProgressRevision { get; private set; }
    internal int UnproductivePullbacks { get; private set; }

    internal bool Exhausted(Snapshot snapshot, int remaining, bool transitProgress = false)
    {
        var madeProgress = false;
        foreach (var entity in Dead(snapshot, level)) madeProgress |= dead.Add(entity);
        foreach (var monster in snapshot.Monsters) {
            if (monster.LevelId != level || !monster.Alive || monster.IsPlayerMinion) continue;
            var life = Life(monster);
            if (lowestLife.TryGetValue(monster.EntityId, out var previous) && life < previous) madeProgress = true;
            lowestLife[monster.EntityId] = lowestLife.TryGetValue(monster.EntityId, out previous) ? Math.Min(previous, life) : life;
        }
        if (madeProgress) {
            ProgressRevision++;
            UnproductivePullbacks = 0;
            Spent = 0;
            progress?.Invoke();
        } else if (transitProgress) {
            Spent = 0;
        } else if (remaining < previousSupply) {
            Spent += previousSupply - remaining;
        }
        previousSupply = remaining;
        return Spent >= PotionsWithoutProgress;
    }

    internal void RequirePullbackProgress(Snapshot snapshot, int remaining, int revisionBefore, (int X, int Y) cleared)
    {
        Exhausted(snapshot, remaining);
        if (ProgressRevision != revisionBefore) return;
        if (++UnproductivePullbacks >= 3)
            throw new InvalidOperationException($"Native L{level} pack made no progress after {UnproductivePullbacks} pull-backs "
                + $"to cleared ({cleared.X},{cleared.Y}); the pack did not follow or take damage during edge engagement.");
    }

    internal void Restocked(int? supply)
    {
        Spent = 0;
        if (supply is { } count) previousSupply = count;
    }

    internal static long Life(MonsterSnapshot monster)
        => monster.HitPointsQ6 > 0 ? monster.HitPointsQ6 : (long)monster.HitPoints * 64;

    internal static IEnumerable<uint> Dead(Snapshot snapshot, uint level)
    {
        foreach (var corpse in snapshot.Corpses)
            if (corpse.LevelId == level) yield return corpse.EntityId;
        foreach (var monster in snapshot.Monsters)
            if (monster.LevelId == level && !monster.Alive && !monster.IsPlayerMinion) yield return monster.EntityId;
    }
}

/**
 * Stair travel attempts on a crowded floor: each one may clear a single blocker before the route is retried.
 * An attempt that follows a kill on the floor or a new closest approach to the stairs is not counted as stalled.
 */
internal sealed class NativeTravelAttemptBudget(int stalledLimit, int totalLimit)
{
    private readonly HashSet<uint> dead = [];
    private uint? level;
    private long closest = long.MaxValue;
    internal int Stalled { get; private set; }
    internal int Total { get; private set; }
    /** Completed attempts that made no progress, excluding the final check that ended the loop. */
    internal int StalledAttempts => Stalled - (lastStalled ? 1 : 0);
    private bool lastStalled;

    internal bool Next(Snapshot snapshot, uint destination)
    {
        Total++;
        var player = snapshot.Players.Single();
        var progress = false;
        if (level != player.LevelId) {
            level = player.LevelId;
            dead.Clear();
            closest = long.MaxValue;
            dead.UnionWith(NativeCavesCombatBudget.Dead(snapshot, player.LevelId));
        } else {
            foreach (var entity in NativeCavesCombatBudget.Dead(snapshot, player.LevelId)) progress |= dead.Add(entity);
        }
        var stair = snapshot.LevelGeometry.FirstOrDefault(value => value.LevelId == player.LevelId)?.WarpTriggers
            .FirstOrDefault(value => value.Available && value.TargetLevelId == destination);
        if (stair is not null) {
            var distance = Math.Max(Math.Abs((long)player.PositionX - stair.TriggerX), Math.Abs((long)player.PositionY - stair.TriggerY));
            progress |= closest != long.MaxValue && distance < closest;
            closest = Math.Min(closest, distance);
        }
        lastStalled = !progress;
        if (!progress) Stalled++;
        return Stalled <= stalledLimit && Total <= totalLimit;
    }
}

/**
 * Combat attempts against one unique or Diablo. An attempt ends with the first kill, so a raised or guarding pack can end many
 * attempts; only those without a kill or new damage to the unique count toward the idle limit.
 */
internal sealed class NativeUniqueFightBudget(uint level, Func<MonsterSnapshot, bool> isBoss, int idleLimit = 5, int totalLimit = 40)
{
    internal NativeUniqueFightBudget(uint level, uint unique, int idleLimit = 5, int totalLimit = 40)
        : this(level, monster => monster.HasNativeUniqueType && monster.NativeUniqueType == unique, idleLimit, totalLimit) { }

    private HashSet<uint>? dead;
    private long lowest = long.MaxValue;
    internal int Idle { get; private set; }
    internal int Total { get; private set; }

    /** Call before each attempt; false means the fight is over its limits. */
    internal bool Next(Snapshot snapshot)
    {
        var progress = false;
        if (dead is null) dead = NativeCavesCombatBudget.Dead(snapshot, level).ToHashSet();
        else foreach (var entity in NativeCavesCombatBudget.Dead(snapshot, level)) progress |= dead.Add(entity);
        if (snapshot.Monsters.FirstOrDefault(monster => monster.LevelId == level && monster.Alive
                && isBoss(monster)) is { } boss) {
            var life = NativeCavesCombatBudget.Life(boss);
            progress |= lowest != long.MaxValue && life < lowest;
            lowest = Math.Min(lowest, life);
        }
        if (progress) Idle = 0;
        if (Idle >= idleLimit || Total >= totalLimit) return false;
        Idle++;
        Total++;
        return true;
    }
}

/** Pull back along observed cleared ground before an automatic route walks into a whole pack. */
internal sealed class NativeCavesTravelGuard(bool protectShallow = false)
{
    private readonly List<(int X, int Y)> cleared = [];
    private uint? level;
    internal (int X, int Y)? Retreat { get; private set; }
    internal uint? ThreatEntityId { get; private set; }
    internal NativeCavesPackEncounter? Encounter { get; private set; }

    internal bool Observe(Snapshot snapshot, PlayerSnapshot player)
    {
        var shallow = protectShallow && player.LevelId is > 0 and <= 8;
        if (!shallow && !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return false;
        if (level != player.LevelId) { cleared.Clear(); Encounter = null; level = player.LevelId; }
        Retreat = null;
        ThreatEntityId = null;
        var geometry = snapshot.LevelGeometry.Single(level => level.LevelId == player.LevelId);
        var nearby = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && monster.LevelId == player.LevelId
            && Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 10
            && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius)).ToArray();
        // A large shallow pack warrants a withdrawal before its melee line closes.
        // Smaller encounters keep the ordinary shallow walk and fight cadence.
        if (nearby.Length < (shallow ? 5 : 3)) {
            var point = (player.PositionX, player.PositionY);
            if (!nearby.Any(monster => Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 4)
                && (cleared.Count == 0 || cleared[^1] != point)) cleared.Add(point);
            if (cleared.Count > 8) cleared.RemoveAt(0);
            return false;
        }
        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry);
        var candidates = cleared.Where(point => Distance(player.PositionX, player.PositionY, point.X, point.Y) is > 0 and <= 6
            && !blocked.Contains(point.Y * geometry.Width + point.X))
            .OrderByDescending(point => Distance(player.PositionX, player.PositionY, point.X, point.Y)).ToArray();
        Retreat = candidates.Where(point => !shallow || ShallowCorridorIsSafer(snapshot, player, geometry, point, nearby))
            .Select(point => ((int X, int Y)?)point).FirstOrDefault();
        ThreatEntityId = nearby.OrderBy(monster => Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY))
            .ThenBy(monster => monster.EntityId).First().EntityId;
        Encounter = new(player.LevelId, nearby.Select(monster => monster.EntityId).ToArray(),
            (player.PositionX, player.PositionY), Retreat ?? (player.PositionX, player.PositionY));
        // Stop even without a free retreat tile. Continuing the long route would enter the pack.
        return true;
    }

    /** Recheck the corridor after the route and input have settled enough to press the withdrawal click. */
    internal (int X, int Y)? RetreatFrom(Snapshot snapshot, PlayerSnapshot player)
    {
        if (Retreat is not { } point || !protectShallow || player.LevelId is 0 or > 8) return Retreat;
        if (player.LevelId != level) return null;
        var geometry = snapshot.LevelGeometry.Single(value => value.LevelId == player.LevelId);
        var threats = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && monster.LevelId == player.LevelId && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius)).ToArray();
        return ShallowCorridorIsSafer(snapshot, player, geometry, point, threats) ? point : null;
    }

    /** A previously cleared tile can collect followers. Use only a straight, visible walk that does not approach them. */
    private static bool ShallowCorridorIsSafer(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        (int X, int Y) target, IReadOnlyList<MonsterSnapshot> threats)
    {
        var origin = AuthoritativePlayerPositionProjection.Resolve(player);
        var dx = target.X - origin.X;
        var dy = target.Y - origin.Y;
        var length = Math.Max(Math.Abs(dx), Math.Abs(dy));
        if (length > 6 || dx != 0 && dy != 0 && Math.Abs(dx) != Math.Abs(dy)) return false;

        var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry, visibleActorsOnly: true, includeItems: false, avoidAcid: true);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        var (stepX, stepY) = (Math.Sign(dx), Math.Sign(dy));
        for (var step = 1; step <= length; step++) {
            var x = origin.X + step * stepX;
            var y = origin.Y + step * stepY;
            if (!Open(x, y) || stepX != 0 && stepY != 0 && (!Open(x - stepX, y) || !Open(x, y - stepY))
                || !AuthoritativeNativeVisionVisibility.IsVisible(player.LevelId, x, y, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius))
                return false;
            foreach (var threat in threats) {
                var tile = NativeMeleePursuit.Future(threat);
                var distance = Distance(x, y, tile.X, tile.Y);
                if (distance <= 4 && distance < Distance(origin.X, origin.Y, tile.X, tile.Y)) return false;
            }
        }
        return true;
    }

    private static long Distance(int x, int y, int targetX, int targetY)
        => Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY));
}

/** Remember only what was visible at contact, so a stationary pack cannot disappear from the retry's local search. */
internal sealed record NativeCavesPackEncounter(uint Level, uint[] Entities, (int X, int Y) Contact, (int X, int Y) Cleared)
{
    internal bool Following(Snapshot snapshot)
    {
        var player = snapshot.Players.Single();
        return player.LevelId != Level || !Remaining(snapshot)
            || snapshot.Monsters.Any(monster => Entities.Contains(monster.EntityId) && Visible(snapshot, player, monster)
                && Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 4);
    }

    internal bool FollowerWaitComplete(Snapshot snapshot, ulong startTick, double elapsedSeconds)
        => Following(snapshot) || snapshot.Tick >= startTick + AcceptanceTickBudget.Ticks(2) || elapsedSeconds >= 2;

    /** Wait briefly for a pull, then approach its remembered contact and use the ordinary visible-target edge pursuit. */
    internal async Task EngageAsync(Func<Snapshot> observe, Func<Task> waitForFollowers,
        Func<(int X, int Y), Task<bool>> approachContact, Func<uint, Task> fight, Func<int> supply,
        NativeCavesCombatBudget budget)
    {
        var initial = observe();
        if (initial.Players.Single().LevelId != Level) return;
        budget.Exhausted(initial, supply());
        var revision = budget.ProgressRevision;
        await waitForFollowers();
        for (var moves = 0; moves <= 8; moves++) {
            var snapshot = observe();
            var player = snapshot.Players.Single();
            if (player.Life <= 0) throw new InvalidOperationException($"Native pack edge engagement: the character died at tick {snapshot.Tick}.");
            if (player.LevelId != Level) return; // A stair transition is handled by ordinary route recovery.
            if (!Remaining(snapshot)) break;
            var geometry = snapshot.LevelGeometry.Single(level => level.LevelId == Level);
            var shallow = player.LevelId is > 0 and <= 8;
            var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry, avoidAcid: shallow);
            bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
            var choice = new NativeMeleePursuit().Choose(snapshot, player, geometry, Open,
                monster => Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 1
                    && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId,
                avoidPacks: shallow);
            if (choice is not null) {
                try { await fight(choice.Target.EntityId); }
                catch (InvalidOperationException) when (observe().Players.Single() is { Life: > 0 } moved && moved.LevelId != Level) { return; }
                break;
            }
            // Do not follow an unseen actor's current snapshot coordinates. Reveal the old contact one safe step at a time.
            if (moves == 8 || !await approachContact(Contact)) break;
        }
        if (observe().Players.Single().LevelId == Level) budget.RequirePullbackProgress(observe(), supply(), revision, Cleared);
    }

    private bool Remaining(Snapshot snapshot) => snapshot.Monsters.Any(monster => monster.LevelId == Level
        && monster.Alive && !monster.IsPlayerMinion && Entities.Contains(monster.EntityId));

    private static bool Visible(Snapshot snapshot, PlayerSnapshot player, MonsterSnapshot monster)
        => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId,
                snapshot.LevelGeometry.Single(level => level.LevelId == player.LevelId), player.PositionX, player.PositionY, player.LightRadius);

    private static long Distance(int x, int y, int targetX, int targetY)
        => Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY));
}

/** Quest approaches fight back against a hurting neighbour before their next step. */
internal static class NativeQuestFightBack
{
    /**
     * A quest approach fights back before its next step while it is being hurt by a selectable
     * neighbour, rather than walking on through hit recovery without healing or striking.
     */
    internal static bool BeforeStep(Snapshot snapshot, PlayerSnapshot player)
        => Target(snapshot, player) is not null;

    /** The attacked neighbour. A quest talker (DialogueMessageId != 0) speaks on click, so it is never chosen. */
    internal static uint? Target(Snapshot snapshot, PlayerSnapshot player)
        => player.Life >= player.LifeMaximum ? null : HostileNeighbour(snapshot, player);

    /** The hostile neighbour whose strikes keep the hero in hit recovery or a block, so that he never stands. */
    internal static uint? InterruptingTarget(Snapshot snapshot, PlayerSnapshot player)
        => player.CombatMode is PlayerCombatMode.GotHit or PlayerCombatMode.Block ? HostileNeighbour(snapshot, player) : null;

    /**
     * The hostile neighbour to strike when visible actors alone seal a route the terrain leaves open, at any life.
     * qb7 Betrayer: a pack around Lazarus's stand sealed the walk right after a potion refilled life, which ended
     * the hurt-only fight-back, and the approach gave up instead of fighting its way through.
     */
    internal static uint? SealedTarget(Snapshot snapshot, LevelGeometrySnapshot geometry, ObjectSnapshot target,
        bool pickup = false, bool requireVisiblePickup = false)
    {
        var player = snapshot.Players.Single();
        if (player.LevelId != target.LevelId
            || NativeObjectApproachPath.Find(snapshot, geometry, target, pickup, ignoreActors: true,
                requireVisiblePickup: requireVisiblePickup) is not { Count: > 0 }
            || NativeObjectApproachPath.FindPastUnseenActors(snapshot, geometry, target, pickup,
                requireVisiblePickup: requireVisiblePickup) is not null)
            return null;
        return HostileNeighbour(snapshot, player);
    }

    private static uint? HostileNeighbour(Snapshot snapshot, PlayerSnapshot player)
    {
        if (player.LevelId == 0 || player.Life <= 0) return null;
        if (snapshot.Monsters.All(monster => monster.DialogueMessageId == 0))
            return NativeCavesExitDefense.Target(snapshot, player, routeBlocked: true);
        var hostile = snapshot.Clone();
        var talkers = hostile.Monsters.Where(monster => monster.DialogueMessageId != 0).ToArray();
        foreach (var talker in talkers) hostile.Monsters.Remove(talker);
        return NativeCavesExitDefense.Target(hostile, hostile.Players.Single(), routeBlocked: true);
    }
}

/** A blocked exit needs a hole in its adjacent pack, not another identical stair click. No chasing while fleeing. */
internal static class NativeCavesExitDefense
{
    internal static uint? Target(Snapshot snapshot, PlayerSnapshot player, bool routeBlocked, bool fleeing = true)
    {
        if (!routeBlocked || player.LevelId == 0 || !Defends(player.LevelId)
            || !fleeing && NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return null;
        return snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
                && monster.LevelId == player.LevelId
                && RemainsAdjacent(player, monster)
                && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId)
            .OrderBy(monster => player.LevelId <= 8 && monster.Moving)
            .ThenBy(Life).ThenBy(monster => monster.EntityId)
            .Select(monster => (uint?)monster.EntityId).FirstOrDefault();
    }

    /** Set levels belong to no depth family. Lazarus's lair keeps the Hell rules its own stage applies. */
    private static bool Defends(uint level) => NativeDungeonFamilies.At(level) is { Available: true }
        || NativeSetLevelPresentation.IsSetLevel(level) && level != NativeSetLevelPresentation.BetrayerLevelId;

    /** Fight from the current foothold before advancing into a pack. The shared reserve policy owns retreats. */
    internal static bool FightBeforeShallowApproach(Snapshot snapshot, PlayerSnapshot player,
        IReadOnlyList<(int X, int Y)> approach, bool preferCover = false)
    {
        if (player.LevelId is 0 or > 8 || player.Life <= 0 || player.Life >= player.LifeMaximum
            || Target(snapshot, player, routeBlocked: true, fleeing: false) is null) return false;
        var threats = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && monster.LevelId == player.LevelId).Select(NativeMeleePursuit.Future).ToArray();
        int Exposure((int X, int Y) cell) => threats.Count(tile => Math.Max(Math.Abs(tile.X - cell.X), Math.Abs(tile.Y - cell.Y)) <= 2);
        var limit = Math.Max(3, Exposure((player.PositionX, player.PositionY)));
        // A short guarded step can lead out of melee. Do not turn a walk past a pack into a fight with every pursuer.
        return approach.Take(preferCover ? 3 : 1).All(cell => Exposure(cell) >= limit);
    }

    /** Stop the long shallow return walk before the no-potion retreat rule lets a pursuer box the hero in. */
    internal static bool InterruptShallowTravel(Snapshot snapshot, PlayerSnapshot player, int supply)
        => supply == 0 && player.Life > 0 && (long)player.Life * 5 < (long)player.LifeMaximum * 3
            && !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)
            && Target(snapshot, player, routeBlocked: true, fleeing: false) is not null;

    /** Keep a deep blocker focused. In a shallow escape, check the route after each swing. */
    internal static async Task<bool> ClearAsync(Func<Snapshot> observe, bool routeBlocked, bool fleeing,
        Func<Task> safety, Func<uint, int, Task<int>> fight, Func<Snapshot, bool>? canWalk = null,
        Func<Snapshot, uint?>? preferred = null)
    {
        await safety();
        var initial = observe();
        var player = initial.Players.Single();
        RequireAlive(initial, player);
        if (Target(initial, player, routeBlocked, fleeing) is not { } target) return false;
        if (NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
            if (canWalk?.Invoke(initial) == true) return false;
            target = preferred?.Invoke(initial) ?? target;
            var lowest = Life(FocusedTarget(initial, player, target)!);
            var missed = 0;
            for (var total = 0; total < 128;) {
                await safety();
                var snapshot = observe();
                var current = snapshot.Players.Single();
                RequireAlive(snapshot, current);
                if (current.LevelId != player.LevelId || canWalk?.Invoke(snapshot) == true
                    || FocusedTarget(snapshot, current, target) is null) return true;
                var used = await fight(target, 1);
                var attempts = Math.Max(1, used); // A refused/unqueued click cannot spin forever either.
                total += attempts;
                missed += attempts;
                var after = observe();
                current = after.Players.Single();
                RequireAlive(after, current);
                if (current.LevelId != player.LevelId || FocusedTarget(after, current, target) is not { } blocker) return true;
                var life = Life(blocker);
                if (life < lowest) { lowest = life; missed = 0; }
                if (missed >= 24)
                    throw new InvalidOperationException($"Native exit defense made no damage to blocker {target} on L{player.LevelId} "
                        + $"over {missed} attack attempts; tick={after.Tick}, life={current.Life}/{current.LifeMaximum}.");
            }
            throw new InvalidOperationException($"Native exit defense exceeded 128 attack attempts on L{player.LevelId} against blocker {target}.");
        }
        for (var remaining = 8; remaining > 0;) {
            await safety();
            var snapshot = observe();
            player = snapshot.Players.Single();
            RequireAlive(snapshot, player);
            if (canWalk?.Invoke(snapshot) == true || Target(snapshot, player, routeBlocked, fleeing) is not { } next) break;
            var attacks = await fight(next, canWalk is null ? remaining : 1);
            if (attacks <= 0) break;
            remaining -= attacks;
        }
        return true;
    }

    /** The combat caller must not reselect a fresher/weaker neighbour during the focused exit fight. */
    internal static MonsterSnapshot? FocusedTarget(Snapshot snapshot, PlayerSnapshot player, uint target)
        => snapshot.Monsters.FirstOrDefault(monster => monster.EntityId == target && monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && monster.LevelId == player.LevelId
            && RemainsAdjacent(player, monster)
            && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, monster.PositionX, monster.PositionY) == target);

    /** During retreat, only engage a current neighbor whose native reservation is also in reach. */
    internal static bool RemainsAdjacent(PlayerSnapshot player, MonsterSnapshot monster)
        => Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 1
            && NativeMeleePursuit.IsAttackInRange(player, monster);

    private static long Life(MonsterSnapshot monster) => monster.HitPointsQ6 > 0 ? monster.HitPointsQ6 : (long)monster.HitPoints * 64;

    private static void RequireAlive(Snapshot snapshot, PlayerSnapshot player)
    {
        if (player.Life <= 0)
            throw new InvalidOperationException($"Native exit defense: the character died on L{player.LevelId} at tick {snapshot.Tick}.");
    }

    /** A blocked exit fights its adjacent attacker. Every retreat threshold requires the potion supply to reach its reserve. */
    internal static bool MustRetreat(PlayerSnapshot player, int adjacent, int supply, int reserve, bool adjacentOnly, bool escaping = false)
        => supply <= reserve && !(adjacentOnly && (escaping || !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)))
            && (adjacent >= 1 && (long)player.Life * 5 < (long)player.LifeMaximum * 3
                || adjacent >= 3 && (long)player.Life * 10 < (long)player.LifeMaximum * 7);

}

/** At most two resupply trips without new damage or a kill; health lows survive Town returns. */
internal sealed class NativeCavesCombatRecovery
{
    private readonly Dictionary<uint, int> retreats = [];
    private readonly Dictionary<uint, NativeCavesCombatBudget> clearing = [];
    private int escapeDepth;
    internal bool IsEscaping => escapeDepth != 0;

    internal IDisposable? BeginEscape(bool escaping)
    {
        if (!escaping) return null;
        escapeDepth++;
        return new EscapeScope(this);
    }

    private sealed class EscapeScope(NativeCavesCombatRecovery owner) : IDisposable
    {
        public void Dispose() => owner.escapeDepth--;
    }

    internal static bool SupportsLevel(uint level)
        => NativeDungeonFamilies.At(level) is { Available: true, FirstDepth: >= NativeDungeonFamilies.CavesFirstDepth };

    internal NativeCavesCombatBudget ClearingBudget(Snapshot snapshot, PlayerSnapshot player, int supply)
    {
        var level = player.LevelId;
        if (!clearing.TryGetValue(level, out var budget))
            clearing[level] = budget = new(snapshot, supply, () => Progressed(level));
        return budget;
    }

    internal void Restocked(int? supply = null)
    {
        foreach (var budget in clearing.Values) budget.Restocked(supply);
    }

    internal void Progressed(uint level) => retreats.Remove(level);

    private void RecordRetreat(uint level)
    {
        if (!SupportsLevel(level)) throw new ArgumentOutOfRangeException(nameof(level));
        var count = retreats.GetValueOrDefault(level);
        if (count >= 2)
            throw new InvalidOperationException($"Native L{level} clearing made no progress after two retreat/restock trips.");
        retreats[level] = count + 1;
    }

    /** Transit may resupply without abandoning its required warp destination or recursively starting a walking retreat. */
    internal async Task<bool> TryPortalRestockAsync(uint level, Func<Task<bool>> portalRestock)
    {
        RecordRetreat(level);
        if (!await portalRestock()) return false;
        Restocked();
        return true;
    }

    internal async Task RestockAsync(uint level, Func<uint, bool, Task> travel, Func<Task> restock,
        Func<Task<IReadOnlyList<uint>>>? escapeToTown = null, Func<Task<bool>>? portalRestock = null)
    {
        RecordRetreat(level);
        var warpDepth = NativeDungeonFamilies.At(level)!.FirstDepth;
        if (portalRestock is not null && await portalRestock()) { Restocked(); return; }
        IReadOnlyList<uint> returnLevels;
        if (escapeToTown is not null) {
            returnLevels = await escapeToTown();
            if (returnLevels.Count == 0 || returnLevels[^1] != level)
                throw new InvalidOperationException($"Native L{level} retreat did not preserve its return route.");
        } else {
            for (var up = (int)level - 1; up >= warpDepth; up--)
                await travel((uint)up, true);
            await travel(0, true);
            returnLevels = Enumerable.Range(warpDepth, checked((int)level - warpDepth + 1)).Select(depth => (uint)depth).ToArray();
        }
        await restock();
        Restocked();
        foreach (var depth in returnLevels) await travel(depth, false);
    }
}
