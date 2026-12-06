/**
 * Export all balance tables & golden verification vectors from src/balance + src/formulas
 * into unity/Assets/Resources/Data/ so Unity C# shares 100% identical numbers with live TS.
 */
import fs from 'node:fs';
import path from 'node:path';

import { COMBAT, ELEMENTS, ELEMENT_COUNTERS, ORB_TYPES } from '@/balance/combat';
import { ECONOMY } from '@/balance/economy';
import { GROWTH, MAX_PET_STAR, STAR_PROFILES } from '@/balance/growth';
import { PET_ROLE_PROFILES, STAT_UI, ATTRIB_UI, ATTRIB_SCOPE } from '@/balance/petRoles';
import {
  RARITY_PROFILES,
  RARITY_SKILL_POWER,
  RARITY_PASSIVE_POWER,
  RARITY_ATTRIB_POWER,
} from '@/balance/rarity';
import { ROLE_PASSIVE_L0, ROLE_PASSIVE_LADDER } from '@/balance/passives';
import { ROLE_STAR_EFFECTS } from '@/balance/passiveEffects';
import {
  SKILL_MASTERY_MILESTONES,
  PASSIVE_L0_UNLOCK,
  PASSIVE_LADDER_UNLOCKS,
} from '@/balance/skillGrowth';
import { STAGE_TYPE_PROFILES } from '@/balance/stageTypes';
import { DROP_TABLES } from '@/balance/drops';
import { MECHANICS } from '@/balance/stageMechanics';
import { GATE_TUNING, VOID_PIERCE_MATCH_COUNT, VOID_PIERCE_MULT } from '@/balance/damageGates';
import {
  CHARGE_SAME_ORB,
  CHARGE_OTHER_ORB,
  CHARGE_TURN_BASE,
  CHARGE_PER_TURN_BASELINE,
  CHARGE_TURN_CAP_MULT,
  CHARGE_START_PCT,
  HASTE_CHARGE_PCT,
} from '@/balance/skillCharge';
import { PETS, DEFAULT_TEAM, TEAM_SIZE, INITIAL_PET_LEVEL, INITIAL_PET_STAR } from '@/balance/pets';
import { resolveLeaderSkill } from '@/balance/leaderSkill';
import {
  KILLER_MULT,
  RESIST_PER_PET,
  BOND_TIER_2,
  BOND_TIER_3,
  BOND_BONUS_CAP,
  ELEMENT_BOND,
  ROLE_BOND,
} from '@/balance/petTags';
import { SKILL_MAP, SKILL_TIER_BONUS, SKILL_STAR_OVERRIDE, CATEGORY_DEFAULT_VFX } from '@/balance/skills';
import { MOBS, resolveEncounter } from '@/balance/enemies';
import {
  STAGES,
  CHAPTER_NAME,
  CHAPTER_REWARD_PET,
  STAGE_STAR_MIGRATION,
  MAIN_CHAPTER_COUNT,
} from '@/balance/stages';
import { CHAPTER_MAP_BUNDLED_BY_COUNT } from '@/balance/chapterMapBundledLayouts';
import { CHAPTER_MAP_DESIGN, CHAPTER_MAP_PATH } from '@/balance/chapterMap';
import { FEATURE_GATES } from '@/balance/featureGates';
import { PET_SKINS, SKIN_AD_COST } from '@/balance/petSkins';
import { PET_SKIN_ART } from '@/config/petSkinArt';
import { CHECKIN_DAYS, CHECKIN_CYCLE_DAYS } from '@/balance/checkin';
import {
  DAILY_QUEST_POOL,
  DAILY_ACTIVITY_CHESTS,
  DAILY_ACTIVITY_CAP,
  DAILY_FIRST_WIN_MULT,
} from '@/balance/dailyQuest';
import { CURRENT_BANNER } from '@/balance/gachaBanner';
import { SECRET_REALM, REALM_TIERS, REALMS } from '@/balance/secretRealm';
import { TOWER, TOWER_COIN } from '@/balance/tower';
import {
  TOWER_BLESSES,
  BLESS_TIER_WEIGHT,
  BLESS_GUARD_TIER_BOOST,
  BLESS_RATE,
} from '@/balance/towerBless';
import {
  TOWER_LEGACY_NODES,
  TOWER_EXCHANGES,
  LEGACY_LINE_NAME,
  LEGACY_LINE_HINT,
} from '@/balance/towerLegacy';
import {
  TOWER_FLOOR_KINDS,
  TOWER_EVENTS,
  TOWER_REST_HEAL_PCT,
  TOWER_BRANCH_FROM_FLOOR,
} from '@/balance/towerPath';
import { AD_PLACEMENTS, AD_REWARD_MULT } from '@/balance/monetization';
import { ELITE_MODE } from '@/balance/eliteMode';
import { CREATURE_ID_MIGRATION, CREATURE_CR_SUBPACKAGE_FROM } from '@/balance/creatureIdMigration';
import { TUTORIAL_GRACE, NOVICE_MERCY, POWER_CURVE } from '@/balance/powerBudget';
import { AD_UNITS } from '@/config/adUnits';
import { CDN_CONFIG } from '@/config/CdnConfig';
import {
  BACKEND_BASE_URL,
  BACKEND_PATH_PREFIX,
  ANALYTICS_INGEST_PATH,
  BASE_GAME_KEY,
  CLOUD_SYNC_SCHEMA_VERSION,
} from '@/config/CloudConfig';
import { SHARE_IMAGES, SHARE_TITLES } from '@/config/ShareConfig';
import { SUBSCRIBE_TEMPLATES } from '@/config/subscribeTemplates';

