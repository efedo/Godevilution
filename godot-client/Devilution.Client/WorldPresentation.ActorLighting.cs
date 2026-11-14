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
        private int? bias;

        internal RetainedActorSlot(WorldPresentation owner, int x, int y)
        {
            Canvas = owner.NewRetainedCanvas(Draw);
            SetRetainedLightCell(Canvas, x, y);
        }

        private void Draw() => Actor?.Draw();

        internal bool Refresh(byte light)
        {
            var shade = Actor?.Lighting.Resolve(light) ?? default;
            Canvas.Visible = Actor is not null && ActorVisible(Actor) && shade.Visible;
            if (!Canvas.Visible) return false;
            if (unlit != shade.FullBright) { Canvas.SetInstanceShaderParameter(UnlitParameter, shade.FullBright); unlit = shade.FullBright; }
            if (bias != shade.Bias) { Canvas.SetInstanceShaderParameter(LightBiasParameter, shade.Bias); bias = shade.Bias; }
            Canvas.QueueRedraw();
            return true;
        }
    }
}
