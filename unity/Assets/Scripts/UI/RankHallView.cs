using System;
using System.Collections;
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
    /// 《灵宠消消塔》Style A 新国风仙侠「仙灵荣光榜」旗舰全屏排行榜系统：
    /// - 顶部：青玉仙宫荣光穹顶 + 青玉鎏金双折耳卷轴标题 + 左上「炫耀战绩」分享钮 + 2-1-3 立体荣耀高台（大尺寸王牌灵宠全身立绘 + 微信头像青金章 + 4 阶国风雕花称号 + 玉心点赞章）；
    /// - 中部：无缝深墨青玉微拱鎏金顶檐 + 双层深青玉内凹圆角槽 + 顶部每日点赞福利/定位我/刷新状态条 + 第 4~50 名宣白玉瓷榜卡滚动列表（原地局部刷新不闪烁、不回滚滚动条）；
    /// - 底部：吸底暖琥珀个人专属横幅（含实时追赶目标、未授权一键微信授权头像、发光【冲榜奖励】四页签宝箱）；
    /// - 底栏：左下深青玉返回键 + 实装四榜（通天塔 / 主线榜 / 战力榜 / 图鉴榜），0 锁定占位符；
    /// - 二级交互：点击任意高台或榜行直出「灵师 5 宠主力阵容名片」检视与点赞，点击宝箱直出四榜 24 档「冲榜进度奖励」弹窗。
    /// </summary>
    public static class RankHallView
    {
        private sealed class RankHallAnimator : MonoBehaviour
        {
            public readonly List<(RectTransform rt, float baseY, float phase)> FloatPets = new List<(RectTransform, float, float)>();
            public RectTransform FirstHaloRt;
            public Image FirstHaloImg;
            public RectTransform ChestIconRt;
            public RectTransform ChestGlowRt;
            public bool ChestPulse;
            private float _t;

            private void Update()
            {
                _t += Time.unscaledDeltaTime;
                for (int i = 0; i < FloatPets.Count; i++)
                {
                    var item = FloatPets[i];
                    if (item.rt == null) continue;
                    var p = item.rt.anchoredPosition;
                    item.rt.anchoredPosition = new Vector2(p.x, item.baseY + Mathf.Sin(_t * 2.4f + item.phase) * 5.5f);
                }
                if (FirstHaloRt != null && FirstHaloImg != null)
                {
                    float s = 1f + 0.06f * Mathf.Sin(_t * 2.2f);
                    FirstHaloRt.localScale = Vector3.one * s;
                    FirstHaloImg.color = new Color(1f, 0.89f, 0.48f, 0.34f + 0.10f * Mathf.Sin(_t * 2.2f));
                }
                if (ChestPulse && ChestIconRt != null)
                {
                    ChestIconRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_t * 5.6f) * 6.5f);
                    if (ChestGlowRt != null)
                        ChestGlowRt.localScale = Vector3.one * (1f + 0.10f * Mathf.Sin(_t * 4.2f));
                }
            }
        }

        private sealed class ViewCtx
        {
            public RectTransform Root;
            public RectTransform ModalLayer;
            public IAppRouter Router;
            public Action OnClose;
            public RankHallAnimator Anim;
            public RectTransform HeaderSlot;
            public RectTransform StageSlot;
            public RectTransform ScopeSlot;
            public RectTransform StatusSlot;
            public RectTransform ListViewport;
            public RectTransform ListContent;
            public ScrollRect Scroll;
            public RectTransform MeSlot;
            public RectTransform TabBarSlot;
            public float PanelTopY;
            public float ActualH;
            public CloudMultiRankResult CurrentData;
            public bool Loading;
            public int FetchSeq;
        }

        private const float TabBarBaseH = 156f;
        private const float ScopeBarH = 60f;
        private const float StatusBarH = 68f;
        private const float MeRowH = 154f;
        private const float ListRowH = 148f;
        private const float ListGap = 12f;

        private static RankBoardKind _activeBoard = RankBoardKind.Tower;
        private static RankScopeKind _activeScope = RankScopeKind.Tier;
        private static int _activeViewTier = 1;
        private static float _savedScrollY;
        private static ViewCtx _ctx;

        private static bool Alive => _ctx != null && _ctx.Root != null;

        public static void Open(
            RectTransform hostRoot,
            IAppRouter router,
            Action onClose,
            RankBoardKind? initialBoard = null,
            RankScopeKind? initialScope = null,
            int? initialTier = null)
        {
            if (initialBoard.HasValue)
            {
                if (initialBoard.Value != _activeBoard) _savedScrollY = 0f;
                _activeBoard = initialBoard.Value;
            }
            else if (RankCloudService.EffectiveTowerRankFloor() <= 0 && PlayerData.Instance.NormalStagesClearedCount() > 0)
            {
                // 若玩家尚未登塔但已开始推主线，智能默认落到「主线榜」让玩家第一眼即见自己排名与追赶目标！
                _activeBoard = RankBoardKind.Stage;
            }

            int myRealTier = RankCloudService.ComputeDivisionTier(PlayerData.Instance.CurrentTeamPower());
            if (initialScope.HasValue)
            {
                var resolved = initialScope.Value == RankScopeKind.Cohort ? RankScopeKind.Tier : initialScope.Value;
                if (resolved != _activeScope) _savedScrollY = 0f;
                _activeScope = resolved;
            }
            else
            {
                // 全游统一默认直接落入「玩家当前境界分层榜」（灵芽/聚灵/化神/仙尊），彻底告别千人一榜大杂烩！
                _activeScope = RankScopeKind.Tier;
            }

            _activeViewTier = initialTier.HasValue && initialTier.Value >= 1 && initialTier.Value <= 4
                ? initialTier.Value
                : myRealTier;

            UiKit.ClearChildren(hostRoot);

            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            float tabBarH = TabBarBaseH + botSafe;
            float spare = Mathf.Max(0f, actualH - PortraitViewport.DesignH - topSafe - botSafe);

            var root = UiKit.CreateRect("RankHallRoot", hostRoot);
            UiKit.Stretch(root);
            var anim = root.gameObject.AddComponent<RankHallAnimator>();

            // 1. 全屏底衬（与中下半深墨青玉 #132A33 统一）
            var bgFill = UiKit.CreateImage("HallBackdrop", root, UiTheme.Hex(0x132A33), raycast: true);
            UiKit.Stretch((RectTransform)bgFill.transform);

            // 2. 上半屏 Style A 青玉仙宫荣光穹顶底图（等比铺满宽 1080，顶部锚定）
            var hallBg = UiKit.CreateSpriteImage("HallPalaceBg", root, "images/ui/rank/rank_hall_bg.jpg", preserveAspect: true);
            float bgDrawH = PortraitViewport.DesignW * (1920f / 1080f);
            UiKit.AnchorTop((RectTransform)hallBg.transform, 0f, PortraitViewport.DesignW, bgDrawH);

            // 3. 顶部标题区（严格位于 topSafe 下方，居中卷轴右缘 x=800 远避微信右上胶囊）
            float hdrTopY = topSafe + 18f;
            var headerSlot = UiKit.CreateRect("HeaderSlot", root);
            UiKit.AnchorTop(headerSlot, hdrTopY, 520f, 108f);

            // 左上「炫耀战绩」缎金分享钮（≥62px 高度，左侧独立区不撞标题）
            var shareBtn = UiKit.CreateWarmGoldCtaButton("ShareRankBtn", root, "炫耀战绩", 192f, 64f, ShareCurrentBoard, fontSize: 32);
            UiKit.AnchorTopLeft((RectTransform)shareBtn.transform, 22f, hdrTopY + 22f, 192f, 64f);

            // 右上「★ 公平杯」每周公平杯赛入口（对称排布于 topSafe 安全线下，零体力拼技术冲王冠！）
            int myCrowns = PlayerData.Instance.WeeklyCupTotalCrowns;
            string cupBtnLabel = myCrowns > 0 ? $"★公平杯×{myCrowns}" : "★ 公平杯";
            var cupBtn = UiKit.CreateWarmGoldCtaButton("WeeklyCupBtn", root, cupBtnLabel, 210f, 64f, ShowWeeklyCupModal, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)cupBtn.transform, 22f, hdrTopY + 22f, 210f, 64f);

            // 4. 黄金腰线（高台底脚与深墨青玉列表仓的衔接线）
            float panelTopY = topSafe + 654f + spare * 0.16f;

            // 先建高台舞台层（在微拱顶檐下层，使微拱檐口优雅承托三座高台底脚）
            var stageSlot = UiKit.CreateRect("PodiumStage", root);
            UiKit.Stretch(stageSlot);

            // 5. 中下半屏深墨青玉主仓体 + 微拱鎏金顶檐 + 深墨青玉内凹圆角槽
            var bodyFill = UiKit.CreateImage("ListBodyFill", root, UiTheme.Hex(0x132A33), raycast: true);
            var bfRt = (RectTransform)bodyFill.transform;
            bfRt.anchorMin = Vector2.zero;
            bfRt.anchorMax = Vector2.one;
            bfRt.offsetMin = new Vector2(0f, tabBarH - 6f);
            bfRt.offsetMax = new Vector2(0f, -(panelTopY + 72f));

            var archImg = UiKit.CreateSpriteImage("ListArch", root, "images/ui/rank/rank_arch.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)archImg.transform, panelTopY, 1080f, 112f);

            float wellTop = panelTopY + 58f;
            float wellBot = tabBarH + 14f;
            var wellImg = UiKit.CreateSpriteImage("ListWell", root, "images/ui/rank/rank_well.png", preserveAspect: false, raycast: false, sliced: true);
            var wellRt = (RectTransform)wellImg.transform;
            wellRt.anchorMin = Vector2.zero;
            wellRt.anchorMax = Vector2.one;
            wellRt.offsetMin = new Vector2(22f, wellBot);
            wellRt.offsetMax = new Vector2(-22f, -wellTop);

            // 6. 槽顶三轨赛道切换器（新秀同期 / 本周冲榜 / 全服殿堂）+ 状态条（全部 ≥56px 触控）
            var scopeSlot = UiKit.CreateRect("ScopeSwitcherSlot", root);
            UiKit.AnchorTop(scopeSlot, wellTop + 10f, 1004f, ScopeBarH);

            var statusSlot = UiKit.CreateRect("StatusBarSlot", root);
            UiKit.AnchorTop(statusSlot, wellTop + 10f + ScopeBarH + 8f, 1004f, StatusBarH);

            // 7. 第 4~50 名弹性滚动榜卡视口
            float listTop = wellTop + 10f + ScopeBarH + 8f + StatusBarH + 10f;
            float listBot = wellBot + MeRowH + 22f;
            var viewport = UiKit.CreateRect("RankScrollViewport", root);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(34f, listBot);
            viewport.offsetMax = new Vector2(-34f, -listTop);
            viewport.gameObject.AddComponent<RectMask2D>();
            var dragHit = UiKit.CreateImage("DragHit", viewport, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.Stretch((RectTransform)dragHit.transform);

            var content = UiKit.CreateRect("RankScrollContent", viewport);
            content.anchorMin = new Vector2(0.5f, 1f);
            content.anchorMax = new Vector2(0.5f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(996f, 400f);

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.elasticity = 0.08f;
            scroll.scrollSensitivity = 42f;

            // 8. 底部吸底「我」专属暖琥珀横幅容器
            var meSlot = UiKit.CreateRect("StickySelfSlot", root);
            UiKit.AnchorBottom(meSlot, wellBot + 10f, 1004f, MeRowH);

            // 9. 最底部深墨青玉四榜切换 Dock（左返回 + 通天塔 / 主线榜 / 战力榜 / 图鉴榜）
            var tabBarSlot = UiKit.CreateRect("RankBottomDock", root);
            UiKit.AnchorBottom(tabBarSlot, 0f, 1080f, tabBarH);

            // 10. 二级弹窗专属顶层容器（灵师 5 宠阵容名片 & 四榜冲榜进度宝箱）
            var modalLayer = UiKit.CreateRect("RankSubModalLayer", root);
            UiKit.Stretch(modalLayer);

            _ctx = new ViewCtx
            {
                Root = root,
                ModalLayer = modalLayer,
                Router = router,
                OnClose = onClose,
                Anim = anim,
                HeaderSlot = headerSlot,
                StageSlot = stageSlot,
                ScopeSlot = scopeSlot,
                StatusSlot = statusSlot,
                ListViewport = viewport,
                ListContent = content,
                Scroll = scroll,
                MeSlot = meSlot,
                TabBarSlot = tabBarSlot,
                PanelTopY = panelTopY,
                ActualH = actualH,
            };

            RenderHeader();
            RenderScopeSwitcher();
            RenderBottomDock();
            LoadBoard(forceRefresh: false, showRefreshToast: false);
        }

        public static void OpenAuditScope(RankScopeKind scope, int? tier = null)
        {
            if (!Alive) return;
            _activeScope = scope == RankScopeKind.Cohort ? RankScopeKind.Tier : scope;
            if (tier.HasValue && tier.Value >= 1 && tier.Value <= 4) _activeViewTier = tier.Value;
            _savedScrollY = 0f;
            RenderHeader();
            RenderScopeSwitcher();
            LoadBoard(forceRefresh: false, showRefreshToast: false);
        }

        // ── 自动化实机 GPU 巡检快捷入口（仅打开当前可见二级弹窗，零影响线上逻辑） ──

        public static void OpenAuditTopPlayerCard()
        {
            if (!Alive) return;
            var entries = _ctx.CurrentData?.Top;
            if (entries != null && entries.Count > 0)
                ShowPlayerCard(entries[0], 1);
            else
                ShowPlayerCard(RankCloudService.Instance.BuildMyLocalEntry(), 0);
        }

        public static void OpenAuditProgressRewards()
        {
            if (!Alive) return;
            ShowProgressRewards(_activeBoard);
        }

        public static void CloseAuditSubModals()
        {
            if (!Alive || _ctx.ModalLayer == null) return;
            UiKit.ClearChildren(_ctx.ModalLayer);
        }

        // ════════════ 顶部标题 & 四榜底栏 ════════════

        private static void RenderHeader()
        {
            if (!Alive || _ctx.HeaderSlot == null) return;
            UiKit.ClearChildren(_ctx.HeaderSlot);

            var ribbon = UiKit.CreateSpriteImage("HeaderScroll", _ctx.HeaderSlot, "images/ui/rank/rank_scroll_hdr.png", preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)ribbon.transform, 0f, 0f, 520f, 108f);

            string hdrText;
            if (_activeScope == RankScopeKind.Tier)
                hdrText = $"{RankCloudService.BoardTabName(_activeBoard)} · {RankCloudService.DivisionName(_activeViewTier)}";
            else if (_activeScope == RankScopeKind.Weekly)
                hdrText = $"{RankCloudService.BoardTabName(_activeBoard)} · 周冲榜";
            else
                hdrText = RankCloudService.BoardTitle(_activeBoard);

            var titleTxt = UiKit.CreateText("BoardTitle", _ctx.HeaderSlot, hdrText, 42, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)titleTxt.transform, 0f, 6f, 380f, 58f);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x09161C, 0.96f), 2.8f);
        }

        private static void RenderScopeSwitcher()
        {
            if (!Alive || _ctx.ScopeSlot == null) return;
            var slot = _ctx.ScopeSlot;
            UiKit.ClearChildren(slot);

            int myTier = RankCloudService.ComputeDivisionTier(PlayerData.Instance.CurrentTeamPower());
            // 统一 5 段显性多层级段位切换条：灵芽境 / 聚灵境 / 化神境 / 仙尊境 / 全服总榜（玩家所属境界标 ★，零割裂！）
            const int count = 5;
            const float btnW = 194f;
            const float gap = 8f;
            float totalW = count * btnW + (count - 1) * gap;
            float startX = -totalW * 0.5f + btnW * 0.5f;

            for (int i = 0; i < count; i++)
            {
                bool isGlobalTab = i == 4;
                int tabTier = isGlobalTab ? 0 : (i + 1);
                bool isMyTier = !isGlobalTab && tabTier == myTier;
                bool on = isGlobalTab
                    ? _activeScope == RankScopeKind.Global
                    : (_activeScope == RankScopeKind.Tier && _activeViewTier == tabTier);

                string label = isGlobalTab
                    ? "全服总榜"
                    : (isMyTier ? $"★{RankCloudService.DivisionName(tabTier)}" : RankCloudService.DivisionName(tabTier));

                Color bgCol = on
                    ? UiTheme.Gold
                    : (isMyTier ? UiTheme.Hex(0x16443D) : UiTheme.Hex(0x16323C));
                Color txtCol = on
                    ? UiTheme.Hex(0x3B1F04)
                    : (isMyTier ? UiTheme.Hex(0x9EF5D8) : UiTheme.Hex(0xD4E8E4));

                int capTier = tabTier;
                bool capGlobal = isGlobalTab;
                var btn = UiKit.CreateButton($"ScopeTab_{(capGlobal ? "global" : $"tier_{capTier}")}", slot,
                    label, bgCol, txtCol, 30, () =>
                    {
                        var nextScope = capGlobal ? RankScopeKind.Global : RankScopeKind.Tier;
                        if (_activeScope == nextScope && (capGlobal || _activeViewTier == capTier)) return;
                        AudioManager.PlaySfx("ui_click", 0.78f);
                        _activeScope = nextScope;
                        if (!capGlobal) _activeViewTier = capTier;
                        _savedScrollY = 0f;
                        RenderHeader();
                        RenderScopeSwitcher();
                        LoadBoard(forceRefresh: false, showRefreshToast: false);
                    }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorCenter((RectTransform)btn.transform, startX + i * (btnW + gap), 0f, btnW, 58f);
            }
        }

        private static void RenderBottomDock()
        {
            if (!Alive || _ctx.TabBarSlot == null) return;
            UiKit.ClearChildren(_ctx.TabBarSlot);

            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            var bg = UiKit.CreateImage("DockBg", _ctx.TabBarSlot, UiTheme.Hex(0x0E2129), raycast: true);
            UiKit.Stretch((RectTransform)bg.transform);

            var topLine = UiKit.CreateImage("DockTopLine", _ctx.TabBarSlot, UiTheme.ChampagneGold);
            UiKit.AnchorTop((RectTransform)topLine.transform, 0f, 1080f, 3f);

            float contentCenterFromBot = botSafe + TabBarBaseH * 0.5f;

            // 左下青玉鎏金返回钮（全游统一 108×108 T0 雕金大圆返钮）
            var backImg = UiKit.CreateSpriteImage("RankBackBtn", _ctx.TabBarSlot, UiKit.T0BtnBackJadePath, preserveAspect: true, raycast: true, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.AddShadow(backImg, new Color(0.02f, 0.08f, 0.09f, 0.50f), 0f, -4f);
            var backRt = UiKit.AnchorBottomLeft((RectTransform)backImg.transform, 24f, botSafe + 20f, 108f, 108f);
            var backBtn = backImg.gameObject.AddComponent<Button>();
            backBtn.targetGraphic = backImg;
            backBtn.transition = Selectable.Transition.None;
            backImg.gameObject.AddComponent<PressScaleFeedback>();
            backBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                var onClose = _ctx?.OnClose;
                _ctx = null;
                onClose?.Invoke();
            });

            // 右侧 4 枚实装榜单切换 Tab（零锁定占位符！）
            var tabs = new (RankBoardKind Board, string Label, string IconPath)[]
            {
                (RankBoardKind.Tower, "通天塔", "images/ui/icon/rail_tower.png"),
                (RankBoardKind.Stage, "主线榜", "images/ui/icon/nav_home.png"),
                (RankBoardKind.Power, "战力榜", "images/ui/icon/nav_team.png"),
                (RankBoardKind.Codex, "图鉴榜", "images/ui/icon/nav_pet.png"),
            };

            float startX = 152f;
            float availW = 1080f - startX - 18f;
            float slotW = availW / tabs.Length;

            for (int i = 0; i < tabs.Length; i++)
            {
                var tb = tabs[i];
                bool active = _activeBoard == tb.Board;
                float cx = startX + slotW * (i + 0.5f);

                var slot = UiKit.CreateRect($"RankTab_{RankCloudService.BoardKey(tb.Board)}", _ctx.TabBarSlot);
                slot.anchorMin = new Vector2(0f, 0f);
                slot.anchorMax = new Vector2(0f, 0f);
                slot.pivot = new Vector2(0.5f, 0.5f);
                slot.anchoredPosition = new Vector2(cx, contentCenterFromBot);
                slot.sizeDelta = new Vector2(slotW - 10f, 134f);

                var hit = UiKit.CreateImage("Hit", slot, new Color(0f, 0f, 0f, 0.002f), raycast: true);
                UiKit.Stretch((RectTransform)hit.transform);

                if (active)
                {
                    var glow = UiKit.CreateImage("ActiveGlow", slot, new Color(0.32f, 0.88f, 0.74f, 0.32f));
                    glow.sprite = UiSprites.SoftGoldHalo();
                    UiKit.AnchorCenter((RectTransform)glow.transform, 0f, 12f, 160f, 118f);
                }

                var plate = UiKit.CreateSpriteImage("Plate", slot,
                    active ? "images/ui/rank/rank_tab_on.png" : "images/ui/rank/rank_tab_off.png",
                    preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)plate.transform, 0f, 16f, active ? 162f : 148f, active ? 100f : 92f);

                var icon = UiKit.CreateSpriteImage("Icon", slot, tb.IconPath, preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)icon.transform, 0f, 18f, active ? 82f : 70f, active ? 82f : 70f);
                if (!active) icon.color = new Color(0.84f, 0.92f, 0.92f, 0.88f);

                var lbl = UiKit.CreateText("Lbl", slot, tb.Label, active ? 31 : 30,
                    active ? UiTheme.NavTextActive : UiTheme.NavText, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lbl.transform, 2f, slotW - 6f, 38f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x08141A, 0.95f), 2.0f);

                // 若该榜有可领冲榜里程碑，显示精致红点角标
                if (PlayerData.Instance.CountClaimableRankMilestones(tb.Board) > 0)
                {
                    var dot = UiKit.CreateImage("BadgeDot", slot, UiTheme.Hex(0xF04438));
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.2f, 32);
                    UiKit.AnchorTopRight((RectTransform)dot.transform, 24f, 12f, 22f, 22f);
                }

                var btn = slot.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                slot.gameObject.AddComponent<PressScaleFeedback>();
                RankBoardKind targetBoard = tb.Board;
                btn.onClick.AddListener(() =>
                {
                    if (_activeBoard == targetBoard)
                    {
                        if (Alive && (_ctx.CurrentData == null || _ctx.CurrentData.Rank < 0))
                            LoadBoard(forceRefresh: true, showRefreshToast: true);
                        return;
                    }
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    _activeBoard = targetBoard;
                    _savedScrollY = 0f;
                    RenderHeader();
                    RenderBottomDock();
                    LoadBoard(forceRefresh: false, showRefreshToast: false);
                });
            }
        }

        // ════════════ 异步拉取 + 缓存秒开 + 原地局部刷新 ════════════

        private static void LoadBoard(bool forceRefresh, bool showRefreshToast)
        {
            if (!Alive) return;
            var ctx = _ctx;
            int seq = ++ctx.FetchSeq;
            var reqBoard = _activeBoard;
            var reqScope = _activeScope;
            int reqTier = _activeViewTier;

            var cached = RankCloudService.Instance.ReadBoardCache(reqBoard, reqScope, reqTier);
            if (cached != null)
            {
                ctx.Loading = false;
                ctx.CurrentData = cached;
                PopulateBoard(preserveScroll: false);
            }
            else
            {
                ctx.Loading = true;
                RenderLoadingSkeleton();
            }

            GameCoroutineRunner.Run(FetchBoardRoutine(ctx, seq, reqBoard, reqScope, reqTier, forceRefresh, showRefreshToast));
        }

        private static IEnumerator FetchBoardRoutine(
            ViewCtx ctx,
            int seq,
            RankBoardKind reqBoard,
            RankScopeKind reqScope,
            int reqTier,
            bool forceRefresh,
            bool showRefreshToast)
        {
            var task = RankCloudService.Instance.FetchBoardAsync(reqBoard, forceRefresh, 50, reqScope, reqTier);
            while (!task.IsCompleted) yield return null;
            if (_ctx != ctx || !Alive || seq != ctx.FetchSeq || reqBoard != _activeBoard || reqScope != _activeScope
                || (reqScope == RankScopeKind.Tier && reqTier != _activeViewTier)) yield break;

            ctx.Loading = false;
            var res = task.IsFaulted ? null : task.Result;
            if (res != null) ctx.CurrentData = res;
            PopulateBoard(preserveScroll: forceRefresh);

            if (showRefreshToast)
            {
                bool ok = res != null && !res.OfflineFallback && res.Rank >= 0;
                UiKit.ShowToast(ok ? "已同步最新分层榜单" : "网络开小差，已展示本地缓存");
            }
        }

        private static void ReRenderInPlace()
        {
            if (!Alive) return;
            if (_ctx.ListContent != null) _savedScrollY = _ctx.ListContent.anchoredPosition.y;
            PopulateBoard(preserveScroll: true);
            RenderBottomDock();
        }

        private static void RenderLoadingSkeleton()
        {
            if (!Alive) return;
            var ctx = _ctx;
            ctx.Anim.FloatPets.Clear();
            ctx.Anim.FirstHaloRt = null;
            ctx.Anim.FirstHaloImg = null;
            UiKit.ClearChildren(ctx.StageSlot);
            UiKit.ClearChildren(ctx.StatusSlot);
            UiKit.ClearChildren(ctx.ListContent);
            UiKit.ClearChildren(ctx.MeSlot);

            int[] podiumOrder = { 2, 3, 1 };
            for (int i = 0; i < podiumOrder.Length; i++)
                BuildPodiumVacant(ctx.StageSlot, podiumOrder[i], ctx.PanelTopY, "同步中…");

            RenderStatusBar(0, -1, 0, loading: true);

            float viewH = Mathf.Max(300f, ctx.ListViewport.rect.height);
            ctx.ListContent.sizeDelta = new Vector2(996f, viewH + 4f);
            ctx.ListContent.anchoredPosition = Vector2.zero;
            var ld = UiKit.CreateText("LoadingHint", ctx.ListContent, "正在同步全服灵师战绩…", 30, UiTheme.Hex(0xB8DCDA), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)ld.transform, 108f, 760f, 44f);

            BuildStickySelfBar(RankCloudService.Instance.BuildMyLocalEntry(), -1, null, 0, false, loading: true);
        }

        private static void PopulateBoard(bool preserveScroll)
        {
            if (!Alive) return;
            var ctx = _ctx;
            if (preserveScroll && ctx.ListContent != null)
                _savedScrollY = ctx.ListContent.anchoredPosition.y;

            ctx.Anim.FloatPets.Clear();
            ctx.Anim.FirstHaloRt = null;
            ctx.Anim.FirstHaloImg = null;
            ctx.Anim.ChestIconRt = null;
            ctx.Anim.ChestGlowRt = null;
            ctx.Anim.ChestPulse = false;

            UiKit.ClearChildren(ctx.StageSlot);
            UiKit.ClearChildren(ctx.StatusSlot);
            UiKit.ClearChildren(ctx.ListContent);
            UiKit.ClearChildren(ctx.MeSlot);

            var data = ctx.CurrentData ?? new CloudMultiRankResult { Board = RankCloudService.BoardKey(_activeBoard) };
            var entries = data.Top ?? new List<BackendMultiRankRow>();
            int myRank = data.Rank;

            // 1. 前三名 2-1-3 立体荣耀高台（先画 2、3，最后画中央冠军台确保居中压场）
            int[] podiumOrder = { 2, 3, 1 };
            for (int i = 0; i < podiumOrder.Length; i++)
            {
                int place = podiumOrder[i];
                int idx = place - 1;
                if (idx < entries.Count && entries[idx] != null)
                    BuildPodiumOne(ctx.StageSlot, entries[idx], place, ctx.PanelTopY);
                else
                    BuildPodiumVacant(ctx.StageSlot, place, ctx.PanelTopY, "虚位以待");
            }

            // 2. 顶部每日点赞福利 + 定位我 + 刷新状态条
            int total = Mathf.Max(data.Total, entries.Count);
            RenderStatusBar(total, myRank, entries.Count, loading: false);

            // 3. 第 4~50 名宣白玉瓷圆角榜卡列表
            float step = ListRowH + ListGap;
            int listCount = Mathf.Max(0, entries.Count - 3);
            float viewH = Mathf.Max(300f, ctx.ListViewport.rect.height);
            float totalH = Mathf.Max(viewH + 4f, listCount * step + 16f);
            ctx.ListContent.sizeDelta = new Vector2(996f, totalH);

            for (int i = 3; i < entries.Count; i++)
            {
                float topOffset = 8f + (i - 3) * step;
                BuildListRow(ctx.ListContent, entries[i], i + 1, topOffset);
            }

            if (listCount == 0)
            {
                string emptyHint = data.OfflineFallback && myRank < 0
                    ? "暂时连不上仙榜云端，请点右上「刷新」重试"
                    : entries.Count == 0
                        ? "仙榜虚位以待 · 快来夺下全服榜首留名！"
                        : "前 3 名已登荣耀高台，更多灵师正在赶来";
                var eh = UiKit.CreateText("EmptyHint", ctx.ListContent, emptyHint, 30, UiTheme.Hex(0xC2E2DE), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)eh.transform, 100f, 820f, 48f);
            }

            float maxScroll = Mathf.Max(0f, totalH - viewH);
            ctx.ListContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(_savedScrollY, 0f, maxScroll));

            // 4. 吸底「我」专属暖琥珀横幅 + 追赶目标 + 发光【冲榜奖励】大宝箱
            BackendMultiRankRow meRow = data.Self ?? RankCloudService.Instance.BuildMyLocalEntry(data.MyLikes, myRank);
            // 始终用本机最新进度保证底部栏零延迟反映刚闯完的关/刚升的战力
            var liveLocal = RankCloudService.Instance.BuildMyLocalEntry(Math.Max(data.MyLikes, meRow.Likes), myRank);
            meRow.TowerFloor = Math.Max(meRow.TowerFloor, liveLocal.TowerFloor);
            meRow.StageCleared = Math.Max(meRow.StageCleared, liveLocal.StageCleared);
            meRow.StageStars = Math.Max(meRow.StageStars, liveLocal.StageStars);
            if (!string.IsNullOrEmpty(liveLocal.MaxStageLabel)) meRow.MaxStageLabel = liveLocal.MaxStageLabel;
            meRow.Power = Math.Max(meRow.Power, liveLocal.Power);
            meRow.CodexCount = Math.Max(meRow.CodexCount, liveLocal.CodexCount);
            meRow.CodexStars = Math.Max(meRow.CodexStars, liveLocal.CodexStars);
            if (liveLocal.TeamIds != null && liveLocal.TeamIds.Count > 0)
            {
                meRow.LeaderPetId = liveLocal.LeaderPetId;
                meRow.TeamIds = liveLocal.TeamIds;
                meRow.TeamLevels = liveLocal.TeamLevels;
                meRow.TeamStars = liveLocal.TeamStars;
            }
            if (!string.IsNullOrEmpty(liveLocal.Name) && RankCloudService.HasAuthorizedHostProfile())
                meRow.Name = liveLocal.Name;
            if (!string.IsNullOrEmpty(liveLocal.AvatarUrl))
                meRow.AvatarUrl = liveLocal.AvatarUrl;

            FindChaseTarget(entries, myRank, out var prevEntry, out int others, out bool chasingTail);
            BuildStickySelfBar(meRow, myRank, prevEntry, others, chasingTail, loading: false);
        }

        private static void FindChaseTarget(
            List<BackendMultiRankRow> entries,
            int myRank,
            out BackendMultiRankRow prevEntry,
            out int others,
            out bool chasingTail)
        {
            prevEntry = null;
            chasingTail = false;
            if (myRank > 1 && myRank - 2 >= 0 && myRank - 2 < entries.Count)
            {
                prevEntry = entries[myRank - 2];
            }
            else if ((myRank == 0 || myRank > entries.Count) && entries.Count > 0)
            {
                prevEntry = entries[entries.Count - 1];
                chasingTail = true;
            }
            others = 0;
            for (int i = 0; i < entries.Count; i++)
                if (entries[i] != null && !entries[i].IsSelf) others++;
        }

        // ════════════ 顶部点赞福利 + 定位我 + 刷新状态栏（全部 ≥56px 触控） ════════════

        private static void RenderStatusBar(int total, int myRank, int entryCount, bool loading)
        {
            if (!Alive || _ctx.StatusSlot == null) return;
            var bar = _ctx.StatusSlot;
            UiKit.ClearChildren(bar);

            var bg = UiKit.CreateRoundedPanel("StatusBg", bar, UiTheme.Hex(0x0E242E, 0.90f), UiTheme.Hex(0x2A5B63, 0.72f), 18, 1.8f);
            UiKit.Stretch((RectTransform)bg.transform);

            var pd = PlayerData.Instance;
            var curData = _ctx.CurrentData;
            int myPower = pd.CurrentTeamPower();
            int myTier = RankCloudService.ComputeDivisionTier(myPower);
            int likesDone = pd.DailyRankLikesCount();
            bool likeFull = likesDone >= PlayerData.MaxDailyRankLikes;
            string weekKey = !string.IsNullOrEmpty(curData?.WeekKey) ? curData.WeekKey : CatchupLiveOpsService.CurrentBeijingWeekKey();
            bool showWeeklyChest = !loading && _activeScope == RankScopeKind.Weekly && !pd.HasClaimedWeeklyRankChest(weekKey);
            bool viewingOtherTier = _activeScope == RankScopeKind.Tier && _activeViewTier != myTier;

            string leftTxt;
            Color leftCol;
            if (loading)
            {
                leftTxt = $"正在同步{(_activeScope == RankScopeKind.Tier ? RankCloudService.DivisionName(_activeViewTier) : RankCloudService.ScopeTabLabel(_activeScope))}榜单…";
                leftCol = UiTheme.Hex(0xBCE2DF);
            }
            else if (_activeScope == RankScopeKind.Tier)
            {
                string divName = RankCloudService.DivisionName(_activeViewTier);
                string range = RankCloudService.DivisionRangeLabel(_activeViewTier);
                if (viewingOtherTier)
                {
                    leftTxt = $"观摩【{divName}】({range}) · 点高台借助战";
                    leftCol = UiTheme.Hex(0xFFE99A);
                }
                else
                {
                    int nextPow = RankCloudService.DivisionNextPower(myTier);
                    if (nextPow > 0)
                    {
                        int gapPow = Math.Max(1, nextPow - myPower);
                        leftTxt = $"本境({range}) · 差{RankCloudService.FormatPower(gapPow)}升【{RankCloudService.DivisionName(myTier + 1)}】";
                    }
                    else
                    {
                        leftTxt = $"巅峰仙尊殿堂({range}) · 至尊荣光";
                    }
                    leftCol = UiTheme.Hex(0x98F2D6);
                }
            }
            else if (_activeScope == RankScopeKind.Weekly)
            {
                int tier = curData != null && curData.WeeklyTier > 0 ? curData.WeeklyTier : 1;
                int brk = curData != null && curData.WeeklyBracket > 0 ? curData.WeeklyBracket : 1;
                leftTxt = $"本周20人{RankCloudService.WeeklyTierLabel(tier)}第{brk}组 · 比净增量";
                leftCol = UiTheme.Hex(0xFFE99A);
            }
            else if (!likeFull)
            {
                leftTxt = $"点赞领奖 {likesDone}/{PlayerData.MaxDailyRankLikes} · +{PlayerData.RankLikeRewardLingyu}玉 +{PlayerData.RankLikeRewardCoins}币";
                leftCol = UiTheme.Hex(0xFFE99A);
            }
            else
            {
                string totalPart = total > 0 ? $" · 共{total}位" : "";
                leftTxt = $"今日点赞福利已领完({PlayerData.MaxDailyRankLikes}/{PlayerData.MaxDailyRankLikes}){totalPart}";
                leftCol = UiTheme.Hex(0x88F0C4);
            }

            float rightUsed = 120f; // 刷新钮(106) + 右边距(8) + 间隙(6)
            if (showWeeklyChest)
                rightUsed += 130f + 8f + 124f + 8f; // 周宝箱 + 回本境
            else
                rightUsed += 128f + 8f; // 回本境 或 周冲榜

            float leftW = Mathf.Max(460f, 1004f - 16f - rightUsed - 8f);
            var infoTxt = UiKit.CreateText("StatusInfo", bar, leftTxt, 30, leftCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)infoTxt.transform, 16f, 10f, leftW, 48f);

            if (showWeeklyChest)
            {
                int myDelta = curData?.Self != null ? curData.Self.WeeklyDelta : 1;
                var wBtn = UiKit.CreateButton("WeeklyChestBtn", bar, "周宝箱", UiTheme.Gold, UiTheme.Hex(0x3B1F04), 30, () =>
                {
                    var got = pd.ClaimWeeklyRankChest(weekKey, Math.Max(1, myDelta));
                    if (!got.Any)
                    {
                        UiKit.ShowToast("推进一关或登塔一层后即可领取本周冲榜宝箱");
                        return;
                    }
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast($"周冲榜宝箱：灵玉+{got.Lingyu} 召唤券+{got.Tickets} 灵宠币+{got.Coins}");
                    _ctx?.Router?.RefreshActiveScene();
                    ReRenderInPlace();
                }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)wBtn.transform, 122f, 5f, 128f, 58f);

                var backTierBtn = UiKit.CreateButton("BackMyTierBtn", bar, "回本境", UiTheme.Hex(0x1E6A73), UiTheme.Hex(0xF5F9F8), 30, () =>
                {
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    _activeScope = RankScopeKind.Tier;
                    _activeViewTier = myTier;
                    _savedScrollY = 0f;
                    RenderHeader();
                    RenderScopeSwitcher();
                    LoadBoard(forceRefresh: false, showRefreshToast: false);
                }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)backTierBtn.transform, 258f, 5f, 122f, 58f);
            }
            else if (_activeScope == RankScopeKind.Weekly || viewingOtherTier)
            {
                var backTierBtn = UiKit.CreateButton("BackMyTierBtn", bar, "回本境", UiTheme.Hex(0x1E6A73), UiTheme.Hex(0xF5F9F8), 30, () =>
                {
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    _activeScope = RankScopeKind.Tier;
                    _activeViewTier = myTier;
                    _savedScrollY = 0f;
                    RenderHeader();
                    RenderScopeSwitcher();
                    LoadBoard(forceRefresh: false, showRefreshToast: false);
                }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)backTierBtn.transform, 122f, 5f, 128f, 58f);
            }
            else
            {
                var wkBtn = UiKit.CreateButton("WeeklySprintBtn", bar, "周冲榜", UiTheme.Hex(0x1B5E58), UiTheme.Hex(0xFFEFA8), 30, () =>
                {
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    _activeScope = RankScopeKind.Weekly;
                    _savedScrollY = 0f;
                    RenderHeader();
                    RenderScopeSwitcher();
                    LoadBoard(forceRefresh: false, showRefreshToast: false);
                }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)wkBtn.transform, 122f, 5f, 128f, 58f);
            }

            var refBtn = UiKit.CreateButton("RefreshRankBtn", bar, "刷新", UiTheme.Hex(0x275766), UiTheme.Hex(0xF5F9F8), 30, () =>
            {
                AudioManager.PlaySfx("ui_click", 0.75f);
                LoadBoard(forceRefresh: true, showRefreshToast: true);
            }, cornerRadius: 16, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)refBtn.transform, 8f, 5f, 106f, 58f);
        }

        private static void ScrollToMyRow(int myRank)
        {
            if (!Alive || _ctx.ListContent == null || _ctx.ListViewport == null || myRank < 4) return;
            float step = ListRowH + ListGap;
            float viewH = Mathf.Max(300f, _ctx.ListViewport.rect.height);
            float totalH = _ctx.ListContent.sizeDelta.y;
            float targetY = (myRank - 4) * step - viewH * 0.30f;
            float clamped = Mathf.Clamp(targetY, 0f, Mathf.Max(0f, totalH - viewH));
            _savedScrollY = clamped;
            GameCoroutineRunner.Run(SmoothScrollRoutine(_ctx.ListContent, clamped));
        }

        private static IEnumerator SmoothScrollRoutine(RectTransform content, float targetY)
        {
            if (content == null) yield break;
            float startY = content.anchoredPosition.y;
            float t = 0f;
            const float dur = 0.24f;
            while (t < dur && content != null)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / dur);
                float e = 1f - (1f - u) * (1f - u);
                content.anchoredPosition = new Vector2(0f, Mathf.Lerp(startY, targetY, e));
                yield return null;
            }
            if (content != null) content.anchoredPosition = new Vector2(0f, targetY);
        }

        // ════════════ 2-1-3 立体荣耀高台（王牌灵宠全身立绘 + 微信头像青金章 + 雕花称号 + 玉心点赞） ════════════

        private static void BuildPodiumOne(RectTransform stage, BackendMultiRankRow e, int place, float panelTopY)
        {
            bool isFirst = place == 1;
            float x = isFirst ? 0f : (place == 2 ? -338f : 338f);
            float pw = isFirst ? 368f : 320f;
            float ph = isFirst ? 248f : (place == 2 ? 208f : 194f);
            float archSolidAtX = panelTopY + (isFirst ? 20f : 38f);
            float podBotY = archSolidAtX + 26f;
            float podTopY = podBotY - ph;

            var slot = UiKit.CreateRect($"Podium_{place}", stage);
            UiKit.AnchorTop(slot, podTopY, pw, ph, x);

            // 1. 背后荣耀圣光环
            if (isFirst)
            {
                var halo = UiKit.CreateImage("ChampionHalo", slot, new Color(1f, 0.89f, 0.48f, 0.40f));
                halo.sprite = UiSprites.SoftGoldHalo();
                var hrt = UiKit.AnchorCenter((RectTransform)halo.transform, 0f, ph * 0.5f + 132f, 410f, 410f);
                _ctx.Anim.FirstHaloRt = hrt;
                _ctx.Anim.FirstHaloImg = halo;
            }
            else
            {
                var subHalo = UiKit.CreateImage("SubHalo", slot,
                    place == 2 ? new Color(0.56f, 0.94f, 0.88f, 0.30f) : new Color(1f, 0.80f, 0.56f, 0.28f));
                subHalo.sprite = UiSprites.SoftGoldHalo();
                UiKit.AnchorCenter((RectTransform)subHalo.transform, 0f, ph * 0.5f + 106f, 290f, 270f);
            }

            // 2. 高台主体贴图（原比例 368×248 / 320×208 / 320×194 零拉伸变形！）
            var pod = UiKit.CreateSpriteImage("Pedestal", slot, $"images/ui/rank/rank_podium_{place}.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)pod.transform);

            // 3. 高台之上：大佬的王牌灵宠大尺寸全身立绘 + 接地软影
            float deckTopLocalY = ph * 0.5f - 22f;
            float petSz = isFirst ? 260f : 216f;
            float petCenterY = deckTopLocalY + petSz * 0.47f;

            var shadow = UiKit.CreateImage("PetShadow", slot, new Color(0.06f, 0.12f, 0.14f, 0.34f));
            shadow.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)shadow.transform, 0f, deckTopLocalY + 2f, isFirst ? 196f : 162f, 34f);

            string petId = ResolvePodiumPetId(e);
            int leadStar = (e.TeamStars != null && e.TeamStars.Count > 0 && e.TeamStars[0] > 0) ? e.TeamStars[0] : 1;
            var petImg = UiKit.CreateImage("ChampionPet", slot, Color.white);
            petImg.sprite = UiSprites.TransparentSprite;
            petImg.preserveAspect = true;
            var petRt = UiKit.AnchorCenter((RectTransform)petImg.transform, 0f, petCenterY, petSz, petSz);
            LoadPetFullArtAsync(petImg, petId, leadStar);
            _ctx.Anim.FloatPets.Add((petRt, petCenterY, place * 1.15f));

            // 4. 头顶国风 4 阶雕花荣耀称号徽章
            var (titleTxt, titleTier) = RankCloudService.HonorTitleFor(place, e);
            float badgeY = deckTopLocalY + petSz + (isFirst ? 10f : 6f);
            BuildTitleBadge(slot, titleTxt, titleTier, 0f, badgeY, isFirst ? 0.94f : 0.84f);

            // 5. 高台左肩：玩家微信头像青金圆章（或灵宠头像，位于奖章上方独立呼吸区零碰撞）
            float avSz = isFirst ? 80f : 70f;
            BuildOrnateAvatar(slot, petId, e.AvatarUrl, gold: isFirst, -pw * 0.5f + 44f, deckTopLocalY + 52f, avSz, leadStar);

            // 6. 高台左上压角展翼金/银/铜名次奖章
            float medalSz = isFirst ? 86f : 76f;
            var medal = UiKit.CreateSpriteImage("RankMedal", slot, $"images/ui/rank/rank_medal_{place}.png", preserveAspect: true);
            var mrt = UiKit.AnchorCenter((RectTransform)medal.transform, -pw * 0.5f + (isFirst ? 44f : 40f), ph * 0.5f - (isFirst ? 68f : 64f), medalSz, medalSz);
            var mNum = UiKit.CreateText("Num", mrt, place.ToString(), isFirst ? 38 : 32, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)mNum.transform);
            UiKit.AddOutline(mNum, place == 1 ? UiTheme.Hex(0x522804) : (place == 2 ? UiTheme.Hex(0x0E2B32) : UiTheme.Hex(0x46200A)), 2.4f);

            // 7. 台面铭牌内的玩家昵称 + 本榜成绩（避让左侧奖章）
            Color plaqueOutline = place == 1 ? UiTheme.Hex(0x481014) : (place == 2 ? UiTheme.Hex(0x0D2B30) : UiTheme.Hex(0x3C1C0C));
            string cleanName = TruncateName(e.Name, 7);
            var nmTxt = UiKit.CreateText("Name", slot, cleanName, isFirst ? 32 : 30,
                e.IsSelf ? UiTheme.Hex(0xFFF080) : Color.white, TextAnchor.MiddleCenter, false, true);
            nmTxt.font = UiTheme.NicknameFont;
            UiKit.AnchorCenter((RectTransform)nmTxt.transform, 18f, isFirst ? 10f : (place == 2 ? 6f : 4f), pw - 90f, 38f);
            UiKit.AddOutline(nmTxt, plaqueOutline, 2.2f);

            var scTxt = UiKit.CreateText("Score", slot, RankCloudService.FormatShortPodiumScore(_activeBoard, e, _activeScope),
                isFirst ? 32 : 30, UiTheme.Hex(0xFFEBA0), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)scTxt.transform, 18f, -32f, pw - 48f, 40f);
            UiKit.AddOutline(scTxt, plaqueOutline, 2.4f);

            // 8. 点击高台或王牌灵宠 → 检视该强者的「5 宠主力阵容名片」（右缘避让高台右肩 LikeWrap 零重叠 + 按压缩放反馈）
            var inspectHit = UiKit.CreateImage("InspectHit", slot, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.AnchorCenter((RectTransform)inspectHit.transform, -44f, 88f, pw - 102f, ph + 196f);
            var inspectBtn = inspectHit.gameObject.AddComponent<Button>();
            inspectBtn.targetGraphic = inspectHit;
            inspectBtn.transition = Selectable.Transition.None;
            inspectHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.98f;
            inspectBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                ShowPlayerCard(e, place);
            });

            // 9. 高台右肩：立体鎏金玉心点赞钮 + 获赞数（抬升至台檐上方独立区，获赞数字清透零压檐！）
            BuildLikeButton(slot, e, pw * 0.5f - 38f, deckTopLocalY + 56f, isFirst ? 68f : 62f, onPodium: true);
        }

        private static void BuildPodiumVacant(RectTransform stage, int place, float panelTopY, string label)
        {
            bool isFirst = place == 1;
            float x = isFirst ? 0f : (place == 2 ? -338f : 338f);
            float pw = isFirst ? 368f : 320f;
            float ph = isFirst ? 248f : (place == 2 ? 208f : 194f);
            float archSolidAtX = panelTopY + (isFirst ? 20f : 38f);
            float podTopY = archSolidAtX + 26f - ph;

            var slot = UiKit.CreateRect($"PodiumVacant_{place}", stage);
            UiKit.AnchorTop(slot, podTopY, pw, ph, x);

            var pod = UiKit.CreateSpriteImage("Pedestal", slot, $"images/ui/rank/rank_podium_{place}.png", preserveAspect: true);
            pod.color = new Color(1f, 1f, 1f, 0.48f);
            UiKit.Stretch((RectTransform)pod.transform);

            var medal = UiKit.CreateSpriteImage("RankMedal", slot, $"images/ui/rank/rank_medal_{place}.png", preserveAspect: true);
            medal.color = new Color(1f, 1f, 1f, 0.72f);
            var mrt = UiKit.AnchorCenter((RectTransform)medal.transform, -pw * 0.5f + 42f, ph * 0.5f - 58f, isFirst ? 82f : 72f, isFirst ? 82f : 72f);
            var mNum = UiKit.CreateText("Num", mrt, place.ToString(), isFirst ? 36 : 32, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)mNum.transform);

            var lbl = UiKit.CreateText("VacantLbl", slot, label, isFirst ? 31 : 30, new Color(1f, 1f, 1f, 0.88f), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)lbl.transform, 16f, -6f, pw - 96f, 40f);
            UiKit.AddOutline(lbl, UiTheme.Hex(0x10222A, 0.90f), 2.0f);
        }

        // ════════════ 第 4~50 名宣白玉瓷圆角榜卡 ════════════

        private static void BuildListRow(RectTransform content, BackendMultiRankRow e, int rank, float topOffset)
        {
            var row = UiKit.CreateRect($"RankRow_{rank}", content);
            row.anchorMin = new Vector2(0.5f, 1f);
            row.anchorMax = new Vector2(0.5f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.anchoredPosition = new Vector2(0f, -topOffset);
            row.sizeDelta = new Vector2(972f, ListRowH);

            string cardPath = e.IsSelf ? "images/ui/rank/rank_row_me.png" : "images/ui/rank/rank_row.png";
            var bg = UiKit.CreateSpriteImage("CardBg", row, cardPath, preserveAspect: false, raycast: true, sliced: true);
            UiKit.Stretch((RectTransform)bg.transform);
            var rowTap = bg.gameObject.AddComponent<ScrollSafeClickable>();
            rowTap.PressScale = false;
            rowTap.OnClick = () => ShowPlayerCard(e, rank);

            // 1. 左侧立体大名次数字
            Color rkCol = rank <= 6 ? UiTheme.Hex(0xD88B14) : UiTheme.Hex(0x36525A);
            var rkTxt = UiKit.CreateText("RankNum", row, rank.ToString(), rank >= 100 ? 38 : 40, rkCol, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)rkTxt.transform, -418f, 2f, 108f, 68f);
            if (rank <= 6) UiKit.AddOutline(rkTxt, UiTheme.Hex(0x522C06, 0.85f), 2.2f);

            // 2. 雕花青金圆形头像框（微信头像优先，回落王牌灵宠高清头像）
            string petId = ResolvePodiumPetId(e);
            BuildOrnateAvatar(row, petId, e.AvatarUrl, gold: rank <= 6, -296f, 2f, 108f);

            // 3. 昵称 + 国风雕花称号徽章
            string nameDisp = TruncateName(e.Name, 8) + (e.IsSelf ? " (我)" : "");
            var nameTxt = UiKit.CreateText("Name", row, nameDisp, 31, e.IsSelf ? UiTheme.Hex(0x7A4206) : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            nameTxt.font = UiTheme.NicknameFont;
            UiKit.AnchorCenter((RectTransform)nameTxt.transform, -52f, 30f, 354f, 42f);

            var (titleTxt, titleTier) = RankCloudService.HonorTitleFor(rank, e);
            BuildTitleBadge(row, titleTxt, titleTier, -118f, -26f, 0.90f);

            // 4. 中右醒目本榜单一主成绩
            string scoreStr = RankCloudService.FormatBoardScore(_activeBoard, e, _activeScope);
            var scoreTxt = UiKit.CreateText("Score", row, scoreStr, 33, UiTheme.Hex(0x18484A), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)scoreTxt.transform, 214f, 2f, 260f, 48f);

            // 5. 最右侧立体玉心点赞章 + 获赞数
            BuildLikeButton(row, e, 412f, 8f, 70f, onPodium: false);
        }

        // ════════════ 底部吸底「我」专属暖琥珀横幅 + 实时追赶 + 发光【冲榜奖励】宝箱 ════════════

        private static void BuildStickySelfBar(
            BackendMultiRankRow me,
            int myRank,
            BackendMultiRankRow prev,
            int others,
            bool chasingTail,
            bool loading)
        {
            if (!Alive || _ctx.MeSlot == null) return;
            var meSlot = _ctx.MeSlot;
            UiKit.ClearChildren(meSlot);

            var bg = UiKit.CreateSpriteImage("SelfBarBg", meSlot, "images/ui/rank/rank_row_me.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.Stretch((RectTransform)bg.transform);

            // 1. 左侧我的名次
            if (myRank >= 1 && myRank <= 3)
            {
                var med = UiKit.CreateSpriteImage("MyMedal", meSlot, $"images/ui/rank/rank_medal_{myRank}.png", preserveAspect: true);
                var mrt = UiKit.AnchorCenter((RectTransform)med.transform, -424f, 2f, 82f, 82f);
                var mn = UiKit.CreateText("N", mrt, myRank.ToString(), 38, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, true, false);
                UiKit.Stretch((RectTransform)mn.transform);
                UiKit.AddOutline(mn, UiTheme.Hex(0x4E2804), 2.2f);
            }
            else if (myRank <= 0)
            {
                var rkTxt = UiKit.CreateText("MyRank", meSlot, loading ? "—" : "未上榜", loading ? 40 : 30,
                    UiTheme.Hex(0x8C520C), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorCenter((RectTransform)rkTxt.transform, -424f, 2f, 120f, 54f);
            }
            else
            {
                string rkStr = myRank > 999 ? "999+" : myRank.ToString();
                var rkTxt = UiKit.CreateText("MyRank", meSlot, rkStr, myRank >= 100 ? 38 : 40,
                    UiTheme.Hex(0x9E5A08), TextAnchor.MiddleCenter, true, false);
                UiKit.AnchorCenter((RectTransform)rkTxt.transform, -424f, 2f, 114f, 62f);
                UiKit.AddOutline(rkTxt, UiTheme.Hex(0xFFF7D4), 2.0f);
            }

            // 2. 个人青金头像框
            string myPetId = ResolvePodiumPetId(me);
            BuildOrnateAvatar(meSlot, myPetId, me.AvatarUrl, gold: true, -304f, 2f, 108f);

            // 3. 中部本榜成绩 + 精准实时追赶目标
            bool isWxPlat = PlatformService.Platform == MinigamePlatform.WeChat;
            bool isDyOrKsPlat = PlatformService.Platform == MinigamePlatform.Douyin || PlatformService.Platform == MinigamePlatform.Kuaishou;
            bool needHostAuth = (isWxPlat || isDyOrKsPlat) && !RankCloudService.HasAuthorizedHostProfile();
            float scoreW = needHostAuth ? 296f : 446f;
            float scoreCx = needHostAuth ? -86f : -12f;

            var myScoreTxt = UiKit.CreateText("MyScore", meSlot, RankCloudService.FormatBoardScore(_activeBoard, me, _activeScope),
                33, UiTheme.Hex(0x4A2D0C), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorCenter((RectTransform)myScoreTxt.transform, scoreCx, 24f, scoreW, 44f);

            string chaseStr = RankCloudService.FormatChaseTarget(_activeBoard, me, myRank, prev, others, chasingTail, loading);
            var chaseTxt = UiKit.CreateText("MyChase", meSlot, chaseStr, 30, UiTheme.Hex(0x7B4E1C), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorCenter((RectTransform)chaseTxt.transform, -6f, -24f, 466f, 40f);

            // 点击左侧个人信息区 → 打开「我的灵师名片」
            var selfHit = UiKit.CreateImage("SelfCardHit", meSlot, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.AnchorCenter((RectTransform)selfHit.transform, needHostAuth ? -210f : -124f, 0f, needHostAuth ? 520f : 700f, MeRowH - 12f);
            var selfBtn = selfHit.gameObject.AddComponent<Button>();
            selfBtn.targetGraphic = selfHit;
            selfBtn.transition = Selectable.Transition.None;
            selfHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.98f;
            selfBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                ShowPlayerCard(me, myRank > 0 ? myRank : 0);
            });

            // 微信/抖音/快手端未授权时，榜内直出「授权头像」钮
            if (needHostAuth)
            {
                string hostLabel = PlatformService.HostDisplayName;
                var authBtn = UiKit.CreateButton("RankWxAuthBtn", meSlot, "授权头像", UiTheme.Hex(0x1E7B74), Color.white, 30, async () =>
                {
                    if (isWxPlat)
                    {
                        UiKit.ShowToast($"请点击授权{hostLabel}头像昵称，即可上榜展示名片");
                        return;
                    }
                    var prof = await PlatformService.RequestHostProfileInteractiveAsync();
                    if (prof != null && (!string.IsNullOrEmpty(prof.Name) || !string.IsNullOrEmpty(prof.AvatarUrl)))
                    {
                        RankCloudService.SaveHostProfile(prof.Name, prof.AvatarUrl);
                        LoadBoard(forceRefresh: true, showRefreshToast: true);
                    }
                    else
                    {
                        UiKit.ShowToast($"请授权{hostLabel}头像昵称以上榜展示名片");
                    }
                }, cornerRadius: 16, addLabelOutline: false);
                var authRt = UiKit.AnchorCenter((RectTransform)authBtn.transform, 152f, 22f, 160f, 58f);
                if (isWxPlat)
                {
                    var binder = authBtn.gameObject.AddComponent<WxProfileButtonBinder>();
                    binder.Bind(authRt, prof =>
                    {
                        if (prof == null) return;
                        RankCloudService.SaveHostProfile(prof.Name, prof.AvatarUrl);
                        LoadBoard(forceRefresh: true, showRefreshToast: true);
                    });
                }
            }

            // 4. 最右侧：暖金呼吸光晕 + 发光【冲榜奖励】大宝箱按钮
            int claimableAll = PlayerData.Instance.CountAllClaimableRankMilestones();
            var chestSlot = UiKit.CreateRect("RankRewardsChestBtn", meSlot);
            UiKit.AnchorCenter(chestSlot, 386f, 0f, 178f, 146f);

            var outerGlow = UiKit.CreateImage("ChestGlow", chestSlot,
                new Color(1f, 0.68f, 0.16f, claimableAll > 0 ? 0.56f : 0.30f));
            outerGlow.sprite = UiSprites.SoftGoldHalo();
            var glowRt = UiKit.AnchorCenter((RectTransform)outerGlow.transform, 0f, 14f, 168f, 128f);

            var chestIc = UiKit.CreateSpriteImage("ChestIcon", chestSlot, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            var chestIcRt = UiKit.AnchorCenter((RectTransform)chestIc.transform, 0f, 24f, 84f, 84f);

            var chestLbl = UiKit.CreateText("ChestLbl", chestSlot, "冲榜奖励", 30, UiTheme.Hex(0xFFF6D0), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)chestLbl.transform, 0f, -46f, 168f, 36f);
            UiKit.AddOutline(chestLbl, UiTheme.Hex(0x4E2806, 0.96f), 2.4f);

            if (claimableAll > 0)
            {
                var badge = UiKit.CreateImage("ChestRedBadge", chestSlot, UiTheme.Hex(0xF04438));
                badge.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.2f, 40);
                var brt = UiKit.AnchorTopRight((RectTransform)badge.transform, 2f, 2f, 40f, 40f);
                var bTxt = UiKit.CreateText("Cnt", brt, claimableAll > 9 ? "9+" : claimableAll.ToString(), 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bTxt.transform);
                _ctx.Anim.ChestIconRt = chestIcRt;
                _ctx.Anim.ChestGlowRt = glowRt;
                _ctx.Anim.ChestPulse = true;
            }

            var chestHit = UiKit.CreateImage("ChestHit", chestSlot, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.Stretch((RectTransform)chestHit.transform);
            var chestBtn = chestSlot.gameObject.AddComponent<Button>();
            chestBtn.targetGraphic = chestHit;
            chestBtn.transition = Selectable.Transition.None;
            chestSlot.gameObject.AddComponent<PressScaleFeedback>();
            chestBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.80f);
                ShowProgressRewards(_activeBoard);
            });
        }

        // ════════════ 二级弹窗 A：「灵师 5 宠主力阵容名片」检视与点赞 ════════════

        private static void ShowPlayerCard(BackendMultiRankRow e, int rank)
        {
            if (!Alive || _ctx.ModalLayer == null || e == null) return;
            UiKit.ClearChildren(_ctx.ModalLayer);

            Action closeSub = () =>
            {
                if (Alive && _ctx.ModalLayer != null) UiKit.ClearChildren(_ctx.ModalLayer);
            };

            var scrim = UiKit.CreateButton("CardScrim", _ctx.ModalLayer, "", UiTheme.DarkOverlay, Color.white, 30, closeSub);
            UiKit.Stretch((RectTransform)scrim.transform);

            var panel = UiKit.CreateRoundedPanel("PlayerCardPanel", _ctx.ModalLayer, UiTheme.PanelBg, UiTheme.ChampagneGold, 30, 3.2f, raycast: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 10f, 976f, e.IsSelf ? 930f : 1024f);
            UiKit.AddShadow(panel, new Color(0.03f, 0.08f, 0.10f, 0.50f), 0f, -10f);

            // 顶部标题牌匾 + 关闭钮（标题文本挂入牌匾内部，杜绝越出父面板顶边）
            var titleBar = UiKit.CreateSpriteImage("CardTitleBar", prt, "images/ui/rank/rank_scroll_hdr.png", preserveAspect: true);
            var titleBarRt = UiKit.AnchorTop((RectTransform)titleBar.transform, -36f, 440f, 92f);
            var titleTxt = UiKit.CreateText("T", titleBarRt, e.IsSelf ? "我的灵师名片" : "灵师阵容名片", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)titleTxt.transform, 36, 12, 36, 12);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x09161C), 2.4f);

            var closeBtn = UiKit.CreateButton("CloseCardBtn", prt, "×", UiTheme.Hex(0x16333C), UiTheme.PlaqueGoldText, 36, closeSub, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 灵师身份摘要暗青卡
            var infoCard = UiKit.CreateRoundedPanel("SummaryCard", prt, UiTheme.ObsidianCard, UiTheme.ChampagneGold, 22, 2.2f);
            var icRt = UiKit.AnchorTop((RectTransform)infoCard.transform, 94f, 908f, 242f);

            string leadPet = ResolvePodiumPetId(e);
            BuildOrnateAvatar(icRt, leadPet, e.AvatarUrl, gold: (rank > 0 && rank <= 3), -352f, 0f, 150f);

            var nameTxt = UiKit.CreateText("CardName", icRt, TruncateName(e.Name, 10), 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            nameTxt.font = UiTheme.NicknameFont;
            UiKit.AnchorTopLeft((RectTransform)nameTxt.transform, 198f, 20f, 440f, 46f);

            var (honorTitle, honorTier) = RankCloudService.HonorTitleFor(rank > 0 ? rank : 999, e);
            BuildTitleBadge(icRt, honorTitle, honorTier, -142f, 14f, 0.90f);

            // 四榜核心全维战绩摘要
            string rkLabel = rank > 0 ? $"本榜第{rank}名" : "暂未上榜";
            string stagePart = !string.IsNullOrEmpty(e.MaxStageLabel) ? e.MaxStageLabel : (e.StageCleared > 0 ? $"过{e.StageCleared}关" : "初入仙途");
            string statLine1 = $"{rkLabel} · 通天塔{e.TowerFloor}层 · 主线{stagePart}";
            string statLine2 = $"战力{RankCloudService.FormatPower(e.Power)} · 图鉴{e.CodexCount} · 赞{e.Likes} · 助战{e.AssistCount}";

            var st1 = UiKit.CreateText("Stat1", icRt, statLine1, 30, UiTheme.Hex(0xDCEEEB), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)st1.transform, 198f, 138f, 694f, 38f);
            var st2 = UiKit.CreateText("Stat2", icRt, statLine2, 30, UiTheme.Hex(0xF6DC92), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)st2.transform, 198f, 182f, 694f, 38f);

            // 5 宠主力出战阵容陈列（抄作业核心区！）
            var secHdr = UiKit.CreateText("LineupHdr", prt, "主力出战阵容（5 宠编队）", 33, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)secHdr.transform, 356f, 540f, 42f);

            var db = BalanceDatabase.Instance;
            var ids = (e.TeamIds != null && e.TeamIds.Count > 0) ? e.TeamIds : new List<string> { leadPet };
            int count = Mathf.Min(5, ids.Count);
            float cardW = 172f;
            float cardH = 248f;
            float gap = 12f;
            float totalW = count * cardW + (count - 1) * gap;
            float left0 = -totalW * 0.5f + cardW * 0.5f;

            for (int i = 0; i < count; i++)
            {
                string pid = ids[i];
                var def = db.GetPet(pid);
                int lv = (e.TeamLevels != null && i < e.TeamLevels.Count && e.TeamLevels[i] > 0) ? e.TeamLevels[i] : 1;
                int star = (e.TeamStars != null && i < e.TeamStars.Count && e.TeamStars[i] > 0) ? e.TeamStars[i] : 1;
                int rarity = def?.Rarity ?? 1;

                var cell = UiKit.CreateSpriteImage($"LineupPet_{i}", prt, AssetLoader.RarityCardPath(rarity), preserveAspect: false, raycast: false);
                var crt = UiKit.AnchorTop((RectTransform)cell.transform, 412f, cardW, cardH, left0 + i * (cardW + gap));

                // 顶部队长/品质色带
                string topTag = i == 0 ? "队长" : RarityTagOf(rarity);
                var tagPill = UiKit.CreatePill("Tag", crt, i == 0 ? UiTheme.Gold : UiTheme.RarityColor(rarity), Color.clear, 0f);
                var trt = UiKit.AnchorTop((RectTransform)tagPill.transform, 6f, 94f, 32f);
                var tTxt = UiKit.CreateText("T", trt, topTag, 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tTxt.transform);
                UiKit.AddOutline(tTxt, UiTheme.Hex(0x0A161C), 1.6f);

                // 灵宠高清头像
                var pImg = UiKit.CreateImage("PetArt", crt, Color.white);
                pImg.sprite = UiSprites.TransparentSprite;
                pImg.preserveAspect = true;
                UiKit.AnchorTop((RectTransform)pImg.transform, 40f, 128f, 128f);
                LoadPetAvatarAsync(pImg, pid, star);

                // 等级 + 星级
                var lvTxt = UiKit.CreateText("Lv", crt, $"Lv.{lv}·★{star}", 30, UiTheme.Hex(0xFFE798), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lvTxt.transform, 44f, cardW - 6f, 34f);

                // 灵宠名称
                string petName = def != null ? def.Name : "灵宠";
                if (petName.Length > 5) petName = petName.Substring(0, 5);
                var pNm = UiKit.CreateText("PetName", crt, petName, 30, UiTheme.Hex(0xF6F4EC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)pNm.transform, 8f, cardW - 6f, 34f);

                // 抄作业智能对照标签（非本人名片时展示：已拥有 / 同系可替 / 暂未拥有）
                if (!e.IsSelf)
                {
                    var match = CatchupLiveOpsService.EvaluateCopyMatch(PlayerData.Instance, pid, db);
                    Color mBg = match.Kind == LineupCopyMatchKind.Owned
                        ? UiTheme.Hex(0x1C6E54)
                        : (match.Kind == LineupCopyMatchKind.ElementSubstitute ? UiTheme.Hex(0x8C5E18) : UiTheme.Hex(0x3C4F58));
                    Color mFg = match.Kind == LineupCopyMatchKind.Missing ? UiTheme.Hex(0xD4E2E4) : UiTheme.Hex(0xFFFDF2);
                    string mTxt = match.Kind == LineupCopyMatchKind.Owned
                        ? "✓ 已拥有"
                        : (match.Kind == LineupCopyMatchKind.ElementSubstitute ? "同系可替" : "暂未拥有");
                    var mPill = UiKit.CreatePill($"CopyTag_{i}", prt, mBg, Color.clear, 0f);
                    var mRt = UiKit.AnchorTop((RectTransform)mPill.transform, 676f, cardW - 4f, 40f, left0 + i * (cardW + gap));
                    var mLbl = UiKit.CreateText("T", mRt, mTxt, 30, mFg, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)mLbl.transform, 4, 2, 4, 2);
                }
            }

            // 底部行动 CTA：自己→炫耀战绩；他人→一键抄作业 + 左侧点赞致敬 + 右侧仙友助战
            if (e.IsSelf)
            {
                var shareCta = UiKit.CreateWarmGoldCtaButton("CardShareCta", prt, $"获赞 {e.Likes} · 炫耀战绩", 440f, 86f, ShareCurrentBoard);
                UiKit.AnchorBottom((RectTransform)shareCta.transform, 42f, 440f, 86f);
            }
            else
            {
                var pd = PlayerData.Instance;
                var copyBtn = UiKit.CreateActionButton(
                    "CardCopyTeamBtn",
                    prt,
                    "一键抄作业（智能同系替代）",
                    null,
                    824f,
                    84f,
                    "gold",
                    () =>
                    {
                        var plan = TeamDecisionHelper.BuildSmartCopyLineup(ids, pd.OwnedPetIds, pd.PetLevel, pd.PetStar, db);
                        if (plan.PetIds == null || plan.PetIds.Count == 0)
                        {
                            AudioManager.PlayErrorDenied();
                            UiKit.ShowToast("当前暂无可用灵宠");
                            return;
                        }
                        if (pd.ApplyTeamPreset(plan.PetIds))
                        {
                            AudioManager.PlayTeamEquip();
                            UiKit.ShowToast($"已一键套用编队：{plan.Summary}");
                            _ctx?.Router?.RefreshActiveScene();
                        }
                    },
                    enabled: true,
                    fontSize: 32);
                UiKit.AnchorTop((RectTransform)copyBtn.transform, 738f, 824f, 84f);

                bool liked = pd.HasLikedRankTargetToday(e.UserId);
                if (liked)
                {
                    var doneBtn = UiKit.CreateButton("CardLikedBtn", prt, $"今日已致敬 ({e.Likes})", UiTheme.DisabledBg, UiTheme.TextMain, 30, () =>
                    {
                        UiKit.ShowToast("今日已为该灵师点过赞啦");
                    }, cornerRadius: 22, addLabelOutline: false);
                    UiKit.AnchorBottom((RectTransform)doneBtn.transform, 42f, 396f, 84f, -212f);
                }
                else
                {
                    var likeCta = UiKit.CreateWarmGoldCtaButton("CardLikeCta", prt, $"点赞致敬 ({e.Likes})", 396f, 84f, () =>
                    {
                        TriggerLikeEntry(e, () => ShowPlayerCard(e, rank));
                    }, fontSize: 32);
                    UiKit.AnchorBottom((RectTransform)likeCta.transform, 42f, 396f, 84f, -212f);
                }

                var armed = pd.ActiveFriendAssist;
                bool sameArmed = armed != null && !string.IsNullOrEmpty(e.UserId) && armed.OwnerId == e.UserId;
                int freeLeft = pd.FreeAssistsRemaining;
                int adLeft = pd.AdAssistsRemaining;

                if (sameArmed)
                {
                    var armedBtn = UiKit.CreateButton("CardAssistArmedBtn", prt, "✓ 已挂载助战", UiTheme.Hex(0x1B6D5B), Color.white, 30, () =>
                    {
                        UiKit.ShowToast("已挂载该仙友王牌灵宠，下场战斗自动上阵！");
                    }, cornerRadius: 22, addLabelOutline: true);
                    UiKit.AnchorBottom((RectTransform)armedBtn.transform, 42f, 396f, 84f, 212f);
                }
                else if (freeLeft > 0)
                {
                    var borrowBtn = UiKit.CreateButton("CardAssistBtn", prt, $"借用助战 (余{freeLeft}次)", UiTheme.Hex(0x187464), Color.white, 30, () =>
                    {
                        TriggerAssistEntry(e, needAd: false, () => ShowPlayerCard(e, rank));
                    }, cornerRadius: 22, addLabelOutline: true);
                    UiKit.AnchorBottom((RectTransform)borrowBtn.transform, 42f, 396f, 84f, 212f);
                }
                else if (adLeft > 0)
                {
                    var adBorrowBtn = UiKit.CreateWarmGoldCtaButton("CardAssistAdBtn", prt, $"视频借助战 (余{adLeft})", 396f, 84f, () =>
                    {
                        TriggerAssistEntry(e, needAd: true, () => ShowPlayerCard(e, rank));
                    }, fontSize: 30);
                    UiKit.AnchorBottom((RectTransform)adBorrowBtn.transform, 42f, 396f, 84f, 212f);
                }
                else
                {
                    var fullBtn = UiKit.CreateButton("CardAssistFullBtn", prt, "今日助战已用完", UiTheme.DisabledBg, UiTheme.TextSub, 30, () =>
                    {
                        UiKit.ShowToast("今日仙友助战次数已用完，明天再来借用吧");
                    }, cornerRadius: 22, addLabelOutline: false);
                    UiKit.AnchorBottom((RectTransform)fullBtn.transform, 42f, 396f, 84f, 212f);
                }
            }
        }

        // ════════════ 二级弹窗 B：四榜 24 档「冲榜进度奖励」宝箱弹窗 ════════════

        private static float _savedRewardScrollY;

        private static void ShowProgressRewards(RankBoardKind tabBoard, bool preserveScroll = false)
        {
            if (!Alive || _ctx.ModalLayer == null) return;
            if (preserveScroll)
            {
                var snap = UiKit.CaptureFirstScrollState(_ctx.ModalLayer);
                if (snap.Valid) _savedRewardScrollY = snap.ContentY;
            }
            else
            {
                _savedRewardScrollY = 0f;
            }
            UiKit.ClearChildren(_ctx.ModalLayer);

            Action closeSub = () =>
            {
                if (Alive && _ctx.ModalLayer != null) UiKit.ClearChildren(_ctx.ModalLayer);
            };

            var scrim = UiKit.CreateButton("RewScrim", _ctx.ModalLayer, "", UiTheme.DarkOverlay, Color.white, 30, closeSub);
            UiKit.Stretch((RectTransform)scrim.transform);

            float ph = Mathf.Min(1420f, _ctx.ActualH - PortraitViewport.TopSafeInsetDesign - PortraitViewport.BottomSafeInsetDesign - 180f);
            var panel = UiKit.CreateRoundedPanel("ProgressRewardsPanel", _ctx.ModalLayer, UiTheme.PanelBg, UiTheme.ChampagneGold, 30, 3.2f, raycast: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 8f, 976f, ph);
            UiKit.AddShadow(panel, new Color(0.03f, 0.08f, 0.10f, 0.50f), 0f, -10f);

            // 顶牌 + 关闭钮（标题挂入牌匾内零越界）
            var titleBar = UiKit.CreateSpriteImage("RewTitleBar", prt, "images/ui/rank/rank_scroll_hdr.png", preserveAspect: true);
            var titleBarRt = UiKit.AnchorTop((RectTransform)titleBar.transform, -36f, 456f, 94f);
            var titleTxt = UiKit.CreateText("T", titleBarRt, "冲榜进度奖励", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)titleTxt.transform, 36, 12, 36, 12);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x09161C), 2.4f);

            var closeBtn = UiKit.CreateButton("CloseRewBtn", prt, "×", UiTheme.Hex(0x16333C), UiTheme.PlaqueGoldText, 36, closeSub, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 1. 四榜页签切换条（通天塔 / 主线 / 战力 / 图鉴，每枚 ≥62px 高）
            var pd = PlayerData.Instance;
            RankBoardKind[] allBoards = { RankBoardKind.Tower, RankBoardKind.Stage, RankBoardKind.Power, RankBoardKind.Codex };
            string[] tabLabels = { "通天塔", "主线", "战力", "图鉴" };
            float tabW = 212f;
            float tabGap = 14f;
            float tabsTotalW = allBoards.Length * tabW + (allBoards.Length - 1) * tabGap;
            float tabLeft0 = -tabsTotalW * 0.5f + tabW * 0.5f;

            for (int i = 0; i < allBoards.Length; i++)
            {
                var b = allBoards[i];
                bool on = b == tabBoard;
                var tBtn = UiKit.CreateButton($"RewTab_{i}", prt, tabLabels[i],
                    on ? UiTheme.Gold : UiTheme.Hex(0x1B3942),
                    on ? UiTheme.Hex(0x3D2104) : UiTheme.Hex(0xD8EAE6),
                    30, () =>
                    {
                        if (b == tabBoard) return;
                        AudioManager.PlaySfx("ui_click", 0.75f);
                        ShowProgressRewards(b, preserveScroll: false);
                    }, cornerRadius: 18, addLabelOutline: false);
                var trt = UiKit.AnchorTop((RectTransform)tBtn.transform, 94f, tabW, 62f, tabLeft0 + i * (tabW + tabGap));

                int bCnt = pd.CountClaimableRankMilestones(b);
                if (bCnt > 0)
                {
                    var dot = UiKit.CreateImage("Dot", trt, UiTheme.Hex(0xF04438));
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2f, 32);
                    UiKit.AnchorTopRight((RectTransform)dot.transform, 6f, 6f, 22f, 22f);
                }
            }

            // 2. 当前进度概览暗青卡 + 【一键全领】钮
            int curVal = pd.CurrentRankBoardMetric(tabBoard);
            int readyCnt = pd.CountClaimableRankMilestones(tabBoard);
            var headCard = UiKit.CreateRoundedPanel("RewSummaryCard", prt, UiTheme.ObsidianCard, UiTheme.ChampagneGold, 20, 2.2f);
            var hrt = UiKit.AnchorTop((RectTransform)headCard.transform, 172f, 908f, 118f);

            string headMain = FormatMilestoneHead(tabBoard, curVal);
            string headSub = FormatMilestoneSub(tabBoard);
            var hmTxt = UiKit.CreateText("HeadMain", hrt, headMain, 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hmTxt.transform, 24f, 16f, 620f, 42f);
            var hsTxt = UiKit.CreateText("HeadSub", hrt, headSub, 30, UiTheme.Hex(0xC6E2DE), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hsTxt.transform, 24f, 64f, 646f, 40f);

            if (readyCnt > 0)
            {
                var claimAll = UiKit.CreateWarmGoldCtaButton("ClaimAllRewBtn", hrt, "一键全领", 206f, 68f, () =>
                {
                    var got = pd.ClaimAllRankMilestones(tabBoard);
                    if (!got.Any) return;
                    AudioManager.PlaySfx("ui_click", 0.90f);
                    UiKit.ShowToast($"已领取 {got.ClaimedCount} 档冲榜奖励：{FormatRewardSummary(got)}");
                    _ctx?.Router?.RefreshActiveScene();
                    ReRenderInPlace();
                    ShowProgressRewards(tabBoard, preserveScroll: true);
                });
                UiKit.AnchorTopRight((RectTransform)claimAll.transform, 22f, 25f, 206f, 68f);
            }

            // 3. 里程碑列表（6 档可滚动）
            var listWell = UiKit.CreateRoundedPanel("RewListWell", prt, UiTheme.Hex(0xDFDAC8), UiTheme.PanelBorder, 20, 1.8f);
            var lwRt = (RectTransform)listWell.transform;
            lwRt.anchorMin = Vector2.zero;
            lwRt.anchorMax = Vector2.one;
            lwRt.offsetMin = new Vector2(32f, 30f);
            lwRt.offsetMax = new Vector2(-32f, -308f);

            var view = UiKit.CreateRect("RewScrollView", lwRt);
            UiKit.Stretch(view, 10, 10, 10, 10);
            view.gameObject.AddComponent<RectMask2D>();
            var vHit = UiKit.CreateImage("Hit", view, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.Stretch((RectTransform)vHit.transform);

            var content = UiKit.CreateRect("RewContent", view);
            content.anchorMin = new Vector2(0.5f, 1f);
            content.anchorMax = new Vector2(0.5f, 1f);
            content.pivot = new Vector2(0.5f, 1f);

            var defs = PlayerData.RankMilestonesOf(tabBoard);
            const float rowH = 166f;
            const float rowGap = 12f;
            float totalH = defs.Length * (rowH + rowGap) + 12f;
            content.sizeDelta = new Vector2(886f, totalH);
            content.anchoredPosition = Vector2.zero;

            for (int i = 0; i < defs.Length; i++)
            {
                var def = defs[i];
                bool claimed = pd.IsRankMilestoneClaimed(tabBoard, i);
                bool canClaim = pd.CanClaimRankMilestone(tabBoard, i);

                Color cardBg = canClaim ? UiTheme.Hex(0xFFF3D4) : (claimed ? UiTheme.Hex(0xE8E4D8) : UiTheme.Hex(0xFAF7EE));
                Color cardBd = canClaim ? UiTheme.Gold : UiTheme.PanelBorderSoft;
                var row = UiKit.CreateRoundedPanel($"Milestone_{i}", content, cardBg, cardBd, 18, canClaim ? 2.6f : 1.6f);
                var rrt = (RectTransform)row.transform;
                rrt.anchorMin = new Vector2(0.5f, 1f);
                rrt.anchorMax = new Vector2(0.5f, 1f);
                rrt.pivot = new Vector2(0.5f, 1f);
                rrt.anchoredPosition = new Vector2(0f, -(6f + i * (rowH + rowGap)));
                rrt.sizeDelta = new Vector2(874f, rowH);

                // 左侧标题 + 图形化货币奖励胶囊 + 进度条
                string mTitle = $"{FormatMilestoneTarget(tabBoard, def.Target)} · {def.Name}";
                var mt = UiKit.CreateText("Title", rrt, mTitle, 32, claimed ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)mt.transform, 22f, 12f, 646f, 40f);

                CatchupHubModal.BuildRewardChipsRow(
                    rrt,
                    22f,
                    56f,
                    def.Lingyu,
                    def.Tickets,
                    def.UniversalShards,
                    0,
                    def.Coins,
                    dimmed: claimed,
                    darkSurface: false);

                // 进度条
                float ratio = Mathf.Clamp01(curVal / (float)Mathf.Max(1, def.Target));
                var track = UiKit.CreateRoundedPanel("Track", rrt, UiTheme.TrackBg, Color.clear, 10, 0f);
                var trkRt = UiKit.AnchorTopLeft((RectTransform)track.transform, 22f, 120f, 430f, 20f);
                if (ratio > 0.005f)
                {
                    var fill = UiKit.CreateRoundedPanel("Fill", trkRt, canClaim || claimed ? UiTheme.Gold : UiTheme.TrackFill, Color.clear, 10, 0f);
                    UiKit.AnchorTopLeft((RectTransform)fill.transform, 0f, 0f, Mathf.Max(20f, 430f * ratio), 20f);
                }
                string barNum = tabBoard == RankBoardKind.Power
                    ? $"{RankCloudService.FormatPower(Math.Min(curVal, def.Target))} / {RankCloudService.FormatPower(def.Target)}"
                    : $"{Math.Min(curVal, def.Target)} / {def.Target}";
                var bn = UiKit.CreateText("BarTxt", rrt, barNum, 30, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)bn.transform, 466f, 112f, 214f, 38f);

                // 右侧状态钮
                int capturedIdx = i;
                if (claimed)
                {
                    var doneLbl = UiKit.CreateText("Done", rrt, "✓ 已领取", 31, UiTheme.TextPositive, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTopRight((RectTransform)doneLbl.transform, 20f, 54f, 162f, 54f);
                }
                else if (canClaim)
                {
                    var btn = UiKit.CreateWarmGoldCtaButton($"Claim_{i}", rrt, "领取", 162f, 72f, () =>
                    {
                        var got = pd.ClaimRankMilestone(tabBoard, capturedIdx);
                        if (!got.Any) return;
                        AudioManager.PlaySfx("ui_click", 0.90f);
                        UiKit.ShowToast($"领取成功：{FormatRewardSummary(got)}");
                        _ctx?.Router?.RefreshActiveScene();
                        ReRenderInPlace();
                        ShowProgressRewards(tabBoard, preserveScroll: true);
                    });
                    UiKit.AnchorTopRight((RectTransform)btn.transform, 20f, 46f, 162f, 72f);
                }
                else
                {
                    var lockBtn = UiKit.CreateButton($"Lock_{i}", rrt, "未达成", UiTheme.DisabledBg, UiTheme.TextSub, 30, () =>
                    {
                        UiKit.ShowToast($"达成【{FormatMilestoneTarget(tabBoard, def.Target)}】即可领取");
                    }, cornerRadius: 18, addLabelOutline: false);
                    UiKit.AnchorTopRight((RectTransform)lockBtn.transform, 20f, 48f, 162f, 68f);
                }
            }

            var sr = view.gameObject.AddComponent<ScrollRect>();
            sr.viewport = view;
            sr.content = content;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.scrollSensitivity = 40f;
            if (preserveScroll && _savedRewardScrollY > 0.5f)
            {
                UiKit.RestoreVerticalScrollY(sr, _savedRewardScrollY);
            }
        }

        // ════════════ 通用精细子控件（雕花称号 / 头像青金框 / 点赞玉心章 / 分享） ════════════

        private static void BuildTitleBadge(RectTransform parent, string title, int tier, float cx, float cy, float scale)
        {
            int clampedTier = Mathf.Clamp(tier, 1, 4);
            // 严禁使用 localScale < 1 压缩字号导致低于 26px 护眼红线：直接按目标比例定尺寸，文字始终保持清晰 26px！
            float w = Mathf.Clamp(title.Length * 32f + 88f, 206f, 260f);
            float h = scale < 0.88f ? 48f : 54f;
            var badge = UiKit.CreateSpriteImage("HonorBadge", parent, $"images/ui/rank/rank_badge_{clampedTier}.png", preserveAspect: false, raycast: false, sliced: true);
            var brt = UiKit.AnchorCenter((RectTransform)badge.transform, cx, cy, w, h);

            Color edge = clampedTier == 1 ? UiTheme.Hex(0x4A120C) : (clampedTier == 2 ? UiTheme.Hex(0x2A1044) : (clampedTier == 3 ? UiTheme.Hex(0x0B2B30) : UiTheme.Hex(0x12321E)));
            Color fg = clampedTier == 1 ? UiTheme.Hex(0xFFF2AA) : (clampedTier == 2 ? UiTheme.Hex(0xF5DDFF) : (clampedTier == 3 ? UiTheme.Hex(0xD8FFF8) : UiTheme.Hex(0xE8FFD4)));
            var txt = UiKit.CreateText("Title", brt, title, 30, fg, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 14, 2, 14, 2);
            UiKit.AddOutline(txt, edge, 2.0f);
        }

        private static void BuildOrnateAvatar(RectTransform parent, string petId, string avatarUrl, bool gold, float cx, float cy, float size, int star = 1)
        {
            var wrap = UiKit.CreateRect("AvatarWrap", parent);
            UiKit.AnchorCenter(wrap, cx, cy, size, size);

            var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(wrap, false);
            var maskImg = maskGo.GetComponent<Image>();
            maskImg.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 64);
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            float inset = size * 0.13f;
            UiKit.Stretch((RectTransform)maskGo.transform, inset, inset, inset, inset);

            var bg = UiKit.CreateImage("AvBg", maskGo.transform, UiTheme.Hex(0x16323C));
            UiKit.Stretch((RectTransform)bg.transform);

            var img = UiKit.CreateImage("AvImg", maskGo.transform, Color.white);
            img.sprite = UiSprites.TransparentSprite;
            img.preserveAspect = true;
            UiKit.Stretch((RectTransform)img.transform);

            if (!string.IsNullOrEmpty(petId))
            {
                LoadPetAvatarAsync(img, petId, star);
            }
            else
            {
                var defSp = AssetLoader.LoadSpriteSync("images/ui/avatar/player_default.png");
                if (defSp != null) img.sprite = defSp;
            }
            if (!string.IsNullOrEmpty(avatarUrl))
            {
                AssetLoader.LoadRemoteAvatarAsync(avatarUrl, sp =>
                {
                    if (sp != null && img != null) img.sprite = sp;
                });
            }

            var frame = UiKit.CreateSpriteImage("AvFrame", wrap,
                gold ? "images/ui/rank/rank_av_gold.png" : "images/ui/rank/rank_av_jade.png",
                preserveAspect: true);
            UiKit.Stretch((RectTransform)frame.transform);
        }

        private static void BuildLikeButton(RectTransform parent, BackendMultiRankRow e, float cx, float cy, float iconSize, bool onPodium)
        {
            bool liked = !e.IsSelf && PlayerData.Instance.HasLikedRankTargetToday(e.UserId);
            var wrap = UiKit.CreateRect("LikeWrap", parent);
            UiKit.AnchorCenter(wrap, cx, cy, Mathf.Max(82f, iconSize + 18f), iconSize + 34f);

            var ic = UiKit.CreateSpriteImage("Heart", wrap,
                liked ? "images/ui/rank/rank_like_done.png" : "images/ui/rank/rank_like_btn.png",
                preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 10f, iconSize, iconSize);

            var cnt = UiKit.CreateText("Cnt", wrap, e.Likes.ToString(), 30,
                onPodium ? Color.white : (liked ? UiTheme.Hex(0xB8620A) : UiTheme.Hex(0x4A3A28)),
                TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)cnt.transform, 0f, -(iconSize * 0.44f + 6f), 104f, 36f);
            if (onPodium) UiKit.AddOutline(cnt, UiTheme.Hex(0x281206, 0.94f), 2.0f);

            var hit = UiKit.CreateImage("Hit", wrap, new Color(0f, 0f, 0f, 0.002f), raycast: true);
            UiKit.Stretch((RectTransform)hit.transform);
            if (onPodium)
            {
                var btn = wrap.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                wrap.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() => TriggerLikeEntry(e, null));
            }
            else
            {
                var tap = hit.gameObject.AddComponent<ScrollSafeClickable>();
                tap.PlayClickSfx = false;
                tap.OnClick = () => TriggerLikeEntry(e, null);
            }
        }

        private static void TriggerAssistEntry(BackendMultiRankRow target, bool needAd, Action afterDone)
        {
            if (target == null) return;
            GameCoroutineRunner.Run(AssistEntryRoutine(target, needAd, afterDone));
        }

        private static IEnumerator AssistEntryRoutine(BackendMultiRankRow target, bool needAd, Action afterDone)
        {
            if (needAd)
            {
                var extra = new Dictionary<string, object> { ["target"] = target.UserId ?? "" };
                var adTask = PlatformService.ShowPlacementRewardedAdAsync(CatchupLiveOpsService.AssistAdPlacementId, extra);
                while (!adTask.IsCompleted) yield return null;
                if (!Alive) yield break;
                if (adTask.IsFaulted || !adTask.Result)
                {
                    UiKit.ShowToast("视频未看完，未能解锁额外助战");
                    yield break;
                }
            }

            var task = RankCloudService.Instance.BorrowAssistAsync(target, unlockedViaAd: needAd);
            while (!task.IsCompleted) yield return null;
            if (!Alive) yield break;

            var (status, armed, _) = task.IsFaulted
                ? (RankAssistStatus.InvalidTarget, null, target.AssistCount)
                : task.Result;

            if (status == RankAssistStatus.Ok && armed != null)
            {
                AudioManager.PlayRewardGet();
                var pDef = BalanceDatabase.Instance.GetPet(armed.PetId);
                string pName = pDef != null ? pDef.Name : "灵宠";
                UiKit.ShowToast($"已挂载 {armed.OwnerName} 的 {pName} Lv.{armed.Level}★{armed.Star}，下场战斗自动助战！");
                _ctx?.Router?.RefreshActiveScene();
                afterDone?.Invoke();
                yield break;
            }
            if (status == RankAssistStatus.NoQuotaLeft)
            {
                UiKit.ShowToast("今日仙友助战次数已用完");
                yield break;
            }
            UiKit.ShowToast("助战挂载失败，请稍后重试");
        }

        private static void TriggerLikeEntry(BackendMultiRankRow target, Action afterDone)
        {
            if (target == null) return;
            GameCoroutineRunner.Run(LikeEntryRoutine(target, afterDone));
        }

        private static IEnumerator LikeEntryRoutine(BackendMultiRankRow target, Action afterDone)
        {
            var task = RankCloudService.Instance.LikeEntryAsync(target);
            while (!task.IsCompleted) yield return null;
            if (!Alive) yield break;

            var (status, newLikes, gotReward, lingyu, coins) = task.IsFaulted
                ? (RankLikeStatus.Failed, target.Likes, false, 0, 0)
                : task.Result;

            if (status == RankLikeStatus.SelfNotAllowed)
            {
                AudioManager.PlaySfx("ui_click", 0.65f);
                UiKit.ShowToast($"你已收获 {target.Likes} 次灵师致敬！给其他灵师点赞可领每日福利");
                yield break;
            }
            if (status == RankLikeStatus.AlreadyLiked)
            {
                UiKit.ShowToast("今日已为该灵师点过赞啦");
                yield break;
            }
            if (status != RankLikeStatus.Ok)
            {
                UiKit.ShowToast("点赞失败，请稍后重试");
                yield break;
            }

            AudioManager.PlaySfx("ui_click", 0.92f);
            if (gotReward)
            {
                int used = PlayerData.Instance.DailyRankLikesCount();
                UiKit.ShowToast($"致敬成功！灵玉 +{lingyu} · 灵宠币 +{coins}（今日 {used}/{PlayerData.MaxDailyRankLikes}）");
                _ctx?.Router?.RefreshActiveScene();
            }
            else
            {
                UiKit.ShowToast($"致敬成功！对方人气 +1（总赞 {newLikes}）");
            }

            ReRenderInPlace();
            afterDone?.Invoke();
        }

        private static void ShareCurrentBoard()
        {
            AudioManager.PlaySfx("ui_click", 0.80f);
            int rk = _ctx?.CurrentData != null ? _ctx.CurrentData.Rank : 0;
            string rkTxt = rk > 0 ? $"名列全服第 {rk} 名" : "正在仙灵榜冲榜";
            var pd = PlayerData.Instance;
            string title;
            switch (_activeBoard)
            {
                case RankBoardKind.Stage:
                    string stLbl = pd.MaxClearedStageLabel();
                    title = !string.IsNullOrEmpty(stLbl)
                        ? $"我在《灵宠消消塔》主线榜{rkTxt}（推进至 {stLbl}），敢来挑战吗？"
                        : "我在《灵宠消消塔》勇闯山海灵境，快来一起收服百兽灵宠！";
                    break;
                case RankBoardKind.Power:
                    title = $"我在《灵宠消消塔》战力榜{rkTxt}（总战力 {RankCloudService.FormatPower(pd.CurrentTeamPower())}），快来晒晒你的灵宠阵容！";
                    break;
                case RankBoardKind.Codex:
                    title = $"我在《灵宠消消塔》百兽图鉴榜{rkTxt}（已收集 {pd.CodexCount} 只灵宠），你能集齐多少只？";
                    break;
                default:
                    int floor = RankCloudService.EffectiveTowerRankFloor();
                    title = floor > 0
                        ? $"我在《灵宠消消塔》通天塔榜{rkTxt}（登顶第 {floor} 层），敢来一决高下吗？"
                        : "《灵宠消消塔》通天塔封神榜火热开启，快来登塔留名！";
                    break;
            }
            PlatformService.ShareAppMessage(title, null, $"from=share&source=rank_{RankCloudService.BoardKey(_activeBoard)}");
            UiKit.ShowToast("已唤起好友分享，快去炫耀战绩吧！");
        }

        // ════════════ 辅助工具 ════════════

        private static string ResolvePodiumPetId(BackendMultiRankRow row)
        {
            var db = BalanceDatabase.Instance;
            if (row != null && !string.IsNullOrEmpty(row.LeaderPetId) && db.PetMap.ContainsKey(row.LeaderPetId))
                return row.LeaderPetId;
            if (row?.TeamIds != null)
            {
                for (int i = 0; i < row.TeamIds.Count; i++)
                    if (!string.IsNullOrEmpty(row.TeamIds[i]) && db.PetMap.ContainsKey(row.TeamIds[i]))
                        return row.TeamIds[i];
            }
            return db.Root.Defaults?.Team != null && db.Root.Defaults.Team.Count > 0
                ? db.Root.Defaults.Team[0]
                : "pet_001";
        }

        private static void LoadPetFullArtAsync(Image target, string petId, int star = 1)
        {
            if (target == null || string.IsNullOrEmpty(petId)) return;
            string fullPath = AssetLoader.PetShowcasePath(petId, star, null);
            var sp = AssetLoader.LoadSpriteSync(fullPath);
            if (sp != null)
            {
                target.sprite = sp;
                return;
            }
            AssetLoader.LoadSpriteAsync(fullPath, loaded =>
            {
                if (target == null) return;
                if (loaded != null) target.sprite = loaded;
                else LoadPetAvatarAsync(target, petId, star);
            });
        }

        private static void LoadPetAvatarAsync(Image target, string petId, int star = 1)
        {
            if (target == null || string.IsNullOrEmpty(petId)) return;
            string avPath = AssetLoader.PetAvatarPath(petId, star, null);
            var sp = AssetLoader.LoadSpriteSync(avPath);
            if (sp != null)
            {
                target.sprite = sp;
                return;
            }
            AssetLoader.LoadSpriteAsync(avPath, loaded =>
            {
                if (target != null && loaded != null) target.sprite = loaded;
            });
        }

        private static string TruncateName(string raw, int maxChars)
        {
            string s = string.IsNullOrEmpty(raw) ? "仙灵师" : raw.Trim();
            if (s.Length <= maxChars) return s;
            return s.Substring(0, maxChars) + "…";
        }

        private static string RarityTagOf(int rarity)
        {
            switch (rarity)
            {
                case 4: return "UR";
                case 3: return "SSR";
                case 2: return "SR";
                default: return "R";
            }
        }

        private static string FormatMilestoneHead(RankBoardKind board, int cur)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return $"当前主线通关：{cur} 关";
                case RankBoardKind.Power: return $"当前 5 宠战力：{RankCloudService.FormatPower(cur)}";
                case RankBoardKind.Codex: return $"当前收集图鉴：{cur} 只灵宠";
                default: return $"通天塔最高纪录：第 {cur} 层";
            }
        }

        private static string FormatMilestoneSub(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return "突破主线关口即可领取灵玉、召唤券与灵宠币";
                case RankBoardKind.Power: return "培养升级升星拉升战力，领取海量灵玉与经验";
                case RankBoardKind.Codex: return "收集更多山海灵宠，领取灵玉、召唤券与万能碎片";
                default: return "攀登通天塔新高，解锁阶梯灵玉与召唤券大奖";
            }
        }

        private static string FormatMilestoneTarget(RankBoardKind board, int target)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return $"主线通关 {target} 关";
                case RankBoardKind.Power: return $"战力达 {RankCloudService.FormatPower(target)}";
                case RankBoardKind.Codex: return $"图鉴收集 {target} 只";
                default: return $"登顶通天塔 {target} 层";
            }
        }

        private static string FormatRewardSummary(RankRewardBundle b)
        {
            var parts = new List<string>(4);
            if (b.Lingyu > 0) parts.Add($"灵玉+{b.Lingyu}");
            if (b.Tickets > 0) parts.Add($"召唤券+{b.Tickets}");
            if (b.UniversalShards > 0) parts.Add($"万能碎片+{b.UniversalShards}");
            if (b.ImprintEssence > 0) parts.Add($"化境玄晶+{b.ImprintEssence}");
            if (b.Exp > 0) parts.Add($"经验+{b.Exp}");
            if (b.Coins > 0) parts.Add($"灵宠币+{b.Coins}");
            return string.Join(" ", parts);
        }

        // ════════════ 每周公平杯赛（Weekly Fair Ranking Cup & Permanent Crown Modal） ════════════

        public static void ShowWeeklyCupModal()
        {
            if (!Alive || _ctx.ModalLayer == null) return;
            AudioManager.PlayUiClick();
            UiKit.ClearChildren(_ctx.ModalLayer);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var cup = WeeklyCupService.GetCurrentCup();
            int bestScore = pd.WeeklyCupBestScore();
            int claimedMask = pd.WeeklyCupClaimedMask();
            int totalCrowns = pd.WeeklyCupTotalCrowns;

            var mask = UiKit.CreateImage("CupMask", _ctx.ModalLayer, UiTheme.Hex(0x050E14, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<Button>().onClick.AddListener(() => UiKit.ClearChildren(_ctx.ModalLayer));

            var panel = UiKit.CreateRoundedPanel("WeeklyCupModal", _ctx.ModalLayer, UiTheme.Hex(0x0C1F2A, 0.98f), UiTheme.ChampagneGold, 28, 3f);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 0f, 940f, 1280f);

            var title = UiKit.CreateText("Title", prt, $"★ {cup.Title} ★", 44, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, true);
            UiKit.AnchorTop((RectTransform)title.transform, 28f, 860f, 58f);

            var modePill = UiKit.CreatePill("ModePill", prt,
                cup.IsFixedTeam ? UiTheme.Hex(0x164E40, 0.96f) : UiTheme.Hex(0x52266C, 0.96f),
                cup.IsFixedTeam ? UiTheme.Hex(0x70F0C8) : UiTheme.Hex(0xE8A0FF),
                2.0f);
            var mprt = UiKit.AnchorTop((RectTransform)modePill.transform, 94f, 640f, 48f);
            var mpTxt = UiKit.CreateText("MT", mprt, cup.Subtitle, 30, UiTheme.Hex(0xFFF9EC), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)mpTxt.transform, 12, 0, 12, 0);

            var ruleTxt = UiKit.CreateText("Rule", prt, cup.RuleHighlight, 30, UiTheme.Hex(0xD6EAE6), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTop((RectTransform)ruleTxt.transform, 154f, 860f, 76f);

            // 固定阵容展示 / 本周战绩总览卡片
            float yCursor = 240f;
            if (cup.IsFixedTeam && cup.FixedTeamIds != null)
            {
                var teamCard = UiKit.CreateRoundedPanel("FixedTeamBox", prt, UiTheme.Hex(0x08161E, 0.95f), UiTheme.Hex(0x64C8B4, 0.65f), 20, 1.8f);
                var tcRt = UiKit.AnchorTop((RectTransform)teamCard.transform, yCursor, 876f, 168f);
                var tcLbl = UiKit.CreateText("L", tcRt, "本期统一满配五神阵（Lv.50 ★4 · 零门槛完全公平）", 30, UiTheme.Hex(0x98F2D6), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)tcLbl.transform, 10f, 840f, 40f);

                int cnt = Math.Min(5, cup.FixedTeamIds.Length);
                float avSz = 98f;
                float avGap = 24f;
                float totalW = cnt * avSz + (cnt - 1) * avGap;
                float startX = (876f - totalW) * 0.5f;
                for (int i = 0; i < cnt; i++)
                {
                    var av = UiKit.CreateSpriteImage($"FixedAv_{i}", tcRt, AssetLoader.PetAvatarPath(cup.FixedTeamIds[i], cup.FixedPetStar), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)av.transform, startX + i * (avSz + avGap), 56f, avSz, avSz);
                }
                yCursor += 186f;
            }

            // 本周最高分 & 永久王冠卡
            var statCard = UiKit.CreateRoundedPanel("MyCupStat", prt, UiTheme.Hex(0x132630, 0.96f), UiTheme.ChampagneGold, 20, 2.0f);
            var stRt = UiKit.AnchorTop((RectTransform)statCard.transform, yCursor, 876f, 128f);
            string scoreStr = bestScore > 0 ? $"本周最高分：{bestScore:N0}" : "本周暂未出战 · 首战即冲榜！";
            var scT = UiKit.CreateText("Sc", stRt, scoreStr, 36, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)scT.transform, 24f, 16f, 580f, 48f);
            var crT = UiKit.CreateText("Cr", stRt, $"永久王冠 ×{totalCrowns}", 34, UiTheme.Hex(0xFFE466), TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)crT.transform, 24f, 18f, 250f, 46f);
            var formulaT = UiKit.CreateText("Fm", stRt, "计分规则：平均连击 + 极速通关 + 封顶单回爆发 + 十字/九宫/横排技巧分", 30, UiTheme.Hex(0xB8D8D4), TextAnchor.MiddleLeft, false, false);
            UiKit.AnchorBottomLeft((RectTransform)formulaT.transform, 24f, 14f, 828f, 42f);
            yCursor += 146f;

            // 4 档位奖励阶梯（青铜 / 白银 / 黄金 / 王冠认证）
            for (int i = 0; i < WeeklyCupService.Tiers.Length; i++)
            {
                var tier = WeeklyCupService.Tiers[i];
                bool claimed = (claimedMask & (1 << tier.TierIndex)) != 0;
                var row = UiKit.CreateRoundedPanel($"CupTier_{i}", prt,
                    claimed ? UiTheme.Hex(0x12322A, 0.94f) : UiTheme.Hex(0x09161E, 0.94f),
                    tier.GrantsCrown ? UiTheme.Hex(0xFFE066, 0.92f) : (claimed ? UiTheme.Hex(0x64E8B8, 0.72f) : UiTheme.Hex(0x466876, 0.65f)),
                    16, 1.8f);
                var rrt = UiKit.AnchorTop((RectTransform)row.transform, yCursor + i * 98f, 876f, 86f);

                int cupEss = EndgameImprintService.ComputeWeeklyCupTierEssence(tier.TierIndex);
                string rwd = tier.RewardTickets > 0
                    ? $"灵玉+{tier.RewardLingyu} · 券+{tier.RewardTickets} · 玄晶+{cupEss}" + (tier.GrantsCrown ? " · 王冠+1" : "")
                    : $"灵玉+{tier.RewardLingyu} · 化境玄晶+{cupEss}";
                var tName = UiKit.CreateText("TN", rrt, $"{tier.Name}（{tier.MinScore:N0}分）", 31,
                    tier.GrantsCrown ? UiTheme.Hex(0xFFE878) : UiTheme.Hex(0xFFF6E0), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)tName.transform, 20f, 8f, 460f, 38f);
                var tRwd = UiKit.CreateText("TR", rrt, rwd, 30, UiTheme.Hex(0xB6E4DC), TextAnchor.MiddleLeft, false, false);
                UiKit.AnchorBottomLeft((RectTransform)tRwd.transform, 20f, 8f, 640f, 36f);

                var stTxt = UiKit.CreateText("ST", rrt, claimed ? "已达成" : "未达成", 30,
                    claimed ? UiTheme.Hex(0x78F4C4) : UiTheme.Hex(0x9AB4BC), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)stTxt.transform, 22f, 22f, 160f, 42f);
            }

            // 底部开战 CTA + 关闭钮
            var goBtn = UiKit.CreateActionButton("StartWeeklyCupBtn", prt, "零体力开战 · 冲击王冠", null, 580f, 96f, "gold", () =>
            {
                AudioManager.PlayUiClick();
                var stage = WeeklyCupService.BuildAndRegisterCupStage(cup, pd.ClearedChapterCount, db);
                var router = _ctx.Router;
                UiKit.ClearChildren(_ctx.ModalLayer);
                router?.OpenBattle(new BattleLaunchContext { Mode = "weeklyCup", StageId = stage.Id });
            }, fontSize: 36);
            UiKit.AnchorBottom((RectTransform)goBtn.transform, 118f, 580f, 96f);

            var closeBtn = UiKit.CreateButton("CloseCupBtn", prt, "关闭", UiTheme.Hex(0x1E3642), UiTheme.Hex(0xE8F6F2), 34, () =>
            {
                AudioManager.PlayUiClick();
                UiKit.ClearChildren(_ctx.ModalLayer);
            }, cornerRadius: 20);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 24f, 320f, 70f);
        }
    }
}
