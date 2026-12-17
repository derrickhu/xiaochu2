#!/usr/bin/env node
/**
 * 灵宠消消塔 2（xiaochu2）全渠道唯一共享 Unity CDN 增量上传脚本（严格遵循 One Game = One CDN 铁律）：
 *   - 扫描微信 (unity/wechat-minigame/webgl/) 与抖音 (unity/douyin-minigame/webgl/) 全部 MD5 首包
 *     (*.webgl.data.unityweb.bin.{txt,br}) -> 共存于 petTower/unity_wx/（按内容 MD5 天然隔离、互不覆盖）
 *   - 共享 StreamingAssets/**             -> petTower/unity_wx/StreamingAssets/
 *   - 共享 Style A 舞台/背景/灵宠立绘     -> petTower/assets_cdn/
 *   - 共享分享图 share_default.jpg        -> petTower/assets_cdn/images/share/share_default.jpg
 *   - 上传后强制校验所有本次首包 URL 返回 HTTP 200
 *
 * 用法：
 *   node scripts/upload-unity-cdn.mjs --dry-run
 *   node scripts/upload-unity-cdn.mjs
 *   node scripts/upload-unity-cdn.mjs --force
 */
import fs from 'node:fs';
import path from 'node:path';
import https from 'node:https';
import crypto from 'node:crypto';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const WEBGL_DIRS = [
  { channel: 'wx', dir: path.join(ROOT, 'unity', 'wechat-minigame', 'webgl') },
  { channel: 'dy', dir: path.join(ROOT, 'unity', 'douyin-minigame', 'webgl') },
];
const ART_CDN_BG_DIR = path.join(ROOT, 'unity', 'Assets', 'ArtCdn', 'subpackages', 'pkg-scene', 'images', 'bg');
const ART_CDN_BGM_DIR = path.join(ROOT, 'unity', 'Assets', 'ArtCdn', 'subpackages', 'pkg-audio', 'bgm');
const SHARE_IMG_CANDIDATES = [
  path.join(ROOT, 'unity', 'Assets', 'Resources', 'Art', 'images', 'share', 'share_default.jpg'),
];
const BUCKET = '726f-rosa-env-d7grf78r5dbd37323-1414200063';
const BASE_URL = `https://${BUCKET}.tcb.qcloud.la`;
const DATA_PREFIX = 'petTower/unity_wx';
const STREAMING_PREFIX = `${DATA_PREFIX}/StreamingAssets`;
const ART_CDN_BG_PREFIX = 'petTower/assets_cdn/subpackages/pkg-scene/images/bg';
const ART_CDN_BGM_PREFIX = 'petTower/assets_cdn/subpackages/pkg-audio/bgm';
const SHARE_OBJECT = 'petTower/assets_cdn/images/share/share_default.jpg';

const FORCE = process.argv.includes('--force');
const DRY_RUN = process.argv.includes('--dry-run');
const CONCURRENCY = Number(process.env.CDN_UPLOAD_CONCURRENCY || 5);

