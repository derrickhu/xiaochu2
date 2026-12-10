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
    /// 极简焦点「多风格场景触发式限时活动大框」v2.15：
    /// - 砍掉所有冗长说明段落与多层套娃盒，每屏严格 1 个视觉大焦点 + 3 枚直观图标奖励 + 统一雕金胶囊 CTA，1 秒看懂重点！
    /// - 真实秒级倒计时（LiveCountdownLabel 逐秒跳动，永不冻死）；
    /// - 关闭任意活动弹窗均友好提示并保留首页左侧「限时礼」+ 珍宝阁「特惠」双入口随时重新打开获取。
    /// </summary>
    public static class LiveOfferModalView
    {
        private static string _selectedNewbieSkinId;
        private static bool _adBusy;

        public static void Build(RectTransform root, IAppRouter router, string arg, Action close, Action rebuild)
        {
            string kind = (arg ?? "newbie").Trim().ToLowerInvariant();
            Action closeWithHint = () =>
            {
                close?.Invoke();
                if (!TitleView.SuppressAutoLiveOffers)
                {
                    UiKit.ShowToast("限时福利已收至首页左侧「限时礼」与珍宝阁，随时可再次开启");
                }
            };
            if (kind == "stuck" || kind == "stuck_counter") BuildStuckCounterModal(root, router, closeWithHint, close, rebuild);
            else if (kind == "vault" || kind == "milestone_vault") BuildMilestoneVaultModal(root, router, closeWithHint, close, rebuild);
            else BuildNewbieSkinModal(root, router, closeWithHint, close, rebuild);
        }

        // ════════════ 1. 风格 A · 赤焰朱金「初遇仙礼」（大主角 C 位居中 + 实时倒计时 + 零冗余文案） ════════════

        private static void BuildNewbieSkinModal(RectTransform root, IAppRouter router, Action closeWithHint, Action silentClose, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var ops = ShopLiveOpsService.EnsureShopOps(pd.Raw);
            var skins = db.Root.PetSkins;
            if (skins == null || skins.Count == 0) { silentClose?.Invoke(); return; }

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

            // 确保新手窗口时间戳已启动以供实时倒计时跳动
            long nowMs = ShopLiveOpsService.NowMs();
            if (ops.NewbieOfferStartMs <= 0)
            {
                ops.NewbieOfferStartMs = nowMs;
            }

            const float panelW = 956f;
            const float panelH = 1104f;
            const float innerW = 896f;
            var panel = UiKit.CreateSpriteImage("NewbieOfferPanel", root,
                "images/ui/shop/shop_frame_crimson.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 8f, panelW, panelH);
            UiKit.AddShadow(panel, new Color(0.03f, 0.01f, 0.02f, 0.56f), 0f, -12f);

            // 顶部赤焰雕花卷轴（标题直挂卷轴内部，零越界！）
            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_crimson.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "初遇仙礼", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 360f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x280608), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x461218), UiTheme.PlaqueGoldText, 34, closeWithHint, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 18f, 18f, 62f, 62f);

            // ── 焦点 1：上半 50% 大舞台居中主角展示（彻底居中 C 位 + 实时跳动倒计时！） ──
            const float stageH = 486f;
            var stageClip = UiKit.CreateRect("OfferStageClip", prt);
            UiKit.AnchorTop(stageClip, 80f, innerW, stageH);
            stageClip.gameObject.AddComponent<RectMask2D>();

            var stBg = UiKit.CreateSpriteImage("StageBg", stageClip, $"images/ui/shop/shop_stage_{meta.ThemeKey}.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -38f, innerW, innerW * (1920f / 1080f));

            var stRim = UiKit.CreateRoundedPanel("StageRim", stageClip, Color.clear, UiTheme.Hex(0xF0C060, 0.85f), 20, 2.2f);
            UiKit.Stretch((RectTransform)stRim.transform);

            Color stageHaloCol = meta.Theme == SkinThemeKind.Moon ? new Color(0.60f, 0.90f, 1f, 0.34f)
                : (meta.Theme == SkinThemeKind.Jade ? new Color(0.58f, 0.96f, 0.82f, 0.34f) : new Color(1f, 0.82f, 0.44f, 0.36f));
            var halo = UiKit.CreateImage("Halo", stageClip, stageHaloCol);
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 22f, 540f, 380f);

            var floorPool = UiKit.CreateImage("FloorPool", stageClip, new Color(stageHaloCol.r, stageHaloCol.g, stageHaloCol.b, 0.28f));
            floorPool.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorBottom((RectTransform)floorPool.transform, 112f, 380f, 48f);

            var shadow = UiKit.CreateImage("HeroShadow", stageClip, new Color(0.03f, 0.02f, 0.05f, 0.56f));
            shadow.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorBottom((RectTransform)shadow.transform, 120f, 232f, 36f);

            // 超大绝对居中灵宠换装全身立绘！
            var hero = UiKit.CreateSpriteImage("HeroSkin", stageClip, !string.IsNullOrEmpty(sk.BodyPath) ? sk.BodyPath : sk.PortraitPath, preserveAspect: true);
            UiKit.AnchorBottom((RectTransform)hero.transform, 128f, 354f, 354f);

            // 左上「新人 3.6折」角标 + 右上真实秒级倒计时胶囊
            BuildTag(stageClip, "hot", "新人 3.6折", 16f, 16f, 192f, 48f);
            var cdPill = UiKit.CreatePill("CountdownPill", stageClip, UiTheme.Hex(0x14080C, 0.88f), UiTheme.Hex(0xF6CA6A), 2.0f);
            var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, 16f, 16f, 272f, 48f);
            var cdTxt = UiKit.CreateText("Cd", cdrt, "", 30, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform);
            UiKit.AttachCountdown(cdTxt, () => ShopLiveOpsService.NewbieOfferRemainingMs(pd, ShopLiveOpsService.NowMs()), prefix: "剩余 ", endText: "已结束");

            // 舞台底部半透压暗铭牌：1 行皮肤名 + 2 枚极简属性胶囊（零长句！）
            var capScrim = UiKit.CreateImage("CapScrim", stageClip, UiTheme.Hex(0x0D0508, 0.78f));
            var csrt = UiKit.AnchorBottom((RectTransform)capScrim.transform, 0f, innerW, 108f);

            var sn = UiKit.CreateText("SName", csrt, $"{sk.Name}  ·  {pet?.Name ?? ""}", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)sn.transform, 6f, innerW - 24f, 42f);
            UiKit.AddOutline(sn, UiTheme.Hex(0x160406), 1.8f);

            var sp1 = UiKit.CreatePill("Stat1", csrt, UiTheme.Hex(0x165446, 0.94f), UiTheme.Hex(0x74ECC8), 1.6f);
            var sp1rt = UiKit.AnchorBottom((RectTransform)sp1.transform, 10f, 364f, 44f, -194f);
            var sp1t = UiKit.CreateText("T", sp1rt, "全队攻血 +1.5%", 30, UiTheme.Hex(0xC2FFE8), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)sp1t.transform);

            var sp2 = UiKit.CreatePill("Stat2", csrt, UiTheme.Hex(0x521822, 0.94f), UiTheme.Hex(0xF6C868), 1.6f);
            var sp2rt = UiKit.AnchorBottom((RectTransform)sp2.transform, 10f, 364f, 44f, +194f);
            var sp2t = UiKit.CreateText("T", sp2rt, $"局内：{meta.PerkCompactTag}", 30, UiTheme.Hex(0xFFF0C6), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)sp2t.transform);

            // ── 焦点 2：3 枚横向简洁奖励条（纯图标 + 数量，1 秒看全附赠！） ──
            var rewRow = UiKit.CreateRect("BonusRow", prt);
            UiKit.AnchorTop(rewRow, 586f, innerW, 114f);
            var rewards = new (string ic, string txt)[]
            {
                (!string.IsNullOrEmpty(sk.PortraitPath) ? sk.PortraitPath : sk.BodyPath, "限定皮肤×1"),
                ("images/ui/icon/currency_shard.png", "专属碎片×15"),
                ("images/ui/icon/currency_coin.png", "灵宠币×2000"),
            };
            const float rGap = 12f;
            float rW = (innerW - rGap * 2f) / 3f; // 291px
            for (int i = 0; i < rewards.Length; i++)
            {
                var bc = UiKit.CreateRoundedPanel($"Bonus_{i}", rewRow, UiTheme.Hex(0x280B12, 0.92f), UiTheme.Hex(0xE0AE54, 0.72f), 16, 1.8f);
                var brt = UiKit.AnchorTopLeft((RectTransform)bc.transform, i * (rW + rGap), 0f, rW, 114f);
                var bic = UiKit.CreateSpriteImage("Ic", brt, rewards[i].ic, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)bic.transform, 10f, 24f, 64f, 64f);
                var bt = UiKit.CreateText("T", brt, rewards[i].txt, 30, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)bt.transform, 80f, 18f, rW - 84f, 78f);
            }

            // ── 焦点 3：5 套皮肤直选切换条（点击立即切换上方大舞台！） ──
            var pickRow = UiKit.CreateRect("SkinPickRow", prt);
            UiKit.AnchorTop(pickRow, 720f, innerW, 174f);
            const float pGap = 14f;
            float pW = (innerW - pGap * (skins.Count - 1)) / skins.Count; // 168px
            for (int i = 0; i < skins.Count; i++)
            {
                var sItem = skins[i];
                var sm = ShopLiveOpsService.ResolveSkinMeta(sItem);
                bool sel = sItem.Id == sk.Id;
                bool itOwned = pd.IsSkinOwned(sItem.Id);
                var cell = UiKit.CreateSpriteImage($"PickSkin_{i}", pickRow,
                    $"images/ui/shop/shop_frame_{sm.ThemeKey}.png", preserveAspect: false, raycast: true, sliced: true);
                var crt = UiKit.AnchorBottomLeft((RectTransform)cell.transform, i * (pW + pGap), sel ? 8f : 0f, pW, sel ? 166f : 156f);
                if (sel)
                {
                    var selRim = UiKit.CreateRoundedPanel("Sel", crt, Color.clear, UiTheme.Hex(0xFFE884), 20, 3.6f);
                    UiKit.Stretch((RectTransform)selRim.transform, 1, 1, 1, 1);
                }
                var av = UiKit.CreateSpriteImage("Av", crt, !string.IsNullOrEmpty(sItem.PortraitPath) ? sItem.PortraitPath : sItem.BodyPath, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)av.transform, 14f, 94f, 94f);
                var nm = UiKit.CreateText("Nm", crt, itOwned ? "已收藏" : sItem.Name, 30,
                    itOwned ? UiTheme.Hex(0x88F4CC) : (sel ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xE6EAE8)), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)nm.transform, 10f, pW - 6f, 38f);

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

            // ── 焦点 4：底部统一琉璃胶囊三钮操作栏（零混排、零多余废话！） ──
            var actRow = UiKit.CreateRect("OfferActions", prt);
            UiKit.AnchorBottom(actRow, 34f, innerW, 78f);

            bool claimedFirst = ops.NewbieOfferClaimed || pd.IsSkinOwned(sk.Id);
            if (claimedFirst)
            {
                var goShop = UiKit.CreateShopPillButton("GoBoutiqueBtn", actRow, "前往「霓裳华阁」体验全部外观", "gold", 620f, 74f, () =>
                {
                    silentClose?.Invoke();
                    router?.OpenShop("skin");
                }, fontSize: 32);
                UiKit.AnchorCenter((RectTransform)goShop.transform, 0f, 0f, 620f, 74f);
            }
            else
            {
                bool canTrial = ShopLiveOpsService.CanStartFreeTrial(pd, sk.Id);
                bool isTrial = ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, sk.PetId);
                var trialBtn = UiKit.CreateShopPillButton("OfferTrialBtn", actRow,
                    isTrial ? "试穿中 · 去战斗" : (canTrial ? "免费试穿1局" : "已试穿"),
                    (canTrial || isTrial) ? "jade" : "slate", 264f, 76f, () =>
                    {
                        if (!isTrial && canTrial)
                        {
                            ShopLiveOpsService.StartFreeTrial(pd, sk.Id);
                            AnalyticsService.Instance.TrackOfferAction("newbie_skin", "trial", "free", 0);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"已免费试穿【{sk.Name}】1 局！进关卡即见专属战姿与特效");
                        }
                        silentClose?.Invoke();
                    }, fontSize: 30, enabled: (canTrial || isTrial));
                UiKit.AnchorBottomLeft((RectTransform)trialBtn.transform, 0f, 2f, 264f, 76f);

                int price = ShopLiveOpsService.Config.NewbieSkinPriceLingyu;
                var buyBtn = UiKit.CreateShopPillButton("OfferBuyBtn", actRow, $"{price} (原500)", "gold", 304f, 76f, () =>
                {
                    var res = ShopLiveOpsService.ClaimNewbieSkinOffer(pd, sk.Id, viaAd: false);
                    if (!res.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足，可右侧看广告免费领"); return; }
                    AnalyticsService.Instance.TrackOfferAction("newbie_skin", "buy_lingyu", "lingyu", price);
                    AudioManager.PlaySfx("shop_purchase", 0.94f);
                    UiKit.ShowToast($"获得【{sk.Name}】+ 专属碎片×15 + 灵宠币×2000！");
                    rebuild?.Invoke();
                }, iconPath: "images/ui/icon/currency_lingyu.png", fontSize: 30);
                UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 276f, 2f, 304f, 76f);

                int watched = pd.SkinAdWatchedCount(sk.Id);
                int adNeed = ShopLiveOpsService.Config.NewbieSkinAdCost;
                var adBtn = UiKit.CreateShopPillButton("OfferAdBtn", actRow, $"广告领 {watched}/{adNeed}", "ad", 304f, 76f, () =>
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
                }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 30);
                UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 2f, 304f, 76f);
            }
        }

        // ════════════ 2. 风格 B · 月华银霜「五行破局锦囊」（精简 1 行克制重点 + 3 大礼 + 双统一钮） ════════════

        private static void BuildStuckCounterModal(RectTransform root, IAppRouter router, Action closeWithHint, Action silentClose, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var (stageLbl, enemyEl, counterEl, recPets) = ShopLiveOpsService.ResolveStageCounterRecommendation(pd);
            string enemyCn = BalanceDatabase.ElementNames.TryGetValue(enemyEl, out var ec) ? ec : "木";
            string counterCn = BalanceDatabase.ElementNames.TryGetValue(counterEl, out var cc) ? cc : "金";
            string recPetName = recPets.Count > 0 ? recPets[0].Name : $"{counterCn}系灵宠";
            string recArtPath = recPets.Count > 0
                ? AssetLoader.PetShowcasePath(recPets[0].Id, pd.PetStar(recPets[0].Id), pd.EffectiveSkinOf(recPets[0].Id))
                : AssetLoader.OrbImagePath(counterEl);

            const float panelW = 956f;
            const float panelH = 952f;
            const float innerW = 896f;
            var panel = UiKit.CreateSpriteImage("StuckOfferPanel", root,
                "images/ui/shop/shop_frame_moon.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 10f, panelW, panelH);
            UiKit.AddShadow(panel, new Color(0.02f, 0.04f, 0.10f, 0.56f), 0f, -12f);

            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_moon.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "五行破局锦囊", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 360f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x0A1630), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x162C52), UiTheme.PlaqueGoldText, 34, closeWithHint, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 18f, 18f, 62f, 62f);

            // 居中月华主角大舞台（1 行直击克制核心，零 3 段论文！）
            var stClip = UiKit.CreateRect("StageClip", prt);
            UiKit.AnchorTop(stClip, 82f, innerW, 380f);
            stClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("Bg", stClip, "images/ui/shop/shop_stage_moon.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -60f, innerW, innerW * (1920f / 1080f));
            var stRim = UiKit.CreateRoundedPanel("StageRim", stClip, Color.clear, UiTheme.Hex(0x88C8F6, 0.80f), 20, 2.0f);
            UiKit.Stretch((RectTransform)stRim.transform);

            BuildTag(stClip, "value", "克制破局 4折", 16f, 16f, 212f, 48f);

            var halo = UiKit.CreateImage("Halo", stClip, new Color(0.56f, 0.88f, 1f, 0.36f));
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 26f, 460f, 320f);

            var shadow = UiKit.CreateImage("PetShadow", stClip, new Color(0.04f, 0.08f, 0.16f, 0.48f));
            shadow.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorBottom((RectTransform)shadow.transform, 64f, 196f, 30f);

            var petImg = UiKit.CreateSpriteImage("CounterPet", stClip, recArtPath, preserveAspect: true);
            UiKit.AnchorBottom((RectTransform)petImg.transform, 68f, 296f, 296f);

            var capScrim = UiKit.CreateImage("CapScrim", stClip, UiTheme.Hex(0x09162E, 0.82f));
            var csrt = UiKit.AnchorBottom((RectTransform)capScrim.transform, 0f, innerW, 66f);
            var cap = UiKit.CreateText("Cap", csrt, $"【{counterCn}系】克制 {stageLbl}（{enemyCn}）· 伤害 +50%", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)cap.transform, 16f, 4f, 16f, 4f);

            // 3 件清晰补给大卡
            var items = new (string ic, string txt)[]
            {
                (AssetLoader.OrbImagePath(counterEl), $"{recPetName}碎×20"),
                ("images/ui/icon/currency_exp.png", "灵宠经验 ×3000"),
                ("images/ui/icon/currency_stamina.png", "仙桃体力 ×30"),
            };
            BuildThreeGiftCards(prt, 486f, innerW, items);

            int price = ShopLiveOpsService.Config.StuckPackPriceLingyu;
            var actRow = UiKit.CreateRect("StuckActions", prt);
            UiKit.AnchorBottom(actRow, 36f, innerW, 78f);

            var buyBtn = UiKit.CreateShopPillButton("StuckBuyBtn", actRow, $"{price} (原300)", "gold", 420f, 74f, () =>
            {
                var r = ShopLiveOpsService.ClaimStuckCounterOffer(pd, viaAd: false);
                if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("灵玉不足，可右侧看广告免费领"); return; }
                AnalyticsService.Instance.TrackOfferAction("stuck_counter", "buy_lingyu", "lingyu", price);
                AudioManager.PlaySfx("shop_purchase", 0.90f);
                UiKit.ShowToast($"破局补给到手：{recPetName}碎片 +20 · 经验 +3000 · 体力 +30！");
                silentClose?.Invoke();
            }, iconPath: "images/ui/icon/currency_lingyu.png", fontSize: 32);
            UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 0f, 2f, 420f, 74f);

            var adBtn = UiKit.CreateShopPillButton("StuckAdBtn", actRow, "看广告免费领", "ad", 420f, 74f, () =>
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
                    silentClose?.Invoke();
                }, () => _adBusy = false));
            }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 32);
            UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 2f, 420f, 74f);
        }

        // ════════════ 3. 风格 D · 玄墨鎏金「破境典藏礼」（真实 2h 持久化倒计时 + 零多余文字） ════════════

        private static void BuildMilestoneVaultModal(RectTransform root, IAppRouter router, Action closeWithHint, Action silentClose, Action rebuild)
        {
            var pd = PlayerData.Instance;
            int ch = Math.Max(1, pd.ClearedChapterCount);
            // 确保 2h 持久化倒计时立刻启动
            ShopLiveOpsService.VaultOfferRemainingMs(pd, ShopLiveOpsService.NowMs(), startIfPending: true);

            const float panelW = 956f;
            const float panelH = 952f;
            const float innerW = 896f;
            var panel = UiKit.CreateSpriteImage("VaultOfferPanel", root,
                "images/ui/shop/shop_frame_inkgold.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 10f, panelW, panelH);
            UiKit.AddShadow(panel, new Color(0.01f, 0.01f, 0.03f, 0.62f), 0f, -12f);

            var hdr = UiKit.CreateSpriteImage("OfferHeader", prt, "images/ui/shop/shop_hdr_inkgold.png", preserveAspect: true);
            var hrt = UiKit.AnchorTop((RectTransform)hdr.transform, -44f, 540f, 112f);
            var hTxt = UiKit.CreateText("Title", hrt, "破境典藏至尊礼", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorCenter((RectTransform)hTxt.transform, 0f, 4f, 360f, 52f);
            UiKit.AddOutline(hTxt, UiTheme.Hex(0x090A10), 2.6f);

            var closeBtn = UiKit.CreateButton("CloseOfferBtn", prt, "×", UiTheme.Hex(0x1E202C), UiTheme.PlaqueGoldText, 34, closeWithHint, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 18f, 18f, 62f, 62f);

            var stClip = UiKit.CreateRect("StageClip", prt);
            UiKit.AnchorTop(stClip, 82f, innerW, 380f);
            stClip.gameObject.AddComponent<RectMask2D>();
            var stBg = UiKit.CreateSpriteImage("Bg", stClip, "images/ui/shop/shop_stage_inkgold.jpg", preserveAspect: false);
            UiKit.AnchorCenter((RectTransform)stBg.transform, 0f, -40f, innerW, innerW * (1920f / 1080f));
            var stRim = UiKit.CreateRoundedPanel("StageRim", stClip, Color.clear, UiTheme.Hex(0xF0C060, 0.80f), 20, 2.0f);
            UiKit.Stretch((RectTransform)stRim.transform);

            BuildTag(stClip, "limit", "超值 5折", 16f, 16f, 188f, 48f);
            var cdPill = UiKit.CreatePill("VaultCd", stClip, UiTheme.Hex(0x0D0E14, 0.88f), UiTheme.Hex(0xF6CA6A), 2.0f);
            var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, 16f, 16f, 272f, 48f);
            var cdTxt = UiKit.CreateText("Cd", cdrt, "", 30, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform);
            UiKit.AttachCountdown(cdTxt, () => ShopLiveOpsService.VaultOfferRemainingMs(pd, ShopLiveOpsService.NowMs(), startIfPending: false), prefix: "剩余 ", endText: "已结束");

            var chestHalo = UiKit.CreateImage("VaultHalo", stClip, new Color(1f, 0.86f, 0.48f, 0.36f));
            chestHalo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)chestHalo.transform, 0f, 18f, 440f, 300f);

            var chestShadow = UiKit.CreateImage("VaultShadow", stClip, new Color(0.03f, 0.02f, 0.04f, 0.56f));
            chestShadow.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorCenter((RectTransform)chestShadow.transform, 0f, -86f, 210f, 34f);

            var chestIc = UiKit.CreateSpriteImage("VaultChest", stClip, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)chestIc.transform, 0f, 18f, 244f, 244f);

            var capScrim = UiKit.CreateImage("CapScrim", stClip, UiTheme.Hex(0x0B0C12, 0.80f));
            var csrt = UiKit.AnchorBottom((RectTransform)capScrim.transform, 0f, innerW, 64f);
            var cap = UiKit.CreateText("VaultCap", csrt, $"恭贺突破第 {ch} 章仙境 · 限时玄墨典藏", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)cap.transform, 16f, 4f, 16f, 4f);

            var items = new (string ic, string txt)[]
            {
                ("images/ui/icon/currency_shard.png", "万能碎片 ×30"),
                ("images/ui/icon/action_recruit.png", "高级召唤券 ×3"),
                ("images/ui/icon/currency_coin.png", "灵宠币 ×5000"),
            };
            BuildThreeGiftCards(prt, 486f, innerW, items);

            int price = ShopLiveOpsService.Config.VaultPackPriceLingyu;
            var actRow = UiKit.CreateRect("VaultActions", prt);
            UiKit.AnchorBottom(actRow, 36f, innerW, 78f);

            var buyBtn = UiKit.CreateShopPillButton("VaultBuyBtn", actRow, $"{price} (原560)", "gold", 420f, 74f, () =>
            {
                var r = ShopLiveOpsService.ClaimMilestoneVaultOffer(pd, viaAd: false);
                if (!r.Ok) { AudioManager.PlayErrorDenied(); UiKit.ShowToast(r.FailReason == "already" ? "本章典藏礼已领取" : "灵玉不足"); return; }
                AnalyticsService.Instance.TrackOfferAction("milestone_vault", "buy_lingyu", "lingyu", price);
                AudioManager.PlaySfx("shop_purchase", 0.94f);
                UiKit.ShowToast("获得万能碎片 ×30 · 高级召唤券 ×3 · 灵宠币 ×5000！");
                silentClose?.Invoke();
            }, iconPath: "images/ui/icon/currency_lingyu.png", fontSize: 32);
            UiKit.AnchorBottomLeft((RectTransform)buyBtn.transform, 0f, 2f, 420f, 74f);

            var adBtn = UiKit.CreateShopPillButton("VaultAdBtn", actRow, "看广告免费领", "ad", 420f, 74f, () =>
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
                        UiKit.ShowToast("免费领取破境典藏：万能碎片 ×30 · 召唤券 ×3 · 灵宠币 ×5000！");
                    }
                    silentClose?.Invoke();
                }, () => _adBusy = false));
            }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 32);
            UiKit.AnchorBottomRight((RectTransform)adBtn.transform, 0f, 2f, 420f, 74f);
        }

        private static void BuildThreeGiftCards(RectTransform parent, float topY, float rowW, (string ic, string txt)[] items)
        {
            var row = UiKit.CreateRect("GiftCardsRow", parent);
            UiKit.AnchorTop(row, topY, rowW, 256f);
            const float gap = 20f;
            float w = (rowW - gap * 2f) / 3f;
            for (int i = 0; i < items.Length; i++)
            {
                var box = UiKit.CreateRoundedPanel($"Gift_{i}", row, UiTheme.Hex(0x0D1622, 0.86f), UiTheme.Hex(0xE0B45A, 0.78f), 20, 2.0f);
                var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, i * (w + gap), 0f, w, 256f);
                var halo = UiKit.CreateImage("Halo", brt, new Color(1f, 0.90f, 0.62f, 0.28f));
                halo.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorTop((RectTransform)halo.transform, 16f, 160f, 160f);
                var ic = UiKit.CreateSpriteImage("Ic", brt, items[i].ic, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 30f, 128f, 128f);
                var lb = UiKit.CreateText("Lb", brt, items[i].txt, 30, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lb.transform, 22f, w - 12f, 42f);
            }
        }

        private static void BuildTag(RectTransform parent, string kind, string text, float x, float y, float w, float h)
        {
            var img = UiKit.CreateSpriteImage("Tag_" + kind, parent, $"images/ui/shop/shop_tag_{kind}.png", preserveAspect: false, raycast: false, sliced: true);
            var rt = UiKit.AnchorTopLeft((RectTransform)img.transform, x, y, w, h);
            var t = UiKit.CreateText("T", rt, text, 30, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)t.transform, 8f, 2f, 8f, 2f);
            UiKit.AddOutline(t, UiTheme.Hex(0x1E0806, 0.90f), 1.6f);
        }

        private static System.Collections.IEnumerator WatchOfferAdRoutine(string placementId, Action onReward, Action onFail)
        {
            var task = PlatformService.ShowPlacementRewardedAdAsync(placementId);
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
