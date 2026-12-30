#include <algorithm>
#include <charconv>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <functional>
#include <iterator>
#include <map>
#include <set>
#include <string>
#include <string_view>
#include <tuple>
#include <type_traits>
#include <utility>
#include <vector>

#include <gtest/gtest.h>

#include "game/players/players.hpp"
#include "game/replay/replay.hpp"
#include "game/replay/replay_fixture.hpp"
#include "game/stores/stores.hpp"

namespace devilution {
namespace {

struct ReplayCheckInput {
	const ReplayFixture &fixture;
	const std::string &json;
};

using ReplayCheck = std::function<void(const ReplayCheckInput &, const std::vector<std::string_view> &)>;
using ReplayCheckCatalog = std::map<std::string_view, ReplayCheck>;

ReplayCheckCatalog &ReplayChecks()
{
	static ReplayCheckCatalog checks;
	return checks;
}

template <typename T>
bool ReadReplayOperand(std::string_view word, T &value)
{
	const auto result = std::from_chars(word.data(), word.data() + word.size(), value);
	return result.ec == std::errc {} && result.ptr == word.data() + word.size();
}

bool ReadReplayOperand(std::string_view word, bool &value)
{
	value = word == "true";
	return value || word == "false";
}

bool ReadReplayOperand(std::string_view word, std::string_view &value)
{
	value = word;
	return !word.empty();
}

template <typename Input, typename... Operands>
bool RegisterReplayCheck(std::string_view name, void (*check)(const Input &, Operands...))
{
	const auto run = [check](const ReplayCheckInput &input, const std::vector<std::string_view> &fields) {
		ASSERT_EQ(fields.size(), sizeof...(Operands) + 1);
		std::tuple<Operands...> operands;
		if constexpr (sizeof...(Operands) > 0) {
			size_t index = 1;
			const auto read = [&](auto &...values) { return (ReadReplayOperand(fields[index++], values) && ...); };
			ASSERT_TRUE(std::apply(read, operands)) << "Invalid replay expectation operand.";
		}
		const auto invoke = [&](const auto &...values) {
			if constexpr (std::is_same_v<Input, ReplayFixture>)
				check(input.fixture, values...);
			else
				check(input, values...);
		};
		std::apply(invoke, operands);
	};
	return ReplayChecks().emplace(name, run).second;
}

#define DEFINE_REPLAY_CHECK(name, ...)                               \
	void name(__VA_ARGS__);                                          \
	const bool Registered_##name = RegisterReplayCheck(#name, name); \
	void name(__VA_ARGS__)

#define REPLAY_CHECK(name) DEFINE_REPLAY_CHECK(name, const ReplayFixture &fixture)
#define REPLAY_INPUT_CHECK(name) DEFINE_REPLAY_CHECK(name, const ReplayCheckInput &input)
#define REPLAY_CHECK_ARGS(name, ...) DEFINE_REPLAY_CHECK(name, const ReplayFixture &fixture, __VA_ARGS__)

void PopulateReplaySecondaryEquipment(ReplayFixtureExecutionState &state, const ReplayFixture &fixture);

ReplayFixtureExecutionState CreateMonsterProjectileImpactState(const ReplayFixture &fixture)
{
	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	return state;
}

REPLAY_CHECK(ExecuteMonsterMagicAutonomousMultiplayerFixture)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteBloodStarAutonomousMultiplayerFixture)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteMegaInfernoAutonomousMultiplayerFixture)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMegaDelayTicks = fixture.initialState.combatTargetMegaDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 3U);
	EXPECT_EQ(state.projectiles[0].behavior, 26);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].pathIndex, 2);
	EXPECT_EQ(state.projectiles[0].positionX, 2);
	EXPECT_EQ(state.projectiles[0].positionY, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 253U);
	EXPECT_EQ(state.projectiles[0].traveledX, 4448640);
	EXPECT_EQ(state.projectiles[0].traveledY, 2224320);
	EXPECT_EQ(state.projectiles[0].velocityX, 1482880);
	EXPECT_EQ(state.projectiles[0].velocityY, 741440);
	EXPECT_EQ(state.projectiles[1].positionX, 1);
	EXPECT_EQ(state.projectiles[1].remainingTicks, 37U);
	EXPECT_EQ(state.projectiles[2].positionX, 2);
	EXPECT_EQ(state.projectiles[2].remainingTicks, 40U);
	for (size_t index = 1; index < state.projectiles.size(); ++index) {
		const auto &projectile = state.projectiles[index];
		EXPECT_EQ(projectile.behavior, 27);
		EXPECT_EQ(projectile.damage, 4);
	}
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

ReplayFixtureExecutionState CreateTelekinesisWorldItemState(const ReplayFixture &fixture)
{
	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 44;
	state.inventoryGrid.assign(40, -1);
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX + 1;
	state.worldItemPositionY = fixture.initialState.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9916;
	state.worldItemState.statFlag = true;
	return state;
}

REPLAY_CHECK_ARGS(ExecuteClassPhysicalDamageFixture,
    uint32_t expectedClassId,
    int32_t expectedStrength,
    int32_t expectedDexterity,
    int32_t expectedVitality,
    int32_t expectedHitPoints,
    int32_t expectedMinimumDamage,
    int32_t expectedMaximumDamage,
    int32_t expectedTargetPositionX,
    int32_t expectedTargetPositionY)
{
	std::string error;
	ASSERT_EQ(static_cast<uint32_t>(fixture.initialState.characterClass), expectedClassId);
	ASSERT_EQ(fixture.initialState.strength, expectedStrength);
	ASSERT_EQ(fixture.initialState.dexterity, expectedDexterity);
	ASSERT_EQ(fixture.initialState.vitality, expectedVitality);
	ASSERT_EQ(fixture.initialState.equipment.size(), 1U);
	EXPECT_EQ(fixture.initialState.equipment[0].minDamage, expectedMinimumDamage);
	EXPECT_EQ(fixture.initialState.equipment[0].maxDamage, expectedMaximumDamage);

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, expectedHitPoints);
	EXPECT_EQ(state.combatTargetPositionX, expectedTargetPositionX);
	EXPECT_EQ(state.combatTargetPositionY, expectedTargetPositionY);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

TEST(ReplayStateHasher, EmptyStateUsesSha256)
{
	ReplayStateHasher hasher;

	EXPECT_EQ(hasher.HexDigest(), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855");
}

TEST(ReplayStateHasher, CanonicalFieldsAreStable)
{
	ReplayStateHasher first;
	first.AppendBool(true);
	first.AppendUint8(7);
	first.AppendInt32(-42);
	first.AppendUint32(9001);
	first.AppendUint64(123456789);
	first.AppendString("griswold");

	ReplayStateHasher second;
	second.AppendBool(true);
	second.AppendUint8(7);
	second.AppendInt32(-42);
	second.AppendUint32(9001);
	second.AppendUint64(123456789);
	second.AppendString("griswold");

	EXPECT_EQ(first.Digest(), second.Digest());

	second.AppendString("different");
	EXPECT_NE(first.Digest(), second.Digest());
}

TEST(ReplayStateHasher, StringsAreLengthPrefixed)
{
	ReplayStateHasher first;
	first.AppendString("ab");

	ReplayStateHasher second;
	second.AppendString("a");
	second.AppendString("b");

	EXPECT_NE(first.Digest(), second.Digest());
}

TEST(ReplayFixtureStateHasher, NonzeroPlayerClassMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.characterClassId = 3;

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "76769ad0f438a4b3a3869e37c4a7f72d8b66dc1fdce6902e5fedfc42b17518ca");
}

TEST(ReplayFixtureStateHasher, PlayerSpellKnowledgeMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.abilitySpellId = 27;
	state.memorizedSpells = { { 3, 1 }, { 1, 2 } };

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "55df082b2fffc775c1768adf67ce55dabaa2fa0cd811ce270fb1ddda0fad178e");
}

TEST(ReplayFixtureStateHasher, PlayerAbilityKindMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.abilityKind = 1;

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "ae9745f8daf52f3d0d2ef7a8e8da5feb49f8ce4e0b0a859ad02542b8fbccbeae");
}

TEST(ReplayFixtureStateHasher, MonsterAcidResistanceMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.combatTargetEntityId = 1;
	state.combatTargetHitPoints = 5;
	state.combatTargetMaxHitPoints = 5;
	state.combatTargetAcidResistance = 100;

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "d4ee141ccc5503d266b9ca3d255da482e073004599903040c000657fb97dcad1");
}

TEST(ReplayFixtureStateHasher, MonsterBerserkedMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.combatTargetEntityId = 1;
	state.combatTargetHitPoints = 5;
	state.combatTargetMaxHitPoints = 5;
	state.combatTargetBerserked = true;

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "c35c1947cd2e79a63be70050e9b95a806302551601ebcd1055ab11ae3939ced0");
}

TEST(ReplayFixtureStateHasher, PlayerCombatModeMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.combatMode = 6;
	state.combatModeEndTick = 9;

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "a5dee363d076a45767c93fc10fc90c0b5c3b1233772c80711b1a79fb78c0a0f1");
}

TEST(ReplayFixtureStateHasher, PlayerActionMatchesCSharpGolden)
{
	ReplayFixtureExecutionState state;
	state.combatMode = 9;
	state.combatModeEndTick = 20;
	state.currentAction = {
		.defined = true,
		.kind = 3,
		.startedAtTick = 2,
		.effectTick = 10,
		.readyTick = 10,
		.endTick = 20,
		.effectApplied = true,
		.targetEntityId = 9,
		.hasCast = true,
		.spellId = 30,
		.castTargetEntityId = 9,
		.targetX = 3,
		.targetY = 4,
		.castSource = 3,
		.hasCastSourceItem = true,
		.castSourceItemLocation = 2,
		.castSourceItemSlot = 4,
	};

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), "c89460e4f3faa810171be7ff6cfe5e81400c0fe970a41f47616c218de4252388");
}

TEST(ReplayFixtureStateHasher, NativeRangedAimMatchesCSharpGoldens)
{
	ReplayFixtureExecutionState legacy;
	legacy.combatMode = 5;
	legacy.combatModeEndTick = 20;
	legacy.currentAction = {
		.defined = true,
		.kind = 2,
		.startedAtTick = 2,
		.effectTick = 10,
		.readyTick = 10,
		.endTick = 20,
		.targetEntityId = 9,
	};
	EXPECT_EQ(ComputeReplayFixtureStateHash(legacy), "977e2de7e3811f19909a9fec15ac97e40ebdc509a79ae9d575249888ec64c026");

	ReplayFixtureExecutionState aimed = legacy;
	aimed.currentAction.targetX = 7;
	aimed.currentAction.targetY = 9;
	EXPECT_EQ(ComputeReplayFixtureStateHash(aimed), "6ca53b6aeb79de86e755d88b5d3fb849a1435405629e06af1408ae9d3c1fd0d1");
}

TEST(ReplayCommands, SortsByTargetTickThenServerReceiptSequence)
{
	const std::vector<ReplayCommand> sorted = SortReplayCommands({
	    { .clientSequence = 3, .order = { .targetTick = 2, .serverReceiptSequence = 1 } },
	    { .clientSequence = 1, .order = { .targetTick = 1, .serverReceiptSequence = 5 } },
	    { .clientSequence = 2, .order = { .targetTick = 1, .serverReceiptSequence = 2 } },
	});

	ASSERT_EQ(sorted.size(), 3U);
	EXPECT_EQ(sorted[0].clientSequence, 2U);
	EXPECT_EQ(sorted[1].clientSequence, 1U);
	EXPECT_EQ(sorted[2].clientSequence, 3U);
}

TEST(ReplayCommands, PreservesInputOrderForDuplicateReceiptSequences)
{
	const std::vector<ReplayCommand> sorted = SortReplayCommands({
	    { .clientSequence = 1, .order = { .targetTick = 1, .serverReceiptSequence = 4 } },
	    { .clientSequence = 2, .order = { .targetTick = 1, .serverReceiptSequence = 4 } },
	});

	ASSERT_EQ(sorted.size(), 2U);
	EXPECT_EQ(sorted[0].clientSequence, 1U);
	EXPECT_EQ(sorted[1].clientSequence, 2U);
}

TEST(ReplayStateProjection, ChangesWhenAuthoritativePlayerStateChanges)
{
	Player player {};
	player._pName[0] = 'A';
	player._pName[1] = '\0';
	player._pGold = 100;
	player._pExperience = 200;
	player.life.current = 640;
	player.life.maximum = 640;

	ReplayStateHasher first;
	AppendReplayPlayerState(first, 0, player);

	player._pGold = 101;
	ReplayStateHasher second;
	AppendReplayPlayerState(second, 0, player);

	EXPECT_NE(first.Digest(), second.Digest());
}

TEST(ReplayStateProjection, ExcludesLocalizedItemNames)
{
	Item item;
	item._iSeed = 42;
	item._itype = ItemType::Sword;
	item._iIvalue = 100;

	ReplayStateHasher first;
	AppendReplayItemState(first, item);

	item._iName[0] = 'S';
	item._iName[1] = 'w';
	item._iName[2] = 'o';
	item._iName[3] = 'r';
	item._iName[4] = 'd';
	item._iName[5] = '\0';
	item._iIName[0] = 'E';
	item._iIName[1] = '\0';
	ReplayStateHasher second;
	AppendReplayItemState(second, item);

	EXPECT_EQ(first.Digest(), second.Digest());
}

TEST(ReplayStateProjection, IncludesStoreInventoryAndSelection)
{
	StoreManager store;
	store.activeStore() = TalkID::Smith;
	store.premiumItemLevel() = 3;
	store.premiumItems().push_back();
	store.premiumItems()[0]._iSeed = 42;

	ReplayStateHasher first;
	AppendReplayStoreState(first, store);

	store.premiumItems()[0]._iSeed = 43;
	ReplayStateHasher second;
	AppendReplayStoreState(second, store);

	EXPECT_NE(first.Digest(), second.Digest());
}

REPLAY_CHECK(ParsesAndHashesInitialStoreState)
{
	EXPECT_EQ(fixture.formatVersion, 1U);
	EXPECT_EQ(fixture.fixtureId, "stores/basic-buy");
	EXPECT_EQ(fixture.protocolSchemaVersion, "0.1.0");
	EXPECT_EQ(fixture.tickRateHz, 20U);
	EXPECT_EQ(fixture.rngSeed, 305419896U);
	ASSERT_EQ(fixture.contentManifest.packs.size(), 1U);
	EXPECT_EQ(fixture.contentManifest.packs[0], "baseline-store-content");
	ASSERT_EQ(fixture.commands.size(), 2U);
	EXPECT_EQ(fixture.commands[0].clientSequence, 2U);
	EXPECT_EQ(fixture.commands[0].kind, "BuyItem");
	EXPECT_EQ(fixture.commands[0].storeId, 1U);
	EXPECT_EQ(fixture.commands[0].storeSlot, 0U);
	EXPECT_EQ(fixture.commands[1].storeId, 1U);
	EXPECT_EQ(fixture.commands[1].storeSlot, 0U);
	ASSERT_EQ(fixture.checkpoints.size(), 1U);
	EXPECT_EQ(fixture.checkpoints[0].tick, 0U);
	EXPECT_EQ(fixture.checkpoints[0].stateSha256, "67c0e197eb04c359e6501c0df7419799d878903d6760c471d0eae93dd12c45be");

	const std::vector<ReplayCommand> sorted = SortReplayCommands({
	    { .clientSequence = fixture.commands[0].clientSequence, .order = fixture.commands[0].order },
	    { .clientSequence = fixture.commands[1].clientSequence, .order = fixture.commands[1].order },
	});
	ASSERT_EQ(sorted.size(), 2U);
	EXPECT_EQ(sorted[0].clientSequence, 1U);
	EXPECT_EQ(sorted[1].clientSequence, 2U);

	Player player {};
	player._pName[0] = fixture.initialState.player[0];
	player._pName[1] = '\0';
	player._pClass = static_cast<HeroClass>(fixture.initialState.characterClass);
	ASSERT_EQ(fixture.initialState.characterLevel, player.getCharacterLevel());
	player._pGold = fixture.initialState.gold;
	player._pExperience = fixture.initialState.experience;
	player.life.current = fixture.initialState.life;
	player.life.maximum = fixture.initialState.life;
	player.mana.current = fixture.initialState.mana;
	player.mana.maximum = fixture.initialState.mana;
	StoreManager store;
	store.activeStore() = static_cast<TalkID>(fixture.storeState.activeStore);
	store.premiumItemCount() = fixture.storeState.premiumItemCount;
	store.premiumItemLevel() = fixture.storeState.premiumItemLevel;
	for (const uint32_t seed : fixture.storeState.premiumItemSeeds) {
		store.premiumItems().push_back();
		store.premiumItems().back()._iSeed = seed;
	}

	ReplayStateHasher state;
	AppendReplayPlayerState(state, 0, player);
	AppendReplayStoreState(state, store);
	EXPECT_EQ(fixture.initialStateSha256, state.HexDigest());
}

TEST(ReplayFixture, ParsesSemanticAbilityKind)
{
	constexpr std::string_view Fixture = R"({
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 1,
    "mana": 1,
    "ability_kind": 1
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 0,
      "server_receipt_sequence": 1,
      "kind": "Move",
      "payload": { "direction_x": 0, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(Fixture, fixture, error)) << error;
	EXPECT_EQ(fixture.initialState.abilityKind, 1U);
}

TEST(ReplayFixture, ParsesCombatTargetAcidResistance)
{
	constexpr std::string_view Fixture = R"({
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 1,
    "mana": 1,
    "combat_target_entity_id": 9,
    "combat_target_hit_points": 5,
    "combat_target_max_hit_points": 5,
    "combat_target_acid_resistance": 100
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 0,
      "server_receipt_sequence": 1,
      "kind": "Move",
      "payload": { "direction_x": 0, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(Fixture, fixture, error)) << error;
	EXPECT_EQ(fixture.initialState.combatTargetAcidResistance, 100);
}

TEST(ReplayFixture, ParsesCombatTargetBerserkedState)
{
	constexpr std::string_view Fixture = R"({
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 1,
    "mana": 1,
    "combat_target_entity_id": 9,
    "combat_target_hit_points": 5,
    "combat_target_max_hit_points": 5,
    "combat_target_berserked": true
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 0,
      "server_receipt_sequence": 1,
      "kind": "Move",
      "payload": { "direction_x": 0, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(Fixture, fixture, error)) << error;
	EXPECT_TRUE(fixture.initialState.combatTargetBerserked);
}

TEST(ReplayFixture, RejectsBerserkedStateWithoutCombatTarget)
{
	constexpr std::string_view Fixture = R"({
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 1,
    "mana": 1,
    "combat_target_berserked": true
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 0,
      "server_receipt_sequence": 1,
      "kind": "Move",
      "payload": { "direction_x": 0, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})";

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(Fixture, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

TEST(ReplayFixture, ParsesStructuredManifestCheckpointAndStorePayloads)
{
	constexpr std::string_view Fixture = R"({
  "content_manifest": {
    "id": "base-plus-hellfire",
    "version": "1",
    "sha256": "content-hash"
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 4,
      "server_receipt_sequence": 1,
      "kind": "OpenStore",
      "payload": { "store_id": 7 }
    },
    {
      "client_sequence": 2,
      "target_tick": 5,
      "server_receipt_sequence": 2,
      "payload": { "store_id": 7, "item_index": 3 },
      "kind": "BuyItem"
    }
  ],
  "checkpoints": [
    { "tick": 0, "state_sha256": "initial-hash" },
    { "tick": 5, "state_sha256": "purchase-hash" }
  ]
})";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(Fixture, fixture, error)) << error;
	EXPECT_EQ(fixture.contentManifest.id, "base-plus-hellfire");
	EXPECT_EQ(fixture.contentManifest.version, "1");
	EXPECT_EQ(fixture.contentManifest.sha256, "content-hash");
	EXPECT_TRUE(fixture.contentManifest.packs.empty());
	ASSERT_EQ(fixture.commands.size(), 2U);
	EXPECT_EQ(fixture.commands[0].storeId, 7U);
	EXPECT_EQ(fixture.commands[0].storeSlot, 0U);
	EXPECT_EQ(fixture.commands[1].storeId, 7U);
	EXPECT_EQ(fixture.commands[1].storeSlot, 3U);
	ASSERT_EQ(fixture.checkpoints.size(), 2U);
	EXPECT_EQ(fixture.checkpoints[0].tick, 0U);
	EXPECT_EQ(fixture.checkpoints[0].stateSha256, "initial-hash");
	EXPECT_EQ(fixture.checkpoints[1].tick, 5U);
	EXPECT_EQ(fixture.checkpoints[1].stateSha256, "purchase-hash");
	EXPECT_EQ(fixture.initialStateSha256, "initial-hash");
}

TEST(ReplayFixture, RejectsOversizedCheckpointStateHash)
{
	constexpr std::string_view Fixture = R"({
  "content_manifest": { "id": "test", "version": "1", "sha256": "content" },
  "commands": [],
  "checkpoints": [
    { "tick": 1, "state_sha256": "12345678901234567890123456789012345678901234567890123456789012345" }
  ]
})";

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(Fixture, fixture, error));
	EXPECT_NE(error.find("checkpoint state_sha256 exceeds 64 characters"), std::string::npos);
}

REPLAY_CHECK(ParsesTransactionParityCommands)
{
	EXPECT_EQ(fixture.initialState.manaMaximum, 640);
	ASSERT_EQ(fixture.commands.size(), 5U);
	ASSERT_EQ(fixture.checkpoints.size(), 5U);
	EXPECT_EQ(fixture.checkpoints[0].tick, 10U);
	EXPECT_EQ(fixture.checkpoints[1].tick, 12U);
	EXPECT_EQ(fixture.checkpoints[2].tick, 14U);
	EXPECT_EQ(fixture.checkpoints[3].tick, 15U);
	EXPECT_EQ(fixture.checkpoints[4].tick, 16U);
	EXPECT_EQ(fixture.checkpoints[0].stateSha256, "3f16d8ac10153a38a8d55deb2ba0f0c9025c24483a85ad0274c5b430316413b6");
	EXPECT_EQ(fixture.checkpoints[4].stateSha256, "012a906403d44585b1e4a67933b8dcc38c11e1baf68e16a55b859545d77eba6b");
	EXPECT_EQ(fixture.commands[2].kind, "SellItem");
	EXPECT_EQ(fixture.commands[2].storeSlot, 0U);
	EXPECT_EQ(fixture.commands[3].kind, "OpenStore");
	EXPECT_EQ(fixture.commands[3].storeId, 10U);
	EXPECT_EQ(fixture.commands[4].kind, "RefillMana");
}

REPLAY_CHECK(ExecutesTransactionTransitionsAndMatchesCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.lifeMaximum = fixture.initialState.life;
	state.characterLevel = fixture.initialState.characterLevel;
	state.gold = fixture.initialState.gold;
	state.experience = fixture.initialState.experience;
	ReplayFixtureItemState itemState;
	itemState.itemType = 1;
	itemState.value = 75;
	itemState.identifiedValue = 75;
	itemState.durability = 1;
	itemState.maxDurability = 1;
	state.activeStoreItems.push_back({ 0, 42, 75, itemState });

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 5U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.gold, 33U);
	EXPECT_EQ(state.mana, 640);
	EXPECT_TRUE(state.inventory.empty());
	EXPECT_EQ(result.transitions.back().stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoldTopologyStoreTransitionsAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.goldStackSeed, 123U);
	EXPECT_EQ(fixture.initialState.goldStackCell, 30U);
	ASSERT_EQ(fixture.commands.size(), 5U);
	EXPECT_EQ(fixture.commands[2].storeSlot, 0U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.lifeMaximum = fixture.initialState.life;
	state.characterLevel = fixture.initialState.characterLevel;
	state.gold = fixture.initialState.gold;
	state.experience = fixture.initialState.experience;
	ReplayFixtureItemState itemState;
	itemState.itemType = 1;
	itemState.value = 100;
	itemState.identifiedValue = 100;
	itemState.durability = 1;
	itemState.maxDurability = 1;
	state.activeStoreItems.push_back({ 0, 42, 100, itemState });

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 5U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.gold, 15U);
	EXPECT_EQ(state.mana, 640);
	ASSERT_EQ(state.inventory.size(), 1U);
	EXPECT_NE(state.inventory[0].itemSeed, 123U);
	EXPECT_EQ(state.inventory[0].price, 15U);
	ASSERT_EQ(state.inventoryGrid.size(), 40U);
	EXPECT_EQ(state.inventoryGrid[39], 0);
	EXPECT_NE(state.randomState, fixture.rngSeed);
	EXPECT_EQ(result.transitions.back().stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesElementalEquipmentAttackAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_EQ(fixture.initialState.equipment.size(), 2U);
	EXPECT_EQ(fixture.initialState.equipment[0].fireMinDamage, 4);
	EXPECT_EQ(fixture.initialState.equipment[1].lightningMaxDamage, 8);

	ReplayFixtureExecutionState state;
	state.gold = fixture.initialState.gold;
	state.experience = fixture.initialState.experience;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 82);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRangedElementalArrowAttackAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_EQ(fixture.initialState.equipment.size(), 2U);
	EXPECT_EQ(fixture.initialState.equipment[0].flags, 1U << 3);
	EXPECT_EQ(fixture.initialState.equipment[1].flags, 1U << 4);

	ReplayFixtureExecutionState state;
	state.gold = fixture.initialState.gold;
	state.experience = fixture.initialState.experience;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 100);
	EXPECT_EQ(state.randomState, 22695478U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].damageQ6, 64);
	EXPECT_EQ(state.projectiles[0].elementalFireDamage, 4);
	EXPECT_TRUE(state.projectiles[0].attackHit);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireDecay)
{
	std::string error;
	ReplayFixtureExecutionState decayState;
	decayState.life = fixture.initialState.life;
	decayState.lifeMaximum = fixture.initialState.life;
	decayState.mana = fixture.initialState.mana;
	decayState.manaMaximum = fixture.initialState.manaMaximum;
	decayState.positionX = fixture.initialState.positionX;
	decayState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult decayResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, decayState, decayResult, error)) << error;
	ASSERT_EQ(decayState.equipment.size(), 1U);
	EXPECT_EQ(decayState.equipment[0].state.plusDamage, -5);
	ASSERT_EQ(decayState.projectiles.size(), 1U);
	EXPECT_EQ(decayResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireJesters)
{
	std::string error;
	ReplayFixtureExecutionState jestersState;
	jestersState.life = fixture.initialState.life;
	jestersState.lifeMaximum = fixture.initialState.life;
	jestersState.mana = fixture.initialState.mana;
	jestersState.manaMaximum = fixture.initialState.manaMaximum;
	jestersState.positionX = fixture.initialState.positionX;
	jestersState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult jestersResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, jestersState, jestersResult, error)) << error;
	ASSERT_EQ(jestersState.projectiles.size(), 1U);
	EXPECT_EQ(jestersState.projectiles[0].damage, 3);
	EXPECT_EQ(jestersState.projectiles[0].damageQ6, 208);
	EXPECT_EQ(jestersResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireDevastation)
{
	std::string error;
	ReplayFixtureExecutionState devastationState;
	devastationState.life = fixture.initialState.life;
	devastationState.lifeMaximum = fixture.initialState.life;
	devastationState.mana = fixture.initialState.mana;
	devastationState.manaMaximum = fixture.initialState.manaMaximum;
	devastationState.positionX = fixture.initialState.positionX;
	devastationState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult devastationResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, devastationState, devastationResult, error)) << error;
	ASSERT_EQ(devastationState.projectiles.size(), 1U);
	EXPECT_EQ(devastationState.projectiles[0].damage, 3);
	EXPECT_EQ(devastationState.projectiles[0].damageQ6, 192);
	EXPECT_EQ(devastationResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfirePeril)
{
	std::string error;
	ReplayFixtureExecutionState perilState;
	perilState.life = fixture.initialState.life;
	perilState.lifeMaximum = fixture.initialState.life;
	perilState.mana = fixture.initialState.mana;
	perilState.manaMaximum = fixture.initialState.manaMaximum;
	perilState.positionX = fixture.initialState.positionX;
	perilState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult perilResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, perilState, perilResult, error)) << error;
	ASSERT_EQ(perilState.projectiles.size(), 1U);
	EXPECT_EQ(perilState.projectiles[0].damage, 2);
	EXPECT_EQ(perilState.projectiles[0].damageQ6, 128);
	EXPECT_EQ(perilState.projectiles[0].perilSelfDamageQ6, 64);
	EXPECT_EQ(perilResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireDoppelganger)
{
	std::string error;
	ReplayFixtureExecutionState doppelgangerState;
	doppelgangerState.life = fixture.initialState.life;
	doppelgangerState.lifeMaximum = fixture.initialState.life;
	doppelgangerState.mana = fixture.initialState.mana;
	doppelgangerState.manaMaximum = fixture.initialState.manaMaximum;
	doppelgangerState.positionX = fixture.initialState.positionX;
	doppelgangerState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult doppelgangerResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, doppelgangerState, doppelgangerResult, error)) << error;
	ASSERT_EQ(doppelgangerState.projectiles.size(), 1U);
	EXPECT_TRUE(doppelgangerState.projectiles[0].doppelgangerProc);
	EXPECT_EQ(doppelgangerResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireDoppelgangerUnique)
{
	std::string error;
	ReplayFixtureExecutionState doppelgangerUniqueState;
	doppelgangerUniqueState.life = fixture.initialState.life;
	doppelgangerUniqueState.lifeMaximum = fixture.initialState.life;
	doppelgangerUniqueState.mana = fixture.initialState.mana;
	doppelgangerUniqueState.manaMaximum = fixture.initialState.manaMaximum;
	doppelgangerUniqueState.positionX = fixture.initialState.positionX;
	doppelgangerUniqueState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult doppelgangerUniqueResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, doppelgangerUniqueState, doppelgangerUniqueResult, error)) << error;
	ASSERT_EQ(doppelgangerUniqueState.projectiles.size(), 1U);
	EXPECT_FALSE(doppelgangerUniqueState.projectiles[0].doppelgangerProc);
	EXPECT_EQ(doppelgangerUniqueState.randomState, 0U);
	EXPECT_EQ(doppelgangerUniqueResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireDoppelgangerDiablo)
{
	std::string error;
	ReplayFixtureExecutionState doppelgangerDiabloState;
	doppelgangerDiabloState.life = fixture.initialState.life;
	doppelgangerDiabloState.lifeMaximum = fixture.initialState.life;
	doppelgangerDiabloState.mana = fixture.initialState.mana;
	doppelgangerDiabloState.manaMaximum = fixture.initialState.manaMaximum;
	doppelgangerDiabloState.positionX = fixture.initialState.positionX;
	doppelgangerDiabloState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult doppelgangerDiabloResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, doppelgangerDiabloState, doppelgangerDiabloResult, error)) << error;
	ASSERT_EQ(doppelgangerDiabloState.projectiles.size(), 1U);
	EXPECT_FALSE(doppelgangerDiabloState.projectiles[0].doppelgangerProc);
	EXPECT_EQ(doppelgangerDiabloState.randomState, 0U);
	EXPECT_EQ(doppelgangerDiabloResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfirePerilImpact)
{
	std::string error;
	ReplayFixtureExecutionState perilImpactState;
	perilImpactState.life = fixture.initialState.life;
	perilImpactState.lifeMaximum = fixture.initialState.life;
	perilImpactState.mana = fixture.initialState.mana;
	perilImpactState.manaMaximum = fixture.initialState.manaMaximum;
	perilImpactState.positionX = fixture.initialState.positionX;
	perilImpactState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult perilImpactResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, perilImpactState, perilImpactResult, error)) << error;
	ASSERT_EQ(perilImpactResult.transitions.size(), 1U);
	EXPECT_EQ(perilImpactState.life, 936);
	EXPECT_EQ(perilImpactState.combatTargetHitPoints, 98);
	EXPECT_TRUE(perilImpactState.projectiles.empty());
	EXPECT_EQ(perilImpactResult.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(perilImpactState), fixture.checkpoints[1].stateSha256);
}

