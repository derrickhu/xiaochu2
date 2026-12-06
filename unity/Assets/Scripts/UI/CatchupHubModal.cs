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
    /// 老服新客「新秀追赶加速」与「7 日新秀追赶目标」专属 Style A 青玉鎏金弹窗：
    /// - 顶部：实时追赶 Buff 状态卡（+60% 币/经、+25% 回体、+1 秘境、毕业进度条与一次性毕业贺礼）；
    /// - 中部：7 步循序渐进养成目标滚卡（实时进度 + 幂等一键领奖）；
    /// - 底部：双快捷入口直达「新秀同期榜」与「借仙友灵宠助战」。
    /// </summary>
    public static class CatchupHubModal
    {
        public static void Build(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float panelH = Mathf.Min(1400f, actualH - PortraitViewport.TopSafeInsetDesign - PortraitViewport.BottomSafeInsetDesign - 170f);
            const float panelW = 968f;

            var panel = UiKit.CreateRoundedPanel("CatchupHubPanel", root, UiTheme.PanelBg, UiTheme.ChampagneGold, 30, 3.2f, raycast: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 8f, panelW, panelH);
            UiKit.AddShadow(panel, new Color(0.03f, 0.08f, 0.10f, 0.50f), 0f, -10f);

            // 1. 顶部双折耳卷轴标题 + 关闭按钮
            var titleBar = UiKit.CreateSpriteImage("CatchupTitleBar", prt, "images/ui/rank/rank_scroll_hdr.png", preserveAspect: true);
            var titleBarRt = UiKit.AnchorTop((RectTransform)titleBar.transform, -36f, 464f, 94f);
            var titleTxt = UiKit.CreateText("T", titleBarRt, "新秀追赶加速", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)titleTxt.transform, 36, 12, 36, 12);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x09161C), 2.4f);

            var closeBtn = UiKit.CreateButton("CloseCatchupBtn", prt, "×", UiTheme.Hex(0x16333C), UiTheme.PlaqueGoldText, 36, close, cornerRadius: 22, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 20f, 18f, 64f, 64f);

            // 2. 顶部追赶 Buff 状态暗青卡
            bool active = pd.IsCatchupActive;
            bool canGrad = pd.CanClaimCatchupGraduation;
            int cleared = pd.NormalStagesClearedCount();
            int gradTarget = CatchupLiveOpsService.GraduateNormalStages;

            var statusCard = UiKit.CreateRoundedPanel("CatchupStatusCard", prt, UiTheme.ObsidianCard, UiTheme.ChampagneGold, 22, 2.4f);
            var scrt = UiKit.AnchorTop((RectTransform)statusCard.transform, 94f, 900f, 178f);

            if (canGrad)
            {
                var h1 = UiKit.CreateText("H1", scrt, "新秀追赶圆满毕业 · 领毕业贺礼！", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 26f, 22f, 610f, 40f);
                var h2 = UiKit.CreateText("H2", scrt,
                    $"毕业贺礼：灵玉×{CatchupLiveOpsService.GraduationRewardLingyu} · 召唤券×{CatchupLiveOpsService.GraduationRewardTickets} · 灵宠币×{CatchupLiveOpsService.GraduationRewardCoins}",
                    22, UiTheme.Hex(0x98F2D6), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h2.transform, 26f, 72f, 620f, 34f);
                var h3 = UiKit.CreateText("H3", scrt, "全服竞技与每周20人冲榜赛道已为你敞开", 22, UiTheme.Hex(0xCFE4E0), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h3.transform, 26f, 118f, 610f, 32f);

                var claimGradBtn = UiKit.CreateWarmGoldCtaButton("ClaimGradBtn", scrt, "领取贺礼", 204f, 72f, () =>
                {
                    var got = pd.ClaimCatchupGraduation();
                    if (!got.Any) return;
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast($"领取毕业贺礼：灵玉+{got.Lingyu} 召唤券+{got.Tickets} 灵宠币+{got.Coins}");
                    rebuild?.Invoke();
                });
                UiKit.AnchorTopRight((RectTransform)claimGradBtn.transform, 22f, 52f, 204f, 72f);
            }
            else if (active)
            {
                int daysLeft = pd.CatchupDaysLeft;
                var h1 = UiKit.CreateText("H1", scrt, $"萌新灵气追赶生效中 · 剩余 {daysLeft} 天", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 26f, 18f, 680f, 38f);

                var h2 = UiKit.CreateText("H2", scrt, "主线/秘境币经 +60% · 回体提速 25% · 每日秘境 +1 次", 23, UiTheme.Hex(0x98F2D6), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h2.transform, 26f, 64f, 848f, 34f);

                // 毕业进度条（单行齐整零换行）
                float ratio = Mathf.Clamp01(cleared / (float)Mathf.Max(1, gradTarget));
                var track = UiKit.CreateRoundedPanel("GradTrack", scrt, UiTheme.Hex(0x071318, 0.95f), UiTheme.Hex(0x3D6A68, 0.78f), 10, 1.4f);
                var trt = UiKit.AnchorTopLeft((RectTransform)track.transform, 26f, 114f, 470f, 22f);
                if (ratio > 0.005f)
                {
                    var fill = UiKit.CreateRoundedPanel("GradFill", trt, UiTheme.Hex(0x3EC498), Color.clear, 10, 0f);
                    UiKit.AnchorTopLeft((RectTransform)fill.transform, 0f, 0f, Mathf.Max(20f, 470f * ratio), 22f);
                }

                var gTxt = UiKit.CreateText("GradLbl", scrt, $"毕业 {Math.Min(cleared, gradTarget)}/{gradTarget} 关（过6章领大奖）",
                    21, UiTheme.Hex(0xE4F2EE), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)gTxt.transform, 512f, 108f, 372f, 34f);
            }
            else
            {
                var h1 = UiKit.CreateText("H1", scrt, "新秀追赶已圆满毕业", 28, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h1.transform, 26f, 34f, 680f, 40f);
                var h2 = UiKit.CreateText("H2", scrt, "你已站稳山海仙途，可前往每周20人冲榜与通天塔赛季大展身手！", 23, UiTheme.Hex(0x98F2D6), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h2.transform, 26f, 92f, 840f, 40f);
            }

            // 3. 中部标题 + 7 步追赶目标可滚动列表
            var secHdr = UiKit.CreateText("GoalSecHdr", prt, "◆  7 步新秀养成目标（助力快速成型五宠阵容）  ◆", 24, UiTheme.TextTitle, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)secHdr.transform, 286f, 860f, 34f);

            var listWell = UiKit.CreateRoundedPanel("GoalListWell", prt, UiTheme.Hex(0xDFDAC8), UiTheme.PanelBorder, 20, 1.8f);
            var lwRt = (RectTransform)listWell.transform;
            lwRt.anchorMin = Vector2.zero;
            lwRt.anchorMax = Vector2.one;
            lwRt.offsetMin = new Vector2(32f, 128f);
            lwRt.offsetMax = new Vector2(-32f, -330f);

            var goals = CatchupLiveOpsService.EvaluateAllGoals(pd);
            const float rowH = 148f;
            const float rowGap = 12f;
            float totalH = goals.Count * (rowH + rowGap) + 12f;

            var (_, _, content) = UiKit.CreateManualScrollView("GoalScroll", lwRt, 10f, 10f, 10f, 10f, totalH);
            float cardW = 876f;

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

                // 左侧步骤徽章
                var tag = UiKit.CreatePill("DayTag", rrt, g.Claimed ? UiTheme.Hex(0x528E6E) : UiTheme.Hex(0x163A42), UiTheme.ChampagneGold, 1.4f);
                var tagRt = UiKit.AnchorTopLeft((RectTransform)tag.transform, 18f, 16f, 92f, 34f);
                var tagTxt = UiKit.CreateText("T", tagRt, def.DayTag, 21, UiTheme.Hex(0xFFF9E6), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tagTxt.transform);

                var tLbl = UiKit.CreateText("Title", rrt, $"{def.Title} · {def.Desc}", 24,
                    g.Claimed ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)tLbl.transform, 120f, 14f, 558f, 38f);

                var rewTxt = UiKit.CreateText("Rew", rrt, FormatGoalRewards(def), 22,
                    g.Claimed ? UiTheme.TextDisabled : UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)rewTxt.transform, 20f, 58f, 650f, 34f);

                // 进度条
                float r = Mathf.Clamp01(g.Current / (float)Mathf.Max(1, g.Target));
                var gTrack = UiKit.CreateRoundedPanel("Track", rrt, UiTheme.TrackBg, Color.clear, 10, 0f);
                var gTrkRt = UiKit.AnchorTopLeft((RectTransform)gTrack.transform, 20f, 104f, 430f, 22f);
                if (r > 0.005f)
                {
                    var gFill = UiKit.CreateRoundedPanel("Fill", gTrkRt, g.CanClaim || g.Claimed ? UiTheme.Gold : UiTheme.TrackFill, Color.clear, 10, 0f);
                    UiKit.AnchorTopLeft((RectTransform)gFill.transform, 0f, 0f, Mathf.Max(20f, 430f * r), 22f);
                }

                string progStr = def.Target >= 1000
                    ? $"{RankCloudService.FormatPower(Math.Min(g.Current, g.Target))} / {RankCloudService.FormatPower(g.Target)}"
                    : $"{Math.Min(g.Current, g.Target)} / {g.Target}";
                var pLbl = UiKit.CreateText("Prog", rrt, progStr, 21, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)pLbl.transform, 464f, 98f, 204f, 34f);

                int capIdx = i;
                if (g.Claimed)
                {
                    var done = UiKit.CreateText("Done", rrt, "✓ 已领取", 25, UiTheme.TextPositive, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTopRight((RectTransform)done.transform, 20f, 48f, 162f, 52f);
                }
                else if (g.CanClaim)
                {
                    var btn = UiKit.CreateWarmGoldCtaButton($"ClaimGoal_{i}", rrt, "领取", 162f, 68f, () =>
                    {
                        var got = pd.ClaimCatchupGoal(capIdx);
                        if (!got.Any) return;
                        AudioManager.PlayRewardGet();
                        UiKit.ShowToast($"目标达成：{FormatBundle(got)}");
                        rebuild?.Invoke();
                    });
                    UiKit.AnchorTopRight((RectTransform)btn.transform, 20f, 40f, 162f, 68f);
                }
                else
                {
                    var lockBtn = UiKit.CreateButton($"PendingGoal_{i}", rrt, "未达成", UiTheme.DisabledBg, UiTheme.TextSub, 24, () =>
                    {
                        UiKit.ShowToast($"达成【{def.Desc}】即可领取");
                    }, cornerRadius: 18, addLabelOutline: false);
                    UiKit.AnchorTopRight((RectTransform)lockBtn.transform, 20f, 41f, 162f, 66f);
                }
            }

            // 4. 底部双快捷入口（统一导回全游唯一「仙灵荣光榜」：左看自己所在境界分层 / 右看最高仙尊境借王牌灵宠助战，彻底消除两套排行割裂感！）
            var cohortBtn = UiKit.CreateWarmGoldCtaButton("GoCohortRankBtn", prt, "查看本境排行", 420f, 78f, () =>
            {
                close?.Invoke();
                router?.OpenOverlay(OverlayKind.Rank, "tier");
            }, fontSize: 28);
            UiKit.AnchorBottom((RectTransform)cohortBtn.transform, 26f, 420f, 78f, -226f);

            var assistBtn = UiKit.CreateButton("GoAssistRankBtn", prt, "仙尊榜借灵宠", UiTheme.Hex(0x1B6D5B), Color.white, 28, () =>
            {
                close?.Invoke();
                router?.OpenOverlay(OverlayKind.Rank, "tier:4");
            }, cornerRadius: 22, addLabelOutline: true);
            UiKit.AnchorBottom((RectTransform)assistBtn.transform, 26f, 420f, 78f, 226f);
        }

        private static string FormatGoalRewards(CatchupGoalDef d)
        {
            var parts = new List<string>(4);
            if (d.Lingyu > 0) parts.Add($"灵玉×{d.Lingyu}");
            if (d.Tickets > 0) parts.Add($"召唤券×{d.Tickets}");
            if (d.UniversalShards > 0) parts.Add($"万能碎片×{d.UniversalShards}");
            if (d.Exp > 0) parts.Add($"经验×{d.Exp}");
            if (d.Coins > 0) parts.Add($"灵宠币×{d.Coins}");
            return "奖励：" + string.Join(" · ", parts);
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
