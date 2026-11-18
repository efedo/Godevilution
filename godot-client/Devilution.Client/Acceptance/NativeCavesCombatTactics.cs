using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

/** Caves and Hell trips use full heals; shallow journeys retain the ordinary Pepin purchase. */
internal static class NativeCavesHealingStock
{
    internal static void RequireDepartureSupply(int supply, uint gold)
    {
        if (supply < NativeCavesCombatBudget.PotionsWithoutProgress)
            throw new InvalidOperationException($"Town restock cannot support another deep-floor fight: potions={supply}, Gold={gold}; "
                + $"need at least {NativeCavesCombatBudget.PotionsWithoutProgress} healing items.");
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

/** Only a kill or a new per-monster health low counts as progress; regeneration cannot refund expenditure. */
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

    internal bool Exhausted(Snapshot snapshot, int remaining)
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
            Spent = 0;
            progress?.Invoke();
        } else if (remaining < previousSupply) {
            Spent += previousSupply - remaining;
        }
        previousSupply = remaining;
        return Spent >= PotionsWithoutProgress;
    }

    internal void Restocked(int? supply)
    {
        Spent = 0;
        if (supply is { } count) previousSupply = count;
    }

    private static long Life(MonsterSnapshot monster)
        => monster.HitPointsQ6 > 0 ? monster.HitPointsQ6 : (long)monster.HitPoints * 64;

    private static IEnumerable<uint> Dead(Snapshot snapshot, uint level)
    {
        foreach (var corpse in snapshot.Corpses)
            if (corpse.LevelId == level) yield return corpse.EntityId;
        foreach (var monster in snapshot.Monsters)
            if (monster.LevelId == level && !monster.Alive && !monster.IsPlayerMinion) yield return monster.EntityId;
    }
}

/** Pull back along observed cleared ground before an automatic route walks into a whole pack. */
internal sealed class NativeCavesTravelGuard
{
    private readonly List<(int X, int Y)> cleared = [];
    private uint? level;
    internal (int X, int Y)? Retreat { get; private set; }
    internal uint? ThreatEntityId { get; private set; }

    internal bool Observe(Snapshot snapshot, PlayerSnapshot player)
    {
        if (!NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return false;
        if (level != player.LevelId) { cleared.Clear(); level = player.LevelId; }
        Retreat = null;
        ThreatEntityId = null;
        var geometry = snapshot.LevelGeometry.Single(level => level.LevelId == player.LevelId);
        var nearby = snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && monster.LevelId == player.LevelId
            && Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 10
            && AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                player.PositionX, player.PositionY, player.LightRadius)).ToArray();
        if (nearby.Length < 3) {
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
        Retreat = candidates.Length == 0 ? null : candidates[0];
        ThreatEntityId = nearby.OrderBy(monster => Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY))
            .ThenBy(monster => monster.EntityId).First().EntityId;
        // Stop even without a free retreat tile. Continuing the long route would enter the pack.
        return true;
    }

    private static long Distance(int x, int y, int targetX, int targetY)
        => Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY));
}

/** A blocked exit needs a hole in its adjacent pack, not another identical stair click. No chasing while fleeing. */
internal static class NativeCavesExitDefense
{
    internal static uint? Target(Snapshot snapshot, PlayerSnapshot player, bool routeBlocked)
    {
        if (!routeBlocked || !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) return null;
        return snapshot.Monsters.Where(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
                && monster.LevelId == player.LevelId
                && Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 1
                && AuthoritativeTargetSelector.SelectCombatTarget(snapshot, player.EntityId, monster.PositionX, monster.PositionY) == monster.EntityId)
            .OrderBy(monster => monster.HitPointsQ6).ThenBy(monster => monster.EntityId)
            .Select(monster => (uint?)monster.EntityId).FirstOrDefault();
    }
}

/** At most two resupply trips without new damage or a kill; health lows survive Town returns. */
internal sealed class NativeCavesCombatRecovery
{
    private readonly Dictionary<uint, int> retreats = [];
    private readonly Dictionary<uint, NativeCavesCombatBudget> clearing = [];

    internal static bool SupportsLevel(uint level)
        => NativeDungeonFamilies.At(level) is { Available: true, FirstDepth: >= NativeDungeonFamilies.CavesFirstDepth };

    internal NativeCavesCombatBudget ClearingBudget(Snapshot snapshot, PlayerSnapshot player, int supply)
    {
        var level = player.LevelId;
        if (!clearing.TryGetValue(level, out var budget))
            clearing[level] = budget = new(snapshot, supply, () => retreats.Remove(level));
        return budget;
    }

    internal void Restocked(int? supply = null)
    {
        foreach (var budget in clearing.Values) budget.Restocked(supply);
    }

    internal async Task RestockAsync(uint level, Func<uint, bool, Task> travel, Func<Task> restock)
    {
        if (!SupportsLevel(level)) throw new ArgumentOutOfRangeException(nameof(level));
        var warpDepth = NativeDungeonFamilies.At(level)!.FirstDepth;
        var count = retreats.GetValueOrDefault(level);
        if (count >= 2)
            throw new InvalidOperationException($"Native L{level} clearing made no progress after two retreat/restock trips.");
        retreats[level] = count + 1;
        for (var up = (int)level - 1; up >= warpDepth; up--)
            await travel((uint)up, true);
        await travel(0, true); // The visited family Town warp: L9 or L13.
        await restock();
        Restocked();
        await travel((uint)warpDepth, false);
        for (uint down = (uint)warpDepth + 1; down <= level; down++)
            await travel(down, false);
    }
}
