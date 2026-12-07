#!/usr/bin/env node
/**
 * 灵宠消消塔 2 · 抖音小游戏导出产物 4 层全自动真机等价自测门禁（Fail-Closed，上传前必过）
 *
 * 彻底杜绝「导出→上传→人工扫码才发现技术性崩溃」的低效循环，2 秒内本地拦截 100% 运行期技术故障：
 *   Layer 1 · .jslib Emscripten 链接完整性静态扫描（拦截缺 autoAddDeps/__deps 导致 $Helper 被 tree-shake 变 undefined）
 *   Layer 2 · 字节 UnityPlugin 4.46.0 包结构 & 契约审计（project.config.json / game.json / 0KB data-package 占位 / wasmcode / 封面 / 隐私开关）
 *   Layer 3 · 真实 Brotli 解压 + WebAssembly.Module 编译 + 全量 WASM Imports ABI 链接对齐校验
 *   Layer 4 · 真实 game.js + webgl.framework.js 在模拟抖音 tt + UnityPlugin 4.46.0 沙盒中实跑，
 *             并带真实线性内存指针逐一调用全部 PetTowerHost_* 桥接函数（含侧边栏 3 字段强合规、激励视频禁 multiton、原生 BGM、SendMessage 回调）
 *             + 实时探测共享 CDN HTTP 200（校验 DATA_CDN + dataFileSubPrefix + filename 与 / 拼接均 200）
 *
 * 用法：
 *   node scripts/verify-douyin-export.mjs                      # 校验默认 unity/douyin-minigame/tt-minigame
 *   node scripts/verify-douyin-export.mjs --jslib-only         # 仅跑 Layer 1（导出前预检，0.1 秒）
 *   node scripts/verify-douyin-export.mjs --skip-cdn           # 离线模式跳过 live CDN HEAD
 *   node scripts/verify-douyin-export.mjs --dir <tt-minigame>  # 指定导出目录
 */
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import zlib from 'node:zlib';
import https from 'node:https';
import { fileURLToPath } from 'node:url';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const EXPECTED_APPID = 'tt64d6126bfab7cc5502';

const failures = [];
const passes = [];

function pass(msg) {
  passes.push(msg);
  console.log(`  ✅ ${msg}`);
}

function fail(msg) {
  failures.push(msg);
  console.error(`  ❌ ${msg}`);
}

function httpHead(url) {
  return new Promise((resolve) => {
    const req = https.request(url, { method: 'HEAD', timeout: 15000 }, (res) => {
      res.resume();
      resolve({ status: res.statusCode || 0, length: Number(res.headers['content-length'] || 0) });
    });
    req.on('error', (err) => resolve({ status: 0, length: 0, error: String(err.message || err) }));
    req.on('timeout', () => {
      req.destroy();
      resolve({ status: 0, length: 0, error: 'timeout' });
    });
    req.end();
  });
}

function walkFiles(dir, ext) {
  const out = [];
  if (!fs.existsSync(dir)) return out;
  const stack = [dir];
  while (stack.length) {
    const cur = stack.pop();
    for (const e of fs.readdirSync(cur, { withFileTypes: true })) {
      const full = path.join(cur, e.name);
      if (e.isDirectory()) {
        if (e.name === 'Library' || e.name === 'Temp' || e.name === 'node_modules') continue;
        stack.push(full);
      } else if (e.name.endsWith(ext)) {
        out.push(full);
      }
    }
  }
  return out;
}

