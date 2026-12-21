using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** What the in-game menu reads and does; the owner maps each to the session's existing operations. */
internal sealed class NativeGameMenuHost
{
    public Func<bool> Multiplayer { get; init; } = () => false;
    /** gbValidSaveFile. */
    public Func<bool> ValidSave { get; init; } = () => false;
    /** _pmode != PM_DEATH && !deathflag. */
    public Func<bool> Living { get; init; } = () => true;
    /** deathflag: Restart In Town is enabled only while the hero is dead. */
    public Func<bool> Dead { get; init; } = () => false;
    /** gbSndInited. */
    public Func<bool> SoundAvailable { get; init; } = () => true;
    public Func<ClientOptions> Options { get; init; } = () => new();
    public Action<ClientOptions> SetOptions { get; init; } = _ => { };
    /** Whether this player may set the speed (single player with a host that allows it), and the applied multiplier. */
    public Func<(bool Editable, uint Applied)> Speed { get; init; } = () => (false, GameSpeedLimits.Minimum);
    public Action<uint> SetSpeed { get; init; } = _ => { };
    public Action Save { get; init; } = () => { };
    public Action Load { get; init; } = () => { };
    public Action NewGame { get; init; } = () => { };
    public Action RestartInTown { get; init; } = () => { };
    public Action Quit { get; init; } = () => { };
    public Action<NativeInterfaceCue>? Cue { get; init; }
}

/**
 * The original Diablo 1.09 gamemenu.cpp on NativeGameMenu: the single and multiplayer menus, the Options submenu and
 * their handlers. Godevilution adds one item, the Speed slider over its speed steps (1x to 20x) before Previous Menu.
 * The slider step counts and the Gamma click toggle follow legacy-native's ui/gamemenu.cpp.
 */
internal enum NativeGameMenuClose { None, Forget, Wait, Close }

internal sealed class NativeGameMenus
{
    internal const int VolumeSteps = 64;
    internal const int BrightnessSteps = 21;
    private readonly NativeGameMenu menu;
    private readonly NativeGameMenuHost host;
    private readonly NativeGameMenuItem[] single, multi, options;

    public NativeGameMenus(NativeGameMenu menu, NativeGameMenuHost host)
    {
        this.menu = menu;
        this.host = host;
        single = [
            new("Save Game", _ => host.Save()),
            new("Options", _ => ShowOptions()),
            new("New Game", _ => host.NewGame()),
            new("Load Game", _ => host.Load()),
            new("Quit Diablo", _ => host.Quit()),
        ];
        multi = [
            new("Options", _ => ShowOptions()),
            new("New Game", _ => host.NewGame()),
            new("Restart In Town", _ => host.RestartInTown()),
            new("Quit Diablo", _ => host.Quit()),
        ];
        options = [
            new("", MusicVolume, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag),
            new("", SoundVolume, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag),
            new("Gamma", Brightness, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag),
            new("", ColorCycling),
            new("Speed", Speed, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag),
            new("Previous Menu", _ => On()),
        ];
    }

    public IReadOnlyList<NativeGameMenuItem> SingleItems => single;
    public IReadOnlyList<NativeGameMenuItem> MultiItems => multi;
    public IReadOnlyList<NativeGameMenuItem> OptionItems => options;

    /** gamemenu_on: both menus refresh their enable rules on every draw. */
    public void On()
    {
        if (host.Multiplayer()) menu.SetItems(multi, UpdateMulti);
        else menu.SetItems(single, UpdateSingle);
    }

    /** gamemenu_off */
    public void Off() => menu.SetItems(null);

    /** gamemenu_handle_previous: the menu key and the panel's Menu button toggle the menu. */
    public void Toggle()
    {
        if (menu.IsActive) Off();
        else On();
    }

    /** gamemenu_update_single: Load Game needs a save; Save Game needs a living hero (a held item only ignores the click). */
    public void UpdateSingle()
    {
        single[3].Enabled = host.ValidSave();
        single[0].Enabled = host.Living();
    }

    /** gamemenu_update_multi: Restart In Town only while the hero is dead. */
    public void UpdateMulti() => multi[2].Enabled = host.Dead();

    /** GamemenuOptions */
    public void ShowOptions()
    {
        GetMusic();
        GetSound();
        GetBrightness();
        GetColorCycling();
        GetSpeed();
        menu.SetItems(options);
    }

    private static int AudioVolume(int volume, bool off) => off ? NativeAudioSettings.MinVolume : volume;

    /** GamemenuSoundMusicToggle */
    private void SoundMusicToggle(NativeGameMenuItem item, string on, string off, int volume)
    {
        if (host.SoundAvailable()) {
            item.Flags |= NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag;
            item.Text = on;
            NativeGameMenu.SliderSetSteps(item, VolumeSteps);
            NativeGameMenu.SliderSet(item, NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume, volume);
            return;
        }
        item.Flags &= ~(NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag);
        item.Text = off;
    }

    public void GetMusic()
    {
        var audio = host.Options().Audio;
        SoundMusicToggle(options[0], "Music", "Music Disabled", AudioVolume(audio.MusicVolume, audio.MusicOff));
    }

    public void GetSound()
    {
        var audio = host.Options().Audio;
        SoundMusicToggle(options[1], "Sound", "Sound Disabled", AudioVolume(audio.SfxVolume, audio.SfxOff));
    }

    public void GetBrightness()
    {
        NativeGameMenu.SliderSetSteps(options[2], BrightnessSteps);
        NativeGameMenu.SliderSet(options[2], NativeBrightness.Minimum, NativeBrightness.Maximum, host.Options().Brightness);
    }

    /** gamemenu_get_color_cycling */
    public void GetColorCycling() => options[3].Text = host.Options().ColorCycling ? "Color Cycling On" : "Color Cycling Off";

