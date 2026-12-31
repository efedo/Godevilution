using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The original gamemenu.cpp: the menus, their enable rules, the Options sliders and save-on-close. */
public sealed class NativeGameMenusTests
{
    private sealed class Session
    {
        public bool Multiplayer, ValidSave = true, Living = true, Dead, Sound = true, SpeedEditable = true;
        public uint Speed = GameSpeedLimits.Minimum;
        public ClientOptions Options = new();
        public readonly List<string> Events = [];
        public int Saves;

        public NativeGameMenus Build(NativeGameMenu menu)
        {
            menu.OptionsSaved = () => Saves++;
            return new(menu, new NativeGameMenuHost {
                Multiplayer = () => Multiplayer, ValidSave = () => ValidSave, Living = () => Living, Dead = () => Dead,
                SoundAvailable = () => Sound,
                Options = () => Options, SetOptions = value => Options = value.Normalize(),
                Speed = () => (SpeedEditable, Speed), SetSpeed = value => { Speed = value; Events.Add($"speed {value}"); },
                Save = () => Events.Add("save"), Load = () => Events.Add("load"),
                NewGame = () => Events.Add("new"), RestartInTown = () => Events.Add("retown"), Quit = () => Events.Add("quit"),
                Cue = cue => Events.Add(cue.ToString()),
            });
        }
    }

    private static NativeGameMenu Menu() => new(text => text.Length * 10);

    [Fact]
    public void AHeldPadDirectionMovesAndSlidesAtTheRepeatersPace()
    {
        var session = new Session();
        var menu = Menu();
        var menus = session.Build(menu);
        menu.Move(0, 1); // closed: nothing
        menus.On();
        var repeater = new NativeAxisRepeater();
        void Frame(int x, int y, long now)
        {
            var (dx, dy) = repeater.Get(x, y, now);
            menu.Move(dx, dy);
        }
        for (var now = 0; now <= 400; now += 50) Frame(0, 1, now);
        Assert.Equal(3, menu.Current); // at 0, 200 and 400 ms
        Frame(0, 0, 410);
        Frame(0, -1, 420);
        Assert.Equal(2, menu.Current);

        menus.ShowOptions();
        Assert.Equal(0, menu.Current);
        var volume = session.Options.Audio.MusicVolume;
        Frame(-1, 0, 430);
        Assert.True(session.Options.Audio.MusicVolume < volume);
    }

    [Fact]
    public void PadButtonsSendTheGameMenuKeys()
    {
        Assert.Equal(NativeGameMenuKey.Return, NativeGameMenu.PadKey(NativeMenuPadButton.A));
        Assert.Equal(NativeGameMenuKey.Return, NativeGameMenu.PadKey(NativeMenuPadButton.Y));
        foreach (var button in new[] { NativeMenuPadButton.B, NativeMenuPadButton.Back, NativeMenuPadButton.Start })
            Assert.Equal(NativeGameMenuKey.Escape, NativeGameMenu.PadKey(button));
        Assert.Equal(NativeGameMenuKey.Other, NativeGameMenu.PadKey(null));
        Assert.Equal(NativeMenuAction.None, NativeMenuInput.Action(NativeMenuPadButton.Y));
    }

    [Fact]
    public void SinglePlayerMenuIsNativeAndRefreshesItsRulesOnEveryDraw()
    {
        var session = new Session { ValidSave = false };
        var menu = Menu();
        var menus = session.Build(menu);
        menus.On();

        Assert.Equal(["Save Game", "Options", "New Game", "Load Game", "Quit Diablo"], menu.Items.Select(item => item.Text));
        Assert.False(menu.Items[3].Enabled); // gbValidSaveFile
        Assert.True(menu.Items[0].Enabled);
        Assert.Equal(0, menu.Current); // from the last item down to the first enabled one
        menu.PressKey(NativeGameMenuKey.Return);
        Assert.Equal(["save"], session.Events);

        session.ValidSave = true;
        session.Living = false;
        menu.Refresh(); // gmenu_draw calls the update function
        Assert.True(menu.Items[3].Enabled);
        Assert.False(menu.Items[0].Enabled);
        Assert.All(menu.Items.Where(item => item.Text != "Save Game"), item => Assert.True(item.Enabled));

        session.Living = true;
        menu.Refresh();
        Assert.True(menu.Items[0].Enabled); // only death greys Save Game; with a held item its handler ignores the click

        menu.PressKey(NativeGameMenuKey.Down);
        menu.PressKey(NativeGameMenuKey.Down);
        menu.PressKey(NativeGameMenuKey.Return);
        Assert.Equal(["save", "new"], session.Events);
    }

