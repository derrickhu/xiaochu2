#!/usr/bin/env node
/**
 * 灵宠消消塔 2（xiaochu2 Unity）全自动抖音小游戏发版流水线：
 *   0. 环境自检（--check-env 一键检查 Tuanjie MiniGame 模块 + 自动缓存的官方 com.bytedance.starksdk + COS 密钥 + tmg CLI）
 *   1. 同步版本号至 unity/ProjectSettings/ProjectSettings.asset & package.json 并合成统一 1080×1920 Loading 封面
 *   2. 影子工程 (/tmp/xc2_dy_shadow) 隔离导出抖音小游戏（绝不关闭已打开的团结 GUI）：
 *        - 自动剔除 Packages/com.qq.weixin.minigame 与 Assets/WX-WASM-SDK-V2（杜绝双 SDK 符号冲突）
 *        - 自动通过 ~/.config/minigame-export/sdks/com.bytedance.starksdk-*（或 studio ensure_ttsdk.mjs）挂载官方字节 TTSDK
 *        - 复用团结内置 MiniGame (-buildTarget WeixinMiniGame) 走 TTSDK.Tool.API.BuildManager.BuildForTuanjie 导出
 *   3. 增量上传抖音专属首包 (.br/.data/.wasm) 与 StreamingAssets 至 CloudBase COS petTower/unity_dy/ 并校验 HTTP 200
 *   4. 调用 scripts/upload-dy.mjs（无代理冲突直连字节官方 tmg CLI）自动上传或预览抖音小游戏
 *
 * 用法：
 *   node scripts/release-unity-dy.mjs --check-env
 *   node scripts/release-unity-dy.mjs --ver 2.20.0 --desc "抖音首版发布"
 *   node scripts/release-unity-dy.mjs --export-only --ver 2.20.0
 *   node scripts/release-unity-dy.mjs --mode preview
 */
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const REPO_ROOT = path.resolve(__dirname, '..');
const UNITY_ROOT = path.join(REPO_ROOT, 'unity');
const SHADOW_DIR = process.env.DY_SHADOW_DIR || '/tmp/xc2_dy_shadow';
const TUANJIE = process.env.TUANJIE_BIN || '/Applications/Tuanjie/Tuanjie.app/Contents/MacOS/Tuanjie';
const MINIGAME_PLAYBACK = '/Applications/Tuanjie/PlaybackEngines/WeixinMiniGameSupport';
const STUDIO_SDK_CACHE = path.join(os.homedir(), '.config', 'minigame-export', 'sdks');
const DY_SDK_DIR = path.join(UNITY_ROOT, 'ThirdParty', 'DouyinSDK');
const DY_IDE_APP = '/Applications/抖音开发者工具.app';
const PROJ_SETTINGS = path.join(UNITY_ROOT, 'ProjectSettings', 'ProjectSettings.asset');
const PKG_JSON = path.join(REPO_ROOT, 'package.json');
const COS_SECRET = path.join(REPO_ROOT, 'scripts', '.cdn_secret');

const ENSURE_TTSDK_CANDIDATES = [
  path.join(os.homedir(), '.gemini/config/plugins/game-skills/skills/wechat-minigame-export/scripts/ensure_ttsdk.mjs'),
  path.resolve(REPO_ROOT, '..', 'game-skills/skills/10-dev/04-platform/wechat-minigame-export/scripts/ensure_ttsdk.mjs'),
];

function run(cmd, argv, cwd = REPO_ROOT) {
  console.log(`\n▶ ${cmd} ${argv.join(' ')}`);
  const r = spawnSync(cmd, argv, { cwd, stdio: 'inherit' });
  if (r.status !== 0) {
    throw new Error(`命令执行失败 (exit ${r.status}): ${cmd} ${argv.join(' ')}`);
  }
}

function findTmgBin() {
  const w = spawnSync('which', ['tmg'], { encoding: 'utf-8' });
  if (w.status === 0 && w.stdout.trim()) return w.stdout.trim();
  const cand = path.join(os.homedir(), '.nvm', 'versions', 'node', process.version, 'bin', 'tmg');
  return fs.existsSync(cand) ? cand : '';
}

