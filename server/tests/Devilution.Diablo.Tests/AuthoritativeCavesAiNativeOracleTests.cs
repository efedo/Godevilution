using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

/** Free-running native L9-L12 AI and its missiles: one production-admitted actor against a passive Warrior. */
public sealed class AuthoritativeCavesAiNativeOracleTests
{
    private const string Policy = "prepared-original-diablo-caves-ai-free-run";
    private static readonly string[] LaneNames =
        ["storm", "red-storm", "storm-lord", "maelstrom", "mega", "guardian", "vortex-lord", "balrog",
            "snake", "red-snake", "black-snake", "gold-snake", "succubus", "snow-witch", "hell-spawn", "soul-burner",
            "black-knight", "mega-adjacent", "snake-adjacent", "blightfire", "doomgrin", "madburner", "bonesaw", "festerskull"];
    private static readonly Lazy<JsonDocument> Corpus = new(() => ReadCorpus("GODEVILUTION_CAVES_AI_ORACLE_DIRECTORY",
        "native-caves-ai.json", "godevilution-caves-ai", Policy, LaneNames));
    // Native MissileID values of the missiles these families create.
    private static readonly Dictionary<int, string> NativeMissileNames = new() {
        [8] = "LightningSegment", [22] = "ThinLightningControl", [23] = "ThinLightning", [24] = "BloodStar", [25] = "BloodStarExplosion",
        [20] = "Rhino", [48] = "Inferno", [49] = "InfernoControl",
    };

    public static TheoryData<string> Lanes => new(LaneNames);

