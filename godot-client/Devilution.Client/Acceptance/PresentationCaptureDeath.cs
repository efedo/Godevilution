using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Finds real Cathedral walk steps that let native enemies hit the capture hero. */
internal sealed class PresentationCaptureDeath(uint tickRate)
{
    internal const int TimeoutSeconds = 120;
    private const int ContactSeconds = 5;
    private const int SlowContactSeconds = 20;
    private const int LastCathedralFloor = 4;
    private const int SampleSeconds = 5;

    private readonly ulong contactTicks = Math.Max(1U, tickRate) * (ulong)ContactSeconds;
    private readonly HashSet<(int X, int Y)> triedStandCells = [];
    private ulong? contactSince, lastDamage;
    private LifeSample? latest, firstContactOnFloor;
    private bool preferDownstairs;
    private readonly List<LifeSample> samples = [];

    internal IReadOnlyList<LifeSample> Samples => samples;
    internal readonly record struct LifeSample(int Seconds, ulong Tick, uint Level, int X, int Y, int Life, int Maximum)
    {
        public override string ToString() => $"{Seconds}s/tick {Tick} L{Level} ({X},{Y}) {Life}/{Maximum}";
    }
    internal readonly record struct Walk((int X, int Y) Step, (int X, int Y) Goal, uint Level, int Attackers);

    /** Wait for actual damage while it continues, and give untested melee contact a short chance to land a hit. */
    internal bool Observe(Snapshot snapshot, PlayerSnapshot player, TimeSpan elapsed)
    {
        var now = new LifeSample((int)elapsed.TotalSeconds, snapshot.Tick, player.LevelId,
            player.PositionX, player.PositionY, player.Life, player.LifeMaximum);
        var changedFloor = latest is not { } before || before.Level != now.Level || before.Tick > now.Tick;
        if (changedFloor) {
            triedStandCells.Clear();
            contactSince = lastDamage = null;
            firstContactOnFloor = null;
            preferDownstairs = false;
        } else if (latest is { } old) {
            if ((old.X, old.Y) != (now.X, now.Y)) contactSince = null;
            if (now.Life < old.Life) {
                lastDamage = now.Tick;
                triedStandCells.Clear();
            }
        }
        if (samples.Count == 0 || changedFloor || now.Seconds - samples[^1].Seconds >= SampleSeconds
            || now.Life == 0 && latest?.Life != 0)
            samples.Add(now);
        latest = now;

        if (now.Life == 0) return true;
        var recentlyHit = lastDamage is { } hit && now.Tick - hit < contactTicks;
        var adjacentEnemy = snapshot.Monsters.Any(monster => Hostile(monster, now.Level)
            && Math.Abs(monster.PositionX - now.X) <= 1 && Math.Abs(monster.PositionY - now.Y) <= 1);
        if (recentlyHit || adjacentEnemy) firstContactOnFloor ??= now;
        // Weak attackers can keep hitting without making enough progress to finish the capture.
        preferDownstairs = now.Level < LastCathedralFloor && firstContactOnFloor is { } first
            && now.Tick - first.Tick >= Math.Max(1U, tickRate) * (ulong)SlowContactSeconds
            && 2L * now.Life > first.Life;
        if (preferDownstairs) return false;
        if (recentlyHit) return true;
        var cell = (now.X, now.Y);
        if (triedStandCells.Contains(cell) || !adjacentEnemy) return false;
        contactSince ??= now.Tick;
        if (now.Tick - contactSince.Value < contactTicks) return true;
        triedStandCells.Add(cell);
        return false;
    }

    internal Walk? ChooseWalk(Snapshot snapshot, PlayerSnapshot player, LevelGeometrySnapshot geometry,
        Func<(int X, int Y), bool> clickable)
    {
        var origin = (player.PositionX, player.PositionY);
        if (preferDownstairs && Downstairs() is { } deeper) return deeper;
        var reached = Reachable();
        var exposure = new Dictionary<(int X, int Y), int>();
        foreach (var monster in snapshot.Monsters.Where(monster => Hostile(monster, player.LevelId))) {
            var target = NativeMeleePursuit.Future(monster);
            for (var y = target.Y - 1; y <= target.Y + 1; y++)
                for (var x = target.X - 1; x <= target.X + 1; x++) {
                    var cell = (x, y);
                    if (cell != origin && cell != target && !triedStandCells.Contains(cell)
                        && reached.ContainsKey(cell))
                        exposure[cell] = exposure.GetValueOrDefault(cell) + 1;
                }
        }
        if (exposure.Count > 0) {
            // Spend at most two extra steps to expose the hero to several enemies at once.
            var goal = exposure.OrderBy(pair => reached[pair.Key].Distance - Math.Min(2, pair.Value - 1))
                .ThenByDescending(pair => pair.Value).ThenBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X).First();
            return new Walk(reached[goal.Key].First, goal.Key, player.LevelId, goal.Value);
        }
        return preferDownstairs ? null : Downstairs();

        Walk? Downstairs()
        {
            if (player.LevelId >= LastCathedralFloor) return null;
            // Walking onto the admitted downward trigger is the ordinary native level transition.
            var stairs = geometry.WarpTriggers.FirstOrDefault(warp => warp.Available && warp.TargetLevelId == player.LevelId + 1);
            if (stairs is null) return null;
            var cell = (stairs.TriggerX, stairs.TriggerY);
            return Reachable(stairs.WarpId).TryGetValue(cell, out var path) && path.Distance > 0
                ? new Walk(path.First, cell, stairs.TargetLevelId, 0) : null;
        }

        Dictionary<(int X, int Y), NativeMeleePursuit.Reach> Reachable(uint? walkableWarpId = null)
        {
            var blocked = NativeMeleePursuit.BlockedCells(snapshot, player, geometry, includeItems: false, walkableWarpId: walkableWarpId);
            return NativeMeleePursuit.Reachable(origin, geometry, (x, y) => !blocked.Contains(y * geometry.Width + x), clickable);
        }
    }

    internal string LifeHistory()
    {
        if (latest is not { } last) return "no player snapshots";
        var timeline = string.Join(" -> ", samples);
        return last == samples[^1] ? timeline : $"{timeline} -> {last}";
    }

    private static bool Hostile(MonsterSnapshot monster, uint level)
        => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden && monster.LevelId == level;
}
