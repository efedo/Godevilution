using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

/**
 * One screen of the Classic capture. Optional screens are recorded as skipped when they cannot be reached; a
 * multiplayer-only screen is required only when the host recipe offers multiplayer, and skipped otherwise.
 */
internal sealed record ClassicCaptureScreen(string Name, bool Required, string Shows, bool MultiplayerOnly = false);

/** A reference rectangle in the 640x480 Classic frame, from the pure native layouts. */
internal sealed record ClassicCaptureRect(string Label, NativeUiRect Rect);

/** The manifest row of one screen: Captured, Skipped or Failed, with the PNG names. */
internal sealed record ClassicCaptureShot(string Name, string Status, string? File, string? Reference, int ReferenceRects,
    int Width, int Height, string? Reason);

/**
 * The windowed Classic capture: the screens, in run order, with the expected native geometry of each. The run itself
 * is SessionAcceptance.ClassicCapture; tools/run-classic-capture.ps1 launches it and keeps the evidence.
 */
internal static class ClassicCapturePlan
{
    /** The dedicated acceptance phase: the only one that runs the Classic interface (never headless). */
    public const string Phase = "ClassicCapture";
    /** The launcher reads the phase's lower-case name as its evidence; it doubles as the capture manifest. */
    public const string EvidenceFile = "classiccapture.json";
    public const string HeroName = "Capture", MultiplayerHeroName = "CaptureMp";

    public static readonly IReadOnlyList<ClassicCaptureScreen> Screens = [
        new("main-menu", true, "mainmenu.cpp"),
        new("settings", false, "the settings menu from the main menu"),
        new("hero-class", true, "the class list of a new hero"),
        new("hero-name", true, "the name entry"),
        new("hero-list", true, "the single-player hero list"),
        new("difficulty", true, "selgame's difficulty step"),
        new("campaign", false, "the quest campaign step, when the host offers it"),
        new("control-panel", true, "the control panel in Town"),
        new("inventory", true, "the inventory"),
        new("inventory-held-item", false, "the inventory with an item on the cursor"),
        new("gold-split", false, "the gold split prompt"),
        new("character", true, "the character sheet"),
        new("quest-log", true, "the quest log"),
        new("speedbook", true, "the speedbook"),
        new("help", true, "F1 help"),
        new("automap", true, "the automap with its caption"),
        new("store-menu", false, "Griswold's top menu"),
        new("store-buy", false, "Griswold's buy list"),
        new("stash", false, "Gillian's stash"),
        new("witch-menu", true, "Adria's top menu"),
        new("witch-buy", true, "Adria's buy list"),
        new("witch-recharge", true, "Adria's staff recharge list"),
        new("boy-premium", true, "Wirt's item after the 50 gold look fee"),
        new("smith-premium", true, "Griswold's premium list"),
        new("run-walk", true, "a held-Run step of 4 ticks after an 8 tick walk step, through real key input"),
        new("window-16x9", true, "the presented 1280x720 window: letterbox and the scaling filter"),
        new("game-menu", true, "the Esc game menu"),
        new("game-options", true, "the game menu's Options"),
        new("switch-to-debug", true, "the switch key changing the running game to the Debug interface"),
        new("debug-zoom-75", true, "the Debug world zoomed out to 75%"),
        new("debug-zoom-200", true, "the Debug world zoomed in to 200%"),
        new("switch-to-classic", true, "the switch key changing the running game back to the Classic panel"),
        new("game-menu-switch", false, "the open game menu after the switch key, drawn by the Debug interface"),
        new("death-menu", false, "the death game menu"),
        new("mp-connection", false, "the multiplayer connection list"),
        new("mp-selgame", false, "the multiplayer game selection"),
        new("talk-panel", true, "the talk panel with a typed message in a multiplayer game", MultiplayerOnly: true),
        new("chat-log", true, "the chat log after sending that message", MultiplayerOnly: true),
    ];

    /** No test hook kills the hero cheaply; the presentation capture's death walk takes minutes. */
    public const string DeathSkipReason = "No cheap test hook kills the hero; the death menu is left to the presentation capture.";

    /** StartBoy: Wirt charges 50 gold to show his item. */
    public const int WirtLookFee = 50;
    public const string MultiplayerSkipReason = "The capture's host recipe offers no multiplayer game.";
    /** The run check: a walk step and a held-Run step, in game ticks (ClientRun). */
    public const ulong WalkStepTicks = 8, RunStepTicks = 4;
    /** The 16:9 window size of the presented-window shot. */
    public const int WideWidth = 1280, WideHeight = 720;

