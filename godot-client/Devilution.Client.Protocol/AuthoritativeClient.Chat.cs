using System.Collections.Concurrent;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/**
 * Multiplayer chat: offered when the host's ServerHello sets supports_chat. Received messages
 * queue outside the snapshot stream and are never part of authoritative state.
 */
public sealed partial class AuthoritativeClient
{
    private const int MaximumQueuedChatMessages = 64;
    private readonly ConcurrentQueue<ChatMessage> chatMessages = new();
    private readonly ConcurrentQueue<ChatSend> chatOutbox = new();
    private volatile bool supportsChat;

    /** True while connected to a host that relays chat. */
    public bool SupportsChat => supportsChat && IsTransportConnected;

    public bool TryReceiveChat(out ChatMessage message) => chatMessages.TryDequeue(out message!);

    /** Queues one message for the next poll; text the host would refuse is not queued. */
    public bool QueueChat(ChatSend send)
    {
        ArgumentNullException.ThrowIfNull(send);
        if (!SupportsChat || ChatLimits.Validate(send.Text) != ChatRejectReason.Unspecified
            || chatOutbox.Count >= MaximumQueuedChatMessages)
            return false;
        chatOutbox.Enqueue(send.Clone());
        return true;
    }

    private async Task SendQueuedChatAsync(CancellationToken cancellationToken)
    {
        while (supportsChat && chatOutbox.TryDequeue(out var send))
            await WriteEnvelopeAsync(new Envelope { ChatSend = send }, cancellationToken);
    }

    private void CaptureChatHello(ServerHello hello)
    {
        supportsChat = hello.SupportsChat;
        supportsPlayerEcho = hello.SupportsPlayerEcho;
    }

    private void ResetChatNegotiation()
    {
        supportsChat = false;
        chatOutbox.Clear();
        ResetPlayerEchoNegotiation();
    }

    private void ObserveChatMessage(ChatMessage message)
    {
        // Chat is best effort: a frame that stops draining keeps only the newest messages.
        chatMessages.Enqueue(message);
        while (chatMessages.Count > MaximumQueuedChatMessages)
            chatMessages.TryDequeue(out _);
    }
}
