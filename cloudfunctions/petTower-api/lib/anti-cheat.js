'use strict';

/**
 * 服务端存档与排行榜反作弊风控引擎（P0）：
 * - 防 PC 微信本地存档 / 内存篡改（单次增量暴涨拦截 + 绝对不可能资源上限拦截）
 * - 命中异常的账号：
 *   1. 对干净老存档的突发非法跃迁直接拒绝写入（HTTP 403 SAVE_INTEGRITY_VIOLATION），防止外挂覆盖干净存档；
 *   2. 永久打标 cheatFlagged=true，自动移出全服四榜与旧通天塔榜（幽灵沙盒隔离，保护真实玩家榜首体验）。
 * - 研发/GM 白名单（PETTOWER_GM_USER_IDS / anon:）与显式 force 同步可按需豁免。
 */

const SAVE_KEY = 'petTower_save_v2';

const LIMITS = {
  // 单次 push 合法净增量天花板（覆盖一键领满全里程碑/新秀礼/扫荡，同时秒杀改档刷资源）
  maxDeltaTickets: 60,
  maxDeltaLingyu: 8000,
  maxDeltaUniversalShards: 500,
  maxDeltaCoins: 300000,
  maxDeltaExp: 600000,
  maxDeltaFiveStarPets: 10,
  maxDeltaSinglePetShards: 500,
  maxDeltaNormalStagesCleared: 32,
  maxDeltaTowerFloor: 65,

  // 绝对资源/进度天花板（拦截首次推送即篡改的离线外挂存档）
  maxAbsTickets: 500,
  maxAbsLingyu: 100000,
  maxAbsUniversalShards: 8000,
  maxAbsCoins: 5000000,
  maxAbsSinglePetShards: 1500,

  // 异常成长速率红线（12 天全图鉴 100 只 5★ 等明显非自然账号）
  earlyDaysThreshold: 30,
  earlyDaysMaxFiveStars: 40,
  midDaysThreshold: 90,
  midDaysMaxFiveStars: 80,
};

function parseGmAllowlist() {
  const raw = String(process.env.PETTOWER_GM_USER_IDS || '').trim();
  if (!raw) return new Set();
  return new Set(
    raw
      .split(',')
      .map((s) => s.trim())
      .filter(Boolean),
  );
}

function isExemptUser(userId) {
  const id = String(userId || '').trim();
  if (!id || id.startsWith('anon:')) return true;
  return parseGmAllowlist().has(id);
}

function parseSaveFromPayload(payload) {
  if (!payload || typeof payload !== 'object') return null;
  let raw = payload[SAVE_KEY];
  if (!raw) {
    for (const k of Object.keys(payload)) {
      const v = payload[k];
      if (typeof v === 'string' && v.includes('"ownedPets"')) {
        raw = v;
        break;
      }
      if (v && typeof v === 'object' && v.ownedPets) {
        return v;
      }
    }
  }
  if (!raw) return null;
  if (typeof raw === 'object') return raw;
  if (typeof raw !== 'string') return null;
  try {
    const parsed = JSON.parse(raw);
    return parsed && typeof parsed === 'object' ? parsed : null;
  } catch (_) {
    return null;
  }
}

function extractSaveSnapshot(save) {
  if (!save || typeof save !== 'object') return null;
  const toInt = (v) => {
    const n = Number(v);
    return Number.isFinite(n) ? Math.floor(n) : 0;
  };

  const owned = save.ownedPets && typeof save.ownedPets === 'object' ? save.ownedPets : {};
  let fiveStarCount = 0;
  let maxSinglePetShards = 0;
  const petShards = {};
  for (const pid of Object.keys(owned)) {
    const p = owned[pid];
    if (!p || typeof p !== 'object') continue;
    if (toInt(p.star) >= 5) fiveStarCount += 1;
    const sh = Math.max(0, toInt(p.shards));
    petShards[pid] = sh;
    if (sh > maxSinglePetShards) maxSinglePetShards = sh;
  }

  const stars = save.stars && typeof save.stars === 'object' ? save.stars : {};
  let normalCleared = 0;
  for (const sid of Object.keys(stars)) {
    if (!sid.endsWith('_elite') && toInt(stars[sid]) > 0) {
      normalCleared += 1;
    }
  }

  const totalDays = Math.max(0, toInt(save.checkin && save.checkin.totalDays));
  const bestFloor = Math.max(0, toInt(save.tower && save.tower.bestFloor));

  return {
    tickets: toInt(save.tickets),
    lingyu: toInt(save.lingyu),
    universalShards: toInt(save.universalShards),
    coins: toInt(save.coins),
    exp: toInt(save.exp),
    fiveStarCount,
    maxSinglePetShards,
    petShards,
    normalCleared,
    bestFloor,
    totalDays,
  };
}

/**
 * 评估一次云存档写入是否触发反作弊规则。
 * 返回：
 * {
 *   ok: boolean,            // false 表示发现新异常（应对干净账号拒写 403）
 *   cheatFlagged: boolean,  // true 表示账号已标黑（含历史遗留标黑），禁止入公开排行榜
 *   reasons: string[],
 *   snapshot: object|null,
 * }
 */
