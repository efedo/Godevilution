using System.Text.Json.Serialization;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Host;

namespace Devilution.Server.Stores;

/** The immutable host identity fenced by a complete cohort checkpoint. */
public sealed record AuthoritativeCohortIdentity(
    string ModuleId,
    int ModuleFormatVersion,
    string ProtocolSchemaVersion,
    string ContentManifestHash,
    string RulesetIdentityHash,
    uint TickRateHz,
    AuthoritativeGameMode GameMode);

/** Stable owner binding for one participant in the restored module roster. */
public sealed record AuthoritativeCohortParticipantCheckpoint(
    string SessionId,
    uint EntityId,
    IReadOnlyList<CommandResult> CommandReceipts)
{
    /** Receipts at or below this client sequence left the bounded window; zero keeps all. */
    public ulong RetiredThroughClientSequence { get; init; }
    public AuthoritativeMenuHeroBinding? MenuHero { get; init; }
}

/** Optional roster lineage. It carries archive references only, never a bearer token or a signing key. */
public sealed record AuthoritativeMenuHeroBinding(Guid? ArchiveRevision, string? HandoffId, ulong HandoffRevision, bool Departed)
{
    internal static readonly AuthoritativeMenuHeroBinding Initial = new(null, null, 0, false);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HandoffGroupId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OwnerKeyId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MultiplayerHeroHistory? History { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? PendingArchiveRevision { get; init; }
}

/** One complete, versioned host recovery document. */
public sealed record AuthoritativeCohortDocument(
    int FormatVersion,
    ulong Generation,
    AuthoritativeCohortIdentity Identity,
    ulong Tick,
    uint NextEntityId,
    ulong NextServerReceiptSequence,
    IReadOnlyList<AuthoritativeCohortParticipantCheckpoint> Participants,
    string SerializedModuleState);
