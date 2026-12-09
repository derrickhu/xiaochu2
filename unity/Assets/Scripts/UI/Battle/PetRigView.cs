using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// Style A 国风仙侠 Spine 级多部件骨骼角色运行时控制器（支持 6~8 部件真关节 FK 驱动 + 自然眨眼 + 4-Beat 攻击编舞 + 受击保明闪白），
    /// 并对尚未分件的其余灵宠/敌人无缝回落至 PetTowerSpriteBend 接地呼吸弯曲着色器，确保全图鉴 100% 灵动鲜活！
    /// </summary>
    public sealed class PetRigView
    {
        private struct BonePose
        {
            public float RotDeg;
            public float Dx;
            public float Dy;
            public float Sx;
            public float Sy;

            public static readonly BonePose Identity = new BonePose { Sx = 1f, Sy = 1f };

            public static BonePose Lerp(BonePose a, BonePose b, float t) => new BonePose
            {
                RotDeg = Mathf.Lerp(a.RotDeg, b.RotDeg, t),
                Dx = Mathf.Lerp(a.Dx, b.Dx, t),
                Dy = Mathf.Lerp(a.Dy, b.Dy, t),
                Sx = Mathf.Lerp(a.Sx, b.Sx, t),
                Sy = Mathf.Lerp(a.Sy, b.Sy, t),
            };
        }

        private struct WorldBone
        {
            public Vector2 PosPx;
            public float RotDeg;
            public float Sx;
            public float Sy;
        }

        private sealed class PartRuntime
        {
            public PetPartSpec Spec;
            public RectTransform Rt;
            public Image Img;
        }

        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;

        private RectTransform _containerRt;
        private CanvasGroup _canvasGroup;
        private RectTransform _shadowRt;
        private Image _shadowImg;
        private RectTransform _rigRootRt;

        // Multi-part articulated mode
        private PetRigSpec _spec;
        private readonly List<PartRuntime> _parts = new List<PartRuntime>();
        private readonly List<PartRuntime> _fkOrder = new List<PartRuntime>();
        private readonly Dictionary<string, PartRuntime> _partByName = new Dictionary<string, PartRuntime>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, WorldBone> _worldBuf = new Dictionary<string, WorldBone>(16, StringComparer.OrdinalIgnoreCase);
        private readonly List<Image> _eyelidImgs = new List<Image>();
        private RectTransform _headRt;
        private Vector2 _torsoBaseOffsetPx;

        // Universal SpriteBend fallback mode
        private Image _fallbackImg;
        private RectTransform _fallbackRt;
        private bool _fallbackFacingLeft;

        // Shared per-actor material (drives luma-preserving colored hit-flash + bend)
        private Material _actorMat;
        private bool _isBendMat;

        private float _rigScaleUnity = 1f;
        private float _height750 = 180f;
        private float _baseX750;
        private float _baseY750;
        private float _phase;
        private float _time;
        private bool _facingRight = true;
        private bool _isMultiPart;
        private bool _alive = true;

        // Action & hit states
        private float _actionU;
        private bool _inAction;
        private float _hitU;
        private float _hitDur = 0.24f;
        private float _hitIntensity = 1f;
        private float _hitFreezeLeft;
        private float _flashLeft;
        private float _flashDur = 0.16f;
        private Color _flashColor = new Color(1f, 0.96f, 0.88f, 1f);
        private float _hopLeft;
        private float _hopDur = 0.28f;
        private Vector2 _worldOffset750;

        // Continuous whole-body status channels (driven by BattleStatusStageController -> PetTowerSpriteBend)
        private float _burnAmt;
        private float _defBreakAmt;
        private float _poisonAmt;
        private float _stunAmt;
        private float _rageAmt;
        private float _buffAmt;
        private Color _buffColor = new Color(1f, 0.82f, 0.28f, 1f);

        // Cached pose buffers (zero GC per frame)
        private readonly Dictionary<string, BonePose> _idleBuf = new Dictionary<string, BonePose>(16);
        private readonly Dictionary<string, BonePose> _poseBuf = new Dictionary<string, BonePose>(16);

        private static readonly int PropFlash = Shader.PropertyToID("_Flash");
        private static readonly int PropFlashAmount = Shader.PropertyToID("_FlashAmount");
        private static readonly int PropFlashColor = Shader.PropertyToID("_FlashColor");
        private static readonly int PropBurnAmt = Shader.PropertyToID("_BurnAmt");
        private static readonly int PropDefBreakAmt = Shader.PropertyToID("_DefBreakAmt");
        private static readonly int PropPoisonAmt = Shader.PropertyToID("_PoisonAmt");
        private static readonly int PropStunAmt = Shader.PropertyToID("_StunAmt");
        private static readonly int PropRageAmt = Shader.PropertyToID("_RageAmt");
        private static readonly int PropBuffAmt = Shader.PropertyToID("_BuffAmt");
        private static readonly int PropBuffColor = Shader.PropertyToID("_BuffColor");

        public RectTransform ContainerRt => _containerRt;
        public Vector2 BasePos750 => new Vector2(_baseX750, _baseY750);
        public Vector2 CenterWorld750 => new Vector2(_baseX750 + _worldOffset750.x, _baseY750 - _height750 * 0.48f + _worldOffset750.y);
        public PetRigArchetype Archetype => _spec != null ? _spec.Archetype : PetRigArchetype.Generic;
        public bool IsMultiPart => _isMultiPart;
        public float DisplayHeight750 => _height750;

        public PetRigView(BattleLayoutMetrics layout, MonoBehaviour host, float phaseOffset)
        {
            _L = layout;
            _host = host;
            _phase = phaseOffset;
        }

        public void Dispose()
        {
            if (_actorMat != null)
            {
                UnityEngine.Object.Destroy(_actorMat);
                _actorMat = null;
            }
            if (_containerRt != null)
            {
                UnityEngine.Object.Destroy(_containerRt.gameObject);
                _containerRt = null;
            }
        }

        public void BuildPet(Transform parent, string petId, string element, float x750, float groundY750, float height750, string skinId = null)
        {
            _facingRight = true;
            _baseX750 = x750;
            _baseY750 = groundY750;
            _height750 = height750;
            CreateShell(parent, $"PetRig_{petId}", x750, groundY750);

            var skinDef = !string.IsNullOrEmpty(skinId) ? BalanceDatabase.Instance.GetSkin(skinId) : null;
            if (skinDef != null && !string.IsNullOrEmpty(skinDef.BodyPath))
            {
                // 穿戴/试穿限定皮肤时直接在 2.5D 战场呈现限定皮肤全身形象（保留呼吸/受击闪光/冲锋跃击全部动效！）
                BuildFallbackSprite(skinDef.BodyPath, facingRight: true, element,
                    fallbackAltPath: skinDef.PortraitPath, battleScoped: false);
                return;
            }

            if (PetRigCatalog.TryGetPetRig(petId, out var spec))
            {
                BuildMultiPart(spec);
            }
            else
            {
                // 优先全身立绘（非 battleScoped，与编队/图鉴共享 LRU 缓存，永不被换局误销毁）
                string path = AssetLoader.PetShowcasePath(petId, 1, null);
                BuildFallbackSprite(path, facingRight: true, element,
                    fallbackAltPath: AssetLoader.PetAvatarPath(petId, 1, null), battleScoped: false);
            }
        }

        public void BuildEnemy(Transform parent, string enemyId, string explicitImage, bool isBoss, string element, float x750, float groundY750, float height750)
        {
            _facingRight = false;
            _baseX750 = x750;
            _baseY750 = groundY750;
            _height750 = height750;
            CreateShell(parent, $"EnemyRig_{enemyId}", x750, groundY750);

            if (PetRigCatalog.TryGetEnemyRig(enemyId, isBoss, out var spec))
            {
                BuildMultiPart(spec);
            }
            else
            {
                string path = AssetLoader.EnemyImagePath(enemyId, explicitImage);
                BuildFallbackSprite(path, facingRight: false, element);
            }
        }

        public void SetGroundPosition(float x750, float groundY750, float height750)
        {
            _baseX750 = x750;
            _baseY750 = groundY750;
            _height750 = height750;
            if (_containerRt != null)
            {
                _L.SetCenter(_containerRt, x750, groundY750, 10f, 10f);
            }
            ApplySizeMetrics();
        }

        public void SetAlpha(float a)
        {
            if (_canvasGroup != null) _canvasGroup.alpha = Mathf.Clamp01(a);
        }

        public void SetVisible(bool vis)
        {
            _alive = vis;
            if (_containerRt != null) _containerRt.gameObject.SetActive(vis);
        }

        private void CreateShell(Transform parent, string name, float x750, float groundY750)
        {
            if (_containerRt != null) UnityEngine.Object.Destroy(_containerRt.gameObject);
            _parts.Clear();
            _fkOrder.Clear();
            _partByName.Clear();
            _worldBuf.Clear();
            _eyelidImgs.Clear();
            _headRt = null;
            _fallbackImg = null;
            _fallbackRt = null;

            _containerRt = UiKit.CreateRect(name, parent);
            _L.SetCenter(_containerRt, x750, groundY750, 10f, 10f);
            _canvasGroup = _containerRt.gameObject.AddComponent<CanvasGroup>();
            _canvasGroup.alpha = 1f;
            _canvasGroup.blocksRaycasts = false;

            // Grounded contact shadow ellipse (studio-standard GroundShadowOval, zero wireframe ring)
            _shadowImg = UiKit.CreateImage("Shadow", _containerRt, new Color(1f, 1f, 1f, 0.56f));
            _shadowImg.sprite = UiSprites.GroundShadowOval();
            _shadowRt = (RectTransform)_shadowImg.transform;
            UiKit.AnchorCenter(_shadowRt, 0f, 0f, _L.Px(_height750 * 0.66f), _L.Px(_height750 * 0.145f));

            _rigRootRt = UiKit.CreateRect("RigRoot", _containerRt);
            UiKit.AnchorCenter(_rigRootRt, 0f, 0f, 10f, 10f);

            // Shared material (SpriteBend preferred -> Flash fallback)
            if (_actorMat != null) UnityEngine.Object.Destroy(_actorMat);
            _actorMat = BattleMaterials.CreateSpriteBendMaterialInstance();
            if (_actorMat != null)
            {
                _isBendMat = true;
                _actorMat.SetFloat(PropFlash, 0f);
                ApplyStatusUniforms();
            }
            else
            {
                _isBendMat = false;
                _actorMat = BattleMaterials.CreateFlashMaterialInstance();
            }
        }

        /// <summary>
        /// 实时驱动角色本体全身材质级状态着色（通体灼烧/破防龟裂/紫绿中毒/眩晕失神/狂暴过载/增益战意光边）与物理姿态联动。
        /// </summary>
        public void SetStatusVisuals(float burn, float defBreak, float poison, float stun, float rage, float buff, Color buffColor)
        {
            _burnAmt = Mathf.Clamp01(burn);
            _defBreakAmt = Mathf.Clamp01(defBreak);
            _poisonAmt = Mathf.Clamp01(poison);
            _stunAmt = Mathf.Clamp01(stun);
            _rageAmt = Mathf.Clamp01(rage);
            _buffAmt = Mathf.Clamp01(buff);
            _buffColor = buffColor;
            ApplyStatusUniforms();
        }

        private void ApplyStatusUniforms()
        {
            if (!_isBendMat || _actorMat == null) return;
            _actorMat.SetFloat(PropBurnAmt, _burnAmt);
            _actorMat.SetFloat(PropDefBreakAmt, _defBreakAmt);
            _actorMat.SetFloat(PropPoisonAmt, _poisonAmt);
            _actorMat.SetFloat(PropStunAmt, _stunAmt);
            _actorMat.SetFloat(PropRageAmt, _rageAmt);
            _actorMat.SetFloat(PropBuffAmt, _buffAmt);
            _actorMat.SetColor(PropBuffColor, _buffColor);
        }

        private void BuildMultiPart(PetRigSpec spec)
        {
            _spec = spec;
            _isMultiPart = true;

            _rigScaleUnity = _L.Px(_height750) / Mathf.Max(1f, spec.SourceSize);

            // Locate torso rest offset so we can evaluate exact 2D FK while maintaining exact painter Z-order
            _torsoBaseOffsetPx = Vector2.zero;
            for (int i = 0; i < spec.Parts.Length; i++)
            {
                if (string.Equals(spec.Parts[i].Name, "torso", StringComparison.OrdinalIgnoreCase))
                {
                    _torsoBaseOffsetPx = spec.Parts[i].OffsetPx;
                    break;
                }
            }

            // Instantiate parts in exact back-to-front SortOrder directly under _rigRootRt
            for (int i = 0; i < spec.Parts.Length; i++)
            {
                var ps = spec.Parts[i];
                var img = UiKit.CreateImage($"Part_{ps.Name}", _rigRootRt, Color.white);
                var sp = AssetLoader.LoadSpriteSync(ps.ArtPath, battleScoped: true);
                if (sp != null) img.sprite = sp;
                if (_actorMat != null) img.material = _actorMat;

                var rt = (RectTransform)img.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                rt.pivot = ps.Pivot;
                rt.sizeDelta = ps.SizePx * _rigScaleUnity;

                var pr = new PartRuntime { Spec = ps, Rt = rt, Img = img };
                _parts.Add(pr);
                _partByName[ps.Name] = pr;

                if (string.Equals(ps.Name, "head", StringComparison.OrdinalIgnoreCase))
                {
                    _headRt = rt;
                }
            }

            // Procedural natural eyelids parented directly to head so they rotate & bob seamlessly with head!
            if (_headRt != null && spec.Eyes != null && spec.Eyes.Length > 0)
            {
                var lidSp = UiSprites.Circle(Color.white, Color.clear, 0f, 32);
                for (int i = 0; i < spec.Eyes.Length; i++)
                {
                    var eye = spec.Eyes[i];
                    var lid = UiKit.CreateImage($"Eyelid_{i}", _headRt, spec.EyelidColor);
                    lid.sprite = lidSp;
                    var lrt = (RectTransform)lid.transform;
                    lrt.anchorMin = lrt.anchorMax = _headRt.pivot;
                    lrt.pivot = new Vector2(0.5f, 0.5f);
                    lrt.anchoredPosition = eye.OffsetFromHeadPivotPx * _rigScaleUnity;
                    lrt.sizeDelta = new Vector2(eye.SizePx.x * 1.1f, eye.SizePx.y * 0.92f) * _rigScaleUnity;
                    lid.gameObject.SetActive(false);
                    _eyelidImgs.Add(lid);
                }
            }

            // Build topological FK evaluation order (root -> torso -> children -> grandchildren e.g. arm_front -> club)
            // while keeping Unity sibling draw order strictly equal to SortOrder!
            _fkOrder.Clear();
            var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "root" };
            for (int pass = 0; pass < _parts.Count + 2 && _fkOrder.Count < _parts.Count; pass++)
            {
                bool progressed = false;
                for (int i = 0; i < _parts.Count; i++)
                {
                    var pr = _parts[i];
                    if (added.Contains(pr.Spec.Name)) continue;
                    string par = string.IsNullOrEmpty(pr.Spec.Parent) ? "root" : pr.Spec.Parent;
                    if (added.Contains(par))
                    {
                        _fkOrder.Add(pr);
                        added.Add(pr.Spec.Name);
                        progressed = true;
                    }
                }
                if (!progressed) break;
            }
            for (int i = 0; i < _parts.Count; i++)
            {
                if (!added.Contains(_parts[i].Spec.Name))
                {
                    _fkOrder.Add(_parts[i]);
                    added.Add(_parts[i].Spec.Name);
                }
            }

            ApplyMultiPartPose(0f);
        }

        /// <summary>供自动化测试抓拍精确攻击峰帧（如 boss_main 蓄力/挥砸瞬间），零影响线上玩法。</summary>
        public void SetAuditActionPose(float actionU)
        {
            _inAction = actionU > 0f && actionU < 1f;
            _actionU = Mathf.Clamp01(actionU);
            if (_isMultiPart && _spec != null) ApplyMultiPartPose(_time);
            else if (_fallbackRt != null) ApplyFallbackMotion(_time);
        }

        private void BuildFallbackSprite(string logicalPath, bool facingRight, string element, string fallbackAltPath = null, bool battleScoped = true)
        {
            _spec = null;
            _isMultiPart = false;
            _fallbackFacingLeft = !facingRight;

            // 初始使用 TransparentSprite 占位，绝不在贴图未到达前显示裸白块（根治 MISSING_SPRITE 白块）
            _fallbackImg = UiKit.CreateImage("FallbackSprite", _rigRootRt, Color.white);
            _fallbackImg.sprite = UiSprites.TransparentSprite;
            _fallbackImg.preserveAspect = true;
            if (_actorMat != null) _fallbackImg.material = _actorMat;
            _fallbackRt = (RectTransform)_fallbackImg.transform;
            _fallbackRt.anchorMin = _fallbackRt.anchorMax = new Vector2(0.5f, 0.5f);
            _fallbackRt.pivot = new Vector2(0.5f, 0.06f);
            _fallbackRt.anchoredPosition = Vector2.zero;

            var sp = AssetLoader.LoadSpriteSync(logicalPath, battleScoped: battleScoped);
            if (sp == null && !string.IsNullOrEmpty(fallbackAltPath))
                sp = AssetLoader.LoadSpriteSync(fallbackAltPath, battleScoped: battleScoped);
            if (sp != null) ApplyFallbackSprite(sp, fadeIn: false);
            else
            {
                _fallbackRt.sizeDelta = new Vector2(_L.Px(_height750), _L.Px(_height750));
                AssetLoader.LoadSpriteAsync(logicalPath, loaded =>
                {
                    if (loaded != null && _fallbackImg != null) ApplyFallbackSprite(loaded, fadeIn: true);
                    else if (!string.IsNullOrEmpty(fallbackAltPath) && _fallbackImg != null)
                    {
                        AssetLoader.LoadSpriteAsync(fallbackAltPath, altSp =>
                        {
                            if (altSp != null && _fallbackImg != null) ApplyFallbackSprite(altSp, fadeIn: true);
                        }, battleScoped: battleScoped);
                    }
                }, battleScoped: battleScoped);
            }
        }

        private void ApplyFallbackSprite(Sprite sp, bool fadeIn = false)
        {
            if (_fallbackImg == null || _fallbackRt == null) return;
            _fallbackImg.sprite = sp;
            _fallbackImg.color = Color.white;
            if (fadeIn)
            {
                var fader = _fallbackImg.GetComponent<UiKit.AsyncSpriteFade>() ?? _fallbackImg.gameObject.AddComponent<UiKit.AsyncSpriteFade>();
                fader.BeginFade(_fallbackImg, 1f, 0.16f);
            }
            float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 1f;
            float hPx = _L.Px(_height750);
            float wPx = Mathf.Clamp(hPx * aspect, hPx * 0.55f, hPx * 1.45f);
            _fallbackRt.sizeDelta = new Vector2(wPx, hPx);
            if (_shadowRt != null)
            {
                _shadowRt.sizeDelta = new Vector2(Mathf.Clamp(wPx * 0.68f, _L.Px(86f), _L.Px(236f)), _L.Px(_height750 * 0.145f));
            }
        }

        private void ApplySizeMetrics()
        {
            if (_isMultiPart && _spec != null)
            {
                _rigScaleUnity = _L.Px(_height750) / Mathf.Max(1f, _spec.SourceSize);
                for (int i = 0; i < _parts.Count; i++)
                {
                    _parts[i].Rt.sizeDelta = _parts[i].Spec.SizePx * _rigScaleUnity;
                }
            }
            else if (_fallbackImg != null && _fallbackImg.sprite != null)
            {
                ApplyFallbackSprite(_fallbackImg.sprite);
            }
            if (_shadowRt != null)
            {
                _shadowRt.sizeDelta = new Vector2(_L.Px(_height750 * 0.66f), _L.Px(_height750 * 0.145f));
            }
        }

        // ════════════ 每帧 60fps 骨骼更新 ════════════

        public void Update(float dt)
        {
            if (!_alive || _containerRt == null) return;

            // Hit-stop freeze-frame: lock rig momentarily at peak impact with micro-shiver for visceral fighting-game crunch!
            if (_hitFreezeLeft > 0f)
            {
                _hitFreezeLeft = Mathf.Max(0f, _hitFreezeLeft - dt);
                float shiverX = Mathf.Sin(Time.unscaledTime * 95f) * 6.5f * _hitIntensity;
                _containerRt.anchoredPosition = _L.Pos(_baseX750 + _worldOffset750.x + shiverX, _baseY750 + _worldOffset750.y);
                ApplyFlashUniform(0.96f, Color.white);
                return;
            }

            _time += dt;

            // Update hit-flash decay: incandescent pure-white peak (first 36%) transitioning into vivid elemental rim-flash!
            if (_flashLeft > 0f)
            {
                _flashLeft = Mathf.Max(0f, _flashLeft - dt);
                float f = _flashDur > 0.001f ? (_flashLeft / _flashDur) : 0f;
                Color c = f > 0.64f
                    ? Color.Lerp(_flashColor, Color.white, (f - 0.64f) / 0.36f)
                    : _flashColor;
                ApplyFlashUniform(f * 0.94f, c);
            }

            // Update hit recoil timer
            if (_hitU > 0f)
            {
                _hitU += dt / Mathf.Max(0.08f, _hitDur);
                if (_hitU >= 1f) _hitU = 0f;
            }

            // Update micro energy-charge hop
            float hopY750 = 0f;
            if (_hopLeft > 0f)
            {
                _hopLeft = Mathf.Max(0f, _hopLeft - dt);
                float hu = 1f - (_hopLeft / Mathf.Max(0.05f, _hopDur));
                hopY750 = -Mathf.Sin(hu * Mathf.PI) * 18f;
            }

            // Apply world position (750 logic -> Unity Canvas)
            _containerRt.anchoredPosition = _L.Pos(_baseX750 + _worldOffset750.x, _baseY750 + _worldOffset750.y + hopY750);

            if (_isMultiPart)
            {
                ApplyMultiPartPose(_time);
            }
            else if (_fallbackRt != null)
            {
                ApplyFallbackMotion(_time);
            }
        }

        private void ApplyFlashUniform(float amount, Color col)
        {
            if (_actorMat == null) return;
            if (_isBendMat)
            {
                _actorMat.SetFloat(PropFlash, amount);
                _actorMat.SetColor(PropFlashColor, col);
            }
            else
            {
                _actorMat.SetFloat(PropFlashAmount, amount);
            }
        }

        private void ApplyFallbackMotion(float t)
        {
            float sign = _facingRight ? 1f : -1f;
            float breath = Mathf.Sin(t * 3.3f + _phase);
            float sx = 1f + breath * 0.022f;
            float sy = 1f - breath * 0.024f;
            float rot = breath * 2.4f * sign;
            float dx = 0f;
            float dy = 0f;

            // 持续状态的真实物理姿态响应：眩晕失衡微晃、灼烧热颤、狂暴蓄势鼓胀
            if (_stunAmt > 0.05f && !_inAction)
            {
                float daze = Mathf.Sin(t * 2.6f + _phase);
                rot = Mathf.Lerp(rot, daze * 7.8f, _stunAmt);
                dx += daze * 5.2f * _stunAmt;
                dy -= 4.5f * _stunAmt;
                sx *= Mathf.Lerp(1f, 1.03f, _stunAmt);
                sy *= Mathf.Lerp(1f, 0.96f, _stunAmt);
            }
            if (_burnAmt > 0.05f && !_inAction)
            {
                dx += Mathf.Sin(t * 38f + _phase) * 1.5f * _burnAmt;
            }
            if (_rageAmt > 0.05f && !_inAction)
            {
                float rBeat = 1f + 0.032f * Mathf.Abs(Mathf.Sin(t * 6.5f)) * _rageAmt;
                sx *= rBeat;
                sy *= rBeat;
            }

            if (_inAction && _actionU > 0f)
            {
                if (_actionU < 0.30f)
                {
                    float k = EaseInOutCubic(_actionU / 0.30f);
                    dx = -16f * sign * k;
                    rot = 12f * sign * k;
                    sx = Mathf.Lerp(1f, 0.92f, k);
                    sy = Mathf.Lerp(1f, 1.08f, k);
                }
                else if (_actionU < 0.48f)
                {
                    float k = EaseOutQuint((_actionU - 0.30f) / 0.18f);
                    dx = Mathf.Lerp(-16f, 26f, k) * sign;
                    rot = Mathf.Lerp(12f, -14f, k) * sign;
                    sx = Mathf.Lerp(0.92f, 1.10f, k);
                    sy = Mathf.Lerp(1.08f, 0.92f, k);
                }
                else
                {
                    float k = EaseInOutCubic((_actionU - 0.48f) / 0.52f);
                    dx = Mathf.Lerp(26f, 0f, k) * sign;
                    rot = Mathf.Lerp(-14f, 0f, k) * sign;
                    sx = Mathf.Lerp(1.10f, 1f, k);
                    sy = Mathf.Lerp(0.92f, 1f, k);
                }
            }
            if (_hitU > 0f)
            {
                // Sharp snap-back curve (fast knockback in first 25%, elastic settle back) + micro shiver
                float hk = _hitU < 0.25f
                    ? EaseOutQuint(_hitU / 0.25f)
                    : Mathf.Pow(1f - (_hitU - 0.25f) / 0.75f, 1.35f);
                float shiver = Mathf.Sin(_hitU * 44f) * 5.5f * (1f - _hitU) * _hitIntensity;
                dx += (-34f * sign * hk * _hitIntensity) + shiver;
                dy += 9f * hk * _hitIntensity;
                rot += 21f * sign * hk * _hitIntensity;
                sx *= Mathf.Lerp(1f, 0.82f, hk * Mathf.Clamp01(_hitIntensity));
                sy *= Mathf.Lerp(1f, 1.18f, hk * Mathf.Clamp01(_hitIntensity));
            }

            _fallbackRt.anchoredPosition = new Vector2(_L.Px(dx), _L.Px(dy));
            _fallbackRt.localEulerAngles = new Vector3(0f, 0f, rot);
            _fallbackRt.localScale = new Vector3(sx, sy, 1f);
        }

        private void ApplyMultiPartPose(float t)
        {
            FillLivingIdlePose(_spec.Archetype, t, _phase, _idleBuf);
            CopyPoseDict(_idleBuf, _poseBuf);

            if (_inAction && _actionU > 0f && _actionU < 1f)
            {
                ApplyActionOverlay(_spec.Archetype, _actionU, _poseBuf);
            }
            if (_hitU > 0f)
            {
                float hk = _hitU < 0.25f
                    ? EaseOutQuint(_hitU / 0.25f)
                    : Mathf.Pow(1f - (_hitU - 0.25f) / 0.75f, 1.35f);
                ApplyHitOverlay(_spec.Archetype, hk, _hitIntensity, _poseBuf);
            }
            else if (!_inAction)
            {
                // 持续状态的骨骼物理反馈：眩晕醉酒摇晃垂首 + 灼烧高频细颤
                if (_stunAmt > 0.05f)
                {
                    float sway = Mathf.Sin(t * 2.6f + _phase);
                    float lag = Mathf.Cos(t * 2.6f + _phase);
                    var rp = GetPose(_poseBuf, "root");
                    rp.Dx += sway * 16f * _stunAmt;
                    rp.Dy -= 10f * _stunAmt;
                    _poseBuf["root"] = rp;

                    var tp = GetPose(_poseBuf, "torso");
                    tp.RotDeg = Mathf.Lerp(tp.RotDeg, sway * 8.5f, _stunAmt);
                    _poseBuf["torso"] = tp;

                    var hp = GetPose(_poseBuf, "head");
                    hp.RotDeg = Mathf.Lerp(hp.RotDeg, -10f + lag * 7.5f, _stunAmt);
                    hp.Dy -= 6f * _stunAmt;
                    _poseBuf["head"] = hp;
                }
                if (_burnAmt > 0.05f)
                {
                    var rp = GetPose(_poseBuf, "root");
                    rp.Dx += Mathf.Sin(t * 42f + _phase) * 5.2f * _burnAmt;
                    _poseBuf["root"] = rp;
                }
            }

            BonePose rootP = GetPose(_poseBuf, "root");
            BonePose torsoP = GetPose(_poseBuf, "torso");

            // Dynamic shadow shrinks gently when dragon hovers or fire fox jumps!
            float liftPx = Mathf.Max(0f, rootP.Dy) * _rigScaleUnity;
            if (_shadowRt != null)
            {
                float sFact = Mathf.Clamp(1f - liftPx / (_L.Px(_height750) * 1.1f), 0.55f, 1.05f);
                _shadowRt.anchoredPosition = new Vector2(rootP.Dx * _rigScaleUnity, 0f);
                _shadowRt.localScale = new Vector3(sFact, sFact, 1f);
            }

            // Root transform
            _rigRootRt.anchoredPosition = new Vector2(rootP.Dx * _rigScaleUnity, rootP.Dy * _rigScaleUnity);
            _rigRootRt.localEulerAngles = new Vector3(0f, 0f, rootP.RotDeg);
            _rigRootRt.localScale = new Vector3(rootP.Sx, rootP.Sy, 1f);

            // Evaluate exact multi-level 2D Forward Kinematics (e.g. root -> torso -> arm_front -> club)
            // while preserving exact sibling painter Z-order!
            _worldBuf.Clear();
            _worldBuf["root"] = new WorldBone { PosPx = Vector2.zero, RotDeg = 0f, Sx = 1f, Sy = 1f };

            for (int i = 0; i < _fkOrder.Count; i++)
            {
                var pr = _fkOrder[i];
                var ps = pr.Spec;
                BonePose bp = GetPose(_poseBuf, ps.Name);
                string parName = string.IsNullOrEmpty(ps.Parent) ? "root" : ps.Parent;
                if (!_worldBuf.TryGetValue(parName, out var pw))
                {
                    pw = _worldBuf["root"];
                }

                float pRad = pw.RotDeg * Mathf.Deg2Rad;
                float pCos = Mathf.Cos(pRad);
                float pSin = Mathf.Sin(pRad);
                float ox = ps.OffsetPx.x * pw.Sx;
                float oy = ps.OffsetPx.y * pw.Sy;
                float rx = ox * pCos - oy * pSin;
                float ry = ox * pSin + oy * pCos;

                var wb = new WorldBone
                {
                    PosPx = pw.PosPx + new Vector2(rx + bp.Dx, ry + bp.Dy),
                    RotDeg = pw.RotDeg + bp.RotDeg,
                    Sx = pw.Sx * bp.Sx,
                    Sy = pw.Sy * bp.Sy,
                };
                _worldBuf[ps.Name] = wb;

                pr.Rt.anchoredPosition = wb.PosPx * _rigScaleUnity;
                pr.Rt.localEulerAngles = new Vector3(0f, 0f, wb.RotDeg);
                pr.Rt.localScale = new Vector3(wb.Sx, wb.Sy, 1f);
            }

            // Natural eye-blink every 3.4s (110ms) while idle (dazed/stunned enemies keep eyes half-closed!)
            if (_eyelidImgs.Count > 0)
            {
                float cycle = (t + _phase * 0.7f) % 3.4f;
                bool blink = (cycle >= 0f && cycle <= 0.11f && !_inAction && _hitU <= 0f) || _stunAmt > 0.55f;
                for (int i = 0; i < _eyelidImgs.Count; i++)
                {
                    if (_eyelidImgs[i].gameObject.activeSelf != blink)
                        _eyelidImgs[i].gameObject.SetActive(blink);
                }
            }
        }

        // ════════════ 战斗触发接口（攻击 / 受击 / 充能跳 / 死亡 / 入场） ════════════

        public void TriggerChargeHop()
        {
            _hopDur = 0.26f;
            _hopLeft = _hopDur;
        }

        public void TriggerHitRecoil(Color flashColor, float duration = 0.26f, float intensity = 1f, float hitStopSec = 0f)
        {
            _flashColor = flashColor;
            _flashDur = Mathf.Max(0.10f, duration * 0.82f);
            _flashLeft = _flashDur;
            _hitIntensity = Mathf.Clamp(intensity, 0.45f, 1.5f);
            _hitFreezeLeft = Mathf.Clamp(hitStopSec, 0f, 0.06f);
            ApplyFlashUniform(0.96f, Color.white);
            _hitDur = Mathf.Max(0.16f, duration);
            _hitU = 0.001f;
        }

        public void TriggerDotTint(Color tint, float duration = 0.28f)
        {
            _flashColor = tint;
            _flashDur = duration;
            _flashLeft = duration;
            ApplyFlashUniform(0.62f, tint);
        }

        public IEnumerator PlayAttackRoutine(Vector2 targetWorld750, bool heavy, Action onStrikePeak)
        {
            if (_containerRt == null)
            {
                onStrikePeak?.Invoke();
                yield break;
            }

            _inAction = true;
            _actionU = 0f;
            // 流畅可读的 4 拍节奏：蓄力起手(0.22s) -> 爆发释放 -> 动作滞留展示 -> 舒展回位，绝不一闪而过！
            float dur = heavy ? 0.88f : 0.68f;
            bool struck = false;

            // 近战铁犀/石卫冲入中场走廊（留足与敌人的视觉打击距离，绝不粘在一起！）
            bool isCharge = Archetype == PetRigArchetype.MeleeCharge || Archetype == PetRigArchetype.EarthTwinSlam;
            bool isBossSlam = Archetype == PetRigArchetype.BossClubSlam;
            float lungeDistX = 0f;
            if (Archetype == PetRigArchetype.MeleeCharge) lungeDistX = Mathf.Clamp((targetWorld750.x - _baseX750) * 0.54f, 130f, 235f);
            else if (Archetype == PetRigArchetype.EarthTwinSlam) lungeDistX = Mathf.Clamp((targetWorld750.x - _baseX750) * 0.24f, 56f, 110f);
            else if (isBossSlam) lungeDistX = heavy ? -110f : -78f;
            else if (!_facingRight) lungeDistX = heavy ? -60f : -42f;
            else lungeDistX = heavy ? 34f : 22f;

            float elapsed = 0f;
            while (elapsed < dur && _containerRt != null)
            {
                elapsed += Time.deltaTime;
                _actionU = Mathf.Clamp01(elapsed / dur);

                float travel;
                if (_actionU < 0.30f)
                {
                    travel = -0.10f * EaseInOutCubic(_actionU / 0.30f);
                }
                else if (_actionU < 0.46f)
                {
                    travel = Mathf.Lerp(-0.10f, 1f, EaseOutQuint((_actionU - 0.30f) / 0.16f));
                }
                else if (_actionU < 0.68f)
                {
                    travel = 1f;
                }
                else
                {
                    travel = 1f - EaseInOutCubic((_actionU - 0.68f) / 0.32f);
                }

                float arcY = isCharge ? -Mathf.Sin(Mathf.Clamp01(travel) * Mathf.PI) * 22f : 0f;
                _worldOffset750 = new Vector2(lungeDistX * travel, arcY);

                if (!struck && _actionU >= 0.40f)
                {
                    struck = true;
                    onStrikePeak?.Invoke();
                }
                yield return null;
            }

            if (!struck) onStrikePeak?.Invoke();
            _worldOffset750 = Vector2.zero;
            _actionU = 0f;
            _inAction = false;
        }

        public IEnumerator PlayDeathRoutine(float duration)
        {
            if (_containerRt == null) yield break;
            TriggerHitRecoil(Color.white, 0.22f);
            float t = 0f;
            while (t < duration && _containerRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                if (_canvasGroup != null) _canvasGroup.alpha = 1f - u * u;
                _containerRt.localScale = Vector3.one * Mathf.Lerp(1f, 0.72f, u * u * u);
                yield return null;
            }
            if (_canvasGroup != null) _canvasGroup.alpha = 0f;
        }

        public IEnumerator PlayEnterFromRightRoutine(float duration)
        {
            if (_containerRt == null) yield break;
            _containerRt.localScale = Vector3.one;
            if (_canvasGroup != null) _canvasGroup.alpha = 0f;
            float t = 0f;
            while (t < duration && _containerRt != null)
            {
                t += Time.deltaTime;
                float u = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / duration), 3f);
                if (_canvasGroup != null) _canvasGroup.alpha = u;
                _worldOffset750 = new Vector2(Mathf.Lerp(160f, 0f, u), 0f);
                yield return null;
            }
            _worldOffset750 = Vector2.zero;
            if (_canvasGroup != null) _canvasGroup.alpha = 1f;
        }

        public IEnumerator PlayPulseRoutine(float peakScale, float halfDur)
        {
            if (_containerRt == null) yield break;
            float t = 0f;
            while (t < halfDur && _containerRt != null)
            {
                t += Time.deltaTime;
                _containerRt.localScale = Vector3.one * Mathf.Lerp(1f, peakScale, BattleEasings.OutQuad(t / halfDur));
                yield return null;
            }
            t = 0f;
            while (t < halfDur && _containerRt != null)
            {
                t += Time.deltaTime;
                _containerRt.localScale = Vector3.one * Mathf.Lerp(peakScale, 1f, BattleEasings.InQuad(t / halfDur));
                yield return null;
            }
            if (_containerRt != null) _containerRt.localScale = Vector3.one;
        }

        public IEnumerator PlaySquashRoutine()
        {
            if (_containerRt == null) yield break;
            float t = 0f;
            while (t < 0.16f && _containerRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutQuad(t / 0.16f);
                _containerRt.localScale = new Vector3(Mathf.Lerp(1f, 1.12f, u), Mathf.Lerp(1f, 0.74f, u), 1f);
                yield return null;
            }
            t = 0f;
            while (t < 0.22f && _containerRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutBack(t / 0.22f);
                _containerRt.localScale = new Vector3(Mathf.LerpUnclamped(1.12f, 1f, u), Mathf.LerpUnclamped(0.74f, 1f, u), 1f);
                yield return null;
            }
            if (_containerRt != null) _containerRt.localScale = Vector3.one;
        }

        // ════════════ 骨骼动画曲线库（严格对齐 6 类原画关节、Unity Y 向上正方向） ════════════

        private static void FillLivingIdlePose(PetRigArchetype arch, float t, float phase, Dictionary<string, BonePose> dst)
        {
            dst.Clear();
            float wt = t * 3.3f + phase;
            float breath = Mathf.Sin(wt);
            float lag = Mathf.Sin(wt - 0.55f);
            float flut = Mathf.Sin(t * 5.2f + phase);
            float flut2 = Mathf.Sin(t * 5.2f + phase - 0.8f);

            dst["root"] = BonePose.Identity;
            dst["torso"] = new BonePose { RotDeg = breath * 2.4f, Dy = breath * 4.5f, Sx = 1f + breath * 0.018f, Sy = 1f - breath * 0.015f };
            dst["head"] = new BonePose { RotDeg = -lag * 3.8f, Dy = lag * 1.5f, Sx = 1f, Sy = 1f };
            dst["arm_front"] = new BonePose { RotDeg = lag * 7.5f, Sx = 1f, Sy = 1f };
            dst["arm_back"] = new BonePose { RotDeg = -lag * 6.5f, Sx = 1f, Sy = 1f };
            dst["arm_bow"] = new BonePose { RotDeg = Mathf.Sin(wt * 0.85f) * 4.8f, Dy = breath * 2f, Sx = 1f, Sy = 1f };
            dst["arm_draw"] = new BonePose { RotDeg = -Mathf.Sin(wt * 0.85f) * 4f, Dx = -Mathf.Abs(breath) * 3f, Sx = 1f, Sy = 1f };
            dst["leg_front"] = BonePose.Identity;
            dst["leg_back"] = BonePose.Identity;
            dst["tail"] = new BonePose { RotDeg = Mathf.Sin(t * 4.5f + phase) * 16f, Sx = 1f, Sy = 1f };
            dst["wing_near"] = new BonePose { RotDeg = Mathf.Sin(t * 7.4f + phase) * 28f, Sx = 1f, Sy = 1f };
            dst["wing_far"] = new BonePose { RotDeg = -Mathf.Sin(t * 7.4f + phase - 0.25f) * 26f, Sx = 1f, Sy = 1f };
            dst["scarf_back"] = new BonePose { RotDeg = flut * 14f + 4f, Sx = 1f, Sy = 1f };
            dst["scarf_front"] = new BonePose { RotDeg = -flut2 * 13f - 3f, Sx = 1f, Sy = 1f };

            if (arch == PetRigArchetype.DragonBreath)
            {
                float hover = Mathf.Sin(t * 3.6f + phase);
                float flap = Mathf.Sin(t * 7.4f + phase);
                dst["root"] = new BonePose { Dy = 16f + hover * 10f, Sx = 1f, Sy = 1f };
                dst["torso"] = new BonePose { RotDeg = hover * 4f, Dy = flap * 3f, Sx = 1f, Sy = 1f };
                dst["head"] = new BonePose { RotDeg = -hover * 5f, Sx = 1f, Sy = 1f };
                dst["tail"] = new BonePose { RotDeg = Mathf.Sin(t * 4.2f + phase - 0.7f) * 19f, Sx = 1f, Sy = 1f };
            }
            else if (arch == PetRigArchetype.FireStormCast)
            {
                float hop = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 3.8f + phase)), 1.6f);
                dst["root"] = new BonePose { Dy = hop * 6f, Sx = 1f - hop * 0.02f, Sy = 1f + hop * 0.025f };
                dst["tail"] = new BonePose { RotDeg = Mathf.Sin(t * 5.6f + phase) * 20f, Sx = 1f, Sy = 1f };
                dst["arm_front"] = new BonePose { RotDeg = Mathf.Sin(t * 3.8f + phase - 0.4f) * 11f, Sx = 1f, Sy = 1f };
            }
            else if (arch == PetRigArchetype.EarthTwinSlam)
            {
                float heavy = Mathf.Sin(t * 2.2f + phase);
                dst["torso"] = new BonePose { RotDeg = heavy * 1.8f, Dy = heavy * 4.5f, Sx = 1f + heavy * 0.018f, Sy = 1f - heavy * 0.018f };
                dst["arm_back"] = new BonePose { RotDeg = heavy * 6f, Dy = heavy * 3f, Sx = 1f, Sy = 1f };
                dst["arm_front"] = new BonePose { RotDeg = -heavy * 6f, Dy = heavy * 3f, Sx = 1f, Sy = 1f };
            }
            else if (arch == PetRigArchetype.BossClubSlam)
            {
                // 沉稳扛棒呼吸：棒槌稳扛肩后随呼吸轻晃，绝不下垂、绝不挡脸！
                float heave = Mathf.Sin(t * 2.5f + phase);
                float clubLag = Mathf.Sin(t * 2.5f + phase - 0.45f);
                dst["torso"] = new BonePose { RotDeg = -heave * 2.4f, Dy = heave * 4.2f, Sx = 1f + heave * 0.016f, Sy = 1f - heave * 0.014f };
                dst["head"] = new BonePose { RotDeg = heave * 2.8f, Dy = heave * 1.0f, Sx = 1f, Sy = 1f };
                dst["arm_front"] = new BonePose { RotDeg = -heave * 3.5f, Dy = heave * 2.5f, Sx = 1f, Sy = 1f };
                dst["club"] = new BonePose { RotDeg = -clubLag * 2.5f, Sx = 1f, Sy = 1f };
                dst["arm_back"] = new BonePose { RotDeg = heave * 6f, Sx = 1f, Sy = 1f };
            }
        }

        private static void ApplyActionOverlay(PetRigArchetype arch, float u, Dictionary<string, BonePose> cur)
        {
            // 0..0.30 windup -> 0.30..0.44 2-frame explosive strike -> 0.44..0.64 impact hold -> 0.64..1.0 recover
            if (u < 0.30f)
            {
                float k = EaseInOutCubic(u / 0.30f);
                BlendWithKeyPose(cur, arch, isStrike: false, k);
            }
            else if (u < 0.44f)
            {
                float k = EaseOutQuint((u - 0.30f) / 0.14f);
                BlendWindupToStrike(cur, arch, k);
            }
            else if (u < 0.64f)
            {
                BlendWithKeyPose(cur, arch, isStrike: true, 1f);
            }
            else
            {
                float k = 1f - EaseInOutCubic((u - 0.64f) / 0.36f);
                BlendWithKeyPose(cur, arch, isStrike: true, k);
            }
        }

        private static void BlendWithKeyPose(Dictionary<string, BonePose> cur, PetRigArchetype arch, bool isStrike, float weight)
        {
            foreach (var kv in GetKeyPoseSet(arch, isStrike))
            {
                BonePose a = GetPose(cur, kv.Key);
                cur[kv.Key] = BonePose.Lerp(a, kv.Value, weight);
            }
        }

        private static void BlendWindupToStrike(Dictionary<string, BonePose> cur, PetRigArchetype arch, float t)
        {
            var w = GetKeyPoseSet(arch, isStrike: false);
            var s = GetKeyPoseSet(arch, isStrike: true);
            foreach (var kv in s)
            {
                BonePose from = w.TryGetValue(kv.Key, out var wp) ? wp : GetPose(cur, kv.Key);
                cur[kv.Key] = BonePose.Lerp(from, kv.Value, t);
            }
        }

        private static void ApplyHitOverlay(PetRigArchetype arch, float weight, float intensity, Dictionary<string, BonePose> cur)
        {
            // Bone coordinates are in 1024px source space (~0.27x screen scale), so ~115px = ~31px crisp screen knockback!
            float sign = arch == PetRigArchetype.BossClubSlam ? 1f : -1f;
            float k = Mathf.Clamp(intensity, 0.5f, 1.45f);
            cur["root"] = BonePose.Lerp(GetPose(cur, "root"), new BonePose
            {
                Dx = sign * 114f * k,
                Dy = 22f * k,
                Sx = Mathf.Lerp(1f, 0.83f, Mathf.Min(1f, k)),
                Sy = Mathf.Lerp(1f, 1.17f, Mathf.Min(1f, k)),
            }, weight);
            cur["torso"] = BonePose.Lerp(GetPose(cur, "torso"), new BonePose { RotDeg = sign * -22f * k, Dy = -6f, Sx = 1f, Sy = 1f }, weight);
            cur["head"] = BonePose.Lerp(GetPose(cur, "head"), new BonePose { RotDeg = sign * -28f * k, Sx = 1f, Sy = 1f }, weight);
            if (arch == PetRigArchetype.BossClubSlam)
            {
                cur["arm_front"] = BonePose.Lerp(GetPose(cur, "arm_front"), new BonePose { RotDeg = -22f * k, Dy = 6f, Sx = 1f, Sy = 1f }, weight);
                cur["club"] = BonePose.Lerp(GetPose(cur, "club"), new BonePose { RotDeg = -14f * k, Sx = 1f, Sy = 1f }, weight);
                cur["arm_back"] = BonePose.Lerp(GetPose(cur, "arm_back"), new BonePose { RotDeg = 26f * k, Sx = 1f, Sy = 1f }, weight);
            }
            else
            {
                cur["arm_front"] = BonePose.Lerp(GetPose(cur, "arm_front"), new BonePose { RotDeg = sign * -28f * k, Sx = 1f, Sy = 1f }, weight);
            }
            cur["wing_near"] = BonePose.Lerp(GetPose(cur, "wing_near"), new BonePose { RotDeg = -36f * k, Sx = 1f, Sy = 1f }, weight);
            cur["wing_far"] = BonePose.Lerp(GetPose(cur, "wing_far"), new BonePose { RotDeg = 32f * k, Sx = 1f, Sy = 1f }, weight);
        }

        private static readonly Dictionary<PetRigArchetype, Dictionary<string, BonePose>> WindupPoses = BuildKeyPoseMap(isStrike: false);
        private static readonly Dictionary<PetRigArchetype, Dictionary<string, BonePose>> StrikePoses = BuildKeyPoseMap(isStrike: true);

        private static Dictionary<string, BonePose> GetKeyPoseSet(PetRigArchetype arch, bool isStrike)
        {
            var map = isStrike ? StrikePoses : WindupPoses;
            return map.TryGetValue(arch, out var set) ? set : map[PetRigArchetype.MeleeCharge];
        }

        private static Dictionary<PetRigArchetype, Dictionary<string, BonePose>> BuildKeyPoseMap(bool isStrike)
        {
            var m = new Dictionary<PetRigArchetype, Dictionary<string, BonePose>>();
            if (!isStrike)
            {
                m[PetRigArchetype.MeleeCharge] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = -16f, Dy = -4f, Sx = 1.04f, Sy = 0.94f },
                    ["torso"] = new BonePose { RotDeg = 12f, Dx = -2f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -12f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = 28f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = -20f, Sx = 1f, Sy = 1f },
                    ["leg_front"] = new BonePose { RotDeg = -14f, Sx = 1f, Sy = 1f },
                    ["leg_back"] = new BonePose { RotDeg = 14f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.BowVolley] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = -8f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["torso"] = new BonePose { RotDeg = 7f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -5f, Sx = 1f, Sy = 1f },
                    ["arm_bow"] = new BonePose { RotDeg = 12f, Sx = 1f, Sy = 1f },
                    ["arm_draw"] = new BonePose { RotDeg = 10f, Dx = -12f, Dy = 2f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = -16f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.DragonBreath] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = -14f, Dy = 28f, Sx = 1f, Sy = 1f },
                    ["torso"] = new BonePose { RotDeg = 12f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = 14f, Sx = 1f, Sy = 1f },
                    ["wing_near"] = new BonePose { RotDeg = -32f, Sx = 1f, Sy = 1f },
                    ["wing_far"] = new BonePose { RotDeg = 30f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = -20f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.FireStormCast] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = -8f, Dy = 18f, Sx = 0.96f, Sy = 1.05f },
                    ["torso"] = new BonePose { RotDeg = 10f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = 8f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = 28f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = 24f, Sx = 1f, Sy = 1f },
                    ["scarf_back"] = new BonePose { RotDeg = 22f, Sx = 1f, Sy = 1f },
                    ["scarf_front"] = new BonePose { RotDeg = -22f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.EarthTwinSlam] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dy = 10f, Sx = 0.96f, Sy = 1.06f },
                    ["torso"] = new BonePose { RotDeg = 4f, Dy = 4f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = 6f, Dy = 2f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = 18f, Dx = -6f, Dy = 10f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = -18f, Dx = 6f, Dy = 10f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.BossClubSlam] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 12f, Dy = 6f, Sx = 1f, Sy = 1.04f },
                    ["torso"] = new BonePose { RotDeg = -10f, Dy = 3f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = 8f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = -24f, Dy = 10f, Sx = 1f, Sy = 1f },
                    ["club"] = new BonePose { RotDeg = 28f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = 18f, Sx = 1f, Sy = 1f },
                };
            }
            else
            {
                m[PetRigArchetype.MeleeCharge] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 28f, Dy = 4f, Sx = 1.06f, Sy = 0.95f },
                    ["torso"] = new BonePose { RotDeg = -14f, Dx = 4f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -16f, Dx = 4f, Dy = -4f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = -26f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = 32f, Sx = 1f, Sy = 1f },
                    ["leg_front"] = new BonePose { RotDeg = 20f, Sx = 1f, Sy = 1f },
                    ["leg_back"] = new BonePose { RotDeg = -20f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.BowVolley] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 10f, Sx = 1f, Sy = 1f },
                    ["torso"] = new BonePose { RotDeg = -6f, Sx = 1f, Sy = 1f },
                    ["arm_bow"] = new BonePose { RotDeg = -6f, Dx = 2f, Sx = 1f, Sy = 1f },
                    ["arm_draw"] = new BonePose { RotDeg = -16f, Dx = 4f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = 22f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.DragonBreath] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 16f, Dy = 10f, Sx = 1.05f, Sy = 0.96f },
                    ["torso"] = new BonePose { RotDeg = -12f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -14f, Dx = 4f, Sx = 1f, Sy = 1f },
                    ["wing_near"] = new BonePose { RotDeg = 36f, Sx = 1f, Sy = 1f },
                    ["wing_far"] = new BonePose { RotDeg = -34f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = 22f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.FireStormCast] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 20f, Dy = 24f, Sx = 1.04f, Sy = 0.96f },
                    ["torso"] = new BonePose { RotDeg = -12f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -6f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = -22f, Dx = 4f, Sx = 1f, Sy = 1f },
                    ["tail"] = new BonePose { RotDeg = -24f, Sx = 1f, Sy = 1f },
                    ["scarf_back"] = new BonePose { RotDeg = -18f, Sx = 1f, Sy = 1f },
                    ["scarf_front"] = new BonePose { RotDeg = 24f, Sx = 1f, Sy = 1f },
                    ["leg_front"] = new BonePose { RotDeg = 16f, Sx = 1f, Sy = 1f },
                    ["leg_back"] = new BonePose { RotDeg = -18f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.EarthTwinSlam] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = 8f, Dy = -10f, Sx = 1.08f, Sy = 0.90f },
                    ["torso"] = new BonePose { RotDeg = -8f, Dy = -4f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -8f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = -14f, Dx = 4f, Dy = -14f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = 14f, Dx = -4f, Dy = -14f, Sx = 1f, Sy = 1f },
                };
                m[PetRigArchetype.BossClubSlam] = new Dictionary<string, BonePose>
                {
                    ["root"] = new BonePose { Dx = -18f, Dy = -8f, Sx = 1.08f, Sy = 0.92f },
                    ["torso"] = new BonePose { RotDeg = 12f, Dx = -2f, Dy = -2f, Sx = 1f, Sy = 1f },
                    ["head"] = new BonePose { RotDeg = -6f, Sx = 1f, Sy = 1f },
                    ["arm_front"] = new BonePose { RotDeg = 6f, Dx = -8f, Dy = 2f, Sx = 1f, Sy = 1f },
                    ["club"] = new BonePose { RotDeg = 74f, Sx = 1f, Sy = 1f },
                    ["arm_back"] = new BonePose { RotDeg = -22f, Sx = 1f, Sy = 1f },
                };
            }
            return m;
        }

        private static BonePose GetPose(Dictionary<string, BonePose> dict, string key)
            => dict.TryGetValue(key, out var v) ? v : BonePose.Identity;

        private static void CopyPoseDict(Dictionary<string, BonePose> src, Dictionary<string, BonePose> dst)
        {
            dst.Clear();
            foreach (var kv in src) dst[kv.Key] = kv.Value;
        }

        private static float EaseOutQuint(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - Mathf.Pow(1f - t, 5f);
        }

        private static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
        }
    }
}
