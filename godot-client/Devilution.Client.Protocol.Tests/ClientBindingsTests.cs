using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class ClientBindingsTests
{
    [Fact]
    public void EveryActionOccupiesItsStableTableSlotAndDefaultsHaveNoConflicts()
    {
        Assert.Equal(Enum.GetValues<ClientAction>(), ClientBindings.Actions.Select(row => row.Action));
        foreach (var device in Enum.GetValues<ClientInputDevice>()) {
            var defaults = ClientBindings.Actions.Select(row => row.Default(device)).Where(key => key.Bound).ToArray();
            Assert.Equal(defaults.Length, defaults.Distinct().Count());
        }
        Assert.Equal(new("W"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.WalkUp));
        Assert.Equal(new("Up"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.StepUp));
        Assert.Equal(new("Q"), ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.PreviousSpell));
        Assert.Equal(new("B"), ClientBindings.Default.Get(ClientInputDevice.Gamepad, ClientAction.Attack));
    }

    [Fact]
    public void RebindingClearsTheConflictingActionAndResetReclaimsItsDefault()
    {
        var original = ClientBindings.Default;
        var changed = original.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("W"));
        Assert.Equal(ClientAction.Inventory, changed.Find(ClientInputDevice.Keyboard, new("W")));
        Assert.False(changed.Get(ClientInputDevice.Keyboard, ClientAction.WalkUp).Bound);
        Assert.Equal(original.Get(ClientInputDevice.Gamepad, ClientAction.Inventory),
            changed.Get(ClientInputDevice.Gamepad, ClientAction.Inventory));
        var reset = changed.Reset(ClientInputDevice.Keyboard, ClientAction.WalkUp);
        Assert.Equal(ClientAction.WalkUp, reset.Find(ClientInputDevice.Keyboard, new("W")));
        Assert.False(reset.Get(ClientInputDevice.Keyboard, ClientAction.Inventory).Bound);
        Assert.Equal(original, reset.Reset(ClientInputDevice.Keyboard));
    }

    [Fact]
    public void OldConfigDefaultsAndNewConfigRoundTripsClearsAndControllerChords()
    {
        var store = new ClientOptionsTests.MemorySettings();
        store.SetInt("graphics", "brightness", 65);
        Assert.Equal(ClientBindings.For(ClientInterfaceSelection.DefaultInterface), ClientOptions.Load(store).Bindings);
        var original = ClientOptions.Load(store);
        var bindings = original.Bindings
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Belt1, ClientBinding.None)
            .Rebind(ClientInputDevice.Gamepad, ClientAction.Spell10, new("X", "LeftShoulder"));

        var next = original with { Bindings = bindings, Language = "de", WalkingSound = false, ColorCycling = false,
            AudioDevice = "Speakers", ShowStoreItemGraphics = false, ShowFps = true, GrabInput = true,
            QuickCast = true, Zoom = true, ItemPickupSound = true, PauseOnFocusLoss = !original.PauseOnFocusLoss };
        Assert.True(next.Save(store, original));
        Assert.Equal(next, ClientOptions.Load(store));
        Assert.Equal(65, ClientOptions.Load(store).Brightness);
        Assert.Equal("", store.Strings[("keymapping", "Belt1")]);
    }

    [Fact]
    public void ConcurrentSettingsWindowsMergeUnrelatedBindingsAndDefaultReset()
    {
        var store = new ClientOptionsTests.MemorySettings();
        var first = ClientOptions.Load(store);
        var second = ClientOptions.Load(store);
        var inventory = first with { Bindings = first.Bindings.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U")) };
        var attack = second with { Bindings = second.Bindings.Rebind(ClientInputDevice.Gamepad, ClientAction.Attack, new("RightStick")) };
        Assert.True(inventory.Save(store, first));
        Assert.True(attack.Save(store, second));
        var restored = ClientOptions.Load(store);
        Assert.Equal(new("U"), restored.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Inventory));
        Assert.Equal(new("RightStick"), restored.Bindings.Get(ClientInputDevice.Gamepad, ClientAction.Attack));

        Assert.True((inventory with { Bindings = inventory.Bindings.Reset(ClientInputDevice.Keyboard) }).Save(store, inventory));
        var reset = ClientOptions.Load(store);
        Assert.Equal(new("I"), reset.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Inventory));
        Assert.Equal(new("RightStick"), reset.Bindings.Get(ClientInputDevice.Gamepad, ClientAction.Attack));
    }

    [Fact]
    public void StaleWindowRebindTransfersAConflictFromTheLatestFile()
    {
        var store = new ClientOptionsTests.MemorySettings();
        var original = ClientOptions.Load(store);
        var inventory = original with { Bindings = original.Bindings.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U")) };
        var attack = original with { Bindings = original.Bindings.Rebind(ClientInputDevice.Keyboard, ClientAction.Attack, new("U")) };
        Assert.True(inventory.Save(store, original));
        Assert.True(attack.Save(store, original));
        var current = ClientOptions.Load(store);
        Assert.Equal(ClientAction.Attack, current.Bindings.Find(ClientInputDevice.Keyboard, new("U")));
        Assert.False(current.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Inventory).Bound);
    }

    [Fact]
    public void MalformedConfigDoesNotStealEscapeOrBindUnsupportedInputs()
    {
        var store = new ClientOptionsTests.MemorySettings();
        store.SetString("keymapping", "Help", "Escape");
        store.SetString("keymapping", "Inventory", "F0");
        store.SetString("padmapping", "Attack", "X+X");
        Assert.Equal(ClientBindings.For(ClientInterfaceSelection.DefaultInterface), ClientOptions.Load(store).Bindings);
    }

    [Fact]
    public void ReboundInputsReachTheActualMovementBeltSpellAndPanelDispatcher()
    {
        var bindings = ClientBindings.Default
            .Rebind(ClientInputDevice.Keyboard, ClientAction.WalkUp, new("T"))
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Belt3, new("J"))
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Spell12, new("K"))
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new("U"))
            .Rebind(ClientInputDevice.Keyboard, ClientAction.Attack, new("V"));
        var input = new GodotClientBindings();
        input.Apply(bindings);
        Input.HeldKeys = [Key.T, Key.D, Key.V];
        try {
            Assert.Null(input.Press(Down(Key.W)));
            var walk = input.Press(Down(Key.T));
            Assert.Equal(ClientAction.WalkUp, walk);
            Assert.Equal((0, -1), input.Walk(walk));
            Assert.True(input.Held(ClientAction.Attack));
            Assert.Equal(ClientAction.Attack, input.Press(Down(Key.V)));
            Assert.Null(input.Press(Down(Key.Key3)));
            Assert.Equal(2, ClientBindings.BeltSlot(input.Press(Down(Key.J))!.Value));
            Assert.Equal(11, ClientBindings.SpellSlot(input.Press(Down(Key.K))!.Value));
            Assert.Equal(ClientAction.Inventory, input.Press(Down(Key.U)));
            Assert.Null(input.Press(new InputEventKey { Pressed = true, Keycode = Key.J, Echo = true }));
            Assert.Null(input.Press(new InputEventKey { Pressed = true, Keycode = Key.J, CtrlPressed = true }));
        } finally {
            Input.HeldKeys = null;
        }
    }

    [Fact]
    public void PadStartIsTheGameMenuThatLeavesPause()
    {
        // While paused, BlocksInputWhileNativePaused lets this press through: toggleGameMenu opens gmenu, ending the pause.
        foreach (var profile in new[] { ClientBindings.Default, ClientBindings.Classic }) {
            var input = new GodotClientBindings();
            input.Apply(profile);
            Assert.True(input.IsPadButtonAction(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true }, ClientAction.GameMenu));
            Assert.False(input.IsPadButtonAction(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = false }, ClientAction.GameMenu));
            Assert.False(input.IsPadButtonAction(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true }, ClientAction.GameMenu));
            Assert.False(input.IsPadButtonAction(new InputEventKey { Pressed = true, Keycode = Key.Escape }, ClientAction.GameMenu));
        }
        // A chorded binding is not a plain button press.
        var chorded = new GodotClientBindings();
        chorded.Apply(ClientBindings.Default.Rebind(ClientInputDevice.Gamepad, ClientAction.GameMenu, new("Start", "Back")));
        Assert.False(chorded.IsPadButtonAction(new InputEventJoypadButton { ButtonIndex = JoyButton.Start, Pressed = true }, ClientAction.GameMenu));
    }

    [Fact]
    public void GamepadChordWinsOverTheSimpleButtonAndTriggersOnlyOnPress()
    {
        var input = new GodotClientBindings();
        input.Apply(ClientBindings.Default);
        Input.HeldButtons = [(4, JoyButton.Back)];
        Input.Axes = new() { [(4, JoyAxis.TriggerRight)] = 1 };
        InputEventJoypadMotion Trigger(float value) => new() { Axis = JoyAxis.TriggerRight, AxisValue = value, Device = 4 };
        try {
            Assert.Equal(ClientAction.Spellbook, input.Press(Trigger(0.8f)));
            Assert.True(input.Held(ClientAction.Spellbook));
            Assert.False(input.Held(ClientAction.Inventory));
            Assert.Null(input.Press(Trigger(1)));
            Input.HeldButtons.Clear();
            Assert.True(input.Held(ClientAction.Spellbook));
            Assert.False(input.Held(ClientAction.Inventory));
            input.ObserveRelease(Trigger(0));
            Assert.False(input.Held(ClientAction.Spellbook));
            Assert.Equal(ClientAction.Inventory, input.Press(Trigger(0.9f)));
        } finally {
            Input.HeldButtons = null;
            Input.Axes = null;
        }
    }

    [Theory]
    [InlineData(Key.Kp1, '1', ClientAction.Belt1)]
    [InlineData(Key.Kp8, '8', ClientAction.Belt8)]
    public void NumLockDigitsUseOnlyTheirDefaultBeltSlots(Key keypad, char digit, ClientAction belt)
    {
        var input = new GodotClientBindings();
        input.Apply(ClientBindings.Default);
        var press = new InputEventKey { Keycode = keypad, Unicode = digit, Pressed = true };
        Assert.Equal(belt, input.Press(press));
        Assert.Null(input.Press(new InputEventKey { Keycode = keypad, Pressed = true }));
        Assert.Null(input.Press(new InputEventKey { Keycode = keypad, Unicode = digit, Pressed = true, CtrlPressed = true }));
        input.Apply(ClientBindings.Default.Rebind(ClientInputDevice.Keyboard, ClientAction.Inventory, new(digit.ToString())));
        Assert.Null(input.Press(press));
        input.Apply(ClientBindings.Default.Rebind(ClientInputDevice.Keyboard, belt, new("U")));
        Assert.Null(input.Press(press));
    }

    private static InputEventKey Down(Key key) => new() { Keycode = key, Pressed = true };
}