REPLAY_CHECK(RangedElementalImpact)
{
	std::string error;
	ReplayFixtureExecutionState elementalImpactState;
	elementalImpactState.life = fixture.initialState.life;
	elementalImpactState.lifeMaximum = fixture.initialState.life;
	elementalImpactState.mana = fixture.initialState.mana;
	elementalImpactState.manaMaximum = fixture.initialState.manaMaximum;
	elementalImpactState.positionX = fixture.initialState.positionX;
	elementalImpactState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult elementalImpactResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, elementalImpactState, elementalImpactResult, error)) << error;
	ASSERT_EQ(elementalImpactResult.transitions.size(), 1U);
	EXPECT_EQ(elementalImpactState.combatTargetHitPoints, 97);
	EXPECT_TRUE(elementalImpactState.projectiles.empty());
	EXPECT_EQ(elementalImpactResult.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(elementalImpactState), fixture.checkpoints[1].stateSha256);
}

REPLAY_CHECK(RangedMissElemental)
{
	std::string error;
	ReplayFixtureExecutionState rangedMissElementalState;
	rangedMissElementalState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedMissElementalState.attributes[0] = fixture.initialState.strength;
	rangedMissElementalState.attributes[1] = fixture.initialState.strength;
	rangedMissElementalState.attributes[2] = fixture.initialState.magic;
	rangedMissElementalState.attributes[3] = fixture.initialState.magic;
	rangedMissElementalState.attributes[4] = fixture.initialState.dexterity;
	rangedMissElementalState.attributes[5] = fixture.initialState.dexterity;
	rangedMissElementalState.attributes[6] = fixture.initialState.vitality;
	rangedMissElementalState.attributes[7] = fixture.initialState.vitality;
	rangedMissElementalState.characterLevel = fixture.initialState.characterLevel;
	rangedMissElementalState.life = fixture.initialState.life;
	rangedMissElementalState.lifeMaximum = fixture.initialState.life;
	rangedMissElementalState.mana = fixture.initialState.mana;
	rangedMissElementalState.manaMaximum = fixture.initialState.manaMaximum;
	rangedMissElementalState.positionX = fixture.initialState.positionX;
	rangedMissElementalState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedMissElementalResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedMissElementalState, rangedMissElementalResult, error)) << error;
	ASSERT_EQ(rangedMissElementalState.projectiles.size(), 1U);
	EXPECT_FALSE(rangedMissElementalState.projectiles[0].attackHit);
	EXPECT_EQ(rangedMissElementalState.projectiles[0].damage, 0);
	EXPECT_EQ(rangedMissElementalState.projectiles[0].damageQ6, 0);
	EXPECT_EQ(rangedMissElementalState.projectiles[0].elementalFireDamage, 0);
	EXPECT_EQ(rangedMissElementalState.projectiles[0].elementalLightningDamage, 0);
	EXPECT_EQ(rangedMissElementalState.randomState, 22695478U);
	EXPECT_EQ(rangedMissElementalResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedHellfireMissEffects)
{
	std::string error;
	ReplayFixtureExecutionState hellfireMissEffectsState;
	hellfireMissEffectsState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	hellfireMissEffectsState.attributes[0] = fixture.initialState.strength;
	hellfireMissEffectsState.attributes[1] = fixture.initialState.strength;
	hellfireMissEffectsState.attributes[2] = fixture.initialState.magic;
	hellfireMissEffectsState.attributes[3] = fixture.initialState.magic;
	hellfireMissEffectsState.attributes[4] = fixture.initialState.dexterity;
	hellfireMissEffectsState.attributes[5] = fixture.initialState.dexterity;
	hellfireMissEffectsState.attributes[6] = fixture.initialState.vitality;
	hellfireMissEffectsState.attributes[7] = fixture.initialState.vitality;
	hellfireMissEffectsState.characterLevel = fixture.initialState.characterLevel;
	hellfireMissEffectsState.life = fixture.initialState.life;
	hellfireMissEffectsState.lifeMaximum = fixture.initialState.life;
	hellfireMissEffectsState.mana = fixture.initialState.mana;
	hellfireMissEffectsState.manaMaximum = fixture.initialState.manaMaximum;
	hellfireMissEffectsState.positionX = fixture.initialState.positionX;
	hellfireMissEffectsState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult hellfireMissEffectsResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, hellfireMissEffectsState, hellfireMissEffectsResult, error)) << error;
	ASSERT_EQ(hellfireMissEffectsState.projectiles.size(), 1U);
	EXPECT_FALSE(hellfireMissEffectsState.projectiles[0].attackHit);
	EXPECT_EQ(hellfireMissEffectsState.projectiles[0].damageQ6, 0);
	EXPECT_FALSE(hellfireMissEffectsState.projectiles[0].doppelgangerProc);
	EXPECT_EQ(hellfireMissEffectsState.randomState, 22695478U);
	EXPECT_EQ(hellfireMissEffectsResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassHellfirePerilProfile)
{
	std::string error;
	ReplayFixtureExecutionState hellfireClassPerilState;
	hellfireClassPerilState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	hellfireClassPerilState.attributes[0] = fixture.initialState.strength;
	hellfireClassPerilState.attributes[1] = fixture.initialState.strength;
	hellfireClassPerilState.attributes[2] = fixture.initialState.magic;
	hellfireClassPerilState.attributes[3] = fixture.initialState.magic;
	hellfireClassPerilState.attributes[4] = fixture.initialState.dexterity;
	hellfireClassPerilState.attributes[5] = fixture.initialState.dexterity;
	hellfireClassPerilState.attributes[6] = fixture.initialState.vitality;
	hellfireClassPerilState.attributes[7] = fixture.initialState.vitality;
	hellfireClassPerilState.characterLevel = fixture.initialState.characterLevel;
	hellfireClassPerilState.life = fixture.initialState.life;
	hellfireClassPerilState.lifeMaximum = fixture.initialState.life;
	hellfireClassPerilState.mana = fixture.initialState.mana;
	hellfireClassPerilState.manaMaximum = fixture.initialState.manaMaximum;
	hellfireClassPerilState.positionX = fixture.initialState.positionX;
	hellfireClassPerilState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult hellfireClassPerilResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, hellfireClassPerilState, hellfireClassPerilResult, error)) << error;
	ASSERT_EQ(hellfireClassPerilState.projectiles.size(), 1U);
	EXPECT_EQ(hellfireClassPerilState.projectiles[0].damage, 12);
	EXPECT_EQ(hellfireClassPerilState.projectiles[0].damageQ6, 768);
	EXPECT_EQ(hellfireClassPerilState.projectiles[0].perilSelfDamageQ6, 256);
	EXPECT_EQ(hellfireClassPerilState.randomState, 22695478U);
	EXPECT_EQ(hellfireClassPerilResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassHellfirePerilGetHit)
{
	std::string error;
	ReplayFixtureExecutionState hellfireClassPerilGetHitState;
	hellfireClassPerilGetHitState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	hellfireClassPerilGetHitState.attributes[0] = fixture.initialState.strength;
	hellfireClassPerilGetHitState.attributes[1] = fixture.initialState.strength;
	hellfireClassPerilGetHitState.attributes[2] = fixture.initialState.magic;
	hellfireClassPerilGetHitState.attributes[3] = fixture.initialState.magic;
	hellfireClassPerilGetHitState.attributes[4] = fixture.initialState.dexterity;
	hellfireClassPerilGetHitState.attributes[5] = fixture.initialState.dexterity;
	hellfireClassPerilGetHitState.attributes[6] = fixture.initialState.vitality;
	hellfireClassPerilGetHitState.attributes[7] = fixture.initialState.vitality;
	hellfireClassPerilGetHitState.characterLevel = fixture.initialState.characterLevel;
	hellfireClassPerilGetHitState.life = fixture.initialState.life;
	hellfireClassPerilGetHitState.lifeMaximum = fixture.initialState.life;
	hellfireClassPerilGetHitState.mana = fixture.initialState.mana;
	hellfireClassPerilGetHitState.manaMaximum = fixture.initialState.manaMaximum;
	hellfireClassPerilGetHitState.positionX = fixture.initialState.positionX;
	hellfireClassPerilGetHitState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult hellfireClassPerilGetHitResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, hellfireClassPerilGetHitState, hellfireClassPerilGetHitResult, error)) << error;
	ASSERT_EQ(hellfireClassPerilGetHitState.projectiles.size(), 1U);
	EXPECT_EQ(hellfireClassPerilGetHitState.projectiles[0].damageQ6, 768);
	EXPECT_EQ(hellfireClassPerilGetHitState.projectiles[0].perilSelfDamageQ6, 448);
	EXPECT_EQ(hellfireClassPerilGetHitState.randomState, 22695478U);
	EXPECT_EQ(hellfireClassPerilGetHitResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassHell)
{
	std::string error;
	ReplayFixtureExecutionState rangedHellState;
	rangedHellState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedHellState.attributes[0] = fixture.initialState.strength;
	rangedHellState.attributes[1] = fixture.initialState.strength;
	rangedHellState.attributes[2] = fixture.initialState.magic;
	rangedHellState.attributes[3] = fixture.initialState.magic;
	rangedHellState.attributes[4] = fixture.initialState.dexterity;
	rangedHellState.attributes[5] = fixture.initialState.dexterity;
	rangedHellState.attributes[6] = fixture.initialState.vitality;
	rangedHellState.attributes[7] = fixture.initialState.vitality;
	rangedHellState.characterLevel = fixture.initialState.characterLevel;
	rangedHellState.life = fixture.initialState.life;
	rangedHellState.lifeMaximum = fixture.initialState.life;
	rangedHellState.mana = fixture.initialState.mana;
	rangedHellState.manaMaximum = fixture.initialState.manaMaximum;
	rangedHellState.positionX = fixture.initialState.positionX;
	rangedHellState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedHellResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedHellState, rangedHellResult, error)) << error;
	ASSERT_EQ(rangedHellState.projectiles.size(), 1U);
	EXPECT_TRUE(rangedHellState.projectiles[0].attackHit);
	EXPECT_EQ(rangedHellState.projectiles[0].damage, 9);
	EXPECT_EQ(rangedHellState.projectiles[0].damageQ6, 576);
	EXPECT_EQ(rangedHellState.combatTargetMaxHitPoints, 600);
	EXPECT_EQ(rangedHellState.randomState, 22695478U);
	EXPECT_EQ(rangedHellResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedMultipleArrows)
{
	std::string error;
	ReplayFixtureExecutionState multipleArrowsState;
	multipleArrowsState.life = fixture.initialState.life;
	multipleArrowsState.lifeMaximum = fixture.initialState.life;
	multipleArrowsState.mana = fixture.initialState.mana;
	multipleArrowsState.manaMaximum = fixture.initialState.manaMaximum;
	multipleArrowsState.positionX = fixture.initialState.positionX;
	multipleArrowsState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult multipleArrowsResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, multipleArrowsState, multipleArrowsResult, error)) << error;
	ASSERT_EQ(multipleArrowsState.projectiles.size(), 3U);
	EXPECT_EQ(multipleArrowsState.projectiles[0].positionX, 0);
	EXPECT_EQ(multipleArrowsState.projectiles[0].positionY, 0);
	EXPECT_EQ(multipleArrowsState.projectiles[1].positionX, 0);
	EXPECT_EQ(multipleArrowsState.projectiles[1].positionY, 0);
	EXPECT_EQ(multipleArrowsState.projectiles[2].positionX, 0);
	EXPECT_EQ(multipleArrowsState.projectiles[2].positionY, 1);
	EXPECT_EQ(multipleArrowsState.projectiles[0].activationDelayTicks, 0U);
	EXPECT_EQ(multipleArrowsState.projectiles[1].activationDelayTicks, 2U);
	EXPECT_EQ(multipleArrowsState.projectiles[2].activationDelayTicks, 2U);
	EXPECT_EQ(multipleArrowsResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(RangedClassProfile,
    int32_t expectedDamage,
    uint32_t expectedRandomState)
{
	std::string error;
	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_TRUE(state.projectiles[0].attackHit);
	EXPECT_EQ(state.projectiles[0].damage, expectedDamage);
	EXPECT_EQ(state.projectiles[0].damageQ6, expectedDamage * 64);
	EXPECT_EQ(state.randomState, expectedRandomState);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassDamage)
{
	std::string error;
	ReplayFixtureExecutionState rangedClassState;
	rangedClassState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedClassState.attributes[0] = fixture.initialState.strength;
	rangedClassState.attributes[1] = fixture.initialState.strength;
	rangedClassState.attributes[2] = fixture.initialState.magic;
	rangedClassState.attributes[3] = fixture.initialState.magic;
	rangedClassState.attributes[4] = fixture.initialState.dexterity;
	rangedClassState.attributes[5] = fixture.initialState.dexterity;
	rangedClassState.attributes[6] = fixture.initialState.vitality;
	rangedClassState.attributes[7] = fixture.initialState.vitality;
	rangedClassState.characterLevel = fixture.initialState.characterLevel;
	rangedClassState.life = fixture.initialState.life;
	rangedClassState.lifeMaximum = fixture.initialState.life;
	rangedClassState.mana = fixture.initialState.mana;
	rangedClassState.manaMaximum = fixture.initialState.manaMaximum;
	rangedClassState.positionX = fixture.initialState.positionX;
	rangedClassState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedClassResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedClassState, rangedClassResult, error)) << error;
	ASSERT_EQ(rangedClassState.projectiles.size(), 1U);
	EXPECT_EQ(rangedClassState.projectiles[0].damage, 6);
	EXPECT_EQ(rangedClassState.projectiles[0].damageQ6, 384);
	EXPECT_EQ(rangedClassState.randomState, 22695478U);
	EXPECT_EQ(rangedClassResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassArmor)
{
	std::string error;
	ReplayFixtureExecutionState rangedClassArmorState;
	rangedClassArmorState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedClassArmorState.attributes[0] = fixture.initialState.strength;
	rangedClassArmorState.attributes[1] = fixture.initialState.strength;
	rangedClassArmorState.attributes[2] = fixture.initialState.magic;
	rangedClassArmorState.attributes[3] = fixture.initialState.magic;
	rangedClassArmorState.attributes[4] = fixture.initialState.dexterity;
	rangedClassArmorState.attributes[5] = fixture.initialState.dexterity;
	rangedClassArmorState.attributes[6] = fixture.initialState.vitality;
	rangedClassArmorState.attributes[7] = fixture.initialState.vitality;
	rangedClassArmorState.characterLevel = fixture.initialState.characterLevel;
	rangedClassArmorState.life = fixture.initialState.life;
	rangedClassArmorState.lifeMaximum = fixture.initialState.life;
	rangedClassArmorState.mana = fixture.initialState.mana;
	rangedClassArmorState.manaMaximum = fixture.initialState.manaMaximum;
	rangedClassArmorState.positionX = fixture.initialState.positionX;
	rangedClassArmorState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedClassArmorResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedClassArmorState, rangedClassArmorResult, error)) << error;
	ASSERT_EQ(rangedClassArmorState.projectiles.size(), 1U);
	EXPECT_EQ(rangedClassArmorState.projectiles[0].damage, 6);
	EXPECT_EQ(rangedClassArmorState.projectiles[0].damageQ6, 384);
	EXPECT_EQ(rangedClassArmorState.randomState, 22695478U);
	EXPECT_EQ(rangedClassArmorResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassHellfireArmorPiercing)
{
	std::string error;
	ReplayFixtureExecutionState rangedClassHellfireArmorState;
	rangedClassHellfireArmorState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedClassHellfireArmorState.attributes[0] = fixture.initialState.strength;
	rangedClassHellfireArmorState.attributes[1] = fixture.initialState.strength;
	rangedClassHellfireArmorState.attributes[2] = fixture.initialState.magic;
	rangedClassHellfireArmorState.attributes[3] = fixture.initialState.magic;
	rangedClassHellfireArmorState.attributes[4] = fixture.initialState.dexterity;
	rangedClassHellfireArmorState.attributes[5] = fixture.initialState.dexterity;
	rangedClassHellfireArmorState.attributes[6] = fixture.initialState.vitality;
	rangedClassHellfireArmorState.attributes[7] = fixture.initialState.vitality;
	rangedClassHellfireArmorState.characterLevel = fixture.initialState.characterLevel;
	rangedClassHellfireArmorState.life = fixture.initialState.life;
	rangedClassHellfireArmorState.lifeMaximum = fixture.initialState.life;
	rangedClassHellfireArmorState.mana = fixture.initialState.mana;
	rangedClassHellfireArmorState.manaMaximum = fixture.initialState.manaMaximum;
	rangedClassHellfireArmorState.positionX = fixture.initialState.positionX;
	rangedClassHellfireArmorState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedClassHellfireArmorResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedClassHellfireArmorState, rangedClassHellfireArmorResult, error)) << error;
	ASSERT_EQ(rangedClassHellfireArmorState.projectiles.size(), 1U);
	EXPECT_EQ(rangedClassHellfireArmorState.projectiles[0].damage, 6);
	EXPECT_EQ(rangedClassHellfireArmorState.projectiles[0].damageQ6, 384);
	EXPECT_EQ(rangedClassHellfireArmorState.randomState, 22695478U);
	EXPECT_EQ(rangedClassHellfireArmorResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassCriticalDemon)
{
	std::string error;
	ReplayFixtureExecutionState rangedClassCriticalDemonState;
	rangedClassCriticalDemonState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedClassCriticalDemonState.attributes[0] = fixture.initialState.strength;
	rangedClassCriticalDemonState.attributes[1] = fixture.initialState.strength;
	rangedClassCriticalDemonState.attributes[2] = fixture.initialState.magic;
	rangedClassCriticalDemonState.attributes[3] = fixture.initialState.magic;
	rangedClassCriticalDemonState.attributes[4] = fixture.initialState.dexterity;
	rangedClassCriticalDemonState.attributes[5] = fixture.initialState.dexterity;
	rangedClassCriticalDemonState.attributes[6] = fixture.initialState.vitality;
	rangedClassCriticalDemonState.attributes[7] = fixture.initialState.vitality;
	rangedClassCriticalDemonState.characterLevel = fixture.initialState.characterLevel;
	rangedClassCriticalDemonState.life = fixture.initialState.life;
	rangedClassCriticalDemonState.lifeMaximum = fixture.initialState.life;
	rangedClassCriticalDemonState.mana = fixture.initialState.mana;
	rangedClassCriticalDemonState.manaMaximum = fixture.initialState.manaMaximum;
	rangedClassCriticalDemonState.positionX = fixture.initialState.positionX;
	rangedClassCriticalDemonState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedClassCriticalDemonResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedClassCriticalDemonState, rangedClassCriticalDemonResult, error)) << error;
	ASSERT_EQ(rangedClassCriticalDemonState.projectiles.size(), 1U);
	EXPECT_EQ(rangedClassCriticalDemonState.projectiles[0].damage, 42);
	EXPECT_EQ(rangedClassCriticalDemonState.projectiles[0].damageQ6, 2688);
	EXPECT_EQ(rangedClassCriticalDemonState.randomState, 2071244549U);
	EXPECT_EQ(rangedClassCriticalDemonResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RangedClassMultipleArrowsHitSeeds)
{
	std::string error;
	ReplayFixtureExecutionState rangedClassMultipleArrowsState;
	rangedClassMultipleArrowsState.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	rangedClassMultipleArrowsState.attributes[0] = fixture.initialState.strength;
	rangedClassMultipleArrowsState.attributes[1] = fixture.initialState.strength;
	rangedClassMultipleArrowsState.attributes[2] = fixture.initialState.magic;
	rangedClassMultipleArrowsState.attributes[3] = fixture.initialState.magic;
	rangedClassMultipleArrowsState.attributes[4] = fixture.initialState.dexterity;
	rangedClassMultipleArrowsState.attributes[5] = fixture.initialState.dexterity;
	rangedClassMultipleArrowsState.attributes[6] = fixture.initialState.vitality;
	rangedClassMultipleArrowsState.attributes[7] = fixture.initialState.vitality;
	rangedClassMultipleArrowsState.characterLevel = fixture.initialState.characterLevel;
	rangedClassMultipleArrowsState.life = fixture.initialState.life;
	rangedClassMultipleArrowsState.lifeMaximum = fixture.initialState.life;
	rangedClassMultipleArrowsState.mana = fixture.initialState.mana;
	rangedClassMultipleArrowsState.manaMaximum = fixture.initialState.manaMaximum;
	rangedClassMultipleArrowsState.positionX = fixture.initialState.positionX;
	rangedClassMultipleArrowsState.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult rangedClassMultipleArrowsResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, rangedClassMultipleArrowsState, rangedClassMultipleArrowsResult, error)) << error;
	ASSERT_EQ(rangedClassMultipleArrowsState.projectiles.size(), 3U);
	EXPECT_FALSE(rangedClassMultipleArrowsState.projectiles[0].attackHit);
	EXPECT_EQ(rangedClassMultipleArrowsState.projectiles[0].damageQ6, 0);
	EXPECT_TRUE(rangedClassMultipleArrowsState.projectiles[1].attackHit);
	EXPECT_EQ(rangedClassMultipleArrowsState.projectiles[1].damage, 6);
	EXPECT_EQ(rangedClassMultipleArrowsState.projectiles[1].damageQ6, 384);
	EXPECT_FALSE(rangedClassMultipleArrowsState.projectiles[2].attackHit);
	EXPECT_EQ(rangedClassMultipleArrowsState.projectiles[2].damageQ6, 0);
	EXPECT_EQ(rangedClassMultipleArrowsState.randomState, 2867233980U);
	EXPECT_EQ(rangedClassMultipleArrowsResult.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRangedResourceRestorationAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 519);
	EXPECT_EQ(state.mana, 24);
	EXPECT_TRUE(state.projectiles.empty());
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.front().stateSha256);
}

REPLAY_CHECK(ExecutesBaseContentPurchaseAndSaleAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.lifeMaximum = fixture.initialState.life;
	state.characterLevel = fixture.initialState.characterLevel;
	state.gold = fixture.initialState.gold;
	state.experience = fixture.initialState.experience;
	ReplayFixtureItemState itemState;
	itemState.createInfo = 42;
	itemState.itemType = 1;
	itemState.value = 75;
	itemState.identifiedValue = 75;
	itemState.identified = true;
	itemState.itemIndex = 1;
	itemState.minDamage = 4;
	itemState.maxDamage = 8;
	itemState.durability = 20;
	itemState.maxDurability = 20;
	itemState.baseName = "Short Sword";
	itemState.identifiedName = "Short Sword";
	itemState.hasNativeCursorGraphic = true;
	itemState.nativeCursorGraphic = 64;
	state.activeStoreItems.push_back({ 0, 42, 75, itemState });
	ReplayFixtureItemState armorState;
	armorState.createInfo = 43;
	armorState.itemType = 1;
	armorState.value = 25;
	armorState.identifiedValue = 25;
	armorState.identified = true;
	armorState.itemIndex = 2;
	armorState.armorClass = 5;
	armorState.durability = 20;
	armorState.maxDurability = 20;
	armorState.baseName = "Buckler";
	armorState.identifiedName = "Buckler";
	armorState.hasNativeCursorGraphic = true;
	armorState.nativeCursorGraphic = 83;
	state.activeStoreItems.push_back({ 1, 43, 25, armorState });

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.gold, 43U);
	for (size_t index = 0; index < result.transitions.size(); ++index)
		EXPECT_EQ(result.transitions[index].stateSha256, fixture.checkpoints[index].stateSha256);
}

REPLAY_CHECK(ExecutesGameplayTransitionsAndMatchesCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.lifeMaximum = fixture.initialState.life;
	state.characterLevel = fixture.initialState.characterLevel;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.combatTargetEntityId = 9;
	state.combatTargetPositionX = 2;
	state.combatTargetPositionY = 0;
	state.combatTargetHitPoints = 11;
	state.combatTargetMaxHitPoints = 11;
	state.combatTargetArmorClass = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.positionX, 1);
	EXPECT_EQ(state.experience, 100U);
	EXPECT_EQ(result.transitions.back().stateSha256, fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesNativeTimedPlayerActionsAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.playerActionTiming.defined);
	EXPECT_EQ(fixture.playerActionTiming.walkingFrames, 8U);
	EXPECT_EQ(fixture.playerActionTiming.attackFrames, 16U);
	EXPECT_EQ(fixture.playerActionTiming.attackActionFrame, 9U);
	EXPECT_EQ(fixture.playerActionTiming.castingFrames, 20U);
	EXPECT_EQ(fixture.playerActionTiming.castingActionFrame, 14U);
	EXPECT_EQ(fixture.playerActionTiming.deathFrames, 20U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = 40;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.characterLevel = fixture.initialState.characterLevel;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.memorizedSpells = fixture.initialState.memorizedSpells;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.positionX, 1);
	EXPECT_EQ(state.experience, 100U);
	EXPECT_EQ(state.life, 40);
	EXPECT_EQ(state.mana, 5);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(AppliesQuickAttackFirstFrameSkipToChainedMeleeAction)
{
	ReplayFixture fixture = input.fixture;
	std::string error;

	fixture.initialState.combatTargetHitPoints = 100;
	fixture.initialState.combatTargetMaxHitPoints = 100;
	// This probe changes the fixture state in memory; timing assertions do not
	// claim the original shared checkpoint hashes.
	fixture.contentManifest = {};
	fixture.initialState.equipment.push_back({
	    .slot = 4,
	    .itemSeed = 100,
	    .itemType = 1,
	    .itemClass = 1,
	    .flags = 1U << 17,
	    .statFlag = true,
	});
	ReplayFixtureCommand chainedAttack = fixture.commands[1];
	fixture.commands.resize(2);
	chainedAttack.clientSequence = 4;
	chainedAttack.order.targetTick = 28;
	chainedAttack.order.serverReceiptSequence = 4;
	fixture.commands.push_back(chainedAttack);
	fixture.checkpoints.erase(
	    std::remove_if(fixture.checkpoints.begin(), fixture.checkpoints.end(), [](const auto &checkpoint) {
		    return checkpoint.tick != 10 && checkpoint.tick != 19 && checkpoint.tick != 28;
	    }),
	    fixture.checkpoints.end());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.characterLevel = fixture.initialState.characterLevel;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	ASSERT_TRUE(state.currentAction.defined);
	EXPECT_EQ(state.currentAction.effectTick, 35U);
	EXPECT_EQ(state.currentAction.readyTick, 36U);
	EXPECT_EQ(state.currentAction.endTick, 42U);
}

