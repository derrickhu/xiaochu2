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
    capsuleBottomPx: 0,
    shareTitle: '',
    shareImg: '',
    shareQuery: '',
    shareHooked: false,
    rewardedAds: {},
    activeAdFinish: {},
    bgmCtx: null,
    bgmUrl: '',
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
    refreshShortcut: function (sdk) {
      try {
        if (!sdk || !sdk.checkShortcut) return;
        sdk.checkShortcut({
          success: function (res) {
            if (res && res.status && res.status.exist && !res.status.needUpdate) {
              PetTowerHostState.shortcutAdded = true;
            }
          }
        });
      } catch (e) {}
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

      // 启动参数检测是否从侧边栏进入
      if (sdk.getLaunchOptionsSync) {
        var opt = sdk.getLaunchOptionsSync() || {};
        if (PetTowerHostState.evalSidebarLaunch(h.tag, opt)) {
          PetTowerHostState.fromSidebar = true;
        }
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

      // 桌面快捷方式支持探测（抖音 iOS 端不支持 addShortcut；Android 与开发者工具支持）
      PetTowerHostState.shortcutSupported = (typeof sdk.addShortcut === 'function') && !PetTowerHostState.isIos;
      if (PetTowerHostState.isDevtools && (h.tag === 'dy' || h.tag === 'ks')) {
        PetTowerHostState.shortcutSupported = true;
      }
      PetTowerHostState.refreshShortcut(sdk);

      // onShow 实时更新侧边栏复访态与快捷方式态，并通知 Unity 立刻刷新弹窗与首页红点
      if (sdk.onShow) {
        sdk.onShow(function (res) {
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

  PetTowerHost_GetCapsuleBottomPx: function () {
    return PetTowerHostState.capsuleBottomPx | 0;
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
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false }));
      return;
    }
    try {
      // 按 adUnitId 单例复用，避免每次 Show 重复绑定 onClose/onError 造成多次回调或内存泄漏（抖音严禁传 multiton）
      var ad = PetTowerHostState.rewardedAds[adUnitId];
      if (!ad) {
        ad = h.sdk.createRewardedVideoAd({ adUnitId: adUnitId });
        PetTowerHostState.rewardedAds[adUnitId] = ad;
        ad.onClose(function (res) {
          var cb = PetTowerHostState.activeAdFinish[adUnitId];
          if (cb) cb(!res || !!res.isEnded);
        });
        ad.onError(function () {
          var cb = PetTowerHostState.activeAdFinish[adUnitId];
          if (cb) cb(false);
        });
      }
      var settled = false;
      var didShow = false;
      var finish = function (ok) {
        if (settled) return;
        settled = true;
        if (PetTowerHostState.activeAdFinish[adUnitId] === finish) {
          delete PetTowerHostState.activeAdFinish[adUnitId];
        }
        PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: !!ok }));
      };
      PetTowerHostState.activeAdFinish[adUnitId] = finish;

      // 8 秒拉起防挂死看门狗
      setTimeout(function () {
        if (!settled && !didShow) finish(false);
      }, 8000);

      var p = ad.show();
      if (p && p.then) {
        p.then(function () {
          didShow = true;
        }, function () {
          var l = ad.load();
          if (l && l.then) {
            l.then(function () {
              ad.show().then(function () { didShow = true; }, function () { finish(false); });
            }, function () { finish(false); });
          } else {
            finish(false);
          }
        });
      } else {
        didShow = true;
      }
    } catch (e) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false }));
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
    if (!h.sdk || !h.sdk.addShortcut) {
      PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: false, msg: 'unsupported' }));
      return;
    }
    try {
      h.sdk.addShortcut({
        success: function () {
          PetTowerHostState.shortcutAdded = true;
          PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: true, msg: '' }));
        },
        fail: function (e) {
          PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: false, msg: (e && e.errMsg) || 'fail' }));
        }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnShortcutResult', JSON.stringify({ id: reqId, ok: false, msg: String(e) }));
    }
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
