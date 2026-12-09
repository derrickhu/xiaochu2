using System;
using System.Collections.Generic;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    public enum BottomTab
    {
        None,
        Codex,
        Gacha,
        Home,
        Realm,
        Tower,
    }

    public enum OverlayKind
    {
        Checkin,
        DailyQuest,
        Rank,
        Stamina,
        CurrencySource,
        Settings,
        Gm,
        Sidebar,
        DesktopShortcut,
        GameClub,
        ChapterReward,
        LiveOffer,
        CatchupHub,
    }

    public sealed class BattleLaunchContext
    {
        public string Mode = "mainline"; // mainline | elite | realm | tower
        public string StageId;
        public string RealmId;
        public int RealmTier = 1;
        public int TowerFloor;
        public string TowerPathKind = "battle";
        public Action<bool, double> OnCustomFinish;
    }

    /// <summary>全局场景与弹层路由句柄，解耦各场景视图与 GameBootstrap。</summary>
    public interface IAppRouter
    {
        void OpenHome(int? chapter = null);
        void OpenTeam(string stageId, BattleLaunchContext customBattle = null);
        void OpenBattle(BattleLaunchContext ctx);
        void OpenGacha();
        void OpenCodex();
        void OpenPetDetail(string petId, Action onBack = null, bool preview = false);
        void OpenShop(string initialTab = "shard", Action onBack = null);
        void OpenSecretRealm();
        void OpenTower();
        void OpenOverlay(OverlayKind kind, string arg = null, Action onClosed = null);
        void RefreshActiveScene();
    }

    /// <summary>
    /// 1:1 复刻原版公共 UI 壳层（ResourceBar.ts / chapterRewardScroll.ts / HomeLeftRail.ts / BottomNav.ts）：
    /// - HomeTopBar：三环描金头像 + 昵称 + 体力/灵玉/灵宠币双线金边奶油胶囊（点体力走 CurrencySource("stamina")）
    /// - ChapterRewardScroll：章节通关奖励卷轴（点击进只读预览态 PetDetailView(preview: true)）
    /// - HomeLeftRail：104px 圆角金边宣纸钮（排行/签到/日常/商店/设置 + 红点，干净无重描边）
    /// - BottomNav：仅在主线/秘境/通天塔显示，357px 云形底板，196/155px 图标，动态宽奶油标签胶囊，无红点
    /// </summary>
    public static class ChromeWidgets
    {
        /// <summary>收紧后的底部青玉云栏预留高度（与紧致底栏严格一致，释放黄金拇指区）。</summary>
        public const float BottomNavReserve = 286f;
        public static float EffectiveBottomNavReserve => BottomNavReserve + PortraitViewport.BottomSafeInsetDesign;

        /// <summary>单个双线金边奶油货币胶囊（1:1 复刻 ResourceBar.ts makeCurrencySourceChip）。</summary>
        public static RectTransform BuildCurrencyChip(
            Transform parent,
            string iconPath,
            string valueText,
            float width,
            Action onTap = null,
            bool showPlus = true,
            bool compact = false)
        {
            float h = compact ? 64f : 68f;
            float iconSz = compact ? 48f : 52f;
            float plusSz = compact ? 34f : 38f;
            var chipImg = UiKit.CreatePill(
                "CurrencyChip",
                parent,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.94f),
                UiTheme.Hex(0xE8C87A),
                2.6f,
                raycast: onTap != null,
                innerBorder: new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.52f));

            var rt = (RectTransform)chipImg.transform;
            rt.sizeDelta = new Vector2(width, h);

            var icon = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
            var irt = (RectTransform)icon.transform;
            irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(8f, 0f);
            irt.sizeDelta = new Vector2(iconSz, iconSz);

            float leftPad = iconSz + 10f;
            float rightPad = showPlus ? (plusSz + 10f) : 14f;
            var txt = UiKit.CreateText("Value", rt, valueText, compact ? 26 : 28, UiTheme.TextInverse, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, leftPad, 2f, rightPad, 2f);

            if (showPlus)
            {
                var plus = UiKit.CreateImage("Plus", rt, Color.white);
                plus.sprite = UiSprites.CurrencyPlusBadge();
                var prt = (RectTransform)plus.transform;
                prt.anchorMin = prt.anchorMax = new Vector2(1f, 0.5f);
                prt.pivot = new Vector2(1f, 0.5f);
                prt.anchoredPosition = new Vector2(-6f, 0f);
                prt.sizeDelta = new Vector2(plusSz, plusSz);
            }

            if (onTap != null)
            {
                var btn = chipImg.gameObject.AddComponent<Button>();
                btn.targetGraphic = chipImg;
                btn.transition = Selectable.Transition.None;
                chipImg.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.7f);
                    onTap();
                });
            }

            return rt;
        }

        /// <summary>首页顶栏（三环描金头像 + 昵称 + 体力/灵玉/灵宠币青玉描金胶囊 + 顶部氛围微暗幕）。</summary>
        public static RectTransform BuildHomeTopBar(Transform parent, IAppRouter router)
        {
            var pd = PlayerData.Instance;
            float y = 20f + PortraitViewport.TopSafeInsetDesign;

            // 顶部丝滑羽化墨青氛围幕（顶部压住亮天、向下柔顺消融，无横线割裂感）
            var scrim = UiKit.CreateImage("HomeTopScrim", parent, UiTheme.Hex(0x0A1B23, 0.54f));
            scrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)scrim.transform, 0f, PortraitViewport.DesignW, y + 168f);

            var bar = UiKit.CreateRect("HomeTopBar", parent);
            UiKit.AnchorTop(bar, y, 1044f, 92f);

            // 玩家三环描金头像 + 昵称一体化点击区（点击即展开「个人中心」：微信授权、音效/震动、云存档、玩家ID、版本号）
            bool avoidCapsule = PlatformService.IsMinigame;
            float profileBtnW = avoidCapsule ? 236f : 292f;
            var profileHost = UiKit.CreateImage("AvatarProfileBtn", bar, new Color(0, 0, 0, 0), raycast: true);
            var phRt = (RectTransform)profileHost.transform;
            phRt.anchorMin = phRt.anchorMax = new Vector2(0f, 0.5f);
            phRt.pivot = new Vector2(0f, 0.5f);
            phRt.anchoredPosition = new Vector2(2f, 0f);
            phRt.sizeDelta = new Vector2(profileBtnW, 92f);

            // 昵称底托柔和暗青胶囊（与左侧头像无缝衔接，一眼识别可点击展开个人中心）
            var namePlate = UiKit.CreatePill("NamePlate", phRt,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.84f),
                new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.76f),
                2.0f,
                innerBorder: new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.36f));
            var nprt = (RectTransform)namePlate.transform;
            nprt.anchorMin = nprt.anchorMax = new Vector2(0f, 0.5f);
            nprt.pivot = new Vector2(0f, 0.5f);
            nprt.anchoredPosition = new Vector2(54f, 0f);
            nprt.sizeDelta = new Vector2(profileBtnW - 58f, 58f);

            var ring = UiKit.CreateImage("AvatarRing", phRt, Color.white);
            ring.sprite = UiSprites.AvatarGoldRing();
            var ringRt = (RectTransform)ring.transform;
            ringRt.anchorMin = ringRt.anchorMax = new Vector2(0f, 0.5f);
            ringRt.pivot = new Vector2(0f, 0.5f);
            ringRt.anchoredPosition = new Vector2(4f, 0f);
            ringRt.sizeDelta = new Vector2(92f, 92f);

            var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(ringRt, false);
            var maskImg = maskGo.GetComponent<Image>();
            maskImg.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 96);
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.Stretch((RectTransform)maskGo.transform, 7, 7, 7, 7);

            var avatar = UiKit.CreateSpriteImage("AvatarImg", maskGo.transform, "images/ui/avatar/player_default.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)avatar.transform);
            string cachedAv = RankCloudService.ResolveAvatarUrl();
            if (!string.IsNullOrEmpty(cachedAv))
            {
                AssetLoader.LoadRemoteAvatarAsync(cachedAv, sp =>
                {
                    if (sp != null && avatar != null) avatar.sprite = sp;
                });
            }

            // 小游戏端避让右上系统胶囊按钮；昵称单行省略不换行（杜绝「仙灵小萌\n新」孤儿断行）
            string dispName = RankCloudService.ResolveDisplayName();
            if (avoidCapsule && dispName.Length > 4) dispName = dispName.Substring(0, 4) + "…";
            var nameTxt = UiKit.CreateText("Nickname", phRt, dispName, avoidCapsule ? 26 : 28, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleLeft, false, true);
            nameTxt.font = UiTheme.NicknameFont;
            nameTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var nrt = (RectTransform)nameTxt.transform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 0.5f);
            nrt.pivot = new Vector2(0f, 0.5f);
            nrt.anchoredPosition = new Vector2(102f, 0f);
            float rightReserve = avoidCapsule ? 172f : 6f;
            nrt.sizeDelta = new Vector2(profileBtnW - 110f, 48f);
            UiKit.AddOutline(nameTxt, UiTheme.Hex(0x0B1A20, 0.94f), 2.0f);

            var profileBtn = profileHost.gameObject.AddComponent<Button>();
            profileBtn.targetGraphic = namePlate;
            profileBtn.transition = Selectable.Transition.None;
            profileHost.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
            profileBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                router?.OpenOverlay(OverlayKind.Settings);
            });

            // 右侧三枚双线金边奶油货币胶囊（体力点开走 CurrencySource("stamina")，避开小游戏胶囊）
            float rightX = -rightReserve;
            float chipGap = avoidCapsule ? 8f : 12f;
            string coinStr = FormatNum(pd.Coins);
            float coinW = Mathf.Clamp((avoidCapsule ? 114f : 134f) + coinStr.Length * 17f, avoidCapsule ? 178f : 206f, avoidCapsule ? 202f : 238f);
            var coinChip = BuildCurrencyChip(bar, "images/ui/icon/currency_coin.png", coinStr, coinW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "coin"), compact: avoidCapsule);
            AnchorRightCenter(coinChip, rightX);
            rightX -= coinW + chipGap;

            string lyStr = FormatNum(pd.Lingyu);
            float lyW = Mathf.Clamp((avoidCapsule ? 112f : 132f) + lyStr.Length * 17f, avoidCapsule ? 172f : 198f, avoidCapsule ? 196f : 230f);
            var lingyuChip = BuildCurrencyChip(bar, "images/ui/icon/currency_lingyu.png", lyStr, lyW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "lingyu"), compact: avoidCapsule);
            AnchorRightCenter(lingyuChip, rightX);
            rightX -= lyW + chipGap;

            string stamStr = $"{pd.Stamina}/{pd.StaminaCap}";
            float stamW = Mathf.Clamp((avoidCapsule ? 112f : 128f) + stamStr.Length * 16f, avoidCapsule ? 202f : 236f, avoidCapsule ? 228f : 264f);
            var stamChip = BuildCurrencyChip(bar, "images/ui/icon/currency_stamina.png", stamStr, stamW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "stamina"), compact: avoidCapsule);
            AnchorRightCenter(stamChip, rightX);

            return bar;
        }

        private static void AnchorRightCenter(RectTransform rt, float xFromRight)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(xFromRight, 0f);
        }

        /// <summary>
        /// 首页顶部轻量「章节通关宝箱丝带」（对标 Royal Match / 向僵尸开炮 / 弹壳特攻队）：
        /// 紧贴章名匾正下方，彻底释放底部黄金拇指区给核心「开始挑战」大焦钮！
        /// - 进行中：精巧 46px 青玉鎏金丝带（迷你宝箱 + 首领名 + 翠玉进度条 + 2/8 ›，占地比旧大黑板缩减 85%）
        /// - 全通可领（未拥有首领）：暖金微芒 + 小红点轻柔提醒
        /// - 已通关收全：自动收敛为极低调 38px「✓ 本章全通 · 查看宝箱 ›」迷你玉印，零红点零视觉抢戏
        /// </summary>
        public static RectTransform BuildChapterRewardDock(
            Transform parent,
            int chapter,
            IAppRouter router,
            float topY = 0f)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            string petId = db.GetChapterRewardPet(chapter);
            var pet = db.GetPet(petId);
            if (pet == null) return null;

            var stages = db.GetStagesOfChapter(chapter);
            int cleared = 0;
            for (int i = 0; i < stages.Count; i++) if (pd.StarsOf(stages[i].Id) > 0) cleared++;
            bool allCleared = stages.Count > 0 && cleared >= stages.Count;
            // 单一口径：红点与「可领」严格绑定 PlayerData.CanClaimChapterRewardPet，与弹窗内真实领取按钮 1:1 一致
            bool claimable = pd.CanClaimChapterRewardPet(chapter);
            bool quietDone = allCleared && !claimable;
            float ratio = stages.Count > 0 ? Mathf.Clamp01((float)cleared / stages.Count) : 0f;

            float ribbonTop = topY > 1f ? topY : (PortraitViewport.TopSafeInsetDesign + 208f);
            float ribbonW = quietDone ? 376f : 564f;
            float ribbonH = quietDone ? 50f : 58f;
            const float hitH = 66f;

            // 外层 60px 透明高容错触控热区 + 内层纤薄 48px/40px 青玉鎏金视觉玉带（既保持精致轻盈外观，又满足移动端 >=56px 触控热区标准）
            var hitHost = UiKit.CreateImage("ChapterRewardRibbon", parent, new Color(0, 0, 0, 0), raycast: true);
            var hitRt = UiKit.AnchorTop((RectTransform)hitHost.transform, ribbonTop - (hitH - ribbonH) * 0.5f, ribbonW, hitH);

            Color bgCol = quietDone
                ? UiTheme.Hex(0x0E2B2A, 0.88f)
                : (claimable ? UiTheme.Hex(0x46200A, 0.96f) : UiTheme.Hex(0x0A242E, 0.92f));
            Color rimCol = quietDone
                ? UiTheme.Hex(0x72DBB8, 0.74f)
                : (claimable ? UiTheme.Hex(0xFFE07D) : UiTheme.Hex(0xE8C87A, 0.88f));
            Color innerRimCol = quietDone
                ? new Color(0.45f, 0.92f, 0.76f, 0.24f)
                : (claimable ? new Color(1f, 0.88f, 0.48f, 0.38f) : new Color(0.32f, 0.82f, 0.72f, 0.32f));

            var ribbon = UiKit.CreatePill("RibbonVisual", hitRt, bgCol, rimCol, quietDone ? 1.8f : 2.2f, raycast: false, innerBorder: innerRimCol);
            var rt = UiKit.AnchorCenter((RectTransform)ribbon.transform, 0f, 0f, ribbonW, ribbonH);
            UiKit.AddShadow(ribbon, new Color(0.02f, 0.08f, 0.10f, 0.40f), 0f, -3f);

            var btn = hitHost.gameObject.AddComponent<Button>();
            btn.targetGraphic = hitHost;
            btn.transition = Selectable.Transition.None;
            hitHost.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
            int capturedChapter = chapter;
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                router.OpenOverlay(OverlayKind.ChapterReward, capturedChapter.ToString());
            });

            if (quietDone)
            {
                // 已通关且首领奖励已收全：收敛为极低调小玉印，绝不喧宾夺主
                var doneTxt = UiKit.CreateText("DoneTxt", rt, "✓ 本章全通 · 查看宝箱 ›", 26, UiTheme.Hex(0xCBEFE2), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)doneTxt.transform, 14, 0, 14, 0);
                return hitRt;
            }

            // 左侧迷你精绘宝箱（无圆环，暖金柔光承托，微探出丝带边缘营造 3D 浮雕层次）
            var halo = UiKit.CreateImage("ChestHalo", rt,
                claimable ? new Color(1f, 0.86f, 0.38f, 0.68f) : new Color(0.96f, 0.84f, 0.50f, 0.44f));
            halo.sprite = UiSprites.SoftRadialAura();
            var hrt = (RectTransform)halo.transform;
            hrt.anchorMin = hrt.anchorMax = new Vector2(0f, 0.5f);
            hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.anchoredPosition = new Vector2(32f, 0f);
            hrt.sizeDelta = new Vector2(86f, 86f);

            var chestImg = UiKit.CreateSpriteImage("ChestIcon", rt, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            var crt = (RectTransform)chestImg.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0f, 0.5f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.anchoredPosition = new Vector2(32f, 2f);
            crt.sizeDelta = new Vector2(64f, 64f);

            if (claimable)
            {
                var dot = UiKit.CreateImage("ChestBadge", rt, Color.white);
                dot.sprite = UiSprites.Circle(UiTheme.Hex(0xE85A4A), Color.white, 2.0f, 36);
                var drt = (RectTransform)dot.transform;
                drt.anchorMin = drt.anchorMax = new Vector2(0f, 1f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(54f, -4f);
                drt.sizeDelta = new Vector2(20f, 20f);
            }

            string shortPet = pet.Name != null && pet.Name.Length > 4 ? pet.Name.Substring(0, 4) : (pet.Name ?? "首领");
            string nameLabel = claimable ? $"可领 · {shortPet}" : $"通关宝箱 · {shortPet}";
            var nameTxt = UiKit.CreateText("DockTitle", rt, nameLabel, 26, UiTheme.Hex(0xFFF3C8), TextAnchor.MiddleLeft, false, true);
            var nrt = (RectTransform)nameTxt.transform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 0.5f);
            nrt.pivot = new Vector2(0f, 0.5f);
            nrt.anchoredPosition = new Vector2(70f, 0f);
            nrt.sizeDelta = new Vector2(272f, 40f);

            // 精致荧光翠玉进度条（加深凹槽与高对比翠玉金光填充，一眼清晰可读）
            const float barW = 104f;
            const float barH = 14f;
            var track = UiKit.CreatePill("ProgTrack", rt, UiTheme.Hex(0x05141A, 0.96f), UiTheme.Hex(0x599D94, 0.82f), 1.2f);
            var trt = (RectTransform)track.transform;
            trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(348f, 0f);
            trt.sizeDelta = new Vector2(barW, barH);
            if (ratio > 0.005f)
            {
                float fw = Mathf.Max(barH, barW * ratio);
                var fill = UiKit.CreatePill("ProgFill", trt, allCleared ? UiTheme.Hex(0xFFE07D) : UiTheme.Hex(0x4CE3B1), Color.clear, 0f);
                var frt = (RectTransform)fill.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(fw, barH);
            }

            var progTxt = UiKit.CreateText("ProgTxt", rt, $"{cleared}/{stages.Count} ›", 26, UiTheme.Hex(0xA8FBE2), TextAnchor.MiddleRight, false, true);
            var prt = (RectTransform)progTxt.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(1f, 0.5f);
            prt.pivot = new Vector2(1f, 0.5f);
            prt.anchoredPosition = new Vector2(-14f, 0f);
            prt.sizeDelta = new Vector2(92f, 40f);

            return hitRt;
        }

        /// <summary>
        /// 首页黄金拇指区「L1 绝对核心主行动钮」（对标 Royal Match / 向僵尸开炮 / 弹壳特攻队）：
        /// 释放旧版巨大宝箱黑条后，让玩家 0.3 秒视线与右手大拇指自然落于唯一呼吸高光大焦钮！
        /// </summary>
        public static RectTransform BuildHomeStartCta(
            Transform parent,
            string mainLabel,
            string subLabel,
            int staminaCost,
            bool isAdvanceChapter,
            Action onTap)
        {
            const float ctaW = 556f;
            const float ctaH = 114f;
            float ctaBottom = EffectiveBottomNavReserve + 18f;

            var host = UiKit.CreateRect("HomePrimaryCta", parent);
            UiKit.AnchorBottom(host, ctaBottom, ctaW, ctaH);

            // 底层暖金/翡翠呼吸柔光（无圆环，营造高级聚焦磁场）
            Color glowCol = isAdvanceChapter
                ? new Color(0.32f, 0.94f, 0.72f, 0.50f)
                : new Color(1.00f, 0.80f, 0.30f, 0.56f);
            var glow = UiKit.CreateImage("CtaBreathGlow", host, glowCol);
            glow.sprite = UiSprites.SoftRadialAura();
            var glowRt = UiKit.AnchorCenter((RectTransform)glow.transform, 0f, -2f, ctaW + 96f, ctaH + 52f);

            string platePath = isAdvanceChapter ? "images/ui/shop/shop_btn_jade.png" : "images/ui/shop/shop_btn_gold.png";
            var plate = UiKit.CreateSpriteImage("CtaPlate", host, platePath, preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.Stretch((RectTransform)plate.transform);
            UiKit.ApplySmartNineSlice(plate, ctaH, ctaW);
            UiKit.AddShadow(plate, new Color(0.05f, 0.03f, 0.01f, 0.52f), 0f, -7f);

            var btn = plate.gameObject.AddComponent<Button>();
            btn.targetGraphic = plate;
            btn.transition = Selectable.Transition.None;
            plate.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.95f;
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.82f);
                onTap?.Invoke();
            });

            // 左侧 3D 精绘青玉鎏金双剑徽章（略大于按钮槽边缘形成立体冲出感）
            var emblem = UiKit.CreateSpriteImage("CtaEmblem", prt, "images/ui/icon/icon_home_battle.png", preserveAspect: true);
            var ert = (RectTransform)emblem.transform;
            ert.anchorMin = ert.anchorMax = new Vector2(0f, 0.5f);
            ert.pivot = new Vector2(0.5f, 0.5f);
            ert.anchoredPosition = new Vector2(60f, 2f);
            ert.sizeDelta = new Vector2(88f, 88f);
            UiKit.AddShadow(emblem, new Color(0.18f, 0.08f, 0.02f, 0.45f), 0f, -3f);

            // 中部主标 + 关名副标（拉开清晰呼吸间距，一眼锁定核心关卡目标）
            float textRightPad = staminaCost > 0 ? 128f : 36f;
            float textLeftPad = 106f;
            float textW = ctaW - textLeftPad - textRightPad;
            Color outlineCol = isAdvanceChapter ? UiTheme.Hex(0x08342A, 0.96f) : UiTheme.Hex(0x4E1F05, 0.96f);

            bool hasSub = !string.IsNullOrEmpty(subLabel);
            var title = UiKit.CreateText("CtaTitle", prt, mainLabel, hasSub ? 42 : 44, UiTheme.Hex(0xFFFDF5), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            var trt = (RectTransform)title.transform;
            trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(textLeftPad, hasSub ? 19f : 2f);
            trt.sizeDelta = new Vector2(textW, 54f);
            UiKit.AddOutline(title, outlineCol, 2.8f);
            UiKit.AddShadow(title, new Color(0f, 0f, 0f, 0.40f), 0f, -2f);

            if (hasSub)
            {
                var sub = UiKit.CreateText("CtaSub", prt, subLabel, 26,
                    isAdvanceChapter ? UiTheme.Hex(0xDCFFF2) : UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, false, true);
                var srt = (RectTransform)sub.transform;
                srt.anchorMin = srt.anchorMax = new Vector2(0f, 0.5f);
                srt.pivot = new Vector2(0f, 0.5f);
                srt.anchoredPosition = new Vector2(textLeftPad, -26f);
                srt.sizeDelta = new Vector2(textW, 36f);
                UiKit.AddOutline(sub, outlineCol, 1.9f);
            }

            // 右侧高对比鎏金体力消费胶囊（仅需消耗体力时展示）
            if (staminaCost > 0)
            {
                var costPill = UiKit.CreatePill("CostPill", prt, UiTheme.Hex(0x3B1805, 0.86f), UiTheme.Hex(0xFFE79E, 0.94f), 2.0f);
                var cprt = (RectTransform)costPill.transform;
                cprt.anchorMin = cprt.anchorMax = new Vector2(1f, 0.5f);
                cprt.pivot = new Vector2(1f, 0.5f);
                cprt.anchoredPosition = new Vector2(-22f, 0f);
                cprt.sizeDelta = new Vector2(98f, 52f);

                var stIc = UiKit.CreateSpriteImage("StIc", cprt, "images/ui/icon/currency_stamina.png", preserveAspect: true);
                var sirt = (RectTransform)stIc.transform;
                sirt.anchorMin = sirt.anchorMax = new Vector2(0f, 0.5f);
                sirt.pivot = new Vector2(0f, 0.5f);
                sirt.anchoredPosition = new Vector2(10f, 0f);
                sirt.sizeDelta = new Vector2(34f, 34f);

                var stTxt = UiKit.CreateText("StVal", cprt, staminaCost.ToString(), 26, UiTheme.Hex(0xFFF5CC), TextAnchor.MiddleCenter, false, true);
                var svrt = (RectTransform)stTxt.transform;
                svrt.anchorMin = svrt.anchorMax = new Vector2(1f, 0.5f);
                svrt.pivot = new Vector2(1f, 0.5f);
                svrt.anchoredPosition = new Vector2(-8f, 0f);
                svrt.sizeDelta = new Vector2(44f, 38f);
                UiKit.AddOutline(stTxt, UiTheme.Hex(0x220D02, 0.94f), 1.6f);
            }

            var pulse = host.gameObject.AddComponent<HomeCtaPulseAnim>();
            pulse.Target = host;
            pulse.Glow = glowRt;
            return host;
        }

        private sealed class HomeCtaPulseAnim : MonoBehaviour
        {
            public RectTransform Target;
            public RectTransform Glow;
            private float _t;
            private void Update()
            {
                _t += Time.unscaledDeltaTime * 2.4f;
                float s = 1f + Mathf.Sin(_t) * 0.016f;
                if (Target != null) Target.localScale = new Vector3(s, s, 1f);
                if (Glow != null)
                {
                    float gs = 1f + Mathf.Sin(_t) * 0.055f;
                    Glow.localScale = new Vector3(gs, gs, 1f);
                }
            }
        }

        private static bool IsRankSeen() => PlatformService.GetStorageSync(Backend.CloudConfig.RankEntrySeenKey) == "1";

        public static void MarkRankSeen()
        {
            PlatformService.SetStorageSync(Backend.CloudConfig.RankEntrySeenKey, "1");
        }

        private static (
            List<(string key, string label, string icon, bool badge, Action onTap)> leftItems,
            List<(string key, string label, string icon, bool badge, Action onTap)> rightItems)
            BuildHomeWingSpecs(IAppRouter router)
        {
            var pd = PlayerData.Instance;
            bool rankBadge = !IsRankSeen() || pd.CountAllClaimableRankMilestones() > 0;
            bool shopBadge = Gameplay.ShopLiveOpsService.HasShopBadge(pd);
            string plat = PlatformService.BackendPlatformCode;

            // 左翼（成长与日常 · 3~4 枚，全渠道均衡不挤底）
            var left = new List<(string key, string label, string icon, bool badge, Action onTap)>
            {
                ("rank", "排行", "images/ui/icon/rail_rank.png", rankBadge, () => { MarkRankSeen(); router?.OpenOverlay(OverlayKind.Rank); }),
                ("checkin", "签到", "images/ui/icon/rail_checkin.png", pd.CanCheckinToday, () => router?.OpenOverlay(OverlayKind.Checkin)),
                ("daily", "日常", "images/ui/icon/rail_daily.png", pd.HasClaimableDailyQuest(), () => router?.OpenOverlay(OverlayKind.DailyQuest)),
            };
            if (pd.ShouldShowCatchupHomeEntry)
            {
                left.Add(("catchup", "加速", "images/ui/icon/rail_catchup.png", pd.HasCatchupBadge,
                    () => router?.OpenOverlay(OverlayKind.CatchupHub)));
            }

            // 右翼（商业焦点、限时活动与渠道原生生态 · 3~4 枚，安全避让胶囊且左右双翼对称平衡）
            var right = new List<(string key, string label, string icon, bool badge, Action onTap)>
            {
                ("shop", "商店", "images/ui/icon/nav_shop.png", shopBadge, () => router?.OpenShop("deals")),
            };
            var activeOffer = Gameplay.ShopLiveOpsService.ResolveHomeActiveOffer(pd, Gameplay.ShopLiveOpsService.NowMs());
            if (activeOffer.kind != Gameplay.LiveOfferKind.None)
            {
                string capArg = activeOffer.modalArg;
                right.Add(("live_offer", activeOffer.railLabel, "images/ui/icon/rail_offer.png", true,
                    () => router?.OpenOverlay(OverlayKind.LiveOffer, capArg)));
            }
            if (plat == "dy" || plat == "ks")
            {
                // 抖音/快手绝不展示微信游戏圈，右翼原地置换为官方审核强推的「侧边栏」+「桌面」双入口
                if (PlatformService.IsSidebarSupported() || PlatformService.IsDevtools)
                {
                    right.Add(("sidebar", "侧边栏", "images/ui/icon/home_sidebar.png", !pd.SidebarRewardClaimedToday,
                        () => router?.OpenOverlay(OverlayKind.Sidebar)));
                }
                if ((PlatformService.IsDesktopShortcutAvailable() || PlatformService.IsDevtools) && !PlatformService.IsDesktopShortcutAdded())
                {
                    right.Add(("desktop", "桌面", "images/ui/icon/home_desktop.png", !pd.DesktopShortcutRewardClaimed,
                        () => router?.OpenOverlay(OverlayKind.DesktopShortcut)));
                }
            }
            else if (plat == "wx" || plat == "anon" || Application.isEditor || PlatformService.IsDevtools)
            {
                bool clubBadge = Gameplay.GameClubService.HasBadge(pd.Raw, DailyReset.LocalDateKey());
                right.Add(("gameclub", "游戏圈", "images/ui/icon/rail_event.png", clubBadge, () => router?.OpenOverlay(OverlayKind.GameClub)));
            }
            return (left, right);
        }

        public static Vector2 ResolveLeftRailTargetTopLeft(string key, float topY)
        {
            var (left, right) = BuildHomeWingSpecs(null);
            const float step = 166f;
            const float slotH = 158f;
            for (int i = 0; i < left.Count; i++)
            {
                if (left[i].key == key)
                    return new Vector2(14f + 72f, topY + i * step + slotH * 0.5f);
            }
            for (int i = 0; i < right.Count; i++)
            {
                if (right[i].key == key)
                    return new Vector2(PortraitViewport.DesignW - 14f - 72f, topY + i * step + slotH * 0.5f);
            }
            return new Vector2(14f + 72f, topY + slotH * 0.5f);
        }

        /// <summary>
        /// 首页左右双翼「无框 3D 精雕大图标」挂件栏（对标 Royal Match / 向僵尸开炮 / 寻道大千）：
        /// 116px 自由悬浮手绘 3D 大图标 + 柔和自然背影 + 26px 青绿墨金大字丝带铭牌！
        /// </summary>
        public static RectTransform BuildHomeLeftRail(Transform parent, float topY, IAppRouter router)
        {
            var (leftItems, rightItems) = BuildHomeWingSpecs(router);

            var leftWing = UiKit.CreateRect("HomeLeftWing", parent);
            UiKit.AnchorTopLeft(leftWing, 12f, topY, 148f, 980f);
            MountFloatingWingColumn(leftWing, leftItems, isRightWing: false);

            var rightWing = UiKit.CreateRect("HomeRightWing", parent);
            UiKit.AnchorTopRight(rightWing, 12f, topY, 148f, 980f);
            MountFloatingWingColumn(rightWing, rightItems, isRightWing: true);

            if (PlatformService.IsGmAllowed)
            {
                float gmTop = PortraitViewport.TopSafeInsetDesign + 114f;
                var gmBtn = UiKit.CreateButton("GmEntry", parent, "GM", new Color(0.08f, 0.17f, 0.21f, 0.86f), UiTheme.Hex(0xF6DC94), 26,
                    () => router.OpenOverlay(OverlayKind.Gm), cornerRadius: 16);
                UiKit.AnchorTopLeft((RectTransform)gmBtn.transform, 18f, gmTop, 82f, 48f);
            }

            return leftWing;
        }

        private static void MountFloatingWingColumn(
            RectTransform wingRt,
            List<(string key, string label, string icon, bool badge, Action onTap)> items,
            bool isRightWing)
        {
            const float slotW = 148f;
            float iconSz = items.Count >= 5 ? 108f : 116f;
            float slotH = iconSz + 42f;
            float step = items.Count >= 5 ? 156f : 166f;

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool isLiveOffer = it.key == "live_offer";

                // 透明高命中热区（无深黑方框，图标自由呼吸悬浮于山水画两侧！）
                var slotHit = UiKit.CreateImage($"Rail_{it.label}", wingRt, new Color(0, 0, 0, 0), raycast: true);
                var srt = UiKit.AnchorTopLeft((RectTransform)slotHit.transform, 0f, i * step, slotW, slotH);

                var btn = slotHit.gameObject.AddComponent<Button>();
                btn.targetGraphic = slotHit;
                btn.transition = Selectable.Transition.None;
                slotHit.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.90f;
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    it.onTap();
                });

                // 底层极柔和环境对比柔影（无边界无方框，确保亮云/深林背景上图标都自带立体浮空感）
                var backing = UiKit.CreateImage("Aura", srt,
                    isLiveOffer ? new Color(1.00f, 0.76f, 0.28f, 0.52f) : new Color(0.03f, 0.11f, 0.15f, 0.44f));
                backing.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorTop((RectTransform)backing.transform, -10f, iconSz + 28f, iconSz + 28f);

                // 104px 无框精雕 3D 大图标（严格顶对齐 0..104px，与底部丝带铭牌零重叠！）
                var ic = UiKit.CreateSpriteImage("Icon", srt, it.icon, preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 0f, iconSz, iconSz);
                UiKit.AddShadow(ic, new Color(0.02f, 0.07f, 0.09f, 0.52f), 0f, -4f);

                // 底部铭牌：统一升级为青绿墨金丝带胶囊（解决亮云/深松背景上裸字对比割裂感，与限时活动红金胶囊统一视觉体系）
                var offerInfo = isLiveOffer
                    ? Gameplay.ShopLiveOpsService.ResolveHomeActiveOffer(PlayerData.Instance, Gameplay.ShopLiveOpsService.NowMs())
                    : default;
                bool hasLiveTimer = isLiveOffer && offerInfo.remainingMs > 0;

                if (hasLiveTimer)
                {
                    var lblPill = UiKit.CreatePill("LblBg", srt, UiTheme.Hex(0x460D17, 0.94f), UiTheme.Gold, 1.8f);
                    var lprt = UiKit.AnchorBottom((RectTransform)lblPill.transform, 2f, 144f, 36f);
                    var lbl = UiKit.CreateText("Label", lprt, it.label, 26, UiTheme.Hex(0xFFEC9E), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)lbl.transform, 4, 1, 4, 1);
                    var capKind = offerInfo.kind;
                    var pdRef = PlayerData.Instance;
                    UiKit.AttachCountdown(lbl, () => capKind == Gameplay.LiveOfferKind.MilestoneVault
                        ? Gameplay.ShopLiveOpsService.VaultOfferRemainingMs(pdRef, Gameplay.ShopLiveOpsService.NowMs(), startIfPending: false)
                        : Gameplay.ShopLiveOpsService.NewbieOfferRemainingMs(pdRef, Gameplay.ShopLiveOpsService.NowMs()),
                        endText: it.label);
                }
                else
                {
                    float pillW = Mathf.Clamp(it.label.Length * 28f + 40f, 100f, 138f);
                    var lblPill = UiKit.CreatePill("LblBg", srt, UiTheme.Hex(0x0B1F28, 0.88f), UiTheme.Hex(0xDFC17C, 0.80f), 1.6f);
                    var lprt = UiKit.AnchorBottom((RectTransform)lblPill.transform, 2f, pillW, 36f);
                    UiKit.AddShadow(lblPill, new Color(0f, 0f, 0f, 0.34f), 0f, -2f);
                    var lbl = UiKit.CreateText("Label", lprt, it.label, 26, UiTheme.Hex(0xFFF8E6), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)lbl.transform, 4, 1, 4, 1);
                }

                if (it.badge)
                {
                    var dot = UiKit.CreateImage("Badge", srt, Color.white);
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xEC4F42), Color.white, 2.4f, 40);
                    var drt = (RectTransform)dot.transform;
                    drt.anchorMin = drt.anchorMax = new Vector2(1f, 1f);
                    drt.pivot = new Vector2(0.5f, 0.5f);
                    drt.anchoredPosition = new Vector2(isRightWing ? -10f : -12f, -8f);
                    drt.sizeDelta = new Vector2(22f, 22f);
                }
            }
        }

        private static List<(BottomTab tab, string label, string icon, bool highlight, Action onTap)> BuildBottomNavSlotSpecs(BottomTab active, IAppRouter router)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var slots = new List<(BottomTab tab, string label, string icon, bool highlight, Action onTap)>
            {
                (BottomTab.Codex, "灵宠", "images/ui/icon/nav_pet.png", false,
                    () => { if (active != BottomTab.Codex) router?.OpenCodex(); }),
                (BottomTab.Gacha, "召唤", "images/ui/icon/action_recruit.png", pd.Lingyu >= db.Root.Economy.Gacha.SingleCost,
                    () => { if (active != BottomTab.Gacha) router?.OpenGacha(); }),
                (BottomTab.Home, "主线", "images/ui/icon/nav_home.png", false,
                    () => { if (active != BottomTab.Home) router?.OpenHome(); }),
            };

            if (pd.IsFeatureUnlocked("realm"))
            {
                slots.Add((BottomTab.Realm, "秘境", "images/ui/icon/nav_realm.png", pd.RealmRunsLeft > 0,
                    () => { if (active != BottomTab.Realm) router?.OpenSecretRealm(); }));
            }
            if (pd.IsFeatureUnlocked("tower"))
            {
                slots.Add((BottomTab.Tower, "通天塔", "images/ui/icon/rail_tower.png", false,
                    () => { if (active != BottomTab.Tower) router?.OpenTower(); }));
            }
            return slots;
        }

        public static (float centerX, float bottomY) ResolveBottomNavTarget(string featureId)
        {
            BottomTab targetTab = featureId == "tower" ? BottomTab.Tower : BottomTab.Realm;
            var slots = BuildBottomNavSlotSpecs(BottomTab.Home, null);
            float slotW = PortraitViewport.DesignW / Mathf.Max(1, slots.Count);
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].tab == targetTab)
                {
                    float cx = -PortraitViewport.DesignW * 0.5f + (i + 0.5f) * slotW;
                    return (cx, 128f + PortraitViewport.BottomSafeInsetDesign);
                }
            }
            return (0f, 128f + PortraitViewport.BottomSafeInsetDesign);
        }

        /// <summary>
        /// 底部云形奶油导航栏（1:1 复刻 BottomNav.ts）：
        /// - 仅在主线 / 秘境 / 通天塔显示（灵宠与召唤走左上角返回钮）
        /// - 选中图标 196px 上浮 26px 配软金环光晕，普通 155px
        /// - 动态宽度奶油标签胶囊，无红点（可抽/秘境有余次仅将标签字染暖金 #B5701F）
        /// </summary>
        public static RectTransform BuildBottomNav(Transform parent, BottomTab active, IAppRouter router)
        {
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            var container = UiKit.CreateRect("BottomNavRoot", parent);
            UiKit.AnchorBottom(container, 0f, 1080f, BottomNavReserve + botSafe);

            var navBg = UiKit.CreateSpriteImage("NavCloudBar", container, "images/ui/bar/nav_bottom.png", preserveAspect: false);
            UiKit.AnchorBottom((RectTransform)navBg.transform, 0f, 1080f, 258f + botSafe);

            var slots = BuildBottomNavSlotSpecs(active, router);

            float slotW = 1080f / slots.Count;
            for (int i = 0; i < slots.Count; i++)
            {
                var s = slots[i];
                bool isActive = s.tab == active;
                float cx = -540f + (i + 0.5f) * slotW;
                // 严格分区（零跨容器压字）：图标居上，青玉胶囊标签居下（28px 护眼大字）
                float iconSize = isActive ? 156f : 130f;

                var btnGo = new GameObject($"Tab_{s.label}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(PressScaleFeedback));
                btnGo.transform.SetParent(container, false);
                var hitImg = btnGo.GetComponent<Image>();
                hitImg.color = new Color(0, 0, 0, 0);
                hitImg.raycastTarget = true;
                float tabBottom = Mathf.Max(8f, botSafe + 4f);
                var rt = UiKit.AnchorBottom((RectTransform)btnGo.transform, tabBottom, Mathf.Min(slotW - 6f, 214f), 252f, cx);

                var btn = btnGo.GetComponent<Button>();
                btn.targetGraphic = hitImg;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlayUiTab();
                    s.onTap();
                });

                float iconCenterFromBottom = isActive ? 162f : 146f;
                if (isActive)
                {
                    var halo = UiKit.CreateImage("ActiveHalo", rt, new Color(0.45f, 0.94f, 0.82f, 0.82f));
                    halo.sprite = UiSprites.SoftGoldHalo();
                    UiKit.AnchorBottom((RectTransform)halo.transform, iconCenterFromBottom - 104f, 208f, 208f);
                }

                var icon = UiKit.CreateSpriteImage("Icon", rt, s.icon, preserveAspect: true);
                UiKit.AnchorBottom((RectTransform)icon.transform, iconCenterFromBottom - iconSize * 0.5f, iconSize, iconSize);

                float pillW = Mathf.Max(118f, s.label.Length * 32f + 44f);
                Color pillFill = isActive ? UiTheme.Hex(0x1B584E, 0.98f) : UiTheme.Hex(0x11242C, 0.95f);
                Color pillBorder = isActive ? UiTheme.Hex(0xF0D284) : UiTheme.Hex(0x9C865A, 0.85f);
                var pill = UiKit.CreatePill("LabelPill", rt, pillFill, pillBorder, isActive ? 2.6f : 2.0f);
                float pillBottom = 12f;
                var prt = UiKit.AnchorBottom((RectTransform)pill.transform, pillBottom, pillW, 48f);
                var lbl = UiKit.CreateText("Label", prt, s.label, 28, (isActive || s.highlight) ? UiTheme.NavTextActive : UiTheme.NavText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform, 8, 2, 8, 2);
            }

            return container;
        }

        public static string FormatNum(int n)
        {
            if (n >= 100000) return $"{n / 10000.0:0.0}万";
            return n.ToString();
        }
    }

    /// <summary>
    /// 微信原生用户信息授权按钮绑定器（1:1 对齐 minigame-save-liveops §10.2）：
    /// - 结合 WxPrivacyGate 统一隐私门，弹窗动画稳定 0.12s 后自动预铺物理像素透明原生按钮；
    /// - 内置 OverlayWatcher：每帧检测上层遮挡弹窗（OverlayLayer），一旦有更上层弹窗覆盖立即 Hide()，退回顶层再 Show()，彻底防穿透；
    /// - 对象销毁或失活时立即释放原生层。
    /// </summary>
    public sealed class WxProfileButtonBinder : MonoBehaviour
    {
        private RectTransform _target;
        private Action<HostProfileData> _onAuth;
        private INativeOverlayHandle _handle;
        private bool _bound;
        private Transform _overlayAncestor;

        public void Bind(RectTransform target, Action<HostProfileData> onAuthorized)
        {
            _target = target;
            _onAuth = onAuthorized;
        }

        private void Start()
        {
            _overlayAncestor = FindDirectChildOfOverlayLayer(_target != null ? _target : transform);
            StartCoroutine(ArmWhenReadyRoutine());
        }

        private System.Collections.IEnumerator ArmWhenReadyRoutine()
        {
            // 等弹窗位置稳定 >= 0.12s（对齐 minigame-save-liveops §10.2）
            yield return new WaitForSecondsRealtime(0.14f);
            if (this == null || _target == null || _bound) yield break;

            if (!WxPrivacyGate.PrivacyAgreed)
            {
                bool checkedDone = false;
                WxPrivacyGate.EnsurePrivacy(this, interactive: false, _ => checkedDone = true);
                float w = 0f;
                while (!checkedDone && w < 2.5f)
                {
                    w += Time.unscaledDeltaTime;
                    yield return null;
                }
            }

            if (this == null || _target == null || _bound) yield break;
            if (WxPrivacyGate.PrivacyAgreed)
            {
                CreateNativeOverlay();
            }
            else
            {
                // 启动时拒绝了隐私指引时的单次点击兜底：点击 Unity 按钮借手势拉起隐私弹窗，同意后自动预铺原生按钮
                var btn = _target.GetComponent<Button>() ?? _target.gameObject.AddComponent<Button>();
                btn.onClick.AddListener(OnPrivacyFallbackTap);
            }
        }

        private void OnPrivacyFallbackTap()
        {
            if (_bound || this == null) return;
            WxPrivacyGate.EnsurePrivacy(this, interactive: true, agreed =>
            {
                if (!agreed || this == null || _bound) return;
                CreateNativeOverlay();
                UiKit.ShowToast("隐私授权完成，请再轻点一次确认头像昵称");
            });
        }

        private void CreateNativeOverlay()
        {
            if (_bound || _target == null) return;
            _bound = true;
            var corners = new Vector3[4];
            _target.GetWorldCorners(corners);
            var canvas = _target.GetComponentInParent<Canvas>();
            var cam = canvas != null ? canvas.worldCamera : null;
            Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            float x = Mathf.Min(bl.x, tr.x);
            float y = Mathf.Min(bl.y, tr.y);
            float w = Mathf.Abs(tr.x - bl.x);
            float h = Mathf.Abs(tr.y - bl.y);
            if (w >= 4f && h >= 4f)
            {
                _handle = PlatformService.BindUserInfoButton(x, y, w, h, prof =>
                {
                    Release();
                    _onAuth?.Invoke(prof);
                });
                UpdateOverlayVisibility();
            }
        }

        private void Update()
        {
            if (_handle == null) return;
            UpdateOverlayVisibility();
        }

        private void UpdateOverlayVisibility()
        {
            if (_handle == null) return;
            bool shouldShow = _target != null && _target.gameObject.activeInHierarchy && !IsCoveredByHigherOverlay();
            _handle.SetVisible(shouldShow);
        }

        private bool IsCoveredByHigherOverlay()
        {
            var overlayLayer = PortraitViewport.OverlayLayer;
            if (overlayLayer == null) return false;
            int childCount = overlayLayer.childCount;
            if (_overlayAncestor == null)
            {
                // 位于 SceneLayer（如首页顶栏）：只要 OverlayLayer 有任何活跃弹窗立即隐藏原生按钮防穿透
                for (int i = 0; i < childCount; i++)
                {
                    var ch = overlayLayer.GetChild(i);
                    if (ch != null && ch.gameObject.activeInHierarchy && ch.name != "ToastHost")
                        return true;
                }
                return false;
            }
            int myIdx = _overlayAncestor.GetSiblingIndex();
            for (int i = myIdx + 1; i < childCount; i++)
            {
                var ch = overlayLayer.GetChild(i);
                if (ch != null && ch.gameObject.activeInHierarchy && ch.name != "ToastHost")
                    return true;
            }
            return false;
        }

        private static Transform FindDirectChildOfOverlayLayer(Transform t)
        {
            var overlayLayer = PortraitViewport.OverlayLayer;
            if (overlayLayer == null || t == null) return null;
            Transform cur = t;
            while (cur != null && cur.parent != null)
            {
                if (cur.parent == overlayLayer) return cur;
                cur = cur.parent;
            }
            return null;
        }

        private void OnDisable() => Release();
        private void OnDestroy() => Release();

        private void Release()
        {
            if (_handle == null) return;
            try { _handle.Dispose(); } catch { /* ignore */ }
            _handle = null;
        }
    }
}
