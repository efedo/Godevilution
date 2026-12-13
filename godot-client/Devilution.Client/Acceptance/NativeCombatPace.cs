using System.Globalization;
using System.Text;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/**
 * The bot's command pace in melee range: game ticks between consecutive applied commands, split into
 * the return leg (applied to a snapshot that covers it), the hero's own action or recovery, the bot
 * (free to act to the next click) and the send leg (click to applied). The four parts sum to the gap,
 * so runs at different tick rates compare directly. Memory and text are bounded for any run length.
 */
internal sealed class NativeCombatPace
{
    internal const int MaximumLevels = 24;
    internal const int RecentGaps = 12;
    private const int HistogramTicks = 1024;
    private const int FightRange = 2;
    private const uint OtherLevels = uint.MaxValue;
    private enum Leg { Return, Action, Bot, Send }
    private static readonly string[] LegNames = ["return", "action", "bot", "send"];

    private readonly SortedDictionary<uint, LevelPace> levels = [];
    private readonly Queue<string> recent = [];
    private readonly ulong[] legs = new ulong[4];
    private Leg leg = Leg.Bot;
    private ulong boundary, gapStart, coveredTick, lastQueued, lastReceipt, lastTick;
    private uint gapLevel;
    private bool fighting, gapOpen;
    private double gapWall;
    private int gapFrames, gapSnapshots, gapRefused;

    /** Counts exact ticks below the histogram's end; slower gaps share its last bucket but keep the maximum. */
    private sealed class Ticks
    {
        private readonly int[] counts = new int[HistogramTicks];
        internal int Count { get; private set; }
        internal ulong Maximum { get; private set; }

        internal void Add(ulong ticks)
        {
            counts[(int)Math.Min(ticks, HistogramTicks - 1)]++;
            Count++;
            Maximum = Math.Max(Maximum, ticks);
        }

        internal ulong Percentile(int numerator, int denominator)
        {
            var rank = (int)((long)Count * numerator / denominator);
            for (var ticks = 0; ticks < HistogramTicks - 1; ticks++)
                if ((rank -= counts[ticks]) < 0) return (ulong)ticks;
            return Maximum;
        }
    }

    private sealed class LevelPace
    {
        internal readonly Ticks Gaps = new();
        internal readonly Ticks[] Legs = [new(), new(), new(), new()];
        internal double WallMilliseconds;
        internal long Frames, Snapshots, Refused;
    }

    /** Counts one completed wait frame. */
    internal void CountFrame() => gapFrames++;

    /** One sample. A sample with nothing new changes nothing. */
    internal void Observe(Snapshot snapshot, ulong queuedSequence, CommandResult? receipt, bool receiptApplied, double wallMilliseconds)
    {
        if (snapshot.Tick != lastTick) { lastTick = snapshot.Tick; gapSnapshots++; }
        if (snapshot.Players.Count != 1) return;
        var player = snapshot.Players[0];
        if (queuedSequence > lastQueued) {
            lastQueued = queuedSequence;
            Advance(snapshot.Tick);
            leg = Leg.Send;
        }
        if (receipt is not null && receipt.ClientSequence > lastReceipt) {
            lastReceipt = receipt.ClientSequence;
            Advance(receipt.AppliedTick);
            if (receiptApplied) Close(receipt.AppliedTick, player.LevelId, wallMilliseconds);
            else gapRefused++;
            coveredTick = receipt.AppliedTick;
            // A newer command is already on its way, so only the send leg continues. No snapshot then shows
            // whether the next gap opens in melee range, so that gap is left out instead of guessed.
            leg = receipt.ClientSequence < lastQueued ? Leg.Send : Leg.Return;
        }
        if (leg == Leg.Return && snapshot.Tick >= coveredTick) {
            Advance(snapshot.Tick);
            leg = Leg.Action;
            // A gap counts as combat when the hero can be fought as it opens.
            if (gapStart == coveredTick) fighting = InMeleeRange(snapshot, player);
        }
        if (leg == Leg.Action && (AuthoritativePlayerSettlement.IsSettled(player, 0)
            || NativeMeleePursuit.SwingReady(player, snapshot.Tick))) {
            Advance(snapshot.Tick);
            leg = Leg.Bot;
        }
    }

