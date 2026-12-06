const crypto = require('node:crypto');
const jwt = require('jsonwebtoken');
const { httpError } = require('./http');
const {
  getGameKey,
  getScopedGameKey,
  gameKeyUpper,
  getJwtSecret: readJwtSecret,
  getTtlSec,
  getPlatformCredential,
} = require('./config');

const SUPPORTED_PLATFORMS = new Set(['wx', 'dy', 'tap', 'hw', 'ks', 'anon']);
const DEVICE_ID_PLATFORMS = new Set(['hw', 'anon']);
const PLATFORM_ALIASES = {
  wx: 'wx',
  weixin: 'wx',
  wechat: 'wx',
  dy: 'dy',
  tt: 'dy',
  toutiao: 'dy',
  douyin: 'dy',
  tap: 'tap',
  taptap: 'tap',
  hw: 'hw',
  huawei: 'hw',
  ks: 'ks',
  kuaishou: 'ks',
  anon: 'anon',
  local: 'anon',
  h5: 'anon',
};
const DEFAULT_PUBLISH_VERIFY_URL =
  'https://rosa-env-d7grf78r5dbd37323.service.tcloudbase.com/publish-auth/v1/auth/verify';
const publishVerifyCache = new Map(); // sha256(token) -> { user, expMs }

function normalizePlatformCode(rawPlatform, userId) {
  const fromField = PLATFORM_ALIASES[String(rawPlatform || '').trim().toLowerCase()];
  if (fromField) return fromField;
  const prefix = String(userId || '').split(':')[0].trim().toLowerCase();
  return PLATFORM_ALIASES[prefix] || prefix;
}

function getPublishVerifyUrl() {
  return String(process.env.PUBLISH_VERIFY_URL || DEFAULT_PUBLISH_VERIFY_URL).trim();
}

function getPublishJwtSecret() {
  return String(process.env.PUBLISH_JWT_SECRET || '').trim();
}

function getJwtSecret() {
  const secret = readJwtSecret();
  if (!secret) {
    throw httpError(500, 'NO_JWT_SECRET', `${gameKeyUpper()}_JWT_SECRET 未配置`);
  }
  return secret;
}

async function handleLogin(req) {
  const body = req.body || {};
  const platform = String(body.platform || '').toLowerCase();
  if (!SUPPORTED_PLATFORMS.has(platform)) {
    throw httpError(400, 'BAD_PLATFORM', `unsupported platform: ${platform}`);
  }

  let platformUid = '';
  let wxSessionKey = '';
  if (platform === 'wx') {
    const wxSession = await wxCode2Session(body.code);
    platformUid = wxSession.openid;
    wxSessionKey = wxSession.session_key || '';
  } else if (platform === 'dy') {
    platformUid = await ttCode2Openid(body.code);
  } else if (platform === 'tap') {
    const tapSession = await tapCode2Session(body.code);
    platformUid = tapSession.openid;
  } else if (platform === 'ks') {
    platformUid = await ksCode2Openid(body.code);
  } else if (platform === 'hw') {
    const playerId = String(body.playerId || '').trim();
    const anonId = String(body.anonId || '').trim();
    const id = playerId || anonId;
    if (!id) throw httpError(400, 'NO_HW_ID', '华为 playerId / anonId 缺失');
    if (!/^[A-Za-z0-9_\-:.]{8,128}$/.test(id)) {
      throw httpError(400, 'BAD_HW_ID', '华为帐号 id 非法');
    }
    platformUid = id;
  } else if (DEVICE_ID_PLATFORMS.has(platform)) {
    const id = String(body.anonId || '').trim();
    if (!id) throw httpError(400, 'NO_ANON_ID', 'anonId 缺失');
    if (!/^[A-Za-z0-9_\-:.]{8,128}$/.test(id)) {
      throw httpError(400, 'BAD_ANON_ID', 'anonId 非法');
    }
    platformUid = id;
  }

  const userId = `${platform}:${platformUid}`;
  if (platform === 'wx' && wxSessionKey) {
    try {
      await require('./game-club').upsertWxSession(userId, wxSessionKey);
    } catch (error) {
      console.warn('[auth] upsertWxSession warn:', (error && error.message) || error);
    }
  }
  const ttlSec = getTtlSec();
  const scopedGameKey = getScopedGameKey(platform);
  const now = Math.floor(Date.now() / 1000);
  const token = jwt.sign(
    { sub: userId, plt: platform, gk: scopedGameKey, iat: now },
    getJwtSecret(),
    { expiresIn: ttlSec },
  );

  return {
    token,
    userId,
    platform,
    gameKey: scopedGameKey,
    baseGameKey: getGameKey(),
    expiresAt: (now + ttlSec) * 1000,
    ttlSec,
  };
}

