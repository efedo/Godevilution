using System.Collections.Concurrent;
using System.Diagnostics;
using System.Buffers.Binary;
using System.Buffers;
using System.Net.Sockets;
using Devilution.Protocol;
using Devilution.Protocol.CommandLog;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Client.Protocol;

/**
 * TCP client for the frozen authoritative protocol. Gameplay commands are
 * retained until acknowledged and resent using an adaptive latency timeout.
 */
public sealed partial class AuthoritativeClient : IAsyncDisposable
{
    private readonly ClientConnectionOptions options;
    private readonly ConcurrentQueue<AuthoritativeClientMessage> incoming = new();
    private readonly Dictionary<ulong, PendingCommand> pending = [];
    private readonly SemaphoreSlim writeLock = new(1, 1);
    private readonly SemaphoreSlim pollLock = new(1, 1);
    private readonly object pendingLock = new();
    private readonly object initialConnectionObservationLock = new();
    private long initialConnectionAttemptEpoch;
    private AuthoritativeInitialConnectionObservation? initialConnectionObservation;
    private readonly CancellationTokenSource lifetime = new();
    // Scheduling uses the injected clock; packet-profiling Stopwatch timestamps remain physical.
    private readonly TimeProvider time;
    private readonly long startedAt;
    private readonly AuthoritativeCommandClock commandClock;
    private long ElapsedMilliseconds => time.GetElapsedTime(startedAt).Ticks / TimeSpan.TicksPerMillisecond;
    private TcpClient? tcpClient;
    private NetworkStream? stream;
    private Task? receiveTask;
    private CancellationTokenSource? transportLifetime;
    private long transportGeneration;
    private int transportConnected;
    private ulong nextClientSequence;
    private long lastSnapshotRequestMs;
    private long lastSnapshotReceiptMs;
    private long lastSnapshotReceiptGeneration;
    private long? negotiatedSnapshotRequestSentMs;
    private long negotiatedSnapshotRequestGeneration;
    private long nextNegotiatedSnapshotRequestToken;
    private long? negotiatedSnapshotRequestToken;
    private long negotiatedPostAckSnapshotGeneration;
    private ulong? negotiatedPostAckSnapshotAppliedTick;
    private long? negotiatedPostAckSnapshotObservedMs;
    private double roundTripMilliseconds = ClockGatedRoundTripWindow.DefaultFloorMilliseconds;
    private readonly ClockGatedRoundTripWindow clockGatedRoundTrip = new();
    private AdaptiveCommandLead schedulingLead = new();
    private double schedulingRoundTripMilliseconds;
    private bool isLocalConnection;
    private bool snapshotHasActiveActions;
    // Retransmission stays on the largest round trip seen, so an ack slowed by a
    // checkpoint is waited for rather than answered with a duplicate send.
    private double retryRoundTripMilliseconds = ClockGatedRoundTripWindow.DefaultFloorMilliseconds;
    private string effectiveContentManifestHash;
    private string effectiveRulesetIdentityHash;
    private TimingProbe? timingProbe;
    private ulong nextTimingRequestId;
    private long timingEpoch;
    private long? lastTimingProbeRequestMs;
    private long? lastClockOnlyProbeSentMs;
    private bool supportsClockOnlyProbes;
    private bool supportsTargetCellPathing;
    private bool supportsQueuedRangedAttacks;
    private bool runAllowed;
    private bool supportsSnapshotReferences;
    private bool supportsLevelScopedIdleReferences;
    private bool supportsLevelScopedSnapshots;
    private bool timingCalibrationReady;
    private int timingCalibrationProbeAttempts;
    private bool timingCalibrationTimedOut;
    private CommandSchedulingMode commandSchedulingMode;
    // Probe expiry must not inherit a short command retry estimate: a delayed
    // but valid snapshot reply is the signal that raises the gated lead.
    private static readonly TimeSpan TimingProbeTimeout = TimeSpan.FromSeconds(2);
    // Readiness retries have their own bounded cadence; an idle snapshot poll
    // interval may intentionally be much longer than startup calibration.
    private static readonly TimeSpan TimingCalibrationRetryInterval = TimeSpan.FromMilliseconds(250);
    private const int MaximumCalibrationProbeAttempts = 3;
    // Keep future work bounded on a slowed server; live admission tolerates late input.
    // Loopback scheduling uses an independent measured margin, not this retry/probe floor.
    public const double MaximumClockGatedLeadMilliseconds = 500;

    public string SessionToken { get; private set; } = string.Empty;

    /** Credential-free handshake and first decoded wire snapshot for the current attempt. */
    public AuthoritativeInitialConnectionObservation? InitialConnectionObservation
    {
        get
        {
            lock (initialConnectionObservationLock)
                return initialConnectionObservation;
        }
    }

    /** Optional bounded, read-only diagnostic capture; null keeps tracing inert. */
    public AuthoritativeClientCommandTimingRecorder? CommandTimingRecorder { get; init; }

    /** Debug diagnostics: every queued and sent command and every receipt. The owner disposes it. */
    public CommandLogAppender? CommandLog { get; init; }

    public ClientTransportAllocationMetrics? AllocationMetrics { get; init; }

    public GameMode ServerGameMode { get; private set; } = GameMode.Unspecified;

    /** The negotiated scheduler; omitted or Unspecified values remain immediate. */
    public CommandSchedulingMode ServerCommandSchedulingMode => commandSchedulingMode;

    public bool IsClockGatedCommandScheduling
        => commandSchedulingMode == CommandSchedulingMode.ClockGated;

    /** Native target-cell continuation is opt-in per negotiated server connection. */
    public bool SupportsTargetCellPathing
    {
        get {
            lock (pendingLock)
                return supportsTargetCellPathing;
        }
    }

    /** Native ranged attacks may be buffered through one active move on this connection. */
    public bool SupportsQueuedRangedAttacks
    {
        get {
            lock (pendingLock)
                return supportsQueuedRangedAttacks;
        }
    }

    /** MoveRequested.run is accepted on this connection (ServerHello.run_allowed). */
    public bool RunAllowed
    {
        get {
            lock (pendingLock)
                return runAllowed;
        }
    }

    /** PickupWorldItemRequested.to_cursor and PLAYER_ITEM_LOCATION_HELD are accepted on this connection. */
    public bool SupportsCursorPickup => supportsCursorPickup;
    private volatile bool supportsCursorPickup;

    /** The host keeps PlayerSnapshot.monster_kill_counts; without it the counts are unknown, not zero. */
    public bool SupportsMonsterKillCounts => supportsMonsterKillCounts;
    private volatile bool supportsMonsterKillCounts;

    /** The most recently accepted server identity; retained across reconnects. */
    public AuthoritativeServerIdentity? ServerIdentity { get; private set; }

    /** Faster servers and game speeds shorten a configured interval no further than this. */
    public const double MinimumSnapshotPollIntervalMilliseconds = 10;

    /**
     * The configured interval holds at the 20 Hz reference rate and shortens on faster servers,
     * so a poll spans the same game time and commands decide on equally fresh state.
     */
    private double SnapshotPollIntervalMilliseconds
    {
        get {
            var configured = supportsClockOnlyProbes && IsClockGatedCommandScheduling && snapshotHasActiveActions
                ? Math.Min(options.SnapshotPollInterval.TotalMilliseconds, options.MovingSnapshotPollInterval.TotalMilliseconds)
                : options.SnapshotPollInterval.TotalMilliseconds;
            return Math.Max(configured * Math.Min(1d, 20d / ServerTickRateHz),
                Math.Min(configured, MinimumSnapshotPollIntervalMilliseconds));
        }
    }

    public ulong SuggestedCommandTick(ulong observedTick)
    {
        return checked(commandClock.Estimate(observedTick, ServerTickRateHz,
            roundUp: !(IsClockGatedCommandScheduling && isLocalConnection)) + (ulong)SchedulingLeadTicks());
    }

    private int SchedulingLeadTicks()
    {
        if (IsClockGatedCommandScheduling) {
            lock (pendingLock)
                return schedulingLead.Ticks(ElapsedMilliseconds, ServerTickRateHz);
        }
        var leadMilliseconds = RetryTimeout.TotalMilliseconds;
        return Math.Max(1, (int)Math.Ceiling(leadMilliseconds / 1000 * ServerTickRateHz) + 1);
    }

    public AuthoritativeClient(ClientConnectionOptions options)
    {
        this.options = options ?? throw new ArgumentNullException(nameof(options));
        time = options.TimeProvider ?? throw new ArgumentException("A client time provider is required.", nameof(options));
        startedAt = time.GetTimestamp();
        commandClock = new AuthoritativeCommandClock(time);
        effectiveContentManifestHash = options.ContentManifestHash;
        effectiveRulesetIdentityHash = options.RulesetIdentityHash;
    }

    /** Protocol transport readiness, independently of main-thread model admission. */
    public bool IsTransportConnected => Volatile.Read(ref transportConnected) == 1;

    /** Gameplay remains fenced until a rejected model has admitted its recovery baseline. */
    public bool IsConnected => IsTransportConnected && !RequiresCompleteSnapshotAdmission;

    /** The connected host process's instance ID; empty from hosts that predate it. */
    public string HostInstanceId { get; private set; } = string.Empty;

    public int PendingCommandCount
    {
        get
        {
            lock (pendingLock)
                return pending.Count;
        }
    }

    /** The round-trip estimate with the retry/probe floor; realtime scheduling uses raw samples. */
    public double RoundTripMilliseconds => Volatile.Read(ref roundTripMilliseconds);

    public TimeSpan RetryTimeout => TimeSpan.FromMilliseconds(Math.Clamp(
        Volatile.Read(ref retryRoundTripMilliseconds) * 4,
        options.MinimumRetryTimeout.TotalMilliseconds,
        options.MaximumRetryTimeout.TotalMilliseconds));

