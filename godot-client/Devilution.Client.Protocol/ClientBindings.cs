using System.Collections.Immutable;
using System.Globalization;

namespace Devilution.Client.Protocol;

public enum ClientInputDevice { Keyboard, Gamepad }

public enum ClientAction
{
    WalkUp, WalkDown, WalkLeft, WalkRight,
    StepUp, StepDown, StepLeft, StepRight,
    Attack, Interact, Cast, StandGround, GameMenu, Help,
    Automap, Character, Inventory, Spellbook, QuestLog, Chat, Speedbook, HidePanels,
    GroundLabels, Diagnostics, HighContrast, Gamma,
    Smith, BuyFirst, Witch, ManaService, DropHeld, FriendlyMode, PreviousSpell, NextSpell,
    HealthPotion, ManaPotion,
    Belt1, Belt2, Belt3, Belt4, Belt5, Belt6, Belt7, Belt8,
    Spell1, Spell2, Spell3, Spell4, Spell5, Spell6, Spell7, Spell8, Spell9, Spell10, Spell11, Spell12, Zoom,
    Pause, PauseAlternate, AutomapType, BrightnessDown, QuickSave, QuickLoad, InterfaceToggle,
    ZoomIn, ZoomOut, ZoomReset, Run, ChatLog, GameInfo,
    QuickMessage1, QuickMessage2, QuickMessage3, QuickMessage4, PartyPanel,
}

public readonly record struct ClientBinding(string? Key, string? Modifier = null)
{
    public static ClientBinding None => default;
    public bool Bound => Key is not null;
    public override string ToString() => Key is null ? "" : Modifier is null ? Key : $"{Modifier}+{Key}";

    /** The key as a player reads it: punctuation keys by their symbol (Quoteleft is `), others by name. */
    public string Label => Key switch {
        null => "",
        "Quoteleft" => "`", "Apostrophe" => "'", "Comma" => ",", "Period" => ".", "Slash" => "/", "Backslash" => "\\",
        "Semicolon" => ";", "Bracketleft" => "[", "Bracketright" => "]",
        _ => ToString(),
    };
}

public readonly record struct ClientBindingAction(ClientAction Action, string Label, ClientBinding Keyboard, ClientBinding Gamepad)
{
    public ClientBinding Default(ClientInputDevice device) => device == ClientInputDevice.Keyboard ? Keyboard : Gamepad;
}

/**
 * Native keymapper and padmapper assign one binding per action and device.
 * The profile selects the defaults: Classic uses the native keymap (application/diablo.cpp InitKeymapActions),
 * Debug keeps the developer keys. Saved settings hold only explicit changes, so they apply to either profile.
 */
public sealed class ClientBindings : IEquatable<ClientBindings>
{
    private static readonly HashSet<string> PadKeys = new(StringComparer.Ordinal) {
        "A", "B", "X", "Y", "Back", "Guide", "Start", "LeftStick", "RightStick",
        "LeftShoulder", "RightShoulder", "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "LeftTrigger", "RightTrigger",
    };

    public static IReadOnlyList<ClientBindingAction> Actions { get; } = Array.AsReadOnly(Describe().ToArray());
    // Native keys that differ from the Debug profile. Arrows stay bound: in Classic they only scroll the automap.
    private static readonly ImmutableDictionary<ClientAction, ClientBinding> ClassicKeyboard = new Dictionary<ClientAction, ClientBinding> {
        [ClientAction.WalkUp] = ClientBinding.None, [ClientAction.WalkDown] = ClientBinding.None,
        [ClientAction.WalkLeft] = ClientBinding.None, [ClientAction.WalkRight] = ClientBinding.None,
        [ClientAction.QuestLog] = new("Q"), [ClientAction.Speedbook] = new("S"),
        [ClientAction.Diagnostics] = ClientBinding.None, [ClientAction.HighContrast] = ClientBinding.None,
        [ClientAction.Smith] = ClientBinding.None, [ClientAction.BuyFirst] = ClientBinding.None,
        [ClientAction.Witch] = ClientBinding.None, [ClientAction.ManaService] = ClientBinding.None,
        [ClientAction.DropHeld] = ClientBinding.None, [ClientAction.FriendlyMode] = ClientBinding.None,
        [ClientAction.PreviousSpell] = ClientBinding.None, [ClientAction.NextSpell] = ClientBinding.None,
        [ClientAction.Pause] = new("P"), [ClientAction.PauseAlternate] = new("Pause"), [ClientAction.AutomapType] = new("M"),
        // DecreaseBrightness and IncreaseBrightness (G is the shared Gamma row), QuickSave and QuickLoad.
        [ClientAction.BrightnessDown] = new("F"), [ClientAction.QuickSave] = new("F2"), [ClientAction.QuickLoad] = new("F3"),
        // The Debug world zoom has no native counterpart; Classic keeps the native view.
        [ClientAction.ZoomIn] = ClientBinding.None, [ClientAction.ZoomOut] = ClientBinding.None,
        [ClientAction.ZoomReset] = ClientBinding.None,
        // DevilutionX's ChatLog keymapper action; Debug keeps L for the quest log.
        [ClientAction.ChatLog] = new("L"),
        // PartyPanelSideToggle: shows or hides the party portraits when Show Party Information is on.
        [ClientAction.PartyPanel] = new("Y"),
    }.ToImmutableDictionary();

