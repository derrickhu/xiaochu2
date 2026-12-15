using System.Collections.Generic;
using PetTower.Core;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 1:1 复刻 src/scenes/battle/ComboDisplay.ts（位图印章 + 四层加法能量爆发 + 里程碑印章 + 飞溅粒子）：
    /// - 烘焙位图数字 combo_digit_{gold/ice/amber/blood/violet/mythic}_0..9.png + combo_label_*.png
    /// - 里程碑印章 combo_ms_{break/wushuang/shenwei/tianxuan/chuanshuo/shenhua}.png（3/6/9/12/15/18 连）
    /// - 四层加法光效错拍（全屏泛光 → 放射+白芯 → 能量团 → 白热核 → 六角星芒 + 残影扩散 + 挤压拉伸 + 交替倾斜 + 逐位错帧入场）
    /// - 粒子跟第 10 帧炸开同步喷出（金箔 + 档位色能量屑 + 里程碑星屑）
    /// </summary>
    public sealed class BattleComboDisplay
    {
        private static readonly string[] TierStyleNames = { "gold", "ice", "amber", "blood", "violet", "gold", "mythic" };

        private const float PopEnd = 20f;
        private const float HoldEnd = 84f;
        private const float TotalEnd = 116f;
        private const float GhostEnd = 22f;
        private const float JitterEnd = 16f;
        private const float TiltEnd = 13f;
        private const float ChargeEnd = 7f;
        private const float FlashEnd = 18f;
        private const float RaysEnd = 40f;
        private const float EnergyBurstEnd = 18f;
        private const float EnergyHoldEnd = 28f;
        private const float EnergySettleEnd = 52f;
        private const float FlareInEnd = 20f;
        private const float FlareSettleEnd = 48f;
        private const float ShockEnd = 18f;
        private const float DigitStagger = 4f;
        private const float DigitPop = 14f;

        private sealed class ComboParticle
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Pos;
            public Vector2 Vel;
            public float Gravity;
            public float Drag;
            public float Life;
            public float MaxLife;
            public float BaseAlpha;
            public Color Color;
        }

        private readonly BattleLayoutMetrics _L;
        private readonly double _leaderComboBonus;

        private RectTransform _rootRt;
        private CanvasGroup _rootCg;
        private Image _flashImg;
        private RectTransform _shockOuterRt;
        private Image _shockOuterImg;
        private RectTransform _shockInnerRt;
        private Image _shockInnerImg;
        private RectTransform _raysRt;
        private Image _raysImg;
        private RectTransform _raysCoreRt;
        private Image _raysCoreImg;
        private RectTransform _energyRt;
        private Image _energyImg;
        private RectTransform _hotRt;
        private Image _hotImg;
        private RectTransform _starFlareRt;
        private Image _starFlareImg;
        private RectTransform _particleLayerRt;

        private RectTransform _popRt;
        private CanvasGroup _popCg;
        private RectTransform _flareRt;
        private Image _flareImg;
        private RectTransform _milestoneRt;
        private Image _milestoneImg;
        private RectTransform _ghostRowRt;
        private CanvasGroup _ghostCg;
        private RectTransform _ghostNumRowRt;
        private RectTransform _ghostSuffixRt;
        private Image _ghostSuffixImg;

        private RectTransform _mainRowRt;
        private RectTransform _numRowRt;
        private RectTransform _suffixRt;
        private Image _suffixImg;
        private Text _mulText;

        private readonly List<RectTransform> _digitRts = new List<RectTransform>();
        private readonly List<Image> _digitImgs = new List<Image>();
        private readonly List<ComboParticle> _particles = new List<ComboParticle>();

        // Anim runtime state
        private bool _active;
        private bool _inBattle;
        private bool _pendingBurst;
        private int _combo;
        private int _tier;
        private bool _isMilestone;
        private float _timer;
        private float _initScale;
        private float _tiltDir = 1f;
        private float _anchorY750;
        private float _rowW750;
        private float _baseSz750;
        private float _burst;
        private float _energyPeak;
        private float _energyBaseW, _energyBaseH;
        private float _hotBaseW, _hotBaseH;
        private float _raysBaseW, _raysBaseH;
        private float _starBaseW, _starBaseH;
        private float _msBaseW, _msBaseH;
        private float _flareBaseSz;
        private float _fxFlipX = 1f;
        private float _fxFlipY = 1f;
        private float _raysSpinDeg;
        private bool _childrenBuilt;
        private bool _fxBurstOnly;
        private Vector2? _customAnchor750;

        public BattleComboDisplay(BattleLayoutMetrics layout, double leaderComboBonus = 0.0)
        {
            _L = layout;
            _leaderComboBonus = leaderComboBonus;
        }

        /// <summary>启用纯特效爆发模式：不再在棋盘上方重复绘制第二套连击字与 x1.5，只为正中统一 PAD 连击台注入冲击波、圣光与金箔粒子！</summary>
        public void SetFxBurstOnly(bool fxOnly) => _fxBurstOnly = fxOnly;

        /// <summary>绑定屏幕正中心锚点（与 BattleHudView 统一总倍率台同轴，绝不漂浮遮挡棋盘）。</summary>
        public void SetCenterAnchor(Vector2 center750) => _customAnchor750 = center750;

        public void Build(Transform parent)
        {
            // 首帧仅挂轻量空壳 Sub-Canvas，将 20 个隐藏子特效节点与 6 张贴图加载延后至第 2 帧或首次连击按需构建
            _rootRt = UiKit.CreateRect("ComboDisplayRoot", parent);
            _L.SetCenter(_rootRt, BattleLayoutMetrics.LogicW * 0.5f, _L.BoardY + _L.BoardH * 0.28f, 10f, 10f);
            BattleSubCanvas.Attach(_rootRt, interactive: false);
            _rootCg = _rootRt.gameObject.AddComponent<CanvasGroup>();
            _rootRt.gameObject.SetActive(false);
            _childrenBuilt = false;
        }

        public void EnsureBuilt()
        {
            if (_childrenBuilt || _rootRt == null) return;
            _childrenBuilt = true;
            var addMat = BattleMaterials.Additive;

            // 1. 全屏泛光（加法白片）
            _flashImg = UiKit.CreateImage("ComboFlash", _rootRt, new Color(1, 1, 1, 0));
            if (addMat != null) _flashImg.material = addMat;
            UiKit.AnchorCenter((RectTransform)_flashImg.transform, 0f, 0f, _L.Px(BattleLayoutMetrics.LogicW * 1.4f), _L.Px(_L.LogicH * 2f));
            _flashImg.gameObject.SetActive(false);

            // 2. 双圈椭圆冲击波
            var ringSp = BattleMaterials.ThinRingSprite();
            _shockOuterImg = UiKit.CreateImage("ShockOuter", _rootRt, Color.white);
            _shockOuterImg.sprite = ringSp;
            if (addMat != null) _shockOuterImg.material = addMat;
            _shockOuterRt = UiKit.AnchorCenter((RectTransform)_shockOuterImg.transform, 0f, 0f, 10f, 10f);
            _shockOuterImg.gameObject.SetActive(false);

            _shockInnerImg = UiKit.CreateImage("ShockInner", _rootRt, Color.white);
            _shockInnerImg.sprite = ringSp;
            if (addMat != null) _shockInnerImg.material = addMat;
            _shockInnerRt = UiKit.AnchorCenter((RectTransform)_shockInnerImg.transform, 0f, 0f, 10f, 10f);
            _shockInnerImg.gameObject.SetActive(false);

            // 3. 放射彩色 + 放射白芯
            _raysImg = MakeAddSprite("Rays", _rootRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png", addMat, out _raysRt);
            _raysCoreImg = MakeAddSprite("RaysCore", _rootRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_rays_core.png", addMat, out _raysCoreRt);

            // 4. 能量团 + 白热核 + 六角星芒
            _energyImg = MakeAddSprite("Energy", _rootRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_energy.png", addMat, out _energyRt);
            _hotImg = MakeAddSprite("HotCore", _rootRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_flare.png", addMat, out _hotRt);
            _starFlareImg = MakeAddSprite("StarFlare", _rootRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png", addMat, out _starFlareRt);

            // 5. 粒子层
            _particleLayerRt = UiKit.CreateRect("ComboParticles", _rootRt);
            UiKit.AnchorCenter(_particleLayerRt, 0f, 0f, 10f, 10f);

            // 6. 文字冲击层 _pop
            _popRt = UiKit.CreateRect("ComboPop", _rootRt);
            UiKit.AnchorCenter(_popRt, 0f, 0f, 10f, 10f);
            _popCg = _popRt.gameObject.AddComponent<CanvasGroup>();

            _flareImg = MakeAddSprite("MsFlare", _popRt, "subpackages/pkg-battle/images/ui/battle/combo/combo_flare.png", addMat, out _flareRt);
            _milestoneImg = UiKit.CreateImage("MilestoneStamp", _popRt, Color.white);
            _milestoneImg.preserveAspect = true;
            _milestoneRt = UiKit.AnchorCenter((RectTransform)_milestoneImg.transform, 0f, 0f, 120f, 60f);
            _milestoneImg.gameObject.SetActive(false);

            // 残影行（ADD）
            _ghostRowRt = UiKit.CreateRect("GhostRow", _popRt);
            UiKit.AnchorCenter(_ghostRowRt, 0f, 0f, 10f, 10f);
            _ghostCg = _ghostRowRt.gameObject.AddComponent<CanvasGroup>();
            _ghostNumRowRt = UiKit.CreateRect("GhostNums", _ghostRowRt);
            UiKit.AnchorCenter(_ghostNumRowRt, 0f, 0f, 10f, 10f);
            _ghostSuffixImg = UiKit.CreateImage("GhostSuffix", _ghostRowRt, Color.white);
            _ghostSuffixImg.preserveAspect = true;
            if (addMat != null) _ghostSuffixImg.material = addMat;
            _ghostSuffixRt = UiKit.AnchorCenter((RectTransform)_ghostSuffixImg.transform, 0f, 0f, 80f, 60f);
            _ghostRowRt.gameObject.SetActive(false);

            // 主文字行（数字位图 + 「连击」位图）
            _mainRowRt = UiKit.CreateRect("MainRow", _popRt);
            UiKit.AnchorCenter(_mainRowRt, 0f, 0f, 10f, 10f);
            _numRowRt = UiKit.CreateRect("NumRow", _mainRowRt);
            UiKit.AnchorCenter(_numRowRt, 0f, 0f, 10f, 10f);
            _suffixImg = UiKit.CreateImage("Suffix", _mainRowRt, Color.white);
            _suffixImg.preserveAspect = true;
            _suffixRt = UiKit.AnchorCenter((RectTransform)_suffixImg.transform, 0f, 0f, 80f, 60f);

            // 倍率文字 x1.5
            _mulText = UiKit.CreateText("MulText", _rootRt, "x1.0", _L.FontPx(24.8f), UiTheme.Hex(0xFFE082), TextAnchor.UpperCenter, bold: true);
            _mulText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_mulText, UiTheme.Hex(0x1A1028), 2.4f);
        }

        private static Image MakeAddSprite(string name, Transform parent, string path, Material addMat, out RectTransform rt)
        {
            var img = UiKit.CreateSpriteImage(name, parent, path, preserveAspect: false);
            if (addMat != null) img.material = addMat;
            rt = UiKit.AnchorCenter((RectTransform)img.transform, 0f, 0f, 100f, 100f);
            img.gameObject.SetActive(false);
            return img;
        }

        public void Show(int combo)
        {
            if (combo <= 0 || _rootRt == null) return;
            EnsureBuilt();
            _tier = BattleLayoutMetrics.GetComboTier(combo);
            bool isLow = _tier == 0;
            float anchorX = _customAnchor750.HasValue ? _customAnchor750.Value.x : BattleLayoutMetrics.LogicW * 0.5f;
            _anchorY750 = _customAnchor750.HasValue ? _customAnchor750.Value.y : (_L.BoardY + _L.BoardH * (isLow ? 0.08f : 0.16f));
            _L.SetCenter(_rootRt, anchorX, _anchorY750, 10f, 10f);
            _rootRt.gameObject.SetActive(true);
            _rootCg.alpha = 1f;

            if (combo < 2)
            {
                _combo = combo;
                _burst = ComputeBurst(combo);
                SpawnComboParticles(combo);
                _pendingBurst = false;
                _popRt.gameObject.SetActive(false);
                _mulText.gameObject.SetActive(false);
                HideFxLayers();
                _active = false;
                return;
            }

            _combo = combo;
            _isMilestone = BattleLayoutMetrics.IsComboMilestone(combo);
            _burst = ComputeBurst(combo);
            float S2 = BattleLayoutMetrics.LogicW / 375f; // 2.0f
            _baseSz750 = (_tier >= 4 ? 66f : _tier >= 3 ? 58f : _tier >= 2 ? 50f : _tier >= 1 ? 44f : 32f) * S2;
            _initScale = Mathf.Lerp(1.65f, _isMilestone ? 2.45f : 2.10f, _burst);
            _tiltDir = combo % 2 == 0 ? 1f : -1f;
            _fxFlipX = UnityEngine.Random.value < 0.5f ? 1f : -1f;
            _fxFlipY = UnityEngine.Random.value < 0.5f ? 1f : -1f;
            _raysSpinDeg = UnityEngine.Random.Range(0f, 180f);
            _timer = 0f;
            _inBattle = true;
            _pendingBurst = true;
            _active = true;

            if (_fxBurstOnly)
            {
                _rowW750 = 260f;
                _popRt.gameObject.SetActive(false);
                _mulText.gameObject.SetActive(false);
                LayoutFxMetrics();
                UpdateVisuals(0f);
                return;
            }

            _popRt.gameObject.SetActive(true);
            _popRt.anchoredPosition = Vector2.zero;
            _mulText.gameObject.SetActive(true);

            LayoutStamps(combo);
            LayoutFxMetrics();
            _popRt.localScale = Vector3.one * _initScale;
            _popCg.alpha = isLow ? 0.7f : 1f;
            UpdateVisuals(0f);
        }

        public void Hide(bool immediate = false)
        {
            _inBattle = false;
            _pendingBurst = false;
            if (!immediate && _active && _timer > HoldEnd)
            {
                _timer = HoldEnd;
            }
            if (immediate && _rootRt != null)
            {
                _active = false;
                _rootRt.gameObject.SetActive(false);
                if (_childrenBuilt)
                {
                    HideFxLayers();
                    ClearParticles();
                }
            }
        }

        public void Update(float dt)
        {
            if (!_childrenBuilt) return;
            UpdateParticles(dt);
            if (!_active || _rootRt == null || !_rootRt.gameObject.activeSelf) return;

            if (_pendingBurst && _timer >= ChargeEnd)
            {
                _pendingBurst = false;
                SpawnComboParticles(_combo);
            }

            if (_timer < TotalEnd)
            {
                _timer += dt * 60f;
            }

            float t = _timer;
            float S2 = BattleLayoutMetrics.LogicW / 375f;
            float scale;
            float alpha = 1f;
            float offsetY750 = 0f;
            float stretch = 0f;

            if (t <= PopEnd)
            {
                float p = t / PopEnd;
                if (p < 0.18f) scale = _initScale - (_initScale - 0.6f) * (p / 0.18f);
                else if (p < 0.48f) scale = 0.6f + 0.68f * ((p - 0.18f) / 0.30f);
                else if (p < 0.72f) scale = 1.28f - 0.28f * ((p - 0.48f) / 0.24f);
                else scale = 1.0f + 0.05f * ((p - 0.72f) / 0.28f);
                offsetY750 = p < 0.4f ? (1f - p / 0.4f) * 14f * S2 : 0f;
                if (p < 0.3f) stretch = (1f - p / 0.3f) * 0.34f;
            }
            else if (_inBattle)
            {
                scale = 1.03f;
            }
            else if (t <= HoldEnd)
            {
                scale = 1.03f + Mathf.Sin((t - PopEnd) * 0.18f) * 0.055f;
                offsetY750 = Mathf.Sin((t - PopEnd) * 0.09f) * -1.5f * S2;
            }
            else
            {
                float fadeP = Mathf.Clamp01((t - HoldEnd) / (TotalEnd - HoldEnd));
                scale = 1.03f - 0.16f * fadeP;
                alpha = 1f - fadeP;
                offsetY750 = -fadeP * 30f * S2;
                if (fadeP >= 1f)
                {
                    _active = false;
                    _rootRt.gameObject.SetActive(false);
                    return;
                }
            }

            float jx750 = 0f, jy750 = 0f;
            if (t < JitterEnd && _burst >= 0.4f)
            {
                float k = (1f - t / JitterEnd) * (_isMilestone ? 1.8f + _tier : 0.7f) * S2 * _burst;
                jx750 = UnityEngine.Random.Range(-k, k);
                jy750 = UnityEngine.Random.Range(-k, k);
            }

            _popRt.localScale = new Vector3(scale * (1f + stretch), scale * (1f - stretch * 0.55f), 1f);
            _popCg.alpha = alpha * (_tier == 0 ? 0.7f : 1f);
            _popRt.anchoredPosition = new Vector2(_L.Px(jx750), -_L.Px(offsetY750 + jy750));
            _rootCg.alpha = alpha;

            float tiltRad = t < TiltEnd ? _tiltDir * 0.17f * Mathf.Pow(1f - t / TiltEnd, 2f) : 0f;
            float tiltDeg = -tiltRad * Mathf.Rad2Deg;
            _mainRowRt.localEulerAngles = new Vector3(0, 0, tiltDeg);
            _ghostRowRt.localEulerAngles = new Vector3(0, 0, tiltDeg);

            UpdateVisuals(t);
        }

        private void LayoutStamps(int combo)
        {
            bool isMega = _tier >= 4;
            bool isSuper = _tier >= 2;
            float numH750 = _baseSz750 * (isMega ? 1.35f : isSuper ? 1.22f : 1.10f);
            float sufH750 = _baseSz750 * (isMega ? 0.95f : isSuper ? 0.88f : 0.82f);
            float gap750 = Mathf.Max(12f, _baseSz750 * 0.12f);

            string styleName = TierStyleNames[Mathf.Clamp(_tier, 0, TierStyleNames.Length - 1)];
            float numW750 = BuildDigitRow(_numRowRt, combo, numH750, styleName, isGhost: false);

            var sufSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_label_{styleName}.png");
            _suffixImg.sprite = sufSp;
            float sufAspect = sufSp != null && sufSp.rect.height > 0 ? sufSp.rect.width / sufSp.rect.height : 1.8f;
            float sufW750 = sufH750 * sufAspect;
            _suffixRt.sizeDelta = new Vector2(_L.Px(sufW750), _L.Px(sufH750));

            float totalW750 = numW750 + gap750 + sufW750;
            _rowW750 = totalW750;
            _numRowRt.anchoredPosition = new Vector2(_L.Px(-totalW750 * 0.5f + numW750 * 0.5f), 0f);
            _suffixRt.anchoredPosition = new Vector2(_L.Px(-totalW750 * 0.5f + numW750 + gap750 + sufW750 * 0.5f), -_L.Px(_baseSz750 * 0.06f));

            // 残影行
            BuildDigitRow(_ghostNumRowRt, combo, numH750, styleName, isGhost: true);
            _ghostSuffixImg.sprite = sufSp;
            _ghostSuffixImg.color = MainColorForTier(_tier);
            _ghostSuffixRt.sizeDelta = _suffixRt.sizeDelta;
            _ghostNumRowRt.anchoredPosition = _numRowRt.anchoredPosition;
            _ghostSuffixRt.anchoredPosition = _suffixRt.anchoredPosition;

            // 倍率文字
            double mul = Formulas.ComboMultiplier(combo, _leaderComboBonus);
            _mulText.text = $"x{mul:0.0}";
            _mulText.fontSize = _L.FontPx(_baseSz750 * 0.42f);
            _mulText.color = MainColorForTier(_tier);
            UiKit.AnchorCenter((RectTransform)_mulText.transform, 0f, -_L.Px(_baseSz750 * 0.72f), _L.Px(260f), _L.Px(60f));

            // 里程碑印章
            string msKey = MilestoneKeyForCombo(combo);
            if (!string.IsNullOrEmpty(msKey))
            {
                var msSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_ms_{msKey}.png");
                _milestoneImg.sprite = msSp;
                float msH750 = _baseSz750 * (isMega ? 1.35f : 1.20f);
                float msAsp = msSp != null && msSp.rect.height > 0 ? msSp.rect.width / msSp.rect.height : 2.2f;
                _msBaseW = _L.Px(msH750 * msAsp);
                _msBaseH = _L.Px(msH750);
                _milestoneRt.sizeDelta = new Vector2(_msBaseW, _msBaseH);
                _milestoneRt.anchoredPosition = new Vector2(0f, _L.Px(_baseSz750 * 1.55f));
                _milestoneImg.gameObject.SetActive(true);

                _flareBaseSz = _L.Px(_baseSz750 * 2.8f);
                _flareRt.sizeDelta = new Vector2(_flareBaseSz, _flareBaseSz);
                _flareRt.anchoredPosition = _milestoneRt.anchoredPosition;
                _flareImg.color = MainColorForTier(_tier);
                _flareImg.gameObject.SetActive(true);
            }
            else
            {
                _milestoneImg.gameObject.SetActive(false);
                _flareImg.gameObject.SetActive(false);
            }
        }

        private float BuildDigitRow(RectTransform row, int combo, float targetH750, string styleName, bool isGhost)
        {
            UiKit.ClearChildren(row);
            if (!isGhost) { _digitRts.Clear(); _digitImgs.Clear(); }
            string s = combo.ToString();
            float overlap750 = targetH750 * 0.08f;
            var widths = new float[s.Length];
            var imgs = new Image[s.Length];
            var addMat = BattleMaterials.Additive;
            Color ghostTint = MainColorForTier(_tier);
            float totalW = 0f;

            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{styleName}_{ch}.png");
                float asp = sp != null && sp.rect.height > 0 ? sp.rect.width / sp.rect.height : 0.72f;
                float w750 = targetH750 * asp;
                widths[i] = w750;
                totalW += w750 - overlap750;

                var img = UiKit.CreateImage($"D_{i}", row, isGhost ? ghostTint : Color.white);
                img.sprite = sp;
                img.preserveAspect = true;
                if (isGhost && addMat != null) img.material = addMat;
                var rt = UiKit.AnchorCenter((RectTransform)img.transform, 0f, 0f, _L.Px(w750), _L.Px(targetH750));
                imgs[i] = img;
                if (!isGhost) { _digitRts.Add(rt); _digitImgs.Add(img); }
            }
            totalW += overlap750;

            float x = -totalW * 0.5f;
            for (int i = 0; i < s.Length; i++)
            {
                ((RectTransform)imgs[i].transform).anchoredPosition = new Vector2(_L.Px(x + widths[i] * 0.5f), 0f);
                x += widths[i] - overlap750;
            }
            return totalW;
        }

        private void LayoutFxMetrics()
        {
            Color tint = FxTintForTier(_tier);
            float b = _burst;

            float energyW750 = Mathf.Min(
                Mathf.Max(_rowW750 * Mathf.Lerp(1.35f, 2.25f, b), _baseSz750 * Mathf.Lerp(2.4f, 4.6f, b)),
                BattleLayoutMetrics.LogicW * Mathf.Lerp(0.72f, 1.15f, b));
            _energyBaseW = _L.Px(energyW750);
            _energyBaseH = _energyBaseW * Mathf.Lerp(0.52f, 0.66f, b);
            _energyImg.color = tint;
            _energyPeak = EnergyAlphaForTier(_tier) * Mathf.Lerp(0.7f, 1f, b);

            float hotW750 = energyW750 * Mathf.Lerp(0.22f, 0.34f, b) * (_tier == 5 ? 1.15f : 1f);
            _hotBaseW = _L.Px(hotW750);
            _hotBaseH = _hotBaseW * 0.62f;
            _hotImg.color = UiTheme.Hex(0xFFFAF0);

            float raysW750 = Mathf.Min(_rowW750 * Mathf.Lerp(1.6f, 3.4f, b), BattleLayoutMetrics.LogicW * Mathf.Lerp(0.85f, 1.65f, b));
            _raysBaseW = _L.Px(raysW750);
            _raysBaseH = _raysBaseW * Mathf.Lerp(0.55f, 0.72f, b);
            _raysImg.color = tint;
            _raysCoreImg.color = Color.white;

            float starW750 = _rowW750 * Mathf.Lerp(1.05f, 1.9f, b);
            _starBaseW = _L.Px(starW750);
            _starBaseH = _starBaseW * 0.50f;
            _starFlareImg.color = UiTheme.Hex(0xFFECBE);

            _starFlareImg.gameObject.SetActive(b >= 0.42f);
            _flashImg.gameObject.SetActive(b >= 0.42f);
        }

        private void UpdateVisuals(float t)
        {
            Color tint = FxTintForTier(_tier);
            float b = _burst;

            // Flash
            if (_flashImg.gameObject.activeSelf)
            {
                if (t < ChargeEnd) _flashImg.color = new Color(1, 1, 1, 0);
                else if (t > FlashEnd) _flashImg.gameObject.SetActive(false);
                else
                {
                    float p = Mathf.Clamp01((t - ChargeEnd) / (FlashEnd - ChargeEnd));
                    float a = Mathf.Pow(1f - p, 1.4f) * Mathf.Lerp(0.08f, 0.34f, b);
                    _flashImg.color = new Color(1, 1, 1, a);
                }
            }

            // Elliptical shock rings
            bool showShock = b >= 0.4f && t >= ChargeEnd && t <= ChargeEnd + ShockEnd;
            _shockOuterImg.gameObject.SetActive(showShock);
            _shockInnerImg.gameObject.SetActive(showShock);
            if (showShock)
            {
                float p = (t - ChargeEnd) / ShockEnd;
                float r750 = _baseSz750 * (0.28f + BattleEasings.Snap(p) * Mathf.Lerp(2.1f, 5.4f, b));
                float a = Mathf.Pow(1f - p, 1.15f) * Mathf.Lerp(0.38f, 0.95f, b);
                _shockOuterRt.sizeDelta = new Vector2(_L.Px(r750 * 2.9f), _L.Px(r750 * 1.4f));
                _shockOuterImg.color = new Color(tint.r, tint.g, tint.b, a);
                _shockInnerRt.sizeDelta = new Vector2(_L.Px(r750 * 2.24f), _L.Px(r750 * 1.08f));
                _shockInnerImg.color = new Color(1f, 1f, 1f, a * 0.8f);
            }

            // Rays
            if (t <= RaysEnd)
            {
                float mul, a;
                if (t <= ChargeEnd)
                {
                    float p = t / ChargeEnd;
                    mul = 0.22f - 0.10f * p;
                    a = 0.10f + 0.22f * p;
                }
                else
                {
                    float p = (t - ChargeEnd) / (RaysEnd - ChargeEnd);
                    mul = 0.14f + Mathf.Lerp(0.85f, 2.15f, b) * BattleEasings.Snap(Mathf.Min(1f, p / 0.38f));
                    float env = p < 0.08f ? p / 0.08f : (p > 0.5f ? Mathf.Max(0f, (1f - p) / 0.5f) : 1f);
                    a = env * Mathf.Lerp(0.55f, 1f, b);
                }
                _raysImg.gameObject.SetActive(true);
                _raysCoreImg.gameObject.SetActive(true);
                _raysRt.localEulerAngles = new Vector3(0, 0, _raysSpinDeg);
                _raysCoreRt.localEulerAngles = new Vector3(0, 0, _raysSpinDeg);
                _raysRt.sizeDelta = new Vector2(_raysBaseW * mul, _raysBaseH * mul);
                _raysCoreRt.sizeDelta = _raysRt.sizeDelta;
                _raysRt.localScale = new Vector3(_fxFlipX, _fxFlipY, 1f);
                _raysCoreRt.localScale = new Vector3(_fxFlipX, _fxFlipY, 1f);
                _raysImg.color = new Color(tint.r, tint.g, tint.b, a);
                _raysCoreImg.color = new Color(1f, 1f, 1f, a * 0.9f);
            }
            else
            {
                _raysImg.gameObject.SetActive(false);
                _raysCoreImg.gameObject.SetActive(false);
            }

            // Energy body
            {
                float mul, a;
                float peak = Mathf.Lerp(1.15f, 2.0f, b);
                if (t <= ChargeEnd)
                {
                    float p = t / ChargeEnd;
                    mul = 0.68f - 0.36f * p;
                    a = _energyPeak * (0.22f + 0.55f * p);
                }
                else if (t <= EnergyBurstEnd)
                {
                    float p = (t - ChargeEnd) / (EnergyBurstEnd - ChargeEnd);
                    mul = 0.32f + (peak - 0.32f) * BattleEasings.Snap(p);
                    a = _energyPeak * Mathf.Lerp(1.05f, 1.28f, b);
                }
                else if (t <= EnergyHoldEnd)
                {
                    mul = peak;
                    a = _energyPeak * Mathf.Lerp(1.05f, 1.2f, b);
                }
                else if (t <= EnergySettleEnd)
                {
                    float p = (t - EnergyHoldEnd) / (EnergySettleEnd - EnergyHoldEnd);
                    mul = peak - (peak - 1f) * p;
                    a = _energyPeak * Mathf.Lerp(1.05f, 1.2f, b);
                }
                else
                {
                    mul = 1f;
                    a = _energyPeak;
                }
                _energyImg.gameObject.SetActive(true);
                _energyRt.sizeDelta = new Vector2(_energyBaseW * mul, _energyBaseH * mul);
                _energyRt.localScale = new Vector3(_fxFlipX, _fxFlipY, 1f);
                _energyImg.color = new Color(tint.r, tint.g, tint.b, Mathf.Clamp01(a));
            }

            // Hot core
            {
                float mul, a;
                float peak = Mathf.Lerp(1.05f, 2.42f, b);
                if (t <= ChargeEnd)
                {
                    float p = t / ChargeEnd;
                    mul = 0.7f - 0.28f * p;
                    a = 0.5f + 0.5f * p;
                }
                else if (t <= EnergyBurstEnd)
                {
                    float p = (t - ChargeEnd) / (EnergyBurstEnd - ChargeEnd);
                    mul = 0.42f + (peak - 0.42f) * BattleEasings.Snap(p);
                    a = Mathf.Lerp(0.7f, 1f, b);
                }
                else
                {
                    float p = Mathf.Clamp01((t - EnergyBurstEnd) / (EnergySettleEnd - EnergyBurstEnd));
                    mul = peak - (peak - 1f) * p;
                    a = Mathf.Lerp(0.7f, 1f, b) - 0.55f * p;
                }
                _hotImg.gameObject.SetActive(true);
                _hotRt.sizeDelta = new Vector2(_hotBaseW * mul, _hotBaseH * mul);
                _hotImg.color = new Color(1f, 0.98f, 0.94f, Mathf.Clamp01(a));
            }

            // Star flare
            if (_starFlareImg.gameObject.activeSelf)
            {
                float cap = Mathf.Lerp(0.35f, 1f, b);
                float mul, a;
                if (t <= ChargeEnd)
                {
                    float p = t / ChargeEnd;
                    mul = 0.4f + 0.1f * p;
                    a = 0.15f * p * cap;
                }
                else if (t <= FlareInEnd)
                {
                    float p = (t - ChargeEnd) / (FlareInEnd - ChargeEnd);
                    mul = 0.5f + Mathf.Lerp(0.7f, 1.7f, b) * BattleEasings.Snap(p);
                    a = (0.2f + 0.8f * BattleEasings.Snap(p)) * cap;
                }
                else if (t <= FlareSettleEnd)
                {
                    float p = (t - FlareInEnd) / (FlareSettleEnd - FlareInEnd);
                    float peak = 0.5f + Mathf.Lerp(0.7f, 1.7f, b);
                    mul = peak - (peak - 1.2f) * p;
                    a = (1f - 0.55f * p) * cap;
                }
                else
                {
                    mul = 1.3f;
                    a = 0.45f * cap;
                }
                _starFlareRt.sizeDelta = new Vector2(_starBaseW * mul, _starBaseH * mul);
                _starFlareRt.localScale = new Vector3(_fxFlipX, 1f, 1f);
                _starFlareImg.color = new Color(1f, 0.925f, 0.745f, Mathf.Clamp01(a));
            }

            // Ghost expanding row
            if (t <= GhostEnd)
            {
                float p = t / GhostEnd;
                _ghostRowRt.gameObject.SetActive(true);
                _ghostRowRt.localScale = Vector3.one * (1.06f + p * Mathf.Lerp(0.45f, 1.35f, b));
                _ghostCg.alpha = (1f - p) * Mathf.Lerp(0.4f, 0.7f, b);
            }
            else
            {
                _ghostRowRt.gameObject.SetActive(false);
            }

            // Digit staggered slam
            for (int i = 0; i < _digitRts.Count; i++)
            {
                float st = t - i * DigitStagger;
                if (st <= 0f)
                {
                    _digitImgs[i].color = new Color(1, 1, 1, 0);
                    _digitRts[i].localScale = Vector3.one * 1.9f;
                }
                else if (st < DigitPop)
                {
                    float p = st / DigitPop;
                    _digitImgs[i].color = Color.white;
                    _digitRts[i].localScale = Vector3.one * (1.9f - 0.9f * p);
                }
                else
                {
                    _digitImgs[i].color = Color.white;
                    _digitRts[i].localScale = Vector3.one;
                }
            }

            // Milestone stamp pulse
            float msT = _inBattle ? Mathf.Min(t, 72f) : t;
            if (_milestoneImg.gameObject.activeSelf)
            {
                if (msT > 100f)
                {
                    _milestoneImg.gameObject.SetActive(false);
                    _flareImg.gameObject.SetActive(false);
                }
                else
                {
                    float pulse = msT <= 58f ? 1f + (1f - msT / 58f) * 0.35f : 1f;
                    _milestoneRt.localScale = Vector3.one * pulse;
                    if (msT <= 58f)
                    {
                        _flareImg.gameObject.SetActive(true);
                        var fc = MainColorForTier(_tier);
                        fc.a = Mathf.Max(0f, 1f - msT / 50f) * 0.9f;
                        _flareImg.color = fc;
                        _flareRt.localEulerAngles = new Vector3(0, 0, -msT * 5.7f);
                        _flareRt.localScale = Vector3.one * (1f + (1f - msT / 50f) * 0.4f);
                    }
                    else
                    {
                        _flareImg.gameObject.SetActive(false);
                    }
                }
            }
        }

        private void SpawnComboParticles(int combo)
        {
            if (_particleLayerRt == null) return;
            int tier = BattleLayoutMetrics.GetComboTier(combo);
            bool isMs = BattleLayoutMetrics.IsComboMilestone(combo);
            float b = ComputeBurst(combo);
            float speedMul = Mathf.Lerp(0.7f, 1.7f, b);
            float sizeMul = Mathf.Lerp(0.85f, 1.55f, b);
            float sz750 = Mathf.Min(19f * sizeMul, 24f);
            int motesCount = Mathf.RoundToInt(Mathf.Lerp(5f, 22f, b)) + (isMs ? 8 : 0);

            var flakeSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_gold_flake.png")
                ?? AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/p_spark.png");
            var starSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_pet_star.png") ?? flakeSp;
            Color tint = FxTintForTier(tier);

            if (b >= 0.42f)
            {
                EmitParticles(flakeSp, tint, Mathf.RoundToInt(motesCount * 0.65f), 560f * speedMul, 80f, sz750 * 1.1f, 0.48f, 0.91f, 1f);
            }
            EmitParticles(flakeSp, tint, motesCount, 260f * speedMul, 130f, sz750 * 1.25f, isMs ? 1.15f : 0.95f, 0.97f, 0.95f);

            int goldCount = Mathf.RoundToInt(Mathf.Lerp(4f, 16f, b)) + (isMs ? 6 : 0);
            EmitParticles(flakeSp, UiTheme.Hex(0xFFF2D0), goldCount, 480f * speedMul, 90f, sz750, isMs ? 0.85f : 0.70f, 0.92f, 1f);

            if (isMs)
            {
                EmitParticles(starSp, MainColorForTier(tier), tier >= 4 ? 14 : 10, 520f * speedMul, 60f, sz750 + 6f, 1.05f, 0.93f, 0.95f);
            }
        }

        private void EmitParticles(Sprite sp, Color col, int count, float speed750, float grav750, float size750, float life, float drag, float alpha)
        {
            var addMat = BattleMaterials.Additive;
            float szPx = _L.Px(size750);
            for (int i = 0; i < count; i++)
            {
                if (_particles.Count > 110) break;
                var img = UiKit.CreateImage("CP", _particleLayerRt, col);
                img.sprite = sp;
                img.preserveAspect = true;
                if (addMat != null) img.material = addMat;
                var rt = UiKit.AnchorCenter((RectTransform)img.transform, 0f, 0f, szPx, szPx);
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = _L.Px(speed750 * UnityEngine.Random.Range(0.45f, 1.35f));
                _particles.Add(new ComboParticle
                {
                    Rt = rt,
                    Img = img,
                    Pos = Vector2.zero,
                    Vel = new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd),
                    Gravity = _L.Px(grav750),
                    Drag = drag,
                    Life = life * UnityEngine.Random.Range(0.8f, 1.15f),
                    MaxLife = life,
                    BaseAlpha = alpha,
                    Color = col,
                });
            }
        }

        private void UpdateParticles(float dt)
        {
            float frames = dt * 60f;
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life -= dt;
                if (p.Life <= 0f || p.Rt == null)
                {
                    if (p.Rt != null) UnityEngine.Object.Destroy(p.Rt.gameObject);
                    _particles.RemoveAt(i);
                    continue;
                }
                float damp = Mathf.Pow(p.Drag, frames);
                p.Vel *= damp;
                p.Vel.y -= p.Gravity * dt; // Unity Y 向上，重力向下
                p.Pos += p.Vel * dt;
                p.Rt.anchoredPosition = p.Pos;
                float u = Mathf.Clamp01(p.Life / p.MaxLife);
                var c = p.Color;
                c.a = p.BaseAlpha * u;
                p.Img.color = c;
                p.Rt.localScale = Vector3.one * (0.4f + 0.6f * u);
            }
        }

        private void ClearParticles()
        {
            for (int i = 0; i < _particles.Count; i++)
                if (_particles[i].Rt != null) UnityEngine.Object.Destroy(_particles[i].Rt.gameObject);
            _particles.Clear();
        }

        private void HideFxLayers()
        {
            if (_flashImg != null) _flashImg.gameObject.SetActive(false);
            if (_shockOuterImg != null) _shockOuterImg.gameObject.SetActive(false);
            if (_shockInnerImg != null) _shockInnerImg.gameObject.SetActive(false);
            if (_raysImg != null) _raysImg.gameObject.SetActive(false);
            if (_raysCoreImg != null) _raysCoreImg.gameObject.SetActive(false);
            if (_energyImg != null) _energyImg.gameObject.SetActive(false);
            if (_hotImg != null) _hotImg.gameObject.SetActive(false);
            if (_starFlareImg != null) _starFlareImg.gameObject.SetActive(false);
        }

        private static float ComputeBurst(int combo)
        {
            float b = 0.28f + Mathf.Min(0.62f, Mathf.Max(0, combo - 2) * 0.045f);
            if (BattleLayoutMetrics.IsComboMilestone(combo))
                b += 0.10f + BattleLayoutMetrics.GetComboTier(combo) * 0.02f;
            return Mathf.Min(1f, b);
        }

        private static string MilestoneKeyForCombo(int combo)
        {
            switch (combo)
            {
                case 3: return "break";
                case 6: return "wushuang";
                case 9: return "shenwei";
                case 12: return "tianxuan";
                case 15: return "chuanshuo";
                case 18: return "shenhua";
                default: return null;
            }
        }

        private static Color MainColorForTier(int tier)
        {
            switch (tier)
            {
                case 1: return UiTheme.Hex(0x4D88FF);
                case 2: return UiTheme.Hex(0xFF8C00);
                case 3: return UiTheme.Hex(0xFF4D6A);
                case 4: return UiTheme.Hex(0x9D4DFF);
                case 5: return UiTheme.Hex(0xFFD700);
                case 6: return UiTheme.Hex(0xFF2A6A);
                default: return UiTheme.Hex(0xFFD700);
            }
        }

        private static Color FxTintForTier(int tier)
        {
            switch (tier)
            {
                case 1: return UiTheme.Hex(0x38CCFF);
                case 2: return UiTheme.Hex(0xFF2D95);
                case 3: return UiTheme.Hex(0xFF2A5A);
                case 4: return UiTheme.Hex(0xA24DFF);
                case 5: return UiTheme.Hex(0xFF600A);
                case 6: return UiTheme.Hex(0xFF2A6A);
                default: return UiTheme.Hex(0xFF961E);
            }
        }

        private static float EnergyAlphaForTier(int tier)
        {
            if (tier >= 5) return 0.70f;
            if (tier >= 4) return 0.66f;
            if (tier >= 3) return 0.60f;
            if (tier >= 2) return 0.54f;
            if (tier >= 1) return 0.42f;
            return 0.26f;
        }
    }
}
