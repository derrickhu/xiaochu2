/**
 * 把一份内容树 + 一份 bundle 组装成各平台可直接用开发者工具打开的目录。
 *
 * 业界对齐：Cocos / Unity / Laya / code_1 —— 源一份，build/<端> 是生成物（普通文件树）。
 *
 *   CLI：node scripts/build-platform.mjs [wechat|douyin|taptap|huawei|kuaishou|all] [--full]
 *   仅 `vite build --watch` 会在插件里组装；一次性 `vite build` 不组装，
 *   留给后面的 organize + 本脚本，避免先拷未整理的树再整树删。
 *
 * 增量镜像见 scripts/lib/mirror-tree.mjs。
 */
import { spawnSync } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import {
  copyFileIfStale,
  createMirrorStats,
  isRealDir,
  lstatOrNull,
  mirrorDir,
} from './lib/mirror-tree.mjs';
import { wrapHuaweiCjsTree } from './lib/wrap-huawei-cjs.mjs';

const rootDir = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
export const CONTENT_DIR = path.join(rootDir, 'minigame');
export const PLATFORM_DIR = path.join(rootDir, 'platform');
export const BUILD_DIR = path.join(rootDir, 'build');
export const BUNDLE_DIR = path.join(rootDir, '.bundle');
export const BUNDLE_TAPTAP_DIR = path.join(rootDir, '.bundle-taptap');
export const BUNDLE_HUAWEI_DIR = path.join(rootDir, '.bundle-huawei');
export const BUNDLE_KUAISHOU_DIR = path.join(rootDir, '.bundle-kuaishou');

export const PLATFORMS = ['wechat', 'douyin', 'taptap', 'huawei', 'kuaishou'];
export const WX_TT_PLATFORMS = ['wechat', 'douyin'];

/** 快手：主包 ≤ 6MB，全部代码包 ≤ 30MB（按未压缩文件大小卡，留不出压缩红利）。 */
const KUAISHOU_MAIN_LIMIT = 6 * 1024 * 1024;
const KUAISHOU_TOTAL_LIMIT = 30 * 1024 * 1024;

const KEEP = new Set(['project.private.config.json']);
const SKIP_FROM_CONTENT = new Set([
  'game-bundle.js',
  'tap-pack-stamp.js',
  'huawei-pack-stamp.js',
  'index.html',
  'game.json',
  'manifest.json',
  'project.config.json',
  'project.private.config.json',
  '.cdn_stripped',
]);

function fail(msg) {
  throw new Error(`[build-platform] ${msg}`);
}

const PACK_TOTAL_LIMIT = 30 * 1024 * 1024;
const PACK_MAIN_LIMIT = 4 * 1024 * 1024;

function loadCdnDirs() {
  const file = path.join(rootDir, 'src/config/CdnConfig.ts');
  const text = fs.readFileSync(file, 'utf8');
  const m = text.match(/cdnDirs:\s*\[([\s\S]*?)\]/);
  if (!m) fail('无法解析 CdnConfig.cdnDirs');
  return [...m[1].matchAll(/'([^']+)'/g)].map((hit) => hit[1]);
}

