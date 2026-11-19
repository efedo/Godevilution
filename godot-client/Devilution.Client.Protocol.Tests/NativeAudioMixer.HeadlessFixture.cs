namespace Godot;

// Tests execute the real mixer and WAV reader. Only the engine's output buffer and buses are replaced.
public static class AudioServer
{
    private static readonly List<string> buses = [];
    private static readonly Dictionary<int, bool> muted = [];
    private static readonly object driver = new();
    public static int BusCount => buses.Count;
    public static float GetMixRate() => 22050;
    public static int GetBusIndex(string name) => buses.IndexOf(name);
    public static void AddBus() => buses.Add("");
    public static void SetBusName(int index, string name) => buses[index] = name;
    public static void SetBusVolumeDb(int index, float level) { }
    public static void SetBusMute(int index, bool mute) => muted[index] = mute;
    public static bool IsBusMute(int index) => muted.GetValueOrDefault(index);
    public static void Lock() => Monitor.Enter(driver);
    public static void Unlock() => Monitor.Exit(driver);
}

public class AudioStreamGenerator
{
    public enum AudioStreamGeneratorMixRate { Custom }
    public AudioStreamGeneratorMixRate MixRateMode { get; set; }
    public float MixRate { get; set; }
    public float BufferLength { get; set; }
}

public class AudioStreamGeneratorPlayback : IDisposable
{
    public bool RejectPush { get; set; }
    public int GetFramesAvailable() => 4096;
    public bool PushBuffer(ReadOnlySpan<Vector2> frames) => !RejectPush;
    public void Dispose() { }
}

public class AudioStreamPlayer : Node
{
    public string Bus { get; set; } = "";
    public AudioStreamGenerator? Stream { get; set; }
    public float VolumeDb { get; set; }
    public AudioStreamGeneratorPlayback? Playback { get; private set; }
    public bool Playing => Playback is not null;
    public int Starts { get; private set; }
    public void Play() { Playback = new(); Starts++; }
    public AudioStreamGeneratorPlayback? GetStreamPlayback() => Playback;
    public void Stop() => Playback = null;
}

public static class ProjectSettings
{
    internal static string ResourceRoot { get; set; } = "";
    public static string GlobalizePath(string resource) => Path.Combine(ResourceRoot, resource["res://".Length..]);
}

public static class Mathf
{
    public static float LinearToDb(float gain) => 20 * MathF.Log10(gain);
}
