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
    /// 旗舰全宽对称「珍宝阁」v2.15（对标业界顶级仙侠/卡牌商店标准）：
    /// - 取消偏右的侧边栏，全面升级为底部全宽四栏底栏（与仙灵荣光榜视觉体系 100% 统一），让所有页签居中对称且霓裳立绘真正独占屏幕绝对 C 位！
    /// - 全部 CTA 按钮统一采用四色同轮廓琉璃雕金胶囊（金/翠/蓝视频/深岩）+ 专属立体播放徽章图标，零混排、零错位；
    /// - 碎片坊市全面升级为与十连抽卡 100% 统一的宝石光束四阶品质大卡（UR 耀金 / SSR 紫霞 / SR 蔚蓝 / R 翠玉）；
    /// - 极简扫读文案（3 秒聚焦核心奖励与折扣）+ 真实秒级实时倒计时 + 全部活跃限时活动可随时重开。
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
        private IAppRouter _router;
        private string _tab = "deals"; // deals | skin | shard | honor
        private Action _onBack;
        private int _selectedSkinIdx;
        private bool _showOriginalCompare;
        private bool _adBusy;
        private RectTransform _popupLayer;
        private RectTransform _fxPreviewLayer;
        private ScrollRect _activeScroll;
        private Text _topCoinValTxt;
        private ShardMarketLiveRefs _shardLive;

        private sealed class ShardCardLiveRef
        {
            public string PetId;
            public int Cost;
            public Text ProgTxt;
            public Button BuyBtn;
        }

        private sealed class ShardMarketLiveRefs
        {
            public Text UniversalSubTxt;
            public Button UniversalBtn;
            public int UniversalCost;
            public Button QuickRecBtn;
            public int QuickRecCost;
            public readonly List<ShardCardLiveRef> Cards = new List<ShardCardLiveRef>(48);
        }

        private const float PadX = 32f;
        private const float ContentW = PortraitViewport.DesignW - PadX * 2f; // 1016px 绝对居中！
        private const float DockH = 138f;

        private sealed class BoutiqueFloatAnim : MonoBehaviour
        {
            public RectTransform PetRt;
            public RectTransform HaloRt;
            public float BaseY;
            private float _t;

            private void Update()
            {
                _t += Time.unscaledDeltaTime;
                if (PetRt != null)
                {
                    float bob = Mathf.Sin(_t * 1.9f) * 9f;
                    var p = PetRt.anchoredPosition;
                    PetRt.anchoredPosition = new Vector2(p.x, BaseY + bob);
                    float breath = 1f + Mathf.Sin(_t * 1.9f - 0.6f) * 0.014f;
                    PetRt.localScale = new Vector3(breath, 2f - breath, 1f);
                }
                if (HaloRt != null)
                {
                    float pulse = 1f + Mathf.Sin(_t * 1.4f) * 0.05f;
                    HaloRt.localScale = new Vector3(pulse, pulse, 1f);
                }
            }
        }

        public void Init(IAppRouter router, string initialTab = "deals", Action onBack = null)
        {
            _router = router;
            _tab = NormalizeTab(initialTab);
            _onBack = onBack;
            _showOriginalCompare = false;
            BuildScene(preserveScroll: false);
        }

        public void Refresh() => BuildScene(preserveScroll: true);

        private static string NormalizeTab(string tab)
        {
            if (tab == "deals" || tab == "bundle" || tab == "gift") return "deals";
            if (tab == "honor" || tab == "tower") return "honor";
            if (tab == "skin" || tab == "lingyu") return "skin";
            if (tab == "shard") return "shard";
            return "deals";
        }

        private void BuildScene(bool preserveScroll = true)
        {
            float? restoreScrollY = preserveScroll ? UiKit.CaptureScrollY(_activeScroll) : null;
            _activeScroll = null;
            _topCoinValTxt = null;
            _shardLive = null;

            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            // 1. 全屏主题背景层（霓裳页随选中皮肤实时切换 4 大仙境全屏大舞台！）
            string bgPath = "subpackages/pkg-scene/images/bg/scene_shop.jpg";
            if (_tab == "skin" && db.Root.PetSkins != null && db.Root.PetSkins.Count > 0)
            {
                _selectedSkinIdx = Mathf.Clamp(_selectedSkinIdx, 0, db.Root.PetSkins.Count - 1);
                var selMeta = ShopLiveOpsService.ResolveSkinMeta(db.Root.PetSkins[_selectedSkinIdx]);
                bgPath = $"images/ui/shop/shop_stage_{selMeta.ThemeKey}.jpg";
            }
            UiKit.CreateCoverBackground("Bg", root, bgPath);

            if (_tab != "skin")
            {
                var mood = UiKit.CreateImage("ShopMoodVeil", root, UiTheme.Hex(0x07151D, 0.44f));
                UiKit.Stretch((RectTransform)mood.transform);
            }
            else
            {
                // 霓裳页仅在底部 440px 柔和压暗衬托选品与按钮，把上方 65% 空间完整交还居中大主角！
                var botFade = UiKit.CreateImage("BoutiqueBotScrim", root, UiTheme.Hex(0x071018, 0.72f));
                UiKit.AnchorBottom((RectTransform)botFade.transform, 0f, PortraitViewport.DesignW, 470f + DockH + botSafe);
            }

            // 2. 顶部柔和幕布 + 绝对居中名匾 + 右上货币胶囊
            float headerY = topSafe + 60f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x07141C, 0.60f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 108f);

            string titleStr = _tab == "skin" ? "霓裳华阁" : (_tab == "honor" ? "通天宝库" : (_tab == "deals" ? "珍宝特惠" : "碎片坊市"));
            var plaque = UiKit.CreateNamePlaque("ShopTitle", root, titleStr, plate: "scene", width: 360f, height: 88f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 44f, 360f, 88f, 0f);

            BuildTopCoinPill(root, headerY, pd);

            float contentTop = headerY + 60f;
            float contentBot = DockH + botSafe + 14f;

            // 3. 全宽对称主内容区（x=32..1048，绝对居中！）
            if (_tab == "deals") BuildDealsShowcase(root, contentTop, contentBot, pd, db, restoreScrollY);
            else if (_tab == "skin") BuildSkinBoutique(root, contentTop, contentBot, pd, db);
            else if (_tab == "honor") BuildHonorVault(root, contentTop, contentBot, pd, db, restoreScrollY);
            else BuildShardMarket(root, contentTop, contentBot, pd, db, restoreScrollY);

            // 4. 底部全宽统一底栏（左返回 + 4 等宽页签，零占左右宽度！）
            BuildBottomDock(root, botSafe, pd);

            // 5. 特效预演层 + 里程碑/信息弹窗层
            _fxPreviewLayer = UiKit.CreateRect("BoutiqueFxLayer", root);
            UiKit.Stretch(_fxPreviewLayer);

            _popupLayer = UiKit.CreateRect("ShopPopup", root);
            UiKit.Stretch(_popupLayer);
            _popupLayer.gameObject.SetActive(false);
        }

        private void BuildTopCoinPill(RectTransform root, float centerY, PlayerData pd)
        {
            string iconPath = _tab == "honor"
                ? "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png"
                : ((_tab == "skin" || _tab == "deals") ? "images/ui/icon/currency_lingyu.png" : "images/ui/icon/currency_coin.png");
            string valStr = _tab == "honor"
                ? pd.Raw.Tower.Coins.ToString()
                : ((_tab == "skin" || _tab == "deals") ? ChromeWidgets.FormatNum(pd.Lingyu) : ChromeWidgets.FormatNum(pd.Coins));
            string srcKey = _tab == "honor" ? "tower" : ((_tab == "skin" || _tab == "deals") ? "lingyu" : "coin");

            const float pillH = 62f;
            float pillW = Mathf.Clamp(valStr.Length * 24f + 136f, 208f, 260f);

            var pill = UiKit.CreateSpriteImage("CoinPill", root, "subpackages/pkg-shop/images/ui/shop/shop_coin_pill.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorTopRight((RectTransform)pill.transform, 24f, centerY - pillH * 0.5f, pillW, pillH);

            var ic = UiKit.CreateSpriteImage("Ic", prt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, (pillH - 42f) * 0.5f, 42f, 42f);

            var txt = UiKit.CreateText("Val", prt, valStr, 31, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 58f, 4f, 14f, 4f);
            _topCoinValTxt = txt;

            var b = pill.gameObject.AddComponent<Button>();
            b.targetGraphic = pill;
            b.transition = Selectable.Transition.None;
            pill.gameObject.AddComponent<PressScaleFeedback>();
            b.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                _router.OpenOverlay(OverlayKind.CurrencySource, srcKey);
            });
        }

        private void BuildBottomDock(RectTransform root, float botSafe, PlayerData pd)
        {
            float totalH = DockH + botSafe;
            var dock = UiKit.CreateImage("ShopBottomDock", root, UiTheme.Hex(0x091A20, 0.97f), raycast: true);
            var drt = UiKit.AnchorBottom((RectTransform)dock.transform, 0f, PortraitViewport.DesignW, totalH);

            var topLine = UiKit.CreateImage("DockGoldTrim", drt, UiTheme.Hex(0xD8AE5A, 0.85f));
            UiKit.AnchorTop((RectTransform)topLine.transform, 0f, PortraitViewport.DesignW, 2.6f);

            // 左下独立返回钮（与 RankHallView 100% 同款手感）
            var backBg = UiKit.CreateRoundedPanel("BackBtn", drt, UiTheme.Hex(0x132E36, 0.96f), UiTheme.Hex(0xD8AE5A, 0.88f), 22, 2.2f);
            backBg.raycastTarget = true;
            var brt = UiKit.AnchorTopLeft((RectTransform)backBg.transform, 24f, 18f, 92f, 92f);
            var backArrow = UiKit.CreateText("Arrow", brt, "←", 42, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)backArrow.transform, 0f, 0f, 0f, 4f);
            var backBtn = backBg.gameObject.AddComponent<Button>();
            backBtn.targetGraphic = backBg;
            backBtn.transition = Selectable.Transition.None;
            backBg.gameObject.AddComponent<PressScaleFeedback>();
            backBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                if (_onBack != null) _onBack();
                else _router.OpenHome();
            });

            // 右侧 4 等宽页签（特惠 / 霓裳 / 碎片 / 宝库）
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            bool dealsDot = !ops.DailyFreeClaimed || ShopLiveOpsService.IsNewbieTier2Ready(pd)
                || ShopLiveOpsService.GetActiveReopenableOffers(pd, ShopLiveOpsService.NowMs()).Count > 0;
            bool skinDot = ShopLiveOpsService.CountClaimableSkinMilestones(pd) > 0;

            var tabs = new (string id, string label, string icon, bool badge)[]
            {
                ("deals", "特惠", "subpackages/pkg-scene/images/ui/icon/quest_chest.png", dealsDot),
                ("skin",  "霓裳", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_lingyu.png", skinDot),
                ("shard", "碎片", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_shard.png", false),
                ("honor", "宝库", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_honor.png", false),
            };

            const float tabsLeft = 136f;
            const float tabGap = 14f;
            float tabW = (PortraitViewport.DesignW - tabsLeft - 24f - tabGap * 3f) / 4f; // ~219.5px
            for (int i = 0; i < tabs.Length; i++)
            {
                var t = tabs[i];
                bool sel = _tab == t.id;
                float tx = tabsLeft + i * (tabW + tabGap);

                var slot = UiKit.CreateRoundedPanel($"ShopTab_{t.id}", drt,
                    sel ? UiTheme.Hex(0x164E4A, 0.98f) : UiTheme.Hex(0x0E242C, 0.80f),
                    sel ? UiTheme.Gold : UiTheme.Hex(0x2F545E, 0.62f),
                    20, sel ? 2.8f : 1.4f);
                slot.raycastTarget = true;
                var trt = UiKit.AnchorTopLeft((RectTransform)slot.transform, tx, 14f, tabW, 110f);

                var ic = UiKit.CreateSpriteImage("Icon", trt, t.icon, preserveAspect: true);
                if (!sel) ic.color = new Color(0.84f, 0.90f, 0.88f, 0.85f);
                UiKit.AnchorTop((RectTransform)ic.transform, 8f, 58f, 58f);

                var lbl = UiKit.CreateText("Lbl", trt, t.label, 31,
                    sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xB8D2CE), TextAnchor.MiddleCenter, sel, !sel);
                UiKit.AnchorBottom((RectTransform)lbl.transform, 6f, tabW - 8f, 36f);

                if (t.badge)
                {
                    var dot = UiKit.CreateImage("Badge", trt, UiTheme.Hex(0xF04438));
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.0f, 28);
                    UiKit.AnchorTopRight((RectTransform)dot.transform, 10f, 8f, 20f, 20f);
                }

                string capId = t.id;
                var btn = slot.gameObject.AddComponent<Button>();
                btn.targetGraphic = slot;
                btn.transition = Selectable.Transition.None;
                slot.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_tab == capId) return;
                    AudioManager.PlayUiTab();
                    _tab = capId;
                    _showOriginalCompare = false;
                    BuildScene(preserveScroll: false);
                });
            }
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 1: 「特惠」全宽像素对齐多风格精选橱窗（极简扫读 + 实时倒计时 + 全部限时礼可重开）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildDealsShowcase(RectTransform root, float top, float bot, PlayerData pd, BalanceDatabase db, float? restoreScrollY = null)
        {
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "DealsScroll",
                root,
                left: PadX,
                bottom: bot,
                right: PadX,
                top: top,
                spacing: 22f,
                padding: new RectOffset(0, 0, 6, 28));
            _activeScroll = sr;

            long nowMs = ShopLiveOpsService.NowMs();
            var activeOffers = ShopLiveOpsService.GetActiveReopenableOffers(pd, nowMs);

            // ── 1. 主打焦点大横幅（若新人初遇礼活跃展示赤焰朱金，否则展示玄墨破境典藏） ──
            LiveOfferKind primaryKind = activeOffers.Count > 0 ? activeOffers[0] : LiveOfferKind.MilestoneVault;
            BuildHeroOfferBanner(contentRt, primaryKind, pd);

            // 若同时存在其它可重开的限时活动（如玩家关过破局礼/破境礼），渲染极简重开条确保永不遗漏！
            for (int i = 1; i < activeOffers.Count; i++)
            {
                BuildReopenOfferStrip(contentRt, activeOffers[i], pd);
            }

            // ── 2. 每日三礼（1016px 三等分，同高同框同轮廓按钮，附真实零点刷新倒计时！） ──
            var dailyHdrRow = CreateHeaderRowWithCountdown("DailyHdrRow", contentRt, "◆  每日三色补给", "距刷新 ", () => ShopLiveOpsService.DailyResetRemainingMs());
            _ = dailyHdrRow;

            const float dailyH = 446f;
            var dailyRow = CreateHorizontalRow("DailyBundlesRow", contentRt, dailyH, 19f);
            float col3W = (ContentW - 38f) / 3f; // 326px exact

            // Card 1: 云霞青瓷 · 每日免费
            BuildDailyCard(dailyRow, "DailyFreeBox", "jade", "new", "每日免费",
                "云霞仙露", "images/ui/icon/currency_stamina.png", "币×300\n体力×20",
                ops.DailyFreeClaimed ? "今日已领" : "免费领取", null,
                ops.DailyFreeClaimed ? "slate" : "jade", !ops.DailyFreeClaimed, col3W, dailyH, () =>
                {
                    var r = ShopLiveOpsService.ClaimDailyFreeBundle(pd);
                    if (!r.Ok) { UiKit.ShowToast("今日仙露已领取"); return; }
                    AnalyticsService.Instance.TrackOfferAction("daily_free", "claim", "free", 0);
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast("获得灵宠币 +300 · 体力 +20");
                    BuildScene();
                });

            // Card 2: 月华银霜 · 看广告双倍袋（统一胶囊 + 专属立体播放徽章！）
            int adLeft = Math.Max(0, ShopLiveOpsService.DailyAdBundleLimit - ops.DailyAdBundleCount);
            BuildDailyCard(dailyRow, "DailyAdBox", "moon", "value", $"余 {adLeft}/{ShopLiveOpsService.DailyAdBundleLimit}",
                "月华双倍", "images/ui/icon/currency_lingyu.png", "玉×40 · 碎×10\n体力×30",
                adLeft > 0 ? "看广告领" : "今日已满", adLeft > 0 ? "images/ui/shop/shop_icon_play.png" : null,
                adLeft > 0 ? "ad" : "slate", adLeft > 0, col3W, dailyH, () =>
                {
                    if (adLeft <= 0 || _adBusy) return;
                    _adBusy = true;
                    GameCoroutineRunner.Run(WatchAdRoutine("shop_daily_bundle", null, () =>
                    {
                        _adBusy = false;
                        var r = ShopLiveOpsService.ClaimDailyAdBundle(pd);
                        if (!r.Ok) return;
                        AnalyticsService.Instance.TrackOfferAction("daily_ad_bundle", "watch_ad", "ad", 0);
                        AudioManager.PlaySfx("shop_purchase", 0.88f);
                        UiKit.ShowToast("获得灵玉 +40 · 万能碎片 +10 · 体力 +30");
                        BuildScene();
                    }, () => _adBusy = false));
                });

            // Card 3: 赤焰朱金 · 4 折特惠盒
            BuildDailyCard(dailyRow, "DailyDealBox", "crimson", "hot", "限时 4折",
                "赤焰成长", "images/ui/icon/action_recruit.png", "券×1 · 碎×12\n灵宠经验",
                ops.DailyDealClaimed ? "今日已购" : "120", ops.DailyDealClaimed ? null : "images/ui/icon/currency_lingyu.png",
                ops.DailyDealClaimed ? "slate" : "gold", !ops.DailyDealClaimed, col3W, dailyH, () =>
                {
                    if (ops.DailyDealClaimed) { UiKit.ShowToast("今日特惠盒已购"); return; }
                    var r = ShopLiveOpsService.BuyDailyDealBundle(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足"); return; }
                    AnalyticsService.Instance.TrackOfferAction("daily_deal", "buy_lingyu", "lingyu", 120);
                    AudioManager.PlaySfx("shop_purchase", 0.88f);
                    UiKit.ShowToast("获得召唤券 +1 · 万能碎片 +12 · 经验 +2500");
                    BuildScene();
                });

            // ── 3. 每周限购典藏双盒（1016px 二等分，零 3 行折断，全统一按钮） ──
            var wkHdr = UiKit.CreateText("WeeklyHdr", contentRt, "◆  每周限购典藏", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.SetLayoutHeight(wkHdr, 42f);
            UiKit.AddOutline(wkHdr, UiTheme.Hex(0x09161C), 1.8f);

            const float wkH = 306f;
            var wkRow = CreateHorizontalRow("WeeklyBundlesRow", contentRt, wkH, 20f);
            float col2W = (ContentW - 20f) * 0.5f; // 498px exact

            BuildWeeklyCard(wkRow, "WeeklyTenBox", "inkgold", "limit", "周限1次 · 7折",
                "玄墨召唤锦囊", "images/ui/icon/action_recruit.png",
                "券×5 · 碎片×20 · 币×1500",
                ops.WeeklyTenPullClaimed ? "本周已购" : "680", ops.WeeklyTenPullClaimed ? null : "images/ui/icon/currency_lingyu.png",
                ops.WeeklyTenPullClaimed ? "slate" : "gold", !ops.WeeklyTenPullClaimed, col2W, wkH, () =>
                {
                    if (ops.WeeklyTenPullClaimed) { UiKit.ShowToast("本周限购已用完"); return; }
                    var r = ShopLiveOpsService.BuyWeeklyTenPullBundle(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足"); return; }
                    AnalyticsService.Instance.TrackOfferAction("weekly_ten", "buy_lingyu", "lingyu", 680);
                    AudioManager.PlaySfx("shop_purchase", 0.90f);
                    UiKit.ShowToast("获得召唤券 ×5 · 灵宠币 +1500 · 万能碎片 +20");
                    BuildScene();
                });

            var (_, _, recEl, _) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string elCn = BalanceDatabase.ElementNames.TryGetValue(recEl, out var cn) ? cn : "金";
            int boxLeft = Math.Max(0, ShopLiveOpsService.WeeklyElementBoxLimit - ops.WeeklyElementBoxCount);
            BuildWeeklyCard(wkRow, "WeeklyCounterBox", "moon", "value", $"余{boxLeft}/2 · 克制6折",
                $"{elCn}系破局箱", AssetLoader.OrbImagePath(recEl),
                $"{elCn}系碎片×20 · 经验×2000",
                boxLeft > 0 ? "240" : "本周已满", boxLeft > 0 ? "images/ui/icon/currency_lingyu.png" : null,
                boxLeft > 0 ? "gold" : "slate", boxLeft > 0, col2W, wkH, () =>
                {
                    if (boxLeft <= 0) { UiKit.ShowToast("本周购买次数已满"); return; }
                    var r = ShopLiveOpsService.BuyWeeklyElementBox(pd, recEl);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足"); return; }
                    AnalyticsService.Instance.TrackOfferAction("weekly_counter_box", "buy_lingyu", "lingyu", 240);
                    AudioManager.PlaySfx("shop_purchase", 0.90f);
                    string petNm = !string.IsNullOrEmpty(r.PetShardPetId) ? (db.GetPet(r.PetShardPetId)?.Name ?? elCn + "系灵宠") : "万能碎片";
                    UiKit.ShowToast($"获得 {petNm}碎片 +20 · 经验 +2000！");
                    BuildScene();
                });

            UiKit.FinalizeScrollLayout(sr, snapToTop: !restoreScrollY.HasValue, restoreContentY: restoreScrollY);
        }

        private void BuildHeroOfferBanner(RectTransform contentRt, LiveOfferKind kind, PlayerData pd)
        {
            bool isNewbie = kind == LiveOfferKind.NewbieSkin;
            bool isStuck = kind == LiveOfferKind.StuckCounter;
            string theme = isNewbie ? "crimson" : (isStuck ? "moon" : "inkgold");
            string modalArg = isNewbie ? "newbie" : (isStuck ? "stuck" : "vault");
            string tagKind = isNewbie ? "hot" : (isStuck ? "value" : "limit");
            string tagTxt = isNewbie ? "新人 3.6折" : (isStuck ? "克制 4折" : "典藏 5折");
            string title = isNewbie ? "初遇仙礼 · 灵宠换新装" : (isStuck ? "五行破局锦囊" : "破境典藏至尊礼");
            string artPath = isNewbie ? "subpackages/pkg-shop/images/ui/shop/skin_pet_001_body.png"
                : (isStuck ? "subpackages/pkg-shop/images/ui/shop/skin_pet_003_body.png" : "subpackages/pkg-scene/images/ui/icon/quest_chest.png");
            string priceNote = isNewbie ? "180 灵玉 / 看广告免费领"
                : (isStuck ? "120 灵玉 / 1次广告领" : "280 灵玉 / 看广告领");

            const float h = 344f;
            var card = UiKit.CreateSpriteImage("HeroBundleBanner", contentRt,
                $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(card, h);
            var hrt = (RectTransform)card.transform;

            // 左侧正方形等比裁切舞台窗（四边 18px 严密对齐内框线！）
            const float pad = 18f;
            const float stW = 288f;
            const float stH = h - pad * 2f; // 308px
            var stageClip = UiKit.CreateRect("HeroStageClip", hrt);
            UiKit.AnchorTopLeft(stageClip, pad, pad, stW, stH);
            stageClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("StageBg", stageClip, $"images/ui/shop/shop_stage_{theme}.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -24f, stW, stW * (1920f / 1080f));
            var stRim = UiKit.CreateRoundedPanel("StageRim", stageClip, Color.clear, UiTheme.Hex(0xF0C264, 0.72f), 16, 2.0f);
            UiKit.Stretch((RectTransform)stRim.transform);

            var halo = UiKit.CreateImage("Halo", stageClip, new Color(1f, 0.84f, 0.44f, 0.36f));
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, -4f, 260f, 220f);

            var heroPet = UiKit.CreateSpriteImage("HeroArt", stageClip, artPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)heroPet.transform, 0f, -8f, 238f, 238f);
            BuildValueTag(stageClip, tagKind, tagTxt, 10f, 10f, 188f, 46f, fontSize: 30);

            // 右侧主栏（x = 324 .. 998，宽 674px，三行精确网格齐平！）
            const float rx = pad + stW + 18f; // 324
            const float rw = ContentW - rx - pad; // 674

            // 行 1：大标题 + 右齐实时倒计时胶囊
            var ht = UiKit.CreateText("HeroTitle", hrt, title, 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)ht.transform, rx, 20f, 416f, 46f);
            UiKit.AddOutline(ht, UiTheme.Hex(0x140608), 2.2f);

            var cdPill = UiKit.CreatePill("HeroCdPill", hrt, UiTheme.Hex(0x0C0A10, 0.84f), UiTheme.Hex(0xF0C264, 0.85f), 1.8f);
            var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, pad, 22f, 248f, 44f);
            var cdTxt = UiKit.CreateText("Cd", cdrt, "限时特惠", 30, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform);
            if (isNewbie)
            {
                UiKit.AttachCountdown(cdTxt, () => ShopLiveOpsService.NewbieOfferRemainingMs(pd, ShopLiveOpsService.NowMs()), prefix: "余 ", endText: "已结束");
            }
            else if (!isStuck)
            {
                UiKit.AttachCountdown(cdTxt, () => ShopLiveOpsService.VaultOfferRemainingMs(pd, ShopLiveOpsService.NowMs()), prefix: "余 ", endText: "已结束");
            }

            // 行 2：3 枚等宽齐平图标奖励卡（3*214 + 2*16 = 674px 严丝合缝！）
            var heroItems = isNewbie
                ? new (string ic, string txt)[]
                {
                    ("subpackages/pkg-shop/images/ui/shop/skin_pet_001_portrait.png", "限定皮肤×1"),
                    ("images/ui/icon/currency_shard.png", "专属碎片×15"),
                    ("images/ui/icon/currency_coin.png", "灵宠币×800"),
                }
                : (isStuck
                    ? new (string ic, string txt)[]
                    {
                        ("images/ui/icon/currency_shard.png", "克制碎片×20"),
                        ("images/ui/icon/currency_exp.png", "经验×3000"),
                        ("images/ui/icon/currency_stamina.png", "体力×30"),
                    }
                    : new (string ic, string txt)[]
                    {
                        ("images/ui/icon/currency_shard.png", "万能碎片×20"),
                        ("images/ui/icon/action_recruit.png", "召唤券×3"),
                        ("images/ui/icon/currency_coin.png", "灵宠币×1500"),
                    });
            const float chipGap = 16f;
            float chipW = (rw - chipGap * 2f) / 3f; // 214px
            for (int k = 0; k < heroItems.Length; k++)
            {
                var chip = UiKit.CreateRoundedPanel($"Item_{k}", hrt, UiTheme.Hex(0x0B151D, 0.72f), UiTheme.Hex(0xD8AE5A, 0.68f), 14, 1.5f);
                var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, rx + k * (chipW + chipGap), 80f, chipW, 146f);
                var ic = UiKit.CreateSpriteImage("Ic", crt, heroItems[k].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 14f, 76f, 76f);
                var lb = UiKit.CreateText("Lb", crt, heroItems[k].txt, 30, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lb.transform, 10f, chipW - 8f, 38f);
            }

            // 行 3：左价值短标 + 右统一琉璃金按钮（底边距统一 20px！）
            var anc = UiKit.CreateText("Anchor", hrt, priceNote, 30, UiTheme.Hex(0xFFE7A2), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)anc.transform, rx, 20f, 356f, 70f);

            var heroCta = UiKit.CreateShopPillButton("HeroBundleCta", hrt, "立即开启", "gold", 306f, 70f, () =>
            {
                _router.OpenOverlay(OverlayKind.LiveOffer, modalArg);
            }, fontSize: 32);
            UiKit.AnchorBottomRight((RectTransform)heroCta.transform, pad, 20f, 306f, 70f);
        }

        private void BuildReopenOfferStrip(RectTransform contentRt, LiveOfferKind kind, PlayerData pd)
        {
            string theme = kind == LiveOfferKind.StuckCounter ? "moon" : "inkgold";
            string title = kind == LiveOfferKind.StuckCounter ? "五行破局锦囊 · 克制补强 4 折" : "破境典藏至尊礼 · 限时 5 折";
            string arg = kind == LiveOfferKind.StuckCounter ? "stuck" : "vault";
            string icPath = kind == LiveOfferKind.StuckCounter ? "images/ui/icon/currency_shard.png" : "subpackages/pkg-scene/images/ui/icon/quest_chest.png";

            var bar = UiKit.CreateSpriteImage($"Reopen_{arg}", contentRt,
                $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(bar, 114f);
            var rt = (RectTransform)bar.transform;

            var ic = UiKit.CreateSpriteImage("Ic", rt, icPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 20f, 22f, 70f, 70f);

            var t = UiKit.CreateText("T", rt, title, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 102f, 18f, 640f, 40f);

            var sub = UiKit.CreateText("Cd", rt, "随时可再次开启", 30, UiTheme.Hex(0xBCE8F6), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)sub.transform, 102f, 16f, 640f, 36f);
            if (kind == LiveOfferKind.MilestoneVault)
            {
                UiKit.AttachCountdown(sub, () => ShopLiveOpsService.VaultOfferRemainingMs(pd, ShopLiveOpsService.NowMs()), prefix: "限时剩余 ", endText: "已结束");
            }

            var btn = UiKit.CreateShopPillButton($"ReopenBtn_{arg}", rt, "查看礼包", "gold", 224f, 66f, () =>
            {
                _router.OpenOverlay(OverlayKind.LiveOffer, arg);
            }, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)btn.transform, 20f, 24f, 224f, 66f);
        }

        private void BuildDailyCard(
            RectTransform row, string goName, string theme, string tagKind, string tagText,
            string title, string iconPath, string specLine, string ctaLabel, string ctaIcon,
            string btnVariant, bool enabled, float width, float height, Action onClick)
        {
            var card = UiKit.CreateSpriteImage(goName, row, $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.flexibleWidth = 1f;
            le.preferredHeight = height;
            var crt = (RectTransform)card.transform;

            // 严密内缩 14px，绝不越界骑框
            BuildValueTag(crt, tagKind, tagText, 14f, 14f, 184f, 46f, fontSize: 30);

            var halo = UiKit.CreateImage("Halo", crt, new Color(1f, 0.90f, 0.62f, 0.30f));
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)halo.transform, 50f, 150f, 150f);

            var ic = UiKit.CreateSpriteImage("Ic", crt, iconPath, preserveAspect: true);
            UiKit.AnchorTop((RectTransform)ic.transform, 66f, 112f, 112f);

            var t = UiKit.CreateText("Title", crt, title, 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)t.transform, 186f, width - 20f, 44f);
            UiKit.AddOutline(t, UiTheme.Hex(0x0B1016), 1.8f);

            var d = UiKit.CreateText("Desc", crt, specLine, 30, UiTheme.Hex(0xE8F2EE), TextAnchor.UpperCenter, false, true);
            UiKit.AnchorTop((RectTransform)d.transform, 240f, width - 16f, 88f);

            var btn = UiKit.CreateShopPillButton("Btn", crt, ctaLabel, btnVariant, width - 32f, 68f, onClick,
                iconPath: ctaIcon, fontSize: 30, enabled: enabled);
            UiKit.AnchorBottom((RectTransform)btn.transform, 20f, width - 32f, 68f);
        }

        private void BuildWeeklyCard(
            RectTransform row, string goName, string theme, string tagKind, string tagText,
            string title, string iconPath, string specLine, string ctaLabel, string ctaIcon,
            string btnVariant, bool enabled, float width, float height, Action onClick)
        {
            var card = UiKit.CreateSpriteImage(goName, row, $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.flexibleWidth = 1f;
            le.preferredHeight = height;
            var crt = (RectTransform)card.transform;

            BuildValueTag(crt, tagKind, tagText, 16f, 14f, 250f, 46f, fontSize: 30);

            var ic = UiKit.CreateSpriteImage("Ic", crt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 20f, 68f, 108f, 108f);

            var t = UiKit.CreateText("Title", crt, title, 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 140f, 70f, width - 154f, 44f);
            UiKit.AddOutline(t, UiTheme.Hex(0x0B1016), 1.8f);

            var d = UiKit.CreateText("Desc", crt, specLine, 30, UiTheme.Hex(0xE6EFEA), TextAnchor.UpperLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)d.transform, 140f, 122f, width - 154f, 84f);

            var btn = UiKit.CreateShopPillButton("Btn", crt, ctaLabel, btnVariant, width - 32f, 68f, onClick,
                iconPath: ctaIcon, fontSize: 31, enabled: enabled);
            UiKit.AnchorBottom((RectTransform)btn.transform, 18f, width - 32f, 68f);
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 2: 「霓裳」全屏绝对 C 位换装华阁（宠物霸屏居中 + 极简双属性胶囊 + 一键试穿）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildSkinBoutique(RectTransform root, float top, float bot, PlayerData pd, BalanceDatabase db)
        {
            var skins = db.Root.PetSkins;
            if (skins == null || skins.Count == 0) return;

            _selectedSkinIdx = Mathf.Clamp(_selectedSkinIdx, 0, skins.Count - 1);
            var sk = skins[_selectedSkinIdx];
            var meta = ShopLiveOpsService.ResolveSkinMeta(sk);
            var pet = db.GetPet(sk.PetId);
            bool owned = pd.IsSkinOwned(sk.Id);
            bool equipped = pd.EquippedSkinOf(sk.PetId) == sk.Id;
            bool isTrialing = ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, sk.PetId);
            bool canTrial = ShopLiveOpsService.CanStartFreeTrial(pd, sk.Id);
            int adCost = Math.Max(1, db.Root.Defaults.SkinAdCost);
            int adWatched = pd.SkinAdWatchedCount(sk.Id);

            // 全宽绝对对称容器（x=32..1048，中心点严密对齐屏幕中轴 x=540！）
            var container = UiKit.CreateRect("SkinBoutiqueRoot", root);
            container.anchorMin = Vector2.zero;
            container.anchorMax = Vector2.one;
            container.offsetMin = new Vector2(PadX, bot);
            container.offsetMax = new Vector2(-PadX, -top);

            // ── 1. 顶栏两侧轻量悬浮工具胶囊（绝不压挡中央大主角！） ──
            var colBonus = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw, db);
            int claimableMs = ShopLiveOpsService.CountClaimableSkinMilestones(pd);
            var colBtn = UiKit.CreateShopPillButton("SkinCodexBtn", container,
                claimableMs > 0 ? $"领图鉴奖 ({colBonus.OwnedCount}/{colBonus.TotalCount})" : $"图鉴 {colBonus.OwnedCount}/{colBonus.TotalCount}",
                claimableMs > 0 ? "gold" : "slate", 268f, 60f, () => ShowSkinMilestonePopup(pd), fontSize: 30);
            UiKit.AnchorTopLeft((RectTransform)colBtn.transform, 0f, 8f, 268f, 60f);

            var cmpBtn = UiKit.CreateShopPillButton("CompareOrigBtn", container,
                _showOriginalCompare ? "看霓裳" : "对比原貌", "slate", 174f, 60f, () =>
                {
                    _showOriginalCompare = !_showOriginalCompare;
                    BuildScene();
                }, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)cmpBtn.transform, 186f, 8f, 174f, 60f);

            var fxBtn = UiKit.CreateShopPillButton("PreviewFxBtn", container,
                "特效预览", "gold", 174f, 60f, () =>
                {
                    PlayBoutiqueSkillPreview(sk, meta);
                }, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)fxBtn.transform, 0f, 8f, 174f, 60f);

            // ── 2. 屏幕绝对中心超大主角舞台（占据全屏视觉黄金中心！） ──
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float availH = actualH - top - bot;
            // 下半极简操控区：皮肤名与双胶囊(116) + 5 选品条(152) + CTA(78) + 间距(46) = 392px！
            // 其余全部高度归中央大宠物舞台！
            float lowerBandH = 396f;
            float stageH = Mathf.Max(520f, availH - lowerBandH - 56f);

            var stageBox = UiKit.CreateRect("BoutiqueStage", container);
            UiKit.AnchorTop(stageBox, 64f, ContentW, stageH);

            // 纯净无圆框体积漫射背光 + 地台无环流光池 + 脚底真实接地接触影（让灵宠自然屹立于手绘仙侠殿宇地面，彻底摒弃同心圆靶环！）
            Color haloCol = meta.Theme == SkinThemeKind.Crimson ? new Color(1f, 0.68f, 0.32f, 0.38f)
                : (meta.Theme == SkinThemeKind.Moon ? new Color(0.56f, 0.88f, 1f, 0.38f)
                : (meta.Theme == SkinThemeKind.Jade ? new Color(0.56f, 0.96f, 0.82f, 0.38f) : new Color(1f, 0.86f, 0.44f, 0.40f)));
            var halo = UiKit.CreateImage("StageHalo", stageBox, haloCol);
            halo.sprite = UiSprites.SoftRadialAura();
            var haloRt = UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 24f, 680f, 480f);

            var floorPool = UiKit.CreateImage("StageFloorPool", stageBox, new Color(haloCol.r, haloCol.g, haloCol.b, 0.30f));
            floorPool.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorBottom((RectTransform)floorPool.transform, 38f, 460f, 64f);

            var shadow = UiKit.CreateImage("HeroShadow", stageBox, new Color(0.03f, 0.02f, 0.04f, 0.58f));
            shadow.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorBottom((RectTransform)shadow.transform, 48f, 292f, 44f);

            string artPath = _showOriginalCompare
                ? AssetLoader.PetShowcasePath(sk.PetId, pd.IsOwned(sk.PetId) ? pd.PetStar(sk.PetId) : 1, null)
                : (!string.IsNullOrEmpty(sk.BodyPath) ? sk.BodyPath : sk.PortraitPath);
            float heroSz = Mathf.Clamp(stageH - 64f, 440f, 580f);
            var hero = UiKit.CreateSpriteImage("BoutiqueHero", stageBox, artPath, preserveAspect: true);
            var heroRt = UiKit.AnchorBottom((RectTransform)hero.transform, 58f, heroSz, heroSz);

            var anim = stageBox.gameObject.AddComponent<BoutiqueFloatAnim>();
            anim.PetRt = heroRt;
            anim.HaloRt = haloRt;
            anim.BaseY = 58f;

            // ── 3. 居中极简主角铭牌 + 双高对比属性胶囊（彻底告别 2 段小作文！） ──
            var infoBand = UiKit.CreateRect("SkinInfoBand", container);
            UiKit.AnchorBottom(infoBand, 274f, ContentW, 120f);

            var skName = UiKit.CreateText("SkinName", infoBand, $"{sk.Name}  ·  {pet?.Name ?? ""}", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)skName.transform, 0f, ContentW, 50f);
            UiKit.AddOutline(skName, UiTheme.Hex(0x09131A, 0.96f), 2.8f);

            // 双胶囊居中并排（每枚 <= 10 字，1 秒读完！）
            var p1 = UiKit.CreatePill("GlobalPill", infoBand,
                owned ? UiTheme.Hex(0x135444, 0.94f) : UiTheme.Hex(0x2A1A10, 0.92f),
                owned ? UiTheme.Hex(0x6CE8C0) : UiTheme.Hex(0xF4C866), 2.0f);
            var p1rt = UiKit.AnchorBottom((RectTransform)p1.transform, 8f, 416f, 48f, -218f);
            var p1t = UiKit.CreateText("T", p1rt, owned ? "✓ 全队攻血 +1.5%" : "拥有全队攻血 +1.5%", 30,
                owned ? UiTheme.Hex(0xB8FFE6) : UiTheme.Hex(0xFFE9A8), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)p1t.transform);

            var p2 = UiKit.CreatePill("PerkPill", infoBand, UiTheme.Hex(0x281220, 0.92f), UiTheme.Hex(0xF6C46A), 2.0f);
            var p2rt = UiKit.AnchorBottom((RectTransform)p2.transform, 8f, 416f, 48f, +218f);
            var p2t = UiKit.CreateText("T", p2rt, $"穿戴：{meta.PerkCompactTag} · 特效", 30, UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)p2t.transform);

            // ── 4. 5 套限定皮肤全宽对称横向切换条（1016px = 5×190 + 4×16.5） ──
            var strip = UiKit.CreateRect("SkinStrip", container);
            UiKit.AnchorBottom(strip, 100f, ContentW, 162f);
            float itemGap = 16f;
            float itemW = (ContentW - itemGap * (skins.Count - 1)) / skins.Count;
            for (int i = 0; i < skins.Count; i++)
            {
                var item = skins[i];
                var im = ShopLiveOpsService.ResolveSkinMeta(item);
                bool sel = i == _selectedSkinIdx;
                bool itOwned = pd.IsSkinOwned(item.Id);
                bool itEq = pd.EquippedSkinOf(item.PetId) == item.Id;
                bool itTrial = ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, item.PetId);

                var slotBg = UiKit.CreateSpriteImage($"SkinCell_{i}", strip,
                    $"images/ui/shop/shop_frame_{im.ThemeKey}.png", preserveAspect: false, raycast: true, sliced: true);
                float sx = i * (itemW + itemGap);
                var srt = UiKit.AnchorBottomLeft((RectTransform)slotBg.transform, sx, sel ? 6f : 0f, itemW, sel ? 156f : 146f);

                if (sel)
                {
                    var selRim = UiKit.CreateRoundedPanel("SelRim", srt, Color.clear, UiTheme.Hex(0xFFE884), 22, 3.6f);
                    UiKit.Stretch((RectTransform)selRim.transform, 1, 1, 1, 1);
                }

                var av = UiKit.CreateSpriteImage("Av", srt, !string.IsNullOrEmpty(item.PortraitPath) ? item.PortraitPath : item.BodyPath, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)av.transform, 12f, 92f, 92f);

                var nm = UiKit.CreateText("Nm", srt, item.Name, 30, sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xDCEAE8), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)nm.transform, 8f, itemW - 6f, 36f);

                if (itEq || itOwned || itTrial)
                {
                    string stTxt = itEq ? "穿戴" : (itTrial ? "试穿" : "已藏");
                    Color stCol = itEq ? UiTheme.Hex(0x1C8A68) : (itTrial ? UiTheme.Hex(0xC87818) : UiTheme.Hex(0x285A76));
                    var stPill = UiKit.CreatePill("St", srt, stCol, UiTheme.Hex(0xFFF0B8), 1.4f);
                    var sprt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 6f, 6f, 76f, 32f);
                    var sl = UiKit.CreateText("L", sprt, stTxt, 30, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)sl.transform);
                }

                int capIdx = i;
                var btn = slotBg.gameObject.AddComponent<Button>();
                btn.targetGraphic = slotBg;
                btn.transition = Selectable.Transition.None;
                slotBg.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_selectedSkinIdx == capIdx) return;
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    _selectedSkinIdx = capIdx;
                    _showOriginalCompare = false;
                    BuildScene();
                });
            }

            // ── 5. 底部统一琉璃胶囊操作栏（全 1016px 像素对齐！） ──
            var actBar = UiKit.CreateRect("SkinActionBar", container);
            UiKit.AnchorBottom(actBar, 4f, ContentW, 78f);

            if (owned)
            {
                if (equipped)
                {
                    var goBattle = UiKit.CreateShopPillButton("WearActiveBtn", actBar, "✓ 已穿戴 · 前往实战体验", "jade", 716f, 74f, () =>
                    {
                        _router.OpenHome();
                    }, fontSize: 32);
                    UiKit.AnchorBottomLeft((RectTransform)goBattle.transform, 0f, 2f, 716f, 74f);

                    var unequip = UiKit.CreateShopPillButton("UnequipBtn", actBar, "卸下外观", "slate", 280f, 74f, () =>
                    {
                        pd.EquipSkin(sk.PetId, null);
                        AnalyticsService.Instance.TrackSkinEquip(sk.Id, sk.PetId, false);
                        UiKit.ShowToast("已恢复原貌（图鉴全局加成依然生效）");
                        BuildScene();
                    }, fontSize: 30);
                    UiKit.AnchorBottomRight((RectTransform)unequip.transform, 0f, 2f, 280f, 74f);
                }
                else
                {
                    var wearBtn = UiKit.CreateShopPillButton("EquipSkinBtn", actBar, "立即穿戴 · 激活局内特效", "gold", ContentW, 74f, () =>
                    {
                        pd.EquipSkin(sk.PetId, sk.Id);
                        AnalyticsService.Instance.TrackSkinEquip(sk.Id, sk.PetId, true);
                        AudioManager.PlaySfx("shop_purchase", 0.85f);
                        UiKit.ShowToast($"已换上【{sk.Name}】，进战斗即可见专属特效！");
                        BuildScene();
                    }, fontSize: 32);
                    UiKit.AnchorBottom((RectTransform)wearBtn.transform, 2f, ContentW, 74f);
                }
            }
            else
            {
                bool newbieDiscount = ShopLiveOpsService.IsNewbieOfferActive(pd, ShopLiveOpsService.NowMs()) && !ShopLiveOpsService.EnsureShopOps(pd.Raw).NewbieOfferClaimed;
                int effPrice = newbieDiscount ? ShopLiveOpsService.Config.NewbieSkinPriceLingyu : sk.PriceLingyu;

                string trialLbl = isTrialing ? "试穿中 · 去战斗" : (canTrial ? "免费试穿1局" : "已试穿");
                var trialBtn = UiKit.CreateShopPillButton("SkinTrialBtn", actBar, trialLbl,
                    (isTrialing || canTrial) ? "jade" : "slate", 296f, 76f, () =>
                    {
                        if (isTrialing) { _router.OpenHome(); return; }
                        if (!canTrial) { UiKit.ShowToast("每套皮肤可免费试穿 1 局，已体验过啦"); return; }
                        if (ShopLiveOpsService.StartFreeTrial(pd, sk.Id))
                        {
                            AnalyticsService.Instance.TrackSkinEvent(sk.Id, "trial_start", sk.PetId);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"已开启【{sk.Name}】免费试穿 1 局！");
                            BuildScene();
                        }
                    }, fontSize: 30, enabled: (isTrialing || canTrial));
                UiKit.AnchorBottomLeft((RectTransform)trialBtn.transform, 0f, 2f, 296f, 76f);

                string buyLbl = newbieDiscount ? $"{effPrice} (3.6折)" : $"{effPrice}";
                var buyBtn = UiKit.CreateShopPillButton("SkinBuyLingyuBtn", actBar, buyLbl, "gold", 344f, 76f, () =>
                {
                    if (newbieDiscount)
                    {
                        var r = ShopLiveOpsService.ClaimNewbieSkinOffer(pd, sk.Id, viaAd: false);
                        if (!r.Ok)
                        {
                            AudioManager.PlayErrorDenied();
                            UiKit.ShowToast(r.FailReason == "poor" ? $"灵玉不足（需 {effPrice}）" : "兑换失败");
                            return;
                        }
                        AnalyticsService.Instance.TrackSkinBuy(sk.Id, effPrice, "newbie_lingyu", sk.PetId);
                        AudioManager.PlaySfx("shop_purchase", 0.92f);
                        UiKit.ShowToast($"恭喜收藏【{sk.Name}】+ 附赠碎片×15 & 币×2000！");
                        BuildScene();
                        return;
                    }
                    string res = pd.BuySkinWithLingyu(sk.Id);
                    if (res == "ok")
                    {
                        AnalyticsService.Instance.TrackSkinBuy(sk.Id, sk.PriceLingyu, "lingyu", sk.PetId);
                        AudioManager.PlaySfx("shop_purchase", 0.90f);
                        UiKit.ShowToast($"收藏【{sk.Name}】成功，全队攻血 +1.5%！");
                        BuildScene();
                    }
                    else if (res == "poor") { AudioManager.PlayErrorDenied(); UiKit.ShowToast($"灵玉不足（需 {sk.PriceLingyu}）"); }
                    else { AudioManager.PlayErrorDenied(); UiKit.ShowToast("请先获得对应灵宠"); }
                }, iconPath: "images/ui/icon/currency_lingyu.png", fontSize: 30);
                UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 308f, 2f, 344f, 76f);

                var adBtn = UiKit.CreateShopPillButton("SkinBuyAdBtn", actBar, $"看广告领 {adWatched}/{adCost}", "ad", 352f, 76f, () =>
                {
                    if (_adBusy) return;
                    _adBusy = true;
                    GameCoroutineRunner.Run(WatchAdRoutine("skin_unlock", new Dictionary<string, object> { ["skin_id"] = sk.Id }, () =>
                    {
                        _adBusy = false;
                        string r = pd.NoteSkinAdWatch(sk.Id);
                        if (r == "unlocked")
                        {
                            AnalyticsService.Instance.TrackSkinBuy(sk.Id, adCost, "ad", sk.PetId);
                            AudioManager.PlaySfx("shop_purchase", 0.92f);
                            UiKit.ShowToast($"解锁【{sk.Name}】成功，全队攻血 +1.5%！");
                        }
                        else if (r == "progress")
                        {
                            int curW = pd.SkinAdWatchedCount(sk.Id);
                            UiKit.ShowToast($"进度 {curW}/{adCost}，再看 {Math.Max(1, adCost - curW)} 次即免费领！");
                        }
                        BuildScene();
                    }, () => _adBusy = false));
                }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 30);
                UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 2f, 352f, 76f);
            }
        }

        private void ShowSkinMilestonePopup(PlayerData pd)
        {
            if (_popupLayer == null) return;
            UiKit.ClearChildren(_popupLayer);
            _popupLayer.gameObject.SetActive(true);

            var mask = UiKit.CreateImage("Mask", _popupLayer, UiTheme.DarkOverlay, raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            var mb = mask.gameObject.AddComponent<Button>();
            mb.transition = Selectable.Transition.None;
            mb.onClick.AddListener(() => _popupLayer.gameObject.SetActive(false));

            var col = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw);
            var card = UiKit.CreateSpriteImage("MilestoneModal", _popupLayer, "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: true, sliced: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 920f, 720f);

            var hdr = UiKit.CreateSpriteImage("Hdr", crt, "images/ui/shop/shop_hdr_inkgold.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 520f, 108f);
            var ht = UiKit.CreateText("T", hrt, "霓裳图鉴里程碑", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)ht.transform, 0f, 4f, 360f, 48f);

            var summary = UiKit.CreateText("Sum", crt, $"已收藏 {col.OwnedCount}/{col.TotalCount} 套  ·  全队攻血 +{col.AtkPct * 100:0.#}%",
                31, UiTheme.Hex(0x9EF6D6), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)summary.transform, 84f, 840f, 40f);

            for (int m = 0; m < ShopLiveOpsService.SkinMilestones.Length; m++)
            {
                var ms = ShopLiveOpsService.SkinMilestones[m];
                bool claimed = ShopLiveOpsService.IsSkinMilestoneClaimed(pd, m);
                bool ready = ShopLiveOpsService.CanClaimSkinMilestone(pd, m);
                var row = UiTooltipKit.CreateSubCard($"MsRow_{m}", crt, TooltipTheme.Obsidian,
                    leftAccentColor: ready ? UiTheme.Gold : (claimed ? UiTheme.Hex(0x6AF0C6) : UiTheme.Hex(0x6A8694)));
                var rrt = UiKit.AnchorTop((RectTransform)row.transform, 148f + m * 154f, 856f, 136f);

                var mt = UiKit.CreateText("T", rrt, $"集齐 {ms.RequiredCount} 套 · {ms.Title}", 33, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
                UiKit.AnchorTopLeft((RectTransform)mt.transform, 30f, 18f, 554f, 40f);
                var md = UiKit.CreateText("D", rrt, ms.BonusLabel, 30, UiTheme.Hex(0xDCEAE8), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorBottomLeft((RectTransform)md.transform, 30f, 20f, 554f, 40f);

                int capM = m;
                string btnTxt = claimed ? "已领取" : (ready ? "立即领取" : $"进度 {col.OwnedCount}/{ms.RequiredCount}");
                var b = UiKit.CreateShopPillButton($"MsBtn_{m}", rrt, btnTxt,
                    ready ? "gold" : (claimed ? "jade" : "slate"), 226f, 68f, () =>
                    {
                        if (!ready) { UiKit.ShowToast(claimed ? "该档位已领取" : $"还差 {Math.Max(1, ms.RequiredCount - col.OwnedCount)} 套皮肤"); return; }
                        var got = ShopLiveOpsService.ClaimSkinMilestone(pd, capM);
                        if (got.Ok)
                        {
                            AudioManager.PlaySfx("shop_purchase", 0.92f);
                            UiKit.ShowToast($"解锁【{ms.Title}】：{ms.BonusLabel}");
                            _popupLayer.gameObject.SetActive(false);
                            BuildScene();
                        }
                    }, fontSize: 30, enabled: ready);
                UiKit.AnchorTopRight((RectTransform)b.transform, 22f, 34f, 226f, 68f);
            }

            var closeBtn = UiKit.CreateShopPillButton("CloseMs", crt, "知道了", "jade", 280f, 64f,
                () => _popupLayer.gameObject.SetActive(false), fontSize: 30);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 28f, 280f, 64f);
        }

        private void PlayBoutiqueSkillPreview(PetSkinDef sk, SkinVisualMeta meta)
        {
            if (_fxPreviewLayer == null) return;
            AudioManager.PlaySfx("skill_cast", 0.88f);
            UiKit.ClearChildren(_fxPreviewLayer);

            Color flashCol = meta.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0xFF5630, 0.30f)
                : (meta.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x66C8FF, 0.30f)
                : (meta.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x52F0C2, 0.30f) : UiTheme.Hex(0xFFD658, 0.32f)));

            var flash = UiKit.CreateImage("FxFlash", _fxPreviewLayer, flashCol);
            UiKit.Stretch((RectTransform)flash.transform);

            var banner = UiKit.CreateSpriteImage("FxBanner", _fxPreviewLayer, $"images/ui/shop/shop_hdr_{meta.ThemeKey}.png", preserveAspect: true);
            var brt = UiKit.AnchorCenter((RectTransform)banner.transform, 0f, 180f, 600f, 124f);
            var bt = UiKit.CreateText("Txt", brt, $"{sk.Name} · {meta.PerkName}", 36, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)bt.transform, 0f, 4f, 440f, 48f);
            UiKit.AddOutline(bt, UiTheme.Hex(0x0B0810), 2.4f);

            GameCoroutineRunner.Run(FadeOutPreviewRoutine(_fxPreviewLayer));
        }

        private static IEnumerator FadeOutPreviewRoutine(RectTransform layer)
        {
            yield return new WaitForSecondsRealtime(1.25f);
            if (layer != null) UiKit.ClearChildren(layer);
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 3: 「碎片」宝石光束四阶品质大卡（与十连抽卡 100% 同源品质识别 + 3 列全宽对称）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildShardMarket(RectTransform root, float top, float bot, PlayerData pd, BalanceDatabase db, float? restoreScrollY = null)
        {
            var shop = db.Root.Economy.Shop;
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "ShardScroll",
                root,
                left: PadX,
                bottom: bot,
                right: PadX,
                top: top,
                spacing: 18f,
                padding: new RectOffset(0, 0, 6, 28));
            _activeScroll = sr;
            _shardLive = new ShardMarketLiveRefs { UniversalCost = shop.UniversalPackCost };

            // 1. 顶部智能克制 1 行推荐条
            var (stageLbl, enemyEl, counterEl, recPets) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string enemyCn = BalanceDatabase.ElementNames.TryGetValue(enemyEl, out var ec) ? ec : "木";
            string counterCn = BalanceDatabase.ElementNames.TryGetValue(counterEl, out var cc) ? cc : "金";
            var recBanner = UiKit.CreateSpriteImage("CounterRecBanner", contentRt, "images/ui/shop/shop_frame_moon.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(recBanner, 152f);
            var rbrt = (RectTransform)recBanner.transform;

            var elOrb = UiKit.CreateSpriteImage("ElOrb", rbrt, AssetLoader.OrbImagePath(counterEl), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)elOrb.transform, 18f, 36f, 78f, 78f);

            var rTitle = UiKit.CreateText("RecT", rbrt, $"推关克制推荐 · {stageLbl}", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)rTitle.transform, 108f, 20f, 650f, 44f);

            string recNames = recPets.Count > 0 ? $"优先培养「{recPets[0].Name}」" : $"编入【{counterCn}系】灵宠";
            var rSub = UiKit.CreateText("RecS", rbrt, $"【{counterCn}系】克【{enemyCn}】+50% · {recNames}", 30, UiTheme.Hex(0xC6E6FF), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)rSub.transform, 108f, 20f, 656f, 68f);

            if (recPets.Count > 0)
            {
                var topRec = recPets[0];
                int recCost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(topRec.Rarity.ToString(), out int rc) ? rc : 600;
                var qBtn = UiKit.CreateShopPillButton("QuickRecBuy", rbrt, $"补强 ×{shop.PackSize}", "gold", 224f, 70f, () =>
                {
                    if (!pd.BuyPetShardPack(topRec.Id)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵宠币不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.86f);
                    UiKit.ShowToast($"{topRec.Name} +{shop.PackSize} 碎片！");
                    RefreshShardMarketInPlace(pd);
                }, fontSize: 30, enabled: pd.Coins >= recCost);
                UiKit.AnchorTopRight((RectTransform)qBtn.transform, 18f, 40f, 224f, 70f);
                _shardLive.QuickRecBtn = qBtn;
                _shardLive.QuickRecCost = recCost;
            }

            // 2. 万能碎片条（玄墨鎏金）
            var uniCard = UiKit.CreateSpriteImage("UniversalCard", contentRt, "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(uniCard, 114f);
            var urt = (RectTransform)uniCard.transform;

            var bagIc = UiKit.CreateSpriteImage("Bag", urt, "images/ui/icon/currency_shard.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)bagIc.transform, 20f, 22f, 70f, 70f);

            var uTitle = UiKit.CreateText("Title", urt, $"通用万能碎片 ×{shop.UniversalPackSize}", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)uTitle.transform, 108f, 18f, 630f, 38f);
            var uSub = UiKit.CreateText("Sub", urt, $"持有 {pd.UniversalShards} · 任意稀有度升星通用", 30, UiTheme.Hex(0xE8DEC4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)uSub.transform, 108f, 18f, 630f, 36f);
            _shardLive.UniversalSubTxt = uSub;

            var uBtn = UiKit.CreateShopPillButton("BuyUniversalBtn", urt, $"{shop.UniversalPackCost}",
                pd.Coins >= shop.UniversalPackCost ? "gold" : "slate", 232f, 66f, () =>
                {
                    if (!pd.BuyUniversalShardPack()) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵宠币不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast($"获得通用碎片 +{shop.UniversalPackSize}");
                    RefreshShardMarketInPlace(pd);
                }, iconPath: "images/ui/icon/currency_coin.png", fontSize: 31, enabled: pd.Coins >= shop.UniversalPackCost);
            UiKit.AnchorTopRight((RectTransform)uBtn.transform, 20f, 24f, 232f, 66f);
            _shardLive.UniversalBtn = uBtn;

            // 3. 3 列宝石光束四阶品质碎片卡（1016px = 3×324 + 2×22，高 446px）
            var sorted = new List<PetDef>();
            var ownedIds = pd.OwnedPetIds;
            for (int i = 0; i < ownedIds.Count; i++)
            {
                var p = db.GetPet(ownedIds[i]);
                if (p != null) sorted.Add(p);
            }
            sorted.Sort((a, b) =>
            {
                bool aRec = a.Element == counterEl;
                bool bRec = b.Element == counterEl;
                if (aRec != bRec) return aRec ? -1 : 1;
                if (b.Rarity != a.Rarity) return b.Rarity.CompareTo(a.Rarity);
                return pd.PetLevel(b.Id).CompareTo(pd.PetLevel(a.Id));
            });

            const float cardGap = 22f;
            float cardW = (ContentW - cardGap * 2f) / 3f; // 324px exact
            const float cardH = 446f;
            const float headerBlockH = 6f + 152f + 18f + 114f + 18f;
            float targetY = restoreScrollY ?? 0f;

            for (int i = 0; i < sorted.Count; i += 3)
            {
                int rowIdx = i / 3;
                var row = new GameObject($"ShardRow_{rowIdx}", typeof(RectTransform), typeof(LayoutElement));
                row.transform.SetParent(contentRt, false);
                var rle = row.GetComponent<LayoutElement>();
                rle.preferredHeight = cardH;
                rle.minHeight = cardH;
                var rrt = (RectTransform)row.transform;

                float rowTop = headerBlockH + rowIdx * (cardH + 18f);
                float rowBot = rowTop + cardH;
                bool rowImmediate = rowBot >= targetY - 240f && rowTop <= targetY + 1850f;

                for (int k = 0; k < 3 && i + k < sorted.Count; k++)
                {
                    int cardIdx = i + k;
                    BuildRadiantShardCard(rrt, sr, sorted[cardIdx], k * (cardW + cardGap), cardW, cardH,
                        sorted[cardIdx].Element == counterEl, rowImmediate || cardIdx < 9, pd, db);
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: !restoreScrollY.HasValue, restoreContentY: restoreScrollY);
        }

        /// <summary>碎片坊市零销毁原位刷新：连续点选任意下方灵宠碎片购买时零跳顶、零重建卡顿、零立绘闪烁。</summary>
        private void RefreshShardMarketInPlace(PlayerData pd)
        {
            if (pd == null) return;
            if (_topCoinValTxt != null)
            {
                _topCoinValTxt.text = ChromeWidgets.FormatNum(pd.Coins);
            }
            if (_shardLive == null) return;
            if (_shardLive.UniversalSubTxt != null)
            {
                _shardLive.UniversalSubTxt.text = $"持有 {pd.UniversalShards} · 任意稀有度升星通用";
            }
            if (_shardLive.UniversalBtn != null)
            {
                UiKit.UpdateShopPillButtonVisual(_shardLive.UniversalBtn, "gold", pd.Coins >= _shardLive.UniversalCost);
            }
            if (_shardLive.QuickRecBtn != null)
            {
                UiKit.UpdateShopPillButtonVisual(_shardLive.QuickRecBtn, "gold", pd.Coins >= _shardLive.QuickRecCost);
            }
            for (int i = 0; i < _shardLive.Cards.Count; i++)
            {
                var c = _shardLive.Cards[i];
                if (c == null) continue;
                if (c.ProgTxt != null)
                {
                    int shards = pd.PetShards(c.PetId);
                    var need = pd.StarUpCost(c.PetId);
                    bool enoughForStar = need.HasValue && shards >= need.Value;
                    c.ProgTxt.text = need.HasValue ? $"持有 {shards}/{need.Value}" : $"满星 · 持{shards}";
                    c.ProgTxt.color = enoughForStar ? UiTheme.Hex(0x88F8CA) : UiTheme.Hex(0xC6D8E4);
                }
                if (c.BuyBtn != null)
                {
                    UiKit.UpdateShopPillButtonVisual(c.BuyBtn, "gold", pd.Coins >= c.Cost);
                }
            }
        }

        private void BuildRadiantShardCard(
            RectTransform row, ScrollRect scrollRect, PetDef pet, float x, float cardW, float cardH, bool isCounter, bool isImmediateVisible, PlayerData pd, BalanceDatabase db)
        {
            var shop = db.Root.Economy.Shop;
            int cost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(pet.Rarity.ToString(), out int c) ? c : 600;
            bool owned = pd.IsOwned(pet.Id);
            int star = owned ? pd.PetStar(pet.Id) : 0;
            int shards = pd.PetShards(pet.Id);
            var need = pd.StarUpCost(pet.Id);
            bool enoughForStar = need.HasValue && shards >= need.Value;

            string rk = pet.Rarity >= 4 ? "ur" : (pet.Rarity == 3 ? "ssr" : (pet.Rarity == 2 ? "sr" : "r"));
            var card = UiKit.CreateSpriteImage($"Shard_{pet.Id}", row, $"images/ui/shop/shop_shard_{rk}.png",
                preserveAspect: false, raycast: false, sliced: false);
            var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, x, 0f, cardW, cardH);

            // 左上品质徽章（UR / SSR / SR / R 100% 同步十连抽卡！）
            var rBadge = UiKit.CreateSpriteImage("RarityBadge", crt, $"subpackages/pkg-scene/images/ui/badge/rarity_{rk}.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rBadge.transform, 12f, 12f, 68f, 68f);

            if (isCounter)
            {
                var recPill = UiKit.CreatePill("CounterTag", crt, UiTheme.Hex(0x168A66, 0.96f), UiTheme.Hex(0xB8FFE6), 1.6f);
                var rprt = UiKit.AnchorTopRight((RectTransform)recPill.transform, 12f, 12f, 88f, 36f);
                var rt = UiKit.CreateText("T", rprt, "克制", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)rt.transform);
            }

            // 上半光束区超大灵宠立绘（前 9 张首屏 Immediate FIFO，屏外视口懒加载）
            string skin = pd.EffectiveSkinOf(pet.Id);
            string avatarPath = AssetLoader.PetShowcasePath(pet.Id, owned ? star : 1, skin);
            Sprite cachedAvatarPh = AssetLoader.TryGetCachedSprite(AssetLoader.PetAvatarPath(pet.Id, owned ? star : 1, skin));
            Image av = isImmediateVisible
                ? UiKit.CreateSpriteImage("Avatar", crt, avatarPath, preserveAspect: true, raycast: true, placeholderSprite: cachedAvatarPh, fadeInSec: 0.12f, priority: AssetLoadPriority.Immediate)
                : UiKit.CreateLazySpriteImage("Avatar", crt, scrollRect, avatarPath, preserveAspect: true, raycast: true, placeholderSprite: cachedAvatarPh, marginPx: 500f, fadeInSec: 0.12f);
            UiKit.AnchorTop((RectTransform)av.transform, 42f, 198f, 198f);
            var capPet = pet;
            var sc = av.gameObject.AddComponent<ScrollSafeClickable>();
            sc.OnClick = () => ShowPetInfoPopup(capPet, pd, db);

            // 立绘右下清晰数量角标（×10）
            var qtyPill = UiKit.CreatePill("QtyPill", crt, UiTheme.Hex(0x0A141E, 0.88f), UiTheme.Hex(0xF4C866), 1.6f);
            var qprt = UiKit.AnchorTopRight((RectTransform)qtyPill.transform, 14f, 206f, 90f, 38f);
            var qt = UiKit.CreateText("Q", qprt, $"×{shop.PackSize}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)qt.transform);

            // 下半天鹅绒名牌带（五行珠 + 名称 + 碎片进度 + 统一金币胶囊按钮）
            var nameRow = UiKit.CreateRect("NameRow", crt);
            UiKit.AnchorTop(nameRow, 262f, cardW - 20f, 40f);
            var elIc = UiKit.CreateSpriteImage("El", nameRow, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)elIc.transform, -76f, 0f, 34f, 34f);
            var nm = UiKit.CreateText("Name", nameRow, pet.Name, 31, UiTheme.Hex(0xFFF9EC), TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorCenter((RectTransform)nm.transform, 24f, 0f, 166f, 40f);
            UiKit.AddOutline(nm, UiTheme.Hex(0x060A12), 1.8f);

            string progStr = need.HasValue ? $"持有 {shards}/{need.Value}" : $"满星 · 持{shards}";
            var prog = UiKit.CreateText("Prog", crt, progStr, 30,
                enoughForStar ? UiTheme.Hex(0x88F8CA) : UiTheme.Hex(0xC6D8E4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)prog.transform, 308f, cardW - 18f, 36f);

            string capId = pet.Id;
            var buyBtn = UiKit.CreateShopPillButton("BuyBtn", crt, $"{cost}",
                pd.Coins >= cost ? "gold" : "slate", cardW - 32f, 64f, () =>
                {
                    if (!pd.BuyPetShardPack(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵宠币不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast($"{capPet.Name} +{shop.PackSize} 碎片");
                    RefreshShardMarketInPlace(pd);
                }, iconPath: "images/ui/icon/currency_coin.png", fontSize: 30, enabled: pd.Coins >= cost);
            UiKit.AnchorBottom((RectTransform)buyBtn.transform, 18f, cardW - 32f, 64f);

            _shardLive?.Cards.Add(new ShardCardLiveRef
            {
                PetId = capId,
                Cost = cost,
                ProgTxt = prog,
                BuyBtn = buyBtn,
            });
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 4: 「宝库」全宽对称通天宝库（周限秘匣 + 三列印记 + 登塔进度）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildHonorVault(RectTransform root, float top, float bot, PlayerData pd, BalanceDatabase db, float? restoreScrollY = null)
        {
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var exchanges = db.Root.Tower?.Exchanges;

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "HonorScroll",
                root,
                left: PadX,
                bottom: bot,
                right: PadX,
                top: top,
                spacing: 22f,
                padding: new RectOffset(0, 0, 6, 28));
            _activeScroll = sr;

            int bestFloor = pd.Raw.Tower.BestFloor;
            int treasureCost = ShopLiveOpsService.WeeklyTowerTreasureCost(pd);
            double disc = ShopLiveOpsService.TowerDiscountFactor(pd);
            string discTag = disc <= 0.71 ? "50层 7折" : (disc <= 0.81 ? "20层 8折" : "每周限 1 次");

            // 1. 全宽玄墨鎏金「每周通天秘匣」横幅
            var vaultCard = UiKit.CreateSpriteImage("WeeklyTowerVault", contentRt, "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(vaultCard, 324f);
            var vrt = (RectTransform)vaultCard.transform;

            BuildValueTag(vrt, "limit", discTag, 16f, 16f, 210f, 46f, fontSize: 30);

            var chestHalo = UiKit.CreateImage("ChestHalo", vrt, new Color(1f, 0.84f, 0.36f, 0.40f));
            chestHalo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopLeft((RectTransform)chestHalo.transform, 24f, 74f, 206f, 206f);
            var chestIc = UiKit.CreateSpriteImage("Chest", vrt, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)chestIc.transform, 44f, 92f, 166f, 166f);

            var vt = UiKit.CreateText("VaultTitle", vrt, "通天秘匣 · 周限至尊礼", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)vt.transform, 246f, 20f, 560f, 44f);
            UiKit.AddOutline(vt, UiTheme.Hex(0x090A0E), 2.0f);

            var vaultItems = new (string ic, string txt)[]
            {
                ("images/ui/icon/currency_shard.png", "万能碎×25"),
                ("images/ui/icon/currency_lingyu.png", "灵玉×80"),
                ("images/ui/icon/action_recruit.png", "召唤券×1"),
            };
            const float vw = 238f;
            for (int k = 0; k < vaultItems.Length; k++)
            {
                var chip = UiKit.CreateRoundedPanel($"VItem_{k}", vrt, UiTheme.Hex(0x0C141C, 0.78f), UiTheme.Hex(0xD8AE5A, 0.65f), 14, 1.5f);
                var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, 246f + k * (vw + 16f), 78f, vw, 132f);
                var ic = UiKit.CreateSpriteImage("Ic", crt, vaultItems[k].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 12f, 68f, 68f);
                var lb = UiKit.CreateText("Lb", crt, vaultItems[k].txt, 30, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lb.transform, 10f, vw - 10f, 38f);
            }

            var flNote = UiKit.CreateText("FlNote", vrt, $"最高{bestFloor}层 · 20层8折/50层7折", 30, UiTheme.Hex(0xE8DEC4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)flNote.transform, 246f, 20f, 440f, 68f);

            bool canBuyVault = !ops.WeeklyTowerBoxClaimed && pd.Raw.Tower.Coins >= treasureCost;
            var vBtn = UiKit.CreateShopPillButton("BuyWeeklyVaultBtn", vrt,
                ops.WeeklyTowerBoxClaimed ? "本周已兑" : $"{treasureCost} 兑换",
                canBuyVault ? "gold" : "slate", 302f, 68f, () =>
                {
                    if (ops.WeeklyTowerBoxClaimed) { UiKit.ShowToast("本周通天秘匣已兑换"); return; }
                    var r = ShopLiveOpsService.BuyWeeklyTowerTreasure(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("登塔印记不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.92f);
                    UiKit.ShowToast("开启通天秘匣：万能碎片 +25 · 灵玉 +80 · 召唤券 +1！");
                    BuildScene();
                }, iconPath: ops.WeeklyTowerBoxClaimed ? null : "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png",
                fontSize: 31, enabled: canBuyVault);
            UiKit.AnchorBottomRight((RectTransform)vBtn.transform, 20f, 20f, 302f, 68f);

            // 2. 每日登塔印记兑换（带真实零点倒计时）
            CreateHeaderRowWithCountdown("HonorDayHdr", contentRt, "◆  每日印记精选兑换", "距刷新 ", () => ShopLiveOpsService.DailyResetRemainingMs());

            if (exchanges != null && exchanges.Count > 0)
            {
                const float exH = 398f;
                var exRow = CreateHorizontalRow("HonorGridRow", contentRt, exH, 19f);
                float colW = (ContentW - 19f * (exchanges.Count - 1)) / exchanges.Count;
                string[] styles = { "jade", "moon", "crimson" };
                for (int i = 0; i < exchanges.Count; i++)
                {
                    var ex = exchanges[i];
                    int used = pd.TowerExchangeUsedToday(ex.Id);
                    int left = Math.Max(0, ex.DailyLimit - used);
                    bool canBuy = left > 0 && pd.Raw.Tower.Coins >= ex.Cost;
                    string st = styles[i % styles.Length];

                    string amountStr = ex.Reward?.Lingyu > 0 ? $"灵玉 ×{ex.Reward.Lingyu}"
                        : (ex.Reward?.Universal > 0 ? $"通用碎片 ×{ex.Reward.Universal}" : $"灵宠币 ×{ex.Reward?.Coins ?? 0}");
                    string rewIcon = ex.Reward?.Lingyu > 0 ? "images/ui/icon/currency_lingyu.png"
                        : (ex.Reward?.Universal > 0 ? "images/ui/icon/currency_shard.png" : "images/ui/icon/currency_coin.png");

                    string capId = ex.Id;
                    BuildDailyCard(exRow, $"Honor_{ex.Id}", st, "value", $"今日余 {left}/{ex.DailyLimit}",
                        amountStr, rewIcon, "登塔印记直兑",
                        left > 0 ? $"{ex.Cost}" : "已售罄",
                        left > 0 ? "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png" : null,
                        canBuy ? (st == "jade" ? "jade" : "gold") : "slate", canBuy, colW, exH, () =>
                        {
                            if (left <= 0) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("今日兑换次数已用完"); return; }
                            if (!pd.BuyTowerExchange(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("登塔印记不足"); return; }
                            AnalyticsService.Instance.TrackTowerExchange(capId, ex.Cost);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"兑换成功 · {amountStr}");
                            BuildScene();
                        });
                }
            }

            // 3. 底部简洁登塔引导条
            var tipCard = UiKit.CreateSpriteImage("HonorTipCard", contentRt, "images/ui/shop/shop_frame_jade.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(tipCard, 128f);
            var htrt = (RectTransform)tipCard.transform;

            var hTitle = UiKit.CreateText("T", htrt, $"当前最高第 {bestFloor} 层 · 爬塔越高折扣越低", 33, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 26f, 22f, 680f, 40f);
            var hSub = UiKit.CreateText("S", htrt, $"持有 {pd.Raw.Tower.Coins} 登塔印记", 30, UiTheme.Hex(0xCBEAE4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)hSub.transform, 26f, 22f, 680f, 38f);

            var goTower = UiKit.CreateShopPillButton("GoTowerBtn", htrt, "前往登塔", "gold", 232f, 68f, () =>
            {
                _router.OpenTower();
            }, fontSize: 31);
            UiKit.AnchorTopRight((RectTransform)goTower.transform, 22f, 30f, 232f, 68f);

            UiKit.FinalizeScrollLayout(sr, snapToTop: !restoreScrollY.HasValue, restoreContentY: restoreScrollY);
        }

        // ════════════ 通用组件（标题+实时倒计时行 / 灵宠预览弹层 / 激励广告安全协程） ════════════

        private static RectTransform CreateHeaderRowWithCountdown(string name, Transform parent, string title, string cdPrefix, Func<long> remProvider)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 44f;
            le.minHeight = 44f;
            var rt = (RectTransform)go.transform;

            var t = UiKit.CreateText("Title", rt, title, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 0f, 2f, 580f, 40f);
            UiKit.AddOutline(t, UiTheme.Hex(0x09161C), 1.8f);

            var cd = UiKit.CreateText("Countdown", rt, "", 30, UiTheme.Hex(0xA6E4D8), TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)cd.transform, 10f, 3f, 390f, 38f);
            UiKit.AttachCountdown(cd, remProvider, prefix: cdPrefix, endText: "即将刷新");
            return rt;
        }

        private static RectTransform CreateHorizontalRow(string name, Transform parent, float height, float spacing)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var hl = go.GetComponent<HorizontalLayoutGroup>();
            hl.spacing = spacing;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return (RectTransform)go.transform;
        }

        private static void BuildValueTag(RectTransform parent, string kind, string text, float x, float y, float w, float h, int fontSize = 30)
        {
            fontSize = Mathf.Max(30, fontSize);
            int cjk = 0;
            if (!string.IsNullOrEmpty(text))
                for (int i = 0; i < text.Length; i++) if (text[i] > 127) cjk++;
            int asc = string.IsNullOrEmpty(text) ? 0 : text.Length - cjk;
            float dynW = Mathf.Max(w, cjk * (fontSize + 1f) + asc * (fontSize * 0.62f) + 32f);
            float dynH = Mathf.Max(h, fontSize + 16f);
            var img = UiKit.CreateSpriteImage("Tag_" + kind, parent, $"images/ui/shop/shop_tag_{kind}.png", preserveAspect: false, raycast: false, sliced: true);
            var rt = UiKit.AnchorTopLeft((RectTransform)img.transform, x, y, dynW, dynH);
            var t = UiKit.CreateText("T", rt, text, fontSize, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)t.transform, 8f, 2f, 8f, 2f);
            UiKit.AddOutline(t, UiTheme.Hex(0x1E0806, 0.90f), 1.6f);
        }

        private void ShowPetInfoPopup(PetDef pet, PlayerData pd, BalanceDatabase db)
        {
            if (_popupLayer == null) return;
            UiKit.ClearChildren(_popupLayer);
            _popupLayer.gameObject.SetActive(true);

            var mask = UiKit.CreateImage("Mask", _popupLayer, UiTheme.DarkOverlay, raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = () => _popupLayer.gameObject.SetActive(false);

            bool owned = pd.IsOwned(pet.Id);
            int star = owned ? pd.PetStar(pet.Id) : 1;
            int lv = owned ? pd.PetLevel(pet.Id) : 1;
            var sk = SkillEngine.SkillForPet(pet, star, lv, db);
            Color elCol = UiTheme.ElementColor(pet.Element);

            const float cardW = 904f;
            const float padLR = 34f;
            const float innerW = cardW - padLR * 2f;

            var card = UiTooltipKit.CreateFrame(
                "PetInfoCard",
                _popupLayer,
                TooltipTheme.Obsidian,
                raycast: true,
                headerGlowTint: new Color(elCol.r, elCol.g, elCol.b, 0.25f),
                headerGlowH: 180f,
                animateEntrance: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, cardW, 660f);

            var closeX = UiKit.CreateCloseButton(crt, () => _popupLayer.gameObject.SetActive(false));
            var clrt = UiKit.AnchorTopRight((RectTransform)closeX.transform, 14f, 14f, 76f, 76f);
            foreach (var img in clrt.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject.name.StartsWith("Arm")) img.color = UiTheme.PlaqueGoldText;
            }

            // 顶部身份区：立绘玉匣 + 名称/稀有度/定位 + 碎片持有状态胶囊
            var avBox = UiTooltipKit.CreateSubCard("AvatarBox", crt, TooltipTheme.Obsidian);
            var avRt = UiKit.AnchorTopLeft((RectTransform)avBox.transform, padLR, 32f, 180f, 180f);
            var av = UiKit.CreateSpriteImage("Avatar", avRt, AssetLoader.PetShowcasePath(pet.Id, star, pd.EffectiveSkinOf(pet.Id)), preserveAspect: true);
            UiKit.Stretch((RectTransform)av.transform, 10f, 10f, 10f, 10f);
            var elOrb = UiKit.CreateSpriteImage("ElOrb", avRt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)elOrb.transform, 8f, 8f, 40f, 40f);

            string rTag = pet.Rarity >= 4 ? "UR" : (pet.Rarity == 3 ? "SSR" : (pet.Rarity == 2 ? "SR" : "R"));
            var nm = UiKit.CreateText("Name", crt, pet.Name, 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, padLR + 198f, 36f, 520f, 50f);

            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 40f);
            UiKit.AnchorTopLeft(rb, padLR + 198f, 94f, rb.sizeDelta.x, rb.sizeDelta.y);
            var roleB = UiKit.CreateRoleBadge(crt, pet.Role, height: 42f, fontSize: 30);
            UiKit.AnchorTopLeft(roleB, padLR + 296f, 94f, roleB.sizeDelta.x, roleB.sizeDelta.y);

            var shardPill = UiKit.CreatePill("ShardPill", crt, UiTheme.Hex(0x133834, 0.96f), UiTheme.Hex(0x6AF0C6, 0.85f), 1.6f);
            var sprt = UiKit.AnchorTopLeft((RectTransform)shardPill.transform, padLR + 198f, 150f, 610f, 48f);
            var tip = UiKit.CreateText("Tip", sprt, $"持有碎片 {pd.PetShards(pet.Id)} · {(owned ? "已拥有 · 升星突破" : "集齐碎片图鉴召唤")}",
                30, UiTheme.Hex(0xE0FFF4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tip.transform, 12f, 0f, 12f, 0f);

            // 鎏金菱花分隔线
            var div = UiTooltipKit.CreateFiligreeDivider(crt, height: 18f, fixedWidth: innerW);
            UiKit.AnchorTop(div, 228f, innerW, 18f);

            // 技能内凹子卡（精准测高绝不截断！）
            var skCard = UiTooltipKit.CreateSubCard("SkillCard", crt, TooltipTheme.Obsidian, leftAccentColor: elCol);
            var skRt = (RectTransform)skCard.transform;
            var skTitle = UiKit.CreateText("SkTitle", skRt, $"主动技 · {sk.Name}", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)skTitle.transform, 28f, 14f, 540f, 40f);

            var cdPill = UiKit.CreatePill("CdPill", skRt, UiTheme.Hex(0x3D280C, 0.96f), UiTheme.Hex(0xECC66E), 1.6f);
            UiKit.AnchorTopRight((RectTransform)cdPill.transform, 18f, 12f, 198f, 42f);
            var cdT = UiKit.CreateText("T", cdPill.transform, $"充能 {sk.Cd} 回合", 30, UiTheme.Hex(0xFFF3C4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdT.transform, 8f, 0f, 8f, 0f);

            var skBody = UiKit.CreateText("Skill", skRt, sk.Desc ?? "", 30, UiTheme.Hex(0xEDF4F2), TextAnchor.UpperLeft, false, false);
            skBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            skBody.verticalOverflow = VerticalWrapMode.Overflow;
            skBody.lineSpacing = 1.22f;
            float skBodyH = UiTooltipKit.MeasureWrappedHeight(skBody, innerW - 52f, minHeight: 74f, padY: 10f);
            float skCardH = Mathf.Max(148f, 64f + skBodyH + 18f);
            UiKit.AnchorTop(skRt, 258f, innerW, skCardH);
            UiKit.AnchorTopLeft((RectTransform)skBody.transform, 28f, 64f, innerW - 52f, skBodyH);

            float totalH = Mathf.Clamp(258f + skCardH + 132f, 560f, 900f);
            crt.sizeDelta = new Vector2(cardW, totalH);
            UiKit.ApplySmartNineSlice(card, totalH, cardW);

            var ok = UiKit.CreateShopPillButton("ClosePopup", crt, "知道了", "gold", 300f, 74f,
                () => _popupLayer.gameObject.SetActive(false), fontSize: 32);
            UiKit.AnchorBottom((RectTransform)ok.transform, 30f, 300f, 74f);
        }

        private IEnumerator WatchAdRoutine(string placementId, Dictionary<string, object> extra, Action onReward, Action onFail)
        {
            var task = PlatformService.ShowPlacementRewardedAdAsync(placementId, extra);
            while (!task.IsCompleted) yield return null;
            if (!task.IsFaulted && task.Result) onReward?.Invoke();
            else
            {
                UiKit.ShowToast(PlatformService.FormatAdFailureToast());
                onFail?.Invoke();
            }
        }
    }
}
