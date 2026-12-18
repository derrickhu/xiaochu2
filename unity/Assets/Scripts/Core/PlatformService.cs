using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Gp.PublishSdk;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace PetTower.Core
{
    public enum MinigamePlatform
    {
        Unknown,
        WeChat,
        Douyin,
        TapTap,
        Huawei,
        Kuaishou,
    }

    public sealed class HttpResponseData
    {
        public int StatusCode;
        public string RawText;
        public string Error;
    }

    public sealed class DeviceInfoData
    {
        public string Brand = "";
        public string Model = "";
        public string System = "";
        public string SdkVersion = "";
        public int ScreenWidth;
        public int ScreenHeight;
        public string Network = "unknown";
    }

    public sealed class HostProfileData
    {
        [JsonProperty("name")] public string Name = "";
        [JsonProperty("avatarUrl")] public string AvatarUrl = "";
    }

    public sealed class HostRecorderState
    {
        public bool Supported;
        public bool Recording;
        public bool HasVideo;
        public int DurationSec;
    }

    public sealed class HuaweiAccountData
    {
        public string PlayerId = "";
        public string DisplayName = "";
    }

    /// <summary>
    /// 宿主抽象接口：运行时接 Unity / WeChat / Douyin / Kuaishou / TapTap / Huawei，EditMode 单元测试可注入纯内存 Mock。
    /// </summary>
    public interface IPlatformHost
    {
        MinigamePlatform Platform { get; }
        bool CanUseBackend { get; }
        bool IsDevtools { get; }
        bool IsMinigame { get; }
        bool IsHarmonyOS { get; }
        string GetStorageSync(string key);
        void SetStorageSync(string key, string value);
        void RemoveStorageSync(string key);
        Task<string> LoginCodeAsync();
        Task<HuaweiAccountData> LoginHuaweiAccountAsync();
        Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs);
        Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId);
        Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId);
        Task<bool> RequestSubscribeMessageAsync(string[] tmplIds);
        DeviceInfoData GetDeviceInfo();
        string GetClientFingerprint();
        void InitHostSdk();
        Task InitHostSdkAsync();
        void ConfigureShare(string title, string timelineTitle, string imagePath, string query);
        void ShareAppMessage(string title, string imagePath, string query);
        void VibrateShort(string type);
        void VibrateLong();
        bool IsSidebarSupported();
        bool IsLaunchedFromSidebar();
        void NavigateToSidebar(Action onOk, Action<string> onFail);
        bool IsDesktopShortcutAvailable();
        bool IsDesktopShortcutAdded();
        void AddDesktopShortcut(Action onOk, Action<string> onFail);
        bool IsRecorderSupported();
        HostRecorderState GetRecorderState();
        void StartVideoRecording(int maxDurationSec = 120);
        void StopVideoRecording();
        void RecordVideoHighlightClip();
        void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail);
        Task<HostProfileData> FetchHostProfileAsync();
        INativeOverlayHandle BindUserInfoButton(float screenX, float screenY, float screenW, float screenH, Action<HostProfileData> onAuthorized);
        void ReportDouyinImRank(int floor);
        void CopyToClipboard(string text, Action onDone = null, Action onFail = null);
        void HideLoadingPage();
    }

    /// <summary>
    /// 多平台命名空间与宿主服务（严格对齐 src/config/gameKeyScope.ts 与 src/core/PlatformService.ts）。
    /// </summary>
    public static class PlatformService
    {
        public const string BaseGameKey = "petTower";
        public const int NoviceInterstitialMinClearedStages = 4;
        private const float InterstitialBootGraceSec = 30f;
        private const float InterstitialCooldownSec = 60f;

        private static IPlatformHost _host;
        private static float _bootRealtime;
        private static float _lastInterstitialAt = -999f;
        private static bool _interstitialShowing;

        public static IPlatformHost Host
        {
            get
            {
                if (_host == null) _host = new UnityPlatformHost();
                return _host;
            }
            set => _host = value ?? new UnityPlatformHost();
        }

        public static Func<PublishLaunchOptions> LaunchOptionsOverride;

        public static bool TryParseLaunchOptionsJson(string json, out PublishLaunchOptions options)
        {
            options = null;
            if (string.IsNullOrEmpty(json)) return false;
            try
            {
                var jo = JObject.Parse(json);
                var parsed = new PublishLaunchOptions
                {
                    Scene = (jo["scene"]?.Value<string>() ?? "").Trim(),
                    ReferrerAppId = (jo["referrerAppId"]?.Value<string>() ?? "").Trim(),
                };
                if (jo["query"] is JObject qObj)
                {
                    foreach (var prop in qObj.Properties())
                    {
                        string val = (prop.Value?.ToString() ?? "").Trim();
                        if (!string.IsNullOrEmpty(prop.Name) && !string.IsNullOrEmpty(val))
                        {
                            parsed.Query[prop.Name] = val;
                        }
                    }
                    // 兼容解包抖音巨量引擎 ad_params JSON 字符串（提取 clickid / projectid / promotionid / cid）
                    if (parsed.Query.TryGetValue("ad_params", out string rawAdParams) && !string.IsNullOrEmpty(rawAdParams))
                    {
                        try
                        {
                            var ap = JObject.Parse(rawAdParams);
                            string apClick = (ap["clickid"]?.Value<string>() ?? ap["click_id"]?.Value<string>() ?? "").Trim();
                            if (!string.IsNullOrEmpty(apClick) && !parsed.Query.ContainsKey("clickid") && !parsed.Query.ContainsKey("click_id"))
                                parsed.Query["clickid"] = apClick;
                            string apCmp = (ap["projectid"]?.Value<string>() ?? ap["campaign_id"]?.Value<string>() ?? "").Trim();
                            if (!string.IsNullOrEmpty(apCmp) && !parsed.Query.ContainsKey("campaign_id"))
                                parsed.Query["campaign_id"] = apCmp;
                            string apGrp = (ap["promotionid"]?.Value<string>() ?? ap["adid"]?.Value<string>() ?? ap["adgroup_id"]?.Value<string>() ?? "").Trim();
                            if (!string.IsNullOrEmpty(apGrp) && !parsed.Query.ContainsKey("adgroup_id"))
                                parsed.Query["adgroup_id"] = apGrp;
                            string apCr = (ap["cid"]?.Value<string>() ?? ap["creative_id"]?.Value<string>() ?? ap["creativetype"]?.Value<string>() ?? "").Trim();
                            if (!string.IsNullOrEmpty(apCr) && !parsed.Query.ContainsKey("creative_id"))
                                parsed.Query["creative_id"] = apCr;
                            if (!parsed.Query.ContainsKey("utm_source")
                                && (!string.IsNullOrEmpty(apClick) || !string.IsNullOrEmpty(apCmp) || !string.IsNullOrEmpty(apGrp)))
                            {
                                parsed.Query["utm_source"] = "oceanengine";
                            }
                        }
                        catch
                        {
                            // ignore malformed ad_params
                        }
                    }
                }
                if (string.IsNullOrEmpty(parsed.Scene) && string.IsNullOrEmpty(parsed.ReferrerAppId) && parsed.Query.Count == 0)
                {
                    return false;
                }
                options = parsed;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryGetHostLaunchOptions(out PublishLaunchOptions options)
        {
            options = null;
            if (LaunchOptionsOverride != null)
            {
                options = LaunchOptionsOverride();
                return options != null;
            }
            if (Host is UnityPlatformHost unityHost)
            {
                return unityHost.TryGetNonWeChatLaunchOptions(out options);
            }
            return false;
        }

        public static MinigamePlatform Platform => Host.Platform;
        public static bool CanUseBackend => Host.CanUseBackend;
        public static bool IsDevtools => Host.IsDevtools;
        public static bool IsMinigame => Host.IsMinigame;
        public static bool IsHarmonyOS => Host.IsHarmonyOS;

        /// <summary>GM 双轨四层封锁判据：本地开发工具 OR 经分远程白名单授权（默认 fail-closed）。广告跳过仍仅认 IsDevtools。</summary>
        public static bool IsGmAllowed => Host.IsDevtools || Backend.GameManageService.Instance.RemoteGmEnabled;

        public static string BackendPlatformCode => ToBackendPlatformCode(Platform);
        public static string AnalyticsPlatformName => ToAnalyticsPlatformName(Platform);

        /// <summary>
        /// 统一解析当前渠道真实环境标识（微信沿用 AppVersionInfo；抖音/快手/Tap/华为从宿主 API 解析 release/trial/develop/devtools，
        /// 彻底消除抖音线上全部被误标为 env="local" 导致 BI 过滤丢数的问题）。
        /// </summary>
        public static string AnalyticsEnvName
        {
            get
            {
                string hostRaw = Platform == MinigamePlatform.WeChat
                    ? AppVersionInfo.EnvVersion
                    : (Host is UnityPlatformHost uh ? uh.GetNonWeChatEnvVersion() : "");
                return ResolveAnalyticsEnvName(Platform, IsDevtools, hostRaw, Application.isEditor);
            }
        }

        public static string ResolveAnalyticsEnvName(MinigamePlatform platform, bool isDevtools, string hostEnvRaw, bool isEditor)
        {
            if (isEditor) return "editor";
            if (isDevtools) return "devtools";
            if (platform == MinigamePlatform.WeChat)
            {
                string wxEnv = (hostEnvRaw ?? "").Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(wxEnv))
                    wxEnv = (AppVersionInfo.EnvVersion ?? "").Trim().ToLowerInvariant();
                return string.IsNullOrEmpty(wxEnv) ? "release" : wxEnv;
            }
            if (platform == MinigamePlatform.Douyin
                || platform == MinigamePlatform.Kuaishou
                || platform == MinigamePlatform.TapTap
                || platform == MinigamePlatform.Huawei)
            {
                string raw = (hostEnvRaw ?? "").Trim().ToLowerInvariant();
                switch (raw)
                {
                    case "production":
                    case "online":
                    case "release":
                        return "release";
                    case "preview":
                    case "trial":
                    case "audit":
                        return "trial";
                    case "development":
                    case "develop":
                        return "develop";
                    case "devtools":
                        return "devtools";
                    default:
                        return "release";
                }
            }
            string fallback = (AppVersionInfo.EnvVersion ?? "").Trim().ToLowerInvariant();
            return string.IsNullOrEmpty(fallback) ? "local" : fallback;
        }

        /// <summary>新手前 4 关免插屏硬门禁（防止微信/抖音新客打完 1-1 回主页被贴脸弹插屏直接劝退）。</summary>
        public static bool IsInterstitialAllowedForProgress(int normalStagesCleared)
            => normalStagesCleared >= NoviceInterstitialMinClearedStages;

        public static string HostDisplayName
        {
            get
            {
                switch (Platform)
                {
                    case MinigamePlatform.Douyin: return "抖音";
                    case MinigamePlatform.Kuaishou: return "快手";
                    case MinigamePlatform.TapTap: return "TapTap";
                    case MinigamePlatform.Huawei: return "华为";
                    default: return "微信";
                }
            }
        }

        public static string ToBackendPlatformCode(MinigamePlatform p)
        {
            switch (p)
            {
                case MinigamePlatform.WeChat: return "wx";
                case MinigamePlatform.Douyin: return "dy";
                case MinigamePlatform.TapTap: return "tap";
                case MinigamePlatform.Huawei: return "hw";
                case MinigamePlatform.Kuaishou: return "ks";
                default: return "anon";
            }
        }

        public static string ToAnalyticsPlatformName(MinigamePlatform p)
        {
            switch (p)
            {
                case MinigamePlatform.WeChat: return "wechat";
                case MinigamePlatform.Douyin: return "douyin";
                case MinigamePlatform.TapTap: return "taptap";
                case MinigamePlatform.Huawei: return "huawei";
                case MinigamePlatform.Kuaishou: return "kuaishou";
                default: return IsMinigame ? "unknown" : "h5";
            }
        }

        public static string GetPlatformScope(MinigamePlatform p)
        {
            switch (p)
            {
                case MinigamePlatform.Douyin: return "tt";
                case MinigamePlatform.TapTap: return "tap";
                case MinigamePlatform.Huawei: return "hw";
                case MinigamePlatform.Kuaishou: return "ks";
                default: return null;
            }
        }

        public static string GetScopedGameKey(MinigamePlatform? platformOverride = null)
        {
            var p = platformOverride ?? Platform;
            var scope = GetPlatformScope(p);
            return string.IsNullOrEmpty(scope) ? BaseGameKey : $"{BaseGameKey}_{scope}";
        }

        public static string ScopedStorageKey(string suffix, MinigamePlatform? platformOverride = null)
        {
            return $"{GetScopedGameKey(platformOverride)}_{suffix}";
        }

        public static string GetStorageSync(string key) => Host.GetStorageSync(key);
        public static void SetStorageSync(string key, string value) => Host.SetStorageSync(key, value);
        public static void RemoveStorageSync(string key) => Host.RemoveStorageSync(key);
        public static Task<string> LoginCodeAsync() => Host.LoginCodeAsync();
        public static Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Host.LoginHuaweiAccountAsync();

        public static Task<HttpResponseData> PostJsonAsync(
            string url,
            string jsonBody,
            Dictionary<string, string> headers = null,
            int timeoutMs = 10000)
        {
            return Host.PostJsonAsync(url, jsonBody, headers, timeoutMs);
        }

        public static bool IsAdShowing { get; private set; }
        public static int LastAdErrorCode { get; private set; }
        public static string LastAdErrorMessage { get; private set; } = "";

        /// <summary>
        /// 统一净化激励视频广告位 ID，防止调用方误将 placementId / skinId（如 "skin_pet_001_charge"、"shop_daily_bundle"、"offer_milestone_vault"）
        /// 透传给抖音/微信广告 SDK 导致 100% 立即报错失效。
        /// </summary>
        public static string SanitizeRewardedAdUnitId(string placementId, string requestedUnitId, string configuredUnitId)
        {
            string cfg = (configuredUnitId ?? "").Trim();
            string req = (requestedUnitId ?? "").Trim();
            if (string.IsNullOrEmpty(req)) return cfg;
            if (string.IsNullOrEmpty(cfg)) return req;

            if (string.Equals(req, cfg, StringComparison.Ordinal)) return cfg;
            if (!string.IsNullOrEmpty(placementId) && string.Equals(req, placementId.Trim(), StringComparison.OrdinalIgnoreCase))
                return cfg;

            // 任何明显属于业务点位/皮肤/活动键的字符串一律强制映射回当前渠道配置广告位
            string lower = req.ToLowerInvariant();
            if (lower.StartsWith("skin_", StringComparison.Ordinal)
                || lower.StartsWith("offer_", StringComparison.Ordinal)
                || lower.StartsWith("shop_", StringComparison.Ordinal)
                || lower.StartsWith("battle_", StringComparison.Ordinal)
                || lower.StartsWith("realm_", StringComparison.Ordinal)
                || lower.StartsWith("tower_", StringComparison.Ordinal)
                || lower.StartsWith("checkin_", StringComparison.Ordinal)
                || lower.StartsWith("quest_", StringComparison.Ordinal)
                || lower.StartsWith("stamina_", StringComparison.Ordinal)
                || lower.StartsWith("free_", StringComparison.Ordinal)
                || lower.StartsWith("victory_", StringComparison.Ordinal)
                || lower.StartsWith("catchup_", StringComparison.Ordinal))
            {
                return cfg;
            }
            return req;
        }

        /// <summary>根据最近一次广告失败码生成对玩家友好的真实提示，避免广告未拉起却误报“未完整观看”。</summary>
        public static string FormatAdFailureToast(string fallback = "广告未完整观看，未发放奖励")
            => FormatAdFailureToast(LastAdErrorCode, LastAdErrorMessage, fallback);

        public static string FormatAdFailureToast(int errCode, string errMsg, string fallback = "广告未完整观看，未发放奖励")
        {
            if (errCode == 1004) return "暂无合适广告，请稍后再试";
            if (errCode == 120002) return "今日广告次数已达上限，明天再来";
            if (errCode == -3 || string.Equals(errMsg, "show_timeout", StringComparison.OrdinalIgnoreCase))
                return "广告加载超时，请稍后再试";
            if (errCode > 0 && errCode != -2)
                return "广告暂时无法加载，请稍后再试";
            return fallback;
        }

        public static void RecordLastAdError(int errCode, string errMsg)
        {
            LastAdErrorCode = errCode;
            LastAdErrorMessage = errMsg ?? "";
        }

        /// <summary>按当前渠道从 balance.json cloud.adUnits 解析真实激励视频广告位 ID（无跨渠道误回落）。</summary>
        public static string ResolveRewardedAdUnitId()
        {
            var adUnits = Data.BalanceDatabase.Instance?.Root?.Cloud?.AdUnits;
            if (adUnits == null) return "";
            string key = ToAnalyticsPlatformName(Platform);
            if (adUnits.TryGetValue(key, out var cfg) && !string.IsNullOrEmpty(cfg?.Rewarded))
            {
                return cfg.Rewarded;
            }
            return "";
        }

        public static string ResolveInterstitialAdUnitId()
        {
            var adUnits = Data.BalanceDatabase.Instance?.Root?.Cloud?.AdUnits;
            if (adUnits == null) return "";
            string key = ToAnalyticsPlatformName(Platform);
            if (adUnits.TryGetValue(key, out var cfg) && !string.IsNullOrEmpty(cfg?.Interstitial))
            {
                return cfg.Interstitial;
            }
            return "";
        }

        /// <summary>将相对路径（如 images/share/share_default.jpg）解析为可公开访问的 HTTPS CDN URL。</summary>
        public static string ResolveShareImageUrl(string imagePath)
        {
            string raw = string.IsNullOrEmpty(imagePath)
                ? (Data.BalanceDatabase.Instance?.Root?.Cloud?.ShareImageDefault ?? "images/share/share_default.jpg")
                : imagePath;
            if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return raw;
            }
            var cloud = Data.BalanceDatabase.Instance?.Root?.Cloud;
            string baseUrl = !string.IsNullOrEmpty(cloud?.CdnBaseUrl)
                ? cloud.CdnBaseUrl.TrimEnd('/')
                : "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la";
            string prefix = !string.IsNullOrEmpty(cloud?.CdnFilePrefix)
                ? cloud.CdnFilePrefix.Trim('/')
                : "petTower/assets_cdn";
            return $"{baseUrl}/{prefix}/{raw.TrimStart('/')}";
        }

        /// <summary>
        /// 统一激励视频入口：自动解析真实 adUnitId + 静音防重入 + 完整上报 ad_show / ad_close（含 ad_unit_id 与扩展上下文）。
        /// </summary>
        public static async Task<bool> ShowPlacementRewardedAdAsync(string placementId, Dictionary<string, object> extra = null)
        {
            string unitId = ResolveRewardedAdUnitId();
            return await ShowRewardedAdAsync(placementId, unitId, extra);
        }

        public static async Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId, Dictionary<string, object> extra = null)
        {
            if (IsAdShowing) return false;
            string configuredUnit = ResolveRewardedAdUnitId();
            string resolvedUnit = SanitizeRewardedAdUnitId(placementId, adUnitId, configuredUnit);
            if (!string.IsNullOrEmpty(adUnitId) && !string.Equals(adUnitId.Trim(), resolvedUnit, StringComparison.Ordinal))
            {
                Debug.LogWarning($"[Platform] Corrected invalid adUnitId '{adUnitId}' (placement={placementId}) -> '{resolvedUnit}'");
            }
            LastAdErrorCode = 0;
            LastAdErrorMessage = "";
            IsAdShowing = true;
            AudioManager.SetAdMuted(true);
            Backend.AnalyticsService.Instance.TrackAdRequest(placementId, "rewarded", resolvedUnit, extra);
            bool completed = false;
            try
            {
                completed = await Host.ShowRewardedAdAsync(placementId, resolvedUnit);
                return completed;
            }
            finally
            {
                bool failedBeforeShow = !completed && LastAdErrorCode != 0 && LastAdErrorCode != -2;
                Dictionary<string, object> closeExtra = extra;
                if (!completed && (LastAdErrorCode != 0 || !string.IsNullOrEmpty(LastAdErrorMessage)))
                {
                    closeExtra = extra != null
                        ? new Dictionary<string, object>(extra)
                        : new Dictionary<string, object>();
                    if (LastAdErrorCode != 0) closeExtra["ad_err_code"] = LastAdErrorCode;
                    if (!string.IsNullOrEmpty(LastAdErrorMessage)) closeExtra["ad_err_msg"] = LastAdErrorMessage;
                }
                if (failedBeforeShow)
                {
                    Backend.AnalyticsService.Instance.TrackAdError(
                        placementId, LastAdErrorCode, LastAdErrorMessage, "rewarded", resolvedUnit, closeExtra);
                }
                else
                {
                    Backend.AnalyticsService.Instance.TrackAdShow(placementId, "rewarded", resolvedUnit, extra);
                }
                Backend.AnalyticsService.Instance.TrackAdClose(placementId, completed, "rewarded", resolvedUnit, closeExtra);
                AudioManager.SetAdMuted(false);
                IsAdShowing = false;
            }
        }

        /// <summary>自然转场插屏广告（新手前 4 关绝对免打扰 + 冷启 30s 保护 + 60s 冷却，双端共用）。</summary>
        public static async Task<bool> TryShowInterstitialAsync(string placementId = "victory_home")
        {
            if (IsAdShowing || _interstitialShowing || !IsMinigame) return false;
            int cleared = Data.PlayerData.Instance != null ? Data.PlayerData.Instance.NormalStagesClearedCount() : 0;
            if (!IsInterstitialAllowedForProgress(cleared)) return false;
            string unitId = ResolveInterstitialAdUnitId();
            if (string.IsNullOrEmpty(unitId)) return false;

            float now = Time.realtimeSinceStartup;
            if (_bootRealtime <= 0f) _bootRealtime = now;
            if (now - _bootRealtime < InterstitialBootGraceSec) return false;
            if (now - _lastInterstitialAt < InterstitialCooldownSec) return false;

            _interstitialShowing = true;
            AudioManager.SetAdMuted(true);
            Backend.AnalyticsService.Instance.TrackAdRequest(placementId, "interstitial", unitId, null);
            bool ok = false;
            try
            {
                ok = await Host.ShowInterstitialAdAsync(placementId, unitId);
                if (ok) _lastInterstitialAt = Time.realtimeSinceStartup;
                return ok;
            }
            finally
            {
                if (ok)
                {
                    Backend.AnalyticsService.Instance.TrackAdShow(placementId, "interstitial", unitId, null);
                }
                else
                {
                    Backend.AnalyticsService.Instance.TrackAdError(placementId, -1, "interstitial_not_shown", "interstitial", unitId, null);
                }
                Backend.AnalyticsService.Instance.TrackAdClose(placementId, ok, "interstitial", unitId, null);
                AudioManager.SetAdMuted(false);
                _interstitialShowing = false;
            }
        }

        /// <summary>每日节流订阅消息请求（对齐 src/game/subscribeGate.ts）。</summary>
        public static async Task<bool> TryRequestSubscribeAsync(string scene)
        {
            if (!IsMinigame) return false;
            var map = Data.BalanceDatabase.Instance?.Root?.Cloud?.SubscribeTemplates;
            string key = ToAnalyticsPlatformName(Platform);
            if (map == null || !map.TryGetValue(key, out var list) || list == null || list.Count == 0)
                return false;

            string today = Data.DailyReset.LocalDateKey();
            if (GetStorageSync(Backend.CloudConfig.SubscribeAskDayKey) == today) return false;
            SetStorageSync(Backend.CloudConfig.SubscribeAskDayKey, today);

            bool accepted = await Host.RequestSubscribeMessageAsync(list.ToArray());
            Backend.AnalyticsService.Instance.TrackSubscribeResult(scene, accepted);
            return accepted;
        }

        public static bool HookHostLifecycle(Action onHide, Action onShow)
        {
            return Host is UnityPlatformHost uh && uh.HookLifecycle(onHide, onShow);
        }

        public static void InitHostSdk()
        {
            _bootRealtime = Time.realtimeSinceStartup;
            Host.InitHostSdk();
        }

        public static Task InitHostSdkAsync()
        {
            _bootRealtime = Time.realtimeSinceStartup;
            return Host.InitHostSdkAsync();
        }

        public static void ConfigureShare(string title, string timelineTitle, string imagePath, string query)
            => Host.ConfigureShare(title, timelineTitle, ResolveShareImageUrl(imagePath), query);

        public static void ShareAppMessage(string title, string imagePath = null, string query = null)
            => Host.ShareAppMessage(title, ResolveShareImageUrl(imagePath), query);

        public static void VibrateShort(string type = "light")
        {
            if (!AudioManager.HapticEnabled) return;
            Host.VibrateShort(type);
        }

        public static void VibrateLong()
        {
            if (!AudioManager.HapticEnabled) return;
            Host.VibrateLong();
        }
        public static bool IsSidebarSupported() => Host.IsSidebarSupported();
        public static bool IsLaunchedFromSidebar() => Host.IsLaunchedFromSidebar();
        public static void NavigateToSidebar(Action onOk = null, Action<string> onFail = null) => Host.NavigateToSidebar(onOk, onFail);
        public static bool IsDesktopShortcutAvailable() => Host.IsDesktopShortcutAvailable();
        public static bool IsDesktopShortcutAdded() => Host.IsDesktopShortcutAdded();
        public static void AddDesktopShortcut(Action onOk = null, Action<string> onFail = null) => Host.AddDesktopShortcut(onOk, onFail);
        public static bool IsRecorderSupported() => Host.IsRecorderSupported();
        public static HostRecorderState GetRecorderState() => Host.GetRecorderState() ?? new HostRecorderState();
        public static void StartVideoRecording(int maxDurationSec = 120) => Host.StartVideoRecording(maxDurationSec);
        public static void StopVideoRecording() => Host.StopVideoRecording();
        public static void RecordVideoHighlightClip() => Host.RecordVideoHighlightClip();
        public static void ShareRecordedVideo(string title, string[] topics = null, Action onOk = null, Action<string> onFail = null)
            => Host.ShareRecordedVideo(title, topics, onOk, onFail);
        public static Task<HostProfileData> FetchHostProfileAsync() => Host.FetchHostProfileAsync();
        public static Task<HostProfileData> RequestHostProfileInteractiveAsync()
            => Host is UnityPlatformHost uh ? uh.RequestHostProfileInteractiveAsync() : Host.FetchHostProfileAsync();
        public static INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized)
            => Host.BindUserInfoButton(x, y, w, h, onAuthorized);
        public static void ReportDouyinImRank(int floor) => Host.ReportDouyinImRank(floor);
        public static void CopyToClipboard(string text, Action onDone = null, Action onFail = null) => Host.CopyToClipboard(text, onDone, onFail);
        public static Action<string, string, Action<bool, string>> NavigateToMiniProgramOverride;
        public static void NavigateToMiniProgram(string appId, string path, Action<bool, string> onDone = null)
        {
            if (string.IsNullOrEmpty(appId))
            {
                onDone?.Invoke(false, "empty_appid");
                return;
            }
            if (NavigateToMiniProgramOverride != null)
            {
                NavigateToMiniProgramOverride(appId, path ?? "", onDone);
                return;
            }
            if (Host is UnityPlatformHost uh)
            {
                uh.NavigateToMiniProgram(appId, path, onDone);
                return;
            }
            onDone?.Invoke(false, "unsupported");
        }
        public static void HideWeChatLoadingPage() => Host.HideLoadingPage();
        public static DeviceInfoData GetDeviceInfo() => Host.GetDeviceInfo();
        public static string GetClientFingerprint() => Host.GetClientFingerprint();
    }

    /// <summary>
    /// 多渠道 WebGL JS 回调接收器（接收 PetTowerHostBridge.jslib 的 SendMessage）。
    /// </summary>
    public sealed class PetTowerHostCallback : MonoBehaviour
    {
        public static event Action HostShow;
        public static event Action HostHide;
        public static event Action<HostRecorderState> RecorderStateChanged;
        public static readonly Dictionary<string, TaskCompletionSource<string>> LoginWaiters = new Dictionary<string, TaskCompletionSource<string>>();
        public static readonly Dictionary<string, TaskCompletionSource<HuaweiAccountData>> HuaweiWaiters = new Dictionary<string, TaskCompletionSource<HuaweiAccountData>>();
        public static readonly Dictionary<string, TaskCompletionSource<bool>> BoolWaiters = new Dictionary<string, TaskCompletionSource<bool>>();
        public static readonly Dictionary<string, TaskCompletionSource<HostProfileData>> ProfileWaiters = new Dictionary<string, TaskCompletionSource<HostProfileData>>();
        public static readonly Dictionary<string, (Action onOk, Action<string> onFail)> ActionWaiters = new Dictionary<string, (Action, Action<string>)>();

        private static PetTowerHostCallback _instance;

        public static void EnsureCreated()
        {
            if (_instance != null || !Application.isPlaying) return;
            var go = new GameObject("PetTowerHostCallback");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<PetTowerHostCallback>();
        }

        public void OnHostShow(string _) => HostShow?.Invoke();
        public void OnHostHide(string _) => HostHide?.Invoke();

        public void OnLoginResult(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                string id = jo["id"]?.Value<string>() ?? "";
                if (LoginWaiters.TryGetValue(id, out var tcs))
                {
                    LoginWaiters.Remove(id);
                    tcs.TrySetResult(jo["code"]?.Value<string>() ?? "");
                }
            }
            catch { /* ignore */ }
        }

        public void OnHuaweiLoginResult(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                string id = jo["id"]?.Value<string>() ?? "";
                if (HuaweiWaiters.TryGetValue(id, out var tcs))
                {
                    HuaweiWaiters.Remove(id);
                    tcs.TrySetResult(new HuaweiAccountData
                    {
                        PlayerId = jo["playerId"]?.Value<string>() ?? "",
                        DisplayName = jo["displayName"]?.Value<string>() ?? "",
                    });
                }
            }
            catch { /* ignore */ }
        }

        public void OnAdResult(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                bool ok = jo["ok"]?.Value<bool>() == true;
                if (!ok)
                {
                    int code = jo["errCode"]?.Value<int>() ?? 0;
                    string msg = jo["errMsg"]?.Value<string>() ?? "";
                    PlatformService.RecordLastAdError(code, msg);
                    if (code != 0 || !string.IsNullOrEmpty(msg))
                    {
                        Debug.LogWarning($"[Platform] Host RewardedAd failed code={code} msg={msg}");
                    }
                }
                string id = jo["id"]?.Value<string>() ?? "";
                if (BoolWaiters.TryGetValue(id, out var tcs))
                {
                    BoolWaiters.Remove(id);
                    tcs.TrySetResult(ok);
                }
            }
            catch { /* ignore */ }
        }
        public void OnInterstitialResult(string json) => ResolveBool(json, "ok");
        public void OnSubscribeResult(string json) => ResolveBool(json, "accepted");

        private static void ResolveBool(string json, string field)
        {
            try
            {
                var jo = JObject.Parse(json);
                string id = jo["id"]?.Value<string>() ?? "";
                if (BoolWaiters.TryGetValue(id, out var tcs))
                {
                    BoolWaiters.Remove(id);
                    tcs.TrySetResult(jo[field]?.Value<bool>() == true);
                }
            }
            catch { /* ignore */ }
        }

        public void OnSidebarNavResult(string json) => ResolveAction(json);
        public void OnShortcutResult(string json) => ResolveAction(json);
        public void OnClipboardResult(string json) => ResolveAction(json);
        public void OnVideoShareResult(string json) => ResolveAction(json);

        public void OnRecorderState(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                RecorderStateChanged?.Invoke(new HostRecorderState
                {
                    Supported = jo["supported"]?.Value<bool>() == true,
                    Recording = jo["recording"]?.Value<bool>() == true,
                    HasVideo = jo["hasVideo"]?.Value<bool>() == true,
                    DurationSec = jo["durationSec"]?.Value<int>() ?? 0,
                });
            }
            catch { /* ignore */ }
        }

        public void OnProfileResult(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                string id = jo["id"]?.Value<string>() ?? "";
                if (ProfileWaiters.TryGetValue(id, out var tcs))
                {
                    ProfileWaiters.Remove(id);
                    string n = (jo["name"]?.Value<string>() ?? "").Trim();
                    string a = (jo["avatarUrl"]?.Value<string>() ?? "").Trim();
                    if (n == "微信用户" || n == "抖音用户" || n == "快手用户") n = "";
                    tcs.TrySetResult(string.IsNullOrEmpty(n) && string.IsNullOrEmpty(a)
                        ? null
                        : new HostProfileData { Name = n, AvatarUrl = a });
                }
            }
            catch { /* ignore */ }
        }

        private static void ResolveAction(string json)
        {
            try
            {
                var jo = JObject.Parse(json);
                string id = jo["id"]?.Value<string>() ?? "";
                if (ActionWaiters.TryGetValue(id, out var cb))
                {
                    ActionWaiters.Remove(id);
                    if (jo["ok"]?.Value<bool>() == true) cb.onOk?.Invoke();
                    else cb.onFail?.Invoke(jo["msg"]?.Value<string>() ?? "fail");
                }
            }
            catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Unity / 团结运行时宿主实现：
    /// - Editor / MacStandalone 走 PlayerPrefs + UnityWebRequest + anon 身份
    /// - WeixinMiniGame + WECHAT_WASM_SDK 直连官方 WeChatWASM.WX（纯 WX.Storage 无 PlayerPrefs 混写、
    ///   8s 激励视频防死锁 + DevTools 跳过 + 旧版 OnClose(null) 兼容、插屏/订阅/震动/更新管理/用户信息按钮/WX 字体）
    /// - Douyin / Kuaishou / TapTap / Huawei WebGL 走 PetTowerHostBridge.jslib 完整桥接
    /// </summary>
    public sealed class UnityPlatformHost : IPlatformHost
    {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
        private static bool? _wxDevtoolsCached;
        private static readonly Dictionary<string, WeChatWASM.WXRewardedVideoAd> _wxAds =
            new Dictionary<string, WeChatWASM.WXRewardedVideoAd>();
        private static readonly Dictionary<string, TaskCompletionSource<bool>> _wxAdPending =
            new Dictionary<string, TaskCompletionSource<bool>>();
        private static readonly Dictionary<string, bool> _wxAdDidShow = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool> _wxAdLoaded = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool> _wxAdLoading = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool> _wxAdShowWhenLoaded = new Dictionary<string, bool>();
        private static readonly Dictionary<string, bool> _wxAdRetried = new Dictionary<string, bool>();
        private static readonly Dictionary<string, float> _wxAdCloseAt = new Dictionary<string, float>();
        private static WeChatWASM.WXInterstitialAd _wxInterstitial;
        private static string _wxInterstitialUnitId = "";
        private static bool _wxInterstitialLoaded;
        private static bool _wxInterstitialLoading;
        private static bool _wxInterstitialShowWhenLoaded;
        private static TaskCompletionSource<bool> _wxInterstitialPending;
        private static bool _lifecycleHooked;
        private static bool _wxSdkInited;
        private static string _shareTimelineTitle = "";
        private static string _shareTimelineImg = "";
        private static string _shareTimelineQuery = "";
#endif

#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void PetTowerHost_Init();
        [DllImport("__Internal")] private static extern int PetTowerHost_IsDevtools();
        [DllImport("__Internal")] private static extern string PetTowerHost_GetEnvVersion();
        [DllImport("__Internal")] private static extern int PetTowerHost_GetCapsuleBottomPx();
        [DllImport("__Internal")] private static extern string PetTowerHost_GetLaunchOptionsJson();
        [DllImport("__Internal")] private static extern string PetTowerHost_GetDeviceInfoJson();
        [DllImport("__Internal")] private static extern string PetTowerHost_GetStorageSync(string key);
        [DllImport("__Internal")] private static extern void PetTowerHost_SetStorageSync(string key, string val);
        [DllImport("__Internal")] private static extern void PetTowerHost_RemoveStorageSync(string key);
        [DllImport("__Internal")] private static extern void PetTowerHost_Login(string reqId);
        [DllImport("__Internal")] private static extern void PetTowerHost_LoginHuawei(string reqId);
        [DllImport("__Internal")] private static extern void PetTowerHost_ShowRewardedAd(string reqId, string adUnitId);
        [DllImport("__Internal")] private static extern void PetTowerHost_ShowInterstitialAd(string reqId, string adUnitId);
        [DllImport("__Internal")] private static extern void PetTowerHost_ConfigureShare(string title, string imageUrl, string query);
        [DllImport("__Internal")] private static extern void PetTowerHost_Share(string title, string imageUrl, string query);
        [DllImport("__Internal")] private static extern void PetTowerHost_Vibrate(string type);
        [DllImport("__Internal")] private static extern int PetTowerHost_IsSidebarSupported();
        [DllImport("__Internal")] private static extern int PetTowerHost_IsFromSidebar();
        [DllImport("__Internal")] private static extern void PetTowerHost_NavigateToSidebar(string reqId);
        [DllImport("__Internal")] private static extern int PetTowerHost_IsShortcutAvailable();
        [DllImport("__Internal")] private static extern int PetTowerHost_IsShortcutAdded();
        [DllImport("__Internal")] private static extern void PetTowerHost_AddShortcut(string reqId);
        [DllImport("__Internal")] private static extern void PetTowerHost_CopyToClipboard(string reqId, string text);
        [DllImport("__Internal")] private static extern void PetTowerHost_FetchUserProfile(string reqId, int interactive);
        [DllImport("__Internal")] private static extern void PetTowerHost_RequestSubscribe(string reqId, string jsonIds);
        [DllImport("__Internal")] private static extern void PetTowerHost_ReportImRank(int floor);
        [DllImport("__Internal")] private static extern int PetTowerHost_IsHarmony();
        [DllImport("__Internal")] private static extern int PetTowerHost_IsRecorderSupported();
        [DllImport("__Internal")] private static extern void PetTowerHost_RecorderStart(int maxDurationSec);
        [DllImport("__Internal")] private static extern void PetTowerHost_RecorderStop();
        [DllImport("__Internal")] private static extern void PetTowerHost_RecorderRecordClip();
        [DllImport("__Internal")] private static extern string PetTowerHost_RecorderGetStateJson();
        [DllImport("__Internal")] private static extern void PetTowerHost_ShareRecordedVideo(string reqId, string title, string topicsJson);
        [DllImport("__Internal")] private static extern void PetTowerHost_HideLoadingPage();
#endif

        private static int _reqSeq;
        private static string NextReqId() => "r" + (++_reqSeq);

        public MinigamePlatform Platform
        {
            get
            {
                // 团结引擎构建抖音小游戏同样走 BuildTarget.MiniGame（同时带 UNITY_WEIXINMINIGAME），必须严格遵循「先判抖音/快手/Tap/华为，最后判微信」！
#if DOUYIN_MINIGAME && !UNITY_EDITOR
                return MinigamePlatform.Douyin;
#elif KUAISHOU_MINIGAME && !UNITY_EDITOR
                return MinigamePlatform.Kuaishou;
#elif TAPTAP_MINIGAME && !UNITY_EDITOR
                return MinigamePlatform.TapTap;
#elif HUAWEI_QUICKGAME && !UNITY_EDITOR
                return MinigamePlatform.Huawei;
#elif UNITY_WEIXINMINIGAME && !UNITY_EDITOR
                return MinigamePlatform.WeChat;
#else
                return MinigamePlatform.Unknown;
#endif
            }
        }

        public bool CanUseBackend => true;

        public bool IsDevtools
        {
            get
            {
#if UNITY_EDITOR
                return true;
#elif UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK
                if (_wxDevtoolsCached.HasValue) return _wxDevtoolsCached.Value;
                try
                {
                    var info = WeChatWASM.WX.GetSystemInfoSync();
                    _wxDevtoolsCached = info != null
                        && string.Equals(info.platform, "devtools", StringComparison.OrdinalIgnoreCase);
                }
                catch
                {
                    _wxDevtoolsCached = false;
                }
                return _wxDevtoolsCached.Value;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL
                try { return PetTowerHost_IsDevtools() != 0; } catch { return false; }
#else
                return false;
#endif
            }
        }

        public bool IsMinigame
        {
            get
            {
#if (UNITY_WEIXINMINIGAME || DOUYIN_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME || KUAISHOU_MINIGAME) && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public bool IsHarmonyOS
        {
            get
            {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
                try { return PetTowerHost_IsHarmony() != 0; } catch { return false; }
#else
                return false;
#endif
            }
        }

        public string GetStorageSync(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            // 纯走 WX.Storage（与现网 PixiJS 共享同一本地存档且彻底杜绝 IDBFS 残档复活）
            try
            {
                string wxVal = WeChatWASM.WX.StorageGetStringSync(key, "");
                return string.IsNullOrEmpty(wxVal) ? null : wxVal;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Platform] WX.StorageGetStringSync({key}) err: {ex.Message}");
                return null;
            }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string v = PetTowerHost_GetStorageSync(key);
                return string.IsNullOrEmpty(v) ? null : v;
            }
            catch { return null; }
#else
            return PlayerPrefs.HasKey(key) ? PlayerPrefs.GetString(key, null) : null;
#endif
        }

        public void SetStorageSync(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            string safe = value ?? "";
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try { WeChatWASM.WX.StorageSetStringSync(key, safe); }
            catch (Exception ex) { Debug.LogWarning($"[Platform] WX.StorageSetStringSync({key}) err: {ex.Message}"); }
            return;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_SetStorageSync(key, safe); } catch { /* ignore */ }
            return;
#else
            PlayerPrefs.SetString(key, safe);
            PlayerPrefs.Save();
#endif
        }

        public void RemoveStorageSync(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try { WeChatWASM.WX.StorageDeleteKeySync(key); }
            catch (Exception ex) { Debug.LogWarning($"[Platform] WX.StorageDeleteKeySync({key}) err: {ex.Message}"); }
            return;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_RemoveStorageSync(key); } catch { /* ignore */ }
            return;
#else
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
#endif
        }

        public bool HookLifecycle(Action onHide, Action onShow)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_lifecycleHooked) return true;
            _lifecycleHooked = true;
            try
            {
                if (onHide != null) WeChatWASM.WX.OnHide(_ => onHide());
                if (onShow != null) WeChatWASM.WX.OnShow(_ => onShow());
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Platform] WX lifecycle hook failed: {ex.Message}");
                return false;
            }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            if (onHide != null) PetTowerHostCallback.HostHide += onHide;
            if (onShow != null) PetTowerHostCallback.HostShow += onShow;
            return true;
