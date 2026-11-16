// Archive-free L3 population on authored synthetic TIL/SOL; every gameplay phase calls production native code.
TEST_F(ThemeRoomGenerationTest, CaptureCavesPopulation)
{
    const char *directory = std::getenv("GODEVILUTION_CAVES_POPULATION_ORACLE_DIRECTORY");
    if (directory == nullptr || !*directory) GTEST_SKIP() << "Select the Caves population output directory.";
    const auto root = std::filesystem::weakly_canonical(directory);
    ASSERT_TRUE(std::filesystem::is_directory(root));
    ASSERT_TRUE(std::filesystem::is_empty(root));
    NativeComposedPopulationGuard composedGuard;
    NativeLevelReadyGuard readyGuard;
    ScopedMissileDataForTest missileData;
    LoadMissileData();
    LoadLevelGenerationData();
    HeadlessMode = true;
    gbIsSpawn = false; gbIsHellfire = false; gbIsHellfireSaveGame = false;
    sgGameInitInfo.nDifficulty = DIFF_NORMAL;
    sgGameInitInfo.fullQuests = 1;
    for (Quest &quest : Quests) quest._qactive = QUEST_NOTAVAIL;
    megaTiles() = std::make_unique<MegaTile[]>(156);
    for (int id = 1; id <= 156; ++id) {
        uint16_t p[4];
        for (int q = 0; q < 4; ++q) {
            p[q] = id == 8 ? 9 : 10;
            if (id == 25 && q == 0) p[q] = 55;
            if (id == 48 && q == 1) p[q] = 170;
            if (id == 46 && q == 1) p[q] = 167;
            if (id == 153 && q == 1) p[q] = 548;
            if (id == 146 && q == 0) p[q] = 530;
            if (id == 147 && q == 0) p[q] = 533;
        }
        megaTiles()[id - 1] = { p[0], p[1], p[2], p[3] };
    }
    std::fill_n(tileProperties(), MAXTILES, TileProperties::None);
    tileProperties()[9] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile | TileProperties::Trap;
    tileProperties()[530] = tileProperties()[533] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile;
    tileProperties()[55] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile;
    tileProperties()[170] = TileProperties::BlockMissile;
    tileProperties()[481] = tileProperties()[487] = TileProperties::Solid;
    std::ofstream stream(root / "native-caves-population.json", std::ios::binary | std::ios::trunc);
    ASSERT_TRUE(stream.good());
    int cases = 0;
    {
        JsonObject document(stream);
        document.String("format", "godevilution-caves-population");
        document.Number("version", 1);
        document.Key("cases"); stream << '[';
        const uint32_t fixtureSeeds[] = { 262005438U, 1630062353U, 384626536U, 2104541047U };
        for (bool multiplayer : { false, true }) for (int depth = 9; depth <= 12; ++depth) {
            for (uint32_t seed : { 1U, 2U, 2588U, fixtureSeeds[depth - 9] }) {
                gbIsMultiplayer = multiplayer;
                currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(depth), .type = DTYPE_CAVES });
                LevelSeeds[depth] = std::nullopt; DungeonSeeds[depth] = seed; DungeonSeeds[16] = 0x13579BDF;
                RestoreThemeRoomGlobalsForTesting({}); armorFlag() = true; weaponFlag() = true;
                for (Tile &tile : tiles()) { tile = {}; tile.setLight(15); tile.setPreLight(0); }
                CurrentLightManager.Init();
                std::fill(std::begin(CurrentLightManager.lights_), std::end(CurrentLightManager.lights_), Light {});
                for (unsigned slot = 0; slot < MaxMonsters; ++slot) { ActiveMonsters[slot] = slot; Monsters[slot] = {}; }
                InitializeItemPool(); ItemPoolAdapter::ResetLegacyItemPools();
                for (int slot = 0; slot <= MAXITEMS; ++slot) Items[slot] = {};
                ClearUniqueItemFlags();
                SetRndSeed(seed); InitLevelMonsters();
                DRLG_InitTrans();
                CreateL3Dungeon(seed, ENTRY_MAIN);
                InitL3Triggers();
                Freeupstairs();
                MyPlayer->plractive = true; MyPlayer->plrlevel = static_cast<uint8_t>(depth);
                MyPlayer->plrIsOnSetLevel = false; MyPlayer->_pLvlChanging = true;
                MyPlayer->position.tile = viewPosition(); MyPlayer->position.future = { 30, 31 };
                MyPlayer->position.old = viewPosition(); MyPlayer->position.last = viewPosition();
                MyPlayer->life = { 11776, 11776, 11776, 11776, 100 };
                MyPlayer->mana = {}; MyPlayer->mana.maximumBase = 1664;
                MyPlayer->pLvlLoad = 1; MyPlayer->_pLightRad = 10;
                SetRndSeed(seed); ASSERT_TRUE(GetLevelMTypes().has_value()); InitThemes();
                if (cases++ != 0) stream << ',';
                JsonObject row(stream);
                row.Number("depth", depth); row.Number("seed", seed); row.Boolean("multiplayer", multiplayer);
                row.Number("themeRandomState", GetLCGEngineState());
                row.Key("themes"); stream << '[';
                for (int t = 0; t < numThemes(); ++t) { if (t) stream << ',';
                    stream << '[' << static_cast<int>(themes[t].ttype) << ',' << static_cast<int>(themes[t].ttval) << ']'; }
                stream << ']';
                MyPlayer->lightId = CurrentLightManager.AddLight(viewPosition(), 10);
                ASSERT_EQ(MyPlayer->lightId, 0);
                // InitPlayer moves the allocated player light before the population reseed.
                CurrentLightManager.ChangeLightXY(MyPlayer->lightId, viewPosition());
                CurrentLightManager.ChangeLightRadius(MyPlayer->lightId, 10);
                SetRndSeed(seed); HoldThemeRooms(); InitGolems(); InitObjects();
                row.Key("afterObjects"); WriteRoomWorld(stream);
                ASSERT_TRUE(InitMonsters().has_value());
                row.Key("afterMonsters"); WriteRoomWorld(stream);
                InitItems(); row.Key("afterItems"); WriteRoomWorld(stream);
                CreateThemeRooms(); row.Key("expected"); WriteRoomWorld(stream);
                // Caves AddChestTraps' third choice. Actual native AddNova and ProcessNovaCommon, no fixture model.
                row.Key("nova");
                {
                    JsonObject novaRow(stream);
                    Missiles.clear(); SetRndSeed(seed);
                    Missile *nova = AddMissile({ 50, 50 }, { 51, 51 }, Direction::South, MissileID::Nova, TARGET_PLAYERS, -1, 0, 0, nullptr, SfxID::None);
                    ASSERT_NE(nova, nullptr);
                    novaRow.Number("damage", nova->_midam);
                    novaRow.Number("createdRandomState", GetLCGEngineState());
                    GetMissileData(MissileID::Nova).processFn(*nova);
                    novaRow.Number("processedRandomState", GetLCGEngineState());
                    novaRow.Key("balls"); stream << '[';
                    bool firstBall = true;
                    for (const Missile &ball : Missiles) {
                        if (ball._mitype != MissileID::NovaBall) continue;
                        if (!firstBall) stream << ','; firstBall = false;
                        stream << '[' << ball.position.velocity.deltaX << ',' << ball.position.velocity.deltaY
                            << ',' << ball._miAnimFrame - 1 << ',' << ball.duration << ']';
                    }
                    stream << ']'; Missiles.clear();
                }
            }
        }
        stream << ']'; document.Number("caseCount", cases);
    }
    stream.flush(); ASSERT_TRUE(stream.good()); ASSERT_EQ(cases, 32);
}
