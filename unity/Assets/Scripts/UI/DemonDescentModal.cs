using System;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 限时「魔神降临」高难首领副本主浮窗（Tier-0 4× 玄黑鎏金雕版）：
    /// - 3 位觉醒 UR 魔神首领切页（玄冰龙皇 / 焚天魔将 / 混沌骨狐），即时预览先制机关与破局对策
    /// - 双档难度（初阶 / 绝狱）+ 首通限定 UR 碎片与灵玉奖励区 + 最佳极速回合认证
    /// - 支持一键跳转「编队配队」（直接联动本关克制一键配队）或直接「立即降临出战」
    /// </summary>
    public static class DemonDescentModal
    {
        private static int _selectedBossIdx;
        private static int _selectedTier = 1;
        private static bool _showingSpeedboard;

        public static void SelectForAudit(int bossIdx = 1, int tier = 1, bool speedboard = false)
        {
            _selectedBossIdx = Mathf.Clamp(bossIdx, 0, DemonDescentService.Bosses.Length - 1);
            _selectedTier = Mathf.Clamp(tier, 1, 2);
            _showingSpeedboard = speedboard;
        }

        public static void Build(RectTransform holder, IAppRouter router, string arg, Action close, Action rebuild)
        {
            if (holder == null) return;
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            if (!string.IsNullOrEmpty(arg))
            {
                if (string.Equals(arg, "speedboard", StringComparison.OrdinalIgnoreCase))
                {
                    _showingSpeedboard = true;
                }
                else
                {
                    _showingSpeedboard = false;
                    for (int i = 0; i < DemonDescentService.Bosses.Length; i++)
                    {
                        if (string.Equals(DemonDescentService.Bosses[i].Id, arg, StringComparison.Ordinal))
                        {
                            _selectedBossIdx = i;
                            break;
                        }
                    }
                }
            }

            _selectedBossIdx = Mathf.Clamp(_selectedBossIdx, 0, DemonDescentService.Bosses.Length - 1);
            var boss = DemonDescentService.Bosses[_selectedBossIdx];
            _selectedTier = Mathf.Clamp(_selectedTier, 1, DemonDescentService.Tiers.Length);
            if (!DemonDescentService.IsTierUnlocked(pd, boss.Id, _selectedTier))
            {
                _selectedTier = 1;
            }

            var tierDef = DemonDescentService.GetTier(_selectedTier);
            bool tierUnlocked = DemonDescentService.IsTierUnlocked(pd, boss.Id, tierDef.Tier);
            bool firstCleared = pd.IsDescentFirstCleared(boss.Id, tierDef.Tier);
            int bestTurns = pd.BestDescentTurns(boss.Id, tierDef.Tier);
            bool speedMedal = pd.HasDescentSpeedMedal(boss.Id, tierDef.Tier);
            int runsLeft = pd.DescentRunsLeft;
            int scaleCh = DemonDescentService.ResolveScaleChapter(tierDef.Tier, pd.ClearedChapterCount);
            string counterEl = db.CounterElementOf(boss.Element);
            string stageKey = DemonDescentService.EntryKey(boss.Id, tierDef.Tier);
            var preemptive = DemonDescentService.ResolveDescentBossPreemptive(stageKey);
            var rewardPet = db.GetPet(boss.RewardPetId);
            string rewardPetName = rewardPet != null ? rewardPet.Name : "限定灵宠";

            const float cardW = 996f;
            const float cardH = 1270f;
            var card = UiKit.CreateFlagshipModalFrame("DescentCard", holder, "obsidian", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, -8f, cardW, cardH);

            if (_showingSpeedboard)
            {
                BuildSpeedboardContent(crt, boss, tierDef, bestTurns, speedMedal, pd, db, router, close, rebuild);
                return;
            }

            // 左上对称「极速战报」入口钮（直通大神速通阵容与一键抄作业）
            var spdBtn = UiKit.CreateActionButton(
                "SpeedboardBtn",
                crt,
                "极速战报",
                null,
                180f,
                62f,
                "obsidian",
                () =>
                {
                    _showingSpeedboard = true;
                    rebuild?.Invoke();
                },
                enabled: true,
                fontSize: 30);
            UiKit.AnchorTopLeft((RectTransform)spdBtn.transform, 24f, 28f, 180f, 62f);

            // 1. 顶栏标题 + 副标题 + 圆形青玉关闭钮 + 鎏金分隔线（暖宣白底上采用深青墨高对比字色，CR > 8.5）
            var titleTxt = UiKit.CreateText("Title", crt, "◆ 魔神降临 ◆", 44, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)titleTxt.transform, 18f, 520f, 54f);
            UiKit.AddShadow(titleTxt, new Color(1f, 0.98f, 0.92f, 0.72f), 0f, -1.5f);

            var subTxt = UiKit.CreateText("Sub", crt, "高难首领挑战 · 首通必得限定 UR 碎片", 30, UiTheme.Hex(0x2B4C56), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)subTxt.transform, 78f, 660f, 38f);

            var closeBtnImg = UiKit.CreateImage("CloseBtn", crt, Color.white, raycast: true);
            closeBtnImg.sprite = UiSprites.Circle(UiTheme.Hex(0x132C35, 0.96f), UiTheme.Hex(0xE8C87A), 2.6f, 72);
            var closeRt = UiKit.AnchorTopRight((RectTransform)closeBtnImg.transform, 24f, 24f, 72f, 72f);
            var closeX = UiKit.CreateText("X", closeRt, "×", 40, UiTheme.Hex(0xFFF4D4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)closeX.transform);
            var cBtn = closeBtnImg.gameObject.AddComponent<Button>();
            cBtn.targetGraphic = closeBtnImg;
            cBtn.transition = Selectable.Transition.None;
            closeBtnImg.gameObject.AddComponent<PressScaleFeedback>();
            cBtn.onClick.AddListener(() => { AudioManager.PlayUiBack(); close?.Invoke(); });

            var topDiv = UiKit.CreateImage("TopDiv", crt, UiTheme.Hex(0xE2BA64, 0.42f));
            topDiv.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTop((RectTransform)topDiv.transform, 126f, 884f, 2f);

            // 2. 六位全五行觉醒魔神 2×3 精工切页矩阵（玄冰龙皇/焚天魔将/混沌骨狐/锋芒剑姬/后土神麒/归墟玄鲸）
            const float tabW = 296f;
            const float tabH = 88f;
            const float tabGapX = 14f;
            const float tabGapY = 10f;
            float tabsTotalW = tabW * 3f + tabGapX * 2f;
            float tabStartX = (cardW - tabsTotalW) * 0.5f;

            for (int i = 0; i < DemonDescentService.Bosses.Length; i++)
            {
                var b = DemonDescentService.Bosses[i];
                bool sel = i == _selectedBossIdx;
                bool hasFirst = false;
                for (int t = 0; t < DemonDescentService.Tiers.Length; t++)
                {
                    int tn = DemonDescentService.Tiers[t].Tier;
                    if (DemonDescentService.IsTierUnlocked(pd, b.Id, tn) && !pd.IsDescentFirstCleared(b.Id, tn))
                    {
                        hasFirst = true;
                        break;
                    }
                }
                int capIdx = i;
                int row = i / 3;
                int col = i % 3;

                var tabBg = UiKit.CreateRoundedPanel(
                    $"BossTab_{i}",
                    crt,
                    sel ? UiTheme.Hex(0x2E1622, 0.96f) : UiTheme.Hex(0x0D2028, 0.90f),
                    sel ? UiTheme.Hex(0xFFE282) : UiTheme.Hex(0xC8A860, 0.55f),
                    radius: 18,
                    borderWidth: sel ? 3.0f : 1.6f,
                    raycast: true);
                var trt = UiKit.AnchorTopLeft((RectTransform)tabBg.transform,
                    tabStartX + col * (tabW + tabGapX),
                    138f + row * (tabH + tabGapY),
                    tabW, tabH);
                var tBtn = tabBg.gameObject.AddComponent<Button>();
                tBtn.targetGraphic = tabBg;
                tBtn.transition = Selectable.Transition.None;
                tabBg.gameObject.AddComponent<PressScaleFeedback>();
                tBtn.onClick.AddListener(() =>
                {
                    if (_selectedBossIdx == capIdx) return;
                    AudioManager.PlayUiTab();
                    _selectedBossIdx = capIdx;
                    rebuild?.Invoke();
                });

                Color bCol = UiTheme.ElementColor(b.Element);
                var ring = UiKit.CreateImage("AvatarRing", trt, Color.white);
                ring.sprite = UiSprites.Circle(UiTheme.Hex(0x09161D, 0.96f), sel ? UiTheme.Hex(0xFFE282) : bCol, 2.4f, 72);
                var rrt = UiKit.AnchorTopLeft((RectTransform)ring.transform, 10f, 10f, 68f, 68f);

                var av = UiKit.CreateSpriteImage("Avatar", rrt, AssetLoader.PetAvatarPath(b.RewardPetId), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)av.transform, 0f, 0f, 58f, 58f);

                var bodyCol = UiKit.CreateRect("TabBody", trt);
                UiKit.AnchorTopLeft(bodyCol, 86f, 8f, 200f, 72f);

                string shortName = db.GetPet(b.RewardPetId)?.Name ?? b.Name;
                var nTxt = UiKit.CreateText("Name", bodyCol, shortName, 30,
                    sel ? UiTheme.Hex(0xFFF6D6) : UiTheme.Hex(0xDCEAE8), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)nTxt.transform, 0f, 0f, 198f, 36f);

                string statusStr = $"{BalanceDatabase.ElementName(b.Element)} · {(hasFirst ? "首通" : "已破")}";
                var sTxt = UiKit.CreateText("Status", bodyCol, statusStr, 30,
                    hasFirst ? UiTheme.Hex(0xFFB46E) : UiTheme.Hex(0x7CECC4), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)sTxt.transform, 0f, 36f, 198f, 34f);
            }

            // 3. 中央觉醒魔神展示与先制破局情报舱（916×404）
            var showcase = UiKit.CreateRoundedPanel(
                "BossShowcase",
                crt,
                UiTheme.Hex(0x0A1A22, 0.95f),
                UiTheme.Hex(0xE0BE70, 0.80f),
                radius: 24,
                borderWidth: 2.2f);
            var scrt = UiKit.AnchorTop((RectTransform)showcase.transform, 338f, 916f, 404f);

            // 左侧觉醒魔神立绘展台
            var artCol = UiKit.CreateRect("BossArtCol", scrt);
            UiKit.AnchorTopLeft(artCol, 18f, 16f, 288f, 388f);

            Color bossCol = UiTheme.Hex(boss.AccentHex);
            var bossAura = UiKit.CreateImage("BossAura", artCol, new Color(bossCol.r, bossCol.g, bossCol.b, 0.36f));
            bossAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)bossAura.transform, 0f, 16f, 280f, 280f);

            var bossImg = UiKit.CreateSpriteImage("BossPortrait", artCol, boss.BossSpritePath, preserveAspect: true);
            UiKit.AnchorTop((RectTransform)bossImg.transform, 4f, 276f, 326f);

            var scalePill = UiKit.CreatePill("ScalePill", artCol, UiTheme.Hex(0x160D14, 0.94f), UiTheme.Hex(0xE8C474, 0.82f), 1.8f);
            var sprt = UiKit.AnchorBottom((RectTransform)scalePill.transform, 4f, 282f, 48f);
            var scaleTxt = UiKit.CreateText("ScaleTxt", sprt, $"{BalanceDatabase.ElementName(boss.Element)}首领 · 第{scaleCh}章",
                30, UiTheme.Hex(0xFFF0C6), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)scaleTxt.transform, 10, 2, 10, 2);

            // 右侧战绩 + 先制机关 + 流派克制情报
            var intelCol = UiKit.CreateRect("BossIntelCol", scrt);
            UiKit.AnchorTopLeft(intelCol, 320f, 18f, 576f, 384f);

            var bTitle = UiKit.CreateText("BossName", intelCol, boss.Name, 38, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)bTitle.transform, 0f, 2f, 572f, 48f);

            string recordText = speedMedal
                ? $"极速认证达成 · 最佳 {bestTurns} 回合"
                : (bestTurns > 0
                    ? $"最佳 {bestTurns} 回合 · {tierDef.SpeedTurnLimit}回合内极速认证"
                    : $"尚未破关 · {tierDef.SpeedTurnLimit}回合内获极速认证");
            var recPill = UiKit.CreatePill(
                "RecordPill",
                intelCol,
                speedMedal ? UiTheme.Hex(0x16342A, 0.94f) : UiTheme.Hex(0x11252F, 0.92f),
                speedMedal ? UiTheme.Hex(0x70F0C2, 0.88f) : UiTheme.Hex(0xC9AC6B, 0.72f),
                1.8f);
            var rprt = UiKit.AnchorTopLeft((RectTransform)recPill.transform, 0f, 58f, 568f, 48f);
            var recTxt = UiKit.CreateText("RecTxt", rprt, recordText, 30,
                speedMedal ? UiTheme.Hex(0x8CF6D0) : UiTheme.Hex(0xFFE8A4), TextAnchor.MiddleLeft, false, true);
            UiKit.Stretch((RectTransform)recTxt.transform, 16, 2, 16, 2);

            // 首领先制机关警示框
            var preBox = UiKit.CreateRoundedPanel("PreemptiveBox", intelCol, UiTheme.Hex(0x211119, 0.94f), UiTheme.Hex(0xF08462, 0.78f), 16, 2.0f);
            var pbrt = UiKit.AnchorTopLeft((RectTransform)preBox.transform, 0f, 120f, 568f, 138f);

            string preTitle = preemptive != null ? preemptive.Title : boss.PreemptiveTitleT1;
            string preTip = preemptive != null ? preemptive.CounterTip : boss.CounterSummary;
            var preHdr = UiKit.CreateText("PreHdr", pbrt, $"首领先制 · {preTitle}", 30, UiTheme.Hex(0xFFAE88), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)preHdr.transform, 16f, 10f, 536f, 38f);

            var preBody = UiKit.CreateText("PreTip", pbrt, preTip, 30, UiTheme.Hex(0xFFF3DC), TextAnchor.UpperLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)preBody.transform, 16f, 52f, 536f, 78f);

            // 克制与推荐流派提示框（T0 雕花玄翠内槽）
            var ctrBox = UiKit.CreateT0Panel("CounterBox", intelCol, UiKit.T0InlayJadePath, raycast: false, targetW: 568f, targetH: 98f);
            var cbrt = UiKit.AnchorTopLeft((RectTransform)ctrBox.transform, 0f, 272f, 568f, 98f);

            var ctrLine1 = UiKit.CreateText("CtrL1", cbrt,
                $"{BalanceDatabase.ElementName(counterEl)}系克制 ×1.75 · 今日奖励余 {runsLeft}/{DemonDescentService.DailyRewardCap} 次",
                30, UiTheme.Hex(0x8CF2D0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)ctrLine1.transform, 16f, 10f, 536f, 38f);

            var ctrLine2 = UiKit.CreateText("CtrL2", cbrt, boss.RecommendStyle, 30, UiTheme.Hex(0xFFE698), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)ctrLine2.transform, 16f, 52f, 536f, 38f);

            // 4. 三档难度立体浮雕按钮（初阶 / 绝狱 / 天元，等宽严齐 916px 情报舱与战利品舱）
            int tierCount = Math.Max(1, DemonDescentService.Tiers.Length);
            const float tierRowX = 40f;
            const float tierRowW = 916f;
            const float tierGap = 17f;
            float tierBtnW = (tierRowW - tierGap * (tierCount - 1)) / tierCount;
            for (int t = 0; t < tierCount; t++)
            {
                var td = DemonDescentService.Tiers[t];
                bool sel = td.Tier == _selectedTier;
                bool unl = DemonDescentService.IsTierUnlocked(pd, boss.Id, td.Tier);
                bool tCleared = pd.IsDescentFirstCleared(boss.Id, td.Tier);
                int capTier = td.Tier;
                int capUnlockCh = td.UnlockChapter;
                string shortTier = td.Name.Replace("降临·", "");
                string label = !unl
                    ? $"{shortTier}·{td.UnlockChapter}章解锁"
                    : (tCleared ? $"{shortTier}·已首通" : td.Name);

                var tBtn = UiKit.CreateActionButton(
                    $"TierBtn_{td.Tier}",
                    crt,
                    label,
                    null,
                    tierBtnW,
                    78f,
                    sel ? "gold" : "obsidian",
                    () =>
                    {
                        if (!unl)
                        {
                            AudioManager.PlayErrorDenied();
                            string lockMsg = capTier >= 3
                                ? $"通关绝狱或第 {capUnlockCh} 章解锁天元难度"
                                : (capTier == 2 ? $"通关初阶或第 {capUnlockCh} 章解锁绝狱难度" : "通关第 1 章解锁魔神降临");
                            UiKit.ShowToast(lockMsg);
                            return;
                        }
                        if (_selectedTier == capTier) return;
                        AudioManager.PlayUiTab();
                        _selectedTier = capTier;
                        rebuild?.Invoke();
                    },
                    enabled: true,
                    fontSize: 30);
                if (!unl && tBtn.targetGraphic != null)
                {
                    tBtn.targetGraphic.color = new Color(0.76f, 0.78f, 0.82f, 0.88f);
                }
                UiKit.AnchorTopLeft((RectTransform)tBtn.transform, tierRowX + t * (tierBtnW + tierGap), 756f, tierBtnW, 76f);
            }

            // 5. 战利品陈列舱（T0 雕花玄翠内槽 916×224）
            var lootTray = UiKit.CreateT0Panel("LootTray", crt, UiKit.T0InlayJadePath, raycast: false, targetW: 916f, targetH: 224f);
            var lrt = UiKit.AnchorTop((RectTransform)lootTray.transform, 848f, 916f, 224f);

            var lootHdr = UiKit.CreateText("LootHdr", lrt, "◆ 挑战奖励", 30, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)lootHdr.transform, 20f, 12f, 240f, 38f);

            var lootSub = UiKit.CreateText("LootSub", lrt,
                firstCleared ? "首通已领 · 胜利仍可获日常战利品" : "首通必得限定 UR 碎片与大额灵玉",
                30, firstCleared ? UiTheme.Hex(0x8AE8C8) : UiTheme.Hex(0xFFB870), TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)lootSub.transform, 20f, 12f, 600f, 38f);

            BuildLootCard(lrt, 18f, 60f, 282f, 148f,
                AssetLoader.PetAvatarPath(boss.RewardPetId),
                rewardPetName,
                firstCleared ? "首通已领" : $"碎片 ×{tierDef.FirstClearShards}",
                highlight: !firstCleared);

            BuildLootCard(lrt, 317f, 60f, 282f, 148f,
                firstCleared ? "images/ui/icon/currency_coin.png" : "images/ui/icon/currency_lingyu.png",
                firstCleared ? "灵宠币" : "首通灵玉",
                firstCleared ? $"+{tierDef.RepeatCoins}" : $"+{tierDef.FirstClearLingyu}",
                highlight: !firstCleared);

            int essenceAmt = EndgameImprintService.ComputeDescentEssence(tierDef.Tier, !firstCleared);
            BuildLootCard(lrt, 616f, 60f, 282f, 148f,
                "images/ui/icon/currency_shard.png",
                "化境玄晶",
                $"+{essenceAmt}",
                highlight: true);

            // 6. 底部对称浮雕双操作栏（左：一键配队备战 | 右：立即降临出战）
            void LaunchDescent(bool goTeamFirst)
            {
                if (!tierUnlocked)
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast($"请先通关第 {tierDef.UnlockChapter} 章解锁魔神降临");
                    return;
                }
                if (pd.Team.Count == 0)
                {
                    UiKit.ShowToast("请先至少上阵 1 只灵宠");
                    return;
                }
                var stage = DemonDescentService.BuildAndRegisterDescentStage(boss.Id, tierDef.Tier, pd.ClearedChapterCount, db);
                var ctx = new BattleLaunchContext
                {
                    Mode = "descent",
                    StageId = stage.Id,
                    DescentBossId = boss.Id,
                    DescentTier = tierDef.Tier,
                };
                close?.Invoke();
                if (goTeamFirst) router?.OpenTeam(stage.Id, ctx);
                else router?.OpenBattle(ctx);
            }

            var teamBtn = UiKit.CreateActionButton(
                "DescentTeamBtn",
                crt,
                "配队备战",
                null,
                340f,
                104f,
                "obsidian",
                () => LaunchDescent(goTeamFirst: true),
                enabled: tierUnlocked,
                fontSize: 34);
            UiKit.AnchorBottomLeft((RectTransform)teamBtn.transform, 40f, 28f, 340f, 104f);

            string battleLabel = tierUnlocked
                ? (firstCleared ? "再次挑战魔神" : "立即降临出战")
                : $"通关第{tierDef.UnlockChapter}章解锁";
            var fightBtn = UiKit.CreateActionButton(
                "DescentFightBtn",
                crt,
                battleLabel,
                null,
                552f,
                104f,
                "gold",
                () => LaunchDescent(goTeamFirst: false),
                enabled: tierUnlocked,
                fontSize: 38);
            UiKit.AnchorBottomRight((RectTransform)fightBtn.transform, 40f, 28f, 552f, 104f);
        }

        private static void BuildLootCard(
            RectTransform parent, float x, float topY, float w, float h,
            string iconPath, string title, string value, bool highlight)
        {
            var box = UiKit.CreateRoundedPanel(
                "LootCard",
                parent,
                highlight ? UiTheme.Hex(0x231A10, 0.96f) : UiTheme.Hex(0x09161E, 0.94f),
                highlight ? UiTheme.Hex(0xF6CF70, 0.90f) : UiTheme.Hex(0xB89B5E, 0.52f),
                16,
                highlight ? 2.2f : 1.6f);
            var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, x, topY, w, h);

            var icRing = UiKit.CreateImage("IcRing", brt, Color.white);
            icRing.sprite = UiSprites.Circle(UiTheme.Hex(0x0E222C, 0.95f), highlight ? UiTheme.Hex(0xFFE080) : UiTheme.Hex(0xC9AC6B, 0.72f), 2.0f, 80);
            var rrt = UiKit.AnchorTopLeft((RectTransform)icRing.transform, 14f, (h - 82f) * 0.5f, 82f, 82f);

            var ic = UiKit.CreateSpriteImage("Ic", rrt, iconPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, 68f, 68f);

            var col = UiKit.CreateRect("LootCol", brt);
            UiKit.AnchorTopLeft(col, 106f, 24f, w - 116f, h - 48f);

            var tTxt = UiKit.CreateText("Name", col, title, 30, UiTheme.Hex(0xE8F3F0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)tTxt.transform, 0f, 4f, w - 116f, 40f);

            var vTxt = UiKit.CreateText("Val", col, value, 30,
                highlight ? UiTheme.Hex(0xFFE07A) : UiTheme.Hex(0x90EBD0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)vTxt.transform, 0f, 52f, w - 116f, 40f);
        }

        private static void BuildSpeedboardContent(
            RectTransform crt,
            DemonDescentBossDef boss,
            DemonDescentTierDef tierDef,
            int bestTurns,
            bool speedMedal,
            PlayerData pd,
            BalanceDatabase db,
            IAppRouter router,
            Action close,
            Action rebuild)
        {
            var backBtn = UiKit.CreateActionButton(
                "BackBossBtn",
                crt,
                "返回首领",
                null,
                180f,
                62f,
                "obsidian",
                () =>
                {
                    _showingSpeedboard = false;
                    rebuild?.Invoke();
                },
                enabled: true,
                fontSize: 30);
            UiKit.AnchorTopLeft((RectTransform)backBtn.transform, 24f, 28f, 180f, 62f);

            var titleTxt = UiKit.CreateText("Title", crt, "◆ 极速战报 ◆", 44, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)titleTxt.transform, 18f, 520f, 54f);
            UiKit.AddShadow(titleTxt, new Color(1f, 0.98f, 0.92f, 0.72f), 0f, -1.5f);

            var subTxt = UiKit.CreateText("Sub", crt, $"{boss.Name} · 极速通关阵容一键复刻", 30, UiTheme.Hex(0x2B4C56), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)subTxt.transform, 78f, 660f, 38f);

            var closeBtnImg = UiKit.CreateImage("CloseBtn", crt, Color.white, raycast: true);
            closeBtnImg.sprite = UiSprites.Circle(UiTheme.Hex(0x132C35, 0.96f), UiTheme.Hex(0xE8C87A), 2.6f, 72);
            var closeRt = UiKit.AnchorTopRight((RectTransform)closeBtnImg.transform, 24f, 24f, 72f, 72f);
            var closeX = UiKit.CreateText("X", closeRt, "×", 40, UiTheme.Hex(0xFFF4D4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)closeX.transform);
            var cBtn = closeBtnImg.gameObject.AddComponent<Button>();
            cBtn.targetGraphic = closeBtnImg;
            cBtn.transition = Selectable.Transition.None;
            closeBtnImg.gameObject.AddComponent<PressScaleFeedback>();
            cBtn.onClick.AddListener(() => { _showingSpeedboard = false; AudioManager.PlayUiBack(); close?.Invoke(); });

            var topDiv = UiKit.CreateImage("TopDiv", crt, UiTheme.Hex(0xE2BA64, 0.42f));
            topDiv.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTop((RectTransform)topDiv.transform, 126f, 884f, 2f);

            // 我的本首领战绩条
            string myStr = speedMedal
                ? $"我的战绩：{tierDef.Name} 最佳 {bestTurns} 回合 · 已获极速认证"
                : (bestTurns > 0
                    ? $"我的战绩：{tierDef.Name} 最佳 {bestTurns} 回合（≤{tierDef.SpeedTurnLimit}回合获极速认证）"
                    : $"我的战绩：尚未通关 {tierDef.Name} · 抄作业一键成阵即刻冲榜");
            var myBox = UiKit.CreateRoundedPanel("MyRecordBar", crt,
                speedMedal ? UiTheme.Hex(0x143228, 0.96f) : UiTheme.Hex(0x10232C, 0.95f),
                speedMedal ? UiTheme.Hex(0x70F0C2, 0.88f) : UiTheme.Hex(0xE0BE70, 0.78f),
                18, 2.0f);
            var myRt = UiKit.AnchorTop((RectTransform)myBox.transform, 146f, 916f, 68f);
            var myTxt = UiKit.CreateText("MyTxt", myRt, myStr, 30,
                speedMedal ? UiTheme.Hex(0x8CF6D0) : UiTheme.Hex(0xFFE9A8), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)myTxt.transform, 18, 4, 18, 4);

            // 3 张大神极速战报卡（各 272px 高 + 18px 间距 -> 232..1084）
            var records = DemonDescentService.BuildSpeedboardBenchmarks(boss.Id);
            float rowY = 232f;
            const float rowH = 266f;
            const float rowGap = 18f;

            for (int i = 0; i < records.Length; i++)
            {
                var rec = records[i];
                bool isTop1 = i == 0;
                var card = UiKit.CreateRoundedPanel(
                    $"SpeedRow_{i}",
                    crt,
                    isTop1 ? UiTheme.Hex(0x1F1814, 0.96f) : UiTheme.Hex(0x0B1D25, 0.94f),
                    isTop1 ? UiTheme.Hex(0xFFD978, 0.92f) : UiTheme.Hex(0xC9AC6B, 0.62f),
                    22,
                    isTop1 ? 2.4f : 1.8f);
                var rrt = UiKit.AnchorTop((RectTransform)card.transform, rowY + i * (rowH + rowGap), 916f, rowH);

                // 顶部行：排名胶囊 + 大神昵称 + 流派标签 + 最高连击
                var rkPill = UiKit.CreatePill("RankPill", rrt,
                    isTop1 ? UiTheme.Hex(0x8B4A08, 0.96f) : UiTheme.Hex(0x16323D, 0.95f),
                    isTop1 ? UiTheme.Hex(0xFFE68A) : UiTheme.Hex(0x88C8D4), 1.8f);
                var rkRt = UiKit.AnchorTopLeft((RectTransform)rkPill.transform, 20f, 16f, 206f, 44f);
                var rkTxt = UiKit.CreateText("Rk", rkRt, rec.RankLabel, 30, UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)rkTxt.transform, 8, 2, 8, 2);

                var nmTxt = UiKit.CreateText("Player", rrt, $"{rec.PlayerName} · {rec.ArchetypeTag}", 30, UiTheme.Hex(0xFFF4D8), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)nmTxt.transform, 240f, 18f, 480f, 40f);

                var cbTxt = UiKit.CreateText("Combo", rrt, $"最高{rec.MaxCombo}连", 30, UiTheme.Hex(0x8CF2D0), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)cbTxt.transform, 22f, 18f, 166f, 40f);

                // 左侧 5 位灵宠头像 + 主/副队长角标
                var petsRow = UiKit.CreateRect("PetsRow", rrt);
                UiKit.AnchorBottomLeft(petsRow, 20f, 24f, 620f, 166f);

                int pCnt = rec.TeamPetIds != null ? Mathf.Min(5, rec.TeamPetIds.Length) : 0;
                for (int p = 0; p < pCnt; p++)
                {
                    string pid = rec.TeamPetIds[p];
                    var pDef = db.GetPet(pid);
                    bool owned = pd.IsOwned(pid);
                    float px = p * 122f;

                    var pBox = UiKit.CreateRoundedPanel($"Pet_{p}", petsRow,
                        UiTheme.Hex(0x0A1820, 0.96f),
                        p == 0 || p == pCnt - 1 ? UiTheme.Hex(0xFFD972) : UiTheme.ElementColor(pDef?.Element ?? "metal"),
                        16, 2.0f);
                    var prt = UiKit.AnchorTopLeft((RectTransform)pBox.transform, px, 10f, 110f, 146f);

                    var av = UiKit.CreateSpriteImage("Av", prt, AssetLoader.PetAvatarPath(pid), preserveAspect: true);
                    av.color = owned ? Color.white : new Color(0.76f, 0.80f, 0.84f, 0.88f);
                    UiKit.AnchorTop((RectTransform)av.transform, 10f, 88f, 88f);

                    string roleTag = p == 0 ? "主队" : (p == pCnt - 1 ? "副队" : (owned ? "已有" : "可替"));
                    Color tagCol = p == 0 || p == pCnt - 1 ? UiTheme.Hex(0xFFE488) : (owned ? UiTheme.Hex(0x8AF0CC) : UiTheme.Hex(0xFFC478));
                    var pt = UiKit.CreateText("Tag", prt, roleTag, 30, tagCol, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorBottom((RectTransform)pt.transform, 6f, 100f, 36f);
                }

                // 右侧「一键复刻」浮雕金钮
                var capTeam = rec.TeamPetIds;
                var copyBtn = UiKit.CreateActionButton(
                    $"CopySpeedBtn_{i}",
                    rrt,
                    "一键复刻",
                    "智能替代",
                    224f,
                    118f,
                    isTop1 ? "gold" : "obsidian",
                    () =>
                    {
                        var plan = TeamDecisionHelper.BuildSmartCopyLineup(capTeam, pd.OwnedPetIds, pd.PetLevel, pd.PetStar, db);
                        if (plan.PetIds == null || plan.PetIds.Count == 0)
                        {
                            AudioManager.PlayErrorDenied();
                            UiKit.ShowToast("当前暂无可用灵宠");
                            return;
                        }
                        if (pd.ApplyTeamPreset(plan.PetIds))
                        {
                            AudioManager.PlayTeamEquip();
                            UiKit.ShowToast($"已一键复刻：{plan.Summary}");
                            _showingSpeedboard = false;
                            router?.RefreshActiveScene();
                            rebuild?.Invoke();
                        }
                    },
                    enabled: true,
                    fontSize: 32);
                UiKit.AnchorBottomRight((RectTransform)copyBtn.transform, 22f, 44f, 224f, 118f);
            }

            // 底部返回挑首领主 CTA
            var backCta = UiKit.CreateActionButton(
                "SpeedBackCta",
                crt,
                "返回首领挑战",
                null,
                540f,
                92f,
                "gold",
                () =>
                {
                    _showingSpeedboard = false;
                    rebuild?.Invoke();
                },
                enabled: true,
                fontSize: 36);
            UiKit.AnchorBottom((RectTransform)backCta.transform, 28f, 540f, 92f);
        }
    }
}
