using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/**
 * Draws Classic's 640x480 frame onto the window with the scaling filter. Godot's viewport stretch renders the root at
 * 640x480 and copies it to the window with fixed sampling; this presenter adds a second screen viewport, attached after
 * the root, whose one canvas item draws the root's texture through PixelScaling.FrameShader at the same placement
 * (ClientFrame.Place) over black. Input keeps the root's own stretch transform, which uses that placement too.
 */
internal sealed partial class ClassicFramePresenter : Node
{
    private Rid viewport, canvas, background, item;
    private ShaderMaterial? material;
    private bool attached;
    private ClientFrame frame;
    private Vector2I windowSize;
    private static readonly StringName FilterParameter = "scaled_filter";

    /** Presents the frame when it is Classic's; otherwise detaches and leaves the root's copy alone. */
    public void Apply(ClientFrame value)
    {
        frame = value;
        if (!frame.Presented) {
            Detach();
            return;
        }
        Attach();
        Refresh(force: true);
    }

    public override void _Process(double delta)
    {
        if (attached) Refresh(force: false);
    }

    public override void _ExitTree() => Release();

    /** The window as presented (letterbox and filter included), from this presenter's own viewport; null when detached. */
    internal Image? CaptureWindow() => attached ? RenderingServer.Texture2DGet(RenderingServer.ViewportGetTexture(viewport)) : null;

    private void Attach()
    {
        if (attached) return;
        if (!viewport.IsValid) {
            viewport = RenderingServer.ViewportCreate();
            canvas = RenderingServer.CanvasCreate();
            background = RenderingServer.CanvasItemCreate();
            item = RenderingServer.CanvasItemCreate();
            RenderingServer.ViewportAttachCanvas(viewport, canvas);
            RenderingServer.CanvasItemSetParent(background, canvas);
            RenderingServer.CanvasItemSetParent(item, canvas);
            RenderingServer.CanvasItemSetDrawIndex(background, 0);
            RenderingServer.CanvasItemSetDrawIndex(item, 1);
            RenderingServer.ViewportSetDisable3D(viewport, true);
            RenderingServer.ViewportSetTransparentBackground(viewport, false);
            RenderingServer.ViewportSetClearMode(viewport, RenderingServer.ViewportClearMode.Always);
            material = new ShaderMaterial { Shader = new Shader { Code = PixelScaling.FrameShader } };
            RenderingServer.CanvasItemSetMaterial(item, material.GetRid());
        }
        RenderingServer.ViewportSetUpdateMode(viewport, RenderingServer.ViewportUpdateMode.Always);
        RenderingServer.ViewportSetActive(viewport, true);
        attached = true;
        windowSize = default;
    }

    private void Refresh(bool force)
    {
        var window = GetWindow();
        var size = window.Size;
        if (!force && size == windowSize) return;
        windowSize = size;
        var root = GetTree().Root.GetViewportRid();
        var texture = RenderingServer.ViewportGetTexture(root);
        material!.SetShaderParameter(FilterParameter, PixelScaling.Mode(frame.Filter));
        var (scale, x, y) = frame.Place(size.X, size.Y);
        var rect = new Rect2(Mathf.Floor(x), Mathf.Floor(y), Mathf.Round(frame.Width * scale), Mathf.Round(frame.Height * scale));
        RenderingServer.ViewportSetSize(viewport, Math.Max(1, size.X), Math.Max(1, size.Y));
        RenderingServer.CanvasItemClear(background);
        RenderingServer.CanvasItemAddRect(background, new Rect2(0, 0, size.X, size.Y), Colors.Black);
        RenderingServer.CanvasItemClear(item);
        RenderingServer.CanvasItemAddTextureRect(item, rect, texture);
        RenderingServer.ViewportAttachToScreen(viewport, new Rect2(0, 0, size.X, size.Y), window.GetWindowId());
    }

    private void Detach()
    {
        if (!attached) return;
        attached = false;
        RenderingServer.ViewportAttachToScreen(viewport, default, (int)DisplayServer.InvalidWindowId);
        RenderingServer.ViewportSetActive(viewport, false);
    }

    private void Release()
    {
        Detach();
        if (item.IsValid) RenderingServer.FreeRid(item);
        if (background.IsValid) RenderingServer.FreeRid(background);
        if (canvas.IsValid) RenderingServer.FreeRid(canvas);
        if (viewport.IsValid) RenderingServer.FreeRid(viewport);
        item = background = canvas = viewport = default;
    }
}
