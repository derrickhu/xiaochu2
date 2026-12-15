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
    /// 首页章节路径地图（1:1 复刻 src/scenes/TitleScene.ts + chapterMapView.ts + StageEntryDialog.ts）：
    /// - Cover 等比山水路径底图（title_screen.jpg，永不变形）
    /// - 左右切章箭头双侧常显贴紧章匾两端（不可点时半透 0.45）
    /// - 81×69 普通石墩 / 92×81 精英石墩，无首领红条，未解锁不可点击，裸 58×58 队长头像 + 带尾尖气泡
    /// - StageEntryDialog：固定「关卡详情」匾 + 普通|精英双胶囊 + 星/体双格 + 3 菱形标题淡奶油板 + 单一底部绿钮「出战编队」
    /// </summary>
    public sealed partial class TitleView : MonoBehaviour
    {
        private IAppRouter _router;
        private int _currentChapter = 1;
        private RectTransform _chromeRoot;
        private RectTransform _mapNodesRoot;
        private RectTransform _dialogRoot;
        private RectTransform _chapterPlaqueRt;
        private bool _gmTapMounted;
        private bool _dialogEliteMode;

        public void Init(IAppRouter router, int? preferredChapter = null)
        {
            _router = router;
            var disp = PlayerData.Instance.ResolveHomeDisplay(preferredChapter);
            _currentChapter = disp.Chapter;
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

            // 1. 等比 Cover 铺满六大章域山水仙道底图（第 1~4 章原青翠白玉阶，5~24 章按四章一域渐进切换赤焰/玄冰/星穹/天元金阙/归墟星渊）
            UiKit.CreateCoverBackground("MapBg", root, ResolveChapterRegionBgPath(_currentChapter));

            // 2. 地图路径节点层
            _mapNodesRoot = UiKit.CreateRect("MapNodes", root);
            UiKit.Stretch(_mapNodesRoot);
            BuildMapNodes();

            // 3. 前景壳层
            _chromeRoot = UiKit.CreateRect("ChromeRoot", root);
            UiKit.Stretch(_chromeRoot);

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            ChromeWidgets.BuildHomeTopBar(_chromeRoot, _router);

            float plaqueTop = 116f + topSafe;
            BuildChapterHeader(_chromeRoot, plaqueTop);
            ChromeWidgets.BuildChapterRewardDock(_chromeRoot, _currentChapter, _router, topY: plaqueTop + 102f);

            ChromeWidgets.BuildHomeLeftRail(_chromeRoot, plaqueTop + 174f, _router);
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

        /// <summary>按 6 大章域（每 4 章一域）解析世界地图底图路径：第 1~4 章走内置首屏 0ms 直出，5~24 章走共享 CDN 章域大地图。</summary>
        public static string ResolveChapterRegionBgPath(int chapter)
        {
            if (chapter <= 4) return "images/bg/title_screen.jpg";
            if (chapter <= 8) return "subpackages/pkg-scene/images/bg/chapter_region_2.jpg";
            if (chapter <= 12) return "subpackages/pkg-scene/images/bg/chapter_region_3.jpg";
            if (chapter <= 16) return "subpackages/pkg-scene/images/bg/chapter_region_4.jpg";
            if (chapter <= 20) return "subpackages/pkg-scene/images/bg/chapter_region_5.jpg";
            return "subpackages/pkg-scene/images/bg/chapter_region_6.jpg";
        }

        // 第 5~24 章（chapter_region_2~6.jpg）统一 S 形盘山仙道石阶中心坐标（已通过双图叠加视觉对齐校核）
        private static readonly List<MapPointDef> RegionPathPoints = new List<MapPointDef>
        {
            new MapPointDef { X = 0.55f, Y = 0.775f },
            new MapPointDef { X = 0.46f, Y = 0.680f },
            new MapPointDef { X = 0.58f, Y = 0.600f },
            new MapPointDef { X = 0.62f, Y = 0.525f },
            new MapPointDef { X = 0.44f, Y = 0.450f },
            new MapPointDef { X = 0.64f, Y = 0.365f },
            new MapPointDef { X = 0.53f, Y = 0.295f },
            new MapPointDef { X = 0.66f, Y = 0.228f },
        };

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

        private void PrepareMainline(StageDef stage)
        {
            _homeStartGuide?.Complete();
            _dialogEliteMode = false;
            MainlineEntry.Open(_router, stage, editTeam: true);
        }

        private void BuildPrimaryStartCta(Transform parent)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var stages = db.GetStagesOfChapter(_currentChapter);
            if (stages == null || stages.Count == 0) return;

            // 与地图光圈共用存档落点；普通地图节点仍可查看掉落、切精英和扫荡。
            var nextUncleared = db.GetStage(pd.ResolveHomeDisplay(_currentChapter).StageId);

            bool hasNextChapter = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);
            if (nextUncleared != null)
            {
                int cost = StaminaService.StageStaminaCost(nextUncleared, false, false, db);
                string sub = $"{nextUncleared.Chapter}-{nextUncleared.Index} {nextUncleared.Name}";
                if (cost == 0) sub += $" · {MainlineEntry.CostLabel(cost)}";
                ChromeWidgets.BuildHomeStartCta(parent, "出战编队", sub, cost, isAdvanceChapter: false,
                    onTap: () => PrepareMainline(nextUncleared));
            }
            else if (hasNextChapter)
            {
                string nextChName = db.GetChapterName(_currentChapter + 1);
                ChromeWidgets.BuildHomeStartCta(parent, $"前往第 {_currentChapter + 1} 章 ›", nextChName, 0, isAdvanceChapter: true, onTap: () =>
                {
                    ChangeChapter(+1);
                });
            }
            else if (_currentChapter >= db.Chapters.Count)
            {
                // 主线全章通关终局智能分流：未破精英关 → 魔神天元首通 → 每周公平杯冲冠 → 通天塔冲百层
                var kind = ResolveEndgameCtaKind(pd, out var nextElite);
                switch (kind)
                {
                    case EndgameCtaKind.EliteStage:
                    {
                        var eliteDef = db.GetOrBuildEliteStage(nextElite);
                        int cost = StaminaService.StageStaminaCost(eliteDef, false, false, db);
                        string sub = $"精英 {nextElite.Chapter}-{nextElite.Index} {nextElite.Name}";
                        var capTarget = nextElite;
                        ChromeWidgets.BuildHomeStartCta(parent, "征战精英关", sub, cost, isAdvanceChapter: true, onTap: () =>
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
                        });
                        break;
                    }
                    case EndgameCtaKind.DemonDescent:
                        ChromeWidgets.BuildHomeStartCta(parent, "魔神降临 ›", "首通赢限定 UR 碎片 · 产化境玄晶", 0, isAdvanceChapter: true, onTap: () =>
                        {
                            _homeStartGuide?.Complete();
                            _router.OpenOverlay(OverlayKind.DemonDescent);
                        });
                        break;
                    case EndgameCtaKind.ElementTower:
                        ChromeWidgets.BuildHomeStartCta(parent, "五行试炼塔 ›", $"单色精锐 {pd.ElementTowerTotalCleared()}/{ElementTowerService.TotalFloors} · 赢化境玄晶", 0, isAdvanceChapter: true, onTap: () =>
                        {
                            _homeStartGuide?.Complete();
                            _router.OpenTower();
                        });
                        break;
                    case EndgameCtaKind.WeeklyCup:
                        ChromeWidgets.BuildHomeStartCta(parent, "公平排位杯 ›", "本周冲王冠 · 零体力争锋", 0, isAdvanceChapter: true, onTap: () =>
                        {
                            _homeStartGuide?.Complete();
                            _router.OpenOverlay(OverlayKind.Rank, "cup");
                        });
                        break;
                    default:
                    {
                        int bestFl = pd.Raw.Tower != null ? pd.Raw.Tower.BestFloor : 0;
                        string sub = bestFl > 0 ? $"最高 {bestFl} 层 · 冲刺百层天尊" : "零体力肉鸽 · 冲击通天百层";
                        ChromeWidgets.BuildHomeStartCta(parent, "冲刺通天塔 ›", sub, 0, isAdvanceChapter: true, onTap: () =>
                        {
                            _homeStartGuide?.Complete();
                            _router.OpenTower();
                        });
                        break;
                    }
                }
            }
            else
            {
                var boss = stages[stages.Count - 1];
                int cost = StaminaService.StageStaminaCost(boss, false, false, db);
                string sub = $"{boss.Chapter}-{boss.Index} {boss.Name}";
                ChromeWidgets.BuildHomeStartCta(parent, "挑战首领", sub, cost, isAdvanceChapter: false,
                    onTap: () => PrepareMainline(boss));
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

        private void ChangeChapter(int delta)
        {
            int next = _currentChapter + delta;
            if (next < 1 || next > BalanceDatabase.Instance.Chapters.Count) return;
            if (!PlayerData.Instance.IsChapterUnlocked(next))
            {
                UiKit.ShowToast($"请先通关第 {next - 1} 章首领解锁第 {next} 章");
                return;
            }
            _currentChapter = next;
            PlayerData.Instance.SetHomeChapter(_currentChapter);
            PlayerData.Instance.ClearHomeStage();
            BuildScene();
        }

        private void BuildMapNodes()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var stages = db.GetStagesOfChapter(_currentChapter);
            List<MapPointDef> points = null;
            if (_currentChapter >= 5 && stages.Count == RegionPathPoints.Count)
            {
                points = RegionPathPoints;
            }
            else if (db.Root.Defaults.ChapterMapBundledByCount != null
                && db.Root.Defaults.ChapterMapBundledByCount.TryGetValue(stages.Count.ToString(), out var bundled))
            {
                points = bundled;
            }
            if (points == null || points.Count < stages.Count) points = db.Root.Defaults.ChapterMapPath;

            string highlightId = pd.ResolveHomeDisplay(_currentChapter).StageId;
            string eliteSuffix = db.Root.EliteMode?.IdSuffix ?? "_elite";
            int eliteUnlockStars = db.Root.EliteMode?.UnlockStars ?? 3;

            Vector2? activeNodeCenter = null;
            var allNodeCenters = new List<Vector2>(stages.Count);

            // 按 CoverAspectFitter 真实等比缩放同步路径节点坐标，确保 9:16 与 19.5:9 全面屏全部精准踩在白玉阶梯上！
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float coverH = Mathf.Max(actualH, PortraitViewport.DesignW * (16f / 9f));
            float coverW = coverH * (9f / 16f);
            float topLimitY = actualH * 0.5f - (PortraitViewport.TopSafeInsetDesign + 278f);
            float botLimitY = -actualH * 0.5f + (ChromeWidgets.EffectiveBottomNavReserve + 186f);

            string activeStageId = null;
            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var pt = points[Mathf.Min(i, points.Count - 1)];
                bool unlocked = pd.IsUnlocked(stage);
                int stars = pd.StarsOf(stage.Id);
                int eliteStars = pd.StarsOf(stage.Id + eliteSuffix);
                bool isActive = stage.Id == highlightId;
                bool showElite = !stage.IsBoss && unlocked && stage.Type == "normal" && stars >= eliteUnlockStars;

                float px = Mathf.Clamp((pt.X - 0.5f) * coverW, -292f, 292f);
                float py = Mathf.Clamp((0.5f - pt.Y) * coverH, botLimitY, topLimitY);
                var nodePos = new Vector2(px, py);
                allNodeCenters.Add(nodePos);
                if (isActive && unlocked && stars == 0)
                {
                    activeNodeCenter = nodePos;
                    activeStageId = stage.Id;
                }

                float nodeW = !unlocked && !stage.IsBoss ? 96f : (showElite ? 136f : 124f);
                float nodeH = !unlocked && !stage.IsBoss ? 68f : (showElite ? 94f : 88f);

                var nodeWrap = new GameObject($"Stage_{stage.Id}", typeof(RectTransform), typeof(Image));
                nodeWrap.transform.SetParent(_mapNodesRoot, false);
                var hitImg = nodeWrap.GetComponent<Image>();
                hitImg.color = new Color(0, 0, 0, 0);
                // 锁定节点完全不可交互（对齐 chapterMapView.ts wrap.eventMode='none'）
                hitImg.raycastTarget = unlocked;
                var wrt = UiKit.AnchorCenter((RectTransform)nodeWrap.transform, px, py, 128f, 124f);
                if (isActive && unlocked) _homeStartTargetRt = wrt;

                if (unlocked)
                {
                    var btn = nodeWrap.AddComponent<Button>();
                    btn.targetGraphic = hitImg;
                    btn.transition = Selectable.Transition.None;
                    nodeWrap.AddComponent<PressScaleFeedback>();
                    btn.onClick.AddListener(() =>
                    {
                        AudioManager.PlaySfx("ui_click", 0.75f);
                        if (isActive && !pd.IsTutorialDone("homeStart"))
                        {
                            PrepareMainline(stage);
                            return;
                        }
                        _homeStartGuide?.Complete();
                        _dialogEliteMode = false;
                        OpenStageDialog(stage);
                    });
                }

                // 当前主推关底层叠加暖金体积柔光，视线一眼聚焦！
                if (isActive && unlocked && stars == 0)
                {
                    var activeGlow = UiKit.CreateImage("ActiveGlow", wrt, new Color(1f, 0.84f, 0.36f, 0.52f));
                    activeGlow.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorCenter((RectTransform)activeGlow.transform, 0f, 10f, 168f, 134f);
                }

                Sprite pedestalSp = showElite
                    ? AssetLoader.LoadHorizontalSliceSync("images/ui/map/elite_nodes_sheet.png", 4, Mathf.Clamp(eliteStars, 0, 3))
                    : AssetLoader.LoadHorizontalSliceSync("images/ui/map/nodes_sheet.png", 3, !unlocked ? 2 : (stars > 0 ? 0 : (isActive ? 1 : 0)));

                var stone = UiKit.CreateImage("Pedestal", wrt, !unlocked && !stage.IsBoss ? new Color(1f, 1f, 1f, 0.88f) : Color.white);
                if (pedestalSp != null)
                {
                    stone.sprite = pedestalSp;
                    stone.preserveAspect = true;
                }
                else
                {
                    stone.sprite = UiSprites.Circle(
                        !unlocked ? UiTheme.Hex(0x9AA0A8) : (isActive ? UiTheme.Gold : UiTheme.PanelBg),
                        UiTheme.PanelBorder, 3f, 96);
                }
                UiKit.AnchorCenter((RectTransform)stone.transform, 0f, 12f, nodeW, nodeH);

                if (unlocked)
                {
                    Color numCol = isActive && stars == 0 ? UiTheme.Hex(0x6E3A08) : UiTheme.Hex(0x134239);
                    var numTxt = UiKit.CreateText("Num", wrt, stage.Index.ToString(), 36, numCol, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorCenter((RectTransform)numTxt.transform, 0f, 18f, 70f, 46f);
                    UiKit.AddOutline(numTxt, UiTheme.Hex(0xFFFDF6), 2.6f);
                }
                else
                {
                    var lockImg = UiKit.CreateImage("Lock", wrt, UiTheme.Hex(0x7A6848, 0.86f));
                    lockImg.sprite = UiSprites.PadlockIcon();
                    lockImg.preserveAspect = true;
                    float lockSz = stage.IsBoss ? 36f : 30f;
                    UiKit.AnchorCenter((RectTransform)lockImg.transform, 0f, 14f, lockSz, lockSz);
                }

                if (stars > 0)
                {
                    var starRow = UiKit.CreateStarRow(wrt, stars, 3, starSize: 36f, gap: 3f);
                    UiKit.AnchorCenter(starRow, 0f, 60f, starRow.sizeDelta.x, starRow.sizeDelta.y);
                }

                // 无白边红色 New 标签（30px 超清可读）
                if (isActive && unlocked && stars == 0)
                {
                    var newPill = UiKit.CreateRoundedPanel("NewBadge", wrt, UiTheme.Hex(0xE8554D), Color.clear, 10, 0f);
                    var nrt = UiKit.AnchorCenter((RectTransform)newPill.transform, 52f, 56f, 88f, 38f);
                    var nt = UiKit.CreateText("T", nrt, "New", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)nt.transform);
                }

                // 中景地图减噪：已解锁关显示清晰关名；山顶未解锁 Boss 关挂「首领」金红微徽标；普通未解锁关不堆砌重复「未解锁」大字！
                if (unlocked)
                {
                    var nameTxt = UiKit.CreateText(
                        "StageLabel",
                        wrt,
                        $"{stage.Index}. {stage.Name}",
                        31,
                        UiTheme.Hex(0xFFFDF6),
                        TextAnchor.UpperCenter,
                        false,
                        true);
                    UiKit.AnchorCenter((RectTransform)nameTxt.transform, 0f, -46f, 290f, 42f);
                    UiKit.AddOutline(nameTxt, UiTheme.Hex(0x0B1A20, 0.96f), 2.6f);
                }
                else if (stage.IsBoss)
                {
                    var bossPill = UiKit.CreatePill("BossTag", wrt, UiTheme.Hex(0x5E1816, 0.94f), UiTheme.Gold, 1.8f);
                    var bprt = UiKit.AnchorCenter((RectTransform)bossPill.transform, 0f, -46f, 134f, 40f);
                    var bt = UiKit.CreateText("T", bprt, "★ 首领", 30, UiTheme.Hex(0xFFE9A0), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)bt.transform);
                }
            }

            if (activeNodeCenter.HasValue)
            {
                bool showSpeech = !pd.IsTutorialDone("homeStart") || activeStageId == "1-1";
                BuildPlayerMarker(activeNodeCenter.Value, allNodeCenters, showSpeech);
            }
        }

        private void BuildPlayerMarker(Vector2 targetPos, List<Vector2> allNodeCenters, bool showSpeech)
        {
            var pd = PlayerData.Instance;
            string leaderId = pd.LeaderId;

            // 自动避让相邻关卡节点与文字标签（评估右/左/右下/左下 4 组候选位，确保队长与气泡零碰撞）
            var candidates = new Vector2[]
            {
                new Vector2(Mathf.Clamp(targetPos.x + 92f, -290f, 290f), targetPos.y + 42f),
                new Vector2(Mathf.Clamp(targetPos.x - 102f, -290f, 290f), targetPos.y + 42f),
                new Vector2(Mathf.Clamp(targetPos.x - 106f, -290f, 290f), targetPos.y + 8f),
                new Vector2(Mathf.Clamp(targetPos.x + 98f, -290f, 290f), targetPos.y + 8f),
            };
            Vector2 best = candidates[0];
            float bestScore = float.NegativeInfinity;
            for (int c = 0; c < candidates.Length; c++)
            {
                var cand = candidates[c];
                Rect bRect = showSpeech
                    ? new Rect(cand.x - 90f, cand.y + 24f, 180f, 50f)
                    : new Rect(cand.x - 48f, cand.y - 52f, 96f, 96f);
                float minClearance = 999f;
                bool overlapsAny = false;
                for (int i = 0; i < allNodeCenters.Count; i++)
                {
                    var n = allNodeCenters[i];
                    Rect lblRect = new Rect(n.x - 112f, n.y - 64f, 224f, 40f);
                    if (bRect.Overlaps(lblRect))
                    {
                        overlapsAny = true;
                        break;
                    }
                    float dx = Mathf.Max(0f, Mathf.Max(lblRect.xMin - bRect.xMax, bRect.xMin - lblRect.xMax));
                    float dy = Mathf.Max(0f, Mathf.Max(lblRect.yMin - bRect.yMax, bRect.yMin - lblRect.yMax));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    if (dist < minClearance) minClearance = dist;
                    if ((n - targetPos).sqrMagnitude > 4f)
                    {
                        Rect nodeRect = new Rect(n.x - 56f, n.y - 48f, 112f, 96f);
                        if (bRect.Overlaps(nodeRect)) { overlapsAny = true; break; }
                    }
                }
                float railPenalty = Mathf.Abs(cand.x) > 290f ? 200f : 0f;
                float score = (overlapsAny ? -1000f : minClearance) - railPenalty - c * 4f;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = cand;
                }
            }
            float mx = best.x;
            float my = best.y;

            var marker = UiKit.CreateRect("PlayerMarker", _mapNodesRoot);
            UiKit.AnchorCenter(marker, mx, my, 176f, 138f);

            if (showSpeech)
            {
                // 仅首关新手期显示 4× 墨玉鎏金精工气泡 + 无缝雕金指向箭头（彻底告别旋转白方块！）
                var bubble = UiTooltipKit.CreateFrame("SpeechBubble", marker, TooltipTheme.Obsidian, raycast: false);
                var brt = UiKit.AnchorTop((RectTransform)bubble.transform, -24f, 246f, 62f);
                UiKit.ApplySmartNineSlice(bubble, 62f, 246f);
                var tip = UiKit.CreateText("Tip", brt, "从这里出发!", 30, UiTheme.Hex(0xFFF7DE), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tip.transform, 16, 4, 16, 4);

                var arrow = UiTooltipKit.CreatePointerArrow(brt, TooltipTheme.Obsidian, pointUp: false, width: 34f, height: 19f);
                var art = (RectTransform)arrow.transform;
                art.anchorMin = art.anchorMax = new Vector2(0.5f, 0f);
                art.pivot = new Vector2(0.5f, 1f);
                art.anchoredPosition = new Vector2(0f, 8f);
            }

            // 透明全身队长灵宠 + 柔和体积背光 + 接地阴影（彻底无方框无圆框）
            if (!string.IsNullOrEmpty(leaderId))
            {
                float petY = showSpeech ? -26f : -6f;
                var halo = UiKit.CreateImage("LeaderHalo", marker, new Color(0.95f, 0.84f, 0.50f, 0.44f));
                halo.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)halo.transform, 0f, petY, 124f, 112f);

                var sh = UiKit.CreateImage("LeaderShadow", marker, new Color(0.03f, 0.04f, 0.05f, 0.46f));
                sh.sprite = UiSprites.GroundShadowOval();
                UiKit.AnchorCenter((RectTransform)sh.transform, 0f, petY - 42f, 70f, 20f);

                var av = UiKit.CreateSpriteImage("LeaderAvatar", marker, AssetLoader.PetShowcasePath(leaderId, pd.PetStar(leaderId), pd.EffectiveSkinOf(leaderId)), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)av.transform, 0f, petY, 102f, 102f);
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
