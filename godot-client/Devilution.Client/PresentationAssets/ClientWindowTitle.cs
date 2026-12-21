namespace Devilution.Client.PresentationAssets;

/**
 * The visible window title. project.godot's config/name stays "Godevilution Authoritative Client" because it names
 * the user data folder (settings.cfg and saves); Godot shows it with a " (DEBUG)" suffix in debug builds, so the
 * client sets its own title at startup. The client is a thin client of the authoritative host.
 */
internal static class ClientWindowTitle
{
    internal const string Name = "Godevilution";

    /** Local multiplayer windows (GODEVILUTION_LOCAL_PLAYER 1-4) name their player. */
    internal static string For(string? localPlayer)
        => int.TryParse(localPlayer, out var player) && player is >= 1 and <= 4 ? $"{Name} - Player {player}" : Name;
}
