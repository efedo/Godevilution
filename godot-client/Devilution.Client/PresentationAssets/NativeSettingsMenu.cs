using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

internal enum NativeSettingKind { Boolean, List, Key, Pad }

/**
 * One OptionEntryBase of the settings menu: a boolean, a list, or a keymapper or padmapper action. Values are read
 * from and written to ClientOptions; RecreateUi entries rebuild the screen, as OptionEntryFlags::RecreateUI does.
 */
internal sealed record NativeSettingEntry(string Name, string Description, NativeSettingKind Kind,
    IReadOnlyList<string> Choices, Func<ClientOptions, int> Get, Func<ClientOptions, int, ClientOptions> Set,
    ClientAction Action = default, bool RecreateUi = false)
{
    internal static readonly string[] OnOff = ["OFF", "ON"];

    public ClientInputDevice Device => Kind == NativeSettingKind.Pad ? ClientInputDevice.Gamepad : ClientInputDevice.Keyboard;

    /** GetValueDescription: ON or OFF, the list entry, or the bound key or button combo. */
    public string ValueDescription(ClientOptions options) => Kind switch {
        NativeSettingKind.Key or NativeSettingKind.Pad => options.Bindings.Get(Device, Action).ToString(),
        _ => Choices[Math.Clamp(Get(options), 0, Choices.Count - 1)],
    };

    public static NativeSettingEntry Flag(string name, string description, Func<ClientOptions, bool> get,
        Func<ClientOptions, bool, ClientOptions> set, bool recreateUi = false)
        => new(name, description, NativeSettingKind.Boolean, OnOff, o => get(o) ? 1 : 0, (o, v) => set(o, v != 0), RecreateUi: recreateUi);

    /** A list over the given values; a saved value outside them shows the first entry. */
    public static NativeSettingEntry List<T>(string name, string description, IReadOnlyList<(string Name, T Value)> values,
        Func<ClientOptions, T> get, Func<ClientOptions, T, ClientOptions> set, bool recreateUi = false)
        => new(name, description, NativeSettingKind.List, values.Select(v => v.Name).ToArray(),
            o => Math.Max(0, values.Select(v => v.Value).ToList().IndexOf(get(o))), (o, i) => set(o, values[i].Value),
            RecreateUi: recreateUi);
}

internal sealed record NativeSettingCategory(string Name, string Description, IReadOnlyList<NativeSettingEntry> Entries);

/** The client's option categories in the DevilutionX order, with Godevilution's Interface category first. */
internal static class NativeSettingsCatalog
{
    internal static readonly int[] FrameLimits = [0, 30, 60, 90, 120, 144, 165, 240, 360];