#else
            return false;
#endif
        }

        public Task<string> LoginCodeAsync()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            var tcs = new TaskCompletionSource<string>();
            try
            {
                WeChatWASM.WX.Login(new WeChatWASM.LoginOption
                {
                    success = res => tcs.TrySetResult(res?.code ?? ""),
                    fail = err =>
                    {
                        Debug.LogWarning($"[Platform] WX.Login fail: {err?.errMsg}");
                        tcs.TrySetResult("");
                    },
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Platform] WX.Login threw: {ex.Message}");
                tcs.TrySetResult("");
                return tcs.Task;
            }
            GameCoroutineRunner.Delay(6f, () =>
            {
                if (tcs.TrySetResult(""))
                {
                    Debug.LogWarning("[Platform] WX.Login timeout (6s), settling empty code to avoid hang");
                }
            });
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<string>();
            string id = NextReqId();
            PetTowerHostCallback.LoginWaiters[id] = tcs;
            PetTowerHost_Login(id);
            GameCoroutineRunner.Delay(8f, () =>
            {
                if (PetTowerHostCallback.LoginWaiters.Remove(id)) tcs.TrySetResult("");
            });
            return tcs.Task;
#else
            return Task.FromResult("");
#endif
        }

        public Task<HuaweiAccountData> LoginHuaweiAccountAsync()
        {
#if HUAWEI_QUICKGAME && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<HuaweiAccountData>();
            string id = NextReqId();
            PetTowerHostCallback.HuaweiWaiters[id] = tcs;
            PetTowerHost_LoginHuawei(id);
            GameCoroutineRunner.Delay(8f, () =>
            {
                if (PetTowerHostCallback.HuaweiWaiters.Remove(id)) tcs.TrySetResult(null);
            });
            return tcs.Task;
#else
            return Task.FromResult<HuaweiAccountData>(null);
#endif
        }

        public Task<HttpResponseData> PostJsonAsync(
            string url,
            string jsonBody,
            Dictionary<string, string> headers,
            int timeoutMs)
        {
            var tcs = new TaskCompletionSource<HttpResponseData>();
            if (!Application.isPlaying)
            {
                tcs.TrySetResult(new HttpResponseData { StatusCode = 0, Error = "NotPlaying" });
                return tcs.Task;
            }
            GameCoroutineRunner.Run(PostJsonRoutine(url, jsonBody, headers, timeoutMs, tcs));
            return tcs.Task;
        }

        private static IEnumerator PostJsonRoutine(
            string url,
            string jsonBody,
            Dictionary<string, string> headers,
            int timeoutMs,
            TaskCompletionSource<HttpResponseData> tcs)
        {
            byte[] bodyRaw = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(jsonBody) ? "{}" : jsonBody);
            using (var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                req.uploadHandler = new UploadHandlerRaw(bodyRaw);
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                if (headers != null)
                {
                    foreach (var kv in headers)
                    {
                        if (string.Equals(kv.Key, "content-type", StringComparison.OrdinalIgnoreCase)) continue;
                        req.SetRequestHeader(kv.Key, kv.Value);
                    }
                }
                req.timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutMs / 1000f));

                yield return req.SendWebRequest();

                var resp = new HttpResponseData
                {
                    StatusCode = (int)req.responseCode,
                    RawText = req.downloadHandler != null ? req.downloadHandler.text : "",
                    Error = req.result == UnityWebRequest.Result.Success ? null : req.error,
                };
                tcs.TrySetResult(resp);
            }
        }

        public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            // 微信开发者工具中激励视频常无回调挂死：直接模拟完播（对齐 src/core/PlatformService.ts:920-927）
            if (IsDevtools) return Task.FromResult(true);
            if (string.IsNullOrEmpty(adUnitId)) return Task.FromResult(false);

            var tcs = new TaskCompletionSource<bool>();
            _wxAdPending[adUnitId] = tcs;
            _wxAdDidShow[adUnitId] = false;
            _wxAdShowWhenLoaded[adUnitId] = true;
            _wxAdRetried[adUnitId] = false;

            void Settle(string u, bool ok)
            {
                _wxAdShowWhenLoaded[u] = false;
                if (_wxAdPending.TryGetValue(u, out var pending))
                {
                    _wxAdPending.Remove(u);
                    _wxAdDidShow.Remove(u);
                    _wxAdRetried.Remove(u);
                    pending.TrySetResult(ok);
                }
            }

            void TriggerShowNow(string u, WeChatWASM.WXRewardedVideoAd inst)
            {
                if (inst == null || !_wxAdPending.ContainsKey(u)) return;
                if (_wxAdDidShow.TryGetValue(u, out bool alreadyShown) && alreadyShown) return;
                _wxAdShowWhenLoaded[u] = false;
                inst.Show(
                    _ =>
                    {
                        _wxAdDidShow[u] = true;
                        _wxAdLoaded[u] = false;
                        _wxAdLoading[u] = false;
                    },
                    err =>
                    {
                        _wxAdLoaded[u] = false;
                        // 仅当未重试过且确实尚未加载时允许单次 Load 兜底，严禁同帧双拉！
                        bool retried = _wxAdRetried.TryGetValue(u, out bool r) && r;
                        if (!retried && (!_wxAdLoading.TryGetValue(u, out bool loading) || !loading))
                        {
                            _wxAdRetried[u] = true;
                            _wxAdLoading[u] = true;
                            _wxAdShowWhenLoaded[u] = true;
                            inst.Load(
                                __ => { _wxAdLoading[u] = false; _wxAdLoaded[u] = true; TriggerShowNow(u, inst); },
                                __ => { _wxAdLoading[u] = false; Settle(u, false); });
                        }
                        else
                        {
                            Settle(u, false);
                        }
                    });
            }

            bool createdFresh = false;
            if (!_wxAds.TryGetValue(adUnitId, out var ad) || ad == null)
            {
                createdFresh = true;
                // 微信 CreateRewardedVideoAd(multiton:true) 创建即会自动发起 1 次拉取，
                // 严禁同帧再盲调 Show()->fail->Load() 导致 1 曝 2 请求（exposure_rate 跌至 28% 的根因！）
                _wxAdLoaded[adUnitId] = false;
                _wxAdLoading[adUnitId] = true;
                ad = WeChatWASM.WX.CreateRewardedVideoAd(new WeChatWASM.WXCreateRewardedVideoAdParam
                {
                    adUnitId = adUnitId,
                    multiton = true,
                });
                string capUnit = adUnitId;
                var capAd = ad;
                ad.OnLoad(_ =>
                {
                    _wxAdLoading[capUnit] = false;
                    _wxAdLoaded[capUnit] = true;
                    if (_wxAdShowWhenLoaded.TryGetValue(capUnit, out bool wantShow) && wantShow)
                    {
                        TriggerShowNow(capUnit, capAd);
                    }
                });
                ad.OnClose(res =>
                {
                    _wxAdLoaded[capUnit] = false;
                    // 微信激励视频关闭后 SDK 底层会自动预载下一条并回调 OnLoad：标记自动拉取中避免紧接点击时手动二次 Load 折损曝光率
                    _wxAdLoading[capUnit] = true;
                    _wxAdCloseAt[capUnit] = Time.realtimeSinceStartup;
                    // 微信旧版基础库 res==null 视为完播（对齐 src/core/PlatformService.ts:1005）
                    bool ended = res == null || res.isEnded;
                    if (!ended) PlatformService.RecordLastAdError(-2, "closed_early");
                    Settle(capUnit, ended);
                });
                ad.OnError(err =>
                {
                    _wxAdLoaded[capUnit] = false;
                    _wxAdLoading[capUnit] = false;
                    int code = err != null ? (int)err.errCode : 0;
                    string msg = err?.errMsg ?? "wx_ad_error";
                    PlatformService.RecordLastAdError(code, msg);
                    Debug.LogWarning($"[Platform] RewardedAd error code={code}: {msg}");
                    // 仅当有待展示请求且尚未拉起时直接优雅结束，避免无谓二次重拉压低曝光率
                    if (_wxAdPending.ContainsKey(capUnit) && (!_wxAdDidShow.TryGetValue(capUnit, out bool shown) || !shown))
                    {
                        Settle(capUnit, false);
                    }
                });
                _wxAds[adUnitId] = ad;
            }

            // 12 秒防挂死看门狗：若未弹起则自动释放锁与静音
            string watchUnit = adUnitId;
            var watchAd = ad;
            GameCoroutineRunner.Delay(12f, () =>
            {
                if (_wxAdPending.ContainsKey(watchUnit) && (!_wxAdDidShow.TryGetValue(watchUnit, out bool shown) || !shown))
                {
                    Debug.LogWarning($"[Platform] RewardedAd show timeout (12s) placement={placementId}");
                    PlatformService.RecordLastAdError(-3, "show_timeout");
                    _wxAdLoading[watchUnit] = false;
                    Settle(watchUnit, false);
                }
            });

            if (createdFresh)
            {
                // 等待新建实例自动触发的首拉 OnLoad 即可直接 Show（1 请求 = 1 曝光）；仅若 4.5s 未收到 OnLoad 再触发单次兜底 Load
                GameCoroutineRunner.Delay(4.5f, () =>
                {
                    if (_wxAdPending.ContainsKey(watchUnit)
                        && (!_wxAdDidShow.TryGetValue(watchUnit, out bool shown) || !shown)
                        && (!_wxAdLoaded.TryGetValue(watchUnit, out bool ready) || !ready)
                        && (!_wxAdRetried.TryGetValue(watchUnit, out bool retried) || !retried))
                    {
                        _wxAdRetried[watchUnit] = true;
                        _wxAdLoading[watchUnit] = true;
                        watchAd.Load(
                            _ => { _wxAdLoading[watchUnit] = false; _wxAdLoaded[watchUnit] = true; TriggerShowNow(watchUnit, watchAd); },
                            _ => { _wxAdLoading[watchUnit] = false; Settle(watchUnit, false); });
                    }
                });
            }
            else if (_wxAdLoaded.TryGetValue(watchUnit, out bool isLoaded) && isLoaded)
            {
                TriggerShowNow(watchUnit, watchAd);
            }
            else if (_wxAdLoading.TryGetValue(watchUnit, out bool isLoading) && isLoading)
            {
                // 已有在途请求（含刚关闭后微信底层自动预载）：静待 OnLoad 回调直接 Show；仅若超 3.5s 仍未回调再单次兜底 Load
                float closeAt = _wxAdCloseAt.TryGetValue(watchUnit, out float cat) ? cat : -99f;
                float elapsedSinceClose = Time.realtimeSinceStartup - closeAt;
                if (elapsedSinceClose > 6f)
                {
                    _wxAdRetried[watchUnit] = true;
                    watchAd.Load(
                        _ => { _wxAdLoading[watchUnit] = false; _wxAdLoaded[watchUnit] = true; TriggerShowNow(watchUnit, watchAd); },
                        _ => { _wxAdLoading[watchUnit] = false; Settle(watchUnit, false); });
                }
                else
                {
                    GameCoroutineRunner.Delay(3.5f, () =>
                    {
                        if (_wxAdPending.ContainsKey(watchUnit)
                            && (!_wxAdDidShow.TryGetValue(watchUnit, out bool shown) || !shown)
                            && (!_wxAdLoaded.TryGetValue(watchUnit, out bool ready) || !ready)
                            && (!_wxAdRetried.TryGetValue(watchUnit, out bool retried) || !retried))
                        {
                            _wxAdRetried[watchUnit] = true;
                            _wxAdLoading[watchUnit] = true;
                            watchAd.Load(
                                _ => { _wxAdLoading[watchUnit] = false; _wxAdLoaded[watchUnit] = true; TriggerShowNow(watchUnit, watchAd); },
                                _ => { _wxAdLoading[watchUnit] = false; Settle(watchUnit, false); });
                        }
                    });
                }
            }
            else
            {
                _wxAdLoading[watchUnit] = true;
                watchAd.Load(
                    _ => { _wxAdLoading[watchUnit] = false; _wxAdLoaded[watchUnit] = true; TriggerShowNow(watchUnit, watchAd); },
                    _ => { _wxAdLoading[watchUnit] = false; Settle(watchUnit, false); });
            }
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(adUnitId)) return Task.FromResult(false);
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<bool>();
            string id = NextReqId();
            PetTowerHostCallback.BoolWaiters[id] = tcs;
            PetTowerHost_ShowRewardedAd(id, adUnitId);
            GameCoroutineRunner.Delay(65f, () =>
            {
                if (PetTowerHostCallback.BoolWaiters.Remove(id)) tcs.TrySetResult(false);
            });
            return tcs.Task;
