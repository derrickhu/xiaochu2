using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using PetTower.Core;
using PetTower.Data;

namespace PetTower.Backend
{
    /// <summary>
    /// 灵宠消消塔 2 业务埋点薄封装：
    /// 全部上报协议、队列持久化、死信队列、90KB 拆包与双域容灾均委托统一包 com.gp.publish-sdk 的 PublishAnalyticsClient，
    /// 本文件仅保留灵宠消消塔 2 专属游戏事件便捷方法。
    /// </summary>
    public sealed class AnalyticsService
    {
        public static readonly AnalyticsService Instance = new AnalyticsService();

        private readonly PublishAnalyticsClient _client = new PublishAnalyticsClient();
        private PublishLaunchOptions _deferredPaidLaunchOptions;
        private bool _deferredPaidLaunchEmitted;

        public PublishAnalyticsClient Client => _client;
        public string UserId => _client.UserId;
        public int PendingCount => _client.PendingCount;
        public bool HasDeferredPaidLaunchAttribution => _deferredPaidLaunchOptions != null && !_deferredPaidLaunchEmitted;

        public void ResetForTest()
        {
            _deferredPaidLaunchOptions = null;
            _deferredPaidLaunchEmitted = false;
            _client.ResetForTest();
        }

        /// <summary>检测启动参数是否包含腾讯广告/巨量引擎等付费买量点击参数（gdt_vid / click_id / weixinadinfo / ad_params）。</summary>
        public static bool HasPaidAttributionParams(PublishLaunchOptions opts)
        {
            if (opts?.Query == null || opts.Query.Count == 0) return false;
            string[] keys = { "gdt_vid", "qz_gdt", "click_id", "clickid", "weixinadinfo", "ad_params" };
            for (int i = 0; i < keys.Length; i++)
            {
                if (opts.Query.TryGetValue(keys[i], out string v) && !string.IsNullOrWhiteSpace(v))
                {
                    return true;
                }
            }
            return false;
        }

        public void Init(string appVersion = "", string endpoint = null)
        {
            _client.Init(new PublishAnalyticsOptions
            {
                GameKey = CloudConfig.BaseGameKey,
                AppVersion = string.IsNullOrEmpty(appVersion) ? AppVersionInfo.RawVersion : appVersion,
                Env = PlatformService.AnalyticsEnvName,
                Endpoint = endpoint ?? "",
                HttpClient = BackendService.Instance.HttpClient,
                Storage = BackendService.SharedStorage,
                PlatformNameProvider = () => PlatformService.AnalyticsPlatformName,
                DeviceInfoProvider = () =>
                {
                    var d = PlatformService.GetDeviceInfo();
                    return new PublishDeviceInfo
                    {
                        Brand = d.Brand,
                        Model = d.Model,
                        System = d.System,
                        SdkVersion = d.SdkVersion,
                        ScreenWidth = d.ScreenWidth,
                        ScreenHeight = d.ScreenHeight,
                        Network = d.Network,
                    };
                },
                RequestTimeoutMs = CloudConfig.BackendRequestTimeoutMs,
            });
            CaptureHostLaunchAttributionIfNeeded(isReengagement: false);
        }

        public void CaptureHostLaunchAttributionIfNeeded(bool isReengagement = false)
        {
            if (PlatformService.TryGetHostLaunchOptions(out var hostLaunch))
            {
                CaptureLaunchAttributionWithOpenIdGuard(hostLaunch, isReengagement);
            }
        }

        /// <summary>
        /// 防竞态归因采集：冷启命中付费买量点击（gdt_vid / click_id / weixinadinfo）但 OpenID 尚未就绪时，
        /// 先缓存启动参数等待 SetUserId(openid) 到位后单次合拢上报（杜绝先发无 OpenID 触点导致覆盖率跌破 90%）；
        /// 若玩家在登录完成前退出（TrackSessionEnd）或离线模式，自动兜底冲刷绝不丢点击。
        /// </summary>
        public void CaptureLaunchAttributionWithOpenIdGuard(PublishLaunchOptions hostLaunch, bool isReengagement = false)
        {
            if (hostLaunch == null) return;
            EnsureInit();
            if (!isReengagement && string.IsNullOrEmpty(_client.UserId) && HasPaidAttributionParams(hostLaunch))
            {
                if (!_deferredPaidLaunchEmitted)
                {
                    _deferredPaidLaunchOptions = hostLaunch;
                }
                return;
            }
            if (!isReengagement)
            {
                _deferredPaidLaunchOptions = null;
                _deferredPaidLaunchEmitted = true;
            }
            _client.CaptureLaunchAttribution(hostLaunch, isReengagement);
        }

