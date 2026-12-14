const { httpError } = require('./http');
const { requireUser } = require('./auth');
const { getCollection } = require('./db');
const { getMaxBytes } = require('./config');
const { upsertFromPayload, removeTowerRank, markCheatFlaggedRank } = require('./rank');
const { evaluateSaveIntegrity } = require('./anti-cheat');

function isCollectionNotExistError(error) {
  const msg = String((error && error.message) || error || '');
  return /collection not exist|DATABASE_COLLECTION_NOT_EXIST|ResourceNotFound|Db or Table not exist/i.test(msg);
}

function emptyPullResult(userId, platform) {
  return {
    userId,
    platform,
    exists: false,
    schemaVersion: 0,
    updatedAt: 0,
    payload: {},
    payloadKeys: [],
  };
}

async function handlePull(req) {
  const { userId, platform } = await requireUser(req);
  const col = getCollection(platform);
  let res;
  try {
    res = await col.where({ userId }).limit(1).get();
  } catch (error) {
    if (isCollectionNotExistError(error)) {
      return emptyPullResult(userId, platform);
    }
    throw error;
  }
  const doc = (res && Array.isArray(res.data) && res.data[0]) || null;
  if (!doc) {
    return {
      userId,
      platform,
      exists: false,
      schemaVersion: 0,
      updatedAt: 0,
      payload: {},
      payloadKeys: [],
    };
  }
  return {
    userId,
    platform,
    exists: true,
    schemaVersion: doc.schemaVersion || 0,
    updatedAt: doc.updatedAt || 0,
    payload: doc.payload || {},
    payloadKeys: Array.isArray(doc.payloadKeys) ? doc.payloadKeys : Object.keys(doc.payload || {}),
    clientFingerprint: doc.clientFingerprint || '',
  };
}