#else
            return Task.FromResult(IsDevtools);
#endif
        }

        public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (IsDevtools || string.IsNullOrEmpty(adUnitId)) return Task.FromResult(false);
            var tcs = new TaskCompletionSource<bool>();
            _wxInterstitialPending = tcs;
            _wxInterstitialShowWhenLoaded = true;

            void SettleInterstitial(bool ok)
            {
                _wxInterstitialShowWhenLoaded = false;
                var pending = _wxInterstitialPending;
                if (pending == tcs) _wxInterstitialPending = null;
                tcs.TrySetResult(ok);
            }

            void TriggerInterstitialShow()
            {
                if (_wxInterstitial == null || _wxInterstitialPending != tcs) return;
                _wxInterstitialShowWhenLoaded = false;
                _wxInterstitial.Show(
                    _ => { _wxInterstitialLoaded = false; _wxInterstitialLoading = false; },
                    _ =>
                    {
                        _wxInterstitialLoaded = false;
                        // 复用实例 Show 失败时才单次兜底 Load，严禁创建即并发 Load 导致 2x 双拉！
                        if (!_wxInterstitialLoading)
                        {
                            _wxInterstitialLoading = true;
                            _wxInterstitial.Load(
                                __ =>
                                {
                                    _wxInterstitialLoading = false;
                                    _wxInterstitialLoaded = true;
                                    _wxInterstitial?.Show(___ => { _wxInterstitialLoaded = false; }, ___ => SettleInterstitial(false));
                                },
                                __ => { _wxInterstitialLoading = false; SettleInterstitial(false); });
                        }
                        else
                        {
                            SettleInterstitial(false);
                        }
                    });
            }

            try
            {
                bool createdFresh = false;
                if (_wxInterstitial == null || !string.Equals(_wxInterstitialUnitId, adUnitId, StringComparison.Ordinal))
                {
                    if (_wxInterstitial != null) { try { _wxInterstitial.Destroy(); } catch { } _wxInterstitial = null; }
                    createdFresh = true;
                    _wxInterstitialUnitId = adUnitId;
                    _wxInterstitialLoaded = false;
                    _wxInterstitialLoading = true;
                    // 微信 CreateInterstitialAd 创建即会自动发起 1 次拉取，单例复用 + 等 OnLoad 直显，杜绝每次重建双拉折损曝光率
                    _wxInterstitial = WeChatWASM.WX.CreateInterstitialAd(new WeChatWASM.WXCreateInterstitialAdParam { adUnitId = adUnitId });
                    _wxInterstitial.OnLoad(_ =>
                    {
                        _wxInterstitialLoading = false;
                        _wxInterstitialLoaded = true;
                        if (_wxInterstitialShowWhenLoaded && _wxInterstitialPending != null)
                        {
                            TriggerInterstitialShow();
                        }
                    });
                    _wxInterstitial.OnClose(() =>
                    {
                        _wxInterstitialLoaded = false;
                        _wxInterstitialLoading = false;
                        var p = _wxInterstitialPending;
                        _wxInterstitialShowWhenLoaded = false;
                        _wxInterstitialPending = null;
                        p?.TrySetResult(true);
                    });
                    _wxInterstitial.OnError(_ =>
                    {
                        _wxInterstitialLoaded = false;
                        _wxInterstitialLoading = false;
                        var p = _wxInterstitialPending;
                        _wxInterstitialShowWhenLoaded = false;
                        _wxInterstitialPending = null;
                        p?.TrySetResult(false);
                    });
                }

                if (createdFresh)
                {
                    // 静待微信创建自带的首拉 OnLoad 直接展示，不并发调用 Load()
                }
                else if (_wxInterstitialLoaded)
                {
                    TriggerInterstitialShow();
                }
                else if (!_wxInterstitialLoading)
                {
                    TriggerInterstitialShow();
                }
                GameCoroutineRunner.Delay(8f, () => SettleInterstitial(false));
            }
            catch { SettleInterstitial(false); }
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            if (string.IsNullOrEmpty(adUnitId)) return Task.FromResult(false);
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<bool>();
            string id = NextReqId();
            PetTowerHostCallback.BoolWaiters[id] = tcs;
            PetTowerHost_ShowInterstitialAd(id, adUnitId);
            GameCoroutineRunner.Delay(8f, () =>
            {
                if (PetTowerHostCallback.BoolWaiters.Remove(id)) tcs.TrySetResult(false);
            });
            return tcs.Task;
