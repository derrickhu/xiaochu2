#!/usr/bin/env node
/**
 * 灵宠消消塔 2 抖音小游戏自动校验 & 预览/上传脚本（基于字节官方 tt-minigame-ide-cli / tmg）：
 *   1. 严格校验 unity/douyin-minigame/ 下的 project.config.json (appid=tt64d6126bfab7cc5502) 与 game.json (usePrivacyCheck=true)
 *   2. 统计代码包体并验证抖音 CDN datapack-manifest.json HTTP 200
 *   3. 自动剔除本地代理环境变量（规避 axios+代理 503 TLS 握手失败），调字节官方 tmg CLI 上传或生成扫码预览二维码
 *   4. 支持 --open-ide 一键在 /Applications/抖音开发者工具.app 打开项目
 *
 * 用法：
 *   node scripts/upload-dy.mjs --mode upload --ver 2.20.0 --desc "抖音首版：侧边栏+桌面+全榜"
 *   node scripts/upload-dy.mjs --mode preview
 *   node scripts/upload-dy.mjs --open-ide
 */
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import https from 'node:https';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const DY_APP_ID = 'tt64d6126bfab7cc5502';
const DY_IDE_APP = '/Applications/抖音开发者工具.app';
const SHARED_CDN_BASE = 'https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx';
const VERSIONS_DIR = path.join(os.homedir(), '.config', 'douyin-devtools-upload', 'versions');

function resolveProjectDir(explicit) {
  if (explicit) return path.resolve(explicit);
  for (const sub of ['tt-minigame', 'minigame']) {
    const p = path.join(ROOT, 'unity', 'douyin-minigame', sub);
    if (fs.existsSync(path.join(p, 'game.js'))) return p;
  }
  return path.join(ROOT, 'unity', 'douyin-minigame');
}

function dirSizeBytes(dir) {
  let total = 0;
  const walk = (d) => {
    for (const e of fs.readdirSync(d, { withFileTypes: true })) {
      const full = path.join(d, e.name);
      if (e.isDirectory()) {
        if (e.name === 'webgl' || e.name === 'StreamingAssets' || e.name === 'native' || e.name === '__MACOSX') continue;
        walk(full);
      } else {
        if (e.name === 'webgl.symbols.json') continue;
        total += fs.statSync(full).size;
      }
    }
  };
  walk(dir);
  return total;
}

function httpGetStatus(url) {
  return new Promise((resolve) => {
    https.get(url, (res) => {
      res.resume();
      resolve(res.statusCode || 0);
    }).on('error', () => resolve(0));
  });
}

function cleanTmgEnv() {
  const env = { ...process.env };
  for (const k of ['HTTP_PROXY', 'HTTPS_PROXY', 'http_proxy', 'https_proxy', 'ALL_PROXY', 'all_proxy', 'GRPC_PROXY']) {
    delete env[k];
  }
  return env;
}

function findTmgCli() {
  const which = spawnSync('which', ['tmg'], { encoding: 'utf-8' });
  if (which.status === 0 && which.stdout.trim()) return { bin: which.stdout.trim(), prefix: [] };
  const nvmBin = path.join(os.homedir(), '.nvm', 'versions', 'node', process.version, 'bin', 'tmg');
  if (fs.existsSync(nvmBin)) return { bin: nvmBin, prefix: [] };
  const localBin = path.join(ROOT, 'node_modules', '.bin', 'tmg');
  if (fs.existsSync(localBin)) return { bin: localBin, prefix: [] };
  return { bin: 'npx', prefix: ['-y', 'tt-minigame-ide-cli'] };
}