function readEnvFile(file) {
  const out = {};
  if (!fs.existsSync(file)) return out;
  for (const line of fs.readFileSync(file, 'utf-8').split('\n')) {
    const m = line.match(/^\s*([A-Z0-9_]+)\s*=\s*(.+?)\s*$/);
    if (m) out[m[1]] = m[2].replace(/^['"]|['"]$/g, '').trim();
  }
  return out;
}

function loadSecret() {
  const file = path.join(ROOT, 'scripts', '.cdn_secret');
  const env = { ...readEnvFile(file), ...process.env };
  return {
    id: env.TENCENTCLOUD_SECRET_ID || '',
    key: env.TENCENTCLOUD_SECRET_KEY || '',
    region: env.TENCENTCLOUD_REGION || '',
    file,
  };
}

const secret = loadSecret();
let REGION = secret.region;

const sha1Hex = (s) => crypto.createHash('sha1').update(s).digest('hex');
const hmacSha1Hex = (k, s) => crypto.createHmac('sha1', k).update(s).digest('hex');
const encodePathname = (p) => p.split('/').map(encodeURIComponent).join('/');
const mb = (b) => `${(b / 1048576).toFixed(2)} MB`;

function request({ method = 'GET', hostname, path: reqPath = '/', headers = {}, body = null, timeoutMs = 60000 }) {
  return new Promise((resolve, reject) => {
    const data = body == null ? null : Buffer.isBuffer(body) ? body : Buffer.from(String(body));
    const req = https.request(
      {
        hostname,
        path: reqPath,
        method,
        headers: { ...headers, ...(data ? { 'Content-Length': data.length } : {}) },
      },
      (res) => {
        const chunks = [];
        res.on('data', (c) => chunks.push(c));
        res.on('end', () => resolve({ statusCode: res.statusCode || 0, body: Buffer.concat(chunks) }));
      },
    );
    req.on('error', reject);
    req.setTimeout(timeoutMs, () => req.destroy(new Error(`timeout ${hostname}${reqPath}`)));
    if (data) req.write(data);
    req.end();
  });
}

function cosAuth(method, host, uri) {
  const now = Math.floor(Date.now() / 1000);
  const keyTime = `${now - 60};${now + 3600}`;
  const signKey = hmacSha1Hex(secret.key, keyTime);
  const httpString = `${method.toLowerCase()}\n${uri}\n\nhost=${host}\n`;
  const signature = hmacSha1Hex(signKey, `sha1\n${keyTime}\n${sha1Hex(httpString)}\n`);
  return [
    'q-sign-algorithm=sha1',
    `q-ak=${secret.id}`,
    `q-sign-time=${keyTime}`,
    `q-key-time=${keyTime}`,
    'q-header-list=host',
    'q-url-param-list=',
    `q-signature=${signature}`,
  ].join('&');
}

async function inferRegion() {
  if (REGION) return REGION;
  const host = 'service.cos.myqcloud.com';
  const res = await request({ hostname: host, path: '/', headers: { Host: host, Authorization: cosAuth('GET', host, '/') } });
  const text = res.body.toString('utf-8');
  const m = text.match(new RegExp(`<Name>${BUCKET}</Name>[\\s\\S]*?<Location>([^<]+)</Location>`));
  if (!m) throw new Error(`无法自动查询 COS 地域，请在 scripts/.cdn_secret 填写 TENCENTCLOUD_REGION (${res.statusCode})`);
  return (REGION = m[1].trim());
}

async function cosPut(objectPath, body, contentType = 'application/octet-stream', cacheControl = 'public, max-age=31536000', timeoutMs = 180000) {
  const host = `${BUCKET}.cos.${REGION}.myqcloud.com`;
  const uri = `/${encodePathname(objectPath)}`;
  let lastErr;
  for (let attempt = 1; attempt <= 4; attempt++) {
    try {
      const res = await request({
        method: 'PUT',
        hostname: host,
        path: uri,
        headers: {
          Host: host,
          Authorization: cosAuth('PUT', host, uri),
          'Content-Type': contentType,
          'Cache-Control': cacheControl,
        },
        body,
        timeoutMs,
      });
      if (res.statusCode < 200 || res.statusCode >= 300) {
        throw new Error(`PUT ${objectPath} -> ${res.statusCode}: ${res.body.toString('utf-8').slice(0, 200)}`);
      }
      return;
    } catch (err) {
      lastErr = err;
      if (attempt < 4) await new Promise((r) => setTimeout(r, attempt * 1200));
    }
  }
  throw lastErr;
}

async function fetchJson(urlStr) {
  try {
    const u = new URL(urlStr);
    const res = await request({ hostname: u.hostname, path: u.pathname + u.search });
    if (res.statusCode !== 200) return null;
    return JSON.parse(res.body.toString('utf-8'));
  } catch {
    return null;
  }
}

async function headOk(urlStr) {
  try {
    const u = new URL(urlStr);
    const res = await request({ method: 'HEAD', hostname: u.hostname, path: u.pathname });
    return res.statusCode === 200;
  } catch {
    return false;
  }
}

function scanAllDataPacks() {
  const seen = new Set();
  const packs = [];
  for (const { channel, dir } of WEBGL_DIRS) {
    if (!fs.existsSync(dir)) continue;
    for (const name of fs.readdirSync(dir)) {
      if (!/\.webgl\.data\.unityweb\.bin\.(txt|br)$/.test(name)) continue;
      if (seen.has(name)) continue;
      seen.add(name);
      const local = path.join(dir, name);
      const buf = fs.readFileSync(local);
      packs.push({ channel, name, local, hash: sha1Hex(buf), size: buf.length });
    }
  }
  return packs;
}

function scanAllStreaming() {
  const files = {};
  for (const { dir } of WEBGL_DIRS) {
    const streamDir = path.join(dir, 'StreamingAssets');
    if (!fs.existsSync(streamDir)) continue;
    const walk = (cur) => {
      for (const e of fs.readdirSync(cur, { withFileTypes: true })) {
        const full = path.join(cur, e.name);
        if (e.isDirectory()) walk(full);
        else if (!e.name.startsWith('.') && !e.name.endsWith('.meta') && !e.name.endsWith('.manifest')) {
          const rp = path.relative(streamDir, full).split(path.sep).join('/');
          if (files[rp]) continue;
          const buf = fs.readFileSync(full);
          files[rp] = { hash: sha1Hex(buf), size: buf.length, local: full };
        }
      }
    };
    walk(streamDir);
  }
  return files;
}

async function pool(tasks, n) {
  let failed = 0;
  const running = new Set();
  for (const t of tasks) {
    const p = t().catch(() => { failed++; });
    running.add(p);
    p.finally(() => running.delete(p));
    if (running.size >= n) await Promise.race(running);
  }
  await Promise.allSettled([...running]);
  return failed;
}

async function main() {
  const packs = scanAllDataPacks();
  const streaming = scanAllStreaming();
  const shareImg = SHARE_IMG_CANDIDATES.find((p) => fs.existsSync(p)) || '';

  console.log(`[unity:upload-cdn] 共享 CDN 根路径: ${BASE_URL}/${DATA_PREFIX}`);
  console.log(`[unity:upload-cdn] 全渠道首包: ${packs.length} 个, StreamingAssets: ${Object.keys(streaming).length} 个, 分享图: ${shareImg ? '有' : '无'}`);
  if (packs.length === 0 && !shareImg) {
    throw new Error('未发现微信或抖音导出的 *.webgl.data.unityweb.bin.{txt,br} 首包文件，请先执行导出');
  }

  const packRemote = FORCE ? null : await fetchJson(`${BASE_URL}/${DATA_PREFIX}/datapack-manifest.json?t=${Date.now()}`);
  const packOld = packRemote?.files || {};
  const packUp = packs.filter((f) => FORCE || packOld[f.name]?.hash !== f.hash);
  for (const f of packs) console.log(`  [data:${f.channel}] ${packUp.includes(f) ? '+' : '='} ${f.name} (${mb(f.size)})`);

  const streamRemote = FORCE ? null : await fetchJson(`${BASE_URL}/${STREAMING_PREFIX}/manifest.json?t=${Date.now()}`);
  const streamOld = streamRemote?.files || {};
  const streamUp = Object.keys(streaming).filter((rp) => FORCE || streamOld[rp]?.hash !== streaming[rp].hash).sort();
  console.log(`  [streaming] 需上传 ${streamUp.length}/${Object.keys(streaming).length} 个`);
  if (shareImg) console.log(`  [share] = ${SHARE_OBJECT} (${mb(fs.statSync(shareImg).size)})`);

  if (DRY_RUN) {
    console.log('[unity:upload-cdn] dry-run 完成，未执行上传。');
    return;
  }
  if (!secret.id || !secret.key) throw new Error(`缺少 COS 凭证，请配置 ${secret.file}`);

  await inferRegion();

  for (const f of packUp) {
    await cosPut(`${DATA_PREFIX}/${f.name}`, fs.readFileSync(f.local), 'application/octet-stream', 'public, max-age=31536000', 300000);
    console.log(`  [+] ${DATA_PREFIX}/${f.name}`);
  }
  if (packUp.length > 0) {
    const nextPackFiles = { ...packOld };
    for (const f of packs) nextPackFiles[f.name] = { hash: f.hash, size: f.size };
    await cosPut(
      `${DATA_PREFIX}/datapack-manifest.json`,
      JSON.stringify({ version: Number(packRemote?.version || 0) + 1, updated: new Date().toISOString(), files: nextPackFiles }, null, 1),
      'application/json',
      'no-cache, max-age=0, must-revalidate',
    );
  }

  const failed = await pool(
    streamUp.map((rp) => async () => {
      await cosPut(`${STREAMING_PREFIX}/${rp}`, fs.readFileSync(streaming[rp].local));
      console.log(`  [+] ${STREAMING_PREFIX}/${rp}`);
    }),
    CONCURRENCY,
  );
  if (failed > 0) throw new Error(`${failed} 个 StreamingAssets 文件上传失败`);

  if (streamUp.length > 0) {
    const nextStream = { ...streamOld };
    for (const [rp, f] of Object.entries(streaming)) nextStream[rp] = { hash: f.hash, size: f.size };
    await cosPut(
      `${STREAMING_PREFIX}/manifest.json`,
      JSON.stringify({ version: Number(streamRemote?.version || 0) + 1, updated: new Date().toISOString(), files: nextStream }, null, 1),
      'application/json',
      'no-cache, max-age=0, must-revalidate',
    );
  }

  if (shareImg) {
    await cosPut(SHARE_OBJECT, fs.readFileSync(shareImg), 'image/jpeg', 'public, max-age=604800');
  }

  // 同步升级后的 Style A 战斗舞台 + 局外场景背景 + 秘境/通天塔升级贴图（全渠道共享）
  if (fs.existsSync(ART_CDN_BG_DIR)) {
    const bgFiles = fs.readdirSync(ART_CDN_BG_DIR)
      .filter((name) => /^(battle_(wood|fire|water|metal|earth)|home_courtyard_(wood|fire|water|metal|earth)|scene_(gacha_egg|shop|pet_detail|pet_pool|codex_cloud|tower|realm)|chapter_region_\d+|title_screen)\.jpg$/i.test(name))
      .map((name) => {
        const local = path.join(ART_CDN_BG_DIR, name);
        const buf = fs.readFileSync(local);
        return { key: name, objPath: `${ART_CDN_BG_PREFIX}/${name}`, contentType: 'image/jpeg', local, buf, hash: sha1Hex(buf), size: buf.length };
      });
    const extraArtCdnRel = [
      'ui/tower/tower_btn_cta.png',
      'ui/tower/tower_pagoda.png',
      'ui/tower/tower_meta_strip_bg.png',
      'ui/realm/realm_gate_metal.png',
      'ui/realm/realm_gate_wood.png',
      'ui/realm/realm_gate_water.png',
      'ui/realm/realm_gate_fire.png',
      'ui/realm/realm_gate_earth.png',
      'ui/realm/realm_diff_selected.png',
      'ui/realm/realm_diff_idle.png',
      'ui/realm/realm_btn_cta.png',
    ];
    for (const rel of extraArtCdnRel) {
      const local = path.join(ROOT, 'unity', 'Assets', 'ArtCdn', 'subpackages', 'pkg-scene', 'images', rel);
      if (fs.existsSync(local)) {
        const buf = fs.readFileSync(local);
        bgFiles.push({
          key: rel,
          objPath: `petTower/assets_cdn/subpackages/pkg-scene/images/${rel}`,
          contentType: 'image/png',
          local,
          buf,
          hash: sha1Hex(buf),
          size: buf.length,
        });
      }
    }
    const bgRemote = FORCE ? null : await fetchJson(`${BASE_URL}/${ART_CDN_BG_PREFIX}/bg-manifest.json?t=${Date.now()}`);
    const bgOld = bgRemote?.files || {};
    const bgUp = bgFiles.filter((f) => FORCE || bgOld[f.key]?.hash !== f.hash);
    console.log(`  [styleA-cdn] 需上传 ${bgUp.length}/${bgFiles.length} 个 Style A 舞台/局外背景与 UI 贴图`);
    for (const f of bgUp) {
      await cosPut(f.objPath, f.buf, f.contentType, 'public, max-age=604800', 180000);
      console.log(`  [+] ${f.objPath} (${mb(f.size)})`);
    }
    if (bgUp.length > 0) {
      const nextBg = { ...bgOld };
      for (const f of bgFiles) nextBg[f.key] = { hash: f.hash, size: f.size };
      await cosPut(
        `${ART_CDN_BG_PREFIX}/bg-manifest.json`,
        JSON.stringify({ version: Number(bgRemote?.version || 0) + 1, updated: new Date().toISOString(), files: nextBg }, null, 1),
        'application/json',
        'no-cache, max-age=0, must-revalidate',
      );
    }
  }

  // 同步全量零裁切灵宠全身立绘、头像、重做怪物与 6 帧 AAA 战斗动作图集（全渠道共享）
  const petSubdirs = [
    'subpackages/pkg-enemy/images/enemy',
    'subpackages/pkg-enemy-cr/images/enemy',
    'subpackages/pkg-pet/images/pet',
    'subpackages/pkg-anim/actors',
  ];
  const petFiles = [];
  for (const relDir of petSubdirs) {
    const absDir = path.join(ROOT, 'unity', 'Assets', 'ArtCdn', relDir);
    if (!fs.existsSync(absDir)) continue;
    for (const name of fs.readdirSync(absDir)) {
      if (!name.endsWith('.png') || name.startsWith('.')) continue;
      const local = path.join(absDir, name);
      const buf = fs.readFileSync(local);
      const relKey = `${relDir}/${name}`;
      petFiles.push({
        key: relKey,
        objPath: `petTower/assets_cdn/${relKey}`,
        local,
        buf,
        hash: sha1Hex(buf),
        size: buf.length,
      });
    }
  }
  if (petFiles.length > 0) {
    const petManifestPath = 'petTower/assets_cdn/subpackages/pet-art-manifest.json';
    const petRemote = FORCE ? null : await fetchJson(`${BASE_URL}/${petManifestPath}?t=${Date.now()}`);
    const petOld = petRemote?.files || {};
    const petUp = petFiles.filter((f) => FORCE || petOld[f.key]?.hash !== f.hash);
    console.log(`  [pet-art-cdn] 需上传 ${petUp.length}/${petFiles.length} 个灵宠全身立绘与头像 PNG`);
    const petFailed = await pool(
      petUp.map((f) => async () => {
        await cosPut(f.objPath, f.buf, 'image/png', 'public, max-age=604800', 180000);
        console.log(`  [+] ${f.objPath} (${(f.size / 1024).toFixed(0)} KB)`);
      }),
      Math.max(CONCURRENCY, 8),
    );
    if (petFailed > 0) throw new Error(`${petFailed} 个灵宠立绘/头像 PNG 上传失败`);
    if (petUp.length > 0) {
      const nextPet = { ...petOld };
      for (const f of petFiles) nextPet[f.key] = { hash: f.hash, size: f.size };
      await cosPut(
        petManifestPath,
        JSON.stringify({ version: Number(petRemote?.version || 0) + 1, updated: new Date().toISOString(), files: nextPet }, null, 1),
        'application/json',
        'no-cache, max-age=0, must-revalidate',
      );
    }
  }

  // 同步全渠道共享流式 BGM（主城 / 战斗 / Boss / 天命灵坛抽卡）并校验 HTTP 200
  const bgmVerifyUrls = [];
  if (fs.existsSync(ART_CDN_BGM_DIR)) {
    const bgmFiles = fs.readdirSync(ART_CDN_BGM_DIR)
      .filter((name) => name.endsWith('.mp3') && !name.startsWith('.'))
      .sort()
      .map((name) => {
        const local = path.join(ART_CDN_BGM_DIR, name);
        const buf = fs.readFileSync(local);
        return {
          key: name,
          objPath: `${ART_CDN_BGM_PREFIX}/${name}`,
          local,
          buf,
          hash: sha1Hex(buf),
          size: buf.length,
        };
      });
    const bgmManifestPath = `${ART_CDN_BGM_PREFIX}/bgm-manifest.json`;
    const bgmRemote = FORCE ? null : await fetchJson(`${BASE_URL}/${bgmManifestPath}?t=${Date.now()}`);
    const bgmOld = bgmRemote?.files || {};
    const bgmUp = bgmFiles.filter((f) => FORCE || bgmOld[f.key]?.hash !== f.hash);
    console.log(`  [bgm-cdn] 需上传 ${bgmUp.length}/${bgmFiles.length} 首流式 BGM MP3`);
    for (const f of bgmUp) {
      await cosPut(f.objPath, f.buf, 'audio/mpeg', 'public, max-age=604800', 180000);
      console.log(`  [+] ${f.objPath} (${mb(f.size)})`);
    }
    if (bgmUp.length > 0) {
      const nextBgm = { ...bgmOld };
      for (const f of bgmFiles) nextBgm[f.key] = { hash: f.hash, size: f.size };
      await cosPut(
        bgmManifestPath,
        JSON.stringify({ version: Number(bgmRemote?.version || 0) + 1, updated: new Date().toISOString(), files: nextBgm }, null, 1),
        'application/json',
        'no-cache, max-age=0, must-revalidate',
      );
    }
    for (const f of bgmFiles) {
      bgmVerifyUrls.push(`${BASE_URL}/${f.objPath}`);
    }
  }

  // 强制校验本次所有首包与 BGM URL 返回 HTTP 200（新包上传后等待 COS 边缘节点同步 4 秒，避免首探触发 CDN 60s 负缓存）
  if (packUp.length > 0 || bgmVerifyUrls.length > 0) {
    await new Promise((r) => setTimeout(r, 4000));
  }
  for (const f of packs) {
    const url = `${BASE_URL}/${DATA_PREFIX}/${encodePathname(f.name)}`;
    let ok = await headOk(url);
    if (!ok) {
      await new Promise((r) => setTimeout(r, 3000));
      ok = await headOk(`${url}?v=${Date.now()}`);
    }
    if (!ok) throw new Error(`共享 CDN HTTP 200 校验失败: ${url}`);
    console.log(`  [200 OK] ${url}`);
  }
  for (const url of bgmVerifyUrls) {
    let ok = await headOk(url);
    if (!ok) {
      await new Promise((r) => setTimeout(r, 3000));
      ok = await headOk(`${url}?v=${Date.now()}`);
    }
    if (!ok) throw new Error(`共享 CDN BGM HTTP 200 校验失败: ${url}`);
    console.log(`  [200 OK] ${url}`);
  }

  console.log('[unity:upload-cdn] 全渠道共享 CDN 同步与 HTTP 200 校验完成！');
}

main().catch((err) => {
  console.error('[unity:upload-cdn] FAIL:', err.message);
  process.exit(1);
});