REPLAY_CHECK_ARGS(VerifyNativeTimedRangedPlayerAction,
    std::string_view expectedVariant,
    uint64_t expectedEffectTick,
    uint64_t expectedReadyTick,
    uint64_t expectedEndTick,
    uint64_t expectedMoveTick)
{
	std::string error;
	EXPECT_EQ(fixture.gameVariant, expectedVariant);
	ASSERT_TRUE(fixture.playerActionTiming.defined);
	EXPECT_EQ(fixture.playerActionTiming.walkingFrames, 8U);
	EXPECT_EQ(fixture.playerActionTiming.attackFrames, 12U);
	EXPECT_EQ(fixture.playerActionTiming.attackActionFrame, 7U);
	EXPECT_EQ(fixture.playerActionTiming.deathFrames, 20U);
	ASSERT_EQ(fixture.initialState.equipment.size(), 1U);
	EXPECT_EQ(fixture.initialState.equipment[0].slot, 4U);
	EXPECT_EQ(fixture.initialState.equipment[0].itemType, 3);
	EXPECT_EQ(fixture.initialState.equipment[0].itemClass, 1);
	EXPECT_EQ(fixture.initialState.equipment[0].flags, 1U << 18);
	EXPECT_TRUE(fixture.initialState.equipment[0].statFlag);
	ASSERT_EQ(fixture.commands.size(), 2U);
	EXPECT_EQ(fixture.commands[1].order.targetTick, expectedMoveTick);

	auto CreateState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.gold = fixture.initialState.gold;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.life;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.characterLevel = fixture.initialState.characterLevel;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		// Match the C# ranged fixture setup, which activates the Rogue class
		// definition and its native starting attributes.
		if (state.characterClassId == 1) {
			state.attributes = { 20, 20, 15, 15, 30, 30, 20, 20 };
		}
		return state;
	};

	ReplayFixture probe = fixture;
	probe.commands.resize(1);
	probe.checkpoints.erase(
	    std::remove_if(probe.checkpoints.begin(), probe.checkpoints.end(), [](const auto &checkpoint) {
		    return checkpoint.tick != 10;
	    }),
	    probe.checkpoints.end());
	auto probeState = CreateState();
	ReplayFixtureExecutionResult probeResult;
	ASSERT_TRUE(ExecuteReplayFixture(probe, probeState, probeResult, error)) << error;
	EXPECT_EQ(probeState.combatMode, 5U);
	ASSERT_TRUE(probeState.currentAction.defined);
	EXPECT_EQ(probeState.currentAction.effectTick, expectedEffectTick);
	EXPECT_EQ(probeState.currentAction.readyTick, expectedReadyTick);
	EXPECT_EQ(probeState.currentAction.endTick, expectedEndTick);

	auto state = CreateState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.positionX, 1);
	EXPECT_EQ(state.experience, 100U);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	ASSERT_EQ(state.equipment.size(), 1U);
	EXPECT_EQ(state.equipment[0].state.itemType, 3);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesPlayerDeathLifecycleAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.playerActionTiming.deathFrames, 20U);
	EXPECT_EQ(fixture.initialState.combatTargetAttackDamage, 5);
	EXPECT_EQ(fixture.initialState.combatTargetAggroRange, 2);
	EXPECT_EQ(fixture.initialState.goldStackSeed, 123U);
	EXPECT_EQ(fixture.initialState.goldStackCell, 0U);

	auto CreateState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.gold = fixture.initialState.gold;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.life;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		return state;
	};

	ReplayFixture probe = fixture;
	probe.checkpoints.erase(
	    std::remove_if(probe.checkpoints.begin(), probe.checkpoints.end(), [](const auto &checkpoint) {
		    return checkpoint.tick > 2;
	    }),
	    probe.checkpoints.end());
	auto probeState = CreateState();
	ReplayFixtureExecutionResult probeResult;
	ASSERT_TRUE(ExecuteReplayFixture(probe, probeState, probeResult, error)) << error;
	EXPECT_EQ(probeState.life, 0);
	EXPECT_EQ(probeState.positionX, 0);
	EXPECT_EQ(probeState.positionY, 0);
	EXPECT_EQ(probeState.combatMode, 8U);
	EXPECT_EQ(probeState.combatModeEndTick, 41U);
	ASSERT_TRUE(probeState.currentAction.defined);
	EXPECT_EQ(probeState.currentAction.kind, 4U);
	EXPECT_TRUE(probeState.currentAction.effectApplied);
	EXPECT_EQ(probeState.currentAction.targetEntityId, 9U);
	EXPECT_EQ(probeState.currentAction.endTick, 41U);
	EXPECT_EQ(probeState.gold, 50U);
	ASSERT_EQ(probeState.inventory.size(), 1U);
	EXPECT_EQ(probeState.inventory[0].itemSeed, 123U);
	EXPECT_EQ(probeState.inventory[0].price, 51U);
	EXPECT_EQ(probeState.inventory[0].state.value, 51);
	ASSERT_EQ(probeState.inventoryGrid.size(), 40U);
	EXPECT_EQ(probeState.inventoryGrid[0], 0);
	EXPECT_EQ(probeState.worldItemEntityId, 0x40000000U);
	EXPECT_EQ(probeState.worldItemPositionX, 0);
	EXPECT_EQ(probeState.worldItemPositionY, 1);
	EXPECT_EQ(probeState.worldItemPrice, 50U);
	EXPECT_EQ(probeState.worldItemState.itemType, 11);
	EXPECT_EQ(probeState.worldItemState.itemIndex, 0);
	EXPECT_EQ(probeState.worldItemState.value, 50);
	EXPECT_TRUE(probeState.worldItemState.statFlag);
	EXPECT_EQ(probeState.worldItemSeed, 2138921681U);
	EXPECT_EQ(probeState.randomState, 2156045615U);

	auto state = CreateState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.positionX, 0);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.combatMode, 8U);
	EXPECT_EQ(state.combatModeEndTick, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_EQ(state.gold, 50U);
	ASSERT_EQ(state.inventory.size(), 1U);
	EXPECT_EQ(state.inventory[0].price, 51U);
	EXPECT_EQ(state.worldItemPrice, 50U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerDeathSuppressionAgainstCSharpCheckpoint)
{
	std::string error;
	EXPECT_EQ(fixture.gameMode, "Multiplayer");
	EXPECT_TRUE(fixture.initialState.suppressMultiplayerDeathDrops);

	ReplayFixtureExecutionState state;
	state.gold = fixture.initialState.gold;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.combatMode, 8U);
	EXPECT_EQ(state.gold, 101U);
	ASSERT_EQ(state.inventory.size(), 1U);
	EXPECT_EQ(state.inventory[0].itemSeed, 123U);
	EXPECT_EQ(state.inventory[0].price, 101U);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	EXPECT_EQ(state.randomState, 1U);
	EXPECT_EQ(state.combatTargetActiveForTicks, 255);

	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesEquippedDeathDropsAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.facingDirection, 6U);
	ASSERT_EQ(fixture.initialState.equipment.size(), 3U);

	ReplayFixtureExecutionState state;
	state.gold = fixture.initialState.gold;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.questId = fixture.initialState.questId;
	state.questLevelId = fixture.initialState.levelId;
	state.questRequiredProgress = fixture.initialState.questRequiredProgress;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.combatMode, 8U);
	EXPECT_EQ(state.facingDirection, 6U);
	EXPECT_TRUE(state.equipment.empty());
	ASSERT_EQ(state.worldItems.size(), 3U);
	std::sort(state.worldItems.begin(), state.worldItems.end(), [](const auto &left, const auto &right) {
		return left.entityId < right.entityId;
	});
	EXPECT_EQ(state.worldItems[0].itemSeed, 101U);
	EXPECT_EQ(state.worldItems[1].itemSeed, 102U);
	EXPECT_EQ(state.worldItems[2].itemSeed, 103U);
	EXPECT_EQ(std::pair(state.worldItems[0].positionX, state.worldItems[0].positionY), std::pair(10, 9));
	EXPECT_EQ(std::pair(state.worldItems[1].positionX, state.worldItems[1].positionY), std::pair(9, 11));
	EXPECT_EQ(std::pair(state.worldItems[2].positionX, state.worldItems[2].positionY), std::pair(10, 11));
	EXPECT_TRUE(std::all_of(state.worldItems.begin(), state.worldItems.end(), [](const auto &item) {
		return item.price == 34;
	}));
}

REPLAY_CHECK(ExecutesPlayerRestartTownAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.combatTargetLevelId, 1U);

	auto CreateState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		return state;
	};

	ReplayFixture probe = fixture;
	probe.checkpoints.erase(
	    std::remove_if(probe.checkpoints.begin(), probe.checkpoints.end(), [](const auto &checkpoint) {
		    return checkpoint.tick > 42;
	    }),
	    probe.checkpoints.end());
	auto probeState = CreateState();
	ReplayFixtureExecutionResult probeResult;
	ASSERT_TRUE(ExecuteReplayFixture(probe, probeState, probeResult, error)) << error;
	EXPECT_EQ(probeState.levelId, 0U);
	EXPECT_EQ(probeState.positionX, 75);
	EXPECT_EQ(probeState.positionY, 68);
	EXPECT_EQ(probeState.life, 64);
	EXPECT_EQ(probeState.mana, 0);
	EXPECT_EQ(probeState.combatMode, 10U);
	EXPECT_EQ(probeState.combatModeEndTick, 43U);
	ASSERT_TRUE(probeState.currentAction.defined);
	EXPECT_EQ(probeState.currentAction.kind, 6U);
	EXPECT_TRUE(probeState.currentAction.effectApplied);
	EXPECT_EQ(probeState.currentAction.targetEntityId, 0U);

	auto state = CreateState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(state.levelId, 0U);
	EXPECT_EQ(state.positionX, 75);
	EXPECT_EQ(state.positionY, 68);
	EXPECT_EQ(state.life, 64);
	EXPECT_EQ(state.mana, 0);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_EQ(state.combatModeEndTick, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesPlayerLevelTransitionAgainstCSharpCheckpoints)
{
	std::string error;

	auto CreateState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.life;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.portalId = 5;
		state.portalDestinationLevelId = 2;
		state.portalDestinationX = 3;
		state.portalDestinationY = 4;
		return state;
	};

	ReplayFixture probe = fixture;
	probe.checkpoints.erase(
	    std::remove_if(probe.checkpoints.begin(), probe.checkpoints.end(), [](const auto &checkpoint) {
		    return checkpoint.tick != 1;
	    }),
	    probe.checkpoints.end());
	auto probeState = CreateState();
	ReplayFixtureExecutionResult probeResult;
	ASSERT_TRUE(ExecuteReplayFixture(probe, probeState, probeResult, error)) << error;
	EXPECT_EQ(probeState.levelId, 2U);
	EXPECT_EQ(probeState.positionX, 3);
	EXPECT_EQ(probeState.positionY, 4);
	EXPECT_EQ(probeState.combatMode, 10U);
	EXPECT_EQ(probeState.combatModeEndTick, 2U);
	ASSERT_TRUE(probeState.currentAction.defined);
	EXPECT_EQ(probeState.currentAction.kind, 5U);
	EXPECT_TRUE(probeState.currentAction.effectApplied);
	EXPECT_EQ(probeState.currentAction.targetEntityId, 5U);

	auto state = CreateState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.levelId, 2U);
	EXPECT_EQ(state.positionX, 3);
	EXPECT_EQ(state.positionY, 4);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_EQ(state.combatModeEndTick, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsInvalidPlayerActionTiming)
{
	auto json = input.json;
	const std::string valid = "\"walking_frames\": 8";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), "\"walking_frames\": 0");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid player-action timing.");
}

REPLAY_INPUT_CHECK(RejectsInvalidPlayerDeathTiming)
{
	auto json = input.json;
	const std::string valid = "\"death_frames\": 20";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), "\"death_frames\": 128");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid player-action timing.");
}

REPLAY_INPUT_CHECK(RejectsNegativeCombatTargetAttackDamage)
{
	auto json = input.json;
	const std::string valid = "\"combat_target_attack_damage\": 5";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), "\"combat_target_attack_damage\": -1");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_INPUT_CHECK(RejectsInvalidInitialEquipment)
{
	auto json = input.json;
	const std::string valid = "\"item_seed\": 100";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), "\"item_seed\": 0");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_NE(error.find("invalid or duplicate equipment item"), std::string::npos);
}

REPLAY_CHECK(ExecutesDataDrivenSpellTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = 40;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.memorizedSpells = fixture.initialState.memorizedSpells;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 40);
	EXPECT_EQ(state.mana, 5);
}

REPLAY_CHECK(ExecutesChargedBoltSpawnVectorAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_EQ(fixture.commands.size(), 1U);
	EXPECT_EQ(fixture.commands[0].targetX, 4);
	EXPECT_EQ(fixture.commands[0].targetY, 0);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.mana, 14);
	ASSERT_EQ(state.projectiles.size(), 5U);
	EXPECT_EQ(state.projectiles[0].pathIndex, 13);
	EXPECT_EQ(state.projectiles[0].damage, 7);
	EXPECT_EQ(state.projectiles[0].velocityX, 370720);
	EXPECT_EQ(state.projectiles[0].velocityY, 185360);
	EXPECT_EQ(state.projectiles[4].pathIndex, 8);
	EXPECT_EQ(state.projectiles[4].damage, 1);
	EXPECT_EQ(state.randomState, 0x7162D42BU);
	EXPECT_EQ(state.facingDirection, 7U);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
}

REPLAY_CHECK(ExecutesChargedBoltResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.combatTargetEntityId = 9;
	state.combatTargetPositionX = 1;
	state.combatTargetPositionY = 1;
	state.combatTargetHitPoints = 30;
	state.combatTargetMaxHitPoints = 30;
	state.combatTargetLightningResistance = 25;
	state.combatTargetMonsterLevel = 1;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.combatTargetHitPoints, 27);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 1696);
	EXPECT_EQ(state.randomState, 0x80DD0724U);
	EXPECT_EQ(state.projectiles.size(), 4U);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.phase == 1;
	}),
	    2);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.lastCollisionTargetEntityId == 1;
	}),
	    0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireboltResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.combatTargetFireResistance, 25);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.mana, 680);
	EXPECT_EQ(state.combatTargetHitPoints, 7);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 401);
	EXPECT_EQ(state.randomState, 0x3F10CD47U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHolyBoltResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 19;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetUndead = fixture.initialState.combatTargetUndead;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.mana, 552);
	EXPECT_EQ(state.combatTargetHitPoints, 4);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}
REPLAY_CHECK(ExecutesHolyBoltLivingTargetPassThroughAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 19;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetUndead = fixture.initialState.combatTargetUndead;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.mana, 552);
	EXPECT_EQ(state.combatTargetHitPoints, 20);
	EXPECT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}
REPLAY_CHECK(ExecutesFireballResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_TRUE(fixture.initialState.combatTargetPetrified);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 16;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_EQ(state.mana, 1104);
	EXPECT_EQ(state.combatTargetHitPoints, 142);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 9044);
	EXPECT_EQ(state.randomState, 0xE8098E4AU);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsInvalidFireboltResistance)
{
	auto json = input.json;
	const std::string valid = R"("combat_target_fire_resistance": 25)";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), R"("combat_target_fire_resistance": 101)");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_CHECK(ExecutesLightningResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.combatTargetLightningResistance, 25);
	EXPECT_TRUE(fixture.initialState.combatTargetPetrified);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 3;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 9U);
	EXPECT_EQ(state.mana, 488);
	EXPECT_EQ(state.combatTargetHitPoints, 0);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 0);
	EXPECT_EQ(state.randomState, 0xCBBBD6A5U);
	EXPECT_EQ(state.projectiles.size(), 6U);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 3;
	}),
	    1);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 4;
	}),
	    5);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryLightningCastAgainstPrimaryPlayer)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 3;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 7696);
	EXPECT_EQ(state.secondaryPlayerLife, 2560);
	EXPECT_EQ(state.secondaryPlayerMana, 488);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryNovaCastAgainstPrimaryPlayer)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[5] = fixture.initialState.dexterity;
	state.spellProjectileBehavior = 30;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 15392);
	EXPECT_EQ(state.combatMode, 7U);
	EXPECT_EQ(state.combatModeEndTick, 9U);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_EQ(state.secondaryPlayerMana, 6544);
	ASSERT_EQ(state.projectiles.size(), 36U);
	for (size_t index = 0; index < state.projectiles.size(); ++index) {
		const auto &projectile = state.projectiles[index];
		EXPECT_EQ(projectile.entityId, 0x80000001U + static_cast<uint32_t>(index));
		EXPECT_EQ(projectile.sourceEntityId, 8U);
		EXPECT_EQ(projectile.spellId, 18U);
		EXPECT_EQ(projectile.effectiveSpellLevel, 3);
		EXPECT_EQ(projectile.behavior, 31);
		EXPECT_EQ(projectile.damageType, 2);
		EXPECT_EQ(projectile.remainingTicks, 252U);
	}
	EXPECT_EQ(state.projectiles[0].damage, 1152);
	EXPECT_EQ(state.projectiles[0].positionX, 11);
	EXPECT_EQ(state.projectiles[0].positionY, 10);
	EXPECT_EQ(state.projectiles[0].traveledX, 2224320);
	EXPECT_EQ(state.projectiles[0].traveledY, 1112160);
	EXPECT_EQ(state.projectiles[0].velocityX, 741440);
	EXPECT_EQ(state.projectiles[0].velocityY, 370720);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 1U);
	EXPECT_EQ(state.projectiles[35].positionX, 10);
	EXPECT_EQ(state.projectiles[35].positionY, 9);
	EXPECT_EQ(state.projectiles[35].traveledX, 2224320);
	EXPECT_EQ(state.projectiles[35].traveledY, -1112160);
	EXPECT_EQ(state.projectiles[35].velocityX, 741440);
	EXPECT_EQ(state.projectiles[35].velocityY, -370720);
	EXPECT_EQ(state.projectiles[35].lastCollisionTargetEntityId, 0U);
	EXPECT_EQ(state.randomState, 2935866451U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryFireWallCastAgainstPrimaryPlayer)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.secondaryPlayer.facingDirection, 2U);
	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.facingDirection = fixture.initialState.facingDirection;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 22;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_LT(state.life, fixture.initialState.life);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerMana, 1464);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_NE(
	    state.secondaryPlayerFacingDirection,
	    fixture.initialState.secondaryPlayer.facingDirection);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23
		    && projectile.sourceEntityId == 8
		    && projectile.damage >= 112
		    && projectile.remainingTicks > 700;
	}));
	EXPECT_GT(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.sourceEntityId == 8;
	}),
	    0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryFlameWaveCastAgainstPrimaryPlayer)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.secondaryPlayer.facingDirection, 2U);
	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.facingDirection = fixture.initialState.facingDirection;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 24;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_LT(state.life, fixture.initialState.life);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerMana, 1144);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_NE(
	    state.secondaryPlayerFacingDirection,
	    fixture.initialState.secondaryPlayer.facingDirection);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 25
		    && projectile.sourceEntityId == 8
		    && projectile.spellId == 15
		    && projectile.damageType == 1
		    && projectile.damage >= 13;
	}));
	EXPECT_GT(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.sourceEntityId == 8;
	}),
	    0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

TEST(ReplayFixture, AdvancesEveryConcurrentFlameWaveController)
{
	const std::string json = R"json({
  "format_version": 1,
  "fixture_id": "gameplay/flame-wave-concurrent-controllers",
  "protocol_schema_version": "0.1.0",
  "tick_rate_hz": 20,
  "rng_seed": 305419896,
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 2560,
    "life_maximum": 2560,
    "mana": 3000,
    "mana_maximum": 3000,
    "position_x": 5,
    "position_y": 5,
    "level_id": 1,
    "character_level": 12
  },
  "initial_projectiles": [
    {
      "entity_id": 2147483648,
      "source_entity_id": 99,
      "spell_id": 15,
      "level_id": 1,
      "position_x": 8,
      "position_y": 8,
      "target_x": 12,
      "target_y": 8,
      "damage": 0,
      "damage_type": 1,
      "remaining_ticks": 1,
      "behavior": 24
    },
    {
      "entity_id": 2147483649,
      "source_entity_id": 1,
      "spell_id": 15,
      "level_id": 1,
      "position_x": 10,
      "position_y": 10,
      "target_x": 14,
      "target_y": 10,
      "damage": 0,
      "damage_type": 1,
      "remaining_ticks": 1,
      "behavior": 24
    },
    {
      "entity_id": 2147483650,
      "source_entity_id": 1,
      "spell_id": 15,
      "level_id": 1,
      "position_x": 20,
      "position_y": 20,
      "target_x": 20,
      "target_y": 24,
      "damage": 0,
      "damage_type": 1,
      "remaining_ticks": 1,
      "behavior": 24
    }
  ],
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 1,
      "server_receipt_sequence": 1,
      "kind": "Move",
      "payload": { "direction_x": 1, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})json";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(json, fixture, error)) << error;
	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 24;
	}),
	    0);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 25 && projectile.sourceEntityId == 1;
	}),
	    18);
}

REPLAY_INPUT_CHECK(UsesClassAndEquipmentRecoveryDurationsForSecondaryFlameWaveHits)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialState.characterClass = 2;
	ReplayFixtureCommand advance;
	advance.clientSequence = 2;
	advance.order.targetTick = 10;
	advance.order.serverReceiptSequence = 2;
	advance.kind = "OpenStore";
	advance.storeId = 1;
	fixture.commands.push_back(advance);

	const auto initializeState = [&]() {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterClassId = 2;
		state.characterLevel = fixture.initialState.characterLevel;
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		state.spellProjectileBehavior = 24;
		return state;
	};

	ReplayFixtureExecutionState normalState = initializeState();
	ReplayFixtureExecutionResult normalResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, normalState, normalResult, error)) << error;
	EXPECT_EQ(normalState.combatMode, 7U);
	EXPECT_EQ(normalState.combatModeEndTick, 17U);

	ReplayFixtureExecutionState fastestState = initializeState();
	ReplayFixtureSlottedItem recoveryItem;
	recoveryItem.slot = 0;
	recoveryItem.itemSeed = 42;
	recoveryItem.state.itemType = 0;
	recoveryItem.state.flags = 1U << 23;
	recoveryItem.state.statFlag = true;
	fastestState.equipment.push_back(recoveryItem);
	ReplayFixtureExecutionResult fastestResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, fastestState, fastestResult, error)) << error;
	EXPECT_EQ(fastestState.combatMode, 7U);
	EXPECT_EQ(fastestState.combatModeEndTick, 14U);
}

REPLAY_INPUT_CHECK(UsesClassBlockingDurationForSecondaryFlameWaveHits)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialState.characterClass = 2;
	ReplayFixtureCommand advance;
	advance.clientSequence = 2;
	advance.order.targetTick = 10;
	advance.order.serverReceiptSequence = 2;
	advance.kind = "OpenStore";
	advance.storeId = 1;
	fixture.commands.push_back(advance);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = 2;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = 100;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 24;
	ReplayFixtureSlottedItem shield;
	shield.slot = 5;
	shield.itemSeed = 43;
	shield.state.itemType = 5;
	shield.state.statFlag = true;
	state.equipment.push_back(shield);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 25U);
}

REPLAY_INPUT_CHECK(SecondaryFlameWavePrimaryPvpDeathDropsEarAndRetainsItems)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialState.characterName = "Primary";
	fixture.initialState.life = 64;
	fixture.initialState.lifeMaximum = 64;
	fixture.initialState.gold = 100;
	ReplayFixtureCommand advance;
	advance.clientSequence = 2;
	advance.order.targetTick = 10;
	advance.order.serverReceiptSequence = 2;
	advance.kind = "OpenStore";
	advance.storeId = 1;
	fixture.commands.push_back(advance);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.gold = fixture.initialState.gold;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 24;
	ReplayFixtureSlottedItem retainedItem;
	retainedItem.slot = 0;
	retainedItem.itemSeed = 44;
	retainedItem.state.itemType = 0;
	retainedItem.state.statFlag = true;
	state.equipment.push_back(retainedItem);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.characterName, "Primary");
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.combatMode, 8U);
	EXPECT_EQ(state.gold, 100U);
	ASSERT_EQ(state.equipment.size(), 1U);
	EXPECT_EQ(state.equipment[0].itemSeed, 44U);
	ASSERT_EQ(state.worldItems.size(), 1U);
	const auto &ear = state.worldItems.front();
	EXPECT_EQ(ear.levelId, state.levelId);
	EXPECT_EQ(ear.price, 0U);
	EXPECT_EQ(ear.state.itemIndex, 23);
	EXPECT_EQ(ear.state.baseName, "Ear of Primary");
	EXPECT_EQ(ear.state.identifiedName, "Primary");
	EXPECT_EQ(ear.state.nativeCursorGraphic, 20);
}

REPLAY_CHECK(ExecutesSecondaryLightningWallCastAgainstPrimaryPlayer)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.secondaryPlayer.facingDirection, 2U);
	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.facingDirection = fixture.initialState.facingDirection;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 47;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 18992);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerMana, 1144);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_EQ(state.randomState, 0x8A74B963U);
	EXPECT_EQ(state.projectiles.size(), 21U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23
		    && projectile.sourceEntityId == 8
		    && projectile.spellId == 50
		    && projectile.damageType == 2
		    && projectile.damage >= 224
		    && projectile.remainingTicks >= 1013
		    && projectile.remainingTicks <= 1018;
	}));
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.positionX == 14 && projectile.positionY == 10;
	}));
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(DisabledFriendlyFireSkipsSecondaryFireWallPlayerCollision)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.checkpoints.resize(2);
	fixture.checkpoints.front().stateSha256 = "3c3ad004d5c54cba18eb4a72aa1345f9d2912113cc5eda43c136b6d7c0befbde";
	fixture.checkpoints.back().stateSha256 = "d0a03f9cfc6aa3d0defbb94c4e6606514e77877b6d0c43ab538288bf13683905";
	fixture.initialState.secondaryPlayer.friendlyMode = true;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.friendlyFire = false;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.facingDirection = fixture.initialState.facingDirection;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 22;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [&](const auto &projectile) {
		return projectile.behavior == 23
		    && projectile.positionX == state.positionX
		    && projectile.positionY == state.positionY;
	}));
}

REPLAY_INPUT_CHECK(RejectsInvalidLightningResistance)
{
	auto json = input.json;
	const std::string valid = R"("combat_target_lightning_resistance": 25)";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), R"("combat_target_lightning_resistance": 101)");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_CHECK(ExecutesFlashResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.combatTargetMagicResistance, 25);
	EXPECT_TRUE(fixture.initialState.combatTargetPetrified);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 5;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 20U);
	EXPECT_EQ(state.mana, 1336);
	EXPECT_EQ(state.combatTargetHitPoints, 79);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 5031);
	EXPECT_EQ(state.facingDirection, static_cast<uint32_t>(Direction::North));
	EXPECT_EQ(state.randomState, 0xE4BDD038U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryFlashCastAgainstPrimaryPlayer)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.facingDirection = fixture.initialState.facingDirection;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 5;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 17732);
	EXPECT_EQ(state.secondaryPlayerLife, 2560);
	EXPECT_EQ(state.secondaryPlayerMana, 1336);
	EXPECT_EQ(state.facingDirection, fixture.initialState.facingDirection);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, static_cast<uint32_t>(Direction::SouthEast));
	EXPECT_EQ(state.lastAppliedTick, 20U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHealingResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_EQ(fixture.initialState.lifeMaximum, 5000);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 8;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	for (size_t index = 0; index < result.transitions.size(); ++index)
		EXPECT_EQ(result.transitions[index].stateSha256, fixture.checkpoints[index].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 5000);
	EXPECT_EQ(state.mana, 1656);
	EXPECT_EQ(state.randomState, 0x8C3C2F4FU);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHealOtherResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	EXPECT_EQ(fixture.initialState.secondaryPlayer.life, 1000);
	EXPECT_EQ(fixture.initialState.secondaryPlayer.lifeMaximum, 10000);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 17;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 18U);
	EXPECT_EQ(state.life, 1000);
	EXPECT_EQ(state.mana, 2552);
	EXPECT_EQ(state.secondaryPlayerLife, 8488);
	EXPECT_EQ(state.randomState, 0xCB5679F1U);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesManaShieldResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 12;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(state.life, 1080);
	EXPECT_EQ(state.mana, 0);
	EXPECT_FALSE(state.manaShieldActive);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesStoneCurseResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 13;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	for (size_t index = 0; index < result.transitions.size(); ++index)
		EXPECT_EQ(result.transitions[index].stateSha256, fixture.checkpoints[index].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 146U);
	EXPECT_EQ(state.mana, 3088);
	EXPECT_EQ(state.combatTargetPositionX, 10);
	EXPECT_EQ(state.combatTargetPositionY, 9);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_FALSE(state.combatTargetPetrified);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesInfravisionResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.spellProjectileBehavior = 14;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 1585U);
	EXPECT_TRUE(state.belt.empty());
	EXPECT_TRUE(state.statusEffects.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSearchResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 18;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 510U);
	EXPECT_EQ(state.mana, 960);
	EXPECT_TRUE(state.statusEffects.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTeleportResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 9;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 16U);
	EXPECT_EQ(state.positionX, 9);
	EXPECT_EQ(state.positionY, 10);
	EXPECT_EQ(state.mana, 1592);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesPhasingResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 15;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 20U);
	EXPECT_EQ(state.positionX, 24);
	EXPECT_EQ(state.positionY, 15);
	EXPECT_EQ(state.mana, 9488);
	EXPECT_EQ(state.facingDirection, 6U);
	EXPECT_EQ(state.randomState, 0x955E76D9U);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_FALSE(state.currentAction.defined);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesResurrectionResolutionTimelineAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	EXPECT_EQ(fixture.initialState.secondaryPlayer.life, 0);
	EXPECT_EQ(fixture.initialState.secondaryPlayer.lifeMaximum, 1000);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 10;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 28U);
	EXPECT_EQ(state.mana, 1720);
	EXPECT_EQ(state.secondaryPlayerLife, 640);
	EXPECT_EQ(state.secondaryPlayerPositionX, 10);
	EXPECT_EQ(state.secondaryPlayerPositionY, 10);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsInitialLifeMaximumBelowCurrentLife)
{
	auto json = input.json;
	const std::string valid = R"("life_maximum": 5000)";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), R"("life_maximum": 999)");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid initial player life.");
}

REPLAY_INPUT_CHECK(RejectsInvalidFlashResistance)
{
	auto json = input.json;
	const std::string valid = R"("combat_target_magic_resistance": 25)";
	const size_t position = json.find(valid);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, valid.size(), R"("combat_target_magic_resistance": 101)");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_CHECK(ExecutesChargedBoltPvpAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_LT(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(state.randomState, 0x80DD0724U);
	EXPECT_EQ(state.projectiles.size(), 4U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireboltPvpAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_LT(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(state.randomState, 0x3F10CD47U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireballPvpAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 16;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.secondaryPlayerLife, 1123);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireWallControllerAndSegmentLifecycle)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 22;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_FALSE(state.projectiles.empty());
	EXPECT_EQ(
	    std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.behavior == 22;
	    }),
	    0);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23;
	}));
}

