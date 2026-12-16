using System;
using System.Collections.Generic;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 首页 V2 青绿仙境庭院主线舞台（三层景深活体 5 宠阵 × 无框八玉阶进度细线 × 空中无框关名切换 × 一键开战/编队双联大焦钮）：
    /// - 五行元素全屏无缝仙庭底图（第 1/3 章内置首屏 0ms 青绿竹桥仙庭，其余章节按主属性动态切换水/火/金/土五大仙庭）
    /// - 活体 5 宠三层透视错落阵型（前排居中队长聚光灯 + 中排左右地面队友 + 后排白玉栏杆守望队友，独立呼吸微动 + 点击欢跳）
    /// - 顶匾正下方无框青玉鎏金 8 菱晶进度线 + 终关首领圆形赏赐章（点击任一已解锁菱晶或关名直入详情/精英/扫荡）
    /// - 底部一键开战鎏金大焦钮 + 翡翠编队换阵钮（完整保留终局智能分流与 1-1 新手引导）
    /// </summary>
    public sealed partial class TitleView : MonoBehaviour
    {
        private IAppRouter _router;
        private int _currentChapter = 1;
        private string _selectedStageId;
        private bool _userPickedStage;
        private RectTransform _chromeRoot;
        private RectTransform _stageRoot;
        private RectTransform _dialogRoot;
        private RectTransform _chapterPlaqueRt;
        private float _rightWingTopY;
        private bool _gmTapMounted;
        private bool _dialogEliteMode;

        public void Init(IAppRouter router, int? preferredChapter = null)
        {
            _router = router;
            var disp = PlayerData.Instance.ResolveHomeDisplay(preferredChapter);
            _currentChapter = disp.Chapter;
            _selectedStageId = disp.StageId;
            _userPickedStage = false;
            PlayerData.Instance.SetHomeChapter(_currentChapter);
            PlayerData.Instance.ReportQuest("login", 1, 0, deferSave: true);
            PlayerData.Instance.SaveDeferred(0.5f);
            GameManageService.Instance.GmChanged += OnRemoteGmChanged;
            BuildScene();
        }

        private void OnDestroy()
        {
            GameManageService.Instance.GmChanged -= OnRemoteGmChanged;
            CleanupCrossPromo();
        }

        private void OnRemoteGmChanged()
        {
            // 仅静默挂载隐藏 GM 触发热区，绝不再重建整个首页打断登录首击或关闭已打开的弹窗！
            if (this != null && gameObject.activeInHierarchy) TryMountGmHotspot();
        }

        public void Refresh() => BuildScene();

        private void BuildScene()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);
            _homeStartTargetRt = null;

            // 1. 等比 Cover 铺满无缝全屏青绿/五行仙庭全景底图（第 1/3 章走首包 0ms 直出）
            UiKit.CreateCoverBackground("MapBg", root, ResolveHomeCourtyardBgPath(_currentChapter));

            // 2. 庭院活体 5 宠三层景深展示层 + 灵韵飘萤
            _stageRoot = UiKit.CreateRect("CourtyardStage", root);
            UiKit.Stretch(_stageRoot);
            BuildLivingCourtyardStage();

            // 3. 前景青玉鎏金 HUD 壳层
            _chromeRoot = UiKit.CreateRect("ChromeRoot", root);
            UiKit.Stretch(_chromeRoot);

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            ChromeWidgets.BuildHomeTopBar(_chromeRoot, _router);

            float plaqueTop = 116f + topSafe;
            BuildChapterHeader(_chromeRoot, plaqueTop);
            BuildChapterProgressFilament(_chromeRoot, plaqueTop + 100f);

            _rightWingTopY = plaqueTop + 206f;
            ChromeWidgets.BuildHomeLeftRail(_chromeRoot, _rightWingTopY, _router);
            BuildStageSwitcherHeader(_chromeRoot);
            BuildPrimaryStartCta(_chromeRoot);
            ChromeWidgets.BuildBottomNav(_chromeRoot, BottomTab.Home, _router);
            RefreshCrossPromo();

            // 4. 选关弹窗层
            _dialogRoot = UiKit.CreateRect("DialogRoot", root);
            UiKit.Stretch(_dialogRoot);
            _dialogRoot.gameObject.SetActive(false);

            // 5. 视觉新手引导（1-1 两段式小灵指路 & 多解锁链式底栏高亮 & 场景触发式限时活动）
            if (_homeStartTargetRt != null && !PlayerData.Instance.IsTutorialDone("homeStart"))
            {
                _homeStartGuide = GuideOverlays.ShowHomeStartGuide(root, _homeStartTargetRt);
            }
            else
            {
                bool showedNotice = GuideOverlays.ShowPendingFeatureUnlockChain(root, _router);
                if (!showedNotice && !SuppressAutoLiveOffers)
                {
                    var pd = PlayerData.Instance;
                    long nowMs = ShopLiveOpsService.NowMs();
                    var pendingOffer = ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, nowMs);
                    if (pendingOffer != LiveOfferKind.None)
                    {
                        ShopLiveOpsService.MarkOfferAutoShown(pd, pendingOffer, nowMs);
                        Backend.AnalyticsService.Instance.TrackOfferTrigger(ShopLiveOpsService.OfferKey(pendingOffer), "home_auto", pd.Raw.HomeStageId);
                        string arg = pendingOffer == LiveOfferKind.StuckCounter ? "stuck"
                            : (pendingOffer == LiveOfferKind.MilestoneVault ? "vault" : "newbie");
                        _router.OpenOverlay(OverlayKind.LiveOffer, arg);
                    }
                }
            }
        }

        /// <summary>自动化巡检期间抑制随机自动弹窗，由测试驱动显式打开各活动场景，线上恒为 false。</summary>
        public static bool SuppressAutoLiveOffers;

        private int _gmTapCount;
        private float _gmLastTapTime;
        private RectTransform _homeStartTargetRt;
        private HomeStartGuideHandle _homeStartGuide;

        /// <summary>按 6 大章域解析旧版世界地图底图路径（保留供回归测试兼容引用）。</summary>
        public static string ResolveChapterRegionBgPath(int chapter)
        {
            if (chapter <= 4) return "images/bg/title_screen.jpg";
            if (chapter <= 8) return "subpackages/pkg-scene/images/bg/chapter_region_2.jpg";
            if (chapter <= 12) return "subpackages/pkg-scene/images/bg/chapter_region_3.jpg";
            if (chapter <= 16) return "subpackages/pkg-scene/images/bg/chapter_region_4.jpg";
            if (chapter <= 20) return "subpackages/pkg-scene/images/bg/chapter_region_5.jpg";
            return "subpackages/pkg-scene/images/bg/chapter_region_6.jpg";
        }

        /// <summary>
        /// 按章节主主题解析首页 V2 全屏无缝仙庭底图：
        /// - 标志性青绿仙庭（wood，含第 1/3/8/10/16/18/22 章）走内置首包 0ms 零闪烁直出；
        /// - 其余章节按五行秘域无缝切换晶瀑水庭 / 丹枫炎台 / 云海剑坛 / 苍岩玄门（全渠道共享单套 CDN）。
        /// </summary>
        public static string ResolveHomeCourtyardBgPath(int chapter)
        {
            switch (chapter)
            {
                case 2:
                case 11:
                case 15:
                case 19:
                case 24:
                    return "subpackages/pkg-scene/images/bg/home_courtyard_water.jpg";
                case 4:
                case 12:
                case 14:
                case 20:
                case 23:
                    return "subpackages/pkg-scene/images/bg/home_courtyard_fire.jpg";
                case 5:
                case 9:
                case 17:
                    return "subpackages/pkg-scene/images/bg/home_courtyard_metal.jpg";
                case 6:
                case 7:
                case 13:
                case 21:
                    return "subpackages/pkg-scene/images/bg/home_courtyard_earth.jpg";
                default:
                    return "images/bg/home_courtyard_wood.jpg";
            }
        }

        /// <summary>满关玩家终局智能导流目标分类（彻底消灭通关最高章后的首页断头路）。</summary>
        public enum EndgameCtaKind
        {
            EliteStage,
            DemonDescent,
            ElementTower,
            WeeklyCup,
            TowerClimb,
        }

        public static EndgameCtaKind ResolveEndgameCtaKind(PlayerData pd, out StageDef targetEliteBase)
        {
            targetEliteBase = pd != null ? pd.FindNextUnclearEliteStage() : null;
            if (targetEliteBase != null) return EndgameCtaKind.EliteStage;
            if (pd != null && pd.HasAnyDescentBadge) return EndgameCtaKind.DemonDescent;
            if (pd != null && pd.HasElementTowerProgressLeft) return EndgameCtaKind.ElementTower;
            if (pd != null)
            {
                int crownBit = 1 << Math.Max(0, WeeklyCupService.Tiers.Length - 1);
                if ((pd.WeeklyCupClaimedMask() & crownBit) == 0) return EndgameCtaKind.WeeklyCup;
            }
            return EndgameCtaKind.TowerClimb;
        }

        private StageDef ResolveSelectedStage(out List<StageDef> chapterStages, out List<StageDef> unlockedStages, out StageDef frontierUncleared)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            chapterStages = db.GetStagesOfChapter(_currentChapter) ?? new List<StageDef>();
            unlockedStages = new List<StageDef>(chapterStages.Count);
            for (int i = 0; i < chapterStages.Count; i++)
            {
                if (pd.IsUnlocked(chapterStages[i])) unlockedStages.Add(chapterStages[i]);
            }

            string frontierId = pd.ResolveHomeDisplay(_currentChapter).StageId;
            frontierUncleared = !string.IsNullOrEmpty(frontierId) ? db.GetStage(frontierId) : null;

            StageDef picked = null;
            if (!string.IsNullOrEmpty(_selectedStageId))
            {
                for (int i = 0; i < unlockedStages.Count; i++)
                {
                    if (unlockedStages[i].Id == _selectedStageId) { picked = unlockedStages[i]; break; }
                }
            }
            if (picked == null)
            {
                picked = frontierUncleared ?? (unlockedStages.Count > 0 ? unlockedStages[unlockedStages.Count - 1] : (chapterStages.Count > 0 ? chapterStages[0] : null));
                _selectedStageId = picked != null ? picked.Id : null;
            }
            return picked;
        }

        private void StepSelectedStage(int delta)
        {
            var cur = ResolveSelectedStage(out _, out var unlocked, out _);
            if (cur == null || unlocked.Count <= 1) return;
            int idx = -1;
            for (int i = 0; i < unlocked.Count; i++)
            {
                if (unlocked[i].Id == cur.Id) { idx = i; break; }
            }
            if (idx < 0) return;
            int nextIdx = Mathf.Clamp(idx + delta, 0, unlocked.Count - 1);
            if (nextIdx == idx) return;

            _selectedStageId = unlocked[nextIdx].Id;
            _userPickedStage = true;
            PlayerData.Instance.SetHomeStage(_selectedStageId);
            bool prevSup = SuppressAutoLiveOffers;
            SuppressAutoLiveOffers = true;
            BuildScene();
            SuppressAutoLiveOffers = prevSup;
        }

        private void LaunchStageDirect(StageDef stage)
        {
            _homeStartGuide?.Complete();
            _dialogEliteMode = false;
            MainlineEntry.Open(_router, stage, editTeam: false);
        }

        private void PrepareMainline(StageDef stage)
        {
            _homeStartGuide?.Complete();
            _dialogEliteMode = false;
            MainlineEntry.Open(_router, stage, editTeam: true);
        }

        private static bool ShouldShowTeamCounterDot(PlayerData pd, StageDef stage)
        {
            if (pd == null) return false;
            var db = BalanceDatabase.Instance;
            int cap = Math.Min(5, pd.OwnedPetIds != null ? pd.OwnedPetIds.Count : 0);
            if (pd.Team.Count < cap) return true;
            if (stage == null || db == null || pd.OwnedPetIds == null) return false;

            string counterEl = db.CounterElementOf(stage.Element);
            if (string.IsNullOrEmpty(counterEl)) return false;

            bool teamHasCounter = false;
            for (int i = 0; i < pd.Team.Count; i++)
            {
                var p = db.GetPet(pd.Team[i]);
                if (p != null && p.Element == counterEl) { teamHasCounter = true; break; }
            }
            if (teamHasCounter) return false;

            for (int i = 0; i < pd.OwnedPetIds.Count; i++)
            {
                string pid = pd.OwnedPetIds[i];
                if (pd.IsInTeam(pid)) continue;
                var p = db.GetPet(pid);
                if (p != null && p.Element == counterEl) return true;
            }
            return false;
        }

        public static bool ShouldPrimaryCtaFightSelectedStage(
            bool userPickedStage,
            bool hasNextUncleared,
            bool hasNextChapter,
            bool isFinalChapter) =>
            HomeCourtyardLayout.ShouldPrimaryCtaFightSelectedStage(
                userPickedStage, hasNextUncleared, hasNextChapter, isFinalChapter);

        private void BuildPrimaryStartCta(Transform parent)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var selected = ResolveSelectedStage(out var stages, out _, out var nextUncleared);
            if (stages == null || stages.Count == 0 || selected == null) return;

            string teamPowerStr = RankCloudService.FormatPower(pd.CurrentTeamPower());
            bool teamDot = ShouldShowTeamCounterDot(pd, selected);
            var teamStageTarget = selected;
            Action openTeamAction = () => PrepareMainline(teamStageTarget);

            bool hasNextChapter = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);
            bool isFinalChapter = _currentChapter >= db.Chapters.Count;
            // 任何前章已解锁关卡（含已全通前章的 Boss 关或任意补星关）一律允许主按钮直接开战；前往最新章走顶部专属青玉直达钮
            if (ShouldPrimaryCtaFightSelectedStage(_userPickedStage, nextUncleared != null, hasNextChapter, isFinalChapter))
            {
                var target = (_userPickedStage || nextUncleared == null) ? selected : nextUncleared;
                int cost = StaminaService.StageStaminaCost(target, false, false, db);
                int curStars = pd.StarsOf(target.Id);
                string sub;
                if (curStars >= 3)
                {
                    sub = "点关名可扫荡 · 满星直战";
                }
                else if (nextUncleared == null && curStars > 0)
                {
                    sub = cost == 0 ? $"冲刺三星 · 本章免体力" : $"冲刺三星 · 当前 {curStars}/3 星";
                }
                else
                {
                    sub = cost == 0 ? "一键开战 · 本章免体力" : "一键开战 · 满星可扫荡";
                }
                var capTarget = target;
                _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                    parent,
                    mainLabel: "开始挑战",
                    subLabel: sub,
                    staminaCost: cost,
                    showFreeBadge: cost == 0,
                    isAdvanceChapter: false,
                    onStartTap: () => LaunchStageDirect(capTarget),
                    teamPowerText: teamPowerStr,
                    showTeamBadge: teamDot,
                    onTeamTap: openTeamAction);
            }
            else if (isFinalChapter)
            {
                // 主线全章通关终局智能分流：未破精英关 → 魔神天元首通 → 五行试炼塔 → 每周公平杯 → 通天塔冲百层
                var kind = ResolveEndgameCtaKind(pd, out var nextElite);
                switch (kind)
                {
                    case EndgameCtaKind.EliteStage:
                    {
                        var eliteDef = db.GetOrBuildEliteStage(nextElite);
                        int cost = StaminaService.StageStaminaCost(eliteDef, false, false, db);
                        string sub = $"精英 {nextElite.Chapter}-{nextElite.Index} {nextElite.Name}";
                        var capTarget = nextElite;
                        _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                            parent, "征战精英关", sub, cost, false, isAdvanceChapter: true,
                            onStartTap: () =>
                            {
                                _homeStartGuide?.Complete();
                                if (_currentChapter != capTarget.Chapter)
                                {
                                    _currentChapter = capTarget.Chapter;
                                    pd.SetHomeChapter(_currentChapter);
                                    BuildScene();
                                }
                                _dialogEliteMode = true;
                                OpenStageDialog(capTarget);
                            },
                            teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
                        break;
                    }
                    case EndgameCtaKind.DemonDescent:
                        _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                            parent, "魔神降临 ›", "首通赢限定 UR 碎片 · 化境玄晶", 0, false, isAdvanceChapter: true,
                            onStartTap: () => { _homeStartGuide?.Complete(); _router.OpenOverlay(OverlayKind.DemonDescent); },
                            teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
                        break;
                    case EndgameCtaKind.ElementTower:
                        _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                            parent, "五行试炼塔 ›", $"单色精锐 {pd.ElementTowerTotalCleared()}/{ElementTowerService.TotalFloors}", 0, false, isAdvanceChapter: true,
                            onStartTap: () => { _homeStartGuide?.Complete(); _router.OpenTower(); },
                            teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
                        break;
                    case EndgameCtaKind.WeeklyCup:
                        _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                            parent, "公平排位杯 ›", "本周冲王冠 · 零体力争锋", 0, false, isAdvanceChapter: true,
                            onStartTap: () => { _homeStartGuide?.Complete(); _router.OpenOverlay(OverlayKind.Rank, "cup"); },
                            teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
                        break;
                    default:
                    {
                        int bestFl = pd.Raw.Tower != null ? pd.Raw.Tower.BestFloor : 0;
                        string sub = bestFl > 0 ? $"最高 {bestFl} 层 · 冲刺百层天尊" : "零体力肉鸽 · 冲击通天百层";
                        _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                            parent, "冲刺通天塔 ›", sub, 0, false, isAdvanceChapter: true,
                            onStartTap: () => { _homeStartGuide?.Complete(); _router.OpenTower(); },
                            teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
                        break;
                    }
                }
            }
            else
            {
                var boss = stages[stages.Count - 1];
                int cost = StaminaService.StageStaminaCost(boss, false, false, db);
                _homeStartTargetRt = ChromeWidgets.BuildHomeDualStartCta(
                    parent, "挑战首领", $"{boss.Chapter}-{boss.Index} {boss.Name}", cost, cost == 0, isAdvanceChapter: false,
                    onStartTap: () => LaunchStageDirect(boss),
                    teamPowerText: teamPowerStr, showTeamBadge: teamDot, onTeamTap: openTeamAction);
            }
        }

        private void BuildChapterHeader(Transform parent, float topY)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            string name = db.GetChapterName(_currentChapter);

            const float plaqueW = 568f;
            const float plaqueH = 98f;
            var plaque = UiKit.CreateNamePlaque("ChapterPlaque", parent, name, plate: "scene", width: plaqueW, height: plaqueH, fontSize: 44);
            UiKit.AnchorTop(plaque, topY, plaqueW, plaqueH);
            _chapterPlaqueRt = plaque;
            _gmTapMounted = false;
            TryMountGmHotspot();

            bool hasPrev = _currentChapter > 1;
            bool hasNext = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);

            float arrowX = plaqueW * 0.5f + 48f;
            MountChapterArrow(parent, "PrevChapter", "images/ui/icon/nav_arrow_left.png", -arrowX, topY + 3f, hasPrev, () => ChangeChapter(-1));
            MountChapterArrow(parent, "NextChapter", "images/ui/icon/nav_arrow_right.png", arrowX, topY + 3f, hasNext, () => ChangeChapter(1));
        }

        private void TryMountGmHotspot()
        {
            if (_gmTapMounted || _chapterPlaqueRt == null || !PlatformService.IsGmAllowed) return;
            _gmTapMounted = true;
            var hit = UiKit.CreateImage("GmTap", _chapterPlaqueRt, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)hit.transform);
            var gBtn = hit.gameObject.AddComponent<Button>();
            gBtn.targetGraphic = hit;
            gBtn.transition = Selectable.Transition.None;
            gBtn.onClick.AddListener(() =>
            {
                float now = Time.realtimeSinceStartup;
                if (now - _gmLastTapTime > 2.5f) _gmTapCount = 0;
                _gmLastTapTime = now;
                _gmTapCount++;
                if (_gmTapCount >= 5)
                {
                    _gmTapCount = 0;
                    _router.OpenOverlay(OverlayKind.Gm);
                }
            });
        }

        private static void MountChapterArrow(Transform parent, string name, string iconPath, float xOff, float topY, bool enabled, Action onTap)
        {
            var hit = UiKit.CreateImage(name, parent, new Color(0, 0, 0, 0), raycast: true);
            var rt = UiKit.AnchorTop((RectTransform)hit.transform, topY, 88f, 88f, xOff);
            var ic = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
            ic.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, 80f, 80f);

            var btn = hit.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            if (enabled)
            {
                hit.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.72f);
                    onTap?.Invoke();
                });
            }
            else
            {
                btn.interactable = false;
            }
        }

        private void ChangeChapter(int delta) => JumpToChapter(_currentChapter + delta);

        private void JumpToChapter(int next)
        {
            if (next < 1 || next > BalanceDatabase.Instance.Chapters.Count || next == _currentChapter) return;
            if (!PlayerData.Instance.IsChapterUnlocked(next))
            {
                UiKit.ShowToast($"请先通关第 {next - 1} 章首领解锁第 {next} 章");
                return;
            }
            _currentChapter = next;
            _selectedStageId = null;
            _userPickedStage = false;
            PlayerData.Instance.SetHomeChapter(_currentChapter);
            PlayerData.Instance.ClearHomeStage();
            BuildScene();
        }

        /// <summary>
        /// 顶匾正下方「无框青玉八菱晶进度细线 + 终关首领圆章」（彻底告别厚重黑长条盒子）：
        /// - 8 枚抗锯齿 SDF 玉石菱晶串联本章进度，点击任一已解锁菱晶直达关卡详情/精英/扫荡；
        /// - 细线右端整合终关首领圆形赏赐章（如 2/8 领玄龟），点击直开章节通关宝箱弹层。
        /// </summary>
        private void BuildChapterProgressFilament(Transform parent, float topY)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var selected = ResolveSelectedStage(out var stages, out _, out _);
            if (stages == null || stages.Count == 0) return;

            var band = UiKit.CreateRect("ChapterProgressFilament", parent);
            UiKit.AnchorTop(band, topY, 764f, 96f);

            // 羽化墨青雾霭托底（零硬框、零死黑矩形，紧贴进度线不向下越界，在亮天空上稳定维持 >8:1 清晰对比）
            var mist = UiKit.CreateImage("FilamentMist", band, UiTheme.Hex(0x06161A, 0.72f));
            mist.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)mist.transform, 0f, 4f, 840f, 92f);

            int count = stages.Count;
            const float firstX = -332f;
            const float stepX = 68f; // 8 nodes -> -332 .. +144 (span 476px)
            const float lineY = 6f;
            float spanW = Math.Max(1f, (count - 1) * stepX);
            float trackCenterX = firstX + spanW * 0.5f;

            // 进度轨迹：暗青底影 + 青银主丝线 + 暖金已推进段
            var shadowLine = UiKit.CreateImage("TrackShadow", band, UiTheme.Hex(0x041013, 0.72f));
            shadowLine.sprite = UiKit.WhiteSprite;
            UiKit.AnchorCenter((RectTransform)shadowLine.transform, trackCenterX, lineY - 2f, spanW, 8f);

            var baseLine = UiKit.CreateImage("TrackBase", band, UiTheme.Hex(0xBEE2D6, 0.80f));
            baseLine.sprite = UiKit.WhiteSprite;
            UiKit.AnchorCenter((RectTransform)baseLine.transform, trackCenterX, lineY, spanW, 5f);

            int clearedCount = 0;
            int activeIdx = 0;
            int highestReachedIdx = 0;
            for (int i = 0; i < count; i++)
            {
                if (pd.StarsOf(stages[i].Id) > 0) clearedCount++;
                if (pd.IsUnlocked(stages[i])) highestReachedIdx = i;
                if (selected != null && stages[i].Id == selected.Id) activeIdx = i;
            }
            int litEndIdx = Math.Max(activeIdx, highestReachedIdx);
            if (litEndIdx > 0)
            {
                float fillW = litEndIdx * stepX;
                var fillLine = UiKit.CreateImage("TrackFill", band, UiTheme.Hex(0xFFE076, 1f));
                fillLine.sprite = UiKit.WhiteSprite;
                UiKit.AnchorCenter((RectTransform)fillLine.transform, firstX + fillW * 0.5f, lineY, fillW, 6.5f);
            }

            // 8 枚抗锯齿玉石菱晶节点 + 已通关迷你三星拱冠（保持 Stage_{id} 命名以 100% 兼容自动化测试点击）
            for (int i = 0; i < count; i++)
            {
                var stage = stages[i];
                bool unlocked = pd.IsUnlocked(stage);
                int stars = pd.StarsOf(stage.Id);
                bool isSelected = selected != null && stage.Id == selected.Id;
                float nx = firstX + i * stepX;

                var nodeHit = UiKit.CreateImage($"Stage_{stage.Id}", band, new Color(0, 0, 0, 0), raycast: unlocked);
                var nrt = UiKit.AnchorCenter((RectTransform)nodeHit.transform, nx, 0f, 62f, 92f);

                if (unlocked)
                {
                    var btn = nodeHit.gameObject.AddComponent<Button>();
                    btn.targetGraphic = nodeHit;
                    btn.transition = Selectable.Transition.None;
                    nodeHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.88f;
                    var capStage = stage;
                    btn.onClick.AddListener(() =>
                    {
                        AudioManager.PlaySfx("ui_click", 0.75f);
                        _selectedStageId = capStage.Id;
                        _userPickedStage = true;
                        if (isSelected && !pd.IsTutorialDone("homeStart"))
                        {
                            LaunchStageDirect(capStage);
                            return;
                        }
                        _homeStartGuide?.Complete();
                        _dialogEliteMode = false;
                        OpenStageDialog(capStage);
                    });
                }

                if (isSelected)
                {
                    var activeHalo = UiKit.CreateImage("JewelGlow", nrt, new Color(1.00f, 0.84f, 0.34f, 0.84f));
                    activeHalo.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorCenter((RectTransform)activeHalo.transform, 0f, lineY, 78f, 78f);

                    var dm = UiKit.CreateImage("Jewel", nrt, Color.white);
                    dm.sprite = UiSprites.DiamondJewel(UiTheme.Hex(0xFFDC60), UiTheme.Hex(0xFFFDF0), 2.8f, 64);
                    dm.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)dm.transform, 0f, lineY, 44f, 44f);

                    var tag = UiKit.CreateText("StageTag", nrt, $"{stage.Chapter}-{stage.Index}", 30, UiTheme.Hex(0xFFF0A8), TextAnchor.MiddleCenter, false, true);
                    tag.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.AnchorCenter((RectTransform)tag.transform, 0f, -29f, 92f, 34f);
                    UiKit.AddOutline(tag, UiTheme.Hex(0x061618, 0.98f), 2.6f);
                }
                else if (stars > 0)
                {
                    // 满三星呈翡翠鎏金玉晶，1~2 星呈青蓝玉晶，一眼辨明尚可补星关卡
                    Color fillCol = stars >= 3 ? UiTheme.Hex(0x46E8A8) : UiTheme.Hex(0x52BFE0);
                    Color rimCol = stars >= 3 ? UiTheme.Hex(0xFFE886) : UiTheme.Hex(0xDCF6F0);
                    var dm = UiKit.CreateImage("Jewel", nrt, Color.white);
                    dm.sprite = UiSprites.DiamondJewel(fillCol, rimCol, 2.5f, 64);
                    dm.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)dm.transform, 0f, lineY, 36f, 36f);
                }
                else if (stage.IsBoss || i == count - 1)
                {
                    var dm = UiKit.CreateImage("Jewel", nrt, Color.white);
                    dm.sprite = UiSprites.DiamondJewel(UiTheme.Hex(0xD8483A), UiTheme.Hex(0xFFDE86), 2.6f, 64);
                    dm.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)dm.transform, 0f, lineY, 38f, 38f);
                }
                else
                {
                    var dm = UiKit.CreateImage("Jewel", nrt, Color.white);
                    dm.sprite = UiSprites.DiamondJewel(UiTheme.Hex(0x2C4E52, 0.94f), UiTheme.Hex(0xA8D0C4, 0.86f), 2.2f, 48);
                    dm.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)dm.transform, 0f, lineY, 24f, 24f);
                }

                // 已通关关卡上方嵌 3 枚精雕迷你星冠（拱形排布，满星闪金、欠星留暗槽，绝不遮挡节点）
                if (stars > 0)
                {
                    float starBaseY = isSelected ? lineY + 30f : lineY + 26f;
                    for (int s = 0; s < 3; s++)
                    {
                        float sx = (s - 1) * 16f;
                        float sy = starBaseY + (s == 1 ? 3f : 0f);
                        string starPath = s < stars ? "images/ui/modal/ui_star_lit.png" : "images/ui/modal/ui_star_dim.png";
                        var st = UiKit.CreateSpriteImage($"StageStar_{s}", nrt, starPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                        UiKit.AnchorCenter((RectTransform)st.transform, sx, sy, 18f, 18f);
                    }
                }
            }

            // 右端整合终关首领圆形赏赐章（替代厚重黑条宝箱，一键直开章节首领奖励弹窗！）
            string rewardPetId = db.GetChapterRewardPet(_currentChapter);
            var rewardPet = !string.IsNullOrEmpty(rewardPetId) ? db.GetPet(rewardPetId) : null;
            if (rewardPet != null)
            {
                bool allCleared = count > 0 && clearedCount >= count;
                bool claimable = pd.CanClaimChapterRewardPet(_currentChapter);
                const float medX = 280f;

                var medHit = UiKit.CreateImage("ChapterRewardMedallion", band, new Color(0, 0, 0, 0), raycast: true);
                var mrt = UiKit.AnchorCenter((RectTransform)medHit.transform, medX, -2f, 192f, 108f);

                var medBtn = medHit.gameObject.AddComponent<Button>();
                medBtn.targetGraphic = medHit;
                medBtn.transition = Selectable.Transition.None;
                medHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.92f;
                int capturedChapter = _currentChapter;
                medBtn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    _router.OpenOverlay(OverlayKind.ChapterReward, capturedChapter.ToString());
                });

                var medGlow = UiKit.CreateImage("MedGlow", mrt,
                    claimable ? new Color(1.00f, 0.84f, 0.34f, 0.84f) : new Color(1.00f, 0.84f, 0.42f, 0.54f));
                medGlow.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)medGlow.transform, 0f, 18f, 102f, 102f);

                // 金圈圆章 + 圆形遮罩首领头像
                var ring = UiKit.CreateImage("MedRing", mrt, Color.white);
                ring.sprite = UiSprites.Circle(UiTheme.Hex(0x12262A), claimable ? UiTheme.Hex(0xFFE886) : UiTheme.Hex(0xF6D272), 3.4f, 84);
                var rrt = UiKit.AnchorCenter((RectTransform)ring.transform, 0f, 18f, 68f, 68f);

                var maskGo = new GameObject("MedMask", typeof(RectTransform), typeof(Image), typeof(Mask));
                maskGo.transform.SetParent(rrt, false);
                maskGo.GetComponent<Image>().sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 72);
                maskGo.GetComponent<Mask>().showMaskGraphic = false;
                UiKit.Stretch((RectTransform)maskGo.transform, 5f, 5f, 5f, 5f);

                var bossAv = UiKit.CreateSpriteImage("BossAvatar", maskGo.transform, AssetLoader.PetAvatarPath(rewardPet.Id, 3), preserveAspect: true, fadeInSec: 0.08f, priority: AssetLoadPriority.Immediate);
                UiKit.Stretch((RectTransform)bossAv.transform);

                if (claimable)
                {
                    var dot = UiKit.CreateImage("ClaimDot", rrt, Color.white);
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.4f, 36);
                    var drt = (RectTransform)dot.transform;
                    drt.anchorMin = drt.anchorMax = new Vector2(1f, 1f);
                    drt.pivot = new Vector2(0.5f, 0.5f);
                    drt.anchoredPosition = new Vector2(-4f, -4f);
                    drt.sizeDelta = new Vector2(22f, 22f);
                }

                string rawPetName = rewardPet.Name ?? "首领";
                string shortBoss = rawPetName.Length >= 2 ? rawPetName.Substring(rawPetName.Length - 2, 2) : rawPetName;
                string badgeLabel = claimable
                    ? "可领首领!"
                    : (allCleared ? "✓ 本章全通" : $"{clearedCount}/{count} 领{shortBoss}");
                Color badgeCol = claimable ? UiTheme.Hex(0xFFE882) : (allCleared ? UiTheme.Hex(0xB8FBE4) : UiTheme.Hex(0xFFEEAE));
                var medLbl = UiKit.CreateText("MedLabel", mrt, badgeLabel, 30, badgeCol, TextAnchor.MiddleCenter, false, true);
                medLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.AnchorCenter((RectTransform)medLbl.transform, 0f, -30f, 188f, 38f);
                UiKit.AddOutline(medLbl, UiTheme.Hex(0x061618, 0.98f), 2.5f);
            }

            // 浏览已全通的前置章节且已解锁后续新章时：在上方云天留白带提供一键「前往第 N 章 ›」翡翠直达钮
            // 主按钮继续完整保留「开始挑战」，确保重打/补星与跳新章双向丝滑零阻塞！
            bool chapterAllCleared = count > 0 && clearedCount >= count;
            bool hasNewerChapter = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);
            if (chapterAllCleared && hasNewerChapter)
            {
                int targetCh = Math.Min(db.Chapters.Count, Math.Max(_currentChapter + 1, pd.LatestUnlockedChapter));
                string jumpLabel = targetCh > _currentChapter + 1
                    ? $"前往最新第 {targetCh} 章 ›"
                    : $"前往第 {targetCh} 章 ›";
                const float jumpW = 344f;
                const float jumpH = 64f;

                var jumpHost = UiKit.CreateRect("QuickNextChapterHost", parent);
                var jrt = UiKit.AnchorTop(jumpHost, topY + 110f, jumpW, jumpH);

                var jumpGlow = UiKit.CreateImage("JumpGlow", jrt, new Color(0.32f, 0.94f, 0.72f, 0.40f));
                jumpGlow.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)jumpGlow.transform, 0f, -2f, jumpW + 52f, jumpH + 30f);

                var jumpPlate = UiKit.CreateSpriteImage("QuickNextChapterBtn", jrt, "images/ui/shop/shop_btn_jade.png", preserveAspect: false, raycast: true, sliced: true);
                var jprt = UiKit.Stretch((RectTransform)jumpPlate.transform);
                UiKit.ApplySmartNineSlice(jumpPlate, jumpH, jumpW);
                UiKit.AddShadow(jumpPlate, new Color(0.02f, 0.08f, 0.08f, 0.48f), 0f, -4f);

                var jumpTxt = UiKit.CreateText("Label", jprt, jumpLabel, 30, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)jumpTxt.transform, 16, 4, 16, 4);
                UiKit.AddOutline(jumpTxt, UiTheme.Hex(0x06201A, 0.96f), 2.2f);

                var jumpBtn = jumpPlate.gameObject.AddComponent<Button>();
                jumpBtn.targetGraphic = jumpPlate;
                jumpBtn.transition = Selectable.Transition.None;
                jumpPlate.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.94f;
                int capturedTargetCh = targetCh;
                jumpBtn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.80f);
                    JumpToChapter(capturedTargetCh);
                });
            }
        }

        /// <summary>
        /// 庭院活体 5 宠五层非对称仙庭舞台（2.5D 青绿鎏金法阵 + 五行地灵辉晕 + 斜阳灵光 + 飘樱光萤 + 活体呼吸轻摆/凌空/自主嬉跳/点击浮牌）：
        /// - 后右凌空轻浮守望 + 后左玉阶守卫（中轴敞开石桥山水远景）
        /// - 右翼纵深策应 + 左前贴身先锋（非对称斜弧韵律，告别机械排排坐）
        /// - 前排正中大画幅主队长稳立 2.5D 青绿鎏金仙阵焦点！
        /// </summary>
        private void BuildLivingCourtyardStage()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            if (_stageRoot == null || pd == null) return;

            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            bool isTall = actualH > 2050f;

            // 1. 呼应青绿背景左上天光的柔和斜阳灵束（置于灵宠背后，温暖提亮庭院空间层次）
            var sunBeam = UiKit.CreateImage("CourtyardSunbeam", _stageRoot, new Color(1.00f, 0.96f, 0.78f, 0.22f));
            sunBeam.sprite = UiSprites.SoftRadialAura();
            var sbRt = UiKit.AnchorCenter((RectTransform)sunBeam.transform, -110f, isTall ? 120f : 90f, 740f, 1180f);
            sbRt.localEulerAngles = new Vector3(0f, 0f, -26f);
            var sbPulse = sunBeam.gameObject.AddComponent<HomeCourtyardSealAnim>();
            sbPulse.Target = sbRt;
            sbPulse.Graphic = sunBeam;
            sbPulse.BaseAlpha = 0.22f;
            sbPulse.AlphaAmp = 0.05f;
            sbPulse.ScaleAmp = 0.015f;
            sbPulse.Speed = 0.65f;

            // 2. 轻盈飘樱落瓣 + 上升金翠光萤（置于灵宠背后层，穿梭于石桥云天与青玉庭院间，绝不挡住灵宠面容胸甲！）
            MountCourtyardMotes(_stageRoot, isTall);

            // 3. 收集有效出战灵宠列表（最多 5 只）
            var teamIds = new List<string>(5);
            if (pd.Team != null)
            {
                for (int i = 0; i < pd.Team.Count && teamIds.Count < 5; i++)
                {
                    if (!string.IsNullOrEmpty(pd.Team[i]) && db.GetPet(pd.Team[i]) != null)
                        teamIds.Add(pd.Team[i]);
                }
            }
            if (teamIds.Count == 0 && !string.IsNullOrEmpty(pd.LeaderId)) teamIds.Add(pd.LeaderId);
            if (teamIds.Count == 0) return;

            float ctaBottom = ChromeWidgets.EffectiveBottomNavReserve + 18f;
            float switcherBottom = ctaBottom + 126f + 16f;
            float switcherTopY = -actualH * 0.5f + switcherBottom + 140f;

            var slots = HomeCourtyardLayout.ComputePlacements(teamIds.Count, actualH, switcherTopY);
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                MountLivingCourtyardPet(
                    _stageRoot, i, teamIds[s.TeamIndex],
                    s.X, s.FeetY, s.VisH, s.FlipX, s.IsHero, s.ShadowAlpha, s.Phase, s.HoverAmp);
            }
        }

        private void MountLivingCourtyardPet(
            RectTransform stageRoot, int orderIdx, string petId,
            float x, float feetY, float visH, bool flipX, bool isHero, float shadowAlpha, float phase, float hoverAmp)
        {
            var pd = PlayerData.Instance;
            var petDef = BalanceDatabase.Instance?.GetPet(petId);
            int star = pd.PetStar(petId);
            int level = pd.PetLevel(petId);
            string skinId = pd.EffectiveSkinOf(petId);
            bool isSkin = !string.IsNullOrEmpty(skinId);
            string path = AssetLoader.PetShowcasePath(petId, star, skinId);
            Color elCol = UiTheme.ElementColor(petDef?.Element);

            // 1. 地面灵韵阵台：主队长独享 2.5D 手绘青绿鎏金仙阵 + 柔墨青地底托衬 + 暖阳辉池；队友配柔和五行属性地灵微晕
            if (isHero)
            {
                float sealW = visH * 1.14f;
                float sealH = sealW * (200f / 512f);

                var sealGround = UiKit.CreateImage("HeroSealGround", stageRoot, UiTheme.Hex(0x0B2420, 0.24f));
                sealGround.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)sealGround.transform, x, feetY + 18f, sealW * 0.96f, sealH * 1.08f);

                var sunAura = UiKit.CreateImage("HeroSunAura", stageRoot, new Color(1.00f, 0.90f, 0.50f, 0.42f));
                sunAura.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)sunAura.transform, x, feetY + 18f, visH * 1.24f, visH * 0.36f);

                var seal = UiKit.CreateSpriteImage("HeroSpiritSeal", stageRoot, "images/fx/fx_courtyard_seal.png", preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                seal.color = new Color(1.00f, 0.98f, 0.88f, 0.96f);
                var sealRt = UiKit.AnchorCenter((RectTransform)seal.transform, x, feetY + 20f, sealW, sealH);
                var sealAnim = seal.gameObject.AddComponent<HomeCourtyardSealAnim>();
                sealAnim.Target = sealRt;
                sealAnim.Graphic = seal;
                sealAnim.BaseAlpha = 0.93f;
                sealAnim.AlphaAmp = 0.07f;
                sealAnim.ScaleAmp = 0.022f;
                sealAnim.Speed = 1.35f;

                var elCore = UiKit.CreateImage("HeroElCore", stageRoot, new Color(elCol.r, elCol.g, elCol.b, 0.28f));
                elCore.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)elCore.transform, x, feetY + 12f, visH * 0.68f, visH * 0.20f);
            }
            else
            {
                var elAura = UiKit.CreateImage($"PetElAura_{orderIdx}", stageRoot, new Color(elCol.r, elCol.g, elCol.b, 0.30f));
                elAura.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)elAura.transform, x, feetY + 6f, visH * 0.86f, visH * 0.24f);
            }

            // 2. 紧贴地砖的接地接触阴影（凌空宠略微柔和收小，随悬浮/欢跳实时缩放）
            var shadow = UiKit.CreateImage($"PetShadow_{orderIdx}", stageRoot, new Color(0.03f, 0.09f, 0.08f, shadowAlpha));
            shadow.sprite = UiSprites.GroundShadowOval();
            float shW = visH * (isHero ? 0.60f : (hoverAmp > 0.5f ? 0.54f : 0.66f));
            float shH = Mathf.Max(22f, shW * 0.24f);
            var shRt = UiKit.AnchorCenter((RectTransform)shadow.transform, x, feetY + 4f, shW, shH);

            // 3. 脚底居中轴心的活体灵宠宿主（呼吸拉伸 + 自然微摆 + 凌空轻浮 + 自主偶尔欢跳！）
            float containerH = isSkin ? visH * 1.02f : visH * 1.22f;
            float containerW = containerH * 0.88f;
            float footSink = isSkin ? 0f : -containerH * 0.07f;

            var holder = new GameObject($"CourtyardPet_{orderIdx}_{petId}", typeof(RectTransform));
            holder.transform.SetParent(stageRoot, false);
            var hrt = (RectTransform)holder.transform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0f);
            hrt.anchoredPosition = new Vector2(x, feetY + footSink);
            hrt.sizeDelta = new Vector2(containerW, containerH);

            var art = UiKit.CreateSpriteImage("Art", hrt, path, preserveAspect: true, raycast: false, fadeInSec: 0.08f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)art.transform);

            var anim = holder.AddComponent<HomeCourtyardPetAnim>();
            anim.Target = hrt;
            anim.Shadow = shRt;
            anim.FxParent = stageRoot;
            anim.SparkPos = new Vector2(x, feetY + visH * 0.52f);
            anim.SparkColor = Color.Lerp(elCol, UiTheme.Hex(0xFFE886), 0.45f);
            anim.BaseAnchoredPos = hrt.anchoredPosition;
            anim.BaseShadowScale = Vector3.one;
            anim.FlipSign = flipX ? -1f : 1f;
            anim.Phase = phase;
            anim.BreathAmp = isHero ? 0.024f : 0.020f;
            anim.SwayDeg = isHero ? 1.25f : (hoverAmp > 0.5f ? 2.1f : 1.65f);
            anim.HoverAmp = hoverAmp;
            anim.AutoHopInterval = 5.6f + orderIdx * 1.35f;
            anim.AutoHopTimer = 2.8f + orderIdx * 1.45f;
            hrt.localScale = new Vector3(anim.FlipSign, 1f, 1f);

            // 4. 紧凑躯干交互热区（点击欢快大跳 + 五行金星迸发 + 1.65s 轻盈浮现灵宠名牌，常态零文字遮挡）
            var tapHit = UiKit.CreateImage($"PetTap_{orderIdx}", stageRoot, new Color(0, 0, 0, 0), raycast: true);
            UiKit.AnchorCenter((RectTransform)tapHit.transform, x, feetY + visH * 0.46f, visH * 0.50f, visH * 0.66f);
            var tapBtn = tapHit.gameObject.AddComponent<Button>();
            tapBtn.targetGraphic = tapHit;
            tapBtn.transition = Selectable.Transition.None;
            tapHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.94f;
            string petName = petDef?.Name ?? "灵宠";
            tapBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                anim.PlayHop(big: true);
                SceneFx.SpawnSparkBurst(stageRoot, new Vector2(x, feetY + visH * 0.52f), Color.Lerp(elCol, UiTheme.Hex(0xFFE684), 0.45f), 7);
                SpawnPetTapNameplate(stageRoot, new Vector2(x, feetY + visH * 0.96f), $"{petName} · ★{star} Lv.{level}", elCol);
            });
        }

        private static void SpawnPetTapNameplate(RectTransform stageRoot, Vector2 pos, string text, Color accent)
        {
            if (stageRoot == null) return;
            var old = stageRoot.Find("PetTapNameplate");
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);

            var pill = UiKit.CreateRoundedPanel("PetTapNameplate", stageRoot, UiTheme.Hex(0x0B2226, 0.92f), Color.Lerp(accent, UiTheme.Hex(0xFFE688), 0.55f), 22, 2.2f);
            pill.raycastTarget = false;
            var prt = UiKit.AnchorCenter((RectTransform)pill.transform, Mathf.Clamp(pos.x, -220f, 220f), pos.y, 332f, 50f);
            var cg = pill.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;

            var lbl = UiKit.CreateText("NameTxt", prt, text, 30, UiTheme.Hex(0xFFF9E4), TextAnchor.MiddleCenter, false, true);
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)lbl.transform, 14, 2, 14, 2);
            UiKit.AddOutline(lbl, UiTheme.Hex(0x061618, 0.98f), 2.0f);

            var fx = pill.gameObject.AddComponent<HomePetNameplateFx>();
            fx.Rt = prt;
            fx.Group = cg;
            fx.StartPos = prt.anchoredPosition;
        }

        private static void MountCourtyardMotes(RectTransform stageRoot, bool isTall)
        {
            var motesHost = UiKit.CreateRect("CourtyardMotes", stageRoot);
            UiKit.Stretch(motesHost);
            var comp = motesHost.gameObject.AddComponent<HomeCourtyardMotes>();
            comp.Init(motesHost, fireflyCount: isTall ? 11 : 8, petalCount: isTall ? 9 : 7);
        }

        /// <summary>
        /// 底部双联大焦钮上方「通关星级冠 + 空中无框关卡切换行 + 敌军/克制灵珠单行预览」：
        /// - Row 1：当前选中关 3 枚实景通关星 + 本章累计星级（如 已满星 · 本章 24/24 / 本章星级 6/24），切关即时联动；
        /// - Row 2：紧致居中 ‹ 3-3 · 云心祭坛 ›（点击直开详情/精英/三星扫荡）；
        /// - Row 3：单行敌军灵珠与推荐克制倍率。
        /// </summary>
        private void BuildStageSwitcherHeader(Transform parent)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var stage = ResolveSelectedStage(out var chapterStages, out var unlocked, out _);
            if (stage == null) return;

            int curIdx = -1;
            for (int i = 0; i < unlocked.Count; i++)
            {
                if (unlocked[i].Id == stage.Id) { curIdx = i; break; }
            }
            bool canPrev = curIdx > 0;
            bool canNext = curIdx >= 0 && curIdx < unlocked.Count - 1;

            int selStars = pd.StarsOf(stage.Id);
            int chapterStars = 0;
            int maxChapterStars = (chapterStages != null ? chapterStages.Count : 0) * 3;
            if (chapterStages != null)
            {
                for (int i = 0; i < chapterStages.Count; i++)
                    chapterStars += pd.StarsOf(chapterStages[i].Id);
            }

            float ctaBottom = ChromeWidgets.EffectiveBottomNavReserve + 18f;
            float blockBottom = ctaBottom + 126f + 16f;

            var host = UiKit.CreateRect("HomeStageSwitcher", parent);
            UiKit.AnchorBottom(host, blockBottom, 740f, 140f);

            // 柔和羽化墨青雾霭底托（零方框，确保三行图文在亮石板上稳定 >10:1 高清对比）
            var haze = UiKit.CreateImage("StageHaze", host, UiTheme.Hex(0x06161A, 0.72f));
            haze.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)haze.transform, 0f, -2f, 840f, 182f);

            // Row 1（y = +50）：当前关 3 枚精雕通关星 + 本章星级汇总（切关实时联动，一眼看清每关星级与本章收集！）
            const float starRowY = 50f;
            const float starSz = 30f;
            const float starGap = 4f;
            float starsBlockW = starSz * 3f + starGap * 2f;
            string starSummary = selStars >= 3
                ? $"已满星 · 本章 {chapterStars}/{maxChapterStars}"
                : (selStars > 0
                    ? $"{selStars}/3星 · 本章 {chapterStars}/{maxChapterStars}"
                    : $"本章星级 {chapterStars}/{maxChapterStars}");
            Color starTxtCol = selStars >= 3
                ? UiTheme.Hex(0xFFE988)
                : (selStars > 0 ? UiTheme.Hex(0xFFF2BE) : UiTheme.Hex(0xD8F2EA));
            float estTxtW = 0f;
            for (int i = 0; i < starSummary.Length; i++)
                estTxtW += starSummary[i] > 127 ? 30f : 17.5f;
            float totalStarRowW = starsBlockW + 18f + estTxtW;
            float sxCur = -totalStarRowW * 0.5f;

            for (int s = 0; s < 3; s++)
            {
                bool lit = s < selStars;
                float cx = sxCur + starSz * 0.5f;
                float cy = starRowY + (s == 1 ? 2f : 0f);
                if (lit)
                {
                    var sg = UiKit.CreateImage($"RowStarGlow_{s}", host, new Color(1.00f, 0.85f, 0.34f, 0.52f));
                    sg.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorCenter((RectTransform)sg.transform, cx, cy, 46f, 46f);
                }
                var st = UiKit.CreateSpriteImage($"RowStar_{s}", host, lit ? "images/ui/modal/ui_star_lit.png" : "images/ui/modal/ui_star_dim.png", preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                UiKit.AnchorCenter((RectTransform)st.transform, cx, cy, starSz, starSz);
                sxCur += starSz + (s < 2 ? starGap : 0f);
            }
            sxCur += 18f;

            var starSummaryTxt = UiKit.CreateText("StageStarSummary", host, starSummary, 30, starTxtCol, TextAnchor.MiddleLeft, false, true);
            starSummaryTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)starSummaryTxt.transform, sxCur + estTxtW * 0.5f, starRowY, estTxtW + 16f, 38f);
            UiKit.AddOutline(starSummaryTxt, UiTheme.Hex(0x061618, 0.98f), 2.3f);

            // Row 2（y = +4）：紧致居中 ‹  3-3 · 云心祭坛  ›（左右切换钮收拢至 ±246，热区高度 58px 达标无障碍触控）
            MountStageChevron(host, "StagePrevBtn", "images/ui/icon/nav_arrow_left.png", -246f, 4f, canPrev, () => StepSelectedStage(-1));
            MountStageChevron(host, "StageNextBtn", "images/ui/icon/nav_arrow_right.png", +246f, 4f, canNext, () => StepSelectedStage(+1));

            var titleHit = UiKit.CreateImage("StageTitleBtn", host, new Color(0, 0, 0, 0), raycast: true);
            var trt = UiKit.AnchorCenter((RectTransform)titleHit.transform, 0f, 4f, 404f, 58f);
            var titleBtn = titleHit.gameObject.AddComponent<Button>();
            titleBtn.targetGraphic = titleHit;
            titleBtn.transition = Selectable.Transition.None;
            titleHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
            var capStage = stage;
            titleBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                _homeStartGuide?.Complete();
                _dialogEliteMode = false;
                OpenStageDialog(capStage);
            });

            string stageHeadline = $"{stage.Chapter}-{stage.Index} · {stage.Name}";
            var headlineTxt = UiKit.CreateText("StageHeadline", trt, stageHeadline, 44, UiTheme.Hex(0xFFF9E0), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            headlineTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)headlineTxt.transform);
            UiKit.AddOutline(headlineTxt, UiTheme.Hex(0x061618, 0.98f), 2.8f);
            UiKit.AddShadow(headlineTxt, new Color(0f, 0f, 0f, 0.55f), 0f, -3f);

            // Row 3（y = -44）：无框单行「敌军 [灵珠] · 推克制 [灵珠] ×1.75」（确定性像素居中，首帧零跳动！）
            var enemyEls = new List<string>(2);
            if (!string.IsNullOrEmpty(stage.Element)) enemyEls.Add(stage.Element);
            if (stage.Waves != null)
            {
                for (int i = 0; i < stage.Waves.Count && enemyEls.Count < 2; i++)
                {
                    string we = stage.Waves[i]?.Def?.Element;
                    if (!string.IsNullOrEmpty(we) && !enemyEls.Contains(we)) enemyEls.Add(we);
                }
            }
            var counterEls = new List<string>(2);
            for (int i = 0; i < enemyEls.Count; i++)
            {
                string ce = db.CounterElementOf(enemyEls[i]);
                if (!string.IsNullOrEmpty(ce) && !counterEls.Contains(ce)) counterEls.Add(ce);
            }

            string multStr = $"×{db.Root.Combat.CounterMultiplier:0.##}";
            const float orbSz = 36f;
            const float orbGap = 6f;
            const float enemyLblW = 68f;
            const float dotW = 22f;
            const float ctrLblW = 98f;
            const float multW = 112f;
            float enemyOrbsW = enemyEls.Count * orbSz + Math.Max(0, enemyEls.Count - 1) * orbGap;
            float ctrOrbsW = counterEls.Count * orbSz + Math.Max(0, counterEls.Count - 1) * orbGap;
            float totalRowW = enemyLblW + 6f + enemyOrbsW + 8f + dotW + 8f + ctrLblW + 6f + ctrOrbsW + 8f + multW;
            float curX = -totalRowW * 0.5f;
            const float rowY = -46f;

            var enemyLbl = UiKit.CreateText("EnemyLbl", host, "敌军", 30, UiTheme.Hex(0xC8EAE0), TextAnchor.MiddleCenter, false, true);
            enemyLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)enemyLbl.transform, curX + enemyLblW * 0.5f, rowY, enemyLblW, 40f);
            UiKit.AddOutline(enemyLbl, UiTheme.Hex(0x061618, 0.96f), 2.2f);
            curX += enemyLblW + 6f;

            for (int i = 0; i < enemyEls.Count; i++)
            {
                var orb = UiKit.CreateSpriteImage($"EnemyOrb_{i}", host, AssetLoader.OrbImagePath(enemyEls[i]), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)orb.transform, curX + orbSz * 0.5f, rowY, orbSz, orbSz);
                curX += orbSz + (i < enemyEls.Count - 1 ? orbGap : 0f);
            }
            curX += 8f;

            var dotLbl = UiKit.CreateText("RowDot", host, "·", 30, UiTheme.Hex(0xA4D4C8), TextAnchor.MiddleCenter, false, true);
            dotLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)dotLbl.transform, curX + dotW * 0.5f, rowY + 4f, dotW, 40f);
            UiKit.AddOutline(dotLbl, UiTheme.Hex(0x061618, 0.94f), 2.0f);
            curX += dotW + 8f;

            var ctrLbl = UiKit.CreateText("CtrLbl", host, "推克制", 30, UiTheme.Hex(0xFFE88E), TextAnchor.MiddleCenter, false, true);
            ctrLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)ctrLbl.transform, curX + ctrLblW * 0.5f, rowY, ctrLblW, 40f);
            UiKit.AddOutline(ctrLbl, UiTheme.Hex(0x161406, 0.96f), 2.2f);
            curX += ctrLblW + 6f;

            for (int i = 0; i < counterEls.Count; i++)
            {
                var orb = UiKit.CreateSpriteImage($"CtrOrb_{i}", host, AssetLoader.OrbImagePath(counterEls[i]), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)orb.transform, curX + orbSz * 0.5f, rowY, orbSz, orbSz);
                curX += orbSz + (i < counterEls.Count - 1 ? orbGap : 0f);
            }
            curX += 8f;

            var multTxt = UiKit.CreateText("CtrMult", host, multStr, 30, UiTheme.Hex(0x7EFCB2), TextAnchor.MiddleCenter, false, true);
            multTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)multTxt.transform, curX + multW * 0.5f, rowY, multW, 40f);
            UiKit.AddOutline(multTxt, UiTheme.Hex(0x061E14, 0.98f), 2.4f);
        }

        private static void MountStageChevron(Transform parent, string name, string iconPath, float xOff, float yOff, bool enabled, Action onTap)
        {
            var hit = UiKit.CreateImage(name, parent, new Color(0, 0, 0, 0), raycast: true);
            var rt = UiKit.AnchorCenter((RectTransform)hit.transform, xOff, yOff, 78f, 66f);
            var ic = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
            ic.color = enabled ? UiTheme.Hex(0xF6DC96) : new Color(0.75f, 0.86f, 0.82f, 0.36f);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, 48f, 48f);

            var btn = hit.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            if (enabled)
            {
                hit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.88f;
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.72f);
                    onTap?.Invoke();
                });
            }
            else
            {
                btn.interactable = false;
            }
        }

        private sealed class HomeCourtyardSealAnim : MonoBehaviour
        {
            public RectTransform Target;
            public Graphic Graphic;
            public float BaseAlpha = 0.90f;
            public float AlphaAmp = 0.08f;
            public float ScaleAmp = 0.02f;
            public float Speed = 1.3f;
            private float _t;

            private void Update()
            {
                _t += Time.unscaledDeltaTime * Speed;
                float wave = Mathf.Sin(_t);
                if (Target != null && ScaleAmp > 0.0001f)
                {
                    float s = 1f + wave * ScaleAmp;
                    Target.localScale = new Vector3(s, s, 1f);
                }
                if (Graphic != null)
                {
                    var c = Graphic.color;
                    c.a = Mathf.Clamp01(BaseAlpha + wave * AlphaAmp);
                    Graphic.color = c;
                }
            }
        }

        private sealed class HomePetNameplateFx : MonoBehaviour
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public Vector2 StartPos;
            private float _elapsed;
            private const float TotalDuration = 1.65f;

            private void Update()
            {
                _elapsed += Time.unscaledDeltaTime;
                if (_elapsed >= TotalDuration)
                {
                    Destroy(gameObject);
                    return;
                }
                float u = _elapsed / TotalDuration;
                float rise = Mathf.SmoothStep(0f, 26f, Mathf.Min(1f, u * 1.4f));
                if (Rt != null) Rt.anchoredPosition = new Vector2(StartPos.x, StartPos.y + rise);
                if (Group != null)
                {
                    float alpha = u < 0.14f ? (u / 0.14f) : (u > 0.72f ? 1f - (u - 0.72f) / 0.28f : 1f);
                    Group.alpha = Mathf.Clamp01(alpha);
                }
            }
        }

        private sealed class HomeCourtyardPetAnim : MonoBehaviour
        {
            public RectTransform Target;
            public RectTransform Shadow;
            public RectTransform FxParent;
            public Vector2 SparkPos;
            public Color SparkColor = new Color(1f, 0.90f, 0.52f, 1f);
            public Vector2 BaseAnchoredPos;
            public Vector3 BaseShadowScale = Vector3.one;
            public float FlipSign = 1f;
            public float Phase;
            public float BreathAmp = 0.022f;
            public float SwayDeg = 1.5f;
            public float HoverAmp;
            public float AutoHopInterval = 6.8f;
            public float AutoHopTimer = 4.5f;

            private float _t;
            private float _hopT = -1f;
            private float _hopHeight = 34f;
            private const float HopDuration = 0.40f;

            public void PlayHop(bool big = true)
            {
                _hopT = 0f;
                _hopHeight = big ? 38f : 18f;
                AutoHopTimer = AutoHopInterval;
            }

            private void Update()
            {
                if (Target == null) return;
                float dt = Time.unscaledDeltaTime;
                _t += dt * 2.15f;

                // 自主错峰轻盈小跳（每只宠每隔数秒偶发嬉戏轻跃，整座仙庭充满生机）
                if (_hopT < 0f && AutoHopInterval > 1f)
                {
                    AutoHopTimer -= dt;
                    if (AutoHopTimer <= 0f)
                    {
                        PlayHop(big: false);
                        if (FxParent != null)
                            SceneFx.SpawnSparkBurst(FxParent, SparkPos, SparkColor, 3);
                    }
                }

                float breath = Mathf.Sin(_t + Phase);
                float sx = 1f - breath * (BreathAmp * 0.52f);
                float sy = 1f + breath * BreathAmp;
                float hoverY = HoverAmp > 0.01f ? (HoverAmp + Mathf.Sin(_t * 0.85f + Phase) * HoverAmp) : 0f;
                float swayZ = Mathf.Sin(_t * 0.62f + Phase * 1.3f) * SwayDeg;
                float hopY = 0f;
                float shadowShrink = HoverAmp > 0.01f ? (1f - (hoverY / (HoverAmp * 2f + 1f)) * 0.14f) : 1f;

                if (_hopT >= 0f)
                {
                    _hopT += dt;
                    if (_hopT >= HopDuration)
                    {
                        _hopT = -1f;
                    }
                    else
                    {
                        float u = _hopT / HopDuration;
                        float arc = Mathf.Sin(u * Mathf.PI);
                        hopY = arc * _hopHeight;
                        float squash = u < 0.25f ? (1f + u * 0.28f) : (u > 0.78f ? (1f - (1f - u) * 0.28f) : 1f + arc * 0.05f);
                        sy *= squash;
                        sx *= (2f - squash);
                        shadowShrink *= (1f - arc * 0.24f);
                        swayZ *= 0.35f;
                    }
                }

                Target.anchoredPosition = new Vector2(BaseAnchoredPos.x, BaseAnchoredPos.y + hoverY + hopY);
                Target.localScale = new Vector3(FlipSign * sx, sy, 1f);
                Target.localEulerAngles = new Vector3(0f, 0f, swayZ);
                if (Shadow != null)
                {
                    Shadow.localScale = BaseShadowScale * shadowShrink;
                }
            }
        }

        private sealed class HomeCourtyardMotes : MonoBehaviour
        {
            private struct Mote
            {
                public RectTransform Rt;
                public Image Img;
                public Vector2 BasePos;
                public float Speed;
                public float DriftX;
                public float Phase;
                public Color BaseColor;
            }

            private struct Petal
            {
                public RectTransform Rt;
                public Image Img;
                public float X;
                public float Y;
                public float FallSpeed;
                public float WindSpeed;
                public float SpinSpeed;
                public float Phase;
                public float MaxAlpha;
            }

            private Mote[] _motes;
            private Petal[] _petals;
            private float _t;

            public void Init(RectTransform parent, int fireflyCount, int petalCount)
            {
                _motes = new Mote[fireflyCount];
                Color[] palette =
                {
                    new Color(1.00f, 0.95f, 0.68f, 0.74f),
                    new Color(0.68f, 1.00f, 0.88f, 0.64f),
                    new Color(1.00f, 0.88f, 0.52f, 0.68f),
                };
                for (int i = 0; i < fireflyCount; i++)
                {
                    // 确定性黄金比例散点，首屏与巡检帧零随机抖动
                    float fx = Mathf.Repeat(i * 0.6180339f + 0.13f, 1f);
                    float fy = Mathf.Repeat(i * 0.3819660f + 0.21f, 1f);
                    float bx = Mathf.Lerp(-350f, 350f, fx);
                    float by = Mathf.Lerp(-360f, 420f, fy);
                    float sz = Mathf.Lerp(18f, 40f, (i % 4) / 3f);

                    var img = UiKit.CreateImage($"Mote_{i}", parent, palette[i % palette.Length]);
                    img.sprite = UiSprites.SoftRadialAura();
                    var rt = UiKit.AnchorCenter((RectTransform)img.transform, bx, by, sz, sz);
                    _motes[i] = new Mote
                    {
                        Rt = rt,
                        Img = img,
                        BasePos = new Vector2(bx, by),
                        Speed = 0.55f + (i % 5) * 0.14f,
                        DriftX = 14f + (i % 3) * 8f,
                        Phase = i * 1.17f,
                        BaseColor = palette[i % palette.Length],
                    };
                }

                // 轻盈飘樱落瓣（复用手绘透明花瓣贴图 fx_mote_heart.png，呼应石板落英）
                _petals = new Petal[petalCount];
                for (int i = 0; i < petalCount; i++)
                {
                    float fx = Mathf.Repeat(i * 0.7548776f + 0.09f, 1f);
                    float fy = Mathf.Repeat(i * 0.5698402f + 0.17f, 1f);
                    float px = Mathf.Lerp(-360f, 360f, fx);
                    float py = Mathf.Lerp(-340f, 440f, fy);
                    float sz = Mathf.Lerp(22f, 34f, (i % 3) / 2f);
                    float alpha = Mathf.Lerp(0.68f, 0.90f, (i % 3) / 2f);

                    var img = UiKit.CreateSpriteImage($"Petal_{i}", parent, "images/fx/fx_mote_heart.png", preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                    img.color = new Color(1.00f, 0.90f, 0.94f, alpha);
                    var rt = UiKit.AnchorCenter((RectTransform)img.transform, px, py, sz, sz);
                    rt.localEulerAngles = new Vector3(0f, 0f, (i * 47f) % 360f);
                    _petals[i] = new Petal
                    {
                        Rt = rt,
                        Img = img,
                        X = px,
                        Y = py,
                        FallSpeed = 24f + (i % 4) * 7f,
                        WindSpeed = 16f + (i % 3) * 6f,
                        SpinSpeed = (i % 2 == 0 ? 1f : -1f) * (28f + (i % 3) * 14f),
                        Phase = i * 1.37f,
                        MaxAlpha = alpha,
                    };
                }
            }

            private void Update()
            {
                float dt = Time.unscaledDeltaTime;
                _t += dt;
                if (_motes != null)
                {
                    for (int i = 0; i < _motes.Length; i++)
                    {
                        var m = _motes[i];
                        if (m.Rt == null || m.Img == null) continue;
                        float cyc = _t * m.Speed + m.Phase;
                        float dx = Mathf.Sin(cyc) * m.DriftX;
                        float dy = Mathf.Cos(cyc * 0.72f) * 26f;
                        m.Rt.anchoredPosition = new Vector2(m.BasePos.x + dx, m.BasePos.y + dy);
                        float pulse = 0.58f + 0.42f * Mathf.Sin(cyc * 1.4f);
                        var c = m.BaseColor;
                        c.a = m.BaseColor.a * pulse;
                        m.Img.color = c;
                    }
                }
                if (_petals != null)
                {
                    for (int i = 0; i < _petals.Length; i++)
                    {
                        var p = _petals[i];
                        if (p.Rt == null || p.Img == null) continue;
                        p.Y -= p.FallSpeed * dt;
                        p.X += (p.WindSpeed + Mathf.Sin(_t * 1.4f + p.Phase) * 14f) * dt;
                        if (p.Y < -380f)
                        {
                            p.Y = 460f;
                            p.X = Mathf.Lerp(-360f, 220f, Mathf.Repeat(p.Phase * 0.37f + _t * 0.07f, 1f));
                        }
                        if (p.X > 390f) p.X = -380f;
                        p.Rt.anchoredPosition = new Vector2(p.X, p.Y);
                        p.Rt.localEulerAngles = new Vector3(0f, 0f, p.Phase * 45f + _t * p.SpinSpeed);
                        float fadeEdge = Mathf.Clamp01((p.Y + 380f) / 90f) * Mathf.Clamp01((460f - p.Y) / 90f);
                        var c = p.Img.color;
                        c.a = p.MaxAlpha * fadeEdge;
                        p.Img.color = c;
                        _petals[i] = p;
                    }
                }
            }
        }

        // ═══════════ 旗舰路标选关 / 精英试炼双主题战术卷轴弹窗 ═══════════

        private void OpenStageDialog(StageDef baseStage)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            pd.SetHomeStage(baseStage.Id);

            bool canElite = (baseStage.Type == "normal" || baseStage.Type == "boss") && !pd.IsEliteStageId(baseStage.Id);
            bool eliteUnlocked = canElite && pd.IsEliteUnlocked(baseStage);
            bool isElite = _dialogEliteMode && eliteUnlocked;
            bool isBossNightmare = baseStage.IsBoss || baseStage.Type == "boss";
            var activeStage = isElite
                ? (db.GetOrBuildEliteStage(baseStage) ?? baseStage)
                : baseStage;

            // 黄金 1~3 秒前瞻预热：玩家阅读关卡详情的瞬间即以 Normal 级拉取编队底图 + 首波敌方 + 上阵5宠 + 候选池前12宠
            AssetLoader.PrewarmForStageEntry(activeStage);

            UiKit.ClearChildren(_dialogRoot);
            _dialogRoot.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _dialogRoot, "", UiTheme.Hex(0x051016, 0.78f), Color.white, 30, CloseDialog);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 988f;
            const float innerW = 900f;
            var mechPreview = Formulas.ResolveMechanics(activeStage.Mechanics, db);
            float modeBlockH = canElite ? 168f : 56f;
            float enemyBoxH = mechPreview.CounterTags.Count > 0 ? 202f : 152f;
            const float heroH = 258f;
            const float starStripH = 98f;
            const float lootBoxH = 250f;
            const float ctaBlockH = 178f;
            float panelH = 104f + heroH + 16f + modeBlockH + 14f + starStripH + 16f + enemyBoxH + 16f + lootBoxH + ctaBlockH;

            // 外壳：普通=青玉鎏金 / 精英=赤金朱砂（切换瞬间整体氛围升级）
            var card = UiKit.CreateFlagshipModalFrame("Card", _dialogRoot, isElite ? "elite" : "jade", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, -12f, panelW, panelH);

            var plaque = UiKit.CreateNamePlaque(
                "ModalTitle",
                crt,
                isElite ? (isBossNightmare ? "梦魇首领" : "精英试炼") : "关卡详情",
                plate: isElite ? "elite" : "modal",
                width: 680f,
                height: 152f,
                fontSize: 52);
            UiKit.AnchorTop(plaque, -56f, 680f, 152f);

            var closeBtn = UiKit.CreateCloseButton(crt, CloseDialog);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 16f, 16f, 82f, 82f);

            float y = 104f;
            int curStars = pd.StarsOf(activeStage.Id);
            int stamCost = StaminaService.StageStaminaCost(activeStage, false, false, db);
            string counterElKey = db.CounterElementOf(activeStage.Element);
            string counterElName = BalanceDatabase.ElementName(counterElKey);
            double ctrMul = db.Root.Combat.CounterMultiplier;

            // ── 1. 顶部玄玉/赤金战术主展台（左侧实机首领/压轴敌将立绘 + 右侧关名/属性克制/已获星级/体力） ──
            var heroDome = UiKit.CreateFlagshipPanel("StageHeroDome", crt, isElite ? "crimson" : "obsidian");
            var hrt = UiKit.AnchorTop((RectTransform)heroDome.transform, y, innerW, heroH);

            // 左侧立绘展台（218×218）
            EnemyDef heroEnemy = activeStage.Waves != null && activeStage.Waves.Count > 0
                ? activeStage.Waves[activeStage.Waves.Count - 1].Def
                : null;
            Color elCol = UiTheme.ElementColor(activeStage.Element);
            var portFrame = UiKit.CreateRoundedPanel(
                "EnemyPortraitFrame",
                hrt,
                isElite ? UiTheme.Hex(0x280810, 0.96f) : UiTheme.Hex(0x0B1E26, 0.96f),
                UiTheme.ChampagneGold,
                22,
                2.6f);
            var pfrt = UiKit.AnchorTopLeft((RectTransform)portFrame.transform, 20f, 20f, 218f, 218f);

            var portAura = UiKit.CreateImage("EnemyAura", pfrt, new Color(elCol.r, elCol.g, elCol.b, 0.46f));
            portAura.sprite = UiSprites.SoftRadialAura();
            UiKit.Stretch((RectTransform)portAura.transform, 4, 4, 4, 4);

            var portShadow = UiKit.CreateImage("EnemyGround", pfrt, new Color(0.02f, 0.03f, 0.05f, 0.56f));
            portShadow.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorBottom((RectTransform)portShadow.transform, 18f, 148f, 24f);

            if (heroEnemy != null)
            {
                var enemyArt = UiKit.CreateSpriteImage("EnemyPortrait", pfrt, AssetLoader.EnemyImagePath(heroEnemy.Id, heroEnemy.Image), preserveAspect: true);
                UiKit.Stretch((RectTransform)enemyArt.transform, 12, 22, 12, 12);
            }

            var portOrb = UiKit.CreateSpriteImage("StageElOrb", pfrt, AssetLoader.OrbImagePath(activeStage.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)portOrb.transform, 8f, 8f, 46f, 46f);

            string badgeTag = baseStage.IsBoss ? "首领" : (isElite ? "精英" : $"{activeStage.Waves.Count} 波");
            var wavePill = UiKit.CreatePill(
                "WaveTag",
                pfrt,
                isElite || baseStage.IsBoss ? UiTheme.Hex(0x9C1B1E, 0.96f) : UiTheme.Hex(0x10323C, 0.96f),
                UiTheme.ChampagneGold,
                1.8f);
            var wprt = UiKit.AnchorBottom((RectTransform)wavePill.transform, 8f, 110f, 38f);
            var wpTxt = UiKit.CreateText("T", wprt, badgeTag, 30, UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)wpTxt.transform, 6, 0, 6, 0);

            // 右侧战术头栏信息（x=256, w=624；精英难度倍率做成右上独立赤金铭牌，绝不换行压字！）
            string shortLabel = $"{baseStage.Chapter}-{baseStage.Index} {baseStage.Name}";
            var stageTitle = UiKit.CreateText("StageName", hrt, shortLabel, 44, UiTheme.Hex(0xFFF9E6), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)stageTitle.transform, 256f, 18f, isElite ? 416f : 622f, 54f);
            UiKit.AddOutline(stageTitle, isElite ? UiTheme.Hex(0x28060A) : UiTheme.Hex(0x06161C), 2.4f);

            if (isElite)
            {
                var diffPill = UiKit.CreatePill("EliteDiffPill", hrt, UiTheme.Hex(0x9C1B1E, 0.96f), UiTheme.Hex(0xFFE08C), 1.8f);
                var dprt = UiKit.AnchorTopRight((RectTransform)diffPill.transform, 22f, 22f, 188f, 44f);
                var dpTxt = UiKit.CreateText("DT", dprt, $"难度 ×{db.Root.EliteMode?.DifficultyMult ?? 1.35:0.##}", 30, UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)dpTxt.transform, 8, 0, 8, 0);
            }

            string metaStr = $"{db.GetChapterName(baseStage.Chapter)}  ·  {BalanceDatabase.ElementName(activeStage.Element)}属性";
            var metaTxt = UiKit.CreateText("MetaTxt", hrt, metaStr, 30,
                isElite ? UiTheme.Hex(0xFFD6BE) : UiTheme.Hex(0xC2DFDC), TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)metaTxt.transform, 256f, 74f, 622f, 38f);

            // 克制推荐胶囊（配克制属性灵珠）
            var ctrPill = UiKit.CreatePill(
                "CounterPill",
                hrt,
                isElite ? UiTheme.Hex(0x460D16, 0.96f) : UiTheme.Hex(0x0A1F26, 0.96f),
                UiTheme.ChampagneGold,
                1.8f);
            var cprt = UiKit.AnchorTopLeft((RectTransform)ctrPill.transform, 256f, 120f, 456f, 50f);
            var ctrOrb = UiKit.CreateSpriteImage("CtrOrb", cprt, AssetLoader.OrbImagePath(counterElKey), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ctrOrb.transform, 14f, 7f, 36f, 36f);
            var ctrTxt = UiKit.CreateText("CtrTxt", cprt, $"推荐【{counterElName}】系克制 ×{ctrMul:0.##}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)ctrTxt.transform, 58f, 3f, 388f, 44f);

            // 底部双元条：左=已获切面三星 / 右=体力消耗胶囊
            var starLitSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_star_lit.png");
            var starDimSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_star_dim.png");
            var starChip = UiKit.CreatePill("HeroStarChip", hrt, UiTheme.Hex(0x091920, 0.92f), UiTheme.Hex(0xD9B66B, 0.65f), 1.6f);
            var scrt = UiKit.AnchorBottomLeft((RectTransform)starChip.transform, 256f, 20f, 292f, 54f);
            for (int i = 0; i < 3; i++)
            {
                bool earned = i < curStars;
                if (starLitSp != null && starDimSp != null)
                {
                    var stImg = UiKit.CreateImage($"HeroStar_{i}", scrt, Color.white);
                    stImg.sprite = earned ? starLitSp : starDimSp;
                    stImg.preserveAspect = true;
                    UiKit.AnchorTopLeft((RectTransform)stImg.transform, 16f + i * 44f, 6f, 42f, 42f);
                }
            }
            var starNumTxt = UiKit.CreateText("StarNum", scrt, $"{curStars}/3 星", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleRight, bold: true);
            UiKit.AnchorTopRight((RectTransform)starNumTxt.transform, 18f, 5f, 120f, 44f);

            var stamChip = UiKit.CreatePill("HeroStamChip", hrt, UiTheme.Hex(0x091920, 0.92f), UiTheme.Hex(0xD9B66B, 0.65f), 1.6f);
            var stcrt = UiKit.AnchorBottomRight((RectTransform)stamChip.transform, 22f, 20f, 304f, 54f);
            var stamIc = UiKit.CreateSpriteImage("StamIc", stcrt, "images/ui/icon/currency_stamina.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)stamIc.transform, 14f, 8f, 38f, 38f);
            var stamTxt = UiKit.CreateText("StamVal", stcrt, $"消耗 {stamCost} 体力", 30, UiTheme.Hex(0xFFF6DE), TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)stamTxt.transform, 58f, 5f, 234f, 44f);

            y += heroH + 16f;

            // ── 2. 立体雕金「普通 | 精英」双模式切换牌（选中赤金/翠玉琉璃，未选宣白玉瓷） ──
            if (canElite)
            {
                string eliteSuffix = db.Root.EliteMode?.IdSuffix ?? "_elite";
                int normStars = pd.StarsOf(baseStage.Id);
                int elStars = pd.StarsOf(baseStage.Id + eliteSuffix);
                float segW = (innerW - 22f) * 0.5f;
                const float segH = 114f;

                BuildDifficultyPill(crt, "NormalPill", -(segW * 0.5f + 11f), y, segW, segH, "普通模式", normStars, !isElite, false, isEliteStyle: false, () =>
                {
                    if (!_dialogEliteMode) return;
                    _dialogEliteMode = false;
                    OpenStageDialog(baseStage);
                });
                string eliteLabel = isBossNightmare
                    ? (eliteUnlocked ? "梦魇首领" : "梦魇 · 锁")
                    : (eliteUnlocked ? "精英试炼" : "精英 · 锁");
                BuildDifficultyPill(crt, "ElitePill", segW * 0.5f + 11f, y, segW, segH, eliteLabel, elStars, isElite, !eliteUnlocked, isEliteStyle: true, () =>
                {
                    if (!eliteUnlocked)
                    {
                        UiKit.ShowToast($"{db.Root.EliteMode?.UnlockStars ?? 3} 星通关本关后解锁{(isBossNightmare ? "梦魇首领" : "精英模式")}");
                        return;
                    }
                    if (_dialogEliteMode) return;
                    _dialogEliteMode = true;
                    OpenStageDialog(baseStage);
                });
                y += segH + 12f;

                int essencePreview = isElite ? EndgameImprintService.ComputeEliteStageEssence(activeStage, curStars <= 0) : 0;
                string essenceTag = essencePreview > 0 ? $" · 必掉化境玄晶 +{essencePreview}" : "";
                string hintLine = isElite
                    ? (isBossNightmare ? $"◆ 梦魇首领：高难双阶段决战{essenceTag}" : $"◆ 精英挑战：敌军更强 · 通用碎片与高额经验{essenceTag}")
                    : (eliteUnlocked
                        ? $"普通难度 · 3 星已开启一键扫荡与{(isBossNightmare ? "梦魇首领" : "精英试炼")}"
                        : $"{db.Root.EliteMode?.UnlockStars ?? 3} 星通关本关后解锁一键扫荡与{(isBossNightmare ? "梦魇首领" : "精英试炼")}");
                Color hintCol = isElite ? UiTheme.Hex(0xA62022) : UiTheme.TextSub;
                var mHint = UiKit.CreateText("ModeHint", crt, hintLine, 30, hintCol, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)mHint.transform, y, innerW, 42f);
                y += 42f + 14f;
            }
            else
            {
                string typeName = db.GetStageType(baseStage.Type)?.Name ?? "首领";
                var bossBar = UiKit.CreateFlagshipPanel("BossBanner", crt, "note_jade");
                var bbrt = UiKit.AnchorTop((RectTransform)bossBar.transform, y, innerW, 54f);
                var tLine = UiKit.CreateText("TypeLine", bbrt, $"◆ 章节首领决战 · {typeName}关（通关赢取首领豪礼）", 30, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tLine.transform, 16, 4, 16, 4);
                y += 56f + 14f;
            }

            // ── 3. 单行紧凑「三星回合评价门槛」玉瓷雕槽（告别 228px 巨大空白表格，0.2 秒扫读） ──
            var (star2, star3) = Formulas.StarTurnThresholds(activeStage.StarTurnLimit);
            var threshWell = UiKit.CreateFlagshipPanel("ThreshBox", crt, "well");
            var twrt = UiKit.AnchorTop((RectTransform)threshWell.transform, y, innerW, starStripH);
            string[] tTexts = { $"≤ {star3} 回合", $"≤ {star2} 回合", "通关即可" };
            int[] tStars = { 3, 2, 1 };
            float colW = (innerW - 44f) / 3f;
            for (int r = 0; r < 3; r++)
            {
                var cell = UiKit.CreateFlagshipPanel($"Thresh_{r}", twrt, "porcelain");
                var cellRt = UiKit.AnchorTopLeft((RectTransform)cell.transform, 14f + r * (colW + 8f), 11f, colW, 76f);
                int sc = tStars[r];
                float stSz = 30f;
                float stRowW = sc * stSz + (sc - 1) * 2f;
                float stStartX = 16f;
                for (int k = 0; k < sc; k++)
                {
                    var sIc = UiKit.CreateImage($"S_{k}", cellRt, Color.white);
                    sIc.sprite = starLitSp ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_pet_star.png");
                    sIc.preserveAspect = true;
                    UiKit.AnchorTopLeft((RectTransform)sIc.transform, stStartX + k * (stSz + 2f), 23f, stSz, stSz);
                }
                var vt = UiKit.CreateText($"V_{r}", cellRt, tTexts[r], 30, UiTheme.TextMain, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)vt.transform, 16f, 14f, colW - stRowW - 36f, 48f);
            }
            y += starStripH + 16f;

            // ── 4. 敌军阵容与战术对策卡（宣白玉瓷浮雕卡） ──
            var waveNames = new List<string>();
            var seenNames = new HashSet<string>();
            for (int i = 0; i < activeStage.Waves.Count; i++)
            {
                string wn = activeStage.Waves[i].Def?.Name ?? "敌方";
                if (seenNames.Add(wn)) waveNames.Add(wn);
            }
            string summaryLine = $"{activeStage.Waves.Count} 波出战：{string.Join(" / ", waveNames)}";
            string hintPart = !string.IsNullOrEmpty(activeStage.HintText)
                ? activeStage.HintText
                : (mechPreview.Hints.Count > 0 ? string.Join("；", mechPreview.Hints) : $"多消【{counterElName}】系灵珠触发克制，快速抢回合冲三星！");

            var enemyBox = UiKit.CreateFlagshipPanel("EnemyBox", crt, "porcelain");
            var ebrt = UiKit.AnchorTop((RectTransform)enemyBox.transform, y, innerW, enemyBoxH);
            var eAccent = UiKit.CreateImage("EnemyAccent", ebrt, isElite ? UiTheme.Hex(0xB82026) : UiTheme.JadeAccent);
            UiKit.AnchorTopLeft((RectTransform)eAccent.transform, 18f, 20f, 7f, enemyBoxH - 40f);

            var eHdr = UiKit.CreateText("EHdr", ebrt, "◆ 敌军阵容与战术提示", 31, isElite ? UiTheme.Hex(0x961A1E) : UiTheme.TextTitle, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)eHdr.transform, 38f, 14f, 460f, 40f);

            var eSum = UiKit.CreateText("ESum", ebrt, summaryLine, 32, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)eSum.transform, 38f, 56f, innerW - 60f, 40f);

            var eHint = UiKit.CreateText("EHint", ebrt, hintPart, 30, UiTheme.TextSub, TextAnchor.UpperLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)eHint.transform, 38f, 98f, innerW - 60f, 48f);

            if (mechPreview.CounterTags.Count > 0)
            {
                var ctrBand = UiKit.CreatePill("CounterTagBand", ebrt, UiTheme.Hex(0xFFF1CF), UiTheme.Gold, 1.8f);
                var cbrt = UiKit.AnchorBottomLeft((RectTransform)ctrBand.transform, 36f, 14f, innerW - 62f, 46f);
                var eCtr = UiKit.CreateText("ECtr", cbrt, $"必带对策：{string.Join(" / ", mechPreview.CounterTags)}", 30, UiTheme.Hex(0x8C4A08), TextAnchor.MiddleLeft, false, true);
                UiKit.Stretch((RectTransform)eCtr.transform, 18, 2, 18, 2);
            }
            y += enemyBoxH + 16f;

            // ── 5. 实体雕金战利品掉落预展陈列槽（真实数值，稀有首通/精英碎片用鎏金稀世卡！） ──
            var rewardWell = UiKit.CreateFlagshipPanel("RewardBox", crt, "well");
            var rbrt = UiKit.AnchorTop((RectTransform)rewardWell.transform, y, innerW, lootBoxH);

            var rHdr = UiKit.CreateText("RHdr", rbrt, isElite ? "◆ 精英通关预计掉落" : "◆ 通关预计掉落", 31,
                isElite ? UiTheme.Hex(0x961A1E) : UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)rHdr.transform, 10f, innerW - 40f, 40f);

            var dropPreview = Formulas.StageDrops(activeStage.DropTableId, activeStage.EffectiveChapter, 3, activeStage.Type, db);
            int coinPreview = Formulas.StageCoinReward(activeStage.EffectiveChapter, 3, activeStage.Type, db);
            int firstLingyu = curStars == 0
                ? (baseStage.IsBoss ? db.Root.Economy.Milestone.BossFirstClearLingyu : db.Root.Economy.Milestone.FirstClearLingyu)
                : 0;

            var lootList = new List<(string icon, string val, string label, string tag, bool rare)>();
            if (isElite)
            {
                int univAmt = Math.Max(1, dropPreview.Universal);
                lootList.Add(("images/ui/icon/currency_shard.png", $"+{univAmt}", "通用碎片", "精英", true));
            }
            if (firstLingyu > 0)
            {
                lootList.Add(("images/ui/icon/currency_lingyu.png", $"+{firstLingyu}", "首通灵玉", "首通", true));
            }
            lootList.Add(("images/ui/icon/currency_coin.png", $"+{coinPreview}", "灵宠币", "", false));
            lootList.Add(("images/ui/icon/currency_exp.png", $"+{dropPreview.Exp}", isElite ? "高额经验" : "历练经验", "", false));

            int lc = lootList.Count;
            float lGap = 18f;
            float lCardW = Mathf.Min(232f, (innerW - 56f - lGap * (lc - 1)) / Math.Max(1, lc));
            const float lCardH = 178f;
            float lTotalW = lc * lCardW + (lc - 1) * lGap;
            float lStartX = (innerW - lTotalW) * 0.5f;

            for (int i = 0; i < lc; i++)
            {
                var item = lootList[i];
                var lCard = UiKit.CreateFlagshipPanel($"Loot_{i}", rbrt, item.rare ? "loot_gold" : "loot");
                var lrt = UiKit.AnchorTopLeft((RectTransform)lCard.transform, lStartX + i * (lCardW + lGap), 56f, lCardW, lCardH);

                var icCircle = UiKit.CreateImage("IcPlate", lrt, Color.white);
                icCircle.sprite = UiSprites.Circle(
                    item.rare ? UiTheme.Hex(0xFFF6D6, 0.94f) : UiTheme.Hex(0x162C34, 0.09f),
                    item.rare ? UiTheme.Hex(0xE8AA34, 0.85f) : UiTheme.Hex(0xD9B66B, 0.52f),
                    2.0f, 84);
                UiKit.AnchorTop((RectTransform)icCircle.transform, 14f, 78f, 78f);

                var ic = UiKit.CreateSpriteImage("Ic", lrt, item.icon, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 20f, 66f, 66f);

                if (!string.IsNullOrEmpty(item.tag))
                {
                    var tagBg = UiKit.CreateRoundedPanel("Tag", lrt, UiTheme.Hex(0xB82024), UiTheme.Hex(0xFFE08C), 10, 1.6f);
                    var trt = UiKit.AnchorTopLeft((RectTransform)tagBg.transform, 6f, 6f, 76f, 34f);
                    var tt = UiKit.CreateText("T", trt, item.tag, 30, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, bold: true);
                    UiKit.Stretch((RectTransform)tt.transform);
                }

                var vTxt = UiKit.CreateText("Val", lrt, item.val, 34, UiTheme.Hex(0x944F08), TextAnchor.MiddleCenter, bold: true);
                UiKit.AnchorTop((RectTransform)vTxt.transform, 96f, lCardW - 10f, 40f);
                var nTxt = UiKit.CreateText("Lbl", lrt, item.label, 30, UiTheme.TextMain, TextAnchor.MiddleCenter, bold: true);
                UiKit.AnchorBottom((RectTransform)nTxt.transform, 10f, lCardW - 10f, 36f);
            }

            // ── 6. 底部 100% 统一轮廓立体琉璃雕金 CTA 区（普通=翡翠玉，精英=赤金朱砂，扫荡=琥珀鎏金） ──
            string battleBtnVariant = isElite ? "crimson" : "success";
            string battleBtnTitle = isElite ? "精英出战" : "出战编队";
            if (curStars >= 3)
            {
                int sweepStamCost = Math.Max(stamCost, Math.Max(1, db.GetStageType(activeStage.Type).StaminaCost));
                var sweepBtn = UiKit.CreateActionButton(
                    "SweepCta",
                    crt,
                    "一键扫荡",
                    $"体力 {sweepStamCost} · 秒领三星",
                    426f,
                    128f,
                    "gold",
                    () =>
                    {
                        ExecuteSweepAndShowModal(baseStage, activeStage, isElite, sweepStamCost, 1);
                    },
                    enabled: true,
                    fontSize: 38);
                UiKit.AnchorBottom((RectTransform)sweepBtn.transform, 34f, 426f, 128f, -224f);

                var teamBtn = UiKit.CreateActionButton(
                    "TeamCta",
                    crt,
                    battleBtnTitle,
                    $"当前体力 {pd.Stamina}/{pd.StaminaCap}",
                    426f,
                    128f,
                    battleBtnVariant,
                    () =>
                    {
                        CloseDialog();
                        _router.OpenTeam(activeStage.Id, new BattleLaunchContext
                        {
                            Mode = isElite ? "elite" : "mainline",
                            StageId = activeStage.Id,
                        });
                    },
                    enabled: true,
                    fontSize: 38);
                UiKit.AnchorBottom((RectTransform)teamBtn.transform, 34f, 426f, 128f, 224f);
            }
            else
            {
                var cta = UiKit.CreateActionButton(
                    "TeamCta",
                    crt,
                    battleBtnTitle,
                    $"体力 {stamCost} · 当前 {pd.Stamina}/{pd.StaminaCap}",
                    864f,
                    128f,
                    battleBtnVariant,
                    () =>
                    {
                        CloseDialog();
                        _router.OpenTeam(activeStage.Id, new BattleLaunchContext
                        {
                            Mode = isElite ? "elite" : "mainline",
                            StageId = activeStage.Id,
                        });
                    },
                    enabled: true,
                    fontSize: 42);
                UiKit.AnchorBottom((RectTransform)cta.transform, 34f, 864f, 128f);
            }
        }

        private static void BuildDifficultyPill(
            Transform parent, string name, float xOff, float yTop, float w, float h,
            string title, int stars, bool selected, bool locked, bool isEliteStyle, Action onTap)
        {
            string platePath = selected
                ? (isEliteStyle ? "images/ui/modal/ui_btn_crimson.png" : "images/ui/button/plate_success.png")
                : (locked ? "images/ui/modal/ui_well_porcelain.png" : "images/ui/button/plate_cream.png");
            var sp = AssetLoader.LoadSpriteSync(platePath);
            Image outer;
            if (sp != null)
            {
                outer = UiKit.CreateImage(name, parent, locked ? new Color(0.88f, 0.85f, 0.80f, 0.90f) : Color.white, raycast: true);
                outer.sprite = sp;
                if (sp.border != Vector4.zero) UiKit.ApplySmartNineSlice(outer, h, w);
                else outer.type = Image.Type.Simple;
            }
            else
            {
                outer = UiKit.CreatePill(name, parent, selected ? UiTheme.Success : UiTheme.PanelBg, UiTheme.ChampagneGold, 3f, raycast: true);
            }
            var ort = UiKit.AnchorTop((RectTransform)outer.transform, yTop, w, h, xOff);

            Color titleCol = selected ? UiTheme.Hex(0xFFFBF0) : (locked ? UiTheme.TextDisabled : UiTheme.TextMain);
            Color outlineCol = isEliteStyle ? UiTheme.Hex(0x2E060A) : UiTheme.Hex(0x092922);
            var t = UiKit.CreateText("Title", ort, title, 38, titleCol, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)t.transform, 10f, w - 32f, 48f);
            if (selected) UiKit.AddOutline(t, outlineCol, 2.2f);

            var starSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_star_lit.png");
            var starRow = UiKit.CreateRect("StarBadge", ort);
            UiKit.AnchorBottom(starRow, 14f, 152f, 38f);
            if (starSp != null)
            {
                var sIc = UiKit.CreateImage("S", starRow, locked ? new Color(0.75f, 0.75f, 0.75f, 0.55f) : Color.white);
                sIc.sprite = starSp;
                sIc.preserveAspect = true;
                UiKit.AnchorTopLeft((RectTransform)sIc.transform, 16f, 1f, 36f, 36f);
            }
            Color starCol = selected ? UiTheme.Hex(0xFFF2C8) : (locked ? UiTheme.TextDisabled : UiTheme.TextSub);
            var stTxt = UiKit.CreateText("Stars", starRow, $"{stars}/3 星", 30, starCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)stTxt.transform, 58f, 0f, 94f, 38f);
            if (selected) UiKit.AddOutline(stTxt, outlineCol, 1.6f);

            var btn = outer.gameObject.AddComponent<Button>();
            btn.targetGraphic = outer;
            btn.transition = Selectable.Transition.None;
            outer.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.7f);
                onTap?.Invoke();
            });
        }


        private void ExecuteSweepAndShowModal(StageDef baseStage, StageDef activeStage, bool isElite, int perStamCost, int count)
        {
            var pd = PlayerData.Instance;
            if (!pd.HasStamina(perStamCost))
            {
                _router.OpenOverlay(OverlayKind.Stamina, perStamCost.ToString());
                return;
            }
            var sw = pd.SweepStageBatch(activeStage, count);
            if (!sw.Success)
            {
                if (sw.FailReason == "no_stamina")
                    _router.OpenOverlay(OverlayKind.Stamina, perStamCost.ToString());
                else
                    UiKit.ShowToast("需 3 星通关本关后开启扫荡");
                return;
            }
            AudioManager.PlaySfx("reward_get", 0.92f);
            PlatformService.VibrateShort("medium");
            _ = CloudSyncManager.Instance.FlushNowAsync("stage-sweep");
            bool prevSup = SuppressAutoLiveOffers;
            SuppressAutoLiveOffers = true;
            BuildScene();
            SuppressAutoLiveOffers = prevSup;
            ShowSweepResultModal(baseStage, activeStage, isElite, perStamCost, sw);
        }

        /// <summary>Style A 扫荡战利品结算弹窗（展示灵宠币/经验/碎片收益，并支持一键「连扫 ×3」与「收下」）。</summary>
        public void ShowSweepResultModal(StageDef baseStage, StageDef activeStage, bool isElite, int perStamCost, PlayerData.StageSweepResult sw)
        {
            if (_dialogRoot == null || baseStage == null || activeStage == null || sw == null) return;
            var pd = PlayerData.Instance;
            UiKit.ClearChildren(_dialogRoot);
            _dialogRoot.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("SweepScrim", _dialogRoot, "", UiTheme.Hex(0x051016, 0.80f), Color.white, 30, () => OpenStageDialog(baseStage));
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 940f;
            const float innerW = 852f;
            const float panelH = 740f;
            var card = UiKit.CreateFlagshipModalFrame("SweepCard", _dialogRoot, isElite ? "elite" : "jade", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, -10f, panelW, panelH);

            var plaque = UiKit.CreateNamePlaque(
                "SweepTitle",
                crt,
                "扫荡战利品",
                plate: isElite ? "elite" : "modal",
                width: 620f,
                height: 140f,
                fontSize: 48);
            UiKit.AnchorTop(plaque, -48f, 620f, 140f);

            string bonusNote = sw.FirstWinApplied ? " · 首胜×1.5" : "";
            string subLine = $"{activeStage.Name} · 已完成 {sw.SweepCount} 次扫荡（消耗体力 {sw.StaminaCost}）{bonusNote}";
            var subBar = UiKit.CreateFlagshipPanel("SweepSubBar", crt, "note_jade");
            var sbrt = UiKit.AnchorTop((RectTransform)subBar.transform, 108f, innerW, 64f);
            var subTxt = UiKit.CreateText("SubTxt", sbrt, subLine, 30, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)subTxt.transform, 16, 4, 16, 4);

            // 战利品陈列槽
            var lootWell = UiKit.CreateFlagshipPanel("SweepLootWell", crt, "well");
            var lwrt = UiKit.AnchorTop((RectTransform)lootWell.transform, 190f, innerW, 296f);
            var lh = UiKit.CreateText("LHdr", lwrt, $"◆ 本次共获得（当前体力 {pd.Stamina}/{pd.StaminaCap}）", 31, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)lh.transform, 14f, innerW - 40f, 40f);

            var items = new List<(string icon, string val, string label, bool rare)>();
            if (sw.UniversalShards > 0)
            {
                items.Add(("images/ui/icon/currency_shard.png", $"+{sw.UniversalShards}", "通用碎片", true));
            }
            items.Add(("images/ui/icon/currency_coin.png", $"+{sw.Coins}", "灵宠币", false));
            items.Add(("images/ui/icon/currency_exp.png", $"+{sw.Exp}", "历练经验", false));

            int cnt = items.Count;
            float gap = 22f;
            float cw = Mathf.Min(252f, (innerW - 60f - gap * (cnt - 1)) / Math.Max(1, cnt));
            const float ch = 204f;
            float totalW = cnt * cw + (cnt - 1) * gap;
            float startX = (innerW - totalW) * 0.5f;

            for (int i = 0; i < cnt; i++)
            {
                var it = items[i];
                var lCard = UiKit.CreateFlagshipPanel($"SLoot_{i}", lwrt, it.rare ? "loot_gold" : "loot");
                var lrt = UiKit.AnchorTopLeft((RectTransform)lCard.transform, startX + i * (cw + gap), 68f, cw, ch);

                var icPlate = UiKit.CreateImage("IcPlate", lrt, Color.white);
                icPlate.sprite = UiSprites.Circle(
                    it.rare ? UiTheme.Hex(0xFFF6D6, 0.94f) : UiTheme.Hex(0x162C34, 0.09f),
                    it.rare ? UiTheme.Hex(0xE8AA34, 0.85f) : UiTheme.Hex(0xD9B66B, 0.52f),
                    2.0f, 88);
                UiKit.AnchorTop((RectTransform)icPlate.transform, 18f, 84f, 84f);

                var ic = UiKit.CreateSpriteImage("Ic", lrt, it.icon, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 24f, 72f, 72f);

                var vTxt = UiKit.CreateText("Val", lrt, it.val, 36, UiTheme.Hex(0x944F08), TextAnchor.MiddleCenter, bold: true);
                UiKit.AnchorTop((RectTransform)vTxt.transform, 110f, cw - 12f, 44f);

                var nTxt = UiKit.CreateText("Lbl", lrt, it.label, 30, UiTheme.TextMain, TextAnchor.MiddleCenter, bold: true);
                UiKit.AnchorBottom((RectTransform)nTxt.transform, 12f, cw - 12f, 38f);
            }

            int batchCount = Math.Max(1, Math.Min(3, pd.Stamina / Math.Max(1, perStamCost)));
            int batchCost = batchCount * perStamCost;
            string batchTitle = batchCount >= 3 ? "连扫 ×3" : (batchCount == 2 ? "连扫 ×2" : "再扫 ×1");
            string batchSub = pd.HasStamina(perStamCost) ? $"消耗体力 {batchCost}" : "体力不足 · 补充";

            var againBtn = UiKit.CreateActionButton(
                "SweepBatchBtn",
                crt,
                batchTitle,
                batchSub,
                404f,
                126f,
                "gold",
                () => ExecuteSweepAndShowModal(baseStage, activeStage, isElite, perStamCost, batchCount),
                enabled: true,
                fontSize: 38);
            UiKit.AnchorBottom((RectTransform)againBtn.transform, 42f, 404f, 126f, -214f);

            var okBtn = UiKit.CreateActionButton(
                "SweepConfirmBtn",
                crt,
                "收下",
                "返回关卡详情",
                404f,
                126f,
                "success",
                () => OpenStageDialog(baseStage),
                enabled: true,
                fontSize: 38);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 42f, 404f, 126f, 214f);
        }

        private void CloseDialog()
        {
            if (_dialogRoot != null) _dialogRoot.gameObject.SetActive(false);
        }
    }
}