function evaluateSaveIntegrity(prevPayload, nextPayload, options = {}) {
  const userId = options.userId || '';
  const existingCheatFlagged = options.existingCheatFlagged === true;
  const force = options.force === true;

  if (isExemptUser(userId)) {
    return { ok: true, cheatFlagged: false, reasons: [], snapshot: null };
  }

  const nextSave = parseSaveFromPayload(nextPayload);
  const next = extractSaveSnapshot(nextSave);
  if (!next) {
    return { ok: true, cheatFlagged: existingCheatFlagged, reasons: [], snapshot: null };
  }

  const prevSave = parseSaveFromPayload(prevPayload);
  const prev = extractSaveSnapshot(prevSave);
  const reasons = [];

  // 1. 负数或溢出异常
  if (next.tickets < 0 || next.lingyu < 0 || next.universalShards < 0 || next.coins < 0) {
    reasons.push(`negative_currency:tickets=${next.tickets},lingyu=${next.lingyu},univ=${next.universalShards},coins=${next.coins}`);
  }

  // 2. 绝对不可能资源/进度上限
  if (next.tickets > LIMITS.maxAbsTickets) {
    reasons.push(`abs_tickets:${next.tickets}>${LIMITS.maxAbsTickets}`);
  }
  if (next.lingyu > LIMITS.maxAbsLingyu) {
    reasons.push(`abs_lingyu:${next.lingyu}>${LIMITS.maxAbsLingyu}`);
  }
  if (next.universalShards > LIMITS.maxAbsUniversalShards) {
    reasons.push(`abs_universalShards:${next.universalShards}>${LIMITS.maxAbsUniversalShards}`);
  }
  if (next.coins > LIMITS.maxAbsCoins) {
    reasons.push(`abs_coins:${next.coins}>${LIMITS.maxAbsCoins}`);
  }
  if (next.maxSinglePetShards > LIMITS.maxAbsSinglePetShards) {
    reasons.push(`abs_pet_shards:${next.maxSinglePetShards}>${LIMITS.maxAbsSinglePetShards}`);
  }
  if (next.totalDays <= LIMITS.earlyDaysThreshold && next.fiveStarCount >= LIMITS.earlyDaysMaxFiveStars) {
    reasons.push(`impossible_star_rate:days=${next.totalDays},fiveStars=${next.fiveStarCount}`);
  } else if (next.totalDays <= LIMITS.midDaysThreshold && next.fiveStarCount >= LIMITS.midDaysMaxFiveStars) {
    reasons.push(`impossible_star_rate:days=${next.totalDays},fiveStars=${next.fiveStarCount}`);
  }

  // 3. 相对上次云端合法快照的单次暴涨拦截（force 覆盖不跑 delta，仅跑绝对上限）
  if (prev && !force && !existingCheatFlagged) {
    const dTickets = next.tickets - prev.tickets;
    const dLingyu = next.lingyu - prev.lingyu;
    const dUniv = next.universalShards - prev.universalShards;
    const dCoins = next.coins - prev.coins;
    const dExp = next.exp - prev.exp;
    const dFiveStars = next.fiveStarCount - prev.fiveStarCount;
    const dStages = next.normalCleared - prev.normalCleared;
    const dFloor = next.bestFloor - prev.bestFloor;

    if (dTickets > LIMITS.maxDeltaTickets) {
      reasons.push(`delta_tickets:+${dTickets}>${LIMITS.maxDeltaTickets}`);
    }
    if (dLingyu > LIMITS.maxDeltaLingyu) {
      reasons.push(`delta_lingyu:+${dLingyu}>${LIMITS.maxDeltaLingyu}`);
    }
    if (dUniv > LIMITS.maxDeltaUniversalShards) {
      reasons.push(`delta_universalShards:+${dUniv}>${LIMITS.maxDeltaUniversalShards}`);
    }
    if (dCoins > LIMITS.maxDeltaCoins) {
      reasons.push(`delta_coins:+${dCoins}>${LIMITS.maxDeltaCoins}`);
    }
    if (dExp > LIMITS.maxDeltaExp) {
      reasons.push(`delta_exp:+${dExp}>${LIMITS.maxDeltaExp}`);
    }
    if (dFiveStars > LIMITS.maxDeltaFiveStarPets) {
      reasons.push(`delta_fiveStars:+${dFiveStars}>${LIMITS.maxDeltaFiveStarPets}`);
    }
    if (dStages > LIMITS.maxDeltaNormalStagesCleared) {
      reasons.push(`delta_stages:+${dStages}>${LIMITS.maxDeltaNormalStagesCleared}`);
    }
    if (dFloor > LIMITS.maxDeltaTowerFloor) {
      reasons.push(`delta_towerFloor:+${dFloor}>${LIMITS.maxDeltaTowerFloor}`);
    }

    for (const pid of Object.keys(next.petShards)) {
      const prevSh = prev.petShards[pid] || 0;
      const dSh = next.petShards[pid] - prevSh;
      if (dSh > LIMITS.maxDeltaSinglePetShards) {
        reasons.push(`delta_pet_shards:${pid}:+${dSh}>${LIMITS.maxDeltaSinglePetShards}`);
        break;
      }
    }
  }

  const cheatFlagged = existingCheatFlagged || reasons.length > 0;
  // 若已有干净旧存档，新触发异常则拒绝覆盖（ok=false）；若已是标黑幽灵账号，允许其留在沙盒内但不入公开榜
  const shouldReject = !existingCheatFlagged && reasons.length > 0 && !!prev;

  return {
    ok: !shouldReject,
    cheatFlagged,
    reasons,
    snapshot: next,
  };
}

module.exports = {
  LIMITS,
  isExemptUser,
  parseSaveFromPayload,
  extractSaveSnapshot,
  evaluateSaveIntegrity,
};