    /** The Interface entry switches at once through the same path as the interface hotkey, which also saves it. */
    internal static IReadOnlyList<NativeSettingCategory> Build(IReadOnlyList<string> audioDevices, bool canPauseOnFocusLoss,
        Func<ClientInterface> interfaceChoice, Action<ClientInterface> chooseInterface, string interfaceKey = "")
    {
        var languages = NativeClientLanguage.Choices.Where(locale => locale.Available).Select(locale => (locale.Name, locale.Code))
            .ToArray();
        var devices = new[] { ("Default", "") }.Concat(audioDevices.Where(device => device is not ("" or "Default"))
            .Distinct(StringComparer.Ordinal).Select(device => (device, device))).ToArray();
        var gameplay = new List<NativeSettingEntry> {
            NativeSettingEntry.Flag("Grab Input", "When enabled mouse is locked to the game window.", o => o.GrabInput,
                (o, v) => o with { GrabInput = v }),
        };
        if (canPauseOnFocusLoss)
            gameplay.Add(NativeSettingEntry.Flag("Pause Game When Window Loses Focus",
                "When enabled, the game will pause when focus is lost.", o => o.PauseOnFocusLoss,
                (o, v) => o with { PauseOnFocusLoss = v }));
        gameplay.AddRange([
            NativeSettingEntry.Flag("Quick Cast", "Spell hotkeys instantly cast the spell, rather than switching the readied spell.",
                o => o.QuickCast, (o, v) => o with { QuickCast = v }),
            NativeSettingEntry.Flag("Show Item Graphics in Stores", "Show item graphics to the left of item descriptions in store menus.",
                o => o.ShowStoreItemGraphics, (o, v) => o with { ShowStoreItemGraphics = v }),
            NativeSettingEntry.Flag("Floating Item Info", "Show item information next to the hovered item.",
                o => o.FloatingItemInfo, (o, v) => o with { FloatingItemInfo = v }),
            NativeSettingEntry.Flag("Show Item Labels", "Show labels for items on the ground.", o => o.GroundLabels,
                (o, v) => o with { GroundLabels = v }),
            NativeSettingEntry.Flag("Show Monster Type", "Hovering over a monster will display the type of monster in the description box in the UI.",
                o => o.MonsterType, (o, v) => o with { MonsterType = v }),
            NativeSettingEntry.Flag("Enemy Health Bar", "Enemy Health Bar is displayed at the top of the screen.",
                o => o.EnemyHealthBar, (o, v) => o with { EnemyHealthBar = v }),
            NativeSettingEntry.Flag("Show Health and Mana Values", "Displays current and maximum values on the health and mana globes.",
                o => o.ResourceValues, (o, v) => o with { ResourceValues = v }),
            NativeSettingEntry.Flag("Experience Bar", "Experience Bar is added to the UI at the bottom of the screen.",
                o => o.ExperienceBar, (o, v) => o with { ExperienceBar = v }),
            NativeSettingEntry.Flag("Show Party Information", "Displays the health and mana of all connected multiplayer party members.",
                o => o.PartyInfo, (o, v) => o with { PartyInfo = v }),
            // The Run binding, the same entry as in Keymapping.
            new NativeSettingEntry("Run", "Hold to run: every walk moves at twice the speed. Multiplayer hosts may turn it off.",
                NativeSettingKind.Key, [], _ => 0, (o, _) => o, ClientAction.Run),
        ]);
        return [
            new("Interface", "Godevilution interface settings.", [
                NativeSettingEntry.List("Interface",
                    "Classic draws the original game's screens; Debug shows the development panels."
                    + (interfaceKey.Length > 0 ? $" {interfaceKey} switches between them." : ""),
                    [("Classic", ClientInterface.Classic), ("Debug", ClientInterface.Debug)], _ => interfaceChoice(),
                    (o, v) => {
                        chooseInterface(v);
                        return o;
                    }),
                NativeSettingEntry.Flag("Helper Overlays", "Debug interface: shows the helper overlays over the world.",
                    o => o.HelperOverlays, (o, v) => o with { HelperOverlays = v }),
                NativeSettingEntry.Flag("High Contrast", "Debug interface: uses high contrast panels.", o => o.HighContrast,
                    (o, v) => o with { HighContrast = v }),
                NativeSettingEntry.Flag("Diagnostics", "Debug interface: shows the diagnostics panel.", o => o.Diagnostics,
                    (o, v) => o with { Diagnostics = v }),
            ]),
            new("Language", "Define what language to use in game.", [
                NativeSettingEntry.List("Language", "Define what language to use in game.", languages, o => o.Language,
                    (o, v) => o with { Language = v }, recreateUi: true),
            ]),
            new("Start Up", "Start Up Settings", [
                NativeSettingEntry.List("Intro", "Shown Intro cinematic.",
                    [("OFF", ClientIntro.Off), ("Once", ClientIntro.Once), ("ON", ClientIntro.On)], o => o.Intro,
                    (o, v) => o with { Intro = v }),
                NativeSettingEntry.List("Splash", "Shown splash screen.",
                    [("Logo and Title Screen", ClientSplash.LogoAndTitle), ("Title Screen", ClientSplash.Title), ("None", ClientSplash.None)],
                    o => o.Splash, (o, v) => o with { Splash = v }),
            ]),
            new("Audio", "Audio Settings", [
                NativeSettingEntry.Flag("Walking Sound", "Player emits sound when walking.", o => o.WalkingSound,
                    (o, v) => o with { WalkingSound = v }),
                NativeSettingEntry.Flag("Item Pickup Sound", "Picking up items emits the items pickup sound.", o => o.ItemPickupSound,
                    (o, v) => o with { ItemPickupSound = v }),
                NativeSettingEntry.Flag("Mute When Unfocused", "Mutes the game while its window does not have focus.",
                    o => o.MuteOnFocusLoss, (o, v) => o with { MuteOnFocusLoss = v }),
                NativeSettingEntry.List("Device", "Audio device.", devices, o => o.AudioDevice, (o, v) => o with { AudioDevice = v }),
            ]),
            new("Graphics", "Graphics Settings", [
                NativeSettingEntry.Flag("Fullscreen", "Display the game in windowed or fullscreen mode.", o => o.Fullscreen,
                    (o, v) => o with { Fullscreen = v }),
                NativeSettingEntry.List("Resolution", "Affect the game's internal resolution and determine your view area.",
                    [("Default", 0), ("960x600", 960), ("1280x720", 1280), ("1600x900", 1600), ("1920x1080", 1920)],
                    o => o.ResolutionWidth, (o, v) => o with { ResolutionWidth = v }),
                NativeSettingEntry.List("Scaling", "Responsive fills the window; Fit and Integer keep the 640x480 Classic frame.",
                    [("Responsive", ClientScaling.Responsive), ("Fit", ClientScaling.Fit), ("Integer", ClientScaling.Integer)],
                    o => o.Scaling, (o, v) => o with { Scaling = v }),
                NativeSettingEntry.List("Scaling Filter",
                    "Sharp keeps whole pixels and softens only their edges; Nearest repeats pixels; Smooth blends them.",
                    [("Sharp", ClientScalingFilter.Sharp), ("Nearest", ClientScalingFilter.Nearest), ("Smooth", ClientScalingFilter.Smooth)],
                    o => o.ScalingFilter, (o, v) => o with { ScalingFilter = v }),
                NativeSettingEntry.Flag("Vertical Sync", "Forces waiting for Vertical Sync. Prevents tearing effect when drawing a frame.",
                    o => o.VSync, (o, v) => o with { VSync = v }),
                NativeSettingEntry.List("Frame Limit", "Limits the frame rate; 0 shows frames as fast as possible.",
                    FrameLimits.Select(limit => (limit == 0 ? "Unlimited" : limit.ToString(System.Globalization.CultureInfo.InvariantCulture), limit))
                        .ToArray(), o => o.FrameLimit, (o, v) => o with { FrameLimit = v }),
                NativeSettingEntry.Flag("Zoom", "Zoom on when enabled.", o => o.Zoom, (o, v) => o with { Zoom = v }),
                NativeSettingEntry.Flag("Color Cycling", "Color cycling effect used for water, lava, and acid animation.",
                    o => o.ColorCycling, (o, v) => o with { ColorCycling = v }),
                NativeSettingEntry.Flag("Show FPS", "Displays the FPS in the upper left corner of the screen.", o => o.ShowFps,
                    (o, v) => o with { ShowFps = v }),
                NativeSettingEntry.Flag("Smooth Lighting", "Blends the light levels between tiles.", o => o.SmoothLighting,
                    (o, v) => o with { SmoothLighting = v }),
            ]),
            new("Gameplay", "Gameplay Settings", gameplay),
            new("Keymapping", "Keymapping Settings", ClientBindings.Actions.Select(action => new NativeSettingEntry(action.Label,
                "", NativeSettingKind.Key, [], _ => 0, (o, _) => o, action.Action)).ToArray()),
            new("Padmapping", "Padmapping Settings", ClientBindings.Actions.Select(action => new NativeSettingEntry(action.Label,
                "", NativeSettingKind.Pad, [], _ => 0, (o, _) => o, action.Action)).ToArray()),
        ];
    }
}

