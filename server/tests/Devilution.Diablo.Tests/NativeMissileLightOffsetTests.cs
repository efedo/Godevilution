using System.Text.Json;
using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Diablo.Tests;

public sealed class NativeMissileLightOffsetTests
{
    // Literal native UpdateMissilePos / screenToMissile / screenToLight cases, including signed truncation at tile boundaries.
    [Theory]
    [InlineData(8 << 16, 0, 1, -1)] [InlineData(31 << 16, 0, 3, -3)]
    [InlineData(32 << 16, 0, -4, 4)] [InlineData(33 << 16, 0, -4, 4)]
    [InlineData(-32 << 16, 0, 4, -4)] [InlineData(0, 16 << 16, -4, -4)]
    [InlineData(0, -16 << 16, 4, 4)] [InlineData(0, 15 << 16, 3, 3)]
    [InlineData(0, -15 << 16, -3, -3)] [InlineData(100 << 16, 7 << 16, -2, -2)]
    [InlineData(-1, (-3 << 16) - 1, -1, 0)] [InlineData(65535, 0, 0, 0)]
    public void MovingLightUsesNativeIntegerSubtileOffsets(int traveledX, int traveledY, int x, int y)
    {
        var p = Create(Behavior.Fireball);
        Step(p, 1, () => { p.TraveledX = traveledX; p.TraveledY = traveledY; });
        Assert.Equal((x, y), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.LightningSegment, null)] [InlineData(Behavior.MonsterMagic, "Lightning")]
    [InlineData(Behavior.InfernoSegment, null)] [InlineData(Behavior.GuardianController, null)]
    [InlineData(Behavior.FireWallSegment, null)] [InlineData(Behavior.MonsterMagic, "MagmaBallExplosion")]
    public void StationaryLightNeverInheritsTheSpritesParentOffset(Behavior behavior, string? id)
    {
        var p = Create(behavior, id); if (id == "MagmaBallExplosion") p.Phase = AuthoritativeProjectilePhase.Impact;
        p.TraveledX = 8 << 16; p.TraveledY = 3 << 16;
        Assert.Equal((0, 0), Offset(p));
        Step(p, 1); Assert.Equal((0, 0), Offset(p));
        Step(p, 2); Assert.Equal((0, 0), Offset(p));
    }
    [Fact]
    public void AddLightStartsAtZeroEvenAfterMagmaBallsInitialTravelAndNewExplosionResetsIt()
    {
        var magma = Create(Behavior.MonsterMagic, "MagmaBall"); magma.TraveledX = 8 << 16;
        Assert.Equal((0, 0), Offset(magma)); // AddMagmaBall calls UpdateMissilePos before allocating its light.
        Step(magma, 1); Assert.Equal((1, -1), Offset(magma));
        var bolt = Create(Behavior.Firebolt);
        Step(bolt, 1, () => bolt.TraveledX = 24 << 16); Assert.Equal((3, -3), Offset(bolt));
        Step(bolt, 2, () => bolt.Phase = AuthoritativeProjectilePhase.Impact);
        Assert.Equal((0, 0), Offset(bolt)); Assert.Equal(9, bolt.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void ElementalArrowAndChargedBoltImpactKeepTheirLastLightOffsetIndependentlyOfSpritePlacement()
    {
        var arrow = Create(Behavior.WeaponArrow, "FireArrow");
        var charged = Create(Behavior.ChargedBolt);
        foreach (var p in new[] { arrow, charged }) {
            Step(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((1, -1), Offset(p));
            Step(p, 2, () => { p.TraveledX = 24 << 16; p.Phase = AuthoritativeProjectilePhase.Impact; p.VelocityX = p.VelocityY = 0; });
            Assert.Equal((3, -3), Offset(p));
            Step(p, 3); Assert.Equal((3, -3), Offset(p)); // ChangeLight changes radius/tile, not its retained offset.
        }
    }
    [Fact]
    public void FlameWavesFirstLightIsAllocatedAfterMovementThenLaterMovesUpdateItsOffset()
    {
        var p = Create(Behavior.FlameWaveSegment);
        Step(p, 1, () => p.TraveledX = 8 << 16); Assert.Equal((0, 0), Offset(p));
        Step(p, 2, () => p.TraveledX = 16 << 16); Assert.Equal((2, -2), Offset(p));
        Step(p, 3, () => p.TraveledX = 32 << 16); Assert.Equal((-4, 4), Offset(p));
        var before = p.CaptureNativeAnimation();
        for (var i = 0; i < 10; i++) Assert.Equal(before, p.CaptureNativeAnimation());
    }
    [Theory]
    [InlineData(Behavior.Acid)] [InlineData(Behavior.AcidPuddle)] [InlineData(Behavior.NovaBall)] [InlineData(Behavior.WeaponArrow)]
    public void MissilesWithoutNativeLightsNeverAcquireAnOffsetFromTheirSprite(Behavior behavior)
    {
        var p = Create(behavior); Step(p, 1, () => p.TraveledX = 24 << 16);
        Assert.Equal((0, 0), Offset(p)); Assert.Equal(0, p.CaptureNativeAnimation()!.LightRadius);
    }
    [Fact]
    public void AProcessWithoutMovementDoesNotInferALightOffsetFromRetainedSpriteTravel()
    {
        var p = Create(Behavior.Fireball); p.TraveledX = 24 << 16;
        Assert.Equal((0, 0), Offset(p));
        p.NativePresentation!.BeforeProcess(p); p.NativePresentation.AfterProcess(p, 1);
        Assert.Equal((0, 0), Offset(p));
        Step(p, 2); Assert.Equal((3, -3), Offset(p));
    }
    [Theory]
    [InlineData(Behavior.Elemental)] [InlineData(Behavior.BoneSpirit)]
    public void RetargetRebasingKeepsTheLastNativeMovementLightOffset(Behavior behavior)
    {
        var p = Create(behavior); p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p);
        p.TraveledX = 24 << 16; p.NativePresentation.ObserveMovement();
        p.NativePresentation.PreserveLightOffset(p); p.TraveledX = p.TraveledY = 0; p.PathIndex++;
        p.NativePresentation.AfterProcess(p, 1); Assert.Equal((3, -3), Offset(p));
    }
    private static AuthoritativeProjectile Create(Behavior behavior, string? id = null)
        => NativeMissileAnimationProjectionTests.Projectile(behavior, id);
    private static (int X, int Y) Offset(AuthoritativeProjectile p)
    {
        var a = p.CaptureNativeAnimation()!; return (a.LightOffsetX, a.LightOffsetY);
    }
    private static void Step(AuthoritativeProjectile p, ulong tick, Action? change = null)
    {
        p.CaptureNativeAnimation(); p.NativePresentation!.BeforeProcess(p); p.RemainingTicks--; change?.Invoke();
        p.NativePresentation.ObserveMovement();
        var before = JsonSerializer.Serialize(p); p.NativePresentation.AfterProcess(p, tick);
        Assert.Equal(before, JsonSerializer.Serialize(p));
    }
}
