TEST_F(ThemeRoomGenerationTest, CaptureMonsterRuntimeMetadata)
{
	const char *directory = std::getenv("GODEVILUTION_CATHEDRAL_MONSTER_RUNTIME_ORACLE_DIRECTORY");
	if (directory == nullptr || !*directory) GTEST_SKIP() << "Select a separate private runtime metadata directory.";
	const auto root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root));
	ASSERT_TRUE(std::filesystem::is_empty(root)) << "Never overwrite retained native evidence.";
	ASSERT_EQ(MonstersData.size(), 138U);
	ASSERT_EQ(UniqueMonstersData.size(), 100U);
	std::ofstream table(root / "cathedral_population_monster_runtime.tsv", std::ios::binary);
	ASSERT_TRUE(table.good());
	table << "native_monster_id\tstable_symbol\tname\tlevel\tto_hit\tanim_frame_num\tto_hit_special\tanim_frame_num_special\tmonster_class\tselection_region\ttreasure\texperience\tresistance_hell\r\n";
	for (size_t i = 0; i < MonstersData.size(); ++i) {
		const auto &data = MonstersData[i];
		ASSERT_EQ(data.name.find_first_of("\t\r\n"), std::string::npos);
		table << i << "\tNativeMonster_" << std::setfill('0') << std::setw(3) << i << '\t' << data.name
		      << '\t' << static_cast<int>(data.level) << '\t' << static_cast<int>(data.toHit)
		      << '\t' << static_cast<int>(data.animFrameNum) << '\t' << static_cast<int>(data.toHitSpecial)
		      << '\t' << static_cast<int>(data.animFrameNumSpecial) << '\t' << static_cast<int>(data.monsterClass)
		      << '\t' << static_cast<int>(data.selectionRegion) << '\t' << data.treasure
		      << '\t' << data.exp << '\t' << static_cast<int>(data.resistanceHell) << "\r\n";
	}
	table.flush();
	ASSERT_TRUE(table.good());
	table.close();
	std::ofstream stream(root / "native-monster-runtime.json", std::ios::binary);
	ASSERT_TRUE(stream.good());
	int count = 0;
	{
		JsonObject document(stream);
		document.String("format", "godevilution-cathedral-monster-runtime");
		document.Number("version", 1);
		document.Key("cases");
		stream << '[';
		auto capture = [&](int nativeId, int uniqueId, _difficulty difficulty, bool golem, bool berserk) {
			LevelBestiary.types[0].type = static_cast<_monster_id>(nativeId);
			Monster monster {};
			monster.levelType = 0;
			monster.uniqueType = uniqueId < 0 ? UniqueMonsterType::None : static_cast<UniqueMonsterType>(uniqueId);
			monster.flags = (golem ? MFLAG_GOLEM : 0) | (berserk ? MFLAG_BERSERK : 0);
			monster.golemToHit = UINT16_MAX;
			if (count++ != 0) stream << ',';
			JsonObject row(stream);
			row.Number("nativeId", nativeId);
			row.Number("uniqueId", uniqueId);
			row.Number("difficulty", difficulty);
			row.Boolean("playerMinion", monster.isPlayerMinion());
			row.Number("golemToHit", monster.golemToHit);
			row.Number("uniqueDungeonLevel", uniqueId < 0 ? 0 : UniqueMonstersData[uniqueId].mlevel);
			row.Number("uniqueCustomToHit", uniqueId < 0 ? 0 : UniqueMonstersData[uniqueId].customToHit);
			row.Number("level", monster.level(difficulty));
			row.Number("experience", monster.exp(difficulty));
			row.Number("toHit", monster.toHit(difficulty));
			row.Number("toHitSpecial", monster.toHitSpecial(difficulty));
		};
		for (int i = 0; i < 138; ++i)
			for (auto difficulty : { DIFF_NORMAL, DIFF_NIGHTMARE, DIFF_HELL })
				capture(i, -1, difficulty, false, false);
		for (int i = 0; i < 100; ++i)
			for (auto difficulty : { DIFF_NORMAL, DIFF_NIGHTMARE, DIFF_HELL })
				capture(UniqueMonstersData[i].mtype, i, difficulty, false, false);
		for (auto difficulty : { DIFF_NORMAL, DIFF_NIGHTMARE, DIFF_HELL }) {
			capture(MT_GOLEM, -1, difficulty, true, false);
			capture(MT_GOLEM, -1, difficulty, true, true);
		}
		stream << ']';
		document.Number("caseCount", count);
		document.Key("uniqueBaseTypes");
		WriteArray(stream, UniqueMonstersData, [&](const auto &unique) { stream << static_cast<int>(unique.mtype); });
	}
	stream.flush();
	ASSERT_TRUE(stream.good());
	stream.close();
	EXPECT_EQ(count, 720);
}