#else
            return Task.FromResult(false);
#endif
        }

        public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds)
        {
            if (tmplIds == null || tmplIds.Length == 0) return Task.FromResult(false);
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            var tcs = new TaskCompletionSource<bool>();
            try
            {
                WeChatWASM.WX.RequestSubscribeMessage(new WeChatWASM.RequestSubscribeMessageOption
                {
                    tmplIds = tmplIds,
                    success = res =>
                    {
                        bool accepted = false;
                        if (res != null)
                        {
                            for (int i = 0; i < tmplIds.Length; i++)
                            {
                                if (res.TryGetValue(tmplIds[i], out object v) && string.Equals(v?.ToString(), "accept", StringComparison.OrdinalIgnoreCase))
                                {
                                    accepted = true;
                                    break;
                                }
                            }
                        }
                        tcs.TrySetResult(accepted);
                    },
                    fail = _ => tcs.TrySetResult(false),
                });
            }
            catch { tcs.TrySetResult(false); }
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<bool>();
            string id = NextReqId();
            PetTowerHostCallback.BoolWaiters[id] = tcs;
            PetTowerHost_RequestSubscribe(id, JsonConvert.SerializeObject(tmplIds));
            GameCoroutineRunner.Delay(10f, () =>
            {
                if (PetTowerHostCallback.BoolWaiters.Remove(id)) tcs.TrySetResult(false);
            });
            return tcs.Task;
#else
            return Task.FromResult(false);
#endif
        }

        public DeviceInfoData GetDeviceInfo()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try
            {
                var info = WeChatWASM.WX.GetSystemInfoSync();
                if (info != null)
                {
                    return new DeviceInfoData
                    {
                        Brand = info.brand ?? "",
                        Model = info.model ?? "",
                        System = info.system ?? "",
                        SdkVersion = info.SDKVersion ?? "",
                        ScreenWidth = (int)info.screenWidth,
                        ScreenHeight = (int)info.screenHeight,
                        Network = Application.internetReachability == NetworkReachability.ReachableViaLocalAreaNetwork ? "wifi" : "cellular",
                    };
                }
            }
            catch { /* fallback */ }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string raw = PetTowerHost_GetDeviceInfoJson();
                if (!string.IsNullOrEmpty(raw))
                {
                    var jo = JObject.Parse(raw);
                    return new DeviceInfoData
                    {
                        Brand = jo["brand"]?.Value<string>() ?? "",
                        Model = jo["model"]?.Value<string>() ?? "",
                        System = jo["system"]?.Value<string>() ?? "",
                        SdkVersion = jo["sdkVersion"]?.Value<string>() ?? "",
                        ScreenWidth = jo["screenWidth"]?.Value<int>() ?? Screen.width,
                        ScreenHeight = jo["screenHeight"]?.Value<int>() ?? Screen.height,
                        Network = Application.internetReachability == NetworkReachability.ReachableViaLocalAreaNetwork ? "wifi" : "cellular",
                    };
                }
            }
            catch { /* fallback */ }
