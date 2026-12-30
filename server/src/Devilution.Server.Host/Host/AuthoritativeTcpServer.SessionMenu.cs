using System.Security.Cryptography;
using System.Text;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Simulation;
using Devilution.Server.Stores;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    private string? sessionMenuOwner;
    private ClockGatedCommandLane? legacyMenuConnection;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, string> menuConnections = new();
    private bool localOwnerAdmitted;
    public string? GamePassword { get; init; }
    public string? MenuSavePath { get; init; }
    public string? MenuOwnerToken { get; init; }

    /** The host started with a paused clock; the first admitted participant releases it. */
    public bool HoldClockUntilJoin { get; init; }
    public AuthoritativeGameDifficulty MenuDifficulty { get; init; }
    public AuthoritativeMenuHero? MenuHero { get; init; }

    private bool SupportsSessionPause => UseClockGatedCommandScheduling && clock is IPausableAuthoritativeClock
        && handshake.Identity.GameMode == AuthoritativeGameMode.SinglePlayer;

    private bool IsMenuOwner(string sessionId)
        => MenuOwnerToken is { Length: > 0 } token && SessionIdForToken(token) == sessionId;

    private void StartHeldClockAfterAdmission(string sessionId)
    {
        var releases = MenuOwnerToken is { Length: > 0 } ? IsMenuOwner(sessionId) : HoldClockUntilJoin;
        if (localOwnerAdmitted || !releases || clock is not IPausableAuthoritativeClock pausable)
            return;
        localOwnerAdmitted = true;
        pausable.SetPaused(false);
    }

    private ProtocolError? ValidateSessionMenuPeer(ClientHello hello)
    {
        if (hello.ExpectedGameMode != GameMode.Unspecified) {
            var actual = handshake.Identity.GameMode == AuthoritativeGameMode.SinglePlayer
                ? GameMode.SinglePlayer : GameMode.Multiplayer;
            if (hello.ExpectedGameMode != actual)
                return new ProtocolError { Code = ProtocolErrorCode.NotAuthenticated, Detail = "The host is running a different game mode." };
        }
        if (hello.GamePassword.Length > 15 || GamePassword is { Length: > 0 } password
            && !CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(password), Encoding.UTF8.GetBytes(hello.GamePassword)))
            return new ProtocolError { Code = ProtocolErrorCode.NotAuthenticated, Detail = "The game password is incorrect." };
        if (MenuOwnerToken is { Length: > 0 } owner && owner != hello.ResumeToken)
            return new ProtocolError { Code = ProtocolErrorCode.NotAuthenticated, Detail = "This single-player game belongs to its local hero." };
        return null;
    }

    private void ApplySessionMenuHello(ServerHello hello, ClientHello peer, bool verifiedHero = false)
    {
        if (!peer.SupportsSessionMenu) return;
        hello.SupportsMultiplayerHeroHandoff = verifiedHero;
        hello.SupportsLeaveGame = peer.SupportsPersistentSessionMenu
            && (SupportsSessionPause || SupportsMultiplayerHeroSaves || hello.SupportsMultiplayerHeroHandoff);
        if (!SupportsSessionPause) return;
        hello.SupportsSessionPause = true;
        hello.SessionPaused = peer.SupportsPersistentSessionMenu
            && Volatile.Read(ref sessionMenuOwner) == SessionIdForToken(hello.SessionToken);
        hello.SupportsSaveGame = CohortStore is not null && MenuSavePath is not null
            && MenuOwnerToken == peer.ResumeToken;
    }

    private async Task<bool> WriteClockGatedSessionMenuAsync(Stream stream, string sessionId, uint entityId,
        SessionMenuRequest request, ClockGatedCommandLane lane, CancellationToken cancellationToken)
    {
        SessionMenuAck ack;
        using (await EnterCohortAuthorityTurnAsync(cancellationToken, classifyClockedTransportFailure: true)) {
            ack = commandServer.WithSynchronizedState(() => {
                RequireClockedTransportActive(true, cancellationToken);
                RequireCohortHealthy();
                return ApplySessionMenuRequest(sessionId, entityId, request, lane);
            });
        }
        if (!ack.MultiplayerHeroHandoff.IsEmpty)
            ack.MultiplayerHeroHandoff = lane.HeroChannel!.ProtectHandoff(ack.MultiplayerHeroHandoff, ack.RequestId);
        await WriteClockedTransportEnvelopeAsync(stream, new Envelope { SessionMenuAck = ack }, cancellationToken);
        return ack.Accepted && request.Operation == SessionMenuOperation.LeaveGame;
    }

    /** Menu requests share the gameplay authority lock and are ordered behind earlier wire commands. */
    private SessionMenuAck ApplySessionMenuRequest(string sessionId, uint entityId, SessionMenuRequest request, ClockGatedCommandLane lane)
    {
        var ack = new SessionMenuAck { RequestId = request.RequestId };
        string? failure = null;
        if (request.RequestId == 0 || !lane.SupportsSessionMenu) {
            failure = "This connection has no session menu capability.";
        } else if (request.Operation == SessionMenuOperation.LeaveGame && !lane.SupportsPersistentSessionMenu) {
            failure = "This connection has no Leave Game capability.";
        } else if (request.Operation == SessionMenuOperation.LeaveGame && (SupportsMultiplayerHeroSaves
                    || lane.HeroChannel is not null)) {
            failure = TryPackMultiplayerMenuHero(sessionId, ack, lane.HeroWireId);
        } else if (!SupportsSessionPause || MenuOwnerToken is not null && !IsMenuOwner(sessionId)
            || sessionMenuOwner is not null && sessionMenuOwner != sessionId) {
            failure = "Only the active single-player session may control pause and save.";
        } else {
            switch (request.Operation) {
            case SessionMenuOperation.Pause:
                if (sessionMenuOwner is null && menuConnections.Values.Any(connected => connected != sessionId)) {
                    failure = "Only the active single-player session may pause while it is alone.";
                    break;
                }
                ((IPausableAuthoritativeClock)clock).SetPaused(true);
                sessionMenuOwner = sessionId;
                legacyMenuConnection = lane.SupportsPersistentSessionMenu ? null : lane;
                AdvanceCurrentTickCore();
                break;
            case SessionMenuOperation.Resume:
            case SessionMenuOperation.LeaveGame:
                ReleaseSessionMenuOwnerCore(sessionId);
                break;
            case SessionMenuOperation.SaveGame:
                failure = SaveMenuGame(sessionId, entityId);
                break;
            default:
                failure = "Unknown session menu operation.";
                break;
            }
        }
        ack.Accepted = failure is null;
        ack.Detail = failure ?? "";
        ack.Paused = sessionMenuOwner == sessionId;
        ack.EffectiveTick = commandServer.CurrentTick;
        return ack;
    }

    /** Local multiplayer shutdown leaves time for connected winners to collect their signed heroes. */
    public async Task WaitForVictoryHandoffsAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (handshake.Identity.GameMode != AuthoritativeGameMode.Multiplayer || !SupportsMultiplayerHeroSaves)
            return;
        var pending = commandServer.WithSynchronizedState(() => {
            var result = new List<string>();
            foreach (var sessionId in menuConnections.Values.Distinct()) {
                if (!cohortSessionsById.TryGetValue(sessionId, out var session)
                    || session.MenuHero?.HandoffGroupId is null)
                    continue;
                var snapshot = snapshotProvider?.CreateSnapshot(sessionId, session.EntityId, commandServer.CurrentTick);
                if (snapshot is { VictoryTriggered: true, NativeDiabloEndingTick: > 0 }
                    && snapshot.Tick >= snapshot.NativeDiabloEndingTick
                    && snapshot.Players.FirstOrDefault()?.CombatMode == PlayerCombatMode.Quit)
                    result.Add(sessionId);
            }
            return result;
        });
        if (pending.Count == 0) return;

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try {
            while (commandServer.WithSynchronizedState(() => pending.Any(sessionId =>
                       cohortSessionsById.TryGetValue(sessionId, out var session)
                       && (session.MenuHero?.Departed != true || menuConnections.Values.Contains(sessionId))))) {
                await Task.Delay(25, deadline.Token).ConfigureAwait(false);
            }
        } catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) {
            // PackRemainingMultiplayerMenuHeroes still writes local recovery copies at shutdown.
        }
    }

    private string? SaveMenuGame(string sessionId, uint entityId)
    {
        if (sessionMenuOwner != sessionId || CohortStore is null || MenuSavePath is null
            || !IsMenuOwner(sessionId) || commandScheduler?.PendingCommandCount != 0)
            return "Save Game requires a settled, paused single-player session and its local slot.";
        var snapshot = snapshotProvider?.CreateSnapshot(sessionId, entityId, commandServer.CurrentTick);
        var player = snapshot?.Players.FirstOrDefault();
        var completedEnding = snapshot is { VictoryTriggered: true, NativeDiabloEndingTick: > 0 }
            && snapshot.Tick >= snapshot.NativeDiabloEndingTick && player?.DiabloKillLevel > 0;
        if (player is null || !completedEnding
            && (player.Life <= 0 || player.CombatMode == PlayerCombatMode.Death || player.HeldItem is not null))
            return "Save Game requires a living hero and an empty cursor.";
        PublishCohortCore(force: true);
        try {
            AuthoritativeMenuSave.Publish(MenuSavePath, CohortStore, MenuDifficulty);
        } catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException) {
            return $"Could not save the game. {failure.Message}";
        }
        return null;
    }

    /** Pre-Leave-Game peers end their pause by closing the transport. */
    private void ReleaseLegacyMenuPause(ClockGatedCommandLane lane)
    {
        if (!ReferenceEquals(Volatile.Read(ref legacyMenuConnection), lane)) return;
        WithCohortBarrier(() => {
            if (ReferenceEquals(legacyMenuConnection, lane) && sessionMenuOwner is { } owner)
                ReleaseSessionMenuOwnerCore(owner);
        });
    }

    private void ReleaseSessionMenuOwnerCore(string sessionId)
    {
        if (sessionMenuOwner != sessionId) return;
        legacyMenuConnection = null;
        sessionMenuOwner = null;
        ((IPausableAuthoritativeClock)clock).SetPaused(false);
    }
}
