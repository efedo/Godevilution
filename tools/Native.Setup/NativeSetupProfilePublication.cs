using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Godevilution.Tools.Setup;

/** Durable setup-only transaction. Pending work rolls back before reuse; sessions never enter staging or backups. */
public static class NativeSetupProfilePublication
{
    private const string JournalName = ".profile-publication.json";
    private const string TransactionPrefix = ".profile-publication-";
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private sealed record Entry(string Name, bool Existed);
    private sealed record Journal(int FormatVersion, string Transaction, string Target, Entry[] Entries, bool Committed);

    internal static IDisposable? LockForReuse(string setupRoot)
    {
        if (!Directory.Exists(setupRoot)) return null;
        var handle = Lock(setupRoot);
        try { RecoverLocked(Path.GetFullPath(setupRoot), null); return handle; }
        catch { handle.Dispose(); throw; }
    }

    /** Fault callbacks run after each durable boundary, and may terminate publication without unwinding its on-disk state. */
    public static string Publish(string setupRoot, string builtProfile, Action<string>? fault = null)
    {
        setupRoot = Path.GetFullPath(setupRoot); builtProfile = Path.GetFullPath(builtProfile);
        Directory.CreateDirectory(setupRoot);
        using var handle = Lock(setupRoot, fault);
        RecoverLocked(setupRoot, null);
        return PublishLocked(setupRoot, builtProfile, fault);
    }

