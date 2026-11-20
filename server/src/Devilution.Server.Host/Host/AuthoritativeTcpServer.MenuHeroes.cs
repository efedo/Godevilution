using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Stores;
using Google.Protobuf;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    public string? MultiplayerMenuHeroesDirectory { get; init; }
    public byte[]? MultiplayerHeroSigningKey { get; init; }

    private bool CanPackMultiplayerHeroes => UseClockGatedCommandScheduling && CohortStore is not null
        && handshake.Identity.GameMode == AuthoritativeGameMode.Multiplayer
        && gameAdapter is IAuthoritativeMenuHeroProvider;

    private bool SupportsMultiplayerHeroSaves => CanPackMultiplayerHeroes && MultiplayerMenuHeroesDirectory is not null;

    private bool CanHandOffMultiplayerHeroes => CanPackMultiplayerHeroes
        && MultiplayerHeroSigningKey is { Length: MultiplayerHeroHandoff.KeyBytes };

    private bool OffersMultiplayerHeroHandoff(ClientHello peer) => CanHandOffMultiplayerHeroes
        && peer.SupportsSessionMenu && peer.SupportsPersistentSessionMenu && peer.MultiplayerHeroId.Length != 0;

    private AuthoritativeMenuHero? ReadMenuHero(SessionState session, ClientHello peer, out AuthoritativeMenuHeroBinding? next)
    {
        next = session.MenuHero;
        if (IsMenuOwner(session.Id)) return MenuHero;

        var handoffEnabled = OffersMultiplayerHeroHandoff(peer);
        if (!SupportsMultiplayerHeroSaves && !handoffEnabled) return null;
        var binding = next ?? AuthoritativeMenuHeroBinding.Initial;
        MultiplayerHeroHandoff? handoff = null;
        if (handoffEnabled) {
            if (!LocalMultiplayerHeroCheckpoint.IsDigest(peer.MultiplayerHeroId)
                || peer.MultiplayerHeroId != peer.MultiplayerHeroId.ToLowerInvariant()
                || binding.HandoffId is not null && binding.HandoffId != peer.MultiplayerHeroId)
                throw new InvalidDataException("The multiplayer roster identity does not match this session.");
            binding = binding with { HandoffId = peer.MultiplayerHeroId };
            if (!peer.MultiplayerHeroHandoff.IsEmpty) {
                handoff = MultiplayerHeroHandoff.Open(peer.MultiplayerHeroHandoff, MultiplayerHeroSigningKey!, peer.MultiplayerHeroId);
                ValidateMenuHeroIdentity(handoff.Hero);
            }
        }

        var replacing = session.ParticipantInitialized && binding.Departed;
        var mayRefresh = !session.ParticipantInitialized || replacing;
        var archive = SupportsMultiplayerHeroSaves && mayRefresh
            ? LocalMultiplayerHeroCheckpoint.Read(MenuHeroPath(session)) : null;
        LocalMultiplayerHeroCheckpoint? selected = null;
        if (archive is not null && archive.Revision != binding.ArchiveRevision) {
            ValidateMenuHeroIdentity(archive);
            binding = binding with { ArchiveRevision = archive.Revision };
            selected = archive;
        }
        if (handoff is not null && handoff.Revision > binding.HandoffRevision) {
            if (!mayRefresh)
                throw new InvalidDataException("Leave the current game before importing newer multiplayer hero progress.");
            binding = binding with { HandoffRevision = handoff.Revision };
            selected = handoff.Hero;
        }

        next = binding with { Departed = false };
        return selected is null ? null : new(session.Id, selected.ModuleId, selected.PackedPlayer) { PackedPlayer = true };
    }

    private void ValidateMenuHeroIdentity(LocalMultiplayerHeroCheckpoint hero)
    {
        var identity = handshake.Identity;
        if (hero.ContentHash != identity.ContentManifestHash || hero.RulesetHash != identity.RulesetIdentityHash
            || hero.ModuleId != RequireCohortAdapter().CohortModuleId)
            throw new InvalidDataException("The multiplayer hero requires its original content and gameplay ruleset.");
    }

    private string MenuHeroPath(SessionState session)
        => LocalMultiplayerHeroCheckpoint.PathForSession(MultiplayerMenuHeroesDirectory!, session.Id);

    private string? TryPackMultiplayerMenuHero(string sessionId, SessionMenuAck ack)
    {
        try {
            var session = cohortSessionsById[sessionId];
            var lastTransport = menuConnections.Values.Count(owner => owner == sessionId) == 1;
            var handoffId = CanHandOffMultiplayerHeroes ? session.MenuHero?.HandoffId : null;
            if (handoffId is not null && !lastTransport)
                return "Close the other connection for this hero before leaving to save a handoff.";

            var binding = session.MenuHero ?? AuthoritativeMenuHeroBinding.Initial;
            var checkpoint = CaptureMultiplayerHero(session);
            ByteString? handoff = null;
            if (handoffId is not null) {
                var revision = checked(binding.HandoffRevision + 1);
                handoff = new MultiplayerHeroHandoff(handoffId, revision, checkpoint).Seal(MultiplayerHeroSigningKey!);
                binding = binding with { HandoffRevision = revision };
            }
            if (SupportsMultiplayerHeroSaves) {
                checkpoint.Publish(MenuHeroPath(session), binding.ArchiveRevision);
                binding = binding with { ArchiveRevision = checkpoint.Revision };
            }
            session.MenuHero = binding with { Departed = lastTransport };
            // Keep the departure and revision ahead of any ACK visible to the client.
            PublishCohortCore(force: true);
            if (handoff is not null) ack.MultiplayerHeroHandoff = handoff;
            return null;
        } catch (Exception error) when (error is IOException or InvalidDataException
            or UnauthorizedAccessException or NotSupportedException or OverflowException) {
            return $"Could not save the multiplayer hero. {error.Message}";
        }
    }

    private void PackRemainingMultiplayerMenuHeroes()
    {
        if (!SupportsMultiplayerHeroSaves) return;
        List<Exception>? failures = null;
        foreach (var session in cohortSessionsById.Values) {
            if (!session.ParticipantInitialized || session.MenuHero?.Departed == true) continue;
            try {
                var checkpoint = CaptureMultiplayerHero(session);
                checkpoint.Publish(MenuHeroPath(session), session.MenuHero?.ArchiveRevision);
            } catch (Exception error) when (error is IOException or InvalidDataException
                or UnauthorizedAccessException or NotSupportedException) {
                (failures ??= []).Add(error);
            }
        }
        if (failures is not null)
            throw new IOException("Could not save every multiplayer hero. The live checkpoint remains available.",
                new AggregateException(failures));
    }

    /** diablo.cpp run_game_loop saves the multiplayer hero and stash, without the world. */
    private LocalMultiplayerHeroCheckpoint CaptureMultiplayerHero(SessionState session)
    {
        var packed = ((IAuthoritativeMenuHeroProvider)gameAdapter!).PackMenuHero(session.Id);
        var identity = handshake.Identity;
        return new(Guid.NewGuid(), RequireCohortAdapter().CohortModuleId,
            identity.ContentManifestHash, identity.RulesetIdentityHash, packed.CharacterLevel, packed.SerializedPlayer);
    }
}