TEST(ReplayFixture, AdvancesEveryConcurrentFireWallController)
{
	const std::string json = R"json({
  "format_version": 1,
  "fixture_id": "gameplay/fire-wall-concurrent-controllers",
  "protocol_schema_version": "0.1.0",
  "tick_rate_hz": 20,
  "rng_seed": 305419896,
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 2560,
    "life_maximum": 2560,
    "mana": 3000,
    "mana_maximum": 3000,
    "position_x": 10,
    "position_y": 10,
    "level_id": 1,
    "character_level": 12,
    "ability_spell_id": 6,
    "spell_projectile_behavior": 22
  },
  "commands": [
    {
      "client_sequence": 1,
      "target_tick": 1,
      "server_receipt_sequence": 1,
      "kind": "Cast",
      "payload": { "spell_id": 6, "target_x": 14, "target_y": 10 }
    },
    {
      "client_sequence": 2,
      "target_tick": 2,
      "server_receipt_sequence": 2,
      "kind": "Cast",
      "payload": { "spell_id": 6, "target_x": 10, "target_y": 14 }
    },
    {
      "client_sequence": 3,
      "target_tick": 3,
      "server_receipt_sequence": 3,
      "kind": "Move",
      "payload": { "direction_x": 1, "direction_y": 0 }
    }
  ],
  "checkpoints": []
})json";

	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(json, fixture, error)) << error;
	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 22;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 3U);
	EXPECT_TRUE(std::all_of(result.transitions.begin(), result.transitions.end(), [](const auto &transition) {
		return transition.accepted;
	}));
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 22;
	}),
	    2);
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23 && projectile.positionX == 14 && projectile.positionY == 10;
	}));
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23 && projectile.positionX == 10 && projectile.positionY == 14;
	}));
}

REPLAY_CHECK(ExecutesLightningWallControllerAndSegmentLifecycle)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 47;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_FALSE(state.projectiles.empty());
	EXPECT_EQ(
	    std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.behavior == 47;
	    }),
	    0);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23 && projectile.damageType == 2;
	}));
}

REPLAY_CHECK(ExecutesRingOfFireCrawlAndWallSegments)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 42;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_EQ(state.projectiles.size(), 24U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 23 && projectile.damageType == 1 && projectile.remainingTicks > 0;
	}));
}

REPLAY_CHECK(ExecutesNovaRadialFanControllerAndBalls)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 30;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.projectiles.size(), 36U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 31
		    && projectile.damageType == 2
		    && projectile.remainingTicks == 254
		    && projectile.speed == 16;
	}));
}

REPLAY_CHECK(ExecutesFlameWaveBranchesAndSegmentMovement)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 24;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.projectiles.size(), 9U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 25
		    && projectile.damageType == 1
		    && projectile.remainingTicks == 254
		    && projectile.speed == 16;
	}));
}

REPLAY_CHECK(ExecutesChainLightningFanOutAndImpactResolution)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 28;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.combatTargetHitPoints, 94);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 29;
	}),
	    2);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 4;
	}),
	    2);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return (projectile.behavior == 29 && projectile.remainingTicks == 254)
		    || (projectile.behavior == 4 && projectile.remainingTicks == 5);
	}));
}

REPLAY_CHECK(ExecutesSecondaryChainLightningCastWithConcurrentControllers)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 28;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerMana, 1208);
	EXPECT_LT(state.life, fixture.initialState.life);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 28;
	}),
	    0);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 29
		    && (projectile.sourceEntityId == 1 || projectile.sourceEntityId == 8);
	}),
	    2);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RemovesInvalidChainLightningControllersWithoutRandomness)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionX = 1;
	fixture.commands.push_back(move);
	fixture.initialProjectiles = {
		{ .entityId = 0x80000010U, .sourceEntityId = 99U, .spellId = 16U, .levelId = 1U, .positionX = 11, .positionY = 10, .targetX = 20, .targetY = 10, .remainingTicks = 1U, .behavior = 28 },
		{ .entityId = 0x80000011U, .sourceEntityId = 1U, .spellId = 15U, .levelId = 1U, .positionX = 11, .positionY = 10, .targetX = 20, .targetY = 10, .remainingTicks = 1U, .behavior = 28 },
		{ .entityId = 0x80000012U, .sourceEntityId = 1U, .spellId = 16U, .levelId = 2U, .positionX = 11, .positionY = 10, .targetX = 20, .targetY = 10, .remainingTicks = 1U, .behavior = 28 },
	};

	const auto createState = [&]() {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		state.spellProjectileBehavior = 28;
		return state;
	};
	ReplayFixture baselineFixture = fixture;
	baselineFixture.initialProjectiles.clear();
	ReplayFixtureExecutionState baselineState = createState();
	ReplayFixtureExecutionResult baselineResult;
	ASSERT_TRUE(ExecuteReplayFixture(baselineFixture, baselineState, baselineResult, error)) << error;
	ReplayFixtureExecutionState state = createState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;

	EXPECT_EQ(state.randomState, baselineState.randomState);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 28 || projectile.behavior == 29;
	}),
	    0);
}

REPLAY_INPUT_CHECK(RemovesInvalidChainLightningBoltsBeforeAdvancement)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialProjectiles.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionX = 1;
	fixture.commands.push_back(move);

	const auto createState = [&]() {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		state.spellProjectileBehavior = 28;
		return state;
	};
	const auto createInvalidBolt = [](uint32_t entityId, uint32_t sourceEntityId, uint32_t spellId, uint32_t levelId = 1U) {
		ReplayFixtureProjectileState bolt;
		bolt.entityId = entityId;
		bolt.sourceEntityId = sourceEntityId;
		bolt.spellId = spellId;
		bolt.levelId = levelId;
		bolt.positionX = 11;
		bolt.positionY = 10;
		bolt.targetX = 20;
		bolt.targetY = 10;
		bolt.startX = 11;
		bolt.startY = 10;
		bolt.velocityX = 32 << 16;
		bolt.remainingTicks = 256;
		bolt.behavior = 29;
		bolt.damageType = 2;
		bolt.resistantDamageDivisor = 4;
		return bolt;
	};
	ReplayFixtureExecutionState baselineState = createState();
	ReplayFixtureExecutionResult baselineResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, baselineState, baselineResult, error)) << error;
	ReplayFixtureExecutionState state = createState();
	state.projectiles.push_back(createInvalidBolt(0x80000010U, 99U, 16U));
	state.projectiles.push_back(createInvalidBolt(0x80000011U, 1U, 3U));
	state.projectiles.push_back(createInvalidBolt(0x80000012U, 1U, 16U, 2U));
	auto invalidOwnerSegment = createInvalidBolt(0x80000013U, 99U, 16U);
	invalidOwnerSegment.behavior = 4;
	state.projectiles.push_back(invalidOwnerSegment);
	auto invalidLevelSegment = createInvalidBolt(0x80000014U, 1U, 16U, 2U);
	invalidLevelSegment.behavior = 4;
	state.projectiles.push_back(invalidLevelSegment);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;

	EXPECT_EQ(state.randomState, baselineState.randomState);
	EXPECT_TRUE(state.projectiles.empty());
}

REPLAY_INPUT_CHECK(AdvancesChainLightningBoltsByEntityIdIncludingNewSegments)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialProjectiles.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 28;

	ReplayFixtureProjectileState existingBolt;
	existingBolt.entityId = 0x80000010U;
	existingBolt.sourceEntityId = 1;
	existingBolt.spellId = 16;
	existingBolt.levelId = 1;
	existingBolt.positionX = 11;
	existingBolt.positionY = 10;
	existingBolt.targetX = 20;
	existingBolt.targetY = 10;
	existingBolt.startX = 11;
	existingBolt.startY = 10;
	existingBolt.velocityX = 32 << 16;
	existingBolt.remainingTicks = 256;
	existingBolt.behavior = 29;
	existingBolt.damageType = 2;
	existingBolt.resistantDamageDivisor = 4;

	ReplayFixtureProjectileState higherIdBolt = existingBolt;
	higherIdBolt.entityId = 0x80000011U;
	// Reverse storage order so the late projectile phase must sort the bolts.
	state.projectiles.push_back(higherIdBolt);
	state.projectiles.push_back(existingBolt);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	ASSERT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 29;
	}),
	    2);
	ASSERT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 4;
	}),
	    2);
	const auto lowIdSegment = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.entityId == 0x80000012U;
	});
	ASSERT_NE(lowIdSegment, state.projectiles.end());
	EXPECT_EQ(lowIdSegment->behavior, 4);
	EXPECT_EQ(lowIdSegment->remainingTicks, 5U);
	EXPECT_EQ(lowIdSegment->damage, 192);
	const auto higherIdSegment = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.entityId == 0x80000013U;
	});
	ASSERT_NE(higherIdSegment, state.projectiles.end());
	EXPECT_EQ(higherIdSegment->behavior, 4);
	EXPECT_EQ(higherIdSegment->remainingTicks, 5U);
	EXPECT_EQ(higherIdSegment->damage, 256);
	EXPECT_EQ(state.randomState, 3892940362U);
}

REPLAY_INPUT_CHECK(AdvancesChainLightningControllersAndBoltsInGlobalEntityOrder)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialProjectiles.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	const auto createController = [](uint32_t entityId, int32_t targetY) {
		ReplayFixtureProjectileState controller;
		controller.entityId = entityId;
		controller.sourceEntityId = 1;
		controller.spellId = 16;
		controller.levelId = 1;
		controller.positionX = 5;
		controller.positionY = 5;
		controller.targetX = 8;
		controller.targetY = targetY;
		controller.startX = 5;
		controller.startY = 5;
		controller.remainingTicks = 1;
		controller.behavior = 28;
		controller.damageType = 2;
		controller.effectiveSpellLevel = 1;
		controller.resistantDamageDivisor = 4;
		return controller;
	};
	ReplayFixtureProjectileState existingBolt;
	existingBolt.entityId = 0x80000010U;
	existingBolt.sourceEntityId = 1;
	existingBolt.spellId = 16;
	existingBolt.levelId = 1;
	existingBolt.positionX = 11;
	existingBolt.positionY = 10;
	existingBolt.targetX = 20;
	existingBolt.targetY = 10;
	existingBolt.startX = 11;
	existingBolt.startY = 10;
	existingBolt.velocityX = 32 << 16;
	existingBolt.remainingTicks = 256;
	existingBolt.behavior = 29;
	existingBolt.damageType = 2;
	existingBolt.speed = 32;
	existingBolt.resistantDamageDivisor = 4;
	state.projectiles.push_back(createController(0x80000012U, 7));
	state.projectiles.push_back(createController(0x80000011U, 5));
	state.projectiles.push_back(existingBolt);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 28;
	}),
	    0);
	ASSERT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 29;
	}),
	    3);
	const auto lowerControllerBolt = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.entityId == 0x80000014U;
	});
	ASSERT_NE(lowerControllerBolt, state.projectiles.end());
	EXPECT_EQ(lowerControllerBolt->targetY, 5);
	const auto higherControllerBolt = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.entityId == 0x80000015U;
	});
	ASSERT_NE(higherControllerBolt, state.projectiles.end());
	EXPECT_EQ(higherControllerBolt->targetY, 7);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 4 && projectile.spellId == 16;
	}),
	    3);
	const auto firstSegment = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.entityId == 0x80000013U;
	});
	ASSERT_NE(firstSegment, state.projectiles.end());
	EXPECT_EQ(firstSegment->behavior, 4);
	EXPECT_EQ(firstSegment->remainingTicks, 5U);
	EXPECT_EQ(state.randomState, 1914036127U);
}

REPLAY_INPUT_CHECK(AdvancesChainLightningControllerBeforeHigherIdFireball)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialProjectiles.clear();
	fixture.initialState.secondaryPlayer = {};
	fixture.initialState.magic = 100;
	fixture.initialState.combatTargetEntityId = 50;
	fixture.initialState.combatTargetLevelId = fixture.initialState.levelId;
	fixture.initialState.combatTargetPositionX = 21;
	fixture.initialState.combatTargetPositionY = 20;
	fixture.initialState.combatTargetHitPoints = 100;
	fixture.initialState.combatTargetMaxHitPoints = 100;
	fixture.initialState.combatTargetFireResistance = 0;
	fixture.initialState.combatTargetMagicResistance = 0;
	fixture.initialState.combatTargetPetrified = false;
	fixture.gameMode = "SinglePlayer";
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureProjectileState fireball;
	fireball.entityId = 0x80000011U;
	fireball.sourceEntityId = 1;
	fireball.spellId = 12;
	fireball.levelId = fixture.initialState.levelId;
	fireball.positionX = 20;
	fireball.positionY = 20;
	fireball.targetX = 21;
	fireball.targetY = 20;
	fireball.damage = 4;
	fireball.damageType = 1;
	fireball.remainingTicks = 256;
	fireball.behavior = 16;
	fireball.startX = 20;
	fireball.startY = 20;
	fireball.velocityX = 16 << 16;
	fireball.velocityY = 8 << 16;
	fireball.speed = 16;
	fireball.resistantDamageDivisor = 4;

	ReplayFixtureProjectileState controller;
	controller.entityId = 0x80000010U;
	controller.sourceEntityId = 1;
	controller.spellId = 16;
	controller.levelId = fixture.initialState.levelId;
	controller.positionX = 5;
	controller.positionY = 5;
	controller.targetX = 8;
	controller.targetY = 5;
	controller.startX = 5;
	controller.startY = 5;
	controller.remainingTicks = 1;
	controller.behavior = 28;
	controller.damageType = 2;
	controller.effectiveSpellLevel = 1;
	controller.resistantDamageDivisor = 4;
	// Reverse storage order so phase precedence, not vector insertion, controls RNG.
	state.projectiles.push_back(fireball);
	state.projectiles.push_back(controller);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 96);
	const auto impactedFireball = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000011U;
	    });
	ASSERT_NE(impactedFireball, state.projectiles.end());
	EXPECT_EQ(impactedFireball->phase, 1);
	const auto spawnedBolt = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000012U;
	    });
	ASSERT_NE(spawnedBolt, state.projectiles.end());
	EXPECT_EQ(spawnedBolt->behavior, 29);
	const auto spawnedSegment = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000013U;
	    });
	ASSERT_NE(spawnedSegment, state.projectiles.end());
	EXPECT_EQ(spawnedSegment->behavior, 4);
	EXPECT_EQ(spawnedSegment->damage, 192);
	EXPECT_EQ(state.randomState, 3657601072U);
}

REPLAY_INPUT_CHECK(AdvancesChainLightningBoltsAndFireballByGlobalEntityOrder)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.initialProjectiles.clear();
	fixture.initialState.secondaryPlayer = {};
	fixture.initialState.magic = 100;
	fixture.initialState.combatTargetEntityId = 50;
	fixture.initialState.combatTargetLevelId = fixture.initialState.levelId;
	fixture.initialState.combatTargetPositionX = 21;
	fixture.initialState.combatTargetPositionY = 20;
	fixture.initialState.combatTargetHitPoints = 100;
	fixture.initialState.combatTargetMaxHitPoints = 100;
	fixture.initialState.combatTargetFireResistance = 0;
	fixture.initialState.combatTargetMagicResistance = 0;
	fixture.initialState.combatTargetPetrified = false;
	fixture.rngSeed = 4;
	fixture.gameMode = "SinglePlayer";
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureProjectileState fireball;
	fireball.entityId = 0x80000011U;
	fireball.sourceEntityId = 1;
	fireball.spellId = 12;
	fireball.levelId = fixture.initialState.levelId;
	fireball.positionX = 20;
	fireball.positionY = 20;
	fireball.targetX = 21;
	fireball.targetY = 20;
	fireball.damage = 4;
	fireball.damageType = 1;
	fireball.remainingTicks = 256;
	fireball.behavior = 16;
	fireball.startX = 20;
	fireball.startY = 20;
	fireball.velocityX = 16 << 16;
	fireball.velocityY = 8 << 16;
	fireball.speed = 16;
	fireball.resistantDamageDivisor = 4;

	ReplayFixtureProjectileState bolt;
	bolt.entityId = 0x80000012U;
	bolt.sourceEntityId = 1;
	bolt.spellId = 16;
	bolt.levelId = fixture.initialState.levelId;
	bolt.positionX = 11;
	bolt.positionY = 10;
	bolt.targetX = 20;
	bolt.targetY = 10;
	bolt.startX = 11;
	bolt.startY = 10;
	bolt.velocityX = 32 << 16;
	bolt.remainingTicks = 256;
	bolt.behavior = 29;
	bolt.damageType = 2;
	bolt.resistantDamageDivisor = 4;
	auto lowerIdBolt = bolt;
	lowerIdBolt.entityId = 0x80000010U;
	// Reverse storage order and straddle the Fireball with Chain bolts.
	state.projectiles.push_back(bolt);
	state.projectiles.push_back(fireball);
	state.projectiles.push_back(lowerIdBolt);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 96);
	const auto impactedFireball = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000011U;
	    });
	ASSERT_NE(impactedFireball, state.projectiles.end());
	EXPECT_EQ(impactedFireball->phase, 1);
	const auto existingBolt = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000010U;
	    });
	ASSERT_NE(existingBolt, state.projectiles.end());
	EXPECT_EQ(existingBolt->remainingTicks, 254U);
	const auto laterBolt = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000012U;
	    });
	ASSERT_NE(laterBolt, state.projectiles.end());
	EXPECT_EQ(laterBolt->behavior, 29);
	EXPECT_EQ(laterBolt->remainingTicks, 254U);
	const auto firstSegment = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000013U;
	    });
	ASSERT_NE(firstSegment, state.projectiles.end());
	EXPECT_EQ(firstSegment->behavior, 4);
	EXPECT_EQ(firstSegment->remainingTicks, 5U);
	const auto secondSegment = std::find_if(
	    state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		    return projectile.entityId == 0x80000014U;
	    });
	ASSERT_NE(secondSegment, state.projectiles.end());
	EXPECT_EQ(secondSegment->behavior, 4);
	EXPECT_EQ(secondSegment->remainingTicks, 5U);
	EXPECT_EQ(state.randomState, 3647662738U);
}

REPLAY_CHECK(ExecutesImmolationRadialFanControllerAndFireballs)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 43;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.projectiles.size(), 36U);
	for (const auto &projectile : state.projectiles) {
		EXPECT_EQ(projectile.behavior, 16);
		EXPECT_EQ(projectile.damageType, 1);
		EXPECT_EQ(projectile.remainingTicks, 255U);
		EXPECT_EQ(projectile.speed, 16);
		EXPECT_EQ(projectile.impactLifetime, 1);
	}
}

REPLAY_CHECK(ExecutesSecondaryImmolationCastAgainstPrimaryPlayer)
{
	std::string error;
	ASSERT_EQ(fixture.checkpoints.size(), 4U);
	std::vector<uint32_t> tickThreeImpactedIds;

	for (size_t checkpointIndex = 0; checkpointIndex < fixture.checkpoints.size(); ++checkpointIndex) {
		ReplayFixture checkpointFixture = fixture;
		checkpointFixture.checkpoints.resize(checkpointIndex + 1);
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		state.spellProjectileBehavior = 43;

		ReplayFixtureExecutionResult result;
		ASSERT_TRUE(ExecuteReplayFixture(checkpointFixture, state, result, error)) << error;
		ASSERT_EQ(result.transitions.size(), 1U);
		EXPECT_TRUE(result.transitions[0].accepted);
		EXPECT_EQ(state.lastAppliedTick, fixture.checkpoints[checkpointIndex].tick);
		EXPECT_EQ(
		    ComputeReplayFixtureStateHash(state),
		    fixture.checkpoints[checkpointIndex].stateSha256);
		if (checkpointIndex == 0) {
			const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
				return projectile.sourceEntityId == 8;
			});
			ASSERT_NE(controller, state.projectiles.end());
			EXPECT_EQ(controller->spellId, 45U);
			EXPECT_EQ(controller->behavior, 43);
			EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
				return projectile.sourceEntityId == 8;
			}),
			    1);
		} else if (checkpointIndex == 1) {
			std::vector<const ReplayFixtureProjectileState *> fireballs;
			for (const auto &projectile : state.projectiles) {
				if (projectile.sourceEntityId == 8)
					fireballs.push_back(&projectile);
			}
			ASSERT_EQ(fireballs.size(), 36U);
			std::sort(fireballs.begin(), fireballs.end(), [](const auto *left, const auto *right) {
				return left->entityId < right->entityId;
			});
			EXPECT_EQ(fireballs.front()->entityId, 0x80000001U);
			EXPECT_EQ(fireballs.back()->entityId, 0x80000024U);
			EXPECT_EQ(fireballs[0]->targetX, 14);
			EXPECT_EQ(fireballs[0]->targetY, 10);
			EXPECT_EQ(fireballs[1]->targetX, 6);
			EXPECT_EQ(fireballs[1]->targetY, 10);
			EXPECT_TRUE(std::any_of(fireballs.begin(), fireballs.end(), [](const auto *projectile) {
				return projectile->traveledX != 0 || projectile->traveledY != 0;
			}));
		} else if (checkpointIndex == 2) {
			for (const auto &projectile : state.projectiles) {
				if (projectile.sourceEntityId != 8 || projectile.phase != 1)
					continue;
				tickThreeImpactedIds.push_back(projectile.entityId);
				EXPECT_EQ(projectile.remainingTicks, 1U);
			}
			EXPECT_FALSE(tickThreeImpactedIds.empty());
		} else if (checkpointIndex == 3) {
			for (const uint32_t entityId : tickThreeImpactedIds) {
				EXPECT_TRUE(std::none_of(state.projectiles.begin(), state.projectiles.end(), [entityId](const auto &projectile) {
					return projectile.entityId == entityId;
				}));
			}
		}

		if (checkpointIndex != fixture.checkpoints.size() - 1)
			continue;
		EXPECT_LT(state.life, fixture.initialState.life);
		EXPECT_LT(state.secondaryPlayerMana, fixture.initialState.secondaryPlayer.mana);
		EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
		EXPECT_TRUE(std::none_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
			return projectile.behavior == 43;
		}));
		EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
			return projectile.sourceEntityId == 8
			    && projectile.spellId == 45
			    && projectile.behavior == 16
			    && projectile.damageType == 1;
		}));
	}
}

REPLAY_INPUT_CHECK(AdvancesConcurrentImmolationControllersInEntityOrder)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);
	ReplayFixtureInitialProjectile secondaryController;
	secondaryController.entityId = 0x80000012U;
	secondaryController.sourceEntityId = 8;
	secondaryController.spellId = 45;
	secondaryController.levelId = 1;
	secondaryController.positionX = 10;
	secondaryController.positionY = 10;
	secondaryController.targetX = 14;
	secondaryController.targetY = 10;
	secondaryController.damage = 128;
	secondaryController.damageType = 1;
	secondaryController.remainingTicks = 1;
	secondaryController.behavior = 43;
	ReplayFixtureInitialProjectile primaryController = secondaryController;
	primaryController.entityId = 0x80000011U;
	primaryController.sourceEntityId = 1;
	primaryController.positionX = 11;
	fixture.initialProjectiles = { secondaryController, primaryController };

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 43;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;

	ASSERT_EQ(state.projectiles.size(), 72U);
	std::sort(state.projectiles.begin(), state.projectiles.end(), [](const auto &left, const auto &right) {
		return left.entityId < right.entityId;
	});
	for (size_t index = 0; index < state.projectiles.size(); ++index) {
		const uint32_t expectedSource = index < 36 ? 1U : 8U;
		EXPECT_EQ(state.projectiles[index].entityId, 0x80000013U + index);
		EXPECT_EQ(state.projectiles[index].sourceEntityId, expectedSource);
		EXPECT_EQ(state.projectiles[index].spellId, 45U);
		EXPECT_EQ(state.projectiles[index].behavior, 16);
	}
}

REPLAY_INPUT_CHECK(RejectsInvalidImmolationSpellBeforeFanAllocation)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);
	ReplayFixtureInitialProjectile invalidController;
	invalidController.entityId = 0x80000011U;
	invalidController.sourceEntityId = 8;
	invalidController.spellId = 16;
	invalidController.levelId = 1;
	invalidController.positionX = 10;
	invalidController.positionY = 10;
	invalidController.remainingTicks = 1;
	invalidController.behavior = 43;
	fixture.initialProjectiles = { invalidController };

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 43;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;

	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.randomState, static_cast<uint32_t>(fixture.rngSeed));
}

REPLAY_CHECK(ExecutesElementalRetargetingProjectileLifecycle)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 35;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 35);
	EXPECT_EQ(state.projectiles[0].damageType, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].speed, 16);
	EXPECT_EQ(state.projectiles[0].impactLifetime, 14);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(ElementalGeometryAndFutureTileTargetingMatchNativeRules)
{
	const auto &json = input.json;
	const auto &fixture = input.fixture;
	std::string error;

	const auto execute = [&error](const ReplayFixture &caseFixture) {
		ReplayFixtureExecutionState state;
		state.entityId = 1;
		state.life = caseFixture.initialState.life;
		state.lifeMaximum = caseFixture.initialState.lifeMaximum;
		state.mana = caseFixture.initialState.mana;
		state.manaMaximum = caseFixture.initialState.manaMaximum;
		state.positionX = caseFixture.initialState.positionX;
		state.positionY = caseFixture.initialState.positionY;
		state.levelId = caseFixture.initialState.levelId;
		state.characterLevel = caseFixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(caseFixture.initialState.characterClass);
		state.abilitySpellId = caseFixture.initialState.abilitySpellId;
		state.memorizedSpells = caseFixture.initialState.memorizedSpells;
		state.spellProjectileBehavior = caseFixture.initialState.abilitySpellId == 31 ? 35 : 0;
		state.attributes[2] = caseFixture.initialState.magic;
		state.attributes[3] = caseFixture.initialState.magic;
		state.attributes[4] = caseFixture.initialState.dexterity;
		state.attributes[5] = caseFixture.initialState.dexterity;
		ReplayFixtureExecutionResult result;
		const bool succeeded = ExecuteReplayFixture(caseFixture, state, result, error);
		return std::tuple { succeeded, std::move(state), std::move(result) };
	};
	const auto pendingHashes = [](ReplayFixture &caseFixture) {
		for (auto &checkpoint : caseFixture.checkpoints)
			checkpoint.stateSha256 = "pending";
	};
	const auto keepThrough = [](ReplayFixture &caseFixture, uint64_t tick) {
		caseFixture.checkpoints.erase(
		    std::remove_if(
		        caseFixture.checkpoints.begin(),
		        caseFixture.checkpoints.end(),
		        [tick](const auto &checkpoint) { return checkpoint.tick > tick; }),
		    caseFixture.checkpoints.end());
	};
	const auto expectInvalidGeometry = [&json](std::string_view from, std::string_view to) {
		std::string invalidJson = json;
		const size_t position = invalidJson.find(from);
		ASSERT_NE(position, std::string::npos);
		invalidJson.replace(position, from.size(), to);
		ReplayFixture invalidFixture;
		std::string invalidError;
		EXPECT_FALSE(ParseReplayFixture(invalidJson, invalidFixture, invalidError));
		EXPECT_EQ(invalidError, "Replay fixture contains invalid map geometry.");
	};
	expectInvalidGeometry("\"level_width\": 40", "\"level_width\": 0");
	expectInvalidGeometry("\"blocked_cells\": [413]", "\"blocked_cells\": [413, 413]");
	expectInvalidGeometry("\"blocked_cells\": [413]", "\"blocked_cells\": [1600]");
	const auto expectInvalidActor = [&json](std::string_view from, std::string_view to) {
		std::string invalidJson = json;
		const size_t widthPosition = invalidJson.find("\"level_width\": 40");
		ASSERT_NE(widthPosition, std::string::npos);
		invalidJson.replace(widthPosition, std::string_view("\"level_width\": 40").size(), "\"level_width\": 16");
		const size_t actorPosition = invalidJson.find(from);
		ASSERT_NE(actorPosition, std::string::npos);
		invalidJson.replace(actorPosition, from.size(), to);
		ReplayFixture invalidFixture;
		std::string invalidError;
		EXPECT_FALSE(ParseReplayFixture(invalidJson, invalidFixture, invalidError));
		EXPECT_EQ(invalidError, "Replay fixture contains an out-of-level initial actor position.");
	};
	expectInvalidActor("\"position_x\": 10", "\"position_x\": 16");
	expectInvalidActor("\"combat_target_position_x\": 15", "\"combat_target_position_x\": 16");
	expectInvalidActor("\"combat_target_future_position_x\": 14", "\"combat_target_future_position_x\": 16");

	ReplayFixture futureTileFixture = fixture;
	keepThrough(futureTileFixture, 14);
	pendingHashes(futureTileFixture);
	const auto [futureTileSucceeded, futureTileState, futureTileResult] = execute(futureTileFixture);
	ASSERT_TRUE(futureTileSucceeded) << error;
	ASSERT_EQ(futureTileResult.transitions.size(), 1U);
	EXPECT_EQ(futureTileState.lastAppliedTick, 14U);
	EXPECT_EQ(futureTileState.combatTargetHitPointsQ6, 639168);
	EXPECT_LT(futureTileState.combatTargetHitPointsQ6, futureTileState.combatTargetMaxHitPointsQ6);

	const auto [solidSucceeded, solidState, solidResult] = execute(fixture);
	ASSERT_TRUE(solidSucceeded) << error;
	ASSERT_EQ(solidResult.transitions.size(), 1U);
	EXPECT_EQ(solidState.lastAppliedTick, 20U);

	ReplayFixture openBurstFixture = fixture;
	openBurstFixture.initialState.blockedCells.clear();
	pendingHashes(openBurstFixture);
	const auto [openSucceeded, openState, openResult] = execute(openBurstFixture);
	ASSERT_TRUE(openSucceeded) << error;
	ASSERT_EQ(openResult.transitions.size(), 1U);
	EXPECT_LT(openState.combatTargetHitPointsQ6, solidState.combatTargetHitPointsQ6);

	ReplayFixture hiddenTargetFixture = fixture;
	hiddenTargetFixture.initialState.combatTargetSneakHidden = true;
	keepThrough(hiddenTargetFixture, 14);
	pendingHashes(hiddenTargetFixture);
	const auto [hiddenTargetSucceeded, hiddenTargetState, hiddenTargetResult] = execute(hiddenTargetFixture);
	ASSERT_TRUE(hiddenTargetSucceeded) << error;
	ASSERT_EQ(hiddenTargetResult.transitions.size(), 1U);
	EXPECT_EQ(hiddenTargetState.combatTargetHitPointsQ6, 639168);

	ReplayFixture wallFixture = fixture;
	wallFixture.initialState.missileBlockedCells = { 412 };
	keepThrough(wallFixture, 8);
	pendingHashes(wallFixture);
	const auto [wallSucceeded, wallState, wallResult] = execute(wallFixture);
	ASSERT_TRUE(wallSucceeded) << error;
	ASSERT_EQ(wallResult.transitions.size(), 1U);
	ASSERT_EQ(wallState.projectiles.size(), 1U);
	EXPECT_EQ(wallState.projectiles[0].phase, 1);
	EXPECT_EQ(wallState.projectiles[0].positionX, 12);
	EXPECT_EQ(wallState.projectiles[0].positionY, 10);
	EXPECT_EQ(wallState.combatTargetHitPointsQ6,
	    static_cast<int32_t>(wallFixture.initialState.combatTargetHitPoints * 64));

	ReplayFixture boundaryFixture = fixture;
	boundaryFixture.initialState.levelWidth = 12;
	boundaryFixture.initialState.blockedCells.clear();
	boundaryFixture.initialState.missileBlockedCells.clear();
	boundaryFixture.initialState.combatTargetEntityId = 0;
	keepThrough(boundaryFixture, 8);
	pendingHashes(boundaryFixture);
	const auto [boundarySucceeded, boundaryState, boundaryResult] = execute(boundaryFixture);
	ASSERT_TRUE(boundarySucceeded) << error;
	ASSERT_EQ(boundaryResult.transitions.size(), 1U);
	ASSERT_EQ(boundaryState.projectiles.size(), 1U);
	EXPECT_EQ(boundaryState.projectiles[0].phase, 1);
	EXPECT_EQ(boundaryState.projectiles[0].positionX, 12);
	EXPECT_EQ(boundaryState.projectiles[0].positionY, 10);
}

