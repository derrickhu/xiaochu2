using System;
using System.Collections;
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
    /// 全套视觉新手引导、收服大庆与局外粒子特效（1:1 复刻）：
    /// - LingGuideBubble（小灵对话气泡）
    /// - HomeStartGuideOverlay（首页两段式：小灵欢迎卡 → 1-1 光圈箭头指路）
    /// - FeatureUnlockGuideOverlay（小灵解锁通告 + 底栏标签光圈箭头 + 多解锁串联）
    /// - BattleDragHintOverlay + DragHintPathFinder（实时搜索真实可消路径 + 棋盘发光轨迹手指示范）
    /// - BattleCoachEngine + BattleCoachHintOverlay（1-1~1-3 连击/克制即时点破 + 编队珠色教学）
    /// - BossPetRevealOverlay（章节 Boss 首通收服全屏庆典）
    /// - ResourceFlyFx（签到/任务飞往顶栏抛物线图标） & SceneFx（升星/升级/购买粒子爆发）
    /// </summary>
    public static class GuideOverlays
    {
        public const string XiaolingPath = "images/ui/guide/xiaoling.png";
        public const string HomeWelcomeTip = "欢迎来到灵兽世界～\n我是小灵，先带你来一局实战热身！";
        public const string HomeStartTip = "点击下方<color=#A82814>「开始挑战」</color>！";
        public const string DragHintTip = "按住金珠滑到<color=#A82814>「终」</color>，金宠克木 ×1.75！";
        public const string FreeDragHintTip = "按住不放穿 4 格，一次排<color=#A82814> 4 组连击</color>！";
        public const string RescueDragHintTip = "按住起点珠，沿光轨滑到<color=#A82814>「终」</color>";
        public const string SkillHintTip = "按住发光头像<color=#A82814>【向上滑动】</color>释放大招！";

        private static readonly Vector3[] s_WorldCorners = new Vector3[4];

        /// <summary>精确换算任意 pivot/anchor 的目标 RectTransform 在容器局部坐标系中的完整边界矩形（杜绝 pivot=(0,0) 时光圈偏到左下角）。</summary>
        public static Rect ComputeTargetRectIn(RectTransform target, RectTransform container)
        {
            if (target == null || container == null) return new Rect(-90f, -60f, 180f, 120f);
            target.GetWorldCorners(s_WorldCorners);
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 lp = container.InverseTransformPoint(s_WorldCorners[i]);
                if (lp.x < minX) minX = lp.x;
                if (lp.y < minY) minY = lp.y;
                if (lp.x > maxX) maxX = lp.x;
                if (lp.y > maxY) maxY = lp.y;
            }
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        /// <summary>创建四边非阻塞聚光暗幕（精确挖空目标区域让按钮透亮高亮，且 100% 穿透触控绝不卡死任何操作）。</summary>
        public static void CreateSpotlightCutoutCurtain(RectTransform parent, Rect holeRect, float pad = 10f, float dimAlpha = 0.42f)
        {
            if (parent == null) return;
            Rect cr = parent.rect;
            if (cr.width < 10f || cr.height < 10f)
            {
                float w = PortraitViewport.DesignW;
                float h = PortraitViewport.DesignH;
                cr = new Rect(-w * 0.5f, -h * 0.5f, w, h);
            }
            float hMinX = Mathf.Clamp(holeRect.xMin - pad, cr.xMin, cr.xMax);
            float hMaxX = Mathf.Clamp(holeRect.xMax + pad, cr.xMin, cr.xMax);
            float hMinY = Mathf.Clamp(holeRect.yMin - pad, cr.yMin, cr.yMax);
            float hMaxY = Mathf.Clamp(holeRect.yMax + pad, cr.yMin, cr.yMax);
            Color dimCol = new Color(0.02f, 0.06f, 0.08f, dimAlpha);

            void AddStrip(string name, float x0, float y0, float x1, float y1)
            {
                float sw = x1 - x0;
                float sh = y1 - y0;
                if (sw < 1f || sh < 1f) return;
                var img = UiKit.CreateImage(name, parent, dimCol, raycast: false);
                UiKit.AnchorCenter((RectTransform)img.transform, (x0 + x1) * 0.5f, (y0 + y1) * 0.5f, sw, sh);
            }

            AddStrip("SpotCurtainTop", cr.xMin, hMaxY, cr.xMax, cr.yMax);
            AddStrip("SpotCurtainBottom", cr.xMin, cr.yMin, cr.xMax, hMinY);
            AddStrip("SpotCurtainLeft", cr.xMin, hMinY, hMinX, hMaxY);
            AddStrip("SpotCurtainRight", hMaxX, hMinY, cr.xMax, hMaxY);
        }

        /// <summary>挂载 T0 24K 鎏金中空 9-Slice 聚光框（紧贴矩形按钮外沿呼吸发光，零程序手画圆环）。</summary>
        public static RectTransform CreateSculptedSpotlightRect(RectTransform parent, Rect targetRect, float padX = 16f, float padY = 14f)
        {
            float fw = Mathf.Max(140f, targetRect.width + padX * 2f);
            float fh = Mathf.Max(92f, targetRect.height + padY * 2f);
            Vector2 c = targetRect.center;

            var aura = UiKit.CreateImage("SpotlightAura", parent, new Color(1.00f, 0.86f, 0.36f, 0.34f), raycast: false);
            aura.sprite = UiSprites.SoftRadialAura();
            var art = UiKit.AnchorCenter((RectTransform)aura.transform, c.x, c.y, fw + 76f, fh + 64f);
            art.gameObject.AddComponent<GuidePulseTicker>().Amplitude = 0.045f;

            var frame = UiKit.CreateT0Panel("SpotlightFrame", parent, UiKit.T0GuideSpotlightFramePath, raycast: false, targetW: fw, targetH: fh);
            UiKit.AddShadow(frame, new Color(0.18f, 0.10f, 0.01f, 0.44f), 0f, -4f);
            var frt = UiKit.AnchorCenter((RectTransform)frame.transform, c.x, c.y, fw, fh);
            frt.gameObject.AddComponent<GuidePulseTicker>().Amplitude = 0.028f;
            return frt;
        }

        /// <summary>挂载 T0 雕金翠玉中空圆形聚光环（用于底栏圆标、棋盘起手灵珠高亮，零程序圆环）。</summary>
        public static RectTransform CreateSculptedSpotlightRing(RectTransform parent, Vector2 center, float size, bool anchorBottom = false)
        {
            var host = UiKit.CreateRect("SpotlightRingHost", parent);
            RectTransform hrt = anchorBottom
                ? UiKit.AnchorBottom(host, center.y - size * 0.5f, size, size, center.x)
                : UiKit.AnchorCenter(host, center.x, center.y, size, size);

            var aura = UiKit.CreateImage("RingAura", hrt, new Color(1.00f, 0.88f, 0.40f, 0.38f), raycast: false);
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)aura.transform, 0f, 0f, size + 56f, size + 56f);

            var ring = UiKit.CreateSpriteImage("SpotlightRing", hrt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)ring.transform);
            ring.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 14f;
            hrt.gameObject.AddComponent<GuidePulseTicker>().Amplitude = 0.06f;
            return hrt;
        }

        /// <summary>挂载 T0 仙侠翠袖玉手指针（按实测食指尖像素锚定 pivot=(0.062,0.980)，指尖零偏差精准点按目标）。</summary>
        public static RectTransform CreateSculptedPointerHand(RectTransform parent, Vector2 tipPos, float size = 126f, bool anchorBottom = false, bool animateTap = true)
        {
            var ripple = UiKit.CreateImage("HandTapRipple", parent, new Color(1.00f, 0.90f, 0.46f, 0.62f), raycast: false);
            ripple.sprite = UiSprites.SoftRadialAura();
            RectTransform rrt = anchorBottom
                ? UiKit.AnchorBottom((RectTransform)ripple.transform, tipPos.y - 38f, 76f, 76f, tipPos.x)
                : UiKit.AnchorCenter((RectTransform)ripple.transform, tipPos.x, tipPos.y, 76f, 76f);
            rrt.gameObject.AddComponent<GuidePulseTicker>().Amplitude = 0.22f;

            var hand = UiKit.CreateSpriteImage("GuideHand", parent, UiKit.T0GuideHandPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.AddShadow(hand, new Color(0.06f, 0.08f, 0.09f, 0.50f), 4f, -6f);
            var hrt = (RectTransform)hand.transform;
            if (anchorBottom)
            {
                hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0f);
            }
            else
            {
                hrt.anchorMin = hrt.anchorMax = new Vector2(0.5f, 0.5f);
            }
            hrt.pivot = new Vector2(0.062f, 0.980f);
            hrt.anchoredPosition = tipPos;
            hrt.sizeDelta = new Vector2(size, size);
            if (animateTap)
            {
                hrt.gameObject.AddComponent<GuideHandTapTicker>();
            }
            return hrt;
        }

        // ═══════════ 1. T0 小灵宣白青玉对话卷框（零程序手画胶囊/圆环） ═══════════

        public static RectTransform CreateLingGuideBubble(
            Transform parent,
            string text,
            float maxWidth = 640f,
            float portraitSize = 148f,
            int textSize = 32,
            string footer = null)
        {
            int safeFont = Mathf.Max(30, textSize);
            const float padX = 36f;
            const float padY = 28f;
            const float gap = 22f;
            const float speakerH = 44f;

            float boxW = Mathf.Clamp(padX * 2f + portraitSize + gap + maxWidth, 640f, 996f);
            float textX = padX + portraitSize + gap;
            float textW = boxW - textX - padX;

            // 先用 9-Slice 宣白青玉雕花卷框构底，随后精准测高，彻底告别廉价程序方框
            var plate = UiKit.CreateT0Panel("LingGuideBubble", parent, UiKit.T0GuideDialoguePath, raycast: false, targetW: boxW, targetH: 210f);
            UiKit.AddShadow(plate, new Color(0.04f, 0.08f, 0.09f, 0.48f), 0f, -10f);
            var rt = (RectTransform)plate.transform;

            var body = UiKit.CreateText("Body", rt, text, safeFont, UiTheme.Hex(0x2D1E10), TextAnchor.UpperLeft, false, true);
            body.supportRichText = true;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.26f;

            float textH = UiTooltipKit.MeasureWrappedHeight(body, textW, minHeight: safeFont * 1.45f, padY: 10f);
            float footerH = string.IsNullOrEmpty(footer) ? 0f : 48f;
            float totalTextH = speakerH + 12f + textH + (footerH > 0f ? footerH + 8f : 0f);
            float boxH = Mathf.Max(portraitSize + padY * 2f + 10f, totalTextH + padY * 2f + 12f);

            rt.sizeDelta = new Vector2(boxW, boxH);
            UiKit.ApplySmartNineSlice(plate, boxH, boxW);

            // 左侧小灵雕金翠玉圆徽头像（使用实绘雕金莲环 T0SkinRingActivePath，零程序圆环！）
            float portraitTop = (boxH - portraitSize) * 0.5f - 2f;
            var portraitGlow = UiKit.CreateImage("PortraitGlow", rt, new Color(1.00f, 0.88f, 0.44f, 0.36f), raycast: false);
            portraitGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopLeft((RectTransform)portraitGlow.transform, padX - 14f, portraitTop - 14f, portraitSize + 28f, portraitSize + 28f);

            var portraitHost = UiKit.CreateRect("PortraitHost", rt);
            var prt = UiKit.AnchorTopLeft(portraitHost, padX, portraitTop, portraitSize, portraitSize);
            var portrait = UiKit.CreateSpriteImage("Xiaoling", prt, XiaolingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)portrait.transform, 10f, 10f, 10f, 10f);
            var ringArt = UiKit.CreateSpriteImage("PortraitRing", prt, UiKit.T0SkinRingActivePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)ringArt.transform, -4f, -4f, -4f, -4f);

            float topY = (boxH - totalTextH) * 0.5f;

            // 顶部实体雕花翠玉名签「小灵」（零程序 CreatePill！）
            var spkBg = UiKit.CreateT0Panel("SpeakerPlaque", rt, UiKit.T0MiniBtnJadePath, raycast: false, targetW: 146f, targetH: speakerH);
            var spkRt = UiKit.AnchorTopLeft((RectTransform)spkBg.transform, textX, topY, 146f, speakerH);
            var speaker = UiKit.CreateText("Speaker", spkRt, "小灵", 30, UiTheme.Hex(0xFFF6D4), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)speaker.transform, 8f, 0f, 8f, 0f);
            UiKit.AddOutline(speaker, UiTheme.Hex(0x06201A, 0.96f), 1.8f);

            // 细金饰线点缀在名签右侧
            var topLine = UiKit.CreateImage("HeaderRule", rt, new Color(0.76f, 0.60f, 0.28f, 0.42f), raycast: false);
            UiKit.AnchorTopLeft((RectTransform)topLine.transform, textX + 158f, topY + speakerH * 0.5f - 1f, Mathf.Max(40f, textW - 162f), 2f);

            UiKit.AnchorTopLeft((RectTransform)body.transform, textX, topY + speakerH + 12f, textW, textH + 8f);

            if (!string.IsNullOrEmpty(footer))
            {
                var footBg = UiKit.CreateT0Panel("FooterPlaque", rt, UiKit.T0MiniBtnGoldPath, raycast: false, targetW: 196f, targetH: 44f);
                var foot = UiKit.CreateText("Footer", footBg.transform, footer, 30, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
                foot.horizontalOverflow = HorizontalWrapMode.Overflow;
                float fw = Mathf.Max(184f, foot.preferredWidth + 44f);
                UiKit.AnchorBottomRight((RectTransform)footBg.transform, padX, padY - 2f, fw, 44f);
                UiKit.ApplySmartNineSlice(footBg, 44f, fw);
                UiKit.Stretch((RectTransform)foot.transform, 10f, 0f, 10f, 0f);
                UiKit.AddOutline(foot, UiTheme.Hex(0x4A2204, 0.96f), 1.8f);
            }

            // 温和入场弹动（TooltipPopEntrance 内安全复用 CanvasGroup）
            rt.gameObject.AddComponent<TooltipPopEntrance>();
            return rt;
        }

        /// <summary>
        /// T0 极简明确新手行动指引框（~118px 单行精炼高度，零冗余名签/装饰线，高对比宣白卷框 + 迷你小灵圆徽 + 朱砂高亮动作词，100% 触控穿透）：
        /// 让新手 0.5 秒一眼看懂此刻唯一要做的动作，彻底告别大篇幅话痨气泡！
        /// </summary>
        public static (RectTransform root, Text label) CreateCompactTaskBanner(
            Transform parent,
            string text,
            float maxWidth = 700f,
            int textSize = 34)
        {
            int safeFont = Mathf.Max(30, textSize);
            const float padX = 28f;
            const float padY = 18f;
            const float badgeSize = 82f;
            const float gap = 18f;

            float maxTextW = Mathf.Clamp(maxWidth, 360f, 760f);
            float initBoxW = padX * 2f + badgeSize + gap + maxTextW;

            var plate = UiKit.CreateT0Panel("CompactTaskBanner", parent, UiKit.T0GuideDialoguePath, raycast: false, targetW: initBoxW, targetH: 118f);
            UiKit.AddShadow(plate, new Color(0.04f, 0.08f, 0.09f, 0.44f), 0f, -8f);
            var rt = (RectTransform)plate.transform;

            var body = UiKit.CreateText("Body", rt, text ?? "", safeFont, UiTheme.Hex(0x23170B), TextAnchor.MiddleLeft, false, true);
            body.supportRichText = true;
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.18f;

            float prefSingleW = Mathf.Ceil(body.preferredWidth) + 20f;
            float textW = Mathf.Clamp(prefSingleW, 280f, maxTextW);
            float textH = UiTooltipKit.MeasureWrappedHeight(body, textW, minHeight: safeFont * 1.40f, padY: 6f);
            float boxW = Mathf.Clamp(padX * 2f + badgeSize + gap + textW + 8f, 480f, 920f);
            float boxH = Mathf.Max(badgeSize + padY * 2f, textH + padY * 2f + 6f);
            float textX = padX + badgeSize + gap;

            rt.sizeDelta = new Vector2(boxW, boxH);
            UiKit.ApplySmartNineSlice(plate, boxH, boxW);

            float badgeTop = (boxH - badgeSize) * 0.5f;
            var glow = UiKit.CreateImage("BadgeGlow", rt, new Color(1.00f, 0.88f, 0.44f, 0.34f), raycast: false);
            glow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopLeft((RectTransform)glow.transform, padX - 10f, badgeTop - 10f, badgeSize + 20f, badgeSize + 20f);

            var badgeHost = UiKit.CreateRect("BadgeHost", rt);
            var brt = UiKit.AnchorTopLeft(badgeHost, padX, badgeTop, badgeSize, badgeSize);
            var portrait = UiKit.CreateSpriteImage("Xiaoling", brt, XiaolingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)portrait.transform, 6f, 6f, 6f, 6f);
            var ringArt = UiKit.CreateSpriteImage("BadgeRing", brt, UiKit.T0SkinRingActivePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)ringArt.transform, -3f, -3f, -3f, -3f);

            UiKit.AnchorTopLeft((RectTransform)body.transform, textX, (boxH - textH) * 0.5f, textW, textH);

            rt.gameObject.AddComponent<TooltipPopEntrance>();
            var cg = rt.GetComponent<CanvasGroup>() ?? rt.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            var graphics = rt.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null) graphics[i].raycastTarget = false;
            }
            return (rt, body);
        }

        /// <summary>动态更新极简行动指引框文案并自适应收紧外框宽度，杜绝短文案右侧大片空白或长文案折行溢出。</summary>
        public static void UpdateCompactTaskBannerText(RectTransform bannerRt, Text label, string newText, float maxWidth = 700f)
        {
            if (bannerRt == null || label == null || string.IsNullOrEmpty(newText)) return;
            const float padX = 28f;
            const float padY = 18f;
            const float badgeSize = 82f;
            const float gap = 18f;
            float maxTextW = Mathf.Clamp(maxWidth, 360f, 760f);

            label.text = newText;
            float prefSingleW = Mathf.Ceil(label.preferredWidth) + 20f;
            float textW = Mathf.Clamp(prefSingleW, 280f, maxTextW);
            float textH = UiTooltipKit.MeasureWrappedHeight(label, textW, minHeight: label.fontSize * 1.40f, padY: 6f);
            float boxW = Mathf.Clamp(padX * 2f + badgeSize + gap + textW + 8f, 480f, 920f);
            float boxH = Mathf.Max(badgeSize + padY * 2f, textH + padY * 2f + 6f);
            float textX = padX + badgeSize + gap;

            bannerRt.sizeDelta = new Vector2(boxW, boxH);
            UiKit.AnchorTopLeft((RectTransform)label.transform, textX, (boxH - textH) * 0.5f, textW, textH);
            var plate = bannerRt.GetComponent<Image>();
            if (plate != null) UiKit.ApplySmartNineSlice(plate, boxH, boxW);
        }

        /// <summary>挂载常驻极简行动指引框（不自动消失，直到玩家完成对应操作后手动移除；单槽防叠）。</summary>
        public static (RectTransform root, Text label) ShowPersistentTaskBanner(
            RectTransform parent,
            string text,
            float bottomOffset = 220f,
            bool anchorTop = false,
            float topOffset = 0f,
            float maxWidth = 700f)
        {
            if (parent == null || string.IsNullOrEmpty(text)) return (null, null);
            ClearCompactTaskBanners(parent);

            var (rt, lbl) = CreateCompactTaskBanner(parent, text, maxWidth: maxWidth, textSize: 34);
            if (anchorTop)
            {
                UiKit.AnchorTop(rt, topOffset, rt.sizeDelta.x, rt.sizeDelta.y);
            }
            else
            {
                UiKit.AnchorBottom(rt, bottomOffset, rt.sizeDelta.x, rt.sizeDelta.y);
            }
            rt.gameObject.AddComponent<GuideCompactTaskMarker>();
            return (rt, lbl);
        }

        public static void ClearCompactTaskBanners(RectTransform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child != null && (child.GetComponent<GuideAutoFade>() != null || child.GetComponent<GuideCompactTaskMarker>() != null))
                {
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }

        // ═══════════ 1B. T0 玩法因果原理简卡（珠→宠→怪视觉连线 + 2短行图文公式 + 点按钮再动手，绝不闪没） ═══════════

        public sealed class BattleConceptHighlight
        {
            public Vector2 PosTopLeft;
            public float RingSizePx = 128f;
            public string TagText;
            public float TagOffsetY = -80f;
            public Color AccentColor = new Color(1f, 0.86f, 0.36f, 1f);
        }

        public sealed class BattleConceptRow
        {
            public string IconPath;
            public string Text;
        }

        /// <summary>
        /// 展示极简清晰的玩法因果教学简卡：
        /// - 轻透暗幕不遮死画面，高亮底部灵珠 ↔ 中部灵宠 ↔ 顶部弱点，并用金色流光箭头直接串成因果线；
        /// - 卡片内仅含 1 枚步骤翡翠标 + 2 行图文原理公式（32px 大字）+ 1 枚鎏金「知道了」确认钮，玩家看懂再动手，彻底杜绝无脑点手指与来不及看字！
        /// </summary>
        public static GameObject ShowBattleConceptCard(
            RectTransform parent,
            string stepBadge,
            IList<BattleConceptRow> rows,
            string ctaLabel,
            float cardTopOffset,
            Action onConfirm,
            IList<BattleConceptHighlight> highlights = null,
            bool connectHighlightsSequentially = false,
            string elementCycleEnemyElement = null)
        {
            if (parent == null) { onConfirm?.Invoke(); return null; }

            var rootGo = new GameObject("BattleConceptOverlay", typeof(RectTransform));
            rootGo.transform.SetParent(parent, false);
            var rootRt = (RectTransform)rootGo.transform;
            UiKit.Stretch(rootRt);

            // 1. 轻透柔幕（保留战场/宠栏/棋盘清晰可见，拦截误触让玩家安心看懂再动手）
            var scrim = UiKit.CreateImage("ConceptScrim", rootRt, new Color(0.03f, 0.08f, 0.11f, 0.34f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 2. 因果聚光连线与发光环（先画连线再叠光环与标签，视觉因果一线贯通！）
            if (highlights != null && highlights.Count > 0)
            {
                var arrowSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png");
                if (connectHighlightsSequentially && highlights.Count >= 2)
                {
                    for (int i = 0; i < highlights.Count - 1; i++)
                    {
                        Vector2 p1 = highlights[i].PosTopLeft;
                        Vector2 p2 = highlights[i + 1].PosTopLeft;
                        Vector2 diff = p2 - p1;
                        float dist = diff.magnitude;
                        if (dist < 24f) continue;
                        float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;

                        var glow = UiKit.CreateImage($"ConceptBeamGlow_{i}", rootRt, new Color(1.00f, 0.84f, 0.32f, 0.62f), raycast: false);
                        glow.sprite = UiSprites.SoftRadialAura();
                        var grt = glow.rectTransform;
                        grt.anchorMin = grt.anchorMax = new Vector2(0f, 1f);
                        grt.pivot = new Vector2(0f, 0.5f);
                        grt.anchoredPosition = p1;
                        grt.sizeDelta = new Vector2(dist, 44f);
                        grt.localRotation = Quaternion.Euler(0f, 0f, angle);

                        var core = UiKit.CreateImage($"ConceptBeamCore_{i}", rootRt, new Color(1.00f, 0.96f, 0.74f, 0.94f), raycast: false);
                        core.sprite = UiSprites.SoftGoldHalo();
                        var crtBeam = core.rectTransform;
                        crtBeam.anchorMin = crtBeam.anchorMax = new Vector2(0f, 1f);
                        crtBeam.pivot = new Vector2(0f, 0.5f);
                        crtBeam.anchoredPosition = p1;
                        crtBeam.sizeDelta = new Vector2(dist, 16f);
                        crtBeam.localRotation = Quaternion.Euler(0f, 0f, angle);

                        if (arrowSp != null)
                        {
                            var arr = UiKit.CreateImage($"ConceptBeamArrow_{i}", rootRt, UiTheme.Hex(0xFFEB8A), raycast: false);
                            arr.sprite = arrowSp;
                            arr.preserveAspect = true;
                            var art = arr.rectTransform;
                            art.anchorMin = art.anchorMax = new Vector2(0f, 1f);
                            art.pivot = new Vector2(0.5f, 0.5f);
                            art.anchoredPosition = (p1 + p2) * 0.5f;
                            art.sizeDelta = new Vector2(46f, 46f);
                            art.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);
                        }
                    }
                }

                for (int i = 0; i < highlights.Count; i++)
                {
                    var h = highlights[i];
                    if (h == null) continue;
                    float sz = Mathf.Max(64f, h.RingSizePx);

                    var aura = UiKit.CreateImage($"ConceptAura_{i}", rootRt, new Color(h.AccentColor.r, h.AccentColor.g, h.AccentColor.b, 0.44f), raycast: false);
                    aura.sprite = UiSprites.SoftRadialAura();
                    var artA = aura.rectTransform;
                    artA.anchorMin = artA.anchorMax = new Vector2(0f, 1f);
                    artA.pivot = new Vector2(0.5f, 0.5f);
                    artA.anchoredPosition = h.PosTopLeft;
                    artA.sizeDelta = new Vector2(sz + 52f, sz + 52f);

                    var ring = UiKit.CreateSpriteImage($"ConceptRing_{i}", rootRt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                    var rrt = ring.rectTransform;
                    rrt.anchorMin = rrt.anchorMax = new Vector2(0f, 1f);
                    rrt.pivot = new Vector2(0.5f, 0.5f);
                    rrt.anchoredPosition = h.PosTopLeft;
                    rrt.sizeDelta = new Vector2(sz, sz);
                    ring.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 18f;

                    if (!string.IsNullOrEmpty(h.TagText))
                    {
                        var pill = UiKit.CreatePill($"ConceptTag_{i}", rootRt, UiTheme.Hex(0x0D1E27, 0.94f), UiTheme.Hex(0xFFD978, 0.92f), 2.0f);
                        var prt = (RectTransform)pill.transform;
                        prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
                        prt.pivot = new Vector2(0.5f, 0.5f);
                        var tagTxt = UiKit.CreateText("T", prt, h.TagText, 30, UiTheme.Hex(0xFFF6D4), TextAnchor.MiddleCenter, false, true);
                        tagTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                        float pillW = Mathf.Clamp(tagTxt.preferredWidth + 36f, 152f, 340f);
                        float clampedX = Mathf.Clamp(h.PosTopLeft.x, pillW * 0.5f + 16f, PortraitViewport.DesignW - pillW * 0.5f - 16f);
                        prt.anchoredPosition = new Vector2(clampedX, h.PosTopLeft.y + h.TagOffsetY);
                        prt.sizeDelta = new Vector2(pillW, 46f);
                        UiKit.Stretch((RectTransform)tagTxt.transform, 10f, 0f, 10f, 0f);
                        UiKit.AddOutline(tagTxt, UiTheme.Hex(0x061016, 0.96f), 1.8f);
                    }
                }
            }

            // 3. 中央 T0 宣白青玉因果原理卡（32px 清晰大字 + 可选五珠循环克制示意图 + 真实灵珠图标 + 鎏金确认钮）
            bool hasCycleDiagram = !string.IsNullOrEmpty(elementCycleEnemyElement);
            const float cardW = 900f;
            const float padX = 34f;
            float padTop = hasCycleDiagram ? 18f : 24f;
            float padBot = hasCycleDiagram ? 18f : 24f;
            const float badgeH = 46f;
            float rowGap = hasCycleDiagram ? 10f : 14f;
            float ctaH = hasCycleDiagram ? 82f : 88f;

            var plate = UiKit.CreateT0Panel("ConceptCard", rootRt, UiKit.T0GuideDialoguePath, raycast: true, targetW: cardW, targetH: hasCycleDiagram ? 526f : 356f);
            UiKit.AddShadow(plate, new Color(0.03f, 0.07f, 0.09f, 0.56f), 0f, -12f);
            var cardRt = (RectTransform)plate.transform;

            // 顶部翡翠步骤名签
            float curY = padTop;
            var badgeBg = UiKit.CreateT0Panel("StepBadge", cardRt, UiKit.T0MiniBtnJadePath, raycast: false, targetW: 540f, targetH: badgeH);
            var stepTxt = UiKit.CreateText("StepTxt", badgeBg.transform, stepBadge ?? "玩法教学", 30, UiTheme.Hex(0xFFF7D8), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            stepTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            float badgeW = Mathf.Clamp(stepTxt.preferredWidth + 64f, 340f, cardW - padX * 2f);
            UiKit.AnchorTop((RectTransform)badgeBg.transform, curY, badgeW, badgeH);
            UiKit.ApplySmartNineSlice(badgeBg, badgeH, badgeW);
            UiKit.Stretch((RectTransform)stepTxt.transform, 16f, 0f, 16f, 0f);
            UiKit.AddOutline(stepTxt, UiTheme.Hex(0x06201A, 0.96f), 1.8f);
            curY += badgeH + (hasCycleDiagram ? 12f : 18f);

            // 可选内嵌：五行克制循环示意图（金 → 木 → 土 → 水 → 火 → 金，高亮当前敌军与克制珠！）
            if (hasCycleDiagram)
            {
                const float diagH = 228f;
                var diagRt = CreateElementCycleDiagram(cardRt, elementCycleEnemyElement, cardW - padX * 2f, diagH);
                UiKit.AnchorTop(diagRt, curY, cardW - padX * 2f, diagH);
                curY += diagH + 12f;
            }

            // 1~2 行简洁图文公式
            if (rows != null)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row == null || string.IsNullOrEmpty(row.Text)) continue;
                    bool hasIcon = !string.IsNullOrEmpty(row.IconPath);
                    float iconSz = hasCycleDiagram ? 44f : 50f;
                    float textLeft = padX + (hasIcon ? (iconSz + 12f) : 8f);
                    float textW = cardW - textLeft - padX;

                    var rowTxt = UiKit.CreateText($"RowTxt_{i}", cardRt, row.Text, hasCycleDiagram ? 31 : 32, UiTheme.Hex(0x23170B), TextAnchor.MiddleLeft, false, true);
                    rowTxt.supportRichText = true;
                    rowTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                    rowTxt.verticalOverflow = VerticalWrapMode.Overflow;
                    rowTxt.lineSpacing = 1.16f;
                    float rowTextH = UiTooltipKit.MeasureWrappedHeight(rowTxt, textW, minHeight: 42f, padY: 3f);
                    float rowH = Mathf.Max(hasIcon ? iconSz : 42f, rowTextH);

                    if (hasIcon)
                    {
                        var ic = UiKit.CreateSpriteImage($"RowIcon_{i}", cardRt, row.IconPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                        UiKit.AnchorTopLeft((RectTransform)ic.transform, padX, curY + (rowH - iconSz) * 0.5f, iconSz, iconSz);
                    }
                    UiKit.AnchorTopLeft((RectTransform)rowTxt.transform, textLeft, curY + (rowH - rowTextH) * 0.5f, textW, rowTextH);
                    curY += rowH + rowGap;
                }
            }

            curY += hasCycleDiagram ? 2f : 6f;
            var confirmBtn = UiKit.CreateT0SculptedButton(
                "ConceptConfirmBtn",
                cardRt,
                string.IsNullOrEmpty(ctaLabel) ? "知道了，动手试试 ›" : ctaLabel,
                null,
                isGold: true,
                () =>
                {
                    AudioManager.PlayUiClick(0.9f);
                    if (rootGo != null) UnityEngine.Object.Destroy(rootGo);
                    onConfirm?.Invoke();
                },
                targetW: 432f,
                targetH: ctaH,
                withSheen: true);
            UiKit.AnchorTop((RectTransform)confirmBtn.transform, curY, 432f, ctaH);
            curY += ctaH + padBot;

            float totalH = Mathf.Max(280f, curY);
            UiKit.AnchorTop(cardRt, cardTopOffset, cardW, totalH);
            UiKit.ApplySmartNineSlice(plate, totalH, cardW);
            cardRt.gameObject.AddComponent<TooltipPopEntrance>();

            return rootGo;
        }

        /// <summary>
        /// 绘制「五行克制循环示意图」（金 → 木 → 土 → 水 → 火 → 金）：
        /// 5 颗真实灵珠呈五边形循环排布 + 5 枚顺时针箭头，并动态点亮「当前敌军」与指向它的「打它 ×1.75」克制珠，一眼悟透克制关系！
        /// </summary>
        public static RectTransform CreateElementCycleDiagram(
            RectTransform parent,
            string enemyElement,
            float width = 832f,
            float height = 228f)
        {
            var well = UiKit.CreateRoundedPanel("ElementCycleDiagram", parent, UiTheme.Hex(0xE8E1CE, 0.96f), UiTheme.Hex(0xC2A360, 0.78f), 18, 1.8f, raycast: false);
            var drt = (RectTransform)well.transform;
            drt.sizeDelta = new Vector2(width, height);

            string enemyEl = string.IsNullOrEmpty(enemyElement) ? "wood" : enemyElement;
            string counterEl = BattleCoachEngine.CounterElementOf(enemyEl);

            // 严格对齐 balance.json 五行顺时针相克链：金 → 木 → 土 → 水 → 火 → 金
            string[] elems = { "metal", "wood", "earth", "water", "fire" };
            string[] names = { "金", "木", "土", "水", "火" };
            Vector2[] pos =
            {
                new Vector2(0f, 66f),       // 金（顶）
                new Vector2(180f, 8f),      // 木（右上）
                new Vector2(110f, -64f),    // 土（右下）
                new Vector2(-110f, -64f),   // 水（左下）
                new Vector2(-180f, 8f),     // 火（左上）
            };

            // 1. 中央柔和聚焦提示「克制 ×1.75」
            var centerAura = UiKit.CreateImage("CenterAura", drt, new Color(1.00f, 0.88f, 0.48f, 0.32f), raycast: false);
            centerAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)centerAura.transform, 0f, -8f, 210f, 96f);

            var centerTxt = UiKit.CreateText("CenterRule", drt, "克制 ×1.75", 30, UiTheme.Hex(0xA82814), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)centerTxt.transform, 0f, -8f, 196f, 40f);

            // 2. 五条顺时针克制箭头（当前克制边用亮金流光加粗放大，其余四边柔和青铜清晰示意完整闭环）
            var arrowSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png");
            for (int i = 0; i < 5; i++)
            {
                int next = (i + 1) % 5;
                bool activeEdge = elems[i] == counterEl && elems[next] == enemyEl;
                Vector2 p1 = pos[i];
                Vector2 p2 = pos[next];
                Vector2 dir = (p2 - p1).normalized;
                Vector2 a = p1 + dir * 40f;
                Vector2 b = p2 - dir * 40f;
                Vector2 seg = b - a;
                float segLen = Mathf.Max(16f, seg.magnitude);
                float angle = Mathf.Atan2(seg.y, seg.x) * Mathf.Rad2Deg;
                Vector2 mid = (a + b) * 0.5f;

                if (activeEdge)
                {
                    var glow = UiKit.CreateImage($"CycleGlow_{i}", drt, new Color(1.00f, 0.78f, 0.14f, 0.76f), raycast: false);
                    glow.sprite = UiSprites.SoftRadialAura();
                    var grt = UiKit.AnchorCenter(glow.rectTransform, mid.x, mid.y, segLen + 26f, 34f);
                    grt.localRotation = Quaternion.Euler(0f, 0f, angle);
                }

                var shaft = UiKit.CreateImage($"CycleShaft_{i}", drt, activeEdge ? UiTheme.Hex(0xD9580E) : UiTheme.Hex(0x8D7449, 0.64f), raycast: false);
                shaft.sprite = UiSprites.WhitePill();
                shaft.type = Image.Type.Sliced;
                var srt = UiKit.AnchorCenter(shaft.rectTransform, mid.x, mid.y, segLen, activeEdge ? 11f : 6f);
                srt.localRotation = Quaternion.Euler(0f, 0f, angle);

                if (arrowSp != null)
                {
                    var head = UiKit.CreateImage($"CycleArrow_{i}", drt, activeEdge ? UiTheme.Hex(0xC9380C) : UiTheme.Hex(0x7C6136, 0.84f), raycast: false);
                    head.sprite = arrowSp;
                    head.preserveAspect = true;
                    float hsz = activeEdge ? 38f : 26f;
                    var hrt = UiKit.AnchorCenter(head.rectTransform, mid.x, mid.y, hsz, hsz);
                    hrt.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);
                }
            }

            // 3. 五颗真实手绘灵珠 + 字标 + 动态「打它 ×1.75」与「当前敌军」角标
            for (int i = 0; i < 5; i++)
            {
                string el = elems[i];
                bool isCounter = el == counterEl;
                bool isEnemy = el == enemyEl;
                Vector2 p = pos[i];
                float orbSz = (isCounter || isEnemy) ? 66f : 58f;

                if (isCounter)
                {
                    var aura = UiKit.CreateImage($"CounterAura_{i}", drt, new Color(1.00f, 0.84f, 0.24f, 0.56f), raycast: false);
                    aura.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorCenter(aura.rectTransform, p.x, p.y, 106f, 106f);

                    var ring = UiKit.CreateSpriteImage($"CounterRing_{i}", drt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                    UiKit.AnchorCenter(ring.rectTransform, p.x, p.y, 84f, 84f);
                    ring.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 20f;
                }
                else if (isEnemy)
                {
                    var aura = UiKit.CreateImage($"EnemyAura_{i}", drt, new Color(0.92f, 0.24f, 0.18f, 0.50f), raycast: false);
                    aura.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorCenter(aura.rectTransform, p.x, p.y, 100f, 100f);
                }

                var orbImg = UiKit.CreateSpriteImage($"CycleOrb_{el}", drt, AssetLoader.OrbImagePath(el), preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                UiKit.AnchorCenter(orbImg.rectTransform, p.x, p.y, orbSz, orbSz);

                var chTxt = UiKit.CreateText($"CycleLbl_{el}", drt, names[i], 30, UiTheme.Hex(0xFFFDF5), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorCenter((RectTransform)chTxt.transform, p.x, p.y, 50f, 40f);
                UiKit.AddOutline(chTxt, UiTheme.Hex(0x140E08, 0.98f), 2.4f);

                if (isCounter || isEnemy)
                {
                    string badgeStr = isCounter ? "打它 ×1.75" : "当前敌军";
                    Color fill = isCounter ? UiTheme.Hex(0xB63114, 0.96f) : UiTheme.Hex(0x2B1419, 0.95f);
                    Color rim = isCounter ? UiTheme.Hex(0xFFE07D, 0.98f) : UiTheme.Hex(0xFF8370, 0.95f);
                    float pillW = isCounter ? 188f : 158f;
                    Vector2 badgePos;
                    if (i == 0)
                        badgePos = new Vector2(isCounter ? -152f : 142f, 74f);
                    else if (i == 1)
                        badgePos = new Vector2(314f, 8f);
                    else if (i == 2)
                        badgePos = new Vector2(252f, -64f);
                    else if (i == 3)
                        badgePos = new Vector2(-252f, -64f);
                    else
                        badgePos = new Vector2(-314f, 8f);

                    var pill = UiKit.CreatePill($"CycleTag_{el}", drt, fill, rim, 2.0f);
                    var prt = UiKit.AnchorCenter((RectTransform)pill.transform, badgePos.x, badgePos.y, pillW, 40f);
                    var pt = UiKit.CreateText("T", prt, badgeStr, 30, UiTheme.Hex(0xFFF8DF), TextAnchor.MiddleCenter, false, true);
                    pt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.Stretch((RectTransform)pt.transform, 8f, 0f, 8f, 0f);
                    UiKit.AddOutline(pt, UiTheme.Hex(0x180906, 0.96f), 1.8f);
                }
            }

            return drt;
        }

        // ═══════════ 2. 首页开场引导（1:1 HomeStartGuide.ts） ═══════════

        public static HomeStartGuideHandle ShowHomeStartGuide(RectTransform parent, RectTransform stage1NodeRt)
        {
            if (PlayerData.Instance.IsTutorialDone("homeStart")) return null;
            var go = new GameObject("HomeStartGuide", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            UiKit.Stretch(rt);
            var h = go.AddComponent<HomeStartGuideHandle>();
            h.Init(stage1NodeRt);
            return h;
        }

        // ═══════════ 3. 功能解锁引导（1:1 FeatureUnlockGuide.ts · 秘境/通天塔） ═══════════

        public static bool ShowPendingFeatureUnlockChain(RectTransform parent, IAppRouter router)
        {
            var pd = PlayerData.Instance;
            var gates = BalanceDatabase.Instance?.Root?.Defaults?.FeatureGates;
            if (gates == null) return false;

            var queue = new List<FeatureGateDef>();
            string[] order = { "realm", "tower" };
            for (int i = 0; i < order.Length; i++)
            {
                if (!gates.TryGetValue(order[i], out var g) || g == null) continue;
                if (!pd.IsFeatureUnlocked(g.Id)) continue;
                if (string.IsNullOrEmpty(g.NoticeFlag) || pd.IsTutorialDone(g.NoticeFlag)) continue;
                queue.Add(g);
            }
            if (queue.Count == 0) return false;

            ShowFeatureUnlockAt(parent, router, queue, 0);
            return true;
        }

        private static void ShowFeatureUnlockAt(RectTransform parent, IAppRouter router, List<FeatureGateDef> queue, int idx)
        {
            if (parent == null || idx >= queue.Count) return;
            var gate = queue[idx];
            var pd = PlayerData.Instance;
            AnalyticsService.Instance.TrackFeatureUnlockNoticeShown(gate.Id);

            // 玩家阅读「五行秘境/通天塔已解锁」剧情对白期间即刻在后台高优先级预热目标场景全部 CDN 大图，
            // 点「前往」瞬间 0ms 直接命中内存缓存，彻底杜绝闪白与加载等待！
            if (gate.Id == "realm")
            {
                string todayEl = null;
                var sr = BalanceDatabase.Instance?.Root?.SecretRealm;
                if (sr?.Realms != null)
                {
                    for (int i = 0; i < sr.Realms.Count; i++)
                    {
                        if (SecretRealmService.IsOpenToday(sr.Realms[i])) { todayEl = sr.Realms[i].Element; break; }
                    }
                }
                AssetLoader.PrewarmSecretRealmAssets(todayEl);
            }
            else if (gate.Id == "tower")
            {
                AssetLoader.PrewarmTowerAssets();
            }

            var overlay = new GameObject($"FeatureUnlock_{gate.Id}", typeof(RectTransform));
            overlay.transform.SetParent(parent, false);
            var ort = (RectTransform)overlay.transform;
            UiKit.Stretch(ort);

            Action dismiss = () =>
            {
                pd.MarkTutorialDone(gate.NoticeFlag);
                AnalyticsService.Instance.TrackFeatureUnlockNoticeTapped(gate.Id);
                if (overlay != null) UnityEngine.Object.Destroy(overlay);
                ShowFeatureUnlockAt(parent, router, queue, idx + 1);
            };

            var scrim = UiKit.CreateButton("Scrim", ort, "", new Color(0.05f, 0.04f, 0.03f, 0.56f), Color.white, 30, dismiss);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 动态定位底部真实 Tab 中心位置，使用 T0 实体中空玉环 + 翠袖玉手精准指示（零程序圆环/文字箭头）
            var (targetX, targetBottomY) = ChromeWidgets.ResolveBottomNavTarget(gate.Id);
            CreateSculptedSpotlightRing(ort, new Vector2(targetX, targetBottomY), size: 196f, anchorBottom: true);
            CreateSculptedPointerHand(ort, new Vector2(targetX + 24f, targetBottomY + 24f), size: 124f, anchorBottom: true, animateTap: true);

            // 小灵气泡卡片（使用 balance.json 中真实的 gate.Notice 文案）
            string noticeCopy = !string.IsNullOrEmpty(gate.Notice)
                ? gate.Notice
                : $"【{gate.Name}】现已开启，快去体验吧～";
            var bubble = CreateLingGuideBubble(ort, $"【{gate.Name}已解锁】\n{noticeCopy}", maxWidth: 660f, portraitSize: 136f, textSize: 32);
            float bubbleBotY = targetBottomY + 230f;
            UiKit.AnchorBottom(bubble, bubbleBotY, bubble.sizeDelta.x, bubble.sizeDelta.y);

            // T0 立体雕花前往 / 稍后再看按钮
            string goLabel = gate.Id == "tower" ? "前往通天塔" : "前往秘境";
            var goBtn = UiKit.CreateT0SculptedButton("GoFeature", ort, goLabel, null, isGold: true, () =>
            {
                pd.MarkTutorialDone(gate.NoticeFlag);
                AnalyticsService.Instance.TrackFeatureUnlockNoticeTapped(gate.Id);
                if (overlay != null) UnityEngine.Object.Destroy(overlay);
                if (gate.Id == "tower") router?.OpenTower();
                else router?.OpenSecretRealm();
            }, targetW: 340f, targetH: 96f, withSheen: true);
            UiKit.AnchorBottom((RectTransform)goBtn.transform, bubbleBotY + bubble.sizeDelta.y + 24f, 340f, 96f, 178f);

            var okBtn = UiKit.CreateT0SculptedButton("OkFeature", ort, "稍后再看", null, isGold: false, dismiss, targetW: 280f, targetH: 96f, withSheen: false);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, bubbleBotY + bubble.sizeDelta.y + 24f, 280f, 96f, -158f);
        }

        // ═══════════ 4. 编队页珠色教学（1:1 battleCoach.teamOrbLine） ═══════════

        public static void TryShowTeamOrbCoach(RectTransform parent, StageDef stage, List<string> teamElements)
        {
            if (parent == null || stage == null) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("teamOrb")) return;
            if (stage.Chapter > 2) return;

            string counterEl = BattleCoachEngine.CounterElementOf(stage.Element);
            bool hasCounter = teamElements != null && teamElements.Contains(counterEl);
            string kind = hasCounter ? "praise" : "nudge";
            string text = hasCounter
                ? "点右上<color=#A82814>「一键配队」</color>，皇冠位是队长"
                : $"点右上<color=#A82814>「一键配队」</color>，自动克制{BalanceDatabase.ElementName(stage.Element)}怪！";

            pd.MarkTutorialDone("teamOrb");
            AnalyticsService.Instance.TrackTutorialStep("coach_hint", new Dictionary<string, object>
            {
                ["topic"] = "team",
                ["kind"] = kind,
            });
            ShowAutoFadeCoachBubble(parent, text, bottomOffset: 248f, durationSec: 8.0f);
        }

        public static void ShowAutoFadeCoachBubble(RectTransform parent, string text, float bottomOffset = 220f, float durationSec = 8.0f)
        {
            if (parent == null || string.IsNullOrEmpty(text)) return;

            // 单槽防叠：清除同层尚未淡出的旧自动教学气泡，避免叠框遮挡视野
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child != null && child.GetComponent<GuideAutoFade>() != null)
                {
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }

            var (bubble, _) = CreateCompactTaskBanner(parent, text, maxWidth: 700f, textSize: 33);
            UiKit.AnchorBottom(bubble, bottomOffset, bubble.sizeDelta.x, bubble.sizeDelta.y);

            // 根因防线：复用已有 CanvasGroup 并显式关闭射线拦截及子 Graphic raycastTarget，确保纯提示框 100% 穿透触控
            var cg = bubble.GetComponent<CanvasGroup>() ?? bubble.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            var graphics = bubble.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null) graphics[i].raycastTarget = false;
            }

            var fader = bubble.GetComponent<GuideAutoFade>() ?? bubble.gameObject.AddComponent<GuideAutoFade>();
            fader.Duration = Mathf.Max(5.5f, durationSec);
        }

        // ═══════════ 5. 章节 Boss 收服全屏庆典（1:1 BossPetReveal.ts） ═══════════

        public static void ShowBossPetReveal(RectTransform parent, PetDef pet, Action onDone)
        {
            if (parent == null || pet == null) { onDone?.Invoke(); return; }
            AudioManager.PlaySfx("boss", 0.72f);
            AudioManager.PlaySfx("gacha_reveal_rare", 0.9f);
            AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.GachaReveal);
            PlatformService.VibrateLong();

            var go = new GameObject("BossPetReveal", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            UiKit.Stretch(rt);

            var scrim = UiKit.CreateImage("Scrim", rt, new Color(0.05f, 0.04f, 0.08f, 0.88f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 背景旋转灵阵光环 + 五行专属手绘光阵 + T0 雕金翠玉中空灵环（零程序圆环）
            var elBackSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.ShowcaseBackdropSpritePath(pet.Element));
            if (elBackSp != null)
            {
                var elBack = UiKit.CreateImage("ElementBackdrop", rt, new Color(1f, 1f, 1f, 0.52f));
                elBack.sprite = elBackSp;
                elBack.preserveAspect = true;
                var ebrt = UiKit.AnchorCenter((RectTransform)elBack.transform, 0f, 80f, 740f, 740f);
                ebrt.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = -14f;
            }
            var circle = UiKit.CreateSpriteImage("Circle", rt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            circle.color = new Color(1f, 0.94f, 0.74f, 0.86f);
            var crt = UiKit.AnchorCenter((RectTransform)circle.transform, 0f, 80f, 760f, 760f);
            crt.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 18f;

            var halo = UiKit.CreateImage("Halo", rt, new Color(1f, 0.88f, 0.45f, 0.85f));
            halo.sprite = UiSprites.SoftGoldHalo();
            var hrt = UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 90f, 760f, 760f);
            hrt.gameObject.AddComponent<GuidePulseTicker>();

            // 顶部贺喜标语
            var banner = UiKit.CreateText("Banner", rt, "收服首领灵宠！", 62, UiTheme.Gold, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AddOutline(banner, UiTheme.TextMain, 3.5f);
            UiKit.AnchorTop((RectTransform)banner.transform, 190f, 860f, 84f);

            // 灵宠全身立绘（带呼吸浮起）
            var art = UiKit.CreateSpriteImage("PetArt", rt, AssetLoader.PetShowcasePath(pet.Id, 1), preserveAspect: true);
            var artRt = UiKit.AnchorCenter((RectTransform)art.transform, 0f, 80f, 620f, 620f);
            artRt.gameObject.AddComponent<GuideBounceTicker>().Amplitude = 10f;

            // 稀有度徽章 + 五行珠 + 书法名 + 定位标签
            var rb = UiKit.CreateRarityBadge(rt, pet.Rarity, 68f);
            UiKit.AnchorCenter(rb, -168f, -264f, rb.sizeDelta.x, rb.sizeDelta.y);

            var nm = UiKit.CreateText("Name", rt, pet.Name ?? pet.Id, 56, UiTheme.TextInverse, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AddOutline(nm, UiTheme.TextMain, 3f);
            UiKit.AnchorCenter((RectTransform)nm.transform, 24f, -264f, 480f, 72f);

            var roleBadge = UiKit.CreateRoleBadge(rt, pet.Role, height: 48f, fontSize: 30);
            UiKit.AnchorCenter(roleBadge, 0f, -334f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            var sub = UiKit.CreateText("Sub", rt, "已加入灵宠图鉴，可在编队中上阵并肩作战！", 34, UiTheme.Hex(0xFFEBC2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)sub.transform, 0f, -402f, 820f, 44f);

            // 金色粒子 + 五行专属手绘微粒爆发
            SceneFx.SpawnSparkBurst(rt, new Vector2(0f, 80f), UiTheme.Gold, 16);
            SceneFx.SpawnElementalBurst(rt, new Vector2(0f, 80f), pet.Element, 16);

            var okBtn = UiKit.CreateT0SculptedButton("AcceptPet", rt, "收入囊中", null, isGold: true, () =>
            {
                AudioManager.PlayRewardGet();
                if (go != null) UnityEngine.Object.Destroy(go);
                onDone?.Invoke();
            }, targetW: 440f, targetH: 108f, withSheen: true);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 148f, 440f, 108f);
        }
    }

    // ═══════════ 首页两段式引导控制器 ═══════════

    public sealed class HomeStartGuideHandle : MonoBehaviour
    {
        private RectTransform _welcomeRoot;
        private RectTransform _pointRoot;
        private RectTransform _targetNode;
        private bool _active;

        public void Init(RectTransform targetNode)
        {
            _targetNode = targetNode;
            _active = true;
            var root = (RectTransform)transform;

            // Phase 1: 小灵宣白青玉卷框欢迎卡（轻柔暗幕 + 点任意处翻页 + 广播级统一音量欢迎配音）
            _welcomeRoot = UiKit.CreateRect("WelcomePhase", root);
            UiKit.Stretch(_welcomeRoot);

            var scrim = UiKit.CreateButton("WelcomeHit", _welcomeRoot, "", new Color(0.03f, 0.06f, 0.08f, 0.48f), Color.white, 30, AdvanceToPoint);
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = GuideOverlays.CreateLingGuideBubble(
                _welcomeRoot, GuideOverlays.HomeWelcomeTip,
                maxWidth: 610f, portraitSize: 156f, textSize: 34, footer: "点击继续 ›");
            UiKit.AnchorCenter(card, 0f, 330f, card.sizeDelta.x, card.sizeDelta.y);
            AudioManager.PlayMascotWelcomeVoice();

            // Phase 2: 非阻塞四边聚光挖空 + 24K 雕金聚光框精确包覆「开始挑战」 + 翠袖玉手点按指示
            _pointRoot = UiKit.CreateRect("PointPhase", root);
            UiKit.Stretch(_pointRoot);
            _pointRoot.gameObject.SetActive(false);

            AnalyticsService.Instance.TrackTutorialStep("home_start_shown");
        }

        public void ForceAdvanceToPointForAudit() => AdvanceToPoint();

        private void AdvanceToPoint()
        {
            if (!_active) return;
            AudioManager.PlaySfx("ui_click", 0.72f);
            AnalyticsService.Instance.TrackTutorialStep("home_welcome_continue");
            if (_welcomeRoot != null) _welcomeRoot.gameObject.SetActive(false);
            if (_pointRoot == null) return;

            _pointRoot.gameObject.SetActive(true);
            UiKit.ClearChildren(_pointRoot);

            // 强制刷新 Canvas 布局后按目标四角世界坐标精确求取真实几何中心与宽高（彻底根治 pivot=(0,0) 偏移）
            Canvas.ForceUpdateCanvases();
            Rect targetRect = GuideOverlays.ComputeTargetRectIn(_targetNode, _pointRoot);

            // 1. 四边非阻塞聚光暗幕（精确挖空「开始挑战」按钮透亮聚焦，且不锁死任何触控）
            GuideOverlays.CreateSpotlightCutoutCurtain(_pointRoot, targetRect, pad: 10f, dimAlpha: 0.40f);

            // 2. T0 24K 鎏金中空 9-Slice 聚光框（紧贴「开始挑战」全宽全高呼吸发光）
            GuideOverlays.CreateSculptedSpotlightRect(_pointRoot, targetRect, padX: 14f, padY: 12f);

            // 3. T0 仙侠翠袖玉手（食指尖精准落于「开始挑战」右中段，绝不遮挡标题文字）
            Vector2 handTip = targetRect.center + new Vector2(Mathf.Min(118f, targetRect.width * 0.22f), -8f);
            GuideOverlays.CreateSculptedPointerHand(_pointRoot, handTip, size: 128f, anchorBottom: false, animateTap: true);

            // 4. T0 极简明确指引框（置庭院远桥静谧区 y=+330，让五宠正脸、关卡头饰与底部「开始挑战」全部 100% 完整露脸！）
            var (tip, _) = GuideOverlays.CreateCompactTaskBanner(_pointRoot, GuideOverlays.HomeStartTip, maxWidth: 640f, textSize: 34);
            UiKit.AnchorCenter(tip, 0f, 330f, tip.sizeDelta.x, tip.sizeDelta.y);
        }

        public void Complete()
        {
            if (!_active) return;
            _active = false;
            PlayerData.Instance.MarkTutorialDone("homeStart");
            AnalyticsService.Instance.TrackTutorialStep("home_start_tapped");
            Destroy(gameObject);
        }
    }

    // ═══════════ 棋盘真实拖珠示范算法与可视化（1:1 dragHintPath.ts + BattleDragHint.ts） ═══════════

    public static class DragHintPathFinder
    {
        public struct HintPath
        {
            public int FromR, FromC, ToR, ToC;
        }

        public static HintPath? FindPath(BoardModel board, Func<string, bool> isUseful = null)
        {
            if (board == null) return null;
            if (board.FindMatches().Count > 0) return null;

            HintPath? fallback = null;
            int[] drs = { 0, 1 };
            int[] dcs = { 1, 0 };

            for (int r = 0; r < board.Rows; r++)
            {
                for (int c = 0; c < board.Cols; c++)
                {
                    string orb = board.Get(r, c);
                    if (string.IsNullOrEmpty(orb) || board.IsLocked(r, c)) continue;
                    for (int d = 0; d < 2; d++)
                    {
                        int nr = r + drs[d];
                        int nc = c + dcs[d];
                        if (!board.InBounds(nr, nc)) continue;
                        string other = board.Get(nr, nc);
                        if (string.IsNullOrEmpty(other) || board.IsLocked(nr, nc) || other == orb) continue;

                        string matchedOrb = null;
                        board.Swap(r, c, nr, nc);
                        try
                        {
                            var groups = board.FindMatches();
                            for (int g = 0; g < groups.Count; g++)
                            {
                                var cells = groups[g].Cells;
                                for (int k = 0; k < cells.Count; k++)
                                {
                                    if ((cells[k].R == r && cells[k].C == c) || (cells[k].R == nr && cells[k].C == nc))
                                    {
                                        matchedOrb = groups[g].Orb;
                                        break;
                                    }
                                }
                                if (matchedOrb != null) break;
                            }
                        }
                        finally
                        {
                            board.Swap(r, c, nr, nc);
                        }

                        if (matchedOrb == null) continue;
                        var p = new HintPath { FromR = r, FromC = c, ToR = nr, ToC = nc };
                        if (isUseful == null || isUseful(matchedOrb)) return p;
                        if (!fallback.HasValue) fallback = p;
                    }
                }
            }
            return fallback;
        }

        /// <summary>
        /// 搜索 2~3 步折线自由拖珠路径（用于 1-1 第 2 步教玩家「按住不放连续穿行多格打多连击」）：
        /// 优先返回能形成 ≥2 连击的真实 2~3 步路径，其次返回任意 2~3 步可消路径，最后兜底回退单步 FindPath。
        /// </summary>
        public static List<BoardCell> FindMultiStepPath(BoardModel board, Func<string, bool> isUseful = null, int maxSteps = 3)
        {
            if (board == null) return null;
            if (board.FindMatches().Count > 0) return null;
            int depthLimit = Math.Max(2, Math.Min(3, maxSteps));

            List<BoardCell> bestPath = null;
            int bestScore = -1;
            int[] drs = { 0, 0, 1, -1 };
            int[] dcs = { 1, -1, 0, 0 };
            var curPath = new List<BoardCell>(depthLimit + 1);
            var visited = new bool[board.Rows, board.Cols];

            void Search(int r, int c, int depth)
            {
                if (depth >= 2)
                {
                    var groups = board.FindMatches();
                    if (groups.Count > 0)
                    {
                        bool hasUseful = isUseful == null;
                        if (!hasUseful)
                        {
                            for (int g = 0; g < groups.Count; g++)
                            {
                                if (isUseful(groups[g].Orb)) { hasUseful = true; break; }
                            }
                        }
                        int score = groups.Count * 100 + (hasUseful ? 40 : 0) + (depth == 2 ? 12 : 8);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestPath = new List<BoardCell>(curPath);
                        }
                        if (groups.Count >= 2 && hasUseful) return;
                    }
                }
                if (depth >= depthLimit) return;
                if (bestScore >= 240) return;

                for (int d = 0; d < 4; d++)
                {
                    int nr = r + drs[d];
                    int nc = c + dcs[d];
                    if (!board.InBounds(nr, nc) || visited[nr, nc] || board.IsLocked(nr, nc)) continue;
                    string nextOrb = board.Get(nr, nc);
                    if (string.IsNullOrEmpty(nextOrb)) continue;

                    board.Swap(r, c, nr, nc);
                    visited[nr, nc] = true;
                    curPath.Add(new BoardCell(nr, nc));
                    try
                    {
                        Search(nr, nc, depth + 1);
                    }
                    finally
                    {
                        curPath.RemoveAt(curPath.Count - 1);
                        visited[nr, nc] = false;
                        board.Swap(r, c, nr, nc);
                    }
                }
            }

            // 从棋盘中央区域优先搜索，手势落点更顺手
            for (int r = 1; r < board.Rows && bestScore < 240; r++)
            {
                for (int c = 1; c < board.Cols - 1 && bestScore < 240; c++)
                {
                    if (board.IsLocked(r, c) || string.IsNullOrEmpty(board.Get(r, c))) continue;
                    visited[r, c] = true;
                    curPath.Clear();
                    curPath.Add(new BoardCell(r, c));
                    try
                    {
                        Search(r, c, 0);
                    }
                    finally
                    {
                        visited[r, c] = false;
                    }
                }
            }

            if (bestPath != null && bestPath.Count >= 2) return bestPath;

            var single = FindPath(board, isUseful);
            if (!single.HasValue) return null;
            return new List<BoardCell>
            {
                new BoardCell(single.Value.FromR, single.Value.FromC),
                new BoardCell(single.Value.ToR, single.Value.ToC),
            };
        }
    }

    public enum BattleDragHintMode
    {
        FirstMatch,
        FreeDragCombo,
        Rescue,
    }

    public sealed class BattleDragHintOverlay : MonoBehaviour
    {
        private BoardModel _board;
        private Func<int, int, Vector2> _cellCenterInBoard;
        private Func<string, bool> _isUseful;
        private RectTransform _boardArea;
        private RectTransform _bubble;
        private Text _bubbleText;
        private string _baseTipText;
        private RectTransform _fingerRt;
        private readonly List<RectTransform> _trailSegments = new List<RectTransform>();
        private readonly List<Image> _trailCoreImages = new List<Image>();
        private readonly List<Image> _trailGlowImages = new List<Image>();
        private readonly List<Image> _waypointNodeImages = new List<Image>();
        private RectTransform _startRing;
        private RectTransform _endRing;
        private RectTransform _endBadgeRt;
        private BattleDragHintMode _mode = BattleDragHintMode.FirstMatch;
        private List<BoardCell> _preferredPath;
        private List<BoardCell> _activeWaypoints;
        private int _reachedWaypointIdx;
        private int _rounds;
        private int _shownTimes;
        private bool _active;
        private bool _pausedByDrag;
        private bool _keepRailDuringDrag = true;
        private Coroutine _animCo;

        public bool IsActive => _active;
        public BattleDragHintMode Mode => _mode;
        public bool ReachedDestination => _activeWaypoints != null && _activeWaypoints.Count >= 2 && _reachedWaypointIdx >= _activeWaypoints.Count - 1;

        public void Show(
            RectTransform overlayParent,
            RectTransform boardArea,
            BoardModel board,
            Func<int, int, Vector2> cellCenterInBoard,
            Func<string, bool> isUseful,
            float bubbleBottomOffset = 0f,
            BattleDragHintMode mode = BattleDragHintMode.FirstMatch,
            List<BoardCell> preferredPath = null,
            string customTip = null)
        {
            _boardArea = boardArea;
            _board = board;
            _cellCenterInBoard = cellCenterInBoard;
            _isUseful = isUseful;
            _mode = mode;
            _preferredPath = preferredPath;
            _active = true;
            _pausedByDrag = false;
            _keepRailDuringDrag = true;
            _reachedWaypointIdx = 0;

            var rt = (RectTransform)transform;
            rt.SetParent(overlayParent, false);
            UiKit.Stretch(rt);

            string tipText = !string.IsNullOrEmpty(customTip)
                ? customTip
                : (mode == BattleDragHintMode.FreeDragCombo
                    ? GuideOverlays.FreeDragHintTip
                    : (mode == BattleDragHintMode.Rescue ? GuideOverlays.RescueDragHintTip : GuideOverlays.DragHintTip));
            _baseTipText = tipText;

            // T0 极简明确单行行动指引条置我方血条上方（~118px 紧致高度 + 34px 高对比大字 + 100% 触控穿透，绝不遮挡战场灵宠与棋盘！）
            var (compactRt, compactTxt) = GuideOverlays.CreateCompactTaskBanner(rt, tipText, maxWidth: 700f, textSize: 34);
            _bubble = compactRt;
            _bubbleText = compactTxt;

            float targetBottom = bubbleBottomOffset > 10f
                ? bubbleBottomOffset
                : (boardArea != null && boardArea.rect.height > 10f
                    ? boardArea.rect.height + 160f
                    : (Battle.BattleLayoutMetrics.BoardRows * Battle.BattleLayoutMetrics.BoardCellSize + Battle.BattleLayoutMetrics.BoardBottomOffset) * 1.44f + 86f);
            UiKit.AnchorBottom(_bubble, targetBottom, _bubble.sizeDelta.x, _bubble.sizeDelta.y);

            // 起点 T0 雕金翠玉中空灵环 + 终点柔和金光环（零程序圆环）
            var startImg = UiKit.CreateSpriteImage("StartRing", boardArea, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            _startRing = startImg.rectTransform;
            _startRing.sizeDelta = new Vector2(132f, 132f);
            _startRing.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 18f;
            _startRing.gameObject.SetActive(false);

            var endImg = UiKit.CreateImage("EndRing", boardArea, new Color(1.00f, 0.90f, 0.48f, 0.72f), raycast: false);
            endImg.sprite = UiSprites.SoftRadialAura();
            _endRing = endImg.rectTransform;
            _endRing.sizeDelta = new Vector2(124f, 124f);
            _endRing.gameObject.SetActive(false);

            // 终点「终」赤金信标（>= 30px 清晰大字，一眼锁定拐弯终点！）
            var endBadgeImg = UiKit.CreateImage("EndBadge", boardArea, Color.white, raycast: false);
            endBadgeImg.sprite = UiSprites.Circle(UiTheme.Hex(0x9E261A, 0.96f), UiTheme.Hex(0xFFE28A), 3.2f, 72);
            _endBadgeRt = endBadgeImg.rectTransform;
            _endBadgeRt.sizeDelta = new Vector2(60f, 60f);
            var endTxt = UiKit.CreateText("T", _endBadgeRt, "终", 32, UiTheme.Hex(0xFFFDF0), TextAnchor.MiddleCenter, false, true);
            endTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            endTxt.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)endTxt.transform);
            UiKit.AddOutline(endTxt, UiTheme.Hex(0x2B0906, 0.96f), 2.0f);
            _endBadgeRt.gameObject.SetActive(false);

            // T0 仙侠翠袖玉手（实测指尖锚定 pivot=(0.062,0.980)，取代廉价白圆点！）
            var handImg = UiKit.CreateSpriteImage("GuideHand", boardArea, UiKit.T0GuideHandPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.AddShadow(handImg, new Color(0.05f, 0.08f, 0.09f, 0.52f), 4f, -6f);
            _fingerRt = handImg.rectTransform;
            _fingerRt.sizeDelta = new Vector2(124f, 124f);
            _fingerRt.gameObject.SetActive(false);

            RestartLoop(0.20f);
        }

        public void SetTipText(string tip)
        {
            if (_bubbleText != null && !string.IsNullOrEmpty(tip))
            {
                GuideOverlays.UpdateCompactTaskBannerText(_bubble, _bubbleText, tip, maxWidth: 700f);
            }
        }

        /// <summary>
        /// T0 核心体验：玩家手指触碰珠子开拖时，仅收起示范玉手（不与拇指打架），
        /// 但保持鎏金光轨、拐点亮珠与「终」字信标全程常亮，让零基础新客照着线一路拐弯拖到底！
        /// </summary>
        public void PauseDuringDrag()
        {
            if (!_active) return;
            _pausedByDrag = true;
            _reachedWaypointIdx = 0;
            if (_animCo != null) { StopCoroutine(_animCo); _animCo = null; }
            if (_keepRailDuringDrag && _activeWaypoints != null && _activeWaypoints.Count >= 2)
            {
                if (_fingerRt != null) _fingerRt.gameObject.SetActive(false);
                SetRailVisualsActive(true);
                RefreshRailProgressColors();
            }
            else
            {
                HideGesture();
            }
        }

        /// <summary>拖拽途中每跨进一格时实时点亮已走过的光轨节点，抵达终点立即给出「松手爆发」强反馈！</summary>
        public void NotifyDragReachedCell(int r, int c)
        {
            if (!_active || !_pausedByDrag || _activeWaypoints == null || _activeWaypoints.Count < 2) return;
            int matchedIdx = -1;
            for (int i = _reachedWaypointIdx + 1; i < _activeWaypoints.Count; i++)
            {
                if (_activeWaypoints[i].R == r && _activeWaypoints[i].C == c)
                {
                    matchedIdx = i;
                    break;
                }
            }
            if (matchedIdx < 0) return;
            _reachedWaypointIdx = matchedIdx;
            RefreshRailProgressColors();

            int liveMatches = _board != null ? _board.FindMatches().Count : 0;
            if (_reachedWaypointIdx >= _activeWaypoints.Count - 1)
            {
                if (_endBadgeRt != null) _endBadgeRt.localScale = new Vector3(1.24f, 1.24f, 1f);
                if (_endRing != null) _endRing.localScale = new Vector3(1.28f, 1.28f, 1f);
                PlatformService.VibrateShort("medium");
                string doneTip = liveMatches >= 2
                    ? $"<color=#A82814>{liveMatches} 组全亮</color>！松手让灵宠爆发攻击！"
                    : "到达「终」字，<color=#A82814>松手出击</color>！";
                SetTipText(doneTip);
            }
            else
            {
                string stepTip = liveMatches >= 1
                    ? $"已凑 <color=#A82814>{liveMatches} 组连击</color>！别松手滑向「终」"
                    : "别松手，拐弯滑向<color=#A82814>「终」</color>！";
                SetTipText(stepTip);
            }
        }

        /// <summary>轻点未拖 / 点错起点 / 早松手回弹时，温和更新提示并立刻重启示范手势。</summary>
        public void NotifyRewind(string nudgeTip = null)
        {
            if (!_active) return;
            _pausedByDrag = false;
            _reachedWaypointIdx = 0;
            if (_endBadgeRt != null) _endBadgeRt.localScale = Vector3.one;
            if (_endRing != null) _endRing.localScale = Vector3.one;
            RefreshRailProgressColors();
            SetTipText(!string.IsNullOrEmpty(nudgeTip) ? nudgeTip : _baseTipText);
            RestartLoop(0.14f);
        }

        public void NotifyFruitless() => NotifyRewind(_baseTipText);

        public void Dismiss(string reason)
        {
            if (!_active) return;
            _active = false;
            if (_animCo != null) StopCoroutine(_animCo);
            AnalyticsService.Instance.TrackTutorialStep("drag_hint_dismissed", new Dictionary<string, object>
            {
                ["reason"] = reason ?? "matched",
                ["mode"] = _mode.ToString(),
                ["rounds"] = _rounds,
            });
            ClearTrailSegments();
            if (_startRing != null) Destroy(_startRing.gameObject);
            if (_endRing != null) Destroy(_endRing.gameObject);
            if (_endBadgeRt != null) Destroy(_endBadgeRt.gameObject);
            if (_fingerRt != null) Destroy(_fingerRt.gameObject);
            Destroy(gameObject);
        }

        private void ClearTrailSegments()
        {
            for (int i = 0; i < _trailSegments.Count; i++)
            {
                if (_trailSegments[i] != null) Destroy(_trailSegments[i].gameObject);
            }
            _trailSegments.Clear();
            _trailCoreImages.Clear();
            _trailGlowImages.Clear();
            _waypointNodeImages.Clear();
        }

        private void SetRailVisualsActive(bool on)
        {
            for (int i = 0; i < _trailSegments.Count; i++)
            {
                if (_trailSegments[i] != null) _trailSegments[i].gameObject.SetActive(on);
            }
            if (_startRing != null) _startRing.gameObject.SetActive(on);
            if (_endRing != null) _endRing.gameObject.SetActive(on);
            if (_endBadgeRt != null) _endBadgeRt.gameObject.SetActive(on);
        }

        private void RefreshRailProgressColors()
        {
            Color litGlow = new Color(0.32f, 0.98f, 0.72f, 0.72f);
            Color litCore = new Color(0.76f, 1.00f, 0.88f, 0.98f);
            Color idleGlow = new Color(1.00f, 0.82f, 0.30f, 0.62f);
            Color idleCore = new Color(1.00f, 0.96f, 0.72f, 0.92f);

            for (int i = 0; i < _trailGlowImages.Count; i++)
            {
                bool passed = i < _reachedWaypointIdx;
                if (_trailGlowImages[i] != null) _trailGlowImages[i].color = passed ? litGlow : idleGlow;
                if (i < _trailCoreImages.Count && _trailCoreImages[i] != null) _trailCoreImages[i].color = passed ? litCore : idleCore;
            }
            for (int i = 0; i < _waypointNodeImages.Count; i++)
            {
                bool passed = (i + 1) <= _reachedWaypointIdx;
                if (_waypointNodeImages[i] != null)
                {
                    _waypointNodeImages[i].color = passed ? UiTheme.Hex(0x68FFBE) : UiTheme.Hex(0xFFE88C);
                }
            }
        }

        private List<BoardCell> ResolveCurrentPath()
        {
            if (_preferredPath != null && _preferredPath.Count >= 2 && _board != null)
            {
                bool valid = true;
                for (int i = 0; i < _preferredPath.Count; i++)
                {
                    var cell = _preferredPath[i];
                    if (!_board.InBounds(cell.R, cell.C) || _board.IsLocked(cell.R, cell.C)) { valid = false; break; }
                }
                if (valid)
                {
                    // 验证预设路径在当前盘面仍能产生真实消除
                    for (int i = 0; i < _preferredPath.Count - 1; i++)
                        _board.Swap(_preferredPath[i].R, _preferredPath[i].C, _preferredPath[i + 1].R, _preferredPath[i + 1].C);
                    bool producesMatch = _board.FindMatches().Count > 0;
                    for (int i = _preferredPath.Count - 2; i >= 0; i--)
                        _board.Swap(_preferredPath[i].R, _preferredPath[i].C, _preferredPath[i + 1].R, _preferredPath[i + 1].C);
                    if (producesMatch) return _preferredPath;
                }
                _preferredPath = null;
            }
            if (_mode == BattleDragHintMode.FreeDragCombo)
            {
                return DragHintPathFinder.FindMultiStepPath(_board, _isUseful, maxSteps: 3);
            }
            var single = DragHintPathFinder.FindPath(_board, _isUseful);
            if (!single.HasValue) return null;
            return new List<BoardCell>
            {
                new BoardCell(single.Value.FromR, single.Value.FromC),
                new BoardCell(single.Value.ToR, single.Value.ToC),
            };
        }

        private void RestartLoop(float initialDelay)
        {
            if (_animCo != null) StopCoroutine(_animCo);
            _animCo = StartCoroutine(HintLoopRoutine(initialDelay));
        }

        private IEnumerator HintLoopRoutine(float initialDelay)
        {
            yield return new WaitForSeconds(initialDelay);
            while (_active && !_pausedByDrag && _board != null)
            {
                var waypoints = ResolveCurrentPath();
                if (waypoints == null || waypoints.Count < 2)
                {
                    HideGesture();
                    yield return new WaitForSeconds(0.6f);
                    continue;
                }

                _shownTimes++;
                if (_rounds < 8) _rounds++;
                if (_shownTimes == 1)
                {
                    AnalyticsService.Instance.TrackTutorialStep("drag_hint_shown", new Dictionary<string, object>
                    {
                        ["times"] = _shownTimes,
                        ["mode"] = _mode.ToString(),
                        ["steps"] = waypoints.Count - 1,
                    });
                }

                _activeWaypoints = waypoints;
                var pts = new Vector2[waypoints.Count];
                for (int i = 0; i < waypoints.Count; i++)
                    pts[i] = _cellCenterInBoard(waypoints[i].R, waypoints[i].C);

                // 构建多段鎏金流光拖珠轨 + 拐点星珠（支持 2 格 L 弯与 4 格阶梯连拖，且拖拽全程常亮逐段变翠！）
                ClearTrailSegments();
                if (_boardArea != null)
                {
                    var nodeSp = UiSprites.Circle(Color.white, UiTheme.Hex(0x8C5208), 2.2f, 40);
                    for (int s = 0; s < pts.Length - 1; s++)
                    {
                        Vector2 diff = pts[s + 1] - pts[s];
                        float dist = diff.magnitude;
                        float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;

                        var glow = UiKit.CreateImage($"DragTrail_{s}", _boardArea, new Color(1.00f, 0.82f, 0.30f, 0.62f), raycast: false);
                        glow.sprite = UiSprites.SoftRadialAura();
                        var grt = glow.rectTransform;
                        grt.anchorMin = grt.anchorMax = new Vector2(0f, 1f);
                        grt.pivot = new Vector2(0f, 0.5f);
                        grt.anchoredPosition = pts[s];
                        grt.sizeDelta = new Vector2(dist + 30f, 46f);
                        grt.localRotation = Quaternion.Euler(0f, 0f, angle);
                        _trailSegments.Add(grt);
                        _trailGlowImages.Add(glow);

                        var core = UiKit.CreateImage($"DragTrailCore_{s}", _boardArea, new Color(1.00f, 0.96f, 0.72f, 0.92f), raycast: false);
                        core.sprite = UiSprites.SoftGoldHalo();
                        var crt = core.rectTransform;
                        crt.anchorMin = crt.anchorMax = new Vector2(0f, 1f);
                        crt.pivot = new Vector2(0f, 0.5f);
                        crt.anchoredPosition = pts[s];
                        crt.sizeDelta = new Vector2(dist + 14f, 18f);
                        crt.localRotation = Quaternion.Euler(0f, 0f, angle);
                        _trailSegments.Add(crt);
                        _trailCoreImages.Add(core);

                        // 中途拐点发光圆珠
                        if (s > 0)
                        {
                            var nodeImg = UiKit.CreateImage($"DragNode_{s}", _boardArea, UiTheme.Hex(0xFFE88C), raycast: false);
                            nodeImg.sprite = nodeSp;
                            var nrt = nodeImg.rectTransform;
                            nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 1f);
                            nrt.pivot = new Vector2(0.5f, 0.5f);
                            nrt.anchoredPosition = pts[s];
                            nrt.sizeDelta = new Vector2(26f, 26f);
                            _trailSegments.Add(nrt);
                            _waypointNodeImages.Add(nodeImg);
                        }
                    }
                }

                if (_startRing != null)
                {
                    _startRing.gameObject.SetActive(true);
                    _startRing.anchorMin = _startRing.anchorMax = new Vector2(0f, 1f);
                    _startRing.pivot = new Vector2(0.5f, 0.5f);
                    _startRing.anchoredPosition = pts[0];
                    _startRing.SetAsLastSibling();
                }
                if (_endRing != null)
                {
                    _endRing.gameObject.SetActive(true);
                    _endRing.anchorMin = _endRing.anchorMax = new Vector2(0f, 1f);
                    _endRing.pivot = new Vector2(0.5f, 0.5f);
                    _endRing.anchoredPosition = pts[pts.Length - 1];
                    _endRing.localScale = Vector3.one;
                    _endRing.SetAsLastSibling();
                }
                if (_endBadgeRt != null)
                {
                    _endBadgeRt.gameObject.SetActive(true);
                    _endBadgeRt.anchorMin = _endBadgeRt.anchorMax = new Vector2(0f, 1f);
                    _endBadgeRt.pivot = new Vector2(0.5f, 0.5f);
                    _endBadgeRt.anchoredPosition = pts[pts.Length - 1];
                    _endBadgeRt.localScale = Vector3.one;
                    _endBadgeRt.SetAsLastSibling();
                }
                if (_fingerRt != null)
                {
                    _fingerRt.gameObject.SetActive(true);
                    _fingerRt.anchorMin = _fingerRt.anchorMax = new Vector2(0f, 1f);
                    _fingerRt.pivot = new Vector2(0.062f, 0.980f);
                    _fingerRt.SetAsLastSibling();
                }
                RefreshRailProgressColors();

                int segCount = pts.Length - 1;
                float totalDur = segCount <= 1 ? 1.15f : (0.62f * segCount);
                for (int sweep = 0; sweep < 3 && _active && !_pausedByDrag; sweep++)
                {
                    float t = 0f;
                    while (t < totalDur && _active && !_pausedByDrag)
                    {
                        t += Time.deltaTime;
                        float u = Mathf.Clamp01(t / totalDur);
                        float segF = u * segCount;
                        int segIdx = Mathf.Clamp(Mathf.FloorToInt(segF), 0, segCount - 1);
                        float localU = Mathf.Clamp01(segF - segIdx);
                        float ease = localU < 0.5f ? 2f * localU * localU : 1f - Mathf.Pow(-2f * localU + 2f, 2f) * 0.5f;
                        if (_fingerRt != null)
                        {
                            _fingerRt.anchoredPosition = Vector2.Lerp(pts[segIdx], pts[segIdx + 1], ease);
                            float press = 1f - 0.08f * Mathf.Sin(u * Mathf.PI);
                            _fingerRt.localScale = new Vector3(press, press, 1f);
                        }
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.45f);
                }
                if (!_pausedByDrag)
                {
                    if (_fingerRt != null) _fingerRt.gameObject.SetActive(false);
                    yield return new WaitForSeconds(0.45f);
                }
            }
        }

        private void HideGesture()
        {
            SetRailVisualsActive(false);
            if (_fingerRt != null) _fingerRt.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            ClearTrailSegments();
            if (_startRing != null) Destroy(_startRing.gameObject);
            if (_endRing != null) Destroy(_endRing.gameObject);
            if (_endBadgeRt != null) Destroy(_endBadgeRt.gameObject);
            if (_fingerRt != null) Destroy(_fingerRt.gameObject);
        }
    }

    // ═══════════ 1-1~1-3 连击/克制即时教学引擎（1:1 battleCoach.ts） ═══════════

    public sealed class BattleCoachEngine
    {
        private int _singleStreak;
        private int _resistStreak;

        public static string CounterElementOf(string enemyElement)
        {
            var map = BalanceDatabase.Instance?.Root?.Combat?.ElementCounters;
            if (map != null)
            {
                foreach (var kv in map)
                {
                    if (kv.Value == enemyElement) return kv.Key;
                }
            }
            switch (enemyElement)
            {
                case "wood": return "metal";
                case "earth": return "wood";
                case "water": return "earth";
                case "fire": return "water";
                case "metal": return "fire";
                default: return "metal";
            }
        }

        public static string ResistedElementOf(string enemyElement)
        {
            var map = BalanceDatabase.Instance?.Root?.Combat?.ElementCounters;
            if (map != null && map.TryGetValue(enemyElement ?? "", out var r)) return r;
            switch (enemyElement)
            {
                case "metal": return "wood";
                case "wood": return "earth";
                case "earth": return "water";
                case "water": return "fire";
                case "fire": return "metal";
                default: return "wood";
            }
        }

        public (string topic, string kind, string flag, string text)? EvaluateTurn(StageDef stage, int totalCombo, HashSet<string> matchedOrbs, string enemyElement)
        {
            if (stage == null || stage.Chapter != 1 || stage.Index > 3) return null;
            var pd = PlayerData.Instance;
            bool comboDone = pd.IsTutorialDone("comboHint");
            bool counterDone = pd.IsTutorialDone("counterHint");
            if (comboDone && counterDone) return null;

            string counterEl = CounterElementOf(enemyElement);
            string resistEl = ResistedElementOf(enemyElement);
            bool hitCounter = matchedOrbs != null && matchedOrbs.Contains(counterEl);
            bool hitResist = matchedOrbs != null && matchedOrbs.Contains(resistEl);

            _singleStreak = totalCombo <= 1 ? _singleStreak + 1 : 0;
            _resistStreak = hitCounter ? 0 : (hitResist ? _resistStreak + 1 : 0);

            // 仅在玩家确实遇到卡点时给 1 句超短纠偏（去掉冗余夸奖气泡，杜绝新手战斗中文字刷屏！）
            if (!comboDone && _singleStreak >= 3)
                return ("combo", "nudge", "comboHint", "按住珠子多走几格，一次消多组！");
            if (!counterDone && _resistStreak >= 2)
                return ("counter", "nudge", "counterHint", $"敌军怕{BalanceDatabase.ElementName(counterEl)}！多消<color=#A82814>【{BalanceDatabase.ElementName(counterEl)}珠】</color>");

            return null;
        }
    }

    // ═══════════ 6. 飞资源抛物线特效 & 局外庆祝粒子（1:1 ResourceFlyFx.ts + SceneFx.ts） ═══════════

    public static class ResourceFlyFx
    {
        public static void SpawnFlyToTopBar(string iconPath, int count = 6, Vector2? startDesign = null)
        {
            var layer = PortraitViewport.OverlayLayer;
            if (layer == null || string.IsNullOrEmpty(iconPath)) return;
            Vector2 origin = startDesign ?? new Vector2(0f, -120f);
            Vector2 dest = new Vector2(280f, PortraitViewport.DesignH * 0.5f - 80f);
            for (int i = 0; i < Mathf.Clamp(count, 1, 10); i++)
            {
                var ic = UiKit.CreateSpriteImage($"Fly_{i}", layer, iconPath, preserveAspect: true);
                var rt = UiKit.AnchorCenter((RectTransform)ic.transform, origin.x, origin.y, 44f, 44f);
                var fly = ic.gameObject.AddComponent<ParabolicFlyItem>();
                fly.Launch(origin + new Vector2(UnityEngine.Random.Range(-70f, 70f), UnityEngine.Random.Range(-50f, 50f)), dest, 0.52f + i * 0.045f, i * 0.04f);
            }
        }
    }

    public static class SceneFx
    {
        public static void SpawnSparkBurst(RectTransform parent, Vector2 center, Color color, int count = 14)
        {
            if (parent == null) return;
            for (int i = 0; i < count; i++)
            {
                var p = UiKit.CreateImage($"Spark_{i}", parent, color);
                p.sprite = UiSprites.SoftGoldHalo();
                float sz = UnityEngine.Random.Range(18f, 38f);
                var rt = UiKit.AnchorCenter((RectTransform)p.transform, center.x, center.y, sz, sz);
                var sp = p.gameObject.AddComponent<SparkParticleItem>();
                float ang = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                float spd = UnityEngine.Random.Range(180f, 440f);
                sp.Init(new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), UnityEngine.Random.Range(0.45f, 0.78f));
            }
        }

        /// <summary>
        /// 局外灵宠养成/升星/收服五行专属手绘微粒爆发（火苗升腾 / 雪片飘旋 / 翠叶翻飞 / 雷星疾闪 / 岩晶坠落）。
        /// </summary>
        public static void SpawnElementalBurst(RectTransform parent, Vector2 center, string element, int count = 14)
        {
            if (parent == null) return;
            var phys = ElementalVfxCatalog.ParticlePhysicsOf(element);
            var moteSp = AssetLoader.LoadSpriteSync(phys.MoteSpritePath);
            bool handPainted = moteSp != null;
            Color tint = handPainted ? Color.white : UiTheme.ElementColor(element);
            // UI 坐标 Y 向上，物理向下重力对应 -Gravity750
            float uiGravY = -phys.Gravity750 * 1.15f;
            for (int i = 0; i < count; i++)
            {
                var p = UiKit.CreateImage($"ElMote_{i}", parent, tint);
                p.sprite = handPainted ? moteSp : UiSprites.SoftGoldHalo();
                p.preserveAspect = true;
                float sz = UnityEngine.Random.Range(24f, 44f) * phys.SizeMul;
                var rt = UiKit.AnchorCenter((RectTransform)p.transform, center.x, center.y, sz, sz);
                rt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                var sp = p.gameObject.AddComponent<SparkParticleItem>();
                float ang = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.28f, 0.28f);
                float spd = UnityEngine.Random.Range(200f, 480f) * phys.SpeedMul;
                float spin = (i % 2 == 0 ? 1f : -1f) * phys.SpinDegPerSec * UnityEngine.Random.Range(0.65f, 1.25f);
                sp.Init(new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), UnityEngine.Random.Range(0.52f, 0.88f), uiGravY, spin);
            }
        }
    }

    internal sealed class GuidePulseTicker : MonoBehaviour
    {
        public float Amplitude = 0.09f;
        private float _t;
        private void Update()
        {
            _t += Time.unscaledDeltaTime * 3.2f;
            float s = 1f + Amplitude * Mathf.Sin(_t);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    internal sealed class GuideHandTapTicker : MonoBehaviour
    {
        private Vector2 _basePos;
        private bool _inited;
        private float _t;
        private void Update()
        {
            var rt = (RectTransform)transform;
            if (!_inited) { _basePos = rt.anchoredPosition; _inited = true; }
            _t += Time.unscaledDeltaTime * 3.8f;
            // 柔和斜向点按韵律：抬起（右下 +12,-14）→ 轻落指尖回原位并微压缩放
            float wave = 0.5f - 0.5f * Mathf.Cos(_t);
            rt.anchoredPosition = _basePos + new Vector2(12f * wave, -14f * wave);
            float scale = Mathf.Lerp(0.93f, 1.03f, wave);
            rt.localScale = new Vector3(scale, scale, 1f);
        }
    }

    internal sealed class GuideBounceTicker : MonoBehaviour
    {
        public float Amplitude = 14f;
        private Vector2 _basePos;
        private bool _inited;
        private float _t;
        private void Update()
        {
            var rt = (RectTransform)transform;
            if (!_inited) { _basePos = rt.anchoredPosition; _inited = true; }
            _t += Time.unscaledDeltaTime * 4.5f;
            rt.anchoredPosition = _basePos + new Vector2(0f, Mathf.Sin(_t) * Amplitude);
        }
    }

    internal sealed class GuideSpinTicker : MonoBehaviour
    {
        public float SpeedDeg = 22f;
        private void Update() => transform.Rotate(0f, 0f, -SpeedDeg * Time.unscaledDeltaTime);
    }

    /// <summary>教学玉手上滑施法循环动画（轻按头像 → 平滑垂直上滑 → 顶端轻抬淡出 → 复位重播，零 GC）。</summary>
    internal sealed class GuideSwipeUpTicker : MonoBehaviour
    {
        public float TravelY = 110f;
        private Vector2 _basePos;
        private bool _inited;
        private float _t;
        private CanvasGroup _cg;

        private void Awake()
        {
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false;
            _cg.interactable = false;
        }

        private void Update()
        {
            var rt = (RectTransform)transform;
            if (!_inited)
            {
                _basePos = rt.anchoredPosition;
                _inited = true;
            }
            const float pressDur = 0.18f;
            const float slideDur = 0.74f;
            const float fadeDur = 0.24f;
            const float pauseDur = 0.28f;
            const float cycle = pressDur + slideDur + fadeDur + pauseDur;

            _t = (_t + Time.unscaledDeltaTime) % cycle;

            if (_t < pressDur)
            {
                float p = _t / pressDur;
                rt.anchoredPosition = _basePos;
                float s = Mathf.Lerp(1.04f, 0.91f, p);
                rt.localScale = new Vector3(s, s, 1f);
                if (_cg != null) _cg.alpha = Mathf.Lerp(0.15f, 1f, p);
            }
            else if (_t < pressDur + slideDur)
            {
                float p = (_t - pressDur) / slideDur;
                float ease = 1f - (1f - p) * (1f - p) * (1f - p);
                rt.anchoredPosition = _basePos + new Vector2(0f, TravelY * ease);
                float s = Mathf.Lerp(0.91f, 0.96f, ease);
                rt.localScale = new Vector3(s, s, 1f);
                if (_cg != null) _cg.alpha = 1f;
            }
            else if (_t < pressDur + slideDur + fadeDur)
            {
                float p = (_t - pressDur - slideDur) / fadeDur;
                rt.anchoredPosition = _basePos + new Vector2(0f, TravelY + 8f * p);
                float s = Mathf.Lerp(0.96f, 1.05f, p);
                rt.localScale = new Vector3(s, s, 1f);
                if (_cg != null) _cg.alpha = 1f - p;
            }
            else
            {
                rt.anchoredPosition = _basePos;
                rt.localScale = Vector3.one;
                if (_cg != null) _cg.alpha = 0f;
            }
        }
    }

    internal sealed class GuideCompactTaskMarker : MonoBehaviour
    {
    }

    internal sealed class GuideAutoFade : MonoBehaviour
    {
        public float Duration = 4.2f;
        private float _t;
        private CanvasGroup _cg;
        private void Start() => _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t >= Duration) { Destroy(gameObject); return; }
            if (_cg == null) _cg = GetComponent<CanvasGroup>();
            if (_t > Duration - 0.45f && _cg != null)
            {
                var pop = GetComponent<TooltipPopEntrance>();
                if (pop != null && pop.enabled) pop.enabled = false;
                _cg.alpha = Mathf.Clamp01((Duration - _t) / 0.45f);
            }
        }
    }

    internal sealed class ParabolicFlyItem : MonoBehaviour
    {
        private Vector2 _start, _ctrl, _end;
        private float _dur, _delay, _t;
        public void Launch(Vector2 start, Vector2 end, float dur, float delay)
        {
            _start = start;
            _end = end;
            _ctrl = (start + end) * 0.5f + new Vector2(UnityEngine.Random.Range(-140f, 140f), 160f);
            _dur = dur;
            _delay = delay;
        }
        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t < _delay) return;
            float u = Mathf.Clamp01((_t - _delay) / _dur);
            if (u >= 1f) { Destroy(gameObject); return; }
            float inv = 1f - u;
            Vector2 p = inv * inv * _start + 2f * inv * u * _ctrl + u * u * _end;
            var rt = (RectTransform)transform;
            rt.anchoredPosition = p;
            float s = Mathf.Lerp(1.1f, 0.55f, u);
            rt.localScale = new Vector3(s, s, 1f);
        }
    }

    internal sealed class SparkParticleItem : MonoBehaviour
    {
        private Vector2 _vel;
        private float _life, _t;
        private float _gravityY;
        private float _spinDeg;
        private Image _img;
        public void Init(Vector2 vel, float life, float gravityY = 0f, float spinDeg = 0f)
        {
            _vel = vel;
            _life = life;
            _gravityY = gravityY;
            _spinDeg = spinDeg;
            _img = GetComponent<Image>();
        }
        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (_t >= _life) { Destroy(gameObject); return; }
            var rt = (RectTransform)transform;
            _vel.y += _gravityY * dt;
            rt.anchoredPosition += _vel * dt;
            _vel *= 0.94f;
            if (Mathf.Abs(_spinDeg) > 0.1f)
            {
                rt.Rotate(0f, 0f, _spinDeg * dt);
            }
            if (_img != null)
            {
                var c = _img.color;
                c.a = Mathf.Clamp01(1f - _t / _life);
                _img.color = c;
            }
        }
    }
}
