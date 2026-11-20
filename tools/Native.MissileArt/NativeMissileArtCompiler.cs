using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativeTownerArt;
using Godevilution.Tools.Archive;

namespace Devilution.Tools.NativeMissileArt;

public sealed record NativeMissileImportOptions(string SourceRoot, string TextDataRoot, IReadOnlyList<string> ProfileDirectories,
    string OutputRoot, NativeArchiveSource? Archive = null, string? MonsterMissilesTable = null, NativeArchiveSource? PlayerStatusArchive = null);
public sealed record NativeMissileUniqueTranslation(int UniqueType, string Location, string Path, IReadOnlyList<int>? Graphics = null);
public sealed record NativeMissileImportResult(string OutputDirectory, string PackId, int Graphics);

/** MissileFileData::LoadGFX: lists for one group, name1..name16 CL2 lists otherwise. All named base-game sheets are required. */
public static class NativeMissileArtCompiler
{
    public const string CatalogFileName = "native-missile-catalog.json";
    /** GOG stores the separately owned Reflect sheet alongside Diablo or in its hellfire child. Only presentation reads it. */
    public static string? FindPlayerStatusArchive(string archivePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(archivePath))!;
        foreach (var path in new[] { "hellfire.mpq", "HELLFIRE.MPQ", "hellfire/hellfire.mpq", "Hellfire/hellfire.mpq" }) {
            var candidate = Path.Combine(directory, path);
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }
    public static NativeMissileImportResult Import(NativeMissileImportOptions o)
        => Import(o, NativeMonsterArtProfiles.Load(o.ProfileDirectories));

    internal static NativeMissileImportResult Import(NativeMissileImportOptions o, NativeMonsterProfileSelection selection)
    {
        var table = TsvTable.Parse("monsters/unique_monstdat.tsv", File.ReadAllText(Path.Combine(o.TextDataRoot, "monsters", "unique_monstdat.tsv"))).Rows;
        var monsters = TsvTable.Parse("monsters/monstdat.tsv", File.ReadAllText(Path.Combine(o.TextDataRoot, "monsters", "monstdat.tsv"))).Rows;
        var bindingFile = o.MonsterMissilesTable ?? Path.GetFullPath(Path.Combine(o.TextDataRoot, "..", "..", "server", "content", "base", "monster_missiles.tsv"));
        var emitters = TsvTable.Parse("monster_missiles.tsv", File.ReadAllText(bindingFile)).Rows;
        var native = TsvTable.Parse("missiles/misdat.tsv", File.ReadAllText(Path.Combine(o.TextDataRoot, "missiles", "misdat.tsv"))).Rows.ToDictionary(r => r.Required("id"), StringComparer.Ordinal);
        var translations = selection.UniqueTypes.Select(u => {
            if ((uint)u.UniqueType >= table.Count) throw new InvalidDataException("Invalid missile source unique type.");
            if ((uint)u.Type >= monsters.Count) throw new InvalidDataException("Invalid missile source monster type.");
            var ai = table[u.UniqueType]["ai"] is { Length: > 0 } uniqueAi ? uniqueAi : monsters[u.Type].Required("ai");
            var baseAi = monsters[u.Type].Required("ai");
            var graphics = new HashSet<int>(); var included = new HashSet<string>(StringComparer.Ordinal); var active = new HashSet<string>(StringComparer.Ordinal);
            foreach (var emitter in emitters.Where(row => row.Required("native_ai") == ai || row.Required("native_ai") == baseAi))
                Include(emitter.Required("missile_id"));
            // CounselorAi casts both halves directly on an adjacent target.
            if (ai == "Counselor" || baseAi == "Counselor") {
                Include("FlashBottom");
                Include("FlashTop");
            }
            if (graphics.Count == 0) return null;
            var trn = table[u.UniqueType].Required("trn").Replace('\\', '/');
            if (!NativeSpriteCatalogFormat.IsPath(trn)) throw new InvalidDataException("Unsafe unique missile TRN path.");
            return new NativeMissileUniqueTranslation(u.UniqueType, u.Location, $"monsters/monsters/{trn}.trn", graphics.Order().ToArray());
            void Include(string missile)
            {
                if (active.Contains(missile)) throw new InvalidDataException("Native missile expiry metadata contains a cycle.");
                if (!included.Add(missile) || !native.TryGetValue(missile, out var data)) return; // Hellfire graphics are outside the base pack.
                active.Add(missile);
                var symbol = NativeMonsterGraphic(u.Type, data["graphic"]);
                if (NativeMissileGraphics.TryGet(symbol, out var definition)) {
                    graphics.Add(definition.Id);
                    // These native process functions switch an existing missile instead of creating an expiry missile.
                    if (symbol is "Fireball" or "Elemental") graphics.Add((int)NativeMissileGraphic.BigExplosion);
                    if (symbol == "ChargedBolt") graphics.Add((int)NativeMissileGraphic.Lightning);
                }
                if (data["onExpiryMissile"] is { Length: > 0 } expiry) Include(expiry);
                // These native processors call AddMissile with the original monster source.
                // The resulting unique translation must be imported even without an expiry-table entry.
                if (data["processFn"] == "ProcessAcidSplate") Include("AcidPuddle");
                if (data["processFn"] == "ProcessInfernoControl") Include("Inferno");
                active.Remove(missile);
            }
        }).Where(t => t is not null).Select(t => t!).ToArray();
        var bindings = selection.Bindings.Select(b => new NativeSpriteBinding(b.ContentManifestHash, b.LevelId, b.Location)).ToArray();
        return Import(o with { MonsterMissilesTable = bindingFile }, bindings, translations);
    }
    /** missiles.cpp AddGenericMagicMissile/AddMissileExplosion choose colour by the source's base type. */
    internal static string NativeMonsterGraphic(int type, string graphic)
    {
        var colour = type switch { 102 => "Blue", 103 => "Red", 104 => "Yellow", _ => "" };
        return graphic switch {
            "BloodStar" => "BloodStar" + colour,
            "BloodStarExplosion" => "BloodStar" + colour + "Explosion",
            _ => graphic,
        };
    }