#endif
            return new DeviceInfoData
            {
                Brand = SystemInfo.deviceModel ?? "",
                Model = SystemInfo.deviceName ?? "",
                System = SystemInfo.operatingSystem ?? "",
                SdkVersion = Application.unityVersion ?? "",
                ScreenWidth = Screen.width,
                ScreenHeight = Screen.height,
                Network = Application.internetReachability == NetworkReachability.ReachableViaLocalAreaNetwork
                    ? "wifi"
                    : (Application.internetReachability == NetworkReachability.ReachableViaCarrierDataNetwork ? "cellular" : "unknown"),
            };
        }

        public string GetClientFingerprint()
        {
            var dev = GetDeviceInfo();
            string raw = $"{PlatformService.ToAnalyticsPlatformName(Platform)}|{dev.Brand}|{dev.Model}|{dev.System}";
            return raw.Length > 160 ? raw.Substring(0, 160) : raw;
        }

        public void InitHostSdk() => _ = InitHostSdkAsync();

        public Task InitHostSdkAsync()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            if (_wxSdkInited) return Task.CompletedTask;
            var tcs = new TaskCompletionSource<bool>();
            try
            {
                WeChatWASM.WX.InitSDK(code =>
                {
                    _wxSdkInited = true;
                    Debug.Log($"[Platform] WX.InitSDK done code={code}");
                    try
                    {
                        var menu = WeChatWASM.WX.GetMenuButtonBoundingClientRect();
                        if (menu != null && menu.bottom > 0)
                        {
                            var info = WeChatWASM.WX.GetWindowInfo();
                            float dpr = info != null && info.pixelRatio > 0 ? (float)info.pixelRatio : 1f;
                            PortraitViewport.SetHostCapsuleBottomPx((float)menu.bottom * dpr + 8f);
                        }
                    }
                    catch (Exception ex) { Debug.LogWarning($"[Platform] WX safe area read skipped: {ex.Message}"); }

                    try
                    {
                        WeChatWASM.WX.GetWXFont(null, f =>
                        {
                            if (f != null) AssetLoader.SetWxFallbackFont(f);
                        });
                    }
                    catch { /* ignore */ }

                    try
                    {
                        WeChatWASM.WX.OnError(err =>
                        {
                            Backend.AnalyticsService.Instance.TrackAppError(err?.message ?? "wx_js_error", "wx_onerror", "");
                        });
                    }
                    catch { /* ignore */ }

                    try
                    {
                        var upd = WeChatWASM.WX.GetUpdateManager();
                        if (upd != null)
                        {
                            upd.OnUpdateReady(_ =>
                            {
                                WeChatWASM.WX.ShowModal(new WeChatWASM.ShowModalOption
                                {
                                    title = "版本更新提示",
                                    content = "新版本已准备好，是否立即重启体验？",
                                    confirmText = "立即重启",
                                    cancelText = "稍后",
                                    showCancel = true,
                                    success = r => { if (r != null && r.confirm) upd.ApplyUpdate(); },
                                });
                            });
                        }
                    }
                    catch { /* ignore */ }

                    tcs.TrySetResult(true);
                });
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Platform] WX.InitSDK threw: {ex.Message}");
                tcs.TrySetResult(true);
                return tcs.Task;
            }
            GameCoroutineRunner.Delay(3f, () =>
            {
                if (tcs.TrySetResult(true))
                {
                    Debug.LogWarning("[Platform] WX.InitSDK timeout (3s), continuing boot");
                }
            });
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            try
            {
                PetTowerHost_Init();
                int capsulePx = PetTowerHost_GetCapsuleBottomPx();
                if (capsulePx > 0) PortraitViewport.SetHostCapsuleBottomPx(capsulePx);
            }
            catch { /* ignore */ }
            return Task.CompletedTask;
