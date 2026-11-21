using Devilution.Data;
using Devilution.Diablo;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeItemCursorCatalogTests
{
    internal static void LoadsCursorGraphicDefinitionsAfterValidation()
    {
        var catalog = AuthoritativeItemCursorCatalog.LoadTsv(
            "item_cursor_graphics.tsv",
            "symbol\tnative_cursor_graphic\nSHORT_SWORD\t64\n");

        Assert.Equal(64, catalog.Resolve("short_sword"));
    }
}