function resolveVerifiedPublishClaims(claims) {
  const userId = String((claims && (claims.sub || claims.user_id)) || '').trim();
  if (!userId || !userId.includes(':')) {
    throw httpError(401, 'BAD_TOKEN', 'publish-auth token sub 非法');
  }

  const tokenGameKey = String((claims && (claims.game_key || claims.gameKey)) || '').trim();
  const expectedBase = getGameKey().toLowerCase();
  if (tokenGameKey && tokenGameKey.toLowerCase() !== expectedBase) {
    throw httpError(
      401,
      'BAD_TOKEN',
      `publish-auth token game_key=${tokenGameKey} 与当前 GAME_KEY=${expectedBase} 不匹配`,
    );
  }

  const platform = normalizePlatformCode(claims && claims.platform, userId);
  if (!SUPPORTED_PLATFORMS.has(platform)) {
    throw httpError(401, 'BAD_TOKEN', `publish-auth token platform=${platform} 不受支持`);
  }

  const userPrefix = userId.split(':')[0].toLowerCase();
  if (userPrefix !== platform) {
    throw httpError(401, 'BAD_TOKEN', `publish-auth token userId 前缀(${userPrefix})与平台(${platform})不一致`);
  }

  return {
    userId,
    platform,
    gameKey: getScopedGameKey(platform),
    openId: String((claims && claims.open_id) || ''),
    unionId: String((claims && claims.union_id) || ''),
    authSource: 'publish-auth',
  };
}

async function verifyPublishAuthToken(token) {
  const localPublishSecret = getPublishJwtSecret();
  if (localPublishSecret) {
    let payload;
    try {
      payload = jwt.verify(token, localPublishSecret);
    } catch (error) {
      throw httpError(401, 'BAD_TOKEN', error && error.message ? error.message : 'publish-auth token 无效');
    }
    return resolveVerifiedPublishClaims(payload);
  }

  const cacheKey = crypto.createHash('sha256').update(token).digest('hex');
  const now = Date.now();
  const cached = publishVerifyCache.get(cacheKey);
  if (cached && cached.expMs > now) {
    return cached.user;
  }

  const verifyUrl = getPublishVerifyUrl();
  if (typeof fetch !== 'function') {
    throw httpError(500, 'NO_FETCH', '当前 Node 运行时不支持 fetch，无法校验 publish-auth token');
  }

  let res;
  let data = null;
  try {
    res = await fetch(verifyUrl, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Authorization: `Bearer ${token}`,
      },
      body: JSON.stringify({ token }),
    });
    const text = await res.text();
    try { data = JSON.parse(text); } catch (_) { data = null; }
  } catch (error) {
    throw httpError(503, 'PUBLISH_VERIFY_UNAVAILABLE', `publish-auth 校验不可达: ${(error && error.message) || error}`);
  }

  if (!res.ok || !data || data.ok !== true) {
    throw httpError(401, 'BAD_TOKEN', (data && data.error) || `publish-auth verify HTTP ${res.status}`);
  }

  const claims = data.claims || data.payload || data;
  const user = resolveVerifiedPublishClaims(claims);
  const tokenExpMs = typeof claims.exp === 'number' && claims.exp > 0 ? claims.exp * 1000 : now + 300000;
  publishVerifyCache.set(cacheKey, {
    user,
    expMs: Math.min(tokenExpMs, now + 300000),
  });
  if (publishVerifyCache.size > 500) {
    publishVerifyCache.clear();
  }
  return user;
}

/**
 * 双模鉴权（100% 兼容老 PixiJS 客户端 JWT + 新 publish_sdk publish-auth JWT）：
 * 1. 先尝试以 PETTOWER_JWT_SECRET 验签（老客户端零额外开销）；
 * 2. 若签名不属于 PETTOWER_JWT_SECRET，则校验 publish-auth 签发的统一登录 JWT，
 *    将 platform (wechat/douyin/kuaishou/anon) 归一化回 wx/dy/ks/anon，精准命中原有存档集合与 userId。
 */
async function requireUser(req) {
  const authHeader = (req.headers && req.headers.authorization) || '';
  const match = /^Bearer\s+(.+)$/i.exec(authHeader);
  if (!match) throw httpError(401, 'NO_TOKEN', '缺少 Authorization: Bearer <token>');
  const token = match[1].trim();

  const legacySecret = readJwtSecret();
  if (legacySecret) {
    try {
      const payload = jwt.verify(token, legacySecret);
      const userId = payload && payload.sub;
      if (!userId || typeof userId !== 'string' || !userId.includes(':')) {
        throw httpError(401, 'BAD_TOKEN', 'token sub 非法');
      }
      const platform = normalizePlatformCode(payload.plt, userId);
      const currentGameKey = getScopedGameKey(platform);
      if (payload.gk && String(payload.gk).toLowerCase() !== currentGameKey.toLowerCase()) {
        throw httpError(
          401,
          'BAD_TOKEN',
          `token gameKey=${payload.gk} 与当前 scoped GAME_KEY=${currentGameKey} 不匹配`,
        );
      }
      return { userId, platform, gameKey: currentGameKey, authSource: 'legacy' };
    } catch (error) {
      if (error && error.status === 401) throw error;
      if (error && error.name === 'TokenExpiredError') {
        throw httpError(401, 'BAD_TOKEN', error.message || 'token 已过期');
      }
      // 签名不匹配时尝试作为 publish-auth 统一登录 JWT 校验
    }
  }

  return verifyPublishAuthToken(token);
}

