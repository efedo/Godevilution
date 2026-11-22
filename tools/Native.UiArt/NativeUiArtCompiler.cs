using System.Globalization;
using System.Text.RegularExpressions;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeTownerArt;
using Godevilution.Tools.Archive;
using static Devilution.Client.PresentationAssets.NativeUiCatalogFormat;

namespace Devilution.Tools.NativeUiArt;

public sealed record NativeUiImportOptions(string AssetsDirectory, string OutputDirectory,
    NativeArchiveSource? Archive = null, NativeArchiveSource? Expansion = null)
{
    public bool IncludeSetLevelPalettes { get; init; }
}
public sealed record NativeUiImportResult(string OutputDirectory, string PackId, int Sheets, int Palettes, int FontPages);

/** The UI loaders in control_panel.cpp, diabloui.cpp and load_screens.cpp define each strip and color key. */
public static partial class NativeUiArtCompiler
{
    private static readonly string[] MenuBackgrounds = ["title", "mainmenu", "selhero", "selgame", "selconn", "credits"];

    private static readonly string[] LoadingScreens = ["cutstart", "cuttt", "cutl1d", "cut2", "cut3", "cut4", "cutportl", "cutportr", "cutgate"];

    internal static readonly string[] FontTranslations = ["goldui", "grayui", "golduis", "grayuis", "yellow", "black", "white", "whitegold",
        "red", "blue", "orange", "buttonface", "buttonpushed", "gamedialogwhite", "gamedialogyellow", "gamedialogred"];

    public static NativeUiImportResult Import(NativeUiImportOptions options)
    {
        using var pack = new NativeUiPackWriter(options);
        foreach (var palette in RequiredPalettes()) pack.Palette(palette);
        if (options.IncludeSetLevelPalettes) {
            pack.Palette("levels/l3data/l3pfoul.pal");
            pack.Palette("levels/l3data/l3pwater.pal");
        }
        pack.Translation("plrgfx/infra.trn");
        pack.Translation("gendata/pause.trn");
        ImportPanels(pack);
        ImportMenus(pack);
        ImportLoading(pack);
        ImportFonts(pack);
        var automaps = new NativeUiAutomapData[5];
        for (var family = 0; family < automaps.Length; family++) {
            var source = pack.Read(NativeAutomapTables.AmpPath(family));
            var table = NativeUiPackWriter.Decode(source.Id, () => NativeAutomapTables.DecodeAmp(source.Bytes, family));
            byte[]? townTiles = null;
            if (family == 0) {
                var layout = pack.Read(NativeAutomapTables.TownLayoutPath);
                townTiles = NativeUiPackWriter.Decode(layout.Id, () => NativeAutomapTables.DecodeTownLayout(layout.Bytes));
            }
            automaps[family] = new(family, source.Id, table, townTiles);
        }
        return pack.Publish(FontMetrics, automaps, ImportHudLabels(pack));
    }

    private static NativeUiHudLabels ImportHudLabels(NativeUiPackWriter pack)
    {
        var xp = ReadRows(pack.Read("txtdata/Experience.tsv").Bytes).ToArray();
        var levels = new uint[xp.Length];
        for (var i = 0; i < xp.Length; i++) {
            var row = xp[i];
            if (row.Length != 2 || !int.TryParse(row[0], NumberStyles.None, CultureInfo.InvariantCulture, out var rank)
                || rank != i + 1 || !uint.TryParse(row[1], NumberStyles.None, CultureInfo.InvariantCulture, out levels[i]))
                throw new InvalidDataException("Invalid native experience data.");
        }
        // The base profile assigns 3001 + native quest index.
        var spells = Devilution.Data.TsvTable.Parse("txtdata/spells/spelldat.tsv",
            System.Text.Encoding.UTF8.GetString(pack.Read("txtdata/spells/spelldat.tsv").Bytes)).Rows
            .Select(row => new NativeUiSpellInfo(row["flags"].Split(',').Contains("AllowedInTown", StringComparer.Ordinal),
                row.RequiredInt32("manaCost"), row.RequiredInt32("manaMultiplier"), row.RequiredInt32("minMana"))).ToArray();
        return new(levels, ReadRows(pack.Read("txtdata/quests/questdat.tsv").Bytes).Select(row => row[^1]).ToArray(), spells);

        static IEnumerable<string[]> ReadRows(byte[] data)
            => System.Text.Encoding.UTF8.GetString(data).Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Skip(1).Select(line => line.TrimEnd('\r').Split('\t'));
    }

