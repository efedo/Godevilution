using Devilution.Tests;
using Xunit;
using static Devilution.Tests.CatalogAssertion;
using static Devilution.Tests.CatalogConformance;

namespace Devilution.Client.Protocol.Tests;

public sealed class CatalogConformanceTests
{
    [Fact]
    public void CatalogsConform()
        => Verify(
            new("NativeAudioCatalog",
            [
                Check(Shape | Ids | References | RoundTrip, () => {
                    using var fixture = new NativeAudioImporterTests();
                    fixture.ImportKeepsStableIdsLoadMasksVariantsDialogueAndSharewareMusicAliases();
                }, "NativeAudioImporterTests.ImportKeepsStableIdsLoadMasksVariantsDialogueAndSharewareMusicAliases"),
            ]),
            new("NativeMonsterCatalog",
            [
                Check(Shape | Ids, NativeMonsterCatalogTests.RejectsWrongIdentityUnknownRepeatedAndOmittedProperties),
            ]),
            new("NativeObjectCatalog",
            [
                Check(Shape | Ids | References, NativeObjectCatalogTests.ParsesCanonicalL1ObjectSourcesAndResolvesEverySourceFrame),
                Check(Shape | Ids | References, NativeObjectCatalogTests.ParsesTheCatacombsFamilyForLevelsFiveToEightWithL2Doors),
            ]),
            new("NativePlayerCatalog",
            [
                Check(Shape | Ids | References, NativePlayerPresentationTests.ParsesPartialCatalogAndBindsItToExactContentHashes),
                Check(References, NativePlayerPresentationTests.ResolvesSameNumericLevelByAdmittedContentHashAndExplicitLocation),
                Check(References, NativePlayerPresentationTests.RefusesMissingDuplicateAndUnallowlistedLevelBindings),
                Check(Shape, NativePlayerPresentationTests.RejectsUnknownPropertiesDuplicateKeysUnsafePathsAndOversizedAtlases),
            ]),
            new("NativeSceneCatalog",
            [
                Check(Shape | Ids | References, NativeSceneCatalogTests.ParsesProfileBoundFamiliesAndResolvesOnlyQualifiedLevels),
                Check(Shape | Ids | References, NativeSceneCatalogTests.ParsesTheOptionalCatacombsFamilyAndResolvesItsBoundLevels),
                Check(Shape | Ids, NativeSceneCatalogTests.RejectsUnknownDuplicateAndUnsafeCatalogProperties),
                Check(Ids | References, NativeSceneCatalogTests.RejectsDuplicateUnlistedOrMalformedContentBindings),
            ]),
            new("NativeSpriteCatalog",
            [
                Check(Shape | Ids | RoundTrip, NativeItemArtTests.ImportsEveryBaseDropAndNativeCursorInAllThreeFamiliesWithSafeRuntimeOnlyAtlases),
                Check(Shape | Ids | RoundTrip, NativeMissileArtTests.ImportsEveryNamedBaseGraphicEveryDirectionAndPhaseWithItsNativeBoundsAndOpaqueCompositing),
            ]),
            new("NativeTownerCatalog",
            [
                Check(Shape | Ids | References | SchemaVersion, NativeTownerCatalogTests.ParsesCanonicalRosterAndFormatFiveTownBindingAndResolvesNativeArtFrames),
                Check(Shape, NativeTownerCatalogTests.RejectsEmptyOversizedMalformedUnknownAndDuplicateCatalogJson),
            ]),
            new("NativeUiCatalog",
            [
                Check(SchemaVersion, () => NativeUiCatalogTests.CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases("schema"),
                    "NativeUiCatalogTests.CatalogRejectsInvalidBindingsBeforeReadingAtlases(\"schema\")"),
                Check(Ids, () => NativeUiCatalogTests.CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases("duplicate sheet"),
                    "NativeUiCatalogTests.CatalogRejectsInvalidBindingsBeforeReadingAtlases(\"duplicate sheet\")"),
                Check(Ids, () => NativeUiCatalogTests.CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases("identity"),
                    "NativeUiCatalogTests.CatalogRejectsInvalidBindingsBeforeReadingAtlases(\"identity\")"),
                Check(Shape, () => NativeUiCatalogTests.CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases("duplicate property"),
                    "NativeUiCatalogTests.CatalogRejectsInvalidBindingsBeforeReadingAtlases(\"duplicate property\")"),
            ]),
            new("PresentationAssetCatalog",
            [
                Check(Shape | Ids | References, PresentationAssetPackTests.ParsesStableBindingsAndResolvesAtlasFrameRegions),
                Check(Shape | Ids, PresentationAssetPackTests.RejectsDuplicateIdsAndDuplicateJsonPropertiesAtomically),
                Check(Shape, PresentationAssetPackTests.RejectsOversizedManifestWithoutActivatingPartialMappings),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("{\"schemaVersion\":2,\"packId\":\"test\",\"assets\":[]}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("{\"schemaVersion\":1,\"packId\":\"TEST\",\"assets\":[]}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("{\"schemaVersion\":1,\"packId\":\"test\",\"assets\":null}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("{\"schemaVersion\":1,\"packId\":\"test\",\"assets\":[null]}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("{\"schemaVersion\":1,\"packId\":\"test\",\"assets\":[],\"extra\":true}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("[]")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidDocumentShapesIndependently("null")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"player\",\"kind\":0,\"path\":\"player.svg\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"player\",\"kind\":\"unknown\",\"path\":\"player.svg\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"player\",\"kind\":\"texture\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"player\",\"kind\":\"texture\",\"path\":\"player.svg\",\"text\":\"Wrong\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"label\",\"kind\":\"localization\",\"path\":\"label.txt\",\"text\":\"Label\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"label\",\"kind\":\"localization\"}")),
                Check(Shape, () => PresentationAssetPackTests.RejectsInvalidAssetShapesIndependently("{\"id\":\"audio\",\"kind\":\"audio\",\"path\":\"audio.ogg\",\"frames\":{}}")),
                Check(SchemaVersion, PresentationAssetPackTests.SchemaOneWithoutActorsPreservesDefaultSelectionBoundary),
            ]));
}
