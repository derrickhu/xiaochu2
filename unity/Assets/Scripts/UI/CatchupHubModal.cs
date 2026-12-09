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
    /// 老服新客「新秀加速」图形化弹窗（严格遵循 minigame-ui-ux 图形化优先、三槽扫描卡片与 22px 字号底线规范）：
    /// - 顶部：3 枚图标化加速 Buff 徽章（+60% 币经 / +25% 回体 / +1 次秘境）+ 紧凑毕业进度条；
    /// - 中部：7 步成长礼三槽扫描卡（左专属图标圆章 + 中短目标/进度条/货币图标胶囊 + 右领取或一键前往）；
    /// - 底部：双快捷入口统一导回全游唯一「仙灵荣光榜」（本境分层 / 仙尊境借灵宠）。
    /// </summary>
    public static class CatchupHubModal
    {
        private static readonly string[] StepIcons =
        {
            "images/ui/icon/icon_home_battle.png",
            "images/ui/icon/nav_pet.png",
            "images/ui/icon/nav_gacha.png",
            "images/ui/icon/nav_home.png",
            "images/ui/icon/nav_realm.png",
            "images/ui/icon/rail_tower.png",
            "images/ui/icon/rail_rank.png",
        };

        private static readonly string[] StepShortTitles =
        {
            "通关 3 个主线关",
            "灵宠升至 10 级",
            "收集 6 只灵宠",
            "通关 16 个主线关",
            "通关 1 次五行秘境",
            "登通天塔第 5 层",
            "编队战力达 3500",
        };

        public static void Build(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float panelH = Mathf.Min(1420f, actualH - PortraitViewport.TopSafeInsetDesign - PortraitViewport.BottomSafeInsetDesign - 164f);
            const float panelW = 980f;

            var panel = UiKit.CreateRoundedPanel("CatchupHubPanel", root, UiTheme.PanelBg, UiTheme.ChampagneGold, 30, 3.2f, raycast: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 8f, panelW, panelH);
            UiKit.AddShadow(panel, new Color(0.03f, 0.08f, 0.10f, 0.50f), 0f, -10f);

            // 1. 顶部双折耳卷轴标题 + 关闭按钮
            var titleBar = UiKit.CreateSpriteImage("CatchupTitleBar", prt, "images/ui/rank/rank_scroll_hdr.png", preserveAspect: true);
            var titleBarRt = UiKit.AnchorTop((RectTransform)titleBar.transform, -36f, 464f, 94f);
            var titleTxt = UiKit.CreateText("T", titleBarRt, "新秀加速", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)titleTxt.transform, 36, 12, 36, 12);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x09161C), 2.4f);

            var closeBtn = UiKit.CreateButton("CloseCatchupBtn", prt, "×", UiTheme.Hex(0x16333C), UiTheme.PlaqueGoldText, 36, close, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 2. 顶部图形化加速状态卡（3 枚图标 Buff 徽章 + 紧凑毕业进度条，零长句堆砌）
            bool active = pd.IsCatchupActive;
            bool canGrad = pd.CanClaimCatchupGraduation;
            int cleared = pd.NormalStagesClearedCount();
            int gradTarget = CatchupLiveOpsService.GraduateNormalStages;

            var statusCard = UiKit.CreateRoundedPanel("CatchupStatusCard", prt, UiTheme.ObsidianCard, UiTheme.ChampagneGold, 22, 2.4f);
            var scrt = UiKit.AnchorTop((RectTransform)statusCard.transform, 90f, 916f, 194f);

            if (canGrad)
            {
                var h1 = UiKit.CreateText("H1", scrt, "追赶毕业贺礼", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 26f, 22f, 420f, 40f);

                BuildRewardChipsRow(
                    scrt,
                    26f,
                    82f,
                    CatchupLiveOpsService.GraduationRewardLingyu,
                    CatchupLiveOpsService.GraduationRewardTickets,
                    0,
                    0,
                    CatchupLiveOpsService.GraduationRewardCoins,
                    dimmed: false,
                    darkSurface: true);

                var claimGradBtn = UiKit.CreateWarmGoldCtaButton("ClaimGradBtn", scrt, "领取贺礼", 204f, 74f, () =>
                {
                    var got = pd.ClaimCatchupGraduation();
                    if (!got.Any) return;
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast($"领取毕业贺礼：{FormatBundle(got)}");
                    rebuild?.Invoke();
                });
                UiKit.AnchorTopRight((RectTransform)claimGradBtn.transform, 24f, 52f, 204f, 74f);
            }
            else if (active)
            {
                int daysLeft = pd.CatchupDaysLeft;
                var h1 = UiKit.CreateText("H1", scrt, "萌新加速中", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 24f, 14f, 180f, 40f);

                var dayPill = UiKit.CreatePill("DaysPill", scrt, UiTheme.Hex(0x164C40), UiTheme.Hex(0x6CE2BC), 1.4f);
                var dprt = UiKit.AnchorTopLeft((RectTransform)dayPill.transform, 198f, 16f, 146f, 40f);
                var dpTxt = UiKit.CreateText("T", dprt, $"剩 {daysLeft} 天", 26, UiTheme.Hex(0xD8FFF2), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)dpTxt.transform);

                // 右上紧凑毕业进度条 + 数值
                float ratio = Mathf.Clamp01(cleared / (float)Mathf.Max(1, gradTarget));
                var gLbl = UiKit.CreateText("GradLbl", scrt, $"毕业 {Math.Min(cleared, gradTarget)}/{gradTarget}关",
                    26, UiTheme.Hex(0xE4F2EE), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)gLbl.transform, 24f, 14f, 220f, 40f);

                var track = UiKit.CreateRoundedPanel("GradTrack", scrt, UiTheme.Hex(0x071318, 0.95f), UiTheme.Hex(0x3D6A68, 0.78f), 8, 1.2f);
                var trt = UiKit.AnchorTopRight((RectTransform)track.transform, 250f, 25f, 190f, 18f);
                if (ratio > 0.005f)
                {
                    var fill = UiKit.CreateRoundedPanel("GradFill", trt, UiTheme.Hex(0x3EC498), Color.clear, 8, 0f);
                    UiKit.AnchorTopLeft((RectTransform)fill.transform, 0f, 0f, Mathf.Max(18f, 190f * ratio), 18f);
                }

                // 3 枚等宽视觉化 Buff 卡片（图标 + 超大增幅数值 + 2~4字短标）
                BuildBuffTile(scrt, 0, "images/ui/icon/currency_coin.png", "+60%", "币经掉落");
                BuildBuffTile(scrt, 1, "images/ui/icon/currency_stamina.png", "+25%", "体力恢复");
                BuildBuffTile(scrt, 2, "images/ui/icon/nav_realm.png", "+1次", "每日秘境");
            }
            else
            {
                var h1 = UiKit.CreateText("H1", scrt, "✓ 新秀加速已毕业", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 28f, 30f, 460f, 44f);

                var p1 = UiKit.CreatePill("GradTag1", scrt, UiTheme.Hex(0x164C40), UiTheme.Hex(0x6CE2BC), 1.4f);
                var p1rt = UiKit.AnchorTopLeft((RectTransform)p1.transform, 28f, 98f, 284f, 50f);
                var p1t = UiKit.CreateText("T", p1rt, "四阶境界榜已解锁", 26, UiTheme.Hex(0xE4FFF6), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)p1t.transform);

                var p2 = UiKit.CreatePill("GradTag2", scrt, UiTheme.Hex(0x163A4C), UiTheme.ChampagneGold, 1.4f);
                var p2rt = UiKit.AnchorTopLeft((RectTransform)p2.transform, 330f, 98f, 260f, 50f);
                var p2t = UiKit.CreateText("T", p2rt, "每周20人冲榜", 26, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)p2t.transform);
            }

            // 3. 精炼区标题 + 7 步三槽扫描卡列表（左图标圆章 + 中短标/进度/货币图标胶囊 + 右操作钮）
            var secHdr = UiKit.CreateText("GoalSecHdr", prt, "◆  7 步成长礼  ◆", 26, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)secHdr.transform, 294f, 600f, 38f);

            var listWell = UiKit.CreateRoundedPanel("GoalListWell", prt, UiTheme.Hex(0xDFDAC8), UiTheme.PanelBorder, 20, 1.8f);
            var lwRt = (RectTransform)listWell.transform;
            lwRt.anchorMin = Vector2.zero;
            lwRt.anchorMax = Vector2.one;
            lwRt.offsetMin = new Vector2(32f, 124f);
            lwRt.offsetMax = new Vector2(-32f, -340f);

            var goals = CatchupLiveOpsService.EvaluateAllGoals(pd);
            const float rowH = 160f;
            const float rowGap = 12f;
            float totalH = goals.Count * (rowH + rowGap) + 12f;

            var (_, _, content) = UiKit.CreateManualScrollView("GoalScroll", lwRt, 10f, 10f, 10f, 10f, totalH);
            float cardW = 892f;

            for (int i = 0; i < goals.Count; i++)
            {
                var g = goals[i];
                var def = g.Def;
                Color bg = g.CanClaim ? UiTheme.Hex(0xFFF3D4) : (g.Claimed ? UiTheme.Hex(0xE8E4D8) : UiTheme.Hex(0xFAF7EE));
                Color bd = g.CanClaim ? UiTheme.Gold : UiTheme.PanelBorderSoft;

                var row = UiKit.CreateRoundedPanel($"GoalRow_{i}", content, bg, bd, 18, g.CanClaim ? 2.6f : 1.6f);
                var rrt = (RectTransform)row.transform;
                rrt.anchorMin = new Vector2(0.5f, 1f);
                rrt.anchorMax = new Vector2(0.5f, 1f);
                rrt.pivot = new Vector2(0.5f, 1f);
                rrt.anchoredPosition = new Vector2(0f, -(6f + i * (rowH + rowGap)));
                rrt.sizeDelta = new Vector2(cardW, rowH);

                // 槽位 1：左侧主题图标圆章 + 步数编号角标
                var med = UiKit.CreateImage("StepMed", rrt, Color.white);
                med.sprite = UiSprites.Circle(
                    g.Claimed ? UiTheme.Hex(0xDCE8E0) : (g.CanClaim ? UiTheme.Hex(0xFFF0C4) : UiTheme.Hex(0xF1EBDA)),
                    g.Claimed ? UiTheme.Hex(0x5CA484) : (g.CanClaim ? UiTheme.Gold : UiTheme.ChampagneGold),
                    2.2f, 96);
                var medRt = UiKit.AnchorTopLeft((RectTransform)med.transform, 16f, 34f, 92f, 92f);

                string iconPath = i < StepIcons.Length ? StepIcons[i] : "images/ui/icon/icon_home_battle.png";
                var ic = UiKit.CreateSpriteImage("StepIcon", medRt, iconPath, preserveAspect: true);
                UiKit.Stretch((RectTransform)ic.transform, 12, 12, 12, 12);
                if (g.Claimed) ic.color = new Color(1f, 1f, 1f, 0.72f);

                var numDot = UiKit.CreateImage("StepNum", rrt, Color.white);
                numDot.sprite = UiSprites.Circle(g.Claimed ? UiTheme.Hex(0x2D7E5F) : UiTheme.Hex(0x163A42), UiTheme.ChampagneGold, 1.6f, 40);
                var numRt = UiKit.AnchorTopLeft((RectTransform)numDot.transform, 10f, 22f, 38f, 38f);
                var numTxt = UiKit.CreateText("N", numRt, (i + 1).ToString(), 26, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)numTxt.transform);

                // 槽位 2（上）：短目标标题（≤8字）+ 紧贴进度条与数值
                string shortTitle = i < StepShortTitles.Length ? StepShortTitles[i] : def.Title;
                var tLbl = UiKit.CreateText("Title", rrt, shortTitle, 28,
                    g.Claimed ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)tLbl.transform, 122f, 14f, 380f, 40f);

                string progStr = def.Target >= 1000
                    ? $"{RankCloudService.FormatPower(Math.Min(g.Current, g.Target))}/{RankCloudService.FormatPower(g.Target)}"
                    : $"{Math.Min(g.Current, g.Target)}/{g.Target}";
                var pLbl = UiKit.CreateText("Prog", rrt, progStr, 26, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopLeft((RectTransform)pLbl.transform, 496f, 16f, 196f, 36f);

                float r = Mathf.Clamp01(g.Current / (float)Mathf.Max(1, g.Target));
                var gTrack = UiKit.CreateRoundedPanel("Track", rrt, UiTheme.TrackBg, Color.clear, 8, 0f);
                var gTrkRt = UiKit.AnchorTopLeft((RectTransform)gTrack.transform, 122f, 62f, 570f, 14f);
                if (r > 0.005f)
                {
                    var gFill = UiKit.CreateRoundedPanel("Fill", gTrkRt, g.CanClaim || g.Claimed ? UiTheme.Gold : UiTheme.TrackFill, Color.clear, 8, 0f);
                    UiKit.AnchorTopLeft((RectTransform)gFill.transform, 0f, 0f, Mathf.Max(14f, 570f * r), 14f);
                }

                // 槽位 2（下）：图形化货币图标 + 紧凑数值胶囊（0 纯文字「奖励：xxx×N」）
                BuildRewardChipsRow(
                    rrt,
                    122f,
                    90f,
                    def.Lingyu,
                    def.Tickets,
                    def.UniversalShards,
                    def.Exp,
                    def.Coins,
                    dimmed: g.Claimed,
                    darkSurface: false);

                // 槽位 3：右侧高对比状态/直达按钮
                int capIdx = i;
                if (g.Claimed)
                {
                    var done = UiKit.CreateText("Done", rrt, "✓ 已领", 26, UiTheme.TextPositive, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTopRight((RectTransform)done.transform, 18f, 52f, 158f, 54f);
                }
                else if (g.CanClaim)
                {
                    var btn = UiKit.CreateWarmGoldCtaButton($"ClaimGoal_{i}", rrt, "领取", 158f, 70f, () =>
                    {
                        var got = pd.ClaimCatchupGoal(capIdx);
                        if (!got.Any) return;
                        AudioManager.PlayRewardGet();
                        UiKit.ShowToast($"领取成功：{FormatBundle(got)}");
                        rebuild?.Invoke();
                    });
                    UiKit.AnchorTopRight((RectTransform)btn.transform, 18f, 44f, 158f, 70f);
                }
                else
                {
                    var goBtn = UiKit.CreateActionButton($"GoGoal_{i}", rrt, "前往", null, 158f, 68f, "cream", () =>
                    {
                        NavigateToGoal(capIdx, router, close);
                    }, fontSize: 26);
                    UiKit.AnchorTopRight((RectTransform)goBtn.transform, 18f, 45f, 158f, 68f);
                }
            }

            // 4. 底部双快捷入口（统一导回全游唯一「仙灵荣光榜」：左本境分层 / 右仙尊境借灵宠）
            var cohortBtn = UiKit.CreateWarmGoldCtaButton("GoCohortRankBtn", prt, "查看本境排行", 420f, 78f, () =>
            {
                close?.Invoke();
                router?.OpenOverlay(OverlayKind.Rank, "tier");
            }, fontSize: 28);
            UiKit.AnchorBottom((RectTransform)cohortBtn.transform, 24f, 420f, 78f, -226f);

            var assistBtn = UiKit.CreateButton("GoAssistRankBtn", prt, "仙尊榜借灵宠", UiTheme.Hex(0x1B6D5B), Color.white, 28, () =>
            {
                close?.Invoke();
                router?.OpenOverlay(OverlayKind.Rank, "tier:4");
            }, cornerRadius: 22, addLabelOutline: true);
            UiKit.AnchorBottom((RectTransform)assistBtn.transform, 24f, 420f, 78f, 226f);
        }

        private static void BuildBuffTile(RectTransform parent, int colIdx, string iconPath, string metric, string label)
        {
            const float tileW = 280f;
            const float tileH = 104f;
            const float gap = 14f;
            float x = 24f + colIdx * (tileW + gap);

            var tile = UiKit.CreateRoundedPanel($"BuffTile_{colIdx}", parent, UiTheme.Hex(0x13333D, 0.96f), UiTheme.Hex(0x4E837E, 0.72f), 14, 1.5f);
            var trt = UiKit.AnchorTopLeft((RectTransform)tile.transform, x, 72f, tileW, tileH);

            var icBg = UiKit.CreateImage("IcBg", trt, Color.white);
            icBg.sprite = UiSprites.Circle(UiTheme.Hex(0x0A1F26), UiTheme.ChampagneGold, 1.6f, 64);
            var icRt = UiKit.AnchorTopLeft((RectTransform)icBg.transform, 14f, 18f, 68f, 68f);
            var ic = UiKit.CreateSpriteImage("Ic", icRt, iconPath, preserveAspect: true);
            UiKit.Stretch((RectTransform)ic.transform, 9, 9, 9, 9);

            var valTxt = UiKit.CreateText("Val", trt, metric, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)valTxt.transform, 92f, 12f, 178f, 40f);

            var lblTxt = UiKit.CreateText("Lbl", trt, label, 26, UiTheme.Hex(0xB8E8DC), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)lblTxt.transform, 92f, 56f, 178f, 36f);
        }

        /// <summary>
        /// 通用图形化货币奖励胶囊行（供新秀加速、冲榜里程碑宝箱等复用，彻底替代「奖励：灵玉×60·灵宠币×1500」纯文字墙）。
        /// </summary>
        public static void BuildRewardChipsRow(
            RectTransform parent,
            float startX,
            float topY,
            int lingyu,
            int tickets,
            int universalShards,
            int exp,
            int coins,
            bool dimmed,
            bool darkSurface = false)
        {
            var items = new List<(string icon, string amt)>(5);
            if (lingyu > 0) items.Add(("images/ui/icon/currency_lingyu.png", $"×{lingyu:N0}"));
            if (tickets > 0) items.Add(("images/ui/icon/currency_ticket.png", $"×{tickets:N0}"));
            if (universalShards > 0) items.Add(("images/ui/icon/currency_shard.png", $"×{universalShards:N0}"));
            if (exp > 0) items.Add(("images/ui/icon/currency_exp.png", $"×{exp:N0}"));
            if (coins > 0) items.Add(("images/ui/icon/currency_coin.png", $"×{coins:N0}"));

            Color pillBg = darkSurface
                ? UiTheme.Hex(0x13333D, 0.96f)
                : (dimmed ? UiTheme.Hex(0xDDD8C8) : UiTheme.Hex(0xF3EBD8));
            Color pillRim = darkSurface
                ? UiTheme.Hex(0x5B928A, 0.80f)
                : (dimmed ? UiTheme.PanelBorderSoft : UiTheme.ChampagneGold);
            Color txtCol = darkSurface
                ? UiTheme.Hex(0xFFF6DC)
                : (dimmed ? UiTheme.TextDisabled : UiTheme.TextTitle);

            float curX = startX;
            const float chipH = 50f;
            const float gap = 10f;
            for (int i = 0; i < items.Count; i++)
            {
                var (icon, amt) = items[i];
                float chipW = Mathf.Clamp(56f + amt.Length * 18f + 18f, 128f, 224f);
                var pill = UiKit.CreatePill($"RewChip_{i}", parent, pillBg, pillRim, 1.4f);
                var prt = UiKit.AnchorTopLeft((RectTransform)pill.transform, curX, topY, chipW, chipH);

                var ic = UiKit.CreateSpriteImage("Ic", prt, icon, preserveAspect: true);
                var icRt = (RectTransform)ic.transform;
                icRt.anchorMin = icRt.anchorMax = new Vector2(0f, 0.5f);
                icRt.pivot = new Vector2(0f, 0.5f);
                icRt.anchoredPosition = new Vector2(10f, 0f);
                icRt.sizeDelta = new Vector2(36f, 36f);
                if (dimmed) ic.color = new Color(1f, 1f, 1f, 0.65f);

                var txt = UiKit.CreateText("Amt", prt, amt, 26, txtCol, TextAnchor.MiddleLeft, false, true);
                var trt = (RectTransform)txt.transform;
                trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
                trt.pivot = new Vector2(0f, 0.5f);
                trt.anchoredPosition = new Vector2(50f, 0f);
                trt.sizeDelta = new Vector2(chipW - 58f, 38f);

                curX += chipW + gap;
            }
        }

        private static void NavigateToGoal(int idx, IAppRouter router, Action close)
        {
            close?.Invoke();
            if (router == null) return;
            switch (idx)
            {
                case 0:
                case 3:
                    router.OpenHome(PlayerData.Instance.LatestUnlockedChapter);
                    break;
                case 1:
                    router.OpenCodex();
                    break;
                case 2:
                    router.OpenGacha();
                    break;
                case 4:
                    router.OpenSecretRealm();
                    break;
                case 5:
                    router.OpenTower();
                    break;
                default:
                    router.OpenTeam(PlayerData.Instance.ResolveHomeDisplay().StageId);
                    break;
            }
        }

        private static string FormatBundle(RankRewardBundle b)
        {
            var parts = new List<string>(4);
            if (b.Lingyu > 0) parts.Add($"灵玉+{b.Lingyu}");
            if (b.Tickets > 0) parts.Add($"召唤券+{b.Tickets}");
            if (b.UniversalShards > 0) parts.Add($"万能碎片+{b.UniversalShards}");
            if (b.Exp > 0) parts.Add($"经验+{b.Exp}");
            if (b.Coins > 0) parts.Add($"灵宠币+{b.Coins}");
            return string.Join(" ", parts);
        }
    }
}
