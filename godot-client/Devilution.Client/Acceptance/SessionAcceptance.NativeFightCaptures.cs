using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private NativeMonsterFightCaptureEvidence? nativeFightCaptures;
    private Main? nativeFightCaptureMain;
    private string? nativeFightCaptureDirectory;
    private Exception? nativeFightCaptureFailure;

    private void StartNativeFightCaptures(Main main, string directory, uint first, uint last)
    {
        if (!NativeWarriorVisible || !RequiresNativeMonsterArt) return;
        nativeFightCaptures = new(first, last); nativeFightCaptureMain = main; nativeFightCaptureDirectory = directory;
        RenderingServer.FramePostDraw += CaptureNativeFightFrame;
    }

    private void StopNativeFightCaptures()
    {
        if (nativeFightCaptureMain is null) return;
        RenderingServer.FramePostDraw -= CaptureNativeFightFrame;
        nativeFightCaptureMain = null;
    }

    /** Post-draw inspection and image read occur together; waiting for another frame could capture Stand or an empty floor. */
    private void CaptureNativeFightFrame()
    {
        if (nativeFightCaptureFailure is not null || nativeFightCaptureMain is not { } main || nativeFightCaptures is null) return;
        try {
            if (nativeFightCaptures.Select(main.ObservedNativeMonsterDrawing) is not { } request) return;
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(System.IO.Path.Combine(nativeFightCaptureDirectory!, request.File)) == Error.Ok,
                $"Could not save visible native fight capture {request.File}.");
            nativeFightCaptures.Saved(request);
        } catch (Exception exception) {
            nativeFightCaptureFailure = exception;
        }
    }
}
