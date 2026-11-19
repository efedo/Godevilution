using System.Text.Json;
using System.Text.RegularExpressions;

namespace Devilution.Client.Protocol;

public enum NativeMenuScreen { Title, Credits, Support, Help }
public enum NativeMenuScreenInput { Other, Key, MouseUp, ControllerBack, ControllerSelect, ControllerNavigation }

/** Timing and dismissal from title.cpp, mainmenu.cpp, credits.cpp and help.cpp. */
public static class NativeMenuScreenRules
{
    public const double TitleSeconds = 7;
    public const double AttractSeconds = 30;
    public const float CreditsPixelsPerSecond = 25;

    // UiImageAnimatedClx calls GetAnimationFrame with the native 60 ms interval.
    public static int TitleLogoFrame(ulong milliseconds) => (int)(milliseconds / 60 % 15);
    public static bool Dismisses(NativeMenuScreen screen, NativeMenuScreenInput input) => screen switch {
        NativeMenuScreen.Title => input != NativeMenuScreenInput.Other,
        NativeMenuScreen.Help => input == NativeMenuScreenInput.ControllerBack,
        _ => input is NativeMenuScreenInput.Key or NativeMenuScreenInput.MouseUp
            or NativeMenuScreenInput.ControllerBack or NativeMenuScreenInput.ControllerSelect,
    };

    public static string? Background(NativeMenuScreen screen, bool hasSupportWide) => screen switch {
        NativeMenuScreen.Title => "ui_art/title",
        NativeMenuScreen.Support when hasSupportWide => "ui_art/support",
        NativeMenuScreen.Credits or NativeMenuScreen.Support => "ui_art/credits",
        _ => null,
    };
}

public sealed class NativeMenuStartup
{
    private Task? intro;
    private bool finished;

    public void Start(Func<Task> playIntro)
    {
        if (intro is null) intro = playIntro();
    }

    public bool TakeTitle(bool showTitle, Func<bool> canDrawTitle)
    {
        if (finished || intro?.IsCompletedSuccessfully != true) return false;
        finished = true;
        return showTitle && canDrawTitle();
    }
}

public sealed class NativeMenuIdle
{
    private double elapsed;

    public void Reset() => elapsed = 0;

    public bool Advance(double seconds, bool available)
    {
        if (!available) {
            Reset();
            return false;
        }
        elapsed += seconds;
        if (elapsed < NativeMenuScreenRules.AttractSeconds) return false;
        Reset();
        return true;
    }
}

public static partial class NativeMenuText
{
    private static readonly Lazy<IReadOnlyList<string>> Credits = new(() => Read(NativeMenuScreen.Credits, "CreditLines"));
    private static readonly Lazy<IReadOnlyList<string>> Support = new(() => Read(NativeMenuScreen.Support, "SupportLines"));
    private static readonly Lazy<IReadOnlyList<string>> Help = new(() => Read(NativeMenuScreen.Help, "HelpText"));

    public static IReadOnlyList<string> Lines(NativeMenuScreen screen) => screen switch {
        NativeMenuScreen.Credits => Credits.Value,
        NativeMenuScreen.Support => Support.Value,
        NativeMenuScreen.Help => Help.Value,
        _ => Array.Empty<string>(),
    };

    // Reuse the native source arrays. Adjacent C++ literals belong to a single line.
    private static IReadOnlyList<string> Read(NativeMenuScreen screen, string array)
    {
        using var stream = typeof(NativeMenuText).Assembly.GetManifestResourceStream("NativeMenu." + screen)!;
        using var reader = new StreamReader(stream);
        var source = reader.ReadToEnd();
        var start = source.IndexOf(array + "[] = {", StringComparison.Ordinal);
        var end = source.IndexOf("};", start, StringComparison.Ordinal);
        var lines = new List<string>();
        foreach (Match entry in ArrayEntry().Matches(source[(start + array.Length + 6)..end])) {
            lines.Add(string.Concat(StringLiteral().Matches(entry.Value)
                .Select(literal => JsonSerializer.Deserialize<string>(literal.Value.Replace("\t", "\\t", StringComparison.Ordinal)))));
        }
        return lines.AsReadOnly();
    }

    [GeneratedRegex("""(?:\s*"(?:\\.|[^"\\])*"\s*)+\)?\s*,""")]
    private static partial Regex ArrayEntry();

    [GeneratedRegex("""
        "(?:\\.|[^"\\])*"
        """)]
    private static partial Regex StringLiteral();
}
