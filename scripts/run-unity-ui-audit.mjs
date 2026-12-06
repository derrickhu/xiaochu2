#!/usr/bin/env node
/**
 * One-command dual-resolution Unity UI & Layout Audit runner for xiaochu2:
 * 1. Syncs unity/ to a persistent shadow project (/tmp/xiaochu2_audit_shadow) so it NEVER
 *    touches xiaochu2/unity/Library (WeixinMiniGame) and NEVER conflicts with open Tuanjie GUI.
 * 2. Builds macOS Standalone Development Audit Player with STUDIO_TEST_HARNESS define.
 * 3. Runs two real-GPU profiles back-to-back:
 *      - std_9x16    : 720×1280  (standard 9:16 portrait)
 *      - tall_195_wx : 585×1266  (iPhone 14/15/16 Pro 9:19.5 tall screen + WeChat capsule simulation)
 * 4. Runs render_audit_report.py to draw red/orange bounding boxes, contact sheets, and AUDIT_REPORT.md.
 */
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync } from 'node:child_process';

const root = process.cwd();
const unitySrc = path.join(root, 'unity');
const repoSlug = path.basename(root).replace(/[^a-zA-Z0-9_-]/g, '_');
const shadowRoot = process.env.AUDIT_SHADOW_ROOT || (repoSlug === 'xiaochu2' ? '/tmp/xiaochu2_audit_shadow' : `/tmp/${repoSlug}_audit_shadow`);
const appOut = path.join(shadowRoot, 'Builds', 'StudioAudit.app');
const tuanjieBin = '/Applications/Tuanjie/Tuanjie.app/Contents/MacOS/Tuanjie';
const outRoot = path.join(root, 'tmp', 'ui_audit');
const skipBuild = process.argv.includes('--skip-build');

function getFlagValue(flag, fallback = '') {
  const idx = process.argv.indexOf(flag);
  return idx >= 0 && idx + 1 < process.argv.length ? process.argv[idx + 1] : fallback;
}
const gate = getFlagValue('--gate', 'none');
const baseline = getFlagValue('--baseline', '');
const uxReview = getFlagValue('--ux-review', '');
const minUxScore = getFlagValue('--min-ux-score', '');

function run(cmd, args, opts = {}) {
  console.log(`\n$ ${cmd} ${args.join(' ')}`);
  return execFileSync(cmd, args, { stdio: 'inherit', ...opts });
}

if (!fs.existsSync(tuanjieBin)) {
  console.error(`[audit] 未找到团结引擎: ${tuanjieBin}`);
  process.exit(1);
}

fs.mkdirSync(shadowRoot, { recursive: true });
if (shadowRoot !== '/tmp/xiaochu2_audit_shadow' && !fs.existsSync(path.join(shadowRoot, 'Library')) && fs.existsSync('/tmp/xiaochu2_audit_shadow/Library')) {
  console.log(`[audit] APFS 零拷贝预热独立影子 Library -> ${shadowRoot}/Library`);
  try {
    execFileSync('cp', ['-c', '-R', '/tmp/xiaochu2_audit_shadow/Library', path.join(shadowRoot, 'Library')], { stdio: 'inherit' });
    for (const lk of ['ArtifactDB-lock', 'SourceAssetDB-lock', 'ShaderCache.db-lock']) {
      const lp = path.join(shadowRoot, 'Library', lk);
      if (fs.existsSync(lp)) fs.unlinkSync(lp);
    }
  } catch (e) {
    console.warn('[audit] APFS 预热跳过:', e.message);
  }
}
fs.rmSync(outRoot, { recursive: true, force: true });
fs.mkdirSync(outRoot, { recursive: true });

