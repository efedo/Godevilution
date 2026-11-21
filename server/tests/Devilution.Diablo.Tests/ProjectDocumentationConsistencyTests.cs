using System.Text.Json;
using System.Text.RegularExpressions;
using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class ProjectDocumentationConsistencyTests
{
    [Fact]
    public void ActiveDocumentationLinksAndPublishedInventoriesResolve()
    {
        var root = FindRepositoryRoot();
        string[] documents = [
            "README.md", "docs/README.md", "docs/CHANGELOG.md", "docs/migration-status.md",
            "docs/work-plan.md", "docs/completion-plan.md", "docs/csharp-authoritative-server-migration.md",
            "docs/replay-fixtures.md", "docs/ai/msvc-build.md", "docs/ai/godot-build.md", "protocol/README.md",
            "server/content/README.md", "server/src/Devilution.Diablo/README.md", "server/src/Devilution.Engine/README.md",
        ];

        Assert.Multiple(
            () => Assert.All(documents, document => CheckLocalLinkTargets(root, document)),
            () => Assert.All(new[] { "base", "hellfire" }, pack => CheckContentSchema(root, pack)),
            () => CheckReplayInventory(root));
    }

    private static void CheckLocalLinkTargets(string root, string document)
    {
        var source = Path.Combine(root, document);
        var destinations = Regex.Matches(File.ReadAllText(source), @"\]\((?:<(?<target>[^>]+)>|(?<target>[^\s)]+))\)")
            .Select(match => match.Groups["target"].Value)
            .Where(target => !target.StartsWith("//", StringComparison.Ordinal) && !Uri.TryCreate(target, UriKind.Absolute, out _))
            .Select(target => Uri.UnescapeDataString(target.Split('#', 2)[0]))
            .Where(target => target.Length > 0 && !target.Split('/').Contains(".local", StringComparer.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        Assert.All(destinations, target => {
            var path = Path.GetFullPath(target, Path.GetDirectoryName(source)!);
            Assert.True(Path.Exists(path), $"{document} links to missing file or directory '{target}'.");
        });

        if (document == "README.md")
            Assert.Contains("docs/migration-status.md", destinations);
        if (document == "docs/README.md")
            Assert.Subset(destinations, new HashSet<string>([
                "migration-status.md", "feature-gap-inventory.md", "completion-plan.md",
                "CHANGELOG.md", "test-history.md",
            ], StringComparer.Ordinal));
    }

    private static void CheckContentSchema(string root, string pack)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(root, "server", "content", pack, "content-pack.json")));
        var schema = manifest.RootElement.GetProperty("schema");
        Assert.Equal(DiabloContentSchema.Current.Id, schema.GetProperty("id").GetString());
        Assert.Equal(DiabloContentSchema.Current.Version.ToString(), schema.GetProperty("version").GetString());
    }

    private static void CheckReplayInventory(string root)
    {
        var replayRoot = Path.Combine(root, "test", "fixtures", "replay");
        var manifest = File.ReadAllLines(Path.Combine(root, "test", "fixtures", "replay-manifest.tsv"));
        Assert.Equal("fixture\tnative\tmanaged", manifest[0]);
        var registered = manifest.Skip(1).Select(line => line.Split('\t')).ToArray();
        Assert.All(registered, row => {
            Assert.Equal(3, row.Length);
            Assert.All(row, field => Assert.False(string.IsNullOrWhiteSpace(field)));
        });
        var fixtures = Directory.EnumerateFiles(replayRoot, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(replayRoot, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal);
        Assert.Equal(fixtures, registered.Select(row => row[0]).Order(StringComparer.Ordinal));
    }

    private static string FindRepositoryRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable(
            "GODEVILUTION_REPOSITORY_ROOT");
        var searchRoots = string.IsNullOrWhiteSpace(configuredRoot)
            ? new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }
            : new[] {
                configuredRoot!,
                Directory.GetCurrentDirectory(),
                AppContext.BaseDirectory,
            };
        foreach (var start in searchRoots) {
            for (var directory = new DirectoryInfo(start);
                 directory is not null;
                 directory = directory.Parent) {
                if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                    return directory.FullName;
            }
        }
        throw new DirectoryNotFoundException(
            "Could not locate the Godevilution repository root.");
    }
}