    [Theory(Explicit = true)]
    [MemberData(nameof(Lanes))]
    public void NativeCavesAiMatchesEveryTick(string lane)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(value => S(value, "name") == lane);
        var run = Arena.Create(row);
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(N(Corpus.Value.RootElement, "tickCount"), ticks.Length);
        var previousRandom = U(row, "initialRandom");
        for (var index = 0; index < ticks.Length; index++) {
            run.Processor.AdvanceTick((ulong)index + 1, [run.Player]);
            var tick = ticks[index];
            var actor = tick.GetProperty("actor");
            var nativeMissiles = tick.GetProperty("missiles").EnumerateArray()
                .Select(missile => Missile(NativeMissileNames.GetValueOrDefault(N(missile, "type"), $"#{N(missile, "type")}"),
                    N(missile.GetProperty("tile"), "x"), N(missile.GetProperty("tile"), "y"))
                    + $" damage={N(missile, "damage")} duration={N(missile, "duration")}"
                    + $" velocity=({N(missile.GetProperty("velocity"), "x")},{N(missile.GetProperty("velocity"), "y")})"
                    + $" traveled=({N(missile.GetProperty("traveled"), "x")},{N(missile.GetProperty("traveled"), "y")})");
            var expected = Observe(U(tick, "random"), N(tick, "playerLife"), N(tick, "playerLifeMaximum"),
                N(actor.GetProperty("tile"), "x"), N(actor.GetProperty("tile"), "y"), N(actor, "hitPoints"), nativeMissiles);
            var target = run.World.CombatTargets.GetValueOrDefault(EntityId);
            var managedMissiles = run.World.Projectiles.Values
                .Select(projectile => Missile(ManagedMissileName(projectile), projectile.PositionX, projectile.PositionY)
                    + $" damage={projectile.Damage} duration={projectile.RemainingTicks}"
                    + $" velocity=({projectile.VelocityX},{projectile.VelocityY}) traveled=({projectile.TraveledX},{projectile.TraveledY})");
            var observed = Observe(run.Random.State, run.Player.Life, run.Player.LifeMaximum,
                target?.PositionX ?? -1, target?.PositionY ?? -1, target?.HitPointsQ6 ?? -1, managedMissiles);
            Assert.True(expected == observed,
                $"{lane} diverges at tick {index} (native mode {N(actor, "mode")} var1 {N(actor, "var1")} "
                + $"var2 {N(actor, "var2")} goal {N(actor, "goal")}/{N(actor, "goalVar1")}/{N(actor, "goalVar2")}; "
                + $"managed {target?.NativeAiVars} cursor {target?.NativeMeleeCursor} moving {target?.IsMoving}; "
                + $"draws native {Draws(previousRandom, U(tick, "random"))} managed {Draws(previousRandom, run.Random.State)}): "
                + $"native {expected}, managed {observed}");
            Assert.NotNull(target);
            Assert.Equal(N(actor, "direction"), target.Direction);
            if (target.NativeAiVars is { } ai) {
                Assert.Equal((N(actor, "goal"), N(actor, "goalVar1"), N(actor, "goalVar2"), N(actor, "goalVar3")),
                    (ai.Goal, ai.GoalVar1, ai.GoalVar2, ai.GoalVar3));
            }
            if (target.NativeMeleeCursor is { } cursor) {
                Assert.Equal((N(actor, "animCurrentFrame"), N(actor, "animTickCounter")), (cursor.FrameIndex, cursor.TickCounter));
                if (target.NativeAi == "Mega" && cursor.RangedMissile is not null)
                    Assert.Equal(N(actor, "var2"), cursor.SpecialHoldTicks);
            }
            foreach (var p in run.World.Projectiles.Values) {
                p.NativeMonsterMissile!.ValidateShape(p);
                if (p.NativeMonsterMissile.Kind == AuthoritativeNativeMonsterMissileKind.Rhino) {
                    var rhino = tick.GetProperty("missiles").EnumerateArray().Single(value => N(value, "type") == 20);
                    var chargeAnimation = run.World.CaptureNativeMonsterAnimation(target!, (ulong)index + 1)!;
                    Assert.Equal(AuthoritativeMonsterGraphic.Attack, chargeAnimation.Graphic);
                    Assert.Equal(N(rhino, "animationFrame") - 1, chargeAnimation.Frame);
                }
                if (p.NativeMonsterMissile.Kind is AuthoritativeNativeMonsterMissileKind.InfernoControl or AuthoritativeNativeMonsterMissileKind.Rhino) continue;
                var native = tick.GetProperty("missiles").EnumerateArray().First(value =>
                    NativeMissileNames[N(value, "type")] == p.NativeMonsterMissile.Kind.ToString()
                    && N(value.GetProperty("tile"), "x") == p.PositionX && N(value.GetProperty("tile"), "y") == p.PositionY
                    && N(value, "duration") == p.RemainingTicks && N(value, "damage") == p.Damage);
                var animation = p.CaptureNativeAnimation()!;
                Assert.Equal((N(native, "graphic"), N(native, "animationFrame") - 1, N(native, "frameTick")),
                    (animation.Graphic, animation.Frame, animation.FrameTick));
                Assert.Equal(native.GetProperty("draw").GetBoolean(), p.NativeDrawFlag);
                // The native global light pool may be exhausted; compare every allocated light's semantic radius/offset.
                if (N(native, "lightRadius") > 0) {
                    Assert.Equal(N(native, "lightRadius"), animation.LightRadius);
                    Assert.Equal((N(native.GetProperty("lightOffset"), "x") + 8 * (N(native.GetProperty("lightTile"), "x") - p.PositionX),
                        N(native.GetProperty("lightOffset"), "y") + 8 * (N(native.GetProperty("lightTile"), "y") - p.PositionY)),
                        (animation.LightOffsetX, animation.LightOffsetY));
                }
            }
            previousRandom = U(tick, "random");
        }
    }

    /** The native missile a managed projectile stands for. */
    private static string ManagedMissileName(AuthoritativeProjectile projectile) => projectile.NativeMonsterMissile?.Kind.ToString() ?? projectile.Behavior switch {
        AuthoritativeProjectileBehavior.Acid => "Acid",
        AuthoritativeProjectileBehavior.AcidSplat => "AcidSplat",
        AuthoritativeProjectileBehavior.AcidPuddle => "AcidPuddle",
        _ => projectile.NativeMissileId ?? projectile.Behavior.ToString(),
    };

    private static string Missile(string name, int x, int y) => $"{name}@({x},{y})";

    private static string Observe(uint random, int life, int lifeMaximum, int x, int y, int hitPoints, IEnumerable<string> missiles)
        => $"rng={random} life={life}/{lifeMaximum} tile=({x},{y}) hp={hitPoints} missiles=[{string.Join(" ", missiles.Order(StringComparer.Ordinal))}]";
}