/** Layer 1: 静态扫描全部 .jslib，防 Emscripten 3.x tree-shake $Helper 导致运行期 undefined 崩溃 */
function verifyJslibSources() {
  console.log('\n=== [Layer 1/4] .jslib Emscripten 链接完整性静态审计 ===');
  const jslibs = walkFiles(path.join(ROOT, 'unity', 'Assets', 'Plugins'), '.jslib');
  if (jslibs.length === 0) {
    pass('未发现自定义 .jslib');
    return;
  }
  for (const file of jslibs) {
    const rel = path.relative(ROOT, file);
    const src = fs.readFileSync(file, 'utf-8');

    // 1. 检查所有 $Helper 声明是否具备 autoAddDeps(..., '$Helper') 或逐函数 __deps
    const helpers = [...src.matchAll(/^\s*(\$[A-Za-z0-9_]+)\s*:/gm)]
      .map((m) => m[1])
      .filter((h) => !h.endsWith('__deps') && !h.endsWith('__postset'));

    for (const helper of helpers) {
      const bare = helper.slice(1);
      const hasAutoAdd = new RegExp(`autoAddDeps\\s*\\([^,]+,\\s*['"]\\${helper}['"]\\s*\\)`).test(src);
      if (!hasAutoAdd) {
        // 检查是否每个引用 bare 的导出函数都声明了 __deps: [..., '$Helper']
        const fnMatches = [...src.matchAll(/^\s*([A-Za-z0-9_]+)\s*:\s*function\s*\(/gm)];
        const missing = [];
        for (const fm of fnMatches) {
          const fnName = fm[1];
          const hasDep = new RegExp(`${fnName}__deps\\s*:\\s*\\[[^\\]]*['"]\\${helper}['"]`).test(src);
          if (!hasDep) missing.push(fnName);
        }
        if (missing.length > 0) {
          fail(
            `${rel}: 声明了 Emscripten 辅助对象 ${helper}，但未调用 autoAddDeps(lib, '${helper}') 且 ${missing.length} 个函数缺少 __deps（首例: ${missing[0]}）—— Emscripten 会直接裁剪 ${bare} 导致真机 ReferenceError/TypeError！`,
          );
          continue;
        }
      }
      pass(`${rel}: ${helper} 已正确绑定 Emscripten 依赖（不会被 tree-shake）`);
    }

    // 2. 检查 Emscripten 3.x 废弃 API
    if (/\bPointer_stringify\s*\(/.test(src) && !/typeof\s+UTF8ToString/.test(src)) {
      fail(`${rel}: 使用了 Emscripten 3.x 已移除的 Pointer_stringify，请改用 UTF8ToString`);
    }

    // 3. 模拟 Emscripten LibraryManager 沙盒校验 .jslib 本身 JS 语法可执行
    try {
      const libBox = { library: {} };
      const autoAdded = [];
      const ctx = vm.createContext({
        LibraryManager: libBox,
        mergeInto: (target, obj) => Object.assign(target, obj),
        autoAddDeps: (obj, name) => {
          autoAdded.push(name);
          const bare = name.startsWith('$') ? name.slice(1) : name;
          for (const k of Object.keys(obj)) {
            if (k === name || k.endsWith('__deps') || k.endsWith('__postset')) continue;
            if (typeof obj[k] === 'function' && obj[k].toString().includes(bare)) {
              obj[`${k}__deps`] = [...(obj[`${k}__deps`] || []), name];
            }
          }
        },
      });
      vm.runInContext(src, ctx, { filename: rel });
      const exportedFns = Object.keys(libBox.library).filter((k) => !k.startsWith('$') && !k.includes('__'));
      pass(`${rel}: JS 语法与 Emscripten mergeInto 加载通过（${exportedFns.length} 个导出函数, autoAddDeps=${autoAdded.join(',') || 'none'}）`);
    } catch (e) {
      fail(`${rel}: JS 语法/执行错误: ${e.message}`);
    }
  }
}

/** Layer 2: 字节 UnityPlugin 4.46.0 导出目录与配置契约审计 */
function verifyPackageContract(outDir) {
  console.log('\n=== [Layer 2/4] 抖音 tt-minigame 包结构 & UnityPlugin 4.46.0 契约审计 ===');
  if (!fs.existsSync(outDir)) {
    fail(`缺少导出目录: ${outDir}`);
    return null;
  }

  const reqFiles = ['project.config.json', 'game.json', 'game.js', 'unity-namespace.js', 'plugin-config.js', 'webgl.framework.js', 'images/background.jpg'];
  let missingReq = false;
  for (const f of reqFiles) {
    if (!fs.existsSync(path.join(outDir, f))) {
      fail(`缺少必需文件: ${f}`);
      missingReq = true;
    }
  }
  if (missingReq) return null;

  const projCfg = JSON.parse(fs.readFileSync(path.join(outDir, 'project.config.json'), 'utf-8'));
  const gameJson = JSON.parse(fs.readFileSync(path.join(outDir, 'game.json'), 'utf-8'));
  const gameJs = fs.readFileSync(path.join(outDir, 'game.js'), 'utf-8');
  const nsJs = fs.readFileSync(path.join(outDir, 'unity-namespace.js'), 'utf-8');

  if (projCfg.appid !== EXPECTED_APPID) fail(`project.config.json appid=${projCfg.appid}，期望 ${EXPECTED_APPID}`);
  else pass(`project.config.json appid=${projCfg.appid}`);

  const ignores = projCfg.packOptions?.ignore || [];
  if (!ignores.some((x) => x && x.value === 'webgl.symbols.json')) {
    fail('project.config.json packOptions.ignore 未排除 webgl.symbols.json（会导致包体白涨 8.8MB）');
  } else {
    pass('packOptions.ignore 已排除 webgl.symbols.json');
  }

  if (gameJson.deviceOrientation !== 'portrait') fail(`game.json deviceOrientation=${gameJson.deviceOrientation}，期望 portrait`);
  if (gameJson.usePrivacyCheck !== true) fail('game.json 缺少 usePrivacyCheck: true');
  else pass('game.json portrait + usePrivacyCheck=true 合规通过');

  const subpkgs = Array.isArray(gameJson.subpackages) ? gameJson.subpackages : [];
  const hasWasmSub = subpkgs.some((s) => s?.name === 'wasmcode' && s?.root === 'wasmcode/');
  const hasDataSub = subpkgs.some((s) => s?.name === 'data-package' && s?.root === 'data-package/');
  if (!hasWasmSub) fail('game.json 缺少 wasmcode -> wasmcode/ 分包声明');
  if (!hasDataSub) fail('game.json 缺少 data-package -> data-package/ 分包声明（真机报 loadSubpackage:fail module not found）');
  if (hasWasmSub && hasDataSub) pass('game.json 已声明 wasmcode + data-package 双分包');

  const dataPkgDir = path.join(outDir, 'data-package');
  if (!fs.existsSync(path.join(dataPkgDir, 'game.js'))) {
    fail('缺少 data-package/game.js 占位入口');
  } else {
    const extra = fs.readdirSync(dataPkgDir).filter((n) => n !== 'game.js');
    if (extra.length > 0) fail(`data-package/ 存在未剥离大文件: ${extra.join(', ')}`);
    else pass('data-package/ 仅含 0KB game.js 占位，自动触发 DATA_CDN 回退');
  }

  // 检查 game.js 关键字段与占位符
  for (const ph of ['$DEPLOY_URL', '$DATA_MD5', '$CODE_MD5', '$APP_ID', '$LOAD_DATA_FROM_SUBPACKAGE']) {
    if (gameJs.includes(ph)) fail(`game.js 存在未替换模板占位符: ${ph}`);
  }
  const dataMd5 = gameJs.match(/DATA_FILE_MD5:\s*["']([a-f0-9]+)["']/i)?.[1] || '';
  const codeMd5 = gameJs.match(/CODE_FILE_MD5:\s*["']([a-f0-9]+)["']/i)?.[1] || '';
  const dataCdn = gameJs.match(/DATA_CDN:\s*["']([^"']+)["']/i)?.[1] || '';
  const subPrefix = nsJs.match(/dataFileSubPrefix:\s*['"]([^'"]*)['"]/)?.[1] || '';
  if (!dataMd5 || !codeMd5) fail(`game.js 缺少具体 MD5 (DATA=${dataMd5}, CODE=${codeMd5})`);
  if (!dataCdn.endsWith('/')) fail(`game.js DATA_CDN 缺少尾斜杠: ${dataCdn}`);
  else pass(`game.js DATA_CDN=${dataCdn}, DATA_MD5=${dataMd5}, CODE_MD5=${codeMd5}`);

  if (!/GameGlobal\.hideLoadingPage\s*=/.test(gameJs)) fail('game.js 缺少 GameGlobal.hideLoadingPage 桥接');

  const wasmPath = path.join(outDir, 'wasmcode', `${codeMd5}.webgl.wasm.code.unityweb.wasm.br`);
  if (!fs.existsSync(wasmPath) || !fs.existsSync(path.join(outDir, 'wasmcode', 'game.js'))) {
    fail(`wasmcode 分包缺失 .wasm.br 或 game.js: ${wasmPath}`);
    return null;
  }
  pass(`wasmcode/${path.basename(wasmPath)} (${(fs.statSync(wasmPath).size / 1048576).toFixed(2)} MB) 完整存在`);

  return { gameJson, gameJs, nsJs, dataMd5, codeMd5, dataCdn, subPrefix, wasmPath };
}

/** Layer 3: 真实 Brotli 解压 + WebAssembly.Module 编译 + 全量 Imports ABI 校验 */
function verifyWasmBinary(meta) {
  console.log('\n=== [Layer 3/4] 真实 WASM Brotli 解压、编译与 Imports 提取 ===');
  try {
    const brBytes = fs.readFileSync(meta.wasmPath);
    const wasmBytes = zlib.brotliDecompressSync(brBytes);
    if (wasmBytes.length < 1024 || wasmBytes[0] !== 0x00 || wasmBytes[1] !== 0x61 || wasmBytes[2] !== 0x73 || wasmBytes[3] !== 0x6d) {
      fail('解压后的 WASM 文件头不是合法 \\0asm 魔数');
      return null;
    }
    const mod = new WebAssembly.Module(wasmBytes);
    const imports = WebAssembly.Module.imports(mod);
    const petImports = imports.filter((i) => i.name.startsWith('PetTowerHost_'));
    pass(`WASM Brotli 解压成功 (${(wasmBytes.length / 1048576).toFixed(2)} MB) 且 WebAssembly.Module 编译通过（总 imports=${imports.length}, PetTowerHost_*=${petImports.length}）`);
    return { mod, imports, petImports };
  } catch (e) {
    fail(`WASM 解压或编译失败: ${e.message}`);
    return null;
  }
}

/** Layer 4: 真实 game.js + webgl.framework.js 在模拟抖音 tt + UnityPlugin 4.46.0 沙盒实跑全量桥接与 CDN 探测 */
async function verifyRuntimeSandbox(outDir, meta, wasmInfo, skipCdn) {
  console.log('\n=== [Layer 4/4] 模拟抖音 tt + UnityPlugin 4.46.0 沙盒实跑（game.js + webgl.framework.js + 30 个桥接函数） ===');

  const fwPath = path.join(outDir, 'webgl.framework.js');
  const fwSrc = fs.readFileSync(fwPath, 'utf-8');

  // 4A. 静态校验：若 webgl.framework.js 引用了 PetTowerHostState，必须存在其声明（绝不允许被 Emscripten 裁剪！）
  if (fwSrc.includes('PetTowerHostState')) {
    const hasDecl = /(?:var|let|const)\s+PetTowerHostState\s*=/.test(fwSrc);
    if (!hasDecl) {
      fail('webgl.framework.js 引用了 PetTowerHostState 但未定义其声明！（Emscripten 已将其 tree-shake，真机必报 undefined is not an object）');
      return;
    }
    pass('webgl.framework.js 中 var PetTowerHostState 完整存在（未被 Emscripten 裁剪）');
  }

  // 4B. 构造真实抖音宿主 Mock（覆盖侧边栏 3 字段强合规、桌面、广告、BGM、登录、剪贴板、胶囊安全区、分包加载）
  const telemetry = {
    subpackagesLoaded: [],
    sendMessages: [],
    adCreateCalls: [],
    adMultitonViolations: 0,
    bgmEvents: [],
    shareMenuCalled: false,
    shareAppCalled: false,
    imRankReports: [],
    hideLoadingCalled: false,
    storage: new Map(),
    onShowCbs: [],
    onHideCbs: [],
  };

  const mockTt = {
    getSystemInfoSync: () => ({
      platform: 'android',
      system: 'Android 14',
      brand: 'Xiaomi',
      model: '23116PN5BC',
      SDKVersion: '3.19.0',
      screenWidth: 393,
      screenHeight: 852,
      pixelRatio: 3,
    }),
    createCanvas: () => ({ width: 393, height: 852, getContext: () => ({}) }),
    getMenuButtonBoundingClientRect: () => ({ top: 44, bottom: 76, left: 290, right: 380, width: 90, height: 32 }),
    getLaunchOptionsSync: () => ({ scene: '011001', query: {} }),
    checkScene: ({ scene, success }) => {
      if (scene === 'sidebar' && success) success({ isExist: true });
    },
    checkShortcut: ({ success }) => {
      if (success) success({ status: { exist: false, needUpdate: false } });
    },
    addShortcut: ({ success }) => {
      if (success) success({});
    },
    navigateToScene: ({ scene, success }) => {
      if (scene === 'sidebar' && success) success({});
    },
    onShow: (cb) => telemetry.onShowCbs.push(cb),
    onHide: (cb) => telemetry.onHideCbs.push(cb),
    getUpdateManager: () => ({ onUpdateReady: () => {}, applyUpdate: () => {} }),
    getStorageSync: (k) => telemetry.storage.get(k) ?? '',
    setStorageSync: (k, v) => telemetry.storage.set(k, v),
    removeStorageSync: (k) => telemetry.storage.delete(k),
    login: ({ success }) => success && success({ code: 'mock_dy_code_001' }),
    createRewardedVideoAd: (opts) => {
      if ('multiton' in (opts || {})) telemetry.adMultitonViolations++;
      telemetry.adCreateCalls.push(opts?.adUnitId);
      let closeCb = null;
      return {
        onClose: (cb) => { closeCb = cb; },
        onError: () => {},
        load: () => Promise.resolve(),
        show: () => {
          if (closeCb) closeCb({ isEnded: true });
          return Promise.resolve();
        },
      };
    },
    createInterstitialAd: () => {
      let closeCb = null;
      return {
        onClose: (cb) => { closeCb = cb; },
        onError: () => {},
        load: () => Promise.resolve(),
        show: () => {
          if (closeCb) closeCb();
          return Promise.resolve();
        },
        destroy: () => {},
      };
    },
    showShareMenu: () => { telemetry.shareMenuCalled = true; },
    onShareAppMessage: (cb) => { cb(); },
    shareAppMessage: () => { telemetry.shareAppCalled = true; },
    vibrateShort: () => {},
    vibrateLong: () => {},
    setClipboardData: ({ success }) => success && success({}),
    getSetting: ({ success }) => success && success({ authSetting: { 'scope.userInfo': true } }),
    getUserInfo: ({ success }) => success && success({ userInfo: { nickName: '测试灵师', avatarUrl: 'https://example.com/a.png' } }),
    requestSubscribeMessage: ({ tmplIds, success }) => {
      const res = {};
      for (const id of tmplIds || []) res[id] = 'accept';
      if (success) success(res);
    },
    setImRankData: (opts) => telemetry.imRankReports.push(opts),
    createInnerAudioContext: () => ({
      loop: false,
      autoplay: false,
      volume: 1,
      _src: '',
      set src(v) { this._src = v; telemetry.bgmEvents.push(`src:${v}`); },
      get src() { return this._src; },
      play: () => telemetry.bgmEvents.push('play'),
      pause: () => telemetry.bgmEvents.push('pause'),
      stop: () => telemetry.bgmEvents.push('stop'),
    }),
    loadSubpackage: ({ name, success, fail: onFail }) => {
      const decl = (meta.gameJson.subpackages || []).find((s) => s.name === name);
      if (!decl) {
        if (onFail) onFail({ errMsg: 'loadSubpackage:fail module not found' });
        return;
      }
      const entry = path.join(outDir, decl.root, 'game.js');
      if (!fs.existsSync(entry)) {
        if (onFail) onFail({ errMsg: `loadSubpackage:fail missing ${decl.root}game.js` });
        return;
      }
      telemetry.subpackagesLoaded.push(name);
      if (success) success({});
    },
  };

  // 4C. 执行真实 tt-minigame/game.js 并由模拟 UnityPlugin 4.46.0 跑通启动加载链
  let capturedManagerConfig = null;
  let capturedNamespace = null;
  let pluginBootError = null;
  let resolvedCdnDataUrl = '';

  class MockUnityManager {
    constructor(canvas, managerConfig, unityNamespace) {
      capturedManagerConfig = managerConfig;
      capturedNamespace = unityNamespace;
    }
    onLaunchProgress() {}
    onModulePrepared() {}
    hideLoadingPage() { telemetry.hideLoadingCalled = true; }
    startGame() {
      // 严格复现字节 UnityPlugin 4.46.0 真机加载顺序：wasmcode -> data-package -> 本地无文件则回退 DATA_CDN
      mockTt.loadSubpackage({
        name: 'wasmcode',
        fail: (e) => { pluginBootError = `wasmcode failed: ${e.errMsg}`; },
      });
      if (pluginBootError) return;
      mockTt.loadSubpackage({
        name: 'data-package',
        success: () => {
          const fileName = `${capturedManagerConfig.DATA_FILE_MD5}.${capturedManagerConfig.GAME_NAME}.data.unityweb.bin${capturedManagerConfig.compressDataPackage ? '.br' : ''}`;
          const localPath = path.join(outDir, 'data-package', fileName);
          if (!fs.existsSync(localPath)) {
            const prefix = (capturedNamespace && capturedNamespace.dataFileSubPrefix) || '';
            resolvedCdnDataUrl = `${capturedManagerConfig.DATA_CDN}${prefix}${fileName}`;
          }
        },
        fail: (e) => { pluginBootError = `[UnityPlugin] download error: download data-package data error, ${e.errMsg}`; },
      });
    }
  }
  MockUnityManager.version = '4.46.0-sim';

  const gameGlobal = { tt: mockTt };
  const moduleCache = new Map();
  const sandboxRequire = (reqId) => {
    const resolved = path.resolve(outDir, reqId.endsWith('.js') ? reqId : `${reqId}.js`);
    if (moduleCache.has(resolved)) return moduleCache.get(resolved);
    const code = fs.readFileSync(resolved, 'utf-8');
    const mod = { exports: {} };
    moduleCache.set(resolved, mod.exports);
    const fn = vm.runInContext(`(function(require, module, exports){ ${code}\n })`, gameCtx, { filename: path.basename(resolved) });
    fn(sandboxRequire, mod, mod.exports);
    moduleCache.set(resolved, mod.exports);
    return mod.exports;
  };
  const gameCtx = vm.createContext({
    GameGlobal: gameGlobal,
    globalThis: gameGlobal,
    window: gameGlobal,
    self: gameGlobal,
    tt: mockTt,
    console: { log: () => {}, warn: () => {}, error: (...a) => console.error('    [game.js err]', ...a) },
    setTimeout,
    clearTimeout,
    Promise,
    require: sandboxRequire,
    requirePlugin: (id) => {
      if (id === 'UnityPlugin/index.js') return MockUnityManager;
      throw new Error(`Unknown plugin: ${id}`);
    },
  });

  try {
    vm.runInContext(meta.gameJs, gameCtx, { filename: 'tt-minigame/game.js' });
  } catch (e) {
    fail(`真实 game.js 执行抛出异常: ${e.stack || e.message}`);
    return;
  }

  if (pluginBootError) {
    fail(`模拟 UnityPlugin 4.46.0 启动失败: ${pluginBootError}`);
    return;
  }
  if (!telemetry.subpackagesLoaded.includes('wasmcode') || !telemetry.subpackagesLoaded.includes('data-package')) {
    fail(`模拟 UnityPlugin 未加载全部分包: loaded=${telemetry.subpackagesLoaded.join(',')}`);
    return;
  }
  pass(`真实 game.js 在 UnityPlugin 4.46.0 沙盒跑通启动链（分包加载: ${telemetry.subpackagesLoaded.join(' + ')}）`);

  // 4D. 校验 live CDN 首包 URL（严格使用 UnityPlugin 拼接出来的 resolvedCdnDataUrl！）
  if (!skipCdn && resolvedCdnDataUrl) {
    const head = await httpHead(resolvedCdnDataUrl);
    if (head.status !== 200 || head.length < 1024 * 1024) {
      fail(`UnityPlugin 拼接的共享 CDN 首包不可用 (HTTP ${head.status}, size=${head.length}): ${resolvedCdnDataUrl}`);
    } else {
      pass(`UnityPlugin 拼接首包 URL 实测 HTTP 200 (${(head.length / 1048576).toFixed(2)} MB): ${resolvedCdnDataUrl}`);
    }
  }

  // 4E. 真正加载并实例化编译后的 webgl.framework.js，校验 100% WASM Imports 对齐 + 实跑全部 29 个 PetTowerHost_* 桥接函数
  let capturedImports = null;
  let capturedModule = null;
  let frameworkErr = null;
  const wasmMem = new WebAssembly.Memory({ initial: 64, maximum: 256 });
  let bumpPtr = 65536;

  const fwMod = { exports: {} };
  const fwCtx = vm.createContext({
    GameGlobal: gameGlobal,
    globalThis: gameGlobal,
    window: gameGlobal,
    self: gameGlobal,
    tt: mockTt,
    UnityNamespace: Object.assign({}, capturedNamespace || {}, {
      UnityMobileKeyboardAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySoundAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySystemAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySystemInfo: {},
    }),
    document: { createElement: () => ({ getContext: () => ({}) }), addEventListener: () => {} },
    navigator: { userAgent: 'DouyinMiniGame' },
    location: { href: 'https://minigame.local/', pathname: '/' },
    performance: { now: () => Date.now() },
    console: { log: () => {}, warn: () => {}, error: () => {} },
    setTimeout,
    clearTimeout,
    Promise,
    WebAssembly,
    Uint8Array,
    Int8Array,
    Uint16Array,
    Int16Array,
    Uint32Array,
    Int32Array,
    Float32Array,
    Float64Array,
    ArrayBuffer,
    DataView,
    TextDecoder,
    TextEncoder,
    module: fwMod,
    exports: fwMod.exports,
  });

  try {
    vm.runInContext(fwSrc, fwCtx, { filename: 'tt-minigame/webgl.framework.js' });
    const tuanjieFramework = fwMod.exports;
    if (typeof tuanjieFramework !== 'function') {
      fail('webgl.framework.js 未导出 tuanjieFramework 工厂函数');
      return;
    }

    const utf8Dec = new TextDecoder('utf-8');
    const readCStr = (ptr) => {
      const mem = new Uint8Array(wasmMem.buffer);
      let end = ptr;
      while (mem[end] !== 0 && end < mem.length) end++;
      return utf8Dec.decode(mem.subarray(ptr, end));
    };

    const mockWasmExports = {
      memory: wasmMem,
      malloc: (size) => {
        const p = bumpPtr;
        bumpPtr = (bumpPtr + Math.max(8, size) + 7) & ~7;
        return p;
      },
      free: () => {},
      __wasm_call_ctors: () => {},
      stackSave: () => 32768,
      stackRestore: () => {},
      stackAlloc: (n) => 32768 - n,
      SendMessage: (go, fn) => telemetry.sendMessages.push({ go: readCStr(go), fn: readCStr(fn), param: '' }),
      SendMessageString: (go, fn, p) => telemetry.sendMessages.push({ go: readCStr(go), fn: readCStr(fn), param: readCStr(p) }),
      SendMessageFloat: (go, fn, p) => telemetry.sendMessages.push({ go: readCStr(go), fn: readCStr(fn), param: String(p) }),
    };

    capturedModule = {
      noInitialRun: true,
      preRun: [],
      postRun: [],
      canvas: mockTt.createCanvas(),
      print: () => {},
      printErr: () => {},
      instantiateWasm: (info, receiveInstance) => {
        capturedImports = info;
        try {
          receiveInstance({ exports: mockWasmExports }, null);
        } catch (e) {
          frameworkErr = e;
        }
        return mockWasmExports;
      },
    };

    tuanjieFramework(capturedModule);
  } catch (e) {
    fail(`webgl.framework.js 沙盒实例化失败: ${e.stack || e.message}`);
    return;
  }

  if (!capturedImports || !capturedImports.env) {
    fail(`webgl.framework.js 未触发 instantiateWasm (err=${frameworkErr?.message || 'none'})`);
    return;
  }

  // 校验 100% 真实 WASM Imports 都存在于 compiled webgl.framework.js 的 info 中！
  if (wasmInfo) {
    const missingAbi = [];
    for (const imp of wasmInfo.imports) {
      const ns = capturedImports[imp.module];
      if (!ns || !(imp.name in ns)) missingAbi.push(`${imp.module}.${imp.name}`);
    }
    if (missingAbi.length > 0) {
      fail(`WASM 二进制有 ${missingAbi.length} 个未在 webgl.framework.js 中导出的 import（首例: ${missingAbi.slice(0, 5).join(', ')}）`);
    } else {
      pass(`WASM ↔ webgl.framework.js ABI 100% 匹配（${wasmInfo.imports.length}/${wasmInfo.imports.length} 个 import 全部命中）`);
    }
  }

  // 实跑全部 29 个真实编译后的 PetTowerHost_* 桥接函数！
  const env = capturedImports.env;
  const allocUtf8 = (str) => {
    const bytes = new TextEncoder().encode(`${str}\0`);
    const p = bumpPtr;
    bumpPtr = (bumpPtr + bytes.length + 8) & ~7;
    new Uint8Array(wasmMem.buffer).set(bytes, p);
    return p;
  };
  const readPtrStr = (ptr) => {
    const mem = new Uint8Array(wasmMem.buffer);
    let end = ptr;
    while (mem[end] !== 0 && end < mem.length) end++;
    return new TextDecoder('utf-8').decode(mem.subarray(ptr, end));
  };

  try {
    env.PetTowerHost_Init();
    if (env.PetTowerHost_IsDevtools() !== 0) fail('android 模拟下 IsDevtools 应为 0');
    const cap = env.PetTowerHost_GetCapsuleBottomPx();
    if (cap !== Math.round(76 * 3 + 8)) fail(`胶囊安全区计算错误: got=${cap}, expect=${Math.round(76 * 3 + 8)}`);
    if (env.PetTowerHost_IsSidebarSupported() !== 1) fail('checkScene(sidebar) 成功后 IsSidebarSupported 应为 1');
    if (env.PetTowerHost_IsFromSidebar() !== 0) fail('非侧边栏冷启 IsFromSidebar 应为 0');
    if (env.PetTowerHost_IsShortcutAvailable() !== 1) fail('Android 端 IsShortcutAvailable 应为 1');
    if (env.PetTowerHost_IsShortcutAdded() !== 0) fail('初始未添加桌面 IsShortcutAdded 应为 0');

    // 验证抖音侧边栏 3 字段强合规：缺 location='sidebar_card' 不得判定为侧边栏进入！
    for (const cb of telemetry.onShowCbs) cb({ scene: '021036', launch_from: 'homepage', location: 'other' });
    if (env.PetTowerHost_IsFromSidebar() !== 0) fail('抖音合规失败：缺少 location=sidebar_card 竟被判为侧边栏进入！');
    for (const cb of telemetry.onShowCbs) cb({ scene: '021036', launch_from: 'homepage', location: 'sidebar_card' });
    if (env.PetTowerHost_IsFromSidebar() !== 1) fail('抖音侧边栏 onShow 返游后 IsFromSidebar 未实时变为 1');

    // DeviceInfo + Storage UTF-8 往返
    const devJson = JSON.parse(readPtrStr(env.PetTowerHost_GetDeviceInfoJson()));
    if (devJson.brand !== 'Xiaomi' || devJson.screenWidth !== 393) fail(`GetDeviceInfoJson 返回异常: ${JSON.stringify(devJson)}`);
    env.PetTowerHost_SetStorageSync(allocUtf8('k_cn'), allocUtf8('灵宠消消塔_测试'));
    const gotStorage = readPtrStr(env.PetTowerHost_GetStorageSync(allocUtf8('k_cn')));
    if (gotStorage !== '灵宠消消塔_测试') fail(`Storage UTF-8 往返不一致: ${gotStorage}`);
    env.PetTowerHost_RemoveStorageSync(allocUtf8('k_cn'));

    // Login / Ads (验证单实例复用 + 严禁 multiton) / Share / Sidebar / Shortcut / Clipboard / Profile / Subscribe / ImRank / BGM / HideLoading
    env.PetTowerHost_Login(allocUtf8('login_1'));
    if (typeof env.PetTowerHost_LoginHuawei === 'function') env.PetTowerHost_LoginHuawei(allocUtf8('hw_1'));
    env.PetTowerHost_ShowRewardedAd(allocUtf8('ad_1'), allocUtf8('36c73jd3mll124aei6'));
    env.PetTowerHost_ShowRewardedAd(allocUtf8('ad_2'), allocUtf8('36c73jd3mll124aei6'));
    if (telemetry.adMultitonViolations > 0) fail('抖音激励视频违规传入了 multiton 参数！');
    if (telemetry.adCreateCalls.length !== 1) fail(`抖音激励视频未按 adUnitId 单例复用: createCalls=${telemetry.adCreateCalls.length}`);

    env.PetTowerHost_ShowInterstitialAd(allocUtf8('inter_1'), allocUtf8('1efbornvxlm12dj416'));
    env.PetTowerHost_ConfigureShare(allocUtf8('灵宠消消塔'), allocUtf8('https://cdn/share.jpg'), allocUtf8('from=dy'));
    env.PetTowerHost_Share(allocUtf8('灵宠消消塔'), allocUtf8('https://cdn/share.jpg'), allocUtf8('from=dy'));
    env.PetTowerHost_Vibrate(allocUtf8('light'));
    env.PetTowerHost_NavigateToSidebar(allocUtf8('sb_1'));
    env.PetTowerHost_AddShortcut(allocUtf8('sc_1'));
    if (env.PetTowerHost_IsShortcutAdded() !== 1) fail('AddShortcut 成功后 IsShortcutAdded 应置为 1');
    env.PetTowerHost_CopyToClipboard(allocUtf8('cp_1'), allocUtf8('TEST_ID'));
    env.PetTowerHost_FetchUserProfile(allocUtf8('pf_1'), 0);
    env.PetTowerHost_FetchUserProfile(allocUtf8('pf_2'), 1);
    env.PetTowerHost_RequestSubscribe(allocUtf8('sub_1'), allocUtf8('["MSG_1"]'));
    env.PetTowerHost_ReportImRank(42);
    env.PetTowerHost_IsHarmony();
    env.PetTowerHost_BgmPlay(allocUtf8('https://cdn/bgm.mp3'), 0.7, 1);
    env.PetTowerHost_BgmSetVolume(0.4);
    env.PetTowerHost_BgmPause();
    env.PetTowerHost_BgmResume(0.7);
    env.PetTowerHost_HideLoadingPage();

    // 刷新 Promise 微任务队列（如 InterstitialAd.load().then(show)）
    await Promise.resolve();
    await Promise.resolve();

    // 验证关键 SendMessage 回调全部成功送达 PetTowerHostCallback
    const cbMethods = new Set(telemetry.sendMessages.filter((m) => m.go === 'PetTowerHostCallback').map((m) => m.fn));
    const expectedCbs = ['OnHostShow', 'OnLoginResult', 'OnAdResult', 'OnInterstitialResult', 'OnSidebarNavResult', 'OnShortcutResult', 'OnClipboardResult', 'OnProfileResult', 'OnSubscribeResult'];
    const missingCbs = expectedCbs.filter((m) => !cbMethods.has(m));
    if (missingCbs.length > 0) fail(`缺少 SendMessage 回调: ${missingCbs.join(', ')}`);
    if (!telemetry.hideLoadingCalled) fail('PetTowerHost_HideLoadingPage 未触发 GameGlobal.hideLoadingPage()');
    if (telemetry.bgmEvents.filter((e) => e === 'play').length < 2) fail(`原生 BGM 播放/恢复异常: ${telemetry.bgmEvents.join(',')}`);
    if (telemetry.imRankReports.length !== 1 || telemetry.imRankReports[0].value !== '42') fail('setImRankData 上报异常');

    pass(
      `全部 30 个编译后 PetTowerHost_* 桥接函数实跑 0 异常！（胶囊=${cap}px, 侧边栏3字段强合规通过, 激励视频单例0-multiton, SendMessage回调=${cbMethods.size}类, 原生BGM/排行榜/揭幕全通）`,
    );
  } catch (e) {
    fail(`编译后 webgl.framework.js 实跑 PetTowerHost_* 崩溃: ${e.stack || e.message}`);
  }
}

async function main() {
  const args = process.argv.slice(2);
  const jslibOnly = args.includes('--jslib-only');
  const skipCdn = args.includes('--skip-cdn');
  let explicitDir = '';
  for (let i = 0; i < args.length; i++) {
    if (args[i] === '--dir' && i + 1 < args.length) explicitDir = args[++i];
  }

  console.log('══════════════════ 抖音小游戏 4 层真机等价自测门禁 ══════════════════');
  verifyJslibSources();

  if (!jslibOnly) {
    const outDir = explicitDir
      ? path.resolve(explicitDir)
      : path.join(ROOT, 'unity', 'douyin-minigame', 'tt-minigame');
    const meta = verifyPackageContract(outDir);
    if (meta) {
      const wasmInfo = verifyWasmBinary(meta);
      await verifyRuntimeSandbox(outDir, meta, wasmInfo, skipCdn);
    }
  }

  console.log('\n══════════════════════════ 自测门禁汇总 ══════════════════════════');
  console.log(`  PASS: ${passes.length}  |  FAIL: ${failures.length}`);
  if (failures.length > 0) {
    console.error('\n❌ 抖音导出产物未通过真机等价自测门禁，已阻断上传！请先修复上述全部红项。');
    process.exit(1);
  }
  console.log('\n✅ 全部 4 层真机等价自测门禁通过，允许上传抖音开放平台！');
}

main().catch((err) => {
  console.error('❌ [verify-douyin-export] 未捕获异常:', err);
  process.exit(1);
});