    public static ClassicCaptureScreen Screen(string name) => Screens.Single(screen => screen.Name == name);

    public static int Index(string name)
    {
        for (var i = 0; i < Screens.Count; i++)
            if (Screens[i].Name == name) return i + 1;
        throw new ArgumentException($"Unknown Classic capture screen {name}.", nameof(name));
    }

    public static string FileName(string name) => $"{Index(name):00}-{name}.png";
    public static string ReferenceName(string name) => $"{Index(name):00}-{name}-ref.png";

    /** Whether a screen must be captured; a multiplayer-only screen only when the host offers multiplayer. */
    public static bool IsRequired(ClassicCaptureScreen screen, bool multiplayer) => screen.Required && (!screen.MultiplayerOnly || multiplayer);

    /** Passed only when no screen failed and every required screen was captured. */
    public static bool Passed(IEnumerable<ClassicCaptureShot> shots, bool multiplayer)
    {
        var list = shots.ToList();
        if (list.Any(shot => shot.Status == "Failed")) return false;
        var captured = list.Where(shot => shot.Status == "Captured").Select(shot => shot.Name).ToHashSet();
        return Screens.Where(screen => IsRequired(screen, multiplayer)).All(screen => captured.Contains(screen.Name));
    }

    private const int SideY = 0, MainY = NativeHudGeometry.SideHeight;
    private static readonly NativeUiRect MainPanel = new(0, MainY, NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight);
    private static readonly NativeUiRect LeftPanel = new(0, SideY, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);
    private static readonly NativeUiRect RightPanel = new(NativeHudGeometry.SideWidth, SideY, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);

    private static NativeUiRect Offset(NativeUiRect rect, NativeUiRect origin) => rect with { X = rect.X + origin.X, Y = rect.Y + origin.Y };

