using System.Security.Cryptography;
using System.Text;

namespace Devilution.Client.PresentationAssets;

/** Client-owned discovery, keyed to the same viewer on a freshly resumed host. No gameplay state. */
internal static class NativeAutomapSave
{
    private const int LastLevel = 16;
    private const int RecordBytes = NativeAutomapTables.CellCount + 1;
    private static ReadOnlySpan<byte> Magic => "GMAP1"u8;

    // The launcher gives each Godot process a fresh user:// directory. Keep
    // discovery beside the durable bookmark, including when a session is copied.
    internal static string PathForViewer(string? bookmark, string userDirectory, string sessionToken, uint viewer)
    {
        var directory = string.IsNullOrWhiteSpace(bookmark) ? userDirectory
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(bookmark))!, "automap");
        return Path.Combine(directory, FileName(sessionToken, viewer));
    }

    private static string FileName(string sessionToken, uint viewer)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            FormattableString.Invariant($"{sessionToken}\n{viewer}")))).ToLowerInvariant() + ".bin";

    internal static Dictionary<uint, NativeMapDiscovery[]> Read(string path)
    {
        if (!File.Exists(path)) return [];
        using var file = File.OpenRead(path);
        var size = file.Length - Magic.Length;
        if (size < 0 || size > LastLevel * RecordBytes || size % RecordBytes != 0) return [];
        Span<byte> header = stackalloc byte[Magic.Length];
        file.ReadExactly(header);
        if (!header.SequenceEqual(Magic)) return [];
        var levels = new Dictionary<uint, NativeMapDiscovery[]>();
        Span<byte> row = stackalloc byte[RecordBytes];
        for (var i = 0; i < size / RecordBytes; i++) {
            file.ReadExactly(row);
            if (row[0] is < 1 or > LastLevel || levels.ContainsKey(row[0])) return [];
            var cells = new NativeMapDiscovery[NativeAutomapTables.CellCount];
            for (var j = 0; j < cells.Length; j++) {
                if (row[j + 1] > (byte)NativeMapDiscovery.Self) return [];
                cells[j] = (NativeMapDiscovery)row[j + 1];
            }
            levels.Add(row[0], cells);
        }
        return levels;
    }

    internal static void Write(string path, IReadOnlyDictionary<uint, NativeMapDiscovery[]> levels)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var file = File.Create(temp)) {
                file.Write(Magic);
                Span<byte> row = stackalloc byte[RecordBytes];
                foreach (var (level, cells) in levels) {
                    if (level is < 1 or > LastLevel) continue;
                    row[0] = (byte)level;
                    for (var j = 0; j < cells.Length; j++) row[j + 1] = (byte)cells[j];
                    file.Write(row);
                }
            }
            File.Move(temp, path, overwrite: true);
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