internal enum NativeSettingsShown { Categories, Settings, ListOption, KeyInput, PadInput }

/**
 * ui/menu/settingsmenu.cpp: Settings, then a category's entries, then a list, key or pad screen; Previous Menu and Esc
 * go back one level. The owner rebuilds the screen after every change, from Screen().
 */
internal sealed class NativeSettingsMenu
{
    internal const int IndexKeyOrPadInput = 1;
    internal const int IndexPadTimerText = 2;
    internal const int PreviousMenu = -2, UnbindKey = -3, BindPadButton = -4, UnbindPadButton = -5, None = -1;
    internal const int ListItemHeight = 26;
    private const uint PadEntryMilliseconds = 10000;

    private readonly IReadOnlyList<NativeSettingCategory> categories;
    private readonly Func<ClientOptions> read;
    private readonly Action<ClientOptions> write;
    private readonly List<NativeSettingEntry> shownOptions = [];
    private uint padEntryStart;
    private string? padFirst;
    private ClientBinding padCombo;

    public NativeSettingsMenu(IReadOnlyList<NativeSettingCategory> categories, Func<ClientOptions> read, Action<ClientOptions> write)
        => (this.categories, this.read, this.write) = (categories, read, write);

    public NativeSettingsShown Shown { get; private set; }
    public NativeSettingCategory? Category { get; private set; }
    public NativeSettingEntry? Option { get; private set; }
    public bool BackToMain { get; private set; }
    /** A RecreateUI entry changed: the owner must rebuild everything, including the interface choice. */
    public bool RecreateUi { get; private set; }
    public bool PadEntryActive => padEntryStart != 0;

