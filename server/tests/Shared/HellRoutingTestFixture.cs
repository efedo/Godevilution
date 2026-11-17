using Devilution.Data;
using Devilution.Diablo;

namespace Devilution.Tests;

/** The existing all-class profile plus archive-free Hell inputs, through production activation. */
internal static class HellRoutingTestFixture
{
    private static readonly Lazy<ComposedContent> Cached = new(() => {
        var packs = CavesRunTestFixture.Content.Manifest.Packs.Concat([HellMetadataTestFixture.RoutingMetadata.ToProfileSidecar()]).ToArray();
        return ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs));
    });
    internal static ComposedContent Content => Cached.Value;
    internal static DiabloContentActivation Activate(uint classId = 0, DiabloGameMode mode = DiabloGameMode.SinglePlayer,
        bool enableHell = true, bool enableCaves = true)
        => new DiabloContentBootstrap(DiabloSimulationFactory.Instance,
            AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1, enableCaves: enableCaves, enableHell: enableHell)
            .ActivateNativeTownClass(Content, classId, 2588, mode);
}