    public static ClientBindings Default { get; } = new(ClientInterface.Debug, ImmutableDictionary<(ClientInputDevice, ClientAction), ClientBinding>.Empty);
    public static ClientBindings Classic { get; } = new(ClientInterface.Classic, ImmutableDictionary<(ClientInputDevice, ClientAction), ClientBinding>.Empty);
    public static ClientBindings For(ClientInterface profile) => profile == ClientInterface.Classic ? Classic : Default;
    public ClientInterface Profile { get; }
    private readonly ImmutableDictionary<(ClientInputDevice Device, ClientAction Action), ClientBinding> changes;

    private ClientBindings(ClientInterface profile, ImmutableDictionary<(ClientInputDevice, ClientAction), ClientBinding> changes)
    {
        Profile = profile;
        this.changes = changes;
    }

    public static ClientBinding DefaultFor(ClientInterface profile, ClientInputDevice device, ClientAction action)
        => profile == ClientInterface.Classic && device == ClientInputDevice.Keyboard && ClassicKeyboard.TryGetValue(action, out var native)
            ? native : Actions[(int)action].Default(device);

    public ClientBinding DefaultFor(ClientInputDevice device, ClientAction action) => DefaultFor(Profile, device, action);

    public ClientBinding Get(ClientInputDevice device, ClientAction action)
        => changes.TryGetValue((device, action), out var value) ? value : DefaultFor(device, action);

    /**
     * Keep the explicit changes over another profile's defaults; a change that now conflicts wins, as on load. A change
     * that equals the new profile's default stays recorded, so a round trip between profiles keeps every rebind.
     */
    public ClientBindings WithProfile(ClientInterface profile)
    {
        if (profile == Profile) return this;
        var result = For(profile);
        foreach (var (key, value) in changes)
            if (!value.Bound) result = result.Set(key.Device, key.Action, value, keepDefault: true);
        foreach (var (key, value) in changes.OrderBy(entry => (entry.Key.Device, entry.Key.Action)))
            if (value.Bound) result = result.Rebind(key.Device, key.Action, value, keepDefault: true);
        return result;
    }

    public ClientAction? Find(ClientInputDevice device, ClientBinding input)
    {
        if (!input.Bound) return null;
        for (var index = 0; index < Actions.Count; index++) {
            var action = (ClientAction)index;
            if (Get(device, action) == input) return action;
        }
        return null;
    }

    public ClientBindings Rebind(ClientInputDevice device, ClientAction action, ClientBinding input)
        => Rebind(device, action, input, keepDefault: false);

    private ClientBindings Rebind(ClientInputDevice device, ClientAction action, ClientBinding input, bool keepDefault)
    {
        if (input.Bound && (!ValidKey(device, input.Key!)
            || input.Modifier is { } modifier && (device != ClientInputDevice.Gamepad || !ValidKey(device, modifier) || modifier == input.Key)))
            return this;
        var next = this;
        if (Find(device, input) is { } occupied && occupied != action)
            next = next.Set(device, occupied, ClientBinding.None, keepDefault);
        return next.Set(device, action, input, keepDefault);
    }

    public ClientBindings Reset(ClientInputDevice device, ClientAction action)
        => Rebind(device, action, DefaultFor(device, action));

    public ClientBindings Reset(ClientInputDevice device)
        => new(Profile, changes.RemoveRange(changes.Keys.Where(entry => entry.Device == device)));

    private ClientBindings Set(ClientInputDevice device, ClientAction action, ClientBinding value, bool keepDefault = false)
    {
        if (keepDefault) return new(Profile, changes.SetItem((device, action), value));
        if (Get(device, action) == value) return this;
        return new(Profile, value == DefaultFor(device, action)
            ? changes.Remove((device, action)) : changes.SetItem((device, action), value));
    }