    public async Task ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (IsTransportConnected)
            throw new InvalidOperationException("The authoritative client is already connected.");
        var observationEpoch = BeginInitialConnectionObservation();
        if (!ClientConnectionOptions.TryValidateEndpoint(options.Host, options.Port, out var endpointError))
            throw new InvalidOperationException(endpointError);
        if (string.IsNullOrWhiteSpace(effectiveContentManifestHash))
            throw new InvalidOperationException("DEVILUTION_CONTENT_HASH must match the server manifest before connecting.");
        if (string.Equals(
                options.ProtocolSchemaVersion,
                ProtocolSchemaVersions.IndependentContentAndRulesetIdentity,
                StringComparison.Ordinal)
            && string.IsNullOrWhiteSpace(effectiveRulesetIdentityHash))
            throw new InvalidOperationException(
                "DEVILUTION_RULESET_HASH is required by this protocol version.");

        try {
            commandClock.Reset();
            lock (pendingLock) {
                retrySnapshot = null;
                timingProbe = null;
                timingEpoch = 0;
                lastTimingProbeRequestMs = null;
                lastClockOnlyProbeSentMs = null;
                negotiatedSnapshotRequestSentMs = null;
                negotiatedSnapshotRequestGeneration = 0;
                negotiatedSnapshotRequestToken = null;
                negotiatedPostAckSnapshotGeneration = 0;
                negotiatedPostAckSnapshotAppliedTick = null;
                negotiatedPostAckSnapshotObservedMs = null;
                timingCalibrationReady = false;
                schedulingLead = new();
                schedulingRoundTripMilliseconds = 0;
                timingCalibrationProbeAttempts = 0;
                timingCalibrationTimedOut = false;
                supportsTargetCellPathing = false;
                supportsQueuedRangedAttacks = false;
            }
            supportsCursorPickup = false;
            supportsMonsterKillCounts = false;
            supportsSnapshotReferences = false;
            supportsLevelScopedIdleReferences = false;
            supportsLevelScopedSnapshots = false;
            commandSchedulingMode = CommandSchedulingMode.Unspecified;
            supportsClockOnlyProbes = false;
            ResetGameSpeedNegotiation();
            ResetSessionMenuNegotiation();
            ResetChatNegotiation();
            var connectStartedAt = ElapsedMilliseconds;
            await OpenTcpTransportAsync(cancellationToken);
            if (!isLocalConnection) {
                // Before the first probe, a remote TCP handshake supplies a measured RTT,
                // without including content loading or the initial snapshot's build time.
                lock (pendingLock) {
                    schedulingLead.ObserveRoundTrip(ElapsedMilliseconds, ElapsedMilliseconds - connectStartedAt);
                    schedulingRoundTripMilliseconds = schedulingLead.RoundTripMilliseconds;
                }
            }
            snapshotHasActiveActions = false;
            var heroOffer = await NegotiateHeroTransportAsync(cancellationToken);
            var requestedResumeToken = string.IsNullOrWhiteSpace(SessionToken)
                ? options.ResumeToken
                : SessionToken;
            var clientHello = new ClientHello {
                ClientBuildId = options.ClientBuildId,
                ProtocolSchemaVersion = options.ProtocolSchemaVersion,
                ContentManifestHash = effectiveContentManifestHash,
                RulesetIdentityHash = effectiveRulesetIdentityHash,
                ResumeToken = requestedResumeToken,
                SupportsClockGatedCommands = true,
                SupportsSnapshotReferences = options.UseSnapshotReferences,
                SupportsLevelScopedIdleReferences = options.UseSnapshotReferences && options.UseLevelScopedIdleReferences,
                SupportsLevelScopedSnapshots = options.UseLevelScopedSnapshots,
                SupportsGameSpeed = true,
                SupportsSessionMenu = true,
                SupportsPersistentSessionMenu = true,
                SupportsStoreOfferQuotes = true,
                SupportsNativePlayerNames = true,
                SupportsChat = true,
                SupportsPlayerEcho = true,
                GamePassword = options.GamePassword,
                ExpectedGameMode = options.ExpectedGameMode,
            };
            if (options.RequestedCharacterClassId.HasValue) {
                clientHello.RequestedCharacterClassId
                    = options.RequestedCharacterClassId.Value;
            }
            if (!string.IsNullOrEmpty(options.RequestedCharacterName))
                clientHello.RequestedCharacterName = options.RequestedCharacterName;
            if (heroOffer is not null) {
                var roster = options.MultiplayerRoster!;
                clientHello.MultiplayerHeroId = roster.Hero.HandoffId();
                clientHello.MultiplayerHeroHandoff = roster.ReadHandoff(heroOffer.GroupId);
                MultiplayerHeroTransport.SignAdmission(heroOffer, clientHello, roster.Hero.PrivateToken);
            }
            await WriteEnvelopeAsync(heroChannel?.ProtectClientHello(clientHello)
                ?? new Envelope { ClientHello = clientHello }, cancellationToken);

            var hello = await ReadEnvelopeAsync(stream!, cancellationToken)
                ?? throw new EndOfStreamException("The server closed the connection during handshake.");
            if (hello.PayloadCase == Envelope.PayloadOneofCase.Error)
                throw new InvalidDataException(hello.Error.Detail);
            if (heroChannel is not null)
                hello = new Envelope { ServerHello = heroChannel.ReadServerHello(hello) };
            if (hello.PayloadCase != Envelope.PayloadOneofCase.ServerHello)
                throw new InvalidDataException("The first server response must be ServerHello.");
            var identityRefreshForResumedSession = !string.IsNullOrWhiteSpace(requestedResumeToken)
                && hello.ServerHello.SessionToken == requestedResumeToken;
            CaptureInitialServerHello(observationEpoch, hello.ServerHello, identityRefreshForResumedSession);
            if (hello.ServerHello.ProtocolSchemaVersion != options.ProtocolSchemaVersion
                || (!identityRefreshForResumedSession
                    && hello.ServerHello.ContentManifestHash != effectiveContentManifestHash)
                || (!identityRefreshForResumedSession
                    && !string.IsNullOrWhiteSpace(effectiveRulesetIdentityHash)
                    && hello.ServerHello.RulesetIdentityHash != effectiveRulesetIdentityHash)
                || hello.ServerHello.GameMode is not (GameMode.SinglePlayer or GameMode.Multiplayer)
                || options.ExpectedGameMode != GameMode.Unspecified && hello.ServerHello.GameMode != options.ExpectedGameMode)
                throw new InvalidDataException("The server returned an incompatible protocol, content, or ruleset identity.");

            if (hello.ServerHello.CommandSchedulingMode is not (
                    CommandSchedulingMode.Unspecified
                    or CommandSchedulingMode.Immediate
                    or CommandSchedulingMode.ClockGated))
                throw new InvalidDataException("The server returned an unknown command scheduling mode.");

            supportsSnapshotReferences = options.UseSnapshotReferences && hello.ServerHello.SupportsSnapshotReferences;
            supportsLevelScopedIdleReferences = supportsSnapshotReferences && options.UseLevelScopedIdleReferences
                && hello.ServerHello.SupportsLevelScopedIdleReferences;
            supportsLevelScopedSnapshots = options.UseLevelScopedSnapshots && hello.ServerHello.SupportsLevelScopedSnapshots;
            var peerSupportsTargetCellPathing = hello.ServerHello.SupportsTargetCellPathing;
            var peerSupportsQueuedRangedAttacks = hello.ServerHello.SupportsQueuedRangedAttacks;
            lock (pendingLock) {
                if (!peerSupportsTargetCellPathing
                    && pending.Values.Any(command =>
                        command.Command.IntentCase == Command.IntentOneofCase.MoveRequested
                        && command.Command.MoveRequested.FollowPath))
                    throw new InvalidDataException(
                        "The resumed server does not support target-cell pathing required by a pending command.");
                if (!peerSupportsQueuedRangedAttacks
                    && pending.Values.Any(command =>
                        command.Command.IntentCase == Command.IntentOneofCase.AttackRequested
                        && command.Command.AttackRequested.QueueDuringMove))
                    throw new InvalidDataException(
                        "The resumed server does not support queued ranged attacks required by a pending command.");
                supportsTargetCellPathing = peerSupportsTargetCellPathing;
                supportsQueuedRangedAttacks = peerSupportsQueuedRangedAttacks;
                runAllowed = hello.ServerHello.RunAllowed;
            }
            supportsCursorPickup = hello.ServerHello.SupportsCursorPickup;
            supportsMonsterKillCounts = hello.ServerHello.SupportsMonsterKillCounts;

            if (heroOffer is not null && (hello.ServerHello.HostInstanceId != heroOffer.HostInstanceId
                || hello.ServerHello.SessionToken != requestedResumeToken || !hello.ServerHello.SupportsMultiplayerHeroHandoff))
                throw new InvalidDataException("The multiplayer host changed the authenticated hero-transfer identity.");
            SessionToken = hello.ServerHello.SessionToken;
            VerifiedMultiplayerHeroGroupId = heroOffer?.GroupId;
            BaseTickRateHz = hello.ServerHello.TickRateHz == 0 ? 20 : hello.ServerHello.TickRateHz;
            CaptureGameSpeedHello(hello.ServerHello);
            CaptureSessionMenuHello(hello.ServerHello);
            CaptureChatHello(hello.ServerHello);
            ServerGameMode = hello.ServerHello.GameMode;
            commandSchedulingMode = hello.ServerHello.CommandSchedulingMode;
            supportsClockOnlyProbes = commandSchedulingMode == CommandSchedulingMode.ClockGated
                && hello.ServerHello.SupportsClockOnlyProbes;
            effectiveContentManifestHash = hello.ServerHello.ContentManifestHash;
            effectiveRulesetIdentityHash = hello.ServerHello.RulesetIdentityHash;
            ServerIdentity = new AuthoritativeServerIdentity(
                hello.ServerHello.ServerBuildId,
                hello.ServerHello.ProtocolSchemaVersion,
                hello.ServerHello.ContentManifestHash,
                hello.ServerHello.RulesetIdentityHash,
                BaseTickRateHz,
                ServerGameMode);

            var initialSnapshot = await ReadEnvelopeAsync(stream!, cancellationToken)
                ?? throw new EndOfStreamException("The server closed the connection before the initial snapshot.");
            if (initialSnapshot.PayloadCase == Envelope.PayloadOneofCase.Error)
                throw new InvalidDataException(initialSnapshot.Error.Detail);
            if (initialSnapshot.PayloadCase != Envelope.PayloadOneofCase.Snapshot)
                throw new InvalidDataException("The second server response must be an authoritative snapshot.");
            CaptureFirstWireSnapshot(observationEpoch, initialSnapshot.Snapshot);
            if (initialSnapshot.Snapshot.GeometryUnchanged || initialSnapshot.Snapshot.StateUnchanged)
                throw new InvalidDataException("The first snapshot must contain complete state and geometry.");
            ValidateInitialSnapshotIdentity(initialSnapshot.Snapshot);
            // Do not renumber pending retries. Only new intents advance beyond
            // the authoritative ledger restored by a fresh host/client process.
            var hostRestarted = HostInstanceId.Length != 0
                && hello.ServerHello.HostInstanceId.Length != 0
                && hello.ServerHello.HostInstanceId != HostInstanceId;
            HostInstanceId = hello.ServerHello.HostInstanceId;
            lock (pendingLock) {
                nextClientSequence = Math.Max(nextClientSequence, hello.ServerHello.LastClientSequence);
                if (hostRestarted)
                    RescheduleAfterHostRestartLocked(hello.ServerHello.LastClientSequence, initialSnapshot.Snapshot.Tick);
            }
            Enqueue(initialSnapshot);
            var initialSnapshotReceiptMs = ElapsedMilliseconds;
            var connectedStream = stream!;
            var connectionLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var connectionGeneration = Interlocked.Increment(ref transportGeneration);
            if (supportsClockOnlyProbes)
                lastSnapshotRequestMs = 0;
            lock (pendingLock) {
                timingEpoch = connectionGeneration;
                negotiatedSnapshotRequestGeneration = connectionGeneration;
                negotiatedSnapshotRequestSentMs = null;
                negotiatedSnapshotRequestToken = null;
                negotiatedPostAckSnapshotGeneration = connectionGeneration;
                negotiatedPostAckSnapshotAppliedTick = null;
                negotiatedPostAckSnapshotObservedMs = null;
                if (supportsClockOnlyProbes && IsClockGatedCommandScheduling) {
                    lastSnapshotReceiptMs = initialSnapshotReceiptMs;
                    lastSnapshotReceiptGeneration = connectionGeneration;
                } else {
                    lastSnapshotReceiptMs = 0;
                    lastSnapshotReceiptGeneration = 0;
                }
                timingCalibrationReady = commandSchedulingMode != CommandSchedulingMode.ClockGated;
                lastTimingProbeRequestMs = null;
                timingCalibrationProbeAttempts = 0;
                timingCalibrationTimedOut = false;
            }
            transportLifetime = connectionLifetime;
            Volatile.Write(ref transportConnected, 1);
            receiveTask = Task.Run(
                () => ReceiveLoopAsync(connectedStream, connectionLifetime.Token, connectionGeneration),
                CancellationToken.None);
            CompleteInitialConnectionAdmission(observationEpoch, admitted: true);
        } catch {
            CompleteInitialConnectionAdmission(observationEpoch, admitted: false);
            await CloseTransportAsync();
            throw;
        }
    }

    /**
     * Reconnects this client instance using its existing resume token and
     * client-sequence ledger. Pending commands are made immediately eligible
     * for retry after the new authoritative snapshot arrives.
     */
    public async Task ReconnectAsync(CancellationToken cancellationToken = default)
    {
        if (lifetime.IsCancellationRequested)
            throw new ObjectDisposedException(nameof(AuthoritativeClient));

        await CloseTransportAsync();
        // Let an old poll finish against the closed transport before publishing
        // a replacement stream or writing its handshake.
        await pollLock.WaitAsync(cancellationToken);
        try {
            DiscardClosedTransportNotifications();
            lock (pendingLock) {
                foreach (var pendingCommand in pending.Values)
                {
                    pendingCommand.LastSentMs = null;
                    pendingCommand.RetryNotBeforeMs = null;
                }
                timingProbe = null;
                timingCalibrationReady = false;
                lastTimingProbeRequestMs = null;
                lastClockOnlyProbeSentMs = null;
                negotiatedSnapshotRequestSentMs = null;
                negotiatedSnapshotRequestGeneration = 0;
                negotiatedSnapshotRequestToken = null;
                negotiatedPostAckSnapshotGeneration = 0;
                negotiatedPostAckSnapshotAppliedTick = null;
                negotiatedPostAckSnapshotObservedMs = null;
                timingCalibrationProbeAttempts = 0;
                timingCalibrationTimedOut = false;
            }
            lastSnapshotRequestMs = 0;
            await ConnectAsync(cancellationToken);
        } finally {
            pollLock.Release();
        }
    }

    /** Removes close markers and connection-local snapshot references before a new transport epoch. */
    private void DiscardClosedTransportNotifications()
    {
        var retained = new List<AuthoritativeClientMessage>();
        while (incoming.TryDequeue(out var message)) {
            if ((options.UseSnapshotReferences || RequiresCompleteSnapshotAdmission) && message.Snapshot is not null)
                continue; // The new connection establishes its own complete baseline. Preserve receipts/events.
            if (message.Error?.Code == ProtocolErrorCode.NotAuthenticated
                && message.Error.Detail.StartsWith(
                    "Authoritative connection closed:",
                    StringComparison.Ordinal))
                continue;
            retained.Add(message);
        }
        foreach (var message in retained)
            incoming.Enqueue(message);
    }

    public ulong Queue(Command command, ulong requestedTick)
        => Queue(command, requestedTick, observedTick: null);

    /** Schedules new interactive input at first dispatch; transmitted retries never change ticks. */
    public ulong QueueRealtime(Command command, ulong observedTick)
        => Queue(command, requestedTick: 0, observedTick);

    /** Only unsent manual movement may be superseded; transmitted command identities never change. */
    public ulong QueueRealtimeMovement(Command command, ulong observedTick)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.IntentCase != Command.IntentOneofCase.MoveRequested)
            throw new ArgumentException("Movement coalescing requires a move intent.", nameof(command));
        return Queue(command, 0, observedTick, coalesceMovement: true);
    }

    private ulong Queue(Command command, ulong requestedTick, ulong? observedTick, bool coalesceMovement = false)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (pendingLock) {
            if (!BindPurchase(command)) return 0;
            var tail = coalesceMovement ? pending.Values.MaxBy(entry => entry.Command.ClientSequence) : null;
            var replacement = tail is { CoalescedMovement: true, TransmissionStarted: false, EverTransmitted: false } ? tail : null;
            var sequence = replacement?.Command.ClientSequence ?? checked(++nextClientSequence);
            command.ClientSequence = sequence;
            command.RequestedTick = requestedTick;
            var queuedCommand = command.Clone();
            if (observedTick.HasValue
                && supportsTargetCellPathing
                && queuedCommand.IntentCase == Command.IntentOneofCase.MoveRequested
                && queuedCommand.MoveRequested.TargetCell)
                queuedCommand.MoveRequested.FollowPath = true;
            if (observedTick.HasValue
                && supportsQueuedRangedAttacks
                && queuedCommand.IntentCase == Command.IntentOneofCase.AttackRequested)
                queuedCommand.AttackRequested.QueueDuringMove = true;
            latestQueuedIntentSequence = sequence;
            var queuedAt = ElapsedMilliseconds;
            var queuedTimestamp = CommandTimingRecorder is null ? 0 : Stopwatch.GetTimestamp();
            if (replacement is not null) {
                replacement.Command = queuedCommand;
                replacement.ObservedTick = observedTick;
                replacement.QueuedElapsedMilliseconds = queuedAt;
                replacement.QueuedStopwatchTimestamp = queuedTimestamp;
                replacement.RetryContext = AuthoritativeCommandRetryPolicy.Capture(queuedCommand, retrySnapshot);
            } else {
                pending.Add(sequence, new PendingCommand(queuedCommand, observedTick) {
                    CoalescedMovement = coalesceMovement,
                    IntentSequence = sequence,
                    RetryContext = AuthoritativeCommandRetryPolicy.Capture(queuedCommand, retrySnapshot),
                    QueuedElapsedMilliseconds = queuedAt,
                    QueuedStopwatchTimestamp = queuedTimestamp,
                });
            }
            CommandLog?.Append(new CommandLogRecord {
                ClientQueued = new ClientQueuedRecord { Command = queuedCommand.Clone() },
            });
            return sequence;
        }
    }

    /** Sends new commands and resubmits commands whose adaptive timeout elapsed. */
    public async Task PollAsync(CancellationToken cancellationToken = default)
    {
        await pollLock.WaitAsync(cancellationToken);
        try {
            if (!IsConnected || stream is null)
                return;
            await SendDesiredGameSpeedAsync(cancellationToken);
            await SendQueuedChatAsync(cancellationToken);
            await SendQueuedEchoesAsync(cancellationToken);

            var now = ElapsedMilliseconds;
            var normalRetryMilliseconds = RetryTimeout.TotalMilliseconds;
            PendingCommand[] dueCommands;
            bool needsTimingCalibration;
            bool timingCalibrationTimedOut;
            AuthoritativeClientProbeOutcomeTiming? expiredTimingProbe;
            var pollTimingRecorder = CommandTimingRecorder;
            var expirationStopwatchTimestamp = pollTimingRecorder is null ? 0 : Stopwatch.GetTimestamp();
            lock (pendingLock) {
                ExpireLateRetriesLocked(now);
                expiredTimingProbe = ExpireTimingProbeLocked(now, expirationStopwatchTimestamp);
                needsTimingCalibration = IsClockGatedCommandScheduling
                    && !timingCalibrationReady
                    && pending.Values.Any(command =>
                        NeedsRealtimeCalibration(command));
                timingCalibrationTimedOut = this.timingCalibrationTimedOut;
                dueCommands = pending.Values
                    .Where(command => IsCommandDue(command, now, normalRetryMilliseconds)
                        && (!needsTimingCalibration
                            || !NeedsRealtimeCalibration(command)))
                    .OrderBy(command => command.Command.ClientSequence)
                    .ToArray();
            }
            if (expiredTimingProbe is not null)
                TryRecordProbeOutcome(pollTimingRecorder, expiredTimingProbe);

            if (timingCalibrationTimedOut)
                await FailTimingCalibrationAsync(cancellationToken);

            if (needsTimingCalibration)
                await TrySendTimingProbeAsync(
                    forceCalibration: true,
                    cancellationToken: cancellationToken);

            var attemptedCommandDispatch = dueCommands.Length != 0;
            foreach (var entry in dueCommands) {
                var commandTimingRecorder = CommandTimingRecorder;
                CommandDispatchCapture? commandDispatch = null;
                Action<WriteAttemptTiming>? commandWriteObserver = null;
                if (commandTimingRecorder is not null) {
                    commandWriteObserver = writeTiming => {
                        if (commandDispatch is not { } dispatch)
                            return;
                        TryRecord(commandTimingRecorder, new AuthoritativeClientCommandTiming(
                            dispatch.ClientSequence,
                            dispatch.TransportGeneration,
                            dispatch.DispatchKind,
                            dispatch.Attempt,
                            dispatch.ObservedTick,
                            dispatch.RequestedTick,
                            dispatch.FreezeElapsedMilliseconds,
                            writeTiming.WriteStartElapsedMilliseconds,
                            writeTiming.WriteEndElapsedMilliseconds,
                            writeTiming.WriteOutcome,
                            dispatch.FreezeStopwatchTimestamp,
                            writeTiming.WriteStartStopwatchTimestamp,
                            writeTiming.WriteEndStopwatchTimestamp,
                            dispatch.MeasuredRoundTripMilliseconds,
                            dispatch.TimingCalibrationReady) {
                            IntentKind = dispatch.Intent.IntentKind,
                            MoveTargetCell = dispatch.Intent.MoveTargetCell,
                            MoveFollowPath = dispatch.Intent.MoveFollowPath,
                            MoveTargetX = dispatch.Intent.MoveTargetX,
                            MoveTargetY = dispatch.Intent.MoveTargetY,
                            MoveDirectionX = dispatch.Intent.MoveDirectionX,
                            MoveDirectionY = dispatch.Intent.MoveDirectionY,
                            AttackQueueDuringMove = dispatch.Intent.AttackQueueDuringMove,
                            InputElapsedMilliseconds = dispatch.QueuedElapsedMilliseconds,
                            InputStopwatchTimestamp = dispatch.QueuedStopwatchTimestamp,
                            InputToDispatchMilliseconds = dispatch.FreezeElapsedMilliseconds - dispatch.QueuedElapsedMilliseconds,
                            SchedulingLeadTicks = dispatch.SchedulingLeadTicks,
                            SchedulingRoundTripMilliseconds = dispatch.SchedulingRoundTripMilliseconds,
                            LocalScheduling = dispatch.LocalScheduling,
                        });
                    };
                }
                var dispatchEntry = entry;
                try {
                    await WriteEnvelopeAsync(() => {
                        lock (pendingLock) {
                            if (!pending.ContainsKey(entry.Command.ClientSequence)) return null;
                            var activeEntry = PrepareLateRetryLocked(entry, ElapsedMilliseconds);
                            if (activeEntry is null) return null;
                            dispatchEntry = activeEntry;
                            if (!activeEntry.TransmissionStarted) {
                                // A snapshot in flight must not block new input. The host still
                                // serializes command admission and publishes ordered durable responses.
                                if (activeEntry.ObservedTick is { } observedTick)
                                    activeEntry.Command.RequestedTick = SuggestedCommandTick(observedTick);
                                activeEntry.FirstDispatchLeadTicks = SchedulingLeadTicks();
                                activeEntry.FirstDispatchGeneration = Volatile.Read(ref transportGeneration);
                            }
                            activeEntry.Retransmitted |= activeEntry.TransmissionStarted;
                            // Freeze before any write: cancellation/partial writes may
                            // leave the server with this exact command identity.
                            activeEntry.EverTransmitted = true;
                            activeEntry.TransmissionStarted = true;
                            if (commandTimingRecorder is not null)
                                activeEntry.DispatchAttempt++;
                            var freezeElapsedMilliseconds = ElapsedMilliseconds;
                            var freezeStopwatchTimestamp = commandTimingRecorder is null
                                ? 0
                                : Stopwatch.GetTimestamp();
                            activeEntry.LastSentMs = freezeElapsedMilliseconds;
                            if (IsClockGatedCommandScheduling)
                                activeEntry.RetryNotBeforeMs = ComputeRetryNotBeforeMs(
                                    activeEntry.Command.RequestedTick,
                                    activeEntry.LastSentMs.Value);
                            if (commandTimingRecorder is not null)
                                commandDispatch = new CommandDispatchCapture(
                                    activeEntry.Command.ClientSequence,
                                    Volatile.Read(ref transportGeneration),
                                    activeEntry.Retransmitted
                                        ? AuthoritativeClientCommandDispatchKind.Retransmission
                                        : AuthoritativeClientCommandDispatchKind.FirstDispatch,
                                    activeEntry.DispatchAttempt,
                                    activeEntry.ObservedTick,
                                    activeEntry.Command.RequestedTick,
                                    freezeElapsedMilliseconds,
                                    freezeStopwatchTimestamp,
                                    Volatile.Read(ref roundTripMilliseconds),
                                    timingCalibrationReady,
                                    CaptureCommandIntent(activeEntry.Command),
                                    activeEntry.QueuedElapsedMilliseconds, activeEntry.QueuedStopwatchTimestamp,
                                    SchedulingLeadTicks(),
                                    IsClockGatedCommandScheduling ? schedulingRoundTripMilliseconds : roundTripMilliseconds,
                                    IsClockGatedCommandScheduling && isLocalConnection);
                            CommandLog?.Append(new CommandLogRecord {
                                ClientSent = new ClientSentRecord { Command = activeEntry.Command.Clone() },
                            });
                            return new Envelope { CommandBatch = new CommandBatch { Commands = { activeEntry.Command } } };
                        }
                    }, cancellationToken, commandWriteObserver);
                } catch {
                    lock (pendingLock) {
                        if (pending.TryGetValue(dispatchEntry.Command.ClientSequence, out var current) && ReferenceEquals(current, dispatchEntry))
                        {
                            dispatchEntry.LastSentMs = null;
                            dispatchEntry.RetryNotBeforeMs = null;
                        }
                    }
                    throw;
                }
            }

            var hasPendingCommands = false;
            bool forceTimingProbe;
            AuthoritativeClientProbeOutcomeTiming? laterExpiredTimingProbe;
            lock (pendingLock) {
                var probeNow = ElapsedMilliseconds;
                var probeStopwatchTimestamp = pollTimingRecorder is null ? 0 : Stopwatch.GetTimestamp();
                laterExpiredTimingProbe = ExpireTimingProbeLocked(probeNow, probeStopwatchTimestamp);
                hasPendingCommands = pending.Count > 0;
                forceTimingProbe = IsClockGatedCommandScheduling
                    && !timingCalibrationReady
                    && pending.Values.Any(command =>
                        NeedsRealtimeCalibration(command));
            }
            if (laterExpiredTimingProbe is not null)
                TryRecordProbeOutcome(pollTimingRecorder, laterExpiredTimingProbe);
            if (timingCalibrationTimedOut || this.timingCalibrationTimedOut)
                await FailTimingCalibrationAsync(cancellationToken);
            now = ElapsedMilliseconds;
            if (supportsClockOnlyProbes && IsClockGatedCommandScheduling) {
                var currentGeneration = Volatile.Read(ref transportGeneration);
                var snapshotPollDue = !forceTimingProbe
                    && !hasPendingCommands
                    && IsNegotiatedSnapshotPollDue(now, currentGeneration)
                    && !attemptedCommandDispatch;
                if (forceTimingProbe || (!hasPendingCommands && !attemptedCommandDispatch))
                    await TrySendTimingProbeAsync(forceTimingProbe, cancellationToken);

                // Keep expensive full-snapshot work bounded independently of the
                // lightweight clock probe; only an admitted snapshot releases this slot.
                if (snapshotPollDue) {
                    var requestRegistered = false;
                    var requestToken = 0L;
                    try {
                        await WriteEnvelopeAsync(() => {
                            lock (pendingLock) {
                                var sentAt = ElapsedMilliseconds;
                                if (!IsNegotiatedSnapshotPollDueLocked(sentAt, currentGeneration))
                                    return null;

                                var nextToken = unchecked(nextNegotiatedSnapshotRequestToken + 1);
                                if (nextToken == 0)
                                    nextToken = 1;
                                nextNegotiatedSnapshotRequestToken = nextToken;
                                negotiatedSnapshotRequestToken = nextToken;
                                negotiatedSnapshotRequestGeneration = currentGeneration;
                                negotiatedSnapshotRequestSentMs = sentAt;
                                requestToken = nextToken;
                                requestRegistered = true;
                                return new Envelope {
                                    SnapshotRequest = new Envelope.Types.SnapshotRequest(),
                                };
                            }
                        }, cancellationToken);
                        if (requestRegistered)
                            lastSnapshotRequestMs = ElapsedMilliseconds;
                    } catch {
                        if (requestRegistered)
                            CancelNegotiatedSnapshotRequest(requestToken, currentGeneration);
                        throw;
                    }
                }
            } else if ((!forceTimingProbe
                    && !hasPendingCommands
                    && now - lastSnapshotRequestMs >= SnapshotPollIntervalMilliseconds
                    && (!IsClockGatedCommandScheduling || !attemptedCommandDispatch))
                || forceTimingProbe) {
                if (!IsClockGatedCommandScheduling) {
                    await WriteEnvelopeAsync(
                        new Envelope { SnapshotRequest = new Envelope.Types.SnapshotRequest() },
                        cancellationToken);
                    lastSnapshotRequestMs = ElapsedMilliseconds;
                    return;
                }
                await TrySendTimingProbeAsync(forceTimingProbe, cancellationToken);
            }
        } finally {
            pollLock.Release();
        }
    }

    private async Task<bool> TrySendTimingProbeAsync(
        bool forceCalibration,
        CancellationToken cancellationToken)
    {
        if (!IsClockGatedCommandScheduling)
            return false;

        var timingRequestId = 0UL;
        var probeRegistered = false;
        var usesClockOnlyProbe = supportsClockOnlyProbes && IsClockGatedCommandScheduling;
        var probeDispatchElapsedMilliseconds = 0L;
        var probeTimingRecorder = CommandTimingRecorder;
        ProbeSentCapture? probeSent = null;
        Action<WriteAttemptTiming>? probeWriteObserver = null;
        if (probeTimingRecorder is not null) {
            probeWriteObserver = writeTiming => {
                if (probeSent is not { } sent)
                    return;
                TryRecordProbeSent(probeTimingRecorder, new AuthoritativeClientProbeSentTiming(
                    sent.TimingRequestId,
                    sent.TransportGeneration,
                    sent.RequiresCalibration,
                    sent.SentElapsedMilliseconds,
                    writeTiming.WriteStartElapsedMilliseconds,
                    writeTiming.WriteEndElapsedMilliseconds,
                    writeTiming.WriteOutcome,
                    sent.SentStopwatchTimestamp,
                    writeTiming.WriteStartStopwatchTimestamp,
                    writeTiming.WriteEndStopwatchTimestamp,
                    sent.MeasuredRoundTripMilliseconds,
                    sent.TimingCalibrationReady));
            };
        }
        try {
            await WriteEnvelopeAsync(() => {
                lock (pendingLock) {
                    var dispatchNow = ElapsedMilliseconds;
                    var requiresCalibration = forceCalibration
                        && !timingCalibrationReady
                        && pending.Values.Any(command =>
                            NeedsRealtimeCalibration(command));
                    var probeInterval = requiresCalibration
                        ? TimingCalibrationRetryInterval.TotalMilliseconds
                        : SnapshotPollIntervalMilliseconds;
                    var probeIntervalElapsed = usesClockOnlyProbe
                        ? !lastClockOnlyProbeSentMs.HasValue
                            || dispatchNow - lastClockOnlyProbeSentMs.Value >= probeInterval
                        : !lastTimingProbeRequestMs.HasValue
                            || dispatchNow - lastTimingProbeRequestMs.Value >= probeInterval;
                    var snapshotRequestBlocksProbe = usesClockOnlyProbe
                        && negotiatedSnapshotRequestSentMs is { } snapshotSentAt
                        && negotiatedSnapshotRequestGeneration == timingEpoch
                        && dispatchNow - snapshotSentAt < TimingProbeTimeout.TotalMilliseconds;
                    var acknowledgementSnapshotBlocksProbe = usesClockOnlyProbe
                        && negotiatedPostAckSnapshotAppliedTick.HasValue
                        && negotiatedPostAckSnapshotGeneration == timingEpoch
                        && negotiatedPostAckSnapshotObservedMs is { } acknowledgementObservedAt
                        && dispatchNow - acknowledgementObservedAt < TimingProbeTimeout.TotalMilliseconds;
                    var unresolvedNegotiatedResponse = snapshotRequestBlocksProbe
                        || acknowledgementSnapshotBlocksProbe;
                    var probeNotAllowed = usesClockOnlyProbe
                        ? requiresCalibration
                            ? !probeIntervalElapsed || unresolvedNegotiatedResponse
                            : forceCalibration || pending.Count > 0 || !probeIntervalElapsed
                                || unresolvedNegotiatedResponse
                        : requiresCalibration
                            ? !probeIntervalElapsed
                            : forceCalibration
                                || pending.Count > 0
                                || dispatchNow - lastSnapshotRequestMs
                                    < SnapshotPollIntervalMilliseconds;
                    if (timingProbe is not null || probeNotAllowed)
                        return null;

                    timingRequestId = NextTimingRequestId();
                    var sentStopwatchTimestamp = probeTimingRecorder is null ? 0 : Stopwatch.GetTimestamp();
                    timingProbe = new TimingProbe(
                        timingRequestId,
                        timingEpoch,
                        requiresCalibration,
                        usesClockOnlyProbe,
                        dispatchNow,
                        SaturatingAdd(dispatchNow, TimingProbeTimeout.TotalMilliseconds),
                        sentStopwatchTimestamp);
                    lastTimingProbeRequestMs = dispatchNow;
                    probeDispatchElapsedMilliseconds = dispatchNow;
                    probeRegistered = true;
                    if (probeTimingRecorder is not null)
                        probeSent = new ProbeSentCapture(
                            timingRequestId,
                            timingEpoch,
                            requiresCalibration,
                            dispatchNow,
                            sentStopwatchTimestamp,
                            Volatile.Read(ref roundTripMilliseconds),
                            timingCalibrationReady);
                    return usesClockOnlyProbe
                        ? new Envelope {
                            ClockProbeRequest = new ClockProbeRequest { RequestId = timingRequestId },
                        }
                        : new Envelope {
                            SnapshotRequest = new Envelope.Types.SnapshotRequest {
                                TimingRequestId = timingRequestId,
                            },
                        };
                }
            }, cancellationToken, probeWriteObserver);
            if (probeRegistered) {
                if (usesClockOnlyProbe)
                    lastClockOnlyProbeSentMs = probeDispatchElapsedMilliseconds;
                else
                    lastSnapshotRequestMs = ElapsedMilliseconds;
            }
            return probeRegistered;
        } catch {
            if (probeRegistered) {
                lock (pendingLock) {
                    if (timingProbe?.RequestId == timingRequestId)
                        timingProbe = null;
                }
            }
            throw;
        }
    }

    private bool IsNegotiatedSnapshotPollDue(long now, long generation)
    {
        lock (pendingLock)
            return IsNegotiatedSnapshotPollDueLocked(now, generation);
    }

    private bool IsNegotiatedSnapshotPollDueLocked(long now, long generation)
    {
        // A pending command already publishes a fresh snapshot: do not queue redundant poll work behind it.
        if (generation != Volatile.Read(ref transportGeneration) || pending.Count > 0)
            return false;
        if (negotiatedPostAckSnapshotGeneration == generation
            && negotiatedPostAckSnapshotAppliedTick.HasValue
            && negotiatedPostAckSnapshotObservedMs is { } acknowledgementObservedAt
            && now - acknowledgementObservedAt < TimingProbeTimeout.TotalMilliseconds)
            return false;
        if (negotiatedSnapshotRequestSentMs is { } previousSentAt
            && negotiatedSnapshotRequestGeneration == generation
            && now - previousSentAt < TimingProbeTimeout.TotalMilliseconds)
            return false;

        var retryDue = negotiatedSnapshotRequestSentMs is { } sentAt
            && (negotiatedSnapshotRequestGeneration != generation
                || now - sentAt >= TimingProbeTimeout.TotalMilliseconds);
        var cadenceBaseline = lastSnapshotRequestMs;
        if (lastSnapshotReceiptGeneration == generation)
            cadenceBaseline = Math.Max(cadenceBaseline, lastSnapshotReceiptMs);
        return retryDue
            || now - cadenceBaseline >= SnapshotPollIntervalMilliseconds;
    }

    private void RecordNegotiatedSnapshotReceipt(long generation)
    {
        if (!supportsClockOnlyProbes || !IsClockGatedCommandScheduling)
            return;

        var receivedAt = ElapsedMilliseconds;
        lock (pendingLock) {
            if (generation != Volatile.Read(ref transportGeneration))
                return;
            lastSnapshotReceiptMs = receivedAt;
            lastSnapshotReceiptGeneration = generation;
        }
    }

    private void CancelNegotiatedSnapshotRequest(long token, long generation)
    {
        lock (pendingLock) {
            if (negotiatedSnapshotRequestGeneration != generation
                || negotiatedSnapshotRequestToken != token)
                return;
            negotiatedSnapshotRequestSentMs = null;
            negotiatedSnapshotRequestToken = null;
        }
    }

    private void CompleteNegotiatedSnapshotRequest(long generation)
    {
        if (generation != Volatile.Read(ref transportGeneration))
            return;
        lock (pendingLock) {
            if (negotiatedSnapshotRequestGeneration != generation)
                return;
            negotiatedSnapshotRequestSentMs = null;
            negotiatedSnapshotRequestToken = null;
        }
    }

    private void CompleteNegotiatedPostAckSnapshot(long generation, ulong snapshotTick)
    {
        if (generation != Volatile.Read(ref transportGeneration))
            return;
        lock (pendingLock) {
            if (negotiatedPostAckSnapshotGeneration != generation
                || negotiatedPostAckSnapshotAppliedTick is not { } appliedTick
                || snapshotTick < appliedTick)
                return;
            negotiatedPostAckSnapshotAppliedTick = null;
            negotiatedPostAckSnapshotObservedMs = null;
        }
    }

    private async Task FailTimingCalibrationAsync(CancellationToken cancellationToken)
    {
        const string detail = "Clock-gated timing calibration did not complete after the bounded probe deadline; the transport was closed without sending uncalibrated realtime commands.";
        await CloseTransportAsync();
        EnqueueConnectionClosed(detail);
        cancellationToken.ThrowIfCancellationRequested();
        throw new TimeoutException(detail);
    }

    public IReadOnlyList<AuthoritativeClientMessage> DrainMessages()
    {
        var messages = new List<AuthoritativeClientMessage>();
        while (incoming.TryDequeue(out var message))
            messages.Add(message);
        return messages;
    }

    /** Closes the transport while retaining the client for the normal session cleanup owner. */
    public Task DisconnectAsync() => CloseTransportAsync();

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        await CloseTransportAsync();
        lifetime.Dispose();
        // In-flight sends may still unwind and release these managed gates.
        // No wait handle is allocated; let GC reclaim them after their users.
    }

    private async Task CloseTransportAsync()
    {
        Interlocked.Increment(ref transportGeneration);
        Volatile.Write(ref transportConnected, 0);
        transportLifetime?.Cancel();
        stream?.Dispose();
        tcpClient?.Dispose();
        stream = null;
        tcpClient = null;
        if (receiveTask is not null) {
            try {
                await receiveTask;
            } catch (Exception) {
            }
            receiveTask = null;
        }
        transportLifetime?.Dispose();
        transportLifetime = null;
        heroChannel?.Dispose();
        heroChannel = null;
    }

    private async Task ReceiveLoopAsync(
        NetworkStream networkStream,
        CancellationToken cancellationToken,
        long connectionGeneration)
    {
        var terminalKind = AuthoritativeClientReceiveTerminalKind.Cancellation;
        Exception? terminalFailure = null;
        try {
            while (!cancellationToken.IsCancellationRequested) {
                var envelope = await ReadEnvelopeAsync(networkStream, cancellationToken);
                if (envelope is null) {
                    terminalKind = AuthoritativeClientReceiveTerminalKind.EndOfStream;
                    break;
                }
                var allocationStart = AllocationMetrics is null ? 0 : GC.GetAllocatedBytesForCurrentThread();
                Enqueue(envelope, connectionGeneration);
                if (envelope.Snapshot is not null)
                    AllocationMetrics?.ProcessedSnapshot(GC.GetAllocatedBytesForCurrentThread() - allocationStart);
            }
        } catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && (exception is IOException or SocketException or EndOfStreamException or ObjectDisposedException)) {
            terminalKind = exception is InvalidProtocolBufferException
                ? AuthoritativeClientReceiveTerminalKind.ProtocolFailure
                : AuthoritativeClientReceiveTerminalKind.TransportFailure;
            terminalFailure = exception;
            EnqueueConnectionClosed(exception.Message);
        } catch (Exception exception) {
            terminalFailure = exception;
            terminalKind = cancellationToken.IsCancellationRequested
                ? AuthoritativeClientReceiveTerminalKind.Cancellation
                : exception is InvalidDataException or InvalidProtocolBufferException
                    ? AuthoritativeClientReceiveTerminalKind.ProtocolFailure
                    : AuthoritativeClientReceiveTerminalKind.UnexpectedFailure;
            if (!cancellationToken.IsCancellationRequested) EnqueueConnectionClosed(exception.Message);
            throw;
        } finally {
            // Keep the original receive outcome even when the UI reports only connection loss.
            // Diagnostics must never replace an existing transport/protocol failure.
            if (CommandTimingRecorder is { } recorder) {
                try {
                    recorder.RecordReceiveTerminal(new AuthoritativeClientReceiveTerminalTiming(
                        connectionGeneration, terminalKind, ElapsedMilliseconds,
                        Stopwatch.GetTimestamp(), terminalFailure?.GetType().FullName, terminalFailure?.HResult));
                } catch { }
            }
            if (Volatile.Read(ref transportGeneration) == connectionGeneration) {
                Volatile.Write(ref transportConnected, 0);
                ResetSessionMenuNegotiation();
            }
        }
    }

    private void EnqueueConnectionClosed(string detail = "The authoritative connection closed.")
    {
        incoming.Enqueue(new AuthoritativeClientMessage(Error: new ProtocolError {
            Code = ProtocolErrorCode.NotAuthenticated,
            Detail = $"Authoritative connection closed: {detail}",
        }));
    }

    private void Enqueue(Envelope envelope, long? connectionGeneration = null)
    {
        if (envelope.PayloadCase == Envelope.PayloadOneofCase.TimingReply) {
            if (connectionGeneration is { } epoch)
                ObserveTimingReply(envelope.TimingReply, epoch);
            return;
        }
        if (envelope.PayloadCase == Envelope.PayloadOneofCase.GameSpeedAck) {
            ObserveGameSpeedAck(envelope.GameSpeedAck);
            return;
        }
        if (envelope.SessionMenuAck is { } menuAck) {
            ObserveSessionMenuAck(menuAck);
            return;
        }
        if (envelope.ChatMessage is { } chat) {
            ObserveChatMessage(chat);
            return;
        }
        if (envelope.PlayerEcho is { } echo) {
            ObservePlayerEcho(echo);
            return;
        }
        if (envelope.Snapshot is { } referenced && (referenced.GeometryUnchanged || referenced.StateUnchanged) && !supportsSnapshotReferences)
            throw new InvalidDataException("The server omitted snapshot state without negotiation.");
        var snapshotTiming = envelope.PayloadCase == Envelope.PayloadOneofCase.Snapshot
            ? CaptureSnapshotTiming(envelope.Snapshot, connectionGeneration)
            : null;
        if (envelope.PayloadCase == Envelope.PayloadOneofCase.Snapshot
            && !ObserveSnapshotIdentity(envelope.Snapshot))
            return;
        if (envelope.PayloadCase == Envelope.PayloadOneofCase.Snapshot) {
            lock (pendingLock) {
                var level = envelope.Snapshot.Players.FirstOrDefault()?.LevelId;
                snapshotHasActiveActions = level.HasValue && (
                    envelope.Snapshot.Players.Any(player => player.LevelId == level && (player.CurrentAction is not null || player.NativeWalkPathPending))
                    || envelope.Snapshot.Monsters.Any(monster => monster.LevelId == level && monster.Moving)
                    || envelope.Snapshot.Projectiles.Any(projectile => projectile.LevelId == level));
            }
            if (connectionGeneration is { } snapshotGeneration) {
                RecordNegotiatedSnapshotReceipt(snapshotGeneration);
                CompleteNegotiatedSnapshotRequest(snapshotGeneration);
                CompleteNegotiatedPostAckSnapshot(snapshotGeneration, envelope.Snapshot.Tick);
            }
            // Model admission happens later; delayed snapshots must not rewind
            // the clock-gated first-send estimate before that admission.
            if (IsClockGatedCommandScheduling)
                commandClock.ObserveMonotonic(envelope.Snapshot.Tick, ServerTickRateHz);
            else
                commandClock.Observe(envelope.Snapshot.Tick);
        } else if (IsClockGatedCommandScheduling) {
            commandClock.ObserveServerMessage();
        }
        IReadOnlyList<AuthoritativeCommandReceiptContext>? acknowledgedCommands = null;
        if (envelope.PayloadCase == Envelope.PayloadOneofCase.CommandAck) {
            try {
                AuthoritativeCommandAckValidator.Validate(envelope.CommandAck);
            } catch (InvalidDataException exception) {
                incoming.Enqueue(new AuthoritativeClientMessage(Error: new ProtocolError {
                    Code = ProtocolErrorCode.InvalidMessage,
                    Detail = exception.Message,
                }));
                return;
            }
            acknowledgedCommands = Acknowledge(envelope.CommandAck, connectionGeneration);
        }
        if (snapshotTiming is not null)
            TryRecordSnapshot(CommandTimingRecorder, snapshotTiming);
        var attemptEpoch = Interlocked.Read(ref initialConnectionAttemptEpoch);
        incoming.Enqueue(envelope.PayloadCase switch {
            Envelope.PayloadOneofCase.Snapshot => new AuthoritativeClientMessage(Snapshot: envelope.Snapshot) {
                ConnectionAttemptEpoch = attemptEpoch, LevelScopedIdleReferences = supportsLevelScopedIdleReferences,
                LevelScopedSnapshots = supportsLevelScopedSnapshots,
            },
            Envelope.PayloadOneofCase.EventBatch => new AuthoritativeClientMessage(Events: envelope.EventBatch) { ConnectionAttemptEpoch = attemptEpoch },
            Envelope.PayloadOneofCase.CommandAck => new AuthoritativeClientMessage(Acknowledgement: envelope.CommandAck) {
                AcknowledgedCommands = acknowledgedCommands, ConnectionAttemptEpoch = attemptEpoch,
            },
            Envelope.PayloadOneofCase.Error => new AuthoritativeClientMessage(Error: envelope.Error) { ConnectionAttemptEpoch = attemptEpoch },
            _ => new AuthoritativeClientMessage(Error: new ProtocolError {
                Code = ProtocolErrorCode.InvalidMessage,
                Detail = $"Unexpected server payload: {envelope.PayloadCase}",
            }),
        });
    }

    private AuthoritativeClientSnapshotTiming? CaptureSnapshotTiming(
        Snapshot snapshot,
        long? connectionGeneration)
    {
        var recorder = CommandTimingRecorder;
        if (recorder is null)
            return null;

        var receivedElapsedMilliseconds = ElapsedMilliseconds;
        var receivedStopwatchTimestamp = Stopwatch.GetTimestamp();
        ulong? pendingTimingRequestId = null;
        bool calibrationReady;
        lock (pendingLock) {
            pendingTimingRequestId = timingProbe?.RequestId;
            calibrationReady = timingCalibrationReady;
        }
        return new AuthoritativeClientSnapshotTiming(
            connectionGeneration ?? Volatile.Read(ref transportGeneration),
            snapshot.Tick,
            receivedElapsedMilliseconds,
            pendingTimingRequestId,
            receivedStopwatchTimestamp,
            calibrationReady);
    }

    private bool ObserveSnapshotIdentity(Snapshot snapshot)
    {
        if (string.IsNullOrEmpty(snapshot.ContentManifestHash)
            && string.IsNullOrEmpty(snapshot.RulesetIdentityHash))
            return true;
        if (string.IsNullOrEmpty(snapshot.ContentManifestHash)
            || string.IsNullOrEmpty(snapshot.RulesetIdentityHash)) {
            incoming.Enqueue(new AuthoritativeClientMessage(Error: new ProtocolError {
                Code = ProtocolErrorCode.InvalidMessage,
                Detail = "The authoritative snapshot contains an incomplete ruleset identity.",
            }));
            return false;
        }
        if (ServerIdentity is { } identity)
            ServerIdentity = identity with {
                ContentManifestHash = snapshot.ContentManifestHash,
                RulesetIdentityHash = snapshot.RulesetIdentityHash,
            };
        effectiveContentManifestHash = snapshot.ContentManifestHash;
        effectiveRulesetIdentityHash = snapshot.RulesetIdentityHash;
        return true;
    }

    private long BeginInitialConnectionObservation()
    {
        lock (initialConnectionObservationLock) {
            var epoch = checked(initialConnectionAttemptEpoch + 1);
            initialConnectionAttemptEpoch = epoch;
            initialConnectionObservation = new AuthoritativeInitialConnectionObservation(epoch);
            return epoch;
        }
    }

    private void CaptureInitialServerHello(
        long epoch,
        ServerHello hello,
        bool resumedSessionMatched)
    {
        lock (initialConnectionObservationLock) {
            if (initialConnectionAttemptEpoch != epoch
                || initialConnectionObservation is not { ServerHello: null } observation)
                return;

            initialConnectionObservation = observation.WithServerHello(
                new AuthoritativeServerHelloObservation(
                    hello.ServerBuildId,
                    hello.ProtocolSchemaVersion,
                    hello.ContentManifestHash,
                    hello.RulesetIdentityHash,
                    hello.TickRateHz,
                    hello.GameMode,
                    hello.CommandSchedulingMode,
                    hello.LastClientSequence,
                    resumedSessionMatched)
                {
                    SupportsQueuedRangedAttacks = hello.SupportsQueuedRangedAttacks,
                });
        }
    }

    private void CaptureFirstWireSnapshot(long epoch, Snapshot snapshot)
    {
        lock (initialConnectionObservationLock) {
            if (initialConnectionAttemptEpoch != epoch
                || initialConnectionObservation is not { HasFirstWireSnapshot: false } observation)
                return;

            initialConnectionObservation = observation.WithFirstWireSnapshot(snapshot);
        }
    }

    private void CompleteInitialConnectionAdmission(long epoch, bool admitted)
    {
        lock (initialConnectionObservationLock) {
            if (initialConnectionAttemptEpoch != epoch
                || initialConnectionObservation is not { } observation)
                return;

            initialConnectionObservation = observation.WithAdmissionCompleted(admitted);
        }
    }

    /**
     * The first snapshot may reflect a ruleset generation published between
     * the hello and the projection, so a complete identity can intentionally
     * replace the hello identity. A partial identity is never actionable, and
     * older protocol snapshots may omit both additive fields entirely.
     */
    private void ValidateInitialSnapshotIdentity(Snapshot snapshot)
    {
        var hasContentIdentity = !string.IsNullOrEmpty(snapshot.ContentManifestHash);
        var hasRulesetIdentity = !string.IsNullOrEmpty(snapshot.RulesetIdentityHash);
        if (!hasContentIdentity && !hasRulesetIdentity)
            return;
        if (!hasContentIdentity || !hasRulesetIdentity)
            throw new InvalidDataException(
                "The initial authoritative snapshot contains an incomplete ruleset identity.");
    }

    private bool IsCommandDue(PendingCommand command, long now, double retryMilliseconds)
    {
        if (command.LateRejection is not null) return LateRetryReady(command, now);
        if (command.LastSentMs is null)
            return true;
        if (now - command.LastSentMs.Value < retryMilliseconds)
            return false;
        return !IsClockGatedCommandScheduling
            || command.RetryNotBeforeMs is null
            || now >= command.RetryNotBeforeMs.Value;
    }

    private long ComputeRetryNotBeforeMs(ulong requestedTick, long sentAtMs)
    {
        if (!IsClockGatedCommandScheduling)
            return sentAtMs;

        var estimatedCurrentTick = commandClock.Estimate(0, ServerTickRateHz);
        var remainingTicks = requestedTick > estimatedCurrentTick
            ? requestedTick - estimatedCurrentTick
            : 0;
        var remainingMilliseconds = remainingTicks == 0
            ? 0
            : Math.Ceiling(remainingTicks * 1000d / ServerTickRateHz);
        return SaturatingAdd(
            sentAtMs,
            remainingMilliseconds + RetryTimeout.TotalMilliseconds);
    }

    private void ObserveTimingReply(TimingReply reply, long connectionGeneration)
    {
        if (!IsClockGatedCommandScheduling || reply.RequestId == 0)
            return;

        var now = ElapsedMilliseconds;
        var recorder = CommandTimingRecorder;
        var outcomeStopwatchTimestamp = recorder is null ? 0 : Stopwatch.GetTimestamp();
        AuthoritativeClientProbeOutcomeTiming? outcome = null;
        lock (pendingLock) {
            if (timingProbe is not { } probe
                || probe.RequestId != reply.RequestId
                || probe.Epoch != connectionGeneration
                || timingEpoch != connectionGeneration
                || now >= probe.ExpiresAtMs)
                return;
            if (probe.UsesClockOnlyProbe) {
                // A negotiated clock-only reply must include its physical
                // scheduling sample; leave the probe outstanding for the
                // existing bounded expiry path when an older peer omits it.
                if (!reply.HasServerSchedulingClockTick)
                    return;
                commandClock.ObserveSchedulingClock(reply.ServerSchedulingClockTick);
            }
            timingProbe = null;
            timingCalibrationReady = true;
            timingCalibrationProbeAttempts = 0;
            lastTimingProbeRequestMs = null;
            var sample = Math.Max(0, now - probe.SentAtMs);
            // Retry/probe estimates keep their floor. Scheduling covers the full raw RTT,
            // recent jitter and measured admission error, independently of that floor.
            Volatile.Write(ref roundTripMilliseconds, clockGatedRoundTrip.Observe(now, sample));
            schedulingLead.ObserveRoundTrip(now, sample);
            Volatile.Write(ref schedulingRoundTripMilliseconds, schedulingLead.RoundTripMilliseconds);
            Volatile.Write(ref retryRoundTripMilliseconds, Math.Max(Volatile.Read(ref retryRoundTripMilliseconds), sample));
            if (recorder is not null)
                outcome = new AuthoritativeClientProbeOutcomeTiming(
                    probe.RequestId,
                    probe.Epoch,
                    AuthoritativeClientProbeOutcome.Reply,
                    now,
                    sample,
                    outcomeStopwatchTimestamp,
                    timingCalibrationReady);
        }
        if (outcome is not null)
            TryRecordProbeOutcome(recorder, outcome);
    }

    private AuthoritativeClientProbeOutcomeTiming? ExpireTimingProbeLocked(
        long now,
        long outcomeStopwatchTimestamp)
    {
        if (timingProbe is not { } probe || now < probe.ExpiresAtMs)
            return null;

        timingProbe = null;
        if (probe.RequiresCalibration
            && ++timingCalibrationProbeAttempts >= MaximumCalibrationProbeAttempts) {
            timingCalibrationTimedOut = pending.Values.Any(command =>
                NeedsRealtimeCalibration(command));
        }
        return CommandTimingRecorder is null
            ? null
            : new AuthoritativeClientProbeOutcomeTiming(
                probe.RequestId,
                probe.Epoch,
                AuthoritativeClientProbeOutcome.Expired,
                now,
                null,
                outcomeStopwatchTimestamp,
                timingCalibrationReady);
    }

    private ulong NextTimingRequestId()
    {
        if (nextTimingRequestId == ulong.MaxValue)
            throw new InvalidOperationException("Timing request ID space is exhausted.");
        return ++nextTimingRequestId;
    }

    private static long SaturatingAdd(long origin, double milliseconds)
    {
        if (milliseconds <= 0)
            return origin;
        if (milliseconds >= long.MaxValue - origin)
            return long.MaxValue;
        return origin + (long)Math.Ceiling(milliseconds);
    }

    private IReadOnlyList<AuthoritativeCommandReceiptContext>? Acknowledge(CommandAck acknowledgement, long? connectionGeneration)
    {
        List<AuthoritativeCommandReceiptContext>? acknowledgedCommands = null;
        var now = ElapsedMilliseconds;
        var recorder = CommandTimingRecorder;
        var receivedStopwatchTimestamp = recorder is null ? 0 : Stopwatch.GetTimestamp();
        var transportGenerationForRecord = connectionGeneration ?? Volatile.Read(ref transportGeneration);
        foreach (var result in acknowledgement.Results) {
            CommandLog?.Append(new CommandLogRecord {
                ClientReceipt = new ClientReceiptRecord { Result = result.Clone() },
            });
            var trackedPendingCommand = false;
            var wasRetransmitted = false;
            long? commandRoundTripMilliseconds = null;
            lock (pendingLock) {
                if (supportsClockOnlyProbes
                    && IsClockGatedCommandScheduling
                    && transportGenerationForRecord == Volatile.Read(ref transportGeneration)) {
                    if (negotiatedPostAckSnapshotGeneration != transportGenerationForRecord
                        || negotiatedPostAckSnapshotAppliedTick is not { } previousAppliedTick
                        || result.AppliedTick > previousAppliedTick) {
                        negotiatedPostAckSnapshotGeneration = transportGenerationForRecord;
                        negotiatedPostAckSnapshotAppliedTick = result.AppliedTick;
                    }
                    // Every validated ACK is followed by durable snapshot publication.
                    // Keep the next clock sample behind that response boundary.
                    negotiatedPostAckSnapshotObservedMs = now;
                }
                if (pending.Remove(result.ClientSequence, out var removedCommand)
                    && removedCommand is not null) {
                    trackedPendingCommand = true;
                    wasRetransmitted = removedCommand.Retransmitted;
                    if (removedCommand.LateRejection is null && IsClockGatedCommandScheduling && !wasRetransmitted
                        && removedCommand.TransmissionStarted
                        && removedCommand.FirstDispatchGeneration == transportGenerationForRecord
                        && transportGenerationForRecord == Volatile.Read(ref transportGeneration)
                        && result.AppliedTick > removedCommand.Command.RequestedTick
                        && (result.Status is CommandStatus.Accepted or CommandStatus.Rescheduled
                            || (result.Status == CommandStatus.Rejected && result.RejectReason == CommandRejectReason.TooLate))) {
                        schedulingLead.ObserveLateAdmission(now, ServerTickRateHz,
                            removedCommand.FirstDispatchLeadTicks, result.AppliedTick - removedCommand.Command.RequestedTick);
                    }
                    if (removedCommand.LateRejection is null && !wasRetransmitted && removedCommand.LastSentMs is { } lastSentMs)
                        commandRoundTripMilliseconds = now - lastSentMs;
                    var retryPending = RetainLateRejectionLocked(removedCommand, result, transportGenerationForRecord, now);
                    (acknowledgedCommands ??= []).Add(ReceiptContext(removedCommand, retryPending));
                }
                else if (RetiredLateContextLocked(result) is { } retiredContext)
                    (acknowledgedCommands ??= []).Add(retiredContext);
                if (commandRoundTripMilliseconds is { } commandRoundTrip
                    && !IsClockGatedCommandScheduling) {
                    // An ACK after retransmission cannot identify which send it times.
                    Volatile.Write(ref roundTripMilliseconds,
                        (roundTripMilliseconds * 0.75) + (commandRoundTrip * 0.25));
                    Volatile.Write(ref retryRoundTripMilliseconds, roundTripMilliseconds);
                }
            }
            if (recorder is not null)
                TryRecordAcknowledgement(recorder, new AuthoritativeClientAcknowledgementTiming(
                    transportGenerationForRecord,
                    result.ClientSequence,
                    now,
                    result.Status,
                    result.RejectReason,
                    result.AppliedTick,
                    trackedPendingCommand,
                    wasRetransmitted,
                    commandRoundTripMilliseconds,
                    receivedStopwatchTimestamp));
        }
        return acknowledgedCommands?.AsReadOnly();
    }

    private Task WriteEnvelopeAsync(Envelope envelope, CancellationToken cancellationToken)
        => WriteEnvelopeAsync(() => envelope, cancellationToken);

    private async Task WriteEnvelopeAsync(
        Func<Envelope?> createEnvelope,
        CancellationToken cancellationToken,
        Action<WriteAttemptTiming>? timingObserver = null)
    {
        await writeLock.WaitAsync(cancellationToken);
        Envelope? envelope = null;
        long? writeStartElapsedMilliseconds = null;
        long? writeEndElapsedMilliseconds = null;
        long? writeStartStopwatchTimestamp = null;
        long? writeEndStopwatchTimestamp = null;
        var writeOutcome = AuthoritativeClientWriteOutcome.Failed;
        try {
            envelope = createEnvelope();
            if (envelope is null)
                return;
            var payload = envelope.ToByteArray();
            if (payload.Length == 0 || payload.Length > AuthoritativeProtocolLimits.MaximumEnvelopeBytes)
                throw new InvalidDataException("The authoritative envelope is outside the allowed size range.");
            var header = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
            var currentStream = stream ?? throw new IOException("The authoritative transport is closed.");
            if (timingObserver is not null) {
                writeStartElapsedMilliseconds = ElapsedMilliseconds;
                writeStartStopwatchTimestamp = Stopwatch.GetTimestamp();
            }
            await currentStream.WriteAsync(header, cancellationToken);
            await currentStream.WriteAsync(payload, cancellationToken);
            await currentStream.FlushAsync(cancellationToken);
            writeOutcome = AuthoritativeClientWriteOutcome.Completed;
        } finally {
            if (timingObserver is not null && writeStartElapsedMilliseconds.HasValue) {
                writeEndElapsedMilliseconds = ElapsedMilliseconds;
                writeEndStopwatchTimestamp = Stopwatch.GetTimestamp();
            }
            if (timingObserver is not null && envelope is not null) {
                try {
                    timingObserver(new WriteAttemptTiming(
                        writeStartElapsedMilliseconds,
                        writeEndElapsedMilliseconds,
                        writeStartStopwatchTimestamp,
                        writeEndStopwatchTimestamp,
                        writeOutcome));
                } catch {
                    // Diagnostics cannot mask a transport or gameplay failure.
                }
            }
            writeLock.Release();
        }
    }

    private async Task<Envelope?> ReadEnvelopeAsync(NetworkStream networkStream, CancellationToken cancellationToken)
    {
        var header = new byte[sizeof(int)];
        if (!await ReadExactlyAsync(networkStream, header, cancellationToken))
            return null;
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > AuthoritativeProtocolLimits.MaximumEnvelopeBytes)
            throw new InvalidDataException("The authoritative envelope length is outside the allowed range.");
        var payload = ArrayPool<byte>.Shared.Rent(length);
        try {
            if (!await ReadExactlyAsync(networkStream, payload.AsMemory(0, length), cancellationToken))
                throw new EndOfStreamException("The authoritative envelope payload was truncated.");
            var metrics = AllocationMetrics;
            var allocated = metrics is null ? 0 : GC.GetAllocatedBytesForCurrentThread();
            var started = metrics is null ? 0 : Stopwatch.GetTimestamp();
            var envelope = Envelope.Parser.ParseFrom(payload, 0, length);
            if (envelope.Snapshot is not null)
                metrics?.DecodedSnapshot(length + sizeof(int), GC.GetAllocatedBytesForCurrentThread() - allocated,
                    Stopwatch.GetTimestamp() - started);
            return envelope;
        } finally { ArrayPool<byte>.Shared.Return(payload); }
    }

    private static async Task<bool> ReadExactlyAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length) {
            var read = await stream.ReadAsync(buffer[offset..], cancellationToken);
            if (read == 0)
                return false;
            offset += read;
        }
        return true;
    }

    private static void TryRecord(
        AuthoritativeClientCommandTimingRecorder? recorder,
        AuthoritativeClientCommandTiming timing)
    {
        if (recorder is null)
            return;
        try {
            recorder.RecordCommand(timing);
        } catch {
            // Diagnostics cannot mask a transport or gameplay failure.
        }
    }

    private static void TryRecordProbeSent(
        AuthoritativeClientCommandTimingRecorder? recorder,
        AuthoritativeClientProbeSentTiming timing)
    {
        if (recorder is null)
            return;
        try {
            recorder.RecordProbeSent(timing);
        } catch {
        }
    }

    private static void TryRecordProbeOutcome(
        AuthoritativeClientCommandTimingRecorder? recorder,
        AuthoritativeClientProbeOutcomeTiming timing)
    {
        if (recorder is null)
            return;
        try {
            recorder.RecordProbeOutcome(timing);
        } catch {
        }
    }

    private static void TryRecordSnapshot(
        AuthoritativeClientCommandTimingRecorder? recorder,
        AuthoritativeClientSnapshotTiming timing)
    {
        if (recorder is null)
            return;
        try {
            recorder.RecordSnapshot(timing);
        } catch {
        }
    }

    private static void TryRecordAcknowledgement(
        AuthoritativeClientCommandTimingRecorder? recorder,
        AuthoritativeClientAcknowledgementTiming timing)
    {
        if (recorder is null)
            return;
        try {
            recorder.RecordAcknowledgement(timing);
        } catch {
        }
    }

    /**
     * A restarted host resumed from its last checkpoint, possibly earlier than the
     * ticks this client already saw. Realtime commands it never received are
     * scheduled again from the restored tick instead of waiting for their old ticks.
     */
    private void RescheduleAfterHostRestartLocked(ulong restoredLastClientSequence, ulong restoredTick)
    {
        foreach (var entry in pending.Values) {
            if (entry.Command.ClientSequence <= restoredLastClientSequence || !entry.ObservedTick.HasValue)
                continue;
            entry.ObservedTick = restoredTick;
            entry.TransmissionStarted = false;
            entry.Retransmitted = false;
        }
    }

    private sealed class PendingCommand(Command command, ulong? observedTick)
    {
        public Command Command { get; set; } = command;
        public bool CoalescedMovement { get; init; }
        public ulong IntentSequence { get; init; }
        public int LateRetryCount { get; init; }
        public AuthoritativeCommandRetryPolicy.Context? RetryContext { get; set; }
        public LateRejection? LateRejection { get; set; }
        public IReadOnlyList<RetiredLateAttempt> RetiredLateAttempts { get; init; } = [];
        public long QueuedElapsedMilliseconds { get; set; }
        public long QueuedStopwatchTimestamp { get; set; }
        public ulong? ObservedTick { get; set; } = observedTick;
        public bool TransmissionStarted { get; set; }
        public bool EverTransmitted { get; set; }
        public bool Retransmitted { get; set; }
        public int DispatchAttempt { get; set; }
        public int FirstDispatchLeadTicks { get; set; }
        public long FirstDispatchGeneration { get; set; }
        public long? LastSentMs { get; set; }
        public long? RetryNotBeforeMs { get; set; }
    }

    private static CommandIntentCapture CaptureCommandIntent(Command command)
    {
        var intentKind = command.IntentCase;
        if (intentKind == Command.IntentOneofCase.AttackRequested)
            return new CommandIntentCapture(
                intentKind,
                false,
                false,
                null,
                null,
                null,
                null,
                command.AttackRequested.QueueDuringMove);
        if (intentKind != Command.IntentOneofCase.MoveRequested)
            return new CommandIntentCapture(intentKind, false, false, null, null, null, null, false);

        var move = command.MoveRequested;
        return move.TargetCell
            ? new CommandIntentCapture(intentKind, true, move.FollowPath,
                move.TargetX, move.TargetY, null, null, false)
            : new CommandIntentCapture(intentKind, false, move.FollowPath,
                null, null, move.DirectionX, move.DirectionY, false);
    }

    private readonly record struct CommandIntentCapture(
        Command.IntentOneofCase IntentKind,
        bool MoveTargetCell,
        bool MoveFollowPath,
        int? MoveTargetX,
        int? MoveTargetY,
        int? MoveDirectionX,
        int? MoveDirectionY,
        bool AttackQueueDuringMove);

    private readonly record struct CommandDispatchCapture(
        ulong ClientSequence,
        long TransportGeneration,
        AuthoritativeClientCommandDispatchKind DispatchKind,
        int Attempt,
        ulong? ObservedTick,
        ulong RequestedTick,
        long FreezeElapsedMilliseconds,
        long FreezeStopwatchTimestamp,
        double MeasuredRoundTripMilliseconds,
        bool TimingCalibrationReady,
        CommandIntentCapture Intent,
        long QueuedElapsedMilliseconds,
        long QueuedStopwatchTimestamp,
        int SchedulingLeadTicks,
        double SchedulingRoundTripMilliseconds,
        bool LocalScheduling);

    private readonly record struct ProbeSentCapture(
        ulong TimingRequestId,
        long TransportGeneration,
        bool RequiresCalibration,
        long SentElapsedMilliseconds,
        long SentStopwatchTimestamp,
        double MeasuredRoundTripMilliseconds,
        bool TimingCalibrationReady);

    private readonly record struct WriteAttemptTiming(
        long? WriteStartElapsedMilliseconds,
        long? WriteEndElapsedMilliseconds,
        long? WriteStartStopwatchTimestamp,
        long? WriteEndStopwatchTimestamp,
        AuthoritativeClientWriteOutcome WriteOutcome);

    private sealed record TimingProbe(
        ulong RequestId,
        long Epoch,
        bool RequiresCalibration,
        bool UsesClockOnlyProbe,
        long SentAtMs,
        long ExpiresAtMs,
        long SentStopwatchTimestamp);
}
