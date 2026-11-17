using System.Collections.ObjectModel;

namespace Devilution.Diablo;

/** Setup-owned L4 DUN words. The server never opens an archive or discovers files during generation. */
public sealed class AuthoritativeHellSetPieceCatalog
{
    public static IReadOnlyList<string> SourcePaths { get; } = Array.AsReadOnly(new[] {
        "diab1", "diab2a", "diab2b", "diab3a", "diab3b", "diab4a", "diab4b", "vile1", "warlord", "warlord2",
    }.Select(n => $"levels/l4data/{n}.dun").ToArray());
    private readonly IReadOnlyDictionary<string, IReadOnlyList<ushort>> files;
    public AuthoritativeHellSetPieceCatalog(IReadOnlyDictionary<string, IReadOnlyList<ushort>> files)
    {
        if (files.Count != SourcePaths.Count || SourcePaths.Any(p => !files.ContainsKey(p)))
            throw new InvalidDataException("Hell generation requires its complete native set dungeon inputs.");
        var owned = new Dictionary<string, IReadOnlyList<ushort>>(StringComparer.Ordinal);
        foreach (var path in SourcePaths) {
            var words = files[path];
            if (words.Count < 2 || words[0] is 0 or > 40 || words[1] is 0 or > 40
                || words.Count < 2 + words[0] * words[1] || words.Count > 2 + words[0] * words[1] * 17
                || words.Skip(2).Take(words[0] * words[1]).Any(w => w > 137))
                throw new InvalidDataException("Hell set dungeon has an invalid native coarse layer or size.");
            owned.Add(path, Array.AsReadOnly(words.ToArray()));
        }
        this.files = new ReadOnlyDictionary<string, IReadOnlyList<ushort>>(owned);
    }
    public IReadOnlyList<ushort> Get(string name) => files["levels/l4data/" + name + ".dun"];
}
