using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    public struct TurnPetDamageSummary
    {
        public int SlotIndex;
        public float SlotX750;
        public float SlotY750;
        public string Element;
        public int Damage;
        public bool IsCrit;
    }

    /// <summary>
    /// 1:1 复刻 src/scenes/battle/BattleFx.ts + damageFloatStyle.ts + ScreenShake.ts：
    /// - 震屏（强震不被弱震打断，线性衰减）+ 全屏闪光层
    /// - 物理粒子池（重力、阻力、发射角/散射角、加法混合）
    /// - 玩家五行属性刃（fx_*_blade.png + 贝塞尔弧线 + 尾焰条 + 残影 + 枪口闪 + fx_*_impact.png 命中爆发 + 暴击 2 帧停顿 & 星芒）
    /// - 敌人敌对能量矛（fx_enemy_bolt.png + fx_enemy_impact.png）+ 怪物施法法阵（fx_summon_circle.png）+ 封珠连线光束
    /// - 帧驱动伤害飘字（五行配色 + 暴击近白高亮与横向抖动 + 「克」标 + 回合总伤害分档大字 + 槽位累计伤害 + 英雄受击/回血/中毒持久飘字 + 技能横幅）
    /// </summary>
    public sealed class BattleFxController
    {
        private sealed class ParticleItem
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
            public float SpinDeg;
        }

        private struct DmgMotionPreset
        {
            public float StartScale;
            public float PeakScale;
            public float SettleScale;
            public float PopFrames;
            public float SettleFrames;
            public float StartYOffset;
            public float RiseFrames;
            public float RiseDist;
            public float ReturnFrames;
            public float ReturnTo;
            public float ReboundFrames;
            public float ReboundTo;
            public float HoldFrames;
            public float DriftFrames;
            public float DriftDist;
            public float LifeFrames;
            public float FadeStart;
            public float ShakeDur;
            public float ShakeAmp;
            public float JitterFrames;
            public float JitterAmp;
        }

        private sealed class DmgFloatItem
        {
            public Text Txt;
            public CanvasGroup Cg;
            public RectTransform Rt;
            public float BaseX750;
            public float BaseY750;
            public float ArcDx750;
            public float HalfW750;
            public float HalfH750;
            public float SettleHalfW750;
            public float SettleHalfH750;
            public float SettleOffsetY750;
            public float BaseScale;
            public DmgMotionPreset Motion;
            public float DelayFrames;
            public float T;
            public bool IsCrit;
            public bool PersistUntilDone;
            public bool IsTurnTotal;
            public FloatLane Lane;
            public int SlotIndex;
            public int PairId;
            public Color BaseColor;
            public float LadderLiftY750;
            public float LadderTargetLiftY750;
            public float LadderScaleMul = 1f;
            public float LadderAlphaMul = 1f;
            public int OdometerFrom;
            public int OdometerTarget;
            public int OdometerLastShown;
            public float OdometerElapsed;
            public float OdometerDur;
            public string OdometerStyle;
            public float OdometerDigitH750;
        }

        private const int MaxConcurrentTransientFloats = 12;
        private int _nextPairId = 1;

        private void ComputeMotionExcursions750(DmgMotionPreset motion, bool isCrit, out float maxMotionScale, out float maxRise750, out float maxDrop750, out float maxShakeX750)
        {
            float s2 = BattleLayoutMetrics.LogicW / 375f;
            maxMotionScale = Mathf.Max(1f, Mathf.Max(motion.StartScale, Mathf.Max(motion.PeakScale, motion.SettleScale)));
            float rise = Mathf.Max(0f, motion.RiseDist) * s2;
            float drift = Mathf.Max(0f, motion.DriftDist) * s2;
            float retUp = Mathf.Max(0f, motion.ReturnTo) * s2;
            float rebUp = Mathf.Max(0f, motion.ReboundTo) * s2;
            float startUp = Mathf.Max(0f, -motion.StartYOffset) * s2;
            maxRise750 = Mathf.Max(startUp, Mathf.Max(rise, Mathf.Max(retUp, rebUp)) + drift);

            float startDown = Mathf.Max(0f, motion.StartYOffset) * s2;
            float retDown = Mathf.Max(0f, -motion.ReturnTo) * s2;
            float rebDown = Mathf.Max(0f, -motion.ReboundTo) * s2;
            maxDrop750 = Mathf.Max(startDown, Mathf.Max(retDown, rebDown));

            maxShakeX750 = 0f;
            if (isCrit && motion.ShakeDur > 0f) maxShakeX750 += Mathf.Abs(motion.ShakeAmp) * s2;
            if (motion.JitterFrames > 0f) maxShakeX750 += Mathf.Abs(motion.JitterAmp) * s2;
        }

        private static readonly Dictionary<string, Sprite> SculptedCache = new Dictionary<string, Sprite>();

        private static Sprite LoadSculptedSprite(string name)
        {
            if (SculptedCache.TryGetValue(name, out var sp) && sp != null) return sp;
            sp = AssetLoader.LoadSpriteSync($"images/fx/dmg_num/{name}.png");
            if (sp != null) SculptedCache[name] = sp;
            return sp;
        }

        private static string ElementDmgStyle(string element)
        {
            switch (element)
            {
                case "metal": return "metal";
                case "wood": return "wood";
                case "water": return "water";
                case "fire": return "fire";
                case "earth": return "earth";
                default: return "metal";
            }
        }

        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;

        private RectTransform _shakeTarget;
        private Vector2 _shakeBasePos;
        private float _shakeTimeLeft;
        private float _shakeDuration;
        private float _shakeIntensity750;

        private RectTransform _fxLayerRt;
        private RectTransform _floatLayerRt;
        private Image _flashOverlayImg;
        private float _flashTimeLeft;
        private float _flashDuration;
        private Color _flashColor;
        private float _flashMaxAlpha;

        private readonly List<ParticleItem> _particles = new List<ParticleItem>(180);
        private readonly Stack<ParticleItem> _particleFree = new Stack<ParticleItem>(180);
        private readonly List<DmgFloatItem> _floats = new List<DmgFloatItem>(24);
        private BattleFxImagePool _fxPool;
        private BattleSpriteTweenRunner _tweens;
        private Sprite _moteSp;
        private Sprite _flareSp;
        private Sprite _starFlareSp;
        private Sprite _raysSp;
        private Sprite _tacticalBeamSp;
        private Sprite _tacticalPrismSp;
        private Sprite _healPlusSp;
        private bool _fxSpritesLoaded;
        private readonly Dictionary<string, Sprite> _elMoteSp = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private GameObject _auditCutinGo;
        private GameObject _auditInPlaceGo;
        private GameObject _auditSurgeGo;
        private GameObject _auditZenithGo;

        public BattleFxController(BattleLayoutMetrics layout, MonoBehaviour host)
        {
            _L = layout;
            _host = host;
        }

        public void Build(Transform parent, RectTransform shakeTarget)
        {
            _shakeTarget = shakeTarget;
            _shakeBasePos = shakeTarget != null ? shakeTarget.anchoredPosition : Vector2.zero;

            _fxLayerRt = UiKit.CreateRect("BattleFxLayer", parent);
            UiKit.Stretch(_fxLayerRt);
            BattleSubCanvas.Attach(_fxLayerRt, interactive: false);

            _floatLayerRt = UiKit.CreateRect("BattleFloatLayer", parent);
            UiKit.Stretch(_floatLayerRt);
            BattleSubCanvas.Attach(_floatLayerRt, interactive: false);

            _fxPool = new BattleFxImagePool(_fxLayerRt, prewarmCount: 8, maxCached: 240);
            _tweens = new BattleSpriteTweenRunner();
            _moteSp = MoteSprite();
            _fxSpritesLoaded = false;
            _flareSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/combo/combo_flare.png") ?? _moteSp;
            _starFlareSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png") ?? _moteSp;
            _raysSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png");
            _tacticalBeamSp = AssetLoader.TryGetCachedSprite(ElementalVfxCatalog.TacticalBeamSpritePath);
            _tacticalPrismSp = AssetLoader.TryGetCachedSprite(ElementalVfxCatalog.TacticalVdpPrismSpritePath);
            _healPlusSp = AssetLoader.TryGetCachedSprite("images/fx/status/fx_status_heal_plus.png");
            _elMoteSp.Clear();
            for (int i = 0; i < ElementalVfxCatalog.AllOrbElements.Length; i++)
            {
                string el = ElementalVfxCatalog.AllOrbElements[i];
                var phys = ElementalVfxCatalog.ParticlePhysicsOf(el);
                var sp = AssetLoader.TryGetCachedSprite(phys.MoteSpritePath) ?? _moteSp;
                if (sp != null) _elMoteSp[el] = sp;
            }

            _flashOverlayImg = UiKit.CreateImage("BattleFlashOverlay", parent, new Color(1, 1, 1, 0));
            UiKit.Stretch((RectTransform)_flashOverlayImg.transform);
            _flashOverlayImg.gameObject.SetActive(false);
        }

        /// <summary>分帧增量预热特效对象池（首帧仅建 8 槽，后续帧无感补齐至满池，消除进局内瞬卡）。</summary>
        public void WarmPoolStep(int addCount)
        {
            _fxPool?.PrewarmStep(addCount);
        }

        /// <summary>补齐尚未命中缓存的战斗通用 VFX 贴图（由首帧后第 1 帧静默调用，或首次播特效前按需补齐）。</summary>
        public void EnsureFxSpritesLoaded()
        {
            if (_fxSpritesLoaded) return;
            _fxSpritesLoaded = true;
            _flareSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_flare.png") ?? _moteSp;
            _starFlareSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png") ?? _moteSp;
            _raysSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png");
            _tacticalBeamSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.TacticalBeamSpritePath);
            _tacticalPrismSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.TacticalVdpPrismSpritePath);
            _healPlusSp = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_heal_plus.png");
            for (int i = 0; i < ElementalVfxCatalog.AllOrbElements.Length; i++)
            {
                string el = ElementalVfxCatalog.AllOrbElements[i];
                var phys = ElementalVfxCatalog.ParticlePhysicsOf(el);
                var sp = AssetLoader.LoadSpriteSync(phys.MoteSpritePath) ?? _moteSp;
                if (sp != null) _elMoteSp[el] = sp;
            }
        }

        public void Update(float dt)
        {
            UpdateShake(dt);
            UpdateFlash(dt);
            UpdateParticles(dt);
            _tweens?.Update(dt);
            UpdateFloats(dt);
        }

        private Image RentFxImage(string name, Color color, Sprite sprite, Material mat = null, bool preserveAspect = true)
        {
            if (_fxPool != null) return _fxPool.Rent(name, color, sprite, mat, preserveAspect);
            var img = UiKit.CreateImage(name, _fxLayerRt, color);
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            if (mat != null) img.material = mat;
            return img;
        }

        private void ReturnFxImage(Image img)
        {
            if (img == null) return;
            if (_fxPool != null) _fxPool.Return(img);
            else UnityEngine.Object.Destroy(img.gameObject);
        }

        private ParticleItem RentParticleItem()
        {
            return _particleFree.Count > 0 ? _particleFree.Pop() : new ParticleItem();
        }

        private void RecycleParticleItem(ParticleItem p)
        {
            if (p == null) return;
            p.Rt = null;
            p.Img = null;
            if (_particleFree.Count < 220) _particleFree.Push(p);
        }

        public void ClearTransient()
        {
            _tweens?.ClearAll();
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                if (_floats[i].PersistUntilDone) continue;
                if (_floats[i].Rt != null) UnityEngine.Object.Destroy(_floats[i].Rt.gameObject);
                _floats.RemoveAt(i);
            }
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                if (p.Img != null) ReturnFxImage(p.Img);
                else if (p.Rt != null) UnityEngine.Object.Destroy(p.Rt.gameObject);
                RecycleParticleItem(p);
                _particles.RemoveAt(i);
            }
            if (_fxLayerRt != null)
            {
                for (int i = _fxLayerRt.childCount - 1; i >= 0; i--)
                {
                    var child = _fxLayerRt.GetChild(i);
                    if (child != null && child.gameObject.activeSelf && child.name.StartsWith("Tactical", StringComparison.Ordinal))
                        UnityEngine.Object.Destroy(child.gameObject);
                }
            }
            _flashTimeLeft = 0f;
            if (_flashOverlayImg != null) _flashOverlayImg.gameObject.SetActive(false);
            ClearAuditUrCutin();
            ClearAuditInPlaceSkill();
            ClearAuditStarSurge();
            ClearAuditZenithFinisher();
            ResetShake();
        }

        public void ClearAuditUrCutin()
        {
            if (_auditCutinGo != null)
            {
                UnityEngine.Object.Destroy(_auditCutinGo);
                _auditCutinGo = null;
            }
        }

        public void ClearAuditInPlaceSkill()
        {
            if (_auditInPlaceGo != null)
            {
                UnityEngine.Object.Destroy(_auditInPlaceGo);
                _auditInPlaceGo = null;
            }
        }

        public void ClearAuditStarSurge()
        {
            if (_auditSurgeGo != null)
            {
                UnityEngine.Object.Destroy(_auditSurgeGo);
                _auditSurgeGo = null;
            }
        }

        public void ClearAuditZenithFinisher()
        {
            if (_auditZenithGo != null)
            {
                UnityEngine.Object.Destroy(_auditZenithGo);
                _auditZenithGo = null;
            }
        }

        public bool HasActiveNonPersistentFloats()
        {
            for (int i = 0; i < _floats.Count; i++)
                if (!_floats[i].PersistUntilDone) return true;
            return false;
        }

        // ════════════ 震屏 & 闪屏 ════════════

        public void ShakeLight() => Shake(5f, 0.12f);
        public void ShakeMedium() => Shake(11f, 0.22f);
        public void ShakeHeavy() => Shake(20f, 0.32f);

        public void Shake(float intensity750, float duration)
        {
            if (_shakeTimeLeft > 0f && _shakeDuration > 0f && _shakeIntensity750 * (_shakeTimeLeft / _shakeDuration) > intensity750)
                return;
            _shakeIntensity750 = intensity750;
            _shakeDuration = Mathf.Max(0.02f, duration);
            _shakeTimeLeft = _shakeDuration;
        }

        private void ResetShake()
        {
            _shakeTimeLeft = 0f;
            if (_shakeTarget != null) _shakeTarget.anchoredPosition = _shakeBasePos;
        }

        private void UpdateShake(float dt)
        {
            if (_shakeTimeLeft <= 0f || _shakeTarget == null) return;
            _shakeTimeLeft -= dt;
            if (_shakeTimeLeft <= 0f)
            {
                _shakeTimeLeft = 0f;
                _shakeTarget.anchoredPosition = _shakeBasePos;
                return;
            }
            float amp = _L.Px(_shakeIntensity750 * (_shakeTimeLeft / _shakeDuration));
            _shakeTarget.anchoredPosition = _shakeBasePos + new Vector2(
                UnityEngine.Random.Range(-amp, amp),
                UnityEngine.Random.Range(-amp, amp));
        }

        public void Flash(Color color, float duration, float alpha)
        {
            if (_flashOverlayImg == null) return;
            _flashColor = color;
            _flashMaxAlpha = Mathf.Clamp01(alpha);
            _flashDuration = Mathf.Max(0.04f, duration);
            _flashTimeLeft = _flashDuration;
            _flashOverlayImg.color = new Color(color.r, color.g, color.b, _flashMaxAlpha);
            _flashOverlayImg.gameObject.SetActive(true);
        }

        private void UpdateFlash(float dt)
        {
            if (_flashTimeLeft <= 0f || _flashOverlayImg == null) return;
            _flashTimeLeft -= dt;
            if (_flashTimeLeft <= 0f)
            {
                _flashOverlayImg.gameObject.SetActive(false);
                return;
            }
            float a = _flashMaxAlpha * (_flashTimeLeft / _flashDuration);
            _flashOverlayImg.color = new Color(_flashColor.r, _flashColor.g, _flashColor.b, a);
        }

        // ════════════ 粒子发射 ════════════

        public void Burst(
            float x750, float y750, Color color,
            int count = 10, float speed = 260f, float size = 13f, float life = 0.4f,
            float gravity = 280f, bool additive = true, float? angleRad = null, float spread = 6.283f, float drag = 0.94f)
        {
            if (_fxLayerRt == null) return;
            count = CombatPreferences.ScaleBurstCount(count);
            var sp = _moteSp != null ? _moteSp : MoteSprite();
            var addMat = additive ? BattleMaterials.Additive : null;
            float szPx = _L.Px(size);
            Vector2 startPos = _L.Pos(x750, y750);

            for (int i = 0; i < count; i++)
            {
                if (_particles.Count > 160) break;
                var img = RentFxImage("P", color, sp, addMat, preserveAspect: true);
                var rt = (RectTransform)img.transform;
                rt.anchoredPosition = startPos;
                rt.sizeDelta = new Vector2(szPx, szPx);

                float ang = angleRad.HasValue
                    ? angleRad.Value + UnityEngine.Random.Range(-spread * 0.5f, spread * 0.5f)
                    : UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = _L.Px(speed * UnityEngine.Random.Range(0.45f, 1.3f));
                // 注意：Pixi 中 ang 是 Y 向下角度，Unity anchoredPosition Y 向上，所以 vy 取反
                Vector2 vel = new Vector2(Mathf.Cos(ang) * spd, -Mathf.Sin(ang) * spd);
                float l = life * UnityEngine.Random.Range(0.75f, 1.2f);
                var item = RentParticleItem();
                item.Rt = rt;
                item.Img = img;
                item.Pos = startPos;
                item.Vel = vel;
                item.Gravity = _L.Px(gravity);
                item.Drag = drag;
                item.Life = l;
                item.MaxLife = l;
                item.BaseAlpha = 0.92f;
                item.Color = color;
                item.SpinDeg = 0f;
                _particles.Add(item);
            }
        }

        /// <summary>
        /// 五行/心珠专属手绘微粒爆发（PAD 智龙迷城级极度元素区分度）：
        /// 火=上升朱红火苗、冰(水)=旋舞六角冰晶雪花、木=飘摇翡翠竹叶、金=高速四芒雷电星、土=重重力花岗岩碎块、心=轻扬樱粉治愈花瓣！
        /// </summary>
        public void BurstElement(
            float x750, float y750, string element,
            int count = 10, float speed = 260f, float size = 18f, float life = 0.44f,
            float? angleRad = null, float spread = 6.283f, float drag = 0.94f)
        {
            if (_fxLayerRt == null) return;
            count = CombatPreferences.ScaleBurstCount(count);
            var phys = ElementalVfxCatalog.ParticlePhysicsOf(element);
            Sprite sp = null;
            if (!string.IsNullOrEmpty(element)) _elMoteSp.TryGetValue(element, out sp);
            if (sp == null) sp = AssetLoader.LoadSpriteSync(phys.MoteSpritePath) ?? (_moteSp ?? MoteSprite());
            bool useNativeColor = sp != null && sp != _moteSp;
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            Color spriteTint = useNativeColor ? Color.white : elCol;
            Material mat = phys.PreferAdditive ? BattleMaterials.Additive : null;

            float baseSzPx = _L.Px(size * phys.SizeMul);
            Vector2 startPos = _L.Pos(x750, y750);

            for (int i = 0; i < count; i++)
            {
                if (_particles.Count > 180) break;
                var img = RentFxImage("PEl", spriteTint, sp, mat, preserveAspect: true);
                var rt = (RectTransform)img.transform;
                rt.anchoredPosition = startPos;
                float szJitter = UnityEngine.Random.Range(0.76f, 1.24f);
                rt.sizeDelta = new Vector2(baseSzPx * szJitter, baseSzPx * szJitter);
                rt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 360f));

                float ang = angleRad.HasValue
                    ? angleRad.Value + UnityEngine.Random.Range(-spread * 0.5f, spread * 0.5f)
                    : UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float spd = _L.Px(speed * phys.SpeedMul * UnityEngine.Random.Range(0.45f, 1.32f));
                Vector2 vel = new Vector2(Mathf.Cos(ang) * spd, -Mathf.Sin(ang) * spd);
                float l = life * phys.LifeMul * UnityEngine.Random.Range(0.75f, 1.22f);
                float spinDir = (i % 2 == 0) ? 1f : -1f;
                var item = RentParticleItem();
                item.Rt = rt;
                item.Img = img;
                item.Pos = startPos;
                item.Vel = vel;
                item.Gravity = _L.Px(phys.Gravity750);
                item.Drag = drag;
                item.Life = l;
                item.MaxLife = l;
                item.BaseAlpha = 0.98f;
                item.Color = spriteTint;
                item.SpinDeg = phys.SpinDegPerSec * spinDir * UnityEngine.Random.Range(0.65f, 1.35f);
                _particles.Add(item);
            }
        }

        /// <summary>
        /// PAD 智龙迷城级五大战术形状专属棋盘视觉演出（横排贯扫 / 十字星斩 / 3×3 九宫棱镜贯通 / L字破封连束 / T字双臂狂斩）。
        /// </summary>
        public void PlayTacticalShapeFx(
            MatchShapeKind shape,
            string element,
            IReadOnlyList<Vector2> cellCenters750,
            Vector2 avgCenter750,
            IReadOnlyList<Vector2> targetUnsealPoints750 = null)
        {
            if (_fxLayerRt == null || shape == MatchShapeKind.Normal) return;
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            var beamSp = _tacticalBeamSp ?? AssetLoader.LoadSpriteSync(ElementalVfxCatalog.TacticalBeamSpritePath);
            var prismSp = _tacticalPrismSp ?? AssetLoader.LoadSpriteSync(ElementalVfxCatalog.TacticalVdpPrismSpritePath);

            float minX = avgCenter750.x, maxX = avgCenter750.x, minY = avgCenter750.y, maxY = avgCenter750.y;
            if (cellCenters750 != null && cellCenters750.Count > 0)
            {
                minX = maxX = cellCenters750[0].x;
                minY = maxY = cellCenters750[0].y;
                for (int i = 1; i < cellCenters750.Count; i++)
                {
                    var pt = cellCenters750[i];
                    if (pt.x < minX) minX = pt.x;
                    if (pt.x > maxX) maxX = pt.x;
                    if (pt.y < minY) minY = pt.y;
                    if (pt.y > maxY) maxY = pt.y;
                }
            }
            float spanW = Mathf.Max(140f, maxX - minX + 110f);
            float spanH = Mathf.Max(140f, maxY - minY + 110f);
            Vector2 boxCenter = new Vector2((minX + maxX) * 0.5f, (minY + maxY) * 0.5f);

            switch (shape)
            {
                case MatchShapeKind.RowFull:
                    SpawnTacticalBeam(beamSp, new Vector2(BattleLayoutMetrics.LogicW * 0.5f, avgCenter750.y), BattleLayoutMetrics.LogicW - 24f, 96f, 0f, elCol, 0.44f);
                    BurstElement(BattleLayoutMetrics.LogicW * 0.25f, avgCenter750.y, element, 8, 300f, 20f, 0.44f);
                    BurstElement(BattleLayoutMetrics.LogicW * 0.50f, avgCenter750.y, element, 10, 340f, 22f, 0.46f);
                    BurstElement(BattleLayoutMetrics.LogicW * 0.75f, avgCenter750.y, element, 8, 300f, 20f, 0.44f);
                    break;

                case MatchShapeKind.Cross5:
                    SpawnTacticalBeam(beamSp, boxCenter, spanW * 1.18f, 94f, 0f, elCol, 0.46f);
                    SpawnTacticalBeam(beamSp, boxCenter, spanH * 1.18f, 94f, 90f, elCol, 0.46f);
                    SpawnImpactRing(boxCenter.x, boxCenter.y, elCol, 1.65f);
                    BurstElement(boxCenter.x, boxCenter.y, element, 16, 360f, 22f, 0.48f);
                    break;

                case MatchShapeKind.VdpBox3x3:
                    if (prismSp != null)
                    {
                        float prismSz = Mathf.Max(spanW, spanH) * 1.08f;
                        SpawnTacticalPrism(prismSp, boxCenter, prismSz, elCol, 0.56f);
                    }
                    SpawnTacticalBeam(beamSp, boxCenter, spanW * 1.12f, 82f, 45f, elCol, 0.44f);
                    SpawnTacticalBeam(beamSp, boxCenter, spanW * 1.12f, 82f, -45f, elCol, 0.44f);
                    BurstElement(boxCenter.x, boxCenter.y, element, 20, 420f, 24f, 0.52f);
                    break;

                case MatchShapeKind.LShape:
                    SpawnTacticalBeam(beamSp, new Vector2(boxCenter.x, maxY), spanW * 1.06f, 76f, 0f, elCol, 0.40f);
                    SpawnTacticalBeam(beamSp, new Vector2(minX, boxCenter.y), spanH * 1.06f, 76f, 90f, elCol, 0.40f);
                    BurstElement(avgCenter750.x, avgCenter750.y, element, 14, 320f, 20f, 0.44f);
                    if (targetUnsealPoints750 != null)
                    {
                        for (int i = 0; i < targetUnsealPoints750.Count; i++)
                        {
                            Vector2 dst = targetUnsealPoints750[i];
                            Vector2 delta = dst - avgCenter750;
                            float dist = Mathf.Max(60f, delta.magnitude);
                            float deg = -Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                            SpawnTacticalBeam(beamSp, (avgCenter750 + dst) * 0.5f, dist + 42f, 62f, deg, UiTheme.Hex(0x7CF4FF), 0.36f);
                            BurstElement(dst.x, dst.y, "water", 8, 280f, 18f, 0.38f);
                        }
                    }
                    break;

                case MatchShapeKind.Tpa4:
                {
                    // PAD 双体破甲 4 连：双轨并行穿甲光刃沿 4 珠方向呼啸贯通！
                    bool horiz = spanW >= spanH;
                    float len = Mathf.Max(spanW, spanH) * 1.15f;
                    float ang = horiz ? 0f : 90f;
                    Vector2 perp = horiz ? new Vector2(0f, 18f) : new Vector2(18f, 0f);
                    SpawnTacticalBeam(beamSp, boxCenter - perp, len, 58f, ang, elCol, 0.40f);
                    SpawnTacticalBeam(beamSp, boxCenter + perp, len, 58f, ang, Color.Lerp(elCol, Color.white, 0.35f), 0.40f);
                    BurstElement(avgCenter750.x, avgCenter750.y, element, 14, 340f, 20f, 0.44f);
                    break;
                }
            }
        }

        private void SpawnTacticalBeam(Sprite beamSp, Vector2 center750, float length750, float thickness750, float angleDeg, Color tint, float dur)
        {
            if (_fxLayerRt == null) return;
            var addMat = BattleMaterials.Additive;
            var outer = RentFxImage("TacticalBeamOuter", new Color(tint.r, tint.g, tint.b, 0.94f), beamSp ?? UiKit.WhiteSprite, null, preserveAspect: false);
            var ort = (RectTransform)outer.transform;
            _L.SetCenter(ort, center750.x, center750.y, length750, thickness750);
            ort.localEulerAngles = new Vector3(0f, 0f, angleDeg);
            _tweens.PlayTacticalBeam(outer, _fxPool, dur);

            if (beamSp != null)
            {
                var core = RentFxImage("TacticalBeamCore", Color.Lerp(tint, Color.white, 0.55f), beamSp, addMat, preserveAspect: false);
                var crt = (RectTransform)core.transform;
                _L.SetCenter(crt, center750.x, center750.y, length750 * 0.96f, thickness750 * 0.62f);
                crt.localEulerAngles = new Vector3(0f, 0f, angleDeg);
                _tweens.PlayTacticalBeam(core, _fxPool, dur * 0.88f);
            }
        }

        private void SpawnTacticalPrism(Sprite prismSp, Vector2 center750, float size750, Color tint, float dur)
        {
            if (_fxLayerRt == null || prismSp == null) return;
            var img = RentFxImage("TacticalVdpPrism", Color.Lerp(tint, Color.white, 0.24f), prismSp, null, preserveAspect: true);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, center750.x, center750.y, size750, size750);
            _tweens.PlayFadeExpand(img, _fxPool, 0.56f, 1.32f, dur, 14f);

            if (BattleMaterials.Additive != null)
            {
                var glow = RentFxImage("TacticalVdpPrismGlow", new Color(tint.r, tint.g, tint.b, 0.72f), prismSp, BattleMaterials.Additive, preserveAspect: true);
                var grt = (RectTransform)glow.transform;
                _L.SetCenter(grt, center750.x, center750.y, size750 * 1.12f, size750 * 1.12f);
                _tweens.PlayFadeExpand(glow, _fxPool, 0.62f, 1.44f, dur * 0.92f, -12f);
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
                    if (p.Img != null) ReturnFxImage(p.Img);
                    else if (p.Rt != null) UnityEngine.Object.Destroy(p.Rt.gameObject);
                    RecycleParticleItem(p);
                    _particles.RemoveAt(i);
                    continue;
                }
                p.Vel *= Mathf.Pow(p.Drag, frames);
                p.Vel.y -= p.Gravity * dt; // 正重力向下
                p.Pos += p.Vel * dt;
                p.Rt.anchoredPosition = p.Pos;
                if (Mathf.Abs(p.SpinDeg) > 0.1f)
                {
                    p.Rt.Rotate(0f, 0f, p.SpinDeg * dt);
                }
                float u = Mathf.Clamp01(p.Life / p.MaxLife);
                var c = p.Color;
                c.a = p.BaseAlpha * u;
                p.Img.color = c;
                p.Rt.localScale = Vector3.one * (0.35f + 0.65f * u);
            }
        }

        private static Sprite MoteSprite()
        {
            return AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_mote.png")
                ?? AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/p_spark.png")
                ?? UiSprites.Circle(Color.white, Color.clear, 0f, 32);
        }

        // ════════════ 玩家五行属性刃弹道（1:1 对齐 fireElementBladeVolley） ════════════

        public IEnumerator FireElementBladeVolleyRoutine(
            float fromX750, float fromY750, float toX750, float toY750,
            string element, int lane = 0, string weight = "basic", bool crit = false)
        {
            if (_fxLayerRt == null) yield break;
            Color color = BattleLayoutMetrics.FxElementColor(element);
            var bladeSp = AssetLoader.LoadSpriteSync(AssetLoader.ElementBladePath(element))
                ?? AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(element));
            var impactSp = AssetLoader.LoadSpriteSync(AssetLoader.ElementImpactPath(element));
            var addMat = BattleMaterials.Additive;

            float wScale = weight == "skill" ? 1.14f : (weight == "heavy" ? 1.06f : 0.96f);
            float scale = wScale * (crit ? 1.08f : 1f);
            float flyDur = BattleLayoutMetrics.AnimProjectile * (crit ? 0.92f : 1f);
            float bladeW750 = 128f * scale * 1.38f;
            float bladeH750 = 76f * scale * 0.82f;

            // 法线微弧（lane 错开左右）
            float vx = toX750 - fromX750;
            float vy = toY750 - fromY750;
            float len = Mathf.Max(1f, Mathf.Sqrt(vx * vx + vy * vy));
            float nx = -vy / len;
            float ny = vx / len;
            float curve = 44f + (Mathf.Abs(lane) % 3) * 8f;
            float sign = lane % 2 == 0 ? 1f : -1f;
            float midX750 = (fromX750 + toX750) * 0.5f + nx * curve * sign;
            float midY750 = (fromY750 + toY750) * 0.5f + ny * curve * sign;

            SpawnMuzzle(fromX750, fromY750, color, weight == "skill" ? 1.25f : 1f);

            var glowImg = RentFxImage("BladeGlow", new Color(color.r, color.g, color.b, 0.72f), bladeSp, addMat, preserveAspect: false);
            var glowRt = (RectTransform)glowImg.transform;
            _L.SetCenter(glowRt, fromX750, fromY750, bladeW750 * 1.4f, bladeH750 * 1.22f);

            var coreImg = RentFxImage("BladeCore", Color.white, bladeSp, addMat, preserveAspect: false);
            var coreRt = (RectTransform)coreImg.transform;
            _L.SetCenter(coreRt, fromX750, fromY750, bladeW750, bladeH750);

            float elapsed = 0f;
            int frame = 0;
            float hitAngle = Mathf.Atan2(vy, vx);
            int trailN = weight == "skill" ? 4 : (weight == "heavy" || crit ? 3 : 2);

            while (elapsed < flyDur && coreRt != null)
            {
                elapsed += Time.deltaTime;
                float t = BattleEasings.BladeFlight(Mathf.Clamp01(elapsed / flyDur));
                float u = 1f - t;
                float x = u * u * fromX750 + 2f * u * t * midX750 + t * t * toX750;
                float y = u * u * fromY750 + 2f * u * t * midY750 + t * t * toY750;
                float dx = 2f * u * (midX750 - fromX750) + 2f * t * (toX750 - midX750);
                float dy = 2f * u * (midY750 - fromY750) + 2f * t * (toY750 - midY750);
                hitAngle = Mathf.Atan2(dy, dx);
                float degUnity = -hitAngle * Mathf.Rad2Deg;

                float stretch = t < 0.66f ? 1f : 1f + ((t - 0.66f) / 0.34f) * 0.32f;
                float curW = _L.Px(bladeW750 * stretch);
                float curH = _L.Px(bladeH750 * (1f - (stretch - 1f) * 0.4f));

                Vector2 pos = _L.Pos(x, y);
                coreRt.anchoredPosition = pos;
                coreRt.localEulerAngles = new Vector3(0, 0, degUnity);
                coreRt.sizeDelta = new Vector2(curW, curH);

                glowRt.anchoredPosition = pos;
                glowRt.localEulerAngles = new Vector3(0, 0, degUnity);
                glowRt.sizeDelta = new Vector2(curW * 1.4f, curH * 1.22f);

                if (++frame % 2 == 0)
                {
                    Burst(x, y, color, count: trailN, speed: 32f, size: weight == "skill" ? 13f : 10f,
                        life: 0.14f, gravity: 0f, additive: true, angleRad: hitAngle + Mathf.PI, spread: 0.45f, drag: 0.88f);
                    SpawnBladeGhost(bladeSp, pos, degUnity, curW * 1.12f, curH * 0.78f, color, 0.36f, 0.15f);
                }
                yield return null;
            }

            ReturnFxImage(glowImg);
            ReturnFxImage(coreImg);

            float wMul = (weight == "skill" ? 1.38f : weight == "heavy" ? 1.22f : 1f) * (crit ? 1.12f : 1f);
            SpawnElementImpact(toX750, toY750, color, impactSp, hitAngle, wMul, crit);
            if (crit) yield return new WaitForSeconds(2f / 60f); // 暴击 2 帧停顿
        }

        private void SpawnElementImpact(float x750, float y750, Color color, Sprite impactSp, float incomingAngle, float wMul, bool crit)
        {
            Burst(x750, y750, color, count: crit ? 13 : 9, speed: 280f, size: 12f, life: 0.28f,
                gravity: 90f, additive: true, angleRad: incomingAngle, spread: 1.35f, drag: 0.90f);
            SpawnImpactFlash(x750, y750, wMul);
            SpawnImpactRing(x750, y750, color, wMul);
            if (crit) SpawnCritStar(x750, y750, incomingAngle);

            if (impactSp == null) return;
            var addMat = BattleMaterials.Additive;
            float deg = -incomingAngle * Mathf.Rad2Deg;
            float baseSz = 160f * wMul;

            var halo = RentFxImage("ImpHalo", new Color(color.r, color.g, color.b, 0.7f), impactSp, addMat, preserveAspect: false);
            var hrt = (RectTransform)halo.transform;
            _L.SetCenter(hrt, x750, y750, baseSz * 1.35f, baseSz * 1.35f);
            hrt.localEulerAngles = new Vector3(0, 0, deg);
            _tweens.PlayFadeExpand(halo, _fxPool, 1f, 1.15f, BattleLayoutMetrics.AnimBladeImpact);

            var core = RentFxImage("ImpCore", color, impactSp, addMat, preserveAspect: false);
            var crt = (RectTransform)core.transform;
            _L.SetCenter(crt, x750, y750, baseSz, baseSz);
            crt.localEulerAngles = new Vector3(0, 0, deg);
            _tweens.PlayFadeExpand(core, _fxPool, 1f, 1.18f, BattleLayoutMetrics.AnimBladeImpact);
        }

        // ════════════ 敌人敌对能量矛弹道（1:1 对齐 fireEnemyBolt） ════════════

        public IEnumerator FireEnemyBoltRoutine(float fromX750, float fromY750, float toX750, float toY750, bool heavy, float flyDur)
        {
            if (_fxLayerRt == null) yield break;
            Color color = BattleLayoutMetrics.FxEnemyHostile;
            var boltSp = AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/fx_enemy_bolt.png") ?? MoteSprite();
            var impSp = AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/fx_enemy_impact.png");
            var addMat = BattleMaterials.Additive;

            float vx = toX750 - fromX750;
            float vy = toY750 - fromY750;
            float len = Mathf.Max(1f, Mathf.Sqrt(vx * vx + vy * vy));
            float side = (heavy ? 1f : -1f) * 22f;
            float midX750 = (fromX750 + toX750) * 0.5f + (-vy / len) * side;
            float midY750 = (fromY750 + toY750) * 0.5f + (vx / len) * side;

            float scale = heavy ? 1.32f : 1.12f;
            float boltW750 = 112f * scale;
            float boltH750 = 176f * scale;

            SpawnMuzzle(fromX750, fromY750, color, heavy ? 1.25f : 1f);

            var glow = RentFxImage("EnemyBoltGlow", new Color(color.r, color.g, color.b, 0.78f), boltSp, addMat, preserveAspect: false);
            var grt = (RectTransform)glow.transform;
            _L.SetCenter(grt, fromX750, fromY750, boltW750 * 1.48f, boltH750 * 1.28f);

            var bolt = RentFxImage("EnemyBolt", Color.white, boltSp, addMat, preserveAspect: false);
            var brt = (RectTransform)bolt.transform;
            _L.SetCenter(brt, fromX750, fromY750, boltW750, boltH750);

            float elapsed = 0f;
            int frame = 0;
            float hitAngle = Mathf.Atan2(vy, vx);
            while (elapsed < flyDur && brt != null)
            {
                elapsed += Time.deltaTime;
                float t = BattleEasings.BladeFlight(Mathf.Clamp01(elapsed / flyDur));
                float u = 1f - t;
                float x = u * u * fromX750 + 2f * u * t * midX750 + t * t * toX750;
                float y = u * u * fromY750 + 2f * u * t * midY750 + t * t * toY750;
                float dx = 2f * u * (midX750 - fromX750) + 2f * t * (toX750 - midX750);
                float dy = 2f * u * (midY750 - fromY750) + 2f * t * (toY750 - midY750);
                hitAngle = Mathf.Atan2(dy, dx);
                float degUnity = -(hitAngle - Mathf.PI * 0.5f) * Mathf.Rad2Deg;

                float stretch = t < 0.66f ? 1f : 1f + ((t - 0.66f) / 0.34f) * 0.28f;
                float curW = _L.Px(boltW750 * (1f - (stretch - 1f) * 0.25f));
                float curH = _L.Px(boltH750 * stretch);

                Vector2 pos = _L.Pos(x, y);
                brt.anchoredPosition = pos;
                brt.localEulerAngles = new Vector3(0, 0, degUnity);
                brt.sizeDelta = new Vector2(curW, curH);

                grt.anchoredPosition = pos;
                grt.localEulerAngles = new Vector3(0, 0, degUnity);
                grt.sizeDelta = new Vector2(curW * 1.48f, curH * 1.28f);

                if (++frame % 2 == 0)
                {
                    Burst(x, y, color, count: heavy ? 3 : 2, speed: 36f, size: heavy ? 18f : 14f,
                        life: 0.16f, gravity: 0f, additive: true, angleRad: hitAngle + Mathf.PI, spread: 0.4f, drag: 0.86f);
                }
                if (frame % 3 == 0)
                {
                    SpawnBladeGhost(boltSp, pos, degUnity, curW * 1.1f, curH * 0.9f, color, 0.36f, 0.16f);
                }
                yield return null;
            }

            ReturnFxImage(glow);
            ReturnFxImage(bolt);

            float wMul = heavy ? 1.25f : 1f;
            Burst(toX750, toY750, color, heavy ? 12 : 8, 260f, 13f, 0.3f, 70f, true, hitAngle, 1.2f, 0.90f);
            SpawnImpactFlash(toX750, toY750, wMul);
            SpawnImpactRing(toX750, toY750, color, wMul);
            if (impSp != null)
            {
                var imp = RentFxImage("EnemyImp", Color.white, impSp, addMat, preserveAspect: false);
                var irt = (RectTransform)imp.transform;
                _L.SetCenter(irt, toX750, toY750, 170f * wMul, 170f * wMul);
                irt.localEulerAngles = new Vector3(0, 0, -(hitAngle - Mathf.PI * 0.5f) * Mathf.Rad2Deg);
                _tweens.PlayFadeExpand(imp, _fxPool, 1.05f, 1.55f, 0.28f);
            }
        }

        // ════════════ 辅助特效：枪口闪 / 冲击环 / 治疗光环 / 受击粒子 / 怪物施法 / 封珠光束 / 技能横幅 ════════════

        private void SpawnMuzzle(float x750, float y750, Color color, float mul)
        {
            var flareSp = _flareSp ?? MoteSprite();
            var core = RentFxImage("Muzzle", new Color(color.r, color.g, color.b, 0.95f), flareSp, BattleMaterials.Additive, preserveAspect: false);
            var crt = (RectTransform)core.transform;
            _L.SetCenter(crt, x750, y750, 28f * mul, 28f * mul);
            _tweens.PlayFadeExpand(core, _fxPool, 1f, 1.7f, 0.12f);
            SpawnImpactRing(x750, y750, color, mul * 0.55f);
            Burst(x750, y750, color, count: mul > 1.1f ? 6 : 4, speed: 90f, size: 10f, life: 0.16f, gravity: 0f, additive: true, drag: 0.84f);
        }

        private void SpawnImpactFlash(float x750, float y750, float wMul)
        {
            var sp = _flareSp ?? MoteSprite();
            var img = RentFxImage("ImpFlash", new Color(1, 1, 1, 0.95f), sp, BattleMaterials.Additive, preserveAspect: false);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, x750, y750, 42f * wMul, 42f * wMul);
            _tweens.PlayFadeExpand(img, _fxPool, 1f, 1.8f, 0.09f);
        }

        public void SpawnImpactRing(float x750, float y750, Color color, float wMul)
        {
            var img = RentFxImage("ImpRing", new Color(color.r, color.g, color.b, 0.72f), BattleMaterials.ThinRingSprite(), BattleMaterials.Additive, preserveAspect: false);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, x750, y750, 24f * wMul, 24f * wMul);
            _tweens.PlayImpactRing(img, _fxPool, 1f, 4.4f, 0.18f);
        }

        private void SpawnCritStar(float x750, float y750, float angle)
        {
            var sp = _starFlareSp ?? MoteSprite();
            var img = RentFxImage("CritStar", UiTheme.Hex(0xFFF2C8, 0.95f), sp, BattleMaterials.Additive, preserveAspect: false);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, x750, y750, 72f, 40f);
            rt.localEulerAngles = new Vector3(0, 0, -angle * Mathf.Rad2Deg);
            _tweens.PlayFadeExpand(img, _fxPool, 1f, 1.55f, 0.16f);
        }

        private void SpawnBladeGhost(Sprite sp, Vector2 pos, float degUnity, float wPx, float hPx, Color col, float alpha, float dur)
        {
            var img = RentFxImage("Ghost", new Color(col.r, col.g, col.b, alpha), sp, BattleMaterials.Additive, preserveAspect: false);
            var rt = (RectTransform)img.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(wPx, hPx);
            rt.localEulerAngles = new Vector3(0, 0, degUnity);
            _tweens.PlayFadeExpand(img, _fxPool, 1f, 1.15f, dur);
        }

        public void SpawnAuraRing(float x750, float y750, Color color)
        {
            SpawnImpactRing(x750, y750, color, 1.7f);
            Burst(x750, y750, color, count: 10, speed: 220f, size: 12f, life: 0.45f, gravity: -160f, additive: true);
        }

        public void SpawnHeroHitImpact(float x750, float y750, string element, bool heavy)
        {
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            Color impCol = heavy ? UiTheme.Hex(0xFF1744) : BattleLayoutMetrics.FxEnemyHostile;
            Burst(x750, y750, elCol, heavy ? 12 : 8, heavy ? 320f : 240f, heavy ? 14f : 11f, 0.36f, 200f, true);
            Burst(x750, y750, impCol, heavy ? 8 : 5, 200f, heavy ? 12f : 9f, 0.30f, 180f, true);
        }

        public void SpawnHeroShieldImpact(float x750, float y750)
        {
            Burst(x750, y750, UiTheme.Hex(0x8FD4FF), 12, 230f, 12f, 0.34f, 120f, true);
            SpawnImpactRing(x750, y750, UiTheme.Hex(0xB3E5FC), 1.45f);
        }

        /// <summary>
        /// 血条专属翠玉加血特效：沿血条增长段向上升腾 4× 精雕翡翠「+」圣光十字与柔绿光点，
        /// 让玩家第一眼直接看见血条上的生命值在真实上涨（绝不在宠物区散乱堆莲花）。
        /// </summary>
        public void SpawnHpBarHealBurst(float xStart750, float xEnd750, float barCenterY750, int healedAmount, bool isHero = true)
        {
            if (_fxLayerRt == null) return;
            float lo = Mathf.Min(xStart750, xEnd750);
            float hi = Mathf.Max(xStart750, xEnd750);
            float midX = (lo + hi) * 0.5f;
            float span = Mathf.Max(76f, hi - lo);

            var plusSp = _healPlusSp ?? AssetLoader.LoadSpriteSync("images/fx/status/fx_status_heal_plus.png");
            int count = isHero ? 10 : 7;
            for (int i = 0; i < count; i++)
            {
                float frac = count > 1 ? (float)i / (count - 1) : 0.5f;
                float px = Mathf.Clamp(
                    Mathf.Lerp(midX - span * 0.52f, midX + span * 0.52f, frac) + UnityEngine.Random.Range(-14f, 14f),
                    36f, BattleLayoutMetrics.LogicW - 36f);
                float py = barCenterY750 + UnityEngine.Random.Range(-8f, 10f);
                float sz = UnityEngine.Random.Range(isHero ? 20f : 17f, isHero ? 34f : 28f);
                float rise = UnityEngine.Random.Range(46f, 88f);
                float delay = i * 0.032f;
                float dur = UnityEngine.Random.Range(0.56f, 0.78f);
                _host.StartCoroutine(RiseHealPlusRoutine(plusSp, px, py, sz, rise, delay, dur));
            }

            // 沿血条散射柔和翠绿星尘向上飘浮
            Burst(midX, barCenterY750, UiTheme.Hex(0x6EFFB0), isHero ? 14 : 9, 170f, 11f, 0.55f, gravity: -240f, additive: true);
            Burst(hi, barCenterY750, UiTheme.Hex(0xC8FFE0), isHero ? 8 : 5, 140f, 9f, 0.45f, gravity: -200f, additive: true);

            if (healedAmount > 0)
            {
                if (isHero)
                {
                    float numX = Mathf.Clamp(hi - 12f, 150f, BattleLayoutMetrics.LogicW - 150f);
                    SpawnHeroHealFloat(healedAmount, numX, _L.HeroBarY - 62f);
                }
                else
                {
                    SpawnFloat($"+{healedAmount}", midX, barCenterY750 + 30f, UiTheme.Hex(0x7CFFAD), 1.06f);
                }
            }
        }

        private IEnumerator RiseHealPlusRoutine(Sprite plusSp, float startX750, float startY750, float size750, float rise750, float delay, float dur)
        {
            if (delay > 0.001f) yield return new WaitForSeconds(delay);
            if (_fxLayerRt == null) yield break;

            var spUse = plusSp != null ? plusSp : UiSprites.Circle(UiTheme.Hex(0x6EFFB0), Color.white, 1.5f, 32);
            var img = RentFxImage("HealPlusMote", Color.white, spUse, null, preserveAspect: true);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, startX750, startY750, size750, size750);

            float swayAmp = UnityEngine.Random.Range(6f, 14f) * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float easeY = 1f - (1f - u) * (1f - u);
                float x = startX750 + Mathf.Sin(u * Mathf.PI * 1.6f) * swayAmp;
                float y = startY750 - easeY * rise750;
                rt.anchoredPosition = _L.Pos(x, y);
                float sc = u < 0.22f
                    ? Mathf.Lerp(0.35f, 1.16f, BattleEasings.OutBack(u / 0.22f))
                    : Mathf.Lerp(1.16f, 0.72f, (u - 0.22f) / 0.78f);
                rt.localScale = Vector3.one * sc;
                float a = u < 0.14f ? (u / 0.14f) : (u > 0.62f ? 1f - (u - 0.62f) / 0.38f : 1f);
                img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                yield return null;
            }
            ReturnFxImage(img);
        }

        public IEnumerator PlayEnemySkillCastRoutine(float x750, float y750, string name, Color color)
        {
            // 脚下法阵（fx_summon_circle.png）
            var cirSp = AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/fx_summon_circle.png") ?? BattleMaterials.ThinRingSprite();
            var cir = RentFxImage("EnemyCastCircle", new Color(color.r, color.g, color.b, 0.75f), cirSp, BattleMaterials.Additive, preserveAspect: false);
            var crt = (RectTransform)cir.transform;
            _L.SetCenter(crt, x750, y750 + 70f, 210f, 210f);
            _tweens.PlayFadeExpand(cir, _fxPool, 0.45f, 1.05f, 0.50f, rotateDeg: 40f);

            SpawnMuzzle(x750, y750, color, 1.25f);
            Burst(x750, y750, color, 10, 160f, 12f, 0.36f, -80f, true);

            // 深紫描金技能名匾
            string label = string.IsNullOrEmpty(name) ? "技能" : name;
            var plate = UiKit.CreateRoundedPanel("EnemySkillPlaque", _floatLayerRt,
                UiTheme.Hex(0x1C1224, 0.92f), color, 14, 3f, false, false);
            var prt = (RectTransform)plate.transform;
            var txt = UiKit.CreateText("T", prt, label, _L.FontPx(28.8f), UiTheme.Hex(0xF6EFE4), TextAnchor.MiddleCenter, bold: true);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(txt, UiTheme.Hex(0x1A1020), 1.8f);
            float w750 = Mathf.Clamp(txt.preferredWidth / _L.Scale + 44f, 120f, BattleLayoutMetrics.LogicW - 48f);
            _L.SetCenter(prt, x750, y750 - 88f, w750, 52f);
            UiKit.Stretch((RectTransform)txt.transform);

            var cg = prt.gameObject.AddComponent<CanvasGroup>();
            float t = 0f;
            while (t < 0.12f && prt != null)
            {
                t += Time.deltaTime;
                float u = t / 0.12f;
                cg.alpha = u;
                prt.localScale = Vector3.one * Mathf.LerpUnclamped(0.82f, 1f, BattleEasings.OutBack(u));
                yield return null;
            }
            yield return new WaitForSeconds(0.22f);
            Vector2 startP = prt != null ? prt.anchoredPosition : Vector2.zero;
            t = 0f;
            while (t < 0.16f && prt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.InQuad(t / 0.16f);
                cg.alpha = 1f - u;
                prt.anchoredPosition = startP + new Vector2(0f, _L.Px(18f * u));
                yield return null;
            }
            if (prt != null) UnityEngine.Object.Destroy(prt.gameObject);
        }

        public void PlayEnemySealBeams(float fromX750, float fromY750, IReadOnlyList<Vector2> targets750)
        {
            if (_fxLayerRt == null || targets750 == null) return;
            Color beamCol = UiTheme.Hex(0xE8C36A, 0.88f);
            Vector2 fromP = _L.Pos(fromX750, fromY750);
            for (int i = 0; i < targets750.Count; i++)
            {
                Vector2 to750 = targets750[i];
                Vector2 toP = _L.Pos(to750.x, to750.y);
                Vector2 delta = toP - fromP;
                float dist = delta.magnitude;
                float angDeg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                var line = RentFxImage("SealBeam", beamCol, UiKit.WhiteSprite, BattleMaterials.Additive, preserveAspect: false);
                var lrt = (RectTransform)line.transform;
                lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 1f);
                lrt.pivot = new Vector2(0f, 0.5f);
                lrt.anchoredPosition = fromP;
                lrt.sizeDelta = new Vector2(dist, _L.Px(3.6f));
                lrt.localEulerAngles = new Vector3(0, 0, angDeg);
                _tweens.PlayFadeExpand(line, _fxPool, 1f, 1f, 0.28f);

                Burst(to750.x, to750.y, beamCol, 5, 90f, 11f, 0.22f, 0f, true);
            }
        }

        private sealed class CinemaCutinRig
        {
            public RectTransform RootRt;
            public CanvasGroup Cg;
            public Image CurtainImg;
            public Image ImpactFlashImg;
            public RectTransform BandRt;
            public RectTransform SpeedLinesRt;
            public Image SpeedLinesImg;
            public RectTransform SlashFlashRt;
            public Image SlashFlashImg;
            public RectTransform TalismanRt;
            public RectTransform EmblemRt;
            public RectTransform GhostPortraitRt;
            public RectTransform PortraitRt;
            public RectTransform TextGroupRt;
            public RectTransform SealRt;
            public RectTransform TitleGlintRt;
            public Image TitleGlintImg;
            public Vector2 GhostPortraitTarget;
            public Vector2 PortraitTarget;
            public Vector2 TextTarget;
            public bool IsDiagonalRift;
            public readonly List<(RectTransform rt, float speedPx, float startX, float endX, float slopeY)> SpeedMotes
                = new List<(RectTransform, float, float, float, float)>();
        }

        /// <summary>
        /// 业界顶级常规/高频功能技演出（对标《智龙迷城 PAD》×《蔚蓝档案》×《明日方舟》）：
        /// 彻底取消阻断战局的水平横幅条！以 0ms 停顿并行触发：
        /// 1. 卡槽原地跃起爆发的垂直元素光柱 + 属性星爆环；
        /// 2. 紧贴卡槽上方的无框毛笔书法技名 + 实战战术结果短签（如「水珠 +6」「破无伤 2回」「+1,840 生命」），
        ///    视线全程留在棋盘与战场，真正做到零打断、零遮挡、高信息密度！
        /// </summary>
        public void PlayInPlaceSkillCallout(
            Vector2 slotPos750,
            string skillName,
            string tacticalTag,
            Color elColor,
            string element = null,
            float animSpeed = 1f)
        {
            if (_floatLayerRt == null || _host == null) return;
            _host.StartCoroutine(PlayInPlaceSkillCalloutRoutine(slotPos750, skillName, tacticalTag, elColor, element, animSpeed));
        }

        public IEnumerator ShowSkillBannerRoutine(
            string skillName,
            Color color,
            string petName = null,
            string portraitPath = null,
            string element = null,
            float animSpeed = 1f)
        {
            // 兼容旧调用签名：直接走零横幅无框原位战术飞印，绝不再弹阻断式水平横幅！
            Vector2 fallbackSlot = new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.PetBarY);
            PlayInPlaceSkillCallout(fallbackSlot, skillName, !string.IsNullOrEmpty(petName) ? $"{petName} · 发动" : "灵技发动", color, element, animSpeed);
            yield break;
        }

        private RectTransform BuildInPlaceSkillCalloutNode(
            Vector2 slotPos750,
            string skillName,
            string tacticalTag,
            Color elColor,
            string element,
            out CanvasGroup cg,
            out RectTransform calloutRt,
            out Image pillarImg,
            out Vector2 calloutTarget)
        {
            var rootRt = UiKit.CreateRect("InPlaceSkillCalloutRoot", _floatLayerRt);
            UiKit.Stretch(rootRt);
            cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // 1. 从被点灵宠卡槽垂直冲出的高光元素灵柱（空间原位锚定，无横幅、无暗幕！）
            pillarImg = UiKit.CreateImage("SlotEnergySpire", rootRt, new Color(elColor.r, elColor.g, elColor.b, 0.72f));
            pillarImg.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) pillarImg.material = BattleMaterials.Additive;
            _L.SetCenter((RectTransform)pillarImg.transform, slotPos750.x, slotPos750.y - 54f, 118f, 210f);

            // 2. 卡槽上方无框毛笔技名 + 实战战术短签（清出英雄血条与上方 Buff 栏净空，绝不与「十字铁壁」等状态条重叠！）
            float anchorX = Mathf.Clamp(slotPos750.x, 198f, BattleLayoutMetrics.LogicW - 198f);
            float anchorY = Mathf.Min(_L.HeroBarY - 102f, slotPos750.y - 158f);
            calloutRt = UiKit.CreateRect("InPlaceTextGroup", rootRt);
            _L.SetCenter(calloutRt, anchorX, anchorY, 372f, 112f);
            calloutTarget = calloutRt.anchoredPosition;

            // 仅衬于文字背后的柔和属性微晕（绝非黑方框或水平横幅带！）
            var textBloom = UiKit.CreateImage("CalloutBloom", calloutRt, new Color(elColor.r, elColor.g, elColor.b, 0.42f));
            textBloom.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) textBloom.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)textBloom.transform, 0f, _L.Px(10f), _L.Px(330f), _L.Px(78f));

            string safeSkill = string.IsNullOrEmpty(skillName) ? "灵技发动" : skillName;
            var nameTxt = UiKit.CreateText("InPlaceSkillName", calloutRt, safeSkill, _L.FontPx(38f),
                UiTheme.Hex(0xFFFDF0), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            nameTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTop((RectTransform)nameTxt.transform, _L.Px(4f), _L.Px(364f), _L.Px(52f));
            UiKit.AddOutline(nameTxt, UiTheme.Hex(0x0B1520), 3.4f);
            UiKit.AddShadow(nameTxt, new Color(0f, 0f, 0f, 0.78f), 0f, -3.2f);
            float prefNameW = nameTxt.preferredWidth;
            float maxNameW = _L.Px(356f);
            if (prefNameW > maxNameW && prefNameW > 1f)
            {
                nameTxt.rectTransform.localScale = Vector3.one * Mathf.Clamp(maxNameW / prefNameW, 0.74f, 1f);
            }

            if (!string.IsNullOrEmpty(tacticalTag))
            {
                Color pillFill = new Color(0.05f, 0.11f, 0.17f, 0.86f);
                Color pillRim = Color.Lerp(elColor, UiTheme.Hex(0xFFE9A0), 0.35f);
                var tagPill = UiKit.CreatePill("TacticalOutcomePill", calloutRt, pillFill, pillRim, 1.8f);
                var tagTxt = UiKit.CreateText("TacticalOutcomeTxt", tagPill.transform, tacticalTag, _L.FontPx(22f),
                    Color.Lerp(UiTheme.Hex(0xFFF7DC), elColor, 0.18f), TextAnchor.MiddleCenter, bold: true);
                tagTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.AddOutline(tagTxt, UiTheme.Hex(0x071018), 1.8f);

                bool hasOrb = !string.IsNullOrEmpty(element);
                float pillW = Mathf.Clamp(tagTxt.preferredWidth + _L.Px(hasOrb ? 56f : 32f), _L.Px(148f), _L.Px(348f));
                var prt = UiKit.AnchorBottom((RectTransform)tagPill.transform, _L.Px(8f), pillW, _L.Px(38f));
                if (hasOrb)
                {
                    var orb = UiKit.CreateSpriteImage("TagOrb", prt, AssetLoader.OrbImagePath(element), preserveAspect: true);
                    UiKit.AnchorCenter((RectTransform)orb.transform, -pillW * 0.5f + _L.Px(22f), 0f, _L.Px(24f), _L.Px(24f));
                    UiKit.AnchorCenter((RectTransform)tagTxt.transform, _L.Px(12f), 0f, pillW - _L.Px(40f), _L.Px(32f));
                }
                else
                {
                    UiKit.Stretch((RectTransform)tagTxt.transform, _L.Px(12f), 1f, _L.Px(12f), 1f);
                }
            }
            return rootRt;
        }

        private IEnumerator PlayInPlaceSkillCalloutRoutine(
            Vector2 slotPos750,
            string skillName,
            string tacticalTag,
            Color elColor,
            string element,
            float animSpeed)
        {
            float speed = Mathf.Max(0.5f, animSpeed);
            var rootRt = BuildInPlaceSkillCalloutNode(slotPos750, skillName, tacticalTag, elColor, element,
                out var cg, out var calloutRt, out var pillarImg, out var calloutTarget);
            if (rootRt == null) yield break;

            if (!string.IsNullOrEmpty(element))
            {
                BurstElement(slotPos750.x, slotPos750.y - 24f, element, 10, 260f, 16f, 0.34f);
            }
            else
            {
                Burst(slotPos750.x, slotPos750.y - 24f, elColor, 10, 240f, 14f, 0.34f, gravity: -40f, additive: true);
            }

            float inDur = 0.13f / speed;
            float holdDur = 0.56f / speed;
            float outDur = 0.20f / speed;
            Vector2 startPos = calloutTarget + new Vector2(0f, -_L.Px(24f));

            float t = 0f;
            while (t < inDur && rootRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / inDur);
                float back = BattleEasings.OutBack(u);
                cg.alpha = Mathf.Clamp01(u * 1.8f);
                calloutRt.anchoredPosition = Vector2.LerpUnclamped(startPos, calloutTarget, back);
                calloutRt.localScale = Vector3.one * Mathf.LerpUnclamped(0.76f, 1.0f, back);
                if (pillarImg != null)
                {
                    var pc = pillarImg.color;
                    pc.a = 0.78f * (1f - u * 0.35f);
                    pillarImg.color = pc;
                    pillarImg.rectTransform.localScale = new Vector3(Mathf.Lerp(0.65f, 1.15f, u), Mathf.Lerp(0.45f, 1.25f, u), 1f);
                }
                yield return null;
            }

            t = 0f;
            while (t < holdDur && rootRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / holdDur);
                calloutRt.anchoredPosition = calloutTarget + new Vector2(0f, _L.Px(14f * u));
                if (pillarImg != null)
                {
                    var pc = pillarImg.color;
                    pc.a = Mathf.Clamp01(0.50f * (1f - u * 1.8f));
                    pillarImg.color = pc;
                }
                yield return null;
            }

            t = 0f;
            Vector2 exitStart = calloutRt != null ? calloutRt.anchoredPosition : calloutTarget;
            while (t < outDur && rootRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.InQuad(Mathf.Clamp01(t / outDur));
                cg.alpha = 1f - u;
                calloutRt.anchoredPosition = exitStart + new Vector2(0f, _L.Px(18f * u));
                yield return null;
            }
            if (rootRt != null) UnityEngine.Object.Destroy(rootRt.gameObject);
        }

        /// <summary>供 Unity GPU 双分辨率巡检抓取「非 UR 零横幅原位施法」定格帧（对比旧版阻断式横幅）。</summary>
        public GameObject ShowAuditInPlaceSkillPreview(
            Vector2 slotPos750,
            string skillName,
            string tacticalTag,
            Color elColor,
            string element = null,
            Vector2? boardFocus750 = null)
        {
            ClearAuditInPlaceSkill();
            if (_floatLayerRt == null) return null;
            var rootRt = BuildInPlaceSkillCalloutNode(slotPos750, skillName, tacticalTag, elColor, element,
                out var cg, out var calloutRt, out var pillarImg, out var calloutTarget);
            if (rootRt == null) return null;
            cg.alpha = 1f;
            calloutRt.anchoredPosition = calloutTarget;
            calloutRt.localScale = Vector3.one;
            if (pillarImg != null)
            {
                var pc = pillarImg.color;
                pc.a = 0.68f;
                pillarImg.color = pc;
            }
            // 可选绘制一条从卡槽直连棋盘中心的元素能量光弧，直观展示「卡槽→棋盘」空间直连！
            if (boardFocus750.HasValue)
            {
                Vector2 fromP = _L.Pos(slotPos750.x, slotPos750.y + 18f);
                Vector2 toP = _L.Pos(boardFocus750.Value.x, boardFocus750.Value.y);
                Vector2 delta = toP - fromP;
                float dist = delta.magnitude;
                float ang = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                var arcGlow = UiKit.CreateImage("DiegeticBoardArcGlow", rootRt, new Color(elColor.r, elColor.g, elColor.b, 0.56f));
                arcGlow.sprite = UiSprites.SoftRadialAura();
                if (BattleMaterials.Additive != null) arcGlow.material = BattleMaterials.Additive;
                var agrt = (RectTransform)arcGlow.transform;
                agrt.anchorMin = agrt.anchorMax = new Vector2(0f, 1f);
                agrt.pivot = new Vector2(0f, 0.5f);
                agrt.anchoredPosition = fromP;
                agrt.sizeDelta = new Vector2(dist, _L.Px(34f));
                agrt.localEulerAngles = new Vector3(0f, 0f, ang);

                var ripple = UiKit.CreateImage("DiegeticBoardRipple", rootRt, new Color(elColor.r, elColor.g, elColor.b, 0.62f));
                var elSp = !string.IsNullOrEmpty(element) ? AssetLoader.LoadSpriteSync(ElementalVfxCatalog.ShowcaseBackdropSpritePath(element)) : null;
                ripple.sprite = elSp != null ? elSp : UiSprites.SoftRadialAura();
                ripple.preserveAspect = true;
                if (BattleMaterials.Additive != null) ripple.material = BattleMaterials.Additive;
                _L.SetCenter((RectTransform)ripple.transform, boardFocus750.Value.x, boardFocus750.Value.y, 210f, 210f);
            }
            _auditInPlaceGo = rootRt.gameObject;
            return _auditInPlaceGo;
        }

        /// <summary>
        /// 2026 业界最顶级 4 拍电影级 UR 灵宠斜切破界奥义特写（对标《P5》×《阴阳师》×《重返未来：1999》×《怪物弹珠 SS》）：
        /// 彻底废除水平横幅条！
        /// - Beat 1 (0.00-0.07s)：2 帧高反差黑金/白闪 Impact Frame + 舞台镜头推近 1.075×；
        /// - Beat 2 (0.07-0.21s)：全幅锯齿斜切星空金雷裂隙撕开战场 + 520px 视差巨型属性剪影 + 420px 巨幅英雄破框近景特写；
        /// - Beat 3 (0.21-0.50s)：精雕朱红篆印「奥义」砸印 + 50px 书法大字流金扫光 + 战吼台词与战术短签 + 持续慢推运镜；
        /// - Beat 4 (0.50-0.68s)：无空档交接——退场斜切斩散与镜头回弹并行于技能打击起播，做到「特写收尾 = 打击引爆」！
        /// - 防疲劳：同场非 Boss 波次重复释放自动切换 0.24s 疾风斜切瞬闪（quickRepeat）。
        /// </summary>
        public IEnumerator PlayUrSkillCutinRoutine(
            string petName,
            string skillName,
            string portraitPath,
            Color elColor,
            float animSpeed = 1f,
            string element = null,
            string battleCry = null,
            string tacticalTag = null,
            bool quickRepeat = false,
            Action<float> onCameraZoom = null)
        {
            if (_floatLayerRt == null) yield break;
            float speed = Mathf.Max(0.5f, animSpeed);
            var rig = BuildUrSkillCutinNode(petName, skillName, portraitPath, elColor, element, battleCry, tacticalTag);
            if (rig == null || rig.RootRt == null) yield break;

            ShakeLight();
            float cutinY = ComputeUrCutinY750();
            if (!string.IsNullOrEmpty(element))
            {
                BurstElement(BattleLayoutMetrics.LogicW * 0.22f, cutinY + 34f, element, quickRepeat ? 8 : 16, 420f, 24f, 0.48f);
                BurstElement(BattleLayoutMetrics.LogicW * 0.78f, cutinY - 34f, element, quickRepeat ? 8 : 14, 380f, 22f, 0.44f);
            }
            else
            {
                Burst(BattleLayoutMetrics.LogicW * 0.22f, cutinY + 34f, UiTheme.Hex(0xFFE680), 14, 380f, 15f, 0.40f, gravity: 15f, additive: true);
                Burst(BattleLayoutMetrics.LogicW * 0.78f, cutinY - 34f, elColor, 14, 340f, 14f, 0.38f, gravity: 12f, additive: true);
            }

            yield return AnimateCinemaCutinRoutine(
                rig,
                speed,
                holdSec: quickRepeat ? 0.14f : 0.30f,
                impactSec: quickRepeat ? 0.02f : 0.065f,
                overlapExit: true,
                onCameraZoom: onCameraZoom);
        }

        private IEnumerator AnimateCinemaCutinRoutine(
            CinemaCutinRig rig,
            float speed,
            float holdSec,
            float impactSec = 0.06f,
            bool overlapExit = false,
            Action<float> onCameraZoom = null)
        {
            float impDur = impactSec / speed;
            float inDur = 0.13f / speed;
            float holdDur = holdSec / speed;
            float outDur = 0.17f / speed;
            float elapsed = 0f;

            void TickAmbientLayers(float dt)
            {
                elapsed += dt;
                if (rig.TalismanRt != null) rig.TalismanRt.localEulerAngles = new Vector3(0f, 0f, elapsed * 42f);
                if (rig.EmblemRt != null)
                {
                    rig.EmblemRt.localEulerAngles = new Vector3(0f, 0f, -elapsed * 58f);
                    float pulse = 1.0f + 0.06f * Mathf.Sin(elapsed * 10.5f);
                    rig.EmblemRt.localScale = Vector3.one * pulse;
                }
                if (rig.SpeedLinesRt != null)
                {
                    float slX = Mathf.Repeat(elapsed * _L.Px(340f), _L.Px(120f)) - _L.Px(60f);
                    rig.SpeedLinesRt.anchoredPosition = new Vector2(slX, slX * 0.28f);
                }
                for (int i = 0; i < rig.SpeedMotes.Count; i++)
                {
                    var m = rig.SpeedMotes[i];
                    if (m.rt == null) continue;
                    var pos = m.rt.anchoredPosition;
                    float dx = m.speedPx * dt;
                    pos.x += dx;
                    pos.y += dx * m.slopeY;
                    if (pos.x > m.endX)
                    {
                        float span = m.endX - m.startX;
                        pos.x -= span;
                        pos.y -= span * m.slopeY;
                    }
                    m.rt.anchoredPosition = pos;
                }
            }

            // Beat 1: 0.06s 电影级 Impact Frame 逆光黑金闪帧 + 舞台摄像机推进 1.00 -> 1.075×
            if (rig.BandRt != null) rig.BandRt.localScale = new Vector3(1.08f, 0.06f, 1f);
            if (rig.Cg != null) rig.Cg.alpha = 1f;
            float t = 0f;
            while (t < impDur && rig.RootRt != null)
            {
                float dt = Time.deltaTime;
                t += dt;
                TickAmbientLayers(dt);
                float u = Mathf.Clamp01(t / Mathf.Max(0.001f, impDur));
                onCameraZoom?.Invoke(Mathf.Lerp(1.0f, 1.075f, BattleEasings.OutCubic(u)));
                if (rig.ImpactFlashImg != null)
                {
                    rig.ImpactFlashImg.gameObject.SetActive(true);
                    // 前半黑金压暗剪影顿点，后半瞬白切开进入裂隙
                    rig.ImpactFlashImg.color = u < 0.46f
                        ? new Color(0.01f, 0.02f, 0.05f, 0.88f)
                        : new Color(1.00f, 0.96f, 0.84f, Mathf.Lerp(0.76f, 0f, (u - 0.46f) / 0.54f));
                }
                yield return null;
            }
            if (rig.ImpactFlashImg != null) rig.ImpactFlashImg.gameObject.SetActive(false);

            // Beat 2: 0.13s 斜切空间裂隙暴力撕开 + 520px 视差巨型剪影 & 420px 主立绘冲框弹入 + 朱红篆印砸章
            Vector2 pFrom = rig.PortraitTarget + new Vector2(-_L.Px(195f), -_L.Px(54f));
            Vector2 gFrom = rig.GhostPortraitTarget + new Vector2(-_L.Px(260f), -_L.Px(70f));
            Vector2 tFrom = rig.TextTarget + new Vector2(_L.Px(190f), _L.Px(44f));
            t = 0f;
            while (t < inDur && rig.RootRt != null)
            {
                float dt = Time.deltaTime;
                t += dt;
                TickAmbientLayers(dt);
                float u = Mathf.Clamp01(t / inDur);
                float ease = BattleEasings.OutCubic(u);
                float back = BattleEasings.OutBack(u);
                onCameraZoom?.Invoke(Mathf.Lerp(1.075f, 1.082f, ease));
                rig.Cg.alpha = Mathf.Clamp01(u * 2.0f);
                rig.BandRt.localScale = new Vector3(Mathf.Lerp(1.08f, 1f, ease), Mathf.Lerp(0.06f, 1.02f, ease), 1f);
                if (rig.GhostPortraitRt != null)
                {
                    rig.GhostPortraitRt.anchoredPosition = Vector2.Lerp(gFrom, rig.GhostPortraitTarget, ease);
                    rig.GhostPortraitRt.localScale = Vector3.one * Mathf.Lerp(1.38f, 1.0f, ease);
                }
                if (rig.PortraitRt != null)
                {
                    rig.PortraitRt.anchoredPosition = Vector2.LerpUnclamped(pFrom, rig.PortraitTarget, ease);
                    rig.PortraitRt.localScale = Vector3.one * Mathf.LerpUnclamped(1.36f, 1.02f, back);
                }
                if (rig.TextGroupRt != null)
                {
                    rig.TextGroupRt.anchoredPosition = Vector2.Lerp(tFrom, rig.TextTarget, ease);
                }
                if (rig.SealRt != null)
                {
                    float su = Mathf.Clamp01((u - 0.25f) / 0.75f);
                    rig.SealRt.localScale = Vector3.one * Mathf.LerpUnclamped(2.05f, 1.0f, BattleEasings.OutBack(su));
                }
                if (rig.SlashFlashRt != null && rig.SlashFlashImg != null)
                {
                    rig.SlashFlashRt.localScale = new Vector3(Mathf.Lerp(0.32f, 1.32f, ease), Mathf.Lerp(0.45f, 1.08f, ease), 1f);
                    var fc = rig.SlashFlashImg.color;
                    fc.a = Mathf.Clamp01(1.0f - u * 0.22f);
                    rig.SlashFlashImg.color = fc;
                }
                yield return null;
            }
            if (rig.BandRt != null) rig.BandRt.localScale = Vector3.one;
            if (rig.SealRt != null) rig.SealRt.localScale = Vector3.one;

            // Beat 3: 高燃慢推运镜张力（立绘慢推放大 + 巨型剪影反向视差漂移 + 标题流金斜扫）
            t = 0f;
            while (t < holdDur && rig.RootRt != null)
            {
                float dt = Time.deltaTime;
                t += dt;
                TickAmbientLayers(dt);
                float u = Mathf.Clamp01(t / Mathf.Max(0.001f, holdDur));
                if (rig.GhostPortraitRt != null)
                {
                    rig.GhostPortraitRt.anchoredPosition = rig.GhostPortraitTarget + new Vector2(-_L.Px(18f * u), -_L.Px(5f * u));
                    rig.GhostPortraitRt.localScale = Vector3.one * Mathf.Lerp(1.00f, 1.12f, u);
                }
                if (rig.PortraitRt != null)
                {
                    rig.PortraitRt.anchoredPosition = rig.PortraitTarget + new Vector2(_L.Px(16f * u), _L.Px(5f * u));
                    rig.PortraitRt.localScale = Vector3.one * Mathf.Lerp(1.02f, 1.10f, u);
                }
                if (rig.TextGroupRt != null)
                {
                    rig.TextGroupRt.anchoredPosition = rig.TextTarget + new Vector2(-_L.Px(10f * u), -_L.Px(3f * u));
                }
                if (rig.SlashFlashRt != null && rig.SlashFlashImg != null)
                {
                    float flashFade = Mathf.Clamp01(1f - u * 2.5f);
                    var fc = rig.SlashFlashImg.color;
                    fc.a = 0.78f * flashFade;
                    rig.SlashFlashImg.color = fc;
                    rig.SlashFlashRt.localScale = new Vector3(1.32f + 0.28f * u, 1.08f - 0.18f * u, 1f);
                }
                if (rig.TitleGlintRt != null && rig.TitleGlintImg != null)
                {
                    float gu = Mathf.Clamp01((u - 0.04f) / 0.72f);
                    rig.TitleGlintRt.anchoredPosition = new Vector2(Mathf.Lerp(-_L.Px(210f), _L.Px(220f), gu), _L.Px(4f));
                    var gc = rig.TitleGlintImg.color;
                    gc.a = Mathf.Sin(gu * Mathf.PI) * 0.85f;
                    rig.TitleGlintImg.color = gc;
                }
                yield return null;
            }

            // Beat 4: 裂隙斩散直入打击！当 overlapExit=true 时，交由并行协程收尾，当帧立即返回引爆技能打击（零空档！）
            IEnumerator ExitRoutine()
            {
                float et = 0f;
                Vector2 pExitStart = rig.PortraitRt != null ? rig.PortraitRt.anchoredPosition : rig.PortraitTarget;
                Vector2 gExitStart = rig.GhostPortraitRt != null ? rig.GhostPortraitRt.anchoredPosition : rig.GhostPortraitTarget;
                Vector2 tExitStart = rig.TextGroupRt != null ? rig.TextGroupRt.anchoredPosition : rig.TextTarget;
                while (et < outDur && rig.RootRt != null)
                {
                    float dt = Time.deltaTime;
                    et += dt;
                    TickAmbientLayers(dt);
                    float u = BattleEasings.InQuad(Mathf.Clamp01(et / outDur));
                    onCameraZoom?.Invoke(Mathf.Lerp(1.082f, 1.0f, u));
                    rig.Cg.alpha = 1f - u;
                    rig.BandRt.localScale = new Vector3(1f + 0.10f * u, Mathf.Lerp(1f, 0.08f, u), 1f);
                    if (rig.GhostPortraitRt != null) rig.GhostPortraitRt.anchoredPosition = gExitStart + new Vector2(_L.Px(110f * u), _L.Px(30f * u));
                    if (rig.PortraitRt != null) rig.PortraitRt.anchoredPosition = pExitStart + new Vector2(_L.Px(96f * u), _L.Px(26f * u));
                    if (rig.TextGroupRt != null) rig.TextGroupRt.anchoredPosition = tExitStart + new Vector2(-_L.Px(74f * u), -_L.Px(20f * u));
                    yield return null;
                }
                onCameraZoom?.Invoke(1.0f);
                if (rig.RootRt != null) UnityEngine.Object.Destroy(rig.RootRt.gameObject);
            }

            if (overlapExit && _host != null)
            {
                _host.StartCoroutine(ExitRoutine());
                yield break;
            }
            yield return ExitRoutine();
        }

        /// <summary>供自动化双分辨率 GPU 巡检抓取 4 拍斜切破界 UR 电影奥义定格帧。</summary>
        public GameObject ShowAuditUrCutinPreview(
            string petName,
            string skillName,
            string portraitPath,
            Color elColor,
            string element = null,
            string battleCry = null,
            string tacticalTag = null)
        {
            ClearAuditUrCutin();
            if (_floatLayerRt == null) return null;
            var rig = BuildUrSkillCutinNode(petName, skillName, portraitPath, elColor, element, battleCry, tacticalTag);
            if (rig == null || rig.RootRt == null) return null;
            rig.Cg.alpha = 1f;
            rig.BandRt.localScale = Vector3.one;
            if (rig.ImpactFlashImg != null) rig.ImpactFlashImg.gameObject.SetActive(false);
            if (rig.GhostPortraitRt != null) rig.GhostPortraitRt.anchoredPosition = rig.GhostPortraitTarget;
            if (rig.PortraitRt != null) rig.PortraitRt.anchoredPosition = rig.PortraitTarget;
            if (rig.TextGroupRt != null) rig.TextGroupRt.anchoredPosition = rig.TextTarget;
            if (rig.SealRt != null) rig.SealRt.localScale = Vector3.one;
            if (rig.SlashFlashImg != null) { var c = rig.SlashFlashImg.color; c.a = 0.28f; rig.SlashFlashImg.color = c; }
            _auditCutinGo = rig.RootRt.gameObject;
            return _auditCutinGo;
        }

        private float ComputeUrCutinY750()
        {
            float minY = _L.TopSafe750 + 224f;
            float maxY = Mathf.Max(minY, _L.HeroBarY - 120f);
            return Mathf.Clamp(_L.EnemyCenterY + 26f, minY, maxY);
        }

        private CinemaCutinRig BuildUrSkillCutinNode(
            string petName,
            string skillName,
            string portraitPath,
            Color elColor,
            string element,
            string battleCry,
            string tacticalTag = null)
        {
            if (_floatLayerRt == null) return null;
            var rig = new CinemaCutinRig { IsDiagonalRift = true };

            float cutinY = ComputeUrCutinY750();
            rig.RootRt = UiKit.CreateRect("UrSkillCutinRoot", _floatLayerRt);
            UiKit.Stretch(rig.RootRt);
            rig.Cg = rig.RootRt.gameObject.AddComponent<CanvasGroup>();
            rig.Cg.blocksRaycasts = false;
            rig.Cg.interactable = false;

            // 1. 全屏影院深度聚光压暗幕（无任何方框或水平截断边）
            rig.CurtainImg = UiKit.CreateImage("CutinTheaterCurtain", rig.RootRt, new Color(0.015f, 0.03f, 0.065f, 0.66f));
            UiKit.Stretch((RectTransform)rig.CurtainImg.transform);

            // 2. 全幅锯齿斜切星空金雷空间裂隙（1280×592 原画破屏而出，彻底取代旧版水平横幅条！）
            rig.BandRt = UiKit.CreateRect("CutinDiagonalRift", rig.RootRt);
            _L.SetCenter(rig.BandRt, BattleLayoutMetrics.LogicW * 0.5f, cutinY, 856f, 396f);

            var riftSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/ur_cutin_diagonal_rift.png");
            var riftImg = UiKit.CreateImage("DiagonalRiftBg", rig.BandRt, Color.Lerp(Color.white, elColor, 0.16f));
            if (riftSp != null)
            {
                riftImg.sprite = riftSp;
                riftImg.preserveAspect = true;
            }
            else
            {
                riftImg.color = UiTheme.Hex(0x0B1526, 0.94f);
            }
            UiKit.Stretch((RectTransform)riftImg.transform);

            // 3. 沿裂隙 +16° 轴线狂飙的动漫疾速流光线（Additive 零黑边）
            var spdSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_cutin_speedlines_diag.png");
            if (spdSp != null)
            {
                rig.SpeedLinesImg = UiKit.CreateImage("DiagonalSpeedLines", rig.BandRt, Color.Lerp(new Color(1f, 0.96f, 0.85f, 0.64f), elColor, 0.25f));
                rig.SpeedLinesImg.sprite = spdSp;
                rig.SpeedLinesImg.preserveAspect = false;
                if (BattleMaterials.Additive != null) rig.SpeedLinesImg.material = BattleMaterials.Additive;
                rig.SpeedLinesRt = UiKit.AnchorCenter((RectTransform)rig.SpeedLinesImg.transform, 0f, 0f, _L.Px(900f), _L.Px(264f));
                rig.SpeedLinesRt.localEulerAngles = new Vector3(0f, 0f, 16f);
            }

            // 4. 左侧英雄焦点的巨型双层旋转仙阵 + 元素圣晕
            float heroX = -_L.Px(164f);
            var aura = UiKit.CreateImage("PortraitAura", rig.BandRt, new Color(elColor.r, elColor.g, elColor.b, 0.56f));
            aura.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) aura.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)aura.transform, heroX, _L.Px(12f), _L.Px(430f), _L.Px(350f));

            var talismanSp = AssetLoader.LoadSpriteSync("images/fx/fx_talisman_ring.png");
            if (talismanSp != null)
            {
                var talImg = UiKit.CreateImage("CutinTalismanRing", rig.BandRt, new Color(1f, 0.90f, 0.62f, 0.42f));
                talImg.sprite = talismanSp;
                talImg.preserveAspect = true;
                if (BattleMaterials.Additive != null) talImg.material = BattleMaterials.Additive;
                rig.TalismanRt = UiKit.AnchorCenter((RectTransform)talImg.transform, heroX, _L.Px(10f), _L.Px(376f), _L.Px(376f));
            }

            if (!string.IsNullOrEmpty(element))
            {
                var elBackdropSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.ShowcaseBackdropSpritePath(element));
                if (elBackdropSp != null)
                {
                    var elBg = UiKit.CreateImage("PortraitElementEmblem", rig.BandRt, new Color(1f, 1f, 1f, 0.72f));
                    elBg.sprite = elBackdropSp;
                    elBg.preserveAspect = true;
                    if (BattleMaterials.Additive != null) elBg.material = BattleMaterials.Additive;
                    rig.EmblemRt = UiKit.AnchorCenter((RectTransform)elBg.transform, heroX, _L.Px(10f), _L.Px(332f), _L.Px(332f));
                }
            }

            // 5. 沿 +16° 裂隙斜向飞射的 10 枚高能元素火星
            string motePath = !string.IsNullOrEmpty(element) ? $"images/fx/fx_mote_{element}.png" : "images/fx/fx_petal_mote.png";
            var moteSp = AssetLoader.LoadSpriteSync(motePath) ?? AssetLoader.LoadSpriteSync("images/fx/fx_petal_mote.png");
            if (moteSp != null && !CombatPreferences.LowFxMode)
            {
                float[] yOffs = { -96f, -52f, -14f, 26f, 68f, -72f, 44f, 88f, -28f, 12f };
                float[] xStarts = { -340f, -180f, -20f, 140f, 270f, -260f, 60f, 210f, -90f, 180f };
                float[] sizes = { 20f, 15f, 24f, 16f, 18f, 22f, 15f, 20f, 16f, 22f };
                float[] speeds = { 620f, 780f, 540f, 740f, 660f, 590f, 820f, 560f, 710f, 640f };
                for (int i = 0; i < 10; i++)
                {
                    var mImg = UiKit.CreateImage($"CutinMote_{i}", rig.BandRt, new Color(1f, 0.96f, 0.84f, 0.78f));
                    mImg.sprite = moteSp;
                    mImg.preserveAspect = true;
                    if (BattleMaterials.Additive != null) mImg.material = BattleMaterials.Additive;
                    var mrt = UiKit.AnchorCenter((RectTransform)mImg.transform, _L.Px(xStarts[i]), _L.Px(yOffs[i]), _L.Px(sizes[i]), _L.Px(sizes[i]));
                    rig.SpeedMotes.Add((mrt, _L.Px(speeds[i]), -_L.Px(430f), _L.Px(430f), 0.285f));
                }
            }

            // 6. 电影级双层视差巨幅英雄特写：底层 520px 发光剪影残影 + 上层 420px 破裂隙近景主立绘！
            if (!string.IsNullOrEmpty(portraitPath))
            {
                rig.GhostPortraitRt = UiKit.CreateRect("GhostPortrait", rig.BandRt);
                rig.GhostPortraitTarget = new Vector2(-_L.Px(194f), _L.Px(22f));
                UiKit.AnchorCenter(rig.GhostPortraitRt, rig.GhostPortraitTarget.x, rig.GhostPortraitTarget.y, _L.Px(520f), _L.Px(520f));
                var gImg = UiKit.CreateSpriteImage("GhostSprite", rig.GhostPortraitRt, portraitPath, preserveAspect: true, fadeInSec: 0f);
                gImg.color = new Color(
                    Mathf.Lerp(elColor.r, 1f, 0.22f),
                    Mathf.Lerp(elColor.g, 1f, 0.22f),
                    Mathf.Lerp(elColor.b, 1f, 0.22f),
                    0.34f);
                if (BattleMaterials.Additive != null) gImg.material = BattleMaterials.Additive;
                UiKit.Stretch((RectTransform)gImg.transform);
            }

            rig.PortraitRt = UiKit.CreateRect("PortraitFrame", rig.BandRt);
            rig.PortraitTarget = new Vector2(-_L.Px(162f), _L.Px(16f));
            UiKit.AnchorCenter(rig.PortraitRt, rig.PortraitTarget.x, rig.PortraitTarget.y, _L.Px(424f), _L.Px(424f));

            if (!string.IsNullOrEmpty(portraitPath))
            {
                var pShadow = UiKit.CreateImage("PortraitBackdropGlow", rig.PortraitRt, new Color(elColor.r, elColor.g, elColor.b, 0.36f));
                pShadow.sprite = UiSprites.SoftRadialAura();
                if (BattleMaterials.Additive != null) pShadow.material = BattleMaterials.Additive;
                UiKit.AnchorCenter((RectTransform)pShadow.transform, 0f, -_L.Px(16f), _L.Px(360f), _L.Px(310f));

                var pImg = UiKit.CreateSpriteImage("PortraitSprite", rig.PortraitRt, portraitPath, preserveAspect: true, fadeInSec: 0.04f);
                UiKit.Stretch((RectTransform)pImg.transform);
            }

            // 7. 右侧无框电影书法铭文区：精雕朱红篆印「奥义」 + 50px 书法大字 + 战吼语录 + 战术结果微章
            rig.TextGroupRt = UiKit.CreateRect("TextGroup", rig.BandRt);
            rig.TextTarget = new Vector2(_L.Px(152f), _L.Px(14f));
            UiKit.AnchorCenter(rig.TextGroupRt, rig.TextTarget.x, rig.TextTarget.y, _L.Px(408f), _L.Px(250f));

            var titleAura = UiKit.CreateImage("TitleBloom", rig.TextGroupRt, new Color(elColor.r, elColor.g, elColor.b, 0.44f));
            titleAura.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) titleAura.material = BattleMaterials.Additive;
            UiKit.AnchorTopLeft((RectTransform)titleAura.transform, -_L.Px(26f), _L.Px(58f), _L.Px(440f), _L.Px(106f));

            bool isAssistCast = !string.IsNullOrEmpty(skillName) && skillName.Contains("灵印");

            // 7A. 精雕朱红篆印章（-6° 真实盖章倾斜 + OutBack 砸印入场！）
            rig.SealRt = UiKit.CreateRect("VermilionSeal", rig.TextGroupRt);
            UiKit.AnchorTopLeft(rig.SealRt, _L.Px(2f), _L.Px(4f), _L.Px(68f), _L.Px(68f));
            rig.SealRt.localEulerAngles = new Vector3(0f, 0f, -6f);
            var sealSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/ur_cutin_vermilion_seal.png");
            var sealImg = UiKit.CreateImage("SealBg", rig.SealRt, isAssistCast ? UiTheme.Hex(0xB832C8) : Color.white);
            if (sealSp != null)
            {
                sealImg.sprite = sealSp;
                sealImg.preserveAspect = true;
            }
            else
            {
                sealImg.color = UiTheme.Hex(0xC6241B, 0.95f);
            }
            UiKit.Stretch((RectTransform)sealImg.transform);

            var sealTxt = UiKit.CreateText("SealGlyph", rig.SealRt, isAssistCast ? "灵印" : "奥义", _L.FontPx(22f),
                UiTheme.Hex(0xFFF3CE), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)sealTxt.transform, _L.Px(4f), _L.Px(4f), _L.Px(4f), _L.Px(4f));
            UiKit.AddOutline(sealTxt, UiTheme.Hex(0x4A0908), 1.6f);

            // 7B. 篆印右侧：属性灵珠 + 灵宠尊名（摒弃廉价方胶囊，采用纯书法鎏金小标）
            float hdrLeft = _L.Px(82f);
            if (!string.IsNullOrEmpty(element))
            {
                var elOrb = UiKit.CreateSpriteImage("TagElOrb", rig.TextGroupRt, AssetLoader.OrbImagePath(element), preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)elOrb.transform, hdrLeft, _L.Px(22f), _L.Px(28f), _L.Px(28f));
                hdrLeft += _L.Px(34f);
            }
            string safePet = string.IsNullOrEmpty(petName) ? "绝世灵宠" : petName;
            string petHeaderStr = isAssistCast ? $"{safePet} · 灵印二段" : $"{safePet} · UR";
            var petHdrTxt = UiKit.CreateText("PetHeaderTxt", rig.TextGroupRt, petHeaderStr, _L.FontPx(24f),
                Color.Lerp(UiTheme.Hex(0xFFEBA8), elColor, 0.20f), TextAnchor.MiddleLeft, bold: true);
            petHdrTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)petHdrTxt.transform, hdrLeft, _L.Px(18f), _L.Px(296f), _L.Px(36f));
            UiKit.AddOutline(petHdrTxt, UiTheme.Hex(0x0B0814), 2.2f);

            // 7C. 50px 巨幅书法奥义大字（宽标题自动限幅不越界）
            string safeSkill = string.IsNullOrEmpty(skillName) ? "绝世奥义" : skillName;
            var titleTxt = UiKit.CreateText("SkillTitle", rig.TextGroupRt, safeSkill, _L.FontPx(50f),
                UiTheme.Hex(0xFFFEE8), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)titleTxt.transform, _L.Px(4f), _L.Px(74f), _L.Px(402f), _L.Px(68f));
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x10081C), 4.0f);
            UiKit.AddShadow(titleTxt, new Color(0f, 0f, 0f, 0.85f), 0f, -4.5f);
            float prefTitleW = titleTxt.preferredWidth;
            float maxTitleW = _L.Px(394f);
            if (prefTitleW > maxTitleW && prefTitleW > 1f)
            {
                titleTxt.rectTransform.pivot = new Vector2(0f, 0.5f);
                titleTxt.rectTransform.localScale = Vector3.one * Mathf.Clamp(maxTitleW / prefTitleW, 0.68f, 1f);
            }

            // 7D. 鎏金发丝线 + 战吼语录
            var rule = UiKit.CreateImage("CryRule", rig.TextGroupRt, new Color(1f, 0.88f, 0.56f, 0.64f));
            UiKit.AnchorTopLeft((RectTransform)rule.transform, _L.Px(4f), _L.Px(148f), _L.Px(324f), _L.Px(2.2f));

            string subLine = !string.IsNullOrEmpty(battleCry)
                ? $"「{battleCry}」"
                : $"{safePet} · 破界奥义解放！";
            var subTxt = UiKit.CreateText("PetSub", rig.TextGroupRt, subLine, _L.FontPx(22f),
                Color.Lerp(UiTheme.Hex(0xFFF7E0), elColor, 0.18f), TextAnchor.MiddleLeft, bold: true);
            subTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)subTxt.transform, _L.Px(4f), _L.Px(156f), _L.Px(402f), _L.Px(34f));
            UiKit.AddOutline(subTxt, UiTheme.Hex(0x0B0814), 2.2f);

            // 7E. 战术实效微章（如「4段金斩 · 破无伤」，让大招同样一眼传递清晰战果！）
            if (!string.IsNullOrEmpty(tacticalTag))
            {
                var tacPill = UiKit.CreatePill("UrTacticalBadge", rig.TextGroupRt,
                    new Color(0.06f, 0.12f, 0.22f, 0.88f),
                    Color.Lerp(elColor, UiTheme.Hex(0xFFE680), 0.45f), 1.8f);
                var tacTxt = UiKit.CreateText("UrTacTxt", tacPill.transform, tacticalTag, _L.FontPx(21f),
                    UiTheme.Hex(0xFFF8D8), TextAnchor.MiddleCenter, bold: true);
                tacTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.AddOutline(tacTxt, UiTheme.Hex(0x080D16), 1.6f);
                float tw = Mathf.Clamp(tacTxt.preferredWidth + _L.Px(32f), _L.Px(136f), _L.Px(356f));
                UiKit.AnchorTopLeft((RectTransform)tacPill.transform, _L.Px(4f), _L.Px(198f), tw, _L.Px(36f));
                UiKit.Stretch((RectTransform)tacTxt.transform, _L.Px(10f), 1f, _L.Px(10f), 1f);
            }

            // 标题流金斜向扫光
            rig.TitleGlintImg = UiKit.CreateImage("TitleGlint", rig.TextGroupRt, new Color(1f, 0.96f, 0.78f, 0f));
            rig.TitleGlintImg.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) rig.TitleGlintImg.material = BattleMaterials.Additive;
            rig.TitleGlintRt = UiKit.AnchorCenter((RectTransform)rig.TitleGlintImg.transform, -_L.Px(210f), _L.Px(14f), _L.Px(165f), _L.Px(76f));
            rig.TitleGlintRt.localEulerAngles = new Vector3(0f, 0f, -18f);

            // 8. 顶层 +16° 破空白金水墨剑光一闪（沿空间裂隙主轴暴力划开！）
            var slashFlashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_cutin_slash_flash.png");
            if (slashFlashSp != null)
            {
                rig.SlashFlashImg = UiKit.CreateImage("CutinSlashFlash", rig.BandRt, Color.Lerp(Color.white, elColor, 0.22f));
                rig.SlashFlashImg.sprite = slashFlashSp;
                rig.SlashFlashImg.preserveAspect = true;
                if (BattleMaterials.Additive != null) rig.SlashFlashImg.material = BattleMaterials.Additive;
                rig.SlashFlashRt = UiKit.AnchorCenter((RectTransform)rig.SlashFlashImg.transform, 0f, 0f, _L.Px(880f), _L.Px(340f));
                rig.SlashFlashRt.localEulerAngles = new Vector3(0f, 0f, 16f);
            }

            // 9. Beat 1 逆光剪影闪帧全屏层（黑金顿点 → 瞬白撕裂）
            rig.ImpactFlashImg = UiKit.CreateImage("CutinImpactFlash", rig.RootRt, new Color(0f, 0f, 0f, 0f));
            UiKit.Stretch((RectTransform)rig.ImpactFlashImg.transform);
            rig.ImpactFlashImg.gameObject.SetActive(false);

            return rig;
        }

        // ════════════ 10连+ 天元破界 / 首领终结绝杀全屏特写演出 ════════════

        public IEnumerator PlayZenithFinisherRoutine(
            int combo,
            string leadPetName,
            string leadElement,
            string portraitPath,
            bool isBossKill,
            float animSpeed = 1f)
        {
            if (_floatLayerRt == null) yield break;
            float speed = Mathf.Max(0.5f, animSpeed);
            Color accent = isBossKill ? UiTheme.Hex(0xFF8C42) : UiTheme.Hex(0xF0A6FF);
            var rig = BuildZenithFinisherNode(combo, leadPetName, leadElement, portraitPath, isBossKill, accent);
            if (rig == null || rig.RootRt == null) yield break;

            AudioManager.PlayZenithFinisherSfx(combo, isBossKill);
            Flash(isBossKill ? UiTheme.Hex(0xFFE07A) : UiTheme.Hex(0xF4B8FF), 0.24f, 0.34f);
            ShakeHeavy();
            PlatformService.VibrateShort("heavy");

            float cutinY = ComputeUrCutinY750();
            Burst(BattleLayoutMetrics.LogicW * 0.24f, cutinY, UiTheme.Hex(0xFFE878), 16, 420f, 16f, 0.42f, gravity: 20f, additive: true);
            Burst(BattleLayoutMetrics.LogicW * 0.76f, cutinY, accent, 16, 420f, 16f, 0.42f, gravity: 20f, additive: true);

            yield return AnimateCinemaCutinRoutine(rig, speed, holdSec: 0.42f);
        }

        /// <summary>供自动化双分辨率 GPU 巡检抓取 10连+「天元破界」全屏特写定格帧。</summary>
        public GameObject ShowAuditZenithFinisherPreview(int combo, string leadPetName, string leadElement, string portraitPath, bool isBossKill = false)
        {
            ClearAuditZenithFinisher();
            if (_floatLayerRt == null) return null;
            Color accent = isBossKill ? UiTheme.Hex(0xFF8C42) : UiTheme.Hex(0xF0A6FF);
            var rig = BuildZenithFinisherNode(combo, leadPetName, leadElement, portraitPath, isBossKill, accent);
            if (rig == null || rig.RootRt == null) return null;
            rig.Cg.alpha = 1f;
            rig.BandRt.localScale = Vector3.one;
            if (rig.PortraitRt != null) rig.PortraitRt.anchoredPosition = rig.PortraitTarget;
            if (rig.TextGroupRt != null) rig.TextGroupRt.anchoredPosition = rig.TextTarget;
            if (rig.SlashFlashImg != null) { var c = rig.SlashFlashImg.color; c.a = 0.26f; rig.SlashFlashImg.color = c; }
            _auditZenithGo = rig.RootRt.gameObject;
            return _auditZenithGo;
        }

        private CinemaCutinRig BuildZenithFinisherNode(
            int combo,
            string leadPetName,
            string leadElement,
            string portraitPath,
            bool isBossKill,
            Color accent)
        {
            if (_floatLayerRt == null) return null;
            var rig = new CinemaCutinRig();

            float cutinY = ComputeUrCutinY750();
            rig.RootRt = UiKit.CreateRect("ZenithFinisherRoot", _floatLayerRt);
            UiKit.Stretch(rig.RootRt);
            rig.Cg = rig.RootRt.gameObject.AddComponent<CanvasGroup>();
            rig.Cg.blocksRaycasts = false;
            rig.Cg.interactable = false;

            rig.CurtainImg = UiKit.CreateImage("ZenithTheaterCurtain", rig.RootRt, new Color(0.03f, 0.01f, 0.07f, 0.62f));
            UiKit.Stretch((RectTransform)rig.CurtainImg.transform);

            rig.BandRt = UiKit.CreateRect("ZenithDiagonalRift", rig.RootRt);
            _L.SetCenter(rig.BandRt, BattleLayoutMetrics.LogicW * 0.5f, cutinY, 856f, 396f);

            var slashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/ur_cutin_diagonal_rift.png");
            var slashImg = UiKit.CreateImage("ZenithBg", rig.BandRt, Color.Lerp(Color.white, accent, 0.26f));
            if (slashSp != null)
            {
                slashImg.sprite = slashSp;
                slashImg.preserveAspect = true;
            }
            else
            {
                slashImg.color = UiTheme.Hex(0x2B1038, 0.96f);
            }
            UiKit.Stretch((RectTransform)slashImg.transform);

            var spdSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_cutin_speedlines_diag.png");
            if (spdSp != null)
            {
                rig.SpeedLinesImg = UiKit.CreateImage("ZenithSpeedLines", rig.BandRt, Color.Lerp(new Color(1f, 0.94f, 0.78f, 0.64f), accent, 0.30f));
                rig.SpeedLinesImg.sprite = spdSp;
                rig.SpeedLinesImg.preserveAspect = false;
                if (BattleMaterials.Additive != null) rig.SpeedLinesImg.material = BattleMaterials.Additive;
                rig.SpeedLinesRt = UiKit.AnchorCenter((RectTransform)rig.SpeedLinesImg.transform, 0f, 0f, _L.Px(900f), _L.Px(264f));
                rig.SpeedLinesRt.localEulerAngles = new Vector3(0f, 0f, 16f);
            }

            var raysSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png");
            if (raysSp != null)
            {
                var rays = UiKit.CreateImage("ZenithRays", rig.BandRt, new Color(1f, 0.90f, 0.54f, 0.48f));
                rays.sprite = raysSp;
                rays.preserveAspect = true;
                if (BattleMaterials.Additive != null) rays.material = BattleMaterials.Additive;
                rig.EmblemRt = UiKit.AnchorCenter((RectTransform)rays.transform, -_L.Px(164f), _L.Px(12f), _L.Px(400f), _L.Px(400f));
            }

            var aura = UiKit.CreateImage("ZenithAura", rig.BandRt, new Color(accent.r, accent.g, accent.b, 0.58f));
            aura.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) aura.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)aura.transform, -_L.Px(164f), _L.Px(12f), _L.Px(410f), _L.Px(330f));

            // 巨幅双层视差队长立绘（底层 500px 发光剪影 + 上层 410px 破裂隙近景特写）
            if (!string.IsNullOrEmpty(portraitPath))
            {
                rig.GhostPortraitRt = UiKit.CreateRect("ZenithGhostPortrait", rig.BandRt);
                rig.GhostPortraitTarget = new Vector2(-_L.Px(192f), _L.Px(22f));
                UiKit.AnchorCenter(rig.GhostPortraitRt, rig.GhostPortraitTarget.x, rig.GhostPortraitTarget.y, _L.Px(500f), _L.Px(500f));
                var gImg = UiKit.CreateSpriteImage("ZenithGhostSprite", rig.GhostPortraitRt, portraitPath, preserveAspect: true, fadeInSec: 0f);
                gImg.color = new Color(accent.r, accent.g, accent.b, 0.36f);
                if (BattleMaterials.Additive != null) gImg.material = BattleMaterials.Additive;
                UiKit.Stretch((RectTransform)gImg.transform);
            }

            rig.PortraitRt = UiKit.CreateRect("ZenithPortraitFrame", rig.BandRt);
            rig.PortraitTarget = new Vector2(-_L.Px(162f), _L.Px(16f));
            UiKit.AnchorCenter(rig.PortraitRt, rig.PortraitTarget.x, rig.PortraitTarget.y, _L.Px(412f), _L.Px(412f));

            if (!string.IsNullOrEmpty(portraitPath))
            {
                var pImg = UiKit.CreateSpriteImage("ZenithPortraitSprite", rig.PortraitRt, portraitPath, preserveAspect: true, fadeInSec: 0.04f);
                UiKit.Stretch((RectTransform)pImg.transform);
            }

            rig.TextGroupRt = UiKit.CreateRect("ZenithTextGroup", rig.BandRt);
            rig.TextTarget = new Vector2(_L.Px(150f), _L.Px(12f));
            UiKit.AnchorCenter(rig.TextGroupRt, rig.TextTarget.x, rig.TextTarget.y, _L.Px(408f), _L.Px(226f));

            rig.SealRt = UiKit.CreateRect("ZenithSeal", rig.TextGroupRt);
            UiKit.AnchorTopLeft(rig.SealRt, _L.Px(2f), _L.Px(4f), _L.Px(68f), _L.Px(68f));
            rig.SealRt.localEulerAngles = new Vector3(0f, 0f, -6f);
            var zSealSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/ur_cutin_vermilion_seal.png");
            var zSealImg = UiKit.CreateImage("ZenithSealBg", rig.SealRt, Color.white);
            if (zSealSp != null) { zSealImg.sprite = zSealSp; zSealImg.preserveAspect = true; }
            else zSealImg.color = UiTheme.Hex(0xC6241B, 0.95f);
            UiKit.Stretch((RectTransform)zSealImg.transform);
            var zSealTxt = UiKit.CreateText("ZenithSealGlyph", rig.SealRt, isBossKill ? "绝杀" : "天元", _L.FontPx(22f),
                UiTheme.Hex(0xFFF3CE), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)zSealTxt.transform, _L.Px(4f), _L.Px(4f), _L.Px(4f), _L.Px(4f));
            UiKit.AddOutline(zSealTxt, UiTheme.Hex(0x4A0908), 1.6f);

            string badgeStr = isBossKill ? "终结绝杀 · 首领破灭" : $"{Math.Max(10, combo)} 连神威 · 全军爆发";
            var badgeTxt = UiKit.CreateText("BadgeTxt", rig.TextGroupRt, badgeStr, _L.FontPx(23f), UiTheme.Hex(0xFFE89E), TextAnchor.MiddleLeft, bold: true);
            badgeTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)badgeTxt.transform, _L.Px(82f), _L.Px(20f), _L.Px(320f), _L.Px(36f));
            UiKit.AddOutline(badgeTxt, UiTheme.Hex(0x1C0808), 2.2f);

            string mainHeadline = isBossKill ? "天元斩灭！" : "十连破天！";
            var mainTxt = UiKit.CreateText("ZenithTitle", rig.TextGroupRt, mainHeadline, _L.FontPx(52f),
                UiTheme.Hex(0xFFFDE6), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            mainTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)mainTxt.transform, _L.Px(4f), _L.Px(78f), _L.Px(402f), _L.Px(68f));
            UiKit.AddOutline(mainTxt, UiTheme.Hex(0x280B34), 4.0f);
            UiKit.AddShadow(mainTxt, new Color(0f, 0f, 0f, 0.84f), 0f, -4.5f);

            string safePet = string.IsNullOrEmpty(leadPetName) ? "队长灵宠" : leadPetName;
            string subStr = isBossKill
                ? $"{safePet}领衔 · {Math.Max(1, combo)}连绝杀收官"
                : $"{safePet}领衔 · 全军疾速连射爆发";
            var subLine = UiKit.CreateText("ZenithSub", rig.TextGroupRt, subStr, _L.FontPx(22f),
                UiTheme.Hex(0xFFE8B4), TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)subLine.transform, _L.Px(4f), _L.Px(160f), _L.Px(402f), _L.Px(36f));
            UiKit.AddOutline(subLine, UiTheme.Hex(0x120A1A), 2.2f);

            rig.TitleGlintImg = UiKit.CreateImage("ZenithGlint", rig.TextGroupRt, new Color(1f, 0.96f, 0.78f, 0f));
            rig.TitleGlintImg.sprite = UiSprites.SoftRadialAura();
            if (BattleMaterials.Additive != null) rig.TitleGlintImg.material = BattleMaterials.Additive;
            rig.TitleGlintRt = UiKit.AnchorCenter((RectTransform)rig.TitleGlintImg.transform, -_L.Px(210f), _L.Px(8f), _L.Px(160f), _L.Px(72f));
            rig.TitleGlintRt.localEulerAngles = new Vector3(0f, 0f, -18f);

            var slashFlashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_cutin_slash_flash.png");
            if (slashFlashSp != null)
            {
                rig.SlashFlashImg = UiKit.CreateImage("ZenithSlashFlash", rig.BandRt, Color.Lerp(Color.white, accent, 0.25f));
                rig.SlashFlashImg.sprite = slashFlashSp;
                rig.SlashFlashImg.preserveAspect = true;
                if (BattleMaterials.Additive != null) rig.SlashFlashImg.material = BattleMaterials.Additive;
                rig.SlashFlashRt = UiKit.AnchorCenter((RectTransform)rig.SlashFlashImg.transform, 0f, 0f, _L.Px(880f), _L.Px(340f));
                rig.SlashFlashRt.localEulerAngles = new Vector3(0f, 0f, 16f);
            }

            rig.ImpactFlashImg = UiKit.CreateImage("ZenithImpactFlash", rig.RootRt, new Color(0f, 0f, 0f, 0f));
            UiKit.Stretch((RectTransform)rig.ImpactFlashImg.transform);
            rig.ImpactFlashImg.gameObject.SetActive(false);

            return rig;
        }

        /// <summary>
        /// Milestone 8 + 影院重制：首领 50% 超根性锁血碎盾二阶段过场（0.58s 极速爆发，手绘赤金云纹缎带 + 破空剑光 + 碎晶迸裂！）。
        /// </summary>
        public IEnumerator PlayBossPhaseBreakRoutine(string bossName, string element, float animSpeed = 1f)
        {
            if (_floatLayerRt == null) yield break;
            float speed = Mathf.Max(0.5f, animSpeed);
            Color elCol = BattleLayoutMetrics.FxElementColor(element);

            Flash(UiTheme.Hex(0xFF6644), 0.30f, 0.32f / speed);
            ShakeHeavy();
            PlatformService.VibrateShort("heavy");
            Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0x70E8FF), count: 22, speed: 420f, size: 16f, life: 0.45f, gravity: 180f, additive: true);
            Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFFD65E), count: 16, speed: 340f, size: 14f, life: 0.42f, gravity: 120f, additive: true);

            float cutinY = ComputeUrCutinY750();
            var rootRt = UiKit.CreateRect("BossPhaseBreakRoot", _floatLayerRt);
            UiKit.Stretch(rootRt);
            var cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            var curtain = UiKit.CreateImage("PhaseCurtain", rootRt, new Color(0.14f, 0.02f, 0.04f, 0.52f));
            UiKit.Stretch((RectTransform)curtain.transform);

            var bandRt = UiKit.CreateRect("PhaseSash", rootRt);
            _L.SetCenter(bandRt, BattleLayoutMetrics.LogicW * 0.5f, cutinY, BattleLayoutMetrics.LogicW, 224f);

            var slashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/ur_cutin_slash_bg.png");
            var band = UiKit.CreateImage("Band", bandRt, Color.Lerp(UiTheme.Hex(0xFF9488), elCol, 0.22f));
            if (slashSp != null)
            {
                band.sprite = slashSp;
                band.preserveAspect = false;
            }
            else
            {
                band.color = Color.Lerp(UiTheme.Hex(0x2A0A12, 0.94f), elCol, 0.22f);
            }
            UiKit.Stretch((RectTransform)band.transform);

            var talSp = AssetLoader.LoadSpriteSync("images/fx/fx_talisman_ring.png");
            RectTransform talRt = null;
            if (talSp != null)
            {
                var tal = UiKit.CreateImage("PhaseTalisman", bandRt, new Color(1f, 0.56f, 0.44f, 0.36f));
                tal.sprite = talSp;
                tal.preserveAspect = true;
                if (BattleMaterials.Additive != null) tal.material = BattleMaterials.Additive;
                talRt = UiKit.AnchorCenter((RectTransform)tal.transform, 0f, 0f, _L.Px(250f), _L.Px(250f));
            }

            string safeName = string.IsNullOrEmpty(bossName) ? "首领" : bossName;
            var title = UiKit.CreateText("PhaseTitle", bandRt, "首领二阶段 · 碎盾狂暴！", _L.FontPx(38f),
                UiTheme.Hex(0xFFF6D2), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            title.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)title.transform, 0f, _L.Px(22f), _L.Px(680f), _L.Px(56f));
            UiKit.AddOutline(title, UiTheme.Hex(0x3B080A), 3.4f);
            UiKit.AddShadow(title, new Color(0f, 0f, 0f, 0.72f), 0f, -3.5f);

            var sub = UiKit.CreateText("PhaseSub", bandRt, $"{safeName} 展开 2 层晶盾 · 5+连或阵形消击碎享 +35% 易伤", _L.FontPx(21f),
                UiTheme.Hex(0xA6F8FF), TextAnchor.MiddleCenter, bold: true);
            UiKit.AnchorCenter((RectTransform)sub.transform, 0f, -_L.Px(34f), _L.Px(680f), _L.Px(38f));
            UiKit.AddOutline(sub, UiTheme.Hex(0x0B1A24), 2.2f);

            var slashFlashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_cutin_slash_flash.png");
            Image pFlashImg = null;
            RectTransform pFlashRt = null;
            if (slashFlashSp != null)
            {
                pFlashImg = UiKit.CreateImage("PhaseSlashFlash", bandRt, UiTheme.Hex(0xFF7A5A, 0.95f));
                pFlashImg.sprite = slashFlashSp;
                pFlashImg.preserveAspect = true;
                if (BattleMaterials.Additive != null) pFlashImg.material = BattleMaterials.Additive;
                pFlashRt = UiKit.AnchorCenter((RectTransform)pFlashImg.transform, 0f, 0f, _L.Px(740f), _L.Px(300f));
            }

            float inDur = 0.14f / speed;
            float holdDur = 0.36f / speed;
            float outDur = 0.16f / speed;
            float elapsed = 0f;
            float t = 0f;
            while (t < inDur && rootRt != null)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                elapsed += dt;
                float u = Mathf.Clamp01(t / inDur);
                float ease = BattleEasings.OutCubic(u);
                cg.alpha = u;
                bandRt.localScale = new Vector3(1f, 0.24f + 0.76f * ease, 1f);
                if (talRt != null) talRt.localEulerAngles = new Vector3(0f, 0f, elapsed * 50f);
                if (pFlashRt != null) pFlashRt.localScale = new Vector3(Mathf.Lerp(0.4f, 1.25f, ease), 1f, 1f);
                yield return null;
            }
            if (bandRt != null) bandRt.localScale = Vector3.one;
            t = 0f;
            while (t < holdDur && rootRt != null)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                elapsed += dt;
                float u = Mathf.Clamp01(t / holdDur);
                if (talRt != null) talRt.localEulerAngles = new Vector3(0f, 0f, elapsed * 50f);
                if (pFlashImg != null) { var fc = pFlashImg.color; fc.a = 0.95f * Mathf.Clamp01(1f - u * 2.2f); pFlashImg.color = fc; }
                yield return null;
            }
            t = 0f;
            while (t < outDur && rootRt != null)
            {
                float dt = Time.unscaledDeltaTime;
                t += dt;
                elapsed += dt;
                float u = Mathf.Clamp01(t / outDur);
                cg.alpha = 1f - u;
                bandRt.localScale = new Vector3(1f, Mathf.Lerp(1f, 0.20f, u), 1f);
                if (talRt != null) talRt.localEulerAngles = new Vector3(0f, 0f, elapsed * 50f);
                yield return null;
            }
            if (rootRt != null) UnityEngine.Object.Destroy(rootRt.gameObject);
        }

        // ════════════ AAA 灵耀增伤珠「从棋盘一路升空灌注」双通光学特效 ════════════

        /// <summary>
        /// 消除灵耀增伤珠时的三段式全视线同色元素贯通演出（六色共用同一套华丽编排，且每一层发光/星芒/光柱/彗星/尾迹均 100% 跟随对应珠子本色！）：
        /// 1. 棋盘珠子原地爆开双通同色元素星芒 + 垂直升腾同色光柱 + 原地同色「+20%」瞬闪
        /// 2. 每颗灵耀珠发射拖尾同色元素彗星，沿优雅贝塞尔弧线一路向上飞射直灌对应灵宠头像（命中同色爆裂 + 卡片弹跳闪光）
        /// 3. 主增伤彗星自珠组中心一路冲霄直射顶部「翼冠总倍率计」（命中同色星芒爆裂 + 翼冠同色脉动 + 飘出「灵耀增伤 +XX%!」）
        /// </summary>
        public void LaunchEnhancedOrbSurge(
            IReadOnlyList<Vector2> orbPositions750,
            IReadOnlyList<(int petIndex, Vector2 slotPos750)> petTargets,
            Vector2 crestTarget750,
            int totalBonusPct,
            bool showCrestBannerFloat,
            Action<int> onPetImpact = null,
            Action onCrestImpact = null,
            float animSpeed = 1f,
            string orbElement = null)
        {
            if (_fxLayerRt == null || _host == null || orbPositions750 == null || orbPositions750.Count == 0) return;
            float speed = Mathf.Max(0.5f, animSpeed);

            var ringProf = ElementalVfxCatalog.EnhancedOrbRingOf(orbElement);
            Color elGlowCol = UiTheme.Hex(ringProf.SurgeGlowHex);
            Color elRingCol = UiTheme.Hex(ringProf.RingHex);
            Color elFloatCol = Color.Lerp(elGlowCol, Color.white, 0.34f);

            var cometSp = AssetLoader.LoadSpriteSync(ringProf.CometSpritePath)
                ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_comet.png");
            var burstSp = AssetLoader.LoadSpriteSync(ringProf.BurstSpritePath)
                ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_burst.png");
            var pillarSp = AssetLoader.LoadSpriteSync(ringProf.PillarSpritePath)
                ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_pillar.png");

            int maxOrbs = Mathf.Min(orbPositions750.Count, 5);
            Vector2 avgOrb = Vector2.zero;
            for (int i = 0; i < maxOrbs; i++)
            {
                Vector2 op = orbPositions750[i];
                avgOrb += op;

                // Stage A: 原地爆开双通同色元素星芒 + 升腾同色光柱 + 落眼处同色「+20%」快闪
                SpawnDualPassStarBurst(op.x, op.y, burstSp, 128f, 0.28f / speed, elGlowCol);
                SpawnRisingElementPillar(op.x, op.y - 26f, pillarSp, 74f, 164f, 0.32f / speed, elGlowCol);
                Burst(op.x, op.y, elGlowCol, count: 8, speed: 240f, size: 12f, life: 0.34f,
                    gravity: -160f, additive: true, angleRad: -Mathf.PI * 0.5f, spread: 1.1f, drag: 0.93f);
                if (i < 3)
                {
                    string enhPctLabel = $"+{(int)Math.Round(LeaderArchetypeEngine.EnhancedOrbBonusPerOrb * 100.0)}%";
                    SpawnOrbMicroFloat(enhPctLabel, op.x, op.y - 24f, elFloatCol, 0.92f);
                }

                // Stage B1: 每颗灵耀珠各发射 1 枚同色元素彗星沿弧线向上飞入对应灵宠槽位！
                if (petTargets != null && petTargets.Count > 0)
                {
                    var tgt = petTargets[i % petTargets.Count];
                    float delay = i * 0.035f / speed;
                    int capturedPetIdx = tgt.petIndex;
                    _host.StartCoroutine(FlyElementSurgeCometRoutine(
                        op, tgt.slotPos750, cometSp, burstSp, elGlowCol, elRingCol,
                        cometW750: 142f, cometH750: 86f,
                        curveOffsetX: (i % 2 == 0 ? -1f : 1f) * (54f + i * 16f),
                        dur: 0.34f / speed,
                        delay: delay,
                        impactBurstSz: 136f,
                        onImpact: () => onPetImpact?.Invoke(capturedPetIdx)));
                }
            }
            avgOrb /= maxOrbs;

            // Stage B2: 主同色元素彗星自珠组中心一路贯通全场直射「翼冠总倍率计」！
            _host.StartCoroutine(FlyElementSurgeCometRoutine(
                avgOrb, crestTarget750, cometSp, burstSp, elGlowCol, elRingCol,
                cometW750: 184f, cometH750: 112f,
                curveOffsetX: avgOrb.x >= BattleLayoutMetrics.LogicW * 0.5f ? 78f : -78f,
                dur: 0.40f / speed,
                delay: 0.02f / speed,
                impactBurstSz: 196f,
                onImpact: () =>
                {
                    onCrestImpact?.Invoke();
                    Burst(crestTarget750.x, crestTarget750.y, elGlowCol, count: 14, speed: 320f,
                        size: 14f, life: 0.40f, gravity: 40f, additive: true);
                    if (showCrestBannerFloat && totalBonusPct > 0)
                    {
                        // 保留纯光学星芒爆裂与翼冠脉动，不再在中央倍率正上方叠飘长串文字遮挡主倍率！
                        Burst(crestTarget750.x, crestTarget750.y, elFloatCol, count: 10, speed: 240f,
                            size: 13f, life: 0.34f, gravity: 20f, additive: true);
                    }
                }));
        }

        private void SpawnDualPassStarBurst(float x750, float y750, Sprite burstSp, float size750, float dur, Color? glowTint = null)
        {
            if (_fxLayerRt == null || burstSp == null) return;
            var core = RentFxImage("SurgeBurstCore", Color.white, burstSp, null, preserveAspect: true);
            var crt = (RectTransform)core.transform;
            _L.SetCenter(crt, x750, y750, size750, size750);
            _tweens.PlayFadeExpand(core, _fxPool, 0.38f, 1.28f, dur, rotateDeg: 28f);

            Color gc = glowTint.HasValue
                ? new Color(glowTint.Value.r, glowTint.Value.g, glowTint.Value.b, 0.62f)
                : new Color(1f, 0.94f, 0.72f, 0.52f);
            var glow = RentFxImage("SurgeBurstGlow", gc, burstSp, BattleMaterials.Additive, preserveAspect: true);
            var grt = (RectTransform)glow.transform;
            _L.SetCenter(grt, x750, y750, size750 * 1.24f, size750 * 1.24f);
            _tweens.PlayFadeExpand(glow, _fxPool, 0.44f, 1.42f, dur * 1.08f, rotateDeg: -22f);
        }

        private void SpawnRisingElementPillar(float x750, float y750, Sprite pillarSp, float w750, float h750, float dur, Color glowCol)
        {
            if (_fxLayerRt == null || pillarSp == null) return;
            // 原图已按对应元素色阶手绘，乘纯白(alpha 0.92)保持高饱与炽白核心，并叠加柔光外晕！
            var img = RentFxImage("SurgePillar", new Color(1f, 1f, 1f, 0.92f), pillarSp, null, preserveAspect: true);
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, x750, y750, w750, h750);
            _host.StartCoroutine(RiseAndFadeRoutine(img, rt, risePx750: 88f, dur: dur));

            var glowImg = RentFxImage("SurgePillarGlow", new Color(glowCol.r, glowCol.g, glowCol.b, 0.46f), pillarSp, BattleMaterials.Additive, preserveAspect: true);
            var grt = (RectTransform)glowImg.transform;
            _L.SetCenter(grt, x750, y750, w750 * 1.32f, h750 * 1.12f);
            _host.StartCoroutine(RiseAndFadeRoutine(glowImg, grt, risePx750: 94f, dur: dur * 1.05f));
        }

        private IEnumerator RiseAndFadeRoutine(Image img, RectTransform rt, float risePx750, float dur)
        {
            float t = 0f;
            Vector2 p0 = rt.anchoredPosition;
            float baseA = img.color.a;
            while (t < dur && img != null && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float ease = BattleEasings.OutCubic(u);
                rt.anchoredPosition = p0 + new Vector2(0f, _L.Px(risePx750 * ease));
                rt.localScale = new Vector3(Mathf.Lerp(1.08f, 0.68f, u), Mathf.Lerp(0.70f, 1.28f, ease), 1f);
                var c = img.color;
                c.a = baseA * (u < 0.25f ? u / 0.25f : 1f - (u - 0.25f) / 0.75f);
                img.color = c;
                yield return null;
            }
            ReturnFxImage(img);
        }

        private IEnumerator FlyElementSurgeCometRoutine(
            Vector2 from750,
            Vector2 to750,
            Sprite cometSp,
            Sprite burstSp,
            Color elGlowCol,
            Color elRingCol,
            float cometW750,
            float cometH750,
            float curveOffsetX,
            float dur,
            float delay,
            float impactBurstSz,
            Action onImpact)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            if (_fxLayerRt == null) { onImpact?.Invoke(); yield break; }

            Vector2 mid750 = new Vector2((from750.x + to750.x) * 0.5f + curveOffsetX, (from750.y + to750.y) * 0.5f + 22f);
            var addMat = BattleMaterials.Additive;
            var useCometSp = cometSp != null ? cometSp : (_moteSp ?? MoteSprite());

            // 双通同色元素彗星：主 Core (AlphaBlend 对应元素高饱和原图) + 辅 Glow (Additive 同色炽光外晕)
            var glowImg = RentFxImage("SurgeCometGlow", new Color(elGlowCol.r, elGlowCol.g, elGlowCol.b, 0.58f), useCometSp, addMat, preserveAspect: true);
            var glowRt = (RectTransform)glowImg.transform;
            _L.SetCenter(glowRt, from750.x, from750.y, cometW750 * 1.26f, cometH750 * 1.26f);

            var coreImg = RentFxImage("SurgeCometCore", Color.white, useCometSp, null, preserveAspect: true);
            var coreRt = (RectTransform)coreImg.transform;
            _L.SetCenter(coreRt, from750.x, from750.y, cometW750, cometH750);

            float elapsed = 0f;
            int frame = 0;
            while (elapsed < dur && coreRt != null)
            {
                elapsed += Time.deltaTime;
                float uRaw = Mathf.Clamp01(elapsed / dur);
                // 先加速跃出棋盘，后优雅弧线精准砸入顶部目标（视线追踪极其清晰！）
                float t = uRaw < 0.5f ? 2f * uRaw * uRaw : 1f - Mathf.Pow(-2f * uRaw + 2f, 2f) * 0.5f;
                float inv = 1f - t;
                float x = inv * inv * from750.x + 2f * inv * t * mid750.x + t * t * to750.x;
                float y = inv * inv * from750.y + 2f * inv * t * mid750.y + t * t * to750.y;
                float dx = 2f * inv * (mid750.x - from750.x) + 2f * t * (to750.x - mid750.x);
                float dy = 2f * inv * (mid750.y - from750.y) + 2f * t * (to750.y - mid750.y);
                float angleRad = Mathf.Atan2(dy, dx);
                float degUnity = -angleRad * Mathf.Rad2Deg;

                Vector2 pos = _L.Pos(x, y);
                float scaleBoost = 0.88f + 0.24f * Mathf.Sin(uRaw * Mathf.PI);
                coreRt.anchoredPosition = pos;
                coreRt.localEulerAngles = new Vector3(0f, 0f, degUnity);
                coreRt.localScale = Vector3.one * scaleBoost;

                glowRt.anchoredPosition = pos;
                glowRt.localEulerAngles = new Vector3(0f, 0f, degUnity);
                glowRt.localScale = Vector3.one * scaleBoost;

                if (++frame % 2 == 0)
                {
                    Burst(x, y, elGlowCol, count: 2, speed: 60f, size: 11f, life: 0.18f,
                        gravity: 0f, additive: true, angleRad: angleRad + Mathf.PI, spread: 0.55f, drag: 0.88f);
                    if (cometSp != null)
                    {
                        SpawnBladeGhost(cometSp, pos, degUnity, _L.Px(cometW750 * 0.84f), _L.Px(cometH750 * 0.84f),
                            elRingCol, 0.44f, 0.14f);
                    }
                }
                yield return null;
            }

            ReturnFxImage(glowImg);
            ReturnFxImage(coreImg);

            // 目标受能命中：采用柔通透 Additive 同色星芒爆闪，让总倍率大字与宠栏实伤跳数穿透光爆依然 100% 锐利可读！
            SpawnHudFriendlyStarBurst(to750.x, to750.y, burstSp, impactBurstSz, 0.30f, elGlowCol);
            onImpact?.Invoke();
        }

        private void SpawnHudFriendlyStarBurst(float x750, float y750, Sprite burstSp, float size750, float dur, Color glowCol)
        {
            if (_fxLayerRt == null || burstSp == null) return;
            var glow = RentFxImage("SurgeImpactGlow", new Color(glowCol.r, glowCol.g, glowCol.b, 0.66f), burstSp, BattleMaterials.Additive, preserveAspect: true);
            var grt = (RectTransform)glow.transform;
            _L.SetCenter(grt, x750, y750, size750, size750);
            _tweens.PlayFadeExpand(glow, _fxPool, 0.42f, 1.38f, dur, rotateDeg: 26f);
        }

        /// <summary>供自动化双分辨率 GPU 巡检定格「多色增伤珠各自绽放对应本色星芒/光柱/彗星向上灌注」的满帧实拍。</summary>
        public GameObject ShowAuditStarSurgePreview(
            IReadOnlyList<Vector2> orbPositions750,
            IReadOnlyList<Vector2> petTargetPositions750,
            Vector2 crestTarget750,
            IReadOnlyList<string> orbElements = null)
        {
            ClearAuditStarSurge();
            if (_fxLayerRt == null || orbPositions750 == null || orbPositions750.Count == 0) return null;

            var fallbackComet = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_comet.png");
            var fallbackBurst = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_burst.png");
            var fallbackPillar = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_pillar.png");
            var moteSp = MoteSprite();
            var addMat = BattleMaterials.Additive;

            var rootRt = UiKit.CreateRect("AuditStarSurgeRoot", _fxLayerRt);
            UiKit.Stretch(rootRt);
            _auditSurgeGo = rootRt.gameObject;

            void PlaceStaticCometArc(Vector2 from, Vector2 to, string el, float curveX, float progressT, float cw, float ch, bool showOrigin, bool showArrival)
            {
                var prof = ElementalVfxCatalog.EnhancedOrbRingOf(el);
                Color elCol = UiTheme.Hex(prof.SurgeGlowHex);
                var cometSp = AssetLoader.LoadSpriteSync(prof.CometSpritePath) ?? fallbackComet;
                var burstSp = AssetLoader.LoadSpriteSync(prof.BurstSpritePath) ?? fallbackBurst;
                var pillarSp = AssetLoader.LoadSpriteSync(prof.PillarSpritePath) ?? fallbackPillar;

                Vector2 mid = new Vector2((from.x + to.x) * 0.5f + curveX, (from.y + to.y) * 0.5f + 16f);
                if (showOrigin && burstSp != null)
                {
                    var ob = UiKit.CreateImage("OriginBurst", rootRt, new Color(1f, 1f, 1f, 0.94f));
                    ob.sprite = burstSp;
                    ob.preserveAspect = true;
                    _L.SetCenter((RectTransform)ob.transform, from.x, from.y, 122f, 122f);
                }
                if (showOrigin && pillarSp != null)
                {
                    var pil = UiKit.CreateImage("OriginPillar", rootRt, new Color(1f, 1f, 1f, 0.90f));
                    pil.sprite = pillarSp;
                    pil.preserveAspect = true;
                    _L.SetCenter((RectTransform)pil.transform, from.x, from.y - 54f, 76f, 168f);
                }
                // 沿贝塞尔弧线布设渐亮同色元素星尘珠串，一眼看清能量由下而上飞升轨！
                for (int s = 1; s <= 9; s++)
                {
                    float st = progressT * (s / 10f);
                    float inv = 1f - st;
                    float sx = inv * inv * from.x + 2f * inv * st * mid.x + st * st * to.x;
                    float sy = inv * inv * from.y + 2f * inv * st * mid.y + st * st * to.y;
                    float sz = Mathf.Lerp(14f, 28f, s / 9f);
                    var bead = UiKit.CreateImage($"TrailBead_{s}", rootRt, new Color(elCol.r, elCol.g, elCol.b, Mathf.Lerp(0.36f, 0.90f, s / 9f)));
                    bead.sprite = moteSp;
                    bead.preserveAspect = true;
                    if (addMat != null) bead.material = addMat;
                    _L.SetCenter((RectTransform)bead.transform, sx, sy, sz, sz);
                }
                // 同色元素彗星主体（双通渲染 + 切线朝上）
                float t = progressT;
                float invT = 1f - t;
                float cx = invT * invT * from.x + 2f * invT * t * mid.x + t * t * to.x;
                float cy = invT * invT * from.y + 2f * invT * t * mid.y + t * t * to.y;
                float dx = 2f * invT * (mid.x - from.x) + 2f * t * (to.x - mid.x);
                float dy = 2f * invT * (mid.y - from.y) + 2f * t * (to.y - mid.y);
                float deg = -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;

                if (cometSp != null)
                {
                    var cg = UiKit.CreateImage("CometGlow", rootRt, new Color(elCol.r, elCol.g, elCol.b, 0.58f));
                    cg.sprite = cometSp;
                    cg.preserveAspect = true;
                    if (addMat != null) cg.material = addMat;
                    var cgrt = (RectTransform)cg.transform;
                    _L.SetCenter(cgrt, cx, cy, cw * 1.24f, ch * 1.24f);
                    cgrt.localEulerAngles = new Vector3(0f, 0f, deg);

                    var cc = UiKit.CreateImage("CometCore", rootRt, Color.white);
                    cc.sprite = cometSp;
                    cc.preserveAspect = true;
                    var ccrt = (RectTransform)cc.transform;
                    _L.SetCenter(ccrt, cx, cy, cw, ch);
                    ccrt.localEulerAngles = new Vector3(0f, 0f, deg);
                }
                if (showArrival && burstSp != null)
                {
                    var ab = UiKit.CreateImage("ArrivalBurst", rootRt, new Color(elCol.r, elCol.g, elCol.b, 0.64f));
                    ab.sprite = burstSp;
                    ab.preserveAspect = true;
                    if (addMat != null) ab.material = addMat;
                    _L.SetCenter((RectTransform)ab.transform, to.x, to.y, 164f, 164f);
                }
            }

            string ElemAt(int idx, string defEl) =>
                (orbElements != null && idx >= 0 && idx < orbElements.Count && !string.IsNullOrEmpty(orbElements[idx]))
                    ? orbElements[idx]
                    : defEl;

            // 1. 左侧与右侧增伤珠 → 各自按本色飞向对应灵宠槽位（中段定格）
            int count = Mathf.Min(orbPositions750.Count, 2);
            for (int i = 0; i < count; i++)
            {
                Vector2 petTgt = petTargetPositions750 != null && petTargetPositions750.Count > 0
                    ? petTargetPositions750[i % petTargetPositions750.Count]
                    : new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.PetBarY);
                PlaceStaticCometArc(orbPositions750[i], petTgt, ElemAt(i, i == 0 ? "water" : "wood"),
                    i == 0 ? -56f : 56f, 0.68f, 148f, 90f, showOrigin: true, showArrival: true);
            }
            // 2. 主增伤彗星 → 贯穿全场直冲翼冠总倍率计！
            int centerIdx = orbPositions750.Count - 1;
            Vector2 centerFrom = orbPositions750[centerIdx];
            PlaceStaticCometArc(centerFrom, crestTarget750, ElemAt(centerIdx, "fire"),
                68f, 0.76f, 184f, 112f, showOrigin: orbPositions750.Count > 2, showArrival: true);

            return _auditSurgeGo;
        }

        /// <summary>
        /// 第二幕「总倍率核爆 → 灵宠卡槽能量灌注」光脉：从战场中央总倍率计向下发射同色流光脉冲直入每张即将出招的灵宠卡槽，
        /// 直观建立「转珠连击总倍率 → 各灵宠面板实伤暴涨」的强视觉因果链！
        /// </summary>
        public void LaunchMultiplierInfusionPulses(
            Vector2 sourceCenter750,
            IReadOnlyList<(int petIndex, Vector2 slotPos750, string element)> targets,
            float animSpeed = 1f)
        {
            if (_fxLayerRt == null || _host == null || targets == null || targets.Count == 0) return;
            float speed = Mathf.Max(0.5f, animSpeed);
            for (int i = 0; i < targets.Count; i++)
            {
                var tgt = targets[i];
                var ringProf = ElementalVfxCatalog.EnhancedOrbRingOf(tgt.element);
                Color glowCol = UiTheme.Hex(ringProf.SurgeGlowHex);
                Color ringCol = UiTheme.Hex(ringProf.RingHex);
                var cometSp = AssetLoader.LoadSpriteSync(ringProf.CometSpritePath)
                    ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_comet.png");
                var burstSp = AssetLoader.LoadSpriteSync(ringProf.BurstSpritePath)
                    ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/fx_star_surge_burst.png");
                float curveDx = (tgt.slotPos750.x - sourceCenter750.x) * 0.24f;
                _host.StartCoroutine(FlyElementSurgeCometRoutine(
                    sourceCenter750, tgt.slotPos750, cometSp, burstSp, glowCol, ringCol,
                    cometW750: 132f, cometH750: 76f,
                    curveOffsetX: curveDx,
                    dur: 0.22f / speed,
                    delay: i * 0.024f / speed,
                    impactBurstSz: 118f,
                    onImpact: null));
            }
        }

        /// <summary>
        /// 四阶受击层次专属光学爆裂（2=克制/高连元素冲击环 + 星闪，3=暴击双层炽金冲击环 + 旋转放射星芒），
        /// 让普通命中、克制强击、暴击核爆的视觉重量感一目了然！
        /// </summary>
        public void SpawnImpactHierarchyVfx(Vector2 pos750, string element, int tier)
        {
            if (_fxLayerRt == null || tier < 2) return;
            var addMat = BattleMaterials.Additive;
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            bool mega = tier >= 3;

            var ring = RentFxImage("HitTierRing", new Color(elCol.r, elCol.g, elCol.b, mega ? 0.94f : 0.78f),
                BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
            var rrt = (RectTransform)ring.transform;
            float ringSz = mega ? 218f : 156f;
            _L.SetCenter(rrt, pos750.x, pos750.y, ringSz, ringSz);
            _tweens.PlayFadeExpand(ring, _fxPool, 0.24f, mega ? 1.72f : 1.38f, mega ? 0.32f : 0.24f);

            if (mega)
            {
                var coreRing = RentFxImage("HitTierCoreRing", new Color(1f, 0.94f, 0.62f, 0.96f),
                    BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
                var crt = (RectTransform)coreRing.transform;
                _L.SetCenter(crt, pos750.x, pos750.y, 152f, 152f);
                _tweens.PlayFadeExpand(coreRing, _fxPool, 0.18f, 1.48f, 0.26f);

                if (_raysSp != null)
                {
                    var rays = RentFxImage("HitTierRays", new Color(1f, 0.88f, 0.44f, 0.68f), _raysSp, addMat, preserveAspect: false);
                    var rayRt = (RectTransform)rays.transform;
                    _L.SetCenter(rayRt, pos750.x, pos750.y, 260f, 260f);
                    _tweens.PlayFadeExpand(rays, _fxPool, 0.32f, 1.42f, 0.34f, 52f);
                }
            }

            if (_starFlareSp != null)
            {
                Color flareCol = mega ? new Color(1f, 0.96f, 0.72f, 0.96f) : Color.Lerp(elCol, Color.white, 0.45f);
                var flare = RentFxImage("HitTierFlare", flareCol, _starFlareSp, addMat, preserveAspect: false);
                var frt = (RectTransform)flare.transform;
                float fsz = mega ? 248f : 168f;
                _L.SetCenter(frt, pos750.x, pos750.y, fsz, fsz);
                frt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 45f));
                _tweens.PlayFadeExpand(flare, _fxPool, 0.30f, mega ? 1.50f : 1.24f, mega ? 0.30f : 0.22f, 42f);
            }
        }

        /// <summary>
        /// 5+珠全体群攻清扫光波特效：多目标波次触发群攻时，从主目标横扫全敌方阵列的明亮属性光弧与涟漪，
        /// 让玩家一眼看懂「5珠触发了全体群攻」而不是莫名弹出一堆数字！
        /// </summary>
        public void PlayMassAttackSweepVfx(Vector2 primaryPos750, IReadOnlyList<Vector2> extraTargets750, string element, float animSpeed = 1f)
        {
            if (_fxLayerRt == null || extraTargets750 == null || extraTargets750.Count == 0) return;
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            var addMat = BattleMaterials.Additive;
            var beamSp = _tacticalBeamSp ?? AssetLoader.LoadSpriteSync(ElementalVfxCatalog.TacticalBeamSpritePath);
            float speed = Mathf.Max(0.5f, animSpeed);

            // 主目标爆开广域群攻扩散波环
            var sweepRing = RentFxImage("MassSweepRing", new Color(elCol.r, elCol.g, elCol.b, 0.88f),
                BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
            _L.SetCenter((RectTransform)sweepRing.transform, primaryPos750.x, primaryPos750.y, 180f, 180f);
            _tweens.PlayFadeExpand(sweepRing, _fxPool, 0.35f, 2.15f, 0.32f / speed);

            for (int i = 0; i < extraTargets750.Count; i++)
            {
                Vector2 dst = extraTargets750[i];
                Vector2 delta = dst - primaryPos750;
                float dist = Mathf.Max(48f, delta.magnitude);
                float deg = -Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                SpawnTacticalBeam(beamSp, (primaryPos750 + dst) * 0.5f, dist + 44f, 64f, deg, elCol, 0.34f / speed);
                BurstElement(dst.x, dst.y, element, 8, 280f, 17f, 0.36f);
            }
        }

        /// <summary>
        /// 单敌阶梯瀑布调度（Tier-0 纯净聚焦队列）：
        /// 实机逐拍战斗中，新一击携灵宠头像徽章稳居怪物正中 C 位，上一拍柔和上浮 +114px 并优雅淡出，
        /// 杜绝 2~3 个无归属数字堆在怪物身上让玩家摸不着头脑；同帧压测态仍保留干净 2 阶防重叠展示！
        /// </summary>
        private void NudgePreviousSingleEnemyHitsUpward()
        {
            var seenPairs = new List<int>(8);
            var itemRank = new Dictionary<DmgFloatItem, int>(16);
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                var f = _floats[i];
                if (f.Lane != FloatLane.EnemyHit || f.PersistUntilDone) continue;
                if (f.T >= f.Motion.FadeStart) continue;
                int rank;
                if (f.PairId > 0)
                {
                    int idx = seenPairs.IndexOf(f.PairId);
                    if (idx < 0)
                    {
                        idx = seenPairs.Count;
                        seenPairs.Add(f.PairId);
                    }
                    rank = idx;
                }
                else
                {
                    rank = seenPairs.Count;
                    seenPairs.Add(-(i + 1));
                }
                itemRank[f] = rank;
            }

            foreach (var kv in itemRank)
            {
                var f = kv.Key;
                int rank = kv.Value;
                bool sameFrameBurst = f.T < 2f;
                if (rank >= 1)
                {
                    // 更旧拍立刻收尾离场，单敌战局绝不同时滞留 3 个数字糊成一团！
                    f.T = Mathf.Max(f.T, f.Motion.LifeFrames - 1f);
                    f.LadderTargetLiftY750 = Mathf.Min(220f, f.LadderTargetLiftY750 + 114f);
                    f.LadderScaleMul = Mathf.Min(f.LadderScaleMul, 0.70f);
                    f.LadderAlphaMul = 0f;
                }
                else if (sameFrameBurst)
                {
                    // 同帧并发压测（如巡检 27 号镜头）：保留上浮 114px 干净双阶排布
                    f.LadderTargetLiftY750 = Mathf.Max(f.LadderTargetLiftY750, 114f);
                    f.LadderScaleMul = Mathf.Min(f.LadderScaleMul, 0.80f);
                    f.LadderAlphaMul = Mathf.Min(f.LadderAlphaMul, 0.82f);
                    f.LadderLiftY750 = f.LadderTargetLiftY750;
                }
                else
                {
                    // 实机一宠一拍：下一只宠落伤瞬间，前一只宠的数字优雅上浮让位并进入丝滑淡出，焦点 100% 锁定当前攻击宠！
                    f.LadderTargetLiftY750 = Mathf.Max(f.LadderTargetLiftY750, 114f);
                    f.LadderScaleMul = Mathf.Min(f.LadderScaleMul, 0.74f);
                    f.LadderAlphaMul = Mathf.Min(f.LadderAlphaMul, 0.48f);
                    if (f.T < f.Motion.FadeStart) f.T = f.Motion.FadeStart;
                }
            }
        }

        // ════════════ 帧驱动伤害飘字（Tier-0 灵宠头像归属 + 清晰阶梯聚焦 + 2D 防重叠调度 + 宠物槽专属雕刻微匾） ════════════

        public void SpawnEnemyHitDamage(
            float enemyX750, float enemyY750, string element, int damage,
            bool isCrit, int counter, int orderIdx, int hitCount,
            bool minor = false, bool skill = false, int combo = 1, bool isMultiEnemy = false,
            bool voided = false, bool pierced = false, bool isSubElement = false,
            string petAvatarPath = null, bool isMassAttack = false, bool isMassSecondary = false)
        {
            if (damage <= 0) return;
            EnforceTransientConcurrencyCap();
            if (!isMultiEnemy && !minor)
            {
                NudgePreviousSingleEnemyHitsUpward();
            }

            CombatFloatLayoutSolver.ComputeEnemyHitDesiredSlot(
                enemyX750, enemyY750, orderIdx, hitCount, skill, isMultiEnemy,
                out float desiredX, out float desiredY, out float arcDx750);
            if (!isMultiEnemy && !minor)
            {
                // 单敌统一在怪物胸腹正中黄金落点起跳，旧拍上浮 +114px 让位，保证大号数字与灵宠头像徽章 100% 零碰触！
                desiredX = Mathf.Clamp(enemyX750 - 38f + ((orderIdx % 2 == 0) ? -10f : 10f), 468f, 568f);
                desiredY = Mathf.Clamp(enemyY750 + 32f, _L.EnemyAreaTop + 196f, _L.HeroBarY - 96f);
                arcDx750 = (orderIdx % 2 == 0) ? -4f : 4f;
            }
            else if (isMultiEnemy)
            {
                // 多目标波次：每个数字紧贴对应目标怪物正上方，绝不混在一起变成一团来历不明的数字！
                desiredX = Mathf.Clamp(enemyX750, 356f, BattleLayoutMetrics.LogicW - 64f);
                desiredY = Mathf.Clamp(enemyY750 - 26f, _L.EnemyAreaTop + 108f, _L.HeroBarY - 88f);
                arcDx750 = 0f;
            }

            var (elFill, elStroke) = BattleLayoutMetrics.DamageFloatColorForElement(element);
            bool bigCrit = isCrit && !minor && !voided;
            bool isResist = counter < 0 && !voided;
            float comboSurge = minor ? 1f : Mathf.Lerp(1f, 1.08f, Mathf.Clamp01((combo - 3) / 8f));
            // 四阶清晰字号层次（抵抗 0.90 / 普攻 1.00 / 克制 1.10 / 暴击 1.14；群体副目标 0.86 保持多怪清爽不拥挤）
            float semanticScale = voided
                ? 0.88f
                : (isMassSecondary ? 0.86f
                : (isResist ? 0.90f : (isSubElement ? 0.94f : (bigCrit ? 1.10f : (counter > 0 ? 1.08f : 1.02f)))));
            Color fill = voided
                ? UiTheme.Hex(0xC6D8E8)
                : (isResist ? Color.Lerp(elFill, UiTheme.Hex(0x9BB4CC), 0.55f) : elFill);
            Color stroke = voided ? UiTheme.Hex(0x1C2B3A) : elStroke;
            Color? digitTint = voided
                ? UiTheme.Hex(0xBFD2E4)
                : (isResist ? UiTheme.Hex(0xAEC4DA) : (Color?)null);

            float font750 = (minor ? (skill ? 25f : 23f) : (bigCrit ? 36f : (counter > 0 ? 32f : 29f))) * comboSurge * semanticScale;
            float baseScale = (skill ? (minor ? 0.96f : 1.04f) : 1.00f) * comboSurge * semanticScale;
            var motion = (minor || voided) ? MotionMinor : (bigCrit || combo >= 6 ? MotionEnemyHitCrit : MotionEnemyHitMain);
            // 0ms 精准受击同步：弹道命中 → 受击微顿帧 + 爆闪 + 扣血 + 飘字同帧爆发，绝不人为延迟脱节！
            float delayFrames = 0f;

            string numStr = damage.ToString("N0");
            // 顶级清晰铁律：保留原属性雕刻色 + 左侧「灵宠头像圆徽 + 属性灵珠」直明归属 + 外圈金芒与金色「!」，四阶字高层次分明！
            string style = ElementDmgStyle(element);
            if (bigCrit) numStr += "!";
            float rawDigitH = minor
                ? (skill ? 36f : 32f)
                : (isMassSecondary ? 44f
                : (bigCrit ? (numStr.Length >= 6 ? 56f : 62f) : (counter > 0 ? 54f : (isResist || voided ? 44f : 50f))));
            float digitH750 = rawDigitH * Mathf.Lerp(1f, 1.05f, Mathf.Clamp01((combo - 3) / 7f));

            bool explicitMassTag = isMassAttack && !isMassSecondary && !minor && !voided && !pierced;
            bool explicitSubTag = isSubElement && !isMassSecondary && !minor && !voided && !pierced;
            bool useSculptedBadge = !minor && !voided && !pierced && !isMassSecondary && !explicitMassTag && !explicitSubTag && (counter == 1 || bigCrit);
            bool usePillBadge = !minor && !isMassSecondary && (voided || pierced || isResist || explicitMassTag || explicitSubTag);
            bool hasBadge = useSculptedBadge || usePillBadge;
            float badgeH = usePillBadge ? 30f : (bigCrit ? 26f : 24f);
            float topReserve = hasBadge ? (badgeH * baseScale * 1.18f + 12f) : 0f;
            int pairId = hasBadge ? _nextPairId++ : 0;

            string avatarForBadge = (!minor && !isMassSecondary) ? petAvatarPath : null;
            float rowW750 = PushSculptedNumber(
                style, numStr, desiredX, desiredY, digitH750, baseScale, motion, delayFrames,
                bigCrit || combo >= 6, persist: false,
                out Vector2 placedNumPos, out float placedScale,
                isTurnTotal: false, lane: FloatLane.EnemyHit, arcDx750: arcDx750,
                pairId: pairId, extraTopReserve750: topReserve, digitTint: digitTint,
                leadingElementOrb: !minor ? element : null,
                addCritBackGlow: bigCrit,
                anchorRightHalf: !isMultiEnemy,
                leadingPetAvatarPath: avatarForBadge);
            if (rowW750 <= 0f)
            {
                var txt = PushFloat(numStr, desiredX, desiredY, font750, fill, stroke,
                    counter == 1 && !minor ? 3.2f : 2.6f, baseScale, motion, delayFrames,
                    bigCrit || combo >= 6, persist: false, out placedNumPos, out placedScale,
                    isTurnTotal: false, lane: FloatLane.EnemyHit, withBackingRibbon: false,
                    arcDx750: arcDx750, pairId: pairId);
                rowW750 = txt != null ? (txt.preferredWidth / Mathf.Max(0.1f, _L.Scale)) : 104f;
            }

            if (!minor && !voided && !isResist && (bigCrit || combo >= 4 || skill))
            {
                SpawnUpperStageDamageBurst(placedNumPos, bigCrit ? UiTheme.Hex(0xFFD84A) : elFill, bigCrit || combo >= 7);
            }

            if (useSculptedBadge)
            {
                string badgeName = (bigCrit && counter == 1) ? "badge_crit_counter" : (counter == 1 ? "badge_counter" : "badge_crit");
                float badgeX = placedNumPos.x + Mathf.Min(rowW750 * placedScale * 0.10f, 18f);
                float badgeY = placedNumPos.y - digitH750 * placedScale * 0.56f - badgeH * placedScale * 0.48f;
                PushSculptedBadge(
                    badgeName, badgeX, badgeY, badgeH, placedScale, motion, delayFrames,
                    false, persist: false, isTurnTotal: false,
                    lane: FloatLane.EnemyHit, arcDx750: arcDx750, pairId: pairId, resolveOverlap: false);
            }
            else if (usePillBadge)
            {
                string tagText;
                Color tagBg, tagRim, tagTxt;
                if (voided)
                {
                    tagText = "无效盾";
                    tagBg = UiTheme.Hex(0x16222E, 0.94f); tagRim = UiTheme.Hex(0xB4CAE0, 0.96f); tagTxt = UiTheme.Hex(0xE8F4FF);
                }
                else if (pierced)
                {
                    tagText = bigCrit ? "贯通·暴击!" : (counter == 1 ? "贯通·克制!" : "贯通破盾!");
                    tagBg = UiTheme.Hex(0x2E1442, 0.96f); tagRim = UiTheme.Hex(0xF0A8FF, 0.98f); tagTxt = UiTheme.Hex(0xFFF0BE);
                }
                else if (explicitMassTag)
                {
                    tagText = bigCrit ? "群攻·暴击!" : (counter == 1 ? "群攻·克制!" : (isResist ? "群攻·抵抗" : "全体群攻"));
                    tagBg = UiTheme.Hex(0x2C1808, 0.95f); tagRim = UiTheme.Hex(0xFFBE5A, 0.98f); tagTxt = UiTheme.Hex(0xFFF5CE);
                }
                else if (explicitSubTag)
                {
                    tagText = bigCrit ? "副属·暴击!" : (counter == 1 ? "副属·克制!" : (isResist ? "副属·抵抗" : "副属追击"));
                    tagBg = UiTheme.Hex(0x102230, 0.94f); tagRim = Color.Lerp(elFill, UiTheme.Hex(0xFFE688), 0.35f); tagTxt = UiTheme.Hex(0xF4FBFF);
                }
                else
                {
                    tagText = "抵抗";
                    tagBg = UiTheme.Hex(0x162433, 0.92f); tagRim = UiTheme.Hex(0x7DA2C6, 0.94f); tagTxt = UiTheme.Hex(0xCCE0F4);
                }
                float badgeY = placedNumPos.y - digitH750 * placedScale * 0.56f - badgeH * placedScale * 0.48f;
                PushSemanticPillBadge(
                    tagText, placedNumPos.x, badgeY, tagBg, tagRim, tagTxt,
                    placedScale, motion, delayFrames, pairId, arcDx750);
            }
            if (bigCrit || (!voided && !isResist && combo >= 7)) ShakeLight();
        }

        public void ShowTurnTotalDamage(
            int total, int combo, int hitCount, float x750, float y750, int enemyMaxHp,
            IReadOnlyList<TurnPetDamageSummary> petSummaries,
            string causalBreakdown = null,
            bool animateRoll = true,
            bool showPetSlotRecap = true)
        {
            if (total <= 0) return;
            ClearTurnTotalOnlyAndSoftFadeHits();

            int tier = 0; // 0=normal, 1=mid, 2=high, 3=mega
            if (total >= enemyMaxHp * 0.35f || combo >= 9) tier = 3;
            else if (total >= enemyMaxHp * 0.18f || combo >= 6 || hitCount >= 4) tier = 2;
            else if (hitCount >= 2 || combo >= 3 || total >= enemyMaxHp * 0.08f) tier = 1;

            float[] sizeMuls = { 0.96f, 1.06f, 1.15f, 1.24f };
            float[] tierPops = { 1.00f, 1.05f, 1.10f, 1.16f };
            Color[] fills = { UiTheme.Hex(0xFFE878), UiTheme.Hex(0xFFC44D), UiTheme.Hex(0xFF7A45), UiTheme.Hex(0xFFF6D6) };
            Color[] strokes = { UiTheme.Hex(0x4A2606), UiTheme.Hex(0x521F06), UiTheme.Hex(0x4D0A10), UiTheme.Hex(0x8C1036) };

            float baseScale = tierPops[tier];
            float numH750 = 70f * sizeMuls[tier];

            if (tier == 3) ShakeHeavy();
            else if (tier == 2) ShakeMedium();
            else if (tier == 1) ShakeLight();

            // 正中心落位战区轴线（X=375，垂直正中，与 PAD 居中总倍率共享同一视觉焦点轴！）
            float centerX = BattleLayoutMetrics.LogicW * 0.5f;
            float centerY = Mathf.Clamp(Mathf.Lerp(_L.EnemyAreaTop, _L.HeroBarY, 0.50f), _L.EnemyAreaTop + 110f, _L.HeroBarY - 132f);
            int totalPairId = _nextPairId++;

            string totalStyle = tier >= 2 ? "crit" : "total";
            bool doRoll = animateRoll && total >= 20;
            int initialDisplayVal = doRoll ? Mathf.Max(1, Mathf.RoundToInt(total * 0.32f)) : total;

            Vector2 placedTotalPos;
            float placedTotalScale;
            if (PushSculptedNumber(totalStyle, initialDisplayVal.ToString("N0"), centerX, centerY, numH750, baseScale,
                    MotionTurnTotal, 0f, tier >= 1, persist: true, out placedTotalPos, out placedTotalScale,
                    isTurnTotal: true, lane: FloatLane.TurnTotal, arcDx750: 0f, pairId: totalPairId, extraTopReserve750: 54f,
                    odometerTarget: doRoll ? total : 0, odometerFrom: initialDisplayVal, odometerDurSec: doRoll ? 0.26f : 0f) <= 0f)
            {
                PushFloat(total.ToString("N0"), centerX, centerY, 42f * sizeMuls[tier], fills[tier], strokes[tier], 3.4f,
                    baseScale, MotionTurnTotal, 0f, tier >= 1, persist: true, out placedTotalPos, out placedTotalScale,
                    isTurnTotal: true, lane: FloatLane.TurnTotal, withBackingRibbon: false, pairId: totalPairId);
            }

            // 上板区总伤害爆发星芒 + 双层冲击环 + 飞溅金屑（连击越高越炸裂！）
            SpawnTurnTotalExplosion(placedTotalPos, tier);

            float tightY = placedTotalPos.y - (numH750 * placedTotalScale * 0.52f + 24f);
            float captionY = Mathf.Max(_L.EnemyAreaTop + 26f, tightY);
            if (!PushSculptedBadge("badge_total", placedTotalPos.x, captionY, 38f * Mathf.Lerp(1f, 1.15f, tier / 3f), placedTotalScale,
                    MotionTurnTotal, 0f, false, persist: true, isTurnTotal: true, lane: FloatLane.TurnTotal, pairId: totalPairId, resolveOverlap: false))
            {
                PushFloat("总伤害", placedTotalPos.x, captionY, 24f, UiTheme.Hex(0xFFF2C8), strokes[tier], 2.5f,
                    placedTotalScale, MotionTurnTotal, 0f, false, persist: true, out _, out _,
                    isTurnTotal: true, lane: FloatLane.TurnTotal, withBackingRibbon: false, pairId: totalPairId);
            }

            // 极简短标（严格控在 10 字以内稳居中央开阔走廊，彻底删除 38 字横穿全屏压灵宠的长公式串！）
            string gradeTag = combo >= 10 ? "天元破界"
                : (combo >= 7 ? "神技连破" : (combo >= 5 ? "妙手连击" : ""));
            string shortSub = !string.IsNullOrEmpty(gradeTag)
                ? $"{combo}连 · {gradeTag}"
                : (combo >= 2 ? $"{combo}连击" : null);
            if (!string.IsNullOrEmpty(shortSub))
            {
                float subY = Mathf.Min(_L.HeroBarY - 66f, placedTotalPos.y + numH750 * placedTotalScale * 0.50f + 22f);
                PushFloat(
                    shortSub, placedTotalPos.x, subY, 24f,
                    tier >= 2 ? UiTheme.Hex(0xFFF2B2) : UiTheme.Hex(0xE8FFF6),
                    UiTheme.Hex(0x091118), 2.5f,
                    baseScale: 0.98f,
                    motion: MotionTurnTotal,
                    delayFrames: 0f,
                    isCrit: false,
                    persist: true,
                    out _, out _,
                    isTurnTotal: true,
                    lane: FloatLane.TurnTotal,
                    withBackingRibbon: false,
                    arcDx750: 0f,
                    pairId: totalPairId);
            }

            if (showPetSlotRecap && petSummaries != null)
            {
                for (int i = 0; i < petSummaries.Count; i++)
                {
                    var p = petSummaries[i];
                    if (p.Damage <= 0) continue;
                    PushPetSlotDamagePlaque(p, delayFrames: i * 2.0f);
                }
            }
        }

        private void SpawnUpperStageDamageBurst(Vector2 pos750, Color tint, bool mega)
        {
            if (_fxLayerRt == null) return;
            var addMat = BattleMaterials.Additive;
            var ring = RentFxImage("DmgBurstRing", new Color(tint.r, tint.g, tint.b, mega ? 0.92f : 0.72f), BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
            var rrt = (RectTransform)ring.transform;
            float sz = mega ? 176f : 124f;
            _L.SetCenter(rrt, pos750.x, pos750.y, sz, sz);
            _tweens.PlayFadeExpand(ring, _fxPool, 0.25f, mega ? 1.65f : 1.32f, mega ? 0.30f : 0.22f);

            var flareSp = _starFlareSp;
            if (flareSp != null)
            {
                var flare = RentFxImage("DmgBurstStar", new Color(1f, 0.96f, 0.76f, mega ? 0.95f : 0.70f), flareSp, addMat, preserveAspect: false);
                var frt = (RectTransform)flare.transform;
                float fsz = mega ? 210f : 145f;
                _L.SetCenter(frt, pos750.x, pos750.y, fsz, fsz);
                frt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 45f));
                _tweens.PlayFadeExpand(flare, _fxPool, 0.32f, mega ? 1.45f : 1.18f, mega ? 0.28f : 0.20f, 38f);
            }
            Burst(pos750.x, pos750.y, tint, count: mega ? 12 : 6, speed: mega ? 420f : 310f, size: mega ? 15f : 12f, life: 0.36f);
        }

        private void SpawnTurnTotalExplosion(Vector2 pos750, int tier)
        {
            if (_fxLayerRt == null) return;
            var addMat = BattleMaterials.Additive;
            Color auraCol = tier >= 3 ? UiTheme.Hex(0xFF9E38) : (tier == 2 ? UiTheme.Hex(0xFFD248) : UiTheme.Hex(0x76F0C4));

            var raysSp = _raysSp;
            if (raysSp != null)
            {
                var rays = RentFxImage("TotalExplosionRays", new Color(auraCol.r, auraCol.g, auraCol.b, 0.55f + tier * 0.13f), raysSp, addMat, preserveAspect: false);
                var rrt = (RectTransform)rays.transform;
                float rsz = 230f + tier * 72f;
                _L.SetCenter(rrt, pos750.x, pos750.y, rsz, rsz);
                _tweens.PlayFadeExpand(rays, _fxPool, 0.35f, 1.38f + tier * 0.12f, 0.42f + tier * 0.08f, 65f);
            }

            var ring = RentFxImage("TotalExplosionRing", new Color(1f, 0.94f, 0.68f, 0.88f), BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
            var ringRt = (RectTransform)ring.transform;
            float ringSz = 168f + tier * 48f;
            _L.SetCenter(ringRt, pos750.x, pos750.y, ringSz, ringSz);
            _tweens.PlayFadeExpand(ring, _fxPool, 0.22f, 1.85f + tier * 0.16f, 0.34f + tier * 0.04f);

            if (tier >= 2)
            {
                var innerRing = RentFxImage("TotalExplosionRing2", new Color(auraCol.r, auraCol.g, auraCol.b, 0.92f), BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
                var irRt = (RectTransform)innerRing.transform;
                _L.SetCenter(irRt, pos750.x, pos750.y, ringSz * 0.85f, ringSz * 0.85f);
                _tweens.PlayFadeExpand(innerRing, _fxPool, 0.18f, 1.48f, 0.28f);
            }
            Burst(pos750.x, pos750.y, auraCol, count: 10 + tier * 5, speed: 380f + tier * 60f, size: 14f + tier * 2f, life: 0.44f);
        }

        public void ShowPetSlotDamageRecap(TurnPetDamageSummary p)
        {
            if (p.Damage <= 0) return;
            PushPetSlotDamagePlaque(p, delayFrames: 0f);
        }

        public void SpawnHeroHitFloat(string text, float x750, float y750, bool shield, bool heavy = false)
        {
            var motion = shield ? MotionHeroShield : (heavy ? MotionHeroHitHeavy : MotionHeroHit);
            float baseScale = shield ? 1.00f : (heavy ? 1.12f : 1.02f);
            float safeY = Mathf.Min(y750, _L.HeroBarY - 62f);
            if (!shield && !string.IsNullOrEmpty(text) && text.StartsWith("-") && text.Length <= 10)
            {
                bool allNum = true;
                for (int k = 1; k < text.Length; k++)
                    if (!char.IsDigit(text[k]) && text[k] != ',') { allNum = false; break; }
                if (allNum && PushSculptedNumber("enemy", text, x750, safeY, heavy ? 50f : 42f, baseScale, motion, 0f, heavy, persist: true,
                        out _, out _, isTurnTotal: false, lane: FloatLane.HeroFeedback) > 0f)
                    return;
            }
            float font750 = shield ? 23f : (heavy ? 28f : 25f);
            Color fill = shield ? UiTheme.Hex(0x8FD4FF) : UiTheme.Hex(0xFF6B6B);
            PushFloat(text, x750, safeY, font750, fill, UiTheme.Hex(0x0B151D), heavy ? 2.6f : 2.2f,
                baseScale, motion, 0f, heavy, persist: true, out _, out _,
                isTurnTotal: false, lane: FloatLane.HeroFeedback, withBackingRibbon: true);
        }

        public void SpawnHeroHealFloat(int amount, float x750, float y750)
        {
            if (amount <= 0) return;
            float safeY = Mathf.Min(y750, _L.HeroBarY - 62f);
            if (PushSculptedNumber("heal", $"+{amount:N0}", x750, safeY, 36f, 1.00f, MotionHeroHeal, 0f, false, persist: true,
                    out _, out _, isTurnTotal: false, lane: FloatLane.HeroFeedback) > 0f)
                return;
            PushFloat($"+{amount:N0}", x750, safeY, 24f, UiTheme.Hex(0x6FD86A), UiTheme.Hex(0x0A2A1E), 2.4f,
                1.00f, MotionHeroHeal, 0f, false, persist: true, out _, out _,
                isTurnTotal: false, lane: FloatLane.HeroFeedback, withBackingRibbon: true);
        }

        public void SpawnHeroDotFloat(int amount, float x750, float y750)
        {
            if (amount <= 0) return;
            float safeY = Mathf.Min(y750, _L.HeroBarY - 62f);
            PushFloat($"毒 -{amount}", x750, safeY, 22f, UiTheme.Hex(0xD492FF), UiTheme.Hex(0x200A34), 2.0f,
                0.96f, MotionHeroDot, 0f, false, persist: true, out _, out _,
                isTurnTotal: false, lane: FloatLane.HeroFeedback, withBackingRibbon: true);
        }

        public void SpawnStatusAnnounceFloat(string text, float x750, float y750, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;
            PushFloat(text, x750, y750, 23f, color, UiTheme.Hex(0x0B141A), 2.2f,
                1.00f, MotionStatusAnnounce, 0f, false, persist: true, out _, out _,
                isTurnTotal: false, lane: FloatLane.Callout, withBackingRibbon: true);
        }

        public void SpawnFloat(string text, float x750, float y750, Color color, float scale = 1f)
        {
            if (string.IsNullOrEmpty(text)) return;
            float clampedScale = Mathf.Clamp(scale, 0.88f, 1.10f);
            FloatLane lane = (y750 >= _L.HeroBarY - 76f && y750 < _L.BoardY) ? FloatLane.HeroFeedback : FloatLane.Callout;
            // 无框清爽描边战报飘字（告别黑底粗边框胶囊堆砌感！）
            PushFloat(text, x750, y750, 22f, color, UiTheme.Hex(0x091118), 2.6f,
                clampedScale, MotionCallout, 0f, false, persist: false, out _, out _,
                isTurnTotal: false, lane: lane, withBackingRibbon: false);
        }

        private void SpawnOrbMicroFloat(string text, float x750, float y750, Color color, float scale = 0.92f)
        {
            if (string.IsNullOrEmpty(text)) return;
            PushFloat(text, x750, y750, 22f, color, UiTheme.Hex(0x1A1004), 2.0f,
                scale, MotionHeroHeal, 0f, false, persist: false, out _, out _,
                isTurnTotal: false, lane: FloatLane.OrbMicro, withBackingRibbon: false);
        }

        private static float EstimateSettledOffsetY750(DmgMotionPreset m)
        {
            float s2 = BattleLayoutMetrics.LogicW / 375f;
            float peakUp = m.RiseDist * s2;
            float settleUp = (m.ReturnFrames > 0f ? (m.ReboundFrames > 0f ? m.ReboundTo : m.ReturnTo) : m.RiseDist) * s2;
            // 取峰值上升与稳态悬停的包络中点，确保峰值帧与稳态帧双双零擦边
            return -0.5f * (peakUp + settleUp);
        }

        private static float EstimateEnvelopeExtraHalfH750(DmgMotionPreset m)
        {
            float s2 = BattleLayoutMetrics.LogicW / 375f;
            float peakUp = m.RiseDist * s2;
            float settleUp = (m.ReturnFrames > 0f ? (m.ReboundFrames > 0f ? m.ReboundTo : m.ReturnTo) : m.RiseDist) * s2;
            return Mathf.Abs(peakUp - settleUp) * 0.5f;
        }

        private void EnforceTransientConcurrencyCap()
        {
            int activeTransient = 0;
            for (int i = 0; i < _floats.Count; i++)
            {
                var f = _floats[i];
                if (!f.PersistUntilDone && f.Lane == FloatLane.EnemyHit) activeTransient++;
            }
            if (activeTransient < MaxConcurrentTransientFloats) return;

            // 高频满屏连射时温和加速最早的非暴击数字淡出，保持屏幕爽感饱满而不糊屏
            int toFade = activeTransient - MaxConcurrentTransientFloats + 2;
            for (int i = 0; i < _floats.Count && toFade > 0; i++)
            {
                var f = _floats[i];
                if (f.PersistUntilDone || f.Lane != FloatLane.EnemyHit) continue;
                if (f.T < f.Motion.FadeStart)
                {
                    f.T = f.Motion.FadeStart;
                    toFade--;
                }
            }
        }

        private void GetLaneBounds750(FloatLane lane, out float minX, out float maxX, out float minY, out float maxY)
        {
            minX = 16f;
            maxX = BattleLayoutMetrics.LogicW - 16f;
            switch (lane)
            {
                case FloatLane.HeroFeedback:
                    // 专属己方反馈走廊：稳居血条与状态胶囊正上方，与中上敌伤喷泉分区互不侵入
                    minY = Mathf.Max(_L.EnemyAreaTop + 140f, _L.HeroBarY - 118f);
                    maxY = _L.HeroBarY - 46f;
                    break;
                case FloatLane.OrbMicro:
                    minY = _L.BoardY + 12f;
                    maxY = _L.LogicH - 18f;
                    break;
                case FloatLane.PetSlotRecap:
                    minY = _L.HeroBarY + _L.HeroHpBarHeightVal + 4f;
                    maxY = _L.BoardY - 12f;
                    break;
                case FloatLane.TurnTotal:
                    minY = _L.EnemyAreaTop + 56f;
                    maxY = _L.HeroBarY - 80f;
                    break;
                case FloatLane.Callout:
                    // 避让血条下方无框敌情微行（SpriteZoneTop + 34），并与下方 EnemyHit 伤害区拉出垂直净空！
                    minY = _L.EnemyAreaTop + 38f;
                    maxY = _L.HeroBarY - 62f;
                    break;
                default: // EnemyHit：中上战区开阔天幕，避让顶部敌情微行与 Callout 公告带，底部留足己方回血/盾挡走廊
                    minY = _L.EnemyAreaTop + 58f;
                    maxY = _L.HeroBarY - 82f;
                    break;
            }
            if (maxY < minY + 36f) maxY = minY + 36f;
        }

        private List<FloatRect> CollectActiveFloatRects(FloatLane incomingLane, int ignorePairId = 0)
        {
            var list = new List<FloatRect>(_floats.Count + 2);
            for (int i = 0; i < _floats.Count; i++)
            {
                var f = _floats[i];
                if (f.Rt == null) continue;
                if (ignorePairId > 0 && f.PairId == ignorePairId) continue;
                // 已经进入后半段淡隐的飘字不再占用空间
                float fadeLen = Mathf.Max(1f, f.Motion.LifeFrames - f.Motion.FadeStart);
                if (f.T > f.Motion.FadeStart + fadeLen * 0.45f) continue;

                bool sameDomain = (incomingLane == FloatLane.PetSlotRecap)
                    ? (f.Lane == FloatLane.PetSlotRecap)
                    : (f.Lane != FloatLane.PetSlotRecap);
                if (!sameDomain) continue;

                float restX = f.BaseX750 + f.ArcDx750 * 0.72f;
                float restY = f.BaseY750 + f.SettleOffsetY750 - f.LadderTargetLiftY750;
                float envExtraH = EstimateEnvelopeExtraHalfH750(f.Motion);
                list.Add(new FloatRect(restX, restY, f.SettleHalfW750 * f.LadderScaleMul, (f.SettleHalfH750 + envExtraH) * f.LadderScaleMul, f.Lane, f.SlotIndex, f.PairId));
            }

            // 为顶部血条下沿左侧敌方状态徽标（盾/破防图标）精准预留禁区，避免压盖又不浪费右侧开阔空间
            if (incomingLane == FloatLane.EnemyHit || incomingLane == FloatLane.Callout)
            {
                list.Add(new FloatRect(_L.EnemyStatusIconX + 30f, _L.EnemyStatusIconY + 4f, 52f, 24f, FloatLane.Callout, -1, 0));
            }
            // 为己方血条上沿左侧「十字铁壁/增伤」状态胶囊预留禁区，彻底杜绝回血飘字压盖状态胶囊
            if (incomingLane == FloatLane.HeroFeedback || incomingLane == FloatLane.Callout)
            {
                list.Add(new FloatRect(160f, _L.HeroBarY - 22f, 148f, 22f, FloatLane.Callout, -1, 0));
            }
            return list;
        }

        /// <summary>
        /// 宠物头像区专属「雕刻数字微匾」：
        /// - 单槽同位自动顶替，绝不双重叠压；
        /// - 宽度数学锁死在单槽步距以内（峰值帧依然零串槽），严格避让英雄血条与右下角 Lv 胶囊；
        /// - 半透明墨玉雕金底托 + 元素辉光，在任意宠物立绘上保持 ≥12:1 极致锐利可读性。
        /// </summary>
        private void PushPetSlotDamagePlaque(TurnPetDamageSummary p, float delayFrames = 0f)
        {
            if (_floatLayerRt == null || p.Damage <= 0) return;

            int slotKey = p.SlotIndex >= 0 ? p.SlotIndex : Mathf.RoundToInt(p.SlotX750 / 100f);
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                if (_floats[i].Lane == FloatLane.PetSlotRecap && _floats[i].SlotIndex == slotKey)
                {
                    if (_floats[i].Rt != null) UnityEngine.Object.Destroy(_floats[i].Rt.gameObject);
                    _floats.RemoveAt(i);
                }
            }

            string formatted = CombatFloatLayoutSolver.FormatPetSlotDamage(p.Damage, out bool useSculpted);
            if (string.IsNullOrEmpty(formatted)) return;

            var (elFill, elStroke) = BattleLayoutMetrics.DamageFloatColorForElement(p.Element);
            string pStyle = p.IsCrit ? "crit" : ElementDmgStyle(p.Element);

            List<Sprite> sprites = null;
            List<float> widths = null;
            float baseDigitH = p.IsCrit ? 32f : 29f;
            const float overlapRatio = 0.11f;
            float rawW = 0f;
            float rawH = baseDigitH;

            if (useSculpted)
            {
                sprites = new List<Sprite>(formatted.Length);
                widths = new List<float>(formatted.Length);
                bool allLoaded = true;
                for (int i = 0; i < formatted.Length; i++)
                {
                    char ch = formatted[i];
                    string tag = (ch >= '0' && ch <= '9') ? ch.ToString() : null;
                    var sp = tag != null ? LoadSculptedSprite($"dmg_{pStyle}_{tag}") : null;
                    if (sp == null) { allLoaded = false; break; }
                    float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 0.68f;
                    float gw = baseDigitH * aspect;
                    sprites.Add(sp);
                    widths.Add(gw);
                    rawW += (i == 0) ? gw : gw * (1f - overlapRatio);
                }
                if (!allLoaded)
                {
                    useSculpted = false;
                    sprites = null;
                }
            }

            Text fallbackProbe = null;
            if (!useSculpted)
            {
                fallbackProbe = UiKit.CreateText("Probe", _floatLayerRt, formatted, _L.FontPx(22f),
                    p.IsCrit ? UiTheme.Hex(0xFFF6C2) : elFill, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                fallbackProbe.horizontalOverflow = HorizontalWrapMode.Overflow;
                rawW = Mathf.Max(46f, fallbackProbe.preferredWidth / Mathf.Max(0.1f, _L.Scale) + 6f);
                rawH = 28f;
            }

            float critStarW = p.IsCrit ? 15f : 0f;
            float totalRawContentW = rawW + critStarW;

            var motion = MotionPetSlotRecap;
            float s2 = BattleLayoutMetrics.LogicW / 375f;
            var layout = CombatFloatLayoutSolver.ComputePetSlotRecapLayout(
                p.SlotX750, p.SlotY750, _L.PetSize,
                _L.HeroBarY + _L.HeroHpBarHeightVal,
                totalRawContentW, rawH, motion.PeakScale, motion.RiseDist * s2);

            var rootRt = UiKit.CreateRect($"PetSlotDmg_{slotKey}", _floatLayerRt);
            var cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            _L.SetCenter(rootRt, layout.AnchorX750, layout.AnchorY750, layout.PlaqueW750, layout.PlaqueH750);

            // PAD 级无框羽化暗雾底托（彻底移除实心边框盒，保持雕刻数字锐利的同时不遮灵宠头像质感！）
            Color rimCol = p.IsCrit ? UiTheme.Hex(0xFFD65A, 0.98f) : Color.Lerp(elFill, Color.white, 0.24f);
            var softMist = UiKit.CreateImage("PlaqueMist", rootRt, UiTheme.Hex(0x061016, 0.56f));
            softMist.sprite = UiSprites.SoftGoldHalo();
            UiKit.Stretch((RectTransform)softMist.transform, -6f, -4f, -6f, -4f);

            var innerGlow = UiKit.CreateImage("InnerGlow", rootRt, new Color(rimCol.r, rimCol.g, rimCol.b, p.IsCrit ? 0.26f : 0.16f));
            innerGlow.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) innerGlow.material = BattleMaterials.Additive;
            UiKit.Stretch((RectTransform)innerGlow.transform, -4f, -2f, -4f, -2f);

            float scaledContentW = totalRawContentW * layout.ContentScale;
            float leftEdge = -scaledContentW * 0.5f;

            if (p.IsCrit)
            {
                float starSz = 16f * layout.ContentScale;
                var starSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png");
                var starImg = UiKit.CreateImage("CritStar", rootRt, UiTheme.Hex(0xFFE578));
                starImg.sprite = starSp != null ? starSp : UiSprites.SoftGoldHalo();
                starImg.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)starImg.transform, _L.Px(leftEdge + starSz * 0.45f), _L.Px(1f), _L.Px(starSz * 1.25f), _L.Px(starSz * 1.25f));
                leftEdge += critStarW * layout.ContentScale;
            }

            if (useSculpted && sprites != null)
            {
                float digitH = baseDigitH * layout.ContentScale;
                float cursorX = leftEdge;
                for (int i = 0; i < sprites.Count; i++)
                {
                    float gw = widths[i] * layout.ContentScale;
                    float cx750 = cursorX + gw * 0.5f;
                    var img = UiKit.CreateImage($"D_{i}", rootRt, Color.white);
                    img.sprite = sprites[i];
                    img.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cx750), 0f, _L.Px(gw), _L.Px(digitH));
                    cursorX += gw * (1f - overlapRatio);
                }
            }
            else if (fallbackProbe != null)
            {
                fallbackProbe.name = "CompactVal";
                fallbackProbe.transform.SetParent(rootRt, false);
                UiKit.AddOutline(fallbackProbe, p.IsCrit ? UiTheme.Hex(0x3D1204) : elStroke, 2.0f);
                UiKit.AddShadow(fallbackProbe, new Color(0f, 0f, 0f, 0.55f), 0f, -1.8f);
                var trt = (RectTransform)fallbackProbe.transform;
                float textCenterX = leftEdge + rawW * layout.ContentScale * 0.5f;
                UiKit.AnchorCenter(trt, _L.Px(textCenterX), 0f, _L.Px(rawW), _L.Px(30f));
                trt.localScale = Vector3.one * layout.ContentScale;
            }

            rootRt.localScale = Vector3.one * motion.StartScale;
            cg.alpha = delayFrames > 0f ? 0f : 1f;

            _floats.Add(new DmgFloatItem
            {
                Txt = null,
                Cg = cg,
                Rt = rootRt,
                BaseX750 = layout.AnchorX750,
                BaseY750 = layout.AnchorY750,
                ArcDx750 = 0f,
                HalfW750 = layout.PlaqueW750 * 0.5f,
                HalfH750 = layout.PlaqueH750 * 0.5f,
                SettleHalfW750 = layout.PlaqueW750 * 0.5f * motion.SettleScale,
                SettleHalfH750 = layout.PlaqueH750 * 0.5f * motion.SettleScale,
                SettleOffsetY750 = EstimateSettledOffsetY750(motion),
                BaseScale = 1f,
                Motion = motion,
                DelayFrames = delayFrames,
                T = 0f,
                IsCrit = false,
                PersistUntilDone = true,
                IsTurnTotal = true,
                Lane = FloatLane.PetSlotRecap,
                SlotIndex = slotKey,
                PairId = 0,
                BaseColor = Color.white,
            });
        }

        /// <summary>清空当前场上全部飘字（供实机美学巡检切镜头防前镜残留字叠影）。</summary>
        public void ClearAllFloats()
        {
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                if (_floats[i].Rt != null) UnityEngine.Object.Destroy(_floats[i].Rt.gameObject);
            }
            _floats.Clear();
        }

        /// <summary>清除旧的总伤害横幅，并将仍在场的单次受击飘字自然推进至柔和淡出段（不再粗暴瞬删最后一只宠的伤害数！）。</summary>
        private void ClearTurnTotalOnlyAndSoftFadeHits()
        {
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                var f = _floats[i];
                if (f.IsTurnTotal)
                {
                    if (f.Rt != null) UnityEngine.Object.Destroy(f.Rt.gameObject);
                    _floats.RemoveAt(i);
                }
                else if (!f.PersistUntilDone && f.Lane == FloatLane.EnemyHit)
                {
                    float fadeAnchor = Mathf.Max(f.Motion.SettleFrames, f.Motion.FadeStart);
                    if (f.T < fadeAnchor) f.T = fadeAnchor;
                }
            }
        }

        private void PushSemanticPillBadge(
            string text, float x750, float y750, Color bgCol, Color rimCol, Color txtCol,
            float baseScale, DmgMotionPreset motion, float delayFrames, int pairId, float arcDx750,
            bool isTurnTotal = false, bool persist = false, FloatLane lane = FloatLane.EnemyHit)
        {
            if (_floatLayerRt == null || string.IsNullOrEmpty(text)) return;
            var rootRt = UiKit.CreateRect("DmgSemanticTag", _floatLayerRt);
            var cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            var pill = UiKit.CreatePill("PillBg", rootRt, bgCol, rimCol, 1.6f);
            UiKit.Stretch((RectTransform)pill.transform);
            var lbl = UiKit.CreateText("PillTxt", rootRt, text, _L.FontPx(21f), txtCol, TextAnchor.MiddleCenter, bold: true);
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(lbl, UiTheme.Hex(0x091016), 1.6f);
            UiKit.Stretch((RectTransform)lbl.transform, _L.Px(12f), 0f, _L.Px(12f), 0f);

            float textW750 = lbl.preferredWidth / Mathf.Max(0.1f, _L.Scale);
            float w750 = Mathf.Clamp(textW750 + 26f, 72f, 650f);
            float h750 = 32f;

            ComputeMotionExcursions750(motion, false, out float maxMotionSc, out float maxRise, out float maxDrop, out float maxShakeX);
            var (clampedPos, safeScale) = BattleLayoutMetrics.ClampFloatBounds750(
                x750, y750, w750, h750, baseScale, maxMotionSc,
                maxRise, maxDrop, maxShakeX + Mathf.Abs(arcDx750), _L.TopSafe750, _L.LogicH);

            _L.SetCenter(rootRt, clampedPos.x, clampedPos.y, w750, h750);
            rootRt.localScale = Vector3.one * (safeScale * motion.StartScale);
            cg.alpha = delayFrames > 0f ? 0f : 1f;

            float finalSettle = safeScale * motion.SettleScale;
            _floats.Add(new DmgFloatItem
            {
                Txt = null,
                Cg = cg,
                Rt = rootRt,
                BaseX750 = clampedPos.x,
                BaseY750 = clampedPos.y,
                ArcDx750 = arcDx750,
                HalfW750 = w750 * 0.5f,
                HalfH750 = h750 * 0.5f,
                SettleHalfW750 = w750 * 0.5f * finalSettle,
                SettleHalfH750 = h750 * 0.5f * finalSettle,
                SettleOffsetY750 = EstimateSettledOffsetY750(motion),
                BaseScale = safeScale,
                Motion = motion,
                DelayFrames = delayFrames,
                T = 0f,
                IsCrit = false,
                PersistUntilDone = persist,
                IsTurnTotal = isTurnTotal,
                Lane = lane,
                SlotIndex = -1,
                PairId = pairId,
                BaseColor = Color.white,
            });
        }

        /// <summary>生成剑锋鎏金雕刻精灵数字行（支持左侧「灵宠圆形头像徽章 + 属性珠」直明归属 + 暴击金辉 + 右半场锚定 + 全局 2D 防重叠落点求解，返回逻辑宽度 750）。</summary>
        private float PushSculptedNumber(
            string style, string numStr, float x750, float y750, float height750,
            float baseScale, DmgMotionPreset motion, float delayFrames,
            bool isCrit, bool persist, out Vector2 placedPos750, out float placedBaseScale,
            bool isTurnTotal = false, FloatLane lane = FloatLane.EnemyHit, float arcDx750 = 0f,
            int pairId = 0, float extraTopReserve750 = 0f, Color? digitTint = null,
            string leadingElementOrb = null, bool addCritBackGlow = false, bool anchorRightHalf = false,
            int odometerTarget = 0, int odometerFrom = 0, float odometerDurSec = 0f,
            string leadingPetAvatarPath = null)
        {
            placedPos750 = new Vector2(x750, y750);
            placedBaseScale = baseScale;
            if (_floatLayerRt == null || string.IsNullOrEmpty(numStr)) return 0f;
            var sprites = new List<Sprite>(numStr.Length);
            var widths = new List<float>(numStr.Length);
            float totalW750 = 0f;
            const float overlapRatio = 0.12f;

            Sprite petAvatarSp = !string.IsNullOrEmpty(leadingPetAvatarPath)
                ? AssetLoader.LoadSpriteSync(leadingPetAvatarPath)
                : null;
            Sprite orbSp = !string.IsNullOrEmpty(leadingElementOrb)
                ? AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(leadingElementOrb))
                : null;
            bool showPetMedallion = petAvatarSp != null;
            float medallionSz750 = showPetMedallion ? Mathf.Clamp(height750 * 0.86f, 42f, 50f) : 0f;
            float orbSz750 = (!showPetMedallion && orbSp != null) ? height750 * 0.64f : 0f;
            float leadGap750 = showPetMedallion ? 6f : 4f;
            if (showPetMedallion) totalW750 += medallionSz750 + leadGap750;
            else if (orbSp != null) totalW750 += orbSz750 + leadGap750;

            for (int i = 0; i < numStr.Length; i++)
            {
                char ch = numStr[i];
                string tag;
                if (ch >= '0' && ch <= '9') tag = ch.ToString();
                else if (ch == ',') tag = "comma";
                else if (ch == '!') tag = "bang";
                else if (ch == '+') tag = "plus";
                else if (ch == '-') tag = "minus";
                else return 0f;

                var sp = LoadSculptedSprite($"dmg_{style}_{tag}");
                if (sp == null && tag == "bang") sp = LoadSculptedSprite("dmg_crit_bang");
                if (sp == null) return 0f;
                float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 0.65f;
                float gw = height750 * aspect;
                sprites.Add(sp);
                widths.Add(gw);
                totalW750 += (i == 0) ? gw : gw * (1f - overlapRatio);
            }

            float boxW750 = Mathf.Max(40f, totalW750);
            ComputeMotionExcursions750(motion, isCrit, out float maxMotionSc, out float maxRise, out float maxDrop, out float maxShakeX);

            // 先经全局 2D 防重叠求解器寻位（把震动/水平弧线外扩量及顶冠徽章完整高度计入包络，杜绝徽章压字或挤飞至左侧我方灵宠区！）
            float settleScale = baseScale * motion.SettleScale;
            float settleHalfW = boxW750 * 0.5f * settleScale * 1.06f;
            float settleHalfH = height750 * 0.5f * settleScale + extraTopReserve750 * 0.54f;
            float settleOffsetY = EstimateSettledOffsetY750(motion);
            GetLaneBounds750(lane, out float minX, out float maxX, out float minY, out float maxY);
            float safeMarginX = maxShakeX + Mathf.Abs(arcDx750) * 0.45f;
            if (anchorRightHalf)
            {
                // 单体怪物受击数字（含左侧灵宠头像圆徽）牢牢锚定在中右怪物半场，绝不越界覆盖左侧己方灵宠！
                minX = Mathf.Max(minX, 344f);
            }
            var activeRects = CollectActiveFloatRects(lane, ignorePairId: pairId);

            CombatFloatLayoutSolver.ResolvePlacement(
                x750 + arcDx750 * 0.65f,
                y750 + settleOffsetY - extraTopReserve750 * 0.48f,
                settleHalfW,
                settleHalfH,
                lane,
                minX + safeMarginX,
                maxX - safeMarginX,
                minY + extraTopReserve750 * 0.54f,
                maxY,
                activeRects,
                out float solvedRestX,
                out float solvedRestY,
                padX: 12f,
                padY: 10f,
                ignorePairId: pairId);

            float spawnX = solvedRestX - arcDx750 * 0.65f;
            float spawnY = solvedRestY - settleOffsetY + extraTopReserve750 * 0.48f;

            var (clampedPos, safeScale) = BattleLayoutMetrics.ClampFloatBounds750(
                spawnX, spawnY, boxW750, height750, baseScale, maxMotionSc,
                maxRise, maxDrop, maxShakeX + Mathf.Abs(arcDx750), _L.TopSafe750, _L.LogicH);
            placedPos750 = clampedPos;
            placedBaseScale = safeScale;

            var rootRt = UiKit.CreateRect("DmgSculpted", _floatLayerRt);
            var cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            _L.SetCenter(rootRt, clampedPos.x, clampedPos.y, boxW750, height750);

            if (addCritBackGlow)
            {
                var glowImg = UiKit.CreateImage("CritGlow", rootRt, new Color(1f, 0.84f, 0.28f, 0.48f));
                glowImg.sprite = UiSprites.SoftGoldHalo();
                if (BattleMaterials.Additive != null) glowImg.material = BattleMaterials.Additive;
                UiKit.AnchorCenter((RectTransform)glowImg.transform, 0f, 0f, _L.Px(boxW750 * 1.24f), _L.Px(height750 * 1.48f));
            }

            float cursorX = -totalW750 * 0.5f;
            if (showPetMedallion)
            {
                Color rimCol = !string.IsNullOrEmpty(leadingElementOrb)
                    ? BattleLayoutMetrics.FxElementColor(leadingElementOrb)
                    : UiTheme.Hex(0xFFE082);
                var badgeRing = UiKit.CreateImage("PetAttrRing", rootRt, Color.white);
                badgeRing.sprite = UiSprites.Circle(UiTheme.Hex(0x0A151E, 0.96f), rimCol, 3.0f, 64);
                var ringRt = UiKit.AnchorCenter((RectTransform)badgeRing.transform, _L.Px(cursorX + medallionSz750 * 0.5f), 0f, _L.Px(medallionSz750), _L.Px(medallionSz750));

                var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
                maskGo.transform.SetParent(ringRt, false);
                var maskImg = maskGo.GetComponent<Image>();
                maskImg.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 64);
                maskGo.GetComponent<Mask>().showMaskGraphic = false;
                float insetPx = _L.Px(3.5f);
                UiKit.Stretch((RectTransform)maskGo.transform, insetPx, insetPx, insetPx, insetPx);

                var avImg = UiKit.CreateImage("PetAvatar", maskGo.transform, digitTint ?? Color.white);
                avImg.sprite = petAvatarSp;
                avImg.preserveAspect = true;
                UiKit.Stretch((RectTransform)avImg.transform);

                if (orbSp != null)
                {
                    float miniOrbSz = medallionSz750 * 0.46f;
                    var miniOrb = UiKit.CreateImage("MiniElOrb", ringRt, digitTint ?? Color.white);
                    miniOrb.sprite = orbSp;
                    miniOrb.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)miniOrb.transform,
                        _L.Px(medallionSz750 * 0.34f), -_L.Px(medallionSz750 * 0.32f),
                        _L.Px(miniOrbSz), _L.Px(miniOrbSz));
                }
                cursorX += medallionSz750 + leadGap750;
            }
            else if (orbSp != null)
            {
                var orbImg = UiKit.CreateImage("ElOrb", rootRt, digitTint ?? Color.white);
                orbImg.sprite = orbSp;
                orbImg.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)orbImg.transform, _L.Px(cursorX + orbSz750 * 0.5f), 0f, _L.Px(orbSz750), _L.Px(orbSz750));
                cursorX += orbSz750 + leadGap750;
            }

            Color glyphColor = digitTint ?? Color.white;
            for (int i = 0; i < sprites.Count; i++)
            {
                float gw = widths[i];
                float cx750 = cursorX + gw * 0.5f;
                var img = UiKit.CreateImage($"D_{i}", rootRt, glyphColor);
                img.sprite = sprites[i];
                img.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cx750), 0f, _L.Px(gw), _L.Px(height750));
                cursorX += gw * (1f - overlapRatio);
            }

            rootRt.localScale = Vector3.one * (safeScale * motion.StartScale);
            cg.alpha = delayFrames > 0f ? 0f : 1f;

            float finalSettle = safeScale * motion.SettleScale;
            _floats.Add(new DmgFloatItem
            {
                Txt = null,
                Cg = cg,
                Rt = rootRt,
                BaseX750 = clampedPos.x,
                BaseY750 = clampedPos.y,
                ArcDx750 = arcDx750,
                HalfW750 = boxW750 * 0.5f,
                HalfH750 = height750 * 0.5f,
                SettleHalfW750 = boxW750 * 0.5f * finalSettle * 1.06f,
                SettleHalfH750 = height750 * 0.5f * finalSettle + extraTopReserve750 * 0.54f,
                SettleOffsetY750 = settleOffsetY - extraTopReserve750 * 0.48f,
                BaseScale = safeScale,
                Motion = motion,
                DelayFrames = delayFrames,
                T = 0f,
                IsCrit = isCrit,
                PersistUntilDone = persist,
                IsTurnTotal = isTurnTotal,
                Lane = lane,
                SlotIndex = -1,
                PairId = pairId,
                BaseColor = Color.white,
                OdometerFrom = odometerFrom,
                OdometerTarget = odometerTarget,
                OdometerLastShown = odometerFrom,
                OdometerElapsed = 0f,
                OdometerDur = odometerDurSec,
                OdometerStyle = style,
                OdometerDigitH750 = height750,
            });
            return totalW750;
        }

        private void RebuildSculptedDigitsInPlace(DmgFloatItem f, string numStr)
        {
            if (f?.Rt == null || string.IsNullOrEmpty(numStr) || string.IsNullOrEmpty(f.OdometerStyle)) return;
            var sprites = new List<Sprite>(numStr.Length);
            var widths = new List<float>(numStr.Length);
            float totalW750 = 0f;
            const float overlapRatio = 0.12f;
            for (int i = 0; i < numStr.Length; i++)
            {
                char ch = numStr[i];
                string tag = (ch >= '0' && ch <= '9') ? ch.ToString() : (ch == ',' ? "comma" : null);
                if (tag == null) return;
                var sp = LoadSculptedSprite($"dmg_{f.OdometerStyle}_{tag}");
                if (sp == null) return;
                float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 0.65f;
                float gw = f.OdometerDigitH750 * aspect;
                sprites.Add(sp);
                widths.Add(gw);
                totalW750 += (i == 0) ? gw : gw * (1f - overlapRatio);
            }

            for (int c = f.Rt.childCount - 1; c >= 0; c--)
            {
                UnityEngine.Object.Destroy(f.Rt.GetChild(c).gameObject);
            }
            float boxW750 = Mathf.Max(40f, totalW750);
            f.Rt.sizeDelta = new Vector2(_L.Px(boxW750), _L.Px(f.OdometerDigitH750));
            f.HalfW750 = boxW750 * 0.5f;
            float cursorX = -totalW750 * 0.5f;
            for (int i = 0; i < sprites.Count; i++)
            {
                float gw = widths[i];
                float cx750 = cursorX + gw * 0.5f;
                var img = UiKit.CreateImage($"D_{i}", f.Rt, Color.white);
                img.sprite = sprites[i];
                img.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cx750), 0f, _L.Px(gw), _L.Px(f.OdometerDigitH750));
                cursorX += gw * (1f - overlapRatio);
            }
        }

        private bool PushSculptedBadge(
            string badgeName, float x750, float y750, float height750,
            float baseScale, DmgMotionPreset motion, float delayFrames,
            bool isCrit, bool persist, bool isTurnTotal = false,
            FloatLane lane = FloatLane.EnemyHit, float arcDx750 = 0f, int pairId = 0, bool resolveOverlap = true)
        {
            if (_floatLayerRt == null) return false;
            var sp = LoadSculptedSprite(badgeName);
            if (sp == null) return false;
            float aspect = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 1.5f;
            float w750 = height750 * aspect;

            float spawnX = x750;
            float spawnY = y750;
            float settleOffsetY = EstimateSettledOffsetY750(motion);
            if (resolveOverlap)
            {
                float settleSc = baseScale * motion.SettleScale;
                GetLaneBounds750(lane, out float minX, out float maxX, out float minY, out float maxY);
                var activeRects = CollectActiveFloatRects(lane, ignorePairId: pairId);
                CombatFloatLayoutSolver.ResolvePlacement(
                    x750 + arcDx750 * 0.65f, y750 + settleOffsetY,
                    w750 * 0.5f * settleSc, height750 * 0.5f * settleSc,
                    lane, minX, maxX, minY, maxY, activeRects,
                    out float rx, out float ry, padX: 8f, padY: 6f, ignorePairId: pairId);
                spawnX = rx - arcDx750 * 0.65f;
                spawnY = ry - settleOffsetY;
            }

            ComputeMotionExcursions750(motion, isCrit, out float maxMotionSc, out float maxRise, out float maxDrop, out float maxShakeX);
            var (clampedPos, safeScale) = BattleLayoutMetrics.ClampFloatBounds750(
                spawnX, spawnY, w750, height750, baseScale, maxMotionSc,
                maxRise, maxDrop, maxShakeX + Mathf.Abs(arcDx750), _L.TopSafe750, _L.LogicH);

            var img = UiKit.CreateImage($"Badge_{badgeName}", _floatLayerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;
            var rt = (RectTransform)img.transform;
            var cg = rt.gameObject.AddComponent<CanvasGroup>();
            _L.SetCenter(rt, clampedPos.x, clampedPos.y, w750, height750);
            rt.localScale = Vector3.one * (safeScale * motion.StartScale);
            cg.alpha = delayFrames > 0f ? 0f : 1f;

            float finalSettle = safeScale * motion.SettleScale;
            _floats.Add(new DmgFloatItem
            {
                Txt = null,
                Cg = cg,
                Rt = rt,
                BaseX750 = clampedPos.x,
                BaseY750 = clampedPos.y,
                ArcDx750 = arcDx750,
                HalfW750 = w750 * 0.5f,
                HalfH750 = height750 * 0.5f,
                SettleHalfW750 = w750 * 0.5f * finalSettle,
                SettleHalfH750 = height750 * 0.5f * finalSettle,
                SettleOffsetY750 = settleOffsetY,
                BaseScale = safeScale,
                Motion = motion,
                DelayFrames = delayFrames,
                T = 0f,
                IsCrit = isCrit,
                PersistUntilDone = persist,
                IsTurnTotal = isTurnTotal,
                Lane = lane,
                SlotIndex = -1,
                PairId = pairId,
                BaseColor = Color.white,
            });
            return true;
        }

        private Text PushFloat(
            string content, float x750, float y750, float font750, Color fill, Color stroke,
            float outlinePx, float baseScale, DmgMotionPreset motion, float delayFrames,
            bool isCrit, bool persist, out Vector2 placedPos750, out float placedBaseScale,
            bool isTurnTotal = false, FloatLane lane = FloatLane.Callout, bool withBackingRibbon = false,
            float arcDx750 = 0f, int pairId = 0)
        {
            placedPos750 = new Vector2(x750, y750);
            placedBaseScale = baseScale;
            if (_floatLayerRt == null) return null;

            float safeFont750 = Mathf.Max(21f, font750);
            var txt = UiKit.CreateText("DmgFloat", _floatLayerRt, content, _L.FontPx(safeFont750),
                fill, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(txt, stroke, outlinePx);
            UiKit.AddShadow(txt, new Color(0f, 0f, 0f, 0.58f), 0f, -2.2f);

            float textW750 = Mathf.Max(48f, txt.preferredWidth / Mathf.Max(0.1f, _L.Scale) + 10f);
            float textH750 = Mathf.Max(safeFont750 * 1.24f, txt.preferredHeight / Mathf.Max(0.1f, _L.Scale) + 2f);
            float boxW750 = withBackingRibbon ? Mathf.Min(BattleLayoutMetrics.LogicW - 36f, textW750 + 22f) : (textW750 + 6f);
            float boxH750 = withBackingRibbon ? Mathf.Max(35f, textH750 + 8f) : (textH750 + 4f);

            float settleScale = baseScale * motion.SettleScale;
            float settleOffsetY = EstimateSettledOffsetY750(motion);
            GetLaneBounds750(lane, out float minX, out float maxX, out float minY, out float maxY);
            var activeRects = CollectActiveFloatRects(lane, ignorePairId: pairId);

            CombatFloatLayoutSolver.ResolvePlacement(
                x750 + arcDx750 * 0.65f,
                y750 + settleOffsetY,
                boxW750 * 0.5f * settleScale,
                boxH750 * 0.5f * settleScale,
                lane,
                minX,
                maxX,
                minY,
                maxY,
                activeRects,
                out float solvedRestX,
                out float solvedRestY,
                padX: 12f,
                padY: 10f,
                ignorePairId: pairId);

            float spawnX = solvedRestX - arcDx750 * 0.65f;
            float spawnY = solvedRestY - settleOffsetY;

            ComputeMotionExcursions750(motion, isCrit, out float maxMotionSc, out float maxRise, out float maxDrop, out float maxShakeX);
            var (clampedPos, safeScale) = BattleLayoutMetrics.ClampFloatBounds750(
                spawnX, spawnY, boxW750, boxH750, baseScale, maxMotionSc,
                maxRise, maxDrop, maxShakeX + Mathf.Abs(arcDx750), _L.TopSafe750, _L.LogicH);
            placedPos750 = clampedPos;
            placedBaseScale = safeScale;

            RectTransform rt;
            CanvasGroup cg = null;
            Text itemTxt = txt;

            if (withBackingRibbon)
            {
                // 精致半透明墨玉雕边战术浮标底带（彻底解决浅绿地砖白/黄字糊在一起的廉价感）
                rt = UiKit.CreateRect("DmgCalloutRibbon", _floatLayerRt);
                cg = rt.gameObject.AddComponent<CanvasGroup>();
                _L.SetCenter(rt, clampedPos.x, clampedPos.y, boxW750, boxH750);

                Color rimCol = new Color(fill.r, fill.g, fill.b, 0.82f);
                var pillBg = UiKit.CreatePill("RibbonBg", rt, UiTheme.Hex(0x07141C, 0.86f), rimCol, 1.8f);
                UiKit.Stretch((RectTransform)pillBg.transform);
                UiKit.AddShadow(pillBg, new Color(0f, 0f, 0f, 0.52f), 0f, -2.5f);

                txt.name = "Label";
                txt.transform.SetParent(rt, false);
                var trt = (RectTransform)txt.transform;
                UiKit.AnchorCenter(trt, 0f, 0f, _L.Px(textW750), _L.Px(textH750));
                if (textW750 > boxW750 - 20f && textW750 > 1f)
                {
                    float fit = Mathf.Clamp((boxW750 - 20f) / textW750, 0.78f, 1f);
                    trt.localScale = Vector3.one * fit;
                }
                cg.alpha = delayFrames > 0f ? 0f : 1f;
                itemTxt = null;
            }
            else
            {
                rt = (RectTransform)txt.transform;
                _L.SetCenter(rt, clampedPos.x, clampedPos.y, boxW750, boxH750);
                if (delayFrames > 0f)
                {
                    var c = txt.color; c.a = 0f; txt.color = c;
                }
            }

            rt.localScale = Vector3.one * (safeScale * motion.StartScale);
            float finalSettle = safeScale * motion.SettleScale;

            _floats.Add(new DmgFloatItem
            {
                Txt = itemTxt,
                Cg = cg,
                Rt = rt,
                BaseX750 = clampedPos.x,
                BaseY750 = clampedPos.y,
                ArcDx750 = arcDx750,
                HalfW750 = boxW750 * 0.5f,
                HalfH750 = boxH750 * 0.5f,
                SettleHalfW750 = boxW750 * 0.5f * finalSettle,
                SettleHalfH750 = boxH750 * 0.5f * finalSettle,
                SettleOffsetY750 = settleOffsetY,
                BaseScale = safeScale,
                Motion = motion,
                DelayFrames = delayFrames,
                T = 0f,
                IsCrit = isCrit,
                PersistUntilDone = persist,
                IsTurnTotal = isTurnTotal,
                Lane = lane,
                SlotIndex = -1,
                PairId = pairId,
                BaseColor = fill,
            });
            return txt;
        }

        private void UpdateFloats(float dt)
        {
            float S2 = BattleLayoutMetrics.LogicW / 375f;
            float df = dt * 60f;
            for (int i = _floats.Count - 1; i >= 0; i--)
            {
                var f = _floats[i];
                if (f.Rt == null || (f.Txt == null && f.Cg == null))
                {
                    _floats.RemoveAt(i);
                    continue;
                }
                if (f.DelayFrames > 0f)
                {
                    f.DelayFrames -= df;
                    if (f.DelayFrames > 0f) continue;
                    if (f.Txt != null) f.Txt.color = f.BaseColor;
                    if (f.Cg != null) f.Cg.alpha = 1f;
                }
                f.T += df;
                float t = f.T;
                var m = f.Motion;
                float popF = Mathf.Max(1f, m.PopFrames);
                float settleF = Mathf.Max(popF + 1f, m.SettleFrames);
                float riseF = Mathf.Max(1f, m.RiseFrames);
                float lifeF = Mathf.Max(settleF + 1f, m.LifeFrames);
                float fadeStart = Mathf.Min(lifeF - 1f, Mathf.Max(settleF, m.FadeStart));

                if (f.OdometerDur > 0.001f && f.OdometerTarget > 0)
                {
                    f.OdometerElapsed += dt;
                    float ou = Mathf.Clamp01(f.OdometerElapsed / f.OdometerDur);
                    int nextNum = ou >= 1f
                        ? f.OdometerTarget
                        : Mathf.RoundToInt(Mathf.Lerp(f.OdometerFrom, f.OdometerTarget, BattleEasings.OutCubic(ou)));
                    if (nextNum != f.OdometerLastShown)
                    {
                        f.OdometerLastShown = nextNum;
                        RebuildSculptedDigitsInPlace(f, nextNum.ToString("N0"));
                    }
                    if (ou >= 1f) f.OdometerDur = 0f;
                }

                if (Mathf.Abs(f.LadderLiftY750 - f.LadderTargetLiftY750) > 0.25f)
                {
                    f.LadderLiftY750 = Mathf.MoveTowards(f.LadderLiftY750, f.LadderTargetLiftY750, dt * 460f);
                }

                float motionScale;
                if (t <= popF) motionScale = Mathf.Lerp(m.StartScale, m.PeakScale, BattleEasings.OutCubic(t / popF));
                else if (t <= settleF) motionScale = Mathf.Lerp(m.PeakScale, m.SettleScale, BattleEasings.OutCubic((t - popF) / (settleF - popF)));
                else motionScale = m.SettleScale;

                float effectiveScale = f.BaseScale * motionScale * f.LadderScaleMul;
                f.Rt.localScale = Vector3.one * effectiveScale;

                float startYOff = m.StartYOffset * S2;
                float riseDist = m.RiseDist * S2;
                float returnTo = m.ReturnTo * S2;
                float reboundTo = (m.ReboundFrames > 0f ? m.ReboundTo : m.ReturnTo) * S2;

                float riseU = BattleEasings.OutCubic(Mathf.Min(1f, t / riseF));
                float yOff = startYOff - riseU * riseDist;
                if (m.ReturnFrames > 0f && t > riseF)
                {
                    if (m.ReboundFrames > 0f && t > riseF + m.ReturnFrames)
                    {
                        float rp = Mathf.Min(1f, (t - riseF - m.ReturnFrames) / m.ReboundFrames);
                        yOff = Mathf.Lerp(-returnTo, -reboundTo, BattleEasings.OutCubic(rp));
                    }
                    else
                    {
                        float rp = Mathf.Min(1f, (t - riseF) / m.ReturnFrames);
                        yOff = Mathf.Lerp(-riseDist, -returnTo, BattleEasings.OutCubic(rp));
                    }
                }
                else if (t > riseF && m.DriftFrames > 0f)
                {
                    float dp = Mathf.Min(1f, (t - riseF) / m.DriftFrames);
                    yOff -= BattleEasings.OutCubic(dp) * m.DriftDist * S2;
                }
                if (m.ReturnFrames > 0f && t > riseF + m.ReturnFrames + m.ReboundFrames + m.HoldFrames && m.DriftFrames > 0f)
                {
                    float dp = Mathf.Min(1f, (t - riseF - m.ReturnFrames - m.ReboundFrames - m.HoldFrames) / m.DriftFrames);
                    yOff = -reboundTo - BattleEasings.OutCubic(dp) * m.DriftDist * S2;
                }

                // 外扩喷泉弧线水平位移，让连续爆发的伤害数字自然优雅散开
                float arcOffX = Mathf.Abs(f.ArcDx750) > 0.01f
                    ? f.ArcDx750 * BattleEasings.OutCubic(Mathf.Min(1f, t / Mathf.Max(12f, riseF + m.ReturnFrames)))
                    : 0f;

                float shakeX750 = 0f;
                if (f.IsCrit && m.ShakeDur > 0f && t <= m.ShakeDur)
                    shakeX750 += Mathf.Sin(t * 3.5f) * m.ShakeAmp * S2 * (1f - t / m.ShakeDur);
                if (m.JitterFrames > 0f && t <= m.JitterFrames)
                    shakeX750 += Mathf.Sin(t * 5.2f) * m.JitterAmp * S2 * (1f - t / m.JitterFrames);

                float curScale = effectiveScale;
                float curHalfW = f.HalfW750 * curScale;
                float curHalfH = f.HalfH750 * curScale;
                float minX = Mathf.Min(BattleLayoutMetrics.LogicW * 0.5f, curHalfW + 12f);
                float maxX = Mathf.Max(BattleLayoutMetrics.LogicW * 0.5f, BattleLayoutMetrics.LogicW - curHalfW - 12f);
                float minY = _L.TopSafe750 + curHalfH + 12f;
                float maxY = Mathf.Max(minY, _L.LogicH - curHalfH - 12f);
                float liveX = Mathf.Clamp(f.BaseX750 + arcOffX + shakeX750, minX, maxX);
                float liveY = Mathf.Clamp(f.BaseY750 + yOff - f.LadderLiftY750, minY, maxY);
                f.Rt.anchoredPosition = _L.Pos(liveX, liveY);

                float alpha = (t < fadeStart ? 1f : Mathf.Clamp01(1f - (t - fadeStart) / Mathf.Max(1f, lifeF - fadeStart))) * f.LadderAlphaMul;
                if (f.Txt != null)
                {
                    var col = f.BaseColor;
                    col.a = alpha;
                    f.Txt.color = col;
                }
                if (f.Cg != null) f.Cg.alpha = alpha;

                if (t >= lifeF || alpha <= 0.001f)
                {
                    UnityEngine.Object.Destroy(f.Rt.gameObject);
                    _floats.RemoveAt(i);
                }
            }
        }

        // ── Tier-0 清晰可读 DMG_MOTION 运动曲线表（60fps 帧数：1× 留足 1.2~1.4s 稳态阅读窗，彻底告别一闪而逝） ──
        private static readonly DmgMotionPreset MotionEnemyHitMain = new DmgMotionPreset
        {
            StartScale = 0.54f, PeakScale = 1.24f, SettleScale = 1.00f, PopFrames = 5, SettleFrames = 13,
            StartYOffset = 5, RiseFrames = 10, RiseDist = 13, ReturnFrames = 8, ReturnTo = 8,
            ReboundFrames = 7, ReboundTo = 10, HoldFrames = 52, DriftFrames = 18, DriftDist = 6, LifeFrames = 96, FadeStart = 74,
        };
        private static readonly DmgMotionPreset MotionEnemyHitCrit = new DmgMotionPreset
        {
            StartScale = 0.50f, PeakScale = 1.32f, SettleScale = 1.04f, PopFrames = 5, SettleFrames = 15,
            StartYOffset = 6, RiseFrames = 11, RiseDist = 15, ReturnFrames = 8, ReturnTo = 9,
            ReboundFrames = 7, ReboundTo = 11, HoldFrames = 60, DriftFrames = 20, DriftDist = 6, LifeFrames = 108, FadeStart = 84,
            ShakeDur = 11, ShakeAmp = 2.6f, JitterFrames = 12, JitterAmp = 1.6f,
        };
        private static readonly DmgMotionPreset MotionMinor = new DmgMotionPreset
        {
            StartScale = 0.78f, PeakScale = 1.14f, SettleScale = 0.98f, PopFrames = 4, SettleFrames = 8,
            RiseFrames = 6, RiseDist = 10, ReturnFrames = 6, ReturnTo = 4, HoldFrames = 18, LifeFrames = 42, FadeStart = 32,
        };
        private static readonly DmgMotionPreset MotionTurnTotal = new DmgMotionPreset
        {
            StartScale = 0.48f, PeakScale = 1.38f, SettleScale = 1.04f, PopFrames = 6, SettleFrames = 16,
            StartYOffset = 8, RiseFrames = 12, RiseDist = 22, ReturnFrames = 10, ReturnTo = 6,
            ReboundFrames = 8, ReboundTo = 10, HoldFrames = 78, DriftFrames = 14, DriftDist = 4, LifeFrames = 152, FadeStart = 124,
            ShakeDur = 12, ShakeAmp = 3.0f, JitterFrames = 14, JitterAmp = 1.8f,
        };
        private static readonly DmgMotionPreset MotionPetSlotRecap = new DmgMotionPreset
        {
            StartScale = 0.58f, PeakScale = 1.14f, SettleScale = 1.00f, PopFrames = 5, SettleFrames = 13,
            StartYOffset = 4, RiseFrames = 10, RiseDist = 5, ReturnFrames = 8, ReturnTo = 2,
            ReboundFrames = 6, ReboundTo = 3, HoldFrames = 76, DriftFrames = 12, DriftDist = 2, LifeFrames = 136, FadeStart = 108,
        };
        private static readonly DmgMotionPreset MotionCallout = new DmgMotionPreset
        {
            StartScale = 0.74f, PeakScale = 1.12f, SettleScale = 1.00f, PopFrames = 5, SettleFrames = 12,
            StartYOffset = 6, RiseFrames = 10, RiseDist = 12, ReturnFrames = 0, ReturnTo = 0,
            HoldFrames = 54, DriftFrames = 14, DriftDist = 4, LifeFrames = 96, FadeStart = 72,
        };
        private static readonly DmgMotionPreset MotionHeroHit = new DmgMotionPreset
        {
            StartScale = 0.66f, PeakScale = 1.24f, SettleScale = 1.02f, PopFrames = 5, SettleFrames = 13,
            StartYOffset = 8, RiseFrames = 10, RiseDist = 16, ReturnFrames = 8, ReturnTo = 4,
            ReboundFrames = 6, ReboundTo = 6, HoldFrames = 52, DriftFrames = 12, DriftDist = 3, LifeFrames = 104, FadeStart = 80,
        };
        private static readonly DmgMotionPreset MotionHeroHitHeavy = new DmgMotionPreset
        {
            StartScale = 0.68f, PeakScale = 1.32f, SettleScale = 1.06f, PopFrames = 5, SettleFrames = 15,
            StartYOffset = 10, RiseFrames = 11, RiseDist = 18, ReturnFrames = 9, ReturnTo = 6,
            ReboundFrames = 7, ReboundTo = 8, HoldFrames = 56, DriftFrames = 14, DriftDist = 4, LifeFrames = 114, FadeStart = 90,
            ShakeDur = 10, ShakeAmp = 2.8f,
        };
        private static readonly DmgMotionPreset MotionHeroShield = new DmgMotionPreset
        {
            StartScale = 0.72f, PeakScale = 1.14f, SettleScale = 1.00f, PopFrames = 4, SettleFrames = 11,
            StartYOffset = 6, RiseFrames = 9, RiseDist = 12, ReturnFrames = 7, ReturnTo = 4,
            ReboundFrames = 6, ReboundTo = 6, HoldFrames = 44, DriftFrames = 10, DriftDist = 2, LifeFrames = 90, FadeStart = 68,
        };
        private static readonly DmgMotionPreset MotionHeroHeal = new DmgMotionPreset
        {
            StartScale = 0.70f, PeakScale = 1.20f, SettleScale = 1.02f, PopFrames = 5, SettleFrames = 13,
            StartYOffset = 6, RiseFrames = 10, RiseDist = 14, ReturnFrames = 8, ReturnTo = 4,
            ReboundFrames = 6, ReboundTo = 6, HoldFrames = 46, DriftFrames = 12, DriftDist = 3, LifeFrames = 96, FadeStart = 74,
        };
        private static readonly DmgMotionPreset MotionHeroDot = new DmgMotionPreset
        {
            StartScale = 0.74f, PeakScale = 1.10f, SettleScale = 1.00f, PopFrames = 4, SettleFrames = 10,
            StartYOffset = 4, RiseFrames = 10, RiseDist = 14, HoldFrames = 52, DriftFrames = 12, DriftDist = 2, LifeFrames = 102, FadeStart = 80,
        };
        private static readonly DmgMotionPreset MotionStatusAnnounce = new DmgMotionPreset
        {
            StartScale = 0.76f, PeakScale = 1.12f, SettleScale = 1.00f, PopFrames = 5, SettleFrames = 12,
            StartYOffset = 6, RiseFrames = 10, RiseDist = 12, HoldFrames = 68, DriftFrames = 14, DriftDist = 3, LifeFrames = 118, FadeStart = 92,
        };
    }
}
