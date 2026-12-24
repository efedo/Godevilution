using System.Globalization;
using System.Text;
using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/**
 * Multiplayer chat limits shared by the host relay and the client talk panel. Native
 * TalkMessage holds MAX_SEND_STR_LEN (80) bytes including its terminator.
 */
public static class ChatLimits
{
    public const int MaximumUtf8Bytes = 79;

    /** Token bucket per sending connection: a burst, then one message per refill interval. */
    public const int RateBurst = 5;
    public const long RateRefillMilliseconds = 1000;

    /** None for text the host relays; otherwise why it refuses it. */
    public static ChatRejectReason Validate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return ChatRejectReason.InvalidText;
        for (var i = 0; i < text.Length; i++) {
            var c = text[i];
            if (char.IsHighSurrogate(c)) {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                    return ChatRejectReason.InvalidText;
                i++;
                continue;
            }
            // Lone surrogates, U+FFFD from undecodable UTF-8, control, format (bidi) and U+2028/U+2029 separators.
            if (char.IsLowSurrogate(c) || c == '\uFFFD' || char.IsControl(c)
                || CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator)
                return ChatRejectReason.InvalidText;
        }
        return Encoding.UTF8.GetByteCount(text) > MaximumUtf8Bytes
            ? ChatRejectReason.TooLong
            : ChatRejectReason.Unspecified;
    }
}

/** Per-connection token bucket; the caller serializes access. */
public sealed class ChatRateLimiter(long nowMilliseconds)
{
    private double tokens = ChatLimits.RateBurst;
    private long refilledAt = nowMilliseconds;

    public bool TryTake(long nowMilliseconds)
    {
        if (nowMilliseconds > refilledAt) {
            tokens = Math.Min(ChatLimits.RateBurst,
                tokens + (nowMilliseconds - refilledAt) / (double)ChatLimits.RateRefillMilliseconds);
            refilledAt = nowMilliseconds;
        }
        if (tokens < 1)
            return false;
        tokens--;
        return true;
    }
}
