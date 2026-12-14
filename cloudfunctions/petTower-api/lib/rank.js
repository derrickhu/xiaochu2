const { httpError } = require('./http');

let _authMod = null;
let _dbMod = null;
function authMod() {
  if (!_authMod) _authMod = require('./auth');
  return _authMod;
}
function dbMod() {
  if (!_dbMod) _dbMod = require('./db');
  return _dbMod;
}

const _deps = {
  requireUser: (...args) => authMod().requireUser(...args),
  getDb: () => dbMod().getDb(),
  getCollection: (p) => dbMod().getCollection(p),
  getRankCollection: (p) => dbMod().getRankCollection(p),
  getMultiRankCollection: (p) => dbMod().getMultiRankCollection(p),
  getRankLikesCollection: (p) => dbMod().getRankLikesCollection(p),
  now: () => Date.now(),
};

function _setDepsForTest(overrides = {}) {
  Object.assign(_deps, overrides);
}

function _resetDepsForTest() {
  _deps.requireUser = (...args) => authMod().requireUser(...args);
  _deps.getDb = () => dbMod().getDb();
  _deps.getCollection = (p) => dbMod().getCollection(p);
  _deps.getRankCollection = (p) => dbMod().getRankCollection(p);
  _deps.getMultiRankCollection = (p) => dbMod().getMultiRankCollection(p);
  _deps.getRankLikesCollection = (p) => dbMod().getRankLikesCollection(p);
  _deps.now = () => Date.now();
}

const NAME_MAX = 24;
const AVATAR_MAX = 512;
const LEGACY_LIST_MAX = 10;
const MULTI_LIST_MAX = 50;
const COHORT_BATCH_SIZE = 50;
const COHORT_WINDOW_DAYS = 14;
const WEEKLY_BRACKET_SIZE = 20;
const MAX_DAILY_ASSISTS = 4;
const MAX_TOWER_FLOOR = 9999;
const MAX_STAGE_CLEARED = 500;
const MAX_STAGE_STARS = 1500;
const MAX_POWER = 99999999;
const MAX_CODEX_COUNT = 200;
const MAX_CODEX_STARS = 1000;
const BJ_OFFSET_MS = 8 * 3600 * 1000;
const DAY_MS = 24 * 3600 * 1000;

function parseIntClamped(value, maxVal) {
  const n = Number(value);
  if (!Number.isFinite(n) || n <= 0) return 0;
  return Math.min(maxVal, Math.floor(n));
}

function parseFloor(value) {
  return parseIntClamped(value, MAX_TOWER_FLOOR);
}

function isDevAccount(userId) {
  const id = String(userId || '').trim();
  return !id || id.startsWith('anon:');
}

function isCheatFlagged(doc) {
  return !!(doc && doc.cheatFlagged === true);
}

async function isPlayerCheatFlagged(userId, platform) {
  if (!userId || isDevAccount(userId)) return false;
  try {
    const pCol = _deps.getCollection(platform);
    const pRes = await pCol.where({ userId }).limit(1).get();
    const pDoc = pRes && Array.isArray(pRes.data) ? pRes.data[0] : null;
    if (isCheatFlagged(pDoc)) return true;
  } catch (_) { /* ignore missing collection */ }
  try {
    const rCol = _deps.getMultiRankCollection(platform);
    const rDoc = await findMultiDoc(rCol, userId);
    if (isCheatFlagged(rDoc)) return true;
  } catch (_) { /* ignore missing collection */ }
  return false;
}

async function markCheatFlaggedRank(userId, platform, reasons = []) {
  if (!userId || isDevAccount(userId)) return false;
  const now = _deps.now();
  const cleanReasons = Array.isArray(reasons) ? reasons.slice(0, 12) : [];
  try {
    const col = _deps.getMultiRankCollection(platform);
    const prev = await findMultiDoc(col, userId);
    if (prev && prev._id) {
      await col.doc(prev._id).update({
        cheatFlagged: true,
        cheatReasons: cleanReasons,
        cheatFlaggedAt: prev.cheatFlaggedAt || now,
        updatedAt: now,
      });
    }
  } catch (err) {
    if (!isCollectionNotExistError(err)) {
      console.warn('[rank] markCheatFlaggedRank multi warn:', (err && err.message) || err);
    }
  }
  try {
    await removeTowerRank(userId, platform);
  } catch (err) {
    if (!isCollectionNotExistError(err)) {
      console.warn('[rank] markCheatFlaggedRank legacy warn:', (err && err.message) || err);
    }
  }
  return true;
}

function todayKey(now = _deps.now()) {
  const d = new Date(now + BJ_OFFSET_MS);
  const y = d.getUTCFullYear();
  const m = String(d.getUTCMonth() + 1).padStart(2, '0');
  const day = String(d.getUTCDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
}

function currentWeekKey(now = _deps.now()) {
  const d = new Date(now + BJ_OFFSET_MS);
  const dayNum = d.getUTCDay() || 7;
  const thursday = new Date(Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + 4 - dayNum));
  const yearStart = new Date(Date.UTC(thursday.getUTCFullYear(), 0, 1));
  const weekNo = Math.ceil((((thursday - yearStart) / DAY_MS) + 1) / 7);
  return `${thursday.getUTCFullYear()}-W${String(weekNo).padStart(2, '0')}`;
}

function weekEndsAtMs(now = _deps.now()) {
  const d = new Date(now + BJ_OFFSET_MS);
  const dayNum = d.getUTCDay() || 7;
  const daysToNextMon = 8 - dayNum;
  const nextMonBjUtc = Date.UTC(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate() + daysToNextMon);
  return nextMonBjUtc - BJ_OFFSET_MS;
}

const DIVISION_TIERS = [
  { tier: 1, name: '灵芽境', minPower: 0, maxPower: 2000, nextPower: 2000 },
  { tier: 2, name: '聚灵境', minPower: 2000, maxPower: 6000, nextPower: 6000 },
  { tier: 3, name: '化神境', minPower: 6000, maxPower: 15000, nextPower: 15000 },
  { tier: 4, name: '仙尊境', minPower: 15000, maxPower: Number.MAX_SAFE_INTEGER, nextPower: 0 },
];

function computeDivisionTier(power) {
  const p = Math.max(0, Number(power) || 0);
  if (p < 2000) return 1;
  if (p < 6000) return 2;
  if (p < 15000) return 3;
  return 4;
}

function getDivisionSpec(tier) {
  const idx = Math.max(1, Math.min(4, Math.floor(Number(tier) || 1))) - 1;
  return DIVISION_TIERS[idx];
}

function computeWeeklyTier(power) {
  const p = Math.max(0, Number(power) || 0);
  if (p < 3000) return 1;
  if (p < 15000) return 2;
  return 3;
}

function parseScope(raw) {
  const s = String(raw || 'global').trim().toLowerCase();
  if (s === 'tier' || s === 'cohort' || s === 'weekly' || s === 'global') return s;
  return 'global';
}