REPLAY_CHECK(ExecutesSecondaryElementalAgainstPrimaryPlayerCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 35;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_EQ(state.life, 18876) << "mana=" << state.secondaryPlayerMana << " facing="
	                             << state.secondaryPlayerFacingDirection << " rng=" << state.randomState
	                             << " projectiles=" << state.projectiles.size();
	EXPECT_EQ(state.secondaryPlayerMana, 4016);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.randomState, 2656185176U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(AdvancesSecondaryElementalImpactsInEntityOrderRegardlessOfStorageOrder)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	fixture.initialState.magic = 100;
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	const auto createProjectiles = [&fixture]() {
		ReplayFixtureInitialProjectile primary;
		primary.entityId = 0x80000011U;
		primary.sourceEntityId = 1;
		primary.spellId = 31;
		primary.levelId = 1;
		primary.positionX = fixture.initialState.positionX;
		primary.positionY = fixture.initialState.positionY;
		primary.targetX = primary.positionX;
		primary.targetY = primary.positionY;
		primary.damage = 640;
		primary.damageType = 1;
		primary.remainingTicks = 1;
		primary.behavior = 35;
		primary.phase = 1;
		primary.impactLifetime = 14;
		ReplayFixtureInitialProjectile secondary = primary;
		secondary.entityId = 0x80000010U;
		secondary.sourceEntityId = 8;
		secondary.positionX = fixture.initialState.secondaryPlayer.positionX;
		secondary.positionY = fixture.initialState.secondaryPlayer.positionY;
		secondary.targetX = secondary.positionX;
		secondary.targetY = secondary.positionY;
		return std::pair { primary, secondary };
	};
	const auto execute = [&fixture, &error](std::vector<ReplayFixtureInitialProjectile> projectiles) {
		ReplayFixture runFixture = fixture;
		runFixture.initialProjectiles = std::move(projectiles);
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.life = runFixture.initialState.life;
		state.lifeMaximum = runFixture.initialState.lifeMaximum;
		state.positionX = runFixture.initialState.positionX;
		state.positionY = runFixture.initialState.positionY;
		state.levelId = runFixture.initialState.levelId;
		state.characterLevel = runFixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(runFixture.initialState.characterClass);
		state.attributes[2] = runFixture.initialState.magic;
		state.attributes[3] = runFixture.initialState.magic;
		state.spellProjectileBehavior = 35;
		ReplayFixtureExecutionResult result;
		if (!ExecuteReplayFixture(runFixture, state, result, error))
			return std::tuple { false, 0, 0, 0U, std::vector<ReplayFixtureProjectileState> {} };
		return std::tuple { true, state.life, state.secondaryPlayerLife, state.randomState, state.projectiles };
	};
	const auto [primary, secondary] = createProjectiles();
	const auto reversedStorage = execute({ primary, secondary });
	const auto sortedStorage = execute({ secondary, primary });
	ASSERT_TRUE(std::get<0>(reversedStorage)) << error;
	ASSERT_TRUE(std::get<0>(sortedStorage)) << error;
	EXPECT_EQ(std::get<1>(reversedStorage), 20000);
	EXPECT_EQ(std::get<2>(reversedStorage), 9680);
	EXPECT_EQ(std::get<3>(reversedStorage), 1058065735U);
	EXPECT_EQ(std::get<1>(reversedStorage), std::get<1>(sortedStorage));
	EXPECT_EQ(std::get<2>(reversedStorage), std::get<2>(sortedStorage));
	EXPECT_EQ(std::get<3>(reversedStorage), std::get<3>(sortedStorage));
	EXPECT_TRUE(std::get<4>(reversedStorage).empty());
	EXPECT_TRUE(std::get<4>(sortedStorage).empty());
}

REPLAY_INPUT_CHECK(RejectsInvalidElementalOwnerSpellLevelAndLifeBeforeRng)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);
	const auto makeProjectile = [](uint32_t entityId, uint32_t owner, uint32_t spellId, uint32_t levelId) {
		ReplayFixtureInitialProjectile projectile;
		projectile.entityId = entityId;
		projectile.sourceEntityId = owner;
		projectile.spellId = spellId;
		projectile.levelId = levelId;
		projectile.positionX = 10;
		projectile.positionY = 10;
		projectile.targetX = 11;
		projectile.targetY = 10;
		projectile.damage = 640;
		projectile.damageType = 1;
		projectile.remainingTicks = 1;
		projectile.behavior = 35;
		projectile.phase = 1;
		projectile.impactLifetime = 14;
		return projectile;
	};
	fixture.initialProjectiles = {
		makeProjectile(0x80000010U, 99U, 31U, 1U),
		makeProjectile(0x80000011U, 8U, 16U, 1U),
		makeProjectile(0x80000012U, 8U, 31U, 2U),
	};

	const auto execute = [&error](
	                         const ReplayFixture &runFixture,
	                         uint32_t primaryCombatMode = 0,
	                         std::vector<ReplayFixtureProjectileState> seededProjectiles = {}) {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.combatMode = primaryCombatMode;
		state.life = runFixture.initialState.life;
		state.lifeMaximum = runFixture.initialState.lifeMaximum;
		state.positionX = runFixture.initialState.positionX;
		state.positionY = runFixture.initialState.positionY;
		state.levelId = runFixture.initialState.levelId;
		state.characterLevel = runFixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(runFixture.initialState.characterClass);
		state.attributes[2] = runFixture.initialState.magic;
		state.attributes[3] = runFixture.initialState.magic;
		state.spellProjectileBehavior = 35;
		state.projectiles = std::move(seededProjectiles);
		ReplayFixtureExecutionResult result;
		const bool executed = ExecuteReplayFixture(runFixture, state, result, error);
		const int32_t projectilePhase = state.projectiles.empty() ? -1 : state.projectiles.front().phase;
		return std::tuple {
			executed,
			state.randomState,
			state.projectiles.size(),
			state.life,
			state.secondaryPlayerLife,
			state.objectDestroyed,
			projectilePhase,
		};
	};
	const auto invalidKinds = execute(fixture);
	ASSERT_TRUE(std::get<0>(invalidKinds)) << error;
	EXPECT_EQ(std::get<1>(invalidKinds), static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_EQ(std::get<2>(invalidKinds), 0U);

	ReplayFixture deadOwnerFixture = fixture;
	deadOwnerFixture.initialProjectiles = { makeProjectile(0x80000013U, 8U, 31U, 1U) };
	deadOwnerFixture.initialState.secondaryPlayer.life = 0;
	const auto deadOwner = execute(deadOwnerFixture);
	ASSERT_TRUE(std::get<0>(deadOwner)) << error;
	EXPECT_EQ(std::get<1>(deadOwner), static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_EQ(std::get<2>(deadOwner), 0U);

	for (const uint32_t targetMode : { 10U, 11U }) {
		ReplayFixture primaryTransition = fixture;
		auto secondaryOwned = makeProjectile(0x80000020U, 8U, 31U, 1U);
		secondaryOwned.phase = 0;
		secondaryOwned.positionX = 11;
		secondaryOwned.targetX = 20;
		secondaryOwned.remainingTicks = 8;
		primaryTransition.initialProjectiles = { secondaryOwned };
		const auto primaryExcluded = execute(primaryTransition, targetMode);
		ASSERT_TRUE(std::get<0>(primaryExcluded)) << error;
		EXPECT_EQ(std::get<1>(primaryExcluded), static_cast<uint32_t>(fixture.rngSeed));
		EXPECT_EQ(std::get<3>(primaryExcluded), fixture.initialState.life);
		EXPECT_EQ(std::get<4>(primaryExcluded), fixture.initialState.secondaryPlayer.life);

		ReplayFixture secondaryTransition = fixture;
		secondaryTransition.initialState.secondaryPlayer.combatMode = targetMode;
		auto primaryOwned = makeProjectile(0x80000021U, 1U, 31U, 1U);
		primaryOwned.positionX = 11;
		secondaryTransition.initialProjectiles = { primaryOwned };
		const auto secondaryExcluded = execute(secondaryTransition);
		ASSERT_TRUE(std::get<0>(secondaryExcluded)) << error;
		EXPECT_EQ(std::get<1>(secondaryExcluded), static_cast<uint32_t>(fixture.rngSeed));
		EXPECT_EQ(std::get<3>(secondaryExcluded), fixture.initialState.life);
		EXPECT_EQ(std::get<4>(secondaryExcluded), fixture.initialState.secondaryPlayer.life);
	}

	ReplayFixture repeatedTargetFixture = fixture;
	repeatedTargetFixture.initialProjectiles.clear();
	ReplayFixtureProjectileState repeatedTarget;
	repeatedTarget.entityId = 0x80000022U;
	repeatedTarget.sourceEntityId = 8;
	repeatedTarget.spellId = 31;
	repeatedTarget.levelId = 1;
	repeatedTarget.phase = 0;
	repeatedTarget.positionX = 11;
	repeatedTarget.positionY = 10;
	repeatedTarget.startX = 11;
	repeatedTarget.startY = 10;
	repeatedTarget.targetX = 20;
	repeatedTarget.targetY = 20;
	repeatedTarget.remainingTicks = 8;
	repeatedTarget.behavior = 35;
	repeatedTarget.damage = 640;
	repeatedTarget.damageType = 1;
	repeatedTarget.pathIndex = 1;
	repeatedTarget.lastCollisionTargetEntityId = 1;
	const auto repeatedCollision = execute(repeatedTargetFixture, 0, { repeatedTarget });
	ASSERT_TRUE(std::get<0>(repeatedCollision)) << error;
	EXPECT_EQ(std::get<1>(repeatedCollision), static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_EQ(std::get<2>(repeatedCollision), 1U);
	EXPECT_EQ(std::get<3>(repeatedCollision), fixture.initialState.life);
	EXPECT_EQ(std::get<6>(repeatedCollision), 0);

	ReplayFixture directBlockerFixture = fixture;
	directBlockerFixture.initialState.positionX = 20;
	directBlockerFixture.initialState.positionY = 20;
	directBlockerFixture.initialState.objectEntityId = 0x80000030U;
	directBlockerFixture.initialState.objectId = 1;
	directBlockerFixture.initialState.objectPositionX = 11;
	directBlockerFixture.initialState.objectPositionY = 10;
	directBlockerFixture.initialState.objectBreakable = true;
	directBlockerFixture.initialProjectiles.clear();
	ReplayFixtureProjectileState blockedProjectile;
	blockedProjectile.entityId = 0x80000023U;
	blockedProjectile.sourceEntityId = 8;
	blockedProjectile.spellId = 31;
	blockedProjectile.levelId = 1;
	blockedProjectile.positionX = 10;
	blockedProjectile.positionY = 10;
	blockedProjectile.targetX = 11;
	blockedProjectile.targetY = 10;
	blockedProjectile.damage = 640;
	blockedProjectile.damageType = 1;
	blockedProjectile.phase = 0;
	blockedProjectile.startX = 10;
	blockedProjectile.startY = 10;
	blockedProjectile.remainingTicks = 8;
	blockedProjectile.pathIndex = 1;
	blockedProjectile.behavior = 35;
	blockedProjectile.velocityX = 32 << 16;
	blockedProjectile.velocityY = 16 << 16;
	const auto directBlocker = execute(directBlockerFixture, 0, { blockedProjectile });
	ASSERT_TRUE(std::get<0>(directBlocker)) << error;
	EXPECT_EQ(std::get<1>(directBlocker), static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_EQ(std::get<2>(directBlocker), 1U);
	EXPECT_TRUE(std::get<5>(directBlocker));
	EXPECT_EQ(std::get<6>(directBlocker), 1);

	ReplayFixture burstBlockerFixture = directBlockerFixture;
	burstBlockerFixture.initialProjectiles = {
		makeProjectile(0x80000024U, 8U, 31U, 1U),
	};
	const auto burstBlocker = execute(burstBlockerFixture);
	ASSERT_TRUE(std::get<0>(burstBlocker)) << error;
	EXPECT_EQ(std::get<1>(burstBlocker), static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_TRUE(std::get<5>(burstBlocker));
}

REPLAY_CHECK(ExecutesGuardianTurretAndFireboltAdmission)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.facingDirection = fixture.initialState.facingDirection;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 36;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 15U);
	EXPECT_EQ(state.projectiles.size(), 2U);
	EXPECT_EQ(std::count_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2;
	}),
	    1);
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 36 && projectile.remainingTicks == 16;
	}));
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 36;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->guardianState, 3);
	EXPECT_TRUE(std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2
		    && projectile.remainingTicks == 255
		    && projectile.speed == 16;
	}));
	const auto bolt = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2;
	});
	ASSERT_NE(bolt, state.projectiles.end());
	EXPECT_EQ(bolt->positionX, 10);
	EXPECT_EQ(bolt->positionY, 10);
	EXPECT_EQ(bolt->targetX, 16);
	EXPECT_EQ(bolt->targetY, 10);
	EXPECT_EQ(bolt->damage, 5);
	EXPECT_EQ(bolt->velocityX, 741440);
	EXPECT_EQ(bolt->velocityY, 370720);
	EXPECT_EQ(state.randomState, 1443805422U);
	EXPECT_FALSE(ComputeReplayFixtureStateHash(state).empty());
}

REPLAY_CHECK(ExecutesSecondaryGuardianCastAndFireboltFromTurretAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialProjectiles.size(), 0U);

	const auto makeState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.spellProjectileBehavior = 36;
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		return state;
	};
	ReplayFixtureExecutionState state = makeState();

	ReplayFixture fireFixture = fixture;
	fireFixture.checkpoints.resize(2);
	ReplayFixtureExecutionResult fireResult;
	ASSERT_TRUE(ExecuteReplayFixture(fireFixture, state, fireResult, error)) << error;
	ASSERT_EQ(fireResult.transitions.size(), 1U);
	EXPECT_TRUE(fireResult.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_EQ(state.secondaryPlayerMana, fixture.initialState.secondaryPlayer.mana - 46 * 64);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 36;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->sourceEntityId, 8U);
	EXPECT_EQ(controller->spellId, 7U);
	EXPECT_EQ(controller->positionX, 12);
	EXPECT_EQ(controller->positionY, 10);
	EXPECT_EQ(controller->remainingTicks, 128U);
	EXPECT_EQ(controller->guardianState, 3);
	const auto bolt = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2;
	});
	ASSERT_NE(bolt, state.projectiles.end());
	EXPECT_EQ(bolt->sourceEntityId, 8U);
	EXPECT_EQ(bolt->spellId, 7U);
	EXPECT_EQ(bolt->positionX, 12);
	EXPECT_EQ(bolt->positionY, 10);
	EXPECT_EQ(bolt->targetX, 14);
	EXPECT_EQ(bolt->targetY, 10);
	EXPECT_EQ(bolt->damage, 8);
	EXPECT_EQ(bolt->effectiveSpellLevel, 3);
	EXPECT_EQ(bolt->speed, 22);
	EXPECT_EQ(bolt->remainingTicks, 255U);
	EXPECT_EQ(state.randomState, 1443805422U);

	ReplayFixtureExecutionState finalState = makeState();
	ReplayFixtureExecutionResult finalResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, finalState, finalResult, error)) << error;
	EXPECT_EQ(finalState.lastAppliedTick, 26U);

	ReplayFixture damageFixture = fixture;
	ReplayFixtureCommand advance;
	advance.clientSequence = 2;
	advance.order = { .targetTick = 40, .serverReceiptSequence = 2 };
	advance.kind = "Move";
	advance.directionY = 1;
	damageFixture.commands.push_back(advance);
	damageFixture.checkpoints.push_back({ .tick = 40, .stateSha256 = "timeline-guardian-secondary-damage" });
	ReplayFixtureExecutionState damageState = makeState();
	ReplayFixtureExecutionResult damageResult;
	ASSERT_TRUE(ExecuteReplayFixture(damageFixture, damageState, damageResult, error)) << error;
	EXPECT_LT(damageState.combatTargetHitPointsQ6, fixture.initialState.combatTargetHitPoints * 64);
}

REPLAY_INPUT_CHECK(AdvancesConcurrentGuardiansInEntityOrderAndFailsClosedOnInvalidOwner)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};
	fixture.checkpoints.clear();
	fixture.commands.clear();
	ReplayFixtureCommand move;
	move.clientSequence = 1;
	move.order = { 1, 1 };
	move.kind = "Move";
	move.directionY = 1;
	fixture.commands.push_back(move);

	const auto makeState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.multiplayer = true;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.spellProjectileBehavior = 36;
		state.attributes[2] = fixture.initialState.magic;
		state.attributes[3] = fixture.initialState.magic;
		state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
		state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
		state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
		state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
		state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
		state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
		state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
		return state;
	};
	const auto makeController = [](uint32_t entityId, uint32_t sourceEntityId, uint32_t remainingTicks) {
		ReplayFixtureProjectileState controller;
		controller.entityId = entityId;
		controller.sourceEntityId = sourceEntityId;
		controller.spellId = 7;
		controller.levelId = 1;
		controller.positionX = 12;
		controller.positionY = 10;
		controller.startX = 12;
		controller.startY = 10;
		controller.targetX = 12;
		controller.targetY = 10;
		controller.remainingTicks = remainingTicks;
		controller.behavior = 36;
		controller.effectiveSpellLevel = 1;
		return controller;
	};
	const auto execute = [&](const ReplayFixture &runFixture,
	                         std::vector<ReplayFixtureProjectileState> projectiles,
	                         ReplayFixtureExecutionState &state) {
		state = makeState();
		state.projectiles = std::move(projectiles);
		ReplayFixtureExecutionResult result;
		return ExecuteReplayFixture(runFixture, state, result, error);
	};

	const auto primaryController = makeController(0x80000010U, 1U, 17U);
	const auto secondaryController = makeController(0x80000011U, 8U, 17U);
	ReplayFixtureExecutionState reversedState;
	ASSERT_TRUE(execute(fixture, { secondaryController, primaryController }, reversedState)) << error;
	ASSERT_EQ(reversedState.projectiles.size(), 4U);
	std::vector<ReplayFixtureProjectileState> bolts;
	for (const auto &projectile : reversedState.projectiles) {
		if (projectile.behavior == 2)
			bolts.push_back(projectile);
		if (projectile.behavior == 36)
			EXPECT_EQ(projectile.remainingTicks, 16U);
	}
	ASSERT_EQ(bolts.size(), 2U);
	std::sort(bolts.begin(), bolts.end(), [](const auto &left, const auto &right) {
		return left.entityId < right.entityId;
	});
	EXPECT_EQ(bolts[0].sourceEntityId, 1U);
	EXPECT_EQ(bolts[1].sourceEntityId, 8U);
	EXPECT_EQ(bolts[0].positionX, 12);
	EXPECT_EQ(bolts[1].positionX, 12);
	EXPECT_EQ(bolts[1].speed, 22);
	EXPECT_EQ(bolts[1].effectiveSpellLevel, 3);
	ReplayFixtureExecutionState orderedState;
	ASSERT_TRUE(execute(fixture, { primaryController, secondaryController }, orderedState)) << error;
	EXPECT_EQ(ComputeReplayFixtureStateHash(reversedState), ComputeReplayFixtureStateHash(orderedState));

	ReplayFixtureExecutionState invalidOwnerState;
	const auto invalidOwner = makeController(0x80000012U, 99U, 17U);
	ASSERT_TRUE(execute(fixture, { invalidOwner }, invalidOwnerState)) << error;
	EXPECT_TRUE(invalidOwnerState.projectiles.empty());
	EXPECT_EQ(invalidOwnerState.randomState, static_cast<uint32_t>(fixture.rngSeed));
	for (const auto invalid : { std::pair { 8U, 1U }, std::pair { 8U, 7U } }) {
		ReplayFixtureProjectileState invalidController = makeController(0x80000012U, invalid.first, 17U);
		if (invalid.second == 1U)
			invalidController.spellId = 1U;
		else
			invalidController.levelId = 2U;
		ReplayFixtureExecutionState invalidState;
		ASSERT_TRUE(execute(fixture, { invalidController }, invalidState)) << error;
		EXPECT_TRUE(invalidState.projectiles.empty());
		EXPECT_EQ(invalidState.randomState, static_cast<uint32_t>(fixture.rngSeed));
	}

	ReplayFixture deadOwnerFixture = fixture;
	deadOwnerFixture.initialState.secondaryPlayer.life = 0;
	ReplayFixtureExecutionState deadOwnerState;
	ASSERT_TRUE(execute(deadOwnerFixture, { makeController(0x80000013U, 8U, 18U) }, deadOwnerState)) << error;
	const auto deadOwnerController = std::find_if(deadOwnerState.projectiles.begin(), deadOwnerState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 36;
	});
	ASSERT_NE(deadOwnerController, deadOwnerState.projectiles.end());
	EXPECT_EQ(deadOwnerController->remainingTicks, 17U);
	EXPECT_EQ(deadOwnerState.randomState, static_cast<uint32_t>(fixture.rngSeed));

	ReplayFixture blockedFixture = fixture;
	blockedFixture.initialState.missileBlockedCells = { 413 };
	ReplayFixtureExecutionState blockedState;
	ASSERT_TRUE(execute(blockedFixture, { makeController(0x80000014U, 8U, 17U) }, blockedState)) << error;
	EXPECT_EQ(std::count_if(blockedState.projectiles.begin(), blockedState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2;
	}),
	    0);
	EXPECT_EQ(blockedState.randomState, static_cast<uint32_t>(fixture.rngSeed));

	ReplayFixtureExecutionState minionState = makeState();
	minionState.combatTargetPlayerMinion = true;
	minionState.projectiles = { makeController(0x80000015U, 8U, 17U) };
	ReplayFixtureExecutionResult minionResult;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, minionState, minionResult, error)) << error;
	EXPECT_EQ(std::count_if(minionState.projectiles.begin(), minionState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 2;
	}),
	    0);
	EXPECT_EQ(minionState.randomState, static_cast<uint32_t>(fixture.rngSeed));
}

REPLAY_CHECK(ExecutesRageActiveCooldownAndExpiryDamage)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 34;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 495U);
	EXPECT_EQ(state.life, 6394);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_FALSE(ComputeReplayFixtureStateHash(state).empty());
}

REPLAY_CHECK(ExecutesInfernoControllerAndPersistentSegments)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 26;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 6U);
	ASSERT_EQ(state.projectiles.size(), 3U);
	EXPECT_TRUE(std::all_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 27;
	}));
	EXPECT_EQ(state.projectiles[0].remainingTicks, 15U);
	EXPECT_EQ(state.projectiles[1].remainingTicks, 18U);
	EXPECT_EQ(state.projectiles[2].remainingTicks, 20U);
	EXPECT_FALSE(ComputeReplayFixtureStateHash(state).empty());
}

REPLAY_CHECK(ExecutesApocalypseRowMajorScanAndBoomLifecycle)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 32;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetPetrified = fixture.initialState.combatTargetPetrified;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	const auto &boom = state.projectiles.front();
	EXPECT_EQ(boom.behavior, 33);
	EXPECT_EQ(boom.positionX, 4);
	EXPECT_EQ(boom.positionY, 2);
	EXPECT_EQ(boom.remainingTicks, 13U);
	EXPECT_TRUE(boom.apocalypseHit);
	EXPECT_EQ(boom.damage, 4);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 96 * 64);
	EXPECT_EQ(state.randomState, 1058065735U);
	EXPECT_FALSE(ComputeReplayFixtureStateHash(state).empty());
}

REPLAY_CHECK(ExecutesSecondaryApocalypseWithOwnerRngAndSameTickImpact)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.mana, fixture.initialState.mana);
	EXPECT_EQ(state.secondaryPlayerMana, 1168);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	ASSERT_EQ(state.projectiles.size(), 2U);
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 32;
	});
	const auto boom = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(controller, state.projectiles.end());
	ASSERT_NE(boom, state.projectiles.end());
	EXPECT_EQ(controller->sourceEntityId, 8U);
	EXPECT_EQ(controller->positionX, 10);
	EXPECT_EQ(controller->positionY, 10);
	EXPECT_EQ(controller->apocalypseScanX, 5);
	EXPECT_EQ(controller->apocalypseScanY, 2);
	EXPECT_EQ(boom->sourceEntityId, 8U);
	EXPECT_EQ(boom->positionX, 4);
	EXPECT_EQ(boom->positionY, 2);
	EXPECT_EQ(boom->remainingTicks, 14U);
	EXPECT_TRUE(boom->apocalypseHit);
	EXPECT_EQ(boom->damage, 49);
	EXPECT_EQ(state.combatTargetHitPointsQ6, (100 - boom->damage) * 64);
	EXPECT_EQ(state.randomState, 4107751618U);
}