    [Theory]
    [InlineData(false, "Pause,SaveGame,Resume", false)]
    [InlineData(true, "SaveGame", false)]
    [InlineData(false, "Pause,SaveGame,Resume", true)]
    [InlineData(true, "SaveGame", true)]
    public async Task QuickSavePausesTheHostOnlyWhenItWasRunning(bool paused, string expected, bool saveFails)
    {
        var calls = new List<SessionMenuOperation>();
        var save = NativeGameMenus.SaveOutsideMenuAsync(paused, operation => {
            calls.Add(operation);
            return saveFails && operation == SessionMenuOperation.SaveGame
                ? Task.FromException(new InvalidOperationException("refused")) : Task.CompletedTask;
        });
        if (saveFails) await Assert.ThrowsAsync<InvalidOperationException>(() => save);
        else await save;
        Assert.Equal(expected, string.Join(',', calls));
    }

    [Fact]
    public void QuickSaveStopsWhenThePauseIsRefused()
    {
        var calls = new List<SessionMenuOperation>();
        var save = NativeGameMenus.SaveOutsideMenuAsync(false, operation => {
            calls.Add(operation);
            return Task.FromException(new InvalidOperationException("no pause"));
        });
        Assert.True(save.IsFaulted);
        Assert.Equal([SessionMenuOperation.Pause], calls);
    }

    [Fact]
    public void BrightnessKeysNeedALivingHeroInClassic()
    {
        Assert.True(NativeGameMenus.BrightnessKeysAllowed(classic: true, inGame: true, dead: false));
        Assert.False(NativeGameMenus.BrightnessKeysAllowed(classic: true, inGame: false, dead: false));
        Assert.False(NativeGameMenus.BrightnessKeysAllowed(classic: true, inGame: true, dead: true));
        Assert.True(NativeGameMenus.BrightnessKeysAllowed(classic: false, inGame: false, dead: true));
    }

    [Fact]
    public void QuickSaveAndLoadKeysFollowTheKeymapperConditions()
    {
        Assert.True(NativeGameMenus.QuickSaveAllowed(multiplayer: false, living: true, menuOpen: false));
        Assert.False(NativeGameMenus.QuickSaveAllowed(multiplayer: true, living: true, menuOpen: false));
        Assert.False(NativeGameMenus.QuickSaveAllowed(multiplayer: false, living: false, menuOpen: false));
        Assert.False(NativeGameMenus.QuickSaveAllowed(multiplayer: false, living: true, menuOpen: true));
        Assert.True(NativeGameMenus.QuickLoadAllowed(multiplayer: false, validSave: true, inStore: false, menuOpen: false));
        Assert.False(NativeGameMenus.QuickLoadAllowed(multiplayer: true, validSave: true, inStore: false, menuOpen: false));
        Assert.False(NativeGameMenus.QuickLoadAllowed(multiplayer: false, validSave: false, inStore: false, menuOpen: false));
        Assert.False(NativeGameMenus.QuickLoadAllowed(multiplayer: false, validSave: true, inStore: true, menuOpen: false));
        Assert.False(NativeGameMenus.QuickLoadAllowed(multiplayer: false, validSave: true, inStore: false, menuOpen: true));
    }