    internal static IEnumerable<string> RequiredPalettes()
    {
        yield return TownPalette;
        yield return MenuPalette;
        for (var family = 1; family <= 4; family++)
            for (var variant = 1; variant <= 4; variant++)
                yield return FormattableString.Invariant($"levels/l{family}data/l{family}_{variant}.pal");
    }

    private static readonly (string Id, int Width, int Frames)[] Panels = [
            ("ctrlpan/panel8", 640, 1), ("ctrlpan/p8bulbs", 88, 2), ("ctrlpan/panel8bu", 71, 9), ("ctrlpan/p8but2", 33, 6),
            ("ctrlpan/talkpanl", 640, 1), ("ctrlpan/talkbutt", 61, 6), ("ctrlpan/golddrop", 261, 1), ("items/duricons", 32, 16),
            ("data/char", 320, 1), ("data/inv/inv", 320, 1), ("data/inv/inv_rog", 320, 1), ("data/inv/inv_sor", 320, 1),
            ("data/spellbk", 320, 1), ("data/spellbkb", 76, 5), ("data/spelli2", 37, 43),
            ("data/textbox", 591, 1), ("data/textbox2", 271, 1), ("data/textslid", 12, 14),
            ("data/quest", 320, 1), ("data/pentspn2", 12, 8),
            ("data/diabsmal", 296, 1), ("data/pentspin", 48, 8), ("data/option", 27, 1), ("data/optbar", 287, 1),
    ];

    private static void ImportPanels(NativeUiPackWriter pack)
    {
        foreach (var (id, width, frames) in Panels)
            Cel(pack, id, id + ".cel", width, minimumFrames: frames);

        if (!Clx(pack, "data/charbg", "data/charbg.clx", TownPalette, activePalette: true)) {
            var background = pack.Exists("data/charbg.cel") ? "data/charbg.cel" : "data/char.cel";
            Cel(pack, "data/charbg", background, 320);
        }
        Cel(pack, "data/charbut", "data/charbut.cel", 0, [95, 41, 41, 41, 41, 41, 41, 41, 41]);
        var icons = pack.Exists("data/spelicon.cel") ? "data/spelicon.cel" : "ctrlpan/spelicon.cel";
        Cel(pack, "data/spelicon", icons, 56, minimumFrames: 51);
        Cel(pack, "data/inv/objcurs", "data/inv/objcurs.cel", 0, Widths(pack, "data/inv/objcurs-widths.txt"), minimumFrames: 179);

        foreach (var id in new[] { "data/stash", "data/stashnavbtns", "data/store", "data/tabBtnUp", "data/repairAllBtn", "data/repairSingleBtn",
                     "data/boxleftend", "data/boxmiddle", "data/boxrightend", "data/panel8buc", "data/panel8bucp",
                     "data/dirtybuc", "data/dirtybucp", "data/talkbutton", "data/monstertags",
                     "data/healthbox", "data/health", "data/resistance", "data/xpbar",
                     "data/hintbox", "data/hintboxbackground", "data/hinticons",
                     "data/spelicon_fg", "data/spelicon_bg", "ctrlpan/spelicon_fg", "ctrlpan/spelicon_bg",
                     "data/spelli2_fg", "data/spelli2_bg" })
            Clx(pack, id, id + ".clx", TownPalette, activePalette: true);

        OptionalCel(pack, "data/hf_logo3", 430);
        if (pack.HasExpansionFile("data/spellbkb.cel"))
            Cel(pack, "hellfire/data/spellbkb", "data/spellbkb.cel", 61, expansion: true, minimumFrames: 5);
        if (!Clx(pack, "data/inv/objcurs2", "data/inv/objcurs2.clx", TownPalette, activePalette: true, expansion: true)
            && pack.Exists("data/inv/objcurs2.cel", expansion: true)
            && pack.Exists("data/inv/objcurs2-widths.txt", expansion: true))
            Cel(pack, "data/inv/objcurs2", "data/inv/objcurs2.cel", 0, Widths(pack, "data/inv/objcurs2-widths.txt", true), expansion: true);
    }

