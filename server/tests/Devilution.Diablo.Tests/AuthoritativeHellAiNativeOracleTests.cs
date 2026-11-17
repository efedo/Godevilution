using System.Text.Json;
using Xunit;
using Devilution.Tests;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

/** Free-running native L13-L16 AI and its missiles: one production-admitted actor against a passive Warrior. */
[Trait("Category", "Slow")]
public sealed class AuthoritativeHellAiNativeOracleTests
{
    private const string Policy = "prepared-original-diablo-hell-ai-free-run";
    private static readonly string[] LaneNames =
        ["xacid", "storml", "mael", "guard", "vtexlrd", "balrog", "nsnake", "rsnake", "bsnake", "gsnake", "nblack", "rtblack", "btblack", "rblack", "succubus", "snowwich", "hlspwn", "solbrnr", "counslr", "magistr", "cabalist", "advocate", "unique-76", "unique-78", "unique-81", "unique-82", "unique-83", "unique-84", "unique-85", "unique-86", "unique-87", "unique-88", "unique-89", "unique-90", "unique-91", "unique-92", "unique-93", "unique-94", "unique-95", "unique-96", "unique-97", "counselor-adjacent", "counselor-wounded", "counselor-blocked", "magistrate-adjacent", "magistrate-wounded", "magistrate-blocked", "cabalist-adjacent", "cabalist-wounded", "cabalist-blocked", "advocate-adjacent", "advocate-wounded", "advocate-blocked", "counselor-unseen", "magistrate-unseen", "cabalist-unseen", "advocate-unseen"];
    private static readonly Lazy<JsonDocument> Corpus = new(() => ReadCorpus("GODEVILUTION_HELL_AI_ORACLE_DIRECTORY",
        "native-hell-ai.json", "godevilution-hell-ai", Policy, LaneNames, maximumBytes: 64 * 1024 * 1024));
    // Native MissileID values of the missiles these families create.
    private static readonly Dictionary<int, string> NativeMissileNames = new() {
        [21] = "MagmaBall", [57] = "Acid", [58] = "AcidSplat", [59] = "AcidPuddle",
        [1] = "Firebolt", [6] = "Fireball", [7] = "LightningControl", [8] = "LightningSegment",
        [11] = "FlashBottom", [12] = "FlashTop", [52] = "ChargedBolt", [9] = "FireboltExplosion", [22] = "ThinLightningControl", [23] = "ThinLightning", [24] = "BloodStar", [25] = "BloodStarExplosion",
        [20] = "Rhino", [48] = "Inferno", [49] = "InfernoControl",
    };

    [Fact]
    public void EveryPublicHellBaseAndNonDialogueUniqueRowHasANativeLane()
    {
        var root = CavesMetadataTestFixture.RepositoryRoot();
        var path = Path.Combine(root, "assets/txtdata/monsters/monstdat.tsv");
        var lines = File.ReadAllLines(path); var columns = lines[0].Split('\t');
        int C(string name) => Array.IndexOf(columns, name);
        foreach (var fields in lines.Skip(1).Take(109).Select(line => line.Split('\t')))
            if (fields[C("availability")] != "Never" && int.Parse(fields[C("minDunLvl")]) <= 16 && int.Parse(fields[C("maxDunLvl")]) >= 13)
                Assert.Contains(fields[C("_monster_id")][3..].ToLowerInvariant(), LaneNames);
        lines = File.ReadAllLines(Path.Combine(root, "assets/txtdata/monsters/unique_monstdat.tsv"));
        columns = lines[0].Split('\t');
        foreach (var (fields, id) in lines.Skip(1).Select((line, id) => (line.Split('\t'), id)))
            if (int.Parse(fields[C("level")]) is >= 13 and <= 16 && fields[C("talkMessage")].Length == 0)
                Assert.Contains($"unique-{id}", LaneNames);
    }

    public static TheoryData<string> Lanes => new(LaneNames);

