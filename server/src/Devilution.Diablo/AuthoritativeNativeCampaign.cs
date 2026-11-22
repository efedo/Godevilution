using System.Numerics;
using Devilution.Data;
using Devilution.Domain;

namespace Devilution.Diablo;

/** InitQuests inputs owned by the native run, established before any floor is generated. */
internal sealed class AuthoritativeNativeCampaign
{
    internal const uint Butcher = 3007;
    internal const uint PoisonedWater = 3014;
    internal const int WoundedTowner = 2;
    private static readonly Lazy<QuestData> Metadata = new(LoadMetadata);

    private sealed record QuestData(AuthoritativeQuestTypeCatalog Types,
        AuthoritativeQuestPoolCatalog Pools, IReadOnlyDictionary<uint, int> Messages);

    private readonly uint[] dungeonSeeds;
    private readonly HashSet<uint> unavailable;
    private readonly bool multiplayer;
    internal DiabloGameMode GameMode => multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
    internal AuthoritativeCavesQuests? CavesQuests { get; set; }
    internal AuthoritativeHellQuestSpeech? HellQuestSpeech { get; set; }

    internal AuthoritativeNativeCampaign(uint gameSeed, NativeQuestMode mode, DiabloGameMode gameMode)
        : this(CreateDungeonSeeds(gameSeed), mode, gameMode)
    {
    }

    internal AuthoritativeNativeCampaign(uint[] dungeonSeeds, NativeQuestMode mode, DiabloGameMode gameMode)
    {
        if (!Enum.IsDefined(mode) || mode == NativeQuestMode.Multiplayer && gameMode != DiabloGameMode.Multiplayer
            || dungeonSeeds.Length != NativeDungeonFamilies.Hell.LastDepth + 1)
            throw new InvalidDataException("The native quest campaign has invalid rules or seeds.");
        this.dungeonSeeds = (uint[])dungeonSeeds.Clone();
        Mode = mode;
        multiplayer = gameMode == DiabloGameMode.Multiplayer;
        unavailable = mode switch {
            NativeQuestMode.Pooled => Metadata.Value.Pools.SelectUnavailableQuestIds(this.dungeonSeeds[15]).ToHashSet(),
            NativeQuestMode.Multiplayer => QuestTypes.Definitions.Where(row => row.SinglePlayerOnly).Select(row => row.QuestId).ToHashSet(),
            _ => [],
        };
    }

    internal NativeQuestMode Mode { get; }
    internal AuthoritativeQuestTypeCatalog QuestTypes => Metadata.Value.Types;
    internal bool IsSelected(uint questId) => QuestTypes.TryGet(questId, out _) && !unavailable.Contains(questId);
    internal uint SeedForDepth(int depth) => dungeonSeeds[depth];
    internal int MessageFor(uint questId) => Metadata.Value.Messages[questId];
    internal bool CathedralQuestsEnabled { get; set; }
    internal bool CatacombsQuestsEnabled { get; set; }
    internal bool SetLevelsEnabled { get; set; }
    internal NativeBetrayerTiming? Betrayer { get; set; }
    internal bool UsesBetrayer => Betrayer is not null && IsSelected(AuthoritativeBetrayer.QuestId);
    internal bool LegacyLeoricQuest { get; init; }
    internal uint LeoricQuestId => LegacyLeoricQuest ? 3001 : NativeSetLevelRule.LeoricQuest;

    // InitQuests initializes metadata even for unavailable quests. Managed level zero
    // represents native's unset multiplayer depth (-1) until the campaign gives it an encounter.
    internal IReadOnlyList<AuthoritativeQuestState> CreateInitialQuests(bool cathedralQuestContent = false)
        => QuestTypes.Definitions.Select(row => new AuthoritativeQuestState(
            row.QuestId, (uint)Math.Max(0, Mode == NativeQuestMode.Multiplayer ? row.MultiplayerLevel : row.SinglePlayerLevel),
            requiredProgress: 1, unavailable: !IsSelected(row.QuestId), active: false,
            variable1: row.QuestId switch {
                3008 => 1, // Q_LTBANNER
                3016 when Mode == NativeQuestMode.Multiplayer => 2, // Q_BETRAYER
                3002 when multiplayer && IsSelected(row.QuestId) => 1, // QS_TOMESPAWNED
                _ => 0,
            },
            variable2: row.QuestId is 3001 or 3013 && !IsSelected(row.QuestId) ? 2 : 0,
            messageId: MessageFor(row.QuestId), activateOnRoute: false,
            completionUniqueIdentity: row.QuestId switch {
                AuthoritativeCathedralQuestFloor.GharbadId when cathedralQuestContent => "native-cathedral-unique-000",
                AuthoritativeCathedralQuestFloor.SignId when cathedralQuestContent => "native-cathedral-unique-003",
                AuthoritativeCatacombsQuestAssets.Zhar when CatacombsQuestsEnabled => AuthoritativeCatacombsQuestAssets.ZharIdentity,
                AuthoritativeHellQuests.Lachdanan when HellQuestSpeech is not null => AuthoritativeHellQuests.UniqueIdentity(AuthoritativeHellQuests.LachdananUnique),
                AuthoritativeHellQuests.Warlord when HellQuestSpeech is not null => AuthoritativeHellQuests.UniqueIdentity(AuthoritativeHellQuests.WarlordUnique),
                _ => "",
            })).ToArray();

