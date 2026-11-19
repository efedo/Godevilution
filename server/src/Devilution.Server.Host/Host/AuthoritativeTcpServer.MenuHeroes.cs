using Devilution.Protocol;
using Devilution.Server.Stores;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    /** Only the privately launched multiplayer host has a persistent roster directory. */
    public string? MultiplayerMenuHeroesDirectory { get; init; }

    private bool SupportsMultiplayerHeroSaves => UseClockGatedCommandScheduling && CohortStore is not null
        && handshake.Identity.GameMode == AuthoritativeGameMode.Multiplayer
        && MultiplayerMenuHeroesDirectory is not null && gameAdapter is IAuthoritativeMenuHeroProvider;

    private AuthoritativeMenuHero? ReadMenuHero(SessionState session)
    {
        if (IsMenuOwner(session.Id)) return MenuHero;
        if (!SupportsMultiplayerHeroSaves) return null;

        var path = LocalMultiplayerHeroCheckpoint.PathForSession(MultiplayerMenuHeroesDirectory!, session.Id);
        if (LocalMultiplayerHeroCheckpoint.Read(path) is not { } saved) return null;
        var identity = handshake.Identity;
        if (saved.ContentHash != identity.ContentManifestHash || saved.RulesetHash != identity.RulesetIdentityHash)
            throw new InvalidDataException("The multiplayer hero requires its original content and gameplay ruleset.");
        session.MenuHeroRevision = saved.Revision;
        return new(session.Id, saved.ModuleId, saved.PackedPlayer) { PackedPlayer = true };
    }

    private string? TryPackMultiplayerMenuHero(string sessionId)
    {
        try {
            var session = cohortSessionsById[sessionId];
            PackMultiplayerMenuHero(session);
            // A reconnect may overlap this transport. It can still change the same hero.
            session.MenuHeroPackedOnExit = menuConnections.Values.Count(owner => owner == sessionId) == 1;
            return null;
        } catch (Exception error) when (error is IOException or InvalidDataException
            or UnauthorizedAccessException or NotSupportedException) {
            return $"Could not save the multiplayer hero. {error.Message}";
        }
    }

    private void PackRemainingMultiplayerMenuHeroes()
    {
        if (!SupportsMultiplayerHeroSaves) return;
        List<Exception>? failures = null;
        foreach (var session in cohortSessionsById.Values) {
            if (!session.ParticipantInitialized || session.MenuHeroPackedOnExit) continue;
            try { PackMultiplayerMenuHero(session); }
            catch (Exception error) when (error is IOException or InvalidDataException
                or UnauthorizedAccessException or NotSupportedException) {
                (failures ??= []).Add(error);
            }
        }
        if (failures is not null)
            throw new IOException("Could not save every multiplayer hero. The live checkpoint remains available.",
                new AggregateException(failures));
    }

    /** diablo.cpp run_game_loop saves the multiplayer hero and stash, without the world. */
    private void PackMultiplayerMenuHero(SessionState session)
    {
        var packed = ((IAuthoritativeMenuHeroProvider)gameAdapter!).PackMenuHero(session.Id);
        var identity = handshake.Identity;
        var checkpoint = new LocalMultiplayerHeroCheckpoint(Guid.NewGuid(), RequireCohortAdapter().CohortModuleId,
            identity.ContentManifestHash, identity.RulesetIdentityHash, packed.CharacterLevel, packed.SerializedPlayer);
        var path = LocalMultiplayerHeroCheckpoint.PathForSession(MultiplayerMenuHeroesDirectory!, session.Id);
        checkpoint.Publish(path, session.MenuHeroRevision);
        session.MenuHeroRevision = checkpoint.Revision;
    }
}
