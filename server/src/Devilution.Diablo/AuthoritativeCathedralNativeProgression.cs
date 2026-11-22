using Devilution.Domain;
using System.Security.Cryptography;
using System.Text.Json;

namespace Devilution.Diablo;

/** The actual hero and run history sampled once before an unvisited floor is generated. */
public sealed record DiabloNativeFloorEntry(
    uint LevelId,
    AuthoritativeCathedralFreshLevelHeroContext Hero,
    IReadOnlyList<int> InitialUniqueItemFlags,
    string GenerationFingerprint)
{
    /** Catacombs only: the entering participant's life, an input of the native ready phase. */
    public int? CatacombsLifeQ6 { get; init; }
    internal int? CurrentLifeQ6 { get => CatacombsLifeQ6; init => CatacombsLifeQ6 = value; }

    /** L5 only: TownWarpDown when the floor was first entered by the Town warp; null is Main. */
    public AuthoritativeCatacombsEntry? CatacombsEntry { get; init; }
    internal AuthoritativeCatacombsEntry? DungeonEntry { get => CatacombsEntry; init => CatacombsEntry = value; }
}

/** Explicit depth-run definition; all mutable owners remain local to a simulation. */
internal sealed class AuthoritativeCathedralNativeProgression
{
    private readonly Func<DiabloNativeFloorEntry, AuthoritativeCathedralNativePopulationBuild> build;
    private readonly IReadOnlyDictionary<NativeDungeonFamily, AuthoritativeNativeDungeonFamilyPipeline> families;
    private readonly AuthoritativePlayerAnimationCatalog animations;
    private readonly IReadOnlyDictionary<uint, AuthoritativeCathedralDoorDefinition>? doors;
    internal AuthoritativeCathedralNativeProgression(string fingerprint,
        AuthoritativePlayerAnimationCatalog animations,
        Func<DiabloNativeFloorEntry, AuthoritativeCathedralNativePopulationBuild> build,
        int maximumDepth = 2,
        int cohortFormatVersion = DiabloCohortState.NativeProgressionFormatVersion,
        IEnumerable<AuthoritativeCathedralDoorDefinition>? doors = null,
        Func<DiabloNativeFloorEntry, AuthoritativeCatacombsNativePopulationBuild>? buildCatacombs = null,
        IReadOnlyList<AuthoritativeNativeDungeonFamilyPipeline>? dungeonFamilies = null)
    {
        if (!AuthoritativeNativeMonsterInitialization.IsFingerprint(fingerprint))
            throw new InvalidDataException("Native progression requires its complete validated run identity.");
        if (buildCatacombs is not null && dungeonFamilies is not null)
            throw new InvalidDataException("A family pipeline may be supplied only once.");
        var installed = dungeonFamilies ?? (buildCatacombs is null ? [] : new[] {
            new AuthoritativeNativeDungeonFamilyPipeline(NativeDungeonFamilies.Catacombs, entry => buildCatacombs(entry).AsDungeonFloor()),
        });
        var previous = NativeDungeonFamilies.Cathedral;
        foreach (var pipeline in installed) {
            var descriptor = pipeline.Descriptor;
            if (!AuthoritativeNativeDungeonFamilyContext.HasPopulation(descriptor) || descriptor.PreviousFamily != previous.Family || descriptor.FirstDepth != previous.LastDepth + 1)
                throw new InvalidDataException("Native family pipelines must form an available, ordered, contiguous dungeon chain.");
            previous = descriptor;
        }
        families = installed.ToDictionary(pipeline => pipeline.Descriptor.Family);
        var isLegacyProgression = maximumDepth == 2
            && cohortFormatVersion == DiabloCohortState.NativeProgressionFormatVersion
            && doors is null;
        var isDepthProgression = maximumDepth == AuthoritativeCathedralDepthGenerator.MaximumSupportedDepth
            && cohortFormatVersion is DiabloCohortState.NativeDepthProgressionFormatVersion or DiabloCohortState.NativeTownProgressionFormatVersion
            && doors is not null;
        // Batch 2.2a: the Town run continues below L4 into the Catacombs.
        var isCatacombsProgression = maximumDepth == previous.LastDepth && installed.Count > 0
            && cohortFormatVersion == DiabloCohortState.NativeCatacombsProgressionFormatVersion
            && doors is not null && installed.Count > 0;
        if (!isLegacyProgression && !isDepthProgression && !isCatacombsProgression
            || installed.Count > 0 && !isCatacombsProgression)
            throw new InvalidDataException("Native progression requires a supported depth and cohort format.");
        Fingerprint = fingerprint;
        this.animations = animations;
        this.build = build;
        MaximumDepth = maximumDepth;
        CohortFormatVersion = cohortFormatVersion;
        if (!isLegacyProgression) {
            if (doors is null)
                throw new InvalidDataException("Native depth progression requires its complete ordered door mappings.");
            var cathedralDepth = Math.Min(maximumDepth, AuthoritativeCathedralDepthGenerator.MaximumSupportedDepth);
            var definitions = doors.ToArray();
            if (definitions.Length != cathedralDepth
                || !definitions.Select(value => value.LevelId).SequenceEqual(
                    Enumerable.Range(1, cathedralDepth).Select(value => (uint)value)))
                throw new InvalidDataException("Native depth progression requires the exact ordered door definition for each supported floor.");
            this.doors = definitions.ToDictionary(value => value.LevelId);
        }
    }

