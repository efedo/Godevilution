using System.Text.RegularExpressions;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Every base-game spell the host has, sent with the host's ID, against the native tables. */
public sealed class NativeSpellIdTests
{
    private static readonly IReadOnlyList<TsvRow> Native = Rows("assets", "txtdata", "spells", "spelldat.tsv");
    private static readonly NativeUiSpellInfo[] Info = Native.Select(row => new NativeUiSpellInfo(
        row["flags"].Split(',').Contains("AllowedInTown"), row.RequiredInt32("manaCost"), row.RequiredInt32("manaMultiplier"),
        row.RequiredInt32("minMana"))).ToArray();

    private static string Repository(params string[] path)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine([directory.FullName, .. path]))) directory = directory.Parent;
        return Path.Combine([directory!.FullName, .. path]);
    }

    private static IReadOnlyList<TsvRow> Rows(params string[] path) => TsvTable.Parse(path[^1], File.ReadAllText(Repository(path))).Rows;
    private static string Plain(string name) => name.Replace("_", "").Replace(" ", "").ToLowerInvariant();

    /** Host ID, native SpellID and native name, paired by the two tables' names rather than by the client's map. */
    public static TheoryData<uint, uint, string> Spells()
    {
        var data = new TheoryData<uint, uint, string>();
        foreach (var row in Rows("server", "content", "base", "spells.tsv")) {
            var symbol = row["spell_symbol"] == "resurrection" ? "resurrect" : row["spell_symbol"];
            for (var i = 0; i < Native.Count; i++)
                if (Plain(Native[i]["name"]) == Plain(symbol)) data.Add(row.RequiredUInt32("spell_id"), (uint)i + 1, Native[i]["name"]);
        }
        return data;
    }

    private static PlayerSnapshot Knows(uint spell, uint level = 3)
    {
        var player = new PlayerSnapshot { EntityId = 1, Life = 1, CharacterLevel = 20, CharacterClassId = 2, Mana = int.MaxValue, AbilitySpellId = 26 };
        player.MemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = spell, Level = level });
        return player;
    }

    private static AuthoritativeSpellSource Source(PlayerSnapshot player, uint spell)
        => AuthoritativeSpellSourceSelector.GetSources(new() { Players = { player } }).Single(source => source.SpellId == spell && source.Kind == CastSourceKind.MemorizedSpell);

    [Fact]
    public void EveryHostSpellIsCovered()
    {
        var hosted = Rows("server", "content", "base", "spells.tsv").Where(row => row.RequiredUInt32("native_spell_id") <= 36).ToArray();
        Assert.Equal(29, hosted.Length);
        Assert.Equal(hosted.Select(row => (row.RequiredUInt32("spell_id"), row.RequiredUInt32("native_spell_id"))).Order(),
            Spells().Select(row => (row.Data.Item1, row.Data.Item2)).Order());
        // The class skills have no spells.tsv row.
        foreach (var skill in new uint[] { 5, 26, 27, 28 }) {
            Assert.Equal(skill, NativeSpellIds.ToNative(skill, CastSourceKind.Ability));
            Assert.Equal(skill, NativeSpellIds.ToHost(skill, CastSourceKind.Ability));
        }
        // A native ID the host uses for another spell names no host spell.
        Assert.Equal(0u, NativeSpellIds.ToHost(16));
        Assert.Equal(0u, NativeSpellIds.ToHost(5));
    }

    [Theory]
    [MemberData(nameof(Spells))]
    public void SpellsShowTheirOwnIconNameManaAndTownRule(uint host, uint native, string name)
    {
        var player = Knows(host);
        var source = Source(player, host);
        // SpellITbl and the SpellIcon order from the native source.
        var icons = File.ReadAllText(Repository("legacy-native", "ui", "panel", "spell_icons.cpp"));
        var icon = Regex.Matches(icons, @"/\* SpellID::\w+\s*\*/ SpellIcon::(\w+)")[(int)native].Groups[1].Value;
        var header = File.ReadAllText(Repository("legacy-native", "ui", "panel", "spell_icons.hpp"));
        var order = Regex.Match(header, @"enum class SpellIcon[^{]*\{([^}]*)\}").Groups[1].Value
            .Split(',').Select(value => Regex.Replace(value, @"//.*|/\*.*?\*/", "").Trim()).Where(value => value.Length > 0).ToList();
        Assert.Equal(order.IndexOf(icon), NativeSpellIconPresentation.Frame(source, 51));

        Assert.Equal(name, NativeInfoBoxNames.At(NativeInfoBoxNames.Spells, NativeSpellIds.ToNative(source)));
        var row = Native[(int)native - 1];
        var info = NativeSpellIds.Info(Info, source);
        Assert.Equal((row["flags"].Split(',').Contains("AllowedInTown"), row.RequiredInt32("manaCost")), (info!.Value.TownAllowed, info.Value.Mana));
        // The book's mana line, from the row itself (GetManaAmount at level 3).
        var mana = native is 2 or 34 ? 5 + 2 * 20 : row.RequiredInt32("manaCost");
        var saved = native switch { 1 => row.RequiredInt32("manaMultiplier"), 32 => 2 * (row.RequiredInt32("manaCost") / 8), _ => 2 * row.RequiredInt32("manaMultiplier") };
        Assert.Equal($"Mana: {Math.Max(Math.Max(0, mana - saved), row.RequiredInt32("minMana"))}", NativeSpellbookDetails.Describe(source, player, info).Detail);
        Assert.Equal(NativeSpellbookDetails.Power(native, player, 3), NativeSpellbookDetails.Describe(source, player, info).Power);
        // In town, with and without the pack's data.
        var expected = info.Value.TownAllowed ? NativeSpellColor.Spell : NativeSpellColor.Invalid;
        Assert.Equal(expected, NativeSpellIconPresentation.Color(source, player, info));
        Assert.Equal(expected, NativeSpellIconPresentation.Color(source, player, null));
    }

    [Theory]
    [MemberData(nameof(Spells))]
    public void TheSpeedbookListsEverySpellAndGivesBackItsHostId(uint host, uint native, string name)
    {
        Assert.NotEmpty(name);
        var player = Knows(host);
        var masks = new ulong[NativeSpeedbook.TypeCount];
        NativeSpeedbook.Masks(player, [Source(player, host)], masks);
        var (x, y) = NativeSpeedbook.Cursor(masks, native, NativeSpellColor.Spell);
        List<NativeSpeedbookItem> items = [];
        NativeSpeedbook.Layout(masks, x, y, items);
        Assert.Equal([26u, native], items.Select(item => item.SpellId));
        var selected = NativeSpeedbook.Selection(items, player.AbilitySpellId);
        Assert.Equal((host, CastSourceKind.MemorizedSpell), selected);
        Assert.Equal(3, NativeSpeedbook.SpellLevel(player, NativeSpeedbook.HostSpell(items[1])));

        // Quick spells store the host ID, as they always have: text written before this change still means this spell.
        var saved = new Store { Text = $"{host}:{(int)CastSourceKind.MemorizedSpell},,,,,,,,,,," };
        var hotkeys = NativeSpellHotkeys.Load(saved, "hero");
        Assert.Equal(0, hotkeys.SlotOf(selected!.Value.SpellId, selected.Value.Kind));
        AuthoritativeSpellSource? readied = null;
        hotkeys.Activate(0, [Source(player, host)], false, (source, _) => readied = source, _ => { });
        Assert.Equal(host, readied!.SpellId);
        var written = new NativeSpellHotkeys();
        written.SetSpeedSpell(0, selected.Value.SpellId, selected.Value.Kind);
        var store = new Store();
        written.Save(store, "hero");
        Assert.Equal(saved.Text, store.Text);
    }

    [Theory]
    [MemberData(nameof(Spells))]
    public void TheBookKeepsNativePages(uint host, uint native, string name)
    {
        // SpellPages from the native source, base game pages only.
        var text = File.ReadAllText(Repository("legacy-native", "ui", "panel", "spell_book.cpp"));
        var pages = Regex.Match(text, @"SpellPages\[SpellBookPages\]\[SpellBookPageEntries\] = \{(.*?)\n\};", RegexOptions.Singleline).Groups[1].Value;
        var spells = Regex.Matches(pages, @"SpellID::(\w+)").Select(match => Plain(match.Groups[1].Value)).Take(28).ToList();
        var place = spells.IndexOf(Plain(name));
        var player = Knows(host);
        var found = Enumerable.Range(0, 28).Where(i => i != 0
            && AuthoritativeSpellSourceSelector.GetSpellbookSource(player, [], NativeSpellbookDetails.PageSpell(i / 7, i % 7))?.SpellId == host).ToArray();
        Assert.Equal(place < 0 ? [] : [place], found);
        if (place >= 0) Assert.Equal(native, NativeSpellbookDetails.Pages[place / 7][place % 7]);
    }

    [Fact]
    public void ItemTextNamesTheRightSpell()
    {
        const string target = "Right-click to read, then\nleft-click to target", read = "Right-click to read";
        static string Misc(ItemStateSnapshot item)
        {
            var lines = new List<string>();
            NativeInfoBox.ItemMisc(item, lines);
            return string.Join('|', lines);
        }
        Assert.Equal(target, Misc(new() { MiscId = NativeInfoBox.MiscScroll, SpellId = 39 }));
        Assert.Equal(target, Misc(new() { MiscId = NativeInfoBox.MiscScroll, ItemActionKind = ItemActionKind.Identify }));
        Assert.Equal(read, Misc(new() { MiscId = NativeInfoBox.MiscScroll, SpellId = 10 }));
        // A staff of Guardian (host 7) is not one of Town Portal.
        Assert.Equal("40 Guardian charges", NativeInfoBox.Power(66, new() { MaxCharges = 40, SpellId = 7 }));
        Assert.Equal("40 Holy Bolt charges", NativeInfoBox.Power(66, new() { MaxCharges = 40, SpellId = 5 }));
    }

    private sealed class Store : IClientSettingsStore
    {
        public string Text { get; set; } = "";
        public bool TryGetInt(string section, string key, out int value) { value = 0; return false; }
        public void SetInt(string section, string key, int value) { }
        public bool TryGetString(string section, string key, out string value) { value = Text; return true; }
        public void SetString(string section, string key, string value) => Text = value;
    }
}