import {
  calcDamage,
  calcHeal,
  comboMultiplier,
  defenseReduction,
  elementMultiplier,
  expectedCritFactor,
  matchCountMultiplier,
  skillComboFactor,
  skillElementMultiplier,
} from '@/formulas/damage';
import { enemyStatsForStage, petAtk, petExpToNext, petHp, petRcv } from '@/formulas/growth';
import { stageCoinReward, stageDrops, recruitPrice, starUpShardCost } from '@/formulas/economyOutput';
import { starsFromTurns, starTurnThresholds } from '@/formulas/stars';
import {
  leaderComboBonus,
  petAtkInTeam,
  petHpInTeam,
  petRcvInTeam,
  teamAtk,
  teamEffectAggregate,
  teamMaxHp,
  teamRcv,
  type TeamMember,
} from '@/formulas/team';

function sanitizeNumber(v: unknown): unknown {
  if (typeof v === 'number' && !Number.isFinite(v)) {
    return 999999;
  }
  if (Array.isArray(v)) {
    return v.map(sanitizeNumber);
  }
  if (v && typeof v === 'object') {
    const out: Record<string, unknown> = {};
    for (const [k, val] of Object.entries(v as Record<string, unknown>)) {
      if (val !== undefined) out[k] = sanitizeNumber(val);
    }
    return out;
  }
  return v;
}

