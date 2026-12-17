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
#if UNITY_EDITOR
using PetTower.UI;
#endif

namespace PetTower.Tests
{
    /// <summary>
    /// 买量前置门禁与双端（微信 + 抖音）新手全链路回归单测：
    /// 1. 微信/抖音双端激励视频单次加载契约（杜绝同帧 Show->Load 双拉导致曝光率塌方）+ 前 4 关免插屏护栏；
    /// 2. 抖音真机 env（production->release）与巨量引擎 OceanEngine ad_params JSON 归因解包；
    /// 3. 全新账号冷启动直入 1-1（同时保留审核/审计模式的 SuppressDirectFirstBattleForAudit 开关）；
    /// 4. 1-1 确定性两步教学盘面（金克木 1 步直消 + 2~3 步自由拐弯拖珠多连击寻路）与 1-2 队长绝技预充能；
    /// 5. 账号首抽必得 SR+ 爽感保底、Day 2 签到 2 召唤券留存钩子、第 2 章（2-1~2-4）平滑坡度防 3.92x 断崖。
    /// </summary>
    public sealed class FtueAndUaReadinessTests
    {
        private sealed class DummyHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public MinigamePlatform Platform => MinigamePlatform.Douyin;
            public bool CanUseBackend => false;
            public bool IsDevtools => false;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("mock_dy");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData();
            public string GetClientFingerprint() => "test_ua";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string t, string tt, string img, string q) { }
            public void ShareAppMessage(string t, string img, string q) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => true;
            public bool IsLaunchedFromSidebar() => false;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) { }
            public bool IsDesktopShortcutAvailable() => true;
            public bool IsDesktopShortcutAdded() => false;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail) { }
            public bool IsRecorderSupported() => true;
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

        [SetUp]
        public void SetUp()
        {
            string assetsDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets"));
            if (!Directory.Exists(assetsDir))
            {
                assetsDir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets"));
            }
            _unityAssetsRoot = assetsDir;

            string balancePath = Path.Combine(_unityAssetsRoot, "Resources/Data/balance.json");
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            PlatformService.Host = new DummyHost();
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void AnalyticsEnvResolution_MapsDouyinEnvTypeAndWeChatCorrectly()
        {
            Assert.AreEqual("release", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "production", false));
            Assert.AreEqual("release", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "online", false));
            Assert.AreEqual("release", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "release", false));
            Assert.AreEqual("trial", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "preview", false));
            Assert.AreEqual("trial", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "audit", false));
            Assert.AreEqual("develop", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "development", false));
            Assert.AreEqual("devtools", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, true, "production", false));
            Assert.AreEqual("release", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Douyin, false, "", false),
                "抖音真机非开发工具且 envType 缺失时不得回退 local，必须归口 release");
            Assert.AreEqual("release", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.WeChat, false, "release", false));
            Assert.AreEqual("trial", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.WeChat, false, "trial", false));
            Assert.AreEqual("editor", PlatformService.ResolveAnalyticsEnvName(MinigamePlatform.Unknown, false, "", true));
        }

        [Test]
        public void DouyinOceanEngineLaunchOptions_UnpacksAdParamsJsonForPaidUaAttribution()
        {
            string rawLaunchJson =
                "{\"scene\":\"021036\",\"referrerAppId\":\"\",\"query\":{" +
                "\"ad_params\":\"{\\\"clickid\\\":\\\"oe_clk_20261217\\\",\\\"projectid\\\":\\\"proj_8801\\\",\\\"promotionid\\\":\\\"prom_9902\\\",\\\"cid\\\":\\\"cre_7703\\\"}\"" +
                "}}";

            bool ok = PlatformService.TryParseLaunchOptionsJson(rawLaunchJson, out var parsed);
            Assert.IsTrue(ok, "抖音含 ad_params JSON 字符串的启动参数应解析成功");
            Assert.IsNotNull(parsed);
            Assert.AreEqual("021036", parsed.Scene);
            Assert.IsNotNull(parsed.Query);
            Assert.AreEqual("oe_clk_20261217", parsed.Query["clickid"]);
            Assert.AreEqual("proj_8801", parsed.Query["campaign_id"]);
            Assert.AreEqual("prom_9902", parsed.Query["adgroup_id"]);
            Assert.AreEqual("cre_7703", parsed.Query["creative_id"]);
            Assert.AreEqual("oceanengine", parsed.Query["utm_source"]);

            var client = new PublishAnalyticsClient();
            client.ResetForTest();
            client.Init(new PublishAnalyticsOptions
            {
                GameKey = "petTower",
                AppVersion = "2.40.37",
                Env = "release",
                PlatformNameProvider = () => "douyin",
                AutoCaptureAttribution = false,
                AutoRefreshNetwork = false,
                AutoInstallErrorHook = false,
            });
            int before = client.PendingCount;
            client.CaptureLaunchAttribution(parsed, isReengagement: false);
            Assert.AreEqual("021036", client.LatestLaunchScene);
            Assert.Greater(client.PendingCount, before, "巨量引擎 ad_params 解包后应入队买量归因事件");
            client.ResetForTest();
        }

        [Test]
        public void NoviceInterstitialGuard_BlocksFirstFourStagesOnBothPlatforms()
        {
            Assert.IsFalse(PlatformService.IsInterstitialAllowedForProgress(0));
            Assert.IsFalse(PlatformService.IsInterstitialAllowedForProgress(1));
            Assert.IsFalse(PlatformService.IsInterstitialAllowedForProgress(2));
            Assert.IsFalse(PlatformService.IsInterstitialAllowedForProgress(3));
            Assert.IsTrue(PlatformService.IsInterstitialAllowedForProgress(4));
            Assert.IsTrue(PlatformService.IsInterstitialAllowedForProgress(12));
        }

        [Test]
        public void DualPlatformRewardedAdSingleLoadContract_PreventsDoubleRequest()
        {
            string platformCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/Core/PlatformService.cs"));
            Assert.IsTrue(platformCs.Contains("_wxAdLoading"), "微信激励视频必须维护 _wxAdLoading 避免同帧重复拉取");
            Assert.IsTrue(platformCs.Contains("_wxAdShowWhenLoaded"), "微信激励视频必须通过 OnLoad 回调触发单次 Show");
            Assert.IsTrue(platformCs.Contains("ad.OnLoad("), "微信激励视频必须监听 OnLoad 事件");
            Assert.IsTrue(platformCs.Contains("IsInterstitialAllowedForProgress"), "双端插屏入口必须经过前 4 关新手保护检查");

            string jslib = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Plugins/WebGL/PetTowerHostBridge.jslib"));
            Assert.IsTrue(jslib.Contains("PetTowerHost_GetEnvVersion"), "jslib 必须暴露抖音 envType 读取接口");
            Assert.IsTrue(jslib.Contains("rewardedAdLoaded"), "抖音激励视频必须维护 loaded 状态避免未加载直接 show 引发双拉");
            Assert.IsTrue(jslib.Contains("loadThenShow"), "抖音激励视频未就绪时必须走 load().then(show) 单次拉取");
            Assert.IsTrue(jslib.Contains("ad_params"), "jslib 启动参数必须兼容巨量引擎 ad_params JSON 解包");
        }

        [Test]
        public void DirectFirstBattleRouting_AutoEntersOnlyForBrandNewAccounts()
        {
            var pd = PlayerData.Instance;
            Assert.IsFalse(pd.IsTutorialDone("dragHint"), "全新账号初始 dragHint 不应已完成");
            Assert.AreEqual(0, pd.NormalStagesClearedCount(), "全新账号初始主线通关数必须为 0");
#if UNITY_EDITOR
            Assert.IsTrue(GameBootstrap.ShouldAutoEnterFirstBattle(pd, suppressForAudit: false),
                "全新零进度账号冷启动必须直接进入 1-1 战斗消除首页弹窗流失");
            Assert.IsFalse(GameBootstrap.ShouldAutoEnterFirstBattle(pd, suppressForAudit: true),
                "自动化 UI 审计模式下必须允许按需压制直入战斗以覆盖首页首屏快照");
#endif

            pd.MarkTutorialDone("dragHint");
            Assert.IsTrue(pd.IsTutorialDone("dragHint"));
#if UNITY_EDITOR
            Assert.IsFalse(GameBootstrap.ShouldAutoEnterFirstBattle(pd, suppressForAudit: false),
                "已完成过转珠教学的玩家应正常进入主界面");
#endif

            pd.ResetForTest();
            pd.Load();
            pd.RecordClear("stage_1_1", 3, 24);
            Assert.AreEqual(1, pd.NormalStagesClearedCount());
#if UNITY_EDITOR
            Assert.IsFalse(GameBootstrap.ShouldAutoEnterFirstBattle(pd, suppressForAudit: false),
                "已通关 1-1 的玩家不应再被强制直入 1-1");
#endif

            string bootstrapCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/GameBootstrap.cs"));
            Assert.IsTrue(bootstrapCs.Contains("ShouldAutoEnterFirstBattle"), "GameBootstrap 必须具备直入 1-1 判定方法");
            Assert.IsTrue(bootstrapCs.Contains("TrackBootMilestone(\"unity_boot_start\""), "GameBootstrap 必须上报冷启动漏斗埋点");
            Assert.IsTrue(bootstrapCs.Contains("TrackBootMilestone(\"first_screen_ready\""), "GameBootstrap 必须上报首屏就绪埋点");
            Assert.IsTrue(bootstrapCs.Contains("_wxPrivacyPendingForHome"), "微信隐私弹窗必须延后至返回首页，严禁与 1-1 首战互殴");
        }

        [Test]
        public void Stage1TutorialBoard_DeterministicFirstMatchAndMultiStepFreeDragPath()
        {
            var rng = new Random(2026);
            var board = new BoardModel(rng: () => rng.NextDouble(), enhancedSpawnRate: 0.0);
            Assert.IsTrue(board.ApplyStage1TutorialLayout(), "1-1 确定性 6x5 教学盘面应加载成功");

            Assert.AreEqual(0, board.FindMatches().Count, "1-1 教学开局盘面不得存在未操作就自动消除的初始三连");
            for (int r = 0; r < board.Rows; r++)
            {
                for (int c = 0; c < board.Cols; c++)
                {
                    Assert.IsFalse(board.IsEnhanced(r, c), "1-1 首战盘面不得混入灵耀增伤珠以免干扰新客认知");
                }
            }

            // 第 1 步：(2,1) 金珠右拖 1 格到 (2,2) 形成竖三金克木
            Assert.AreEqual("metal", board.Get(2, 1));
            board.Swap(2, 1, 2, 2);
            var step1Matches = board.FindMatches();
            Assert.GreaterOrEqual(step1Matches.Count, 1, "执行第 1 步 (2,1)->(2,2) 后必须形成至少 1 组金属性消除");
            bool hasMetalMatch = false;
            for (int i = 0; i < step1Matches.Count; i++)
            {
                if (step1Matches[i].Orb == "metal" && step1Matches[i].Cells.Count >= 3) hasMetalMatch = true;
            }
            Assert.IsTrue(hasMetalMatch, "第 1 步必须明确触发金珠三连以建立金克木直觉");

            // 第 2 步：任意无初始三连的干净盘面上，多步自由拖珠示范寻路应能找出合法的 2~3 步折线路径，且按路径逐步交换后必成消
#if UNITY_EDITOR
            var board2 = new BoardModel(rng: () => rng.NextDouble(), enhancedSpawnRate: 0.0);
            var path = DragHintPathFinder.FindMultiStepPath(board2, orb => orb != "heart", maxSteps: 3);
            Assert.IsNotNull(path, "应能找到自由转珠示范路径");
            Assert.GreaterOrEqual(path.Count, 2, "示范路径应至少包含起点与 1 个以上落点");

            for (int i = 0; i < path.Count - 1; i++)
            {
                int dr = Math.Abs(path[i + 1].R - path[i].R);
                int dc = Math.Abs(path[i + 1].C - path[i].C);
                Assert.AreEqual(1, dr + dc, "自由转珠示范路径每一步必须是四方向相邻格交换");
                board2.Swap(path[i].R, path[i].C, path[i + 1].R, path[i + 1].C);
            }
            Assert.GreaterOrEqual(board2.FindMatches().Count, 1, "沿自由转珠示范路径拖动完毕后必须能稳定消除");
#endif
            string guideCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/GuideOverlays.cs"));
            Assert.IsTrue(guideCs.Contains("FindMultiStepPath"), "GuideOverlays 必须提供多步自由拐弯拖珠寻路");
            Assert.IsTrue(guideCs.Contains("BattleDragHintMode"), "GuideOverlays 必须支持首步/自由连击/脱困三态指引");
            string battleCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/BattleView.cs"));
            Assert.IsTrue(battleCs.Contains("PrechargeLeaderSkillForTutorial"), "BattleView 1-2 必须接入队长绝技预充能教学");
            Assert.IsTrue(battleCs.Contains("免费抽宠"), "1-1 胜利结算必须直达首抽钩子 CTA");
            Assert.IsTrue(battleCs.Contains("升级灵宠"), "战败结算必须提供直达养成界面的快捷入口");
        }

        [Test]
        public void Stage1_2SkillTutorial_PrechargesLeaderToReady()
        {
            var pd = PlayerData.Instance;
            var ctrl = new BattleController("stage_1_2", pd.Team, rng: () => 0.42);
            ctrl.PrechargeLeaderSkillForTutorial();
            Assert.IsTrue(ctrl.CanCastSkill(0), "1-2 首秀教学调用预充能后，队长主动绝技必须立即可释放");
            Assert.GreaterOrEqual(ctrl.Team[0].Charge, ctrl.Team[0].ChargeMax);
        }

        [Test]
        public void FirstAccountSummonGuarantee_GrantsAtLeastSRAndMarksDone()
        {
            int[] seeds = { 1, 7, 42, 99, 1234 };
            foreach (int seed in seeds)
            {
                PlatformService.Host = new DummyHost();
                PlayerData.Instance.ResetForTest();
                PlayerData.Instance.Load();
                var res = GachaService.Pull(1, free: true, rng: new Random(seed));
                Assert.AreEqual(1, res.Count);
                Assert.GreaterOrEqual(res[0].Rarity, 2,
                    $"账号首抽无论随机种子({seed})都必须保底 SR(rarity>=2) 及以上，打造首3分钟核心爽点");
                Assert.IsTrue(PlayerData.Instance.IsTutorialDone("firstSummonGuarantee"));
            }
        }

        [Test]
        public void RetentionEconomyAndChapter2Ramp_Day2TicketsAndSmoothStage2_1HpJump()
        {
            var db = BalanceDatabase.Instance;
            Assert.GreaterOrEqual(db.Root.Checkin.Days.Count, 7);
            var day2 = db.Root.Checkin.Days[1];
            Assert.AreEqual(2, day2.Day);
            Assert.GreaterOrEqual(day2.Reward.Tickets, 2, "次日签到必须赠送 >=2 张召唤券以强化 D1 次留钩子");
            Assert.GreaterOrEqual(day2.Reward.Coins, 500);
            Assert.GreaterOrEqual(day2.Reward.Stamina, 40);

            var s1_8 = db.GetStage("stage_1_8");
            var s2_1 = db.GetStage("stage_2_1");
            var s2_4 = db.GetStage("stage_2_4");
            Assert.IsNotNull(s1_8);
            Assert.IsNotNull(s2_1);
            Assert.IsNotNull(s2_4);

            var g2_1 = db.GetTutorialGrace("stage_2_1");
            var g2_3 = db.GetTutorialGrace("stage_2_3");
            Assert.IsTrue(g2_1.Hp < 0.70, "2-1 必须配置平滑 tutorialGrace.hp 消除原 3.92x 断崖");
            Assert.IsTrue(g2_3.Hp < 0.85, "2-3 必须配置平滑 tutorialGrace.hp 避免次日卡死");

            // 用同一代表怪校验 1-8 -> 2-1 的实际生效血量倍率阶跃（原为 3.92x，现应收敛至 < 2.25x）
            var sampleEnemy = s2_1.Waves[0].Def;
            var stats1_8 = Formulas.EnemyStatsForStage(sampleEnemy, s1_8, db);
            var stats2_1 = Formulas.EnemyStatsForStage(sampleEnemy, s2_1, db);
            double jumpRatio = (double)stats2_1.Hp / Math.Max(1, stats1_8.Hp);
            Assert.IsTrue(jumpRatio < 2.25, $"1-8 -> 2-1 敌方血量跃升倍率应平滑(<2.25x)，实际={jumpRatio:F2}x");
        }
    }
}