    [Theory(Explicit = true)]
    [MemberData(nameof(Lanes))]
    public void NativeHellAiMatchesEveryTick(string lane)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(value => S(value, "name") == lane);
        var run = Arena.Create(row, lane.EndsWith("-blocked", StringComparison.Ordinal) ? [50 * 112 + 55] : [], fullyVisible: !lane.EndsWith("-unseen", StringComparison.Ordinal));
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(N(Corpus.Value.RootElement, "tickCount"), ticks.Length);
        var previousRandom = U(row, "initialRandom");
        for (var index = 0; index < ticks.Length; index++) {
            if (lane.EndsWith("-unseen", StringComparison.Ordinal)) {
                if (index == 5) { run.Player.PositionX = 60; run.Player.PositionY = 49; }
                if (index == 10) { run.Player.PositionX = 70; run.Player.PositionY = 70; }
            }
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
            Assert.True(N(actor, "direction") == target.Direction,
                $"{lane} tick {index}: native direction {N(actor, "direction")}, managed {target.Direction}; {target.NativeAiVars}; moving={target.IsMoving} cursor={target.NativeMeleeCursor}");
            Assert.Equal((U(actor, "flags") & MonsterFlagHidden) != 0, target.SneakHidden);
            if (target.NativeAiVars is { } ai) {
                Assert.Equal((N(actor, "goal"), N(actor, "goalVar1"), N(actor, "goalVar2"), N(actor, "goalVar3")),
                    (ai.Goal, ai.GoalVar1, ai.GoalVar2, ai.GoalVar3));
            }
            if (target.NativeMeleeCursor is { } cursor) {
                var animation = run.World.CaptureNativeMonsterAnimation(target, (ulong)index + 1)!;
                Assert.Equal((N(actor, "animCurrentFrame"), N(actor, "animTickCounter")), (animation.Frame, cursor.TickCounter));
                if (target.NativeAi == "Mega" && cursor.RangedMissile is not null)
                    Assert.Equal(N(actor, "var2"), cursor.SpecialHoldTicks);
            }
            var remainingNative = tick.GetProperty("missiles").EnumerateArray().ToList();
            foreach (var p in run.World.Projectiles.Values) {
                p.NativeMonsterMissile!.ValidateShape(p);
                if (p.NativeMonsterMissile.Kind == AuthoritativeNativeMonsterMissileKind.Rhino) {
                    var rhino = tick.GetProperty("missiles").EnumerateArray().Single(value => N(value, "type") == 20);
                    var chargeAnimation = run.World.CaptureNativeMonsterAnimation(target!, (ulong)index + 1)!;
                    Assert.Equal(AuthoritativeMonsterGraphic.Attack, chargeAnimation.Graphic);
                    Assert.Equal(N(rhino, "animationFrame") - 1, chargeAnimation.Frame);
                }
                if (p.NativeMonsterMissile.Kind is AuthoritativeNativeMonsterMissileKind.InfernoControl or AuthoritativeNativeMonsterMissileKind.Rhino) continue;
                var animation = p.CaptureNativeAnimation()!;
                var match = remainingNative.FindIndex(value => NativeMissileNames[N(value, "type")] == ManagedMissileName(p)
                    && N(value.GetProperty("tile"), "x") == p.PositionX && N(value.GetProperty("tile"), "y") == p.PositionY
                    && N(value, "duration") == p.RemainingTicks && N(value, "damage") == p.Damage
                    && N(value.GetProperty("velocity"), "x") == p.VelocityX && N(value.GetProperty("velocity"), "y") == p.VelocityY
                    && N(value.GetProperty("traveled"), "x") == p.TraveledX && N(value.GetProperty("traveled"), "y") == p.TraveledY
                    && N(value, "graphic") == animation.Graphic && N(value, "animationFrame") - 1 == animation.Frame
                    && N(value, "frameTick") == animation.FrameTick);
                Assert.True(match >= 0, $"{lane} tick {index}: unmatched native cursor for {ManagedMissileName(p)} ({p.PositionX},{p.PositionY}) {animation}");
                var native = remainingNative[match];
                remainingNative.RemoveAt(match);
                var dx = p.PositionX - p.StartX; var dy = p.PositionY - p.StartY;
                Assert.Equal((N(native.GetProperty("spriteOffset"), "x"), N(native.GetProperty("spriteOffset"), "y")),
                    (animation.SpriteOffsetX ?? (p.TraveledX >> 16) - (dx - dy) * 32,
                        animation.SpriteOffsetY ?? (p.TraveledY >> 16) - (dx + dy) * 16));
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
    private static string ManagedMissileName(AuthoritativeProjectile projectile) => projectile.NativeMonsterMissile?.Kind switch {
        AuthoritativeNativeMonsterMissileKind.CounselorLightning => "LightningSegment",
        { } kind => kind.ToString(),
        _ => projectile.NativeMissileId ?? projectile.Behavior.ToString(),
    };

    private static string Missile(string name, int x, int y) => $"{name}@({x},{y})";

    private static string Observe(uint random, int life, int lifeMaximum, int x, int y, int hitPoints, IEnumerable<string> missiles)
        => $"rng={random} life={life}/{lifeMaximum} tile=({x},{y}) hp={hitPoints} missiles=[{string.Join(" ", missiles.Order(StringComparer.Ordinal))}]";
}
