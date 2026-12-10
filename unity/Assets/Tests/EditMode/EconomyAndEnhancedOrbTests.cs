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
    /// 全游戏经济数值护栏与灵耀增伤珠六色元素光圈回归单测：
    /// 1. 强制锁定「1 张召唤券 = 1 抽 = 100 灵玉、10 张 = 十连（支持券+灵玉混扣）」单一口径，杜绝 10× 单位错位通胀；
    /// 2. 守卫每日/每周特惠零灵玉套利、四榜里程碑与图鉴无抽卡永动机、灵宠币通胀回归、破境典藏礼 5 档大章封顶；
    /// 3. 守卫火/水/木/金/土/心 6 色增伤珠各自拥有独立手绘光圈与宝石徽记资源及高区分度配色。
    /// </summary>
    public sealed class EconomyAndEnhancedOrbTests
    {
        private sealed class DummyHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public MinigamePlatform Platform => MinigamePlatform.WeChat;
            public bool CanUseBackend => false;
            public bool IsDevtools => true;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("mock");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData();
            public string GetClientFingerprint() => "test";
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

        private string _artRoot;

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            _artRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Art"));
            if (!File.Exists(balancePath))
            {
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
                _artRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Art"));
            }
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            PlatformService.Host = new DummyHost();
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void GachaService_UnifiedSinglePullTicketSemantics_AndHybridTenPull()
        {
            // 1. ResolvePullCost pure math verification (1 ticket = 1 pull = 100 lingyu, 10 tickets = 10 pulls = 1000 lingyu)
            var sTicket = GachaService.ResolvePullCost(1, tickets: 3, lingyu: 0, singleCost: 100, tenCost: 1000);
            Assert.IsTrue(sTicket.CanAfford);
            Assert.AreEqual(1, sTicket.TicketsUsed);
            Assert.AreEqual(0, sTicket.LingyuUsed);

            var tOnlyTicket = GachaService.ResolvePullCost(10, tickets: 12, lingyu: 0, singleCost: 100, tenCost: 1000);
            Assert.IsTrue(tOnlyTicket.CanAfford);
            Assert.AreEqual(10, tOnlyTicket.TicketsUsed);
            Assert.AreEqual(0, tOnlyTicket.LingyuUsed);

            // Regression guard: 1 ticket with 0 lingyu MUST NOT afford a 10-pull (old 10x inflation bug!)
            var tOneTicketNoLingyu = GachaService.ResolvePullCost(10, tickets: 1, lingyu: 0, singleCost: 100, tenCost: 1000);
            Assert.IsFalse(tOneTicketNoLingyu.CanAfford, "1 张召唤券绝不可白嫖十连（严防旧 10× 单位通胀回归）");
            Assert.AreEqual(1, tOneTicketNoLingyu.TicketsUsed);
            Assert.AreEqual(900, tOneTicketNoLingyu.LingyuUsed);

            // Hybrid 10-pull: 6 tickets + 400 lingyu succeeds cleanly; 6 tickets + 399 lingyu fails cleanly
            var tHybridOk = GachaService.ResolvePullCost(10, tickets: 6, lingyu: 400, singleCost: 100, tenCost: 1000);
            Assert.IsTrue(tHybridOk.CanAfford);
            Assert.AreEqual(6, tHybridOk.TicketsUsed);
            Assert.AreEqual(400, tHybridOk.LingyuUsed);

            var tHybridShort = GachaService.ResolvePullCost(10, tickets: 6, lingyu: 399, singleCost: 100, tenCost: 1000);
            Assert.IsFalse(tHybridShort.CanAfford);

            // 2. Live GachaService.Pull deduction verification
            var pd = PlayerData.Instance;
            pd.Raw.Tickets = 11;
            pd.Raw.Lingyu = 0;

            var singleRes = GachaService.Pull(1, free: false, rng: new Random(7));
            Assert.IsNotNull(singleRes);
            Assert.AreEqual(1, singleRes.Count);
            Assert.AreEqual(10, pd.Tickets, "单抽应恰好消耗 1 张召唤券");

            var tenRes = GachaService.Pull(10, free: false, rng: new Random(9));
            Assert.IsNotNull(tenRes);
            Assert.AreEqual(10, tenRes.Count);
            Assert.AreEqual(0, pd.Tickets, "十连应恰好消耗 10 张召唤券");

            // Hybrid live pull: 4 tickets + 650 lingyu -> 0 tickets + 50 lingyu left
            pd.Raw.Tickets = 4;
            pd.Raw.Lingyu = 650;
            var hybridRes = GachaService.Pull(10, free: false, rng: new Random(11));
            Assert.IsNotNull(hybridRes);
            Assert.AreEqual(10, hybridRes.Count);
            Assert.AreEqual(0, pd.Tickets);
            Assert.AreEqual(50, pd.Lingyu);
        }

        [Test]
        public void EconomyInvariants_NoTicketArbitrage_NoCodexLoop_AndCoinScaleGuarded()
        {
            var db = BalanceDatabase.Instance;
            int singleCost = db.Root.Economy.Gacha.SingleCost; // 100

            // 1. Checkin Day 7 must grant 10 single-pull tickets (= 1 ten-pull, preserving iconic 7-day ten-pull hook)
            var day7 = db.Root.Checkin.Days[6];
            Assert.AreEqual(7, day7.Day);
            Assert.AreEqual(10, day7.Reward.Tickets, "七日签到第7天应发 10 张召唤券（折合 1 次十连）");

            // 2. Shop bundles must NEVER allow positive Lingyu -> Pulls arbitrage
            var pd = PlayerData.Instance;
            pd.Raw.Lingyu = 5000;
            var dailyDeal = ShopLiveOpsService.BuyDailyDealBundle(pd);
            Assert.IsTrue(dailyDeal.Ok);
            Assert.IsTrue(dailyDeal.Tickets * singleCost <= 120,
                $"每日特惠(120灵玉)直出抽卡等值({dailyDeal.Tickets * singleCost})不得高于售价产生套利");

            var weeklyBox = ShopLiveOpsService.BuyWeeklyTenPullBundle(pd);
            Assert.IsTrue(weeklyBox.Ok);
            Assert.IsTrue(weeklyBox.Tickets * singleCost <= 680,
                $"每周召唤锦囊(680灵玉)直出抽卡等值({weeklyBox.Tickets * singleCost})不得高于售价产生套利");

            // 3. RankMilestones across all 4 boards: strict ticket, lingyu, and coin inflation caps
            int totalRankTickets = 0;
            int totalRankLingyu = 0;
            int totalRankCoins = 0;
            int codexRankTickets = 0;
            foreach (RankBoardKind b in new[] { RankBoardKind.Tower, RankBoardKind.Stage, RankBoardKind.Power, RankBoardKind.Codex })
            {
                var defs = PlayerData.RankMilestonesOf(b);
                for (int i = 0; i < defs.Length; i++)
                {
                    totalRankTickets += defs[i].Tickets;
                    totalRankLingyu += defs[i].Lingyu;
                    totalRankCoins += defs[i].Coins;
                    if (b == RankBoardKind.Codex) codexRankTickets += defs[i].Tickets;
                }
            }
            Assert.IsTrue(totalRankTickets <= 60, $"四榜总召唤券({totalRankTickets})应 <= 60 单抽，杜绝老玩家一次性获发数百抽");
            Assert.IsTrue(codexRankTickets <= 15, $"图鉴榜总召唤券({codexRankTickets})应 <= 15 单抽，彻底阻断首日图鉴抽卡永动机");
            Assert.IsTrue(totalRankLingyu <= 4000, $"四榜总灵玉({totalRankLingyu})应 <= 4000");
            Assert.IsTrue(totalRankCoins <= 40000, $"四榜总灵宠币({totalRankCoins})应 <= 40000，杜绝 15 万币直买满星 UR 绕过养成");

            // 4. MilestoneVault only triggers on the 5 breakthrough milestone chapters (1, 3, 6, 10, 14)
            Assert.AreEqual(5, ShopLiveOpsService.VaultMilestoneChapters.Length);
            pd.Raw.ShopOps = new ShopLiveOpsData();
            pd.GmUnlockAllChaptersUpTo(2); // Cleared Ch.1
            Assert.AreEqual("vault_ch1", ShopLiveOpsService.CurrentPendingVaultOfferId(pd));
            var v1 = ShopLiveOpsService.ClaimMilestoneVaultOffer(pd, viaAd: false);
            Assert.IsTrue(v1.Ok);
            Assert.AreEqual(3, v1.Tickets);
            Assert.AreEqual(20, v1.UniversalShards);
            Assert.AreEqual(1500, v1.Coins);
            Assert.IsTrue(ShopLiveOpsService.CurrentPendingVaultOfferId(pd) == null, "领完第1章典藏礼后不应有待领档位");

            // Clearing Ch.2 must NOT spawn another vault; Ch.3 spawns vault_ch3
            pd.GmUnlockAllChaptersUpTo(3); // Cleared Ch.1-2
            Assert.IsTrue(ShopLiveOpsService.CurrentPendingVaultOfferId(pd) == null, "第2章非大章里程碑，不应重复弹出破境典藏礼");
            pd.GmUnlockAllChaptersUpTo(4); // Cleared Ch.1-3
            Assert.AreEqual("vault_ch3", ShopLiveOpsService.CurrentPendingVaultOfferId(pd));

            // Legacy veteran with vault_ch16 already claimed must not get spammed again at Ch.16
            pd.Raw.ShopOps = new ShopLiveOpsData();
            pd.Raw.ShopOps.OfferClaimedIds.Add("vault_ch16");
            pd.GmUnlockAllChaptersUpTo(17); // All 16 chapters cleared
            Assert.IsTrue(ShopLiveOpsService.CurrentPendingVaultOfferId(pd) == null, "已领过旧版 vault_ch16 的老玩家不应被重复弹窗");
        }

        [Test]
        public void EnhancedOrbRings_AllSixElementsHaveDistinctAssetsAndDistinctColors()
        {
            var elements = ElementalVfxCatalog.AllOrbElements;
            Assert.AreEqual(6, elements.Length);

            var auraPaths = new HashSet<string>(StringComparer.Ordinal);
            var badgePaths = new HashSet<string>(StringComparer.Ordinal);
            var burstPaths = new HashSet<string>(StringComparer.Ordinal);
            var pillarPaths = new HashSet<string>(StringComparer.Ordinal);
            var cometPaths = new HashSet<string>(StringComparer.Ordinal);
            var profiles = new EnhancedOrbRingProfile[elements.Length];

            for (int i = 0; i < elements.Length; i++)
            {
                string el = elements[i];
                var p = ElementalVfxCatalog.EnhancedOrbRingOf(el);
                profiles[i] = p;
                Assert.AreEqual(el, p.Element);
                Assert.IsTrue(auraPaths.Add(p.AuraSpritePath), $"Duplicate aura sprite path for {el}: {p.AuraSpritePath}");
                Assert.IsTrue(badgePaths.Add(p.BadgeSpritePath), $"Duplicate badge sprite path for {el}: {p.BadgeSpritePath}");
                Assert.IsTrue(burstPaths.Add(p.BurstSpritePath), $"Duplicate burst sprite path for {el}: {p.BurstSpritePath}");
                Assert.IsTrue(pillarPaths.Add(p.PillarSpritePath), $"Duplicate pillar sprite path for {el}: {p.PillarSpritePath}");
                Assert.IsTrue(cometPaths.Add(p.CometSpritePath), $"Duplicate comet sprite path for {el}: {p.CometSpritePath}");

                string[] relPaths = { p.AuraSpritePath, p.BadgeSpritePath, p.BurstSpritePath, p.PillarSpritePath, p.CometSpritePath };
                for (int r = 0; r < relPaths.Length; r++)
                {
                    string disk = Path.Combine(_artRoot, relPaths[r]);
                    Assert.IsTrue(File.Exists(disk), $"Missing element enhanced-orb VFX PNG on disk: {disk}");
                    Assert.IsTrue(File.Exists(disk + ".meta"), $"Missing Unity .meta for enhanced-orb VFX PNG: {disk}.meta");
                }
            }

            // Pairwise RGB distance check across all 6 element ring & glow colors (>= 60 ensures clear visual differentiation!)
            for (int i = 0; i < profiles.Length; i++)
            {
                for (int j = i + 1; j < profiles.Length; j++)
                {
                    double distRing = HexRgbDistance(profiles[i].RingHex, profiles[j].RingHex);
                    Assert.IsTrue(distRing >= 60.0,
                        $"Enhanced orb ring colors for {profiles[i].Element} (#{profiles[i].RingHex:X6}) and {profiles[j].Element} (#{profiles[j].RingHex:X6}) are too close (dist={distRing:F1})");
                    double distGlow = HexRgbDistance(profiles[i].SurgeGlowHex, profiles[j].SurgeGlowHex);
                    Assert.IsTrue(distGlow >= 55.0,
                        $"Enhanced orb surge glow colors for {profiles[i].Element} (#{profiles[i].SurgeGlowHex:X6}) and {profiles[j].Element} (#{profiles[j].SurgeGlowHex:X6}) are too close (dist={distGlow:F1})");
                }
            }

            // Source guards: full-pipeline element-colored glow + surge comets/pillars/bursts (never hardcoded uniform gold!)
            string scriptsRoot = Path.GetFullPath(Path.Combine(_artRoot, "../../Scripts/UI/Battle"));
            string boardSrc = File.ReadAllText(Path.Combine(scriptsRoot, "BattleBoardView.cs"));
            string fxSrc = File.ReadAllText(Path.Combine(scriptsRoot, "BattleFxController.cs"));
            Assert.IsTrue(boardSrc.Contains("_enhancedGlowImgs") && boardSrc.Contains("UiSprites.SoftRadialAura()"),
                "BattleBoardView 必须使用纯白高斯漫射 SoftRadialAura 驱动每颗增伤珠对应的元素发光外晕");
            Assert.IsTrue(fxSrc.Contains("ringProf.CometSpritePath") && fxSrc.Contains("ringProf.PillarSpritePath") && fxSrc.Contains("ringProf.BurstSpritePath"),
                "BattleFxController 消除增伤珠的星芒/光柱/彗星必须 100% 跟随对应珠子元素色");
            Assert.IsFalse(fxSrc.Contains("FlyGoldenSurgeCometRoutine(") || fxSrc.Contains("SpawnRisingGoldenPillar("),
                "BattleFxController 不得再保留全属性共用单一金黄色的增伤彗星/光柱旧方法");
        }

        private static double HexRgbDistance(int hexA, int hexB)
        {
            int ra = (hexA >> 16) & 0xFF, ga = (hexA >> 8) & 0xFF, ba = hexA & 0xFF;
            int rb = (hexB >> 16) & 0xFF, gb = (hexB >> 8) & 0xFF, bb = hexB & 0xFF;
            int dr = ra - rb, dg = ga - gb, db = ba - bb;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }
    }
}
