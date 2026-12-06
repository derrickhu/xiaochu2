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
            bool showPlus = true)
        {
            const float h = 64f;
            var chipImg = UiKit.CreatePill(
                "CurrencyChip",
                parent,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold,
                2.5f,
                raycast: onTap != null,
                innerBorder: new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.42f));

            var rt = (RectTransform)chipImg.transform;
            rt.sizeDelta = new Vector2(width, h);

            var icon = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
            var irt = (RectTransform)icon.transform;
            irt.anchorMin = irt.anchorMax = new Vector2(0f, 0.5f);
            irt.pivot = new Vector2(0f, 0.5f);
            irt.anchoredPosition = new Vector2(10f, 0f);
            irt.sizeDelta = new Vector2(46f, 46f);

            float rightPad = showPlus ? 48f : 14f;
            var txt = UiKit.CreateText("Value", rt, valueText, 25, UiTheme.TextInverse, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 56f, 2f, rightPad, 2f);

            if (showPlus)
            {
                var plus = UiKit.CreateImage("Plus", rt, Color.white);
                plus.sprite = UiSprites.CurrencyPlusBadge();
                var prt = (RectTransform)plus.transform;
                prt.anchorMin = prt.anchorMax = new Vector2(1f, 0.5f);
                prt.pivot = new Vector2(1f, 0.5f);
                prt.anchoredPosition = new Vector2(-8f, 0f);
                prt.sizeDelta = new Vector2(36f, 36f);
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
            float profileBtnW = avoidCapsule ? 234f : 282f;
            var profileHost = UiKit.CreateImage("AvatarProfileBtn", bar, new Color(0, 0, 0, 0), raycast: true);
            var phRt = (RectTransform)profileHost.transform;
            phRt.anchorMin = phRt.anchorMax = new Vector2(0f, 0.5f);
            phRt.pivot = new Vector2(0f, 0.5f);
            phRt.anchoredPosition = new Vector2(2f, 0f);
            phRt.sizeDelta = new Vector2(profileBtnW, 92f);

            // 昵称底托柔和暗青胶囊（与左侧头像无缝衔接，一眼识别可点击展开个人中心）
            var namePlate = UiKit.CreatePill("NamePlate", phRt,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.72f),
                new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.58f),
                1.6f);
            var nprt = (RectTransform)namePlate.transform;
            nprt.anchorMin = nprt.anchorMax = new Vector2(0f, 0.5f);
            nprt.pivot = new Vector2(0f, 0.5f);
            nprt.anchoredPosition = new Vector2(54f, 0f);
            nprt.sizeDelta = new Vector2(profileBtnW - 58f, 54f);

            var ring = UiKit.CreateImage("AvatarRing", phRt, Color.white);
            ring.sprite = UiSprites.AvatarGoldRing();
            var ringRt = (RectTransform)ring.transform;
            ringRt.anchorMin = ringRt.anchorMax = new Vector2(0f, 0.5f);
            ringRt.pivot = new Vector2(0f, 0.5f);
            ringRt.anchoredPosition = new Vector2(4f, 0f);
            ringRt.sizeDelta = new Vector2(88f, 88f);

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
            if (avoidCapsule && dispName.Length > 5) dispName = dispName.Substring(0, 5) + "…";
            var nameTxt = UiKit.CreateText("Nickname", phRt, dispName, avoidCapsule ? 24 : 26, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleLeft, false, true);
            nameTxt.font = UiTheme.NicknameFont;
            nameTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            var nrt = (RectTransform)nameTxt.transform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 0.5f);
            nrt.pivot = new Vector2(0f, 0.5f);
            nrt.anchoredPosition = new Vector2(102f, 0f);
            float rightReserve = avoidCapsule ? 172f : 8f;
            nrt.sizeDelta = new Vector2(profileBtnW - 114f, 46f);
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
            float coinW = Mathf.Clamp((avoidCapsule ? 108f : 128f) + coinStr.Length * 16f, avoidCapsule ? 168f : 198f, avoidCapsule ? 196f : 232f);
            var coinChip = BuildCurrencyChip(bar, "images/ui/icon/currency_coin.png", coinStr, coinW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "coin"));
            AnchorRightCenter(coinChip, rightX);
            rightX -= coinW + chipGap;

            string lyStr = FormatNum(pd.Lingyu);
            float lyW = Mathf.Clamp((avoidCapsule ? 108f : 128f) + lyStr.Length * 16f, avoidCapsule ? 164f : 192f, avoidCapsule ? 190f : 224f);
            var lingyuChip = BuildCurrencyChip(bar, "images/ui/icon/currency_lingyu.png", lyStr, lyW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "lingyu"));
            AnchorRightCenter(lingyuChip, rightX);
            rightX -= lyW + chipGap;

            string stamStr = $"{pd.Stamina}/{pd.StaminaCap}";
            float stamW = Mathf.Clamp((avoidCapsule ? 106f : 122f) + stamStr.Length * 15f, avoidCapsule ? 194f : 228f, avoidCapsule ? 224f : 260f);
            var stamChip = BuildCurrencyChip(bar, "images/ui/icon/currency_stamina.png", stamStr, stamW,
                () => router.OpenOverlay(OverlayKind.CurrencySource, "stamina"));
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
        /// <summary>
        /// 首页黄金拇指区「章节通关宝箱浮空舱」（Style A 青玉鎏金）：
        /// 紧贴底栏上方单手可触，点击弹出「章节通关宝箱」总览弹窗（展示宝箱内全部奖励与已获得状态，不再直接生硬跳宠物详情）。
        /// 左：鎏金宝箱徽章；中：章名进度条 + 灵宠大奖与三件核心资源预览；右：鎏金/翠玉「查看宝箱 › / ✓ 已获得 ›」主钮。
        /// </summary>
        public static RectTransform BuildChapterRewardDock(
            Transform parent,
            int chapter,
            IAppRouter router)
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
            bool owned = pd.IsOwned(pet.Id);
            float ratio = stages.Count > 0 ? Mathf.Clamp01((float)cleared / stages.Count) : 0f;

            const float dockW = 1012f;
            const float dockH = 132f;
            float dockBottom = EffectiveBottomNavReserve + 8f;

            var dock = UiKit.CreateRoundedPanel(
                "ChapterRewardDock",
                parent,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.94f),
                allCleared ? UiTheme.JadeAccent : UiTheme.ChampagneGold,
                26,
                3.0f,
                raycast: true);
            var rt = UiKit.AnchorBottom((RectTransform)dock.transform, dockBottom, dockW, dockH);
            UiKit.AddShadow(dock, new Color(0.02f, 0.08f, 0.10f, 0.45f), 0f, -6f);

            // 内描青玉细丝边
            var innerRim = UiKit.CreateRoundedPanel("InnerRim", rt, Color.clear, new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.36f), 21, 1.5f);
            UiKit.Stretch((RectTransform)innerRim.transform, 5, 5, 5, 5);

            var btn = dock.gameObject.AddComponent<Button>();
            btn.targetGraphic = dock;
            btn.transition = Selectable.Transition.None;
            dock.gameObject.AddComponent<PressScaleFeedback>();
            int capturedChapter = chapter;
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                router.OpenOverlay(OverlayKind.ChapterReward, capturedChapter.ToString());
            });

            // 1. 左侧：鎏金章节宝箱徽章（98×98 圆环 + 光晕 + 宝箱图标 + 底部状态角标）
            var halo = UiKit.CreateImage("ChestHalo", rt,
                allCleared ? new Color(0.35f, 0.90f, 0.72f, 0.50f) : new Color(0.95f, 0.82f, 0.48f, 0.56f));
            halo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorTopLeft((RectTransform)halo.transform, 4f, 4f, 122f, 122f);

            var ring = UiKit.CreateImage("ChestRing", rt, Color.white);
            ring.sprite = UiSprites.Circle(
                allCleared ? UiTheme.Hex(0x133830, 0.95f) : UiTheme.Hex(0x1C2E34, 0.95f),
                allCleared ? UiTheme.JadeAccent : UiTheme.ChampagneGold,
                3.2f, 112);
            var ringRt = UiKit.AnchorTopLeft((RectTransform)ring.transform, 16f, 12f, 98f, 98f);

            var chestImg = UiKit.CreateSpriteImage("ChestIcon", ringRt, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)chestImg.transform, 10, 10, 10, 10);

            var chestTag = UiKit.CreatePill("ChestTag", rt,
                allCleared ? UiTheme.Hex(0x1B6D57, 0.98f) : UiTheme.Hex(0x143832, 0.96f),
                allCleared ? UiTheme.Hex(0x98F2D6) : UiTheme.ChampagneGold,
                1.8f);
            var ctrt = UiKit.AnchorTopLeft((RectTransform)chestTag.transform, 25f, 96f, 80f, 26f);
            var ctTxt = UiKit.CreateText("T", ctrt, allCleared ? "✓已领" : "宝箱", 17,
                allCleared ? UiTheme.Hex(0xFFFDF5) : UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)ctTxt.transform);

            // 2. 中部：标题行 + 翠玉进度条 + 灵宠与三枚核心资源预览
            string headText = allCleared
                ? $"第{chapter}章通关宝箱 · 奖励已收全"
                : (owned ? $"第{chapter}章通关宝箱 · {pet.Name}(已有)" : $"第{chapter}章通关宝箱 · {pet.Name}");
            var title = UiKit.CreateText("DockTitle", rt, headText, 25, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)title.transform, 130f, 12f, 504f, 34f);

            var progPill = UiKit.CreatePill("ProgPill", rt, UiTheme.Hex(0x091A20, 0.94f), new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.72f), 1.6f);
            var pprt = UiKit.AnchorTopLeft((RectTransform)progPill.transform, 650f, 14f, 96f, 32f);
            var progTxt = UiKit.CreateText("ProgTxt", pprt, $"{cleared}/{stages.Count}", 21, UiTheme.Hex(0x8EF2D6), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)progTxt.transform);

            // 翠玉进度条
            const float barW = 616f;
            const float barH = 12f;
            var track = UiKit.CreatePill("ProgTrack", rt, UiTheme.Hex(0x071318, 0.95f), UiTheme.Hex(0x3D6A68, 0.75f), 1.2f);
            var trt = UiKit.AnchorTopLeft((RectTransform)track.transform, 130f, 54f, barW, barH);
            if (ratio > 0.005f)
            {
                float fw = Mathf.Max(barH, barW * ratio);
                var fill = UiKit.CreatePill("ProgFill", trt, allCleared ? UiTheme.ChampagneGold : UiTheme.Hex(0x3EC498), Color.clear, 0f);
                var frt = (RectTransform)fill.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(fw, barH);
            }

            // 宝箱内 4 项预览徽记（首领灵宠 + 灵玉 + 灵宠币 + 经验）
            float tx = 130f;
            var petChipRing = UiKit.CreateImage("TokPetRing", rt, Color.white);
            petChipRing.sprite = UiSprites.Circle(UiTheme.Hex(0x0F262E), UiTheme.ChampagneGold, 1.8f, 48);
            var pcrRt = UiKit.AnchorTopLeft((RectTransform)petChipRing.transform, tx, 78f, 38f, 38f);
            var petChipMask = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
            petChipMask.transform.SetParent(pcrRt, false);
            petChipMask.GetComponent<Image>().sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 48);
            petChipMask.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.Stretch((RectTransform)petChipMask.transform, 3, 3, 3, 3);
            var petMini = UiKit.CreateSpriteImage("PetMini", petChipMask.transform, AssetLoader.PetAvatarPath(pet.Id, 1, pd.EquippedSkinOf(pet.Id)), preserveAspect: true);
            UiKit.Stretch((RectTransform)petMini.transform);

            string shortPet = pet.Name != null && pet.Name.Length > 4 ? pet.Name.Substring(0, 4) : (pet.Name ?? "灵宠");
            var petLbl = UiKit.CreateText("TokPetLbl", rt, shortPet, 21, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            float petLw = shortPet.Length * 22f + 12f;
            UiKit.AnchorTopLeft((RectTransform)petLbl.transform, tx + 43f, 80f, petLw, 34f);
            tx += 43f + petLw + 16f;

            var rewardTokens = new (string icon, string label)[]
            {
                ("images/ui/icon/currency_lingyu.png", "灵玉"),
                ("images/ui/icon/currency_coin.png", "灵宠币"),
                ("images/ui/icon/currency_exp.png", "经验"),
            };
            for (int i = 0; i < rewardTokens.Length; i++)
            {
                var tok = rewardTokens[i];
                var ic = UiKit.CreateSpriteImage($"TokIc_{i}", rt, tok.icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, tx, 79f, 36f, 36f);
                var tl = UiKit.CreateText($"TokLbl_{i}", rt, tok.label, 21, UiTheme.Hex(0xE4F2EE), TextAnchor.MiddleLeft, false, true);
                float lw = tok.label.Length * 22f + 12f;
                UiKit.AnchorTopLeft((RectTransform)tl.transform, tx + 41f, 80f, lw, 34f);
                tx += 41f + lw + 14f;
            }

            // 3. 右侧：高规格青玉鎏金精雕宝箱 CTA（复用 4× 超采立体雕花底板 + 柔金背光 + 雕刻标题字，告别廉价平色胶囊）
            var ctaGlow = UiKit.CreateImage("DockCtaGlow", rt,
                allCleared ? new Color(0.28f, 0.90f, 0.72f, 0.36f) : new Color(0.98f, 0.80f, 0.36f, 0.44f));
            ctaGlow.sprite = UiSprites.SoftGoldHalo();
            AnchorRightCenterDock((RectTransform)ctaGlow.transform, 4f, 252f, 114f);

            string ctaPlatePath = allCleared ? "images/ui/button/plate_success.png" : "images/ui/button/plate_gold.png";
            var ctaPlate = UiKit.CreateSpriteImage("DockCta", rt, ctaPlatePath, preserveAspect: false, raycast: false, sliced: true);
            var crt = AnchorRightCenterDock((RectTransform)ctaPlate.transform, 16f, 224f, 78f);
            UiKit.ApplySmartNineSlice(ctaPlate, 78f, 224f);
            UiKit.AddShadow(ctaPlate, new Color(0.03f, 0.06f, 0.08f, 0.48f), 0f, -4f);

            var ctaTxt = UiKit.CreateText("CtaTxt", crt, allCleared ? "已收全 ›" : "查看宝箱 ›", 29,
                UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)ctaTxt.transform, 16, 4, 16, 4);
            UiKit.AddOutline(ctaTxt, allCleared ? UiTheme.Hex(0x0A2D26) : UiTheme.Hex(0x4A1D08), 2.0f);
            UiKit.AddShadow(ctaTxt, new Color(0f, 0f, 0f, 0.40f), 0f, -2f);

            return rt;
        }

        private static RectTransform AnchorRightCenterDock(RectTransform rt, float rightMargin, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-rightMargin, 0f);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        private static bool IsRankSeen() => PlatformService.GetStorageSync(Backend.CloudConfig.RankEntrySeenKey) == "1";

        public static void MarkRankSeen()
        {
            PlatformService.SetStorageSync(Backend.CloudConfig.RankEntrySeenKey, "1");
        }

        private static List<(string key, string label, string icon, bool badge, Action onTap)> BuildLeftRailItemSpecs(IAppRouter router)
        {
            var pd = PlayerData.Instance;
            bool rankBadge = !IsRankSeen() || pd.CountAllClaimableRankMilestones() > 0;
            bool shopBadge = Gameplay.ShopLiveOpsService.HasShopBadge(pd);
            var items = new List<(string key, string label, string icon, bool badge, Action onTap)>
            {
                ("rank", "排行", "images/ui/icon/rail_rank.png", rankBadge, () => { MarkRankSeen(); router?.OpenOverlay(OverlayKind.Rank); }),
                ("checkin", "签到", "images/ui/icon/rail_checkin.png", pd.CanCheckinToday, () => router?.OpenOverlay(OverlayKind.Checkin)),
                ("daily", "日常", "images/ui/icon/rail_daily.png", pd.HasClaimableDailyQuest(), () => router?.OpenOverlay(OverlayKind.DailyQuest)),
                ("shop", "商店", "images/ui/icon/nav_shop.png", shopBadge, () => router?.OpenShop("deals")),
            };
            // 老服新客「新秀追赶加速」与 7 步追赶目标入口（毕业且领完所有奖励后自动隐去，还老玩家洁净主页）
            if (pd.ShouldShowCatchupHomeEntry)
            {
                items.Add(("catchup", "加速", "images/ui/icon/currency_exp.png", pd.HasCatchupBadge,
                    () => router?.OpenOverlay(OverlayKind.CatchupHub)));
            }
            // 任意活跃限时活动常驻可重开入口（初遇仙礼 72h / 破局锦囊 / 破境典藏礼 2h，关窗后随时可再点开 + 底部实时跳动倒计时！）
            var activeOffer = Gameplay.ShopLiveOpsService.ResolveHomeActiveOffer(pd, Gameplay.ShopLiveOpsService.NowMs());
            if (activeOffer.kind != Gameplay.LiveOfferKind.None)
            {
                string capArg = activeOffer.modalArg;
                items.Add(("live_offer", activeOffer.railLabel, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", true,
                    () => router?.OpenOverlay(OverlayKind.LiveOffer, capArg)));
            }
            // 微信游戏圈标准入口（微信端、编辑器、开发工具及桌面预览展示；抖音/快手/TapTap/华为等非微信渠道隐藏）
            string plat = PlatformService.BackendPlatformCode;
            if (plat == "wx" || plat == "anon" || Application.isEditor || PlatformService.IsDevtools)
            {
                bool clubBadge = Gameplay.GameClubService.HasBadge(pd.Raw, DailyReset.LocalDateKey());
                items.Add(("gameclub", "游戏圈", "images/ui/icon/rail_event.png", clubBadge, () => router?.OpenOverlay(OverlayKind.GameClub)));
            }
            // 设置/音效/账号授权等基础系统功能已统一收口至左上角头像「个人中心」枢纽，释放主城边栏黄金视觉空间
            // 抖音/快手等复访侧边栏与桌面快捷方式福利入口（对齐 HomeLeftRail.ts）
            if (plat == "dy" || plat == "ks")
            {
                items.Add(("sidebar", "侧边栏", "images/ui/icon/home_sidebar.png", !pd.SidebarRewardClaimedToday, () => router?.OpenOverlay(OverlayKind.Sidebar)));
                items.Add(("desktop", "桌面", "images/ui/icon/home_desktop.png", false, () => router?.OpenOverlay(OverlayKind.DesktopShortcut)));
            }
            return items;
        }

        public static Vector2 ResolveLeftRailTargetTopLeft(string key, float topY)
        {
            var items = BuildLeftRailItemSpecs(null);
            float btnSz = items.Count >= 6 ? 94f : 100f;
            float step = items.Count >= 6 ? 124f : 134f;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].key == key)
                {
                    return new Vector2(14f + 6f + btnSz * 0.5f, topY + i * step + btnSz * 0.5f);
                }
            }
            return new Vector2(14f + 6f + btnSz * 0.5f, topY + btnSz * 0.5f);
        }

        /// <summary>首页左侧功能栏（1:1 复刻 HomeLeftRail.ts：104px 按钮 / 75px 图标 / 144px 步距 / 无厚重描边）。</summary>
        public static RectTransform BuildHomeLeftRail(Transform parent, float topY, IAppRouter router)
        {
            var rail = UiKit.CreateRect("HomeLeftRail", parent);
            UiKit.AnchorTopLeft(rail, 14f, topY, 124f, 1080f);

            var items = BuildLeftRailItemSpecs(router);

            float btnSz = items.Count >= 6 ? 94f : 100f;
            float step = items.Count >= 6 ? 124f : 134f;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool isLiveOffer = it.key == "live_offer";
                var card = UiKit.CreateRoundedPanel(
                    $"Rail_{it.label}",
                    rail,
                    isLiveOffer
                        ? UiTheme.Hex(0x4C141E, 0.94f)
                        : new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                    isLiveOffer ? UiTheme.Gold : UiTheme.ChampagneGold,
                    22,
                    isLiveOffer ? 3.0f : 2.6f,
                    raycast: true);
                var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, 6f, i * step, btnSz, btnSz);

                // 精工内描青玉细丝边
                var inner = UiKit.CreateRoundedPanel("InnerRim", crt, Color.clear,
                    isLiveOffer ? UiTheme.Hex(0xFFE082, 0.48f) : new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.34f),
                    17, 1.3f);
                UiKit.Stretch((RectTransform)inner.transform, 5, 5, 5, 5);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                card.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    it.onTap();
                });

                var ic = UiKit.CreateSpriteImage("Icon", crt, it.icon, preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 1f, 70f, 70f);

                // 底部精工墨玉标签胶囊（限时礼自动挂载真实秒级倒计时，关窗后清晰可见且随时重开！）
                var offerInfo = isLiveOffer
                    ? Gameplay.ShopLiveOpsService.ResolveHomeActiveOffer(PlayerData.Instance, Gameplay.ShopLiveOpsService.NowMs())
                    : default;
                bool hasLiveTimer = isLiveOffer && offerInfo.remainingMs > 0;
                var lblPill = UiKit.CreatePill("LblBg", crt,
                    isLiveOffer ? UiTheme.Hex(0x360C14, 0.96f) : UiTheme.Hex(0x0B1D25, 0.92f),
                    isLiveOffer ? UiTheme.Gold : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.62f),
                    1.4f);
                var lprt = (RectTransform)lblPill.transform;
                lprt.anchorMin = lprt.anchorMax = new Vector2(0.5f, 0f);
                lprt.pivot = new Vector2(0.5f, 1f);
                lprt.anchoredPosition = new Vector2(0f, hasLiveTimer ? 5f : -3f);
                float pillW = hasLiveTimer ? 98f : Mathf.Max(84f, it.label.Length * 24f + 22f);
                lprt.sizeDelta = new Vector2(pillW, hasLiveTimer ? 25f : 28f);

                var lbl = UiKit.CreateText("Label", lprt, it.label, hasLiveTimer ? 18 : 21,
                    isLiveOffer ? UiTheme.Hex(0xFFE99E) : UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform, 4, 1, 4, 1);
                if (hasLiveTimer)
                {
                    var capKind = offerInfo.kind;
                    var pdRef = PlayerData.Instance;
                    UiKit.AttachCountdown(lbl, () => capKind == Gameplay.LiveOfferKind.MilestoneVault
                        ? Gameplay.ShopLiveOpsService.VaultOfferRemainingMs(pdRef, Gameplay.ShopLiveOpsService.NowMs(), startIfPending: false)
                        : Gameplay.ShopLiveOpsService.NewbieOfferRemainingMs(pdRef, Gameplay.ShopLiveOpsService.NowMs()),
                        endText: it.label);
                }

                if (it.badge)
                {
                    var dot = UiKit.CreateImage("Badge", crt, Color.white);
                    dot.sprite = UiSprites.Circle(UiTheme.Hex(0xE85A4A), Color.white, 2.4f, 40);
                    var drt = (RectTransform)dot.transform;
                    drt.anchorMin = drt.anchorMax = new Vector2(1f, 1f);
                    drt.pivot = new Vector2(0.5f, 0.5f);
                    drt.anchoredPosition = new Vector2(-6f, -6f);
                    drt.sizeDelta = new Vector2(22f, 22f);
                }
            }

            if (PlatformService.IsGmAllowed)
            {
                var gmBtn = UiKit.CreateButton("GmEntry", parent, "GM", new Color(0.08f, 0.17f, 0.21f, 0.86f), UiTheme.Hex(0xF6DC94), 24,
                    () => router.OpenOverlay(OverlayKind.Gm), cornerRadius: 18);
                UiKit.AnchorTopRight((RectTransform)gmBtn.transform, 18f, topY, 84f, 58f);
            }

            return rail;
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
                // 严格分区（零跨容器压字）：图标居上（底部≥83px），青玉胶囊标签居下（顶部≤58px），净空≥25px！
                float iconSize = isActive ? 146f : 120f;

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

                float iconCenterFromBottom = isActive ? 156f : 140f;
                if (isActive)
                {
                    var halo = UiKit.CreateImage("ActiveHalo", rt, new Color(0.45f, 0.94f, 0.82f, 0.82f));
                    halo.sprite = UiSprites.SoftGoldHalo();
                    UiKit.AnchorBottom((RectTransform)halo.transform, iconCenterFromBottom - 100f, 200f, 200f);
                }

                var icon = UiKit.CreateSpriteImage("Icon", rt, s.icon, preserveAspect: true);
                UiKit.AnchorBottom((RectTransform)icon.transform, iconCenterFromBottom - iconSize * 0.5f, iconSize, iconSize);

                float pillW = Mathf.Max(104f, s.label.Length * 28f + 42f);
                Color pillFill = isActive ? UiTheme.Hex(0x1B584E, 0.98f) : UiTheme.Hex(0x11242C, 0.95f);
                Color pillBorder = isActive ? UiTheme.Hex(0xF0D284) : UiTheme.Hex(0x9C865A, 0.85f);
                var pill = UiKit.CreatePill("LabelPill", rt, pillFill, pillBorder, isActive ? 2.6f : 2.0f);
                float pillBottom = 14f;
                var prt = UiKit.AnchorBottom((RectTransform)pill.transform, pillBottom, pillW, 44f);
                var lbl = UiKit.CreateText("Label", prt, s.label, 24, (isActive || s.highlight) ? UiTheme.NavTextActive : UiTheme.NavText, TextAnchor.MiddleCenter, false, true);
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
