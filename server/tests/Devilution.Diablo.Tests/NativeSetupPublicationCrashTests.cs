using System.Text.Json;
using Devilution.Tests;
using Godevilution.Tools.Setup;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Process-death simulation uses real staged packs and disk journals; recovery retains no publisher instance or callback. */
public sealed class NativeSetupPublicationCrashTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-publication-crash-").FullName;
    private static readonly string[] Packs = ["content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry", "native_catacombs_population", "native_caves_population", "native_hell_population"];
    private static readonly string[] Entries = [.. Packs, "native_cathedral_quests", AuthoritativeCatacombsQuestAssets.DirectoryName, AuthoritativeSetLevelAssets.DirectoryName,
        "cathedral-native-class-progression-playtest.json", NativeSetupBuilder.TownProfileFileName];
    public void Dispose() => Directory.Delete(root, true);
    public static IEnumerable<object[]> CrashPoints => new[] { "TransactionCreated", "IntentFlushed", "IntentPublished", "BeforeCommit", "CommitFlushed", "CommitPublished", "TransactionRemoved", "JournalRemoved" }
        .Concat(Entries.Select(n => "Staged:" + n)).Concat(Entries.Select(n => "BackedUp:" + n)).Concat(Entries.Select(n => "Installed:" + n)).Select(p => new object[] { p });

    public static IEnumerable<object[]> RecoveryPoints => Entries.Select(n => "Restored:" + n).Concat(Entries.Select(n => "Cleared:" + n)).Concat(["TransactionRemoved", "JournalRemoved"]).Select(p => new object[] { p });

    [Theory]
    [Trait("Category", "Slow")]
    [MemberData(nameof(CrashPoints))]
    public void EveryPublicationInterruptionRecoversBeforeUnchangedFingerprintReuse(string point)
    {
        var state = Prepare();
        var target = state.ProfileDirectory;
        File.WriteAllText(Path.Combine(target, "native_caves_population", "native_caves_population", AuthoritativeCavesPopulationMetadata.AutomapTableName), "broken");
        var old = Tree(target);
        var built = Built("repair", "new");
        var repaired = Tree(built);
        Assert.Throws<ProcessDeath>(() => NativeSetupProfilePublication.Publish(root, built, step => { if (step == point) throw new ProcessDeath(); }));
        Directory.Delete(Path.GetDirectoryName(built)!, true); // Build's real finally discards its own staging tree.
        var reused = NativeSetupBuilder.TryReuse(root, root, state.Fingerprint);
        var committed = point is "CommitPublished" or "TransactionRemoved" or "JournalRemoved";
        Assert.Equal(committed, reused is not null);
        Assert.Equal(committed ? repaired : old, Tree(target));
        Assert.Equal("saved cohort", File.ReadAllText(Path.Combine(target, "sessions", "save", "cohort.json")));
        NativeSetupProfilePublication.Recover(root); // Recovery is idempotent on a fresh startup.
        Assert.Equal(committed ? repaired : old, Tree(target));
        Assert.Empty(Directory.GetDirectories(root, ".profile-publication-*"));
        Assert.False(File.Exists(Path.Combine(root, ".profile-publication.json")));
        Assert.False(File.Exists(Path.Combine(root, ".profile-publication.json.tmp")));
        if (!committed) {
            NativeSetupProfilePublication.Publish(root, Built("retry", "new"));
            Assert.NotNull(NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
            Assert.Equal(repaired, Tree(target));
        }
    }

    [Theory]
    [Trait("Category", "Slow")]
    [MemberData(nameof(RecoveryPoints))]
    public void RecoveryItselfMayBeInterruptedAndRepeated(string recoveryPoint)
    {
        var state = Prepare();
        var old = Tree(state.ProfileDirectory);
        var built = Built("repair", "new");
        Assert.Throws<ProcessDeath>(() => NativeSetupProfilePublication.Publish(root, built, step => {
            if (step == "BeforeCommit") throw new ProcessDeath();
        }));
        Assert.Throws<ProcessDeath>(() => NativeSetupProfilePublication.Recover(root, step => { if (step == recoveryPoint) throw new ProcessDeath(); }));
        Assert.NotNull(NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
        Assert.Equal(old, Tree(state.ProfileDirectory));
        Assert.Equal("saved cohort", File.ReadAllText(Path.Combine(state.ProfileDirectory, "sessions", "save", "cohort.json")));
    }

    [Theory]
    [InlineData("IntentPublished")]
    [InlineData("Installed:native_caves_population")]
    [InlineData("CommitFlushed")]
    [InlineData("CommitPublished")]
    public void MissingOldSidecarsRollBackWithoutInventingABackup(string point)
    {
        var state = Prepare();
        Directory.Delete(Path.Combine(state.ProfileDirectory, "native_caves_population"), true);
        var old = Tree(state.ProfileDirectory);
        var built = Built("repair", "new"); var repaired = Tree(built);
        Assert.Throws<ProcessDeath>(() => NativeSetupProfilePublication.Publish(root, built, step => { if (step == point) throw new ProcessDeath(); }));
        Assert.Equal(point == "CommitPublished", NativeSetupBuilder.TryReuse(root, root, state.Fingerprint) is not null);
        Assert.Equal(point == "CommitPublished" ? repaired : old, Tree(state.ProfileDirectory));
        Assert.Equal("saved cohort", File.ReadAllText(Path.Combine(state.ProfileDirectory, "sessions", "save", "cohort.json")));
    }

    [Theory]
    [InlineData("IntentPublished")]
    [InlineData("Installed:native_hell_population")]
    [InlineData("CommitFlushed")]
    [InlineData("CommitPublished")]
    public void MissingOldHellSidecarRollsBackWithoutInventingABackup(string point)
    {
        var state = Prepare();
        Directory.Delete(Path.Combine(state.ProfileDirectory, "native_hell_population"), true);
        var old = Tree(state.ProfileDirectory);
        var built = Built("repair", "new"); var repaired = Tree(built);
        Assert.Throws<ProcessDeath>(() => NativeSetupProfilePublication.Publish(root, built, step => { if (step == point) throw new ProcessDeath(); }));
        Assert.Equal(point == "CommitPublished", NativeSetupBuilder.TryReuse(root, root, state.Fingerprint) is not null);
        Assert.Equal(point == "CommitPublished" ? repaired : old, Tree(state.ProfileDirectory));
        Assert.Equal("saved cohort", File.ReadAllText(Path.Combine(state.ProfileDirectory, "sessions", "save", "cohort.json")));
    }

    [Fact]
    public async Task ConcurrentStartupWaitsForTheActivePublisherInsteadOfFailing()
    {
        var state = Prepare();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = new FileStream(Path.Combine(root, ".profile-publication.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var recovery = Task.Run(() => NativeSetupProfilePublication.Recover(root, step => { if (step == "WaitingForLock") waiting.TrySetResult(); }), TestContext.Current.CancellationToken);
        try {
            await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        } finally {
            held.Dispose();
        }
        await recovery.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.NotNull(NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
    }

    [Fact]
    public void TruncatedUnpublishedIntentIsDiscardedWithoutTouchingTheCurrentProfile()
    {
        var state = Prepare(); var old = Tree(state.ProfileDirectory);
        var orphan = Directory.CreateDirectory(Path.Combine(root, ".profile-publication-" + Guid.NewGuid().ToString("N"))).FullName;
        File.WriteAllText(Path.Combine(orphan, "partial-staging"), "partial");
        File.WriteAllText(Path.Combine(root, ".profile-publication.json.tmp"), "{");
        Assert.NotNull(NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
        Assert.Equal(old, Tree(state.ProfileDirectory));
        Assert.False(Directory.Exists(orphan));
        Assert.False(File.Exists(Path.Combine(root, ".profile-publication.json.tmp")));
    }

    [Fact]
    public void InvalidRecoveryJournalFailsClosedBeforeTouchingSessions()
    {
        var state = Prepare();
        File.WriteAllText(Path.Combine(root, ".profile-publication.json"), JsonSerializer.Serialize(new {
            formatVersion = 1, transaction = ".profile-publication-" + Guid.NewGuid().ToString("N"),
            target = Path.GetFileName(state.ProfileDirectory), entries = new[] { new { name = "sessions", existed = false } }, committed = false,
        }));
        Assert.Throws<InvalidDataException>(() => NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
        Assert.Equal("saved cohort", File.ReadAllText(Path.Combine(state.ProfileDirectory, "sessions", "save", "cohort.json")));
    }

    [Fact]
    public void ThePreviouslyUnjournalledMissingTownShapeNeverQualifiesForReuse()
    {
        var state = Prepare();
        Directory.Move(Path.Combine(state.ProfileDirectory, "native_town_geometry"), Path.Combine(root, ".profile-data-old"));
        Assert.Null(NativeSetupBuilder.TryReuse(root, root, state.Fingerprint));
    }

    [Fact]
    public void FaultListCoversEveryDurablePublicationBoundary()
    {
        _ = Prepare(); var trace = new List<string>();
        NativeSetupProfilePublication.Publish(root, Built("repair", "new"), trace.Add);
        Assert.Equal(CrashPoints.Select(p => (string)p[0]).Order(), trace.Order());
    }

    private NativeSetupState Prepare()
    {
        var target = NativeSetupProfilePublication.Publish(root, Built("initial", "old"));
        var catalogs = Enumerable.Range(0, 7).Select(i => {
            var path = Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(root), "pack-" + i, "catalog.json");
            NativeSetupWorldArtFixture.Write(Path.GetDirectoryName(path)!, i);
            return NativeSetupBuilder.FileToResource(root, Path.GetDirectoryName(path)!, "catalog.json");
        }).ToArray();
        var audioFixture = NativeSetupAudioFixture.Write(root);
        var movieFixture = NativeSetupMovieFixture.Write(root);
        var catacombsQuestFingerprint = AuthoritativeCatacombsQuestAssets.LoadDirectory(
            Path.Combine(target, AuthoritativeCatacombsQuestAssets.DirectoryName)).Fingerprint;
        var state = new NativeSetupState(NativeSetupFingerprint.SchemaVersion, new string('a', 64), "DIABDAT.MPQ", target, new string('b', 64),
            catalogs[0], catalogs[1], catalogs[2], catalogs[3], catalogs[4], catalogs[5], catalogs[6], CavesMetadataTestFixture.Metadata.Fingerprint, HellMetadataTestFixture.Metadata.Fingerprint, NativeSetupUiFixture.Write(root), audioFixture.Resource, audioFixture.PackId, movieFixture.Resource, movieFixture.PackId, catacombsQuestFingerprint,
            AuthoritativeSetLevelAssets.LoadDirectory(Path.Combine(target, AuthoritativeSetLevelAssets.DirectoryName)).Fingerprint);
        File.WriteAllText(Path.Combine(root, NativeSetupBuilder.StateFileName), JsonSerializer.Serialize(state,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        var save = Path.Combine(target, "sessions", "save"); Directory.CreateDirectory(save);
        File.WriteAllText(Path.Combine(save, "cohort.json"), "saved cohort");
        return state;
    }
    private string Built(string name, string contents)
    {
        var built = Directory.CreateDirectory(Path.Combine(root, ".build-" + name, "all-classes")).FullName;
        foreach (var pack in Packs.Where(n => n is not ("native_caves_population" or "native_hell_population"))) {
            var folder = Directory.CreateDirectory(Path.Combine(built, pack)).FullName;
            File.WriteAllText(Path.Combine(folder, "content-pack.json"), "{}");
            File.WriteAllText(Path.Combine(folder, "pack-data"), contents);
        }
        CavesMetadataTestFixture.WriteSidecar(built);
        HellMetadataTestFixture.WriteSidecar(built);
        NativeCampaignCathedralTests.WriteQuestPack(built);
        NativeCampaignCatacombsTests.WriteSyntheticMaps(built);
        NativeCampaignSetLevelsTests.WriteSetLevelAssets(built, includeBetrayer: true);
        // The outer profile JSON deliberately matches: the input fingerprint and intended profile identity did not change.
        File.WriteAllText(Path.Combine(built, NativeSetupBuilder.TownProfileFileName), JsonSerializer.Serialize(new { contentManifestHash = new string('b', 64) }));
        File.WriteAllText(Path.Combine(built, "cathedral-native-class-progression-playtest.json"), contents);
        return built;
    }
    private static string[] Tree(string path) => Directory.GetFiles(path, "*", SearchOption.AllDirectories)
        .Where(p => !Path.GetRelativePath(path, p).StartsWith("sessions" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        .Select(p => Path.GetRelativePath(path, p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))).Order(StringComparer.Ordinal).ToArray();
    private sealed class ProcessDeath : Exception;
}
