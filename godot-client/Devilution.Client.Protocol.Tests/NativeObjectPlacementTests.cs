using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeObjectPlacementTests
{
    [Fact]
    public void KeepsNativeCenterAndInclusiveBottomWhileCullingTheWholeSpillFootprint()
    {
        var frame = new NativeObjectFrame(0, 0, 0, 128, 80, 96, 1);
        Assert.Equal(new NativeScenePixelBounds(152, 21, 128, 80), NativeObjectPlacement.ResolveBounds(200, 100, frame));
        Assert.Equal(new NativeScenePixelBounds(120, 37, 128, 80), NativeObjectPlacement.ResolveBounds(200, 100, frame, 0, -1));
        var edge = NativeObjectPlacement.ResolveBounds(-68, 100, frame);
        Assert.True(edge.IntersectsViewport(1280, 720));
        Assert.False((edge with { Width = 96 }).IntersectsViewport(1280, 720));
        Assert.False((edge with { Y = 720 }).IntersectsViewport(1280, 720));
    }

    [Theory]
    [InlineData(5, 96)] [InlineData(6, 96)] [InlineData(7, 96)] [InlineData(48, 128)]
    public void NativeObjectSpriteUsesTheSameCellCenterAsItsSolidFootprint(int type, int width)
    {
        var viewport = NativeSceneViewport.Create(800, 600, 112, 112, 50, 50);
        var owner = viewport.CellBottomAnchor(50, 50);
        var frame = new NativeObjectFrame(0, 0, 0, width, 80, width, 1);
        var expected = new NativeScenePixelBounds(owner.X - width / 2d, owner.Y - 79, width, 80);
        Assert.Equal(expected, NativeObjectPlacement.ResolveBounds(owner.X, owner.Y, frame));
        if (type == 48) {
            var second = viewport.CellBottomAnchor(50, 49);
            Assert.Equal(expected, NativeObjectPlacement.ResolveBounds(second.X, second.Y, frame, 0, -1));
        }
    }

    [Fact]
    public void RetainsProjectedBrokenBarrelResidueWithoutRelaxingGenericDestructionVisibility()
    {
        var state = new ObjectSnapshot { EntityId = 1, LevelId = 1, NativeObjectId = 57, AnimationFrame = 9,
            Activated = true, Destroyed = false, KeepVisibleAfterActivation = true, MissilePassable = true };
        Assert.True(AuthoritativeObjectPresentationVisibility.IsVisible(state, 1));
        Assert.False(AuthoritativeObjectSelector.HasAuthoritativeInteraction(state));
        state.Destroyed = true;
        Assert.False(AuthoritativeObjectPresentationVisibility.IsVisible(state, 1));
        state.Destroyed = false; state.KeepVisibleAfterActivation = false;
        Assert.False(AuthoritativeObjectPresentationVisibility.IsVisible(state, 1));
    }
}
