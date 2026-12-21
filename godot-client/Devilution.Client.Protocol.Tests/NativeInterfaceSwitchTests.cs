using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The runtime Classic/Debug switch shared by the hotkey and the settings entry. */
public sealed class NativeInterfaceSwitchTests
{
    private static NativeInterfaceSwitchState Free(ClientInterface current) => new(current, Forced: false, NativeUiAvailable: true, Busy: false);

    [Fact]
    public void LeavingClassicInGameClosesItsPanelsAndDropsTheLocalCursor()
    {
        var plan = NativeInterfaceSwitch.Toggle(Free(ClientInterface.Classic) with {
            ClassicCursorHeld = true, SpeedbookOpen = true, StoreOpen = true, StashOpen = true, GoldPromptOpen = true,
            QuestLogOpen = true, HelpOpen = true, PanelsOpen = true, GameMenuOpen = true,
        });
        Assert.True(plan.Switches);
        Assert.Equal(ClientInterface.Debug, plan.Target);
        var expected = NativeInterfaceSwitchSteps.DropClassicCursor | NativeInterfaceSwitchSteps.CloseSpeedbook
            | NativeInterfaceSwitchSteps.CloseStore | NativeInterfaceSwitchSteps.CloseStash | NativeInterfaceSwitchSteps.CloseGoldPrompt
            | NativeInterfaceSwitchSteps.CloseQuestLog | NativeInterfaceSwitchSteps.CloseHelp | NativeInterfaceSwitchSteps.ClosePanels
            | NativeInterfaceSwitchSteps.CloseClassicGameMenu | NativeInterfaceSwitchSteps.RedrawSessionMenu;
        Assert.Equal(expected, plan.Steps);
    }

    [Fact]
    public void AQuietSwitchOnlySwapsTheProfileAndAnOpenMenuIsRedrawn()
    {
        var quiet = NativeInterfaceSwitch.Toggle(Free(ClientInterface.Debug));
        Assert.True(quiet.Switches);
        Assert.Equal(ClientInterface.Classic, quiet.Target);
        Assert.Equal(NativeInterfaceSwitchSteps.None, quiet.Steps);
        // The profile follows the options' interface, as ClientOptions.Normalize applies it.
        var options = (new ClientOptions { Interface = ClientInterface.Debug }.Normalize() with { Interface = quiet.Target }).Normalize();
        Assert.Equal(ClientInterface.Classic, options.Bindings.Profile);

        var frontEnd = NativeInterfaceSwitch.Toggle(Free(ClientInterface.Classic) with { SessionMenuOpen = true, ClassicSettingsOpen = true });
        Assert.Equal(NativeInterfaceSwitchSteps.CloseClassicSettings | NativeInterfaceSwitchSteps.RedrawSessionMenu, frontEnd.Steps);
        var options2 = NativeInterfaceSwitch.Toggle(Free(ClientInterface.Debug) with { OptionsPanelOpen = true, GameMenuOpen = true });
        Assert.Equal(NativeInterfaceSwitchSteps.CloseOptionsPanel | NativeInterfaceSwitchSteps.RedrawSessionMenu, options2.Steps);
    }

    [Fact]
    public void DebugHasNoClassicCursorOrGameMenuToClose()
    {
        var plan = NativeInterfaceSwitch.Toggle(Free(ClientInterface.Debug) with { ClassicCursorHeld = true, GameMenuOpen = true });
        Assert.Equal(NativeInterfaceSwitchSteps.RedrawSessionMenu, plan.Steps);
    }

