// Archive-free Hell generation: actual CreateL4Dungeon, loose bundled DUN files and authored TIL only.
TEST_F(ThemeRoomGenerationTest, CaptureHellGeneration)
{
    const char *directory = std::getenv("GODEVILUTION_HELL_GENERATION_ORACLE_DIRECTORY");
    if (directory == nullptr || !*directory) GTEST_SKIP() << "Select the Hell generation output directory.";
    const auto root = std::filesystem::weakly_canonical(directory);
    ASSERT_TRUE(std::filesystem::is_directory(root)); ASSERT_TRUE(std::filesystem::is_empty(root));
    NativeComposedPopulationGuard guard;
    const auto oldPrefPath = paths::PrefPath();
    struct PrefGuard { std::string old; ~PrefGuard() { paths::SetPrefPath(old); LoadModArchives({}); } } prefGuard { oldPrefPath };
    auto fixtures = std::filesystem::path(__FILE__).parent_path() / "fixtures";
    paths::SetPrefPath(fixtures.generic_string() + "/"); LoadModArchives({});
    HeadlessMode = true; gbIsSpawn = false; gbIsHellfire = false; gbIsMultiplayer = false; sgGameInitInfo.fullQuests = 1;
    for (Quest &quest : Quests) quest._qactive = QUEST_NOTAVAIL;
    megaTiles() = std::make_unique<MegaTile[]>(137);
    for (unsigned i = 0; i < 137; ++i) megaTiles()[i] = { static_cast<uint16_t>(i * 4), static_cast<uint16_t>(i * 4 + 1), static_cast<uint16_t>(i * 4 + 2), static_cast<uint16_t>(i * 4 + 3) };
    std::ofstream stream(root / "native-hell-generation.json", std::ios::binary | std::ios::trunc); ASSERT_TRUE(stream.good());
    int cases = 0;
    {
        JsonObject document(stream); document.String("format", "godevilution-hell-generation"); document.Number("version", 1);
        document.Key("cases"); stream << '[';
        const uint32_t fixtureSeeds[] = { 428074402U, 717625719U, 1583642716U, 741281013U };
        for (int depth = 13; depth <= 16; ++depth) for (uint32_t seed : { 0U, 1U, 2588U, 0x80000000U, 0xFFFFFFFFU, fixtureSeeds[depth - 13] })
            for (lvl_entry entry : { ENTRY_MAIN, ENTRY_PREV, ENTRY_TWARPDN }) {
                if ((entry == ENTRY_PREV && depth == 16) || (entry == ENTRY_TWARPDN && depth != 13)) continue;
                for (bool retained : { false, true }) {
                    const uint32_t initial = retained ? 0U : seed;
                    currentLevel().setId(LevelId { .levelNum = static_cast<uint8_t>(depth), .type = DTYPE_HELL });
                    LevelSeeds[depth] = retained ? std::optional<uint32_t>(0) : std::nullopt;
                    setPiece() = {}; setPieceRoom() = {}; themeCount() = 0;
                    for (Tile &tile : tiles()) tile = {};
                    CreateL4Dungeon(seed, entry); Make_SetPC(setPiece());
                    const uint32_t finalState = GetLCGEngineState();
                    uint32_t counter = 0, state = initial;
                    while (state != finalState && counter < 10000000) { state = state * 0x015A4E35U + 1U; ++counter; }
                    ASSERT_EQ(state, finalState);
                    if (cases++ != 0) stream << ',';
                    JsonObject row(stream); row.Number("depth", depth); row.Number("seed", seed);
                    row.Number("entry", entry == ENTRY_MAIN ? 0 : entry == ENTRY_PREV ? 1 : 2);
                    row.Number("retainedZero", retained); row.Number("attemptSeed", *LevelSeeds[depth]);
                    row.Number("randomState", finalState); row.Number("drawCount", counter);
                    row.Key("entryPosition"); stream << '[' << viewPosition().x << ',' << viewPosition().y << ']';
                    auto grid = [&](const char *name, int width, int height, auto value) {
                        row.Key(name); stream << '[';
                        for (int y = 0; y < height; ++y) for (int x = 0; x < width; ++x) { if (x != 0 || y != 0) stream << ','; stream << static_cast<int>(value(x, y)); }
                        stream << ']';
                    };
                    grid("megaTiles", 40, 40, [](int x, int y) { return megaTileAt(x, y).current(); });
                    grid("replacementTiles", 40, 40, [](int x, int y) { return megaTileAt(x, y).replacement(); });
                    grid("protected", 40, 40, [](int x, int y) { return protectedTiles().test(x, y); });
                    grid("transparency", 112, 112, [](int x, int y) { return static_cast<uint8_t>(tileAt(x, y).transVal()); });
                    grid("flags", 112, 112, [](int x, int y) { return static_cast<uint8_t>(tileAt(x, y).flags()); });
                    grid("pieces", 112, 112, [](int x, int y) { return tileAt(x, y).piece(); });
                    row.Key("themes"); stream << '[';
                    for (int i = 0; i < themeCount(); ++i) { if (i != 0) stream << ','; const auto &t = themeLocations()[i];
                        stream << '[' << t.room.position.x << ',' << t.room.position.y << ',' << t.room.size.width << ',' << t.room.size.height << ',' << static_cast<int>(t.ttval) << ']'; }
                    stream << ']'; row.Number("nextTransparency", nextTransparencyValue());
                }
            }
        stream << ']'; document.Number("caseCount", cases);
    }
    ASSERT_TRUE(stream.good()); ASSERT_EQ(cases, 96);
}