REPLAY_CHECK(ApocalypseAdmissionAndMissRngMatchNativeBoundaries)
{
	const auto run = [](
	                     const ReplayFixture &candidate,
	                     bool seedVacatedTileBoom = false,
	                     int32_t seededBoomX = -1,
	                     int32_t seededBoomY = -1) {
		ReplayFixtureExecutionState state;
		state.entityId = 1;
		state.life = candidate.initialState.life;
		state.lifeMaximum = candidate.initialState.lifeMaximum;
		state.mana = candidate.initialState.mana;
		state.manaMaximum = candidate.initialState.manaMaximum;
		state.positionX = candidate.initialState.positionX;
		state.positionY = candidate.initialState.positionY;
		state.levelId = candidate.initialState.levelId;
		state.characterLevel = candidate.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(candidate.initialState.characterClass);
		state.attributes[3] = candidate.initialState.magic;
		if (seedVacatedTileBoom) {
			ReplayFixtureProjectileState boom;
			boom.entityId = 20;
			boom.sourceEntityId = candidate.initialState.secondaryPlayer.entityId;
			boom.targetEntityId = candidate.initialState.combatTargetEntityId;
			boom.spellId = 25;
			boom.levelId = candidate.initialState.levelId;
			boom.positionX = seededBoomX >= 0 ? seededBoomX : candidate.initialState.combatTargetPositionX;
			boom.positionY = seededBoomY >= 0 ? seededBoomY : candidate.initialState.combatTargetPositionY;
			boom.targetX = boom.positionX;
			boom.targetY = boom.positionY;
			boom.damage = 10;
			boom.damageType = 0;
			boom.remainingTicks = 15;
			boom.behavior = 33;
			state.projectiles.push_back(boom);
		}
		ReplayFixtureExecutionResult result;
		std::string runError;
		EXPECT_TRUE(ExecuteReplayFixture(candidate, state, result, runError)) << runError;
		if (!candidate.commands.empty()) {
			EXPECT_EQ(result.transitions.size(), 1U);
			EXPECT_TRUE(result.transitions[0].accepted);
		}
		return state;
	};
	const auto hasBoom = [](const ReplayFixtureExecutionState &state) {
		return std::any_of(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
			return projectile.behavior == 33;
		});
	};

	ReplayFixture missileOnlyTarget = fixture;
	missileOnlyTarget.initialState.missileBlockedCells = { 84 };
	missileOnlyTarget.checkpoints = {
		{ 1, "timeline-apocalypse-repeat-impact-cast" },
		{ 2, "timeline-apocalypse-repeat-impact-first" },
		{ 3, "timeline-apocalypse-repeat-impact-second" },
	};
	const auto missileOnlyState = run(missileOnlyTarget);
	const auto repeatedBoom = std::find_if(missileOnlyState.projectiles.begin(), missileOnlyState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(repeatedBoom, missileOnlyState.projectiles.end());
	EXPECT_FALSE(repeatedBoom->apocalypseHit);
	EXPECT_EQ(repeatedBoom->remainingTicks, 13U);
	EXPECT_EQ(repeatedBoom->damage, 49);
	EXPECT_EQ(missileOnlyState.combatTargetHitPointsQ6, 2 * 64 + 1);
	constexpr uint32_t expectedRepeatedHitRandomState = 1480132328U;
	EXPECT_EQ(missileOnlyState.randomState, expectedRepeatedHitRandomState);

	ReplayFixture breakableObject = fixture;
	breakableObject.commands.clear();
	breakableObject.checkpoints = {
		{ 1, "timeline-apocalypse-breakable-object-hit" },
		{ 2, "timeline-apocalypse-breakable-object-cleared" },
	};
	breakableObject.initialState.combatTargetPositionX = 5;
	breakableObject.initialState.combatTargetFuturePositionX = 5;
	breakableObject.initialState.objectEntityId = 500;
	breakableObject.initialState.objectId = 1;
	breakableObject.initialState.objectPositionX = 4;
	breakableObject.initialState.objectPositionY = 2;
	breakableObject.initialState.objectBreakable = true;
	const auto breakableObjectState = run(breakableObject, true, 4, 2);
	const auto breakableBoom = std::find_if(breakableObjectState.projectiles.begin(), breakableObjectState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(breakableBoom, breakableObjectState.projectiles.end());
	EXPECT_TRUE(breakableObjectState.objectDestroyed);
	EXPECT_FALSE(breakableBoom->apocalypseHit);
	EXPECT_EQ(breakableBoom->remainingTicks, 13U);
	EXPECT_EQ(breakableObjectState.combatTargetHitPointsQ6, 100 * 64);
	EXPECT_EQ(breakableObjectState.randomState, static_cast<uint32_t>(fixture.rngSeed));

	ReplayFixture solidTarget = fixture;
	solidTarget.initialState.blockedCells = { 84 };
	const auto solidState = run(solidTarget);
	EXPECT_FALSE(hasBoom(solidState));
	EXPECT_EQ(solidState.combatTargetHitPointsQ6, 100 * 64);

	ReplayFixture minion = fixture;
	minion.initialState.combatTargetPlayerMinion = true;
	const auto minionState = run(minion);
	EXPECT_FALSE(hasBoom(minionState));
	EXPECT_EQ(minionState.combatTargetHitPointsQ6, 100 * 64);

	ReplayFixture hellfireWall = fixture;
	hellfireWall.gameVariant = "Hellfire";
	hellfireWall.initialState.missileBlockedCells = { 328 };
	const auto hellfireState = run(hellfireWall);
	EXPECT_FALSE(hasBoom(hellfireState));
	EXPECT_EQ(hellfireState.combatTargetHitPointsQ6, 100 * 64);

	ReplayFixture missed = fixture;
	missed.initialState.secondaryPlayer.characterClass = 0;
	missed.initialState.secondaryPlayer.magic = 0;
	missed.initialState.combatTargetMonsterLevel = 50;
	missed.initialState.combatTargetPetrified = false;
	const auto missedState = run(missed);
	const auto missedBoom = std::find_if(missedState.projectiles.begin(), missedState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(missedBoom, missedState.projectiles.end());
	EXPECT_FALSE(missedBoom->apocalypseHit);
	EXPECT_EQ(missedState.combatTargetHitPointsQ6, 100 * 64);
	EXPECT_EQ(missedState.randomState, 597178845U);

	ReplayFixture counselorRetreat = fixture;
	counselorRetreat.initialState.combatTargetNativeAi = "Counselor";
	counselorRetreat.initialState.combatTargetCounselorRetreatTicks = 64;
	counselorRetreat.initialState.combatTargetCounselorDelayTicks = 100;
	const auto counselorRetreatState = run(counselorRetreat);
	const auto counselorRetreatBoom = std::find_if(counselorRetreatState.projectiles.begin(), counselorRetreatState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(counselorRetreatBoom, counselorRetreatState.projectiles.end());
	EXPECT_FALSE(counselorRetreatBoom->apocalypseHit);
	EXPECT_EQ(counselorRetreatState.combatTargetHitPointsQ6, 100 * 64);
	EXPECT_EQ(counselorRetreatState.randomState, 2240789996U);

	ReplayFixture gargoyle = fixture;
	gargoyle.initialState.combatTargetNativeAi = "Gargoyle";
	gargoyle.initialState.combatTargetMaxHitPoints = 100;
	gargoyle.initialState.combatTargetGargoyleSpecialActive = true;
	gargoyle.initialState.combatTargetMonsterLevel = 50;
	gargoyle.initialState.secondaryPlayer.characterClass = 0;
	gargoyle.initialState.secondaryPlayer.magic = 0;
	gargoyle.initialState.combatTargetPetrified = false;
	const auto gargoyleState = run(gargoyle);
	const auto gargoyleBoom = std::find_if(gargoyleState.projectiles.begin(), gargoyleState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(gargoyleBoom, gargoyleState.projectiles.end());
	EXPECT_TRUE(gargoyleBoom->apocalypseHit);
	EXPECT_EQ(gargoyleBoom->remainingTicks, 14U);
	EXPECT_EQ(gargoyleState.combatTargetHitPointsQ6, 100 * 64);
	EXPECT_FALSE(gargoyleState.combatTargetGargoyleSpecialActive);
	EXPECT_EQ(gargoyleState.randomState, 597178845U);

	ReplayFixture petrified = fixture;
	petrified.initialState.secondaryPlayer.characterClass = 0;
	petrified.initialState.secondaryPlayer.magic = 0;
	petrified.initialState.combatTargetMonsterLevel = 50;
	petrified.initialState.combatTargetPetrified = true;
	const auto petrifiedState = run(petrified);
	const auto petrifiedBoom = std::find_if(petrifiedState.projectiles.begin(), petrifiedState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(petrifiedBoom, petrifiedState.projectiles.end());
	EXPECT_TRUE(petrifiedBoom->apocalypseHit);
	EXPECT_EQ(petrifiedState.combatTargetHitPoints, 100 - petrifiedBoom->damage);
	EXPECT_EQ(petrifiedState.randomState, 4107751618U);

	ReplayFixture moving = fixture;
	moving.commands.clear();
	moving.checkpoints = { { 1, "timeline-apocalypse-moving-target" } };
	moving.initialState.combatTargetMoving = true;
	moving.initialState.combatTargetFuturePositionX = 5;
	moving.initialState.combatTargetFuturePositionY = 2;
	moving.initialState.combatTargetPetrified = false;
	const auto movingState = run(moving, true);
	const auto movingBoom = std::find_if(movingState.projectiles.begin(), movingState.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 33;
	});
	ASSERT_NE(movingBoom, movingState.projectiles.end());
	EXPECT_FALSE(movingBoom->apocalypseHit);
	EXPECT_EQ(movingState.combatTargetHitPointsQ6, 100 * 64);
	EXPECT_EQ(movingState.randomState, static_cast<uint32_t>(fixture.rngSeed));
}

REPLAY_INPUT_CHECK(ApocalypseControllersAndNewBoomsAdvanceInEntityIdOrder)
{
	ReplayFixture fixture = input.fixture;
	fixture.commands.clear();
	fixture.checkpoints = { { 1, "timeline-apocalypse-controller-order-hit" } };

	const auto run = [&](bool reverseStorageOrder) {
		ReplayFixtureExecutionState state;
		state.entityId = 1;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.lifeMaximum;
		state.mana = fixture.initialState.mana;
		state.manaMaximum = fixture.initialState.manaMaximum;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.levelId = fixture.initialState.levelId;
		state.characterLevel = fixture.initialState.characterLevel;
		state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
		state.attributes[3] = fixture.initialState.magic;
		const auto addController = [&](uint32_t entityId, uint32_t sourceEntityId, int32_t damage) {
			ReplayFixtureProjectileState controller;
			controller.entityId = entityId;
			controller.sourceEntityId = sourceEntityId;
			controller.spellId = 25;
			controller.levelId = 1;
			controller.positionX = 10;
			controller.positionY = 10;
			controller.startX = 10;
			controller.startY = 10;
			controller.damage = damage;
			controller.damageType = 0;
			controller.remainingTicks = 255;
			controller.behavior = 32;
			controller.apocalypseScanX = 2;
			controller.apocalypseScanY = 2;
			state.projectiles.push_back(controller);
		};
		if (reverseStorageOrder) {
			addController(20, 8, 20);
			addController(30, 1, 10);
		} else {
			addController(30, 1, 10);
			addController(20, 8, 20);
		}
		ReplayFixtureExecutionResult result;
		std::string runError;
		EXPECT_TRUE(ExecuteReplayFixture(fixture, state, result, runError)) << runError;
		return state;
	};

	const auto forward = run(false);
	const auto reverse = run(true);
	EXPECT_EQ(forward.randomState, reverse.randomState);
	EXPECT_EQ(forward.randomState, 2667323828U);
	EXPECT_EQ(forward.combatTargetHitPointsQ6, 70 * 64);
	EXPECT_EQ(forward.combatTargetHitPointsQ6, reverse.combatTargetHitPointsQ6);
	const auto boomSources = [](const ReplayFixtureExecutionState &state) {
		std::vector<uint32_t> result;
		for (const auto &projectile : state.projectiles) {
			if (projectile.behavior == 33) {
				EXPECT_TRUE(projectile.apocalypseHit);
				result.push_back(projectile.sourceEntityId);
			}
		}
		return result;
	};
	EXPECT_EQ(boomSources(forward), boomSources(reverse));
	EXPECT_EQ(boomSources(forward), (std::vector<uint32_t> { 8, 1 }));
}

REPLAY_CHECK(ExecutesMagiFullManaRestorationAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 38;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.mana, state.manaMaximum);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesManaSeededClassScaledRestorationAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 37;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.mana, 3208);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesReflectChargeCreationAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.characterLevel = fixture.initialState.characterLevel;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 39;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.reflectCharges, 6U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesReflectRetaliationAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.reflectCharges, 0U);
	EXPECT_EQ(state.life, 12);
	EXPECT_EQ(state.combatTargetHitPoints, 18);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBlockedMonsterMeleeReflectAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.reflectCharges = fixture.initialState.reflectCharges;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.reflectCharges, 0U);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetHitPoints, 18);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSinglePlayerZeroSeedBlockedMonsterMeleeReflectAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.reflectCharges = fixture.initialState.reflectCharges;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.reflectCharges, 0U);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetHitPoints, 18);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSinglePlayerWarriorBlockChanceAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.reflectCharges = fixture.initialState.reflectCharges;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.reflectCharges, 0U);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetHitPoints, 18);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSinglePlayerMonsterMeleeQ6RangeAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 94);
	EXPECT_EQ(state.combatTargetHitPoints, 20);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesEtherealizeStatusAndDamageImmunityAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 49;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	ASSERT_EQ(state.statusEffects.size(), 1U);
	EXPECT_EQ(state.statusEffects.front().effectId, 53U);
	EXPECT_EQ(state.statusEffects.front().remainingTicks, std::numeric_limits<uint32_t>::max());
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.combatTargetHitPoints, fixture.initialState.combatTargetHitPoints);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBerserkMutationAndRecastRejectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 44;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMinDamageSpecial = fixture.initialState.combatTargetMinDamageSpecial;
	state.combatTargetMaxDamageSpecial = fixture.initialState.combatTargetMaxDamageSpecial;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_TRUE(state.combatTargetBerserked);
	EXPECT_EQ(state.combatTargetMinDamage, 14);
	EXPECT_EQ(state.combatTargetMaxDamage, 26);
	EXPECT_EQ(state.combatTargetMinDamageSpecial, 39);
	EXPECT_EQ(state.combatTargetMaxDamageSpecial, 52);
	EXPECT_EQ(state.combatTargetAttackDamage, 26);
	EXPECT_EQ(state.mana, 2440);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBoneSpiritPvpAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 896);
	EXPECT_EQ(state.mana, 528);
	EXPECT_EQ(state.secondaryPlayerLife, 1667);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireBoneSpiritMonkBlockAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 896);
	EXPECT_EQ(state.mana, 528);
	EXPECT_EQ(state.secondaryPlayerLife, 2000);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 3U);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireBoneSpiritSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 896);
	EXPECT_EQ(state.mana, 528);
	EXPECT_EQ(state.secondaryPlayerLife, 2000);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireBoneSpiritPrimaryWarriorBlockChanceFromSecondaryCast)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_EQ(state.combatModeEndTick, 0U);
	EXPECT_EQ(state.secondaryPlayerLife, 896);
	EXPECT_EQ(state.secondaryPlayerMana, 528);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesWarpLevelTransitionAgainstCSharpCheckpoint)
{
	std::string error;
	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.visitedLevelIds.push_back(fixture.initialState.levelId);
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 42;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.levelId, 2U);
	EXPECT_EQ(state.positionX, 2);
	EXPECT_EQ(state.positionY, 2);
	EXPECT_EQ(state.mana, 2760);
	ASSERT_EQ(state.visitedLevelIds.size(), 2U);
	EXPECT_EQ(state.visitedLevelIds[0], 1U);
	EXPECT_EQ(state.visitedLevelIds[1], 2U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGolemSummonAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 0U);
	EXPECT_EQ(state.mana, 13984);
	EXPECT_EQ(state.combatTargetEntityId, 0x80000000U);
	EXPECT_EQ(state.combatTargetPositionX, 12);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_EQ(state.combatTargetHitPoints, 13354);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 854612);
	EXPECT_EQ(state.combatTargetMaxHitPointsQ6, 854612);
	EXPECT_EQ(state.combatTargetArmorClass, 25);
	EXPECT_EQ(state.combatTargetMonsterLevel, 4);
	EXPECT_EQ(state.combatTargetAttackDamage, 20);
	EXPECT_EQ(state.combatTargetMinDamage, 12);
	EXPECT_EQ(state.combatTargetMaxDamage, 20);
	EXPECT_EQ(state.combatTargetMinDamageSpecial, 12);
	EXPECT_EQ(state.combatTargetMaxDamageSpecial, 20);
	EXPECT_EQ(state.combatTargetMonsterItemSeed, 1443805422U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1058065735U);
	EXPECT_EQ(state.combatTargetPlayerMinion, true);
	EXPECT_EQ(state.combatTargetOwnerPlayerId, 1U);
	EXPECT_EQ(state.combatTargetDeathAnimationTicks, 12);
	EXPECT_EQ(state.combatTargetDeathTicksRemaining, 0);
	EXPECT_EQ(state.combatTargetNativeAi, "Golem");
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSecondaryGolemSummonFromActualCasterState)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 0U);
	EXPECT_EQ(state.mana, fixture.initialState.mana);
	EXPECT_EQ(state.secondaryPlayerMana, 6752);
	EXPECT_EQ(state.secondaryPlayerManaMaximum, 16000);
	EXPECT_EQ(state.secondaryPlayerFacingDirection, 7U);
	EXPECT_EQ(state.combatTargetEntityId, 0x80000000U);
	EXPECT_EQ(state.combatTargetLevelId, 1U);
	EXPECT_EQ(state.combatTargetPositionX, 13);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_EQ(state.combatTargetHitPoints, 10707);
	EXPECT_EQ(state.combatTargetMaxHitPoints, 10707);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 685226);
	EXPECT_EQ(state.combatTargetMaxHitPointsQ6, 685226);
	EXPECT_EQ(state.combatTargetArmorClass, 25);
	EXPECT_EQ(state.combatTargetMonsterLevel, 12);
	EXPECT_EQ(state.combatTargetAttackDamage, 24);
	EXPECT_EQ(state.combatTargetMinDamage, 16);
	EXPECT_EQ(state.combatTargetMaxDamage, 24);
	EXPECT_EQ(state.combatTargetMinDamageSpecial, 16);
	EXPECT_EQ(state.combatTargetMaxDamageSpecial, 24);
	EXPECT_EQ(state.combatTargetMonsterItemSeed, 1443805422U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1058065735U);
	EXPECT_TRUE(state.combatTargetPlayerMinion);
	EXPECT_EQ(state.combatTargetOwnerPlayerId, 8U);
	EXPECT_EQ(state.combatTargetDeathAnimationTicks, 12);
	EXPECT_EQ(state.combatTargetNativeAi, "Golem");
	EXPECT_EQ(state.randomState, 1058065735U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesJesterFireboltDispatchAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 39;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 0U);
	EXPECT_EQ(state.mana, 912);
	ASSERT_EQ(state.projectiles.size(), 1U);
	const auto &projectile = state.projectiles[0];
	EXPECT_EQ(projectile.spellId, 1U);
	EXPECT_EQ(projectile.behavior, 2);
	EXPECT_EQ(projectile.positionX, 0);
	EXPECT_EQ(projectile.positionY, 0);
	EXPECT_EQ(projectile.targetX, 4);
	EXPECT_EQ(projectile.targetY, 0);
	EXPECT_EQ(projectile.damage, 13);
	EXPECT_EQ(projectile.remainingTicks, 256U);
	EXPECT_EQ(state.randomState, 22695478U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTownPortalCastAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 7;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 0U);
	EXPECT_EQ(state.mana, 1952);
	EXPECT_EQ(state.portalId, 0x20000000U);
	EXPECT_EQ(state.portalSourceLevelId, 1U);
	EXPECT_EQ(state.portalSourceX, 4);
	EXPECT_EQ(state.portalSourceY, 2);
	EXPECT_EQ(state.portalDestinationLevelId, 0U);
	EXPECT_EQ(state.portalDestinationX, 57);
	EXPECT_EQ(state.portalDestinationY, 40);
	EXPECT_EQ(state.portalRemainingTicks, 100U);
	EXPECT_EQ(state.portalOwnerEntityId, 1U);
	EXPECT_TRUE(state.portalBidirectional);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesCounselorDelayAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetCounselorDelayTicks, 8);
	EXPECT_EQ(state.combatTargetCounselorRetreatTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTelekinesisWorldItemAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 44;
	state.inventoryGrid.assign(40, -1);
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX + 1;
	state.worldItemPositionY = fixture.initialState.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9916;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.mana, 1168);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	ASSERT_EQ(state.inventory.size(), 1U);
	EXPECT_EQ(state.inventory[0].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(state.inventory[0].purchasedAtTick, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTelekinesisObjectAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 44;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectEffectKind = fixture.initialState.objectEffectKind;
	state.objectEffectAmount = fixture.initialState.objectEffectAmount;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.mana, 1168);
	EXPECT_TRUE(state.objectActivated);
	EXPECT_EQ(state.experience, 25U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTelekinesisMonsterKnockbackAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellProjectileBehavior = 44;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.mana, 1168);
	EXPECT_EQ(std::pair(state.combatTargetPositionX, state.combatTargetPositionY), std::pair(2, 0));
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(std::pair(state.combatTargetFuturePositionX, state.combatTargetFuturePositionY), std::pair(2, 0));
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RejectsTelekinesisInvalidTargetAgainstCSharpCheckpoint)
{
	std::string error;

	auto state = CreateTelekinesisWorldItemState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.mana, fixture.initialState.mana);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RejectsTelekinesisInsufficientManaAgainstCSharpCheckpoint)
{
	std::string error;

	auto state = CreateTelekinesisWorldItemState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.mana, fixture.initialState.mana);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RejectsTelekinesisUnmemorizedSpellAgainstCSharpCheckpoint)
{
	std::string error;

	auto state = CreateTelekinesisWorldItemState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.mana, fixture.initialState.mana);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesCounselorRetreatAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetCounselorRetreatTicks = fixture.initialState.combatTargetCounselorRetreatTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.combatTargetPositionX, 3);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 4);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_EQ(state.combatTargetCounselorRetreatTicks, 1);
	EXPECT_EQ(state.combatTargetCounselorDelayTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesCounselorMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerPositionX, 1);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetCounselorDelayTicks, 8);
	EXPECT_EQ(state.combatTargetCounselorRetreatTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesCounselorAutonomousMultiplayerSeededDelayAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = false;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = 0;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.combatTargetCounselorDelayTicks, 10);
	EXPECT_EQ(state.combatTargetCounselorRetreatTicks, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 22695478U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteCounselorAliasMultiplayerTargetFixture)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerPositionX, 1);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetCounselorDelayTicks, 8);
	EXPECT_EQ(state.combatTargetCounselorRetreatTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteNonCombatNativeAiFixture)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetHitPoints, 20);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBoneSpiritHomingAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMagicResistance = fixture.initialState.combatTargetMagicResistance;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetPetrified = fixture.initialState.combatTargetPetrified;
	state.spellProjectileBehavior = 21;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 896);
	EXPECT_EQ(state.mana, 464);
	EXPECT_EQ(state.combatTargetHitPoints, 37);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 2353);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 9U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(state.projectiles[0].behavior, 21);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].resistantDamageDivisor, 4);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireballBlockAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 16;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.secondaryPlayerLife, 1987);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireballSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 16;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.secondaryPlayerLife, 1984);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireboltBlockAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireboltSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.secondaryPlayerLife, 640);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireballPrimaryWarriorBlockChanceFromSecondaryCast)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.spellProjectileBehavior = 16;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 1984);
	EXPECT_EQ(state.combatMode, 0U);
	EXPECT_EQ(state.combatModeEndTick, 0U);
	EXPECT_EQ(state.secondaryPlayerMana, 1104);
	EXPECT_EQ(state.lastAppliedTick, 17U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireFireboltPrimaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.spellProjectileBehavior = 2;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 640);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 6U);
	EXPECT_EQ(state.secondaryPlayerMana, 320);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(CreatesPvpEarAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = fixture.initialState.characterClass;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.spellProjectileBehavior = 1;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.characterName, "Caster");
	EXPECT_EQ(state.secondaryPlayerCharacterName, "Dead-RogueDM");
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 8U);
	ASSERT_EQ(state.worldItems.size(), 1U);
	const ReplayFixtureWorldItemState &ear = state.worldItems.front();
	EXPECT_EQ(ear.itemSeed, 1633955154U);
	EXPECT_EQ(ear.price, 0U);
	EXPECT_EQ(ear.state.createInfo, 17509U);
	EXPECT_EQ(ear.state.itemType, 0);
	EXPECT_EQ(ear.state.equipLocation, 7);
	EXPECT_EQ(ear.state.itemClass, 3);
	EXPECT_EQ(ear.state.value, 3);
	EXPECT_EQ(ear.state.miscId, 44);
	EXPECT_EQ(ear.state.itemIndex, 23);
	EXPECT_EQ(ear.state.baseName, "Ear of Dead-RogueDM");
	EXPECT_EQ(ear.state.identifiedName, "Dead-RogueDM");
	EXPECT_TRUE(ear.state.hasNativeCursorGraphic);
	EXPECT_EQ(ear.state.nativeCursorGraphic, 21);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireChargedBoltBlockAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_LT(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 7U);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireChargedBoltSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_LT(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHellfireChargedBoltPrimaryWarriorBlockChanceFromSecondaryCast)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.life, 608);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 9U);
	EXPECT_EQ(state.secondaryPlayerMana, 634);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_TRUE(state.hellfire);
	EXPECT_EQ(state.projectiles.size(), 3U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesChargedBoltObjectCollisionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.objectDestroyed);
	EXPECT_EQ(state.projectiles.size(), 3U);
	EXPECT_EQ(state.randomState, 0x7162D42BU);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesChargedBoltPetrifiedMovingOccupancyAgainstCSharpCheckpoints)
{
	std::string error;
	EXPECT_TRUE(fixture.initialState.combatTargetMoving);
	EXPECT_TRUE(fixture.initialState.combatTargetPetrified);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.characterLevel = fixture.initialState.characterLevel;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_TRUE(state.combatTargetPetrified);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 1);
	EXPECT_LT(state.combatTargetHitPoints, fixture.initialState.combatTargetHitPoints);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsChargedBoltNonAdjacentMovingOccupancy)
{
	auto json = input.json;
	const std::string validFuturePosition = R"("combat_target_future_position_x": 1)";
	const size_t position = json.find(validFuturePosition);
	ASSERT_NE(position, std::string::npos);
	json.replace(position, validFuturePosition.size(), R"("combat_target_future_position_x": 4)");

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_CHECK(ExecutesPortalLevelTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.portalId = 5;
	state.portalDestinationLevelId = 2;
	state.portalDestinationX = 3;
	state.portalDestinationY = 4;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.levelId, 2U);
	EXPECT_EQ(state.positionX, 3);
	EXPECT_EQ(state.positionY, 4);
}

REPLAY_CHECK(RetainsEntitiesOnTheirOriginalLevelAcrossPortalTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = 2;
	state.worldItemPositionY = 0;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.portalId = 5;
	state.portalDestinationLevelId = 2;
	state.portalDestinationX = 3;
	state.portalDestinationY = 4;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.levelId, 2U);
	EXPECT_EQ(state.worldItemEntityId, 20U);
	EXPECT_EQ(state.worldItemLevelId, 1U);
	EXPECT_EQ(state.objectEntityId, 30U);
	EXPECT_EQ(state.objectLevelId, 1U);
}

REPLAY_CHECK(ExecutesWorldItemPickupTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.inventoryGrid.assign(40, -1);
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX + 1;
	state.worldItemPositionY = fixture.initialState.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.worldItemEntityId == 0);
	ASSERT_EQ(state.inventory.size(), 1U);
	EXPECT_EQ(state.inventory[0].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
}

REPLAY_CHECK(ExecutesStableInventoryItemDropTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.gold = fixture.initialState.gold;
	state.inventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.inventory.empty());
	EXPECT_FALSE(state.heldItemDefined);
	EXPECT_EQ(state.worldItemEntityId, 0x40000000U);
	EXPECT_EQ(state.worldItemSeed, fixture.initialState.goldStackSeed);
	EXPECT_EQ(state.worldItemState.stableItemId, fixture.initialState.goldStackStableItemId);
	EXPECT_EQ(state.worldItemPositionX, 1);
	EXPECT_EQ(state.worldItemPositionY, 0);
}

REPLAY_CHECK(RejectsStaleStableInventoryItemDropTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.gold = fixture.initialState.gold;
	state.inventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_TRUE(state.inventory.empty());
	EXPECT_EQ(state.worldItemSeed, fixture.initialState.goldStackSeed);
	EXPECT_EQ(state.worldItemState.stableItemId, fixture.initialState.goldStackStableItemId);
}

REPLAY_CHECK(ExecutesStableBeltItemDropTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.belt.empty());
	EXPECT_EQ(state.worldItemSeed, 321U);
	EXPECT_EQ(state.worldItemState.stableItemId, 7002U);
}

REPLAY_CHECK(RejectsStableBeltItemDropAtNonAdjacentDestination)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_TRUE(state.worldItemEntityId == 0);
	ASSERT_EQ(state.belt.size(), 1U);
	EXPECT_EQ(state.belt[0].state.stableItemId, 7005U);
}

REPLAY_CHECK(ExecutesStableEquipmentItemDropTransition)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.equipment.empty());
	EXPECT_EQ(state.worldItemSeed, 654U);
	EXPECT_EQ(state.worldItemState.stableItemId, 7003U);
}

REPLAY_CHECK(ExecutesGoldPickupOverflowAndHeldItemDrop)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.gold = fixture.initialState.gold;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX + 1;
	state.worldItemPositionY = fixture.initialState.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 11;
	state.worldItemState.itemIndex = 0;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(state.gold, 5000U);
	ASSERT_EQ(state.inventory.size(), 40U);
	EXPECT_EQ(state.inventory[0].price, 5000U);
	EXPECT_FALSE(state.heldItemDefined);
	EXPECT_EQ(state.worldItemEntityId, 0x40000000U);
	EXPECT_EQ(state.worldItemSeed, 42U);
	EXPECT_EQ(state.worldItemPrice, 65U);
	EXPECT_EQ(state.randomState, 0U);
}

REPLAY_INPUT_CHECK(GoldPickupCreditsBalanceAndRejectsMalformedStacks)
{
	ReplayFixture fixture = input.fixture;
	std::string error;
	fixture.contentManifest = {};

	auto CreateState = [&fixture]() {
		ReplayFixtureExecutionState state;
		state.life = fixture.initialState.life;
		state.lifeMaximum = fixture.initialState.life;
		state.levelId = fixture.initialState.levelId;
		state.positionX = fixture.initialState.positionX;
		state.positionY = fixture.initialState.positionY;
		state.gold = 100;
		state.worldItemEntityId = fixture.initialState.worldItemEntityId;
		state.worldItemLevelId = fixture.initialState.levelId;
		state.worldItemPositionX = fixture.initialState.positionX + 1;
		state.worldItemPositionY = fixture.initialState.positionY;
		state.worldItemSeed = fixture.initialState.worldItemSeed;
		state.worldItemPrice = fixture.initialState.worldItemPrice;
		state.worldItemState.itemType = 11;
		state.worldItemState.itemIndex = 0;
		state.worldItemState.value = 75;
		state.worldItemState.identifiedValue = 75;
		state.worldItemState.statFlag = true;
		return state;
	};

	auto state = CreateState();
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.gold, 175U);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	EXPECT_TRUE(state.inventory.empty());

	auto malformed = CreateState();
	malformed.worldItemState.identifiedValue = 74;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, malformed, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(malformed.gold, 100U);
	EXPECT_EQ(malformed.worldItemEntityId, fixture.initialState.worldItemEntityId);
}

REPLAY_CHECK(RejectsPrimaryHeldItemPickupOnOccupiedTile)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX;
	state.worldItemPositionY = fixture.initialState.positionY + 1;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9920;
	state.worldItemState.statFlag = true;
	state.heldItemDefined = true;
	state.heldItem.itemSeed = 9010;
	state.heldItem.price = 25;
	state.heldItem.state.itemType = 1;
	state.heldItem.state.itemIndex = 1;
	state.heldItem.state.stableItemId = 9921;
	state.heldItem.state.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_TRUE(state.heldItemDefined);
	EXPECT_EQ(state.heldItem.itemSeed, 9010U);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
}

REPLAY_CHECK(ExecutesPrimaryHeldItemPickupReplacement)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.inventoryGrid.assign(40, -1);
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.positionX;
	state.worldItemPositionY = fixture.initialState.positionY + 1;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9920;
	state.worldItemState.statFlag = true;
	state.heldItemDefined = true;
	state.heldItem.itemSeed = 9010;
	state.heldItem.price = 25;
	state.heldItem.state.itemType = 1;
	state.heldItem.state.itemIndex = 1;
	state.heldItem.state.stableItemId = 9921;
	state.heldItem.state.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_FALSE(state.heldItemDefined);
	EXPECT_TRUE(state.inventory.size() == 1U);
	EXPECT_EQ(state.inventory[0].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(state.inventory[0].state.stableItemId, 9920U);
	ASSERT_EQ(state.worldItems.size(), 1U);
	EXPECT_EQ(state.worldItems[0].entityId, 0x40000000U);
	EXPECT_EQ(state.worldItems[0].itemSeed, 9010U);
	EXPECT_EQ(state.worldItems[0].state.stableItemId, 9921U);
	EXPECT_EQ(state.worldItems[0].positionX, fixture.initialState.positionX);
	EXPECT_EQ(state.worldItems[0].positionY, fixture.initialState.positionY);
}

