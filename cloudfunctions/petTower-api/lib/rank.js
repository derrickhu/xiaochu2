const { requireUser } = require('./auth');
const { httpError } = require('./http');
const {
  getDb,
  getCollection,
  getRankCollection,
  getMultiRankCollection,
  getRankLikesCollection,
} = require('./db');

const NAME_MAX = 24;
const AVATAR_MAX = 512;
const LEGACY_LIST_MAX = 10;
const MULTI_LIST_MAX = 50;
const MAX_TOWER_FLOOR = 9999;
const MAX_STAGE_CLEARED = 500;
const MAX_STAGE_STARS = 1500;
const MAX_POWER = 99999999;
const MAX_CODEX_COUNT = 200;
const MAX_CODEX_STARS = 1000;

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

function todayKey(now = Date.now()) {
  const d = new Date(now + 8 * 3600 * 1000);
  const y = d.getUTCFullYear();
  const m = String(d.getUTCMonth() + 1).padStart(2, '0');
  const day = String(d.getUTCDate()).padStart(2, '0');
  return `${y}-${m}-${day}`;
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
  const col = getRankCollection(platform);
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
    const mcol = getMultiRankCollection(platform);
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
  const now = Date.now();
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

  const col = getMultiRankCollection(platform);
  let prev = null;
  try {
    prev = await findMultiDoc(col, userId);
  } catch (err) {
    if (isCollectionNotExistError(err)) {
      return { ok: false, skipped: 'collection_not_exist' };
    }
    throw err;
  }

  const now = Date.now();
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

  return { ok: true, towerFloor: finalTowerFloor, stageScore: finalStageScore, power: finalPower, codexScore: finalCodexScore };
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

function toMultiEntry(doc, rank, userId) {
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
    isSelf: !!userId && doc.userId === userId,
  };
}

async function fetchLikedToday(fromUserId, platform, day) {
  if (isDevAccount(fromUserId)) return [];
  try {
    const likesCol = getRankLikesCollection(platform);
    const res = await likesCol.where({ fromUserId, day }).limit(100).get();
    const rows = (res && Array.isArray(res.data)) ? res.data : [];
    return rows.map((r) => String(r.targetUserId || '')).filter(Boolean);
  } catch (err) {
    if (!isCollectionNotExistError(err)) {
      console.warn('[rank] fetchLikedToday warn:', err && err.message ? err.message : err);
    }
    return [];
  }
}

async function handleMultiSubmit(req) {
  const { userId, platform } = await requireUser(req);
  const body = req.body || {};
  return upsertMultiRank(userId, platform, body);
}

async function handleMultiList(req) {
  const { userId, platform } = await requireUser(req);
  const body = req.body || {};
  const board = parseBoard(body.board);
  const limit = Math.min(MULTI_LIST_MAX, Math.max(1, Number(body.limit) || MULTI_LIST_MAX));
  const { scoreField, timeField } = boardSpec(board);
  const day = todayKey();

  try {
    const col = getMultiRankCollection(platform);
    const _ = getDb().command;
    const baseQuery = col.where({ [scoreField]: _.gt(0) });

    const [topRes, meDoc, countRes, likedToday] = await Promise.all([
      baseQuery.orderBy(scoreField, 'desc').orderBy(timeField, 'asc').limit(limit).get(),
      isDevAccount(userId) ? Promise.resolve(null) : findMultiDoc(col, userId),
      baseQuery.count(),
      fetchLikedToday(userId, platform, day),
    ]);

    const rawRows = (topRes && Array.isArray(topRes.data)) ? topRes.data : [];
    const top = [];
    for (const r of rawRows) {
      if (!r || isDevAccount(r.userId)) continue;
      if ((Number(r[scoreField]) || 0) <= 0) continue;
      top.push(toMultiEntry(r, top.length + 1, userId));
    }

    let rank = 0;
    let self = null;
    const myLikes = Math.max(0, Number(meDoc && meDoc.likes) || 0);
    if (meDoc) {
      const myScore = Number(meDoc[scoreField]) || 0;
      if (myScore > 0) {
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
          self = toMultiEntry(meDoc, rank, userId);
        }
      } else {
        self = toMultiEntry(meDoc, 0, userId);
      }
    }

    return {
      board,
      top,
      self,
      rank,
      total: Math.max(top.length, (countRes && countRes.total) || 0),
      myLikes,
      likedToday,
    };
  } catch (err) {
    if (isCollectionNotExistError(err)) {
      return { board, top: [], self: null, rank: 0, total: 0, myLikes: 0, likedToday: [] };
    }
    throw err;
  }
}

