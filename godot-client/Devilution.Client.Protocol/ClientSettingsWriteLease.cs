namespace Devilution.Client.Protocol;

/** Serializes the short read/merge/replace operation across windows sharing settings.cfg. */
public sealed class ClientSettingsWriteLease : IDisposable
{
    private readonly FileStream stream;
    private ClientSettingsWriteLease(FileStream stream) => this.stream = stream;

    public static ClientSettingsWriteLease? Acquire(string settingsPath, TimeSpan maxWait)
    {
        var lockPath = settingsPath + ".lock";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(lockPath))!);
        var deadline = System.Diagnostics.Stopwatch.StartNew();
        while (true) {
            try {
                return new(new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None));
            } catch (IOException error) when (IsSharingViolation(error)) {
                if (deadline.Elapsed >= maxWait) return null;
                Thread.Sleep(10);
            }
        }
    }

    private static bool IsSharingViolation(IOException error)
        // Win32 ERROR_SHARING_VIOLATION, ERROR_LOCK_VIOLATION, and EAGAIN from flock.
        => (error.HResult & 0xffff) is 32 or 33 or 11;

    public void Dispose() => stream.Dispose();
}
