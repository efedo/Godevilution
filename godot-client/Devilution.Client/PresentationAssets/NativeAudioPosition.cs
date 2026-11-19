using System.Numerics;

namespace Devilution.Client.PresentationAssets;

public readonly record struct NativeSoundTiles(int ListenerX, int ListenerY, int SourceX, int SourceY);

public readonly record struct NativeAudioPosition(int Pan, int Attenuation)
{
    public const int MaximumPan = 6400;
    public const int CullAttenuation = -6400;
    internal const int SpeechAttenuationMin = -1600;

    /** Native CalculateSoundPosition and Point::ApproxDistance. Coordinates are world tiles. */
    public static bool TryCalculate(NativeSoundTiles tiles, out NativeAudioPosition position)
    {
        var dx = (long)tiles.SourceX - tiles.ListenerX;
        var dy = (long)tiles.SourceY - tiles.ListenerY;
        var min = Math.Min(Math.Abs(dx), Math.Abs(dy));
        var max = Math.Max(Math.Abs(dx), Math.Abs(dy));
        var approx = max * 1007 + min * 441;
        if (max < min * 16) approx -= max * 40;
        var distance = (approx + 512) / 1024;
        var pan = (int)Math.Clamp((dx - dy) * 256, -MaximumPan, MaximumPan);
        var audible = distance < -CullAttenuation / 64;
        position = new NativeAudioPosition(pan, audible ? (int)(-64 * distance) : CullAttenuation);
        return audible;
    }

    /** Native SoundSample's logarithmic attenuation and stereo separation. */
    internal Vector2 Gains()
    {
        var volume = MathF.Pow(10, Attenuation * (10000f / -CullAttenuation) / 3321.9281f);
        var quiet = MathF.Pow(10, -Math.Abs(Pan) / 6000f);
        return new Vector2(volume * (Pan > 0 ? quiet : 1f), volume * (Pan < 0 ? quiet : 1f));
    }
}