#else
            Debug.Log($"[Platform] Host SDK ready platform={Platform} backendCode={PlatformService.BackendPlatformCode}");
            return Task.CompletedTask;
#endif
        }

        public void ConfigureShare(string title, string timelineTitle, string imagePath, string query)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            _shareTimelineTitle = string.IsNullOrEmpty(timelineTitle) ? (title ?? "") : timelineTitle;
            _shareTimelineImg = imagePath ?? "";
            _shareTimelineQuery = query ?? "";
            try
            {
                WeChatWASM.WX.ShowShareMenu(new WeChatWASM.ShowShareMenuOption
                {
                    withShareTicket = true,
                    menus = new[] { "shareAppMessage", "shareTimeline" },
                });
                WeChatWASM.WX.OnShareAppMessage(new WeChatWASM.WXShareAppMessageParam
                {
                    title = title ?? "",
                    imageUrl = imagePath ?? "",
                    query = query ?? "",
                });
                WeChatWASM.WX.OnShareTimeline(cb =>
                {
                    cb?.Invoke(new WeChatWASM.OnShareTimelineListenerResult
                    {
                        title = _shareTimelineTitle,
                        imageUrl = _shareTimelineImg,
                        query = _shareTimelineQuery,
                    });
                });
            }
            catch (Exception ex) { Debug.LogWarning($"[Platform] ConfigureShare failed: {ex.Message}"); }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_ConfigureShare(title ?? "", imagePath ?? "", query ?? ""); } catch { /* ignore */ }
