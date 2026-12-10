using System;
using PetTower.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 顶级 AAA 五层三明治液态晶玉充能/进度条（对标原神 / 崩铁 / 阴阳师工艺）：
    /// 1) 满充柔金外溢呼吸晕（Additive，仅满能态柔亮）
    /// 2) 深墨玉内凹槽 + 可选 4 等分晶体刻度线（初始 15%~35% 充能亦清晰可读）
    /// 3) 4× 超采样液态晶玉纵深渐变填充（bar_fill_crystal）+ 曲面釉面玻璃顶高光（bar_fill_glass_overlay）
    /// 4) 32° 斜向流动圣光扫掠（bar_sheen_sweep）+ 实时液面尖端灵能火星（bar_tip_spark）
    /// 5) 4× 超采样鎏金雕花凹槽外框（bar_charge_frame / 满充自动切 bar_charge_frame_full）
    /// 零每帧 GC，可在 1080p 全局 UI 与 750 缩放战斗 HUD 中无缝复用。
    /// </summary>
    public sealed class UiEnergyBar : MonoBehaviour
    {
        public const string FrameNormalPath = "images/ui/tier0/bar_charge_frame.png";
        public const string FrameFullPath   = "images/ui/tier0/bar_charge_frame_full.png";
        public const string FrameDragPath   = "images/ui/tier0/bar_drag_frame.png";
        public const string FillCrystalPath = "images/ui/tier0/bar_fill_crystal.png";
        public const string FillGlassPath   = "images/ui/tier0/bar_fill_glass_overlay.png";
        public const string SheenSweepPath  = "images/ui/tier0/bar_sheen_sweep.png";
        public const string TipSparkPath    = "images/ui/tier0/bar_tip_spark.png";

        private RectTransform _rootRt;
        private Image _fullAuraImg;
        private Image _troughImg;
        private RectTransform _fillClipRt;
        private RectTransform _fillRt;
        private Image _fillImg;
        private RectTransform _glassRt;
        private Image _glassImg;
        private RectTransform _sheenRt;
        private Image _sheenImg;
        private RectTransform _tipSparkRt;
        private Image _tipSparkImg;
        private Image _frameImg;

        private Sprite _frameNormalSp;
        private Sprite _frameFullSp;

        private float _innerW;
        private float _innerH;
        private float _insetX;
        private float _ratio;
        private bool _isFull;
        private bool _dragStyle;
        private bool _showSheen;
        private bool _showTipSpark;
        private float _animTime;
        private Color _fillColor = Color.white;
        private bool _hasState;
        private bool _sheenColorDirty = true;
        private float _lastVisW = -1f;

        public RectTransform RectTransform => _rootRt != null ? _rootRt : (RectTransform)transform;
        public float Ratio => _ratio;
        public bool IsFull => _isFull;

        public static UiEnergyBar Create(
            string name,
            Transform parent,
            float width,
            float height,
            Color fillColor,
            float initialRatio = 0f,
            bool dragStyle = false,
            int segmentCount = 4,
            bool showSheen = true,
            bool showTipSpark = true)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var bar = go.AddComponent<UiEnergyBar>();
            bar.Build(width, height, fillColor, initialRatio, dragStyle, segmentCount, showSheen, showTipSpark);
            return bar;
        }

        private void Build(
            float width,
            float height,
            Color fillColor,
            float initialRatio,
            bool dragStyle,
            int segmentCount,
            bool showSheen,
            bool showTipSpark)
        {
            _rootRt = (RectTransform)transform;
            _rootRt.sizeDelta = new Vector2(width, height);
            _dragStyle = dragStyle;
            _showSheen = showSheen;
            _showTipSpark = showTipSpark;
            _fillColor = fillColor;
            _animTime = UnityEngine.Random.Range(0f, 3.2f);

            // 与 4x 贴图几何严丝合缝的内槽缩进比例：
            // bar_charge_frame (320x56): 内窗 in_x=22/56=0.393h, in_y=13/56=0.232h
            // bar_drag_frame   (512x64): 内窗 in_x=34/64=0.531h, in_y=15/64=0.234h
            float insetXRatio = dragStyle ? 0.50f : 0.41f;
            float insetYRatio = dragStyle ? 0.22f : 0.215f;
            _insetX = Mathf.Min(width * 0.22f, Mathf.Max(4f, height * insetXRatio));
            float insetY = Mathf.Max(2f, height * insetYRatio);
            _innerW = Mathf.Max(6f, width - _insetX * 2f);
            _innerH = Mathf.Max(4f, height - insetY * 2f);

            var addMat = ResolveAdditiveMaterial();
            _frameNormalSp = AssetLoader.LoadSpriteSync(dragStyle ? FrameDragPath : FrameNormalPath);
            _frameFullSp = dragStyle ? _frameNormalSp : AssetLoader.LoadSpriteSync(FrameFullPath);
            var crystalSp = AssetLoader.LoadSpriteSync(FillCrystalPath);
            var glassSp = AssetLoader.LoadSpriteSync(FillGlassPath);
            var sheenSp = AssetLoader.LoadSpriteSync(SheenSweepPath);
            var sparkSp = AssetLoader.LoadSpriteSync(TipSparkPath);

            // 1. 满充柔金外溢光晕（仅满充态点亮，平时关闭零过度绘制）
            _fullAuraImg = UiKit.CreateImage("FullAura", _rootRt, new Color(1f, 0.86f, 0.42f, 0.36f));
            _fullAuraImg.sprite = UiSprites.RoundedPanel(new Color(1f, 0.88f, 0.48f, 0.22f), new Color(1f, 0.85f, 0.40f, 0.78f), 20, 4f);
            _fullAuraImg.type = Image.Type.Sliced;
            if (addMat != null) _fullAuraImg.material = addMat;
            UiKit.Stretch((RectTransform)_fullAuraImg.transform, -3f, -3f, -3f, -3f);
            _fullAuraImg.gameObject.SetActive(false);

            // 2. 深墨玉内凹底槽（微染灵宠属性微光，即使初始低充能态也自带晶玉通透感）
            Color troughCol = Color.Lerp(UiTheme.Hex(0x08151D), fillColor, 0.15f);
            troughCol.a = 0.96f;
            _troughImg = UiKit.CreatePill("TroughBg", _rootRt, troughCol, Color.clear, 0f);
            var trt = (RectTransform)_troughImg.transform;
            trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(_insetX - 1f, 0f);
            trt.sizeDelta = new Vector2(_innerW + 2f, _innerH + 1f);

            // 3. 同心裁切内窗（RectMask2D 保证流光与填充 100% 不溢出雕花金属槽）
            _fillClipRt = UiKit.CreateRect("FillClip", _rootRt);
            _fillClipRt.anchorMin = _fillClipRt.anchorMax = new Vector2(0f, 0.5f);
            _fillClipRt.pivot = new Vector2(0f, 0.5f);
            _fillClipRt.anchoredPosition = new Vector2(_insetX, 0f);
            _fillClipRt.sizeDelta = new Vector2(_innerW, _innerH);
            _fillClipRt.gameObject.AddComponent<RectMask2D>();

            // 3a. 液态晶玉纵深填充层
            _fillImg = UiKit.CreateImage("CrystalFill", _fillClipRt, fillColor);
            if (crystalSp != null)
            {
                _fillImg.sprite = crystalSp;
                _fillImg.type = Image.Type.Sliced;
            }
            else
            {
                _fillImg.sprite = UiSprites.Pill(Color.white, Color.clear, 0f);
                _fillImg.type = Image.Type.Sliced;
            }
            _fillRt = (RectTransform)_fillImg.transform;
            _fillRt.anchorMin = _fillRt.anchorMax = new Vector2(0f, 0.5f);
            _fillRt.pivot = new Vector2(0f, 0.5f);
            _fillRt.anchoredPosition = Vector2.zero;
            _fillRt.sizeDelta = new Vector2(_innerW, _innerH);

            // 3b. 曲面釉面玻璃高光覆盖层（叠加在填充之上，赋予宝石/玉髓立体通透质感）
            _glassImg = UiKit.CreateImage("GlassOverlay", _fillClipRt, new Color(1f, 1f, 1f, 0.88f));
            if (glassSp != null)
            {
                _glassImg.sprite = glassSp;
                _glassImg.type = Image.Type.Sliced;
            }
            else
            {
                _glassImg.sprite = UiSprites.Pill(new Color(1f, 1f, 1f, 0.25f), Color.clear, 0f);
                _glassImg.type = Image.Type.Sliced;
            }
            _glassRt = (RectTransform)_glassImg.transform;
            _glassRt.anchorMin = _glassRt.anchorMax = new Vector2(0f, 0.5f);
            _glassRt.pivot = new Vector2(0f, 0.5f);
            _glassRt.anchoredPosition = Vector2.zero;
            _glassRt.sizeDelta = new Vector2(_innerW, _innerH);

            // 3c. 32° 斜向流动圣光扫掠（仅在填充区域内裁切流动）
            if (_showSheen && sheenSp != null)
            {
                var sheenMask = UiKit.CreateRect("SheenClip", _fillClipRt);
                sheenMask.anchorMin = sheenMask.anchorMax = new Vector2(0f, 0.5f);
                sheenMask.pivot = new Vector2(0f, 0.5f);
                sheenMask.anchoredPosition = Vector2.zero;
                sheenMask.sizeDelta = new Vector2(_innerW, _innerH);
                sheenMask.gameObject.AddComponent<RectMask2D>();
                // 复用 _fillRt 作为 SheenClip 父级可自动跟随填充宽，零额外宽同步开销
                sheenMask.SetParent(_fillRt, false);
                UiKit.Stretch(sheenMask);

                _sheenImg = UiKit.CreateImage("SheenSweep", sheenMask, new Color(1f, 0.98f, 0.88f, 0.42f));
                _sheenImg.sprite = sheenSp;
                if (addMat != null) _sheenImg.material = addMat;
                _sheenRt = (RectTransform)_sheenImg.transform;
                _sheenRt.anchorMin = _sheenRt.anchorMax = new Vector2(0f, 0.5f);
                _sheenRt.pivot = new Vector2(0.5f, 0.5f);
                float sheenW = Mathf.Clamp(_innerH * 2.8f, 24f, 88f);
                _sheenRt.sizeDelta = new Vector2(sheenW, _innerH * 1.4f);
            }

            // 3d. 细腻晶体等分刻度线（帮助玩家一眼精准感知 25% / 50% / 75% 初始充能刻度）
            if (segmentCount >= 2 && segmentCount <= 8)
            {
                var segRoot = UiKit.CreateRect("Segments", _fillClipRt);
                UiKit.Stretch(segRoot);
                for (int s = 1; s < segmentCount; s++)
                {
                    float frac = s / (float)segmentCount;
                    var tick = UiKit.CreateImage($"Tick_{s}", segRoot, new Color(0.03f, 0.08f, 0.11f, 0.42f));
                    var tickRt = (RectTransform)tick.transform;
                    tickRt.anchorMin = tickRt.anchorMax = new Vector2(frac, 0.5f);
                    tickRt.pivot = new Vector2(0.5f, 0.5f);
                    tickRt.anchoredPosition = Vector2.zero;
                    tickRt.sizeDelta = new Vector2(1.5f, _innerH * 0.72f);

                    var tickHi = UiKit.CreateImage($"TickHi_{s}", segRoot, new Color(1f, 0.96f, 0.84f, 0.16f));
                    var tickHiRt = (RectTransform)tickHi.transform;
                    tickHiRt.anchorMin = tickHiRt.anchorMax = new Vector2(frac, 0.5f);
                    tickHiRt.pivot = new Vector2(0.5f, 0.5f);
                    tickHiRt.anchoredPosition = new Vector2(1.4f, 0f);
                    tickHiRt.sizeDelta = new Vector2(1.0f, _innerH * 0.66f);
                }
            }

            // 4. 实时液面尖端灵能火星（Additive，紧贴填充右缘呼吸闪烁）
            if (_showTipSpark)
            {
                _tipSparkImg = UiKit.CreateImage("TipSpark", _rootRt, Color.white);
                _tipSparkImg.sprite = sparkSp != null ? sparkSp : UiSprites.SoftGoldHalo();
                _tipSparkImg.preserveAspect = true;
                if (addMat != null) _tipSparkImg.material = addMat;
                _tipSparkRt = (RectTransform)_tipSparkImg.transform;
                _tipSparkRt.anchorMin = _tipSparkRt.anchorMax = new Vector2(0f, 0.5f);
                _tipSparkRt.pivot = new Vector2(0.5f, 0.5f);
                float spSz = Mathf.Clamp(height * 1.68f, 24f, 58f);
                _tipSparkRt.sizeDelta = new Vector2(spSz, spSz);
            }

            // 5. 顶层 4× 超采样鎏金雕花凹槽外框
            _frameImg = UiKit.CreateImage("Frame", _rootRt, Color.white);
            if (_frameNormalSp != null)
            {
                _frameImg.sprite = _frameNormalSp;
                _frameImg.type = Image.Type.Sliced;
                UiKit.Stretch((RectTransform)_frameImg.transform);
                UiKit.ApplySmartNineSlice(_frameImg, height, width);
            }
            else
            {
                _frameImg.sprite = UiSprites.Pill(Color.clear, UiTheme.ChampagneGold, 2f);
                _frameImg.type = Image.Type.Sliced;
                UiKit.Stretch((RectTransform)_frameImg.transform);
            }

            SetState(initialRatio, fillColor, initialRatio >= 0.999f);
        }

        public void SetState(float ratio, Color fillColor, bool isFull)
        {
            float clamped = Mathf.Clamp01(ratio);
            if (_hasState
                && Mathf.Abs(clamped - _ratio) < 0.0005f
                && isFull == _isFull
                && Mathf.Abs(fillColor.r - _fillColor.r) < 0.004f
                && Mathf.Abs(fillColor.g - _fillColor.g) < 0.004f
                && Mathf.Abs(fillColor.b - _fillColor.b) < 0.004f
                && Mathf.Abs(fillColor.a - _fillColor.a) < 0.004f)
            {
                return;
            }

            _hasState = true;
            _sheenColorDirty = true;
            _ratio = clamped;
            _fillColor = fillColor;
            _isFull = isFull;

            float visW = _ratio <= 0.003f ? 0f : Mathf.Clamp(_innerW * _ratio, Mathf.Min(_innerH * 0.85f, _innerW), _innerW);
            bool hasFill = visW > 0.5f;
            bool widthChanged = Mathf.Abs(visW - _lastVisW) > 0.25f;
            _lastVisW = visW;

            if (_fillRt != null)
            {
                if (_fillImg.enabled != hasFill) _fillImg.enabled = hasFill;
                if (widthChanged) _fillRt.sizeDelta = new Vector2(visW, _innerH);
                // 满充态自动跃升炽烈鎏金，充能期适度提亮保高饱和通透玉髓光泽
                Color vividFill = Color.Lerp(fillColor, Color.white, 0.14f);
                Color targetCol = isFull
                    ? UiTheme.Hex(0xFFDC5E)
                    : (_ratio >= 0.85f ? Color.Lerp(vividFill, UiTheme.Hex(0xFFEA90), 0.28f) : vividFill);
                _fillImg.color = targetCol;
                if (_fillImg.sprite != null && _fillImg.sprite.border != Vector4.zero && hasFill && widthChanged)
                {
                    float cap = _fillImg.sprite.border.x + _fillImg.sprite.border.z;
                    float mult = cap > visW * 0.92f ? Mathf.Clamp(cap / Mathf.Max(2f, visW * 0.92f), 1f, 8f) : 1f;
                    _fillImg.pixelsPerUnitMultiplier = mult;
                }
            }

            if (_glassRt != null)
            {
                if (_glassImg.enabled != hasFill) _glassImg.enabled = hasFill;
                if (widthChanged) _glassRt.sizeDelta = new Vector2(visW, _innerH);
                _glassImg.color = new Color(1f, 1f, 1f, isFull ? 0.96f : 0.84f);
            }

            if (_tipSparkRt != null)
            {
                bool showTip = hasFill && !isFull && _ratio > 0.04f && _ratio < 0.992f;
                if (_tipSparkRt.gameObject.activeSelf != showTip) _tipSparkRt.gameObject.SetActive(showTip);
                if (showTip)
                {
                    if (widthChanged) _tipSparkRt.anchoredPosition = new Vector2(_insetX + visW, 0f);
                    _tipSparkImg.color = Color.Lerp(fillColor, UiTheme.Hex(0xFFF6D4), 0.65f);
                }
            }

            if (_frameImg != null && !_dragStyle)
            {
                var targetFrame = isFull && _frameFullSp != null ? _frameFullSp : _frameNormalSp;
                if (targetFrame != null && _frameImg.sprite != targetFrame)
                {
                    _frameImg.sprite = targetFrame;
                }
            }

            if (_fullAuraImg != null)
            {
                bool showAura = isFull && !_dragStyle;
                if (_fullAuraImg.gameObject.activeSelf != showAura) _fullAuraImg.gameObject.SetActive(showAura);
            }
        }

        public void SetRatio(float ratio) => SetState(ratio, _fillColor, ratio >= 0.999f);

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;
            _animTime += dt;

            // 1. 流动斜向高光扫掠（蓄能期沉稳游走，满充态加速流金闪耀）
            if (_sheenRt != null && _fillImg != null && _fillImg.enabled)
            {
                float fillW = _fillRt.sizeDelta.x;
                float sheenW = _sheenRt.sizeDelta.x;
                float cycle = _isFull ? 1.55f : 2.85f;
                float u = (_animTime % cycle) / cycle;
                float x = Mathf.Lerp(-sheenW * 0.7f, fillW + sheenW * 0.7f, u);
                _sheenRt.anchoredPosition = new Vector2(x, 0f);
                if (_sheenColorDirty)
                {
                    _sheenColorDirty = false;
                    float baseAlpha = _isFull ? 0.62f : (_dragStyle ? 0.45f : 0.34f);
                    _sheenImg.color = new Color(1f, _isFull ? 0.96f : 0.99f, _isFull ? 0.78f : 0.95f, baseAlpha);
                }
            }

            // 2. 液面尖端灵能火星轻呼吸
            if (_tipSparkRt != null && _tipSparkRt.gameObject.activeSelf)
            {
                float pulse = 0.92f + 0.16f * Mathf.Sin(_animTime * 6.5f);
                _tipSparkRt.localScale = Vector3.one * pulse;
            }

            // 3. 满充柔金呼吸光晕
            if (_fullAuraImg != null && _fullAuraImg.gameObject.activeSelf)
            {
                float a = 0.24f + 0.20f * (0.5f + 0.5f * Mathf.Sin(_animTime * 4.4f));
                _fullAuraImg.color = new Color(1f, 0.87f, 0.45f, a);
            }
        }

        /// <summary>
        /// 为已有雕花框的血条/体力条一键升级为同源 4× 液态晶玉纵深质感 + 曲面釉面高光。
        /// </summary>
        public static void UpgradeFillToLiquidCrystal(Image mainFillImg, out Image glassOverlay)
        {
            glassOverlay = null;
            if (mainFillImg == null) return;
            var crystalSp = AssetLoader.LoadSpriteSync(FillCrystalPath);
            if (crystalSp != null)
            {
                mainFillImg.sprite = crystalSp;
                mainFillImg.type = Image.Type.Sliced;
            }
            var glassSp = AssetLoader.LoadSpriteSync(FillGlassPath);
            if (glassSp != null)
            {
                glassOverlay = UiKit.CreateImage("CrystalGlass", mainFillImg.transform, new Color(1f, 1f, 1f, 0.72f));
                glassOverlay.sprite = glassSp;
                glassOverlay.type = Image.Type.Sliced;
                UiKit.Stretch((RectTransform)glassOverlay.transform);
            }
        }

        private static Material ResolveAdditiveMaterial()
        {
            var sh = Shader.Find("PetTower/AdditiveTint") ?? Shader.Find("UI/Default");
            if (sh == null || sh.name == "UI/Default") return null;
            if (_sharedAddMat == null)
            {
                _sharedAddMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
            }
            return _sharedAddMat;
        }

        private static Material _sharedAddMat;
    }
}
