namespace Devilution.Client;

/** Containers clamp requested sizes to their content minimum; align using the resulting width. */
internal static class HudViewportLayout
{
    internal static float SidePanelX(float viewportWidth, float actualWidth) => Math.Max(12, viewportWidth - actualWidth - 12);

    internal static float NativeSidePanelX(float viewportWidth, float nativeAnchorX, float actualWidth)
        => Math.Clamp(nativeAnchorX, 0f, Math.Max(0f, viewportWidth - actualWidth));
}