    [Fact]
    public void MultiplayerRestartInTownIsEnabledOnlyWhileDead()
    {
        var session = new Session { Multiplayer = true };
        var menu = Menu();
        session.Build(menu).On();

        Assert.Equal(["Options", "New Game", "Restart In Town", "Quit Diablo"], menu.Items.Select(item => item.Text));
        Assert.False(menu.Items[2].Enabled);
        Assert.True(menu.Items[0].Enabled && menu.Items[1].Enabled && menu.Items[3].Enabled);

        session.Dead = true;
        menu.Refresh();
        Assert.True(menu.Items[2].Enabled);
        menu.Items[2].Activate(true);
        menu.Items[3].Activate(true);
        Assert.Equal(["retown", "quit"], session.Events);
    }

    [Fact]
    public void ClosingTheMenuSavesTheOptionsAndToggleReopensIt()
    {
        var session = new Session();
        var menu = Menu();
        var menus = session.Build(menu);
        menus.On();
        menus.ShowOptions();
        Assert.Equal(0, session.Saves); // switching pages is not a close

        menu.PressKey(NativeGameMenuKey.Escape);
        Assert.False(menu.IsActive);
        Assert.Equal(1, session.Saves);
        menus.Toggle();
        Assert.True(menu.IsActive);
        menus.Toggle();
        Assert.False(menu.IsActive);
        Assert.Equal(2, session.Saves);
    }

    [Theory]
    [InlineData(0, false, 64)]
    [InlineData(-800, false, 32)]
    [InlineData(-1600, false, 0)]
    [InlineData(-400, true, 0)] // a muted channel shows VOLUME_MIN
    public void VolumeSlidersUseSixtyFourSteps(int volume, bool muted, int step)
    {
        var session = new Session { Options = new ClientOptions { Audio = new(volume, volume, muted, muted) } };
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();

        Assert.Equal(["Music", "Sound", "Gamma", "Color Cycling On", "Speed", "Previous Menu"], menu.Items.Select(item => item.Text));
        Assert.Equal(64, menu.Items[0].SliderSteps);
        Assert.Equal(step, menu.Items[0].SliderStep);
        Assert.Equal(step, menu.Items[1].SliderStep);
        Assert.Equal(0, menu.Current); // from Previous Menu, Down wraps to the first slider
    }

    [Fact]
    public void SliderChangesWriteTheOptionsAndRefreshTheItem()
    {
        var session = new Session();
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();
        var music = menu.Items[0];

        music.SliderStep = 16;
        music.Activate(false);
        Assert.Equal(-1200, session.Options.Audio.MusicVolume);
        Assert.Equal(16, music.SliderStep);

        music.Activate(true); // GamemenuMusicVolume(true): on to off
        Assert.True(session.Options.Audio.MusicOff);
        Assert.Equal(0, music.SliderStep);
        music.Activate(true); // off to full
        Assert.Equal(0, session.Options.Audio.MusicVolume);
        Assert.False(session.Options.Audio.MusicMuted);
        Assert.Equal(64, music.SliderStep);

        menu.Items[1].SliderStep = 0;
        menu.Items[1].Activate(false);
        Assert.True(session.Options.Audio.SfxOff);
        Assert.Contains("Focus", session.Events); // GamemenuSoundVolume plays MenuMove
    }

    [Fact]
    public void GammaUsesTwentyOneStepsAndClickTogglesTheEnds()
    {
        var session = new Session { Options = new ClientOptions { Brightness = 50 } };
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();
        var gamma = menu.Items[2];

        Assert.Equal(21, gamma.SliderSteps);
        Assert.Equal(10, gamma.SliderStep);
        gamma.SliderStep = 21;
        gamma.Activate(false);
        Assert.Equal(100, session.Options.Brightness);
        gamma.Activate(true);
        Assert.Equal(0, session.Options.Brightness);
        gamma.Activate(true);
        Assert.Equal(100, session.Options.Brightness);
        Assert.Equal(21, gamma.SliderStep);
    }

