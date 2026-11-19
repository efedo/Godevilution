using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeMusicScene(int? Level, GameMode Mode, bool Transition, bool Paused,
    bool Movie, bool Focused, bool MuteOnFocusLoss, int? DestinationLevel = null)
{
    public bool CrossFamilyLoad => DestinationLevel is { } destination && ChangesFamily(Level, destination);
    public NativeMusicTrack? Track => Movie || Transition || CrossFamilyLoad ? null : TrackFor(Level);

    public static bool ChangesFamily(int? source, int destination) => TrackFor(source) != TrackFor(destination);

    private static NativeMusicTrack? TrackFor(int? level) => level switch {
        null => NativeMusicTrack.Intro,
        0 => NativeMusicTrack.Town,
        >= 1 and <= 4 => NativeMusicTrack.Cathedral,
        >= 5 and <= 8 => NativeMusicTrack.Catacombs,
        >= 9 and <= 12 => NativeMusicTrack.Caves,
        >= 13 and <= 16 => NativeMusicTrack.Hell,
        _ => null,
    };

    public bool FocusMuted => MuteOnFocusLoss && !Focused && (Level is null || Movie || Mode == GameMode.SinglePlayer);
    public bool QuietWorld => Movie || FocusMuted || (Paused && Mode == GameMode.SinglePlayer);
}

/** One stream at a time. Returning to the current track during its fade preserves the cursor. */
internal sealed class NativeMusicTransition
{
    public const double FadeSeconds = 0.16;
    public NativeMusicTrack? Target { get; private set; }
    public NativeMusicTrack? Current { get; private set; }
    public float Gain { get; private set; }

    public void Request(NativeMusicTrack? target) => Target = target;
    public void Silence() { Current = null; Gain = 0; }
    public void StartImmediately(NativeMusicTrack track) { Target = Current = track; Gain = 1; }

    public void Advance(double delta)
    {
        var step = (float)(Math.Max(0, delta) / FadeSeconds);
        if (Current is { } && Current != Target) {
            Gain = Math.Max(0, Gain - step);
            if (Gain > 0) return;
            Current = null;
            return;
        }
        Current = Target;
        Gain = Current is null ? 0 : Math.Min(1, Gain + step);
    }
}
