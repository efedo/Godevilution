using System.Reflection;
using System.Text.Json;
using Devilution.Server.Replay;
using Xunit;

namespace Devilution.Server.Tests;

[AttributeUsage(AttributeTargets.Method)]
internal sealed class ReplayCheckAttribute : Attribute;

internal sealed record ReplayCheckInput(string FileName, string Json, ReplayFixture Fixture);

public sealed class ReplayManifestTests
{
    [Fact]
    public void RunsManagedExpectationsForEveryFixture()
    {
        var fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var replayDirectory = Path.Combine(fixtureDirectory, "replay");
        var fixtures = Directory.EnumerateFiles(replayDirectory, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(replayDirectory, path).Replace('\\', '/'))
            .ToHashSet(StringComparer.Ordinal);
        var checks = new[] { typeof(ReplayFixtureTests), typeof(BaseContentReplayTests) }
            .SelectMany(type => type.GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
            .Where(method => method.IsDefined(typeof(ReplayCheckAttribute)))
            .ToDictionary(method => method.Name, StringComparer.Ordinal);
        var usedChecks = new HashSet<string>(StringComparer.Ordinal);
        var lines = File.ReadAllLines(Path.Combine(fixtureDirectory, "replay-manifest.tsv"));
        Assert.NotEmpty(lines);
        Assert.Equal("fixture\tnative\tmanaged", lines[0]);

        var failures = new List<Exception>();
        foreach (var line in lines.Skip(1)) {
            var fields = line.Split('\t');
            if (fields.Length != 3 || Array.Exists(fields, string.IsNullOrEmpty)) {
                failures.Add(new InvalidDataException($"Invalid replay manifest row '{line}'."));
                continue;
            }

            var path = fields[0];
            if (!fixtures.Remove(path)) {
                failures.Add(new InvalidDataException($"Missing or repeated replay fixture '{path}'."));
                continue;
            }

            ReplayCheckInput input;
            try {
                var json = File.ReadAllText(Path.Combine(replayDirectory, path));
                input = new ReplayCheckInput(Path.GetFileName(path), json, ReplayFixtureLoader.Load(json));
            } catch (Exception ex) {
                failures.Add(new InvalidDataException($"Could not load replay fixture '{path}'.", ex));
                continue;
            }

            foreach (var check in fields[2].Split(';')) {
                try {
                    var arguments = check.Split('|');
                    var method = checks[arguments[0]];
                    usedChecks.Add(method.Name);
                    RunCheck(method, arguments, input);
                } catch (Exception ex) {
                    var cause = ex is TargetInvocationException invocation ? invocation.InnerException ?? ex : ex;
                    failures.Add(new InvalidOperationException($"Replay fixture '{path}', check '{check}'.", cause));
                }
            }
        }

        foreach (var path in fixtures.Order(StringComparer.Ordinal))
            failures.Add(new InvalidDataException($"Unregistered replay fixture '{path}'."));
        foreach (var check in checks.Keys.Except(usedChecks).Order(StringComparer.Ordinal))
            failures.Add(new InvalidDataException($"Unregistered managed replay check '{check}'."));
        if (failures.Count > 0)
            throw new AggregateException("Managed replay manifest failures.", failures);
    }

    private static void RunCheck(MethodInfo method, string[] fields, ReplayCheckInput input)
    {
        var parameters = method.GetParameters();
        Assert.Equal(parameters.Length, fields.Length);
        Assert.NotEmpty(parameters);
        var values = new object?[parameters.Length];
        values[0] = parameters[0].ParameterType == typeof(ReplayFixture) ? input.Fixture : input;
        for (var index = 1; index < parameters.Length; index++) {
            var type = parameters[index].ParameterType;
            values[index] = type.IsEnum
                ? Enum.Parse(type, fields[index])
                : JsonSerializer.Deserialize(fields[index], type);
        }

        method.Invoke(null, values);
    }
}
