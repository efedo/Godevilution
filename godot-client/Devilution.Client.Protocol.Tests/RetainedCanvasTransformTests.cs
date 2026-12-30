using Godot;
using Xunit;

namespace Devilution.Client
{
    public partial class WorldPresentation
    {
        // The linked production guard runs without loading the Godot native runtime.
        private sealed partial class RetainedSceneCanvas : CanvasItem
        {
            internal int Assignments;
            private Vector2 position;
            internal Vector2 Position { get => position; set { position = value; Assignments++; } }
        }

        internal static (int Assignments, long Allocated, Vector2 Position) ExerciseCanvasTransforms()
        {
            var canvas = new RetainedSceneCanvas();
            canvas.SetRetainedPosition(new(0, 0));
            Action<int> idleFrame = _ => canvas.SetRetainedPosition(new(0, 0));
            Protocol.Tests.HotPathAllocation.Warm(idleFrame);
            var measured = Protocol.Tests.HotPathAllocation.Measure(idleFrame, 4096);
            canvas.SetRetainedPosition(new(12.5f, -4));
            canvas.SetRetainedPosition(new(12.5f, -4));
            canvas.SetRetainedPosition(new(0, 0));
            return (canvas.Assignments, measured.Bytes, canvas.Position);
        }

        internal static Rect2?[] PlaceBackdrop(Rect2[] fits, params (int Fit, Vector2 Scroll)[] frames)
        {
            var backdrop = new RetainedBackdrop();
            var fitted = -1;
            return frames.Select(frame => {
                if (fitted != frame.Fit) backdrop.Fit(fits[fitted = frame.Fit]);
                return backdrop.Place(frame.Scroll, out var screen) ? screen : (Rect2?)null;
            }).ToArray();
        }
    }
}

namespace Devilution.Client.Protocol.Tests
{
    [Collection(AllocationMeasurementCollection.Name)]
    public sealed class RetainedCanvasTransformTests
    {
        [Fact]
        public void IdleFramesSkipNativeTransformNotificationsAndMovingFramesKeepExactPositions()
        {
            var result = WorldPresentation.ExerciseCanvasTransforms();
            Assert.Equal(3, result.Assignments);
            Assert.Equal(0, result.Allocated);
            Assert.Equal(new Vector2(0, 0), result.Position);
        }

        [Fact]
        public void TheBackdropOfASeeThroughWallFollowsTheCamera()
        {
            // Scene coordinates copied the wrong patch once the camera moved, so walls showed black instead of the room.
            var placed = WorldPresentation.PlaceBackdrop([new(3000, 500, 66, 98), new(3000, 532, 66, 34)],
                (0, new(0, 0)), (0, new(0, 0)), (0, new(-2900, -400)), (0, new(-2900, -400)), (1, new(-2900, -400)));
            Assert.Equal([new Rect2(3000, 500, 66, 98), null, new Rect2(100, 100, 66, 98), null, new Rect2(100, 132, 66, 34)], placed);
        }
    }
}
