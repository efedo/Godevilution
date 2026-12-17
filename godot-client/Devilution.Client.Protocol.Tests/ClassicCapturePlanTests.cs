using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The Classic capture's screen plan, reference geometry and outline overlay. */
public sealed class ClassicCapturePlanTests
{
    [Fact]
    public void ThePhaseWritesTheEvidenceFileTheLauncherReads()
    {
        Assert.Equal("ClassicCapture", ClassicCapturePlan.Phase);
        Assert.Equal(ClassicCapturePlan.Phase.ToLowerInvariant() + ".json", ClassicCapturePlan.EvidenceFile);
    }

    [Fact]
    public void EveryRequestedScreenIsPlannedOnceWithOrderedFileNames()
    {
        var names = ClassicCapturePlan.Screens.Select(screen => screen.Name).ToArray();
        Assert.Equal(names.Length, names.Distinct().Count());
        string[] requested = [
            "main-menu", "hero-list", "hero-class", "hero-name", "difficulty", "campaign", "control-panel", "inventory",
            "inventory-held-item", "stash", "speedbook", "character", "quest-log", "help", "automap", "store-menu", "store-buy",
            "gold-split", "game-menu", "game-options", "settings", "death-menu", "mp-connection", "mp-selgame",
            "switch-to-debug", "switch-to-classic", "game-menu-switch",
        ];
        Assert.Empty(requested.Except(names));
        Assert.Equal("01-main-menu.png", ClassicCapturePlan.FileName("main-menu"));
        Assert.Equal("01-main-menu-ref.png", ClassicCapturePlan.ReferenceName("main-menu"));
        Assert.Equal(names.Select(ClassicCapturePlan.FileName).OrderBy(name => name, StringComparer.Ordinal),
            names.Select(ClassicCapturePlan.FileName));
        Assert.Throws<ArgumentException>(() => ClassicCapturePlan.FileName("missing"));
        // Screens that depend on host content or a cheap death hook are optional.
        foreach (var optional in new[] { "campaign", "death-menu", "store-buy", "stash", "gold-split", "mp-selgame", "game-menu-switch" })
            Assert.False(ClassicCapturePlan.Screen(optional).Required);
        Assert.True(ClassicCapturePlan.Screen("inventory").Required);
        // The live interface switch runs in Town after the game menu, there and back, before the game is left.
        Assert.True(ClassicCapturePlan.Screen("switch-to-debug").Required && ClassicCapturePlan.Screen("switch-to-classic").Required);
        Assert.True(ClassicCapturePlan.Index("game-options") < ClassicCapturePlan.Index("switch-to-debug"));
        Assert.True(ClassicCapturePlan.Index("switch-to-debug") < ClassicCapturePlan.Index("switch-to-classic"));
        Assert.True(ClassicCapturePlan.Index("game-menu-switch") < ClassicCapturePlan.Index("death-menu"));
        // The Debug shot has no Classic layout to outline; the return to Classic outlines the native panel again.
        Assert.Empty(ClassicCapturePlan.ReferenceRects("switch-to-debug"));
        Assert.Contains(ClassicCapturePlan.ReferenceRects("switch-to-classic"), rect => rect.Label == "main panel");
    }

    [Fact]
    public void PassingNeedsEveryRequiredScreenButNoOptionalOne()
    {
        static ClassicCaptureShot Shot(string name, string status = "Captured") => new(name, status, null, null, 0, 640, 480, null);
        var required = ClassicCapturePlan.Screens.Where(screen => screen.Required).Select(screen => Shot(screen.Name)).ToList();
        Assert.True(ClassicCapturePlan.Passed(required.Append(Shot("death-menu", "Skipped"))));
        Assert.False(ClassicCapturePlan.Passed(required.Skip(1)));
        Assert.False(ClassicCapturePlan.Passed(required.Skip(1).Append(Shot(required[0].Name, "Failed"))));
    }

