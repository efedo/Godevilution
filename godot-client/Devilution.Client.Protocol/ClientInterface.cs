namespace Devilution.Client.Protocol;

/** Classic replicates the original 640x480 interface. Debug keeps the developer panels and today's layout. */
public enum ClientInterface { Classic, Debug }

public static class ClientInterfaceSelection
{
    public const string EnvironmentVariable = "GODEVILUTION_INTERFACE";
    /** Used when settings.cfg has no valid mode. */
    public const ClientInterface DefaultInterface = ClientInterface.Classic;

    public static bool TryParse(string? text, out ClientInterface value)
    {
        value = default;
        return !string.IsNullOrWhiteSpace(text) && !int.TryParse(text, out _)
            && Enum.TryParse(text.Trim(), ignoreCase: true, out value) && Enum.IsDefined(value);
    }

    /**
     * Acceptance runs and headless scenes always use Debug, whose node names the bots address. The windowed Classic
     * capture is the one acceptance phase that asks for Classic; headless still forces Debug.
     * A valid launcher override replaces the saved choice for this run only. Classic needs the native UI pack.
     */
    public static ClientInterface Resolve(ClientInterface saved, string? environmentOverride, bool acceptance, bool headless,
        bool nativeUiAvailable, bool classicCapture = false)
    {
        if (headless) return ClientInterface.Debug;
        if (classicCapture) return nativeUiAvailable ? ClientInterface.Classic : ClientInterface.Debug;
        if (acceptance) return ClientInterface.Debug;
        var chosen = TryParse(environmentOverride, out var forced) ? forced : saved;
        return chosen == ClientInterface.Classic && !nativeUiAvailable ? ClientInterface.Debug : chosen;
    }

    /**
     * True when this run's interface is decided outside the saved choice, so the runtime switch does nothing. The
     * windowed Classic capture may switch: its user data is isolated and deleted after the run.
     */
    public static bool IsForced(string? environmentOverride, bool acceptance, bool headless, bool classicCapture = false)
        => headless || !classicCapture && (acceptance || TryParse(environmentOverride, out _));

    /** Native panels have no tooltips; Debug keeps the text, which its acceptance bots also read. */
    public static string Tooltip(ClientInterface ui, string text) => ui == ClientInterface.Classic ? "" : text;
}

public enum ClientFrameMode { Disabled, CanvasItems, Viewport }

/** The window content scale: Classic renders world and UI into one 640x480 frame and upscales it. */
public readonly record struct ClientFrame(int Width, int Height, ClientFrameMode Mode, bool Integer)
{
    public const int ClassicWidth = 640, ClassicHeight = 480;
    public const int DebugWidth = 960, DebugHeight = 600;

    public static ClientFrame Resolve(ClientInterface ui, ClientScaling scaling) => ui switch {
        // Responsive has no meaning for a fixed logical frame; it fits like DevilutionX's default upscale.
        ClientInterface.Classic => new(ClassicWidth, ClassicHeight, ClientFrameMode.Viewport, scaling == ClientScaling.Integer),
        _ => scaling == ClientScaling.Responsive
            ? new(0, 0, ClientFrameMode.Disabled, false)
            : new(DebugWidth, DebugHeight, ClientFrameMode.CanvasItems, scaling == ClientScaling.Integer),
    };

    /** Godot's keep-aspect placement: the largest (or largest whole) scale that fits, centred. */
    public (float Scale, float X, float Y) Place(int windowWidth, int windowHeight)
    {
        if (Mode == ClientFrameMode.Disabled || Width <= 0 || Height <= 0) return (1, 0, 0);
        var scale = Math.Min((float)windowWidth / Width, (float)windowHeight / Height);
        if (Integer) scale = Math.Max(1, MathF.Floor(scale));
        return (scale, (windowWidth - Width * scale) / 2, (windowHeight - Height * scale) / 2);
    }
}
