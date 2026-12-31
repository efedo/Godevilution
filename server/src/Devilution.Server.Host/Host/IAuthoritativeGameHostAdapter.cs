using System;
using Devilution.Server.Commands;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;

namespace Devilution.Server.Host;

/** Server-owned mode shared by every participant in one simulation. */
public enum AuthoritativeGameMode
{
    SinglePlayer,
    Multiplayer,
}

/** Native-compatible difficulty shared by server-hosted game modules. */
public enum AuthoritativeGameDifficulty
{
    Normal,
    Nightmare,
    Hell,
}

/** Quest campaign selection shared across the host and adapter boundary. */
public enum AuthoritativeQuestMode
{
    Pooled = 1,
    Full,
    Multiplayer,
}

/** Optional transport capabilities owned by the active game adapter. */
[Flags]
public enum AuthoritativeProtocolFeatures
{
    None = 0,
    TargetCellPathing = 1,
    QueuedRangedAttacks = 2,
    CommitBoundaryCommandSnapshots = 4,
    /** MoveRequested.run is accepted; ServerHello.run_allowed advertises it. */
    Running = 8,
    /** Items can be picked up to and placed from the player's held item; ServerHello.supports_cursor_pickup. */
    CursorPickup = 16,
    /** Snapshots carry the receiving player's monster kill counts; ServerHello.supports_monster_kill_counts. */
    MonsterKillCounts = 32,
}

/** Combined game-facing boundary consumed by the generic authoritative host. */
public interface IAuthoritativeGameHostAdapter
    : IAuthoritativeCommandExecutor,
        IAuthoritativeTickExecutor,
        IAuthoritativeSnapshotProvider,
        IAuthoritativeEventProvider,
        IAuthoritativeSaveProvider,
        IAuthoritativeParticipantInitializer
{
    /** Additive protocol capabilities; legacy adapters advertise none. */
    AuthoritativeProtocolFeatures SupportedProtocolFeatures
        => AuthoritativeProtocolFeatures.None;
}

/** Game-neutral new-participant selection supplied before initial state access. */
public sealed record AuthoritativeParticipantSelection(uint? ArchetypeId)
{
    /** Nonzero host-owned binding supplied before complete-cohort publication. */
    public uint? EntityId { get; init; }

    /** Optional game-facing character identity requested only for a new participant. */
    public string? CharacterName { get; init; }

    /** Server-owned saved participant used only to bootstrap a new local world. */
    public AuthoritativeMenuHero? MenuHero { get; init; }

    /** Live admission observes entry requirements; replay uses the recorded participant. */
    public bool EnforceMultiplayerDifficulty { get; init; }
}

/** Allows a game adapter to create per-session module state explicitly. */
public interface IAuthoritativeParticipantInitializer
{
    void InitializeParticipant(
        string sessionId,
        AuthoritativeParticipantSelection selection);

    /** Legacy compatibility hook. Checkpoint restore is exact continuation and does not invoke level-load effects. */
    void LoadParticipantLevel(string sessionId) { }
}

/** Host-provided starting values interpreted by the selected game adapter. */
public sealed record AuthoritativePlayerStartConfiguration(
    uint? Gold,
    int? Life,
    int? Mana)
{
    /** Optional server-owned primary-attribute points for development starts. */
    public uint? StatPoints { get; init; }

    /** Acceptance-only participant definition (adapter-defined JSON); never set by a normal launch. */
    public string? TestParticipantDefinition { get; init; }

    /** Optional content level override for newly initialized participants. */
    public uint? StartingLevelId { get; init; }

    /** Host-owned seed for the selected module's deterministic simulation. */
    public uint RandomSeed { get; init; }
    public AuthoritativeQuestMode? QuestMode { get; init; }

    public AuthoritativeGameMode GameMode { get; init; } = AuthoritativeGameMode.SinglePlayer;

    public AuthoritativeGameDifficulty Difficulty { get; init; } = AuthoritativeGameDifficulty.Normal;

    /** Host setting for multiplayer hold-to-run; single player always allows it. */
    public bool AllowRun { get; init; } = true;

    public bool RunAllowed => GameMode == AuthoritativeGameMode.SinglePlayer || AllowRun;

    /** Optional server-owned encounter replacement for the selected start level. */
    public int? ProceduralMonsterLimit { get; init; }

    /** Optional level override for the procedural encounter replacement. */
    public uint? ProceduralMonsterLevelId { get; init; }

    public AuthoritativePlayerStartConfiguration Validate()
    {
        if (Life < 0)
            throw new ArgumentOutOfRangeException(nameof(Life));
        if (Mana < 0)
            throw new ArgumentOutOfRangeException(nameof(Mana));
        if (!Enum.IsDefined(GameMode))
            throw new ArgumentOutOfRangeException(nameof(GameMode));
        if (!Enum.IsDefined(Difficulty))
            throw new ArgumentOutOfRangeException(nameof(Difficulty));
        if (ProceduralMonsterLimit is < 0)
            throw new ArgumentOutOfRangeException(nameof(ProceduralMonsterLimit));
        if (ProceduralMonsterLevelId.HasValue && !ProceduralMonsterLimit.HasValue)
            throw new InvalidOperationException(
                "A procedural monster level requires a procedural monster limit.");
        return this;
    }
}
