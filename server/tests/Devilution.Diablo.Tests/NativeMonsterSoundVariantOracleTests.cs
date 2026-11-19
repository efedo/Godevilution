using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterSoundVariantOracleTests
{
    private static readonly Lazy<JsonDocument> Corpus = new(() => ReadCorpus(
        "GODEVILUTION_MONSTER_SOUND_VARIANT_ORACLE_DIRECTORY", "native-monster-sound-variants.json",
        "godevilution-monster-sound-variants", "prepared-original-diablo-live-rally-and-rhino-charge",
        ["fallen-rally", "horned-charge", "horned-charge-flash", "magma-second-strike"]));

    [Theory(Explicit = true)]
    [InlineData("fallen-rally")]
    [InlineData("horned-charge")]
    [InlineData("horned-charge-flash")]
    [InlineData("magma-second-strike")]
    public void TraceMatchesNativeWithOrWithoutAnAudioConsumer(string name)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(value => S(value, "name") == name);
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(N(Corpus.Value.RootElement, "tickCount"), ticks.Length);
        foreach (var audio in new[] { false, true }) {
            var flash = name == "horned-charge-flash"
                ? AuthoritativeSpellCatalog.LoadTsv("spells.tsv", ReadShipped("spells.tsv")).Definitions
                    .Single(spell => spell.ProjectileBehavior == AuthoritativeProjectileBehavior.Flash)
                : null;
            var run = Arena.Create(row, extraSpell: flash);
            var target = run.World.CombatTargets[EntityId];
            var magma = name == "magma-second-strike";
            if (name == "fallen-rally") target.RestoreFallenAnimation(10, 2); // Last standing frame.
            if (magma) target.RestoreNativeMeleeCursor(new(2, 0));
            if (flash is not null) {
                var layer = new AuthoritativeProjectile(900, run.Player.EntityId, 0, flash.SpellId,
                    run.Player.LevelId, 80, 80, 80, 80, 3, AuthoritativeDamageType.Magic, 0, 18) {
                    Behavior = AuthoritativeProjectileBehavior.FlashTop,
                };
                run.World.Projectiles.Add(layer.EntityId, layer);
            }
            if (audio) run.World.EnableNativeAudio();
            var cues = new List<DiabloNativeAudioCue>();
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
                Assert.Equal((N(native, "playerX"), N(native, "playerY")), (run.Player.PositionX, run.Player.PositionY));
                Assert.Equal(N(native, "missileCount"), run.World.Projectiles.Count);
                cues.AddRange(run.World.DrainNativeAudio(run.Player.EntityId));
            }
            if (flash is not null) {
                Assert.Equal(N(row, "initialPlayerLife"), run.Player.Life);
                Assert.Contains(ticks, tick => N(tick, "playerX") != 60 || N(tick, "playerY") != 50);
                if (audio) Assert.Contains(cues, cue => cue.SoundId.StartsWith("sfx/Warrior69", StringComparison.Ordinal));
            }
            if (audio) {
                var action = magma ? "attack" : "special";
                var prefix = $"monster/{N(row, "nativeType")}/{action}/";
                var cue = Assert.Single(cues, cue => cue.SoundId.StartsWith(prefix, StringComparison.Ordinal)
                    && (!magma || cue.Tick == 7));
                var seed = U(ticks[checked((int)cue.Tick - 1)], "random");
                var choice = (Math.Abs(unchecked((int)seed)) >> 16) % 2 + 1;
                Assert.Equal(prefix + choice, cue.SoundId);
            }
        }
    }
}