#endif
        }

        public void ShareAppMessage(string title, string imagePath, string query)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try
            {
                WeChatWASM.WX.ShareAppMessage(new WeChatWASM.ShareAppMessageOption
                {
                    title = title ?? "",
                    imageUrl = imagePath ?? "",
                    query = query ?? "",
                });
            }
            catch (Exception ex) { Debug.LogWarning($"[Platform] ShareAppMessage failed: {ex.Message}"); }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_Share(title ?? "", imagePath ?? "", query ?? ""); } catch { /* ignore */ }
#else
            Debug.Log($"[Platform] ShareAppMessage title={title} image={imagePath} query={query}");
#endif
        }

        public void VibrateShort(string type)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try { WeChatWASM.WX.VibrateShort(new WeChatWASM.VibrateShortOption { type = string.IsNullOrEmpty(type) ? "light" : type }); }
            catch { /* ignore */ }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_Vibrate(string.IsNullOrEmpty(type) ? "light" : type); } catch { /* ignore */ }
#endif
        }

        public void VibrateLong()
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            try { WeChatWASM.WX.VibrateLong(new WeChatWASM.VibrateLongOption()); } catch { /* ignore */ }
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_Vibrate("long"); } catch { /* ignore */ }
#endif
        }

        public bool IsSidebarSupported()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { return PetTowerHost_IsSidebarSupported() != 0; } catch { return false; }