    private static QuestData LoadMetadata()
    {
        var types = AuthoritativeQuestTypeCatalog.LoadTsv("quest_types.tsv", ReadResource("NativeCampaign.Types.tsv"));
        var pools = AuthoritativeQuestPoolCatalog.LoadTsv("quest_pools.tsv", ReadResource("NativeCampaign.Pools.tsv"),
            types, null, AuthoritativeQuestPoolSelectionOrder.NativeTsvRowsV1);
        var rows = TsvTable.Parse("questdat.tsv", ReadResource("NativeCampaign.Quests.tsv")).Rows;
        var messages = TsvTable.Parse("textdat.tsv", ReadResource("NativeAudio.Dialogue.tsv")).Rows
            .Select((row, index) => (Symbol: row.Required("txtstrid"), Index: index))
            .ToDictionary(row => row.Symbol, row => row.Index, StringComparer.Ordinal);
        return new(types, pools, types.Definitions.ToDictionary(row => row.QuestId,
            row => messages[rows[(int)row.NativeQuestId].Required("qdmsg")]));
    }

    private static string ReadResource(string name)
    {
        using var reader = new StreamReader(typeof(AuthoritativeNativeCampaign).Assembly
            .GetManifestResourceStream(name)
            ?? throw new InvalidDataException($"Missing native campaign metadata {name}."));
        return reader.ReadToEnd();
    }

    // multi.cpp NewGame/ReserveSeedSequence: generate the dungeon seeds from the
    // reserved xoshiro state, then seed Town from the jumped global sequence.
    // The host's persisted uint seed initializes that state via native SplitMix32.
    internal static uint[] CreateDungeonSeeds(uint gameSeed)
    {
        Span<uint> state = stackalloc uint[4];
        for (var index = 0; index < state.Length; index++)
            state[index] = SplitMix32(ref gameSeed);
        Span<uint> global = stackalloc uint[4];
        state.CopyTo(global);
        var seeds = new uint[NativeDungeonFamilies.Hell.LastDepth + 1];
        for (var depth = 0; depth < seeds.Length; depth++)
            seeds[depth] = Next(state);
        Jump(global);
        seeds[0] = Next(global);
        return seeds;
    }

    private static uint SplitMix32(ref uint state)
    {
        unchecked {
            var value = state += 0x9e3779b9;
            value = (value ^ (value >> 16)) * 0x85ebca6b;
            value = (value ^ (value >> 13)) * 0xc2b2ae35;
            return value ^ (value >> 16);
        }
    }

    private static uint Next(Span<uint> state)
    {
        var result = unchecked(BitOperations.RotateLeft(state[0] + state[3], 7) + state[0]);
        var t = state[1] << 9;
        state[2] ^= state[0];
        state[3] ^= state[1];
        state[1] ^= state[2];
        state[0] ^= state[3];
        state[2] ^= t;
        state[3] = BitOperations.RotateLeft(state[3], 11);
        return result;
    }

    private static void Jump(Span<uint> state)
    {
        ReadOnlySpan<uint> jump = [0x8764000b, 0xf542d2d3, 0x6fa035c3, 0x77f2db5b];
        Span<uint> jumped = stackalloc uint[4];
        jumped.Clear();
        foreach (var word in jump) {
            for (var bit = 0; bit < 32; bit++) {
                if ((word & (1U << bit)) != 0) {
                    for (var index = 0; index < jumped.Length; index++)
                        jumped[index] ^= state[index];
                }
                Next(state);
            }
        }
        jumped.CopyTo(state);
    }
}
