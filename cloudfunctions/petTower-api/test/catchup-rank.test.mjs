import { describe, it } from 'vitest';
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const rank = require('../lib/rank.js');
const test = it;

/**
 * 忠实模拟 CloudBase NoSQL 集合查询引擎（支持 where、_.gt/_.lt/_.inc、orderBy、limit、count、add、doc.update/remove）
 * 用于零网络依赖全链路验证 petTower-api 三轨分层榜单与仙友助战接口。
 */
function createMockDb() {
  const tables = new Map();
  let autoId = 1;

  const command = {
    gt: (v) => ({ __op: 'gt', v }),
    lt: (v) => ({ __op: 'lt', v }),
    inc: (v) => ({ __op: 'inc', v }),
  };

  function matchDoc(doc, filter) {
    if (!filter) return true;
    for (const [k, cond] of Object.entries(filter)) {
      const val = doc[k];
      if (cond && typeof cond === 'object' && cond.__op) {
        if (cond.__op === 'gt' && !(Number(val) > Number(cond.v))) return false;
        if (cond.__op === 'lt' && !(Number(val) < Number(cond.v))) return false;
      } else if (val !== cond) {
        return false;
      }
    }
    return true;
  }

  function makeCollection(name) {
    if (!tables.has(name)) tables.set(name, []);
    const rows = tables.get(name);

    function makeQuery(filter = null, orders = [], lim = null, sk = 0) {
      return {
        where: (f) => makeQuery({ ...(filter || {}), ...(f || {}) }, orders, lim, sk),
        orderBy: (field, dir = 'asc') => makeQuery(filter, [...orders, [field, dir]], lim, sk),
        limit: (n) => makeQuery(filter, orders, n, sk),
        skip: (n) => makeQuery(filter, orders, lim, n),
        async get() {
          let out = rows.filter((d) => matchDoc(d, filter)).map((d) => ({ ...d }));
          if (orders.length > 0) {
            out.sort((a, b) => {
              for (const [f, dir] of orders) {
                const av = a[f] ?? 0;
                const bv = b[f] ?? 0;
                if (av !== bv) return dir === 'desc' ? (bv > av ? 1 : -1) : (av > bv ? 1 : -1);
              }
              return 0;
            });
          }
          if (sk > 0) out = out.slice(sk);
          if (lim != null) out = out.slice(0, lim);
          return { data: out };
        },
        async count() {
          return { total: rows.filter((d) => matchDoc(d, filter)).length };
        },
      };
    }

    return {
      ...makeQuery(),
      async add(doc) {
        const saved = { ...doc, _id: doc._id || `${name}_${autoId++}` };
        rows.push(saved);
        return { id: saved._id };
      },
      doc(id) {
        return {
          async update(patch) {
            const target = rows.find((d) => d._id === id);
            if (!target) return { updated: 0 };
            for (const [k, v] of Object.entries(patch)) {
              if (v && typeof v === 'object' && v.__op === 'inc') {
                target[k] = (Number(target[k]) || 0) + Number(v.v);
              } else {
                target[k] = v;
              }
            }
            return { updated: 1 };
          },
          async remove() {
            const idx = rows.findIndex((d) => d._id === id);
            if (idx >= 0) rows.splice(idx, 1);
            return { deleted: idx >= 0 ? 1 : 0 };
          },
        };
      },
    };
  }

  return {
    tables,
    db: { command },
    getCollection: (p) => makeCollection(`save_${p}`),
    getRankCollection: (p) => makeCollection(`legacy_rank_${p}`),
    getMultiRankCollection: (p) => makeCollection(`rank_${p}`),
    getRankLikesCollection: (p) => makeCollection(`rankLikes_${p}`),
  };
}

function installMock(mock, clockRef) {
  rank._setDepsForTest({
    requireUser: async (req) => ({ userId: req.userId, platform: req.platform || 'wx' }),
    getDb: () => mock.db,
    getCollection: mock.getCollection,
    getRankCollection: mock.getRankCollection,
    getMultiRankCollection: mock.getMultiRankCollection,
    getRankLikesCollection: mock.getRankLikesCollection,
    now: () => clockRef.now,
  });
}

