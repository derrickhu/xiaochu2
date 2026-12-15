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
        private BattleFxImagePool _imgPool;
        private BattleFxRawImagePool _rawPool;
        private Sprite _hitCoreFlashSp;
        private Sprite _healPlusSp;

        // 16-frame volumetric sheets & Uber Shader textures
        private Texture2D _noiseTex;
        private Texture2D _expSheet;
        private Texture2D _frostSheet;
        private Texture2D _boltSheet;
        private Sprite _talismanSp;
        private Sprite _petalSp;
        private Sprite _shieldDomeSp;

        // 20 Base + 16 Enhanced AAA Hand-Painted Optical-Alpha VFX Sprites (Extreme 5-Element + Heart Differentiation)
        private Sprite _metalSlash, _metalXBurst, _metalBolt, _metalRing, _metalSwordWave, _metalThunderSpear;
        private Sprite _woodArrow, _woodBurst, _woodSlash, _woodLotus, _woodGaleBlade, _woodThornVine;
        private Sprite _waterSpear, _waterBurst, _waterBeam, _waterRing, _iceClawSlash, _iceCrystalSpire;
        private Sprite _fireOrb, _fireBurst, _fireSlash, _fireVortex, _fireDragonFlame, _firePillar;
        private Sprite _earthSpire, _earthBurst, _earthWave, _earthCrack;
        private Sprite _moteFire, _moteWater, _moteWood, _moteMetal, _moteEarth, _moteHeart;
        private bool _allResourcesBound;

        public Sprite PetalSprite
        {
            get
            {
                if (_petalSp == null) _petalSp = AssetLoader.LoadSpriteSync("images/fx/fx_petal_mote.png");
                return _petalSp;
            }
        }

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
            "images/fx/fx_aaa_ice_claw_slash.png",
            "images/fx/fx_aaa_ice_crystal_spire.png",
            "images/fx/fx_aaa_fire_dragon_flame.png",
            "images/fx/fx_aaa_fire_pillar.png",
            "images/fx/fx_aaa_metal_sword_wave.png",
            "images/fx/fx_aaa_metal_thunder_spear.png",
            "images/fx/fx_aaa_wood_gale_blade.png",
            "images/fx/fx_aaa_wood_thorn_vine.png",
            "images/fx/fx_mote_fire.png",
            "images/fx/fx_mote_water.png",
            "images/fx/fx_mote_wood.png",
            "images/fx/fx_mote_metal.png",
            "images/fx/fx_mote_earth.png",
            "images/fx/fx_mote_heart.png",
            "images/fx/fx_tactical_beam.png",
            "images/fx/fx_tactical_vdp_prism.png",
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
            BattleSubCanvas.Attach(_layerRt, interactive: false);
            // 首帧仅建 4 槽轻量池且零同步磁盘/Resources 阻塞加载：若首页预热已完成则 O(1) 命中缓存，否则第 2~7 帧无感分帧补齐
            _imgPool = new BattleFxImagePool(_layerRt, prewarmCount: 4, maxCached: 96);
            _rawPool = new BattleFxRawImagePool(_layerRt, prewarmCount: 0, maxCached: 12);
            _allResourcesBound = false;
            BindCachedResourcesOnly();
            if (Application.isPlaying && _host != null)
            {
                _host.StartCoroutine(WarmDeferredRoutine());
            }
        }

        private void BindCachedResourcesOnly()
        {
            _noiseTex = _cachedNoiseTex;
            _expSheet = _cachedExpSheet;
            _frostSheet = _cachedFrostSheet;
            _boltSheet = _cachedBoltSheet;

            _hitCoreFlashSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png");
            _healPlusSp = AssetLoader.TryGetCachedSprite("images/fx/status/fx_status_heal_plus.png");
            _talismanSp = AssetLoader.TryGetCachedSprite("images/fx/fx_talisman_ring.png");
            _petalSp = AssetLoader.TryGetCachedSprite("images/fx/fx_petal_mote.png");
            _shieldDomeSp = AssetLoader.TryGetCachedSprite("images/fx/fx_shield_dome.png");

            _metalSlash = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_slash.png");
            _metalXBurst = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_xburst.png");
            _metalBolt = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_bolt.png");
            _metalRing = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_ring.png");
            _metalSwordWave = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_sword_wave.png") ?? _metalSlash;
            _metalThunderSpear = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_metal_thunder_spear.png") ?? _metalSlash;

            _woodArrow = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_arrow.png");
            _woodBurst = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_burst.png");
            _woodSlash = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_slash.png");
            _woodLotus = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_lotus.png");
            _woodGaleBlade = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_gale_blade.png") ?? _woodSlash;
            _woodThornVine = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_wood_thorn_vine.png") ?? _woodSlash;

            _waterSpear = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_water_spear.png");
            _waterBurst = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_water_burst.png");
            _waterBeam = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_water_beam.png");
            _waterRing = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_water_ring.png");
            _iceClawSlash = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_ice_claw_slash.png") ?? _waterSpear;
            _iceCrystalSpire = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_ice_crystal_spire.png") ?? _waterBurst;

            _fireOrb = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_orb.png");
            _fireBurst = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_burst.png");
            _fireSlash = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_slash.png");
            _fireVortex = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_vortex.png");
            _fireDragonFlame = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_dragon_flame.png") ?? _fireOrb;
            _firePillar = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_fire_pillar.png") ?? _fireBurst;

            _earthSpire = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_earth_spire.png");
            _earthBurst = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_earth_burst.png");
            _earthWave = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_earth_wave.png");
            _earthCrack = AssetLoader.TryGetCachedSprite("images/fx/fx_aaa_earth_crack.png");

            _moteFire = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_fire.png");
            _moteWater = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_water.png");
            _moteWood = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_wood.png");
            _moteMetal = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_metal.png");
            _moteEarth = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_earth.png");
            _moteHeart = AssetLoader.TryGetCachedSprite("images/fx/fx_mote_heart.png");

            if (_noiseTex != null && _expSheet != null && _frostSheet != null && _boltSheet != null
                && _metalSlash != null && _woodArrow != null && _waterSpear != null && _fireOrb != null && _earthSpire != null
                && _hitCoreFlashSp != null && _moteHeart != null)
            {
                _allResourcesBound = true;
            }
        }

        /// <summary>进局内第 2 帧起静默分帧预热未命中的 VFX 贴图与对象池，绝不阻塞点击进入当帧。</summary>
        public IEnumerator WarmDeferredRoutine()
        {
            // 避让首帧与第 1 帧（棋盘/宠栏/BGM 启动），第 2 帧起平滑补齐对象池与未缓存特效贴图
            yield return null;
            yield return null;
            if (_layerRt == null) yield break;
            _imgPool?.PrewarmStep(10);
            _rawPool?.PrewarmStep(2);
            yield return null;
            if (_layerRt == null) yield break;
            _imgPool?.PrewarmStep(10);
            _rawPool?.PrewarmStep(2);

            if (_allResourcesBound) yield break;

            if (_cachedNoiseTex == null)
            {
                _cachedNoiseTex = Resources.Load<Texture2D>("Art/images/fx/fx_noise_tile");
                if (_cachedNoiseTex != null) _cachedNoiseTex.wrapMode = TextureWrapMode.Repeat;
                yield return null;
            }
            if (_cachedExpSheet == null)
            {
                _cachedExpSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_explosion");
                yield return null;
            }
            if (_cachedFrostSheet == null)
            {
                _cachedFrostSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_frost");
                yield return null;
            }
            if (_cachedBoltSheet == null)
            {
                _cachedBoltSheet = Resources.Load<Texture2D>("Art/images/fx/fx_sheet_lightning");
                yield return null;
            }

            int loadedThisFrame = 0;
            for (int i = 0; i < PrewarmSpritePaths.Length; i++)
            {
                if (AssetLoader.TryGetCachedSprite(PrewarmSpritePaths[i]) != null) continue;
                _ = AssetLoader.LoadSpriteSync(PrewarmSpritePaths[i]);
                loadedThisFrame++;
                if (loadedThisFrame >= 4)
                {
                    loadedThisFrame = 0;
                    yield return null;
                }
            }
            EnsureResourcesLoaded();
        }

        /// <summary>任意战斗特效播放前的幂等兜底：确保 100% 贴图已绑定，即使玩家极速首帧开大也不缺图。</summary>
        public void EnsureResourcesLoaded()
        {
            if (_allResourcesBound) return;
            _allResourcesBound = true;

            _hitCoreFlashSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png");
            _healPlusSp = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_heal_plus.png");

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
            _metalSwordWave = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_sword_wave.png") ?? _metalSlash;
            _metalThunderSpear = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_thunder_spear.png") ?? _metalSlash;

            _woodArrow = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_arrow.png");
            _woodBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_burst.png");
            _woodSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_slash.png");
            _woodLotus = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_lotus.png");
            _woodGaleBlade = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_gale_blade.png") ?? _woodSlash;
            _woodThornVine = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_wood_thorn_vine.png") ?? _woodSlash;

            _waterSpear = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_spear.png");
            _waterBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_burst.png");
            _waterBeam = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_beam.png");
            _waterRing = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_water_ring.png");
            _iceClawSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_ice_claw_slash.png") ?? _waterSpear;
            _iceCrystalSpire = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_ice_crystal_spire.png") ?? _waterBurst;

            _fireOrb = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_orb.png");
            _fireBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_burst.png");
            _fireSlash = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_slash.png");
            _fireVortex = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_vortex.png");
            _fireDragonFlame = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_dragon_flame.png") ?? _fireOrb;
            _firePillar = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_pillar.png") ?? _fireBurst;

            _earthSpire = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_spire.png");
            _earthBurst = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_burst.png");
            _earthWave = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_wave.png");
            _earthCrack = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_crack.png");

            _moteFire = AssetLoader.LoadSpriteSync("images/fx/fx_mote_fire.png");
            _moteWater = AssetLoader.LoadSpriteSync("images/fx/fx_mote_water.png");
            _moteWood = AssetLoader.LoadSpriteSync("images/fx/fx_mote_wood.png");
            _moteMetal = AssetLoader.LoadSpriteSync("images/fx/fx_mote_metal.png");
            _moteEarth = AssetLoader.LoadSpriteSync("images/fx/fx_mote_earth.png");
            _moteHeart = AssetLoader.LoadSpriteSync("images/fx/fx_mote_heart.png");
        }

        // ══════════════════════════════════════════════════════════════
        //  前置蓄力闪耀（让玩家清晰看到「哪只灵宠要出招了！」）
        // ══════════════════════════════════════════════════════════════

        private Image RentImg(string name, Color color, Sprite sprite, Material mat = null, bool preserveAspect = true)
        {
            if (!_allResourcesBound) EnsureResourcesLoaded();
            if (_imgPool != null) return _imgPool.Rent(name, color, sprite, mat, preserveAspect);
            var img = UiKit.CreateImage(name, _layerRt, color);
            img.sprite = sprite;
            img.preserveAspect = preserveAspect;
            if (mat != null) img.material = mat;
            return img;
        }

        private void ReturnImg(Image img)
        {
            if (img == null) return;
            if (_imgPool != null) _imgPool.Return(img);
            else UnityEngine.Object.Destroy(img.gameObject);
        }

        public void PlayCastChargeHalo(Vector2 casterPos750, PetRigArchetype arch, string element)
        {
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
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
            bool isCrit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse = null,
            string petRole = null, bool isSubElement = false, float animSpeed = 1f)
        {
            EnsureResourcesLoaded();
            string kind = ResolveStyleKind(archetype, element);
            var profile = ElementalVfxCatalog.ResolveNormalAttack(kind, petRole, isSubElement);
            switch (profile.Style)
            {
                case NormalAttackVfxStyle.MetalSwordThunder:
                    yield return PlayMetalNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse, lanceVariant: false, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.MetalThunderLance:
                    yield return PlayMetalNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse, lanceVariant: true, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.WoodArrowGale:
                    yield return PlayWoodNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse, vineVariant: false, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.WoodThornVine:
                    yield return PlayWoodNormalRoutine(from750, targetCenter750, isCrit, fx, onImpact, onHitPulse, vineVariant: true, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.WaterIceSpearFrost:
                    yield return PlayWaterNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, clawVariant: false, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.WaterIceClawGlacier:
                    yield return PlayWaterNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, clawVariant: true, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.FireDragonFlame:
                    yield return PlayFireNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, clawVariant: false, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.FireFlameClawPillar:
                    yield return PlayFireNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, clawVariant: true, animSpeed: animSpeed);
                    break;
                case NormalAttackVfxStyle.EarthTwinSpire:
                    yield return PlayEarthNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, twinSpireVariant: true, animSpeed: animSpeed);
                    break;
                default:
                    yield return PlayEarthNormalRoutine(from750, targetCenter750, targetGround750, isCrit, fx, onImpact, onHitPulse, twinSpireVariant: false, animSpeed: animSpeed);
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
            EnsureResourcesLoaded();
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
                    yield return PlayWaterUltimateRoutine(casterPos750, targetCenter750, targetGround750, fx, onImpact, onHitPulse);
                    break;
                case "fire":
                    yield return PlayFireUltimateRoutine(casterPos750, targetCenter750, targetGround750, fx, onImpact, onHitPulse);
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
            EnsureResourcesLoaded();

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
                var img = RentImg("GravityCrushOrb", UiTheme.Hex(0xC28CFF, 0.96f), sp, null, preserveAspect: true);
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
                ReturnImg(img);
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
            var flashSp = _hitCoreFlashSp ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_star_flare.png");
            if (flashSp != null)
            {
                var core = RentImg("HitCoreFlash", new Color(1f, 0.98f, 0.90f, heavy ? 0.98f : 0.86f), flashSp, addMat, preserveAspect: false);
                var crt = (RectTransform)core.transform;
                float csz = heavy ? 178f : 126f;
                _L.SetCenter(crt, hitPos750.x, hitPos750.y, csz, csz);
                crt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(-25f, 25f));
                _host.StartCoroutine(FadeExpandSprite(core, crt, 0.35f, heavy ? 1.38f : 1.16f, heavy ? 0.22f : 0.16f, 28f));
            }

            // 2. 贴身扩散受击冲击环（与怪物受击后仰同步扩开）
            var ring = RentImg("HitShockRing", new Color(elCol.r, elCol.g, elCol.b, heavy ? 0.94f : 0.78f), BattleMaterials.ThinRingSprite(), addMat, preserveAspect: false);
            var rrt = (RectTransform)ring.transform;
            float rsz = heavy ? 164f : 118f;
            _L.SetCenter(rrt, hitPos750.x, hitPos750.y, rsz, rsz);
            _host.StartCoroutine(FadeExpandSprite(ring, rrt, 0.22f, heavy ? 1.62f : 1.34f, heavy ? 0.26f : 0.19f, 0f));

            // 3. 贴身五行专属手绘微粒迸射（火=火星上升、冰=六角雪晶、木=翡翠竹叶、金=雷电星、土=花岗岩碎块！）
            if (fx != null)
            {
                fx.BurstElement(hitPos750.x + 8f, hitPos750.y, element,
                    count: heavy ? 12 : 7, speed: heavy ? 420f : 310f, size: heavy ? 20f : 16f, life: heavy ? 0.44f : 0.34f);
            }
        }

        private IEnumerator FadeExpandSprite(Image img, RectTransform rt, float fromSc, float toSc, float dur, float rotDeg)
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
            ReturnImg(img);
        }

        private static string ResolveStyleKind(PetRigArchetype arch, string element)
        {
            // 严格属性优先铁律：只要攻击/技能明确带有效五行属性（含 UR 副属性），必按真实属性呈现（冰是冰、火是火、岩是岩）！
            if (!string.IsNullOrEmpty(element))
            {
                string el = element.Trim().ToLowerInvariant();
                if (el == "metal" || el == "wood" || el == "water" || el == "fire" || el == "earth")
                    return el;
            }
            switch (arch)
            {
                case PetRigArchetype.MeleeCharge: return "metal";
                case PetRigArchetype.BowVolley: return "wood";
                case PetRigArchetype.DragonBreath: return "water";
                case PetRigArchetype.FireStormCast: return "fire";
                case PetRigArchetype.EarthTwinSlam: return "earth";
                default: return "metal";
            }
        }

        // ── 金 · 白金雷剑：电弧剑气月牙波 / 破空神雷长枪 + 九天金雷劈落 ──

        private IEnumerator PlayMetalNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse, bool lanceVariant = false, float animSpeed = 1f)
        {
            Vector2 start = from + new Vector2(28f, -6f);
            Sprite projSp = lanceVariant ? (_metalThunderSpear ?? _metalSlash) : (_metalSwordWave ?? _metalSlash);
            float projW = lanceVariant ? (crit ? 275f : 238f) : (crit ? 286f : 244f);
            float projH = lanceVariant ? (crit ? 112f : 96f) : (crit ? 148f : 126f);
            float flyDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec, animSpeed, 0.08f);

            yield return FlyAaaProjectileRoutine(
                projSp, start, target, arcHeight750: lanceVariant ? 0f : -12f, dur: flyDur,
                w750: projW, h750: projH,
                trailColor: UiTheme.Hex(0xFFE97A), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "metal");

            PlayOnBodyHitFeedback(target, "metal", crit, fx);
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, target, crit ? 320f : 268f, CombatCadenceMath.ScaleDur(0.40f, animSpeed, 0.18f), spinDeg: 18f, punchScale: 1.36f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalRing, target, crit ? 275f : 225f, CombatCadenceMath.ScaleDur(0.42f, animSpeed, 0.18f), spinDeg: -68f, punchScale: 1.26f));
            fx?.BurstElement(target.x, target.y, "metal", count: crit ? 14 : 9, speed: 410f, size: 19f, life: 0.36f);
            if (crit || lanceVariant)
            {
                _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, target + new Vector2(0f, -54f), crit ? 240f : 196f, crit ? 350f : 295f, CombatCadenceMath.ScaleDur(0.42f, animSpeed, 0.18f)));
                if (crit) fx?.ShakeMedium();
            }
            onImpact?.Invoke();
            yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
        }

        private IEnumerator PlayMetalUltimateRoutine(Vector2 from750, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            PlayTalismanCircle(ground, "metal", diameter750: 300f, duration: 0.96f);
            yield return FlyAaaProjectileRoutine(
                _metalSwordWave ?? _metalSlash, from750 + new Vector2(32f, -6f), target, arcHeight750: -14f, dur: 0.32f,
                w750: 330f, h750: 170f, trailColor: UiTheme.Hex(0xFFEE88), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "metal");

            PlayOnBodyHitFeedback(target, "metal", true, fx);
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, target, 390f, 0.62f, spinDeg: 24f, punchScale: 1.42f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalRing, target, 348f, 0.64f, spinDeg: -90f, punchScale: 1.32f));
            fx?.Flash(UiTheme.Hex(0xFFF2AA), 0.26f, 0.42f);
            fx?.ShakeHeavy();
            onImpact?.Invoke();

            _host.StartCoroutine(FlyAaaProjectileRoutine(
                _metalThunderSpear ?? _metalSlash, from750 + new Vector2(36f, -18f), target, arcHeight750: 10f, dur: 0.26f,
                w750: 295f, h750: 122f, trailColor: UiTheme.Hex(0xFFF5B0), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "metal"));

            Vector2[] boltOffsets = { new Vector2(-24f, -56f), new Vector2(24f, -50f), new Vector2(0f, -62f) };
            for (int i = 0; i < boltOffsets.Length; i++)
            {
                Vector2 hitPt = target + new Vector2(boltOffsets[i].x, 0f);
                _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, target + boltOffsets[i], i == 2 ? 276f : 214f, i == 2 ? 410f : 335f, 0.52f));
                PlayOnBodyHitFeedback(hitPt, "metal", i == 2, fx);
                onHitPulse?.Invoke(hitPt, i == 2);
                yield return new WaitForSeconds(0.13f);
            }
            yield return new WaitForSeconds(0.16f);
        }

        // ── 木 · 翡翠藤风：三连灵箭+旋叶风镰 / 荆棘灵藤鞭挞+翠叶风暴 ──

        private IEnumerator PlayWoodNormalRoutine(Vector2 from, Vector2 target, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse, bool vineVariant = false, float animSpeed = 1f)
        {
            float flyDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec + 0.01f, animSpeed, 0.08f);
            if (vineVariant)
            {
                Vector2 start = from + new Vector2(30f, -4f);
                yield return FlyAaaProjectileRoutine(
                    _woodThornVine ?? _woodSlash, start, target, arcHeight750: -14f, dur: flyDur,
                    w750: crit ? 286f : 246f, h750: crit ? 132f : 114f,
                    trailColor: UiTheme.Hex(0x52FF94), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "wood");

                PlayOnBodyHitFeedback(target, "wood", crit, fx);
                _host.StartCoroutine(PlayAaaImpactRoutine(_woodGaleBlade ?? _woodSlash, target, crit ? 295f : 248f, CombatCadenceMath.ScaleDur(0.42f, animSpeed, 0.18f), spinDeg: -42f, punchScale: 1.30f));
                _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, target, crit ? 320f : 275f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 48f, punchScale: 1.36f));
                fx?.BurstElement(target.x, target.y, "wood", count: crit ? 14 : 9, speed: 340f, size: 20f, life: 0.44f);
                onImpact?.Invoke();
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
                yield break;
            }

            int hits = 0;
            float[] arcs = { -16f, 0f, 14f };
            float[] xOffs = { -8f, 0f, 8f };
            float[] yOffs = { -14f, 0f, 14f };
            float stepDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.MultiProjectileStepSec, animSpeed, 0.025f);
            float arrowDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec - 0.01f, animSpeed, 0.08f);
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                Vector2 aim = target + new Vector2(xOffs[idx], yOffs[idx]);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _woodArrow, from + new Vector2(30f, yOffs[idx] * 0.25f), aim,
                    arcHeight750: arcs[idx], dur: arrowDur, w750: crit ? 216f : 192f, h750: crit ? 74f : 66f,
                    trailColor: UiTheme.Hex(0x68FF9E), fx: fx, spawnGhosts: true, element: "wood",
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "wood", hits == 2 && crit, fx);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodGaleBlade ?? _woodSlash, aim, 250f, CombatCadenceMath.ScaleDur(0.38f, animSpeed, 0.16f), spinDeg: -34f, punchScale: 1.26f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else if (hits == 2)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, target, crit ? 320f : 278f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 45f, punchScale: 1.36f));
                            fx?.BurstElement(target.x, target.y, "wood", count: crit ? 14 : 9, speed: 330f, size: 19f, life: 0.42f);
                            onImpact?.Invoke();
                        }
                        else
                        {
                            onHitPulse?.Invoke(aim, false);
                        }
                    }));
                yield return new WaitForSeconds(stepDur);
            }
            float guard = 0f;
            float maxWait = CombatCadenceMath.ScaleDur(0.55f, animSpeed, 0.22f);
            while (hits < 3 && guard < maxWait) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.08f, animSpeed, 0.03f));
        }

        private IEnumerator PlayWoodUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(FlyAaaProjectileAndThen(
                _woodThornVine ?? _woodArrow, from + new Vector2(30f, -8f), target,
                arcHeight750: -16f, dur: 0.28f, w750: 270f, h750: 126f,
                trailColor: UiTheme.Hex(0x70FFA4), fx: fx, spawnGhosts: true, element: "wood", onArrive: null));
            _host.StartCoroutine(PlayAaaImpactRoutine(_woodLotus, ground + new Vector2(0f, -18f), 285f, 0.96f, spinDeg: 28f, punchScale: 1.22f));
            yield return new WaitForSeconds(0.22f);

            int hits = 0;
            for (int i = 0; i < 7; i++)
            {
                float rx = UnityEngine.Random.Range(-26f, 26f);
                float ry = UnityEngine.Random.Range(-24f, 20f);
                Vector2 sky = new Vector2(target.x - 195f + rx * 0.4f, 18f);
                Vector2 aim = target + new Vector2(rx, ry);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _woodArrow, sky, aim, arcHeight750: 0f, dur: 0.30f, w750: 224f, h750: 78f,
                    trailColor: UiTheme.Hex(0x6EFF9E), fx: fx, spawnGhosts: true, element: "wood",
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "wood", hits == 3 || hits == 6, fx);
                        if (hits == 3)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, target, 365f, 0.68f, spinDeg: 62f, punchScale: 1.38f));
                            _host.StartCoroutine(PlayAaaImpactRoutine(_woodGaleBlade ?? _woodSlash, target, 330f, 0.56f, spinDeg: -48f, punchScale: 1.30f));
                            fx?.BurstElement(target.x, target.y, "wood", count: 16, speed: 380f, size: 22f, life: 0.56f);
                            fx?.ShakeHeavy();
                            onImpact?.Invoke();
                        }
                        else
                        {
                            if (hits == 6)
                                _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, aim, 285f, 0.54f, spinDeg: -48f, punchScale: 1.26f));
                            onHitPulse?.Invoke(aim, hits == 6);
                        }
                    }));
                yield return new WaitForSeconds(0.075f);
            }
            yield return new WaitForSeconds(0.38f);
            if (hits < 3) onImpact?.Invoke();
        }

        // ── 水/冰 · 极寒玄冰：双发冰矛/冰刃裂斩 + 破土钻石冰晶柱 + 六角雪花飞散 ──

        private IEnumerator PlayWaterNormalRoutine(Vector2 from, Vector2 target, Vector2 ground, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse, bool clawVariant = false, float animSpeed = 1f)
        {
            float flyDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec + 0.01f, animSpeed, 0.08f);
            if (clawVariant)
            {
                Vector2 start = from + new Vector2(30f, -8f);
                yield return FlyAaaProjectileRoutine(
                    _iceClawSlash ?? _waterSpear, start, target, arcHeight750: -16f, dur: flyDur,
                    w750: crit ? 276f : 238f, h750: crit ? 162f : 138f,
                    trailColor: UiTheme.Hex(0x6EE8FF), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "water");

                PlayOnBodyHitFeedback(target, "water", crit, fx);
                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, ground, crit ? 268f : 228f, CombatCadenceMath.ScaleDur(0.50f, animSpeed, 0.22f)));
                _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target, crit ? 330f : 282f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 28f, punchScale: 1.36f));
                PlayElementImpactSheet(target, "water", size750: crit ? 275f : 215f, heavy: crit);
                fx?.BurstElement(target.x, target.y, "water", count: crit ? 14 : 9, speed: 340f, size: 20f, life: 0.44f);
                onImpact?.Invoke();
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
                yield break;
            }

            int hits = 0;
            float[] yOffs = { -12f, 12f };
            float spearDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec, animSpeed, 0.08f);
            float stepDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.MultiProjectileStepSec + 0.01f, animSpeed, 0.03f);
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                Vector2 aim = target + new Vector2(idx == 0 ? -6f : 6f, yOffs[idx]);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    _waterSpear, from + new Vector2(34f, -8f + yOffs[idx] * 0.3f), aim,
                    arcHeight750: idx == 0 ? -14f : 12f, dur: spearDur, w750: crit ? 232f : 206f, h750: crit ? 82f : 72f,
                    trailColor: UiTheme.Hex(0x6EE8FF), fx: fx, spawnGhosts: true, element: "water",
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "water", hits == 2 && crit, fx);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, aim, 224f, CombatCadenceMath.ScaleDur(0.42f, animSpeed, 0.18f), spinDeg: -55f, punchScale: 1.24f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else
                        {
                            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, ground, crit ? 260f : 218f, CombatCadenceMath.ScaleDur(0.48f, animSpeed, 0.20f)));
                            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target, crit ? 330f : 285f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 28f, punchScale: 1.36f));
                            PlayElementImpactSheet(target, "water", size750: crit ? 275f : 215f, heavy: crit);
                            fx?.BurstElement(target.x, target.y, "water", count: crit ? 14 : 9, speed: 340f, size: 20f, life: 0.44f);
                            onImpact?.Invoke();
                        }
                    }));
                yield return new WaitForSeconds(stepDur);
            }
            float guard = 0f;
            float maxWait = CombatCadenceMath.ScaleDur(0.55f, animSpeed, 0.22f);
            while (hits < 2 && guard < maxWait) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.08f, animSpeed, 0.03f));
        }

        private IEnumerator PlayWaterUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            Vector2 mouth = from + new Vector2(40f, -12f);
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, mouth, 192f, 0.72f, spinDeg: 95f, punchScale: 1.16f));
            _host.StartCoroutine(PlayAaaBeamStreamRoutine(_waterBeam, mouth, target, height750: 204f, dur: 0.68f));
            fx?.Flash(UiTheme.Hex(0x7AE8FF), 0.28f, 0.36f);
            yield return new WaitForSeconds(0.22f);

            PlayOnBodyHitFeedback(target, "water", true, fx);
            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, ground + new Vector2(-38f, 2f), 255f, 0.72f));
            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, ground + new Vector2(36f, 4f), 262f, 0.72f));
            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, ground, 325f, 0.78f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target, 390f, 0.68f, spinDeg: 36f, punchScale: 1.40f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing, target, 345f, 0.72f, spinDeg: -75f, punchScale: 1.32f));
            PlayElementImpactSheet(target, "water", size750: 335f, heavy: true);
            fx?.BurstElement(target.x, target.y, "water", count: 18, speed: 400f, size: 22f, life: 0.58f);
            fx?.ShakeHeavy();
            onImpact?.Invoke();
            yield return new WaitForSeconds(0.20f);

            PlayOnBodyHitFeedback(target + new Vector2(-12f, 10f), "water", true, fx);
            onHitPulse?.Invoke(target, true);
            _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, target + new Vector2(-14f, 12f), 295f, 0.56f, spinDeg: -30f, punchScale: 1.26f));
            yield return new WaitForSeconds(0.20f);
        }

        // ── 火 · 朱雀炎龙：咆哮赤炎龙息 / 炽焰爪斩 + 冲天烈焰火柱 + 升腾火星 ──

        private IEnumerator PlayFireNormalRoutine(Vector2 from, Vector2 target, Vector2 ground, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse, bool clawVariant = false, float animSpeed = 1f)
        {
            float flyDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec + 0.01f, animSpeed, 0.08f);
            if (clawVariant)
            {
                Vector2 start = from + new Vector2(30f, -8f);
                yield return FlyAaaProjectileRoutine(
                    _fireSlash, start, target, arcHeight750: -18f, dur: flyDur,
                    w750: crit ? 276f : 238f, h750: crit ? 220f : 188f,
                    trailColor: UiTheme.Hex(0xFF5A1A), fx: fx, rotateToVel: true, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "fire");

                PlayOnBodyHitFeedback(target, "fire", crit, fx);
                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_firePillar ?? _fireBurst, ground, crit ? 295f : 248f, CombatCadenceMath.ScaleDur(0.50f, animSpeed, 0.20f)));
                _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, target, crit ? 328f : 280f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 22f, punchScale: 1.36f));
                PlayElementImpactSheet(target, "fire", size750: crit ? 265f : 210f, heavy: crit);
                fx?.BurstElement(target.x, target.y, "fire", count: crit ? 14 : 9, speed: 350f, size: 20f, life: 0.44f);
                onImpact?.Invoke();
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
                yield break;
            }

            int hits = 0;
            float flameDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec, animSpeed, 0.08f);
            float stepDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.MultiProjectileStepSec + 0.012f, animSpeed, 0.03f);
            for (int i = 0; i < 2; i++)
            {
                int idx = i;
                Sprite projSp = (idx == 0 && _fireDragonFlame != null) ? _fireDragonFlame : _fireOrb;
                float arc = idx == 0 ? -18f : 16f;
                Vector2 aim = target + new Vector2(idx == 0 ? -6f : 8f, idx == 0 ? -8f : 8f);
                float pw = idx == 0 ? (crit ? 286f : 250f) : (crit ? 228f : 202f);
                float ph = idx == 0 ? (crit ? 128f : 112f) : (crit ? 114f : 100f);
                _host.StartCoroutine(FlyAaaProjectileAndThen(
                    projSp, from + new Vector2(30f, -8f), aim,
                    arcHeight750: arc, dur: flameDur, w750: pw, h750: ph,
                    trailColor: UiTheme.Hex(0xFF5E18), fx: fx, spawnGhosts: true, element: "fire",
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aim, "fire", hits == 2 && crit, fx);
                        _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, aim, crit ? 326f : 278f, CombatCadenceMath.ScaleDur(0.44f, animSpeed, 0.18f), spinDeg: 22f, punchScale: 1.36f));
                        PlayElementImpactSheet(aim, "fire", size750: crit ? 260f : 210f, heavy: crit);
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, target + new Vector2(0f, 16f), 252f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 68f, punchScale: 1.24f));
                            onHitPulse?.Invoke(aim, false);
                        }
                        else
                        {
                            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_firePillar ?? _fireBurst, ground, crit ? 290f : 242f, CombatCadenceMath.ScaleDur(0.50f, animSpeed, 0.20f)));
                            fx?.BurstElement(target.x, target.y, "fire", count: crit ? 14 : 9, speed: 360f, size: 20f, life: 0.44f);
                            onImpact?.Invoke();
                        }
                    }));
                yield return new WaitForSeconds(stepDur);
            }
            float guard = 0f;
            float maxWait = CombatCadenceMath.ScaleDur(0.58f, animSpeed, 0.22f);
            while (hits < 2 && guard < maxWait) { guard += Time.deltaTime; yield return null; }
            if (hits < 2) onImpact?.Invoke();
            yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.08f, animSpeed, 0.03f));
        }

        private IEnumerator PlayFireUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, from + new Vector2(0f, 18f), 228f, 0.86f, spinDeg: 90f, punchScale: 1.18f));
            _host.StartCoroutine(FlyAaaProjectileAndThen(
                _fireDragonFlame ?? _fireSlash, from + new Vector2(32f, -6f), target, arcHeight750: -14f, dur: 0.34f,
                w750: 332f, h750: 148f, trailColor: UiTheme.Hex(0xFF4C14), fx: fx, spawnGhosts: true, element: "fire",
                onArrive: () => { PlayOnBodyHitFeedback(target, "fire", true, fx); onHitPulse?.Invoke(target, false); }));
            yield return new WaitForSeconds(0.18f);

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
                    w750: idx == 2 ? 276f : 226f, h750: idx == 2 ? 136f : 112f,
                    trailColor: UiTheme.Hex(0xFF6A1A), fx: fx, spawnGhosts: true, element: "fire",
                    onArrive: () =>
                    {
                        hits++;
                        PlayOnBodyHitFeedback(aims[idx], "fire", true, fx);
                        _host.StartCoroutine(PlayAaaImpactRoutine(_fireBurst, aims[idx], idx == 2 ? 395f : 315f, 0.64f, spinDeg: idx * 24f, punchScale: 1.40f));
                        PlayElementImpactSheet(aims[idx], "fire", size750: idx == 2 ? 350f : 275f, heavy: true);
                        fx?.ShakeHeavy();
                        if (hits == 1)
                        {
                            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_firePillar ?? _fireBurst, ground, 345f, 0.78f));
                            _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, target + new Vector2(0f, 20f), 328f, 0.78f, spinDeg: 110f, punchScale: 1.32f));
                            fx?.BurstElement(target.x, target.y, "fire", count: 18, speed: 410f, size: 22f, life: 0.58f);
                            fx?.Flash(UiTheme.Hex(0xFF6428), 0.28f, 0.40f);
                            onImpact?.Invoke();
                        }
                        else
                        {
                            if (idx == 2) _host.StartCoroutine(PlayAaaSpireEruptRoutine(_firePillar ?? _fireBurst, ground + new Vector2(12f, 0f), 320f, 0.70f));
                            onHitPulse?.Invoke(aims[idx], idx == 2);
                        }
                    }));
                yield return new WaitForSeconds(0.15f);
            }
            yield return new WaitForSeconds(0.38f);
            if (hits == 0) onImpact?.Invoke();
        }

        // ── 土 · 厚重玄岩：崩岩巨浪 / 双峰地刺 + 实体花岗岩崩裂 + 重重力碎石块 ──

        private IEnumerator PlayEarthNormalRoutine(Vector2 from, Vector2 target, Vector2 ground, bool crit, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse, bool twinSpireVariant = false, float animSpeed = 1f)
        {
            if (twinSpireVariant)
            {
                _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, ground, 290f, CombatCadenceMath.ScaleDur(0.62f, animSpeed, 0.24f)));
                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, ground + new Vector2(-34f, 4f), crit ? 255f : 220f, CombatCadenceMath.ScaleDur(0.48f, animSpeed, 0.20f)));
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.09f, animSpeed, 0.04f));
                PlayOnBodyHitFeedback(target + new Vector2(-18f, 0f), "earth", false, fx);
                onHitPulse?.Invoke(target + new Vector2(-18f, 0f), false);

                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, ground + new Vector2(20f, 0f), crit ? 298f : 262f, CombatCadenceMath.ScaleDur(0.52f, animSpeed, 0.22f)));
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.09f, animSpeed, 0.04f));
                PlayOnBodyHitFeedback(target, "earth", crit, fx);
                _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, target, crit ? 328f : 280f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 0f, punchScale: 1.36f));
                fx?.BurstElement(target.x, target.y, "earth", count: crit ? 15 : 10, speed: 390f, size: 21f, life: 0.42f);
                if (crit) fx?.ShakeMedium();
                onImpact?.Invoke();
                yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
                yield break;
            }

            Vector2 hitBody = new Vector2(target.x, Mathf.Lerp(target.y, ground.y, 0.35f));
            float waveDur = CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalProjectileFlightSec + 0.01f, animSpeed, 0.08f);
            yield return FlyAaaProjectileRoutine(
                _earthWave, new Vector2(from.x + 36f, ground.y - 34f), hitBody,
                arcHeight750: 0f, dur: waveDur, w750: crit ? 265f : 232f, h750: crit ? 204f : 178f,
                trailColor: UiTheme.Hex(0xC99342), fx: fx, rotateToVel: false, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "earth");

            PlayOnBodyHitFeedback(target, "earth", crit, fx);
            _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, ground, 278f, CombatCadenceMath.ScaleDur(0.60f, animSpeed, 0.22f)));
            _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, ground, crit ? 290f : 252f, CombatCadenceMath.ScaleDur(0.50f, animSpeed, 0.20f)));
            _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, target, crit ? 325f : 280f, CombatCadenceMath.ScaleDur(0.46f, animSpeed, 0.18f), spinDeg: 0f, punchScale: 1.36f));
            fx?.BurstElement(target.x, target.y, "earth", count: crit ? 15 : 10, speed: 400f, size: 21f, life: 0.42f);
            if (crit) fx?.ShakeMedium();
            onImpact?.Invoke();
            yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.NormalPostImpactHoldSec, animSpeed, 0.04f));
        }

        private IEnumerator PlayEarthUltimateRoutine(Vector2 from, Vector2 target, Vector2 ground, BattleFxController fx, Action onImpact, Action<Vector2, bool> onHitPulse)
        {
            _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, ground, 368f, 1.05f));
            yield return FlyAaaProjectileRoutine(
                _earthWave, new Vector2(from.x + 36f, ground.y - 40f), new Vector2(target.x, Mathf.Lerp(target.y, ground.y, 0.32f)),
                arcHeight750: 0f, dur: 0.34f, w750: 306f, h750: 236f,
                trailColor: UiTheme.Hex(0xD49B46), fx: fx, rotateToVel: false, keepUprightBiasDeg: 0f, spawnGhosts: true, element: "earth");

            fx?.Flash(UiTheme.Hex(0xD8A24A), 0.26f, 0.34f);
            float[] xOffs = { -44f, 44f, -22f, 22f, 0f };
            float[] heights = { 225f, 232f, 270f, 275f, 340f };
            for (int i = 0; i < xOffs.Length; i++)
            {
                Vector2 pt = new Vector2(ground.x + xOffs[i], ground.y + UnityEngine.Random.Range(-8f, 10f));
                Vector2 hitPt = new Vector2(target.x + xOffs[i] * 0.55f, target.y);
                _host.StartCoroutine(PlayAaaSpireEruptRoutine(_earthSpire, pt, heights[i], 0.74f));
                PlayOnBodyHitFeedback(hitPt, "earth", i >= 2, fx);
                fx?.BurstElement(hitPt.x, hitPt.y, "earth", count: 10, speed: 430f, size: 22f, life: 0.50f);
                if (i == 2)
                {
                    _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, target, 400f, 0.72f, spinDeg: 0f, punchScale: 1.42f));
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

        /// <summary>五行追打固定真伤：九天白金神雷长枪直贯敌躯，极具 PAD 追打终结爽感！</summary>
        public void PlayFollowUpThunderStrike(Vector2 targetCenter750, BattleFxController fx)
        {
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
            _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, targetCenter750 + new Vector2(0f, -64f), 260f, 390f, 0.54f));
            _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, targetCenter750, 320f, 0.52f, spinDeg: 22f, punchScale: 1.38f));
            PlayOnBodyHitFeedback(targetCenter750, "metal", true, fx);
            fx?.BurstElement(targetCenter750.x, targetCenter750.y, "metal", count: 16, speed: 440f, size: 22f, life: 0.46f);
        }

        // ── 辅助：治疗手绘灵莲 / 护盾光罩 / 首领重砸 ──

        public void PlayHealLotus(Vector2 center750)
        {
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
            if (_woodLotus == null) return;
            _host.StartCoroutine(PlayAaaImpactRoutine(_woodLotus, center750, 290f, 0.92f, spinDeg: 24f, punchScale: 1.18f));
            PlayTalismanCircle(center750 + new Vector2(0f, 44f), "wood", diameter750: 270f, duration: 0.88f);
        }

        public void PlayShieldDome(Vector2 groundCenter750)
        {
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
            if (_shieldDomeSp == null) return;
            _host.StartCoroutine(PlayExpandingSpriteRoutine(_shieldDomeSp, groundCenter750 + new Vector2(0f, -72f), 330f, 175f, 0.92f, Color.white, spinDeg: 0f, additive: true));
        }

        public void PlayBossSlamWave(Vector2 from750, Vector2 targetCenter750, Vector2 targetGround750, string element, bool heavy, bool hitShield = false)
        {
            EnsureResourcesLoaded();
            if (hitShield)
            {
                _host.StartCoroutine(PlayAaaImpactRoutine(_waterRing != null ? _waterRing : _metalRing, targetCenter750, heavy ? 260f : 210f, 0.44f, spinDeg: 35f, punchScale: 1.24f));
                return;
            }
            // 怪物进攻同样按其真实五行属性区分呈现（火怪爆火柱火涡、冰怪爆冰晶寒爆、木怪爆藤风翠爆、金怪劈雷剑、土怪砸岩裂！）
            string el = ElementalVfxCatalog.NormalizeElement(element, "earth");
            switch (el)
            {
                case "fire":
                    _host.StartCoroutine(PlayAaaSpireEruptRoutine(_firePillar ?? _fireBurst, targetGround750, heavy ? 310f : 240f, 0.66f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_fireVortex, targetCenter750 + new Vector2(0f, 14f), heavy ? 310f : 235f, 0.60f, spinDeg: 72f, punchScale: 1.28f));
                    break;
                case "water":
                    _host.StartCoroutine(PlayAaaSpireEruptRoutine(_iceCrystalSpire ?? _waterBurst, targetGround750, heavy ? 290f : 225f, 0.66f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_waterBurst, targetCenter750 + new Vector2(0f, 10f), heavy ? 320f : 245f, 0.58f, spinDeg: 30f, punchScale: 1.30f));
                    break;
                case "wood":
                    _host.StartCoroutine(PlayAaaImpactRoutine(_woodGaleBlade ?? _woodSlash, targetCenter750, heavy ? 330f : 255f, 0.56f, spinDeg: -42f, punchScale: 1.28f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_woodBurst, targetCenter750 + new Vector2(0f, 12f), heavy ? 315f : 240f, 0.58f, spinDeg: 36f, punchScale: 1.28f));
                    break;
                case "metal":
                    _host.StartCoroutine(PlayAaaBoltStrikeRoutine(_metalBolt, targetCenter750 + new Vector2(0f, -52f), heavy ? 250f : 196f, heavy ? 360f : 290f, 0.54f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_metalXBurst, targetCenter750, heavy ? 320f : 245f, 0.56f, spinDeg: 18f, punchScale: 1.30f));
                    break;
                default: // earth
                    _host.StartCoroutine(PlayAaaGroundSealRoutine(_earthCrack, targetGround750, heavy ? 340f : 250f, 0.74f));
                    _host.StartCoroutine(PlayAaaImpactRoutine(_earthBurst, targetCenter750 + new Vector2(0f, 16f), heavy ? 320f : 240f, 0.60f, spinDeg: 0f, punchScale: 1.28f));
                    break;
            }
            if (heavy)
            {
                PlayElementImpactSheet(targetCenter750, el, size750: 300f, heavy: true);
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
            var plusSp = _healPlusSp ?? AssetLoader.LoadSpriteSync("images/fx/status/fx_status_heal_plus.png");
            var sp = plusSp != null ? plusSp : (_petalSp != null ? _petalSp : UiSprites.Circle(UiTheme.Hex(0x6CFFA8), Color.white, 1f, 32));
            var img = RentImg("FxHealConduit", Color.white, sp, null, preserveAspect: true);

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
            ReturnImg(img);
            onArrive?.Invoke();
        }

        // ══════════════════════════════════════════════════════════════
        //  3. AAA 光学反预乘渲染原语（高饱和清晰 AlphaBlend + 流光拖尾残影！）
        // ══════════════════════════════════════════════════════════════

        public void PlayElementImpactSheet(Vector2 pos750, string element, float size750 = 260f, bool heavy = false)
        {
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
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
            if (_layerRt == null) return;
            EnsureResourcesLoaded();
            if (_talismanSp == null) return;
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
            float w750, float h750, Color trailColor, BattleFxController fx, bool spawnGhosts, Action onArrive, string element = null)
        {
            yield return FlyAaaProjectileRoutine(sp, from750, to750, arcHeight750, dur, w750, h750, trailColor, fx, true, 0f, spawnGhosts, element);
            onArrive?.Invoke();
        }

        private IEnumerator FlyAaaProjectileRoutine(
            Sprite sp, Vector2 from750, Vector2 to750, float arcHeight750, float dur,
            float w750, float h750, Color trailColor, BattleFxController fx,
            bool rotateToVel, float keepUprightBiasDeg, bool spawnGhosts, string element = null)
        {
            if (_layerRt == null || sp == null) yield break;

            // 外层加法柔光底 + 主层高饱和反预乘清晰手绘体（在明亮日光青玉地面上既鲜明锐利又自带发光感！）
            var glowImg = RentImg("AaaProjGlow", new Color(trailColor.r, trailColor.g, trailColor.b, 0.55f), sp, BattleMaterials.Additive, preserveAspect: true);
            var glowRt = (RectTransform)glowImg.transform;
            _L.SetCenter(glowRt, from750.x, from750.y, w750 * 1.18f, h750 * 1.18f);

            var mainImg = RentImg("AaaProjMain", Color.white, sp, null, preserveAspect: true);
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
                    if (!string.IsNullOrEmpty(element) && fx != null)
                    {
                        fx.BurstElement(p.x, p.y, element, count: 2, speed: 68f, size: 13f, life: 0.24f);
                    }
                    else
                    {
                        fx?.Burst(p.x, p.y, trailColor, count: 3, speed: 55f, size: 11f, life: 0.20f, gravity: 0f, additive: true);
                    }
                    if (spawnGhosts && step % 4 == 0)
                    {
                        _host.StartCoroutine(FadeGhostRoutine(sp, uPos, deg, w750 * popScale * 0.92f, h750 * popScale * 0.92f, trailColor, 0.18f));
                    }
                }
                yield return null;
            }
            ReturnImg(glowImg);
            ReturnImg(mainImg);
        }

        private IEnumerator FadeGhostRoutine(Sprite sp, Vector2 unityPos, float deg, float w750, float h750, Color tint, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaGhost", new Color(tint.r, tint.g, tint.b, 0.42f), sp, BattleMaterials.Additive, preserveAspect: true);
            var rt = (RectTransform)img.transform;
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
            ReturnImg(img);
        }

        private IEnumerator PlayAaaImpactRoutine(Sprite sp, Vector2 pos750, float size750, float dur, float spinDeg, float punchScale)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaImpact", Color.white, sp, null, preserveAspect: true);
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
            ReturnImg(img);
        }

        private IEnumerator PlayAaaBoltStrikeRoutine(Sprite sp, Vector2 pos750, float w750, float h750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaBolt", Color.white, sp, null, preserveAspect: true);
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
            ReturnImg(img);
        }

        private IEnumerator PlayAaaBeamStreamRoutine(Sprite sp, Vector2 from750, Vector2 to750, float height750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaBeam", Color.white, sp, null, preserveAspect: false);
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
            ReturnImg(img);
        }

        private IEnumerator PlayAaaSpireEruptRoutine(Sprite sp, Vector2 groundPos750, float height750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaEarthSpire", Color.white, sp, null, preserveAspect: true);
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
            ReturnImg(img);
        }

        private IEnumerator PlayAaaGroundSealRoutine(Sprite sp, Vector2 groundPos750, float width750, float dur)
        {
            if (_layerRt == null || sp == null) yield break;
            var img = RentImg("AaaGroundSeal", Color.white, sp, null, preserveAspect: false);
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
            ReturnImg(img);
        }

        private IEnumerator PlayChargePulseRoutine(Sprite sp, Vector2 pos750, float size750, float dur)
        {
            var img = RentImg("AaaChargeHalo", Color.white, sp, BattleMaterials.Additive, preserveAspect: true);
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
            ReturnImg(img);
        }

        private IEnumerator PlayExpandingSpriteRoutine(Sprite sp, Vector2 pos750, float w750, float h750, float dur, Color tint, float spinDeg, bool additive)
        {
            var img = RentImg("FxOverlay", tint, sp, additive ? BattleMaterials.Additive : null, preserveAspect: false);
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
            ReturnImg(img);
        }

        private IEnumerator PlaySheet4x4Routine(Texture2D sheet, Vector2 pos750, float size750, float dur, Color tint)
        {
            var raw = _rawPool != null
                ? _rawPool.Rent("FxSheet4x4", sheet, tint, BattleMaterials.Additive)
                : null;
            if (raw == null)
            {
                var go = new GameObject("FxSheet4x4", typeof(RectTransform), typeof(RawImage));
                go.transform.SetParent(_layerRt, false);
                raw = go.GetComponent<RawImage>();
                raw.raycastTarget = false;
                raw.texture = sheet;
                raw.color = tint;
                if (BattleMaterials.Additive != null) raw.material = BattleMaterials.Additive;
            }

            var rt = (RectTransform)raw.transform;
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
            if (_rawPool != null) _rawPool.Return(raw);
            else if (raw != null) UnityEngine.Object.Destroy(raw.gameObject);
        }

        private Sprite MoteSpriteForElement(string element)
        {
            switch (ElementalVfxCatalog.NormalizeElement(element, "metal"))
            {
                case "fire": return _moteFire ?? _petalSp;
                case "water": return _moteWater ?? _petalSp;
                case "wood": return _moteWood ?? _petalSp;
                case "earth": return _moteEarth ?? _petalSp;
                case "heart": return _moteHeart ?? _petalSp;
                default: return _moteMetal ?? _petalSp;
            }
        }

        private IEnumerator PlayEnergyConduitRoutine(Vector2 from750, Vector2 to750, string element, Action onArrive)
        {
            Color col = BattleLayoutMetrics.FxElementColor(element);
            var sp = MoteSpriteForElement(element) ?? UiSprites.Circle(Color.white, Color.clear, 0f, 32);
            bool hasHandPaintedMote = sp != _petalSp;

            // 外层柔和光晕 + 内层实色清晰元素手绘微粒（火苗/六角冰晶/翡翠竹叶/雷电星/岩晶块）直飞灵宠！
            var glowImg = RentImg("FxConduitGlow", new Color(col.r, col.g, col.b, 0.56f), UiSprites.SoftRadialAura(), BattleMaterials.Additive, preserveAspect: false);
            var glowRt = (RectTransform)glowImg.transform;
            _L.SetCenter(glowRt, from750.x, from750.y, 44f, 44f);

            var img = RentImg("FxConduit", hasHandPaintedMote ? Color.white : col, sp, !hasHandPaintedMote ? BattleMaterials.Additive : null, preserveAspect: true);

            var rt = (RectTransform)img.transform;
            _L.SetCenter(rt, from750.x, from750.y, 34f, 34f);

            Vector2 mid = (from750 + to750) * 0.5f + new Vector2(UnityEngine.Random.Range(-42f, 42f), -58f);
            float t = 0f;
            const float dur = 0.28f;
            float spinSpeed = element == "water" || element == "wood" || element == "metal" ? 280f : 90f;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float inv = 1f - u;
                Vector2 p = inv * inv * from750 + 2f * inv * u * mid + u * u * to750;
                Vector2 uPos = _L.Pos(p.x, p.y);
                float sc = Mathf.Lerp(0.75f, 1.38f, Mathf.Sin(u * Mathf.PI));
                rt.anchoredPosition = uPos;
                rt.localScale = Vector3.one * sc;
                rt.Rotate(0f, 0f, spinSpeed * Time.deltaTime);
                if (glowRt != null)
                {
                    glowRt.anchoredPosition = uPos;
                    glowRt.localScale = Vector3.one * (sc * 1.12f);
                }
                yield return null;
            }
            ReturnImg(glowImg);
            ReturnImg(img);
            onArrive?.Invoke();
        }
    }
}