function computeWeeklyState(prev, curr, weekKey, now) {
  const sameWeek = !!(prev && prev.weekKey === weekKey && Number(prev.weeklyBracket) > 0);
  let baseTower = 0;
  let baseStageCleared = 0;
  let baseStageScore = 0;
  let basePower = 0;
  let baseCodexCount = 0;
  let baseCodexScore = 0;
  let weeklyTier = computeWeeklyTier(curr.finalPower);
  let weeklyBracket = 0;

  if (sameWeek) {
    baseTower = parseIntClamped(prev.weekBaseTower, MAX_TOWER_FLOOR);
    baseStageCleared = parseIntClamped(prev.weekBaseStageCleared, MAX_STAGE_CLEARED);
    baseStageScore = parseIntClamped(prev.weekBaseStageScore, MAX_STAGE_CLEARED * 1000 + MAX_STAGE_STARS);
    basePower = parseIntClamped(prev.weekBasePower, MAX_POWER);
    baseCodexCount = parseIntClamped(prev.weekBaseCodexCount, MAX_CODEX_COUNT);
    baseCodexScore = parseIntClamped(prev.weekBaseCodexScore, MAX_CODEX_COUNT * 1000 + MAX_CODEX_STARS);
    weeklyTier = Math.max(1, Math.min(3, Number(prev.weeklyTier) || computeWeeklyTier(basePower || curr.finalPower)));
    weeklyBracket = Math.max(1, Number(prev.weeklyBracket) || 1);
  } else if (prev) {
    // 跨周首次上报：锁存上周历史最高水位作为本周基线，只比本周净增量
    baseTower = parseIntClamped(prev.towerFloor, MAX_TOWER_FLOOR);
    baseStageCleared = parseIntClamped(prev.stageCleared, MAX_STAGE_CLEARED);
    baseStageScore = parseIntClamped(prev.stageScore, MAX_STAGE_CLEARED * 1000 + MAX_STAGE_STARS)
      || (baseStageCleared * 1000 + parseIntClamped(prev.stageStars, MAX_STAGE_STARS));
    basePower = parseIntClamped(prev.power, MAX_POWER);
    baseCodexCount = parseIntClamped(prev.codexCount, MAX_CODEX_COUNT);
    baseCodexScore = parseIntClamped(prev.codexScore, MAX_CODEX_COUNT * 1000 + MAX_CODEX_STARS)
      || (baseCodexCount * 1000 + parseIntClamped(prev.codexStars, MAX_CODEX_STARS));
    weeklyTier = computeWeeklyTier(basePower > 0 ? basePower : curr.finalPower);
  }

  const prevDeltaTower = sameWeek ? parseIntClamped(prev.weekDeltaTower, MAX_TOWER_FLOOR) : 0;
  const prevDeltaStage = sameWeek ? parseIntClamped(prev.weekDeltaStage, MAX_STAGE_CLEARED * 1000 + MAX_STAGE_STARS) : 0;
  const prevDeltaPower = sameWeek ? parseIntClamped(prev.weekDeltaPower, MAX_POWER) : 0;
  const prevDeltaCodex = sameWeek ? parseIntClamped(prev.weekDeltaCodex, MAX_CODEX_COUNT * 1000 + MAX_CODEX_STARS) : 0;

  const weekDeltaTower = Math.max(0, curr.finalTowerFloor - baseTower);
  const weekDeltaStageCleared = Math.max(0, curr.finalStageCleared - baseStageCleared);
  const weekDeltaStage = Math.max(0, curr.finalStageScore - baseStageScore);
  const weekDeltaPower = Math.max(0, curr.finalPower - basePower);
  const weekDeltaCodexCount = Math.max(0, curr.finalCodexCount - baseCodexCount);
  const weekDeltaCodex = Math.max(0, curr.finalCodexScore - baseCodexScore);

  const weekTowerAt = weekDeltaTower > prevDeltaTower
    ? now
    : ((sameWeek && Number(prev.weekTowerAt)) || (weekDeltaTower > 0 ? now : 0));
  const weekStageAt = weekDeltaStage > prevDeltaStage
    ? now
    : ((sameWeek && Number(prev.weekStageAt)) || (weekDeltaStage > 0 ? now : 0));
  const weekPowerAt = weekDeltaPower > prevDeltaPower
    ? now
    : ((sameWeek && Number(prev.weekPowerAt)) || (weekDeltaPower > 0 ? now : 0));
  const weekCodexAt = weekDeltaCodex > prevDeltaCodex
    ? now
    : ((sameWeek && Number(prev.weekCodexAt)) || (weekDeltaCodex > 0 ? now : 0));

  return {
    needsNewBracket: !sameWeek,
    weekKey,
    weeklyTier,
    weeklyBracket,
    weekBaseTower: baseTower,
    weekBaseStageCleared: baseStageCleared,
    weekBaseStageScore: baseStageScore,
    weekBasePower: basePower,
    weekBaseCodexCount: baseCodexCount,
    weekBaseCodexScore: baseCodexScore,
    weekDeltaTower,
    weekDeltaStageCleared,
    weekDeltaStage,
    weekDeltaPower,
    weekDeltaCodexCount,
    weekDeltaCodex,
    weekTowerAt,
    weekStageAt,
    weekPowerAt,
    weekCodexAt,
  };
}

function isCollectionNotExistError(err) {
  const msg = String((err && (err.message || err.errMsg)) || err || '');
  return /not exist|ResourceNotFound|Db or Table not exist|DATABASE_COLLECTION_NOT_EXIST/i.test(msg);
}

function isDupError(err) {
  const msg = String((err && (err.message || err.errMsg)) || err || '');
  const code = err && (err.code || err.errCode);
  return code === 11000 || code === 'DATABASE_DUPLICATE_KEY' || /E11000|duplicate key|already exists/i.test(msg);
}

function sanitizeName(name) {
  return String(name || '').replace(/[\u0000-\u001f<>]/g, '').trim().replace(/\s+/g, ' ').slice(0, NAME_MAX);
}

function isDefaultName(name) {
  const v = sanitizeName(name);
  return !v || v === '仙灵小萌新' || v === '微信用户' || v === '玩家' || /^仙灵[A-Za-z0-9]{1,6}$/.test(v);
}

