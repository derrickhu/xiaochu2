using System;
using System.Collections;
using PetTower.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    public enum TooltipTheme
    {
        Obsidian,
        Ivory,
    }

    public enum ToastTone
    {
        Info,
        Success,
        Gold,
        Warning,
    }

    /// <summary>
    /// 顶级 AAA 浮窗 / 提示框弹性入场动效（0.15s OutBack + 渐显，零 GC，不依赖 Time.timeScale）。
    /// </summary>
    public sealed class TooltipPopEntrance : MonoBehaviour
    {
        private RectTransform _rt;
        private CanvasGroup _cg;
        private float _t;
        public float StartScale = 0.93f;
        public float Duration = 0.15f;

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
        }

        private void OnEnable()
        {
            _t = 0f;
            if (_rt == null) _rt = (RectTransform)transform;
            if (_cg == null) _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
            _rt.localScale = Vector3.one * StartScale;
            _cg.alpha = 0f;
        }

        private void Update()
        {
            if (_rt == null || _t >= Duration) return;
            _t = Mathf.Min(Duration, _t + Time.unscaledDeltaTime);
            float u = Mathf.Clamp01(_t / Mathf.Max(0.01f, Duration));
            // OutBack 弹性收敛（仅驱动 scale + alpha，绝不篡改外部任意锚点定位！）
            const float c1 = 1.45f;
            const float c3 = c1 + 1f;
            float inv = u - 1f;
            float back = 1f + c3 * inv * inv * inv + c1 * inv * inv;
            float ease = 1f - (1f - u) * (1f - u) * (1f - u);

            _rt.localScale = Vector3.one * Mathf.LerpUnclamped(StartScale, 1f, back);
            if (_cg != null) _cg.alpha = ease;
            if (_t >= Duration)
            {
                _rt.localScale = Vector3.one;
                if (_cg != null) _cg.alpha = 1f;
            }
        }
    }

    /// <summary>
    /// 全游戏统一顶级 AAA 国风仙侠 UI 提示框 / 浮层 / 详情卡 / Toast 工厂（对标原神 / 崩铁 / 剑与远征：启程 / 阴阳师）：
    /// - 4× 超采样 9-Slice 青玉墨金（Obsidian）与宣白玉瓷（Ivory）双主题母版，彻底淘汰代码纯色方框
    /// - 100% 确定性自动排版（VerticalLayoutGroup + 精准文字测高），数学上杜绝任何文字重叠、截断与大片死白
    /// - 统一四层视觉秩序：氛围色顶栏 + 图标驱动指标卡 + 内凹语义子卡（带左侧色条）+ 菱花鎏金分隔线
    /// - 全局单槽自适应 Toast 绶带（语义宝石标 + 自动双行折行 + 连点平滑替换绝不叠字）
    /// </summary>
    public static class UiTooltipKit
    {
        public const string FrameObsidianPath     = "images/ui/tier0/tooltip_frame_obsidian.png";
        public const string FrameIvoryPath        = "images/ui/tier0/tooltip_frame_ivory.png";
        public const string SubCardObsidianPath   = "images/ui/tier0/tooltip_subcard_obsidian.png";
        public const string SubCardIvoryPath      = "images/ui/tier0/tooltip_subcard_ivory.png";
        public const string ToastRibbonPath       = "images/ui/tier0/tooltip_toast_ribbon.png";
        public const string PointerDownObsPath    = "images/ui/tier0/tooltip_pointer_down_obsidian.png";
        public const string PointerUpObsPath      = "images/ui/tier0/tooltip_pointer_up_obsidian.png";
        public const string PointerDownIvoryPath  = "images/ui/tier0/tooltip_pointer_down_ivory.png";
        public const string DividerGoldPath       = "images/ui/tier0/tooltip_divider_gold.png";
        public const string HeaderGlowPath        = "images/ui/tier0/tooltip_header_glow.png";

        private static GameObject _activeToastGo;
        private static Coroutine _activeToastCo;

        // ════════════ 1. 核心 4× 九宫格面板与子卡 ════════════

        public static Image CreateFrame(
            string name,
            Transform parent,
            TooltipTheme theme = TooltipTheme.Obsidian,
            bool raycast = true,
            Color? headerGlowTint = null,
            float headerGlowH = 128f,
            bool animateEntrance = false)
        {
            string path = theme == TooltipTheme.Obsidian ? FrameObsidianPath : FrameIvoryPath;
            var sp = AssetLoader.LoadSpriteSync(path);
            Image img;
            if (sp != null)
            {
                img = UiKit.CreateImage(name, parent, Color.white, raycast: raycast);
                img.sprite = sp;
                img.type = Image.Type.Sliced;
                UiKit.ApplySmartNineSlice(img);
            }
            else
            {
                Color bg = theme == TooltipTheme.Obsidian ? UiTheme.Hex(0x0D1F28, 0.98f) : UiTheme.PanelBg;
                Color rim = theme == TooltipTheme.Obsidian ? UiTheme.ChampagneGold : UiTheme.PanelBorder;
                img = UiKit.CreateRoundedPanel(name, parent, bg, rim, 28, 3.6f, raycast: raycast, doubleBorder: true);
            }

            if (headerGlowTint.HasValue && headerGlowH > 4f)
            {
                var glowSp = AssetLoader.LoadSpriteSync(HeaderGlowPath);
                if (glowSp != null)
                {
                    var clip = UiKit.CreateRect("HeaderGlowClip", img.transform);
                    UiKit.Stretch(clip, 18f, 18f, 18f, 18f);
                    clip.gameObject.AddComponent<RectMask2D>();
                    var glow = UiKit.CreateImage("HeaderGlow", clip, headerGlowTint.Value, raycast: false);
                    glow.sprite = glowSp;
                    glow.type = Image.Type.Sliced;
                    var grt = (RectTransform)glow.transform;
                    grt.anchorMin = new Vector2(0f, 1f);
                    grt.anchorMax = new Vector2(1f, 1f);
                    grt.pivot = new Vector2(0.5f, 1f);
                    grt.anchoredPosition = Vector2.zero;
                    grt.sizeDelta = new Vector2(0f, headerGlowH);
                }
            }

            if (animateEntrance)
            {
                img.gameObject.AddComponent<TooltipPopEntrance>();
            }
            return img;
        }

        public static Image CreateSubCard(
            string name,
            Transform parent,
            TooltipTheme theme = TooltipTheme.Obsidian,
            Color? leftAccentColor = null,
            bool raycast = false)
        {
            string path = theme == TooltipTheme.Obsidian ? SubCardObsidianPath : SubCardIvoryPath;
            var sp = AssetLoader.LoadSpriteSync(path);
            Image img;
            if (sp != null)
            {
                img = UiKit.CreateImage(name, parent, Color.white, raycast: raycast);
                img.sprite = sp;
                img.type = Image.Type.Sliced;
                UiKit.ApplySmartNineSlice(img);
            }
            else
            {
                Color bg = theme == TooltipTheme.Obsidian ? UiTheme.Hex(0x0A1A23, 0.94f) : UiTheme.Hex(0xF6EFE0, 0.96f);
                Color rim = theme == TooltipTheme.Obsidian ? new Color(0.82f, 0.70f, 0.44f, 0.55f) : UiTheme.PanelBorderSoft;
                img = UiKit.CreateRoundedPanel(name, parent, bg, rim, 18, 2.0f, raycast: raycast);
            }

            if (leftAccentColor.HasValue)
            {
                var bar = UiKit.CreatePill("AccentBar", img.transform, leftAccentColor.Value, Color.clear, 0f);
                var brt = (RectTransform)bar.transform;
                brt.anchorMin = new Vector2(0f, 0f);
                brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0f, 0.5f);
                brt.offsetMin = new Vector2(8f, 14f);
                brt.offsetMax = new Vector2(15f, -14f);
                var le = bar.gameObject.AddComponent<LayoutElement>();
                le.ignoreLayout = true;
            }

            return img;
        }

        public static Image CreatePointerArrow(
            Transform parent,
            TooltipTheme theme = TooltipTheme.Obsidian,
            bool pointUp = false,
            float width = 46f,
            float height = 26f)
        {
            string path = theme == TooltipTheme.Ivory
                ? PointerDownIvoryPath
                : (pointUp ? PointerUpObsPath : PointerDownObsPath);
            var sp = AssetLoader.LoadSpriteSync(path);
            var img = UiKit.CreateImage("PointerArrow", parent, Color.white, raycast: false);
            if (sp != null)
            {
                img.sprite = sp;
                img.preserveAspect = true;
            }
            else
            {
                img.sprite = UiKit.WhiteSprite;
                img.color = theme == TooltipTheme.Obsidian ? UiTheme.Hex(0x0B1920) : UiTheme.PanelBg;
                img.rectTransform.localEulerAngles = new Vector3(0f, 0f, 45f);
            }
            img.rectTransform.sizeDelta = new Vector2(width, height);
            return img;
        }

        public static RectTransform CreateFiligreeDivider(Transform parent, float height = 18f, float fixedWidth = 0f)
        {
            var sp = AssetLoader.LoadSpriteSync(DividerGoldPath);
            var img = UiKit.CreateImage("GoldDivider", parent, Color.white, raycast: false);
            if (sp != null)
            {
                img.sprite = sp;
                img.preserveAspect = false;
            }
            else
            {
                img.color = new Color(0.86f, 0.72f, 0.42f, 0.55f);
            }
            var rt = (RectTransform)img.transform;
            if (fixedWidth > 1f)
            {
                rt.sizeDelta = new Vector2(fixedWidth, height);
            }
            else
            {
                var le = img.gameObject.AddComponent<LayoutElement>();
                le.minHeight = height;
                le.preferredHeight = height;
                le.flexibleWidth = 1f;
            }
            return rt;
        }

        // ════════════ 2. 零碰撞自动排版与精准测高引擎 ════════════

        public static VerticalLayoutGroup AttachVerticalStack(
            RectTransform rt,
            RectOffset padding,
            float spacing,
            bool addContentSizeFitter = false)
        {
            var vlg = rt.GetComponent<VerticalLayoutGroup>() ?? rt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = padding ?? new RectOffset(0, 0, 0, 0);
            vlg.spacing = spacing;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            if (addContentSizeFitter)
            {
                var csf = rt.GetComponent<ContentSizeFitter>() ?? rt.gameObject.AddComponent<ContentSizeFitter>();
                csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
                csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            return vlg;
        }

        /// <summary>
        /// 结合 Unity 真实字体 TextGenerator 与 CJK 保守估算双保险测高，确保任意长中文多行文案 100% 不重叠不裁切。
        /// </summary>
        public static float MeasureWrappedHeight(Text txt, float maxWidth, float minHeight = 36f, float padY = 8f)
        {
            if (txt == null) return minHeight;
            float safeW = Mathf.Max(60f, maxWidth);
            float est = UiKit.EstimateWrappedTextHeight(txt.text ?? "", txt.fontSize, safeW, Mathf.Max(1.36f, txt.lineSpacing * 1.24f));
            float genH = 0f;
            try
            {
                var settings = txt.GetGenerationSettings(new Vector2(safeW, 0f));
                settings.scaleFactor = 1f;
                settings.horizontalOverflow = HorizontalWrapMode.Wrap;
                settings.verticalOverflow = VerticalWrapMode.Overflow;
                genH = txt.cachedTextGeneratorForLayout.GetPreferredHeight(txt.text ?? "", settings);
            }
            catch
            {
                genH = 0f;
            }
            if (genH > 1f)
            {
                return Mathf.Max(minHeight, genH + padY);
            }
            return Mathf.Max(minHeight, est + padY);
        }

        /// <summary>
        /// 向自动排版容器添加一个自带精准 LayoutElement 高度的多行段落（永不重叠、永不截断）。
        /// </summary>
        public static Text AddAutoSizedText(
            RectTransform parent,
            string name,
            string content,
            int fontSize,
            Color color,
            float availWidth,
            TextAnchor align = TextAnchor.UpperLeft,
            bool bold = false,
            float lineSpacing = 1.22f,
            float minHeight = 36f)
        {
            var txt = UiKit.CreateText(name, parent, content, fontSize, color, align, useTitleFont: false, bold: bold);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.lineSpacing = lineSpacing;
            float h = MeasureWrappedHeight(txt, availWidth, minHeight, padY: 6f);
            var le = txt.gameObject.AddComponent<LayoutElement>();
            le.minHeight = h;
            le.preferredHeight = h;
            le.flexibleWidth = 1f;
            return txt;
        }

        // ════════════ 3. 语义化章节头、指标卡片与属性珠胶囊 ════════════

        public static RectTransform AddSectionHeader(
            RectTransform parent,
            string title,
            TooltipTheme theme,
            Color accentColor,
            string rightBadge = null,
            int fontSize = 31)
        {
            var row = UiKit.CreateRect("Sec_" + title, parent);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 44f;
            le.preferredHeight = 44f;
            le.flexibleWidth = 1f;

            // 左侧菱钻色标
            var gem = UiKit.CreateImage("Gem", row, accentColor);
            gem.sprite = UiKit.WhiteSprite;
            var grt = UiKit.AnchorTopLeft((RectTransform)gem.transform, 4f, 14f, 14f, 14f);
            grt.localEulerAngles = new Vector3(0f, 0f, 45f);

            var t = UiKit.CreateText("Title", row, title, fontSize, accentColor, TextAnchor.MiddleLeft, useTitleFont: false, bold: true);
            UiKit.Stretch((RectTransform)t.transform, 28f, 0f, string.IsNullOrEmpty(rightBadge) ? 8f : 180f, 0f);

            if (!string.IsNullOrEmpty(rightBadge))
            {
                Color pillBg = theme == TooltipTheme.Obsidian
                    ? new Color(accentColor.r * 0.25f, accentColor.g * 0.25f, accentColor.b * 0.25f, 0.92f)
                    : new Color(accentColor.r, accentColor.g, accentColor.b, 0.14f);
                var pill = UiKit.CreatePill("CountPill", row, pillBg, new Color(accentColor.r, accentColor.g, accentColor.b, 0.65f), 1.6f);
                var prt = (RectTransform)pill.transform;
                var bt = UiKit.CreateText("T", prt, rightBadge, Mathf.Max(30, fontSize - 2),
                    theme == TooltipTheme.Obsidian ? Color.Lerp(accentColor, Color.white, 0.45f) : accentColor,
                    TextAnchor.MiddleCenter, bold: true);
                bt.horizontalOverflow = HorizontalWrapMode.Overflow;
                float pw = Mathf.Max(82f, bt.preferredWidth + 26f);
                UiKit.AnchorTopRight(prt, 0f, 4f, pw, 36f);
                UiKit.Stretch((RectTransform)bt.transform, 8f, 0f, 8f, 0f);
            }

            return row;
        }

        public static RectTransform CreateMetricTile(
            Transform parent,
            string name,
            string label,
            string value,
            Color valueColor,
            string iconPath,
            TooltipTheme theme = TooltipTheme.Obsidian,
            string subText = null,
            Color? subColor = null,
            float height = 124f)
        {
            var card = CreateSubCard(name, parent, theme);
            var rt = (RectTransform)card.transform;
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleWidth = 1f;

            // 顶部小标题行（图标 + 标签）
            float lblStartX = 16f;
            if (!string.IsNullOrEmpty(iconPath))
            {
                var ic = UiKit.CreateSpriteImage("Icon", rt, iconPath, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, 10f, 30f, 30f);
                lblStartX = 50f;
            }
            Color lblCol = theme == TooltipTheme.Obsidian ? UiTheme.Hex(0x9BC0C8) : UiTheme.TextSub;
            var lblTxt = UiKit.CreateText("Label", rt, label, 30, lblCol, TextAnchor.MiddleLeft, bold: true);
            lblTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)lblTxt.transform, lblStartX, 8f, 200f, 36f);

            // 主数值（单行居中防重叠，自适应最佳字号绝不越界）
            bool hasSub = !string.IsNullOrEmpty(subText);
            var valTxt = UiKit.CreateText("Value", rt, value, hasSub ? 32 : 34, valueColor, TextAnchor.MiddleLeft, bold: true);
            valTxt.resizeTextForBestFit = true;
            valTxt.resizeTextMinSize = 24;
            valTxt.resizeTextMaxSize = hasSub ? 32 : 34;
            valTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (hasSub)
            {
                UiKit.AnchorTopLeft((RectTransform)valTxt.transform, 16f, 45f, 254f, 38f);
            }
            else
            {
                UiKit.Stretch((RectTransform)valTxt.transform, 16f, 12f, 12f, 44f);
            }

            if (hasSub)
            {
                var subTxt = UiKit.CreateText("Sub", rt, subText, 30, subColor ?? lblCol, TextAnchor.MiddleLeft, bold: true);
                subTxt.resizeTextForBestFit = true;
                subTxt.resizeTextMinSize = 22;
                subTxt.resizeTextMaxSize = 30;
                subTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.AnchorBottomLeft((RectTransform)subTxt.transform, 16f, 8f, 254f, 34f);
            }

            return rt;
        }

        public static RectTransform CreateElementOrbChip(
            Transform parent,
            string name,
            string prefix,
            string element,
            string suffix,
            Color bgColor,
            Color rimColor,
            Color textColor,
            float height = 52f,
            int fontSize = 30)
        {
            var pill = UiKit.CreatePill(name, parent, bgColor, rimColor, 1.8f);
            var rt = (RectTransform)pill.transform;

            var hlg = pill.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 4, 4);
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            float totalW = 28f;
            if (!string.IsNullOrEmpty(prefix))
            {
                var pt = UiKit.CreateText("Pre", rt, prefix, fontSize, textColor, TextAnchor.MiddleCenter, bold: true);
                pt.horizontalOverflow = HorizontalWrapMode.Overflow;
                float pw = pt.preferredWidth + 4f;
                ((RectTransform)pt.transform).sizeDelta = new Vector2(pw, height - 8f);
                totalW += pw + 8f;
            }

            float orbSz = Mathf.Max(26f, height - 14f);
            var orbWrap = UiKit.CreateRect("OrbWrap", rt);
            orbWrap.sizeDelta = new Vector2(orbSz, orbSz);
            var orbBack = UiKit.CreateImage("Backing", orbWrap, Color.white);
            orbBack.sprite = UiSprites.Circle(new Color(1f, 0.97f, 0.88f, 0.22f), new Color(1f, 0.95f, 0.82f, 0.45f), 1.2f, 48);
            UiKit.Stretch((RectTransform)orbBack.transform, -2, -2, -2, -2);
            var orb = UiKit.CreateSpriteImage("Orb", orbWrap, AssetLoader.OrbImagePath(element), preserveAspect: true);
            UiKit.Stretch((RectTransform)orb.transform);
            totalW += orbSz;

            if (!string.IsNullOrEmpty(suffix))
            {
                var st = UiKit.CreateText("Suf", rt, suffix, fontSize, textColor, TextAnchor.MiddleCenter, bold: true);
                st.horizontalOverflow = HorizontalWrapMode.Overflow;
                float sw = st.preferredWidth + 4f;
                ((RectTransform)st.transform).sizeDelta = new Vector2(sw, height - 8f);
                totalW += sw + 8f;
            }

            rt.sizeDelta = new Vector2(totalW, height);
            var le = pill.gameObject.AddComponent<LayoutElement>();
            le.minWidth = totalW;
            le.preferredWidth = totalW;
            le.minHeight = height;
            le.preferredHeight = height;
            return rt;
        }

        // ════════════ 4. 全游戏统一奢华 Toast 绶带（单槽替换防重叠 + 自动双行 + 语义宝石标） ════════════

        public static void DismissToast()
        {
            if (_activeToastCo != null)
            {
                GameCoroutineRunner.Stop(_activeToastCo);
                _activeToastCo = null;
            }
            if (_activeToastGo != null)
            {
                UnityEngine.Object.Destroy(_activeToastGo);
                _activeToastGo = null;
            }
        }

        public static void ShowToast(string message, float duration = 1.85f, ToastTone? explicitTone = null)
        {
            if (PortraitViewport.FloatLayer == null || string.IsNullOrEmpty(message)) return;

            // 单槽平滑替换，杜绝连续点击时多个 Toast 重叠成乱码！
            DismissToast();

            var tone = explicitTone ?? InferToastTone(message);
            ResolveToastPalette(tone, out Color accentCol, out Color textCol);

            var ribbonSp = AssetLoader.LoadSpriteSync(ToastRibbonPath);
            Image bg;
            if (ribbonSp != null)
            {
                bg = UiKit.CreateImage("Tier0Toast", PortraitViewport.FloatLayer, Color.white, raycast: false);
                bg.sprite = ribbonSp;
                bg.type = Image.Type.Sliced;
            }
            else
            {
                bg = UiKit.CreatePill("Tier0Toast", PortraitViewport.FloatLayer, UiTheme.Hex(0x0E222B, 0.96f), UiTheme.ChampagneGold, 2.4f, raycast: false);
            }

            var rt = (RectTransform)bg.transform;
            var txt = UiKit.CreateText("Text", rt, message, 32, textCol, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.lineSpacing = 1.18f;
            UiKit.AddOutline(txt, UiTheme.Hex(0x071218, 0.92f), 1.6f);

            // 按文本实测自适应宽与高（上限 730px 严守首页左右侧边栏中间净空走廊，长文自然双行绝不截断！）
            float singleLineW = txt.preferredWidth;
            const float padLR = 58f;
            float maxTextW = 610f;
            float boxW = Mathf.Clamp(singleLineW + padLR * 2f + 20f, 420f, maxTextW + padLR * 2f);
            float availTextW = boxW - padLR * 2f;
            float textH = MeasureWrappedHeight(txt, availTextW, minHeight: 40f, padY: 6f);
            float boxH = Mathf.Clamp(textH + 40f, 88f, 160f);

            // 锚定于首页无框八玉阶进度线下方开阔天穹带（9:16 与 19.5:9 长屏一致居中，彻底避开章匾/玉脉/首领章/侧坞/灵宠主体！）
            float topOffset = PortraitViewport.TopSafeInsetDesign + 334f;
            UiKit.AnchorTop(rt, topOffset, boxW, boxH);
            if (ribbonSp != null) UiKit.ApplySmartNineSlice(bg, boxH, boxW);
            UiKit.Stretch((RectTransform)txt.transform, padLR, 16f, padLR, 16f);

            // 左右语义微光点睛（强化成功/警告/金光辨识度）
            var dotL = UiKit.CreateImage("AccentDotL", rt, accentCol, raycast: false);
            dotL.sprite = UiKit.WhiteSprite;
            var dlRt = UiKit.AnchorCenter((RectTransform)dotL.transform, -(boxW * 0.5f - 46f), 0f, 10f, 10f);
            dlRt.localEulerAngles = new Vector3(0f, 0f, 45f);

            var dotR = UiKit.CreateImage("AccentDotR", rt, accentCol, raycast: false);
            dotR.sprite = UiKit.WhiteSprite;
            var drRt = UiKit.AnchorCenter((RectTransform)dotR.transform, boxW * 0.5f - 46f, 0f, 10f, 10f);
            drRt.localEulerAngles = new Vector3(0f, 0f, 45f);

            _activeToastGo = bg.gameObject;
            _activeToastCo = GameCoroutineRunner.Run(AnimateToastRoutine(bg.gameObject, rt, duration));
        }

        private static ToastTone InferToastTone(string msg)
        {
            if (msg.Contains("不足") || msg.Contains("用完") || msg.Contains("未看完") || msg.Contains("失败")
                || msg.Contains("无法") || msg.Contains("至少") || msg.Contains("未开放") || msg.Contains("未发放"))
            {
                return ToastTone.Warning;
            }
            if (msg.Contains("解锁") || msg.Contains("扫荡") || msg.Contains("破境") || msg.Contains("传说") || msg.Contains("典藏"))
            {
                return ToastTone.Gold;
            }
            if (msg.Contains("成功") || msg.Contains("获得") || msg.Contains("领取") || msg.Contains("已加入")
                || msg.Contains("已穿上") || msg.Contains("已同步") || msg.Contains("+"))
            {
                return ToastTone.Success;
            }
            return ToastTone.Info;
        }

        private static void ResolveToastPalette(ToastTone tone, out Color accent, out Color textCol)
        {
            switch (tone)
            {
                case ToastTone.Warning:
                    accent = UiTheme.Hex(0xFF9E66);
                    textCol = UiTheme.Hex(0xFFE6D0);
                    return;
                case ToastTone.Gold:
                    accent = UiTheme.Hex(0xFFE074);
                    textCol = UiTheme.Hex(0xFFF4C8);
                    return;
                case ToastTone.Success:
                    accent = UiTheme.Hex(0x64F2C6);
                    textCol = UiTheme.Hex(0xE8FFF6);
                    return;
                default:
                    accent = UiTheme.Hex(0x7CDCF8);
                    textCol = UiTheme.Hex(0xF6F8F5);
                    return;
            }
        }

        private static IEnumerator AnimateToastRoutine(GameObject go, RectTransform rt, float duration)
        {
            var cg = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;
            Vector2 targetPos = rt.anchoredPosition;
            Vector2 startPos = targetPos + new Vector2(0f, -24f);

            // Smooth pop-in (0.15s)
            float t = 0f;
            const float inDur = 0.15f;
            while (t < inDur && go != null)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / inDur);
                float ease = 1f - (1f - u) * (1f - u) * (1f - u);
                cg.alpha = ease;
                rt.anchoredPosition = Vector2.Lerp(startPos, targetPos, ease);
                rt.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, ease);
                yield return null;
            }
            if (go != null)
            {
                cg.alpha = 1f;
                rt.anchoredPosition = targetPos;
                rt.localScale = Vector3.one;
            }

            // Hold
            float hold = Mathf.Max(0.35f, duration - 0.45f);
            float waited = 0f;
            while (waited < hold && go != null)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            // Gentle float-up fade-out (0.30s)
            t = 0f;
            const float outDur = 0.30f;
            while (t < outDur && go != null)
            {
                t += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(t / outDur);
                cg.alpha = 1f - u;
                rt.anchoredPosition = Vector2.Lerp(targetPos, targetPos + new Vector2(0f, 18f), u);
                yield return null;
            }
            if (go != null)
            {
                if (_activeToastGo == go) _activeToastGo = null;
                UnityEngine.Object.Destroy(go);
            }
            _activeToastCo = null;
        }
    }
}
