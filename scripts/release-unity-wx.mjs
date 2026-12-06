#!/usr/bin/env node
/**
 * 灵宠消消塔 2（xiaochu2 Unity）全自动微信发版流水线：
 *   0. 统一递增/同步语义版本号至 unity/ProjectSettings/ProjectSettings.asset & package.json（四端单一真相源）
 *   1. 影子工程导出微信小游戏（绝不关闭已打开的团结 GUI，自动将相对 file: UPM 依赖改写为绝对路径，封面自动印刻版本号）
 *   2. 增量上传首包 .bin.txt + StreamingAssets + 分享图至 CloudBase CDN
 *   3. 调用工作室通用 upload_wx.mjs（校验首包 CDN HTTP 200 后，经微信开发者工具 HTTP v2 自动上传至微信公众平台）
 *
 * 用法：
 *   node scripts/release-unity-wx.mjs --ver 2.0.0 --desc "Unity重构首发：统一底座包与动态版本号"
 *   node scripts/release-unity-wx.mjs --desc "常规更新"
 *   node scripts/release-unity-wx.mjs --skip-export --skip-cdn --ver 2.0.0 --desc "仅上传"
 *   node scripts/release-unity-wx.mjs --export-only --ver 2.0.0   仅执行同步版本号 + 影子导出 + 传 CDN（不上传微信）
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
const SHADOW_DIR = process.env.WX_SHADOW_DIR || '/tmp/xc2_wx_shadow';
const TUANJIE = process.env.TUANJIE_BIN || '/Applications/Tuanjie/Tuanjie.app/Contents/MacOS/Tuanjie';
const PROJ_SETTINGS = path.join(UNITY_ROOT, 'ProjectSettings', 'ProjectSettings.asset');
const PKG_JSON = path.join(REPO_ROOT, 'package.json');
const VERSIONS_DIR = path.join(os.homedir(), '.config', 'wechat-devtools-upload', 'versions');
const APP_ID = 'wx53b03390106eff65';

const UPLOAD_WX_CANDIDATES = [
  path.join(os.homedir(), '.gemini/config/plugins/game-skills/skills/wechat-minigame-export/scripts/upload_wx.mjs'),
  path.resolve(REPO_ROOT, '..', 'game-skills/skills/10-dev/04-platform/wechat-minigame-export/scripts/upload_wx.mjs'),
];

function run(cmd, argv, cwd = REPO_ROOT) {
  console.log(`\n▶ ${cmd} ${argv.join(' ')}`);
  const r = spawnSync(cmd, argv, { cwd, stdio: 'inherit' });
  if (r.status !== 0) {
    throw new Error(`命令执行失败 (exit ${r.status}): ${cmd} ${argv.join(' ')}`);
  }
}

function compareSemver(a, b) {
  const pa = a.split('.').map(Number);
  const pb = b.split('.').map(Number);
  for (let i = 0; i < 3; i++) {
    if ((pa[i] || 0) !== (pb[i] || 0)) return (pa[i] || 0) - (pb[i] || 0);
  }
  return 0;
}

function resolveReleaseVersion(explicitVer) {
  if (explicitVer) {
    const clean = explicitVer.trim().replace(/^v/i, '');
    if (!/^\d+\.\d+\.\d+$/.test(clean)) throw new Error(`版本号格式需为 X.Y.Z: ${explicitVer}`);
    return clean;
  }
  let lastUploaded = '2.0.0';
  const recFile = path.join(VERSIONS_DIR, `${APP_ID}.json`);
  const hasRecord = fs.existsSync(recFile);
  if (hasRecord) {
    try {
      const v = String(JSON.parse(fs.readFileSync(recFile, 'utf-8')).version || '');
      if (/^\d+\.\d+\.\d+$/.test(v)) lastUploaded = v;
    } catch (_) {}
  }
  let curBundle = '0.1.0';
  if (fs.existsSync(PROJ_SETTINGS)) {
    const m = fs.readFileSync(PROJ_SETTINGS, 'utf-8').match(/^\s*bundleVersion:\s*v?(\d+\.\d+\.\d+)/m);
    if (m) curBundle = m[1];
  }
  if (!hasRecord && compareSemver(curBundle, '2.0.0') < 0) {
    return '2.0.0';
  }
  const base = compareSemver(curBundle, lastUploaded) >= 0 ? curBundle : lastUploaded;
  const [maj, min, pat] = base.split('.').map(Number);
  return `${maj}.${min}.${pat + 1}`;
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

function rewriteShadowManifestFileDeps() {
  const shadowManifest = path.join(SHADOW_DIR, 'Packages', 'manifest.json');
  if (!fs.existsSync(shadowManifest)) return;
  const data = JSON.parse(fs.readFileSync(shadowManifest, 'utf-8'));
  const deps = data.dependencies || {};
  let changed = false;
  for (const [k, v] of Object.entries(deps)) {
    if (typeof v === 'string' && v.startsWith('file:.')) {
      const rel = v.slice('file:'.length);
      const abs = path.resolve(UNITY_ROOT, 'Packages', rel);
      deps[k] = `file:${abs}`;
      changed = true;
    }
  }
  if (changed) {
    fs.writeFileSync(shadowManifest, JSON.stringify(data, null, 2) + '\n', 'utf-8');
    console.log('✅ 已将影子工程 manifest.json 中的本地相对 UPM 路径解析为绝对路径');
  }
}

function resolveUploadWxScript() {
  for (const p of UPLOAD_WX_CANDIDATES) {
    if (fs.existsSync(p)) return p;
  }
  throw new Error(`未找到工作室通用上传脚本 upload_wx.mjs: ${UPLOAD_WX_CANDIDATES.join(', ')}`);
}

function main() {
  const raw = process.argv.slice(2);
  const skipExport = raw.includes('--skip-export');
  const skipCdn = raw.includes('--skip-cdn');
  const exportOnly = raw.includes('--export-only');
  let explicitVer = '';
  const passThrough = [];
  for (let i = 0; i < raw.length; i++) {
    const a = raw[i];
    if (a === '--skip-export' || a === '--skip-cdn' || a === '--export-only') continue;
    if ((a === '--ver' || a === '-v' || a === '--version') && i + 1 < raw.length) {
      explicitVer = raw[++i];
      continue;
    }
    passThrough.push(a);
  }

  let targetVer = explicitVer ? explicitVer.trim().replace(/^v/i, '') : '';
  if (!skipExport) {
    if (!fs.existsSync(TUANJIE)) {
      throw new Error(`未找到团结引擎二进制: ${TUANJIE}`);
    }
    targetVer = resolveReleaseVersion(explicitVer);
    console.log(`=== [0/3] 统一同步本次构建版本号：v${targetVer} ===`);
    syncVersionEverywhere(targetVer);

    // 同步合成统一 1080×1920 Loading 底图与可复用进度条套件至 Unity Resources，确保打入首包与微信封面 1:1 对齐
    const loadingCfg = path.join(UNITY_ROOT, 'loading-cover.json');
    const compositorCandidates = [
      path.join(os.homedir(), '.gemini/config/plugins/game-skills/skills/minigame-ui-ux/scripts/compose_loading_cover.py'),
      path.resolve(REPO_ROOT, '..', 'game-skills/skills/10-dev/02-engine/minigame-ui-ux/scripts/compose_loading_cover.py'),
    ];
    const compositor = compositorCandidates.find((p) => fs.existsSync(p));
    if (fs.existsSync(loadingCfg) && compositor) {
      const pyBin = fs.existsSync('/usr/bin/python3') ? '/usr/bin/python3' : 'python3';
      run(pyBin, [compositor, '--config', loadingCfg, '--base-dir', UNITY_ROOT, '--version', targetVer, '--skip-game-js']);
    }

    console.log('\n=== [1/3] 影子工程导出微信小游戏（GUI 编辑器无需关闭）===');
    fs.mkdirSync(SHADOW_DIR, { recursive: true });
    run('rsync', [
      '-a', '--delete',
      '--exclude=Library', '--exclude=Temp', '--exclude=Build',
      '--exclude=wechat-minigame', '--exclude=Logs', '--exclude=.git',
      '--exclude=scripts',
      `${UNITY_ROOT}/`, `${SHADOW_DIR}/`,
    ]);
    rewriteShadowManifestFileDeps();
    // 拷贝导出后补丁脚本到影子根目录 scripts/，确保 WxMiniGame.Export() 一步合成封面版本号与 SDK 补丁
    fs.mkdirSync(path.join(SHADOW_DIR, 'scripts'), { recursive: true });
    fs.copyFileSync(
      path.join(REPO_ROOT, 'scripts', 'patch-unity-wx-export.py'),
      path.join(SHADOW_DIR, 'scripts', 'patch-unity-wx-export.py'),
    );
    for (const lock of ['Temp/UnityLockfile', 'Library/ArtifactDB-lock', 'Library/SourceAssetDB-lock']) {
      const f = path.join(SHADOW_DIR, lock);
      if (fs.existsSync(f)) fs.unlinkSync(f);
    }

    const logFile = '/tmp/xc2_wx_release.log';
    run(TUANJIE, [
      '-batchmode', '-nographics', '-quit',
      '-buildTarget', 'WeixinMiniGame',
      '-projectPath', SHADOW_DIR,
      '-executeMethod', 'PetTower.Editor.WxMiniGame.Export',
      '-logFile', logFile,
    ]);

    fs.mkdirSync(path.join(UNITY_ROOT, 'wechat-minigame'), { recursive: true });
    run('rsync', ['-a', '--delete', `${SHADOW_DIR}/wechat-minigame/`, `${UNITY_ROOT}/wechat-minigame/`]);
    if (fs.existsSync(path.join(SHADOW_DIR, 'Assets', 'StreamingAssets'))) {
      fs.mkdirSync(path.join(UNITY_ROOT, 'Assets', 'StreamingAssets'), { recursive: true });
      run('rsync', ['-a', '--delete', `${SHADOW_DIR}/Assets/StreamingAssets/`, `${UNITY_ROOT}/Assets/StreamingAssets/`]);
    }
  } else {
    console.log('=== [1/3] 跳过 Unity 导出（使用现有 unity/wechat-minigame/）===');
  }

  if (!skipCdn) {
    console.log('\n=== [2/3] 增量上传首包与 StreamingAssets 到 CloudBase CDN ===');
    run(process.execPath, [path.join(REPO_ROOT, 'scripts', 'upload-unity-wx-cdn.mjs')]);
  } else {
    console.log('\n=== [2/3] 跳过 CDN 上传 ===');
  }

  if (exportOnly) {
    console.log(`\n✅ 导出与 CDN 上传全部完成（--export-only，版本 v${targetVer || 'current'}）`);
    return;
  }

  console.log('\n=== [3/3] 全自动上传微信小游戏版本（DevTools HTTP v2）===');
  const uploadWx = resolveUploadWxScript();
  const uploadArgs = [
    uploadWx,
    '--project', path.join(UNITY_ROOT, 'wechat-minigame', 'minigame'),
    ...passThrough,
  ];
  if (targetVer) uploadArgs.push('--ver', targetVer);
  run(process.execPath, uploadArgs);
  console.log(`\n🎉 灵宠消消塔 2 一条龙微信发版流程全部完成！（版本 v${targetVer || 'auto'}）`);
}

try {
  main();
} catch (err) {
  console.error('\n❌ 发版流水线中断:', err?.message || err);
  process.exit(1);
}