/** A CLX list of one-pixel sprites, enough for code that reads monster sprites without drawing them. */
std::unique_ptr<uint8_t[]> MakePlaceholderClxList(uint32_t spriteCount, uint16_t extent = 1)
{
	constexpr uint32_t SpriteHeaderSize = 6;
	constexpr uint32_t SpriteSize = SpriteHeaderSize + 1;
	const uint32_t tableSize = 4 + 4 * (spriteCount + 1);
	const uint32_t dataSize = tableSize + SpriteSize * spriteCount;
	auto data = std::make_unique<uint8_t[]>(dataSize);
	std::fill_n(data.get(), dataSize, 0);
	WriteLE32(data.get(), spriteCount);
	for (uint32_t index = 0; index <= spriteCount; ++index)
		WriteLE32(&data[4 + index * 4], tableSize + index * SpriteSize);
	for (uint32_t index = 0; index < spriteCount; ++index) {
		const uint32_t offset = tableSize + index * SpriteSize;
		WriteLE16(&data[offset], SpriteHeaderSize);
		WriteLE16(&data[offset + 2], extent);
		WriteLE16(&data[offset + 4], extent);
		data[offset + SpriteHeaderSize] = 1;
	}
	return data;
}

/** One prepared L5-L8 actor of a native type, free-running against a passive Warrior. */
struct CatacombsAiLane {
	const char *name;
	int depth;
	_monster_id type;
	int x = 50;
	int uniqueId = -1;
	int doorType = -1;
	bool unseen = false;
	int wallX = -1;
	bool blockedStart = false;
	int markerCase = 0; // 1 dying monster, 2 dead player, 3 leashed member.
	uint32_t seed = 2588;
	bool petrifiedMemory = false;
};

/**
 * Free-running native AI for prepared L5-L8 actors. One actor per lane approaches a
 * stationary, durable level-1 Warrior; every tick records the actor, the Warrior's life
 * and the shared RNG after ProcessMonsters and ProcessMissiles, and with recordMissiles
 * every live missile. Ordinary lanes keep every tile visible; door and blocked-start lanes run native vision.
 */
