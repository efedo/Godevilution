using System.Collections.Concurrent;
using Devilution.Data;
using Devilution.Domain;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Sweep the production route planners against private setup geometry. Regular regression tests use synthetic SOL. */
public sealed class NativeCampaignArrivalSweepTests
{
    [Theory]
    [InlineData(NativeQuestMode.Pooled)]
    [InlineData(NativeQuestMode.Full)]
    [InlineData(NativeQuestMode.Multiplayer)]
    public void QuestSeed44RetriesL8AndReplaysItsRetainedLayout(NativeQuestMode mode)
    {
        var multiplayer = mode == NativeQuestMode.Multiplayer;
        var campaign = new AuthoritativeNativeCampaign(44, mode,
            multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer);
        // L8 may add Zhar, but it has no DUN set piece.
        var quests = multiplayer ? null : new AuthoritativeCatacombsQuestLayout(
            false, campaign.IsSelected(AuthoritativeCatacombsQuestAssets.Zhar), 0, null, null);
        var seed = campaign.SeedForDepth(8);
        Assert.Equal(3033677848U, seed);

        var generated = AuthoritativeCatacombsGenerator.Generate(8, seed, AuthoritativeCatacombsEntry.Main, null, quests);
        Assert.NotEqual(125800759U, generated.AttemptSeed); // The native walker cannot leave row 17 in this attempt.
        var retained = AuthoritativeCatacombsGenerator.Generate(8, seed, AuthoritativeCatacombsEntry.Previous,
            generated.AttemptSeed, quests);

        Assert.Equal(generated.AttemptSeed, retained.AttemptSeed);
        Assert.Equal(generated.FinalRandomState, retained.FinalRandomState);
        Assert.Equal(generated.MegaTiles, retained.MegaTiles);
        Assert.Equal(generated.ReplacementMegaTiles, retained.ReplacementMegaTiles);
        Assert.Equal(generated.NativeTransparency, retained.NativeTransparency);
        Assert.Equal(generated.StairsUp, retained.StairsUp);
        Assert.Equal(generated.StairsDown, retained.StairsDown);
    }

    [Fact(Explicit = true)]
    public Task PublishedProfileBuildsQuestArrivalsAcrossSeeds() => SweepQuestArrivals(catacombsOnly: false);

    [Fact(Explicit = true)]
    public Task PublishedProfileBuildsCatacombsQuestArrivalsAcrossSeeds() => SweepQuestArrivals(catacombsOnly: true);

