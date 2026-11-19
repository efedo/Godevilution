using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Original native hit entry points compared with real commands and missile processing on real floor owners. */
public sealed partial class NativeMonsterHitSoundOracleTests
{
    private static readonly string[] Names = ["melee-soft", "melee-hard", "melee-zero", "melee-petrified", "melee-miss", "swing-hit", "swing-miss", "melee-crown", "melee-negative", "melee-wake", "blink-soft", "blink-hard", "blink-petrified", "spell-soft", "spell-resist", "spell-immune", "spell-petrified", "spell-miss", "spell-zero", "holy-soft", "holy-petrified", "bone-soft", "bone-petrified", "spell-wake", "bone-wake", "arrow-soft", "arrow-no-critical", "golem-spell", "golem-resist", "trap-soft", "trap-resist", "trap-zero", "trap-immune", "trap-petrified", "golem-trap", "golem-trap-resist", "thorns", "thorns-negative", "reflect-blocked", "unblocked-zero", "reflect-raw-negative", "reflect-raw-negative-gethit", "jester-life3", "jester-life5", "jester-life5-death", "jester-mana3", "jester-mana5", "jester-both-highest", "melee-zero-leech", "blink-hard-knockback", "blink-arrow-knockback", "arrow-origin-knockback", "blink-petrified-knockback", "reflect-unblocked-fraction", "reflect-unblocked-thorns", "element-fire-after-physical-hit-misses", "element-fire-after-physical-miss-hits", "element-fire-admission-misses", "element-lightning-admission-misses", "element-both", "element-fire-resist", "element-fire-immune", "element-lightning-resist", "element-knockback", "melee-diagonal-clear", "melee-diagonal-blocked", "arrow-diagonal-clear", "arrow-diagonal-blocked", "skeleton-fractional-death"];
    public static TheoryData<string> Cases => new(Names);
    private static readonly Lazy<JsonDocument> Corpus = new(() => {
        var root = Environment.GetEnvironmentVariable("GODEVILUTION_MONSTER_HIT_SOUND_ORACLE_DIRECTORY")
            ?? throw new InvalidOperationException("Run tools/run-native-oracle-parity.sh to capture native hit sounds.");
        var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root, "native-monster-hit-sounds.json")));
        Assert.Equal("godevilution-monster-hit-sounds", doc.RootElement.GetProperty("format").GetString());
        Assert.Equal(2, doc.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(Names.Order(), doc.RootElement.GetProperty("cases").EnumerateArray().Select(x => x.GetProperty("name").GetString()!).Order());
        return doc;
    });

    [Theory(Explicit = true)]
    [MemberData(nameof(Cases))]
    public void EveryNativeHitSourceHasTheSameRngAndOutcome(string name)
    {
        var row = Corpus.Value.RootElement.GetProperty("cases").EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);
        Action<uint[]>? matchTicks = row.TryGetProperty("randomTicks", out var ticks)
            ? values => Assert.Equal(ticks.EnumerateArray().Select(tick => tick.GetUInt32()), values) : null;
        var actual = Run(name, row.GetProperty("source").GetString()!, row.GetProperty("type").GetInt32(),
            row.GetProperty("damage").GetInt32(), row.GetProperty("seed").GetUInt32(), row.GetProperty("flags").GetInt32(),
            observeTicks: matchTicks);
        Assert.True(row.GetProperty("random").GetUInt32() == actual.Random,
            $"{name}: native RNG={row.GetProperty("random")}, managed={actual.Random}; hp={actual.MonsterLife}; tile=({actual.X},{actual.Y})");
        Assert.Equal(row.GetProperty("monsterLife").GetInt32(), actual.MonsterLife);
        Assert.Equal(row.GetProperty("playerLife").GetInt32(), actual.PlayerLife);
        Assert.Equal(row.GetProperty("playerLifeBase").GetInt32(), actual.PlayerLife);
        Assert.Equal(row.GetProperty("playerMana").GetInt32(), actual.PlayerMana);
        Assert.Equal(row.GetProperty("playerManaBase").GetInt32(), actual.PlayerMana);
        Assert.Equal(row.GetProperty("playerMana").GetInt32(), actual.PlayerMana);
        Assert.Equal(row.GetProperty("playerLifeBase").GetInt32(), actual.PlayerLife);
        Assert.Equal(row.GetProperty("playerManaBase").GetInt32(), actual.PlayerMana);
        Assert.Equal((row.GetProperty("x").GetInt32(), row.GetProperty("y").GetInt32()), (actual.X, actual.Y));
    }

    [Fact(Explicit = true)]
    public void NativePlayerFireboltVoiceAndRecoveryMatchTheirNativeBoundary()
    {
        foreach (var row in Corpus.Value.RootElement.GetProperty("playerFirebolts").EnumerateArray()) {
            var damage = row.GetProperty("damage").GetInt32();
            var resistance = row.GetProperty("resistance").GetInt32();
            var expected = (row.GetProperty("random").GetUInt32(), row.GetProperty("recovery").GetBoolean());
            Assert.Equal(expected, NativeGameplayAudioTests.RunFirebolt(damage, resistance, audible: false));
            Assert.Equal(expected, NativeGameplayAudioTests.RunFirebolt(damage, resistance, audible: true));
        }
    }

    /** Synthetic native observations keep the production-path regression runnable without a capture. */
    public static TheoryData<string, string, int, int, uint, int, uint, int, int, int, int, int> SoundCases => new() {
        { "melee-soft", "melee", 0, 1, 0U, 0, 2867233980U, 6336, 6000, 40, 40, 0 },
        { "melee-hard", "melee", 0, 20, 0U, 0, 2867233980U, 5760, 6000, 40, 40, 0 },
        { "melee-zero", "melee", 0, 1, 0U, 8, 2867233980U, 6400, 6000, 40, 40, 0 },
        { "melee-petrified", "melee", 0, 1, 0U, 1, 2867233980U, 6336, 6000, 40, 40, 0 },
        { "melee-miss", "melee", 0, 1, 2588U, 0, 2901319629U, 6400, 6000, 40, 40, 0 },
        { "melee-crown", "melee", 0, 1, 0U, 16, 71484141U, 6336, 6001, 40, 40, 0 },
        { "melee-negative", "melee", 85, 10, 2557708932U, 512, 2147483649U, 6432, 6000, 40, 40, 0 },
        { "melee-wake", "melee", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40, 0 },
        { "blink-soft", "melee", 39, 1, 0U, 0, 2867233980U, 6336, 6000, 40, 40, 0 },
        { "blink-hard", "melee", 39, 20, 0U, 0, 2911408402U, 4480, 6000, 41, 41, 0 },
        { "blink-petrified", "melee", 39, 20, 0U, 1, 2867233980U, 4480, 6000, 40, 40, 0 },
        { "spell-soft", "spell", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "spell-resist", "spell", 0, 1, 0U, 2, 2156045615U, 6384, 6000, 40, 40, 0 },
        { "spell-immune", "spell", 0, 1, 0U, 4, 0U, 6400, 6000, 40, 40, 0 },
        { "spell-petrified", "spell", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "spell-miss", "spell", 0, 1, 2588U, 0, 2901319629U, 6400, 6000, 40, 40, 0 },
        { "spell-zero", "spell", 0, 0, 0U, 256, 2156045615U, 6400, 6000, 40, 40, 0 },
        { "holy-soft", "holy", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "holy-petrified", "holy", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "bone-soft", "bone", 0, 1, 0U, 0, 22695478U, 4288, 6000, 40, 40, 0 },
        { "bone-petrified", "bone", 0, 1, 0U, 1, 22695478U, 4288, 6000, 40, 40, 0 },
        { "spell-wake", "spell", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40, 0 },
        { "bone-wake", "bone", 81, 1, 0U, 1024, 1U, 6400, 6000, 40, 40, 0 },
        { "arrow-soft", "spell", 0, 1, 0U, 128, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "arrow-no-critical", "spell", 0, 1, 48U, 128, 1933348767U, 6336, 6000, 40, 40, 0 },
        { "golem-spell", "spell", 109, 1, 0U, 1, 22695478U, 6336, 6000, 40, 40, 0 },
        { "golem-resist", "spell", 109, 1, 0U, 3, 2156045615U, 6384, 6000, 40, 40, 0 },
        { "trap-soft", "trap", 0, 1, 0U, 0, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "trap-resist", "trap", 0, 1, 0U, 2, 2156045615U, 6384, 6000, 40, 40, 0 },
        { "trap-zero", "trap", 0, 0, 0U, 256, 2156045615U, 6400, 6000, 40, 40, 0 },
        { "trap-immune", "trap", 0, 1, 0U, 4, 0U, 6400, 6000, 40, 40, 0 },
        { "trap-petrified", "trap", 0, 1, 0U, 1, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "golem-trap", "trap", 109, 1, 0U, 1, 22695478U, 6336, 6000, 40, 40, 0 },
        { "golem-trap-resist", "trap", 109, 1, 0U, 3, 2156045615U, 6384, 6000, 40, 40, 0 },
        { "thorns", "monster", 85, 1, 0U, 32, 2911408402U, 6336, 5936, 40, 40, 0 },
        { "thorns-negative", "monster", 85, 1, 4203210069U, 32, 8561967U, 6464, 5936, 40, 40, 0 },
        { "reflect-blocked", "monster", 85, 10, 0U, 64, 2911408402U, 6240, 6000, 40, 40, 0 },
        { "unblocked-zero", "monster", 85, 0, 0U, 0, 2867233980U, 6400, 5936, 40, 40, 0 },
        { "reflect-raw-negative", "monster", 85, 0, 4203210069U, 2112, 8561967U, 6383, 6000, 40, 40, 0 },
        { "reflect-raw-negative-gethit", "monster", 85, 0, 4203210069U, 6208, 8561967U, 6368, 6000, 40, 40, 0 },
        { "jester-life3", "melee", 85, 20, 2557708932U, 8704, 2147483649U, 6464, 5999, 40, 40, 0 },
        { "jester-life5", "melee", 85, 20, 2557708932U, 16896, 2147483649U, 6464, 5997, 40, 40, 0 },
        { "jester-life5-death", "melee", 85, 20, 2557708932U, 4211200, 2147483649U, 6464, 0, 40, 40, 0 },
        { "jester-mana3", "melee", 85, 20, 2557708932U, 33280, 2147483649U, 6464, 6000, 40, 40, 1999 },
        { "jester-mana5", "melee", 85, 20, 2557708932U, 66048, 2147483649U, 6464, 6000, 40, 40, 1997 },
        { "jester-both-highest", "melee", 85, 20, 2557708932U, 123408, 2147483649U, 6464, 5997, 40, 40, 1997 },
        { "melee-zero-leech", "melee", 85, 20, 0U, 122904, 2867233980U, 6400, 6000, 40, 40, 2000 },
        { "blink-hard-knockback", "melee", 39, 20, 0U, 131072, 2911408402U, 4480, 6000, 41, 40, 0 },
        { "blink-arrow-knockback", "spell", 39, 20, 0U, 131200, 71484141U, 5120, 6000, 39, 42, 0 },
        { "arrow-origin-knockback", "spell", 0, 1, 0U, 2228352, 2156045615U, 6336, 6000, 40, 39, 0 },
        { "blink-petrified-knockback", "melee", 39, 20, 0U, 131073, 2867233980U, 4480, 6000, 40, 40, 0 },
        { "reflect-unblocked-fraction", "monster", 85, 1, 0U, 1048640, 2911408402U, 6383, 5953, 40, 40, 0 },
        { "reflect-unblocked-thorns", "monster", 85, 1, 0U, 1048672, 1153135800U, 6255, 5953, 40, 40, 0 },
        { "element-fire-after-physical-hit-misses", "melee", 0, 1, 0U, 262144, 71484141U, 6336, 6000, 40, 40, 0 },
        { "element-fire-after-physical-miss-hits", "melee", 0, 1, 17U, 262144, 2584126973U, 6272, 6000, 40, 40, 0 },
        { "element-fire-admission-misses", "melee", 0, 1, 2588U, 262144, 1106428153U, 6336, 6000, 40, 40, 0 },
        { "element-lightning-admission-misses", "melee", 0, 1, 0U, 524288, 71484141U, 6336, 6000, 40, 40, 0 },
        { "element-both", "melee", 0, 1, 0U, 786432, 1153135800U, 6144, 6000, 40, 40, 0 },
        { "element-fire-resist", "melee", 0, 1, 17U, 262146, 2584126973U, 6368, 6000, 40, 40, 0 },
        { "element-fire-immune", "melee", 0, 1, 0U, 262148, 2867233980U, 6336, 6000, 40, 40, 0 },
        { "element-lightning-resist", "melee", 0, 1, 17U, 524290, 2584126973U, 6352, 6000, 40, 40, 0 },
        { "element-knockback", "melee", 39, 20, 0U, 393216, 2911408402U, 4480, 6000, 41, 40, 0 },
        { "melee-diagonal-clear", "melee", 0, 1, 0U, 8519680, 2867233980U, 6336, 6000, 41, 41, 0 },
        { "melee-diagonal-blocked", "melee", 0, 1, 0U, 25296896, 2867233980U, 6336, 6000, 40, 40, 0 },
        { "arrow-diagonal-clear", "spell", 0, 1, 0U, 8519808, 2156045615U, 6336, 6000, 41, 41, 0 },
        { "arrow-diagonal-blocked", "spell", 0, 1, 0U, 25297024, 2156045615U, 6336, 6000, 40, 40, 0 },
        { "skeleton-fractional-death", "monster", 8, 1, 0U, 33554432, 2156045615U, 6400, 0, 40, 40, 0 },
    };

    [Theory]
    [MemberData(nameof(SoundCases))]
    public void ProductionHitsConsumeExactlyTheNativeSoundAndReactionDraws(string name, string source,
        int type, int damage, uint seed, int flags, uint expectedRandom, int monsterLife, int playerLife, int x, int y, int playerMana)
    {
        Assert.Equal(new Observation(expectedRandom, monsterLife, playerLife, x, y, playerMana), Run(name, source, type, damage, seed, flags));
    }

    [Theory]
    [InlineData("swing-hit", 1)]
    [InlineData("swing-miss", 0)]
    public void SwingConsumesItsVariantOnTheFrameBeforeTheHitRoll(string name, int flags)
    {
        uint[] trace = [];
        var plain = Run(name, "melee", 0, 1, 0, flags, observeTicks: ticks => trace = ticks);
        Assert.Equal(new uint[] { 0, 1 }, trace[..2]);
        Assert.Equal(name == "swing-miss", plain.MonsterLife == 6400);
        var audible = Run(name, "melee", 0, 1, 0, flags, cues => Assert.Contains(cues, cue => cue.SoundId == "sfx/Swing"));
        Assert.Equal(plain, audible);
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

    internal readonly record struct Observation(uint Random, int MonsterLife, int PlayerLife, int X, int Y, int PlayerMana = 0);

    [Theory]
    [InlineData("melee-soft", "melee", 0U, 2867233980U, true)]
    [InlineData("melee-miss", "melee", 2588U, 2901319629U, false)]
    [InlineData("spell-soft", "spell", 0U, 2156045615U, true)]
    public void PublishesTheNativeHitRollOnlyWhenNativeChoosesASound(string name, string kind,
        uint seed, uint nativeRandom, bool hits)
    {
        var control = Run(name, kind, 0, 1, seed, 0);
        DiabloNativeAudioCue[] audio = [];
        var withAudio = Run(name, kind, 0, 1, seed, 0, cues => audio = cues);
        Assert.Equal(control, withAudio);
        Assert.Equal(nativeRandom, withAudio.Random);
        if (!hits) {
            Assert.DoesNotContain(audio, value => value.SoundId.StartsWith("monster/0/hit/", StringComparison.Ordinal));
            return;
        }

        // The hit-sound choice is the last draw in these native corpus cases.
        var variant = ((Math.Abs(unchecked((int)nativeRandom)) >> 16) % 2) + 1;
        var cue = Assert.Single(audio, value => value.SoundId.StartsWith("monster/0/hit/", StringComparison.Ordinal));
        Assert.Equal($"monster/0/hit/{variant}", cue.SoundId);
        Assert.Equal((40, 40), (cue.X, cue.Y));
        if (kind == "spell")
            Assert.Contains(audio, value => value.SoundId == "sfx/SpellFireHit");
    }

    internal static Observation Run(string name, string source, int type, int damage, uint seed, int flags,
        Action<DiabloNativeAudioCue[]>? captureAudio = null, Action<uint[]>? observeTicks = null)
    {
        var timed = name.StartsWith("swing-", StringComparison.Ordinal);
        var f = new NativeMonsterAnimationFixture(5, nativeType: type == 109 ? 0 : type, combatStats: true, exactNativeStats: true,
            nativeSolidCells: (flags & 16777216) != 0 ? [40 * 112 + 41] : null);
        if (captureAudio is not null)
            f.Simulation.WorldState.EnableNativeAudio();
        var target = f.Target;
        var manaLeech = (flags & (32768 | 65536)) != 0;
        var player = manaLeech ? DiabloPlayerTemplate.CreateDefault(0, 6400, 3200, 5).CreatePlayer() : f.Player;
        player.EntityId = 7; player.PositionX = 40; player.PositionY = 41;
        using var audio = f.Simulation.WorldState.NativeAudio?.Begin(1, [player]);
        if (manaLeech) player.Mana = 2000;
        if ((flags & 8388608) != 0) player.PositionX = player.PositionY = 39;
        if (type == 109) {
            var native = target.NativeInitialization!;
            target.RestoreNativeInitialization(native with {
                InitialState = native.InitialState with { Type = 109 },
                Binding = native.Binding with { NativeTypeId = 109 },
            }, 17, 29);
        }
        target.ArmorClass = name is "melee-miss" or "swing-miss" ? 100 : 0;
        target.IsPetrified = (flags & 1) != 0;
        target.FireResistance = target.LightningResistance = (flags & 4) != 0 ? 100 : (flags & 2) != 0 ? 75 : 0;
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "assets/txtdata/monsters/monstdat.tsv"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidDataException("Native public tables were not found.");
        var rows = File.ReadAllLines(Path.Combine(root, "assets/txtdata/monsters/monstdat.tsv"));
        var fields = rows[0].Split('\t'); var values = rows[type + 1].Split('\t');
        var monsterClass = values[Array.IndexOf(fields, "monsterClass")];
        target.IsUndead = monsterClass == "Undead"; target.IsAnimal = monsterClass == "Animal"; target.IsDemon = monsterClass == "Demon";
        if ((flags & 1024) != 0 && source != "melee") player.PositionX = 50;
        player.Life = (flags & 4194304) != 0 ? 64 : (flags & 33554432) != 0 ? 256 : 6000;
        player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = (flags & 128) != 0 ? 3 : 1, ItemClass = 1,
            MinDamage = Math.Max(damage, 1), MaxDamage = Math.Max(damage, 1), StatFlag = true,
            Durability = timed ? 255 : 0, MaxDurability = timed ? 255 : 0,
            PlusDamage = (flags & 8) != 0 ? -100 : 0, Magical = 1, Identified = true,
            Flags = ((flags & 131072) != 0 ? AuthoritativeEquipmentAttackEffectRules.KnockbackFlag : 0)
                | ((flags & 262144) != 0 ? AuthoritativeEquipmentElementalDamageRules.FireDamageFlag : 0)
                | ((flags & 524288) != 0 ? AuthoritativeEquipmentElementalDamageRules.LightningDamageFlag : 0),
            FireMinDamage = 2, FireMaxDamage = 4, LightningMinDamage = 3, LightningMaxDamage = 5,
            HellfireDamageArmorFlags = (flags & 512) != 0 ? AuthoritativeEquipmentIncomingDamageRules.JestersFlag : 0,
        }));
        var leechFlags = ((flags & 16) != 0 ? AuthoritativeEquipmentAttackEffectRules.RandomStealLifeFlag : 0)
            | ((flags & 32) != 0 ? AuthoritativeEquipmentIncomingDamageRules.ThornsFlag : 0)
            | ((flags & 8192) != 0 ? AuthoritativeEquipmentAttackEffectRules.StealLife3Flag : 0)
            | ((flags & 16384) != 0 ? AuthoritativeEquipmentAttackEffectRules.StealLife5Flag : 0)
            | ((flags & 32768) != 0 ? AuthoritativeEquipmentAttackEffectRules.StealMana3Flag : 0)
            | ((flags & 65536) != 0 ? AuthoritativeEquipmentAttackEffectRules.StealMana5Flag : 0);
        if (leechFlags != 0 || (flags & 4096) != 0)
            player.Equipment.Add(new(0, 2, AuthoritativeItemState.Empty with {
                StatFlag = true, Identified = true, Magical = 2,
                Flags = leechFlags, PlusGetHit = (flags & 4096) != 0 ? 2 : 0,
            }));
        if ((flags & 64) != 0) {
            player.Attributes = player.Attributes with { Dexterity = new(250, 250) };
            if ((flags & 1048576) == 0) player.Equipment.Add(new(5, 3, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true }));
            player.ReflectCharges = 1;
        }
        player.RestoreNativeResourceBases(player.Life, player.Mana);
        var random = new DeterministicLegacyRandom(seed);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        if ((flags & 512) != 0) rules = new(10, 1, 100, gameVariant: DiabloGameVariant.Hellfire);
        var animations = timed ? AuthoritativePlayerAnimationCatalog.LoadTsv("class_animations.tsv",
            CatacombsAiNativeOracle.ReadShipped("class_animations.tsv"), f.NativeWorld.Classes) : null;
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules, random,
            playerClasses: f.NativeWorld.Classes, playerAnimations: animations, useNativePlayerActionTiming: timed);
        if (source == "melee") {
            var result = processor.Execute(player, new DiabloAttackIntent(target.EntityId), 1, [player]);
            Assert.True(result.Succeeded, result.Failure?.ToString());
            if (timed) {
                if (!target.IsPetrified) DiabloCombatCommandProcessor.BeginNativeHitRecovery(target);
                var effect = Assert.IsType<AuthoritativePlayerActionState>(player.CurrentAction).EffectTick;
                var ticks = new uint[3];
                for (var index = 0; index < ticks.Length; index++) {
                    processor.AdvanceTick(effect - 2 + (ulong)index, [player]);
                    ticks[index] = random.State;
                }
                observeTicks?.Invoke(ticks);
            }
            if ((flags & 4194304) != 0) {
                Assert.Equal(61, player.Life);
                Assert.NotEqual(DiabloPlayerCombatMode.Death, player.CombatMode);
                processor.AdvanceTick(2, [player]);
                Assert.Equal(DiabloPlayerCombatMode.Death, player.CombatMode);
            }
        } else if (source == "monster") {
            target.MinDamage = damage; target.MaxDamage = damage + ((flags & 2048) != 0 ? 1 : 0);
            if ((flags & 33554432) != 0) { target.MaxDamage = 4; player.Equipment.Clear(); }
            target.RestoreNativeMeleeCursor(new(target.NativeInitialization!.AttackEffectFrame - 1, 0));
            processor.AdvanceTick(1, [player]);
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
                processor.ProcessObjectTrapMissile(tick, projectile, 5, [player], new List<DiabloDirectedGameplayEvent>());
        } else {
            if (!target.IsPetrified && (flags & 1024) == 0) DiabloCombatCommandProcessor.BeginNativeHitRecovery(target);
            if ((flags & 1024) != 0) player.PositionX = 50;
            if ((flags & 128) != 0) {
                Assert.True(processor.Execute(player, new DiabloAttackIntent(target.EntityId), 1, [player]).Succeeded);
                if ((flags & 2097152) != 0) player.PositionX = 43;
            } else {
                var projectile = new AuthoritativeProjectile(1234, player.EntityId, target.EntityId, 1, 5,
                    40, 40, 40, 40, damage, source is "holy" or "bone" ? AuthoritativeDamageType.Magic : AuthoritativeDamageType.Fire, 0, 5) {
                    Behavior = source == "holy" ? AuthoritativeProjectileBehavior.HolyBolt
                        : source == "bone" ? AuthoritativeProjectileBehavior.BoneSpirit : AuthoritativeProjectileBehavior.Firebolt,
                    ResistantDamageDivisor = 4,
                };
                f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
            }
            for (ulong tick = 1; tick <= ((flags & 128) != 0 ? 8UL : 1UL) && random.State == seed; tick++) processor.AdvanceTick(tick, [player]);
        }
        Assert.Equal(player.Life, player.NativeLifeBase);
        Assert.Equal(player.Mana, player.NativeManaBase);
        captureAudio?.Invoke(f.Simulation.WorldState.DrainNativeAudio(player.EntityId));
        return new(random.State, target.HitPointsQ6, player.Life, target.PositionX, target.PositionY, player.Mana);
    }
}
