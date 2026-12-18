using System;
using System.Collections;
using PetTower.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 全局视觉主题 Token（2026 新国风「青玉鎏金 × 宣白玉瓷」双模态色板）：
    /// - 功能外壳/HUD/底栏/牌匾：深墨青玉 (#11222A / #162C34) + 哑光香槟金 (#D9B66B) + 碧玉点缀 (#3EC9A7)
    /// - 阅读型弹窗/详情/列表：温润宣白玉瓷 (#F7F5EE / #ECE8DC) + 淡金墨青细框 + 墨青正文 (#1B2A30, CR ≥ 12)
    /// </summary>
    public static class UiTheme
    {
        public static readonly Color BgFallback = Hex(0x102026);
        public static readonly Color Parchment = Hex(0xECE8DC);
        public static readonly Color PanelBg = Hex(0xEFECE2);
        public static readonly Color PanelBgAlt = Hex(0xE3DEC9);
        public static readonly Color PanelBorder = Hex(0xC5B38B);
        public static readonly Color PanelBorderSoft = Hex(0xD2C6AA);
        public static readonly Color RankPanelBg = Hex(0xECE8DC);
        public static readonly Color RankPanelBorder = Hex(0xC5B38B);
        public static readonly Color RankRowBg = Hex(0xF3F0E6);
        public static readonly Color RankRowSelfBg = Hex(0xE5DBBE);

        public static readonly Color ObsidianBg = Hex(0x11222A);
        public static readonly Color ObsidianCard = Hex(0x162C34);
        public static readonly Color ChampagneGold = Hex(0xD9B66B);
        public static readonly Color JadeAccent = Hex(0x3EC9A7);
        public static readonly Color PlaqueGoldText = Hex(0xF8E8BE);

        public static readonly Color TextMain = Hex(0x1B2A30);
        public static readonly Color TextSub = Hex(0x52676C);
        public static readonly Color TextTitle = Hex(0x185A50);
        public static readonly Color TextInverse = Hex(0xF7F5EE);
        public static readonly Color TextPositive = Hex(0x1E7D5A);
        public static readonly Color TextDisabled = Hex(0x7C8A8E);
        public static readonly Color TextSeal = Hex(0xA83A28);
        public static readonly Color BattlePlaqueText = Hex(0x1B2A30);
        public static readonly Color WarmCtaText = Hex(0xFFF9EC);
        public static readonly Color CardNameText = Hex(0x1B2A30);
        public static readonly Color CardNameStroke = Hex(0xF7F5EE);
        public static readonly Color NavText = Hex(0xD6E8E4);
        public static readonly Color NavTextActive = Hex(0xFBEAC0);

        public static readonly Color Gold = Hex(0xD9A243);
        public static readonly Color GoldDeep = Hex(0xB27A22);
        public static readonly Color Success = Hex(0x2B957A);
        public static readonly Color SuccessBorder = Hex(0x186858);
        public static readonly Color Danger = Hex(0xC94C38);
        public static readonly Color DangerBorder = Hex(0x8F2F1E);
        public static readonly Color Recruit = Hex(0x8E64CE);
        public static readonly Color DisabledBg = Hex(0xBAC4C4);
        public static readonly Color TrackBg = Hex(0xD6D2C4);
        public static readonly Color TrackFill = Hex(0x2B957A);
        public static readonly Color DarkOverlay = new Color(0.04f, 0.08f, 0.11f, 0.68f);

        /// <summary>1080×1920 竖屏黄金 5 级护眼大字阶（30px 全局硬底线，仅启动页合规脚标豁免 20px）。</summary>
        public const int FontMin = 30;
        public const int FontBody = 32;
        public const int FontSubBtn = 36;
        public const int FontCta = 42;
        public const int FontTitle = 50;

        private static Font _bodyFont;
        private static Font _mediumFont;
        private static Font _titleFont;

        /// <summary>L3 强调/按钮/核心数值字体：思源柔黑 Bold 免费商用子集（圆润 Q 萌且小字超清，0 缺字）。</summary>
        public static Font BodyFont
        {
            get
            {
                if (_bodyFont == null)
                    _bodyFont = AssetLoader.LoadFont("subpackages/pkg-shop/fonts/NotoSansSC-Bold-Subset.ttf");
                return _bodyFont;
            }
        }

        /// <summary>L3 正文说明字体：思源柔黑 Medium 免费商用子集（护眼柔和圆角，0 缺字）。</summary>
        public static Font MediumFont
        {
            get
            {
                if (_mediumFont == null)
                    _mediumFont = AssetLoader.LoadFont("subpackages/pkg-shop/fonts/NotoSansSC-Med-Subset.ttf");
                return _mediumFont;
            }
        }

        /// <summary>L2 Q萌标题/牌匾/招式/结算字体：站酷快乐体 + 思源柔黑 Heavy 数字无缝合体（免费商用 OFL，0 缺字）。</summary>
        public static Font TitleFont
        {
            get
            {
                if (_titleFont == null)
                    _titleFont = AssetLoader.LoadFont("subpackages/pkg-shop/fonts/QCute-Title-Subset.ttf");
                return _titleFont;
            }
        }

        /// <summary>L4 玩家动态昵称专用字体：微信真机优先 WX.GetWXFont 避免生僻字空白，否则回落 MediumFont。</summary>
        public static Font NicknameFont => AssetLoader.WxFallbackFont ?? MediumFont;

        private static bool _glyphsPrewarmed;

        /// <summary>启动期预热高频 UI 汉字与数字进 Unity 动态字体图集，消除首次开窗/点按钮时的图集重建卡顿。</summary>
        public static void PrewarmCommonGlyphs()
        {
            if (_glyphsPrewarmed) return;
            _glyphsPrewarmed = true;
            const string commonUi =
                "0123456789+-×/%:.,!·★◆✓()" +
                "首页编队召唤图鉴商店通天塔秘境排行签到日常设置游戏圈关卡详情出战普通精英" +
                "体力灵玉灵宠币经验碎片领取已领取确认取消关闭返回主页下一关再打一次" +
                "战斗胜利虽败犹荣暴击克制总伤害连击第章回波层星级阶品攻血防";
            BodyFont?.RequestCharactersInTexture(commonUi, 34, FontStyle.Normal);
            BodyFont?.RequestCharactersInTexture(commonUi, 34, FontStyle.Bold);
            MediumFont?.RequestCharactersInTexture(commonUi, 32, FontStyle.Normal);
            TitleFont?.RequestCharactersInTexture(commonUi, 50, FontStyle.Normal);
        }

        public static Color Hex(int rgb, float alpha = 1f)
        {
            float r = ((rgb >> 16) & 0xFF) / 255f;
            float g = ((rgb >> 8) & 0xFF) / 255f;
            float b = (rgb & 0xFF) / 255f;
            return new Color(r, g, b, alpha);
        }

        public static Color ElementColor(string element)
        {
            switch (element)
            {
                case "metal": return Hex(0xE8B838);
                case "wood": return Hex(0x4CB86A);
                case "water": return Hex(0x4A98EE);
                case "fire": return Hex(0xEB6042);
                case "earth": return Hex(0xC48446);
                case "heart": return Hex(0xF56898);
                default: return Hex(0xCCCCCC);
            }
        }

        public static Color RarityColor(int rarity)
        {
            switch (rarity)
            {
                case 2: return Hex(0x4AA3FF);
                case 3: return Hex(0xB06BFF);
                case 4: return Hex(0xFFB43D);
                default: return Hex(0x6AA84F);
            }
        }

        public static string RarityCode(int rarity)
        {
            switch (rarity)
            {
                case 2: return "SR";
                case 3: return "SSR";
                case 4: return "UR";
                default: return "R";
            }
        }
    }

    public sealed class PressScaleFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public float PressedScale = 0.94f;
        private Vector3 _baseScale = Vector3.one;

        private void Awake() => _baseScale = transform.localScale;
        public void OnPointerDown(PointerEventData eventData) => transform.localScale = _baseScale * PressedScale;
        public void OnPointerUp(PointerEventData eventData) => transform.localScale = _baseScale;
        public void OnPointerExit(PointerEventData eventData) => transform.localScale = _baseScale;
        private void OnDisable() => transform.localScale = _baseScale;
    }

    /// <summary>
    /// 滚动列表内安全点击组件（1:1 对齐 bindPointerTap + blockTap: () => scroll.moved）：
    /// 不实现 IDragHandler，所有拖拽事件零阻碍冒泡至父级 ScrollRect；
    /// 若手指/鼠标拖拽位移超过 16px 则屏蔽点击，杜绝滑动误触进详情或误购买。
    /// </summary>
    public sealed class ScrollSafeClickable : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        public Action OnClick;
        public bool PressScale = true;
        public float PressedScale = 0.96f;
        public bool PlayClickSfx = true;
        public float DragCancelPx = 16f;

        private Vector3 _baseScale = Vector3.one;
        private Vector2 _downPos;
        private bool _pressed;

        private void Awake() => _baseScale = transform.localScale;

        public void OnPointerDown(PointerEventData eventData)
        {
            _downPos = eventData.position;
            _pressed = true;
            if (PressScale) transform.localScale = _baseScale * PressedScale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _pressed = false;
            transform.localScale = _baseScale;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (_pressed)
            {
                _pressed = false;
                transform.localScale = _baseScale;
            }
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            transform.localScale = _baseScale;
            if (eventData.dragging) return;
            if (Vector2.Distance(_downPos, eventData.position) > DragCancelPx) return;
            if (PlayClickSfx) AudioManager.PlaySfx("ui_click", 0.75f);
            OnClick?.Invoke();
        }

        private void OnDisable()
        {
            _pressed = false;
            transform.localScale = _baseScale;
        }
    }

    /// <summary>
    /// 真实秒级倒计时驱动器（零 GC 逐秒刷新，无视 Time.timeScale 暂停，确保活动/商店/首页倒计时永不冻死）。
    /// </summary>
    public sealed class LiveCountdownLabel : MonoBehaviour
    {
        public Text Target;
        public Func<long> RemainingMsProvider;
        public string Prefix = "";
        public string Suffix = "";
        public string EndText = "已结束";
        public Action OnExpired;

        private long _lastSec = -2L;
        private bool _expiredFired;

        private void OnEnable()
        {
            _lastSec = -2L;
            TickNow();
        }

        private void Update()
        {
            TickNow();
        }

        public void TickNow()
        {
            if (Target == null || RemainingMsProvider == null) return;
            long ms = RemainingMsProvider();
            long sec = ms <= 0 ? 0L : (ms + 999L) / 1000L;
            if (sec == _lastSec) return;
            _lastSec = sec;
            if (sec <= 0)
            {
                Target.text = EndText;
                if (!_expiredFired)
                {
                    _expiredFired = true;
                    OnExpired?.Invoke();
                }
            }
            else
            {
                long h = sec / 3600L;
                long m = (sec % 3600L) / 60L;
                long s = sec % 60L;
                Target.text = $"{Prefix}{h:00}:{m:00}:{s:00}{Suffix}";
            }
        }
    }

    /// <summary>首帧与重建后强制刷新 ScrollRect 布局：默认归顶，若设置了 SavedContentY 则精确还原像素滚动位置，杜绝弹回顶部。</summary>
    public sealed class ScrollViewAutoRefit : MonoBehaviour
    {
        public ScrollRect ScrollRect;
        public RectTransform Content;
        public bool HasSavedContentY;
        public float SavedContentY;
        private bool _initialized;

        private void Start()
        {
            if (!_initialized)
            {
                _initialized = true;
                if (HasSavedContentY)
                {
                    float target = SavedContentY;
                    HasSavedContentY = false;
                    RebuildAndRestore(target, keepPendingForStart: false);
                }
                else
                {
                    Rebuild(snapToTop: true);
                }
            }
            else if (HasSavedContentY)
            {
                float target = SavedContentY;
                HasSavedContentY = false;
                RebuildAndRestore(target, keepPendingForStart: false);
            }
        }

        public void Rebuild(bool snapToTop = true)
        {
            _initialized = true;
            if (snapToTop) HasSavedContentY = false;
            if (Content == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(Content);
            if (snapToTop && ScrollRect != null)
            {
                ScrollRect.StopMovement();
                ScrollRect.verticalNormalizedPosition = 1f;
                var pos = Content.anchoredPosition;
                Content.anchoredPosition = new Vector2(pos.x, 0f);
            }
        }

        public void RebuildAndRestore(float savedContentY, bool keepPendingForStart = true)
        {
            _initialized = true;
            SavedContentY = Mathf.Max(0f, savedContentY);
            HasSavedContentY = keepPendingForStart;
            if (Content == null || ScrollRect == null) return;
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(Content);
            UiKit.ApplyClampedScrollY(ScrollRect, SavedContentY);
            UiKit.NotifyLazySpritesIn(ScrollRect);
        }
    }

    /// <summary>1:1 对齐 skinShowcase.ts makeMoonStage 动画：光晕旋转 + 光环呼吸 + 星点交替闪烁 + 立绘轻浮。</summary>
    public sealed class MoonStageAnimator : MonoBehaviour
    {
        public RectTransform Rays;
        public RectTransform Ring;
        public Image RingImage;
        public CanvasGroup StarsA;
        public CanvasGroup StarsB;
        public RectTransform ArtRoot;
        private float _t;
        private Vector2 _artBasePos;
        private bool _hasBase;

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (Rays != null) Rays.Rotate(0f, 0f, -dt * 7.0f);
            if (Ring != null) Ring.Rotate(0f, 0f, dt * 14.3f);
            if (RingImage != null)
            {
                var c = RingImage.color;
                c.a = 0.42f + Mathf.Sin(_t * 1.6f) * 0.12f;
                RingImage.color = c;
            }
            float v = (Mathf.Sin(_t * 2.2f) + 1f) * 0.5f;
            if (StarsA != null) StarsA.alpha = 0.20f + v * 0.80f;
            if (StarsB != null) StarsB.alpha = 1.00f - v * 0.80f;
            if (ArtRoot != null)
            {
                if (!_hasBase) { _artBasePos = ArtRoot.anchoredPosition; _hasBase = true; }
                ArtRoot.anchoredPosition = new Vector2(_artBasePos.x, _artBasePos.y + Mathf.Sin(_t * 1.4f) * 5.5f);
            }
        }
    }

    /// <summary>
    /// 1:1 对齐 SceneBackground.ts makeCoverBackground：
    /// 始终以 Math.max(containerW / texW, containerH / texH) 等比居中铺满，杜绝 2:3 场景图在 9:16 屏被纵向压扁。
    /// </summary>
    public sealed class CoverAspectFitter : MonoBehaviour
    {
        private Image _img;
        private RectTransform _rt;
        private Vector2 _lastParentSize;
        private Sprite _lastSprite;

        private void Awake()
        {
            _img = GetComponent<Image>();
            _rt = (RectTransform)transform;
        }

        private void LateUpdate() => Fit();

        public void Fit()
        {
            if (_img == null) _img = GetComponent<Image>();
            if (_rt == null) _rt = (RectTransform)transform;
            if (_img == null || _img.sprite == null) return;
            if (_img.sprite == UiSprites.TransparentSprite)
            {
                UiKit.Stretch(_rt);
                _lastSprite = _img.sprite;
                return;
            }
            var parentRt = _rt.parent as RectTransform;
            if (parentRt == null) return;

            Vector2 pSize = parentRt.rect.size;
            if (pSize.x < 1f || pSize.y < 1f) pSize = new Vector2(PortraitViewport.DesignW, PortraitViewport.DesignH);
            if (_lastSprite == _img.sprite && Vector2.SqrMagnitude(pSize - _lastParentSize) < 0.25f) return;

            _lastSprite = _img.sprite;
            _lastParentSize = pSize;
            float tw = Mathf.Max(1f, _img.sprite.rect.width);
            float th = Mathf.Max(1f, _img.sprite.rect.height);
            float scale = Mathf.Max(pSize.x / tw, pSize.y / th);
            _rt.anchorMin = _rt.anchorMax = new Vector2(0.5f, 0.5f);
            _rt.pivot = new Vector2(0.5f, 0.5f);
            _rt.anchoredPosition = Vector2.zero;
            _rt.sizeDelta = new Vector2(tw * scale, th * scale);
        }
    }

    /// <summary>1:1 对齐 SettingsPanel.ts 连续音量滑条（支持拖滑 + 点按轨道定位）。</summary>
    public sealed class UiDragSlider : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform TrackRect;
        public Image FillImage;
        public RectTransform KnobRect;
        public Text PctText;
        public float Value;
        public Action<float> OnChanged;
        public bool PreviewSfx;

        public void SetValue(float v, bool notify = false)
        {
            float clamped = Mathf.Clamp01(v);
            bool changed = Mathf.Abs(clamped - Value) >= 0.001f;
            Value = clamped;
            Paint();
            if (notify && changed) OnChanged?.Invoke(Value);
        }

        private void Paint()
        {
            if (TrackRect == null) return;
            float w = TrackRect.rect.width > 1f ? TrackRect.rect.width : TrackRect.sizeDelta.x;
            float h = TrackRect.rect.height > 1f ? TrackRect.rect.height : TrackRect.sizeDelta.y;
            if (FillImage != null)
            {
                var frt = (RectTransform)FillImage.transform;
                float fw = Value <= 0.001f ? 0f : Mathf.Max(h, w * Value);
                frt.sizeDelta = new Vector2(fw, h);
                FillImage.enabled = fw > 0.5f;
            }
            if (KnobRect != null)
            {
                KnobRect.anchoredPosition = new Vector2(-w * 0.5f + w * Value, 0f);
            }
            if (PctText != null)
            {
                PctText.text = $"{Mathf.RoundToInt(Value * 100f)}%";
            }
        }

        public void OnPointerDown(PointerEventData eventData) => UpdateFromPointer(eventData);
        public void OnDrag(PointerEventData eventData) => UpdateFromPointer(eventData);

        public void OnPointerUp(PointerEventData eventData)
        {
            if (PreviewSfx) AudioManager.PlaySfx("ui_click", 0.75f);
        }

        private void UpdateFromPointer(PointerEventData eventData)
        {
            if (TrackRect == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(TrackRect, eventData.position, eventData.pressEventCamera, out var local))
                return;
            float w = TrackRect.rect.width > 1f ? TrackRect.rect.width : TrackRect.sizeDelta.x;
            float t = Mathf.Clamp01((local.x + w * 0.5f) / Mathf.Max(1f, w));
            SetValue(t, notify: true);
        }
    }

    public static class UiKit
    {
        /// <summary>原版设计宽 750 -> Unity 标准 1080 换算系数（1.44）。</summary>
        public const float Scale750 = 1080f / 750f;
        public static float S(float px750) => px750 * Scale750;

        private static Sprite _whiteSprite;

        public static Sprite WhiteSprite
        {
            get
            {
                if (_whiteSprite == null)
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                    {
                        hideFlags = HideFlags.HideAndDontSave,
                        wrapMode = TextureWrapMode.Clamp,
                        filterMode = FilterMode.Point,
                    };
                    var pixels = new[] { Color.white, Color.white, Color.white, Color.white };
                    tex.SetPixels(pixels);
                    tex.Apply(false, true);
                    _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 100f);
                    _whiteSprite.hideFlags = HideFlags.HideAndDontSave;
                }
                return _whiteSprite;
            }
        }

        public static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Stretch(RectTransform rt, float left = 0, float bottom = 0, float right = 0, float top = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static RectTransform AnchorTop(RectTransform rt, float yOffset, float width, float height, float xOffset = 0f)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(xOffset, -yOffset);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorTopLeft(RectTransform rt, float x, float yFromTop, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yFromTop);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorTopRight(RectTransform rt, float rightMargin, float yFromTop, float width, float height)
        {
            rt.anchorMin = new Vector2(1f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-rightMargin, -yFromTop);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorBottom(RectTransform rt, float yOffset, float width, float height, float xOffset = 0f)
        {
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(xOffset, yOffset);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorBottomLeft(RectTransform rt, float x, float yFromBottom, float width, float height)
        {
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, yFromBottom);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorBottomRight(RectTransform rt, float rightMargin, float yFromBottom, float width, float height)
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-rightMargin, yFromBottom);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static RectTransform AnchorCenter(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(width, height);
            return rt;
        }

        public static Image CreateImage(string name, Transform parent, Color color, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = raycast;
            return img;
        }

        /// <summary>创建抗锯齿圆角金边宣纸面板（替代裸直角矩形）。</summary>
        public static Image CreateRoundedPanel(
            string name,
            Transform parent,
            Color? fill = null,
            Color? border = null,
            int radius = 24,
            float borderWidth = 3f,
            bool raycast = false,
            bool doubleBorder = false)
        {
            var img = CreateImage(name, parent, Color.white, raycast);
            img.sprite = UiSprites.RoundedPanel(
                fill ?? UiTheme.PanelBg,
                border ?? UiTheme.PanelBorder,
                radius,
                borderWidth,
                doubleBorder ? (Color?)UiTheme.PanelBorderSoft : null,
                doubleBorder ? 5.5f : 0f);
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>创建抗锯齿胶囊条。</summary>
        public static Image CreatePill(
            string name,
            Transform parent,
            Color fill,
            Color border,
            float borderWidth = 2.6f,
            bool raycast = false,
            Color? innerBorder = null)
        {
            var img = CreateImage(name, parent, Color.white, raycast);
            img.sprite = UiSprites.Pill(fill, border, borderWidth, innerBorder);
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>创建纯白可染色无边框圆角面板（复用单张共享 WhiteRounded 贴图，0 CPU SDF 重建 + 更佳合批）。</summary>
        public static Image CreateTintedRoundedPanel(
            string name,
            Transform parent,
            Color fill,
            int radius = 24,
            bool raycast = false)
        {
            var img = CreateImage(name, parent, fill, raycast);
            img.sprite = UiSprites.WhiteRounded(radius);
            img.type = Image.Type.Sliced;
            return img;
        }

        /// <summary>创建纯白可染色无边框胶囊条（复用单张共享 WhitePill 贴图）。</summary>
        public static Image CreateTintedPill(
            string name,
            Transform parent,
            Color fill,
            bool raycast = false)
        {
            var img = CreateImage(name, parent, fill, raycast);
            img.sprite = UiSprites.WhitePill();
            img.type = Image.Type.Sliced;
            return img;
        }

        public static Image CreateFilledImage(string name, Transform parent, Color color, float initialFill = 1f)
        {
            var img = CreateImage(name, parent, color, raycast: false);
            img.sprite = WhiteSprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = Mathf.Clamp01(initialFill);
            return img;
        }

        /// <summary>
        /// 异步 CDN 图片无闪白加载器：
        /// 1. 未加载完成时恒使用 UiSprites.TransparentSprite（或主题圆角占位图），杜绝 Unity sprite==null 白块；
        /// 2. 外部紧接着赋值 img.color（如暗态/滤色）时，透明像素乘任何颜色仍为全透明，且下载完毕后保留调用方预期色值不回写死白；
        /// 3. 贴图到达后以 0.18s Cubic Ease-Out 柔和淡入，顺其自然过渡无生硬闪现。
        /// </summary>
        public sealed class AsyncSpriteFade : MonoBehaviour
        {
            private Image _img;
            private float _elapsed;
            private float _duration;
            private float _targetAlpha;
            private bool _fading;

            public void BeginFade(Image img, float targetAlpha, float duration)
            {
                _img = img;
                _targetAlpha = Mathf.Clamp01(targetAlpha);
                _duration = Mathf.Max(0.05f, duration);
                _elapsed = 0f;
                if (_img == null || _targetAlpha <= 0.02f)
                {
                    _fading = false;
                    return;
                }
                var c = _img.color;
                c.a = 0f;
                _img.color = c;
                _fading = true;
            }

            private void Update()
            {
                if (!_fading || _img == null) return;
                _elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(_elapsed / _duration);
                float ease = 1f - (1f - t) * (1f - t) * (1f - t);
                var c = _img.color;
                c.a = _targetAlpha * ease;
                _img.color = c;
                if (t >= 1f)
                {
                    c.a = _targetAlpha;
                    _img.color = c;
                    _fading = false;
                }
            }
        }

        public static Image CreateSpriteImage(
            string name,
            Transform parent,
            string logicalPath,
            bool preserveAspect = true,
            bool raycast = false,
            bool sliced = false,
            Sprite placeholderSprite = null,
            float fadeInSec = 0.18f,
            AssetLoadPriority priority = AssetLoadPriority.Immediate)
        {
            var img = CreateImage(name, parent, Color.white, raycast);
            img.preserveAspect = !sliced && preserveAspect;
            if (sliced) img.type = Image.Type.Sliced;
            var sp = AssetLoader.LoadSpriteSync(logicalPath);
            if (sp != null)
            {
                img.sprite = sp;
                if (sliced) ApplySmartNineSlice(img);
            }
            else
            {
                // 关键防白块机制：严禁保留 sprite == null（否则任何 .color 赋值都会瞬间变刺眼白块！）
                Sprite ph = placeholderSprite ?? UiSprites.TransparentSprite;
                img.sprite = ph;
                if (placeholderSprite != null && placeholderSprite.border != Vector4.zero)
                {
                    img.type = Image.Type.Sliced;
                }
                bool usingTransparentPlaceholder = placeholderSprite == null;
                AssetLoader.LoadSpriteAsync(logicalPath, loaded =>
                {
                    if (img == null || loaded == null) return;
                    // 保留调用方在 CreateSpriteImage 之后设置的期望色调/透明度（不强行覆写 Color.white）
                    Color intended = img.color;
                    img.sprite = loaded;
                    img.preserveAspect = !sliced && preserveAspect;
                    if (sliced) ApplySmartNineSlice(img);
                    else img.type = Image.Type.Simple;

                    var fitter = img.GetComponent<CoverAspectFitter>();
                    if (fitter != null) fitter.Fit();

                    if (usingTransparentPlaceholder && fadeInSec > 0.01f && intended.a > 0.02f)
                    {
                        var fader = img.GetComponent<AsyncSpriteFade>() ?? img.gameObject.AddComponent<AsyncSpriteFade>();
                        fader.BeginFade(img, intended.a, fadeInSec);
                    }
                }, battleScoped: false, priority: priority, owner: img);
            }
            return img;
        }

        /// <summary>
        /// 视口感知懒加载精灵图（专用于编队池/图鉴/碎片坊市等长滚动列表屏外卡片）：
        /// - 若资产已在内存/本地缓存，首帧 0ms 同步直出且不挂载任何额外组件；
        /// - 若尚未加载，仅在滚动接近视口 ±marginPx 范围内时自动触发 Immediate FIFO 加载，彻底消灭长列表首屏并发洪峰；
        /// - 纯监听 scrollRect.onValueChanged（零 Update 每帧轮询、零 GC），加载触发后自动解绑。
        /// </summary>
        public static Image CreateLazySpriteImage(
            string name,
            Transform parent,
            ScrollRect scrollRect,
            string logicalPath,
            bool preserveAspect = true,
            bool raycast = false,
            Sprite placeholderSprite = null,
            float marginPx = 460f,
            float fadeInSec = 0.14f)
        {
            var img = CreateImage(name, parent, Color.white, raycast);
            img.preserveAspect = preserveAspect;
            var sp = AssetLoader.LoadSpriteSync(logicalPath);
            if (sp != null)
            {
                img.sprite = sp;
                return img;
            }

            img.sprite = placeholderSprite ?? UiSprites.TransparentSprite;
            if (scrollRect == null)
            {
                bool usingTransparent = placeholderSprite == null;
                AssetLoader.LoadSpriteAsync(logicalPath, loaded =>
                {
                    if (img == null || loaded == null) return;
                    Color intended = img.color;
                    img.sprite = loaded;
                    img.preserveAspect = preserveAspect;
                    img.type = Image.Type.Simple;
                    if (usingTransparent && fadeInSec > 0.01f && intended.a > 0.02f)
                    {
                        var fader = img.GetComponent<AsyncSpriteFade>() ?? img.gameObject.AddComponent<AsyncSpriteFade>();
                        fader.BeginFade(img, intended.a, fadeInSec);
                    }
                }, battleScoped: false, priority: AssetLoadPriority.Normal, owner: img);
                return img;
            }

            var lazy = img.gameObject.AddComponent<ViewportLazySprite>();
            lazy.Init(img, scrollRect, logicalPath, preserveAspect, placeholderSprite == null, marginPx, fadeInSec);
            return img;
        }

        private sealed class ViewportLazySprite : MonoBehaviour
        {
            private static readonly Vector3[] SharedWorldCorners = new Vector3[4];

            private Image _img;
            private ScrollRect _scrollRect;
            private string _logicalPath;
            private bool _preserveAspect;
            private bool _fadeOnLoad;
            private float _marginPx;
            private float _fadeInSec;
            private bool _requested;
            private bool _subscribed;

            public void Init(
                Image img,
                ScrollRect scrollRect,
                string logicalPath,
                bool preserveAspect,
                bool fadeOnLoad,
                float marginPx,
                float fadeInSec)
            {
                _img = img;
                _scrollRect = scrollRect;
                _logicalPath = logicalPath;
                _preserveAspect = preserveAspect;
                _fadeOnLoad = fadeOnLoad;
                _marginPx = Mathf.Max(64f, marginPx);
                _fadeInSec = fadeInSec;
                Subscribe();
            }

            private void Start()
            {
                CheckVisibility();
            }

            private void OnEnable()
            {
                Subscribe();
                CheckVisibility();
            }

            private void OnDisable()
            {
                Unsubscribe();
            }

            private void OnDestroy()
            {
                Unsubscribe();
            }

            private void Subscribe()
            {
                if (_subscribed || _requested || _scrollRect == null) return;
                _scrollRect.onValueChanged.AddListener(OnScrollChanged);
                _subscribed = true;
            }

            private void Unsubscribe()
            {
                if (!_subscribed) return;
                if (_scrollRect != null) _scrollRect.onValueChanged.RemoveListener(OnScrollChanged);
                _subscribed = false;
            }

            private void OnScrollChanged(Vector2 _)
            {
                CheckVisibility();
            }

            public void ForceCheckVisibility()
            {
                CheckVisibility();
            }

            private void CheckVisibility()
            {
                if (_requested || _img == null || !gameObject.activeInHierarchy) return;

                // 若后台预热已将该图送进内存缓存，直接 0ms 上屏无需再等滚动
                var cached = AssetLoader.TryGetCachedSprite(_logicalPath);
                if (cached != null)
                {
                    _requested = true;
                    Unsubscribe();
                    ApplyLoaded(cached, animateFade: false);
                    return;
                }

                if (_scrollRect == null)
                {
                    TriggerLoad();
                    return;
                }

                var vp = _scrollRect.viewport != null ? _scrollRect.viewport : (RectTransform)_scrollRect.transform;
                if (vp == null) return;
                Rect vpRect = vp.rect;
                if (vpRect.height < 4f) return;

                var rt = _img.rectTransform;
                rt.GetWorldCorners(SharedWorldCorners);
                Vector3 bl = vp.InverseTransformPoint(SharedWorldCorners[0]);
                Vector3 tr = vp.InverseTransformPoint(SharedWorldCorners[2]);
                float minY = Mathf.Min(bl.y, tr.y);
                float maxY = Mathf.Max(bl.y, tr.y);

                if (maxY >= vpRect.yMin - _marginPx && minY <= vpRect.yMax + _marginPx)
                {
                    TriggerLoad();
                }
            }

            private void TriggerLoad()
            {
                if (_requested) return;
                _requested = true;
                Unsubscribe();
                AssetLoader.LoadSpriteAsync(
                    _logicalPath,
                    loaded =>
                    {
                        if (this == null || _img == null || loaded == null) return;
                        ApplyLoaded(loaded, animateFade: _fadeOnLoad);
                    },
                    battleScoped: false,
                    priority: AssetLoadPriority.Immediate,
                    owner: _img);
            }

            private void ApplyLoaded(Sprite loaded, bool animateFade)
            {
                Color intended = _img.color;
                _img.sprite = loaded;
                _img.preserveAspect = _preserveAspect;
                _img.type = Image.Type.Simple;
                if (animateFade && _fadeInSec > 0.01f && intended.a > 0.02f)
                {
                    var fader = _img.GetComponent<AsyncSpriteFade>() ?? _img.gameObject.AddComponent<AsyncSpriteFade>();
                    fader.BeginFade(_img, intended.a, _fadeInSec);
                }
            }
        }

        /// <summary>
        /// 统一九宫格自适应配置：当目标尺寸小于贴图原高时自动调整 pixelsPerUnitMultiplier，
        /// 保证两端雕花/圆角严格 1:1 比例不压扁、不拉伸、零锯齿。
        /// </summary>
        public static void ApplySmartNineSlice(Image img, float targetHeight = 0f, float targetWidth = 0f)
        {
            if (img == null || img.sprite == null) return;
            var sp = img.sprite;
            if (sp.border == Vector4.zero)
            {
                img.type = Image.Type.Simple;
                return;
            }
            img.type = Image.Type.Sliced;
            var fitter = img.GetComponent<SmartNineSliceFitter>() ?? img.gameObject.AddComponent<SmartNineSliceFitter>();
            fitter.Fit(targetWidth, targetHeight);
        }

        /// <summary>九宫格尺寸自适应组件：监听 RectTransform 尺寸变化并动态对齐 pixelsPerUnitMultiplier。</summary>
        private sealed class SmartNineSliceFitter : MonoBehaviour
        {
            private Image _img;

            private void Awake() => _img = GetComponent<Image>();
            private void OnEnable() => Fit(0f, 0f);
            private void OnRectTransformDimensionsChange() => Fit(0f, 0f);

            public void Fit(float overrideW, float overrideH)
            {
                if (_img == null) _img = GetComponent<Image>();
                if (_img == null || _img.sprite == null || _img.sprite.border == Vector4.zero) return;
                var sp = _img.sprite;
                var rt = _img.rectTransform;
                float w = overrideW > 1f ? overrideW : (rt != null ? rt.rect.width : 0f);
                float h = overrideH > 1f ? overrideH : (rt != null ? rt.rect.height : 0f);
                float mult = 1f;
                if (h > 1f && sp.rect.height > h)
                {
                    mult = Mathf.Max(mult, sp.rect.height / h);
                }
                float horizBorder = sp.border.x + sp.border.z;
                if (w > 1f && horizBorder > 0f && horizBorder / mult > w * 0.65f)
                {
                    mult = Mathf.Max(mult, horizBorder / (w * 0.65f));
                }
                float vertBorder = sp.border.y + sp.border.w;
                if (h > 1f && vertBorder > 0f && vertBorder / mult > h * 0.65f)
                {
                    mult = Mathf.Max(mult, vertBorder / (h * 0.65f));
                }
                _img.pixelsPerUnitMultiplier = Mathf.Clamp(mult, 1f, 6f);
            }
        }

        private static string SanitizeTitleFontText(string s)
        {
            return string.IsNullOrEmpty(s) ? "" : s;
        }

        /// <summary>1:1 原版等比 Cover 铺满背景图（内嵌 0ms 墨青氛围托底 + 异步平滑淡入，永不闪白屏、永不拉伸变形）。</summary>
        public static Image CreateCoverBackground(string name, Transform parent, string logicalPath)
        {
            var clip = new GameObject(name + "_Clip", typeof(RectTransform), typeof(RectMask2D));
            clip.transform.SetParent(parent, false);
            Stretch((RectTransform)clip.transform);

            // 0ms 即时青墨底板 + 顶部柔和天光羽化：即便 CDN 底图尚未到达也呈现和谐国风墨青苍穹，彻底消灭白屏/死黑突变
            var baseFill = CreateImage("AmbientBase", clip.transform, UiTheme.Hex(0x0A1B23, 1f));
            baseFill.sprite = WhiteSprite;
            Stretch((RectTransform)baseFill.transform);

            var sheen = CreateImage("AmbientSheen", clip.transform, UiTheme.Hex(0x1B4C52, 0.58f));
            sheen.sprite = UiSprites.TopDownFadeGradient();
            Stretch((RectTransform)sheen.transform);

            var img = CreateSpriteImage(name, clip.transform, logicalPath, preserveAspect: false, raycast: false, fadeInSec: 0.22f);
            var fitter = img.gameObject.AddComponent<CoverAspectFitter>();
            fitter.Fit();
            return img;
        }

        public static Text CreateText(
            string name,
            Transform parent,
            string content,
            int fontSize,
            Color color,
            TextAnchor align = TextAnchor.MiddleCenter,
            bool useTitleFont = false,
            bool bold = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var txt = go.GetComponent<Text>();
            // 真字重分流（杜绝 Unity 假加粗发糊）：TitleFont=思源宋特粗，bold=思源黑Bold，normal=思源黑Medium
            // 同时将片假名中点 ・(U+30FB) 归一为标准间隔号 ·(U+00B7)，杜绝任何缺字豆腐块
            txt.font = useTitleFont ? UiTheme.TitleFont : (bold ? UiTheme.BodyFont : UiTheme.MediumFont);
            txt.text = (content ?? "").Replace('・', '·');
            txt.fontSize = fontSize;
            txt.color = color;
            txt.alignment = align;
            txt.fontStyle = FontStyle.Normal;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.raycastTarget = false;
            return txt;
        }

        public static Outline AddOutline(Graphic g, Color color, float dist = 2f)
        {
            var o = g.gameObject.AddComponent<Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(dist, -dist);
            return o;
        }

        public static Shadow AddShadow(Graphic g, Color? color = null, float x = 0f, float y = -3f)
        {
            var s = g.gameObject.AddComponent<Shadow>();
            s.effectColor = color ?? new Color(0.18f, 0.11f, 0.04f, 0.35f);
            s.effectDistance = new Vector2(x, y);
            return s;
        }

        /// <summary>创建贴图按钮（用于不带默认文楷文案的专属贴图钮，如重掷/图鉴领奖/切章箭头）。</summary>
        public static Button CreateSpriteButton(string name, Transform parent, string spritePath, Action onClick, bool sliced = false, bool? preserveAspect = null, bool playSfx = true, Sprite placeholderSprite = null)
        {
            bool keepAspect = preserveAspect ?? !sliced;
            var img = CreateSpriteImage(name, parent, spritePath, preserveAspect: keepAspect, raycast: true, sliced: sliced, placeholderSprite: placeholderSprite);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            img.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                if (playSfx) AudioManager.PlayUiClick(0.75f);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>通用按钮：支持 plate 贴图（平铺拉伸零切缝）或圆角金边面板。</summary>
        public static Button CreateButton(
            string name,
            Transform parent,
            string label,
            Color bgColor,
            Color textColor,
            int fontSize,
            Action onClick,
            string plateSpritePath = null,
            bool useTitleFont = false,
            bool addLabelOutline = true,
            int cornerRadius = 22)
        {
            Image img;
            if (!string.IsNullOrEmpty(plateSpritePath))
            {
                var sp = AssetLoader.LoadSpriteSync(plateSpritePath);
                if (sp != null)
                {
                    img = CreateImage(name, parent, Color.white, raycast: true);
                    img.sprite = sp;
                    if (sp.border != Vector4.zero) ApplySmartNineSlice(img);
                    else img.type = Image.Type.Simple;
                }
                else
                {
                    img = CreateRoundedPanel(name, parent, bgColor, Darken(bgColor, 0.72f), cornerRadius, 2.8f, raycast: true);
                }
            }
            else if (bgColor.a <= 0.01f)
            {
                img = CreateImage(name, parent, bgColor, raycast: true);
            }
            else
            {
                img = CreateRoundedPanel(name, parent, bgColor, Darken(bgColor, 0.74f), cornerRadius, 2.6f, raycast: true);
            }

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            img.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.75f);
                onClick?.Invoke();
            });

            if (!string.IsNullOrEmpty(label))
            {
                var txt = CreateText("Label", img.transform, label, fontSize, textColor, TextAnchor.MiddleCenter, useTitleFont, bold: !useTitleFont);
                Stretch((RectTransform)txt.transform, 10, 4, 10, 4);
                if (addLabelOutline) AddOutline(txt, new Color(0.18f, 0.10f, 0.03f, 0.62f), 1.6f);
            }
            return btn;
        }

        /// <summary>
        /// <summary>
        /// 旗舰全游统一立体琉璃雕金按钮：
        /// - variant = "success" | "gold" | "cream" | "crimson" | "obsidian"
        /// - 全部共享 100% 统一 4× 超采 3D 琉璃轮廓（320×112, border=48,26,48,26），彻底消除方框/胶囊混排
        /// - 支持可选左配图标（iconPath）与单行/双行（主标题 + 副标题）排版及禁用灰态
        /// </summary>
        public static Button CreateActionButton(
            string name,
            Transform parent,
            string title,
            string subtitle,
            float width,
            float height,
            string variant,
            Action onClick,
            bool enabled = true,
            int? fontSize = null,
            bool playDefaultClick = true,
            string iconPath = null)
        {
            string platePath;
            switch (variant)
            {
                case "success": platePath = "images/ui/button/plate_success.png"; break;
                case "gold": platePath = "images/ui/button/plate_gold.png"; break;
                case "crimson": platePath = "images/ui/modal/ui_btn_crimson.png"; break;
                case "obsidian": platePath = "images/ui/modal/ui_btn_obsidian.png"; break;
                default: platePath = "images/ui/button/plate_cream.png"; break;
            }

            var img = CreateImage(name, parent, enabled ? Color.white : new Color(0.86f, 0.83f, 0.78f, 0.62f), raycast: true);
            var sp = AssetLoader.LoadSpriteSync(platePath);
            if (sp != null)
            {
                img.sprite = sp;
                if (sp.border != Vector4.zero) ApplySmartNineSlice(img, height, width);
                else img.type = Image.Type.Simple;
            }
            else
            {
                Color fallback = variant == "success" ? UiTheme.Success
                    : (variant == "gold" ? UiTheme.Gold
                    : (variant == "crimson" ? UiTheme.Hex(0xB01E24)
                    : (variant == "obsidian" ? UiTheme.ObsidianCard : UiTheme.PanelBg)));
                img.sprite = UiSprites.Pill(fallback, UiTheme.ChampagneGold, 3f);
                img.type = Image.Type.Sliced;
            }
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(width, height);

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            // 对齐 ActionButton.ts：禁用态依然允许触发 onClick 以弹 Toast 提示原因（经验/碎片不足）
            btn.interactable = true;
            if (enabled)
            {
                img.gameObject.AddComponent<PressScaleFeedback>();
            }
            btn.onClick.AddListener(() =>
            {
                if (enabled && playDefaultClick) AudioManager.PlayUiClick(0.75f);
                onClick?.Invoke();
            });

            bool isCream = variant == "cream" || (variant != "success" && variant != "gold" && variant != "crimson" && variant != "obsidian");
            bool isGold = variant == "gold";
            bool isCrimson = variant == "crimson";
            bool isObsidian = variant == "obsidian";
            Color disabledTitle = UiTheme.Hex(0x637276);
            Color disabledSub = UiTheme.Hex(0x738286);
            // 全游旗舰高对比文字配色：翠玉/烧金/赤金配暖白字+深描边；玄玉配鎏金字+墨描边；玉瓷配墨青深字 (WCAG AA+)
            Color titleCol = !enabled
                ? disabledTitle
                : (isCream ? UiTheme.TextMain : (isObsidian ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xFFFBF0)));
            Color strokeCol = variant == "success"
                ? UiTheme.Hex(0x092922)
                : (isGold ? UiTheme.Hex(0x42160C)
                : (isCrimson ? UiTheme.Hex(0x2E060A)
                : (isObsidian ? UiTheme.Hex(0x061419) : UiTheme.Hex(0xF7F5EE))));
            bool hasSub = !string.IsNullOrEmpty(subtitle);
            int tSize = fontSize ?? (hasSub ? 40 : 44);

            if (!hasSub && !string.IsNullOrEmpty(iconPath))
            {
                var rowGo = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                rowGo.transform.SetParent(rt, false);
                var rrt = (RectTransform)rowGo.transform;
                Stretch(rrt, 18f, 4f, 18f, 6f);
                var hl = rowGo.GetComponent<HorizontalLayoutGroup>();
                hl.childAlignment = TextAnchor.MiddleCenter;
                hl.spacing = 10f;
                hl.childControlWidth = true;
                hl.childControlHeight = false;
                hl.childForceExpandWidth = false;
                hl.childForceExpandHeight = false;

                float icSz = Mathf.Clamp(height * 0.56f, 38f, 52f);
                var ic = CreateSpriteImage("Ic", rrt, iconPath, preserveAspect: true, raycast: false);
                var icLe = ic.gameObject.AddComponent<LayoutElement>();
                icLe.minWidth = icSz;
                icLe.preferredWidth = icSz;
                icLe.minHeight = icSz;
                icLe.preferredHeight = icSz;
                ((RectTransform)ic.transform).sizeDelta = new Vector2(icSz, icSz);

                var t = CreateText("Title", rrt, title, tSize, titleCol, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                ((RectTransform)t.transform).sizeDelta = new Vector2(0f, height - 12f);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (enabled && !isCream)
                {
                    AddOutline(t, strokeCol, 2.0f);
                    AddShadow(t, new Color(0f, 0f, 0f, 0.42f), 0f, -2f);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(rrt);
            }
            else if (!hasSub)
            {
                var t = CreateText("Title", rt, title, tSize, titleCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                Stretch((RectTransform)t.transform, 24, 4, 24, 4);
                if (enabled && !isCream)
                {
                    AddOutline(t, strokeCol, 2.0f);
                    AddShadow(t, new Color(0f, 0f, 0f, 0.42f), 0f, -2f);
                }
            }
            else
            {
                var t = CreateText("Title", rt, title, tSize, titleCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                AnchorCenter((RectTransform)t.transform, 0f, height * 0.17f, width - 40f, height * 0.46f);
                if (enabled && !isCream)
                {
                    AddOutline(t, strokeCol, 2.0f);
                    AddShadow(t, new Color(0f, 0f, 0f, 0.42f), 0f, -2f);
                }

                Color subCol = !enabled
                    ? disabledSub
                    : (isCream ? UiTheme.TextSub : UiTheme.Hex(0xFBEAC0));
                var s = CreateText("Sub", rt, subtitle, Mathf.Max(UiTheme.FontMin, Mathf.RoundToInt(tSize * 0.66f)), subCol, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
                AnchorCenter((RectTransform)s.transform, 0f, -height * 0.24f, width - 44f, height * 0.36f);
                if (enabled && !isCream) AddOutline(s, new Color(strokeCol.r, strokeCol.g, strokeCol.b, 0.90f), 1.6f);
            }

            return btn;
        }

        /// <summary>
        /// 统一琉璃雕金胶囊按钮（金/翠/蓝广告/深岩四色 100% 同轮廓、支持左配图标严格水平居中，杜绝高低不齐与廉价混排）。
        /// </summary>
        public static Button CreateShopPillButton(
            string name,
            Transform parent,
            string label,
            string variant, // "gold" | "jade" | "ad" | "slate"
            float width,
            float height,
            Action onClick,
            string iconPath = null,
            int fontSize = 32,
            bool enabled = true)
        {
            string v = !enabled ? "slate" : (string.IsNullOrEmpty(variant) ? "gold" : variant);
            string spPath = $"images/ui/shop/shop_btn_{v}.png";
            var img = CreateSpriteImage(name, parent, spPath, preserveAspect: false, raycast: true, sliced: true);
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(width, height);
            if (img.sprite != null && img.sprite.border != Vector4.zero) ApplySmartNineSlice(img, height, width);

            Color fg = v == "gold" ? UiTheme.Hex(0x3B1804)
                : (v == "slate" ? UiTheme.Hex(0xE8EFF8) : UiTheme.Hex(0xFFFDF6));

            if (string.IsNullOrEmpty(iconPath))
            {
                var txt = CreateText("Title", rt, label, fontSize, fg, TextAnchor.MiddleCenter, useTitleFont: v != "slate", bold: v == "slate");
                Stretch((RectTransform)txt.transform, 14f, 4f, 14f, 6f);
                if (v == "jade" || v == "ad")
                {
                    AddOutline(txt, v == "jade" ? UiTheme.Hex(0x062620, 0.94f) : UiTheme.Hex(0x0A1A48, 0.96f), 2.0f);
                }
                else if (v == "gold")
                {
                    AddShadow(txt, new Color(1f, 0.97f, 0.80f, 0.45f), 0f, -1.2f);
                }
            }
            else
            {
                var rowGo = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                rowGo.transform.SetParent(rt, false);
                var rrt = (RectTransform)rowGo.transform;
                Stretch(rrt, 12f, 4f, 12f, 6f);
                var hl = rowGo.GetComponent<HorizontalLayoutGroup>();
                hl.childAlignment = TextAnchor.MiddleCenter;
                hl.spacing = 9f;
                hl.childControlWidth = true;
                hl.childControlHeight = false;
                hl.childForceExpandWidth = false;
                hl.childForceExpandHeight = false;

                float icSz = Mathf.Clamp(height * 0.60f, 38f, 48f);
                var ic = CreateSpriteImage("Ic", rrt, iconPath, preserveAspect: true, raycast: false);
                var icLe = ic.gameObject.AddComponent<LayoutElement>();
                icLe.minWidth = icSz;
                icLe.preferredWidth = icSz;
                icLe.minHeight = icSz;
                icLe.preferredHeight = icSz;
                ((RectTransform)ic.transform).sizeDelta = new Vector2(icSz, icSz);

                var txt = CreateText("Title", rrt, label, fontSize, fg, TextAnchor.MiddleLeft, useTitleFont: v != "slate", bold: v == "slate");
                var trt = (RectTransform)txt.transform;
                trt.sizeDelta = new Vector2(0f, height - 10f);
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                if (v == "jade" || v == "ad")
                {
                    AddOutline(txt, v == "jade" ? UiTheme.Hex(0x062620, 0.94f) : UiTheme.Hex(0x0A1A48, 0.96f), 2.0f);
                }
                else if (v == "gold")
                {
                    AddShadow(txt, new Color(1f, 0.97f, 0.80f, 0.45f), 0f, -1.2f);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(rrt);
            }

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            img.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick(0.76f);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>原位切换琉璃雕金胶囊按钮的视觉态（gold/jade/ad/slate），零销毁、零滚动跳动，供商店连点购买等热路径复用。</summary>
        public static void UpdateShopPillButtonVisual(Button btn, string variant, bool enabled)
        {
            if (btn == null) return;
            string v = !enabled ? "slate" : (string.IsNullOrEmpty(variant) ? "gold" : variant);
            var img = btn.targetGraphic as Image ?? btn.GetComponent<Image>();
            if (img != null)
            {
                string spPath = $"images/ui/shop/shop_btn_{v}.png";
                var sp = AssetLoader.LoadSpriteSync(spPath);
                if (sp != null)
                {
                    img.sprite = sp;
                    img.type = Image.Type.Sliced;
                    var rt = (RectTransform)img.transform;
                    float h = rt.rect.height > 1f ? rt.rect.height : rt.sizeDelta.y;
                    float w = rt.rect.width > 1f ? rt.rect.width : rt.sizeDelta.x;
                    if (sp.border != Vector4.zero) ApplySmartNineSlice(img, h, w);
                }
                else
                {
                    AssetLoader.LoadSpriteAsync(spPath, loaded =>
                    {
                        if (img == null || loaded == null) return;
                        img.sprite = loaded;
                        img.type = Image.Type.Sliced;
                        var rt = (RectTransform)img.transform;
                        float h = rt.rect.height > 1f ? rt.rect.height : rt.sizeDelta.y;
                        float w = rt.rect.width > 1f ? rt.rect.width : rt.sizeDelta.x;
                        if (loaded.border != Vector4.zero) ApplySmartNineSlice(img, h, w);
                    }, battleScoped: false, priority: AssetLoadPriority.Immediate, owner: img);
                }
            }

            Color fg = v == "gold" ? UiTheme.Hex(0x3B1804)
                : (v == "slate" ? UiTheme.Hex(0xE8EFF8) : UiTheme.Hex(0xFFFDF6));
            var titleTr = btn.transform.Find("Title") ?? btn.transform.Find("Row/Title");
            var txt = titleTr != null ? titleTr.GetComponent<Text>() : btn.GetComponentInChildren<Text>(true);
            if (txt != null)
            {
                txt.color = fg;
                txt.font = v != "slate" ? (UiTheme.TitleFont ?? UiTheme.BodyFont) : UiTheme.BodyFont;
                txt.fontStyle = v == "slate" ? FontStyle.Bold : FontStyle.Normal;
                var outline = txt.GetComponent<Outline>();
                if (outline != null) outline.enabled = (v == "jade" || v == "ad");
                var shadow = txt.GetComponent<Shadow>();
                if (shadow != null && shadow != outline) shadow.enabled = (v == "gold");
            }
        }

        public static LiveCountdownLabel AttachCountdown(
            Text target,
            Func<long> remainingMsProvider,
            string prefix = "",
            string suffix = "",
            string endText = "已结束",
            Action onExpired = null)
        {
            if (target == null) return null;
            var cd = target.gameObject.AddComponent<LiveCountdownLabel>();
            cd.Target = target;
            cd.RemainingMsProvider = remainingMsProvider;
            cd.Prefix = prefix ?? "";
            cd.Suffix = suffix ?? "";
            cd.EndText = endText ?? "已结束";
            cd.OnExpired = onExpired;
            cd.TickNow();
            return cd;
        }

        /// <summary>
        /// 1:1 复刻 src/ui/WarmGoldCtaButton.ts（通天塔 / 秘境 / 排行榜主 CTA）：
        /// 使用 tower_btn_cta.png 暖金卷轴底板 + 深棕 #4B3212 书法字（无白描边）。
        /// </summary>
        public static Button CreateWarmGoldCtaButton(
            string name,
            Transform parent,
            string title,
            float width,
            float height,
            Action onClick,
            bool enabled = true,
            int? fontSize = null)
        {
            var ctaPlaceholder = UiSprites.Pill(
                enabled ? UiTheme.Hex(0xD4A244) : UiTheme.Hex(0x526468),
                enabled ? UiTheme.Hex(0xFCE8AF) : UiTheme.Hex(0x7B8D90),
                3.0f);
            var img = CreateSpriteImage(
                name,
                parent,
                "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
                preserveAspect: false,
                raycast: enabled,
                sliced: false,
                placeholderSprite: ctaPlaceholder);
            if (!enabled) img.color = new Color(0.76f, 0.72f, 0.66f, 0.72f);
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(width, height);

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.interactable = enabled;
            if (enabled)
            {
                img.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.78f);
                    onClick?.Invoke();
                });
            }

            int fs = fontSize ?? Mathf.Clamp(Mathf.RoundToInt(height * 0.40f), 32, 44);
            var txt = CreateText("Label", rt, title, fs, enabled ? UiTheme.WarmCtaText : UiTheme.TextDisabled, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            Stretch((RectTransform)txt.transform, 32, 4, 32, 6);
            if (enabled)
            {
                AddOutline(txt, UiTheme.Hex(0x3B1E08), 2.0f);
                AddShadow(txt, new Color(0f, 0f, 0f, 0.40f), 0f, -2f);
            }
            return btn;
        }

        /// <summary>
        /// 1:1 复刻 src/ui/CloseButton.ts：无外框红方块的清雅墨褐 #7A6A52 细线叉号（大方触控区 84×84）。
        /// <summary>
        /// 旗舰雕金翡翠圆牌关闭钮（84×84 触控热区 + 4× 超采 ui_btn_close.png 圆章，彻底替代廉价灰色裸叉）。
        /// </summary>
        public static Button CreateCloseButton(Transform parent, Action onClick)
        {
            var hit = CreateImage("CloseBtn", parent, new Color(0, 0, 0, 0), raycast: true);
            var rt = (RectTransform)hit.transform;
            rt.sizeDelta = new Vector2(84f, 84f);

            var medallionSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_btn_close.png");
            if (medallionSp != null)
            {
                var med = CreateImage("Medallion", rt, Color.white, raycast: false);
                med.sprite = medallionSp;
                med.preserveAspect = true;
                AnchorCenter((RectTransform)med.transform, 0f, 0f, 76f, 76f);
            }
            else
            {
                const float armLen = 36f;
                const float thickness = 5.5f;
                Color ink = UiTheme.TextSub;

                var bar1 = CreateImage("Arm1", rt, ink, raycast: false);
                bar1.sprite = WhiteSprite;
                var r1 = AnchorCenter((RectTransform)bar1.transform, 0f, 0f, armLen, thickness);
                r1.localEulerAngles = new Vector3(0f, 0f, 45f);

                var bar2 = CreateImage("Arm2", rt, ink, raycast: false);
                bar2.sprite = WhiteSprite;
                var r2 = AnchorCenter((RectTransform)bar2.transform, 0f, 0f, armLen, thickness);
                r2.localEulerAngles = new Vector3(0f, 0f, -45f);
            }

            var btn = hit.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            hit.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_back", 0.75f);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>
        /// 1:1 复刻 src/ui/BackButton.ts：72×120（1080 宽下 104×173）垂穗青玉返回钮，以玉环中心 (0.5, 0.396) 对齐顶栏中线。
        /// </summary>
        public static Button CreateBackButton(Transform parent, Action onClick, float? headerCenterY = null)
        {
            float cy = headerCenterY ?? (PortraitViewport.TopSafeInsetDesign + 68f);
            const float sz = 112f;
            float topY = Mathf.Max(PortraitViewport.TopSafeInsetDesign + 4f, cy - sz * 0.5f);

            var hit = CreateImage("BackBtn", parent, new Color(0, 0, 0, 0), raycast: true);
            var rt = AnchorTopLeft((RectTransform)hit.transform, 18f, topY, sz, sz);

            var icon = CreateSpriteImage("Icon", rt, T0BtnBackJadePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            AddShadow(icon, new Color(0.02f, 0.08f, 0.09f, 0.52f), 0f, -5f);
            Stretch((RectTransform)icon.transform);

            var btn = hit.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            hit.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_back", 0.75f);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>
        /// 1:1 复刻 src/ui/NamePlaque.ts：
        /// - modal（modal_title.png）：高 170，宽 662~806，字 63，书法非粗体 + #FFF5DF 柔描边
        /// - scene（scene_title.png）：高 138，宽 547~662，字 49，书法非粗体 + #FFF5DF 柔描边
        /// - banner（text_banner.png）：高 104，宽 461~605，字 35，#3F2408 书法无描边
        /// </summary>
        public static RectTransform CreateNamePlaque(
            string name,
            Transform parent,
            string title,
            string plate = "banner",
            float? width = null,
            float? height = null,
            int? fontSize = null,
            bool disabled = false)
        {
            string path;
            Color textCol;
            Color outlineCol = UiTheme.Hex(0x09161C);
            bool stroke;
            float defW;
            float defH;
            int defFs;
            bool isFlagshipRibbon = false;
            switch (plate)
            {
                case "modal":
                    path = "images/ui/modal/ui_modal_hdr_jade.png";
                    textCol = UiTheme.PlaqueGoldText;
                    outlineCol = UiTheme.Hex(0x07161C);
                    stroke = true;
                    defW = 680f;
                    defH = 152f;
                    defFs = 50;
                    isFlagshipRibbon = true;
                    break;
                case "victory":
                    path = "images/ui/modal/ui_modal_hdr_victory.png";
                    textCol = UiTheme.Hex(0xFFF9DD);
                    outlineCol = UiTheme.Hex(0x3C0A06);
                    stroke = true;
                    defW = 736f;
                    defH = 168f;
                    defFs = 58;
                    isFlagshipRibbon = true;
                    break;
                case "elite":
                    path = "images/ui/modal/ui_modal_hdr_elite.png";
                    textCol = UiTheme.Hex(0xFFF4C8);
                    outlineCol = UiTheme.Hex(0x260509);
                    stroke = true;
                    defW = 680f;
                    defH = 152f;
                    defFs = 50;
                    isFlagshipRibbon = true;
                    break;
                case "scene":
                    path = "subpackages/pkg-scene/images/ui/plaque/scene_title.png";
                    textCol = UiTheme.PlaqueGoldText;
                    stroke = true;
                    defW = 580f;
                    defH = 128f;
                    defFs = 44;
                    break;
                case "title":
                    path = "images/ui/plaque/title.png";
                    textCol = UiTheme.PlaqueGoldText;
                    stroke = true;
                    defW = 580f;
                    defH = 112f;
                    defFs = 40;
                    break;
                default:
                    path = "images/ui/plaque/text_banner.png";
                    textCol = UiTheme.BattlePlaqueText;
                    stroke = false;
                    defW = 530f;
                    defH = 100f;
                    defFs = 34;
                    break;
            }
            float w = width ?? defW;
            float h = height ?? defH;
            int fs = fontSize ?? defFs;

            var plaquePlaceholder = UiSprites.RoundedPanel(
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.94f),
                UiTheme.ChampagneGold,
                22,
                2.8f);
            var img = CreateSpriteImage(name, parent, path, preserveAspect: false, raycast: false, sliced: true, placeholderSprite: plaquePlaceholder);
            if (disabled) img.color = new Color(0.75f, 0.72f, 0.68f, 0.88f);
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(w, h);
            if (img.sprite != null && img.sprite.border != Vector4.zero) ApplySmartNineSlice(img, h, w);

            float padX = isFlagshipRibbon ? Mathf.Min(122f, w * 0.185f) : 48f;
            float padTop = isFlagshipRibbon ? 10f : 8f;
            float padBot = isFlagshipRibbon ? 14f : 8f;
            var txt = CreateText("TitleText", rt, title, fs, disabled ? UiTheme.TextDisabled : textCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            Stretch((RectTransform)txt.transform, padX, padBot, padX, padTop);
            if (stroke)
            {
                AddOutline(txt, outlineCol, 2.3f);
                AddShadow(txt, new Color(0f, 0f, 0f, 0.48f), 0f, -2.5f);
            }
            return rt;
        }

        /// <summary>
        /// 旗舰 4× 超采新国风雕金弹窗主框架（jade=青玉鎏金 / victory=凯旋赤金 / elite=精英朱砂赤金）。
        /// </summary>
        public static Image CreateFlagshipModalFrame(string name, Transform parent, string variant = "jade", bool raycast = true)
        {
            string v = (variant == "victory" || variant == "elite") ? variant : "jade";
            string path = $"images/ui/modal/ui_modal_frame_{v}.png";
            var sp = AssetLoader.LoadSpriteSync(path);
            Image img;
            if (sp != null)
            {
                img = CreateImage(name, parent, Color.white, raycast: raycast);
                img.sprite = sp;
                if (sp.border != Vector4.zero) ApplySmartNineSlice(img);
                else img.type = Image.Type.Simple;
            }
            else
            {
                Color bdr = v == "elite" ? UiTheme.Hex(0xE29A36) : UiTheme.ChampagneGold;
                img = CreateRoundedPanel(name, parent, UiTheme.PanelBg, bdr, 32, 4.2f, raycast: raycast, doubleBorder: true);
            }
            AddShadow(img, new Color(0.03f, 0.08f, 0.11f, 0.56f), 0f, -12f);
            return img;
        }

        /// <summary>
        /// 旗舰 4× 超采内置面板/托盘/卡片（well / porcelain / obsidian / crimson / loot / loot_gold / note_jade）。
        /// </summary>
        public static Image CreateFlagshipPanel(string name, Transform parent, string style, bool raycast = false)
        {
            string path;
            Color fallbackBg;
            Color fallbackBorder;
            switch (style)
            {
                case "well":
                    path = "images/ui/modal/ui_well_porcelain.png";
                    fallbackBg = UiTheme.RankRowBg;
                    fallbackBorder = UiTheme.PanelBorder;
                    break;
                case "obsidian":
                    path = "images/ui/modal/ui_card_obsidian.png";
                    fallbackBg = UiTheme.ObsidianBg;
                    fallbackBorder = UiTheme.ChampagneGold;
                    break;
                case "crimson":
                    path = "images/ui/modal/ui_card_crimson.png";
                    fallbackBg = UiTheme.Hex(0x3A0B14);
                    fallbackBorder = UiTheme.ChampagneGold;
                    break;
                case "loot":
                    path = "images/ui/modal/ui_loot_card.png";
                    fallbackBg = UiTheme.Hex(0xFAF8F1);
                    fallbackBorder = UiTheme.ChampagneGold;
                    break;
                case "loot_gold":
                    path = "images/ui/modal/ui_loot_card_gold.png";
                    fallbackBg = UiTheme.Hex(0xFBF0CA);
                    fallbackBorder = UiTheme.Gold;
                    break;
                case "note_jade":
                    path = "images/ui/modal/ui_note_jade.png";
                    fallbackBg = UiTheme.Hex(0xE4EFEA);
                    fallbackBorder = UiTheme.Hex(0x8CC4B2);
                    break;
                default:
                    path = "images/ui/modal/ui_card_porcelain.png";
                    fallbackBg = UiTheme.Hex(0xFAF6EB);
                    fallbackBorder = UiTheme.PanelBorderSoft;
                    break;
            }

            var sp = AssetLoader.LoadSpriteSync(path);
            if (sp != null)
            {
                var img = CreateImage(name, parent, Color.white, raycast: raycast);
                img.sprite = sp;
                if (sp.border != Vector4.zero) ApplySmartNineSlice(img);
                else img.type = Image.Type.Simple;
                return img;
            }
            return CreateRoundedPanel(name, parent, fallbackBg, fallbackBorder, 20, 2.4f, raycast: raycast);
        }

        /// <summary>
        /// 旗舰对称鎏金菱晶分隔饰纹（640×32，preserveAspect=true 零畸变）。
        /// </summary>
        public static Image CreateGoldDivider(string name, Transform parent)
        {
            var sp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_divider_gold.png");
            if (sp != null)
            {
                var img = CreateImage(name, parent, Color.white, raycast: false);
                img.sprite = sp;
                img.preserveAspect = true;
                return img;
            }
            return CreateImage(name, parent, UiTheme.Hex(0xC5B38B, 0.72f), raycast: false);
        }

        /// <summary>
        /// 1:1 复刻 src/ui/ProgressBar.ts（带 progress_frame.png 雕花外框）：
        /// 用于体力弹窗、召唤保底条、召唤对比条。
        /// </summary>
        public static RectTransform CreateFramedProgressBar(
            string name,
            Transform parent,
            float width,
            float height,
            float ratio,
            Color fillColor,
            out Image fillImage)
        {
            var root = CreateRect(name, parent);
            root.sizeDelta = new Vector2(width, height);

            // 九宫格端头按高度 1:1 渲染（~0.88×height），内槽紧贴雕花内沿无缝隙
            float insetX = Mathf.Min(width * 0.25f, Mathf.Max(22f, height * 0.88f));
            float insetY = Mathf.Max(5f, height * 0.14f);

            var track = CreatePill("Track", root, UiTheme.Hex(0x3D2E20, 0.22f), Color.clear, 0f);
            Stretch((RectTransform)track.transform, insetX, insetY, insetX, insetY);

            var fillClip = CreateRect("FillClip", root);
            Stretch(fillClip, insetX + 2f, insetY + 2f, insetX + 2f, insetY + 2f);

            fillImage = CreateFilledImage("Fill", fillClip, fillColor, Mathf.Clamp01(ratio));
            Stretch((RectTransform)fillImage.transform);
            var crystalSp = AssetLoader.LoadSpriteSync(UiEnergyBar.FillCrystalPath);
            if (crystalSp != null)
            {
                fillImage.sprite = crystalSp;
            }
            var glassSp = AssetLoader.LoadSpriteSync(UiEnergyBar.FillGlassPath);
            if (glassSp != null)
            {
                var glass = CreateImage("Glass", fillImage.transform, new Color(1f, 1f, 1f, 0.72f));
                glass.sprite = glassSp;
                glass.type = Image.Type.Sliced;
                Stretch((RectTransform)glass.transform);
            }

            var frame = CreateSpriteImage("Frame", root, "images/ui/bar/progress_frame.png", preserveAspect: false, sliced: true);
            Stretch((RectTransform)frame.transform);
            ApplySmartNineSlice(frame, height, width);

            return root;
        }

        /// <summary>1:1 复刻 SettingsPanel.ts 音量滑条（标签 + % + 圆钮 -/+ + 连续可拖轨道 + 奶油金边圆钮）。</summary>
        public static UiDragSlider CreateVolumeSlider(
            string name,
            Transform parent,
            string label,
            float initialValue,
            Action<float> onChanged,
            bool previewSfx = false)
        {
            const float sliderW = 432f;
            const float sliderH = 44f;
            const float knobD = 54f;

            var root = CreateRect(name, parent);
            root.sizeDelta = new Vector2(680f, 132f);

            var title = CreateText("Label", root, label, 38, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            AnchorTopLeft((RectTransform)title.transform, 38f, 4f, 240f, 46f);

            var pct = CreateText("Pct", root, $"{Mathf.RoundToInt(initialValue * 100f)}%", 34, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
            AnchorTopRight((RectTransform)pct.transform, 38f, 4f, 150f, 46f);

            // 轨道宿主（放宽竖向热区方便手指拖动）
            var hitArea = CreateImage("TrackHit", root, new Color(0, 0, 0, 0), raycast: true);
            var hrt = AnchorBottom((RectTransform)hitArea.transform, 6f, sliderW + 24f, 84f);

            var trackImg = CreatePill("TrackBg", hrt, UiTheme.TrackBg, UiTheme.PanelBorderSoft, 1.8f);
            var trt = AnchorCenter((RectTransform)trackImg.transform, 0f, 0f, sliderW, sliderH);

            var fillImg = CreatePill("TrackFill", trt, UiTheme.TrackFill, Color.clear, 0f);
            var frt = (RectTransform)fillImg.transform;
            frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
            frt.pivot = new Vector2(0f, 0.5f);
            frt.anchoredPosition = Vector2.zero;
            frt.sizeDelta = new Vector2(sliderW * Mathf.Clamp01(initialValue), sliderH);

            var knobOuter = CreateImage("Knob", trt, Color.white);
            knobOuter.sprite = UiSprites.Circle(UiTheme.Hex(0xFFF6E4), UiTheme.PanelBorder, 4f, 64);
            var krt = AnchorCenter((RectTransform)knobOuter.transform, 0f, 0f, knobD, knobD);
            var knobDot = CreateImage("Dot", krt, Color.white);
            knobDot.sprite = UiSprites.Circle(UiTheme.TrackFill, Color.clear, 0f, 32);
            AnchorCenter((RectTransform)knobDot.transform, 0f, 0f, 16f, 16f);

            var slider = hitArea.gameObject.AddComponent<UiDragSlider>();
            slider.TrackRect = trt;
            slider.FillImage = fillImg;
            slider.KnobRect = krt;
            slider.PctText = pct;
            slider.OnChanged = onChanged;
            slider.PreviewSfx = previewSfx;
            slider.SetValue(initialValue, notify: false);

            // 左右圆角 − / + 5% 步进按钮
            Action<string, float, Action> addStepBtn = (sym, xOff, cb) =>
            {
                var bg = CreateImage("Step_" + sym, root, Color.white, raycast: true);
                bg.sprite = UiSprites.Circle(UiTheme.PanelBg, UiTheme.PanelBorder, 3f, 64);
                var brt = AnchorBottom((RectTransform)bg.transform, 18f, 60f, 60f, xOff);
                var t = CreateText("T", brt, sym, 40, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                Stretch((RectTransform)t.transform);
                var b = bg.gameObject.AddComponent<Button>();
                b.targetGraphic = bg;
                b.transition = Selectable.Transition.None;
                bg.gameObject.AddComponent<PressScaleFeedback>();
                b.onClick.AddListener(() => cb());
            };

            addStepBtn("−", -(sliderW * 0.5f + 56f), () =>
            {
                slider.SetValue(slider.Value - 0.05f, notify: true);
                if (previewSfx) AudioManager.PlaySfx("ui_click", 0.75f);
            });
            addStepBtn("+", sliderW * 0.5f + 56f, () =>
            {
                slider.SetValue(slider.Value + 0.05f, notify: true);
                if (previewSfx) AudioManager.PlaySfx("ui_click", 0.75f);
            });

            return slider;
        }

        /// <summary>斜盖绿色「已领取」印章（rot = -16°，1:1 对齐 CheckinPanel / DailyQuestPanel）。</summary>
        public static RectTransform CreateClaimedStamp(Transform parent, string label = "已领取", float width = 148f, float height = 54f)
        {
            var stamp = CreateRoundedPanel("ClaimedStamp", parent, new Color(0.85f, 0.94f, 0.82f, 0.86f), UiTheme.Hex(0x5A9A4A), 12, 3.5f);
            var rt = (RectTransform)stamp.transform;
            rt.sizeDelta = new Vector2(width, height);
            rt.localEulerAngles = new Vector3(0f, 0f, 16f);
            var txt = CreateText("Lbl", rt, label, 34, UiTheme.Hex(0x3D7A36), TextAnchor.MiddleCenter, false, true);
            Stretch((RectTransform)txt.transform);
            return rt;
        }

        /// <summary>用真实 Q 版星标贴图（battle_pet_star.png）渲染一排星级。</summary>
        public static RectTransform CreateStarRow(Transform parent, int stars, int maxStars = 3, float starSize = 32f, float gap = 5f, bool darkBg = false)
        {
            var row = CreateRect("StarRow", parent);
            float totalW = maxStars * starSize + Mathf.Max(0, maxStars - 1) * gap;
            row.sizeDelta = new Vector2(totalW, starSize);
            var starSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_pet_star.png");
            float startX = -totalW * 0.5f + starSize * 0.5f;
            Color dimCol = darkBg ? new Color(0.62f, 0.72f, 0.74f, 0.52f) : new Color(0.22f, 0.19f, 0.16f, 0.45f);
            for (int i = 0; i < maxStars; i++)
            {
                bool lit = i < stars;
                if (starSp != null)
                {
                    var img = CreateImage($"Star_{i}", row, lit ? Color.white : dimCol);
                    img.sprite = starSp;
                    img.preserveAspect = true;
                    AnchorCenter((RectTransform)img.transform, startX + i * (starSize + gap), 0f, starSize, starSize);
                }
                else
                {
                    var t = CreateText($"Star_{i}", row, lit ? "★" : "☆", Mathf.RoundToInt(starSize), lit ? UiTheme.Hex(0xFFE066) : UiTheme.TextSub);
                    AnchorCenter((RectTransform)t.transform, startX + i * (starSize + gap), 0f, starSize, starSize);
                }
            }
            return row;
        }

        public static void ShowToast(string message, float duration = 1.85f)
        {
            UiTooltipKit.ShowToast(message, duration);
        }

        // ═══════════ 统一零缺陷滚动容器 & 1:1 线上组件工厂 ═══════════

        /// <summary>
        /// 创建标准单列竖向滚动视图（彻底根治：视口无射线无法拖动、Content 默认 +100px 宽溢出裁切、childControlHeight=false 重叠塌陷）。
        /// </summary>
        public static (ScrollRect scrollRect, RectTransform scrollRt, RectTransform contentRt) CreateVerticalScrollView(
            string name,
            Transform parent,
            float left,
            float bottom,
            float right,
            float top,
            float spacing = 18f,
            RectOffset padding = null)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(ScrollViewAutoRefit));
            scrollGo.transform.SetParent(parent, false);
            var hitImg = scrollGo.GetComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;
            var scrollRt = Stretch((RectTransform)scrollGo.transform, left, bottom, right, top);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollRt, false);
            var cImg = contentGo.GetComponent<Image>();
            cImg.color = new Color(0f, 0f, 0f, 0f);
            cImg.raycastTarget = true;

            var contentRt = (RectTransform)contentGo.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = spacing;
            vlg.padding = padding ?? new RectOffset(0, 0, 8, 28);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = ConfigureVerticalScrollRect(scrollGo, scrollRt, contentRt);
            return (sr, scrollRt, contentRt);
        }

        /// <summary>
        /// 创建标准网格竖向滚动视图（网格严格水平居中 UpperCenter，视口全区可拖可滚轮，Content 零溢出）。
        /// </summary>
        public static (ScrollRect scrollRect, RectTransform scrollRt, RectTransform contentRt) CreateGridScrollView(
            string name,
            Transform parent,
            float left,
            float bottom,
            float right,
            float top,
            int columns,
            Vector2 cellSize,
            Vector2 spacing,
            RectOffset padding = null)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect), typeof(ScrollViewAutoRefit));
            scrollGo.transform.SetParent(parent, false);
            var hitImg = scrollGo.GetComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;
            var scrollRt = Stretch((RectTransform)scrollGo.transform, left, bottom, right, top);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(Image), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            contentGo.transform.SetParent(scrollRt, false);
            var cImg = contentGo.GetComponent<Image>();
            cImg.color = new Color(0f, 0f, 0f, 0f);
            cImg.raycastTarget = true;

            var contentRt = (RectTransform)contentGo.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = Vector2.zero;

            var grid = contentGo.GetComponent<GridLayoutGroup>();
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = Mathf.Max(1, columns);
            grid.cellSize = cellSize;
            grid.spacing = spacing;
            grid.padding = padding ?? new RectOffset(0, 0, 8, 28);
            grid.childAlignment = TextAnchor.UpperCenter;

            var fitter = contentGo.GetComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var sr = ConfigureVerticalScrollRect(scrollGo, scrollRt, contentRt);
            return (sr, scrollRt, contentRt);
        }

        /// <summary>
        /// 创建零 LayoutGroup / 零 ContentSizeFitter / 零 ForceRebuildLayoutImmediate 的高性能手动定位滚动视图：
        /// 由调用方直接计算精确 contentHeight 并用 AnchorTopLeft 放置子项，配合分帧实例化彻底消除百张卡片点击瞬间 1~2s 卡顿。
        /// </summary>
        public static (ScrollRect scrollRect, RectTransform scrollRt, RectTransform contentRt) CreateManualScrollView(
            string name,
            Transform parent,
            float left,
            float bottom,
            float right,
            float top,
            float contentHeight)
        {
            var scrollGo = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            scrollGo.transform.SetParent(parent, false);
            var hitImg = scrollGo.GetComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f);
            hitImg.raycastTarget = true;
            var scrollRt = Stretch((RectTransform)scrollGo.transform, left, bottom, right, top);

            var contentGo = new GameObject("Content", typeof(RectTransform), typeof(Image));
            contentGo.transform.SetParent(scrollRt, false);
            var cImg = contentGo.GetComponent<Image>();
            cImg.color = new Color(0f, 0f, 0f, 0f);
            cImg.raycastTarget = true;

            var contentRt = (RectTransform)contentGo.transform;
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, Mathf.Max(1f, contentHeight));

            var sr = ConfigureVerticalScrollRect(scrollGo, scrollRt, contentRt);
            sr.StopMovement();
            sr.verticalNormalizedPosition = 1f;
            return (sr, scrollRt, contentRt);
        }

        private static ScrollRect ConfigureVerticalScrollRect(GameObject scrollGo, RectTransform scrollRt, RectTransform contentRt)
        {
            var sr = scrollGo.GetComponent<ScrollRect>();
            sr.viewport = scrollRt;
            sr.content = contentRt;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Elastic;
            sr.elasticity = 0.08f;
            sr.inertia = true;
            sr.decelerationRate = 0.135f;
            sr.scrollSensitivity = 48f;

            var refit = scrollGo.GetComponent<ScrollViewAutoRefit>();
            if (refit != null)
            {
                refit.ScrollRect = sr;
                refit.Content = contentRt;
            }
            return sr;
        }

        /// <summary>设置竖向滚动子项高度（同时写 LayoutElement 与 RectTransform，保证任何时机都零塌陷）。</summary>
        public static LayoutElement SetLayoutHeight(Component target, float height)
        {
            var rt = (RectTransform)target.transform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
            var le = target.GetComponent<LayoutElement>();
            if (le == null) le = target.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleHeight = 0f;
            return le;
        }

        /// <summary>跨整树重建还原滚动位置时使用的快照。</summary>
        public struct ScrollStateSnapshot
        {
            public bool Valid;
            public string ScrollName;
            public float ContentY;
        }

        /// <summary>纯数学计算安全裁剪后的竖向像素滚动位置（委托 ScrollMath，供全游与无头单元测试共享）。</summary>
        public static float ComputeClampedScrollY(float savedContentY, float contentHeight, float viewportHeight) =>
            Gameplay.ScrollMath.ComputeClampedScrollY(savedContentY, contentHeight, viewportHeight);

        /// <summary>按当前视口滚动偏移与行步进计算应优先同步构建的网格索引区间 [start, endExclusive)，避免深滚还原时出现空白闪烁。</summary>
        public static (int startIndex, int endExclusive) ComputeVisibleGridRange(
            float scrollY,
            float viewportHeight,
            float padTop,
            float rowHeight,
            float rowGap,
            int cols,
            int totalCount,
            int minSyncCount = 12) =>
            Gameplay.ScrollMath.ComputeVisibleGridRange(scrollY, viewportHeight, padTop, rowHeight, rowGap, cols, totalCount, minSyncCount);

        /// <summary>采集指定 ScrollRect 当前的竖向像素滚动偏移（无效返回 null）。</summary>
        public static float? CaptureScrollY(ScrollRect sr)
        {
            if (sr == null || sr.content == null) return null;
            return Mathf.Max(0f, sr.content.anchoredPosition.y);
        }

        /// <summary>采集容器内第一个活跃竖向 ScrollRect 的滚动位置快照（供 ModalOverlays 等整树重建弹窗自动保位）。</summary>
        public static ScrollStateSnapshot CaptureFirstScrollState(Transform root)
        {
            if (root == null) return default;
            var scrolls = root.GetComponentsInChildren<ScrollRect>(includeInactive: false);
            for (int i = 0; i < scrolls.Length; i++)
            {
                var sr = scrolls[i];
                if (sr == null || !sr.vertical || sr.content == null) continue;
                return new ScrollStateSnapshot
                {
                    Valid = true,
                    ScrollName = sr.gameObject.name,
                    ContentY = Mathf.Max(0f, sr.content.anchoredPosition.y),
                };
            }
            return default;
        }

        /// <summary>向重建后的容器还原滚动快照（优先匹配同名 ScrollRect，其次首个竖向 ScrollRect）。</summary>
        public static bool RestoreScrollState(Transform root, ScrollStateSnapshot snapshot)
        {
            if (!snapshot.Valid || root == null) return false;
            var scrolls = root.GetComponentsInChildren<ScrollRect>(includeInactive: false);
            ScrollRect target = null;
            for (int i = 0; i < scrolls.Length; i++)
            {
                var sr = scrolls[i];
                if (sr == null || !sr.vertical || sr.content == null) continue;
                if (!string.IsNullOrEmpty(snapshot.ScrollName) && sr.gameObject.name == snapshot.ScrollName)
                {
                    target = sr;
                    break;
                }
                if (target == null) target = sr;
            }
            if (target == null) return false;
            RestoreVerticalScrollY(target, snapshot.ContentY);
            return true;
        }

        /// <summary>精确还原任意竖向 ScrollRect（自动布局或手动布局均可）至指定像素偏移，并同步唤醒视口内懒加载立绘。</summary>
        public static void RestoreVerticalScrollY(ScrollRect sr, float savedContentY)
        {
            if (sr == null || sr.content == null) return;
            var refit = sr.GetComponent<ScrollViewAutoRefit>();
            if (refit != null)
            {
                refit.RebuildAndRestore(savedContentY, keepPendingForStart: true);
                return;
            }
            Canvas.ForceUpdateCanvases();
            ApplyClampedScrollY(sr, savedContentY);
            NotifyLazySpritesIn(sr);
        }

        /// <summary>把 ScrollRect.content 精确夹紧并定位到目标像素偏移，清零残余惯性速度。</summary>
        public static void ApplyClampedScrollY(ScrollRect sr, float savedContentY)
        {
            if (sr == null || sr.content == null) return;
            var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
            float contentH = Mathf.Max(sr.content.rect.height, sr.content.sizeDelta.y);
            float viewportH = vp != null ? Mathf.Max(0f, vp.rect.height) : 0f;
            float clampedY = ComputeClampedScrollY(savedContentY, contentH, viewportH);
            sr.StopMovement();
            var pos = sr.content.anchoredPosition;
            sr.content.anchoredPosition = new Vector2(pos.x, clampedY);
        }

        /// <summary>滚动位置程序化还原后，立即触发视口内所有懒加载立绘的可见性检测，避免短暂空白。</summary>
        public static void NotifyLazySpritesIn(ScrollRect sr)
        {
            if (sr == null || sr.content == null) return;
            var lazies = sr.content.GetComponentsInChildren<ViewportLazySprite>(includeInactive: false);
            for (int i = 0; i < lazies.Length; i++)
            {
                lazies[i]?.ForceCheckVisibility();
            }
        }

        /// <summary>填充完滚动项后立即刷新布局；传 restoreContentY 时保位不归顶，否则按 snapToTop 归顶。</summary>
        public static void FinalizeScrollLayout(ScrollRect sr, bool snapToTop = true, float? restoreContentY = null)
        {
            if (sr == null || sr.content == null) return;
            if (restoreContentY.HasValue)
            {
                RestoreVerticalScrollY(sr, restoreContentY.Value);
                return;
            }
            var refit = sr.GetComponent<ScrollViewAutoRefit>();
            if (refit != null)
            {
                refit.Rebuild(snapToTop);
                return;
            }
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(sr.content);
            if (snapToTop)
            {
                sr.StopMovement();
                sr.verticalNormalizedPosition = 1f;
                var pos = sr.content.anchoredPosition;
                sr.content.anchoredPosition = new Vector2(pos.x, 0f);
            }
        }

        /// <summary>为滚动列表内的卡片/按钮挂载防误触点击组件（不截获拖拽事件）。</summary>
        public static ScrollSafeClickable AttachScrollSafeClick(GameObject go, Action onClick, bool pressScale = true, bool playSfx = true)
        {
            var c = go.GetComponent<ScrollSafeClickable>();
            if (c == null) c = go.AddComponent<ScrollSafeClickable>();
            c.OnClick = onClick;
            c.PressScale = pressScale;
            c.PlayClickSfx = playSfx;
            return c;
        }

        /// <summary>T0 雕金圆徽纯职业图标（输出双剑 / 坦克巨盾 / 治疗圣莲十字 / 辅助灵星），与五行属性珠成对置于卡片右下角。</summary>
        public static RectTransform CreateRoleIcon(Transform parent, string role, float size = 40f, float alpha = 1f)
        {
            var img = CreateSpriteImage("RoleIcon", parent, AssetLoader.RoleIconPath(role), preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            if (alpha < 0.999f) img.color = new Color(1f, 1f, 1f, alpha);
            AddShadow(img, new Color(0.03f, 0.06f, 0.07f, 0.56f * alpha), 0f, -2f);
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(size, size);
            return rt;
        }

        /// <summary>T0 实体雕花「克制」鎏金铭牌（零程序胶囊，用于编队卡片顶框居中及商城克制推荐）。</summary>
        public static RectTransform CreateCounterTag(Transform parent, float width = 94f, float height = 34f, string text = "克制")
        {
            var bg = CreateT0Panel("CounterTag", parent, T0MiniBtnGoldPath, raycast: false, targetW: width, targetH: height);
            AddShadow(bg, new Color(0.08f, 0.04f, 0.01f, 0.60f), 0f, -2f);
            var rt = (RectTransform)bg.transform;
            rt.sizeDelta = new Vector2(width, height);
            var txt = CreateText("T", rt, text, 30, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
            Stretch((RectTransform)txt.transform, 6, 0, 6, 0);
            AddOutline(txt, UiTheme.Hex(0x4A2204, 0.98f), 2.0f);
            return rt;
        }

        /// <summary>T0 实体雕花「图标 + 定位名」复合徽章（弹窗/详情页使用，100% 消除程序胶囊并让玩家自然认识 4 枚职业圆徽）。</summary>
        public static RectTransform CreateRoleBadge(Transform parent, string role, float height = 44f, int fontSize = 30, float alpha = 1f)
        {
            string label;
            Color tint;
            switch (role)
            {
                case "healer":
                    label = "治疗";
                    tint = new Color(0.84f, 1.00f, 0.90f, alpha);
                    break;
                case "tank":
                    label = "坦克";
                    tint = new Color(0.80f, 0.92f, 1.00f, alpha);
                    break;
                case "support":
                    label = "辅助";
                    tint = new Color(0.92f, 0.84f, 1.00f, alpha);
                    break;
                default:
                    label = "输出";
                    tint = new Color(1.00f, 0.90f, 0.82f, alpha);
                    break;
            }
            float iconSz = Mathf.Clamp(height - 8f, 26f, 38f);
            float w = Mathf.Max(height * 2.55f, iconSz + label.Length * fontSize * 1.02f + 26f);
            var bg = CreateT0Panel("RoleBadge", parent, T0MiniBtnJadePath, raycast: false, tint: tint, targetW: w, targetH: height);
            var rt = (RectTransform)bg.transform;
            rt.sizeDelta = new Vector2(w, height);

            var ic = CreateSpriteImage("RoleIc", rt, AssetLoader.RoleIconPath(role), preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            if (alpha < 0.999f) ic.color = new Color(1f, 1f, 1f, alpha);
            var icRt = (RectTransform)ic.transform;
            icRt.anchorMin = icRt.anchorMax = new Vector2(0f, 0.5f);
            icRt.pivot = new Vector2(0f, 0.5f);
            icRt.anchoredPosition = new Vector2(8f, 0f);
            icRt.sizeDelta = new Vector2(iconSz, iconSz);

            var txt = CreateText("L", rt, label, fontSize, new Color(1f, 0.99f, 0.94f, alpha), TextAnchor.MiddleCenter, false, true);
            Stretch((RectTransform)txt.transform, iconSz + 10f, 0f, 8f, 0f);
            AddOutline(txt, UiTheme.Hex(0x0B201B, 0.94f * alpha), 1.8f);
            return rt;
        }

        /// <summary>全游统一 T0 六棱雕金宝石品级徽章（UR / SSR / SR / R 外轮廓 100% 统一，大小屏等比锐利）。</summary>
        public static RectTransform CreateRarityBadge(Transform parent, int rarity, float targetHeight)
        {
            var sp = AssetLoader.LoadSpriteSync(AssetLoader.RarityBadgePath(rarity));
            float w = targetHeight;
            if (sp != null && sp.rect.height > 1f)
            {
                w = targetHeight * (sp.rect.width / sp.rect.height);
            }
            var img = CreateSpriteImage("RarityBadge", parent, AssetLoader.RarityBadgePath(rarity), preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            var rt = (RectTransform)img.transform;
            rt.sizeDelta = new Vector2(w, targetHeight);
            return rt;
        }

        /// <summary>1:1 复刻 src/ui/SkillIcon.ts makeSkillIcon：正圆技能图标（锁定态灰显叠白锁）。</summary>
        public static RectTransform CreateSkillCircleIcon(
            Transform parent,
            string spritePath,
            float size,
            bool locked = false,
            Color? fallbackFill = null,
            string fallbackGlyph = null)
        {
            var root = CreateRect("SkillIcon", parent);
            root.sizeDelta = new Vector2(size, size);

            var sp = !string.IsNullOrEmpty(spritePath) ? AssetLoader.LoadSpriteSync(spritePath) : null;
            if (sp != null)
            {
                // 圆形底框 + 技能图
                var rim = CreateImage("Rim", root, Color.white);
                rim.sprite = UiSprites.Circle(UiTheme.Hex(0x2B2016), locked ? UiTheme.Hex(0xB0B0B0) : UiTheme.PanelBorder, 3f, 96);
                Stretch((RectTransform)rim.transform);

                var ic = CreateImage("Art", root, locked ? new Color(0.55f, 0.55f, 0.55f, 0.72f) : Color.white);
                ic.sprite = sp;
                ic.preserveAspect = true;
                Stretch((RectTransform)ic.transform, 3, 3, 3, 3);
            }
            else
            {
                Color bg = fallbackFill ?? (locked ? UiTheme.Hex(0x8A8A8A) : UiTheme.PanelBgAlt);
                if (locked) bg.a = 0.75f;
                var circle = CreateImage("Circle", root, Color.white);
                circle.sprite = UiSprites.Circle(bg, locked ? UiTheme.Hex(0xB0B0B0) : UiTheme.PanelBorder, 3.5f, 96);
                Stretch((RectTransform)circle.transform);
                if (!string.IsNullOrEmpty(fallbackGlyph))
                {
                    var g = CreateText("Glyph", root, fallbackGlyph.Substring(0, 1),
                        Mathf.RoundToInt(size * (locked ? 0.36f : 0.42f)),
                        locked ? new Color(0.86f, 0.86f, 0.86f, 0.65f) : Color.white,
                        TextAnchor.MiddleCenter, false, true);
                    Stretch((RectTransform)g.transform);
                }
            }

            if (locked)
            {
                var lockImg = CreateImage("Lock", root, new Color(1f, 1f, 1f, 0.92f));
                lockImg.sprite = UiSprites.PadlockIcon();
                AnchorCenter((RectTransform)lockImg.transform, 0f, 0f, size * 0.54f, size * 0.54f);
            }
            return root;
        }

        /// <summary>1:1 复刻 skinShowcase.ts makeMoonStage：靛蓝夜幕 + 满月 + 旋转射线光环 + 闪烁星点 + 银双框。</summary>
        public static (RectTransform root, RectTransform artRoot) CreateMoonStage(
            Transform parent,
            float width,
            float height,
            int radius = 32,
            bool rich = false)
        {
            var bg = CreateRoundedPanel("MoonStage", parent, UiTheme.Hex(0x1B2150), UiTheme.Hex(0xD7DEEF), radius, 4f, doubleBorder: false);
            var root = (RectTransform)bg.transform;
            root.sizeDelta = new Vector2(width, height);

            var clipGo = new GameObject("Clip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(root, false);
            var clipRt = Stretch((RectTransform)clipGo.transform, 4, 4, 4, 4);

            // 中央靛蓝抬亮光晕 + 脚底柔影
            var lift = CreateImage("Lift", clipRt, Color.white);
            lift.sprite = UiSprites.Circle(UiTheme.Hex(0x34437F, 0.55f), Color.clear, 0f, 128);
            AnchorCenter((RectTransform)lift.transform, 0f, height * 0.08f, width * 0.92f, height * 0.76f);

            var floor = CreateImage("Floor", clipRt, Color.white);
            floor.sprite = UiSprites.Circle(UiTheme.Hex(0x34437F, 0.38f), Color.clear, 0f, 64);
            AnchorCenter((RectTransform)floor.transform, 0f, -height * 0.36f, width * 0.82f, height * 0.16f);

            // 右上满月（三层柔辉）
            float moonX = width * 0.26f;
            float moonY = height * 0.33f;
            float moonD = Mathf.Max(44f, Mathf.Min(width, height) * 0.20f);
            var moonHalo2 = CreateImage("MoonH2", clipRt, Color.white);
            moonHalo2.sprite = UiSprites.Circle(UiTheme.Hex(0xF5F1DC, 0.12f), Color.clear, 0f, 64);
            AnchorCenter((RectTransform)moonHalo2.transform, moonX, moonY, moonD * 2.0f, moonD * 2.0f);

            var moonHalo1 = CreateImage("MoonH1", clipRt, Color.white);
            moonHalo1.sprite = UiSprites.Circle(UiTheme.Hex(0xF5F1DC, 0.24f), Color.clear, 0f, 64);
            AnchorCenter((RectTransform)moonHalo1.transform, moonX, moonY, moonD * 1.45f, moonD * 1.45f);

            var moonCore = CreateImage("Moon", clipRt, Color.white);
            moonCore.sprite = UiSprites.Circle(UiTheme.Hex(0xF5F1DC, 0.95f), Color.clear, 0f, 64);
            AnchorCenter((RectTransform)moonCore.transform, moonX, moonY, moonD, moonD);

            // 旋转射线 & 光环
            float glowD = Mathf.Min(width, height) * 0.98f;
            var rays = CreateSpriteImage("Rays", clipRt, "subpackages/pkg-scene/images/ui/fx/fx_gacha_rays.png", preserveAspect: true);
            rays.color = UiTheme.Hex(0xBCD0FF, rich ? 0.38f : 0.32f);
            var raysRt = AnchorCenter((RectTransform)rays.transform, 0f, height * 0.03f, glowD, glowD);

            float ringD = Mathf.Min(width, height) * 0.86f;
            var ring = CreateSpriteImage("Ring", clipRt, "subpackages/pkg-fx/images/ui/fx/fx_aura_ring.png", preserveAspect: true);
            ring.color = UiTheme.Hex(0xBCD0FF, 0.50f);
            var ringRt = AnchorCenter((RectTransform)ring.transform, 0f, height * 0.03f, ringD, ringD);

            // 交替闪烁星点 A/B
            var starsAGo = new GameObject("StarsA", typeof(RectTransform), typeof(CanvasGroup));
            starsAGo.transform.SetParent(clipRt, false);
            var starsARt = Stretch((RectTransform)starsAGo.transform);
            var starsBGo = new GameObject("StarsB", typeof(RectTransform), typeof(CanvasGroup));
            starsBGo.transform.SetParent(clipRt, false);
            var starsBRt = Stretch((RectTransform)starsBGo.transform);

            int starCount = rich ? 18 : 10;
            for (int i = 0; i < starCount; i++)
            {
                float sx = (((i * 97) % 100) / 100f - 0.5f) * width * 0.86f;
                float sy = (((i * 61 + 23) % 100) / 100f - 0.5f) * height * 0.84f;
                float sz = (5f + (i * 7) % 8);
                var host = (i % 2 == 0) ? starsARt : starsBRt;
                var dot = CreateImage($"S{i}", host, Color.white);
                dot.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 16);
                AnchorCenter((RectTransform)dot.transform, sx, sy, sz, sz);
            }

            // 角色立绘容器
            var artRoot = CreateRect("ArtRoot", clipRt);
            Stretch(artRoot);

            // 内细银边
            var innerFrame = CreateRoundedPanel("InnerRim", root, Color.clear, UiTheme.Hex(0xD7DEEF, 0.48f), Mathf.Max(8, radius - 6), 2f);
            Stretch((RectTransform)innerFrame.transform, 6, 6, 6, 6);

            var anim = root.gameObject.AddComponent<MoonStageAnimator>();
            anim.Rays = raysRt;
            anim.Ring = ringRt;
            anim.RingImage = ring;
            anim.StarsA = starsAGo.GetComponent<CanvasGroup>();
            anim.StarsB = starsBGo.GetComponent<CanvasGroup>();
            anim.ArtRoot = artRoot;

            return (root, artRoot);
        }

        /// <summary>1:1 复刻 PetDetailScene / skinShowcase makeWarmStage：暖金奶油亮底 + 椭圆背光 + 脚影 + 双金框。</summary>
        public static (RectTransform root, RectTransform artRoot) CreateWarmStage(
            Transform parent,
            float width,
            float height,
            int radius = 32)
        {
            var bg = CreateRoundedPanel("WarmStage", parent, UiTheme.Hex(0xF5E8D0), UiTheme.Hex(0xD9B26A), radius, 7f, doubleBorder: false);
            var root = (RectTransform)bg.transform;
            root.sizeDelta = new Vector2(width, height);

            var clipGo = new GameObject("Clip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(root, false);
            var clipRt = Stretch((RectTransform)clipGo.transform, 7, 7, 7, 7);

            // 中央暖白椭圆背光
            var glow = CreateImage("CenterGlow", clipRt, Color.white);
            glow.sprite = UiSprites.Circle(UiTheme.Hex(0xFFF6E2, 0.92f), Color.clear, 0f, 128);
            AnchorCenter((RectTransform)glow.transform, 0f, height * 0.06f, width * 0.82f, height * 0.84f);

            // 脚下柔影
            var floor = CreateImage("FloorShadow", clipRt, Color.white);
            floor.sprite = UiSprites.Circle(UiTheme.Hex(0xE8D3AD, 0.65f), Color.clear, 0f, 64);
            AnchorCenter((RectTransform)floor.transform, 0f, -height * 0.28f, width * 0.68f, height * 0.12f);

            var artRoot = CreateRect("ArtRoot", clipRt);
            Stretch(artRoot);

            // 内浅金细框
            var innerRim = CreateRoundedPanel("InnerRim", root, Color.clear, UiTheme.Hex(0xFFF1CF, 0.85f), Mathf.Max(8, radius - 8), 2.5f);
            Stretch((RectTransform)innerRim.transform, 10, 10, 10, 10);

            return (root, artRoot);
        }

        /// <summary>1:1 复刻 skinShowcase.ts makeLimitedTag：朱红底 + 金边「限定」标签。</summary>
        public static RectTransform CreateLimitedTag(Transform parent, string label = "限定", int fontSize = 30)
        {
            float w = Mathf.Max(110f, label.Length * fontSize * 1.12f + 38f);
            float h = 52f;
            var bg = CreateRoundedPanel("LimitedTag", parent, UiTheme.Hex(0xC8463A), UiTheme.Hex(0xF0CF7A), 14, 2.6f);
            var rt = (RectTransform)bg.transform;
            rt.sizeDelta = new Vector2(w, h);
            var txt = CreateText("T", rt, label, fontSize, Color.white, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            Stretch((RectTransform)txt.transform, 8, 2, 8, 2);
            return rt;
        }

        /// <summary>平滑线性胶囊进度条（无外框，供详情经验条与三维属性条复用）。</summary>
        public static (RectTransform root, Image fillImg) CreateLinearProgressBar(
            Transform parent,
            float width,
            float height,
            float ratio,
            Color fillColor,
            Color? trackColor = null)
        {
            var bg = CreatePill("ProgressBar", parent, trackColor ?? UiTheme.Hex(0xE8DCC4), UiTheme.Hex(0xC9A063, 0.45f), 1.6f);
            var rt = (RectTransform)bg.transform;
            rt.sizeDelta = new Vector2(width, height);

            var clip = new GameObject("Clip", typeof(RectTransform), typeof(RectMask2D));
            clip.transform.SetParent(rt, false);
            var crt = Stretch((RectTransform)clip.transform, 2f, 2f, 2f, 2f);

            var fill = CreateFilledImage("Fill", crt, fillColor, Mathf.Clamp01(ratio));
            Stretch((RectTransform)fill.transform);
            return (rt, fill);
        }

        /// <summary>自上而下平滑渐变遮罩带（用于立绘底部信息条托底）。</summary>
        public static RectTransform CreateVerticalGradient(Transform parent, Color color, float bottomAlpha, int steps = 8)
        {
            var root = CreateRect("GradBand", parent);
            int n = Mathf.Max(2, steps);
            for (int i = 0; i < n; i++)
            {
                float t = (i + 1f) / n;
                // top = 1, bottom = 0 in anchorY
                float yMax = 1f - (float)i / n;
                float yMin = 1f - (float)(i + 1) / n;
                var strip = CreateImage($"G{i}", root, new Color(color.r, color.g, color.b, bottomAlpha * t));
                var srt = (RectTransform)strip.transform;
                srt.anchorMin = new Vector2(0f, yMin);
                srt.anchorMax = new Vector2(1f, yMax);
                srt.offsetMin = Vector2.zero;
                srt.offsetMax = Vector2.zero;
            }
            return root;
        }

        /// <summary>1:1 复刻 ShopInfoPopup.ts 金线菱形分隔线。</summary>
        public static RectTransform CreateDiamondDivider(Transform parent, float width)
        {
            var root = CreateRect("Divider", parent);
            root.sizeDelta = new Vector2(width, 20f);
            Color gold = UiTheme.Hex(0xC9A06A);
            float armW = Mathf.Max(20f, (width - 36f) * 0.5f);

            var left = CreateImage("L", root, gold);
            left.sprite = WhiteSprite;
            AnchorCenter((RectTransform)left.transform, -(armW * 0.5f + 16f), 0f, armW, 2.5f);

            var right = CreateImage("R", root, gold);
            right.sprite = WhiteSprite;
            AnchorCenter((RectTransform)right.transform, armW * 0.5f + 16f, 0f, armW, 2.5f);

            var dia = CreateImage("D", root, gold);
            dia.sprite = WhiteSprite;
            var drt = AnchorCenter((RectTransform)dia.transform, 0f, 0f, 12f, 12f);
            drt.localEulerAngles = new Vector3(0f, 0f, 45f);
            return root;
        }

        /// <summary>按中英文混排估算自动换行高度，避免动态文本卡片被裁切。</summary>
        public static float EstimateWrappedTextHeight(string text, int fontSize, float maxWidth, float lineHeightFactor = 1.42f)
        {
            if (string.IsNullOrEmpty(text)) return fontSize * lineHeightFactor;
            float safeW = Mathf.Max(fontSize * 2f, maxWidth);
            int totalLines = 0;
            var paras = text.Split('\n');
            for (int p = 0; p < paras.Length; p++)
            {
                float lineW = 0f;
                int lines = 1;
                string s = paras[p];
                for (int i = 0; i < s.Length; i++)
                {
                    char ch = s[i];
                    float cw = ch <= 0x7F ? fontSize * 0.58f : fontSize * 1.04f;
                    if (lineW + cw > safeW && lineW > 0f)
                    {
                        lines++;
                        lineW = cw;
                    }
                    else
                    {
                        lineW += cw;
                    }
                }
                totalLines += lines;
            }
            return Mathf.Max(1, totalLines) * fontSize * lineHeightFactor;
        }

        public static void ClearChildren(Transform parent)
        {
            if (parent == null) return;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        // ═══════════════════ T0 青绿仙侠雕花材质套件 & 流光扫光 ═══════════════════

        public const string T0ScrollJadePath = "images/ui/t0/t0_scroll_jade_frame.png";
        public const string T0TabletIvoryPath = "images/ui/t0/t0_tablet_ivory_9s.png";
        public const string T0InlayJadePath = "images/ui/t0/t0_inlay_jade_9s.png";
        public const string T0RosterTrayPath = "images/ui/t0/t0_roster_tray_9s.png";
        public const string T0BtnGoldPath = "images/ui/t0/t0_btn_gold_sculpted.png";
        public const string T0BtnJadePath = "images/ui/t0/t0_btn_jade_sculpted.png";
        public const string T0CardFrameUrPath = "images/ui/t0/t0_card_frame_ur.png";
        public const string T0CardFrameSsrPath = "images/ui/t0/t0_card_frame_ssr.png";
        public const string T0CardFrameSrPath = "images/ui/t0/t0_card_frame_sr.png";
        public const string T0CardFrameRPath = "images/ui/t0/t0_card_frame_r.png";
        public const string T0RarityCrestUrPath = "images/ui/t0/t0_rarity_crest_ur.png";
        public const string T0RarityCrestSsrPath = "images/ui/t0/t0_rarity_crest_ssr.png";
        public const string T0RarityCrestSrPath = "images/ui/t0/t0_rarity_crest_sr.png";
        public const string T0RarityCrestRPath = "images/ui/t0/t0_rarity_crest_r.png";
        public const string T0SkinRingActivePath = "images/ui/t0/t0_skin_ring_active.png";
        public const string T0SkinRingIdlePath = "images/ui/t0/t0_skin_ring_idle.png";
        public const string T0SkinSlot2dFuturePath = "images/ui/t0/t0_skin_slot_2d_future.png";
        public const string T0SkinSlot3dFuturePath = "images/ui/t0/t0_skin_slot_3d_future.png";
        public const string T0HeroNamePlaquePath = "images/ui/t0/t0_hero_name_plaque.png";
        public const string T0HeaderPlaqueJadePath = "images/ui/t0/t0_header_plaque_jade.png";
        public const string T0MiniBtnGoldPath = "images/ui/t0/t0_mini_btn_gold.png";
        public const string T0MiniBtnJadePath = "images/ui/t0/t0_mini_btn_jade.png";
        public const string T0StatBarTroughPath = "images/ui/t0/t0_stat_bar_trough.png";
        public const string T0StatBarHpPath = "images/ui/t0/t0_stat_bar_hp.png";
        public const string T0StatBarAtkPath = "images/ui/t0/t0_stat_bar_atk.png";
        public const string T0StatBarRcvPath = "images/ui/t0/t0_stat_bar_rcv.png";
        public const string T0BtnBackJadePath = "images/ui/t0/t0_btn_back_jade.png";
        public const string T0RoleIconDpsPath = "images/ui/t0/t0_role_icon_dps.png";
        public const string T0RoleIconTankPath = "images/ui/t0/t0_role_icon_tank.png";
        public const string T0RoleIconHealerPath = "images/ui/t0/t0_role_icon_healer.png";
        public const string T0RoleIconSupportPath = "images/ui/t0/t0_role_icon_support.png";
        public const string T0GuideDialoguePath = "images/ui/t0/t0_guide_dialogue_9s.png";
        public const string T0GuideSpotlightFramePath = "images/ui/t0/t0_guide_spotlight_frame.png";
        public const string T0GuideHandPath = "images/ui/t0/t0_guide_hand.png";
        public const string T0GuideSpotlightRingPath = "images/ui/t0/t0_guide_spotlight_ring.png";

        // 2026 T0 无厚框流光琉璃卡与暗玉玻璃容器套件（与抽卡页无厚框琉璃美学全游统一）
        public const string TeamRosterGlassDockPath = "images/ui/t0/team_roster_glass_dock.png";
        public const string TeamCtaJadeGlassPath = "images/ui/t0/team_cta_jade_glass.png";
        public const string TeamPillGoldGlassPath = "images/ui/t0/team_pill_gold_glass.png";
        public const string TeamPillObsidianGlassPath = "images/ui/t0/team_pill_obsidian_glass.png";
        public const string TeamGlassCardBgUrPath = "images/ui/t0/team_glass_card_bg_ur.png";
        public const string TeamGlassCardBgSsrPath = "images/ui/t0/team_glass_card_bg_ssr.png";
        public const string TeamGlassCardBgSrPath = "images/ui/t0/team_glass_card_bg_sr.png";
        public const string TeamGlassCardBgRPath = "images/ui/t0/team_glass_card_bg_r.png";
        public const string TeamGlassCardRimUrPath = "images/ui/t0/team_glass_card_rim_ur.png";
        public const string TeamGlassCardRimSsrPath = "images/ui/t0/team_glass_card_rim_ssr.png";
        public const string TeamGlassCardRimSrPath = "images/ui/t0/team_glass_card_rim_sr.png";
        public const string TeamGlassCardRimRPath = "images/ui/t0/team_glass_card_rim_r.png";

        public static string TeamGlassCardBgPath(int rarity)
        {
            if (rarity >= 4) return TeamGlassCardBgUrPath;
            if (rarity == 3) return TeamGlassCardBgSsrPath;
            if (rarity == 2) return TeamGlassCardBgSrPath;
            return TeamGlassCardBgRPath;
        }

        public static string TeamGlassCardRimPath(int rarity)
        {
            if (rarity >= 4) return TeamGlassCardRimUrPath;
            if (rarity == 3) return TeamGlassCardRimSsrPath;
            if (rarity == 2) return TeamGlassCardRimSrPath;
            return TeamGlassCardRimRPath;
        }

        /// <summary>挂载 2026 T0 无厚框流光琉璃细边（>97.5% 通透视野、零老气雕花厚框、不压等级/星级文字），UR/SSR 附带轻奢斜向扫光。</summary>
        public static Image MountGlassFoilRarityCardFrame(Transform cardRoot, int rarity, bool enableSheen = true)
        {
            var frame = CreateSpriteImage("GlassRarityRim", cardRoot, TeamGlassCardRimPath(rarity), preserveAspect: false, raycast: false, sliced: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            var frt = Stretch((RectTransform)frame.transform);
            if (rarity >= 3 && enableSheen)
            {
                Color sheenCol = rarity >= 4
                    ? new Color(1.00f, 0.94f, 0.66f, 0.28f)
                    : new Color(0.86f, 0.72f, 1.00f, 0.20f);
                AttachSheenSweep(frt, sheenCol, periodSec: rarity >= 4 ? 3.2f : 4.2f, sweepSec: 0.70f);
            }
            return frame;
        }

        /// <summary>创建 2026 T0 翡翠流光玻璃主行动按钮（纤细鎏金高光边 + 可选斜向高光扫光，无厚重老气雕框）。</summary>
        public static Button CreateGlassJadeCtaButton(
            string name,
            Transform parent,
            string title,
            string subText,
            Action onClick,
            float targetW = 500f,
            float targetH = 98f,
            bool withSheen = true)
        {
            var img = CreateT0Panel(name, parent, TeamCtaJadeGlassPath, raycast: true, targetW: targetW, targetH: targetH);
            AddShadow(img, new Color(0.01f, 0.06f, 0.07f, 0.56f), 0f, -6f);

            var rt = (RectTransform)img.transform;
            if (withSheen)
            {
                AttachSheenSweep(rt, new Color(0.86f, 1.00f, 0.94f, 0.26f), periodSec: 3.6f, sweepSec: 0.76f);
            }

            if (string.IsNullOrEmpty(subText))
            {
                var lbl = CreateText("Label", rt, title, 36, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                Stretch((RectTransform)lbl.transform, 24f, 6f, 24f, 6f);
                AddOutline(lbl, UiTheme.Hex(0x06241D, 0.96f), 2.2f);
            }
            else
            {
                var lbl = CreateText("Label", rt, title, 36, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                AnchorCenter((RectTransform)lbl.transform, 0f, 14f, targetW - 48f, 44f);
                AddOutline(lbl, UiTheme.Hex(0x06241D, 0.96f), 2.2f);

                var sub = CreateText("SubLabel", rt, subText, 30, UiTheme.Hex(0xD8FFF0), TextAnchor.MiddleCenter, false, true);
                sub.horizontalOverflow = HorizontalWrapMode.Overflow;
                AnchorCenter((RectTransform)sub.transform, 0f, -20f, targetW - 48f, 34f);
                AddOutline(sub, UiTheme.Hex(0x051E18, 0.94f), 1.8f);
            }

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            img.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.95f;
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                onClick?.Invoke();
            });
            return btn;
        }

        public static string T0RarityCardFramePath(int rarity)
        {
            if (rarity >= 4) return T0CardFrameUrPath;
            if (rarity == 3) return T0CardFrameSsrPath;
            if (rarity == 2) return T0CardFrameSrPath;
            return T0CardFrameRPath;
        }

        /// <summary>创建 T0 9-Slice 手绘青绿雕花面板（青玉卷轴 / 暖玉宣纸铭牌 / 玄翠石纹内槽 / 浅青卡池托盘），自动自适应切边绝不拉伸四角。</summary>
        public static Image CreateT0Panel(string name, Transform parent, string logicalPath, bool raycast = false, Color? tint = null, float targetW = 0f, float targetH = 0f)
        {
            var img = CreateSpriteImage(name, parent, logicalPath, preserveAspect: false, raycast: raycast, sliced: true, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            if (tint.HasValue) img.color = tint.Value;
            ApplySmartNineSlice(img, targetH, targetW);
            return img;
        }

        /// <summary>挂载 4 阶递进手绘雕花品质卡框（UR 龙纹鎏金+流光 / SSR 描金 / SR 银纹 / R 素玉），中心 100% 镂空透出灵宠立绘。</summary>
        public static Image MountT0RarityCardFrame(Transform cardRoot, int rarity, float cardW = 0f, float cardH = 0f, bool enableUrSheen = true)
        {
            var frame = CreateSpriteImage("T0RarityFrame", cardRoot, T0RarityCardFramePath(rarity), preserveAspect: false, raycast: false, sliced: true, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            var frt = Stretch((RectTransform)frame.transform, -3f, -3f, -3f, -3f);
            ApplySmartNineSlice(frame, cardH > 1f ? cardH + 6f : 0f, cardW > 1f ? cardW + 6f : 0f);
            if (rarity >= 4 && enableUrSheen)
            {
                AttachSheenSweep(frt, new Color(1.00f, 0.94f, 0.66f, 0.30f), periodSec: 3.4f, sweepSec: 0.72f);
            }
            return frame;
        }

        /// <summary>创建 T0 立体雕花鎏金/青翠主行动钮（可选斜向高光扫光 Sheen）。</summary>
        public static Button CreateT0SculptedButton(
            string name,
            Transform parent,
            string title,
            string subText,
            bool isGold,
            Action onClick,
            float targetW = 0f,
            float targetH = 0f,
            bool withSheen = false)
        {
            var img = CreateT0Panel(name, parent, isGold ? T0BtnGoldPath : T0BtnJadePath, raycast: true, targetW: targetW, targetH: targetH);
            AddShadow(img, new Color(0.02f, 0.08f, 0.08f, 0.48f), 0f, -4f);

            var rt = (RectTransform)img.transform;
            if (withSheen)
            {
                AttachSheenSweep(rt, isGold ? new Color(1.00f, 0.98f, 0.80f, 0.34f) : new Color(0.82f, 1.00f, 0.94f, 0.28f), periodSec: 3.6f, sweepSec: 0.78f);
            }

            if (string.IsNullOrEmpty(subText))
            {
                var lbl = CreateText("Label", rt, title, 36, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                Stretch((RectTransform)lbl.transform, 24f, 6f, 24f, 6f);
                AddOutline(lbl, isGold ? UiTheme.Hex(0x3A1E04, 0.95f) : UiTheme.Hex(0x06241D, 0.96f), 2.4f);
            }
            else
            {
                var lbl = CreateText("Label", rt, title, 34, UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                AnchorCenter((RectTransform)lbl.transform, 0f, 14f, targetW > 1f ? targetW - 56f : 320f, 44f);
                AddOutline(lbl, isGold ? UiTheme.Hex(0x3A1E04, 0.95f) : UiTheme.Hex(0x06241D, 0.96f), 2.2f);

                var sub = CreateText("SubLabel", rt, subText, 30, isGold ? UiTheme.Hex(0xFFF4CE) : UiTheme.Hex(0xD8FFF0), TextAnchor.MiddleCenter, false, true);
                sub.horizontalOverflow = HorizontalWrapMode.Overflow;
                AnchorCenter((RectTransform)sub.transform, 0f, -20f, targetW > 1f ? targetW - 48f : 320f, 36f);
                AddOutline(sub, isGold ? UiTheme.Hex(0x2E1604, 0.94f) : UiTheme.Hex(0x051E18, 0.94f), 2.0f);
            }

            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            img.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.95f;
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                onClick?.Invoke();
            });
            return btn;
        }

        /// <summary>零自定义 Shader 风险的轻量斜向高光扫光（RectMask2D + 柔和斜向辉带，兼容全端 WebGL/微信/抖音且零额外材质切换）。</summary>
        public static void AttachSheenSweep(RectTransform target, Color sheenColor, float periodSec = 3.6f, float sweepSec = 0.75f, float phaseOffset = 0f)
        {
            if (target == null) return;
            var clipGo = new GameObject("SheenClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(target, false);
            var crt = Stretch((RectTransform)clipGo.transform, 4f, 4f, 4f, 4f);

            var band = CreateImage("SheenBand", crt, sheenColor, raycast: false);
            band.sprite = UiSprites.SoftRadialAura();
            var brt = AnchorCenter((RectTransform)band.transform, -520f, 0f, 110f, 340f);
            brt.localEulerAngles = new Vector3(0f, 0f, -24f);

            var anim = clipGo.AddComponent<UiSheenSweepAnim>();
            anim.ClipRt = crt;
            anim.BandRt = brt;
            anim.BandImg = band;
            anim.BaseAlpha = sheenColor.a;
            anim.PeriodSec = Mathf.Max(1.6f, periodSec);
            anim.SweepSec = Mathf.Clamp(sweepSec, 0.35f, periodSec * 0.6f);
            anim.PhaseOffset = phaseOffset;
        }

        private sealed class UiSheenSweepAnim : MonoBehaviour
        {
            public RectTransform ClipRt;
            public RectTransform BandRt;
            public Image BandImg;
            public float BaseAlpha = 0.30f;
            public float PeriodSec = 3.6f;
            public float SweepSec = 0.75f;
            public float PhaseOffset;
            private float _t;

            private void Update()
            {
                if (ClipRt == null || BandRt == null || BandImg == null) return;
                _t += Time.unscaledDeltaTime;
                float cyc = Mathf.Repeat(_t + PhaseOffset, PeriodSec);
                if (cyc > SweepSec)
                {
                    if (BandImg.enabled) BandImg.enabled = false;
                    return;
                }
                if (!BandImg.enabled) BandImg.enabled = true;
                float u = cyc / SweepSec;
                float w = Mathf.Max(160f, ClipRt.rect.width);
                float h = Mathf.Max(80f, ClipRt.rect.height);
                BandRt.sizeDelta = new Vector2(Mathf.Clamp(w * 0.28f, 64f, 140f), h * 2.2f);
                float x = Mathf.Lerp(-w * 0.75f, w * 0.75f, u);
                BandRt.anchoredPosition = new Vector2(x, 0f);
                var c = BandImg.color;
                c.a = BaseAlpha * Mathf.Sin(u * Mathf.PI);
                BandImg.color = c;
            }
        }

        private static Color Darken(Color c, float factor) =>
            new Color(c.r * factor, c.g * factor, c.b * factor, c.a);
    }
}
