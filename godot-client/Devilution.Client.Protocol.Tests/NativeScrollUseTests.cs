using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;
using ItemKind = Devilution.Protocol.V1.ItemPresentationKind;

namespace Devilution.Client.Protocol.Tests;

/** UseInvItem, UseItem and TryIconCurs for scrolls, and the item outlines of DrawInv, DrawInvBelt and DrawStash. */
public sealed class NativeScrollUseTests
{
    // Native IDs; Scroll maps them to the host's.
    private const uint Firebolt = 1, Healing = 2, Flash = 4, TownPortal = 7, Infravision = 9, Phasing = 10, Mushroom = 17;

    /** native_spell_id to spell_id from the host's spells.tsv. */
    private static readonly Dictionary<uint, uint> HostIds = HostSpells();

    private static Dictionary<uint, uint> HostSpells()
    {
        var rows = TsvTable.Parse("spells.tsv", File.ReadAllText(Repository("server", "content", "base", "spells.tsv"))).Rows;
        return rows.ToDictionary(row => uint.Parse(row["native_spell_id"]), row => uint.Parse(row["spell_id"]));
    }

    private static string Repository(params string[] path)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine([directory.FullName, .. path]))) directory = directory.Parent;
        return Path.Combine([directory!.FullName, .. path]);
    }

    private static ItemStateSnapshot Scroll(uint spell, ItemActionKind action = ItemActionKind.Unspecified) => new() {
        StableItemId = 40 + spell, SpellId = (int)HostIds.GetValueOrDefault(spell, spell), MiscId = NativeInfoBox.MiscScroll, ItemIndex = 25, StatFlag = true,
        SpellSourceKind = ItemSpellSourceKind.ConsumableItem, ItemActionKind = action,
    };

    private static NativeScrollUse Use(ItemStateSnapshot item, PlayerItemLocation location = PlayerItemLocation.Inventory, bool town = false)
        => NativeSpellCursor.UseScroll(item, location, town, null);

    private static AuthoritativeSpellSource Source(string key, uint spell, CastSourceKind kind = CastSourceKind.ConsumableItem)
        => new(key, "Scroll", spell, 1, kind, null);

    [Fact]
    public void TargetedSpellsAreTheNativeTablesOwn()
    {
        var rows = TsvTable.Parse("spelldat.tsv", File.ReadAllText(Repository("assets", "txtdata", "spells", "spelldat.tsv"))).Rows;
        Assert.Equal(36, rows.Count);
        for (var i = 0; i < rows.Count; i++)
            Assert.Equal(rows[i]["flags"].Split(',').Contains("Targeted"), NativeSpellCursor.Targeted((uint)i + 1));
        // Without pack metadata the town rule falls back to the same table's AllowedInTown spells.
        for (var i = 0; i < rows.Count; i++)
            Assert.Equal(rows[i]["flags"].Split(',').Contains("AllowedInTown") || i + 1 == NativeSpellCursor.Identify,
                Use(Scroll((uint)i + 1, i + 1 == NativeSpellCursor.Identify ? ItemActionKind.Identify : ItemActionKind.Unspecified), town: true) != NativeScrollUse.Nothing);
    }

    [Theory]
    [InlineData(PlayerItemLocation.Inventory)]
    [InlineData(PlayerItemLocation.Belt)]
    public void ScrollsAimWhenTargetedAndCastAtOnceOtherwise(PlayerItemLocation location)
    {
        foreach (var spell in new[] { Firebolt, TownPortal, NativeSpellCursor.Resurrect, NativeSpellCursor.HealOther, NativeSpellCursor.Telekinesis })
            Assert.Equal(NativeScrollUse.Aim, Use(Scroll(spell), location));
        foreach (var spell in new[] { Healing, Flash, Infravision, Phasing })
            Assert.Equal(NativeScrollUse.Cast, Use(Scroll(spell), location));
        // Identify has its own item cursor.
        Assert.Equal(NativeScrollUse.None, Use(Scroll(NativeSpellCursor.Identify, ItemActionKind.Identify), location));
    }

    [Fact]
    public void TownAndStashRefuseSilentlyAndOtherItemsAreLeftAlone()
    {
        Assert.Equal(NativeScrollUse.Nothing, Use(Scroll(TownPortal), town: true));
        Assert.Equal(NativeScrollUse.Nothing, Use(Scroll(Phasing), town: true));
        Assert.Equal(NativeScrollUse.Cast, Use(Scroll(Healing), town: true));
        Assert.Equal(NativeScrollUse.Aim, Use(Scroll(NativeSpellCursor.HealOther), town: true));
        // The pack's metadata wins over the built-in list.
        Assert.Equal(NativeScrollUse.Nothing, NativeSpellCursor.UseScroll(Scroll(Healing), PlayerItemLocation.Inventory, true, new(false, 5, 3, 1)));
        // UseStashItem ends on any scroll.
        Assert.Equal(NativeScrollUse.Nothing, Use(Scroll(Healing), PlayerItemLocation.Stash));

        var staff = Scroll(Firebolt);
        staff.SpellSourceKind = ItemSpellSourceKind.ChargedItem;
        Assert.Equal(NativeScrollUse.None, Use(staff));
        Assert.Equal(NativeScrollUse.None, Use(new ItemStateSnapshot { ItemIndex = (int)Mushroom }));
        Assert.Equal(NativeScrollUse.None, Use(Scroll(0)));
        Assert.Equal(NativeScrollUse.None, Use(Scroll(Firebolt), PlayerItemLocation.Equipment));
        // Too little magic: the hero refuses before the scroll is looked at.
        var hard = Scroll(Firebolt);
        hard.StatFlag = false;
        Assert.Equal(new(NativeHeroSpeech.ICantUseThisYet), NativeHeroSpeechCatalog.RefusedUse(hard));
    }

    [Fact]
    public void AWaitingScrollCastsAtAnyClickAndPanelsFollowTryIconCurs()
    {
        Assert.Equal(NativePointerMode.Teleport, NativeSpellCursor.Pointer(Firebolt));
        Assert.Equal(NativePointerMode.Teleport, NativeSpellCursor.Pointer(TownPortal));
        Assert.Equal(NativePointerMode.HealOther, NativeSpellCursor.Pointer(NativeSpellCursor.HealOther));
        foreach (var right in new[] { false, true }) {
            Assert.Equal(NativeSpellCursorClick.CastAtCursor, NativeSpellCursor.Click(TownPortal, null, right));
            Assert.Equal(NativeSpellCursorClick.CastAtCursor, NativeSpellCursor.PanelClick(TownPortal, right));
            Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.PanelClick(NativeSpellCursor.Telekinesis, right));
            Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.PanelClick(NativeSpellCursor.TrapDisarm, right));
        }
        Assert.Equal(NativeSpellCursorClick.ReleaseAndContinue, NativeSpellCursor.PanelClick(NativeSpellCursor.HealOther, false));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.PanelClick(NativeSpellCursor.HealOther, true));
        Assert.Equal(NativeSpellCursorClick.Continue, NativeSpellCursor.PanelClick(NativeSpellCursor.Identify, false));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.PanelClick(NativeSpellCursor.Identify, true));
        Assert.Equal([2u, 5u, 9u, 26u, 27u], Enumerable.Range(1, 36).Select(id => (uint)id).Where(NativeSpellCursor.CastsOverPanel));
    }

    [Fact]
    public void HostSpellIdsMapToTheNativeTable()
    {
        Assert.Equal(39u, HostIds[TownPortal]);
        foreach (var (native, host) in HostIds) Assert.Equal(native, NativeSpellIds.ToNative(host, CastSourceKind.ConsumableItem));
        // As a class skill 5 is Identify; as a spell it is Holy Bolt.
        Assert.Equal(NativeSpellCursor.Identify, NativeSpellIds.ToNative(5, CastSourceKind.Ability));
        // A readied Town Portal or Golem is a valid spell, although its host ID lies beyond the native table.
        var hero = new PlayerSnapshot { LevelId = 1 };
        Assert.Null(NativeSpellCursor.Refusal(Source("belt:0", 39), hero, null));
        Assert.Null(NativeSpellCursor.Refusal(Source("belt:0", 52), hero, null));
        Assert.Equal(NativeHeroSpeech.IDontHaveASpellReady, NativeSpellCursor.Refusal(Source("belt:0", 46), hero, null));
    }

    [Fact]
    public void AStashScrollNeverStandsInForAWaitingOne()
    {
        AuthoritativeSpellSource waiting = Source("inventory:0", Firebolt),
            stash = Source("stash:0:3", Firebolt) with { SourceItem = new() { Location = PlayerItemLocation.Stash, Slot = 3 } },
            belt = Source("belt:2", Firebolt) with { SourceItem = new() { Location = PlayerItemLocation.Belt, Slot = 2 } };
        Assert.Null(NativeSpellCursor.Current(waiting, [stash]));
        Assert.Same(belt, NativeSpellCursor.Current(waiting, [stash, belt]));
    }

    [Fact]
    public void NovaAndChainLightningAimWhereTheHostAcceptsThem()
    {
        static bool OnLevel(int x, int y) => x is >= 0 and < 112 && y is >= 0 and < 112;
        var walls = new HashSet<(int X, int Y)>();
        bool Wall(int x, int y) => walls.Contains((x, y));
        Assert.Equal((30, 24), NativeSpellAim.Reach((20, 20), (30, 24), OnLevel, Wall));
        Assert.Equal((20, 20), NativeSpellAim.Reach((20, 20), (20, 20), OnLevel, Wall));
        // Behind a wall the wall itself is the target, straight or beside the hero.
        walls.Add((25, 20));
        Assert.Equal((25, 20), NativeSpellAim.Reach((20, 20), (30, 20), OnLevel, Wall));
        walls.Add((21, 20));
        Assert.Equal((21, 20), NativeSpellAim.Reach((20, 20), (30, 20), OnLevel, Wall));
        // Off the level the last tile on it is taken.
        Assert.Equal((0, 5), NativeSpellAim.Reach((3, 5), (-6, 5), OnLevel, Wall));
        // Whatever the walls, the result passes the host's rule.
        var random = new Random(7);
        for (var round = 0; round < 400; round++) {
            walls.Clear();
            for (var i = 0; i < 60; i++) walls.Add((random.Next(12, 29), random.Next(12, 29)));
            var target = NativeSpellAim.Reach((20, 20), (random.Next(-4, 45), random.Next(-4, 45)), OnLevel, Wall);
            Assert.True(OnLevel(target.X, target.Y) && NativeSpellAim.Clear((20, 20), target, Wall));
        }
        Assert.True(NativeSpellAim.AnyTile(NativeSpellIds.ToNative(HostIds[14])) && NativeSpellAim.AnyTile(NativeSpellIds.ToNative(HostIds[18])));
        Assert.False(NativeSpellAim.AnyTile(Flash));
    }

    [Fact]
    public void AWaitingScrollFollowsItsSpellToAnotherScroll()
    {
        var waiting = Source("inventory:3", Firebolt);
        AuthoritativeSpellSource moved = Source("belt:0", Firebolt), staff = Source("equipment:4", Firebolt, CastSourceKind.ChargedItem);
        Assert.Same(waiting, NativeSpellCursor.Current(Source("inventory:3", Firebolt), [staff, moved, waiting]));
        Assert.Same(moved, NativeSpellCursor.Current(waiting, [staff, Source("inventory:3", Flash), moved]));
        Assert.Null(NativeSpellCursor.Current(waiting, [staff]));
        Assert.Null(NativeSpellCursor.Current(waiting, []));
    }

    [Fact]
    public void HoveredItemsUseGetOutlineColor()
    {
        static int Colour(int magical, bool usable = true, ItemKind kind = ItemKind.Unspecified, bool check = true)
            => NativeItemHighlight.OutlineColor(new ItemStateSnapshot { Magical = magical, StatFlag = usable, PresentationKind = kind }, check);
        Assert.Equal((245, 181, 197), (Colour(0), Colour(1), Colour(2)));
        Assert.Equal(197, Colour(0, kind: ItemKind.Gold));
        // Red replaces every quality, but floor items are not checked.
        Assert.Equal((229, 229, 229), (Colour(0, false), Colour(1, false), Colour(2, false)));
        Assert.Equal(181, Colour(1, false, check: false));
    }

    [Fact]
    public void IconOutlinesKeepColourZeroUnlikeWorldOutlines()
    {
        // One opaque pixel of palette index 0: no outline in the world, all four neighbours around an icon.
        var mask = NativeAtlasOpacity.FromRgba(1, 1, [0, 0, 0, 255], [0]);
        Assert.All(mask.Outline(0, 0, 1, 1)!, value => Assert.Equal(0, value));
        Assert.Equal([0, 255, 0, 255, 0, 255, 0, 255, 0], mask.Outline(0, 0, 1, 1, skipColorZero: false)!);
    }
}
