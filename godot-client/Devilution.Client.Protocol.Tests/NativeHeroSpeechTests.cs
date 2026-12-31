using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Hero lines, the readied-spell checks and spell cursors, and the inventory's palette drawing. */
public sealed class NativeHeroSpeechTests
{
    private static readonly string TextData = FindTextData();

    private static string FindTextData()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (Directory.Exists(Path.Combine(directory.FullName, "assets", "txtdata", "classes")))
                return Path.Combine(directory.FullName, "assets", "txtdata");
        throw new DirectoryNotFoundException("assets/txtdata");
    }

    private static TsvTable Table(params string[] path) => TsvTable.Parse(path[^1], File.ReadAllText(Path.Combine([TextData, .. path])));

    [Fact]
    public void EveryLineIsTheClassClipOfTheNativeTablesAndTheAudioPack()
    {
        // The importer requires every row of effects.tsv, so an existing pack already has these clips.
        var effects = Table("sound", "effects.tsv").Rows.Select(row => "sfx/" + row["id"]).ToHashSet(StringComparer.Ordinal);
        string[] classes = ["warrior", "rogue", "sorcerer"];
        for (uint cls = 0; cls < classes.Length; cls++) {
            var sounds = Table("classes", classes[cls], "sounds.tsv").Rows.ToDictionary(row => row["speech"], row => row["sfx"]);
            foreach (var speech in Enum.GetValues<NativeHeroSpeech>()) {
                var clips = NativeHeroSpeechCatalog.Clips(cls, speech);
                Assert.Equal("sfx/" + sounds[speech.ToString()], clips[0]);
                Assert.All(clips, clip => Assert.Contains(clip, effects));
            }
        }
        Assert.Empty(NativeHeroSpeechCatalog.Clips(3, NativeHeroSpeech.NotEnoughMana));
    }

    [Fact]
    public void SayVariesTheWarriorLinesThatRndSfxListsAndSaySpecificDoesNot()
    {
        NativeHeroLine say = new(NativeHeroSpeech.IHaveNoRoom), specific = say with { Specific = true };
        Assert.Equal(["sfx/Warrior15", "sfx/Warrior15b", "sfx/Warrior15c"],
            Enumerable.Range(0, 3).Select(roll => NativeHeroSpeechCatalog.Clip(0, say, roll)));
        Assert.Equal("sfx/Warrior15", NativeHeroSpeechCatalog.Clip(0, specific, 2));
        Assert.Equal("sfx/Rogue15", NativeHeroSpeechCatalog.Clip(1, say, 2));
        Assert.Equal("sfx/Warrior13", NativeHeroSpeechCatalog.Clip(0, new(NativeHeroSpeech.ICantUseThisYet), -1));
        Assert.NotNull(NativeHeroSpeechCatalog.Clip(0, say, int.MinValue));
        Assert.Null(NativeHeroSpeechCatalog.Clip(5, say, 0));
    }

    [Fact]
    public void RefusedItemsSpeakAndTheRestAreUsed()
    {
        static ItemStateSnapshot Item(int index, bool usable = true) => new() { ItemIndex = index, StatFlag = usable };
        Assert.Equal(new(NativeHeroSpeech.NowThatsOneBigMushroom, DelayTicks: 10), NativeHeroSpeechCatalog.RefusedUse(Item(17)));
        Assert.Equal(new(NativeHeroSpeech.ThatDidntDoAnything, DelayTicks: 10), NativeHeroSpeechCatalog.RefusedUse(Item(19)));
        Assert.True(NativeHeroSpeechCatalog.PlaysBookSound(Item(19)));
        Assert.Equal(new(NativeHeroSpeech.ICantUseThisYet), NativeHeroSpeechCatalog.RefusedUse(Item(114, usable: false)));
        Assert.Null(NativeHeroSpeechCatalog.RefusedUse(Item(114)));
        // isUsable is tested before CanUseItem: an unusable sword says nothing.
        Assert.Null(NativeHeroSpeechCatalog.RefusedUse(Item(50, usable: false)));
        var items = Table("items", "itemdat.tsv").Rows.Select(row => row["id"]).ToArray();
        Assert.Equal(("IDI_MUSHROOM", "IDI_FUNGALTM"), (items[17], items[19]));
    }

    [Fact]
    public void ADelayedLineWaitsForItsTicksAndIsReplacedByTheNext()
    {
        var delayed = new NativeDelayedSpeech();
        delayed.Schedule(new(NativeHeroSpeech.ThatDidntDoAnything, DelayTicks: 10), 100);
        Assert.Null(delayed.Take(109));
        delayed.Schedule(new(NativeHeroSpeech.NowThatsOneBigMushroom, DelayTicks: 10), 105);
        Assert.Null(delayed.Take(110));
        Assert.Equal(NativeHeroSpeech.NowThatsOneBigMushroom, delayed.Take(115));
        Assert.Null(delayed.Take(200));
        delayed.Schedule(new(NativeHeroSpeech.ThatDidntDoAnything, DelayTicks: 10), 1);
        delayed.Clear();
        Assert.Null(delayed.Take(500));
    }

    [Fact]
    public void ARefusedAutomaticMoveSpeaksOnceThroughRetries()
    {
        var moves = new NativeMoveSpeech();
        moves.Sent(0, NativeHeroSpeech.IHaveNoRoom);
        Assert.Null(moves.Complete(0, accepted: false));
        moves.Sent(4, NativeHeroSpeech.IHaveNoRoom);
        moves.Retry(4, 9);
        Assert.Null(moves.Complete(4, accepted: false));
        Assert.Equal(NativeHeroSpeech.IHaveNoRoom, moves.Complete(9, accepted: false));
        Assert.Null(moves.Complete(9, accepted: false));
        moves.Sent(10, NativeHeroSpeech.ICantDoThat);
        Assert.Null(moves.Complete(10, accepted: true));
    }

    private static AuthoritativeSpellSource Spell(uint id, uint level = 1, CastSourceKind kind = CastSourceKind.MemorizedSpell)
        => new($"{kind}:{id}", "Spell", id, level, kind, null, SpellTargetingKind.Tile);

    [Fact]
    public void CheckPlrSpellRefusesInNativeOrder()
    {
        var player = new PlayerSnapshot { LevelId = 1, CharacterClassId = 0, CharacterLevel = 1, Mana = 6 * 64, Life = 64 };
        var firebolt = new NativeUiSpellInfo(TownAllowed: false, Mana: 6, ManaAdjustment: 1, MinimumMana: 3);
        Assert.Equal(NativeHeroSpeech.IDontHaveASpellReady, NativeSpellCursor.Refusal(null, player, null));
        Assert.Equal(NativeHeroSpeech.IDontHaveASpellReady, NativeSpellCursor.Refusal(Spell(0), player, null));
        Assert.Null(NativeSpellCursor.Refusal(Spell(1), player, firebolt));
        Assert.Equal(NativeHeroSpeech.ICantCastThatYet, NativeSpellCursor.Refusal(Spell(1, level: 0), player, firebolt));
        player.Mana--;
        Assert.Equal(NativeHeroSpeech.NotEnoughMana, NativeSpellCursor.Refusal(Spell(1), player, firebolt));
        // Scrolls, staffs and skills use no mana.
        foreach (var kind in new[] { CastSourceKind.ConsumableItem, CastSourceKind.ChargedItem, CastSourceKind.Ability })
            Assert.Null(NativeSpellCursor.Refusal(Spell(1, kind: kind), player, firebolt));
        // The town rule comes before the level and mana, and applies to every source.
        player.LevelId = 0;
        Assert.Equal(NativeHeroSpeech.ICantCastThatHere, NativeSpellCursor.Refusal(Spell(1, level: 0), player, firebolt));
        Assert.Equal(NativeHeroSpeech.ICantCastThatHere, NativeSpellCursor.Refusal(Spell(1, kind: CastSourceKind.ConsumableItem), player, null));
        Assert.Null(NativeSpellCursor.Refusal(Spell(2, kind: CastSourceKind.ConsumableItem), player, null));
        // An item that blocks mana.
        player.LevelId = 1;
        player.Mana = 64 * 100;
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 1, State = new ItemStateSnapshot { StatFlag = true, Flags = 1u << 27 } });
        Assert.Equal(NativeHeroSpeech.NotEnoughMana, NativeSpellCursor.Refusal(Spell(1), player, firebolt));
    }

    [Fact]
    public void SpellCursorsWaitForTheirTarget()
    {
        static NativePickCandidate Hit(NativeHoverKind kind) => new(kind, 9, 5, 5, NativeCursorPick.BottomMiddle);
        Assert.True(NativeSpellCursor.Arms(NativeSpellCursor.Resurrect, CastSourceKind.ConsumableItem));
        Assert.True(NativeSpellCursor.Arms(NativeSpellCursor.HealOther, CastSourceKind.MemorizedSpell));
        Assert.True(NativeSpellCursor.Arms(NativeSpellCursor.ItemRepair, CastSourceKind.Ability));
        Assert.False(NativeSpellCursor.Arms(NativeSpellCursor.Identify, CastSourceKind.ConsumableItem));
        Assert.False(NativeSpellCursor.Arms(1, CastSourceKind.MemorizedSpell));
        Assert.True(NativeSpellCursor.PlayerOnly(NativePointerMode.HealOther) && NativeSpellCursor.PlayerOnly(NativePointerMode.Resurrect));
        Assert.False(NativeSpellCursor.PlayerOnly(NativePointerMode.Telekinesis) || NativeSpellCursor.PlayerOnly(null));

        foreach (var spell in new[] { NativeSpellCursor.HealOther, NativeSpellCursor.Resurrect })
            foreach (var right in new[] { false, true }) {
                Assert.Equal(NativeSpellCursorClick.Cast, NativeSpellCursor.Click(spell, Hit(NativeHoverKind.Player), right));
                // A miss: the left click walks with the cursor up, the right click puts the hand back.
                var miss = right ? NativeSpellCursorClick.Release : NativeSpellCursorClick.Continue;
                Assert.Equal(miss, NativeSpellCursor.Click(spell, null, right));
                Assert.Equal(miss, NativeSpellCursor.Click(spell, Hit(NativeHoverKind.Object), right));
            }
        Assert.Equal(NativeSpellCursorClick.Cast, NativeSpellCursor.Click(NativeSpellCursor.Telekinesis, Hit(NativeHoverKind.Item), false));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.Click(NativeSpellCursor.Telekinesis, Hit(NativeHoverKind.Player), false));
        Assert.Equal(NativeSpellCursorClick.ReleaseAndContinue, NativeSpellCursor.Click(NativeSpellCursor.TrapDisarm, Hit(NativeHoverKind.Object), false));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.Click(NativeSpellCursor.TrapDisarm, Hit(NativeHoverKind.Object), true));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.Click(NativeSpellCursor.TrapDisarm, null, false));
        Assert.Equal(NativeSpellCursorClick.Release, NativeSpellCursor.Click(NativeSpellCursor.ItemRepair, Hit(NativeHoverKind.Object), false));
    }

    [Fact]
    public void SpellLevelsReadBothSpellListsWithoutAllocating()
    {
        var player = new PlayerSnapshot {
            MemorizedSpells = { new PlayerSpellLevelSnapshot { SpellId = 1, Level = 2 } },
            ZeroLevelMemorizedSpells = { new PlayerSpellLevelSnapshot { SpellId = 6 } },
            Equipment = { new EquippedItemSnapshot { Slot = 1, State = new ItemStateSnapshot { StatFlag = true, SpellLevelAdd = 3 } } },
        };
        Assert.Equal((5L, 3L, 3L), (NativeSpeedbook.SpellLevel(player, 1), NativeSpeedbook.SpellLevel(player, 6), NativeSpeedbook.SpellLevel(player, 9)));
        long total = 0;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) total += NativeSpeedbook.SpellLevel(player, 6);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(300, total);
    }

    [Fact]
    public void SlotBacksRecolourTheGreyRampByQuality()
    {
        byte At(int magical, int index) => NativeUiSlotBack.Find(NativeInventoryRaster.SlotBack(magical)).Span[index];
        // PAL16_GRAY 240 becomes one past the start of the ramp: beige 160, blue 176, yellow 192.
        Assert.Equal((161, 177, 193), (At(0, 240), At(1, 240), At(2, 240)));
        Assert.Equal((176, 192, 208), (At(0, 255), At(1, 255), At(2, 255)));
        Assert.Equal((239, 0), (At(1, 239), At(2, 0)));
        Assert.True(NativeUiSlotBack.Find("spell/skill").IsEmpty);

        var player = new PlayerSnapshot {
            Equipment = { new EquippedItemSnapshot { Slot = 4, State = new ItemStateSnapshot { EquipLocation = NativeItemRules.LocTwoHand, Magical = 1 } } },
            Inventory = { new ItemSnapshot { State = new ItemStateSnapshot { Magical = 2 } } },
        };
        var occupants = Enumerable.Repeat(-1, 40).ToArray();
        occupants[3] = occupants[13] = 0;
        Assert.Equal([(new(17, 77, 56, 84), 1), (new(248, 77, 56, 84), 1), (new(104, 223, 28, 28), 2), (new(104, 252, 28, 28), 2)],
            NativeInventoryRaster.Backs(player, occupants, null));
        // The item on the cursor has left its slot.
        Assert.Equal(2, NativeInventoryRaster.Backs(player, occupants, new(PlayerItemLocation.Equipment, 4)).Count());
        Assert.Equal(2, NativeInventoryRaster.Backs(player, occupants, new(PlayerItemLocation.Inventory, 0)).Count());
    }

    [Fact]
    public void WornAndCarriedSpritesHangFromTheirNativeAnchors()
    {
        Assert.Equal((17, 77), NativeInventoryRaster.BodySprite(NativeInvSlots.HandLeft, 56, 84));
        Assert.Equal((31, 77), NativeInventoryRaster.BodySprite(NativeInvSlots.HandLeft, 28, 84));
        Assert.Equal((248, 91), NativeInventoryRaster.BodySprite(NativeInvSlots.HandRight, 56, 56));
        Assert.Equal((133, 4), NativeInventoryRaster.BodySprite(NativeInvSlots.Head, 56, 56));
        Assert.Equal((48, 178), NativeInventoryRaster.BodySprite(NativeInvSlots.RingLeft, 28, 28));
        Assert.Equal((247, 77), NativeInventoryRaster.GhostSprite(56, 84));
        Assert.Equal((261, 77), NativeInventoryRaster.GhostSprite(28, 84));
        Assert.Equal([1, 2, 3], new[] { 1, 2, 3 }.Select(rows => NativeInventoryRaster.CellSpriteTop(rows, rows * 28)));
    }

    [Fact]
    public void TheTwoHandedCopyBlendsThroughTheTransparencyTable()
    {
        // The lookup answers with a colour naming its row and column, so both indices show in the result.
        var lookup = new byte[256 * 256];
        lookup[5 * 256 + 177] = 7;
        lookup[5 * 256 + 30] = 8;
        var rgb = Enumerable.Range(0, 768).Select(i => (byte)(i / 3)).ToArray();
        // A 56x84 sprite: one pixel left of the slot back, one inside it, the rest transparent.
        var pixels = NativeInventoryRaster.Blend(56, 84, (x, y) => y == 0 && x < 2 ? 5 : null,
            (x, _) => x == 247 ? (byte)30 : (byte)240, magical: 1, lookup, rgb);
        Assert.Equal([8, 8, 8, 255], pixels[..4]);
        Assert.Equal([7, 7, 7, 255], pixels[4..8]);
        Assert.All(pixels[8..], value => Assert.Equal(0, value));
        Assert.Throws<ArgumentException>(() => NativeInventoryRaster.Blend(1, 1, (_, _) => 1, (_, _) => 1, 0, new byte[4], rgb));
    }
}
