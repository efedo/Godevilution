using System.Diagnostics;
using System.Globalization;
using Xunit;

[assembly: AssemblyFixture(typeof(Devilution.Tests.TempHygieneFixture))]

namespace Devilution.Tests;

public sealed class TempHygieneFixture : IDisposable
{
    private readonly DirectoryInfo directory;
    private readonly HashSet<string> initialEntries;
    private readonly (string Key, string? Value)[] environment =
        new[] { "TMPDIR", "TMP", "TEMP" }.Select(key => (key, Environment.GetEnvironmentVariable(key))).ToArray();

    public TempHygieneFixture()
    {
        // Each test executable and its children have an owned temp directory. A time-based
        // diff of the shared system temp root cannot distinguish concurrent test runs.
        directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"Godevilution-Tests-{Guid.NewGuid():N}-root"));
        try {
            using var process = Process.GetCurrentProcess();
            File.WriteAllText(Path.Combine(directory.FullName, "owner.pid"),
                string.Create(CultureInfo.InvariantCulture, $"{process.Id} {process.StartTime.ToUniversalTime().Ticks}"));
            initialEntries = TempEntries().ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, _) in environment)
                Environment.SetEnvironmentVariable(key, directory.FullName);
        } catch {
            DisposeDirectory();
            throw;
        }
    }

    public void Dispose()
    {
        string[] leftover;
        try {
            leftover = TempEntries().Where(name => !initialEntries.Contains(name)).Order().ToArray();
        } finally {
            DisposeDirectory();
        }
        if (leftover.Length != 0)
            throw new InvalidOperationException("Tests left temporary entries (cleaned by assembly teardown): "
                + string.Join(", ", leftover));
    }

    private IEnumerable<string> TempEntries() => directory.EnumerateFileSystemInfos()
        .Select(entry => entry.Name)
        .Where(name => name.StartsWith("Godevilution", StringComparison.OrdinalIgnoreCase));

    private void DisposeDirectory()
    {
        foreach (var (key, value) in environment)
            Environment.SetEnvironmentVariable(key, value);
        directory.Refresh();
        if (!directory.Exists)
            return;
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException($"Test temp directory was replaced with a link: {directory.FullName}");
        Directory.Delete(directory.FullName, recursive: true);
    }
}
