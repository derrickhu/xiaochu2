// Multi-channel MiniGame WebGL JS bridge for Douyin (tt), Kuaishou (ks), TapTap (tap), Huawei QuickGame (qg).
// WeChat (wx) uses the official com.qq.weixin.minigame WeChatWASM SDK directly.
mergeInto(LibraryManager.library, {
  $PetTowerHostState: {
    fromSidebar: false,
    shortcutAdded: false,
    api: function () {
      var g = typeof GameGlobal !== 'undefined' ? GameGlobal : (typeof window !== 'undefined' ? window : {});
      if (g.tt) return { tag: 'dy', sdk: g.tt };
      if (g.ks) return { tag: 'ks', sdk: g.ks };
      if (g.qg) return { tag: 'hw', sdk: g.qg };
      if (g.tap) return { tag: 'tap', sdk: g.tap };
      return { tag: 'none', sdk: null };
    },
    sendMsg: function (method, payload) {
      try {
        if (typeof unityInstance !== 'undefined' && unityInstance && unityInstance.SendMessage) {
          unityInstance.SendMessage('PetTowerHostCallback', method, String(payload || ''));
        }
      } catch (e) {}
    }
  },

  PetTowerHost_Init: function () {
    var h = PetTowerHostState.api();
    if (!h.sdk) return;
    try {
      if (h.sdk.getLaunchOptionsSync) {
        var opt = h.sdk.getLaunchOptionsSync() || {};
        if (opt.launch_from === 'homepage' || opt.location === 'sidebar_card' || String(opt.scene || '').indexOf('sidebar') >= 0) {
          PetTowerHostState.fromSidebar = true;
        }
      }
      if (h.sdk.onShow) {
        h.sdk.onShow(function (res) {
          if (res && (res.launch_from === 'homepage' || res.location === 'sidebar_card' || String(res.scene || '').indexOf('sidebar') >= 0)) {
            PetTowerHostState.fromSidebar = true;
          }
          PetTowerHostState.sendMsg('OnHostShow', '');
        });
      }
      if (h.sdk.onHide) {
        h.sdk.onHide(function () {
          PetTowerHostState.sendMsg('OnHostHide', '');
        });
      }
      if (h.sdk.checkShortcut) {
        h.sdk.checkShortcut({
          success: function (res) {
            if (res && res.status && res.status.exist && !res.status.needUpdate) {
              PetTowerHostState.shortcutAdded = true;
            }
          }
        });
      }
    } catch (e) {}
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
    var len = lengthBytesUTF8(val) + 1;
    var buf = _malloc(len);
    stringToUTF8(val, buf, len);
    return buf;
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
    if (!h.sdk || !adUnitId || !h.sdk.createRewardedVideoAd) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false }));
      return;
    }
    try {
      var ad = h.sdk.createRewardedVideoAd({ adUnitId: adUnitId });
      var settled = false;
      var finish = function (ok) {
        if (settled) return;
        settled = true;
        PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: !!ok }));
      };
      ad.onClose(function (res) { finish(!res || !!res.isEnded); });
      ad.onError(function () { finish(false); });
      var p = ad.show();
      if (p && p.catch) {
        p.catch(function () {
          var l = ad.load();
          if (l && l.then) l.then(function () { ad.show().catch(function () { finish(false); }); }, function () { finish(false); });
          else finish(false);
        });
      }
    } catch (e) {
      PetTowerHostState.sendMsg('OnAdResult', JSON.stringify({ id: reqId, ok: false }));
    }
  },

  PetTowerHost_ShowInterstitialAd: function (reqIdPtr, adUnitPtr) {
    var reqId = UTF8ToString(reqIdPtr);
    var adUnitId = UTF8ToString(adUnitPtr);
    var h = PetTowerHostState.api();
    if (!h.sdk || !adUnitId || !h.sdk.createInterstitialAd) {
      PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: false }));
      return;
    }
    try {
      var ad = h.sdk.createInterstitialAd({ adUnitId: adUnitId });
      var p = ad.show();
      if (p && p.then) {
        p.then(
          function () { PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: true })); },
          function () { PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: false })); }
        );
      } else {
        PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: true }));
      }
    } catch (e) {
      PetTowerHostState.sendMsg('OnInterstitialResult', JSON.stringify({ id: reqId, ok: false }));
    }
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
        fail: function (e) { PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: false, msg: (e && e.errMsg) || 'fail' })); }
      });
    } catch (e) {
      PetTowerHostState.sendMsg('OnSidebarNavResult', JSON.stringify({ id: reqId, ok: false, msg: String(e) }));
    }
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
  }
});