    /** The expected rectangles of a screen in frame pixels; empty when no pure layout covers it. */
    public static IReadOnlyList<ClassicCaptureRect> ReferenceRects(string name)
    {
        static void Nothing() { }
        var rects = new List<ClassicCaptureRect>();
        void Menu(IEnumerable<NativeMenuElement> elements)
        {
            foreach (var element in elements)
                if (element.Rect is { Width: > 0, Height: > 0 } rect) rects.Add(new(element.GetType().Name, rect));
        }
        void Panel()
        {
            rects.Add(new("main panel", MainPanel));
            rects.Add(new("belt", Offset(NativeHudGeometry.Belt, MainPanel)));
            rects.Add(new("spell", Offset(NativeHudGeometry.Spell, MainPanel)));
            rects.Add(new("info", Offset(NativeHudGeometry.Info, MainPanel)));
            for (var i = 0; i < NativeHudGeometry.Buttons.Length; i++)
                rects.Add(new($"button {i}", Offset(NativeHudGeometry.Buttons[i], MainPanel)));
        }
        void Inventory()
        {
            rects.Add(new("right panel", RightPanel));
            for (var slot = NativeInvSlots.Head; slot <= NativeInvSlots.InvLast; slot++)
                rects.Add(new($"slot {slot}", Offset(NativeInvSlots.Rects[slot], RightPanel)));
        }
        void GameMenu(int items)
        {
            for (var i = 0; i < items; i++)
                // gmenu ItemY: 110 + index * 45 at the 640x480 UI origin.
                rects.Add(new($"gmenu item {i}", new(0, 110 + i * NativeGameMenu.GMenuItemHeight,
                    NativeMenuCanvasLayout.Width, NativeGameMenu.GMenuItemHeight)));
        }
        var dialog = NativeHeroSelection.Dialog(0).Elements;
        switch (name) {
        case "main-menu": Menu(NativeMainMenu.Elements("Godevilution", false)); break;
        case "hero-class":
            Menu(dialog);
            Menu(NativeHeroSelection.Classes([("Warrior", 0u), ("Rogue", 1u), ("Sorcerer", 2u)], Nothing, Nothing).Elements);
            break;
        case "hero-name": Menu(dialog); Menu(NativeHeroSelection.Name("", Nothing, Nothing).Elements); break;
        case "hero-list": Menu(dialog); Menu(NativeHeroSelection.List([HeroName], Nothing, Nothing, Nothing).Elements); break;
        case "difficulty": Menu(NativeGameSetup.Difficulty(Nothing, Nothing).Elements); break;
        case "campaign": Menu(NativeGameSetup.QuestCampaign(Nothing, Nothing).Elements); break;
        case "mp-connection": Menu(NativeConnectionSelection.Build(false, false, Nothing, Nothing).Elements); break;
        case "mp-selgame": Menu(NativeGameSelection.Actions(null, false, Nothing, Nothing).Elements); break;
        case "control-panel" or "speedbook" or "switch-to-classic" or "run-walk" or "window-16x9": Panel(); break;
        case "inventory" or "inventory-held-item" or "gold-split": Panel(); Inventory(); break;
        case "character":
            Panel();
            rects.Add(new("left panel", LeftPanel));
            for (var i = 0; i < NativeHudGeometry.StatButtons.Length; i++)
                rects.Add(new($"stat button {i}", Offset(NativeHudGeometry.StatButtons[i], LeftPanel)));
            break;
        case "quest-log":
            Panel();
            rects.Add(new("left panel", LeftPanel));
            rects.Add(new("quest list", Offset(NativeQuestLog.InnerPanel, LeftPanel)));
            break;
        case "help":
            Panel();
            rects.Add(new("help text", new(NativeHelp.PaddingLeft, NativeHelp.PaddingTop, NativeHelp.ContentTextWidth, NativeHelp.PanelHeight)));
            break;
        case "automap":
            Panel();
            rects.Add(new("caption origin", new(NativeAutomapText.X, NativeAutomapText.Y, 160, 2 * NativeAutomapText.LineStep)));
            break;
        case "store-menu" or "witch-menu":
            // DrawSTextBack: the narrow box at x 344 over the play area.
            Panel();
            rects.Add(new("store text box", new(347, 28, 265, 297)));
            break;
        case "store-buy" or "witch-buy" or "witch-recharge" or "smith-premium" or "boy-premium":
            // DrawQTextBack: the full-width box of the item lists.
            Panel();
            rects.Add(new("store text box", new(27, 28, 585, 297)));
            break;
        case "stash":
            Panel();
            Inventory();
            rects.Add(new("left panel", LeftPanel));
            for (var row = 0; row < NativeInvSlots.StashRows; row++)
                for (var column = 0; column < NativeInvSlots.StashColumns; column++)
                    rects.Add(new($"stash {column},{row}", NativeInvSlots.StashCell(column, row)));
            foreach (var button in NativeInvSlots.StashButtons) rects.Add(new("stash button", button));
            break;
        case "game-menu": Panel(); GameMenu(5); break;
        case "game-options": Panel(); GameMenu(6); break;
        }
        return rects;
    }

    /**
     * Outlines each rectangle, one pixel wide, on an RGBA8 image of the window, placed as the Classic frame is placed
     * (ClientFrame.Place). Pixels outside the image are clipped.
     */
    public static void DrawOutlines(byte[] rgba, int width, int height, IEnumerable<NativeUiRect> rects,
        (byte R, byte G, byte B) color)
    {
        if (rgba.Length != width * height * 4) throw new ArgumentException("The image must be RGBA8 of the given size.", nameof(rgba));
        var frame = new ClientFrame(ClientFrame.ClassicWidth, ClientFrame.ClassicHeight, ClientFrameMode.Viewport, false);
        var (scale, offsetX, offsetY) = frame.Place(width, height);
        void Plot(int x, int y)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            var i = (y * width + x) * 4;
            rgba[i] = color.R;
            rgba[i + 1] = color.G;
            rgba[i + 2] = color.B;
            rgba[i + 3] = 255;
        }
        foreach (var rect in rects) {
            var left = (int)MathF.Round(offsetX + rect.X * scale);
            var top = (int)MathF.Round(offsetY + rect.Y * scale);
            var right = (int)MathF.Round(offsetX + rect.Right * scale) - 1;
            var bottom = (int)MathF.Round(offsetY + rect.Bottom * scale) - 1;
            for (var x = left; x <= right; x++) {
                Plot(x, top);
                Plot(x, bottom);
            }
            for (var y = top; y <= bottom; y++) {
                Plot(left, y);
                Plot(right, y);
            }
        }
    }
}
