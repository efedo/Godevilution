using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Client.Protocol;

public sealed record LocalMenuHero(Guid Id, string Name, uint ClassId, GameMode Mode, Guid PrivateToken)
{
    /** Keep multiplayer progression on its server without reusing a bearer credential on other endpoints. */
    public string TokenForMultiplayerHost(string host, int port)
        => Convert.ToHexString(HMACSHA256.HashData(PrivateToken.ToByteArray(), Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"{host.Trim().ToUpperInvariant()}:{port}")))).ToLowerInvariant();

    /** The legacy wire label is retained for existing keyed peers. */
    public string HandoffId()
        => Convert.ToHexString(HMACSHA256.HashData(PrivateToken.ToByteArray(), "multiplayer-hero-handoff"u8)).ToLowerInvariant();

    internal string OwnerKeyId() => MultiplayerHeroTransport.RosterKeyId(PrivateToken);

    /** The advertised local realm remains stable when a replacement host binds a new port. */
    public string TokenForLocalMultiplayer(string realmId)
    {
        if (!LocalMultiplayerHeroCheckpoint.IsDigest(realmId))
            throw new InvalidDataException("The local game advertised an invalid hero realm.");
        return Convert.ToHexString(HMACSHA256.HashData(PrivateToken.ToByteArray(),
            Encoding.UTF8.GetBytes("local-multiplayer:" + realmId))).ToLowerInvariant();
    }
}

internal sealed record MultiplayerRosterAdmission(LocalHeroRoster Roster, LocalMenuHero Hero, string Endpoint)
{
    internal void VerifyHost(string groupId) => Roster.VerifyHost(Endpoint, groupId);
    internal RosterHandoff? ReadHandoff(string groupId) => Roster.ReadHandoffForAdmission(Hero, groupId);
}

internal sealed record RosterHandoff(ByteString Receipt, IReadOnlyList<string> ObservedAncestors);

/** Local roster names and credentials. World and hero progress come only from authoritative saves. */
public sealed class LocalHeroRoster(string directory)
{
    // Native MAX_CHARACTERS is per single/multiplayer roster.
    public const int MaximumHeroes = 99;
    private readonly string root = Path.GetFullPath(directory);

    private string RosterPath => Path.Combine(root, "heroes.json");