function detectDouyinSdk(autoFetch = false) {
  // 1) 优先复用工作室官方缓存 ~/.config/minigame-export/sdks/com.bytedance.starksdk-*
  if (fs.existsSync(STUDIO_SDK_CACHE)) {
    const dirs = fs.readdirSync(STUDIO_SDK_CACHE)
      .filter((d) => d.startsWith('com.bytedance.starksdk-'))
      .sort()
      .reverse();
    for (const d of dirs) {
      const full = path.join(STUDIO_SDK_CACHE, d);
      if (fs.existsSync(path.join(full, 'package.json'))) {
        return { found: true, kind: 'upm-dir', path: full };
      }
    }
  }
  // 2) 检查项目内 unity/ThirdParty/DouyinSDK/
  if (fs.existsSync(DY_SDK_DIR)) {
    const entries = fs.readdirSync(DY_SDK_DIR).filter((n) => !n.startsWith('.') && n !== 'README.md');
    if (entries.length > 0) {
      if (fs.existsSync(path.join(DY_SDK_DIR, 'package.json'))) {
        return { found: true, kind: 'upm-dir', path: DY_SDK_DIR };
      }
      const subUpm = entries.find((n) => fs.existsSync(path.join(DY_SDK_DIR, n, 'package.json')));
      if (subUpm) return { found: true, kind: 'upm-dir', path: path.join(DY_SDK_DIR, subUpm) };
      const unityPkg = entries.find((n) => n.endsWith('.unitypackage'));
      if (unityPkg) return { found: true, kind: 'unitypackage', path: path.join(DY_SDK_DIR, unityPkg) };
      const tgz = entries.find((n) => n.endsWith('.tgz'));
      if (tgz) return { found: true, kind: 'tgz', path: path.join(DY_SDK_DIR, tgz) };
      return { found: true, kind: 'assets-dir', path: DY_SDK_DIR };
    }
  }
  // 3) 若允许自动拉取，调工作室 ensure_ttsdk.mjs 自动从字节官方接口下载最新 stable 版
  if (autoFetch) {
    const ensureScript = ENSURE_TTSDK_CANDIDATES.find((p) => fs.existsSync(p));
    if (ensureScript) {
      const r = spawnSync(process.execPath, [ensureScript], { encoding: 'utf-8' });
      if (r.status === 0 && r.stdout.trim() && fs.existsSync(path.join(r.stdout.trim(), 'package.json'))) {
        return { found: true, kind: 'upm-dir', path: r.stdout.trim() };
      }
    }
  }
  return { found: false, kind: 'none', path: STUDIO_SDK_CACHE };
}

function checkEnvironment(autoFetchSdk = false) {
  const sdk = detectDouyinSdk(autoFetchSdk);
  const hasTuanjie = fs.existsSync(TUANJIE);
  const hasMiniGame = fs.existsSync(MINIGAME_PLAYBACK);
  const hasCos = fs.existsSync(COS_SECRET) || !!(process.env.TENCENTCLOUD_SECRET_ID && process.env.TENCENTCLOUD_SECRET_KEY);
  const tmgBin = findTmgBin();
  const hasIde = fs.existsSync(DY_IDE_APP);

  const checks = [
    { name: 'Tuanjie 引擎 (2022.3.62t16)', ok: hasTuanjie, detail: hasTuanjie ? TUANJIE : '未找到 Tuanjie.app' },
    { name: 'Tuanjie MiniGame 构建引擎 (WASM/IL2CPP)', ok: hasMiniGame, detail: hasMiniGame ? MINIGAME_PLAYBACK : '缺少 WeixinMiniGameSupport' },
    {
      name: '字节官方 com.bytedance.starksdk (TTSDK)',
      ok: sdk.found,
      detail: sdk.found
        ? `${sdk.kind}: ${sdk.path}`
        : '未缓存（首次执行 npm run unity:release-dy 将自动通过 ensure_ttsdk.mjs 下载）',
    },
    { name: 'CloudBase COS 上传凭证', ok: hasCos, detail: hasCos ? COS_SECRET : '缺少 scripts/.cdn_secret' },
    { name: '字节官方上传 CLI (tmg) / 开发者工具', ok: !!(tmgBin || hasIde), detail: tmgBin ? `tmg: ${tmgBin}` : (hasIde ? DY_IDE_APP : '未安装 tmg') },
  ];

  console.log('\n══════════════════ 抖音小游戏 Unity 发版环境体检 ══════════════════');
  for (const c of checks) {
    console.log(`  ${c.ok ? '✅' : '❌'} ${c.name}\n     ${c.detail}`);
  }
  console.log('═══════════════════════════════════════════════════════════════════\n');

  return { ready: hasTuanjie && hasMiniGame && sdk.found && hasCos, sdk, hasMiniGame };
}

