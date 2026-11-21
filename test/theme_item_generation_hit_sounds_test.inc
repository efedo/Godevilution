/** Real hit entry points, public semantic tables and synthetic tiles; no archive or audio assets. */
TEST_F(ThemeRoomGenerationTest, CaptureNativeMonsterHitSounds)
{
	const char *directory = std::getenv("GODEVILUTION_MONSTER_HIT_SOUND_ORACLE_DIRECTORY");
	if (directory == nullptr || *directory == '\0') GTEST_SKIP() << "Select an empty native hit-sound corpus directory.";
	const std::filesystem::path root = std::filesystem::absolute(directory);
	ASSERT_TRUE(std::filesystem::is_directory(root));
	ASSERT_TRUE(std::filesystem::is_empty(root));
	ASSERT_TRUE(SNetInitializeProvider(SELCONN_LOOPBACK, nullptr));
	struct NetworkGuard { ~NetworkGuard() { SNetDestroy(); } } network;
	ScopedMissileDataForTest missileData;
	HeadlessMode = true;
	gbSndInited = false;
    // ProcessPlayers -> syncKill closes the menu and saves options even in headless mode.
    // Keep its real death path archive-free and confine the config output to this corpus.
    const auto previousConfigPath = paths::ConfigPath();
    struct ConfigGuard { std::string path; ~ConfigGuard() { paths::SetConfigPath(path); } } config { previousConfigPath };
    paths::SetConfigPath(root.string());
    LoadOptions();
	LoadPlayerDataFiles();
	LoadMissileData();
	enum Flag : unsigned { Petrified = 1, Resist = 2, Immune = 4, Zero = 8, Crown = 16,
		Thorns = 32, Reflect = 64, Arrow = 128, Shifted = 256, Jester = 512, Sleeping = 1024, VariedDamage = 2048, GetHitBonus = 4096,
		Life3 = 8192, Life5 = 16384, Mana3 = 32768, Mana5 = 65536, Knockback = 131072, Fire = 262144, Lightning = 524288, UnblockedReflect = 1048576, MovingArrowOwner = 2097152, LowLife = 4194304, DiagonalKnockback = 8388608, SolidCorner = 16777216, SkeletonDeath = 33554432 };
	struct Case {
		std::string name;
		const char *source;
		_monster_id type;
		int damage;
		uint32_t seed;
		unsigned flags;
		int damageRange = 0;
		int monsterLife = 6400;
		int playerLife = 6000;
	};
	const Case cases[] {
		{ "melee-soft", "melee", MT_NZOMBIE, 1, 0, 0 },
		{ "melee-hard", "melee", MT_NZOMBIE, 20, 0, 0 },
		{ "melee-zero", "melee", MT_NZOMBIE, 1, 0, Zero },
		{ "melee-petrified", "melee", MT_NZOMBIE, 1, 0, Petrified },
		{ "melee-miss", "melee", MT_NZOMBIE, 1, 2588, 0 },
		{ "swing-hit", "melee", MT_NZOMBIE, 1, 0, Petrified },
		{ "swing-miss", "melee", MT_NZOMBIE, 1, 0, 0 },
		{ "melee-crown", "melee", MT_NZOMBIE, 1, 0, Crown },
		{ "melee-negative", "melee", static_cast<_monster_id>(85), 10, 2557708932U, Jester },
		{ "melee-wake", "melee", static_cast<_monster_id>(81), 1, 0, Sleeping },
		{ "blink-soft", "melee", MT_BLINK, 1, 0, 0 },
		{ "blink-hard", "melee", MT_BLINK, 20, 0, 0 },
		{ "blink-petrified", "melee", MT_BLINK, 20, 0, Petrified },
		{ "spell-soft", "spell", MT_NZOMBIE, 1, 0, 0 },
		{ "spell-resist", "spell", MT_NZOMBIE, 1, 0, Resist },
		{ "spell-immune", "spell", MT_NZOMBIE, 1, 0, Immune },
		{ "spell-petrified", "spell", MT_NZOMBIE, 1, 0, Petrified },
		{ "spell-miss", "spell", MT_NZOMBIE, 1, 2588, 0 },
		{ "spell-zero", "spell", MT_NZOMBIE, 0, 0, Shifted },
		{ "holy-soft", "holy", MT_NZOMBIE, 1, 0, 0 },
		{ "holy-petrified", "holy", MT_NZOMBIE, 1, 0, Petrified },
		{ "bone-soft", "bone", MT_NZOMBIE, 1, 0, 0 },
		{ "bone-petrified", "bone", MT_NZOMBIE, 1, 0, Petrified },
		{ "spell-wake", "spell", static_cast<_monster_id>(81), 1, 0, Sleeping },
		{ "bone-wake", "bone", static_cast<_monster_id>(81), 1, 0, Sleeping },
		{ "arrow-soft", "spell", MT_NZOMBIE, 1, 0, Arrow },
		{ "arrow-no-critical", "spell", MT_NZOMBIE, 1, 48, Arrow },
		{ "golem-spell", "spell", MT_GOLEM, 1, 0, Petrified },
		{ "golem-resist", "spell", MT_GOLEM, 1, 0, Petrified | Resist },
		{ "trap-soft", "trap", MT_NZOMBIE, 1, 0, 0 },
		{ "trap-resist", "trap", MT_NZOMBIE, 1, 0, Resist },
		{ "trap-zero", "trap", MT_NZOMBIE, 0, 0, Shifted },
		{ "trap-immune", "trap", MT_NZOMBIE, 1, 0, Immune },
		{ "trap-petrified", "trap", MT_NZOMBIE, 1, 0, Petrified },
		{ "golem-trap", "trap", MT_GOLEM, 1, 0, Petrified },
		{ "golem-trap-resist", "trap", MT_GOLEM, 1, 0, Petrified | Resist },
		{ "thorns", "monster", static_cast<_monster_id>(85), 1, 0, Thorns },
		{ "thorns-negative", "monster", static_cast<_monster_id>(85), 1, 4203210069U, Thorns },
		{ "reflect-blocked", "monster", static_cast<_monster_id>(85), 10, 0, Reflect },
		{ "unblocked-zero", "monster", static_cast<_monster_id>(85), 0, 0, 0 },
		{ "reflect-raw-negative", "monster", static_cast<_monster_id>(85), 0, 4203210069U, Reflect | VariedDamage },
		{ "reflect-raw-negative-gethit", "monster", static_cast<_monster_id>(85), 0, 4203210069U, Reflect | VariedDamage | GetHitBonus },
		{ "jester-life3", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Life3 },
		{ "jester-life5", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Life5 },
		{ "jester-life5-death", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Life5 | LowLife },
		{ "jester-mana3", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Mana3 },
		{ "jester-mana5", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Mana5 },
		{ "jester-both-highest", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Crown | Life3 | Life5 | Mana3 | Mana5 },
		{ "melee-zero-leech", "melee", static_cast<_monster_id>(85), 20, 0, Zero | Crown | Life3 | Life5 | Mana3 | Mana5 },
		{ "blink-hard-knockback", "melee", MT_BLINK, 20, 0, Knockback },
		{ "blink-arrow-knockback", "spell", MT_BLINK, 20, 0, Arrow | Knockback },
		{ "arrow-origin-knockback", "spell", MT_NZOMBIE, 1, 0, Arrow | Knockback | MovingArrowOwner },
		{ "blink-petrified-knockback", "melee", MT_BLINK, 20, 0, Petrified | Knockback },
        { "melee-diagonal-clear", "melee", MT_NZOMBIE, 1, 0, Knockback | DiagonalKnockback },
        { "melee-diagonal-blocked", "melee", MT_NZOMBIE, 1, 0, Knockback | DiagonalKnockback | SolidCorner },
        { "arrow-diagonal-clear", "spell", MT_NZOMBIE, 1, 0, Arrow | Knockback | DiagonalKnockback },
        { "arrow-diagonal-blocked", "spell", MT_NZOMBIE, 1, 0, Arrow | Knockback | DiagonalKnockback | SolidCorner },
        { "skeleton-fractional-death", "monster", MT_WSKELAX, 1, 0, SkeletonDeath },
		{ "reflect-unblocked-fraction", "monster", static_cast<_monster_id>(85), 1, 0, Reflect | UnblockedReflect },
		{ "reflect-unblocked-thorns", "monster", static_cast<_monster_id>(85), 1, 0, Reflect | UnblockedReflect | Thorns },
		{ "element-fire-after-physical-hit-misses", "melee", MT_NZOMBIE, 1, 0, Fire },
		{ "element-fire-after-physical-miss-hits", "melee", MT_NZOMBIE, 1, 17, Fire },
		{ "element-fire-admission-misses", "melee", MT_NZOMBIE, 1, 2588, Fire },
		{ "element-lightning-admission-misses", "melee", MT_NZOMBIE, 1, 0, Lightning },
		{ "element-both", "melee", MT_NZOMBIE, 1, 0, Fire | Lightning },
		{ "element-fire-resist", "melee", MT_NZOMBIE, 1, 17, Fire | Resist },
		{ "element-fire-immune", "melee", MT_NZOMBIE, 1, 0, Fire | Immune },
		{ "element-lightning-resist", "melee", MT_NZOMBIE, 1, 17, Lightning | Resist },
		{ "element-knockback", "melee", MT_BLINK, 20, 0, Fire | Knockback },
	};
	struct CursorSpritesGuard {
		OptionalOwnedClxSpriteList previous = SwapInventoryCursorSpritesForTesting(OwnedClxSpriteList { MakePlaceholderClxList(256, 28) });
		~CursorSpritesGuard() { SwapInventoryCursorSpritesForTesting(std::move(previous)); }
	} cursorSprites;
	const auto placeholderSprites = MakePlaceholderClxList(32);
	std::ofstream out(root / "native-monster-hit-sounds.json", std::ios::binary);
	ASSERT_TRUE(out.good());
	{
		JsonObject doc(out);
		doc.String("format", "godevilution-monster-hit-sounds"); doc.Number("version", 2);
		doc.Key("cases"); out << '[';
		bool first = true;
		auto capture = [&](const Case &value, bool seedSweep = false) {
			SCOPED_TRACE(value.name);
			Monster *actor = PrepareCatacombsActor(5, value.type, nullptr, 40);
			ASSERT_NE(actor, nullptr);
			for (AnimStruct &anim : const_cast<CMonster &>(actor->type()).anims)
				if (!anim.sprites) anim.sprites = ClxSpriteListOrSheet { placeholderSprites.get(), 0 };
			MyPlayer->pLvlLoad = 0; // Even NOSOUND builds must consume the native variants.
			tileAt(MyPlayer->position.tile).setPlayer(0);
			MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = ((value.flags & Sleeping) != 0 && std::string_view(value.source) != "melee" ? Point { 50, 41 } : Point { 40, 41 });
			tileAt(MyPlayer->position.tile).setPlayer(1);
            if ((value.flags & DiagonalKnockback) != 0) {
                tileAt(MyPlayer->position.tile).setPlayer(0);
                MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = Point { 39, 39 };
                tileAt(MyPlayer->position.tile).setPlayer(1);
            }
            if ((value.flags & SolidCorner) != 0) {
                tileAt(41, 40).setPiece(1);
                tileProperties()[1] = TileProperties::Solid;
            }
			actor->clearSquares();
			actor->position.tile = actor->position.future = actor->position.old = Point { 40, 40 };
			tileAt(actor->position.tile).setMonster(static_cast<int16_t>(actor->getId() + 1));
			actor->enemyPosition = actor->position.last = MyPlayer->position.future;
			actor->maxHitPoints = 6400;
			actor->hitPoints = value.monsterLife;
			if (seedSweep)
				actor->rndItemSeed = 13; // Ordinary gold drop on the lethal rows.
			actor->armorClass = (std::string_view(value.name) == "melee-miss" || std::string_view(value.name) == "swing-miss") ? 100 : 0;
			actor->resistance = (value.flags & Immune) != 0 ? IMMUNE_FIRE | IMMUNE_LIGHTNING : (value.flags & Resist) != 0 ? RESIST_FIRE | RESIST_LIGHTNING : 0;
			actor->mode = (value.flags & Petrified) != 0 ? MonsterMode::Petrified : MonsterMode::Stand;
			actor->flags &= ~(MFLAG_HIDDEN | MFLAG_ALLOW_SPECIAL);
			if ((value.flags & Sleeping) != 0) { actor->mode = MonsterMode::SpecialMeleeAttack; actor->flags |= MFLAG_ALLOW_SPECIAL; }
			MyPlayer->life.current = MyPlayer->life.base = (value.flags & LowLife) != 0 ? 64 : (value.flags & SkeletonDeath) != 0 ? 256 : value.playerLife;
			MyPlayer->life.maximum = MyPlayer->life.maximumBase = 6400;
            const bool manaLeech = (value.flags & (Mana3 | Mana5)) != 0;
            MyPlayer->mana.current = MyPlayer->mana.base = manaLeech ? 2000 : 0;
            MyPlayer->mana.maximum = MyPlayer->mana.maximumBase = manaLeech ? 3200 : 0;
            MyPlayer->_pIGetHit = (value.flags & GetHitBonus) != 0 ? 2 : 0;
			MyPlayer->damageBonuses.physical.minimum = value.damage;
			MyPlayer->damageBonuses.physical.maximum = value.damage + value.damageRange;
			MyPlayer->damageBonuses.percent = (value.flags & Zero) != 0 ? -100 : 0;
			MyPlayer->damageBonuses.flat = 0; MyPlayer->_pDamageMod = 0;
			MyPlayer->InvBody[INVLOC_HAND_LEFT]._itype = ItemType::Sword;
			MyPlayer->_pIFlags = (value.flags & Crown) != 0 ? ItemSpecialEffect::RandomStealLife : ItemSpecialEffect::None;
			if ((value.flags & Thorns) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::Thorns;
            if ((value.flags & Life3) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealLife3;
            if ((value.flags & Life5) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealLife5;
            if ((value.flags & Mana3) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealMana3;
            if ((value.flags & Mana5) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealMana5;
            if ((value.flags & Knockback) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::Knockback;
            if ((value.flags & Fire) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::FireDamage;
            if ((value.flags & Lightning) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::LightningDamage;
            MyPlayer->damageBonuses.fire.minimum = 2; MyPlayer->damageBonuses.fire.maximum = 4;
            MyPlayer->damageBonuses.lightning.minimum = 3; MyPlayer->damageBonuses.lightning.maximum = 5;
			if ((value.flags & Jester) != 0) MyPlayer->pDamAcFlags |= ItemSpecialEffectHf::Jesters;
			MyPlayer->_pBlockFlag = (value.flags & Reflect) != 0 && (value.flags & UnblockedReflect) == 0;
			MyPlayer->wReflections = (value.flags & Reflect) != 0 ? 1 : 0;
			if ((value.flags & Reflect) != 0) MyPlayer->attributes.dexterity.current = 250;
			actor->minDamage = value.damage;
			actor->maxDamage = value.damage + ((value.flags & VariedDamage) != 0 ? 1 : 0);
            if ((value.flags & SkeletonDeath) != 0) {
                actor->maxDamage = 4;
                MyPlayer->InvBody[INVLOC_HAND_LEFT].clear(); // No synthetic equipment in the real death/drop path.
                // No synthetic gear: still run the real MonsterOrTrap death path and CalcPlrInv.
                MyPlayer->InvBody[INVLOC_HAND_LEFT].clear();
            }
			const std::string_view source(value.source);
			if (seedSweep && source == "monster" && value.monsterLife < actor->maxHitPoints) {
				// The managed tick regenerates Q6 life before the swing. Get that
				// boundary from ProcessMonsters while holding the actor's AI still.
				actor->mode = MonsterMode::Petrified;
				ProcessMonsters();
			}
			SetRndSeed(value.seed);
            const auto missile = (value.flags & Arrow) != 0 ? MissileID::Arrow
                : source == "holy" ? MissileID::HolyBolt : source == "bone" ? MissileID::BoneSpirit : MissileID::Firebolt;
            const auto damageType = source == "holy" || source == "bone" ? DamageType::Magic
                : (value.flags & Arrow) != 0 ? DamageType::Physical : DamageType::Fire;
            const Point arrowOrigin = MyPlayer->position.tile;
            if ((value.flags & MovingArrowOwner) != 0) {
                tileAt(MyPlayer->position.tile).setPlayer(0);
                MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = Point { 43, 41 };
                tileAt(MyPlayer->position.tile).setPlayer(1);
            }
			bool admitted = true;
			std::array<uint32_t, 3> swingTicks {};
			const bool timedSwing = std::string_view(value.name).starts_with("swing-");
			if (source == "mana") {
				MyPlayer->mana.current = MyPlayer->mana.base = 5000;
				MyPlayer->mana.maximum = MyPlayer->mana.maximumBase = 10000;
				Missile missile {};
				missile._misource = MyPlayer->getId();
				missile._mispllvl = 2;
				AddMissileParameter parameter {};
				AddMana(missile, parameter);
			} else if (timedSwing) {
				MyPlayer->InvBody[INVLOC_HAND_LEFT]._iClass = ICLASS_WEAPON;
				MyPlayer->InvBody[INVLOC_HAND_LEFT]._iDurability = DUR_INDESTRUCTIBLE;
				if ((value.flags & Petrified) == 0) {
					// Keep the target stationary through the three player frames.
					const auto &hit = actor->type().getAnimData(MonsterGraphic::GotHit);
					actor->mode = MonsterMode::HitRecovery;
					actor->animInfo.setNewAnimation(hit.spritesForDirection(actor->direction), hit.frames, hit.rate);
				}
				MyPlayer->_pmode = PM_ATTACK;
				MyPlayer->direction = GetDirection(MyPlayer->position.tile, actor->position.tile);
				ASSERT_GE(MyPlayer->_pAFNum, 3);
				MyPlayer->animInfo.setNewAnimation(std::nullopt, MyPlayer->_pAFrames, 1);
				MyPlayer->animInfo.currentFrame = MyPlayer->_pAFNum - 3;
				for (size_t tick = 0; tick < swingTicks.size(); ++tick) {
					TestPlayerProcessAttackCommand(*MyPlayer, false);
					MyPlayer->animInfo.processAnimation();
					ProcessMonsters(); // Match the managed tick, including native Q6 health regeneration.
					swingTicks[tick] = GetLCGEngineState();
				}
			} else if (source == "melee") {
                Missiles.clear();
                if ((value.flags & Fire) != 0) AddMissile(actor->position.tile, { 1, 0 }, Direction::South, MissileID::WeaponExplosion, TARGET_MONSTERS, *MyPlayer, 0, 0);
                if ((value.flags & Lightning) != 0) AddMissile(actor->position.tile, { 2, 0 }, Direction::South, MissileID::WeaponExplosion, TARGET_MONSTERS, *MyPlayer, 0, 0);
                admitted = PlayerHitMonsterForTesting(*MyPlayer, *actor);
                for (Missile &missile : Missiles) ProcessWeaponExplosion(missile);
            }
			else if (source == "spell" || source == "holy" || source == "bone") admitted = PlayerMissileHitMonsterForTesting(*MyPlayer, *actor, value.damage, value.damage, missile, damageType, (value.flags & Shifted) != 0, arrowOrigin);
			else if (std::string_view(value.source) == "trap") admitted = MonsterTrapHit(*actor, value.damage, value.damage, 0, missile, damageType, (value.flags & Shifted) != 0);
			else {
				actor->mode = MonsterMode::MeleeAttack; actor->animInfo.currentFrame = actor->data().animFrameNum - 1;
				(void)MonsterAttackForTesting(*actor);
			}
            if ((value.flags & SkeletonDeath) !=  0) {
                ASSERT_EQ(MyPlayer->life.current, 0);
                ASSERT_EQ(MyPlayer->_pmode, PM_DEATH);
            }
            if ((value.flags & LowLife) != 0) {
                ASSERT_EQ(MyPlayer->life.current, 61); // PlrHitMonst leaves signed steal for the next ProcessPlayers pass.
                ASSERT_NE(MyPlayer->_pmode, PM_DEATH);
                ProcessPlayers();
                ASSERT_EQ(MyPlayer->_pmode, PM_DEATH);
                ASSERT_EQ(MyPlayer->life.current, 0);
            }
			if (!first) out << ','; first = false;
			JsonObject row(out);
			row.String("name", value.name); row.String("source", value.source); row.Number("type", value.type);
			row.Number("damage", value.damage); row.Number("seed", value.seed); row.Number("flags", value.flags);
			row.Boolean("admitted", admitted); row.Number("random", GetLCGEngineState());
			if (timedSwing) {
				row.Key("randomTicks");
				WriteArray(out, swingTicks, [&](uint32_t seed) { out << seed; });
			}
			row.Number("monsterLife", actor->hitPoints); row.Number("playerLife", MyPlayer->life.current);
            row.Number("playerMana", MyPlayer->mana.current);
            row.Number("playerLifeBase", MyPlayer->life.base); row.Number("playerManaBase", MyPlayer->mana.base);
			row.Number("x", actor->position.tile.x); row.Number("y", actor->position.tile.y);
			if (seedSweep) {
				if (std::string_view(value.name).ends_with("-lethal")) {
					ASSERT_EQ(actor->hitPoints, 0);
					ASSERT_EQ(ActiveItemCount, 1);
				}
				row.Number("damageRange", value.damageRange);
				row.Number("initialMonsterLife", value.monsterLife);
				row.Number("monsterItemSeed", actor->rndItemSeed);
				row.Number("initialPlayerLife", value.playerLife);
				row.Boolean("playerDead", MyPlayer->_pmode == PM_DEATH);
				row.Boolean("blocked", MyPlayer->_pmode == PM_BLOCK);
				row.Number("reflectCharges", MyPlayer->wReflections);
				row.Number("monsterDamageQ6", value.monsterLife - actor->hitPoints);
				row.Key("loot");
				out << '[';
				bool firstItem = true;
				for (const Item &item : ItemPoolAdapter::ActiveItemsRange()) {
					if (!firstItem) out << ',';
					firstItem = false;
					JsonObject loot(out);
					loot.Number("itemIndex", item.IDidx);
					loot.Number("seed", item._iSeed);
					loot.Number("x", item.position.x);
					loot.Number("y", item.position.y);
					loot.Number("value", item._ivalue);
				}
				out << ']';
			}
		};
		for (const Case &value : cases)
			ASSERT_NO_FATAL_FAILURE(capture(value));
		out << ']';

		doc.Key("seedSweep");
		out << '[';
		first = true;
		// Each seed puts INT_MIN at a different draw in the combat sequence.
		for (const uint32_t seed : { 1457187811U, 988045466U, 4203210069U, 2557708932U }) {
			const std::string suffix = "/" + std::to_string(seed);
			const Case inputs[] {
				{ "thorns" + suffix, "monster", static_cast<_monster_id>(85), 1, seed, Thorns },
				{ "blocked-reflect" + suffix, "monster", static_cast<_monster_id>(85), 10, seed, Reflect | VariedDamage },
				{ "unblocked-damage" + suffix, "monster", static_cast<_monster_id>(85), 10, seed, VariedDamage },
				{ "clamped-sword" + suffix, "melee", static_cast<_monster_id>(85), 2, seed, 0, 4 },
				{ "jester" + suffix, "melee", static_cast<_monster_id>(85), 10, seed, Jester },
				{ "signed-leech" + suffix, "melee", static_cast<_monster_id>(85), 20, seed, Jester | Crown | Life3 | Life5 | Mana3 | Mana5 },
				{ "mana" + suffix, "mana", static_cast<_monster_id>(85), 0, seed, 0 },
			};
			for (const Case &value : inputs)
				ASSERT_NO_FATAL_FAILURE(capture(value, true));
		}
		// Low-XP Zombies keep this comparison on hit, death, loot and RNG without leveling the Warrior.
		const Case boundaries[] {
			{ "thorns-fractional", "monster", static_cast<_monster_id>(85), 1, 4203210069U, Thorns, 0, 100 },
			{ "thorns-one-hp", "monster", static_cast<_monster_id>(85), 1, 4203210069U, Thorns, 0, 64 },
			{ "signed-leech-one-hp", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Life5, 0, 6400, 67 },
			{ "crown-lethal", "melee", MT_NZOMBIE, 10, 988045466U, Crown | Life5, 0, 64 },
			{ "thorns-lethal", "monster", MT_NZOMBIE, 1, 0, Thorns, 0, 64 },
			{ "blocked-reflect-lethal", "monster", MT_NZOMBIE, 10, 0, Reflect, 0, 64 },
		};
		for (const Case &value : boundaries)
			ASSERT_NO_FATAL_FAILURE(capture(value, true));
		out << ']';

		doc.Key("playerFirebolts");
		out << '[';
		first = true;
		for (const auto [damage, resistance] : std::array<std::pair<int, int>, 3> { { { 1, 0 }, { 8, 0 }, { 8, 75 } } }) {
			ASSERT_NE(PrepareCatacombsActor(5, MT_NZOMBIE, nullptr), nullptr);
			Player owner {};
			owner._pClass = HeroClass::Sorcerer;
			owner.setCharacterLevel(1);
			owner.attributes.magic.current = 100;
			owner.friendlyMode = false;
			MyPlayer->pLvlLoad = 0;
			MyPlayer->_pFireResist = static_cast<int8_t>(resistance);
			SetRndSeed(0);
			bool blocked = false;
			ASSERT_TRUE(PlayerMissileHitPlayerForTesting(owner, *MyPlayer, damage, &blocked));
			ASSERT_FALSE(blocked);
			if (!first) out << ',';
			first = false;
			JsonObject row(out);
			row.Number("damage", damage);
			row.Number("resistance", resistance);
			row.Number("random", GetLCGEngineState());
			row.Boolean("recovery", MyPlayer->_pmode == PM_GOTHIT);
		}
		out << ']';

		doc.Key("combatReviewTicks");
		out << '[';
		first = true;
		struct ReviewLane {
			const char *name;
			const char *kind;
			uint32_t seed;
			int life;
			int damage;
			int armor;
			bool shield;
			bool fullBelt;
		};
		const ReviewLane reviewLanes[] {
			{ "pvp-voice-after-steal", "pvp", 0, 6000, 3, 0, false, false },
			{ "pvp-block-no-voice", "pvp", 0, 6000, 3, 0, true, false },
			{ "pvp-shield-miss-no-voice", "pvp", 0, 6000, 3, 100, true, false },
			{ "wall-lethal-no-voice", "wall", 0, 128, 192, 0, false, false },
			{ "wall-lethal-shield-roll", "wall", 0, 128, 192, 0, true, false },
			{ "wall-survivor-voice", "wall", 0, 6000, 192, 0, false, false },
			{ "full-pack-refusal-0", "pickup", 0, 6000, 0, 0, false, true },
			{ "full-pack-refusal-1", "pickup", 1, 6000, 0, 0, false, true },
			{ "full-pack-refusal-2", "pickup", 2, 6000, 0, 0, false, true },
			{ "full-pack-belt-space", "pickup", 0, 6000, 0, 0, false, false },
		};
		for (const auto &lane : reviewLanes) {
			ASSERT_NE(PrepareCatacombsActor(5, MT_NZOMBIE, nullptr), nullptr);
			Missiles.clear();
			Player &victim = *MyPlayer;
			victim.pLvlLoad = 0;
			victim.life.current = victim.life.base = lane.life;
			victim.life.maximum = victim.life.maximumBase = 6400;
			victim._pIAC = lane.armor;
			victim._pBlockFlag = lane.shield;
			if (lane.shield) victim.attributes.dexterity.current = 250;
			const std::string_view kind = lane.kind;
			Player attacker {};
			attacker._pClass = HeroClass::Warrior;
			attacker.setCharacterLevel(1);
			attacker.attributes.dexterity.current = 20;
			attacker.position.tile = { 59, 50 };
			attacker.damageBonuses.physical.minimum = attacker.damageBonuses.physical.maximum = lane.damage;
			attacker.life.current = attacker.life.base = 6000;
			attacker.life.maximum = attacker.life.maximumBase = 6400;
			attacker._pIFlags = ItemSpecialEffect::RandomStealLife;
			if (kind == "pvp") {
				// A soft hit still calls Say, while the high Dexterity shield can block.
				victim.setCharacterLevel(10);
				victim._pIAC -= lane.shield ? 50 : 0; // Keep the intended armor independent of block chance.
			}
			if (kind == "wall") {
				// Start with a live segment, away from animation phase transitions.
				auto *wall = AddMissile(victim.position.tile, victim.position.tile, Direction::South,
				    MissileID::FireWall, TARGET_BOTH, victim, lane.damage, 0);
				ASSERT_NE(wall, nullptr);
				wall->_midam = lane.damage;
				wall->duration = 100;
				wall->var1 = 30;
			}
			const Point drop = victim.position.tile + Direction::NorthEast;
			if (kind == "pickup") {
				Item potion {};
				potion._itype = ItemType::Misc;
				potion._iLoc = ILOC_UNEQUIPABLE;
				potion._iClass = ICLASS_MISC;
				potion.IDidx = IDI_HEAL;
				potion._iMiscId = IMISC_HEAL;
				potion._iCurs = ICURS_POTION_OF_HEALING;
				potion._iStatFlag = true;
				potion._iSeed = 145;
				potion.position = drop;
				victim._pNumInv = 40;
				for (int cell = 0; cell < 40; ++cell) {
					victim.InvGrid[cell] = static_cast<int8_t>(cell + 1);
					victim.InvList[cell] = potion;
				}
				if (lane.fullBelt)
					for (Item &beltItem : victim.SpdList) beltItem = potion;
				ItemPoolAdapter::ResetLegacyItemPools();
				Items[0] = std::move(potion);
				ActiveItemCount = 1;
				tileAt(drop).setItem(1);
			}
			SetRndSeed(lane.seed);
			if (!first) out << ','; first = false;
			JsonObject row(out);
			row.String("name", lane.name);
			row.String("kind", lane.kind);
			row.Number("seed", lane.seed);
			row.Number("life", lane.life);
			row.Number("damage", lane.damage);
			row.Number("armor", victim.GetArmor());
			row.Number("dexterity", victim.attributes.dexterity.current);
			row.Boolean("shield", lane.shield);
			row.Boolean("fullBelt", lane.fullBelt);
			row.Key("ticks");
			out << '[';
			for (int tick = 0; tick < 3; ++tick) {
				bool admitted = false;
				if (kind == "pvp") {
					if (tick == 0) PlaySfxLoc(SfxID::Swing, attacker.position.tile);
					if (tick == 1) admitted = PlayerHitPlayerForTesting(attacker, victim);
				} else if (kind == "wall") {
					ProcessMissiles();
				} else if (tick == 1) {
					AutoGetItem(victim, &Items[0], 0);
				}
				if (tick != 0) out << ',';
				JsonObject state(out);
				state.Number("random", GetLCGEngineState());
				state.Number("life", victim.life.current);
				state.Number("attackerLife", attacker.life.current);
				state.Boolean("hit", admitted);
				state.Boolean("block", victim._pmode == PM_BLOCK);
				state.Boolean("recovery", victim._pmode == PM_GOTHIT);
				state.Boolean("death", victim._pmode == PM_DEATH);
				state.Boolean("itemOnFloor", tileAt(drop).item() != 0);
				state.Boolean("itemInHand", !victim.HoldItem.isEmpty());
				state.Number("beltItems", std::count_if(std::begin(victim.SpdList), std::end(victim.SpdList),
				    [](const Item &item) { return !item.isEmpty(); }));
			}
			out << ']';
		}
		out << ']';
	}
	out.flush(); ASSERT_TRUE(out.good());
}
