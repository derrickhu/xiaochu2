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
            Assert.IsTrue(board.ApplyStage1TutorialLayout(), "1-1 第 1 笔 L 型教学盘面应加载成功");

            Assert.AreEqual(0, board.FindMatches().Count, "1-1 第 1 笔开局盘面不得存在初始三连");
            for (int r = 0; r < board.Rows; r++)
            {
                for (int c = 0; c < board.Cols; c++)
                {
                    Assert.IsFalse(board.IsEnhanced(r, c), "1-1 首战盘面不得混入灵耀增伤珠以免干扰新客认知");
                }
            }

            // 快照复位校验：模拟新手按消消乐习惯只拖 1 格就提早松手 -> 必须能 100% 精准回弹复原
            var snap1 = board.CaptureGridSnapshot();
            Assert.AreEqual("metal", board.Get(BoardModel.Stage1Step1Waypoints[0].R, BoardModel.Stage1Step1Waypoints[0].C));
            board.Swap(2, 1, 2, 2);
            Assert.AreEqual(1, board.FindMatches().Count, "跨第 1 格 (2,1)->(2,2) 后背后应实时亮起 1 组火三连");
            board.RestoreGridSnapshot(snap1);
            Assert.AreEqual(0, board.FindMatches().Count, "早松手回弹后棋盘必须恢复零消除初始态");
            Assert.AreEqual("metal", board.Get(2, 1));

            // 完整沿第 1 笔 L 型光轨 (2,1)->(2,2)->(1,2) 拐弯拖动：必须直出精准 2 连击（火 + 金克木）
            var w1 = BoardModel.Stage1Step1Waypoints;
            for (int i = 0; i < w1.Length - 1; i++)
                board.Swap(w1[i].R, w1[i].C, w1[i + 1].R, w1[i + 1].C);
            var step1Groups = board.FindMatches();
            Assert.AreEqual(2, step1Groups.Count, "第 1 笔 L 型拐弯拖 2 格必须精准形成 2 连击（火 + 金）");
            bool hasMetal1 = false, hasFire1 = false;
            for (int i = 0; i < step1Groups.Count; i++)
            {
                if (step1Groups[i].Orb == "metal") hasMetal1 = true;
                if (step1Groups[i].Orb == "fire") hasFire1 = true;
            }
            Assert.IsTrue(hasMetal1 && hasFire1, "第 1 笔必须同时打出金（克木 1.75x）与火 2 连击");

            // 1-1 真实战斗数值与防天降秒杀锁血校验：即使第 1 笔运气爆棚天降打出 99999 伤害，软泥也稳留 35% 残血，确保第 2 笔 4 连核爆 100% 上演！
            var pd = PlayerData.Instance;
            var ctrl = new BattleController("stage_1_1", pd.Team, rng: () => 0.99);
            int hpFloor = Math.Max(80, (int)Math.Round(ctrl.Enemy.MaxHp * 0.35));
            ctrl.TutorialEnemyHpFloor = hpFloor;
            ctrl.BeginResolve();
            var tr1 = ctrl.ResolveTurn(step1Groups);
            for (int a = 0; a < tr1.Attacks.Count; a++) ctrl.DamageEnemy(tr1.Attacks[a].Damage);
            // 额外模拟天降超高爆发（99999 伤害）也绝对不可 1 回合秒杀跳过第 2 笔 4 连核爆
            Assert.IsFalse(ctrl.DamageEnemy(99999), "1-1 第 1 笔开启 TutorialEnemyHpFloor 时不得被天降意外秒杀");
            Assert.AreEqual(hpFloor, ctrl.Enemy.Hp, "1-1 第 1 笔锁血后应稳定保留教学底线血量");
            ctrl.BeginPlayerTurn();

            // 第 2 笔 4 格阶梯大师盘：解除锁血后，每跨 1 格实时亮起 1 组三连（1连->2连->3连->4连），松手一刀斩杀 1-1！
            ctrl.TutorialEnemyHpFloor = 0;
            Assert.IsTrue(board.ApplyStage1TutorialStep2Layout(), "1-1 第 2 笔 4 连大师盘应加载成功");
            Assert.AreEqual(0, board.FindMatches().Count, "1-1 第 2 笔开局盘面不得存在初始三连");
            var w2 = BoardModel.Stage1Step2Waypoints;
            for (int i = 0; i < w2.Length - 1; i++)
            {
                board.Swap(w2[i].R, w2[i].C, w2[i + 1].R, w2[i + 1].C);
                int liveCombo = board.FindMatches().Count;
                Assert.AreEqual(i + 1, liveCombo, $"第 2 笔第 {i + 1} 步应实时亮起精准 {i + 1} 连击，实际={liveCombo}");
            }
            var step2Groups = board.FindMatches();
            Assert.AreEqual(4, step2Groups.Count, "第 2 笔 4 格阶梯走完必须精准打出 4 连大爆发");
            ctrl.BeginResolve();
            var tr2 = ctrl.ResolveTurn(step2Groups);
            for (int a = 0; a < tr2.Attacks.Count; a++) ctrl.DamageEnemy(tr2.Attacks[a].Damage);
            Assert.AreEqual(0, ctrl.Enemy.Hp, "1-1 第 2 笔 4 连核爆必须一举斩杀残血木域软泥，成就首战高潮！");

            // 自由多步寻路兜底验证
