using System;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>无按压缩放的透明点击遮罩（用于弹窗外点触关闭，零 BUTTON_NO_FEEDBACK 警告）。</summary>
    public sealed class BackdropClickDismiss : MonoBehaviour, IPointerClickHandler
    {
        public Action OnDismiss;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.dragging) return;
            AudioManager.PlaySfx("ui_back", 0.65f);
            OnDismiss?.Invoke();
        }
    }

    /// <summary>底部战术决策卡弹性滑入驱动器（0.16s EaseOutCubic，零 GC）。</summary>
    public sealed class DecisionSheetEntrance : MonoBehaviour
    {
        public RectTransform Target;
        public CanvasGroup Group;
        public float TargetY;
        private float _t;
        private const float Dur = 0.16f;

        private void OnEnable()
        {
            _t = 0f;
            if (Group != null) Group.alpha = 0f;
            if (Target != null)
            {
                var p = Target.anchoredPosition;
                p.y = TargetY - 46f;
                Target.anchoredPosition = p;
                Target.localScale = Vector3.one * 0.96f;
            }
        }

        private void Update()
        {
            if (_t >= Dur || Target == null) return;
            _t = Mathf.Min(Dur, _t + Time.unscaledDeltaTime);
            float u = _t / Dur;
            float inv = 1f - u;
            float k = 1f - inv * inv * inv;
            var p = Target.anchoredPosition;
            p.y = Mathf.Lerp(TargetY - 46f, TargetY, k);
            Target.anchoredPosition = p;
            Target.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, k);
            if (Group != null) Group.alpha = k;
        }
    }

    /// <summary>
    /// 编队界面「短按灵宠战术决策浮卡」：
    /// 停靠于屏幕下半区，完整保留上方敌情条 + 5 槽编队站台 + 队伍属性总览可见，
    /// 让玩家先看清克制判定、三维属性、主动技（含 CD）、队长技与时装祝福，再一键上阵/替换/设队长/卸下/进养成详情。
    /// </summary>
    public static class TeamPetDecisionSheet
    {
        public struct Callbacks
        {
            public Action OnClose;
            public Action<string> OnDeploy;
            public Action<string> OnBeginReplace;
            public Action<string> OnSetLeader;
            public Action<string> OnSetCoLeader;
            public Action<string> OnRemove;
            public Action<string> OnOpenDetail;
        }

        public static void Show(
            RectTransform layer,
            RectTransform stageHost,
            string petId,
            EnemyDef currentEnemy,
            Callbacks cb)
        {
            if (layer == null || string.IsNullOrEmpty(petId)) return;
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(petId);
            if (pet == null) return;

            UiKit.ClearChildren(layer);
            layer.gameObject.SetActive(true);

            int lv = pd.PetLevel(petId);
            int star = pd.PetStar(petId);
            string skinId = pd.EffectiveSkinOf(petId);
            int hp = Formulas.PetHp(pet, lv, star, db);
            int atk = Formulas.PetAtk(pet, lv, star, db);
            int rcv = Formulas.PetRcv(pet, lv, star, db);
            var skill = SkillEngine.SkillForPet(pet, star, lv, db);
            var verdict = TeamDecisionHelper.EvaluateCounter(pet.Element, currentEnemy?.Element, db);

            int teamIdx = -1;
            for (int i = 0; i < pd.Team.Count; i++)
            {
                if (pd.Team[i] == petId) { teamIdx = i; break; }
            }
            bool inTeam = teamIdx >= 0;
            bool isLeader = teamIdx == 0;
            bool isCoLeader = inTeam && pd.Team.Count >= 2 && teamIdx == pd.Team.Count - 1 && pd.ActiveFriendAssist == null;
            bool teamFull = pd.Team.Count >= db.Root.Defaults.TeamSize;
            bool canRemove = inTeam && pd.Team.Count > 1;
            var archProfile = LeaderArchetypeEngine.ResolveProfile(pet);
            string subEl = LeaderArchetypeEngine.SubElementOf(pet);

            // 1) 全屏透明模态点击收起底板（上方敌情与 5 台座完全透亮不压暗，方便边看阵容边做决策）
            var dismissBackdrop = UiKit.CreateImage("DecisionModalBackdrop", layer, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)dismissBackdrop.transform);
            dismissBackdrop.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = cb.OnClose;

            // 仅压暗舞台下方候选区（顶部 44px 柔羽化渐变，零生硬横线）
            if (stageHost != null)
            {
                var corners = new Vector3[4];
                stageHost.GetWorldCorners(corners);
                Vector2 sp = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(layer, sp, null, out var stageBottomLocal);
                float dimH = Mathf.Max(0f, (stageBottomLocal.y - 4f) - layer.rect.yMin);

                var dim = UiKit.CreateRect("DecisionDimBelowStage", layer);
                dim.anchorMin = new Vector2(0f, 0f);
                dim.anchorMax = new Vector2(1f, 0f);
                dim.pivot = new Vector2(0.5f, 0f);
                dim.sizeDelta = new Vector2(0f, dimH);
                dim.anchoredPosition = Vector2.zero;

                var feather = UiKit.CreateImage("DimFeather", dim, UiTheme.Hex(0x050E14, 0.56f), raycast: false);
                feather.sprite = UiSprites.TopDownFadeGradient();
                var frt = UiKit.AnchorTop((RectTransform)feather.transform, 0f, PortraitViewport.DesignW + 40f, 44f);
                frt.localScale = new Vector3(1f, -1f, 1f);

                var fill = UiKit.CreateImage("DimFill", dim, UiTheme.Hex(0x050E14, 0.56f), raycast: false);
                UiKit.Stretch((RectTransform)fill.transform);
            }

            // 2) 主体决策浮卡（4× 墨玉鎏金精工母版，694px 舒适旗舰版，完整保留上方 5 槽舞台与属性总览可见）
            float botMargin = 18f + PortraitViewport.BottomSafeInsetDesign;
            const float cardW = 1016f;
            const float cardH = 694f;
            bool is7x6Pet = archProfile != null && archProfile.Enables7x6Board;
            Color elGlow = UiTheme.ElementColor(pet.Element);
            var card = UiTooltipKit.CreateFrame(
                "PetDecisionCard",
                layer,
                TooltipTheme.Obsidian,
                raycast: true,
                headerGlowTint: is7x6Pet ? new Color(0.28f, 0.80f, 1.0f, 0.24f) : new Color(elGlow.r, elGlow.g, elGlow.b, 0.22f),
                headerGlowH: 156f,
                animateEntrance: false);
            var crt = UiKit.AnchorBottom((RectTransform)card.transform, botMargin, cardW, cardH);
            UiKit.ApplySmartNineSlice(card, cardH, cardW);
            var cg = card.GetComponent<CanvasGroup>() ?? card.gameObject.AddComponent<CanvasGroup>();
            var ent = card.gameObject.AddComponent<DecisionSheetEntrance>();
            ent.Target = crt;
            ent.Group = cg;
            ent.TargetY = botMargin;

            // 右上角纯矢量关闭钮（零字形依赖，自带 PressScaleFeedback）
            var closeBtn = UiKit.CreateCloseButton(crt, cb.OnClose);
            var clrt = UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 10f, 10f, 76f, 76f);
            foreach (var img in clrt.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject.name.StartsWith("Arm")) img.color = UiTheme.PlaqueGoldText;
            }

            // ── 顶部身份与三维区（y = 20 .. 174） ──
            var avFrame = UiKit.CreateRoundedPanel(
                "AvFrame",
                crt,
                UiTheme.Hex(0x102631, 0.98f),
                is7x6Pet ? UiTheme.Hex(0x7AE8FF) : (verdict.IsCounter ? UiTheme.Hex(0x5AEAC0) : UiTheme.ChampagneGold),
                20,
                3.0f,
                doubleBorder: true);
            var avRt = UiKit.AnchorTopLeft((RectTransform)avFrame.transform, 26f, 22f, 148f, 148f);

            var avAura = UiKit.CreateImage("AvAura", avRt, new Color(elGlow.r, elGlow.g, elGlow.b, 0.32f));
            avAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)avAura.transform, 0f, 4f, 134f, 134f);

            var av = UiKit.CreateSpriteImage("Av", avRt, AssetLoader.PetAvatarPath(pet.Id, star, skinId), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)av.transform, 0f, 6f, 128f, 128f);

            var orb = UiKit.CreateSpriteImage("Orb", avRt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 6f, 6f, 36f, 36f);

            var stars = UiKit.CreateStarRow(avRt, star, 5, starSize: 18f, gap: 2f, darkBg: true);
            UiKit.AnchorBottom(stars, 4f, stars.sizeDelta.x, stars.sizeDelta.y);

            // 标题行：灵宠名 + 稀有度 + 定位 + 等级（若为 7×6 触发宠同步亮出天青金徽「7×6大盘」）
            string dispName = pet.Name ?? "灵宠";
            var nmTxt = UiKit.CreateText("PetName", crt, dispName, 38, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nmTxt.transform, 194f, 18f, 220f, 46f);

            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 46f);
            UiKit.AnchorTopLeft(rb, 420f, 18f, rb.sizeDelta.x, rb.sizeDelta.y);

            var roleBadge = UiKit.CreateRoleBadge(crt, pet.Role, height: 40f, fontSize: 30);
            UiKit.AnchorTopLeft(roleBadge, 480f, 21f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            var lvTxt = UiKit.CreateText("PetLv", crt, $"Lv.{lv}", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)lvTxt.transform, 624f, 21f, 126f, 42f);

            if (is7x6Pet)
            {
                var p76 = UiKit.CreateT0Panel("Header7x6Pill", crt, UiKit.T0MiniBtnJadePath, raycast: false, tint: new Color(0.72f, 0.94f, 1.00f, 1f), targetW: 150f, targetH: 40f);
                var p76Rt = UiKit.AnchorTopLeft((RectTransform)p76.transform, 760f, 21f, 150f, 40f);
                var p76Txt = UiKit.CreateText("T", p76Rt, "7×6大盘", 30, UiTheme.Hex(0xE8FCFF), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)p76Txt.transform, 6, 2, 6, 2);
                UiKit.AddOutline(p76Txt, UiTheme.Hex(0x062030, 0.95f), 1.6f);
            }

            // 克制直判胶囊 + 出战状态胶囊
            Color vFill = verdict.IsCounter
                ? UiTheme.Hex(0x134E3C, 0.96f)
                : (verdict.IsResisted ? UiTheme.Hex(0x4E2C1E, 0.96f) : UiTheme.Hex(0x16313D, 0.96f));
            Color vRim = verdict.IsCounter
                ? UiTheme.Hex(0x64F2C6)
                : (verdict.IsResisted ? UiTheme.Hex(0xF5A478) : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.65f));
            Color vTxtCol = verdict.IsCounter
                ? UiTheme.Hex(0xE0FFF4)
                : (verdict.IsResisted ? UiTheme.Hex(0xFFE0C6) : UiTheme.Hex(0xDCEAE6));

            var verdictPill = UiKit.CreatePill("CounterVerdict", crt, vFill, vRim, 2.0f);
            var vrt = UiKit.AnchorTopLeft((RectTransform)verdictPill.transform, 194f, 70f, 480f, 44f);
            var vTxt = UiKit.CreateText("VTxt", vrt, verdict.DetailLabel, 30, vTxtCol, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)vTxt.transform, 10, 2, 10, 2);

            string statusStr = isLeader
                ? "出战 · 主队长"
                : (isCoLeader ? "出战 · 副队长" : (inTeam ? $"出战 · {teamIdx + 1}号位" : "未上阵"));
            Color stFill = isLeader ? UiTheme.Hex(0x4E3208, 0.96f)
                : (isCoLeader ? UiTheme.Hex(0x0E3A54, 0.96f)
                : (inTeam ? UiTheme.Hex(0x184E44, 0.95f) : UiTheme.Hex(0x1B2B34, 0.92f)));
            Color stRim = isLeader ? UiTheme.Hex(0xFFD966)
                : (isCoLeader ? UiTheme.Hex(0x74DCFF)
                : (inTeam ? UiTheme.Hex(0x70ECC4) : new Color(0.68f, 0.76f, 0.80f, 0.55f)));
            Color stTxtCol = isLeader ? UiTheme.Hex(0xFFF3B8)
                : (isCoLeader ? UiTheme.Hex(0xDCF6FF)
                : (inTeam ? UiTheme.Hex(0xDCFFF2) : UiTheme.Hex(0xCEDCE0)));
            var stPill = UiKit.CreatePill("DeployStatus", crt, stFill, stRim, 1.8f);
            var stRt = UiKit.AnchorTopLeft((RectTransform)stPill.transform, 686f, 70f, 240f, 44f);
            var stTxt = UiKit.CreateText("STxt", stRt, statusStr, 30, stTxtCol, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)stTxt.transform, 8, 2, 8, 2);

            // 单宠三维数值条（与上方队伍总览条同色标体系，一眼直读）
            var statBar = UiKit.CreateRoundedPanel(
                "PetStatBar",
                crt,
                UiTheme.Hex(0x071319, 0.92f),
                new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.45f),
                14,
                1.6f);
            var sbrt = UiKit.AnchorTopLeft((RectTransform)statBar.transform, 194f, 122f, 796f, 52f);

            var statDefs = new (string icon, string label, int val, Color col, float x)[]
            {
                ("images/ui/icon/stat_hp.png", "生命", hp, UiTheme.Hex(0x78CEF8), 18f),
                ("images/ui/icon/stat_atk.png", "攻击", atk, UiTheme.Hex(0xFF9874), 282f),
                ("images/ui/icon/stat_rcv.png", "回复", rcv, UiTheme.Hex(0x78F0BC), 546f),
            };
            for (int i = 0; i < statDefs.Length; i++)
            {
                var sd = statDefs[i];
                var ic = UiKit.CreateSpriteImage($"SIc_{i}", sbrt, sd.icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, sd.x, 8f, 36f, 36f);
                var t = UiKit.CreateText($"SVal_{i}", sbrt, $"{sd.label} {sd.val}", 31, sd.col, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)t.transform, sd.x + 42f, 4f, 212f, 44f);
                if (i > 0)
                {
                    var sep = UiKit.CreateImage($"StatSep_{i}", sbrt, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.28f));
                    sep.sprite = UiKit.WhiteSprite;
                    UiKit.AnchorTopLeft((RectTransform)sep.transform, sd.x - 16f, 10f, 2f, 32f);
                }
            }

            // ── 主动技能区（y = 186 .. 344，高度 158px，4× 内凹子卡 + 精工圆形技能图标 + 红金标签 + 鎏金细隔线） ──
            float subCardW = cardW - 56f; // 960
            const float iconLeftX = 18f;
            const float iconSz = 84f;
            const float bodyLeftX = iconLeftX + iconSz + 14f; // 116
            float bodyInnerW = subCardW - bodyLeftX - 18f; // 826

            var skBox = UiTooltipKit.CreateSubCard("ActiveSkillBox", crt, TooltipTheme.Obsidian, leftAccentColor: UiTheme.ChampagneGold);
            var skRt = UiKit.AnchorTopLeft((RectTransform)skBox.transform, 28f, 186f, subCardW, 158f);

            string skName = skill?.Name ?? "灵宠技能";
            int skCd = skill?.Cd ?? 0;
            string skDesc = skill?.Desc ?? "施放灵宠专属技能。";

            var skIcon = UiKit.CreateSkillCircleIcon(skRt, skill != null ? AssetLoader.SkillIconPath(skill.Id) : null, iconSz, locked: false, UiTheme.ChampagneGold, skName);
            UiKit.AnchorTopLeft(skIcon, iconLeftX, (158f - iconSz) * 0.5f, iconSz, iconSz);

            var activeTag = UiKit.CreatePill("ActiveTag", skRt, UiTheme.Hex(0xB83E2E, 0.98f), UiTheme.Hex(0xF8B488, 0.90f), 1.6f);
            var atRt = UiKit.AnchorTopLeft((RectTransform)activeTag.transform, bodyLeftX, 12f, 88f, 38f);
            var atTxt = UiKit.CreateText("T", atRt, "主动", 30, UiTheme.Hex(0xFFF6EA), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)atTxt.transform, 4, 1, 4, 1);

            var skTitle = UiKit.CreateText("SkTitle", skRt, skName, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)skTitle.transform, bodyLeftX + 98f, 10f, 510f, 42f);

            var cdPill = UiKit.CreatePill("CdPill", skRt, UiTheme.Hex(0x134438, 0.96f), UiTheme.Hex(0x72ECC6), 1.8f);
            var cdRt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, 18f, 10f, 184f, 40f);
            var cdTxt = UiKit.CreateText("CdTxt", cdRt, $"CD {skCd} 回合", 30, UiTheme.Hex(0xD8FFF0), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cdTxt.transform, 8, 2, 8, 2);

            var skSep = UiKit.CreateImage("SkSep", skRt, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.26f));
            skSep.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTopLeft((RectTransform)skSep.transform, bodyLeftX, 57f, bodyInnerW, 2f);

            var skBodyCol = UiKit.CreateRect("SkBodyCol", skRt);
            UiKit.AnchorTopLeft(skBodyCol, bodyLeftX, 62f, bodyInnerW, 88f);
            var skBody = UiKit.CreateText("SkDesc", skBodyCol, skDesc, 30, UiTheme.Hex(0xF7F2E6), TextAnchor.MiddleLeft, false, false);
            skBody.lineSpacing = 1.15f;
            skBody.resizeTextForBestFit = true;
            skBody.resizeTextMinSize = 27;
            skBody.resizeTextMaxSize = 30;
            UiKit.Stretch((RectTransform)skBody.transform, 0, 2, 0, 2);

            // ── 双队长流派技 + 7×6大盘说明 / UR副属性 / 时装祝福区（y = 354 .. 524，高度 170px） ──
            Color ldAccent = is7x6Pet ? UiTheme.Hex(0x7AE8FF) : UiTheme.Hex(0x6AF0C6);
            var ldBox = UiTooltipKit.CreateSubCard("LeaderSkillBox", crt, TooltipTheme.Obsidian, leftAccentColor: ldAccent);
            var ldRt = UiKit.AnchorTopLeft((RectTransform)ldBox.transform, 28f, 354f, subCardW, 170f);

            // 左侧精工皇冠/大盘圆徽（消除纯文本左空区，视觉与上方技能圆徽完全对齐！）
            var ldMed = UiKit.CreateImage("LeaderMedallion", ldRt, Color.white);
            ldMed.sprite = UiSprites.Circle(
                is7x6Pet ? UiTheme.Hex(0x0B324A, 0.98f) : UiTheme.Hex(0x281D0A, 0.98f),
                is7x6Pet ? UiTheme.Hex(0x7AE8FF) : UiTheme.ChampagneGold, 3.0f, 96);
            var ldMedRt = UiKit.AnchorTopLeft((RectTransform)ldMed.transform, iconLeftX, (170f - iconSz) * 0.5f, iconSz, iconSz);
            if (is7x6Pet)
            {
                var m76 = UiKit.CreateText("M76", ldMedRt, "7×6", 31, UiTheme.Hex(0xE8FCFF), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)m76.transform, 4, 2, 4, 2);
                UiKit.AddOutline(m76, UiTheme.Hex(0x072030), 1.8f);
            }
            else
            {
                string crownPath = isCoLeader
                    ? "subpackages/pkg-battle/images/ui/battle/badge_crown_co.png"
                    : "subpackages/pkg-battle/images/ui/battle/badge_crown_main.png";
                var crSp = AssetLoader.LoadSpriteSync(crownPath);
                if (crSp != null)
                {
                    var crImg = UiKit.CreateImage("CrownSp", ldMedRt, Color.white);
                    crImg.sprite = crSp;
                    crImg.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)crImg.transform, 0f, 0f, 56f, 56f);
                }
                else
                {
                    var fallbackTxt = UiKit.CreateText("ML", ldMedRt, "长", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)fallbackTxt.transform);
                }
            }

            var ldTag = UiKit.CreatePill("LeaderTag", ldRt,
                is7x6Pet ? UiTheme.Hex(0x105D84, 0.98f) : UiTheme.Hex(0x9E6B1C, 0.98f),
                is7x6Pet ? UiTheme.Hex(0x88EEFF, 0.94f) : UiTheme.Hex(0xFFE496, 0.92f), 1.6f);
            var ltRt = UiKit.AnchorTopLeft((RectTransform)ldTag.transform, bodyLeftX, 11f, 88f, 38f);
            var ltTxt = UiKit.CreateText("T", ltRt, is7x6Pet ? "大盘" : "队长", 30,
                is7x6Pet ? UiTheme.Hex(0xE8FCFF) : UiTheme.Hex(0xFFF8E0), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)ltTxt.transform, 4, 1, 4, 1);

            string ldTitleStr = archProfile != null
                ? $"【{archProfile.Title}】"
                : (pet.LeaderSkill?.Name ?? "无队长技");
            string ldDesc = archProfile != null
                ? archProfile.RuleSummary
                : (pet.LeaderSkill?.Text ?? "无额外队长加成");
            string posHintStr = isLeader ? "主队长生效中" : (isCoLeader ? "副队长协同中" : "主/副队长生效");
            Color posFill = isLeader ? UiTheme.Hex(0x462C08, 0.96f)
                : (isCoLeader ? UiTheme.Hex(0x0E3A54, 0.96f) : UiTheme.Hex(0x132B34, 0.94f));
            Color posRim = isLeader ? UiTheme.Hex(0xFFD966)
                : (isCoLeader ? UiTheme.Hex(0x74DCFF) : new Color(0.60f, 0.74f, 0.78f, 0.55f));
            Color posHintCol = isLeader ? UiTheme.Hex(0xFFF3B8)
                : (isCoLeader ? UiTheme.Hex(0xDCF6FF) : UiTheme.Hex(0xC2D8DE));

            var ldTitle = UiKit.CreateText("LdTitle", ldRt, ldTitleStr, 32,
                is7x6Pet ? UiTheme.Hex(0x94F2FF) : UiTheme.Hex(0x88F2D0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)ldTitle.transform, bodyLeftX + 98f, 9f, 420f, 42f);

            var ldHintPill = UiKit.CreatePill("LdPosPill", ldRt, posFill, posRim, 1.6f);
            var lhRt = UiKit.AnchorTopRight((RectTransform)ldHintPill.transform, 18f, 10f, 246f, 38f);
            var ldHint = UiKit.CreateText("LdPosHint", lhRt, posHintStr, 30, posHintCol, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)ldHint.transform, 8, 1, 8, 1);

            var ldSep = UiKit.CreateImage("LdSep", ldRt, new Color(ldAccent.r, ldAccent.g, ldAccent.b, 0.26f));
            ldSep.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTopLeft((RectTransform)ldSep.transform, bodyLeftX, 55f, bodyInnerW, 2f);

            var ldBody = UiKit.CreateText("LdDesc", ldRt, ldDesc, 30, UiTheme.Hex(0xFAF5E8), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)ldBody.transform, bodyLeftX, 62f, bodyInnerW, 42f);

            // 底行语义胶囊条：7×6 大盘触发宠优先显式标明原因；其次时装祝福 / UR 副属性 / 双队长规则
            string footerText = is7x6Pet
                ? "◆ 设为主/副队长即扩为 7×6 盘面（换下恢复 6×5）"
                : (!string.IsNullOrEmpty(subEl)
                    ? $"◆ UR 副属性【{BalanceDatabase.ElementName(subEl)}】· {(int)Math.Round(LeaderArchetypeEngine.SubElementStrikeRatio * 100.0)}%双打点 · 5连速充"
                    : "◆ 主队长(中路) × 副队长(右翼/助战) 倍率乘算叠加");
            Color footBg = is7x6Pet ? UiTheme.Hex(0x093046, 0.96f)
                : (!string.IsNullOrEmpty(subEl) ? UiTheme.Hex(0x2E200B, 0.94f) : UiTheme.Hex(0x0B202A, 0.90f));
            Color footRim = is7x6Pet ? UiTheme.Hex(0x74DCFF, 0.85f)
                : (!string.IsNullOrEmpty(subEl) ? UiTheme.Hex(0xE8BE66, 0.72f) : new Color(0.55f, 0.72f, 0.74f, 0.42f));
            Color footerCol = is7x6Pet ? UiTheme.Hex(0xDCF9FF)
                : (!string.IsNullOrEmpty(subEl) ? UiTheme.Hex(0xFFE6A2) : UiTheme.Hex(0xB4D2D6));
            if (!is7x6Pet && !string.IsNullOrEmpty(skinId))
            {
                var skDef = db.GetSkin(skinId);
                if (skDef != null)
                {
                    var sm = ShopLiveOpsService.ResolveSkinMeta(skDef);
                    if (!string.IsNullOrEmpty(sm.PerkName))
                    {
                        footerText = $"◆ 时装祝福 · {sm.PerkName}：{sm.PerkDesc}";
                        footBg = UiTheme.Hex(0x2E200B, 0.94f);
                        footRim = UiTheme.Hex(0xE8BE66, 0.78f);
                        footerCol = UiTheme.Hex(0xFFE6A2);
                    }
                }
            }
            var footStrip = UiKit.CreatePill("FootNoteStrip", ldRt, footBg, footRim, 1.5f);
            var fsRt = UiKit.AnchorBottomLeft((RectTransform)footStrip.transform, bodyLeftX, 12f, bodyInnerW, 44f);
            var footTxt = UiKit.CreateText("FootNote", fsRt, footerText, 30, footerCol, TextAnchor.MiddleLeft, false, true);
            UiKit.Stretch((RectTransform)footTxt.transform, 14, 2, 12, 2);

            // ── 菱花鎏金分隔线（y = 532 .. 546） ──
            var divSp = AssetLoader.LoadSpriteSync(UiTooltipKit.DividerGoldPath);
            var divImg = UiKit.CreateImage("ActionDockDivider", crt, divSp != null ? Color.white : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.45f));
            if (divSp != null) { divImg.sprite = divSp; divImg.preserveAspect = false; }
            else divImg.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTop((RectTransform)divImg.transform, 534f, subCardW, divSp != null ? 14f : 2f);

            // ── 底部顶级 4× 立体琉璃雕金战术操作坞（y = 556 .. 660，高度 104px，全面采用旗舰 ActionButton 立体雕金母版！） ──
            const float btnY = 556f;
            const float btnH = 104f;
            const float btnGap = 18f;
            float rowW = cardW - 52f; // 964

            if (!inTeam)
            {
                float primaryW = 582f;
                float detailW = rowW - primaryW - btnGap; // 364
                if (!teamFull)
                {
                    var deployBtn = UiKit.CreateActionButton(
                        "DecisionDeployBtn",
                        crt,
                        "立即上阵",
                        null,
                        primaryW,
                        btnH,
                        "success",
                        () => cb.OnDeploy?.Invoke(petId),
                        enabled: true,
                        fontSize: 38);
                    UiKit.AnchorTopLeft((RectTransform)deployBtn.transform, 26f, btnY, primaryW, btnH);
                }
                else
                {
                    var replaceBtn = UiKit.CreateActionButton(
                        "DecisionReplaceBtn",
                        crt,
                        "替换上阵",
                        null,
                        primaryW,
                        btnH,
                        "success",
                        () => cb.OnBeginReplace?.Invoke(petId),
                        enabled: true,
                        fontSize: 38);
                    UiKit.AnchorTopLeft((RectTransform)replaceBtn.transform, 26f, btnY, primaryW, btnH);
                }

                var detailBtn = UiKit.CreateActionButton(
                    "DecisionDetailBtn",
                    crt,
                    "养成详情",
                    null,
                    detailW,
                    btnH,
                    "gold",
                    () => cb.OnOpenDetail?.Invoke(petId),
                    enabled: true,
                    fontSize: 38);
                UiKit.AnchorTopLeft((RectTransform)detailBtn.transform, 26f + primaryW + btnGap, btnY, detailW, btnH);
            }
            else if (!isLeader)
            {
                bool showCoBtn = !isCoLeader && pd.Team.Count >= 2 && pd.ActiveFriendAssist == null && cb.OnSetCoLeader != null;
                if (showCoBtn)
                {
                    float g = 12f;
                    float w1 = 248f;
                    float w2 = 248f;
                    float w3 = 238f;
                    float w4 = rowW - w1 - w2 - w3 - g * 3f; // 194

                    var leaderBtn = UiKit.CreateActionButton(
                        "DecisionLeaderBtn", crt, "设为主队长", null, w1, btnH, "gold",
                        () => cb.OnSetLeader?.Invoke(petId), enabled: true, fontSize: 30);
                    UiKit.AnchorTopLeft((RectTransform)leaderBtn.transform, 26f, btnY, w1, btnH);

                    var coBtn = UiKit.CreateActionButton(
                        "DecisionCoLeaderBtn", crt, "设为副队长", null, w2, btnH, "obsidian",
                        () => cb.OnSetCoLeader?.Invoke(petId), enabled: true, fontSize: 30);
                    UiKit.AnchorTopLeft((RectTransform)coBtn.transform, 26f + w1 + g, btnY, w2, btnH);

                    var detailBtn = UiKit.CreateActionButton(
                        "DecisionDetailBtn", crt, "养成详情", null, w3, btnH, "success",
                        () => cb.OnOpenDetail?.Invoke(petId), enabled: true, fontSize: 30);
                    UiKit.AnchorTopLeft((RectTransform)detailBtn.transform, 26f + w1 + w2 + g * 2f, btnY, w3, btnH);

                    var removeBtn = UiKit.CreateActionButton(
                        "DecisionRemoveBtn", crt, "卸下", null, w4, btnH, "crimson",
                        () => cb.OnRemove?.Invoke(petId), enabled: canRemove, fontSize: 32);
                    UiKit.AnchorTopLeft((RectTransform)removeBtn.transform, 26f + w1 + w2 + w3 + g * 3f, btnY, w4, btnH);
                }
                else
                {
                    float w1 = 334f;
                    float w2 = 304f;
                    float w3 = rowW - w1 - w2 - btnGap * 2f; // 290

                    var leaderBtn = UiKit.CreateActionButton(
                        "DecisionLeaderBtn", crt, "设为主队长", null, w1, btnH, "gold",
                        () => cb.OnSetLeader?.Invoke(petId), enabled: true, fontSize: 34);
                    UiKit.AnchorTopLeft((RectTransform)leaderBtn.transform, 26f, btnY, w1, btnH);

                    var detailBtn = UiKit.CreateActionButton(
                        "DecisionDetailBtn", crt, "养成详情", null, w2, btnH, "obsidian",
                        () => cb.OnOpenDetail?.Invoke(petId), enabled: true, fontSize: 34);
                    UiKit.AnchorTopLeft((RectTransform)detailBtn.transform, 26f + w1 + btnGap, btnY, w2, btnH);

                    var removeBtn = UiKit.CreateActionButton(
                        "DecisionRemoveBtn", crt, "卸下灵宠", null, w3, btnH, "crimson",
                        () => cb.OnRemove?.Invoke(petId), enabled: canRemove, fontSize: 34);
                    UiKit.AnchorTopLeft((RectTransform)removeBtn.transform, 26f + w1 + w2 + btnGap * 2f, btnY, w3, btnH);
                }
            }
            else
            {
                float w1 = 568f;
                float w2 = rowW - w1 - btnGap;

                var detailBtn = UiKit.CreateActionButton(
                    "DecisionDetailBtn", crt, "养成详情", null, w1, btnH, "gold",
                    () => cb.OnOpenDetail?.Invoke(petId), enabled: true, fontSize: 38);
                UiKit.AnchorTopLeft((RectTransform)detailBtn.transform, 26f, btnY, w1, btnH);

                var removeBtn = UiKit.CreateActionButton(
                    "DecisionRemoveBtn", crt, "卸下灵宠", null, w2, btnH, "crimson",
                    () => cb.OnRemove?.Invoke(petId), enabled: canRemove, fontSize: 38);
                UiKit.AnchorTopLeft((RectTransform)removeBtn.transform, 26f + w1 + btnGap, btnY, w2, btnH);
            }
        }
    }
}
