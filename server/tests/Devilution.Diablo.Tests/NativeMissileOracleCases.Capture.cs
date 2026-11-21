using System.Text.Json;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeMissileOracleCases
{
    private static readonly Dictionary<string, (Behavior Behavior, string? Id)> ReleaseCases = new(StringComparer.Ordinal) {
        ["Arrow"] = (Behavior.WeaponArrow, null),
        ["Firebolt"] = (Behavior.Firebolt, null),
        ["Fireball"] = (Behavior.Fireball, null),
        ["HolyBolt"] = (Behavior.HolyBolt, null),
        ["ChargedBolt"] = (Behavior.ChargedBolt, null),
        ["BloodStar"] = (Behavior.BloodStar, null),
        ["BoneSpirit"] = (Behavior.BoneSpirit, null),
        ["Elemental"] = (Behavior.Elemental, null),
        ["MagmaBall-first-process"] = (Behavior.MonsterMagic, "MagmaBall"),
    };

    internal static void CompareCapturedProjections(JsonElement root)
    {
        var cases = root.GetProperty("projectionCases").EnumerateArray().ToArray();
        var travel = MovingLightCases.Select(row => $"fireball-travel/{row.TraveledX}/{row.TraveledY}");
        Assert.Equal(ReleaseCases.Keys.Concat(travel).Order(), cases.Select(row => S(row, "name")).Order());
        NativeOracleCaseTable.Run(cases, row => S(row, "name"), CompareCapturedProjection);
    }

    private static void CompareCapturedProjection(JsonElement row)
    {
        var native = row.GetProperty("missile");
        var name = S(row, "name");
        var fireballTravel = name.StartsWith("fireball-travel/", StringComparison.Ordinal);
        var hasMoved = fireballTravel || name == "MagmaBall-first-process";
        var family = fireballTravel ? (Behavior.Fireball, Id: (string?)null) : ReleaseCases[name];
        var p = Projectile(family.Item1, family.Id);
        if (name == "ChargedBolt")
            p.NativePresentationInitialFrame = N(native, "animationFrame") - 1;

        var tile = native.GetProperty("tile");
        if (hasMoved) {
            var traveled = native.GetProperty("traveled");
            StepLightOffsets(p, 1, () => {
                (p.TraveledX, p.TraveledY) = (N(traveled, "x"), N(traveled, "y"));
                (p.PositionX, p.PositionY) = (N(tile, "x"), N(tile, "y"));
            });
        } else {
            (p.PositionX, p.PositionY) = (N(tile, "x"), N(tile, "y"));
        }

        var animation = Assert.IsType<DiabloProjectileAnimationState>(p.CaptureNativeAnimation());
        Assert.Equal((N(native, "graphic"), N(native, "graphicDirection"), N(native, "animationFrame") - 1),
            (animation.Graphic, animation.Direction, animation.Frame));
        Assert.Equal(N(native, "animationLength"), animation.FrameCount);
        Assert.Equal(name == "Arrow" ? 0 : Math.Max(1, N(native, "animationDelay")), animation.TicksPerFrame);
        Assert.Equal(N(native, "lightRadius"), animation.LightRadius);
        if (animation.LightRadius != 0)
            CompareNativeLightOffset(native, p, animation);
        if (hasMoved)
            CompareNativeSpriteOffset(native, p, animation);
    }

    internal static void CompareNativeMissilePresentation(JsonElement native, AuthoritativeProjectile p,
        DiabloProjectileAnimationState animation, bool compareSpriteOffset = false)
    {
        Assert.Equal((N(native, "graphic"), N(native, "animationFrame") - 1, N(native, "frameTick")),
            (animation.Graphic, animation.Frame, animation.FrameTick));
        Assert.Equal(native.GetProperty("draw").GetBoolean(), p.NativeDrawFlag);
        if (compareSpriteOffset)
            CompareNativeSpriteOffset(native, p, animation);
        // The native global light pool may be exhausted in the free-running AI lanes.
        if (N(native, "lightRadius") > 0) {
            Assert.Equal(N(native, "lightRadius"), animation.LightRadius);
            CompareNativeLightOffset(native, p, animation);
        }
    }

    private static void CompareNativeSpriteOffset(JsonElement native, AuthoritativeProjectile p, DiabloProjectileAnimationState animation)
    {
        var sprite = native.GetProperty("spriteOffset");
        var dx = p.PositionX - p.StartX;
        var dy = p.PositionY - p.StartY;
        Assert.Equal((N(sprite, "x"), N(sprite, "y")),
            (animation.SpriteOffsetX ?? (p.TraveledX >> 16) - (dx - dy) * 32,
                animation.SpriteOffsetY ?? (p.TraveledY >> 16) - (dx + dy) * 16));
    }

    private static void CompareNativeLightOffset(JsonElement native, AuthoritativeProjectile p, DiabloProjectileAnimationState animation)
    {
        var offset = native.GetProperty("lightOffset");
        var tile = native.GetProperty("lightTile");
        Assert.Equal((N(offset, "x") + 8 * (N(tile, "x") - p.PositionX), N(offset, "y") + 8 * (N(tile, "y") - p.PositionY)),
            (animation.LightOffsetX, animation.LightOffsetY));
    }
}
