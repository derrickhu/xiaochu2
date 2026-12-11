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
    /// <summary>秘境洞府呼吸光晕动画。</summary>
    public sealed class RealmGlowPulse : MonoBehaviour
    {
        public Image Target;
        public float BaseAlpha = 0.42f;
        private float _t;

        private void Update()
        {
            if (Target == null) return;
            _t += Time.unscaledDeltaTime;
            var c = Target.color;
            c.a = BaseAlpha + Mathf.Sin(_t * 1.8f) * 0.14f;
            Target.color = c;
        }
    }

    /// <summary>
    /// 五行秘境场景（v2.2.0 青玉鎏金全面视觉与黄金拇指区布局重构）：
    /// - 全屏等比 Style A 云巅白玉祭坛底图（scene_realm.jpg）+ 顶栏深墨青氛围带 + 青玉返回钮 + 「五行秘境」场景匾 + 墨玉余次胶囊
    /// - 5 颗等大（92px）五行秘境珠统一收纳于半透墨青浮空条，配象牙/鎏金单字与无碰撞「今日」角标
    /// - 中央完全敞开对称主舞台：思源宋特粗鎏金洞天名（◆ 锐金洞天 ◆）+ 正中巨幅五属性青玉灵门（realm_gate_{el}.png）伫立云巅圆台
    /// - 底部黄金拇指区三层指令舱：统一单行「克制情报 | 挑战奖励」墨玉面板 → 3 档缎金/墨玉难度钮 → 全幅缎金主 CTA → 底部导航栏
    /// </summary>
    public sealed class SecretRealmView : MonoBehaviour
    {
        private IAppRouter _router;
        private int _selectedRealmIdx;
        private int _selectedTier = 1;
        private Coroutine _prewarmRoutine;

        private void OnDisable()
        {
            if (_prewarmRoutine != null)
            {
                StopCoroutine(_prewarmRoutine);
                _prewarmRoutine = null;
            }
        }

        private IEnumerator DeferredPrewarmRoutine(string element)
        {
            // 待场景首屏与灵门 60fps 稳定渲染完毕后，再低优后台预热其余 4 扇灵门与对应战场底图
            yield return new WaitForSecondsRealtime(0.45f);
            _prewarmRoutine = null;
            AssetLoader.PrewarmSecretRealmAssets(element);
            AssetLoader.PrewarmSprites(new[] { AssetLoader.BattleBgPath(element) }, battleScoped: false, priority: AssetLoadPriority.Prewarm);
        }

        public void Init(IAppRouter router)
        {
            _router = router;
            var sr = BalanceDatabase.Instance.Root.SecretRealm;
            var realms = sr?.Realms;
            if (realms != null)
            {
                _selectedRealmIdx = 0;
                for (int i = 0; i < realms.Count; i++)
                {
                    if (SecretRealmService.IsOpenToday(realms[i])) { _selectedRealmIdx = i; break; }
                }
            }
            _selectedTier = 1;
            int cleared = PlayerData.Instance.ClearedChapterCount;
            if (sr?.Tiers != null)
            {
                for (int i = 0; i < sr.Tiers.Count; i++)
                {
                    if (cleared >= sr.Tiers[i].UnlockChapter && sr.Tiers[i].Tier > _selectedTier)
                    {
                        _selectedTier = sr.Tiers[i].Tier;
                    }
                }
            }
            BuildScene();
        }

        public void Refresh() => BuildScene();

        private void BuildScene()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var sr = db.Root.SecretRealm;
            if (sr == null || sr.Realms == null || sr.Realms.Count == 0) return;

            _selectedRealmIdx = Mathf.Clamp(_selectedRealmIdx, 0, sr.Realms.Count - 1);
            var realm = sr.Realms[_selectedRealmIdx];
            bool openToday = SecretRealmService.IsOpenToday(realm);
            int runsLeft = pd.RealmRunsLeft;
            int dailyCap = pd.EffectiveDailyRealmCap;
            float topSafe = PortraitViewport.TopSafeInsetDesign;

            int openCount = 0;
            for (int i = 0; i < sr.Realms.Count; i++)
            {
                if (SecretRealmService.IsOpenToday(sr.Realms[i])) openCount++;
            }

            // 1. 等比 Cover Style A 云巅祭坛背景 + 延迟低优后台预热其余五行灵门与对应战场底图（保证入场 60fps 零卡顿）
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_realm.jpg");
            if (_prewarmRoutine != null)
            {
                StopCoroutine(_prewarmRoutine);
                _prewarmRoutine = null;
            }
            if (isActiveAndEnabled)
            {
                _prewarmRoutine = StartCoroutine(DeferredPrewarmRoutine(realm.Element));
            }

            // 2. 顶栏丝滑羽化墨青氛围幕 + 青玉返回钮 + 「五行秘境」场景匾 + 右侧墨玉余次胶囊
            float headerY = topSafe + 68f;
            var hdrBand = UiKit.CreateImage("HeaderBand", root, UiTheme.Hex(0x0A1B23, 0.56f));
            hdrBand.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)hdrBand.transform, 0f, PortraitViewport.DesignW, headerY + 132f);

            UiKit.CreateBackButton(root, () => _router.OpenHome(), headerY);

            var plaque = UiKit.CreateNamePlaque("RealmTitle", root, "五行秘境", plate: "scene", width: 480f, height: 104f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 52f, 480f, 104f);

            var runPill = UiKit.CreatePill(
                "RunPill",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                runsLeft > 0 ? UiTheme.ChampagneGold : UiTheme.Danger,
                2.2f);
            var rprt = UiKit.AnchorTopRight((RectTransform)runPill.transform, 22f, headerY - 27f, 206f, 54f);
            var runTxt = UiKit.CreateText("RunTxt", rprt, $"剩余 {runsLeft}/{dailyCap}", 30,
                runsLeft > 0 ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xFF9A8A), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)runTxt.transform, 8, 2, 8, 2);

            // 3. 5 颗等大（94px）五行秘境珠统一收纳于半透墨青浮空条（位于左上角青玉返回钮流苏下方 184px，零碰撞）
            float orbBarTop = topSafe + 184f;
            const float orbBarH = 152f;
            var orbBar = UiKit.CreateRoundedPanel(
                "RealmOrbBar",
                root,
                UiTheme.Hex(0x0C1E26, 0.78f),
                new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.78f),
                24,
                2.2f);
            var obrt = UiKit.AnchorTop((RectTransform)orbBar.transform, orbBarTop, 1016f, orbBarH);

            for (int i = 0; i < sr.Realms.Count; i++)
            {
                var r = sr.Realms[i];
                bool sel = i == _selectedRealmIdx;
                bool isOpen = SecretRealmService.IsOpenToday(r);
                float cx = (i - 2) * 196f;
                int capIdx = i;

                var hit = UiKit.CreateImage($"RealmOrb_{r.Element}", obrt, new Color(0, 0, 0, 0), raycast: true);
                var hrt = UiKit.AnchorCenter((RectTransform)hit.transform, cx, 0f, 180f, orbBarH);
                var btn = hit.gameObject.AddComponent<Button>();
                btn.targetGraphic = hit;
                btn.transition = Selectable.Transition.None;
                hit.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_selectedRealmIdx == capIdx) return;
                    AudioManager.PlayUiTab();
                    _selectedRealmIdx = capIdx;
                    BuildScene();
                });

                if (sel)
                {
                    Color ec = UiTheme.ElementColor(r.Element);
                    var glow = UiKit.CreateImage("Glow", hrt, Color.white);
                    glow.sprite = UiSprites.Circle(new Color(ec.r, ec.g, ec.b, 0.30f), UiTheme.ChampagneGold, 3.8f, 128);
                    UiKit.AnchorCenter((RectTransform)glow.transform, 0f, 16f, 120f, 120f);
                }

                var orb = UiKit.CreateSpriteImage("Orb", hrt, AssetLoader.RealmOrbPath(r.Element), preserveAspect: true);
                orb.color = isOpen ? Color.white : new Color(0.65f, 0.68f, 0.70f, 0.68f);
                UiKit.AnchorCenter((RectTransform)orb.transform, 0f, 14f, 94f, 94f);

                if (isOpen && (openCount == 1 || sel))
                {
                    var tag = UiKit.CreateRoundedPanel("Today", hrt, UiTheme.Hex(0xC94C38), UiTheme.Hex(0xF8E2A6), 11, 1.6f);
                    var trt = UiKit.AnchorTop((RectTransform)tag.transform, -20f, 78f, 34f);
                    var tt = UiKit.CreateText("T", trt, "今日", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)tt.transform);
                }

                var lbl = UiKit.CreateText("L", hrt, BalanceDatabase.ElementName(r.Element), 32,
                    sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xD8EAE6), TextAnchor.LowerCenter, useTitleFont: false, bold: true);
                UiKit.AnchorBottom((RectTransform)lbl.transform, 6f, 120f, 38f);
            }

            // 4. 自底向上锚定黄金拇指区三层指令舱：底栏 → 缎金 CTA → 3 档难度钮 → 统一单行「克制情报 | 挑战奖励」舱
            var resolvedTier = SecretRealmService.ResolveTier(_selectedTier, pd.ClearedChapterCount);
            bool tierUnlocked = pd.ClearedChapterCount >= resolvedTier.UnlockChapter;
            int stamCost = StaminaService.StageStaminaCost(null, isTower: false, isRealm: true, db: db);
            string counterEl = db.CounterElementOf(realm.Element);

            float ctaBottom = ChromeWidgets.EffectiveBottomNavReserve + 16f;
            const float ctaH = 104f;
            float diffBottom = ctaBottom + ctaH + 14f;
            const float diffH = 86f;
            float deckBottom = diffBottom + diffH + 14f;
            const float deckH = 132f;

            // 4A. 统一单行墨玉鎏金指令舱（左：五行克制对策 | 右：挑战奖励双筹码）
            BuildBottomIntelDeck(root, realm, counterEl, resolvedTier, deckBottom, deckH);

            // 4B. 4 档缎金/墨玉难度选择钮（初阶 / 中阶 / 高阶 / 绝境，按档位数自动等距居中排布）
            int tierCount = Math.Max(1, sr.Tiers.Count);
            float tierBtnW = tierCount >= 4 ? 236f : 314f;
            float tierStride = tierCount >= 4 ? 250f : 336f;
            int tierFontSize = tierCount >= 4 ? 30 : 32;
            for (int i = 0; i < tierCount; i++)
            {
                var tDef = SecretRealmService.ResolveTier(sr.Tiers[i].Tier, pd.ClearedChapterCount);
                bool sel = tDef.Tier == _selectedTier;
                bool unl = pd.ClearedChapterCount >= tDef.UnlockChapter;
                int capTier = tDef.Tier;
                string bgPath = sel
                    ? "subpackages/pkg-scene/images/ui/realm/realm_diff_selected.png"
                    : "subpackages/pkg-scene/images/ui/realm/realm_diff_idle.png";

                var tierPh = UiSprites.RoundedPanel(
                    sel ? UiTheme.Hex(0xD8A74A, 0.96f) : UiTheme.Hex(0x10262E, 0.92f),
                    sel ? UiTheme.Hex(0xFCE8AF) : UiTheme.ChampagneGold,
                    18,
                    2.4f);
                var btn = UiKit.CreateSpriteButton($"Tier_{tDef.Tier}", root, bgPath, () =>
                {
                    if (!unl)
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast($"通关第 {tDef.UnlockChapter} 章解锁{tDef.Name}");
                        return;
                    }
                    _selectedTier = capTier;
                    BuildScene();
                }, sliced: false, preserveAspect: false, placeholderSprite: tierPh);
                if (!unl) btn.targetGraphic.color = new Color(0.70f, 0.72f, 0.74f, 0.76f);
                float offsetX = (i - (tierCount - 1) * 0.5f) * tierStride;
                var trt = UiKit.AnchorBottom((RectTransform)btn.transform, diffBottom, tierBtnW, diffH, offsetX);

                string tierLabel = tDef.Tier == 1
                    ? tDef.Name
                    : (unl ? $"{tDef.Name}·{tDef.ScaleChapter}章" : $"{tDef.Name}·{tDef.UnlockChapter}章");
                Color txtCol = sel ? UiTheme.Hex(0x2E1804) : (unl ? UiTheme.Hex(0xEDF5F2) : UiTheme.Hex(0x9BB0B4));
                var nTxt = UiKit.CreateText("N", trt, tierLabel, tierFontSize, txtCol, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)nTxt.transform, 10, 4, 10, 4);
                if (sel) UiKit.AddOutline(nTxt, UiTheme.Hex(0xFFF4D4, 0.65f), 1.0f);
            }

            // 4C. 全幅缎金主 CTA
            if (!openToday)
            {
                var closedCta = UiKit.CreateWarmGoldCtaButton("RealmCta", root, "今日未开放", 604f, ctaH,
                    () => UiKit.ShowToast($"{realm.Name}今日未开放，周末全五行开放"), enabled: false);
                UiKit.AnchorBottom((RectTransform)closedCta.transform, ctaBottom, 604f, ctaH);
            }
            else if (runsLeft > 0)
            {
                string ctaTitle = tierUnlocked ? "编队出战" : $"需通关第{resolvedTier.UnlockChapter}章";
                var cta = UiKit.CreateWarmGoldCtaButton("RealmCta", root, ctaTitle, 604f, ctaH, () =>
                {
                    if (!tierUnlocked)
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast($"通关第 {resolvedTier.UnlockChapter} 章解锁{resolvedTier.Name}");
                        return;
                    }
                    if (!pd.HasStamina(stamCost))
                    {
                        _router.OpenOverlay(OverlayKind.Stamina, stamCost.ToString());
                        return;
                    }
                    var stage = SecretRealmService.BuildAndRegisterRealmStage(realm, _selectedTier);
                    Backend.AnalyticsService.Instance.TrackSecretRealmStart(realm.Id, realm.Element, _selectedTier, (int)Math.Round(stage.EffectiveChapter));
                    _router.OpenTeam(stage.Id, new BattleLaunchContext
                    {
                        Mode = "realm",
                        StageId = stage.Id,
                        RealmId = realm.Id,
                        RealmTier = _selectedTier,
                    });
                }, enabled: tierUnlocked);
                UiKit.AnchorBottom((RectTransform)cta.transform, ctaBottom, 604f, ctaH);
            }
            else
            {
                int adLeft = pd.AdRemainingToday("realm_extra_run");
                var adCta = UiKit.CreateWarmGoldCtaButton("RealmAdCta", root,
                    adLeft > 0 ? $"看广告 +1 次（余 {adLeft}）" : "今日次数已用完",
                    604f, ctaH, async () =>
                    {
                        if (adLeft <= 0) { UiKit.ShowToast("今日次数已用完"); return; }
                        var extra = new Dictionary<string, object> { ["realm"] = realm.Id, ["tier"] = _selectedTier };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("realm_extra_run", extra);
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { UiKit.ShowToast("广告未看完"); return; }
                        if (!pd.ConsumeAdUsage("realm_extra_run")) { UiKit.ShowToast("今日额外次数已用完"); return; }
                        AudioManager.PlayRewardGet();
                        UiKit.ShowToast("秘境挑战次数 +1！");
                        BuildScene();
                    }, enabled: adLeft > 0);
                UiKit.AnchorBottom((RectTransform)adCta.transform, ctaBottom, 604f, ctaH);
            }

            // 5. 中央完全敞开对称主舞台（洞天名 + 正中巨幅五属性青玉灵门，零遮挡伫立云巅白玉圆台！）
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float stageTop = orbBarTop + orbBarH + 14f;
            float stageBottomY = actualH - (deckBottom + deckH + 14f);
            float stageH = Mathf.Max(480f, stageBottomY - stageTop);

            Color elCol = UiTheme.ElementColor(realm.Element);
            var realmTitle = UiKit.CreateText("RealmName", root, realm.Name, 52, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)realmTitle.transform, stageTop + 6f, 640f, 68f);
            UiKit.AddOutline(realmTitle, UiTheme.Hex(0x0B1E26, 0.96f), 3.0f);
            UiKit.AddShadow(realmTitle, new Color(elCol.r * 0.45f, elCol.g * 0.45f, elCol.b * 0.45f, 0.55f), 0f, -4f);

            float diaOffset = Mathf.Max(140f, realm.Name.Length * 30f + 34f);
            var diaL = UiKit.CreateText("RealmDiaL", root, "◆", 30, UiTheme.ChampagneGold, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            UiKit.AnchorTop((RectTransform)diaL.transform, stageTop + 18f, 44f, 44f, -diaOffset);
            UiKit.AddOutline(diaL, UiTheme.Hex(0x0B1E26, 0.94f), 2.0f);
            var diaR = UiKit.CreateText("RealmDiaR", root, "◆", 30, UiTheme.ChampagneGold, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            UiKit.AnchorTop((RectTransform)diaR.transform, stageTop + 18f, 44f, 44f, diaOffset);
            UiKit.AddOutline(diaR, UiTheme.Hex(0x0B1E26, 0.94f), 2.0f);

            // 居中巨幅五属性灵门 + 呼吸五行光晕
            float gateTop = stageTop + 76f;
            float availGateH = Mathf.Max(420f, stageH - 84f);
            float gateH = Mathf.Clamp(availGateH, 420f, 940f);
            float gateW = Mathf.Min(780f, gateH * (1024f / 1384f));
            float gateY = gateTop + Mathf.Max(0f, (availGateH - gateH) * 0.5f);

            var glowImg = UiKit.CreateImage("GateGlow", root, new Color(elCol.r, elCol.g, elCol.b, 0.30f));
            glowImg.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)glowImg.transform, gateY + gateH * 0.04f, gateW * 1.32f, gateH * 0.94f, 0f);
            var pulse = glowImg.gameObject.AddComponent<RealmGlowPulse>();
            pulse.Target = glowImg;
            pulse.BaseAlpha = openToday ? 0.32f : 0.12f;

            var gate = UiKit.CreateSpriteImage("Gate", root, AssetLoader.RealmGatePath(realm.Element), preserveAspect: true);
            gate.color = openToday ? Color.white : new Color(0.68f, 0.72f, 0.74f, 0.80f);
            UiKit.AnchorTop((RectTransform)gate.transform, gateY, gateW, gateH, 0f);

            // 6. 底部青玉导航栏
            ChromeWidgets.BuildBottomNav(root, BottomTab.Realm, _router);
        }

        private static void BuildBottomIntelDeck(RectTransform root, RealmDef realm, string counterEl, RealmTierDef tier, float bottomY, float height)
        {
            const float w = 1028f;
            var deck = UiKit.CreateRoundedPanel(
                "IntelRewardDeck",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.93f),
                UiTheme.ChampagneGold,
                22,
                2.4f);
            var drt = UiKit.AnchorBottom((RectTransform)deck.transform, bottomY, w, height);

            // 中央金线分隔
            var div = UiKit.CreateImage("DeckDivider", drt, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.42f));
            div.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTopLeft((RectTransform)div.transform, 480f, 18f, 2f, height - 36f);

            // 左半：五行克制情报
            var bigOrb = UiKit.CreateSpriteImage("CounterOrb", drt, AssetLoader.RealmOrbPath(counterEl), preserveAspect: true);
            var ort = UiKit.AnchorTopLeft((RectTransform)bigOrb.transform, 16f, (height - 80f) * 0.5f, 80f, 80f);
            var kanji = UiKit.CreateText("K", ort, BalanceDatabase.ElementName(counterEl), 34, Color.white, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            UiKit.Stretch((RectTransform)kanji.transform);
            UiKit.AddOutline(kanji, UiTheme.Hex(0x0B1E26, 0.95f), 2.0f);

            string mainTip = $"{BalanceDatabase.ElementName(counterEl)}属灵宠克制{BalanceDatabase.ElementName(realm.Element)}敌人";
            var tipMain = UiKit.CreateText("TipMain", drt, mainTip, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)tipMain.transform, 104f, 20f, 370f, 42f);

            string subTip = tier.DynamicScale
                ? $"克制 ×1.75 · 第{tier.ScaleChapter}章难度"
                : "克制 ×1.75 · 优先上阵";
            var tipSub = UiKit.CreateText("TipSub", drt, subTip, 30, UiTheme.Hex(0x90EBD0), TextAnchor.MiddleLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)tipSub.transform, 104f, 68f, 370f, 42f);

            // 右半：挑战奖励双筹码
            var rHdr = UiKit.CreateText("RewardHdr", drt, "◆ 挑战奖励", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rHdr.transform, 496f, 14f, 220f, 36f);

            BuildRewardChip(drt, 496f, 56f, 250f, 58f, "images/ui/icon/currency_lingyu.png", $"灵玉 ×{tier.Lingyu}");
            BuildRewardChip(drt, 756f, 56f, 256f, 58f, "images/ui/icon/currency_coin.png", $"灵宠币 ×{tier.Coins}");
        }

        private static void BuildRewardChip(RectTransform parent, float x, float topY, float w, float h, string iconPath, string text)
        {
            var box = UiKit.CreateRoundedPanel("RewardChip", parent, UiTheme.Hex(0x08171E, 0.94f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.55f), 14, 1.6f);
            var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, x, topY, w, h);

            var ic = UiKit.CreateSpriteImage("Ic", brt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 8f, (h - 40f) * 0.5f, 40f, 40f);

            var txt = UiKit.CreateText("Val", brt, text, 30, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)txt.transform, 54f, 4f, w - 60f, h - 8f);
        }
    }
}