    [Theory]
    [InlineData(true, true, false, (int)NativeInterfaceSwitchBlock.Forced)]
    [InlineData(false, false, false, (int)NativeInterfaceSwitchBlock.Unavailable)]
    [InlineData(false, true, true, (int)NativeInterfaceSwitchBlock.Busy)]
    public void ForcedUnavailableAndBusySwitchesDoNothingAndPersistNothing(bool forced, bool nativeUi, bool busy, int block)
    {
        var plan = NativeInterfaceSwitch.Toggle(new(ClientInterface.Debug, forced, nativeUi, busy, PanelsOpen: true));
        Assert.Equal((NativeInterfaceSwitchBlock)block, plan.Block);
        Assert.False(plan.Switches);
        Assert.False(plan.Persist);
        Assert.Equal(ClientInterface.Debug, plan.Target);
        Assert.Equal(NativeInterfaceSwitchSteps.None, plan.Steps);
    }

    [Fact]
    public void MenuScreensLeaveTheSwitchKeyUnlessATextFieldIsActive()
    {
        var input = new GodotClientBindings();
        input.Apply(ClientBindings.Classic);
        bool Bound(Godot.InputEvent key) => input.IsKeyboardAction(key, ClientAction.InterfaceToggle);
        var insert = new Godot.InputEventKey { Pressed = true, Keycode = Godot.Key.Quoteleft };
        var enter = new Godot.InputEventKey { Pressed = true, Keycode = Godot.Key.Enter };
        Assert.True(NativeInterfaceSwitch.PassesThroughMenu(textInputActive: false, Bound(insert)));
        Assert.False(NativeInterfaceSwitch.PassesThroughMenu(textInputActive: true, Bound(insert)));
        Assert.False(NativeInterfaceSwitch.PassesThroughMenu(textInputActive: false, Bound(enter)));
    }

    [Fact]
    public void ARoundTripKeepsEveryRebindOfTheSession()
    {
        // Pause on P equals the Classic default, and takes P from Debug's BuyFirst.
        var debug = ClientBindings.Default.Rebind(ClientInputDevice.Keyboard, ClientAction.Pause, new("P"))
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U"));
        var back = debug.WithProfile(ClientInterface.Classic).WithProfile(ClientInterface.Debug);
        Assert.Equal(new("P"), back.Get(ClientInputDevice.Keyboard, ClientAction.Pause));
        Assert.False(back.Get(ClientInputDevice.Keyboard, ClientAction.BuyFirst).Bound);
        Assert.Equal(new("U"), back.Get(ClientInputDevice.Keyboard, ClientAction.Inventory));
        Assert.Equal(debug, back);
        foreach (var row in ClientBindings.Actions)
            Assert.Equal(debug.Get(ClientInputDevice.Keyboard, row.Action), back.Get(ClientInputDevice.Keyboard, row.Action));
        // In Classic the effective map is Classic's with the rebinds on top, and still equals a plain Classic rebind.
        Assert.Equal(ClientBindings.Classic.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U")),
            debug.WithProfile(ClientInterface.Classic));
        Assert.Equal(ClientBindings.Classic.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U")).GetHashCode(),
            debug.WithProfile(ClientInterface.Classic).GetHashCode());
    }

    [Fact]
    public void ChoosingTheCurrentInterfaceIsANoOpAndDebugNeedsNoUiPack()
    {
        Assert.False(NativeInterfaceSwitch.Plan(Free(ClientInterface.Classic), ClientInterface.Classic).Switches);
        Assert.True(NativeInterfaceSwitch.Toggle(Free(ClientInterface.Classic) with { NativeUiAvailable = false }).Switches);
    }

    [Fact]
    public void TheSwitchPersistsLikeTheSettingsEntry()
    {
        var store = new ClientOptionsTests.MemorySettings();
        var before = ClientOptions.Load(store);
        var plan = NativeInterfaceSwitch.Toggle(Free(before.Interface));
        Assert.True(plan.Persist);
        var after = (before with { Interface = plan.Target }).Normalize();
        Assert.True(after.Save(store, before));
        Assert.Equal((int)ClientInterface.Debug, store.Values[("interface", "mode")]);
        Assert.Equal(ClientInterface.Debug, ClientOptions.Load(store).Interface);
        Assert.Empty(store.Strings);
    }
}
