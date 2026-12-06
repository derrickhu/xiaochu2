const { handleLogin } = require('./lib/auth');
const { handlePull, handlePush, handleWipe } = require('./lib/save');
const {
  handleList: handleRankList,
  handleReport: handleRankReport,
  handleMultiList,
  handleMultiSubmit,
  handleRankLike,
  handleRankAssist,
  handleBackfill,
} = require('./lib/rank');
const { handleGameClubSession, handleGameClubSync } = require('./lib/game-club');
const { respond, parseEvent, preflight } = require('./lib/http');
const { getGameKey, getScopedGameKey } = require('./lib/config');

const ROUTES = {
  'GET /health': async () => ({
    ok: true,
    gameKey: getGameKey(),
    publishAuthCompat: true,
    scopedGameKeys: {
      wx: getScopedGameKey('wx'),
      dy: getScopedGameKey('dy'),
      tap: getScopedGameKey('tap'),
      hw: getScopedGameKey('hw'),
      ks: getScopedGameKey('ks'),
    },
    ts: Date.now(),
  }),
  'POST /health': async () => ({
    ok: true,
    gameKey: getGameKey(),
    publishAuthCompat: true,
    scopedGameKeys: {
      wx: getScopedGameKey('wx'),
      dy: getScopedGameKey('dy'),
      tap: getScopedGameKey('tap'),
      hw: getScopedGameKey('hw'),
      ks: getScopedGameKey('ks'),
    },
    ts: Date.now(),
  }),
  'POST /login': handleLogin,
  'POST /save/pull': handlePull,
  'POST /save/push': handlePush,
  'POST /save/wipe': handleWipe,
  'POST /rank/tower': handleRankList,
  'POST /rank/tower/report': handleRankReport,
  'POST /rank/tower/backfill': handleBackfill,
  'POST /rank/list': handleMultiList,
  'POST /rank/submit': handleMultiSubmit,
  'POST /rank/like': handleRankLike,
  'POST /rank/assist': handleRankAssist,
  'POST /rank/backfill': handleBackfill,
  'POST /gameclub/session': handleGameClubSession,
  'POST /gameclub/sync': handleGameClubSync,
};

exports.main = async (event, context) => {
  try {
    if (event && event.httpMethod === 'OPTIONS') {
      return preflight();
    }

    const req = parseEvent(event);
    const key = `${req.method} ${req.path}`;
    const handler = ROUTES[key];
    if (!handler) {
      return respond(404, { ok: false, code: 'NOT_FOUND', error: `no route: ${key}` });
    }

    const result = await handler(req, context);
    if (result && typeof result === 'object' && 'statusCode' in result) {
      return result;
    }
    return respond(200, { ok: true, data: result });
  } catch (error) {
    const code = error && error.code ? error.code : 'INTERNAL';
    const status = error && error.status ? error.status : 500;
    const message = (error && error.message) || String(error);
    console.error('[petTower-api] error:', code, message, error && error.stack);
    const out = { ok: false, code, error: message };
    if (error && error.data !== undefined) {
      out.data = error.data;
    }
    return respond(status, out);
  }
};