        public void FlushDeferredLaunchAttributionIfNeeded()
        {
            if (_deferredPaidLaunchOptions == null || _deferredPaidLaunchEmitted) return;
            var opts = _deferredPaidLaunchOptions;
            _deferredPaidLaunchOptions = null;
            _deferredPaidLaunchEmitted = true;
            _client.CaptureLaunchAttribution(opts, isReengagement: false);
        }

        public void SetUserId(string userId, bool trackLogin = true, bool flushImmediately = true)
        {
            EnsureInit();
            if (!string.IsNullOrEmpty(userId) && _deferredPaidLaunchOptions != null && !_deferredPaidLaunchEmitted)
            {
                _client.SetUserId(userId, trackLogin, flushImmediately: false);
                FlushDeferredLaunchAttributionIfNeeded();
                if (flushImmediately)
                {
                    _ = _client.FlushAsync("login-attribution");
                }
                return;
            }
            _client.SetUserId(userId, trackLogin, flushImmediately);
        }

        public void Track(string eventName, Dictionary<string, object> eventParams = null)
        {
            EnsureInit();
            _client.Track(eventName, eventParams);
        }

        public void TrackBootMilestone(string stage, long elapsedMs = -1L, Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackBootMilestone(stage, elapsedMs, extra);
        }

        public void TrackSessionStart(string entry = "main_boot", string cloudSyncStatus = "unknown")
        {
            EnsureInit();
            if (string.IsNullOrEmpty(_client.LatestLaunchScene) && !HasDeferredPaidLaunchAttribution)
            {
                CaptureHostLaunchAttributionIfNeeded(isReengagement: false);
            }
            if (!string.IsNullOrEmpty(_client.UserId) || string.Equals(cloudSyncStatus, "disabled", StringComparison.OrdinalIgnoreCase))
            {
                FlushDeferredLaunchAttributionIfNeeded();
            }
            _client.TrackSessionStart(entry, cloudSyncStatus);
        }

        public void TrackSessionEnd(string reason = "app-hide")
        {
            EnsureInit();
            // 玩家在云端登录拿 OpenID 前切出/退游时，兜底冲刷已缓存的买量触点，确保零丢单
            FlushDeferredLaunchAttributionIfNeeded();
            _client.TrackSessionEnd(reason);
        }

        public void TrackAppShow(long backgroundMs)
        {
            EnsureInit();
            if (PlatformService.TryGetHostLaunchOptions(out var showLaunch))
            {
                _client.TrackAppShow(backgroundMs, showLaunch);
            }
            else
            {
                _client.TrackAppShow(backgroundMs);
            }
        }

        public void TrackAppError(string message, string source = "unity", string stack = "")
        {
            EnsureInit();
            _client.TrackAppError(message, source, stack);
        }

        public void TrackLevelStart(string stageId, string stageName)
        {
            Track("level_start", new Dictionary<string, object>
            {
                ["level_id"] = BalanceDatabase.Instance.StageLevelNumber(stageId),
                ["level_name"] = stageId,
                ["stage_name"] = stageName ?? "",
            });
        }

        public void TrackLevelClear(string stageId, string stageName, long durationMs, int turnsUsed, int stars)
        {
            Track("level_clear", new Dictionary<string, object>
            {
                ["level_id"] = BalanceDatabase.Instance.StageLevelNumber(stageId),
                ["level_name"] = stageId,
                ["stage_name"] = stageName ?? "",
                ["duration_ms"] = Math.Max(0L, durationMs),
                ["turns_used"] = Math.Max(0, turnsUsed),
                ["stars"] = Math.Max(0, stars),
            });
        }

        public void TrackLevelFail(string stageId, string stageName, long durationMs, int turnsUsed, string reason = "defeat")
        {
            Track("level_fail", new Dictionary<string, object>
            {
                ["level_id"] = BalanceDatabase.Instance.StageLevelNumber(stageId),
                ["level_name"] = stageId,
                ["stage_name"] = stageName ?? "",
                ["duration_ms"] = Math.Max(0L, durationMs),
                ["turns_used"] = Math.Max(0, turnsUsed),
                ["reason"] = reason ?? "defeat",
            });
        }

        public void TrackTutorialStep(string stepId, Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackTutorialStep(stepId, extra);
        }

        public void TrackCheckinSign(int day, int streak, int totalDays)
        {
            Track("checkin_sign", new Dictionary<string, object>
            {
                ["day"] = Math.Max(0, day),
                ["streak"] = Math.Max(0, streak),
                ["total_days"] = Math.Max(0, totalDays),
            });
        }