    internal sealed record Screen(string Title, IReadOnlyList<NativeMenuListItem> Items, int SelectedItem);

    /** NeedsTwoLinesToDisplayOption: "{}: {}" in GameFont24 against the list width less 90. */
    internal static bool NeedsTwoLines(string name, string value, int listWidth, Func<string, int> lineWidth24)
        => lineWidth24($"{name}: {value}") >= listWidth - 90;

    /** The entries of the current screen, then a gap and Previous Menu, as UiSettingsMenu builds them. */
    public Screen Build(int listWidth, Func<string, int> lineWidth24, uint now = 0)
    {
        RecreateUi = false;
        shownOptions.Clear();
        var options = read();
        var items = new List<NativeMenuListItem>();
        var select = 0;
        string title;
        switch (Shown) {
        case NativeSettingsShown.Categories:
            title = "Settings";
            for (var i = 0; i < categories.Count; i++) {
                if (categories[i].Entries.Count == 0) continue;
                if (Category == categories[i]) select = items.Count;
                items.Add(new(categories[i].Name, i, NativeUiFlags.ColorUiGold));
            }
            break;
        case NativeSettingsShown.Settings:
            title = Category!.Name;
            foreach (var entry in Category.Entries) {
                if (Option == entry) select = items.Count;
                var id = shownOptions.Count;
                var value = entry.ValueDescription(options);
                if (NeedsTwoLines(entry.Name, value, listWidth, lineWidth24)) {
                    items.Add(new($"{entry.Name}:", id, NativeUiFlags.ColorUiGold | NativeUiFlags.NeedsNextElement));
                    items.Add(new(value, id, NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled));
                } else {
                    items.Add(new($"{entry.Name}: {value}", id, NativeUiFlags.ColorUiGold) {
                        Segments = [($"{entry.Name}: ", NativeUiFlags.ColorUiGold), (value, NativeUiFlags.ColorUiSilver)],
                    });
                }
                shownOptions.Add(entry);
            }
            break;
        case NativeSettingsShown.ListOption:
            title = Option!.Name;
            for (var i = 0; i < Option.Choices.Count; i++) items.Add(new(Option.Choices[i], i, NativeUiFlags.ColorUiGold));
            select = Option.Get(options);
            break;
        case NativeSettingsShown.KeyInput:
            title = Option!.Name;
            items.Add(new("Bound key:", None, NativeUiFlags.ColorWhitegold | NativeUiFlags.ElementDisabled));
            items.Add(new(Option.ValueDescription(options), None, NativeUiFlags.ColorUiGold));
            select = IndexKeyOrPadInput;
            items.Add(new("Press any key to change.", None, NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled));
            items.Add(new("", None, NativeUiFlags.ElementDisabled));
            items.Add(new("Unbind key", UnbindKey, NativeUiFlags.ColorUiGold));
            break;
        default:
            title = Option!.Name;
            items.Add(new("Bound button combo:", None, NativeUiFlags.ColorWhitegold | NativeUiFlags.ElementDisabled));
            items.Add(new(Option.ValueDescription(options), BindPadButton, NativeUiFlags.ColorUiGold));
            select = IndexKeyOrPadInput;
            items.Add(new(PadTimerText(now), None, NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled));
            items.Add(new("", None, NativeUiFlags.ElementDisabled));
            items.Add(new("Unbind button combo", UnbindPadButton, NativeUiFlags.ColorUiGold));
            // StartPadEntryTimer removes the entries after the timer while a combo is being entered.
            if (PadEntryActive)
                for (var i = IndexPadTimerText + 1; i < items.Count; i++) items[i].Flags |= NativeUiFlags.ElementHidden;
            break;
        }
        items.Add(new("", None, NativeUiFlags.ElementDisabled));
        items.Add(new("Previous Menu", PreviousMenu, NativeUiFlags.ColorUiGold));
        if (Shown == NativeSettingsShown.PadInput && PadEntryActive) items[^1].Flags |= NativeUiFlags.ElementHidden;
        return new(title, items, select);
    }

