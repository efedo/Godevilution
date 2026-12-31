using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** The game a chat command acts on. Inspect and Ping return the message to show now, or null when it follows later. */
internal sealed record NativeChatCommandContext(bool Multiplayer, IReadOnlyList<(uint EntityId, string Name)> Players,
    LevelSeedInfo? Seeds, Func<uint, string, string?> Inspect, Action StopInspecting, Func<uint, string, string?> Ping);

/**
 * control_chat_commands.cpp CheckChatCommand: a message starting with '/' is a command and is never sent.
 * /arena and /arenapot are refused, as in the server-backed native client.
 */
internal static class NativeChatCommands
{
    internal const string ServerBackedRefusal = "This legacy gameplay command is unavailable in a server-backed session.";
    private const string NoPlayer = "No players found with such a name";

    private readonly record struct Command(string Text, string Description, string Parameter);

    private static readonly Command[] Commands = [
        new("/help", "Prints help overview or help for a specific command.", "[command]"),
        new("/arena", "Enter a PvP Arena.", "<arena-number>"),
        new("/arenapot", "Gives Arena Potions.", "<number>"),
        new("/inspect", "Inspects stats and equipment of another player.", "<player name>"),
        new("/seedinfo", "Show seed infos for current level.", ""),
        new("/ping", "Show latency statistics for another player.", "<player name>"),
    ];

    /** False when the text is not a command (it is sent); message is the InitDiabloMsg text, if there is one yet. */
    internal static bool Check(string text, NativeChatCommandContext context, out string? message)
    {
        message = null;
        if (text.Length < 1 || text[0] != '/') return false;
        Command? match = null;
        foreach (var command in Commands)
            if (text.StartsWith(command.Text, StringComparison.Ordinal)
                && (text.Length == command.Text.Length || text[command.Text.Length] == ' ')) {
                match = command;
                break;
            }
        if (match is not { } found) {
            message = $"Command \"{text}\" is unknown.";
            return true;
        }
        var parameter = text.Length > found.Text.Length + 1 ? text[(found.Text.Length + 1)..] : "";
        message = found.Text switch {
            "/help" => Help(parameter),
            "/inspect" => Inspect(parameter, context),
            "/seedinfo" => SeedInfo(context),
            "/ping" => FindPlayer(parameter, context.Players) is { } player ? context.Ping(player.EntityId, player.Name) : NoPlayer,
            _ => ServerBackedRefusal,
        };
        return true;
    }

    /** TextCmdPing's text. Only the TCP transport's echo latency exists here; there is no provider latency. */
    internal static string Latency(string name, long milliseconds) => $"Latency statistics for {name}:\nEcho latency: {milliseconds} ms";

    /** TextCmdHelp. */
    private static string Help(string parameter)
    {
        if (parameter.Length == 0) return "Available Commands:" + string.Concat(Commands.Select(command => " " + command.Text));
        foreach (var command in Commands) {
            if (command.Text != parameter) continue;
            return command.Parameter.Length == 0
                ? $"Description: {command.Description}\nParameters: No additional parameter needed."
                : $"Description: {command.Description}\nParameters: {command.Parameter}";
        }
        return $"Command {parameter} is unknown.";
    }

    /** TextCmdInspect. */
    private static string? Inspect(string parameter, NativeChatCommandContext context)
    {
        if (!context.Multiplayer) return "Inspecting only supported in multiplayer.";
        if (parameter.Length == 0) {
            context.StopInspecting();
            return "Stopped inspecting players.";
        }
        return FindPlayer(parameter, context.Players) is { } player ? context.Inspect(player.EntityId, player.Name) : NoPlayer;
    }

    /** TextCmdLevelSeed. DRTL is the retail GAME_ID; the host has no shareware mode. */
    private static string SeedInfo(NativeChatCommandContext context)
        => context.Seeds is not { } seeds ? ServerBackedRefusal
            : $"Seedinfo for {(seeds.SetLevel ? "set level" : "dungeon level")} {seeds.Level}\nseed: {seeds.DungeonSeed}\n\n"
                + $"DRTL {(context.Multiplayer ? "MP" : "SP")}\n{(seeds.FullQuests ? "Full" : "MP")} quests: {seeds.QuestFlags}\n"
                + $"Storybook: {seeds.StorybookSeed}";

    /** The first player with this name, ignoring ASCII case, else the first whose name contains it. */
    private static (uint EntityId, string Name)? FindPlayer(string parameter, IReadOnlyList<(uint EntityId, string Name)> players)
    {
        var name = Lower(parameter);
        foreach (var player in players)
            if (Lower(player.Name) == name) return player;
        foreach (var player in players)
            if (Lower(player.Name).Contains(name, StringComparison.Ordinal)) return player;
        return null;
    }

    private static string Lower(string text) => string.Concat(text.Select(c => c is >= 'A' and <= 'Z' ? (char)(c + 32) : c));
}