template <size_t LaneCount, typename PrepareActor>
void CaptureNativeCatacombsAiLanes(PrepareActor prepareActor, const std::filesystem::path &root, const char *fileName,
    const char *format, const char *policy, const std::array<CatacombsAiLane, LaneCount> &lanes, bool recordMissiles,
    const std::function<void(const CatacombsAiLane &, Monster &, int)> &beforeTick = {}, int tickCount = 300)
{
	struct ExecutionGuard {
		bool sound = gbSndInited, headless = HeadlessMode, missilePreFlag = MissilePreFlag;
		uint32_t random = GetLCGEngineState();
		std::list<Missile> savedMissiles = std::move(Missiles);
		ScopedMissileDataForTest missileData;
		~ExecutionGuard()
		{
			Missiles = std::move(savedMissiles);
			MissilePreFlag = missilePreFlag;
			gbSndInited = sound;
			HeadlessMode = headless;
			SetRndSeed(random);
		}
	} guard;
	HeadlessMode = true;
	gbSndInited = false;
	LoadPlayerDataFiles();
	LoadMissileData();

	constexpr int DurableLife = 2000 << 6;
	const std::unique_ptr<uint8_t[]> placeholderSprites = MakePlaceholderClxList(32);
	std::ofstream stream(root / fileName, std::ios::binary | std::ios::trunc);
	ASSERT_TRUE(stream.good());
	{
		JsonObject document(stream);
		document.String("format", format);
		document.Number("version", 1);
		document.String("policy", policy);
		document.Number("caseCount", lanes.size());
		document.Number("tickCount", tickCount);
		document.Key("cases");
		stream << '[';
		bool firstCase = true;
		for (const CatacombsAiLane &lane : lanes) {
			Monster *actor = prepareActor(lane);
			ASSERT_NE(actor, nullptr) << lane.name;
			for (AnimStruct &anim : const_cast<CMonster &>(actor->type()).anims) {
				if (!anim.sprites) anim.sprites = ClxSpriteListOrSheet { placeholderSprites.get(), 0 };
			}
			actor->packSize = 0; // AddMonster keeps the reused slot's pack size; this actor leads no pack.
			actor->var1 = actor->var2 = actor->var3 = 0; // ClrAllMonsters/ClearMVars state of a freshly loaded level.
			actor->position.temp = { 0, 0 };
			// An open, fully visible arena keeps the actor awake wherever it moves.
			for (Tile &tile : tiles()) tile.addFlags(DungeonFlag::Visible);
			Missiles.clear();
			MissilePreFlag = false;
			MyPlayer->life = { DurableLife, DurableLife, DurableLife, DurableLife, 100 };
			MyPlayer->pLvlLoad = 0; // Live play: monster sound effects draw their variant.
			SetRndSeed(lane.seed);
			if (!firstCase) stream << ',';
			firstCase = false;
			JsonObject row(stream);
			row.String("name", lane.name);
			row.Number("depth", lane.depth);
			if (lane.wallX >= 0) row.Number("wallX", lane.wallX);
			if (lane.blockedStart) row.Boolean("blockedStart", true);
			if (lane.petrifiedMemory) row.Boolean("petrifiedMemory", true);
			if (lane.markerCase != 0) row.Number("markerCase", lane.markerCase);
			row.Number("nativeType", lane.type);
			const MonsterData &data = actor->data();
			row.Key("monsterData");
			{
				JsonObject json(stream);
				json.String("name", data.name);
				json.Number("level", data.level);
				json.Number("ai", data.ai);
				json.Number("intelligence", data.intelligence);
				json.Number("abilityFlags", data.abilityFlags);
				json.Number("toHit", data.toHit);
				json.Number("animFrameNum", data.animFrameNum);
				json.Number("toHitSpecial", data.toHitSpecial);
				json.Number("animFrameNumSpecial", data.animFrameNumSpecial);
				json.Number("minDamage", data.minDamage);
				json.Number("maxDamage", data.maxDamage);
				json.Number("minDamageSpecial", data.minDamageSpecial);
				json.Number("maxDamageSpecial", data.maxDamageSpecial);
				json.Number("armorClass", data.armorClass);
				json.Number("monsterClass", data.monsterClass);
				json.Number("resistance", data.resistance);
				json.Number("resistanceHell", data.resistanceHell);
				json.Number("selectionRegion", data.selectionRegion);
				json.Number("treasure", data.treasure);
				json.Number("exp", data.exp);
				json.Number("width", data.width);
				json.Boolean("hasSpecial", data.hasSpecial);
				json.Key("frames");
				stream << '[';
				for (size_t index = 0; index < 6; ++index) stream << (index != 0 ? "," : "") << static_cast<int>(data.frames[index]);
				stream << ']';
				json.Key("rates");
				stream << '[';
				for (size_t index = 0; index < 6; ++index) stream << (index != 0 ? "," : "") << static_cast<int>(data.rate[index]);
				stream << ']';
			}
			if (lane.uniqueId >= 0) {
				const auto &unique = UniqueMonstersData[lane.uniqueId];
				row.Key("uniqueData");
				JsonObject json(stream);
				json.Number("id", lane.uniqueId);
				json.Number("level", unique.mlevel);
				json.Number("maxHp", unique.mmaxhp);
				json.Number("ai", unique.mAi);
				json.Number("intelligence", unique.mint);
				json.Number("minDamage", unique.mMinDamage);
				json.Number("maxDamage", unique.mMaxDamage);
				json.Number("resistance", unique.mMagicRes);
				json.Number("monsterPack", unique.monsterPack);
				json.Number("customToHit", unique.customToHit);
				json.Number("customArmorClass", unique.customArmorClass);
				json.Number("talkMessage", unique.mtalkmsg);
			}
			row.Number("toHit", actor->toHit(sgGameInitInfo.nDifficulty));
			row.Number("toHitSpecial", actor->toHitSpecial(sgGameInitInfo.nDifficulty));
			row.Number("level", actor->level(sgGameInitInfo.nDifficulty));
			row.Key("initialActor");
			WriteRoomMonster(stream, static_cast<int>(actor->getId()), *actor);
			if (lane.doorType >= 0) {
				row.Key("initialDoors"); stream << '[';
				bool first = true;
				for (const Object &door : ObjectPoolAdapter::ActiveObjectsRange()) {
					if (!first) stream << ','; first = false;
					WriteRoomObject(stream, static_cast<int>(&door - &Objects[0]), door);
				}
				stream << ']';
			}
			if (lane.markerCase == 1 || lane.markerCase == 3) {
				const Point position = lane.markerCase == 3 ? Point { 47, 50 } : Point { 51, 50 };
				Monster *companion = FindMonsterAtPosition(position);
				ASSERT_NE(companion, nullptr);
				row.Key("initialCompanion");
				WriteRoomMonster(stream, static_cast<int>(companion->getId()), *companion);
			}
			row.Key("initialPlayer");
			WriteRangedPlayer(stream, *MyPlayer);
			row.Number("initialPlayerLife", MyPlayer->life.current);
			row.Number("playerArmor", MyPlayer->GetArmor());
			row.Number("playerBlockChance", MyPlayer->GetBlockChance());
			row.Number("playerGetHit", MyPlayer->_pIGetHit);
			row.Number("initialRandom", GetLCGEngineState());
			row.Key("ticks");
			stream << '[';
			for (int tick = 0; tick < (lane.petrifiedMemory ? 3 : tickCount); ++tick) {
				if (beforeTick) beforeTick(lane, *actor, tick);
				if (lane.doorType >= 0 || lane.blockedStart || lane.petrifiedMemory) {
					for (Tile &tile : tiles()) tile.removeFlags(DungeonFlag::Visible);
					CurrentLightManager.DoVision(MyPlayer->position.tile, 10, MAP_EXP_NONE, true);
				}
				ProcessMonsters();
				if (lane.doorType >= 0) ProcessObjects();
				ProcessMissiles();
				if (tick != 0) stream << ',';
				JsonObject state(stream);
				state.Number("random", GetLCGEngineState());
				if (lane.doorType >= 0) {
					state.Key("doors"); stream << '['; bool first = true;
					for (const Object &door : ObjectPoolAdapter::ActiveObjectsRange()) {
						if (!first) stream << ','; first = false;
						stream << '[' << static_cast<int>(door._oVar4) << ',' << static_cast<int>(door._oAnimFrame) << ',' << tileAt(door.position).piece()
							   << ',' << static_cast<int>(tileAt(door.position).special()) << ']';
					}
					stream << ']';
				}
				if (lane.markerCase != 0) {
					const Point probe = lane.markerCase == 3 ? Point { 47, 50 } : Point { 51, 50 };
					state.Key("probeMarker");
					stream << '[' << probe.x << ',' << probe.y << ',' << tileAt(probe).monster() << ',' << static_cast<int>(tileAt(probe).player()) << ']';
				}
				state.Number("playerLife", MyPlayer->life.current);
				state.Number("playerLifeMaximum", MyPlayer->life.maximum);
				state.Number("playerMode", MyPlayer->_pmode);
				state.Number("playerX", MyPlayer->position.tile.x);
				state.Number("playerY", MyPlayer->position.tile.y);
				state.Number("missileCount", Missiles.size());
				if (recordMissiles) {
					state.Key("missiles");
					stream << '[';
					bool firstMissile = true;
					for (const Missile &missile : Missiles) {
						if (!firstMissile) stream << ',';
						firstMissile = false;
						WriteRangedMissile(stream, missile);
					}
					stream << ']';
				}
				state.Key("actor");
				WriteRoomMonster(stream, static_cast<int>(actor->getId()), *actor);
			}
			stream << ']';
		}
		stream << ']';
	}
	ASSERT_TRUE(stream.good());
}