    /** ItemFocused: the category's or option's description, or nothing for a special entry. */
    public string Description(NativeMenuListItem item) => Shown switch {
        NativeSettingsShown.Categories when item.Value >= 0 => categories[item.Value].Description,
        NativeSettingsShown.Settings when item.Value >= 0 => shownOptions[item.Value].Description,
        NativeSettingsShown.ListOption or NativeSettingsShown.KeyInput or NativeSettingsShown.PadInput => Option!.Description,
        _ => "",
    };

    /** ItemSelected: changes go to the owner through write; the owner then rebuilds the screen. */
    public void Select(NativeMenuListItem item, uint now = 0)
    {
        switch (item.Value) {
        case PreviousMenu: Back(); return;
        case UnbindKey or UnbindPadButton:
            Bind(ClientBinding.None);
            return;
        case BindPadButton:
            padEntryStart = Math.Max(1u, now);
            padFirst = null;
            padCombo = default;
            return;
        case < 0: return;
        }
        switch (Shown) {
        case NativeSettingsShown.Categories:
            Category = categories[item.Value];
            Option = null;
            Shown = NativeSettingsShown.Settings;
            break;
        case NativeSettingsShown.Settings:
            var entry = shownOptions[item.Value];
            Option = entry;
            switch (entry.Kind) {
            case NativeSettingKind.List when entry.Choices.Count > 2: Shown = NativeSettingsShown.ListOption; break;
            case NativeSettingKind.List or NativeSettingKind.Boolean:
                // A two-entry list or a boolean changes in place.
                Change(entry, (entry.Get(read()) + 1) % Math.Max(1, entry.Choices.Count));
                break;
            case NativeSettingKind.Key: Shown = NativeSettingsShown.KeyInput; break;
            case NativeSettingKind.Pad: Shown = NativeSettingsShown.PadInput; break;
            }
            break;
        case NativeSettingsShown.ListOption:
            Change(Option!, item.Value);
            Back();
            break;
        }
    }

