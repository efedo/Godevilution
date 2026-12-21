using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The first Classic playtest's view fixes: window title, scaling filter, Classic frame placement and the Debug zoom. */
public sealed class PlaytestViewTests
{
    [Theory]
    [InlineData(null, "Godevilution")]
    [InlineData("", "Godevilution")]
    [InlineData("2", "Godevilution - Player 2")]
    [InlineData("5", "Godevilution")]
    public void TheWindowTitleIsPlainGodevilution(string? localPlayer, string expected)
        => Assert.Equal(expected, ClientWindowTitle.For(localPlayer));

    [Fact]
    public void TheScalingFilterDefaultsToSharpAndMapsToTheShaderModes()
    {
        Assert.Equal(ClientScalingFilter.Sharp, new ClientOptions().ScalingFilter);
        Assert.Equal(0, PixelScaling.Mode(ClientScalingFilter.Sharp));
        Assert.Equal(1, PixelScaling.Mode(ClientScalingFilter.Nearest));
        Assert.Equal(2, PixelScaling.Mode(ClientScalingFilter.Smooth));
        // Both shaders share the filter and read whole texels.
        Assert.Contains("scaled_sample", PixelScaling.FrameShader);
        Assert.Contains("texelFetch", PixelScaling.FrameShader);
    }

    [Theory]
    // Sharp and Smooth fill the window at any factor; the presenter keeps their pixels even.
    [InlineData(ClientScalingFilter.Sharp, ClientScaling.Fit, 1280, 720, 1.5f, 160f, 0f)]
    [InlineData(ClientScalingFilter.Sharp, ClientScaling.Responsive, 1920, 1080, 2.25f, 240f, 0f)]
    [InlineData(ClientScalingFilter.Smooth, ClientScaling.Fit, 1920, 1080, 2.25f, 240f, 0f)]
    // Nearest snaps to a whole factor once the window holds 2x, and fills below it.
    [InlineData(ClientScalingFilter.Nearest, ClientScaling.Fit, 1920, 1080, 2f, 320f, 60f)]
    [InlineData(ClientScalingFilter.Nearest, ClientScaling.Fit, 1280, 720, 1.5f, 160f, 0f)]
    // Integer scaling is whole in every filter; a small window shrinks the frame (area-sampled).
    [InlineData(ClientScalingFilter.Sharp, ClientScaling.Integer, 1920, 1080, 2f, 320f, 60f)]
    [InlineData(ClientScalingFilter.Sharp, ClientScaling.Fit, 480, 360, 0.75f, 0f, 0f)]
    public void TheClassicFrameKeepsItsAspectLetterboxedAndCentred(ClientScalingFilter filter, ClientScaling scaling,
        int width, int height, float scale, float x, float y)
    {
        var frame = ClientFrame.Resolve(ClientInterface.Classic, scaling, filter);
        Assert.True(frame.Presented);
        Assert.Equal((scale, x, y), frame.Place(width, height));
        Assert.Equal(640 * scale / (480 * scale), 4f / 3f, 3);
    }

