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
    /// 《灵宠消消塔》旗舰 4-Tab Style A「珍宝阁」商业化商店系统：
    /// - 4 套差异化 4× 超采主题风格框（赤焰朱金 / 月华银霜 / 云霞青瓷 / 玄墨鎏金），彻底告别千篇一律米色平铺框；
    /// - Tab 1「特惠」：顶部动态主题主打大横幅 + 中层三档差异化每日补给盒 + 底层每周典藏双宝；
    /// - Tab 2「霓裳」：全屏动态四风格主题时装屋（切皮肤整屏实时切换背景/光台/框体 + 原貌切换 + 局内技能特效预览 + 拥有即生效图鉴增益与穿戴轻祝福 + 1/3/5套收集里程碑 + 免费试穿1局 + 灵玉/广告双轨）；
    /// - Tab 3「碎片」：顶置「当前关卡弱点克制推荐」+ 鎏金通用碎片横幅 + 4 阶品质玉瓷奢华卡框（R/SR/SSR/UR）；
    /// - Tab 4「宝库」：顶置玄墨鎏金「每周通天秘匣」（含 20/50 层登塔折扣）+ 每日印记精品双列架 + 登塔引导卡。
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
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
                    var p = PetRt.anchoredPosition;
                    PetRt.anchoredPosition = new Vector2(p.x, BaseY + Mathf.Sin(_t * 2.2f) * 7f);
                }
                if (HaloRt != null)
                {
                    float s = 1f + 0.05f * Mathf.Sin(_t * 2.0f);
                    HaloRt.localScale = Vector3.one * s;
                }
            }
        }

        private const float SidebarW = 156f;
        private const float ContentPadX = 16f;
        private const float ContentLeft = SidebarW + ContentPadX; // 172
        private const float ContentRight = 18f;
        private const float ContentW = PortraitViewport.DesignW - ContentLeft - ContentRight; // 890
        private const float ContentCenterOffset = (ContentLeft + ContentW * 0.5f) - PortraitViewport.DesignW * 0.5f; // +77

        private IAppRouter _router;
        private string _tab = "deals"; // deals | skin | shard | honor
        private Action _onBack;
        private RectTransform _popupLayer;
        private RectTransform _fxPreviewLayer;
        private bool _adBusy;
        private int _selectedSkinIdx;
        private bool _showOriginalCompare;

        public void Init(IAppRouter router, string initialTab = "deals", Action onBack = null)
        {
            _router = router;
            _tab = NormalizeTab(initialTab);
            _onBack = onBack;
            _showOriginalCompare = false;
            BuildScene();
        }

        public void Refresh() => BuildScene();

        private static string NormalizeTab(string tab)
        {
            if (tab == "deals" || tab == "bundle" || tab == "gift") return "deals";
            if (tab == "honor" || tab == "tower") return "honor";
            if (tab == "skin" || tab == "lingyu") return "skin";
            if (tab == "shard") return "shard";
            return "deals";
        }

        private void BuildScene()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            // 1. 背景层：霓裳页随选中皮肤实时切换 4 大主题全屏仙境大舞台！其他页用商铺内景 + 墨青暗角衬托 4 风格框体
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
                var mood = UiKit.CreateImage("ShopMoodVeil", root, UiTheme.Hex(0x091921, 0.34f));
                UiKit.Stretch((RectTransform)mood.transform);
            }
            else
            {
                // 霓裳页底部柔和压暗承托下半屏选品与操作栏，保持上半屏大舞台璀璨通透
                var botFade = UiKit.CreateImage("BoutiqueBotScrim", root, UiTheme.Hex(0x07121A, 0.72f));
                UiKit.AnchorBottom((RectTransform)botFade.transform, 0f, PortraitViewport.DesignW, 640f + botSafe);
            }

            // 2. 顶栏丝滑羽化幕 + 青玉返回钮 + 居中名匾 + 右上货币胶囊
            float headerY = topSafe + 66f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x081720, 0.62f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 124f);

            UiKit.CreateBackButton(root, () =>
            {
                if (_onBack != null) _onBack();
                else _router.OpenHome();
            }, headerY);

            string titleStr = _tab == "skin" ? "霓裳华阁" : (_tab == "honor" ? "通天宝库" : (_tab == "deals" ? "珍宝特惠" : "碎片坊市"));
            var plaque = UiKit.CreateNamePlaque("ShopTitle", root, titleStr, plate: "scene", width: 376f, height: 92f, fontSize: 38);
            UiKit.AnchorTop(plaque, headerY - 46f, 376f, 92f, -34f);

            BuildTopCoinPill(root, headerY, pd);

            float listTop = Mathf.Max(headerY + 62f, topSafe + 148f);

            // 3. 左侧竖排 4-Tab 精美导航栏（特惠 / 霓裳 / 碎片 / 宝库）
            BuildSidebar(root, listTop, pd);

            // 4. 右侧主内容区
            if (_tab == "deals") BuildDealsShowcase(root, listTop, botSafe, pd, db);
            else if (_tab == "skin") BuildSkinBoutique(root, listTop, botSafe, pd, db);
            else if (_tab == "honor") BuildHonorVault(root, listTop, botSafe, pd, db);
            else BuildShardMarket(root, listTop, botSafe, pd, db);

            // 5. 特效预览浮层 + 说明弹窗层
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

            const float pillH = 60f;
            float pillW = Mathf.Clamp(valStr.Length * 22f + 132f, 204f, 248f);

            var pill = UiKit.CreateSpriteImage("CoinPill", root, "subpackages/pkg-shop/images/ui/shop/shop_coin_pill.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorTopRight((RectTransform)pill.transform, 22f, centerY - pillH * 0.5f, pillW, pillH);

            var ic = UiKit.CreateSpriteImage("Ic", prt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, (pillH - 40f) * 0.5f, 40f, 40f);

            var txt = UiKit.CreateText("Val", prt, valStr, 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 56f, 4f, 16f, 4f);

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

        private void BuildSidebar(RectTransform root, float listTop, PlayerData pd)
        {
            const float tabW = 132f;
            const float tabH = 128f;
            const float tabGap = 14f;
            const float tabX = (SidebarW - tabW) * 0.5f;

            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            bool dealsDot = !ops.DailyFreeClaimed || ShopLiveOpsService.IsNewbieTier2Ready(pd);
            bool skinDot = ShopLiveOpsService.CountClaimableSkinMilestones(pd) > 0;

            var tabs = new (string id, string label, string icon, bool badge)[]
            {
                ("deals", "特惠", "subpackages/pkg-scene/images/ui/icon/quest_chest.png", dealsDot),
                ("skin",  "霓裳", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_lingyu.png", skinDot),
                ("shard", "碎片", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_shard.png", false),
                ("honor", "宝库", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_honor.png", false),
            };

            float y = listTop + 36f;
            for (int i = 0; i < tabs.Length; i++)
            {
                var t = tabs[i];
                bool selected = _tab == t.id;
                string bgPath = selected
                    ? "subpackages/pkg-shop/images/ui/shop/shop_tab_on.png"
                    : "subpackages/pkg-shop/images/ui/shop/shop_tab_off.png";

                var tabImg = UiKit.CreateSpriteImage($"ShopTab_{t.id}", root, bgPath, preserveAspect: false, raycast: true, sliced: true);
                var trt = UiKit.AnchorTopLeft((RectTransform)tabImg.transform, tabX, y, tabW, tabH);

                var ic = UiKit.CreateSpriteImage("Icon", trt, t.icon, preserveAspect: true);
                if (!selected) ic.color = new Color(0.86f, 0.92f, 0.90f, 0.88f);
                UiKit.AnchorTop((RectTransform)ic.transform, 14f, 64f, 64f);

                var lbl = UiKit.CreateText("Lbl", trt, t.label, 25,
                    selected ? UiTheme.NavTextActive : UiTheme.NavText, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lbl.transform, 12f, tabW - 8f, 34f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x08161C, 0.92f), 1.8f);

                if (t.badge)
                {
                    var dot = UiKit.CreateImage("Badge", trt, UiTheme.Hex(0xF04438));
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.2f, 32);
                    UiKit.AnchorTopRight((RectTransform)dot.transform, 10f, 10f, 22f, 22f);
                }

                string capId = t.id;
                var btn = tabImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = tabImg;
                btn.transition = Selectable.Transition.None;
                tabImg.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_tab == capId) return;
                    AudioManager.PlayUiTab();
                    _tab = capId;
                    _showOriginalCompare = false;
                    BuildScene();
                });

                y += tabH + tabGap;
            }
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 1: 「特惠」多风格精选礼包橱窗（赤焰朱金 / 月华银霜 / 云霞青瓷 / 玄墨鎏金）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildDealsShowcase(RectTransform root, float listTop, float botSafe, PlayerData pd, BalanceDatabase db)
        {
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "DealsScroll",
                root,
                left: ContentLeft,
                bottom: botSafe + 20f,
                right: ContentRight,
                top: listTop,
                spacing: 20f,
                padding: new RectOffset(0, 0, 4, 36));

            // ── 1. 顶部动态主打焦点大横幅（新人期展示「赤焰朱金·初遇仙礼」，常规展示「玄墨鎏金·至尊典藏」） ──
            long nowMs = ShopLiveOpsService.NowMs();
            bool newbieActive = ShopLiveOpsService.IsNewbieOfferActive(pd, nowMs);
            string heroTheme = newbieActive ? "crimson" : "inkgold";
            var heroCard = UiKit.CreateSpriteImage("HeroBundleBanner", contentRt,
                $"images/ui/shop/shop_frame_{heroTheme}.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(heroCard, 368f);
            var hrt = (RectTransform)heroCard.transform;

            // 左侧主题橱窗舞台（保持原图 9:16 零拉伸裁切 + 居中全身主角 + 光环）
            var stageClip = UiKit.CreateRect("HeroStageClip", hrt);
            UiKit.AnchorTopLeft(stageClip, 22f, 22f, 266f, 324f);
            stageClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("StageBg", stageClip, $"images/ui/shop/shop_stage_{heroTheme}.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -18f, 266f, 266f * (1920f / 1080f));
            var stHalo = UiKit.CreateImage("Halo", stageClip, newbieActive ? new Color(1f, 0.78f, 0.36f, 0.45f) : new Color(1f, 0.88f, 0.46f, 0.40f));
            stHalo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)stHalo.transform, 0f, -8f, 260f, 260f);

            string heroArt = newbieActive ? "subpackages/pkg-shop/images/ui/shop/skin_pet_001_body.png" : "subpackages/pkg-shop/images/ui/shop/skin_pet_007_body.png";
            var heroPet = UiKit.CreateSpriteImage("HeroArt", stageClip, heroArt, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)heroPet.transform, 0f, -10f, 248f, 256f);

            // 左上高对比折扣价值角标
            BuildValueTag(hrt, newbieActive ? "hot" : "limit", newbieActive ? "新人 3.6折" : "典藏特惠", 18f, 18f, 174f, 48f);

            // 右侧价值锚定 + 3 件核心预览 + 暖金主 CTA
            string hTitle = newbieActive ? "初遇仙礼 · 灵宠换新装" : "玄墨典藏 · 破境至尊礼";
            var ht = UiKit.CreateText("HeroTitle", hrt, hTitle, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)ht.transform, 306f, 26f, 560f, 44f);
            UiKit.AddOutline(ht, UiTheme.Hex(0x120608), 2.2f);

            string subLine = newbieActive
                ? $"限时倒计时 {ShopLiveOpsService.FormatCountdown(ShopLiveOpsService.NewbieOfferRemainingMs(pd, nowMs))} · 先享免费试穿1局"
                : "国潮玄墨限定锦盒 · 解锁灵宠战力跃升与稀有召唤";
            var hs = UiKit.CreateText("HeroSub", hrt, subLine, 23, UiTheme.Hex(0xFFE5A6), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hs.transform, 306f, 76f, 560f, 34f);

            // 3 枚直观道具徽章卡
            var heroItems = newbieActive
                ? new (string ic, string txt)[]
                {
                    ("subpackages/pkg-shop/images/ui/shop/skin_pet_001_portrait.png", "限定皮肤×1"),
                    ("images/ui/icon/currency_shard.png", "专属碎片×15"),
                    ("images/ui/icon/currency_coin.png", "灵宠币×2000"),
                }
                : new (string ic, string txt)[]
                {
                    ("images/ui/icon/currency_shard.png", "万能碎片×30"),
                    ("images/ui/icon/action_recruit.png", "召唤券×3"),
                    ("images/ui/icon/currency_coin.png", "灵宠币×5000"),
                };
            for (int k = 0; k < heroItems.Length; k++)
            {
                var chip = UiKit.CreateRoundedPanel($"Item_{k}", hrt, UiTheme.Hex(0x0B151D, 0.72f), UiTheme.Hex(0xD8AE5A, 0.78f), 14, 1.6f);
                var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, 306f + k * 188f, 122f, 176f, 122f);
                var ic = UiKit.CreateSpriteImage("Ic", crt, heroItems[k].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 10f, 68f, 68f);
                var lb = UiKit.CreateText("Lb", crt, heroItems[k].txt, 22, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lb.transform, 8f, 168f, 30f);
            }

            // 底部原价划线锚点 + 暖金按钮
            string anchorStr = newbieActive
                ? $"原价 {ShopLiveOpsService.Config.NewbieSkinOrigLingyu} 灵玉  →  特惠 {ShopLiveOpsService.Config.NewbieSkinPriceLingyu} / 广告直领"
                : $"原价 {ShopLiveOpsService.Config.VaultPackOrigLingyu} 灵玉  →  5折 {ShopLiveOpsService.Config.VaultPackPriceLingyu} / 广告直领";
            var anc = UiKit.CreateText("Anchor", hrt, anchorStr, 22, UiTheme.Hex(0xE8D4AE), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)anc.transform, 306f, 88f, 558f, 30f);

            var heroCta = UiKit.CreateWarmGoldCtaButton("HeroBundleCta", hrt,
                newbieActive ? "开启初遇仙礼 ›" : "开启破境典藏 ›", 340f, 66f, () =>
                {
                    _router.OpenOverlay(OverlayKind.LiveOffer, newbieActive ? "newbie" : "vault");
                }, fontSize: 28);
            UiKit.AnchorBottomRight((RectTransform)heroCta.transform, 26f, 20f, 340f, 66f);

            // ── 2. 中层：三档差异化风格每日补给盒（云霞青瓷免费 / 月华银霜广告 / 赤焰朱金4折） ──
            var dailyHdr = UiKit.CreateText("DailyHdr", contentRt, "◆  每日三色珍品补给 · 零点刷新  ◆", 25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.SetLayoutHeight(dailyHdr, 38f);
            UiKit.AddOutline(dailyHdr, UiTheme.Hex(0x09161C), 1.8f);

            var dailyRow = CreateHorizontalRow("DailyBundlesRow", contentRt, 388f, 18f);
            float col3W = (ContentW - 36f) / 3f;

            // Box 1: 云霞青瓷 · 每日免费仙露
            BuildDailyTierBox(dailyRow, "DailyFreeBox", "jade", "new", "每日免费",
                "云霞仙露礼", "images/ui/icon/currency_stamina.png", "灵宠币 ×800\n仙桃体力 ×20",
                ops.DailyFreeClaimed ? "✓ 今日已领" : "免费领取", !ops.DailyFreeClaimed, col3W, () =>
                {
                    var r = ShopLiveOpsService.ClaimDailyFreeBundle(pd);
                    if (!r.Ok) { UiKit.ShowToast("今日仙露已领取"); return; }
                    AnalyticsService.Instance.TrackOfferAction("daily_free", "claim", "free", 0);
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast("领取成功：灵宠币 +800 · 体力 +20");
                    BuildScene();
                });

            // Box 2: 月华银霜 · 每日广告双倍补给袋
            int adLeft = Math.Max(0, ShopLiveOpsService.DailyAdBundleLimit - ops.DailyAdBundleCount);
            BuildDailyTierBox(dailyRow, "DailyAdBox", "moon", "value", $"今日余 {adLeft}/{ShopLiveOpsService.DailyAdBundleLimit}",
                "月华双倍袋", "images/ui/icon/currency_lingyu.png", "灵玉 ×40 · 碎 ×10\n仙桃体力 ×30",
                adLeft > 0 ? "▶ 看广告领" : "✓ 今日已满", adLeft > 0, col3W, () =>
                {
                    if (adLeft <= 0 || _adBusy) return;
                    _adBusy = true;
                    GameCoroutineRunner.Run(WatchAdRoutine("shop_daily_bundle", "shop_daily_bundle", () =>
                    {
                        _adBusy = false;
                        var r = ShopLiveOpsService.ClaimDailyAdBundle(pd);
                        if (!r.Ok) return;
                        AnalyticsService.Instance.TrackOfferAction("daily_ad_bundle", "watch_ad", "ad", 0);
                        AudioManager.PlaySfx("shop_purchase", 0.88f);
                        UiKit.ShowToast("领取成功：灵玉 +40 · 万能碎片 +10 · 体力 +30");
                        BuildScene();
                    }, () => _adBusy = false));
                });

            // Box 3: 赤焰朱金 · 每日 4 折特惠盒
            BuildDailyTierBox(dailyRow, "DailyDealBox", "crimson", "hot", "限时 4折",
                "赤焰成长盒", "images/ui/icon/action_recruit.png", "召唤券 ×1 · 碎 ×12\n经验 ×2500 (原300)",
                ops.DailyDealClaimed ? "✓ 今日已购" : "120 灵玉", !ops.DailyDealClaimed, col3W, () =>
                {
                    if (ops.DailyDealClaimed) { UiKit.ShowToast("今日特惠盒已购"); return; }
                    var r = ShopLiveOpsService.BuyDailyDealBundle(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足"); return; }
                    AnalyticsService.Instance.TrackOfferAction("daily_deal", "buy_lingyu", "lingyu", 120);
                    AudioManager.PlaySfx("shop_purchase", 0.88f);
                    UiKit.ShowToast("购买成功：召唤券 +1 · 万能碎片 +12 · 经验 +2500");
                    BuildScene();
                });

            // ── 3. 底层：每周限购典藏双宝（玄墨十连锦囊 / 月华五行克制自选箱） ──
            var wkHdr = UiKit.CreateText("WeeklyHdr", contentRt, "◆  每周限购典藏锦盒 · 周一刷新  ◆", 25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.SetLayoutHeight(wkHdr, 38f);
            UiKit.AddOutline(wkHdr, UiTheme.Hex(0x09161C), 1.8f);

            var wkRow = CreateHorizontalRow("WeeklyBundlesRow", contentRt, 304f, 20f);
            float col2W = (ContentW - 20f) * 0.5f;

            // Weekly 1: 玄墨鎏金 · 十连锦囊
            BuildWeeklyCard(wkRow, "WeeklyTenBox", "inkgold", "limit", "本周限 1 次 · 7折",
                "玄墨召唤锦囊", "images/ui/icon/action_recruit.png",
                "召唤券×5 · 灵宠币×4000\n万能碎片×20（原980灵玉）",
                ops.WeeklyTenPullClaimed ? "✓ 本周已购" : "680 灵玉", !ops.WeeklyTenPullClaimed, col2W, () =>
                {
                    if (ops.WeeklyTenPullClaimed) { UiKit.ShowToast("本周限购已用完"); return; }
                    var r = ShopLiveOpsService.BuyWeeklyTenPullBundle(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足"); return; }
                    AnalyticsService.Instance.TrackOfferAction("weekly_ten", "buy_lingyu", "lingyu", 680);
                    AudioManager.PlaySfx("shop_purchase", 0.90f);
                    UiKit.ShowToast("获得召唤券 ×5 · 灵宠币 +4000 · 万能碎片 +20");
                    BuildScene();
                });

            // Weekly 2: 月华银霜 · 五行克制自选箱（自动匹配当前关卡弱点克制属性！）
            var (_, _, recEl, _) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string elCn = BalanceDatabase.ElementNames.TryGetValue(recEl, out var cn) ? cn : "水";
            int boxLeft = Math.Max(0, ShopLiveOpsService.WeeklyElementBoxLimit - ops.WeeklyElementBoxCount);
            BuildWeeklyCard(wkRow, "WeeklyCounterBox", "moon", "value", $"本周余 {boxLeft}/{ShopLiveOpsService.WeeklyElementBoxLimit} · 6折",
                $"五行破局箱（{elCn}系）", AssetLoader.OrbImagePath(recEl),
                $"定向【{elCn}系】主力碎片×20\n经验丹×2000 · 精准克制当前关",
                boxLeft > 0 ? "240 灵玉" : "✓ 本周已满", boxLeft > 0, col2W, () =>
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

            // 底部刷新周期与纯 IAA 福利说明栏（平衡底部留白并增强信赖感）
            var dealNote = UiKit.CreateRoundedPanel("DealsFootNote", contentRt, UiTheme.Hex(0x0D1F28, 0.86f), UiTheme.Hex(0xD2A957, 0.62f), 18, 1.8f);
            UiKit.SetLayoutHeight(dealNote, 96f);
            var dnrt = (RectTransform)dealNote.transform;
            var dnt = UiKit.CreateText("Note", dnrt,
                "◆ 每日零点刷新三色补给 · 每周一零点刷新典藏锦盒\n   所有限定外观与破局礼包均支持灵玉或激励视频免费解锁",
                22, UiTheme.Hex(0xD2E8E2), TextAnchor.MiddleLeft, false, true);
            UiKit.Stretch((RectTransform)dnt.transform, 24f, 12f, 24f, 12f);

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        private void BuildDailyTierBox(
            RectTransform row, string goName, string theme, string tagKind, string tagText,
            string title, string iconPath, string desc, string ctaLabel, bool enabled, float width, Action onClick)
        {
            var card = UiKit.CreateSpriteImage(goName, row, $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.flexibleWidth = 1f;
            le.preferredHeight = 388f;
            var crt = (RectTransform)card.transform;

            BuildValueTag(crt, tagKind, tagText, 16f, 16f, 152f, 42f);

            var halo = UiKit.CreateImage("Halo", crt, new Color(1f, 0.90f, 0.62f, 0.28f));
            halo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorTop((RectTransform)halo.transform, 52f, 150f, 150f);

            var ic = UiKit.CreateSpriteImage("Ic", crt, iconPath, preserveAspect: true);
            UiKit.AnchorTop((RectTransform)ic.transform, 72f, 108f, 108f);

            var t = UiKit.CreateText("Title", crt, title, 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)t.transform, 184f, width - 24f, 36f);
            UiKit.AddOutline(t, UiTheme.Hex(0x0B1016), 1.8f);

            var d = UiKit.CreateText("Desc", crt, desc, 22, UiTheme.Hex(0xE8EFEA), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)d.transform, 224f, width - 26f, 60f);

            var btn = UiKit.CreateActionButton("Btn", crt, ctaLabel, null, width - 38f, 62f,
                !enabled ? "cream" : (theme == "jade" ? "success" : "gold"), onClick, enabled: enabled, fontSize: 25);
            UiKit.AnchorBottom((RectTransform)btn.transform, 20f, width - 38f, 62f);
        }

        private void BuildWeeklyCard(
            RectTransform row, string goName, string theme, string tagKind, string tagText,
            string title, string iconPath, string desc, string ctaLabel, bool enabled, float width, Action onClick)
        {
            var card = UiKit.CreateSpriteImage(goName, row, $"images/ui/shop/shop_frame_{theme}.png", preserveAspect: false, raycast: false, sliced: true);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.flexibleWidth = 1f;
            le.preferredHeight = 304f;
            var crt = (RectTransform)card.transform;

            BuildValueTag(crt, tagKind, tagText, 18f, 16f, 222f, 44f);

            var ic = UiKit.CreateSpriteImage("Ic", crt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 24f, 80f, 106f, 106f);

            var t = UiKit.CreateText("Title", crt, title, 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 144f, 76f, width - 162f, 38f);
            UiKit.AddOutline(t, UiTheme.Hex(0x0A1016), 1.8f);

            var d = UiKit.CreateText("Desc", crt, desc, 22, UiTheme.Hex(0xDCEAE8), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)d.transform, 144f, 120f, width - 162f, 72f);

            var btn = UiKit.CreateActionButton("Btn", crt, ctaLabel, null, width - 44f, 66f,
                enabled ? "gold" : "cream", onClick, enabled: enabled, fontSize: 28);
            UiKit.AnchorBottom((RectTransform)btn.transform, 22f, width - 44f, 66f);
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 2: 「霓裳」全屏四风格主题时装屋（大舞台 + 特效预览 + 图鉴属性 + 免费试穿）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildSkinBoutique(RectTransform root, float listTop, float botSafe, PlayerData pd, BalanceDatabase db)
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

            var container = UiKit.CreateRect("SkinBoutiqueRoot", root);
            container.anchorMin = Vector2.zero;
            container.anchorMax = Vector2.one;
            container.offsetMin = new Vector2(ContentLeft, botSafe + 16f);
            container.offsetMax = new Vector2(-ContentRight, -listTop);

            // ── 1. 顶部主题头信息 + 右上「原貌切换」「特效预览」双交互钮 ──
            string tagKind = meta.Theme == SkinThemeKind.Crimson ? "hot"
                : (meta.Theme == SkinThemeKind.Moon ? "value" : (meta.Theme == SkinThemeKind.Jade ? "new" : "limit"));
            BuildValueTag(container, tagKind, $"{meta.ThemeTitle} · 限定", 6f, 6f, 220f, 46f);

            var skName = UiKit.CreateText("SkinName", container, sk.Name, 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)skName.transform, 8f, 60f, 440f, 52f);
            UiKit.AddOutline(skName, UiTheme.Hex(0x09131A, 0.96f), 2.8f);

            string petSub = $"{pet?.Name ?? sk.PetId}专属 · {sk.Tagline}";
            var subTxt = UiKit.CreateText("SkinSub", container, petSub, 23, UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)subTxt.transform, 8f, 114f, 520f, 34f);
            UiKit.AddOutline(subTxt, UiTheme.Hex(0x09131A, 0.92f), 2.0f);

            // 右上 2 枚优雅独立钮（≥58px 高度，零重叠）
            var cmpBtn = UiKit.CreateButton("CompareOrigBtn", container,
                _showOriginalCompare ? "看霓裳" : "对比原貌", UiTheme.Hex(0x132C38, 0.92f), UiTheme.Hex(0xF6ECD2), 23, () =>
                {
                    _showOriginalCompare = !_showOriginalCompare;
                    BuildScene();
                }, cornerRadius: 18, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)cmpBtn.transform, 6f, 6f, 168f, 58f);

            var fxBtn = UiKit.CreateButton("PreviewFxBtn", container,
                "◆ 局内特效", UiTheme.Hex(0x8C3A1C, 0.94f), UiTheme.Hex(0xFFF2BC), 23, () =>
                {
                    PlayBoutiqueSkillPreview(sk, meta);
                }, cornerRadius: 18, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)fxBtn.transform, 6f, 76f, 168f, 58f);

            // ── 2. 中央动态换装大舞台（主题光台底座 + 超大全身呼吸立绘 + 主题圣光环） ──
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float availH = actualH - listTop - (botSafe + 16f);
            float bottomPanelTotalH = 548f; // 属性牌 134 + 选品条 154 + 收集条 106 + 操作栏 88 + 间距 66
            float stageH = Mathf.Max(460f, availH - bottomPanelTotalH);

            var stageBox = UiKit.CreateRect("BoutiqueStage", container);
            UiKit.AnchorTop(stageBox, 128f, ContentW, stageH - 118f);

            Color haloCol = meta.Theme == SkinThemeKind.Crimson ? new Color(1f, 0.62f, 0.28f, 0.44f)
                : (meta.Theme == SkinThemeKind.Moon ? new Color(0.56f, 0.88f, 1f, 0.44f)
                : (meta.Theme == SkinThemeKind.Jade ? new Color(0.56f, 0.96f, 0.82f, 0.44f) : new Color(1f, 0.86f, 0.42f, 0.48f)));
            var halo = UiKit.CreateImage("StageHalo", stageBox, haloCol);
            halo.sprite = UiSprites.SoftGoldHalo();
            var haloRt = UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 18f, 470f, 470f);

            var dais = UiKit.CreateSpriteImage("StageDais", stageBox, $"images/ui/shop/shop_dais_{meta.ThemeKey}.png", preserveAspect: true);
            UiKit.AnchorBottom((RectTransform)dais.transform, 8f, 500f, 106f);

            string artPath = _showOriginalCompare
                ? AssetLoader.PetShowcasePath(sk.PetId, pd.IsOwned(sk.PetId) ? pd.PetStar(sk.PetId) : 1, null)
                : (!string.IsNullOrEmpty(sk.BodyPath) ? sk.BodyPath : sk.PortraitPath);
            float heroSz = Mathf.Clamp(stageH - 180f, 360f, 480f);
            var hero = UiKit.CreateSpriteImage("BoutiqueHero", stageBox, artPath, preserveAspect: true);
            var heroRt = UiKit.AnchorBottom((RectTransform)hero.transform, 52f, heroSz, heroSz);

            var anim = stageBox.gameObject.AddComponent<BoutiqueFloatAnim>();
            anim.PetRt = heroRt;
            anim.HaloRt = haloRt;
            anim.BaseY = 52f;

            // ── 3. 属性与局内祝福主题铭牌（彻底取代「只换外观不影响战力」！） ──
            var attrCard = UiKit.CreateSpriteImage("SkinAttrCard", container,
                $"images/ui/shop/shop_frame_{meta.ThemeKey}.png", preserveAspect: false, raycast: false, sliced: true);
            var acrt = UiKit.AnchorBottom((RectTransform)attrCard.transform, 396f, ContentW, 134f);

            string globalLine = owned
                ? $"✓ 收集增益已激活：全队攻击 +{meta.CollectAtkPct * 100:0.#}% · 全队生命 +{meta.CollectHpPct * 100:0.#}%（无需穿戴）"
                : $"◆ 拥有即生效（全局）：全队攻击 +{meta.CollectAtkPct * 100:0.#}% · 全队生命 +{meta.CollectHpPct * 100:0.#}%（无需穿戴）";
            var gTxt = UiKit.CreateText("GlobalStat", acrt, globalLine, 23,
                owned ? UiTheme.Hex(0x88F6CC) : UiTheme.Hex(0xFFE79C), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)gTxt.transform, 28f, 22f, ContentW - 56f, 38f);

            string perkLine = $"◆ 局内穿戴祝福【{meta.PerkName}】：{meta.PerkDesc} + 专属技能流光";
            var pTxt = UiKit.CreateText("PerkStat", acrt, perkLine, 23, UiTheme.Hex(0xEAF6F4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)pTxt.transform, 28f, 22f, ContentW - 56f, 38f);

            // ── 4. 5 套限定皮肤横向主题锦盒选品条 ──
            var strip = UiKit.CreateRect("SkinStrip", container);
            UiKit.AnchorBottom(strip, 226f, ContentW, 154f);
            float itemGap = 12f;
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
                var srt = UiKit.AnchorBottomLeft((RectTransform)slotBg.transform, sx, sel ? 8f : 0f, itemW, sel ? 146f : 136f);

                if (sel)
                {
                    var selRim = UiKit.CreateRoundedPanel("SelRim", srt, Color.clear, UiTheme.Hex(0xFFE580), 20, 3.6f);
                    UiKit.Stretch((RectTransform)selRim.transform, 2, 2, 2, 2);
                }

                var av = UiKit.CreateSpriteImage("Av", srt, !string.IsNullOrEmpty(item.PortraitPath) ? item.PortraitPath : item.BodyPath, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)av.transform, 14f, 84f, 84f);

                var nm = UiKit.CreateText("Nm", srt, item.Name, 22, sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xDCEAE8), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)nm.transform, 10f, itemW - 10f, 30f);

                if (itEq || itOwned || itTrial)
                {
                    string stTxt = itEq ? "穿戴" : (itTrial ? "试穿" : "已藏");
                    Color stCol = itEq ? UiTheme.Hex(0x1E8A6A) : (itTrial ? UiTheme.Hex(0xC87818) : UiTheme.Hex(0x2E5D76));
                    var stPill = UiKit.CreatePill("St", srt, stCol, UiTheme.Hex(0xFFF0B8), 1.4f);
                    var sprt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 8f, 8f, 64f, 26f);
                    var sl = UiKit.CreateText("L", sprt, stTxt, 22, Color.white, TextAnchor.MiddleCenter, false, true);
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

            // ── 5. 霓裳图鉴收集进度条（1 / 3 / 5 套点击直接领里程碑大奖！） ──
            var colBonus = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw, db);
            var colBar = UiKit.CreateRoundedPanel("SkinCollectionBar", container, UiTheme.Hex(0x0E222C, 0.94f), UiTheme.ChampagneGold, 20, 2.2f);
            var cbrt = UiKit.AnchorBottom((RectTransform)colBar.transform, 104f, ContentW, 106f);

            var colLbl = UiKit.CreateText("ColTitle", cbrt,
                $"霓裳图鉴 {colBonus.OwnedCount}/{colBonus.TotalCount}\n<size=22><color=#9AEAD0>全队攻血 +{colBonus.AtkPct * 100:0.#}%</color></size>",
                25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            colLbl.supportRichText = true;
            UiKit.AnchorTopLeft((RectTransform)colLbl.transform, 22f, 16f, 240f, 74f);

            for (int m = 0; m < ShopLiveOpsService.SkinMilestones.Length; m++)
            {
                var ms = ShopLiveOpsService.SkinMilestones[m];
                bool claimed = ShopLiveOpsService.IsSkinMilestoneClaimed(pd, m);
                bool ready = ShopLiveOpsService.CanClaimSkinMilestone(pd, m);
                string chipTxt = claimed ? $"✓ {ms.RequiredCount}套已领" : (ready ? $"领 {ms.RequiredCount}套奖!" : $"{ms.RequiredCount}套·{ms.Title}");
                Color chipBg = ready ? UiTheme.Gold : (claimed ? UiTheme.Hex(0x184C42) : UiTheme.Hex(0x18303B));
                Color chipFg = ready ? UiTheme.Hex(0x3D1E04) : (claimed ? UiTheme.Hex(0x9EF2D6) : UiTheme.Hex(0xC6DAD8));

                int capM = m;
                var mBtn = UiKit.CreateButton($"SkinMilestone_{m}", cbrt, chipTxt, chipBg, chipFg, 22, () =>
                {
                    if (ready)
                    {
                        var got = ShopLiveOpsService.ClaimSkinMilestone(pd, capM);
                        if (got.Ok)
                        {
                            AudioManager.PlaySfx("shop_purchase", 0.92f);
                            UiKit.ShowToast($"解锁【{ms.Title}】：{ms.BonusLabel}");
                            BuildScene();
                        }
                    }
                    else
                    {
                        UiKit.ShowToast($"集齐 {ms.RequiredCount} 套皮肤可领：{ms.BonusLabel}");
                    }
                }, cornerRadius: 16, addLabelOutline: false);
                UiKit.AnchorTopLeft((RectTransform)mBtn.transform, 272f + m * 204f, 22f, 192f, 62f);
            }

            // ── 6. 底部高对比双轨操作栏（免费试穿 1 局 / 灵玉直购 / 看广告免费领 / 穿戴卸下） ──
            var actBar = UiKit.CreateRect("SkinActionBar", container);
            UiKit.AnchorBottom(actBar, 4f, ContentW, 84f);

            if (owned)
            {
                if (equipped)
                {
                    var goBattle = UiKit.CreateActionButton("WearActiveBtn", actBar, "✓ 已穿戴 · 前往实战体验 ›", null, 632f, 78f, "success", () =>
                    {
                        _router.OpenHome();
                    }, fontSize: 28);
                    UiKit.AnchorBottomLeft((RectTransform)goBattle.transform, 0f, 3f, 632f, 78f);

                    var unequip = UiKit.CreateActionButton("UnequipBtn", actBar, "卸下外观", null, 238f, 78f, "cream", () =>
                    {
                        pd.EquipSkin(sk.PetId, null);
                        AnalyticsService.Instance.TrackSkinEquip(sk.Id, sk.PetId, false);
                        UiKit.ShowToast("已恢复原貌（图鉴全局加成依然生效）");
                        BuildScene();
                    }, fontSize: 25);
                    UiKit.AnchorBottomRight((RectTransform)unequip.transform, 0f, 3f, 238f, 78f);
                }
                else
                {
                    var wearBtn = UiKit.CreateActionButton("EquipSkinBtn", actBar, "立即穿戴（激活局内特效与祝福）", null, ContentW, 78f, "gold", () =>
                    {
                        pd.EquipSkin(sk.PetId, sk.Id);
                        AnalyticsService.Instance.TrackSkinEquip(sk.Id, sk.PetId, true);
                        AudioManager.PlaySfx("shop_purchase", 0.85f);
                        UiKit.ShowToast($"已换上【{sk.Name}】，进战斗即可见专属特效！");
                        BuildScene();
                    }, fontSize: 28);
                    UiKit.AnchorBottom((RectTransform)wearBtn.transform, 3f, ContentW, 78f);
                }
            }
            else
            {
                // 免费试穿 1 局 + 灵玉直购（新人窗内享 180 特惠！）+ 看广告免费领
                bool newbieDiscount = ShopLiveOpsService.IsNewbieOfferActive(pd, ShopLiveOpsService.NowMs()) && !ShopLiveOpsService.EnsureShopOps(pd.Raw).NewbieOfferClaimed;
                int effPrice = newbieDiscount ? ShopLiveOpsService.Config.NewbieSkinPriceLingyu : sk.PriceLingyu;

                string trialLbl = isTrialing ? "试穿中·去打1局" : (canTrial ? "免费试穿1局" : "已试穿");
                var trialBtn = UiKit.CreateActionButton("SkinTrialBtn", actBar, trialLbl, null, 234f, 78f,
                    (isTrialing || canTrial) ? "success" : "cream", () =>
                    {
                        if (isTrialing) { _router.OpenHome(); return; }
                        if (!canTrial) { UiKit.ShowToast("每套皮肤可免费试穿 1 局，已体验过啦"); return; }
                        if (ShopLiveOpsService.StartFreeTrial(pd, sk.Id))
                        {
                            AnalyticsService.Instance.TrackSkinEvent(sk.Id, "trial_start", sk.PetId);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"已开启【{sk.Name}】免费试穿 1 局！进战斗即可体验");
                            BuildScene();
                        }
                    }, enabled: (isTrialing || canTrial), fontSize: 25);
                UiKit.AnchorBottomLeft((RectTransform)trialBtn.transform, 0f, 3f, 234f, 78f);

                string buyLbl = newbieDiscount ? $"{effPrice} 灵玉(3.6折)" : $"{effPrice} 灵玉";
                var buyBtn = UiKit.CreateActionButton("SkinBuyLingyuBtn", actBar, buyLbl, null, 314f, 78f, "gold", () =>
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
                    if (res != "ok")
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast(res == "poor" ? "灵玉不足" : (res == "need_pet" ? "需先获得该灵宠" : "已拥有该外观"));
                        return;
                    }
                    AnalyticsService.Instance.TrackSkinBuy(sk.Id, sk.PriceLingyu, "lingyu", sk.PetId);
                    AudioManager.PlaySfx("shop_purchase", 0.92f);
                    UiKit.ShowToast($"已解锁并穿戴【{sk.Name}】，图鉴全局加成 +1.5%！");
                    BuildScene();
                }, fontSize: 25);
                UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 250f, 3f, 314f, 78f);

                var adBtn = UiKit.CreateActionButton("SkinAdBtn", actBar, $"▶ 广告领 {adWatched}/{adCost}", null, 310f, 78f, "gold", () =>
                {
                    if (_adBusy) return;
                    _adBusy = true;
                    GameCoroutineRunner.Run(WatchAdRoutine("skin_unlock", "skin_unlock", () =>
                    {
                        _adBusy = false;
                        string r = pd.NoteSkinAdWatch(sk.Id);
                        if (r == "owned")
                        {
                            AnalyticsService.Instance.TrackSkinBuy(sk.Id, adCost, "ad", sk.PetId);
                            AudioManager.PlaySfx("shop_purchase", 0.92f);
                            UiKit.ShowToast($"免费解锁并穿戴【{sk.Name}】，图鉴加成已生效！");
                        }
                        else if (r == "progress")
                        {
                            UiKit.ShowToast($"进度 +1（{pd.SkinAdWatchedCount(sk.Id)}/{adCost}），再看一次即永久拥有！");
                        }
                        BuildScene();
                    }, () => _adBusy = false));
                }, fontSize: 25);
                UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 3f, 310f, 78f);
            }
        }

        private void PlayBoutiqueSkillPreview(PetSkinDef sk, SkinVisualMeta meta)
        {
            if (_fxPreviewLayer == null) return;
            AudioManager.PlaySkill();
            AnalyticsService.Instance.TrackSkinEvent(sk.Id, "preview_fx", sk.PetId);
            Color fxCol = meta.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0xFF6638)
                : (meta.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x78E0FF)
                : (meta.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x64F2C8) : UiTheme.Hex(0xFFE068)));
            SceneFx.SpawnSparkBurst(_fxPreviewLayer, new Vector2(ContentCenterOffset, 180f), fxCol, 22);
            UiKit.ShowToast($"【{sk.Name}】局内触发「{meta.PerkName}」：{meta.PerkDesc}");
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 3: 「碎片」4 阶品质玉瓷奢华卡框 + 当前关卡弱点克制智能推荐
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildShardMarket(RectTransform root, float listTop, float botSafe, PlayerData pd, BalanceDatabase db)
        {
            var shop = db.Root.Economy.Shop;
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "ShardScroll",
                root,
                left: ContentLeft,
                bottom: botSafe + 20f,
                right: ContentRight,
                top: listTop,
                spacing: 18f,
                padding: new RectOffset(0, 0, 4, 36));

            // 1. 顶部智能克制推荐卡（直接贴合 00-体验目标 编队聪明感！）
            var (stageLbl, enemyEl, counterEl, recPets) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string enemyCn = BalanceDatabase.ElementNames.TryGetValue(enemyEl, out var ec) ? ec : "木";
            string counterCn = BalanceDatabase.ElementNames.TryGetValue(counterEl, out var cc) ? cc : "金";
            var recBanner = UiKit.CreateSpriteImage("CounterRecBanner", contentRt,
                "images/ui/shop/shop_frame_moon.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(recBanner, 146f);
            var rbrt = (RectTransform)recBanner.transform;

            var recOrb = UiKit.CreateSpriteImage("CounterOrb", rbrt, AssetLoader.OrbImagePath(counterEl), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)recOrb.transform, 24f, 34f, 78f, 78f);

            var rTitle = UiKit.CreateText("RecTitle", rbrt, $"推关克制推荐 · {stageLbl}", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)rTitle.transform, 118f, 24f, 520f, 38f);
            UiKit.AddOutline(rTitle, UiTheme.Hex(0x0A1426), 1.8f);

            string recPetName = recPets.Count > 0 ? recPets[0].Name : $"{counterCn}系灵宠";
            var rSub = UiKit.CreateText("RecSub", rbrt, $"敌方主属【{enemyCn}】→ 用【{counterCn}系】克制增伤 1.5倍！优先强化 {recPetName}",
                22, UiTheme.Hex(0xD2EEFF), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)rSub.transform, 118f, 24f, 540f, 54f);

            if (recPets.Count > 0)
            {
                var topRec = recPets[0];
                int rCost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(topRec.Rarity.ToString(), out int rc) ? rc : 600;
                var quickBuy = UiKit.CreateActionButton("QuickRecBuy", rbrt, $"补强 ×{shop.PackSize}", $"{rCost} 币", 204f, 84f, "gold", () =>
                {
                    if (!pd.BuyPetShardPack(topRec.Id)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵宠币不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.88f);
                    UiKit.ShowToast($"克制补强：{topRec.Name} +{shop.PackSize} 碎片！");
                    BuildScene();
                }, enabled: pd.Coins >= rCost, fontSize: 25);
                UiKit.AnchorTopRight((RectTransform)quickBuy.transform, 22f, 31f, 204f, 84f);
            }

            // 2. 鎏金通用万能碎片横幅（玄墨鎏金奢华横卡）
            var univCard = UiKit.CreateSpriteImage("UnivFeaturedCard", contentRt,
                "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(univCard, 146f);
            var urt = (RectTransform)univCard.transform;

            var uBag = UiKit.CreateSpriteImage("Bag", urt, "images/ui/icon/currency_shard.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)uBag.transform, 26f, 25f, 94f, 94f);

            var uTitle = UiKit.CreateText("UTitle", urt, $"通用万能碎片 ×{shop.UniversalPackSize}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)uTitle.transform, 138f, 26f, 460f, 42f);
            UiKit.AddOutline(uTitle, UiTheme.Hex(0x0B0C10), 1.8f);

            var uSub = UiKit.CreateText("USub", urt, $"当前持有 {pd.UniversalShards} · 可补齐任意稀有度灵宠升星缺口", 22, UiTheme.Hex(0xE8DEC2), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)uSub.transform, 138f, 26f, 490f, 36f);

            var uBtn = UiKit.CreateActionButton("BuyUnivBtn", urt, $"{shop.UniversalPackCost} 币", null, 204f, 70f, "gold", () =>
            {
                if (!pd.BuyUniversalShardPack()) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵宠币不足"); return; }
                AudioManager.PlaySfx("shop_purchase", 0.88f);
                UiKit.ShowToast($"通用碎片 +{shop.UniversalPackSize}");
                BuildScene();
            }, enabled: pd.Coins >= shop.UniversalPackCost, fontSize: 25);
            UiKit.AnchorTopRight((RectTransform)uBtn.transform, 22f, 38f, 204f, 70f);

            // 3. 2 列 4 阶品质分层定向碎片卡（R翠竹 / SR沧溟 / SSR紫霞 / UR尊皇金）
            var ownedIds = new List<string>(pd.OwnedPetIds);
            var pets = new List<PetDef>(ownedIds.Count);
            for (int i = 0; i < ownedIds.Count; i++)
            {
                var p = db.GetPet(ownedIds[i]);
                if (p != null) pets.Add(p);
            }
            pets.Sort((a, b) =>
            {
                bool aRec = a.Element == counterEl;
                bool bRec = b.Element == counterEl;
                if (aRec != bRec) return aRec ? -1 : 1;
                int rc = b.Rarity.CompareTo(a.Rarity);
                if (rc != 0) return rc;
                return pd.PetLevel(b.Id).CompareTo(pd.PetLevel(a.Id));
            });

            const float gapX = 18f;
            float cardW = (ContentW - gapX) * 0.5f;
            const float cardH = 384f;

            for (int i = 0; i < pets.Count; i += 2)
            {
                var row = CreateHorizontalRow($"ShardRow_{i / 2}", contentRt, cardH, gapX);
                BuildPetShardCard(row, pets[i], cardW, cardH, shop, pd, pets[i].Element == counterEl);
                if (i + 1 < pets.Count)
                    BuildPetShardCard(row, pets[i + 1], cardW, cardH, shop, pd, pets[i + 1].Element == counterEl);
                else
                {
                    var spacer = UiKit.CreateRect("Spacer", row);
                    var le = spacer.gameObject.AddComponent<LayoutElement>();
                    le.preferredWidth = cardW;
                    le.flexibleWidth = 1f;
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        private void BuildPetShardCard(RectTransform parent, PetDef pet, float cardW, float cardH, ShopEconomyConfig shop, PlayerData pd, bool isCounterRec)
        {
            int cost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(pet.Rarity.ToString(), out int c) ? c : 600;
            int shards = pd.PetShards(pet.Id);
            var need = pd.StarUpCost(pet.Id);
            string subStr = need.HasValue ? $"持有 {shards}/{need.Value} · ×{shop.PackSize}" : $"持有 {shards} · 满星";
            bool enoughForStar = need.HasValue && shards >= need.Value;

            string tierKey = pet.Rarity >= 4 ? "ur" : (pet.Rarity == 3 ? "ssr" : (pet.Rarity == 2 ? "sr" : "r"));
            var card = UiKit.CreateSpriteImage($"Shard_{pet.Id}", parent, $"images/ui/shop/shop_shard_{tierKey}.png", preserveAspect: false, raycast: true, sliced: true);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.preferredWidth = cardW;
            le.flexibleWidth = 1f;
            le.preferredHeight = cardH;
            var crt = (RectTransform)card.transform;

            var capPet = pet;
            UiKit.AttachScrollSafeClick(card.gameObject, () => ShowPetInfoPopup(capPet), pressScale: false);

            if (isCounterRec)
            {
                BuildValueTag(crt, "new", "克制推荐", cardW - 134f, 14f, 120f, 36f, fontSize: 22);
            }

            const float avSize = 152f;
            const float avTop = 24f;
            var av = UiKit.CreateSpriteImage("Av", crt, AssetLoader.PetAvatarPath(pet.Id, pd.PetStar(pet.Id), pd.EffectiveSkinOf(pet.Id)), preserveAspect: true);
            UiKit.AnchorTop((RectTransform)av.transform, avTop, avSize, avSize);

            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 52f);
            UiKit.AnchorTopLeft(rb, 18f, 16f, rb.sizeDelta.x, rb.sizeDelta.y);

            string dispName = pet.Name ?? pet.Id;
            if (dispName.Length > 5) dispName = dispName.Substring(0, 5) + "…";
            float rowW = Mathf.Min(cardW - 32f, 34f + dispName.Length * 31f);
            var nameRow = UiKit.CreateRect("NameRow", crt);
            UiKit.AnchorTop(nameRow, 184f, rowW, 38f);
            var orb = UiKit.CreateSpriteImage("Orb", nameRow, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 0f, 5f, 28f, 28f);
            var nm = UiKit.CreateText("Nm", nameRow, dispName, 28, UiTheme.TextMain, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 34f, 0f, rowW - 34f, 38f);

            var roleBadge = UiKit.CreateRoleBadge(crt, pet.Role, height: 32f, fontSize: 22);
            UiKit.AnchorTop(roleBadge, 226f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            var sub = UiKit.CreateText("Sub", crt, subStr, 22,
                enoughForStar ? UiTheme.Hex(0x8A4E08) : UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 264f, cardW - 28f, 30f);

            string capId = pet.Id;
            var buyBtn = UiKit.CreateActionButton("BuyBtn", crt, $"{cost} 币", null, 244f, 64f,
                pd.Coins >= cost ? "gold" : "cream", () =>
                {
                    if (!pd.BuyPetShardPack(capId))
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast("灵宠币不足");
                        return;
                    }
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast($"{capPet.Name} +{shop.PackSize} 碎片");
                    BuildScene();
                }, enabled: pd.Coins >= cost, fontSize: 25);
            UiKit.AnchorBottom((RectTransform)buyBtn.transform, 22f, 244f, 64f);
        }

        // ═══════════════════════════════════════════════════════════════════════════════
        // TAB 4: 「宝库」通天塔印记宝库（消灭 60% 留白：顶置每周通天秘匣 + 双列精品架）
        // ═══════════════════════════════════════════════════════════════════════════════

        private void BuildHonorVault(RectTransform root, float listTop, float botSafe, PlayerData pd, BalanceDatabase db)
        {
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var exchanges = db.Root.Tower?.Exchanges;

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "HonorScroll",
                root,
                left: ContentLeft,
                bottom: botSafe + 20f,
                right: ContentRight,
                top: listTop,
                spacing: 20f,
                padding: new RectOffset(0, 0, 4, 36));

            // 1. 顶部玄墨鎏金「每周通天秘匣」大横幅（含 20层8折 / 50层7折荣誉折扣）
            int bestFloor = pd.Raw.Tower.BestFloor;
            int treasureCost = ShopLiveOpsService.WeeklyTowerTreasureCost(pd);
            double disc = ShopLiveOpsService.TowerDiscountFactor(pd);
            string discTag = disc <= 0.71 ? "50层荣耀 7折" : (disc <= 0.81 ? "20层荣耀 8折" : "本周限 1 次");

            var vaultCard = UiKit.CreateSpriteImage("WeeklyTowerVault", contentRt,
                "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(vaultCard, 294f);
            var vrt = (RectTransform)vaultCard.transform;

            BuildValueTag(vrt, "limit", discTag, 20f, 18f, 204f, 44f);

            var chestHalo = UiKit.CreateImage("ChestHalo", vrt, new Color(1f, 0.84f, 0.36f, 0.44f));
            chestHalo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorTopLeft((RectTransform)chestHalo.transform, 24f, 68f, 188f, 188f);
            var chestIc = UiKit.CreateSpriteImage("Chest", vrt, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)chestIc.transform, 42f, 84f, 152f, 152f);

            var vt = UiKit.CreateText("VaultTitle", vrt, "通天秘匣 · 周限至尊礼", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)vt.transform, 224f, 26f, 620f, 44f);
            UiKit.AddOutline(vt, UiTheme.Hex(0x090A0E), 2.0f);

            var vs = UiKit.CreateText("VaultSub", vrt, "内含：万能碎片 ×25 · 灵玉 ×80 · 召唤券 ×1\n登顶 20 层享 8 折 · 登顶 50 层享 7 折（当前最高第 " + bestFloor + " 层）",
                22, UiTheme.Hex(0xE8DEC4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)vs.transform, 224f, 82f, 636f, 76f);

            bool canBuyVault = !ops.WeeklyTowerBoxClaimed && pd.Raw.Tower.Coins >= treasureCost;
            var vBtn = UiKit.CreateActionButton("BuyWeeklyVaultBtn", vrt,
                ops.WeeklyTowerBoxClaimed ? "✓ 本周已兑换" : $"{treasureCost} 印记兑换", null, 310f, 70f,
                canBuyVault ? "gold" : "cream", () =>
                {
                    if (ops.WeeklyTowerBoxClaimed) { UiKit.ShowToast("本周通天秘匣已兑换"); return; }
                    var r = ShopLiveOpsService.BuyWeeklyTowerTreasure(pd);
                    if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("登塔印记不足"); return; }
                    AudioManager.PlaySfx("shop_purchase", 0.92f);
                    UiKit.ShowToast("开启通天秘匣：万能碎片 +25 · 灵玉 +80 · 召唤券 +1！");
                    BuildScene();
                }, enabled: canBuyVault, fontSize: 25);
            UiKit.AnchorBottomLeft((RectTransform)vBtn.transform, 224f, 24f, 310f, 70f);

            // 2. 每日登塔印记兑换：三列精品立式玉瓷礼盒（消除下半屏空洞！）
            var dayLbl = UiKit.CreateText("HonorDayLbl", contentRt, "◆  每日印记精选兑换 · 零点刷新  ◆", 25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.SetLayoutHeight(dayLbl, 38f);
            UiKit.AddOutline(dayLbl, UiTheme.Hex(0x09161C), 1.8f);

            if (exchanges != null && exchanges.Count > 0)
            {
                var exRow = CreateHorizontalRow("HonorGridRow", contentRt, 388f, 18f);
                float colW = (ContentW - 18f * (exchanges.Count - 1)) / exchanges.Count;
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
                    BuildDailyTierBox(exRow, $"Honor_{ex.Id}", st, "value", $"今日余 {left}/{ex.DailyLimit}",
                        amountStr, rewIcon, "登塔印记专属\n即时到账零延迟",
                        left > 0 ? $"{ex.Cost} 印记" : "✓ 已售罄", canBuy, colW, () =>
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

            // 3. 底部登塔激励引导卡（青玉鎏金风格框）
            var tipCard = UiKit.CreateSpriteImage("HonorTipCard", contentRt, "images/ui/shop/shop_frame_jade.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(tipCard, 152f);
            var htrt = (RectTransform)tipCard.transform;

            var hTitle = UiKit.CreateText("T", htrt, "爬塔越高 · 印记越丰 · 秘匣折扣越低", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 28f, 24f, 580f, 40f);
            var hSub = UiKit.CreateText("S", htrt, $"当前通天塔最高纪录：第 {bestFloor} 层（持有 {pd.Raw.Tower.Coins} 印记）", 22, UiTheme.Hex(0xCBEAE4), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)hSub.transform, 28f, 24f, 580f, 36f);

            var goTower = UiKit.CreateActionButton("GoTowerBtn", htrt, "前往登塔 ›", null, 214f, 68f, "gold", () =>
            {
                _router.OpenTower();
            }, fontSize: 25);
            UiKit.AnchorTopRight((RectTransform)goTower.transform, 24f, 42f, 214f, 68f);

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        // ════════════ 通用组件与弹窗（灵宠信息浮层 / 激励广告安全协程 / 价值角标） ════════════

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

        private static void BuildValueTag(RectTransform parent, string kind, string text, float x, float y, float w, float h, int fontSize = 22)
        {
            var tag = UiKit.CreateSpriteImage("ValTag", parent, $"images/ui/shop/shop_tag_{kind}.png", preserveAspect: false, raycast: false, sliced: true);
            var trt = UiKit.AnchorTopLeft((RectTransform)tag.transform, x, y, w, h);
            var lb = UiKit.CreateText("T", trt, text, fontSize, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)lb.transform, 10, 2, 10, 2);
            UiKit.AddOutline(lb, UiTheme.Hex(0x1E0806, 0.90f), 1.6f);
        }

        private System.Collections.IEnumerator WatchAdRoutine(string placementId, string adUnit, Action onSuccess, Action onCancel)
        {
            var task = PlatformService.ShowRewardedAdAsync(placementId, adUnit);
            while (!task.IsCompleted) yield return null;
            if (this == null) yield break;
            bool ok = !task.IsFaulted && task.Result;
            if (ok) onSuccess?.Invoke();
            else
            {
                onCancel?.Invoke();
                UiKit.ShowToast("广告未完整观看，本次未发放奖励");
            }
        }

        private void ShowPetInfoPopup(PetDef pet)
        {
            if (_popupLayer == null || pet == null) return;
            var pd = PlayerData.Instance;
            UiKit.ClearChildren(_popupLayer);
            _popupLayer.gameObject.SetActive(true);

            Action close = () =>
            {
                if (_popupLayer != null) { UiKit.ClearChildren(_popupLayer); _popupLayer.gameObject.SetActive(false); }
            };

            var scrim = UiKit.CreateButton("Scrim", _popupLayer, "", UiTheme.DarkOverlay, Color.white, 24, close);
            UiKit.Stretch((RectTransform)scrim.transform);

            string tierKey = pet.Rarity >= 4 ? "ur" : (pet.Rarity == 3 ? "ssr" : (pet.Rarity == 2 ? "sr" : "r"));
            var panel = UiKit.CreateSpriteImage("PetInfoCard", _popupLayer, $"images/ui/shop/shop_shard_{tierKey}.png", preserveAspect: false, raycast: true, sliced: true);
            var crt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 16f, 820f, 740f);

            var closeBtn = UiKit.CreateCloseButton(crt, close);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 16f, 16f, 76f, 76f);

            int star = pd.IsOwned(pet.Id) ? pd.PetStar(pet.Id) : 1;
            var body = UiKit.CreateSpriteImage("Hero", crt, AssetLoader.PetShowcasePath(pet.Id, star, pd.EffectiveSkinOf(pet.Id)), preserveAspect: true);
            UiKit.AnchorTop((RectTransform)body.transform, 40f, 280f, 280f);

            var nm = UiKit.CreateText("Name", crt, pet.Name, 36, UiTheme.TextMain, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)nm.transform, 336f, 640f, 48f);

            var skill = SkillEngine.SkillForPet(pet, star, pd.IsOwned(pet.Id) ? pd.PetLevel(pet.Id) : 1, BalanceDatabase.Instance);
            string skTitle = skill != null ? $"主动技 · {skill.Name}（冷却 {skill.Cd} 回合）" : "专属灵技";
            var st = UiKit.CreateText("SkTitle", crt, skTitle, 26, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)st.transform, 404f, 720f, 38f);

            string skDesc = skill != null && !string.IsNullOrEmpty(skill.Desc) ? skill.Desc : "灵宠专属五行奥义，搭配克制阵容发挥奇效。";
            var sd = UiKit.CreateText("SkDesc", crt, skDesc, 24, UiTheme.TextSub, TextAnchor.UpperCenter, false, false);
            UiKit.AnchorTop((RectTransform)sd.transform, 456f, 720f, 150f);

            var goDetail = UiKit.CreateActionButton("GoDetailBtn", crt, "前往养成详情 ›", null, 360f, 72f, "gold", () =>
            {
                close();
                _router.OpenPetDetail(pet.Id, () => _router.OpenShop("shard", _onBack), preview: !pd.IsOwned(pet.Id));
            }, fontSize: 26);
            UiKit.AnchorBottom((RectTransform)goDetail.transform, 36f, 360f, 72f);
        }
    }
}
