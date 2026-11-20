using Devilution.Diablo;
using Devilution.Engine;

namespace Devilution.Tests;

/** Native public tables and the shared real population owner; no retail art or geometry. */
internal sealed class NativeMonsterAnimationFixture
{
    internal const string Fingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    internal AuthoritativeCombatTarget Target { get; }
    internal DiabloSimulation Simulation { get; }
    internal NativeShrineTestFixture NativeWorld { get; }
    internal AuthoritativePlayerState Player { get; }
    internal AuthoritativeMonsterMissileDefinition? Missile { get; }

    internal NativeMonsterAnimationFixture(uint level = 5, bool unique = false, int? nativeType = null, bool emerging = false, DiabloGameMode mode = DiabloGameMode.SinglePlayer, bool combatStats = false, int? nativeUniqueId = null, bool exactNativeStats = false, bool nativeVision = false, IReadOnlyList<AuthoritativeNativeMonsterPhase>? restoredPhases = null, IReadOnlyList<int>? nativeSolidCells = null, bool nativeMovement = false)
    {
        var type = unique ? 34 : nativeType ?? (level >= 5 ? 52 : 0);
        string[]? uniqueNames = null, uniqueFields = null;
        if (nativeUniqueId is { } uniqueId) {
            var uniqueLines = File.ReadAllLines(Path.Combine(RepositoryRoot(), "assets/txtdata/monsters/unique_monstdat.tsv"));
            uniqueNames = uniqueLines[0].Split('\t'); uniqueFields = uniqueLines[uniqueId + 1].Split('\t');
            unique = true;
        }
        string UniqueField(string name) => uniqueFields![Array.IndexOf(uniqueNames!, name)];
        var path = Path.Combine(RepositoryRoot(), "assets/txtdata/monsters/monstdat.tsv");
        var lines = File.ReadAllLines(path);
        var names = lines[0].Split('	');
        var fields = lines[type + 1].Split('	');
        string Field(string name) => fields[Array.IndexOf(names, name)];
        var frames = Field("frames[6]").Split(',').Select(int.Parse).ToArray();
        var rates = Field("rate[6]").Split(',').Select(int.Parse).ToArray();
        if (nativeUniqueId is not null && Field("_monster_id") != UniqueField("type"))
            throw new InvalidDataException("The unique animation fixture must use its native base type.");
        var aiName = nativeUniqueId is not null ? UniqueField("ai") : unique ? "Gharbad" : Field("ai");
        int Damage(string name) => int.Parse(nativeUniqueId is null ? Field(name)
            : UniqueField(name.EndsWith("Special", StringComparison.Ordinal) ? name[..^7] : name));
        var ai = Enumerable.Range(0, 40).First(value => AuthoritativeCathedralMonsterRuntimeAdapter.GetNativeAi(value) == aiName);
        var row = new AuthoritativeCathedralPopulationMonsterState {
            Slot = 4, Type = type, Ai = ai, Mode = aiName == "Gargoyle" ? 7 : emerging ? 11 : 0,
            Flags = aiName == "Gargoyle" ? 4U : 0U, Goal = 1, Direction = 3,
            UniqueType = nativeUniqueId ?? (unique ? 0 : 255), HitPoints = 6400, MaxHitPoints = 6400,
            Tile = new(40, 40), Future = new(40, 40), Old = new(40, 40), Leader = 255,
            AnimNumberOfFrames = aiName == "Gargoyle" || emerging ? frames[5] : frames[0],
            AnimTicksPerFrame = aiName == "Gargoyle" || emerging ? rates[5] : rates[0],
        };
        Target = new(0x09001004, 40, 40, 100, levelId: level, monsterId: 999,
            nativeAi: aiName, unique: unique, uniqueIdentity: nativeUniqueId is { } id ? $"native_unique_{id}" : unique ? "gharbad_the_weak" : "", direction: 3,
            intelligence: nativeUniqueId is not null ? int.Parse(UniqueField("intelligence")) : exactNativeStats ? int.Parse(Field("intelligence")) : 0,
            monsterLevel: exactNativeStats ? int.Parse(Field("level")) : 0,
            toHit: combatStats ? int.Parse(Field("toHit")) : 0,
            toHitSpecial: combatStats ? int.Parse(Field("toHitSpecial")) : 0,
            minDamage: combatStats ? Damage("minDamage") : 0,
            maxDamage: combatStats ? Damage("maxDamage") : 0,
            minDamageSpecial: combatStats ? Damage("minDamageSpecial") : 0,
            maxDamageSpecial: combatStats ? Damage("maxDamageSpecial") : 0);
        Target.RestoreNativeInitialization(new(Fingerprint, row, 0, 3,
            int.Parse(Field("animFrameNum")), int.Parse(Field("animFrameNumSpecial")),
            new(4, type, row.UniqueType, Target.EntityId, 999, level, Target.UniqueIdentity), false) {
                NativeAttackFrameCount = frames[2], NativeAttackTicksPerFrame = rates[2],
                NativeHitRecoveryFrameCount = frames[3], NativeHitRecoveryTicksPerFrame = rates[3],
                NativeWalkFrameCount = frames[1], NativeWalkTicksPerFrame = rates[1],
                CatacombsDepth = level >= 5 ? (int)level : 0,
                NativeSpecialAttackFrameCount = level >= 5 ? frames[5] : 0,
                NativeSpecialAttackTicksPerFrame = level >= 5 ? rates[5] : 0,
            }, 17, 29);
        Missile = aiName switch {
            "GoatRanged" or "SkeletonRanged" => new(aiName, "Arrow", AuthoritativeProjectileBehavior.MonsterArrow, MonsterId: 999),
            "Magma" => new(aiName, "MagmaBall", AuthoritativeProjectileBehavior.MonsterMagic,
                AuthoritativeMonsterRangedAttackMode.RangedAvoidance, MonsterId: 999, SpellId: 3),
            "Acid" => new(aiName, "Acid", AuthoritativeProjectileBehavior.Acid,
                AuthoritativeMonsterRangedAttackMode.RangedAvoidance, MonsterId: 999, SpellId: 3),
            "AcidUnique" => new(aiName, "Acid", AuthoritativeProjectileBehavior.Acid,
                AuthoritativeMonsterRangedAttackMode.Ranged, MonsterId: 999, SpellId: 3),
            "Counselor" => AuthoritativeMonsterMissileCatalog.LoadTsv("monster_missiles.tsv",
                File.ReadAllText(Path.Combine(RepositoryRoot(), "server/content/base/monster_missiles.tsv")))
                .Definitions.First(value => value.NativeAi == aiName && value.MissileId == (Target.Intelligence switch {
                    0 => "Firebolt", 1 => "ChargedBolt", 2 => "LightningControl", _ => "Fireball",
                })) with { MonsterId = 999 },
            "Storm" or "Mega" or "Snake" or "Succubus" => AuthoritativeMonsterMissileCatalog.LoadTsv("monster_missiles.tsv",
                File.ReadAllText(Path.Combine(RepositoryRoot(), "server/content/base/monster_missiles.tsv")))
                .Definitions.Single(value => value.NativeAi == aiName) with { MonsterId = 999 },
            _ => null,
        };
        NativeWorld = new NativeShrineTestFixture((int)level, 0, mode: mode, nativeActor: Target, nativeMissile: Missile, nativeVision: nativeVision, restoredMonsterPhases: restoredPhases, nativeSolidCells: nativeSolidCells, nativeMovement: nativeMovement);
        Simulation = NativeWorld.Simulation;
        Player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, level).CreatePlayer();
        Player.EntityId = 7; Player.PositionX = 40; Player.PositionY = 41;
    }

    internal DiabloSimulationSnapshot Capture(ulong tick = 0) => Simulation.CapturePresentationSnapshot(Player, tick);

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv"))) return directory.FullName;
        throw new DirectoryNotFoundException("The public native monster table is missing.");
    }
}
