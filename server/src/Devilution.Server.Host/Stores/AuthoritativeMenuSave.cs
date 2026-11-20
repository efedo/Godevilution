using System.IO.Compression;
using Devilution.Server.Host;

namespace Devilution.Server.Stores;

/** An explicit single-player save keeps the existing checkpoint and its seed together. */
public static class AuthoritativeMenuSave
{
    private const string AutomapEntry = "automap.bin";
    private const int MaximumAutomapBytes = 64 * 1024;
    private const string DifficultyEntry = "difficulty";
    private const long MaximumCheckpointBytes = 512L * 1024 * 1024;

    internal static void Publish(string path, AuthoritativeCohortStore world, AuthoritativeGameDifficulty difficulty)
    {
        var target = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var stage = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true)) {
                    archive.CreateEntryFromFile(world.CheckpointPath, AuthoritativeCohortStore.CheckpointFileName, CompressionLevel.Fastest);
                    archive.CreateEntryFromFile(Path.Combine(world.RootDirectory, AuthoritativeWorldSeedStore.FileName),
                        AuthoritativeWorldSeedStore.FileName);
                    var automap = new FileInfo(Path.Combine(Path.GetDirectoryName(world.RootDirectory)!, AutomapEntry));
                    if (automap.Exists && automap.Length <= MaximumAutomapBytes)
                        archive.CreateEntryFromFile(automap.FullName, AutomapEntry);
                    using var writer = new StreamWriter(archive.CreateEntry(DifficultyEntry).Open());
                    writer.Write(difficulty.ToString());
                }
                file.Flush(flushToDisk: true);
            }
            File.Move(stage, target, overwrite: true);
        } finally {
            File.Delete(stage);
        }
    }

    /** Reads the participant for New Game, or extracts the world into a freshly leased store for Load Game. */
    public static AuthoritativeMenuSaveSelection Read(string path, AuthoritativeCohortStore? freshStore = null, string? expectedSessionId = null)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var archive = new ZipArchive(file, ZipArchiveMode.Read);
        var checkpoint = RequireEntry(archive, AuthoritativeCohortStore.CheckpointFileName, MaximumCheckpointBytes);
        var seed = RequireEntry(archive, AuthoritativeWorldSeedStore.FileName, 64);
        var mode = RequireEntry(archive, DifficultyEntry, 16);
        var automap = archive.GetEntry(AutomapEntry);
        if (archive.Entries.Count != (automap is null ? 3 : 4) || automap?.Length > MaximumAutomapBytes)
            throw new InvalidDataException("The local save contains unexpected entries.");
        using var reader = new StreamReader(mode.Open());
        if (!Enum.TryParse<AuthoritativeGameDifficulty>(reader.ReadToEnd(), out var difficulty) || !Enum.IsDefined(difficulty))
            throw new InvalidDataException("The local save has an invalid difficulty.");

        var bytes = new byte[checked((int)checkpoint.Length)];
        using (var input = checkpoint.Open()) {
            input.ReadExactly(bytes);
            if (input.ReadByte() != -1) throw new InvalidDataException("The archive checkpoint length is invalid.");
        }
        var document = AuthoritativeCohortStore.ReadDocument(bytes);
        if (document.Identity.GameMode != AuthoritativeGameMode.SinglePlayer || document.Participants.Count != 1)
            throw new InvalidDataException("The local save does not contain one single-player hero.");
        if (expectedSessionId is not null && document.Participants[0].SessionId != expectedSessionId)
            throw new InvalidDataException("The local save belongs to a different hero.");

        if (freshStore is not null) {
            // The running world is disposable and never shares the immutable Save Game files.
            freshStore.RequireFreshMenuWorld();
            seed.ExtractToFile(Path.Combine(freshStore.RootDirectory, seed.Name));
            AuthoritativeWorldSeedStore.ValidateExisting(freshStore.RootDirectory);
            using var target = new FileStream(freshStore.CheckpointPath, FileMode.CreateNew);
            target.Write(bytes);
            if (automap is not null)
                automap.ExtractToFile(Path.Combine(Path.GetDirectoryName(freshStore.RootDirectory)!, AutomapEntry));
        }
        return new(difficulty, document);
    }

    private static ZipArchiveEntry RequireEntry(ZipArchive archive, string name, long limit)
    {
        var entry = archive.GetEntry(name);
        return entry is { Length: > 0 } && entry.Length <= limit
            ? entry : throw new InvalidDataException($"The local save has an invalid {name} entry.");
    }
}

public sealed record AuthoritativeMenuSaveSelection(AuthoritativeGameDifficulty Difficulty, AuthoritativeCohortDocument Document);

public sealed record AuthoritativeMenuHero(string SessionId, string ModuleId, string SerializedModuleState)
{
    /** A multiplayer menu archive contains just the packed participant. */
    public bool PackedPlayer { get; init; }
}

public readonly record struct PackedAuthoritativeMenuHero(uint CharacterLevel, string SerializedPlayer);

public interface IAuthoritativeMenuHeroProvider
{
    PackedAuthoritativeMenuHero PackMenuHero(string sessionId);

    void RefreshMenuHero(string sessionId, AuthoritativeMenuHero hero)
        => throw new NotSupportedException("The active game module cannot refresh a multiplayer hero.");
}
