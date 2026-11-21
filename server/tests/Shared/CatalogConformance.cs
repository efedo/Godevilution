using System.Runtime.CompilerServices;
using Xunit;

namespace Devilution.Tests;

[Flags]
internal enum CatalogAssertion
{
    Shape = 1,
    Ids = 2,
    References = 4,
    RoundTrip = 8,
    SchemaVersion = 16,
}

internal sealed record CatalogCheck(CatalogAssertion Kind, string Row, Action Verify);
internal sealed record CatalogCases(string Catalog, CatalogCheck[] Checks);

internal static class CatalogConformance
{
    internal static CatalogCheck Check(CatalogAssertion kind, Action verify,
        [CallerArgumentExpression(nameof(verify))] string row = "")
        => new(kind, row, verify);

    internal static CatalogCheck AcceptsShape<TTable>(string row, Func<TTable> read, Action<TTable> validate)
        => new(CatalogAssertion.Shape, row, () => validate(read()));

    internal static CatalogCheck RejectsShape<TTable>(string row, Func<TTable> read, Action<TTable> validate, string diagnostic)
        => new(CatalogAssertion.Shape, row, () => {
            var table = read();
            var exception = Assert.Throws<InvalidDataException>(() => validate(table));
            Assert.Contains(diagnostic, exception.Message, StringComparison.Ordinal);
        });

    internal static void Verify(params CatalogCases[] catalogs)
    {
        var failures = new List<Exception>();
        var rows = new HashSet<(string Catalog, string Row)>();
        Assert.NotEmpty(catalogs);
        foreach (var catalog in catalogs) {
            Assert.NotEmpty(catalog.Checks);
            foreach (var check in catalog.Checks) {
                var identity = $"{catalog.Catalog} | {check.Kind} | {check.Row}";
                Assert.True(rows.Add((catalog.Catalog, check.Row)), $"Duplicate catalog check: {identity}");
                try {
                    check.Verify();
                    TestContext.Current.TestOutputHelper?.WriteLine($"Catalog check: {identity}");
                } catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException)) {
                    failures.Add(new InvalidOperationException($"Catalog check: {identity}", error));
                }
            }
        }

        if (failures.Count != 0)
            throw new AggregateException("Catalog conformance failed.", failures);
    }
}