/**
 * Batch 2.4a: the L5-L8 melee families. The Bat swoop and Horned charge move the actor
 * through a missile; the Gargoyle starts beside the Warrior so it wakes from its perch.
 * The L11 Blood Claw lanes also exercise its wounded retreat/heal behavior.
 */
TEST_F(ThemeRoomGenerationTest, CaptureNativeCatacombsMeleeAi)
{
	const char *directory = std::getenv("GODEVILUTION_CATACOMBS_MELEE_AI_ORACLE_DIRECTORY");
	if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Set the explicit Catacombs melee AI oracle directory.";
	const std::filesystem::path root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root));
	ASSERT_TRUE(std::filesystem::is_empty(root)) << "Never overwrite retained native AI evidence.";
	const std::array<CatacombsAiLane, 29> lanes { {
		{ "zombie", 5, MT_YZOMBIE },
		{ "fallen", 5, MT_BFALLSP },
		{ "skeleton", 5, MT_XSKELAX },
		{ "scavenger", 6, MT_YSCAV },
		{ "sneak", 6, MT_STALKER },
		{ "goat-melee", 6, MT_BGOATMC },
		{ "fat", 6, MT_FAT },
		{ "bat", 5, MT_GLOOM },
		{ "blink", 5, MT_BLINK, 50, -1, -1, false, -1, true },
		{ "blink-retreat-miss", 5, MT_BLINK },
		{ "gargoyle", 6, MT_WINGED, 59 },
		{ "rhino", 7, MT_HORNED },
		{ "blood-claw", 11, MT_BLOODCLW, 59 },
		{ "blood-claw-wounded", 11, MT_BLOODCLW, 59 },
		// Explicit cross-family fixtures: the shared Gargoyle owner must not stop at L12.
		{ "shared-gargoyle-hell", 13, MT_BLOODCLW, 59 },
		{ "shared-gargoyle-hell-wounded", 13, MT_BLOODCLW, 59 },
		{ "gargoyle-unseen", 11, MT_BLOODCLW, 59 },
		{ "skeleton-unseen", 5, MT_XSKELAX, 59 },
		{ "goat-melee-unseen", 6, MT_BGOATMC, 59 },
		{ "rhino-unseen", 7, MT_HORNED, 59 },
		{ "fallen-unseen", 5, MT_BFALLSP, 59 },
		{ .name = "petrified-memory-39", .depth = 5, .type = static_cast<_monster_id>(39), .petrifiedMemory = true },
		{ .name = "petrified-memory-52", .depth = 5, .type = static_cast<_monster_id>(52), .petrifiedMemory = true },
		{ .name = "petrified-memory-76", .depth = 5, .type = static_cast<_monster_id>(76), .petrifiedMemory = true },
		{ .name = "petrified-memory-83", .depth = 5, .type = static_cast<_monster_id>(83), .petrifiedMemory = true },
		{ .name = "petrified-memory-85", .depth = 5, .type = static_cast<_monster_id>(85), .petrifiedMemory = true },
		{ .name = "petrified-memory-89", .depth = 5, .type = static_cast<_monster_id>(89), .petrifiedMemory = true },
		{ .name = "petrified-memory-93", .depth = 5, .type = static_cast<_monster_id>(93), .petrifiedMemory = true },
		{ .name = "petrified-memory-105", .depth = 5, .type = static_cast<_monster_id>(105), .petrifiedMemory = true },
	} };
	CaptureNativeCatacombsAiLanes(
	    [this](const CatacombsAiLane &lane) {
		    Monster *actor = PrepareCatacombsActor(lane.depth, lane.type, nullptr, lane.x);
		    if (lane.depth >= 9) currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(lane.depth), .type = lane.depth >= 13 ? DTYPE_HELL : DTYPE_CAVES });
		    if (actor != nullptr && std::string_view(lane.name).find("wounded") != std::string_view::npos) actor->hitPoints = actor->maxHitPoints / 3;
		    if (lane.blockedStart) {
			    // Isolate BatAi's idle/blocked-walk facing from the unrelated melee/retreat controller.
			    tileProperties()[1] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile;
			    for (int y = -1; y <= 1; ++y)
				    for (int x = -1; x <= 1; ++x)
					    if (x != 0 || y != 0) tileAt(actor->position.tile + Displacement { x, y }).setPiece(1);
		    }
		    return actor;
	    },
	    root, "native-catacombs-melee-ai.json", "godevilution-catacombs-melee-ai",
	    "prepared-original-diablo-catacombs-melee-ai-free-run", lanes, false,
	    [](const CatacombsAiLane &lane, Monster &actor, int tick) {
		    if (lane.petrifiedMemory) {
			    actor.mode = MonsterMode::Petrified;
			    const std::array<Point, 3> positions { { { 54, 50 }, { 54, 52 }, { 80, 80 } } };
			    tileAt(MyPlayer->position.tile).setPlayer(0);
			    MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = positions[tick];
			    tileAt(MyPlayer->position.tile).setPlayer(1);
			    return;
		    }
		    if (std::string_view { lane.name }.find("-unseen") == std::string_view::npos) return;
		    if (tick == 5 || tick == 10) {
			    tileAt(MyPlayer->position.tile).setPlayer(0);
			    const Point destination = tick == 5 ? Point { 60, 49 } : Point { 70, 70 };
			    MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = destination;
			    tileAt(destination).setPlayer(1);
		    }
		    if (tick == 10)
			    for (Tile &tile : tiles()) tile.removeFlags(DungeonFlag::Visible);
	    });
}

