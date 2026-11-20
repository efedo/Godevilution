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

    private AuthoritativeMenuHero? ReadMenuHero(SessionState session, ClientHello peer, VerifiedHeroPeer? verified,
        out AuthoritativeMenuHeroBinding? next)
    {
        next = session.MenuHero;
        if (IsMenuOwner(session.Id)) return session.ParticipantInitialized ? null : MenuHero;
        if (!SupportsMultiplayerHeroSaves && verified is null) return null;

        var binding = next ?? AuthoritativeMenuHeroBinding.Initial;
        MultiplayerHeroHandoff? handoff = null;
        if (verified is not null) {
            if (binding.HandoffId is not null && binding.HandoffId != peer.MultiplayerHeroId
                || binding.OwnerKeyId is not null && binding.OwnerKeyId != verified.OwnerKeyId
                || cohortSessionsById.Values.Any(other => other.Id != session.Id
                    && (other.MenuHero?.OwnerKeyId == verified.OwnerKeyId || other.MenuHero?.HandoffId == peer.MultiplayerHeroId)))
                throw new InvalidDataException("The multiplayer roster owner is already bound to a different session.");
            binding = binding with {
                HandoffId = peer.MultiplayerHeroId, OwnerKeyId = verified.OwnerKeyId, HandoffGroupId = verified.GroupId,
                HandoffRevision = binding.HandoffGroupId is not null && binding.HandoffGroupId != verified.GroupId
                    ? 0 : binding.HandoffRevision,
            };
            if (!peer.MultiplayerHeroHandoff.IsEmpty) {
                handoff = MultiplayerHeroHandoff.Open(peer.MultiplayerHeroHandoff, MultiplayerHeroSigningKey!,
                    peer.MultiplayerHeroId, verified.GroupId, verified.OwnerKeyId);
                ValidateMenuHeroIdentity(handoff.Hero);
            }
        }

        var mayRefresh = !session.ParticipantInitialized || binding.Departed;
        var archive = SupportsMultiplayerHeroSaves && mayRefresh
            ? LocalMultiplayerHeroCheckpoint.Read(MenuHeroPath(session)) : null;
        LocalMultiplayerHeroCheckpoint? selected = null;
        if (archive is not null) {
            if (archive.Revision != binding.ArchiveRevision) {
                ValidateMenuHeroIdentity(archive);
                binding = binding with { ArchiveRevision = archive.Revision };
                selected = archive;
            }
            if (binding.HandoffGroupId is null || binding.HandoffGroupId == archive.HandoffGroupId)
                binding = binding with { HandoffGroupId = archive.HandoffGroupId,
                    HandoffRevision = Math.Max(binding.HandoffRevision, archive.HandoffRevision) };
        }

        if (handoff is not null && handoff.Revision > binding.HandoffRevision) {
            if (!mayRefresh)
                throw new InvalidDataException("Leave the current game before importing newer multiplayer hero progress.");
            binding = binding with { HandoffRevision = handoff.Revision };
            // Only revisions in the same trust group are comparable. A local archive is authoritative otherwise.
            if (archive is null || archive.HandoffGroupId == verified!.GroupId)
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

    private string? TryPackMultiplayerMenuHero(string sessionId, SessionMenuAck ack, bool verifiedHero)
    {
        try {
            var session = cohortSessionsById[sessionId];
            var lastTransport = menuConnections.Values.Count(owner => owner == sessionId) == 1;
            if (verifiedHero && !lastTransport)
                return "Close the other connection for this hero before leaving to save a handoff.";

            var (checkpoint, binding) = CaptureNextMultiplayerHero(session);
            ByteString? handoff = null;
            if (verifiedHero)
                handoff = new MultiplayerHeroHandoff(binding.HandoffId!, binding.HandoffRevision, checkpoint) {
                    GroupId = binding.HandoffGroupId, OwnerKeyId = binding.OwnerKeyId,
                }.Seal(MultiplayerHeroSigningKey!);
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
                var (checkpoint, binding) = CaptureNextMultiplayerHero(session);
                checkpoint.Publish(MenuHeroPath(session), binding.ArchiveRevision);
                session.MenuHero = binding with { ArchiveRevision = checkpoint.Revision };
            } catch (Exception error) when (error is IOException or InvalidDataException
                or UnauthorizedAccessException or NotSupportedException or OverflowException) {
                (failures ??= []).Add(error);
            }
        }
        if (failures is not null)
            throw new IOException("Could not save every multiplayer hero. The live checkpoint remains available.",
                new AggregateException(failures));
    }

    /** A shutdown save also advances the local archive beyond the last exported ticket. */
    private (LocalMultiplayerHeroCheckpoint Checkpoint, AuthoritativeMenuHeroBinding Binding) CaptureNextMultiplayerHero(
        SessionState session)
    {
        var binding = session.MenuHero ?? AuthoritativeMenuHeroBinding.Initial;
        var checkpoint = CaptureMultiplayerHero(session);
        if (binding.HandoffGroupId is null) return (checkpoint, binding);
        if (binding.HandoffRevision >= ulong.MaxValue - 1)
            throw new InvalidDataException("The multiplayer hero revision limit has been reached.");
        var revision = binding.HandoffRevision + 1;
        return (checkpoint with { HandoffGroupId = binding.HandoffGroupId, HandoffRevision = revision },
            binding with { HandoffRevision = revision });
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
