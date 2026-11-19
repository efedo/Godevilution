using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeAudio;
using Devilution.Tools.NativeMonsterArt;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools.Setup;

public static partial class NativeSetupBuilder
{
    private const string ExpansionEffectsTable = "mods/Hellfire/txtdata/sound/effects.tsv";

    private static void BuildAudioPack(string repositoryRoot, string output, string archivePath, NativeArchiveSource source,
        IReadOnlyList<string> profiles, TextWriter log)
    {
        var archives = new List<MpqArchive>();
        try {
            foreach (var path in NativeAudioCompiler.FindExpansionArchives(archivePath))
                archives.Add(MpqArchive.Open(path));
            var types = NativeMonsterArtProfiles.Load(profiles).Types.Select(type => type.Type).ToHashSet();
            var audio = NativeAudioCompiler.Import(new(
                Path.Combine(repositoryRoot, "assets", "txtdata"), output, Archive: source,
                ExpansionEffectsTable: Path.Combine(repositoryRoot, ExpansionEffectsTable),
                ExpansionArchives: archives.Select(archive => new NativeArchiveSource(archive)).ToArray(),
                ProfileMonsterTypes: types));
            log.WriteLine($"Imported native audio: {audio.Effects} effects, {audio.MonsterClips} monster clips, {audio.Music} tracks and {audio.DialogueBindings} dialogue bindings.");
        } finally {
            foreach (var archive in archives) archive.Dispose();
        }
    }

    private static void PreflightAudioPack(string repositoryRoot, string resource)
    {
        var catalog = ResourceToFile(repositoryRoot, resource);
        if (string.IsNullOrWhiteSpace(resource) || !File.Exists(Path.Combine(Path.GetDirectoryName(catalog)!, ".gdignore")))
            throw new InvalidDataException("Native audio pack is missing its catalog or import exclusion.");
        NativeAudioPack.Open(catalog).Preflight();
    }
}
