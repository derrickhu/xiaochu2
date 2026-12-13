using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Gp.PublishSdk;
using NUnit.Framework;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;

namespace PetTower.Tests
{
    public sealed class MatrixCrossPromoTests
    {
        private sealed class MatrixMockHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public MinigamePlatform SimulatedPlatform = MinigamePlatform.WeChat;
            public readonly List<string> ClipboardHistory = new List<string>();
            public readonly List<(string Url, string Body)> PostedRequests = new List<(string, string)>();

            public MinigamePlatform Platform => SimulatedPlatform;
            public bool CanUseBackend => true;
            public bool IsDevtools => false;
            public bool IsMinigame => SimulatedPlatform != MinigamePlatform.Unknown;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("wx_mock_code");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
            {
                PostedRequests.Add((url, jsonBody));
                return Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true}" });
            }
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData { Brand = "Apple", Model = "iPhone", System = "iOS 17", ScreenWidth = 1080, ScreenHeight = 1920 };
            public string GetClientFingerprint() => "wechat|Apple|iPhone|iOS 17";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string t, string tt, string img, string q) { }
            public void ShareAppMessage(string t, string img, string q) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => false;
            public bool IsLaunchedFromSidebar() => false;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) => onFail?.Invoke("unsupported");
            public bool IsDesktopShortcutAvailable() => false;
            public bool IsDesktopShortcutAdded() => false;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail) => onFail?.Invoke("unsupported");
            public bool IsRecorderSupported() => false;
            public HostRecorderState GetRecorderState() => new HostRecorderState();
            public void StartVideoRecording(int maxDurationSec = 120) { }
            public void StopVideoRecording() { }
            public void RecordVideoHighlightClip() { }
            public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail) => onFail?.Invoke("unsupported");
            public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
            public INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) { }
            public void CopyToClipboard(string text, Action onDone = null, Action onFail = null)
            {
                ClipboardHistory.Add(text ?? "");
                onDone?.Invoke();
            }
            public void HideLoadingPage() { }
        }

        private MatrixMockHost _host;

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            _host = new MatrixMockHost();
            PlatformService.Host = _host;
            PlatformService.NavigateToMiniProgramOverride = null;
            PersistService.Instance.ResetForTest();
            BackendService.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            AnalyticsService.Instance.ResetForTest();
            MatrixCrossPromoService.ResetForTest();
        }

        [Test]
        public void Endpoint_TargetsPetTowerMatrixRulesApi()
        {
            Assert.AreEqual(
                "https://rosa-env-d7grf78r5dbd37323.service.tcloudbase.com/game-analysis/api/client/matrix-rules?source_game=petTower",
                MatrixCrossPromoService.Endpoint);
        }

        [Test]
        public void ApplyRulesJson_FiltersInvalidAndSelfPromo_AndSortsByWeightDesc()
        {
            string json = @"{
                ""ok"": true,
                ""rules"": [
                    { ""rule_id"": 1, ""target_game_key"": ""petTower"", ""target_app_id"": ""wxself"", ""weight"": 999, ""title"": ""Self"" },
                    { ""rule_id"": 2, ""target_game_key"": ""missingApp"", ""target_app_id"": """", ""weight"": 500 },
                    { ""rule_id"": 3, ""target_game_key"": ""blackrosa"", ""target_app_id"": ""wxblack"", ""slot"": ""lobby_float"", ""title"": ""墨字防线"", ""weight"": 80 },
                    { ""rule_id"": 4, ""target_game_key"": ""biehuang"", ""target_app_id"": ""wxbiehuang"", ""slot"": ""lobby_float"", ""title"": ""宋江别慌张"", ""weight"": 120, ""min_cleared_stage"": 3 }
                ]
            }";

            Assert.IsTrue(MatrixCrossPromoService.ApplyRulesJson(json));
            Assert.AreEqual(2, MatrixCrossPromoService.CachedRuleCount);

            // 清空非法 JSON 不抛出且静默返回 false
            Assert.IsFalse(MatrixCrossPromoService.ApplyRulesJson(""));
            Assert.IsFalse(MatrixCrossPromoService.ApplyRulesJson("{broken json"));
            Assert.AreEqual(2, MatrixCrossPromoService.CachedRuleCount);

            // 新手 0 通关被严格拦截（omitted min_cleared_stage 默认 1，不能打扰首局前玩家）
            var pd = PlayerData.Instance;
            pd.Load();
            Assert.AreEqual(0, MatrixCrossPromoService.GetClearedStageProgress(pd));
            Assert.IsTrue(MatrixCrossPromoService.PickActive(pd) == null);

            // 通关第 1 关后命中 min_cleared_stage=1 的 blackrosa（biehuang 需要 3 关）
            pd.RecordClear("1-1", 3, 100);
            var picked1 = MatrixCrossPromoService.PickActive(pd);
            Assert.IsNotNull(picked1);
            Assert.AreEqual("blackrosa", picked1.target_game_key);

            // 通关 3 关后权重更高的 biehuang 胜出
            pd.RecordClear("1-2", 3, 100);
            pd.RecordClear("1-3", 3, 100);
            var picked3 = MatrixCrossPromoService.PickActive(pd);
            Assert.IsNotNull(picked3);
            Assert.AreEqual("biehuang", picked3.target_game_key);
        }

        [Test]
        public void PickActive_BlockedOnDouyinAndNonWeChatPlatforms()
        {
            string json = @"{
                ""ok"": true,
                ""rules"": [
                    { ""rule_id"": 10, ""target_game_key"": ""biehuang"", ""target_app_id"": ""wxbiehuang"", ""title"": ""宋江别慌张"", ""weight"": 120, ""min_cleared_stage"": 1 }
                ]
            }";
            Assert.IsTrue(MatrixCrossPromoService.ApplyRulesJson(json));

            var pd = PlayerData.Instance;
            pd.Load();
            pd.RecordClear("1-1", 3, 100);

            _host.SimulatedPlatform = MinigamePlatform.Douyin;
            Assert.IsFalse(MatrixCrossPromoService.IsSupportedRuntime);
            Assert.IsTrue(MatrixCrossPromoService.PickActive(pd) == null);

            _host.SimulatedPlatform = MinigamePlatform.Unknown;
            Assert.IsFalse(MatrixCrossPromoService.IsSupportedRuntime);
            Assert.IsTrue(MatrixCrossPromoService.PickActive(pd) == null);

            _host.SimulatedPlatform = MinigamePlatform.WeChat;
            Assert.IsTrue(MatrixCrossPromoService.IsSupportedRuntime);
            Assert.IsNotNull(MatrixCrossPromoService.PickActive(pd));
        }

        [Test]
        public void TriggerJump_CopiesGiftCodeOnlyWhenNonEmpty_AndNavigatesWithQuestionMarkPath()
        {
            string navAppId = null;
            string navPath = null;
            PlatformService.NavigateToMiniProgramOverride = (appId, path, cb) =>
            {
                navAppId = appId;
                navPath = path;
                cb?.Invoke(true, "ok");
            };

            var withCode = new MatrixCrossPromoRule
            {
                target_game_key = "biehuang",
                target_app_id = "wx1234567890",
                slot = "lobby_float",
                gift_code = "MAT01",
                creative_id = "bh_mat_petTower_01",
                utm_query = "utm_source=studio_matrix&from_game=petTower",
            };

            bool doneOk = false;
            MatrixCrossPromoService.TriggerJump(withCode, (ok, _) => doneOk = ok);

            Assert.IsTrue(doneOk);
            Assert.AreEqual("wx1234567890", navAppId);
            Assert.AreEqual("?utm_source=studio_matrix&from_game=petTower", navPath);
            Assert.AreEqual(1, _host.ClipboardHistory.Count);
            Assert.AreEqual("MAT01", _host.ClipboardHistory[0]);

            // 无口令规则不写入剪贴板，且已带 ? 的 utm_query 不重复加 ?
            var noCode = new MatrixCrossPromoRule
            {
                target_game_key = "blackrosa",
                target_app_id = "wxabcdef",
                slot = "lobby_float",
                gift_code = "",
                utm_query = "?utm_source=studio_matrix&from_game=petTower",
            };
            MatrixCrossPromoService.TriggerJump(noCode);
            Assert.AreEqual(1, _host.ClipboardHistory.Count);
            Assert.AreEqual("wxabcdef", navAppId);
            Assert.AreEqual("?utm_source=studio_matrix&from_game=petTower", navPath);

            // 空 utm_query 自动生成标准矩阵归因参数
            var emptyUtm = new MatrixCrossPromoRule
            {
                target_game_key = "blackrosa",
                target_app_id = "wxabcdef",
                slot = "lobby_float",
                utm_query = "",
            };
            Assert.AreEqual(
                "?utm_source=studio_matrix&utm_medium=lobby_float&from_game=petTower",
                MatrixCrossPromoService.BuildTargetPath(emptyUtm));

            PlatformService.NavigateToMiniProgramOverride = null;
        }

        [Test]
        public void MarkExposed_DeduplicatesPerSession()
        {
            var rule = new MatrixCrossPromoRule
            {
                target_game_key = "biehuang",
                target_app_id = "wx123",
                slot = "lobby_float",
                creative_id = "c1",
            };

            int before = AnalyticsService.Instance.PendingCount;
            MatrixCrossPromoService.MarkExposed(rule);
            int afterFirst = AnalyticsService.Instance.PendingCount;
            MatrixCrossPromoService.MarkExposed(rule);
            int afterSecond = AnalyticsService.Instance.PendingCount;

            Assert.AreEqual(before + 1, afterFirst);
            Assert.AreEqual(afterFirst, afterSecond);
        }
    }
}
