using System;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 通天塔主场景（1:1 逐像素复刻 src/scenes/TowerScene.ts + TowerPathPicker.ts + TowerLegacyPanel.ts + TowerBlessPicker.ts）：
    /// - 全屏等比 Cover 背景（scene_tower.jpg）+ 顶栏半透带 + 青玉返回钮 + 「通天塔」场景匾
    /// - 顶栏左「传承 ›」（带红点）+ 右侧并排「重置 N次 ›」与「印记 N」胶囊
    /// - 自底向上严密布局（零重叠、零大段空洞）：底栏 → 主 CTA（+ 直登/重来副文）→ 四列里程碑 → 四格信息条 → Floor HUD → 巨幅通天塔立绘填满中部
    /// - 择路弹窗：单路径直接进入不弹空窗；多路径采用横向并排竖卡（含分类配色、底部水墨插画、本轮血量条）
    /// - 三列传承树：单层卷轴底板 + 左上玉环关闭 + 右上翠玉印记徽章 + 三列带字牌匾（机变/根基/余荫）+ 升级就地刷新不自毁，关闭时刷新主场景
    /// - 机缘三选一：3 张并排竖卡（真实 bless_card_* + bless_badge_* + 真实 bless_{id}.png 图标）+ 常驻重掷钮（preserveAspect=false 不压扁）
    /// - 已获机缘列表：UiKit.CreateVerticalScrollView 零溢出、零塌陷、顺滑拖拽
    /// </summary>
    public sealed class TowerView : MonoBehaviour
    {
        private IAppRouter _router;
        private RectTransform _modalLayer;

        public void Init(IAppRouter router, bool showBlessAfterWin = false, bool richBless = false)
        {
            _router = router;
            BuildScene();
            if (showBlessAfterWin)
            {
                ShowBlessPickerModal(richBless);
            }
        }

        public void Refresh() => BuildScene();

        private void BuildScene()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var lfx = TowerService.AggregateLegacy();
            float topSafe = PortraitViewport.TopSafeInsetDesign;

            // 1. 等比 Cover 背景
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_tower.jpg");

            // 2. 顶栏丝滑羽化墨青氛围幕 + 返回钮 + 居中「通天塔」场景匾
            float headerY = topSafe + 68f;
            var topBand = UiKit.CreateImage("TopBand", root, UiTheme.Hex(0x0A1B23, 0.56f));
            topBand.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topBand.transform, 0f, PortraitViewport.DesignW, headerY + 184f);

            UiKit.CreateBackButton(root, () => _router.OpenHome(), headerY);

            var plaque = UiKit.CreateNamePlaque("TowerTitle", root, "通天塔", plate: "scene", width: 480f, height: 104f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 52f, 480f, 104f);

            // 3. 顶栏操作条（左：墨玉传承胶囊；右并排：墨玉重置 + 登塔印记，统一青玉鎏金材质）
            float stripTop = headerY + 64f;
            BuildTopControls(root, stripTop);

            // 3.5 14 天主题赛季词缀 & 灵力共鸣保底横幅（紧贴顶栏操作条下方，零重叠、一目了然）
            var season = SeasonService.GetCurrentSeason();
            var seasonPill = UiKit.CreatePill(
                "SeasonBanner",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.90f),
                UiTheme.ChampagneGold,
                2.0f);
            var sbRt = UiKit.AnchorTop((RectTransform)seasonPill.transform, stripTop + 66f, 964f, 48f);
            var sbTxt = UiKit.CreateText(
                "SeasonTxt",
                sbRt,
                $"第{season.SeasonNumber}季 · {season.Name} · {season.BoostedElementName}系+15% · 剩{season.DaysLeft}天 · 共鸣保底Lv.{season.ResonanceMinLevel}★{season.ResonanceMinStar}",
                21,
                UiTheme.PlaqueGoldText,
                TextAnchor.MiddleCenter,
                false,
                true);
            UiKit.Stretch((RectTransform)sbTxt.transform, 16, 2, 16, 2);

            // 4. 自底向上锚定黄金拇指区四层指令舱，最大化释放中央九层青玉宝塔空间
            float ctaBottom = ChromeWidgets.EffectiveBottomNavReserve + 32f;
            const float ctaH = 104f;
            float msBottom = ctaBottom + ctaH + 14f;
            const float msH = 176f;
            float metaBottom = msBottom + msH + 12f;
            const float metaH = 84f;
            float hudBottom = metaBottom + metaH + 12f;
            const float hudH = 92f;

            // 5. 中央巨幅九层青玉通天塔立绘 + 塔尖微光晕（按 PhoneRoot 真实高度铺展并居中伫立白玉圆台）
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float pagodaTop = stripTop + 122f;
            float hudTopY = actualH - (hudBottom + hudH);
            float availSpan = Mathf.Max(460f, hudTopY - pagodaTop - 16f);
            float pagodaH = Mathf.Clamp(availSpan - 12f, 440f, 920f);
            float pagodaW = Mathf.Min(900f, pagodaH * (911f / 1278f));
            // 微微上移坐落于云巅白玉圆台正中（避免底座滑向云台前缘）
            float pagodaY = pagodaTop + Mathf.Max(0f, (availSpan - pagodaH) * 0.32f);

            var spireGlow = UiKit.CreateImage("PagodaGlow", root, new Color(0.55f, 0.92f, 0.82f, 0.24f));
            spireGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)spireGlow.transform, pagodaY - pagodaH * 0.04f, pagodaW * 1.45f, pagodaH * 0.95f);

            var pagoda = UiKit.CreateSpriteImage("Pagoda", root, "subpackages/pkg-scene/images/ui/tower/tower_pagoda.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)pagoda.transform, pagodaY, pagodaW, pagodaH);

            // 6. 塔下 Floor HUD
            BuildFloorHud(root, hudBottom, hudH);

            // 7. 四格信息条
            BuildMetaStrip(root, metaBottom, metaH, lfx);

            // 8. 四列里程碑
            BuildMilestoneBar(root, msBottom, msH);

            // 9. 底部暖金主 CTA + 跳层/重来副条
            BuildMainCta(root, ctaBottom, ctaH, lfx);

            // 10. 底部云形导航栏
            ChromeWidgets.BuildBottomNav(root, BottomTab.Tower, _router);

            // 11. 模态浮层宿主
            _modalLayer = UiKit.CreateRect("TowerModal", root);
            UiKit.Stretch(_modalLayer);
            _modalLayer.gameObject.SetActive(false);
        }

        private void BuildTopControls(RectTransform root, float topY)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var t = pd.Raw.Tower;

            // 左：传承 ›（有任意节点可升时显示小红点）
            bool anyAffordable = false;
            var nodes = db.Root.Tower?.LegacyNodes;
            if (nodes != null)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    int lv = t.Legacy.TryGetValue(nodes[i].Id, out int c) ? c : 0;
                    if (lv < nodes[i].Costs.Count && t.Coins >= nodes[i].Costs[lv]) { anyAffordable = true; break; }
                }
            }
            var legBtn = UiKit.CreatePill(
                "LegacyPill",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold,
                2.4f,
                raycast: true);
            var lrt = UiKit.AnchorTopLeft((RectTransform)legBtn.transform, 136f, topY, 184f, 56f);
            var lt = UiKit.CreateText("L", lrt, "传承 ›", 24, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            UiKit.Stretch((RectTransform)lt.transform);
            if (anyAffordable)
            {
                var dot = UiKit.CreateImage("Dot", lrt, Color.white);
                dot.sprite = UiSprites.Circle(UiTheme.Hex(0xE85A4A), UiTheme.Hex(0xFFF6DE), 2.2f, 32);
                UiKit.AnchorTopRight((RectTransform)dot.transform, 4f, 4f, 20f, 20f);
            }
            var lb = legBtn.gameObject.AddComponent<Button>();
            lb.targetGraphic = legBtn;
            lb.transition = Selectable.Transition.None;
            legBtn.gameObject.AddComponent<PressScaleFeedback>();
            lb.onClick.AddListener(ShowLegacyPanelModal);

            // 右 1：登塔印记胶囊（最右）
            var sealChip = ChromeWidgets.BuildCurrencyChip(root, "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png",
                $"印记 {t.Coins}", 246f, () => _router.OpenShop("honor", () => _router.OpenTower()), showPlus: false);
            UiKit.AnchorTopRight(sealChip, 28f, topY, 246f, 56f);

            // 右 2：重置 N次 ›（统一深墨青玉描金胶囊）
            int resetsLeft = TowerService.ResetsLeftToday(out bool nextFree);
            var rstBtn = UiKit.CreatePill(
                "ResetPill",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold,
                2.4f,
                raycast: true);
            var rrt = UiKit.AnchorTopRight((RectTransform)rstBtn.transform, 28f + 246f + 14f, topY, 204f, 56f);
            var rt = UiKit.CreateText("R", rrt, $"重置 {resetsLeft}次 ›", 24,
                resetsLeft > 0 ? UiTheme.Hex(0xFFF8E6) : UiTheme.Hex(0x8FA4AA), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)rt.transform);
            var rb = rstBtn.gameObject.AddComponent<Button>();
            rb.targetGraphic = rstBtn;
            rb.transition = Selectable.Transition.None;
            rstBtn.gameObject.AddComponent<PressScaleFeedback>();
            rb.onClick.AddListener(() => ShowResetConfirmModal(resetsLeft, nextFree));
        }

        private void BuildFloorHud(RectTransform root, float bottomY, float height)
        {
            const float hudW = 560f;
            var host = UiKit.CreateRoundedPanel(
                "FloorHud",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.90f),
                UiTheme.ChampagneGold,
                22,
                2.2f);
            var hrt = UiKit.AnchorBottom((RectTransform)host.transform, bottomY, hudW, height);

            var t = PlayerData.Instance.Raw.Tower;
            string floorTitle = t.RunEnded
                ? $"将从第 {TowerService.CheckpointFloorOf(t.RunFloor)} 层重来"
                : $"第 {t.RunFloor} 层";
            float ratio = t.RunEnded ? 0f : Mathf.Clamp01((float)t.RunHpPct);
            string hpLine = t.RunEnded ? "本轮已中断" : $"起手 {Mathf.RoundToInt(ratio * 100f)}%";

            if (t.RunEnded)
            {
                var fTxt = UiKit.CreateText("FloorNum", hrt, floorTitle, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
                UiKit.AnchorTop((RectTransform)fTxt.transform, 8f, hudW - 36f, 44f);
            }
            else
            {
                var fTxt = UiKit.CreateText("FloorNum", hrt, floorTitle, 36, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, true, false);
                UiKit.AnchorTopLeft((RectTransform)fTxt.transform, 42f, 8f, 260f, 46f);
                UiKit.AddOutline(fTxt, UiTheme.Hex(0x07141A, 0.92f), 1.8f);

                var hpBadge = UiKit.CreatePill("HpBadge", hrt, UiTheme.Hex(0x133B34, 0.96f), new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.72f), 1.6f);
                var hbrt = UiKit.AnchorTopRight((RectTransform)hpBadge.transform, 42f, 14f, 176f, 34f);
                var hpTxt = UiKit.CreateText("HpLine", hbrt, hpLine, 20, UiTheme.Hex(0x94F5DA), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)hpTxt.transform);
            }

            const float barW = 476f;
            const float barH = 18f;
            var track = UiKit.CreatePill("HpTrack", hrt, UiTheme.Hex(0x071318, 0.96f), UiTheme.Hex(0x467672, 0.85f), 1.6f);
            var trt = UiKit.AnchorBottom((RectTransform)track.transform, 14f, barW, barH);
            if (ratio > 0.005f)
            {
                float fw = Mathf.Max(barH, barW * ratio);
                var fill = UiKit.CreatePill("HpFill", trt, UiTheme.Hex(0x3EC498), Color.clear, 0f);
                var frt = (RectTransform)fill.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(fw, barH);

                var diamond = UiKit.CreateImage("GoldDiamond", trt, UiTheme.Hex(0xF6DC84));
                diamond.sprite = UiKit.WhiteSprite;
                var drt = (RectTransform)diamond.transform;
                drt.anchorMin = drt.anchorMax = new Vector2(0f, 0.5f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(fw - 2f, 0f);
                drt.sizeDelta = new Vector2(14f, 14f);
                drt.localEulerAngles = new Vector3(0f, 0f, 45f);
            }
        }

        private void BuildMetaStrip(RectTransform root, float bottomY, float height, TowerLegacyFx lfx)
        {
            var t = PlayerData.Instance.Raw.Tower;
            var cfg = BalanceDatabase.Instance.Root.Tower.Config;
            int blessTotal = 0;
            if (t.RunBlesses != null) foreach (var kv in t.RunBlesses) blessTotal += kv.Value;
            int cp = TowerService.CheckpointFloorOf(t.RunFloor, lfx.CheckpointEvery);
            int floorHeal = Mathf.RoundToInt((float)((cfg.HealPctPerFloor + lfx.HealPctBonus) * 100.0));
            int guardHeal = Mathf.RoundToInt((float)(cfg.HealPctPerGuard * 100.0));

            var strip = UiKit.CreateSpriteImage("MetaStrip", root, "subpackages/pkg-scene/images/ui/tower/tower_meta_strip_bg.png", preserveAspect: false);
            var srt = UiKit.AnchorBottom((RectTransform)strip.transform, bottomY, 1008f, height);

            var cells = new (string text, Color col, Action onTap)[]
            {
                ($"最高 {t.BestFloor} ›", UiTheme.PlaqueGoldText, () => _router.OpenOverlay(OverlayKind.Rank)),
                ($"战败回到\n第{cp}层", UiTheme.Hex(0xE8F2EE), null),
                (blessTotal > 0 ? $"本轮机缘 {blessTotal}›" : "本轮机缘 0", blessTotal > 0 ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xB8CCC8), blessTotal > 0 ? ShowOwnedBlessesModal : (Action)null),
                ($"每层回{floorHeal}%\n守关{guardHeal}%", UiTheme.Hex(0xE8F2EE), null),
            };

            float cw = 1008f / 4f;
            for (int i = 0; i < 4; i++)
            {
                var c = cells[i];
                var hit = UiKit.CreateImage($"Meta_{i}", srt, new Color(0, 0, 0, 0), raycast: c.onTap != null);
                var hrt = UiKit.AnchorTopLeft((RectTransform)hit.transform, i * cw, 0f, cw, height);
                var lbl = UiKit.CreateText("L", hrt, c.text, 22, c.col, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform, 10, 4, 10, 4);
                if (c.onTap != null)
                {
                    var b = hit.gameObject.AddComponent<Button>();
                    b.targetGraphic = hit;
                    b.transition = Selectable.Transition.None;
                    hit.gameObject.AddComponent<PressScaleFeedback>();
                    var cap = c.onTap;
                    b.onClick.AddListener(() => { AudioManager.PlaySfx("ui_click", 0.7f); cap(); });
                }
            }
        }

        private void BuildMilestoneBar(RectTransform root, float bottomY, float height)
        {
            var t = PlayerData.Instance.Raw.Tower;
            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);
            int firstFloor = Math.Max(every, ((t.BestFloor / every) - 1) * every);

            var panel = UiKit.CreateRoundedPanel(
                "MilestoneBar",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.93f),
                UiTheme.ChampagneGold,
                22,
                2.6f);
            var prt = UiKit.AnchorBottom((RectTransform)panel.transform, bottomY, 1008f, height);

            var hdr = UiKit.CreateText("MHdr", prt, "◆  登塔里程碑  ◆", 22, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            UiKit.AnchorTop((RectTransform)hdr.transform, 8f, 460f, 30f);

            float colW = 1008f / 4f;
            for (int i = 0; i < 4; i++)
            {
                if (i > 0)
                {
                    var div = UiKit.CreateImage($"Div_{i}", prt, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.28f));
                    div.sprite = UiKit.WhiteSprite;
                    UiKit.AnchorTopLeft((RectTransform)div.transform, i * colW, 44f, 2f, height - 56f);
                }

                int floor = firstFloor + i * every;
                bool claimed = t.ClaimedMilestones.Contains(floor);
                bool reached = t.BestFloor >= floor;
                bool claimable = reached && !claimed;

                var cell = UiKit.CreateRect($"MS_{floor}", prt);
                UiKit.AnchorTopLeft(cell, i * colW, 38f, colW, height - 42f);

                if (claimable)
                {
                    var halo = UiKit.CreateImage("Halo", cell, new Color(1f, 0.88f, 0.52f, 0.72f));
                    halo.sprite = UiSprites.SoftGoldHalo();
                    UiKit.AnchorTop((RectTransform)halo.transform, -6f, 104f, 104f);
                }

                Color ringFill = claimable ? UiTheme.Hex(0x3B2F12) : (claimed ? UiTheme.Hex(0x143D34) : UiTheme.Hex(0x13242C));
                Color ringBorder = claimable ? UiTheme.Hex(0xF6DA84) : (claimed ? UiTheme.Hex(0x5BD2AF) : UiTheme.Hex(0x526D76));
                var ring = UiKit.CreateImage("Ring", cell, Color.white, raycast: claimable);
                ring.sprite = UiSprites.Circle(ringFill, ringBorder, 3.2f, 96);
                var rrt = UiKit.AnchorTop((RectTransform)ring.transform, 4f, 82f, 82f);

                if (claimed)
                {
                    var chk = UiKit.CreateText("Chk", rrt, "✓", 36, UiTheme.Hex(0x8EF2D4), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)chk.transform);
                }
                else
                {
                    Color tint = claimable ? Color.white : new Color(0.72f, 0.76f, 0.78f, 0.72f);
                    var ly = UiKit.CreateSpriteImage("Ly", rrt, "images/ui/icon/currency_lingyu.png", preserveAspect: true);
                    ly.color = tint;
                    UiKit.AnchorCenter((RectTransform)ly.transform, -12f, 0f, 38f, 38f);
                    var sh = UiKit.CreateSpriteImage("Sh", rrt, "images/ui/icon/currency_shard.png", preserveAspect: true);
                    sh.color = tint;
                    UiKit.AnchorCenter((RectTransform)sh.transform, 14f, -3f, 34f, 34f);

                    if (!reached)
                    {
                        var lk = UiKit.CreateImage("Lock", rrt, Color.white);
                        lk.sprite = UiSprites.PadlockIcon();
                        UiKit.AnchorBottomRight((RectTransform)lk.transform, -4f, -4f, 30f, 30f);
                    }
                }

                string flStr = $"第{floor}层 · {(claimed ? "已领" : (claimable ? "可领" : "未达"))}";
                Color pillFill = claimed ? UiTheme.Hex(0x164A3E) : (claimable ? UiTheme.Hex(0xE0B654) : UiTheme.Hex(0x1A2D36));
                Color tagCol = claimed ? UiTheme.Hex(0xA4F4DB) : (claimable ? UiTheme.Hex(0x2E1904) : UiTheme.Hex(0xBDD0D6));
                var tagPill = UiKit.CreatePill("Tag", cell, pillFill, ringBorder, 1.8f);
                var tprt = UiKit.AnchorBottom((RectTransform)tagPill.transform, 6f, 178f, 34f);
                var tt = UiKit.CreateText("T", tprt, flStr, 20, tagCol, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tt.transform, 6, 2, 6, 2);

                if (claimable)
                {
                    int capFloor = floor;
                    var b = ring.gameObject.AddComponent<Button>();
                    b.targetGraphic = ring;
                    b.transition = Selectable.Transition.None;
                    ring.gameObject.AddComponent<PressScaleFeedback>();
                    b.onClick.AddListener(() =>
                    {
                        if (TowerService.ClaimMilestoneManual(capFloor))
                        {
                            var r = TowerService.TowerMilestoneReward(capFloor);
                            AudioManager.PlayRewardGet();
                            UiKit.ShowToast($"领取第 {capFloor} 层里程碑：灵玉+{r.Lingyu} 碎片+{r.Shards} 通用+{r.Universal}");
                            BuildScene();
                        }
                    });
                }
            }
        }

        private void BuildMainCta(RectTransform root, float bottomY, float ctaH, TowerLegacyFx lfx)
        {
            var t = PlayerData.Instance.Raw.Tower;
            if (!t.RunEnded)
            {
                var cta = UiKit.CreateWarmGoldCtaButton("TowerCta", root, $"挑战第{t.RunFloor}层", 604f, ctaH, () =>
                {
                    if (PlayerData.Instance.Team.Count == 0) { UiKit.ShowToast("至少上阵 1 只灵宠"); return; }
                    StartFloorFlow(t.RunFloor);
                });
                UiKit.AnchorBottom((RectTransform)cta.transform, bottomY, 604f, ctaH);

                var skipTarget = TowerService.TowerSkipTarget();
                if (skipTarget.HasValue)
                {
                    int target = skipTarget.Value;
                    var chip = UiKit.CreatePill("SkipChip", root, new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f), UiTheme.ChampagneGold, 2.0f, raycast: true);
                    var chrt = UiKit.AnchorBottom((RectTransform)chip.transform, bottomY - 40f, 520f, 36f);
                    var st = UiKit.CreateText("ST", chrt, $"实力已远超本层 · 直登第 {target} 层 ›", 20, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)st.transform);
                    var sb = chip.gameObject.AddComponent<Button>();
                    sb.targetGraphic = chip;
                    sb.transition = Selectable.Transition.None;
                    chip.gameObject.AddComponent<PressScaleFeedback>();
                    sb.onClick.AddListener(() => ShowSkipConfirmModal(t.RunFloor, target));
                }
            }
            else
            {
                int left = TowerService.ResetsLeftToday(out bool nextFree);
                string title = left > 0 ? (nextFree ? "免费重置" : "看广告重置") : "今日次数已用完";
                var cta = UiKit.CreateWarmGoldCtaButton("ResetCta", root, title, 604f, ctaH,
                    () => ShowResetConfirmModal(left, nextFree), enabled: left > 0);
                UiKit.AnchorBottom((RectTransform)cta.transform, bottomY, 604f, ctaH);

                if (left > 0)
                {
                    int startFloor = TowerService.CheckpointFloorOf(t.RunFloor, lfx.CheckpointEvery);
                    int blessCnt = Math.Max(0, startFloor - 1) + lfx.StartBlesses;
                    var sub = UiKit.CreateText("Sub", root, $"从第 {startFloor} 层满血重来 · 随机补发 {blessCnt} 道机缘", 20, UiTheme.Hex(0xDCEAE6), TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorBottom((RectTransform)sub.transform, bottomY - 38f, 760f, 32f);
                    UiKit.AddOutline(sub, UiTheme.Hex(0x081820, 0.92f), 1.8f);
                }
            }
        }

        /// <summary>1:1 对齐 TowerPathPicker.ts：单路径直接进入，多路径弹出横向并排竖卡择路。</summary>
        private void StartFloorFlow(int floor)
        {
            var paths = TowerService.EnsureFloorPaths();
            if (paths == null || paths.Count == 0) return;
            if (paths.Count == 1)
            {
                EnterChosenPath(floor, paths[0]);
                return;
            }
            ShowPathPickerModal(floor, paths);
        }

        private void EnterChosenPath(int floor, string kind)
        {
            var db = BalanceDatabase.Instance;
            TowerFloorKindDef def = db.Root.Tower.FloorKinds != null && db.Root.Tower.FloorKinds.TryGetValue(kind, out var kd)
                ? kd
                : new TowerFloorKindDef { Kind = kind, Name = kind, Combat = true };
            TowerService.ChooseTowerPath(kind);
            if (!def.Combat)
            {
                var outcome = TowerService.ResolveNonCombatPathDetailed(kind);
                if (kind == "rest")
                    Backend.AnalyticsService.Instance.TrackTowerRest(floor);
                else
                    Backend.AnalyticsService.Instance.TrackTowerEventResolve(floor, outcome.EventId ?? "unknown");
                ShowOutcomeModal(kind, outcome);
            }
            else
            {
                CloseModal();
                var t = PlayerData.Instance.Raw.Tower;
                Backend.AnalyticsService.Instance.TrackTowerFloorStart(floor, t.BestFloor, t.RunHpPct, kind);
                var stage = TowerService.BuildAndRegisterTowerStage(floor, kind);
                _router.OpenTeam(stage.Id, new BattleLaunchContext
                {
                    Mode = "tower",
                    StageId = stage.Id,
                    TowerFloor = floor,
                    TowerPathKind = kind,
                });
            }
        }

        // ═══════════ 1:1 择路弹窗（横向并排竖卡 + 分类配色 + 底部水墨插画 + 血量条） ═══════════

        private void ShowPathPickerModal(int floor, List<string> paths)
        {
            var db = BalanceDatabase.Instance;
            var t = PlayerData.Instance.Raw.Tower;
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, CloseModal);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 964f;
            const float panelH = 820f;
            var panel = UiKit.CreateRoundedPanel("PathModal", _modalLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 30, 4f, raycast: true, doubleBorder: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 0f, panelW, panelH);

            var title = UiKit.CreateText("Title", prt, $"第 {floor} 层 · 择路", 48, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, 32f, 640f, 58f);

            var sub = UiKit.CreateText("Sub", prt, "险径有试炼 · 静室回血 · 奇遇看运气", 24, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 96f, 760f, 34f);

            // 本轮血量条
            BuildModalHpStrip(prt, 146f, (float)t.RunHpPct);

            // 横向并排竖卡（2~3 张）
            int count = Math.Min(3, paths.Count);
            float gap = 22f;
            float cardW = count == 2 ? 416f : 286f;
            const float cardH = 496f;
            float totalW = count * cardW + (count - 1) * gap;
            float startX = (panelW - totalW) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                string kind = paths[i];
                TowerFloorKindDef def = db.Root.Tower.FloorKinds != null && db.Root.Tower.FloorKinds.TryGetValue(kind, out var kd)
                    ? kd
                    : new TowerFloorKindDef { Kind = kind, Name = kind, Badge = kind, Combat = true, Summary = "标准对阵", Payoff = "胜后选机缘" };
                var (cardBg, accentCol) = PathKindColors(kind);

                var card = UiKit.CreateRoundedPanel($"Path_{kind}_{i}", prt, cardBg, accentCol, 22, 3.2f, raycast: true);
                var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, startX + i * (cardW + gap), 214f, cardW, cardH);

                // 顶部类型徽章
                var badge = UiKit.CreatePill("Badge", crt, accentCol, Color.clear, 0f);
                var brt = UiKit.AnchorTop((RectTransform)badge.transform, 18f, 136f, 38f);
                var bt = UiKit.CreateText("T", brt, string.IsNullOrEmpty(def.Badge) ? def.Name : def.Badge, 21, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bt.transform);

                var nm = UiKit.CreateText("Name", crt, def.Name, 36, UiTheme.TextMain, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorTop((RectTransform)nm.transform, 68f, cardW - 24f, 46f);

                string summary = TowerService.TowerAffixSummary(floor, kind, def.Summary);
                var sm = UiKit.CreateText("Sum", crt, summary, 22, UiTheme.TextMain, TextAnchor.UpperCenter, false, true);
                UiKit.AnchorTop((RectTransform)sm.transform, 122f, cardW - 28f, 88f);

                var pay = UiKit.CreateText("Pay", crt, def.Payoff ?? "", 21, accentCol, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)pay.transform, 214f, cardW - 24f, 48f);

                // 底部水墨插画框
                var artFrame = UiKit.CreateRoundedPanel("ArtBox", crt, UiTheme.Hex(0xF6EAD4), accentCol, 16, 2f);
                var afrt = UiKit.AnchorBottom((RectTransform)artFrame.transform, 16f, cardW - 28f, 200f);
                var art = UiKit.CreateSpriteImage("Art", afrt, AssetLoader.TowerPathArtPath(kind), preserveAspect: true);
                UiKit.Stretch((RectTransform)art.transform, 6, 6, 6, 6);

                string capKind = kind;
                var b = card.gameObject.AddComponent<Button>();
                b.targetGraphic = card;
                b.transition = Selectable.Transition.None;
                card.gameObject.AddComponent<PressScaleFeedback>();
                b.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    EnterChosenPath(floor, capKind);
                });
            }

            var tip = UiKit.CreateText("Tip", prt, "点遮罩可返回", 23, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)tip.transform, 28f, 460f, 34f);
        }

        private static (Color bg, Color accent) PathKindColors(string kind)
        {
            switch (kind)
            {
                case "elite": return (UiTheme.Hex(0xFFF4E4), UiTheme.Hex(0xC85A32));
                case "guard": return (UiTheme.Hex(0xFFF6E0), UiTheme.Hex(0xC9822A));
                case "rest": return (UiTheme.Hex(0xEDF8EE), UiTheme.Hex(0x3D8A4E));
                case "event": return (UiTheme.Hex(0xF3EEFB), UiTheme.Hex(0x7B56B8));
                default: return (UiTheme.Hex(0xFFFDF8), UiTheme.PanelBorder);
            }
        }

        private static void BuildModalHpStrip(RectTransform parent, float topY, float hpPct)
        {
            float clamped = Mathf.Clamp01(hpPct);
            var row = UiKit.CreateRect("HpStrip", parent);
            UiKit.AnchorTop(row, topY, 640f, 44f);
            var lbl = UiKit.CreateText("L", row, "本轮生命", 24, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)lbl.transform, 0f, 4f, 116f, 36f);

            var (bar, _) = UiKit.CreateLinearProgressBar(row, 410f, 24f, clamped, UiTheme.Hex(0x6DBF7A), UiTheme.Hex(0xE8DCC4));
            UiKit.AnchorTopLeft(bar, 124f, 10f, 410f, 24f);

            var pct = UiKit.CreateText("P", row, $"{Mathf.RoundToInt(clamped * 100f)}%", 25, UiTheme.TextPositive, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)pct.transform, 0f, 4f, 94f, 36f);
        }

        private void ShowOutcomeModal(string kind, TowerEventOutcome outcome)
        {
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);
            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, () => { CloseModal(); BuildScene(); });
            UiKit.Stretch((RectTransform)scrim.transform);

            int deltaCount = outcome.Deltas != null ? outcome.Deltas.Count : 0;
            float panelH = Mathf.Clamp(600f + deltaCount * 68f, 640f, 1040f);
            var card = UiKit.CreateRoundedPanel("OutcomeCard", _modalLayer, UiTheme.PanelBg, UiTheme.Gold, 28, 4f, raycast: true, doubleBorder: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 820f, panelH);

            // 顶部水墨插画条
            var artFrame = UiKit.CreateRoundedPanel("ArtBanner", crt, UiTheme.Hex(0xF6EAD4), UiTheme.PanelBorderSoft, 18, 2f);
            var afrt = UiKit.AnchorTop((RectTransform)artFrame.transform, 32f, 740f, 188f);
            var art = UiKit.CreateSpriteImage("Art", afrt, AssetLoader.TowerPathArtPath(kind), preserveAspect: true);
            UiKit.Stretch((RectTransform)art.transform, 6, 6, 6, 6);

            var title = UiKit.CreateText("T", crt, outcome.Title ?? "奇遇结果", 44, UiTheme.TextTitle, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 234f, 720f, 54f);

            var flavor = UiKit.CreateText("F", crt, outcome.Flavor ?? "", 25, UiTheme.TextSub, TextAnchor.MiddleCenter);
            UiKit.AnchorTop((RectTransform)flavor.transform, 296f, 720f, 64f);

            BuildModalHpStrip(crt, 366f, (float)PlayerData.Instance.Raw.Tower.RunHpPct);

            float y = 424f;
            if (outcome.Deltas != null)
            {
                for (int i = 0; i < outcome.Deltas.Count; i++)
                {
                    var d = outcome.Deltas[i];
                    bool isGain = d.Tone == "gain";
                    bool isLoss = d.Tone == "loss";
                    Color col = isGain ? UiTheme.TextPositive : (isLoss ? UiTheme.Danger : UiTheme.TextMain);
                    Color bg = isGain ? UiTheme.Hex(0xE9F6E6) : (isLoss ? UiTheme.Hex(0xFBECE8) : UiTheme.Hex(0xFFFDF8));
                    string prefix = isGain ? "+ " : (isLoss ? "− " : "• ");
                    var pill = UiKit.CreatePill($"D_{i}", crt, bg, col, 2.2f);
                    var prt = UiKit.AnchorTop((RectTransform)pill.transform, y, 680f, 54f);
                    var dt = UiKit.CreateText("L", prt, prefix + d.Label, 25, col, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)dt.transform, 18, 4, 18, 4);
                    y += 66f;
                }
            }

            string sub = outcome != null && outcome.NextMustFight ? "下一层必为战斗" : null;
            var ok = UiKit.CreateActionButton("Ok", crt, "继续登塔", sub, 430f, 108f, "success", () =>
            {
                CloseModal();
                BuildScene();
            }, fontSize: 36);
            UiKit.AnchorBottom((RectTransform)ok.transform, 38f, 430f, 108f);
        }

        // ═══════════ 1:1 三列传承树弹窗（修复自毁 Bug、补全分支牌匾字、单层底板） ═══════════

        private void CloseLegacyAndRefresh()
        {
            CloseModal();
            BuildScene();
        }

        private void ShowLegacyPanelModal()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var nodes = db.Root.Tower?.LegacyNodes;
            if (nodes == null) return;

            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);
            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, CloseLegacyAndRefresh);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 单层卷轴底板（不再叠第二张 frame 图，暖宣纸底色）
            var bg = UiKit.CreateSpriteImage("LegBg", _modalLayer, "subpackages/pkg-scene/images/ui/tower/tower_legacy_panel_bg.png", preserveAspect: false, raycast: true);
            bg.color = UiTheme.Hex(0xF8EED8);
            var brt = UiKit.AnchorCenter((RectTransform)bg.transform, 0f, 0f, 1024f, 1420f);

            // 左上玉环圆 ×（1:1 对齐 TowerLegacyPanel.ts）
            var closeCircle = UiKit.CreateImage("CloseRing", brt, Color.white, raycast: true);
            closeCircle.sprite = UiSprites.Circle(UiTheme.Hex(0xFFF6E4), UiTheme.Hex(0x6BA389), 4f, 64);
            var ccrt = UiKit.AnchorTopLeft((RectTransform)closeCircle.transform, 42f, 38f, 76f, 76f);
            var cx = UiKit.CreateText("X", ccrt, "×", 44, UiTheme.Hex(0x4B3212), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cx.transform);
            var cb = closeCircle.gameObject.AddComponent<Button>();
            cb.targetGraphic = closeCircle;
            cb.transition = Selectable.Transition.None;
            cb.onClick.AddListener(CloseLegacyAndRefresh);

            // 右上翠玉印记胶囊
            var coinPill = UiKit.CreatePill("CoinChip", brt, UiTheme.Hex(0x4E7D5E), UiTheme.Hex(0x9BC6A4), 2.8f);
            var cprt = UiKit.AnchorTopRight((RectTransform)coinPill.transform, 42f, 44f, 224f, 62f);
            var sealIc = UiKit.CreateSpriteImage("Seal", cprt, "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)sealIc.transform, 14f, 10f, 42f, 42f);
            var coinVal = UiKit.CreateText("V", cprt, $"印记 {t.Coins}", 26, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)coinVal.transform, 52, 4, 14, 4);

            var title = UiKit.CreateText("Title", brt, "通天传承", 52, UiTheme.Hex(0x4B2E12), TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 42f, 440f, 64f);

            var intro = UiKit.CreateText("Intro", brt, "花登塔印记买永久便利 · 重置后依然生效", 23, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)intro.transform, 114f, 760f, 34f);

            var lines = new (string key, string name, string plaquePath, string hint, Color wash, Color accent)[]
            {
                ("insight", "机变", "subpackages/pkg-scene/images/ui/tower/tower_legacy_plaque_insight.png", "每轮选择更多", UiTheme.Hex(0xEAF2F8, 0.72f), UiTheme.Hex(0x5A8AB5)),
                ("root",    "根基", "subpackages/pkg-scene/images/ui/tower/tower_legacy_plaque_root.png",    "失败少亏·开局稳", UiTheme.Hex(0xEDF6EA, 0.72f), UiTheme.Hex(0x52935E)),
                ("legacy",  "余荫", "subpackages/pkg-scene/images/ui/tower/tower_legacy_plaque_legacy.png",  "爬得越久赚越多", UiTheme.Hex(0xFBF3E0, 0.72f), UiTheme.Hex(0xC98A2E)),
            };

            const float colW = 298f;
            for (int c = 0; c < 3; c++)
            {
                var line = lines[c];
                float colX = (c - 1) * 314f;

                var colBg = UiKit.CreateRoundedPanel($"ColBg_{line.key}", brt, line.wash, new Color(line.accent.r, line.accent.g, line.accent.b, 0.45f), 20, 2.2f);
                var col = UiKit.AnchorTop((RectTransform)colBg.transform, 166f, colW, 1140f, colX);

                // 分支卷云牌匾 + 代码叠加分支名（原贴图已抹字）
                var bp = UiKit.CreateSpriteImage("Plaque", col, line.plaquePath, preserveAspect: true);
                var bprt = UiKit.AnchorTop((RectTransform)bp.transform, 10f, 256f, 78f);
                var bName = UiKit.CreateText("BN", bprt, line.name, 34, UiTheme.Hex(0x4B2E12), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.Stretch((RectTransform)bName.transform, 16, 4, 16, 6);

                var bh = UiKit.CreateText("Hint", col, line.hint, 20, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)bh.transform, 92f, colW - 16f, 28f);

                int rowIdx = 0;
                for (int n = 0; n < nodes.Count; n++)
                {
                    var node = nodes[n];
                    if (node.Line != line.key) continue;
                    int lv = t.Legacy.TryGetValue(node.Id, out int cur) ? cur : 0;
                    int maxLv = node.Costs.Count;
                    bool maxed = lv >= maxLv;
                    int cost = maxed ? 0 : node.Costs[lv];
                    bool canAfford = !maxed && t.Coins >= cost;

                    var card = UiKit.CreateRoundedPanel($"Node_{node.Id}", col, UiTheme.Hex(0xFFFDF8),
                        canAfford ? UiTheme.Gold : UiTheme.PanelBorderSoft, 18, 2.8f, raycast: true);
                    var nrt = UiKit.AnchorTop((RectTransform)card.transform, 130f + rowIdx * 324f, colW - 20f, 306f);

                    // 顶部横向：圆形图标左 + 节点名与金进度点右
                    var ic = UiKit.CreateSpriteImage("Ic", nrt, $"subpackages/pkg-scene/images/ui/tower/tower_{node.Id}.png", preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, 14f, 76f, 76f);

                    var nm = UiKit.CreateText("Nm", nrt, node.Name, 27, UiTheme.TextTitle, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                    UiKit.AnchorTopLeft((RectTransform)nm.transform, 98f, 14f, colW - 128f, 38f);

                    // 等级金点（● ○）
                    string dots = "";
                    for (int k = 0; k < maxLv; k++) dots += (k < lv ? "● " : "○ ");
                    var dTxt = UiKit.CreateText("Dots", nrt, dots.TrimEnd(), 20, UiTheme.GoldDeep, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)dTxt.transform, 98f, 54f, colW - 128f, 30f);

                    string desc = node.DescAt(Math.Min(maxLv, lv + 1));
                    var ds = UiKit.CreateText("Ds", nrt, desc, 21, UiTheme.TextMain, TextAnchor.UpperLeft, false, false);
                    UiKit.AnchorTopLeft((RectTransform)ds.transform, 16f, 102f, colW - 52f, 126f);

                    // 底部翠玉价签 / 「已圆满」
                    Color costBg = maxed ? UiTheme.DisabledBg : (canAfford ? UiTheme.Hex(0x5F8A68) : UiTheme.PanelBgAlt);
                    Color costCol = maxed ? UiTheme.TextDisabled : (canAfford ? Color.white : UiTheme.TextSub);
                    var cPill = UiKit.CreatePill("Cost", nrt, costBg, UiTheme.PanelBorderSoft, 1.8f);
                    var pRt = UiKit.AnchorBottom((RectTransform)cPill.transform, 14f, 216f, 48f);
                    if (!maxed)
                    {
                        var sic = UiKit.CreateSpriteImage("S", pRt, "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png", preserveAspect: true);
                        UiKit.AnchorTopLeft((RectTransform)sic.transform, 24f, 9f, 30f, 30f);
                    }
                    var ct = UiKit.CreateText("C", pRt, maxed ? "已圆满" : cost.ToString(), 23, costCol, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)ct.transform, maxed ? 10 : 44, 2, 10, 2);

                    string capId = node.Id;
                    string capName = node.Name;
                    var nb = card.gameObject.AddComponent<Button>();
                    nb.targetGraphic = card;
                    nb.transition = Selectable.Transition.None;
                    card.gameObject.AddComponent<PressScaleFeedback>();
                    nb.onClick.AddListener(() =>
                    {
                        if (maxed) { UiKit.ShowToast("该传承已圆满"); return; }
                        int beforeLv = t.Legacy.TryGetValue(capId, out int curLv) ? curLv : 0;
                        int nodeCost = node.Costs != null && beforeLv < node.Costs.Count ? node.Costs[beforeLv] : 0;
                        if (!TowerService.UpgradeLegacyNode(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("登塔印记不足"); return; }
                        Backend.AnalyticsService.Instance.TrackTowerLegacyUpgrade(capId, beforeLv + 1, nodeCost);
                        AudioManager.PlayRewardGet();
                        UiKit.ShowToast($"升级传承【{capName}】成功！");
                        // 就地重绘传承面板（不再调 BuildScene 自毁弹窗，关闭时再刷新主场景）
                        ShowLegacyPanelModal();
                    });

                    rowIdx++;
                }
            }

            var footer = UiKit.CreateText("Footer", brt, "点条目消耗印记升级 · 点满后印记可去商店印记页兑换", 22, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)footer.transform, 44f, 880f, 34f);
        }

        // ═══════════ 本轮已获机缘列表（UiKit.CreateVerticalScrollView 零溢出零塌陷） ═══════════

        private void ShowOwnedBlessesModal()
        {
            var owned = PlayerData.Instance.Raw.Tower.RunBlesses;
            var db = BalanceDatabase.Instance;
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);
            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, CloseModal);
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = UiKit.CreateRoundedPanel("BlessList", _modalLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 26, 4f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 840f, 940f);
            var closeBtn = UiKit.CreateCloseButton(crt, CloseModal);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 84f, 84f);

            var title = UiKit.CreateText("T", crt, "本轮已获机缘（重置清空）", 38, UiTheme.TextTitle, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 34f, 680f, 52f);

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "BlessScroll",
                crt,
                left: 34f,
                bottom: 34f,
                right: 34f,
                top: 108f,
                spacing: 14f,
                padding: new RectOffset(6, 6, 6, 26));

            if (owned != null)
            {
                foreach (var kv in owned)
                {
                    if (kv.Value <= 0) continue;
                    var def = db.GetTowerBless(kv.Key);
                    if (def == null) continue;

                    var row = UiKit.CreateRoundedPanel($"B_{kv.Key}", contentRt, UiTheme.Hex(0xFFFDF8), UiTheme.PanelBorderSoft, 16, 2.2f);
                    UiKit.SetLayoutHeight(row, 96f);
                    var rrt = (RectTransform)row.transform;

                    var ic = UiKit.CreateSpriteImage("Ic", rrt, AssetLoader.TowerBlessIconPath(def.Id), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)ic.transform, 18f, 14f, 68f, 68f);

                    var nm = UiKit.CreateText("N", rrt, kv.Value > 1 ? $"{def.Name} ×{kv.Value}" : def.Name, 26, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)nm.transform, 100f, 12f, 620f, 36f);

                    var ds = UiKit.CreateText("D", rrt, def.DescAt(kv.Value), 22, UiTheme.TextMain, TextAnchor.MiddleLeft);
                    UiKit.AnchorBottomLeft((RectTransform)ds.transform, 100f, 12f, 640f, 34f);
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        private void ShowResetConfirmModal(int resetsLeft, bool nextFree)
        {
            if (resetsLeft <= 0) { UiKit.ShowToast("今日重置次数已用完"); return; }
            var t = PlayerData.Instance.Raw.Tower;
            var cfg = BalanceDatabase.Instance.Root.Tower.Config;
            var lfx = TowerService.AggregateLegacy();
            int startFloor = TowerService.CheckpointFloorOf(t.RunFloor, lfx.CheckpointEvery);
            int blessCnt = Math.Max(0, startFloor - 1) + lfx.StartBlesses;
            bool midRun = !t.RunEnded && t.RunFloor > 1;

            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);
            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, CloseModal);
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = UiKit.CreateRoundedPanel("ResetConfirm", _modalLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 28, 4f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 820f, 540f);
            var closeBtn = UiKit.CreateCloseButton(crt, CloseModal);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 84f, 84f);

            var title = UiKit.CreateText("T", crt, nextFree ? "确认免费重置" : "看广告重置本轮", 42, UiTheme.TextTitle, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 42f, 660f, 56f);

            string warn = midRun ? "⚠ 当前攀登尚未战败，重置将放弃本轮现有进度。\n" : "";
            string body = $"{warn}消耗 1 次重置（今日余 {resetsLeft}/{cfg.DailyResets} 次），从存档点【第 {startFloor} 层】满血重来。\n本轮机缘清空并随机补发 {blessCnt} 道新机缘！";
            var bTxt = UiKit.CreateText("B", crt, body, 25, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)bTxt.transform, 0f, 10f, 720f, 180f);

            var cancel = UiKit.CreateActionButton("Cancel", crt, "取消", null, 280f, 96f, "cream", CloseModal, fontSize: 32);
            UiKit.AnchorBottom((RectTransform)cancel.transform, 44f, 280f, 96f, -162f);

            var ok = UiKit.CreateActionButton("Ok", crt, nextFree ? "立即重置" : "看广告重置", null, 280f, 96f, "success", async () =>
            {
                int beforeFloor = PlayerData.Instance.Raw.Tower.RunFloor;
                if (!nextFree)
                {
                    var extra = new Dictionary<string, object> { ["floor"] = beforeFloor };
                    bool watched = await PlatformService.ShowPlacementRewardedAdAsync("tower_reset", extra);
                    if (this == null || !gameObject.activeInHierarchy) return;
                    if (!watched) { UiKit.ShowToast("广告未看完"); return; }
                }
                if (TowerService.ResetTowerRun(!nextFree))
                {
                    Backend.AnalyticsService.Instance.TrackTowerReset(!nextFree, beforeFloor);
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast($"已重置 · 从第 {PlayerData.Instance.Raw.Tower.RunFloor} 层满血重来");
                    CloseModal();
                    BuildScene();
                }
            }, fontSize: 32);
            UiKit.AnchorBottom((RectTransform)ok.transform, 44f, 280f, 96f, 162f);
        }

        private void ShowSkipConfirmModal(int fromFloor, int targetFloor)
        {
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);
            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", UiTheme.DarkOverlay, Color.white, 24, CloseModal);
            UiKit.Stretch((RectTransform)scrim.transform);

            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);
            int skippedMs = 0;
            for (int f = fromFloor; f < targetFloor; f++) if (f % every == 0) skippedMs++;

            var card = UiKit.CreateRoundedPanel("SkipConfirm", _modalLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 28, 4f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 820f, 540f);
            var closeBtn = UiKit.CreateCloseButton(crt, CloseModal);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 84f, 84f);

            var title = UiKit.CreateText("T", crt, $"直登第 {targetFloor} 层", 44, UiTheme.TextTitle, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 42f, 660f, 56f);

            string msNote = skippedMs > 0 ? $"（其中 {skippedMs} 个守关里程碑奖励将一并放弃）\n" : "";
            string body = $"从第 {fromFloor} 层直接跃升至第 {targetFloor} 层！\n{msNote}跳过的层不发登塔印记与战斗掉落，但会满血并随机补发机缘。";
            var bTxt = UiKit.CreateText("B", crt, body, 25, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)bTxt.transform, 0f, 10f, 720f, 180f);

            var cancel = UiKit.CreateActionButton("Cancel", crt, "再想想", null, 280f, 96f, "cream", CloseModal, fontSize: 32);
            UiKit.AnchorBottom((RectTransform)cancel.transform, 44f, 280f, 96f, -162f);

            var ok = UiKit.CreateActionButton("Ok", crt, "确认直登", null, 280f, 96f, "success", () =>
            {
                var landed = TowerService.TowerSkipToEntryFloor();
                CloseModal();
                if (landed.HasValue)
                {
                    Backend.AnalyticsService.Instance.TrackTowerSkip(fromFloor, landed.Value);
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast($"已直登第 {landed.Value} 层！");
                    BuildScene();
                }
            }, fontSize: 32);
            UiKit.AnchorBottom((RectTransform)ok.transform, 44f, 280f, 96f, 162f);
        }

        // ═══════════ 1:1 机缘三选一（3 张并排竖卡：bless_card_* + bless_badge_* + 真实 bless_{id} 图标） ═══════════

        private void ShowBlessPickerModal(bool richBless)
        {
            var choices = TowerService.RollBlessChoices(richBless);
            if (choices.Count == 0) return;
            var pd = PlayerData.Instance;

            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);

            var scrim = UiKit.CreateImage("Scrim", _modalLayer, new Color(0.06f, 0.04f, 0.02f, 0.72f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 980f;
            const float panelH = 920f;
            var modal = UiKit.CreateRoundedPanel("BlessModal", _modalLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 30, 4f, raycast: true, doubleBorder: true);
            var mrt = UiKit.AnchorCenter((RectTransform)modal.transform, 0f, 0f, panelW, panelH);

            var plaque = UiKit.CreateSpriteImage("Plaque", mrt, "subpackages/pkg-scene/images/ui/tower/bless_title_plaque.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)plaque.transform, -56f, 680f, 148f);
            var pt = UiKit.CreateText("T", plaque.transform, richBless ? "获得守关机缘" : "获得机缘", 48, UiTheme.Hex(0x4B3212), TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)pt.transform, 20, 8, 20, 12);

            var sub = UiKit.CreateText("Sub", mrt, "本轮临时变强，重置后消失 · 请三选一", 25, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 108f, 760f, 36f);

            int cnt = Math.Min(3, choices.Count);
            const float cardW = 290f;
            const float cardH = 516f;
            const float gap = 22f;
            float totalW = cnt * cardW + (cnt - 1) * gap;
            float startX = (panelW - totalW) * 0.5f;

            for (int i = 0; i < cnt; i++)
            {
                var b = choices[i];
                int curStack = pd.Raw.Tower.RunBlesses != null && pd.Raw.Tower.RunBlesses.TryGetValue(b.Id, out int st) ? st : 0;
                int nextStack = curStack + 1;
                string tier = b.Tier ?? "common";
                string cardPath = tier == "epic"
                    ? "subpackages/pkg-scene/images/ui/tower/bless_card_epic.png"
                    : (tier == "rare"
                        ? "subpackages/pkg-scene/images/ui/tower/bless_card_rare.png"
                        : "subpackages/pkg-scene/images/ui/tower/bless_card_common.png");
                string badgePath = tier == "epic"
                    ? "subpackages/pkg-scene/images/ui/tower/bless_badge_epic.png"
                    : (tier == "rare"
                        ? "subpackages/pkg-scene/images/ui/tower/bless_badge_rare.png"
                        : "subpackages/pkg-scene/images/ui/tower/bless_badge_common.png");
                string tierLabel = tier == "epic" ? "奇珍" : (tier == "rare" ? "罕有" : "寻常");

                var card = UiKit.CreateSpriteImage($"BP_{i}", mrt, cardPath, preserveAspect: false, raycast: true);
                var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, startX + i * (cardW + gap), 166f, cardW, cardH);

                // 右上品质六角角标
                var badge = UiKit.CreateSpriteImage("Badge", crt, badgePath, preserveAspect: true);
                var brt = UiKit.AnchorTopRight((RectTransform)badge.transform, 14f, 16f, 74f, 74f);
                var bt = UiKit.CreateText("BT", brt, tierLabel, 20, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bt.transform);

                // 中上真实机缘水墨图标（bless_{id}.png）
                var ic = UiKit.CreateSpriteImage("BlessIc", crt, AssetLoader.TowerBlessIconPath(b.Id), preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 78f, 144f, 144f);

                string titleStr = b.MaxStacks > 1 ? $"{b.Name}\n({nextStack}/{b.MaxStacks})" : b.Name;
                var nm = UiKit.CreateText("Nm", crt, titleStr, 30, UiTheme.Hex(0x4B2E12), TextAnchor.MiddleCenter, true, false);
                UiKit.AnchorTop((RectTransform)nm.transform, 234f, cardW - 36f, 72f);

                var ds = UiKit.CreateText("Ds", crt, b.DescAt(nextStack), 23, UiTheme.TextMain, TextAnchor.UpperCenter, false, true);
                UiKit.AnchorTop((RectTransform)ds.transform, 316f, cardW - 44f, 168f);

                string bid = b.Id;
                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                card.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.8f);
                    TowerService.PickBless(bid);
                    CloseModal();
                    BuildScene();
                });
            }

            // 底部常驻重掷按钮（bless_reroll_btn.png 必须 preserveAspect: false 防文字溢出）
            int rerolls = pd.Raw.Tower.RunRerollsLeft;
            var rBtn = UiKit.CreateSpriteButton("RerollBtn", mrt, "subpackages/pkg-scene/images/ui/tower/bless_reroll_btn.png", () =>
            {
                if (rerolls <= 0)
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("本轮重掷已用完 · 可去传承用印记解锁更多重掷");
                    return;
                }
                if (!TowerService.ConsumeReroll()) return;
                AudioManager.PlaySfx("ui_click", 0.75f);
                ShowBlessPickerModal(richBless);
            }, sliced: false, preserveAspect: false);
            if (rerolls <= 0) rBtn.targetGraphic.color = new Color(0.80f, 0.78f, 0.74f, 0.65f);
            var rrt = UiKit.AnchorBottom((RectTransform)rBtn.transform, 54f, 408f, 96f);

            var dice = UiKit.CreateSpriteImage("Dice", rrt, "subpackages/pkg-scene/images/ui/tower/bless_dice.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)dice.transform, 42f, 24f, 48f, 48f);
            var rLbl = UiKit.CreateText("RL", rrt, rerolls > 0 ? $"重掷机缘（余 {rerolls}）" : "重掷（余 0）", 28,
                rerolls > 0 ? UiTheme.Hex(0x4B3212) : UiTheme.TextDisabled, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rLbl.transform, 102f, 18f, 286f, 60f);
        }

        private void CloseModal()
        {
            if (_modalLayer != null) _modalLayer.gameObject.SetActive(false);
        }
    }
}