function buildBalancePayload() {
  const pets = PETS.map((p) => {
    const leader = resolveLeaderSkill(p);
    return {
      id: p.id,
      name: p.name,
      element: p.element,
      rarity: p.rarity,
      role: p.role,
      statProfile: p.statProfile ?? null,
      growthProfile: p.growthProfile ?? null,
      skillId: p.skillId,
      skillTraits: p.skillTraits ?? [],
      tags: {
        killerElement: p.tags.killerElement,
        bondTags: [...p.tags.bondTags],
        resist: p.tags.resist,
      },
      leaderSkill: {
        name: leader.name,
        effect: leader.effect,
        value: leader.value,
        text: leader.text,
      },
    };
  });

  const skills = Array.from(SKILL_MAP.values()).map((s) => ({
    id: s.id,
    name: s.name,
    desc: s.desc,
    category: s.category,
    cd: s.cd,
    owner: s.owner,
    trigger: s.trigger,
    target: s.target,
    vfx: s.vfx ?? CATEGORY_DEFAULT_VFX[s.category] ?? 'petProjectile',
    effects: s.effects,
    tags: s.tags ?? [],
    basePower: s.basePower,
  }));

  const stages = STAGES.map((s) => {
    const resolvedWaves = s.encounters.map((ref) => {
      const enc = resolveEncounter(ref);
      return {
        def: enc.def,
        bossDropPetId: enc.bossDropPetId ?? null,
      };
    });
    return {
      id: s.id,
      chapter: s.chapter,
      index: s.index,
      name: s.name,
      element: s.element,
      type: s.type,
      dropTableId: s.dropTableId,
      difficulty: s.difficulty,
      isBoss: !!s.isBoss,
      starTurnLimit: s.starTurnLimit,
      mechanics: s.mechanics ?? [],
      hintTags: s.hintTags ?? [],
      hintText: s.hintText ?? '',
      displayLabel: s.displayLabel ?? '',
      waves: resolvedWaves,
    };
  });

  return sanitizeNumber({
    meta: {
      exportSchemaVersion: 1,
      baseGameKey: BASE_GAME_KEY,
      petCount: pets.length,
      skillCount: skills.length,
      stageCount: stages.length,
      chapterCount: MAIN_CHAPTER_COUNT,
    },
    cloud: {
      backendBaseUrl: BACKEND_BASE_URL,
      backendPathPrefix: BACKEND_PATH_PREFIX,
      analyticsIngestPath: ANALYTICS_INGEST_PATH,
      baseGameKey: BASE_GAME_KEY,
      cloudSyncSchemaVersion: CLOUD_SYNC_SCHEMA_VERSION,
      cdnBaseUrl: CDN_CONFIG.baseUrl,
      cdnFilePrefix: CDN_CONFIG.filePrefix,
      wxAppId: CDN_CONFIG.appId,
      adUnits: AD_UNITS,
      shareTitles: SHARE_TITLES,
      shareImageDefault: SHARE_IMAGES.default,
      subscribeTemplates: {
        wechat: [...SUBSCRIBE_TEMPLATES.wechat.retention],
        douyin: [...SUBSCRIBE_TEMPLATES.douyin.retention],
      },
    },
    combat: {
      ...COMBAT,
      elements: ELEMENTS,
      orbTypes: ORB_TYPES,
      elementCounters: ELEMENT_COUNTERS,
      skillCharge: {
        sameOrb: CHARGE_SAME_ORB,
        otherOrb: CHARGE_OTHER_ORB,
        turnBase: CHARGE_TURN_BASE,
        perTurnBaseline: CHARGE_PER_TURN_BASELINE,
        turnCapMult: CHARGE_TURN_CAP_MULT,
        startPct: CHARGE_START_PCT,
        hasteChargePct: HASTE_CHARGE_PCT,
      },
      damageGates: {
        tuning: GATE_TUNING,
        voidPierceMatchCount: VOID_PIERCE_MATCH_COUNT,
        voidPierceMult: VOID_PIERCE_MULT,
      },
      petTags: {
        killerMult: KILLER_MULT,
        resistPerPet: RESIST_PER_PET,
        bondTier2: BOND_TIER_2,
        bondTier3: BOND_TIER_3,
        bondBonusCap: BOND_BONUS_CAP,
        elementBond: ELEMENT_BOND,
        roleBond: ROLE_BOND,
      },
    },
    economy: ECONOMY,
    growth: {
      ...GROWTH,
      maxPetStar: MAX_PET_STAR,
      starProfiles: STAR_PROFILES,
      powerCurve: POWER_CURVE,
      tutorialGrace: TUTORIAL_GRACE,
      noviceMercy: NOVICE_MERCY,
    },
    roles: PET_ROLE_PROFILES,
    statUi: STAT_UI,
    attribUi: ATTRIB_UI,
    attribScope: ATTRIB_SCOPE,
    rarities: {
      profiles: RARITY_PROFILES,
      skillPower: RARITY_SKILL_POWER,
      passivePower: RARITY_PASSIVE_POWER,
      attribPower: RARITY_ATTRIB_POWER,
    },
    passives: {
      roleL0: ROLE_PASSIVE_L0,
      roleLadder: ROLE_PASSIVE_LADDER,
      roleStarEffects: ROLE_STAR_EFFECTS,
      skillMasteryMilestones: SKILL_MASTERY_MILESTONES,
      passiveL0UnlockLevel: PASSIVE_L0_UNLOCK.kind === 'level' ? PASSIVE_L0_UNLOCK.level : 5,
      passiveLadderUnlockLevels: PASSIVE_LADDER_UNLOCKS.map((r) => (r.kind === 'level' ? r.level : 15)),
    },
    stageTypes: STAGE_TYPE_PROFILES,
    dropTables: DROP_TABLES,
    mechanics: MECHANICS,
    skillTiers: {
      bonus: SKILL_TIER_BONUS,
      starOverrides: SKILL_STAR_OVERRIDE,
    },
    defaults: {
      team: DEFAULT_TEAM,
      teamSize: TEAM_SIZE,
      initialPetLevel: INITIAL_PET_LEVEL,
      initialPetStar: INITIAL_PET_STAR,
      chapterRewardPet: CHAPTER_REWARD_PET,
      creatureIdMigration: CREATURE_ID_MIGRATION,
      creatureCrSubpackageFrom: CREATURE_CR_SUBPACKAGE_FROM,
      stageStarMigration: STAGE_STAR_MIGRATION,
      chapterNames: CHAPTER_NAME,
      chapterMapDesign: CHAPTER_MAP_DESIGN,
      chapterMapPath: CHAPTER_MAP_PATH,
      chapterMapBundledByCount: CHAPTER_MAP_BUNDLED_BY_COUNT,
      featureGates: FEATURE_GATES,
      skinAdCost: SKIN_AD_COST,
      sidebarLingyuReward: ECONOMY.sidebar.lingyuReward,
      awakenedPetIds: collectAwakenedPetIds(),
    },
    petSkins: PET_SKINS.map((sk) => ({
      ...sk,
      portraitPath: PET_SKIN_ART[sk.id]?.portrait ?? '',
      bodyPath: PET_SKIN_ART[sk.id]?.body ?? '',
    })),
    gachaBanner: CURRENT_BANNER,
    checkin: {
      cycleDays: CHECKIN_CYCLE_DAYS,
      days: CHECKIN_DAYS,
    },
    dailyQuests: {
      activityCap: DAILY_ACTIVITY_CAP,
      firstWinMult: DAILY_FIRST_WIN_MULT,
      quests: DAILY_QUEST_POOL,
      chests: DAILY_ACTIVITY_CHESTS,
    },
    secretRealm: {
      config: SECRET_REALM,
      tiers: REALM_TIERS,
      realms: REALMS,
    },
    tower: {
      config: TOWER,
      coin: TOWER_COIN,
      restHealPct: TOWER_REST_HEAL_PCT,
      branchFromFloor: TOWER_BRANCH_FROM_FLOOR,
      blessTierWeight: BLESS_TIER_WEIGHT,
      blessGuardTierBoost: BLESS_GUARD_TIER_BOOST,
      blessRate: BLESS_RATE,
      blesses: TOWER_BLESSES.map((b) => ({
        id: b.id,
        name: b.name,
        category: b.category,
        tier: b.tier,
        maxStacks: b.maxStacks,
        element: b.element ?? '',
        descs: Array.from({ length: b.maxStacks }, (_, idx) => b.desc(idx + 1)),
      })),
      legacyLineNames: LEGACY_LINE_NAME,
      legacyLineHints: LEGACY_LINE_HINT,
      legacyNodes: TOWER_LEGACY_NODES.map((n) => ({
        id: n.id,
        name: n.name,
        line: n.line,
        costs: n.costs,
        tag: n.tag ?? '',
        descs: Array.from({ length: n.costs.length }, (_, idx) => n.desc(idx + 1)),
      })),
      exchanges: TOWER_EXCHANGES,
      floorKinds: TOWER_FLOOR_KINDS,
      events: TOWER_EVENTS,
    },
    adPlacements: AD_PLACEMENTS,
    adRewardMult: AD_REWARD_MULT,
    eliteMode: ELITE_MODE,
    mobs: MOBS,
    pets,
    skills,
    stages,
  });
}

