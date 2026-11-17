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
	LoadPlayerDataFiles();
	LoadMissileData();
	enum Flag : unsigned { Petrified = 1, Resist = 2, Immune = 4, Zero = 8, Crown = 16,
		Thorns = 32, Reflect = 64, Arrow = 128, Shifted = 256, Jester = 512, Sleeping = 1024, VariedDamage = 2048, GetHitBonus = 4096,
		Life3 = 8192, Life5 = 16384, Mana3 = 32768, Mana5 = 65536 };
	struct Case { const char *name; const char *source; _monster_id type; int damage; uint32_t seed; unsigned flags; };
	const Case cases[] {
		{ "melee-soft", "melee", MT_NZOMBIE, 1, 0, 0 },
		{ "melee-hard", "melee", MT_NZOMBIE, 20, 0, 0 },
		{ "melee-zero", "melee", MT_NZOMBIE, 1, 0, Zero },
		{ "melee-petrified", "melee", MT_NZOMBIE, 1, 0, Petrified },
		{ "melee-miss", "melee", MT_NZOMBIE, 1, 2588, 0 },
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
		{ "jester-mana3", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Mana3 },
		{ "jester-mana5", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Mana5 },
		{ "jester-both-highest", "melee", static_cast<_monster_id>(85), 20, 2557708932U, Jester | Crown | Life3 | Life5 | Mana3 | Mana5 },
		{ "melee-zero-leech", "melee", static_cast<_monster_id>(85), 20, 0, Zero | Crown | Life3 | Life5 | Mana3 | Mana5 },
	};
	const auto placeholderSprites = MakePlaceholderClxList(32);
	std::ofstream out(root / "native-monster-hit-sounds.json", std::ios::binary);
	ASSERT_TRUE(out.good());
	{
		JsonObject doc(out);
		doc.String("format", "godevilution-monster-hit-sounds"); doc.Number("version", 2);
		doc.Key("cases"); out << '[';
		bool first = true;
		for (const Case &value : cases) {
			std::cout << "Hit case: " << value.name << std::endl;
			Monster *actor = PrepareCatacombsActor(5, value.type, nullptr, 40);
			ASSERT_NE(actor, nullptr);
			for (AnimStruct &anim : const_cast<CMonster &>(actor->type()).anims)
				if (!anim.sprites) anim.sprites = ClxSpriteListOrSheet { placeholderSprites.get(), 0 };
			MyPlayer->pLvlLoad = 0; // Even NOSOUND builds must consume the native variants.
			tileAt(MyPlayer->position.tile).setPlayer(0);
			MyPlayer->position.tile = MyPlayer->position.future = MyPlayer->position.old = ((value.flags & Sleeping) != 0 && std::string_view(value.source) != "melee" ? Point { 50, 41 } : Point { 40, 41 });
			tileAt(MyPlayer->position.tile).setPlayer(1);
			actor->clearSquares();
			actor->position.tile = actor->position.future = actor->position.old = Point { 40, 40 };
			tileAt(actor->position.tile).setMonster(static_cast<int16_t>(actor->getId() + 1));
			actor->enemyPosition = actor->position.last = MyPlayer->position.future;
			actor->hitPoints = actor->maxHitPoints = 6400;
			actor->armorClass = std::string_view(value.name).find("miss") != std::string_view::npos ? 100 : 0;
			actor->resistance = (value.flags & Immune) != 0 ? IMMUNE_FIRE : (value.flags & Resist) != 0 ? RESIST_FIRE : 0;
			actor->mode = (value.flags & Petrified) != 0 ? MonsterMode::Petrified : MonsterMode::Stand;
			actor->flags &= ~(MFLAG_HIDDEN | MFLAG_ALLOW_SPECIAL);
			if ((value.flags & Sleeping) != 0) { actor->mode = MonsterMode::SpecialMeleeAttack; actor->flags |= MFLAG_ALLOW_SPECIAL; }
			MyPlayer->life.current = MyPlayer->life.base = 6000;
			MyPlayer->life.maximum = MyPlayer->life.maximumBase = 6400;
            const bool manaLeech = (value.flags & (Mana3 | Mana5)) != 0;
            MyPlayer->mana.current = MyPlayer->mana.base = manaLeech ? 2000 : 0;
            MyPlayer->mana.maximum = MyPlayer->mana.maximumBase = manaLeech ? 3200 : 0;
            MyPlayer->_pIGetHit = (value.flags & GetHitBonus) != 0 ? 2 : 0;
			MyPlayer->damageBonuses.physical.minimum = MyPlayer->damageBonuses.physical.maximum = value.damage;
			MyPlayer->damageBonuses.percent = (value.flags & Zero) != 0 ? -100 : 0;
			MyPlayer->damageBonuses.flat = 0; MyPlayer->_pDamageMod = 0;
			MyPlayer->InvBody[INVLOC_HAND_LEFT]._itype = ItemType::Sword;
			MyPlayer->_pIFlags = (value.flags & Crown) != 0 ? ItemSpecialEffect::RandomStealLife : ItemSpecialEffect::None;
			if ((value.flags & Thorns) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::Thorns;
            if ((value.flags & Life3) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealLife3;
            if ((value.flags & Life5) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealLife5;
            if ((value.flags & Mana3) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealMana3;
            if ((value.flags & Mana5) != 0) MyPlayer->_pIFlags |= ItemSpecialEffect::StealMana5;
			if ((value.flags & Jester) != 0) MyPlayer->pDamAcFlags |= ItemSpecialEffectHf::Jesters;
			MyPlayer->_pBlockFlag = (value.flags & Reflect) != 0;
			MyPlayer->wReflections = (value.flags & Reflect) != 0 ? 1 : 0;
			if ((value.flags & Reflect) != 0) MyPlayer->attributes.dexterity.current = 250;
			actor->minDamage = value.damage;
			actor->maxDamage = value.damage + ((value.flags & VariedDamage) != 0 ? 1 : 0);
			SetRndSeed(value.seed);
			const std::string_view source(value.source);
            const auto missile = (value.flags & Arrow) != 0 ? MissileID::Arrow
                : source == "holy" ? MissileID::HolyBolt : source == "bone" ? MissileID::BoneSpirit : MissileID::Firebolt;
            const auto damageType = source == "holy" || source == "bone" ? DamageType::Magic
                : (value.flags & Arrow) != 0 ? DamageType::Physical : DamageType::Fire;
			bool admitted = true;
			if (std::string_view(value.source) == "melee") admitted = PlayerHitMonsterForTesting(*MyPlayer, *actor);
			else if (source == "spell" || source == "holy" || source == "bone") admitted = PlayerMissileHitMonsterForTesting(*MyPlayer, *actor, value.damage, value.damage, missile, damageType, (value.flags & Shifted) != 0);
			else if (std::string_view(value.source) == "trap") admitted = MonsterTrapHit(*actor, value.damage, value.damage, 0, missile, damageType, (value.flags & Shifted) != 0);
			else {
				actor->mode = MonsterMode::MeleeAttack; actor->animInfo.currentFrame = actor->data().animFrameNum - 1;
				(void)MonsterAttackForTesting(*actor);
			}
			if (!first) out << ','; first = false;
			JsonObject row(out);
			row.String("name", value.name); row.String("source", value.source); row.Number("type", value.type);
			row.Number("damage", value.damage); row.Number("seed", value.seed); row.Number("flags", value.flags);
			row.Boolean("admitted", admitted); row.Number("random", GetLCGEngineState());
			row.Number("monsterLife", actor->hitPoints); row.Number("playerLife", MyPlayer->life.current);
            row.Number("playerMana", MyPlayer->mana.current);
            row.Number("playerLifeBase", MyPlayer->life.base); row.Number("playerManaBase", MyPlayer->mana.base);
			row.Number("x", actor->position.tile.x); row.Number("y", actor->position.tile.y);
		}
		out << ']';
	}
	out.flush(); ASSERT_TRUE(out.good());
}