test('pure weekKey, weekEndsAtMs, weeklyTier and scope parsing are exact in Beijing time', () => {
  // 2026-12-06 23:59:00+08:00 (Sunday night) -> 2026-W49
  const sunNight = Date.parse('2026-12-06T23:59:00+08:00');
  // 2026-12-07 00:00:01+08:00 (Monday morning) -> 2026-W50
  const monMorning = Date.parse('2026-12-07T00:00:01+08:00');
  assert.equal(rank.currentWeekKey(sunNight), '2026-W49');
  assert.equal(rank.currentWeekKey(monMorning), '2026-W50');
  assert.equal(rank.weekEndsAtMs(sunNight), Date.parse('2026-12-07T00:00:00+08:00'));
  assert.equal(rank.weekEndsAtMs(monMorning), Date.parse('2026-12-14T00:00:00+08:00'));

  assert.equal(rank.computeWeeklyTier(0), 1);
  assert.equal(rank.computeWeeklyTier(2999), 1);
  assert.equal(rank.computeWeeklyTier(3000), 2);
  assert.equal(rank.computeWeeklyTier(14999), 2);
  assert.equal(rank.computeWeeklyTier(15000), 3);

  assert.equal(rank.parseScope(undefined), 'global');
  assert.equal(rank.parseScope('TIER'), 'tier');
  assert.equal(rank.parseScope('COHORT'), 'cohort');
  assert.equal(rank.parseScope('weekly'), 'weekly');
  assert.equal(rank.parseScope('unknown'), 'global');

  assert.equal(rank.computeDivisionTier(0), 1);
  assert.equal(rank.computeDivisionTier(1999), 1);
  assert.equal(rank.computeDivisionTier(2000), 2);
  assert.equal(rank.computeDivisionTier(5999), 2);
  assert.equal(rank.computeDivisionTier(6000), 3);
  assert.equal(rank.computeDivisionTier(14999), 3);
  assert.equal(rank.computeDivisionTier(15000), 4);
});