    private static void ImportMenus(NativeUiPackWriter pack)
    {
        foreach (var id in MenuBackgrounds)
            Pcx(pack, "ui_art/" + id, 1, embeddedPalette: true);

        Pcx(pack, "ui_art/swmmenu", 1, embeddedPalette: true, optional: true);
        Pcx(pack, "ui_art/support", 1, embeddedPalette: true, optional: true);
        Pcx(pack, "ui_art/hf_logo1", 16, embeddedPalette: true, optional: true, expansion: true);
        Pcx(pack, "ui_art/hf_logo2", 16, key: 0, optional: true, expansion: true);
        if (pack.Exists("ui_art/hellfire.pal")) pack.Palette("ui_art/hellfire.pal");

        Pcx(pack, "ui_art/heros", -76);
        for (var portrait = 0; portrait <= 6; portrait++)
            Pcx(pack, $"ui_art/hero{portrait}", 1, optional: true);
        foreach (var id in new[] { "logo", "smlogo" }) Pcx(pack, "ui_art/" + id, 15, key: 250);
        foreach (var id in new[] { "focus", "focus16", "focus42" }) Pcx(pack, "ui_art/" + id, 8, key: 250);
        foreach (var id in new[] { "cursor", "r1_gry" }) Pcx(pack, "ui_art/" + id, 1, key: 0);
        foreach (var id in new[] { "lpopup", "lrpopup", "spopup", "srpopup" }) Pcx(pack, "ui_art/" + id, 1, key: 255);
        // ProgressLoadBackground uses the same small popup without a transparent color.
        Pcx(pack, "ui_art/spopup", 1, catalogId: "ui_art/progress-popup");
        foreach (var id in new[] { "prog_bg", "prog_fil", "sb_bg", "sb_thumb" }) Pcx(pack, "ui_art/" + id, 1);
        Pcx(pack, "ui_art/sb_arrow", 4);
        Pcx(pack, "ui_art/but_sml", 15, optional: true);

        Clx(pack, "ui_art/creditsw", "ui_art/creditsw.clx", "ui_art/credits.pcx", activePalette: false);
        Clx(pack, "ui_art/mainmenuw", "ui_art/mainmenuw.clx", "ui_art/mainmenu.pcx", activePalette: false);
        if (pack.HasPalette("ui_art/support.pcx"))
            Clx(pack, "ui_art/supportw", "ui_art/supportw.clx", "ui_art/support.pcx", activePalette: false);
        if (pack.HasPalette("hellfire/ui_art/hf_logo1.pcx"))
            Clx(pack, "ui_art/hf_titlew", "ui_art/hf_titlew.clx", "hellfire/ui_art/hf_logo1.pcx", activePalette: false, expansion: true);
        var hasButtons = Clx(pack, "ui_art/dvl_but_sml", "ui_art/dvl_but_sml.clx", MenuPalette, activePalette: true);
        if (!hasButtons && !pack.Exists("ui_art/but_sml.pcx"))
            throw new InvalidDataException("Native UI requires either dvl_but_sml.clx or but_sml.pcx.");
        Clx(pack, "ui_art/dvl_lrpopup", "ui_art/dvl_lrpopup.clx", MenuPalette, activePalette: true);
    }

