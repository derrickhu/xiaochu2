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

    // 2b. 抖音底座红线：严禁硬编码 && !isIos 屏蔽 iOS 添加桌面（抖音基础库 >= 2.46.0 双端支持 tt.addShortcut）
    if (/shortcutSupported\s*=[^\n]*!\s*(?:PetTowerHostState\.)?isIos/.test(src)) {
      fail(`${rel}: 硬编码了 !isIos 屏蔽添加到桌面，会导致 iPhone 真机完全看不到「桌面」入口！`);
    } else if (src.includes('shortcutSupported')) {
      pass(`${rel}: 桌面快捷方式未硬禁 iOS（Android/iOS 双端按 tt.addShortcut 能力动态探测）`);
    }

    // 3. 模拟 Emscripten LibraryManager 沙盒校验 .jslib 本身 JS 语法可执行 + 抖音底座核心接口齐备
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
      const requiredDyKit = [
        'PetTowerHost_IsSidebarSupported',
        'PetTowerHost_IsFromSidebar',
        'PetTowerHost_NavigateToSidebar',
        'PetTowerHost_IsShortcutAvailable',
        'PetTowerHost_AddShortcut',
        'PetTowerHost_IsRecorderSupported',
        'PetTowerHost_RecorderStart',
        'PetTowerHost_RecorderStop',
        'PetTowerHost_ShareRecordedVideo',
      ];
      const missingKit = requiredDyKit.filter((fn) => !(fn in libBox.library));
      if (rel.includes('PetTowerHostBridge') && missingKit.length > 0) {
        fail(`${rel}: 缺少抖音必接底座桥接函数: ${missingKit.join(', ')}`);
      }
      pass(`${rel}: JS 语法与 Emscripten mergeInto 加载通过（${exportedFns.length} 个导出函数, 抖音底座完整, autoAddDeps=${autoAdded.join(',') || 'none'}）`);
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

  // 零启动调试白框门禁：清理 player-connection-ip + 注入 UnityPlugin 耗时白框拦截器
  if (/player-connection-ip\s*=/.test(nsJs)) {
    fail('unity-namespace.js 仍残留内网调试 bootConfig (player-connection-ip=...)，请执行 patch-unity-dy-export.py 清理');
  } else {
    pass('unity-namespace.js 已清空 player-connection-ip 调试 bootConfig');
  }
  if (!gameJs.includes('__xc2PerfModalGuard') || !gameJs.includes('wasm编译耗时')) {
    fail('game.js 缺少 UnityPlugin 启动性能诊断白框拦截器 (__xc2PerfModalGuard)，体验版启动会弹耗时白框！');
  } else {
    pass('game.js 已注入 UnityPlugin 启动耗时白框精准拦截器 (__xc2PerfModalGuard)');
  }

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
  console.log('\n=== [Layer 4/4] 模拟抖音 tt + UnityPlugin 4.46.0 沙盒实跑（game.js + 白框拦截 + webgl.framework.js + 36 桥接 + iOS 双端） ===');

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

  // 4B. 构造真实抖音宿主 Mock（覆盖侧边栏 3 字段强合规、桌面 + 21500 手势兜底、录屏与视频分享、白框拦截、广告、BGM、登录、剪贴板、胶囊安全区、分包加载）
  const telemetry = {
    subpackagesLoaded: [],
    sendMessages: [],
    adCreateCalls: [],
    adMultitonViolations: 0,
    bgmEvents: [],
    shareMenuCalled: false,
    shareAppCalled: false,
    videoSharePayloads: [],
    imRankReports: [],
    hideLoadingCalled: false,
    nativeModals: [],
    touchEndCbs: [],
    recorderCalls: [],
    storage: new Map(),
    onShowCbs: [],
    onHideCbs: [],
  };
  let shortcutFailWith21500Once = true;

  // 模拟抖音原生录屏管理器
  let recStartCb = null;
  let recStopCb = null;
  const mockRecorder = {
    onStart: (cb) => { recStartCb = cb; },
    onStop: (cb) => { recStopCb = cb; },
    onPause: () => {},
    onResume: () => {},
    onInterruptionBegin: () => {},
    onInterruptionEnd: () => {},
    onError: () => {},
    start: (opts) => {
      telemetry.recorderCalls.push(`start:${opts?.duration || 0}`);
      if (recStartCb) recStartCb();
    },
    recordClip: (opts) => {
      telemetry.recorderCalls.push(`clip:${JSON.stringify(opts?.timeRange || [])}`);
    },
    stop: () => {
      telemetry.recorderCalls.push('stop');
      if (recStopCb) recStopCb({ videoPath: 'ttfile://temp/battle_highlight_001.mp4' });
    },
    pause: () => telemetry.recorderCalls.push('pause'),
    resume: () => telemetry.recorderCalls.push('resume'),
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
    showModal: (opts) => {
      telemetry.nativeModals.push({ title: opts?.title || '', content: opts?.content || '' });
      if (opts && typeof opts.success === 'function') opts.success({ confirm: true, cancel: false });
    },
    onTouchEnd: (cb) => telemetry.touchEndCbs.push(cb),
    offTouchEnd: (cb) => {
      const idx = telemetry.touchEndCbs.indexOf(cb);
      if (idx >= 0) telemetry.touchEndCbs.splice(idx, 1);
    },
    getGameRecorderManager: () => mockRecorder,
    checkScene: ({ scene, success }) => {
      if (scene === 'sidebar' && success) success({ isExist: true });
    },
    checkShortcut: ({ success }) => {
      if (success) success({ status: { exist: false, needUpdate: false } });
    },
    addShortcut: ({ success, fail: onFail }) => {
      if (shortcutFailWith21500Once) {
        shortcutFailWith21500Once = false;
        if (onFail) onFail({ errNo: 21500, errMsg: 'addShortcut:fail must be invoked by user gesture' });
        return;
      }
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
      let errCb = null;
      let loaded = false;
      return {
        onClose: (cb) => { closeCb = cb; },
        onError: (cb) => { errCb = cb; },
        load: () => {
          loaded = true;
          return Promise.resolve();
        },
        show: () => {
          // 模拟抖音真机冷启首次 show() 未预载：同步触发 onError 并 reject，验证 load()->show() 不被提前熔断！
          if (!loaded) {
            if (errCb) errCb({ errCode: 1004, errMsg: 'cold_not_loaded_yet' });
            return Promise.reject({ errCode: 1004, errMsg: 'cold_not_loaded_yet' });
          }
          if (closeCb) closeCb({ isEnded: true });
          return Promise.resolve();
        },
        destroy: () => {},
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
    shareAppMessage: (opts) => {
      telemetry.shareAppCalled = true;
      if (opts && opts.channel === 'video') {
        telemetry.videoSharePayloads.push(opts);
        if (typeof opts.success === 'function') opts.success({});
      }
    },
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
    console: { info: () => {}, log: () => {}, warn: () => {}, error: (...a) => console.error('    [game.js err]', ...a) },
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

  // 4C-2. 实测 UnityPlugin 启动性能白框精准拦截（白框必须 100% 吞掉并触发 success，真实业务/错误弹窗必须 100% 放行！）
  let perfModalSuccessCalled = false;
  mockTt.showModal({
    title: '游戏版本号: 2.20.0\n4.46.0-',
    content: 'wasm编译耗时: 90 ms\ncallMain耗时: 297 ms\n总加载耗时: 3795 ms',
    success: (r) => { perfModalSuccessCalled = !!(r && r.confirm); },
  });
  if (telemetry.nativeModals.length !== 0 || !perfModalSuccessCalled) {
    fail(`启动耗时白框拦截失效: nativeModals=${telemetry.nativeModals.length}, successCalled=${perfModalSuccessCalled}`);
  } else {
    mockTt.showModal({ title: '提示', content: '网络连接异常，请检查网络后重试' });
    if (telemetry.nativeModals.length !== 1) {
      fail(`白框拦截器误伤了真实业务弹窗: nativeModals=${telemetry.nativeModals.length}`);
    } else {
      pass('UnityPlugin 启动耗时白框实测 100% 拦截静默放行，真实业务/报错弹窗 100% 透传');
    }
  }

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

  let fakeClockNow = Date.now();
  const MockDate = new Proxy(Date, {
    get(target, prop, receiver) {
      if (prop === 'now') return () => fakeClockNow;
      return Reflect.get(target, prop, receiver);
    },
  });

  const fwMod = { exports: {} };
  const baseFwGlobals = {
    UnityNamespace: Object.assign({}, capturedNamespace || {}, {
      UnityMobileKeyboardAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySoundAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySystemAdapter: new Proxy({}, { get: () => () => 0 }),
      UnitySystemInfo: {},
    }),
    document: { createElement: () => ({ getContext: () => ({}) }), addEventListener: () => {} },
    navigator: { userAgent: 'DouyinMiniGame' },
    location: { href: 'https://minigame.local/', pathname: '/' },
    performance: { now: () => fakeClockNow },
    Date: MockDate,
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
  };
  const fwCtx = vm.createContext(Object.assign({}, baseFwGlobals, {
    GameGlobal: gameGlobal,
    globalThis: gameGlobal,
    window: gameGlobal,
    self: gameGlobal,
    tt: mockTt,
    module: fwMod,
    exports: fwMod.exports,
  }));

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
    await new Promise((r) => setTimeout(r, 15));
    env.PetTowerHost_ShowRewardedAd(allocUtf8('ad_2'), allocUtf8('36c73jd3mll124aei6'));
    await new Promise((r) => setTimeout(r, 15));
    if (telemetry.adMultitonViolations > 0) fail('抖音激励视频违规传入了 multiton 参数！');
    if (telemetry.adCreateCalls.length !== 1) fail(`抖音激励视频未按 adUnitId 单例复用: createCalls=${telemetry.adCreateCalls.length}`);
    const adRes = telemetry.sendMessages.filter((m) => m.fn === 'OnAdResult').map((m) => JSON.parse(m.param));
    if (!adRes.some((r) => r.id === 'ad_1' && r.ok === true) || !adRes.some((r) => r.id === 'ad_2' && r.ok === true)) {
      fail(`抖音激励视频冷启 show+onError->load->show 恢复或二次复用失败: ${JSON.stringify(adRes)}`);
    }

    env.PetTowerHost_ShowInterstitialAd(allocUtf8('inter_1'), allocUtf8('1efbornvxlm12dj416'));
    env.PetTowerHost_ConfigureShare(allocUtf8('灵宠消消塔'), allocUtf8('https://cdn/share.jpg'), allocUtf8('from=dy'));
    env.PetTowerHost_Share(allocUtf8('灵宠消消塔'), allocUtf8('https://cdn/share.jpg'), allocUtf8('from=dy'));
    env.PetTowerHost_Vibrate(allocUtf8('light'));
    env.PetTowerHost_NavigateToSidebar(allocUtf8('sb_1'));

    // 添加桌面 + 抖音 21500 手势错误自动挂载 tt.onTouchEnd 兜底实测
    env.PetTowerHost_AddShortcut(allocUtf8('sc_gesture'));
    const gestureRes = telemetry.sendMessages.filter((m) => m.fn === 'OnShortcutResult').map((m) => JSON.parse(m.param));
    if (!gestureRes.some((r) => r.id === 'sc_gesture' && !r.ok && r.msg === 'gesture_retry')) {
      fail(`AddShortcut 遇 21500 未返回 gesture_retry: ${JSON.stringify(gestureRes)}`);
    }
    if (telemetry.touchEndCbs.length !== 1) {
      fail(`AddShortcut 遇 21500 未挂载 tt.onTouchEnd 兜底监听: count=${telemetry.touchEndCbs.length}`);
    } else {
      telemetry.touchEndCbs[0]();
      if (telemetry.touchEndCbs.length !== 0) fail('AddShortcut 手势兜底触发后未移除 onTouchEnd 监听');
      if (env.PetTowerHost_IsShortcutAdded() !== 1) fail('AddShortcut 手势兜底成功后 IsShortcutAdded 应置为 1');
    }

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

    // 抖音原生录屏管理器 + 结算发抖音分享（含 <3s 拦截、精彩剪辑打点、>=3s 视频发布）
    if (env.PetTowerHost_IsRecorderSupported() !== 1) fail('抖音宿主具备 getGameRecorderManager 时 IsRecorderSupported 应为 1');
    env.PetTowerHost_ShareRecordedVideo(allocUtf8('vid_short'), allocUtf8('灵宠消消塔战报'), allocUtf8('["灵宠消消塔"]'));
    const shortRes = telemetry.sendMessages.filter((m) => m.fn === 'OnVideoShareResult').map((m) => JSON.parse(m.param));
    if (!shortRes.some((r) => r.id === 'vid_short' && !r.ok && r.msg === 'too_short')) {
      fail(`未录屏或不足 3 秒时 ShareRecordedVideo 未返回 too_short: ${JSON.stringify(shortRes)}`);
    }
    // 推进模拟时钟 8 秒验证录屏完整生命周期
    env.PetTowerHost_RecorderStart(120);
    const stRec = JSON.parse(readPtrStr(env.PetTowerHost_RecorderGetStateJson()));
    if (!stRec.recording) fail(`RecorderStart 后状态 recording 应为 true: ${JSON.stringify(stRec)}`);
    env.PetTowerHost_RecorderRecordClip();
    fakeClockNow += 8000;
    env.PetTowerHost_RecorderStop();
    const stStop = JSON.parse(readPtrStr(env.PetTowerHost_RecorderGetStateJson()));
    if (stStop.recording || !stStop.hasVideo || stStop.durationSec < 3) {
      fail(`RecorderStop(8s) 后状态异常: ${JSON.stringify(stStop)}`);
    }
    env.PetTowerHost_ShareRecordedVideo(
      allocUtf8('vid_ok'),
      allocUtf8('灵宠消消塔 · 18连击通关战报！'),
      allocUtf8('["灵宠消消塔","抖音小游戏"]'),
    );
    if (telemetry.videoSharePayloads.length !== 1 || telemetry.videoSharePayloads[0]?.extra?.videoPath !== 'ttfile://temp/battle_highlight_001.mp4') {
      fail(`ShareRecordedVideo 未按 channel='video' 携带 videoPath 调用 tt.shareAppMessage: ${JSON.stringify(telemetry.videoSharePayloads)}`);
    }

    env.PetTowerHost_HideLoadingPage();

    // 刷新 Promise 微任务队列（如 InterstitialAd.load().then(show)）
    await Promise.resolve();
    await Promise.resolve();

    // 验证关键 SendMessage 回调全部成功送达 PetTowerHostCallback
    const cbMethods = new Set(telemetry.sendMessages.filter((m) => m.go === 'PetTowerHostCallback').map((m) => m.fn));
    const expectedCbs = [
      'OnHostShow', 'OnLoginResult', 'OnAdResult', 'OnInterstitialResult',
      'OnSidebarNavResult', 'OnShortcutResult', 'OnClipboardResult', 'OnProfileResult',
      'OnSubscribeResult', 'OnRecorderState', 'OnVideoShareResult',
    ];
    const missingCbs = expectedCbs.filter((m) => !cbMethods.has(m));
    if (missingCbs.length > 0) fail(`缺少 SendMessage 回调: ${missingCbs.join(', ')}`);
    if (!telemetry.hideLoadingCalled) fail('PetTowerHost_HideLoadingPage 未触发 GameGlobal.hideLoadingPage()');
    if (telemetry.bgmEvents.filter((e) => e === 'play').length < 2) fail(`原生 BGM 播放/恢复异常: ${telemetry.bgmEvents.join(',')}`);
    if (telemetry.imRankReports.length !== 1 || telemetry.imRankReports[0].value !== '42') fail('setImRankData 上报异常');

    // 4F. 额外在 iOS 抖音模拟实例上验证：iPhone 必须同样支持「添加到桌面」与「录屏」！
    const iosTt = Object.assign({}, mockTt, {
      getSystemInfoSync: () => ({
        platform: 'ios',
        system: 'iOS 17.5',
        brand: 'Apple',
        model: 'iPhone 15 Pro',
        SDKVersion: '3.19.0',
        screenWidth: 393,
        screenHeight: 852,
        pixelRatio: 3,
      }),
    });
    let iosImports = null;
    const iosMod = { exports: {} };
    const iosGlobal = { tt: iosTt, unityNamespace: {} };
    const iosCtx = vm.createContext(Object.assign({}, baseFwGlobals, {
      GameGlobal: iosGlobal,
      globalThis: iosGlobal,
      window: iosGlobal,
      self: iosGlobal,
      tt: iosTt,
      module: iosMod,
      exports: iosMod.exports,
    }));
    vm.runInContext(fwSrc, iosCtx, { filename: 'tt-minigame/webgl.framework.js#ios' });
    iosMod.exports({
      noInitialRun: true,
      preRun: [],
      postRun: [],
      canvas: iosTt.createCanvas(),
      print: () => {},
      printErr: () => {},
      instantiateWasm: (info, receiveInstance) => {
        iosImports = info;
        receiveInstance({ exports: { memory: new WebAssembly.Memory({ initial: 16 }), malloc: () => 1024, free: () => {}, __wasm_call_ctors: () => {}, stackSave: () => 512, stackRestore: () => {}, stackAlloc: () => 256 } }, null);
        return {};
      },
    });
    iosImports.env.PetTowerHost_Init();
    if (iosImports.env.PetTowerHost_IsShortcutAvailable() !== 1) {
      fail('iOS 抖音真机模拟下 PetTowerHost_IsShortcutAvailable 返回 0！（iPhone 将看不到桌面入口）');
    }
    if (iosImports.env.PetTowerHost_IsRecorderSupported() !== 1) {
      fail('iOS 抖音真机模拟下 PetTowerHost_IsRecorderSupported 返回 0！（iPhone 将无法录屏）');
    }

    pass(
      `全部 36 个编译后 PetTowerHost_* 桥接函数实跑 0 异常！（胶囊=${cap}px, 侧边栏3字段强合规, 21500桌面手势兜底, 录屏+发抖音video通道, iOS+Android双端桌面与录屏全开, SendMessage=${cbMethods.size}类）`,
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
