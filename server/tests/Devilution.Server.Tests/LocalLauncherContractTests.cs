using System.Text.RegularExpressions;
using Devilution.Protocol;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class LocalLauncherContractTests
{
    [Fact]
    public void AuthoredCathedralProfilesHaveNoRootLaunchers()
    {
        var root = FindRepositoryRoot();
        Assert.All(new[] { "run-godot-cathedral-playtest.ps1", "run-godot-cathedral-depths-playtest.ps1",
            "run-godot-cathedral-doors-playtest.ps1" }, removed => Assert.False(File.Exists(Path.Combine(root, removed)), removed));
    }

    [Fact]
    public void NativeAuthoritativeBuildCoversIndependentlyCompiledGameplayObjects()
    {
        var root = FindRepositoryRoot();
        var cmake = File.ReadAllText(Path.Combine(root, "legacy-native/CMakeLists.txt"));
        var configuredTargets = Regex.Match(cmake,
            @"set\(DEVILUTIONX_AUTHORITATIVE_OBJECT_TARGETS\s+(?<targets>[^)]+)\)");
        Assert.True(configuredTargets.Success);
        var configuredTargetNames = Regex.Matches(configuredTargets.Groups["targets"].Value, @"\w+")
            .Select(match => match.Value).ToHashSet(StringComparer.Ordinal);
        var guardedTargets = new List<string>();
        foreach (Match target in Regex.Matches(cmake,
            @"add_devilutionx_object_library\((?<target>\w+)\s+(?<sources>[^)]+)\)")) {
            foreach (Match source in Regex.Matches(target.Groups["sources"].Value, @"[\w/]+\.cpp")) {
                var sourceText = File.ReadAllText(Path.Combine(root, "legacy-native", source.Value));
                if (sourceText.Contains("DEVILUTIONX_ENABLE_SERVER_BACKED_CLIENT", StringComparison.Ordinal)) {
                    guardedTargets.Add(target.Groups["target"].Value);
                    Assert.Contains(target.Groups["target"].Value, configuredTargetNames);
                    break;
                }
            }
        }
        Assert.NotEmpty(guardedTargets);
        Assert.Contains("foreach(authoritative_target libdevilutionx ${DEVILUTIONX_AUTHORITATIVE_OBJECT_TARGETS})", cmake);
        Assert.Contains("target_compile_definitions(${authoritative_target} PRIVATE DEVILUTIONX_ENABLE_SERVER_BACKED_CLIENT)", cmake);
        Assert.Contains("target_sources(${authoritative_target} PRIVATE ${DEVILUTIONX_PROTOCOL_HDRS})", cmake);
        Assert.Contains("target_link_dependencies(${authoritative_target} PRIVATE asio)", cmake);
    }

    [Theory]
    [InlineData(nameof(AuthoritativeProtocolLimits.MinimumNativeRewardOffset), AuthoritativeProtocolLimits.MinimumNativeRewardOffset)]
    [InlineData(nameof(AuthoritativeProtocolLimits.MaximumNativeRewardOffset), AuthoritativeProtocolLimits.MaximumNativeRewardOffset)]
    public void NativeInitialSnapshotRewardLimitsMatchThePublishedContract(string name, int expected)
    {
        var nativeLimits = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "legacy-native/network/authoritative/protocol_limits.hpp"));
        var declaration = Regex.Match(nativeLimits,
            $@"inline constexpr int {Regex.Escape(name)} = (-?\d+);");
        Assert.True(declaration.Success, $"Missing native protocol limit {name}.");
        Assert.Equal(expected, int.Parse(declaration.Groups[1].Value,
            System.Globalization.CultureInfo.InvariantCulture));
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