    internal Func<DiabloContentActivation>? FreshActivation { get; init; }
    internal AuthoritativeNativeCampaign? Campaign { get; init; }
    internal Func<NativeQuestMode?, DiabloContentActivation>? CampaignActivation { get; init; }
    /** Existing L8 saves keep their exact run definition and bytes. */
    internal Func<DiabloContentActivation>? LegacyActivation { get; init; }
    internal IReadOnlyList<NativeSetLevelBuild> SetLevels { get; init; } = [];
    internal Func<DiabloContentActivation>? BeforeSetLevels { get; init; }
    internal Func<DiabloContentActivation>? BeforeLeoricQuestSplit { get; init; }
    internal Func<DiabloContentActivation>? BeforeCatacombsQuests { get; init; }
    internal Func<DiabloContentActivation>? BeforeBetrayer { get; init; }
    /** The trusted monster missile mappings Catacombs floors admit with. */
    internal AuthoritativeMonsterMissileCatalog? DungeonMissiles { get; init; }
    internal string Fingerprint { get; }
    internal int MaximumDepth { get; }
    internal int CohortFormatVersion { get; }
    internal bool Supports(uint levelId) => levelId > 1 && levelId <= MaximumDepth;
    internal bool IsDungeonFamily(uint levelId) => NativeDungeonFamilies.At(levelId) is { } descriptor && families.ContainsKey(descriptor.Family);
    private AuthoritativeNativeDungeonFamilyPipeline FamilyFor(uint levelId)
        => NativeDungeonFamilies.At(levelId) is { } descriptor && families.TryGetValue(descriptor.Family, out var family)
            ? family : throw new InvalidDataException("The native floor has no installed family pipeline.");

    internal AuthoritativeCathedralDoorDefinition GetDoor(uint levelId,
        AuthoritativeCathedralDoorCatalog initialDoors)
    {
        if (!Supports(levelId) || IsDungeonFamily(levelId))
            throw new InvalidDataException("A native progression door belongs to an unsupported floor.");
        if (doors is not null) {
            if (!doors.TryGetValue(levelId, out var definition))
                throw new InvalidDataException("A native progression floor has no immutable door mapping.");
            return definition;
        }
        if (levelId != 2 || initialDoors.Definitions.Count != 1 || initialDoors.Definitions[0].LevelId != 1)
            throw new InvalidDataException("Legacy native progression can synthesize only its original L2 door mapping.");
        return initialDoors.Definitions[0] with { LevelId = levelId };
    }

    internal (DiabloNativeFloorEntry Entry, AuthoritativeCathedralNativePopulationBuild Build) Prepare(
        uint levelId, AuthoritativePlayerState player, IReadOnlySet<int> uniqueFlags)
    {
        if (IsDungeonFamily(levelId))
            throw new InvalidDataException("A Catacombs floor entry uses its own native owner.");
        return BuildCathedralEntry(SampleEntry(levelId, player, uniqueFlags));
    }

    internal (DiabloNativeFloorEntry Entry, AuthoritativeCathedralNativePopulationBuild Build) BuildCathedralEntry(
        DiabloNativeFloorEntry entry)
    {
        var prepared = build(entry);
        return (entry with { GenerationFingerprint = prepared.Policy.Fingerprint }, prepared);
    }

    internal (DiabloNativeFloorEntry Entry, AuthoritativeNativeDungeonFloorBuild Build) PrepareDungeon(
        uint levelId, AuthoritativePlayerState player, IReadOnlySet<int> uniqueFlags,
        AuthoritativeCatacombsEntry? firstEntry = null)
    {
        if (!IsDungeonFamily(levelId) || firstEntry is not (null or AuthoritativeCatacombsEntry.TownWarpDown))
            throw new InvalidDataException("A Catacombs floor entry requires a Catacombs depth and stair or Town warp.");
        var townWarp = firstEntry == AuthoritativeCatacombsEntry.TownWarpDown;
        // A shortcut may leave the preceding family unvisited (Town -> L9 -> L8).
        if (!townWarp && player.LevelId == levelId + 1) firstEntry = AuthoritativeCatacombsEntry.Previous;
        if (townWarp && (levelId != FamilyFor(levelId).Descriptor.FirstDepth || player.LevelId != 0))
            throw new InvalidDataException("The native Town warp enters only L5 from Town.");
        var entry = SampleEntry(levelId, player, uniqueFlags, townWarp) with {
            CurrentLifeQ6 = player.Life, DungeonEntry = firstEntry,
        };
        return BuildDungeonEntry(entry);
    }

