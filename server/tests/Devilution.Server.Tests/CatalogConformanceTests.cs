using Devilution.Tests;
using Xunit;
using static Devilution.Tests.CatalogAssertion;
using static Devilution.Tests.CatalogConformance;

namespace Devilution.Server.Tests;

public sealed class CatalogConformanceTests
{
    [Fact]
    public void CatalogsConform()
        => Verify(
            new("AuthoritativeGameHostAdapterCatalog",
            [
                Check(References, AuthoritativeGameHostAdapterCatalogTests.ConfiguredFactorySelectsOneCompatibleFactoryWhenSeveralMatch),
            ]),
            new("AuthoritativePortalCatalog",
            [
                Check(Ids | References, ContentAndGameplayModuleTests.PortalCatalogLoadsStableDefinitionsAndRejectsDuplicateIds),
            ]),
            new("AuthoritativeWorldObjectPresentationCatalog",
            [
                Check(Shape, ContentAndGameplayModuleTests.ProductionObjectPresentationSchemaRejectsIncompleteRows),
                Check(Ids | References, ContentAndGameplayModuleTests.ObjectPresentationCatalogCarriesAuthoredNativeFamilies),
            ]));
}