        public void TrackDailyQuestClaim(string questId, string questName = "", string reward = "")
        {
            Track("daily_quest_claim", new Dictionary<string, object>
            {
                ["quest_id"] = questId ?? "",
                ["quest_name"] = questName ?? "",
                ["reward"] = reward ?? "",
            });
        }

        public void TrackFountainDraw(string drawType, int cost, string element = "all", int highRarityCount = 0)
        {
            Track("fountain_draw", new Dictionary<string, object>
            {
                ["draw_type"] = string.IsNullOrEmpty(drawType) ? "single" : drawType,
                ["cost"] = Math.Max(0, cost),
                ["element"] = string.IsNullOrEmpty(element) ? "all" : element,
                ["high_rarity_count"] = Math.Max(0, highRarityCount),
            });
        }

        public void TrackAdEntryShow(string scene, string adType = "rewarded", Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackAdEntryShow(scene, adType, extra);
        }

        public void TrackAdRequest(string scene, string adType = "rewarded", string adUnitId = "", Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackAdRequest(scene, adType, adUnitId, extra);
        }

        public void TrackAdShow(string scene, string adType = "rewarded", string adUnitId = "", Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackAdShow(scene, adType, adUnitId, extra);
        }

        public void TrackAdClose(string scene, bool completed, string adType = "rewarded", string adUnitId = "", Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackAdClose(scene, completed, adType, adUnitId, extra);
        }

        public void TrackAdError(string scene, int errCode, string errMsg, string adType = "rewarded", string adUnitId = "", Dictionary<string, object> extra = null)
        {
            EnsureInit();
            _client.TrackAdError(scene, errCode, errMsg, adType, adUnitId, extra);
        }

        public void TrackSubscribeResult(string scene, bool accepted) => TrackSubscribeResult(scene, accepted ? 1 : 0);

        public void TrackSubscribeResult(string scene, int accepted)
        {
            Track("subscribe_result", new Dictionary<string, object>
            {
                ["scene"] = scene ?? "",
                ["accepted"] = Math.Max(0, accepted),
            });
        }

        public void TrackFeatureUnlockNoticeShown(string feature) =>
            Track("feature_unlock_notice_shown", new Dictionary<string, object> { ["feature"] = feature ?? "" });

        public void TrackFeatureUnlockNoticeTapped(string feature) =>
            Track("feature_unlock_notice_tapped", new Dictionary<string, object> { ["feature"] = feature ?? "" });

        public void TrackNoviceFruitlessDrag(string stageId, int turns) =>
            Track("novice_fruitless_drag", new Dictionary<string, object> { ["stage_id"] = stageId ?? "", ["turns"] = turns });

        public void TrackNoviceGuardianSave(string stageId, int turns) =>
            Track("novice_guardian_save", new Dictionary<string, object> { ["stage_id"] = stageId ?? "", ["turns"] = turns });

        public void TrackSecretRealmStart(string realmId, string element, int tier, int scaleChapter) =>
            Track("secret_realm_start", new Dictionary<string, object>
            {
                ["realm_id"] = realmId ?? "",
                ["element"] = element ?? "",
                ["tier"] = tier,
                ["scale_chapter"] = scaleChapter,
            });

        public void TrackSecretRealmClear(string realmId, string element, int tier, int lingyu, int coins) =>
            Track("secret_realm_clear", new Dictionary<string, object>
            {
                ["realm_id"] = realmId ?? "",
                ["element"] = element ?? "",
                ["tier"] = tier,
                ["lingyu"] = lingyu,
                ["coins"] = coins,
            });

        public void TrackTowerFloorStart(int floor, int bestFloor, double hpPct, string path) =>
            Track("tower_floor_start", new Dictionary<string, object>
            {
                ["floor"] = floor,
                ["best_floor"] = bestFloor,
                ["hp_pct"] = Math.Round(hpPct * 100.0) / 100.0,
                ["path"] = path ?? "battle",
            });

        public void TrackTowerFloorClear(int floor, int bestFloor, int towerCoins) =>
            Track("tower_floor_clear", new Dictionary<string, object>
            {
                ["floor"] = floor,
                ["best_floor"] = bestFloor,
                ["tower_coins"] = towerCoins,
            });

        public void TrackTowerSkip(int fromFloor, int toFloor) =>
            Track("tower_skip", new Dictionary<string, object> { ["from"] = fromFloor, ["to"] = toFloor });

