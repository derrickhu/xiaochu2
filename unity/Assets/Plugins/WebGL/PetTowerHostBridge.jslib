// Multi-channel MiniGame WebGL JS bridge for Douyin (tt), Kuaishou (ks), TapTap (tap), Huawei QuickGame (qg).
// WeChat (wx) uses the official com.qq.weixin.minigame WeChatWASM SDK directly.
var LibraryPetTowerHost = {
  $PetTowerHostState: {
    inited: false,
    fromSidebar: false,
    sidebarSupported: false,
    shortcutSupported: false,
    shortcutAdded: false,
    isDevtools: false,
    isIos: false,
    envVersion: '',
    capsuleBottomPx: 0,
    launchOptionsJson: '',
    shareTitle: '',
    shareImg: '',
    shareQuery: '',
    shareHooked: false,
    rewardedAds: {},
    rewardedAdLoaded: {},
    activeAdFinish: {},
    bgmCtx: null,
    bgmUrl: '',
    recorder: null,
    recSupported: false,
    recRecording: false,
    recStartMs: 0,
    recDurationSec: 0,
    recVideoPath: '',
    shortcutTouchArmed: false,
    pendingShortcutReqId: '',
    api: function () {
      var g = typeof GameGlobal !== 'undefined' ? GameGlobal : (typeof globalThis !== 'undefined' ? globalThis : (typeof window !== 'undefined' ? window : {}));
      if (typeof tt !== 'undefined' && tt) return { tag: 'dy', sdk: tt };
      if (g && g.tt) return { tag: 'dy', sdk: g.tt };
      if (typeof ks !== 'undefined' && ks) return { tag: 'ks', sdk: ks };
      if (g && g.ks) return { tag: 'ks', sdk: g.ks };
      if (typeof qg !== 'undefined' && qg) return { tag: 'hw', sdk: qg };
      if (g && g.qg) return { tag: 'hw', sdk: g.qg };
      if (typeof tap !== 'undefined' && tap) return { tag: 'tap', sdk: tap };
      if (g && g.tap) return { tag: 'tap', sdk: g.tap };
      return { tag: 'none', sdk: null };
    },
    sendMsg: function (method, payload) {
      var msg = String(payload || '');
      try {
        if (typeof SendMessage === 'function') {
          SendMessage('PetTowerHostCallback', method, msg);
        } else if (typeof Module !== 'undefined' && Module && typeof Module.SendMessage === 'function') {
          Module.SendMessage('PetTowerHostCallback', method, msg);
        } else if (typeof unityInstance !== 'undefined' && unityInstance && unityInstance.SendMessage) {
          unityInstance.SendMessage('PetTowerHostCallback', method, msg);
        } else if (typeof GameGlobal !== 'undefined' && GameGlobal.unityNamespace && GameGlobal.unityNamespace.UnityModule && GameGlobal.unityNamespace.UnityModule.SendMessage) {
          GameGlobal.unityNamespace.UnityModule.SendMessage('PetTowerHostCallback', method, msg);
        } else if (typeof GameGlobal !== 'undefined' && GameGlobal.unityInstance && GameGlobal.unityInstance.SendMessage) {
          GameGlobal.unityInstance.SendMessage('PetTowerHostCallback', method, msg);
        }
      } catch (e) {}
    },
    evalSidebarLaunch: function (tag, opt) {
      if (!opt) return false;
      var scene = String(opt.scene || '');
      if (tag === 'ks') {
        var from = String(opt.from || '');
        return from === 'sidebar_new' || scene === 'sidebar_new' || scene === 'sidebar_miniprogram';
      }
      // 抖音官方审核硬标准：必须同时满足 scene === '021036' && launch_from === 'homepage' && location === 'sidebar_card'
      return scene === '021036' && opt.launch_from === 'homepage' && opt.location === 'sidebar_card';
    },
    serializeLaunchOptions: function (opt, fallbackOpt) {
      try {
        var primary = (opt && typeof opt === 'object') ? opt : null;
        var enter = (fallbackOpt && typeof fallbackOpt === 'object') ? fallbackOpt : null;
        if (!primary && !enter) return '';
        var scene = '';
        if (primary && primary.scene != null && String(primary.scene).trim() !== '') scene = String(primary.scene).trim();
        else if (enter && enter.scene != null && String(enter.scene).trim() !== '') scene = String(enter.scene).trim();
        var refObj = (primary && primary.referrerInfo && typeof primary.referrerInfo === 'object')
          ? primary.referrerInfo
          : ((enter && enter.referrerInfo && typeof enter.referrerInfo === 'object') ? enter.referrerInfo : null);
        var refAppId = (refObj && refObj.appId != null) ? String(refObj.appId).trim() : '';
        var query = {};
        var mergeObj = function (src) {
          if (!src || typeof src !== 'object') return;
          for (var k in src) {
            if (!Object.prototype.hasOwnProperty.call(src, k)) continue;
            var v = src[k];
            if (v !== undefined && v !== null && String(v).trim() !== '') {
              query[String(k)] = String(v).trim();
            }
          }
        };
        if (refObj && refObj.extraData) mergeObj(refObj.extraData);
        if (enter && enter.query) mergeObj(enter.query);
        if (primary && primary.query) mergeObj(primary.query);
        // 保留抖音侧边栏 / 入口来源字段（launch_from / location），方便 GameOS 细拆入口归因
        var lf = (primary && primary.launch_from) || (enter && enter.launch_from) || '';
        var loc = (primary && primary.location) || (enter && enter.location) || '';
        if (lf && !query.launch_from) query.launch_from = String(lf).trim();
        if (loc && !query.location) query.location = String(loc).trim();
        // 解包抖音巨量引擎买量透传的 ad_params JSON（clickid / projectid / promotionid / adid / cid / creativetype）
        var rawAdParams = query.ad_params || (primary && primary.ad_params) || (enter && enter.ad_params) || '';
        if (rawAdParams) {
          try {
            var apObj = (typeof rawAdParams === 'string') ? JSON.parse(rawAdParams) : rawAdParams;
            if (apObj && typeof apObj === 'object') {
              var apClick = apObj.clickid || apObj.click_id || '';
              if (apClick && !query.clickid && !query.click_id) query.clickid = String(apClick).trim();
              var apCmp = apObj.projectid || apObj.campaign_id || '';
              if (apCmp && !query.campaign_id) query.campaign_id = String(apCmp).trim();
              var apGrp = apObj.promotionid || apObj.adid || apObj.adgroup_id || '';
              if (apGrp && !query.adgroup_id) query.adgroup_id = String(apGrp).trim();
              var apCr = apObj.cid || apObj.creative_id || apObj.creativetype || '';
              if (apCr && !query.creative_id) query.creative_id = String(apCr).trim();
              if (!query.utm_source && (apClick || apCmp || apGrp)) query.utm_source = 'oceanengine';
            }
          } catch (eAp) {}
        }
        if (!scene && !refAppId && Object.keys(query).length === 0) return '';
        return JSON.stringify({ scene: scene, referrerAppId: refAppId, query: query });
      } catch (e) {
        return '';
      }
    },
    captureLaunchOptions: function (sdk, explicitOpt) {
      try {
        var primary = explicitOpt || (sdk && sdk.getLaunchOptionsSync ? sdk.getLaunchOptionsSync() : null);
        var enter = (!explicitOpt && sdk && sdk.getEnterOptionsSync) ? sdk.getEnterOptionsSync() : null;
        var json = PetTowerHostState.serializeLaunchOptions(primary, enter);
        if (json) PetTowerHostState.launchOptionsJson = json;
        return primary || enter || null;
      } catch (e) {
        return explicitOpt || null;
      }
    },
    refreshShortcut: function (sdk) {
      try {
        if (!sdk || !sdk.checkShortcut) return;
        sdk.checkShortcut({
          success: function (res) {
            if (res && res.status && res.status.exist && !res.status.needUpdate) {
              var wasAdded = PetTowerHostState.shortcutAdded;
              PetTowerHostState.shortcutAdded = true;
              if (!wasAdded) PetTowerHostState.sendMsg('OnHostShow', 'shortcut_probe');
            }
          }
        });
      } catch (e) {}
    },
    emitRecorderState: function (evt) {
      PetTowerHostState.sendMsg('OnRecorderState', JSON.stringify({
        evt: evt || 'state',
        supported: !!PetTowerHostState.recSupported,
        recording: !!PetTowerHostState.recRecording,
        hasVideo: !!(PetTowerHostState.recVideoPath && PetTowerHostState.recDurationSec >= 3),
        durationSec: Math.max(0, Math.round(PetTowerHostState.recDurationSec || 0))
      }));
    },
    initRecorder: function (sdk, tag) {
      try {
        if (PetTowerHostState.isDevtools && (tag === 'dy' || tag === 'ks')) {
          PetTowerHostState.recSupported = true;
        }
        if (!sdk || typeof sdk.getGameRecorderManager !== 'function') return;
        var rec = sdk.getGameRecorderManager();
        if (!rec) return;
        PetTowerHostState.recorder = rec;
        PetTowerHostState.recSupported = true;
        if (rec.onStart) {
          rec.onStart(function () {
            PetTowerHostState.recRecording = true;
            PetTowerHostState.recStartMs = Date.now();
            PetTowerHostState.recDurationSec = 0;
            PetTowerHostState.recVideoPath = '';
            PetTowerHostState.emitRecorderState('start');
          });
        }
        if (rec.onStop) {
          rec.onStop(function (res) {
            var elapsed = PetTowerHostState.recStartMs > 0 ? Math.max(1, Math.round((Date.now() - PetTowerHostState.recStartMs) / 1000)) : 0;
            PetTowerHostState.recRecording = false;
            PetTowerHostState.recStartMs = 0;
            PetTowerHostState.recVideoPath = (res && res.videoPath) ? String(res.videoPath) : '';
            PetTowerHostState.recDurationSec = PetTowerHostState.recVideoPath ? elapsed : 0;
            PetTowerHostState.emitRecorderState('stop');
          });
        }
        if (rec.onPause) {
          rec.onPause(function () { PetTowerHostState.emitRecorderState('pause'); });
        }
        if (rec.onResume) {
          rec.onResume(function () { PetTowerHostState.emitRecorderState('resume'); });
        }
        if (rec.onInterruptionBegin) {
          rec.onInterruptionBegin(function () { try { rec.pause(); } catch (_) {} });
        }
        if (rec.onInterruptionEnd) {
          rec.onInterruptionEnd(function () { try { if (PetTowerHostState.recRecording) rec.resume(); } catch (_) {} });
        }
        if (rec.onError) {
          rec.onError(function () {
            PetTowerHostState.recRecording = false;
            PetTowerHostState.recStartMs = 0;
            PetTowerHostState.emitRecorderState('error');
          });
        }
      } catch (e) {}
    },
    resolveEnvVersion: function (sdk) {
      if (PetTowerHostState.envVersion) return PetTowerHostState.envVersion;
      if (!sdk) return PetTowerHostState.isDevtools ? 'devtools' : 'release';
      try {
        if (!PetTowerHostState.inited && sdk.getSystemInfoSync) {
          var si = sdk.getSystemInfoSync() || {};
          PetTowerHostState.isDevtools = (String(si.platform || '').toLowerCase() === 'devtools');
        }
      } catch (eSi) {}
      var resolvedEnv = PetTowerHostState.isDevtools ? 'devtools' : 'release';
      try {
        if (typeof sdk.getEnvInfoSync === 'function') {
          var envInfo = sdk.getEnvInfoSync() || {};
          var rawEnv = String((envInfo.microapp && envInfo.microapp.envType) || envInfo.envVersion || '').toLowerCase();
          if (rawEnv === 'production' || rawEnv === 'online' || rawEnv === 'release') resolvedEnv = 'release';
          else if (rawEnv === 'preview' || rawEnv === 'trial' || rawEnv === 'audit') resolvedEnv = 'trial';
          else if (rawEnv === 'development' || rawEnv === 'develop') resolvedEnv = PetTowerHostState.isDevtools ? 'devtools' : 'develop';
        } else if (typeof sdk.getAccountInfoSync === 'function') {
          var accInfo = sdk.getAccountInfoSync() || {};
          var accEnv = String((accInfo.miniProgram && accInfo.miniProgram.envVersion) || '').toLowerCase();
          if (accEnv === 'release' || accEnv === 'trial' || accEnv === 'develop') {
            resolvedEnv = (accEnv === 'develop' && PetTowerHostState.isDevtools) ? 'devtools' : accEnv;
          }
        }
      } catch (eEnv) {}
      PetTowerHostState.envVersion = resolvedEnv;
      return resolvedEnv;
    },
    allocStr: function (val) {
      var str = String(val || '');
      var len = lengthBytesUTF8(str) + 1;
      var buf = _malloc(len);
      stringToUTF8(str, buf, len);
      return buf;
    }
  },

  PetTowerHost_Init: function () {
    if (PetTowerHostState.inited) return;
    PetTowerHostState.inited = true;
    var h = PetTowerHostState.api();
    if (!h.sdk) return;
    var sdk = h.sdk;
    try {
      var sysInfo = sdk.getSystemInfoSync ? (sdk.getSystemInfoSync() || {}) : {};
      var plt = String(sysInfo.platform || '').toLowerCase();
      var sys = String(sysInfo.system || '').toLowerCase();
      PetTowerHostState.isDevtools = (plt === 'devtools');
      PetTowerHostState.isIos = (plt === 'ios' || sys.indexOf('ios') >= 0);

      // 精确解析宿主运行环境（彻底修复抖音线上被误报为 env="local" 的 BI 统计污染！）
      PetTowerHostState.envVersion = '';
      PetTowerHostState.resolveEnvVersion(sdk);

      // 胶囊安全区（物理像素，对齐微信 PortraitViewport.SetHostCapsuleBottomPx）
      if (sdk.getMenuButtonBoundingClientRect) {
        try {
          var menu = sdk.getMenuButtonBoundingClientRect();
          if (menu && menu.bottom > 0) {
            var dpr = (sysInfo && sysInfo.pixelRatio > 0) ? sysInfo.pixelRatio : 1;
            PetTowerHostState.capsuleBottomPx = Math.round(menu.bottom * dpr + 8);
          }
        } catch (eMenu) {}
      }

      // 启动参数检测是否从侧边栏进入并缓存 launch_scene / query / referrerInfo 供 PublishSdk 归因
      var opt = PetTowerHostState.captureLaunchOptions(sdk, null) || {};
      if (PetTowerHostState.evalSidebarLaunch(h.tag, opt)) {
        PetTowerHostState.fromSidebar = true;
      }

      // 抖音官方要求：调用 checkScene({ scene: 'sidebar' }) 确认宿主是否支持侧边栏
      if (h.tag === 'dy') {
        if (PetTowerHostState.isDevtools) {
          PetTowerHostState.sidebarSupported = true;
        }
        if (sdk.checkScene) {
          sdk.checkScene({
            scene: 'sidebar',
            success: function (res) {
              PetTowerHostState.sidebarSupported = !!(res && res.isExist);
              PetTowerHostState.sendMsg('OnHostShow', 'sidebar_probe');
            },
            fail: function () {
              PetTowerHostState.sidebarSupported = PetTowerHostState.isDevtools;
            }
          });
        } else if (sdk.navigateToScene) {
          PetTowerHostState.sidebarSupported = true;
        }
      } else if (h.tag === 'ks') {
        PetTowerHostState.sidebarSupported = !!(sdk.navigateToScene || PetTowerHostState.isDevtools);
      }

      // 桌面快捷方式支持探测：抖音基础库 >=2.46.0 在 Android 与 iOS 均支持 tt.addShortcut（严禁硬禁 iOS！）
      PetTowerHostState.shortcutSupported = (typeof sdk.addShortcut === 'function');
      if (PetTowerHostState.isDevtools && (h.tag === 'dy' || h.tag === 'ks')) {
        PetTowerHostState.shortcutSupported = true;
      }
      PetTowerHostState.refreshShortcut(sdk);

      // 抖音/快手原生录屏管理器初始化（tt.getGameRecorderManager）
      PetTowerHostState.initRecorder(sdk, h.tag);

      // onShow 实时更新侧边栏复访态与快捷方式态，并通知 Unity 立刻刷新弹窗与首页红点
      if (sdk.onShow) {
        sdk.onShow(function (res) {
          PetTowerHostState.captureLaunchOptions(sdk, res);
          if (PetTowerHostState.evalSidebarLaunch(h.tag, res)) {
            PetTowerHostState.fromSidebar = true;
          }
          PetTowerHostState.refreshShortcut(sdk);
          PetTowerHostState.sendMsg('OnHostShow', PetTowerHostState.fromSidebar ? 'sidebar' : '');
        });
      }
      if (sdk.onHide) {
        sdk.onHide(function () {
          PetTowerHostState.sendMsg('OnHostHide', '');
        });
      }

      // 版本更新监听（抖音/快手热更新提示）
      if (sdk.getUpdateManager) {
        try {
          var upd = sdk.getUpdateManager();
          if (upd && upd.onUpdateReady) {
            upd.onUpdateReady(function () {
              if (sdk.showModal) {
                sdk.showModal({
                  title: '版本更新提示',
                  content: '新版本已准备好，是否立即重启体验？',
                  confirmText: '立即重启',
                  cancelText: '稍后',
                  success: function (r) { if (r && r.confirm && upd.applyUpdate) upd.applyUpdate(); }
                });
              }
            });
          }
        } catch (eUpd) {}
      }
    } catch (e) {}
  },

  PetTowerHost_IsDevtools: function () {
    return PetTowerHostState.isDevtools ? 1 : 0;
  },

  PetTowerHost_GetEnvVersion: function () {
    var h = PetTowerHostState.api();
    var env = PetTowerHostState.resolveEnvVersion(h.sdk);
    return PetTowerHostState.allocStr(env);
  },

  PetTowerHost_GetCapsuleBottomPx: function () {
    return PetTowerHostState.capsuleBottomPx | 0;
  },

  PetTowerHost_GetLaunchOptionsJson: function () {
    if (!PetTowerHostState.launchOptionsJson) {
      var h = PetTowerHostState.api();
      if (h.sdk) PetTowerHostState.captureLaunchOptions(h.sdk, null);
    }
    return PetTowerHostState.allocStr(PetTowerHostState.launchOptionsJson || '');
  },

  PetTowerHost_GetDeviceInfoJson: function () {
    var h = PetTowerHostState.api();
    var out = { brand: '', model: '', system: '', sdkVersion: '', screenWidth: 0, screenHeight: 0 };
    try {
      if (h.sdk && h.sdk.getSystemInfoSync) {
        var info = h.sdk.getSystemInfoSync() || {};
        out.brand = String(info.brand || '');
        out.model = String(info.model || '');
        out.system = String(info.system || '');
        out.sdkVersion = String(info.SDKVersion || info.version || '');
        out.screenWidth = Number(info.screenWidth || 0) | 0;
        out.screenHeight = Number(info.screenHeight || 0) | 0;
      }
    } catch (e) {}
    return PetTowerHostState.allocStr(JSON.stringify(out));
  },

  PetTowerHost_GetStorageSync: function (keyPtr) {
    var key = UTF8ToString(keyPtr);
    var h = PetTowerHostState.api();
    var val = '';
    try {
      if (h.sdk && h.sdk.getStorageSync) {
        var r = h.sdk.getStorageSync(key);
        if (typeof r === 'string') val = r;
        else if (r != null) val = JSON.stringify(r);
      } else if (h.sdk && h.sdk.localStorage && h.sdk.localStorage.getItem) {
        val = h.sdk.localStorage.getItem(key) || '';
      }
    } catch (e) {}
    return PetTowerHostState.allocStr(val);
  },

  PetTowerHost_SetStorageSync: function (keyPtr, valPtr) {
    var key = UTF8ToString(keyPtr);
    var val = UTF8ToString(valPtr);
    var h = PetTowerHostState.api();
    try {
      if (h.sdk && h.sdk.setStorageSync) h.sdk.setStorageSync(key, val);
      else if (h.sdk && h.sdk.localStorage && h.sdk.localStorage.setItem) h.sdk.localStorage.setItem(key, val);
    } catch (e) {}
  },

  PetTowerHost_RemoveStorageSync: function (keyPtr) {
    var key = UTF8ToString(keyPtr);
    var h = PetTowerHostState.api();
    try {
      if (h.sdk && h.sdk.removeStorageSync) h.sdk.removeStorageSync(key);
      else if (h.sdk && h.sdk.localStorage && h.sdk.localStorage.removeItem) h.sdk.localStorage.removeItem(key);
    } catch (e) {}
  },

  PetTowerHost_Login: function (reqIdPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.login) {
      PetTowerHostState.sendMsg('OnLoginResult', JSON.stringify({ id: reqId, code: '' }));
      return;
    }
    try {
      h.sdk.login({
        force: false,
        success: function (res) {
          PetTowerHostState.sendMsg('OnLoginResult', JSON.stringify({ id: reqId, code: (res && (res.code || res.anonymousCode)) || '' }));
        },
        fail: function () {
          PetTowerHostState.sendMsg('OnLoginResult', JSON.stringify({ id: reqId, code: '' }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnLoginResult', JSON.stringify({ id: reqId, code: '' }));
    }
  },

  PetTowerHost_LoginHuawei: function (reqIdPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.gameLoginWithReal) {
      PetTowerHostState.sendMsg('OnHuaweiLoginResult', JSON.stringify({ id: reqId, playerId: '', displayName: '' }));
      return;
    }
    try {
      h.sdk.gameLoginWithReal({
        forceLogin: 0,
        success: function (res) {
          PetTowerHostState.sendMsg('OnHuaweiLoginResult', JSON.stringify({
            id: reqId,
            playerId: (res && res.playerId) || '',
            displayName: (res && res.displayName) || ''
          }));
        },
        fail: function () {
          PetTowerHostState.sendMsg('OnHuaweiLoginResult', JSON.stringify({ id: reqId, playerId: '', displayName: '' }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnHuaweiLoginResult', JSON.stringify({ id: reqId, playerId: '', displayName: '' }));
    }
  },

  PetTowerHost_ShowRewardedAd: function (reqIdPtr, adUnitPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var adUnitId = UTF8ToString(adUnitPtr);
    var h = PetTowerHostState.api();
    // 抖音/快手开发者工具中无真实广告填充时直接模拟完播
    if (PetTowerHostState.isDevtools) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: true }));
      return;
    }
    if (!h.sdk || !adUnitId || !h.sdk.createRewardedVideoAd) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false, errCode: -1, errMsg: 'no_sdk_or_unit' }));
      return;
    }
    try {
      // 按 adUnitId 单例复用，避免每次 Show 重复绑定 onClose/onError 造成多次回调或内存泄漏（抖音严禁传 multiton）
      var ad = PetTowerHostState.rewardedAds[adUnitId];
      if (!ad) {
        ad = h.sdk.createRewardedVideoAd({ adUnitId: adUnitId });
        PetTowerHostState.rewardedAds[adUnitId] = ad;
        PetTowerHostState.rewardedAdLoaded[adUnitId] = false;
        if (typeof ad.onLoad === 'function') {
          ad.onLoad(function () {
            PetTowerHostState.rewardedAdLoaded[adUnitId] = true;
          });
        }
        ad.onClose(function (res) {
          PetTowerHostState.rewardedAdLoaded[adUnitId] = false;
          var st = PetTowerHostState.activeAdFinish[adUnitId];
          if (st && st.finish) {
            // 抖音始终透传 { isEnded }，空回调不视作完播；其余渠道保留旧版空回调兼容
            var ended = (h.tag === 'dy') ? !!(res && res.isEnded) : (!res || !!res.isEnded);
            st.finish(ended, ended ? 0 : -2, ended ? '' : 'closed_early');
          }
        });
        ad.onError(function (err) {
          PetTowerHostState.rewardedAdLoaded[adUnitId] = false;
          var st = PetTowerHostState.activeAdFinish[adUnitId];
          var code = (err && (err.errCode != null ? err.errCode : err.code)) || 0;
          var msg = (err && (err.errMsg || err.message)) ? String(err.errMsg || err.message) : '';
          if (st) {
            if (code) st.lastErrCode = code;
            if (msg) st.lastErrMsg = msg;
            // 关键修复：冷启首次 show() 未预载时抖音 SDK 会立即触发 onError，绝不能在 load()->show() 兜底前提前熔断！
            if (!st.retrying && !st.didShow && st.finish) {
              st.finish(false, st.lastErrCode || code, st.lastErrMsg || msg || 'ad_error');
            }
          }
        });
      }
      var settled = false;
      var watchdog = null;
      var state = {
        didShow: false,
        retrying: true,
        lastErrCode: 0,
        lastErrMsg: '',
        finish: null
      };
      var evictBrokenInstance = function () {
        try {
          var cached = PetTowerHostState.rewardedAds[adUnitId];
          if (cached === ad) {
            delete PetTowerHostState.rewardedAds[adUnitId];
            delete PetTowerHostState.rewardedAdLoaded[adUnitId];
            if (cached && typeof cached.destroy === 'function') cached.destroy();
          }
        } catch (_) {}
      };
      var finish = function (ok, errCode, errMsg) {
        if (settled) return;
        settled = true;
        state.retrying = false;
        if (watchdog) {
          clearTimeout(watchdog);
          watchdog = null;
        }
        if (PetTowerHostState.activeAdFinish[adUnitId] === state) {
          delete PetTowerHostState.activeAdFinish[adUnitId];
        }
        PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({
          id: reqId,
          ok: !!ok,
          errCode: errCode || 0,
          errMsg: errMsg || ''
        }));
      };
      state.finish = finish;
      PetTowerHostState.activeAdFinish[adUnitId] = state;

      // 15 秒拉起防挂死看门狗（兼顾弱网首次 load+show，绝不永久锁死）
      watchdog = setTimeout(function () {
        if (!settled && !state.didShow) {
          evictBrokenInstance();
          finish(false, state.lastErrCode || -3, state.lastErrMsg || 'show_timeout');
        }
      }, 15000);

      var failAfterRetry = function (e) {
        state.retrying = false;
        var c = (e && (e.errCode != null ? e.errCode : e.code)) || state.lastErrCode || 0;
        var m = (e && (e.errMsg || e.message)) ? String(e.errMsg || e.message) : (state.lastErrMsg || 'load_show_fail');
        evictBrokenInstance();
        finish(false, c, m);
      };

      var invokeShow = function (onReject) {
        try {
          var ps = ad.show();
          if (ps && ps.then) {
            ps.then(function () {
              state.didShow = true;
              state.retrying = false;
              PetTowerHostState.rewardedAdLoaded[adUnitId] = false;
            }, onReject);
          } else {
            state.didShow = true;
            state.retrying = false;
            PetTowerHostState.rewardedAdLoaded[adUnitId] = false;
          }
        } catch (es) {
          onReject(es);
        }
      };

      var loadThenShow = function () {
        try {
          var l = ad.load ? ad.load() : null;
          if (l && l.then) {
            l.then(function () {
              PetTowerHostState.rewardedAdLoaded[adUnitId] = true;
              invokeShow(failAfterRetry);
            }, failAfterRetry);
          } else {
            invokeShow(failAfterRetry);
          }
        } catch (e1) {
          failAfterRetry(e1);
        }
      };

      // 单次精确拉取：未就绪时先 load() 再 show()，彻底消除冷启无谓 show 报错与双次请求折损！
      if (!PetTowerHostState.rewardedAdLoaded[adUnitId] && typeof ad.load === 'function') {
        loadThenShow();
      } else {
        invokeShow(function (showErr) {
          if (showErr) {
            if (showErr.errCode != null || showErr.code != null) {
              state.lastErrCode = showErr.errCode != null ? showErr.errCode : showErr.code;
            }
            if (showErr.errMsg || showErr.message) state.lastErrMsg = String(showErr.errMsg || showErr.message);
          }
          loadThenShow();
        });
      }
    } catch (e) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false, errCode: -4, errMsg: String(e) }));
    }
  },

  PetTowerHost_ShowInterstitialAd: function (reqIdPtr, adUnitPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var adUnitId = UTF8ToString(adUnitPtr);
    var h = PetTowerHostState.api();
    if (PetTowerHostState.isDevtools || !h.sdk || !adUnitId || !h.sdk.createInterstitialAd) {
      PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: false }));
      return;
    }
    try {
      var ad = h.sdk.createInterstitialAd({ adUnitId: adUnitId });
      var settled = false;
      var done = function (ok) {
        if (settled) return;
        settled = true;
        try { if (ad && ad.destroy) ad.destroy(); } catch (_) {}
        PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: !!ok }));
      };
      if (ad.onClose) ad.onClose(function () { done(true); });
      if (ad.onError) ad.onError(function () { done(false); });
      var loadP = ad.load ? ad.load() : null;
      var doShow = function () {
        var p = ad.show();
        if (p && p.catch) p.catch(function () { done(false); });
      };
      if (loadP && loadP.then) loadP.then(doShow, function () { done(false); });
      else doShow();
    } catch (e) {
      PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: false }));
    }
  },

  PetTowerHost_ConfigureShare: function (titlePtr, imgPtr, queryPtr) {
    PetTowerHostState.shareTitle = UTF8ToString(titlePtr);
    PetTowerHostState.shareImg = UTF8ToString(imgPtr);
    PetTowerHostState.shareQuery = UTF8ToString(queryPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk) return;
    try {
      if (h.sdk.showShareMenu) {
        h.sdk.showShareMenu({ withShareTicket: true });
      }
      if (!PetTowerHostState.shareHooked && h.sdk.onShareAppMessage) {
        PetTowerHostState.shareHooked = true;
        h.sdk.onShareAppMessage(function () {
          return {
            title: PetTowerHostState.shareTitle,
            imageUrl: PetTowerHostState.shareImg,
            query: PetTowerHostState.shareQuery
          };
        });
      }
    } catch (e) {}
  },

  PetTowerHost_Share: function (titlePtr, imgPtr, queryPtr) {
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.shareAppMessage) return;
    try {
      h.sdk.shareAppMessage({
        title: UTF8ToString(titlePtr),
        imageUrl: UTF8ToString(imgPtr),
        query: UTF8ToString(queryPtr)
      });
    } catch (e) {}
  },

  PetTowerHost_Vibrate: function (typePtr) {
    var t = UTF8ToString(typePtr);
    var h = PetTowerHostState.api();
    if (!h.sdk) return;
    try {
      if (t === 'long' && h.sdk.vibrateLong) h.sdk.vibrateLong({});
      else if (h.sdk.vibrateShort) h.sdk.vibrateShort({ type: t || 'light' });
    } catch (e) {}
  },

  PetTowerHost_IsSidebarSupported: function () {
    return PetTowerHostState.sidebarSupported ? 1 : 0;
  },

  PetTowerHost_IsFromSidebar: function () {
    return PetTowerHostState.fromSidebar ? 1 : 0;
  },

  PetTowerHost_NavigateToSidebar: function (reqIdPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.navigateToScene) {
      PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: false, msg: 'unsupported' }));
      return;
    }
    try {
      h.sdk.navigateToScene({
        scene: 'sidebar',
        success: function () { PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: true, msg: '' })); },
        fail: function (e) {
          var code = (e && e.code != null) ? (String(e.code) + ' ') : '';
          PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: false, msg: code + ((e && e.errMsg) || 'fail') }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: false, msg: String(e) }));
    }
  },

  PetTowerHost_IsShortcutAvailable: function () {
    return PetTowerHostState.shortcutSupported ? 1 : 0;
  },

  PetTowerHost_IsShortcutAdded: function () {
    return PetTowerHostState.shortcutAdded ? 1 : 0;
  },

  PetTowerHost_AddShortcut: function (reqIdPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var h = PetTowerHostState.api();
    if (PetTowerHostState.isDevtools && (h.tag === 'dy' || h.tag === 'ks')) {
      PetTowerHostState.shortcutAdded = true;
      PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: true, msg: '' }));
      return;
    }
    if (!h.sdk || !h.sdk.addShortcut) {
      PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: false, msg: 'unsupported' }));
      return;
    }
    var invokeAdd = function (rid, allowGestureRetry) {
      try {
        h.sdk.addShortcut({
          success: function () {
            PetTowerHostState.shortcutAdded = true;
            PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: rid, ok: true, msg: '' }));
          },
          fail: function (e) {
            var errNo = e && (e.errNo || e.code);
            var errMsg = String((e && e.errMsg) || 'fail');
            // 抖音错误码 21500 (must be invoked by user gesture)：Unity uGUI onClick 在 rAF 派发时，自动挂一次 tt.onTouchEnd 同步手势兜底！
            if (allowGestureRetry && (errNo === 21500 || errMsg.indexOf('gesture') >= 0 || errMsg.indexOf('21500') >= 0) && typeof h.sdk.onTouchEnd === 'function') {
              PetTowerHostState.pendingShortcutReqId = rid;
              if (!PetTowerHostState.shortcutTouchArmed) {
                PetTowerHostState.shortcutTouchArmed = true;
                var handler = function () {
                  try { if (typeof h.sdk.offTouchEnd === 'function') h.sdk.offTouchEnd(handler); } catch (_) {}
                  PetTowerHostState.shortcutTouchArmed = false;
                  var pending = PetTowerHostState.pendingShortcutReqId;
                  PetTowerHostState.pendingShortcutReqId = '';
                  if (pending) invokeAdd(pending, false);
                };
                h.sdk.onTouchEnd(handler);
              }
              PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: rid, ok: false, msg: 'gesture_retry' }));
              return;
            }
            PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: rid, ok: false, msg: errMsg }));
          }
        });
      } catch (e) {
        PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: rid, ok: false, msg: String(e) }));
      }
    };
    invokeAdd(reqId, true);
  },

  PetTowerHost_CopyToClipboard: function (reqIdPtr, textPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var text = UTF8ToString(textPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.setClipboardData) {
      PetTowerHostState.sendMsg('OnClipboardResult', JSON.stringify({ id: reqId, ok: false, msg: 'unsupported' }));
      return;
    }
    try {
      h.sdk.setClipboardData({
        data: text,
        success: function () { PetTowerHostState.sendMsg('OnClipboardResult', JSON.stringify({ id: reqId, ok: true, msg: '' })); },
        fail: function (e) { PetTowerHostState.sendMsg('OnClipboardResult', JSON.stringify({ id: reqId, ok: false, msg: (e && e.errMsg) || 'fail' })); }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnClipboardResult', JSON.stringify({ id: reqId, ok: false, msg: String(e) }));
    }
  },

  PetTowerHost_FetchUserProfile: function (reqIdPtr, interactive) {
    var reqId = UTF8ToString(reqIdPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.getUserInfo) {
      PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
      return;
    }
    var doFetch = function () {
      h.sdk.getUserInfo({
        withCredentials: false,
        success: function (res) {
          var u = (res && res.userInfo) || {};
          PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({
            id: reqId,
            name: String(u.nickName || '').trim(),
            avatarUrl: String(u.avatarUrl || '')
          }));
        },
        fail: function () {
          PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
        }
      });
    };
    try {
      if (interactive) {
        doFetch();
        return;
      }
      if (!h.sdk.getSetting) {
        PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
        return;
      }
      h.sdk.getSetting({
        success: function (s) {
          if (!s || !s.authSetting || !s.authSetting['scope.userInfo']) {
            PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
            return;
          }
          doFetch();
        },
        fail: function () {
          PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnProfileResult', JSON.stringify({ id: reqId, name: '', avatarUrl: '' }));
    }
  },

  PetTowerHost_RequestSubscribe: function (reqIdPtr, jsonIdsPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var ids = [];
    try { ids = JSON.parse(UTF8ToString(jsonIdsPtr)) || []; } catch (e) {}
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.requestSubscribeMessage || !ids.length) {
      PetTowerHostState.sendMsg('OnSubscribeResult', JSON.stringify({ id: reqId, accepted: false }));
      return;
    }
    try {
      h.sdk.requestSubscribeMessage({
        tmplIds: ids,
        success: function (res) {
          var accepted = false;
          if (res) {
            for (var i = 0; i < ids.length; i++) {
              if (res[ids[i]] === 'accept') { accepted = true; break; }
            }
          }
          PetTowerHostState.sendMsg('OnSubscribeResult', JSON.stringify({ id: reqId, accepted: accepted }));
        },
        fail: function () {
          PetTowerHostState.sendMsg('OnSubscribeResult', JSON.stringify({ id: reqId, accepted: false }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnSubscribeResult', JSON.stringify({ id: reqId, accepted: false }));
    }
  },

  PetTowerHost_ReportImRank: function (floor) {
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.setImRankData) return;
    try {
      h.sdk.setImRankData({ dataType: 0, value: String(floor), zoneId: 'default' });
    } catch (e) {}
  },

  PetTowerHost_IsHarmony: function () {
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.getSystemInfoSync) return 0;
    try {
      var info = h.sdk.getSystemInfoSync();
      var sys = String((info && (info.system || info.platform)) || '').toLowerCase();
      return sys.indexOf('harmony') >= 0 || sys.indexOf('ohos') >= 0 ? 1 : 0;
    } catch (e) {
      return 0;
    }
  },

  PetTowerHost_BgmPlay: function (urlPtr, vol, shouldPlay) {
    var url = UTF8ToString(urlPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !h.sdk.createInnerAudioContext || !url) return;
    try {
      if (!PetTowerHostState.bgmCtx) {
        var ctx = h.sdk.createInnerAudioContext();
        ctx.loop = true;
        ctx.autoplay = false;
        PetTowerHostState.bgmCtx = ctx;
      }
      var bgm = PetTowerHostState.bgmCtx;
      if (PetTowerHostState.bgmUrl !== url) {
        try { bgm.stop(); } catch (_) {}
        bgm.loop = true;
        bgm.src = url;
        PetTowerHostState.bgmUrl = url;
      }
      bgm.volume = Math.max(0, Math.min(1, Number(vol) || 0));
      if (shouldPlay) bgm.play();
      else bgm.pause();
    } catch (e) {}
  },

  PetTowerHost_BgmSetVolume: function (vol) {
    try {
      if (PetTowerHostState.bgmCtx) {
        PetTowerHostState.bgmCtx.volume = Math.max(0, Math.min(1, Number(vol) || 0));
      }
    } catch (e) {}
  },

  PetTowerHost_BgmPause: function () {
    try {
      if (PetTowerHostState.bgmCtx) PetTowerHostState.bgmCtx.pause();
    } catch (e) {}
  },

  PetTowerHost_BgmResume: function (vol) {
    try {
      if (PetTowerHostState.bgmCtx && PetTowerHostState.bgmUrl) {
        PetTowerHostState.bgmCtx.volume = Math.max(0, Math.min(1, Number(vol) || 0));
        PetTowerHostState.bgmCtx.play();
      }
    } catch (e) {}
  },

  PetTowerHost_IsRecorderSupported: function () {
    return PetTowerHostState.recSupported ? 1 : 0;
  },

  PetTowerHost_RecorderStart: function (maxSec) {
    var dur = Math.min(300, Math.max(15, Number(maxSec) || 120));
    if (PetTowerHostState.isDevtools && PetTowerHostState.recSupported && !PetTowerHostState.recorder) {
      PetTowerHostState.recRecording = true;
      PetTowerHostState.recStartMs = Date.now();
      PetTowerHostState.recVideoPath = '';
      PetTowerHostState.recDurationSec = 0;
      PetTowerHostState.emitRecorderState('start');
      return;
    }
    if (!PetTowerHostState.recorder || PetTowerHostState.recRecording) return;
    try {
      PetTowerHostState.recorder.start({ duration: dur });
    } catch (e) {}
  },

  PetTowerHost_RecorderStop: function () {
    if (PetTowerHostState.isDevtools && PetTowerHostState.recRecording && !PetTowerHostState.recorder) {
      PetTowerHostState.recRecording = false;
      PetTowerHostState.recDurationSec = Math.max(5, Math.round((Date.now() - PetTowerHostState.recStartMs) / 1000));
      PetTowerHostState.recVideoPath = 'devtools://mock_battle_clip.mp4';
      PetTowerHostState.emitRecorderState('stop');
      return;
    }
    if (!PetTowerHostState.recorder || !PetTowerHostState.recRecording) return;
    try {
      PetTowerHostState.recorder.stop();
    } catch (e) {}
  },

  PetTowerHost_RecorderRecordClip: function () {
    if (!PetTowerHostState.recorder || !PetTowerHostState.recRecording) return;
    try {
      if (typeof PetTowerHostState.recorder.recordClip === 'function') {
        PetTowerHostState.recorder.recordClip({ timeRange: [2, 1] });
      }
    } catch (e) {}
  },

  PetTowerHost_RecorderGetStateJson: function () {
    var dur = PetTowerHostState.recRecording && PetTowerHostState.recStartMs > 0
      ? Math.max(0, Math.round((Date.now() - PetTowerHostState.recStartMs) / 1000))
      : Math.max(0, Math.round(PetTowerHostState.recDurationSec || 0));
    return PetTowerHostState.allocStr(JSON.stringify({
      supported: !!PetTowerHostState.recSupported,
      recording: !!PetTowerHostState.recRecording,
      hasVideo: !!(PetTowerHostState.recVideoPath && PetTowerHostState.recDurationSec >= 3),
      durationSec: dur
    }));
  },

  PetTowerHost_ShareRecordedVideo: function (reqIdPtr, titlePtr, topicsJsonPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var title = UTF8ToString(titlePtr) || '灵宠消消塔 · 精彩高连击战报！';
    var topics = ['灵宠消消塔', '消除小游戏', '抖音小游戏'];
    try {
      var parsed = JSON.parse(UTF8ToString(topicsJsonPtr));
      if (Array.isArray(parsed) && parsed.length > 0) topics = parsed;
    } catch (_) {}
    var h = PetTowerHostState.api();
    if (!PetTowerHostState.recVideoPath || PetTowerHostState.recDurationSec < 3) {
      PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: false, msg: 'too_short' }));
      return;
    }
    if (PetTowerHostState.isDevtools && (h.tag === 'dy' || h.tag === 'ks')) {
      PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: true, msg: '' }));
      return;
    }
    if (!h.sdk || typeof h.sdk.shareAppMessage !== 'function') {
      PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: false, msg: 'unsupported' }));
      return;
    }
    try {
      h.sdk.shareAppMessage({
        channel: 'video',
        title: title,
        desc: title,
        extra: {
          videoPath: PetTowerHostState.recVideoPath,
          videoTopics: topics,
          hashtag_list: topics
        },
        success: function () {
          PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: true, msg: '' }));
        },
        fail: function (e) {
          PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: false, msg: (e && e.errMsg) || 'cancel' }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnVideoShareResult', JSON.stringify({ id: reqId, ok: false, msg: String(e) }));
    }
  },

  PetTowerHost_HideLoadingPage: function () {
    try {
      if (typeof GameGlobal !== 'undefined' && typeof GameGlobal.hideLoadingPage === 'function') {
        GameGlobal.hideLoadingPage();
      }
    } catch (e) {}
  }
};

autoAddDeps(LibraryPetTowerHost, '$PetTowerHostState');
mergeInto(LibraryManager.library, LibraryPetTowerHost);