REPLAY_CHECK(ExecutesObjectQuestTransitions)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.levelId = fixture.initialState.levelId;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectQuestId = fixture.initialState.objectQuestId;
	state.objectIsShrine = fixture.initialState.objectIsShrine;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.questId = fixture.initialState.questId;
	state.questLevelId = fixture.initialState.levelId;
	state.questRequiredProgress = fixture.initialState.questRequiredProgress;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_TRUE(state.objectActivated);
	EXPECT_TRUE(state.objectIsShrine);
	EXPECT_EQ(state.questProgress, 1U);
	EXPECT_TRUE(state.questCompleted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
}

REPLAY_CHECK(ExecutesQuestPoolSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.questSelection.defined);
	ASSERT_EQ(fixture.questSelection.pools.size(), 2U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.levelId = fixture.initialState.levelId;
	state.questId = fixture.initialState.questId;
	state.questLevelId = fixture.initialState.levelId;
	state.questRequiredProgress = fixture.initialState.questRequiredProgress;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_TRUE(state.questUnavailable);
	EXPECT_EQ(state.questProgress, 0U);
	EXPECT_FALSE(state.questCompleted);
	EXPECT_EQ(state.randomState, 1U);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
}

REPLAY_CHECK(ExecutesAutonomousRegenerationSoakAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1000U);
	EXPECT_EQ(state.combatTargetHitPoints, 20);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 1280);
	EXPECT_EQ(state.randomState, static_cast<uint32_t>(fixture.rngSeed));
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenStandAnimationAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetFallenStandAnimationFrame = fixture.initialState.combatTargetFallenStandAnimationFrame;
	state.combatTargetFallenStandAnimationTick = fixture.initialState.combatTargetFallenStandAnimationTick;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetFallenStandAnimationFrame, 0);
	EXPECT_EQ(state.combatTargetFallenStandAnimationTick, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenRallyAdmissionAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetFallenStandAnimationFrame = fixture.initialState.combatTargetFallenStandAnimationFrame;
	state.combatTargetFallenStandAnimationTick = fixture.initialState.combatTargetFallenStandAnimationTick;
	state.combatTargetFallenRallyTicks = fixture.initialState.combatTargetFallenRallyTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetHitPoints, 22);
	EXPECT_EQ(state.combatTargetFallenRallyTicks, 105);
	EXPECT_EQ(state.combatTargetFallenStandAnimationFrame, 0);
	EXPECT_EQ(state.combatTargetFallenStandAnimationTick, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenFearRandomWalkAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetFallenFearTicks = fixture.initialState.combatTargetFallenFearTicks;
	state.combatTargetFallenFearDirection = fixture.initialState.combatTargetFallenFearDirection;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetFallenFearTicks, 0);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 5);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenFearMultiplayerStreamAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetFallenFearTicks = fixture.initialState.combatTargetFallenFearTicks;
	state.combatTargetFallenFearDirection = fixture.initialState.combatTargetFallenFearDirection;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 158868340U);
	EXPECT_EQ(state.combatTargetFallenFearTicks, 0);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 5);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 2);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsInvalidFallenFearState)
{
	const auto &source = input.json;
	const std::vector<std::tuple<std::string, std::string>> mutations {
		{ "\"combat_target_fallen_fear_ticks\": 1", "\"combat_target_fallen_fear_ticks\": 1025" },
		{ "\"combat_target_fallen_fear_direction\": 7", "\"combat_target_fallen_fear_direction\": 8" },
	};

	for (const auto &[valid, invalid] : mutations) {
		SCOPED_TRACE(valid);
		std::string json = source;
		const size_t position = json.find(valid);
		ASSERT_NE(position, std::string::npos);
		json.replace(position, valid.size(), invalid);

		ReplayFixture fixture;
		std::string error;
		EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
		EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
	}
}

REPLAY_CHECK(ExecutesFallenRallyPursuitAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetFallenRallyTicks = fixture.initialState.combatTargetFallenRallyTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetFallenStandAnimationTick, 1);
	EXPECT_EQ(state.combatTargetFallenRallyTicks, 1);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenRallyMultiplayerTargetSelectionAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetFallenRallyTicks = fixture.initialState.combatTargetFallenRallyTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.positionX, 5);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 2);
	EXPECT_EQ(state.combatTargetFallenRallyTicks, 1);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFallenRallyPropagationAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetHitPointsQ6 = state.combatTargetHitPoints * 64;
	state.combatTargetMaxHitPointsQ6 = state.combatTargetMaxHitPoints * 64;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetFallenStandAnimationFrame = fixture.initialState.combatTargetFallenStandAnimationFrame;
	state.combatTargetFallenStandAnimationTick = fixture.initialState.combatTargetFallenStandAnimationTick;
	state.combatTargetFallenRallyTicks = fixture.initialState.combatTargetFallenRallyTicks;
	state.combatTargetCompanionEntityId = fixture.initialState.combatTargetCompanion.entityId;
	state.combatTargetCompanionLevelId = fixture.initialState.combatTargetCompanion.levelId;
	state.combatTargetCompanionPositionX = fixture.initialState.combatTargetCompanion.positionX;
	state.combatTargetCompanionPositionY = fixture.initialState.combatTargetCompanion.positionY;
	state.combatTargetCompanionHitPoints = fixture.initialState.combatTargetCompanion.hitPoints;
	state.combatTargetCompanionMaxHitPoints = fixture.initialState.combatTargetCompanion.maxHitPoints;
	state.combatTargetCompanionHitPointsQ6 = state.combatTargetCompanionHitPoints * 64;
	state.combatTargetCompanionMaxHitPointsQ6 = state.combatTargetCompanionMaxHitPoints * 64;
	state.combatTargetCompanionMonsterId = fixture.initialState.combatTargetCompanion.monsterId;
	state.combatTargetCompanionNativeAi = fixture.initialState.combatTargetCompanion.nativeAi;
	state.combatTargetCompanionIntelligence = fixture.initialState.combatTargetCompanion.intelligence;
	state.combatTargetCompanionFallenStandAnimationFrame = fixture.initialState.combatTargetCompanion.fallenStandAnimationFrame;
	state.combatTargetCompanionFallenStandAnimationTick = fixture.initialState.combatTargetCompanion.fallenStandAnimationTick;
	state.combatTargetCompanionFallenRallyTicks = fixture.initialState.combatTargetCompanion.fallenRallyTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetHitPoints, 22);
	EXPECT_EQ(state.combatTargetFallenRallyTicks, 105);
	EXPECT_EQ(state.combatTargetCompanionFallenStandAnimationTick, 1);
	EXPECT_EQ(state.combatTargetCompanionFallenRallyTicks, 104);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_INPUT_CHECK(RejectsInvalidFallenRallyCompanionState)
{
	const auto &source = input.json;
	const std::vector<std::tuple<std::string, std::string, std::string>> mutations {
		{ "\"combat_target_entity_id\": 9", "\"combat_target_entity_id\": 0", "Replay fixture contains invalid combat-target occupancy state." },
		{ "\"combat_target_companion_entity_id\": 10", "\"combat_target_companion_entity_id\": 9", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"GoatMelee\"", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_level_id\": 1", "\"combat_target_companion_level_id\": 2", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_max_hit_points\": 30", "\"combat_target_companion_max_hit_points\": 29", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_intelligence\": 256", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_fallen_stand_animation_frame\": 128", "Replay fixture contains invalid combat-target companion state." },
		{ "\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_fallen_rally_ticks\": 4097", "Replay fixture contains invalid combat-target companion state." },
	};

	for (const auto &[valid, invalid, expected] : mutations) {
		SCOPED_TRACE(valid);
		std::string json = source;
		const size_t position = json.find(valid);
		ASSERT_NE(position, std::string::npos);
		json.replace(position, valid.size(), invalid);

		ReplayFixture fixture;
		std::string error;
		EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
		EXPECT_EQ(error, expected);
	}
}

REPLAY_INPUT_CHECK(RejectsInvalidRangedRetreatTuning)
{
	const auto &source = input.json;
	const std::vector<std::tuple<std::string, std::string>> mutations {
		{ "\"combat_target_ranged_retreat_minimum_distance\": 1", "\"combat_target_ranged_retreat_minimum_distance\": 65" },
		{ "\"combat_target_ranged_retreat_chance_base\": 1", "\"combat_target_ranged_retreat_chance_base\": 101" },
		{ "\"combat_target_ranged_retreat_chance_intelligence_scale\": 1", "\"combat_target_ranged_retreat_chance_intelligence_scale\": 101" },
		{ "\"combat_target_ranged_retreat_chance_base\": 1", "\"combat_target_ranged_retreat_chance_base\": 0" },
	};

	for (const auto &[valid, invalid] : mutations) {
		SCOPED_TRACE(valid);
		std::string json = source;
		const size_t position = json.find(valid);
		ASSERT_NE(position, std::string::npos);
		json.replace(position, valid.size(), invalid);

		ReplayFixture fixture;
		std::string error;
		EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
		EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
	}
}

TEST(ReplayFixture, RejectsRangedRetreatTuningWithoutCombatTarget)
{
	const std::string json = R"json({
  "format_version": 1,
  "fixture_id": "gameplay/invalid-ranged-retreat-target",
  "protocol_schema_version": "0.1.0",
  "tick_rate_hz": 20,
  "rng_seed": 1,
  "initial_state": {
    "player": "A",
    "gold": 0,
    "experience": 0,
    "life": 1,
    "mana": 1,
    "combat_target_ranged_retreat_minimum_distance": 1,
    "combat_target_ranged_retreat_chance_base": 1,
    "combat_target_ranged_retreat_chance_intelligence_scale": 1
  },
  "commands": [{
    "client_sequence": 1,
    "target_tick": 0,
    "server_receipt_sequence": 1,
    "kind": "Move",
    "payload": { "direction_x": 0, "direction_y": 0 }
  }],
  "checkpoints": []
})json";

	ReplayFixture fixture;
	std::string error;
	EXPECT_FALSE(ParseReplayFixture(json, fixture, error));
	EXPECT_EQ(error, "Replay fixture contains invalid combat-target occupancy state.");
}

REPLAY_CHECK(ExecutesGargoyleHealingAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.combatTargetHitPoints, 21);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 1344);
	EXPECT_TRUE(state.combatTargetGargoyleSpecialActive);
	EXPECT_EQ(state.randomState, 45390955U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), result.transitions[0].stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleAttackAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 2667323828U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeAttackAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 2667323828U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeWoundedSpecialAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMinDamageSpecial = fixture.initialState.combatTargetMinDamageSpecial;
	state.combatTargetMaxDamageSpecial = fixture.initialState.combatTargetMaxDamageSpecial;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 95);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeWoundedSpecialZeroSeedAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMinDamageSpecial = fixture.initialState.combatTargetMinDamageSpecial;
	state.combatTargetMaxDamageSpecial = fixture.initialState.combatTargetMaxDamageSpecial;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 95);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeGetHitEquipmentAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 95);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 0U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 2667323828U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeSecondaryQ6RangeAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 5917);
	EXPECT_LT(state.secondaryPlayerLife, state.secondaryPlayerLifeMaximum);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 2667323828U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeThornsAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.combatTargetHitPoints, 19);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 1237307973U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleAvoidanceIdleAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 2);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(state.randomState, 1443805422U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleAvoidanceWalkAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 1);
	EXPECT_EQ(state.combatTargetDirection, 0);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 1);
	EXPECT_EQ(state.combatTargetAvoidanceMovementMode, 1);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 90781909U);
	EXPECT_EQ(state.randomState, 274169216U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleMultiplayerTargetSelectionAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 9);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 9);
	EXPECT_EQ(state.combatTargetDirection, 6);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGargoyleAvoidanceMoveAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetGargoyleSpecialActive = fixture.initialState.combatTargetGargoyleSpecialActive;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 1);
	EXPECT_EQ(state.combatTargetFuturePositionX, 0);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(state.combatTargetDirection, 1);
	EXPECT_EQ(state.combatTargetAvoidanceMovementTicks, 2);
	EXPECT_EQ(state.combatTargetAvoidanceMovementTurn, 0);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 1);
	EXPECT_EQ(state.combatTargetAvoidanceMovementMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 203440698U);
	// The per-monster stream is restored before each multiplayer AI pass;
	// the global stream therefore remains at the fourth tick-2 draw.
	EXPECT_EQ(state.randomState, 1084909516U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleeDelayAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetSkeletonMeleeDelayTicks = fixture.initialState.combatTargetSkeletonMeleeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 14);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleeAttackDelayAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetSkeletonMeleeDelayTicks = fixture.initialState.combatTargetSkeletonMeleeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 0);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleeMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerPositionX, 1);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleeAutonomousMultiplayerAttackAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	ASSERT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 1);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 90781909U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleeEquipmentEffectsAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 95);
	EXPECT_EQ(state.combatTargetHitPoints, 17);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 204259294U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonMeleePrimaryShieldsAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.reflectCharges = fixture.initialState.reflectCharges;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.mana, 90);
	EXPECT_EQ(state.combatTargetHitPoints, 18);
	EXPECT_EQ(state.reflectCharges, 0U);
	EXPECT_EQ(state.randomState, 204259294U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoChargeAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 97);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoChargeGetHitEquipmentAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 95);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoChargeNativeQ6RangeAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 97);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoChargeThornsBoundaryAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 97);
	EXPECT_EQ(state.combatTargetHitPoints, 20);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoChargeAgainstNearestMultiplayerParticipant)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerPositionX, 6);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesRhinoAutonomousMultiplayerChargeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetToHitSpecial = fixture.initialState.combatTargetToHitSpecial;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 6);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnakeDistantDelayAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetSnakeDelayTicks = fixture.initialState.combatTargetSnakeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.combatTargetSnakeDelayTicks, 15);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnakeAdjacentDelayAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetSnakeDelayTicks = fixture.initialState.combatTargetSnakeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.combatTargetSnakeDelayTicks, 10);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.randomState, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnakeChargeLifecycleAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 6144);
	EXPECT_EQ(state.combatMode, 7U);
	EXPECT_EQ(state.combatModeEndTick, 10U);
	EXPECT_EQ(state.combatTargetPositionX, 3);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles.front().behavior, 54);
	EXPECT_EQ(state.projectiles.front().phase, 1);
	EXPECT_EQ(state.projectiles.front().remainingTicks, 2U);
	EXPECT_EQ(state.randomState, 4261773604U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnakeMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	ASSERT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 2);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.randomState, 2042977527U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnakeAutonomousMultiplayerChargeAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	ASSERT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.positionX, 8);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_EQ(state.combatTargetPositionX, 2);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1599376446U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSneakConcealmentAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetSneakHidden);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSneakRevealAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSneakHidden = fixture.initialState.combatTargetSneakHidden;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(state.combatTargetSneakHidden);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSneakMultiplayerTargetSelectionAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSneakHidden = fixture.initialState.combatTargetSneakHidden;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(state.combatTargetSneakHidden);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSneakAutonomousMultiplayerAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetSneakHidden = fixture.initialState.combatTargetSneakHidden;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetSneakHidden);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 22695478U);
	EXPECT_EQ(state.randomState, 2156045615U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBatRetreatAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetBatRetreatTicks = fixture.initialState.combatTargetBatRetreatTicks;
	state.combatTargetBatRetreatDirection = fixture.initialState.combatTargetBatRetreatDirection;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 9);
	EXPECT_EQ(state.combatTargetPositionY, 9);
	EXPECT_EQ(state.combatTargetBatRetreatTicks, 0);
	EXPECT_EQ(state.combatTargetBatRetreatDirection, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBatMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetBatRetreatTicks = fixture.initialState.combatTargetBatRetreatTicks;
	state.combatTargetBatRetreatDirection = fixture.initialState.combatTargetBatRetreatDirection;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 0);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 1);
	EXPECT_EQ(state.combatTargetFuturePositionY, 10);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(state.combatTargetBatRetreatTicks, 0);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBatAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFamiliarAutonomousMultiplayerLightningAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFamiliarMovementMultiplayerAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetBatMovementIdleTicks = fixture.initialState.combatTargetBatMovementIdleTicks;
	state.combatTargetBatMovementMode = fixture.initialState.combatTargetBatMovementMode;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesScavengerCorpseLifecycleAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetScavengerHealingTicks = fixture.initialState.combatTargetScavengerHealingTicks;
	state.combatTargetScavengerCorpseEntityId = fixture.initialState.combatTargetScavengerCorpseEntityId;
	state.corpses = fixture.initialState.corpses;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 16);
	EXPECT_EQ(state.combatTargetPositionX, 5);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetScavengerHealingTicks, 8);
	EXPECT_EQ(state.combatTargetScavengerCorpseEntityId, 30U);
	ASSERT_EQ(state.corpses.size(), 1U);
	EXPECT_EQ(state.corpses.front().entityId, 30U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesScavengerAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetScavengerHealingTicks = fixture.initialState.combatTargetScavengerHealingTicks;
	state.combatTargetScavengerCorpseEntityId = fixture.initialState.combatTargetScavengerCorpseEntityId;
	state.corpses = fixture.initialState.corpses;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.combatTargetHitPoints, 16);
	EXPECT_EQ(state.combatTargetPositionX, 5);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetScavengerHealingTicks, 8);
	EXPECT_EQ(state.combatTargetScavengerCorpseEntityId, 30U);
	EXPECT_EQ(state.randomState, 2156045615U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 2138921681U);
	ASSERT_EQ(state.corpses.size(), 1U);
	EXPECT_EQ(state.corpses.front().entityId, 30U);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesScavengerMultiCandidateSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetScavengerHealingTicks = fixture.initialState.combatTargetScavengerHealingTicks;
	state.combatTargetScavengerCorpseEntityId = fixture.initialState.combatTargetScavengerCorpseEntityId;
	state.corpses = fixture.initialState.corpses;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetScavengerCorpseEntityId, 11U);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 1);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesScavengerHellfireCorpseLifecycleAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.hellfire = fixture.gameVariant == "Hellfire";
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetScavengerHealingTicks = fixture.initialState.combatTargetScavengerHealingTicks;
	state.combatTargetScavengerCorpseEntityId = fixture.initialState.combatTargetScavengerCorpseEntityId;
	state.corpses = fixture.initialState.corpses;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 5U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_TRUE(result.transitions[2].accepted);
	EXPECT_TRUE(result.transitions[3].accepted);
	EXPECT_TRUE(result.transitions[4].accepted);
	EXPECT_EQ(state.combatTargetHitPoints, 64);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 4096);
	EXPECT_EQ(state.combatTargetScavengerHealingTicks, 0);
	EXPECT_EQ(state.combatTargetScavengerCorpseEntityId, 0U);
	EXPECT_TRUE(state.corpses.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesZombieActionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 5);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesZombieMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 10);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesZombieAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFatMovementAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetFatMovementIdleTicks = fixture.initialState.combatTargetFatMovementIdleTicks;
	state.combatTargetFatMovementMode = fixture.initialState.combatTargetFatMovementMode;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 5);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 6);
	EXPECT_EQ(state.combatTargetFuturePositionY, 10);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(state.combatTargetFatMovementIdleTicks, 0);
	EXPECT_EQ(state.combatTargetFatMovementMode, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFatMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetFatMovementIdleTicks = fixture.initialState.combatTargetFatMovementIdleTicks;
	state.combatTargetFatMovementMode = fixture.initialState.combatTargetFatMovementMode;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 9);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 8);
	EXPECT_EQ(state.combatTargetDirection, 6);
	EXPECT_EQ(state.combatTargetFatMovementIdleTicks, -1);
	EXPECT_EQ(state.combatTargetFatMovementMode, 1);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFatAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeMovementAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 8);
	EXPECT_EQ(state.combatTargetPositionY, 10);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 9);
	EXPECT_EQ(state.combatTargetFuturePositionY, 10);
	EXPECT_EQ(state.combatTargetDirection, 7);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 0);
	EXPECT_EQ(state.combatTargetAvoidanceMovementMode, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeAutonomousMultiplayerAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 0);
	EXPECT_EQ(state.combatTargetAvoidanceMovementMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 22695478U);
	EXPECT_EQ(state.randomState, 2156045615U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeSeededMovementMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 2);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 1);
	EXPECT_EQ(state.combatTargetAvoidanceMovementTicks, 2);
	EXPECT_EQ(state.combatTargetAvoidanceMovementIdleTicks, 1);
	EXPECT_EQ(state.combatTargetAvoidanceMovementMode, 0);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 26093185U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatMeleeMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 11);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 12);
	EXPECT_EQ(state.combatTargetDirection, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGharbadMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 11);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 12);
	EXPECT_EQ(state.combatTargetDirection, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerAutonomousTickAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.commands[0].player, "B");
	EXPECT_TRUE(fixture.commands[1].player.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 10U);
	EXPECT_EQ(state.positionX, 0);
	EXPECT_EQ(state.positionY, 1);
	EXPECT_EQ(state.life, 73);
	EXPECT_EQ(state.secondaryPlayerLife, 80);
	EXPECT_EQ(state.secondaryPlayerPositionX, 6);
	EXPECT_EQ(state.secondaryPlayerPositionY, 6);
	EXPECT_EQ(state.combatTargetPositionX, 1);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryAttackAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.commands[0].player, "B");

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.combatTargetHitPoints, 10);
	EXPECT_EQ(state.combatTargetHitPointsQ6, 640);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryItemDropAgainstCSharpProjection)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.inventoryItemDefined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.secondaryInventory.empty());
	EXPECT_EQ(state.worldItemSeed, 9001U);
	EXPECT_EQ(state.worldItemState.stableItemId, 9901U);
	EXPECT_EQ(std::pair(state.worldItemPositionX, state.worldItemPositionY), std::pair(4, 5));
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryItemPickupAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.commands[0].player, "B");

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9910;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	ASSERT_EQ(state.secondaryInventory.size(), 1U);
	EXPECT_EQ(state.secondaryInventory[0].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(state.secondaryInventory[0].purchasedAtTick, 1U);
	EXPECT_EQ(state.secondaryInventoryGrid[0], 0);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryItemPickupWithExistingItemAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.inventoryItemDefined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9911;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	ASSERT_EQ(state.secondaryInventory.size(), 2U);
	EXPECT_EQ(state.secondaryInventory[0].itemSeed, 9003U);
	EXPECT_EQ(state.secondaryInventory[1].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(state.secondaryInventory[1].purchasedAtTick, 1U);
	EXPECT_EQ(state.secondaryInventoryGrid[0], 0);
	EXPECT_EQ(state.secondaryInventoryGrid[1], 1);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryItemPickupOverflowAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	EXPECT_EQ(fixture.initialState.secondaryPlayer.inventoryFillerCount, 40U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9912;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.secondaryInventory.size(), 40U);
	EXPECT_FALSE(state.secondaryHeldItemDefined);
	EXPECT_EQ(state.secondaryInventoryGrid[39], 39);
	EXPECT_EQ(state.worldItemEntityId, 0x40000000U);
	EXPECT_EQ(state.worldItemPositionX, 5);
	EXPECT_EQ(state.worldItemPositionY, 6);
	EXPECT_EQ(state.worldItemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryHeldItemPickupReplacement)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9920;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_FALSE(state.secondaryHeldItemDefined);
	ASSERT_EQ(state.secondaryInventory.size(), 1U);
	EXPECT_EQ(state.secondaryInventory[0].itemSeed, fixture.initialState.worldItemSeed);
	EXPECT_EQ(state.secondaryInventory[0].state.stableItemId, 9920U);
	ASSERT_EQ(state.worldItems.size(), 1U);
	EXPECT_EQ(state.worldItems[0].entityId, 0x40000000U);
	EXPECT_EQ(state.worldItems[0].itemSeed, 9010U);
	EXPECT_EQ(state.worldItems[0].state.stableItemId, 9921U);
	EXPECT_EQ(state.worldItems[0].positionX, fixture.initialState.secondaryPlayer.positionX);
	EXPECT_EQ(state.worldItems[0].positionY, fixture.initialState.secondaryPlayer.positionY);
}

REPLAY_CHECK(RejectsMultiplayerSecondaryHeldItemPickupOnOccupiedTile)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY + 1;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 1;
	state.worldItemState.itemIndex = 1;
	state.worldItemState.stableItemId = 9920;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_FALSE(result.transitions[1].accepted);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(result.transitions[1].stateSha256, fixture.checkpoints[1].stateSha256);
	EXPECT_TRUE(state.secondaryHeldItemDefined);
	EXPECT_EQ(state.secondaryHeldItem.itemSeed, 9010U);
	EXPECT_EQ(state.secondaryHeldItem.state.stableItemId, 9921U);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
	EXPECT_TRUE(state.worldItems.empty());
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryGoldPickupAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 11;
	state.worldItemState.itemIndex = 0;
	state.worldItemState.stableItemId = 9913;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(
	    state.secondaryPlayerGold,
	    fixture.initialState.secondaryPlayer.gold + fixture.initialState.worldItemPrice);
	EXPECT_TRUE(state.secondaryInventory.empty());
	EXPECT_FALSE(state.secondaryHeldItemDefined);
	EXPECT_EQ(state.worldItemEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(RejectsMalformedMultiplayerSecondaryGoldPickup)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 11;
	state.worldItemState.itemIndex = 0;
	state.worldItemState.stableItemId = 9914;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value - 1;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerGold, 0U);
	EXPECT_TRUE(state.secondaryInventory.empty());
	EXPECT_FALSE(state.secondaryHeldItemDefined);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
}

REPLAY_CHECK(RejectsMultiplayerSecondaryGoldPickupOnWalletOverflow)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.worldItemEntityId = fixture.initialState.worldItemEntityId;
	state.worldItemLevelId = fixture.initialState.levelId;
	state.worldItemPositionX = fixture.initialState.secondaryPlayer.positionX - 1;
	state.worldItemPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.worldItemSeed = fixture.initialState.worldItemSeed;
	state.worldItemPrice = fixture.initialState.worldItemPrice;
	state.worldItemState.itemType = 11;
	state.worldItemState.itemIndex = 0;
	state.worldItemState.stableItemId = 9915;
	state.worldItemState.value = static_cast<int32_t>(fixture.initialState.worldItemPrice);
	state.worldItemState.identifiedValue = state.worldItemState.value;
	state.worldItemState.statFlag = true;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_FALSE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerGold, fixture.initialState.secondaryPlayer.gold);
	EXPECT_TRUE(state.secondaryInventory.empty());
	EXPECT_FALSE(state.secondaryHeldItemDefined);
	EXPECT_EQ(state.worldItemEntityId, fixture.initialState.worldItemEntityId);
}