function sanitizeAvatar(url) {
  const value = String(url || '').trim();
  if (!/^https?:\/\//i.test(value)) return '';
  return value.slice(0, AVATAR_MAX);
}

function sanitizePetId(raw) {
  const v = String(raw || '').trim();
  return /^[a-zA-Z0-9_\-]{2,40}$/.test(v) ? v : '';
}

function sanitizeTeamIds(raw) {
  if (!Array.isArray(raw)) return [];
  const out = [];
  for (const item of raw) {
    const id = sanitizePetId(item);
    if (id) out.push(id);
    if (out.length >= 5) break;
  }
  return out;
}

function sanitizeIntArray(raw, maxLen, minVal, maxVal) {
  if (!Array.isArray(raw)) return [];
  const out = [];
  for (let i = 0; i < raw.length && i < maxLen; i += 1) {
    const n = Number(raw[i]);
    const clamped = Number.isFinite(n) ? Math.max(minVal, Math.min(maxVal, Math.floor(n))) : minVal;
    out.push(clamped);
  }
  return out;
}

function sanitizeStageLabel(raw) {
  const v = String(raw || '').trim().slice(0, 20);
  return /^\d{1,2}-\d{1,2}$/.test(v) ? v : '';
}

function fallbackName(userId) {
  const tail = String(userId || '').replace(/[^A-Za-z0-9]/g, '').slice(-4);
  return tail ? `仙灵${tail}` : '仙灵师';
}

function extractSaveObjectFromPayload(payload) {
  if (!payload || typeof payload !== 'object' || Array.isArray(payload)) return null;
  for (const raw of Object.values(payload)) {
    if (typeof raw !== 'string') continue;
    if (raw.indexOf('ownedPets') < 0 && raw.indexOf('bestFloor') < 0 && raw.indexOf('stars') < 0) continue;
    try {
      const parsed = JSON.parse(raw);
      if (parsed && typeof parsed === 'object' && !Array.isArray(parsed)) return parsed;
    } catch (_) { /* ignore malformed entry */ }
  }
  return null;
}

function extractTowerFloor(payload) {
  if (!payload || typeof payload !== 'object' || Array.isArray(payload)) return 0;
  for (const raw of Object.values(payload)) {
    if (typeof raw !== 'string' || raw.indexOf('bestFloor') < 0) continue;
    try {
      const save = JSON.parse(raw);
      const floor = parseFloor(save && save.tower && Math.max(Number(save.tower.bestFloor) || 0, Number(save.tower.runReachedFloor) || 0));
      if (floor > 0) return floor;
    } catch (_) { /* fallback regex */ }
    const match = raw.match(/"bestFloor"\s*:\s*(\d+)/);
    if (match) {
      const floor = parseFloor(match[1]);
      if (floor > 0) return floor;
    }
  }
  return 0;
}

/** 从玩家存档 JSON 中自动解析 4 榜指标 + 5 宠阵容（供 save/push 自动同步及历史全服回填）。 */
function extractRankMetricsFromPayload(payload) {
  const save = extractSaveObjectFromPayload(payload);
  const towerFloor = extractTowerFloor(payload);
  if (!save) {
    return {
      towerFloor,
      stageCleared: 0,
      stageStars: 0,
      maxStageLabel: '',
      power: 0,
      codexCount: 0,
      codexStars: 0,
      leaderPetId: '',
      teamIds: [],
      teamLevels: [],
      teamStars: [],
    };
  }

  let stageCleared = 0;
  let stageStars = 0;
  let bestCh = 0;
  let bestIdx = 0;
  if (save.stars && typeof save.stars === 'object') {
    for (const [sid, val] of Object.entries(save.stars)) {
      const st = parseIntClamped(val, 3);
      if (st <= 0) continue;
      if (/_elite$/i.test(sid)) continue;
      stageCleared += 1;
      stageStars += st;
      const m = sid.match(/^stage_(\d+)_(\d+)$/);
      if (m) {
        const ch = Number(m[1]) || 0;
        const idx = Number(m[2]) || 0;
        if (ch > bestCh || (ch === bestCh && idx > bestIdx)) {
          bestCh = ch;
          bestIdx = idx;
        }
      }
    }
  }
  const maxStageLabel = bestCh > 0 ? `${bestCh}-${bestIdx}` : '';

  let codexCount = 0;
  let codexStars = 0;
  const owned = save.ownedPets && typeof save.ownedPets === 'object' ? save.ownedPets : {};
  for (const [, pdata] of Object.entries(owned)) {
    if (!pdata || typeof pdata !== 'object') continue;
    codexCount += 1;
    codexStars += Math.max(1, parseIntClamped(pdata.star || 1, 10));
  }

  const teamIds = sanitizeTeamIds(save.team);
  const teamLevels = [];
  const teamStars = [];
  let approxPower = 0;
  for (const pid of teamIds) {
    const pdata = owned[pid] || {};
    const lv = Math.max(1, Math.min(200, Math.floor(Number(pdata.level) || 1)));
    const star = Math.max(1, Math.min(10, Math.floor(Number(pdata.star) || 1)));
    teamLevels.push(lv);
    teamStars.push(star);
    // 兼容回填估算战力（与客户端精确 TeamPowerRating 同量级，客户端首次上报即精确覆写）
    approxPower += Math.round((160 + lv * 28) * (1 + (star - 1) * 0.24));
  }
  const leaderPetId = teamIds[0] || '';

  return {
    towerFloor,
    stageCleared: Math.min(MAX_STAGE_CLEARED, stageCleared),
    stageStars: Math.min(MAX_STAGE_STARS, stageStars),
    maxStageLabel,
    power: Math.min(MAX_POWER, approxPower),
    codexCount: Math.min(MAX_CODEX_COUNT, codexCount),
    codexStars: Math.min(MAX_CODEX_STARS, codexStars),
    leaderPetId,
    teamIds,
    teamLevels,
    teamStars,
  };
}

// ════════════ 兼容旧版通天塔单榜（/rank/tower & /rank/tower/report） ════════════

async function findRankDoc(userId, platform) {
  const col = _deps.getRankCollection(platform);
  const existingRes = await col.where({ userId }).limit(1).get();
  const existing = existingRes && Array.isArray(existingRes.data) ? existingRes.data[0] : null;
  return { col, existing };
}

async function removeTowerRank(userId, platform) {
  if (!userId) return false;
  let removed = false;
  try {
    const { col, existing } = await findRankDoc(userId, platform);
    if (existing && existing._id) {
      await col.doc(existing._id).remove();
      removed = true;
    }
  } catch (err) {
    if (!isCollectionNotExistError(err)) throw err;
  }
  try {
    const mcol = _deps.getMultiRankCollection(platform);
    const mres = await mcol.where({ userId }).limit(1).get();
    const mdoc = mres && Array.isArray(mres.data) ? mres.data[0] : null;
    if (mdoc && mdoc._id) {
      await mcol.doc(mdoc._id).remove();
      removed = true;
    }
  } catch (err) {
    if (!isCollectionNotExistError(err)) {
      console.warn('[rank] remove multi rank warn:', err && err.message ? err.message : err);
    }
  }
  return removed;
}

async function upsertTowerRank(userId, platform, row) {
  const floor = parseFloor(row && row.floor);
  if (!userId) return false;
  if (floor <= 0) return removeTowerRank(userId, platform);
  const { col, existing } = await findRankDoc(userId, platform);
  if (isCheatFlagged(existing)) return removeTowerRank(userId, platform);
  const now = _deps.now();
  const incomingName = sanitizeName(row && row.name);
  const prevName = existing && existing.name ? sanitizeName(existing.name) : '';
  const name = (!isDefaultName(incomingName) || isDefaultName(prevName))
    ? (incomingName || prevName || fallbackName(userId))
    : prevName;
  const avatarUrl = sanitizeAvatar(row && row.avatarUrl) || (existing && existing.avatarUrl) || '';
  const doc = {
    userId,
    platform,
    floor: Math.max(floor, parseFloor(existing && existing.floor)),
    name,
    avatarUrl,
    updatedAt: now,
  };
  if (existing && existing._id) {
    await col.doc(existing._id).update(doc);
    return true;
  }
  await col.add(doc);
  return true;
}

// ════════════ 旗舰级四榜统一存储与查询（tower / stage / power / codex + 5宠阵容 + 每日防重点赞） ════════════

async function findMultiDoc(col, userId) {
  const res = await col.where({ userId }).limit(1).get();
  return res && Array.isArray(res.data) ? res.data[0] : null;
}

async function upsertMultiRank(userId, platform, data, options = {}) {
  if (!userId) return { ok: false, skipped: 'no_user' };
  if (isDevAccount(userId) && !options.allowDev) {
    return { ok: true, skipped: 'dev_account' };
  }

  const col = _deps.getMultiRankCollection(platform);
  const _ = _deps.getDb().command;
  let prev = null;
  try {
    prev = await findMultiDoc(col, userId);
  } catch (err) {
    if (isCollectionNotExistError(err)) {
      return { ok: false, skipped: 'collection_not_exist' };
    }
    throw err;
  }

  if (isCheatFlagged(prev) || options.cheatFlagged === true) {
    // 已被风控隔离的账号不再刷新公开榜单，同时确保清理旧单榜
    try {
      await removeTowerRank(userId, platform);
    } catch (_) { /* ignore */ }
    return { ok: true, shadowed: true, skipped: 'cheat_flagged' };
  }

  const now = _deps.now();
  const inTowerFloor = parseIntClamped(data.towerFloor ?? data.floor, MAX_TOWER_FLOOR);
  const inStageCleared = parseIntClamped(data.stageCleared ?? data.cleared, MAX_STAGE_CLEARED);
  const inStageStars = parseIntClamped(data.stageStars ?? data.stars, MAX_STAGE_STARS);
  const inPower = parseIntClamped(data.power, MAX_POWER);
  const inCodexCount = parseIntClamped(data.codexCount, MAX_CODEX_COUNT);
  const inCodexStars = parseIntClamped(data.codexStars, MAX_CODEX_STARS);

  const prevTowerFloor = parseIntClamped(prev && prev.towerFloor, MAX_TOWER_FLOOR);
  const finalTowerFloor = Math.max(inTowerFloor, prevTowerFloor);

  const prevStageCleared = parseIntClamped(prev && prev.stageCleared, MAX_STAGE_CLEARED);
  const prevStageStars = parseIntClamped(prev && prev.stageStars, MAX_STAGE_STARS);
  const prevStageScore = parseIntClamped(prev && prev.stageScore, MAX_STAGE_CLEARED * 1000 + MAX_STAGE_STARS)
    || (prevStageCleared * 1000 + prevStageStars);
  const finalStageCleared = Math.max(inStageCleared, prevStageCleared);
  const finalStageStars = Math.max(inStageStars, prevStageStars);
  const finalStageScore = Math.max(finalStageCleared * 1000 + finalStageStars, prevStageScore);

  const prevPower = parseIntClamped(prev && prev.power, MAX_POWER);
  const finalPower = Math.max(inPower, prevPower);

  const prevCodexCount = parseIntClamped(prev && prev.codexCount, MAX_CODEX_COUNT);
  const prevCodexStars = parseIntClamped(prev && prev.codexStars, MAX_CODEX_STARS);
  const prevCodexScore = parseIntClamped(prev && prev.codexScore, MAX_CODEX_COUNT * 1000 + MAX_CODEX_STARS)
    || (prevCodexCount * 1000 + prevCodexStars);
  const finalCodexCount = Math.max(inCodexCount, prevCodexCount);
  const finalCodexStars = Math.max(inCodexStars, prevCodexStars);
  const finalCodexScore = Math.max(finalCodexCount * 1000 + finalCodexStars, prevCodexScore);

  if (finalTowerFloor <= 0 && finalStageScore <= 0 && finalPower <= 0 && finalCodexScore <= 0) {
    return { ok: true, skipped: 'empty_progress' };
  }

  // 同分按先达成时间排前：只有分数创新高才更新对应达成时间戳
  const towerAt = finalTowerFloor > prevTowerFloor
    ? now
    : ((prev && Number(prev.towerAt)) || (finalTowerFloor > 0 ? now : 0));
  const stageAt = finalStageScore > prevStageScore
    ? now
    : ((prev && Number(prev.stageAt)) || (finalStageScore > 0 ? now : 0));
  const powerAt = finalPower > prevPower
    ? now
    : ((prev && Number(prev.powerAt)) || (finalPower > 0 ? now : 0));
  const codexAt = finalCodexScore > prevCodexScore
    ? now
    : ((prev && Number(prev.codexAt)) || (finalCodexScore > 0 ? now : 0));

  const incomingName = sanitizeName(data.name);
  const prevName = prev && prev.name ? sanitizeName(prev.name) : '';
  const finalName = (!isDefaultName(incomingName) || isDefaultName(prevName))
    ? (incomingName || prevName || fallbackName(userId))
    : prevName;
  const finalAvatar = sanitizeAvatar(data.avatarUrl ?? data.avatar) || (prev && sanitizeAvatar(prev.avatarUrl)) || '';

  const incomingStageLabel = sanitizeStageLabel(data.maxStageLabel);
  const prevStageLabel = prev ? sanitizeStageLabel(prev.maxStageLabel) : '';
  const finalStageLabel = (finalStageScore >= prevStageScore && incomingStageLabel)
    ? incomingStageLabel
    : (prevStageLabel || incomingStageLabel);

  const inTeamIds = sanitizeTeamIds(data.teamIds);
  const inTeamLevels = sanitizeIntArray(data.teamLevels, 5, 1, 200);
  const inTeamStars = sanitizeIntArray(data.teamStars, 5, 1, 10);
  const finalTeamIds = inTeamIds.length > 0 ? inTeamIds : ((prev && Array.isArray(prev.teamIds)) ? prev.teamIds : []);
  const finalTeamLevels = inTeamIds.length > 0 ? inTeamLevels : ((prev && Array.isArray(prev.teamLevels)) ? prev.teamLevels : []);
  const finalTeamStars = inTeamIds.length > 0 ? inTeamStars : ((prev && Array.isArray(prev.teamStars)) ? prev.teamStars : []);
  const finalLeaderPetId = sanitizePetId(data.leaderPetId)
    || finalTeamIds[0]
    || (prev && sanitizePetId(prev.leaderPetId))
    || '';

  // 1. 隐式 50 人新秀同期分组（老号与历史回填保持 cohortId = 0 不受打扰；新入榜真实玩家按 50 人自动成组且永久锁定）
  let cohortId = prev ? Math.max(0, Number(prev.cohortId) || 0) : 0;
  let joinedAt = prev ? Math.max(0, Number(prev.joinedAt) || 0) : 0;
  if (!prev && !options.isBackfill) {
    try {
      const cohortCntRes = await col.where({ cohortId: _.gt(0) }).count();
      const cohortPlayers = Math.max(0, Number(cohortCntRes && cohortCntRes.total) || 0);
      cohortId = Math.floor(cohortPlayers / COHORT_BATCH_SIZE) + 1;
    } catch (_) {
      cohortId = 1;
    }
    joinedAt = now;
  }

  // 2. 本周 20 人战力分档微冲榜（仅比本周净增量，跨周自动滚存基线）
  let weeklyFields = {};
  if (!options.isBackfill) {
    const wk = currentWeekKey(now);
    const ws = computeWeeklyState(prev, {
      finalTowerFloor,
      finalStageCleared,
      finalStageScore,
      finalPower,
      finalCodexCount,
      finalCodexScore,
    }, wk, now);
    if (ws.needsNewBracket) {
      try {
        const tierCntRes = await col.where({ weekKey: wk, weeklyTier: ws.weeklyTier }).count();
        const tierPlayers = Math.max(0, Number(tierCntRes && tierCntRes.total) || 0);
        ws.weeklyBracket = Math.floor(tierPlayers / WEEKLY_BRACKET_SIZE) + 1;
      } catch (_) {
        ws.weeklyBracket = 1;
      }
    }
    weeklyFields = {
      weekKey: ws.weekKey,
      weeklyTier: ws.weeklyTier,
      weeklyBracket: ws.weeklyBracket,
      weekBaseTower: ws.weekBaseTower,
      weekBaseStageCleared: ws.weekBaseStageCleared,
      weekBaseStageScore: ws.weekBaseStageScore,
      weekBasePower: ws.weekBasePower,
      weekBaseCodexCount: ws.weekBaseCodexCount,
      weekBaseCodexScore: ws.weekBaseCodexScore,
      weekDeltaTower: ws.weekDeltaTower,
      weekDeltaStageCleared: ws.weekDeltaStageCleared,
      weekDeltaStage: ws.weekDeltaStage,
      weekDeltaPower: ws.weekDeltaPower,
      weekDeltaCodexCount: ws.weekDeltaCodexCount,
      weekDeltaCodex: ws.weekDeltaCodex,
      weekTowerAt: ws.weekTowerAt,
      weekStageAt: ws.weekStageAt,
      weekPowerAt: ws.weekPowerAt,
      weekCodexAt: ws.weekCodexAt,
    };
  }

  const doc = {
    userId,
    platform,
    name: finalName,
    avatarUrl: finalAvatar,
    towerFloor: finalTowerFloor,
    stageCleared: finalStageCleared,
    stageStars: finalStageStars,
    stageScore: finalStageScore,
    maxStageLabel: finalStageLabel,
    power: finalPower,
    codexCount: finalCodexCount,
    codexStars: finalCodexStars,
    codexScore: finalCodexScore,
    leaderPetId: finalLeaderPetId,
    teamIds: finalTeamIds,
    teamLevels: finalTeamLevels,
    teamStars: finalTeamStars,
    likes: Math.max(0, Number(prev && prev.likes) || 0),
    assistCount: Math.max(0, Number(prev && prev.assistCount) || 0),
    cohortId,
    joinedAt,
    ...weeklyFields,
    towerAt,
    stageAt,
    powerAt,
    codexAt,
    updatedAt: now,
  };

  if (prev && prev._id) {
    await col.doc(prev._id).update(doc);
  } else {
    try {
      await col.add(doc);
    } catch (err) {
      if (isDupError(err)) {
        const again = await findMultiDoc(col, userId);
        if (again && again._id) {
          doc.likes = Math.max(doc.likes, Number(again.likes) || 0);
          doc.assistCount = Math.max(doc.assistCount, Number(again.assistCount) || 0);
          if (Number(again.cohortId) > 0) doc.cohortId = Number(again.cohortId);
          if (Number(again.joinedAt) > 0) doc.joinedAt = Number(again.joinedAt);
          await col.doc(again._id).update(doc);
        }
      } else {
        throw err;
      }
    }
  }

  // 双写兼容老版本通天塔单榜集合
  if (finalTowerFloor > 0 && !options.skipLegacyMirror) {
    try {
      await upsertTowerRank(userId, platform, {
        floor: finalTowerFloor,
        name: finalName,
        avatarUrl: finalAvatar,
      });
    } catch (_) { /* ignore legacy mirror failure */ }
  }

  return {
    ok: true,
    towerFloor: finalTowerFloor,
    stageScore: finalStageScore,
    power: finalPower,
    codexScore: finalCodexScore,
    cohortId: doc.cohortId,
    weekKey: doc.weekKey || '',
    weeklyTier: doc.weeklyTier || 0,
    weeklyBracket: doc.weeklyBracket || 0,
  };
}

async function upsertFromPayload(userId, platform, payload, profile) {
  const metrics = extractRankMetricsFromPayload(payload);
  const name = profile && profile.name;
  const avatarUrl = profile && profile.avatarUrl;
  await upsertMultiRank(userId, platform, { ...metrics, name, avatarUrl });
  if (metrics.towerFloor > 0) {
    return upsertTowerRank(userId, platform, { floor: metrics.towerFloor, name, avatarUrl });
  }
  return true;
}

function parseBoard(raw) {
  const b = String(raw || 'tower').trim().toLowerCase();
  if (b === 'stage' || b === 'power' || b === 'codex' || b === 'tower') return b;
  return 'tower';
}

function boardSpec(board) {
  switch (board) {
    case 'stage':
      return { scoreField: 'stageScore', timeField: 'stageAt' };
    case 'power':
      return { scoreField: 'power', timeField: 'powerAt' };
    case 'codex':
      return { scoreField: 'codexScore', timeField: 'codexAt' };
    default:
      return { scoreField: 'towerFloor', timeField: 'towerAt' };
  }
}

function weeklyBoardSpec(board) {
  switch (board) {
    case 'stage':
      return { deltaField: 'weekDeltaStage', displayField: 'weekDeltaStageCleared', timeField: 'weekStageAt' };
    case 'power':
      return { deltaField: 'weekDeltaPower', displayField: 'weekDeltaPower', timeField: 'weekPowerAt' };
    case 'codex':
      return { deltaField: 'weekDeltaCodex', displayField: 'weekDeltaCodexCount', timeField: 'weekCodexAt' };
    default:
      return { deltaField: 'weekDeltaTower', displayField: 'weekDeltaTower', timeField: 'weekTowerAt' };
  }
}

function toMultiEntry(doc, rank, userId, board = 'tower', weekKey = '') {
  const { displayField } = weeklyBoardSpec(board);
  const inSameWeek = !!weekKey && doc.weekKey === weekKey;
  const weeklyDelta = inSameWeek ? Math.max(0, Number(doc[displayField]) || 0) : 0;
  return {
    userId: String(doc.userId || ''),
    rank,
    name: sanitizeName(doc.name) || fallbackName(doc.userId),
    avatarUrl: sanitizeAvatar(doc.avatarUrl),
    towerFloor: parseIntClamped(doc.towerFloor, MAX_TOWER_FLOOR),
    stageCleared: parseIntClamped(doc.stageCleared, MAX_STAGE_CLEARED),
    stageStars: parseIntClamped(doc.stageStars, MAX_STAGE_STARS),
    maxStageLabel: sanitizeStageLabel(doc.maxStageLabel),
    power: parseIntClamped(doc.power, MAX_POWER),
    codexCount: parseIntClamped(doc.codexCount, MAX_CODEX_COUNT),
    codexStars: parseIntClamped(doc.codexStars, MAX_CODEX_STARS),
    leaderPetId: sanitizePetId(doc.leaderPetId) || (Array.isArray(doc.teamIds) && sanitizePetId(doc.teamIds[0])) || '',
    teamIds: sanitizeTeamIds(doc.teamIds),
    teamLevels: sanitizeIntArray(doc.teamLevels, 5, 1, 200),
    teamStars: sanitizeIntArray(doc.teamStars, 5, 1, 10),
    likes: Math.max(0, Number(doc.likes) || 0),
    assistCount: Math.max(0, Number(doc.assistCount) || 0),
    cohortId: Math.max(0, Number(doc.cohortId) || 0),
    divisionTier: computeDivisionTier(doc.power),
    weeklyDelta,
    isSelf: !!userId && doc.userId === userId,
  };
}

async function fetchDailySocialState(fromUserId, platform, day) {
  if (isDevAccount(fromUserId)) return { likedToday: [], assistedToday: [] };
  try {
    const likesCol = _deps.getRankLikesCollection(platform);
    const res = await likesCol.where({ fromUserId, day }).limit(100).get();
    const rows = (res && Array.isArray(res.data)) ? res.data : [];
    const likedToday = [];
    const assistedToday = [];
    for (const r of rows) {
      const tid = String((r && r.targetUserId) || '');
      if (!tid) continue;
      if (r.kind === 'assist') assistedToday.push(tid);
      else likedToday.push(tid);
    }
    return { likedToday, assistedToday };
  } catch (err) {
    if (!isCollectionNotExistError(err)) {
      console.warn('[rank] fetchDailySocialState warn:', err && err.message ? err.message : err);
    }
    return { likedToday: [], assistedToday: [] };
  }
}

async function handleMultiSubmit(req) {
  const { userId, platform } = await _deps.requireUser(req);
  if (await isPlayerCheatFlagged(userId, platform)) {
    await markCheatFlaggedRank(userId, platform);
    return { ok: true, shadowed: true };
  }
  const body = req.body || {};
  return upsertMultiRank(userId, platform, body);
}

async function resolveLatestCohortId(col, _) {
  try {
    const res = await col.where({ cohortId: _.gt(0) }).orderBy('cohortId', 'desc').limit(1).get();
    const row = res && Array.isArray(res.data) ? res.data[0] : null;
    return Math.max(0, Number(row && row.cohortId) || 0);
  } catch (_) {
    return 0;
  }
}

function computeCohortDaysLeft(joinedAt, now) {
  const ts = Number(joinedAt) || 0;
  if (ts <= 0) return COHORT_WINDOW_DAYS;
  const elapsedDays = Math.floor(Math.max(0, now - ts) / DAY_MS);
  return Math.max(0, COHORT_WINDOW_DAYS - elapsedDays);
}

async function handleMultiList(req) {
  const { userId, platform } = await _deps.requireUser(req);
  const body = req.body || {};
  const board = parseBoard(body.board);
  const scope = parseScope(body.scope);
  const limit = Math.min(MULTI_LIST_MAX, Math.max(1, Number(body.limit) || MULTI_LIST_MAX));
  const { scoreField, timeField } = boardSpec(board);
  const now = _deps.now();
  const day = todayKey(now);
  const weekKey = currentWeekKey(now);
  const weekEnds = weekEndsAtMs(now);

  try {
    const col = _deps.getMultiRankCollection(platform);
    const _ = _deps.getDb().command;

    const [meDoc, social] = await Promise.all([
      isDevAccount(userId) ? Promise.resolve(null) : findMultiDoc(col, userId),
      fetchDailySocialState(userId, platform, day),
    ]);

    const myLikes = Math.max(0, Number(meDoc && meDoc.likes) || 0);
    const myCohortId = Math.max(0, Number(meDoc && meDoc.cohortId) || 0);
    const myCohortDaysLeft = myCohortId > 0 ? computeCohortDaysLeft(meDoc && meDoc.joinedAt, now) : COHORT_WINDOW_DAYS;
    const myPower = Math.max(parseIntClamped(meDoc && meDoc.power, MAX_POWER), parseIntClamped(body.myPower, MAX_POWER));
    const myTier = computeDivisionTier(myPower);
    const reqTier = Math.floor(Number(body.tier) || 0);
    const viewTier = (reqTier >= 1 && reqTier <= 4) ? reqTier : myTier;
    const divSpec = getDivisionSpec(viewTier);
    const myDivSpec = getDivisionSpec(myTier);
    const myInWeek = !!(meDoc && meDoc.weekKey === weekKey && Number(meDoc.weeklyBracket) > 0);
    const myWeeklyTier = myInWeek ? Math.max(1, Math.min(3, Number(meDoc.weeklyTier) || 1)) : computeWeeklyTier(myPower);
    const myWeeklyBracket = myInWeek ? Math.max(1, Number(meDoc.weeklyBracket) || 1) : 1;

    // ── 轨道 T：四阶境界多层级分层榜（灵芽境 <2000 / 聚灵境 2000~5999 / 化神境 6000~14999 / 仙尊境 ≥15000）──
    // 全服所有存量玩家与新客 100% 实时分层入榜，零空榜、零冷启动、零历史库迁移，且全采用单字段索引查询！
    if (scope === 'tier') {
      const qualified = [];
      const PAGE_SIZE = 100;
      const MAX_PAGES = 6;
      const isPowerBoard = board === 'power';

      for (let page = 0; page < MAX_PAGES; page += 1) {
        let q;
        if (isPowerBoard) {
          q = viewTier === 4
            ? col.where({ power: _.gt(divSpec.minPower - 1) }).orderBy('power', 'desc')
            : col.where({ power: _.lt(divSpec.maxPower) }).orderBy('power', 'desc');
        } else {
          q = col.where({ [scoreField]: _.gt(0) }).orderBy(scoreField, 'desc');
        }
        const res = await q.skip(page * PAGE_SIZE).limit(PAGE_SIZE).get();
        const rows = (res && Array.isArray(res.data)) ? res.data : [];
        if (rows.length === 0) break;

        let crossedBelowMinPower = false;
        for (const r of rows) {
          if (!r || isDevAccount(r.userId) || isCheatFlagged(r)) continue;
          const sc = Number(r[scoreField]) || 0;
          if (sc <= 0) continue;
          const p = Math.max(0, Number(r.power) || 0);
          if (isPowerBoard && p < divSpec.minPower) {
            crossedBelowMinPower = true;
            break;
          }
          if (computeDivisionTier(p) === viewTier) {
            qualified.push(r);
          }
        }
        if (crossedBelowMinPower || rows.length < PAGE_SIZE) break;
        if (isPowerBoard && qualified.length >= limit && (!meDoc || myTier !== viewTier)) break;
      }

      qualified.sort((a, b) => {
        const ds = (Number(b[scoreField]) || 0) - (Number(a[scoreField]) || 0);
        if (ds !== 0) return ds;
        return (Number(a[timeField]) || 0) - (Number(b[timeField]) || 0);
      });

      const top = qualified.slice(0, limit).map((r, i) => toMultiEntry(r, i + 1, userId, board, weekKey));
      let rank = 0;
      let self = null;
      if (meDoc && myTier === viewTier) {
        const idx = qualified.findIndex((r) => r.userId === userId);
        if (idx >= 0) {
          rank = idx + 1;
          self = toMultiEntry(qualified[idx], rank, userId, board, weekKey);
        } else {
          self = toMultiEntry(meDoc, 0, userId, board, weekKey);
        }
      } else if (meDoc) {
        self = toMultiEntry(meDoc, 0, userId, board, weekKey);
      }

      let tierTotal = qualified.length;
      if (isPowerBoard) {
        try {
          const [aboveMin, aboveMax] = await Promise.all([
            col.where({ power: _.gt(Math.max(0, divSpec.minPower - 1)) }).count(),
            viewTier < 4
              ? col.where({ power: _.gt(divSpec.maxPower - 1) }).count()
              : Promise.resolve({ total: 0 }),
          ]);
          tierTotal = Math.max(
            qualified.length,
            Math.max(0, ((aboveMin && aboveMin.total) || 0) - ((aboveMax && aboveMax.total) || 0)),
          );
        } catch (_) { /* keep scanned count */ }
      }

      return {
        board,
        scope,
        top,
        self,
        rank,
        total: tierTotal,
        myLikes,
        likedToday: social.likedToday,
        assistedToday: social.assistedToday,
        myTier,
        viewTier,
        divisionName: divSpec.name,
        myDivisionName: myDivSpec.name,
        nextTierPower: myDivSpec.nextPower,
        tierMinPower: divSpec.minPower,
        tierMaxPower: viewTier < 4 ? divSpec.maxPower : 0,
        cohortId: myCohortId,
        cohortDaysLeft: myCohortDaysLeft,
        isLegacyAccount: !!(meDoc && myCohortId === 0),
        weekKey,
        weeklyTier: myWeeklyTier,
        weeklyBracket: myWeeklyBracket,
        weekEndsAtMs: weekEnds,
      };
    }

    // ── 轨道 A：新秀同期榜（50 人动态分组，内存精确排序免疫复合索引依赖）──
    if (scope === 'cohort') {
      const isLegacyAccount = !!(meDoc && myCohortId === 0);
      const targetCohortId = myCohortId > 0 ? myCohortId : await resolveLatestCohortId(col, _);
      let rawRows = [];
      if (targetCohortId > 0) {
        const res = await col.where({ cohortId: targetCohortId }).limit(COHORT_BATCH_SIZE + 20).get();
        rawRows = (res && Array.isArray(res.data)) ? res.data : [];
      }
      const qualified = rawRows.filter((r) => r && !isDevAccount(r.userId) && !isCheatFlagged(r) && (Number(r[scoreField]) || 0) > 0);
      qualified.sort((a, b) => {
        const ds = (Number(b[scoreField]) || 0) - (Number(a[scoreField]) || 0);
        if (ds !== 0) return ds;
        return (Number(a[timeField]) || 0) - (Number(b[timeField]) || 0);
      });
      const top = qualified.slice(0, limit).map((r, i) => toMultiEntry(r, i + 1, userId, board, weekKey));
      let rank = 0;
      let self = null;
      if (meDoc && myCohortId > 0 && targetCohortId === myCohortId) {
        const idx = qualified.findIndex((r) => r.userId === userId);
        if (idx >= 0) {
          rank = idx + 1;
          self = toMultiEntry(qualified[idx], rank, userId, board, weekKey);
        } else {
          self = toMultiEntry(meDoc, 0, userId, board, weekKey);
        }
      } else if (meDoc) {
        self = toMultiEntry(meDoc, 0, userId, board, weekKey);
      }

      return {
        board,
        scope,
        top,
        self,
        rank,
        total: qualified.length,
        myLikes,
        likedToday: social.likedToday,
        assistedToday: social.assistedToday,
        myTier,
        viewTier: myTier,
        divisionName: myDivSpec.name,
        myDivisionName: myDivSpec.name,
        nextTierPower: myDivSpec.nextPower,
        cohortId: targetCohortId,
        cohortDaysLeft: myCohortDaysLeft,
        isLegacyAccount,
        weekKey,
        weeklyTier: myWeeklyTier,
        weeklyBracket: myWeeklyBracket,
        weekEndsAtMs: weekEnds,
      };
    }

    // ── 轨道 B：本周 20 人战力分档微冲榜（仅比本周净增量，人人都有争冠机会）──
    if (scope === 'weekly') {
      const { deltaField, timeField: wTimeField } = weeklyBoardSpec(board);
      const res = await col
        .where({ weekKey, weeklyTier: myWeeklyTier, weeklyBracket: myWeeklyBracket })
        .limit(WEEKLY_BRACKET_SIZE * 2)
        .get();
      const rawRows = (res && Array.isArray(res.data)) ? res.data : [];
      const members = rawRows.filter((r) => r && !isDevAccount(r.userId) && !isCheatFlagged(r));
      members.sort((a, b) => {
        const dd = (Number(b[deltaField]) || 0) - (Number(a[deltaField]) || 0);
        if (dd !== 0) return dd;
        const atA = Number(a[wTimeField]) || Number.MAX_SAFE_INTEGER;
        const atB = Number(b[wTimeField]) || Number.MAX_SAFE_INTEGER;
        if (atA !== atB) return atA - atB;
        return (Number(b[scoreField]) || 0) - (Number(a[scoreField]) || 0);
      });
      const top = members.slice(0, Math.min(limit, WEEKLY_BRACKET_SIZE)).map((r, i) => toMultiEntry(r, i + 1, userId, board, weekKey));
      let rank = 0;
      let self = null;
      const myIdx = members.findIndex((r) => r.userId === userId);
      if (myIdx >= 0) {
        rank = myIdx + 1;
        self = toMultiEntry(members[myIdx], rank, userId, board, weekKey);
      } else if (meDoc) {
        self = toMultiEntry(meDoc, 0, userId, board, weekKey);
      }

      return {
        board,
        scope,
        top,
        self,
        rank,
        total: members.length,
        myLikes,
        likedToday: social.likedToday,
        assistedToday: social.assistedToday,
        myTier,
        viewTier: myTier,
        divisionName: myDivSpec.name,
        myDivisionName: myDivSpec.name,
        nextTierPower: myDivSpec.nextPower,
        cohortId: myCohortId,
        cohortDaysLeft: myCohortDaysLeft,
        isLegacyAccount: !!(meDoc && myCohortId === 0),
        weekKey,
        weeklyTier: myWeeklyTier,
        weeklyBracket: myWeeklyBracket,
        weekEndsAtMs: weekEnds,
      };
    }

    // ── 轨道 C：全服荣耀殿堂（默认，100% 向下兼容旧版客户端；自动过滤 cheatFlagged 风控账号）──
    const baseQuery = col.where({ [scoreField]: _.gt(0) });
    const fetchLimit = Math.min(100, limit + 15);
    const [topRes, countRes] = await Promise.all([
      baseQuery.orderBy(scoreField, 'desc').orderBy(timeField, 'asc').limit(fetchLimit).get(),
      baseQuery.count(),
    ]);

    const rawRows = (topRes && Array.isArray(topRes.data)) ? topRes.data : [];
    const top = [];
    for (const r of rawRows) {
      if (!r || isDevAccount(r.userId) || isCheatFlagged(r)) continue;
      if ((Number(r[scoreField]) || 0) <= 0) continue;
      top.push(toMultiEntry(r, top.length + 1, userId, board, weekKey));
      if (top.length >= limit) break;
    }

    let rank = 0;
    let self = null;
    if (meDoc) {
      const myScore = Number(meDoc[scoreField]) || 0;
      if (myScore > 0 && !isCheatFlagged(meDoc)) {
        const at = top.findIndex((r) => r.isSelf);
        if (at >= 0) {
          rank = at + 1;
          self = top[at];
        } else {
          const myTime = Number(meDoc[timeField]) || 0;
          const [higher, earlier] = await Promise.all([
            col.where({ [scoreField]: _.gt(myScore) }).count(),
            col.where({ [scoreField]: myScore, [timeField]: _.lt(myTime) }).count(),
          ]);
          rank = ((higher && higher.total) || 0) + ((earlier && earlier.total) || 0) + 1;
          self = toMultiEntry(meDoc, rank, userId, board, weekKey);
        }
      } else {
        self = toMultiEntry(meDoc, 0, userId, board, weekKey);
      }
    }

    return {
      board,
      scope,
      top,
      self,
      rank,
      total: Math.max(top.length, (countRes && countRes.total) || 0),
      myLikes,
      likedToday: social.likedToday,
      assistedToday: social.assistedToday,
      myTier,
      viewTier: myTier,
      divisionName: myDivSpec.name,
      myDivisionName: myDivSpec.name,
      nextTierPower: myDivSpec.nextPower,
      cohortId: myCohortId,
      cohortDaysLeft: myCohortDaysLeft,
      isLegacyAccount: !!(meDoc && myCohortId === 0),
      weekKey,
      weeklyTier: myWeeklyTier,
      weeklyBracket: myWeeklyBracket,
      weekEndsAtMs: weekEnds,
    };
  } catch (err) {
    if (isCollectionNotExistError(err)) {
      return {
        board,
        scope,
        top: [],
        self: null,
        rank: 0,
        total: 0,
        myLikes: 0,
        likedToday: [],
        assistedToday: [],
        cohortId: 0,
        cohortDaysLeft: COHORT_WINDOW_DAYS,
        isLegacyAccount: false,
        weekKey,
        weeklyTier: 1,
        weeklyBracket: 1,
        weekEndsAtMs: weekEnds,
      };
    }
    throw err;
  }
}

async function handleRankLike(req) {
  const { userId, platform } = await _deps.requireUser(req);
  const body = req.body || {};
  const targetId = String(body.targetId || '').trim().slice(0, 96);
  if (!targetId) return { ok: true, likes: 0, alreadyLiked: false };
  if (targetId === userId) return { ok: true, likes: 0, selfBlocked: true, alreadyLiked: false };
  if (isDevAccount(userId)) return { ok: true, likes: 0, skipped: 'dev_account', alreadyLiked: false };

  const col = _deps.getMultiRankCollection(platform);
  const likesCol = _deps.getRankLikesCollection(platform);
  const _ = _deps.getDb().command;

  const row = await findMultiDoc(col, targetId);
  if (!row || !row._id) return { ok: true, likes: 0, alreadyLiked: false };
  const currentLikes = Math.max(0, Number(row.likes) || 0);

  const day = todayKey();
  const existed = await likesCol
    .where({ fromUserId: userId, day, targetUserId: targetId })
    .limit(10)
    .get();
  const existedRows = (existed && Array.isArray(existed.data)) ? existed.data : [];
  if (existedRows.some((r) => !r.kind || r.kind === 'like')) {
    return { ok: true, likes: currentLikes, alreadyLiked: true };
  }

  try {
    await likesCol.add({
      fromUserId: userId,
      targetUserId: targetId,
      day,
      kind: 'like',
      createdAt: _deps.now(),
    });
  } catch (err) {
    if (isDupError(err)) {
      return { ok: true, likes: currentLikes, alreadyLiked: true };
    }
    throw err;
  }

  await col.doc(row._id).update({ likes: _.inc(1) });
  return { ok: true, likes: currentLikes + 1, alreadyLiked: false };
}

/** 仙友助战：借用榜上大佬王牌灵宠并原子累计对方助战人气值（复用 rankLikes 集合 kind='assist'，零缺集合风险）。 */
async function handleRankAssist(req) {
  const { userId, platform } = await _deps.requireUser(req);
  const body = req.body || {};
  const targetId = String(body.targetId || '').trim().slice(0, 96);
  if (!targetId) return { ok: false, error: 'missing_target', remainingToday: MAX_DAILY_ASSISTS };
  if (targetId === userId) return { ok: false, selfBlocked: true, remainingToday: MAX_DAILY_ASSISTS };
  if (isDevAccount(userId)) return { ok: true, skipped: 'dev_account', assistCount: 0, remainingToday: MAX_DAILY_ASSISTS };

  const col = _deps.getMultiRankCollection(platform);
  const likesCol = _deps.getRankLikesCollection(platform);
  const _ = _deps.getDb().command;
  const now = _deps.now();
  const day = todayKey(now);

  const row = await findMultiDoc(col, targetId);
  if (!row || !row._id) return { ok: false, notFound: true, remainingToday: MAX_DAILY_ASSISTS };

  let usedToday = 0;
  try {
    const usedRes = await likesCol.where({ fromUserId: userId, day, kind: 'assist' }).limit(20).get();
    usedToday = (usedRes && Array.isArray(usedRes.data)) ? usedRes.data.length : 0;
  } catch (err) {
    if (!isCollectionNotExistError(err)) throw err;
  }

  if (usedToday >= MAX_DAILY_ASSISTS) {
    return {
      ok: false,
      limitReached: true,
      usedToday,
      maxDaily: MAX_DAILY_ASSISTS,
      remainingToday: 0,
    };
  }

  const teamIds = sanitizeTeamIds(row.teamIds);
  const teamLevels = sanitizeIntArray(row.teamLevels, 5, 1, 200);
  const teamStars = sanitizeIntArray(row.teamStars, 5, 1, 10);
  const petId = sanitizePetId(row.leaderPetId) || teamIds[0] || '';
  if (!petId) {
    return { ok: false, noPet: true, remainingToday: Math.max(0, MAX_DAILY_ASSISTS - usedToday) };
  }
  const petIdx = Math.max(0, teamIds.indexOf(petId));
  const petLevel = teamLevels[petIdx] || teamLevels[0] || 1;
  const petStar = teamStars[petIdx] || teamStars[0] || 1;

  try {
    await likesCol.add({
      fromUserId: userId,
      targetUserId: targetId,
      day,
      kind: 'assist',
      petId,
      createdAt: now,
    });
  } catch (err) {
    if (!isCollectionNotExistError(err)) throw err;
  }

  const currentAssists = Math.max(0, Number(row.assistCount) || 0);
  await col.doc(row._id).update({ assistCount: _.inc(1) });

  return {
    ok: true,
    assistCount: currentAssists + 1,
    usedToday: usedToday + 1,
    maxDaily: MAX_DAILY_ASSISTS,
    remainingToday: Math.max(0, MAX_DAILY_ASSISTS - usedToday - 1),
    petSnapshot: {
      petId,
      level: petLevel,
      star: petStar,
      ownerId: targetId,
      ownerName: sanitizeName(row.name) || fallbackName(targetId),
    },
  };
}

// ════════════ 历史老接口保留（0 破坏性兼容旧客户端） ════════════

async function handleReport(req) {
  const { userId, platform } = await _deps.requireUser(req);
  if (await isPlayerCheatFlagged(userId, platform)) {
    await markCheatFlaggedRank(userId, platform);
    return { ok: true, floor: 0, removed: true, shadowed: true };
  }
  const body = req.body || {};
  const floor = parseFloor(body.floor);
  await upsertTowerRank(userId, platform, {
    floor,
    name: body.name,
    avatarUrl: body.avatarUrl,
  });
  if (floor > 0) {
    try {
      await upsertMultiRank(userId, platform, {
        towerFloor: floor,
        name: body.name,
        avatarUrl: body.avatarUrl,
      }, { skipLegacyMirror: true });
    } catch (_) { /* ignore */ }
  }
  return { ok: true, floor, removed: floor <= 0 };
}

function toRankRow(doc, rank, userId) {
  return {
    rank,
    name: sanitizeName(doc.name) || fallbackName(doc.userId),
    floor: parseFloor(doc.floor),
    avatarUrl: sanitizeAvatar(doc.avatarUrl),
    isSelf: !!userId && doc.userId === userId,
  };
}

async function resolveSelfRow(col, userId) {
  const selfRes = await col.where({ userId }).limit(1).get();
  const doc = selfRes && Array.isArray(selfRes.data) ? selfRes.data[0] : null;
  const floor = parseFloor(doc && doc.floor);
  if (!doc || floor <= 0) return null;
  const aheadRes = await col.where({ floor: _deps.getDb().command.gt(floor) }).count();
  const ahead = Number(aheadRes && aheadRes.total) || 0;
  return toRankRow(doc, ahead + 1, userId);
}

async function handleList(req) {
  const { userId, platform } = await _deps.requireUser(req);
  const limit = Math.min(LEGACY_LIST_MAX, Math.max(1, Number((req.body || {}).limit) || LEGACY_LIST_MAX));
  try {
    const col = _deps.getRankCollection(platform);
    const res = await col.orderBy('floor', 'desc').limit(limit + 10).get();
    const items = [];
    for (const doc of ((res && res.data) || [])) {
      if (!doc || isDevAccount(doc.userId) || isCheatFlagged(doc)) continue;
      const row = toRankRow(doc, items.length + 1, userId);
      if (row.floor > 0) {
        items.push(row);
        if (items.length >= limit) break;
      }
    }
    const self = items.find((row) => row.isSelf) || await resolveSelfRow(col, userId);
    return { items, self: self || null };
  } catch (error) {
    if (isCollectionNotExistError(error)) {
      return { items: [], self: null };
    }
    throw error;
  }
}

async function handleBackfill(req) {
  if (req.raw && req.raw.httpMethod) {
    throw httpError(403, 'FORBIDDEN', 'backfill 不能走网关');
  }
  const body = req.body || {};
  const platform = String(body.platform || 'wx');
  const offset = Math.max(0, Number(body.offset) || 0);
  const limit = Math.min(200, Math.max(20, Number(body.limit) || 120));
  const col = _deps.getCollection(platform);
  const res = await col.skip(offset).limit(limit).get();
  const docs = (res && res.data) || [];

  // 同时加载旧通天塔榜中的玩家真实头像昵称，确保历史老玩家回填不丢名片！
  const legacyProfiles = new Map();
  try {
    const oldRes = await _deps.getRankCollection(platform).limit(500).get();
    for (const r of ((oldRes && oldRes.data) || [])) {
      if (r && r.userId) legacyProfiles.set(r.userId, r);
    }
  } catch (_) { /* ignore */ }

  let wrote = 0;
  let skipped = 0;
  for (const doc of docs) {
    if (!doc || !doc.userId || isDevAccount(doc.userId) || isCheatFlagged(doc)) {
      skipped += 1;
      continue;
    }
    const metrics = extractRankMetricsFromPayload(doc.payload);
    const legacy = legacyProfiles.get(doc.userId);
    if (legacy) {
      metrics.towerFloor = Math.max(metrics.towerFloor, parseFloor(legacy.floor));
    }
    if (metrics.towerFloor <= 0 && metrics.stageCleared <= 0 && metrics.power <= 0 && metrics.codexCount <= 0) {
      skipped += 1;
      continue;
    }
    await upsertMultiRank(doc.userId, platform, {
      ...metrics,
      name: legacy && legacy.name,
      avatarUrl: legacy && legacy.avatarUrl,
    }, { skipLegacyMirror: true, isBackfill: true });
    wrote += 1;
  }

  return {
    platform,
    offset,
    scanned: docs.length,
    wrote,
    skipped,
    nextOffset: docs.length < limit ? null : offset + docs.length,
    done: docs.length < limit,
  };
}

module.exports = {
  DIVISION_TIERS,
  COHORT_BATCH_SIZE,
  COHORT_WINDOW_DAYS,
  WEEKLY_BRACKET_SIZE,
  MAX_DAILY_ASSISTS,
  todayKey,
  currentWeekKey,
  weekEndsAtMs,
  computeDivisionTier,
  getDivisionSpec,
  computeWeeklyTier,
  computeWeeklyState,
  parseScope,
  extractTowerFloor,
  extractRankMetricsFromPayload,
  upsertTowerRank,
  upsertMultiRank,
  removeTowerRank,
  markCheatFlaggedRank,
  isCheatFlagged,
  upsertFromPayload,
  handleReport,
  handleList,
  handleMultiSubmit,
  handleMultiList,
  handleRankLike,
  handleRankAssist,
  handleBackfill,
  _setDepsForTest,
  _resetDepsForTest,
};
