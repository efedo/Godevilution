using Xunit;

namespace Devilution.Diablo.Tests;

/** Group native comparisons into phase runners while keeping each result attributable to its native case. */
internal static class NativeDungeonCaseRunner
{
    internal static void Run<TCase>(IEnumerable<TCase> cases, Func<TCase, string> caseId, Action<TCase> compare)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var failures = new List<Exception>();
        foreach (var input in cases) {
            var id = caseId(input);
            Assert.True(ids.Add(id), $"Duplicate native case: {id}");
            try {
                compare(input);
                TestContext.Current.TestOutputHelper?.WriteLine($"Native case: {id}");
            } catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException)) {
                failures.Add(new InvalidOperationException($"Native case: {id}", error));
            }
        }
        Assert.NotEmpty(ids);
        if (failures.Count != 0)
            throw new AggregateException("Native dungeon comparisons failed.", failures);
    }

    internal static void RunCathedralPopulation(Action<int, uint, string> compare)
        => Run(CathedralCases(Enumerable.Range(1, 4), [2588U, 743271966U]),
            row => $"L{row.Depth}/{row.Seed}/{row.Entry}",
            row => compare(row.Depth, row.Seed, row.Entry));

    internal static IEnumerable<(int Depth, uint Seed, string Entry)> CathedralCases(
        IEnumerable<int> depths, IEnumerable<uint> seeds)
        => from depth in depths
           from seed in seeds
           from entry in new[] { "main", "previous" }
           select (depth, seed, entry);
}
