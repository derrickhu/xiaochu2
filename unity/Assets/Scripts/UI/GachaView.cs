using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>花瓣、法阵、悬浮灵符与流光扫光持续动画（用于抽卡主台、五幕仪式与结算层）。</summary>
    public sealed class GachaFxTicker : MonoBehaviour
    {
        public RectTransform Rays;
        public RectTransform SecondaryRing;
        public RectTransform FloorSeal;
        public RectTransform AuraPulse;
        public readonly List<(RectTransform rt, float baseY, float amp, float phase)> FloatCards =
            new List<(RectTransform, float, float, float)>();
        public readonly List<(RectTransform rt, float vy, float vx, float rotSpeed, float minY, float maxY)> Petals =
            new List<(RectTransform, float, float, float, float, float)>();
        public readonly List<(RectTransform rt, float speed, float halfSpan)> Sheens =
            new List<(RectTransform, float, float)>();

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            if (Rays != null) Rays.Rotate(0f, 0f, -dt * 12f);
            if (SecondaryRing != null) SecondaryRing.Rotate(0f, 0f, dt * 18f);
            if (FloorSeal != null) FloorSeal.Rotate(0f, 0f, dt * 26f);
            if (AuraPulse != null)
            {
                float s = 1f + Mathf.Sin(now * 2.4f) * 0.06f;
                AuraPulse.localScale = new Vector3(s, s, 1f);
            }
            for (int i = 0; i < FloatCards.Count; i++)
            {
                var fc = FloatCards[i];
                if (fc.rt == null || !fc.rt.gameObject.activeInHierarchy) continue;
                var pos = fc.rt.anchoredPosition;
                pos.y = fc.baseY + Mathf.Sin(now * 2.6f + fc.phase) * fc.amp;
                fc.rt.anchoredPosition = pos;
            }
            for (int i = 0; i < Petals.Count; i++)
            {
                var p = Petals[i];
                if (p.rt == null) continue;
                var pos = p.rt.anchoredPosition;
                pos.y -= p.vy * dt;
                pos.x += Mathf.Sin(now * 1.6f + i) * p.vx * dt;
                if (p.vy > 0f && pos.y < p.minY)
                {
                    pos.y = p.maxY;
                    pos.x = ((i * 197) % 980) - 490f;
                }
                else if (p.vy < 0f && pos.y > p.maxY)
                {
                    pos.y = p.minY;
                    pos.x = ((i * 197) % 980) - 490f;
                }
                p.rt.anchoredPosition = pos;
                p.rt.Rotate(0f, 0f, p.rotSpeed * dt);
            }
            for (int i = 0; i < Sheens.Count; i++)
            {
                var sh = Sheens[i];
                if (sh.rt == null) continue;
                float cycle = Mathf.Repeat(now * sh.speed + i * 0.37f, 2.4f);
                float x = cycle < 1f ? Mathf.Lerp(-sh.halfSpan, sh.halfSpan, cycle) : -sh.halfSpan * 2.2f;
                sh.rt.anchoredPosition = new Vector2(x, 0f);
            }
        }
    }

    /// <summary>
    /// 灵宠召唤页（Tier-0 电影级国风仙侠五幕召唤仪式 · 光学 Additive 流光 + 活态青玉灵蛋碎裂 + 精工浮雕卡系）：
    /// - 活态灵台主界：云海金蛋背景叠加 Additive 纤毫星仪法阵 + 呼吸光晕 + 钻石星尘微粒
    /// - Act I  星穹启阵与灵蛋觉醒（0.00–0.66s）：切入深邃星夜云台，独立青玉鎏金灵蛋浮空呼吸蓄能 + 透视地阵 + 丝绸星漩 + 28 枚钻石星尘向心汇聚
    /// - Act II 灵蛋实体震裂与逆袭天雷（0.66–1.54s）：灵蛋本体受压微震/弹性伸缩 + 贴合蛋廓的白热光裂 + 变形宽银幕光晕；SSR/UR 触发「0.07s 寂静顿帧 → 九霄天雷劈落 + 双环冲击波 → 变彩升华」
    /// - Act III 灵蛋爆裂与碎壳飞溅（1.54–2.10s）：灵蛋实体碎裂为 16 片带重力旋转的真实青玉金边蛋壳碎片 + 无黑边九霄光柱 + 变形星爆闪耀
    /// - Act IV 十星陨落、浮雕灵符翻面与绝世剪影揭晓：双层白热核 Additive 彗星划弧落阵触发冲击波环 → 精工浮雕暗玉鎏金灵符卡背悬空轻浮 → 3D 扫光翻面 → SSR/UR 剪影瞬闪接全身高清立绘大特写
    /// - Act V  庆典汇总屏：四阶精工浮雕金属卡框（青玉R / 银蓝宝石SR / 紫微玫瑰金SSR / 御龙鎏金UR）+ 手绘四阶意境画底 + Additive 晶钻扫光
    /// </summary>
    public sealed class GachaView : MonoBehaviour
    {
        private const string CeremonyBgPath = "images/fx/gacha/gacha_ceremony_bg.jpg";
        private const string EggHeroPath = "images/fx/gacha/gacha_egg_hero.png";
        private const string FxMandalaPath = "images/fx/gacha/fx_gacha_mandala.png";
        private const string FxBurstPath = "images/fx/gacha/fx_gacha_burst.png";
        private const string FxMeteorPath = "images/fx/gacha/fx_gacha_meteor.png";
        private const string FxCrackPath = "images/fx/gacha/fx_gacha_crack.png";
        private const string FxVortexPath = "images/fx/gacha/fx_gacha_vortex.png";
        private const string FxPillarPath = "images/fx/gacha/fx_gacha_pillar.png";
        private const string FxSkyBoltPath = "images/fx/gacha/fx_gacha_skybolt.png";
        private const string FxShockRingPath = "images/fx/gacha/fx_gacha_shockring.png";
        private const string FxMotePath = "images/fx/gacha/fx_gacha_mote.png";
        private const string CardBackPath = "images/fx/gacha/gacha_card_back.png";
        private const string FxLotusPath = "images/fx/fx_aaa_wood_lotus.png";
        private static readonly string[] FxShardPaths =
        {
            "images/fx/gacha/fx_gacha_shard_0.png",
            "images/fx/gacha/fx_gacha_shard_1.png",
            "images/fx/gacha/fx_gacha_shard_2.png",
            "images/fx/gacha/fx_gacha_shard_3.png",
        };

        /// <summary>创建光学 Additive 叠加光效精灵（纯白光学 Alpha 贴图 × 品质色，零黑框零浊紫）。</summary>
        private static Image CreateAdditiveFxImage(string name, Transform parent, string spritePath, Color color, bool preserveAspect = true)
        {
            var img = UiKit.CreateSpriteImage(name, parent, spritePath, preserveAspect: preserveAspect);
            img.color = color;
            var addMat = BattleMaterials.Additive;
            if (addMat != null) img.material = addMat;
            return img;
        }

        /// <summary>创建光学 Additive 径向灵韵光晕。</summary>
        private static Image CreateAdditiveAuraImage(string name, Transform parent, Color color)
        {
            var img = UiKit.CreateImage(name, parent, color);
            img.sprite = UiSprites.SoftRadialAura();
            var addMat = BattleMaterials.Additive;
            if (addMat != null) img.material = addMat;
            return img;
        }

        private IAppRouter _router;
        private RectTransform _resultLayer;
        private Coroutine _revealCo;
        private bool _skipRequested;
        private bool _spotlightTapContinue;
        private int _ceremonyCounter;

        public void Init(IAppRouter router)
        {
            _router = router;
            BuildScene();
        }

        public void Refresh() => BuildScene();

        // ═══════════ 品质视觉色阶（严格与全游 rarity_r/sr/ssr/ur 角标与图鉴 100% 统一） ═══════════

        private static string TierAssetKey(int rarity)
        {
            switch (rarity)
            {
                case 4: return "ur";
                case 3: return "ssr";
                case 2: return "sr";
                default: return "r";
            }
        }

        private static string TierCardBgPath(int rarity) => $"images/fx/gacha/gacha_card_bg_{TierAssetKey(rarity)}.png";
        private static string TierCardFramePath(int rarity) => $"images/fx/gacha/gacha_card_frame_{TierAssetKey(rarity)}.png";

        private static Color TierPrimaryColor(int rarity)
        {
            switch (rarity)
            {
                case 4: return UiTheme.Hex(0xFF9822); // UR  传说橙金（与 rarity_ur 橙金一致）
                case 3: return UiTheme.Hex(0xBA6CFF); // SSR 紫微紫（与 rarity_ssr 紫色一致）
                case 2: return UiTheme.Hex(0x46A6FF); // SR  星海蓝（与 rarity_sr 蓝色一致）
                default: return UiTheme.Hex(0x4AD080); // R   翠玉绿（与 rarity_r 绿色一致）
            }
        }

        private static Color TierSecondaryColor(int rarity)
        {
            switch (rarity)
            {
                case 4: return UiTheme.Hex(0xFFE46B); // UR  炽金高光
                case 3: return UiTheme.Hex(0xF0BAFF); // SSR 紫韵高光
                case 2: return UiTheme.Hex(0x9ED8FF); // SR  星蓝高光
                default: return UiTheme.Hex(0x9BF8C2); // R   碧玉高光
            }
        }

        private static string TierBannerTitle(int rarity)
        {
            switch (rarity)
            {
                case 4: return "◆  传说降临 · UR 绝世仙灵  ◆";
                case 3: return "◆  仙品降临 · SSR 灵兽结缘  ◆";
                case 2: return "◆  星灵现世 · SR 结缘  ◆";
                default: return "◆  仙缘初结 · R 灵宠  ◆";
            }
        }

        private void BuildScene()
        {
            if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var gCfg = db.Root.Economy.Gacha;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            // 1. 等比 Cover 云巅金蛋灵台背景 + 活态呼吸法阵与上浮星粒
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            BuildIdleAltarAmbientFx(root);

            // 2. 顶栏丝滑羽化墨青幕 + 青玉返回钮 + 居中墨玉鎏金「灵宠召唤」牌匾
            float headerY = topSafe + 68f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x0A1B23, 0.56f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 148f);

            UiKit.CreateBackButton(root, () => _router.OpenHome(), headerY);

            var plaque = UiKit.CreateNamePlaque("HeaderPlaque", root, "灵宠召唤", plate: "scene", width: 480f, height: 102f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 51f, 480f, 102f);

            // 3. 灵玉 / 召唤券胶囊（统一 1 张召唤券 = 1 抽，10 张 = 1 次十连）
            float chipTop = headerY + 62f;
            if (pd.Tickets > 0)
            {
                var lyChip = ChromeWidgets.BuildCurrencyChip(root, "images/ui/icon/currency_lingyu.png", ChromeWidgets.FormatNum(pd.Lingyu), 246f,
                    () => _router.OpenOverlay(OverlayKind.CurrencySource, "lingyu"));
                UiKit.AnchorTop(lyChip, chipTop, 246f, 64f, -136f);

                var tkChip = ChromeWidgets.BuildCurrencyChip(root, "images/ui/icon/currency_ticket.png", $"{pd.Tickets} 张", 226f, null, showPlus: false);
                UiKit.AnchorTop(tkChip, chipTop, 226f, 64f, 130f);
            }
            else
            {
                var lyChip = ChromeWidgets.BuildCurrencyChip(root, "images/ui/icon/currency_lingyu.png", ChromeWidgets.FormatNum(pd.Lingyu), 262f,
                    () => _router.OpenOverlay(OverlayKind.CurrencySource, "lingyu"));
                UiKit.AnchorTop(lyChip, chipTop, 262f, 64f);
            }

            bool firstSummonHook = pd.Tickets > 0
                && !pd.IsTutorialDone("firstSummonGuarantee")
                && pd.NormalStagesClearedCount() <= 2;

            // 4. 统一深墨青玉保底 & UP 情报舱（首抽新手期隐藏 4 行复杂保底/天井/UP 规则，替换为单行极简行动指引框！）
            if (firstSummonHook)
            {
                GuideOverlays.ShowPersistentTaskBanner(
                    root,
                    "点击金蛋，<color=#A82814>免费领首只 SSR</color>！",
                    anchorTop: true,
                    topOffset: chipTop + 88f,
                    maxWidth: 660f);
            }
            else
            {
                int ssrLeft = Math.Max(1, gCfg.PitySsr - pd.Raw.GachaSinceHigh);
                int urLeft = Math.Max(1, gCfg.PityUr - pd.Raw.GachaSinceUr);
                float pityRatio = Mathf.Clamp01((float)pd.Raw.GachaSinceHigh / Math.Max(1, gCfg.PitySsr));

                var banner = db.Root.GachaBanner;
                bool hasBanner = banner != null && !string.IsNullOrEmpty(banner.FeaturedUr);
                float pityCardH = hasBanner ? 240f : 168f;
                var pityCard = UiKit.CreateRoundedPanel(
                    "PityDeck",
                    root,
                    new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.86f),
                    UiTheme.ChampagneGold,
                    24,
                    2.2f);
                var pcrt = UiKit.AnchorTop((RectTransform)pityCard.transform, chipTop + 76f, 976f, pityCardH);

                var pityTxt = UiKit.CreateText("PityTxt", pcrt,
                    $"距离 <color=#DFA8FF>SSR</color> 灵宠必出还差 <color=#FFD66B>{ssrLeft}</color> 抽",
                    36, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, false, true);
                pityTxt.supportRichText = true;
                UiKit.AnchorTop((RectTransform)pityTxt.transform, 14f, 900f, 44f);

                var pityBar = UiKit.CreateFramedProgressBar("PityBar", pcrt, 820f, 48f, pityRatio, UiTheme.ChampagneGold, out _);
                UiKit.AnchorTop(pityBar, 64f, 820f, 48f);

                var urSub = UiKit.CreateText("UrSub", pcrt, $"十连必出 SR 或以上 · UR 天井还差 {urLeft} 抽", 30, UiTheme.Hex(0xC6E0DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)urSub.transform, 118f, 900f, 38f);

                if (hasBanner)
                {
                    var upPet = db.GetPet(banner.FeaturedUr);
                    int pct = Mathf.RoundToInt((float)(banner.FeaturedTierShare * 100.0));
                    int ssrCnt = banner.FeaturedSsr != null ? banner.FeaturedSsr.Count : 0;
                    string upLine = ssrCnt > 0
                        ? $"◆ 本期 UP：{upPet?.Name ?? banner.FeaturedUr} {pct}% · {ssrCnt} SSR 同步提升"
                        : $"◆ 本期 UP：{upPet?.Name ?? banner.FeaturedUr} {pct}%";
                    var upPill = UiKit.CreatePill("UpRateBg", pcrt, UiTheme.Hex(0x163E38, 0.94f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.72f), 1.6f);
                    var uprt = UiKit.AnchorBottom((RectTransform)upPill.transform, 10f, 924f, 64f);
                    var upTxt = UiKit.CreateText("UpRate", uprt, upLine, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)upTxt.transform, 18f, 9f, 650f, 46f);

                    // 当期 UP 满配 UR 0 体力免费试玩关（首通送 1 召唤券 + 50 灵玉，开局满充能爽放绝技！）
                    string bannerId = GachaTrialService.ResolveActiveBannerId(db);
                    bool trialClaimed = pd.IsGachaTrialClaimed(bannerId);
                    string trialLabel = trialClaimed ? "满配试玩" : "试玩+1券";
                    var trialBtn = UiKit.CreateWarmGoldCtaButton("UpTrialBtn", uprt, trialLabel, 224f, 56f, () =>
                    {
                        AudioManager.PlayUiClick();
                        var st = GachaTrialService.BuildAndRegisterTrialStage(db);
                        _router.OpenBattle(new BattleLaunchContext { Mode = "trial", StageId = st.Id });
                    }, fontSize: 30);
                    UiKit.AnchorTopRight((RectTransform)trialBtn.transform, 6f, 4f, 224f, 56f);
                }
            }

            // 5. 中央敞开金蛋点按热区 + 暖金引导字
            var eggHit = UiKit.CreateImage("EggTapHit", root, new Color(0, 0, 0, 0), raycast: true);
            UiKit.AnchorCenter((RectTransform)eggHit.transform, 0f, -10f, 480f, 560f);
            var eggBtn = eggHit.gameObject.AddComponent<Button>();
            eggBtn.targetGraphic = eggHit;
            eggBtn.transition = Selectable.Transition.None;
            eggHit.gameObject.AddComponent<PressScaleFeedback>();
            eggBtn.onClick.AddListener(() => DoPull(1, free: false));

            if (!firstSummonHook)
            {
                var eggHint = UiKit.CreateText("EggHint", root, "轻触灵蛋 · 启阵唤仙", 44, UiTheme.Hex(0xFFE68A), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorBottom((RectTransform)eggHint.transform, 392f + botSafe, 820f, 60f);
                UiKit.AddOutline(eggHint, UiTheme.Hex(0x2A1806), 2.8f);
                UiKit.AddShadow(eggHint, UiTheme.Hex(0x120A02, 0.78f), 0f, -4f);
            }

            if (firstSummonHook)
            {
                // 首抽专属聚光玉环 + 翠袖玉手直指金蛋，零迷路一触即发！
                var eggRing = UiKit.CreateSpriteImage("FirstSummonEggRing", root, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                UiKit.AnchorCenter(eggRing.rectTransform, 0f, -10f, 340f, 340f);
                eggRing.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 16f;
                GuideOverlays.CreateSculptedPointerHand(root, new Vector2(88f, -42f), size: 132f, anchorBottom: false, animateTap: true);
            }

            // 6. 底部按钮（首抽期仅留居中唯一「免费首抽」大金钮，彻底消除十连/广告干扰！）
            int freeAdLeft = pd.AdRemainingToday("free_gacha_pull");
            if (!firstSummonHook && freeAdLeft > 0)
            {
                Backend.AnalyticsService.Instance.TrackAdEntryShow("free_gacha_pull", "rewarded",
                    new Dictionary<string, object> { ["entry"] = "gacha_altar" });
                var adBtn = UiKit.CreateShopPillButton(
                    "FreeAdPull", root, $"看视频免费单抽 · 今日剩 {freeAdLeft} 次", "ad",
                    616f, 96f, async () =>
                    {
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("free_gacha_pull");
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("广告未看完，未触发免费召唤"); return; }
                        if (!pd.ConsumeAdUsage("free_gacha_pull")) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("今日免费召唤次数已用完"); return; }
                        DoPull(1, free: true);
                    }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 33);
                UiKit.AnchorBottom((RectTransform)adBtn.transform, 258f + botSafe, 616f, 96f);
            }

            var singleCost = GachaService.ResolvePullCost(1, pd.Tickets, pd.Lingyu, gCfg.SingleCost, gCfg.TenCost);
            string singleSub = firstSummonHook ? "首抽必出强力 SSR" : FormatPullCostSub(1, singleCost, pd.Tickets, gCfg.SingleCost, gCfg.TenCost);
            float singleW = firstSummonHook ? 560f : 460f;
            float singleOffX = firstSummonHook ? 0f : -244f;
            var singleBtn = UiKit.CreateActionButton(
                "SinglePull", root, firstSummonHook ? "免费首抽" : "单抽", singleSub,
                singleW, 174f, firstSummonHook ? "gold" : "success", () => DoPull(1, free: false), enabled: singleCost.CanAfford, fontSize: 44, playDefaultClick: false);
            var singleBtnRt = UiKit.AnchorBottom((RectTransform)singleBtn.transform, 48f + botSafe, singleW, 174f, singleOffX);
            if (firstSummonHook && singleCost.CanAfford)
            {
                UiKit.AttachSheenSweep(singleBtnRt, new Color(1.00f, 0.96f, 0.72f, 0.36f), periodSec: 2.6f, sweepSec: 0.72f);
            }

            if (!firstSummonHook)
            {
                var tenCost = GachaService.ResolvePullCost(10, pd.Tickets, pd.Lingyu, gCfg.SingleCost, gCfg.TenCost);
                string tenSub = FormatPullCostSub(10, tenCost, pd.Tickets, gCfg.SingleCost, gCfg.TenCost);
                var tenBtn = UiKit.CreateActionButton(
                    "TenPull", root, "十连", tenSub,
                    460f, 174f, "gold", () => DoPull(10, free: false), enabled: tenCost.CanAfford, fontSize: 44, playDefaultClick: false);
                var tenBtnRt = UiKit.AnchorBottom((RectTransform)tenBtn.transform, 48f + botSafe, 460f, 174f, 244f);
                if (tenCost.CanAfford)
                {
                    UiKit.AttachSheenSweep(tenBtnRt, new Color(1.00f, 0.96f, 0.72f, 0.34f), periodSec: 3.2f, sweepSec: 0.75f);
                }
            }

            // 7. 结算与五幕仪式浮层
            _resultLayer = UiKit.CreateRect("ResultLayer", root);
            UiKit.Stretch(_resultLayer);
            _resultLayer.gameObject.SetActive(false);
        }

        private void BuildIdleAltarAmbientFx(RectTransform root)
        {
            var ambient = UiKit.CreateRect("IdleAltarAmbientFx", root);
            UiKit.Stretch(ambient);

            // 光学 Additive 呼吸暖金灵晕（轻盈通透，不遮挡云海金蛋）
            var aura = CreateAdditiveAuraImage("AltarAura", ambient, new Color(1.00f, 0.88f, 0.54f, 0.24f));
            var auraRt = UiKit.AnchorCenter((RectTransform)aura.transform, 0f, -14f, 680f, 680f);

            // 纤毫通透星仪莲台光环（中空环体，零浊色遮挡）
            var mandala = CreateAdditiveFxImage("AltarMandala", ambient, FxMandalaPath, new Color(1.00f, 0.94f, 0.74f, 0.34f));
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, -14f, 680f, 680f);

            var fx = ambient.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = mandalaRt;
            fx.AuraPulse = auraRt;

            // 16 枚自云台缓缓升腾的璀璨钻石星尘
            for (int i = 0; i < 16; i++)
            {
                Color mc = i % 2 == 0
                    ? new Color(1.00f, 0.93f, 0.68f, 0.58f + (i % 3) * 0.14f)
                    : new Color(0.62f, 0.98f, 0.88f, 0.50f + (i % 3) * 0.14f);
                var mote = CreateAdditiveFxImage($"Mote_{i}", ambient, FxMotePath, mc);
                float sz = 16f + (i % 4) * 7f;
                float px = ((i * 179) % 880) - 440f;
                float py = ((i * 151) % 920) - 430f;
                var mrt = UiKit.AnchorCenter((RectTransform)mote.transform, px, py, sz, sz);
                fx.Petals.Add((mrt, -(38f + (i % 4) * 18f), 16f + (i % 3) * 9f, ((i % 2 == 0) ? 1f : -1f) * 28f, -460f, 540f));
            }
        }

        private static string FormatPullCostSub(int count, GachaPullCostBreakdown cost, int ownedTickets, int singleCost, int tenCost)
        {
            if (cost.TicketsUsed > 0 && cost.LingyuUsed <= 0)
            {
                return $"召唤券 ×{cost.TicketsUsed}（余 {ownedTickets}）";
            }
            if (cost.TicketsUsed > 0 && cost.LingyuUsed > 0)
            {
                return $"券×{cost.TicketsUsed} + {cost.LingyuUsed}灵玉";
            }
            return $"{(count == 10 ? tenCost : singleCost)} 灵玉";
        }

        private void DoPull(int count, bool free)
        {
            var pd = PlayerData.Instance;
            var gCfg = BalanceDatabase.Instance.Root.Economy.Gacha;
            var cost = free
                ? new GachaPullCostBreakdown(true, 0, 0)
                : GachaService.ResolvePullCost(count, pd.Tickets, pd.Lingyu, gCfg.SingleCost, gCfg.TenCost);
            if (!free && !cost.CanAfford)
            {
                AudioManager.PlayErrorDenied();
                UiKit.ShowToast(cost.TicketsUsed > 0
                    ? $"灵玉不足（还需 {cost.LingyuUsed} 灵玉补齐十连）"
                    : $"灵玉不足（需 {(count == 10 ? gCfg.TenCost : gCfg.SingleCost)}）");
                _router.OpenOverlay(OverlayKind.CurrencySource, "lingyu");
                return;
            }

            var outcomes = GachaService.Pull(count, free);
            if (outcomes == null || outcomes.Count == 0) return;

            int highCount = 0;
            int maxRarity = 1;
            for (int i = 0; i < outcomes.Count; i++)
            {
                var o = outcomes[i];
                if (o.Rarity >= 3) highCount++;
                if (o.Rarity > maxRarity) maxRarity = o.Rarity;
                // 开演首帧即并行预热实际展示的 512×640 全身高清立绘（含已拥有灵宠的觉醒/皮肤形态与 1★ 基础全身立绘），翻牌零半身头像闪变！
                int showStar = o.Duplicate ? pd.PetStar(o.PetId) : 1;
                string showSkin = o.Duplicate ? pd.EquippedSkinOf(o.PetId) : null;
                AssetLoader.LoadSpriteAsync(AssetLoader.PetShowcasePath(o.PetId, showStar, showSkin), null);
                if (showStar != 1 || !string.IsNullOrEmpty(showSkin))
                {
                    AssetLoader.LoadSpriteAsync(AssetLoader.PetShowcasePath(o.PetId, 1, null), null);
                }
            }
            int spent = free ? 0 : cost.LingyuUsed;
            Backend.AnalyticsService.Instance.TrackFountainDraw(count == 10 ? "ten" : "single", spent, "all", highCount);

            if (_revealCo != null) StopCoroutine(_revealCo);
            _revealCo = StartCoroutine(PlayFiveActCeremony(outcomes, free, maxRarity));
        }

        // ═══════════ 五幕电影级国风仙侠召唤仪式（Act I -> Act V） ═══════════

        private IEnumerator PlayFiveActCeremony(List<GachaPullOutcome> outcomes, bool free, int maxRarity)
        {
            _skipRequested = false;
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            // 仪式总容器（支持整屏受击微震与镜头推拉）
            var stageRoot = UiKit.CreateRect("CeremonyStage", _resultLayer);
            UiKit.Stretch(stageRoot);

            // 1. 深邃星夜无蛋云台背景（让独立灵蛋能真正悬空呼吸、震裂并碎裂消失！）
            var bgImg = UiKit.CreateCoverBackground("CeremonyBg", stageRoot, CeremonyBgPath);
            var bgRt = (RectTransform)bgImg.transform;

            var scrim = UiKit.CreateImage("CeremonyScrim", stageRoot, new Color(0.01f, 0.04f, 0.07f, 0.16f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 判断是否触发「逆袭升阶」惊喜：UR 先显 SSR 紫微光再逆袭烈阳金，SSR 先显 SR 星海蓝再逆袭紫微光！
            _ceremonyCounter++;
            bool willFakeout = maxRarity >= 4 || (maxRarity == 3 && (_ceremonyCounter % 2 == 1));
            int telegraphRarity = willFakeout ? (maxRarity >= 4 ? 3 : 2) : maxRarity;
            Color curCol = TierPrimaryColor(telegraphRarity);
            Color curSub = TierSecondaryColor(telegraphRarity);
            Color trueCol = TierPrimaryColor(maxRarity);
            Color trueSub = TierSecondaryColor(maxRarity);

            const float eggCenterBaseY = 74f;
            const float pedestalSurfaceY = -206f;

            // ── 光学 Additive 背景层（纯白光学贴图 × 品质色，零暗紫糊圈！） ──
            var skyAura = CreateAdditiveAuraImage("SkyAura", stageRoot, new Color(curCol.r, curCol.g, curCol.b, 0.14f));
            var skyAuraRt = UiKit.AnchorCenter((RectTransform)skyAura.transform, 0f, eggCenterBaseY + 20f, 1020f, 1020f);

            // 2.5D 透视莲台地阵（精准贴合玉台顶面旋转！）
            var floorPivot = UiKit.CreateRect("AltarFloorPivot", stageRoot);
            UiKit.AnchorCenter(floorPivot, 0f, pedestalSurfaceY, 640f, 640f);
            floorPivot.localScale = new Vector3(1.16f, 0.34f, 1f);
            var floorSeal = CreateAdditiveFxImage("AltarFloorSeal", floorPivot, FxMandalaPath, new Color(curSub.r, curSub.g, curSub.b, 0.25f));
            var floorSealRt = UiKit.AnchorCenter((RectTransform)floorSeal.transform, 0f, 0f, 620f, 620f);

            // 纤毫通透丝绸星漩 + 中空星仪莲环（位于灵蛋后方，绝不糊脸！）
            var vortex = CreateAdditiveFxImage("Vortex", stageRoot, FxVortexPath, new Color(curCol.r, curCol.g, curCol.b, 0f));
            var vortexRt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, eggCenterBaseY + 14f, 760f, 760f);

            var mandala = CreateAdditiveFxImage("Mandala", stageRoot, FxMandalaPath, new Color(curCol.r, curCol.g, curCol.b, 0.14f));
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, eggCenterBaseY + 14f, 840f, 840f);

            // ── 独立活态青玉鎏金灵蛋实体容器（支持浮空、蓄能膨大、实体震颤、裂纹透光与碎裂消失） ──
            var eggHost = UiKit.CreateRect("EggHost", stageRoot);
            UiKit.AnchorCenter(eggHost, 0f, eggCenterBaseY, 440f, 540f);

            var eggBackBloom = CreateAdditiveAuraImage("EggBackBloom", eggHost, new Color(curCol.r, curCol.g, curCol.b, 0.24f));
            var eggBackBloomRt = UiKit.AnchorCenter((RectTransform)eggBackBloom.transform, 0f, 0f, 560f, 620f);

            var eggHero = UiKit.CreateSpriteImage("EggHero", eggHost, EggHeroPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)eggHero.transform, 0f, 0f, 378f, 484f);

            var eggInnerGlow = CreateAdditiveAuraImage("EggInnerGlow", eggHost, new Color(1f, 0.96f, 0.84f, 0f));
            UiKit.AnchorCenter((RectTransform)eggInnerGlow.transform, 0f, -10f, 360f, 440f);

            // 双层白热核灵蛋裂纹（完美贴合蛋廓！）
            var crack = CreateAdditiveFxImage("Crack", eggHost, FxCrackPath, new Color(curCol.r, curCol.g, curCol.b, 0f));
            var crackRt = UiKit.AnchorCenter((RectTransform)crack.transform, 0f, -2f, 412f, 496f);
            var crackCore = CreateAdditiveFxImage("CrackCore", eggHost, FxCrackPath, new Color(1f, 0.98f, 0.94f, 0f));
            var crackCoreRt = UiKit.AnchorCenter((RectTransform)crackCore.transform, 0f, -2f, 396f, 478f);

            // 裂纹透出的变形宽银幕横向光带（电影级 Anamorphic Lens Flare！）
            var anamorphic = CreateAdditiveFxImage("AnamorphicFlare", eggHost, FxBurstPath, new Color(curSub.r, curSub.g, curSub.b, 0f));
            var anaRt = UiKit.AnchorCenter((RectTransform)anamorphic.transform, 0f, 0f, 440f, 440f);
            anaRt.localScale = new Vector3(2.15f, 0.34f, 1f);

            // ── 前景高潮光效（双层白热核 Additive：天雷 / 冲击波环 / 九霄光柱 / 星爆） ──
            var shockRing = CreateAdditiveFxImage("ShockRing", stageRoot, FxShockRingPath, new Color(curSub.r, curSub.g, curSub.b, 0f));
            var shockRt = UiKit.AnchorCenter((RectTransform)shockRing.transform, 0f, eggCenterBaseY + 14f, 520f, 520f);

            var shockRing2 = CreateAdditiveFxImage("ShockRing2", stageRoot, FxShockRingPath, new Color(1f, 0.97f, 0.90f, 0f));
            var shockRt2 = UiKit.AnchorCenter((RectTransform)shockRing2.transform, 0f, eggCenterBaseY + 14f, 520f, 520f);

            var skyBolt = CreateAdditiveFxImage("SkyBolt", stageRoot, FxSkyBoltPath, new Color(trueCol.r, trueCol.g, trueCol.b, 0f));
            UiKit.AnchorCenter((RectTransform)skyBolt.transform, 0f, 410f, 520f, 1080f);
            var skyBoltCore = CreateAdditiveFxImage("SkyBoltCore", stageRoot, FxSkyBoltPath, new Color(1f, 0.99f, 0.95f, 0f));
            UiKit.AnchorCenter((RectTransform)skyBoltCore.transform, 0f, 410f, 340f, 1060f);

            var pillar = CreateAdditiveFxImage("Pillar", stageRoot, FxPillarPath, new Color(trueCol.r, trueCol.g, trueCol.b, 0f), preserveAspect: false);
            var pilRt = UiKit.AnchorCenter((RectTransform)pillar.transform, 0f, 120f, 560f, 2040f);
            var pillarCore = CreateAdditiveFxImage("PillarCore", stageRoot, FxPillarPath, new Color(1f, 0.98f, 0.92f, 0f), preserveAspect: false);
            var pilCoreRt = UiKit.AnchorCenter((RectTransform)pillarCore.transform, 0f, 120f, 260f, 2040f);

            var burst = CreateAdditiveFxImage("Starburst", stageRoot, FxBurstPath, new Color(trueCol.r, trueCol.g, trueCol.b, 0f));
            var burstRt = UiKit.AnchorCenter((RectTransform)burst.transform, 0f, eggCenterBaseY + 18f, 760f, 760f);
            var burstCore = CreateAdditiveFxImage("StarburstCore", stageRoot, FxBurstPath, new Color(1f, 0.99f, 0.94f, 0f));
            var burstCoreRt = UiKit.AnchorCenter((RectTransform)burstCore.transform, 0f, eggCenterBaseY + 18f, 560f, 560f);

            // 28 枚向心汇聚璀璨钻石星尘
            const int moteCount = 28;
            var motes = new RectTransform[moteCount];
            var moteImgs = new Image[moteCount];
            var moteAngles = new float[moteCount];
            var moteRadii = new float[moteCount];
            for (int i = 0; i < moteCount; i++)
            {
                Color mc = i % 3 == 0 ? new Color(1f, 0.98f, 0.92f, 0.90f) : new Color(curCol.r, curCol.g, curCol.b, 0.92f);
                var m = CreateAdditiveFxImage($"InMote_{i}", stageRoot, FxMotePath, mc);
                float sz = 18f + (i % 4) * 9f;
                moteAngles[i] = (i / (float)moteCount) * Mathf.PI * 2f;
                moteRadii[i] = 360f + (i % 5) * 76f;
                motes[i] = UiKit.AnchorCenter((RectTransform)m.transform,
                    Mathf.Cos(moteAngles[i]) * moteRadii[i],
                    Mathf.Sin(moteAngles[i]) * moteRadii[i] + eggCenterBaseY + 14f, sz, sz);
                moteImgs[i] = m;
            }

            // 逆袭变彩御匾条（仅逆袭破壳瞬间弹出）
            var fakeoutBanner = UiKit.CreatePill("FakeoutBanner", stageRoot, UiTheme.Hex(0x140A04, 0.92f), UiTheme.Hex(0xFFE078), 3f);
            var fbrt = UiKit.AnchorTop((RectTransform)fakeoutBanner.transform, PortraitViewport.TopSafeInsetDesign + 178f, 680f, 76f);
            var fbTxt = UiKit.CreateText("T", fbrt, maxRarity >= 4 ? "◆  鸿蒙升华 · 绝世降临  ◆" : "◆  灵脉逆袭 · 仙品降世  ◆",
                40, UiTheme.Hex(0xFFF4BE), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)fbTxt.transform, 18, 4, 18, 4);
            UiKit.AddOutline(fbTxt, UiTheme.Hex(0x4E2204), 2.4f);
            fakeoutBanner.gameObject.SetActive(false);

            // 全屏爆闪白幕
            var flash = UiKit.CreateImage("Flash", _resultLayer, new Color(1f, 0.98f, 0.90f, 0f));
            UiKit.Stretch((RectTransform)flash.transform);

            // 持久右上角「跳过 ▶」胶囊钮（>= 58px 触控底线，与自动化巡检 SkipBtn 名字严格对齐）
            CreateCeremonySkipButton(_resultLayer);

            // ─── ACT I: 星穹启阵与灵蛋浮空觉醒 (0.00s - 0.66s) ───
            AudioManager.PlayGachaCharge();
            PlatformService.VibrateShort("light");
            float t = 0f;
            const float act1Dur = 0.66f;
            while (t < act1Dur && !_skipRequested)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                float u = Mathf.Clamp01(t / act1Dur);
                float ease = u * u;
                float easeOut = 1f - (1f - u) * (1f - u);

                bgRt.localScale = Vector3.one * Mathf.Lerp(1.0f, 1.12f, easeOut);
                scrim.color = new Color(0.01f, 0.04f, 0.07f, Mathf.Lerp(0.16f, 0.56f, u));

                // 灵蛋自莲台缓缓升空 + 呼吸膨大 + 内部炽光汇聚
                eggHost.anchoredPosition = new Vector2(0f, Mathf.Lerp(eggCenterBaseY - 12f, eggCenterBaseY + 30f, easeOut));
                float eggScale = Mathf.Lerp(0.94f, 1.07f, easeOut);
                eggHost.localScale = new Vector3(eggScale, eggScale, 1f);
                eggBackBloom.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0.22f, 0.78f, u));
                eggBackBloomRt.localScale = Vector3.one * Mathf.Lerp(0.86f, 1.18f, u);
                eggInnerGlow.color = new Color(1f, 0.96f, 0.85f, Mathf.Lerp(0.04f, 0.52f, ease));
                skyAura.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0.14f, 0.42f, u));

                // 透视莲台地阵 & 纤毫星仪环反向加速
                floorSealRt.Rotate(0f, 0f, dt * Mathf.Lerp(50f, 220f, ease));
                floorSeal.color = new Color(curSub.r, curSub.g, curSub.b, Mathf.Lerp(0.28f, 0.86f, u));

                mandalaRt.Rotate(0f, 0f, -dt * Mathf.Lerp(32f, 165f, ease));
                mandalaRt.localScale = Vector3.one * Mathf.Lerp(0.74f, 1.04f, easeOut);
                mandala.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0.16f, 0.72f, u));

                vortexRt.Rotate(0f, 0f, dt * Mathf.Lerp(80f, 240f, ease));
                vortexRt.localScale = Vector3.one * Mathf.Lerp(0.65f, 1.10f, easeOut);
                vortex.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0f, 0.48f, u));

                // 28 枚钻石星尘向灵蛋螺旋汇聚
                float targetY = eggHost.anchoredPosition.y;
                for (int i = 0; i < moteCount; i++)
                {
                    float ang = moteAngles[i] + u * 2.8f;
                    float rad = Mathf.Lerp(moteRadii[i], 36f, ease);
                    motes[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + targetY);
                    motes[i].localScale = Vector3.one * Mathf.Lerp(1.15f, 0.42f, u);
                }
                yield return null;
            }

            // ─── ACT II: 灵蛋实体震裂 + 变形宽银幕光带 + 逆袭天雷升阶 (0.66s - 1.54s) ───
            if (!_skipRequested)
            {
                AudioManager.PlayGachaCrack(1.0f);
                PlatformService.VibrateShort("medium");
                bool secondCrackPlayed = false;
                bool fakeoutTriggered = false;
                float crackBeatT = 0f;
                float shockBeatT = 0f;
                float act2Dur = willFakeout ? 0.94f : 0.56f;
                t = 0f;
                while (t < act2Dur && !_skipRequested)
                {
                    float dt = Time.unscaledDeltaTime;
                    t += dt;
                    crackBeatT += dt;
                    shockBeatT += dt;
                    float u = Mathf.Clamp01(t / act2Dur);

                    if (!secondCrackPlayed && t >= 0.24f)
                    {
                        secondCrackPlayed = true;
                        crackBeatT = 0f;
                        shockBeatT = 0f;
                        AudioManager.PlayGachaCrack(1.18f);
                        PlatformService.VibrateShort("medium");
                    }

                    // 逆袭变彩核心高潮点！0.07s 寂静暗屏顿帧 → 天雷劈落 → 品质升华
                    if (willFakeout && !fakeoutTriggered && t >= 0.40f)
                    {
                        fakeoutTriggered = true;
                        scrim.color = new Color(0.01f, 0.01f, 0.03f, 0.86f);
                        eggHost.localScale = new Vector3(0.91f, 0.91f, 1f);
                        yield return new WaitForSecondsRealtime(0.07f);
                        if (_skipRequested) break;

                        AudioManager.PlayGachaFakeoutBreak();
                        PlatformService.VibrateShort("heavy");
                        curCol = trueCol;
                        curSub = trueSub;
                        crackBeatT = 0f;
                        shockBeatT = 0f;
                        fakeoutBanner.gameObject.SetActive(true);
                        fbrt.localScale = Vector3.one * 1.42f;
                        skyBolt.color = new Color(trueCol.r, trueCol.g, trueCol.b, 0.98f);
                        skyBoltCore.color = new Color(1f, 0.99f, 0.94f, 0.92f);
                        flash.color = new Color(1f, 0.96f, 0.78f, 0.78f);
                    }

                    // 色彩推进（UR 烈阳橙金高频脉动）
                    Color liveCol = curCol;
                    if (maxRarity >= 4 && (!willFakeout || fakeoutTriggered))
                    {
                        liveCol = Color.Lerp(UiTheme.Hex(0xFF8C1A), UiTheme.Hex(0xFFE466), 0.5f + 0.5f * Mathf.Sin(t * 15f));
                    }

                    // 灵蛋实体受击挤压弹振 + 高频微颤
                    float beatPunch = Mathf.Exp(-crackBeatT * 11f);
                    float baseScale = fakeoutTriggered ? 1.15f : 1.07f;
                    float sx = baseScale * (1f + beatPunch * 0.11f);
                    float sy = baseScale * (1f - beatPunch * 0.08f);
                    eggHost.localScale = new Vector3(sx, sy, 1f);
                    float eggJit = fakeoutTriggered ? 11f * (1f - Mathf.Clamp01((t - 0.40f) / 0.50f)) + 3f : 5.5f;
                    eggHost.anchoredPosition = new Vector2(
                        Mathf.Sin(t * 96f) * eggJit,
                        eggCenterBaseY + 30f + Mathf.Cos(t * 82f) * eggJit * 0.55f);

                    float shakeAmp = fakeoutTriggered
                        ? Mathf.Lerp(24f, 3.5f, Mathf.Clamp01((t - 0.40f) / 0.46f))
                        : Mathf.Lerp(11f, 2.5f, u);
                    stageRoot.anchoredPosition = new Vector2(Mathf.Sin(t * 78f) * shakeAmp, Mathf.Cos(t * 64f) * shakeAmp * 0.55f);

                    scrim.color = new Color(0.01f, 0.03f, 0.06f, fakeoutTriggered ? 0.64f : 0.56f);
                    skyAura.color = new Color(liveCol.r, liveCol.g, liveCol.b, fakeoutTriggered ? 0.62f : 0.44f);
                    eggBackBloom.color = new Color(liveCol.r, liveCol.g, liveCol.b, fakeoutTriggered ? 0.95f : 0.78f);
                    eggInnerGlow.color = new Color(1f, 0.98f, 0.90f, Mathf.Clamp01(0.18f + u * 0.20f + beatPunch * 0.14f));

                    floorSealRt.Rotate(0f, 0f, dt * (fakeoutTriggered ? 360f : 250f));
                    floorSeal.color = new Color(curSub.r, curSub.g, curSub.b, 0.92f);
                    mandalaRt.Rotate(0f, 0f, -dt * (fakeoutTriggered ? 280f : 185f));
                    mandala.color = new Color(liveCol.r, liveCol.g, liveCol.b, fakeoutTriggered ? 0.88f : 0.74f);
                    vortexRt.Rotate(0f, 0f, dt * (fakeoutTriggered ? 320f : 220f));
                    vortex.color = new Color(liveCol.r, liveCol.g, liveCol.b, fakeoutTriggered ? 0.66f : 0.48f);

                    // 灵蛋光裂脉动 + 变形光带从裂缝飙射而出（控曝保玉壳金云雕纹清晰不糊白！）
                    float crackAlpha = Mathf.Clamp01(0.54f + u * 0.24f + Mathf.Sin(t * 28f) * 0.12f);
                    crack.color = new Color(liveCol.r, liveCol.g, liveCol.b, crackAlpha);
                    crackCore.color = new Color(1f, 0.99f, 0.94f, crackAlpha * (fakeoutTriggered ? 0.34f : 0.22f));
                    crackRt.localScale = Vector3.one * (1f + beatPunch * 0.06f);
                    crackCoreRt.localScale = crackRt.localScale;

                    float anaAlpha = Mathf.Clamp01(u * 0.56f + beatPunch * 0.22f);
                    anamorphic.color = new Color(curSub.r, curSub.g, curSub.b, anaAlpha * (fakeoutTriggered ? 0.62f : 0.42f));
                    anaRt.localScale = new Vector3(Mathf.Lerp(1.35f, fakeoutTriggered ? 3.2f : 2.25f, u), Mathf.Lerp(0.20f, 0.44f, u), 1f);

                    // 裂纹 / 天雷冲击波扩散环
                    float su = Mathf.Clamp01(shockBeatT / 0.36f);
                    float suEase = 1f - (1f - su) * (1f - su);
                    shockRt.localScale = Vector3.one * Mathf.Lerp(0.45f, fakeoutTriggered ? 2.15f : 1.55f, suEase);
                    shockRing.color = new Color(liveCol.r, liveCol.g, liveCol.b, (1f - su) * (fakeoutTriggered ? 0.92f : 0.62f));

                    if (fakeoutTriggered)
                    {
                        float fu = Mathf.Clamp01((t - 0.40f) / 0.46f);
                        fbrt.localScale = Vector3.one * Mathf.Lerp(1.32f, 1.0f, Mathf.Min(1f, fu * 3.5f));
                        skyBolt.color = new Color(liveCol.r, liveCol.g, liveCol.b, Mathf.Lerp(0.98f, 0f, fu));
                        skyBoltCore.color = new Color(1f, 0.99f, 0.94f, Mathf.Lerp(0.92f, 0f, Mathf.Min(1f, fu * 1.4f)));
                        flash.color = new Color(1f, 0.97f, 0.84f, Mathf.Lerp(0.76f, 0f, Mathf.Min(1f, fu * 2.4f)));

                        float su2 = Mathf.Clamp01((shockBeatT - 0.05f) / 0.36f);
                        shockRt2.localScale = Vector3.one * Mathf.Lerp(0.35f, 1.85f, 1f - (1f - su2) * (1f - su2));
                        shockRing2.color = new Color(1f, 0.98f, 0.90f, su2 > 0f ? (1f - su2) * 0.72f : 0f);
                    }

                    float ey = eggHost.anchoredPosition.y;
                    for (int i = 0; i < moteCount; i++)
                    {
                        moteImgs[i].color = i % 3 == 0 ? new Color(1f, 0.99f, 0.94f, 0.92f) : new Color(liveCol.r, liveCol.g, liveCol.b, 0.92f);
                        float ang = moteAngles[i] + t * 5.6f;
                        float rad = 44f + Mathf.Sin(t * 16f + i) * 24f;
                        motes[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + ey);
                    }
                    yield return null;
                }
                stageRoot.anchoredPosition = Vector2.zero;
            }

            // ─── ACT III: 灵蛋物理碎裂（16 片青玉金边蛋壳飞溅）+ 九霄光柱喷涌 & 变形星爆 (1.54s - 2.12s) ───
            if (!_skipRequested)
            {
                AudioManager.PlayGachaEruption(maxRarity);
                PlatformService.VibrateShort(maxRarity >= 3 ? "heavy" : "medium");

                Vector2 shatterOrigin = eggHost.anchoredPosition;
                // 灵蛋本体瞬间碎裂消失！空出纯星夜云台！
                eggHost.gameObject.SetActive(false);

                // 生成 16 片真实半透青玉鎏金蛋壳碎片（带放射初速 + 重力抛物线 + 独立高速自旋）
                const int shardCount = 16;
                var shardRts = new RectTransform[shardCount];
                var shardImgs = new Image[shardCount];
                var shardVel = new Vector2[shardCount];
                var shardSpin = new float[shardCount];
                for (int i = 0; i < shardCount; i++)
                {
                    var shImg = UiKit.CreateSpriteImage($"EggShard_{i}", stageRoot, FxShardPaths[i % FxShardPaths.Length], preserveAspect: true);
                    float sz = 78f + (i % 4) * 26f;
                    float ang = (i / (float)shardCount) * Mathf.PI * 2f + ((i % 2 == 0) ? 0.14f : -0.11f);
                    float speed = 640f + (i % 5) * 195f;
                    shardVel[i] = new Vector2(Mathf.Cos(ang) * speed, Mathf.Sin(ang) * speed + 240f);
                    shardSpin[i] = ((i % 2 == 0) ? 1f : -1f) * (340f + (i % 4) * 135f);
                    shardRts[i] = UiKit.AnchorCenter((RectTransform)shImg.transform,
                        shatterOrigin.x + Mathf.Cos(ang) * 32f,
                        shatterOrigin.y + Mathf.Sin(ang) * 38f, sz, sz);
                    shardRts[i].localEulerAngles = new Vector3(0f, 0f, ang * Mathf.Rad2Deg);
                    shardImgs[i] = shImg;
                }

                for (int i = 0; i < moteCount; i++)
                {
                    moteAngles[i] = (i / (float)moteCount) * Mathf.PI * 2f + 0.15f;
                    moteRadii[i] = 520f + (i % 4) * 150f;
                }

                t = 0f;
                const float act3Dur = 0.58f;
                while (t < act3Dur && !_skipRequested)
                {
                    float dt = Time.unscaledDeltaTime;
                    t += dt;
                    float u = Mathf.Clamp01(t / act3Dur);
                    float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);

                    // 镜头微震衰减
                    float boomShake = (1f - u) * (1f - u) * (maxRarity >= 3 ? 20f : 12f);
                    stageRoot.anchoredPosition = new Vector2(Mathf.Sin(t * 92f) * boomShake, Mathf.Cos(t * 76f) * boomShake * 0.6f);

                    // 双层无黑边九霄光柱冲天
                    float pilA = u < 0.44f ? Mathf.Lerp(0f, 0.96f, u / 0.44f) : Mathf.Lerp(0.96f, 0.14f, (u - 0.44f) / 0.56f);
                    pillar.color = new Color(trueCol.r, trueCol.g, trueCol.b, pilA);
                    pillarCore.color = new Color(1f, 0.99f, 0.94f, pilA * 0.88f);
                    pilRt.localScale = new Vector3(Mathf.Lerp(0.35f, 1.75f, easeOut), 1f, 1f);
                    pilCoreRt.localScale = new Vector3(Mathf.Lerp(0.30f, 1.35f, easeOut), 1f, 1f);

                    // 双层变形星爆与扩散冲击波环
                    burstRt.localScale = Vector3.one * Mathf.Lerp(0.36f, 2.75f, easeOut);
                    burstRt.Rotate(0f, 0f, dt * 52f);
                    burst.color = new Color(trueCol.r, trueCol.g, trueCol.b, Mathf.Sin(u * Mathf.PI) * 0.98f);
                    burstCoreRt.localScale = Vector3.one * Mathf.Lerp(0.28f, 2.15f, easeOut);
                    burstCore.color = new Color(1f, 0.99f, 0.94f, Mathf.Sin(u * Mathf.PI) * 0.92f);

                    shockRt.localScale = Vector3.one * Mathf.Lerp(0.42f, 2.85f, easeOut);
                    shockRing.color = new Color(trueCol.r, trueCol.g, trueCol.b, (1f - u) * 0.95f);
                    shockRt2.localScale = Vector3.one * Mathf.Lerp(0.28f, 2.25f, easeOut);
                    shockRing2.color = new Color(1f, 0.99f, 0.92f, (1f - u) * 0.78f);

                    mandalaRt.localScale = Vector3.one * Mathf.Lerp(1.04f, 1.72f, easeOut);
                    mandala.color = new Color(trueCol.r, trueCol.g, trueCol.b, Mathf.Lerp(0.88f, 0.08f, u));
                    floorSeal.color = new Color(trueSub.r, trueSub.g, trueSub.b, Mathf.Lerp(0.92f, 0.12f, u));

                    flash.color = new Color(1f, 0.99f, 0.92f, u < 0.36f ? (u / 0.36f) * 0.88f : Mathf.Lerp(0.88f, 0f, (u - 0.36f) / 0.64f));

                    // 16 片玉壳碎片带重力抛物线高速旋转飞散
                    for (int i = 0; i < shardCount; i++)
                    {
                        shardVel[i].y -= 1420f * dt;
                        shardRts[i].anchoredPosition += shardVel[i] * dt;
                        shardRts[i].Rotate(0f, 0f, shardSpin[i] * dt);
                        float shA = u < 0.62f ? 1f : Mathf.Lerp(1f, 0f, (u - 0.62f) / 0.38f);
                        shardImgs[i].color = new Color(1f, 1f, 1f, shA);
                    }

                    for (int i = 0; i < moteCount; i++)
                    {
                        float rad = Mathf.Lerp(32f, moteRadii[i], easeOut);
                        motes[i].anchoredPosition = new Vector2(Mathf.Cos(moteAngles[i]) * rad, Mathf.Sin(moteAngles[i]) * rad + shatterOrigin.y);
                        motes[i].localScale = Vector3.one * Mathf.Lerp(1.35f, 0.32f, u);
                        moteImgs[i].color = i % 3 == 0 ? new Color(1f, 0.99f, 0.94f, 1f - u * 0.85f) : new Color(trueCol.r, trueCol.g, trueCol.b, 1f - u * 0.85f);
                    }
                    yield return null;
                }
                stageRoot.anchoredPosition = Vector2.zero;
            }

            // ─── ACT IV: 灵符布阵翻面（单抽/十连统一走精工品质卡翻牌）+ SSR/UR 绝世剪影特写 ───
            if (!_skipRequested)
            {
                if (outcomes.Count == 1)
                {
                    yield return StartCoroutine(PlaySingleCardRevealRoutine(outcomes[0]));
                }
                else
                {
                    yield return StartCoroutine(PlayTenCardDeploymentAndFlipRoutine(outcomes, maxRarity));
                }
            }

            // ─── ACT V: 最终庆典汇总屏 ───
            _revealCo = null;
            if (outcomes.Count == 1) ShowSingleResult(outcomes[0], free);
            else ShowTenResult(outcomes);
        }

        /// <summary>单抽专属 Act IV：星夜云台居中降落精工鎏金灵符卡 + 3D 光学冲击波翻面揭晓。</summary>
        private IEnumerator PlaySingleCardRevealRoutine(GachaPullOutcome o)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("SingleFlipBg", _resultLayer, CeremonyBgPath);
            var scrim = UiKit.CreateImage("SingleFlipScrim", _resultLayer, UiTheme.Hex(0x051018, 0.62f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            Color tc = TierPrimaryColor(o.Rarity);
            Color sc = TierSecondaryColor(o.Rarity);
            var bgMandala = CreateAdditiveFxImage("SingleFlipMandala", _resultLayer, FxMandalaPath, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.46f : 0.28f));
            var bmRt = UiKit.AnchorCenter((RectTransform)bgMandala.transform, 0f, 60f, 920f, 920f);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>() ?? _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = bmRt;
            fx.SecondaryRing = null;
            fx.FloorSeal = null;
            fx.FloatCards.Clear();
            fx.Petals.Clear();
            fx.Sheens.Clear();

            CreateCeremonySkipButton(_resultLayer);

            const float cardW = 420f;
            const float cardH = 660f;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float cardY = topSafe + 236f;

            bool tapFlip = false;
            var cardRoot = UiKit.CreateRect("SingleFlipSlot", _resultLayer);
            UiKit.AnchorTop(cardRoot, cardY, cardW, cardH);

            // 光学 Additive 品质外晕（彻底移除旧版廉价向量紫框 BackTierRim！）
            var rimGlow = CreateAdditiveAuraImage("SingleRimGlow", cardRoot, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.86f : (o.Rarity == 2 ? 0.60f : 0.36f)));
            UiKit.AnchorCenter((RectTransform)rimGlow.transform, 0f, 0f, cardW + 210f, cardH + 180f);

            var backImg = UiKit.CreateSpriteImage("CardBack", cardRoot, CardBackPath, preserveAspect: false, raycast: true);
            UiKit.Stretch((RectTransform)backImg.transform);
            var backBtn = backImg.gameObject.AddComponent<Button>();
            backBtn.targetGraphic = backImg;
            backBtn.transition = Selectable.Transition.None;
            backBtn.onClick.AddListener(() => tapFlip = true);

            var frontRt = UiKit.CreateRect("CardFront", cardRoot);
            UiKit.Stretch(frontRt);
            BuildSingleRarityCardVisual(frontRt, o, cardW, cardH, sheenTicker: fx);
            frontRt.gameObject.SetActive(false);

            // 弹性降落 + 冲击波环 (0.24s)
            var landRing = CreateAdditiveFxImage("SingleLandRing", cardRoot, FxShockRingPath, new Color(tc.r, tc.g, tc.b, 0.85f));
            var lrRt = UiKit.AnchorCenter((RectTransform)landRing.transform, 0f, 0f, 520f, 520f);
            float t = 0f;
            while (t < 0.24f && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.24f);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                cardRoot.localScale = Vector3.one * Mathf.Lerp(0.48f, 1.0f, ease);
                lrRt.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.55f, ease);
                landRing.color = new Color(tc.r, tc.g, tc.b, (1f - u) * 0.85f);
                yield return null;
            }
            cardRoot.localScale = Vector3.one;
            if (landRing != null) Destroy(landRing.gameObject);

            float hold = 0f;
            while (hold < 0.22f && !tapFlip && !_skipRequested)
            {
                hold += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_skipRequested) yield break;

            // 3D 光学扫光翻牌揭晓
            AudioManager.PlayGachaCardFlip(0, o.Rarity, o.Rarity >= 3);
            if (o.Rarity >= 3) PlatformService.VibrateShort("medium");

            float ft = 0f;
            const float halfFlip = 0.11f;
            while (ft < halfFlip && !_skipRequested)
            {
                ft += Time.unscaledDeltaTime;
                cardRoot.localScale = new Vector3(Mathf.Lerp(1f, 0.02f, Mathf.Clamp01(ft / halfFlip)), 1.05f, 1f);
                yield return null;
            }
            backImg.gameObject.SetActive(false);
            frontRt.gameObject.SetActive(true);

            var flare = CreateAdditiveFxImage("SingleFlipFlare", cardRoot, FxBurstPath, new Color(tc.r, tc.g, tc.b, 0.98f));
            var flrt = UiKit.AnchorCenter((RectTransform)flare.transform, 0f, 0f, 620f, 620f);
            var flareCore = CreateAdditiveFxImage("SingleFlipFlareCore", cardRoot, FxBurstPath, new Color(1f, 0.99f, 0.94f, 0.90f));
            var flcRt = UiKit.AnchorCenter((RectTransform)flareCore.transform, 0f, 0f, 440f, 440f);
            var flipRing = CreateAdditiveFxImage("SingleFlipRing", cardRoot, FxShockRingPath, new Color(sc.r, sc.g, sc.b, 0.88f));
            var frRt = UiKit.AnchorCenter((RectTransform)flipRing.transform, 0f, 0f, 520f, 520f);

            ft = 0f;
            const float backFlip = 0.18f;
            while (ft < backFlip && !_skipRequested)
            {
                ft += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(ft / backFlip);
                float easeOut = 1f - (1f - u) * (1f - u);
                cardRoot.localScale = new Vector3(Mathf.Lerp(0.02f, 1f, easeOut), Mathf.Lerp(1.09f, 1f, u), 1f);
                flrt.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.70f, easeOut);
                flcRt.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.35f, easeOut);
                frRt.localScale = Vector3.one * Mathf.Lerp(0.50f, 1.85f, easeOut);
                flare.color = new Color(tc.r, tc.g, tc.b, (1f - u) * 0.98f);
                flareCore.color = new Color(1f, 0.99f, 0.94f, (1f - u) * 0.90f);
                flipRing.color = new Color(sc.r, sc.g, sc.b, (1f - u) * 0.88f);
                yield return null;
            }
            cardRoot.localScale = Vector3.one;
            if (flare != null) Destroy(flare.gameObject);
            if (flareCore != null) Destroy(flareCore.gameObject);
            if (flipRing != null) Destroy(flipRing.gameObject);

            if (!_skipRequested)
            {
                yield return new WaitForSecondsRealtime(0.22f);
            }
            if (!_skipRequested && (o.Rarity >= 4 || (o.Rarity == 3 && !o.Duplicate)))
            {
                yield return StartCoroutine(ShowSovereignSpotlightRoutine(o, allowSkip: true));
            }
        }

        private void CreateCeremonySkipButton(RectTransform parent)
        {
            var skipBtn = UiKit.CreatePill("SkipBtn", parent, UiTheme.Hex(0x0B1D24, 0.86f), UiTheme.ChampagneGold, 2.2f, raycast: true);
            var skrt = UiKit.AnchorTopRight((RectTransform)skipBtn.transform, 28f, PortraitViewport.TopSafeInsetDesign + 42f, 168f, 62f);
            var skt = UiKit.CreateText("L", skrt, "跳过 ▶", 30, UiTheme.Hex(0xFFF8E6), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)skt.transform);
            var sb = skipBtn.gameObject.AddComponent<Button>();
            sb.targetGraphic = skipBtn;
            sb.transition = Selectable.Transition.None;
            skipBtn.gameObject.AddComponent<PressScaleFeedback>();
            sb.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick(0.65f);
                _skipRequested = true;
                _spotlightTapContinue = true;
            });
        }

        /// <summary>十连专属 Act IV：10 道双层白热核 Additive 品质星彗划弧落阵 + 冲击波环 + 悬浮浮雕灵符 3D 扫光翻面 + 高稀剪影特写。</summary>
        private IEnumerator PlayTenCardDeploymentAndFlipRoutine(List<GachaPullOutcome> outcomes, int maxRarity)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("FlipBg", _resultLayer, CeremonyBgPath);
            var scrim = UiKit.CreateImage("FlipScrim", _resultLayer, UiTheme.Hex(0x051018, 0.62f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            Color maxTc = TierPrimaryColor(maxRarity);
            var bgMandala = CreateAdditiveFxImage("FlipMandala", _resultLayer, FxMandalaPath, new Color(maxTc.r, maxTc.g, maxTc.b, maxRarity >= 3 ? 0.36f : 0.22f));
            var bmRt = UiKit.AnchorCenter((RectTransform)bgMandala.transform, 0f, 40f, 920f, 920f);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>() ?? _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = bmRt;
            fx.SecondaryRing = null;
            fx.FloorSeal = null;
            fx.FloatCards.Clear();
            fx.Petals.Clear();
            fx.Sheens.Clear();

            // 16 枚环境钻石星尘
            for (int i = 0; i < 16; i++)
            {
                Color ptCol = i % 2 == 0
                    ? new Color(maxTc.r, maxTc.g, maxTc.b, 0.65f)
                    : new Color(1f, 0.96f, 0.88f, 0.56f);
                var pt = CreateAdditiveFxImage($"FlipMote_{i}", _resultLayer, FxMotePath, ptCol);
                float sz = 16f + (i % 4) * 7f;
                float px = ((i * 173) % 980) - 490f;
                float py = ((i * 211) % 1600) - 800f;
                var prt = UiKit.AnchorCenter((RectTransform)pt.transform, px, py, sz, sz);
                fx.Petals.Add((prt, -(34f + (i % 4) * 16f), 16f + (i % 3) * 10f, ((i % 2 == 0) ? 1f : -1f) * 28f, -940f, 940f));
            }

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            var hdr = UiKit.CreateNamePlaque("FlipHdr", _resultLayer, "灵符启封", plate: "modal", width: 540f, height: 124f, fontSize: 48);
            UiKit.AnchorTop(hdr, topSafe + 42f, 540f, 124f);

            var tip = UiKit.CreateText("FlipTip", _resultLayer, "◆  星灵依次降世 · 轻触灵符提前启封  ◆", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)tip.transform, 108f + PortraitViewport.BottomSafeInsetDesign, 900f, 44f);

            var boardRoot = UiKit.CreateRect("FlipBoard", _resultLayer);
            UiKit.Stretch(boardRoot);

            CreateCeremonySkipButton(_resultLayer);

            const float cw = 196f;
            const float ch = 324f;
            const float gapX = 12f;
            const float gapY = 22f;
            float startY = topSafe + 236f;

            int n = outcomes.Count;
            var slotCenters = new Vector2[n];
            var cardRoots = new RectTransform[n];
            var cardBackGos = new GameObject[n];
            var cardFrontGos = new GameObject[n];
            var flipped = new bool[n];
            var manualQueue = new Queue<int>();

            float halfH = PortraitViewport.DesignH * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int row = i / 5;
                int col = i % 5;
                float cx = (col - 2) * (cw + gapX);
                float cyTop = startY + row * (ch + gapY);
                slotCenters[i] = new Vector2(cx, halfH - (cyTop + ch * 0.5f));
            }

            // 1. 双层白热核 Additive 许愿星彗星划弧落阵（0.54s 总长）
            var meteors = new RectTransform[n];
            var meteorImgs = new Image[n];
            var meteorCoreImgs = new Image[n];
            var landFxList = new List<(RectTransform rt, Image ring, Image burst, Color col, float t)>(n);

            for (int i = 0; i < n; i++)
            {
                int rar = outcomes[i].Rarity;
                Color mc = TierPrimaryColor(rar);
                float mw = rar >= 4 ? 260f : (rar == 3 ? 236f : 204f);
                float mh = rar >= 4 ? 102f : (rar == 3 ? 92f : 80f);
                var m = CreateAdditiveFxImage($"Meteor_{i}", boardRoot, FxMeteorPath, new Color(mc.r, mc.g, mc.b, 0f));
                meteors[i] = UiKit.AnchorCenter((RectTransform)m.transform, 0f, -80f, mw, mh);
                meteorImgs[i] = m;

                var mCore = CreateAdditiveFxImage("Core", meteors[i], FxMeteorPath, new Color(1f, 0.99f, 0.94f, 0f));
                UiKit.AnchorCenter((RectTransform)mCore.transform, mw * 0.04f, 0f, mw * 0.80f, mh * 0.72f);
                meteorCoreImgs[i] = mCore;
            }

            float mt = 0f;
            const float meteorTotal = 0.54f;
            var landed = new bool[n];
            var landPopT = new float[n];
            while (mt < meteorTotal && !_skipRequested)
            {
                float dt = Time.unscaledDeltaTime;
                mt += dt;
                for (int i = 0; i < n; i++)
                {
                    float startAt = i * 0.030f;
                    float u = Mathf.Clamp01((mt - startAt) / 0.23f);
                    if (u <= 0f) continue;
                    Vector2 p0 = new Vector2(0f, -140f);
                    Vector2 p2 = slotCenters[i];
                    Vector2 p1 = (p0 + p2) * 0.5f + new Vector2((i % 2 == 0 ? -1f : 1f) * 165f, 190f);
                    Vector2 pos = (1f - u) * (1f - u) * p0 + 2f * (1f - u) * u * p1 + u * u * p2;
                    Vector2 vel = 2f * (1f - u) * (p1 - p0) + 2f * u * (p2 - p1);
                    meteors[i].anchoredPosition = pos;
                    meteors[i].localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg);
                    Color mc = TierPrimaryColor(outcomes[i].Rarity);
                    float ma = u < 0.84f ? 0.98f : (1f - (u - 0.84f) / 0.16f) * 0.98f;
                    meteorImgs[i].color = new Color(mc.r, mc.g, mc.b, ma);
                    meteorCoreImgs[i].color = new Color(1f, 0.99f, 0.94f, ma * 0.86f);

                    if (u >= 0.98f && !landed[i])
                    {
                        landed[i] = true;
                        landPopT[i] = 0.001f;
                        int row = i / 5;
                        int col = i % 5;
                        float cx = (col - 2) * (cw + gapX);
                        float cy = startY + row * (ch + gapY);
                        int capIdx = i;
                        cardRoots[i] = BuildFlippableSealedCard(boardRoot, outcomes[i], i, cx, cy, cw, ch,
                            out cardBackGos[i], out cardFrontGos[i], () =>
                            {
                                if (!flipped[capIdx]) manualQueue.Enqueue(capIdx);
                            }, fx);
                        cardRoots[i].localScale = Vector3.one * 0.68f;

                        // 落阵冲击波环 + 闪星爆发！
                        var lfx = UiKit.CreateRect($"LandFx_{i}", boardRoot);
                        UiKit.AnchorCenter(lfx, p2.x, p2.y, 260f, 260f);
                        var lRing = CreateAdditiveFxImage("R", lfx, FxShockRingPath, new Color(mc.r, mc.g, mc.b, 0.92f));
                        UiKit.Stretch((RectTransform)lRing.transform);
                        var lBurst = CreateAdditiveFxImage("B", lfx, FxBurstPath, new Color(1f, 0.98f, 0.92f, 0.85f));
                        UiKit.AnchorCenter((RectTransform)lBurst.transform, 0f, 0f, 220f, 220f);
                        landFxList.Add((lfx, lRing, lBurst, mc, 0f));
                    }

                    if (landPopT[i] > 0f && cardRoots[i] != null)
                    {
                        landPopT[i] += dt;
                        float pu = Mathf.Clamp01(landPopT[i] / 0.16f);
                        float sc = pu < 0.6f ? Mathf.Lerp(0.68f, 1.06f, pu / 0.6f) : Mathf.Lerp(1.06f, 1.0f, (pu - 0.6f) / 0.4f);
                        cardRoots[i].localScale = Vector3.one * sc;
                    }
                }

                for (int k = landFxList.Count - 1; k >= 0; k--)
                {
                    var item = landFxList[k];
                    item.t += dt;
                    float lu = Mathf.Clamp01(item.t / 0.22f);
                    float le = 1f - (1f - lu) * (1f - lu);
                    if (item.rt != null) item.rt.localScale = Vector3.one * Mathf.Lerp(0.40f, 1.38f, le);
                    if (item.ring != null) item.ring.color = new Color(item.col.r, item.col.g, item.col.b, (1f - lu) * 0.92f);
                    if (item.burst != null) item.burst.color = new Color(1f, 0.98f, 0.92f, (1f - lu) * 0.85f);
                    if (lu >= 1f)
                    {
                        if (item.rt != null) Destroy(item.rt.gameObject);
                        landFxList.RemoveAt(k);
                    }
                    else
                    {
                        landFxList[k] = item;
                    }
                }
                yield return null;
            }
            for (int k = 0; k < landFxList.Count; k++)
            {
                if (landFxList[k].rt != null) Destroy(landFxList[k].rt.gameObject);
            }
            for (int i = 0; i < n; i++)
            {
                if (meteors[i] != null) Destroy(meteors[i].gameObject);
                if (!landed[i] && !_skipRequested)
                {
                    int row = i / 5;
                    int col = i % 5;
                    float cx = (col - 2) * (cw + gapX);
                    float cy = startY + row * (ch + gapY);
                    int capIdx = i;
                    cardRoots[i] = BuildFlippableSealedCard(boardRoot, outcomes[i], i, cx, cy, cw, ch,
                        out cardBackGos[i], out cardFrontGos[i], () =>
                        {
                            if (!flipped[capIdx]) manualQueue.Enqueue(capIdx);
                        }, fx);
                }
                if (cardRoots[i] != null) cardRoots[i].localScale = Vector3.one;
            }

            if (_skipRequested) yield break;

            // 2. 逐张仪式翻牌（先优先响应玩家点翻，高稀翻面前加蓄势微停，SSR/UR 新宠或全场最高展开绝世大特写！）
            int spotlightShown = 0;
            int highestIdx = 0;
            for (int i = 1; i < n; i++)
            {
                if (outcomes[i].Rarity > outcomes[highestIdx].Rarity ||
                    (outcomes[i].Rarity == outcomes[highestIdx].Rarity && !outcomes[i].Duplicate && outcomes[highestIdx].Duplicate))
                    highestIdx = i;
            }

            int nextAuto = 0;
            while (!_skipRequested)
            {
                int target = -1;
                while (manualQueue.Count > 0)
                {
                    int q = manualQueue.Dequeue();
                    if (!flipped[q]) { target = q; break; }
                }
                if (target < 0)
                {
                    while (nextAuto < n && flipped[nextAuto]) nextAuto++;
                    if (nextAuto >= n) break;
                    target = nextAuto++;
                }

                flipped[target] = true;
                var o = outcomes[target];
                bool willSpotlight = !_skipRequested && spotlightShown < 2 &&
                                     (o.Rarity >= 4 || (o.Rarity == 3 && (!o.Duplicate || target == highestIdx)));
                AudioManager.PlayGachaCardFlip(target, o.Rarity, willSpotlight);
                if (o.Rarity >= 3) PlatformService.VibrateShort("medium");

                // 3D 光学扫光翻面动画
                var rt = cardRoots[target];
                if (rt != null)
                {
                    Color fc = TierPrimaryColor(o.Rarity);
                    Color fsc = TierSecondaryColor(o.Rarity);

                    // SSR/UR 翻面前 0.055s 悬停蓄势隆起（顶级抽卡悬念停顿！）
                    if (o.Rarity >= 3)
                    {
                        float pt = 0f;
                        while (pt < 0.055f && !_skipRequested)
                        {
                            pt += Time.unscaledDeltaTime;
                            float pu = Mathf.Clamp01(pt / 0.055f);
                            rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.08f, pu);
                            yield return null;
                        }
                    }

                    float ft = 0f;
                    const float halfFlip = 0.095f;
                    while (ft < halfFlip && !_skipRequested)
                    {
                        ft += Time.unscaledDeltaTime;
                        float sx = Mathf.Lerp(rt.localScale.x, 0.02f, Mathf.Clamp01(ft / halfFlip));
                        rt.localScale = new Vector3(sx, 1.05f, 1f);
                        yield return null;
                    }
                    if (cardBackGos[target] != null) cardBackGos[target].SetActive(false);
                    if (cardFrontGos[target] != null) cardFrontGos[target].SetActive(true);

                    // 翻面瞬间：双层白热核星爆 + 冲击波环！
                    float flareSz = o.Rarity >= 4 ? 340f : (o.Rarity == 3 ? 300f : 220f);
                    var flare = CreateAdditiveFxImage("FlipFlare", rt, FxBurstPath, new Color(fc.r, fc.g, fc.b, o.Rarity >= 3 ? 0.98f : 0.72f));
                    var flrt = UiKit.AnchorCenter((RectTransform)flare.transform, 0f, 0f, flareSz, flareSz);
                    var flareCore = CreateAdditiveFxImage("FlipFlareCore", rt, FxBurstPath, new Color(1f, 0.99f, 0.94f, o.Rarity >= 3 ? 0.90f : 0.55f));
                    var flcRt = UiKit.AnchorCenter((RectTransform)flareCore.transform, 0f, 0f, flareSz * 0.70f, flareSz * 0.70f);
                    var flipRing = CreateAdditiveFxImage("FlipRing", rt, FxShockRingPath, new Color(fsc.r, fsc.g, fsc.b, o.Rarity >= 3 ? 0.92f : 0.52f));
                    var frRt = UiKit.AnchorCenter((RectTransform)flipRing.transform, 0f, 0f, flareSz * 0.85f, flareSz * 0.85f);

                    ft = 0f;
                    const float backFlip = 0.14f;
                    while (ft < backFlip && !_skipRequested)
                    {
                        ft += Time.unscaledDeltaTime;
                        float u = Mathf.Clamp01(ft / backFlip);
                        float easeOut = 1f - (1f - u) * (1f - u);
                        float sx = Mathf.Lerp(0.02f, 1f, easeOut);
                        float sy = Mathf.Lerp(1.09f, 1f, u);
                        rt.localScale = new Vector3(sx, sy, 1f);
                        flrt.localScale = Vector3.one * Mathf.Lerp(0.50f, 1.55f, easeOut);
                        flcRt.localScale = Vector3.one * Mathf.Lerp(0.40f, 1.25f, easeOut);
                        frRt.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.65f, easeOut);
                        flare.color = new Color(fc.r, fc.g, fc.b, (1f - u) * (o.Rarity >= 3 ? 0.98f : 0.68f));
                        flareCore.color = new Color(1f, 0.99f, 0.94f, (1f - u) * (o.Rarity >= 3 ? 0.88f : 0.50f));
                        flipRing.color = new Color(fsc.r, fsc.g, fsc.b, (1f - u) * (o.Rarity >= 3 ? 0.90f : 0.48f));
                        yield return null;
                    }
                    rt.localScale = Vector3.one;
                    if (flare != null) Destroy(flare.gameObject);
                    if (flareCore != null) Destroy(flareCore.gameObject);
                    if (flipRing != null) Destroy(flipRing.gameObject);
                }

                // 高稀全屏特写（新 SSR/UR 或十连最高 SSR/UR，单次十连最多展开 2 次，节奏畅快不拖沓！）
                if (willSpotlight && !_skipRequested)
                {
                    spotlightShown++;
                    yield return StartCoroutine(ShowSovereignSpotlightRoutine(o, allowSkip: true));
                }
                else if (!_skipRequested)
                {
                    yield return new WaitForSecondsRealtime(0.055f);
                }
            }

            if (!_skipRequested)
            {
                yield return new WaitForSecondsRealtime(0.28f);
            }
        }

        private RectTransform BuildFlippableSealedCard(
            RectTransform parent,
            GachaPullOutcome o,
            int idx,
            float cx,
            float cy,
            float cw,
            float ch,
            out GameObject backGo,
            out GameObject frontGo,
            Action onTapFlip,
            GachaFxTicker ticker = null)
        {
            var cardHost = UiKit.CreateRect($"FlipSlot_{idx}", parent);
            UiKit.AnchorTop(cardHost, cy, cw, ch, cx);

            // 光学 Additive 品质外晕（彻底去除旧版廉价紫色边线框 BackTierRim！高品卡背自然透出神秘璀璨灵韵！）
            Color tc = TierPrimaryColor(o.Rarity);
            float glowA = o.Rarity >= 4 ? 0.90f : (o.Rarity == 3 ? 0.76f : (o.Rarity == 2 ? 0.48f : 0.24f));
            var rimGlow = CreateAdditiveAuraImage("RimGlow", cardHost, new Color(tc.r, tc.g, tc.b, glowA));
            UiKit.AnchorCenter((RectTransform)rimGlow.transform, 0f, 0f, cw + (o.Rarity >= 3 ? 84f : 44f), ch + (o.Rarity >= 3 ? 72f : 36f));

            // 背面：精工浮雕暗玉鎏金莲台封印卡背（无任何手绘/代码向量外框）
            var backImg = UiKit.CreateSpriteImage("CardBack", cardHost, CardBackPath, preserveAspect: false, raycast: true);
            UiKit.Stretch((RectTransform)backImg.transform);
            if (o.Rarity >= 3)
            {
                // SSR / UR 未翻封面上叠加一层通透 Additive 光晕柔闪，提前预告大奖！
                var backAura = CreateAdditiveAuraImage("BackJackpotGlow", backImg.transform, new Color(tc.r, tc.g, tc.b, o.Rarity >= 4 ? 0.44f : 0.30f));
                UiKit.AnchorCenter((RectTransform)backAura.transform, 0f, 0f, cw * 0.92f, cw * 0.92f);
            }
            var btn = backImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = backImg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onTapFlip?.Invoke());
            backGo = backImg.gameObject;

            // 正面：复用精工浮雕十连卡片（初始隐藏）
            var frontRt = UiKit.CreateRect("CardFront", cardHost);
            UiKit.Stretch(frontRt);
            BuildTenResultCardVisual(frontRt, o, idx, cw, ch, allowTapPreview: false, sheenTicker: ticker);
            frontRt.gameObject.SetActive(false);
            frontGo = frontRt.gameObject;

            if (ticker != null)
            {
                ticker.FloatCards.Add((cardHost, cardHost.anchoredPosition.y, o.Rarity >= 3 ? 5.5f : 3.2f, idx * 0.65f));
            }

            return cardHost;
        }

        /// <summary>
        /// Act IV 核心大杀器：SSR / UR 绝世全屏大特写演出（剪影瞬闪揭晓 + 五行手绘背景光阵 + Additive 纤毫星仪 + 变形星爆 + 灵宠语音）。
        /// </summary>
        private IEnumerator ShowSovereignSpotlightRoutine(GachaPullOutcome o, bool allowSkip)
        {
            var db = BalanceDatabase.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) yield break;

            _spotlightTapContinue = false;
            var spotRoot = BuildSovereignSpotlightOverlay(o, pet, allowSkip, () => _spotlightTapContinue = true);
            AudioManager.PlayGachaRevealTier(o.Rarity);
            AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.GachaReveal);
            PlatformService.VibrateShort(o.Rarity >= 3 ? "heavy" : "medium");

            var heroTf = spotRoot.Find("HeroStage/HeroArt") as RectTransform;
            var heroImg = heroTf != null ? heroTf.GetComponent<Image>() : null;
            var plaqueTf = spotRoot.Find("PlaqueBand") as RectTransform;
            var burstImg = spotRoot.Find("SpotBurst")?.GetComponent<Image>();
            var burstCoreImg = spotRoot.Find("SpotBurstCore")?.GetComponent<Image>();
            var ringImg = spotRoot.Find("SpotShockRing")?.GetComponent<Image>();
            Color tc = TierPrimaryColor(o.Rarity);

            // 1. 0.11s 电影级剪影瞬闪悬念（逆光剪影登场 → 骤然破光现真身！）
            if (heroImg != null) heroImg.color = new Color(0.05f, 0.05f, 0.08f, 1f);
            float t = 0f;
            const float silDur = 0.11f;
            while (t < silDur && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float su = Mathf.Clamp01(t / silDur);
                if (heroTf != null) heroTf.localScale = Vector3.one * Mathf.Lerp(1.44f, 1.14f, su);
                if (plaqueTf != null) plaqueTf.localScale = Vector3.one * Mathf.Lerp(0.72f, 0.86f, su);
                yield return null;
            }
            if (heroImg != null) heroImg.color = Color.white;

            // 2. 破光弹性缩放 + 双层白热核变形星爆 + 冲击波环扩散
            t = 0f;
            const float introDur = 0.42f;
            while (t < introDur && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / introDur);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                if (heroTf != null) heroTf.localScale = Vector3.one * Mathf.Lerp(1.16f, 1.0f, ease);
                if (plaqueTf != null) plaqueTf.localScale = Vector3.one * Mathf.Lerp(0.86f, 1.0f, ease);
                if (burstImg != null)
                {
                    burstImg.color = new Color(tc.r, tc.g, tc.b, Mathf.Lerp(0.98f, 0f, u));
                    burstImg.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.55f, 2.05f, ease);
                }
                if (burstCoreImg != null)
                {
                    burstCoreImg.color = new Color(1f, 0.99f, 0.94f, Mathf.Lerp(0.92f, 0f, u));
                    burstCoreImg.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.65f, ease);
                }
                if (ringImg != null)
                {
                    ringImg.color = new Color(tc.r, tc.g, tc.b, Mathf.Lerp(0.92f, 0f, u));
                    ringImg.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.45f, 2.20f, ease);
                }
                yield return null;
            }
            if (heroTf != null) heroTf.localScale = Vector3.one;
            if (plaqueTf != null) plaqueTf.localScale = Vector3.one;
            if (burstImg != null) burstImg.gameObject.SetActive(false);
            if (burstCoreImg != null) burstCoreImg.gameObject.SetActive(false);
            if (ringImg != null) ringImg.gameObject.SetActive(false);

            // 等待玩家轻触继续（或点跳过）
            while (!_spotlightTapContinue && !_skipRequested)
            {
                yield return null;
            }

            if (spotRoot != null) Destroy(spotRoot.gameObject);
        }

        private RectTransform BuildSovereignSpotlightOverlay(GachaPullOutcome o, PetDef pet, bool includeSkipBtn, Action onTapContinue)
        {
            var db = BalanceDatabase.Instance;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            Color tc = TierPrimaryColor(o.Rarity);
            Color sc = TierSecondaryColor(o.Rarity);

            var spotRoot = UiKit.CreateRect("SovereignSpotlight", _resultLayer);
            UiKit.Stretch(spotRoot);

            // 深邃星夜云台底幕（任意轻触可继续）
            var bg = UiKit.CreateCoverBackground("SpotBg", spotRoot, CeremonyBgPath);
            bg.color = new Color(0.72f, 0.78f, 0.84f, 1f);
            var scrim = UiKit.CreateImage("SpotScrim", spotRoot, UiTheme.Hex(0x040E15, 0.68f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);
            var tapBtn = scrim.gameObject.AddComponent<Button>();
            tapBtn.targetGraphic = scrim;
            tapBtn.transition = Selectable.Transition.None;
            tapBtn.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick(0.65f);
                onTapContinue?.Invoke();
            });

            // 双层旋转光学光阵：后层采用该灵宠五行专属手绘元素背景光阵，外层叠 Additive 纤毫星仪莲环
            string elBackPath = ElementalVfxCatalog.ShowcaseBackdropSpritePath(pet.Element);
            var elBackSp = AssetLoader.LoadSpriteSync(elBackPath);
            var vortex = elBackSp != null
                ? UiKit.CreateSpriteImage("SpotVortex", spotRoot, elBackPath, preserveAspect: true)
                : CreateAdditiveFxImage("SpotVortex", spotRoot, FxVortexPath, new Color(sc.r, sc.g, sc.b, 0.44f));
            if (elBackSp != null) vortex.color = new Color(1f, 1f, 1f, 0.56f);
            var vortexRt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, 110f, 900f, 900f);

            var mandala = CreateAdditiveFxImage("SpotMandala", spotRoot, FxMandalaPath, new Color(tc.r, tc.g, tc.b, 0.72f));
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, 110f, 840f, 840f);

            var fx = spotRoot.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = mandalaRt;
            fx.SecondaryRing = vortexRt;

            // 18 枚该灵宠五行专属手绘微粒（辅以钻石星尘）
            string elMotePath = ElementalVfxCatalog.MoteSpritePath(pet.Element);
            bool hasElMote = AssetLoader.LoadSpriteSync(elMotePath) != null;
            bool elFalling = string.Equals(pet.Element, "water", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < 18; i++)
            {
                bool useEl = hasElMote && (i % 3 != 0);
                var pt = useEl
                    ? UiKit.CreateSpriteImage($"SPetal_{i}", spotRoot, elMotePath, preserveAspect: true)
                    : CreateAdditiveFxImage($"SPetal_{i}", spotRoot, FxMotePath, i % 2 == 0 ? new Color(tc.r, tc.g, tc.b, 0.86f) : new Color(1f, 0.98f, 0.90f, 0.82f));
                if (useEl) pt.color = new Color(1f, 1f, 1f, 0.88f);
                float sz = (useEl ? 30f : 22f) + (i % 4) * 9f;
                float px = ((i * 193) % 960) - 480f;
                float py = ((i * 227) % 1560) - 780f;
                var prt = UiKit.AnchorCenter((RectTransform)pt.transform, px, py, sz, sz);
                float vy = (elFalling ? 1f : -1f) * (50f + (i % 5) * 20f);
                fx.Petals.Add((prt, vy, 24f + (i % 3) * 12f, ((i % 2 == 0) ? 1f : -1f) * 44f, -920f, 920f));
            }

            // 顶部品质御匾条
            var tierPill = UiKit.CreatePill("TierBanner", spotRoot, UiTheme.Hex(0x0B1B24, 0.94f), tc, 2.8f);
            var tprt = UiKit.AnchorTop((RectTransform)tierPill.transform, topSafe + 108f, 680f, 72f);
            var tpt = UiKit.CreateText("T", tprt, TierBannerTitle(o.Rarity), 38, tc, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)tpt.transform, 16, 4, 16, 4);
            UiKit.AddOutline(tpt, UiTheme.Hex(0x160C04), 2.2f);

            // 中央英雄展台：圣洁青莲底座 + Additive 光学灵韵 + 巨幅全身立绘
            var heroStage = UiKit.CreateRect("HeroStage", spotRoot);
            UiKit.AnchorCenter(heroStage, 0f, 110f, 760f, 760f);

            var halo = CreateAdditiveAuraImage("HeroHalo", heroStage, new Color(tc.r, tc.g, tc.b, 0.54f));
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 0f, 740f, 740f);

            var lotus = UiKit.CreateSpriteImage("HeroLotus", heroStage, FxLotusPath, preserveAspect: true);
            lotus.color = new Color(1f, 0.98f, 0.92f, 0.88f);
            UiKit.AnchorBottom((RectTransform)lotus.transform, 18f, 520f, 260f);

            var heroArt = UiKit.CreateSpriteImage("HeroArt", heroStage, AssetLoader.PetShowcasePath(pet.Id, 1, null), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)heroArt.transform, 0f, 34f, 600f, 600f);

            // 灵宠名匾 + 五行/定位/品质情报舱
            var plaqueBand = UiKit.CreateRoundedPanel("PlaqueBand", spotRoot, UiTheme.Hex(0x0A1B23, 0.94f), tc, 26, 2.8f);
            var pbrt = UiKit.AnchorBottom((RectTransform)plaqueBand.transform, 154f + botSafe, 932f, 342f);

            // 左上品质徽标 + 右上五行玉珠
            var rb = UiKit.CreateRarityBadge(pbrt, pet.Rarity, 78f);
            UiKit.AnchorTopLeft(rb, 30f, 22f, rb.sizeDelta.x, rb.sizeDelta.y);

            var elOrb = UiKit.CreateSpriteImage("ElOrb", pbrt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)elOrb.transform, 32f, 22f, 74f, 74f);

            var nameTxt = UiKit.CreateText("SpotPetName", pbrt, pet.Name, 54, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)nameTxt.transform, 18f, 600f, 70f);
            UiKit.AddOutline(nameTxt, UiTheme.Hex(0x1E1206), 2.6f);

            var roleDef = db.GetRole(pet.Role);
            string tagLine = !o.Duplicate
                ? $"NEW 首次结缘  ·  {BalanceDatabase.ElementName(pet.Element)}系 · {roleDef?.Name ?? pet.Role}"
                : $"已结缘灵宠  ·  转化 +{o.Shards} 碎片{(o.Universal > 0 ? $" · 通用 +{o.Universal}" : "")}";
            var tagPill = UiKit.CreatePill("TagPill", pbrt, !o.Duplicate ? UiTheme.Hex(0x145242, 0.96f) : UiTheme.Hex(0x1A2E38, 0.94f),
                !o.Duplicate ? UiTheme.Hex(0x7EF2CC) : UiTheme.ChampagneGold, 1.8f);
            var tgrt = UiKit.AnchorTop((RectTransform)tagPill.transform, 98f, 720f, 48f);
            var tgt = UiKit.CreateText("T", tgrt, tagLine, 30, !o.Duplicate ? UiTheme.Hex(0xD8FFF2) : UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tgt.transform, 14, 2, 14, 2);

            var sk = SkillEngine.SkillForPet(pet, 1, 1, db);
            if (sk != null)
            {
                var skCard = UiKit.CreateRoundedPanel("SkCard", pbrt, UiTheme.Hex(0x07131A, 0.80f), new Color(tc.r, tc.g, tc.b, 0.36f), 18, 1.6f);
                var skRt = UiKit.AnchorBottom((RectTransform)skCard.transform, 18f, 884f, 152f);

                var skIc = UiKit.CreateSkillCircleIcon(skRt, AssetLoader.SkillIconPath(sk.Id), 76f, false, tc, sk.Name);
                UiKit.AnchorTopLeft(skIc, 18f, 38f, 76f, 76f);

                var skTitle = UiKit.CreateText("SkNm", skRt, $"绝技 · {sk.Name}", 32, tc, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skTitle.transform, 110f, 14f, 756f, 38f);

                var skDesc = UiKit.CreateText("SkDesc", skRt, sk.Desc ?? "", 30, UiTheme.Hex(0xDCECE8), TextAnchor.UpperLeft, false, false);
                skDesc.resizeTextForBestFit = true;
                skDesc.resizeTextMinSize = 27;
                skDesc.resizeTextMaxSize = 30;
                UiKit.AnchorBottomLeft((RectTransform)skDesc.transform, 110f, 14f, 756f, 84f);
            }

            // 底部呼吸继续提示
            var contTxt = UiKit.CreateText("ContinueHint", spotRoot, "◆  轻触任意处继续  ◆", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)contTxt.transform, 80f + botSafe, 680f, 46f);
            UiKit.AddOutline(contTxt, UiTheme.Hex(0x06141A), 2.0f);

            // 入场双层白热核变形星爆 + 冲击波环（Additive）
            var spotRing = CreateAdditiveFxImage("SpotShockRing", spotRoot, FxShockRingPath, new Color(tc.r, tc.g, tc.b, 0.92f));
            UiKit.AnchorCenter((RectTransform)spotRing.transform, 0f, 110f, 640f, 640f);
            var spotBurst = CreateAdditiveFxImage("SpotBurst", spotRoot, FxBurstPath, new Color(tc.r, tc.g, tc.b, 0.96f));
            UiKit.AnchorCenter((RectTransform)spotBurst.transform, 0f, 110f, 780f, 780f);
            var spotBurstCore = CreateAdditiveFxImage("SpotBurstCore", spotRoot, FxBurstPath, new Color(1f, 0.99f, 0.94f, 0.90f));
            UiKit.AnchorCenter((RectTransform)spotBurstCore.transform, 0f, 110f, 560f, 560f);

            if (includeSkipBtn)
            {
                CreateCeremonySkipButton(spotRoot);
            }
            return spotRoot;
        }

        // ═══════════ 自动化真机审计预览入口（仅 TestHarness 巡检调用） ═══════════

        public void ShowAuditCeremonyPeakPreview(int rarity = 4)
        {
            if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            Color tc = TierPrimaryColor(rarity);
            Color sc = TierSecondaryColor(rarity);

            UiKit.CreateCoverBackground("CeremonyBg", _resultLayer, CeremonyBgPath);
            var scrim = UiKit.CreateImage("CeremonyScrim", _resultLayer, new Color(0.01f, 0.04f, 0.07f, 0.48f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            var floorPivot = UiKit.CreateRect("AltarFloorPivot", _resultLayer);
            UiKit.AnchorCenter(floorPivot, 0f, -206f, 640f, 640f);
            floorPivot.localScale = new Vector3(1.16f, 0.34f, 1f);
            var floorSeal = CreateAdditiveFxImage("AltarFloorSeal", floorPivot, FxMandalaPath, new Color(sc.r, sc.g, sc.b, 0.88f));
            var frt = UiKit.AnchorCenter((RectTransform)floorSeal.transform, 0f, 0f, 620f, 620f);

            var vortex = CreateAdditiveFxImage("Vortex", _resultLayer, FxVortexPath, new Color(tc.r, tc.g, tc.b, 0.56f));
            var vrt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, 96f, 780f, 780f);

            var mandala = CreateAdditiveFxImage("Mandala", _resultLayer, FxMandalaPath, new Color(tc.r, tc.g, tc.b, 0.84f));
            var mrt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, 96f, 840f, 840f);

            var eggHost = UiKit.CreateRect("EggHost", _resultLayer);
            UiKit.AnchorCenter(eggHost, 0f, 96f, 440f, 540f);
            var eggBloom = CreateAdditiveAuraImage("EggBackBloom", eggHost, new Color(tc.r, tc.g, tc.b, 0.86f));
            UiKit.AnchorCenter((RectTransform)eggBloom.transform, 0f, 0f, 600f, 660f);
            var eggHero = UiKit.CreateSpriteImage("EggHero", eggHost, EggHeroPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)eggHero.transform, 0f, 0f, 388f, 496f);
            var crack = CreateAdditiveFxImage("Crack", eggHost, FxCrackPath, new Color(tc.r, tc.g, tc.b, 0.76f));
            UiKit.AnchorCenter((RectTransform)crack.transform, 0f, -2f, 420f, 506f);
            var crackCore = CreateAdditiveFxImage("CrackCore", eggHost, FxCrackPath, new Color(1f, 0.99f, 0.94f, 0.28f));
            UiKit.AnchorCenter((RectTransform)crackCore.transform, 0f, -2f, 404f, 488f);

            var skyBolt = CreateAdditiveFxImage("SkyBolt", _resultLayer, FxSkyBoltPath, new Color(tc.r, tc.g, tc.b, 0.95f));
            UiKit.AnchorCenter((RectTransform)skyBolt.transform, 0f, 410f, 520f, 1080f);
            var skyBoltCore = CreateAdditiveFxImage("SkyBoltCore", _resultLayer, FxSkyBoltPath, new Color(1f, 0.99f, 0.94f, 0.78f));
            UiKit.AnchorCenter((RectTransform)skyBoltCore.transform, 0f, 410f, 320f, 1060f);

            var shockRing = CreateAdditiveFxImage("ShockRing", _resultLayer, FxShockRingPath, new Color(sc.r, sc.g, sc.b, 0.76f));
            UiKit.AnchorCenter((RectTransform)shockRing.transform, 0f, 96f, 760f, 760f);

            var burst = CreateAdditiveFxImage("Starburst", _resultLayer, FxBurstPath, new Color(tc.r, tc.g, tc.b, 0.48f));
            var anaRt = UiKit.AnchorCenter((RectTransform)burst.transform, 0f, 96f, 660f, 660f);
            anaRt.localScale = new Vector3(1.65f, 0.56f, 1f);

            var fakeoutBanner = UiKit.CreatePill("FakeoutBanner", _resultLayer, UiTheme.Hex(0x160C04, 0.92f), UiTheme.Hex(0xFFE078), 3f);
            var fbrt = UiKit.AnchorTop((RectTransform)fakeoutBanner.transform, PortraitViewport.TopSafeInsetDesign + 178f, 680f, 76f);
            var fbTxt = UiKit.CreateText("T", fbrt, rarity >= 4 ? "◆  鸿蒙升华 · 绝世降临  ◆" : "◆  灵脉逆袭 · 仙品降世  ◆",
                40, UiTheme.Hex(0xFFF4BE), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)fbTxt.transform, 18, 4, 18, 4);
            UiKit.AddOutline(fbTxt, UiTheme.Hex(0x4E2204), 2.4f);

            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            var subPill = UiKit.CreatePill("CeremonySubPill", _resultLayer, UiTheme.Hex(0x0A1B23, 0.88f), new Color(tc.r, tc.g, tc.b, 0.78f), 2f);
            var sprt = UiKit.AnchorBottom((RectTransform)subPill.transform, 152f + botSafe, 740f, 56f);
            var subTxt = UiKit.CreateText("SubT", sprt, "◆  九霄天雷启阵 · 品质逆袭升阶  ◆", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)subTxt.transform, 16, 2, 16, 2);

            var skipHint = UiKit.CreateText("SkipHint", _resultLayer, "轻触右上跳过，立即揭晓全部灵宠", 30, UiTheme.Hex(0xC6E0DC), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)skipHint.transform, 88f + botSafe, 760f, 40f);
            UiKit.AddOutline(skipHint, UiTheme.Hex(0x06141A), 1.8f);

            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>() ?? _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = mrt;
            fx.SecondaryRing = vrt;
            fx.FloorSeal = frt;
            fx.FloatCards.Clear();
            fx.Petals.Clear();
            fx.Sheens.Clear();

            CreateCeremonySkipButton(_resultLayer);
        }

        public void ShowAuditSovereignSpotlightPreview()
        {
            if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            var db = BalanceDatabase.Instance;
            PetDef highPet = null;
            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                if (db.Root.Pets[i].Rarity >= 4) { highPet = db.Root.Pets[i]; break; }
            }
            if (highPet == null && db.Root.Pets.Count > 0) highPet = db.Root.Pets[0];
            if (highPet == null) return;

            var outcome = new GachaPullOutcome
            {
                PetId = highPet.Id,
                Rarity = highPet.Rarity,
                Duplicate = false,
                Shards = 0,
                Universal = 0,
            };
            var spot = BuildSovereignSpotlightOverlay(outcome, highPet, includeSkipBtn: true, onTapContinue: () =>
            {
                _resultLayer.gameObject.SetActive(false);
            });
            var burstTf = spot.Find("SpotBurst");
            if (burstTf != null) burstTf.gameObject.SetActive(false);
            var burstCoreTf = spot.Find("SpotBurstCore");
            if (burstCoreTf != null) burstCoreTf.gameObject.SetActive(false);
            var ringTf = spot.Find("SpotShockRing");
            if (ringTf != null) ringTf.gameObject.SetActive(false);
        }

        // ═══════════ ACT V: 最终庆典汇总屏（单抽 & 十连升级版） ═══════════

        private void SetupResultBackdrop(bool allDup, int maxRarity, string titleText, string subtitleText = null)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("ResBg", _resultLayer, CeremonyBgPath);
            var scrim = UiKit.CreateImage("Scrim", _resultLayer, UiTheme.Hex(0x051018, allDup ? 0.56f : 0.62f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            Color tc = TierPrimaryColor(maxRarity);
            var rays = CreateAdditiveFxImage("Rays", _resultLayer, FxMandalaPath, new Color(tc.r, tc.g, tc.b, maxRarity >= 3 ? 0.44f : 0.26f));
            var raysRt = UiKit.AnchorCenter((RectTransform)rays.transform, 0f, 200f, 960f, 960f);

            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>();
            if (fx == null) fx = _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = raysRt;
            fx.SecondaryRing = null;
            fx.FloorSeal = null;
            fx.AuraPulse = null;
            fx.FloatCards.Clear();
            fx.Petals.Clear();
            fx.Sheens.Clear();

            int petalCount = maxRarity >= 3 ? 20 : 14;
            for (int i = 0; i < petalCount; i++)
            {
                Color ptCol = maxRarity >= 3 && i % 2 == 0
                    ? new Color(tc.r, tc.g, tc.b, 0.78f)
                    : new Color(1f, 0.96f, 0.88f, 0.62f + (i % 3) * 0.12f);
                var pt = CreateAdditiveFxImage($"Petal_{i}", _resultLayer, FxMotePath, ptCol);
                float sz = 18f + (i % 4) * 8f;
                float px = ((i * 173) % 980) - 490f;
                float py = ((i * 211) % 1600) - 800f;
                var prt = UiKit.AnchorCenter((RectTransform)pt.transform, px, py, sz, sz);
                fx.Petals.Add((prt, -(44f + (i % 5) * 18f), 20f + (i % 3) * 12f, ((i % 2 == 0) ? 1f : -1f) * (30f + (i % 4) * 12f), -980f, 980f));
            }

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            var hdr = UiKit.CreateNamePlaque("ResultHdr", _resultLayer, titleText, plate: "modal", width: 640f, height: 144f, fontSize: 52);
            UiKit.AnchorTop(hdr, topSafe + 28f, 640f, 144f);

            string subLine = subtitleText ?? (allDup ? "——  重复结缘 · 自动凝炼灵宠碎片  ——" : null);
            if (!string.IsNullOrEmpty(subLine))
            {
                var subPill = UiKit.CreatePill("ResultSubPill", _resultLayer, UiTheme.Hex(0x0E222A, 0.88f), new Color(tc.r, tc.g, tc.b, 0.65f), 1.8f);
                var sprt = UiKit.AnchorTop((RectTransform)subPill.transform, topSafe + 176f, 896f, 50f);
                var subTxt = UiKit.CreateText("DupSub", sprt, subLine, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)subTxt.transform, 14, 2, 14, 2);
            }
        }

        public void ShowAuditSingleResultPreview(int rarity = 3, bool duplicate = true)
        {
            if (_revealCo != null) { StopCoroutine(_revealCo); _revealCo = null; }
            var db = BalanceDatabase.Instance;
            PetDef picked = null;
            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                if (db.Root.Pets[i].Rarity == rarity) { picked = db.Root.Pets[i]; break; }
            }
            if (picked == null && db.Root.Pets.Count > 0) picked = db.Root.Pets[0];
            if (picked == null) return;
            var outcome = new GachaPullOutcome
            {
                PetId = picked.Id,
                Rarity = picked.Rarity,
                Duplicate = duplicate,
                Shards = duplicate ? (rarity >= 4 ? 30 : (rarity == 3 ? 20 : 10)) : 0,
                Universal = duplicate && rarity >= 3 ? 2 : 0,
            };
            ShowSingleResult(outcome, wasFree: false);
        }

        private void ShowSingleResult(GachaPullOutcome o, bool wasFree)
        {
            var db = BalanceDatabase.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) { BuildScene(); return; }

            bool isFirstSummonFlow = PlayerData.Instance.NormalStagesClearedCount() == 1
                && !PlayerData.Instance.IsTutorialDone("skillHint");

            // 单抽（无论新宠还是重复转化碎片）100% 统一呈现大尺寸品质色卡片；首抽流程隐藏顶部冗长副标题，替换为单行极简行动指引框！
            string subtitle = isFirstSummonFlow
                ? ""
                : (o.Duplicate
                    ? (o.Universal > 0
                        ? $"◆  已结缘灵宠 · 转化为 +{o.Shards} 专属碎片 · 附赠 +{o.Universal} 通用碎片  ◆"
                        : $"◆  已结缘灵宠 · 自动凝炼为 +{o.Shards} 专属碎片  ◆")
                    : $"◆  {TierBannerTitle(o.Rarity)} · 新灵宠已加入图鉴  ◆");
            SetupResultBackdrop(o.Duplicate, o.Rarity, o.Duplicate ? "召唤结果 · 碎片转化" : "召唤结果", subtitle);
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            RectTransform firstSummonGuideRt = null;
            Text firstSummonGuideLbl = null;
            if (isFirstSummonFlow)
            {
                bool alreadyEquipped = PlayerData.Instance.IsInTeam(o.PetId);
                string initGuide = alreadyEquipped
                    ? "已上阵！点下方<color=#A82814>「挑战 1-2」</color>试大招"
                    : "点「一键替换」，让<color=#A82814>新 SSR 出战</color>！";
                var (rtG, lbl) = GuideOverlays.ShowPersistentTaskBanner(
                    _resultLayer, initGuide, anchorTop: true, topOffset: topSafe + 178f, maxWidth: 680f);
                firstSummonGuideRt = rtG;
                firstSummonGuideLbl = lbl;
            }

            const float cardW = 420f;
            float cardH = isFirstSummonFlow ? 604f : 660f;
            float cardTop = isFirstSummonFlow ? topSafe + 302f : topSafe + 236f;
            Color tc = TierPrimaryColor(o.Rarity);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>();

            var cardHalo = CreateAdditiveAuraImage("SingleHalo", _resultLayer,
                new Color(tc.r, tc.g, tc.b, o.Rarity >= 4 ? 0.90f : (o.Rarity == 3 ? 0.76f : (o.Rarity == 2 ? 0.52f : 0.34f))));
            UiKit.AnchorTop((RectTransform)cardHalo.transform, cardTop - 50f, cardW + 230f, cardH + 190f);

            var cardRoot = UiKit.CreateRect("ResultCardRoot", _resultLayer);
            UiKit.AnchorTop(cardRoot, cardTop, cardW, cardH);
            BuildSingleRarityCardVisual(cardRoot, o, cardW, cardH, sheenTicker: fx, allowTapPreview: true);

            // 精选对比卡置于单抽品质卡片与底部主钮之间（保留首抽兴奋期纯自愿看视频再抽 IAA 钩子）
            bool showFirstSummonAdPull = isFirstSummonFlow
                && !wasFree
                && PlayerData.Instance.AdRemainingToday("free_gacha_pull") > 0;
            float cardBottom = cardTop + cardH;
            float footerTop = PortraitViewport.DesignH - (64f + botSafe + 122f + (showFirstSummonAdPull ? 108f : 0f));
            float availH = footerTop - cardBottom;
            float panelH = o.Duplicate ? 228f : 304f;
            float compareY = availH > panelH + 24f ? cardBottom + (availH - panelH) * 0.48f : cardBottom + 16f;
            RectTransform footerHost = null;
            if (isFirstSummonFlow)
            {
                footerHost = UiKit.CreateRect("ResultFooterHost", _resultLayer);
                UiKit.Stretch(footerHost);
            }

            BuildCompareCard(_resultLayer, o, compareY, onQuickEquipped: () =>
            {
                if (firstSummonGuideRt != null && firstSummonGuideLbl != null)
                {
                    GuideOverlays.UpdateCompactTaskBannerText(
                        firstSummonGuideRt, firstSummonGuideLbl, "已上阵！点下方<color=#A82814>「挑战 1-2」</color>试大招", maxWidth: 680f);
                }
                if (isFirstSummonFlow && footerHost != null)
                {
                    UiKit.ClearChildren(footerHost);
                    BuildFirstSummonToStage1_2Footer(footerHost, botSafe, equippedNewPet: true, showBonusAdPull: showFirstSummonAdPull);
                }
            });

            if (isFirstSummonFlow && footerHost != null)
            {
                BuildFirstSummonToStage1_2Footer(footerHost, botSafe, equippedNewPet: PlayerData.Instance.IsInTeam(o.PetId), showBonusAdPull: showFirstSummonAdPull);
            }
            else
            {
                BuildResultFooter(isTen: false, wasFree: wasFree, botSafe: botSafe);
            }
        }

        /// <summary>单抽专属大尺寸四阶精工品质色卡片（手绘四阶意境画底 + 3D浮雕宝石金属框 + 高清全身立绘 + Additive 晶钻扫光）。</summary>
        private void BuildSingleRarityCardVisual(
            RectTransform cardRoot,
            GachaPullOutcome o,
            float cardW,
            float cardH,
            GachaFxTicker sheenTicker = null,
            bool allowTapPreview = false)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) return;

            Color tc = TierPrimaryColor(o.Rarity);
            Color sc = TierSecondaryColor(o.Rarity);

            // 1. 底层：满幅无厚框手绘四阶意境画底 + 内置体积光柱（翠玉竹月R / 沧溟星海SR / 紫微星涡SSR / 鸿蒙金阙UR）
            var bgImg = UiKit.CreateSpriteImage("CardBg", cardRoot, TierCardBgPath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)bgImg.transform);

            // 2. 中层：满幅居中 512×640 高清全身立绘（去重厚老气相框，立绘占满 93% 宽 × 72% 高居中展示！）
            var petClip = new GameObject("PetClip", typeof(RectTransform), typeof(RectMask2D));
            petClip.transform.SetParent(cardRoot, false);
            var pcRt = UiKit.Stretch((RectTransform)petClip.transform, 4, 4, 4, 4);

            if (o.Rarity >= 2)
            {
                var cardBeam = CreateAdditiveFxImage("CardBeam", pcRt, FxPillarPath,
                    new Color(tc.r, tc.g, tc.b, o.Rarity >= 4 ? 0.42f : (o.Rarity == 3 ? 0.30f : 0.18f)), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)cardBeam.transform, 0f, 36f, cardW * 0.78f, cardH * 1.15f);
            }

            int star = o.Duplicate ? pd.PetStar(pet.Id) : 1;
            string skin = o.Duplicate ? pd.EquippedSkinOf(pet.Id) : null;
            var av = CreateLargePetShowcaseImage("Av", pcRt, pet.Id, star, skin);
            UiKit.AnchorTop((RectTransform)av.transform, 22f, cardW - 28f, cardH * 0.72f);

            // 3. 上层：极简无框 4× 超采流光琉璃细边（>98% 通透视野，彻底摒弃老气厚重雕花框！）
            var frame = UiKit.CreateSpriteImage("RarityFrame", cardRoot, TierCardFramePath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)frame.transform);

            // 4. SSR / UR 专属光学 Additive 晶钻斜向扫光
            if (o.Rarity >= 3 && sheenTicker != null)
            {
                var maskObj = new GameObject("SheenClip", typeof(RectTransform), typeof(RectMask2D));
                maskObj.transform.SetParent(cardRoot, false);
                var mRt = UiKit.Stretch((RectTransform)maskObj.transform, 4, 4, 4, 4);
                var sheen = UiKit.CreateImage("Sheen", mRt, new Color(sc.r, sc.g, sc.b, o.Rarity >= 4 ? 0.34f : 0.24f));
                sheen.sprite = UiKit.WhiteSprite;
                if (BattleMaterials.Additive != null) sheen.material = BattleMaterials.Additive;
                var sRt = UiKit.AnchorCenter((RectTransform)sheen.transform, -cardW, 0f, 64f, cardH * 1.45f);
                sRt.localEulerAngles = new Vector3(0f, 0f, -24f);
                sheenTicker.Sheens.Add((sRt, o.Rarity >= 4 ? 1.05f : 0.82f, cardW * 1.24f));
            }

            // 5. 左上 T0 浮雕品质纹章 + 右上五行属性珠
            var rb = UiKit.CreateRarityBadge(cardRoot, pet.Rarity, 84f);
            UiKit.AnchorTopLeft(rb, 16f, 16f, rb.sizeDelta.x, rb.sizeDelta.y);

            var elOrb = UiKit.CreateSpriteImage("ElOrb", cardRoot, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)elOrb.transform, 18f, 18f, 58f, 58f);

            // 6. 底栏暗幕渐隐名牌 + NEW / 碎片转化高辨识状态标
            Color nameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF3B8) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
            var nmTxt = UiKit.CreateText("Nm", cardRoot, pet.Name, 42, nameCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorBottom((RectTransform)nmTxt.transform, 94f, cardW - 36f, 54f);
            UiKit.AddOutline(nmTxt, UiTheme.Hex(0x0A1216), 2.8f);

            if (!o.Duplicate)
            {
                var newSeal = UiKit.CreateSpriteImage("NewBadge", cardRoot, "subpackages/pkg-scene/images/ui/badge/gacha_result_new.png", preserveAspect: true);
                var nsrt = UiKit.AnchorBottom((RectTransform)newSeal.transform, 28f, 168f, 50f);
                var nst = UiKit.CreateText("NewTxt", nsrt, "NEW", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)nst.transform);
                UiKit.AddOutline(nst, UiTheme.Hex(0x203D18), 2f);
            }
            else
            {
                var shPill = UiKit.CreatePill("SingleShardPill", cardRoot, UiTheme.Hex(0x0B2D22, 0.96f), new Color(tc.r, tc.g, tc.b, 0.92f), 2.4f);
                var shrt = UiKit.AnchorBottom((RectTransform)shPill.transform, 28f, 306f, 50f);
                string shText = o.Universal > 0 ? $"+{o.Shards}碎片 · 通用+{o.Universal}" : $"已结缘 · +{o.Shards}碎片";
                var sh = UiKit.CreateText("Sh", shrt, shText, 30, UiTheme.Hex(0xB8FFE2), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)sh.transform, 10, 2, 10, 2);
                UiKit.AddOutline(sh, UiTheme.Hex(0x061D14), 1.8f);
            }

            if (allowTapPreview)
            {
                var hit = UiKit.CreateImage("TapInspect", cardRoot, new Color(0, 0, 0, 0), raycast: true);
                UiKit.Stretch((RectTransform)hit.transform);
                var btn = hit.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                cardRoot.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlayUiClick(0.75f);
                    AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.GachaReveal);
                    RectTransform spot = null;
                    spot = BuildSovereignSpotlightOverlay(o, pet, includeSkipBtn: false, onTapContinue: () =>
                    {
                        if (spot != null) Destroy(spot.gameObject);
                    });
                    var burstTf = spot.Find("SpotBurst");
                    if (burstTf != null) burstTf.gameObject.SetActive(false);
                    var burstCoreTf = spot.Find("SpotBurstCore");
                    if (burstCoreTf != null) burstCoreTf.gameObject.SetActive(false);
                    var ringTf = spot.Find("SpotShockRing");
                    if (ringTf != null) ringTf.gameObject.SetActive(false);
                });
            }
        }

        private void ShowTenResult(List<GachaPullOutcome> outcomes)
        {
            bool allDup = true;
            int maxRarity = 1;
            int urCnt = 0, ssrCnt = 0, srCnt = 0, newCnt = 0;
            for (int i = 0; i < outcomes.Count; i++)
            {
                if (!outcomes[i].Duplicate) { allDup = false; newCnt++; }
                if (outcomes[i].Rarity > maxRarity) maxRarity = outcomes[i].Rarity;
                if (outcomes[i].Rarity >= 4) urCnt++;
                else if (outcomes[i].Rarity == 3) ssrCnt++;
                else if (outcomes[i].Rarity == 2) srCnt++;
            }

            var parts = new List<string>(4);
            if (urCnt > 0) parts.Add($"UR×{urCnt}");
            if (ssrCnt > 0) parts.Add($"SSR×{ssrCnt}");
            if (srCnt > 0) parts.Add($"SR×{srCnt}");
            parts.Add(newCnt > 0 ? $"新结缘×{newCnt}" : "凝炼碎片");
            string summaryLine = string.Join(" · ", parts) + " · 点卡重温";

            SetupResultBackdrop(allDup, maxRarity, allDup ? "碎片转化" : "十连庆典", summaryLine);
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            // 精算大卡幅 2×5 阵列（196×324，满宽呈现超大全身灵宠立绘 + 四阶浮雕宝石框一眼辨品质！）
            const float cw = 196f;
            const float ch = 324f;
            const float gapX = 12f;
            const float gapY = 22f;
            float startY = topSafe + 236f;

            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>();
            for (int i = 0; i < outcomes.Count; i++)
            {
                var o = outcomes[i];
                int row = i / 5;
                int col = i % 5;
                float cx = (col - 2) * (cw + gapX);
                float cy = startY + row * (ch + gapY);

                // 光学 Additive 品质外光环（SR 蔚蓝晕 / SSR 璀璨紫晕 / UR 烈阳橙金强晕！）
                Color tc = TierPrimaryColor(o.Rarity);
                if (o.Rarity >= 2)
                {
                    float glowA = o.Rarity >= 4 ? 0.94f : (o.Rarity == 3 ? 0.78f : 0.48f);
                    float padW = o.Rarity >= 4 ? 96f : (o.Rarity == 3 ? 76f : 48f);
                    float padH = o.Rarity >= 4 ? 78f : (o.Rarity == 3 ? 60f : 38f);
                    var glow = CreateAdditiveAuraImage($"Glow_{i}", _resultLayer, new Color(tc.r, tc.g, tc.b, glowA));
                    UiKit.AnchorTop((RectTransform)glow.transform, cy - padH * 0.5f, cw + padW, ch + padH, cx);
                }

                var slotRt = UiKit.CreateRect($"TenSlot_{i}", _resultLayer);
                UiKit.AnchorTop(slotRt, cy, cw, ch, cx);
                BuildTenResultCardVisual(slotRt, o, i, cw, ch, allowTapPreview: true, sheenTicker: fx);
            }

            // 精选对比卡置于 2×5 卡阵与底部双钮之间居中平衡位置
            var featured = PickFeaturedOutcome(outcomes);
            if (featured != null)
            {
                float gridBottom = startY + 2 * ch + gapY;
                float footerTop = PortraitViewport.DesignH - (64f + botSafe + 122f);
                float availH = footerTop - gridBottom;
                float panelH = featured.Duplicate ? 228f : 304f;
                float compareY = availH > panelH + 24f ? gridBottom + (availH - panelH) * 0.46f : gridBottom + 18f;
                BuildCompareCard(_resultLayer, featured, compareY);
            }

            BuildResultFooter(isTen: true, wasFree: false, botSafe: botSafe);
        }

        /// <summary>创建高精全身立绘（严禁拿半身裁切头像凑数：若高星/皮肤立绘仍在异步加载，优先用基础全身立绘兜底，加载完瞬切高清全身立绘）。</summary>
        private static Image CreateLargePetShowcaseImage(string name, Transform parent, string petId, int star, string skinId)
        {
            string showcasePath = AssetLoader.PetShowcasePath(petId, star, skinId);
            var syncShowcase = AssetLoader.LoadSpriteSync(showcasePath);
            if (syncShowcase != null)
            {
                var img = UiKit.CreateImage(name, parent, Color.white);
                img.sprite = syncShowcase;
                img.preserveAspect = true;
                return img;
            }

            // 优先回退到同灵宠 1★ 基础全身立绘（绝不展示半身裁切头像！）
            var baseFullBody = (star != 1 || !string.IsNullOrEmpty(skinId))
                ? AssetLoader.LoadSpriteSync(AssetLoader.PetShowcasePath(petId, 1, null))
                : null;
            var imgAsync = UiKit.CreateImage(name, parent, baseFullBody != null ? Color.white : new Color(1f, 1f, 1f, 0f));
            imgAsync.sprite = baseFullBody;
            imgAsync.preserveAspect = true;
            AssetLoader.LoadSpriteAsync(showcasePath, loaded =>
            {
                if (imgAsync != null && loaded != null)
                {
                    imgAsync.sprite = loaded;
                    imgAsync.color = Color.white;
                }
            });
            return imgAsync;
        }

        private void BuildTenResultCardVisual(
            RectTransform host,
            GachaPullOutcome o,
            int i,
            float cw,
            float ch,
            bool allowTapPreview,
            GachaFxTicker sheenTicker = null)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) return;

            Color tc = TierPrimaryColor(o.Rarity);
            Color sc = TierSecondaryColor(o.Rarity);

            // 1. 底层：满幅无厚框手绘四阶意境画底 + 内置体积光柱（翠玉竹月R / 沧溟星海SR / 紫微星涡SSR / 鸿蒙金阙UR）
            var cardBg = UiKit.CreateSpriteImage("TierBg", host, TierCardBgPath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)cardBg.transform);

            // 2. 中层：满幅居中 512×640 高清全身立绘（94% 宽 × 72% 高居中大方呈现，彻底告别半身裁切与厚框挤压！）
            var petClip = new GameObject("PetClip", typeof(RectTransform), typeof(RectMask2D));
            petClip.transform.SetParent(host, false);
            var pcRt = UiKit.Stretch((RectTransform)petClip.transform, 4, 4, 4, 4);

            if (o.Rarity >= 3)
            {
                var cardBeam = CreateAdditiveFxImage("CardBeam", pcRt, FxPillarPath,
                    new Color(tc.r, tc.g, tc.b, o.Rarity >= 4 ? 0.40f : 0.28f), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)cardBeam.transform, 0f, 20f, cw * 0.80f, ch * 1.15f);
            }

            int star = o.Duplicate ? pd.PetStar(pet.Id) : 1;
            string skin = o.Duplicate ? pd.EquippedSkinOf(pet.Id) : null;
            var petImg = CreateLargePetShowcaseImage("PetArt", pcRt, pet.Id, star, skin);
            UiKit.AnchorTop((RectTransform)petImg.transform, 10f, cw - 12f, ch * 0.72f);

            // 3. 上层：极简无框 4× 超采流光琉璃细边（>98% 通透视野，星铁/鸣潮级轻奢无重框质感！）
            var frame = UiKit.CreateSpriteImage("TierFrame", host, TierCardFramePath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)frame.transform);

            // 4. SSR (紫) / UR (橙金) 卡片专属光学 Additive 晶钻扫光
            if (o.Rarity >= 3 && sheenTicker != null)
            {
                var maskObj = new GameObject("SheenClip", typeof(RectTransform), typeof(RectMask2D));
                maskObj.transform.SetParent(host, false);
                var mRt = UiKit.Stretch((RectTransform)maskObj.transform, 4, 4, 4, 4);
                var sheen = UiKit.CreateImage("Sheen", mRt, new Color(sc.r, sc.g, sc.b, o.Rarity >= 4 ? 0.34f : 0.24f));
                sheen.sprite = UiKit.WhiteSprite;
                if (BattleMaterials.Additive != null) sheen.material = BattleMaterials.Additive;
                var sRt = UiKit.AnchorCenter((RectTransform)sheen.transform, -cw, 0f, 40f, ch * 1.45f);
                sRt.localEulerAngles = new Vector3(0f, 0f, -24f);
                sheenTicker.Sheens.Add((sRt, o.Rarity >= 4 ? 1.05f : 0.82f, cw * 1.24f));
            }

            // 5. 左上 T0 浮雕品质纹章（50px 醒目尺寸）
            var rb = UiKit.CreateRarityBadge(host, pet.Rarity, 50f);
            UiKit.AnchorTopLeft(rb, 8f, 8f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 6. 底栏渐隐暗幕名牌区（高对比暖白/浅金字 + 深墨描边，完美位于全身立绘脚底之下）
            Color nameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF3B8) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
            var nm = UiKit.CreateText("Nm", host, pet.Name, 30, nameCol, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)nm.transform, 52f, cw - 14f, 38f);
            UiKit.AddOutline(nm, UiTheme.Hex(0x071014), 2.2f);

            if (!o.Duplicate)
            {
                var nw = UiKit.CreateSpriteImage("NewBg", host, "subpackages/pkg-scene/images/ui/badge/gacha_result_new.png", preserveAspect: true);
                var nwrt = UiKit.AnchorBottom((RectTransform)nw.transform, 10f, 114f, 36f);
                var nt = UiKit.CreateText("T", nwrt, "NEW", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)nt.transform);
                UiKit.AddOutline(nt, UiTheme.Hex(0x1E3C16), 1.6f);
            }
            else
            {
                var shPill = UiKit.CreatePill("ShardPill", host, UiTheme.Hex(0x0B2D22, 0.94f), new Color(tc.r, tc.g, tc.b, 0.88f), 1.8f);
                var shrt = UiKit.AnchorBottom((RectTransform)shPill.transform, 10f, 152f, 36f);
                var sh = UiKit.CreateText("Sh", shrt, $"+{o.Shards}碎片", 30, UiTheme.Hex(0xB4FFE0), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)sh.transform, 6, 2, 6, 2);
                UiKit.AddOutline(sh, UiTheme.Hex(0x071F16), 1.6f);
            }

            if (allowTapPreview)
            {
                var hit = UiKit.CreateImage("TapInspect", host, new Color(0, 0, 0, 0), raycast: true);
                UiKit.Stretch((RectTransform)hit.transform);
                var btn = hit.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                host.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlayUiClick(0.75f);
                    AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.GachaReveal);
                    RectTransform spot = null;
                    spot = BuildSovereignSpotlightOverlay(o, pet, includeSkipBtn: false, onTapContinue: () =>
                    {
                        if (spot != null) Destroy(spot.gameObject);
                    });
                    var burstTf = spot.Find("SpotBurst");
                    if (burstTf != null) burstTf.gameObject.SetActive(false);
                    var burstCoreTf = spot.Find("SpotBurstCore");
                    if (burstCoreTf != null) burstCoreTf.gameObject.SetActive(false);
                    var ringTf = spot.Find("SpotShockRing");
                    if (ringTf != null) ringTf.gameObject.SetActive(false);
                });
            }
        }

        private static GachaPullOutcome PickFeaturedOutcome(List<GachaPullOutcome> outcomes)
        {
            GachaPullOutcome best = null;
            for (int i = 0; i < outcomes.Count; i++)
            {
                var o = outcomes[i];
                if (best == null) { best = o; continue; }
                if (!o.Duplicate && best.Duplicate) { best = o; continue; }
                if (o.Duplicate == best.Duplicate && o.Rarity > best.Rarity) best = o;
            }
            return best;
        }

        private static void CreateNewBadge(Transform parent, float topY, float w, float h, int fontSize)
        {
            var img = UiKit.CreateSpriteImage("NewBadge", parent, "subpackages/pkg-scene/images/ui/badge/gacha_result_new.png", preserveAspect: true);
            var rt = UiKit.AnchorTop((RectTransform)img.transform, topY, w, h);
            var txt = UiKit.CreateText("NewTxt", rt, "NEW", fontSize, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform);
            UiKit.AddOutline(txt, UiTheme.Hex(0x2D4A20), 2f);
        }

        private void BuildCompareCard(RectTransform parent, GachaPullOutcome o, float topY, Action onQuickEquipped = null)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) return;

            Color tc = TierPrimaryColor(o.Rarity);
            Color sc = TierSecondaryColor(o.Rarity);
            const float panelW = 972f;
            float panelH = o.Duplicate ? 228f : 304f;

            // 2026 Tier-0 暗玉毛玻璃流光横舱（彻底摒弃旧版刺眼米黄纸板框，与深邃星夜云台和无重框琉璃卡 100% 融为一体！）
            var panel = UiKit.CreateRoundedPanel(
                "ComparePanel",
                parent,
                UiTheme.Hex(0x07151E, 0.86f),
                new Color(tc.r, tc.g, tc.b, 0.68f),
                22,
                2.0f);
            var prt = UiKit.AnchorTop((RectTransform)panel.transform, topY, panelW, panelH);

            // 顶部极细光学高光线（玻璃切面反光质感）
            var topGlint = UiKit.CreateImage("TopGlint", prt, new Color(sc.r, sc.g, sc.b, 0.42f));
            topGlint.sprite = UiKit.WhiteSprite;
            if (BattleMaterials.Additive != null) topGlint.material = BattleMaterials.Additive;
            UiKit.AnchorTop((RectTransform)topGlint.transform, 1f, panelW - 88f, 2f);

            if (o.Duplicate)
            {
                int ownShards = pd.PetShards(pet.Id);
                int curStar = pd.PetStar(pet.Id);
                var needOpt = pd.StarUpCost(pet.Id);
                int need = needOpt ?? Math.Max(1, ownShards);
                bool canStarUp = needOpt.HasValue && ownShards >= need;
                float ratio = needOpt.HasValue ? Mathf.Clamp01((float)ownShards / Math.Max(1, need)) : 1f;

                // 左侧精选灵宠全身微缩展台 + 光学品质光晕 + T0 浮雕纹章
                var thumbGlow = CreateAdditiveAuraImage("ThumbGlow", prt, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.56f : 0.34f));
                UiKit.AnchorTopLeft((RectTransform)thumbGlow.transform, 12f, 16f, 168f, 196f);

                string skin = pd.EquippedSkinOf(pet.Id);
                var thumbArt = CreateLargePetShowcaseImage("ThumbPet", prt, pet.Id, curStar, skin);
                UiKit.AnchorTopLeft((RectTransform)thumbArt.transform, 24f, 24f, 144f, 176f);

                var thumbCrest = UiKit.CreateRarityBadge(prt, pet.Rarity, 42f);
                UiKit.AnchorTopLeft(thumbCrest, 16f, 16f, thumbCrest.sizeDelta.x, thumbCrest.sizeDelta.y);

                // 中段文字与星穹进度条（可升星时右侧空出「立即升星」金钮位）
                float midX = 186f;
                float midW = canStarUp ? 512f : 748f;

                Color nameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF2B6) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
                var hdr = UiKit.CreateText("Hdr", prt, $"{pet.Name}  ·  {curStar}星", 36, nameCol, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                UiKit.AnchorTopLeft((RectTransform)hdr.transform, midX, 24f, midW - 188f, 48f);
                UiKit.AddOutline(hdr, UiTheme.Hex(0x050E14), 2.2f);

                var gainPill = UiKit.CreatePill("GainPill", prt,
                    canStarUp ? UiTheme.Hex(0x3D290A, 0.94f) : UiTheme.Hex(0x0C3428, 0.94f),
                    canStarUp ? UiTheme.Hex(0xFFD66B, 0.92f) : new Color(tc.r, tc.g, tc.b, 0.85f), 1.8f);
                var gprt = UiKit.AnchorTopLeft((RectTransform)gainPill.transform, midX + midW - 182f, 26f, 182f, 44f);
                var gpt = UiKit.CreateText("T", gprt, $"+{o.Shards} 碎片", 30,
                    canStarUp ? UiTheme.Hex(0xFFE99A) : UiTheme.Hex(0xB8FFE2), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)gpt.transform, 8, 2, 8, 2);

                // 晶玉暗槽发光进度条（满额时跃升炽金！）
                Color barFill = canStarUp ? UiTheme.Hex(0xFFC845) : UiTheme.Hex(0x49DF90);
                var bar = UiKit.CreateFramedProgressBar("ShardBar", prt, midW, 44f, ratio, barFill, out _);
                UiKit.AnchorTopLeft(bar, midX, 90f, midW, 44f);

                string sub = canStarUp
                    ? $"◆ 碎片已齐（{ownShards} / {need}）· 可立即升星突破！"
                    : (needOpt.HasValue
                        ? $"当前碎片 {ownShards} / {need}  ·  再集 {need - ownShards} 升至 {curStar + 1} 星"
                        : $"已达满星巅峰  ·  当前余 {ownShards} 碎片");
                Color subCol = canStarUp ? UiTheme.Hex(0xFFE38C) : UiTheme.Hex(0xBCE0DA);
                var lbl = UiKit.CreateText("ProgLbl", prt, sub, 30, subCol, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)lbl.transform, midX, 152f, midW + (canStarUp ? 8f : 0f), 44f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x040B10), 1.6f);

                if (canStarUp)
                {
                    var starBtn = UiKit.CreateWarmGoldCtaButton("QuickStarUp", prt, "立即升星", 224f, 84f, () =>
                    {
                        AudioManager.PlayUiClick(0.85f);
                        _resultLayer.gameObject.SetActive(false);
                        _router?.OpenPetDetail(pet.Id, () => _router?.OpenGacha());
                    }, fontSize: 34);
                    UiKit.AnchorTopRight((RectTransform)starBtn.transform, 24f, 72f, 224f, 84f);
                }
                return;
            }

            // ── 新结缘灵宠：暗玉流光属性对比舱 ──
            var rb = UiKit.CreateRarityBadge(prt, pet.Rarity, 54f);
            UiKit.AnchorTopLeft(rb, 28f, 18f, rb.sizeDelta.x, rb.sizeDelta.y);

            float nameX = 28f + rb.sizeDelta.x + 14f;
            Color newNameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF2B6) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
            var hTxt = UiKit.CreateText("Hdr", prt, pet.Name, 38, newNameCol, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)hTxt.transform, nameX, 20f, 300f, 48f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x050E14), 2.2f);

            var roleBadge = UiKit.CreateRoleBadge(prt, pet.Role, height: 42f, fontSize: 30);
            UiKit.AnchorTopLeft(roleBadge, nameX + 256f, 23f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            int newAtk = Formulas.PetAtk(pet, 1, 1, db);
            int newHp = Formulas.PetHp(pet, 1, 1, db);
            int newRcv = Formulas.PetRcv(pet, 1, 1, db);
            int newPow = Formulas.PetPowerRating(newAtk, newHp, newRcv);

            PetDef cmpTarget = FindCompareTarget(pet, db, pd);
            int cmpAtk = 0, cmpHp = 0, cmpRcv = 0, cmpPow = 0;
            if (cmpTarget != null)
            {
                int clv = pd.PetLevel(cmpTarget.Id);
                int cst = pd.PetStar(cmpTarget.Id);
                cmpAtk = Formulas.PetAtk(cmpTarget, clv, cst, db);
                cmpHp = Formulas.PetHp(cmpTarget, clv, cst, db);
                cmpRcv = Formulas.PetRcv(cmpTarget, clv, cst, db);
                cmpPow = Formulas.PetPowerRating(cmpAtk, cmpHp, cmpRcv);

                var cmpLbl = UiKit.CreateText("Cmp", prt, $"对比 · {cmpTarget.Name}", 30, UiTheme.Hex(0xA6CBC6), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)cmpLbl.transform, 28f, 24f, 340f, 40f);
            }

            var statDefs = new (string name, int val, int delta, float x)[]
            {
                ("攻", newAtk, cmpTarget != null ? newAtk - cmpAtk : 0, 28f),
                ("生命", newHp, cmpTarget != null ? newHp - cmpHp : 0, 340f),
                ("回复", newRcv, cmpTarget != null ? newRcv - cmpRcv : 0, 652f),
            };
            for (int i = 0; i < statDefs.Length; i++)
            {
                var sd = statDefs[i];
                var chip = UiKit.CreateRoundedPanel($"SC_{i}", prt, UiTheme.Hex(0x0C202B, 0.92f), new Color(tc.r, tc.g, tc.b, 0.36f), 14, 1.6f);
                var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, sd.x, 82f, 292f, 52f);
                string dStr = "";
                if (cmpTarget != null && sd.delta != 0)
                {
                    string dCol = sd.delta > 0 ? "#6FF5A8" : "#FFB86C";
                    string sign = sd.delta > 0 ? "+" : "";
                    dStr = $" <color={dCol}>({sign}{sd.delta})</color>";
                }
                var t = UiKit.CreateText("T", crt, $"{sd.name} {sd.val}{dStr}", 30, UiTheme.Hex(0xF4FBF8), TextAnchor.MiddleCenter, false, true);
                t.supportRichText = true;
                UiKit.Stretch((RectTransform)t.transform, 8, 2, 8, 2);
            }

            var sk = SkillEngine.SkillForPet(pet, 1, 1, db);
            if (sk != null)
            {
                var skIc = UiKit.CreateSkillCircleIcon(prt, AssetLoader.SkillIconPath(sk.Id), 56f, false, tc, sk.Name);
                UiKit.AnchorTopLeft(skIc, 28f, 146f, 56f, 56f);

                int dPow = cmpTarget != null ? newPow - cmpPow : 0;
                string powDelta = cmpTarget != null && dPow != 0 ? $"（{(dPow > 0 ? "+" : "")}{dPow}）" : "";
                var skTxt = UiKit.CreateText("Sk", prt, $"绝技 · {sk.Name}   战力 {newPow}{powDelta}", 30, UiTheme.Hex(0xE6F5F0), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skTxt.transform, 98f, 150f, 840f, 46f);
            }

            bool hasSpace = pd.Team.Count < db.Root.Defaults.TeamSize;
            if (!pd.IsInTeam(pet.Id))
            {
                string btnLbl = hasSpace ? "一键上阵" : $"一键替换 · {cmpTarget?.Name ?? "队友"}";
                var eqBtn = UiKit.CreateActionButton("QuickTeam", prt, btnLbl, null, 440f, 76f, "success", () =>
                {
                    if (!hasSpace && cmpTarget != null) pd.RemoveFromTeam(cmpTarget.Id);
                    pd.AddToTeam(pet.Id);
                    AudioManager.PlayTeamEquip();
                    if (pd.NormalStagesClearedCount() <= 2)
                    {
                        Backend.AnalyticsService.Instance.TrackTutorialStep("first_pet_equipped", new Dictionary<string, object>
                        {
                            ["pet_id"] = pet.Id,
                            ["rarity"] = pet.Rarity,
                        });
                    }
                    UiKit.ShowToast($"{pet.Name} 已加入出战编队！");
                    if (panel != null) panel.gameObject.SetActive(false);
                    onQuickEquipped?.Invoke();
                }, fontSize: 34, playDefaultClick: false);
                var eqRt = UiKit.AnchorBottom((RectTransform)eqBtn.transform, 18f, 440f, 76f);
                if (onQuickEquipped != null)
                {
                    // 首抽结算页直接用翠袖玉手指引「一键替换上阵」，把 8 秒思考时间压缩到 1 秒！
                    GuideOverlays.CreateSculptedPointerHand(eqRt, new Vector2(148f, -10f), size: 98f, anchorBottom: false, animateTap: true);
                }
            }
        }

        private static PetDef FindCompareTarget(PetDef newPet, BalanceDatabase db, PlayerData pd)
        {
            PetDef sameRoleWeakest = null;
            int sameRoleMin = int.MaxValue;
            PetDef anyWeakest = null;
            int anyMin = int.MaxValue;
            for (int i = 0; i < pd.Team.Count; i++)
            {
                var tp = db.GetPet(pd.Team[i]);
                if (tp == null) continue;
                int lv = pd.PetLevel(tp.Id);
                int st = pd.PetStar(tp.Id);
                int pow = Formulas.PetPowerRating(Formulas.PetAtk(tp, lv, st, db), Formulas.PetHp(tp, lv, st, db), Formulas.PetRcv(tp, lv, st, db));
                if (tp.Role == newPet.Role && pow < sameRoleMin) { sameRoleMin = pow; sameRoleWeakest = tp; }
                if (pow < anyMin) { anyMin = pow; anyWeakest = tp; }
            }
            return sameRoleWeakest ?? anyWeakest;
        }

        private void BuildFirstSummonToStage1_2Footer(RectTransform host, float botSafe, bool equippedNewPet, bool showBonusAdPull = false)
        {
            const float btnH = 122f;
            float botY = 64f + botSafe;
            var pd = PlayerData.Instance;

            // 首抽 SSR 兴奋高峰期的纯自愿黄金激励钩子（0 强制打扰，不遮主战 CTA，打破买量新客前 15 分钟 0% 广告渗透）
            if (showBonusAdPull && pd.AdRemainingToday("free_gacha_pull") > 0)
            {
                Backend.AnalyticsService.Instance.TrackAdEntryShow("free_gacha_pull", "rewarded",
                    new Dictionary<string, object> { ["entry"] = "first_summon_result" });
                var bonusAdBtn = UiKit.CreateShopPillButton(
                    "FirstSummonBonusAdPull",
                    host,
                    "看视频 · 免费再抽 1 次强力灵宠",
                    "ad",
                    620f,
                    86f,
                    async () =>
                    {
                        var extra = new Dictionary<string, object> { ["entry"] = "first_summon_result" };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("free_gacha_pull", extra);
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("广告未看完，未触发免费召唤"); return; }
                        if (!pd.ConsumeAdUsage("free_gacha_pull")) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("今日免费召唤次数已用完"); return; }
                        DoPull(1, free: true);
                    },
                    iconPath: "images/ui/shop/shop_icon_play.png",
                    fontSize: 31);
                UiKit.AnchorBottom((RectTransform)bonusAdBtn.transform, botY + btnH + 20f, 620f, 86f);
            }

            string ctaLabel = equippedNewPet ? "带新 SSR 挑战 1-2 ›" : "前往挑战 1-2 ›";
            string ctaSub = equippedNewPet ? "开局满能 · 立即放大招！" : "先点上方「一键替换」出战";
            var goBtn = UiKit.CreateActionButton(
                "GoStage1_2",
                host,
                ctaLabel,
                ctaSub,
                620f,
                btnH,
                equippedNewPet ? "gold" : "success",
                () =>
                {
                    AudioManager.PlayUiClick(0.9f);
                    _resultLayer.gameObject.SetActive(false);
                    _router?.OpenBattle(new BattleLaunchContext
                    {
                        Mode = "mainline",
                        StageId = "stage_1_2",
                    });
                },
                fontSize: 38,
                playDefaultClick: false);
            var goRt = UiKit.AnchorBottom((RectTransform)goBtn.transform, botY, 620f, btnH);
            if (equippedNewPet)
            {
                UiKit.AttachSheenSweep(goRt, new Color(1.00f, 0.96f, 0.72f, 0.36f), periodSec: 2.6f, sweepSec: 0.72f);
                GuideOverlays.CreateSculptedPointerHand(goRt, new Vector2(228f, -18f), size: 108f, anchorBottom: false, animateTap: true);
            }
        }

        private void BuildResultFooter(bool isTen, bool wasFree, float botSafe)
        {
            var pd = PlayerData.Instance;
            var gCfg = BalanceDatabase.Instance.Root.Economy.Gacha;
            const float btnW = 432f;
            const float btnH = 122f;
            float botY = 64f + botSafe;

            if (!wasFree)
            {
                int againCount = isTen ? 10 : 1;
                var againCost = GachaService.ResolvePullCost(againCount, pd.Tickets, pd.Lingyu, gCfg.SingleCost, gCfg.TenCost);
                string againTitle = isTen ? "再抽十连" : "再抽单抽";
                string againSub = FormatPullCostSub(againCount, againCost, pd.Tickets, gCfg.SingleCost, gCfg.TenCost);
                bool canAgain = againCost.CanAfford;

                var againBtn = UiKit.CreateActionButton("Again", _resultLayer, againTitle, againSub, btnW, btnH, "gold",
                    () => DoPull(isTen ? 10 : 1, free: false), enabled: canAgain, fontSize: 40, playDefaultClick: false);
                UiKit.AnchorBottom((RectTransform)againBtn.transform, botY, btnW, btnH, -(btnW * 0.5f + 16f));

                var okBtn = UiKit.CreateActionButton("Confirm", _resultLayer, "确定", null, btnW, btnH, "success",
                    () => { _resultLayer.gameObject.SetActive(false); BuildScene(); }, fontSize: 42);
                UiKit.AnchorBottom((RectTransform)okBtn.transform, botY, btnW, btnH, btnW * 0.5f + 16f);
            }
            else
            {
                var okBtn = UiKit.CreateActionButton("Confirm", _resultLayer, "确定", null, 480f, btnH, "success",
                    () => { _resultLayer.gameObject.SetActive(false); BuildScene(); }, fontSize: 42);
                UiKit.AnchorBottom((RectTransform)okBtn.transform, botY, 480f, btnH);
            }
        }
    }
}
