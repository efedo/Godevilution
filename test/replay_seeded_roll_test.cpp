#include <fstream>
#include <iterator>
#include <string>

#include <gtest/gtest.h>

#include "game/replay/replay_fixture.hpp"

namespace devilution {
namespace {

TEST(ReplaySeededRoll, FormatTwoConsumesNativeHitBeforeDamage)
{
	std::ifstream stream("test/fixtures/replay/gameplay-class-physical-damage-warrior.json", std::ios::binary);
	ASSERT_TRUE(stream.is_open());
	const std::string json { std::istreambuf_iterator<char>(stream), std::istreambuf_iterator<char>() };
	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(json, fixture, error)) << error;
	fixture.contentManifest.id.clear();
	fixture.rngSeed = 2588;
	fixture.initialState.combatTargetArmorClass = 41;

	for (const bool ranged : { false, true }) {
		SCOPED_TRACE(ranged ? "bow" : "melee");
		fixture.initialState.equipment.front().itemType = ranged ? 3 : 1;
		for (const uint32_t version : { 1U, 2U }) {
			SCOPED_TRACE(version);
			fixture.formatVersion = version;
			ReplayFixtureExecutionState state;
			state.attributes = { 30, 30, 10, 10, 20, 20, 25, 25 };
			state.characterLevel = 10;
			state.life = state.lifeMaximum = 40;
			state.mana = state.manaMaximum = 10;
			ReplayFixtureExecutionResult result;
			ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
			ASSERT_EQ(result.transitions.size(), 1U);
			EXPECT_TRUE(result.transitions.front().accepted);
			// Recorded hit 48 vs 49%; native hit 65 vs 49%.
			const uint32_t nativeRandomState = ranged ? 2588U : 2901319629U;
			const uint32_t expectedRandomState = version == 1 ? 2099874674U : nativeRandomState;
			EXPECT_EQ(state.randomState, expectedRandomState);
			if (ranged) {
				ASSERT_EQ(state.projectiles.size(), 1U);
				EXPECT_EQ(state.projectiles.front().damage, version == 1 ? 7 : 0);
			} else {
				EXPECT_EQ(state.combatTargetHitPoints, version == 1 ? 93 : 100);
			}
		}
	}
}

TEST(ReplaySeededRoll, FormatTwoResolvesWeaponArrowAtContactOnly)
{
	std::ifstream stream("test/fixtures/replay/gameplay-class-physical-damage-warrior.json", std::ios::binary);
	ASSERT_TRUE(stream.is_open());
	const std::string json { std::istreambuf_iterator<char>(stream), std::istreambuf_iterator<char>() };
	ReplayFixture fixture;
	std::string error;
	ASSERT_TRUE(ParseReplayFixture(json, fixture, error)) << error;
	fixture.formatVersion = 2;
	fixture.rngSeed = 2588;
	fixture.initialState.equipment.front().itemType = 3;
	fixture.initialState.combatTargetArmorClass = 41;
	fixture.initialState.combatTargetPositionX = 3;
	fixture.initialState.combatTargetFuturePositionX = 3;
	fixture.checkpoints = { { 1, "timeline-only" }, { 4, "timeline-only" } };
	for (const bool wall : { false, true }) {
		SCOPED_TRACE(wall ? "wall" : "contact");
		fixture.initialState.objectEntityId = wall ? 20 : 0;
		fixture.initialState.objectPositionX = 2;
		fixture.initialState.objectPositionY = 0;
		ReplayFixtureExecutionState state;
		state.attributes = { 30, 30, 10, 10, 20, 20, 25, 25 };
		state.characterLevel = 10;
		state.life = state.lifeMaximum = 40;
		state.mana = state.manaMaximum = 10;
		ReplayFixtureExecutionResult result;
		ASSERT_TRUE(ExecuteReplayFixture(fixture, state, result, error)) << error;
		EXPECT_TRUE(result.transitions.front().accepted);
		EXPECT_TRUE(state.projectiles.empty());
		EXPECT_EQ(100, state.combatTargetHitPoints);
		EXPECT_EQ(wall ? 2588U : 2901319629U, state.randomState);
	}
}

} // namespace
} // namespace devilution
