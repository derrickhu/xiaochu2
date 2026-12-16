using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>花瓣、法阵与流光扫光持续动画（用于抽卡主台、仪式演出与结算层）。</summary>
    public sealed class GachaFxTicker : MonoBehaviour
    {
        public RectTransform Rays;
        public RectTransform SecondaryRing;
        public RectTransform AuraPulse;
        public readonly List<(RectTransform rt, float vy, float vx, float rotSpeed, float minY, float maxY)> Petals =
            new List<(RectTransform, float, float, float, float, float)>();
        public readonly List<(RectTransform rt, float speed, float halfSpan)> Sheens =
            new List<(RectTransform, float, float)>();

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            if (Rays != null) Rays.Rotate(0f, 0f, -dt * 14f);
            if (SecondaryRing != null) SecondaryRing.Rotate(0f, 0f, dt * 22f);
            if (AuraPulse != null)
            {
                float s = 1f + Mathf.Sin(now * 2.4f) * 0.055f;
                AuraPulse.localScale = new Vector3(s, s, 1f);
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
                float cycle = Mathf.Repeat(now * sh.speed + i * 0.37f, 2.2f);
                float x = cycle < 1f ? Mathf.Lerp(-sh.halfSpan, sh.halfSpan, cycle) : -sh.halfSpan * 2f;
                sh.rt.anchoredPosition = new Vector2(x, 0f);
            }
        }
    }

    /// <summary>
    /// 灵宠召唤页（v2.5.0 业界顶尖国风仙侠五幕召唤仪式 · 青玉鎏金体系）：
    /// - 活态灵台主界：云海金蛋背景叠加慢旋鎏金八卦法阵 + 呼吸灵晕 + 14 枚上浮星尘灵瓣
    /// - Act I  蓄力共鸣（0.00–0.70s）：镜头微推进 + 双层反向加速旋转八卦/星环法阵 + 24 枚向心聚灵星粒 + 蓄力玉磬渐强
    /// - Act II 裂纹预告与稀有逆袭变彩（0.70–1.45s）：金玉裂纹脉冲 + 品质光色预告；SSR/UR 概率触发「假低阶 → 0.07s 顿帧 → 碎晶逆袭天雷变金/彩」
    /// - Act III 天柱喷涌与十星陨落部署（1.45–2.20s）：九霄光柱 + 八芒星爆全屏闪耀；十连由 10 道品质色彗星划弧飞入 2×5 灵符阵位
    /// - Act IV 灵符翻面与 SSR/UR 绝世全屏特写：支持自动连翻、手动提前点翻、随时右上角「跳过」；高品新宠独立展开全屏青莲法阵全身立绘大特写
    /// - Act V  高品格庆典结算：品质分层光环 + SSR/UR 鎏金扫光 + 收获统计胶囊 + 点击任意卡重温立绘 + 对比上阵卡 + 底部双操作坞
    /// </summary>
    public sealed class GachaView : MonoBehaviour
    {
        private const string FxMandalaPath = "images/fx/gacha/fx_gacha_mandala.png";
        private const string FxBurstPath = "images/fx/gacha/fx_gacha_burst.png";
        private const string FxMeteorPath = "images/fx/gacha/fx_gacha_meteor.png";
        private const string FxCrackPath = "images/fx/gacha/fx_gacha_crack.png";
        private const string CardBackPath = "images/fx/gacha/gacha_card_back.png";
        private const string FxMetalRingPath = "images/fx/fx_aaa_metal_ring.png";
        private const string FxSkyBoltPath = "images/fx/fx_aaa_metal_bolt.png";
        private const string FxVortexPath = "images/fx/fx_aaa_fire_vortex.png";
        private const string FxLotusPath = "images/fx/fx_aaa_wood_lotus.png";
        private const string FxPetalMotePath = "images/fx/fx_petal_mote.png";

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

            // 4. 统一深墨青玉保底 & UP 情报舱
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

            // 5. 中央敞开金蛋点按热区 + 暖金引导字
            var eggHit = UiKit.CreateImage("EggTapHit", root, new Color(0, 0, 0, 0), raycast: true);
            UiKit.AnchorCenter((RectTransform)eggHit.transform, 0f, -10f, 480f, 560f);
            var eggBtn = eggHit.gameObject.AddComponent<Button>();
            eggBtn.targetGraphic = eggHit;
            eggBtn.transition = Selectable.Transition.None;
            eggHit.gameObject.AddComponent<PressScaleFeedback>();
            eggBtn.onClick.AddListener(() => DoPull(1, free: false));

            var eggHint = UiKit.CreateText("EggHint", root, "轻触灵蛋 · 启阵唤仙", 44, UiTheme.Hex(0xFFE68A), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorBottom((RectTransform)eggHint.transform, 392f + botSafe, 760f, 60f);
            UiKit.AddOutline(eggHint, UiTheme.Hex(0x2A1806), 2.8f);
            UiKit.AddShadow(eggHint, UiTheme.Hex(0x120A02, 0.78f), 0f, -4f);

            // 6. 底部三钮（免费单抽广告按钮统一使用宝蓝底板 + 立体播放图标防误触设计）
            int freeAdLeft = pd.AdRemainingToday("free_gacha_pull");
            if (freeAdLeft > 0)
            {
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
            string singleSub = FormatPullCostSub(1, singleCost, pd.Tickets, gCfg.SingleCost, gCfg.TenCost);
            var singleBtn = UiKit.CreateActionButton(
                "SinglePull", root, "单抽", singleSub,
                460f, 174f, "success", () => DoPull(1, free: false), enabled: singleCost.CanAfford, fontSize: 44, playDefaultClick: false);
            UiKit.AnchorBottom((RectTransform)singleBtn.transform, 48f + botSafe, 460f, 174f, -244f);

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

            // 7. 结算与五幕仪式浮层
            _resultLayer = UiKit.CreateRect("ResultLayer", root);
            UiKit.Stretch(_resultLayer);
            _resultLayer.gameObject.SetActive(false);
        }

        private void BuildIdleAltarAmbientFx(RectTransform root)
        {
            var ambient = UiKit.CreateRect("IdleAltarAmbientFx", root);
            UiKit.Stretch(ambient);

            // 呼吸青金光晕
            var aura = UiKit.CreateImage("AltarAura", ambient, new Color(0.95f, 0.82f, 0.45f, 0.24f));
            aura.sprite = UiSprites.SoftRadialAura();
            var auraRt = UiKit.AnchorCenter((RectTransform)aura.transform, 0f, -20f, 660f, 660f);

            // 慢旋八卦天阵
            var mandala = UiKit.CreateSpriteImage("AltarMandala", ambient, FxMandalaPath, preserveAspect: true);
            mandala.color = new Color(1f, 0.94f, 0.78f, 0.30f);
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, -16f, 640f, 640f);

            var fx = ambient.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = mandalaRt;
            fx.AuraPulse = auraRt;

            // 12 枚自莲台缓缓上升的星尘灵瓣
            for (int i = 0; i < 12; i++)
            {
                var mote = UiKit.CreateSpriteImage($"Mote_{i}", ambient, FxPetalMotePath, preserveAspect: true);
                mote.color = i % 2 == 0
                    ? new Color(1f, 0.90f, 0.62f, 0.46f + (i % 3) * 0.12f)
                    : new Color(0.56f, 0.96f, 0.84f, 0.42f + (i % 3) * 0.12f);
                float sz = 18f + (i % 4) * 7f;
                float px = ((i * 179) % 860) - 430f;
                float py = ((i * 151) % 900) - 420f;
                var mrt = UiKit.AnchorCenter((RectTransform)mote.transform, px, py, sz, sz);
                // 负 vy = 向上飘升
                fx.Petals.Add((mrt, -(42f + (i % 4) * 18f), 18f + (i % 3) * 10f, ((i % 2 == 0) ? 1f : -1f) * 32f, -440f, 520f));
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
                if (outcomes[i].Rarity >= 3) highCount++;
                if (outcomes[i].Rarity > maxRarity) maxRarity = outcomes[i].Rarity;
                // 开演首帧即并行预热所有中奖宠物的 512×640 全身高清立绘，翻牌与结算零白屏瞬显！
                AssetLoader.LoadSpriteAsync(AssetLoader.PetShowcasePath(outcomes[i].PetId, 1, null), null);
            }
            int spent = free ? 0 : cost.LingyuUsed;
            Backend.AnalyticsService.Instance.TrackFountainDraw(count == 10 ? "ten" : "single", spent, "all", highCount);

            if (_revealCo != null) StopCoroutine(_revealCo);
            _revealCo = StartCoroutine(PlayFiveActCeremony(outcomes, free, maxRarity));
        }

        // ═══════════ 五幕国风仙侠召唤仪式（Act I -> Act V） ═══════════

        private IEnumerator PlayFiveActCeremony(List<GachaPullOutcome> outcomes, bool free, int maxRarity)
        {
            _skipRequested = false;
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            // 仪式总容器（支持整屏微震与镜头微推）
            var stageRoot = UiKit.CreateRect("CeremonyStage", _resultLayer);
            UiKit.Stretch(stageRoot);

            var bgImg = UiKit.CreateCoverBackground("CeremonyBg", stageRoot, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            var bgRt = (RectTransform)bgImg.transform;

            var scrim = UiKit.CreateImage("CeremonyScrim", stageRoot, new Color(0.02f, 0.07f, 0.09f, 0.36f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 判断是否触发「逆袭升阶」惊喜：UR 先显 SSR 紫光再逆袭橙金，SSR 先显 SR 蓝光再逆袭紫光！
            _ceremonyCounter++;
            bool willFakeout = maxRarity >= 4 || (maxRarity == 3 && (_ceremonyCounter % 2 == 1));
            int telegraphRarity = willFakeout ? (maxRarity >= 4 ? 3 : 2) : maxRarity;
            Color curCol = TierPrimaryColor(telegraphRarity);
            Color curSub = TierSecondaryColor(telegraphRarity);
            Color trueCol = TierPrimaryColor(maxRarity);
            Color trueSub = TierSecondaryColor(maxRarity);

            // ── 光效层级 ──
            var vortex = UiKit.CreateSpriteImage("Vortex", stageRoot, FxVortexPath, preserveAspect: true);
            vortex.color = new Color(curCol.r, curCol.g, curCol.b, 0f);
            var vortexRt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, 10f, 680f, 680f);

            var mandala = UiKit.CreateSpriteImage("Mandala", stageRoot, FxMandalaPath, preserveAspect: true);
            mandala.color = new Color(curCol.r, curCol.g, curCol.b, 0.15f);
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, 10f, 760f, 760f);

            var innerRing = UiKit.CreateSpriteImage("InnerRing", stageRoot, FxMetalRingPath, preserveAspect: true);
            innerRing.color = new Color(curSub.r, curSub.g, curSub.b, 0f);
            var innerRt = UiKit.AnchorCenter((RectTransform)innerRing.transform, 0f, 10f, 440f, 440f);

            var crack = UiKit.CreateSpriteImage("Crack", stageRoot, FxCrackPath, preserveAspect: true);
            crack.color = new Color(curCol.r, curCol.g, curCol.b, 0f);
            var crackRt = UiKit.AnchorCenter((RectTransform)crack.transform, 0f, 10f, 520f, 520f);

            var skyBolt = UiKit.CreateSpriteImage("SkyBolt", stageRoot, FxSkyBoltPath, preserveAspect: true);
            skyBolt.color = new Color(trueCol.r, trueCol.g, trueCol.b, 0f);
            var boltRt = UiKit.AnchorCenter((RectTransform)skyBolt.transform, 0f, 340f, 540f, 886f);

            var pillar = UiKit.CreateSpriteImage("Pillar", stageRoot, "subpackages/pkg-fx/images/ui/fx/fx_light_pillar.png", preserveAspect: false);
            pillar.color = new Color(trueCol.r, trueCol.g, trueCol.b, 0f);
            var pilRt = UiKit.AnchorCenter((RectTransform)pillar.transform, 0f, 80f, 460f, 1860f);

            var burst = UiKit.CreateSpriteImage("Starburst", stageRoot, FxBurstPath, preserveAspect: true);
            burst.color = new Color(trueCol.r, trueCol.g, trueCol.b, 0f);
            var burstRt = UiKit.AnchorCenter((RectTransform)burst.transform, 0f, 10f, 680f, 680f);

            // 22 枚向心汇聚灵粒
            const int moteCount = 22;
            var motes = new RectTransform[moteCount];
            var moteImgs = new Image[moteCount];
            var moteAngles = new float[moteCount];
            var moteRadii = new float[moteCount];
            for (int i = 0; i < moteCount; i++)
            {
                var m = UiKit.CreateSpriteImage($"InMote_{i}", stageRoot, FxPetalMotePath, preserveAspect: true);
                m.color = new Color(curCol.r, curCol.g, curCol.b, 0.85f);
                float sz = 20f + (i % 4) * 8f;
                moteAngles[i] = (i / (float)moteCount) * Mathf.PI * 2f;
                moteRadii[i] = 340f + (i % 5) * 68f;
                motes[i] = UiKit.AnchorCenter((RectTransform)m.transform, Mathf.Cos(moteAngles[i]) * moteRadii[i], Mathf.Sin(moteAngles[i]) * moteRadii[i] + 10f, sz, sz);
                moteImgs[i] = m;
            }

            // 逆袭变彩金匾条（仅逆袭瞬间弹出）
            var fakeoutBanner = UiKit.CreatePill("FakeoutBanner", stageRoot, UiTheme.Hex(0x160C04, 0.92f), UiTheme.Hex(0xFFE078), 3f);
            var fbrt = UiKit.AnchorTop((RectTransform)fakeoutBanner.transform, PortraitViewport.TopSafeInsetDesign + 178f, 680f, 76f);
            var fbTxt = UiKit.CreateText("T", fbrt, maxRarity >= 4 ? "◆  鸿蒙升华 · 绝世降临  ◆" : "◆  灵脉逆袭 · 仙品降世  ◆",
                40, UiTheme.Hex(0xFFF4BE), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)fbTxt.transform, 18, 4, 18, 4);
            UiKit.AddOutline(fbTxt, UiTheme.Hex(0x4E2204), 2.4f);
            fakeoutBanner.gameObject.SetActive(false);

            // 全屏爆闪白幕
            var flash = UiKit.CreateImage("Flash", _resultLayer, new Color(1f, 0.97f, 0.88f, 0f));
            UiKit.Stretch((RectTransform)flash.transform);

            // 持久右上角「跳过 ▶」胶囊钮（>= 58px 触控底线，与自动化巡检 SkipBtn 名字严格对齐）
            CreateCeremonySkipButton(_resultLayer);

            // ─── ACT I: 灵台蓄力与法阵共鸣 (0.00s - 0.68s) ───
            AudioManager.PlayGachaCharge();
            PlatformService.VibrateShort("light");
            float t = 0f;
            const float act1Dur = 0.68f;
            while (t < act1Dur && !_skipRequested)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                float u = Mathf.Clamp01(t / act1Dur);
                float ease = u * u;

                bgRt.localScale = Vector3.one * Mathf.Lerp(1.0f, 1.11f, u);
                scrim.color = new Color(0.02f, 0.07f, 0.09f, Mathf.Lerp(0.36f, 0.78f, u));

                mandalaRt.Rotate(0f, 0f, -dt * Mathf.Lerp(45f, 195f, ease));
                mandalaRt.localScale = Vector3.one * Mathf.Lerp(0.62f, 1.06f, 1f - (1f - u) * (1f - u));
                mandala.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0.18f, 0.92f, u));

                innerRt.Rotate(0f, 0f, dt * Mathf.Lerp(65f, 260f, ease));
                innerRt.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.02f, u);
                innerRing.color = new Color(curSub.r, curSub.g, curSub.b, Mathf.Lerp(0f, 0.86f, u));

                vortexRt.Rotate(0f, 0f, dt * 130f);
                vortexRt.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.15f, u);
                vortex.color = new Color(curCol.r, curCol.g, curCol.b, Mathf.Lerp(0f, 0.56f, u));

                // 向心聚灵星粒螺旋收拢
                for (int i = 0; i < moteCount; i++)
                {
                    float ang = moteAngles[i] + u * 2.4f;
                    float rad = Mathf.Lerp(moteRadii[i], 28f, ease);
                    motes[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + 10f);
                    motes[i].localScale = Vector3.one * Mathf.Lerp(1.1f, 0.45f, u);
                }
                yield return null;
            }

            // ─── ACT II: 灵蛋裂纹预告 + 逆袭变彩 (0.68s - 1.44s) ───
            if (!_skipRequested)
            {
                AudioManager.PlayGachaCrack(1.0f);
                PlatformService.VibrateShort("medium");
                bool secondCrackPlayed = false;
                bool fakeoutTriggered = false;
                float act2Dur = willFakeout ? 0.92f : 0.56f;
                t = 0f;
                while (t < act2Dur && !_skipRequested)
                {
                    float dt = Time.unscaledDeltaTime;
                    t += dt;
                    float u = Mathf.Clamp01(t / act2Dur);

                    if (!secondCrackPlayed && t >= 0.24f)
                    {
                        secondCrackPlayed = true;
                        AudioManager.PlayGachaCrack(1.18f);
                    }

                    // 逆袭变彩核心高潮点！
                    if (willFakeout && !fakeoutTriggered && t >= 0.40f)
                    {
                        fakeoutTriggered = true;
                        // 0.065s 戏剧顿帧（万物凝固一瞬）
                        scrim.color = new Color(0.01f, 0.02f, 0.04f, 0.90f);
                        yield return new WaitForSecondsRealtime(0.065f);
                        if (_skipRequested) break;

                        AudioManager.PlayGachaFakeoutBreak();
                        PlatformService.VibrateShort("heavy");
                        curCol = trueCol;
                        curSub = trueSub;
                        fakeoutBanner.gameObject.SetActive(true);
                        fbrt.localScale = Vector3.one * 1.45f;
                        // 天雷劈落
                        skyBolt.color = new Color(trueCol.r, trueCol.g, trueCol.b, 0.96f);
                        flash.color = new Color(1f, 0.95f, 0.72f, 0.78f);
                    }

                    // 色彩推进（UR 开启传说橙金烈阳脉动）
                    Color liveCol = curCol;
                    if (maxRarity >= 4 && (!willFakeout || fakeoutTriggered))
                    {
                        liveCol = Color.Lerp(UiTheme.Hex(0xFF8C1A), UiTheme.Hex(0xFFE466), 0.5f + 0.5f * Mathf.Sin(t * 14f));
                    }

                    float shakeAmp = fakeoutTriggered ? Mathf.Lerp(26f, 4f, Mathf.Clamp01((t - 0.40f) / 0.45f)) : Mathf.Lerp(14f, 3f, u);
                    stageRoot.anchoredPosition = new Vector2(Mathf.Sin(t * 78f) * shakeAmp, Mathf.Cos(t * 64f) * shakeAmp * 0.6f);

                    mandalaRt.Rotate(0f, 0f, -dt * (fakeoutTriggered ? 320f : 210f));
                    mandala.color = new Color(liveCol.r, liveCol.g, liveCol.b, 0.96f);
                    innerRt.Rotate(0f, 0f, dt * (fakeoutTriggered ? 420f : 270f));
                    innerRing.color = new Color(curSub.r, curSub.g, curSub.b, 0.95f);
                    vortexRt.Rotate(0f, 0f, dt * 220f);
                    vortex.color = new Color(liveCol.r, liveCol.g, liveCol.b, fakeoutTriggered ? 0.85f : 0.62f);

                    // 裂纹脉冲扩张
                    float crackScale = Mathf.Lerp(0.75f, fakeoutTriggered ? 1.42f : 1.18f, u);
                    crackRt.localScale = Vector3.one * crackScale;
                    crack.color = new Color(liveCol.r, liveCol.g, liveCol.b, Mathf.Clamp01(0.65f + Mathf.Sin(t * 28f) * 0.35f));

                    if (fakeoutTriggered)
                    {
                        float fu = Mathf.Clamp01((t - 0.40f) / 0.45f);
                        fbrt.localScale = Vector3.one * Mathf.Lerp(1.32f, 1.0f, Mathf.Min(1f, fu * 3.5f));
                        skyBolt.color = new Color(liveCol.r, liveCol.g, liveCol.b, Mathf.Lerp(0.96f, 0f, fu));
                        flash.color = new Color(1f, 0.96f, 0.82f, Mathf.Lerp(0.76f, 0f, Mathf.Min(1f, fu * 2.4f)));
                    }

                    for (int i = 0; i < moteCount; i++)
                    {
                        moteImgs[i].color = new Color(liveCol.r, liveCol.g, liveCol.b, 0.9f);
                        float ang = moteAngles[i] + t * 5.2f;
                        float rad = 32f + Mathf.Sin(t * 16f + i) * 18f;
                        motes[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad + 10f);
                    }
                    yield return null;
                }
                stageRoot.anchoredPosition = Vector2.zero;
            }

            // ─── ACT III: 九霄光柱喷涌 & 星爆闪耀 (1.44s - 2.02s) ───
            if (!_skipRequested)
            {
                AudioManager.PlayGachaEruption(maxRarity);
                PlatformService.VibrateShort(maxRarity >= 3 ? "heavy" : "medium");

                // 32 枚爆散星粒
                for (int i = 0; i < moteCount; i++)
                {
                    moteAngles[i] = (i / (float)moteCount) * Mathf.PI * 2f + 0.15f;
                    moteRadii[i] = 480f + (i % 4) * 140f;
                }

                t = 0f;
                const float act3Dur = 0.56f;
                while (t < act3Dur && !_skipRequested)
                {
                    float dt = Time.unscaledDeltaTime;
                    t += dt;
                    float u = Mathf.Clamp01(t / act3Dur);
                    float easeOut = 1f - (1f - u) * (1f - u) * (1f - u);

                    pillar.color = new Color(trueCol.r, trueCol.g, trueCol.b, u < 0.5f ? Mathf.Lerp(0f, 0.95f, u * 2f) : Mathf.Lerp(0.95f, 0.18f, (u - 0.5f) * 2f));
                    pilRt.localScale = new Vector3(Mathf.Lerp(0.4f, 1.55f, easeOut), 1f, 1f);

                    burstRt.localScale = Vector3.one * Mathf.Lerp(0.32f, 2.55f, easeOut);
                    burstRt.Rotate(0f, 0f, dt * 65f);
                    burst.color = new Color(trueCol.r, trueCol.g, trueCol.b, Mathf.Sin(u * Mathf.PI) * 0.98f);

                    mandalaRt.localScale = Vector3.one * Mathf.Lerp(1.06f, 1.65f, easeOut);
                    mandala.color = new Color(trueCol.r, trueCol.g, trueCol.b, Mathf.Lerp(0.95f, 0.12f, u));
                    crack.color = new Color(trueCol.r, trueCol.g, trueCol.b, Mathf.Lerp(0.9f, 0f, u * 1.8f));

                    flash.color = new Color(1f, 0.98f, 0.90f, u < 0.42f ? (u / 0.42f) * 0.90f : Mathf.Lerp(0.90f, 0f, (u - 0.42f) / 0.58f));

                    for (int i = 0; i < moteCount; i++)
                    {
                        float rad = Mathf.Lerp(24f, moteRadii[i], easeOut);
                        motes[i].anchoredPosition = new Vector2(Mathf.Cos(moteAngles[i]) * rad, Mathf.Sin(moteAngles[i]) * rad + 10f);
                        motes[i].localScale = Vector3.one * Mathf.Lerp(1.3f, 0.35f, u);
                        moteImgs[i].color = new Color(trueCol.r, trueCol.g, trueCol.b, 1f - u * 0.85f);
                    }
                    yield return null;
                }
            }

            // ─── ACT IV: 灵符布阵翻面（单抽/十连统一走品质色卡片翻牌，一眼辨品质！）+ SSR/UR 绝世全屏特写 ───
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

        /// <summary>单抽专属 Act IV：居中展开大尺寸品质色灵符卡并 3D 翻面揭晓（与十连完全同源的绿/蓝/紫/橙金品质卡片视觉）。</summary>
        private IEnumerator PlaySingleCardRevealRoutine(GachaPullOutcome o)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("SingleFlipBg", _resultLayer, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            var scrim = UiKit.CreateImage("SingleFlipScrim", _resultLayer, UiTheme.Hex(0x07151C, 0.80f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            Color tc = TierPrimaryColor(o.Rarity);
            var bgMandala = UiKit.CreateSpriteImage("SingleFlipMandala", _resultLayer, FxMandalaPath, preserveAspect: true);
            bgMandala.color = new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.42f : 0.24f);
            var bmRt = UiKit.AnchorCenter((RectTransform)bgMandala.transform, 0f, 40f, 880f, 880f);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>() ?? _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = bmRt;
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

            var rimGlow = UiKit.CreateImage("SingleRimGlow", cardRoot, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.82f : (o.Rarity == 2 ? 0.56f : 0.32f)));
            rimGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)rimGlow.transform, 0f, 0f, cardW + 170f, cardH + 150f);

            var backImg = UiKit.CreateSpriteImage("CardBack", cardRoot, CardBackPath, preserveAspect: false, raycast: true);
            UiKit.Stretch((RectTransform)backImg.transform);
            var backRim = UiKit.CreateRoundedPanel("BackTierRim", backImg.transform, Color.clear, new Color(tc.r, tc.g, tc.b, 0.92f), 26, 4.2f);
            UiKit.Stretch((RectTransform)backRim.transform);
            var backBtn = backImg.gameObject.AddComponent<Button>();
            backBtn.targetGraphic = backImg;
            backBtn.transition = Selectable.Transition.None;
            backBtn.onClick.AddListener(() => tapFlip = true);

            var frontRt = UiKit.CreateRect("CardFront", cardRoot);
            UiKit.Stretch(frontRt);
            BuildSingleRarityCardVisual(frontRt, o, cardW, cardH, sheenTicker: fx);
            frontRt.gameObject.SetActive(false);

            // 缩放弹入 (0.24s) + 短暂悬停（点卡可提前翻面）
            float t = 0f;
            while (t < 0.24f && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / 0.24f);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                cardRoot.localScale = Vector3.one * Mathf.Lerp(0.45f, 1.0f, ease);
                yield return null;
            }
            cardRoot.localScale = Vector3.one;

            float hold = 0f;
            while (hold < 0.20f && !tapFlip && !_skipRequested)
            {
                hold += Time.unscaledDeltaTime;
                yield return null;
            }
            if (_skipRequested) yield break;

            // 3D 水平翻牌揭晓对应品质颜色卡片
            AudioManager.PlayGachaCardFlip(0, o.Rarity, o.Rarity >= 3);
            if (o.Rarity >= 3) PlatformService.VibrateShort("medium");

            float ft = 0f;
            const float halfFlip = 0.11f;
            while (ft < halfFlip && !_skipRequested)
            {
                ft += Time.unscaledDeltaTime;
                cardRoot.localScale = new Vector3(Mathf.Lerp(1f, 0.02f, Mathf.Clamp01(ft / halfFlip)), 1.04f, 1f);
                yield return null;
            }
            backImg.gameObject.SetActive(false);
            frontRt.gameObject.SetActive(true);

            var flare = UiKit.CreateSpriteImage("SingleFlipFlare", cardRoot, FxBurstPath, preserveAspect: true);
            flare.color = new Color(tc.r, tc.g, tc.b, 0.94f);
            var flrt = UiKit.AnchorCenter((RectTransform)flare.transform, 0f, 0f, 560f, 560f);

            ft = 0f;
            const float backFlip = 0.15f;
            while (ft < backFlip && !_skipRequested)
            {
                ft += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(ft / backFlip);
                cardRoot.localScale = new Vector3(Mathf.Lerp(0.02f, 1f, 1f - (1f - u) * (1f - u)), Mathf.Lerp(1.08f, 1f, u), 1f);
                flrt.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.55f, u);
                flare.color = new Color(tc.r, tc.g, tc.b, (1f - u) * 0.94f);
                yield return null;
            }
            cardRoot.localScale = Vector3.one;
            if (flare != null) Destroy(flare.gameObject);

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

        /// <summary>十连专属 Act IV：10 道品质色灵彗划弧飞入 2×5 灵符阵位 + 自动/点触 3D 翻牌 + 高稀全屏特写。</summary>
        private IEnumerator PlayTenCardDeploymentAndFlipRoutine(List<GachaPullOutcome> outcomes, int maxRarity)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("FlipBg", _resultLayer, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            var scrim = UiKit.CreateImage("FlipScrim", _resultLayer, UiTheme.Hex(0x07151C, 0.80f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            var bgMandala = UiKit.CreateSpriteImage("FlipMandala", _resultLayer, FxMandalaPath, preserveAspect: true);
            bgMandala.color = new Color(TierPrimaryColor(maxRarity).r, TierPrimaryColor(maxRarity).g, TierPrimaryColor(maxRarity).b, 0.24f);
            var bmRt = UiKit.AnchorCenter((RectTransform)bgMandala.transform, 0f, 40f, 880f, 880f);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>() ?? _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = bmRt;
            fx.Petals.Clear();
            fx.Sheens.Clear();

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

            // 先计算 10 个 2×5 目标阵位中心点（以 _resultLayer 中心为参考坐标，便于彗星飞弧）
            float halfH = PortraitViewport.DesignH * 0.5f;
            for (int i = 0; i < n; i++)
            {
                int row = i / 5;
                int col = i % 5;
                float cx = (col - 2) * (cw + gapX);
                float cyTop = startY + row * (ch + gapY);
                slotCenters[i] = new Vector2(cx, halfH - (cyTop + ch * 0.5f));
            }

            // 1. 彗星流光划弧飞入阵位（0.46s 总长）
            var meteors = new RectTransform[n];
            var meteorImgs = new Image[n];
            for (int i = 0; i < n; i++)
            {
                Color mc = TierPrimaryColor(outcomes[i].Rarity);
                var m = UiKit.CreateSpriteImage($"Meteor_{i}", boardRoot, FxMeteorPath, preserveAspect: true);
                m.color = new Color(mc.r, mc.g, mc.b, 0f);
                meteors[i] = UiKit.AnchorCenter((RectTransform)m.transform, 0f, -60f, 190f, 76f);
                meteorImgs[i] = m;
            }

            float mt = 0f;
            const float meteorTotal = 0.48f;
            var landed = new bool[n];
            while (mt < meteorTotal && !_skipRequested)
            {
                mt += Time.unscaledDeltaTime;
                for (int i = 0; i < n; i++)
                {
                    float startAt = i * 0.028f;
                    float u = Mathf.Clamp01((mt - startAt) / 0.22f);
                    if (u <= 0f) continue;
                    Vector2 p0 = new Vector2(0f, -80f);
                    Vector2 p2 = slotCenters[i];
                    Vector2 p1 = (p0 + p2) * 0.5f + new Vector2((i % 2 == 0 ? -1f : 1f) * 140f, 160f);
                    Vector2 pos = (1f - u) * (1f - u) * p0 + 2f * (1f - u) * u * p1 + u * u * p2;
                    Vector2 vel = 2f * (1f - u) * (p1 - p0) + 2f * u * (p2 - p1);
                    meteors[i].anchoredPosition = pos;
                    meteors[i].localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg);
                    Color mc = TierPrimaryColor(outcomes[i].Rarity);
                    meteorImgs[i].color = new Color(mc.r, mc.g, mc.b, u < 0.85f ? 0.95f : (1f - (u - 0.85f) / 0.15f) * 0.95f);

                    if (u >= 0.98f && !landed[i])
                    {
                        landed[i] = true;
                        int row = i / 5;
                        int col = i % 5;
                        float cx = (col - 2) * (cw + gapX);
                        float cy = startY + row * (ch + gapY);
                        int capIdx = i;
                        cardRoots[i] = BuildFlippableSealedCard(boardRoot, outcomes[i], i, cx, cy, cw, ch,
                            out cardBackGos[i], out cardFrontGos[i], () =>
                            {
                                if (!flipped[capIdx]) manualQueue.Enqueue(capIdx);
                            });
                    }
                }
                yield return null;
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
                        });
                }
            }

            if (_skipRequested) yield break;

            // 2. 逐张仪式翻牌（先优先响应玩家点翻，其余按序优雅连翻；SSR/UR 新宠或全场最高稀有度展开绝世全屏大特写！）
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

                // 3D 水平透视翻面动画 (scaleX: 1 -> 0 -> 1.06 -> 1)
                var rt = cardRoots[target];
                if (rt != null)
                {
                    float ft = 0f;
                    const float halfFlip = 0.095f;
                    while (ft < halfFlip && !_skipRequested)
                    {
                        ft += Time.unscaledDeltaTime;
                        float sx = Mathf.Lerp(1f, 0.02f, Mathf.Clamp01(ft / halfFlip));
                        rt.localScale = new Vector3(sx, 1.03f, 1f);
                        yield return null;
                    }
                    if (cardBackGos[target] != null) cardBackGos[target].SetActive(false);
                    if (cardFrontGos[target] != null) cardFrontGos[target].SetActive(true);

                    // 翻面瞬间爆闪星花
                    var flare = UiKit.CreateSpriteImage("FlipFlare", rt, FxBurstPath, preserveAspect: true);
                    Color fc = TierPrimaryColor(o.Rarity);
                    flare.color = new Color(fc.r, fc.g, fc.b, o.Rarity >= 3 ? 0.95f : 0.65f);
                    var flrt = UiKit.AnchorCenter((RectTransform)flare.transform, 0f, 0f, o.Rarity >= 3 ? 280f : 200f, o.Rarity >= 3 ? 280f : 200f);

                    ft = 0f;
                    const float backFlip = 0.12f;
                    while (ft < backFlip && !_skipRequested)
                    {
                        ft += Time.unscaledDeltaTime;
                        float u = Mathf.Clamp01(ft / backFlip);
                        float sx = Mathf.Lerp(0.02f, 1f, 1f - (1f - u) * (1f - u));
                        float sy = Mathf.Lerp(1.08f, 1f, u);
                        rt.localScale = new Vector3(sx, sy, 1f);
                        flrt.localScale = Vector3.one * Mathf.Lerp(0.55f, 1.45f, u);
                        flare.color = new Color(fc.r, fc.g, fc.b, (1f - u) * (o.Rarity >= 3 ? 0.95f : 0.6f));
                        yield return null;
                    }
                    rt.localScale = Vector3.one;
                    if (flare != null) Destroy(flare.gameObject);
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
            Action onTapFlip)
        {
            var cardHost = UiKit.CreateRect($"FlipSlot_{idx}", parent);
            UiKit.AnchorTop(cardHost, cy, cw, ch, cx);

            // 品质外光晕（翻面前即透出神秘品质灵韵！）
            Color tc = TierPrimaryColor(o.Rarity);
            var rimGlow = UiKit.CreateImage("RimGlow", cardHost, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.72f : (o.Rarity == 2 ? 0.48f : 0.24f)));
            rimGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)rimGlow.transform, 0f, 0f, cw + (o.Rarity >= 3 ? 64f : 34f), ch + (o.Rarity >= 3 ? 52f : 28f));

            // 背面：精工青玉鎏金封印灵符
            var backImg = UiKit.CreateSpriteImage("CardBack", cardHost, CardBackPath, preserveAspect: false, raycast: true);
            UiKit.Stretch((RectTransform)backImg.transform);
            // 品质边线点缀
            var backRim = UiKit.CreateRoundedPanel("BackTierRim", backImg.transform, Color.clear, new Color(tc.r, tc.g, tc.b, o.Rarity >= 3 ? 0.92f : 0.55f), 16, o.Rarity >= 3 ? 3.2f : 1.8f);
            UiKit.Stretch((RectTransform)backRim.transform);
            var btn = backImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = backImg;
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(() => onTapFlip?.Invoke());
            backGo = backImg.gameObject;

            // 正面：复用精工十连卡片（初始隐藏）
            var frontRt = UiKit.CreateRect("CardFront", cardHost);
            UiKit.Stretch(frontRt);
            BuildTenResultCardVisual(frontRt, o, idx, cw, ch, allowTapPreview: false);
            frontRt.gameObject.SetActive(false);
            frontGo = frontRt.gameObject;

            return cardHost;
        }

        /// <summary>
        /// Act IV 核心大杀器：SSR / UR 绝世全屏大特写演出（全身高精立绘 + 青莲法阵底座 + 双层八卦光轮 + 品质金匾 + 技能亮点）。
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

            // 入场弹性缩放 + 光爆
            var heroTf = spotRoot.Find("HeroStage/HeroArt") as RectTransform;
            var plaqueTf = spotRoot.Find("PlaqueBand") as RectTransform;
            var burstImg = spotRoot.Find("SpotBurst")?.GetComponent<Image>();
            float t = 0f;
            const float introDur = 0.42f;
            while (t < introDur && !_skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / introDur);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                if (heroTf != null) heroTf.localScale = Vector3.one * Mathf.Lerp(1.36f, 1.0f, ease);
                if (plaqueTf != null) plaqueTf.localScale = Vector3.one * Mathf.Lerp(0.76f, 1.0f, ease);
                if (burstImg != null)
                {
                    var c = burstImg.color;
                    c.a = Mathf.Lerp(0.92f, 0f, u);
                    burstImg.color = c;
                    burstImg.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.85f, ease);
                }
                yield return null;
            }
            if (heroTf != null) heroTf.localScale = Vector3.one;
            if (plaqueTf != null) plaqueTf.localScale = Vector3.one;
            if (burstImg != null) burstImg.gameObject.SetActive(false);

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

            // 深邃星空墨玉底幕（任意轻触可继续）
            var bg = UiKit.CreateCoverBackground("SpotBg", spotRoot, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            bg.color = new Color(0.55f, 0.65f, 0.72f, 1f);
            var scrim = UiKit.CreateImage("SpotScrim", spotRoot, UiTheme.Hex(0x06131A, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);
            var tapBtn = scrim.gameObject.AddComponent<Button>();
            tapBtn.targetGraphic = scrim;
            tapBtn.transition = Selectable.Transition.None;
            tapBtn.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick(0.65f);
                onTapContinue?.Invoke();
            });

            // 双层旋转光阵：后层采用该灵宠五行专属手绘元素背景光阵，外层叠品质曼荼罗
            string elBackPath = ElementalVfxCatalog.ShowcaseBackdropSpritePath(pet.Element);
            var elBackSp = AssetLoader.LoadSpriteSync(elBackPath);
            var vortex = UiKit.CreateSpriteImage("SpotVortex", spotRoot, elBackSp != null ? elBackPath : FxVortexPath, preserveAspect: true);
            vortex.color = elBackSp != null ? new Color(1f, 1f, 1f, 0.50f) : new Color(sc.r, sc.g, sc.b, 0.34f);
            var vortexRt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, 100f, 880f, 880f);

            var mandala = UiKit.CreateSpriteImage("SpotMandala", spotRoot, FxMandalaPath, preserveAspect: true);
            mandala.color = new Color(tc.r, tc.g, tc.b, 0.68f);
            var mandalaRt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, 100f, 800f, 800f);

            var fx = spotRoot.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = mandalaRt;
            fx.SecondaryRing = vortexRt;

            // 16 枚该灵宠五行专属手绘微粒（火烬升腾 / 雪片飘落 / 翠叶翻飞 / 雷星电闪 / 岩晶悬浮）
            string elMotePath = ElementalVfxCatalog.MoteSpritePath(pet.Element);
            bool hasElMote = AssetLoader.LoadSpriteSync(elMotePath) != null;
            bool elFalling = string.Equals(pet.Element, "water", StringComparison.OrdinalIgnoreCase);
            for (int i = 0; i < 16; i++)
            {
                var pt = UiKit.CreateSpriteImage($"SPetal_{i}", spotRoot, hasElMote ? elMotePath : FxPetalMotePath, preserveAspect: true);
                pt.color = hasElMote
                    ? new Color(1f, 1f, 1f, 0.86f)
                    : (i % 2 == 0 ? new Color(tc.r, tc.g, tc.b, 0.78f) : new Color(sc.r, sc.g, sc.b, 0.72f));
                float sz = (hasElMote ? 30f : 22f) + (i % 4) * 9f;
                float px = ((i * 193) % 960) - 480f;
                float py = ((i * 227) % 1560) - 780f;
                var prt = UiKit.AnchorCenter((RectTransform)pt.transform, px, py, sz, sz);
                // GachaFxTicker.Update 用 pos.y -= vy * dt：水/冰为正(落雪)，火/木/金/土为负(升腾)
                float vy = (elFalling ? 1f : -1f) * (52f + (i % 5) * 20f);
                fx.Petals.Add((prt, vy, 26f + (i % 3) * 12f, ((i % 2 == 0) ? 1f : -1f) * 48f, -920f, 920f));
            }

            // 顶部品质御匾条
            var tierPill = UiKit.CreatePill("TierBanner", spotRoot, UiTheme.Hex(0x0D1E26, 0.94f), tc, 2.8f);
            var tprt = UiKit.AnchorTop((RectTransform)tierPill.transform, topSafe + 108f, 680f, 72f);
            var tpt = UiKit.CreateText("T", tprt, TierBannerTitle(o.Rarity), 38, tc, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)tpt.transform, 16, 4, 16, 4);
            UiKit.AddOutline(tpt, UiTheme.Hex(0x160C04), 2.2f);

            // 中央英雄展台：圣洁青莲底座 + 高斯灵韵 + 巨幅全身立绘
            var heroStage = UiKit.CreateRect("HeroStage", spotRoot);
            UiKit.AnchorCenter(heroStage, 0f, 110f, 760f, 760f);

            var halo = UiKit.CreateImage("HeroHalo", heroStage, new Color(tc.r, tc.g, tc.b, 0.42f));
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 0f, 700f, 700f);

            var lotus = UiKit.CreateSpriteImage("HeroLotus", heroStage, FxLotusPath, preserveAspect: true);
            lotus.color = new Color(1f, 0.98f, 0.92f, 0.88f);
            UiKit.AnchorBottom((RectTransform)lotus.transform, 18f, 520f, 260f);

            var heroArt = UiKit.CreateSpriteImage("HeroArt", heroStage, AssetLoader.PetShowcasePath(pet.Id, 1, null), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)heroArt.transform, 0f, 34f, 600f, 600f);

            // 灵宠名匾 + 五行/定位/品质情报舱
            var plaqueBand = UiKit.CreateRoundedPanel("PlaqueBand", spotRoot, UiTheme.Hex(0x0A1B23, 0.94f), tc, 26, 2.8f);
            var pbrt = UiKit.AnchorBottom((RectTransform)plaqueBand.transform, 154f + botSafe, 932f, 342f);

            // 左上品质徽标 + 五行玉珠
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

            // 入场瞬爆光
            var spotBurst = UiKit.CreateSpriteImage("SpotBurst", spotRoot, FxBurstPath, preserveAspect: true);
            spotBurst.color = new Color(tc.r, tc.g, tc.b, 0.92f);
            UiKit.AnchorCenter((RectTransform)spotBurst.transform, 0f, 100f, 740f, 740f);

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

            UiKit.CreateCoverBackground("CeremonyBg", _resultLayer, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            var scrim = UiKit.CreateImage("CeremonyScrim", _resultLayer, new Color(0.02f, 0.06f, 0.09f, 0.76f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            var vortex = UiKit.CreateSpriteImage("Vortex", _resultLayer, FxVortexPath, preserveAspect: true);
            vortex.color = new Color(sc.r, sc.g, sc.b, 0.62f);
            var vrt = UiKit.AnchorCenter((RectTransform)vortex.transform, 0f, 10f, 740f, 740f);

            var mandala = UiKit.CreateSpriteImage("Mandala", _resultLayer, FxMandalaPath, preserveAspect: true);
            mandala.color = new Color(tc.r, tc.g, tc.b, 0.96f);
            var mrt = UiKit.AnchorCenter((RectTransform)mandala.transform, 0f, 10f, 780f, 780f);

            var innerRing = UiKit.CreateSpriteImage("InnerRing", _resultLayer, FxMetalRingPath, preserveAspect: true);
            innerRing.color = new Color(sc.r, sc.g, sc.b, 0.90f);
            UiKit.AnchorCenter((RectTransform)innerRing.transform, 0f, 10f, 460f, 460f);

            var skyBolt = UiKit.CreateSpriteImage("SkyBolt", _resultLayer, FxSkyBoltPath, preserveAspect: true);
            skyBolt.color = new Color(tc.r, tc.g, tc.b, 0.92f);
            UiKit.AnchorCenter((RectTransform)skyBolt.transform, 0f, 340f, 540f, 886f);

            var crack = UiKit.CreateSpriteImage("Crack", _resultLayer, FxCrackPath, preserveAspect: true);
            crack.color = new Color(tc.r, tc.g, tc.b, 0.92f);
            UiKit.AnchorCenter((RectTransform)crack.transform, 0f, 10f, 560f, 560f);

            var burst = UiKit.CreateSpriteImage("Starburst", _resultLayer, FxBurstPath, preserveAspect: true);
            burst.color = new Color(tc.r, tc.g, tc.b, 0.95f);
            UiKit.AnchorCenter((RectTransform)burst.transform, 0f, 10f, 700f, 700f);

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
        }

        // ═══════════ ACT V: 最终庆典汇总屏（单抽 & 十连升级版） ═══════════

        private void SetupResultBackdrop(bool allDup, int maxRarity, string titleText, string subtitleText = null)
        {
            UiKit.ClearChildren(_resultLayer);
            _resultLayer.gameObject.SetActive(true);

            UiKit.CreateCoverBackground("ResBg", _resultLayer, "subpackages/pkg-scene/images/bg/scene_gacha_egg.jpg");
            var scrim = UiKit.CreateImage("Scrim", _resultLayer, UiTheme.Hex(0x0B1B22, allDup ? 0.64f : 0.74f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            Color tc = TierPrimaryColor(maxRarity);
            var rays = UiKit.CreateSpriteImage("Rays", _resultLayer, FxMandalaPath, preserveAspect: true);
            rays.color = new Color(tc.r, tc.g, tc.b, maxRarity >= 3 ? 0.42f : 0.24f);
            var raysRt = UiKit.AnchorCenter((RectTransform)rays.transform, 0f, 200f, 940f, 940f);

            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>();
            if (fx == null) fx = _resultLayer.gameObject.AddComponent<GachaFxTicker>();
            fx.Rays = raysRt;
            fx.SecondaryRing = null;
            fx.AuraPulse = null;
            fx.Petals.Clear();
            fx.Sheens.Clear();

            int petalCount = maxRarity >= 3 ? 18 : 12;
            for (int i = 0; i < petalCount; i++)
            {
                var pt = UiKit.CreateSpriteImage($"Petal_{i}", _resultLayer, FxPetalMotePath, preserveAspect: true);
                pt.color = maxRarity >= 3 && i % 2 == 0
                    ? new Color(tc.r, tc.g, tc.b, 0.72f)
                    : new Color(1f, 0.94f, 0.86f, 0.56f + (i % 3) * 0.12f);
                float sz = 24f + (i % 4) * 9f;
                float px = ((i * 173) % 980) - 490f;
                float py = ((i * 211) % 1600) - 800f;
                var prt = UiKit.AnchorCenter((RectTransform)pt.transform, px, py, sz, sz);
                fx.Petals.Add((prt, 64f + (i % 5) * 24f, 22f + (i % 3) * 14f, ((i % 2 == 0) ? 1f : -1f) * (34f + (i % 4) * 14f), -980f, 980f));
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

            // 单抽（无论新宠还是重复转化碎片）100% 统一呈现大尺寸品质色卡片（R绿/SR蓝/SSR紫/UR橙金），一眼辨品质，与十连完全一致！
            string subtitle = o.Duplicate
                ? (o.Universal > 0
                    ? $"◆  已结缘灵宠 · 转化为 +{o.Shards} 专属碎片 · 附赠 +{o.Universal} 通用碎片  ◆"
                    : $"◆  已结缘灵宠 · 自动凝炼为 +{o.Shards} 专属碎片  ◆")
                : $"◆  {TierBannerTitle(o.Rarity)} · 新灵宠已加入图鉴  ◆";
            SetupResultBackdrop(o.Duplicate, o.Rarity, o.Duplicate ? "召唤结果 · 碎片转化" : "召唤结果", subtitle);
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;

            const float cardW = 420f;
            const float cardH = 660f;
            Color tc = TierPrimaryColor(o.Rarity);
            var fx = _resultLayer.gameObject.GetComponent<GachaFxTicker>();

            var cardHalo = UiKit.CreateImage("SingleHalo", _resultLayer,
                new Color(tc.r, tc.g, tc.b, o.Rarity >= 4 ? 0.84f : (o.Rarity == 3 ? 0.68f : (o.Rarity == 2 ? 0.44f : 0.28f))));
            cardHalo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)cardHalo.transform, topSafe + 196f, cardW + 200f, cardH + 170f);

            var cardRoot = UiKit.CreateRect("ResultCardRoot", _resultLayer);
            UiKit.AnchorTop(cardRoot, topSafe + 236f, cardW, cardH);
            BuildSingleRarityCardVisual(cardRoot, o, cardW, cardH, sheenTicker: fx, allowTapPreview: true);

            // 精选对比卡置于单抽品质卡片与底部双钮之间
            float cardBottom = topSafe + 236f + cardH;
            float footerTop = PortraitViewport.DesignH - (64f + botSafe + 122f);
            float availH = footerTop - cardBottom;
            float compareY = availH > 372f ? cardBottom + (availH - 356f) * 0.46f : cardBottom + 16f;
            BuildCompareCard(_resultLayer, o, compareY);

            BuildResultFooter(isTen: false, wasFree: wasFree, botSafe: botSafe);
        }

        /// <summary>单抽专属大尺寸四阶品质色卡片（与十连卡片完全同源的绿/蓝/紫/橙金底板+浮雕框+全身立绘+角标+属性珠+NEW/碎片标签）。</summary>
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

            // 1. 底层：与稀有度严格一致的四阶光辉舞台底板（R绿 / SR蓝 / SSR紫 / UR橙金）
            var bgImg = UiKit.CreateSpriteImage("CardBg", cardRoot, TierCardBgPath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)bgImg.transform);

            // 2. 中层：巨幅 512×640 高清全身立绘（新宠与重复宠均满格清晰呈现）
            var petClip = new GameObject("PetClip", typeof(RectTransform), typeof(RectMask2D));
            petClip.transform.SetParent(cardRoot, false);
            var pcRt = UiKit.Stretch((RectTransform)petClip.transform, 10, 10, 10, 10);
            int star = o.Duplicate ? pd.PetStar(pet.Id) : 1;
            string skin = o.Duplicate ? pd.EquippedSkinOf(pet.Id) : null;
            var av = CreateLargePetShowcaseImage("Av", pcRt, pet.Id, star, skin);
            UiKit.AnchorTop((RectTransform)av.transform, 20f, cardW - 34f, cardH * 0.67f);

            // 3. 上层：四阶专属浮雕金属品质框
            var frame = UiKit.CreateSpriteImage("RarityFrame", cardRoot, TierCardFramePath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)frame.transform);

            // 4. SSR / UR 专属动态品质扫光
            if (o.Rarity >= 3 && sheenTicker != null)
            {
                var maskObj = new GameObject("SheenClip", typeof(RectTransform), typeof(RectMask2D));
                maskObj.transform.SetParent(cardRoot, false);
                var mRt = UiKit.Stretch((RectTransform)maskObj.transform, 10, 10, 10, 10);
                var sheen = UiKit.CreateImage("Sheen", mRt, new Color(sc.r, sc.g, sc.b, o.Rarity >= 4 ? 0.34f : 0.24f));
                sheen.sprite = UiKit.WhiteSprite;
                var sRt = UiKit.AnchorCenter((RectTransform)sheen.transform, -cardW, 0f, 68f, cardH * 1.45f);
                sRt.localEulerAngles = new Vector3(0f, 0f, -24f);
                sheenTicker.Sheens.Add((sRt, o.Rarity >= 4 ? 1.05f : 0.82f, cardW * 1.18f));
            }

            // 5. 左上品质角标 + 右上五行属性珠
            var rb = UiKit.CreateRarityBadge(cardRoot, pet.Rarity, 80f);
            UiKit.AnchorTopLeft(rb, 18f, 18f, rb.sizeDelta.x, rb.sizeDelta.y);

            var elOrb = UiKit.CreateSpriteImage("ElOrb", cardRoot, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)elOrb.transform, 20f, 20f, 60f, 60f);

            // 6. 底栏名牌 + NEW / 碎片转化高辨识状态标
            Color nameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF3B8) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
            var nmTxt = UiKit.CreateText("Nm", cardRoot, pet.Name, 42, nameCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorBottom((RectTransform)nmTxt.transform, 84f, cardW - 36f, 54f);
            UiKit.AddOutline(nmTxt, UiTheme.Hex(0x0A1216), 2.8f);

            if (!o.Duplicate)
            {
                var newSeal = UiKit.CreateSpriteImage("NewBadge", cardRoot, "subpackages/pkg-scene/images/ui/badge/gacha_result_new.png", preserveAspect: true);
                var nsrt = UiKit.AnchorBottom((RectTransform)newSeal.transform, 22f, 174f, 52f);
                var nst = UiKit.CreateText("NewTxt", nsrt, "NEW", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)nst.transform);
                UiKit.AddOutline(nst, UiTheme.Hex(0x203D18), 2f);
            }
            else
            {
                var shPill = UiKit.CreatePill("SingleShardPill", cardRoot, UiTheme.Hex(0x0B2D22, 0.96f), new Color(tc.r, tc.g, tc.b, 0.92f), 2.4f);
                var shrt = UiKit.AnchorBottom((RectTransform)shPill.transform, 20f, 326f, 54f);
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
                    RectTransform spot = null;
                    spot = BuildSovereignSpotlightOverlay(o, pet, includeSkipBtn: false, onTapContinue: () =>
                    {
                        if (spot != null) Destroy(spot.gameObject);
                    });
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

            // 精算大卡幅 2×5 阵列（196×324，满宽呈现超大全身灵宠立绘 + 绿/蓝/紫/橙金一眼辨品质！）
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

                // 品质外光环（R 轻翠晕 / SR 蔚蓝晕 / SSR 璀璨紫晕 / UR 烈阳橙金双层强晕！）
                Color tc = TierPrimaryColor(o.Rarity);
                if (o.Rarity >= 2)
                {
                    float glowA = o.Rarity >= 4 ? 0.88f : (o.Rarity == 3 ? 0.72f : 0.44f);
                    float padW = o.Rarity >= 4 ? 86f : (o.Rarity == 3 ? 68f : 42f);
                    float padH = o.Rarity >= 4 ? 68f : (o.Rarity == 3 ? 52f : 32f);
                    var glow = UiKit.CreateImage($"Glow_{i}", _resultLayer, new Color(tc.r, tc.g, tc.b, glowA));
                    glow.sprite = UiSprites.SoftRadialAura();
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
                float compareY = availH > 350f ? gridBottom + (availH - 336f) * 0.48f : gridBottom + 18f;
                BuildCompareCard(_resultLayer, featured, compareY);
            }

            BuildResultFooter(isTen: true, wasFree: false, botSafe: botSafe);
        }

        /// <summary>创建高精全身立绘（立即可用缩略图兜底零白闪，加载完瞬间无感替换为 512×640 高清全身立绘）。</summary>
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

            var fallbackSp = AssetLoader.LoadSpriteSync(AssetLoader.PetAvatarPath(petId, star, skinId));
            var imgAsync = UiKit.CreateImage(name, parent, fallbackSp != null ? Color.white : new Color(1f, 1f, 1f, 0.04f));
            imgAsync.sprite = fallbackSp;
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

            // 1. 底层：与稀有度严格一致的四阶光辉舞台底板（R绿 / SR蓝 / SSR紫 / UR橙金）
            var cardBg = UiKit.CreateSpriteImage("TierBg", host, TierCardBgPath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)cardBg.transform);

            // 2. 中层：超大 512×640 高清全身立绘（新宠与重复宠均满格大尺寸展示，面积较旧版提升 2.3 倍！）
            var petClip = new GameObject("PetClip", typeof(RectTransform), typeof(RectMask2D));
            petClip.transform.SetParent(host, false);
            var pcRt = UiKit.Stretch((RectTransform)petClip.transform, 6, 6, 6, 6);

            int star = o.Duplicate ? pd.PetStar(pet.Id) : 1;
            string skin = o.Duplicate ? pd.EquippedSkinOf(pet.Id) : null;
            var petImg = CreateLargePetShowcaseImage("PetArt", pcRt, pet.Id, star, skin);
            UiKit.AnchorTop((RectTransform)petImg.transform, 8f, cw - 10f, ch * 0.66f);

            // 3. 上层：四阶专属浮雕金属品质框（绿/蓝/紫/橙金，与角标及背景 100% 颜色统一！）
            var frame = UiKit.CreateSpriteImage("TierFrame", host, TierCardFramePath(o.Rarity), preserveAspect: false);
            UiKit.Stretch((RectTransform)frame.transform);

            // 4. SSR (紫) / UR (橙金) 卡片专属动态品质扫光
            if (o.Rarity >= 3 && sheenTicker != null)
            {
                var maskObj = new GameObject("SheenClip", typeof(RectTransform), typeof(RectMask2D));
                maskObj.transform.SetParent(host, false);
                var mRt = UiKit.Stretch((RectTransform)maskObj.transform, 8, 8, 8, 8);
                var sheen = UiKit.CreateImage("Sheen", mRt, new Color(sc.r, sc.g, sc.b, o.Rarity >= 4 ? 0.34f : 0.24f));
                sheen.sprite = UiKit.WhiteSprite;
                var sRt = UiKit.AnchorCenter((RectTransform)sheen.transform, -cw, 0f, 40f, ch * 1.45f);
                sRt.localEulerAngles = new Vector3(0f, 0f, -24f);
                sheenTicker.Sheens.Add((sRt, o.Rarity >= 4 ? 1.05f : 0.82f, cw * 1.18f));
            }

            // 5. 左上品质角标（48px 醒目尺寸，与卡框/光晕严格同色！）
            var rb = UiKit.CreateRarityBadge(host, pet.Rarity, 48f);
            UiKit.AnchorTopLeft(rb, 8f, 8f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 6. 底栏名牌区（位于卡片 72% 雕纹分界线之下，高对比暖白/浅金字 + 深墨描边）
            Color nameCol = o.Rarity >= 4 ? UiTheme.Hex(0xFFF3B8) : (o.Rarity == 3 ? UiTheme.Hex(0xF6DCFF) : UiTheme.Hex(0xFFFDF5));
            var nm = UiKit.CreateText("Nm", host, pet.Name, 30, nameCol, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)nm.transform, 54f, cw - 10f, 38f);
            UiKit.AddOutline(nm, UiTheme.Hex(0x071014), 2.0f);

            if (!o.Duplicate)
            {
                var nw = UiKit.CreateSpriteImage("NewBg", host, "subpackages/pkg-scene/images/ui/badge/gacha_result_new.png", preserveAspect: true);
                var nwrt = UiKit.AnchorBottom((RectTransform)nw.transform, 10f, 120f, 40f);
                var nt = UiKit.CreateText("T", nwrt, "NEW", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)nt.transform);
                UiKit.AddOutline(nt, UiTheme.Hex(0x1E3C16), 1.6f);
            }
            else
            {
                var shPill = UiKit.CreatePill("ShardPill", host, UiTheme.Hex(0x0B2D22, 0.94f), new Color(tc.r, tc.g, tc.b, 0.88f), 1.8f);
                var shrt = UiKit.AnchorBottom((RectTransform)shPill.transform, 10f, 166f, 40f);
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
                    RectTransform spot = null;
                    spot = BuildSovereignSpotlightOverlay(o, pet, includeSkipBtn: false, onTapContinue: () =>
                    {
                        if (spot != null) Destroy(spot.gameObject);
                    });
                    var burstTf = spot.Find("SpotBurst");
                    if (burstTf != null) burstTf.gameObject.SetActive(false);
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

        private void BuildCompareCard(RectTransform parent, GachaPullOutcome o, float topY)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(o.PetId);
            if (pet == null) return;

            var panel = UiKit.CreateSpriteImage("ComparePanel", parent, "subpackages/pkg-scene/images/ui/frame/gacha_result_compare_panel.png", preserveAspect: false, sliced: true);
            var prt = UiKit.AnchorTop((RectTransform)panel.transform, topY, 960f, 356f);

            if (o.Duplicate)
            {
                var hdr = UiKit.CreateText("Hdr", prt, $"已拥有 · {pet.Name}   获得 +{o.Shards} 碎片", 36, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)hdr.transform, 48f, 860f, 46f);

                int ownShards = pd.PetShards(pet.Id);
                var needOpt = pd.StarUpCost(pet.Id);
                int need = needOpt ?? Math.Max(1, ownShards);
                float ratio = needOpt.HasValue ? Mathf.Clamp01((float)ownShards / Math.Max(1, need)) : 1f;
                var bar = UiKit.CreateFramedProgressBar("ShardBar", prt, 700f, 54f, ratio, UiTheme.Hex(0x5CBF4A), out _);
                UiKit.AnchorTop(bar, 134f, 700f, 54f);

                string sub = needOpt.HasValue
                    ? $"当前碎片 {ownShards} / {need}（距升星还差 {Math.Max(0, need - ownShards)}）"
                    : $"当前碎片 {ownShards} · 已满星";
                var lbl = UiKit.CreateText("ProgLbl", prt, sub, 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)lbl.transform, 214f, 860f, 42f);
                return;
            }

            var roleDef = db.GetRole(pet.Role);
            var hTxt = UiKit.CreateText("Hdr", prt, $"[{UiTheme.RarityCode(pet.Rarity)}]  {pet.Name}", 38, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hTxt.transform, 44f, 30f, 360f, 44f);

            var rPill = UiKit.CreatePill("Role", prt, UiTheme.Hex(0x2F7842), UiTheme.Hex(0x1E542B), 2f);
            var rprt = UiKit.AnchorTopLeft((RectTransform)rPill.transform, 396f, 32f, 122f, 40f);
            var rt = UiKit.CreateText("T", rprt, roleDef?.Name ?? pet.Role, 30, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)rt.transform);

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

                var cmpLbl = UiKit.CreateText("Cmp", prt, $"对比上阵 · {cmpTarget.Name}", 30, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)cmpLbl.transform, 44f, 32f, 384f, 40f);
            }

            var statDefs = new (string name, int val, int delta, float x)[]
            {
                ("攻", newAtk, cmpTarget != null ? newAtk - cmpAtk : 0, 44f),
                ("生命", newHp, cmpTarget != null ? newHp - cmpHp : 0, 340f),
                ("回复", newRcv, cmpTarget != null ? newRcv - cmpRcv : 0, 636f),
            };
            for (int i = 0; i < statDefs.Length; i++)
            {
                var sd = statDefs[i];
                var chip = UiKit.CreateRoundedPanel($"SC_{i}", prt, UiTheme.Hex(0xFFF6E6), UiTheme.PanelBorderSoft, 14, 2f);
                var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, sd.x, 86f, 280f, 56f);
                string dStr = "";
                if (cmpTarget != null && sd.delta != 0)
                {
                    string dCol = sd.delta > 0 ? "#3D7A2B" : "#C9822A";
                    string sign = sd.delta > 0 ? "+" : "";
                    dStr = $" <color={dCol}>({sign}{sd.delta})</color>";
                }
                var t = UiKit.CreateText("T", crt, $"{sd.name} {sd.val}{dStr}", 30, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                t.supportRichText = true;
                UiKit.Stretch((RectTransform)t.transform, 8, 2, 8, 2);
            }

            var sk = SkillEngine.SkillForPet(pet, 1, 1, db);
            if (sk != null)
            {
                var skIc = UiKit.CreateSkillCircleIcon(prt, AssetLoader.SkillIconPath(sk.Id), 62f, false, UiTheme.GoldDeep, sk.Name);
                UiKit.AnchorTopLeft(skIc, 44f, 156f, 62f, 62f);

                int dPow = cmpTarget != null ? newPow - cmpPow : 0;
                string powDelta = cmpTarget != null && dPow != 0 ? $"（{(dPow > 0 ? "+" : "")}{dPow}）" : "";
                var skTxt = UiKit.CreateText("Sk", prt, $"技能 {sk.Name}  ·  战力 {newPow}{powDelta}", 30, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skTxt.transform, 118f, 162f, 800f, 48f);
            }

            bool hasSpace = pd.Team.Count < db.Root.Defaults.TeamSize;
            if (!pd.IsInTeam(pet.Id))
            {
                string btnLbl = hasSpace ? "一键上阵" : $"一键替换 · {cmpTarget?.Name ?? "队友"}";
                var eqBtn = UiKit.CreateActionButton("QuickTeam", prt, btnLbl, null, 440f, 88f, "success", () =>
                {
                    if (!hasSpace && cmpTarget != null) pd.RemoveFromTeam(cmpTarget.Id);
                    pd.AddToTeam(pet.Id);
                    AudioManager.PlayTeamEquip();
                    UiKit.ShowToast($"{pet.Name} 已加入出战编队！");
                    if (panel != null) panel.gameObject.SetActive(false);
                }, fontSize: 36, playDefaultClick: false);
                UiKit.AnchorBottom((RectTransform)eqBtn.transform, 26f, 440f, 88f);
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