    private static async Task SweepQuestArrivals(bool catacombsOnly)
    {
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_ARRIVAL_PROFILE");
        if (string.IsNullOrEmpty(profile))
            Assert.Skip("Point GODEVILUTION_ARRIVAL_PROFILE at a published native quest profile.");
        var count = int.Parse(Environment.GetEnvironmentVariable("GODEVILUTION_ARRIVAL_SEEDS") ?? "2048");
        var firstSeed = uint.Parse(Environment.GetEnvironmentVariable("GODEVILUTION_ARRIVAL_FIRST_SEED") ?? "0");
        var parallelism = int.Parse(Environment.GetEnvironmentVariable("GODEVILUTION_ARRIVAL_WORKERS") ?? "4");
        Assert.True(count > 0 && parallelism > 0, "Seed and worker counts must be positive.");
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry",
            "native_catacombs_population", "native_caves_population", "native_hell_population" }
            .Select(name => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile!, name))).ToArray();
        var ordinary = new ContentManifest(packs[0].Id, packs[0].Version, packs);
        var manifest = BuiltInAuthoritativeGameHostAdapters.LoadCampaignContent(ordinary,
            Path.Combine(profile!, AuthoritativeCathedralQuestPieces.SidecarDirectory), AuthoritativeQuestMode.Full, null)!;
        var content = ComposedContent.Compose(manifest);
        TsvTable Table(string path) => content.TryGetTable(path, out var table) ? table
            : throw new InvalidDataException($"The arrival sweep needs {path}.");

        var stableIds = StableContentIdCatalog.LoadTsv("content_ids.tsv", Table("content_ids.tsv").ToCanonicalTsv());
        var cathedral = AuthoritativeCathedralDepthRuntimeCatalog.Load(
            Table(AuthoritativeCathedralDepthRuntimeCatalog.TableName).ToCanonicalTsv(), stableIds);
        var cathedralWorld = new AuthoritativeWorld();
        foreach (var definition in cathedral.Definitions)
            cathedralWorld.AddLevel(new(definition.LevelId, 112, 112) { StableSymbol = definition.LevelSymbol });
        var cathedralGeometry = AuthoritativeNativeDunGeometryCatalog.LoadOptional(content)!;
        var cathedralQuests = AuthoritativeCathedralQuestPieces.LoadOptional(content);
        var catacombs = AuthoritativeCatacombsPopulationMetadata.LoadProfileSidecar(manifest)!;
        var catacombsAutomap = AuthoritativeCatacombsPopulationMetadata.LoadProfileAutomap(manifest)!;
        var catacombsQuests = AuthoritativeCatacombsQuestAssets.LoadProfile(manifest);
        var caves = AuthoritativeCavesPopulationMetadata.LoadProfileSidecar(manifest)!;
        var hell = AuthoritativeHellPopulationMetadata.LoadProfileSidecar(manifest)!;
        var hellSpeech = AuthoritativeHellQuestSpeech.Read(Table(NativeCampaignContent.HellSpeechTable));
        var setLevels = AuthoritativeSetLevelAssets.LoadDirectory(Path.Combine(profile!, AuthoritativeSetLevelAssets.DirectoryName));
        Assert.NotNull(setLevels.BetrayerTiming);

        var failures = new ConcurrentBag<(NativeQuestMode Mode, uint Seed, string Family, string Reason)>();
        var families = new[] { "Cathedral L1-L4", "Catacombs L5-L8", "Caves L9-L12", "Hell L13-L16",
            "Leoric/Water/Chamber", "Betrayer set level" };
        var modes = new[] { NativeQuestMode.Pooled, NativeQuestMode.Full, NativeQuestMode.Multiplayer };
        foreach (var mode in modes) {
            var multiplayer = mode == NativeQuestMode.Multiplayer;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var completed = 0;
            var options = new ParallelOptions {
                MaxDegreeOfParallelism = parallelism,
                CancellationToken = TestContext.Current.CancellationToken,
            };
            await Parallel.ForEachAsync(Enumerable.Range(0, count), options, async (index, cancellation) => {
                var seed = checked(firstSeed + (uint)index);
                var campaign = new AuthoritativeNativeCampaign(seed, mode,
                    multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer) {
                    CathedralQuestsEnabled = cathedralQuests is not null,
                    CatacombsQuestsEnabled = !multiplayer && catacombsQuests is not null,
                    HellQuestSpeech = hellSpeech,
                    SetLevelsEnabled = true,
                    Betrayer = setLevels.BetrayerTiming,
                };
                if (!catacombsOnly) {
                    campaign.CavesQuests = AuthoritativeCavesQuests.Load(content, campaign);
                    await Check(families[0], () => cathedral.Prepare(cathedralWorld, cathedralGeometry, campaign, cathedralQuests));
                }
                await Check(families[1], () => AuthoritativeCatacombsNativeDepths.Create(catacombs, catacombsAutomap, 0x13579BDF,
                    campaign, multiplayer ? null : catacombsQuests));
                if (!catacombsOnly) {
                    await Check(families[2], () => new AuthoritativeCavesNativeDepths(caves, campaign: campaign));
                    await Check(families[3], () => new AuthoritativeHellNativeDepths(hell, campaign: campaign).CreateWarps(default, multiplayer));
                    if (!multiplayer)
                        await Check(families[4], () => {
                            foreach (var rule in NativeSetLevelRule.Rules.Where(rule => campaign.IsSelected(rule.QuestId)))
                                _ = setLevels.Load(rule, campaign.SeedForDepth(rule.Id));
                        });
                    if (campaign.UsesBetrayer)
                        await Check(families[5], () => setLevels.Load(NativeSetLevelRule.Betrayer, campaign.SeedForDepth(5)));
                }

                async Task Check(string family, Action build)
                {
                    // Generation follows native retry loops. Count a stall and continue the sweep in
                    // this isolated, explicit test process so it can also report the other families.
                    try { await Task.Run(build, cancellation).WaitAsync(TimeSpan.FromSeconds(20), cancellation); }
                    catch (TimeoutException) {
                        failures.Add((mode, seed, family, "Route generation exceeded 20 seconds."));
                    } catch (Exception error) when (error is InvalidDataException or ArgumentException or OverflowException) {
                        failures.Add((mode, seed, family, error.Message));
                    }
                }

                var total = Interlocked.Increment(ref completed);
                if (total % 256 == 0)
                    Console.WriteLine($"{mode}: {total}/{count} seeds checked");
            });
            Console.WriteLine($"{mode}, {count} New Game seeds in {timer.Elapsed.TotalSeconds:0.0}s");
            foreach (var family in catacombsOnly ? families[1..2] : families) {
                if (multiplayer && family == families[4]) continue;
                var failed = failures.Where(row => row.Mode == mode && row.Family == family).OrderBy(row => row.Seed).ToArray();
                Console.WriteLine($"  {family}: {failed.Length}/{count} failed");
                foreach (var reason in failed.GroupBy(row => row.Reason).OrderByDescending(group => group.Count()).Take(8))
                    Console.WriteLine($"    {reason.Count()} failures, first seed {reason.First().Seed}: {reason.Key}");
            }
        }
        Assert.True(failures.IsEmpty, $"{failures.Count} seed/family cases failed. See the per-mode summary.");
    }
}
