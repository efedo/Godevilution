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

/** The selhero stat block (SelheroSetStats): character level and base attributes at the hero's last save or exit. */
public sealed record LocalHeroStats(uint Level, int Strength, int Magic, int Dexterity, int Vitality)
{
    internal bool IsValid => Level is >= 1 and <= 50 && Strength is >= 0 and <= 255 && Magic is >= 0 and <= 255
        && Dexterity is >= 0 and <= 255 && Vitality is >= 0 and <= 255;
}

internal sealed record MultiplayerRosterAdmission(LocalHeroRoster Roster, LocalMenuHero Hero, string Endpoint)
{
    internal void VerifyHost(string groupId) => Roster.VerifyHost(Endpoint, groupId);
    internal ByteString ReadHandoff(string groupId) => Roster.ReadHandoff(Hero, groupId);
}

/** Local roster names and credentials. World and hero progress come only from authoritative saves. */
public sealed class LocalHeroRoster(string directory)
{
    // Native MAX_CHARACTERS is per single/multiplayer roster.
    public const int MaximumHeroes = 99;
    private readonly string root = Path.GetFullPath(directory);

    private string RosterPath => Path.Combine(root, "heroes.json");
    // Kept beside heroes.json so the roster's bytes, and older clients reading them, are unchanged.
    private string StatsPath => Path.Combine(root, "hero-stats.json");
    // Native save numbers by hero, beside the roster for the same reason. A hero not listed takes the first free number.
    private string SlotsPath => Path.Combine(root, "hero-slots.json");

    /** The hero's last recorded stats; null when none were recorded or the side file is unreadable. */
    public LocalHeroStats? Stats(LocalMenuHero hero)
        => ReadStats().TryGetValue(hero.Id, out var stats) && stats is { IsValid: true } ? stats : null;

    /** Records the stats shown in the hero list. Best effort: a busy or unwritable side file keeps the old values. */
    public void RecordStats(LocalMenuHero hero, LocalHeroStats stats)
    {
        if (!stats.IsValid) return;
        try {
            using var lease = Acquire(StatsPath);
            var known = Read().Select(entry => entry.Id).ToHashSet();
            var all = ReadStats().Where(entry => known.Contains(entry.Key)).ToDictionary();
            if (!known.Contains(hero.Id) || all.TryGetValue(hero.Id, out var current) && current == stats) return;
            all[hero.Id] = stats;
            WriteStats(all);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException) {
        }
    }

    private Dictionary<Guid, LocalHeroStats> ReadStats() => ReadSideFile<LocalHeroStats>(StatsPath);

    private void WriteStats(Dictionary<Guid, LocalHeroStats> stats) => WriteSideFile(StatsPath, stats);

    private static Dictionary<Guid, T> ReadSideFile<T>(string path)
    {
        try {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<Dictionary<Guid, T>>(file) ?? [];
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) {
            return [];
        }
    }

    private static void WriteSideFile<T>(string path, Dictionary<Guid, T> values)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(file, values);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
        } finally {
            File.Delete(temporary);
        }
    }

    /**
     * Each hero's save number, counted per mode as native's single and multiplayer saves are. Recorded numbers stand;
     * the others (a roster older than the side file) take the lowest free one in roster order, as
     * pfile_ui_get_first_unused_save_num gives a new hero the slot a deleted one left.
     */
    private static Dictionary<Guid, int> Slots(IReadOnlyList<LocalMenuHero> roster, IReadOnlyDictionary<Guid, int> recorded)
    {
        var slots = new Dictionary<Guid, int>();
        var used = new HashSet<(GameMode, int)>();
        foreach (var hero in roster)
            if (recorded.TryGetValue(hero.Id, out var slot) && slot is >= 0 and < MaximumHeroes && used.Add((hero.Mode, slot)))
                slots[hero.Id] = slot;
        foreach (var hero in roster) {
            if (slots.ContainsKey(hero.Id)) continue;
            var slot = 0;
            while (!used.Add((hero.Mode, slot))) slot++;
            slots[hero.Id] = slot;
        }
        return slots;
    }

    /** Best effort: without the side file the list only loses the gaps deleted heroes left. */
    private void WriteSlots(Dictionary<Guid, int> slots)
    {
        try {
            WriteSideFile(SlotsPath, slots);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
        }
    }

    public IReadOnlyList<LocalMenuHero> List(GameMode mode)
        => Read().Where(hero => hero.Mode == mode).OrderBy(hero => hero.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    /** pfile_ui_set_hero_infos adds the heroes by save number and selhero_Init reverses them: the highest number first. */
    public IReadOnlyList<LocalMenuHero> ListByNativeSlot(GameMode mode)
    {
        var roster = Read();
        var slots = Slots(roster, ReadSideFile<int>(SlotsPath));
        return roster.Where(hero => hero.Mode == mode).OrderByDescending(hero => slots[hero.Id]).ToArray();
    }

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
        var slots = Slots(roster, ReadSideFile<int>(SlotsPath));
        Write(roster);
        WriteSlots(slots);
        return entry;
    }

    public void Delete(LocalMenuHero hero)
    {
        using var heroLease = Acquire(SavePath(hero));
        using var rosterLease = Acquire(RosterPath);
        var roster = Read();
        // Numbered before the removal, so the heroes above the deleted one keep theirs.
        var slots = Slots(roster, ReadSideFile<int>(SlotsPath));
        if (!roster.Remove(hero)) throw new InvalidDataException("The hero is no longer in this roster.");
        // The roster is the commit point. Interrupted cleanup can leave an orphan,
        // but an entry that remains visible always has its original save.
        Write(roster);
        slots.Remove(hero.Id);
        WriteSlots(slots);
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
        var reply = await client.RequestSessionMenuAsync(SessionMenuOperation.LeaveGame, cancellationToken).ConfigureAwait(false);
        if (!reply.Accepted)
            throw new InvalidOperationException(reply.Detail);
        return SaveHandoff(hero, groupId, reply.MultiplayerHeroHandoff);
    }

    /** Called under the existing hero lease, before the client releases the departing session. */
    private string? SaveHandoff(LocalMenuHero hero, string groupId, ByteString handoff)
    {
        var saved = MultiplayerHeroHandoff.ReadPayload(handoff);
        if (hero.Mode != GameMode.Multiplayer || saved.GroupId != groupId || saved.OwnerKeyId != hero.OwnerKeyId())
            throw new InvalidDataException("The multiplayer handoff does not match the selected roster hero and trust group.");

        var path = HandoffPath(hero, groupId);
        using var lease = Acquire(path);
        var previous = ReadHandoffFile(path);
        var incoming = saved.Hero.History();
        if (!previous.IsEmpty) {
            // The receipt itself must prove descent. Legacy hosts may have ignored the offered hero.
            var current = MultiplayerHeroHandoff.ReadPayload(previous).Hero.History();
            var comparison = current.CompareIncoming(incoming);
            if (comparison is MultiplayerHeroProgress.Same or MultiplayerHeroProgress.Earlier)
                return null;
            if (comparison == MultiplayerHeroProgress.Conflict) {
                PublishHandoffFile(path + "." + incoming.Head + ".conflict", handoff);
                return MultiplayerHeroHistory.ConflictMessage;
            }
        }
        PublishHandoffFile(path, handoff);
        return null;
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
