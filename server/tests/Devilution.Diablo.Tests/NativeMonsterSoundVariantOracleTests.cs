using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterSoundVariantOracleTests
{
    private static readonly Lazy<JsonDocument> Corpus = new(() => ReadCorpus(
        "GODEVILUTION_MONSTER_SOUND_VARIANT_ORACLE_DIRECTORY", "native-monster-sound-variants.json",
        "godevilution-monster-sound-variants", "prepared-original-diablo-live-rally-and-rhino-charge",
        ["fallen-rally", "horned-charge"]));

    [Theory(Explicit = true)]
    [InlineData("fallen-rally")]
    [InlineData("horned-charge")]
    public void TraceMatchesNativeWithOrWithoutAnAudioConsumer(string name)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(value => S(value, "name") == name);
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(N(Corpus.Value.RootElement, "tickCount"), ticks.Length);
        foreach (var audio in new[] { false, true }) {
            var run = Arena.Create(row);
            var target = run.World.CombatTargets[EntityId];
            var fallen = name == "fallen-rally";
            if (fallen) target.RestoreFallenAnimation(10, 2); // Native fixture starts on the final standing frame.
            if (audio) run.World.EnableNativeAudio();
            var specialCues = new List<DiabloNativeAudioCue>();
            for (var index = 0; index < ticks.Length; ++index) {
                var at = (ulong)index + 1;
                using var sound = run.World.NativeAudio?.Begin(at, [run.Player]);
                run.Processor.AdvanceTick(at, [run.Player]);
                var native = ticks[index];
                var actor = native.GetProperty("actor");
                var tile = actor.GetProperty("tile");
                Assert.True(U(native, "random") == run.Random.State,
                    $"{name} at tick {index}: expected RNG {U(native, "random")}, got {run.Random.State}");
                Assert.Equal((N(tile, "x"), N(tile, "y")), (target.PositionX, target.PositionY));
                Assert.Equal(N(native, "playerLife"), run.Player.Life);
                Assert.Equal(N(native, "missileCount"), run.World.Projectiles.Count);
                specialCues.AddRange(run.World.DrainNativeAudio(run.Player.EntityId)
                    .Where(cue => cue.SoundId.StartsWith($"monster/{N(row, "nativeType")}/special/", StringComparison.Ordinal)));
            }
            if (audio) {
                var cue = Assert.Single(specialCues);
                var seed = U(ticks[checked((int)cue.Tick - 1)], "random");
                var choice = (Math.Abs(unchecked((int)seed)) >> 16) % 2 + 1;
                Assert.Equal($"monster/{N(row, "nativeType")}/special/{choice}", cue.SoundId);
            }
        }
    }
}
