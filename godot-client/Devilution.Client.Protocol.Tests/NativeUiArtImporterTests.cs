using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeUiArt;
using Godevilution.Tools.Archive;
using Xunit;
using static Devilution.Client.PresentationAssets.NativeUiCatalogFormat;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeUiArtImporterTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-ui-art-").FullName;
    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void VanillaInputsPublishACompletePackWithNativeMetricsAndMenuColorKeys()
    {
        var source = Path.Combine(root, "inputs");
        WriteVanillaInputs(source);
        var output = Path.Combine(root, "published");
        var imported = NativeUiArtCompiler.Import(new(source, output));
        var pack = NativeUiPack.OpenDirectory(output);
        Assert.Equal(imported.PackId, pack.Catalog.Data.PackId);
        Assert.True(File.Exists(Path.Combine(output, ".gdignore")));
        Assert.True(pack.Catalog.TryGetSheet("data/charbg", out var character));
        Assert.Equal("data/char.cel", character.Source);
        Assert.True(pack.Catalog.TryGetSheet("data/spelicon", out var spellIcon));
        Assert.Equal("ctrlpan/spelicon.cel", spellIcon.Source);
        Assert.True(pack.Catalog.TryGetSheet("data/inv/objcurs", out var cursors));
        Assert.Equal(179, cursors.Frames.Count);
        Assert.True(pack.Catalog.TryGetSheet("data/textbox", out var dialogue));
        Assert.Equal(591, Assert.Single(dialogue.Frames).Width);
        Assert.False(pack.Catalog.TryGetSheet("data/dirtybuc", out _));
        Assert.False(pack.Catalog.TryGetSheet("ui_art/hf_logo1", out _));
        Assert.False(pack.Catalog.TryGetSheet("nlevels/cutl5", out _));

        Assert.Equal(0, pack.LoadIndices("ui_art/focus")[1]); // 250 is transparent for focus.
        Assert.Equal(255, pack.LoadIndices("ui_art/but_sml")[1]); // Button strips have no color key.
        Assert.Equal(0, pack.LoadIndices("ui_art/spopup")[1]);
        Assert.Equal(255, pack.LoadIndices("ui_art/progress-popup")[1]);
        Assert.Equal(255, pack.LoadIndices("ui_art/title")[1]); // Opaque zero is legal.
        Assert.True(pack.Catalog.TryGetSheet("gendata/cut2", out var cut));
        Assert.Equal("gendata/cut2.pal", cut.Palette);
        Assert.False(cut.UsesActivePalette);

        Assert.Equal(NativeAutomapTables.CellCount, pack.Catalog.Automap(0)!.TownTiles!.Length);
        Assert.Equal((byte)NativeMapType.FenceHorizontal, pack.Catalog.Automap(8)!.Definitions[42 * 2]);
        Assert.Equal(2000U, pack.Catalog.NextLevelExperience(1));
        Assert.Null(pack.Catalog.NextLevelExperience(50));
        Assert.Equal("Sample quest", pack.Catalog.QuestTitle(3001));
        Assert.Equal(new NativeUiSpellInfo(false, 6, 1, 3), pack.Catalog.SpellInfo(1));
        Assert.True(pack.Catalog.SpellInfo(2)!.Value.TownAllowed);
        Assert.True(pack.Catalog.TryGetFont(12, out var metrics));
        Assert.Equal(new NativeUiFontMetrics(12, 12, 16, -3, 1), metrics);
        Assert.Equal(4, pack.Catalog.Glyph(12, 'A')!.Advance);
        Assert.Equal(7, pack.Catalog.Glyph(12, 'A', "tr")!.Advance);
        Assert.Equal(2, pack.Catalog.Glyph(12, ' ', "tr")!.Advance);
        Assert.Equal(pack.Catalog.Glyph(12, '?'), pack.Catalog.Glyph(12, 0x12345));
        Assert.Null(pack.Catalog.Glyph(12, 0x200b));
        Assert.Null(pack.Catalog.Glyph(12, 0xd800));

        var duplicate = NativeUiArtCompiler.Import(new(source, Path.Combine(root, "duplicate")));
        Assert.Equal(imported.PackId, duplicate.PackId);
    }

    [Fact]
    public void NativeTwoFrameButtonOverrideCanReplaceTheFifteenFrameArchiveStrip()
    {
        var source = Path.Combine(root, "inputs");
        WriteVanillaInputs(source);
        File.Delete(Path.Combine(source, "ui_art/but_sml.pcx"));
        var frame = NativeUiTestImages.Clx(2, 1, [254, 1, 2]);
        File.WriteAllBytes(Path.Combine(source, "ui_art/dvl_but_sml.clx"), NativeUiTestImages.List([frame, frame]));
        var output = Path.Combine(root, "published");
        NativeUiArtCompiler.Import(new(source, output));
        Assert.True(NativeUiPack.OpenDirectory(output).Catalog.TryGetSheet("ui_art/dvl_but_sml", out var buttons));
        Assert.Equal(2, buttons.Frames.Count);
    }

    [Theory]
    [InlineData("ctrlpan/panel8.cel", false)]
    [InlineData("ui_art/title.pcx", true)]
    [InlineData("gendata/cut2.pal", true)]
    [InlineData("fonts/30-00.clx", true)]
    public void RequiredInvalidSourcesDoNotPublishPartialPacks(string path, bool corrupt)
    {
        var source = Path.Combine(root, "inputs");
        WriteVanillaInputs(source);
        var file = Path.Combine(source, path);
        if (corrupt) File.WriteAllBytes(file, [0x0a, 1, 2]); else File.Delete(file);
        var output = Path.Combine(root, "published");
        Assert.Contains(path, Assert.Throws<InvalidDataException>(() => NativeUiArtCompiler.Import(new(source, output))).Message);
        Assert.False(Directory.Exists(output));
        Assert.Empty(Directory.EnumerateDirectories(root, ".published.staging-*"));
    }

    [Theory(Explicit = true)]
    [Trait("Category", "Slow")]
    [InlineData(false)] [InlineData(true)]
    public void UserArchivePublishesSupportedUiWithMatchingActiveAndLoadingPaletteSources(bool withExpansion)
    {
        var diablo = Environment.GetEnvironmentVariable("GODEVILUTION_UI_ART_ARCHIVE");
        var hellfire = Environment.GetEnvironmentVariable("GODEVILUTION_UI_ART_EXPANSION");
        if (!File.Exists(diablo) || withExpansion && !File.Exists(hellfire))
            Assert.Skip("Set GODEVILUTION_UI_ART_ARCHIVE and, for the expansion case, GODEVILUTION_UI_ART_EXPANSION.");
        using var archive = MpqArchive.Open(diablo!);
        using var expansion = withExpansion ? MpqArchive.Open(hellfire!) : null;
        var source = new NativeArchiveSource(archive);
        var output = Path.Combine(root, "private");
        var assets = RepositoryAssets();
        var result = NativeUiArtCompiler.Import(new(assets, output, source, expansion is null ? null : new(expansion)));
        var pack = NativeUiPack.OpenDirectory(output);
        pack.Preflight();

        Assert.True(result.Sheets >= 100 && result.FontPages >= 50);
        Assert.Equal(5, pack.Catalog.Data.Automaps!.Count);
        Assert.True(pack.Catalog.TryGetSheet("ctrlpan/panel8", out var panel));
        Assert.Equal(new NativeUiFrame(0, 0, 640, 144), Assert.Single(panel.Frames));
        Assert.True(pack.Catalog.TryGetSheet("data/inv/objcurs", out var cursors));
        Assert.Equal(179, cursors.Frames.Count);
        Assert.True(pack.Catalog.TryGetSheet("ui_art/logo", out var logo));
        Assert.Equal(15, logo.Frames.Count);
        Assert.True(pack.Catalog.TryGetSheet("data/textbox", out var dialogue));
        Assert.Equal(591, Assert.Single(dialogue.Frames).Width);
        Assert.True(pack.Catalog.TryGetSheet("data/dirtybuc", out _));
        Assert.True(pack.Catalog.TryGetSheet("data/dirtybucp", out _));
        Assert.True(pack.Catalog.TryGetSheet("data/monstertags", out _));
        Assert.True(pack.Catalog.TryGetSheet("data/charbg", out var character));
        Assert.Equal("data/charbg.clx", character.Source);
        foreach (var cut in new[] { "cutstart", "cuttt", "cutl1d", "cut2", "cut3", "cut4", "cutportl", "cutportr", "cutgate" }) {
            Assert.True(pack.Catalog.TryGetSheet("gendata/" + cut, out var screen));
            Assert.Equal(new NativeUiFrame(0, 0, 640, 480), Assert.Single(screen.Frames));
            Assert.Equal(source.Read(screen.Palette), pack.Catalog.Palette(screen.Palette).ToArray());
        }
        Assert.Equal(withExpansion, pack.Catalog.TryGetSheet("ui_art/hf_logo1", out _));
        Assert.Equal(withExpansion, pack.Catalog.TryGetSheet("nlevels/cutl5", out _));
        Assert.True(pack.Catalog.Glyph(24, 'A')!.Advance > 0);
    }

    private static string RepositoryAssets()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "assets", "fonts", "12-00.clx")))
                return Path.Combine(directory.FullName, "assets");
        throw new DirectoryNotFoundException("Bundled native fonts were not found.");
    }

    private static void WriteVanillaInputs(string root)
    {
        void Source(string path, byte[] bytes)
        {
            var file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
        }
        byte[] CelFrame(int width)
        {
            var result = new List<byte> { 1, 0 };
            var left = width - 1;
            while (left > 0) {
                var run = Math.Min(128, left);
                result.Add((byte)(256 - run)); left -= run;
            }
            return result.ToArray();
        }
        void Cel(string path, int width, int count = 1) => Source(path + ".cel",
            NativeUiTestImages.List(Enumerable.Repeat(CelFrame(width), count).ToArray()));
        void Pcx(string path, int height, byte color, byte[]? palette = null) => Source("ui_art/" + path + ".pcx",
            NativeUiTestImages.Pcx(1, height, 1, Enumerable.Repeat<byte>(0xc1, height).SelectMany(value => new[] { value, color }).ToArray(), palette));

        var townMap = new byte[4 + NativeAutomapTables.CellCount * 2];
        townMap[0] = townMap[2] = 40;
        Source(NativeAutomapTables.TownLayoutPath, townMap);
        for (var family = 0; family <= 4; family++)
            Source(NativeAutomapTables.AmpPath(family), new byte[192 * 2]);

        Source("txtdata/Experience.tsv", System.Text.Encoding.UTF8.GetBytes("Level\tExperience\n"
            + string.Join('\n', Enumerable.Range(1, 50).Select(i => $"{i}\t{i * 2000}"))));
        Source("txtdata/quests/questdat.tsv", System.Text.Encoding.UTF8.GetBytes("qdlvl\tqlstr\n1\tSample quest\n"));

        Source("txtdata/spells/spelldat.tsv", System.Text.Encoding.UTF8.GetBytes(
            "flags\tmanaCost\tmanaMultiplier\tminMana\nFire,Targeted\t6\t1\t3\nMagic,AllowedInTown\t5\t3\t1\n"));
        byte[] rgb = new byte[768];
        Source(TownPalette, rgb); Source(MenuPalette, rgb);
        Source("plrgfx/infra.trn", new byte[256]);
        Source("gendata/pause.trn", new byte[256]);
        for (var family = 1; family <= 4; family++)
            for (var variant = 1; variant <= 4; variant++) Source($"levels/l{family}data/l{family}_{variant}.pal", rgb);

        foreach (var path in new[] { "ctrlpan/panel8", "ctrlpan/talkpanl" }) Cel(path, 640);
        Cel("ctrlpan/p8bulbs", 88, 2); Cel("ctrlpan/panel8bu", 71, 9); Cel("ctrlpan/p8but2", 33, 6);
        Cel("ctrlpan/talkbutt", 61, 6); Cel("ctrlpan/golddrop", 261); Cel("items/duricons", 32, 16);
        foreach (var path in new[] { "data/char", "data/quest", "data/inv/inv", "data/inv/inv_rog", "data/inv/inv_sor", "data/spellbk" })
            Cel(path, 320);
        Source("data/charbut.cel", NativeUiTestImages.List([CelFrame(95), ..Enumerable.Repeat(CelFrame(41), 8)]));
        Cel("data/spellbkb", 76, 5); Cel("data/spelli2", 37, 43); Cel("ctrlpan/spelicon", 56, 51);
        Cel("data/textbox", 591); Cel("data/textbox2", 271); Cel("data/textslid", 12, 14); Cel("data/pentspn2", 12, 8);
        Cel("data/diabsmal", 296); Cel("data/pentspin", 48, 8); Cel("data/option", 27); Cel("data/optbar", 287);
        Cel("data/inv/objcurs", 19, 179);
        Source("data/inv/objcurs-widths.txt", System.Text.Encoding.ASCII.GetBytes(string.Join('\n', Enumerable.Repeat("19", 179))));

        foreach (var screen in new[] { "title", "mainmenu", "selhero", "selgame", "selconn", "credits" }) Pcx(screen, 1, 0, rgb);
        foreach (var screen in new[] { "logo", "smlogo", "but_sml" }) Pcx(screen, 15, 250);
        foreach (var screen in new[] { "focus", "focus16", "focus42" }) Pcx(screen, 8, 250);
        foreach (var screen in new[] { "cursor", "r1_gry", "lpopup", "lrpopup", "spopup", "srpopup", "prog_bg", "prog_fil", "sb_bg", "sb_thumb" })
            Pcx(screen, 1, 255);
        Pcx("sb_arrow", 4, 255); Pcx("heros", 4 * 76, 1);

        foreach (var cut in new[] { "cutstart", "cuttt", "cutl1d", "cut2", "cut3", "cut4", "cutportl", "cutportr", "cutgate" }) {
            Cel("gendata/" + cut, 640);
            Source($"gendata/{cut}.pal", rgb);
        }

        var glyphs = Enumerable.Repeat(NativeUiTestImages.Clx(4, 1, [4]), 256).ToArray();
        glyphs[' '] = NativeUiTestImages.Clx(2, 1, [2]);
        var page = NativeUiTestImages.List(glyphs);
        foreach (var size in new[] { 12, 22, 24, 30, 42, 46 }) Source($"fonts/{size}-00.clx", page);
        var localized = Enumerable.Repeat(NativeUiTestImages.Clx(0, 1, []), 256).ToArray();
        localized['A'] = NativeUiTestImages.Clx(7, 1, [7]);
        Source("fonts/tr/12-00.clx", NativeUiTestImages.List(localized));
        foreach (var trn in new[] { "goldui", "grayui", "golduis", "grayuis", "yellow", "black", "white", "whitegold",
                     "red", "blue", "orange", "buttonface", "buttonpushed", "gamedialogwhite", "gamedialogyellow", "gamedialogred" })
            Source($"fonts/{trn}.trn", new byte[256]);
    }
}
