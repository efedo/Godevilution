using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Protocol;

/** Private launcher storage. Only the server packs and restores the module-owned hero payload. */
public sealed record LocalMultiplayerHeroCheckpoint(Guid Revision, string ModuleId, string ContentHash,
    string RulesetHash, uint CharacterLevel, string PackedPlayer)
{
    private const int CurrentFormat = 1;
    private const long MaximumBytes = 16 * 1024 * 1024;
    public int Format { get; init; } = CurrentFormat;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? HandoffGroupId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OwnerKeyId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ulong HandoffRevision { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? HandoffAncestors { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? HandoffEarlierAncestors { get; init; }

    public LocalMultiplayerHeroCheckpoint WithParentHistory(MultiplayerHeroHistory? parent)
    {
        var ancestors = parent?.ChildAncestors() ?? [];
        // Older readers still accept the original bounded field.
        return this with {
            HandoffAncestors = ancestors.Take(MultiplayerHeroHistory.RecentAncestorLimit).ToArray(),
            HandoffEarlierAncestors = ancestors.Skip(MultiplayerHeroHistory.RecentAncestorLimit).ToArray(),
        };
    }

    public MultiplayerHeroHistory History()
    {
        var ancestors = HandoffAncestors ?? [];
        using var buffer = new MemoryStream();
        using var fields = new BinaryWriter(buffer, Encoding.UTF8);
        fields.Write("godevilution/multiplayer-hero-save/v1");
        fields.Write(ancestors.FirstOrDefault() ?? "");
        fields.Write(ModuleId);
        fields.Write(ContentHash);
        fields.Write(RulesetHash);
        fields.Write(CharacterLevel);
        fields.Write(PackedPlayer);
        var hash = SHA256.HashData(buffer.GetBuffer().AsSpan(0, checked((int)buffer.Length)));
        return new MultiplayerHeroHistory(Convert.ToHexString(hash).ToLowerInvariant(), ancestors)
            .WithEarlierAncestors(HandoffEarlierAncestors);
    }

    public static string DirectoryFor(string storageDirectory) => Path.Combine(storageDirectory, "multiplayer-heroes");

    public static string RealmFor(string storageDirectory)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(storageDirectory));
        return Hash(OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path);
    }

    public static bool IsDigest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    public static string PathForSession(string directory, string sessionId)
        => IsDigest(sessionId) ? Path.Combine(directory, sessionId + ".json")
            : throw new InvalidDataException("Invalid multiplayer hero save identity.");

    public static LocalMultiplayerHeroCheckpoint? Read(string path)
    {
        try {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is <= 0 or > MaximumBytes)
                throw new InvalidDataException("The multiplayer hero archive has an invalid size.");
            var saved = JsonSerializer.Deserialize<LocalMultiplayerHeroCheckpoint>(file);
            return Validate(saved);
        } catch (Exception unavailable) when (unavailable is FileNotFoundException or DirectoryNotFoundException) {
            return null;
        } catch (JsonException malformed) {
            throw new InvalidDataException("The multiplayer hero archive is invalid.", malformed);
        }
    }

    internal static LocalMultiplayerHeroCheckpoint Validate(LocalMultiplayerHeroCheckpoint? saved)
    {
        if (saved is not { Format: CurrentFormat, CharacterLevel: >= 1 and <= 50 } || saved.Revision == Guid.Empty
            || string.IsNullOrEmpty(saved.ModuleId) || !IsDigest(saved.ContentHash) || !IsDigest(saved.RulesetHash)
            || string.IsNullOrEmpty(saved.PackedPlayer)
            || saved.OwnerKeyId is not null && (!IsDigest(saved.OwnerKeyId) || saved.HandoffGroupId is null)
            || saved.HandoffAncestors is not null
                && !MultiplayerHeroHistory.ValidAncestors(saved.HandoffAncestors, MultiplayerHeroHistory.RecentAncestorLimit)
            || saved.HandoffEarlierAncestors is { Count: > 0 }
                && (saved.HandoffAncestors?.Count != MultiplayerHeroHistory.RecentAncestorLimit
                    || !MultiplayerHeroHistory.ValidAncestors(saved.HandoffEarlierAncestors))
            || (saved.HandoffGroupId is null ? saved.HandoffRevision != 0
                : !IsDigest(saved.HandoffGroupId) || saved.HandoffRevision is 0 or ulong.MaxValue))
            throw new InvalidDataException("The multiplayer hero archive is invalid.");
        return saved;
    }

    public void Publish(string path, Guid? expectedRevision)
    {
        using var publication = PreparePublication(path, expectedRevision);
        publication.Commit();
    }

    public ArchivePublication PreparePublication(string path, Guid? expectedRevision)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var lease = OpenArchiveLease(path);
        try {
            if (Read(path)?.Revision != expectedRevision)
                throw new InvalidDataException("This multiplayer hero has newer saved progress from another game.");
            var stage = StagedPath(path, Revision);
            using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(file, this);
                if (file.Length > MaximumBytes) throw new InvalidDataException("The multiplayer hero archive is too large.");
                file.Flush(flushToDisk: true);
            }
            return new(lease, stage, path);
        } catch {
            lease.Dispose();
            throw;
        }
    }

    public static void RecoverPublication(string path, Guid? previousRevision, Guid pendingRevision, string pendingHead)
    {
        using var lease = OpenArchiveLease(path);
        var current = Read(path)?.Revision;
        if (current == pendingRevision) return;
        var stage = StagedPath(path, pendingRevision);
        if (current != previousRevision) {
            // A successful rename consumed the stage. Another game may since have saved over it.
            if (!File.Exists(stage)) return;
            throw new InvalidDataException("The interrupted multiplayer hero save conflicts with another game's archive. Both copies were kept.");
        }
        var pending = Read(stage);
        if (pending?.Revision != pendingRevision || pending.History().Head != pendingHead)
            throw new InvalidDataException("The committed multiplayer hero archive stage is missing or does not match the cohort.");
        File.Move(stage, path, overwrite: true);
    }

    private static string StagedPath(string path, Guid revision) => path + "." + revision.ToString("N") + ".pending";

    private static FileStream OpenArchiveLease(string path) => new(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

    /** The caller keeps the archive lease until the cohort names the stage and the archive is promoted. */
    public sealed class ArchivePublication : IDisposable
    {
        private readonly FileStream lease;
        private readonly string stage;
        private readonly string path;

        internal ArchivePublication(FileStream lease, string stage, string path)
            => (this.lease, this.stage, this.path) = (lease, stage, path);

        public void Commit() => File.Move(stage, path, overwrite: true);

        // If publication was interrupted the committed cohort may still need the stage.
        public void Dispose() => lease.Dispose();
    }
}
