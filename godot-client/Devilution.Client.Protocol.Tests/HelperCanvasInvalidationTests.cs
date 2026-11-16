using Godot;
using Xunit;

namespace Devilution.Client
{
    public partial class WorldPresentation
    {
        private readonly List<HelperTestCell> retainedVisibleCells = [];
        private RetainedSceneCanvas? retainedPreview;
        private sealed record HelperTestCell(List<RetainedActorSlot> ActorSlots);
        private int helperWorldRedraws;
        private void QueueRedraw() => helperWorldRedraws++;

        internal void VerifyHelperCanvasInvalidation()
        {
            var diamond = false;
            retainedPreview = NewRetainedCanvas(() => diamond = ShowHelperOverlays);
            var a = new RetainedActorSlot(this, 1, 1); var b = new RetainedActorSlot(this, 1, 2);
            retainedVisibleCells.Add(new([a, b]));
            ShowHelperOverlays = true;
            retainedPreview.DrawAction(); Assert.True(diamond);
            Assert.Equal((1, 1, 1, 1), (helperWorldRedraws, retainedPreview.RedrawRequests, a.Canvas.RedrawRequests, b.Canvas.RedrawRequests));
            ShowHelperOverlays = true;
            Assert.Equal(1, retainedPreview.RedrawRequests);
            ShowHelperOverlays = false;
            retainedPreview.DrawAction(); Assert.False(diamond);
            Assert.Equal((2, 2, 2, 2), (helperWorldRedraws, retainedPreview.RedrawRequests, a.Canvas.RedrawRequests, b.Canvas.RedrawRequests));
        }
    }
}

namespace Devilution.Client.Protocol.Tests
{
    public sealed class HelperCanvasInvalidationTests
    {
        [Fact]
        public void ToggleClearsTheCachedDiamondAndInvalidatesAllActorHelpersWithoutTargetOrViewportChanges()
            => new WorldPresentation().VerifyHelperCanvasInvalidation();
    }
}
