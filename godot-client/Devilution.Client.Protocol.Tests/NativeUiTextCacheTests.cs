using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Menus redraw every frame, so repeated glyph lookups and layouts must reuse their results. */
public sealed class NativeUiTextCacheTests
{
    private static NativeUiGlyphCache Glyphs(List<string> resolved)
        => new((size, language, codepoint) => {
            resolved.Add($"{language}:{size}:{(char)codepoint}");
            return codepoint == '~' ? null : new NativeUiGlyphEntry($"fonts/{size}-00", codepoint & 0xff, new(10, 20));
        });

    [Fact]
    public void GlyphsResolveOncePerSizeLanguageAndCodepoint()
    {
        var resolved = new List<string>();
        var cache = Glyphs(resolved);
        Assert.True(cache.SetLanguage("en"));
        Assert.False(cache.SetLanguage("en"));
        var metrics = cache.Metrics(24);
        Assert.Same(metrics, cache.Metrics(24));
        Assert.Equal(new NativeUiGlyphSize(10, 20), metrics('a'));
        Assert.Equal(new NativeUiGlyphSize(10, 20), metrics('a'));
        Assert.Null(metrics('~'));
        Assert.Null(cache.Glyph(24, '~'));
        Assert.Equal(new NativeUiGlyphEntry("fonts/30-00", 'a', new(10, 20)), cache.Glyph(30, 'a'));
        Assert.Equal(new[] { "en:24:a", "en:24:~", "en:30:a" }, resolved);

        // A language change drops both caches, so metrics and drawing agree on the new glyphs.
        Assert.True(cache.SetLanguage("pl"));
        Assert.NotSame(metrics, cache.Metrics(24));
        cache.Metrics(24)('a');
        Assert.Equal("pl:24:a", resolved[^1]);
    }

    [Fact]
    public void RepeatedLayoutReusesTheRunWithoutAllocating()
    {
        var cache = Glyphs([]);
        cache.SetLanguage(null);
        var metrics = cache.Metrics(24);
        var runs = new NativeUiTextRunCache();
        var rect = new NativeUiRect(140, 210, 560, 168);
        const NativeUiFlags flags = NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiSilver | NativeUiFlags.AlignCenter;
        var first = runs.Layout("Some text\non two lines", rect, flags, metrics, 640, 480);
        Assert.Same(first, runs.Layout("Some text\non two lines", rect, flags, metrics, 640, 480));
        Assert.Same(first, runs.Layout(new string("Some text\non two lines".AsSpan()), rect, flags, metrics, 640, 480));
        Assert.Equal("Item", runs.TruncateToWidth("Item number", 43, metrics));

        void draw()
        {
            runs.Layout("Some text\non two lines", rect, flags, metrics, 640, 480);
            runs.TruncateToWidth("Item number", 43, metrics);
            metrics('S');
        }
        // One warm-up pass and one call of the counter itself absorb one-time runtime setup.
        draw();
        GC.GetAllocatedBytesForCurrentThread();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++)
            draw();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        Assert.NotSame(first, runs.Layout("Some text\non two lines", rect with { Y = 211 }, flags, metrics, 640, 480));
        Assert.NotSame(first, runs.Layout("Some text\non two lines", rect, flags, metrics, 640, 480, cursorPosition: 3));
        Assert.Equal(3, runs.Count);
        runs.Clear();
        Assert.Equal(0, runs.Count);
    }

    [Fact]
    public void FocusFramesFollowTheSheetFrameCount()
    {
        Assert.Equal(7, NativeMenuAnimation.FocusFrame(7 * 60));
        Assert.Equal(1, NativeMenuAnimation.FocusFrame(7 * 60, 6));
        Assert.Equal(0, NativeMenuAnimation.FocusFrame(7 * 60, 0));
    }
}