if (!skipBuild) {
  // 1. 增量同步源码/资源/Packages 到独立影子目录（保留影子 Library 加速二编）
  console.log(`[audit] 增量同步工程至影子目录: ${shadowRoot}`);
  for (const sub of ['Assets', 'Packages', 'ProjectSettings']) {
    run('rsync', [
      '-a', '--delete',
      '--exclude', '.git',
      '--exclude', '.DS_Store',
      path.join(unitySrc, sub) + '/',
      path.join(shadowRoot, sub) + '/',
    ]);
  }
  // 将影子工程 manifest.json 中的相对 file:.. UPM 依赖（如 com.gp.publish-sdk）解析为绝对路径
  const shadowManifest = path.join(shadowRoot, 'Packages', 'manifest.json');
  if (fs.existsSync(shadowManifest)) {
    const m = JSON.parse(fs.readFileSync(shadowManifest, 'utf8'));
    let changed = false;
    for (const [pkg, val] of Object.entries(m.dependencies || {})) {
      if (typeof val === 'string' && val.startsWith('file:.')) {
        const rel = val.slice('file:'.length);
        const abs = path.resolve(path.join(unitySrc, 'Packages'), rel);
        m.dependencies[pkg] = `file:${abs}`;
        changed = true;
      }
    }
    if (changed) {
      fs.writeFileSync(shadowManifest, JSON.stringify(m, null, 2) + '\n', 'utf8');
      console.log('[audit] 已解析影子工程 manifest.json 中的相对 UPM 路径为绝对路径');
    }
  }

  // 2. 构建 macOS Standalone Audit Player（自带 STUDIO_TEST_HARNESS 宏，零污染原工程）
  const buildLog = path.join(outRoot, 'tuanjie_audit_build.log');
  console.log(`[audit] 构建 Mac Audit Player -> ${appOut} (log: ${buildLog})`);
  try {
    run(tuanjieBin, [
      '-batchmode',
      '-nographics',
      '-quit',
      '-buildTarget', 'OSXUniversal',
      '-projectPath', shadowRoot,
      '-executeMethod', 'Studio.TestHarness.Editor.AuditBuildAndRunEditor.BuildMacAuditPlayer',
      '-audit-build-out', appOut,
      '-logFile', buildLog,
    ]);
  } catch (err) {
    console.error(`[audit] 构建失败，打印最后 80 行日志 (${buildLog}):`);
    if (fs.existsSync(buildLog)) {
      const lines = fs.readFileSync(buildLog, 'utf8').split('\n');
      console.error(lines.slice(-80).join('\n'));
    }
    process.exit(1);
  }
}

// 寻找 .app 内的真实可执行文件
const macOsDir = path.join(appOut, 'Contents', 'MacOS');
if (!fs.existsSync(macOsDir)) {
  console.error(`[audit] 未找到构建产物: ${macOsDir}`);
  process.exit(1);
}
const bins = fs.readdirSync(macOsDir).filter((f) => !f.startsWith('.'));
if (bins.length === 0) {
  console.error(`[audit] ${macOsDir} 下无可执行文件`);
  process.exit(1);
}
const appBin = path.join(macOsDir, bins[0]);

const profiles = [
  { name: 'std_9x16', width: 720, height: 1280, capsule: 0 },
  { name: 'tall_195_wx', width: 585, height: 1266, capsule: 1 },
];

for (const p of profiles) {
  const profOut = path.join(outRoot, p.name);
  fs.mkdirSync(profOut, { recursive: true });
  const playerLog = path.join(profOut, 'player.log');
  console.log(`\n[audit] 运行实机巡检档位 ${p.name} (${p.width}×${p.height}, capsule=${p.capsule})...`);
  run(appBin, [
    '-screen-fullscreen', '0',
    '-screen-width', String(p.width),
    '-screen-height', String(p.height),
    '-studio-audit', profOut,
    '-audit-profile', p.name,
    '-audit-capsule', String(p.capsule),
    '-audit-artcdn-parent', path.join(unitySrc, 'Assets'),
    '-logFile', playerLog,
  ], { timeout: 240_000 });
}

function resolvePythonWithPil() {
  const candidates = [
    process.env.STUDIO_AUDIT_PYTHON,
    'python3',
    '/usr/bin/python3',
    '/opt/homebrew/bin/python3',
    path.join(process.env.HOME || '', '.venv-html-to-docx/bin/python3'),
  ].filter(Boolean);
  for (const py of candidates) {
    try {
      execFileSync(py, ['-c', 'import PIL'], { stdio: 'ignore' });
      return py;
    } catch {
      // try next
    }
  }
  return 'python3';
}

// 3. 渲染红框标注图、拼图总览、Issue Ledger 与 Markdown 体检报告（含 TDD Gate 退出码）
const pyScript = path.join(unitySrc, 'Packages/com.studio.test-harness/Tools/render_audit_report.py');
const pyBin = resolvePythonWithPil();
const pyArgs = [
  pyScript,
  '--audit-root', outRoot,
  '--unity-assets', path.join(unitySrc, 'Assets'),
  '--gate', gate,
];
if (baseline) {
  pyArgs.push('--baseline', baseline);
}
if (uxReview) {
  pyArgs.push('--ux-review', uxReview);
}
if (minUxScore) {
  pyArgs.push('--min-ux-score', minUxScore);
}
try {
  run(pyBin, pyArgs);
} catch (err) {
  process.exit(err.status || 2);
}

console.log(`\n[audit] 全部完成！体检报告: ${path.join(outRoot, 'AUDIT_REPORT.md')}`);