/**
 * Batch 2.4b: the L5-L8 ranged families (AiRanged, AiRangedAvoidance, SkeletonBowAi and
 * the Familiar's BatAi lightning), recording each tick's missiles as well.
 */
TEST_F(ThemeRoomGenerationTest, CaptureNativeCatacombsRangedAi)
{
	const char *directory = std::getenv("GODEVILUTION_CATACOMBS_RANGED_AI_ORACLE_DIRECTORY");
	if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Set the explicit Catacombs ranged AI oracle directory.";
	const std::filesystem::path root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root));
	ASSERT_TRUE(std::filesystem::is_empty(root)) << "Never overwrite retained native AI evidence.";
	const auto deathspit = std::find_if(UniqueMonstersData.begin(), UniqueMonstersData.end(),
	    [](const UniqueMonsterData &entry) { return entry.mName == "Deathspit"; });
	ASSERT_NE(deathspit, UniqueMonstersData.end());
	const std::array<CatacombsAiLane, 8> lanes { {
		{ "skeleton-archer", 5, MT_XSKELBW },
		{ "goat-archer", 6, MT_BGOATBW },
		{ "deathspit", 6, MT_NACID, 50, static_cast<int>(deathspit - UniqueMonstersData.begin()) },
		{ "acid", 7, MT_NACID },
		{ "poison-spitter", 8, MT_RACID },
		{ "magma", 8, MT_NMAGMA },
		{ "blood-stone", 8, MT_YMAGMA },
		{ "familiar", 7, MT_FAMILIAR },
	} };
	CaptureNativeCatacombsAiLanes(
	    [this](const CatacombsAiLane &lane) {
		    return PrepareCatacombsActor(lane.depth, lane.type,
		        lane.uniqueId < 0 ? nullptr : &UniqueMonstersData[lane.uniqueId], lane.x);
	    },
	    root, "native-catacombs-ranged-ai.json", "godevilution-catacombs-ranged-ai",
	    "prepared-original-diablo-catacombs-ranged-ai-free-run", lanes, true);
}


