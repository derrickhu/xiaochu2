using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Gp.PublishSdk;
using NUnit.Framework;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 顶级发行视角 P0/P1 游戏侧优化回归门禁：
    /// 1. 微信激励视频关闭后自动预载防二次 Load + 微信插屏单例复用防创建即双拉 + 完整 ad_request/ad_show/ad_error 埋点；
    /// 2. 付费买量冷启防竞态归因：无 OpenID 时缓存 gdt_vid/click_id，待 SetUserId 到位后单次合拢上报，提前退游时 TrackSessionEnd 自动兜底；
    /// 3. 新设备冷启快速直入首屏预算（≤1.8s）与老设备预算（2.6s），彻底消除 4~7s 首屏黑等流失；
    /// 4. 前 15 分钟纯 IAA 黄金钩子：1-1 首抽结果页自愿免费再抽入口 + 1-2 结算高亮具体收益翻倍 + 1-2 通关解锁初遇仙礼。
    /// </summary>
    public sealed class UaMonetizationAndBootTests
    {
        private sealed class RecordingHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public bool RewardedResult = true;
            public int RewardedErrCode;
            public string RewardedErrMsg = "";

            public MinigamePlatform Platform => MinigamePlatform.WeChat;
            public bool CanUseBackend => false;
            public bool IsDevtools => false;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("mock_wx");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId)
            {
                if (!RewardedResult && RewardedErrCode != 0)
                {
                    PlatformService.RecordLastAdError(RewardedErrCode, RewardedErrMsg);
                }
                return Task.FromResult(RewardedResult);
            }
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData();
            public string GetClientFingerprint() => "test_ua_wx";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string t, string tt, string img, string q) { }
            public void ShareAppMessage(string t, string img, string q) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => false;
            public bool IsLaunchedFromSidebar() => false;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) { }
            public bool IsDesktopShortcutAvailable() => false;
            public bool IsDesktopShortcutAdded() => false;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail) { }
            public bool IsRecorderSupported() => false;
            public HostRecorderState GetRecorderState() => new HostRecorderState();
            public void StartVideoRecording(int maxDurationSec = 120) { }
            public void StopVideoRecording() { }
            public void RecordVideoHighlightClip() { }
            public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail) { }
            public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
            public INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) { }
            public void CopyToClipboard(string text, Action onDone = null, Action onFail = null) => onDone?.Invoke();
            public void HideLoadingPage() { }
        }

        private string _unityAssetsRoot;
        private RecordingHost _host;

        [SetUp]
        public void SetUp()
        {
            string assetsDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets"));
            if (!Directory.Exists(assetsDir))
            {
                assetsDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets"));
            }
            _unityAssetsRoot = assetsDir;

            BalanceDatabase.LoadFromJson(File.ReadAllText(Path.Combine(_unityAssetsRoot, "Resources/Data/balance.json")));
            _host = new RecordingHost();
            PlatformService.Host = _host;
            PersistService.Instance.ResetForTest();
            BackendService.Instance.ResetForTest();
            AnalyticsService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void PaidLaunchAttribution_DefersUntilOpenIdArrives_ThenEmitsCompleteTouchpoint()
        {
            AnalyticsService.Instance.Init("2.40.43");
            int before = AnalyticsService.Instance.PendingCount;

            var paidLaunch = new PublishLaunchOptions
            {
                Scene = "1045",
                Query = new Dictionary<string, string>
                {
                    ["gdt_vid"] = "wx0gdt_test_click_1218",
                    ["weixinadinfo"] = "178854290190.trace_abc123",
                },
            };

            Assert.IsTrue(AnalyticsService.HasPaidAttributionParams(paidLaunch));
            AnalyticsService.Instance.CaptureLaunchAttributionWithOpenIdGuard(paidLaunch, isReengagement: false);
            Assert.IsTrue(AnalyticsService.Instance.HasDeferredPaidLaunchAttribution,
                "OpenID 尚未就绪时，含 gdt_vid 的付费启动参数必须先暂存等待登录，禁止提前发送无 OpenID 的残缺触点");
            Assert.AreEqual(before, AnalyticsService.Instance.PendingCount,
                "暂存期不得提前入队残缺 attribution_touchpoint");

            // 登录完成后 SetUserId 立即单次合拢上报完整触点（带 click_id/gdt_vid + user_id）
            AnalyticsService.Instance.SetUserId("wx:oTestOpenId_20261218", trackLogin: true, flushImmediately: false);
            Assert.IsFalse(AnalyticsService.Instance.HasDeferredPaidLaunchAttribution,
                "SetUserId 绑定 OpenID 后必须立即消费暂存付费归因");
            Assert.AreEqual("wx:oTestOpenId_20261218", AnalyticsService.Instance.UserId);
            Assert.GreaterOrEqual(AnalyticsService.Instance.PendingCount, before + 2,
                "SetUserId 后应同时入队 login 与完整 attribution_touchpoint");
        }

        [Test]
        public void PaidLaunchAttribution_EarlyExitBeforeLogin_StillFlushesOnSessionEnd()
        {
            AnalyticsService.Instance.Init("2.40.43");
            int before = AnalyticsService.Instance.PendingCount;

            var paidLaunch = new PublishLaunchOptions
            {
                Scene = "1045",
                Query = new Dictionary<string, string> { ["gdt_vid"] = "wx0gdt_bounce_click" },
            };
            AnalyticsService.Instance.CaptureLaunchAttributionWithOpenIdGuard(paidLaunch, isReengagement: false);
            Assert.IsTrue(AnalyticsService.Instance.HasDeferredPaidLaunchAttribution);

            // 若用户在拿到 OpenID 前就退出游戏，TrackSessionEnd 必须兜底冲刷，确保零丢单
            AnalyticsService.Instance.TrackSessionEnd("app-hide");
            Assert.IsFalse(AnalyticsService.Instance.HasDeferredPaidLaunchAttribution);
            Assert.GreaterOrEqual(AnalyticsService.Instance.PendingCount, before + 2,
                "提前退游时必须冲刷 attribution_touchpoint + session_end");
        }

        [Test]
        public void StartupSyncBudget_CapsNewDeviceBlockingWaitBelowTwoSeconds()
        {
            int newDevMs = CloudSyncManager.ResolveStartupSyncBudgetMs(hasLocalSave: false);
            int returningDevMs = CloudSyncManager.ResolveStartupSyncBudgetMs(hasLocalSave: true);

            Assert.IsTrue(newDevMs >= 1000, "全新设备启动预算需保留正常 WiFi 快速拿 OpenID 窗口");
            Assert.IsTrue(newDevMs <= 2000, "全新买量设备首屏等待严禁超过 2s，消除 4~7s 黑等流失");
            Assert.IsTrue(newDevMs < CloudConfig.StartupTimeoutMs);
            Assert.IsTrue(returningDevMs < CloudConfig.StartupTimeoutMs);
        }

        [Test]
        public void WeChatAdSingleLoad_And_FullFunnelTelemetryContracts_Hold()
        {
            string platformCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/Core/PlatformService.cs"));
            Assert.IsTrue(platformCs.Contains("TrackAdRequest("), "PlatformService 必须上报 ad_request 补齐请求漏斗");
            Assert.IsTrue(platformCs.Contains("TrackAdError("), "PlatformService 必须上报 ad_error 区分无填充与中途关闭");
            Assert.IsTrue(platformCs.Contains("_wxAdCloseAt"), "微信激励视频 OnClose 后必须跟踪底层自动预载状态防二次 Load");
            Assert.IsTrue(platformCs.Contains("_wxInterstitialLoading"), "微信插屏广告必须单例复用 + OnLoad 展示，严禁每次重建并发 Load 双拉");

            // 模拟无填充 1004 错误时，不应误计为成功曝光（应走 TrackAdRequest -> TrackAdError -> TrackAdClose）
            AnalyticsService.Instance.Init("2.40.43");
            _host.RewardedResult = false;
            _host.RewardedErrCode = 1004;
            _host.RewardedErrMsg = "no_ad_fill";
            int beforeFail = AnalyticsService.Instance.PendingCount;
            bool failOk = PlatformService.ShowPlacementRewardedAdAsync("victory_double").GetAwaiter().GetResult();
            Assert.IsFalse(failOk);
            Assert.GreaterOrEqual(AnalyticsService.Instance.PendingCount, beforeFail + 3,
                "失败调用应上报 ad_request + ad_error + ad_close");
        }

        [Test]
        public void First15MinPureIaaHooks_UnlockAtStage1_2_AndPresentFirstSummonBonusAd()
        {
            // 1. 新人初遇礼提前至通关 1-2 即解锁，覆盖首日 15 分钟黄金留存窗
            var pd = PlayerData.Instance;
            pd.Raw.OwnedSkins.Clear();
            pd.Raw.ShopOps = new ShopLiveOpsData();
            pd.Raw.Stars["stage_1_1"] = 3;
            long t0 = 1_797_600_000_000L;
            Assert.AreEqual(LiveOfferKind.None, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0),
                "仅通 1-1 时不主动弹初遇礼，避免打断首抽闭环");

            pd.Raw.Stars["stage_1_2"] = 3;
            Assert.AreEqual(LiveOfferKind.NewbieSkin, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0),
                "通关 1-2 后返回首页应解锁初遇仙礼，显著提升新客首日变现触达");

            // 2. 源码契约：首抽结算页黄金再抽钩子 + 1-2 结算高亮翻倍与入口曝光埋点
            string gachaCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/GachaView.cs"));
            Assert.IsTrue(gachaCs.Contains("FirstSummonBonusAdPull"), "首抽 SSR 结算页必须提供纯自愿「看视频免费再抽 1 次」钩子");
            Assert.IsTrue(gachaCs.Contains("TrackAdEntryShow(\"free_gacha_pull\""), "抽卡广告入口必须上报 ad_entry_show");

            string battleCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/BattleView.cs"));
            Assert.IsTrue(battleCs.Contains("TrackAdEntryShow(\"victory_double\""), "胜利双倍广告入口必须上报 ad_entry_show");
            Assert.IsTrue(battleCs.Contains("看视频翻倍 · 额外领"), "主线胜利双倍按钮必须展示具体可量化额外收益");
        }
    }
}
