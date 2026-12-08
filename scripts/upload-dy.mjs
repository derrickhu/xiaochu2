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
import http from 'node:http';
import https from 'node:https';
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const GAME_KEY = 'petTower';
const DY_APP_ID = 'tt64d6126bfab7cc5502';
const DY_IDE_APP = '/Applications/抖音开发者工具.app';
const SHARED_CDN_BASE = 'https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx';
const VERSIONS_DIR = path.join(os.homedir(), '.config', 'douyin-devtools-upload', 'versions');

function readGaBasicPassword() {
  if (process.env.GA_BASIC_AUTH_PASSWORD) return process.env.GA_BASIC_AUTH_PASSWORD.trim();
  if (process.env.GA_ACCESS_PASSWORD) return process.env.GA_ACCESS_PASSWORD.trim();
  const parent = path.resolve(ROOT, '..');
  const candidates = [
    { p: path.join(parent, 'game-analysis', 'Dockerfile'), rx: /^\s*ENV\s+GA_BASIC_AUTH_PASSWORD\s*=\s*(.+)\s*$/m },
    { p: path.join(parent, 'babySaver', 'miniprogram', 'utils', 'config.js'), rx: /accessPassword\s*:\s*['"]([^'"]+)['"]/ },
    { p: path.join(parent, 'game-analysis', '.env'), rx: /^\s*GA_BASIC_AUTH_PASSWORD\s*=\s*(.+)\s*$/m },
  ];
  for (const c of candidates) {
    try {
      if (!fs.existsSync(c.p)) continue;
      const m = fs.readFileSync(c.p, 'utf-8').match(c.rx);
      if (m && m[1]) return m[1].trim().replace(/^['"]|['"]$/g, '');
    } catch (_) {}
  }
  return '';
}

function runCommandStreaming(bin, argv, opts) {
  return new Promise((resolve) => {
    let stdout = '';
    let stderr = '';
    const child = spawn(bin, argv, { cwd: opts.cwd, env: opts.env, stdio: ['inherit', 'pipe', 'pipe'] });
    child.stdout.on('data', (chunk) => {
      const text = chunk.toString('utf-8');
      stdout += text;
      process.stdout.write(text);
    });
    child.stderr.on('data', (chunk) => {
      const text = chunk.toString('utf-8');
      stderr += text;
      process.stderr.write(text);
    });
    child.on('close', (code) => resolve({ status: code ?? 1, stdout, stderr }));
    child.on('error', (err) => resolve({ status: 1, stdout, stderr: `${stderr}\n${err.message}` }));
  });
}

async function reportDouyinUploadToReleaseCenter({
  version,
  desc,
  packageSizeKb,
  cdnDataUrl,
  qrFilePath,
  qrShortUrl,
  testChannel,
}) {
  const password = readGaBasicPassword();
  if (!password) {
    console.warn('[upload-dy] 未读取到 GA_BASIC_AUTH_PASSWORD，跳过经分版本中心上报');
    return;
  }
  const endpoint =
    process.env.GA_RELEASE_REPORT_URL ||
    'https://www.luckygua.cn/game-analysis/api/manage/releases/report';
  let gitCommit = '';
  try {
    gitCommit = execFileSync('git', ['rev-parse', '--short', 'HEAD'], {
      cwd: ROOT,
      encoding: 'utf-8',
      stdio: ['ignore', 'pipe', 'ignore'],
    }).trim();
  } catch (_) {}
  let qrDataUrl = '';
  try {
    if (qrFilePath && fs.existsSync(qrFilePath)) {
      qrDataUrl = `data:image/png;base64,${fs.readFileSync(qrFilePath).toString('base64')}`;
    }
  } catch (_) {}

  const payload = JSON.stringify({
    game_key: GAME_KEY,
    app_id: DY_APP_ID,
    platform: 'douyin',
    version,
    description: desc,
    package_size_kb: packageSizeKb,
    cdn_data_url: cdnDataUrl,
    git_commit: gitCommit,
    qr_data_url: qrDataUrl,
    qr_short_url: qrShortUrl || '',
    test_channel: testChannel || '1',
    uploaded_by: os.userInfo().username || 'tmg',
    source: 'cli',
  });
  const authHeader = `Basic ${Buffer.from(`ga:${password}`).toString('base64')}`;
  await new Promise((resolve) => {
    try {
      const u = new URL(endpoint);
      const lib = u.protocol === 'https:' ? https : http;
      const req = lib.request(
        u,
        {
          method: 'POST',
          headers: {
            'Content-Type': 'application/json',
            'Content-Length': Buffer.byteLength(payload),
            Authorization: authHeader,
          },
          timeout: 10000,
        },
        (res) => {
          let body = '';
          res.on('data', (d) => (body += d));
          res.on('end', () => {
            if (res.statusCode && res.statusCode >= 200 && res.statusCode < 300) {
              console.log(`  📋 已自动同步抖音测试版 v${version} 与测试码到经分版本管理中心 (通道=${testChannel || '1'}${qrShortUrl ? ', ' + qrShortUrl : ''})`);
            } else {
              console.warn(`  ⚠️ 上报经分版本中心返回 HTTP ${res.statusCode}: ${body.slice(0, 200)}`);
            }
            resolve();
          });
        },
      );
      req.on('error', (err) => {
        console.warn(`  ⚠️ 上报经分版本中心失败: ${err.message}`);
        resolve();
      });
      req.on('timeout', () => {
        req.destroy();
        resolve();
      });
      req.write(payload);
      req.end();
    } catch (_) {
      resolve();
    }
  });
}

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

  let checkedCdnUrl = '';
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
    checkedCdnUrl = checkUrl;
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
  const res = await runCommandStreaming(cli.bin, cliArgs, { cwd: ROOT, env: cleanTmgEnv() });
  if (res.status !== 0) {
    throw new Error(
      `字节官方 CLI (${mode}) 返回 exit ${res.status}。` +
      `若登录态失效，请执行一次：env -u HTTP_PROXY -u HTTPS_PROXY -u http_proxy -u https_proxy -u ALL_PROXY -u all_proxy tmg login -m`,
    );
  }

  const combinedOut = `${res.stdout}\n${res.stderr}`;
  const shortUrlMatch =
    combinedOut.match(/二维码信息[：:]\s*(https?:\/\/\S+)/i) ||
    combinedOut.match(/(https?:\/\/t\.zijieimg\.com\/[^\s"'<>]+)/i);
  const qrShortUrl = shortUrlMatch ? shortUrlMatch[1].trim() : '';
  const channelMatch = combinedOut.match(/测试通道[：:\s]*([0-9A-Za-z_-]+)/i);
  const resolvedChannel = channel || (channelMatch ? channelMatch[1] : '1');

  if (mode === 'upload') {
    fs.mkdirSync(VERSIONS_DIR, { recursive: true });
    fs.writeFileSync(
      path.join(VERSIONS_DIR, `${DY_APP_ID}.json`),
      JSON.stringify({ appId: DY_APP_ID, version: ver, desc, channel: resolvedChannel, qrShortUrl, qrOut: finalQr, uploadedAt: new Date().toISOString() }, null, 2) + '\n',
      'utf-8',
    );
    await reportDouyinUploadToReleaseCenter({
      version: ver,
      desc,
      packageSizeKb: Math.round(pkgBytes / 1024),
      cdnDataUrl: checkedCdnUrl,
      qrFilePath: finalQr,
      qrShortUrl,
      testChannel: resolvedChannel,
    });
    console.log(`\n🎉 抖音小游戏 v${ver} 上传成功！测试码: ${finalQr}${qrShortUrl ? ' (' + qrShortUrl + ')' : ''}`);
  } else {
    console.log(`\n🎉 抖音真机预览二维码已生成: ${finalQr}`);
  }
}

main().catch((err) => {
  console.error('\n❌ [upload-dy] 中断:', err?.message || err);
  process.exit(1);
});