function readCurrentBundleVersion() {
  if (fs.existsSync(PROJ_SETTINGS)) {
    const m = fs.readFileSync(PROJ_SETTINGS, 'utf-8').match(/^\s*bundleVersion:\s*v?(\d+\.\d+\.\d+)/m);
    if (m) return m[1];
  }
  if (fs.existsSync(PKG_JSON)) {
    return String(JSON.parse(fs.readFileSync(PKG_JSON, 'utf-8')).version || '2.20.0');
  }
  return '2.20.0';
}

function syncVersionEverywhere(ver) {
  if (fs.existsSync(PROJ_SETTINGS)) {
    const raw = fs.readFileSync(PROJ_SETTINGS, 'utf-8');
    const next = raw.replace(/^(\s*bundleVersion:\s*).*$/m, `$1${ver}`);
    if (next !== raw) {
      fs.writeFileSync(PROJ_SETTINGS, next, 'utf-8');
      console.log(`✅ 已同步 unity/ProjectSettings/ProjectSettings.asset bundleVersion = ${ver}`);
    }
  }
  if (fs.existsSync(PKG_JSON)) {
    const raw = fs.readFileSync(PKG_JSON, 'utf-8');
    const next = raw.replace(/^(\s*"version"\s*:\s*")[^"]*(")/m, `$1${ver}$2`);
    if (next !== raw) {
      fs.writeFileSync(PKG_JSON, next, 'utf-8');
      console.log(`✅ 已同步 package.json version = ${ver}`);
    }
  }
}

function prepareDouyinShadow(sdk) {
  fs.mkdirSync(SHADOW_DIR, { recursive: true });
  run('rsync', [
    '-a', '--delete',
    '--exclude=Library', '--exclude=Temp', '--exclude=Build',
    '--exclude=wechat-minigame', '--exclude=douyin-minigame',
    '--exclude=Logs', '--exclude=.git', '--exclude=scripts',
    '--exclude=Packages/com.qq.weixin.minigame',
    '--exclude=Packages/com.bytedance.starksdk',
    '--exclude=Packages/com.bytedance.ttsdk',
    '--exclude=Assets/WX-WASM-SDK-V2', '--exclude=Assets/WX-WASM-SDK-V2.meta',
    '--exclude=ThirdParty/DouyinSDK',
    `${UNITY_ROOT}/`, `${SHADOW_DIR}/`,
  ]);

  // 改写影子工程 manifest.json：本地 file: 依赖绝对化 + 剔除微信包；字节官方 starksdk 以嵌入式包拷贝到 Packages/（避免 zip 缺 .meta 时只读 file: 包跳过加载 dll）
  const shadowManifest = path.join(SHADOW_DIR, 'Packages', 'manifest.json');
  if (fs.existsSync(shadowManifest)) {
    const data = JSON.parse(fs.readFileSync(shadowManifest, 'utf-8'));
    const deps = data.dependencies || {};
    delete deps['com.qq.weixin.minigame'];
    delete deps['com.bytedance.starksdk'];
    for (const [k, v] of Object.entries(deps)) {
      if (typeof v === 'string' && v.startsWith('file:.')) {
        deps[k] = `file:${path.resolve(UNITY_ROOT, 'Packages', v.slice('file:'.length))}`;
      }
    }
    if (sdk.kind === 'tgz') {
      deps['com.bytedance.starksdk'] = `file:${sdk.path}`;
      console.log(`✅ 已在影子工程挂载字节官方 tgz 包: ${sdk.path}`);
    }
    data.dependencies = deps;
    fs.writeFileSync(shadowManifest, JSON.stringify(data, null, 2) + '\n', 'utf-8');
  }

  if (sdk.kind === 'upm-dir') {
    // 关键：团结 2022.3 在 WeixinMiniGame 模式下会自动屏蔽名为 com.bytedance.starksdk 的内置子平台包，
    // 但字节官方 ttsdk_tools.dll 原生兼容包名 com.bytedance.ttsdk！以嵌入式包挂载为 Packages/com.bytedance.ttsdk 即可零冲突全量加载。
    const embeddedDst = path.join(SHADOW_DIR, 'Packages', 'com.bytedance.ttsdk');
    fs.rmSync(path.join(SHADOW_DIR, 'Packages', 'com.bytedance.starksdk'), { recursive: true, force: true });
    fs.mkdirSync(embeddedDst, { recursive: true });
    run('rsync', ['-a', `${sdk.path}/`, `${embeddedDst}/`]);
    const pkgPath = path.join(embeddedDst, 'package.json');
    if (fs.existsSync(pkgPath)) {
      const pj = JSON.parse(fs.readFileSync(pkgPath, 'utf-8'));
      if (pj.name !== 'com.bytedance.ttsdk') {
        pj.name = 'com.bytedance.ttsdk';
        fs.writeFileSync(pkgPath, JSON.stringify(pj, null, 2) + '\n', 'utf-8');
      }
    }
    console.log(`✅ 已在影子工程嵌入式挂载字节官方包: Packages/com.bytedance.ttsdk`);
  } else if (sdk.kind === 'assets-dir') {
    const dst = path.join(SHADOW_DIR, 'Assets', 'DouyinSDK');
    fs.mkdirSync(dst, { recursive: true });
    run('rsync', ['-a', `${sdk.path}/`, `${dst}/`]);
  }

  // 拷贝抖音导出后补丁脚本到影子根目录 scripts/
  fs.mkdirSync(path.join(SHADOW_DIR, 'scripts'), { recursive: true });
  fs.copyFileSync(
    path.join(REPO_ROOT, 'scripts', 'patch-unity-dy-export.py'),
    path.join(SHADOW_DIR, 'scripts', 'patch-unity-dy-export.py'),
  );

  for (const lock of ['Temp/UnityLockfile', 'Library/ArtifactDB-lock', 'Library/SourceAssetDB-lock']) {
    const f = path.join(SHADOW_DIR, lock);
    if (fs.existsSync(f)) fs.unlinkSync(f);
  }
}

function main() {
  const raw = process.argv.slice(2);
  const checkOnly = raw.includes('--check-env') || raw.includes('--check') || raw.includes('--check-only');
  const skipExport = raw.includes('--skip-export');
  const skipCdn = raw.includes('--skip-cdn');
  const exportOnly = raw.includes('--export-only') || raw.includes('--skip-upload');
  let explicitVer = '';
  const uploadPassThrough = [];

  for (let i = 0; i < raw.length; i++) {
    const a = raw[i];
    if (a === '--check-env' || a === '--check' || a === '--check-only' || a === '--skip-export' || a === '--skip-cdn' || a === '--export-only' || a === '--skip-upload') continue;
    if ((a === '--ver' || a === '-v' || a === '--version') && i + 1 < raw.length) {
      explicitVer = raw[++i].replace(/^v/i, '');
      continue;
    }
    uploadPassThrough.push(a);
  }

  const envStatus = checkEnvironment(!checkOnly);
  if (checkOnly) {
    process.exit(envStatus.ready ? 0 : 2);
  }

  const targetVer = explicitVer || readCurrentBundleVersion();

  if (!skipExport) {
    if (!envStatus.hasMiniGame) {
      throw new Error('缺少 Tuanjie MiniGame 构建模块');
    }
    if (!envStatus.sdk.found) {
      throw new Error('未能获取字节官方 com.bytedance.starksdk，请检查网络或手动放入 unity/ThirdParty/DouyinSDK/');
    }

    console.log('=== [0/4] 导出前 .jslib Emscripten 链接完整性预检（0.1 秒快速失败）===');
    run(process.execPath, [path.join(REPO_ROOT, 'scripts', 'verify-douyin-export.mjs'), '--jslib-only']);

    console.log(`=== [1/4] 同步版本号 (v${targetVer}) 与统一 1080×1920 Loading 封面 ===`);
    if (explicitVer) syncVersionEverywhere(targetVer);

    const loadingCfg = path.join(UNITY_ROOT, 'loading-cover.json');
    const compositor = [
      path.join(os.homedir(), '.gemini/config/plugins/game-skills/skills/minigame-ui-ux/scripts/compose_loading_cover.py'),
      path.resolve(REPO_ROOT, '..', 'game-skills/skills/10-dev/02-engine/minigame-ui-ux/scripts/compose_loading_cover.py'),
    ].find((p) => fs.existsSync(p));
    if (fs.existsSync(loadingCfg) && compositor) {
      const pyBin = fs.existsSync('/usr/bin/python3') ? '/usr/bin/python3' : 'python3';
      run(pyBin, [compositor, '--config', loadingCfg, '--base-dir', UNITY_ROOT, '--version', targetVer, '--skip-game-js']);
    }

    console.log('\n=== [2/4] 影子工程隔离导出抖音小游戏（绝不关闭已打开的团结 GUI）===');
    prepareDouyinShadow(envStatus.sdk);

    const logFile = '/tmp/xc2_dy_release.log';
    const exportArgs = [
      '-batchmode', '-nographics', '-quit',
      '-buildTarget', 'WeixinMiniGame',
      '-projectPath', SHADOW_DIR,
    ];
    if (envStatus.sdk.kind === 'unitypackage') {
      exportArgs.push('-importPackage', envStatus.sdk.path);
    }
    exportArgs.push('-executeMethod', 'PetTower.Editor.DyMiniGame.Export', '-logFile', logFile);
    run(TUANJIE, exportArgs);

    fs.mkdirSync(path.join(UNITY_ROOT, 'douyin-minigame'), { recursive: true });
    run('rsync', ['-a', '--delete', `${SHADOW_DIR}/douyin-minigame/`, `${UNITY_ROOT}/douyin-minigame/`]);
  } else {
    console.log('=== [1-2/4] 跳过 Unity 导出（使用现有 unity/douyin-minigame/）===');
  }

  if (!skipCdn) {
    console.log('\n=== [3/4] 增量上传全渠道共享 CDN (petTower/unity_wx，微信/抖音 MD5 首包天然共存) ===');
    run(process.execPath, [path.join(REPO_ROOT, 'scripts', 'upload-unity-cdn.mjs')]);
  } else {
    console.log('\n=== [3/4] 跳过 CDN 上传 ===');
  }

  if (exportOnly) {
    console.log(`\n✅ 抖音导出与 CDN 上传完成（--export-only，版本 v${targetVer}）`);
    return;
  }

  console.log('\n=== [4/4] 校验并上传/预览抖音小游戏 (tmg CLI) ===');
  run(process.execPath, [path.join(REPO_ROOT, 'scripts', 'upload-dy.mjs'), '--ver', targetVer, ...uploadPassThrough]);
}

try {
  main();
} catch (err) {
  console.error('\n❌ 抖音发版流水线中断:', err?.message || err);
  process.exit(1);
}
