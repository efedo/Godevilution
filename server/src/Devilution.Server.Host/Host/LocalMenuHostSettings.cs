using System.Net;
using Devilution.Protocol;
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

    /** Resolve the archive against the original committed cohort without loading its world. */
    public static void RecoverMultiplayerHero(string storageDirectory, string sessionId)
    {
        if (!Path.IsPathFullyQualified(storageDirectory))
            throw new InvalidDataException("The local multiplayer profile path is invalid.");
        var archive = LocalMultiplayerHeroCheckpoint.PathForSession(
            LocalMultiplayerHeroCheckpoint.DirectoryFor(storageDirectory), sessionId);
        foreach (var origin in LocalMultiplayerHeroCheckpoint.GetPendingCohorts(archive)) {
            var original = Directory.EnumerateDirectories(storageDirectory, "live-*")
                .Where(directory => Guid.TryParseExact(Path.GetFileName(directory).AsSpan(5), "N", out _)
                    && (File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                .Select(directory => Path.Combine(directory, "save"))
                .FirstOrDefault(directory => LocalMultiplayerHeroCheckpoint.RealmFor(directory) == origin);
            if (original is null || !File.Exists(Path.Combine(original, AuthoritativeCohortStore.CheckpointFileName)))
                throw new InvalidDataException("The original multiplayer game's checkpoint is unavailable.");

            using var store = new AuthoritativeCohortStore(original);
            var participant = store.Load()?.Participants.SingleOrDefault(player => player.SessionId == sessionId);
            if (participant is null)
                throw new InvalidDataException("The original multiplayer checkpoint does not contain this hero.");
            var binding = participant.MenuHero;
            LocalMultiplayerHeroCheckpoint.RecoverPublication(archive, binding?.ArchiveRevision,
                binding?.PendingArchiveRevision, binding?.History?.Head, store.RootDirectory);
        }
    }

    public AuthoritativeMenuSaveSelection? Restore(AuthoritativeCohortStore freshStore)
    {
        if (Slot is null) return null;
        if (!File.Exists(Slot) && !Load) return null;
        return AuthoritativeMenuSave.Read(Slot, Load ? freshStore : null,
            AuthoritativeTcpServer.SessionIdForToken(Owner!));
    }
}
