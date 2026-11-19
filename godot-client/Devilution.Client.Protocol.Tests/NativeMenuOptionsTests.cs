using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMenuOptionsTests
{
    [Theory]
    [InlineData(ClientIntro.Off, ClientSplash.None, false, false, ClientIntro.Off)]
    [InlineData(ClientIntro.Off, ClientSplash.Title, false, true, ClientIntro.Off)]
    [InlineData(ClientIntro.Once, ClientSplash.LogoAndTitle, true, true, ClientIntro.Off)]
    [InlineData(ClientIntro.On, ClientSplash.None, true, false, ClientIntro.On)]
    public void StartupReadsPersistedIntroAndWaitsForItBeforeShowingTitle(ClientIntro intro, ClientSplash splash,
        bool expectedDiabloMovie, bool expectedTitle, ClientIntro after)
    {
        var store = new ClientOptionsTests.MemorySettings();
        Assert.True(new ClientOptions { Intro = intro, Splash = splash }.Save(store));
        var settings = ClientOptions.Load(store);
        var frontEnd = new NativeMenuStartup();
        var movie = new TaskCompletionSource();
        var starts = 0;
        frontEnd.Start(() => {
            starts++;
            var program = NativeMoviePrograms.Intro(settings);
            Assert.Equal(expectedDiabloMovie, program.Any(step => step.Id == NativeMovie.Diablo1));
            Assert.Equal(splash == ClientSplash.LogoAndTitle, program.Any(step => step.Id == NativeMovie.Logo));
            foreach (var step in program)
                settings = settings with { Intro = NativeMoviePrograms.AfterMovie(settings.Intro, step.Id) };
            return movie.Task;
        });
        Assert.False(frontEnd.TakeTitle(splash != ClientSplash.None, () => throw new InvalidOperationException("Intro is still active.")));
        movie.SetResult();
        Assert.Equal(expectedTitle, frontEnd.TakeTitle(splash != ClientSplash.None, () => true));
        Assert.False(frontEnd.TakeTitle(showTitle: true, () => true));
        frontEnd.Start(() => throw new InvalidOperationException("Returning to the menu replayed startup."));
        Assert.Equal(1, starts);
        Assert.Equal(after, settings.Intro);
    }

    [Fact]
    public void DefaultSplashSkipsATitleWithNoDrawableArtwork()
    {
        var startup = new NativeMenuStartup();
        startup.Start(() => Task.CompletedTask);
        var checkedArtwork = false;
        Assert.False(startup.TakeTitle(new ClientOptions().Splash != ClientSplash.None, () => {
            checkedArtwork = true;
            return false;
        }));
        Assert.True(checkedArtwork);
        Assert.False(startup.TakeTitle(true, () => throw new InvalidOperationException("Startup was already handled.")));
    }

    [Fact]
    public void TitleLogoUsesNativeSixtyMillisecondFramesAndSevenSecondTimeout()
    {
        Assert.Equal(7, NativeMenuScreenRules.TitleSeconds);
        Assert.Equal(0, NativeMenuScreenRules.TitleLogoFrame(59));
        Assert.Equal(1, NativeMenuScreenRules.TitleLogoFrame(60));
        Assert.Equal(14, NativeMenuScreenRules.TitleLogoFrame(899));
        Assert.Equal(0, NativeMenuScreenRules.TitleLogoFrame(900));
    }

    [Fact]
    public void AttractUsesTheSkippableDiabloMovieOnlyAfterThirtyActiveIdleSeconds()
    {
        var idle = new NativeMenuIdle();
        Assert.False(idle.Advance(29, available: true));
        idle.Reset();
        Assert.False(idle.Advance(29, available: true));
        // An option, credits, movie or inactive window interrupts the idle interval.
        Assert.False(idle.Advance(60, available: false));
        Assert.False(idle.Advance(29, available: true));
        Assert.True(idle.Advance(1, available: true));
        Assert.False(idle.Advance(1, available: true));
        Assert.Equal(NativeMovie.Diablo1, NativeMoviePrograms.Attract.Id);
        Assert.True(NativeMoviePrograms.Attract.CanSkip(NativeMovieInput.MouseUp));
    }

    [Fact]
    public void NativeHelpCreditsAndSupportCarryAllTheirNativeSectionsAndNavigationRules()
    {
        var help = NativeMenuText.Lines(NativeMenuScreen.Help);
        Assert.Contains(help, line => line.StartsWith("$Keyboard", StringComparison.Ordinal));
        Assert.Contains(help, line => line.Contains("will continue to move in that direction", StringComparison.Ordinal));
        Assert.Contains(help, line => line.StartsWith("$Gold", StringComparison.Ordinal));
        Assert.True(help.Count > 45);
        var credits = NativeMenuText.Lines(NativeMenuScreen.Credits);
        Assert.True(credits.Count > 90);
        Assert.Contains(credits, line => line.StartsWith('\t'));
        Assert.Contains(NativeMenuText.Lines(NativeMenuScreen.Support), line => line.StartsWith("Disclaimer"));
        Assert.Equal("ui_art/credits", NativeMenuScreenRules.Background(NativeMenuScreen.Credits, hasSupportWide: false));
        Assert.Equal("ui_art/credits", NativeMenuScreenRules.Background(NativeMenuScreen.Support, hasSupportWide: false));
        Assert.Equal("ui_art/support", NativeMenuScreenRules.Background(NativeMenuScreen.Support, hasSupportWide: true));
        Assert.Equal("ui_art/title", NativeMenuScreenRules.Background(NativeMenuScreen.Title, hasSupportWide: false));
        Assert.True(NativeMenuScreenRules.Dismisses(NativeMenuScreen.Credits, NativeMenuScreenInput.Key));
        Assert.True(NativeMenuScreenRules.Dismisses(NativeMenuScreen.Support, NativeMenuScreenInput.MouseUp));
        Assert.False(NativeMenuScreenRules.Dismisses(NativeMenuScreen.Credits, NativeMenuScreenInput.ControllerNavigation));
        Assert.True(NativeMenuScreenRules.Dismisses(NativeMenuScreen.Help, NativeMenuScreenInput.ControllerBack));
        Assert.False(NativeMenuScreenRules.Dismisses(NativeMenuScreen.Help, NativeMenuScreenInput.ControllerNavigation));
    }

    [Theory]
    [InlineData(null, "en")]
    [InlineData("fr-CA", "fr")]
    [InlineData("PT-br", "pt_BR")]
    [InlineData("zh-tw", "zh_TW")]
    [InlineData("made_up", "en")]
    public void LanguageUsesEnglishByDefaultAndFallsBackOnlyToAnAvailableNativeLocale(string? request, string expected)
        => Assert.Equal(expected, NativeClientLanguage.Resolve(request));

    [Theory]
    [InlineData("es", "Espa\u00f1ol")]
    [InlineData("fr", "Fran\u00e7ais")]
    [InlineData("pt_BR", "Portugu\u00eas do Brasil")]
    [InlineData("ro", "Rom\u00e2n\u0103")]
    [InlineData("tr", "T\u00fcrk\u00e7e")]
    [InlineData("cs", "\u010ce\u0161tina")]
    [InlineData("el", "\u0395\u03bb\u03bb\u03b7\u03bd\u03b9\u03ba\u03ac")]
    [InlineData("be", "\u0431\u0435\u043b\u0430\u0440\u0443\u0441\u043a\u0430\u044f")]
    [InlineData("bg", "\u0411\u044a\u043b\u0433\u0430\u0440\u0441\u043a\u0438")]
    [InlineData("ru", "\u0420\u0443\u0441\u0441\u043a\u0438\u0439")]
    [InlineData("uk", "\u0423\u043a\u0440\u0430\u0457\u043d\u0441\u044c\u043a\u0430")]
    [InlineData("ja", "\u65e5\u672c\u8a9e")]
    [InlineData("ko", "\ud55c\uad6d\uc5b4")]
    [InlineData("zh_CN", "\u6c49\u8bed")]
    [InlineData("zh_TW", "\u6f22\u8a9e")]
    public void NativeLanguageChoiceDisplaysItsEndonym(string code, string label)
        => Assert.Equal(label, Assert.Single(NativeClientLanguage.Choices, choice => choice.Code == code).Name);

    [Fact]
    public void MissingCatalogIsDisabledAndPublicGettextProvidesTranslatedMenuLabels()
    {
        Assert.Equal("en", NativeClientLanguage.Resolve("de", code => code != "de"));
        var messages = NativeClientLanguage.Load("de");
        Assert.True(messages.Count > 100);
        Assert.NotEqual("Single Player", messages["Single Player"]);
        var synthetic = NativeClientLanguage.ReadMessages(new StringReader("""
            #, fuzzy
            msgid "stale"
            msgstr "old"

            msgctxt "button"
            msgid "label"
            msgstr "context only"

            msgid ""
            "a "
            "phrase"
            msgstr "translated"
            """));
        Assert.Single(synthetic);
        Assert.Equal("translated", synthetic["a phrase"]);
    }

    [Theory]
    [InlineData(GameMode.SinglePlayer, true, true, true)]
    [InlineData(GameMode.SinglePlayer, true, false, false)]
    [InlineData(GameMode.SinglePlayer, false, true, false)]
    [InlineData(GameMode.Multiplayer, true, true, false)]
    public void OnlyANegotiatedSinglePlayerHostCanPauseOnFocusLoss(GameMode mode, bool connected, bool capability, bool allowed)
    {
        var config = new NativeOptionAvailability(mode, connected, capability);
        Assert.Equal(allowed, config.CanPauseOnFocusLoss);
        Assert.Equal(allowed, config.PauseUnavailableReason is null);
        Assert.Contains("Auto Equip Weapons", config.HostSettings());
        Assert.DoesNotContain("Theo Quest", config.HostSettings());
        Assert.Contains("Theo Quest", (config with { Hellfire = true }).HostSettings());
    }

    [Fact]
    public void FocusResumeOnlyReleasesItsOwnPause()
    {
        Assert.Equal(NativeFocusPauseAction.Pause, NativeFocusPause.Decide(true, false, false, true, false, false));
        Assert.Equal(NativeFocusPauseAction.Resume, NativeFocusPause.Decide(true, true, false, true, true, true));
        Assert.Equal(NativeFocusPauseAction.Resume, NativeFocusPause.Decide(false, false, false, true, true, true));
        Assert.Equal(NativeFocusPauseAction.None, NativeFocusPause.Decide(true, true, false, true, true, false));
        Assert.Equal(NativeFocusPauseAction.None, NativeFocusPause.Decide(true, false, true, true, false, false));
        Assert.Equal(NativeFocusPauseAction.None, NativeFocusPause.Decide(true, false, false, false, false, false));
    }

    [Fact]
    public void RefusedFocusResumeRetriesAgainstTheAcknowledgedPause()
    {
        var focus = new NativeFocusPause();
        NativeFocusPauseAction Frame(double delta, bool focused, bool paused, bool busy = false)
            => focus.Observe(delta, enabled: true, focused, busy, supported: true, paused, menuOwnsPause: false);

        Assert.Equal(NativeFocusPauseAction.Pause, Frame(0, focused: false, paused: false));
        focus.Complete(connected: true, accepted: true, paused: true, awaitingAcknowledgement: false);
        Assert.Equal(NativeFocusPauseAction.Resume, Frame(0, focused: true, paused: true));
        Assert.Equal(NativeFocusPauseAction.None, Frame(1, focused: true, paused: true)); // Request in flight.
        focus.Complete(connected: true, accepted: false, paused: true, awaitingAcknowledgement: false);
        Assert.True(focus.OwnsPause);
        Assert.Equal(NativeFocusPauseAction.None, Frame(0.10, focused: true, paused: true));
        Assert.Equal(NativeFocusPauseAction.Resume, Frame(0.20, focused: true, paused: true));
        focus.Complete(connected: true, accepted: true, paused: false, awaitingAcknowledgement: false);
        Assert.False(focus.OwnsPause);
        Assert.Equal(NativeFocusPauseAction.None, Frame(1, focused: true, paused: false));
    }

    [Fact]
    public void RepeatedFocusRefusalsBackOffAndStopWithoutStealingAMenuPause()
    {
        var focus = new NativeFocusPause();
        Assert.Equal(NativeFocusPauseAction.Pause, focus.Observe(0, true, false, false, true, false, false));
        focus.Complete(connected: true, accepted: true, paused: true, awaitingAcknowledgement: false);
        for (var attempt = 0; attempt < 3; attempt++) {
            Assert.Equal(NativeFocusPauseAction.Resume, focus.Observe(0.25, true, true, false, true, true, false));
            focus.Complete(connected: true, accepted: false, paused: true, awaitingAcknowledgement: false);
        }
        Assert.Equal(NativeFocusPauseAction.None, focus.Observe(10, true, true, false, true, true, false));
        Assert.Equal(NativeFocusPauseAction.None, focus.Observe(0, true, true, false, true, true, true));
        Assert.False(focus.OwnsPause);
        Assert.Equal(NativeFocusPauseAction.None, focus.Observe(10, true, true, false, true, true, false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LateOrReconnectedAcknowledgementCanConfirmFocusStillOwnsPause(bool disconnect)
    {
        var focus = new NativeFocusPause();
        Assert.Equal(NativeFocusPauseAction.Pause, focus.Observe(0, true, false, false, true, false, false));
        focus.Complete(connected: !disconnect, accepted: false, paused: false, awaitingAcknowledgement: !disconnect);
        if (disconnect) focus.Reconnected(paused: true);
        else Assert.Equal(NativeFocusPauseAction.None, focus.Observe(0.5, true, true, true, true, false, false));
        Assert.Equal(NativeFocusPauseAction.Resume, focus.Observe(0.5, true, true, false, true, true, false));
    }

    [Fact]
    public void WorldZoomPreservesTheViewportCenterAndUsesTheNativeDoublePixelScale()
    {
        Assert.Equal(new(1, 0, 0), NativeWorldZoom.Resolve(false, 641, 481));
        var zoom = NativeWorldZoom.Resolve(true, 641, 481);
        Assert.Equal(2, zoom.Scale);
        Assert.Equal(320.5f, 320.5f * zoom.Scale + zoom.OffsetX);
        Assert.Equal(240.5f, 240.5f * zoom.Scale + zoom.OffsetY);
    }

    [Fact]
    public void DisablingPaletteCyclingStopsTheNativePhaseWithoutCatchingUpWhenEnabled()
    {
        var cycle = new NativeWorldPaletteCycle();
        Assert.Equal(0, cycle.Advance(9, NativeSceneLocation.Caves, 100));
        Assert.Equal(2, cycle.Advance(9, NativeSceneLocation.Caves, 102));
        Assert.Equal(2, cycle.Advance(9, NativeSceneLocation.Caves, 112, enabled: false));
        Assert.Equal(2, cycle.Advance(9, NativeSceneLocation.Caves, 119, enabled: false));
        Assert.Equal(3, cycle.Advance(9, NativeSceneLocation.Caves, 120));
        Assert.Equal(0, cycle.Advance(10, NativeSceneLocation.Caves, 120, enabled: false));
    }
}