    public static bool ValidKey(ClientInputDevice device, string key)
    {
        if (device == ClientInputDevice.Gamepad) return PadKeys.Contains(key);
        if (key.Length == 1 && key[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) return true;
        if (key is "Up" or "Down" or "Left" or "Right" or "Tab" or "Space" or "Enter" or "Alt" or "Shift" or "Pause"
            or "Home" or "End" or "Pageup" or "Pagedown" or "Insert" or "Delete" or "Backspace"
            or "Comma" or "Period" or "Slash" or "Backslash" or "Semicolon" or "Apostrophe"
            or "Bracketleft" or "Bracketright" or "Quoteleft" or "KpEnter") return true;
        return key.Length is >= 2 and <= 3 && key[0] == 'F'
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var f)
            && f is >= 1 and <= 24 && key[1] != '0';
    }

    public static ClientBindings Load(IClientSettingsStore store) => Load(store, ClientInterface.Debug);

    public static ClientBindings Load(IClientSettingsStore store, ClientInterface profile)
    {
        var result = For(profile);
        foreach (var device in Enum.GetValues<ClientInputDevice>()) {
            // Apply clears before explicit bindings, which may reuse the cleared slots.
            foreach (var row in Actions)
                if (store.TryGetString(Section(device), row.Action.ToString(), out var saved) && saved.Length == 0)
                    result = result.Set(device, row.Action, ClientBinding.None);
            foreach (var row in Actions) {
                if (!store.TryGetString(Section(device), row.Action.ToString(), out var saved) || saved.Length == 0) continue;
                var plus = saved.IndexOf('+');
                var binding = plus < 0 ? new ClientBinding(saved) : new(saved[(plus + 1)..], saved[..plus]);
                result = result.Rebind(device, row.Action, binding);
            }
        }
        return result;
    }

    public void Save(IClientSettingsStore store, ClientBindings? before)
    {
        // Only explicit changes are saved; a profile switch alone writes nothing.
        before = (before ?? For(Profile)).WithProfile(Profile);
        if (Equals(before)) return;
        var persisted = Load(store, Profile);
        var next = persisted;
        var devices = Enum.GetValues<ClientInputDevice>();
        // Resolve conflicts against the latest file while C1 holds its write lease.
        // A window may have rebound the input since this window last read its options.
        foreach (var device in devices)
        foreach (var row in Actions) {
            var control = Get(device, row.Action);
            if (!control.Bound && control != before.Get(device, row.Action))
                next = next.Set(device, row.Action, control);
        }
        foreach (var device in devices)
        foreach (var row in Actions) {
            var control = Get(device, row.Action);
            if (control.Bound && control != before.Get(device, row.Action))
                next = next.Rebind(device, row.Action, control);
        }
        foreach (var device in devices)
        foreach (var row in Actions) {
            var control = next.Get(device, row.Action);
            if (control != persisted.Get(device, row.Action))
                store.SetString(Section(device), row.Action.ToString(), control.ToString());
        }
    }

    /** Equal when the profile and every effective binding match; a recorded change equal to its default is not a difference. */
    public bool Equals(ClientBindings? other)
    {
        if (ReferenceEquals(this, other)) return true;
        if (other is null || Profile != other.Profile) return false;
        foreach (var (key, _) in changes.Concat(other.changes))
            if (Get(key.Device, key.Action) != other.Get(key.Device, key.Action)) return false;
        return true;
    }

    public override bool Equals(object? obj) => obj is ClientBindings other && Equals(other);
    public override int GetHashCode() => changes.Where(entry => entry.Value != DefaultFor(entry.Key.Device, entry.Key.Action))
        .Aggregate((int)Profile, (hash, entry) => hash ^ HashCode.Combine(entry.Key, entry.Value));

    public static int BeltSlot(ClientAction action) => action is >= ClientAction.Belt1 and <= ClientAction.Belt8
        ? action - ClientAction.Belt1 : -1;

    public static int SpellSlot(ClientAction action) => action is >= ClientAction.Spell1 and <= ClientAction.Spell12
        ? action - ClientAction.Spell1 : -1;

    private static string Section(ClientInputDevice device) => device == ClientInputDevice.Keyboard ? "keymapping" : "padmapping";

