namespace Devilution.Client.PresentationAssets;

internal static class NativeArtLease
{
    internal const string LockName = ".native-art-publication.lock";
    internal const string LeaseName = ".lease";

    // An OS handle is the lease. The empty file can survive a crash without pinning the packs.
    internal static FileStream Open(string generationDirectory)
        => new(Path.Combine(generationDirectory, LeaseName), FileMode.OpenOrCreate, FileAccess.Read, FileShare.Read);

    internal static FileStream LockPublication(string path)
    {
        var wait = System.Diagnostics.Stopwatch.StartNew();
        while (true) {
            try {
                return File.Open(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            } catch (IOException) when (File.Exists(path) && wait.Elapsed < TimeSpan.FromSeconds(30)) {
                Thread.Sleep(25);
            }
        }
    }

    internal static bool IsGeneration(string? name)
    {
        if (name is null || name.Length is not (22 or 55) || !name.StartsWith("setup-", StringComparison.Ordinal))
            return false;
        for (var i = 6; i < name.Length; i++) {
            if (i == 22 ? name[i] != '-' : !char.IsAsciiHexDigitLower(name[i]))
                return false;
        }
        return true;
    }
}