    internal (DiabloNativeFloorEntry Entry, AuthoritativeNativeDungeonFloorBuild Build) BuildDungeonEntry(
        DiabloNativeFloorEntry entry)
    {
        var prepared = FamilyFor(entry.LevelId).Build(entry);
        return (entry with { GenerationFingerprint = prepared.Fingerprint }, prepared);
    }

    /** A plausible first entry for a throwaway run; its generated floor is never shown or saved. */
    internal DiabloNativeFloorEntry CreateWarmupEntry(uint levelId, uint classId, IReadOnlySet<int> uniqueFlags)
    {
        const int life = 64 << 6;
        const int mana = 16 << 6;
        return new DiabloNativeFloorEntry(levelId,
            new(life, mana, 10, animations.GetRequired(classId).IdleFrames, new(0, 0), true, true),
            uniqueFlags.Order().ToArray(), string.Empty) {
            CurrentLifeQ6 = IsDungeonFamily(levelId) ? life : null,
        };
    }

    private DiabloNativeFloorEntry SampleEntry(uint levelId, AuthoritativePlayerState player, IReadOnlySet<int> uniqueFlags,
        bool townWarp = false)
    {
        if (!Supports(levelId) || !townWarp && player.LevelId + 1 != levelId && !(IsDungeonFamily(levelId) && player.LevelId == levelId + 1) || player.Life <= 0)
            throw new InvalidDataException("Native floor entry requires a living participant on the preceding floor's stair.");
        return new DiabloNativeFloorEntry(levelId,
            new(player.BaseLifeMaximum, player.BaseManaMaximum, player.LightRadius,
                animations.GetRequired(player.CharacterClassId).IdleFrames,
                new(player.FuturePositionX, player.FuturePositionY), true, true),
            uniqueFlags.Order().ToArray(), string.Empty);
    }

    internal AuthoritativeCathedralNativePopulationBuild Restore(DiabloNativeFloorEntry entry)
    {
        ValidateRetainedEntry(entry, catacombs: false);
        var generated = build(entry);
        if (entry.GenerationFingerprint != generated.Policy.Fingerprint)
            throw new InvalidDataException("A retained native floor changed its first-entry generation identity.");
        return generated;
    }

    internal AuthoritativeNativeDungeonFloorBuild RestoreDungeon(DiabloNativeFloorEntry entry)
    {
        ValidateRetainedEntry(entry, catacombs: true);
        var generated = FamilyFor(entry.LevelId).Build(entry);
        if (entry.GenerationFingerprint != generated.Fingerprint)
            throw new InvalidDataException("A retained native floor changed its first-entry generation identity.");
        return generated;
    }

    private void ValidateRetainedEntry(DiabloNativeFloorEntry entry, bool catacombs)
    {
        if (!Supports(entry.LevelId) || IsDungeonFamily(entry.LevelId) != catacombs
            || (entry.CurrentLifeQ6 is > 0) != catacombs || entry.Hero is null || entry.InitialUniqueItemFlags is null
            || entry.DungeonEntry is not (null or AuthoritativeCatacombsEntry.Previous or AuthoritativeCatacombsEntry.TownWarpDown)
            || entry.DungeonEntry == AuthoritativeCatacombsEntry.Previous && !catacombs
            || entry.DungeonEntry == AuthoritativeCatacombsEntry.TownWarpDown && entry.LevelId != FamilyFor(entry.LevelId).Descriptor.FirstDepth
            || entry.InitialUniqueItemFlags.Any(flag => flag is < 0 or >= 128)
            || !entry.InitialUniqueItemFlags.SequenceEqual(entry.InitialUniqueItemFlags.Distinct().Order()))
            throw new InvalidDataException("A retained native floor has an invalid first-entry context.");
    }

    internal static string ComputeFingerprint(object identity)
        => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity)));
}

/** Trusted owners rematerialized from validated content and saved entry contexts before restoring mutable state. */
internal sealed record NativeProgressionRestoreContext(
    IReadOnlyList<AuthoritativeCathedralNativePopulationPolicy> Owners,
    AuthoritativeCathedralItemRuntimeProfile Items,
    AuthoritativeCathedralDoorCatalog Doors,
    DiabloWorldGeometryState BackingGeometry)
{
    /** Catacombs floors regenerated from their saved first-entry contexts (format 12). */
    internal IReadOnlyList<AuthoritativeNativeDungeonFloorBuild> DungeonFloors { get; init; } = [];
}
