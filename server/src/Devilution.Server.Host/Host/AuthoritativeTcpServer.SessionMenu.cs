using System.Security.Cryptography;
using System.Text;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Simulation;
using Devilution.Server.Stores;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    private ClockGatedCommandLane? sessionMenuOwner;
    private bool localOwnerAdmitted;
    public string? GamePassword { get; init; }
    public string? MenuSavePath { get; init; }
    public string? MenuOwnerToken { get; init; }
    public AuthoritativeGameDifficulty MenuDifficulty { get; init; }
    public AuthoritativeMenuHero? MenuHero { get; init; }

    private bool SupportsSessionPause => UseClockGatedCommandScheduling && clock is IPausableAuthoritativeClock
        && handshake.Identity.GameMode == AuthoritativeGameMode.SinglePlayer;

    private bool IsMenuOwner(string sessionId)
        => MenuOwnerToken is { Length: > 0 } token && SessionIdForToken(token) == sessionId;

    private void StartLocalMenuClockAfterAdmission(string sessionId)
    {
        if (localOwnerAdmitted || !IsMenuOwner(sessionId) || clock is not IPausableAuthoritativeClock pausable)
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

    private void ApplySessionMenuHello(ServerHello hello, ClientHello peer)
    {
        if (!peer.SupportsSessionMenu || !SupportsSessionPause) return;
        hello.SupportsSessionPause = true;
        hello.SupportsSaveGame = CohortStore is not null && MenuSavePath is not null
            && MenuOwnerToken == peer.ResumeToken;
    }

    private async Task WriteClockGatedSessionMenuAsync(Stream stream, string sessionId, uint entityId,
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
        await WriteClockedTransportEnvelopeAsync(stream, new Envelope { SessionMenuAck = ack }, cancellationToken);
    }

    /** Menu requests share the gameplay authority lock and are ordered behind earlier wire commands. */
    private SessionMenuAck ApplySessionMenuRequest(string sessionId, uint entityId, SessionMenuRequest request, ClockGatedCommandLane lane)
    {
        var ack = new SessionMenuAck { RequestId = request.RequestId };
        string? failure = null;
        if (request.RequestId == 0 || !lane.SupportsSessionMenu || !SupportsSessionPause || clients.Count != 1
            || sessionMenuOwner is not null && !ReferenceEquals(sessionMenuOwner, lane)) {
            failure = "Only the active single-player session may control pause and save.";
        } else {
            switch (request.Operation) {
            case SessionMenuOperation.Pause:
                ((IPausableAuthoritativeClock)clock).SetPaused(true);
                sessionMenuOwner = lane;
                AdvanceCurrentTickCore();
                break;
            case SessionMenuOperation.Resume:
                ReleaseSessionMenuOwnerCore(lane);
                break;
            case SessionMenuOperation.SaveGame:
                failure = SaveMenuGame(sessionId, entityId, lane);
                break;
            default:
                failure = "Unknown session menu operation.";
                break;
            }
        }
        ack.Accepted = failure is null;
        ack.Detail = failure ?? "";
        ack.Paused = ReferenceEquals(sessionMenuOwner, lane);
        ack.EffectiveTick = commandServer.CurrentTick;
        return ack;
    }

    private string? SaveMenuGame(string sessionId, uint entityId, ClockGatedCommandLane lane)
    {
        if (!ReferenceEquals(sessionMenuOwner, lane) || CohortStore is null || MenuSavePath is null
            || !IsMenuOwner(sessionId) || commandScheduler?.PendingCommandCount != 0)
            return "Save Game requires a settled, paused single-player session and its local slot.";
        var snapshot = snapshotProvider?.CreateSnapshot(sessionId, entityId, commandServer.CurrentTick);
        var player = snapshot?.Players.FirstOrDefault();
        if (player is not { Life: > 0 } || player.CombatMode == PlayerCombatMode.Death || player.HeldItem is not null)
            return "Save Game requires a living hero and an empty cursor.";
        PublishCohortCore(force: true);
        try {
            AuthoritativeMenuSave.Publish(MenuSavePath, CohortStore, MenuDifficulty);
        } catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException) {
            return $"Could not save the game. {failure.Message}";
        }
        return null;
    }

    private void ReleaseSessionMenuOwner(ClockGatedCommandLane lane)
    {
        if (ReferenceEquals(Volatile.Read(ref sessionMenuOwner), lane))
            WithCohortBarrier(() => ReleaseSessionMenuOwnerCore(lane));
    }

    private void ReleaseSessionMenuOwnerCore(ClockGatedCommandLane lane)
    {
        if (!ReferenceEquals(sessionMenuOwner, lane)) return;
        sessionMenuOwner = null;
        ((IPausableAuthoritativeClock)clock).SetPaused(false);
    }
}
