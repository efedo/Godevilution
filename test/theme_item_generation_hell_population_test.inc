// Archive-free L4 population on authored synthetic TIL/SOL; every gameplay phase calls production native code.
TEST_F(ThemeRoomGenerationTest, CaptureHellPopulation)
{
    const char *directory = std::getenv("GODEVILUTION_HELL_POPULATION_ORACLE_DIRECTORY");
    if (directory == nullptr || !*directory) GTEST_SKIP() << "Select the Hell population output directory.";
    const auto root = std::filesystem::weakly_canonical(directory);
    ASSERT_TRUE(std::filesystem::is_directory(root));
    ASSERT_TRUE(std::filesystem::is_empty(root));
    NativeComposedPopulationGuard composedGuard;
    NativeLevelReadyGuard readyGuard;
    ScopedMissileDataForTest missileData;
    LoadMissileData();
    LoadLevelGenerationData();
    RegisterObjectBehaviors();
    HeadlessMode = true;
    gbIsSpawn = false; gbIsHellfire = false; gbIsHellfireSaveGame = false;
    sgGameInitInfo.nDifficulty = DIFF_NORMAL;
    sgGameInitInfo.fullQuests = 1;
    for (Quest &quest : Quests) quest._qactive = QUEST_NOTAVAIL;
    const auto oldPrefPath = paths::PrefPath();
    struct PrefGuard { std::string old; ~PrefGuard() { paths::SetPrefPath(old); LoadModArchives({}); } } prefGuard { oldPrefPath };
    const auto fixtures = std::filesystem::path(__FILE__).parent_path() / "fixtures";
    paths::SetPrefPath(fixtures.generic_string() + "/"); LoadModArchives({});
    megaTiles() = std::make_unique<MegaTile[]>(137);
    for (int id = 1; id <= 137; ++id) {
        uint16_t p[4];
        for (int q = 0; q < 4; ++q) {
            p[q] = id == 30 ? 9 : 10;
            if (id == 34 && q == 0) p[q] = 82;
            if (id == 43 && q == 0) p[q] = 119;
            if (id == 132 && q == 0) p[q] = 421;
        }
        megaTiles()[id - 1] = { p[0], p[1], p[2], p[3] };
    }
    std::fill_n(tileProperties(), MAXTILES, TileProperties::None);
    tileProperties()[9] = TileProperties::Solid | TileProperties::BlockLight | TileProperties::BlockMissile;
    std::ofstream stream(root / "native-hell-population.json", std::ios::binary | std::ios::trunc);
    ASSERT_TRUE(stream.good());
    int cases = 0;
    {
        JsonObject document(stream);
        document.String("format", "godevilution-hell-population");
        document.Number("version", 1);
        document.Key("cases"); stream << '[';
        const uint32_t fixtureSeeds[] = { 71U, 47U, 259U, 741281013U };
        for (bool multiplayer : { false, true }) for (int depth = 13; depth <= 16; ++depth) {
            for (uint32_t seed : { 1U, 2U, 2588U, fixtureSeeds[depth - 13] }) {
                gbIsMultiplayer = multiplayer; Quests[Q_BETRAYER]._qlevel = 15;
                currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(depth), .type = DTYPE_HELL });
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
                CreateL4Dungeon(seed, ENTRY_MAIN); Make_SetPC(setPiece());
                InitL4Triggers();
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
                // Real SetupAllItems/GetGold: Hell's one-eighth bonus must keep both its value and RNG position.
                Item gold {};
                SetupAllItems(*MyPlayer, gold, IDI_GOLD, seed, 2 * depth, 1, false, false);
                row.Number("goldRandomState", GetLCGEngineState()); row.Key("gold"); WriteItem(stream, gold);
                row.Key("shrines"); stream << '['; bool firstShrine = true;
                for (uint32_t shrineSeed : { 0U, 1U, 4U, 71U, 2588U, UINT32_MAX }) {
                    // OperateCauldron selects before OperateShrine's interaction guard: a consumed object
                    // observes the real selection/RNG without applying an effect or mutating the player.
                    Object cauldron {}; cauldron._otype = OBJ_CAULDRON; cauldron._oRndSeed = shrineSeed;
                    cauldron.selectionRegion = SelectionRegion::None;
                    OperateObject(*MyPlayer, cauldron);
                    if (!firstShrine) stream << ','; firstShrine = false;
                    stream << '[' << shrineSeed << ',' << cauldron._oVar1 << ',' << GetLCGEngineState() << ']';
                }
                stream << ']';

            }
        }
        stream << ']'; document.Number("caseCount", cases);
    }
    stream.flush(); ASSERT_TRUE(stream.good()); ASSERT_EQ(cases, 32);
}