async function main() {
  const args = process.argv.slice(2);
  let mode = 'upload';
  let projectArg = '';
  let ver = '';
  let desc = '常规版本更新';
  let channel = '';
  let qrOut = '';
  let skipCdnCheck = false;
  let openIde = false;

  for (let i = 0; i < args.length; i++) {
    const a = args[i];
    if (a === '--mode' && i + 1 < args.length) mode = args[++i];
    else if (a === '--project' && i + 1 < args.length) projectArg = args[++i];
    else if ((a === '--ver' || a === '-v' || a === '--version') && i + 1 < args.length) ver = args[++i].replace(/^v/i, '');
    else if ((a === '--desc' || a === '-d') && i + 1 < args.length) desc = args[++i];
    else if (a === '--channel' && i + 1 < args.length) channel = args[++i];
    else if ((a === '--qr-out' || a === '-o') && i + 1 < args.length) qrOut = args[++i];
    else if (a === '--skip-cdn-check') skipCdnCheck = true;
    else if (a === '--open-ide') openIde = true;
  }

  const projectDir = resolveProjectDir(projectArg);
  if (!fs.existsSync(projectDir)) {
    throw new Error(`未找到抖音小游戏导出目录: ${projectDir}（请先执行 npm run unity:release-dy）`);
  }

  const projCfgPath = path.join(projectDir, 'project.config.json');
  const gameJsonPath = path.join(projectDir, 'game.json');
  if (!fs.existsSync(projCfgPath) || !fs.existsSync(gameJsonPath)) {
    throw new Error(`导出目录缺少 project.config.json 或 game.json: ${projectDir}`);
  }
  const projCfg = JSON.parse(fs.readFileSync(projCfgPath, 'utf-8'));
  const gameJson = JSON.parse(fs.readFileSync(gameJsonPath, 'utf-8'));
  if (projCfg.appid !== DY_APP_ID) {
    throw new Error(`project.config.json appid 不匹配: 期望 ${DY_APP_ID}，实际 ${projCfg.appid}`);
  }
  if (gameJson.usePrivacyCheck !== true) {
    throw new Error('game.json 缺少 usePrivacyCheck: true（抖音提审硬性合规项）');
  }
  const subpkgs = Array.isArray(gameJson.subpackages) ? gameJson.subpackages : [];
  if (!subpkgs.some((s) => s && s.name === 'wasmcode')) {
    throw new Error('game.json 缺少 wasmcode 分包声明');
  }
  if (!subpkgs.some((s) => s && s.name === 'data-package')) {
    throw new Error('game.json 缺少 data-package 分包声明（字节 UnityPlugin 4.46.0 强制要求空 data-package 占位以回退 DATA_CDN，缺声明真机报 loadSubpackage:fail module not found）');
  }
  const dataPkgDir = path.join(projectDir, 'data-package');
  if (!fs.existsSync(path.join(dataPkgDir, 'game.js'))) {
    throw new Error(`缺少 ${path.join(dataPkgDir, 'game.js')}（空分包入口文件）`);
  }
  const strayBin = fs.readdirSync(dataPkgDir).filter((n) => n !== 'game.js');
  if (strayBin.length > 0) {
    throw new Error(`data-package/ 内存在未剥离的大文件: ${strayBin.join(', ')}（CDN 模式下仅应保留空 game.js）`);
  }

  const pkgBytes = dirSizeBytes(projectDir);
  console.log(`[upload-dy] 目录: ${projectDir}`);
  console.log(`[upload-dy] AppID: ${projCfg.appid}, 隐私开关: ${gameJson.usePrivacyCheck}, 分包: ${subpkgs.map((s) => s.name).join('+')}, 代码包估算: ${(pkgBytes / 1048576).toFixed(2)} MB`);

  if (!skipCdnCheck) {
    const gameJsPath = path.join(projectDir, 'game.js');
    const gameJs = fs.existsSync(gameJsPath) ? fs.readFileSync(gameJsPath, 'utf-8') : '';
    const md5Match = gameJs.match(/DATA_FILE_MD5:\s*["']([a-f0-9]+)["']/i);
    const cdnMatch = gameJs.match(/DATA_CDN:\s*["']([^"']+)["']/i);
    const rawCdn = cdnMatch?.[1] || `${SHARED_CDN_BASE}/`;
    if (!rawCdn.endsWith('/')) {
      throw new Error(`game.js 中 DATA_CDN 缺少尾斜杠 (${rawCdn})，可能导致 UnityPlugin 拼接 DATA_CDN + dataFileSubPrefix + filename 404`);
    }
    const cdnBase = rawCdn.replace(/\/+$/, '');
    const checkUrl = md5Match
      ? `${cdnBase}/${md5Match[1]}.webgl.data.unityweb.bin.br`
      : `${cdnBase}/datapack-manifest.json?t=${Date.now()}`;
    const st = await httpGetStatus(checkUrl);
    if (st !== 200) {
      throw new Error(`共享 CDN 校验失败 (HTTP ${st}): ${checkUrl}，请先运行 npm run unity:upload-cdn`);
    }
    console.log(`[upload-dy] 共享 CDN 首包校验通过 (HTTP 200): ${checkUrl}`);
  }

  if (openIde) {
    if (!fs.existsSync(DY_IDE_APP)) throw new Error(`未找到 ${DY_IDE_APP}`);
    console.log(`[upload-dy] 正在使用抖音开发者工具打开 ${projectDir} ...`);
    spawnSync('open', ['-a', DY_IDE_APP, projectDir], { stdio: 'inherit' });
    return;
  }

  // 上传前强制过 4 层真机等价自测门禁（.jslib + 包结构 + 真 WASM 编译与全量 ABI 对齐 + 真 game.js/framework.js 沙盒实跑 + CDN 200）
  const verifyScript = path.join(ROOT, 'scripts', 'verify-douyin-export.mjs');
  if (fs.existsSync(verifyScript)) {
    const verifyArgs = [verifyScript, '--dir', projectDir];
    if (skipCdnCheck) verifyArgs.push('--skip-cdn');
    const vr = spawnSync(process.execPath, verifyArgs, { cwd: ROOT, stdio: 'inherit' });
    if (vr.status !== 0) {
      throw new Error('抖音 4 层真机等价自测门禁未通过，已阻断 tmg upload（严禁把坏包传上体验版）！');
    }
  }

  if (!ver) {
    const pkg = JSON.parse(fs.readFileSync(path.join(ROOT, 'package.json'), 'utf-8'));
    ver = String(pkg.version || '2.20.0');
  }

  const finalQr = qrOut
    ? path.resolve(qrOut)
    : path.join(ROOT, 'tmp', 'release_gate', mode === 'preview' ? 'douyin_preview_qr.png' : 'douyin_upload_qr.png');
  fs.mkdirSync(path.dirname(finalQr), { recursive: true });

  const cli = findTmgCli();
  const cliArgs = mode === 'preview'
    ? [...cli.prefix, 'preview', projectDir, '-o', finalQr]
    : [...cli.prefix, 'upload', projectDir, '-v', ver, '-c', desc, '-o', finalQr];
  if (mode === 'upload' && channel) {
    cliArgs.push('--channel', String(channel));
  }

  console.log(`\n▶ ${cli.bin} ${cliArgs.join(' ')}`);
  const res = spawnSync(cli.bin, cliArgs, { cwd: ROOT, env: cleanTmgEnv(), stdio: 'inherit' });
  if (res.status !== 0) {
    throw new Error(
      `字节官方 CLI (${mode}) 返回 exit ${res.status}。` +
      `若登录态失效，请执行一次：env -u HTTP_PROXY -u HTTPS_PROXY -u http_proxy -u https_proxy -u ALL_PROXY -u all_proxy tmg login -m`,
    );
  }

  if (mode === 'upload') {
    fs.mkdirSync(VERSIONS_DIR, { recursive: true });
    fs.writeFileSync(
      path.join(VERSIONS_DIR, `${DY_APP_ID}.json`),
      JSON.stringify({ appId: DY_APP_ID, version: ver, desc, channel, qrOut: finalQr, uploadedAt: new Date().toISOString() }, null, 2) + '\n',
      'utf-8',
    );
    console.log(`\n🎉 抖音小游戏 v${ver} 上传成功！测试码: ${finalQr}`);
  } else {
    console.log(`\n🎉 抖音真机预览二维码已生成: ${finalQr}`);
  }
}

main().catch((err) => {
  console.error('\n❌ [upload-dy] 中断:', err?.message || err);
  process.exit(1);
});
