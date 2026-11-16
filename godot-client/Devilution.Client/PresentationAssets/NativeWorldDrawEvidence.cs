using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

public enum NativeWorldDrawKind { Player, Monster, Corpse, Item, Object, Missile, Towner, Portal, PlayerStatus }
public sealed record NativeWorldDrawSummary(long NativeDraws, long PlaceholderDraws, long HelperOverlayDraws);

/** Real draw callbacks latch failures across every staged native family frame, including transient fallbacks. */
public sealed class NativeWorldDrawEvidence
{
    private long nativeDraws, placeholders, helpers;
    private string? failure;
    public void Record(bool nativeScene, uint level, NativeWorldDrawKind kind, bool native, uint entity, ulong tick, string? detail = null)
    {
        if (!nativeScene || level != 0 && !NativeDungeonArtScope.Contains(level)) return;
        if (native) { nativeDraws++; return; }
        placeholders++;
        failure ??= $"Native world placeholder: {kind}, L{level}, entity {entity}, tick {tick}." + (detail is null ? "" : $" {detail}");
    }
    public void RecordHelper(bool nativeScene, uint level, HelperOverlayKind kind, ulong tick)
    {
        if (!nativeScene || level != 0 && !NativeDungeonArtScope.Contains(level)) return;
        helpers++;
        failure ??= $"Non-native helper overlay: {kind}, L{level}, tick {tick}.";
    }
    public void ThrowIfFailed() { if (failure is not null) throw new InvalidOperationException(failure); }
    public NativeWorldDrawSummary Capture() { ThrowIfFailed(); return new(nativeDraws, placeholders, helpers); }
}
