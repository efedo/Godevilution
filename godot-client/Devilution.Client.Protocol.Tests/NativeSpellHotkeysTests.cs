using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeSpellHotkeysTests
{
    private static readonly AuthoritativeSpellSource Learned = new("learned", "Firebolt", 2, 1, CastSourceKind.MemorizedSpell, null);
    private static readonly AuthoritativeSpellSource Scroll = new("scroll", "Firebolt Scroll", 2, 1, CastSourceKind.ConsumableItem,
        new PlayerItemReference { Location = PlayerItemLocation.Belt });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeHotkeyReadiesWithoutArmingOrQuickCastsWithoutSwitchingTheReadiedSource(bool quickCast)
    {
        var hotkeys = new NativeSpellHotkeys();
        Assert.True(hotkeys.Assign(11, Scroll));
        var readied = Learned;
        var leftClickArmed = true;
        AuthoritativeSpellSource? cast = null;
        hotkeys.Activate(11, [Learned, Scroll], quickCast, (source, arm) => {
            readied = source;
            leftClickArmed = arm;
        }, source => cast = source);

        Assert.Equal(quickCast ? Learned : Scroll, readied);
        Assert.Equal(quickCast, leftClickArmed);
        Assert.Equal(quickCast ? Scroll : null, cast);
    }

    [Fact]
    public void SeparateHeroesRestoreTheirHotkeysAlongsideExistingInputSettings()
    {
        var store = new ClientOptionsTests.MemorySettings();
        var options = ClientOptions.Load(store) with { Bindings = ClientBindings.For(ClientInterfaceSelection.DefaultInterface)
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Spell1, new("J")) };
        Assert.True(options.Save(store));
        var hero = Guid.NewGuid();
        var first = NativeSpellHotkeys.SettingsKey(hero, "localhost", 1234, "first-session")!;
        var second = NativeSpellHotkeys.SettingsKey(Guid.NewGuid(), "localhost", 1234, "first-session")!;
        Assert.Equal(first, NativeSpellHotkeys.SettingsKey(hero, "localhost", 8765, "replacement-host"));

        var hotkeys = NativeSpellHotkeys.Load(store, first);
        Assert.Null(Read(hotkeys, 0)); // Old files have no quick spell section.
        hotkeys.Assign(0, Scroll);
        hotkeys.Save(store, first);
        hotkeys = NativeSpellHotkeys.Load(store, second);
        hotkeys.Assign(0, Learned);
        hotkeys.Save(store, second);

        hotkeys = NativeSpellHotkeys.Load(store, first);
        Assert.Equal(Scroll, Read(hotkeys, 0));
        Assert.Null(Read(hotkeys, 0, Learned)); // Temporarily out of scrolls must not erase the binding.
        Assert.True(hotkeys.Assign(10, Scroll));
        hotkeys.Save(store, first);
        var reloaded = NativeSpellHotkeys.Load(store, first);
        Assert.Null(Read(reloaded, 0));
        Assert.Equal(Scroll, Read(reloaded, 10));
        Assert.Equal(Learned, Read(NativeSpellHotkeys.Load(store, second), 0));
        Assert.Equal(options, ClientOptions.Load(store));
    }

    [Fact]
    public void DirectConnectionsUseTheConfirmedSessionWithoutWritingTheCredential()
    {
        Assert.Null(NativeSpellHotkeys.SettingsKey(null, "localhost", 1234, null));
        var key = NativeSpellHotkeys.SettingsKey(null, "localhost", 1234, "secret")!;
        Assert.DoesNotContain("secret", key);
        Assert.Equal(key, NativeSpellHotkeys.SettingsKey(null, "LOCALHOST", 1234, "secret"));
        Assert.NotEqual(key, NativeSpellHotkeys.SettingsKey(null, "localhost", 1234, "other"));
    }

    private static AuthoritativeSpellSource? Read(NativeSpellHotkeys keys, int slot, params AuthoritativeSpellSource[] sources)
    {
        AuthoritativeSpellSource? result = null;
        keys.Activate(slot, sources.Length == 0 ? [Learned, Scroll] : sources, false, (spell, _) => result = spell,
            _ => throw new InvalidOperationException());
        return result;
    }
    [Fact]
    public void SetSpeedSpellAssignsMovesAndUnsetsLikeTheSpeedbook()
    {
        var hotkeys = new NativeSpellHotkeys();
        hotkeys.SetSpeedSpell(0, 2, CastSourceKind.MemorizedSpell);
        Assert.Equal((2u, CastSourceKind.MemorizedSpell), hotkeys[0]);
        Assert.Equal(0, hotkeys.SlotOf(2, CastSourceKind.MemorizedSpell));
        Assert.Equal(-1, hotkeys.SlotOf(2, CastSourceKind.ConsumableItem));

        // The same spell of another type is a separate hotkey; the same spell and type moves.
        hotkeys.SetSpeedSpell(1, 2, CastSourceKind.ConsumableItem);
        hotkeys.SetSpeedSpell(3, 2, CastSourceKind.MemorizedSpell);
        Assert.Equal(0u, hotkeys[0].SpellId);
        Assert.Equal(3, hotkeys.SlotOf(2, CastSourceKind.MemorizedSpell));
        Assert.Equal(1, hotkeys.SlotOf(2, CastSourceKind.ConsumableItem));

        // Assigning a slot its own spell again unsets it.
        hotkeys.SetSpeedSpell(3, 2, CastSourceKind.MemorizedSpell);
        Assert.Equal(-1, hotkeys.SlotOf(2, CastSourceKind.MemorizedSpell));
        Assert.Equal(0u, hotkeys[3].SpellId);

        // Replacing a slot drops its previous spell.
        hotkeys.SetSpeedSpell(1, 7, CastSourceKind.ConsumableItem);
        Assert.Equal(-1, hotkeys.SlotOf(2, CastSourceKind.ConsumableItem));
        Assert.Equal(-1, hotkeys.SlotOf(0, CastSourceKind.Unspecified));
    }

    [Theory]
    [InlineData(true, 1u, 5)]   // the readied spell's slot advances to the next valid one
    [InlineData(false, 1u, 9)]  // and goes back, wrapping
    [InlineData(true, 2u, 1)]   // the last valid slot wraps to the first
    [InlineData(false, 2u, 5)]
    [InlineData(true, 4u, 1)]   // not on a hotkey: the first valid slot
    [InlineData(false, 4u, 9)]  // or the last
    public void CycleSkipsInvalidSlotsAndWrapsLikeCycleSpellHotkeys(bool next, uint readied, int expected)
    {
        var hotkeys = new NativeSpellHotkeys();
        hotkeys.SetSpeedSpell(9, 2, CastSourceKind.MemorizedSpell);
        hotkeys.SetSpeedSpell(5, 3, CastSourceKind.MemorizedSpell);
        hotkeys.SetSpeedSpell(1, 1, CastSourceKind.MemorizedSpell);
        hotkeys.SetSpeedSpell(7, 6, CastSourceKind.MemorizedSpell); // no longer known

        var slot = hotkeys.Cycle(next, (spell, _) => spell != 6, readied, CastSourceKind.MemorizedSpell);

        Assert.Equal(expected, slot);
    }

    [Fact]
    public void CycleWithoutValidHotkeysDoesNothing()
    {
        var hotkeys = new NativeSpellHotkeys();
        Assert.Equal(-1, hotkeys.Cycle(true, (_, _) => true, 0, CastSourceKind.Unspecified));
        hotkeys.SetSpeedSpell(0, 2, CastSourceKind.ConsumableItem);
        Assert.Equal(-1, hotkeys.Cycle(true, (_, _) => false, 0, CastSourceKind.Unspecified));
    }
}
