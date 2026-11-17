using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

/** Caves and Hell trips use full heals; shallow journeys retain the ordinary Pepin purchase. */
internal static class NativeCavesHealingStock
{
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

/** Potion expenditure is cumulative until a real kill; retreating must not reset it. */
internal sealed class NativeCavesCombatBudget(Snapshot initial, int supply)
{
    internal const int PotionsWithoutKill = 3;
    private readonly uint level = initial.Players.Single().LevelId;
    private readonly HashSet<uint> dead = Dead(initial, initial.Players.Single().LevelId).ToHashSet();
    private int previousSupply = supply;
    internal int Spent { get; private set; }

    internal bool Exhausted(Snapshot snapshot, int remaining)
    {
        var killed = false;
        foreach (var entity in Dead(snapshot, level)) killed |= dead.Add(entity);
        if (killed) {
            Spent = 0;
        } else if (remaining < previousSupply) {
            Spent += previousSupply - remaining;
        }
        previousSupply = remaining;
        return Spent >= PotionsWithoutKill;
    }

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
            && Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY) <= 6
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
        if (Retreat is not null)
            ThreatEntityId = nearby.OrderBy(monster => Distance(player.PositionX, player.PositionY, monster.PositionX, monster.PositionY))
                .ThenBy(monster => monster.EntityId).First().EntityId;
        return Retreat is not null;
    }

    private static long Distance(int x, int y, int targetX, int targetY)
        => Math.Max(Math.Abs((long)x - targetX), Math.Abs((long)y - targetY));
}

/** At most two resupply trips per floor, shared by all of that floor's travel attempts. */
internal sealed class NativeCavesCombatRecovery
{
    private readonly Dictionary<uint, int> retreats = [];
    private readonly Dictionary<uint, NativeCavesCombatBudget> clearing = [];

    internal static bool SupportsLevel(uint level)
        => NativeDungeonFamilies.At(level) is { Available: true, FirstDepth: >= NativeDungeonFamilies.CavesFirstDepth };

    internal NativeCavesCombatBudget ClearingBudget(Snapshot snapshot, PlayerSnapshot player, int supply)
    {
        if (!clearing.TryGetValue(player.LevelId, out var budget))
            clearing[player.LevelId] = budget = new(snapshot, supply);
        return budget;
    }

    internal void Restocked() => clearing.Clear();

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