/** folder / prefix / glob 是否盖住整个 CDN 目录（只忽略子目录不算） */
function ignoreCoversDir(ignore, dir) {
  const norm = dir.replace(/\\/g, '/').replace(/\/$/, '');
  return (ignore || []).some((rule) => {
    if (rule.type !== 'folder' && rule.type !== 'glob' && rule.type !== 'prefix') return false;
    let value = String(rule.value || '').replace(/\\/g, '/').replace(/^\//, '');
    value = value.replace(/\/\*\*\/\*$/, '').replace(/\/\*$/, '').replace(/\/$/, '');
    if (!value) return false;
    return norm === value || norm.startsWith(`${value}/`);
  });
}

function pathIgnored(rel, ignore) {
  const norm = rel.replace(/\\/g, '/');
  return (ignore || []).some((rule) => {
    const value = String(rule.value || '').replace(/\\/g, '/').replace(/^\//, '');
    if (!value) return false;
    if (rule.type === 'file') return norm === value;
    if (rule.type === 'folder') return norm === value || norm.startsWith(`${value}/`);
    if (rule.type === 'prefix') return norm.startsWith(value);
    if (rule.type === 'suffix') return norm.endsWith(value);
    if (rule.type === 'glob') {
      const body = value
        .replace(/[.+^${}()|[\]\\]/g, '\\$&')
        .replace(/\*\*/g, '::GLOBSTAR::')
        .replace(/\*/g, '[^/]*')
        .replace(/::GLOBSTAR::/g, '.*');
      return new RegExp(`^${body}$`).test(norm);
    }
    return false;
  });
}

/**
 * 微信总包 30MB、主包 4MB。CDN 目录必须被 packOptions.ignore 整段排除，
 * 否则开发者工具按磁盘全量计体积（80051）。
 */
function assertCdnNotPacked(platform, config, out) {
  if (platform !== 'wechat' && platform !== 'douyin') return;
  const ignore = config?.packOptions?.ignore || [];
  const missed = loadCdnDirs().filter((dir) => !ignoreCoversDir(ignore, dir));
  if (missed.length) {
    fail(`${platform} packOptions.ignore 未覆盖 CDN 目录: ${missed.join(', ')}`);
  }
  if (!fs.existsSync(out)) return;
  let total = 0;
  let main = 0;
  const walk = (dir) => {
    for (const name of fs.readdirSync(dir)) {
      if (name === '.DS_Store' || name === 'Thumbs.db') continue;
      const full = path.join(dir, name);
      const rel = path.relative(out, full).replace(/\\/g, '/');
      if (pathIgnored(rel, ignore)) continue;
      const st = fs.statSync(full);
      if (st.isDirectory()) {
        walk(full);
        continue;
      }
      total += st.size;
      if (!rel.startsWith('subpackages/')) main += st.size;
    }
  };
  walk(out);
  const mb = (n) => (n / 1024 / 1024).toFixed(2);
  console.log(`[build-platform] ${platform} 上传体积约 ${mb(total)}MB（主包 ${mb(main)}MB，上限 30MB / 主包 4MB）`);
  if (total >= PACK_TOTAL_LIMIT) fail(`${platform} 代码包 ${mb(total)}MB 超过 30MB`);
  if (main >= PACK_MAIN_LIMIT) fail(`${platform} 主包 ${mb(main)}MB 超过 4MB`);
}

function bundleDirOf(platform) {
  if (platform === 'taptap') return BUNDLE_TAPTAP_DIR;
  if (platform === 'huawei') return BUNDLE_HUAWEI_DIR;
  if (platform === 'kuaishou') return BUNDLE_KUAISHOU_DIR;
  return BUNDLE_DIR;
}

function dirBytes(dir) {
  if (!fs.existsSync(dir)) return 0;
  let total = 0;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    if (entry.name.startsWith('.')) continue;
    const child = path.join(dir, entry.name);
    if (entry.isDirectory()) total += dirBytes(child);
    else total += fs.statSync(child).size;
  }
  return total;
}

function formatMb(bytes) {
  return `${(bytes / 1024 / 1024).toFixed(2)}MB`;
}

function assertKuaishouPackageSize(out) {
  const total = dirBytes(out);
  const sub = dirBytes(path.join(out, 'subpackages'));
  const main = total - sub;
  console.log(
    `[build-platform] kuaishou 包体 主包 ${formatMb(main)} / 6MB，总包 ${formatMb(total)} / 30MB`,
  );
  if (main > KUAISHOU_MAIN_LIMIT) {
    fail(`快手主包 ${formatMb(main)} 超过 6MB。CDN 目录必须留在包外。`);
  }
  if (total > KUAISHOU_TOTAL_LIMIT) {
    fail(`快手总包 ${formatMb(total)} 超过 30MB。`);
  }
}

function cleanStale(dir) {
  if (!fs.existsSync(dir)) return;
  for (const entry of fs.readdirSync(dir)) {
    if (KEEP.has(entry) || entry.startsWith('.') || entry.endsWith('.zip') || entry.endsWith('.rpk')) continue;
    if (entry === 'settings' || entry === 'sign' || entry === 'dist') continue;
    fs.rmSync(path.join(dir, entry), { recursive: true, force: true });
  }
}

/** 开发者工具会把这些字段写回 project.config.json。重打时若模板没写，不能冲掉，否则模拟器 getGameEntrance 会 500。 */
const IDE_PRESERVE_KEYS = ['simulatorType', 'simulatorPluginLibVersion'];

function inheritAppid(outConfigPath, freshConfig) {
  let prev = null;
  if (fs.existsSync(outConfigPath)) {
    try { prev = JSON.parse(fs.readFileSync(outConfigPath, 'utf8')); } catch { prev = null; }
  }
  const config = { ...freshConfig };
  let inherited = null;
  if (!config.appid && prev?.appid) {
    config.appid = prev.appid;
    inherited = prev.appid;
  }
  if (prev) {
    for (const key of IDE_PRESERVE_KEYS) {
      if (config[key] == null && prev[key] != null) config[key] = prev[key];
    }
  }
  return { config, inherited };
}

function contentLooksCopied(out) {
  const imagesOk = !fs.existsSync(path.join(CONTENT_DIR, 'images'))
    || isRealDir(path.join(out, 'images'));
  const subsOk = !fs.existsSync(path.join(CONTENT_DIR, 'subpackages'))
    || isRealDir(path.join(out, 'subpackages'));
  const leftoverLink = ['images', 'subpackages', 'pixi-adapter', 'game.js', 'runtime.js']
    .some((name) => {
      const st = lstatOrNull(path.join(out, name));
      return Boolean(st && st.isSymbolicLink());
    });
  return imagesOk && subsOk && !leftoverLink;
}

function formatStats(stats) {
  return `+${stats.copied} ~${stats.skipped} -${stats.pruned}`
    + (stats.repaired ? ` !${stats.repaired}` : '');
}

const RELOAD_TICK_RE = /\n;\/\* xiaochu2-reload \d+ \*\/\n$/;

/** 小游戏工具通常只因 js/json 变化自动编译；只换图时轻碰 game.js 让模拟器自己起来。 */
function pokeSimulator(out, stats) {
  if (stats.copied === 0 && stats.pruned === 0 && stats.repaired === 0) return;
  const gameJs = path.join(out, 'game.js');
  if (!fs.existsSync(gameJs)) return;
  const prev = fs.readFileSync(gameJs, 'utf8');
  const next = `${prev.replace(RELOAD_TICK_RE, '')}\n;/* xiaochu2-reload ${Date.now()} */\n`;
  if (next !== prev) fs.writeFileSync(gameJs, next);
}

export function assemble(platform, { quiet = false, bundleDir, full = false } = {}) {
  if (!PLATFORMS.includes(platform)) fail(`未知平台 ${platform}`);
  const platformSrc = path.join(PLATFORM_DIR, platform);
  if (!fs.existsSync(platformSrc)) fail(`缺少平台配置目录 platform/${platform}`);

  const resolvedBundleDir = bundleDir || bundleDirOf(platform);
  const bundle = path.join(resolvedBundleDir, 'game-bundle.js');
  if (!fs.existsSync(bundle)) {
    fail(`找不到 ${path.relative(rootDir, bundle)}，请先跑对应 vite build`);
  }
  if (!fs.existsSync(CONTENT_DIR)) fail('缺少 minigame/ 内容树');

  const out = path.join(BUILD_DIR, platform);
  const outConfig = path.join(out, 'project.config.json');
  const configSrc = path.join(platformSrc, 'project.config.json');
  let inherited = null;
  let config = null;
  if (fs.existsSync(configSrc)) {
    const fresh = JSON.parse(fs.readFileSync(configSrc, 'utf8'));
    ({ config, inherited } = inheritAppid(outConfig, fresh));
  }

  const stats = createMirrorStats();
  fs.mkdirSync(out, { recursive: true });
  if (full || !contentLooksCopied(out)) {
    cleanStale(out);
  }
  // 快手开发者工具不认微信的 packOptions.ignore。CDN 大图若进包，主包会远超 6MB。
  const cdnDirs = platform === 'kuaishou' ? loadCdnDirs() : [];
  mirrorDir(CONTENT_DIR, out, {
    skip: SKIP_FROM_CONTENT,
    skipRel: cdnDirs.length ? new Set(cdnDirs) : undefined,
    stats,
  });
  const leftoverBundle = path.join(CONTENT_DIR, 'game-bundle.js');
  if (fs.existsSync(leftoverBundle)) {
    fs.rmSync(leftoverBundle);
    if (!quiet) console.log('[build-platform] 已删除 minigame/game-bundle.js（旧产物，勿用这个目录扫码）');
  }
  copyFileIfStale(bundle, path.join(out, 'game-bundle.js'), stats);
  if (platform === 'taptap') {
    const stamp = path.join(out, 'tap-pack-stamp.js');
    const stampSrc = "GameGlobal.__XIAOCHU2_TAP_PACK='fix5';\n";
    if (!fs.existsSync(stamp) || fs.readFileSync(stamp, 'utf8') !== stampSrc) {
      fs.writeFileSync(stamp, stampSrc);
    }
    const assembled = fs.readFileSync(path.join(out, 'game-bundle.js'), 'utf8');
    if (assembled.includes('"%eval%":eval')) {
      fail('build/taptap/game-bundle.js 仍含 "%eval%":eval，先检查 pixi-unsafe-eval-patch');
    }
  }
  if (platform === 'huawei') {
    const stamp = path.join(out, 'huawei-pack-stamp.js');
    const stampSrc = "GameGlobal.__XIAOCHU2_HUAWEI_VERSION='native';\n";
    if (!fs.existsSync(stamp) || fs.readFileSync(stamp, 'utf8') !== stampSrc) {
      fs.writeFileSync(stamp, stampSrc);
    }
    const assembled = fs.readFileSync(path.join(out, 'game-bundle.js'), 'utf8');
    if (assembled.includes('"%eval%":eval')) {
      fail('build/huawei/game-bundle.js 仍含 "%eval%":eval，先检查 pixi-unsafe-eval-patch');
    }
    const cjs = wrapHuaweiCjsTree(out);
    if (!quiet) console.log(`[build-platform] huawei CJS wrap ${cjs.wrapped} files`);
    const embed = spawnSync(
      process.execPath,
      [path.join(rootDir, 'scripts/lib/embed-huawei-cdn-assets.mjs'), out],
      { cwd: rootDir, stdio: 'inherit' },
    );
    if ((embed.status || 0) !== 0) {
      fail('华为 CDN 场景图嵌入失败');
    }
  }
  if (platform === 'kuaishou') {
    const stamp = path.join(out, 'kuaishou-pack-stamp.js');
    const stampSrc = [
      '(function () {',
      '  var g = (typeof GameGlobal !== "undefined" && GameGlobal)',
      '    || (typeof globalThis !== "undefined" && globalThis);',
      '  if (!g) return;',
      '  g.__XIAOCHU2_KS_PACK = "1";',
      '  try { if (typeof GameGlobal === "undefined") GameGlobal = g; } catch (e) {}',
      '})();',
      '',
    ].join('\n');
    if (!fs.existsSync(stamp) || fs.readFileSync(stamp, 'utf8') !== stampSrc) {
      fs.writeFileSync(stamp, stampSrc);
    }
  }
  const docExt = new Set(['.doc', '.docx', '.pdf', '.md', '.txt']);
  const platformSkip = new Set(['project.config.json']);
  if (platform === 'kuaishou') {
    platformSkip.add('store');
    platformSkip.add('beian');
  }
  mirrorDir(platformSrc, out, {
    skip: platformSkip,
    skipExt: platform === 'kuaishou' ? docExt : undefined,
    prune: false,
    stats,
  });
  if (platform === 'kuaishou' && fs.existsSync(out)) {
    for (const name of fs.readdirSync(out)) {
      if (!docExt.has(path.extname(name).toLowerCase())) continue;
      fs.rmSync(path.join(out, name), { force: true });
    }
    for (const name of ['store', 'beian']) {
      const extra = path.join(out, name);
      if (fs.existsSync(extra)) fs.rmSync(extra, { recursive: true, force: true });
    }
  }
  if (platform === 'huawei') {
    if (!fs.existsSync(path.join(out, 'manifest.json'))) {
      fail('build/huawei/ 缺少 manifest.json');
    }
    if (!fs.existsSync(path.join(out, 'img/icon.png'))) {
      fail('build/huawei/ 缺少 img/icon.png');
    }
    const settingsPath = path.join(out, 'settings', 'project.json');
    let settings = {};
    if (fs.existsSync(settingsPath)) {
      try { settings = JSON.parse(fs.readFileSync(settingsPath, 'utf8')); } catch { settings = {}; }
    }
    const nextSettings = {
      ...settings,
      projectType: 'fastgame',
      appId: settings.appId || process.env.VITE_HUAWEI_APPID || '',
    };
    delete nextSettings.isWxGameSource;
    fs.mkdirSync(path.dirname(settingsPath), { recursive: true });
    const renderedSettings = `${JSON.stringify(nextSettings, null, 2)}\n`;
    const prevSettings = fs.existsSync(settingsPath) ? fs.readFileSync(settingsPath, 'utf8') : '';
    if (prevSettings !== renderedSettings) fs.writeFileSync(settingsPath, renderedSettings, 'utf8');
  }
  if (config) {
    const rendered = `${JSON.stringify(config, null, 2)}\n`;
    const prev = fs.existsSync(outConfig) ? fs.readFileSync(outConfig, 'utf8') : '';
    if (prev !== rendered) fs.writeFileSync(outConfig, rendered, 'utf8');
  }
  pokeSimulator(out, stats);
  assertCdnNotPacked(platform, config, out);
  if (platform === 'kuaishou') {
    if (!fs.existsSync(path.join(out, 'game.json'))) fail('build/kuaishou/ 缺少 game.json');
    if (!fs.existsSync(path.join(out, 'kuaishou-pack-stamp.js'))) {
      fail('build/kuaishou/ 缺少 kuaishou-pack-stamp.js');
    }
    assertKuaishouPackageSize(out);
  }

  if (!quiet) {
    const size = (fs.statSync(bundle).size / 1024).toFixed(0);
    const appidNote = config?.appid
      ? `appid ${config.appid}${inherited ? '（沿用工具里填的，建议同步回 platform/）' : ''}`
      : '无 project.config 或 appid 未填';
    console.log(
      `[build-platform] ${platform} → build/${platform}/ (bundle ${size}KB, ${formatStats(stats)}, ${appidNote})`,
    );
  }
  return stats;
}

export function assembleAll(target = 'all', opts) {
  const targets = target === 'all' ? WX_TT_PLATFORMS : [target];
  const all = createMirrorStats();
  for (const p of targets) {
    if (!PLATFORMS.includes(p)) fail(`未知平台 ${p}，可选：${PLATFORMS.join(' / ')} / all`);
    const one = assemble(p, opts);
    all.copied += one.copied;
    all.skipped += one.skipped;
    all.pruned += one.pruned;
    all.repaired += one.repaired;
  }
  return all;
}

function shouldIgnoreWatchName(filename) {
  if (!filename) return false;
  const base = String(filename).split(/[\\/]/).pop() || '';
  if (!base) return false;
  if (base.startsWith('.')) return true;
  return base === 'game-bundle.js'
    || base === 'index.html'
    || base === '.DS_Store'
    || base === '.cdn_stripped'
    || base.endsWith('.xiaochu2-tmp');
}

/**
 * 只听 minigame/ 与 platform/，不听 build/。
 * 改图不会触发 Vite 重打 JS；由调用方排队跑增量 assemble。
 */
export function watchContentTrees(onChange, { debounceMs = 250 } = {}) {
  let timer = null;
  const kick = (_event, filename) => {
    if (shouldIgnoreWatchName(filename)) return;
    clearTimeout(timer);
    timer = setTimeout(() => {
      timer = null;
      onChange();
    }, debounceMs);
  };
  const watchers = [];
  const opts = { recursive: true };
  if (fs.existsSync(CONTENT_DIR)) watchers.push(fs.watch(CONTENT_DIR, opts, kick));
  if (fs.existsSync(PLATFORM_DIR)) watchers.push(fs.watch(PLATFORM_DIR, opts, kick));
  return () => {
    clearTimeout(timer);
    for (const watcher of watchers) watcher.close();
  };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    const args = process.argv.slice(2);
    const full = args.includes('--full');
    const target = args.find((a) => a !== '--full') ?? process.env.XIAOCHU2_PLATFORM ?? 'all';
    assembleAll(target, { full });
  } catch (e) {
    console.error(e instanceof Error ? e.message : e);
    process.exit(1);
  }
}