function buildFormulaVectors() {
  const samplePets = [PETS[0], PETS[2], PETS[4], PETS[6], PETS[8], PETS[16], PETS[24], PETS[99]].filter(Boolean);
  const petStatVectors = samplePets.flatMap((p) =>
    [
      { level: 1, star: 1 },
      { level: 15, star: 2 },
      { level: 35, star: 3 },
      { level: 60, star: 4 },
      { level: 90, star: 5 },
    ].map(({ level, star }) => ({
      petId: p.id,
      level,
      star,
      atk: petAtk(p, level, star),
      hp: petHp(p, level, star),
      rcv: petRcv(p, level, star),
      expToNext: petExpToNext(level),
    })),
  );

  const starterMembers: TeamMember[] = DEFAULT_TEAM.map((id) => ({
    def: PETS.find((p) => p.id === id)!,
    level: 10,
    star: 2,
  }));
  const starterFx = teamEffectAggregate(starterMembers);

  const midMembers: TeamMember[] = [PETS[0], PETS[1], PETS[3], PETS[15], PETS[24]].map((def, i) => ({
    def,
    level: 25 + i * 5,
    star: Math.min(5, 2 + (i % 3)),
  }));
  const midFx = teamEffectAggregate(midMembers);

  const teamVectors = [
    {
      label: 'starter_lv10_s2',
      members: starterMembers.map((m) => ({ petId: m.def.id, level: m.level, star: m.star })),
      teamMaxHp: teamMaxHp(starterMembers),
      teamAtk: teamAtk(starterMembers),
      teamRcv: teamRcv(starterMembers),
      leaderComboBonus: leaderComboBonus(starterMembers),
      perMemberAtk: starterMembers.map((m) => petAtkInTeam(starterMembers, m)),
      perMemberHp: starterMembers.map((m) => petHpInTeam(starterMembers, m)),
      perMemberRcv: starterMembers.map((m) => petRcvInTeam(starterMembers, m)),
      effects: starterFx,
    },
    {
      label: 'mixed_mid',
      members: midMembers.map((m) => ({ petId: m.def.id, level: m.level, star: m.star })),
      teamMaxHp: teamMaxHp(midMembers),
      teamAtk: teamAtk(midMembers),
      teamRcv: teamRcv(midMembers),
      leaderComboBonus: leaderComboBonus(midMembers),
      perMemberAtk: midMembers.map((m) => petAtkInTeam(midMembers, m)),
      perMemberHp: midMembers.map((m) => petHpInTeam(midMembers, m)),
      perMemberRcv: midMembers.map((m) => petRcvInTeam(midMembers, m)),
      effects: midFx,
    },
  ];

  const comboVectors = [1, 2, 3, 5, 6, 7, 10, 11, 15].map((c) => ({
    combo: c,
    mult: comboMultiplier(c),
    multWithBonus: comboMultiplier(c, 0.0285),
    skillFactor: skillComboFactor(c),
  }));

  const damageVectors = [
    {
      atk: 120, matchCount: 3, combo: 1, attackerElement: 'metal' as const, defenderElement: 'wood' as const,
      defenderDef: 50, isCrit: false, critDamage: 0, buffMult: 1, comboBonus: 0,
    },
    {
      atk: 260, matchCount: 4, combo: 5, attackerElement: 'water' as const, defenderElement: 'fire' as const,
      defenderDef: 180, isCrit: true, critDamage: 0.45, buffMult: 1.35, comboBonus: 0.02,
    },
    {
      atk: 450, matchCount: 5, combo: 9, attackerElement: 'wood' as const, defenderElement: 'metal' as const,
      defenderDef: 420, isCrit: false, critDamage: 0, buffMult: 1.2, comboBonus: 0,
    },
  ].map((input) => ({
    input,
    expectedDamage: calcDamage(input),
    matchMult: matchCountMultiplier(input.matchCount),
    elementMult: elementMultiplier(input.attackerElement, input.defenderElement),
    skillElementMult: skillElementMultiplier(input.attackerElement, input.defenderElement),
    defReduction: defenseReduction(input.defenderDef),
  }));

  const healVectors = [
    { teamRcvTotal: 150, heartCount: 3, combo: 2, healBonus: 0 },
    { teamRcvTotal: 420, heartCount: 5, combo: 6, healBonus: 0.35 },
  ].map((h) => ({
    ...h,
    expectedHeal: calcHeal(h.teamRcvTotal, h.heartCount, h.combo, h.healBonus),
  }));

  const stageVectors = ['stage_1_1', 'stage_1_8', 'stage_2_8', 'stage_4_8', 'stage_8_8', 'stage_16_8'].map((id) => {
    const st = STAGES.find((s) => s.id === id)!;
    const wave0 = resolveEncounter(st.encounters[0]).def;
    const lastWave = resolveEncounter(st.encounters[st.encounters.length - 1]).def;
    return {
      stageId: st.id,
      chapter: st.chapter,
      type: st.type,
      starTurnLimit: st.starTurnLimit,
      thresholds: starTurnThresholds(st.starTurnLimit),
      starsAt3Turns: starsFromTurns(3, st.starTurnLimit),
      starsAtLimit: starsFromTurns(st.starTurnLimit, st.starTurnLimit),
      starsOverLimit: starsFromTurns(st.starTurnLimit + 2, st.starTurnLimit),
      wave0Stats: enemyStatsForStage(wave0, st),
      lastWaveStats: enemyStatsForStage(lastWave, st),
      coins3Star: stageCoinReward(st.chapter, 3, st.type),
      drops3Star: stageDrops(st.dropTableId, st.chapter, 3, st.type),
    };
  });

  const economyVectors = {
    recruitPrices: [0, 1, 5, 10, 20].map((n) => ({ count: n, price: recruitPrice(n) })),
    starUpCosts: [1, 2, 3, 4, 5].map((s) => ({ star: s, cost: starUpShardCost(s) })),
    expectedCrit: [
      { critRate: 0.15, critDamage: 0.3, expected: expectedCritFactor(0.15, 0.3) },
      { critRate: 0.5, critDamage: 0, expected: expectedCritFactor(0.5, 0) },
    ],
  };

  return sanitizeNumber({
    petStatVectors,
    teamVectors,
    comboVectors,
    damageVectors,
    healVectors,
    stageVectors,
    economyVectors,
  });
}

