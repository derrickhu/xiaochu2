import test from 'node:test';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const antiCheat = require('../lib/anti-cheat.js');
const rank = require('../lib/rank.js');

function wrapSave(obj) {
  return { petTower_save_v2: JSON.stringify(obj) };
}

function makeCleanSave(overrides = {}) {
  return {
    version: 10,
    coins: 120000,
    lingyu: 3200,
    tickets: 15,
    universalShards: 800,
    exp: 50000,
    checkin: { totalDays: 72, streak: 72 },
    tower: { bestFloor: 115 },
    stars: { stage_1_1: 3, stage_20_8: 3 },
    ownedPets: {
      pet_002: { level: 90, star: 5, shards: 30 },
      pet_026: { level: 99, star: 5, shards: 45 },
    },
    ...overrides,
  };
}

test('legitimate 72-day hardcore player passes save integrity with zero false positives', () => {
  const prev = wrapSave(makeCleanSave());
  const next = wrapSave(makeCleanSave({
    coins: 145000,
    lingyu: 4100,
    tickets: 24,
    universalShards: 880,
    exp: 110000,
    tower: { bestFloor: 130 },
  }));
  const res = antiCheat.evaluateSaveIntegrity(prev, next, { userId: 'wx:real_hardcore_72d' });
  assert.equal(res.ok, true);
  assert.equal(res.cheatFlagged, false);
  assert.equal(res.reasons.length, 0);
});

test('PC tampered save with massive ticket/lingyu/5-star jump is rejected (ok=false, cheatFlagged=true)', () => {
  const prev = wrapSave(makeCleanSave({ checkin: { totalDays: 12 }, lingyu: 800, tickets: 5, universalShards: 80 }));
  const hackedPets = {};
  for (let i = 1; i <= 100; i += 1) {
    hackedPets[`pet_${String(i).padStart(3, '0')}`] = { level: i <= 9 ? 99 : 1, star: 5, shards: i === 58 ? 6400 : 120 };
  }
  const hacked = wrapSave(makeCleanSave({
    checkin: { totalDays: 12 },
    coins: 1351009,
    lingyu: 206593,
    tickets: 1204,
    universalShards: 22608,
    ownedPets: hackedPets,
  }));

  const res = antiCheat.evaluateSaveIntegrity(prev, hacked, { userId: 'wx:cheater_pc' });
  assert.equal(res.ok, false);
  assert.equal(res.cheatFlagged, true);
  assert.ok(res.reasons.some((r) => r.startsWith('abs_lingyu:')));
  assert.ok(res.reasons.some((r) => r.startsWith('abs_tickets:')));
  assert.ok(res.reasons.some((r) => r.startsWith('delta_fiveStars:')));
  assert.ok(res.reasons.some((r) => r.startsWith('impossible_star_rate:')));
});

test('first-time push with impossible absolute resources is shadow-flagged for leaderboard exclusion', () => {
  const hacked = wrapSave(makeCleanSave({
    checkin: { totalDays: 5 },
    lingyu: 150000,
    tickets: 999,
  }));
  const res = antiCheat.evaluateSaveIntegrity(null, hacked, { userId: 'wx:offline_hack_first_push' });
  assert.equal(res.cheatFlagged, true);
  assert.ok(res.reasons.length >= 2);
});

test('already-flagged account stays sticky cheatFlagged even on small subsequent updates', () => {
  const prev = wrapSave(makeCleanSave());
  const next = wrapSave(makeCleanSave({ coins: 120100 }));
  const res = antiCheat.evaluateSaveIntegrity(prev, next, {
    userId: 'wx:flagged_account',
    existingCheatFlagged: true,
  });
  assert.equal(res.cheatFlagged, true);
});

test('anon dev account is exempt from anti-cheat rejection', () => {
  const prev = wrapSave(makeCleanSave());
  const next = wrapSave(makeCleanSave({ lingyu: 999999, tickets: 9999 }));
  const res = antiCheat.evaluateSaveIntegrity(prev, next, { userId: 'anon:dev_smoke' });
  assert.equal(res.ok, true);
  assert.equal(res.cheatFlagged, false);
});

test('rank.handleMultiList excludes cheatFlagged docs from global, tier, cohort, and weekly boards', async () => {
  const rows = [
    {
      _id: 'c1',
      userId: 'wx:cheater',
      name: '仙灵小萌新',
      power: 153169,
      towerFloor: 151,
      stageCleared: 192,
      stageStars: 576,
      stageScore: 192576,
      codexCount: 100,
      codexStars: 500,
      codexScore: 100500,
      cohortId: 1,
      weekKey: rank.currentWeekKey(),
      weeklyTier: 3,
      weeklyBracket: 1,
      weekDeltaPower: 100000,
      cheatFlagged: true,
    },
    {
      _id: 'r1',
      userId: 'wx:real1',
      name: '胡桂平',
      power: 102042,
      towerFloor: 130,
      stageCleared: 145,
      stageStars: 433,
      stageScore: 145433,
      codexCount: 97,
      codexStars: 162,
      codexScore: 97162,
      cohortId: 1,
      weekKey: rank.currentWeekKey(),
      weeklyTier: 3,
      weeklyBracket: 1,
      weekDeltaPower: 12000,
    },
  ];

  const makeMockCol = (list) => {
    const queryObj = (items) => ({
      where: () => queryObj(items),
      orderBy: (field, dir) => {
        const sorted = [...items].sort((a, b) => ((Number(b[field]) || 0) - (Number(a[field]) || 0)) * (dir === 'asc' ? -1 : 1));
        return queryObj(sorted);
      },
      skip: (n) => queryObj(items.slice(n)),
      limit: (n) => queryObj(items.slice(0, n)),
      get: async () => ({ data: items }),
      count: async () => ({ total: items.length }),
    });
    return {
      where: (cond) => {
        if (cond && cond.userId) return queryObj(list.filter((x) => x.userId === cond.userId));
        return queryObj(list);
      },
      doc: () => ({ update: async () => ({}), remove: async () => ({}) }),
      add: async () => ({ id: 'new' }),
    };
  };

  rank._setDepsForTest({
    requireUser: async () => ({ userId: 'wx:real1', platform: 'wx' }),
    getDb: () => ({ command: { gt: (v) => ({ $gt: v }), lt: (v) => ({ $lt: v }), inc: (v) => v } }),
    getMultiRankCollection: () => makeMockCol(rows),
    getRankLikesCollection: () => makeMockCol([]),
  });

  try {
    for (const scope of ['global', 'tier', 'cohort', 'weekly']) {
      const res = await rank.handleMultiList({ body: { board: 'power', scope } });
      assert.equal(res.top.length, 1, `scope=${scope} must exclude cheatFlagged user`);
      assert.equal(res.top[0].userId, 'wx:real1', `scope=${scope} #1 must be real player`);
      assert.equal(res.top[0].rank, 1);
    }
  } finally {
    rank._resetDepsForTest();
  }
});
