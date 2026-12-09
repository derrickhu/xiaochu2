using System;
using System.Collections;
using PetTower.Core;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 业界顶级 5 层手绘黑底光学反预乘 AAA 战斗特效播放器（《原神 / 阴阳师》级厚涂质感 + 流畅可读节奏）：
    /// - 20 张全新纯黑底手绘提取零黑边 AAA 特效资产（fx_aaa_{metal,wood,water,fire,earth}_*）
    /// - 全部普攻 & 大招严格执行 5 层商业级打击结构：
    ///   1) 武器/掌心蓄力光环（Muzzle Charge）
    ///   2) 高饱和手绘主弹道/刀光流畅划过 400px 中央对决走廊（0.42s 可视飞行 + 残影拖尾）
    ///   3) 受击瞬间高光星芒 + 顿帧停顿感（Hit-Stop）
    ///   4) 手绘厚涂爆裂主体 + 16 帧体积火云/冰裂叠加 + 震荡冲击波
    ///   5) 飘散火星/翠叶/冰晶/碎石余韵
    /// </summary>
    public sealed class FxUberPlayer
    {
        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;
        private RectTransform _layerRt;

        // 16-frame volumetric sheets & Uber Shader textures
        private Texture2D _noiseTex;
        private Texture2D _expSheet;
        private Texture2D _frostSheet;
        private Texture2D _boltSheet;
        private Sprite _talismanSp;
        private Sprite _petalSp;
        private Sprite _shieldDomeSp;

        // 20 AAA Hand-Painted Optical-Alpha VFX Sprites (5 elements x 4)
        private Sprite _metalSlash, _metalXBurst, _metalBolt, _metalRing;
        private Sprite _woodArrow, _woodBurst, _woodSlash, _woodLotus;
        private Sprite _waterSpear, _waterBurst, _waterBeam, _waterRing;
        private Sprite _fireOrb, _fireBurst, _fireSlash, _fireVortex;
        private Sprite _earthSpire, _earthBurst, _earthWave, _earthCrack;

        public Sprite PetalSprite => _petalSp;

        public FxUberPlayer(BattleLayoutMetrics layout, MonoBehaviour host)
        {
            _L = layout;
            _host = host;
        }

        private static Texture2D _cachedNoiseTex;
        private static Texture2D _cachedExpSheet;
        private static Texture2D _cachedFrostSheet;
        private static Texture2D _cachedBoltSheet;
        private static bool _prewarmed;

        private static readonly string[] PrewarmSpritePaths =
        {
            "images/fx/fx_talisman_ring.png",
            "images/fx/fx_petal_mote.png",
            "images/fx/fx_shield_dome.png",
            "images/fx/fx_aaa_metal_slash.png",
            "images/fx/fx_aaa_metal_xburst.png",
            "images/fx/fx_aaa_metal_bolt.png",
            "images/fx/fx_aaa_metal_ring.png",
            "images/fx/fx_aaa_wood_arrow.png",
            "images/fx/fx_aaa_wood_burst.png",
            "images/fx/fx_aaa_wood_slash.png",
            "images/fx/fx_aaa_wood_lotus.png",
            "images/fx/fx_aaa_water_spear.png",
            "images/fx/fx_aaa_water_burst.png",
            "images/fx/fx_aaa_water_beam.png",
            "images/fx/fx_aaa_water_ring.png",
            "images/fx/fx_aaa_fire_orb.png",
            "images/fx/fx_aaa_fire_burst.png",
            "images/fx/fx_aaa_fire_slash.png",
            "images/fx/fx_aaa_fire_vortex.png",
            "images/fx/fx_aaa_earth_spire.png",
            "images/fx/fx_aaa_earth_burst.png",
            "images/fx/fx_aaa_earth_wave.png",
            "images/fx/fx_aaa_earth_crack.png",
            "images/fx/status/fx_status_heal_plus.png",
            "images/fx/status/fx_expr_stun_swirl.png",
            "images/fx/status/fx_expr_def_break.png",
            "images/fx/status/fx_expr_burn_flame.png",
            "images/fx/status/fx_expr_shock_sweat.png",
            "images/fx/status/fx_expr_anger_vein.png",
            "images/fx/status/fx_status_atk_up.png",
            "images/fx/status/fx_status_crit_star.png",
            "images/fx/status/fx_status_time_up.png",
            "images/fx/status/fx_status_debuff_down.png",
            "images/fx/status/fx_status_seal_lock.png",
            "images/fx/status/fx_status_shield_shard.png",
            "images/fx/status/fx_status_poison_drop.png",
            "images/fx/status/fx_status_heal_block.png",
        };

        /// <summary>首页空闲期分帧预热 27 张战斗 AAA 特效贴图（每帧仅加载 2 张，彻底消除首次进战斗卡顿）。</summary>
        public static IEnumerator PrewarmResourcesRoutine()
        {
            if (_prewarmed) yield break;
            _prewarmed = true;

            if (_cachedNoiseTex == null)
            {
                _cachedNoiseTex = Resources.Load<Texture2D>("Art/images/fx/fx_noise_tile");
                if (_cachedNoiseTex != null) _cachedNoiseTex.wrapMode = TextureWrapMode.Repeat;
            }
            yield return null;
            if (_cachedExpSheet == null) _cachedExpSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_explosion");
            yield return null;
            if (_cachedFrostSheet == null) _cachedFrostSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_frost");
            yield return null;
            if (_cachedBoltSheet == null) _cachedBoltSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_lightning");
            yield return null;

            for (int i = 0; i < PrewarmSpritePaths.Length; i++)
            {
                _ = AssetLoader.LoadSpriteSync(PrewarmSpritePaths[i]);
                if ((i & 1) == 1) yield return null;
            }
        }

        public void Build(Transform parent)
        {
            _layerRt = UiKit.CreateRect("StyleAAaaVfxLayer", parent);
            UiKit.Stretch(_layerRt);

            if (_cachedNoiseTex == null)
            {
                _cachedNoiseTex = Resources.Load<Texture2D>("Art/images/fx/fx_noise_tile");
                if (_cachedNoiseTex != null) _cachedNoiseTex.wrapMode = TextureWrapMode.Repeat;
            }
            if (_cachedExpSheet == null) _cachedExpSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_explosion");
            if (_cachedFrostSheet == null) _cachedFrostSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_frost");
            if (_cachedBoltSheet == null) _cachedBoltSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_lightning");

            _noiseTex = _cachedNoiseTex;
            _expSheet = _cachedExpSheet;
            _frostSheet = _cachedFrostSheet;
            _boltSheet = _cachedBoltSheet;
            _talismanSp = AssetLoader.LoadSpriteSync("images/fx/fx_talisman_ring.png");
            _petalSp = AssetLoader.LoadSpriteSync("images/fx/fx_petal_mote.png");
            _shieldDomeSp = AssetLoader.LoadSpriteSync("images/fx/fx_shield_dome.png");

            _metalSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_slash.png");
            _metalXBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_xburst.png");
            _metalBolt = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_bolt.png");
            _metalRing = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_ring.png");

            _woodArrow = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_arrow.png");
            _woodBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_burst.png");
            _woodSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_slash.png");
            _woodLotus = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_lotus.png");

            _waterSpear = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_spear.png");
            _waterBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_burst.png");
            _waterBeam = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_beam.png");
            _waterRing = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_ring.png");

            _fireOrb = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_orb.png");
            _fireBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_burst.png");
            _fireSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_slash.png");
            _fireVortex = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_vortex.png");

            _earthSpire = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_spire.png");
            _earthBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_burst.png");
            _earthWave = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_wave.png");
            _earthCrack = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_crack.png");
        }

        // ══════════════════════════════════════════════════════════════
        //  前置蓄力闪耀（让玩家清晰看到「哪只灵宠要出招了！」）
        // ══════════════════════════════════════════════════════════════

        public void PlayCastChargeHalo(Vector2 casterPos750, PetRigArchetype arch, string element)
        {
            if (_layerRt == null) return;
            string kind = ResolveStyleKind(arch, element);
            Sprite ringSp = kind == "metal" ? _metalRing
                : kind == "water" ? _waterRing
                : kind == "fire" ? _fireVortex
                : kind == "earth" ? _earthCrack
                : _woodLotus;
            if (ringSp == null) return;
            _host.StartCoroutine(PlayChargePulseRoutine(ringSp, casterPos750, 150f, 0.34f));
        }

        // ══════════════════════════════════════════════════════════════
        //  1. AAA 级 5 层普攻特效（流畅 0.42s 可视弹道 + 震撼手绘爆发！）
        // ══════════════════════════════════════════════════════════════

        public IEnumerator PlaySignatureNormalRoutine(
            PetRigArchetype archetype, string element, Vector2 from750, Vector2 targetCenter750, Vector2 targetGround750,
            bool isCrit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse = null)
        {
            string kind = ResolveStyleKind(archetype, element);
            switch (kind)
            {
                case "metal":
                    yield return PlayMetalNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse);
                    break;
                case "wood":
                    yield return PlayWoodNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse);
                    break;
                case "water":
                    yield return PlayWaterNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse);
                    break;
                case "fire":
                    yield return PlayFireNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse);
                    break;
                default:
                    yield return PlayEarthNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse);
                    break;
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  2. AAA 级 5 层大招技能特效（法阵 + 满屏连环手绘高燃爆发！）
        // ══════════════════════════════════════════════════════════════

        public IEnumerator PlaySignatureUltimateRoutine(
            PetRigArchetype archetype, string element, Vector2 casterPos750, Vector2 casterGround750,
            Vector2 targetCenter750, Vector2 targetGround750, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse = null)
        {
            string kind = ResolveStyleKind(archetype, element);
            PlayTalismanCircle(casterGround750, kind, diameter750: 215f, duration: 1.05f);

            switch (kind)
            {
                case "metal":
                    yield return PlayMetalUltimateRoutine(from750: casterPos750, targetCenter750, targetGround750, fx, onImpact, onHitPulse);
                    break;
                case "wood":
                    yield return PlayWoodUltimateRoutine(casterPos750, targetCenter750, targetGround750, fx, onImpact, onHitPulse);
                    break;
                case "water":
                    yield return PlayWaterUltimateRoutine(casterPos750, targetCenter750, fx, onImpact, onHitPulse);
                    break;
                case "fire":
                    yield return PlayFireUltimateRoutine(casterPos750, targetCenter750, fx, onImpact, onHitPulse);
                    break;
                default:
                    yield return PlayEarthUltimateRoutine(casterPos750, targetCenter750, targetGround750, fx, onImpact, onHitPulse);
                    break;
            }
        }

        // ══════════════════════════════════════════════════════════════
        //  2b. 精确 N 段同步多段大招 & 双段重力+元素爆发（100% 与文案段数 1:1 对齐！）
        // ══════════════════════════════════════════════════════════════

        public IEnumerator PlaySynchronizedSkillPlanRoutine(
            SkillVfxPlan plan,
            Vector2 casterPos750,
            Vector2 casterGround750,
            Vector2 targetCenter750,
            Vector2 targetGround750,
            BattleFxController fx,
            Action<int> onStrikeLaunch,
            Action<SkillVfxStrikeStep> onStrikeLanded,
            Action onGravitySquash = null)
        {
            if (plan == null || plan.Steps == null || plan.Steps.Count == 0) yield break;

            PlayTalismanCircle(casterGround750, plan.PrimaryElement, diameter750: 215f, duration: 1.05f);

            // 双段重力+元素爆发：严格串行播放 Stage 1（重力坍缩压伤）→ 顿拍 → Stage 2（火陨星/水巨涡爆发）
            if (plan.Mode == SkillVfxPlaybackMode.GravityThenElement)
            {
                for (int s = 0; s < plan.Steps.Count; s++)
                {
                    var step = plan.Steps[s];
                    onStrikeLaunch?.Invoke(s);
                    yield return PlaySingleSynchronizedStepRoutine(
                        step, casterPos750, targetCenter750, targetGround750, fx,
                        () => onStrikeLanded?.Invoke(step),
                        onGravitySquash);
                    if (!step.IsFinalFinisher && step.StaggerAfterLaunchSec > 0f)
                    {
                        yield return new WaitForSeconds(step.StaggerAfterLaunchSec);
                    }
                }
                yield return new WaitForSeconds(0.14f);
                yield break;
            }

            // 精确 N 段多段连击（3/4/5 段）：每段严格发射 1 枚独立手绘攻击特效，在精确命中当帧同步触发爆发+受击+飘字！
            int total = plan.Steps.Count;
            int landed = 0;
            for (int s = 0; s < total; s++)
            {
                var step = plan.Steps[s];
                onStrikeLaunch?.Invoke(s);
                _host.StartCoroutine(PlaySingleSynchronizedStepRoutine(
                    step, casterPos750, targetCenter750, targetGround750, fx,
                    () =>
                    {
                        landed++;
                        onStrikeLanded?.Invoke(step);
                    },
                    onGravitySquash));
                if (!step.IsFinalFinisher && step.StaggerAfterLaunchSec > 0f)
                {
                    yield return new WaitForSeconds(step.StaggerAfterLaunchSec);
                }
            }

            float guard = 0f;
            float maxWait = total * 0.55f + 1.45f;
            while (landed < total && guard < maxWait)
            {
                guard += Time.deltaTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.16f);
        }

        public IEnumerator PlayGravityCrushOrbRoutine(Vector2 targetCenter750, BattleFxController fx, Action onGravitySquash, Action onImpact)
        {
            if (_layerRt == null)
            {
                onGravitySquash?.Invoke();
                onImpact?.Invoke();
                yield break;
            }

            fx?.Flash(UiTheme.Hex(0x2D1B4E), 0.26f, 0.44f);
            fx?.ShakeMedium();

            Sprite sp = _waterRing != null ? _waterRing : (_metalRing != null ? _metalRing : _fireVortex);
            if (sp != null)
            {
                var img = UiKit.CreateImage("GravityCrushOrb", _layerRt, UiTheme.Hex(0xC28CFF, 0.96f));
                img.sprite = sp;
                img.preserveAspect = true;
                var rt = (RectTransform)img.transform;
                _L.SetCenter(rt, targetCenter750.x, targetCenter750.y, 336f, 336f);

                float t = 0f;
                const float dur = 0.34f;
                bool impactFired = false;
                while (t < dur && rt != null)
                {
                    t += Time.deltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float sc = u < 0.72f
                        ? Mathf.Lerp(1.22f, 0.42f, BattleEasings.InQuad(u / 0.72f))
                        : Mathf.Lerp(0.42f, 1.38f, BattleEasings.OutBack((u - 0.72f) / 0.28f));
                    rt.localScale = Vector3.one * sc;
                    rt.localEulerAngles = new Vector3(0f, 0f, u * 210f);
                    img.color = new Color(0.76f, 0.56f, 1.0f, u > 0.75f ? Mathf.Lerp(1f, 0f, (u - 0.75f) / 0.25f) : 0.96f);

                    if (!impactFired && u >= 0.72f)
                    {
                        impactFired = true;
                        onGravitySquash?.Invoke();
                        fx?.Burst(targetCenter750.x, targetCenter750.y - 24f, UiTheme.Hex(0xA674FF), 18, 360f, 16f, 0.48f, gravity: 460f);
                        PlayOnBodyHitFeedback(targetCenter750, "water", true, fx);
                        fx?.ShakeHeavy();
                        onImpact?.Invoke();
                    }
                    yield return null;
                }
                if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
                if (!impactFired)
                {
                    onGravitySquash?.Invoke();
                    onImpact?.Invoke();
                }
            }
            else
            {
                onGravitySquash?.Invoke();
                fx?.Burst(targetCenter750.x, targetCenter750.y - 30f, UiTheme.Hex(0x9575CD), 16, 300f, 15f, 0.45f, gravity: 500f);
                yield return new WaitForSeconds(0.24f);
                onImpact?.Invoke();
            }
        }

        private IEnumerator PlaySingleSynchronizedStepRoutine(
            SkillVfxStrikeStep step,
            Vector2 casterPos750,
            Vector2 targetCenter750,
            Vector2 targetGround750,
            BattleFxController fx,
            Action onLanded,
            Action onGravitySquash)
        {
            int s = step.StrikeIndex;
            int total = Math.Max(1, step.TotalStrikes);
            bool last = step.IsFinalFinisher;

            // 沿敌躯中心对称微偏移（±22px），既 100% 命中敌躯不脱靶，又让每段爆发位置分明不糊成一团
            float spreadX = total <= 1 ? 0f : (((s % 2 == 0) ? -1f : 1f) * (last ? 0f : 16f));
            float spreadY = total <= 1 ? 0f : (last ? -4f : (s % 3 - 1) * 14f);
            Vector2 aim = targetCenter750 + new Vector2(spreadX, spreadY);

            switch (step.Motif)
            {
                case SkillStrikeVisualMotif.GravityCrush:
                {
                    yield return PlayGravityCrushOrbRoutine(targetCenter750, fx, onGravitySquash, onLanded);
                    break;
                }
                case SkillStrikeVisualMotif.FireSkyfallMeteor:
                {
                    Vector2 sky = new Vector2(targetCenter750.x - 215f, 22f);
                    yield return FlyAaaProjectileRoutine(
                        _fireOrb, sky, targetCenter750, arcHeight750: 0f, dur: step.FlightSec,
                        w750: 288f, h750: 144f, trailColor: UiTheme.Hex(0xFF8C24), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(targetCenter750, "fire", true, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, targetCenter750, 395f, 0.64f, spinDeg: 24f, punchScale: 1.42f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, targetCenter750 + new Vector2(0f, 18f), 325f, 0.72f, spinDeg: 108f, punchScale: 1.30f));
                    PlayElementImpactSheet(targetCenter750, "fire", size750: 350f, heavy: true);
                    fx?.Flash(UiTheme.Hex(0xFF9436), 0.28f, 0.42f);
                    fx?.ShakeHeavy();
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.WaterMaelstromBeam:
                {
                    Vector2 mouth = casterPos750 + new Vector2(38f, -10f);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, mouth, 195f, 0.62f, spinDeg: 95f, punchScale: 1.18f));
                    _host.StartCoroutine(PlayAaaBeamStreamRoutine(_waterBeam, mouth, targetCenter750, height750: 204f, dur: 0.56f));
                    fx?.Flash(UiTheme.Hex(0x7AE8FF), 0.26f, 0.38f);
                    yield return new WaitForSeconds(0.22f);
                    PlayOnBodyHitFeedback(targetCenter750, "water", true, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, targetCenter750, 395f, 0.66f, spinDeg: 36f, punchScale: 1.40f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, targetCenter750, 345f, 0.68f, spinDeg: -75f, punchScale: 1.32f));
                    PlayElementImpactSheet(targetCenter750, "water", size750: 340f, heavy: true);
                    fx?.ShakeHeavy();
                    onLanded?.Invoke();
                    yield return new WaitForSeconds(0.18f);
                    break;
                }
                case SkillStrikeVisualMotif.MetalSwordSlash:
                case SkillStrikeVisualMotif.MetalFeatherDart:
                {
                    bool isSword = step.Motif == SkillStrikeVisualMotif.MetalSwordSlash;
                    float arc = (s % 2 == 0) ? (last ? -14f : -34f) : (last ? 12f : 28f);
                    Vector2 origin = casterPos750 + new Vector2(30f, (s % 2 == 0 ? -10f : 8f));
                    float w = last ? (isSword ? 315f : 280f) : (isSword ? 255f : 230f);
                    float h = last ? (isSword ? 242f : 204f) : (isSword ? 196f : 168f);
                    yield return FlyAaaProjectileRoutine(
                        _metalSlash, origin, aim, arcHeight750: arc, dur: step.FlightSec,
                        w750: w, h750: h, trailColor: UiTheme.Hex(0xFFEE88), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, "metal", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, aim, last ? 375f : 275f, last ? 0.58f : 0.44f, spinDeg: (s % 2 == 0 ? 22f : -22f), punchScale: last ? 1.40f : 1.26f));
                    if (last)
                    {
                        _host.StartCoroutine(PlayAaaImpactRoutine(_metalRing, targetCenter750, 330f, 0.58f, spinDeg: -85f, punchScale: 1.30f));
                        PlayElementImpactSheet(targetCenter750, "metal", size750: 300f, heavy: true);
                        fx?.Flash(UiTheme.Hex(0xFFF2AA), 0.24f, 0.36f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.WoodArrowVolley:
                {
                    float[] arcs = { -26f, 0f, 22f, -18f, 16f };
                    float arc = arcs[s % arcs.Length];
                    Vector2 origin = casterPos750 + new Vector2(32f, (s - (total - 1) * 0.5f) * 10f);
                    yield return FlyAaaProjectileRoutine(
                        _woodArrow, origin, aim, arcHeight750: arc, dur: step.FlightSec,
                        w750: last ? 256f : 216f, h750: last ? 88f : 74f,
                        trailColor: UiTheme.Hex(0x6EFF9E), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, "wood", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(last ? _woodBurst : _woodSlash, aim, last ? 360f : 250f, last ? 0.62f : 0.44f, spinDeg: last ? 52f : -26f, punchScale: last ? 1.38f : 1.24f));
                    if (last)
                    {
                        _host.StartCoroutine(PlayAaaImpactRoutine(_woodLotus, targetGround750 + new Vector2(0f, -18f), 285f, 0.72f, spinDeg: 28f, punchScale: 1.22f));
                        fx?.Flash(UiTheme.Hex(0x88FFB4), 0.22f, 0.32f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.WaterIceArrow:
                case SkillStrikeVisualMotif.WaterIceFang:
                {
                    bool isArrow = step.Motif == SkillStrikeVisualMotif.WaterIceArrow;
                    float[] arrowArcs = { -42f, -20f, 4f, 24f, -12f };
                    float[] fangArcs = { -26f, 26f, -8f };
                    float arc = isArrow ? arrowArcs[s % arrowArcs.Length] : fangArcs[s % fangArcs.Length];
                    Vector2 origin = isArrow
                        ? casterPos750 + new Vector2(34f, -24f + (s % 3) * 16f)
                        : casterPos750 + new Vector2(36f, (s % 2 == 0 ? -14f : 14f));
                    yield return FlyAaaProjectileRoutine(
                        _waterSpear, origin, aim, arcHeight750: arc, dur: step.FlightSec,
                        w750: last ? 278f : 224f, h750: last ? 96f : 78f,
                        trailColor: UiTheme.Hex(0x6EE4FF), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, "water", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(last ? _waterBurst : _waterRing, aim, last ? 380f : 245f, last ? 0.62f : 0.46f, spinDeg: (s % 2 == 0 ? 34f : -48f), punchScale: last ? 1.38f : 1.25f));
                    if (last || (isArrow && s == total / 2))
                    {
                        PlayElementImpactSheet(aim, "water", size750: last ? 330f : 235f, heavy: last);
                    }
                    if (last)
                    {
                        fx?.Flash(UiTheme.Hex(0x7AE8FF), 0.24f, 0.36f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.FireFlameClaw:
                {
                    float[] arcs = { -34f, 30f, -12f };
                    Vector2 origin = casterPos750 + new Vector2(32f, (s % 2 == 0 ? -12f : 10f));
                    yield return FlyAaaProjectileRoutine(
                        _fireSlash, origin, aim, arcHeight750: arcs[s % arcs.Length], dur: step.FlightSec,
                        w750: last ? 296f : 246f, h750: last ? 236f : 196f,
                        trailColor: UiTheme.Hex(0xFF7B24), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, "fire", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, aim, last ? 380f : 285f, last ? 0.60f : 0.46f, spinDeg: s * 22f, punchScale: last ? 1.40f : 1.26f));
                    if (last)
                    {
                        _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, targetCenter750 + new Vector2(0f, 16f), 305f, 0.68f, spinDeg: 96f, punchScale: 1.28f));
                        PlayElementImpactSheet(targetCenter750, "fire", size750: 335f, heavy: true);
                        fx?.Flash(UiTheme.Hex(0xFF9436), 0.24f, 0.38f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.EarthRockSpire:
                {
                    float[] xOffs = { -36f, 36f, 0f, -22f, 22f };
                    float xo = last ? 0f : xOffs[s % xOffs.Length];
                    Vector2 gPt = new Vector2(targetGround750.x + xo, targetGround750.y + (last ? 0f : (s % 2 == 0 ? -4f : 6f)));
                    Vector2 hPt = new Vector2(targetCenter750.x + xo * 0.55f, targetCenter750.y);
                    if (s == 0) _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, targetGround750, 340f, 0.96f));
                    _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, gPt, last ? 328f : 242f, last ? 0.68f : 0.56f));
                    yield return new WaitForSeconds(0.11f);
                    PlayOnBodyHitFeedback(hPt, "earth", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, hPt, last ? 380f : 268f, last ? 0.64f : 0.46f, spinDeg: 0f, punchScale: last ? 1.40f : 1.26f));
                    fx?.Burst(hPt.x, hPt.y, UiTheme.Hex(0xFFD66A), count: last ? 18 : 11, speed: 420f, size: 15f, life: 0.44f, gravity: 500f);
                    if (last)
                    {
                        fx?.Flash(UiTheme.Hex(0xFFD67A), 0.24f, 0.36f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                case SkillStrikeVisualMotif.EarthStoneBlade:
                {
                    float[] arcs = { -24f, 20f, -8f };
                    Vector2 origin = new Vector2(casterPos750.x + 34f, targetGround750.y - 42f + (s % 2 == 0 ? -12f : 10f));
                    Vector2 hitBody = new Vector2(aim.x, Mathf.Lerp(aim.y, targetGround750.y, 0.25f));
                    if (s == 0) _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, targetGround750, 330f, 0.96f));
                    yield return FlyAaaProjectileRoutine(
                        _earthWave, origin, hitBody, arcHeight750: arcs[s % arcs.Length], dur: step.FlightSec,
                        w750: last ? 286f : 232f, h750: last ? 236f : 192f,
                        trailColor: UiTheme.Hex(0xFFD468), fx: fx,
                        rotateToVel: false, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, "earth", last, fx);
                    _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, aim, last ? 385f : 275f, last ? 0.62f : 0.46f, spinDeg: 0f, punchScale: last ? 1.40f : 1.26f));
                    fx?.Burst(aim.x, aim.y, UiTheme.Hex(0xFFD66A), count: last ? 16 : 10, speed: 400f, size: 15f, life: 0.42f, gravity: 480f);
                    if (last)
                    {
                        fx?.Flash(UiTheme.Hex(0xFFD67A), 0.24f, 0.36f);
                        fx?.ShakeHeavy();
                    }
                    onLanded?.Invoke();
                    break;
                }
                default:
                {
                    yield return FlyAaaProjectileRoutine(
                        _metalSlash, casterPos750 + new Vector2(30f, 0f), aim, arcHeight750: -12f, dur: step.FlightSec,
                        w750: last ? 280f : 230f, h750: last ? 210f : 175f,
                        trailColor: BattleLayoutMetrics.FxElementColor(step.Element), fx: fx,
                        rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);
                    PlayOnBodyHitFeedback(aim, step.Element, last, fx);
                    onLanded?.Invoke();
                    break;
                }
            }
        }

        /// <summary>
        /// 连贯受击贴身冲击特效：在怪物胸腹命中点瞬发白热十字光斑 + 元素冲击环 + 向后方(+X)飞溅火花，与怪物白闪/击退帧零延迟咬合！
        /// </summary>
        public void PlayOnBodyHitFeedback(Vector2 hitPos750, string element, bool heavy, BattleFxController fx)
        {
            if (_layerRt == null) return;
            Color elCol = BattleLayoutMetrics.FxElementColor(element);
            var addMat = BattleMaterials.Additive;

            // 1. 瞬发白热受击核心光斑（0.16s 极速爆发）
            var flashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png");
            if (flashSp != null)
            {
                var core = UiKit.CreateImage("HitCoreFlash", _layerRt, new Color(1f, 0.98f, 0.90f, heavy ? 0.98f : 0.86f));
                core.sprite = flashSp;
                if (addMat != null) core.material = addMat;
                var crt = (RectTransform)core.transform;
                float csz = heavy ? 178f : 126f;
                _L.SetCenter(crt, hitPos750.x, hitPos750.y, csz, csz);
                crt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(-25f, 25f));
                _host.StartCoroutine(FadeExpandSprite(core, crt, 0.35f, heavy ? 1.38f : 1.16f, heavy ? 0.22f : 0.16f, 28f));
            }

            // 2. 贴身扩散受击冲击环（与怪物受击后仰同步扩开）
            var ring = UiKit.CreateImage("HitShockRing", _layerRt, new Color(elCol.r, elCol.g, elCol.b, heavy ? 0.94f : 0.78f));
            ring.sprite = BattleMaterials.ThinRingSprite();
            if (addMat != null) ring.material = addMat;
            var rrt = (RectTransform)ring.transform;
            float rsz = heavy ? 164f : 118f;
            _L.SetCenter(rrt, hitPos750.x, hitPos750.y, rsz, rsz);
            _host.StartCoroutine(FadeExpandSprite(ring, rrt, 0.22f, heavy ? 1.62f : 1.34f, heavy ? 0.26f : 0.19f, 0f));

            // 3. 贴身元素迸射火花
            fx?.Burst(hitPos750.x + 8f, hitPos750.y, Color.Lerp(elCol, Color.white, 0.35f),
                count: heavy ? 14 : 8, speed: heavy ? 460f : 340f, size: heavy ? 15f : 12f, life: heavy ? 0.36f : 0.28f);
        }

        private static IEnumerator FadeExpandSprite(Image img, RectTransform rt, float fromSc, float toSc, float dur, float rotDeg)
        {
            float t = 0f;
            float baseA = img.color.a;
            float startZ = rt.localEulerAngles.z;
            while (t < dur && img != null && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float ease = 1f - (1f - u) * (1f - u);
                rt.localScale = Vector3.one * Mathf.Lerp(fromSc, toSc, ease);
                if (Mathf.Abs(rotDeg) > 0.1f) rt.localEulerAngles = new Vector3(0f, 0f, startZ + rotDeg * u);
                var c = img.color;
                c.a = baseA * (1f - u * u);
                img.color = c;
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private static string ResolveStyleKind(PetRigArchetype arch, string element)
        {
            switch (arch)
            {
                case PetRigArchetype.MeleeCharge: return "metal";
                case PetRigArchetype.BowVolley: return "wood";
                case PetRigArchetype.DragonBreath: return "water";
                case PetRigArchetype.FireStormCast: return "fire";
                case PetRigArchetype.EarthTwinSlam: return "earth";
                default:
                    if (element == "metal" || element == "wood" || element == "water" || element == "fire" || element == "earth")
                        return element;
                    return "metal";
            }
        }

        // ── 金 · 裂甲铁犀：精准锁敌破空金月剑气 + 交叉金星斩（普攻）｜ 九天金雷三连劈 + 巨型十字斩（大招）──

        private IEnumerator PlayMetalNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            // 从灵宠武器位直出，精准沿直线锁向怪物胸口中心！
            Vector2 start = from + new Vector2(28f, -6f);
            yield return FlyAaaProjectileRoutine(
                _metalSlash, start, target, arcHeight750: -10f, dur: 0.30f,
                w750: crit ? 255f : 220f, h750: crit ? 196f : 170f,
                trailColor: UiTheme.Hex(0xFFE67A), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);

            PlayOnBodyHitFeedback(target, "metal", crit, fx);
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, target, crit ? 305f : 255f, 0.48f, spinDeg: 18f, punchScale: 1.34f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalRing, target, crit ? 265f : 215f, 0.50f, spinDeg: -65f, punchScale: 1.26f));
            fx?.Burst(target.x, target.y, UiTheme.Hex(0xFFEA84), count: crit ? 18 : 12, speed: 390f, size: 15f, life: 0.42f);
            if (crit)
            {
                _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, target + new Vector2(0f, -54f), 220f, 330f, 0.50f));
                fx?.ShakeMedium();
            }
            onImpact?.Invoke();
            yield return new WaitForSeconds(0.16f);
        }

        private IEnumerator PlayMetalUltimateRoutine(Vector2 from750, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            PlayTalismanCircle(ground, "metal", diameter750: 300f, duration: 0.96f);
            yield return FlyAaaProjectileRoutine(
                _metalSlash, from750 + new Vector2(32f, -6f), target, arcHeight750: -14f, dur: 0.34f,
                w750: 310f, h750: 240f, trailColor: UiTheme.Hex(0xFFEE88), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true);

            PlayOnBodyHitFeedback(target, "metal", true, fx);
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, target, 380f, 0.62f, spinDeg: 24f, punchScale: 1.40f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalRing, target, 340f, 0.64f, spinDeg: -90f, punchScale: 1.32f));
            fx?.Flash(UiTheme.Hex(0xFFF2AA), 0.26f, 0.42f);
            fx?.ShakeHeavy();
            onImpact?.Invoke();

            Vector2[] boltOffsets = { new Vector2(-24f, -56f), new Vector2(24f, -50f), new Vector2(0f, -62f) };
            for (int i = 0; i < boltOffsets.Length; i++)
            {
                Vector2 hitPt = target + new Vector2(boltOffsets[i].x, 0f);
                _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, target + boltOffsets[i], i == 2 ? 270f : 210f, i == 2 ? 400f : 330f, 0.52f));
                PlayOnBodyHitFeedback(hitPt, "metal", i == 2, fx);
                onHitPulse?.Invoke(hitPt, i == 2);
                yield return new WaitForSeconds(0.13f);
            }
            yield return new WaitForSeconds(0.16f);
        }

        // ── 木 · 青藤连弩手：3 支精准聚焦翠金灵箭 + 连贯受击（普攻）｜ 7 箭聚焦流星箭雨（大招）──

        private IEnumerator PlayWoodNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            int hits = 0;
            float[] arcs = { -16f, 0f, 14f };
            float[] xOffs = { -8f, 0f, 8f };
            float[] yOffs = { -14f, 0f, 14f };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                Vector2 aim = target + new Vector2(xOffs[idx], yOffs[idx]);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _woodArrow, from + new Vector2(30f, yOffs[idx] * 0.25f), aim,
                    arcHeight750: arcs[idx], dur: 0.34f, w750: crit ? 210f : 188f, h750: crit ? 72f : 64f,
                    trailColor: UiTheme.Hex(0x68FF9E), fx: fx, spawnGhosts: true,
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "wood", hits == 2 && crit, fx);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodSlash, aim, 230f, 0.44f, spinDeg: -22f, punchScale: 1.24f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else if (hits == 2)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, target, crit ? 315f : 270f, 0.56f, spinDeg: 45f, punchScale: 1.34f));
                            onImpact?.Invoke();
                        }
                        else
                        {
                            onHitPulse?.Invoke(aim, false);
                        }
                    }));
                yield return new WaitForSeconds(0.08f);
            }
            float guard = 0f;
            while (hits < 3 && guard < 0.72f) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(0.14f);
        }

        private IEnumerator PlayWoodUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(FlyAaaProjectileAndThen(
                _woodArrow, from + new Vector2(30f, -12f), new Vector2(from.x + 140f, 20f),
                arcHeight750: 0f, dur: 0.24f, w750: 215f, h750: 74f,
                trailColor: UiTheme.Hex(0x88FFB4), fx: fx, spawnGhosts: true, onArrive: null));
            _host.StartCoroutine(PlayAaaImpactRoutine(_woodLotus, ground + new Vector2(0f, -18f), 270f, 0.92f, spinDeg: 28f, punchScale: 1.20f));
            yield return new WaitForSeconds(0.22f);

            int hits = 0;
            for (int i = 0; i < 7; i++)
            {
                // 全部紧锁怪物身躯中心（±26px），绝不脱靶打到空地！
                float rx = UnityEngine.Random.Range(-26f, 26f);
                float ry = UnityEngine.Random.Range(-24f, 20f);
                Vector2 sky = new Vector2(target.x - 195f + rx * 0.4f, 18f);
                Vector2 aim = target + new Vector2(rx, ry);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _woodArrow, sky, aim, arcHeight750: 0f, dur: 0.30f, w750: 220f, h750: 76f,
                    trailColor: UiTheme.Hex(0x6EFF9E), fx: fx, spawnGhosts: true,
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "wood", hits == 3 || hits == 6, fx);
                        if (hits == 3)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, target, 355f, 0.68f, spinDeg: 62f, punchScale: 1.36f));
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodSlash, target, 310f, 0.54f, spinDeg: -32f, punchScale: 1.28f));
                            fx?.ShakeHeavy();
                            onImpact?.Invoke();
                        }
                        else
                        {
                            if (hits == 6)
                                _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, aim, 280f, 0.54f, spinDeg: -48f, punchScale: 1.25f));
                            onHitPulse?.Invoke(aim, hits == 6);
                        }
                    }));
                yield return new WaitForSeconds(0.075f);
            }
            yield return new WaitForSeconds(0.38f);
            if (hits < 3) onImpact?.Invoke();
        }

        // ── 水 · 玄冰龙皇：双发聚焦冰矛连贯破冰（普攻）｜ 极寒龙息巨流精准直冲胸口（大招）──

        private IEnumerator PlayWaterNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            int hits = 0;
            float[] yOffs = { -12f, 12f };
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                Vector2 aim = target + new Vector2(idx == 0 ? -6f : 6f, yOffs[idx]);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _waterSpear, from + new Vector2(34f, -8f + yOffs[idx] * 0.3f), aim,
                    arcHeight750: idx == 0 ? -14f : 12f, dur: 0.34f, w750: crit ? 226f : 202f, h750: crit ? 78f : 70f,
                    trailColor: UiTheme.Hex(0x6EE4FF), fx: fx, spawnGhosts: true,
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "water", hits == 2 && crit, fx);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, aim, 215f, 0.52f, spinDeg: -55f, punchScale: 1.24f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target, crit ? 325f : 280f, 0.58f, spinDeg: 28f, punchScale: 1.34f));
                            PlayElementImpactSheet(target, "water", size750: crit ? 275f : 215f, heavy: crit);
                            onImpact?.Invoke();
                        }
                    }));
                yield return new WaitForSeconds(0.10f);
            }
            float guard = 0f;
            while (hits < 2 && guard < 0.72f) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(0.14f);
        }

        private IEnumerator PlayWaterUltimateRoutine(Vector2 from, Vector2 target, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            Vector2 mouth = from + new Vector2(40f, -12f);
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, mouth, 185f, 0.72f, spinDeg: 95f, punchScale: 1.15f));
            _host.StartCoroutine(PlayAaaBeamStreamRoutine(_waterBeam, mouth, target, height750: 196f, dur: 0.66f));
            fx?.Flash(UiTheme.Hex(0x7AE8FF), 0.28f, 0.36f);
            yield return new WaitForSeconds(0.22f);

            PlayOnBodyHitFeedback(target, "water", true, fx);
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target, 385f, 0.68f, spinDeg: 36f, punchScale: 1.38f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, target, 340f, 0.72f, spinDeg: -75f, punchScale: 1.30f));
            PlayElementImpactSheet(target, "water", size750: 330f, heavy: true);
            fx?.ShakeHeavy();
            onImpact?.Invoke();
            yield return new WaitForSeconds(0.20f);

            PlayOnBodyHitFeedback(target + new Vector2(-12f, 10f), "water", true, fx);
            onHitPulse?.Invoke(target, true);
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target + new Vector2(-14f, 12f), 290f, 0.56f, spinDeg: -30f, punchScale: 1.25f));
            yield return new WaitForSeconds(0.20f);
        }

        // ── 火 · 炽羽火狐：双发聚焦凤焰火球连爆（普攻）｜ 凤翼烈焰斩 + 三连聚焦陨星（大招）──

        private IEnumerator PlayFireNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            int hits = 0;
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                float arc = idx == 0 ? -22f : 16f;
                Vector2 aim = target + new Vector2(idx == 0 ? -8f : 8f, idx == 0 ? -8f : 8f);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _fireOrb, from + new Vector2(30f, -8f), aim,
                    arcHeight750: arc, dur: 0.36f, w750: crit ? 224f : 198f, h750: crit ? 112f : 98f,
                    trailColor: UiTheme.Hex(0xFF7B24), fx: fx, spawnGhosts: true,
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "fire", hits == 2 && crit, fx);
                        _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, aim, crit ? 320f : 275f, 0.54f, spinDeg: 22f, punchScale: 1.35f));
                        PlayElementImpactSheet(aim, "fire", size750: crit ? 260f : 210f, heavy: crit);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, target + new Vector2(0f, 16f), 245f, 0.56f, spinDeg: 68f, punchScale: 1.24f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else
                        {
                            onImpact?.Invoke();
                        }
                    }));
                yield return new WaitForSeconds(0.11f);
            }
            float guard = 0f;
            while (hits < 2 && guard < 0.76f) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(0.14f);
        }

        private IEnumerator PlayFireUltimateRoutine(Vector2 from, Vector2 target, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, from + new Vector2(0f, 18f), 220f, 0.86f, spinDeg: 90f, punchScale: 1.18f));
            _host.StartCoroutine(FlyAaaProjectileAndThen(
                _fireSlash, from + new Vector2(32f, -4f), target, arcHeight750: -18f, dur: 0.32f,
                w750: 270f, h750: 215f, trailColor: UiTheme.Hex(0xFF6A1A), fx: fx, spawnGhosts: true,
                onArrive: () => { PlayOnBodyHitFeedback(target, "fire", false, fx); onHitPulse?.Invoke(target, false); }));
            yield return new WaitForSeconds(0.16f);

            Vector2[] aims =
            {
                target + new Vector2(-22f, -12f),
                target + new Vector2(20f, 12f),
                target + new Vector2(0f, -4f),
            };
            int hits = 0;
            for (int i = 0; i < aims.Length; i++)
            {
                int idx = i;
                Vector2 sky = new Vector2(aims[idx].x - 210f, 14f);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _fireOrb, sky, aims[idx], arcHeight750: 0f, dur: 0.34f,
                    w750: idx == 2 ? 268f : 222f, h750: idx == 2 ? 132f : 110f,
                    trailColor: UiTheme.Hex(0xFF8C24), fx: fx, spawnGhosts: true,
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aims[idx], "fire", true, fx);
                        _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, aims[idx], idx == 2 ? 390f : 310f, 0.64f, spinDeg: idx * 24f, punchScale: 1.40f));
                        PlayElementImpactSheet(aims[idx], "fire", size750: idx == 2 ? 350f : 275f, heavy: true);
                        fx?.ShakeHeavy();
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, target + new Vector2(0f, 20f), 320f, 0.78f, spinDeg: 110f, punchScale: 1.30f));
                            fx?.Flash(UiTheme.Hex(0xFF9436), 0.28f, 0.40f);
                            onImpact?.Invoke();
                        }
                        else
                        {
                            onHitPulse?.Invoke(aims[idx], idx == 2);
                        }
                    }));
                yield return new WaitForSeconds(0.15f);
            }
            yield return new WaitForSeconds(0.38f);
            if (hits == 0) onImpact?.Invoke();
        }

        // ── 土 · 磐石守卫：岩浪直撞敌躯 + 胸下破土巨晶（普攻）｜ 昆仑地脉五柱聚焦爆破（大招）──

        private IEnumerator PlayEarthNormalRoutine(Vector2 from, Vector2 target, Vector2 ground, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            // 震荡岩浪直冲怪物身躯下盘（精准贯穿 target，不再停在怪物身前空地！）
            Vector2 hitBody = new Vector2(target.x, Mathf.Lerp(target.y, ground.y, 0.35f));
            yield return FlyAaaProjectileRoutine(
                _earthWave, new Vector2(from.x + 36f, ground.y - 34f), hitBody,
                arcHeight750: 0f, dur: 0.34f, w750: crit ? 245f : 212f, h750: crit ? 202f : 176f,
                trailColor: UiTheme.Hex(0xFFCB62), fx: fx, rotateToVel: false, keepUprightBiasDeg: 0f, spawnGhosts: true);

            PlayOnBodyHitFeedback(target, "earth", crit, fx);
            _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, ground, 270f, 0.72f));
            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, ground, crit ? 275f : 238f, 0.62f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, target, crit ? 315f : 270f, 0.58f, spinDeg: 0f, punchScale: 1.34f));
            fx?.Burst(target.x, target.y, UiTheme.Hex(0xFFD266), count: 16, speed: 390f, size: 15f, life: 0.46f, gravity: 480f);
            if (crit) fx?.ShakeMedium();
            onImpact?.Invoke();
            yield return new WaitForSeconds(0.16f);
        }

        private IEnumerator PlayEarthUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, ground, 360f, 1.05f));
            yield return FlyAaaProjectileRoutine(
                _earthWave, new Vector2(from.x + 36f, ground.y - 40f), new Vector2(target.x, Mathf.Lerp(target.y, ground.y, 0.32f)),
                arcHeight750: 0f, dur: 0.34f, w750: 290f, h750: 240f,
                trailColor: UiTheme.Hex(0xFFD468), fx: fx, rotateToVel: false, keepUprightBiasDeg: 0f, spawnGhosts: true);

            fx?.Flash(UiTheme.Hex(0xFFD67A), 0.26f, 0.36f);
            // 5 根石晶柱紧围怪物躯干破土（±44px 聚焦打击，零脱靶！）
            float[] xOffs = { -44f, 44f, -22f, 22f, 0f };
            float[] heights = { 215f, 222f, 260f, 265f, 325f };
            for (int i = 0; i < xOffs.Length; i++)
            {
                Vector2 pt = new Vector2(ground.x + xOffs[i], ground.y + UnityEngine.Random.Range(-8f, 10f));
                Vector2 hitPt = new Vector2(target.x + xOffs[i] * 0.55f, target.y);
                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, pt, heights[i], 0.72f));
                PlayOnBodyHitFeedback(hitPt, "earth", i >= 2, fx);
                fx?.Burst(hitPt.x, hitPt.y, UiTheme.Hex(0xFFD66A), count: 12, speed: 420f, size: 16f, life: 0.48f, gravity: 500f);
                if (i == 2)
                {
                    _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, target, 390f, 0.72f, spinDeg: 0f, punchScale: 1.40f));
                    fx?.ShakeHeavy();
                    onImpact?.Invoke();
                }
                else
                {
                    onHitPulse?.Invoke(hitPt, i == 4);
                }
                yield return new WaitForSeconds(0.085f);
            }
            yield return new WaitForSeconds(0.24f);
        }

        // ── 辅助：治疗手绘灵莲 / 护盾光罩 / 首领重砸 ──

        public void PlayHealLotus(Vector2 center750)
        {
            if (_layerRt == null || _woodLotus == null) return;
            _host.StartCoroutine(PlayAaaImpactRoutine(_woodLotus, center750, 290f, 0.92f, spinDeg: 24f, punchScale: 1.18f));
            PlayTalismanCircle(center750 + new Vector2(0f, 44f), "wood", diameter750: 270f, duration: 0.88f);
        }

        public void PlayShieldDome(Vector2 groundCenter750)
        {
            if (_layerRt == null || _shieldDomeSp == null) return;
            _host.StartCoroutine(PlayExpandingSpriteRoutine(_shieldDomeSp, groundCenter750 + new Vector2(0f, -72f), 330f, 175f, 0.92f, Color.white, spinDeg: 0f, additive: true));
        }

        public void PlayBossSlamWave(Vector2 from750, Vector2 targetCenter750, Vector2 targetGround750, string element, bool heavy, bool hitShield = false)
        {
            if (hitShield)
            {
                // 怪物攻击命中护盾外壁：在护盾右侧受击面爆开青蓝格挡冲击环与护盾火花，绝不穿透压在宠物身上！
                _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing != null ? _waterRing : _metalRing, targetCenter750, heavy ? 260f : 210f, 0.44f, spinDeg: 35f, punchScale: 1.24f));
                return;
            }
            _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, targetGround750, heavy ? 340f : 250f, 0.74f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, targetCenter750 + new Vector2(0f, 16f), heavy ? 320f : 240f, 0.60f, spinDeg: 0f, punchScale: 1.28f));
            if (heavy)
            {
                PlayElementImpactSheet(targetCenter750, element, size750: 300f, heavy: true);
            }
        }

        /// <summary>心珠消除导流：亮翠治疗灵珠直接弧线飞入英雄血条增长端，而非飞向宠物。</summary>
        public void PlayHealConduitToBar(Vector2 from750, Vector2 barEdge750, Action onArrive)
        {
            if (_layerRt == null) { onArrive?.Invoke(); return; }
            _host.StartCoroutine(PlayHealConduitRoutine(from750, barEdge750, onArrive));
        }

        private IEnumerator PlayHealConduitRoutine(Vector2 from750, Vector2 to750, Action onArrive)
        {
            var plusSp = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_heal_plus.png");
            var sp = plusSp != null ? plusSp : (_petalSp != null ? _petalSp : UiSprites.Circle(UiTheme.Hex(0x6CFFA8), Color.white, 1f, 32));
            var img = UiKit.CreateImage("FxHealConduit", _layerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;

            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, from750.x, from750.y, 30f, 30f);

            Vector2 mid = (from750 + to750) * 0.5f + new Vector2(UnityEngine.Random.Range(-36f, 36f), -44f);
            float t = 0f;
            const float dur = 0.28f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float inv = 1f - u;
                Vector2 p = inv * inv * from750 + 2f * inv * u * mid + u * u * to750;
                rt.anchoredPosition = _L.Pos(p.x, p.y);
                rt.localScale = Vector3.one * Mathf.Lerp(0.70f, 1.30f, Mathf.Sin(u * Mathf.PI));
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
            onArrive?.Invoke();
        }

        // ══════════════════════════════════════════════════════════════
        //  3. AAA 光学反预乘渲染原语（高饱和清晰 AlphaBlend + 流光拖尾残影！）
        // ══════════════════════════════════════════════════════════════

        public void PlayElementImpactSheet(Vector2 pos750, string element, float size750 = 260f, bool heavy = false)
        {
            if (_layerRt == null) return;
            Texture2D sheet;
            Color tint = Color.white;
            float dur = heavy ? 0.62f : 0.48f;
            switch (element)
            {
                case "fire": sheet = _expSheet; break;
                case "water": sheet = _frostSheet; break;
                case "wood": sheet = _boltSheet; tint = UiTheme.Hex(0x88FFAA); break;
                case "earth": sheet = _expSheet; tint = UiTheme.Hex(0xFFD06A); break;
                default: sheet = _boltSheet; tint = UiTheme.Hex(0xFFE886); break;
            }
            if (sheet == null) return;
            _host.StartCoroutine(PlaySheet4x4Routine(sheet, pos750, size750 * (heavy ? 1.18f : 1f), dur, tint));
        }

        public void PlayTalismanCircle(Vector2 groundPos750, string element, float diameter750 = 190f, float duration = 0.85f)
        {
            if (_layerRt == null || _talismanSp == null) return;
            Color col = BattleLayoutMetrics.FxElementColor(element);
            _host.StartCoroutine(PlayExpandingSpriteRoutine(_talismanSp, groundPos750, diameter750, diameter750 * 0.36f, duration, col, spinDeg: 58f, additive: true));
        }

        public void PlayEnergyConduit(Vector2 from750, Vector2 to750, string element, Action onArrive = null)
        {
            if (_layerRt == null) { onArrive?.Invoke(); return; }
            _host.StartCoroutine(PlayEnergyConduitRoutine(from750, to750, element, onArrive));
        }

        private IEnumerator FlyAaaProjectileAndThen(
            Sprite sp, Vector2 from750, Vector2 to750, float arcHeight750, float dur,
            float w750, float h750, Color trailColor, BattleFxController fx, bool spawnGhosts, Action onArrive)
        {
            yield return FlyAaaProjectileRoutine(sp, from750, to750, arcHeight750, dur, w750, h750, trailColor, fx, true, 0f, spawnGhosts);
            onArrive?.Invoke();
        }

        private IEnumerator FlyAaaProjectileRoutine(
            Sprite sp, Vector2 from750, Vector2 to750, float arcHeight750, float dur,
            float w750, float h750, Color trailColor, BattleFxController fx,
            bool rotateToVel, float keepUprightBiasDeg, bool spawnGhosts)
        {
            if (_layerRt == null || sp == null) yield break;

            // 外层加法柔光底 + 主层高饱和反预乘清晰手绘体（在明亮日光青玉地面上既鲜明锐利又自带发光感！）
            var glowImg = UiKit.CreateImage("AaaProjGlow", _layerRt, new Color(trailColor.r, trailColor.g, trailColor.b, 0.55f));
            glowImg.sprite = sp;
            glowImg.preserveAspect = true;
            if (BattleMaterials.Additive != null) glowImg.material = BattleMaterials.Additive;
            var glowRt = (RectTransform)glowImg.transform;
            _L.SetCenter(glowRt, from750.x, from750.y, w750 * 1.18f, h750 * 1.18f);

            var mainImg = UiKit.CreateImage("AaaProjMain", _layerRt, Color.white);
            mainImg.sprite = sp;
            mainImg.preserveAspect = true;
            var mainRt = (RectTransform)mainImg.transform;
            _L.SetCenter(mainRt, from750.x, from750.y, w750, h750);

            Vector2 mid = (from750 + to750) * 0.5f + new Vector2(0f, arcHeight750);
            float t = 0f;
            int step = 0;

            while (t < dur && mainRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                // 丝滑加速飞行曲线：起手清晰可见，中段平稳流光，入体瞬间强劲加速！
                float eased = u < 0.25f
                    ? (u / 0.25f) * 0.22f
                    : 0.22f + Mathf.Pow((u - 0.25f) / 0.75f, 1.25f) * 0.78f;
                float inv = 1f - eased;
                Vector2 p = inv * inv * from750 + 2f * inv * eased * mid + eased * eased * to750;
                Vector2 vel = 2f * inv * (mid - from750) + 2f * eased * (to750 - mid);
                float deg = rotateToVel ? (-Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg + keepUprightBiasDeg) : keepUprightBiasDeg;

                float popScale = u < 0.14f ? Mathf.Lerp(0.55f, 1.04f, u / 0.14f) : 1f + u * 0.08f;
                Vector2 uPos = _L.Pos(p.x, p.y);
                mainRt.anchoredPosition = uPos;
                mainRt.localEulerAngles = new Vector3(0f, 0f, deg);
                mainRt.localScale = Vector3.one * popScale;

                glowRt.anchoredPosition = uPos;
                glowRt.localEulerAngles = new Vector3(0f, 0f, deg);
                glowRt.localScale = Vector3.one * (popScale * 1.06f);

                if (++step % 2 == 0)
                {
                    fx?.Burst(p.x, p.y, trailColor, count: 3, speed: 55f, size: 11f, life: 0.20f, gravity: 0f, additive: true);
                    if (spawnGhosts && step % 4 == 0)
                    {
                        _host.StartCoroutine(FadeGhostRoutine(sp, uPos, deg, w750 * popScale * 0.92f, h750 * popScale * 0.92f, trailColor, 0.18f));
                    }
                }
                yield return null;
            }
            if (glowRt != null) UnityEngine.Object.Destroy(glowRt.gameObject);
            if (mainRt != null) UnityEngine.Object.Destroy(mainRt.gameObject);
        }

        private IEnumerator FadeGhostRoutine(Sprite sp, Vector2 unityPos, float deg, float w750, float h750, Color tint, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaGhost", _layerRt, new Color(tint.r, tint.g, tint.b, 0.42f));
            img.sprite = sp;
            img.preserveAspect = true;
            if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
            var rt = (RectTransform)img.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = unityPos;
            rt.sizeDelta = new Vector2(_L.Px(w750), _L.Px(h750));
            rt.localEulerAngles = new Vector3(0f, 0f, deg);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                img.color = new Color(tint.r, tint.g, tint.b, 0.42f * (1f - u));
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.72f, u);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayAaaImpactRoutine(Sprite sp, Vector2 pos750, float size750, float dur, float spinDeg, float punchScale)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaImpact", _layerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, pos750.x, pos750.y, size750, size750);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float sc = u < 0.20f
                    ? Mathf.Lerp(0.32f, punchScale, BattleEasings.OutBack(u / 0.20f))
                    : Mathf.Lerp(punchScale, punchScale * 1.12f, (u - 0.20f) / 0.80f);
                float alpha = u < 0.52f ? 1f : 1f - Mathf.Pow((u - 0.52f) / 0.48f, 1.35f);
                rt.localScale = Vector3.one * sc;
                if (Mathf.Abs(spinDeg) > 0.1f) rt.localEulerAngles = new Vector3(0f, 0f, u * spinDeg);
                img.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayAaaBoltStrikeRoutine(Sprite sp, Vector2 pos750, float w750, float h750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaBolt", _layerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, pos750.x, pos750.y, w750, h750);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float flicker = u < 0.45f ? (0.85f + 0.15f * Mathf.Sin(u * 90f)) : (1f - (u - 0.45f) / 0.55f);
                float sx = u < 0.14f ? Mathf.Lerp(0.4f, 1.15f, u / 0.14f) : Mathf.Lerp(1.15f, 0.72f, u);
                rt.localScale = new Vector3(sx, 1f, 1f);
                img.color = new Color(1f, 1f, 1f, Mathf.Clamp01(flicker));
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayAaaBeamStreamRoutine(Sprite sp, Vector2 from750, Vector2 to750, float height750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaBeam", _layerRt, Color.white);
            img.sprite = sp;
            var rt = (RectTransform)img.transform;
            Vector2 delta = to750 - from750;
            float dist750 = Mathf.Max(140f, delta.magnitude);
            float deg = -Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = _L.Pos(from750.x, from750.y);
            rt.localEulerAngles = new Vector3(0f, 0f, deg);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float lenMul = Mathf.Clamp01(u / 0.22f);
                float hPulse = u < 0.72f ? (1f + Mathf.Sin(u * 42f) * 0.08f) : Mathf.Lerp(1f, 0.12f, (u - 0.72f) / 0.28f);
                float alpha = u > 0.72f ? 1f - (u - 0.72f) / 0.28f : 1f;
                rt.sizeDelta = new Vector2(_L.Px(dist750 * lenMul), _L.Px(height750 * hPulse));
                img.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayAaaSpireEruptRoutine(Sprite sp, Vector2 groundPos750, float height750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaEarthSpire", _layerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;
            var rt = (RectTransform)img.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.08f);
            rt.anchoredPosition = _L.Pos(groundPos750.x, groundPos750.y);
            rt.sizeDelta = new Vector2(_L.Px(height750 * 0.90f), _L.Px(height750));

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float sy = u < 0.20f ? BattleEasings.OutBack(u / 0.20f) : (u > 0.72f ? Mathf.Lerp(1f, 0.2f, (u - 0.72f) / 0.28f) : 1f);
                float alpha = u > 0.72f ? 1f - (u - 0.72f) / 0.28f : 1f;
                rt.localScale = new Vector3(1f, Mathf.Max(0.08f, sy), 1f);
                img.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayAaaGroundSealRoutine(Sprite sp, Vector2 groundPos750, float width750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = UiKit.CreateImage("AaaGroundSeal", _layerRt, Color.white);
            img.sprite = sp;
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, groundPos750.x, groundPos750.y, width750, width750 * 0.56f);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float sc = u < 0.20f ? Mathf.Lerp(0.45f, 1.05f, BattleEasings.OutQuad(u / 0.20f)) : Mathf.Lerp(1.05f, 1.14f, u);
                float alpha = u > 0.65f ? 1f - (u - 0.65f) / 0.35f : 1f;
                rt.localScale = Vector3.one * sc;
                img.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayChargePulseRoutine(Sprite sp, Vector2 pos750, float size750, float dur)
        {
            var img = UiKit.CreateImage("AaaChargeHalo", _layerRt, Color.white);
            img.sprite = sp;
            img.preserveAspect = true;
            if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, pos750.x, pos750.y, size750, size750);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                // Converge inward sharply right before release!
                float sc = Mathf.Lerp(1.32f, 0.42f, BattleEasings.InQuad(u));
                float alpha = Mathf.Sin(u * Mathf.PI) * 0.92f;
                rt.localScale = Vector3.one * sc;
                rt.localEulerAngles = new Vector3(0f, 0f, u * 110f);
                img.color = new Color(1f, 1f, 1f, alpha);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlayExpandingSpriteRoutine(Sprite sp, Vector2 pos750, float w750, float h750, float dur, Color tint, float spinDeg, bool additive)
        {
            var img = UiKit.CreateImage("FxOverlay", _layerRt, tint);
            img.sprite = sp;
            if (additive && BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, pos750.x, pos750.y, w750, h750);

            float t = 0f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float fade = u < 0.20f ? (u / 0.20f) : (u > 0.68f ? 1f - (u - 0.68f) / 0.32f : 1f);
                float sc = Mathf.Lerp(0.65f, 1.14f, Mathf.Min(1f, u * 1.4f));
                rt.localScale = Vector3.one * sc;
                if (Mathf.Abs(spinDeg) > 0.1f) rt.localEulerAngles = new Vector3(0f, 0f, u * spinDeg);
                img.color = new Color(tint.r, tint.g, tint.b, fade * 0.92f);
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
        }

        private IEnumerator PlaySheet4x4Routine(Texture2D sheet, Vector2 pos750, float size750, float dur, Color tint)
        {
            var go = new GameObject("FxSheet4x4", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(_layerRt, false);
            var raw = go.GetComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = sheet;
            raw.color = tint;
            if (BattleMaterials.Additive != null) raw.material = BattleMaterials.Additive;

            var rt = (RectTransform)go.transform;
            _L.SetCenter(rt, pos750.x, pos750.y, size750, size750);

            float t = 0f;
            while (t < dur && raw != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                int frame = Mathf.Min(15, Mathf.FloorToInt(u * 16f));
                int gx = frame % 4;
                int gy = frame / 4;
                raw.uvRect = new Rect(gx * 0.25f, 1f - (gy + 1) * 0.25f, 0.25f, 0.25f);
                rt.localScale = Vector3.one * Mathf.Lerp(0.84f, 1.15f, u);
                yield return null;
            }
            if (go != null) UnityEngine.Object.Destroy(go);
        }

        private IEnumerator PlayEnergyConduitRoutine(Vector2 from750, Vector2 to750, string element, Action onArrive)
        {
            Color col = BattleLayoutMetrics.FxElementColor(element);
            var sp = _petalSp != null ? _petalSp : UiSprites.Circle(Color.white, Color.clear, 0f, 32);
            var img = UiKit.CreateImage("FxConduit", _layerRt, col);
            img.sprite = sp;
            if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;

            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, from750.x, from750.y, 28f, 28f);

            Vector2 mid = (from750 + to750) * 0.5f + new Vector2(UnityEngine.Random.Range(-42f, 42f), -58f);
            float t = 0f;
            const float dur = 0.28f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float inv = 1f - u;
                Vector2 p = inv * inv * from750 + 2f * inv * u * mid + u * u * to750;
                rt.anchoredPosition = _L.Pos(p.x, p.y);
                rt.localScale = Vector3.one * Mathf.Lerp(0.75f, 1.38f, Mathf.Sin(u * Mathf.PI));
                yield return null;
            }
            if (rt != null) UnityEngine.Object.Destroy(rt.gameObject);
            onArrive?.Invoke();
        }
    }
}