    /** GamemenuGetSpeed: a slider in single player, otherwise disabled text naming the host's speed. */
    public void GetSpeed()
    {
        var (editable, applied) = host.Speed();
        var item = options[4];
        if (!editable) {
            item.Flags &= ~(NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag);
            item.Text = applied <= GameSpeedLimits.Minimum ? "Speed: Normal" : $"Speed: {applied}x";
            return;
        }
        item.Flags |= NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag;
        item.Text = "Speed";
        NativeGameMenu.SliderSetSteps(item, GameSpeedLimits.Steps.Count - 1);
        item.SliderStep = SpeedStep(applied);
    }

    /**
     * After gmenu closed itself (Esc, or a handler's gamemenu_off), the session menu must close too: at once when no menu
     * operation runs, or on a later frame once the pause request in flight has been answered. Until then a re-render
     * must not reopen the menu the player just closed.
     */
    internal static NativeGameMenuClose CloseStep(bool shown, bool active, bool inGameMenu, bool busy)
        => !shown || active ? NativeGameMenuClose.None
            : !inGameMenu ? NativeGameMenuClose.Forget
            : busy ? NativeGameMenuClose.Wait
            : NativeGameMenuClose.Close;

    /** The QuickSave key (F2): !gbIsMultiplayer && CanPlayerTakeAction, outside any menu. */
    internal static bool QuickSaveAllowed(bool multiplayer, bool living, bool menuOpen) => !multiplayer && living && !menuOpen;

    /** The QuickLoad key (F3): !gbIsMultiplayer && gbValidSaveFile && !IsPlayerInStore() && IsGameRunning(). */
    internal static bool QuickLoadAllowed(bool multiplayer, bool validSave, bool inStore, bool menuOpen)
        => !multiplayer && validSave && !inStore && !menuOpen;

    /**
     * Quick save outside the menu: the host saves only a paused session it owns, so an unpaused session is paused
     * for the save and resumed afterwards, even when the save fails. A session already paused (P) stays paused.
     */
    internal static async Task SaveOutsideMenuAsync(bool sessionPaused, Func<SessionMenuOperation, Task> apply)
    {
        var pausedHere = !sessionPaused;
        if (pausedHere) await apply(SessionMenuOperation.Pause);
        try {
            await apply(SessionMenuOperation.SaveGame);
        } finally {
            if (pausedHere) await apply(SessionMenuOperation.Resume);
        }
    }

    /** DecreaseBrightness and IncreaseBrightness use CanPlayerTakeAction in Classic: in a game and alive. */
    internal static bool BrightnessKeysAllowed(bool classic, bool inGame, bool dead) => !classic || inGame && !dead;

    internal static int SpeedStep(uint applied)
    {
        var nearest = GameSpeedLimits.NearestStep(applied);
        for (var i = 0; i < GameSpeedLimits.Steps.Count; i++)
            if (GameSpeedLimits.Steps[i] == nearest) return i;
        return 0;
    }

    /** GamemenuMusicVolume: a click toggles between off and full; the slider sets the volume. */
    private void MusicVolume(bool activate)
    {
        var current = host.Options();
        var audio = current.Audio;
        if (activate) {
            audio = audio.MusicOff ? audio with { MusicVolume = NativeAudioSettings.MaxVolume, MusicMuted = false }
                : audio with { MusicVolume = NativeAudioSettings.MinVolume };
        } else {
            audio = audio.AdjustMusicSlider(NativeGameMenu.SliderGet(options[0], NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume));
        }
        host.SetOptions(current with { Audio = audio });
        GetMusic();
    }

    /** GamemenuSoundVolume: as music, and every change plays MenuMove. */
    private void SoundVolume(bool activate)
    {
        var current = host.Options();
        var audio = current.Audio;
        if (activate) {
            audio = audio.SfxOff ? audio with { SfxVolume = NativeAudioSettings.MaxVolume, SfxMuted = false }
                : audio with { SfxVolume = NativeAudioSettings.MinVolume };
        } else {
            audio = audio.AdjustSoundSlider(NativeGameMenu.SliderGet(options[1], NativeAudioSettings.MinVolume, NativeAudioSettings.MaxVolume));
        }
        host.SetOptions(current with { Audio = audio });
        host.Cue?.Invoke(NativeInterfaceCue.Focus);
        GetSound();
    }

    /** GamemenuBrightness: a click toggles between 0 and 100. */
    private void Brightness(bool activate)
    {
        var current = host.Options();
        var brightness = activate ? current.Brightness == 0 ? NativeBrightness.Maximum : NativeBrightness.Minimum
            : NativeGameMenu.SliderGet(options[2], NativeBrightness.Minimum, NativeBrightness.Maximum);
        host.SetOptions(current with { Brightness = NativeBrightness.Normalize(brightness) });
        GetBrightness();
    }

    /** gamemenu_color_cycling */
    private void ColorCycling(bool activate)
    {
        var current = host.Options();
        host.SetOptions(current with { ColorCycling = !current.ColorCycling });
        GetColorCycling();
    }

    /** GamemenuSpeed: a click toggles between normal and fastest; the slider picks a step. */
    private void Speed(bool activate)
    {
        uint speed;
        if (activate) {
            speed = host.Speed().Applied != GameSpeedLimits.Minimum ? GameSpeedLimits.Minimum : GameSpeedLimits.Steps[^1];
            options[4].SliderStep = SpeedStep(speed);
        } else {
            speed = GameSpeedLimits.Steps[Math.Clamp(options[4].SliderStep, 0, GameSpeedLimits.Steps.Count - 1)];
        }
        host.SetSpeed(speed);
    }
}