    public IReadOnlyList<LocalMenuHero> List(GameMode mode)
        => Read().Where(hero => hero.Mode == mode).OrderBy(hero => hero.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public LocalMenuHero Create(string name, uint classId, GameMode mode)
    {
        if (classId > 5 || mode is not (GameMode.SinglePlayer or GameMode.Multiplayer))
            throw new InvalidDataException("Choose an available class and game mode.");
        if (!NativeHeroNameRules.IsValidCreationName(name, mode == GameMode.Multiplayer))
            throw new InvalidDataException(mode == GameMode.Multiplayer
                ? "Enter a multiplayer name of at most 15 characters without spaces or reserved characters."
                : "Enter a character name that fits within 15 bytes.");
        using var lease = Acquire(RosterPath);
        var roster = Read();
        if (roster.Count(hero => hero.Mode == mode) >= MaximumHeroes)
            throw new InvalidDataException("This character roster is full.");
        if (roster.Any(hero => hero.Mode == mode && string.Equals(hero.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("A character already uses this name.");
        var entry = new LocalMenuHero(Guid.NewGuid(), name, classId, mode, Guid.NewGuid());
        roster.Add(entry);
        Write(roster);
        return entry;
    }

    public void Delete(LocalMenuHero hero)
    {
        using var heroLease = Acquire(SavePath(hero));
        using var rosterLease = Acquire(RosterPath);
        var roster = Read();
        if (!roster.Remove(hero)) throw new InvalidDataException("The hero is no longer in this roster.");
        // The roster is the commit point. Interrupted cleanup can leave an orphan,
        // but an entry that remains visible always has its original save.
        Write(roster);
        var path = SavePath(hero);
        TryDeleteArchive(path);
        TryDeleteArchive(path + ".deleted");
        if (hero.Mode == GameMode.Multiplayer) {
            var id = LocalMultiplayerHeroCheckpoint.Hash(hero.TokenForLocalMultiplayer(LocalMultiplayerHeroCheckpoint.RealmFor(root)));
            TryDeleteArchive(LocalMultiplayerHeroCheckpoint.PathForSession(LocalMultiplayerHeroCheckpoint.DirectoryFor(root), id));
            foreach (var handoff in HandoffPaths(hero))
                TryDeleteArchive(handoff);
        }
    }

    internal void VerifyHost(string endpoint, string groupId)
    {
        var path = Path.Combine(root, "multiplayer-hosts", LocalMultiplayerHeroCheckpoint.Hash(endpoint) + ".pin");
        using var lease = ClientSettingsWriteLease.Acquire(path, TimeSpan.FromSeconds(2))
            ?? throw new IOException("The multiplayer host identity is in use.");
        if (File.Exists(path)) {
            if (!string.Equals(File.ReadAllText(path), groupId, StringComparison.Ordinal))
                throw new InvalidDataException("The roster host key differs from the key saved for this endpoint.");
            return;
        }
        PublishHandoffFile(path, ByteString.CopyFromUtf8(groupId));
    }

    private string HandoffDirectory => LocalMultiplayerHeroCheckpoint.DirectoryFor(root);

    private IEnumerable<string> HandoffPaths(LocalMenuHero hero)
        => Directory.Exists(HandoffDirectory)
            ? Directory.EnumerateFiles(HandoffDirectory, hero.Id.ToString("N") + ".*handoff*")
                .Where(path => path.EndsWith(".handoff", StringComparison.Ordinal)
                    || path.EndsWith(".conflict", StringComparison.Ordinal) || path.EndsWith(".ancestors", StringComparison.Ordinal))
            : [];

    private string HandoffPath(LocalMenuHero hero, string groupId)
        => LocalMultiplayerHeroCheckpoint.IsDigest(groupId)
            ? Path.Combine(HandoffDirectory, $"{hero.Id:N}.{groupId}.handoff")
            : throw new InvalidDataException("The multiplayer trust group identity is invalid.");

    public ByteString ReadHandoff(LocalMenuHero hero, string groupId)
    {
        if (hero.Mode != GameMode.Multiplayer) return ByteString.Empty;
        var handoff = ReadHandoffFile(HandoffPath(hero, groupId));
        if (handoff.IsEmpty) return handoff;
        var saved = MultiplayerHeroHandoff.ReadPayload(handoff);
        return saved.GroupId == groupId && saved.OwnerKeyId == hero.OwnerKeyId()
            ? handoff : ByteString.Empty;
    }

    internal RosterHandoff? ReadHandoffForAdmission(LocalMenuHero hero, string groupId)
    {
        var receipt = ReadHandoff(hero, groupId);
        return receipt.IsEmpty ? null : new(receipt, ReadObservedAncestors(HandoffPath(hero, groupId), receipt));
    }

    public uint HandoffCharacterLevel(LocalMenuHero hero)
        => HandoffPaths(hero).Where(path => path.EndsWith(".handoff", StringComparison.Ordinal))
            .Select(ReadHandoffFile).Where(handoff => !handoff.IsEmpty)
            .Select(handoff => MultiplayerHeroHandoff.ReadPayload(handoff).Hero.CharacterLevel).DefaultIfEmpty(1U).Max();

    private static ByteString ReadHandoffFile(string path)
    {
        try {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (file.Length is <= 0 or > MultiplayerHeroHandoff.MaximumBytes)
                throw new InvalidDataException("The saved multiplayer hero handoff has an invalid size.");
            return ByteString.FromStream(file);
        } catch (Exception absent) when (absent is FileNotFoundException or DirectoryNotFoundException) {
            return ByteString.Empty;
        }
    }

    public async Task<string?> LeaveWithHandoffAsync(LocalMenuHero hero, AuthoritativeClient client, CancellationToken cancellationToken)
    {
        var groupId = client.VerifiedMultiplayerHeroGroupId
            ?? throw new InvalidOperationException("The multiplayer hero host is not authenticated.");
        var admitted = client.AdmittedRosterHandoff;
        var reply = await client.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, cancellationToken).ConfigureAwait(false);
        if (!reply.Accepted)
            throw new InvalidOperationException(reply.Detail);
        return SaveHandoff(hero, groupId, reply.MultiplayerHeroHandoff, admitted);
    }

    /** Called under the existing hero lease, before the client releases the departing session. */
    private string? SaveHandoff(LocalMenuHero hero, string groupId, ByteString handoff, RosterHandoff? admitted)
    {
        var saved = MultiplayerHeroHandoff.ReadPayload(handoff);
        if (hero.Mode != GameMode.Multiplayer || saved.GroupId != groupId || saved.OwnerKeyId != hero.OwnerKeyId())
            throw new InvalidDataException("The multiplayer handoff does not match the selected roster hero and trust group.");

        var path = HandoffPath(hero, groupId);
        using var lease = Acquire(path);
        var previous = ReadHandoffFile(path);
        var incoming = saved.Hero.History();
        var observed = ObserveLegacyAncestors(saved, incoming, admitted);
        if (!previous.IsEmpty) {
            var current = MultiplayerHeroHandoff.ReadPayload(previous).Hero.History()
                .WithEarlierAncestors(ReadObservedAncestors(path, previous));
            var comparison = current.CompareIncoming(incoming.WithEarlierAncestors(observed));
            if (comparison is MultiplayerHeroProgress.Same or MultiplayerHeroProgress.Earlier)
                return null;
            if (comparison == MultiplayerHeroProgress.Conflict) {
                PublishObservedAncestors(path, handoff, observed);
                PublishHandoffFile(path + "." + incoming.Head + ".conflict", handoff);
                return MultiplayerHeroHistory.ConflictMessage;
            }
        }
        PublishObservedAncestors(path, handoff, observed);
        PublishHandoffFile(path, handoff);
        if (!previous.IsEmpty)
            TryDeleteArchive(ObservedAncestorsPath(path, previous));
        return null;
    }

    private static IReadOnlyList<string> ObserveLegacyAncestors(MultiplayerHeroHandoff saved,
        MultiplayerHeroHistory incoming, RosterHandoff? admitted)
    {
        if (admitted is null || saved.Hero.HandoffEarlierAncestors is not null) return [];
        var before = MultiplayerHeroHandoff.ReadPayload(admitted.Receipt);
        if (saved.Revision <= before.Revision || saved.GroupId != before.GroupId || saved.OwnerKeyId != before.OwnerKeyId
            || saved.Hero.ModuleId != before.Hero.ModuleId || saved.Hero.ContentHash != before.Hero.ContentHash
            || saved.Hero.RulesetHash != before.Hero.RulesetHash)
            return [];

        var history = before.Hero.History().WithEarlierAncestors(admitted.ObservedAncestors);
        if (incoming.Head == history.Head) return [];
        // A pre-lineage host acknowledged this exact admission and then saved a newer revision.
        // Use that connection's base, which can differ from the newer copy now on disk.
        if (saved.Hero.HandoffAncestors is null) return history.ChildAncestors();
        return incoming.Ancestors.Contains(history.Head)
            ? history.Ancestors.Except(incoming.Ancestors, StringComparer.Ordinal).ToArray() : [];
    }

    private static string ObservedAncestorsPath(string path, ByteString receipt)
        => path + "." + Convert.ToHexString(SHA256.HashData(receipt.Span)).ToLowerInvariant() + ".ancestors";

    private static IReadOnlyList<string> ReadObservedAncestors(string path, ByteString receipt)
    {
        var data = ReadHandoffFile(ObservedAncestorsPath(path, receipt));
        return data.IsEmpty ? [] : JsonSerializer.Deserialize<string[]>(data.Span)
            ?? throw new InvalidDataException("The saved multiplayer ancestry is invalid.");
    }

    private static void PublishObservedAncestors(string path, ByteString receipt, IReadOnlyList<string> observed)
    {
        if (observed.Count == 0) return;
        var data = JsonSerializer.SerializeToUtf8Bytes(observed);
        if (data.Length > MultiplayerHeroHandoff.MaximumBytes - receipt.Length)
            throw new InvalidDataException("The multiplayer hero history exceeds the handoff size limit.");
        // Publish the receipt-keyed proof first. A crash leaves the previous receipt's proof readable.
        PublishHandoffFile(ObservedAncestorsPath(path, receipt), ByteString.CopyFrom(data));
    }

    private static void PublishHandoffFile(string path, ByteString handoff)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var pending = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                handoff.WriteTo(file);
                file.Flush(flushToDisk: true);
            }
            File.Move(pending, path, overwrite: true);
        } finally {
            File.Delete(pending);
        }
    }