async function handleRankLike(req) {
  const { userId, platform } = await requireUser(req);
  const body = req.body || {};
  const targetId = String(body.targetId || '').trim().slice(0, 96);
  if (!targetId) return { ok: true, likes: 0, alreadyLiked: false };
  if (targetId === userId) return { ok: true, likes: 0, selfBlocked: true, alreadyLiked: false };
  if (isDevAccount(userId)) return { ok: true, likes: 0, skipped: 'dev_account', alreadyLiked: false };

  const col = getMultiRankCollection(platform);
  const likesCol = getRankLikesCollection(platform);
  const _ = getDb().command;

  const row = await findMultiDoc(col, targetId);
  if (!row || !row._id) return { ok: true, likes: 0, alreadyLiked: false };
  const currentLikes = Math.max(0, Number(row.likes) || 0);

  const day = todayKey();
  const existed = await likesCol
    .where({ fromUserId: userId, day, targetUserId: targetId })
    .limit(1)
    .get();
  if (existed && Array.isArray(existed.data) && existed.data.length > 0) {
    return { ok: true, likes: currentLikes, alreadyLiked: true };
  }

  try {
    await likesCol.add({
      fromUserId: userId,
      targetUserId: targetId,
      day,
      createdAt: Date.now(),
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

// ════════════ 历史老接口保留（0 破坏性兼容旧客户端） ════════════

async function handleReport(req) {
  const { userId, platform } = await requireUser(req);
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
  const aheadRes = await col.where({ floor: getDb().command.gt(floor) }).count();
  const ahead = Number(aheadRes && aheadRes.total) || 0;
  return toRankRow(doc, ahead + 1, userId);
}

async function handleList(req) {
  const { userId, platform } = await requireUser(req);
  const limit = Math.min(LEGACY_LIST_MAX, Math.max(1, Number((req.body || {}).limit) || LEGACY_LIST_MAX));
  try {
    const col = getRankCollection(platform);
    const res = await col.orderBy('floor', 'desc').limit(limit).get();
    const items = ((res && res.data) || [])
      .map((doc, i) => toRankRow(doc, i + 1, userId))
      .filter((row) => row.floor > 0);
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
  const col = getCollection(platform);
  const res = await col.skip(offset).limit(limit).get();
  const docs = (res && res.data) || [];

  // 同时加载旧通天塔榜中的玩家真实头像昵称，确保历史老玩家回填不丢名片！
  const legacyProfiles = new Map();
  try {
    const oldRes = await getRankCollection(platform).limit(500).get();
    for (const r of ((oldRes && oldRes.data) || [])) {
      if (r && r.userId) legacyProfiles.set(r.userId, r);
    }
  } catch (_) { /* ignore */ }

  let wrote = 0;
  let skipped = 0;
  for (const doc of docs) {
    if (!doc || !doc.userId || isDevAccount(doc.userId)) {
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
    }, { skipLegacyMirror: true });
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
  extractTowerFloor,
  extractRankMetricsFromPayload,
  upsertTowerRank,
  upsertMultiRank,
  removeTowerRank,
  upsertFromPayload,
  handleReport,
  handleList,
  handleMultiSubmit,
  handleMultiList,
  handleRankLike,
  handleBackfill,
};