function collectAwakenedPetIds(): string[] {
  const dirs = [
    path.resolve(process.cwd(), 'minigame/subpackages/pkg-enemy/images/enemy'),
    path.resolve(process.cwd(), 'minigame/subpackages/pkg-enemy-cr/images/enemy'),
  ];
  const ids = new Set<string>();
  for (const dir of dirs) {
    if (!fs.existsSync(dir)) continue;
    for (const name of fs.readdirSync(dir)) {
      const m = name.match(/^(pet_\d+)_awakened\.png$/);
      if (m) ids.add(m[1]);
    }
  }
  return [...ids].sort();
}

const outDir = path.resolve(process.cwd(), 'unity/Assets/Resources/Data');
const testOutDir = path.resolve(process.cwd(), 'unity/Assets/Tests/EditMode');
fs.mkdirSync(outDir, { recursive: true });
fs.mkdirSync(testOutDir, { recursive: true });

const balance = buildBalancePayload();
const balancePath = path.join(outDir, 'balance.json');
fs.writeFileSync(balancePath, JSON.stringify(balance, null, 2) + '\n', 'utf8');

const vectors = buildFormulaVectors();
const vectorsPath = path.join(testOutDir, 'formula_vectors.json');
fs.writeFileSync(vectorsPath, JSON.stringify(vectors, null, 2) + '\n', 'utf8');
const legacyVectors = path.join(outDir, 'formula_vectors.json');
if (fs.existsSync(legacyVectors)) fs.rmSync(legacyVectors, { force: true });
const legacyVectorsMeta = `${legacyVectors}.meta`;
if (fs.existsSync(legacyVectorsMeta)) fs.rmSync(legacyVectorsMeta, { force: true });

const balanceBytes = fs.statSync(balancePath).size;
const vectorsBytes = fs.statSync(vectorsPath).size;
console.log(
  `[unity:export-balance] OK: pets=${PETS.length}, skills=${SKILL_MAP.size}, stages=${STAGES.length}, `
  + `balance.json=${(balanceBytes / 1024).toFixed(1)}KB, formula_vectors.json=${(vectorsBytes / 1024).toFixed(1)}KB`,
);