#if UNITY_EDITOR
            var boardFree = new BoardModel(rng: () => rng.NextDouble(), enhancedSpawnRate: 0.0);
            var path = DragHintPathFinder.FindMultiStepPath(boardFree, orb => orb != "heart", maxSteps: 3);
            Assert.IsNotNull(path, "应能找到自由转珠示范路径");
            Assert.GreaterOrEqual(path.Count, 2, "示范路径应至少包含起点与 1 个以上落点");

            for (int i = 0; i < path.Count - 1; i++)
            {
                int dr = Math.Abs(path[i + 1].R - path[i].R);
                int dc = Math.Abs(path[i + 1].C - path[i].C);
                Assert.AreEqual(1, dr + dc, "自由转珠示范路径每一步必须是四方向相邻格交换");
                boardFree.Swap(path[i].R, path[i].C, path[i + 1].R, path[i + 1].C);
            }
            Assert.GreaterOrEqual(boardFree.FindMatches().Count, 1, "沿自由转珠示范路径拖动完毕后必须能稳定消除");
#endif

            // T0 新手体感源码护栏
            string guideCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/GuideOverlays.cs"));
            Assert.IsTrue(guideCs.Contains("_keepRailDuringDrag"), "拖拽全程必须保持光轨常亮，严禁一摸就消失");
            Assert.IsTrue(guideCs.Contains("NotifyDragReachedCell"), "跨格时必须实时点亮已走过的光轨并提示松手");
            Assert.IsTrue(guideCs.Contains("NotifyRewind"), "早松手/点按误触必须支持温柔复位与纠偏提示");
            Assert.IsTrue(guideCs.Contains("EndBadge"), "光轨终点必须标清「终」字信标");
            Assert.IsTrue(guideCs.Contains("GuideSwipeUpTicker"), "技能释放教学必须配备循环上滑手势动画");
            Assert.IsTrue(guideCs.Contains("CreateCompactTaskBanner") && guideCs.Contains("ShowPersistentTaskBanner"), "新手教学必须使用极简明确单行行动指引框，禁止大篇幅多行话痨气泡");
            Assert.IsTrue(guideCs.Contains("ShowBattleConceptCard") && guideCs.Contains("connectHighlightsSequentially"), "新手教学必须具备珠→宠→怪视觉因果连线与原理简卡，真正教会玩法原理");
            Assert.IsTrue(guideCs.Contains("CreateElementCycleDiagram") && guideCs.Contains("打它 ×1.75") && guideCs.Contains("当前敌军"), "新手教学必须内置五珠循环克制示意图面板并动态标出当前敌军与克制珠");
            Assert.IsTrue(guideCs.Contains("已凑 <color=#A82814>{liveMatches} 组连击</color>"), "1-1 第 2 步多连拖珠途中必须实时播报已凑组数印证连击原理");
            Assert.IsTrue(guideCs.Contains("向上滑动"), "SkillHintTip 文案必须明确提示向上滑动释放大招");
            Assert.IsTrue(guideCs.Contains("一键配队") && guideCs.Contains("皇冠位"), "编队首次教学必须同时点明一键配队与皇冠队长位");

            string boardViewCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/Battle/BattleBoardView.cs"));
            Assert.IsTrue(boardViewCs.Contains("SetTutorialSpotlight"), "教学步必须支持棋盘暗幕聚光与起点防误触");
            Assert.IsTrue(boardViewCs.Contains("DisableDragTimeout"), "教学步必须关闭 12 秒倒计时压力");

            string battleCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/BattleView.cs"));
            Assert.IsTrue(battleCs.Contains("PrechargePetSkillForTutorial"), "BattleView 1-2 必须优先预充能首抽新宠绝技");
            Assert.IsTrue(battleCs.Contains("玩法教学 1/3 · 消珠出击与五行克制")
                && battleCs.Contains("玩法教学 2/3 · 自由拐弯打连击")
                && battleCs.Contains("玩法教学 3/3 · 充能与大招"),
                "1-1 至 1-2 必须依次讲透珠宠联动克制、自由拐弯连击、消珠充能上滑大招三大核心玩法原理");
            Assert.IsTrue(battleCs.Contains("TryShowWave2FreePracticeCoach") && battleCs.Contains("wave2FreePractice"),
                "1-1 第 2 波必须提供自由实战换波教学与五行克制切换示意图，给足新手亲手试验操作空间");
            Assert.IsTrue(battleCs.Contains("ShowTutorPetSlotRing"), "1-1 金宠克木与 1-3 水宠克火必须点亮对应灵宠槽位建立视觉因果连接");

            // 校验 1-1 与 1-2 波次及血量节奏：确保第 1 关教学完后有第 2 波自由试验空间，且 1-2 不会放一个大招就把整关打死！
            var dbCheck = BalanceDatabase.Instance;
            var s1_1 = dbCheck.GetStage("stage_1_1");
            var s1_2 = dbCheck.GetStage("stage_1_2");
            Assert.AreEqual(2, s1_1.Waves.Count, "1-1 必须包含第 1 波教学 + 第 2 波自由实战波");
            Assert.AreEqual("fire", s1_1.Waves[1].Def.Element, "1-1 第 2 波应切换为火怪，驱动玩家在五珠循环图上体会从金克木切换到水克火");
            var s1_1W2 = Formulas.EnemyStatsForStage(s1_1.Waves[1].Def, s1_1, dbCheck);
            Assert.GreaterOrEqual(s1_1W2.Hp, 500, "1-1 第 2 波自由实战波应有 >=500 血量确保 2~4 回合自由操作空间");
            Assert.AreEqual(2, s1_2.Waves.Count, "1-2 必须保留 2 波次");
            var s1_2W1 = Formulas.EnemyStatsForStage(s1_2.Waves[0].Def, s1_2, dbCheck);
            var s1_2W2 = Formulas.EnemyStatsForStage(s1_2.Waves[1].Def, s1_2, dbCheck);
            Assert.GreaterOrEqual(s1_2W1.Hp, 750, "1-2 第 1 波血量须 >=750，避免首抽 SSR 放 1 个技能就打穿全场缺乏操作空间");
            Assert.GreaterOrEqual(s1_2W2.Hp, 650, "1-2 第 2 波血量须 >=650，保证放完技能后仍有 2~3 回合自由转珠与观察充能空间");
            Assert.IsTrue(battleCs.Contains("GuideSwipeUpTicker") && battleCs.Contains("向上滑动"), "1-2 技能教学必须教玩家按住头像向上滑动释放大招");
            Assert.IsTrue(battleCs.Contains("CreateCompactTaskBanner(prt, skillTip"), "1-2 技能上滑指引框必须随手指常驻显示直到施法完成，绝不中途自动淡出");
            Assert.IsTrue(battleCs.Contains("heartHealHint"), "残血首次且棋盘≥3心珠必须提供非阻塞心珠回血随遇教学");
            Assert.IsTrue(battleCs.Contains("midBattleSealHint"), "敌方首次封珠必须提供非阻塞相邻消除解封随遇教学");
            Assert.IsTrue(battleCs.Contains("bossChargeHint"), "强敌首次蓄力重击必须提供非阻塞心珠保血/护盾压制教学");
            Assert.IsTrue(battleCs.Contains("TutorialEnemyHpFloor"), "1-1 第 1 笔必须接入锁血防天降秒杀");
            Assert.IsTrue(battleCs.Contains("suppressCoachFor1_1Tutor"), "1-1 教学未完前必须抑制 Coach 双气泡叠弹");
            Assert.IsTrue(battleCs.Contains("isStage1_1FirstSummonVictory"), "1-1 首通结算必须屏蔽看视频双倍，聚焦唯一金色首抽主钮");
            Assert.IsTrue(battleCs.Contains("NormalStagesClearedCount() >= 3"), "前 2 关严禁弹出系统订阅弹窗");
            Assert.IsTrue(battleCs.Contains("step1_early_lift_rewind"), "BattleView 必须具备早松手回弹护栏");
            Assert.IsTrue(battleCs.Contains("不要点按"), "BattleView 必须具备轻点不拖瞬时纠偏提示");
            Assert.IsTrue(battleCs.Contains("免费召唤强力 SSR"), "1-1 胜利结算必须直达唯一金色 SSR 首抽主钮");
            Assert.IsTrue(battleCs.Contains("post_1_2_goto_upgrade"), "1-2 胜利结算必须引导体验首次灵宠升级");
            Assert.IsTrue(battleCs.Contains("stage1_3CounterTip"), "1-3 开局必须提供无阻塞火怪怕水克制提示");
            Assert.IsTrue(battleCs.Contains("升级灵宠"), "战败结算必须提供直达养成界面的快捷入口");

            string gachaCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/GachaView.cs"));
            Assert.IsTrue(gachaCs.Contains("FirstSummonEggRing"), "首抽进入抽卡台必须有聚光环+玉手指引金蛋");
            Assert.IsTrue(gachaCs.Contains("带新 SSR 挑战 1-2"), "首抽一键上阵后必须直通 1-2 战斗闭环");

            string petDetailCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/PetDetailView.cs"));
            Assert.IsTrue(petDetailCs.Contains("ArmPostUpgradeQuickBattle"), "灵宠详情页必须支持 1-2 战后极速升级直通 1-3");
            Assert.IsTrue(petDetailCs.Contains("QuickNextBattleCta"), "连升后必须亮起暖金快捷开战按钮");

            string crossPromoCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/HomeCrossPromo.cs"));
            Assert.IsTrue(crossPromoCs.Contains("CrossPromoMinClearedStages = 5"), "买量新客前 5 关严禁展示跳去其他游戏的互导浮窗");