    public string SavePath(LocalMenuHero hero) => Path.Combine(root, "saves", hero.Id.ToString("N") + ".zip");
    public bool HasSave(LocalMenuHero hero)
    {
        if (hero.Mode != GameMode.SinglePlayer) return false;
        var path = SavePath(hero);
        return File.Exists(path) || File.Exists(path + ".deleted") && Read().Contains(hero);
    }

    private static void TryDeleteArchive(string path)
    {
        try { File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            // The roster no longer refers to the orphan and its ID will not be reused.
        }
    }

    public IDisposable Lease(LocalMenuHero hero)
    {
        var lease = Acquire(SavePath(hero));
        try {
            if (!Read().Contains(hero)) throw new InvalidDataException("The hero is no longer in this roster.");
            var path = SavePath(hero);
            // Recover a save moved aside by a deletion before the roster was committed
            // by a client using the previous ordering.
            if (!File.Exists(path) && File.Exists(path + ".deleted"))
                File.Move(path + ".deleted", path);
            return lease;
        } catch {
            lease.Dispose();
            throw;
        }
    }

    private static ClientSettingsWriteLease Acquire(string path)
        => ClientSettingsWriteLease.Acquire(path, TimeSpan.Zero)
            ?? throw new IOException("This character or roster is already in use.");

    private List<LocalMenuHero> Read()
    {
        if (!File.Exists(RosterPath)) return [];
        try {
            using var file = new FileStream(RosterPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var roster = JsonSerializer.Deserialize<List<LocalMenuHero>>(file)
                ?? throw new InvalidDataException("The hero roster is empty.");
            if (roster.Count > 2 * MaximumHeroes || roster.Any(hero => hero is null || hero.Id == Guid.Empty
                || hero.PrivateToken == Guid.Empty || hero.ClassId > 5
                || hero.Mode is not (GameMode.SinglePlayer or GameMode.Multiplayer)
                || !(hero.Mode == GameMode.Multiplayer ? NativeHeroNameRules.IsValid(hero.Name)
                    : NativeHeroNameRules.IsValidSavedName(hero.Name)))
                || roster.Select(hero => hero.Id).Distinct().Count() != roster.Count)
                throw new InvalidDataException("The hero roster contains an invalid character.");
            return roster;
        } catch (JsonException error) {
            throw new InvalidDataException("The hero roster could not be read.", error);
        }
    }

    private void Write(List<LocalMenuHero> roster)
    {
        var temporary = RosterPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(file, roster);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, RosterPath, overwrite: true);
        } finally {
            File.Delete(temporary);
        }
    }
}
