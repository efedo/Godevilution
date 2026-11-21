namespace Devilution.Diablo.Tests;

/// <summary>Runs every oracle row and reports the input that produced each failure.</summary>
internal static class NativeOracleCaseTable
{
    internal readonly record struct Case(string Id, Action Compare);

    internal static IEnumerable<Case> Rows<T>(string name, IEnumerable<T> inputs, Action<T> compare)
        => inputs.Select(input => new Case($"{name} {input}", () => compare(input)));

    internal static void Run<T>(IEnumerable<T> inputs, Func<T, string> identify, Action<T> compare)
        => Run(inputs.Select(input => new Case(identify(input), () => compare(input))));

    internal static void Run(IEnumerable<Case> cases)
    {
        var failures = new List<Exception>();
        foreach (var row in cases) {
            try {
                row.Compare();
            } catch (Exception ex) {
                failures.Add(new InvalidOperationException($"Native oracle case {row.Id}.", ex));
            }
        }

        if (failures.Count > 0)
            throw new AggregateException(failures);
    }
}
