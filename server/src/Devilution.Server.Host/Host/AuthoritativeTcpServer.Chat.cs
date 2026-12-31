using System.Collections.Concurrent;
using System.Threading.Channels;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Server.Host;

/**
 * Multiplayer chat relay (native CMD_STRING). The host relays text between connections that
 * negotiated chat and never passes it to the simulation, so chat is absent from saves, command
 * logs, replays and state hashes. The sender is the connection's entity, text is validated by
 * ChatLimits, each connection is rate limited, and delivery is best effort: a recipient whose
 * response queue is full misses the message.
 */
public sealed partial class AuthoritativeTcpServer
{
    private readonly ConcurrentDictionary<object, ChatParticipant> chatParticipants = new();

    /** Chat rides the clock-gated pipeline and, as natively, only multiplayer games. */
    public bool SupportsChat => UseClockGatedCommandScheduling
        && handshake.Identity.GameMode != AuthoritativeGameMode.SinglePlayer;

    /** Millisecond clock for the chat rate limit; tests replace it. */
    public Func<long> ChatClockMilliseconds { get; init; } = () => Environment.TickCount64;

    private void ApplyChatHello(ServerHello serverHello, ClientHello clientHello)
    {
        serverHello.SupportsChat = clientHello.SupportsChat && SupportsChat;
        serverHello.SupportsPlayerEcho = serverHello.SupportsChat && clientHello.SupportsPlayerEcho;
    }

    private void RegisterChatParticipant(object lane, uint entityId, ChannelWriter<ClockGatedResponseWork> writer, bool supportsEcho)
    {
        var now = ChatClockMilliseconds();
        chatParticipants[lane] = new(entityId, writer, new ChatRateLimiter(now), supportsEcho, new ChatRateLimiter(now));
    }

    private void UnregisterChatParticipant(object lane) => chatParticipants.TryRemove(lane, out _);

    /** Validates and fans out one ChatSend from `lane`. */
    private void RelayChat(object lane, ChatSend send)
    {
        if (!chatParticipants.TryGetValue(lane, out var sender))
            return;
        var reason = ChatLimits.Validate(send.Text);
        if (reason == ChatRejectReason.Unspecified) {
            lock (sender.Limiter) {
                if (!sender.Limiter.TryTake(ChatClockMilliseconds()))
                    reason = ChatRejectReason.RateLimited;
            }
        }
        if (reason != ChatRejectReason.Unspecified) {
            sender.Writer.TryWrite(ClockGatedResponseWork.Chat(new ChatMessage {
                SenderEntityId = sender.EntityId,
                RejectReason = reason,
            }));
            return;
        }
        var message = new ChatMessage { SenderEntityId = sender.EntityId, Text = send.Text };
        var recipients = send.Broadcast ? null : send.RecipientEntityIds.ToHashSet();
        foreach (var participant in chatParticipants.Values) {
            if (participant.EntityId == sender.EntityId || recipients is null || recipients.Contains(participant.EntityId))
                participant.Writer.TryWrite(ClockGatedResponseWork.Chat(message));
        }
    }

    private bool AcceptsPlayerEcho(object lane) => chatParticipants.TryGetValue(lane, out var sender) && sender.SupportsEcho;

    /**
     * Passes one echo request or reply to the named player, with the sender as its origin. Requests are rate limited.
     * A reply is only relayed to the player whose request is outstanding on the replying connection, and only once.
     */
    private void RelayPlayerEcho(object lane, PlayerEcho echo)
    {
        if (!chatParticipants.TryGetValue(lane, out var sender) || echo.PlayerEntityId == sender.EntityId
            || chatParticipants.Values.FirstOrDefault(value => value.EntityId == echo.PlayerEntityId && value.SupportsEcho) is not { } target)
            return;
        if (echo.Reply) {
            if (!sender.EchoRequests.TryRemove(new(target.EntityId, echo.RequestId)))
                return;
        } else {
            lock (sender.EchoLimiter) {
                if (!sender.EchoLimiter.TryTake(ChatClockMilliseconds()))
                    return;
            }
            // Only the newest request of each player can be answered.
            target.EchoRequests[sender.EntityId] = echo.RequestId;
        }
        target.Writer.TryWrite(ClockGatedResponseWork.Echo(new PlayerEcho {
            RequestId = echo.RequestId, PlayerEntityId = sender.EntityId, Reply = echo.Reply,
        }));
    }

    private sealed record ChatParticipant(
        uint EntityId, ChannelWriter<ClockGatedResponseWork> Writer, ChatRateLimiter Limiter, bool SupportsEcho, ChatRateLimiter EchoLimiter)
    {
        /** The unanswered request per asking player. */
        public ConcurrentDictionary<uint, ulong> EchoRequests { get; } = new();
    }
}
