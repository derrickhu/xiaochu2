using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI;
using PetTower.UI.Battle;
using Studio.TestHarness;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.TestHarness
{
    /// <summary>
    /// 离线纯内存宿主桩：确保体检期间零线上网络请求、零云存档污染、零 PlayerPrefs 写入、零 GM 泄漏。
    /// </summary>
    internal sealed class AuditMockPlatformHost : IPlatformHost
    {
        private readonly Dictionary<string, string> _mem = new Dictionary<string, string>();
        private readonly bool _simulateWeChat;
        public MinigamePlatform? OverridePlatform;
        public bool SimulatedFromSidebar;
        public bool SimulatedShortcutAvailable;

        public AuditMockPlatformHost(bool simulateWeChat)
        {
            _simulateWeChat = simulateWeChat;
        }

        public MinigamePlatform Platform => OverridePlatform ?? (_simulateWeChat ? MinigamePlatform.WeChat : MinigamePlatform.Unknown);
        public bool CanUseBackend => false;
        public bool IsDevtools => false;
        public bool IsMinigame => OverridePlatform.HasValue || _simulateWeChat;
        public bool IsHarmonyOS => false;

        public string GetStorageSync(string key) => _mem.TryGetValue(key, out var v) ? v : "";
        public void SetStorageSync(string key, string value) => _mem[key] = value ?? "";
        public void RemoveStorageSync(string key) => _mem.Remove(key);
        public Task<string> LoginCodeAsync() => Task.FromResult("");
        public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
        public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
            => Task.FromResult(new HttpResponseData { StatusCode = 0, RawText = "", Error = "offline-audit" });
        public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
        public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
        public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
        public DeviceInfoData GetDeviceInfo() => new DeviceInfoData
        {
            Brand = "StudioAudit",
            Model = _simulateWeChat ? "iPhone15Pro-Sim" : "Standard-9x16",
            System = "AuditOS",
            ScreenWidth = Screen.width,
            ScreenHeight = Screen.height,
            Network = "wifi",
        };
        public string GetClientFingerprint() => "studio-audit-offline";
        public void InitHostSdk() { }
        public Task InitHostSdkAsync() => Task.CompletedTask;
        public void ConfigureShare(string title, string timelineTitle, string imagePath, string query) { }
        public void ShareAppMessage(string title, string imagePath, string query) { }
        public void VibrateShort(string type) { }
        public void VibrateLong() { }
        public bool IsSidebarSupported() => Platform == MinigamePlatform.Douyin || Platform == MinigamePlatform.Kuaishou;
        public bool IsLaunchedFromSidebar() => SimulatedFromSidebar;
        public void NavigateToSidebar(Action onOk, Action<string> onFail) => onFail?.Invoke("audit");
        public bool IsDesktopShortcutAvailable() => SimulatedShortcutAvailable;
        public bool IsDesktopShortcutAdded() => false;
        public void AddDesktopShortcut(Action onOk, Action<string> onFail) => onFail?.Invoke("audit");
        public bool IsRecorderSupported() => Platform == MinigamePlatform.Douyin;
        public HostRecorderState GetRecorderState() => new HostRecorderState { Supported = Platform == MinigamePlatform.Douyin, HasVideo = true, DurationSec = 18 };
        public void StartVideoRecording(int maxDurationSec = 120) { }
        public void StopVideoRecording() { }
        public void RecordVideoHighlightClip() { }
        public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail) => onOk?.Invoke();
        public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
        public INativeOverlayHandle BindUserInfoButton(float screenX, float screenY, float screenW, float screenH, Action<HostProfileData> onAuthorized) => null;
        public void ReportDouyinImRank(int floor) { }
        public void CopyToClipboard(string text, Action onSuccess = null, Action onFail = null) => onSuccess?.Invoke();
        public void HideLoadingPage() { }
    }

    /// <summary>
    /// 灵宠消消塔 2 体检启动挂钩：检测到命令行 -studio-audit 参数时自动接管为离线纯净巡检态。
    /// </summary>
    public static class XiaochuAuditBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallOfflineHostIfAuditing()
        {
            if (!DualResAuditRunner.HasCliAuditFlag(out _, out _, out bool simCapsule)) return;
            GameBootstrap.SuppressDirectFirstBattleForAudit = true;
            PlatformService.Host = new AuditMockPlatformHost(simCapsule);
            string[] cliArgs = Environment.GetCommandLineArgs();
            for (int i = 0; i < cliArgs.Length - 1; i++)
            {
                if (cliArgs[i] == "-audit-artcdn-parent" && !string.IsNullOrWhiteSpace(cliArgs[i + 1]))
                {
                    string parentPath = cliArgs[i + 1].TrimEnd('/');
                    AssetLoader.ConfigureCdn("file://" + parentPath, "ArtCdn");
                    Debug.Log($"[XiaochuAudit] BeforeSceneLoad: 已重定向 ArtCdn 至本地离线目录: file://{parentPath}/ArtCdn");
                    break;
                }
            }
            Debug.Log($"[XiaochuAudit] BeforeSceneLoad: 已注入离线纯内存宿主桩 (simulateWeChat={simCapsule})");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LaunchAuditIfRequested()
        {
            if (!DualResAuditRunner.HasCliAuditFlag(out string outDir, out string profile, out bool simCapsule)) return;
            DualResAuditRunner.StartAudit(new XiaochuAuditDriver(), outDir, profile, simCapsule);
        }
    }

    /// <summary>
    /// xiaochu2 全界面 + 全弹窗自动化巡检驱动（薄适配层，核心审计全部复用 com.studio.test-harness）。
    /// </summary>
    public sealed class XiaochuAuditDriver : IGameAuditDriver
    {
        private GameBootstrap _boot;
        private GameObject _activeOverlay;

        public string ProjectName => "xiaochu2 (灵宠消消塔 2 Unity)";

        public IEnumerator WaitUntilGameReady()
        {
            float deadline = Time.realtimeSinceStartup + 15f;
            while (Time.realtimeSinceStartup < deadline)
            {
                _boot = UnityEngine.Object.FindObjectOfType<GameBootstrap>();
                if (_boot != null &&
                    PortraitViewport.PhoneRoot != null &&
                    PortraitViewport.SceneLayer != null &&
                    PortraitViewport.SceneLayer.childCount > 0)
                {
                    // 等待 LoadingOverlay 销毁
                    Transform loading = PortraitViewport.OverlayLayer != null
                        ? PortraitViewport.OverlayLayer.Find("LoadingOverlay")
                        : null;
                    if (loading == null)
                    {
                        break;
                    }
                }
                yield return null;
            }
            yield return null;
            yield return null;
        }

        public RectTransform ResolvePhoneRoot() => PortraitViewport.PhoneRoot;

        public void ConfigureResolutionProfile(string profileName, bool simulateCapsule, float simulatedCapsuleBottomPx)
        {
            // 巡检期间关闭首页自动弹窗，避免污染 home_fresh / home_midgame 截图；三大活动弹窗由专属场景显式巡检
            TitleView.SuppressAutoLiveOffers = true;

            // 若命令行指定了本地 ArtCdn 根目录，将 AssetLoader CDN 指向本地 file://，实现 3ms 内完整加载全部 CDN 美术资产
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-audit-artcdn-parent" && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    string parentPath = args[i + 1].TrimEnd('/');
                    AssetLoader.ConfigureCdn("file://" + parentPath, "ArtCdn");
                    Debug.Log($"[XiaochuAudit] 已重定向 ArtCdn 至本地离线目录: file://{parentPath}/ArtCdn");
                    break;
                }
            }

            if (simulateCapsule && simulatedCapsuleBottomPx > 0f)
            {
                PortraitViewport.SetHostCapsuleBottomPx(simulatedCapsuleBottomPx);
            }
            else
            {
                PortraitViewport.SetHostCapsuleBottomPx(0f);
            }
            PortraitViewport.ApplyFit(true);
            _boot?.RefreshActiveScene();
        }

        public IReadOnlyList<AuditScenario> BuildScenarios()
        {
            var list = new List<AuditScenario>
            {
                // 1. 新手首入态（含 T0 小灵欢迎卷框）
                new AuditScenario
                {
                    Id = "home_fresh",
                    Label = "首页（新手首入态·小灵欢迎）",
                    EnterRoutine = () =>
                    {
                        SeedFreshState();
                        _boot.OpenHome(1);
                        return Empty();
                    },
                    SettleFrames = 14,
                    ExtraWaitSec = 0.35f,
                },
                // 1b. 新手首页第 2 阶段（聚光挖空 + 24K 雕金聚光框精确包覆「开始挑战」+ 翠袖玉手）
                new AuditScenario
                {
                    Id = "home_guide_point",
                    Label = "首页（新手聚光指路·精确框住开始挑战）",
                    EnterRoutine = () =>
                    {
                        var guide = UnityEngine.Object.FindObjectOfType<HomeStartGuideHandle>();
                        if (guide == null)
                        {
                            SeedFreshState();
                            _boot.OpenHome(1);
                            guide = UnityEngine.Object.FindObjectOfType<HomeStartGuideHandle>();
                        }
                        guide?.ForceAdvanceToPointForAudit();
                        return Empty();
                    },
                    SettleFrames = 14,
                    ExtraWaitSec = 0.35f,
                },
                // 2. 首页中后期全功能解锁态
                new AuditScenario
                {
                    Id = "home_midgame",
                    Label = "首页（第 3 章全功能态 · 5宠莲台阵）",
                    EnterRoutine = () =>
                    {
                        SeedMidgameState();
                        _boot.OpenHome(3);
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 2b. 首页回看已全通前章态（验证主按钮仍可直战前章 + 顶部前往最新章直达钮零重叠）
                new AuditScenario
                {
                    Id = "home_cleared_chapter",
                    Label = "首页（已通前章第 2 章重打与跳新章态）",
                    EnterRoutine = () =>
                    {
                        SeedMidgameState();
                        _boot.OpenHome(2);
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 3. 关卡详情弹窗（通过真实点击节点按钮打开）
                new AuditScenario
                {
                    Id = "stage_dialog",
                    Label = "选关详情弹窗（普通/精英）",
                    EnterRoutine = OpenStageDialogRoutine,
                    ExitRoutine = () =>
                    {
                        _boot.OpenHome(3);
                        return Empty();
                    },
                },
                // 3b. Milestone 8: 三星扫荡战利品结算弹窗（连扫 ×3 + 灵宠币/经验/通用碎片陈列）
                new AuditScenario
                {
                    Id = "modal_sweep_result",
                    Label = "扫荡战利品结算弹窗（连扫×3 + 收益陈列）",
                    EnterRoutine = OpenSweepResultModalRoutine,
                    ExitRoutine = () =>
                    {
                        _boot.OpenHome(3);
                        return Empty();
                    },
                    SettleFrames = 8,
                    ExtraWaitSec = 0.20f,
                },
                // 4. 编队准备界面
                new AuditScenario
                {
                    Id = "team_view",
                    Label = "编队界面（5 槽站台 + 灵宠池）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenTeam("stage_3_1");
                        return Empty();
                    },
                },
                // 4b. 编队短按灵宠战术决策浮卡（保留上方 5 槽与敌情可见 + 克制直判 + 三维 + 主动技/队长技 + 一键替换）
                new AuditScenario
                {
                    Id = "team_pet_decision",
                    Label = "编队短按灵宠战术决策浮卡",
                    EnterRoutine = OpenTeamPetDecisionRoutine,
                    ExitRoutine = () =>
                    {
                        var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
                        tv?.ClosePetDecisionSheet();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 4b2. 编队短按已上阵非队长灵宠（验证 4 枚 4× 立体雕金按钮：设为主队长 / 设为副队长 / 养成详情 / 卸下）
                new AuditScenario
                {
                    Id = "team_pet_decision_in_team",
                    Label = "编队浮卡（已上阵4键立体雕金操作坞）",
                    EnterRoutine = OpenTeamPetDecisionInTeamRoutine,
                    ExitRoutine = () =>
                    {
                        var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
                        tv?.ClosePetDecisionSheet();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 4b3. 编队短按 7×6 天元大盘触发宠（验证头部与队长卡显式「7×6大盘」触发说明）
                new AuditScenario
                {
                    Id = "team_pet_decision_7x6",
                    Label = "编队浮卡（7×6天元大盘宠显式说明）",
                    EnterRoutine = OpenTeamPetDecision7x6Routine,
                    ExitRoutine = () =>
                    {
                        var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
                        tv?.ClosePetDecisionSheet();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 4b4. 编队顶栏「一键配队」流派推荐浮窗（4 套双队长方案 + 5 宠头像预览 + 4× 立体雕金「立即换阵」按钮）
                new AuditScenario
                {
                    Id = "team_preset_sheet",
                    Label = "编队一键流派配队推荐浮窗",
                    EnterRoutine = OpenTeamPresetSheetRoutine,
                    ExitRoutine = () =>
                    {
                        var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
                        tv?.ClosePetDecisionSheet();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 4c. 编队界面（仙友助战挂载 + 通天塔赛季共鸣保底）
                new AuditScenario
                {
                    Id = "team_assist_tower",
                    Label = "编队界面（仙友助战条 + 通天塔赛季共鸣）",
                    EnterRoutine = () =>
                    {
                        PlayerData.Instance.ArmFriendAssist(new AssistPetSpec
                        {
                            PetId = "pet_006",
                            Level = 60,
                            Star = 5,
                            OwnerName = "玄冰尊者",
                            OwnerId = "audit_1",
                        });
                        var tStage = TowerService.BuildAndRegisterTowerStage(5, "battle");
                        _boot.OpenTeam(tStage.Id, new BattleLaunchContext { Mode = "tower", StageId = tStage.Id, TowerFloor = 5 });
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        PlayerData.Instance.ClearFriendAssist();
                        return Empty();
                    },
                },
                // 5a. 局内转珠战斗（1-1 宽矮杂兵：专检血条/名匾是否压盖软泥怪主体）
                new AuditScenario
                {
                    Id = "battle_1_1_mob",
                    Label = "战斗界面（1-1 杂兵·木域软泥）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_1_1" });
                        return Empty();
                    },
                    SettleFrames = 14,
                    ExtraWaitSec = 0.40f,
                },
                // 5a2. 局内 1-1 新手拖珠引导态（验证 T0 小灵卷框 + 鎏金流光轨 + 中空玉环 + 翠袖玉手零遮挡）
                new AuditScenario
                {
                    Id = "battle_drag_hint",
                    Label = "战斗界面（1-1 新手拖珠引导态）",
                    EnterRoutine = () =>
                    {
                        SeedFreshState();
                        PlayerData.Instance.MarkTutorialDone("homeStart");
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_1_1" });
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        SeedMidgameState();
                        return Empty();
                    },
                    SettleFrames = 16,
                    ExtraWaitSec = 0.65f,
                },
                // 5b. 局内转珠战斗（2-8 高挑精英/Boss 关 + 0.40s 双帧实机动画活力核验）
                new AuditScenario
                {
                    Id = "battle_view",
                    Label = "战斗界面（2-8 精英·灵鹿医者 + 敌我 HUD）",
                    IsGameplayStage = true,
                    CheckMotionVitality = true,
                    MotionSampleDelaySec = 0.40f,
                    EnterRoutine = () =>
                    {
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_2_8" });
                        return Empty();
                    },
                    SettleFrames = 14,
                    ExtraWaitSec = 0.45f,
                },
                // 5c. L3 交互态：灵宠技能满能就绪态（验证金条/粒子/弹跳箭头不遮挡英雄血量数字）
                new AuditScenario
                {
                    Id = "battle_skill_ready",
                    Label = "战斗实战态（技能满能就绪动效）",
                    EnterRoutine = PrepareSkillReadyStateRoutine,
                    SettleFrames = 12,
                    ExtraWaitSec = 0.35f,
                },
                // 5d. L3 交互态：点击宠物槽弹出技能说明气泡
                new AuditScenario
                {
                    Id = "battle_skill_bubble",
                    Label = "战斗实战态（技能说明气泡）",
                    EnterRoutine = OpenSkillPreviewBubbleRoutine,
                    SettleFrames = 8,
                    ExtraWaitSec = 0.20f,
                },
                // 5e. L3 交互态：真实释放主动技能并验证敌方掉血/飘字/无报错
                new AuditScenario
                {
                    Id = "battle_combat_action",
                    Label = "战斗实战态（真实施法掉血与飘字）",
                    EnterRoutine = CastSkillAndVerifyCombatRoutine,
                    SettleFrames = 10,
                    ExtraWaitSec = 0.30f,
                },
                // 5f. L3 交互态：Boss 狼牙棒挥砸峰帧实拍（验证多级子骨骼挥击零下垂、零半边脑袋、零断片）
                new AuditScenario
                {
                    Id = "battle_boss_attack",
                    Label = "战斗实战态（Boss 狼牙棒挥砸攻击帧）",
                    IsGameplayStage = true,
                    EnterRoutine = PoseBossAttackPeakRoutine,
                    ExitRoutine = ResetBossAttackPoseRoutine,
                    SettleFrames = 6,
                    ExtraWaitSec = 0.12f,
                },
                // 5f2. L3 交互态：5 层全队护盾结界受击涟漪 + 全队增伤/必暴增益 + 怪物眩晕/破防/灼烧显性表情
                new AuditScenario
                {
                    Id = "battle_shield_buff_debuff",
                    Label = "战斗实战态（5宠护盾受击+全队增益+怪物Debuff表情）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleShieldBuffDebuffRoutine,
                    SettleFrames = 6,
                    ExtraWaitSec = 0.12f,
                },
                // 5f3. L3 交互态：血条专属翠玉回血涌升（预告涨血带 + 流光横扫 + 沿血条上升「+」十字，零宠物区遮挡）
                new AuditScenario
                {
                    Id = "battle_heal_bar",
                    Label = "战斗实战态（血条翠玉回血涌升与十字光效）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleHealBarRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.10f,
                },
                // 5f4. L3 交互态：Milestone 2A 顶级转珠机制实拍（6×5 巨型总倍率核爆计 + PAD宠栏实伤滚涨 + 强化/毒/暗黑/轮盘灵珠 + Fever光晕）
                new AuditScenario
                {
                    Id = "battle_pad_mastery",
                    Label = "战斗实战态（巨型总倍率计+宠栏实伤滚涨+特殊灵珠+Fever光晕）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattlePadMasteryRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f4b. L3 交互态：Milestone 3A 灵耀增伤珠「从棋盘一路向上飞射灌注」金焰彗星 + 光柱 + 宠栏/翼冠爆裂实拍
                new AuditScenario
                {
                    Id = "battle_star_surge",
                    Label = "战斗实战态（灵耀增伤珠金焰彗星升空灌注特效）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleStarSurgeRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f5. L3 交互态：Milestone 2A 乾坤大盘 7×6=42格实拍（验证 7×6 网格严丝合缝 + 紫金总倍率核爆计 + 实机动画活力）
                new AuditScenario
                {
                    Id = "battle_7x6_ecology",
                    Label = "战斗实战态（乾坤大盘 7×6=42格 + 六大特殊灵珠生态）",
                    IsGameplayStage = true,
                    CheckMotionVitality = true,
                    MotionSampleDelaySec = 0.40f,
                    EnterRoutine = PrepareBattle7x6EcologyRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f6. L3 交互态：Milestone 2B 0.75s UR 灵宠动漫奥义 Cut-in 定格帧实拍
                new AuditScenario
                {
                    Id = "battle_ur_cutin",
                    Label = "战斗实战态（UR 灵宠 4 拍斜切空间裂隙电影奥义定格）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleUrCutinRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f5b. L3 交互态：非 UR 技能「零横幅原位卡槽跃起 + 能量直连 + 无框战术飞印」定格帧实拍
                new AuditScenario
                {
                    Id = "battle_inplace_skill",
                    Label = "战斗实战态（非 UR 技能零横幅原位卡槽跃起与无框战术飞印）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleInPlaceSkillRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f6a. L3 交互态：Milestone 5 10连+「天元破界」全屏特写终结技定格帧实拍
                new AuditScenario
                {
                    Id = "battle_zenith_finisher",
                    Label = "战斗实战态（10连+ 天元破界全屏特写终结技）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleZenithFinisherRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 4,
                    ExtraWaitSec = 0.12f,
                },
                // 5f6a2. L3 交互态：Milestone 8 AI 天机指路鎏金轨迹 + 荆棘灵珠 + 2×2 仙雾云团 + 首领 50% 锁血与 2 层晶盾
                new AuditScenario
                {
                    Id = "battle_phase8_route_hazards",
                    Label = "战斗实战态（AI天机指路+荆棘+仙雾+首领50%锁血晶盾）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattlePhase8RouteHazardsRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 6,
                    ExtraWaitSec = 0.16f,
                },
                // 5f6b. L3 交互态：5 宠头像区伤害汇总 + 回合总伤害压测（专检头像区飘字零堆叠、清晰可读）
                new AuditScenario
                {
                    Id = "battle_float_pet_recap",
                    Label = "战斗飘字压测（5宠头像区伤害汇总 + 回合总伤害）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleFloatPetRecapRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 14,
                    ExtraWaitSec = 0.36f,
                },
                // 5f6c. L3 交互态：满屏连击多段伤害 + 暴击徽章 + 多状态公告 + 己方回血盾挡压测
                new AuditScenario
                {
                    Id = "battle_float_barrage",
                    Label = "战斗飘字压测（满屏连击爆发+多状态+回血盾挡）",
                    IsGameplayStage = true,
                    EnterRoutine = PrepareBattleFloatBarrageRoutine,
                    ExitRoutine = ClearBattlePadShowcaseRoutine,
                    SettleFrames = 12,
                    ExtraWaitSec = 0.28f,
                },
                // 5f7. L3 交互态：Milestone 3A 同屏 3 怪多目标战术波次 + 独立迷你血条/CD + 旋转鎏金锁敌准星实拍 + 0.40s 活力核验
                new AuditScenario
                {
                    Id = "battle_multi_enemy",
                    Label = "战斗实战态（3-1 同屏3怪多目标阵列+鎏金锁敌准星）",
                    IsGameplayStage = true,
                    CheckMotionVitality = true,
                    MotionSampleDelaySec = 0.40f,
                    EnterRoutine = () =>
                    {
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_3_1" });
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        // 恢复至 2-8 供后续结算与敌情弹窗场景沿用
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_2_8" });
                        return Empty();
                    },
                    SettleFrames = 14,
                    ExtraWaitSec = 0.35f,
                },
                // 5g. Style A 战斗胜利结算页（三星礼赞 + 战利品陈列 + 双倍视频 CTA）
                new AuditScenario
                {
                    Id = "battle_victory",
                    Label = "战斗胜利结算页（Style A 青玉鎏金）",
                    EnterRoutine = ShowBattleVictoryAuditRoutine,
                    SettleFrames = 14,
                    ExtraWaitSec = 0.55f,
                },
                // 5h. Style A 战斗失利结算页（3/3 满配额：战局复盘 + 成长快捷栏 + 3珠原地复活旗舰卡）
                new AuditScenario
                {
                    Id = "battle_defeat",
                    Label = "战斗失利结算页（3/3 原地复活）",
                    EnterRoutine = ShowBattleDefeatAuditRoutine,
                    SettleFrames = 10,
                    ExtraWaitSec = 0.25f,
                },
                // 5h2. Style A 战斗失利结算页（同场第 2 次战败：余 2/3，验证不锁单场 1 次 + 已续命角标）
                new AuditScenario
                {
                    Id = "battle_defeat_revive_mid",
                    Label = "战斗失利结算页（同场续命后余 2/3）",
                    EnterRoutine = ShowBattleDefeatMidAuditRoutine,
                    SettleFrames = 8,
                    ExtraWaitSec = 0.20f,
                },
                // 5h3. Style A 战斗失利结算页（同场最后 1 次机会：余 1/3 紧迫金焰态）
                new AuditScenario
                {
                    Id = "battle_defeat_revive_last",
                    Label = "战斗失利结算页（最后 1/3 机会态）",
                    EnterRoutine = ShowBattleDefeatLastAuditRoutine,
                    SettleFrames = 8,
                    ExtraWaitSec = 0.20f,
                },
                // 5h4. Style A 战斗失利结算页（3/3 全部用完：0/3 紧凑收口态，零留白断层）
                new AuditScenario
                {
                    Id = "battle_defeat_revive_empty",
                    Label = "战斗失利结算页（今日 0/3 用尽态）",
                    EnterRoutine = ShowBattleDefeatEmptyAuditRoutine,
                    ExitRoutine = CloseBattleSettlementAuditRoutine,
                    SettleFrames = 8,
                    ExtraWaitSec = 0.20f,
                },
                // 6. 战斗内敌情详情弹窗（真实点击 EnemyHitZone 打开）
                new AuditScenario
                {
                    Id = "battle_enemy_detail",
                    Label = "战斗敌情详情弹窗",
                    EnterRoutine = () =>
                    {
                        var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                        if (bv != null)
                        {
                            var btns = bv.GetComponentsInChildren<Button>(false);
                            for (int i = 0; i < btns.Length; i++)
                            {
                                if (btns[i].name == "EnemyHitZone")
                                {
                                    btns[i].onClick.Invoke();
                                    break;
                                }
                            }
                        }
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 6b. 战斗内敌情详情弹窗（满载破防/灼烧/眩晕/蓄力/十字铁壁/全队增伤压力态，验零重叠零英文泄漏）
                new AuditScenario
                {
                    Id = "battle_enemy_detail_stress",
                    Label = "战斗敌情详情弹窗（多状态破防蓄力满载态）",
                    EnterRoutine = () =>
                    {
                        var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                        bv?.ShowAuditRichEnemyDetailStress();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 6c. 4× 雕金转珠灵能倒计时条 + 全新分色回合状态胶囊 + 五宠充能条巡检态
                new AuditScenario
                {
                    Id = "battle_drag_bar",
                    Label = "战斗转珠灵能条与状态胶囊",
                    EnterRoutine = () =>
                    {
                        var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                        bv?.ShowAuditDragBarShowcase();
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                        bv?.ClearAuditPadShowcase();
                        return Empty();
                    },
                    SettleFrames = 10,
                    ExtraWaitSec = 0.20f,
                },
                // 6d. 4× 全局鎏金 Toast 绶带在主城开阔视野区实拍（验证零撞侧栏/节点 + 双分辨率居中）
                new AuditScenario
                {
                    Id = "home_toast_ribbon",
                    Label = "全局鎏金Toast绶带提示",
                    EnterRoutine = () =>
                    {
                        _boot.OpenHome(3);
                        UiTooltipKit.ShowToast("扫荡完成！灵宠币 +420 · 通用碎片 +2", duration: 5.0f, explicitTone: ToastTone.Gold);
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        UiTooltipKit.DismissToast();
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                // 7a. 灵宠召唤界面
                new AuditScenario
                {
                    Id = "gacha_view",
                    Label = "灵宠召唤界面",
                    EnterRoutine = () =>
                    {
                        _boot.OpenGacha();
                        return Empty();
                    },
                },
                // 7b. 五幕召唤仪式高潮态（逆袭变彩天雷 + 双八卦阵 + 星爆）
                new AuditScenario
                {
                    Id = "gacha_ceremony_peak",
                    Label = "灵宠召唤五幕仪式高潮态（逆袭变彩）",
                    EnterRoutine = TriggerGachaCeremonyPeakRoutine,
                    SettleFrames = 10,
                    ExtraWaitSec = 0.25f,
                },
                // 7c. UR/SSR 绝世全屏特写演出态
                new AuditScenario
                {
                    Id = "gacha_ssr_spotlight",
                    Label = "灵宠召唤绝世全屏特写态（UR/SSR）",
                    EnterRoutine = TriggerGachaSpotlightRoutine,
                    SettleFrames = 10,
                    ExtraWaitSec = 0.25f,
                },
                // 7d. L3 交互态：真实执行十连召唤并巡检 10 卡揭晓结算屏
                new AuditScenario
                {
                    Id = "gacha_ten_result",
                    Label = "灵宠召唤实战态（十连揭晓结果屏）",
                    EnterRoutine = TriggerGachaTenPullResultRoutine,
                    SettleFrames = 14,
                    ExtraWaitSec = 0.45f,
                },
                // 7e. 单抽品质卡片结果态（验证单抽重复/新宠统一走四阶品质色大卡框）
                new AuditScenario
                {
                    Id = "gacha_single_result",
                    Label = "灵宠召唤单抽品质卡（SSR紫卡框复检）",
                    EnterRoutine = () =>
                    {
                        var gv = UnityEngine.Object.FindObjectOfType<GachaView>();
                        gv?.ShowAuditSingleResultPreview(rarity: 3, duplicate: true);
                        return Empty();
                    },
                    SettleFrames = 10,
                    ExtraWaitSec = 0.25f,
                },
                // 8. 灵宠图鉴界面
                new AuditScenario
                {
                    Id = "codex_view",
                    Label = "灵宠图鉴界面",
                    EnterRoutine = () =>
                    {
                        _boot.OpenCodex();
                        return Empty();
                    },
                },
                // 9. 灵宠详情养成界面
                new AuditScenario
                {
                    Id = "pet_detail_view",
                    Label = "灵宠详情与升星界面",
                    EnterRoutine = () =>
                    {
                        var team = PlayerData.Instance.Team;
                        string petId = team.Count > 0 ? team[0] : BalanceDatabase.Instance.Root.Pets[0].Id;
                        _boot.OpenPetDetail(petId, () => _boot.OpenHome(3), preview: false);
                        return Empty();
                    },
                },
                // 9a. 灵宠主动技能升级与升星成长详情弹窗（点击技能卡弹出，双分辨率完整验真）
                new AuditScenario
                {
                    Id = "pet_detail_skill_modal",
                    Label = "灵宠主动技能升级详情弹窗（精通阶梯+★1~★5成长）",
                    EnterRoutine = () =>
                    {
                        var team = PlayerData.Instance.Team;
                        string petId = team.Count > 0 ? team[0] : BalanceDatabase.Instance.Root.Pets[0].Id;
                        _boot.OpenPetDetail(petId, () => _boot.OpenHome(3), preview: false);
                        var dv = UnityEngine.Object.FindObjectOfType<PetDetailView>();
                        dv?.OpenActiveSkillDetailForAudit();
                        return Empty();
                    },
                },
                // 9a2. 灵宠完整档案弹窗（滚动至底部灵印附灵 + 化境潜觉印记，双分辨率严格验收零文字出框）
                new AuditScenario
                {
                    Id = "pet_detail_full_profile",
                    Label = "灵宠完整档案弹窗（灵印附灵+化境潜觉零出框复检）",
                    EnterRoutine = () =>
                    {
                        var team = PlayerData.Instance.Team;
                        string petId = team.Count > 0 ? team[0] : BalanceDatabase.Instance.Root.Pets[0].Id;
                        _boot.OpenPetDetail(petId, () => _boot.OpenHome(3), preview: false);
                        var dv = UnityEngine.Object.FindObjectOfType<PetDetailView>();
                        dv?.OpenFullProfileForAudit();
                        return Empty();
                    },
                },
                // 9b. 灵宠详情全景验证（玄冰龙皇 pet_006 视觉等高归一化主角占比复检）
                new AuditScenario
                {
                    Id = "pet_detail_binglong",
                    Label = "灵宠详情全景（玄冰龙皇巨幅主角占比复检）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenPetDetail("pet_006", () => _boot.OpenHome(3), preview: false);
                        return Empty();
                    },
                },
                // 9b2. 灵宠详情全景验证（锋芒剑姬 pet_002 烈焰UR大徽章+三圆皮肤/3D外观预留位复检）
                new AuditScenario
                {
                    Id = "pet_detail_jianji",
                    Label = "灵宠详情全景（锋芒剑姬UR烈焰大徽章+三圆外观列）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenPetDetail("pet_002", () => _boot.OpenHome(3), preview: false);
                        return Empty();
                    },
                },
                // 9c. 灵宠详情全景验证（雷纹玉蝉 pet_013 零裁切完整全身立绘）
                new AuditScenario
                {
                    Id = "pet_detail_cicada",
                    Label = "灵宠详情全景（雷纹玉蝉零裁切复检）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenPetDetail("pet_013", () => _boot.OpenHome(3), preview: true);
                        return Empty();
                    },
                },
                // 10. 商店 - 每日特惠礼包页（赤焰/月华/云霞多风格陈列）
                new AuditScenario
                {
                    Id = "shop_deals",
                    Label = "珍宝阁（特惠多风格礼包页）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenShop("deals", () => _boot.OpenHome(3));
                        return Empty();
                    },
                },
                // 11. 商店 - 霓裳华阁（全屏四风格换装时装屋 + 属性/祝福 + 免费试穿）
                new AuditScenario
                {
                    Id = "shop_skin",
                    Label = "珍宝阁（霓裳华阁全屏时装屋）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenShop("skin", () => _boot.OpenHome(3));
                        return Empty();
                    },
                },
                // 12. 商店 - 灵宠碎片页（智能克制推荐 + 四阶品质边框 + L3 实机连点购买零回顶门禁）
                new AuditScenario
                {
                    Id = "shop_shard",
                    Label = "珍宝阁（碎片与智能克制推荐页）",
                    EnterRoutine = VerifyShopShardScrollAndRapidBuyRoutine,
                },
                // 13. 商店 - 通天宝库页（每周限购宝匣 + 阶梯折扣）
                new AuditScenario
                {
                    Id = "shop_honor",
                    Label = "珍宝阁（通天宝库页）",
                    EnterRoutine = () =>
                    {
                        _boot.OpenShop("honor", () => _boot.OpenHome(3));
                        return Empty();
                    },
                },
                // 13. 五行秘境
                new AuditScenario
                {
                    Id = "secret_realm",
                    Label = "五行秘境界面",
                    EnterRoutine = () =>
                    {
                        _boot.OpenSecretRealm();
                        return Empty();
                    },
                },
                // 14. 通天塔
                new AuditScenario
                {
                    Id = "tower_view",
                    Label = "通天塔界面",
                    EnterRoutine = () =>
                    {
                        _boot.OpenTower();
                        return Empty();
                    },
                },
                // 15-20. 全局高频弹层（基于首页拉起，逐个干净销毁；每日任务附 L3 领奖保位实测）
                MakeOverlayScenario("modal_checkin", "七日签到弹窗", OverlayKind.Checkin),
                new AuditScenario
                {
                    Id = "modal_daily_quest",
                    Label = "每日任务弹窗",
                    EnterRoutine = VerifyDailyQuestScrollRebuildRoutine,
                    ExitRoutine = () =>
                    {
                        CloseActiveOverlay();
                        return Empty();
                    },
                },
                // 15c-15e. 仙灵荣光榜四榜全屏大厅 + 5 宠阵容名片 + 冲榜进度奖励宝箱（仅测试期注入 Mock，退场立即清空）
                new AuditScenario
                {
                    Id = "modal_rank",
                    Label = "仙灵荣光榜（全屏四榜大厅）",
                    EnterRoutine = OpenRankHallAuditRoutine,
                    SettleFrames = 10,
                    ExtraWaitSec = 0.20f,
                },
                new AuditScenario
                {
                    Id = "modal_rank_weekly",
                    Label = "仙灵荣光榜（本周20人微冲榜与周宝箱）",
                    EnterRoutine = () =>
                    {
                        RankHallView.OpenAuditScope(RankScopeKind.Weekly);
                        return Empty();
                    },
                    SettleFrames = 8,
                    ExtraWaitSec = 0.15f,
                },
                new AuditScenario
                {
                    Id = "modal_rank_card",
                    Label = "仙灵荣光榜（5宠主力阵容名片+抄作业+助战）",
                    EnterRoutine = () =>
                    {
                        RankHallView.OpenAuditTopPlayerCard();
                        return Empty();
                    },
                    SettleFrames = 8,
                    ExtraWaitSec = 0.15f,
                },
                new AuditScenario
                {
                    Id = "modal_rank_rewards",
                    Label = "仙灵荣光榜（四榜24档冲榜奖励）",
                    EnterRoutine = () =>
                    {
                        RankHallView.OpenAuditProgressRewards();
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        RankHallView.CloseAuditSubModals();
                        RankCloudService.Instance.SetAuditMockBoards(null);
                        CloseActiveOverlay();
                        return Empty();
                    },
                    SettleFrames = 8,
                    ExtraWaitSec = 0.15f,
                },
                MakeOverlayScenario("modal_stamina", "体力恢复弹窗", OverlayKind.Stamina, "10"),
                MakeOverlayScenario("modal_currency_source", "货币获取途径弹窗", OverlayKind.CurrencySource, "lingyu"),
                MakeOverlayScenario("modal_game_club", "微信游戏圈福利弹窗", OverlayKind.GameClub),
                MakeOverlayScenario("modal_chapter_reward_progress", "章节通关宝箱弹窗（进行中·第3章）", OverlayKind.ChapterReward, "3"),
                MakeOverlayScenario("modal_chapter_reward_claimed", "章节通关宝箱弹窗（已收全·第1章）", OverlayKind.ChapterReward, "1"),
                MakeOverlayScenario("modal_offer_newbie", "新人限时活动（初遇仙礼·赤焰朱金）", OverlayKind.LiveOffer, "newbie"),
                MakeOverlayScenario("modal_offer_stuck", "触发式活动（五行破局锦囊·月华银霜）", OverlayKind.LiveOffer, "stuck"),
                MakeOverlayScenario("modal_offer_vault", "触发式活动（破境典藏礼·玄墨鎏金）", OverlayKind.LiveOffer, "vault"),
                MakeOverlayScenario("modal_catchup_hub", "新秀追赶加速与7步养成目标弹窗", OverlayKind.CatchupHub),
                MakeOverlayScenario("modal_demon_descent", "限时魔神降临高难首领弹窗", OverlayKind.DemonDescent, "descent_demon"),
                MakeOverlayScenario("modal_demon_descent_speedboard", "限时魔神降临极速战报抄作业浮窗", OverlayKind.DemonDescent, "speedboard"),
                MakeOverlayScenario("modal_settings", "系统设置弹窗", OverlayKind.Settings),
                // 抖音渠道专项视觉验收（验证右翼侧边栏+桌面、零游戏圈、侧边栏福利弹窗、添加桌面弹窗）
                new AuditScenario
                {
                    Id = "home_douyin",
                    Label = "抖音首页（右翼侧边栏+桌面·零游戏圈）",
                    EnterRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = MinigamePlatform.Douyin;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = true;
                        }
                        SeedMidgameState();
                        _boot.OpenHome(3);
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = null;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = false;
                        }
                        return Empty();
                    },
                },
                // 微信首页含「★新作」同厂互推挂件实拍（验证与右翼竖坞同轨紧挂、远离底关切换箭头及庭院 5 宠）
                new AuditScenario
                {
                    Id = "home_cross_promo",
                    Label = "微信首页（含右翼「★新作」同厂互推卡）",
                    EnterRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = MinigamePlatform.WeChat;
                        }
                        SeedMidgameState();
                        MatrixCrossPromoService.ApplyRulesJson(
                            "{\"ok\":true,\"rules\":[{\"rule_id\":1,\"slot\":\"home_float\",\"target_game_key\":\"code_2\",\"target_app_id\":\"wx_audit_demo\",\"badge_text\":\"同厂新作\",\"title\":\"宋江别慌张\",\"subtitle\":\"策略塔防\",\"min_cleared_stage\":1,\"weight\":100}]}");
                        _boot.OpenHome(3);
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        MatrixCrossPromoService.ResetForTest();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = null;
                        }
                        return Empty();
                    },
                    SettleFrames = 12,
                    ExtraWaitSec = 0.25f,
                },
                new AuditScenario
                {
                    Id = "modal_sidebar_douyin",
                    Label = "抖音侧边栏复访福利弹窗（可领态）",
                    EnterRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = MinigamePlatform.Douyin;
                            ah.SimulatedFromSidebar = true;
                            ah.SimulatedShortcutAvailable = true;
                        }
                        _boot.OpenHome(3);
                        _activeOverlay = ModalOverlays.Show(OverlayKind.Sidebar, _boot);
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = null;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = false;
                        }
                        return Empty();
                    },
                },
                new AuditScenario
                {
                    Id = "modal_desktop_douyin",
                    Label = "抖音添加到桌面引导弹窗",
                    EnterRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = MinigamePlatform.Douyin;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = true;
                        }
                        _boot.OpenHome(3);
                        _activeOverlay = ModalOverlays.Show(OverlayKind.DesktopShortcut, _boot);
                        return Empty();
                    },
                    ExitRoutine = () =>
                    {
                        CloseActiveOverlay();
                        return Empty();
                    },
                },
                // 27d. 抖音端战斗态（验证右上角「● 录屏」胶囊避让与视觉协调）
                new AuditScenario
                {
                    Id = "battle_douyin_recorder",
                    Label = "抖音端战斗内录屏胶囊",
                    IsGameplayStage = true,
                    EnterRoutine = () =>
                    {
                        CloseActiveOverlay();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = MinigamePlatform.Douyin;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = true;
                        }
                        _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_2_8" });
                        return Empty();
                    },
                    SettleFrames = 8,
                    ExtraWaitSec = 0.25f,
                },
                // 27e. 抖音端胜利结算态（验证「拍抖音 +50」发视频奖励芯片布局与零遮挡）
                new AuditScenario
                {
                    Id = "victory_douyin_share",
                    Label = "抖音端胜利结算拍抖音芯片",
                    EnterRoutine = ShowBattleVictoryAuditRoutine,
                    SettleFrames = 14,
                    ExtraWaitSec = 0.55f,
                    ExitRoutine = () =>
                    {
                        CloseActiveOverlay();
                        var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                        bv?.HideSettlementOverlayForAudit();
                        if (PlatformService.Host is AuditMockPlatformHost ah)
                        {
                            ah.OverridePlatform = null;
                            ah.SimulatedFromSidebar = false;
                            ah.SimulatedShortcutAvailable = false;
                        }
                        return Empty();
                    },
                },
                // 28. 路标选关精英试炼态（真实点击路标节点 + 切换精英试炼赤金朱砂主题）
                new AuditScenario
                {
                    Id = "stage_dialog_elite",
                    Label = "选关详情弹窗（精英试炼赤金态）",
                    EnterRoutine = OpenStageDialogEliteRoutine,
                    ExitRoutine = () =>
                    {
                        _boot.OpenHome(3);
                        return Empty();
                    },
                },
            };
            return list;
        }

        private AuditScenario MakeOverlayScenario(string id, string label, OverlayKind kind, string arg = null)
        {
            return new AuditScenario
            {
                Id = id,
                Label = label,
                EnterRoutine = () =>
                {
                    CloseActiveOverlay();
                    _boot.OpenHome(3);
                    _activeOverlay = ModalOverlays.Show(kind, _boot, arg);
                    return Empty();
                },
                ExitRoutine = () =>
                {
                    CloseActiveOverlay();
                    return Empty();
                },
            };
        }

        private void CloseActiveOverlay()
        {
            if (_activeOverlay != null)
            {
                UnityEngine.Object.Destroy(_activeOverlay);
                _activeOverlay = null;
            }
            if (PortraitViewport.OverlayLayer != null)
            {
                for (int i = PortraitViewport.OverlayLayer.childCount - 1; i >= 0; i--)
                {
                    UnityEngine.Object.Destroy(PortraitViewport.OverlayLayer.GetChild(i).gameObject);
                }
            }
        }

        private IEnumerator PrepareSkillReadyStateRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ctrl = typeof(BattleView).GetField("_ctrl", flags)?.GetValue(bv) as BattleController;
            var petBar = typeof(BattleView).GetField("_petBar", flags)?.GetValue(bv) as BattlePetBarView;
            if (ctrl != null && ctrl.Team != null)
            {
                for (int i = 0; i < ctrl.Team.Count; i++)
                {
                    if (i == 0 || i == 2)
                    {
                        ctrl.Team[i].Charge = ctrl.Team[i].ChargeMax;
                    }
                    else if (i == 1)
                    {
                        ctrl.Team[i].Charge = Mathf.Max(1, ctrl.Team[i].ChargeMax / 2);
                    }
                }
            }
            petBar?.RefreshSkills();
            yield return null;
        }

        private IEnumerator OpenTeamPetDecisionRoutine()
        {
            var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
            if (tv == null) yield break;
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var stage = db.GetStage("stage_3_1");
            string enemyEl = stage != null && stage.Waves.Count > 0 ? stage.Waves[0].Def?.Element : null;
            string counterEl = !string.IsNullOrEmpty(enemyEl) ? db.CounterElementOf(enemyEl) : null;

            string pick = null;
            foreach (var pid in pd.OwnedPetIds)
            {
                if (pd.IsInTeam(pid)) continue;
                var p = db.GetPet(pid);
                if (p == null) continue;
                if (!string.IsNullOrEmpty(counterEl) && p.Element == counterEl)
                {
                    pick = pid;
                    break;
                }
                if (pick == null) pick = pid;
            }
            if (!string.IsNullOrEmpty(pick)) tv.OpenPetDecisionSheet(pick);
            yield return null;
        }

        private IEnumerator OpenTeamPetDecisionInTeamRoutine()
        {
            var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
            if (tv == null) yield break;
            var pd = PlayerData.Instance;
            if (pd.Team.Count >= 2) tv.OpenPetDecisionSheet(pd.Team[1]);
            yield return null;
        }

        private IEnumerator OpenTeamPetDecision7x6Routine()
        {
            var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
            if (tv == null) yield break;
            tv.OpenPetDecisionSheet("pet_010");
            yield return null;
        }

        private IEnumerator OpenTeamPresetSheetRoutine()
        {
            var tv = UnityEngine.Object.FindObjectOfType<TeamView>();
            if (tv == null) yield break;
            tv.OpenTeamPresetSheet();
            yield return null;
        }

        private IEnumerator OpenSkillPreviewBubbleRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            var handlers = bv.GetComponentsInChildren<PetSlotPointerHandler>(false);
            if (handlers != null && handlers.Length > 0)
            {
                var h = handlers[0];
                var ped = new PointerEventData(EventSystem.current) { position = Vector2.zero };
                h.OnPointerDown(ped);
                yield return null;
                h.OnPointerUp(ped);
            }
        }

        private IEnumerator CastSkillAndVerifyCombatRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;

            // 先关闭气泡，再触发真实的技能释放协程，验证战斗数值变化与飘字演出
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var petBar = typeof(BattleView).GetField("_petBar", flags)?.GetValue(bv) as BattlePetBarView;
            var ctrl = typeof(BattleView).GetField("_ctrl", flags)?.GetValue(bv) as BattleController;
            petBar?.DismissPreviewBubble();
            if (ctrl == null || ctrl.Team == null || ctrl.Team.Count == 0) yield break;

            int castIdx = 0;
            for (int i = 0; i < ctrl.Team.Count; i++)
            {
                if (ctrl.CanCastSkill(i)) { castIdx = i; break; }
            }
            ctrl.Team[castIdx].Charge = ctrl.Team[castIdx].ChargeMax;
            var castMethod = typeof(BattleView).GetMethod("CastSkillRoutine", flags);
            if (castMethod != null)
            {
                var routine = castMethod.Invoke(bv, new object[] { castIdx }) as IEnumerator;
                if (routine != null)
                {
                    bv.StartCoroutine(routine);
                }
            }
            // 等待 0.42s 捕获技能横幅/受击/血条变化中的实战帧
            yield return new WaitForSecondsRealtime(0.42f);
            // 等待技能协程基本收尾避免污染后续弹窗
            yield return new WaitForSecondsRealtime(0.65f);
        }

        private IEnumerator PoseBossAttackPeakRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var stage = typeof(BattleView).GetField("_arenaStage", flags)?.GetValue(bv) as BattleArenaStageView;
            stage?.EnemyRig?.SetAuditActionPose(0.46f);
            yield return null;
        }

        private IEnumerator ResetBossAttackPoseRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var stage = typeof(BattleView).GetField("_arenaStage", flags)?.GetValue(bv) as BattleArenaStageView;
            stage?.EnemyRig?.SetAuditActionPose(0f);
            yield return null;
        }

        private IEnumerator PrepareBattleShieldBuffDebuffRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditShieldBuffDebuffShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleHealBarRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditHealBarShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattlePadMasteryRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditPadMasteryShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleStarSurgeRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditStarSurgeShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattle7x6EcologyRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAudit7x6BoardShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleUrCutinRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditUrCutinShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleInPlaceSkillRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditInPlaceSkillShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleZenithFinisherRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditZenithFinisherShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattlePhase8RouteHazardsRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditPhase8RouteAndHazardsShowcase();
            yield return null;
        }

        private IEnumerator OpenSweepResultModalRoutine()
        {
            SeedMidgameState();
            _boot.OpenHome(3);
            yield return null;
            yield return null;

            var title = UnityEngine.Object.FindObjectOfType<TitleView>();
            var db = BalanceDatabase.Instance;
            var stage = db?.GetStage("stage_3_1");
            if (title != null && stage != null)
            {
                var sampleRes = new PlayerData.StageSweepResult
                {
                    Success = true,
                    SweepCount = 3,
                    StaminaCost = 18,
                    Coins = 840,
                    Exp = 660,
                    UniversalShards = 3,
                    FirstWinApplied = true,
                };
                title.ShowSweepResultModal(stage, stage, isElite: false, perStamCost: 6, sampleRes);
            }
        }

        private IEnumerator PrepareBattleFloatPetRecapRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditFloatPetRecapShowcase();
            yield return null;
        }

        private IEnumerator PrepareBattleFloatBarrageRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null) yield break;
            bv.PrepareAuditFloatBarrageShowcase();
            yield return null;
        }

        private IEnumerator ClearBattlePadShowcaseRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv != null) bv.ClearAuditPadShowcase();
            yield return null;
        }

        private IEnumerator TriggerGachaCeremonyPeakRoutine()
        {
            _boot.OpenGacha();
            yield return null;
            var gv = UnityEngine.Object.FindObjectOfType<GachaView>();
            if (gv != null) gv.ShowAuditCeremonyPeakPreview(4);
            yield return null;
        }

        private IEnumerator TriggerGachaSpotlightRoutine()
        {
            _boot.OpenGacha();
            yield return null;
            var gv = UnityEngine.Object.FindObjectOfType<GachaView>();
            if (gv != null) gv.ShowAuditSovereignSpotlightPreview();
            yield return null;
        }

        private IEnumerator TriggerGachaTenPullResultRoutine()
        {
            _boot.OpenGacha();
            yield return null;
            var gv = UnityEngine.Object.FindObjectOfType<GachaView>();
            if (gv == null) yield break;
            var btns = gv.GetComponentsInChildren<Button>(false);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i].name == "TenPull")
                {
                    btns[i].onClick.Invoke();
                    break;
                }
            }
            yield return new WaitForSecondsRealtime(0.18f);
            // 点击跳过动画按钮，直接进入 10 张灵宠揭晓结果页
            btns = gv.GetComponentsInChildren<Button>(false);
            for (int i = 0; i < btns.Length; i++)
            {
                if (btns[i].name == "SkipBtn")
                {
                    btns[i].onClick.Invoke();
                    break;
                }
            }
            yield return new WaitForSecondsRealtime(0.40f);
        }

        private IEnumerator OpenStageDialogRoutine()
        {
            _boot.OpenHome(3);
            yield return null;
            yield return null;

            var title = UnityEngine.Object.FindObjectOfType<TitleView>();
            if (title != null)
            {
                var btns = title.GetComponentsInChildren<Button>(false);
                for (int i = 0; i < btns.Length; i++)
                {
                    if (btns[i].name.StartsWith("Stage_", StringComparison.Ordinal) && btns[i].interactable)
                    {
                        btns[i].onClick.Invoke();
                        break;
                    }
                }
            }
        }

        private IEnumerator OpenStageDialogEliteRoutine()
        {
            SeedMidgameState();
            _boot.OpenHome(3);
            yield return null;
            yield return null;

            var title = UnityEngine.Object.FindObjectOfType<TitleView>();
            if (title != null)
            {
                var btns = title.GetComponentsInChildren<Button>(false);
                for (int i = 0; i < btns.Length; i++)
                {
                    if (btns[i].name.StartsWith("Stage_", StringComparison.Ordinal) && btns[i].interactable)
                    {
                        btns[i].onClick.Invoke();
                        break;
                    }
                }
                yield return null;
                yield return null;
                btns = title.GetComponentsInChildren<Button>(false);
                for (int i = 0; i < btns.Length; i++)
                {
                    if (btns[i].name == "ElitePill" && btns[i].interactable)
                    {
                        btns[i].onClick.Invoke();
                        break;
                    }
                }
            }
        }

        private static IEnumerator Empty()
        {
            yield break;
        }

        private static void SeedFreshState()
        {
            var db = BalanceDatabase.Instance;
            PlayerData.Instance.ResetForTest();
            PlatformService.RemoveStorageSync(CloudConfig.SaveKey);
            PlatformService.RemoveStorageSync(CloudConfig.SaveBackupKey);
            PlayerData.Instance.Load();
            PlayerData.Instance.Raw.Stamina.Value = 100;
            PlayerData.Instance.Save();
            _ = db;
        }

        private static void SeedMidgameState()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var raw = pd.Raw;

            // 通关第 1、2 章全部关卡 + 第 3 章前两关（完整解锁编队/精英/召唤/秘境/通天塔/商店）
            foreach (var st in db.Root.Stages)
            {
                if (st.Chapter <= 2 || st.Id == "stage_3_1" || st.Id == "stage_3_2")
                {
                    raw.Stars[st.Id] = 3;
                }
            }

            // 标记引导与全部功能解锁通告完成，确保中后期巡检直达纯净常规功能界面
            string[] tuts =
            {
                "homeStart", "dragHint", "freeDragHint", "wave2FreePractice", "skillHint", "firstSummonGuarantee", "teamIntro", "teamOrb", "teamOrbCoach", "counterCoach",
                "comboHint", "counterHint", "skillIntro", "starOrbHint", "heartHealHint", "midBattleSealHint", "bossChargeHint",
                "featureNoticeSeed"
            };
            foreach (var t in tuts) raw.Tutorial[t] = true;
            if (db.Root.Defaults?.FeatureGates != null)
            {
                foreach (var g in db.Root.Defaults.FeatureGates.Values)
                {
                    if (g != null && !string.IsNullOrEmpty(g.NoticeFlag))
                    {
                        raw.Tutorial[g.NoticeFlag] = true;
                    }
                }
            }

            // 填充多只不同稀有度/属性的灵宠与饱满数值（刻意测大数字展示是否撑爆胶囊！）
            int count = Mathf.Min(12, db.Root.Pets.Count);
            raw.Team.Clear();
            for (int i = 0; i < count; i++)
            {
                var pet = db.Root.Pets[i];
                raw.OwnedPets[pet.Id] = new OwnedPetData
                {
                    Level = 15 + i * 2,
                    Star = Mathf.Clamp(1 + (i % 4), 1, 5),
                    Shards = 25 + i * 5,
                };
                if (raw.Team.Count < 5) raw.Team.Add(pet.Id);
            }

            raw.Coins = 128650;
            raw.Lingyu = 2480;
            raw.Tickets = 18;
            raw.Exp = 46800;
            raw.UniversalShards = 65;
            raw.Stamina.Value = 96;
            raw.Checkin.Streak = 3;
            raw.Checkin.TotalDays = 3;
            raw.Tower.BestFloor = 24;
            raw.Tower.RunFloor = 5;
            raw.Tower.Coins = 1850;
            raw.HomeChapter = 3;

            // 预置 1 套已拥有并穿戴的赤焰限定皮肤（用于实拍 2.5D 战场/底部灵宠槽皮肤特效与霓裳 1/5 里程碑可领态）
            // 同时激活 72h 新人初遇窗口与连败 2 次克制推荐，确保商店 4 页与三大活动弹窗完整覆盖
            raw.OwnedSkins.Clear();
            raw.EquippedSkins.Clear();
            raw.OwnedSkins.Add("skin_pet_001_charge");
            raw.EquippedSkins["pet_001"] = "skin_pet_001_charge";
            raw.ShopOps = new ShopLiveOpsData
            {
                NewbieOfferStartMs = ShopLiveOpsService.NowMs() - 3600L * 1000L,
                ConsecutiveFailStage = "stage_3_2",
                ConsecutiveFailCount = 2,
            };
            pd.Save();
        }

        private IEnumerator ShowBattleVictoryAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null)
            {
                _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_2_8" });
                for (int i = 0; i < 6; i++) yield return null;
                bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            }
            bv?.TriggerVictoryOverlayForAudit();
            yield return null;
        }

        private IEnumerator ShowBattleDefeatAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null)
            {
                _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_2_8" });
                for (int i = 0; i < 6; i++) yield return null;
                bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            }
            bv?.TriggerDefeatOverlayForAudit(auditReviveRemaining: 3, auditRevivesUsedInBattle: 0);
            yield return null;
        }

        private IEnumerator ShowBattleDefeatMidAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            bv?.TriggerDefeatOverlayForAudit(auditReviveRemaining: 2, auditRevivesUsedInBattle: 1);
            yield return null;
        }

        private IEnumerator ShowBattleDefeatLastAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            bv?.TriggerDefeatOverlayForAudit(auditReviveRemaining: 1, auditRevivesUsedInBattle: 2);
            yield return null;
        }

        private IEnumerator ShowBattleDefeatEmptyAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            bv?.TriggerDefeatOverlayForAudit(auditReviveRemaining: 0, auditRevivesUsedInBattle: 3);
            yield return null;
        }

        private IEnumerator VerifyShopShardScrollAndRapidBuyRoutine()
        {
            _boot.OpenShop("shard", () => _boot.OpenHome(3));
            for (int f = 0; f < 3; f++) yield return null;

            var shopView = UnityEngine.Object.FindObjectOfType<ShopView>();
            if (shopView != null)
            {
                var sr = shopView.GetComponentInChildren<ScrollRect>(false);
                if (sr != null && sr.content != null)
                {
                    var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                    float maxScroll = Mathf.Max(0f, sr.content.rect.height - (vp != null ? vp.rect.height : 0f));
                    if (maxScroll > 120f)
                    {
                        float targetY = Mathf.Min(560f, maxScroll * 0.85f);
                        UiKit.RestoreVerticalScrollY(sr, targetY);
                        yield return null;
                        float beforeY = sr.content.anchoredPosition.y;

                        // 找到靠下的一张碎片卡并连续点击购买 2 次，验证零销毁原位保位（不回顶）
                        Button targetBuy = null;
                        var allBtns = sr.content.GetComponentsInChildren<Button>(false);
                        for (int i = allBtns.Length - 1; i >= 0; i--)
                        {
                            if (allBtns[i] != null && allBtns[i].gameObject.name == "BuyBtn")
                            {
                                targetBuy = allBtns[i];
                                break;
                            }
                        }

                        if (targetBuy != null)
                        {
                            int coinsBefore = PlayerData.Instance.Coins;
                            targetBuy.onClick.Invoke();
                            yield return null;
                            targetBuy.onClick.Invoke();
                            for (int f = 0; f < 3; f++) yield return null;

                            float afterBuyY = sr != null && sr.content != null ? sr.content.anchoredPosition.y : -1f;
                            if (Mathf.Abs(afterBuyY - beforeY) > 2f)
                            {
                                Debug.LogError($"[ScrollAudit] FAIL shop_shard rapid-buy jumped scroll: before={beforeY:F1}, after={afterBuyY:F1}");
                            }
                            else if (PlayerData.Instance.Coins >= coinsBefore)
                            {
                                Debug.LogError($"[ScrollAudit] FAIL shop_shard rapid-buy did not spend coins: before={coinsBefore}, after={PlayerData.Instance.Coins}");
                            }
                            else
                            {
                                // 再测整树 Refresh() 重建路径（模拟关闭二级弹窗回刷），校验 ScrollViewAutoRefit.Start 绝不回顶
                                shopView.Refresh();
                                for (int f = 0; f < 4; f++) yield return null;
                                var rebuiltSr = shopView.GetComponentInChildren<ScrollRect>(false);
                                float afterRefreshY = rebuiltSr != null && rebuiltSr.content != null ? rebuiltSr.content.anchoredPosition.y : -1f;
                                if (Mathf.Abs(afterRefreshY - beforeY) > 2f)
                                {
                                    Debug.LogError($"[ScrollAudit] FAIL shop_shard Refresh() jumped scroll: before={beforeY:F1}, after={afterRefreshY:F1}");
                                }
                                else
                                {
                                    Debug.Log($"[ScrollAudit] PASS shop_shard: before={beforeY:F1}, rapidBuy={afterBuyY:F1}, afterRefresh={afterRefreshY:F1}, coins={coinsBefore}->{PlayerData.Instance.Coins}");
                                }
                                if (rebuiltSr != null) UiKit.FinalizeScrollLayout(rebuiltSr, snapToTop: true);
                            }
                        }
                    }
                }
            }
            // 清掉 L3 实测购买触发的浮层 Toast，避免残影进入后续 shop_honor / secret_realm 截图
            if (PortraitViewport.FloatLayer != null) UiKit.ClearChildren(PortraitViewport.FloatLayer);
            yield return null;
        }

        private IEnumerator VerifyDailyQuestScrollRebuildRoutine()
        {
            CloseActiveOverlay();
            _boot.OpenHome(3);
            _activeOverlay = ModalOverlays.Show(OverlayKind.DailyQuest, _boot);
            for (int f = 0; f < 3; f++) yield return null;

            if (_activeOverlay != null)
            {
                var sr = _activeOverlay.GetComponentInChildren<ScrollRect>(false);
                if (sr != null && sr.content != null)
                {
                    var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                    float maxScroll = Mathf.Max(0f, sr.content.rect.height - (vp != null ? vp.rect.height : 0f));
                    if (maxScroll > 100f)
                    {
                        float targetY = Mathf.Min(240f, maxScroll * 0.75f);
                        UiKit.RestoreVerticalScrollY(sr, targetY);
                        yield return null;
                        float beforeY = sr.content.anchoredPosition.y;

                        // 找靠下的一条可领取任务点击「领取」触发 ModalOverlays.rebuild()，验证重建后不回顶
                        Button claimBtn = null;
                        var btns = sr.content.GetComponentsInChildren<Button>(false);
                        for (int i = btns.Length - 1; i >= 0; i--)
                        {
                            var b = btns[i];
                            if (b == null) continue;
                            var lbl = b.GetComponentInChildren<Text>(false);
                            if (lbl != null && lbl.text == "领取")
                            {
                                claimBtn = b;
                                break;
                            }
                        }

                        if (claimBtn != null)
                        {
                            claimBtn.onClick.Invoke();
                            for (int f = 0; f < 4; f++) yield return null;
                            var rebuiltSr = _activeOverlay != null ? _activeOverlay.GetComponentInChildren<ScrollRect>(false) : null;
                            float afterY = rebuiltSr != null && rebuiltSr.content != null ? rebuiltSr.content.anchoredPosition.y : -1f;
                            if (Mathf.Abs(afterY - beforeY) > 2f)
                            {
                                Debug.LogError($"[ScrollAudit] FAIL modal_daily_quest claim jumped scroll: before={beforeY:F1}, after={afterY:F1}");
                            }
                            else
                            {
                                Debug.Log($"[ScrollAudit] PASS modal_daily_quest: before={beforeY:F1}, afterRebuild={afterY:F1}");
                            }
                            if (rebuiltSr != null) UiKit.FinalizeScrollLayout(rebuiltSr, snapToTop: true);
                        }
                    }
                }
            }
            if (PortraitViewport.FloatLayer != null) UiKit.ClearChildren(PortraitViewport.FloatLayer);
            yield return null;
        }

        private IEnumerator CloseBattleSettlementAuditRoutine()
        {
            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            bv?.HideSettlementOverlayForAudit();
            yield return null;
        }

        private IEnumerator OpenRankHallAuditRoutine()
        {
            CloseActiveOverlay();
            _boot.OpenHome(3);

            var top = new List<BackendMultiRankRow>
            {
                new BackendMultiRankRow
                {
                    UserId = "audit_1", Name = "玄冰尊者", TowerFloor = 109, StageCleared = 128, StageStars = 384, MaxStageLabel = "16-8",
                    Power = 28640, CodexCount = 48, CodexStars = 192, Likes = 96, AssistCount = 28, WeeklyDelta = 14, LeaderPetId = "pet_006",
                    TeamIds = new List<string> { "pet_006", "pet_002", "pet_008", "pet_013", "pet_022" },
                    TeamLevels = new List<int> { 60, 58, 56, 55, 52 }, TeamStars = new List<int> { 5, 5, 4, 4, 4 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_2", Name = "青莲剑仙", TowerFloor = 86, StageCleared = 112, StageStars = 330, MaxStageLabel = "14-8",
                    Power = 24180, CodexCount = 44, CodexStars = 165, Likes = 64, AssistCount = 19, WeeklyDelta = 11, LeaderPetId = "pet_002",
                    TeamIds = new List<string> { "pet_002", "pet_011", "pet_006", "pet_018", "pet_010" },
                    TeamLevels = new List<int> { 54, 52, 50, 48, 46 }, TeamStars = new List<int> { 5, 4, 4, 3, 3 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_3", Name = "焚天御灵使", TowerFloor = 72, StageCleared = 96, StageStars = 282, MaxStageLabel = "12-8",
                    Power = 21350, CodexCount = 39, CodexStars = 140, Likes = 51, AssistCount = 12, WeeklyDelta = 9, LeaderPetId = "pet_008",
                    TeamIds = new List<string> { "pet_008", "pet_013", "pet_016", "pet_014", "pet_020" },
                    TeamLevels = new List<int> { 50, 48, 46, 45, 42 }, TeamStars = new List<int> { 4, 4, 3, 3, 3 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_4", Name = "玉蝉道友", TowerFloor = 58, StageCleared = 80, StageStars = 234, MaxStageLabel = "10-8",
                    Power = 18420, CodexCount = 34, CodexStars = 118, Likes = 32, AssistCount = 9, WeeklyDelta = 7, LeaderPetId = "pet_013",
                    TeamIds = new List<string> { "pet_013", "pet_006", "pet_011", "pet_010", "pet_023" },
                    TeamLevels = new List<int> { 44, 42, 40, 39, 38 }, TeamStars = new List<int> { 4, 3, 3, 3, 2 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_5", Name = "青云鹤影", TowerFloor = 45, StageCleared = 64, StageStars = 186, MaxStageLabel = "8-8",
                    Power = 15200, CodexCount = 29, CodexStars = 95, Likes = 21, AssistCount = 6, WeeklyDelta = 6, LeaderPetId = "pet_011",
                    TeamIds = new List<string> { "pet_011", "pet_002", "pet_014", "pet_016", "pet_020" },
                    TeamLevels = new List<int> { 38, 36, 35, 34, 32 }, TeamStars = new List<int> { 3, 3, 3, 2, 2 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_6", Name = "云海觅仙", TowerFloor = 31, StageCleared = 48, StageStars = 140, MaxStageLabel = "6-8",
                    Power = 12600, CodexCount = 24, CodexStars = 76, Likes = 14, AssistCount = 4, WeeklyDelta = 4, LeaderPetId = "pet_018",
                    TeamIds = new List<string> { "pet_018", "pet_008", "pet_010", "pet_022", "pet_023" },
                    TeamLevels = new List<int> { 32, 30, 29, 28, 27 }, TeamStars = new List<int> { 3, 2, 2, 2, 2 },
                },
                new BackendMultiRankRow
                {
                    UserId = "audit_7", Name = "归墟鲸歌", TowerFloor = 22, StageCleared = 32, StageStars = 92, MaxStageLabel = "4-8",
                    Power = 10480, CodexCount = 19, CodexStars = 56, Likes = 9, AssistCount = 3, WeeklyDelta = 3, LeaderPetId = "pet_022",
                    TeamIds = new List<string> { "pet_022", "pet_016", "pet_014", "pet_011", "pet_020" },
                    TeamLevels = new List<int> { 26, 25, 24, 22, 21 }, TeamStars = new List<int> { 2, 2, 2, 2, 1 },
                },
            };
            var me = RankCloudService.Instance.BuildMyLocalEntry(18, 8);
            me.Name = "小灵师";
            me.TowerFloor = 14;
            me.WeeklyDelta = 2;
            top.Add(me);

            int myTier = RankCloudService.ComputeDivisionTier(me.Power);
            string myDivName = RankCloudService.DivisionName(myTier);
            int nextPower = RankCloudService.DivisionNextPower(myTier);

            var mockDict = new Dictionary<RankBoardKind, CloudMultiRankResult>();
            foreach (RankBoardKind b in new[] { RankBoardKind.Tower, RankBoardKind.Stage, RankBoardKind.Power, RankBoardKind.Codex })
            {
                mockDict[b] = new CloudMultiRankResult
                {
                    Board = RankCloudService.BoardKey(b),
                    Scope = "tier",
                    Top = top,
                    Self = me,
                    Rank = 8,
                    Total = 68,
                    MyLikes = 18,
                    CohortId = 3,
                    CohortDaysLeft = 12,
                    WeekKey = CatchupLiveOpsService.CurrentBeijingWeekKey(),
                    WeeklyTier = 2,
                    WeeklyBracket = 1,
                    MyTier = myTier,
                    ViewTier = myTier,
                    DivisionName = myDivName,
                    MyDivisionName = myDivName,
                    NextTierPower = nextPower,
                };
            }
            RankCloudService.Instance.SetAuditMockBoards(mockDict);
            _activeOverlay = ModalOverlays.Show(OverlayKind.Rank, _boot, "tier");
            yield return null;
        }
    }
}
