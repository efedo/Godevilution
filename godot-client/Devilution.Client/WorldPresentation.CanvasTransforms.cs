using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private sealed partial class RetainedSceneCanvas
    {
        private Vector2 retainedPosition;
        private bool positionInitialized;

        internal void SetRetainedPosition(Vector2 value)
        {
            // Node2D.set_position notifies the whole canvas subtree even when the value is unchanged.
            if (positionInitialized && retainedPosition == value) return;
            retainedPosition = value;
            positionInitialized = true;
            Position = value;
        }
    }

    /** The part of the scene behind a see-through wall, kept where the scrolled scene shows it. */
    private sealed class RetainedBackdrop
    {
        private Rect2 scene;
        private Vector2 offset;
        private bool placed;

        internal void Fit(Rect2 bounds) { scene = bounds; placed = false; }

        // Godot reads BackBufferCopy.Rect in screen space and ignores every canvas transform above it.
        internal bool Place(Vector2 scroll, out Rect2 screen)
        {
            screen = new(scene.Position.X + scroll.X, scene.Position.Y + scroll.Y, scene.Size.X, scene.Size.Y);
            if (placed && offset == scroll) return false;
            offset = scroll;
            return placed = true;
        }
    }
}