#else
            return false;
#endif
        }

        public bool IsLaunchedFromSidebar()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { return PetTowerHost_IsFromSidebar() != 0; } catch { return false; }
#else
            return false;
#endif
        }

        public void NavigateToSidebar(Action onOk, Action<string> onFail)
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            string id = NextReqId();
            PetTowerHostCallback.ActionWaiters[id] = (onOk, onFail);
            PetTowerHost_NavigateToSidebar(id);
#else
            onFail?.Invoke("unsupported");
#endif
        }

        public bool IsDesktopShortcutAvailable()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { return PetTowerHost_IsShortcutAvailable() != 0; } catch { return false; }
#else
            return false;
#endif
        }

        public bool IsDesktopShortcutAdded()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { return PetTowerHost_IsShortcutAdded() != 0; } catch { return false; }
#else
            return false;
#endif
        }

        public void AddDesktopShortcut(Action onOk, Action<string> onFail)
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            string id = NextReqId();
            PetTowerHostCallback.ActionWaiters[id] = (onOk, onFail);
            PetTowerHost_AddShortcut(id);
#else
            onFail?.Invoke("unsupported");
#endif
        }

        public bool IsRecorderSupported()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { return PetTowerHost_IsRecorderSupported() != 0; } catch { return false; }
#else
            return false;
#endif
        }

        public HostRecorderState GetRecorderState()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string raw = PetTowerHost_RecorderGetStateJson();
                if (!string.IsNullOrEmpty(raw))
                {
                    var jo = JObject.Parse(raw);
                    return new HostRecorderState
                    {
                        Supported = jo["supported"]?.Value<bool>() == true,
                        Recording = jo["recording"]?.Value<bool>() == true,
                        HasVideo = jo["hasVideo"]?.Value<bool>() == true,
                        DurationSec = jo["durationSec"]?.Value<int>() ?? 0,
                    };
                }
            }
            catch { /* ignore */ }
#endif
            return new HostRecorderState();
        }

        public void StartVideoRecording(int maxDurationSec = 120)
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            try { PetTowerHost_RecorderStart(Mathf.Clamp(maxDurationSec, 15, 300)); } catch { /* ignore */ }
#endif
        }

        public void StopVideoRecording()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_RecorderStop(); } catch { /* ignore */ }
#endif
        }

        public void RecordVideoHighlightClip()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_RecorderRecordClip(); } catch { /* ignore */ }
#endif
        }

        public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail)
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            string id = NextReqId();
            PetTowerHostCallback.ActionWaiters[id] = (onOk, onFail);
            string topicsJson = topics != null && topics.Length > 0
                ? JsonConvert.SerializeObject(topics)
                : "[\"灵宠消消塔\",\"消除小游戏\",\"抖音小游戏\"]";
            PetTowerHost_ShareRecordedVideo(id, title ?? "灵宠消消塔 · 精彩高连击战报！", topicsJson);
#else
            onFail?.Invoke("unsupported");
#endif
        }

        public Task<HostProfileData> FetchHostProfileAsync() => FetchHostProfileInternalAsync(interactive: false);

        public Task<HostProfileData> RequestHostProfileInteractiveAsync() => FetchHostProfileInternalAsync(interactive: true);

        private Task<HostProfileData> FetchHostProfileInternalAsync(bool interactive)
        {
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR
            var tcs = new TaskCompletionSource<HostProfileData>();
            try
            {
                WeChatWASM.WX.GetSetting(new WeChatWASM.GetSettingOption
                {
                    success = s =>
                    {
                        bool authed = s?.authSetting != null
                            && s.authSetting.TryGetValue("scope.userInfo", out bool v) && v;
                        if (!authed) { tcs.TrySetResult(null); return; }
                        WeChatWASM.WX.GetUserInfo(new WeChatWASM.GetUserInfoOption
                        {
                            lang = "zh_CN",
                            withCredentials = false,
                            success = info =>
                            {
                                string n = (info?.userInfo?.nickName ?? "").Trim();
                                string a = info?.userInfo?.avatarUrl ?? "";
                                if (n == "微信用户") n = "";
                                if (string.IsNullOrEmpty(n) && string.IsNullOrEmpty(a)) tcs.TrySetResult(null);
                                else tcs.TrySetResult(new HostProfileData { Name = n, AvatarUrl = a });
                            },
                            fail = _ => tcs.TrySetResult(null),
                        });
                    },
                    fail = _ => tcs.TrySetResult(null),
                });
            }
            catch { tcs.TrySetResult(null); }
            return tcs.Task;
#elif (DOUYIN_MINIGAME || KUAISHOU_MINIGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            var tcs = new TaskCompletionSource<HostProfileData>();
            string id = NextReqId();
            PetTowerHostCallback.ProfileWaiters[id] = tcs;
            PetTowerHost_FetchUserProfile(id, interactive ? 1 : 0);
            GameCoroutineRunner.Delay(8f, () =>
            {
                if (PetTowerHostCallback.ProfileWaiters.Remove(id)) tcs.TrySetResult(null);
            });
            return tcs.Task;
#else
            return Task.FromResult<HostProfileData>(null);
#endif
        }

        public INativeOverlayHandle BindUserInfoButton(float screenX, float screenY, float screenW, float screenH, Action<HostProfileData> onAuthorized)
        {
            var driver = WxPlatformBridge.Driver;
            if (driver == null || !driver.IsWeChatRuntime) return null;
            return driver.CreateUserInfoButton(
                new Rect(screenX, screenY, screenW, screenH),
                (nick, avatar) => onAuthorized?.Invoke(new HostProfileData { Name = nick ?? "", AvatarUrl = avatar ?? "" }));
        }

        public void ReportDouyinImRank(int floor)
        {
#if DOUYIN_MINIGAME && UNITY_WEBGL && !UNITY_EDITOR
            if (floor > 0 && !IsHarmonyOS)
            {
                try { PetTowerHost_ReportImRank(floor); } catch { /* ignore */ }
            }
#endif
        }

        public void CopyToClipboard(string text, Action onDone = null, Action onFail = null)
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            PetTowerHostCallback.EnsureCreated();
            string id = NextReqId();
            PetTowerHostCallback.ActionWaiters[id] = (onDone, _ => onFail?.Invoke());
            PetTowerHost_CopyToClipboard(id, text ?? "");
#else
            WxClipboard.Copy(text, onDone, onFail);
#endif
        }

        public void NavigateToMiniProgram(string appId, string path, Action<bool, string> onDone = null)
        {
            if (string.IsNullOrEmpty(appId))
            {
                onDone?.Invoke(false, "empty_appid");
                return;
            }
#if UNITY_WEIXINMINIGAME && WECHAT_WASM_SDK && !UNITY_EDITOR && !DOUYIN_MINIGAME && !KUAISHOU_MINIGAME && !TAPTAP_MINIGAME && !HUAWEI_QUICKGAME
            try
            {
                WeChatWASM.WX.NavigateToMiniProgram(new WeChatWASM.NavigateToMiniProgramOption
                {
                    appId = appId,
                    path = path ?? "",
                    envVersion = "release",
                    success = _ => onDone?.Invoke(true, "ok"),
                    fail = err =>
                    {
                        string msg = err != null ? (err.errMsg ?? "fail") : "fail";
                        Debug.LogWarning($"[Platform] WX.NavigateToMiniProgram fail: {msg}");
                        onDone?.Invoke(false, msg);
                    },
                });
                return;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Platform] WX.NavigateToMiniProgram threw: {ex.Message}");
                onDone?.Invoke(false, ex.Message);
                return;
            }
#else
            Debug.Log($"[Platform] NavigateToMiniProgram preview appId={appId} path={path}");
            onDone?.Invoke(false, "editor_preview");
#endif
        }

        public string GetNonWeChatEnvVersion()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                return PetTowerHost_GetEnvVersion() ?? "";
            }
            catch
            {
                return "";
            }
#else
            return "";
#endif
        }

        public bool TryGetNonWeChatLaunchOptions(out PublishLaunchOptions options)
        {
            options = null;
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try
            {
                string json = PetTowerHost_GetLaunchOptionsJson();
                return PlatformService.TryParseLaunchOptionsJson(json, out options);
            }
            catch
            {
                return false;
            }
#else
            return false;
#endif
        }

        public void HideLoadingPage()
        {
#if (DOUYIN_MINIGAME || KUAISHOU_MINIGAME || TAPTAP_MINIGAME || HUAWEI_QUICKGAME) && UNITY_WEBGL && !UNITY_EDITOR
            try { PetTowerHost_HideLoadingPage(); } catch { /* ignore */ }
#else
            WxLoadingPage.Hide();
#endif
        }
    }
}