    /** EscPressed: GoBackOneMenuLevel. */
    public void Back()
    {
        StopPadEntry();
        switch (Shown) {
        case NativeSettingsShown.Categories: BackToMain = true; break;
        case NativeSettingsShown.Settings: Shown = NativeSettingsShown.Categories; break;
        default: Shown = NativeSettingsShown.Settings; break;
        }
    }

    private void Change(NativeSettingEntry entry, int index)
    {
        write(entry.Set(read(), index));
        RecreateUi |= entry.RecreateUi;
    }

    /** The key screen's event handler: binds a key while the value is focused. Returns whether it took the key. */
    public bool TryBindKey(string key, int selectedItem)
    {
        if (Shown != NativeSettingsShown.KeyInput || selectedItem != IndexKeyOrPadInput
            || !ClientBindings.ValidKey(ClientInputDevice.Keyboard, key)) return false;
        Bind(new(key));
        return true;
    }

    /**
     * The pad screen's event handler while the timer runs: the first button pressed and a second one held with it
     * form a combo; releasing everything ends the entry. Returns whether the timer took the input.
     */
    public bool PadEdge(string button, bool down)
    {
        if (!PadEntryActive) return false;
        if (!ClientBindings.ValidKey(ClientInputDevice.Gamepad, button)) return true;
        if (down) {
            if (padFirst is null) {
                padFirst = button;
                padCombo = new(button);
            } else if (button != padFirst) {
                padCombo = new(button, padFirst);
            }
            Bind(padCombo, stop: false);
        } else if (padFirst is not null && (button == padFirst || button == padCombo.Key)) {
            StopPadEntry();
        }
        return true;
    }

    /** UpdatePadEntryTimerText: a ten second countdown, then the timer stops. */
    public string PadTimerText(uint now)
    {
        if (!PadEntryActive) return "";
        var elapsed = now - padEntryStart;
        if (elapsed > PadEntryMilliseconds) {
            StopPadEntry();
            return "";
        }
        return $"Press gamepad buttons to change. {10 - elapsed / 1000}";
    }

    public void StopPadEntry()
    {
        padEntryStart = 0;
        padFirst = null;
        padCombo = default;
    }

    private void Bind(ClientBinding binding, bool stop = true)
    {
        var options = read();
        write(options with { Bindings = options.Bindings.Rebind(Option!.Device, Option.Action, binding) });
        if (stop) StopPadEntry();
    }

    /** The UiSettingsMenu layout for a 640-pixel screen: the list grows to eight rows above the description. */
    internal static (List<NativeMenuElement> Elements, NativeMenuList List, NativeMenuArtText Description) Elements(Screen screen,
        int screenWidth = NativeMenuCanvasLayout.Width, int screenHeight = NativeMenuCanvasLayout.Height, bool smallFontTall = false)
    {
        var uiWidth = Math.Clamp(screenWidth, 640, 720);
        var uiX = (screenWidth - uiWidth) / 2;
        var descriptionLineHeight = smallFontTall ? 20 : 18;
        var descriptionMarginTop = smallFontTall ? 10 : 16;
        var listHeight = Math.Min(screen.Items.Count * ListItemHeight, screenHeight - 272);
        var list = new NativeUiRect(uiX + 50, 204, uiWidth - 100, listHeight);
        var description = new NativeMenuArtText("", new(list.X - 26, list.Y + list.Height + descriptionMarginTop, uiWidth - 50,
            80 - descriptionMarginTop), NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.AlignCenter, 1,
            descriptionLineHeight);
        var menuList = new NativeMenuList(screen.Items, list.Height / ListItemHeight, list.X, list.Y, list.Width, ListItemHeight,
            NativeUiFlags.FontSize24 | NativeUiFlags.AlignCenter);
        var elements = new List<NativeMenuElement> {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuArtText(screen.Title, new(uiX, 161, uiWidth, 35),
                NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver | NativeUiFlags.AlignCenter, 8),
            new NativeMenuScrollbar(new(list.X + list.Width + 5, list.Y, 25, list.Height)),
            description,
            menuList,
        };
        return (elements, menuList, description);
    }
}
