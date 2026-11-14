using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeDungeonLightPositionTests
{
    [Theory]
    [InlineData(32,0,0.5,-0.5)] [InlineData(-32,0,-0.5,0.5)]
    [InlineData(0,16,0.5,0.5)] [InlineData(0,-16,-0.5,-0.5)]
    [InlineData(16,8,0.5,0)] [InlineData(-16,8,0,0.5)]
    [InlineData(16,-8,0,-0.5)] [InlineData(-16,-8,-0.5,0)]
    public void NativeIsometricPixelOffsetsInvertIntoAllEightWorldDirections(int pixelX, int pixelY, double x, double y)
    {
        var projectile = Moving(); projectile.TraveledX = pixelX << 16; projectile.TraveledY = pixelY << 16;
        Assert.Equal(new ClientPresentationPosition(30 + x, 30 + y),
            AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 100));
    }

    [Fact]
    public void FractionalProgressIsBoundedByOneNativeTickTheMissileLifetimeAndSnapshotEpoch()
    {
        var projectile = Moving(); projectile.VelocityX = 32 << 16; projectile.VelocityY = 0; projectile.RemainingTicks = 3;
        Assert.Equal(new ClientPresentationPosition(30.25, 29.75), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 100.5));
        var scene = new Snapshot { LevelGeometry = { new LevelGeometrySnapshot { Width = 64, Height = 64 } } };
        Assert.Equal(new ClientPresentationPosition(30.5, 29.5), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 10000, scene));
        Assert.Equal(new ClientPresentationPosition(30.484375, 29.515625), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 10000));
        Assert.Equal(new ClientPresentationPosition(30, 30), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 99));
        Assert.Equal(new ClientPresentationPosition(30, 30), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, double.NaN));
    }

    [Fact]
    public void ImpactDelayedAndStationaryLightsStayAtTheirNativeTile()
    {
        var projectile = Moving(); projectile.PositionX = 40; projectile.PositionY = 41;
        projectile.Phase = 1;
        Assert.Equal(new ClientPresentationPosition(40, 41), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 101));
        projectile.Phase = 0; projectile.ActivationDelayTicks = 1;
        Assert.Equal(new ClientPresentationPosition(40, 41), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 101));
        projectile.ActivationDelayTicks = 0; projectile.VelocityX = 0;
        Assert.Equal(new ClientPresentationPosition(40, 41), AuthoritativeProjectilePositionProjection.ResolvePresentation(projectile, 100, 101));
    }

    private static ProjectileSnapshot Moving() => new() { StartX = 30, StartY = 30, PositionX = 30, PositionY = 30,
        NativeMissileId = "Firebolt", VelocityX = 1 << 16, RemainingTicks = 20, NativeAnimation = new() { LightRadius = 8 } };
}
