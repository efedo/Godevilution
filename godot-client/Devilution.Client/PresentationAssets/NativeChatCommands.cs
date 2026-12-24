namespace Devilution.Client.PresentationAssets;

/**
 * control_chat_commands.cpp CheckChatCommand: a message starting with '/' is a command and is never sent.
 * Ported: /help, and /arena and /arenapot, which the server-backed native client also refuses. Left out, so they
 * report as unknown: /inspect (no remote character inspection), /seedinfo (the level seed stays on the host) and
 * /ping (the host does not report per-player latency).
 */
internal static class NativeChatCommands
{
    internal const string ServerBackedRefusal = "This legacy gameplay command is unavailable in a server-backed session.";

    private readonly record struct Command(string Text, string Description, string Parameter);

    private static readonly Command[] Commands = [
        new("/help", "Prints help overview or help for a specific command.", "[command]"),
        new("/arena", "Enter a PvP Arena.", "<arena-number>"),
        new("/arenapot", "Gives Arena Potions.", "<number>"),
    ];

    /** Null when the text is not a command (it is sent); otherwise the InitDiabloMsg text. */
    internal static string? Check(string text)
    {
        if (text.Length < 1 || text[0] != '/') return null;
        Command? match = null;
        foreach (var command in Commands)
            if (text.StartsWith(command.Text, StringComparison.Ordinal)
                && (text.Length == command.Text.Length || text[command.Text.Length] == ' ')) {
                match = command;
                break;
            }
        if (match is not { } found) return $"Command \"{text}\" is unknown.";
        if (found.Text is "/arena" or "/arenapot") return ServerBackedRefusal;
        var parameter = text.Length > found.Text.Length + 1 ? text[(found.Text.Length + 1)..] : "";
        return Help(parameter);
    }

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
}