/** Caves family AI/missile lanes use the same archive-free arena and real ProcessMonsters/ProcessMissiles. */
TEST_F(ThemeRoomGenerationTest, CaptureNativeCavesAi)
{
	const char *directory = std::getenv("GODEVILUTION_CAVES_AI_ORACLE_DIRECTORY");
	if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Set the Caves AI oracle directory.";
	const std::filesystem::path root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root));
	ASSERT_TRUE(std::filesystem::is_empty(root));
	// MonstCheckDoors sends the ordinary door command, even in single-player. Supply the real local transport.
	const bool priorHeadless = HeadlessMode;
	struct LocalTransportGuard {
		bool headless;
		bool initialized = false;
		~LocalTransportGuard()
		{
			if (initialized) SNetDestroy();
			HeadlessMode = headless;
		}
	} transport { priorHeadless };
	HeadlessMode = true;
	ASSERT_TRUE(SNetInitializeProvider(SELCONN_LOOPBACK, nullptr));
	transport.initialized = true;
	int localPlayer = 0;
	GameData game = sgGameInitInfo;
	game.swapLE();
	ASSERT_TRUE(SNetCreateGame("native-caves-ai", "", reinterpret_cast<char *>(&game), sizeof(game), &localPlayer));
	const std::array<CatacombsAiLane, 32> lanes { {
		{ "storm", 9, MT_STORM }, { "red-storm", 10, MT_RSTORM },
		{ "storm-lord", 11, MT_STORML }, { "maelstrom", 12, MT_MAEL },
		{ "mega", 9, MT_MEGA }, { "guardian", 10, MT_GUARD },
		{ "vortex-lord", 11, MT_VTEXLRD }, { "balrog", 12, MT_BALROG },
		{ "snake", 9, MT_NSNAKE }, { "red-snake", 10, MT_RSNAKE },
		{ "black-snake", 11, MT_BSNAKE }, { "gold-snake", 12, MT_GSNAKE },
		{ "succubus", 12, MT_SUCCUBUS }, { "snow-witch", 12, MT_SNOWWICH },
		{ "hell-spawn", 12, MT_HLSPWN }, { "soul-burner", 12, MT_SOLBRNR },
		{ "black-knight", 12, MT_NBLACK },
		{ "mega-adjacent", 9, MT_MEGA, 59 }, { "snake-adjacent", 9, MT_NSNAKE, 59 },
		// Real unique AI overrides keep their base type's missile graphic and damage metadata.
		{ "blightfire", 9, MT_RGOATBW, 50, 47 }, { "doomgrin", 10, MT_REDDTH, 50, 56 },
		{ "madburner", 11, MT_FLAMLRD, 50, 57 }, { "bonesaw", 12, MT_LTCHDMN, 50, 58 },
		{ "festerskull", 12, MT_UDEDBLRG, 50, 71 },
		{ "storm-door-left", 9, MT_STORM, 50, -1, OBJ_L3LDOOR },
		{ "mega-door-right", 10, MT_MEGA, 50, -1, OBJ_L3RDOOR },
		{ "storm-door-unseen", 11, MT_STORM, 50, -1, OBJ_L3RDOOR, true },
		{ "magma-door-unseen", 12, MT_NMAGMA, 50, -1, OBJ_L3LDOOR, true },
		{ "storm-door-detour", 12, MT_STORM, 50, -1, OBJ_L3LDOOR, false, 52 },
		{ "storm-door-dying", 9, MT_STORM, 50, -1, OBJ_L3LDOOR, false, -1, false, 1, 1 },
		{ "storm-door-dead-player", 9, MT_STORM, 50, -1, OBJ_L3LDOOR, false, -1, false, 2 },
		{ "storm-door-leashed", 9, MT_STORM, 50, -1, OBJ_L3LDOOR, false, -1, false, 3 },
	} };
	CaptureNativeCatacombsAiLanes(
	    [this](const CatacombsAiLane &lane) {
		    Monster *actor = PrepareCatacombsActor(lane.depth, lane.type,
		        lane.uniqueId < 0 ? nullptr : &UniqueMonstersData[lane.uniqueId], lane.x);
		    currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(lane.depth), .type = DTYPE_CAVES });
		    // Real levels have missile-blocking boundaries; the open test arena must not let a controller leave the grid.
		    tileProperties()[1] = TileProperties::Solid | TileProperties::BlockMissile;
		    for (int i = 0; i < 112; ++i) {
			    tileAt(1, i).setPiece(1); tileAt(110, i).setPiece(1);
			    tileAt(i, 1).setPiece(1); tileAt(i, 110).setPiece(1);
		    }
			if (lane.doorType >= 0) {
				tileProperties()[530] = tileProperties()[533] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile;
				const Point doorPosition = lane.markerCase == 0 ? Point { 51, 50 } : Point { 50, 49 };
				tileAt(doorPosition).setPiece(lane.doorType == OBJ_L3LDOOR ? 530 : 533);
				tileAt(doorPosition).setSpecial(0);
				AddObject(static_cast<_object_id>(lane.doorType), doorPosition);
				if (!lane.unseen) actor->flags |= MFLAG_SEARCH;
				else {
					tileAt(MyPlayer->position.tile).setPlayer(0);
					MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = { 80, 80 };
					tileAt(MyPlayer->position.tile).setPlayer(1);
					actor->enemyPosition = actor->position.last = MyPlayer->position.tile;
				}
				if (lane.wallX >= 0) tileAt(lane.wallX, 50).setPiece(1);
			}
			if (lane.markerCase != 0) {
				tileAt(MyPlayer->position.tile).setPlayer(0);
				MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = { 58, 50 };
				tileAt(MyPlayer->position.tile).setPlayer(1);
				actor->enemyPosition = actor->position.last = MyPlayer->position.tile;
				actor->pathCount = 5; // Search on the first update, before death conversion can clear the marker.
				if (lane.markerCase == 2) {
					// Dead players leave the corpse flag, with no dPlayer marker.
					tileAt(51, 50).setPlayer(0);
					tileAt(51, 50).addFlags(DungeonFlag::DeadPlayer);
				} else {
					const Point position = lane.markerCase == 3 ? Point { 47, 50 } : Point { 51, 50 };
					Monster *companion = AddMonster(position, Direction::SouthEast, actor->levelType, true);
					if (companion == nullptr) return static_cast<Monster *>(nullptr);
					companion->activeForTicks = UINT8_MAX;
					companion->var1 = companion->var2 = companion->var3 = 0;
					if (lane.markerCase == 1) {
						companion->hitPoints = 0; companion->mode = MonsterMode::Death;
						companion->changeAnimationData(MonsterGraphic::Death);
						companion->animInfo.currentFrame = 0; companion->animInfo.tickCounterOfCurrentFrame = 0;
					} else {
						companion->mode = MonsterMode::Petrified; companion->packSize = 1;
						actor->leader = static_cast<uint8_t>(companion->getId()); actor->leaderRelation = LeaderRelation::Leashed;
					}
				}
			}
		    return actor;
	    }, root, "native-caves-ai.json", "godevilution-caves-ai",
	    "prepared-original-diablo-caves-ai-free-run", lanes, true);
}

