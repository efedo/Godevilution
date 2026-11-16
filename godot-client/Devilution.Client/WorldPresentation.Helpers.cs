using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private bool showHelperOverlays;
    private readonly NativeWorldDrawEvidence nativeWorldDrawEvidence = new();
    public bool ShowHelperOverlays { get => showHelperOverlays; set { if (showHelperOverlays == value) return; showHelperOverlays = value; QueueRedraw(); } }
    internal bool HelpersVisible => nativeSceneViewport is null || showHelperOverlays;
    internal void VerifyNativeWorldDraws() => nativeWorldDrawEvidence.ThrowIfFailed();
    internal NativeWorldDrawSummary CaptureNativeWorldDraws() => nativeWorldDrawEvidence.Capture();
    internal bool AllowHelperOverlay(HelperOverlayKind kind)
    {
        if (!HelperOverlayPolicy.ShouldDraw(nativeSceneViewport is not null, showHelperOverlays, kind)) return false;
        if (recordDrawDiagnostics) nativeWorldDrawEvidence.RecordHelper(nativeSceneViewport is not null, currentLevel.Id, kind, snapshot?.Tick ?? 0);
        return true;
    }
    private void RecordWorldDraw(NativeWorldDrawKind kind, Vector2 anchor, bool native, uint entity, Rect2? drawBounds = null)
    {
        if (!recordDrawDiagnostics || nativeSceneViewport is not { } view) return;
        // Only submitted raster/marker bounds count; anchors outside the viewport may still have visible pixels.
        var bounds = drawBounds ?? new Rect2(anchor - new Vector2(16, 16), new Vector2(32, 32));
        if (!IntersectsViewport(bounds, new Vector2(view.ViewportWidth, view.ViewportHeight))) return;
        nativeWorldDrawEvidence.Record(true, currentLevel.Id, kind, native, entity, snapshot?.Tick ?? 0);
    }
}
