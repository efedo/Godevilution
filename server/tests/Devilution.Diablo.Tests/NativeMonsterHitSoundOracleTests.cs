using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Original native hit entry points compared with real commands and missile processing on real floor owners. */
public sealed class NativeMonsterHitSoundOracleTests
{
    private static readonly string[] Names = ["melee-soft", "melee-hard", "melee-zero", "melee-petrified", "melee-miss", "melee-crown", "melee-negative", "melee-wake", "blink-soft", "blink-hard", "blink-petrified", "spell-soft", "spell-resist", "spell-immune", "spell-petrified", "spell-miss", "spell-zero", "holy-soft", "holy-petrified", "bone-soft", "bone-petrified", "spell-wake", "bone-wake", "arrow-soft", "arrow-no-critical", "golem-spell", "golem-resist", "trap-soft", "trap-resist", "trap-zero", "trap-immune", "trap-petrified", "golem-trap", "golem-trap-resist", "thorns", "thorns-negative", "reflect-blocked"];
    public static TheoryData<string> Cases => new(Names);
    private static readonly Lazy<JsonDocument> Corpus = new(() => {
        var root = Environment.GetEnvironmentVariable("GODEVILUTION_MONSTER_HIT_SOUND_ORACLE_DIRECTORY")
            ?? throw new InvalidOperationException("Run tools/run-native-oracle-parity.sh to capture native hit sounds.");
        var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "native-monster-hit-sounds.json")));
        Assert.Equal("godevilution-monster-hit-sounds", doc.RootElement.GetProperty("format").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(Names.Order(), doc.RootElement.GetProperty("cases").EnumerateArray().Select(x => x.GetProperty("name").GetString()!).Order());
        return doc;
    });

    [Theory(Explicit = true)]
    [MemberData(nameof(Cases))]
    public void EveryNativeHitSourceHasTheSameRngAndOutcome(string name)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);
        var actual = Run(name, row.GetProperty("source").GetString()!, row.GetProperty("type").GetInt32(),
            row.GetProperty("damage").GetInt32(), row.GetProperty("seed").GetUInt32(), row.GetProperty("flags").GetInt32());
        Assert.True(row.GetProperty("random").GetUInt32() == actual.Random,
            $"{name}: native RNG={row.GetProperty("random")}, managed={actual.Random}; hp={actual.MonsterLife}; tile=({actual.X},{actual.Y})");
        Assert.Equal(row.GetProperty("monsterLife").GetInt32(), actual.MonsterLife);
        Assert.Equal(row.GetProperty("playerLife").GetInt32(), actual.PlayerLife);
        Assert.Equal((row.GetProperty("x").GetInt32(), row.GetProperty("y").GetInt32()), (actual.X, actual.Y));
    }

    /** Synthetic native observations keep the production-path regression runnable without a capture. */
    public static TheoryData<string, string, int, int, uint, int, uint, int, int, int, int> SoundCases => new() {
        { "melee-soft", "melee", 0, 1, 0U, 0, 2867233980U, 6336, 6000, 40, 40 },
        { "melee-hard", "melee", 0, 20, 0U, 0, 2867233980U, 5760, 6000, 40, 40 },
        { "melee-zero", "melee", 0, 1, 0U, 8, 2867233980U, 6400, 6000, 40, 40 },
        { "melee-petrified", "melee", 0, 1, 0U, 1, 2867233980U, 6336, 6000, 40, 40 },
        { "melee-miss", "melee", 0, 1, 2588U, 0, 2901319629U, 6400, 6000, 40, 40 },
        { "melee-crown", "melee", 0, 1, 0U, 16, 71484141U, 6336, 6001, 40, 40 },
        { "melee-negative", "melee", 85, 10, 2557708932U, 512, 2147483649U, 6432, 6000, 40, 40 },
        { "melee-wake", "melee", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40 },
        { "blink-soft", "melee", 39, 1, 0U, 0, 2867233980U, 6336, 6000, 40, 40 },
        { "blink-hard", "melee", 39, 20, 0U, 0, 2911408402U, 4480, 6000, 41, 41 },
        { "blink-petrified", "melee", 39, 20, 0U, 1, 2867233980U, 4480, 6000, 40, 40 },
        { "spell-soft", "spell", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40 },
        { "spell-resist", "spell", 0, 1, 0U, 2, 2156045615U, 6384, 6000, 40, 40 },
        { "spell-immune", "spell", 0, 1, 0U, 4, 0U, 6400, 6000, 40, 40 },
        { "spell-petrified", "spell", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40 },
        { "spell-miss", "spell", 0, 1, 2588U, 0, 2901319629U, 6400, 6000, 40, 40 },
        { "spell-zero", "spell", 0, 0, 0U, 256, 2156045615U, 6400, 6000, 40, 40 },
        { "holy-soft", "holy", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40 },
        { "holy-petrified", "holy", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40 },
        { "bone-soft", "bone", 0, 1, 0U, 0, 22695478U, 4288, 6000, 40, 40 },
        { "bone-petrified", "bone", 0, 1, 0U, 1, 22695478U, 4288, 6000, 40, 40 },
        { "spell-wake", "spell", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40 },
        { "bone-wake", "bone", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40 },
        { "arrow-soft", "spell", 0, 1, 0U, 128, 2156045615U, 6336, 6000, 40, 40 },
        { "arrow-no-critical", "spell", 0, 1, 48U, 128, 1933348767U, 6336, 6000, 40, 40 },
        { "golem-spell", "spell", 109, 1, 0U, 1, 22695478U, 6336, 6000, 40, 40 },
        { "golem-resist", "spell", 109, 1, 0U, 3, 2156045615U, 6384, 6000, 40, 40 },
        { "trap-soft", "trap", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40 },
        { "trap-resist", "trap", 0, 1, 0U, 2, 2156045615U, 6384, 6000, 40, 40 },
        { "trap-zero", "trap", 0, 0, 0U, 256, 2156045615U, 6400, 6000, 40, 40 },
        { "trap-immune", "trap", 0, 1, 0U, 4, 0U, 6400, 6000, 40, 40 },
        { "trap-petrified", "trap", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40 },
        { "golem-trap", "trap", 109, 1, 0U, 1, 22695478U, 6336, 6000, 40, 40 },
        { "golem-trap-resist", "trap", 109, 1, 0U, 3, 2156045615U, 6384, 6000, 40, 40 },
        { "thorns", "monster", 85, 1, 0U, 32, 2911408402U, 6336, 5936, 40, 40 },
        { "thorns-negative", "monster", 85, 1, 4203210069U, 32, 8561967U, 6464, 5936, 40, 40 },
        { "reflect-blocked", "monster", 85, 10, 0U, 64, 2911408402U, 6240, 6000, 40, 40 },
    };

    [Theory]
    [MemberData(nameof(SoundCases))]
    public void ProductionHitsConsumeExactlyTheNativeSoundAndReactionDraws(string name, string source,
        int type, int damage, uint seed, int flags, uint expectedRandom, int monsterLife, int playerLife, int x, int y)
    {
        Assert.Equal(new Observation(expectedRandom, monsterLife, playerLife, x, y), Run(name, source, type, damage, seed, flags));
    }

    [Theory]
    [InlineData(false, 1U, 6336)] [InlineData(true, 0U, 4288)]
    public void AuthoredHolyBoltAndPetrifiedBoneSpiritKeepTheirCompatibilityStream(bool petrified, uint expectedRandom, int expectedLife)
    {
        var target = new AuthoritativeCombatTarget(9, 0, 0, 100) { IsUndead = true, IsPetrified = petrified };
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0).CreatePlayer();
        player.EntityId = 7; player.PositionX = 0; player.PositionY = 1;
        var world = new DiabloWorldState(combatTargets: [target]);
        world.Projectiles.Add(1234, new AuthoritativeProjectile(1234, 7, 9, 1, 0,
            0, 0, 0, 0, 1, AuthoritativeDamageType.Magic, 0, 5) {
                Behavior = petrified ? AuthoritativeProjectileBehavior.BoneSpirit : AuthoritativeProjectileBehavior.HolyBolt,
            });
        var random = new DeterministicLegacyRandom(0);
        var processor = new DiabloCombatCommandProcessor(world, new AuthoritativeSpellCatalog([new(1, 1, 0, 0, 0, 0)]),
            new AuthoritativeCombatRules(10, 1, 100), random);
        processor.AdvanceTick(1, [player]);
        Assert.Equal(expectedLife, target.HitPointsQ6);
        Assert.Equal(expectedRandom, random.State);
    }

    internal readonly record struct Observation(uint Random, int MonsterLife, int PlayerLife, int X, int Y);

    internal static Observation Run(string name, string source, int type, int damage, uint seed, int flags)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: type == 109 ? 0 : type, combatStats: true, exactNativeStats: true);
        var target = f.Target;
        if (type == 109) {
            var native = target.NativeInitialization!;
            target.RestoreNativeInitialization(native with {
                InitialState = native.InitialState with { Type = 109 },
                Binding = native.Binding with { NativeTypeId = 109 },
            }, 17, 29);
        }
        target.ArmorClass = name == "melee-miss" ? 100 : 0;
        target.IsPetrified = (flags & 1) != 0;
        target.FireResistance = (flags & 4) != 0 ? 100 : (flags & 2) != 0 ? 75 : 0;
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidDataException("Native public tables were not found.");
        var rows = File.ReadAllLines(Path.Combine(root, "assets/txtdata/monsters/monstdat.tsv"));
        var fields = rows[0].Split('\t'); var values = rows[type + 1].Split('\t');
        var monsterClass = values[Array.IndexOf(fields, "monsterClass")];
        target.IsUndead = monsterClass == "Undead"; target.IsAnimal = monsterClass == "Animal"; target.IsDemon = monsterClass == "Demon";
        if ((flags & 1024) != 0 && source != "melee") f.Player.PositionX = 50;
        f.Player.Life = 6000;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = (flags & 128) != 0 ? 3 : 1, ItemClass = 1,
            MinDamage = Math.Max(damage, 1), MaxDamage = Math.Max(damage, 1), StatFlag = true,
            PlusDamage = (flags & 8) != 0 ? -100 : 0, Magical = 1, Identified = true,
            HellfireDamageArmorFlags = (flags & 512) != 0 ? AuthoritativeEquipmentIncomingDamageRules.JestersFlag : 0,
        }));
        if ((flags & (16 | 32)) != 0)
            f.Player.Equipment.Add(new(0, 2, AuthoritativeItemState.Empty with {
                StatFlag = true, Identified = true, Magical = 2,
                Flags = (flags & 16) != 0 ? AuthoritativeEquipmentAttackEffectRules.RandomStealLifeFlag : AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
            }));
        if ((flags & 64) != 0) {
            f.Player.Attributes = f.Player.Attributes with { Dexterity = new(250, 250) };
            f.Player.Equipment.Add(new(5, 3, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true }));
            f.Player.ReflectCharges = 1;
        }
        var random = new DeterministicLegacyRandom(seed);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        if ((flags & 512) != 0) rules = new(10, 1, 100, gameVariant: DiabloGameVariant.Hellfire);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules, random,
            playerClasses: f.NativeWorld.Classes);
        if (source == "melee") {
            var result = processor.Execute(f.Player, new DiabloAttackIntent(target.EntityId), 1, [f.Player]);
            Assert.True(result.Succeeded, result.Failure?.ToString());
        } else if (source == "monster") {
            target.MinDamage = target.MaxDamage = damage;
            target.RestoreNativeMeleeCursor(new(target.NativeInitialization!.AttackEffectFrame - 1, 0));
            processor.AdvanceTick(1, [f.Player]);
        } else if (source == "trap") {
            var velocity = DiabloCombatCommandProcessor.NativeObjectMissileVelocity(39, 40, 40, 40, 26);
            var projectile = new AuthoritativeProjectile(1234, 4321, 0, 0, 5,
                39, 40, 40, 40, damage, AuthoritativeDamageType.Fire, 0, 256, allowZeroSpellId: true) {
                Behavior = AuthoritativeProjectileBehavior.Firebolt, NativeMissileId = "Firebolt",
                NativeTrapArrow = new(0, 0, 0) { MissileTypeId = 1 },
                VelocityX = velocity.X, VelocityY = velocity.Y, Speed = 26,
            };
            f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
            for (ulong tick = 1; tick <= 8 && random.State == seed; tick++)
                processor.ProcessObjectTrapMissile(tick, projectile, 5, [f.Player], new List<DiabloDirectedGameplayEvent>());
        } else {
            if (!target.IsPetrified && (flags & 1024) == 0) DiabloCombatCommandProcessor.BeginNativeHitRecovery(target);
            if ((flags & 1024) != 0) f.Player.PositionX = 50;
            if ((flags & 128) != 0) {
                Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(target.EntityId), 1, [f.Player]).Succeeded);
            } else {
                var projectile = new AuthoritativeProjectile(1234, f.Player.EntityId, target.EntityId, 1, 5,
                    40, 40, 40, 40, damage, source is "holy" or "bone" ? AuthoritativeDamageType.Magic : AuthoritativeDamageType.Fire, 0, 5) {
                    Behavior = source == "holy" ? AuthoritativeProjectileBehavior.HolyBolt
                        : source == "bone" ? AuthoritativeProjectileBehavior.BoneSpirit : AuthoritativeProjectileBehavior.Firebolt,
                    ResistantDamageDivisor = 4,
                };
                f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
            }
            for (ulong tick = 1; tick <= ((flags & 128) != 0 ? 8UL : 1UL) && random.State == seed; tick++) processor.AdvanceTick(tick, [f.Player]);
        }
        return new(random.State, target.HitPointsQ6, f.Player.Life, target.PositionX, target.PositionY);
    }
}
