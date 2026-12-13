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

        // Universal 60fps Live2D-Grade Skinned Mesh Animator (zero 3-frame slideshow stutter!)
        private LivingMeshGraphic _livingMesh;
        private RectTransform _livingRt;
        private LivingRigProfile _livingProfile;
        private float _livingFlipX = 1f;
        private float _multiStrikeSnapLeft;
        private string _actorElement = "wood";
        private ActorAttackMotionStyle _attackMotionStyle = ActorAttackMotionStyle.RangedSurge;

        // Shared per-actor material (lazily allocated & bound ONLY during hit-flash or active status -> idle actors use zero-cost UI/Default!)
        private Material _actorMat;
        private bool _isBendMat;
        private bool _matBound;
        private Vector2 _lastContainerPos = new Vector2(float.NaN, float.NaN);
        private float _lastShadowScale = -1f;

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
            _actorElement = string.IsNullOrEmpty(element) ? "wood" : element;
            _baseX750 = x750;
            _baseY750 = groundY750;
            _height750 = height750;
            CreateShell(parent, $"PetRig_{petId}", x750, groundY750);

            // 全图鉴 100 灵宠 + 5 皮肤统一采用 60fps Live2D 级 20×20 解剖学蒙皮网格（零 3 帧幻灯片卡顿 · 翅膀/披风/尾羽丝滑律动 · 100% 朝右迎敌！）
            var profile = LivingRigCatalog.ResolvePet(petId, skinId);
            _attackMotionStyle = profile.MotionStyle;

            var skinDef = !string.IsNullOrEmpty(skinId) ? BalanceDatabase.Instance?.GetSkin(skinId) : null;
            string primaryPath;
            string altPath;
            if (skinDef != null && !string.IsNullOrEmpty(skinDef.BodyPath))
            {
                primaryPath = skinDef.BodyPath;
                altPath = skinDef.PortraitPath;
            }
            else
            {
                primaryPath = AssetLoader.PetShowcasePath(petId, 1, null);
                altPath = AssetLoader.PetAvatarPath(petId, 1, null);
            }
            BuildLivingMeshSprite(primaryPath, profile, wantFacingRight: true, fallbackAltPath: altPath, battleScoped: false);
        }

        public void BuildEnemy(Transform parent, string enemyId, string explicitImage, bool isBoss, string element, float x750, float groundY750, float height750)
        {
            _facingRight = false;
            _actorElement = string.IsNullOrEmpty(element) ? "wood" : element;
            _baseX750 = x750;
            _baseY750 = groundY750;
            _height750 = height750;
            CreateShell(parent, $"EnemyRig_{enemyId}", x750, groundY750);

            // 全 16 怪物 + 14 章节 Boss 灵宠统一采用 60fps Live2D 级蒙皮网格（零 boss_main 劫持 · 100% 朝左面对玩家 · 毒蟾鸣囊/蝠王扇翅/软泥果冻丝滑律动！）
            var profile = LivingRigCatalog.ResolveEnemy(enemyId, explicitImage);
            _attackMotionStyle = profile.MotionStyle == ActorAttackMotionStyle.RangedSurge
                ? ActorAttackMotionStyle.RangedSurge
                : ActorAttackMotionStyle.BossSlam;
            string path = AssetLoader.EnemyImagePath(enemyId, explicitImage);
            BuildLivingMeshSprite(path, profile, wantFacingRight: false, fallbackAltPath: null, battleScoped: true);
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
            _livingMesh = null;
            _livingRt = null;
            _livingFlipX = 1f;
            _multiStrikeSnapLeft = 0f;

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

            // 延迟材质策略：常态 0 状态/0 闪白时直接使用零开销 UI/Default（省去全队 6~8 个 12KB 片元着色器常驻占用），
            // 仅当受击闪白或挂载灼烧/破防/中毒/眩晕/狂暴/战意状态时瞬间按需挂载 PetTower/SpriteBend，像素效果 100% 等价！
            if (_actorMat != null)
            {
                UnityEngine.Object.Destroy(_actorMat);
                _actorMat = null;
            }
            _matBound = false;
            _lastContainerPos = new Vector2(float.NaN, float.NaN);
            _lastShadowScale = -1f;
        }

        private bool NeedsCustomMaterial =>
            _flashLeft > 0f || _hitFreezeLeft > 0f
            || _burnAmt > 0.005f || _defBreakAmt > 0.005f || _poisonAmt > 0.005f
            || _stunAmt > 0.005f || _rageAmt > 0.005f || _buffAmt > 0.005f;

        private void EnsureActorMaterialAllocated()
        {
            if (_actorMat != null) return;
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

        private void SyncActorMaterialBinding()
        {
            bool wantCustom = NeedsCustomMaterial;
            if (wantCustom == _matBound) return;
            if (wantCustom)
            {
                EnsureActorMaterialAllocated();
                if (_actorMat == null) return;
                if (_livingMesh != null) _livingMesh.material = _actorMat;
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (_parts[i]?.Img != null) _parts[i].Img.material = _actorMat;
                }
                _matBound = true;
            }
            else
            {
                if (_livingMesh != null) _livingMesh.material = null;
                for (int i = 0; i < _parts.Count; i++)
                {
                    if (_parts[i]?.Img != null) _parts[i].Img.material = null;
                }
                _matBound = false;
            }
        }

        /// <summary>
        /// 实时驱动角色本体全身材质级状态着色（通体灼烧/破防龟裂/紫绿中毒/眩晕失神/狂暴过载/增益战意光边）与物理姿态联动。
        /// </summary>
        public void SetStatusVisuals(float burn, float defBreak, float poison, float stun, float rage, float buff, Color buffColor)
        {
            float nb = Mathf.Clamp01(burn);
            float nd = Mathf.Clamp01(defBreak);
            float np = Mathf.Clamp01(poison);
            float ns = Mathf.Clamp01(stun);
            float nr = Mathf.Clamp01(rage);
            float nf = Mathf.Clamp01(buff);
            if (Mathf.Abs(nb - _burnAmt) < 0.001f
                && Mathf.Abs(nd - _defBreakAmt) < 0.001f
                && Mathf.Abs(np - _poisonAmt) < 0.001f
                && Mathf.Abs(ns - _stunAmt) < 0.001f
                && Mathf.Abs(nr - _rageAmt) < 0.001f
                && Mathf.Abs(nf - _buffAmt) < 0.001f
                && (nf <= 0.005f || buffColor == _buffColor))
            {
                return;
            }
            _burnAmt = nb;
            _defBreakAmt = nd;
            _poisonAmt = np;
            _stunAmt = ns;
            _rageAmt = nr;
            _buffAmt = nf;
            _buffColor = buffColor;
            SyncActorMaterialBinding();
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
            else if (_livingMesh != null) ApplyLivingMeshMotion(_time, forceImmediate: true);
        }

        private void BuildLivingMeshSprite(
            string logicalPath,
            LivingRigProfile profile,
            bool wantFacingRight,
            string fallbackAltPath = null,
            bool battleScoped = true)
        {
            _spec = null;
            _isMultiPart = false;
            _livingProfile = profile;
            _livingFlipX = ActorAnimSheetCatalog.ComputeHorizontalFlip(profile.NativeFacingRight, wantFacingRight);

            var go = new GameObject("LivingMeshActor", typeof(RectTransform), typeof(LivingMeshGraphic));
            go.transform.SetParent(_rigRootRt, false);
            _livingMesh = go.GetComponent<LivingMeshGraphic>();
            _livingMesh.raycastTarget = false;
            _livingMesh.color = Color.white;
            SyncActorMaterialBinding();

            _livingRt = (RectTransform)go.transform;
            _livingRt.anchorMin = _livingRt.anchorMax = new Vector2(0.5f, 0.5f);
            // Pivot strictly on the measured foot bottom VMin so every character's feet rest dead-on groundY750!
            _livingRt.pivot = new Vector2(0.5f, Mathf.Clamp(profile.VMin, 0.02f, 0.35f));
            _livingRt.anchoredPosition = Vector2.zero;
            _livingRt.localScale = Vector3.one;
            _livingRt.localEulerAngles = Vector3.zero;

            var sp = AssetLoader.LoadSpriteSync(logicalPath, battleScoped: battleScoped);
            if (sp == null && !string.IsNullOrEmpty(fallbackAltPath))
                sp = AssetLoader.LoadSpriteSync(fallbackAltPath, battleScoped: battleScoped);

            if (sp != null)
            {
                ApplyLivingMeshSprite(sp, fadeIn: false);
                ApplyLivingMeshMotion(_time);
            }
            else
            {
                _livingMesh.Configure(UiSprites.TransparentSprite, profile, wantFacingRight, _livingFlipX, _phase);
                _livingRt.sizeDelta = new Vector2(_L.Px(_height750), _L.Px(_height750));
                AssetLoader.LoadSpriteAsync(logicalPath, loaded =>
                {
                    if (loaded != null && _livingMesh != null)
                    {
                        ApplyLivingMeshSprite(loaded, fadeIn: true);
                        ApplyLivingMeshMotion(_time);
                    }
                    else if (!string.IsNullOrEmpty(fallbackAltPath) && _livingMesh != null)
                    {
                        AssetLoader.LoadSpriteAsync(fallbackAltPath, altSp =>
                        {
                            if (altSp != null && _livingMesh != null)
                            {
                                ApplyLivingMeshSprite(altSp, fadeIn: true);
                                ApplyLivingMeshMotion(_time);
                            }
                        }, battleScoped: battleScoped, priority: AssetLoadPriority.Immediate, owner: _livingMesh);
                    }
                }, battleScoped: battleScoped, priority: AssetLoadPriority.Immediate, owner: _livingMesh);
            }
        }

        private void ApplyLivingMeshSprite(Sprite sp, bool fadeIn = false)
        {
            if (_livingMesh == null || _livingRt == null || sp == null) return;
            _livingMesh.Configure(sp, _livingProfile, _facingRight, _livingFlipX, _phase);
            if (fadeIn && _host != null)
            {
                _host.StartCoroutine(FadeGraphicInRoutine(_livingMesh, 0.16f));
            }
            else
            {
                _livingMesh.color = Color.white;
            }

            // Normalize height by visible alpha span (VMax - VMin) so wide-winged creatures (e.g. Fire Bat King) stay imposing!
            float visV = Mathf.Clamp(_livingProfile.VMax - _livingProfile.VMin, 0.44f, 1.0f);
            float visU = Mathf.Clamp(_livingProfile.UMax - _livingProfile.UMin, 0.34f, 1.0f);
            float heightBoost = Mathf.Clamp(0.90f / visV, 0.96f, 1.48f);
            float hPx = _L.Px(_height750) * heightBoost;
            float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 1f;
            float wPx = Mathf.Clamp(hPx * aspect, hPx * 0.55f, hPx * 1.65f);
            _livingRt.sizeDelta = new Vector2(wPx, hPx);
            if (_shadowRt != null)
            {
                float visWpx = wPx * visU;
                _shadowRt.sizeDelta = new Vector2(Mathf.Clamp(visWpx * 0.72f, _L.Px(84f), _L.Px(244f)), _L.Px(_height750 * 0.140f));
            }
        }

        private static IEnumerator FadeGraphicInRoutine(Graphic g, float dur)
        {
            if (g == null) yield break;
            float t = 0f;
            while (t < dur && g != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                g.color = new Color(1f, 1f, 1f, u);
                yield return null;
            }
            if (g != null) g.color = Color.white;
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
            else if (_livingMesh != null && _livingMesh.Sprite != null)
            {
                ApplyLivingMeshSprite(_livingMesh.Sprite, fadeIn: false);
            }
            if (_shadowRt != null && _isMultiPart)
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
                Vector2 freezePos = _L.Pos(_baseX750 + _worldOffset750.x + shiverX, _baseY750 + _worldOffset750.y);
                _containerRt.anchoredPosition = freezePos;
                _lastContainerPos = freezePos;
                SyncActorMaterialBinding();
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
                SyncActorMaterialBinding();
                ApplyFlashUniform(f * 0.94f, c);
                if (_flashLeft <= 0f)
                {
                    ApplyFlashUniform(0f, c);
                    SyncActorMaterialBinding();
                }
            }
            else if (_matBound && !NeedsCustomMaterial)
            {
                SyncActorMaterialBinding();
            }

            // Update hit recoil timer
            if (_hitU > 0f)
            {
                _hitU += dt / Mathf.Max(0.08f, _hitDur);
                if (_hitU >= 1f) _hitU = 0f;
            }
            if (_multiStrikeSnapLeft > 0f)
            {
                _multiStrikeSnapLeft = Mathf.Max(0f, _multiStrikeSnapLeft - dt);
            }

            // Update micro energy-charge hop
            float hopY750 = 0f;
            if (_hopLeft > 0f)
            {
                _hopLeft = Mathf.Max(0f, _hopLeft - dt);
                float hu = 1f - (_hopLeft / Mathf.Max(0.05f, _hopDur));
                hopY750 = -Mathf.Sin(hu * Mathf.PI) * 18f;
            }

            // Apply world position only when changed (prevents per-frame RectTransform dirty on stationary actors!)
            Vector2 targetPos = _L.Pos(_baseX750 + _worldOffset750.x, _baseY750 + _worldOffset750.y + hopY750);
            if (float.IsNaN(_lastContainerPos.x) || (targetPos - _lastContainerPos).sqrMagnitude > 0.0025f)
            {
                _containerRt.anchoredPosition = targetPos;
                _lastContainerPos = targetPos;
            }

            if (_isMultiPart)
            {
                ApplyMultiPartPose(_time);
            }
            else if (_livingMesh != null)
            {
                ApplyLivingMeshMotion(_time, forceImmediate: false);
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

        private void ApplyLivingMeshMotion(float t, bool forceImmediate = false)
        {
            if (_livingMesh == null) return;
            float snapNorm = Mathf.Clamp01(_multiStrikeSnapLeft / 0.18f);
            _livingMesh.SetPoseState(t, _inAction, _actionU, _hitU, _hitIntensity, snapNorm, _stunAmt, _burnAmt, _rageAmt, forceImmediate);

            if (_shadowRt != null && _livingProfile.Floating)
            {
                float freq = _livingProfile.CycleFreq > 0.5f ? _livingProfile.CycleFreq : 4.2f;
                float lift = Mathf.Sin(t * freq + _phase - 0.48f);
                float sFact = Mathf.Clamp(0.92f - lift * 0.11f, 0.72f, 1.04f);
                if (Mathf.Abs(sFact - _lastShadowScale) > 0.004f)
                {
                    _shadowRt.localScale = new Vector3(sFact, sFact, 1f);
                    _lastShadowScale = sFact;
                }
            }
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

        /// <summary>多段大招后续连击同步动作闪斩：切至爆发攻击帧 + 留下一道属性残影，让每一段连击都有真实招式感！</summary>
        public void TriggerMultiStrikeSnap(string element = null)
        {
            _multiStrikeSnapLeft = 0.18f;
            TriggerChargeHop();
            if (!string.IsNullOrEmpty(element)) _actorElement = element;
            SpawnDashAfterimage(BattleLayoutMetrics.FxElementColor(_actorElement), startAlpha: 0.48f, duration: 0.20f);
        }

        /// <summary>在高速冲锋/爆发斩击路径上生成半透明属性流光残影（零材质分配，0.22s 自动消散）。</summary>
        private void SpawnDashAfterimage(Color tint, float startAlpha = 0.50f, float duration = 0.22f)
        {
            if (_host == null || _containerRt == null || _containerRt.parent == null || _livingMesh == null || _livingMesh.Sprite == null || _livingRt == null)
                return;
            var ghostGo = new GameObject("DashGhost", typeof(RectTransform), typeof(Image));
            ghostGo.transform.SetParent(_containerRt.parent, false);
            int selfIdx = _containerRt.GetSiblingIndex();
            ghostGo.transform.SetSiblingIndex(Mathf.Max(0, selfIdx));

            var gImg = ghostGo.GetComponent<Image>();
            gImg.sprite = _livingMesh.Sprite;
            gImg.preserveAspect = true;
            gImg.raycastTarget = false;
            Color col = Color.Lerp(tint, Color.white, 0.35f);
            col.a = startAlpha;
            gImg.color = col;
            if (BattleMaterials.Additive != null) gImg.material = BattleMaterials.Additive;

            var gRt = (RectTransform)ghostGo.transform;
            gRt.anchorMin = _livingRt.anchorMin;
            gRt.anchorMax = _livingRt.anchorMax;
            gRt.pivot = _livingRt.pivot;
            gRt.sizeDelta = _livingRt.sizeDelta;
            gRt.position = _livingRt.position;
            gRt.localRotation = Quaternion.identity;
            gRt.localScale = new Vector3(_livingFlipX, 1f, 1f);

            _host.StartCoroutine(FadeGhostRoutine(gImg, gRt, startAlpha, duration));
        }

        private static IEnumerator FadeGhostRoutine(Image img, RectTransform rt, float startAlpha, float duration)
        {
            float t = 0f;
            Vector3 startScale = rt.localScale;
            while (t < duration && img != null && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / duration);
                var c = img.color;
                c.a = startAlpha * (1f - u) * (1f - u);
                img.color = c;
                float sc = Mathf.Lerp(1f, 0.90f, u);
                rt.localScale = new Vector3(startScale.x * sc, startScale.y * sc, 1f);
                yield return null;
            }
            if (img != null) UnityEngine.Object.Destroy(img.gameObject);
        }

        public void TriggerHitRecoil(Color flashColor, float duration = 0.26f, float intensity = 1f, float hitStopSec = 0f)
        {
            _flashColor = flashColor;
            _flashDur = Mathf.Max(0.10f, duration * 0.82f);
            _flashLeft = _flashDur;
            _hitIntensity = Mathf.Clamp(intensity, 0.45f, 1.5f);
            _hitFreezeLeft = Mathf.Clamp(hitStopSec, 0f, 0.06f);
            SyncActorMaterialBinding();
            ApplyFlashUniform(0.96f, Color.white);
            _hitDur = Mathf.Max(0.16f, duration);
            _hitU = 0.001f;
        }

        public void TriggerDotTint(Color tint, float duration = 0.28f)
        {
            _flashColor = tint;
            _flashDur = duration;
            _flashLeft = duration;
            SyncActorMaterialBinding();
            ApplyFlashUniform(0.62f, tint);
        }

        public IEnumerator PlayAttackRoutine(Vector2 targetWorld750, bool heavy, Action onStrikePeak, float animSpeed = 1f)
        {
            if (_containerRt == null)
            {
                onStrikePeak?.Invoke();
                yield break;
            }

            _inAction = true;
            _actionU = 0f;
            // 业界顶级脆爽 4 拍节奏：利落蓄力起手(0.13s) → 爆发释放(u=0.28) → 打击滞留展示 → 丝滑弹回，全局响应 AnimSpeed！
            float baseDur = heavy
                ? PetTower.Gameplay.CombatCadenceMath.HeavyRigDurationSec
                : PetTower.Gameplay.CombatCadenceMath.NormalRigDurationSec;
            float dur = PetTower.Gameplay.CombatCadenceMath.ScaleDur(baseDur, animSpeed, 0.18f);
            bool struck = false;

            // 近战/剑士/重装冲入 400px 中央对决走廊挥斩（留足视觉打击距离 + 3 道流光残影！）；远程/法系前倾爆发！
            bool isMeleeDash = Archetype == PetRigArchetype.MeleeCharge
                || Archetype == PetRigArchetype.EarthTwinSlam
                || (_facingRight && _attackMotionStyle == ActorAttackMotionStyle.MeleeDash);
            bool isBossSlam = Archetype == PetRigArchetype.BossClubSlam
                || (!_facingRight && _attackMotionStyle == ActorAttackMotionStyle.BossSlam);
            float lungeDistX;
            if (isMeleeDash) lungeDistX = Mathf.Clamp((targetWorld750.x - _baseX750) * (heavy ? 0.56f : 0.48f), 135f, 240f);
            else if (isBossSlam) lungeDistX = heavy ? -136f : -96f;
            else if (!_facingRight) lungeDistX = heavy ? -72f : -50f;
            else lungeDistX = heavy ? 62f : 42f;

            Color ghostColor = BattleLayoutMetrics.FxElementColor(_actorElement);
            int ghostsSpawned = 0;
            bool returnGhostSpawned = false;
            float ghostDur = PetTower.Gameplay.CombatCadenceMath.ScaleDur(0.18f, animSpeed, 0.08f);

            float elapsed = 0f;
            while (elapsed < dur && _containerRt != null)
            {
                elapsed += Time.deltaTime;
                _actionU = Mathf.Clamp01(elapsed / dur);

                float travel;
                if (_actionU < 0.22f)
                {
                    travel = -0.14f * EaseInOutCubic(_actionU / 0.22f);
                }
                else if (_actionU < 0.34f)
                {
                    travel = Mathf.Lerp(-0.14f, 1f, EaseOutQuint((_actionU - 0.22f) / 0.12f));
                }
                else if (_actionU < 0.58f)
                {
                    travel = 1f;
                }
                else
                {
                    travel = 1f - EaseInOutCubic((_actionU - 0.58f) / 0.42f);
                }

                float arcY = (isMeleeDash || isBossSlam) ? -Mathf.Sin(Mathf.Clamp01(travel) * Mathf.PI) * (heavy ? 26f : 19f) : 0f;
                _worldOffset750 = new Vector2(lungeDistX * travel, arcY);

                // 高速冲锋阶段连续释放 3 道属性流光残影（让近战冲斩与大招出招质感直接拉满！）
                if (!_isMultiPart)
                {
                    if (ghostsSpawned == 0 && _actionU >= 0.23f)
                    {
                        ghostsSpawned = 1;
                        SpawnDashAfterimage(ghostColor, heavy ? 0.56f : 0.44f, ghostDur);
                    }
                    else if (ghostsSpawned == 1 && _actionU >= 0.28f)
                    {
                        ghostsSpawned = 2;
                        SpawnDashAfterimage(ghostColor, heavy ? 0.52f : 0.40f, ghostDur);
                    }
                    else if (ghostsSpawned == 2 && _actionU >= 0.33f && (isMeleeDash || isBossSlam || heavy))
                    {
                        ghostsSpawned = 3;
                        SpawnDashAfterimage(ghostColor, heavy ? 0.58f : 0.46f, ghostDur);
                    }
                    else if (!returnGhostSpawned && _actionU >= 0.64f && (isMeleeDash || isBossSlam))
                    {
                        returnGhostSpawned = true;
                        SpawnDashAfterimage(ghostColor, 0.34f, ghostDur * 0.85f);
                    }
                }

                if (!struck && _actionU >= PetTower.Gameplay.CombatCadenceMath.RigStrikePeakU)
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