    private static void ImportLoading(NativeUiPackWriter pack)
    {
        foreach (var cut in LoadingScreens)
            LoadingScreen(pack, "gendata/" + cut, expansion: false);
        foreach (var cut in new[] { "nlevels/cutl5", "nlevels/cutl6" })
            if (pack.Exists(cut + ".cel", expansion: true)) LoadingScreen(pack, cut, expansion: true);
    }

    private static void LoadingScreen(NativeUiPackWriter pack, string id, bool expansion)
    {
        var palette = pack.Palette(id + ".pal", expansion);
        Cel(pack, id, id + ".cel", 640, palette: palette, activePalette: false, expansion: expansion);
        Clx(pack, id + "w", id + "w.clx", palette, activePalette: false, expansion: expansion);
    }

    // text_render.cpp FontSizes, LineHeights, SmallFontTallLineHeight and BaseLineOffset.
    internal static readonly NativeUiFontMetrics[] FontMetrics = [
        new(12, 12, 16, -3, 1), new(22, 22, 22, 3, 1), new(24, 26, 26, -2, 1),
        new(30, 38, 38, -3, 1), new(42, 42, 42, -6, 1), new(46, 50, 50, -7, 1),
    ];

    private static void ImportFonts(NativeUiPackWriter pack)
    {
        var ids = FontPages(pack.LocalFonts());
        foreach (var id in ids) {
            if (!Clx(pack, id, id + ".clx", MenuPalette, activePalette: true))
                Pcx(pack, id, 256, key: 1);
        }

        foreach (var name in FontTranslations)
            pack.Translation($"fonts/{name}.trn");
    }

    /** The same required base inventory applies when publishing or reusing a production pack. */
    public static void ValidateInventory(NativeUiCatalog catalog, string assetsDirectory)
    {
        // Older UI catalogs are still readable by the client. Setup must publish a complete HUD pack.
        if (catalog.Data.Automaps is null || catalog.Data.HudLabels is null)
            throw new InvalidDataException("The native UI catalog requires AMP maps and HUD labels.");
        foreach (var palette in RequiredPalettes())
            if (catalog.Palette(palette).IsEmpty)
                throw new InvalidDataException($"Missing required native palette '{palette}'.");
        if (catalog.Translation("plrgfx/infra.trn").IsEmpty)
            throw new InvalidDataException("Missing native infravision translation.");
        if (catalog.Translation("gendata/pause.trn").Length != 256)
            throw new InvalidDataException("Missing native death palette translation.");
        foreach (var (id, minimumFrames) in RequiredSheets())
            RequireSheet(id, minimumFrames);
        // button.cpp uses a two-frame CLX overlay or the original fifteen-frame PCX strip.
        if (catalog.TryGetSheet("ui_art/dvl_but_sml", out _))
            RequireSheet("ui_art/dvl_but_sml", 2);
        else
            RequireSheet("ui_art/but_sml", 15);
        foreach (var metrics in FontMetrics)
            if (!catalog.TryGetFont(metrics.Size, out var actual) || actual != metrics)
                throw new InvalidDataException($"Native UI catalog is missing correct size-{metrics.Size} font metrics.");
        foreach (var id in FontPages(NativeUiPackWriter.LocalFonts(assetsDirectory)))
            RequireSheet(id, 256);
        foreach (var name in FontTranslations)
            if (catalog.Translation($"fonts/{name}.trn").IsEmpty)
                throw new InvalidDataException($"Native UI catalog is missing font translation '{name}'.");

        void RequireSheet(string id, int minimumFrames)
        {
            if (!catalog.TryGetSheet(id, out var sheet) || sheet.Frames.Count < minimumFrames)
                throw new InvalidDataException($"Native UI catalog is missing required frames for '{id}'.");
        }
    }