/** 2.8e: Hell actors, real native uniques and Counselor goal/missile lanes, without loading an archive. */
TEST_F(ThemeRoomGenerationTest, CaptureNativeHellAi)
{
    const char *directory = std::getenv("GODEVILUTION_HELL_AI_ORACLE_DIRECTORY");
    if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Set the Hell AI oracle directory.";
    const std::filesystem::path root = std::filesystem::absolute(directory);
    ASSERT_TRUE(std::filesystem::is_directory(root));
    ASSERT_TRUE(std::filesystem::is_empty(root));
    const auto savedTransparency = visibleTransparencyRegions();
    const std::array<CatacombsAiLane, 57> lanes { {
		{ "xacid", 13, MT_XACID, 50, -1 },
		{ "storml", 13, MT_STORML, 50, -1 },
		{ "mael", 13, MT_MAEL, 50, -1 },
		{ "guard", 13, MT_GUARD, 50, -1 },
		{ "vtexlrd", 13, MT_VTEXLRD, 50, -1 },
		{ "balrog", 13, MT_BALROG, 50, -1 },
		{ "nsnake", 13, MT_NSNAKE, 50, -1 },
		{ "rsnake", 13, MT_RSNAKE, 50, -1 },
		{ "bsnake", 13, MT_BSNAKE, 50, -1 },
		{ "gsnake", 15, MT_GSNAKE, 50, -1 },
		{ "nblack", 13, MT_NBLACK, 50, -1 },
		{ "rtblack", 13, MT_RTBLACK, 50, -1 },
		{ "btblack", 14, MT_BTBLACK, 50, -1 },
		{ "rblack", 13, MT_RBLACK, 50, -1 },
		{ "succubus", 13, MT_SUCCUBUS, 50, -1 },
		{ "snowwich", 13, MT_SNOWWICH, 50, -1 },
		{ "hlspwn", 14, MT_HLSPWN, 50, -1 },
		{ "solbrnr", 15, MT_SOLBRNR, 50, -1 },
		{ "counslr", 13, MT_COUNSLR, 50, -1 },
		{ "magistr", 14, MT_MAGISTR, 50, -1 },
		{ "cabalist", 15, MT_CABALIST, 50, -1 },
		{ "advocate", 16, MT_ADVOCATE, 50, -1 },
		{ "unique-76", 14, MT_BSNAKE, 50, 76 },
		{ "unique-78", 13, MT_BALROG, 50, 78 },
		{ "unique-81", 13, MT_GSNAKE, 50, 81 },
		{ "unique-82", 13, MT_RTBLACK, 50, 82 },
		{ "unique-83", 13, MT_HOLOWONE, 50, 83 },
		{ "unique-84", 13, MT_MAEL, 50, 84 },
		{ "unique-85", 13, MT_PAINMSTR, 50, 85 },
		{ "unique-86", 13, MT_SNOWWICH, 50, 86 },
		{ "unique-87", 13, MT_VTEXLRD, 50, 87 },
		{ "unique-88", 14, MT_RTBLACK, 50, 88 },
		{ "unique-89", 14, MT_MAGISTR, 50, 89 },
		{ "unique-90", 14, MT_HLSPWN, 50, 90 },
		{ "unique-91", 14, MT_BTBLACK, 50, 91 },
		{ "unique-92", 16, MT_RBLACK, 50, 92 },
		{ "unique-93", 15, MT_CABALIST, 50, 93 },
		{ "unique-94", 15, MT_REALWEAV, 50, 94 },
		{ "unique-95", 15, MT_HLSPWN, 50, 95 },
		{ "unique-96", 16, MT_HLSPWN, 50, 96 },
		{ "unique-97", 16, MT_SOLBRNR, 50, 97 },
		{ "counselor-adjacent", 16, MT_COUNSLR, 59, -1 },
		{ "counselor-wounded", 16, MT_COUNSLR, 59, -1 },
		{ "counselor-blocked", 16, MT_COUNSLR, 50, -1 },
		{ "magistrate-adjacent", 16, MT_MAGISTR, 59, -1 },
		{ "magistrate-wounded", 16, MT_MAGISTR, 59, -1 },
		{ "magistrate-blocked", 16, MT_MAGISTR, 50, -1 },
		{ "cabalist-adjacent", 16, MT_CABALIST, 59, -1 },
		{ "cabalist-wounded", 16, MT_CABALIST, 59, -1 },
		{ "cabalist-blocked", 16, MT_CABALIST, 50, -1 },
		{ "advocate-adjacent", 16, MT_ADVOCATE, 59, -1 },
		{ "advocate-wounded", 16, MT_ADVOCATE, 59, -1 },
		{ "advocate-blocked", 16, MT_ADVOCATE, 50, -1 },
        { "counselor-unseen", 13, MT_COUNSLR, 59 },
        { "magistrate-unseen", 14, MT_MAGISTR, 59 },
        { "cabalist-unseen", 15, MT_CABALIST, 59 },
        { "advocate-unseen", 16, MT_ADVOCATE, 59 },
    } };
    CaptureNativeCatacombsAiLanes(
        [this](const CatacombsAiLane &lane) {
            Monster *actor = PrepareCatacombsActor(lane.depth, lane.type,
                lane.uniqueId < 0 ? nullptr : &UniqueMonstersData[lane.uniqueId], lane.x);
            currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(lane.depth), .type = DTYPE_HELL });
            visibleTransparencyRegions()[0] = true; // The open arena is fully visible, including Fireball's render correction.
            tileProperties()[1] = TileProperties::Solid | TileProperties::BlockMissile;
            for (int i = 0; i < 112; ++i) {
                tileAt(1, i).setPiece(1); tileAt(110, i).setPiece(1);
                tileAt(i, 1).setPiece(1); tileAt(i, 110).setPiece(1);
            }
            const std::string_view name { lane.name };
            if (name.find("unseen") != std::string_view::npos) actor->hitPoints = actor->maxHitPoints / 4;
            if (name.find("wounded") != std::string_view::npos) actor->hitPoints = actor->maxHitPoints / 4;
            if (name.find("blocked") != std::string_view::npos) tileAt(55, 50).setPiece(1);
            return actor;
        }, root, "native-hell-ai.json", "godevilution-hell-ai",
        "prepared-original-diablo-hell-ai-free-run", lanes, true,
        [](const CatacombsAiLane &lane, Monster &, int tick) {
            if (std::string_view { lane.name }.find("unseen") == std::string_view::npos) return;
            if (tick == 5 || tick == 10) {
                tileAt(MyPlayer->position.tile).setPlayer(0);
                const Point destination = tick == 5 ? Point { 60, 49 } : Point { 70, 70 };
                MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = destination;
                tileAt(destination).setPlayer(1);
            }
            if (tick == 10) {
                for (Tile &tile : tiles()) tile.removeFlags(DungeonFlag::Visible);
            }
        });
    visibleTransparencyRegions() = savedTransparency;
}

