using System.Numerics;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeAudio;
using Godevilution.Tools.Archive;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAudioImporterTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-audio-").FullName;
    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void ImportKeepsStableIdsLoadMasksVariantsDialogueAndSharewareMusicAliases()
    {
        var options = Sources();
        var built = NativeAudioCompiler.Import(options);
        var pack = ReadPack(options.OutputRoot);
        Assert.True(File.Exists(Path.Combine(options.OutputRoot, ".gdignore")));
        Assert.Equal((3, 14, 6, 1), (built.Effects, built.MonsterClips, built.Music, built.DialogueBindings));
        Assert.Equal(built.PackId, pack.Catalog.Data.PackId);
        var walked = Find(pack, "sfx/Walk");
        var clicked = Find(pack, "sfx/TitleMove");
        Assert.Equal(NativeSoundFlags.Misc, walked.Flags);
        Assert.Equal(NativeSoundFlags.Ui, clicked.Flags);
        Assert.Equal(walked.Wave, clicked.Wave);
        Assert.False(pack.Catalog.TryGetClip("sfx/walk", out _));
        Assert.True(pack.Catalog.TryGetDialogue("TEXT_VISIT", out var speech));
        Assert.Equal("sfx/Warrior50", speech.Id);
        Assert.Equal(NativeSoundFlags.Stream | NativeSoundFlags.Warrior, speech.Flags);
        Assert.False(pack.Catalog.TryGetDialogue("TEXT_SILENT", out _));
        Assert.False(pack.Catalog.TryGetDialogue("TEXT_EXPANSION", out _));

        var attack = Find(pack, "monster/0/attack/1");
        var special = Find(pack, "monster/0/special/2");
        Assert.Equal(NativeSoundFlags.None, attack.Flags);
        Assert.Equal(attack.Wave, special.Wave);
        Assert.NotEqual(attack.Wave, Find(pack, "monster/1/death/2").Wave);
        Assert.False(pack.Catalog.TryGetClip("monster/1/special/1", out _));
        Assert.False(pack.Catalog.TryGetClip("monster/2/hit/1", out _));

        var cathedral = Find(pack, "music/cathedral");
        Assert.Equal(NativeSoundFlags.Stream, cathedral.Flags);
        Assert.Equal(cathedral.Wave, Find(pack, "music/hell").Wave);
        Assert.NotEqual(cathedral.Wave, Find(pack, "music/town").Wave);
        Assert.False(pack.Catalog.TryGetClip("music/nest", out _));
        Assert.Throws<InvalidOperationException>(() => pack.LoadSample(cathedral));
        Assert.Throws<InvalidOperationException>(() => pack.OpenStream(walked));

        using var music = pack.OpenStream(cathedral);
        Span<Vector2> samples = stackalloc Vector2[7];
        Assert.Equal(7, music.ReadFrames(samples, loop: true));
        Assert.Equal(samples[0], samples[3]);
        Assert.Equal(samples[0], samples[6]);
        using var dialogue = pack.OpenStream(speech);
        Assert.Equal(3, dialogue.ReadFrames(samples, loop: false));
        Assert.True(dialogue.AtEnd);
        pack.Preflight();

        var second = NativeAudioCompiler.Import(options with { OutputRoot = Path.Combine(root, "second") });
        Assert.Equal(built.PackId, second.PackId);
    }

    [Fact]
    public void RetailIntroSelectsTheWholeRetailSoundtrackEvenWhenASharewareTrackIsAvailable()
    {
        var options = Sources();
        var assets = options.ExtractedAudioRoot!;
        foreach (var name in new[] { "dintro", "dtowne", "dlvlb", "dlvlc", "dlvld" })
            WriteWave(assets, $"music/{name}.wav", 190);

        var error = Assert.Throws<InvalidDataException>(() => NativeAudioCompiler.Import(options));
        Assert.Contains("music/dlvla.wav", error.Message);
        Assert.False(Directory.Exists(options.OutputRoot));

        WriteWave(assets, "music/dlvla.wav", 200);
        NativeAudioCompiler.Import(options);
        Assert.Equal(NativeAudioCatalogFormat.Sha256(NativeAudioTestWave.Pcm([200, 128, 128])),
            Find(ReadPack(options.OutputRoot), "music/cathedral").Wave);
    }

    [Fact]
    public void SharewareIntroSelectsSharewareEvenWhenAnIndividualRetailTrackExists()
    {
        var options = Sources();
        WriteWave(options.ExtractedAudioRoot!, "music/dtowne.wav", 190);
        NativeAudioCompiler.Import(options);
        Assert.Equal(NativeAudioCatalogFormat.Sha256(NativeAudioTestWave.Pcm([180, 128, 128])),
            Find(ReadPack(options.OutputRoot), "music/town").Wave);
    }

    [Fact]
    public void NativeFullIntroCheckAlsoRecognizesTheMp3Marker()
    {
        var options = Sources();
        File.WriteAllBytes(Path.Combine(options.ExtractedAudioRoot!, "music", "dintro.mp3"), [1]);
        var error = Assert.Throws<InvalidDataException>(() => NativeAudioCompiler.Import(options));
        Assert.Contains("music/dintro.wav", error.Message);
        Assert.False(Directory.Exists(options.OutputRoot));
    }

    [Fact]
    public void SupportedMonsterIsRequiredEvenWhenItIsNotInTheOrdinaryPopulation()
    {
        var options = Sources() with { ProfileMonsterTypes = new HashSet<int> { 2 } };
        var error = Assert.Throws<InvalidDataException>(() => NativeAudioCompiler.Import(options));
        Assert.Contains("monster/2/attack/1", error.Message);
        Assert.False(Directory.Exists(options.OutputRoot));
    }

    [Theory]
    [InlineData("sfx/test/walk.wav", false)]
    [InlineData("sfx/test/voice.wav", true)]
    [InlineData("monsters/new/pathh2.wav", false)]
    [InlineData("music/slvla.wav", false)]
    public void RequiredMissingOrInvalidAssetsLeaveNoPublishedPack(string asset, bool corrupt)
    {
        var options = Sources();
        var path = Path.Combine(options.ExtractedAudioRoot!, asset);
        if (corrupt) File.WriteAllBytes(path, new byte[48]);
        else File.Delete(path);
        var error = Assert.Throws<InvalidDataException>(() => NativeAudioCompiler.Import(options));
        Assert.Contains(asset, error.Message);
        Assert.False(Directory.Exists(options.OutputRoot));
        Assert.Empty(Directory.EnumerateDirectories(root, ".pack.staging-*"));
    }

    [Theory]
    [InlineData("sfx/../Walk")]
    [InlineData("effect/Walk")]
    [InlineData("sfx/")]
    [InlineData("monster/01/hit/1")]
    [InlineData("monster/-1/hit/1")]
    [InlineData("monster/1/hit/0")]
    [InlineData("monster/1/death/3")]
    [InlineData("monster/1/stand/2")]
    [InlineData("music/L1")]
    public void CatalogRefusesInvalidCanonicalClipIdsEvenWithAMatchingPackId(string invalid)
    {
        var options = Sources();
        NativeAudioCompiler.Import(options);
        var data = ReadPack(options.OutputRoot).Catalog.Data;
        var changed = data with { Clips = data.Clips.Select(clip => clip.Id == "music/cathedral" ? clip with { Id = invalid } : clip).ToArray() };
        Assert.Throws<InvalidDataException>(() => new NativeAudioCatalog(Sign(changed)));
    }

    [Fact]
    public void CatalogRefusesDuplicateIdsBadReferencesFlagsAndTamperedIdentity()
    {
        var options = Sources();
        NativeAudioCompiler.Import(options);
        var pack = ReadPack(options.OutputRoot);
        var data = pack.Catalog.Data;
        Assert.Throws<InvalidDataException>(() => new NativeAudioCatalog(data with { PackId = new string('f', 64) }));
        Assert.Throws<InvalidDataException>(() => new NativeAudioCatalog(Sign(data with { Clips = [..data.Clips, data.Clips[0]] })));
        Assert.Throws<InvalidDataException>(() => new NativeAudioCatalog(Sign(data with {
            Dialogue = [new("TEXT_UNKNOWN", "sfx/NoSuchEffect")],
        })));
        var music = Find(pack, "music/intro");
        Assert.Throws<InvalidDataException>(() => new NativeAudioCatalog(Sign(data with {
            Clips = data.Clips.Select(clip => clip == music ? music with { Flags = NativeSoundFlags.Misc } : clip).ToArray(),
        })));
    }

    [Fact]
    public void PreflightRejectsTamperedSameLengthPcmAndMissingWaveFiles()
    {
        var options = Sources();
        NativeAudioCompiler.Import(options);
        var pack = ReadPack(options.OutputRoot);
        var wave = Find(pack, "music/town").Wave;
        var path = Path.Combine(options.OutputRoot, NativeAudioCatalogFormat.WaveFile(wave));
        var payload = File.ReadAllBytes(path);
        payload[^1] ^= 1;
        File.WriteAllBytes(path, payload);
        Assert.Contains("hash", Assert.Throws<InvalidDataException>(pack.Preflight).Message);
        File.Delete(path);
        Assert.Throws<FileNotFoundException>(pack.Preflight);
    }

    [Theory(Explicit = true)]
    [Trait("Category", "Slow")]
    [InlineData(false)] [InlineData(true)]
    public void UserArchiveImportsAllStockEffectsMonstersSpeechAndMusic(bool withExpansion)
    {
        var input = System.Environment.GetEnvironmentVariable("GODEVILUTION_AUDIO_ARCHIVE");
        if (!File.Exists(input)) Assert.Skip("Set GODEVILUTION_AUDIO_ARCHIVE to the locally owned Diablo MPQ.");
        using var archive = MpqArchive.Open(input!);
        var extra = withExpansion ? NativeAudioCompiler.FindExpansionArchives(input!).ToArray() : [];
        if (withExpansion && !extra.Any(path => Path.GetFileName(path).Equals("hfmusic.mpq", StringComparison.OrdinalIgnoreCase)))
            Assert.Skip("The expansion check requires a local hfmusic.mpq.");
        var repository = Repository();
        var text = Path.Combine(repository, "assets", "txtdata");
        var output = Path.Combine(root, "private");
        var supplemental = new List<MpqArchive>();
        try {
            foreach (var path in extra) supplemental.Add(MpqArchive.Open(path));
            var import = NativeAudioCompiler.Import(new(text, output, Archive: new NativeArchiveSource(archive),
                ExpansionEffectsTable: Path.Combine(repository, "mods", "Hellfire", "txtdata", "sound", "effects.tsv"),
                ExpansionArchives: supplemental.Select(source => new NativeArchiveSource(source)).ToArray()));
            var pack = ReadPack(output);
            var effects = Devilution.Data.TsvTable.Parse("effects.tsv", File.ReadAllText(Path.Combine(text, "sound", "effects.tsv")));
            Assert.Equal(814, effects.Rows.Count);
            Assert.All(effects.Rows, row => Find(pack, NativeSoundId.Effect(row["id"])));
            if (withExpansion) Assert.True(import.Effects >= 814);
            else Assert.Equal(814, import.Effects);
            Assert.True(import.MonsterClips >= 600);
            Find(pack, NativeSoundId.Monster(0, NativeMonsterSound.Attack, 2));
            Find(pack, NativeSoundId.Monster(110, NativeMonsterSound.Special, 2));
            Assert.True(pack.Catalog.TryGetDialogue("TEXT_KING1", out var speech));
            Assert.Equal("sfx/Cain1", speech.Id);
            Assert.Equal(withExpansion ? 8 : 6, import.Music);
            using var title = pack.OpenStream(Find(pack, "music/intro"));
            Span<Vector2> frames = stackalloc Vector2[16];
            Assert.Equal(16, title.ReadFrames(frames, loop: false));
        } finally {
            foreach (var asset in supplemental) asset.Dispose();
        }
    }

    private NativeAudioImportOptions Sources()
    {
        var metadata = Path.Combine(root, "tables");
        var assets = Path.Combine(root, "assets");
        WriteText(metadata, "sound/effects.tsv",
            "id\tflags\tpath\nWalk\tMisc\tsfx\\test\\walk.wav\nTitleMove\tUi\tsfx/test/walk.wav\nWarrior50\tStream,Warrior\tsfx/test/voice.wav\n");
        WriteText(metadata, "text/textdat.tsv",
            "txtstrid\tsfxnr\nTEXT_VISIT\tWarrior50\nTEXT_SILENT\tNone\nTEXT_EXPANSION\tFarmer1\n");
        WriteText(metadata, "monsters/monstdat.tsv", "assetsSuffix\tsoundSuffix\tavailability\thasSpecialSound\n"
            + "old/unused\tnew\\path\tAlways\ttrue\nshared/foe\t\tRetail\tfalse\nunused/absent\t\tNever\tfalse\n");
        WriteText(metadata, "expansion.tsv", "id\tflags\tpath\nFarmer1\tStream\tsfx/test/optional.wav\n");
        WriteWave(assets, "sfx/test/walk.wav", 100);
        WriteWave(assets, "sfx/test/voice.wav", 130);
        foreach (var (suffix, soundSet, value) in new[] { ("new/path", "ahds", (byte)140), ("shared/foe", "ahd", (byte)150) }) {
            foreach (var sound in soundSet)
                foreach (var variant in "12") WriteWave(assets, $"monsters/{suffix}{sound}{variant}.wav", value);
        }
        WriteWave(assets, "music/sintro.wav", 170);
        WriteWave(assets, "music/stowne.wav", 180);
        WriteWave(assets, "music/slvla.wav", 110);
        return new NativeAudioImportOptions(metadata, Path.Combine(root, "pack"), assets,
            ExpansionEffectsTable: Path.Combine(metadata, "expansion.tsv"));
    }

    private static void WriteText(string root, string relative, string value)
        => File.WriteAllText(CreateParent(root, relative), value);

    private static void WriteWave(string root, string relative, byte sample)
        => File.WriteAllBytes(CreateParent(root, relative), NativeAudioTestWave.Pcm([sample, 128, 128]));

    private static string CreateParent(string root, string relative)
    {
        var file = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        return file;
    }

    private static NativeAudioCatalogData Sign(NativeAudioCatalogData data)
        => data with { PackId = NativeAudioCatalogFormat.PackId(data) };

    private static NativeAudioPack ReadPack(string directory)
        => NativeAudioPack.Open(Path.Combine(directory, NativeAudioCatalogFormat.FileName));

    private static NativeAudioClip Find(NativeAudioPack pack, string id)
    {
        Assert.True(pack.Catalog.TryGetClip(id, out var clip), $"Missing audio clip '{id}'.");
        return clip;
    }

    private static string Repository()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent) {
            if (File.Exists(Path.Combine(dir.FullName, "assets", "txtdata", "sound", "effects.tsv")))
                return dir.FullName;
        }
        throw new InvalidOperationException("Cannot locate the native audio source tables.");
    }
}
