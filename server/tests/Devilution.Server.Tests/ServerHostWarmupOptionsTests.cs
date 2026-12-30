using Devilution.Server.Host;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class ServerHostWarmupOptionsTests
{
    [Fact]
    public void ProductionDefaultsKeepWarmupAndTwentyHertz()
    {
        Assert.True(ServerHostOptions.TryParse([], out var options, out var error), error);
        Assert.False(options.SkipFloorEntryWarmup);
        Assert.Equal(20U, options.TickRateHz);
        Assert.False(ServerHostOptions.Defaults.SkipFloorEntryWarmup);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void WarmupOptOutIsExplicitAndDoesNotMutateDefaults(string value, bool expected)
    {
        Assert.True(ServerHostOptions.TryParse(["--skip-floor-entry-warmup", value], out var options, out var error), error);
        Assert.Equal(expected, options.SkipFloorEntryWarmup);
        Assert.False(ServerHostOptions.Defaults.SkipFloorEntryWarmup);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("maybe")]
    [InlineData("")]
    public void InvalidWarmupSettingsAreRefused(string value)
    {
        Assert.False(ServerHostOptions.TryParse(["--skip-floor-entry-warmup", value], out _, out var error));
        Assert.Contains("warm-up setting", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("single-player", "cohort", "clock-gated", true)]
    [InlineData("multiplayer", "cohort", "clock-gated", false)]
    [InlineData("single-player", "legacy", "clock-gated", false)]
    [InlineData("single-player", "cohort", "immediate", false)]
    public void AHeldClockNeedsASinglePlayerClockGatedCohort(string mode, string persistence, string scheduling, bool valid)
    {
        Assert.False(ServerHostOptions.Defaults.HoldClockUntilJoin);
        Assert.Equal(valid, ServerHostOptions.TryParse(["--hold-clock-until-join", "true", "--game-mode", mode,
            "--persistence-mode", persistence, "--command-scheduling", scheduling], out var options, out var error));
        Assert.True(options.HoldClockUntilJoin);
        Assert.Equal(!valid, error.Contains("--hold-clock-until-join requires", StringComparison.Ordinal));
        Assert.False(ServerHostOptions.TryParse(["--hold-clock-until-join", "maybe"], out _, out error));
        Assert.Contains("held-clock setting", error, StringComparison.Ordinal);
    }
}
