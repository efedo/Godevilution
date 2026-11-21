using Devilution.Data;
using Devilution.Tests;
using Xunit;
using static Devilution.Tests.CatalogAssertion;
using static Devilution.Tests.CatalogConformance;

namespace Devilution.Data.Tests;

public sealed class CatalogConformanceTests
{
    [Fact]
    public void CatalogsConform()
        => Verify(
            new("ContentManifest",
            [
                Check(Ids, ContentRuntimeTests.ContentManifestRejectsDuplicatePackIds),
                Check(RoundTrip, ContentRuntimeTests.ContentManifestHashMatchesNativeGoldenVectors),
                Check(RoundTrip, ContentRuntimeTests.OverlayMetadataChangesIdentityWithoutChangingLegacyGoldenVectors),
                Check(RoundTrip, ContentRuntimeTests.CompatibilityMetadataChangesIdentityButLegacyIdentityRemainsStable),
                Check(References | SchemaVersion, ContentRuntimeTests.ManifestEnforcesDependencyVersionsAndOneSchemaFamily),
                Check(References | SchemaVersion, ContentRuntimeTests.ManifestDirectoryLoaderReadsDependenciesAndOverlayKeys),
            ]),
            new("ContentPack",
            [
                Check(Shape, ContentRuntimeTests.ContentPackDirectoryLoaderUsesStableRelativeTableOrder),
                Check(Shape, ContentRuntimeTests.ContentPackDirectoryLoaderRejectsInvalidUtf8Tables),
                Check(Shape, ContentRuntimeTests.ContentPackDirectoryLoaderRejectsAnEmptyPack),
                Check(Ids, ContentRuntimeTests.ContentPackRejectsCaseInsensitiveTableAndAssetDuplicates),
            ]),
            new("StableContentIdCatalog",
            [
                AcceptsShape("StableContentIdCatalogTests.AcceptsCompleteProductionSchema",
                    () => TsvTable.Parse( "content_ids.tsv", "kind\tsymbol\tnumeric_id\nmonster\tzombie\t1\n"),
                    table => StableContentIdCatalog.ValidateExternalizedProduction(table)),
                RejectsShape("StableContentIdCatalogTests.RejectsPartialProductionSchema",
                    () => TsvTable.Parse( "content_ids.tsv", "numeric_id\tsymbol\n1\tzombie\n"),
                    table => StableContentIdCatalog.ValidateExternalizedProduction(table), "complete ordered schema"),
                Check(Ids, StableContentIdCatalogTests.ResolvesSymbolsAndReverseIdsDeterministically),
                Check(Ids, StableContentIdCatalogTests.AllowsNativeZeroForTheClassNamespace),
                Check(Ids, StableContentIdCatalogTests.AllowsNativeZeroForTheLevelNamespace),
                Check(Ids, StableContentIdCatalogTests.AllowsNativeZeroForTheSetLevelNamespace),
                Check(Ids, StableContentIdCatalogTests.RejectsDuplicateSymbolAndNumericId),
                Check(References, StableContentIdCatalogTests.ValidatesReferencesInAStableNamespace),
                Check(References, StableContentIdCatalogTests.RejectsUnknownReferencesInAStableNamespace),
            ]));
}