async function wxCode2Session(code) {
  const appid = getPlatformCredential('wx', 'APPID');
  const secret = getPlatformCredential('wx', 'SECRET');
  if (!appid || !secret) throw httpError(500, 'NO_WX_CFG', `${gameKeyUpper()}_WX_APPID/${gameKeyUpper()}_WX_SECRET 未配置`);
  if (!code) throw httpError(400, 'NO_CODE', 'wx code 缺失');
  const url = `https://api.weixin.qq.com/sns/jscode2session?appid=${encodeURIComponent(appid)}&secret=${encodeURIComponent(secret)}&js_code=${encodeURIComponent(code)}&grant_type=authorization_code`;
  const data = await httpGetJson(url);
  if (!data || !data.openid) {
    throw httpError(401, 'WX_LOGIN_FAIL', `wx code2session 失败: ${JSON.stringify(data || {})}`);
  }
  return {
    openid: data.openid,
    session_key: typeof data.session_key === 'string' ? data.session_key : '',
  };
}

async function ttCode2Openid(code) {
  const appid = getPlatformCredential('tt', 'APPID');
  const secret = getPlatformCredential('tt', 'SECRET');
  if (!appid || !secret) throw httpError(500, 'NO_TT_CFG', `${gameKeyUpper()}_TT_APPID/${gameKeyUpper()}_TT_SECRET 未配置`);
  if (!code) throw httpError(400, 'NO_CODE', 'dy code 缺失');
  const data = await httpPostJson('https://developer.toutiao.com/api/apps/v2/jscode2session', { appid, secret, code });
  if (!data || data.err_no !== 0 || !data.data || !data.data.openid) {
    throw httpError(401, 'TT_LOGIN_FAIL', `dy code2session 失败: ${JSON.stringify(data || {})}`);
  }
  return data.data.openid;
}

async function ksCode2Openid(code) {
  const appid = getPlatformCredential('ks', 'APPID');
  const secret = getPlatformCredential('ks', 'SECRET');
  if (!appid || !secret) {
    throw httpError(500, 'NO_KS_CFG', `${gameKeyUpper()}_KS_APPID/${gameKeyUpper()}_KS_SECRET 未配置`);
  }
  if (!code) throw httpError(400, 'NO_CODE', 'ks code 缺失');
  const url = `https://open.kuaishou.com/game/minigame/jscode2session?app_id=${encodeURIComponent(appid)}&app_secret=${encodeURIComponent(secret)}&js_code=${encodeURIComponent(code)}&grant_type=authorization_code`;
  const data = await httpGetJson(url);
  const openId = data && (data.open_id || data.openId);
  if (!openId) {
    throw httpError(401, 'KS_LOGIN_FAIL', `ks code2session 失败: ${JSON.stringify(data || {})}`);
  }
  return openId;
}

async function tapCode2Session(code) {
  const appid = getPlatformCredential('tap', 'APPID');
  const secret = getPlatformCredential('tap', 'SECRET');
  if (!appid || !secret) throw httpError(500, 'NO_TAP_CFG', `${gameKeyUpper()}_TAP_APPID/${gameKeyUpper()}_TAP_SECRET 未配置`);
  if (!code) throw httpError(400, 'NO_CODE', 'tap code 缺失');
  const url = `https://cloud-miniapp.tapapis.cn/auth/v1/jscode2session?appid=${encodeURIComponent(appid)}&secret=${encodeURIComponent(secret)}&js_code=${encodeURIComponent(code)}&grant_type=authorization_code`;
  const data = await httpGetJson(url);
  if (!data || !data.openid || data.errcode) {
    throw httpError(401, 'TAP_LOGIN_FAIL', `tap code2session 失败: ${JSON.stringify(data || {})}`);
  }
  return {
    openid: data.openid,
    session_key: typeof data.session_key === 'string' ? data.session_key : '',
  };
}

function httpGetJson(url) {
  return httpRequestJson(url, 'GET');
}

function httpPostJson(url, body) {
  return httpRequestJson(url, 'POST', body);
}

function httpRequestJson(url, method, body) {
  if (typeof fetch !== 'function') {
    return Promise.reject(httpError(500, 'NO_FETCH', '当前 Node 运行时不支持 fetch，请使用 Node 18+'));
  }
  const opts = { method, headers: { 'Content-Type': 'application/json' } };
  if (body !== undefined) {
    opts.body = JSON.stringify(body);
  }
  return fetch(url, opts).then(async (res) => {
    const text = await res.text();
    try {
      return JSON.parse(text);
    } catch (_) {
      return { _raw: text };
    }
  });
}

module.exports = {
  handleLogin,
  requireUser,
  wxCode2Session,
  normalizePlatformCode,
  resolveVerifiedPublishClaims,
};