/** Force the first native Fallen rally and Horned charge, then record actual per-tick mode and RNG. */
TEST_F(ThemeRoomGenerationTest, CaptureNativeMonsterSoundVariants)
{
	const char *directory = std::getenv("GODEVILUTION_MONSTER_SOUND_VARIANT_ORACLE_DIRECTORY");
	if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Select an empty monster sound variant directory.";
	const auto root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root) && std::filesystem::is_empty(root));
	const std::array<CatacombsAiLane, 4> lanes { {
		{ "fallen-rally", 5, MT_BFALLSP, 56, -1, -1, false, -1, false, 0, 0 },
		{ "horned-charge", 7, MT_HORNED, 55, -1, -1, false, -1, false, 0, 5 },
		{ "horned-charge-flash", 7, MT_HORNED, 55, -1, -1, false, -1, false, 0, 5 },
		{ "magma-second-strike", 8, MT_NMAGMA, 59, -1, -1, false, -1, false, 0, 0 },
	} };
	CaptureNativeCatacombsAiLanes(
	    [this](const CatacombsAiLane &lane) { return PrepareCatacombsActor(lane.depth, lane.type, nullptr, lane.x); },
	    root, "native-monster-sound-variants.json", "godevilution-monster-sound-variants",
	    "prepared-original-diablo-live-rally-and-rhino-charge", lanes, true,
	    [](const CatacombsAiLane &lane, Monster &actor, int tick) {
		    if (tick != 0) return;
		    if (lane.type == MT_BFALLSP) {
			    actor.animInfo.currentFrame = actor.animInfo.numberOfFrames - 1;
			    actor.animInfo.tickCounterOfCurrentFrame = actor.animInfo.ticksPerFrame - 1;
		    } else if (lane.type == MT_NMAGMA) {
			    const auto &attack = actor.type().getAnimData(MonsterGraphic::Attack);
			    actor.mode = MonsterMode::MeleeAttack;
			    actor.animInfo.setNewAnimation(attack.spritesForDirection(actor.direction), attack.frames, attack.rate);
			    actor.animInfo.currentFrame = 2; // One frame before the main strike.
			    actor.animInfo.tickCounterOfCurrentFrame = 0;
		    } else if (std::string_view(lane.name) == "horned-charge-flash") {
			    // Start with an active Flash. Its damage area is beyond the charge lane.
			    const auto seed = GetLCGEngineState();
			    auto *flash = AddMissile({ 80, 80 }, { 80, 80 }, Direction::South, MissileID::FlashTop, TARGET_MONSTERS, *MyPlayer, 0, 0);
			    ASSERT_NE(flash, nullptr);
			    ProcessMissiles(); // Sets the native invincibility flag.
			    ASSERT_TRUE(MyPlayer->_pInvincible);
			    SetRndSeed(seed);
		    }
	    }, 12);
}
