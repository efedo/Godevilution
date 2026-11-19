using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;

namespace Devilution.Diablo.Tests;

internal static class NativeSetupAudioFixture
{
    public static (string Resource, string PackId) Write(string repository, string? directory = null)
    {
        directory ??= Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), NativeAudioCatalogFormat.Folder, "setup-fixture");
        Directory.CreateDirectory(Path.Combine(directory, "waves"));
        File.WriteAllText(Path.Combine(directory, ".gdignore"), "");
        WriteTable("sound/effects.tsv", "id\tflags\tpath\nSample\tStream\tsfx/sample.wav\n");
        WriteTable("text/textdat.tsv", "txtstrid\tsfxnr\nTEXT_SAMPLE\tSample\n");
        WriteTable("monsters/monstdat.tsv", "_monster_id\tassetsSuffix\tsoundSuffix\tavailability\thasSpecialSound\n"
            + "MT_NZOMBIE\tzombie\t\tAlways\ttrue\nMT_GOLEM\tgolem\t\tNever\tfalse\nMT_DIABLO\tdiablo\t\tNever\ttrue\n");

        // One silent 8-bit/8 kHz PCM frame. The final odd chunk has its alignment byte.
        var wav = Convert.FromHexString("524946462600000057415645666D74201000000001000100401F0000401F00000100080064617461010000008000");
        var hash = NativeAudioCatalogFormat.Sha256(wav);
        File.WriteAllBytes(Path.Combine(directory, NativeAudioCatalogFormat.WaveFile(hash)), wav);
        var clips = Enum.GetValues<NativeMusicTrack>()
            .Where(track => track is not (NativeMusicTrack.Nest or NativeMusicTrack.Crypt))
            .Select(track => new NativeAudioClip(NativeSoundId.Music(track), NativeSoundFlags.Stream, hash)).ToList();
        clips.Add(new("sfx/Sample", NativeSoundFlags.Stream, hash));
        foreach (var type in new[] { 0, 1, 2 }) {
            foreach (var sound in Enum.GetValues<NativeMonsterSound>()) {
                if (type == 1 && sound == NativeMonsterSound.Special) continue;
                foreach (var variant in new[] { 1, 2 })
                    clips.Add(new(NativeSoundId.Monster(type, sound, variant), NativeSoundFlags.None, hash));
            }
        }
        var data = new NativeAudioCatalogData(NativeAudioCatalogFormat.SchemaVersion, "",
            [new(hash, wav.Length, new(8000, 1, 8, 1))], clips, [new("TEXT_SAMPLE", "sfx/Sample")]);
        data = data with { PackId = NativeAudioCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeAudioCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeAudioCatalogFormat.Json));
        return (NativeSetupBuilder.FileToResource(repository, directory, NativeAudioCatalogFormat.FileName), data.PackId);

        void WriteTable(string path, string contents)
        {
            var file = Path.Combine(repository, "assets", "txtdata", path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, contents);
        }
    }
}