test('50-player dynamic cohort bucketing isolates newcomers from legacy veterans and locks cohortId forever', async () => {
  const mock = createMockDb();
  const clock = { now: Date.parse('2026-12-06T12:00:00+08:00') };
  installMock(mock, clock);

  try {
    // 1. Backfill 2 historical veterans (cohortId must stay 0)
    await rank.upsertMultiRank('wx:vet_1', 'wx', { towerFloor: 150, power: 45000, name: '开服尊者' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:vet_2', 'wx', { towerFloor: 120, power: 38000, name: '老服宗师' }, { skipLegacyMirror: true, isBackfill: true });

    // 2. Insert 50 real newcomers -> all get cohortId = 1
    for (let i = 1; i <= 50; i++) {
      clock.now += 1000;
      const res = await rank.upsertMultiRank(`wx:new_${i}`, 'wx', {
        towerFloor: i,
        stageCleared: Math.min(48, i),
        power: 1000 + i * 20,
        name: `新秀${i}`,
        leaderPetId: 'pet_001',
        teamIds: ['pet_001'],
        teamLevels: [10],
        teamStars: [1],
      }, { skipLegacyMirror: true });
      assert.equal(res.cohortId, 1, `newcomer #${i} should join cohort 1`);
    }

    // 3. 51st newcomer automatically opens cohortId = 2
    clock.now += 1000;
    const res51 = await rank.upsertMultiRank('wx:new_51', 'wx', {
      towerFloor: 99,
      power: 2800,
      name: '二批领跑者',
    }, { skipLegacyMirror: true });
    assert.equal(res51.cohortId, 2);

    // 4. Re-submitting newcomer #1 must keep cohortId locked at 1!
    const resub = await rank.upsertMultiRank('wx:new_1', 'wx', {
      towerFloor: 55,
      power: 2500,
    }, { skipLegacyMirror: true });
    assert.equal(resub.cohortId, 1);

    // 5. Cohort query for wx:new_1 sees ONLY cohort 1 (50 players, #1 is wx:new_1 with floor 55, ZERO legacy veterans or cohort 2!)
    const cohortList = await rank.handleMultiList({ userId: 'wx:new_1', platform: 'wx', body: { board: 'tower', scope: 'cohort' } });
    assert.equal(cohortList.scope, 'cohort');
    assert.equal(cohortList.cohortId, 1);
    assert.equal(cohortList.isLegacyAccount, false);
    assert.equal(cohortList.total, 50);
    assert.equal(cohortList.rank, 1);
    assert.equal(cohortList.top[0].userId, 'wx:new_1');
    assert.equal(cohortList.top[0].towerFloor, 55);
    assert.ok(cohortList.top.every((r) => r.cohortId === 1), 'cohort list must never leak other cohorts or veterans');

    // 6. Legacy veteran inspecting cohort board gets graceful preview with isLegacyAccount = true
    const vetCohortView = await rank.handleMultiList({ userId: 'wx:vet_1', platform: 'wx', body: { board: 'tower', scope: 'cohort' } });
    assert.equal(vetCohortView.isLegacyAccount, true);
    assert.equal(vetCohortView.cohortId, 2);
    assert.equal(vetCohortView.top[0].userId, 'wx:new_51');

    // 7. Backward-compatible global query (omitted scope) still shows legacy veteran #1 at floor 150!
    const globalList = await rank.handleMultiList({ userId: 'wx:new_1', platform: 'wx', body: { board: 'tower' } });
    assert.equal(globalList.scope, 'global');
    assert.equal(globalList.top[0].userId, 'wx:vet_1');
    assert.equal(globalList.top[0].towerFloor, 150);
  } finally {
    rank._resetDepsForTest();
  }
});

test('weekly 20-player micro-brackets partition by power tier and rank strictly by weekly delta across week rollover', async () => {
  const mock = createMockDb();
  const clock = { now: Date.parse('2026-12-03T10:00:00+08:00') }; // 2026-W49
  installMock(mock, clock);

  try {
    // Fill 20 Tier-1 players in W49 -> all bracket 1; 21st gets bracket 2
    for (let i = 1; i <= 21; i++) {
      const r = await rank.upsertMultiRank(`wx:t1_${i}`, 'wx', {
        towerFloor: 5,
        stageCleared: 8,
        power: 1800,
        name: `新星${i}`,
      }, { skipLegacyMirror: true });
      assert.equal(r.weekKey, '2026-W49');
      assert.equal(r.weeklyTier, 1);
      assert.equal(r.weeklyBracket, i <= 20 ? 1 : 2);
    }

    // Two Tier-3 veterans in W49 (floor 100 and floor 50)
    const vA = await rank.upsertMultiRank('wx:t3_a', 'wx', { towerFloor: 100, power: 25000, name: '老将甲' }, { skipLegacyMirror: true });
    const vB = await rank.upsertMultiRank('wx:t3_b', 'wx', { towerFloor: 50, power: 18000, name: '老将乙' }, { skipLegacyMirror: true });
    assert.equal(vA.weeklyTier, 3);
    assert.equal(vB.weeklyTier, 3);
    assert.equal(vA.weeklyBracket, 1);
    assert.equal(vB.weeklyBracket, 1);

    // Advance 7 days into 2026-W50!
    clock.now = Date.parse('2026-12-10T10:00:00+08:00');
    // Veteran A climbs +3 floors (100 -> 103); Veteran B climbs +8 floors (50 -> 58)
    await rank.upsertMultiRank('wx:t3_a', 'wx', { towerFloor: 103, power: 25500 }, { skipLegacyMirror: true });
    await rank.upsertMultiRank('wx:t3_b', 'wx', { towerFloor: 58, power: 19200 }, { skipLegacyMirror: true });

    const weeklyRes = await rank.handleMultiList({ userId: 'wx:t3_b', platform: 'wx', body: { board: 'tower', scope: 'weekly' } });
    assert.equal(weeklyRes.scope, 'weekly');
    assert.equal(weeklyRes.weekKey, '2026-W50');
    assert.equal(weeklyRes.weeklyTier, 3);
    assert.equal(weeklyRes.top.length, 2);
    // Veteran B (+8) MUST beat Veteran A (+3) even though Veteran A's lifetime floor (103) > Veteran B (58)!
    assert.equal(weeklyRes.top[0].userId, 'wx:t3_b');
    assert.equal(weeklyRes.top[0].weeklyDelta, 8);
    assert.equal(weeklyRes.top[1].userId, 'wx:t3_a');
    assert.equal(weeklyRes.top[1].weeklyDelta, 3);
    assert.equal(weeklyRes.rank, 1);
  } finally {
    rank._resetDepsForTest();
  }
});

test('POST /rank/assist enforces self-block, daily 4x cap, veteran assistCount++, and does not conflict with daily like', async () => {
  const mock = createMockDb();
  const clock = { now: Date.parse('2026-12-06T15:00:00+08:00') };
  installMock(mock, clock);

  try {
    await rank.upsertMultiRank('wx:ace', 'wx', {
      towerFloor: 120,
      power: 32000,
      name: '玄冰尊者',
      leaderPetId: 'pet_006',
      teamIds: ['pet_006', 'pet_002'],
      teamLevels: [60, 55],
      teamStars: [5, 4],
    }, { skipLegacyMirror: true });

    // Self-assist blocked
    const selfRes = await rank.handleRankAssist({ userId: 'wx:ace', platform: 'wx', body: { targetId: 'wx:ace' } });
    assert.equal(selfRes.ok, false);
    assert.equal(selfRes.selfBlocked, true);

    // Dev account skipped cleanly
    const devRes = await rank.handleRankAssist({ userId: 'anon:local', platform: 'wx', body: { targetId: 'wx:ace' } });
    assert.equal(devRes.ok, true);
    assert.equal(devRes.skipped, 'dev_account');

    // Newcomer borrows 4 times (cap = 4)
    for (let i = 1; i <= 4; i++) {
      const r = await rank.handleRankAssist({ userId: 'wx:rookie', platform: 'wx', body: { targetId: 'wx:ace' } });
      assert.equal(r.ok, true);
      assert.equal(r.assistCount, i);
      assert.equal(r.usedToday, i);
      assert.equal(r.remainingToday, 4 - i);
      assert.equal(r.petSnapshot.petId, 'pet_006');
      assert.equal(r.petSnapshot.level, 60);
      assert.equal(r.petSnapshot.star, 5);
    }

    // 5th borrow on the same day is strictly blocked
    const over = await rank.handleRankAssist({ userId: 'wx:rookie', platform: 'wx', body: { targetId: 'wx:ace' } });
    assert.equal(over.ok, false);
    assert.equal(over.limitReached, true);
    assert.equal(over.remainingToday, 0);

    // Borrowing must NOT block liking the same veteran on the same day!
    const likeRes = await rank.handleRankLike({ userId: 'wx:rookie', platform: 'wx', body: { targetId: 'wx:ace' } });
    assert.equal(likeRes.ok, true);
    assert.equal(likeRes.alreadyLiked, false);
    assert.equal(likeRes.likes, 1);

    // Global list reflects veteran's updated assistCount = 4 and likes = 1, and separates likedToday vs assistedToday
    const listRes = await rank.handleMultiList({ userId: 'wx:rookie', platform: 'wx', body: { board: 'tower', scope: 'global' } });
    assert.equal(listRes.top[0].assistCount, 4);
    assert.equal(listRes.top[0].likes, 1);
    assert.deepEqual(listRes.likedToday, ['wx:ace']);
    assert.equal(listRes.assistedToday.length, 4);
  } finally {
    rank._resetDepsForTest();
  }
});

test('4-tier division ranking classifies ALL legacy & new players with zero empty ghost boards and exact promotion targets', async () => {
  const mock = createMockDb();
  const clock = { now: Date.parse('2026-12-06T16:00:00+08:00') };
  installMock(mock, clock);

  try {
    // Seed historical players (isBackfill=true, cohortId=0) across all 4 divisions!
    await rank.upsertMultiRank('wx:d1_a', 'wx', { towerFloor: 3, stageCleared: 12, power: 1100, name: '芽甲' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:d1_b', 'wx', { towerFloor: 5, stageCleared: 18, power: 1850, name: '芽乙' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:d2_a', 'wx', { towerFloor: 15, stageCleared: 36, power: 3400, name: '聚甲' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:d2_b', 'wx', { towerFloor: 24, stageCleared: 48, power: 5200, name: '聚乙' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:d3_a', 'wx', { towerFloor: 62, stageCleared: 96, power: 11500, name: '化甲' }, { skipLegacyMirror: true, isBackfill: true });
    await rank.upsertMultiRank('wx:d4_a', 'wx', { towerFloor: 109, stageCleared: 128, power: 25800, name: '尊甲' }, { skipLegacyMirror: true, isBackfill: true });

    // 1. Tier-1 rookie opening default scope='tier' sees ONLY Tier-1 players (<2000 power), never overwhelmed by 25800 veteran!
    const t1Res = await rank.handleMultiList({ userId: 'wx:d1_a', platform: 'wx', body: { board: 'tower', scope: 'tier' } });
    assert.equal(t1Res.scope, 'tier');
    assert.equal(t1Res.myTier, 1);
    assert.equal(t1Res.viewTier, 1);
    assert.equal(t1Res.divisionName, '灵芽境');
    assert.equal(t1Res.nextTierPower, 2000);
    assert.equal(t1Res.total, 2);
    assert.equal(t1Res.rank, 2);
    assert.equal(t1Res.top[0].userId, 'wx:d1_b');
    assert.equal(t1Res.top[1].userId, 'wx:d1_a');
    assert.ok(t1Res.top.every((r) => r.divisionTier === 1));

    // 2. Tier-1 rookie inspecting Tier-4 (仙尊境) to borrow assist pets sees ONLY >=15000 titans while keeping myTier=1!
    const t4Peek = await rank.handleMultiList({ userId: 'wx:d1_a', platform: 'wx', body: { board: 'power', scope: 'tier', tier: 4 } });
    assert.equal(t4Peek.myTier, 1);
    assert.equal(t4Peek.viewTier, 4);
    assert.equal(t4Peek.divisionName, '仙尊境');
    assert.equal(t4Peek.top.length, 1);
    assert.equal(t4Peek.top[0].userId, 'wx:d4_a');
    assert.equal(t4Peek.rank, 0);

    // 3. Tier-2 mid-game player on power board sees ONLY 2000..5999 peers with exact tierTotal & rank
    const t2Pow = await rank.handleMultiList({ userId: 'wx:d2_a', platform: 'wx', body: { board: 'power', scope: 'tier' } });
    assert.equal(t2Pow.myTier, 2);
    assert.equal(t2Pow.viewTier, 2);
    assert.equal(t2Pow.divisionName, '聚灵境');
    assert.equal(t2Pow.nextTierPower, 6000);
    assert.equal(t2Pow.total, 2);
    assert.equal(t2Pow.rank, 2);
    assert.equal(t2Pow.top[0].userId, 'wx:d2_b');
    assert.equal(t2Pow.top[1].userId, 'wx:d2_a');

    // 4. Unsubmitted newcomer passes myPower=950 -> automatically lands in Tier-1 灵芽境!
    const freshNewbie = await rank.handleMultiList({ userId: 'wx:brand_new', platform: 'wx', body: { board: 'stage', scope: 'tier', myPower: 950 } });
    assert.equal(freshNewbie.myTier, 1);
    assert.equal(freshNewbie.viewTier, 1);
    assert.equal(freshNewbie.top.length, 2);
  } finally {
    rank._resetDepsForTest();
  }
});
