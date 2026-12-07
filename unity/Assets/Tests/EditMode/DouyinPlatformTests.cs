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
    public sealed class DouyinPlatformTests
    {
        private sealed class DouyinMockHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public bool SidebarSupported = true;
            public bool FromSidebar = true;
            public bool ShortcutAvailable = true;
            public bool ShortcutAdded = false;
            public int LastReportedImRankFloor = 0;

            public MinigamePlatform Platform => MinigamePlatform.Douyin;
            public bool CanUseBackend => false;
            public bool IsDevtools => false;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("dy_mock_code");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(true);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData { Brand = "ByteDance", Model = "DouyinPhone", System = "Android 14", ScreenWidth = 1080, ScreenHeight = 2400 };
            public string GetClientFingerprint() => "douyin|ByteDance|DouyinPhone|Android 14";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string t, string tt, string img, string q) { }
            public void ShareAppMessage(string t, string img, string q) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => SidebarSupported;
            public bool IsLaunchedFromSidebar() => FromSidebar;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) => onOk?.Invoke();
            public bool IsDesktopShortcutAvailable() => ShortcutAvailable;
            public bool IsDesktopShortcutAdded() => ShortcutAdded;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail)
            {
                ShortcutAdded = true;
                onOk?.Invoke();
            }
            public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
            public INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) => LastReportedImRankFloor = floor;
            public void CopyToClipboard(string text, Action onDone = null, Action onFail = null) => onDone?.Invoke();
            public void HideLoadingPage() { }
        }

        private DouyinMockHost _host;

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            _host = new DouyinMockHost();
            PlatformService.Host = _host;
            PersistService.Instance.ResetForTest();
            BackendService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            RankCloudService.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void Douyin_Namespace_DisplayName_AdUnits_And_SubscribeTemplates_AreValid()
        {
            Assert.AreEqual("dy", PlatformService.BackendPlatformCode);
            Assert.AreEqual("douyin", PlatformService.AnalyticsPlatformName);
            Assert.AreEqual("抖音", PlatformService.HostDisplayName);
            Assert.AreEqual("petTower_tt", PlatformService.GetScopedGameKey());
            Assert.AreEqual("petTower_tt_save", PlatformService.ScopedStorageKey("save"));
            Assert.AreEqual("petTower_save", PlatformService.ScopedStorageKey("save", MinigamePlatform.WeChat));

            Assert.AreEqual("36c73jd3mll124aei6", PlatformService.ResolveRewardedAdUnitId());
            Assert.AreEqual("1efbornvxlm12dj416", PlatformService.ResolveInterstitialAdUnitId());

            var subMap = BalanceDatabase.Instance.Root.Cloud.SubscribeTemplates;
            Assert.IsTrue(subMap != null && subMap.ContainsKey("douyin"));
            Assert.GreaterOrEqual(subMap["douyin"].Count, 2);
        }

        [Test]
        public void Douyin_SidebarReward_And_Shortcut_Flow_WorksIdempotently()
        {
            var pd = PlayerData.Instance;
            int beforeLingyu = pd.Lingyu;
            Assert.IsTrue(PlatformService.IsSidebarSupported());
            Assert.IsTrue(PlatformService.IsLaunchedFromSidebar());
            Assert.IsFalse(pd.SidebarRewardClaimedToday);

            bool firstClaim = pd.ClaimSidebarReward();
            Assert.IsTrue(firstClaim);
            Assert.IsTrue(pd.SidebarRewardClaimedToday);
            Assert.AreEqual(beforeLingyu + pd.SidebarLingyuReward, pd.Lingyu);

            // 同日重复领必须被拦截
            bool secondClaim = pd.ClaimSidebarReward();
            Assert.IsFalse(secondClaim);
            Assert.AreEqual(beforeLingyu + pd.SidebarLingyuReward, pd.Lingyu);

            // 添加到桌面成功回调后状态同步为已添加
            Assert.IsTrue(PlatformService.IsDesktopShortcutAvailable());
            Assert.IsFalse(PlatformService.IsDesktopShortcutAdded());
            bool addedCb = false;
            PlatformService.AddDesktopShortcut(onOk: () => addedCb = true);
            Assert.IsTrue(addedCb);
            Assert.IsTrue(PlatformService.IsDesktopShortcutAdded());

            // 抖音好友榜 IM Rank 透传
            PlatformService.ReportDouyinImRank(18);
            Assert.AreEqual(18, _host.LastReportedImRankFloor);
        }
    }
}