    internal static bool InMeleeRange(Snapshot snapshot, PlayerSnapshot player)
        => player.LevelId != 0 && snapshot.Monsters.Any(monster => monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && monster.LevelId == player.LevelId
            && Math.Max(Math.Abs((long)monster.PositionX - player.PositionX), Math.Abs((long)monster.PositionY - player.PositionY)) <= FightRange);

    private void Advance(ulong tick)
    {
        if (tick <= boundary) return;
        legs[(int)leg] += tick - boundary;
        boundary = tick;
    }

    private void Close(ulong appliedTick, uint level, double wallMilliseconds)
    {
        if (gapOpen && fighting && gapLevel == level && appliedTick >= gapStart) {
            var gap = appliedTick - gapStart;
            var key = levels.ContainsKey(level) || levels.Count < MaximumLevels ? level : OtherLevels;
            if (!levels.TryGetValue(key, out var pace)) levels.Add(key, pace = new());
            pace.Gaps.Add(gap);
            for (var index = 0; index < legs.Length; index++) pace.Legs[index].Add(legs[index]);
            pace.WallMilliseconds += wallMilliseconds - gapWall;
            pace.Frames += gapFrames;
            pace.Snapshots += gapSnapshots;
            pace.Refused += gapRefused;
            if (recent.Count == RecentGaps) recent.Dequeue();
            recent.Enqueue($"L{level}@{appliedTick}:{Parts(gap)}");
        }
        gapOpen = true;
        fighting = false;
        gapStart = boundary = appliedTick;
        gapLevel = level;
        gapWall = wallMilliseconds;
        gapFrames = gapSnapshots = gapRefused = 0;
        Array.Clear(legs);
    }

    private string Parts(ulong gap) => $"{gap}=" + string.Join('+', legs.Select((ticks, index) => $"{ticks}{LegNames[index][0]}"));

    /** One line per fought level, the last gaps before the run ended, and the gap that was still open. */
    internal string? Describe(uint? tickRateHz)
    {
        if (levels.Count == 0) return null;
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Native combat pace at {tickRateHz?.ToString(CultureInfo.InvariantCulture) ?? "unknown"} Hz, "
            + $"ticks between applied commands in melee range (gap = return + action + bot + send; median/p90/max):");
        foreach (var (level, pace) in levels) {
            var count = pace.Gaps.Count;
            text.AppendLine().Append(level == OtherLevels ? "  other" : $"  L{level}").Append(CultureInfo.InvariantCulture,
                $": gaps={count}, gap {Summary(pace.Gaps)}");
            for (var index = 0; index < LegNames.Length; index++)
                text.Append(CultureInfo.InvariantCulture, $", {LegNames[index]} {Summary(pace.Legs[index])}");
            text.Append(CultureInfo.InvariantCulture, $"; mean {pace.WallMilliseconds / count:0} ms, {(double)pace.Frames / count:0.0} frames "
                + $"({pace.WallMilliseconds / Math.Max(1, pace.Frames):0.0} ms each), {(double)pace.Snapshots / count:0.0} snapshots per gap; refused={pace.Refused}.");
        }
        text.AppendLine().Append("  last gaps (r=return, a=action, b=bot, s=send): ").Append(string.Join(", ", recent));
        if (gapOpen && fighting && lastTick > gapStart)
            text.Append(CultureInfo.InvariantCulture, $"; open {Math.Max(lastTick, boundary) - gapStart} ticks in {LegNames[(int)leg]}");
        return text.Append('.').ToString();
    }

    private static string Summary(Ticks ticks) => $"{ticks.Percentile(1, 2)}/{ticks.Percentile(9, 10)}/{ticks.Maximum}";
}
