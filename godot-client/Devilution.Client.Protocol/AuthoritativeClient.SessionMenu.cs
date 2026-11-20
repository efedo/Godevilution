using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed partial class AuthoritativeClient
{
    private readonly object sessionMenuGate = new();
    private ulong nextMenuRequest, pendingMenuRequest;
    private TaskCompletionSource<SessionMenuAck>? menuCompletion;

    public bool CanPauseSession { get; private set; }
    public bool CanSaveGame { get; private set; }
    public bool CanLeaveGame { get; private set; }
    public bool CanHandOffMultiplayerHero { get; private set; }
    public bool SessionPaused { get; private set; }
    public bool SessionMenuRequestPending
    {
        get { lock (sessionMenuGate) return menuCompletion is not null; }
    }

    public async Task<SessionMenuAck> RequestSessionMenuAsync(SessionMenuOperation operation, CancellationToken cancellationToken = default)
    {
        var completion = new TaskCompletionSource<SessionMenuAck>(TaskCreationOptions.RunContinuationsAsynchronously);
        ulong requestId;
        lock (sessionMenuGate) {
            var allowed = operation switch {
                SessionMenuOperation.Pause or SessionMenuOperation.Resume => CanPauseSession,
                SessionMenuOperation.SaveGame => CanSaveGame,
                SessionMenuOperation.LeaveGame => CanLeaveGame,
                _ => false,
            };
            if (!IsConnected || !allowed || menuCompletion is not null)
                throw new InvalidOperationException("The session menu operation is unavailable.");
            pendingMenuRequest = requestId = checked(++nextMenuRequest);
            menuCompletion = completion;
        }
        try {
            if (operation == SessionMenuOperation.Pause) {
                // The game menu has stopped collecting input. Settle commands already
                // queued locally before freezing the server or they could arrive paused.
                while (!completion.Task.IsCompleted && PendingCommandCount > 0) {
                    await PollAsync(cancellationToken).ConfigureAwait(false);
                    if (PendingCommandCount > 0)
                        await Task.Delay(10, cancellationToken).ConfigureAwait(false);
                }
            }
            await WriteEnvelopeAsync(() => completion.Task.IsCompleted ? null : new Envelope {
                SessionMenuRequest = new SessionMenuRequest { RequestId = requestId, Operation = operation },
            }, cancellationToken).ConfigureAwait(false);
        } catch {
            lock (sessionMenuGate) {
                if (ReferenceEquals(menuCompletion, completion)) menuCompletion = null;
            }
            throw;
        }
        // A sent request may still complete after caller cancellation. Keep its
        // correlation so the authority's actual pause state is observed.
        return await completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    private void CaptureSessionMenuHello(ServerHello hello)
    {
        lock (sessionMenuGate) {
            CanPauseSession = hello.GameMode == GameMode.SinglePlayer && hello.SupportsSessionPause;
            CanSaveGame = CanPauseSession && hello.SupportsSaveGame;
            CanLeaveGame = hello.SupportsLeaveGame;
            CanHandOffMultiplayerHero = VerifiedMultiplayerHeroGroupId is not null && hello.SupportsMultiplayerHeroHandoff;
            SessionPaused = CanPauseSession && hello.SessionPaused;
        }
    }

    private void ResetSessionMenuNegotiation()
    {
        lock (sessionMenuGate) {
            CanPauseSession = CanSaveGame = CanLeaveGame = CanHandOffMultiplayerHero = SessionPaused = false;
            VerifiedMultiplayerHeroGroupId = null;
            AdmittedRosterHandoff = null;
            menuCompletion?.TrySetException(new IOException("The connection ended during the session menu operation."));
            menuCompletion = null;
        }
    }

    private void ObserveSessionMenuAck(SessionMenuAck ack)
    {
        lock (sessionMenuGate) {
            if (menuCompletion is null || ack.RequestId != pendingMenuRequest) return;
            if (!ack.MultiplayerHeroHandoff.IsEmpty) {
                if (heroChannel is null)
                    ack.MultiplayerHeroHandoff = Google.Protobuf.ByteString.Empty;
                else
                    ack.MultiplayerHeroHandoff = heroChannel.ReadHandoff(ack.MultiplayerHeroHandoff, ack.RequestId);
            }
            SessionPaused = ack.Paused;
            if (IsClockGatedCommandScheduling) commandClock.ObserveSchedulingClock(ack.EffectiveTick);
            menuCompletion.TrySetResult(ack);
            menuCompletion = null;
        }
    }
}
