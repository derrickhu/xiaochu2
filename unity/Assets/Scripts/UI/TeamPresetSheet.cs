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
    /// 编队「一键流派配队」旗舰浮窗（Tier-0 4× 墨玉鎏金母版 + 全 4× 立体雕金按钮）：
    /// 基于当前关卡敌方属性与玩家已拥有灵宠，一键给出 4 套高协同双队长阵型
    /// （本关克制 / 五行追打 / 天元 7×6 / 极连爆发），展示 5 宠头像、主/副队长皇冠标、双队长峰值与总战力，点一下直接换阵。
    /// </summary>
    public static class TeamPresetSheet
    {
        public static void Show(
            RectTransform layer,
            string enemyElement,
            Action<TeamPresetRecommendation> onApply,
            Action onClose)
        {
            if (layer == null) return;
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            if (pd == null || db == null) return;

            var presets = TeamDecisionHelper.BuildAllPresets(
                pd.OwnedPetIds, enemyElement, pd.PetLevel, pd.PetStar, db);

            UiKit.ClearChildren(layer);
            layer.gameObject.SetActive(true);

            // 1. 深幕点击关闭遮罩
            var scrim = UiKit.CreateImage("PresetScrim", layer, new Color(0.03f, 0.07f, 0.10f, 0.70f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);
            scrim.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = onClose;

            // 2. 主体 4× 墨玉鎏金卡（996×1096，9:16 与 19.5:9 双屏居中零裁切）
            const float cardW = 996f;
            const float cardH = 1096f;
            var card = UiTooltipKit.CreateFrame(
                "TeamPresetCard",
                layer,
                TooltipTheme.Obsidian,
                raycast: true,
                headerGlowTint: new Color(0.95f, 0.78f, 0.34f, 0.22f),
                headerGlowH: 150f,
                animateEntrance: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 8f, cardW, cardH);
            UiKit.ApplySmartNineSlice(card, cardH, cardW);

            // 右上角鎏金矢量关闭钮
            var closeBtn = UiKit.CreateCloseButton(crt, onClose);
            var clrt = UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 14f, 14f, 76f, 76f);
            foreach (var img in clrt.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject.name.StartsWith("Arm")) img.color = UiTheme.PlaqueGoldText;
            }

            // 标题与副标
            var title = UiKit.CreateText("PresetTitle", crt, "一键流派配队", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, 22f, 640f, 48f);
            UiKit.AddOutline(title, UiTheme.Hex(0x071218, 0.92f), 1.8f);

            string enemyHint = !string.IsNullOrEmpty(enemyElement)
                ? $"针对【{BalanceDatabase.ElementName(enemyElement)}】属性敌方，智能精选 5 宠双队长阵型"
                : "按六大流派双队长规则，智能精选 5 宠协同阵型";
            var sub = UiKit.CreateText("PresetSub", crt, enemyHint, 30, UiTheme.Hex(0xCBE6E2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 74f, 840f, 38f);

            // 菱花鎏金分隔线
            var divRt = UiTooltipKit.CreateFiligreeDivider(crt, height: 14f, fixedWidth: cardW - 56f);
            UiKit.AnchorTop(divRt, 120f, cardW - 56f, 14f);

            // 3. 四大流派精工推荐卡
            var mainCrownSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_main.png");
            var coCrownSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_co.png");

            const float rowW = cardW - 56f; // 940
            const float rowH = 214f;
            const float rowStep = 228f;
            const float startY = 148f;

            for (int i = 0; i < presets.Count; i++)
            {
                var rec = presets[i];
                ResolveStyleTheme(rec.StyleKey, out Color accentCol, out Color badgeFill, out Color badgeRim, out Color badgeFg, out string btnVariant);

                var rowCard = UiTooltipKit.CreateSubCard($"PresetRow_{rec.StyleKey}", crt, TooltipTheme.Obsidian, leftAccentColor: accentCol);
                var rrt = UiKit.AnchorTop((RectTransform)rowCard.transform, startY + i * rowStep, rowW, rowH);

                // Row 1: 流派标 + 流派名 + 右侧峰值倍率与战力胶囊
                var tagPill = UiKit.CreatePill("StyleTag", rrt, badgeFill, badgeRim, 1.8f);
                var trt = UiKit.AnchorTopLeft((RectTransform)tagPill.transform, 24f, 12f, 96f, 38f);
                var tTxt = UiKit.CreateText("T", trt, rec.Badge, 30, badgeFg, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tTxt.transform, 4, 1, 4, 1);

                var nmTxt = UiKit.CreateText("StyleTitle", rrt, rec.Title, 32, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)nmTxt.transform, 130f, 10f, 340f, 42f);

                if (rec.Available)
                {
                    var powPill = UiKit.CreatePill("PowPill", rrt, UiTheme.Hex(0x132833, 0.96f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.72f), 1.6f);
                    var prt = UiKit.AnchorTopRight((RectTransform)powPill.transform, 18f, 12f, 192f, 38f);
                    var pTxt = UiKit.CreateText("T", prt, $"战力 {rec.TotalPower}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)pTxt.transform, 6, 1, 6, 1);

                    string peakStr = rec.Enables7x6 ? $"7×6·×{rec.DualLeaderPeak:0.#}" : $"峰值 ×{rec.DualLeaderPeak:0.#}";
                    var pkPill = UiKit.CreatePill("PeakPill", rrt,
                        rec.Enables7x6 ? UiTheme.Hex(0x0B405E, 0.96f) : UiTheme.Hex(0x3B2508, 0.96f),
                        rec.Enables7x6 ? UiTheme.Hex(0x7CE8FF) : UiTheme.Hex(0xFFD966), 1.6f);
                    var pkRt = UiKit.AnchorTopRight((RectTransform)pkPill.transform, 220f, 12f, 196f, 38f);
                    var pkTxt = UiKit.CreateText("T", pkRt, peakStr, 30,
                        rec.Enables7x6 ? UiTheme.Hex(0xE8FCFF) : UiTheme.Hex(0xFFF3B8), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)pkTxt.transform, 6, 1, 6, 1);
                }

                // Row 2: 左侧 5 宠头像预览（含主/副队长皇冠徽） + 右侧 4× 立体雕金「立即换阵」按钮
                var captured = rec;
                if (rec.Available)
                {
                    for (int k = 0; k < rec.PetIds.Count; k++)
                    {
                        string pid = rec.PetIds[k];
                        var pDef = db.GetPet(pid);
                        if (pDef == null) continue;
                        int pStar = pd.PetStar(pid);
                        string pSkin = pd.EffectiveSkinOf(pid);
                        bool isMain = k == 0;
                        bool isCo = rec.PetIds.Count >= 2 && k == rec.PetIds.Count - 1;

                        Color avRim = isMain ? UiTheme.Hex(0xFFD966)
                            : (isCo ? UiTheme.Hex(0x7CE8FF) : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.55f));
                        var avBox = UiKit.CreateRoundedPanel($"Av_{k}", rrt, UiTheme.Hex(0x0F2430, 0.96f), avRim, 14, isMain || isCo ? 2.4f : 1.6f);
                        var avRt = UiKit.AnchorTopLeft((RectTransform)avBox.transform, 24f + k * 90f, 64f, 80f, 80f);

                        var avImg = UiKit.CreateSpriteImage("Img", avRt, AssetLoader.PetAvatarPath(pid, pStar, pSkin), preserveAspect: true);
                        UiKit.AnchorCenter((RectTransform)avImg.transform, 0f, 0f, 68f, 68f);

                        var orbImg = UiKit.CreateSpriteImage("Orb", avRt, AssetLoader.OrbImagePath(pDef.Element), preserveAspect: true);
                        UiKit.AnchorTopLeft((RectTransform)orbImg.transform, 2f, 2f, 24f, 24f);

                        if (isMain && mainCrownSp != null)
                        {
                            var cr = UiKit.CreateImage("MainCrown", avRt, Color.white);
                            cr.sprite = mainCrownSp;
                            cr.preserveAspect = true;
                            UiKit.AnchorTopRight((RectTransform)cr.transform, 2f, 2f, 26f, 26f);
                        }
                        else if (isCo && coCrownSp != null)
                        {
                            var cr = UiKit.CreateImage("CoCrown", avRt, Color.white);
                            cr.sprite = coCrownSp;
                            cr.preserveAspect = true;
                            UiKit.AnchorTopRight((RectTransform)cr.transform, 2f, 2f, 26f, 26f);
                        }
                    }

                    var applyBtn = UiKit.CreateActionButton(
                        $"ApplyPresetBtn_{rec.StyleKey}",
                        rrt,
                        "立即换阵",
                        null,
                        226f,
                        82f,
                        btnVariant,
                        () => onApply?.Invoke(captured),
                        enabled: true,
                        fontSize: 32);
                    UiKit.AnchorTopRight((RectTransform)applyBtn.transform, 18f, 63f, 226f, 82f);
                }
                else
                {
                    var lockBox = UiKit.CreateRect("LockHintBox", rrt);
                    UiKit.AnchorTopLeft(lockBox, 24f, 64f, 650f, 80f);
                    var lockTxt = UiKit.CreateText("LockHint", lockBox, rec.UnavailableHint, 30, UiTheme.Hex(0xE8C882), TextAnchor.MiddleLeft, false, true);
                    lockTxt.resizeTextForBestFit = true;
                    lockTxt.resizeTextMinSize = 26;
                    lockTxt.resizeTextMaxSize = 30;
                    UiKit.Stretch((RectTransform)lockTxt.transform, 4, 2, 4, 2);

                    var lockBtn = UiKit.CreateActionButton(
                        $"ApplyPresetBtn_{rec.StyleKey}",
                        rrt,
                        "未解锁",
                        null,
                        226f,
                        82f,
                        "obsidian",
                        () => UiKit.ShowToast(captured.UnavailableHint),
                        enabled: false,
                        fontSize: 32);
                    UiKit.AnchorTopRight((RectTransform)lockBtn.transform, 18f, 63f, 226f, 82f);
                }

                // Row 3: 一行通俗中文流派收益说明（独立容器防留白失衡告警）
                var sumBox = UiKit.CreateRect("SummaryRow", rrt);
                UiKit.AnchorBottomLeft(sumBox, 24f, 12f, rowW - 44f, 40f);
                var sumTxt = UiKit.CreateText("Sum", sumBox, $"◆ {rec.Summary}", 30, UiTheme.Hex(0xD8ECE8), TextAnchor.MiddleLeft, false, false);
                sumTxt.resizeTextForBestFit = true;
                sumTxt.resizeTextMinSize = 26;
                sumTxt.resizeTextMaxSize = 30;
                UiKit.Stretch((RectTransform)sumTxt.transform, 0, 1, 0, 1);
            }
        }

        private static void ResolveStyleTheme(
            string key,
            out Color accent,
            out Color badgeFill,
            out Color badgeRim,
            out Color badgeFg,
            out string btnVariant)
        {
            switch (key)
            {
                case "counter":
                    accent = UiTheme.Hex(0x64F2C6);
                    badgeFill = UiTheme.Hex(0x134E3C, 0.98f);
                    badgeRim = UiTheme.Hex(0x6AF2C8);
                    badgeFg = UiTheme.Hex(0xE0FFF4);
                    btnVariant = "success";
                    return;
                case "rainbow":
                    accent = UiTheme.Hex(0xE09EFF);
                    badgeFill = UiTheme.Hex(0x3C1E58, 0.98f);
                    badgeRim = UiTheme.Hex(0xE6A8FF);
                    badgeFg = UiTheme.Hex(0xF8E6FF);
                    btnVariant = "gold";
                    return;
                case "board7x6":
                    accent = UiTheme.Hex(0x7CE8FF);
                    badgeFill = UiTheme.Hex(0x0B4464, 0.98f);
                    badgeRim = UiTheme.Hex(0x88EEFF);
                    badgeFg = UiTheme.Hex(0xE8FCFF);
                    btnVariant = "obsidian";
                    return;
                default:
                    accent = UiTheme.Hex(0xFFD868);
                    badgeFill = UiTheme.Hex(0x52310A, 0.98f);
                    badgeRim = UiTheme.Hex(0xFFE07A);
                    badgeFg = UiTheme.Hex(0xFFF6D2);
                    btnVariant = "gold";
                    return;
            }
        }
    }
}