    [Fact]
    public void ColorCyclingTogglesTheClientOption()
    {
        var session = new Session();
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();
        var cycling = menu.Items[3];

        Assert.True(cycling.Enabled && !cycling.IsSlider);
        cycling.Activate(true);
        Assert.False(session.Options.ColorCycling);
        Assert.Equal("Color Cycling Off", cycling.Text);
        cycling.Activate(true);
        Assert.True(session.Options.ColorCycling);
        Assert.Equal("Color Cycling On", cycling.Text);

        session.Options = session.Options with { ColorCycling = false };
        menus.ShowOptions();
        Assert.Equal("Color Cycling Off", cycling.Text);
    }

    [Fact]
    public void SpeedIsASliderOverTheSpeedStepsOnlyWhenEditable()
    {
        var session = new Session { Speed = 5 };
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();
        var speed = menu.Items[4];

        Assert.True(speed.IsSlider && speed.Enabled);
        Assert.Equal(GameSpeedLimits.Steps.Count - 1, speed.SliderSteps);
        Assert.Equal(3, speed.SliderStep);
        speed.SliderStep = 1;
        speed.Activate(false);
        Assert.Equal(2u, session.Speed);
        speed.Activate(true); // not normal: back to normal
        Assert.Equal(GameSpeedLimits.Minimum, session.Speed);
        speed.Activate(true);
        Assert.Equal(GameSpeedLimits.Maximum, session.Speed);

        session.SpeedEditable = false;
        session.Speed = 1;
        menus.ShowOptions();
        Assert.False(speed.Enabled || speed.IsSlider);
        Assert.Equal("Speed: Normal", speed.Text);
        session.Speed = 3;
        menus.GetSpeed();
        Assert.Equal("Speed: 3x", speed.Text);
    }

    [Fact]
    public void WithoutSoundTheVolumeItemsAreDisabledText()
    {
        var session = new Session { Sound = false };
        var menu = Menu();
        var menus = session.Build(menu);
        menus.ShowOptions();

        Assert.Equal(("Music Disabled", false, false), (menu.Items[0].Text, menu.Items[0].Enabled, menu.Items[0].IsSlider));
        Assert.Equal("Sound Disabled", menu.Items[1].Text);
        menu.Items[5].Activate(true); // Previous Menu
        Assert.Equal("Save Game", menu.Items[0].Text);
    }

    [Theory]
    [InlineData(false, false, true, false, (int)NativeGameMenuClose.None)]
    [InlineData(true, true, true, false, (int)NativeGameMenuClose.None)]
    [InlineData(true, false, false, false, (int)NativeGameMenuClose.Forget)]
    // Esc while the opening pause is still in flight: wait, and keep the menu closed meanwhile.
    [InlineData(true, false, true, true, (int)NativeGameMenuClose.Wait)]
    [InlineData(true, false, true, false, (int)NativeGameMenuClose.Close)]
    public void AMenuClosedByEscEndsTheSessionMenuOnceNoOperationRuns(bool shown, bool active, bool inGameMenu, bool busy, int expected)
        => Assert.Equal((NativeGameMenuClose)expected, NativeGameMenus.CloseStep(shown, active, inGameMenu, busy));

    [Fact]
    public void PreviousMenuOverThePanelTopTakesTheClickAndEscCloses()
    {
        var session = new Session();
        var menu = new NativeGameMenu(text => text.Length * 10, 640, 352);
        var menus = session.Build(menu);
        menus.ShowOptions();
        // The sixth row spans 342-387, over the panel top at 352; a click there goes back to the main menu.
        Assert.True(menu.LeftMouse(true, 320, 117 + 5 * 45 + 20));
        Assert.Equal("Save Game", menu.Items[0].Text);
        // Below the rows the panel takes the click, as native; the five-row main menu ends above the panel.
        Assert.False(menu.LeftMouse(true, 320, 360));
        menus.ShowOptions();
        Assert.False(menu.LeftMouse(true, 320, 117 + 6 * 45));
        // Esc (gmenu_presskeys) closes the menu from any page.
        Assert.True(menu.PressKey(NativeGameMenuKey.Escape));
        Assert.False(menu.IsActive);
    }
}