        public void TrackTowerReset(bool byAd, int floor) =>
            Track("tower_reset", new Dictionary<string, object> { ["by_ad"] = byAd, ["floor"] = floor });

        public void TrackTowerLegacyUpgrade(string nodeId, int level, int cost) =>
            Track("tower_legacy_upgrade", new Dictionary<string, object> { ["node_id"] = nodeId ?? "", ["level"] = level, ["cost"] = cost });

        public void TrackTowerEventResolve(int floor, string eventId) =>
            Track("tower_event_resolve", new Dictionary<string, object> { ["floor"] = floor, ["event_id"] = eventId ?? "" });

        public void TrackTowerRest(int floor) =>
            Track("tower_rest", new Dictionary<string, object> { ["floor"] = floor });

        public void TrackTowerExchange(string optionId, int cost) =>
            Track("tower_exchange", new Dictionary<string, object> { ["option_id"] = optionId ?? "", ["cost"] = cost });

        public void TrackSkinPreview(string skinId, string petId, bool owned, string from = "") =>
            Track("skin_preview", new Dictionary<string, object>
            {
                ["skin_id"] = skinId ?? "",
                ["pet_id"] = petId ?? "",
                ["owned"] = owned,
                ["from"] = from ?? "",
            });

        public void TrackSkinBuy(string skinId, int cost, string pay, string petId) =>
            Track("skin_buy", new Dictionary<string, object>
            {
                ["skin_id"] = skinId ?? "",
                ["cost"] = cost,
                ["pay"] = pay ?? "lingyu",
                ["pet_id"] = petId ?? "",
            });

        public void TrackSkinEquip(string skinId, string petId, bool equipped) =>
            Track("skin_equip", new Dictionary<string, object>
            {
                ["skin_id"] = skinId ?? "",
                ["pet_id"] = petId ?? "",
                ["equipped"] = equipped,
            });

        public void TrackPetShare(string petId, string source) =>
            Track("pet_share", new Dictionary<string, object> { ["pet_id"] = petId ?? "", ["source"] = source ?? "" });

        public void TrackOfferTrigger(string offerId, string triggerScene, string stageId = "") =>
            Track("offer_trigger", new Dictionary<string, object>
            {
                ["offer_id"] = offerId ?? "",
                ["trigger_scene"] = triggerScene ?? "",
                ["stage_id"] = stageId ?? "",
            });

        public void TrackOfferAction(string offerId, string action, string pay = "", int cost = 0) =>
            Track("offer_action", new Dictionary<string, object>
            {
                ["offer_id"] = offerId ?? "",
                ["action"] = action ?? "",
                ["pay"] = pay ?? "",
                ["cost"] = cost,
            });

        public void TrackSkinEvent(string skinId, string action, string petId = "") =>
            Track("skin_event", new Dictionary<string, object>
            {
                ["skin_id"] = skinId ?? "",
                ["action"] = action ?? "",
                ["pet_id"] = petId ?? "",
            });

        /// <summary>工作室 15 游矩阵跨游互推曝光（对齐 GameOS 矩阵漏斗协议）。</summary>
        public void TrackCrossPromoExpose(string targetGame, string slotId, string creativeId)
        {
            Track("cross_promo_expose", new Dictionary<string, object>
            {
                ["target_game"] = targetGame ?? "",
                ["slot_id"] = slotId ?? "",
                ["creative_id"] = creativeId ?? "",
                ["from_game"] = CloudConfig.BaseGameKey,
            });
        }

        /// <summary>工作室 15 游矩阵跨游互推点击（跳转前立即 Flush，防切出小程序丢埋点）。</summary>
        public void TrackCrossPromoClick(string targetGame, string slotId, string creativeId, string action = "jump")
        {
            string act = string.IsNullOrEmpty(action) ? "jump" : action;
            Track("cross_promo_click", new Dictionary<string, object>
            {
                ["target_game"] = targetGame ?? "",
                ["slot_id"] = slotId ?? "",
                ["creative_id"] = creativeId ?? "",
                ["action"] = act,
                ["from_game"] = CloudConfig.BaseGameKey,
            });
            if (string.Equals(act, "jump", StringComparison.Ordinal))
            {
                _ = FlushAsync("cross_promo_jump");
            }
        }

        public Task<bool> FlushAsync(string reason = "manual")
        {
            EnsureInit();
            return _client.FlushAsync(reason);
        }

        public void PersistQueue()
        {
            EnsureInit();
            _client.PersistQueue();
        }

        private void EnsureInit()
        {
            if (string.IsNullOrEmpty(_client.GameKey))
            {
                Init();
            }
        }
    }
}
