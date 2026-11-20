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

    private AuthoritativeMenuHero? ReadMenuHero(SessionState session, ClientHello peer, VerifiedHeroPeer? verified,
        out AuthoritativeMenuHeroBinding? next)
    {
        next = session.MenuHero;
        if (next?.OwnerKeyId is { } owner && owner != verified?.OwnerKeyId)
            throw new InvalidDataException("This multiplayer session requires proof of its roster owner.");
        if (IsMenuOwner(session.Id)) return session.ParticipantInitialized ? null : MenuHero;

        var binding = next ?? AuthoritativeMenuHeroBinding.Initial;
        if (!SupportsMultiplayerHeroSaves && verified is null) return null;

        MultiplayerHeroHandoff? handoff = null;
        if (verified is not null) {
            if (cohortSessionsById.Values.Any(other => other.Id != session.Id
                    && other.MenuHero?.OwnerKeyId == verified.OwnerKeyId))
                throw new InvalidDataException("The multiplayer roster owner is already bound to a different session.");
            if (binding.OwnerKeyId is null && menuConnections.Values.Contains(session.Id))
                throw new InvalidDataException("Close the earlier connection before binding this roster owner.");

            binding = binding with {
                HandoffId = verified.OwnerKeyId, OwnerKeyId = verified.OwnerKeyId, HandoffGroupId = verified.GroupId,
                HandoffRevision = binding.HandoffGroupId == verified.GroupId ? binding.HandoffRevision : 0,
            };
            if (!peer.MultiplayerHeroHandoff.IsEmpty)
                handoff = MultiplayerHeroHandoff.Open(peer.MultiplayerHeroHandoff, GetMultiplayerHeroKey(),
                    verified.GroupId, verified.OwnerKeyId);
        }

        var mayRefresh = !session.ParticipantInitialized || binding.Departed;
        var history = binding.History;
        var archive = SupportsMultiplayerHeroSaves && (mayRefresh || history is null)
            ? LocalMultiplayerHeroCheckpoint.Read(MenuHeroPath(session)) : null;
        LocalMultiplayerHeroCheckpoint? selected = null;
        if (archive is not null) {
            // A recreated local game has no cohort binding yet. Its archive carries the owner instead.
            if (archive.OwnerKeyId is { } archivedOwner ? archivedOwner != verified?.OwnerKeyId
                : archive.HandoffGroupId is not null && verified is null)
                throw new InvalidDataException("This multiplayer hero archive requires proof of its roster owner.");
            if (archive.Revision == binding.ArchiveRevision)
                history ??= archive.History();
            else if (mayRefresh)
                Consider(archive);
            if (mayRefresh) {
                binding = binding with { ArchiveRevision = archive.Revision };
                if (binding.HandoffGroupId is null || binding.HandoffGroupId == archive.HandoffGroupId)
                    binding = binding with { HandoffGroupId = archive.HandoffGroupId,
                        HandoffRevision = Math.Max(binding.HandoffRevision, archive.HandoffRevision) };
            }
        }
        if (handoff is not null) {
            // An older cohort has no parent hashes. Exact saved content can establish the starting point.
            if (history is null && session.ParticipantInitialized)
                history = CaptureMultiplayerHero(session).History();
            if (handoff.Hero.HandoffEarlierAncestors is not null && peer.MultiplayerHeroObservedAncestors.Count != 0)
                throw new InvalidDataException("Only a legacy multiplayer handoff can carry roster-observed ancestry.");
            var incoming = handoff.Hero.History();
            // A legacy observation can bridge forward from the admitted save, but cannot make an old signed
            // revision supersede this game's newer state. Modern receipts carry the whole signed lineage.
            if (handoff.Revision > binding.HandoffRevision || history is null || incoming.Head == history.Head)
                incoming = incoming.WithEarlierAncestors(peer.MultiplayerHeroObservedAncestors);
            Consider(handoff.Hero, incoming);
            binding = binding with { HandoffRevision = Math.Max(binding.HandoffRevision, handoff.Revision) };
        }

        next = binding with { Departed = false, History = history };
        return selected is null ? null : new(session.Id, selected.ModuleId, selected.PackedPlayer) { PackedPlayer = true };

        void Consider(LocalMultiplayerHeroCheckpoint candidate, MultiplayerHeroHistory? importedHistory = null)
        {
            ValidateMenuHeroIdentity(candidate);
            var incoming = importedHistory ?? candidate.History();
            switch (history?.CompareIncoming(incoming) ?? MultiplayerHeroProgress.Later) {
            case MultiplayerHeroProgress.Same:
                // Two copies of this receipt can carry different amounts of proven earlier history.
                history = history!.WithEarlierAncestors(incoming.Ancestors.Except(history.Ancestors, StringComparer.Ordinal).ToArray());
                break;
            case MultiplayerHeroProgress.Conflict:
                throw new InvalidDataException(MultiplayerHeroHistory.ConflictMessage);
            case MultiplayerHeroProgress.Later:
                if (!mayRefresh)
                    throw new InvalidDataException("Leave the current game before importing newer multiplayer hero progress.");
                history = incoming;
                selected = candidate;
                break;
            }
        }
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

    private string? TryPackMultiplayerMenuHero(string sessionId, SessionMenuAck ack, string? wireHeroId)
    {
        try {
            var session = cohortSessionsById[sessionId];
            var lastTransport = menuConnections.Values.Count(owner => owner == sessionId) == 1;
            if (wireHeroId is not null && !lastTransport)
                return "Close the other connection for this hero before leaving to save a handoff.";

            var (checkpoint, binding) = CaptureNextMultiplayerHero(session);
            ByteString? handoff = null;
            if (wireHeroId is not null)
                handoff = new MultiplayerHeroHandoff(wireHeroId, binding.HandoffRevision, checkpoint) {
                    GroupId = binding.HandoffGroupId, OwnerKeyId = binding.OwnerKeyId,
                }.Seal(GetMultiplayerHeroKey());
            PublishMultiplayerMenuHero(session, checkpoint, binding with { Departed = lastTransport });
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
                PublishMultiplayerMenuHero(session, checkpoint, binding with { Departed = true });
            } catch (Exception error) when (error is IOException or InvalidDataException
                or UnauthorizedAccessException or NotSupportedException or OverflowException) {
                (failures ??= []).Add(error);
            }
        }
        if (failures is not null)
            throw new IOException("Could not save every multiplayer hero. The live checkpoint remains available.",
                new AggregateException(failures));
    }

    private void PublishMultiplayerMenuHero(SessionState session, LocalMultiplayerHeroCheckpoint checkpoint,
        AuthoritativeMenuHeroBinding binding)
    {
        RequireCohortHealthy();
        using var archive = SupportsMultiplayerHeroSaves
            ? checkpoint.PreparePublication(MenuHeroPath(session), binding.ArchiveRevision) : null;
        // The cohort is the commit point for the player, departure, and archive stage.
        session.MenuHero = archive is null ? binding : binding with { PendingArchiveRevision = checkpoint.Revision };
        PublishCohortCore(force: true);
        if (archive is null) return;
        try {
            archive.Commit();
        } catch (Exception error) {
            FenceCohort(error);
            throw;
        }
        session.MenuHero = binding with { ArchiveRevision = checkpoint.Revision };
    }

    private void RecoverMultiplayerMenuHeroArchive(SessionState session)
    {
        var binding = session.MenuHero;
        if (!SupportsMultiplayerHeroSaves || binding?.PendingArchiveRevision is not { } pending) return;
        LocalMultiplayerHeroCheckpoint.RecoverPublication(MenuHeroPath(session), binding.ArchiveRevision, pending, binding.History!.Head);
        session.MenuHero = binding with { ArchiveRevision = pending, PendingArchiveRevision = null };
    }

    /** Local recovery and roster receipt saves descend from the same admitted commit. */
    private (LocalMultiplayerHeroCheckpoint Checkpoint, AuthoritativeMenuHeroBinding Binding) CaptureNextMultiplayerHero(
        SessionState session)
    {
        var binding = session.MenuHero ?? AuthoritativeMenuHeroBinding.Initial;
        if (binding.HandoffRevision >= ulong.MaxValue - 1)
            throw new InvalidDataException("The multiplayer hero revision limit has been reached.");
        // Retain the counter for old readers. Save selection uses content and ancestry exclusively.
        var revision = binding.HandoffGroupId is null ? 0 : binding.HandoffRevision + 1;
        var checkpoint = CaptureMultiplayerHero(session) with {
            HandoffGroupId = binding.HandoffGroupId, HandoffRevision = revision, OwnerKeyId = binding.OwnerKeyId,
        };
        checkpoint = checkpoint.WithParentHistory(binding.History);
        return (checkpoint, binding with { HandoffRevision = revision, History = checkpoint.History() });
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