REPLAY_CHECK(ExecutesMonsterArrowResolutionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 96);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMonsterArrowPrimaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.attributes[0] = fixture.initialState.strength;
	state.attributes[1] = fixture.initialState.strength;
	state.attributes[2] = fixture.initialState.magic;
	state.attributes[3] = fixture.initialState.magic;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.attributes[6] = fixture.initialState.vitality;
	state.attributes[7] = fixture.initialState.vitality;
	state.characterLevel = fixture.initialState.characterLevel;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 6U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteMonsterArrowSecondaryWarriorBlockChanceFixture,
    uint64_t expectedImpactTick)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetRangedRetreatMinimumDistance = fixture.initialState.combatTargetRangedRetreatMinimumDistance;
	state.combatTargetRangedRetreatChanceBase = fixture.initialState.combatTargetRangedRetreatChanceBase;
	state.combatTargetRangedRetreatChanceIntelligenceScale = fixture.initialState.combatTargetRangedRetreatChanceIntelligenceScale;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	PopulateReplaySecondaryEquipment(state, fixture);
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, expectedImpactTick);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, expectedImpactTick + 4);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteMonsterArrowPrimaryWarriorBlockChanceFixture,
    uint32_t expectedImpactTick)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());
	ASSERT_FALSE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetRangedRetreatMinimumDistance = fixture.initialState.combatTargetRangedRetreatMinimumDistance;
	state.combatTargetRangedRetreatChanceBase = fixture.initialState.combatTargetRangedRetreatChanceBase;
	state.combatTargetRangedRetreatChanceIntelligenceScale = fixture.initialState.combatTargetRangedRetreatChanceIntelligenceScale;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, expectedImpactTick);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.characterClassId, 0U);
	EXPECT_EQ(state.attributes[5], 0);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, expectedImpactTick + 4);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].targetEntityId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMonsterArrowSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	for (const auto &source : fixture.initialState.secondaryPlayer.equipment) {
		ReplayFixtureItemState itemState;
		itemState.stableItemId = source.stableItemId;
		itemState.itemType = source.itemType;
		itemState.itemClass = source.itemClass;
		itemState.itemIndex = source.itemIndex;
		itemState.value = source.value;
		itemState.identifiedValue = source.identifiedValue;
		itemState.identified = source.identified;
		itemState.magical = source.magical;
		itemState.minDamage = source.minDamage;
		itemState.maxDamage = source.maxDamage;
		itemState.plusDamage = source.plusDamage;
		itemState.plusToHit = source.plusToHit;
		itemState.plusDamageModifier = source.plusDamageModifier;
		itemState.plusGetHit = source.plusGetHit;
		itemState.plusFireResistance = source.plusFireResistance;
		itemState.plusLightningResistance = source.plusLightningResistance;
		itemState.plusMagicResistance = source.plusMagicResistance;
		itemState.plusEnemyArmorClass = source.plusEnemyArmorClass;
		itemState.fireMinDamage = source.fireMinDamage;
		itemState.fireMaxDamage = source.fireMaxDamage;
		itemState.lightningMinDamage = source.lightningMinDamage;
		itemState.lightningMaxDamage = source.lightningMaxDamage;
		itemState.flags = source.flags;
		itemState.statFlag = source.statFlag;
		state.secondaryEquipment.push_back({ source.slot, source.itemSeed, itemState });
	}
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 6U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMonsterArrowEtherealizePassThroughAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.spellProjectileBehavior = 49;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_TRUE(state.projectiles.empty());
	ASSERT_EQ(state.statusEffects.size(), 1U);
	EXPECT_EQ(state.statusEffects.front().effectId, 53U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMonsterArrowFlashProtectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 2U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	EXPECT_EQ(state.lastAppliedTick, 8U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles.front().behavior, 6);
	EXPECT_EQ(state.projectiles.front().remainingTicks, 10U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerMonsterArrowAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialState.secondaryPlayer.entityId, 8U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 76);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryPortalAgainstCSharpProjection)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.commands[0].player, "B");

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.portalId = 5;
	state.portalDestinationLevelId = 2;
	state.portalDestinationX = 3;
	state.portalDestinationY = 4;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.levelId, 1U);
	EXPECT_EQ(std::pair(state.positionX, state.positionY), std::pair(0, 0));
	EXPECT_EQ(state.secondaryPlayerLevelId, 2U);
	ASSERT_EQ(state.secondaryPlayerVisitedLevelIds.size(), 2U);
	EXPECT_EQ(state.secondaryPlayerVisitedLevelIds[0], 1U);
	EXPECT_EQ(state.secondaryPlayerVisitedLevelIds[1], 2U);
	EXPECT_EQ(std::pair(state.secondaryPlayerPositionX, state.secondaryPlayerPositionY), std::pair(3, 4));
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints.back().stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterDeathDropsAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialState.secondaryPlayer.equipment.size(), 1U);
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 8U);
	EXPECT_EQ(state.secondaryPlayerGold, 50U);
	EXPECT_TRUE(state.secondaryEquipment.empty());
	ASSERT_EQ(state.worldItems.size(), 2U);
	EXPECT_EQ(state.worldItems[0].price, 50U);
	EXPECT_EQ(state.worldItems[1].itemSeed, 101U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterMeleeAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesButcherMultiplayerTargetSelectionAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 1);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 0);
	EXPECT_EQ(state.combatTargetFuturePositionY, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesButcherAutonomousMultiplayerAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.combatTargetPositionX, 2);
	EXPECT_EQ(state.combatTargetPositionY, 1);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonKingMultiplayerTargetSelectionAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSkeletonKingDelayTicks = fixture.initialState.combatTargetSkeletonKingDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 3);
	EXPECT_EQ(state.secondaryPlayerPositionY, 1);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetSkeletonKingDelayTicks, 9);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonKingAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSkeletonKingDelayTicks = fixture.initialState.combatTargetSkeletonKingDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetSkeletonKingDelayTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGharbadAutonomousMultiplayerMeleeAgainstCSharpCheckpoint)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnotspillSkeletonAiAliasAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSkeletonMeleeDelayTicks = fixture.initialState.combatTargetSkeletonMeleeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 14);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSnotspillAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 14);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 33838566U);
	EXPECT_EQ(state.randomState, 4261128730U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesWarlordSkeletonAiAliasAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetSkeletonMeleeDelayTicks = fixture.initialState.combatTargetSkeletonMeleeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 14);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesWarlordAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetSkeletonMeleeDelayTicks = fixture.initialState.combatTargetSkeletonMeleeDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.positionX, 6);
	EXPECT_EQ(state.positionY, 0);
	EXPECT_EQ(state.secondaryPlayerPositionX, 2);
	EXPECT_EQ(state.secondaryPlayerPositionY, 0);
	EXPECT_FALSE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetSkeletonMeleeDelayTicks, 14);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 33838566U);
	EXPECT_EQ(state.randomState, 4261128730U);
	EXPECT_EQ(result.transitions[0].stateSha256, fixture.checkpoints[0].stateSha256);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterMonkBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.hellfire = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 113477386U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterNativeAiSeedImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 97);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 0U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterPathingAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(state.combatTargetPositionX, 3);
	EXPECT_EQ(state.combatTargetPositionY, 3);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerSecondaryMonsterObjectPathingAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_EQ(state.combatTargetPositionX, 3);
	EXPECT_EQ(state.combatTargetPositionY, 3);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetFuturePositionX, 2);
	EXPECT_EQ(state.combatTargetFuturePositionY, 2);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMultiplayerMonsterArrowVolleyAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialState.secondaryPlayer.entityId, 8U);
	ASSERT_EQ(fixture.initialProjectiles.size(), 2U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 3U);
	EXPECT_EQ(state.life, 96);
	EXPECT_EQ(state.secondaryPlayerLife, 76);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAutonomousMonsterArrowAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetRangedRetreatMinimumDistance = fixture.initialState.combatTargetRangedRetreatMinimumDistance;
	state.combatTargetRangedRetreatChanceBase = fixture.initialState.combatTargetRangedRetreatChanceBase;
	state.combatTargetRangedRetreatChanceIntelligenceScale = fixture.initialState.combatTargetRangedRetreatChanceIntelligenceScale;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 76);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAutonomousMonsterArrowMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetRangedRetreatMinimumDistance = fixture.initialState.combatTargetRangedRetreatMinimumDistance;
	state.combatTargetRangedRetreatChanceBase = fixture.initialState.combatTargetRangedRetreatChanceBase;
	state.combatTargetRangedRetreatChanceIntelligenceScale = fixture.initialState.combatTargetRangedRetreatChanceIntelligenceScale;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 76);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonRangedAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonRangedMonsterArrowAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 13U);
	EXPECT_EQ(state.life, 96);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetHorkDemonDelayTicks = fixture.initialState.combatTargetHorkDemonDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 57);
	EXPECT_EQ(state.projectiles[0].spellId, 117U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 8U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidLifecycleAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 5U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	const auto &puddle = state.projectiles.front();
	EXPECT_EQ(puddle.behavior, 53);
	EXPECT_EQ(puddle.positionX, 7);
	EXPECT_EQ(puddle.positionY, 1);
	EXPECT_EQ(puddle.remainingTicks, 2U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteAcidAutonomousPrimaryFixture,
    uint32_t expectedTick,
    int32_t expectedBehavior,
    uint32_t expectedTargetEntityId,
    int32_t expectedLife)
{
	std::string error;
	ASSERT_FALSE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, expectedTick);
	EXPECT_EQ(state.life, expectedLife);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles.front().behavior, expectedBehavior);
	EXPECT_EQ(state.projectiles.front().targetEntityId, expectedTargetEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidUniqueAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	const auto &projectile = state.projectiles.front();
	EXPECT_EQ(projectile.behavior, 51);
	EXPECT_EQ(projectile.targetEntityId, 8U);
	EXPECT_EQ(projectile.positionX, 8);
	EXPECT_EQ(projectile.positionY, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidPrimaryEquipmentAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 5908);
	EXPECT_TRUE(state.manaShieldActive);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidPuddlePrimaryEquipmentAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 5724);
	EXPECT_TRUE(state.manaShieldActive);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 53);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidPuddleObjectBreakAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(state.objectDestroyed);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 53);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesAcidUniqueLifecycleAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);
	ASSERT_EQ(fixture.initialState.combatTargetNativeAi, "AcidUnique");

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteAcidMultiplayerSecondaryImpactFixture,
    int32_t expectedSecondaryLife)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerCharacterName = fixture.initialState.secondaryPlayer.characterName;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerMagic = fixture.initialState.secondaryPlayer.magic;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerFriendlyMode = fixture.initialState.secondaryPlayer.friendlyMode;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	for (const auto &source : fixture.initialState.secondaryPlayer.equipment) {
		ReplayFixtureItemState itemState;
		itemState.stableItemId = source.stableItemId;
		itemState.itemType = source.itemType;
		itemState.itemClass = source.itemClass;
		itemState.itemIndex = source.itemIndex;
		itemState.value = source.value;
		itemState.identifiedValue = source.identifiedValue;
		itemState.identified = source.identified;
		itemState.magical = source.magical;
		itemState.minDamage = source.minDamage;
		itemState.maxDamage = source.maxDamage;
		itemState.plusDamage = source.plusDamage;
		itemState.plusToHit = source.plusToHit;
		itemState.plusDamageModifier = source.plusDamageModifier;
		itemState.plusGetHit = source.plusGetHit;
		itemState.plusFireResistance = source.plusFireResistance;
		itemState.plusLightningResistance = source.plusLightningResistance;
		itemState.plusMagicResistance = source.plusMagicResistance;
		itemState.plusEnemyArmorClass = source.plusEnemyArmorClass;
		itemState.fireMinDamage = source.fireMinDamage;
		itemState.fireMaxDamage = source.fireMaxDamage;
		itemState.lightningMinDamage = source.lightningMinDamage;
		itemState.lightningMaxDamage = source.lightningMaxDamage;
		itemState.flags = source.flags;
		itemState.statFlag = source.statFlag;
		state.secondaryEquipment.push_back({ source.slot, source.itemSeed, itemState });
	}
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, expectedSecondaryLife);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 57);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 8U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 57);
	EXPECT_EQ(state.projectiles[0].spellId, 117U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 8U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	// One HorkDemonAi GenerateRnd(100) action draw follows the MP seed prefix.
	EXPECT_EQ(state.randomState, 1443805422U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonDelayAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetHorkDemonDelayTicks = fixture.initialState.combatTargetHorkDemonDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.combatTargetHorkDemonDelayTicks, 1);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnPlayerImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6336);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnMissAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnSecondaryBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnPrimaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = fixture.initialState.characterClass;
	state.characterLevel = fixture.initialState.characterLevel;
	state.secondaryPlayerEntityId = 0;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnSecondaryImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 6336);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 7U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 7U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnObjectBreakAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.objectEntityId = fixture.initialState.objectEntityId;
	state.objectId = fixture.initialState.objectId;
	state.objectLevelId = fixture.initialState.levelId;
	state.objectPositionX = fixture.initialState.objectPositionX;
	state.objectPositionY = fixture.initialState.objectPositionY;
	state.objectMissilePassable = fixture.initialState.objectMissilePassable;
	state.objectBreakable = fixture.initialState.objectBreakable;
	state.objectDestroyed = fixture.initialState.objectDestroyed;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_TRUE(state.objectDestroyed);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnPrimaryBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesHorkDemonHorkSpawnPrimaryMonkBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_EQ(fixture.initialProjectiles.size(), 1U);

	ReplayFixtureExecutionState state;
	state.hellfire = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 5U);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarAdmissionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].originalDirection, 3);
	EXPECT_EQ(state.projectiles[0].velocityX, -741440);
	EXPECT_EQ(state.projectiles[0].velocityY, -370720);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLazarusSuccubusBloodStarAdmissionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].originalDirection, 3);
	EXPECT_EQ(state.projectiles[0].velocityX, -741440);
	EXPECT_EQ(state.projectiles[0].velocityY, -370720);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLazarusSuccubusBloodStarMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireBatFireboltMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 2);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTorchantFireballMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 16);
	EXPECT_EQ(state.projectiles[0].spellId, 12U);
	EXPECT_EQ(state.projectiles[0].damageType, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTorchantFireballAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMagmaMagmaBallMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 1);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteAutonomousMonsterRangedSecondaryWarriorBlockChanceFixture,
    int32_t expectedBehavior,
    uint32_t expectedSpellId,
    int32_t expectedDamageType)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	PopulateReplaySecondaryEquipment(state, fixture);
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, expectedBehavior);
	EXPECT_EQ(state.projectiles[0].spellId, expectedSpellId);
	EXPECT_EQ(state.projectiles[0].damageType, expectedDamageType);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK_ARGS(ExecuteMonsterProjectilePrimaryWarriorBlockChanceFixture,
    int32_t expectedBehavior,
    uint32_t expectedSpellId,
    uint32_t expectedTick,
    uint32_t expectedBlockEndTick)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());
	ASSERT_FALSE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, expectedTick);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, expectedBlockEndTick);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, expectedBehavior);
	EXPECT_EQ(state.projectiles[0].spellId, expectedSpellId);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireBatFireboltAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesStormThinLightningMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 2U);
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 3;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(controller->spellId, 3U);
	EXPECT_EQ(controller->speed, 32);
	const auto segment = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 4;
	});
	ASSERT_NE(segment, state.projectiles.end());
	EXPECT_EQ(segment->targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(segment->damageType, 2);
	EXPECT_EQ(segment->remainingTicks, 9U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesStormThinLightningAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	ASSERT_FALSE(state.projectiles.empty());
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 3;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesStormThinLightningPrimaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());
	ASSERT_FALSE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, fixture.initialState.life);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 7U);
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 3;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->targetEntityId, state.entityId);
}

REPLAY_CHECK(ExecutesStormThinLightningSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 4U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, fixture.initialState.secondaryPlayer.life);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 7U);
	const auto controller = std::find_if(state.projectiles.begin(), state.projectiles.end(), [](const auto &projectile) {
		return projectile.behavior == 3;
	});
	ASSERT_NE(controller, state.projectiles.end());
	EXPECT_EQ(controller->targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesFireBatFireboltMultiplayerSecondaryImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ReplayFixtureExecutionState state = CreateMonsterProjectileImpactState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTorchantFireballMultiplayerSecondaryImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ReplayFixtureExecutionState state = CreateMonsterProjectileImpactState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesTorchantFireballMultiplayerSecondaryMissAgainstCSharpCheckpoints)
{
	std::string error;
	ReplayFixtureExecutionState state = CreateMonsterProjectileImpactState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMagmaMagmaBallMultiplayerSecondaryImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ReplayFixtureExecutionState state = CreateMonsterProjectileImpactState(fixture);
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarImpactAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.projectiles[0].positionX, 0);
	EXPECT_EQ(state.projectiles[0].positionY, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].spellId, 36U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.combatTargetRangedDelayTicks, 10);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarCloseNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 5);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarSecondaryBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSuccubusBloodStarSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLazarusSuccubusBloodStarSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 20);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMegaInfernoAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMegaDelayTicks = fixture.initialState.combatTargetMegaDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	ASSERT_EQ(state.projectiles.size(), 2U);
	EXPECT_EQ(state.projectiles[0].behavior, 26);
	EXPECT_EQ(state.projectiles[0].sourceEntityId, 9U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, 1U);
	EXPECT_EQ(state.projectiles[0].spellId, 21U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].pathIndex, 1);
	EXPECT_EQ(state.projectiles[1].behavior, 27);
	EXPECT_EQ(state.projectiles[1].sourceEntityId, 9U);
	EXPECT_EQ(state.projectiles[1].damage, 4);
	EXPECT_EQ(state.projectiles[1].remainingTicks, 39U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMegaInfernoNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMegaDelayTicks = fixture.initialState.combatTargetMegaDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	ASSERT_EQ(state.projectiles.size(), 2U);
	EXPECT_EQ(state.projectiles[0].behavior, 26);
	EXPECT_EQ(state.projectiles[0].targetEntityId, 1U);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].pathIndex, 1);
	EXPECT_EQ(state.projectiles[1].behavior, 27);
	EXPECT_EQ(state.projectiles[1].damage, 4);
	EXPECT_EQ(state.projectiles[1].remainingTicks, 39U);
	EXPECT_NE(state.combatTargetMonsterAiSeed, fixture.initialState.combatTargetMonsterAiSeed);
	EXPECT_EQ(state.combatTargetMegaDelayTicks, 15);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMegaInfernoMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetMegaDelayTicks = fixture.initialState.combatTargetMegaDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 2U);
	EXPECT_EQ(state.projectiles[0].behavior, 26);
	EXPECT_EQ(state.projectiles[0].sourceEntityId, 9U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(state.projectiles[0].pathIndex, 1);
	EXPECT_EQ(state.projectiles[1].behavior, 27);
	EXPECT_EQ(state.projectiles[1].damage, 4);
	EXPECT_EQ(state.projectiles[1].remainingTicks, 39U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteMonsterMagicMultiplayerTargetFixture)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonRangedMonsterArrowMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedMonsterArrowMultiplayerTargetSelectionAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedSecondaryQ6ImpactDamageAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedSecondaryGetHitAgainstCSharpCheckpoint)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.secondaryPlayerLife, 6016);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedCloseRetreatAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 5);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedDelayAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.combatTargetRangedDelayTicks = fixture.initialState.combatTargetRangedDelayTicks;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(state.combatTargetRangedDelayTicks, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonRangedCloseRetreatAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 3);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 4);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_EQ(state.combatTargetSkeletonRangedMovementIdleTicks, 0);
	EXPECT_EQ(state.combatTargetSkeletonRangedMovementMode, 1);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesSkeletonRangedNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.secondaryPlayerLife, 100);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 59);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 6U);
	EXPECT_EQ(state.combatTargetRangedDelayTicks, 10);
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesGoatRangedCloseNativeAiSeedAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAttackDamage = fixture.initialState.combatTargetAttackDamage;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterItemSeed = fixture.initialState.combatTargetMonsterItemSeed;
	state.combatTargetMonsterAiSeed = fixture.initialState.combatTargetMonsterAiSeed;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_TRUE(state.combatTargetMoving);
	EXPECT_EQ(state.combatTargetPositionX, 4);
	EXPECT_EQ(state.combatTargetPositionY, 0);
	EXPECT_EQ(state.combatTargetFuturePositionX, 5);
	EXPECT_EQ(state.combatTargetFuturePositionY, 0);
	EXPECT_TRUE(state.projectiles.empty());
	EXPECT_EQ(state.combatTargetMonsterAiSeed, 1788971303U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesArchLichMonsterMagicAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.secondaryPlayerLife, 6144);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMagmaMonsterMagicAutonomousMultiplayerAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 100);
	EXPECT_EQ(state.secondaryPlayerLife, 0);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesMagmaMonsterMagicSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 2U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 6U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryShieldAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 5634);
	EXPECT_TRUE(state.manaShieldActive);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryResistanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 5817);
	EXPECT_TRUE(state.manaShieldActive);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryNaturalResistanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.manaShieldActive = fixture.initialState.manaShieldActive;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 5780);
	EXPECT_TRUE(state.manaShieldActive);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 6000);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryMonkBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 6000);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryMonkOneHandedBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	EXPECT_EQ(state.mana, 6000);
	EXPECT_EQ(state.combatMode, 6U);
	EXPECT_EQ(state.combatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicPrimaryMonkTwoHandedNoBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterClassId = static_cast<uint32_t>(fixture.initialState.characterClass);
	state.characterLevel = fixture.initialState.characterLevel;
	state.attributes[4] = fixture.initialState.dexterity;
	state.attributes[5] = fixture.initialState.dexterity;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6144);
	EXPECT_EQ(state.mana, 6000);
	EXPECT_EQ(state.combatMode, 7U);
	EXPECT_EQ(state.combatModeEndTick, 33U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesBoneDemonMonsterMagicAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesArchLichMonsterMagicAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesPsychorbMonsterMagicAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesNecromorbMonsterMagicAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 1U);
	EXPECT_EQ(state.life, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 255U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicMissAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 6400);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 0);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 229U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

void PopulateReplaySecondaryEquipment(
    ReplayFixtureExecutionState &state,
    const ReplayFixture &fixture)
{
	for (const auto &source : fixture.initialState.secondaryPlayer.equipment) {
		ReplayFixtureItemState itemState;
		itemState.stableItemId = source.stableItemId;
		itemState.itemType = source.itemType;
		itemState.itemClass = source.itemClass;
		itemState.itemIndex = source.itemIndex;
		itemState.value = source.value;
		itemState.identifiedValue = source.identifiedValue;
		itemState.identified = source.identified;
		itemState.magical = source.magical;
		itemState.minDamage = source.minDamage;
		itemState.maxDamage = source.maxDamage;
		itemState.plusDamage = source.plusDamage;
		itemState.plusToHit = source.plusToHit;
		itemState.plusDamageModifier = source.plusDamageModifier;
		itemState.plusGetHit = source.plusGetHit;
		itemState.plusFireResistance = source.plusFireResistance;
		itemState.plusLightningResistance = source.plusLightningResistance;
		itemState.plusMagicResistance = source.plusMagicResistance;
		itemState.plusEnemyArmorClass = source.plusEnemyArmorClass;
		itemState.fireMinDamage = source.fireMinDamage;
		itemState.fireMaxDamage = source.fireMaxDamage;
		itemState.lightningMinDamage = source.lightningMinDamage;
		itemState.lightningMaxDamage = source.lightningMaxDamage;
		itemState.flags = source.flags;
		itemState.statFlag = source.statFlag;
		state.secondaryEquipment.push_back({ source.slot, source.itemSeed, itemState });
	}
}

REPLAY_CHECK_ARGS(ExecuteMonsterMagicSecondaryImpactFixture,
    int32_t expectedSecondaryLife,
    int32_t expectedSecondaryMana,
    bool expectedSecondaryManaShieldActive)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerCharacterName = fixture.initialState.secondaryPlayer.characterName;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerMagic = fixture.initialState.secondaryPlayer.magic;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerMana = fixture.initialState.secondaryPlayer.mana;
	state.secondaryPlayerManaMaximum = fixture.initialState.secondaryPlayer.manaMaximum;
	state.secondaryPlayerManaShieldActive = fixture.initialState.secondaryPlayer.manaShieldActive;
	state.secondaryPlayerMemorizedSpells = fixture.initialState.secondaryPlayer.memorizedSpells;
	state.secondaryPlayerFriendlyMode = fixture.initialState.secondaryPlayer.friendlyMode;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	PopulateReplaySecondaryEquipment(state, fixture);
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, expectedSecondaryLife);
	EXPECT_EQ(state.secondaryPlayerMana, expectedSecondaryMana);
	EXPECT_EQ(state.secondaryPlayerManaShieldActive, expectedSecondaryManaShieldActive);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, 8U);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(state.projectiles[0].lastCollisionTargetEntityId, 0U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicSecondaryBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecuteMonsterMagicSecondaryWarriorBlockChanceFixture)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetToHit = fixture.initialState.combatTargetToHit;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.combatTargetIntelligence = fixture.initialState.combatTargetIntelligence;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	PopulateReplaySecondaryEquipment(state, fixture);
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCharacterClassId, 0U);
	EXPECT_EQ(state.secondaryPlayerDexterity, 0);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicSecondaryWarriorBlockChanceAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	PopulateReplaySecondaryEquipment(state, fixture);
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesLichMonsterMagicSecondaryMonkBlockAgainstCSharpCheckpoints)
{
	std::string error;
	ASSERT_TRUE(fixture.initialState.secondaryPlayer.defined);
	ASSERT_TRUE(fixture.initialProjectiles.empty());

	ReplayFixtureExecutionState state;
	state.multiplayer = true;
	state.hellfire = true;
	state.entityId = 1;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.lifeMaximum;
	state.positionX = fixture.initialState.positionX;
	state.positionY = fixture.initialState.positionY;
	state.levelId = fixture.initialState.levelId;
	state.characterLevel = fixture.initialState.characterLevel;
	state.combatTargetEntityId = fixture.initialState.combatTargetEntityId;
	state.combatTargetLevelId = fixture.initialState.combatTargetLevelId;
	state.combatTargetPositionX = fixture.initialState.combatTargetPositionX;
	state.combatTargetPositionY = fixture.initialState.combatTargetPositionY;
	state.combatTargetHitPoints = fixture.initialState.combatTargetHitPoints;
	state.combatTargetMaxHitPoints = fixture.initialState.combatTargetMaxHitPoints;
	state.combatTargetAggroRange = fixture.initialState.combatTargetAggroRange;
	state.combatTargetMonsterLevel = fixture.initialState.combatTargetMonsterLevel;
	state.combatTargetNativeAi = fixture.initialState.combatTargetNativeAi;
	state.combatTargetMonsterId = fixture.initialState.combatTargetMonsterId;
	state.combatTargetMinDamage = fixture.initialState.combatTargetMinDamage;
	state.combatTargetMaxDamage = fixture.initialState.combatTargetMaxDamage;
	state.secondaryPlayer = fixture.initialState.secondaryPlayer.player;
	state.secondaryPlayerEntityId = fixture.initialState.secondaryPlayer.entityId;
	state.secondaryPlayerLife = fixture.initialState.secondaryPlayer.life;
	state.secondaryPlayerLifeMaximum = fixture.initialState.secondaryPlayer.lifeMaximum;
	state.secondaryPlayerPositionX = fixture.initialState.secondaryPlayer.positionX;
	state.secondaryPlayerPositionY = fixture.initialState.secondaryPlayer.positionY;
	state.secondaryPlayerLevelId = fixture.initialState.secondaryPlayer.levelId;
	state.secondaryPlayerCharacterClassId = fixture.initialState.secondaryPlayer.characterClass;
	state.secondaryPlayerCharacterLevel = fixture.initialState.secondaryPlayer.characterLevel;
	state.secondaryPlayerDexterity = fixture.initialState.secondaryPlayer.dexterity;
	state.secondaryPlayerBlockCapable = fixture.initialState.secondaryPlayer.blockCapable;
	state.secondaryPlayerCombatMode = fixture.initialState.secondaryPlayer.combatMode;
	state.secondaryPlayerCombatModeEndTick = fixture.initialState.secondaryPlayer.combatModeEndTick;
	state.secondaryInventoryGrid.assign(40, -1);

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 1U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_EQ(state.lastAppliedTick, 27U);
	EXPECT_EQ(state.life, 0);
	EXPECT_EQ(state.secondaryPlayerLife, 6400);
	EXPECT_EQ(state.secondaryPlayerCombatMode, 6U);
	EXPECT_EQ(state.secondaryPlayerCombatModeEndTick, 31U);
	ASSERT_EQ(state.projectiles.size(), 1U);
	EXPECT_EQ(state.projectiles[0].behavior, 50);
	EXPECT_EQ(state.projectiles[0].spellId, 1U);
	EXPECT_EQ(state.projectiles[0].targetEntityId, state.secondaryPlayerEntityId);
	EXPECT_EQ(state.projectiles[0].damageType, 3);
	EXPECT_EQ(state.projectiles[0].phase, 1);
	EXPECT_EQ(state.projectiles[0].remainingTicks, 1U);
	EXPECT_EQ(ComputeReplayFixtureStateHash(state), fixture.checkpoints.back().stateSha256);
}

REPLAY_CHECK(ExecutesStatusExpiryByAuthoritativeTick)
{
	std::string error;

	ReplayFixtureExecutionState state;
	state.life = fixture.initialState.life;
	state.lifeMaximum = fixture.initialState.life;
	state.mana = fixture.initialState.mana;
	state.manaMaximum = fixture.initialState.manaMaximum;
	state.abilitySpellId = fixture.initialState.abilitySpellId;
	state.memorizedSpells = fixture.initialState.memorizedSpells;
	state.spellStatusEffectId = fixture.initialState.statusEffectId;
	state.spellStatusDuration = fixture.initialState.statusDuration;
	state.spellStatusMagnitude = fixture.initialState.statusMagnitude;

	ReplayFixtureExecutionResult result;
	ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
	ASSERT_EQ(result.transitions.size(), 2U);
	EXPECT_TRUE(result.transitions[0].accepted);
	EXPECT_TRUE(result.transitions[1].accepted);
	EXPECT_EQ(state.positionX, 1);
	EXPECT_TRUE(state.statusEffects.empty());
}

TEST(ReplayFixture, RejectsMalformedJson)
{
	ReplayFixture fixture;
	std::string error;

	EXPECT_FALSE(ParseReplayFixture(R"({ "format_version": 1, "commands": [ })", fixture, error));
	EXPECT_FALSE(error.empty());
}

std::vector<std::string_view> SplitReplayManifestField(std::string_view field, char separator)
{
	std::vector<std::string_view> parts;
	size_t next;
	while ((next = field.find(separator)) != std::string_view::npos) {
		parts.push_back(field.substr(0, next));
		field.remove_prefix(next + 1);
	}
	parts.push_back(field);
	return parts;
}

void RunNativeReplayChecks(const std::filesystem::path &path, std::string_view checks, std::set<std::string_view> &usedChecks)
{
	std::ifstream file(path);
	ASSERT_TRUE(file.good()) << path;
	const std::string json((std::istreambuf_iterator<char>(file)), std::istreambuf_iterator<char>());
	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(json, fixture, error)) << error;

	for (const auto check : SplitReplayManifestField(checks, ';')) {
		SCOPED_TRACE(std::string(check));
		const auto fields = SplitReplayManifestField(check, '|');
		const auto it = ReplayChecks().find(fields.front());
		if (it == ReplayChecks().end()) {
			ADD_FAILURE() << "Unknown native replay check '" << fields.front() << "'.";
			continue;
		}

		usedChecks.insert(it->first);
		it->second({ fixture, json }, fields);
	}
}

TEST(ReplayFixture, RunsNativeExpectationsForEveryFixture)
{
	const std::filesystem::path directory("test/fixtures/replay");
	std::ifstream manifest("test/fixtures/replay-manifest.tsv", std::ios::binary);
	ASSERT_TRUE(manifest.good());
	std::string line;
	ASSERT_TRUE(std::getline(manifest, line));
	if (line.ends_with('\r'))
		line.pop_back();
	ASSERT_EQ(line, "fixture\tnative\tmanaged");
	ASSERT_TRUE(std::filesystem::is_directory(directory));

	std::set<std::string> fixtures;
	for (const auto &entry : std::filesystem::recursive_directory_iterator(directory)) {
		if (entry.is_regular_file() && entry.path().extension() == ".json")
			fixtures.insert(entry.path().lexically_relative(directory).generic_string());
	}

	std::set<std::string_view> usedChecks;
	while (std::getline(manifest, line)) {
		if (line.ends_with('\r'))
			line.pop_back();
		const auto fields = SplitReplayManifestField(line, '\t');
		if (fields.size() != 3 || std::any_of(fields.begin(), fields.end(), [](std::string_view field) { return field.empty(); })) {
			ADD_FAILURE() << "Invalid replay manifest row '" << line << "'.";
			continue;
		}
		const std::string path(fields[0]);
		SCOPED_TRACE(path);
		if (fixtures.erase(path) != 1) {
			ADD_FAILURE() << "Missing or repeated replay fixture.";
			continue;
		}
		RunNativeReplayChecks(directory / path, fields[1], usedChecks);
	}
	EXPECT_TRUE(manifest.eof());
	for (const auto &path : fixtures)
		ADD_FAILURE() << "Unregistered replay fixture '" << path << "'.";
	for (const auto &[name, check] : ReplayChecks()) {
		if (!usedChecks.contains(name))
			ADD_FAILURE() << "Unregistered native replay check '" << name << "'.";
	}
}

} // namespace
} // namespace devilution
