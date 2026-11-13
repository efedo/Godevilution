namespace Devilution.Diablo;

public sealed partial class AuthoritativeCombatTarget
{
    internal AuthoritativeNativeMonsterPresentationCursor? NativePresentationCursor { get; private set; }
    internal AuthoritativeNativeMonsterDeathPresentation? NativeDeathPresentation { get; private set; }

    internal void SetNativePresentationCursor(AuthoritativeNativeMonsterPresentationCursor? cursor) => NativePresentationCursor = cursor;
    internal void SetNativeDeathPresentation(AuthoritativeNativeMonsterDeathPresentation? cursor) => NativeDeathPresentation = cursor;
    internal void ClearNativePresentationCursor() => NativePresentationCursor = null;
}
