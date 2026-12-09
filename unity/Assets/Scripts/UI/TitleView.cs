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

            float plaqueTop = 116f + topSafe;
            BuildChapterHeader(_chromeRoot, plaqueTop);
            ChromeWidgets.BuildChapterRewardDock(_chromeRoot, _currentChapter, _router, topY: plaqueTop + 102f);

            ChromeWidgets.BuildHomeLeftRail(_chromeRoot, plaqueTop + 174f, _router);
            BuildPrimaryStartCta(_chromeRoot);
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

        private void BuildPrimaryStartCta(Transform parent)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var stages = db.GetStagesOfChapter(_currentChapter);
            if (stages == null || stages.Count == 0) return;

            StageDef nextUncleared = null;
            for (int i = 0; i < stages.Count; i++)
            {
                if (pd.IsUnlocked(stages[i]) && pd.StarsOf(stages[i].Id) <= 0)
                {
                    nextUncleared = stages[i];
                    break;
                }
            }

            bool hasNextChapter = _currentChapter < db.Chapters.Count && pd.IsChapterUnlocked(_currentChapter + 1);
            if (nextUncleared != null)
            {
                int cost = StaminaService.StageStaminaCost(nextUncleared, false, false, db);
                string sub = $"{nextUncleared.Chapter}-{nextUncleared.Index} {nextUncleared.Name}";
                var target = nextUncleared;
                ChromeWidgets.BuildHomeStartCta(parent, "开始挑战", sub, cost, isAdvanceChapter: false, onTap: () =>
                {
                    _homeStartGuide?.Complete();
                    _dialogEliteMode = false;
                    OpenStageDialog(target);
                });
            }
            else if (hasNextChapter)
            {
                string nextChName = db.GetChapterName(_currentChapter + 1);
                ChromeWidgets.BuildHomeStartCta(parent, $"前往第 {_currentChapter + 1} 章 ›", nextChName, 0, isAdvanceChapter: true, onTap: () =>
                {
                    ChangeChapter(+1);
                });
            }
            else
            {
                var boss = stages[stages.Count - 1];
                int cost = StaminaService.StageStaminaCost(boss, false, false, db);
                string sub = $"{boss.Chapter}-{boss.Index} {boss.Name}";
                ChromeWidgets.BuildHomeStartCta(parent, "挑战首领", sub, cost, isAdvanceChapter: false, onTap: () =>
                {
                    _homeStartGuide?.Complete();
                    _dialogEliteMode = false;
                    OpenStageDialog(boss);
                });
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
                // 仅首关新手期显示深墨青玉鎏金气泡，中后期保持仙山中景通透干净
                var bubble = UiKit.CreateRoundedPanel("SpeechBubble", marker, UiTheme.Hex(0x10242C, 0.96f), UiTheme.ChampagneGold, 14, 2.4f);
                var brt = UiKit.AnchorTop((RectTransform)bubble.transform, -10f, 226f, 52f);
                var tip = UiKit.CreateText("Tip", brt, "从这里出发!", 30, UiTheme.Hex(0xFFF7DE), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tip.transform, 8, 2, 8, 2);

                var tailBorder = UiKit.CreateImage("TailBorder", marker, UiTheme.ChampagneGold);
                tailBorder.sprite = UiKit.WhiteSprite;
                var tbrt = UiKit.AnchorTop((RectTransform)tailBorder.transform, 35f, 18f, 18f);
                tbrt.localEulerAngles = new Vector3(0f, 0f, 45f);

                var tail = UiKit.CreateImage("Tail", marker, UiTheme.Hex(0x10242C));
                tail.sprite = UiKit.WhiteSprite;
                var trt = UiKit.AnchorTop((RectTransform)tail.transform, 34f, 13f, 13f);
                trt.localEulerAngles = new Vector3(0f, 0f, 45f);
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

            // 黄金 1~3 秒前瞻预热：玩家阅读关卡详情的瞬间即以 Normal 级拉取编队底图 + 首波敌方 + 上阵5宠 + 候选池前12宠
            AssetLoader.PrewarmForStageEntry(activeStage);

            UiKit.ClearChildren(_dialogRoot);
            _dialogRoot.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _dialogRoot, "", new Color(0.08f, 0.06f, 0.04f, 0.55f), Color.white, 30, CloseDialog);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 988f;
            const float innerW = 892f;
            // 按是否含精英双胶囊与敌情对策动态计算高度（杜绝 Boss 关留大白或精英关拥挤）
            var mechPreview = Formulas.ResolveMechanics(activeStage.Mechanics, db);
            float enemyBoxH = mechPreview.CounterTags.Count > 0 ? 244f : 194f;
            float panelH = (canElite ? 1234f : 1084f) + enemyBoxH;
            Color boxBg = UiTheme.RankRowBg;

            var card = UiKit.CreateRoundedPanel("Card", _dialogRoot, UiTheme.PanelBg, UiTheme.PanelBorder, 32, 4.5f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, panelW, panelH);
            UiKit.AddShadow(card, new Color(0.12f, 0.08f, 0.04f, 0.45f), 0, -10);

            // 固定「关卡详情」顶匾（骑上沿）+ 清雅无框关闭 ×
            var plaque = UiKit.CreateNamePlaque("ModalTitle", crt, "关卡详情", plate: "modal", width: 720f, height: 164f, fontSize: 58);
            UiKit.AnchorTop(plaque, -56f, 720f, 164f);

            var closeBtn = UiKit.CreateCloseButton(crt, CloseDialog);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 84f, 84f);

            float y = 114f;

            // 关卡名 + 真居中「章 · 属性 + 元素珠」行
            string shortLabel = $"{baseStage.Chapter}-{baseStage.Index} {baseStage.Name}";
            var stageTitle = UiKit.CreateText("StageName", crt, shortLabel, 50, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)stageTitle.transform, y, innerW, 62f);
            UiKit.AddOutline(stageTitle, UiTheme.Hex(0xFFF8EC), 2.5f);
            y += 68f;

            string metaStr = $"{db.GetChapterName(baseStage.Chapter)} · {BalanceDatabase.ElementName(baseStage.Element)}";
            float metaTextW = metaStr.Length * 32f + 22f;
            float metaTotalW = metaTextW + 56f;
            var metaRow = UiKit.CreateRect("MetaRow", crt);
            UiKit.AnchorTop(metaRow, y, metaTotalW, 50f);
            var metaTxt = UiKit.CreateText("MetaTxt", metaRow, metaStr, 32, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)metaTxt.transform, 0f, 2f, metaTextW, 46f);
            var metaOrb = UiKit.CreateSpriteImage("MetaOrb", metaRow, AssetLoader.OrbImagePath(baseStage.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)metaOrb.transform, 0f, 1f, 48f, 48f);
            y += 62f;

            // 普通 | 精英 双胶囊（凡普通非 Boss 关始终展示，未三星显示「精英 · 锁」）
            if (canElite)
            {
                string eliteSuffix = db.Root.EliteMode?.IdSuffix ?? "_elite";
                int normStars = pd.StarsOf(baseStage.Id);
                int elStars = pd.StarsOf(baseStage.Id + eliteSuffix);
                float segW = (innerW - 20f) * 0.5f;
                const float segH = 140f;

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
                y += segH + 14f;

                string hintLine = _dialogEliteMode
                    ? $"难度 ×{db.Root.EliteMode?.DifficultyMult ?? 1.35:0.##} · 掉通用碎片"
                    : (eliteUnlocked ? "默认难度 · 标准奖励" : $"{db.Root.EliteMode?.UnlockStars ?? 3} 星通关本关后解锁精英");
                Color hintCol = _dialogEliteMode ? UiTheme.Recruit : UiTheme.TextSub;
                var mHint = UiKit.CreateText("ModeHint", crt, hintLine, 30, hintCol, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)mHint.transform, y, innerW, 42f);
                y += 54f;
            }
            else
            {
                string typeName = db.GetStageType(baseStage.Type)?.Name ?? "首领";
                var tLine = UiKit.CreateText("TypeLine", crt, $"关卡类型 · {typeName}", 32, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)tLine.transform, y, innerW, 44f);
                y += 56f;
            }

            // 已获星级 | 体力消耗 双并排浅奶油框
            int curStars = pd.StarsOf(activeStage.Id);
            int stamCost = StaminaService.StageStaminaCost(activeStage, false, false, db);
            float halfW = (innerW - 20f) * 0.5f;
            const float statH = 128f;

            var leftStat = UiKit.CreateRoundedPanel("StarBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var lsrt = UiKit.AnchorTop((RectTransform)leftStat.transform, y, halfW, statH, -(halfW * 0.5f + 10f));
            var lsLbl = UiKit.CreateText("L", lsrt, "已获星级", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)lsLbl.transform, 10f, halfW, 40f);
            var lsStars = UiKit.CreateStarRow(lsrt, curStars, 3, starSize: 48f, gap: 6f);
            UiKit.AnchorBottom(lsStars, 18f, lsStars.sizeDelta.x, lsStars.sizeDelta.y);

            var rightStat = UiKit.CreateRoundedPanel("StamBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var rsrt = UiKit.AnchorTop((RectTransform)rightStat.transform, y, halfW, statH, halfW * 0.5f + 10f);
            var rsLbl = UiKit.CreateText("L", rsrt, "体力消耗", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)rsLbl.transform, 10f, halfW, 40f);
            var rsVal = UiKit.CreateText("V", rsrt, stamCost.ToString(), 52, UiTheme.TextMain, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorBottom((RectTransform)rsVal.transform, 10f, halfW, 60f);
            y += statH + 24f;

            // 1. 星级回合门槛
            var (star2, star3) = Formulas.StarTurnThresholds(activeStage.StarTurnLimit);
            var threshBox = CreateDiamondHeaderBox(crt, "ThreshBox", "星级回合门槛", y, innerW, 228f, boxBg);
            string[] tTexts = { $"≤ {star3} 回合", $"≤ {star2} 回合", "通关即可" };
            int[] tStars = { 3, 2, 1 };
            for (int r = 0; r < 3; r++)
            {
                float ry = 42f + r * 58f;
                if (r > 0)
                {
                    var sep = UiKit.CreateImage($"Sep_{r}", threshBox, new Color(0.79f, 0.63f, 0.39f, 0.35f));
                    UiKit.AnchorTop((RectTransform)sep.transform, ry - 4f, innerW - 56f, 2f);
                }
                var sr = UiKit.CreateStarRow(threshBox, tStars[r], tStars[r], starSize: 38f, gap: 4f);
                UiKit.AnchorTopLeft(sr, 36f, ry + 8f, sr.sizeDelta.x, sr.sizeDelta.y);
                var vt = UiKit.CreateText($"V_{r}", threshBox, tTexts[r], 32, UiTheme.TextMain, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)vt.transform, 36f, ry + 4f, 300f, 48f);
            }
            y += 228f + 24f;

            // 2. 敌情摘要（分层排版：大字波次 + 清晰提示 + 琥珀色必带对策）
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
            var eSum = UiKit.CreateText("ESum", enemyBox, summaryLine, 35, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)eSum.transform, 34f, innerW - 44f, 48f);

            var eHint = UiKit.CreateText("EHint", enemyBox, hintPart, 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTop((RectTransform)eHint.transform, 88f, innerW - 44f, 80f);

            if (mechPreview.CounterTags.Count > 0)
            {
                var eCtr = UiKit.CreateText("ECtr", enemyBox, $"必带对策：{string.Join(" / ", mechPreview.CounterTags)}", 30, UiTheme.Hex(0xB0722C), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)eCtr.transform, 16f, innerW - 44f, 44f);
            }
            y += enemyBoxH + 24f;

            // 3. 通关奖励（居中对称）
            var rewardBox = UiKit.CreateRoundedPanel("RewardBox", crt, boxBg, UiTheme.PanelBorder, 18, 2.4f);
            var rbrt = UiKit.AnchorTop((RectTransform)rewardBox.transform, y, innerW, 102f);
            var rGroup = UiKit.CreateRect("RGroup", rbrt);
            UiKit.AnchorCenter(rGroup, 0f, 0f, 820f, 62f);
            var rLbl = UiKit.CreateText("RLbl", rGroup, "通关奖励：", 32, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rLbl.transform, 0f, 7f, 174f, 48f);

            var rIc1 = UiKit.CreateSpriteImage("RIc1", rGroup, "images/ui/icon/currency_exp.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rIc1.transform, 178f, 3f, 56f, 56f);
            var rT1 = UiKit.CreateText("RT1", rGroup, _dialogEliteMode ? "更高经验  /" : "标准经验  /", 31, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rT1.transform, 242f, 7f, 232f, 48f);

            var rIc2 = UiKit.CreateSpriteImage("RIc2", rGroup, _dialogEliteMode ? "images/ui/icon/currency_shard.png" : "images/ui/icon/currency_coin.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rIc2.transform, 482f, 3f, 56f, 56f);
            var rT2 = UiKit.CreateText("RT2", rGroup, _dialogEliteMode ? "通用碎片" : "灵宠币", 31, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rT2.transform, 546f, 7f, 240f, 48f);

            // 底部 CTA 区：已三星通关开放「一键扫荡 + 出战编队」双键并排；未满三星保持单一绿色「出战编队」大键
            if (curStars >= 3)
            {
                int sweepStamCost = Math.Max(stamCost, Math.Max(1, db.GetStageType(activeStage.Type).StaminaCost));
                var sweepBtn = UiKit.CreateActionButton(
                    "SweepCta",
                    crt,
                    "一键扫荡",
                    $"体力 {sweepStamCost} · 秒领三星",
                    404f,
                    148f,
                    "gold",
                    () =>
                    {
                        if (!pd.HasStamina(sweepStamCost))
                        {
                            _router.OpenOverlay(OverlayKind.Stamina, sweepStamCost.ToString());
                            return;
                        }
                        var sw = pd.SweepStage(activeStage);
                        if (!sw.Success)
                        {
                            if (sw.FailReason == "no_stamina")
                                _router.OpenOverlay(OverlayKind.Stamina, sweepStamCost.ToString());
                            else
                                UiKit.ShowToast("需 3 星通关本关后开启扫荡");
                            return;
                        }
                        AudioManager.PlaySfx("reward_get", 0.90f);
                        PlatformService.VibrateShort("medium");
                        string bonusTag = sw.FirstWinApplied ? " · 首胜×1.5" : "";
                        string univPart = sw.UniversalShards > 0 ? $" · 通用碎片 +{sw.UniversalShards}" : "";
                        UiKit.ShowToast($"扫荡完成！灵宠币 +{sw.Coins} · 经验 +{sw.Exp}{univPart}{bonusTag}");
                        _ = CloudSyncManager.Instance.FlushNowAsync("stage-sweep");
                        bool prevSup = SuppressAutoLiveOffers;
                        SuppressAutoLiveOffers = true;
                        BuildScene();
                        SuppressAutoLiveOffers = prevSup;
                        OpenStageDialog(baseStage);
                    },
                    enabled: true,
                    fontSize: 40);
                UiKit.AnchorBottom((RectTransform)sweepBtn.transform, 38f, 404f, 148f, -212f);

                var teamBtn = UiKit.CreateActionButton(
                    "TeamCta",
                    crt,
                    "出战编队",
                    $"当前体力 {pd.Stamina}/{pd.StaminaCap}",
                    404f,
                    148f,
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
                    fontSize: 40);
                UiKit.AnchorBottom((RectTransform)teamBtn.transform, 38f, 404f, 148f, 212f);
            }
            else
            {
                var cta = UiKit.CreateActionButton(
                    "TeamCta",
                    crt,
                    "出战编队",
                    $"体力 {stamCost} · 当前 {pd.Stamina}/{pd.StaminaCap}",
                    820f,
                    148f,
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
                    fontSize: 44);
                UiKit.AnchorBottom((RectTransform)cta.transform, 38f, 820f, 148f);
            }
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
            var t = UiKit.CreateText("Title", ort, title, 42, titleCol, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)t.transform, 14f, w - 24f, 58f);
            if (selected) UiKit.AddOutline(t, UiTheme.Hex(0x164215), 2.4f);

            var starIcon = UiKit.CreateStarRow(ort, 1, 1, starSize: 38f, gap: 0f);
            UiKit.AnchorBottom(starIcon, 22f, 38f, 38f, -42f);
            Color starCol = selected ? Color.white : (locked ? UiTheme.TextDisabled : UiTheme.Hex(0x2A63AD));
            var stTxt = UiKit.CreateText("Stars", ort, $"{stars}/3", 32, starCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottom((RectTransform)stTxt.transform, 18f, 108f, 42f, 32f);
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

            float capW = title.Length * 36f + 72f;
            var cap = UiKit.CreateImage("TitleCap", rt, boxBg);
            UiKit.AnchorTop((RectTransform)cap.transform, -18f, capW, 38f);

            var t = UiKit.CreateText("BoxTitle", rt, $"◆  {title}  ◆", 31, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)t.transform, -22f, capW + 32f, 44f);
            return rt;
        }

        private void CloseDialog()
        {
            if (_dialogRoot != null) _dialogRoot.gameObject.SetActive(false);
        }
    }
}