    [Fact]
    public void DebugIsNotPresentedThroughTheClassicFrame()
    {
        Assert.False(ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Fit, ClientScalingFilter.Nearest).Presented);
        Assert.False(ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Responsive).Presented);
    }

    [Theory]
    [InlineData(0, 75)]
    [InlineData(50, 75)]
    [InlineData(80, 75)]
    [InlineData(100, 100)]
    [InlineData(140, 150)]
    [InlineData(999, 300)]
    public void TheDebugZoomClampsToItsSteps(int requested, int expected) => Assert.Equal(expected, DebugWorldZoom.Normalize(requested));

    [Fact]
    public void TheDebugZoomStepsStopAtTheLimits()
    {
        Assert.Equal(150, DebugWorldZoom.Step(100, 1));
        Assert.Equal(75, DebugWorldZoom.Step(100, -1));
        Assert.Equal(300, DebugWorldZoom.Step(300, 1));
        Assert.Equal(75, DebugWorldZoom.Step(75, -1));
        Assert.Equal(75, DebugWorldZoom.Step(50, -1));
        Assert.Equal(200, DebugWorldZoom.Step(150, 3));
    }

    [Theory]
    [InlineData(false, 75)]
    [InlineData(false, 100)]
    [InlineData(false, 250)]
    [InlineData(true, 100)]
    [InlineData(true, 300)]
    public void PickingAtZoomMapsFramePointsToTheWorldTheyShow(bool nativeZoom, int percent)
    {
        const float width = 1001, height = 601;
        var zoom = WorldZoomTransform.Resolve(nativeZoom, percent, width, height);
        Assert.Equal((nativeZoom ? 2f : 1f) * percent / 100f, zoom.Scale);
        // The hero, at the centre of the laid-out view, stays at the frame centre.
        Assert.Equal((width / 2, height / 2), zoom.ToFrame(zoom.ViewWidth / 2, zoom.ViewHeight / 2));
        // The view always covers the frame: its corners map onto or past the frame's.
        var (left, top) = zoom.ToFrame(0, 0);
        var (right, bottom) = zoom.ToFrame(zoom.ViewWidth, zoom.ViewHeight);
        Assert.True(left <= 0.001f && top <= 0.001f && right >= width - 0.001f && bottom >= height - 0.001f);
        // Hover, click and targeting invert the placement exactly.
        foreach (var (fx, fy) in new[] { (0f, 0f), (17.5f, 590f), (width / 2, height / 2), (width - 1, 3f) }) {
            var (lx, ly) = zoom.ToLocal(fx, fy);
            var (bx, by) = zoom.ToFrame(lx, ly);
            Assert.Equal(fx, bx, 3);
            Assert.Equal(fy, by, 3);
        }
    }

    [Fact]
    public void TheNativeZoomPlacementIsUnchangedAtTheDefaultDebugZoom()
    {
        var native = NativeWorldZoom.Resolve(true, 641, 481);
        var zoom = WorldZoomTransform.Resolve(true, DebugWorldZoom.Default, 641, 481);
        Assert.Equal((native.Scale, native.OffsetX, native.OffsetY), (zoom.Scale, zoom.OffsetX, zoom.OffsetY));
        Assert.Equal((641f, 481f), (zoom.ViewWidth, zoom.ViewHeight));
    }

    [Fact]
    public void TheZoomAndFilterPersistAndBadValuesNormalize()
    {
        var store = new ClientOptionsTests.MemorySettings();
        var options = new ClientOptions { DebugZoom = 150, ScalingFilter = ClientScalingFilter.Smooth };
        Assert.True(options.Save(store));
        Assert.Equal(150, store.Values[("graphics", "debug_zoom")]);
        Assert.Equal((int)ClientScalingFilter.Smooth, store.Values[("graphics", "scaling_filter")]);
        Assert.Equal(options, ClientOptions.Load(store));
        store.SetInt("graphics", "debug_zoom", 5000);
        store.SetInt("graphics", "scaling_filter", 9);
        var loaded = ClientOptions.Load(store);
        Assert.Equal(DebugWorldZoom.Max, loaded.DebugZoom);
        Assert.Equal(ClientScalingFilter.Sharp, loaded.ScalingFilter);
        Assert.Equal(DebugWorldZoom.Default, ClientOptions.Load(new ClientOptionsTests.MemorySettings()).DebugZoom);
    }

    [Fact]
    public void TheZoomKeysAreDebugOnlyAndFreeInBothProfiles()
    {
        Assert.Equal(new("Pageup"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.ZoomIn));
        Assert.Equal(new("Pagedown"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.ZoomOut));
        Assert.Equal(new("Home"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.ZoomReset));
        foreach (var action in new[] { ClientAction.ZoomIn, ClientAction.ZoomOut, ClientAction.ZoomReset })
            Assert.False(ClientBindings.Classic.Get(ClientInputDevice.Keyboard, action).Bound);
        // Each zoom key belongs to its zoom action alone.
        foreach (var key in new[] { "Pageup", "Pagedown", "Home" })
            Assert.Single(ClientBindings.Actions, row => ClientBindings.Default.Get(ClientInputDevice.Keyboard, row.Action) == new ClientBinding(key));
    }
}
