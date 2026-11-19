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
        var options = ClientOptions.Load(store) with { Bindings = ClientBindings.Default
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
}
