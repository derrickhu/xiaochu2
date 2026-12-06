using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Studio.TestHarness
{
    /// <summary>
    /// 跨项目通用 uGUI 确定性 UI 布局与交互体检器（0 误报原则，不依赖 VLM 猜测）：
    /// 1. 文字垂直截断 / 框体溢出 / 完全裁空 / BestFit 缩过小
    /// 2. 动态子集字体缺字（Font.HasCharacter 逐字检测）
    /// 3. 手机视口越界（PhoneRoot）与滚动列表横向溢出
    /// 4. 全面屏微信右上角胶囊遮挡 & 底部 Home 安全区侵入
    /// 5. 同层按钮重叠 & 真实渲染字形重叠（基于 cachedTextGenerator.verts）
    /// 6. 按钮真实点击可达性（EventSystem.RaycastAll 抓透明遮罩挡死）
    /// 7. 丢图白块（Missing Sprite）与实图拉伸变形（Aspect Ratio Distortion）
    /// </summary>
    public static class UiLayoutAuditor
    {
        private static readonly Regex RichTagRegex = new Regex("<[^>]+>", RegexOptions.Compiled);

        private static readonly string[] SuspiciousArtKeywords =
        {
            "icon", "avatar", "portrait", "sprite", "art", "logo",
            "badge", "pet", "enemy", "orb", "banner", "thumb", "hero", "monster"
        };

        private static readonly string[] IntentionalSolidKeywords =
        {
            "bg", "background", "backdrop", "splash", "scrim", "dim", "cover", "wallpaper",
            "vignette", "glow", "halo", "fill", "bar", "line", "sep", "divider", "mask",
            "viewport", "hit", "raycast", "shadow", "flash", "highlight", "progress", "track",
            "slider", "handle", "overlay", "veil", "smoke", "fog", "stripe", "beam"
        };

        private static readonly string[] FeedbackScriptKeywords =
        {
            "press", "scale", "punch", "bounce", "juice", "tween", "anim", "spring", "hover", "click"
        };

        private static readonly string[] BackgroundNameKeywords =
        {
            "bg", "background", "backdrop", "splash", "scrim", "dim", "cover", "wallpaper", "vignette", "glow", "halo", "wash", "gradient", "shadow"
        };

        private static readonly string[] FocalArtNameKeywords =
        {
            "enemysprite", "showcaseart", "pagoda", "gate", "monster", "bossart", "heroart", "character", "body"
        };

        private static readonly string[] HudOccluderNameKeywords =
        {
            "hp", "bar", "track", "frame", "name", "plaque", "ribbon", "banner", "title", "pill", "cta", "btn", "button", "tag", "badge", "panel", "card"
        };

        private static readonly string[] DecorPlaqueNameKeywords =
        {
            "plate", "plaque", "banner", "ribbon", "ornament", "title"
        };

        private static readonly string[] SiblingWidgetNameKeywords =
        {
            "chargebg", "progress", "lock", "padlock", "cta", "star", "orb", "bar", "slider", "badge", "tag", "pill", "icon"
        };

        private static readonly string[] DebugUiExactTokens =
        {
            "gm跳波", "gm面板", "gm调试", "一键通关", "debug", "cheat"
        };

        /// <summary>
        /// v2.4 去 AI 说教与研发黑话泄露黑名单：禁止在面向玩家的游戏 UI 中出现研发/变现术语、AI 说明书套话或保姆式指挥语。
        /// </summary>
        private static readonly string[] AiSlopCopyTokens =
        {
            "纯iaa", "纯 iaa", "零充值全免费", "全免充零氪", "全免充", "零逼氪", "防非酋",
            "零浪费", "零试错成本", "配置 v20", "(配置 v", "循环：", "点古殿牌匾", "彻底告别", "系统为您",
            "减负", "心流", "痛点", "商业化", "防卡死"
        };

        private sealed class AuditedTextEntry
        {
            public Text Text;
            public string Path;
            public Rect RenderedRect;
            public Rect VisibleRect;
            public string PlainText;
            public bool InScrollRect;
            public int DrawOrder;
        }

        private sealed class AuditedButtonEntry
        {
            public Button Button;
            public string Path;
            public Rect ScreenRect;
            public Rect VisibleRect;
            public bool InScrollRect;
            public int DrawOrder;
        }

        private sealed class AuditedImageEntry
        {
            public Image Image;
            public string Path;
            public Rect ScreenRect;
            public Rect AspectRect;
            public Rect VisibleRect;
            public float EffectiveAlpha;
            public bool IsFullCoverBg;
            public bool InScrollRect;
            public int DrawOrder;
        }

        public static ScreenAuditResult AuditCurrentScreen(
            string screenId,
            string label,
            UiAuditConfig config,
            List<ConsoleLogEntry> screenConsoleErrors = null)
        {
            Canvas.ForceUpdateCanvases();

            var result = new ScreenAuditResult
            {
                screenId = screenId,
                label = label,
                screenWidth = Screen.width,
                screenHeight = Screen.height,
            };

            RectTransform phoneRoot = config.PhoneRoot;
            if (phoneRoot == null)
            {
                var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
                if (canvas != null) phoneRoot = (RectTransform)canvas.transform;
            }
            if (phoneRoot == null)
            {
                AddIssue(result, "P0", "NO_CANVAS", "未找到任何活跃 Canvas / PhoneRoot", "", default);
                return result;
            }

            Rect phoneRect = GetScreenRect(phoneRoot);
            var phoneNorm = NormalizedRect.FromScreenRect(phoneRect, Screen.width, Screen.height);
            result.phoneRectNormX = phoneNorm.x;
            result.phoneRectNormY = phoneNorm.y;
            result.phoneRectNormW = phoneNorm.w;
            result.phoneRectNormH = phoneNorm.h;

            float designToScreen = Mathf.Max(0.1f, phoneRect.width / Mathf.Max(1f, config.DesignWidth));
            float tolPx = config.BoundsTolerancePx * designToScreen;

            // 计算全面屏模拟微信胶囊与底部安全区（屏幕坐标系，原点左下）
            Rect capsuleRect = default;
            Rect bottomSafeRect = default;
            bool checkCapsule = config.SimulateWeChatCapsule;
            if (checkCapsule)
            {
                capsuleRect = config.CapsuleScreenRectOverride ?? ComputeDefaultWeChatCapsuleRect(Screen.width, Screen.height);
                result.hasCapsuleSim = true;
                result.capsuleBox = NormalizedRect.FromScreenRect(capsuleRect, Screen.width, Screen.height);

                float bottomH = Screen.height * Mathf.Clamp01(config.BottomSafeHeightRatio);
                if (bottomH > 2f)
                {
                    bottomSafeRect = new Rect(0f, 0f, Screen.width, bottomH);
                    result.hasBottomSafeSim = true;
                    result.bottomSafeBox = NormalizedRect.FromScreenRect(bottomSafeRect, Screen.width, Screen.height);
                }
            }

            // 0. 全面屏顶部黑边/空洞检测（背景未铺满刘海/胶囊上方导致顶边留黑条）
            float screenAspect = Screen.height / Mathf.Max(1f, (float)Screen.width);
            if (screenAspect > 1.85f)
            {
                float topVoidPx = Screen.height - phoneRect.yMax;
                if (topVoidPx > 10f)
                {
                    AddIssue(
                        result, "P1", "TALL_SCREEN_TOP_VOID",
                        $"全面屏顶部出现 {topVoidPx / designToScreen:0}px 黑边空洞（PhoneRoot 整体下移导致背景未通顶）",
                        phoneRoot.name,
                        NormalizedRect.FromScreenRect(new Rect(0f, phoneRect.yMax, Screen.width, topVoidPx), Screen.width, Screen.height),
                        detail: "全面屏应背景通顶铺满，仅交互 HUD 按安全区下移，避免顶部漏黑条");
                }
            }

            // 1. 自动识别当前最顶层交互作用域（区分弹窗前景与被压暗背景）
            Transform scopeRoot = ResolveActiveScopeRoot(phoneRoot, phoneRect);
            result.activeScopePath = GetHierarchyPath(scopeRoot, phoneRoot);

            var allGraphics = scopeRoot.GetComponentsInChildren<Graphic>(false);
            var allButtons = scopeRoot.GetComponentsInChildren<Button>(false);

            var auditedTexts = new List<AuditedTextEntry>(64);
            var auditedButtons = new List<AuditedButtonEntry>(48);
            var auditedImages = new List<AuditedImageEntry>(128);
            var fontSizeBuckets = new HashSet<int>();
            float widthScale = config.DesignWidth / 1080f;
            float minReadablePx = config.MinReadableFontDesignPx * widthScale;

            // 建立精确绘制顺序索引（GetComponentsInChildren<Graphic> 按层级先序遍历，严格等于同 Canvas 绘制顺序）
            var drawOrderMap = new Dictionary<Transform, int>(allGraphics.Length * 2);
            for (int i = 0; i < allGraphics.Length; i++)
            {
                if (allGraphics[i] != null && !drawOrderMap.ContainsKey(allGraphics[i].transform))
                {
                    drawOrderMap[allGraphics[i].transform] = i;
                }
            }

            // 2. 逐个扫描可见 Text（截断 / 溢出 / 缺字 / 孤儿换行 / 越界 / 胶囊 / GM 泄露 / 对比度采样导出）
            foreach (var g in allGraphics)
            {
                var txt = g as Text;
                if (txt == null) continue;
                if (!IsGraphicVisible(txt)) continue;

                string raw = txt.text ?? "";
                string plain = txt.supportRichText ? RichTagRegex.Replace(raw, "") : raw;
                string plainNoWs = StripWhitespace(plain);
                if (string.IsNullOrEmpty(plainNoWs)) continue;

                var rt = txt.rectTransform;
                Rect rtScreen = GetScreenRect(rt);
                if (rtScreen.width < 1f || rtScreen.height < 1f) continue;

                bool inScroll = TryGetScrollViewportRect(rt, out Rect scrollViewport);
                Rect visibleClipped = ComputeClippedScreenRect(rt, rtScreen);
                if (inScroll && (visibleClipped.width < 2f || visibleClipped.height < 2f))
                {
                    // 滚动列表可视视口之外的条目跳过
                    continue;
                }

                result.inspectedTexts++;
                string path = GetHierarchyPath(txt.transform, phoneRoot);

                // 2b. 实际渲染字形包围盒（通过 TextGenerator 顶点精确获取）
                Rect renderedRect = ComputeRenderedTextScreenRect(txt, rt, rtScreen, out int renderedVerts, out int usedBestFitSize);
                Rect checkRect = renderedVerts > 0 ? renderedRect : rtScreen;
                float effFontPx = (txt.resizeTextForBestFit && usedBestFitSize > 0) ? usedBestFitSize : txt.fontSize;
                float lossyScale = Mathf.Max(0.25f, (Mathf.Abs(rt.lossyScale.x) + Mathf.Abs(rt.lossyScale.y)) * 0.5f / Mathf.Max(0.01f, designToScreen));
                float effDesignFontPx = effFontPx * Mathf.Clamp(lossyScale, 0.5f, 2.0f);
                fontSizeBuckets.Add(Mathf.RoundToInt(effDesignFontPx / 2f) * 2);
                bool hasOutlineOrShadow = HasEnabledOutlineOrShadow(txt);
                Transform framedParent = FindNearestFramedParent(rt, phoneRoot, phoneRect);

                // 2a. 子集字体缺字检测（P0 + 导出供外部二进制 TTF cmap 精确二次校验 & 实拍像素 WCAG 对比度检测）
                if (txt.font != null)
                {
                    float effAlpha = GetEffectiveAlpha(txt);
                    var outlineComp = txt.GetComponent<Outline>();
                    bool hasOutline = outlineComp != null && outlineComp.enabled && outlineComp.effectColor.a > 0.05f;
                    float outThick = hasOutline
                        ? Mathf.Max(Mathf.Abs(outlineComp.effectDistance.x), Mathf.Abs(outlineComp.effectDistance.y))
                        : 0f;

                    result.renderedTexts.Add(new RenderedTextSample
                    {
                        fontName = txt.font.name,
                        plainText = plainNoWs,
                        nodePath = path,
                        box = NormalizedRect.FromScreenRect(rtScreen, Screen.width, Screen.height),
                        renderedBox = NormalizedRect.FromScreenRect(checkRect, Screen.width, Screen.height),
                        fontSize = usedBestFitSize > 0 ? usedBestFitSize : txt.fontSize,
                        designFontSize = effDesignFontPx,
                        hasRichColor = txt.supportRichText && raw.IndexOf("<color", StringComparison.OrdinalIgnoreCase) >= 0,
                        colorHex = ColorUtility.ToHtmlStringRGBA(txt.color),
                        colorR = txt.color.r,
                        colorG = txt.color.g,
                        colorB = txt.color.b,
                        colorA = effAlpha,
                        hasOutlineOrShadow = hasOutlineOrShadow,
                        hasOutline = hasOutline,
                        outlineR = hasOutline ? outlineComp.effectColor.r : 0f,
                        outlineG = hasOutline ? outlineComp.effectColor.g : 0f,
                        outlineB = hasOutline ? outlineComp.effectColor.b : 0f,
                        outlineA = hasOutline ? outlineComp.effectColor.a * effAlpha : 0f,
                        outlineThickness = outThick,
                        inButtonOrCard = framedParent != null,
                    });

                    string missing = FindMissingGlyphs(txt.font, plainNoWs);
                    if (!string.IsNullOrEmpty(missing))
                    {
                        AddIssue(
                            result, "P0", "MISSING_GLYPH",
                            $"字体 '{txt.font.name}' 缺失字形: [{missing}]",
                            path,
                            NormalizedRect.FromScreenRect(rtScreen, Screen.width, Screen.height),
                            detail: $"原文: \"{TruncatePreview(plain, 40)}\"",
                            category: "mechanical");
                    }
                }

                // v2.1 审美规则：极小字号可读性红线（仅拦截非 BestFit 硬写过小字号）
                if (config.AuditAesthetics && !txt.resizeTextForBestFit && effDesignFontPx < minReadablePx - 0.5f)
                {
                    AddIssue(
                        result, "P1", "TEXT_TOO_SMALL",
                        $"字号过小难以阅读（实测 {effDesignFontPx:0.0}px < 最低可读 {minReadablePx:0}px）",
                        path,
                        NormalizedRect.FromScreenRect(checkRect, Screen.width, Screen.height),
                        detail: $"原文: \"{TruncatePreview(plain, 32)}\"",
                        category: "aesthetic");
                }

                if (renderedVerts == 0)
                {
                    AddIssue(
                        result, "P0", "TEXT_CLIPPED_EMPTY",
                        $"文字被完全裁空不可见（容器 {rt.rect.width:0}×{rt.rect.height:0}）",
                        path,
                        NormalizedRect.FromScreenRect(rtScreen, Screen.width, Screen.height),
                        detail: $"原文: \"{TruncatePreview(plain, 40)}\" fontSize={txt.fontSize}",
                        category: "mechanical");
                }
                else
                {
                    // 2c. 垂直/水平截断 + 框体溢出 + v2 内边距呼吸感检测
                    CheckTextTruncationAndOverflow(
                        result, txt, rt, path, plain, rtScreen, renderedRect, usedBestFitSize,
                        phoneRoot, phoneRect, designToScreen, inScroll, config, framedParent);

                    // 2f. 短标签孤儿换行 & 多段尾行孤儿字/孤儿标点检测（v2.4：含显式 \n 的段落亦逐段验算！）
                    CheckOrphanLineWrap(result, txt, path, raw, plain, renderedRect);

                    // 2f+. v2.4 玩家视角去 AI 说教与研发黑话泄露检测（P1：拦截全免充/纯IAA/防非酋/配置版本号/超长保姆横幅）
                    if (config.AuditAesthetics)
                        CheckVerboseAiCopy(result, path, plain, renderedRect, framedParent, phoneRoot, designToScreen, inScroll);
                }

                // 2g. 正式态调试/GM 按钮文字泄露检测（P0）
                if (config.EnforceNoDebugUi && LooksLikeDebugUiText(plain, path))
                {
                    AddIssue(
                        result, "P0", "DEBUG_UI_LEAK",
                        $"疑似开发/GM 调试控件暴露在正式巡检视图中（\"{TruncatePreview(plain, 20)}\"）",
                        path,
                        NormalizedRect.FromScreenRect(checkRect, Screen.width, Screen.height),
                        detail: "GM/调试入口仅允许在 devtools/白名单可见，正式体验态必须隐藏",
                        category: "experience");
                }

                // 2d. 视口越界 / 滚动横向溢出
                if (inScroll)
                {
                    CheckScrollHorizontalOverflow(result, path, $"文字 \"{TruncatePreview(plain, 20)}\"", checkRect, scrollViewport, tolPx, designToScreen);
                }
                else
                {
                    CheckPhoneBounds(result, path, $"文字 \"{TruncatePreview(plain, 20)}\"", checkRect, phoneRect, tolPx, designToScreen);
                }

                // 2e. 全面屏微信胶囊遮挡
                if (checkCapsule && IntersectsBy(checkRect, capsuleRect, 4f * designToScreen))
                {
                    AddIssue(
                        result, "P0", "CAPSULE_OCCLUSION",
                        $"文字 \"{TruncatePreview(plain, 18)}\" 被微信右上角胶囊遮挡",
                        path,
                        NormalizedRect.FromScreenRect(checkRect, Screen.width, Screen.height),
                        detail: $"需避让胶囊区域（下移或左移）");
                }

                auditedTexts.Add(new AuditedTextEntry
                {
                    Text = txt,
                    Path = path,
                    RenderedRect = checkRect,
                    VisibleRect = IntersectRects(checkRect, visibleClipped),
                    PlainText = plainNoWs,
                    InScrollRect = inScroll,
                    DrawOrder = drawOrderMap.TryGetValue(txt.transform, out int tOrd) ? tOrd : 0,
                });
            }

            // 3. 逐个扫描可见 Button（点击可达性 / 尺寸 / 越界 / 胶囊 / 底部安全区）
            var raycastResults = new List<RaycastResult>(16);
            float phoneArea = Mathf.Max(1f, phoneRect.width * phoneRect.height);

            foreach (var btn in allButtons)
            {
                if (btn == null || !btn.enabled || !btn.gameObject.activeInHierarchy) continue;
                if (!btn.interactable) continue;
                if (!IsTransformEffectivelyVisible(btn.transform)) continue;

                var rt = btn.transform as RectTransform;
                if (rt == null) continue;
                Rect btnScreen = GetScreenRect(rt);
                if (btnScreen.width < 2f || btnScreen.height < 2f) continue;

                // 跳过全屏弹窗暗底 Scrim 按钮
                if (btnScreen.width * btnScreen.height >= phoneArea * 0.65f) continue;

                bool inScroll = TryGetScrollViewportRect(rt, out Rect scrollViewport);
                Rect visibleClipped = ComputeClippedScreenRect(rt, btnScreen);
                if (inScroll && (visibleClipped.width < 12f || visibleClipped.height < 12f)) continue;

                result.inspectedButtons++;
                string path = GetHierarchyPath(btn.transform, phoneRoot);

                // 3a. 越界检测
                if (inScroll)
                {
                    CheckScrollHorizontalOverflow(result, path, "按钮", btnScreen, scrollViewport, tolPx, designToScreen);
                }
                else
                {
                    CheckPhoneBounds(result, path, "按钮", btnScreen, phoneRect, tolPx, designToScreen);
                }

                // 3b. 触控热区过小检测（P1，按 DesignWidth/1080 归一化至 1080p 标准人体工学下限）
                float designW = btnScreen.width / designToScreen;
                float designH = btnScreen.height / designToScreen;
                float minTouchScaled = config.MinTouchTargetDesignPx * widthScale;
                if (designW < minTouchScaled - 0.5f || designH < minTouchScaled - 0.5f)
                {
                    AddIssue(
                        result, "P1", "TOUCH_TARGET_SMALL",
                        $"按钮点击热区偏小（{designW:0}×{designH:0} < {minTouchScaled:0}px）",
                        path,
                        NormalizedRect.FromScreenRect(btnScreen, Screen.width, Screen.height));
                }

                // 3b-2. v2.3 按钮真实可见图标尺寸校验（防止透明热区里塞高瘦 preserveAspect 挂穗图导致实看仅 26px！）
                if (config.AuditAesthetics && designW < 320f * widthScale && designH < 320f * widthScale)
                {
                    CheckButtonVisibleIconErgonomics(result, btn, path, btnScreen, designToScreen, widthScale, config);
                }

                // 3c. 微信胶囊与底部安全区检测
                if (checkCapsule)
                {
                    if (IntersectsBy(btnScreen, capsuleRect, 4f * designToScreen))
                    {
                        AddIssue(
                            result, "P0", "CAPSULE_OCCLUSION",
                            "按钮被微信右上角胶囊遮挡（真机无法点击）",
                            path,
                            NormalizedRect.FromScreenRect(btnScreen, Screen.width, Screen.height));
                    }
                    if (result.hasBottomSafeSim && IntersectsBy(btnScreen, bottomSafeRect, 4f * designToScreen))
                    {
                        AddIssue(
                            result, "P1", "BOTTOM_SAFE_INTRUSION",
                            "按钮侵入全面屏底部 Home 安全条区域",
                            path,
                            NormalizedRect.FromScreenRect(btnScreen, Screen.width, Screen.height));
                    }
                }

                // 3d. 真实 EventSystem.RaycastAll 点击可达性验证（专抓透明层/上层挡死按钮）
                if (EventSystem.current != null && visibleClipped.width >= 6f && visibleClipped.height >= 6f)
                {
                    var ped = new PointerEventData(EventSystem.current)
                    {
                        position = visibleClipped.center,
                    };
                    raycastResults.Clear();
                    EventSystem.current.RaycastAll(ped, raycastResults);

                    if (raycastResults.Count == 0)
                    {
                        AddIssue(
                            result, "P0", "BUTTON_NO_RAYCAST",
                            "按钮无有效 RaycastTarget，点击无响应",
                            path,
                            NormalizedRect.FromScreenRect(visibleClipped, Screen.width, Screen.height));
                    }
                    else
                    {
                        var topHit = raycastResults[0].gameObject;
                        if (topHit != null && !IsSelfOrRelated(topHit.transform, btn.transform))
                        {
                            string blockerPath = GetHierarchyPath(topHit.transform, phoneRoot);
                            AddIssue(
                                result, "P0", "BUTTON_BLOCKED",
                                $"按钮中心被上层对象遮挡点不到（阻挡者: {topHit.name}）",
                                path,
                                NormalizedRect.FromScreenRect(visibleClipped, Screen.width, Screen.height),
                                otherNodePath: blockerPath,
                                hasOtherBox: true,
                                otherBox: NormalizedRect.FromScreenRect(GetScreenRect(topHit.transform as RectTransform), Screen.width, Screen.height),
                                detail: $"阻挡路径: {blockerPath}");
                        }
                    }
                }

                // 3e. v2.1 体验手感检测：可点大按钮是否具备按压弹性/颜色过渡反馈（防死板塑料点击感）
                if (config.AuditAesthetics && designW >= 54f * widthScale && designH >= 44f * widthScale)
                {
                    if (!HasButtonPressFeedback(btn))
                    {
                        result.buttonsWithoutFeedback++;
                        AddIssue(
                            result, "P2", "BUTTON_NO_FEEDBACK",
                            "按钮缺少按压视觉反馈（Transition=None 且无 PressScale/弹动脚本，点击手感发死）",
                            path,
                            NormalizedRect.FromScreenRect(btnScreen, Screen.width, Screen.height),
                            category: "experience");
                    }
                }

                auditedButtons.Add(new AuditedButtonEntry
                {
                    Button = btn,
                    Path = path,
                    ScreenRect = btnScreen,
                    VisibleRect = visibleClipped,
                    InScrollRect = inScroll,
                    DrawOrder = drawOrderMap.TryGetValue(btn.transform, out int bOrd) ? bOrd : 0,
                });
            }

            // 4. 逐个扫描可见 Image（丢图白块 / 占位图泄露 / 拉伸变形 / 红点统计 / 语义边界记录）
            int activeRedDots = 0;
            foreach (var g in allGraphics)
            {
                var img = g as Image;
                if (img == null) continue;
                if (!IsGraphicVisible(img)) continue;

                var rt = img.rectTransform;
                Rect imgScreen = GetScreenRect(rt);
                if (imgScreen.width < 2f || imgScreen.height < 2f) continue;

                bool inScroll = TryGetScrollViewportRect(rt, out Rect scrollViewport);
                Rect visibleClipped = ComputeClippedScreenRect(rt, imgScreen);
                if (inScroll && (visibleClipped.width < 2f || visibleClipped.height < 2f)) continue;

                result.inspectedImages++;
                string path = GetHierarchyPath(img.transform, phoneRoot);
                bool isFullCoverBg = IsIntentionalCoverOrScrim(img, imgScreen, phoneRect);
                float dw = imgScreen.width / designToScreen;
                float dh = imgScreen.height / designToScreen;

                // v2.1 体验统计：活跃红点徽章计数（用于拦截 FTUE 首屏红点轰炸）
                if (IsLikelyRedDot(img, dw, dh))
                {
                    activeRedDots++;
                }

                // 4a. 丢图白块检测（P0：不依赖命名关键词，任意 >=14px 无贴图纯白不透明块且非 Mask 即报）
                if (img.sprite == null && IsOpaqueWhite(img.color) && img.GetComponent<Mask>() == null)
                {
                    if (dw >= 14f && dh >= 14f && !isFullCoverBg)
                    {
                        AddIssue(
                            result, "P0", "MISSING_SPRITE",
                            $"疑似美术图片加载失败变成纯白块（{img.name}, {dw:0}×{dh:0}）",
                            path,
                            NormalizedRect.FromScreenRect(imgScreen, Screen.width, Screen.height),
                            category: "mechanical");
                    }
                }

                // 4a-v2. 审美红线：粗糙未贴图占位块 / 异常亮白或品红错误色泄露到按钮/大徽章中
                if (config.AuditAesthetics &&
                    !isFullCoverBg &&
                    img.GetComponent<Mask>() == null &&
                    dw >= 44f * widthScale && dh >= 44f * widthScale &&
                    !NameContainsAny(img.name, IntentionalSolidKeywords))
                {
                    bool isTinyPrimitiveTex = img.sprite == null ||
                        (img.sprite.texture != null && img.sprite.texture.width <= 8 && img.sprite.texture.height <= 8);
                    bool isHostButton = img.GetComponent<Button>() != null;
                    bool isGlaringWhite = img.color.r > 0.92f && img.color.g > 0.92f && img.color.b > 0.92f && img.color.a > 0.85f;
                    bool isErrorMagenta = img.color.r > 0.90f && img.color.g < 0.15f && img.color.b > 0.90f && img.color.a > 0.50f;
                    if (isErrorMagenta || (isTinyPrimitiveTex && isGlaringWhite && isHostButton))
                    {
                        AddIssue(
                            result, "P1", "PLACEHOLDER_PRIMITIVE_LEAK",
                            isErrorMagenta
                                ? $"检测到品红异常材质/占位块（{img.name}, {dw:0}×{dh:0}）"
                                : $"按钮使用了未贴图纯白占位色块（{img.name}, {dw:0}×{dh:0}），疑似丢失 UI 贴图名或回退到默认白框",
                            path,
                            NormalizedRect.FromScreenRect(imgScreen, Screen.width, Screen.height),
                            detail: $"sprite={(img.sprite != null ? img.sprite.name : "null")} color=#{ColorUtility.ToHtmlStringRGBA(img.color)}",
                            category: "aesthetic");
                    }
                }

                // 4b. 实图宽高比拉伸变形检测（P1，跳过九宫格/程序纹理/全屏底图/已开 preserveAspect 等比渲染图）
                if (img.sprite != null &&
                    !isFullCoverBg &&
                    !img.preserveAspect &&
                    img.type == Image.Type.Simple &&
                    img.sprite.border == Vector4.zero &&
                    img.sprite.texture != null &&
                    img.sprite.texture.hideFlags != HideFlags.HideAndDontSave &&
                    !string.IsNullOrEmpty(img.sprite.texture.name) &&
                    img.sprite.rect.width >= 32f &&
                    img.sprite.rect.height >= 32f &&
                    imgScreen.width * imgScreen.height < phoneArea * 0.85f)
                {
                    float spriteAspect = img.sprite.rect.width / Mathf.Max(1f, img.sprite.rect.height);
                    // 旋转过的骨骼/贴图若直接用旋转后 AABB 会产生几何假畸变；旋转角 > 3° 时改用未旋转局部尺寸 × lossyScale 验算真实拉伸！
                    float rotZ = Mathf.Abs(Mathf.DeltaAngle(0f, rt.eulerAngles.z));
                    float renderAspect = (rotZ > 3f && rt.rect.width > 1f && rt.rect.height > 1f)
                        ? (rt.rect.width * Mathf.Max(0.01f, Mathf.Abs(rt.lossyScale.x))) /
                          Mathf.Max(0.01f, rt.rect.height * Mathf.Max(0.01f, Mathf.Abs(rt.lossyScale.y)))
                        : (imgScreen.width / Mathf.Max(1f, imgScreen.height));
                    float distortion = Mathf.Max(spriteAspect / renderAspect, renderAspect / spriteAspect);
                    if (distortion > config.MaxAspectDistortion)
                    {
                        AddIssue(
                            result, "P1", "IMAGE_DISTORTED",
                            $"图片比例拉伸变形 {distortion:0.00}x（原图 {img.sprite.rect.width:0}×{img.sprite.rect.height:0}，渲染 {imgScreen.width / designToScreen:0}×{imgScreen.height / designToScreen:0}）",
                            path,
                            NormalizedRect.FromScreenRect(imgScreen, Screen.width, Screen.height),
                            detail: $"贴图: {img.sprite.texture.name}");
                    }
                }

                // 4c. 记录图片语义边界与绘制顺序，供后续 L2 审美/遮挡/碰撞/构图平衡检测使用
                Rect aspectRect = GetAspectFittedScreenRect(img, imgScreen);
                auditedImages.Add(new AuditedImageEntry
                {
                    Image = img,
                    Path = path,
                    ScreenRect = imgScreen,
                    AspectRect = aspectRect,
                    VisibleRect = IntersectRects(aspectRect, visibleClipped),
                    EffectiveAlpha = GetEffectiveAlpha(img),
                    IsFullCoverBg = isFullCoverBg,
                    InScrollRect = inScroll,
                    DrawOrder = drawOrderMap.TryGetValue(img.transform, out int iOrd) ? iOrd : 0,
                });
            }

            // 5. 同层按钮两两重叠检测（P0）
            float minOverlapPx = config.OverlapMinPx * designToScreen;
            for (int i = 0; i < auditedButtons.Count; i++)
            {
                for (int j = i + 1; j < auditedButtons.Count; j++)
                {
                    var a = auditedButtons[i];
                    var b = auditedButtons[j];
                    if (IsSelfOrRelated(a.Button.transform, b.Button.transform)) continue;

                    Rect inter = IntersectRects(a.VisibleRect, b.VisibleRect);
                    if (inter.width < minOverlapPx || inter.height < minOverlapPx) continue;

                    float areaInter = inter.width * inter.height;
                    float minArea = Mathf.Min(a.VisibleRect.width * a.VisibleRect.height, b.VisibleRect.width * b.VisibleRect.height);
                    if (minArea > 1f && areaInter / minArea >= config.OverlapMinRatio)
                    {
                        AddIssue(
                            result, "P0", "BUTTON_OVERLAP",
                            $"两个按钮互相重叠（'{a.Button.name}' 与 '{b.Button.name}' 重叠 {areaInter / minArea * 100f:0}%）",
                            a.Path,
                            NormalizedRect.FromScreenRect(a.VisibleRect, Screen.width, Screen.height),
                            otherNodePath: b.Path,
                            hasOtherBox: true,
                            otherBox: NormalizedRect.FromScreenRect(b.VisibleRect, Screen.width, Screen.height),
                            detail: $"重叠尺寸 {inter.width / designToScreen:0}×{inter.height / designToScreen:0}px");
                    }
                }
            }

            // 6. 同层文字真实字形两两重叠检测（P0）
            for (int i = 0; i < auditedTexts.Count; i++)
            {
                for (int j = i + 1; j < auditedTexts.Count; j++)
                {
                    var a = auditedTexts[i];
                    var b = auditedTexts[j];
                    if (IsSelfOrRelated(a.Text.transform, b.Text.transform)) continue;

                    // 排除手工描边/阴影双份同文案 Text（同文案且中心距极小）
                    if (a.PlainText == b.PlainText &&
                        Vector2.Distance(a.RenderedRect.center, b.RenderedRect.center) < 8f * designToScreen)
                    {
                        continue;
                    }

                    Rect inter = IntersectRects(a.VisibleRect, b.VisibleRect);
                    if (inter.width < 4f * designToScreen || inter.height < 4f * designToScreen) continue;

                    float areaInter = inter.width * inter.height;
                    float minArea = Mathf.Min(a.VisibleRect.width * a.VisibleRect.height, b.VisibleRect.width * b.VisibleRect.height);
                    if (minArea > 1f && areaInter / minArea >= 0.08f)
                    {
                        AddIssue(
                            result, "P0", "TEXT_OVERLAP",
                            $"文字互相压盖（\"{TruncatePreview(a.PlainText, 12)}\" 与 \"{TruncatePreview(b.PlainText, 12)}\"）",
                            a.Path,
                            NormalizedRect.FromScreenRect(a.VisibleRect, Screen.width, Screen.height),
                            otherNodePath: b.Path,
                            hasOtherBox: true,
                            otherBox: NormalizedRect.FromScreenRect(b.VisibleRect, Screen.width, Screen.height),
                            detail: $"重叠 {inter.width / designToScreen:0}×{inter.height / designToScreen:0}px");
                    }
                }
            }

            // 6b. L2 语义审美检测：视觉焦点（怪物/角色/主角/展台）被上层 HUD/血条/名匾/飘带压盖
            CheckFocalArtOcclusion(result, auditedImages, phoneRect, phoneArea, designToScreen);

            // 6c. L2 语义审美检测：交互按钮（如弹窗关闭 ×）与非父级装饰牌匾/云纹图碰撞
            CheckDecorArtCollisions(result, auditedButtons, auditedImages, phoneArea, designToScreen);

            // 6d. L2 卡片微排版检测：同父容器内文字与兄弟功能组件（充能条/锁图标/按钮胶囊）碰撞
            CheckSiblingElementCollisions(result, auditedTexts, auditedImages, designToScreen);

            // 6d-2. v2.2 跨容器文字与前景功能控件碰撞检测 + 卡片内上下文字紧贴压线检测
            CheckCrossContainerTextCollisions(result, auditedTexts, auditedImages, phoneRoot, designToScreen);
            CheckTextVerticalCramping(result, auditedTexts, designToScreen);

            // 6d-4. v2.3 战斗核心血条厚度与内嵌字高比例体检（拦截过窄细线血条与文字顶边贴底）
            if (config.AuditAesthetics)
            {
                CheckCombatStatusBarThickness(result, scopeRoot, phoneRoot, auditedTexts, designToScreen, widthScale, config);
            }

            // 6d-3. v2.2 打开的弹窗/系统页空内容检测（防引导或入口点进去空空如也）
            if (!config.IsLoadingScreen && scopeRoot != phoneRoot && result.inspectedButtons <= 1)
            {
                int totalBodyChars = 0;
                for (int ti = 0; ti < auditedTexts.Count; ti++)
                {
                    if (auditedTexts[ti].PlainText != null)
                        totalBodyChars += auditedTexts[ti].PlainText.Length;
                }
                if (result.inspectedTexts <= 1 || totalBodyChars < 28)
                {
                    AddIssue(
                        result, "P0", "EMPTY_CONTENT_PANEL",
                        $"打开的目标面板 '{scopeRoot.name}' 疑似内容为空（仅检测到 {result.inspectedTexts} 处文本、共 {totalBodyChars} 字、{result.inspectedButtons} 个可点按钮）",
                        GetHierarchyPath(scopeRoot, phoneRoot),
                        NormalizedRect.FromScreenRect(GetScreenRect(scopeRoot as RectTransform ?? phoneRoot), Screen.width, Screen.height),
                        detail: "系统页面或引导目标页必须展示真实可操作内容，严禁空白壳体",
                        category: "experience");
                }
            }

            // 6e. L2 全面屏垂直构图平衡检测：核心主视觉与下方 HUD 之间出现超大空洞（常见于硬编码 DesignH）
            if (screenAspect > 1.85f && scopeRoot == phoneRoot)
            {
                CheckTallScreenDeadSpaceImbalance(result, auditedImages, phoneRect, designToScreen);
            }

            // 6f. v2.1 体验与认知负荷聚合校验（FTUE 首屏红点轰炸 + 单屏字号层级碎片化）
            result.activeRedDotCount = activeRedDots;
            result.distinctFontSizes = fontSizeBuckets.Count;
            if (config.AuditAesthetics)
            {
                if (config.IsFtueStart && activeRedDots > config.MaxFtueRedDots)
                {
                    AddIssue(
                        result, "P1", "RED_DOT_SPAM",
                        $"新手首屏红点过多（同时亮起 {activeRedDots} 个红点 > 上限 {config.MaxFtueRedDots}），严重分散首 3 秒核心引导焦点",
                        scopeRoot.name,
                        new NormalizedRect { x = 0.04f, y = 0.84f, w = 0.92f, h = 0.14f },
                        detail: "首屏应遵循渐进式信息披露，仅保留唯一主目标提示",
                        category: "experience");
                }
                if (fontSizeBuckets.Count > config.MaxDistinctFontSizesPerScreen)
                {
                    AddIssue(
                        result, "P2", "TYPOGRAPHY_FRAGMENTATION",
                        $"单屏存在 {fontSizeBuckets.Count} 种离散字号层级（超过推荐上限 {config.MaxDistinctFontSizesPerScreen}），排版体系不够统一",
                        scopeRoot.name,
                        new NormalizedRect { x = 0.02f, y = 0.02f, w = 0.96f, h = 0.06f },
                        detail: "建议收敛至标题 / 正文 / 按钮 / 注释 4-5 档标准 Design Token 字号",
                        category: "aesthetic");
                }
            }

            // 7. 附加本页期间捕获的运行期 Console 报错
            if (screenConsoleErrors != null)
            {
                for (int i = 0; i < screenConsoleErrors.Count; i++)
                {
                    var err = screenConsoleErrors[i];
                    AddIssue(
                        result, "P0", "CONSOLE_ERROR",
                        $"运行期报错 ({err.logType}): {TruncatePreview(err.condition, 90)}",
                        scopeRoot.name,
                        new NormalizedRect { x = 0.02f, y = 0.02f, w = 0.96f, h = 0.06f },
                        detail: err.stackTrace);
                }
            }

            return result;
        }

        private static void CheckTextTruncationAndOverflow(
            ScreenAuditResult result,
            Text txt,
            RectTransform rt,
            string path,
            string plain,
            Rect rtScreen,
            Rect renderedRect,
            int usedBestFitSize,
            RectTransform phoneRoot,
            Rect phoneRect,
            float designToScreen,
            bool inScroll,
            UiAuditConfig config,
            Transform framedParent)
        {
            float ppu = Mathf.Max(0.001f, txt.pixelsPerUnit);
            float boxW = rt.rect.width;
            float boxH = rt.rect.height;

            if (!txt.resizeTextForBestFit)
            {
                var genLayout = txt.cachedTextGeneratorForLayout;
                if (txt.verticalOverflow == VerticalWrapMode.Truncate && boxW > 1f)
                {
                    var settings = txt.GetGenerationSettings(new Vector2(boxW, 0f));
                    float prefH = genLayout.GetPreferredHeight(txt.text, settings) / ppu;
                    if (prefH > boxH + 3.5f)
                    {
                        AddIssue(
                            result, "P0", "TEXT_TRUNCATED",
                            $"文字垂直被截断（需高 {prefH:0}px，容器高仅 {boxH:0}px，裁掉 {prefH - boxH:0}px）",
                            path,
                            NormalizedRect.FromScreenRect(rtScreen, Screen.width, Screen.height),
                            detail: $"原文: \"{TruncatePreview(plain, 40)}\"");
                    }
                }

                if (txt.horizontalOverflow == HorizontalWrapMode.Wrap &&
                    txt.verticalOverflow == VerticalWrapMode.Truncate &&
                    boxW > 1f)
                {
                    // 单字比容器还宽的极端情况
                    var singleSettings = txt.GetGenerationSettings(Vector2.zero);
                    float prefW = genLayout.GetPreferredWidth(txt.text, singleSettings) / ppu;
                    if (plain.Length <= 2 && prefW > boxW + 4f)
                    {
                        AddIssue(
                            result, "P0", "TEXT_TRUNCATED",
                            $"短文本宽度超出容器（需宽 {prefW:0}px，容器宽仅 {boxW:0}px）",
                            path,
                            NormalizedRect.FromScreenRect(rtScreen, Screen.width, Screen.height),
                            detail: $"原文: \"{TruncatePreview(plain, 24)}\"");
                    }
                }
            }
            else
            {
                if (usedBestFitSize > 0 && usedBestFitSize < 15 && txt.fontSize >= 18)
                {
                    AddIssue(
                        result, "P1", "TEXT_SHRUNK_TINY",
                        $"BestFit 文字被强行缩至 {usedBestFitSize}px（原设 {txt.fontSize}px，真机难以阅读）",
                        path,
                        NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                        detail: $"原文: \"{TruncatePreview(plain, 40)}\"");
                }
            }

            // 检查文字渲染字形是否冲出其所属按钮/卡片/框体父节点（以及 v2.1 框内留白呼吸感）
            if (framedParent != null)
            {
                Rect parentRect = GetScreenRect((RectTransform)framedParent);
                // 仅当 Text 容器本身大部分位于父框内（说明意图是装在父框内）时才判溢出
                Rect rtInterParent = IntersectRects(rtScreen, parentRect);
                float rtArea = Mathf.Max(1f, rtScreen.width * rtScreen.height);
                if (rtInterParent.width * rtInterParent.height >= rtArea * 0.60f)
                {
                    float padTol = 4.5f * designToScreen;
                    float overL = parentRect.xMin - renderedRect.xMin;
                    float overR = renderedRect.xMax - parentRect.xMax;
                    float overB = parentRect.yMin - renderedRect.yMin;
                    float overT = renderedRect.yMax - parentRect.yMax;
                    float maxOver = Mathf.Max(Mathf.Max(overL, overR), Mathf.Max(overB, overT));
                    if (maxOver > padTol)
                    {
                        string dir = maxOver == overL ? "左侧" : maxOver == overR ? "右侧" : maxOver == overT ? "顶部" : "底部";
                        AddIssue(
                            result, "P0", "TEXT_OVERFLOW",
                            $"文字溢出父框 '{framedParent.name}' {dir} {maxOver / designToScreen:0}px",
                            path,
                            NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                            otherNodePath: GetHierarchyPath(framedParent, phoneRoot),
                            hasOtherBox: true,
                            otherBox: NormalizedRect.FromScreenRect(parentRect, Screen.width, Screen.height),
                            detail: $"原文: \"{TruncatePreview(plain, 32)}\"",
                            category: "mechanical");
                    }
                    else if (config != null && config.AuditAesthetics && plain.Length >= 3)
                    {
                        // v2.4 升级：文字与父框体协调性综合检测（单行横条意外折行 + 四边留白失衡/多行垂直撑满父框 → P1 TEXT_FRAME_MISMATCH）
                        float pDesignW = parentRect.width / designToScreen;
                        float pDesignH = parentRect.height / designToScreen;
                        float rDesignH = renderedRect.height / designToScreen;
                        float effFontPx = usedBestFitSize > 0 ? usedBestFitSize : txt.fontSize;
                        var gen = txt.cachedTextGenerator;
                        int lineCount = gen != null ? gen.lineCount : 1;
                        bool hasExplicitNl = (txt.text ?? "").IndexOf('\n') >= 0;

                        // (1) 单行意图横条/资源带/标头意外折成 2+ 行（如顶栏资源带「打磨\nLv.1」撑爆框高）
                        if (!hasExplicitNl && lineCount >= 2 && pDesignH <= effFontPx * 2.55f && pDesignW >= pDesignH * 2.2f)
                        {
                            AddIssue(
                                result, "P1", "TEXT_FRAME_MISMATCH",
                                $"单行框体 '{framedParent.name}'（{pDesignW:0}×{pDesignH:0}）内文字意外折成 {lineCount} 行",
                                path,
                                NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                                otherNodePath: GetHierarchyPath(framedParent, phoneRoot),
                                hasOtherBox: true,
                                otherBox: NormalizedRect.FromScreenRect(parentRect, Screen.width, Screen.height),
                                detail: $"原文: \"{TruncatePreview(plain, 34)}\"（请精简文案、微调字号或加宽横条保持单行居中）",
                                category: "aesthetic");
                        }
                        else if (pDesignW >= 110f && pDesignH >= 48f)
                        {
                            float marginL = (renderedRect.xMin - parentRect.xMin) / designToScreen;
                            float marginR = (parentRect.xMax - renderedRect.xMax) / designToScreen;
                            float marginB = (renderedRect.yMin - parentRect.yMin) / designToScreen;
                            float marginT = (parentRect.yMax - renderedRect.yMax) / designToScreen;
                            float minHoriz = Mathf.Min(marginL, marginR);
                            float minVert = Mathf.Min(marginT, marginB);
                            float vertFill = rDesignH / Mathf.Max(1f, pDesignH);
                            float minPad = config.MinInnerTextPaddingDesignPx * (config.DesignWidth / 1080f);

                            // (2) 严重挤框：多行垂直占满 >90% / 极窄边距（<4px），直接 P1 拦截！
                            bool severeVertSqueeze = lineCount >= 2 && (vertFill > 0.90f || (pDesignH >= 72f && minVert >= -1.0f && minVert < 3.5f));
                            bool severeHorizSqueeze = plain.Length >= 4 && pDesignW >= 150f && pDesignH >= 56f && minHoriz >= -1.0f && minHoriz < 4.5f;
                            if (severeVertSqueeze || severeHorizSqueeze)
                            {
                                AddIssue(
                                    result, "P1", "TEXT_FRAME_MISMATCH",
                                    $"文字与父框 '{framedParent.name}' 留白失衡（水平最小边距 {Mathf.Max(0f, minHoriz):0.0}px · 垂直占框 {vertFill * 100f:0}% · {lineCount}行）",
                                    path,
                                    NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                                    otherNodePath: GetHierarchyPath(framedParent, phoneRoot),
                                    hasOtherBox: true,
                                    otherBox: NormalizedRect.FromScreenRect(parentRect, Screen.width, Screen.height),
                                    detail: $"原文: \"{TruncatePreview(plain, 32)}\"（请缩短文案、增大内边距或扩大卡片尺寸）",
                                    category: "aesthetic");
                            }
                            else if (pDesignW >= 120f && minHoriz >= -1.0f && minHoriz < minPad)
                            {
                                AddIssue(
                                    result, "P2", "TEXT_CRAMPED_PADDING",
                                    $"文字紧贴父框 '{framedParent.name}' 边缘（留白仅 {Mathf.Max(0f, minHoriz):0.0}px < {minPad:0.0}px，视觉显拥挤）",
                                    path,
                                    NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                                    otherNodePath: GetHierarchyPath(framedParent, phoneRoot),
                                    hasOtherBox: true,
                                    otherBox: NormalizedRect.FromScreenRect(parentRect, Screen.width, Screen.height),
                                    detail: $"原文: \"{TruncatePreview(plain, 28)}\"",
                                    category: "aesthetic");
                            }
                        }
                    }
                }
            }
        }

        private static Transform FindNearestFramedParent(RectTransform rt, RectTransform phoneRoot, Rect phoneRect)
        {
            float phoneArea = Mathf.Max(1f, phoneRect.width * phoneRect.height);
            Transform cur = rt.parent;
            int depth = 0;
            while (cur != null && cur != phoneRoot && depth < 3)
            {
                var img = cur.GetComponent<Image>();
                var btn = cur.GetComponent<Button>();
                bool hasFrame = (img != null && img.enabled && img.color.a > 0.08f) || (btn != null && btn.enabled);
                if (hasFrame)
                {
                    Rect pr = GetScreenRect((RectTransform)cur);
                    if (pr.width > 12f && pr.height > 12f && pr.width * pr.height < phoneArea * 0.80f)
                    {
                        return cur;
                    }
                }
                cur = cur.parent;
                depth++;
            }
            return null;
        }

        private static void CheckPhoneBounds(
            ScreenAuditResult result,
            string path,
            string label,
            Rect rect,
            Rect phoneRect,
            float tolPx,
            float designToScreen)
        {
            float overL = phoneRect.xMin - rect.xMin;
            float overR = rect.xMax - phoneRect.xMax;
            float overB = phoneRect.yMin - rect.yMin;
            float overT = rect.yMax - phoneRect.yMax;
            float maxOver = Mathf.Max(Mathf.Max(overL, overR), Mathf.Max(overB, overT));
            if (maxOver > tolPx)
            {
                string dir = maxOver == overL ? "左边" : maxOver == overR ? "右边" : maxOver == overT ? "顶边" : "底边";
                AddIssue(
                    result, "P0", "OUT_OF_PHONE_BOUNDS",
                    $"{label}超出手机视口{dir} {maxOver / designToScreen:0}px（会被裁切）",
                    path,
                    NormalizedRect.FromScreenRect(rect, Screen.width, Screen.height));
            }
        }

        private static void CheckScrollHorizontalOverflow(
            ScreenAuditResult result,
            string path,
            string label,
            Rect rect,
            Rect viewportRect,
            float tolPx,
            float designToScreen)
        {
            float overL = viewportRect.xMin - rect.xMin;
            float overR = rect.xMax - viewportRect.xMax;
            float maxOver = Mathf.Max(overL, overR);
            if (maxOver > tolPx)
            {
                string dir = overL >= overR ? "左侧" : "右侧";
                AddIssue(
                    result, "P0", "SCROLL_OVERFLOW_X",
                    $"滚动列表内{label}横向超出视口{dir} {maxOver / designToScreen:0}px",
                    path,
                    NormalizedRect.FromScreenRect(rect, Screen.width, Screen.height));
            }
        }

        private static Transform ResolveActiveScopeRoot(RectTransform phoneRoot, Rect phoneRect)
        {
            float phoneArea = Mathf.Max(1f, phoneRect.width * phoneRect.height);
            var graphics = phoneRoot.GetComponentsInChildren<Graphic>(false);

            // 从最顶层渲染对象往前找全屏弹窗/引导阻断层（含半透 Scrim、纹理内含 alpha 的按钮遮罩、或透明引导点击层）
            for (int i = graphics.Length - 1; i >= 0; i--)
            {
                var g = graphics[i];
                if (g == null || !g.enabled || !g.gameObject.activeInHierarchy) continue;
                if (!g.raycastTarget) continue;

                Rect sr = GetScreenRect(g.rectTransform);
                if (sr.width * sr.height < phoneArea * 0.65f) continue;

                Transform parent = g.transform.parent;
                if (parent == null) continue;

                string lowName = g.name.ToLowerInvariant();
                string parentLowName = parent.name.ToLowerInvariant();
                bool looksLikeModalBlocker =
                    lowName.Contains("scrim") ||
                    lowName.Contains("dim") ||
                    lowName.Contains("mask") ||
                    lowName.Contains("backdrop") ||
                    lowName.Contains("welcomehit") ||
                    lowName.Contains("blocker") ||
                    lowName.Contains("modal") ||
                    lowName.Contains("fullsystem") ||
                    lowName.Contains("fullpanel") ||
                    lowName.Contains("loading") ||
                    parentLowName.Contains("loading") ||
                    g.GetComponent<Button>() != null;

                // 情况 A：全屏弹窗/全屏系统面板的阻断底板本身直接挂在 PhoneRoot 或主层下且自带子界面（如 SubModalDim / CenterModalDim / FullSystemPanel）
                if (parent == phoneRoot)
                {
                    if (looksLikeModalBlocker && g.transform.childCount > 0)
                        return g.transform;
                    continue;
                }

                if (parent.name == "SceneLayer" || parent.name == "OverlayLayer" || parent.name == "FloatLayer")
                {
                    if (looksLikeModalBlocker && g.transform.childCount > 0)
                        return g.transform;
                    continue;
                }

                bool isDirectSceneRootChild = parent.parent != null && parent.parent.name == "SceneLayer";
                if (isDirectSceneRootChild && !looksLikeModalBlocker) continue;
                if (!looksLikeModalBlocker)
                {
                    float alpha = GetEffectiveAlpha(g);
                    if (alpha < 0.12f || alpha > 0.95f) continue;
                }

                return parent;
            }

            // 兜底：若存在活跃的浮层气泡（如 SkillBubble）则以该气泡为顶层交互作用域
            var allGraphicsForPopover = phoneRoot.GetComponentsInChildren<Graphic>(false);
            for (int i = allGraphicsForPopover.Length - 1; i >= 0; i--)
            {
                var g = allGraphicsForPopover[i];
                if (g == null || !IsGraphicVisible(g)) continue;
                string ln = (g.name ?? "").ToLowerInvariant();
                if (ln == "skillbubble" || ln.EndsWith("popover") || ln.EndsWith("tooltip"))
                {
                    return g.transform;
                }
            }

            // 兜底：若存在名为 OverlayLayer 且下有活跃子节点，则以最后一个活跃子节点为准
            Transform overlayLayer = phoneRoot.Find("OverlayLayer");
            if (overlayLayer != null && overlayLayer.gameObject.activeInHierarchy)
            {
                for (int i = overlayLayer.childCount - 1; i >= 0; i--)
                {
                    var child = overlayLayer.GetChild(i);
                    if (child.gameObject.activeInHierarchy && child.GetComponentsInChildren<Graphic>(false).Length > 0)
                    {
                        return child;
                    }
                }
            }

            return phoneRoot;
        }

        private static Rect ComputeRenderedTextScreenRect(
            Text txt,
            RectTransform rt,
            Rect fallbackScreenRect,
            out int vertCount,
            out int usedBestFitSize)
        {
            var gen = txt.cachedTextGenerator;
            if (gen == null || gen.vertexCount == 0)
            {
                var localGen = new TextGenerator();
                var settings = txt.GetGenerationSettings(rt.rect.size);
                localGen.Populate(txt.text ?? "", settings);
                gen = localGen;
            }

            vertCount = gen.vertexCount;
            usedBestFitSize = gen.fontSizeUsedForBestFit;
            if (vertCount == 0) return fallbackScreenRect;

            var verts = gen.verts;
            float ppu = Mathf.Max(0.001f, txt.pixelsPerUnit);
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < verts.Count; i++)
            {
                Vector3 p = verts[i].position / ppu;
                if (p.x < minX) minX = p.x;
                if (p.x > maxX) maxX = p.x;
                if (p.y < minY) minY = p.y;
                if (p.y > maxY) maxY = p.y;
            }

            if (minX >= maxX || minY >= maxY) return fallbackScreenRect;

            Camera cam = ResolveCanvasCamera(rt);
            Vector2 c0 = WorldToScreen(rt.TransformPoint(new Vector3(minX, minY, 0f)), cam);
            Vector2 c1 = WorldToScreen(rt.TransformPoint(new Vector3(minX, maxY, 0f)), cam);
            Vector2 c2 = WorldToScreen(rt.TransformPoint(new Vector3(maxX, maxY, 0f)), cam);
            Vector2 c3 = WorldToScreen(rt.TransformPoint(new Vector3(maxX, minY, 0f)), cam);

            float sxMin = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x));
            float sxMax = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x));
            float syMin = Mathf.Min(Mathf.Min(c0.y, c1.y), Mathf.Min(c2.y, c3.y));
            float syMax = Mathf.Max(Mathf.Max(c0.y, c1.y), Mathf.Max(c2.y, c3.y));
            return Rect.MinMaxRect(sxMin, syMin, sxMax, syMax);
        }

        public static Rect ComputeDefaultWeChatCapsuleRect(float screenW, float screenH)
        {
            // 对齐 iPhone 14/15/16 Pro 微信小游戏真实右上角胶囊（y 原点左下）
            float xMin = screenW * 0.725f;
            float xMax = screenW * 0.975f;
            float yTopFromTop = screenH * 0.044f;
            float yBotFromTop = screenH * 0.082f;
            float yMin = screenH - yBotFromTop;
            float yMax = screenH - yTopFromTop;
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static string FindMissingGlyphs(Font font, string text)
        {
            HashSet<char> seen = null;
            StringBuilder sb = null;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (char.IsSurrogate(ch) || char.IsControl(ch) || char.IsWhiteSpace(ch)) continue;
                if (seen != null && seen.Contains(ch)) continue;

                if (!font.HasCharacter(ch))
                {
                    if (seen == null) seen = new HashSet<char>();
                    seen.Add(ch);
                    if (sb == null) sb = new StringBuilder();
                    if (sb.Length < 24) sb.Append(ch);
                }
            }
            return sb != null ? sb.ToString() : null;
        }

        private static bool IsGraphicVisible(Graphic g)
        {
            if (g == null || !g.enabled || !g.gameObject.activeInHierarchy) return false;
            return GetEffectiveAlpha(g) > 0.02f;
        }

        private static bool IsTransformEffectivelyVisible(Transform t)
        {
            Transform cur = t;
            while (cur != null)
            {
                var cg = cur.GetComponent<CanvasGroup>();
                if (cg != null && cg.alpha <= 0.02f) return false;
                cur = cur.parent;
            }
            return true;
        }

        private static float GetEffectiveAlpha(Graphic g)
        {
            float a = g.color.a;
            if (a <= 0.02f) return 0f;
            Transform cur = g.transform;
            while (cur != null)
            {
                var cg = cur.GetComponent<CanvasGroup>();
                if (cg != null)
                {
                    a *= cg.alpha;
                    if (a <= 0.02f) return 0f;
                }
                cur = cur.parent;
            }
            return a;
        }

        private static bool IsIntentionalCoverOrScrim(Image img, Rect imgScreen, Rect phoneRect)
        {
            bool enclosesPhone =
                imgScreen.width >= phoneRect.width * 0.96f &&
                imgScreen.height >= phoneRect.height * 0.96f;
            if (enclosesPhone) return true;

            if (NameContainsAny(img.name, BackgroundNameKeywords) &&
                (imgScreen.width >= phoneRect.width * 0.90f || imgScreen.height >= phoneRect.height * 0.90f))
            {
                return true;
            }
            return false;
        }

        private static bool TryGetScrollViewportRect(Transform t, out Rect viewportRect)
        {
            var sr = t.GetComponentInParent<ScrollRect>();
            if (sr != null && sr.content != null && t.IsChildOf(sr.content))
            {
                var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                viewportRect = GetScreenRect(vp);
                return true;
            }
            viewportRect = default;
            return false;
        }

        private static Rect ComputeClippedScreenRect(Transform t, Rect screenRect)
        {
            Rect r = screenRect;
            Transform cur = t.parent;
            while (cur != null)
            {
                var rm2d = cur.GetComponent<RectMask2D>();
                if (rm2d != null && rm2d.enabled)
                {
                    r = IntersectRects(r, GetScreenRect((RectTransform)cur));
                }
                else
                {
                    var mask = cur.GetComponent<Mask>();
                    if (mask != null && mask.enabled)
                    {
                        r = IntersectRects(r, GetScreenRect((RectTransform)cur));
                    }
                }
                cur = cur.parent;
            }
            return r;
        }

        public static Rect GetScreenRect(RectTransform rt)
        {
            if (rt == null) return default;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Camera cam = ResolveCanvasCamera(rt);
            Vector2 c0 = WorldToScreen(corners[0], cam);
            Vector2 c1 = WorldToScreen(corners[1], cam);
            Vector2 c2 = WorldToScreen(corners[2], cam);
            Vector2 c3 = WorldToScreen(corners[3], cam);
            float minX = Mathf.Min(Mathf.Min(c0.x, c1.x), Mathf.Min(c2.x, c3.x));
            float maxX = Mathf.Max(Mathf.Max(c0.x, c1.x), Mathf.Max(c2.x, c3.x));
            float minY = Mathf.Min(Mathf.Min(c0.y, c1.y), Mathf.Min(c2.y, c3.y));
            float maxY = Mathf.Max(Mathf.Max(c0.y, c1.y), Mathf.Max(c2.y, c3.y));
            return Rect.MinMaxRect(minX, minY, maxX, maxY);
        }

        private static Camera ResolveCanvasCamera(Transform t)
        {
            var canvas = t.GetComponentInParent<Canvas>();
            if (canvas == null) return null;
            var root = canvas.rootCanvas;
            if (root.renderMode == RenderMode.ScreenSpaceOverlay) return null;
            return root.worldCamera != null ? root.worldCamera : Camera.main;
        }

        private static Vector2 WorldToScreen(Vector3 worldPos, Camera cam)
        {
            if (cam == null) return new Vector2(worldPos.x, worldPos.y);
            return RectTransformUtility.WorldToScreenPoint(cam, worldPos);
        }

        private static Rect IntersectRects(Rect a, Rect b)
        {
            float xMin = Mathf.Max(a.xMin, b.xMin);
            float xMax = Mathf.Min(a.xMax, b.xMax);
            float yMin = Mathf.Max(a.yMin, b.yMin);
            float yMax = Mathf.Min(a.yMax, b.yMax);
            if (xMax <= xMin || yMax <= yMin) return new Rect(0f, 0f, 0f, 0f);
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static bool IntersectsBy(Rect a, Rect b, float minPx)
        {
            Rect inter = IntersectRects(a, b);
            return inter.width >= minPx && inter.height >= minPx;
        }

        private static bool IsSelfOrRelated(Transform a, Transform b)
        {
            return a == b || a.IsChildOf(b) || b.IsChildOf(a);
        }

        private static bool IsOpaqueWhite(Color c)
        {
            return c.r > 0.996f && c.g > 0.996f && c.b > 0.996f && c.a > 0.98f;
        }

        private static bool NameContainsAny(string name, string[] keywords)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string low = name.ToLowerInvariant();
            for (int i = 0; i < keywords.Length; i++)
            {
                if (low.Contains(keywords[i])) return true;
            }
            return false;
        }

        private static string StripWhitespace(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (!char.IsWhiteSpace(c) && !char.IsControl(c)) sb.Append(c);
            }
            return sb.ToString();
        }

        private static string TruncatePreview(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string clean = s.Replace("\n", "↵").Replace("\r", "");
            return clean.Length <= maxLen ? clean : clean.Substring(0, maxLen) + "…";
        }

        public static string GetHierarchyPath(Transform t, Transform stopAt = null)
        {
            if (t == null) return "";
            var parts = new List<string>(8);
            Transform cur = t;
            while (cur != null && cur != stopAt)
            {
                parts.Add(cur.name);
                cur = cur.parent;
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        // ══════════════════════ L2 审美、遮挡、对比与构图平衡检测 ══════════════════════

        private static void CheckOrphanLineWrap(
            ScreenAuditResult result,
            Text txt,
            string path,
            string raw,
            string plain,
            Rect renderedRect)
        {
            if (string.IsNullOrEmpty(plain)) return;
            string trimmed = plain.Trim();
            if (trimmed.Length < 3) return;

            var gen = txt.cachedTextGenerator;
            if (gen == null || gen.lineCount < 2 || gen.lines == null || gen.lines.Count < 2) return;

            string src = txt.text ?? "";
            const string trailingPunct = "！!。，,？?：:；;、）】》』”’";

            // v2.4：即使文本含显式 \n，也逐段核验自动折行尾行是否只剩单个孤字（如「命中眩晕妖魔 2.0\n秒」）或孤儿标点！
            if (raw.IndexOf('\n') >= 0)
            {
                for (int li = 1; li < gen.lines.Count; li++)
                {
                    int curStart = gen.lines[li].startCharIdx;
                    int prevStart = gen.lines[li - 1].startCharIdx;
                    if (curStart <= prevStart || curStart >= src.Length) continue;
                    // 若前一行末尾有显式 \n，说明这一行是新段落而非自动折行，跳过
                    bool isAutoWrap = true;
                    for (int k = curStart - 1; k >= prevStart; k--)
                    {
                        if (src[k] == '\n') { isAutoWrap = false; break; }
                        if (!char.IsWhiteSpace(src[k])) break;
                    }
                    if (!isAutoWrap) continue;

                    int nextStart = (li + 1 < gen.lines.Count) ? gen.lines[li + 1].startCharIdx : src.Length;
                    // 仅检查该自动折行段落的最后一行（下一行是新段或全文结束）
                    bool isEndOfPara = (li == gen.lines.Count - 1) || (nextStart > curStart && nextStart - 1 < src.Length && src[nextStart - 1] == '\n');
                    if (!isEndOfPara) continue;

                    string segPlain = RichTagRegex.Replace(src.Substring(curStart, Mathf.Clamp(nextStart - curStart, 0, src.Length - curStart)), "").Trim();
                    if (segPlain.Length == 1)
                    {
                        AddIssue(
                            result, "P1", "ORPHAN_LINE_WRAP",
                            $"多行框内发生单字孤儿换行（尾行孤字 '{segPlain}'，原文 \"{TruncatePreview(trimmed, 24)}\"）",
                            path,
                            NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                            detail: "建议精简该行文案或加宽文本框，杜绝单个字/标点孤零零掉到下一行",
                            category: "aesthetic");
                        return;
                    }
                }
                return;
            }

            int lastStart = gen.lines[gen.lines.Count - 1].startCharIdx;
            int trailingChars = 0;
            char lastNonWs = '\0';
            for (int i = lastStart; i < src.Length; i++)
            {
                if (!char.IsWhiteSpace(src[i]) && !char.IsControl(src[i]))
                {
                    trailingChars++;
                    lastNonWs = src[i];
                }
            }

            // 情形 A：任意无显式换行的段落尾行仅剩单个孤儿标点（如「破甲连斩…敌手\n！」）
            if (trailingChars == 1 && lastNonWs != '\0' && trailingPunct.IndexOf(lastNonWs) >= 0)
            {
                AddIssue(
                    result, "P1", "ORPHAN_LINE_WRAP",
                    $"段落尾行出现孤儿标点 '{lastNonWs}'（\"{TruncatePreview(trimmed, 18)}\" 被折成 {gen.lineCount} 行）",
                    path,
                    NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                    detail: "建议微调文案字数、字号或容器宽，避免单个标点掉到下一行破坏阅读美感",
                    category: "aesthetic");
                return;
            }

            if (trimmed.Length > 10) return;

            // 情形 B：单行意图短标签/昵称/按钮/顶栏（跳过窄方格/多行说明框）
            string lowPath = (path ?? "").ToLowerInvariant();
            bool isCompactLabel =
                lowPath.Contains("name") || lowPath.Contains("nick") || lowPath.Contains("title") ||
                lowPath.Contains("pill") || lowPath.Contains("btn") || lowPath.Contains("tab") ||
                lowPath.Contains("header") || lowPath.Contains("topbar") || lowPath.Contains("plaque") ||
                txt.rectTransform.rect.height <= txt.fontSize * 2.35f;
            if (!isCompactLabel) return;

            if (trailingChars >= 1 && trailingChars <= 2)
            {
                AddIssue(
                    result, "P1", "ORPHAN_LINE_WRAP",
                    $"短标签发生孤儿换行（\"{TruncatePreview(trimmed, 16)}\" 被拆成 {gen.lineCount} 行，尾行仅 {trailingChars} 字）",
                    path,
                    NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                    detail: "建议适当加宽文本容器、微调字号或单行省略，避免出现孤零零的单字换行",
                    category: "aesthetic");
            }
        }

        private static void CheckVerboseAiCopy(
            ScreenAuditResult result,
            string path,
            string plain,
            Rect renderedRect,
            Transform framedParent,
            RectTransform phoneRoot,
            float designToScreen,
            bool inScroll)
        {
            if (string.IsNullOrWhiteSpace(plain)) return;
            // 豁免合规健康忠告、著作权/版号资质与故意查看的日志/说明详情区
            if (plain.Contains("抵制不良游戏") || plain.Contains("著作权人") || plain.Contains("健康游戏忠告")) return;
            string lowPath = (path ?? "").ToLowerInvariant();
            if (lowPath.Contains("chronicle") || lowPath.Contains("detailcard") || lowPath.Contains("settings")) return;

            string lowPlain = plain.ToLowerInvariant();
            for (int i = 0; i < AiSlopCopyTokens.Length; i++)
            {
                if (lowPlain.Contains(AiSlopCopyTokens[i]))
                {
                    AddIssue(
                        result, "P1", "VERBOSE_AI_COPY",
                        $"检测到 AI 说教或研发术语泄露 '{AiSlopCopyTokens[i]}'（\"{TruncatePreview(plain, 30)}\"）",
                        path,
                        NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                        detail: "遵循去 AI 说教与图形化优先规范：用游戏世界观短句、图标与数值对比替代保姆说明与研发自夸词",
                        category: "experience");
                    return;
                }
            }

            // 禁止纯文字罗列奖励清单（含 ScrollRect 列表内，例如「奖励：经验×1000 · 灵宠币×1500」），必须改用图形化货币/道具图标胶囊
            if ((plain.Contains("奖励：") || plain.Contains("奖励:")) &&
                (plain.IndexOf('×') >= 0 || plain.IndexOf('x') >= 0 || plain.IndexOf('+') >= 0))
            {
                AddIssue(
                    result, "P1", "TEXT_ONLY_REWARD_COPY",
                    $"检测到纯文字奖励清单（\"{TruncatePreview(plain, 34)}\"），违反图形化优先规范",
                    path,
                    NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                    detail: "禁止在任务/目标/宝箱列表里用纯文字拼写「奖励：xxx×N」，必须改用货币/道具图标 + 紧凑数值胶囊（如 [Icon] ×1,000）",
                    category: "experience");
                return;
            }

            // 非滚动横幅/按钮/短条里塞入超过 44 字的纯文字长句（排除含 | 分隔的资源/属性汇总条）
            if (!inScroll && framedParent != null && plain.IndexOf('|') < 0 && plain.IndexOf('\n') < 0)
            {
                Rect pr = GetScreenRect((RectTransform)framedParent);
                float pDesignH = pr.height / Mathf.Max(0.001f, designToScreen);
                if (pDesignH <= 110f && plain.Trim().Length > 44)
                {
                    AddIssue(
                        result, "P1", "VERBOSE_AI_COPY",
                        $"单行横条/按钮内文案过长（{plain.Trim().Length} 字 > 44 字，像 AI 说明书）",
                        path,
                        NormalizedRect.FromScreenRect(renderedRect, Screen.width, Screen.height),
                        otherNodePath: GetHierarchyPath(framedParent, phoneRoot),
                        hasOtherBox: true,
                        otherBox: NormalizedRect.FromScreenRect(pr, Screen.width, Screen.height),
                        detail: $"原文: \"{TruncatePreview(plain, 38)}\"（请压缩至 14~24 字重点短句或改为图标+数字直观表达）",
                        category: "experience");
                }
            }
        }

        private static bool LooksLikeDebugUiText(string plain, string path)
        {
            string lowText = (plain ?? "").ToLowerInvariant().Trim();
            string lowPath = (path ?? "").ToLowerInvariant();
            for (int i = 0; i < DebugUiExactTokens.Length; i++)
            {
                if (lowText.Contains(DebugUiExactTokens[i])) return true;
            }
            if (lowText == "gm" || lowText.StartsWith("gm ") || lowText.StartsWith("gm:") || lowText.StartsWith("gm·"))
            {
                return true;
            }
            if (lowPath.Contains("gmskip") || lowPath.Contains("gmbtn") || lowPath.Contains("debugbtn"))
            {
                return true;
            }
            return false;
        }

        private static Rect GetAspectFittedScreenRect(Image img, Rect rect)
        {
            if (img == null || img.sprite == null || !img.preserveAspect) return rect;
            float sw = img.sprite.rect.width;
            float sh = img.sprite.rect.height;
            if (sw <= 1f || sh <= 1f || rect.width <= 1f || rect.height <= 1f) return rect;

            float spriteAspect = sw / sh;
            float boxAspect = rect.width / rect.height;
            float w = rect.width;
            float h = rect.height;
            if (spriteAspect > boxAspect)
            {
                h = w / spriteAspect;
            }
            else
            {
                w = h * spriteAspect;
            }
            float dx = (rect.width - w) * 0.5f;
            float dy = (rect.height - h) * 0.5f;
            return new Rect(rect.xMin + dx, rect.yMin + dy, w, h);
        }

        private static void CheckFocalArtOcclusion(
            ScreenAuditResult result,
            List<AuditedImageEntry> images,
            Rect phoneRect,
            float phoneArea,
            float designToScreen)
        {
            for (int i = 0; i < images.Count; i++)
            {
                var focal = images[i];
                if (focal.IsFullCoverBg || focal.InScrollRect || focal.Image.sprite == null) continue;
                if (focal.EffectiveAlpha < 0.5f) continue;

                float fDesignH = focal.AspectRect.height / designToScreen;
                float fDesignW = focal.AspectRect.width / designToScreen;
                if (fDesignH < 120f || fDesignW < 80f) continue;
                if (!NameContainsAny(focal.Image.name, FocalArtNameKeywords)) continue;
                if (NameContainsAny(focal.Image.name, BackgroundNameKeywords)) continue;

                // 内缩 6% 容忍立绘外圈透明留边，只对真正的核心画面区域判遮挡
                float padX = focal.AspectRect.width * 0.06f;
                float padY = focal.AspectRect.height * 0.06f;
                Rect coreRect = Rect.MinMaxRect(
                    focal.AspectRect.xMin + padX,
                    focal.AspectRect.yMin + padY,
                    focal.AspectRect.xMax - padX,
                    focal.AspectRect.yMax - padY);
                float coreArea = Mathf.Max(1f, coreRect.width * coreRect.height);

                for (int j = 0; j < images.Count; j++)
                {
                    if (i == j) continue;
                    var occ = images[j];
                    if (occ.DrawOrder <= focal.DrawOrder) continue; // 只检绘在焦点立绘之上的前景 HUD
                    if (occ.IsFullCoverBg || occ.InScrollRect || occ.EffectiveAlpha < 0.45f) continue;
                    if (IsSelfOrRelated(focal.Image.transform, occ.Image.transform)) continue;
                    string occLeaf = (occ.Image.name ?? "").ToLowerInvariant();
                    // 跳过背景/渐变/光晕/空心外描边环（如 WarmStage/InnerRim），但保留 EnemyNameBg / NameBg 等实底名匾！
                    bool isPureBgDecor =
                        occLeaf == "bg" || occLeaf.Contains("background") || occLeaf.Contains("backdrop") ||
                        occLeaf.Contains("scrim") || occLeaf.Contains("dim") || occLeaf.Contains("cover") ||
                        occLeaf.Contains("glow") || occLeaf.Contains("halo") || occLeaf.Contains("wash") ||
                        occLeaf.Contains("gradient") || occLeaf.Contains("shadow") ||
                        occLeaf.Contains("rim") || occLeaf == "border" || occLeaf == "outline";
                    if (isPureBgDecor) continue;
                    if (occ.VisibleRect.width * occ.VisibleRect.height >= phoneArea * 0.35f) continue;

                    // 排除另一只宠物/怪物立绘本身（例如编队五台座相邻立绘透明边缘相接）
                    if (NameContainsAny(occ.Image.name, FocalArtNameKeywords)) continue;
                    string occLowPath = (occ.Path ?? "").ToLowerInvariant();
                    if (occLowPath.Contains("pedestal") || occLowPath.Contains("arrow") || occLowPath.Contains("hit")) continue;
                    if (!NameContainsAny(occ.Image.name, HudOccluderNameKeywords) && !NameContainsAny(occ.Path, HudOccluderNameKeywords))
                    {
                        continue;
                    }
                    // 跳过复合血条内部重叠子层（只用 Wrap/Frame/Track 代表该血条，避免同一条血条报 4 次）
                    if (occLeaf == "whitelag" || occLeaf == "mainfill" || occLeaf == "topsheen" || occLeaf == "track") continue;

                    Rect inter = IntersectRects(coreRect, occ.VisibleRect);
                    float interWDesign = inter.width / designToScreen;
                    float interHDesign = inter.height / designToScreen;
                    if (interWDesign < 16f || interHDesign < 10f) continue;

                    float ratioOfFocal = (inter.width * inter.height) / coreArea;
                    float ratioOfOcc = (inter.width * inter.height) / Mathf.Max(1f, occ.VisibleRect.width * occ.VisibleRect.height);
                    if (ratioOfFocal < 0.03f && ratioOfOcc < 0.25f) continue;

                    bool isHeavyBattleHud =
                        occLowPath.Contains("enemyhp") || occLowPath.Contains("enemyname") ||
                        occLowPath.Contains("hpwrap") || occLowPath.Contains("herohp");
                    string sev = (isHeavyBattleHud || ratioOfFocal >= 0.12f || interHDesign >= 32f) ? "P0" : "P1";

                    AddIssue(
                        result, sev, "FOCAL_ART_OCCLUDED",
                        $"核心主视觉 '{focal.Image.name}' 被前景 UI '{occ.Image.name}' 遮挡（切入 {interWDesign:0}×{interHDesign:0}px，占主体 {ratioOfFocal * 100f:0.0}%）",
                        focal.Path,
                        NormalizedRect.FromScreenRect(coreRect, Screen.width, Screen.height),
                        otherNodePath: occ.Path,
                        hasOtherBox: true,
                        otherBox: NormalizedRect.FromScreenRect(occ.VisibleRect, Screen.width, Screen.height),
                        detail: "怪物/角色/主角核心立绘应与血条、名匾、飘带等 HUD 保持清晰分离，严禁压脸或切身");
                }
            }
        }

        private static void CheckDecorArtCollisions(
            ScreenAuditResult result,
            List<AuditedButtonEntry> buttons,
            List<AuditedImageEntry> images,
            float phoneArea,
            float designToScreen)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                var btn = buttons[i];
                if (btn.InScrollRect) continue;
                float bw = btn.VisibleRect.width / designToScreen;
                float bh = btn.VisibleRect.height / designToScreen;
                if (bw > 240f || bh > 140f) continue; // 只聚焦关闭钮/返回钮/图标胶囊等紧凑按钮

                string btnLow = (btn.Button.name ?? "").ToLowerInvariant();
                bool isPriorityCornerBtn = btnLow.Contains("close") || btnLow.Contains("back") || bw <= 120f;
                if (!isPriorityCornerBtn) continue;

                for (int j = 0; j < images.Count; j++)
                {
                    var img = images[j];
                    if (img.IsFullCoverBg || img.InScrollRect || img.EffectiveAlpha < 0.50f) continue;
                    if (IsSelfOrRelated(btn.Button.transform, img.Image.transform)) continue;
                    if (img.VisibleRect.width * img.VisibleRect.height >= phoneArea * 0.45f) continue;
                    if (!NameContainsAny(img.Image.name, DecorPlaqueNameKeywords)) continue;
                    // 仅对真实美术贴图装饰件检测（避免误把普通矩形容器误判为雕花牌匾）
                    if (img.Image.sprite == null || img.Image.sprite.texture == null ||
                        img.Image.sprite.texture.hideFlags == HideFlags.HideAndDontSave) continue;

                    Rect inter = IntersectRects(btn.VisibleRect, img.VisibleRect);
                    float iw = inter.width / designToScreen;
                    float ih = inter.height / designToScreen;
                    if (iw < 10f || ih < 10f) continue;

                    float minArea = Mathf.Min(
                        btn.VisibleRect.width * btn.VisibleRect.height,
                        img.VisibleRect.width * img.VisibleRect.height);
                    float ratio = (inter.width * inter.height) / Mathf.Max(1f, minArea);
                    if (ratio < 0.10f) continue;

                    AddIssue(
                        result, "P1", "DECOR_ART_COLLISION",
                        $"交互按钮 '{btn.Button.name}' 与装饰牌匾 '{img.Image.name}' 发生碰撞重叠（{iw:0}×{ih:0}px，{ratio * 100f:0}%）",
                        btn.Path,
                        NormalizedRect.FromScreenRect(btn.VisibleRect, Screen.width, Screen.height),
                        otherNodePath: img.Path,
                        hasOtherBox: true,
                        otherBox: NormalizedRect.FromScreenRect(img.VisibleRect, Screen.width, Screen.height),
                        detail: "弹窗关闭 × 与标题金云牌匾等装饰件之间应留出清晰间距，避免视觉打架");
                }
            }
        }

        private static void CheckSiblingElementCollisions(
            ScreenAuditResult result,
            List<AuditedTextEntry> texts,
            List<AuditedImageEntry> images,
            float designToScreen)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                var txt = texts[i];
                Transform parent = txt.Text.transform.parent;
                if (parent == null) continue;
                float tArea = Mathf.Max(1f, txt.VisibleRect.width * txt.VisibleRect.height);

                for (int j = 0; j < images.Count; j++)
                {
                    var img = images[j];
                    if (img.Image.transform.parent != parent) continue;
                    if (img.EffectiveAlpha < 0.40f) continue;
                    if (IsSelfOrRelated(txt.Text.transform, img.Image.transform)) continue;

                    string imgLow = (img.Image.name ?? "").ToLowerInvariant();
                    if (!NameContainsAny(imgLow, SiblingWidgetNameKeywords)) continue;
                    // 跳过本身作为整行/整卡底板或文字背景的大图片（面积远大于文字且完全包住文字）
                    if (imgLow == "bg" || imgLow == "slotbg" || imgLow == "frame" || imgLow == "panel" ||
                        imgLow == "card" || imgLow == "tile" || imgLow == "dim" || imgLow == "hit" ||
                        imgLow.Contains("namebg") || imgLow.Contains("pillbg")) continue;

                    Rect inter = IntersectRects(txt.VisibleRect, img.VisibleRect);
                    float iw = inter.width / designToScreen;
                    float ih = inter.height / designToScreen;
                    if (iw < 4f || ih < 4f) continue;

                    float iArea = Mathf.Max(1f, img.VisibleRect.width * img.VisibleRect.height);
                    // 若图片完全包裹住文字且宽高都明显大于文字，视为文字的底托而非碰撞
                    bool enclosesText =
                        img.VisibleRect.xMin <= txt.VisibleRect.xMin + 2f &&
                        img.VisibleRect.xMax >= txt.VisibleRect.xMax - 2f &&
                        img.VisibleRect.yMin <= txt.VisibleRect.yMin + 2f &&
                        img.VisibleRect.yMax >= txt.VisibleRect.yMax - 2f &&
                        iArea > tArea * 1.35f;
                    if (enclosesText) continue;

                    float ratio = (inter.width * inter.height) / Mathf.Min(tArea, iArea);
                    if (ratio < 0.12f) continue;

                    AddIssue(
                        result, "P1", "SIBLING_ELEMENT_COLLISION",
                        $"卡片内文字 \"{TruncatePreview(txt.PlainText, 12)}\" 与兄弟组件 '{img.Image.name}' 发生碰撞（{iw:0}×{ih:0}px）",
                        txt.Path,
                        NormalizedRect.FromScreenRect(txt.VisibleRect, Screen.width, Screen.height),
                        otherNodePath: img.Path,
                        hasOtherBox: true,
                        otherBox: NormalizedRect.FromScreenRect(img.VisibleRect, Screen.width, Screen.height),
                        detail: "同卡片内标签文字与进度条/锁图标/角标应分区排布，杜绝重叠遮挡");
                }
            }
        }

        private static readonly string[] CrossContainerForegroundKeywords =
        {
            "box", "check", "toggle", "icon", "dot", "arrow", "lock", "padlock", "crest", "orb", "swords", "hourglass", "thumb", "wavetrack", "bossdot", "badge"
        };

        private static readonly string[] BackdropOnlyKeywords =
        {
            "bg", "background", "backdrop", "panel", "card", "frame", "ribbon", "streak", "fill", "strip", "band", "socket", "tray", "header", "scrim", "dim", "glow", "halo", "shadow", "mask", "rim", "border", "line", "sep", "divider", "rays", "shine", "gloss", "aura", "paper", "parchment"
        };

        private static void CheckCrossContainerTextCollisions(
            ScreenAuditResult result,
            List<AuditedTextEntry> texts,
            List<AuditedImageEntry> images,
            RectTransform phoneRoot,
            float designToScreen)
        {
            for (int i = 0; i < texts.Count; i++)
            {
                var txt = texts[i];
                if (txt.InScrollRect) continue;
                float tArea = Mathf.Max(1f, txt.VisibleRect.width * txt.VisibleRect.height);
                Transform txtTop = GetTopGroupUnder(txt.Text.transform, phoneRoot);

                for (int j = 0; j < images.Count; j++)
                {
                    var img = images[j];
                    if (img.IsFullCoverBg || img.InScrollRect || img.EffectiveAlpha < 0.40f) continue;
                    if (IsSelfOrRelated(txt.Text.transform, img.Image.transform)) continue;
                    // 同父已由 CheckSiblingElementCollisions 检过，避免重复报
                    if (img.Image.transform.parent == txt.Text.transform.parent) continue;

                    string imgLow = (img.Image.name ?? "").ToLowerInvariant();
                    string imgPathLow = (img.Path ?? "").ToLowerInvariant();
                    if (NameContainsAny(imgLow, BackdropOnlyKeywords)) continue;

                    Transform imgTop = GetTopGroupUnder(img.Image.transform, phoneRoot);
                    bool diffTopGroup = txtTop != null && imgTop != null && txtTop != imgTop;
                    bool isForegroundWidget = NameContainsAny(imgLow, CrossContainerForegroundKeywords) ||
                        imgPathLow.Contains("autosalvrow/box") || imgPathLow.Contains("stagepanel/dot") ||
                        imgPathLow.Contains("stagepanel/wavetrack") || imgPathLow.Contains("stagepanel/bossdot");

                    if (!isForegroundWidget && !diffTopGroup) continue;
                    // 不同顶层组时，只关注明确的前景功能图标/点/条，跳过底板类大图
                    if (diffTopGroup && img.VisibleRect.width * img.VisibleRect.height > (Screen.width * Screen.height * 0.12f)) continue;

                    Rect inter = IntersectRects(txt.VisibleRect, img.VisibleRect);
                    float iw = inter.width / designToScreen;
                    float ih = inter.height / designToScreen;
                    if (iw < 4f || ih < 4f) continue;

                    float iArea = Mathf.Max(1f, img.VisibleRect.width * img.VisibleRect.height);
                    // 若图片位于文字下方且完全包住文字，视为底托而非碰撞
                    bool enclosesText =
                        img.DrawOrder < txt.DrawOrder &&
                        img.VisibleRect.xMin <= txt.VisibleRect.xMin + 2f &&
                        img.VisibleRect.xMax >= txt.VisibleRect.xMax - 2f &&
                        img.VisibleRect.yMin <= txt.VisibleRect.yMin + 2f &&
                        img.VisibleRect.yMax >= txt.VisibleRect.yMax - 2f &&
                        iArea > tArea * 1.25f;
                    if (enclosesText) continue;

                    float ratio = (inter.width * inter.height) / Mathf.Min(tArea, iArea);
                    if (ratio < 0.10f) continue;

                    string sev = (ratio >= 0.25f || (iw >= 8f && ih >= 8f)) ? "P0" : "P1";
                    AddIssue(
                        result, sev, "CROSS_CONTAINER_TEXT_COLLISION",
                        $"文字 \"{TruncatePreview(txt.PlainText, 14)}\" 跨容器撞压前景组件 '{img.Image.name}'（{iw:0}×{ih:0}px，重叠 {ratio * 100f:0}%）",
                        txt.Path,
                        NormalizedRect.FromScreenRect(txt.VisibleRect, Screen.width, Screen.height),
                        otherNodePath: img.Path,
                        hasOtherBox: true,
                        otherBox: NormalizedRect.FromScreenRect(img.VisibleRect, Screen.width, Screen.height),
                        detail: "跨层级文字与复选框/图标/进度点/顶栏组件必须严格分区，严禁遮挡重叠",
                        category: "mechanical");
                }
            }
        }

        private static void CheckTextVerticalCramping(
            ScreenAuditResult result,
            List<AuditedTextEntry> texts,
            float designToScreen)
        {
            float minGapPx = 2.0f * designToScreen;
            for (int i = 0; i < texts.Count; i++)
            {
                var a = texts[i];
                if (a.InScrollRect) continue;
                for (int j = i + 1; j < texts.Count; j++)
                {
                    var b = texts[j];
                    if (b.InScrollRect) continue;
                    if (IsSelfOrRelated(a.Text.transform, b.Text.transform)) continue;
                    // 只在同一卡片/弹窗子树内（祖父以内共享容器），且不与已报重叠的重复
                    Transform lca = FindLowestCommonAncestor(a.Text.transform, b.Text.transform, 3);
                    if (lca == null) continue;
                    string lcaLow = (lca.name ?? "").ToLowerInvariant();
                    if (!(lcaLow.Contains("card") || lcaLow.Contains("parchment") || lcaLow.Contains("modal") || lcaLow.Contains("slot") || lcaLow.Contains("panel") || lcaLow.Contains("row")))
                        continue;

                    // 已有实质重叠的交给 TEXT_OVERLAP 处理
                    Rect inter = IntersectRects(a.VisibleRect, b.VisibleRect);
                    if (inter.width >= 4f * designToScreen && inter.height >= 4f * designToScreen) continue;

                    float xOverlap = Mathf.Min(a.VisibleRect.xMax, b.VisibleRect.xMax) - Mathf.Max(a.VisibleRect.xMin, b.VisibleRect.xMin);
                    float minW = Mathf.Min(a.VisibleRect.width, b.VisibleRect.width);
                    if (minW < 8f || xOverlap < minW * 0.25f) continue;

                    float vGap = Mathf.Max(a.VisibleRect.yMin - b.VisibleRect.yMax, b.VisibleRect.yMin - a.VisibleRect.yMax);
                    if (vGap >= -3.5f * designToScreen && vGap < minGapPx)
                    {
                        // 仅当分属不同子控件（例如词缀区贴死下方勾选行）时报警，避免把故意紧凑的标题/副标题误报
                        if (a.Text.transform.parent == b.Text.transform.parent && vGap > 0.5f * designToScreen) continue;
                        AddIssue(
                            result, "P1", "TEXT_VERTICAL_GAP_CRAMPED",
                            $"上下文字紧贴压线（\"{TruncatePreview(a.PlainText, 12)}\" 与 \"{TruncatePreview(b.PlainText, 12)}\" 间距仅 {vGap / designToScreen:0.0}px）",
                            a.Path,
                            NormalizedRect.FromScreenRect(a.VisibleRect, Screen.width, Screen.height),
                            otherNodePath: b.Path,
                            hasOtherBox: true,
                            otherBox: NormalizedRect.FromScreenRect(b.VisibleRect, Screen.width, Screen.height),
                            detail: "卡片内相邻不同功能区块文字应保留至少 4px 以上清晰垂直呼吸间距",
                            category: "aesthetic");
                    }
                }
            }
        }

        private static Transform GetTopGroupUnder(Transform t, Transform root)
        {
            Transform cur = t;
            while (cur != null && cur.parent != null && cur.parent != root)
                cur = cur.parent;
            return cur;
        }

        private static Transform FindLowestCommonAncestor(Transform a, Transform b, int maxDepth)
        {
            var ancA = new List<Transform>(maxDepth + 1);
            Transform ca = a.parent;
            for (int i = 0; i < maxDepth && ca != null; i++, ca = ca.parent) ancA.Add(ca);
            Transform cb = b.parent;
            for (int j = 0; j < maxDepth && cb != null; j++, cb = cb.parent)
            {
                if (ancA.Contains(cb)) return cb;
            }
            return null;
        }

        public static RigAttachmentSample CaptureRigAttachmentSample(RigAttachmentSpec spec)
        {
            if (spec == null || spec.HostRenderer == null || spec.PartRenderer == null) return null;
            Camera cam = spec.WorldCamera != null ? spec.WorldCamera : Camera.main;
            var hostSr = spec.HostRenderer;
            var partSr = spec.PartRenderer;

            Rect hostRect = ComputeSpriteScreenRect(hostSr, cam);
            Rect partRect = ComputeSpriteScreenRect(partSr, cam);
            Vector2 hostPivot = hostSr.sprite != null && hostSr.sprite.rect.width > 0f && hostSr.sprite.rect.height > 0f
                ? new Vector2(hostSr.sprite.pivot.x / hostSr.sprite.rect.width, hostSr.sprite.pivot.y / hostSr.sprite.rect.height)
                : new Vector2(0.5f, 0.5f);
            Vector2 partPivot = partSr.sprite != null && partSr.sprite.rect.width > 0f && partSr.sprite.rect.height > 0f
                ? new Vector2(partSr.sprite.pivot.x / partSr.sprite.rect.width, partSr.sprite.pivot.y / partSr.sprite.rect.height)
                : new Vector2(0.5f, 0.5f);

            // 计算 part 相对 host 父节点（或 host 自身）的局部变换
            Transform anchor = hostSr.transform.parent != null ? hostSr.transform.parent : hostSr.transform;
            Vector3 relPos = anchor.InverseTransformPoint(partSr.transform.position);
            float relRotZ = Mathf.DeltaAngle(anchor.eulerAngles.z, partSr.transform.eulerAngles.z);

            return new RigAttachmentSample
            {
                name = spec.Name ?? $"{hostSr.name}->{partSr.name}",
                attachmentKind = string.IsNullOrEmpty(spec.AttachmentKind) ? "hat" : spec.AttachmentKind,
                hostSpriteName = hostSr.sprite != null ? hostSr.sprite.name : "",
                partSpriteName = partSr.sprite != null ? partSr.sprite.name : "",
                hostEnabled = hostSr.enabled && hostSr.gameObject.activeInHierarchy && hostSr.sprite != null,
                partEnabled = partSr.enabled && partSr.gameObject.activeInHierarchy && partSr.sprite != null,
                hostBox = NormalizedRect.FromScreenRect(hostRect, Screen.width, Screen.height),
                partBox = NormalizedRect.FromScreenRect(partRect, Screen.width, Screen.height),
                hostScaleX = hostSr.transform.localScale.x,
                hostScaleY = hostSr.transform.localScale.y,
                partScaleX = partSr.transform.localScale.x,
                partScaleY = partSr.transform.localScale.y,
                partLocalPosX = relPos.x,
                partLocalPosY = relPos.y,
                partLocalRotZ = relRotZ,
                hostPivotX = hostPivot.x,
                hostPivotY = hostPivot.y,
                partPivotX = partPivot.x,
                partPivotY = partPivot.y,
                hostPixelsPerUnit = hostSr.sprite != null ? hostSr.sprite.pixelsPerUnit : 256f,
                partPixelsPerUnit = partSr.sprite != null ? partSr.sprite.pixelsPerUnit : 256f,
                maxHorizCenterOffsetRatio = spec.MaxHorizCenterOffsetRatio,
                maxFrontOverhangRatio = spec.MaxFrontOverhangRatio,
                checkNoHairClip = spec.CheckNoHairClip,
                checkNoWhiteArtifact = spec.CheckNoWhiteArtifact,
            };
        }

        private static Rect ComputeSpriteScreenRect(SpriteRenderer sr, Camera cam)
        {
            if (sr == null || sr.sprite == null || cam == null) return new Rect(0f, 0f, 0f, 0f);
            Bounds lb = sr.sprite.bounds;
            Vector3 min = lb.min;
            Vector3 max = lb.max;
            Vector3[] localCorners =
            {
                new Vector3(min.x, min.y, 0f),
                new Vector3(min.x, max.y, 0f),
                new Vector3(max.x, max.y, 0f),
                new Vector3(max.x, min.y, 0f),
            };
            float sxMin = float.MaxValue, syMin = float.MaxValue;
            float sxMax = float.MinValue, syMax = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 wp = sr.transform.TransformPoint(localCorners[i]);
                Vector3 sp = cam.WorldToScreenPoint(wp);
                if (sp.x < sxMin) sxMin = sp.x;
                if (sp.x > sxMax) sxMax = sp.x;
                if (sp.y < syMin) syMin = sp.y;
                if (sp.y > syMax) syMax = sp.y;
            }
            if (sxMax <= sxMin || syMax <= syMin) return new Rect(0f, 0f, 0f, 0f);
            return Rect.MinMaxRect(sxMin, syMin, sxMax, syMax);
        }

        private static void CheckTallScreenDeadSpaceImbalance(
            ScreenAuditResult result,
            List<AuditedImageEntry> images,
            Rect phoneRect,
            float designToScreen)
        {
            for (int i = 0; i < images.Count; i++)
            {
                var focal = images[i];
                if (focal.IsFullCoverBg || focal.InScrollRect || focal.Image.sprite == null) continue;
                string lowName = (focal.Image.name ?? "").ToLowerInvariant();
                if (lowName != "pagoda" && lowName != "gate") continue;

                // 寻找该居中主视觉正下方的最高一个宽幅 HUD 节点
                float highestLowerTop = phoneRect.yMin;
                bool foundLower = false;
                for (int j = 0; j < images.Count; j++)
                {
                    if (i == j) continue;
                    var other = images[j];
                    if (other.IsFullCoverBg || other.InScrollRect || other.EffectiveAlpha < 0.35f) continue;
                    if (other.VisibleRect.width < phoneRect.width * 0.25f) continue;
                    if (other.VisibleRect.yMax <= focal.AspectRect.yMin + 4f * designToScreen)
                    {
                        if (other.VisibleRect.yMax > highestLowerTop)
                        {
                            highestLowerTop = other.VisibleRect.yMax;
                            foundLower = true;
                        }
                    }
                }

                if (!foundLower) continue;
                float gapPx = focal.AspectRect.yMin - highestLowerTop;
                float gapRatio = gapPx / Mathf.Max(1f, phoneRect.height);
                if (gapRatio > 0.18f)
                {
                    Rect voidRect = Rect.MinMaxRect(
                        phoneRect.xMin + phoneRect.width * 0.1f,
                        highestLowerTop,
                        phoneRect.xMax - phoneRect.width * 0.1f,
                        focal.AspectRect.yMin);
                    AddIssue(
                        result, "P1", "DEAD_SPACE_IMBALANCE",
                        $"全面屏下主视觉 '{focal.Image.name}' 与下方 HUD 出现 {gapPx / designToScreen:0}px（占屏高 {gapRatio * 100f:0}%）异常留白断层",
                        focal.Path,
                        NormalizedRect.FromScreenRect(voidRect, Screen.width, Screen.height),
                        detail: "请使用 PhoneRoot 实际高度动态居中/放大主视觉，禁止硬编码 9:16 DesignH");
                }
            }
        }

        private static void CheckButtonVisibleIconErgonomics(
            ScreenAuditResult result,
            Button btn,
            string path,
            Rect btnScreen,
            float designToScreen,
            float widthScale,
            UiAuditConfig config)
        {
            var hostImg = btn.GetComponent<Image>();
            bool hostTransparent = hostImg == null || hostImg.color.a < 0.08f;
            if (!hostTransparent) return;

            // 仅对含可见实图图标的透明底按钮核验真实等比渲染尺寸（跳过纯线条 CloseBtn 叉号与纯文字按钮）
            var childImgs = btn.GetComponentsInChildren<Image>(false);
            Rect unionVis = default;
            bool hasRealSprite = false;
            for (int i = 0; i < childImgs.Length; i++)
            {
                var ci = childImgs[i];
                if (ci == null || ci == hostImg || !IsGraphicVisible(ci)) continue;
                if (ci.sprite == null || ci.sprite.texture == null) continue;
                if (ci.sprite.texture.width < 32 || ci.sprite.texture.height < 32) continue;
                Rect r = GetAspectFittedScreenRect(ci, GetScreenRect(ci.rectTransform));
                if (r.width < 2f || r.height < 2f) continue;
                unionVis = hasRealSprite
                    ? Rect.MinMaxRect(Mathf.Min(unionVis.xMin, r.xMin), Mathf.Min(unionVis.yMin, r.yMin),
                                      Mathf.Max(unionVis.xMax, r.xMax), Mathf.Max(unionVis.yMax, r.yMax))
                    : r;
                hasRealSprite = true;
            }
            if (!hasRealSprite) return;

            float visW = unionVis.width / designToScreen;
            float visH = unionVis.height / designToScreen;
            float minVis = Mathf.Min(visW, visH);
            string low = (btn.name ?? "").ToLowerInvariant();
            bool isPrimaryNav = low.Contains("back") || low.Contains("exit") || low.Contains("return") || low.Contains("prev") || low.Contains("next");
            float minFloor = (isPrimaryNav ? config.MinPrimaryButtonVisualDesignPx : 36f) * widthScale;
            if (minVis < minFloor - 0.5f)
            {
                string sev = (isPrimaryNav && minVis < 36f * widthScale) ? "P0" : "P1";
                AddIssue(
                    result, sev, "BUTTON_VISUAL_TOO_SMALL",
                    $"按钮可见图标过小（等比实绘仅 {visW:0}×{visH:0} < {minFloor:0}px，真机难以看清与点中）",
                    path,
                    NormalizedRect.FromScreenRect(unionVis, Screen.width, Screen.height),
                    detail: "禁止将高瘦垂穗贴图以 preserveAspect 塞进小方格；主退出/返回图标 1080p 可见尺寸应 >= 56-88px",
                    category: "aesthetic");
            }
        }

        private static void CheckCombatStatusBarThickness(
            ScreenAuditResult result,
            Transform scopeRoot,
            RectTransform phoneRoot,
            List<AuditedTextEntry> auditedTexts,
            float designToScreen,
            float widthScale,
            UiAuditConfig config)
        {
            var allRts = scopeRoot.GetComponentsInChildren<RectTransform>(false);
            float minOuter = config.MinCombatHpBarOuterHeightDesignPx * widthScale;
            float minTrack = config.MinCombatHpBarTrackHeightDesignPx * widthScale;

            for (int i = 0; i < allRts.Length; i++)
            {
                var rt = allRts[i];
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                string low = (rt.name ?? "").ToLowerInvariant();
                if (!low.EndsWith("hpwrap") && !low.EndsWith("hpbar")) continue;

                Rect barScreen = GetScreenRect(rt);
                float dw = barScreen.width / designToScreen;
                float dh = barScreen.height / designToScreen;
                if (dw < 260f * widthScale || dh < 4f) continue;

                string path = GetHierarchyPath(rt, phoneRoot);
                float trackH = 0f;
                var trackTr = rt.Find("Track") as RectTransform;
                if (trackTr != null && trackTr.gameObject.activeInHierarchy)
                {
                    trackH = GetScreenRect(trackTr).height / designToScreen;
                }

                float maxEmbeddedTextH = 0f;
                for (int ti = 0; ti < auditedTexts.Count; ti++)
                {
                    var te = auditedTexts[ti];
                    if (barScreen.Contains(te.RenderedRect.center))
                    {
                        float th = te.RenderedRect.height / designToScreen;
                        if (th > maxEmbeddedTextH) maxEmbeddedTextH = th;
                    }
                }

                if (dh < minOuter - 0.5f || (trackH > 0f && trackH < minTrack - 0.5f))
                {
                    AddIssue(
                        result, "P1", "THIN_STATUS_BAR",
                        $"战斗血条 '{rt.name}' 过于狭细（外高 {dh:0}px / 内槽 {trackH:0}px，应 >= {minOuter:0}/{minTrack:0}px）",
                        path,
                        NormalizedRect.FromScreenRect(barScreen, Screen.width, Screen.height),
                        detail: "核心战斗血条须保证充足厚度与数值上下呼吸留白，避免血量数字贴边溢框",
                        category: "aesthetic");
                }
                else if (trackH > 0f && maxEmbeddedTextH > trackH * 0.86f)
                {
                    AddIssue(
                        result, "P1", "THIN_STATUS_BAR",
                        $"战斗血条 '{rt.name}' 内嵌数字占满槽高（字高 {maxEmbeddedTextH:0}px / 槽高 {trackH:0}px = {maxEmbeddedTextH / trackH * 100f:0}%）",
                        path,
                        NormalizedRect.FromScreenRect(barScreen, Screen.width, Screen.height),
                        detail: "请加厚血条内槽或微调字号，使数字与槽边保留充足上下呼吸间距（字高 <= 85% 槽高）",
                        category: "aesthetic");
                }
            }
        }

        private static bool HasEnabledOutlineOrShadow(Text txt)
        {
            var effects = txt.GetComponents<Shadow>();
            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i] != null && effects[i].enabled) return true;
            }
            return false;
        }

        private static bool HasButtonPressFeedback(Button btn)
        {
            if (btn.transition != Selectable.Transition.None) return true;
            var comps = btn.GetComponents<MonoBehaviour>();
            for (int i = 0; i < comps.Length; i++)
            {
                var c = comps[i];
                if (c == null || !c.enabled) continue;
                if (NameContainsAny(c.GetType().Name, FeedbackScriptKeywords)) return true;
            }
            if (btn.transform.parent != null)
            {
                var pComps = btn.transform.parent.GetComponents<MonoBehaviour>();
                for (int i = 0; i < pComps.Length; i++)
                {
                    var c = pComps[i];
                    if (c == null || !c.enabled) continue;
                    if (NameContainsAny(c.GetType().Name, FeedbackScriptKeywords)) return true;
                }
            }
            return false;
        }

        private static bool IsLikelyRedDot(Image img, float dw, float dh)
        {
            if (dw > 36f || dh > 36f || dw < 6f || dh < 6f) return false;
            string low = (img.name ?? "").ToLowerInvariant();
            if (low.Contains("wave") || low.Contains("boss") || low.Contains("step") || low.Contains("page") || low.Contains("prog"))
                return false;
            bool explicitRedName = low.Contains("reddot") || low.Contains("notify") || low.Contains("alert");
            bool colorRed = img.color.r > 0.78f && img.color.g < 0.32f && img.color.b < 0.32f && img.color.a > 0.7f;
            if (explicitRedName) return colorRed || img.sprite != null;
            return low.Contains("dot") && colorRed;
        }

        private static void AddIssue(
            ScreenAuditResult result,
            string severity,
            string code,
            string message,
            string nodePath,
            NormalizedRect box,
            string otherNodePath = "",
            bool hasOtherBox = false,
            NormalizedRect otherBox = default,
            string detail = "",
            string category = "mechanical")
        {
            int idx = result.issues.Count + 1;
            result.issues.Add(new AuditIssue
            {
                id = $"{result.screenId}#{idx}",
                severity = severity,
                code = code,
                category = string.IsNullOrEmpty(category) ? "mechanical" : category,
                screenId = result.screenId,
                message = message,
                nodePath = nodePath,
                otherNodePath = otherNodePath ?? "",
                detail = detail ?? "",
                box = box,
                hasOtherBox = hasOtherBox,
                otherBox = otherBox,
            });

            if (severity == "P0") result.p0Count++;
            else if (severity == "P1") result.p1Count++;
            else result.p2Count++;
        }
    }
}
