using Godot;

namespace Devilution.Client;

/**
 * The pointer the interface reads. Godot reads and warps the operating system's mouse, so automated runs set Scripted
 * instead: they must neither move the mouse of the person at the PC nor depend on it.
 */
internal static class ClientPointer
{
    /** Viewport coordinates of the automated pointer; null reads the real one. */
    internal static Vector2? Scripted { get; set; }

    internal static Vector2 In(Viewport viewport) => Scripted ?? viewport.GetMousePosition();

    /** GetLocalMousePosition of the canvas item. */
    internal static Vector2 In(CanvasItem item)
        => Scripted is { } point ? item.GetGlobalTransformWithCanvas().AffineInverse() * point : item.GetLocalMousePosition();

    internal static void Warp(Viewport viewport, Vector2 point)
    {
        if (Scripted is null) viewport.WarpMouse(point);
        else Scripted = point;
    }
}