    [Fact]
    public void ReferenceRectsComeFromThePureLayoutsAndStayInsideTheFrame()
    {
        foreach (var screen in ClassicCapturePlan.Screens) {
            foreach (var (label, rect) in ClassicCapturePlan.ReferenceRects(screen.Name))
                Assert.True(rect.X >= 0 && rect.Y >= 0 && rect.Right <= 640 && rect.Bottom <= 480 && rect.Width > 0 && rect.Height > 0,
                    $"{screen.Name}: {label} {rect} leaves the 640x480 frame.");
        }
        Assert.NotEmpty(ClassicCapturePlan.ReferenceRects("main-menu"));
        Assert.NotEmpty(ClassicCapturePlan.ReferenceRects("mp-connection"));
        Assert.Empty(ClassicCapturePlan.ReferenceRects("settings"));

        var inventory = ClassicCapturePlan.ReferenceRects("inventory");
        Assert.Contains(inventory, rect => rect.Label == "right panel" && rect.Rect == new NativeUiRect(320, 0, 320, 352));
        Assert.Contains(inventory, rect => rect.Label == "main panel" && rect.Rect == new NativeUiRect(0, 352, 640, 128));
        // inv_xy_slot: the first pack cell is at (17, 222) in the right panel.
        Assert.Contains(inventory, rect => rect.Label == $"slot {NativeInvSlots.InvFirst}" && rect.Rect == new NativeUiRect(337, 222, 29, 29));
        Assert.Equal(NativeInvSlots.InvLast + 1, inventory.Count(rect => rect.Label.StartsWith("slot ", StringComparison.Ordinal)));
        Assert.Contains(ClassicCapturePlan.ReferenceRects("control-panel"), rect => rect.Label == "belt" && rect.Rect == new NativeUiRect(205, 357, 232, 29));
        Assert.Equal(100, ClassicCapturePlan.ReferenceRects("stash").Count(rect => rect.Label.StartsWith("stash ", StringComparison.Ordinal)
            && !rect.Label.StartsWith("stash button", StringComparison.Ordinal)));
        Assert.Equal(5, ClassicCapturePlan.ReferenceRects("game-menu").Count(rect => rect.Label.StartsWith("gmenu", StringComparison.Ordinal)));
        Assert.Equal(6, ClassicCapturePlan.ReferenceRects("game-options").Count(rect => rect.Label.StartsWith("gmenu", StringComparison.Ordinal)));
        Assert.Contains(ClassicCapturePlan.ReferenceRects("game-menu"), rect => rect.Rect == new NativeUiRect(0, 110, 640, 45));
    }

    private static bool Lit(byte[] rgba, int width, int x, int y) => rgba[(y * width + x) * 4 + 1] == 255;

    [Fact]
    public void OutlinesFollowTheFramePlacementAndClipToTheImage()
    {
        var exact = new byte[640 * 480 * 4];
        ClassicCapturePlan.DrawOutlines(exact, 640, 480, [new NativeUiRect(10, 10, 5, 3)], (0, 255, 0));
        Assert.True(Lit(exact, 640, 10, 10));
        Assert.True(Lit(exact, 640, 14, 12));
        Assert.False(Lit(exact, 640, 12, 11));
        Assert.False(Lit(exact, 640, 15, 10));
        Assert.Equal(255, exact[(10 * 640 + 10) * 4 + 3]);

        // Twice the size: the frame scales by 2.
        var doubled = new byte[1280 * 960 * 4];
        ClassicCapturePlan.DrawOutlines(doubled, 1280, 960, [new NativeUiRect(10, 10, 5, 3)], (0, 255, 0));
        Assert.True(Lit(doubled, 1280, 20, 20));
        Assert.True(Lit(doubled, 1280, 29, 25));
        Assert.False(Lit(doubled, 1280, 10, 10));

        // A wider window letterboxes the frame by 80 pixels on each side.
        var wide = new byte[800 * 480 * 4];
        ClassicCapturePlan.DrawOutlines(wide, 800, 480, [new NativeUiRect(0, 0, 640, 480)], (0, 255, 0));
        Assert.True(Lit(wide, 800, 80, 0));
        Assert.True(Lit(wide, 800, 719, 479));
        Assert.False(Lit(wide, 800, 79, 0));

        ClassicCapturePlan.DrawOutlines(exact, 640, 480, [new NativeUiRect(600, 450, 100, 100)], (0, 255, 0));
        Assert.True(Lit(exact, 640, 639, 450));
        Assert.Throws<ArgumentException>(() => ClassicCapturePlan.DrawOutlines(new byte[4], 640, 480, [], (0, 0, 0)));
    }
}