    internal static NativeMissileImportResult Import(NativeMissileImportOptions o, IReadOnlyList<NativeSpriteBinding> bindings, IReadOnlyList<NativeMissileUniqueTranslation>? uniques = null)
    {
        var path = Path.Combine(o.TextDataRoot, "missiles", "missile_sprites.tsv"); var bytes = File.ReadAllBytes(path);
        var rows = TsvTable.Parse("missiles/missile_sprites.tsv", System.Text.Encoding.UTF8.GetString(bytes)).Rows;
        if (rows.Count != NativeMissileGraphics.All.Count) throw new InvalidDataException("Native missile metadata row count changed.");
        using var pack = new NativeSpritePackWriter(o.SourceRoot, o.OutputRoot, "missiles", bindings, o.Archive);
        pack.Track("metadata/missile_sprites.tsv", bytes); var count = 0;
        if (o.MonsterMissilesTable is not null) pack.Track("metadata/monster_missiles.tsv", File.ReadAllBytes(o.MonsterMissilesTable));
        foreach (var metadata in new[] { "missiles/misdat.tsv", "monsters/monstdat.tsv", "monsters/unique_monstdat.tsv" })
            if (File.Exists(Path.Combine(o.TextDataRoot, metadata))) pack.Track("metadata/" + metadata, File.ReadAllBytes(Path.Combine(o.TextDataRoot, metadata)));
        var infra = pack.Read("plrgfx/infra.trn");
        if (infra.Length != 256) throw new InvalidDataException("Invalid native Infravision TRN.");
        var translations = new Dictionary<NativeMissileUniqueTranslation, byte[]>();
        foreach (var unique in uniques ?? []) {
            if (unique.UniqueType is < 0 or > 99 || !bindings.Any(b => b.Location == unique.Location)) throw new InvalidDataException("Invalid unique missile source binding.");
            var trn = pack.Read(unique.Path);
            if (trn.Length != 256) throw new InvalidDataException($"Invalid unique missile TRN: {unique.Path}");
            translations.Add(unique, trn);
        }
        for (var id = 0; id < rows.Count; id++) {
            var row = rows[id]; var d = NativeMissileGraphics.All[id];
            if (row.Required("id") != d.Symbol || row["name"] != d.Name || row.RequiredInt32("width") != d.Width
                || row.RequiredInt32("width2") != d.Width2 || row.RequiredInt32("numFrames") != d.Groups
                || row["flags"].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(flag => flag is not ("MonsterOwned" or "NotAnimated"))
                || (row["flags"].Split(',').Contains("NotAnimated") == d.Animated)
                || row.Required("frameDelay") != string.Join(",", d.Delays) || row.Required("frameLength") != string.Join(",", d.Lengths))
                throw new InvalidDataException($"Native missile metadata differs from its shared presentation definition: {d.Symbol}");
            if (d.Name.Length == 0) continue; // Native LoadGFX skips these unused/externally supplied graphics.
            var directions = new List<IReadOnlyList<NativeTownerCelFrame>>(d.Groups);
            for (var direction = 0; direction < d.Groups; direction++) {
                var source = $"missiles/{d.Name}{(d.Groups == 1 ? "" : (direction + 1).ToString(System.Globalization.CultureInfo.InvariantCulture))}.cl2";
                // The same bounded CL2 decoder is shared with player/monster art; preserve source right spill and native anchor width.
                var sheet = NativeCl2SpriteSheetDecoder.DecodeSingleDirection(pack.Read(source), d.Width, d.Lengths[direction], allowAdditionalFrames: true);
                directions.Add(sheet.Directions[0].Take(d.Lengths[direction]).Select(f => new NativeTownerCelFrame(f.Width, f.Height, f.Indices, f.Opacity)).ToArray());
            }
            foreach (var location in bindings.Select(b => b.Location).Distinct().OrderBy(s => s, StringComparer.Ordinal)) {
                pack.Clip("missile", id, location, directions, d.Delays.Take(d.Groups).Select(delay => d.Animated ? Math.Max(1, delay) : 0).ToArray(),
                    // world_renderer.cpp DrawMissilePrivate uses ClxDraw/TRN/Light, with no additive/translucency pass.
                    blend: "opaque", anchorX: -32 - d.Width2);
                if (id == (int)NativeMissileGraphic.ManaShield)
                    pack.Clip("player-status-infra", id, location, directions, [0], anchorX: -32 - d.Width2, translation: infra);
                foreach (var (unique, trn) in translations.Where(k => k.Key.Location == location && (k.Key.Graphics is null || k.Key.Graphics.Contains(id))))
                    pack.Clip("missile-unique", checked((unique.UniqueType + 1) * 64 + id), location, directions,
                        d.Delays.Take(d.Groups).Select(delay => d.Animated ? Math.Max(1, delay) : 0).ToArray(),
                        anchorX: -32 - d.Width2, translation: trn);
            }
            count++;
        }
        var reflectPath = "missiles/reflect.cl2";
        var primaryReflect = o.Archive?.Exists(reflectPath) ?? File.Exists(Path.Combine(o.SourceRoot, reflectPath));
        if (primaryReflect || o.PlayerStatusArchive is not null) {
            var reflectBytes = primaryReflect ? pack.Read(reflectPath) : o.PlayerStatusArchive!.ReadBounded(reflectPath, NativeCl2SpriteSheetDecoder.MaximumInputBytes, "Native Reflect icon");
            pack.Track(reflectPath, reflectBytes);
            var sheet = NativeCl2SpriteSheetDecoder.DecodeSingleDirection(reflectBytes, 160, 1);
            IReadOnlyList<NativeTownerCelFrame>[] directions = [sheet.Directions[0].Select(f => new NativeTownerCelFrame(f.Width, f.Height, f.Indices, f.Opacity)).ToArray()];
            foreach (var location in bindings.Select(b => b.Location).Distinct().OrderBy(s => s, StringComparer.Ordinal)) {
                pack.Clip("player-status", 47, location, directions, [0], anchorX: -96);
                pack.Clip("player-status-infra", 47, location, directions, [0], anchorX: -96, translation: infra);
            }
        }
        return new(Path.GetFullPath(o.OutputRoot), pack.Publish(CatalogFileName), count);
    }
}