async function handlePush(req) {
  const { userId, platform } = await requireUser(req);
  const body = req.body || {};
  const schemaVersion = Number(body.schemaVersion);
  const updatedAt = Number(body.updatedAt);
  const baseRemoteUpdatedAt = Number(body.baseRemoteUpdatedAt || 0);
  const payload = body.payload;
  const clientFingerprint = String(body.clientFingerprint || '').slice(0, 200);
  const force = body.force === true;

  if (!Number.isFinite(schemaVersion) || schemaVersion <= 0) {
    throw httpError(400, 'BAD_SCHEMA', 'schemaVersion 非法');
  }
  if (!Number.isFinite(updatedAt) || updatedAt <= 0) {
    throw httpError(400, 'BAD_UPDATED_AT', 'updatedAt 非法');
  }
  if (!Number.isFinite(baseRemoteUpdatedAt) || baseRemoteUpdatedAt < 0) {
    throw httpError(400, 'BAD_BASE_REMOTE_UPDATED_AT', 'baseRemoteUpdatedAt 非法');
  }
  if (!payload || typeof payload !== 'object' || Array.isArray(payload)) {
    throw httpError(400, 'BAD_PAYLOAD', 'payload 必须是 object');
  }

  const size = Buffer.byteLength(JSON.stringify(payload), 'utf8');
  const maxBytes = getMaxBytes();
  if (size > maxBytes) {
    throw httpError(413, 'PAYLOAD_TOO_LARGE', `payload 超限: ${size}B > ${maxBytes}B`);
  }

  const payloadKeys = [];
  for (const key of Object.keys(payload)) {
    if (typeof payload[key] !== 'string') {
      throw httpError(400, 'BAD_PAYLOAD_VALUE', `payload[${key}] 必须是字符串`);
    }
    payloadKeys.push(key);
  }

  const col = getCollection(platform);
  let existing = null;
  try {
    const existingRes = await col.where({ userId }).limit(1).get();
    existing = (existingRes && Array.isArray(existingRes.data) && existingRes.data[0]) || null;
  } catch (error) {
    if (!isCollectionNotExistError(error)) {
      throw error;
    }
  }
  if (existing && !force) {
    const existingKeys = existing.payload && typeof existing.payload === 'object'
      ? Object.keys(existing.payload)
      : [];
    if (payloadKeys.length === 0 && existingKeys.length > 0) {
      throw httpError(400, 'EMPTY_PAYLOAD', '拒绝以空 payload 覆盖已有云端存档');
    }
    const prevUpdatedAt = Number(existing.updatedAt) || 0;
    if (updatedAt < prevUpdatedAt || baseRemoteUpdatedAt < prevUpdatedAt) {
      throw Object.assign(
        httpError(409, 'STALE_UPDATE', `服务端已有更新版本 remote=${prevUpdatedAt} > local=${updatedAt}, base=${baseRemoteUpdatedAt}`),
        {
          data: {
            remote: {
              schemaVersion: existing.schemaVersion || 0,
              updatedAt: prevUpdatedAt,
              payload: existing.payload || {},
              payloadKeys: Array.isArray(existing.payloadKeys)
                ? existing.payloadKeys
                : Object.keys(existing.payload || {}),
            },
          },
        },
      );
    }
  }

  const mergedPayload = force
    ? { ...payload }
    : {
        ...(existing && existing.payload && typeof existing.payload === 'object' ? existing.payload : {}),
        ...payload,
      };
  const mergedKeys = Object.keys(mergedPayload);
  const mergedSize = Buffer.byteLength(JSON.stringify(mergedPayload), 'utf8');
  if (mergedSize > maxBytes) {
    throw httpError(413, 'PAYLOAD_TOO_LARGE', `payload 合并后超限: ${mergedSize}B > ${maxBytes}B`);
  }

  const now = Date.now();
  const existingFlagged = !!(existing && existing.cheatFlagged === true);
  const integrity = evaluateSaveIntegrity(
    existing && existing.payload ? existing.payload : null,
    mergedPayload,
    { userId, existingCheatFlagged: existingFlagged, force },
  );

  if (!integrity.ok) {
    // 发现干净账号突发非法资源篡改：不覆盖云端合法存档，立即对账号和排行榜打标隔离并拒写 403
    console.warn('[petTower-api] SAVE_INTEGRITY_VIOLATION', userId, integrity.reasons.join(';'));
    try {
      if (existing && existing._id) {
        await col.doc(existing._id).update({
          cheatFlagged: true,
          cheatReasons: integrity.reasons.slice(0, 12),
          cheatFlaggedAt: now,
        });
      }
      await markCheatFlaggedRank(userId, platform, integrity.reasons);
    } catch (flagErr) {
      console.warn('[petTower-api] flag cheat doc warn', (flagErr && flagErr.message) || flagErr);
    }
    throw httpError(403, 'SAVE_INTEGRITY_VIOLATION', '存档数据校验异常，已拒绝同步');
  }

  const mergedReasons = existing && Array.isArray(existing.cheatReasons) ? existing.cheatReasons : [];
  const finalReasons = integrity.reasons.length > 0
    ? Array.from(new Set([...mergedReasons, ...integrity.reasons])).slice(0, 12)
    : mergedReasons;

  const docData = {
    userId,
    platform,
    schemaVersion,
    updatedAt,
    baseRemoteUpdatedAt,
    clientFingerprint,
    payload: mergedPayload,
    payloadKeys: mergedKeys,
    lastWriteAt: now,
    ...(integrity.cheatFlagged
      ? {
          cheatFlagged: true,
          cheatReasons: finalReasons,
          cheatFlaggedAt: (existing && existing.cheatFlaggedAt) || now,
        }
      : {}),
  };

  if (existing && existing._id) {
    await col.doc(existing._id).update(docData);
    if (integrity.cheatFlagged) {
      await markCheatFlaggedRank(userId, platform, finalReasons);
    } else {
      await upsertRankQuietly(userId, platform, mergedPayload, body.rankProfile);
    }
    return {
      userId,
      updatedAt,
      savedAt: now,
      mode: 'update',
      sizeBytes: mergedSize,
      ...(integrity.cheatFlagged ? { shadowed: true } : {}),
    };
  }

  const addRes = await col.add(docData);
  if (integrity.cheatFlagged) {
    await markCheatFlaggedRank(userId, platform, finalReasons);
  } else {
    await upsertRankQuietly(userId, platform, mergedPayload, body.rankProfile);
  }
  return {
    userId,
    updatedAt,
    savedAt: now,
    mode: 'insert',
    sizeBytes: mergedSize,
    _id: addRes && (addRes.id || addRes._id),
    ...(integrity.cheatFlagged ? { shadowed: true } : {}),
  };
}

async function upsertRankQuietly(userId, platform, payload, profile) {
  try {
    await upsertFromPayload(userId, platform, payload, profile);
  } catch (error) {
    console.warn('[petTower-api] towerRank upsert skip', (error && error.message) || error);
  }
}

async function handleWipe(req) {
  const { userId, platform } = await requireUser(req);
  const col = getCollection(platform);
  let deletedSaveDocs = 0;
  try {
    const res = await col.where({ userId }).limit(20).get();
    const docs = (res && Array.isArray(res.data) && res.data) || [];
    for (const doc of docs) {
      if (doc && doc._id) {
        await col.doc(doc._id).remove();
        deletedSaveDocs += 1;
      }
    }
  } catch (error) {
    if (!isCollectionNotExistError(error)) {
      throw error;
    }
  }

  let removedRank = false;
  try {
    removedRank = await removeTowerRank(userId, platform);
  } catch (error) {
    if (!isCollectionNotExistError(error)) {
      console.warn('[petTower-api] wipe rank skip', (error && error.message) || error);
    }
  }

  return {
    wiped: true,
    userId,
    platform,
    deletedSaveDocs,
    removedRank,
    wipedAt: Date.now(),
  };
}

module.exports = {
  handlePull,
  handlePush,
  handleWipe,
};
