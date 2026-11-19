using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMusicLifecycleTests
{
    [Theory]
    [InlineData(null, NativeMusicTrack.Intro)]
    [InlineData(0, NativeMusicTrack.Town)]
    [InlineData(1, NativeMusicTrack.Cathedral)]
    [InlineData(4, NativeMusicTrack.Cathedral)]
    [InlineData(5, NativeMusicTrack.Catacombs)]
    [InlineData(8, NativeMusicTrack.Catacombs)]
    [InlineData(9, NativeMusicTrack.Caves)]
    [InlineData(12, NativeMusicTrack.Caves)]
    [InlineData(13, NativeMusicTrack.Hell)]
    [InlineData(16, NativeMusicTrack.Hell)]
    [InlineData(17, null)]
    public void SelectsMusicByAdmittedFloorAndDoesNotAssumeExpansionContent(int? level, NativeMusicTrack? track)
        => Assert.Equal(track, Scene(level).Track);

    [Fact]
    public void SameFamilyAndFocusChangesKeepTheActiveStream()
    {
        var first = Scene(5);
        var transition = new NativeMusicTransition();
        transition.Request(first.Track);
        transition.Advance(NativeMusicTransition.FadeSeconds);
        Assert.Equal(NativeMusicTrack.Catacombs, transition.Current);
        Assert.Equal(1, transition.Gain);

        var second = first with { Level = 8, Focused = false };
        Assert.True(second.FocusMuted);
        Assert.True(second.QuietWorld);
        transition.Request(second.Track);
        transition.Advance(0);
        Assert.Equal(NativeMusicTrack.Catacombs, transition.Current);
        Assert.Equal(1, transition.Gain);
        Assert.False((second with { Focused = true }).QuietWorld);
    }

    [Fact]
    public void TransitionsFadeOnceAndMovieYieldsTheMusicChannel()
    {
        var town = Scene(0);
        var changing = town with { Transition = true };
        var music = new NativeMusicTransition();
        music.Request(town.Track);
        music.Advance(NativeMusicTransition.FadeSeconds);
        music.Request(changing.Track);
        music.Advance(NativeMusicTransition.FadeSeconds / 2);
        Assert.Equal(NativeMusicTrack.Town, music.Current);
        Assert.Equal(0.5f, music.Gain);
        music.Request(Scene(null).Track);
        music.Advance(NativeMusicTransition.FadeSeconds / 2);
        Assert.Null(music.Current);
        music.Advance(NativeMusicTransition.FadeSeconds / 2);
        Assert.Equal(NativeMusicTrack.Intro, music.Current);
        Assert.Equal(0.5f, music.Gain);
        var movie = town with { Movie = true, Focused = false, Mode = GameMode.Multiplayer };
        Assert.Null(movie.Track);
        Assert.True(movie.FocusMuted);
        Assert.True(movie.QuietWorld);
    }

    [Fact]
    public void SavedMusicOffRetainsDestinationAndFadeCancellationRetainsCurrentTrack()
    {
        var music = new NativeMusicTransition();
        music.StartImmediately(NativeMusicTrack.Town);
        music.Request(NativeMusicTrack.Hell);
        music.Silence();
        Assert.Equal(NativeMusicTrack.Hell, music.Target);
        Assert.Null(music.Current);
        music.Advance(NativeMusicTransition.FadeSeconds);
        Assert.Equal(NativeMusicTrack.Hell, music.Current);

        music.Request(null);
        music.Advance(NativeMusicTransition.FadeSeconds / 2);
        music.Request(NativeMusicTrack.Hell);
        music.Advance(NativeMusicTransition.FadeSeconds / 4);
        Assert.Equal(NativeMusicTrack.Hell, music.Current);
        Assert.Equal(0.75f, music.Gain);
    }

    [Fact]
    public void OnlySinglePlayerPauseQuietsWorldAndMultiplayerFocusKeepsMusic()
    {
        var paused = Scene(12) with { Paused = true };
        Assert.True(paused.QuietWorld);
        Assert.False(paused.FocusMuted);
        Assert.Equal(NativeMusicTrack.Caves, paused.Track);
        Assert.False((paused with { Mode = GameMode.Multiplayer, Focused = false }).QuietWorld);
        Assert.False((paused with { Paused = false, Focused = false, MuteOnFocusLoss = false }).FocusMuted);
        Assert.True((Scene(null) with { Focused = false, Mode = GameMode.Unspecified }).FocusMuted);
    }

    private static NativeMusicScene Scene(int? level)
        => new(level, GameMode.SinglePlayer, Transition: false, Paused: false, Movie: false, Focused: true, MuteOnFocusLoss: true);
}
