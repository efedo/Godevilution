using Devilution.Client.PresentationAssets;

namespace Devilution.Client;

public partial class Main
{
    internal void VerifyNativeWorldDraws() => world?.VerifyNativeWorldDraws();
    internal NativeWorldDrawSummary? CaptureNativeWorldDraws() => world?.CaptureNativeWorldDraws();
}