    internal static string PublishLocked(string setupRoot, string builtProfile, Action<string>? fault = null)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(builtProfile, NativeSetupBuilder.TownProfileFileName)));
        var hash = document.RootElement.GetProperty("contentManifestHash").GetString();
        if (hash is not { Length: 64 } || hash.Any(c => !char.IsAsciiHexDigit(c))) throw new InvalidDataException("Invalid compiled profile content hash.");
        var targetName = NativeSetupBuilder.ProfilePrefix + hash[..16];
        var target = Path.Combine(setupRoot, targetName);
        var entries = Directory.GetFileSystemEntries(builtProfile).OrderBy(p => Path.GetFileName(p) == NativeSetupBuilder.TownProfileFileName ? 1 : 0)
            .ThenBy(p => p, StringComparer.Ordinal).Select(p => {
                var name = Path.GetFileName(p); ValidateName(name);
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Compiled profiles cannot contain reparse points.");
                return new Entry(name, Path.Exists(Path.Combine(target, name)));
            }).ToArray();
        var transactionName = TransactionPrefix + Guid.NewGuid().ToString("N");
        var transaction = Path.Combine(setupRoot, transactionName);
        var journal = new Journal(1, transactionName, targetName, entries, false);
        Validate(journal);
        Directory.CreateDirectory(transaction);
        fault?.Invoke("TransactionCreated");
        WriteJournal(setupRoot, journal, fault, "Intent");
        // The journal and complete staged payload live outside Build's finally-cleaned temporary directory.
        var payload = Directory.CreateDirectory(Path.Combine(transaction, "new")).FullName;
        foreach (var entry in entries) {
            Copy(Path.Combine(builtProfile, entry.Name), Path.Combine(payload, entry.Name));
            fault?.Invoke("Staged:" + entry.Name);
        }
        Directory.CreateDirectory(target);
        var backup = Directory.CreateDirectory(Path.Combine(transaction, "old")).FullName;
        foreach (var entry in entries) {
            var destination = Path.Combine(target, entry.Name);
            if (entry.Existed) Move(destination, Path.Combine(backup, entry.Name));
            fault?.Invoke("BackedUp:" + entry.Name);
            Move(Path.Combine(payload, entry.Name), destination);
            fault?.Invoke("Installed:" + entry.Name);
        }
        fault?.Invoke("BeforeCommit");
        WriteJournal(setupRoot, journal with { Committed = true }, fault, "Commit");
        Cleanup(setupRoot, journal, fault);
        return target;
    }

    /** A fresh process needs only the journal and filesystem, never a retained in-memory publication cursor. */
    public static void Recover(string setupRoot, Action<string>? fault = null)
    {
        if (!Directory.Exists(setupRoot)) return;
        using var handle = Lock(setupRoot, fault);
        RecoverLocked(Path.GetFullPath(setupRoot), fault);
    }

    private static FileStream Lock(string root, Action<string>? fault = null)
        => LockFile(Path.Combine(root, ".profile-publication.lock"), fault);

    internal static FileStream LockFile(string path, Action<string>? fault = null)
    {
        var wait = Stopwatch.StartNew();
        while (true) {
            try { return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (File.Exists(path) && wait.Elapsed < TimeSpan.FromSeconds(30)) {
                fault?.Invoke("WaitingForLock");
                Thread.Sleep(25);
            }
        }
    }

    private static void RecoverLocked(string root, Action<string>? fault)
    {
        var path = Path.Combine(root, JournalName);
        // An unpublished intent may be truncated by process death. No target changes precede its atomic rename.
        if (!File.Exists(path)) File.Delete(path + ".tmp");
        if (File.Exists(path)) {
            var journal = JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(path), Json) ?? throw new InvalidDataException("Empty profile publication journal.");
            Validate(journal);
            var target = Path.Combine(root, journal.Target);
            var backup = Path.Combine(root, journal.Transaction, "old");
            if (!journal.Committed) {
                foreach (var entry in journal.Entries.Reverse()) {
                    var old = Path.Combine(backup, entry.Name);
                    var destination = Path.Combine(target, entry.Name);
                    if (Path.Exists(old)) {
                        Delete(destination);
                        fault?.Invoke("Cleared:" + entry.Name);
                        Move(old, destination);
                    }
                    else if (!entry.Existed) Delete(destination);
                    fault?.Invoke("Restored:" + entry.Name);
                }
            }
            Cleanup(root, journal, fault);
        }
        // Only an interruption before intent publication can orphan a transaction with no journal; published data was untouched.
        foreach (var directory in Directory.GetDirectories(root, TransactionPrefix + "*"))
            if (Guid.TryParseExact(Path.GetFileName(directory)[TransactionPrefix.Length..], "N", out _)) Delete(directory);
    }

    private static void WriteJournal(string root, Journal journal, Action<string>? fault, string phase)
    {
        var path = Path.Combine(root, JournalName);
        using (var stream = new FileStream(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None)) {
            stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(journal, Json) + "\r\n"));
            stream.Flush(flushToDisk: true);
        }
        fault?.Invoke(phase + "Flushed");
        File.Move(path + ".tmp", path, overwrite: true);
        fault?.Invoke(phase + "Published");
    }

    private static void Cleanup(string root, Journal journal, Action<string>? fault)
    {
        Delete(Path.Combine(root, journal.Transaction));
        fault?.Invoke("TransactionRemoved");
        File.Delete(Path.Combine(root, JournalName)); File.Delete(Path.Combine(root, JournalName + ".tmp"));
        fault?.Invoke("JournalRemoved");
    }

    private static void Validate(Journal journal)
    {
        if (journal.FormatVersion != 1 || journal.Transaction is null || journal.Target is null || !journal.Transaction.StartsWith(TransactionPrefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(journal.Transaction[TransactionPrefix.Length..], "N", out _)
            || !journal.Target.StartsWith(NativeSetupBuilder.ProfilePrefix, StringComparison.Ordinal)
            || journal.Target.Length != NativeSetupBuilder.ProfilePrefix.Length + 16
            || journal.Target[NativeSetupBuilder.ProfilePrefix.Length..].Any(c => !char.IsAsciiHexDigit(c))
            || journal.Entries is not { Length: > 0 and <= 32 }
            || journal.Entries.Any(e => e is null)
            || journal.Entries.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != journal.Entries.Length)
            throw new InvalidDataException("Invalid profile publication journal.");
        foreach (var entry in journal.Entries) ValidateName(entry.Name);
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.TrimEnd(' ', '.') != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || name.Equals("sessions", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Profile publication may only own compiled top-level entries, never sessions.");
    }
    private static void Move(string source, string target)
    {
        if (Directory.Exists(source)) Directory.Move(source, target); else File.Move(source, target);
    }
    private static void Delete(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, true); else if (File.Exists(path)) File.Delete(path);
    }
    private static void Copy(string source, string target)
    {
        if ((File.GetAttributes(source) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Profile publication cannot copy reparse points.");
        if (Directory.Exists(source)) {
            Directory.CreateDirectory(target);
            foreach (var entry in Directory.GetFileSystemEntries(source)) Copy(entry, Path.Combine(target, Path.GetFileName(entry)));
        } else {
            using var input = File.OpenRead(source);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            input.CopyTo(output); output.Flush(flushToDisk: true);
        }
    }
}
