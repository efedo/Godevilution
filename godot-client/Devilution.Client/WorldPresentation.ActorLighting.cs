using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    /** One retained canvas per actor permits different native shading in the same render cell. Slots are reused. */
    private sealed class RetainedActorSlot
    {
        internal readonly RetainedSceneCanvas Canvas;
        internal NativeSceneActorCommand? Actor;
        private bool? unlit;
        private bool infrared;
        private int? bias;
        private Vector2? lightPosition;
        private bool smoothActor;
        private RetainedSceneCanvas? outlineCanvas;
        private readonly WorldPresentation owner;

        internal RetainedActorSlot(WorldPresentation owner, int x, int y)
        {
            this.owner = owner;
            Canvas = owner.NewRetainedCanvas(Draw);
            SetRetainedLightCell(Canvas, x, y);
            Canvas.SetInstanceShaderParameter(SpriteLightParameter, true);
        }

        private void Draw()
        {
            owner.drawingInfraredActor = infrared && owner.nativePaletteActive;
            try { Actor?.Draw(); }
            finally { owner.drawingInfraredActor = false; }
        }

        internal bool Refresh(byte light)
        {
            var shade = Actor is { } actor ? owner.ResolveActorShade(actor, light) : default;
            Canvas.Visible = Actor is not null && ActorVisible(Actor) && shade.Visible;
            if (!Canvas.Visible) return false;
            if (unlit != shade.FullBright) { Canvas.SetInstanceShaderParameter(UnlitParameter, shade.FullBright); unlit = shade.FullBright; }
            if (infrared != shade.Infrared) { Canvas.SetInstanceShaderParameter(InfravisionParameter, shade.Infrared); infrared = shade.Infrared; }
            if (bias != shade.Bias) { Canvas.SetInstanceShaderParameter(LightBiasParameter, shade.Bias); bias = shade.Bias; }
            if (owner.SmoothLighting && Actor is { } moving) {
                if (!smoothActor) { Canvas.SetInstanceShaderParameter(LightActorParameter, true); smoothActor = true; }
                var position = new Vector2((float)moving.Position.X, (float)moving.Position.Y);
                if (lightPosition != position) { Canvas.SetInstanceShaderParameter(LightPositionParameter, position); lightPosition = position; }
            }
            Canvas.QueueRedraw();
            // Queued after the actor: deferred redraws run in order, so the outline sees this frame's sprite.
            RefreshUnlit();
            return true;
        }

        private void RefreshUnlit()
        {
            var visible = Actor?.ShowUnlit?.Invoke() == true;
            if (visible && outlineCanvas is null) {
                outlineCanvas = owner.NewRetainedCanvas(() => Actor?.DrawUnlitBefore?.Invoke());
                outlineCanvas.ShowBehindParent = true;
                // The mask comes from indexed art, but its tint is already the full palette color.
                outlineCanvas.UseParentMaterial = false;
                Canvas.AddChild(outlineCanvas);
            }
            if (outlineCanvas is null) return;
            outlineCanvas.Visible = visible;
            if (visible) outlineCanvas.QueueRedraw();
        }
    }
}
