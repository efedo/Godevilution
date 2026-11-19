using System.Net;
using Devilution.Server.Stores;

namespace Devilution.Server.Host;

/** Private launch inputs supplied by the local game menu. They are never accepted over the network. */
public sealed record LocalMenuHostSettings(string? Slot, string? Owner, bool Load, string? Password)
{
    internal const string SlotVariable = "GODEVILUTION_MENU_SAVE";
    internal const string OwnerVariable = "GODEVILUTION_MENU_OWNER";
    internal const string LoadVariable = "GODEVILUTION_MENU_LOAD";
    internal const string PasswordVariable = "GODEVILUTION_MENU_PASSWORD";
    internal const string ChildVariable = "GODEVILUTION_MENU_CHILD";
    internal const string MultiplayerHeroesVariable = "GODEVILUTION_MENU_MULTIPLAYER_HEROES";

    public string? MultiplayerHeroesDirectory { get; init; }

    public static LocalMenuHostSettings? Read(ServerHostOptions options)
    {
        if (options.ReplayCommandLog is not null || Environment.GetEnvironmentVariable(ChildVariable) != "1")
            return null;
        var slot = Environment.GetEnvironmentVariable(SlotVariable);
        var owner = Environment.GetEnvironmentVariable(OwnerVariable);
        var load = Environment.GetEnvironmentVariable(LoadVariable) == "1";
        var password = Environment.GetEnvironmentVariable(PasswordVariable);
        var single = options.GameMode == AuthoritativeGameMode.SinglePlayer;
        var heroes = Environment.GetEnvironmentVariable(MultiplayerHeroesVariable);
        if (!IPAddress.IsLoopback(options.BindAddress) || !options.UseCohortPersistence || !options.UseClockGatedCommandScheduling
            || single && (string.IsNullOrWhiteSpace(slot) || !Guid.TryParseExact(owner, "N", out _) || heroes is not null)
            || heroes is not null && !Path.IsPathFullyQualified(heroes)
            || !single && (slot is not null || owner is not null || load)
            || password is { Length: > 15 } || single && !string.IsNullOrEmpty(password))
            throw new InvalidDataException("The local menu host configuration is invalid.");
        return new(slot, owner, load, password) { MultiplayerHeroesDirectory = heroes };
    }

    public AuthoritativeMenuSaveSelection? Restore(AuthoritativeCohortStore freshStore)
    {
        if (Slot is null) return null;
        if (!File.Exists(Slot) && !Load) return null;
        return AuthoritativeMenuSave.Read(Slot, Load ? freshStore : null,
            AuthoritativeTcpServer.SessionIdForToken(Owner!));
    }
}
