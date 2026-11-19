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
}

public readonly record struct ClientBinding(string? Key, string? Modifier = null)
{
    public static ClientBinding None => default;
    public bool Bound => Key is not null;
    public override string ToString() => Key is null ? "" : Modifier is null ? Key : $"{Modifier}+{Key}";
}

public readonly record struct ClientBindingAction(ClientAction Action, string Label, ClientBinding Keyboard, ClientBinding Gamepad)
{
    public ClientBinding Default(ClientInputDevice device) => device == ClientInputDevice.Keyboard ? Keyboard : Gamepad;
}

/** Native keymapper and padmapper assign one binding per action and device. */
public sealed class ClientBindings : IEquatable<ClientBindings>
{
    private static readonly HashSet<string> PadKeys = new(StringComparer.Ordinal) {
        "A", "B", "X", "Y", "Back", "Guide", "Start", "LeftStick", "RightStick",
        "LeftShoulder", "RightShoulder", "DpadUp", "DpadDown", "DpadLeft", "DpadRight", "LeftTrigger", "RightTrigger",
    };

    public static IReadOnlyList<ClientBindingAction> Actions { get; } = Array.AsReadOnly(Describe().ToArray());
    public static ClientBindings Default { get; } = new(ImmutableDictionary<(ClientInputDevice, ClientAction), ClientBinding>.Empty);
    private readonly ImmutableDictionary<(ClientInputDevice Device, ClientAction Action), ClientBinding> changes;

    private ClientBindings(ImmutableDictionary<(ClientInputDevice, ClientAction), ClientBinding> changes) => this.changes = changes;

    public ClientBinding Get(ClientInputDevice device, ClientAction action)
        => changes.TryGetValue((device, action), out var value) ? value : Actions[(int)action].Default(device);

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
    {
        if (input.Bound && (!ValidKey(device, input.Key!)
            || input.Modifier is { } modifier && (device != ClientInputDevice.Gamepad || !ValidKey(device, modifier) || modifier == input.Key)))
            return this;
        var next = this;
        if (Find(device, input) is { } occupied && occupied != action)
            next = next.Set(device, occupied, ClientBinding.None);
        return next.Set(device, action, input);
    }

    public ClientBindings Reset(ClientInputDevice device, ClientAction action)
        => Rebind(device, action, Actions[(int)action].Default(device));

    public ClientBindings Reset(ClientInputDevice device)
        => new(changes.RemoveRange(changes.Keys.Where(entry => entry.Device == device)));

    private ClientBindings Set(ClientInputDevice device, ClientAction action, ClientBinding value)
    {
        if (Get(device, action) == value) return this;
        return new(value == Actions[(int)action].Default(device)
            ? changes.Remove((device, action)) : changes.SetItem((device, action), value));
    }

    public static bool ValidKey(ClientInputDevice device, string key)
    {
        if (device == ClientInputDevice.Gamepad) return PadKeys.Contains(key);
        if (key.Length == 1 && key[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9')) return true;
        if (key is "Up" or "Down" or "Left" or "Right" or "Tab" or "Space" or "Enter" or "Alt" or "Shift"
            or "Home" or "End" or "Pageup" or "Pagedown" or "Insert" or "Delete" or "Backspace"
            or "Comma" or "Period" or "Slash" or "Backslash" or "Semicolon" or "Apostrophe"
            or "Bracketleft" or "Bracketright" or "Quoteleft" or "KpEnter") return true;
        return key.Length is >= 2 and <= 3 && key[0] == 'F'
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var f)
            && f is >= 1 and <= 24 && key[1] != '0';
    }

    public static ClientBindings Load(IClientSettingsStore store)
    {
        var result = Default;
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
        before ??= Default;
        if (Equals(before)) return;
        var persisted = Load(store);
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

    public bool Equals(ClientBindings? other) => ReferenceEquals(this, other)
        || other is not null && changes.Count == other.changes.Count
        && changes.All(entry => other.changes.TryGetValue(entry.Key, out var value) && entry.Value == value);
    public override bool Equals(object? obj) => obj is ClientBindings other && Equals(other);
    public override int GetHashCode() => changes.Aggregate(0, (hash, entry) => hash ^ HashCode.Combine(entry.Key, entry.Value));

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
    }
}
