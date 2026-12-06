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
    public sealed class TitleView : MonoBehaviour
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

            // 1. 等比 Cover 铺满山水底图
            UiKit.CreateCoverBackground("MapBg", root, "images/bg/title_screen.jpg");

            // 2. 地图路径节点层
            _mapNodesRoot = UiKit.CreateRect("MapNodes", root);
            UiKit.Stretch(_mapNodesRoot);
            BuildMapNodes();

            // 3. 前景壳层
            _chromeRoot = UiKit.CreateRect("ChromeRoot", root);
            UiKit.Stretch(_chromeRoot);

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            ChromeWidgets.BuildHomeTopBar(_chromeRoot, _router);

            float plaqueTop = 112f + topSafe;
            BuildChapterHeader(_chromeRoot, plaqueTop);

            ChromeWidgets.BuildHomeLeftRail(_chromeRoot, plaqueTop + 108f, _router);
            ChromeWidgets.BuildChapterRewardDock(_chromeRoot, _currentChapter, _router);
            ChromeWidgets.BuildBottomNav(_chromeRoot, BottomTab.Home, _router);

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

        private void BuildChapterHeader(Transform parent, float topY)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            string name = db.GetChapterName(_currentChapter);

            const float plaqueW = 540f;
            const float plaqueH = 102f;
            var plaque = UiKit.CreateNamePlaque("ChapterPlaque", parent, name, plate: "scene", width: plaqueW, height: plaqueH, fontSize: 38);
            UiKit.AnchorTop(plaque, topY, plaqueW, plaqueH);
            _chapterPlaqueRt = plaque;
            _gmTapMounted = false;
            TryMountGmHotspot();

            bool hasPrev = _currentChapter > 1;
            bool hasNext = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);

            float arrowX = plaqueW * 0.5f + 50f;
            MountChapterArrow(parent, "PrevChapter", "images/ui/icon/nav_arrow_left.png", -arrowX, topY + 14f, hasPrev, () => ChangeChapter(-1));
            MountChapterArrow(parent, "NextChapter", "images/ui/icon/nav_arrow_right.png", arrowX, topY + 14f, hasNext, () => ChangeChapter(1));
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
            var rt = UiKit.AnchorTop((RectTransform)hit.transform, topY - 12f, 94f, 94f, xOff);
            var ic = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
            ic.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, 76f, 76f);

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
            if (db.Root.Defaults.ChapterMapBundledByCount != null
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
            float topLimitY = actualH * 0.5f - (PortraitViewport.TopSafeInsetDesign + 240f);
            float botLimitY = -actualH * 0.5f + (ChromeWidgets.EffectiveBottomNavReserve + 202f);

            for (int i = 0; i < stages.Count; i++)
            {
                var stage = stages[i];
                var pt = points[Mathf.Min(i, points.Count - 1)];
                bool unlocked = pd.IsUnlocked(stage);
                int stars = pd.StarsOf(stage.Id);
                int eliteStars = pd.StarsOf(stage.Id + eliteSuffix);
                bool isActive = stage.Id == highlightId;
                bool showElite = !stage.IsBoss && unlocked && stage.Type == "normal" && stars >= eliteUnlockStars;

                float px = Mathf.Clamp((pt.X - 0.5f) * coverW, -400f, 430f);
                float py = Mathf.Clamp((0.5f - pt.Y) * coverH, botLimitY, topLimitY);
                var nodePos = new Vector2(px, py);
                allNodeCenters.Add(nodePos);
                if (isActive && unlocked && stars == 0) activeNodeCenter = nodePos;

                float nodeW = showElite ? 108f : 98f;
                float nodeH = showElite ? 94f : 82f;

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
                        _homeStartGuide?.Complete();
                        _dialogEliteMode = false;
                        OpenStageDialog(stage);
                    });
                }

                Sprite pedestalSp = showElite
                    ? AssetLoader.LoadHorizontalSliceSync("images/ui/map/elite_nodes_sheet.png", 4, Mathf.Clamp(eliteStars, 0, 3))
                    : AssetLoader.LoadHorizontalSliceSync("images/ui/map/nodes_sheet.png", 3, !unlocked ? 2 : (stars > 0 ? 0 : (isActive ? 1 : 0)));

                var stone = UiKit.CreateImage("Pedestal", wrt, Color.white);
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
                    var numTxt = UiKit.CreateText("Num", wrt, stage.Index.ToString(), 28, numCol, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorCenter((RectTransform)numTxt.transform, 0f, 18f, 62f, 38f);
                    UiKit.AddOutline(numTxt, UiTheme.Hex(0xFFFDF6), 2.4f);
                }
                else
                {
                    var lockImg = UiKit.CreateImage("Lock", wrt, Color.white);
                    lockImg.sprite = UiSprites.PadlockIcon();
                    lockImg.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)lockImg.transform, 0f, 18f, 36f, 36f);
                }

                if (stars > 0)
                {
                    var starRow = UiKit.CreateStarRow(wrt, stars, 3, starSize: 34f, gap: 4f);
                    UiKit.AnchorCenter(starRow, 0f, 66f, starRow.sizeDelta.x, starRow.sizeDelta.y);
                }

                // 无白边红色 New 标签（对齐 chapterMapView.ts）
                if (isActive && unlocked && stars == 0)
                {
                    var newPill = UiKit.CreateRoundedPanel("NewBadge", wrt, UiTheme.Hex(0xE8554D), Color.clear, 8, 0f);
                    var nrt = UiKit.AnchorCenter((RectTransform)newPill.transform, 40f, 50f, 56f, 26f);
                    var nt = UiKit.CreateText("T", nrt, "New", 17, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)nt.transform);
                }

                string labelText = unlocked ? $"{stage.Index}. {stage.Name}" : "未解锁";
                var nameTxt = UiKit.CreateText(
                    "StageLabel",
                    wrt,
                    labelText,
                    23,
                    unlocked ? UiTheme.Hex(0xFFFDF6) : UiTheme.Hex(0xDCE8E6),
                    TextAnchor.UpperCenter,
                    false,
                    true);
                UiKit.AnchorCenter((RectTransform)nameTxt.transform, 0f, -44f, 218f, 34f);
                UiKit.AddOutline(nameTxt, UiTheme.Hex(0x0B1A20, 0.94f), 2.4f);
            }

            if (activeNodeCenter.HasValue)
            {
                BuildPlayerMarker(activeNodeCenter.Value, allNodeCenters);
            }
        }

        private void BuildPlayerMarker(Vector2 targetPos, List<Vector2> allNodeCenters)
        {
            var pd = PlayerData.Instance;
            string leaderId = pd.LeaderId;

            // 自动避让相邻关卡节点与文字标签（评估右/左/右下/左下 4 组候选位，确保「从这里出发!」气泡与所有 StageLabel 零碰撞）
            var candidates = new Vector2[]
            {
                new Vector2(Mathf.Clamp(targetPos.x + 92f, -340f, 410f), targetPos.y + 44f),
                new Vector2(Mathf.Clamp(targetPos.x - 106f, -340f, 410f), targetPos.y + 44f),
                new Vector2(Mathf.Clamp(targetPos.x - 112f, -340f, 410f), targetPos.y + 6f),
                new Vector2(Mathf.Clamp(targetPos.x + 104f, -340f, 410f), targetPos.y + 6f),
            };
            Vector2 best = candidates[0];
            float bestScore = float.NegativeInfinity;
            for (int c = 0; c < candidates.Length; c++)
            {
                var cand = candidates[c];
                // 气泡在 marker 顶部（h=138, top 42 => center y = cand.y + 48, halfW=84, halfH=21）
                Rect bRect = new Rect(cand.x - 90f, cand.y + 24f, 180f, 50f);
                float minClearance = 999f;
                bool overlapsAny = false;
                for (int i = 0; i < allNodeCenters.Count; i++)
                {
                    var n = allNodeCenters[i];
                    // 每个节点的 StageLabel 位于 (n.x, n.y - 44), 宽 218 高 36；节点主体 (n.x, n.y), 宽 108 高 94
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
                    // 若非当前目标节点，也避让其它节点本体
                    if ((n - targetPos).sqrMagnitude > 4f)
                    {
                        Rect nodeRect = new Rect(n.x - 56f, n.y - 48f, 112f, 96f);
                        if (bRect.Overlaps(nodeRect)) { overlapsAny = true; break; }
                    }
                }
                // 避免过于靠近左侧功能栏（x < -330）
                float railPenalty = cand.x < -310f ? 200f : 0f;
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

            // 深墨青玉鎏金气泡 + 向下三角尾尖
            var bubble = UiKit.CreateRoundedPanel("SpeechBubble", marker, UiTheme.Hex(0x10242C, 0.96f), UiTheme.ChampagneGold, 14, 2.4f);
            var brt = UiKit.AnchorTop((RectTransform)bubble.transform, 0f, 168f, 42f);
            var tip = UiKit.CreateText("Tip", brt, "从这里出发!", 21, UiTheme.Hex(0xFFF7DE), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tip.transform, 8, 2, 8, 2);

            var tailBorder = UiKit.CreateImage("TailBorder", marker, UiTheme.ChampagneGold);
            tailBorder.sprite = UiKit.WhiteSprite;
            var tbrt = UiKit.AnchorTop((RectTransform)tailBorder.transform, 35f, 18f, 18f);
            tbrt.localEulerAngles = new Vector3(0f, 0f, 45f);

            var tail = UiKit.CreateImage("Tail", marker, UiTheme.Hex(0x10242C));
            tail.sprite = UiKit.WhiteSprite;
            var trt = UiKit.AnchorTop((RectTransform)tail.transform, 34f, 13f, 13f);
            trt.localEulerAngles = new Vector3(0f, 0f, 45f);

            // 放大队长灵宠标（74×74 + 柔和金玉光晕，清晰活泼不显小气）
            if (!string.IsNullOrEmpty(leaderId))
            {
                var halo = UiKit.CreateImage("LeaderHalo", marker, new Color(0.95f, 0.84f, 0.50f, 0.48f));
                halo.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)halo.transform, 0f, -24f, 96f, 96f);

                var av = UiKit.CreateSpriteImage("LeaderAvatar", marker, AssetLoader.PetAvatarPath(leaderId, pd.PetStar(leaderId), pd.EquippedSkinOf(leaderId)), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)av.transform, 0f, -24f, 74f, 74f);
            }
        }

        // ═══════════ 1:1 复刻 StageEntryDialog.ts（无 enemy_portrait，固定「关卡详情」匾，单一「出战编队」CTA） ═══════════

        private void OpenStageDialog(StageDef baseStage)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            pd.SetHomeStage(baseStage.Id);

            bool canElite = !baseStage.IsBoss && baseStage.Type == "normal" && !pd.IsEliteStageId(baseStage.Id);
            bool eliteUnlocked = canElite && pd.IsEliteUnlocked(baseStage);
            var activeStage = (_dialogEliteMode && eliteUnlocked)
                ? (db.GetOrBuildEliteStage(baseStage) ?? baseStage)
                : baseStage;

            UiKit.ClearChildren(_dialogRoot);
            _dialogRoot.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _dialogRoot, "", new Color(0.08f, 0.06f, 0.04f, 0.55f), Color.white, 24, CloseDialog);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 892f;
            const float innerW = 778f;
            // 按是否含精英双胶囊与敌情对策动态计算高度（杜绝 Boss 关留大白或精英关拥挤）
            var mechPreview = Formulas.ResolveMechanics(activeStage.Mechanics, db);
            float enemyBoxH = mechPreview.CounterTags.Count > 0 ? 196f : 156f;
            float panelH = (canElite ? 1106f : 968f) + enemyBoxH;
            Color boxBg = UiTheme.RankRowBg;

            var card = UiKit.CreateRoundedPanel("Card", _dialogRoot, UiTheme.PanelBg, UiTheme.PanelBorder, 32, 4.5f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, panelW, panelH);
            UiKit.AddShadow(card, new Color(0.12f, 0.08f, 0.04f, 0.45f), 0, -10);

            // 固定「关卡详情」顶匾（骑上沿）+ 清雅无框关闭 ×
            var plaque = UiKit.CreateNamePlaque("ModalTitle", crt, "关卡详情", plate: "modal", width: 700f, height: 164f, fontSize: 58);
            UiKit.AnchorTop(plaque, -56f, 700f, 164f);

            var closeBtn = UiKit.CreateCloseButton(crt, CloseDialog);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 84f, 84f);

            float y = 114f;

            // 关卡名 + 真居中「章 · 属性 + 元素珠」行
            string shortLabel = $"{baseStage.Chapter}-{baseStage.Index} {baseStage.Name}";
            var stageTitle = UiKit.CreateText("StageName", crt, shortLabel, 46, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)stageTitle.transform, y, innerW, 56f);
            UiKit.AddOutline(stageTitle, UiTheme.Hex(0xFFF8EC), 2.5f);
            y += 62f;

            string metaStr = $"{db.GetChapterName(baseStage.Chapter)} · {BalanceDatabase.ElementName(baseStage.Element)}";
            float metaTextW = metaStr.Length * 26f + 16f;
            float metaTotalW = metaTextW + 46f;
            var metaRow = UiKit.CreateRect("MetaRow", crt);
            UiKit.AnchorTop(metaRow, y, metaTotalW, 42f);
            var metaTxt = UiKit.CreateText("MetaTxt", metaRow, metaStr, 26, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)metaTxt.transform, 0f, 2f, metaTextW, 38f);
            var metaOrb = UiKit.CreateSpriteImage("MetaOrb", metaRow, AssetLoader.OrbImagePath(baseStage.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)metaOrb.transform, 0f, 2f, 38f, 38f);
            y += 54f;

            // 普通 | 精英 双胶囊（凡普通非 Boss 关始终展示，未三星显示「精英 · 锁」）
            if (canElite)
            {
                string eliteSuffix = db.Root.EliteMode?.IdSuffix ?? "_elite";
                int normStars = pd.StarsOf(baseStage.Id);
                int elStars = pd.StarsOf(baseStage.Id + eliteSuffix);
                float segW = (innerW - 20f) * 0.5f;
                const float segH = 128f;

                BuildDifficultyPill(crt, "NormalPill", -(segW * 0.5f + 10f), y, segW, segH, "普通", normStars, !_dialogEliteMode, false, () =>
                {
                    if (!_dialogEliteMode) return;
                    _dialogEliteMode = false;
                    OpenStageDialog(baseStage);
                });
                BuildDifficultyPill(crt, "ElitePill", segW * 0.5f + 10f, y, segW, segH, eliteUnlocked ? "精英" : "精英 · 锁", elStars, _dialogEliteMode, !eliteUnlocked, () =>
                {
                    if (!eliteUnlocked)
                    {
                        UiKit.ShowToast($"{db.Root.EliteMode?.UnlockStars ?? 3} 星通关本关后解锁精英模式");
                        return;
                    }
                    if (_dialogEliteMode) return;
                    _dialogEliteMode = true;
                    OpenStageDialog(baseStage);
                });
                y += segH + 12f;

                string hintLine = _dialogEliteMode
                    ? $"难度 ×{db.Root.EliteMode?.DifficultyMult ?? 1.35:0.##} · 掉通用碎片"
                    : (eliteUnlocked ? "默认难度 · 标准奖励" : $"{db.Root.EliteMode?.UnlockStars ?? 3} 星通关本关后解锁精英");
                Color hintCol = _dialogEliteMode ? UiTheme.Recruit : UiTheme.TextSub;
                var mHint = UiKit.CreateText("ModeHint", crt, hintLine, 23, hintCol, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)mHint.transform, y, innerW, 32f);
                y += 46f;
            }
            else
            {
                string typeName = db.GetStageType(baseStage.Type)?.Name ?? "首领";
                var tLine = UiKit.CreateText("TypeLine", crt, $"关卡类型 · {typeName}", 25, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)tLine.transform, y, innerW, 34f);
                y += 48f;
            }

            // 已获星级 | 体力消耗 双并排浅奶油框
            int curStars = pd.StarsOf(activeStage.Id);
            int stamCost = StaminaService.StageStaminaCost(activeStage, false, false, db);
            float halfW = (innerW - 20f) * 0.5f;
            const float statH = 112f;

            var leftStat = UiKit.CreateRoundedPanel("StarBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var lsrt = UiKit.AnchorTop((RectTransform)leftStat.transform, y, halfW, statH, -(halfW * 0.5f + 10f));
            var lsLbl = UiKit.CreateText("L", lsrt, "已获星级", 22, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)lsLbl.transform, 10f, halfW, 30f);
            var lsStars = UiKit.CreateStarRow(lsrt, curStars, 3, starSize: 40f, gap: 6f);
            UiKit.AnchorBottom(lsStars, 18f, lsStars.sizeDelta.x, lsStars.sizeDelta.y);

            var rightStat = UiKit.CreateRoundedPanel("StamBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var rsrt = UiKit.AnchorTop((RectTransform)rightStat.transform, y, halfW, statH, halfW * 0.5f + 10f);
            var rsLbl = UiKit.CreateText("L", rsrt, "体力消耗", 22, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)rsLbl.transform, 10f, halfW, 30f);
            var rsVal = UiKit.CreateText("V", rsrt, stamCost.ToString(), 48, UiTheme.TextMain, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorBottom((RectTransform)rsVal.transform, 10f, halfW, 56f);
            y += statH + 22f;

            // 1. 星级回合门槛
            var (star2, star3) = Formulas.StarTurnThresholds(activeStage.StarTurnLimit);
            var threshBox = CreateDiamondHeaderBox(crt, "ThreshBox", "星级回合门槛", y, innerW, 204f, boxBg);
            string[] tTexts = { $"≤ {star3} 回合", $"≤ {star2} 回合", "通关即可" };
            int[] tStars = { 3, 2, 1 };
            for (int r = 0; r < 3; r++)
            {
                float ry = 36f + r * 52f;
                if (r > 0)
                {
                    var sep = UiKit.CreateImage($"Sep_{r}", threshBox, new Color(0.79f, 0.63f, 0.39f, 0.35f));
                    UiKit.AnchorTop((RectTransform)sep.transform, ry - 4f, innerW - 56f, 2f);
                }
                var sr = UiKit.CreateStarRow(threshBox, tStars[r], tStars[r], starSize: 30f, gap: 4f);
                UiKit.AnchorTopLeft(sr, 36f, ry + 8f, sr.sizeDelta.x, sr.sizeDelta.y);
                var vt = UiKit.CreateText($"V_{r}", threshBox, tTexts[r], 26, UiTheme.TextMain, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)vt.transform, 36f, ry + 4f, 260f, 40f);
            }
            y += 204f + 22f;

            // 2. 敌情摘要（分层排版：大字波次 + 淡色提示 + 琥珀色必带对策）
            var waveNames = new List<string>();
            var seenNames = new HashSet<string>();
            for (int i = 0; i < activeStage.Waves.Count; i++)
            {
                string wn = activeStage.Waves[i].Def?.Name ?? "敌方";
                if (seenNames.Add(wn)) waveNames.Add(wn);
            }
            string summaryLine = $"{activeStage.Waves.Count} 波 · {string.Join(" / ", waveNames)}";
            string hintPart = !string.IsNullOrEmpty(activeStage.HintText)
                ? activeStage.HintText
                : (mechPreview.Hints.Count > 0 ? string.Join("；", mechPreview.Hints) : $"推荐【{BalanceDatabase.ElementName(db.CounterElementOf(activeStage.Element))}】系克制 ×1.75");

            var enemyBox = CreateDiamondHeaderBox(crt, "EnemyBox", "敌情摘要", y, innerW, enemyBoxH, boxBg);
            var eSum = UiKit.CreateText("ESum", enemyBox, summaryLine, 30, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)eSum.transform, 32f, innerW - 48f, 40f);

            var eHint = UiKit.CreateText("EHint", enemyBox, hintPart, 23, UiTheme.TextSub, TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTop((RectTransform)eHint.transform, 78f, innerW - 48f, 52f);

            if (mechPreview.CounterTags.Count > 0)
            {
                var eCtr = UiKit.CreateText("ECtr", enemyBox, $"必带对策：{string.Join(" / ", mechPreview.CounterTags)}", 24, UiTheme.Hex(0xB0722C), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)eCtr.transform, 18f, innerW - 48f, 38f);
            }
            y += enemyBoxH + 22f;

            // 3. 通关奖励（居中对称）
            var rewardBox = UiKit.CreateRoundedPanel("RewardBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var rbrt = UiKit.AnchorTop((RectTransform)rewardBox.transform, y, innerW, 92f);
            var rGroup = UiKit.CreateRect("RGroup", rbrt);
            UiKit.AnchorCenter(rGroup, 0f, 0f, 628f, 52f);
            var rLbl = UiKit.CreateText("RLbl", rGroup, "通关奖励：", 26, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rLbl.transform, 0f, 6f, 138f, 40f);

            var rIc1 = UiKit.CreateSpriteImage("RIc1", rGroup, "images/ui/icon/currency_exp.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rIc1.transform, 144f, 3f, 46f, 46f);
            var rT1 = UiKit.CreateText("RT1", rGroup, _dialogEliteMode ? "更高经验  /" : "标准经验  /", 25, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rT1.transform, 198f, 6f, 168f, 40f);

            var rIc2 = UiKit.CreateSpriteImage("RIc2", rGroup, _dialogEliteMode ? "images/ui/icon/currency_shard.png" : "images/ui/icon/currency_coin.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rIc2.transform, 376f, 3f, 46f, 46f);
            var rT2 = UiKit.CreateText("RT2", rGroup, _dialogEliteMode ? "通用碎片" : "灵宠币", 25, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rT2.transform, 430f, 6f, 196f, 40f);

            // 单一底部绿色主 CTA：「出战编队」→ 始终进入编队页（对齐 StageEntryDialog.ts）
            var cta = UiKit.CreateActionButton(
                "TeamCta",
                crt,
                "出战编队",
                $"体力 {stamCost} · 当前 {pd.Stamina}/{pd.StaminaCap}",
                748f,
                136f,
                "success",
                () =>
                {
                    CloseDialog();
                    _router.OpenTeam(activeStage.Id, new BattleLaunchContext
                    {
                        Mode = _dialogEliteMode && eliteUnlocked ? "elite" : "mainline",
                        StageId = activeStage.Id,
                    });
                },
                enabled: true,
                fontSize: 42);
            UiKit.AnchorBottom((RectTransform)cta.transform, 46f, 748f, 136f);
        }

        private static void BuildDifficultyPill(
            Transform parent, string name, float xOff, float yTop, float w, float h,
            string title, int stars, bool selected, bool locked, Action onTap)
        {
            var outer = UiKit.CreatePill(name, parent, UiTheme.RankRowBg, locked ? UiTheme.PanelBorderSoft : UiTheme.ChampagneGold, 3f, raycast: true);
            var ort = UiKit.AnchorTop((RectTransform)outer.transform, yTop, w, h, xOff);

            Color coreFill = selected ? UiTheme.Success : (locked ? new Color(0.92f, 0.90f, 0.85f, 0.78f) : UiTheme.PanelBg);
            Color coreBorder = selected ? UiTheme.SuccessBorder : UiTheme.PanelBorder;
            var core = UiKit.CreatePill("Core", ort, coreFill, coreBorder, 2.4f);
            UiKit.Stretch((RectTransform)core.transform, 7, 7, 7, 7);

            Color titleCol = selected ? Color.white : (locked ? UiTheme.TextDisabled : UiTheme.TextMain);
            var t = UiKit.CreateText("Title", ort, title, 38, titleCol, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)t.transform, 14f, w - 24f, 52f);
            if (selected) UiKit.AddOutline(t, UiTheme.Hex(0x164215), 2.4f);

            var starIcon = UiKit.CreateStarRow(ort, 1, 1, starSize: 28f, gap: 0f);
            UiKit.AnchorBottom(starIcon, 22f, 28f, 28f, -34f);
            Color starCol = selected ? Color.white : (locked ? UiTheme.TextDisabled : UiTheme.Hex(0x2A63AD));
            var stTxt = UiKit.CreateText("Stars", ort, $"{stars}/3", 25, starCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottom((RectTransform)stTxt.transform, 18f, 80f, 34f, 26f);
            if (selected) UiKit.AddOutline(stTxt, UiTheme.Hex(0x164215), 1.8f);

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

        private static RectTransform CreateDiamondHeaderBox(Transform parent, string name, string title, float yTop, float w, float h, Color boxBg)
        {
            var box = UiKit.CreateRoundedPanel(name, parent, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var rt = UiKit.AnchorTop((RectTransform)box.transform, yTop, w, h);

            float capW = title.Length * 28f + 56f;
            var cap = UiKit.CreateImage("TitleCap", rt, boxBg);
            UiKit.AnchorTop((RectTransform)cap.transform, -14f, capW, 30f);

            var t = UiKit.CreateText("BoxTitle", rt, $"◆  {title}  ◆", 24, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)t.transform, -18f, capW + 30f, 36f);
            return rt;
        }

        private void CloseDialog()
        {
            if (_dialogRoot != null) _dialogRoot.gameObject.SetActive(false);
        }
    }
}
