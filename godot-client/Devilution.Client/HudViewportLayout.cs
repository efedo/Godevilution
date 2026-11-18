namespace Devilution.Client;

/** Containers clamp requested sizes to their content minimum; align using the resulting width. */
internal static class HudViewportLayout
{
    internal static float SidePanelX(float viewportWidth, float actualWidth) => Math.Max(12, viewportWidth - actualWidth - 12);
}
