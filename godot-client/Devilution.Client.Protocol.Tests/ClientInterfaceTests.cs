using Devilution.Client.PresentationAssets;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class ClientInterfaceTests
{
    [Fact]
    public void OlderSettingsOpenInClassicAndEitherChoiceRoundTrips()
    {
        Assert.Equal(ClientInterface.Classic, ClientInterfaceSelection.DefaultInterface);
        var store = new ClientOptionsTests.MemorySettings();
        store.SetInt("graphics", "brightness", 65);
        var loaded = ClientOptions.Load(store);
        Assert.Equal(ClientInterface.Classic, loaded.Interface);
        Assert.Equal(ClientInterface.Classic, new ClientOptions().Interface);
        Assert.Equal(ClientInterface.Classic, loaded.Bindings.Profile);

        var previous = loaded;
        foreach (var choice in new[] { ClientInterface.Debug, ClientInterface.Classic }) {
            var chosen = (previous with { Interface = choice }).Normalize();
            Assert.True(chosen.Save(store, previous));
            Assert.Equal((int)choice, store.Values[("interface", "mode")]);
            var reloaded = ClientOptions.Load(store);
            Assert.Equal(choice, reloaded.Interface);
            Assert.Equal(choice, reloaded.Bindings.Profile);
            Assert.Equal(chosen, reloaded);
            Assert.Equal(65, reloaded.Brightness);
            previous = reloaded;
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    [InlineData(99)]
    public void UnknownSavedModesOpenInTheDefaultInterface(int saved)
    {
        var store = new ClientOptionsTests.MemorySettings();
        store.SetInt("interface", "mode", saved);
        Assert.Equal(ClientInterfaceSelection.DefaultInterface, ClientOptions.Load(store).Interface);
        Assert.Equal(ClientInterfaceSelection.DefaultInterface,
            (new ClientOptions() with { Interface = (ClientInterface)saved }).Normalize().Interface);
    }

    [Fact]
    public void SwitchingTheInterfaceWritesNoKeyBindingsAndKeepsExplicitOnes()
    {
        var store = new ClientOptionsTests.MemorySettings();
        store.SetInt("interface", "mode", (int)ClientInterface.Classic);
        var classic = ClientOptions.Load(store);
        Assert.Equal(ClientInterface.Classic, classic.Interface);
        var rebound = classic with { Bindings = classic.Bindings.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U")) };
        Assert.True(rebound.Save(store, classic));
        Assert.Equal("U", Assert.Single(store.Strings).Value);

        var debug = (rebound with { Interface = ClientInterface.Debug }).Normalize();
        Assert.True(debug.Save(store, rebound));
        Assert.Equal("U", Assert.Single(store.Strings).Value);
        var reloaded = ClientOptions.Load(store);
        Assert.Equal(new("U"), reloaded.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Inventory));
        Assert.Equal(new("W"), reloaded.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.WalkUp));
        Assert.Equal(new("Q"), reloaded.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.PreviousSpell));
    }

    [Theory]
    [InlineData("Classic", true, ClientInterface.Classic)]
    [InlineData("classic", true, ClientInterface.Classic)]
    [InlineData(" DEBUG ", true, ClientInterface.Debug)]
    [InlineData("Debug", true, ClientInterface.Debug)]
    [InlineData("1", false, ClientInterface.Classic)]
    [InlineData("Hellfire", false, ClientInterface.Classic)]
    [InlineData("", false, ClientInterface.Classic)]
    [InlineData(null, false, ClientInterface.Classic)]
    public void OverrideAcceptsOnlyTheNamedInterfaces(string? text, bool valid, ClientInterface expected)
    {
        Assert.Equal(valid, ClientInterfaceSelection.TryParse(text, out var parsed));
        if (valid) Assert.Equal(expected, parsed);
        // An invalid override leaves the saved choice in place.
        Assert.Equal(valid ? expected : ClientInterface.Classic,
            ClientInterfaceSelection.Resolve(ClientInterface.Classic, text, acceptance: false, headless: false, nativeUiAvailable: true));
    }

    [Fact]
    public void OverrideReplacesTheSavedChoiceForThisRun()
    {
        Assert.Equal(ClientInterface.Debug,
            ClientInterfaceSelection.Resolve(ClientInterface.Classic, "Debug", false, false, true));
        Assert.Equal(ClientInterface.Classic,
            ClientInterfaceSelection.Resolve(ClientInterface.Debug, "Classic", false, false, true));
        Assert.Equal(ClientInterface.Debug,
            ClientInterfaceSelection.Resolve(ClientInterface.Debug, null, false, false, true));
        Assert.Equal(ClientInterface.Classic,
            ClientInterfaceSelection.Resolve(ClientInterface.Classic, null, false, false, true));
    }

    /** The default resolution matrix: a settings file without a mode opens in Classic unless the run forces Debug. */
    [Theory]
    [InlineData(null, false, false, true, false, ClientInterface.Classic)]
    [InlineData("Debug", false, false, true, false, ClientInterface.Debug)]
    [InlineData("Classic", false, false, true, false, ClientInterface.Classic)]
    [InlineData(null, false, false, false, false, ClientInterface.Debug)]
    [InlineData(null, true, false, true, false, ClientInterface.Debug)]
    [InlineData(null, false, true, true, false, ClientInterface.Debug)]
    [InlineData(null, true, false, true, true, ClientInterface.Classic)]
    [InlineData(null, true, true, true, true, ClientInterface.Debug)]
    [InlineData(null, true, false, false, true, ClientInterface.Debug)]
    public void AFreshSettingsFileResolvesToClassicUnlessTheRunForcesDebug(string? environment, bool acceptance, bool headless,
        bool nativeUi, bool classicCapture, ClientInterface expected)
    {
        var saved = ClientOptions.Load(new ClientOptionsTests.MemorySettings()).Interface;
        Assert.Equal(ClientInterface.Classic, saved);
        Assert.Equal(expected, ClientInterfaceSelection.Resolve(saved, environment, acceptance, headless, nativeUi, classicCapture));
        // Any of these forces the run, and the runtime switch then does nothing; the windowed Classic capture may switch.
        Assert.Equal(headless || !classicCapture && (environment is not null || acceptance),
            ClientInterfaceSelection.IsForced(environment, acceptance, headless, classicCapture));
    }

    [Fact]
    public void AnInvalidOverrideDoesNotForceTheRun()
    {
        Assert.False(ClientInterfaceSelection.IsForced("Hellfire", false, false));
        Assert.False(ClientInterfaceSelection.IsForced("", false, false));
        Assert.True(ClientInterfaceSelection.IsForced(" debug ", false, false));
        // The windowed capture is an acceptance run that may switch, even with an override; headless never may.
        Assert.False(ClientInterfaceSelection.IsForced("Classic", acceptance: true, headless: false, classicCapture: true));
        Assert.True(ClientInterfaceSelection.IsForced(null, acceptance: true, headless: true, classicCapture: true));
    }

    [Fact]
    public void ClassicFallsBackToDebugWithoutTheNativeUiPack()
    {
        Assert.Equal(ClientInterface.Debug,
            ClientInterfaceSelection.Resolve(ClientInterface.Classic, null, false, false, nativeUiAvailable: false));
        Assert.Equal(ClientInterface.Debug,
            ClientInterfaceSelection.Resolve(ClientInterface.Debug, "Classic", false, false, nativeUiAvailable: false));
        Assert.Equal(ClientInterface.Debug,
            ClientInterfaceSelection.Resolve(ClientInterface.Debug, null, false, false, nativeUiAvailable: false));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AcceptanceRunsAndHeadlessScenesForceDebug(bool acceptance, bool headless)
    {
        foreach (var saved in Enum.GetValues<ClientInterface>())
        foreach (var forced in new string?[] { null, "Classic", "Debug" })
            Assert.Equal(ClientInterface.Debug,
                ClientInterfaceSelection.Resolve(saved, forced, acceptance, headless, nativeUiAvailable: true));
    }

    [Fact]
    public void OnlyTheWindowedClassicCaptureRequestsClassicDuringAcceptance()
    {
        foreach (var saved in Enum.GetValues<ClientInterface>())
        foreach (var forced in new string?[] { null, "Classic", "Debug" }) {
            Assert.Equal(ClientInterface.Classic, ClientInterfaceSelection.Resolve(saved, forced, acceptance: true, headless: false,
                nativeUiAvailable: true, classicCapture: true));
            Assert.Equal(ClientInterface.Debug, ClientInterfaceSelection.Resolve(saved, forced, acceptance: true, headless: true,
                nativeUiAvailable: true, classicCapture: true));
            Assert.Equal(ClientInterface.Debug, ClientInterfaceSelection.Resolve(saved, forced, acceptance: true, headless: false,
                nativeUiAvailable: false, classicCapture: true));
        }
    }

    [Theory]
    [InlineData("Belt slot 1")]
    [InlineData("Empty inventory cell. Select an item, then choose a destination.")]
    [InlineData("")]
    public void ClassicAssignsNoTooltipsAndDebugKeepsTheText(string text)
    {
        Assert.Equal("", ClientInterfaceSelection.Tooltip(ClientInterface.Classic, text));
        Assert.Equal(text, ClientInterfaceSelection.Tooltip(ClientInterface.Debug, text));
    }

    [Fact]
    public void ClassicHudUsesTheNative640By480Coordinates()
    {
        var (main, left, right) = NativeHudGeometry.Calculate(ClientFrame.ClassicWidth, ClientFrame.ClassicHeight);
        Assert.Equal(new NativeUiRect(0, 352, 640, 128), main);
        Assert.Equal(new NativeUiRect(0, 0, 320, 352), left);
        Assert.Equal(new NativeUiRect(320, 0, 320, 352), right);
        // CalculatePanelAreas: the world view stops at the panel, and one open sheet shifts it to the free half.
        Assert.Equal(new NativeUiRect(0, 0, 640, 352), NativeHudGeometry.Viewport(640, 480, false, false));
        Assert.Equal(new NativeUiRect(0, 0, 640, 352), NativeHudGeometry.Viewport(640, 480, true, true));
        Assert.Equal(new NativeUiRect(320, 0, 320, 352), NativeHudGeometry.Viewport(640, 480, true, false));
        Assert.Equal(new NativeUiRect(0, 0, 320, 352), NativeHudGeometry.Viewport(640, 480, false, true));
    }

    [Theory]
    [InlineData(ClientScaling.Responsive, false)]
    [InlineData(ClientScaling.Fit, false)]
    [InlineData(ClientScaling.Integer, true)]
    public void ClassicRendersOneLogicalFrameForEveryScaling(ClientScaling scaling, bool integer)
        => Assert.Equal(new ClientFrame(640, 480, ClientFrameMode.Viewport, integer), ClientFrame.Resolve(ClientInterface.Classic, scaling));

    [Fact]
    public void DebugKeepsTodaysScaling()
    {
        Assert.Equal(ClientFrameMode.Disabled, ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Responsive).Mode);
        Assert.Equal(new ClientFrame(960, 600, ClientFrameMode.CanvasItems, false), ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Fit));
        Assert.Equal(new ClientFrame(960, 600, ClientFrameMode.CanvasItems, true), ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Integer));
        Assert.Equal((1f, 0f, 0f), ClientFrame.Resolve(ClientInterface.Debug, ClientScaling.Responsive).Place(1280, 720));
    }

    [Theory]
    [InlineData(ClientScaling.Fit, 1280, 720, 1.5f, 160f, 0f)]
    [InlineData(ClientScaling.Integer, 1280, 720, 1f, 320f, 120f)]
    [InlineData(ClientScaling.Fit, 1920, 1080, 2.25f, 240f, 0f)]
    [InlineData(ClientScaling.Integer, 1920, 1080, 2f, 320f, 60f)]
    [InlineData(ClientScaling.Fit, 1280, 960, 2f, 0f, 0f)]
    [InlineData(ClientScaling.Integer, 1600, 1200, 2f, 160f, 120f)]
    [InlineData(ClientScaling.Responsive, 960, 600, 1.25f, 80f, 0f)]
    public void ClassicFrameUpscalesCentredWithTheChosenStretch(ClientScaling scaling, int width, int height,
        float scale, float x, float y)
        => Assert.Equal((scale, x, y), ClientFrame.Resolve(ClientInterface.Classic, scaling).Place(width, height));

    [Fact]
    public void BackquoteSwitchesTheInterfaceInBothProfilesAndIsRebindable()
    {
        foreach (var profile in new[] { ClientBindings.Classic, ClientBindings.Default }) {
            Assert.Equal(new("Quoteleft"), profile.Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle));
            Assert.Equal("`", profile.Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle).Label);
            // ` is free in both profiles, and Insert is no longer bound to anything.
            Assert.Equal(ClientAction.InterfaceToggle, profile.Find(ClientInputDevice.Keyboard, new("Quoteleft")));
            Assert.Null(profile.Find(ClientInputDevice.Keyboard, new("Insert")));
            Assert.False(profile.Get(ClientInputDevice.Gamepad, ClientAction.InterfaceToggle).Bound);
            var rebound = profile.Rebind(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle, new("Home"));
            Assert.Equal(new("Home"), rebound.Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle));
            Assert.Null(rebound.Find(ClientInputDevice.Keyboard, new("Quoteleft")));
            // The explicit change survives the switch it triggers.
            Assert.Equal(new("Home"), rebound.WithProfile(NativeInterfaceSwitch.Other(profile.Profile))
                .Get(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle));
        }
        var input = new GodotClientBindings();
        input.Apply(ClientBindings.Classic);
        Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Quoteleft }, ClientAction.InterfaceToggle));
        Assert.False(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Insert }, ClientAction.InterfaceToggle));
        input.Apply(ClientBindings.Default);
        Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Quoteleft }, ClientAction.InterfaceToggle));
        // A saved explicit Insert still wins over the new default.
        input.Apply(ClientBindings.Default.Rebind(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle, new("Insert")));
        Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Insert }, ClientAction.InterfaceToggle));
    }

    [Fact]
    public void TheDefaultSwitchIsTheKeyUnderEscOnAnyLayout()
    {
        var input = new GodotClientBindings();
        foreach (var profile in new[] { ClientBindings.Classic, ClientBindings.Default }) {
            input.Apply(profile);
            // A German layout: the key under Esc is a dead ^ (no keycode) or, as a plain key, ^.
            Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Quoteleft },
                ClientAction.InterfaceToggle));
            Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = (Key)'^', PhysicalKeycode = Key.Quoteleft },
                ClientAction.InterfaceToggle));
            // A ` typed elsewhere (AltGr on some layouts) still switches by keycode.
            Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Quoteleft, PhysicalKeycode = Key.Equal },
                ClientAction.InterfaceToggle));
            Assert.Equal("^", GodotClientBindings.InterfaceToggleLabel(profile, _ => (Key)'^'));
            Assert.Equal("`", GodotClientBindings.InterfaceToggleLabel(profile, _ => Key.Quoteleft));
            Assert.Equal("ö", GodotClientBindings.InterfaceToggleLabel(profile, _ => (Key)0xF6));
            Assert.Equal("`", GodotClientBindings.InterfaceToggleLabel(profile, _ => Key.None));
        }
        // An explicit rebind matches by keycode only, and its label is its own key.
        var rebound = ClientBindings.Classic.Rebind(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle, new("Home"));
        input.Apply(rebound);
        Assert.False(input.IsKeyboardAction(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Quoteleft },
            ClientAction.InterfaceToggle));
        Assert.True(input.IsKeyboardAction(new InputEventKey { Pressed = true, Keycode = Key.Home }, ClientAction.InterfaceToggle));
        Assert.Equal("Home", GodotClientBindings.InterfaceToggleLabel(rebound, _ => (Key)'^'));
        var unbound = ClientBindings.Classic.Rebind(ClientInputDevice.Keyboard, ClientAction.InterfaceToggle, ClientBinding.None);
        input.Apply(unbound);
        Assert.Null(input.Press(new InputEventKey { Pressed = true, PhysicalKeycode = Key.Quoteleft }));
        Assert.Equal("", GodotClientBindings.InterfaceToggleLabel(unbound, _ => (Key)'^'));
    }

    [Fact]
    public void ClassicKeyMapUsesTheNativeKeymapperDefaults()
    {
        var classic = ClientBindings.Classic;
        ClientBinding Key(ClientAction action) => classic.Get(ClientInputDevice.Keyboard, action);
        Assert.Equal(new("Q"), Key(ClientAction.QuestLog));
        Assert.Equal(new("S"), Key(ClientAction.Speedbook));
        Assert.Equal(new("M"), Key(ClientAction.AutomapType));
        Assert.Equal(new("P"), Key(ClientAction.Pause));
        Assert.Equal(new("Pause"), Key(ClientAction.PauseAlternate));
        Assert.Equal(new("Tab"), Key(ClientAction.Automap));
        Assert.Equal(new("Space"), Key(ClientAction.HidePanels));
        Assert.Equal(new("C"), Key(ClientAction.Character));
        Assert.Equal(new("I"), Key(ClientAction.Inventory));
        Assert.Equal(new("B"), Key(ClientAction.Spellbook));
        Assert.Equal(new("Z"), Key(ClientAction.Zoom));
        Assert.Equal(new("F1"), Key(ClientAction.Help));
        Assert.Equal(new("Alt"), Key(ClientAction.GroundLabels));
        // DecreaseBrightness F, IncreaseBrightness G, QuickSave F2 and QuickLoad F3.
        Assert.Equal(new("F"), Key(ClientAction.BrightnessDown));
        Assert.Equal(new("G"), Key(ClientAction.Gamma));
        Assert.Equal(new("F2"), Key(ClientAction.QuickSave));
        Assert.Equal(new("F3"), Key(ClientAction.QuickLoad));
        // Native E is free: the wheel cycles spells. V is GameInfo, L ChatLog, Y the party panel, F9-F12 the quick messages.
        Assert.Null(classic.Find(ClientInputDevice.Keyboard, new("E")));
        Assert.Equal(new("Y"), Key(ClientAction.PartyPanel));
        Assert.Equal(new("V"), Key(ClientAction.GameInfo));
        Assert.Equal(new("L"), Key(ClientAction.ChatLog));
        for (var slot = 0; slot < 4; slot++)
            Assert.Equal(new($"F{slot + 9}"), Key(ClientAction.QuickMessage1 + slot));
        for (var slot = 0; slot < 8; slot++)
            Assert.Equal(new((slot + 1).ToString()), Key(ClientAction.Belt1 + slot));
        for (var slot = 0; slot < 4; slot++)
            Assert.Equal(new($"F{slot + 5}"), Key(ClientAction.Spell1 + slot));
        // Arrows stay bound for automap scrolling; WASD, Q/E and the Debug shortcuts are free.
        Assert.Equal(new("Up"), Key(ClientAction.StepUp));
        foreach (var debug in new[] { ClientAction.WalkUp, ClientAction.WalkDown, ClientAction.WalkLeft, ClientAction.WalkRight,
                     ClientAction.PreviousSpell, ClientAction.NextSpell, ClientAction.Smith, ClientAction.BuyFirst,
                     ClientAction.Witch, ClientAction.ManaService, ClientAction.DropHeld, ClientAction.FriendlyMode,
                     ClientAction.Diagnostics, ClientAction.HighContrast })
            Assert.False(Key(debug).Bound, debug.ToString());
        // Controllers keep one padmapper in both profiles.
        foreach (var row in ClientBindings.Actions)
            Assert.Equal(ClientBindings.Default.Get(ClientInputDevice.Gamepad, row.Action), classic.Get(ClientInputDevice.Gamepad, row.Action));
    }

    [Fact]
    public void DebugKeepsTodaysKeysAndNeitherProfileHasDefaultConflicts()
    {
        var debug = ClientBindings.Default;
        Assert.Equal(ClientInterface.Debug, debug.Profile);
        Assert.Equal(new("W"), debug.Get(ClientInputDevice.Keyboard, ClientAction.WalkUp));
        Assert.Equal(new("L"), debug.Get(ClientInputDevice.Keyboard, ClientAction.QuestLog));
        Assert.Equal(new("Q"), debug.Get(ClientInputDevice.Keyboard, ClientAction.PreviousSpell));
        Assert.Equal(new("M"), debug.Get(ClientInputDevice.Keyboard, ClientAction.Witch));
        Assert.Equal(new("P"), debug.Get(ClientInputDevice.Keyboard, ClientAction.BuyFirst));
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.Speedbook).Bound);
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.Pause).Bound);
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.AutomapType).Bound);
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.BrightnessDown).Bound);
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.QuickSave).Bound);
        Assert.Equal(ClientAction.Diagnostics, debug.Find(ClientInputDevice.Keyboard, new("F3")));
        foreach (var profile in Enum.GetValues<ClientInterface>())
        foreach (var device in Enum.GetValues<ClientInputDevice>()) {
            var defaults = ClientBindings.Actions.Select(row => ClientBindings.DefaultFor(profile, device, row.Action))
                .Where(binding => binding.Bound).ToArray();
            Assert.Equal(defaults.Length, defaults.Distinct().Count());
            Assert.All(defaults, binding => Assert.True(ClientBindings.ValidKey(device, binding.Key!), binding.ToString()));
        }
    }

    [Fact]
    public void ProfileSwitchKeepsExplicitChangesAndResolvesNewConflicts()
    {
        // W is free in Classic; in Debug the explicit change takes it from WalkUp, as loading a file would.
        var classic = ClientBindings.Classic.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("W"));
        var debug = classic.WithProfile(ClientInterface.Debug);
        Assert.Equal(ClientAction.Inventory, debug.Find(ClientInputDevice.Keyboard, new("W")));
        Assert.False(debug.Get(ClientInputDevice.Keyboard, ClientAction.WalkUp).Bound);
        Assert.Equal(classic, debug.WithProfile(ClientInterface.Classic));
        Assert.Equal(ClientBindings.Classic, ClientBindings.Default.WithProfile(ClientInterface.Classic));
        Assert.NotEqual(ClientBindings.Classic, ClientBindings.Default);
        Assert.Equal(new("Q"), ClientBindings.Classic.Reset(ClientInputDevice.Keyboard, ClientAction.QuestLog)
            .Get(ClientInputDevice.Keyboard, ClientAction.QuestLog));
    }

    [Fact]
    public void ClassicKeysReachTheirActionsThroughTheGodotDispatcher()
    {
        var input = new GodotClientBindings();
        input.Apply(ClientBindings.Classic);
        Assert.Equal(ClientAction.QuestLog, input.Press(Down(Key.Q)));
        Assert.Equal(ClientAction.Speedbook, input.Press(Down(Key.S)));
        Assert.Equal(ClientAction.AutomapType, input.Press(Down(Key.M)));
        Assert.Equal(ClientAction.Pause, input.Press(Down(Key.P)));
        Assert.Equal(ClientAction.PauseAlternate, input.Press(Down(Key.Pause)));
        Assert.Equal(ClientAction.Spell1, input.Press(Down(Key.F5)));
        Assert.Equal(ClientAction.StepUp, input.Press(Down(Key.Up)));
        Assert.Null(input.Press(Down(Key.W)));
        Assert.Null(input.Press(Down(Key.E)));
        Assert.Equal(ClientAction.ChatLog, input.Press(Down(Key.L)));

        input.Apply(ClientBindings.Default);
        Assert.Equal(ClientAction.PreviousSpell, input.Press(Down(Key.Q)));
        Assert.Equal(ClientAction.WalkDown, input.Press(Down(Key.S)));
        Assert.Equal(ClientAction.Witch, input.Press(Down(Key.M)));
        Assert.Equal(ClientAction.BuyFirst, input.Press(Down(Key.P)));
        Assert.Null(input.Press(Down(Key.Pause)));
    }

    private static InputEventKey Down(Key key) => new() { Keycode = key, Pressed = true };
}
