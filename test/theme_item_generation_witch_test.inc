// Archive-free store reference using the same raw item and spell tables as item generation.
TEST_F(ThemeItemGenerationTest, CaptureNativeWitchStock)
{
    const char *directory = std::getenv("GODEVILUTION_WITCH_STOCK_ORACLE_DIRECTORY");
    if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Set the Witch stock oracle directory.";
    const std::filesystem::path root = std::filesystem::absolute(directory);
    ASSERT_TRUE(std::filesystem::is_directory(root));
    ASSERT_TRUE(std::filesystem::is_empty(root));
    struct StockGuard {
        decltype(CurrentStoreManager.witchItems()) &items = CurrentStoreManager.witchItems();
        std::remove_reference_t<decltype(items)> saved = items;
        ~StockGuard() { items = saved; }
    } stockGuard;
    std::ofstream stream(root / "native-witch-stock.json", std::ios::binary | std::ios::trunc);
    ASSERT_TRUE(stream.good());
    LoadPlayerDataFiles();
    ASSERT_GT(GetMaximumCharacterLevel(), 0);
    currentLevel().setId(LevelId { .levelNum = 0, .type = DTYPE_TOWN });
    MyPlayer->plrlevel = 0;
    int cases = 0;
    {
        JsonObject document(stream);
        document.String("format", "godevilution-native-witch-stock");
        document.Number("version", 1);
        document.Key("catalog"); WriteCatalog(stream);
        document.Key("cases"); stream << '[';
        for (bool multiplayer : { false, true }) {
            gbIsMultiplayer = multiplayer;
            for (int level : { 1, 6, 15, 30, 50 }) {
                MyPlayer->setCharacterLevel(static_cast<uint8_t>(level));
                for (int depth : { 0, 1, 4, 8, 12, 16 }) {
                    std::fill(std::begin(MyPlayer->_pLvlVisited), std::end(MyPlayer->_pLvlVisited), false);
                    MyPlayer->_pLvlVisited[depth] = true;
                    const int stockLevel = std::clamp((multiplayer ? level / 2 : depth) + 2, 6, 16);
                    for (uint32_t seed : { 0U, 1U, 2588U, 743271966U, 0x80000000U, UINT32_MAX }) {
                        SetRndSeed(seed);
                        SpawnWitch(stockLevel);
                        if (cases++ != 0) stream << ',';
                        JsonObject row(stream);
                        row.Boolean("multiplayer", multiplayer); row.Number("characterLevel", level);
                        row.Number("depth", depth); row.Number("level", stockLevel); row.Number("seed", seed);
                        row.Number("randomState", GetLCGEngineState());
                        row.Key("items"); WriteArray(stream, CurrentStoreManager.witchItems(), [&](const Item &item) { WriteItem(stream, item); });

                    }
                }
            }
        }
        stream << ']'; document.Number("caseCount", cases);
    }
    EXPECT_EQ(cases, 360);
    EXPECT_TRUE(stream.good());
}
