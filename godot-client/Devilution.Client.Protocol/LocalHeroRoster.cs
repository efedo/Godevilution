using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed record LocalMenuHero(Guid Id, string Name, uint ClassId, GameMode Mode, Guid PrivateToken)
{
    /** Keep multiplayer progression on its server without reusing a bearer credential on other endpoints. */
    public string TokenForMultiplayerHost(string host, int port)
        => Convert.ToHexString(HMACSHA256.HashData(PrivateToken.ToByteArray(), Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"{host.Trim().ToUpperInvariant()}:{port}")))).ToLowerInvariant();
}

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
        if (!NativeHeroNameRules.IsValid(name))
            throw new InvalidDataException("Enter a valid native character name without spaces or reserved characters.");
        if (classId > 5 || mode is not (GameMode.SinglePlayer or GameMode.Multiplayer))
            throw new InvalidDataException("Choose an available class and game mode.");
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
        var path = SavePath(hero);
        var retired = path + ".deleted";
        var hasSave = File.Exists(path);
        if (hasSave) File.Move(path, retired, overwrite: true);
        try {
            Write(roster);
        } catch {
            if (hasSave) File.Move(retired, path);
            throw;
        }
        if (hasSave) File.Delete(retired);
    }

    public string SavePath(LocalMenuHero hero) => Path.Combine(root, "saves", hero.Id.ToString("N") + ".zip");
    public bool HasSave(LocalMenuHero hero) => hero.Mode == GameMode.SinglePlayer && File.Exists(SavePath(hero));

    public IDisposable Lease(LocalMenuHero hero)
    {
        var lease = Acquire(SavePath(hero));
        try {
            if (!Read().Contains(hero)) throw new InvalidDataException("The hero is no longer in this roster.");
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
                || hero.PrivateToken == Guid.Empty || hero.ClassId > 5 || !NativeHeroNameRules.IsValid(hero.Name)
                || hero.Mode is not (GameMode.SinglePlayer or GameMode.Multiplayer))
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
