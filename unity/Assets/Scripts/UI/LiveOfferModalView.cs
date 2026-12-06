using System;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 业界顶尖「多风格场景触发式限时活动大框」：
    /// - newbie（风格 A · 赤焰朱金）：初遇仙礼 · 灵宠换新装（72h 倒计时 + 5 皮肤任选 + 免费试穿 1 局 + 3.6折灵玉/广告双轨 + 2套进阶豪礼）
    /// - stuck （风格 B · 月华银霜）：五行破局锦囊（精准匹配当前卡关 Boss 弱点克制属性碎片×20 + 经验×3000 + 体力×30）
    /// - vault （风格 D · 玄墨鎏金）：破境典藏礼（通关章节里程碑限定 · 万能碎片×30 + 召唤券×3 + 灵宠币×5000）
    /// 无版号合规纯 IAA 双轨运行，预留未来持版号混变直购槽位；所有字号收拢至 5 级（34/28/25/23/22），零父框溢出、零按钮重叠。
    /// </summary>
    public static class LiveOfferModalView
    {
        private static string _selectedNewbieSkinId;
        private static bool _adBusy;

        public static void Build(RectTransform root, IAppRouter router, string arg, Action close, Action rebuild)
        {
            string kind = (arg ?? "newbie").Trim().ToLowerInvariant();
            if (kind == "stuck" || kind == "stuck_counter") BuildStuckCounterModal(root, router, close, rebuild);
            else if (kind == "vault" || kind == "milestone_vault") BuildMilestoneVaultModal(root, router, close, rebuild);
            else BuildNewbieSkinModal(root, router, close, rebuild);
        }

        // ════════════ 1. 风格 A · 赤焰朱金「初遇仙礼 · 灵宠换新装」 ════════════

        private static void BuildNewbieSkinModal(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var skins = db.Root.PetSkins;
            if (skins == null || skins.Count == 0) { close?.Invoke(); return; }

            if (string.IsNullOrEmpty(_selectedNewbieSkinId) || db.GetSkin(_selectedNewbieSkinId) == null)
            {
                _selectedNewbieSkinId = skins[0].Id;
                for (int i = 0; i < skins.Count; i++)
                {
                    if (!pd.IsSkinOwned(skins[i].Id)) { _selectedNewbieSkinId = skins[i].Id; break; }
                }
            }
            var sk = db.GetSkin(_selectedNewbieSkinId) ?? skins[0];
            var meta = ShopLiveOpsService.ResolveSkinMeta(sk);
            var pet = db.GetPet(sk.PetId);
            long remMs = ShopLiveOpsService.NewbieOfferRemainingMs(pd, ShopLiveOpsService.NowMs());
            string cdStr = remMs > 0 ? ShopLiveOpsService.FormatCountdown(remMs) : "71:59:59";

            var panel = UiKit.CreateSpriteImage("NewbieOfferPanel", root,
                "images/ui/shop/shop_frame_crimson.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 8f, 948f, 1146f);
            UiKit.AddShadow(panel, new Color(0.03f, 0.01f, 0.02f, 0.56f), 0f, -12f);

            // 顶部赤焰雕花卷轴（标题直挂卷轴内部，零越界！）
            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_crimson.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "初遇仙礼 · 灵宠换新装", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 380f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x280608), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x461218), UiTheme.PlaqueGoldText, 34, close, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 上半大舞台展示区（随选中皮肤切换主题背景！）
            var stageClip = UiKit.CreateRect("OfferStageClip", prt);
            UiKit.AnchorTop(stageClip, 88f, 892f, 468f);
            stageClip.gameObject.AddComponent<RectMask2D>();

            var stBg = UiKit.CreateSpriteImage("StageBg", stageClip, $"images/ui/shop/shop_stage_{meta.ThemeKey}.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -40f, 892f, 892f * (1920f / 1080f));

            var stRim = UiKit.CreateRoundedPanel("StageRim", stageClip, Color.clear, UiTheme.Hex(0xF0C060, 0.85f), 20, 2.4f);
            UiKit.Stretch((RectTransform)stRim.transform);

            var halo = UiKit.CreateImage("Halo", stageClip, new Color(1f, 0.82f, 0.36f, 0.45f));
            halo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)halo.transform, -140f, -10f, 390f, 390f);

            var dais = UiKit.CreateSpriteImage("Dais", stageClip, $"images/ui/shop/shop_dais_{meta.ThemeKey}.png", preserveAspect: true);
            UiKit.AnchorBottomLeft((RectTransform)dais.transform, 34f, 16f, 412f, 88f);

            var hero = UiKit.CreateSpriteImage("HeroSkin", stageClip, !string.IsNullOrEmpty(sk.BodyPath) ? sk.BodyPath : sk.PortraitPath, preserveAspect: true);
            UiKit.AnchorBottomLeft((RectTransform)hero.transform, 64f, 52f, 352f, 352f);

            // 左上「新人 3.6折」角标 + 右上真实倒计时胶囊
            BuildTag(stageClip, "hot", "新人 3.6折", 18f, 18f, 174f, 46f);
            var cdPill = UiKit.CreatePill("CountdownPill", stageClip, UiTheme.Hex(0x16080B, 0.88f), UiTheme.Hex(0xF6CA6A), 2.0f);
            var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, 18f, 18f, 256f, 46f);
            var cdTxt = UiKit.CreateText("Cd", cdrt, $"限时剩余 {cdStr}", 23, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform);

            // 舞台右侧：皮肤名 + 收集/局内特权 + 附赠 2 件豪礼
            var rightCard = UiKit.CreateRoundedPanel("InfoBox", stageClip, UiTheme.Hex(0x18090D, 0.84f), UiTheme.Hex(0xE8B454, 0.78f), 20, 2.0f);
            var rcrt = UiKit.AnchorTopRight((RectTransform)rightCard.transform, 18f, 80f, 418f, 366f);

            var sn = UiKit.CreateText("SName", rcrt, $"{sk.Name}（{pet?.Name ?? ""}）", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)sn.transform, 20f, 18f, 380f, 40f);
            UiKit.AddOutline(sn, UiTheme.Hex(0x1A0608), 1.8f);

            var s1 = UiKit.CreateText("S1", rcrt, $"◆ 拥有即生效：全队攻血 +1.5%\n◆ 局内【{meta.PerkName}】：{meta.PerkDesc}", 22, UiTheme.Hex(0xFFE9B4), TextAnchor.UpperLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)s1.transform, 20f, 68f, 380f, 104f);

            var bHdr = UiKit.CreateText("BHdr", rcrt, "◆ 新人礼包额外附赠 ◆", 23, UiTheme.Hex(0x9EF4D4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)bHdr.transform, 178f, 360f, 32f);

            var bonusSpecs = new (string ic, string txt)[]
            {
                ("images/ui/icon/currency_shard.png", "专属碎片×15"),
                ("images/ui/icon/currency_coin.png", "灵宠币×2000"),
            };
            for (int i = 0; i < bonusSpecs.Length; i++)
            {
                var bc = UiKit.CreateRoundedPanel($"Bonus_{i}", rcrt, UiTheme.Hex(0x2A1218, 0.90f), UiTheme.Hex(0xD8A850, 0.65f), 14, 1.5f);
                var brt = UiKit.AnchorBottomLeft((RectTransform)bc.transform, 18f + i * 196f, 18f, 186f, 126f);
                var bic = UiKit.CreateSpriteImage("Ic", brt, bonusSpecs[i].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)bic.transform, 12f, 62f, 62f);
                var bt = UiKit.CreateText("T", brt, bonusSpecs[i].txt, 22, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)bt.transform, 10f, 178f, 32f);
            }

            // 中段：自选 5 套限定皮肤切换排
            var pickHdr = UiKit.CreateText("PickHdr", prt, "点击下方任选 1 套新人首发限定霓裳", 25, UiTheme.Hex(0xFFE7A4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)pickHdr.transform, 576f, 760f, 36f);

            var pickRow = UiKit.CreateRect("SkinPickRow", prt);
            UiKit.AnchorTop(pickRow, 622f, 892f, 168f);
            float pGap = 12f;
            float pW = (892f - pGap * (skins.Count - 1)) / skins.Count;
            for (int i = 0; i < skins.Count; i++)
            {
                var sItem = skins[i];
                var sm = ShopLiveOpsService.ResolveSkinMeta(sItem);
                bool sel = sItem.Id == sk.Id;
                bool itOwned = pd.IsSkinOwned(sItem.Id);
                var cell = UiKit.CreateSpriteImage($"PickSkin_{i}", pickRow,
                    $"images/ui/shop/shop_frame_{sm.ThemeKey}.png", preserveAspect: false, raycast: true, sliced: true);
                var crt = UiKit.AnchorBottomLeft((RectTransform)cell.transform, i * (pW + pGap), sel ? 8f : 0f, pW, sel ? 158f : 148f);
                if (sel)
                {
                    var selRim = UiKit.CreateRoundedPanel("Sel", crt, Color.clear, UiTheme.Hex(0xFFE478), 20, 3.6f);
                    UiKit.Stretch((RectTransform)selRim.transform, 2, 2, 2, 2);
                }
                var av = UiKit.CreateSpriteImage("Av", crt, !string.IsNullOrEmpty(sItem.PortraitPath) ? sItem.PortraitPath : sItem.BodyPath, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)av.transform, 14f, 92f, 92f);
                var nm = UiKit.CreateText("Nm", crt, itOwned ? "已收藏" : sItem.Name, 22,
                    itOwned ? UiTheme.Hex(0x88F4CC) : (sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xE6EAE8)), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)nm.transform, 12f, pW - 10f, 30f);

                string capSid = sItem.Id;
                var btn = cell.gameObject.AddComponent<Button>();
                btn.targetGraphic = cell;
                btn.transition = Selectable.Transition.None;
                cell.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_selectedNewbieSkinId == capSid) return;
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    _selectedNewbieSkinId = capSid;
                    rebuild?.Invoke();
                });
            }

            // 72h 进阶豪礼进度条（收集 2 套再送 3 抽 + 20 万能碎片！）
            int ownedSkinsCount = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw, db).OwnedCount;
            bool tier2Ready = ShopLiveOpsService.IsNewbieTier2Ready(pd);
            var t2Bar = UiKit.CreateRoundedPanel("NewbieTier2Bar", prt, UiTheme.Hex(0x280B10, 0.94f), UiTheme.Hex(0xE8B454), 18, 2.0f);
            var t2rt = UiKit.AnchorTop((RectTransform)t2Bar.transform, 804f, 892f, 116f);
            var t2Txt = UiKit.CreateText("T2Txt", t2rt,
                $"72小时进阶豪礼（{Math.Min(ownedSkinsCount, 2)}/2 套）：集齐 2 套限定霓裳\n<size=22><color=#98F4D2>额外加赠：召唤券 ×3 · 万能碎片 ×20</color></size>",
                25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            t2Txt.supportRichText = true;
            UiKit.AnchorTopLeft((RectTransform)t2Txt.transform, 24f, 21f, 616f, 74f);

            string t2Lbl = ops.NewbieTier2Claimed ? "✓ 已领取" : (tier2Ready ? "领取豪礼" : "待集齐");
            Color t2Bg = tier2Ready ? UiTheme.Gold : (ops.NewbieTier2Claimed ? UiTheme.Hex(0x1B5446, 0.96f) : UiTheme.Hex(0x283244, 0.96f));
            Color t2Fg = tier2Ready ? UiTheme.Hex(0x3D1E04) : (ops.NewbieTier2Claimed ? UiTheme.Hex(0xA6F8DC) : UiTheme.Hex(0xE8EEF8));
            var t2Btn = UiKit.CreateButton("NewbieTier2Btn", t2rt, t2Lbl, t2Bg, t2Fg, 25, () =>
            {
                if (ops.NewbieTier2Claimed) { UiKit.ShowToast("72小时进阶豪礼已领取"); return; }
                if (!tier2Ready) { UiKit.ShowToast("72小时内集齐任意 2 套限定皮肤即可领取！"); return; }
                var g = ShopLiveOpsService.ClaimNewbieTier2Bonus(pd);
                if (g.Ok)
                {
                    AnalyticsService.Instance.TrackOfferAction("newbie_tier2", "claim", "milestone", 0);
                    AudioManager.PlaySfx("shop_purchase", 0.92f);
                    UiKit.ShowToast("领取 72h 进阶豪礼：召唤券 +3 · 万能碎片 +20！");
                    rebuild?.Invoke();
                }
            }, cornerRadius: 18, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)t2Btn.transform, 22f, 26f, 206f, 64f);

            // 底部核心价值锚点 + 三钮转化区（免费试穿 1 局 / 180 灵玉特惠 / 看广告免费直领）
            var anchor = UiKit.CreateText("PriceAnchor", prt,
                $"原价 {ShopLiveOpsService.Config.NewbieSkinOrigLingyu} 灵玉  →  新人专享 3.6 折仅 {ShopLiveOpsService.Config.NewbieSkinPriceLingyu} 灵玉，或看 {ShopLiveOpsService.Config.NewbieSkinAdCost} 次广告免费直领！",
                23, UiTheme.Hex(0xFFEAA4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)anchor.transform, 134f, 880f, 36f);

            var actRow = UiKit.CreateRect("OfferActions", prt);
            UiKit.AnchorBottom(actRow, 36f, 892f, 84f);

            bool claimedFirst = ops.NewbieOfferClaimed || pd.IsSkinOwned(sk.Id);
            if (claimedFirst)
            {
                var goShop = UiKit.CreateActionButton("GoBoutiqueBtn", actRow, "前往「霓裳华阁」收藏第 2 套皮肤 ›", null, 580f, 78f, "gold", () =>
                {
                    close?.Invoke();
                    router?.OpenShop("skin");
                }, fontSize: 28);
                UiKit.AnchorCenter((RectTransform)goShop.transform, 0f, 0f, 580f, 78f);
            }
            else
            {
                bool canTrial = ShopLiveOpsService.CanStartFreeTrial(pd, sk.Id);
                bool isTrial = ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, sk.PetId);
                var trialBtn = UiKit.CreateActionButton("OfferTrialBtn", actRow,
                    isTrial ? "试穿中·去打1局" : (canTrial ? "免费试穿1局" : "已试穿"), null, 244f, 78f,
                    (canTrial || isTrial) ? "success" : "cream", () =>
                    {
                        if (!isTrial && canTrial)
                        {
                            ShopLiveOpsService.StartFreeTrial(pd, sk.Id);
                            AnalyticsService.Instance.TrackOfferAction("newbie_skin", "trial", "free", 0);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"已免费试穿【{sk.Name}】1 局！进关卡即见专属战姿与护盾");
                        }
                        close?.Invoke();
                    }, enabled: (canTrial || isTrial), fontSize: 25);
                UiKit.AnchorBottomLeft((RectTransform)trialBtn.transform, 0f, 3f, 244f, 78f);

                int price = ShopLiveOpsService.Config.NewbieSkinPriceLingyu;
                var buyBtn = UiKit.CreateActionButton("OfferBuyBtn", actRow, $"{price} 灵玉直购", null, 308f, 78f, "gold", () =>
                {
                    var res = ShopLiveOpsService.ClaimNewbieSkinOffer(pd, sk.Id, viaAd: false);
                    if (!res.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足，可右侧免费看广告领"); return; }
                    AnalyticsService.Instance.TrackOfferAction("newbie_skin", "buy_lingyu", "lingyu", price);
                    AudioManager.PlaySfx("shop_purchase", 0.94f);
                    UiKit.ShowToast($"恭喜获得【{sk.Name}】+ 专属碎片×15 + 灵宠币×2000！");
                    rebuild?.Invoke();
                }, fontSize: 25);
                UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 260f, 3f, 308f, 78f);

                int watched = pd.SkinAdWatchedCount(sk.Id);
                int adNeed = ShopLiveOpsService.Config.NewbieSkinAdCost;
                var adBtn = UiKit.CreateActionButton("OfferAdBtn", actRow, $"▶ 广告免费领 ({watched}/{adNeed})", null, 308f, 78f, "gold", () =>
                {
                    if (_adBusy) return;
                    _adBusy = true;
                    GameCoroutineRunner.Run(WatchOfferAdRoutine("offer_newbie_skin", () =>
                    {
                        _adBusy = false;
                        int next = pd.SkinAdWatchedCount(sk.Id) + 1;
                        if (next >= adNeed)
                        {
                            var res = ShopLiveOpsService.ClaimNewbieSkinOffer(pd, sk.Id, viaAd: true);
                            if (res.Ok)
                            {
                                AnalyticsService.Instance.TrackOfferAction("newbie_skin", "watch_ad", "ad", adNeed);
                                AudioManager.PlaySfx("shop_purchase", 0.94f);
                                UiKit.ShowToast($"免费解锁【{sk.Name}】+ 碎片×15 + 币×2000！");
                            }
                        }
                        else
                        {
                            pd.Raw.SkinAdWatched[sk.Id] = next;
                            pd.Save();
                            UiKit.ShowToast($"进度 +1（{next}/{adNeed}），再看 1 次即领全套新人礼！");
                        }
                        rebuild?.Invoke();
                    }, () => _adBusy = false));
                }, fontSize: 25);
                UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 3f, 308f, 78f);
            }
        }

        // ════════════ 2. 风格 B · 月华银霜「五行破局锦囊」（同关连败 2 次精准克制补强） ════════════

        private static void BuildStuckCounterModal(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var (stageLbl, enemyEl, counterEl, recPets) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string enemyCn = BalanceDatabase.ElementNames.TryGetValue(enemyEl, out var ec) ? ec : "木";
            string counterCn = BalanceDatabase.ElementNames.TryGetValue(counterEl, out var cc) ? cc : "金";
            string recPetName = recPets.Count > 0 ? recPets[0].Name : $"{counterCn}系灵宠";
            string recArtPath = recPets.Count > 0
                ? AssetLoader.PetShowcasePath(recPets[0].Id, pd.PetStar(recPets[0].Id), pd.EffectiveSkinOf(recPets[0].Id))
                : AssetLoader.OrbImagePath(counterEl);

            var panel = UiKit.CreateSpriteImage("StuckOfferPanel", root,
                "images/ui/shop/shop_frame_moon.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 10f, 926f, 1060f);
            UiKit.AddShadow(panel, new Color(0.02f, 0.04f, 0.10f, 0.56f), 0f, -12f);

            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_moon.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "五行破局锦囊", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 360f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x0A1630), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x162C52), UiTheme.PlaqueGoldText, 34, close, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 月华星穹舞台窗
            var stClip = UiKit.CreateRect("StageClip", prt);
            UiKit.AnchorTop(stClip, 88f, 868f, 386f);
            stClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("Bg", stClip, "images/ui/shop/shop_stage_moon.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -60f, 868f, 868f * (1920f / 1080f));
            BuildTag(stClip, "value", "克制破局 4折", 18f, 18f, 198f, 46f);

            var petImg = UiKit.CreateSpriteImage("CounterPet", stClip, recArtPath, preserveAspect: true);
            UiKit.AnchorBottomLeft((RectTransform)petImg.transform, 52f, 22f, 308f, 308f);

            var tacBox = UiKit.CreateRoundedPanel("TacBox", stClip, UiTheme.Hex(0x0B1832, 0.86f), UiTheme.Hex(0x88C8F6, 0.80f), 20, 2.0f);
            var tbrt = UiKit.AnchorTopRight((RectTransform)tacBox.transform, 20f, 36f, 456f, 314f);
            var t1 = UiKit.CreateText("T1", tbrt, $"针对关卡：{stageLbl}", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)t1.transform, 22f, 24f, 412f, 40f);
            var t2 = UiKit.CreateText("T2", tbrt,
                $"敌方主属性为【{enemyCn}】，编入【{counterCn}系】灵宠可触发 1.5 倍属性克制！\n\n本锦囊精准定向补强「{recPetName}」，助你换阵一举破关。",
                23, UiTheme.Hex(0xDCEFFF), TextAnchor.UpperLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)t2.transform, 22f, 80f, 412f, 212f);

            // 3 件补给大卡
            var items = new (string ic, string txt)[]
            {
                (AssetLoader.OrbImagePath(counterEl), $"{recPetName}碎片×20"),
                ("images/ui/icon/currency_exp.png", "灵宠经验 ×3000"),
                ("images/ui/icon/currency_stamina.png", "仙桃体力 ×30"),
            };
            BuildThreeGiftCards(prt, 506f, 868f, items);

            int price = ShopLiveOpsService.Config.StuckPackPriceLingyu;
            var anc = UiKit.CreateText("Anc", prt,
                $"原价 {ShopLiveOpsService.Config.StuckPackOrigLingyu} 灵玉 → 破局特惠 {price} 灵玉，或看 1 次广告免费领！",
                23, UiTheme.Hex(0xB8E6FF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)anc.transform, 152f, 840f, 36f);

            var buyBtn = UiKit.CreateActionButton("StuckBuyBtn", prt, $"{price} 灵玉特惠领", null, 406f, 80f, "gold", () =>
            {
                var r = ShopLiveOpsService.ClaimStuckCounterOffer(pd, viaAd: false);
                if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足，可右侧免费看广告领"); return; }
                AnalyticsService.Instance.TrackOfferAction("stuck_counter", "buy_lingyu", "lingyu", price);
                AudioManager.PlaySfx("shop_purchase", 0.90f);
                UiKit.ShowToast($"破局补给到手：{recPetName}碎片 +20 · 经验 +3000 · 体力 +30！");
                close?.Invoke();
            }, fontSize: 28);
            UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 38f, 44f, 406f, 80f);

            var adBtn = UiKit.CreateActionButton("StuckAdBtn", prt, "▶ 看广告免费领", null, 406f, 80f, "success", () =>
            {
                if (_adBusy) return;
                _adBusy = true;
                GameCoroutineRunner.Run(WatchOfferAdRoutine("offer_stuck_counter", () =>
                {
                    _adBusy = false;
                    var r = ShopLiveOpsService.ClaimStuckCounterOffer(pd, viaAd: true);
                    if (r.Ok)
                    {
                        AnalyticsService.Instance.TrackOfferAction("stuck_counter", "watch_ad", "ad", 1);
                        AudioManager.PlaySfx("shop_purchase", 0.90f);
                        UiKit.ShowToast($"免费领取破局锦囊：{recPetName}碎片 +20 · 经验 +3000 · 体力 +30！");
                    }
                    close?.Invoke();
                }, () => _adBusy = false));
            }, fontSize: 28);
            UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 38f, 44f, 406f, 80f);
        }

        // ════════════ 3. 风格 D · 玄墨鎏金「破境典藏礼」（首通章节 Boss / 成就高光） ════════════

        private static void BuildMilestoneVaultModal(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            int ch = Math.Max(1, pd.ClearedChapterCount);

            var panel = UiKit.CreateSpriteImage("VaultOfferPanel", root,
                "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 10f, 926f, 1060f);
            UiKit.AddShadow(panel, new Color(0.01f, 0.01f, 0.03f, 0.62f), 0f, -12f);

            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_inkgold.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "破境典藏至尊礼", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 360f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x090A10), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x1E202C), UiTheme.PlaqueGoldText, 34, close, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            var stClip = UiKit.CreateRect("StageClip", prt);
            UiKit.AnchorTop(stClip, 88f, 868f, 386f);
            stClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("Bg", stClip, "images/ui/shop/shop_stage_inkgold.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -40f, 868f, 868f * (1920f / 1080f));

            BuildTag(stClip, "limit", "超值 500%", 18f, 18f, 188f, 46f);
            var cdPill = UiKit.CreatePill("VaultCd", stClip, UiTheme.Hex(0x0D0E14, 0.88f), UiTheme.Hex(0xF6CA6A), 2.0f);
            var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, 18f, 18f, 232f, 46f);
            var cdTxt = UiKit.CreateText("Cd", cdrt, "限购倒计时 01:59:59", 22, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform);

            var chestIc = UiKit.CreateSpriteImage("VaultChest", stClip, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)chestIc.transform, 0f, 10f, 240f, 240f);

            var cap = UiKit.CreateText("VaultCap", stClip, $"恭贺突破第 {ch} 章仙境 · 专属玄墨鎏金庆典锦盒", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorBottom((RectTransform)cap.transform, 20f, 820f, 44f);
            UiKit.AddOutline(cap, UiTheme.Hex(0x08090E), 2.2f);

            var items = new (string ic, string txt)[]
            {
                ("images/ui/icon/currency_shard.png", "万能碎片 ×30"),
                ("images/ui/icon/action_recruit.png", "高级召唤券 ×3"),
                ("images/ui/icon/currency_coin.png", "灵宠币 ×5000"),
            };
            BuildThreeGiftCards(prt, 506f, 868f, items);

            int price = ShopLiveOpsService.Config.VaultPackPriceLingyu;
            var anc = UiKit.CreateText("Anc", prt,
                $"原价 {ShopLiveOpsService.Config.VaultPackOrigLingyu} 灵玉 → 庆典 5 折仅 {price} 灵玉，或看广告免费带走！",
                23, UiTheme.Hex(0xFFEAA4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)anc.transform, 152f, 840f, 36f);

            var buyBtn = UiKit.CreateActionButton("VaultBuyBtn", prt, $"{price} 灵玉典藏领", null, 406f, 80f, "gold", () =>
            {
                var r = ShopLiveOpsService.ClaimMilestoneVaultOffer(pd, viaAd: false);
                if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast(r.FailReason == "already" ? "本章典藏礼已领" : "灵玉不足"); return; }
                AnalyticsService.Instance.TrackOfferAction("milestone_vault", "buy_lingyu", "lingyu", price);
                AudioManager.PlaySfx("shop_purchase", 0.94f);
                UiKit.ShowToast("开启破境典藏礼：万能碎片 +30 · 召唤券 +3 · 灵宠币 +5000！");
                close?.Invoke();
            }, fontSize: 28);
            UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 38f, 44f, 406f, 80f);

            var adBtn = UiKit.CreateActionButton("VaultAdBtn", prt, "▶ 看广告免费领", null, 406f, 80f, "success", () =>
            {
                if (_adBusy) return;
                _adBusy = true;
                GameCoroutineRunner.Run(WatchOfferAdRoutine("offer_milestone_vault", () =>
                {
                    _adBusy = false;
                    var r = ShopLiveOpsService.ClaimMilestoneVaultOffer(pd, viaAd: true);
                    if (r.Ok)
                    {
                        AnalyticsService.Instance.TrackOfferAction("milestone_vault", "watch_ad", "ad", 1);
                        AudioManager.PlaySfx("shop_purchase", 0.94f);
                        UiKit.ShowToast("免费开启破境典藏礼：万能碎片 +30 · 召唤券 +3 · 灵宠币 +5000！");
                    }
                    close?.Invoke();
                }, () => _adBusy = false));
            }, fontSize: 28);
            UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 38f, 44f, 406f, 80f);
        }

        private static void BuildThreeGiftCards(RectTransform parent, float topY, float rowW, (string ic, string txt)[] items)
        {
            float gap = 18f;
            float cw = (rowW - gap * 2f) / 3f;
            var row = UiKit.CreateRect("GiftRow", parent);
            UiKit.AnchorTop(row, topY, rowW, 256f);
            for (int i = 0; i < items.Length; i++)
            {
                var card = UiKit.CreateRoundedPanel($"Gift_{i}", row, UiTheme.Hex(0x0E1B24, 0.90f), UiTheme.Hex(0xE0B458, 0.84f), 20, 2.2f);
                var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, i * (cw + gap), 0f, cw, 256f);
                var halo = UiKit.CreateImage("H", crt, new Color(1f, 0.88f, 0.48f, 0.32f));
                halo.sprite = UiSprites.SoftGoldHalo();
                UiKit.AnchorTop((RectTransform)halo.transform, 18f, 152f, 152f);
                var ic = UiKit.CreateSpriteImage("Ic", crt, items[i].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 34f, 120f, 120f);
                var lb = UiKit.CreateText("Lb", crt, items[i].txt, 25, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lb.transform, 24f, cw - 16f, 42f);
            }
        }

        private static void BuildTag(RectTransform parent, string kind, string text, float x, float y, float w, float h)
        {
            var tag = UiKit.CreateSpriteImage("Tag", parent, $"images/ui/shop/shop_tag_{kind}.png", preserveAspect: false, raycast: false, sliced: true);
            var trt = UiKit.AnchorTopLeft((RectTransform)tag.transform, x, y, w, h);
            var lb = UiKit.CreateText("T", trt, text, 23, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)lb.transform, 10, 2, 10, 2);
            UiKit.AddOutline(lb, UiTheme.Hex(0x200806, 0.90f), 1.6f);
        }

        private static System.Collections.IEnumerator WatchOfferAdRoutine(string placementId, Action onSuccess, Action onCancel)
        {
            var task = PlatformService.ShowRewardedAdAsync(placementId, placementId);
            while (!task.IsCompleted) yield return null;
            bool ok = !task.IsFaulted && task.Result;
            if (ok) onSuccess?.Invoke();
            else
            {
                onCancel?.Invoke();
                UiKit.ShowToast("广告未完整观看，未领取奖励");
            }
        }
    }
}
