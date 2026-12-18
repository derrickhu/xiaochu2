using System;
using System.Collections;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠消消塔 2 Unity 启动器与全场景/弹层统一路由（实现 IAppRouter）：
    /// - [RuntimeInitializeOnLoadMethod] 兜底自动拉起，任何场景点 Play 都不再蓝屏
    /// - 严格遵循线上启动序：Prewarm -> AwaitStartupSync -> SetAnalyticsUserId -> PlayerData.Load -> TitleView
    /// - 完整支持全量场景（主线/编队/战斗/召唤/图鉴/灵宠详情/商店/五行秘境/通天塔）与全量弹层（签到/日常/总榜/体力/途径/设置/GM）
    /// </summary>
    public sealed class GameBootstrap : MonoBehaviour, IAppRouter
    {
        private static GameBootstrap _instance;

        private GameObject _activeView;
        private Action _refreshActiveCallback;
        private LoadingScreenView _loadingView;
        private bool _initialSaveLoaded;
        private bool _hostLifecycleHooked;
        private bool _wxPrivacyPendingForHome;
        private long _lastHideMs;

        /// <summary>自动化视觉巡检期间保持默认落主页，确保 166 屏基线场景 100% 稳定；真机玩家恒为 false。</summary>
        public static bool SuppressDirectFirstBattleForAudit;

        /// <summary>
        /// 买量零摩擦直达首战判定（对标《智龙迷城》《Royal Match》）：
        /// 品牌全新号（未完成首消 dragHint 且主线 0 通关）冷启完成后 0 点击直入 1-1 实战，
        /// 彻底斩断「欢迎卡 + 隐私弹窗叠弹 + 主页滞留」造成的 41%~50% 首战前流失！
        /// </summary>
        public static bool ShouldAutoEnterFirstBattle(PlayerData pd, bool suppressForAudit = false)
        {
            if (suppressForAudit || pd == null) return false;
            return !pd.IsTutorialDone("dragHint") && pd.NormalStagesClearedCount() == 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootIfMissing()
        {
            if (_instance != null) return;
            var existing = FindObjectOfType<GameBootstrap>();
            if (existing != null)
            {
                _instance = existing;
                return;
            }
            var go = new GameObject("GameBootstrap");
            go.AddComponent<GameBootstrap>();
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            Application.targetFrameRate = 60;

            PortraitViewport.Init(transform, 4.16f, 0f, new Color(0.11f, 0.09f, 0.07f, 1f));
            var db = BalanceDatabase.LoadDefault();
            if (db.Root.Cloud != null)
            {
                AssetLoader.ConfigureCdn(db.Root.Cloud.CdnBaseUrl, db.Root.Cloud.CdnFilePrefix);
            }

            AudioManager.Init(transform);
            AnalyticsService.Instance.Init(AppVersionInfo.RawVersion);
            BackendService.Instance.InitPublishSdk();
            GameManageService.Instance.Init();
            CloudSyncManager.Instance.OnUserIdResolved += OnCloudUserIdResolved;
            PersistService.Instance.OnCloudImported += OnCloudImported;
            Application.logMessageReceived += OnUnityLogMessage;
        }

        private void Start()
        {
            StartCoroutine(BootSequenceRoutine());
        }

        private void Update()
        {
            PortraitViewport.ApplyFit(false);
        }

        private void LateUpdate()
        {
            PortraitViewport.ApplyFit(false);
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (_hostLifecycleHooked) return;
            if (pauseStatus) HandleAppHide();
            else HandleAppShow();
        }

        private void HandleAppHide()
        {
            AudioManager.PauseBgm();
            AudioManager.FlushAudioSettings();
            PlayerData.Instance.FlushDeferredSave();
            _ = CloudSyncManager.Instance.FlushNowAsync("app-hide");
            AnalyticsService.Instance.TrackSessionEnd("app-hide");
            _lastHideMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private void HandleAppShow()
        {
            AudioManager.ResumeBgm();
            if (_lastHideMs > 0)
            {
                long bgMs = Math.Max(0L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _lastHideMs);
                AnalyticsService.Instance.TrackAppShow(bgMs);
            }
            if (_initialSaveLoaded)
            {
                _ = RankCloudService.Instance.SubmitAllBoardsIfDirtyAsync();
                if (_activeView != null && _activeView.name == "TitleView")
                {
                    RefreshActiveScene();
                }
            }
            GameManageService.Instance.OnForeground();
        }

        private void OnApplicationQuit()
        {
            AudioManager.FlushAudioSettings();
            PlayerData.Instance.FlushDeferredSave();
            _ = CloudSyncManager.Instance.FlushNowAsync("app-quit");
            AnalyticsService.Instance.TrackSessionEnd("app-quit");
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
            PersistService.Instance.OnCloudImported -= OnCloudImported;
            CloudSyncManager.Instance.OnUserIdResolved -= OnCloudUserIdResolved;
            Application.logMessageReceived -= OnUnityLogMessage;
        }

        private void OnCloudUserIdResolved(string uid)
        {
            if (!string.IsNullOrEmpty(uid))
            {
                AnalyticsService.Instance.SetUserId(uid);
            }
        }

        private static void OnUnityLogMessage(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
            {
                AnalyticsService.Instance.TrackAppError(condition, type == LogType.Exception ? "unity_exception" : "unity_error", stackTrace);
            }
        }

        private IEnumerator BackgroundTelemetryAndRankLoop()
        {
            int tick = 0;
            while (true)
            {
                yield return new WaitForSecondsRealtime(15f);
                tick++;
                if (AnalyticsService.Instance.PendingCount > 0)
                {
                    _ = AnalyticsService.Instance.FlushAsync("periodic");
                }
                if (tick % 4 == 0 && _initialSaveLoaded)
                {
                    _ = RankCloudService.Instance.SubmitAllBoardsIfDirtyAsync();
                }
            }
        }

        private void OnCloudImported(CloudImportInfo info)
        {
            if (!_initialSaveLoaded || info == null || info.ChangedKeys == null) return;
            if (!info.ChangedKeys.Contains(CloudConfig.SaveKey)) return;
            PlayerData.Instance.ReloadFromStorage($"cloud-import:{info.Reason}");
            // 若因快速冷启先直入了 1-1 首战、随后老玩家滞后云档到达且已有推图进度，自动平滑切回主页避免重打新手关
            if (_activeView != null
                && _activeView.name == "BattleView"
                && string.Equals(info.Reason, "startup-late", StringComparison.Ordinal)
                && PlayerData.Instance.NormalStagesClearedCount() > 0)
            {
                OpenHome();
                return;
            }
            RefreshActiveScene();
        }

        private IEnumerator BootSequenceRoutine()
        {
            AnalyticsService.Instance.TrackBootMilestone("unity_boot_start", 0L);
            BuildLoadingOverlay();
            SetLoadingProgress(0.08f, "正在初始化平台服务...");
            // 统一底图与微信封面 1:1 像素对齐：等待首帧渲染落屏后即可无缝揭开微信封面，由 Unity 驱动动态进度与流光
            yield return null;
            PlatformService.HideWeChatLoadingPage();

            // 必须等待 WX.InitSDK 回调完成再调用 Login / Storage / Share / Lifecycle（对齐 WXBase.cs:54），
            // 同时施加 5s 硬墙钟看门狗 + 异常隔离，绝不因宿主回调丢失而永久卡死在初始化封面。
            System.Threading.Tasks.Task sdkTask = null;
            try
            {
                sdkTask = PlatformService.InitHostSdkAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Boot] InitHostSdkAsync threw: {ex.Message}");
            }
            if (sdkTask != null)
            {
                float sdkDeadline = Time.realtimeSinceStartup + 5f;
                while (!sdkTask.IsCompleted && Time.realtimeSinceStartup < sdkDeadline)
                {
                    yield return null;
                }
                if (!sdkTask.IsCompleted)
                {
                    Debug.LogWarning("[Boot] InitHostSdkAsync wall-clock watchdog triggered (5s), continuing boot");
                }
            }
            AnalyticsService.Instance.TrackBootMilestone("host_sdk_ready");
            if (string.IsNullOrEmpty(AnalyticsService.Instance.Client.LatestLaunchScene)
                && !AnalyticsService.Instance.HasDeferredPaidLaunchAttribution)
            {
                AnalyticsService.Instance.CaptureHostLaunchAttributionIfNeeded(isReengagement: false);
            }

            var db = BalanceDatabase.Instance;
            if (db.Root.Cloud?.ShareTitles != null)
            {
                PlatformService.ConfigureShare(
                    db.Root.Cloud.ShareTitles.AppMessage,
                    db.Root.Cloud.ShareTitles.Timeline,
                    db.Root.Cloud.ShareImageDefault,
                    "from=share&source=menu");
            }
            _hostLifecycleHooked = PlatformService.HookHostLifecycle(HandleAppHide, HandleAppShow);
            CloudSyncManager.Instance.Prewarm();

            SetLoadingProgress(0.24f, "正在连接云端存档...");
            bool hasLocalSave = PersistService.Instance.ExportCloudSnapshot().PayloadKeys.Count > 0;
            int syncBudgetMs = CloudSyncManager.ResolveStartupSyncBudgetMs(hasLocalSave);
            System.Threading.Tasks.Task<CloudStartupSyncResult> syncTask = null;
            try
            {
                syncTask = CloudSyncManager.Instance.AwaitStartupSyncAsync(syncBudgetMs);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Boot] AwaitStartupSyncAsync threw: {ex.Message}");
            }
            CloudStartupSyncResult syncResult = new CloudStartupSyncResult { Status = "cache-only", Reason = "watchdog" };
            if (syncTask != null)
            {
                float syncDeadline = Time.realtimeSinceStartup + (syncBudgetMs / 1000f) + 0.5f;
                while (!syncTask.IsCompleted && Time.realtimeSinceStartup < syncDeadline)
                {
                    yield return null;
                }
                if (syncTask.IsCompleted)
                {
                    syncResult = syncTask.IsFaulted
                        ? new CloudStartupSyncResult { Status = "cache-only", Reason = "exception" }
                        : (syncTask.Result ?? syncResult);
                }
                else
                {
                    Debug.LogWarning("[Boot] AwaitStartupSyncAsync wall-clock watchdog triggered, entering game with local cache");
                }
            }
            AnalyticsService.Instance.TrackBootMilestone("cloud_sync_done", -1L, new System.Collections.Generic.Dictionary<string, object>
            {
                ["sync_status"] = syncResult.Status ?? "unknown",
            });

            SetLoadingProgress(0.62f, "正在载入灵宠档案...");
            string uid = CloudSyncManager.Instance.UserId;
            if (!string.IsNullOrEmpty(uid))
            {
                AnalyticsService.Instance.SetUserId(uid);
            }

            PlayerData.Instance.Load();
            _initialSaveLoaded = true;
            AnalyticsService.Instance.TrackBootMilestone("save_loaded");

            SetLoadingProgress(0.86f, "正在预热界面与音效...");
            UiSprites.PrewarmCommon();
            UiTheme.PrewarmCommonGlyphs();
            yield return null;

            bool autoFirstBattle = ShouldAutoEnterFirstBattle(PlayerData.Instance, SuppressDirectFirstBattleForAudit);
            if (autoFirstBattle && db.Root.Stages != null && db.Root.Stages.Count > 0)
            {
                AssetLoader.PrewarmBattleStageAssets(db.Root.Stages[0]);
            }

            SetLoadingProgress(0.94f, autoFirstBattle ? "正在进入首战..." : "正在展开灵兽世界...");
            yield return null;

            if (autoFirstBattle && db.Root.Stages != null && db.Root.Stages.Count > 0)
            {
                _wxPrivacyPendingForHome = PlatformService.Platform == MinigamePlatform.WeChat;
                OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = db.Root.Stages[0].Id });
                AnalyticsService.Instance.TrackTutorialStep("direct_battle_boot");
                AnalyticsService.Instance.TrackBootMilestone("first_screen_ready", -1L, new System.Collections.Generic.Dictionary<string, object>
                {
                    ["entry"] = "direct_1_1",
                });
            }
            else
            {
                OpenHome();
                AnalyticsService.Instance.TrackBootMilestone("first_screen_ready", -1L, new System.Collections.Generic.Dictionary<string, object>
                {
                    ["entry"] = "home",
                });
            }

            SetLoadingProgress(1f, autoFirstBattle ? "灵兽首战开启" : "进入灵兽世界");
            if (_loadingView != null)
            {
                _loadingView.FadeOutAndDestroy(0.24f);
                _loadingView = null;
            }
            PlatformService.HideWeChatLoadingPage();

            // 微信隐私保护指引延后至离开首战回到主页后触发（绝不在首战或小灵欢迎语音上叠弹截断！）
            yield return null;
            if (!autoFirstBattle && PlatformService.Platform == MinigamePlatform.WeChat && PlayerData.Instance.IsTutorialDone("homeStart"))
            {
                WxPrivacyGate.EnsurePrivacy(this, interactive: true);
            }

            if (!autoFirstBattle)
            {
                AudioManager.PlayMainBgm();
            }
            AudioManager.PrewarmCoreSfx();
            AnalyticsService.Instance.TrackSessionStart(autoFirstBattle ? "direct_1_1" : "main_boot", syncResult.Status);
            _ = GameManageService.Instance.RefreshAsync(true);
            MatrixCrossPromoService.Refresh();
            _ = RefreshProfileAndRankOnBootAsync();
            if (PlatformService.Platform == MinigamePlatform.WeChat || Application.isEditor)
            {
                GameClubWatcher.EnsureBackgroundHook();
            }
            StartCoroutine(IdlePrewarmBattleAndTeamRoutine());
            StartCoroutine(BackgroundTelemetryAndRankLoop());
        }

        /// <summary>
        /// 首页静默空闲分帧预热（严格按玩家下一步最高概率动线排序）：
        /// 1) 编队底图 + 下一关首波敌方 + 上阵 5 宠 + 候选池前 16 只灵宠立绘（点进编队 0ms 直出，绝不被 10 张首页大底图堵住）；
        /// 2) 4 支自定义 WebGL GLSL 战斗 Shader 1×1 透明预编译（消除首次「开始战斗」500~900ms 着色器同步编译卡顿）；
        /// 3) 27 张核心战斗特效表分帧加载进静态缓存（每帧 2 张，不掉帧）；
        /// 4) 其余局外高频页底图（图鉴/详情/召唤/商店/秘境/通天塔）每帧 1 张 Resources.LoadAsync 渐进预热。
        /// </summary>
        private IEnumerator IdlePrewarmBattleAndTeamRoutine()
        {
            yield return new WaitForSecondsRealtime(0.18f);
            AssetLoader.PrewarmTeamAssets();
            yield return StartCoroutine(UiSprites.PrewarmSceneShellRoutine());
            yield return StartCoroutine(BattleMaterials.PrewarmAllRoutine(PortraitViewport.SceneLayer));
            yield return StartCoroutine(FxUberPlayer.PrewarmResourcesRoutine());
            AssetLoader.PrewarmHubAssets();
        }

        private static async System.Threading.Tasks.Task RefreshProfileAndRankOnBootAsync()
        {
            await RankCloudService.EnsureHostProfileAsync();
            await RankCloudService.Instance.SubmitAllBoardsIfDirtyAsync();
        }

        private void BuildLoadingOverlay()
        {
            _loadingView = LoadingScreenView.Create(PortraitViewport.OverlayLayer);
        }

        private void SetLoadingProgress(float ratio, string status)
        {
            if (_loadingView != null) _loadingView.SetProgress(ratio, status);
        }

        private void ReplaceActiveView(GameObject next, Action refreshCallback)
        {
            var old = _activeView;
            _activeView = next;
            _refreshActiveCallback = refreshCallback;
            if (old != null)
            {
                // 立即隐藏旧界面，把层级销毁、LRU 纹理裁剪与 GC 拆到下一帧执行，避免与新界面首帧构建叠加造成点击卡顿
                old.SetActive(false);
                StartCoroutine(DestroyNextFrameRoutine(old));
            }
            // 推进异步加载代际：立刻剪除旧界面已失活卡片的排队下载，让新界面首屏立绘 0ms 独享全部带宽
            AssetLoader.BeginSceneLoadEpoch();
        }

        private static IEnumerator DestroyNextFrameRoutine(GameObject oldView)
        {
            yield return null;
            if (oldView != null) Destroy(oldView);
            // markNonReadable=true 后 CPU 纹理占用减半，放宽 LRU 至 180 张，确保 首页↔编队↔图鉴↔商店 来回切换零重载
            AssetLoader.TrimSceneDynamicTextures(180);
        }

        // ═══════════ IAppRouter 全场景路由 ═══════════

        public void OpenHome(int? chapter = null)
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("TitleView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<TitleView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this, chapter);
            if (_wxPrivacyPendingForHome && PlatformService.Platform == MinigamePlatform.WeChat && !SuppressDirectFirstBattleForAudit)
            {
                _wxPrivacyPendingForHome = false;
                GameCoroutineRunner.Delay(0.15f, () =>
                {
                    if (this != null && gameObject.activeInHierarchy)
                    {
                        WxPrivacyGate.EnsurePrivacy(this, interactive: true);
                    }
                });
            }
        }

        public void OpenTeam(string stageId, BattleLaunchContext customBattle = null)
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("TeamView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<TeamView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this, stageId, customBattle);
        }

        public void OpenBattle(BattleLaunchContext ctx)
        {
            var go = new GameObject("BattleView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<BattleView>();
            ReplaceActiveView(go, null);
            view.Init(this, ctx);
        }

        public void OpenGacha()
        {
            AudioManager.PlayGachaBgm();
            var go = new GameObject("GachaView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<GachaView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this);
        }

        public void OpenCodex()
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("CodexView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<CodexView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this);
        }

        public void OpenPetDetail(string petId, Action onBack = null, bool preview = false)
        {
            var go = new GameObject("PetDetailView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<PetDetailView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this, petId, onBack, preview);
        }

        public void OpenShop(string initialTab = "shard", Action onBack = null)
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("ShopView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<ShopView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this, initialTab, onBack);
        }

        public void OpenSecretRealm()
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("SecretRealmView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<SecretRealmView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this);
        }

        public void OpenTower() => OpenTowerScene(false, false);

        public void OpenTowerScene(bool showBlessAfterWin, bool richBless)
        {
            AudioManager.PlayMainBgm();
            var go = new GameObject("TowerView", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.SceneLayer, false);
            var view = go.AddComponent<TowerView>();
            ReplaceActiveView(go, view.Refresh);
            view.Init(this, showBlessAfterWin, richBless);
        }

        public void OpenOverlay(OverlayKind kind, string arg = null, Action onClosed = null)
        {
            ModalOverlays.Show(kind, this, arg, onClosed);
        }

        public void RefreshActiveScene()
        {
            _refreshActiveCallback?.Invoke();
        }
    }
}