#if UNITY_EDITOR
            Assert.IsFalse(TitleView.ShouldShowCrossPromoForProgress(0));
            Assert.IsFalse(TitleView.ShouldShowCrossPromoForProgress(4));
            Assert.IsTrue(TitleView.ShouldShowCrossPromoForProgress(5));
#endif
            string titleCs = File.ReadAllText(Path.Combine(_unityAssetsRoot, "Scripts/UI/TitleView.cs"));
            Assert.IsTrue(titleCs.Contains("homeCheckinAnchor"), "首次回主页必须优先锚定次日 2 抽签到留存钩子");
        }

        [Test]
        public void Stage1_2SkillTutorial_PrechargesFirstSummonPetToReady()
        {
            var pd = PlayerData.Instance;
            var pull = GachaService.Pull(1, free: true, rng: new Random(42));
            Assert.AreEqual(1, pull.Count);
            string firstPetId = pd.FirstSummonPetId;
            Assert.AreEqual(pull[0].PetId, firstPetId, "账号首抽应持久化记录 FirstSummonPetId");

            if (!pd.IsInTeam(firstPetId))
            {
                pd.RemoveFromTeam(pd.Team[pd.Team.Count - 1]);
                pd.AddToTeam(firstPetId);
            }
            int expectedSlot = -1;
            for (int ti = 0; ti < pd.Team.Count; ti++)
            {
                if (pd.Team[ti] == firstPetId) { expectedSlot = ti; break; }
            }
            Assert.GreaterOrEqual(expectedSlot, 0);

            var ctrl = new BattleController("stage_1_2", pd.Team, rng: () => 0.42);
            int actualSlot = ctrl.PrechargePetSkillForTutorial(expectedSlot);
            Assert.AreEqual(expectedSlot, actualSlot);
            Assert.IsTrue(ctrl.CanCastSkill(actualSlot), "1-2 首秀教学调用预充能后，首抽新宠绝技必须立即可释放");
            Assert.GreaterOrEqual(ctrl.Team[actualSlot].Charge, ctrl.Team[actualSlot].ChargeMax);
        }

        [Test]
        public void FirstAccountSummonGuarantee_GrantsCuratedBurstSSRAndMarksDone()
        {
            var curatedSet = new HashSet<string>(GachaService.FirstSummonCuratedSsrPool);
            var db = BalanceDatabase.Instance;
            int[] seeds = { 1, 7, 13, 42, 99, 256, 1234, 9999 };
            foreach (int seed in seeds)
            {
                PlatformService.Host = new DummyHost();
                PlayerData.Instance.ResetForTest();
                PlayerData.Instance.Load();
                var res = GachaService.Pull(1, free: true, rng: new Random(seed));
                Assert.AreEqual(1, res.Count);
                Assert.AreEqual(3, res[0].Rarity,
                    $"账号首抽无论随机种子({seed})都必须必出精选 SSR(rarity=3) 触发天雷仪式，打造首分钟最高爽点");
                Assert.IsTrue(curatedSet.Contains(res[0].PetId),
                    $"首抽必须落在高爆发精选 SSR 池内，不得抽到纯辅助/第1章免费宠 pet_017（实际={res[0].PetId}）");
                Assert.IsFalse(res[0].PetId == "pet_017", "首抽不得抽到第 1 章通关免费宠 pet_017");
                Assert.IsTrue(PlayerData.Instance.IsTutorialDone("firstSummonGuarantee"));

                // 校验该精选 SSR 进 1-2 释放大招必定打出真实直伤（绝不是 0 伤害纯转珠/满血纯治疗！）
                var pet = db.GetPet(res[0].PetId);
                Assert.IsNotNull(pet);
                var team = new List<string>(PlayerData.Instance.Team);
                team[0] = pet.Id;
                var ctrl = new BattleController("stage_1_2", team, rng: () => 0.5);
                ctrl.PrechargePetSkillForTutorial(0);
                var cast = ctrl.CastSkill(0);
                Assert.IsNotNull(cast);
                Assert.Greater(cast.TotalDamage, 0, $"精选首抽 SSR({pet.Name}) 在 1-2 释放大招必须立刻打出高额直伤");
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