    internal static IEnumerable<(string Id, int Frames)> RequiredSheets()
    {
        foreach (var (id, _, frames) in Panels) yield return (id, frames);
        foreach (var name in MenuBackgrounds) yield return ("ui_art/" + name, 1);
        foreach (var name in LoadingScreens) yield return ("gendata/" + name, 1);
        yield return ("data/charbg", 1);
        yield return ("data/charbut", 9);
        yield return ("data/spelicon", 51);
        yield return ("data/inv/objcurs", 179);
        yield return ("ui_art/heros", 1);
        foreach (var name in new[] { "logo", "smlogo" }) yield return ("ui_art/" + name, 15);
        foreach (var name in new[] { "focus", "focus16", "focus42" }) yield return ("ui_art/" + name, 8);
        foreach (var name in new[] { "cursor", "r1_gry", "lpopup", "lrpopup", "spopup", "srpopup",
            "progress-popup", "prog_bg", "prog_fil", "sb_bg", "sb_thumb" })
            yield return ("ui_art/" + name, 1);
        yield return ("ui_art/sb_arrow", 4);
    }

    private static SortedSet<string> FontPages(IEnumerable<string> localFonts)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var metrics in FontMetrics)
            ids.Add(FormattableString.Invariant($"fonts/{metrics.Size}-00"));
        foreach (var path in localFonts) {
            var id = path[..^4];
            if (FontPageName().IsMatch(id)) ids.Add(id);
        }
        return ids;
    }

    [GeneratedRegex(@"^fonts/(?:[a-zA-Z0-9_-]+/)?(?:12|22|24|30|42|46)-[a-f0-9]{2,4}$", RegexOptions.CultureInvariant)]
    private static partial Regex FontPageName();

    private static void OptionalCel(NativeUiPackWriter pack, string id, int width)
    {
        if (pack.Exists(id + ".cel", expansion: true))
            Cel(pack, id, id + ".cel", width, expansion: true);
    }

    private static void Cel(NativeUiPackWriter pack, string id, string path, int width, IReadOnlyList<int>? widths = null,
        string palette = TownPalette, bool activePalette = true, bool expansion = false, int minimumFrames = 1)
    {
        var input = pack.Read(path, expansion);
        pack.Sheet(id, input.Id, palette, activePalette, () => {
            var frames = NativeTownerCelDecoder.DecodeUiList(input.Bytes, width, widths);
            if (frames.Count < minimumFrames) throw new InvalidDataException($"Expected at least {minimumFrames} frames.");
            return frames;
        });
    }

    private static bool Clx(NativeUiPackWriter pack, string id, string path, string palette, bool activePalette, bool expansion = false)
    {
        if (!pack.Exists(path, expansion)) return false;
        var input = pack.Read(path, expansion);
        pack.Sheet(id, input.Id, palette, activePalette, () => NativeUiClxDecoder.Decode(input.Bytes));
        return true;
    }

    private static void Pcx(NativeUiPackWriter pack, string id, int frames, byte? key = null, bool embeddedPalette = false,
        bool optional = false, bool expansion = false, string? catalogId = null)
    {
        var path = id + ".pcx";
        if (optional && !pack.Exists(path, expansion)) return;
        var input = pack.Read(path, expansion);
        var sheet = NativeUiPackWriter.Decode(input.Id, () => NativePcxDecoder.Decode(input.Bytes, frames, key, readPalette: embeddedPalette));
        if (embeddedPalette)
            pack.Palette(input.Id, sheet.Palette ?? throw new InvalidDataException($"Native UI background '{path}' has no embedded palette."));
        pack.Sheet(catalogId ?? id, input.Id, embeddedPalette ? input.Id : MenuPalette, !embeddedPalette, () => sheet.Frames);
    }

    private static int[] Widths(NativeUiPackWriter pack, string path, bool expansion = false)
    {
        var input = pack.Read(path, expansion);
        return System.Text.Encoding.UTF8.GetString(input.Bytes).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(line => int.TryParse(line, NumberStyles.None, CultureInfo.InvariantCulture, out var width) && width is >= 1 and <= 640
                ? width : throw new InvalidDataException($"Invalid native cursor width in '{path}'.")).ToArray();
    }
}
