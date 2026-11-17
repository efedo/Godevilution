using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMissileSpriteOffsetTests
{
    [Theory] [InlineData(42, 40, 0, 0, 42, 40)]
    [InlineData(44, 41, -27, -61, 41.671875, 39.515625)]
    public void ImpactUsesNativeOffsetRelativeToItsPublishedCell(int x, int y, int offsetX, int offsetY, double expectedX, double expectedY)
    {
        var p = new ProjectileSnapshot {
            Phase = 1, PositionX = x, PositionY = y, StartX = 40, StartY = 40,
            TraveledX = 101 << 16, TraveledY = 51 << 16, RemainingTicks = 8,
            NativeAnimation = new() { SpriteOffsetX = offsetX, SpriteOffsetY = offsetY },
        };
        Assert.Equal(new ClientPresentationPosition(expectedX, expectedY), AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 10, 10));
        Assert.Equal(new ClientPresentationPosition(expectedX, expectedY), AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 10, 100));
        // Native UpdateMissileRendererData retains position.tile when the velocity is zero.
        Assert.Equal((x, y), NativeMissilePresentation.RenderCell(p, NativeMissilePresentation.Position(p, 10, 100)));
    }

    [Fact]
    public void DisabledMovementKeepsTheAuthoritativeSortCellDespiteRetainedTravelAndVelocity()
    {
        var p = new ProjectileSnapshot { NativeMissileId = "Lightning", PositionX = 44, PositionY = 41,
            StartX = 40, StartY = 40, TraveledX = 101 << 16, TraveledY = 51 << 16,
            VelocityX = 16 << 16, RemainingTicks = 8 };
        var point = NativeMissilePresentation.Position(p, 10, 100);
        Assert.Equal(new ClientPresentationPosition(43.171875, 40.015625), point);
        Assert.Equal((44, 41), NativeMissilePresentation.RenderCell(p, point));
    }

    [Fact]
    public void AnOlderCursorWithoutOffsetsKeepsTheOriginalTravelPlacement()
    {
        var p = new ProjectileSnapshot { Phase = 1, PositionX = 44, PositionY = 41,
            StartX = 40, StartY = 40, TraveledX = 101 << 16, TraveledY = 51 << 16, NativeAnimation = new() };
        Assert.Equal(new ClientPresentationPosition(43.171875, 40.015625), AuthoritativeProjectilePositionProjection.ResolvePresentation(p, 10, 100));
    }
}
