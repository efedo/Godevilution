using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

/** Free-running native L5-L8 melee AI: one production-admitted actor against a passive Warrior, compared every tick. */
public sealed class AuthoritativeCatacombsMeleeAiNativeOracleTests
{
    private const string Policy = "prepared-original-diablo-catacombs-melee-ai-free-run";
    private static readonly string[] LaneNames =
        ["zombie", "fallen", "skeleton", "scavenger", "sneak", "goat-melee", "fat", "bat", "blink", "blink-retreat-miss", "gargoyle", "rhino",
            "blood-claw", "blood-claw-wounded", "shared-gargoyle-hell", "shared-gargoyle-hell-wounded", "gargoyle-unseen", "skeleton-unseen", "goat-melee-unseen", "rhino-unseen", "fallen-unseen",
            .. NativeAiBoundaryCases.PetrifiedMemoryTypes.Select(type => $"petrified-memory-{type}")];
    private static readonly Lazy<JsonDocument> Corpus = new(() => ReadCorpus("GODEVILUTION_CATACOMBS_MELEE_AI_ORACLE_DIRECTORY",
        "native-catacombs-melee-ai.json", "godevilution-catacombs-melee-ai", Policy, LaneNames));

    [Fact(Explicit = true)]
    public void NativeMeleeAiMatchesEveryTick()
        => NativeOracleCaseTable.Run(Corpus.Value.RootElement.GetProperty("cases").EnumerateArray(),
            row => S(row, "name"), CompareLane);

    private static void CompareLane(JsonElement row)
    {
        var lane = S(row, "name");
        var unseen = lane.EndsWith("-unseen", StringComparison.Ordinal);
        var memory = row.TryGetProperty("petrifiedMemory", out var probe) && probe.GetBoolean();
        // The empty compatibility arena is globally visible. An off-arena marker
        // enables the real radius-based visibility path when the player leaves sight.
        var run = Arena.Create(row, extraBlockedCells: unseen || memory ? [0] : null);
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(memory ? 3 : N(Corpus.Value.RootElement, "tickCount"), ticks.Length);
        if (memory)
            run.World.CombatTargets[EntityId].IsPetrified = true;
        var previousRandom = U(row, "initialRandom");
        for (var index = 0; index < ticks.Length; index++) {
            var tick = ticks[index];
            if (memory)
                (run.Player.PositionX, run.Player.PositionY) = (N(tick, "playerX"), N(tick, "playerY"));
            if (unseen) {
                if (index == 5) { run.Player.PositionX = 60; run.Player.PositionY = 49; }
                if (index == 10) { run.Player.PositionX = 70; run.Player.PositionY = 70; }
            }
            run.Processor.AdvanceTick((ulong)index + 1, [run.Player]);
            var actor = tick.GetProperty("actor");
            var expected = Observe(U(tick, "random"), N(tick, "playerLife"), N(tick, "playerLifeMaximum"),
                N(actor.GetProperty("tile"), "x"), N(actor.GetProperty("tile"), "y"), N(actor, "hitPoints"),
                (N(actor, "flags") & MonsterFlagHidden) != 0);
            var target = run.World.CombatTargets.GetValueOrDefault(EntityId);
            var observed = Observe(run.Random.State, run.Player.Life, run.Player.LifeMaximum,
                target?.PositionX ?? -1, target?.PositionY ?? -1, target?.HitPointsQ6 ?? -1, target?.SneakHidden ?? false);
            Assert.True(expected == observed,
                $"{lane} diverges at tick {index} (native mode {N(actor, "mode")}, "
                + $"draws native {Draws(previousRandom, U(tick, "random"))} managed {Draws(previousRandom, run.Random.State)}): "
                + $"native {expected}, managed {observed}; {target?.NativeAiVars}; "
                + $"future=({target?.FuturePositionX},{target?.FuturePositionY}); "
                + $"rhino={target?.RhinoMovementTicks}/{target?.RhinoMovementTurn}, avoidance={target?.AvoidanceMovementTicks}");
            if (lane is "gargoyle-unseen" or "blink" or "blink-retreat-miss")
                Assert.True(N(actor, "direction") == target!.Direction,
                    $"{lane} tick {index}: native direction={N(actor, "direction")}; managed={target.Direction}; {target.NativeAiVars}");
            if (memory) {
                var last = actor.GetProperty("last");
                Assert.Equal(new AuthoritativeCathedralPopulationPoint(N(last, "x"), N(last, "y")),
                    target!.NativeAiVars?.LastSeenEnemy);
                Assert.Equal(N(actor, "activeForTicks"), target.ActiveForTicks);
                Assert.False(target.IsMoving);
            }
            if (unseen) {
                var future = actor.GetProperty("future");
                Assert.True((N(future, "x"), N(future, "y")) == (target!.FuturePositionX, target.FuturePositionY),
                    $"{lane} tick {index}: native future={future}, managed=({target.FuturePositionX},{target.FuturePositionY}); {target.NativeAiVars}");
            }
            previousRandom = U(tick, "random");
        }
    }

    private static string Observe(uint random, int life, int lifeMaximum, int x, int y, int hitPoints, bool hidden)
        => $"rng={random} life={life}/{lifeMaximum} tile=({x},{y}) hp={hitPoints} hidden={hidden}";
}