    private static IEnumerable<ClientBindingAction> Describe()
    {
        static ClientBindingAction Row(ClientAction action, string label, string? key = null, string? pad = null, string? modifier = null)
            => new(action, label, new(key), new(pad, modifier));

        yield return Row(ClientAction.WalkUp, "Move up", "W", "DpadUp");
        yield return Row(ClientAction.WalkDown, "Move down", "S", "DpadDown");
        yield return Row(ClientAction.WalkLeft, "Move left", "A", "DpadLeft");
        yield return Row(ClientAction.WalkRight, "Move right", "D", "DpadRight");
        yield return Row(ClientAction.StepUp, "Step north", "Up");
        yield return Row(ClientAction.StepDown, "Step south", "Down");
        yield return Row(ClientAction.StepLeft, "Step west", "Left");
        yield return Row(ClientAction.StepRight, "Step east", "Right");
        yield return Row(ClientAction.Attack, "Primary action", pad: "B");
        yield return Row(ClientAction.Interact, "Secondary action", pad: "Y");
        yield return Row(ClientAction.Cast, "Spell action", pad: "X");
        yield return Row(ClientAction.StandGround, "Stand ground");
        yield return Row(ClientAction.GameMenu, "Game menu", pad: "Start");
        yield return Row(ClientAction.Help, "Help", "F1");
        yield return Row(ClientAction.Automap, "Toggle automap", "Tab", "LeftStick");
        yield return Row(ClientAction.Character, "Character", "C", "LeftTrigger");
        yield return Row(ClientAction.Inventory, "Inventory", "I", "RightTrigger");
        yield return Row(ClientAction.Spellbook, "Spellbook", "B", "RightTrigger", "Back");
        yield return Row(ClientAction.QuestLog, "Quest log", "L", "LeftTrigger", "Back");
        yield return Row(ClientAction.Chat, "Talk", "Enter");
        yield return Row(ClientAction.Speedbook, "Speedbook", pad: "A");
        yield return Row(ClientAction.HidePanels, "Hide info screens", "Space");
        yield return Row(ClientAction.GroundLabels, "Show Item Labels", "Alt");
        yield return Row(ClientAction.Diagnostics, "Diagnostics", "F3");
        yield return Row(ClientAction.HighContrast, "High contrast", "F4");
        yield return Row(ClientAction.Gamma, "Gamma", "G");
        yield return Row(ClientAction.Smith, "Open Smith", "O");
        yield return Row(ClientAction.BuyFirst, "Buy first Smith offer", "P");
        yield return Row(ClientAction.Witch, "Open Witch", "M");
        yield return Row(ClientAction.ManaService, "Refill mana", "R");
        yield return Row(ClientAction.DropHeld, "Drop held item", "X");
        yield return Row(ClientAction.FriendlyMode, "Friendly mode", "F");
        yield return Row(ClientAction.PreviousSpell, "Previous quick spell", "Q");
        yield return Row(ClientAction.NextSpell, "Next quick spell", "E");
        yield return Row(ClientAction.HealthPotion, "Use health potion", pad: "LeftShoulder");
        yield return Row(ClientAction.ManaPotion, "Use mana potion", pad: "RightShoulder");
        for (var slot = 0; slot < 8; slot++)
            yield return Row(ClientAction.Belt1 + slot, "Belt item " + (slot + 1), (slot + 1).ToString(CultureInfo.InvariantCulture));
        for (var slot = 0; slot < 12; slot++)
            yield return Row(ClientAction.Spell1 + slot, "Quick spell " + (slot + 1), slot < 4 ? $"F{slot + 5}" : null);
        yield return Row(ClientAction.Zoom, "Zoom", "Z");
        yield return Row(ClientAction.Pause, "Pause game");
        yield return Row(ClientAction.PauseAlternate, "Pause game (alternate)");
        yield return Row(ClientAction.AutomapType, "Cycle automap type");
        yield return Row(ClientAction.BrightnessDown, "Decrease brightness");
        yield return Row(ClientAction.QuickSave, "Quick save");
        yield return Row(ClientAction.QuickLoad, "Quick load");
        // Godevilution's Classic/Debug switch: ` (Quoteleft) has no native keymapper action and no Debug binding.
        yield return Row(ClientAction.InterfaceToggle, "Switch interface", "Quoteleft");
        // The Debug world zoom: + and - already set the game speed, so Page Up and Page Down zoom and Home resets.
        yield return Row(ClientAction.ZoomIn, "Zoom in (Debug)", "Pageup");
        yield return Row(ClientAction.ZoomOut, "Zoom out (Debug)", "Pagedown");
        yield return Row(ClientAction.ZoomReset, "Reset zoom (Debug)", "Home");
        // Godevilution's hold-to-run. T is free in both profiles and in the native keymapper; Shift stays stand-ground,
        // Ctrl the forced walk and Alt the item labels. RightStick (native LeftMouseClick1) is free in Godevilution's pad map.
        yield return Row(ClientAction.Run, "Run (hold)", "T", "RightStick");
        // DevilutionX keymapper actions ChatLog (L, Classic only) and GameInfo (V).
        yield return Row(ClientAction.ChatLog, "Chat log");
        yield return Row(ClientAction.GameInfo, "Game info", "V");
        // Native QuickMessage1-4 on F9-F12: the default messages, sent to every player.
        for (var slot = 0; slot < 4; slot++)
            yield return Row(ClientAction.QuickMessage1 + slot, "Quick message " + (slot + 1), $"F{slot + 9}");
        // PartyPanelSideToggle (Y, Classic only): Debug has no party portraits.
        yield return Row(ClientAction.PartyPanel, "Party panel");
    }
}
