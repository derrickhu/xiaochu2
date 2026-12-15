using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 局内实战 AAA 级可视化状态舞台控制器（挂载于 BattleArenaStageView）：
    /// 1. 全阵左锚定天穹守护结界（_SanctuaryMode=1 超椭圆弧面，左端延展至屏沿、0% 割裂前2后3全部5只灵宠；
    ///    L0 脚底青玉光池 + L1 背后凹面内壳 + L2 前方菲涅尔曲面六角晶壁[内部极净通透] + L3 3 枚沿迎敌光壁巡游的玄冰灵晶
    ///    + L4 起手展开 / 迎敌面受击六角冲击波涟漪 / 破盾 8 向晶体碎裂）；
    /// 2. 全身材质级 Shader 状态融合 + 手绘光学体积层（彻底摒弃廉价卡通贴纸！）：
    ///    - 灼烧：怪物本体 PetTowerSpriteBend(_BurnAmt) 通体熔岩炙烤 + 炽橙轮廓焰边 + 背后/下身双层 PetTowerFxUber 流动手绘火焰旋涡 + 12 枚持续升腾炽热火星 + 4 缕暗灰热烟 + 高频热颤；
    ///    - 破防：怪物本体 _DefBreakAmt 脉动猩红 Voronoi 盔甲裂纹网 + 脚底手绘猩红碎甲裂阵(fx_aaa_earth_crack) + 6 枚剥落赤红碎甲光屑；
    ///    - 眩晕：怪物本体 _StunAmt 轻度失神压灰 + 骨骼物理醉酒摇晃垂首 + 头顶 3D 透视鎏金星光晕环(ThinRing + 3 枚 Additive 四角星芒)；
    ///    - 狂暴/蓄力：怪物本体 _RageAmt 血红过载轮廓焰 + 脚底猩红怒域 + 6 枚升腾赤红斗气火星；
    ///    - 全队/属性增益与必暴击：对应灵宠本体 _BuffAmt 流动金色/精准属性色战意轮廓流光 + 柔和地面金光池 + 10 缕纤细升腾光学战意光丝 + 武器尖端星芒微闪；
    ///    - 我方中毒/降攻/封技：灵宠本体 _PoisonAmt 紫绿浸染 + 细腻毒雾微粒 + 精准单宠脚底封禁光环与符锁。
    /// </summary>
    public sealed class BattleStatusStageController
    {
        private sealed class OpticalMote
        {
            public RectTransform Rt;
            public Image Img;
            public Vector2 Offset750;
            public float Phase;
            public float Speed;
            public float DriftY750;
            public float SwayX750;
            public float Width750;
            public float Height750;
            public float MaxAlpha;
            public Color BaseColor;
            public bool Downward;
            public bool Spin;
        }

        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;

        private RectTransform _groundLayerRt;
        private RectTransform _backLayerRt;
        private RectTransform _frontLayerRt;

        // ── 1. Team Full-Squad Left-Anchored Sanctuary Shield Arch ──
        private RectTransform _teamShieldGroundRt;
        private Image _teamShieldGroundImg;
        private RectTransform _teamShieldBackRt;
        private Image _teamShieldBackImg;
        private Material _teamShieldBackMat;
        private RectTransform _teamShieldFrontRt;
        private Image _teamShieldFrontImg;
        private Material _teamShieldFrontMat;
        private readonly List<RectTransform> _shieldRunes = new List<RectTransform>(3);
        private readonly List<Image> _shieldRuneImgs = new List<Image>(3);

        private bool _teamShieldActive;
        private float _teamShieldScale = 1f;
        private float _teamShieldCastT = -1f;
        private float _teamShieldHitT = -1f;
        private float _teamShieldLowFlicker;

        // ── 2. Team Whole-Body Shader + Sleek Luminous Buff / Debuff Visuals ──
        private RectTransform _teamStatusRootRt;
        private Image _teamAtkFloorGlowImg;
        private RectTransform _teamAtkGroupRt;
        private readonly List<OpticalMote> _teamAtkMotes = new List<OpticalMote>();
        private RectTransform _teamCritGroupRt;
        private readonly List<RectTransform> _teamCritFlares = new List<RectTransform>();
        private RectTransform _teamElemGroupRt;
        private readonly List<OpticalMote> _teamElemMotes = new List<OpticalMote>();
        private string _activeElemBuffElement;
        private RectTransform _teamTimeBadgeRt;
        private Image _teamTimeBadgeImg;
        private RectTransform _teamPoisonGroupRt;
        private readonly List<OpticalMote> _teamPoisonMotes = new List<OpticalMote>();
        private RectTransform _teamWeakGroupRt;
        private readonly List<OpticalMote> _teamWeakMotes = new List<OpticalMote>();
        private RectTransform _teamSealRingRt;
        private RectTransform _teamSealLockRt;
        private int _sealedPetIndex = -1;

        // ── 3. Enemy Whole-Body Shader + Painterly Optical Volumetric Debuffs & Enemy Barrier ──
        private RectTransform _enemyBarrierBackRt;
        private Material _enemyBarrierBackMat;
        private RectTransform _enemyBarrierFrontRt;
        private Material _enemyBarrierFrontMat;

        private RectTransform _enemyFrontStatusRootRt;

        // Burn: back glow + back painterly fire vortex + front lower curling fire vortex + 12 rising embers + 4 ash smoke
        private RectTransform _enemyBurnBackGroupRt;
        private Image _enemyBurnBackHaloImg;
        private RectTransform _enemyBurnBackVortexRt;
        private Material _enemyBurnBackMat;
        private RectTransform _enemyBurnFrontGroupRt;
        private RectTransform _enemyBurnFrontVortexRt;
        private Material _enemyBurnFrontMat;
        private readonly List<OpticalMote> _enemyBurnEmbers = new List<OpticalMote>(16);

        // Defense break: crimson ground shatter seal + 6 falling crimson armor-shatter flecks
        private RectTransform _enemyDefBreakGroundRt;
        private Image _enemyDefBreakGroundImg;
        private RectTransform _enemyDefBreakFrontRt;
        private readonly List<OpticalMote> _enemyDefBreakShards = new List<OpticalMote>(6);

        // Stun: sleek 3D tilted golden orbital starlight halo + 3 additive 4-point starlight glints
        private RectTransform _enemyStunRootRt;
        private RectTransform _enemyStunRingRt;
        private readonly List<RectTransform> _enemyStunStars = new List<RectTransform>(3);
        private readonly List<Image> _enemyStunStarImgs = new List<Image>(3);

        // Rage / Charge: pulsing scarlet floor aura + 6 rising scarlet overdrive embers
        private Image _enemyRageFloorGlowImg;
        private RectTransform _enemyRageFrontRt;
        private readonly List<OpticalMote> _enemyRageEmbers = new List<OpticalMote>(6);

        // Intimidate transient shock ring
        private RectTransform _enemyShockRingRt;
        private Image _enemyShockRingImg;
        private float _enemyShockLeft;

        // Painterly AAA & minimal clean icon sprites (NO flat cartoon emoji stickers!)
        private Sprite _spFireVortex;
        private Sprite _spEarthCrack;
        private Sprite _spStarGlint;
        private Sprite _spShieldShard;
        private Sprite _spTimeUp;
        private Sprite _spSealLock;
        private Texture2D _noiseTex;

        // Dynamic Sanctuary Shield & Enemy anchor coordinates (750-space)
        private float _sanctuaryLeftX750 = -8f;
        private float _sanctuaryRightWallX750 = 376f;
        private float _sanctuaryTopY750 = 122f;
        private float _sanctuaryBotY750 = 546f;
        private Vector2 _teamCenter750 = new Vector2(184f, 334f);
        private Vector2 _teamGround750 = new Vector2(178f, 520f);
        private float _teamDomeW750 = 384f;
        private float _teamDomeH750 = 424f;

        private Vector2 _enemyCenter750 = new Vector2(618f, 290f);
        private Vector2 _enemyGround750 = new Vector2(618f, 420f);
        private float _enemyHeight750 = 240f;

        private IReadOnlyList<PetRigView> _petRigs;
        private IReadOnlyList<TeamPetUnit> _teamDefs;
        private PetRigView _enemyRig;
        private float _time;

        private static readonly int PropLayerMode = Shader.PropertyToID("_LayerMode");
        private static readonly int PropSanctuaryMode = Shader.PropertyToID("_SanctuaryMode");
        private static readonly int PropCoreColor = Shader.PropertyToID("_CoreColor");
        private static readonly int PropRimColor = Shader.PropertyToID("_RimColor");
        private static readonly int PropInkColor = Shader.PropertyToID("_InkColor");
        private static readonly int PropFresnelPow = Shader.PropertyToID("_FresnelPow");
        private static readonly int PropHexScale = Shader.PropertyToID("_HexScale");
        private static readonly int PropAlphaScale = Shader.PropertyToID("_AlphaScale");
        private static readonly int PropHitFlash = Shader.PropertyToID("_HitFlash");
        private static readonly int PropRippleRadius = Shader.PropertyToID("_RippleRadius");
        private static readonly int PropHitDir = Shader.PropertyToID("_HitDir");
        private static readonly int PropLowFlicker = Shader.PropertyToID("_LowFlicker");

        // FxUber uniforms for live swirling painterly fire shroud
        private static readonly int UberNoiseTex = Shader.PropertyToID("_NoiseTex");
        private static readonly int UberColor = Shader.PropertyToID("_Color");
        private static readonly int UberCoreColor = Shader.PropertyToID("_CoreColor");
        private static readonly int UberScroll = Shader.PropertyToID("_Scroll");
        private static readonly int UberNoiseScale = Shader.PropertyToID("_NoiseScale");
        private static readonly int UberDistort = Shader.PropertyToID("_Distort");
        private static readonly int UberDissolve = Shader.PropertyToID("_Dissolve");
        private static readonly int UberEdgeSoft = Shader.PropertyToID("_EdgeSoft");
        private static readonly int UberEdgeBoost = Shader.PropertyToID("_EdgeBoost");
        private static readonly int UberCorePower = Shader.PropertyToID("_CorePower");
        private static readonly int UberSrcBlend = Shader.PropertyToID("_SrcBlend");
        private static readonly int UberDstBlend = Shader.PropertyToID("_DstBlend");

        public bool IsTeamShieldActive => _teamShieldActive;

        /// <summary>护盾右侧迎敌接触面坐标（750 逻辑坐标），怪物攻击直接命中弧面光壁并爆开六角涟漪。</summary>
        public Vector2 TeamShieldImpactPos750 => new Vector2(_sanctuaryRightWallX750 - 10f, _teamCenter750.y + 6f);

        public BattleStatusStageController(BattleLayoutMetrics layout, MonoBehaviour host)
        {
            _L = layout;
            _host = host;
        }

        private bool _spritesLoaded;
        private bool _teamShieldBuilt;
        private bool _teamBuffsBuilt;
        private bool _enemyStatusBuilt;
        private Coroutine _warmCo;

        public void Build(
            RectTransform groundLayerRt,
            RectTransform backLayerRt,
            RectTransform frontLayerRt,
            float yFar,
            float yMid,
            float yNear)
        {
            _groundLayerRt = groundLayerRt;
            _backLayerRt = backLayerRt;
            _frontLayerRt = frontLayerRt;

            _sanctuaryLeftX750 = -8f;
            _sanctuaryRightWallX750 = 376f;
            _sanctuaryTopY750 = _L.SpriteZoneTop - 2f;
            _sanctuaryBotY750 = _L.ArenaBottom + 2f;
            SyncSanctuaryMetrics();

            // 首帧 0 GO、0 自定义 Shader Material 实例：护盾/增益/减益/怪物异常层 100% 延后至第 3~6 帧静默分帧预热或首次触发按需创建
            _spritesLoaded = false;
            _teamShieldBuilt = false;
            _teamBuffsBuilt = false;
            _enemyStatusBuilt = false;
            if (Application.isPlaying && _host != null)
            {
                _warmCo = _host.StartCoroutine(WarmDeferredRoutine());
            }
        }

        private IEnumerator WarmDeferredRoutine()
        {
            // 避让首帧与第 1~2 帧（棋盘/宠栏/连击/BGM），第 3~6 帧逐层建完，零单帧卡顿
            yield return null;
            yield return null;
            yield return null;
            EnsureSpritesLoaded();
            yield return null;
            EnsureTeamShieldBuilt();
            yield return null;
            EnsureTeamBuffsBuilt();
            yield return null;
            EnsureEnemyStatusBuilt();
            _warmCo = null;
        }

        private void EnsureSpritesLoaded()
        {
            if (_spritesLoaded) return;
            _spritesLoaded = true;
            LoadSprites();
        }

        private void EnsureTeamShieldBuilt()
        {
            if (_teamShieldBuilt || _groundLayerRt == null || _backLayerRt == null || _frontLayerRt == null) return;
            _teamShieldBuilt = true;
            EnsureSpritesLoaded();
            BuildTeamShieldLayers();
            RepositionTeamVisuals();
        }

        private void EnsureTeamBuffsBuilt()
        {
            if (_teamBuffsBuilt || _groundLayerRt == null || _frontLayerRt == null) return;
            _teamBuffsBuilt = true;
            EnsureSpritesLoaded();
            BuildTeamBuffDebuffLayers();
            RepositionTeamVisuals();
        }

        private void EnsureEnemyStatusBuilt()
        {
            if (_enemyStatusBuilt || _groundLayerRt == null || _backLayerRt == null || _frontLayerRt == null) return;
            _enemyStatusBuilt = true;
            EnsureSpritesLoaded();
            BuildEnemyStatusLayers();
            RepositionEnemyVisuals();
        }

        public void BindTeam(IReadOnlyList<PetRigView> petRigs, IReadOnlyList<TeamPetUnit> teamDefs)
        {
            _petRigs = petRigs;
            _teamDefs = teamDefs;
            ComputeSanctuaryBounds();
            RepositionTeamVisuals();
        }

        public void BindEnemyAnchor(PetRigView enemyRig)
        {
            _enemyRig = enemyRig;
            if (enemyRig != null)
            {
                _enemyCenter750 = enemyRig.CenterWorld750;
                _enemyGround750 = enemyRig.BasePos750;
                _enemyHeight750 = Mathf.Max(160f, enemyRig.DisplayHeight750);
            }
            RepositionEnemyVisuals();
        }

        public void Dispose()
        {
            if (_warmCo != null && _host != null)
            {
                _host.StopCoroutine(_warmCo);
                _warmCo = null;
            }
            DestroyMat(ref _teamShieldBackMat);
            DestroyMat(ref _teamShieldFrontMat);
            DestroyMat(ref _enemyBarrierBackMat);
            DestroyMat(ref _enemyBarrierFrontMat);
            DestroyMat(ref _enemyBurnBackMat);
            DestroyMat(ref _enemyBurnFrontMat);
            _shieldRunes.Clear();
            _shieldRuneImgs.Clear();
            _teamAtkMotes.Clear();
            _teamCritFlares.Clear();
            _teamElemMotes.Clear();
            _teamPoisonMotes.Clear();
            _teamWeakMotes.Clear();
            _enemyBurnEmbers.Clear();
            _enemyDefBreakShards.Clear();
            _enemyStunStars.Clear();
            _enemyStunStarImgs.Clear();
            _enemyRageEmbers.Clear();
            _enemyRig = null;
        }

        private static void DestroyMat(ref Material mat)
        {
            if (mat != null)
            {
                UnityEngine.Object.Destroy(mat);
                mat = null;
            }
        }

        private void LoadSprites()
        {
            _spFireVortex = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_fire_vortex.png");
            _spEarthCrack = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_earth_crack.png");
            _spStarGlint = AssetLoader.LoadSpriteSync("images/fx/fx_aaa_metal_xburst.png");
            _spShieldShard = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_shield_shard.png");
            _spTimeUp = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_time_up.png");
            _spSealLock = AssetLoader.LoadSpriteSync("images/fx/status/fx_status_seal_lock.png");
            _noiseTex = Resources.Load<Texture2D>("Art/images/fx/fx_noise_tile");
            if (_noiseTex != null) _noiseTex.wrapMode = TextureWrapMode.Repeat;
        }

        private void ComputeSanctuaryBounds()
        {
            float maxPetRightX = 290f;
            if (_petRigs != null && _petRigs.Count > 0)
            {
                maxPetRightX = 240f;
                for (int i = 0; i < _petRigs.Count; i++)
                {
                    var r = _petRigs[i];
                    if (r == null) continue;
                    float halfW = r.DisplayHeight750 * 0.44f;
                    maxPetRightX = Mathf.Max(maxPetRightX, r.BasePos750.x + halfW);
                }
            }
            // 左端紧贴左屏外 -8px，右侧迎敌弧壁稳稳立于前排先锋前方 +86px 处（5 宠 100% 居于罩内，0% 割裂任何前/后排角色，同时与右敌留足 >110px 决斗走廊！）
            _sanctuaryLeftX750 = -8f;
            _sanctuaryRightWallX750 = Mathf.Clamp(maxPetRightX + 86f, 368f, 396f);
            _sanctuaryTopY750 = _L.SpriteZoneTop - 2f;
            _sanctuaryBotY750 = _L.ArenaBottom + 2f;
            SyncSanctuaryMetrics();
        }

        private void SyncSanctuaryMetrics()
        {
            _teamDomeW750 = Mathf.Max(320f, _sanctuaryRightWallX750 - _sanctuaryLeftX750);
            _teamDomeH750 = Mathf.Max(360f, _sanctuaryBotY750 - _sanctuaryTopY750);
            _teamCenter750 = new Vector2((_sanctuaryLeftX750 + _sanctuaryRightWallX750) * 0.5f, (_sanctuaryTopY750 + _sanctuaryBotY750) * 0.5f);
            _teamGround750 = new Vector2(_sanctuaryRightWallX750 * 0.46f, _sanctuaryBotY750 - 30f);
        }

        // ════════════ 1. 构建全阵左锚定天穹护壁结界（0% 割裂 5 宠） ════════════

        private void BuildTeamShieldLayers()
        {
            var whiteSp = BattleMaterials.WhiteSquareSprite();

            // L0 脚底锚定柔和青玉光池（纯 SoftGoldHalo 柔和光晕铺地，去除生硬 ThinRingSprite 线框椭圆）
            _teamShieldGroundImg = UiKit.CreateImage("TeamShieldGroundSeal", _groundLayerRt, new Color(0.28f, 0.88f, 1f, 0.24f));
            _teamShieldGroundImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _teamShieldGroundImg.material = BattleMaterials.Additive;
            _teamShieldGroundRt = (RectTransform)_teamShieldGroundImg.transform;
            _teamShieldGroundRt.gameObject.SetActive(false);

            // L1 背后凹面内壳（静默时极轻薄透明 0.08，释放/挡刀瞬间再璀璨亮起，绝不把仙侠庭院劈成两半！）
            _teamShieldBackImg = UiKit.CreateImage("TeamShieldBackShell", _backLayerRt, Color.white);
            _teamShieldBackImg.sprite = whiteSp;
            _teamShieldBackMat = BattleMaterials.CreateVolumetricShieldMaterialInstance();
            if (_teamShieldBackMat != null)
            {
                ConfigureShieldMaterial(_teamShieldBackMat, isFront: false, isSanctuary: true,
                    UiTheme.Hex(0x18A8E0), UiTheme.Hex(0x98F8FF), UiTheme.Hex(0x0A354E), fresnelPow: 2.6f, hexScale: 6.2f);
                _teamShieldBackMat.SetFloat(PropAlphaScale, 0.04f);
                _teamShieldBackImg.material = _teamShieldBackMat;
            }
            else
            {
                _teamShieldBackImg.sprite = UiSprites.SoftGoldHalo();
                _teamShieldBackImg.color = new Color(0.28f, 0.82f, 1f, 0.06f);
            }
            _teamShieldBackRt = (RectTransform)_teamShieldBackImg.transform;
            _teamShieldBackRt.gameObject.SetActive(false);

            // L2 前方球面菲涅尔主弧壁（常态极淡清透 0.08 零遮挡仙侠舞台，施盾/格挡瞬间动态燃亮至 0.94 爆开六角涟漪！）
            _teamShieldFrontImg = UiKit.CreateImage("TeamShieldFrontDome", _frontLayerRt, Color.white);
            _teamShieldFrontImg.sprite = whiteSp;
            _teamShieldFrontMat = BattleMaterials.CreateVolumetricShieldMaterialInstance();
            if (_teamShieldFrontMat != null)
            {
                ConfigureShieldMaterial(_teamShieldFrontMat, isFront: true, isSanctuary: true,
                    UiTheme.Hex(0x20B6F0), UiTheme.Hex(0xBAFEFF), UiTheme.Hex(0x0A3852), fresnelPow: 3.85f, hexScale: 7.2f);
                _teamShieldFrontMat.SetFloat(PropAlphaScale, 0.08f);
                _teamShieldFrontImg.material = _teamShieldFrontMat;
            }
            else
            {
                _teamShieldFrontImg.sprite = UiSprites.SoftGoldHalo();
                _teamShieldFrontImg.color = new Color(0.55f, 0.94f, 1f, 0.08f);
            }
            _teamShieldFrontRt = (RectTransform)_teamShieldFrontImg.transform;
            _teamShieldFrontRt.gameObject.SetActive(false);

            // 清除原先飘在战场中线的 3 枚蓝色悬浮散点，保持仙侠庭院通透干净！
            _shieldRunes.Clear();
            _shieldRuneImgs.Clear();
        }

        private static void ConfigureShieldMaterial(
            Material mat, bool isFront, bool isSanctuary, Color core, Color rim, Color ink, float fresnelPow, float hexScale)
        {
            mat.SetFloat(PropLayerMode, isFront ? 1f : 0f);
            mat.SetFloat(PropSanctuaryMode, isSanctuary ? 1f : 0f);
            mat.SetColor(PropCoreColor, core);
            mat.SetColor(PropRimColor, rim);
            mat.SetColor(PropInkColor, ink);
            mat.SetFloat(PropFresnelPow, fresnelPow);
            mat.SetFloat(PropHexScale, hexScale);
            mat.SetFloat(PropAlphaScale, 1.0f);
            mat.SetFloat(PropHitFlash, 0f);
            mat.SetFloat(PropRippleRadius, 0f);
            mat.SetVector(PropHitDir, new Vector4(0.96f, 0.04f, 0f, 0f));
            mat.SetFloat(PropLowFlicker, 0f);
        }

        // ════════════ 2. 构建我方灵宠战意流光与优雅光学增益/减益层（零卡通贴纸！） ════════════

        private void BuildTeamBuffDebuffLayers()
        {
            // 暖金战意地面光域
            _teamAtkFloorGlowImg = UiKit.CreateImage("TeamAtkFloorGlow", _groundLayerRt, new Color(1f, 0.72f, 0.22f, 0.28f));
            _teamAtkFloorGlowImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _teamAtkFloorGlowImg.material = BattleMaterials.Additive;
            _teamAtkFloorGlowImg.gameObject.SetActive(false);

            // 单宠封技脚底柔和紫光晕（去除硬线框圆环）
            var sealRing = UiKit.CreateImage("TeamSealFloorRing", _groundLayerRt, new Color(0.76f, 0.36f, 1f, 0.42f));
            sealRing.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) sealRing.material = BattleMaterials.Additive;
            _teamSealRingRt = (RectTransform)sealRing.transform;
            _teamSealRingRt.gameObject.SetActive(false);

            _teamStatusRootRt = UiKit.CreateRect("TeamStatusVisualRoot", _frontLayerRt);
            UiKit.Stretch(_teamStatusRootRt);

            // 全队增伤：10 缕柔和升腾金色战意光丝 + 细小鎏金光尘（Additive 光学质感，告别笨重黑边大箭头！）
            _teamAtkGroupRt = UiKit.CreateRect("TeamAtkBuffFx", _teamStatusRootRt);
            UiKit.Stretch(_teamAtkGroupRt);
            _teamAtkMotes.Clear();
            Vector2[] atkOffsets =
            {
                new Vector2(-118f, 118f), new Vector2(-86f, 32f), new Vector2(-112f, -46f),
                new Vector2(-42f, 138f),  new Vector2(-24f, -12f),
                new Vector2(28f, 92f),    new Vector2(46f, -38f),
                new Vector2(76f, 126f),   new Vector2(88f, 24f),  new Vector2(68f, -84f),
            };
            for (int i = 0; i < atkOffsets.Length; i++)
            {
                bool isStar = (i % 3 == 0);
                Color col = isStar ? new Color(1f, 0.94f, 0.58f, 0.92f) : new Color(1f, 0.76f, 0.24f, 0.86f);
                var img = UiKit.CreateImage($"SpiritWisp_{i}", _teamAtkGroupRt, col);
                if (isStar && _spStarGlint != null)
                {
                    img.sprite = _spStarGlint;
                    img.preserveAspect = true;
                }
                else
                {
                    img.sprite = UiSprites.SoftGoldHalo();
                }
                if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
                _teamAtkMotes.Add(new OpticalMote
                {
                    Rt = (RectTransform)img.transform,
                    Img = img,
                    Offset750 = atkOffsets[i],
                    Phase = i * 0.19f,
                    Speed = 0.56f + (i % 3) * 0.14f,
                    DriftY750 = 78f + (i % 2) * 26f,
                    SwayX750 = 5f,
                    Width750 = isStar ? 18f : 9f,
                    Height750 = isStar ? 18f : 34f,
                    MaxAlpha = isStar ? 0.90f : 0.78f,
                    BaseColor = col,
                    Spin = isStar,
                });
            }
            _teamAtkGroupRt.gameObject.SetActive(false);

            // 必暴击：3 枚锋利灿白四芒光学星辉（Additive 悬于前排领队武器侧）
            _teamCritGroupRt = UiKit.CreateRect("TeamCritBuffFx", _teamStatusRootRt);
            UiKit.Stretch(_teamCritGroupRt);
            _teamCritFlares.Clear();
            for (int i = 0; i < 3; i++)
            {
                var img = UiKit.CreateImage($"CritFlare_{i}", _teamCritGroupRt, new Color(1f, 0.95f, 0.62f, 0.94f));
                img.sprite = _spStarGlint != null ? _spStarGlint : UiSprites.SoftGoldHalo();
                img.preserveAspect = true;
                if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
                var rt = (RectTransform)img.transform;
                _L.SetCenter(rt, _teamCenter750.x, _teamCenter750.y, 30f, 30f);
                _teamCritFlares.Add(rt);
            }
            _teamCritGroupRt.gameObject.SetActive(false);

            // 单属性增伤容器（按匹配属性宠精准升腾对应属性色光丝）
            _teamElemGroupRt = UiKit.CreateRect("TeamElemBuffFx", _teamStatusRootRt);
            UiKit.Stretch(_teamElemGroupRt);
            _teamElemGroupRt.gameObject.SetActive(false);

            // 转珠延时 / 缩时 轻盈沙漏微标
            _teamTimeBadgeImg = UiKit.CreateImage("TeamTimeBuffFx", _teamStatusRootRt, Color.white);
            _teamTimeBadgeImg.sprite = _spTimeUp != null ? _spTimeUp : UiSprites.SoftGoldHalo();
            _teamTimeBadgeImg.preserveAspect = true;
            _teamTimeBadgeRt = (RectTransform)_teamTimeBadgeImg.transform;
            _teamTimeBadgeRt.gameObject.SetActive(false);

            // 我方中毒：6 缕细腻上升紫绿毒雾微粒（配合灵宠本体 _PoisonAmt 紫绿浸染！）
            _teamPoisonGroupRt = UiKit.CreateRect("TeamPoisonDebuffFx", _teamStatusRootRt);
            UiKit.Stretch(_teamPoisonGroupRt);
            _teamPoisonMotes.Clear();
            for (int i = 0; i < 6; i++)
            {
                Color pCol = (i % 2 == 0) ? new Color(0.68f, 0.28f, 0.96f, 0.72f) : new Color(0.48f, 0.94f, 0.34f, 0.76f);
                var img = UiKit.CreateImage($"PoisonMist_{i}", _teamPoisonGroupRt, pCol);
                img.sprite = UiSprites.SoftGoldHalo();
                if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
                _teamPoisonMotes.Add(new OpticalMote
                {
                    Rt = (RectTransform)img.transform,
                    Img = img,
                    Offset750 = new Vector2(-105f + i * 42f, -35f + (i % 3) * 65f),
                    Phase = i * 0.21f,
                    Speed = 0.48f + (i % 2) * 0.14f,
                    DriftY750 = 64f,
                    SwayX750 = 10f,
                    Width750 = 20f + (i % 2) * 8f,
                    Height750 = 20f + (i % 2) * 8f,
                    MaxAlpha = 0.68f,
                    BaseColor = pCol,
                });
            }
            _teamPoisonGroupRt.gameObject.SetActive(false);

            // 我方攻弱：6 缕暗紫下沉衰弱流光丝（无笨重卡通箭）
            _teamWeakGroupRt = UiKit.CreateRect("TeamWeakDebuffFx", _teamStatusRootRt);
            UiKit.Stretch(_teamWeakGroupRt);
            _teamWeakMotes.Clear();
            for (int i = 0; i < 6; i++)
            {
                Color wCol = new Color(0.62f, 0.34f, 0.92f, 0.76f);
                var img = UiKit.CreateImage($"WeakDrain_{i}", _teamWeakGroupRt, wCol);
                img.sprite = UiSprites.SoftGoldHalo();
                _teamWeakMotes.Add(new OpticalMote
                {
                    Rt = (RectTransform)img.transform,
                    Img = img,
                    Offset750 = new Vector2(-100f + i * 40f, -60f + (i % 2) * 75f),
                    Phase = i * 0.23f,
                    Speed = 0.60f,
                    DriftY750 = 62f,
                    SwayX750 = 3f,
                    Width750 = 8f,
                    Height750 = 28f,
                    MaxAlpha = 0.72f,
                    BaseColor = wCol,
                    Downward = true,
                });
            }
            _teamWeakGroupRt.gameObject.SetActive(false);

            // 封技：精准挂在被封灵宠头顶的紫金符锁
            var lockImg = UiKit.CreateImage("TeamSealLockFx", _teamStatusRootRt, Color.white);
            lockImg.sprite = _spSealLock != null ? _spSealLock : UiSprites.SoftGoldHalo();
            lockImg.preserveAspect = true;
            _teamSealLockRt = (RectTransform)lockImg.transform;
            _teamSealLockRt.gameObject.SetActive(false);
        }

        // ════════════ 3. 构建怪物全身融合 AAA 手绘光学体积 Debuff 层 & 敌方护壁 ════════════

        private void BuildEnemyStatusLayers()
        {
            var whiteSp = BattleMaterials.WhiteSquareSprite();

            // 敌方减伤护壁：暖琥珀铜金立体椭圆护盾（SanctuaryMode=0 单体立体罩）
            var ebBack = UiKit.CreateImage("EnemyBarrierBack", _backLayerRt, Color.white);
            ebBack.sprite = whiteSp;
            _enemyBarrierBackMat = BattleMaterials.CreateVolumetricShieldMaterialInstance();
            if (_enemyBarrierBackMat != null)
            {
                ConfigureShieldMaterial(_enemyBarrierBackMat, isFront: false, isSanctuary: false,
                    UiTheme.Hex(0xD8882C), UiTheme.Hex(0xFFE08C), UiTheme.Hex(0x4A220A), fresnelPow: 2.4f, hexScale: 6.0f);
                ebBack.material = _enemyBarrierBackMat;
            }
            else
            {
                ebBack.sprite = BattleMaterials.ThinRingSprite();
                ebBack.color = new Color(0.92f, 0.68f, 0.30f, 0.22f);
            }
            _enemyBarrierBackRt = (RectTransform)ebBack.transform;
            _enemyBarrierBackRt.gameObject.SetActive(false);

            var ebFront = UiKit.CreateImage("EnemyBarrierFront", _frontLayerRt, Color.white);
            ebFront.sprite = whiteSp;
            _enemyBarrierFrontMat = BattleMaterials.CreateVolumetricShieldMaterialInstance();
            if (_enemyBarrierFrontMat != null)
            {
                ConfigureShieldMaterial(_enemyBarrierFrontMat, isFront: true, isSanctuary: false,
                    UiTheme.Hex(0xE09234), UiTheme.Hex(0xFFE8A4), UiTheme.Hex(0x4E240A), fresnelPow: 3.4f, hexScale: 6.8f);
                ebFront.material = _enemyBarrierFrontMat;
            }
            else
            {
                ebFront.sprite = BattleMaterials.ThinRingSprite();
                ebFront.color = new Color(1f, 0.82f, 0.45f, 0.68f);
            }
            _enemyBarrierFrontRt = (RectTransform)ebFront.transform;
            _enemyBarrierFrontRt.gameObject.SetActive(false);

            // ── A. 通体灼烧（背后光晕 + 背后流动手绘烈焰旋涡 + 前方下身火舌环卷 + 12 枚持续上升灼热火星 + 4 缕热烟） ──
            _enemyBurnBackGroupRt = UiKit.CreateRect("EnemyBurnBackShroud", _backLayerRt);
            UiKit.Stretch(_enemyBurnBackGroupRt);

            _enemyBurnBackHaloImg = UiKit.CreateImage("BurnHeatHalo", _enemyBurnBackGroupRt, new Color(1f, 0.36f, 0.08f, 0.46f));
            _enemyBurnBackHaloImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _enemyBurnBackHaloImg.material = BattleMaterials.Additive;

            var bBackVortex = UiKit.CreateImage("BurnBackVortex", _enemyBurnBackGroupRt, new Color(1f, 0.72f, 0.36f, 0.82f));
            bBackVortex.sprite = _spFireVortex != null ? _spFireVortex : UiSprites.SoftGoldHalo();
            bBackVortex.preserveAspect = true;
            _enemyBurnBackMat = CreateFireShroudMaterial(isFront: false);
            if (_enemyBurnBackMat != null) bBackVortex.material = _enemyBurnBackMat;
            _enemyBurnBackVortexRt = (RectTransform)bBackVortex.transform;
            _enemyBurnBackGroupRt.gameObject.SetActive(false);

            // ── B. 破防：脚底手绘猩红碎甲法阵 (fx_aaa_earth_crack 原比例无拉伸) ──
            _enemyDefBreakGroundImg = UiKit.CreateImage("EnemyDefBreakGroundSeal", _groundLayerRt, new Color(1f, 0.24f, 0.16f, 0.84f));
            _enemyDefBreakGroundImg.sprite = _spEarthCrack != null ? _spEarthCrack : BattleMaterials.ThinRingSprite();
            _enemyDefBreakGroundImg.preserveAspect = true;
            _enemyDefBreakGroundRt = (RectTransform)_enemyDefBreakGroundImg.transform;
            _enemyDefBreakGroundRt.gameObject.SetActive(false);

            // ── D. 狂暴 / 蓄力：脚底猩红怒焰光域 ──
            _enemyRageFloorGlowImg = UiKit.CreateImage("EnemyRageFloorGlow", _groundLayerRt, new Color(1f, 0.20f, 0.14f, 0.44f));
            _enemyRageFloorGlowImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _enemyRageFloorGlowImg.material = BattleMaterials.Additive;
            _enemyRageFloorGlowImg.gameObject.SetActive(false);

            // ── 怪物前景光学状态总层 ──
            _enemyFrontStatusRootRt = UiKit.CreateRect("EnemyVolumetricStatusRoot", _frontLayerRt);
            UiKit.Stretch(_enemyFrontStatusRootRt);

            // A-Front: 下身环卷流动手绘烈焰 + 12 枚持续升腾炽热火星 + 4 缕炭灰热烟
            _enemyBurnFrontGroupRt = UiKit.CreateRect("EnemyBurnFrontShroud", _enemyFrontStatusRootRt);
            UiKit.Stretch(_enemyBurnFrontGroupRt);

            var bFrontVortex = UiKit.CreateImage("BurnFrontVortex", _enemyBurnFrontGroupRt, new Color(1f, 0.82f, 0.44f, 0.62f));
            bFrontVortex.sprite = _spFireVortex != null ? _spFireVortex : UiSprites.SoftGoldHalo();
            bFrontVortex.preserveAspect = true;
            _enemyBurnFrontMat = CreateFireShroudMaterial(isFront: true);
            if (_enemyBurnFrontMat != null) bFrontVortex.material = _enemyBurnFrontMat;
            _enemyBurnFrontVortexRt = (RectTransform)bFrontVortex.transform;

            _enemyBurnEmbers.Clear();
            // 4 缕暗灰热烟先建（排在火星之下）
            for (int i = 0; i < 4; i++)
            {
                Color ashCol = new Color(0.18f, 0.08f, 0.05f, 0.36f);
                var ashImg = UiKit.CreateImage($"BurnAsh_{i}", _enemyBurnFrontGroupRt, ashCol);
                ashImg.sprite = UiSprites.SoftGoldHalo();
                _enemyBurnEmbers.Add(new OpticalMote
                {
                    Rt = (RectTransform)ashImg.transform,
                    Img = ashImg,
                    Offset750 = new Vector2(-46f + i * 32f, -38f - (i % 2) * 28f),
                    Phase = i * 0.27f,
                    Speed = 0.42f + (i % 2) * 0.10f,
                    DriftY750 = 96f,
                    SwayX750 = 14f,
                    Width750 = 36f + (i % 2) * 10f,
                    Height750 = 36f + (i % 2) * 10f,
                    MaxAlpha = 0.34f,
                    BaseColor = ashCol,
                });
            }
            // 12 枚高炽火星持续从脚踝/躯干/肩头飙升
            for (int i = 0; i < 12; i++)
            {
                bool isFlare = (i % 4 == 0);
                Color eCol = (i % 3 == 0) ? new Color(1f, 0.94f, 0.56f, 0.96f)
                    : (i % 3 == 1 ? new Color(1f, 0.56f, 0.12f, 0.94f) : new Color(1f, 0.30f, 0.06f, 0.92f));
                var eImg = UiKit.CreateImage($"BurnEmber_{i}", _enemyBurnFrontGroupRt, eCol);
                if (isFlare && _spStarGlint != null)
                {
                    eImg.sprite = _spStarGlint;
                    eImg.preserveAspect = true;
                }
                else
                {
                    eImg.sprite = UiSprites.SoftGoldHalo();
                }
                if (BattleMaterials.Additive != null) eImg.material = BattleMaterials.Additive;
                float angX = ((i % 6) - 2.5f) * 26f + (i / 6) * 10f;
                float startY = 82f - (i % 4) * 34f;
                _enemyBurnEmbers.Add(new OpticalMote
                {
                    Rt = (RectTransform)eImg.transform,
                    Img = eImg,
                    Offset750 = new Vector2(angX, startY),
                    Phase = i * 0.13f,
                    Speed = 0.72f + (i % 3) * 0.18f,
                    DriftY750 = 138f + (i % 3) * 30f,
                    SwayX750 = 12f + (i % 2) * 6f,
                    Width750 = isFlare ? 16f : (7f + (i % 3) * 3f),
                    Height750 = isFlare ? 16f : (14f + (i % 3) * 6f),
                    MaxAlpha = 0.96f,
                    BaseColor = eCol,
                    Spin = isFlare,
                });
            }
            _enemyBurnFrontGroupRt.gameObject.SetActive(false);

            // B-Front: 破防 6 枚剥落猩红碎甲光屑（配合怪物本体 _DefBreakAmt 龟裂猩红裂纹！）
            _enemyDefBreakFrontRt = UiKit.CreateRect("EnemyDefBreakShards", _enemyFrontStatusRootRt);
            UiKit.Stretch(_enemyDefBreakFrontRt);
            _enemyDefBreakShards.Clear();
            for (int i = 0; i < 6; i++)
            {
                Color cCol = (i % 2 == 0) ? new Color(1f, 0.22f, 0.14f, 0.92f) : new Color(1f, 0.62f, 0.24f, 0.90f);
                var sImg = UiKit.CreateImage($"BreakShard_{i}", _enemyDefBreakFrontRt, cCol);
                sImg.sprite = UiSprites.SoftGoldHalo();
                if (BattleMaterials.Additive != null) sImg.material = BattleMaterials.Additive;
                _enemyDefBreakShards.Add(new OpticalMote
                {
                    Rt = (RectTransform)sImg.transform,
                    Img = sImg,
                    Offset750 = new Vector2(-58f + i * 24f, -48f + (i % 3) * 34f),
                    Phase = i * 0.19f,
                    Speed = 0.74f + (i % 2) * 0.16f,
                    DriftY750 = 92f,
                    SwayX750 = 8f,
                    Width750 = 7f,
                    Height750 = 22f,
                    MaxAlpha = 0.90f,
                    BaseColor = cCol,
                    Downward = true,
                });
            }
            _enemyDefBreakFrontRt.gameObject.SetActive(false);

            // C. 眩晕：纯 Additive 柔亮四芒星光环绕（彻底去掉怪物头顶的程序化细线椭圆圈！）
            _enemyStunRootRt = UiKit.CreateRect("EnemyStunHalo", _enemyFrontStatusRootRt);
            _enemyStunRingRt = null;

            _enemyStunStars.Clear();
            _enemyStunStarImgs.Clear();
            for (int i = 0; i < 3; i++)
            {
                var st = UiKit.CreateImage($"StunStar_{i}", _enemyStunRootRt, new Color(1f, 0.95f, 0.60f, 0.98f));
                st.sprite = _spStarGlint != null ? _spStarGlint : UiSprites.SoftGoldHalo();
                st.preserveAspect = true;
                if (BattleMaterials.Additive != null) st.material = BattleMaterials.Additive;
                var srt = UiKit.AnchorCenter((RectTransform)st.transform, 0f, 0f, _L.Px(34f), _L.Px(34f));
                _enemyStunStars.Add(srt);
                _enemyStunStarImgs.Add(st);
            }
            _enemyStunRootRt.gameObject.SetActive(false);

            // D-Front: 狂暴/蓄力 6 枚上升赤红过载斗气火星（配合怪物本体 _RageAmt 血红轮廓焰！）
            _enemyRageFrontRt = UiKit.CreateRect("EnemyRageEmbers", _enemyFrontStatusRootRt);
            UiKit.Stretch(_enemyRageFrontRt);
            _enemyRageEmbers.Clear();
            for (int i = 0; i < 6; i++)
            {
                Color rCol = new Color(1f, 0.20f, 0.16f, 0.92f);
                var rImg = UiKit.CreateImage($"RageSpark_{i}", _enemyRageFrontRt, rCol);
                rImg.sprite = UiSprites.SoftGoldHalo();
                if (BattleMaterials.Additive != null) rImg.material = BattleMaterials.Additive;
                _enemyRageEmbers.Add(new OpticalMote
                {
                    Rt = (RectTransform)rImg.transform,
                    Img = rImg,
                    Offset750 = new Vector2(-62f + i * 25f, 70f - (i % 2) * 32f),
                    Phase = i * 0.17f,
                    Speed = 0.88f + (i % 2) * 0.18f,
                    DriftY750 = 148f,
                    SwayX750 = 8f,
                    Width750 = 8f,
                    Height750 = 30f,
                    MaxAlpha = 0.92f,
                    BaseColor = rCol,
                });
            }
            _enemyRageFrontRt.gameObject.SetActive(false);

            // E. 威吓推迟瞬态冲击环（清爽纯光环反馈，无卡通冷汗贴纸）
            _enemyShockRingImg = UiKit.CreateImage("EnemyIntimidateRing", _enemyFrontStatusRootRt, new Color(0.55f, 0.92f, 1f, 0.85f));
            _enemyShockRingImg.sprite = BattleMaterials.ThinRingSprite();
            if (BattleMaterials.Additive != null) _enemyShockRingImg.material = BattleMaterials.Additive;
            _enemyShockRingRt = (RectTransform)_enemyShockRingImg.transform;
            _enemyShockRingRt.gameObject.SetActive(false);
        }

        private Material CreateFireShroudMaterial(bool isFront)
        {
            var mat = BattleMaterials.CreateFxUberMaterialInstance();
            if (mat == null) return null;
            if (_noiseTex != null) mat.SetTexture(UberNoiseTex, _noiseTex);
            mat.SetColor(UberColor, isFront ? new Color(1f, 0.78f, 0.36f, 0.68f) : new Color(1f, 0.52f, 0.16f, 0.86f));
            mat.SetColor(UberCoreColor, new Color(1f, 0.96f, 0.62f, 1f));
            mat.SetVector(UberScroll, isFront ? new Vector4(-0.42f, -1.75f, 0.35f, -2.35f) : new Vector4(0.32f, -1.45f, -0.48f, -1.95f));
            mat.SetVector(UberNoiseScale, new Vector4(1.65f, 1.55f, 0f, 0f));
            mat.SetFloat(UberDistort, isFront ? 0.072f : 0.060f);
            mat.SetFloat(UberDissolve, isFront ? 0.14f : 0.08f);
            mat.SetFloat(UberEdgeSoft, 0.24f);
            mat.SetFloat(UberEdgeBoost, 1.48f);
            mat.SetFloat(UberCorePower, -1f); // 保留手绘原画的炽黄/赤橙层次色彩！
            mat.SetFloat(UberSrcBlend, 5f);   // SrcAlpha (明亮战区下 AlphaBlend 色彩最饱满不发白！)
            mat.SetFloat(UberDstBlend, 10f);  // OneMinusSrcAlpha
            return mat;
        }

        private void RepositionTeamVisuals()
        {
            if (_teamShieldGroundRt != null)
            {
                _L.SetCenter(_teamShieldGroundRt, _teamGround750.x, _teamGround750.y - 4f, _sanctuaryRightWallX750 * 0.94f, 54f);
            }
            if (_teamShieldBackRt != null)
            {
                _teamShieldBackRt.anchorMin = new Vector2(0f, 1f);
                _teamShieldBackRt.anchorMax = new Vector2(0f, 1f);
                _teamShieldBackRt.pivot = new Vector2(0f, 0.5f);
                _teamShieldBackRt.anchoredPosition = _L.Pos(_sanctuaryLeftX750, _teamCenter750.y);
                _teamShieldBackRt.sizeDelta = new Vector2(_L.Px(_teamDomeW750 * 1.01f), _L.Px(_teamDomeH750 * 1.01f));
            }
            if (_teamShieldFrontRt != null)
            {
                _teamShieldFrontRt.anchorMin = new Vector2(0f, 1f);
                _teamShieldFrontRt.anchorMax = new Vector2(0f, 1f);
                _teamShieldFrontRt.pivot = new Vector2(0f, 0.5f);
                _teamShieldFrontRt.anchoredPosition = _L.Pos(_sanctuaryLeftX750, _teamCenter750.y);
                _teamShieldFrontRt.sizeDelta = new Vector2(_L.Px(_teamDomeW750), _L.Px(_teamDomeH750));
            }
            if (_teamAtkFloorGlowImg != null)
            {
                _L.SetCenter((RectTransform)_teamAtkFloorGlowImg.transform, _teamGround750.x, _teamGround750.y - 6f, _sanctuaryRightWallX750 * 0.94f, 118f);
            }
            if (_teamTimeBadgeRt != null)
            {
                _L.SetCenter(_teamTimeBadgeRt, _sanctuaryRightWallX750 - 24f, _sanctuaryBotY750 - 34f, 40f, 40f);
            }
        }

        private void RepositionEnemyVisuals()
        {
            float bw = Mathf.Clamp(_enemyHeight750 * 1.12f, 210f, 300f);
            float bh = Mathf.Clamp(_enemyHeight750 * 1.10f, 210f, 310f);
            if (_enemyBarrierBackRt != null)
            {
                _L.SetCenter(_enemyBarrierBackRt, _enemyCenter750.x, _enemyCenter750.y, bw * 1.02f, bh * 1.02f);
            }
            if (_enemyBarrierFrontRt != null)
            {
                _L.SetCenter(_enemyBarrierFrontRt, _enemyCenter750.x, _enemyCenter750.y, bw, bh);
            }
            if (_enemyRageFloorGlowImg != null)
            {
                _L.SetCenter((RectTransform)_enemyRageFloorGlowImg.transform, _enemyGround750.x, _enemyGround750.y - 6f, bw * 0.98f, bw * 0.40f);
            }
            if (_enemyDefBreakGroundRt != null)
            {
                float crackW = Mathf.Clamp(_enemyHeight750 * 1.06f, 200f, 276f);
                // fx_aaa_earth_crack 原图自带 2.5D 透视比例，按原比例设置 sizeDelta 杜绝拉伸变形！
                float aspect = (_spEarthCrack != null && _spEarthCrack.rect.height > 1f)
                    ? (_spEarthCrack.rect.width / _spEarthCrack.rect.height) : 1.38f;
                _L.SetCenter(_enemyDefBreakGroundRt, _enemyGround750.x, _enemyGround750.y - 8f, crackW, crackW / aspect);
            }

            // 灼烧手绘火焰旋涡双层包覆（保持 fx_aaa_fire_vortex 原始纵横比，零 IMAGE_DISTORTED）
            float vortexAspect = (_spFireVortex != null && _spFireVortex.rect.height > 1f)
                ? (_spFireVortex.rect.width / _spFireVortex.rect.height) : 1.28f;
            if (_enemyBurnBackHaloImg != null)
            {
                _L.SetCenter((RectTransform)_enemyBurnBackHaloImg.transform, _enemyCenter750.x, _enemyCenter750.y + 8f, _enemyHeight750 * 1.26f, _enemyHeight750 * 1.18f);
            }
            if (_enemyBurnBackVortexRt != null)
            {
                float vw = _enemyHeight750 * 1.16f;
                _L.SetCenter(_enemyBurnBackVortexRt, _enemyCenter750.x, _enemyCenter750.y + 10f, vw, vw / vortexAspect);
            }
            if (_enemyBurnFrontVortexRt != null)
            {
                // 前景火环压低至腰腹与脚踝，让怪物灼烧通红的面容与破防裂纹清晰可见！
                float fw = _enemyHeight750 * 0.88f;
                _L.SetCenter(_enemyBurnFrontVortexRt, _enemyCenter750.x, _enemyGround750.y - _enemyHeight750 * 0.26f, fw, fw / vortexAspect);
            }

            float headY = Mathf.Max(_L.SpriteZoneTop + 26f, _enemyGround750.y - _enemyHeight750 * 0.94f);
            if (_enemyStunRootRt != null)
            {
                _L.SetCenter(_enemyStunRootRt, _enemyCenter750.x, headY, 168f, 52f);
            }
            if (_enemyShockRingRt != null)
            {
                _L.SetCenter(_enemyShockRingRt, _enemyCenter750.x, _enemyCenter750.y, 120f, 120f);
            }
        }

        // ════════════ 状态同步入口（由 BattleHudView.RefreshStatusIcons 实时驱动） ════════════

        public void SyncStatuses(BattleStatusStore statuses, EnemyUnit enemy, int heroMaxHp)
        {
            if (statuses == null) return;

            // 1. 全阵 5 宠左锚定天穹护壁结界
            var shield = statuses.Get("team", "shield");
            bool wantShield = shield != null && shield.Value > 0.5;
            if (wantShield) EnsureTeamShieldBuilt();
            if (wantShield && !_teamShieldActive)
            {
                SetTeamShieldVisible(true, playCastAnim: true);
            }
            else if (!wantShield && _teamShieldActive)
            {
                SetTeamShieldVisible(false, playCastAnim: false);
            }
            _teamShieldLowFlicker = (wantShield && heroMaxHp > 0 && shield.Value < heroMaxHp * 0.16) ? 0.65f : 0f;

            // 2. 全队增益 / 减益 —— 先驱动每一只灵宠本体 Shader 战意/中毒光边，再启轻盈光学层！
            bool hasTeamAtk = statuses.Get("team", "teamDamageBuff") != null;
            bool hasCrit = statuses.Get("team", "guaranteedCrit") != null;
            var elemBuff = statuses.Get("team", "elementDamageBuff");
            string wantEl = elemBuff != null ? elemBuff.Element : null;
            bool hasTeamPoison = statuses.Get("team", "dot") != null;
            bool hasTeamWeak = statuses.Get("team", "atkDebuff") != null;
            bool hasExtraTime = statuses.Get("team", "extraDragTime") != null;
            bool hasTimeSqueeze = statuses.Get("team", "timeSqueeze") != null;
            int? sealedIdx = statuses.SealedPetIndex();
            bool hasSeal = sealedIdx.HasValue;
            if (hasTeamAtk || hasCrit || !string.IsNullOrEmpty(wantEl) || hasTeamPoison || hasTeamWeak || hasExtraTime || hasTimeSqueeze || hasSeal)
            {
                EnsureTeamBuffsBuilt();
            }

            if (_petRigs != null)
            {
                for (int i = 0; i < _petRigs.Count; i++)
                {
                    var rig = _petRigs[i];
                    if (rig == null) continue;
                    float buffAmt = 0f;
                    Color buffCol = new Color(1f, 0.80f, 0.26f, 1f);
                    bool elemMatch = !string.IsNullOrEmpty(wantEl) && _teamDefs != null && i < _teamDefs.Count
                        && string.Equals(_teamDefs[i].Def.Element, wantEl, StringComparison.OrdinalIgnoreCase);
                    if (elemMatch)
                    {
                        buffAmt = 1.0f;
                        buffCol = Color.Lerp(BattleLayoutMetrics.FxElementColor(wantEl), Color.white, 0.22f);
                    }
                    else if (hasTeamAtk)
                    {
                        buffAmt = 0.92f;
                        buffCol = new Color(1f, 0.78f, 0.24f, 1f);
                    }
                    else if (hasCrit)
                    {
                        buffAmt = 0.80f;
                        buffCol = new Color(1f, 0.94f, 0.52f, 1f);
                    }
                    rig.SetStatusVisuals(
                        burn: 0f,
                        defBreak: 0f,
                        poison: hasTeamPoison ? 1f : 0f,
                        stun: 0f,
                        rage: 0f,
                        buff: buffAmt,
                        buffColor: buffCol);
                }
            }

            if (_teamAtkGroupRt != null) _teamAtkGroupRt.gameObject.SetActive(hasTeamAtk);
            if (_teamAtkFloorGlowImg != null) _teamAtkFloorGlowImg.gameObject.SetActive(hasTeamAtk);
            if (_teamCritGroupRt != null) _teamCritGroupRt.gameObject.SetActive(hasCrit);

            if (!string.Equals(wantEl, _activeElemBuffElement, StringComparison.OrdinalIgnoreCase))
            {
                _activeElemBuffElement = wantEl;
                RebuildElementBuffMotes(wantEl);
            }
            if (_teamElemGroupRt != null) _teamElemGroupRt.gameObject.SetActive(!string.IsNullOrEmpty(wantEl));

            if (_teamTimeBadgeRt != null && _teamTimeBadgeImg != null)
            {
                _teamTimeBadgeRt.gameObject.SetActive(hasExtraTime || hasTimeSqueeze);
                _teamTimeBadgeImg.color = hasTimeSqueeze && !hasExtraTime ? UiTheme.Hex(0xFF728A) : Color.white;
            }

            if (_teamPoisonGroupRt != null) _teamPoisonGroupRt.gameObject.SetActive(hasTeamPoison);
            if (_teamWeakGroupRt != null) _teamWeakGroupRt.gameObject.SetActive(hasTeamWeak);

            _sealedPetIndex = sealedIdx ?? -1;
            bool showLock = _sealedPetIndex >= 0 && _petRigs != null && _sealedPetIndex < _petRigs.Count && _petRigs[_sealedPetIndex] != null;
            if (_teamSealLockRt != null)
            {
                _teamSealLockRt.gameObject.SetActive(showLock);
                if (showLock)
                {
                    var rig = _petRigs[_sealedPetIndex];
                    _L.SetCenter(_teamSealLockRt, rig.BasePos750.x, rig.BasePos750.y - rig.DisplayHeight750 * 0.90f, 38f, 38f);
                }
            }
            if (_teamSealRingRt != null)
            {
                _teamSealRingRt.gameObject.SetActive(showLock);
                if (showLock)
                {
                    var rig = _petRigs[_sealedPetIndex];
                    _L.SetCenter(_teamSealRingRt, rig.BasePos750.x, rig.BasePos750.y, rig.DisplayHeight750 * 0.76f, rig.DisplayHeight750 * 0.22f);
                }
            }

            // 3. 怪物全身材质融合 Debuff & 敌方护壁
            bool enemyAlive = enemy != null && enemy.Hp > 0;
            bool enemyBurn = enemyAlive && statuses.Get("enemy", "dot") != null;
            bool enemyDefBreak = enemyAlive && statuses.Get("enemy", "enemyDefenseBreak") != null;
            bool enemyStun = enemyAlive && statuses.IsStunned("enemy");
            bool enemyRage = enemyAlive && (statuses.Get("enemy", "enrage") != null || statuses.Get("enemy", "charge") != null || enemy.Charging != null);
            bool enemyBarrier = enemyAlive && (
                (enemy.DmgReduction > 0.001)
                || statuses.Get("enemy", "enemyDamageReduction") != null
                || statuses.HasActiveGate()
                || statuses.Get("enemy", "resolve") != null);
            if (enemyBurn || enemyDefBreak || enemyStun || enemyRage || enemyBarrier)
            {
                EnsureEnemyStatusBuilt();
            }

            // 直接驱动怪物本体全身材质 Shader（通体灼烧/破防龟裂/眩晕失神摇晃/狂暴血红过载）！
            _enemyRig?.SetStatusVisuals(
                burn: enemyBurn ? 1f : 0f,
                defBreak: enemyDefBreak ? 1f : 0f,
                poison: 0f,
                stun: enemyStun ? 1f : 0f,
                rage: enemyRage ? 1f : 0f,
                buff: 0f,
                buffColor: Color.white);

            if (_enemyBurnBackGroupRt != null) _enemyBurnBackGroupRt.gameObject.SetActive(enemyBurn);
            if (_enemyBurnFrontGroupRt != null) _enemyBurnFrontGroupRt.gameObject.SetActive(enemyBurn);

            if (_enemyDefBreakGroundRt != null) _enemyDefBreakGroundRt.gameObject.SetActive(enemyDefBreak);
            if (_enemyDefBreakFrontRt != null) _enemyDefBreakFrontRt.gameObject.SetActive(enemyDefBreak);

            if (_enemyStunRootRt != null) _enemyStunRootRt.gameObject.SetActive(enemyStun);

            if (_enemyRageFloorGlowImg != null) _enemyRageFloorGlowImg.gameObject.SetActive(enemyRage);
            if (_enemyRageFrontRt != null) _enemyRageFrontRt.gameObject.SetActive(enemyRage);

            if (_enemyBarrierBackRt != null) _enemyBarrierBackRt.gameObject.SetActive(enemyBarrier);
            if (_enemyBarrierFrontRt != null) _enemyBarrierFrontRt.gameObject.SetActive(enemyBarrier);
        }

        private void RebuildElementBuffMotes(string element)
        {
            if (_teamElemGroupRt == null) return;
            UiKit.ClearChildren(_teamElemGroupRt);
            _teamElemMotes.Clear();
            if (string.IsNullOrEmpty(element) || _petRigs == null || _teamDefs == null) return;

            Color elCol = Color.Lerp(BattleLayoutMetrics.FxElementColor(element), Color.white, 0.25f);
            for (int i = 0; i < _petRigs.Count && i < _teamDefs.Count; i++)
            {
                if (!string.Equals(_teamDefs[i].Def.Element, element, StringComparison.OrdinalIgnoreCase)) continue;
                var rig = _petRigs[i];
                if (rig == null) continue;
                for (int k = 0; k < 3; k++)
                {
                    var img = UiKit.CreateImage($"ElWisp_{i}_{k}", _teamElemGroupRt, elCol);
                    img.sprite = UiSprites.SoftGoldHalo();
                    if (BattleMaterials.Additive != null) img.material = BattleMaterials.Additive;
                    Vector2 rel = new Vector2(
                        rig.BasePos750.x - _teamCenter750.x + (k - 1) * 24f,
                        rig.BasePos750.y - _teamCenter750.y - 12f);
                    _teamElemMotes.Add(new OpticalMote
                    {
                        Rt = (RectTransform)img.transform,
                        Img = img,
                        Offset750 = rel,
                        Phase = i * 0.21f + k * 0.33f,
                        Speed = 0.78f + (k % 2) * 0.14f,
                        DriftY750 = 88f,
                        SwayX750 = 6f,
                        Width750 = 9f,
                        Height750 = 32f,
                        MaxAlpha = 0.88f,
                        BaseColor = elCol,
                    });
                }
            }
        }

        // ════════════ 物理生命周期触发（起手展开 / 迎敌受击涟漪 / 破盾碎裂 / 威吓冲击 / 充能净化波） ════════════

        public void PlayShieldCastFx()
        {
            EnsureTeamShieldBuilt();
            SetTeamShieldVisible(true, playCastAnim: true);
        }

        private void SetTeamShieldVisible(bool visible, bool playCastAnim)
        {
            _teamShieldActive = visible;
            if (_teamShieldGroundRt != null) _teamShieldGroundRt.gameObject.SetActive(visible);
            if (_teamShieldBackRt != null) _teamShieldBackRt.gameObject.SetActive(visible);
            if (_teamShieldFrontRt != null) _teamShieldFrontRt.gameObject.SetActive(visible);
            for (int i = 0; i < _shieldRunes.Count; i++)
            {
                if (_shieldRunes[i] != null) _shieldRunes[i].gameObject.SetActive(visible);
            }
            if (visible)
            {
                _teamShieldCastT = playCastAnim ? 0f : -1f;
                _teamShieldScale = playCastAnim ? 0.55f : 1f;
                ApplyShieldScale(_teamShieldScale);
            }
            else
            {
                _teamShieldCastT = -1f;
                _teamShieldHitT = -1f;
            }
        }

        /// <summary>怪物攻击命中护盾右侧迎敌面：触发定向六角冲击波涟漪 + 受击火花；若击碎则 8 向晶体碎裂抛飞！</summary>
        public void TriggerTeamShieldHit(int absorbed, bool broken, BattleFxController fx)
        {
            if (!_teamShieldActive && absorbed <= 0) return;
            EnsureTeamShieldBuilt();
            Vector2 hitPt = TeamShieldImpactPos750;
            _teamShieldHitT = 0f;
            if (_teamShieldFrontMat != null)
            {
                _teamShieldFrontMat.SetVector(PropHitDir, new Vector4(0.96f, 0.04f, 0f, 0f));
                _teamShieldFrontMat.SetFloat(PropHitFlash, 1.0f);
                _teamShieldFrontMat.SetFloat(PropRippleRadius, 0.08f);
            }

            if (fx != null)
            {
                fx.SpawnImpactRing(hitPt.x, hitPt.y, UiTheme.Hex(0x88EEFF), broken ? 2.1f : 1.55f);
                fx.Burst(hitPt.x, hitPt.y, UiTheme.Hex(0x98F4FF), broken ? 20 : 12, broken ? 360f : 260f, 13f, 0.42f, 160f, true);
                fx.Burst(hitPt.x, hitPt.y, Color.white, 8, 220f, 10f, 0.28f, 90f, true);
            }

            if (broken)
            {
                _host.StartCoroutine(PlayShieldShatterRoutine());
                SetTeamShieldVisible(false, playCastAnim: false);
            }
        }

        private IEnumerator PlayShieldShatterRoutine()
        {
            if (_frontLayerRt == null) yield break;
            const int shardCount = 8;
            var rts = new RectTransform[shardCount];
            var imgs = new Image[shardCount];
            var vels = new Vector2[shardCount];
            var pos = new Vector2[shardCount];
            var spin = new float[shardCount];

            for (int i = 0; i < shardCount; i++)
            {
                float ny = Mathf.Lerp(-0.78f, 0.78f, i / (float)(shardCount - 1));
                float wallX = _sanctuaryRightWallX750 - Mathf.Pow(Mathf.Abs(ny), 2.8f) * 56f;
                pos[i] = new Vector2(wallX, _teamCenter750.y + ny * (_teamDomeH750 * 0.42f));
                float ang = ny * 1.15f + UnityEngine.Random.Range(-0.22f, 0.22f);
                vels[i] = new Vector2(Mathf.Cos(ang) * UnityEngine.Random.Range(180f, 340f), Mathf.Sin(ang) * UnityEngine.Random.Range(120f, 240f) - 90f);
                spin[i] = UnityEngine.Random.Range(-420f, 420f);

                var img = UiKit.CreateImage($"ShieldShard_{i}", _frontLayerRt, Color.white);
                img.sprite = _spShieldShard != null ? _spShieldShard : UiSprites.Circle(UiTheme.Hex(0x80ECFF), Color.white, 2f, 32);
                img.preserveAspect = true;
                var rt = (RectTransform)img.transform;
                float sz = UnityEngine.Random.Range(24f, 38f);
                _L.SetCenter(rt, pos[i].x, pos[i].y, sz, sz * 1.25f);
                rts[i] = rt;
                imgs[i] = img;
            }

            float t = 0f;
            const float dur = 0.56f;
            while (t < dur)
            {
                float dt = Time.deltaTime;
                t += dt;
                float u = Mathf.Clamp01(t / dur);
                for (int i = 0; i < shardCount; i++)
                {
                    if (rts[i] == null) continue;
                    vels[i].y += 620f * dt;
                    pos[i] += vels[i] * dt;
                    rts[i].anchoredPosition = _L.Pos(pos[i].x, pos[i].y);
                    rts[i].Rotate(0f, 0f, spin[i] * dt);
                    rts[i].localScale = Vector3.one * Mathf.Lerp(1.1f, 0.35f, u);
                    imgs[i].color = new Color(1f, 1f, 1f, 1f - u * u);
                }
                yield return null;
            }
            for (int i = 0; i < shardCount; i++)
            {
                if (rts[i] != null) UnityEngine.Object.Destroy(rts[i].gameObject);
            }
        }

        /// <summary>威吓推迟敌人行动：释放震慑寒芒冲击波环并令敌怪轻度震颤。</summary>
        public void TriggerEnemyIntimidateExpression()
        {
            EnsureEnemyStatusBuilt();
            _enemyShockLeft = 0.65f;
            if (_enemyShockRingRt != null) _enemyShockRingRt.gameObject.SetActive(true);
            _enemyRig?.TriggerDotTint(new Color(0.55f, 0.88f, 1f, 1f), 0.32f);
        }

        public void PlayTeamBuffCastFx(string statusKind, string element, BattleFxController fx)
        {
            if (fx == null) return;
            Color col = statusKind == "guaranteedCrit" ? UiTheme.Hex(0xFFE048)
                : statusKind == "extraDragTime" ? UiTheme.Hex(0x64F0BE)
                : statusKind == "elementDamageBuff" ? BattleLayoutMetrics.FxElementColor(element)
                : UiTheme.Hex(0xFFA834);

            if (statusKind == "elementDamageBuff" && _petRigs != null && _teamDefs != null)
            {
                for (int i = 0; i < _petRigs.Count && i < _teamDefs.Count; i++)
                {
                    if (!string.Equals(_teamDefs[i].Def.Element, element, StringComparison.OrdinalIgnoreCase)) continue;
                    var p = _petRigs[i].CenterWorld750;
                    fx.SpawnImpactRing(p.x, p.y, col, 1.45f);
                    fx.Burst(p.x, p.y, col, 12, 220f, 13f, 0.48f, -180f, true);
                }
            }
            else
            {
                fx.SpawnImpactRing(_teamCenter750.x, _teamCenter750.y, col, 2.25f);
                fx.Burst(_teamCenter750.x, _teamCenter750.y, col, 18, 280f, 14f, 0.56f, -210f, true);
            }
        }

        public void PlayTeamHasteBurst(BattleFxController fx)
        {
            if (fx == null || _petRigs == null) return;
            for (int i = 0; i < _petRigs.Count; i++)
            {
                if (_petRigs[i] == null) continue;
                var p = _petRigs[i].CenterWorld750;
                fx.SpawnImpactRing(p.x, p.y, UiTheme.Hex(0xFFD858), 1.25f);
                fx.Burst(p.x, p.y, UiTheme.Hex(0xFFE884), 8, 200f, 11f, 0.42f, -180f, true);
            }
        }

        public void PlayTeamCleanseBurst(BattleFxController fx)
        {
            if (fx == null) return;
            fx.SpawnImpactRing(_teamCenter750.x, _teamCenter750.y, UiTheme.Hex(0xE8FFF6), 2.35f);
            fx.Burst(_teamCenter750.x, _teamCenter750.y, UiTheme.Hex(0xB4FFE4), 20, 290f, 14f, 0.56f, -200f, true);
        }

        // ════════════ 每帧流畅驱动（零 GC） ════════════

        public void Update(float dt)
        {
            _time += dt;
            UpdateTeamShield(dt);
            UpdateTeamBuffsAndDebuffs();
            UpdateEnemyVolumetricStatuses(dt);
        }

        private void UpdateTeamShield(float dt)
        {
            if (!_teamShieldActive) return;

            if (_teamShieldCastT >= 0f)
            {
                _teamShieldCastT += dt;
                float u = Mathf.Clamp01(_teamShieldCastT / 0.26f);
                _teamShieldScale = Mathf.LerpUnclamped(0.55f, 1f, BattleEasings.OutBack(u));
                ApplyShieldScale(_teamShieldScale);
                if (u >= 1f) _teamShieldCastT = -1f;
            }
            else
            {
                float breath = 1f + Mathf.Sin(_time * 2.2f) * 0.008f;
                ApplyShieldScale(breath);
            }

            if (_teamShieldGroundRt != null)
            {
                float sealPulse = 1f + Mathf.Sin(_time * 3.0f) * 0.025f;
                _teamShieldGroundRt.localScale = new Vector3(_teamShieldScale * sealPulse, _teamShieldScale * sealPulse, 1f);
            }

            if (_teamShieldHitT >= 0f)
            {
                _teamShieldHitT += dt;
                float u = Mathf.Clamp01(_teamShieldHitT / 0.44f);
                if (_teamShieldFrontMat != null)
                {
                    _teamShieldFrontMat.SetFloat(PropHitFlash, 1f - u * u);
                    _teamShieldFrontMat.SetFloat(PropRippleRadius, Mathf.Lerp(0.06f, 2.25f, BattleEasings.OutQuad(u)));
                }
                if (u >= 1f)
                {
                    _teamShieldHitT = -1f;
                    if (_teamShieldFrontMat != null) _teamShieldFrontMat.SetFloat(PropHitFlash, 0f);
                }
            }

            float activeFlare = 0f;
            if (_teamShieldCastT >= 0f) activeFlare = Mathf.Max(activeFlare, 1f - Mathf.Clamp01(_teamShieldCastT / 0.26f));
            if (_teamShieldHitT >= 0f) activeFlare = Mathf.Max(activeFlare, 1f - Mathf.Clamp01(_teamShieldHitT / 0.44f));
            if (_teamShieldFrontMat != null)
            {
                _teamShieldFrontMat.SetFloat(PropLowFlicker, _teamShieldLowFlicker);
                _teamShieldFrontMat.SetFloat(PropAlphaScale, Mathf.Lerp(0.08f, 0.94f, activeFlare));
            }
            if (_teamShieldBackMat != null)
            {
                _teamShieldBackMat.SetFloat(PropLowFlicker, _teamShieldLowFlicker);
                _teamShieldBackMat.SetFloat(PropAlphaScale, Mathf.Lerp(0.04f, 0.50f, activeFlare));
            }

            // L3 3 枚玄冰灵晶沿右侧迎敌弧面光壁优雅上下巡游（永不横穿遮挡 5 宠面孔！）
            float halfSpanY = _teamDomeH750 * 0.34f;
            for (int i = 0; i < _shieldRunes.Count; i++)
            {
                var rt = _shieldRunes[i];
                var img = _shieldRuneImgs[i];
                if (rt == null || img == null) continue;
                float ang = _time * 1.35f + i * (Mathf.PI * 2f / 3f);
                float ny = Mathf.Sin(ang);
                float zDepth = Mathf.Cos(ang);
                // 紧贴超椭圆弧形迎敌壁（中间略向前凸，上下端自然向内收弧）
                float wallCurveX = _sanctuaryRightWallX750 - 10f - Mathf.Pow(Mathf.Abs(ny), 2.4f) * 52f + zDepth * 14f;
                float py = _teamCenter750.y + ny * halfSpanY;

                Transform wantParent = zDepth >= -0.15f ? (Transform)_frontLayerRt : _backLayerRt;
                if (rt.parent != wantParent) rt.SetParent(wantParent, false);

                rt.anchoredPosition = _L.Pos(wallCurveX, py);
                float depth01 = (zDepth + 1f) * 0.5f;
                float sc = Mathf.Lerp(0.72f, 1.12f, depth01);
                rt.localScale = Vector3.one * sc;
                rt.localEulerAngles = new Vector3(0f, 0f, ny * -14f);
                float shade = Mathf.Lerp(0.72f, 1.0f, depth01);
                img.color = new Color(shade, shade, 1f, Mathf.Lerp(0.68f, 0.96f, depth01));
            }
        }

        private void ApplyShieldScale(float s)
        {
            if (_teamShieldFrontRt != null) _teamShieldFrontRt.localScale = new Vector3(s, 1f, 1f);
            if (_teamShieldBackRt != null) _teamShieldBackRt.localScale = new Vector3(s, 1f, 1f);
            if (_teamShieldGroundRt != null) _teamShieldGroundRt.localScale = Vector3.one * s;
        }

        private void UpdateTeamBuffsAndDebuffs()
        {
            if (_teamAtkGroupRt != null && _teamAtkGroupRt.gameObject.activeSelf)
            {
                UpdateMoteList(_teamAtkMotes, _teamCenter750);
                if (_teamAtkFloorGlowImg != null)
                {
                    float a = 0.20f + 0.12f * Mathf.Sin(_time * 4.2f);
                    _teamAtkFloorGlowImg.color = new Color(1f, 0.72f, 0.22f, a);
                }
            }
            if (_teamElemGroupRt != null && _teamElemGroupRt.gameObject.activeSelf)
            {
                UpdateMoteList(_teamElemMotes, _teamCenter750);
            }
            if (_teamCritGroupRt != null && _teamCritGroupRt.gameObject.activeSelf)
            {
                for (int i = 0; i < _teamCritFlares.Count; i++)
                {
                    var rt = _teamCritFlares[i];
                    if (rt == null) continue;
                    Vector2 basePt = _petRigs != null && i < _petRigs.Count && _petRigs[i] != null
                        ? new Vector2(_petRigs[i].BasePos750.x + 28f, _petRigs[i].BasePos750.y - _petRigs[i].DisplayHeight750 * 0.76f)
                        : _teamCenter750 + new Vector2(-40f + i * 48f, -36f + (i % 2) * 32f);
                    float pulse = 0.68f + 0.40f * Mathf.Abs(Mathf.Sin(_time * 4.8f + i * 1.4f));
                    rt.anchoredPosition = _L.Pos(basePt.x, basePt.y + Mathf.Sin(_time * 3.1f + i) * 4f);
                    rt.localScale = Vector3.one * pulse;
                    rt.localEulerAngles = new Vector3(0f, 0f, _time * 42f + i * 35f);
                }
            }
            if (_teamTimeBadgeRt != null && _teamTimeBadgeRt.gameObject.activeSelf)
            {
                float bob = Mathf.Sin(_time * 3.4f) * 4f;
                _teamTimeBadgeRt.anchoredPosition = _L.Pos(_sanctuaryRightWallX750 - 24f, _sanctuaryBotY750 - 34f + bob);
                _teamTimeBadgeRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_time * 2.6f) * 8f);
            }
            if (_teamPoisonGroupRt != null && _teamPoisonGroupRt.gameObject.activeSelf) UpdateMoteList(_teamPoisonMotes, _teamCenter750);
            if (_teamWeakGroupRt != null && _teamWeakGroupRt.gameObject.activeSelf) UpdateMoteList(_teamWeakMotes, _teamCenter750);
            if (_teamSealLockRt != null && _teamSealLockRt.gameObject.activeSelf)
            {
                _teamSealLockRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_time * 5.0f) * 6f);
                _teamSealLockRt.localScale = Vector3.one * (0.96f + 0.08f * Mathf.Sin(_time * 4.0f));
            }
        }

        private void UpdateEnemyVolumetricStatuses(float dt)
        {
            // 1. 灼烧：背后/下身双层手绘流场火环反向缓旋 + 呼吸脉动 + 12 枚火星 & 4 缕炭烟持续上涌
            if (_enemyBurnBackGroupRt != null && _enemyBurnBackGroupRt.gameObject.activeSelf)
            {
                float heatBeat = 1f + 0.06f * Mathf.Sin(_time * 6.8f);
                if (_enemyBurnBackHaloImg != null)
                {
                    _enemyBurnBackHaloImg.color = new Color(1f, 0.36f, 0.08f, 0.38f + 0.14f * Mathf.Sin(_time * 5.6f));
                }
                if (_enemyBurnBackVortexRt != null)
                {
                    _enemyBurnBackVortexRt.localEulerAngles = new Vector3(0f, 0f, _time * 24f);
                    _enemyBurnBackVortexRt.localScale = Vector3.one * heatBeat;
                }
            }
            if (_enemyBurnFrontGroupRt != null && _enemyBurnFrontGroupRt.gameObject.activeSelf)
            {
                if (_enemyBurnFrontVortexRt != null)
                {
                    _enemyBurnFrontVortexRt.localEulerAngles = new Vector3(0f, 0f, -_time * 32f);
                    float fBeat = 1f + 0.05f * Mathf.Sin(_time * 8.2f + 1.1f);
                    _enemyBurnFrontVortexRt.localScale = Vector3.one * fBeat;
                }
                UpdateMoteList(_enemyBurnEmbers, _enemyCenter750);
            }

            // 2. 破防：脚底猩红碎甲阵脉动呼吸 + 6 枚碎甲赤红光屑持续剥落下坠
            if (_enemyDefBreakGroundRt != null && _enemyDefBreakGroundRt.gameObject.activeSelf && _enemyDefBreakGroundImg != null)
            {
                float p = 0.72f + 0.24f * Mathf.Abs(Mathf.Sin(_time * 4.2f));
                _enemyDefBreakGroundImg.color = new Color(1f, 0.24f, 0.16f, p);
                _enemyDefBreakGroundRt.localScale = Vector3.one * (0.98f + 0.03f * Mathf.Sin(_time * 3.8f));
            }
            if (_enemyDefBreakFrontRt != null && _enemyDefBreakFrontRt.gameObject.activeSelf)
            {
                UpdateMoteList(_enemyDefBreakShards, _enemyCenter750);
            }

            // 3. 眩晕：优雅 3D 鎏金星光晕环 + 3 枚四角星芒景深绕头公转
            if (_enemyStunRootRt != null && _enemyStunRootRt.gameObject.activeSelf)
            {
                if (_enemyStunRingRt != null)
                {
                    _enemyStunRingRt.localEulerAngles = new Vector3(0f, 0f, Mathf.Sin(_time * 2.6f) * 5f);
                }
                for (int i = 0; i < _enemyStunStars.Count; i++)
                {
                    float ang = _time * 3.4f + i * (Mathf.PI * 2f / 3f);
                    float depth = 0.5f + 0.5f * Mathf.Sin(ang); // 0=后半轨，1=前半轨
                    _enemyStunStars[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * _L.Px(68f), Mathf.Sin(ang) * _L.Px(16f));
                    float sc = Mathf.Lerp(0.56f, 1.16f, depth);
                    _enemyStunStars[i].localScale = Vector3.one * sc;
                    _enemyStunStars[i].localEulerAngles = new Vector3(0f, 0f, _time * 95f + i * 40f);
                    if (i < _enemyStunStarImgs.Count && _enemyStunStarImgs[i] != null)
                    {
                        _enemyStunStarImgs[i].color = new Color(1f, 0.94f, 0.58f, Mathf.Lerp(0.58f, 1.0f, depth));
                    }
                }
            }

            // 4. 狂暴 / 蓄力：脚底赤红怒焰呼吸 + 6 枚赤红过载斗气火星升腾
            if (_enemyRageFloorGlowImg != null && _enemyRageFloorGlowImg.gameObject.activeSelf)
            {
                _enemyRageFloorGlowImg.color = new Color(1f, 0.20f, 0.14f, 0.30f + 0.22f * Mathf.Abs(Mathf.Sin(_time * 5.8f)));
            }
            if (_enemyRageFrontRt != null && _enemyRageFrontRt.gameObject.activeSelf)
            {
                UpdateMoteList(_enemyRageEmbers, _enemyCenter750);
            }

            // 5. 威吓推迟瞬态震慑环扩散
            if (_enemyShockLeft > 0f && _enemyShockRingRt != null && _enemyShockRingImg != null)
            {
                _enemyShockLeft -= dt;
                float u = 1f - Mathf.Clamp01(_enemyShockLeft / 0.65f);
                float sc = Mathf.Lerp(0.55f, 2.35f, BattleEasings.OutQuad(u));
                _enemyShockRingRt.localScale = Vector3.one * sc;
                _enemyShockRingImg.color = new Color(0.55f, 0.92f, 1f, (1f - u) * 0.85f);
                if (_enemyShockLeft <= 0f) _enemyShockRingRt.gameObject.SetActive(false);
            }
        }

        private void UpdateMoteList(List<OpticalMote> motes, Vector2 anchorCenter750)
        {
            for (int i = 0; i < motes.Count; i++)
            {
                var m = motes[i];
                if (m.Rt == null || m.Img == null) continue;
                float u = (_time * m.Speed + m.Phase) % 1f;
                float dir = m.Downward ? 1f : -1f;
                float x = anchorCenter750.x + m.Offset750.x + Mathf.Sin(_time * 3.1f + m.Phase * 6.28f) * m.SwayX750;
                float y = anchorCenter750.y + m.Offset750.y + dir * u * m.DriftY750;
                _L.SetCenter(m.Rt, x, y, m.Width750, m.Height750);

                float alphaEnv = u < 0.18f ? (u / 0.18f) : (u > 0.66f ? 1f - (u - 0.66f) / 0.34f : 1f);
                var c = m.BaseColor;
                c.a = Mathf.Clamp01(alphaEnv) * m.MaxAlpha;
                m.Img.color = c;

                float sc = Mathf.Lerp(0.70f, 1.14f, Mathf.Sin(u * Mathf.PI));
                m.Rt.localScale = Vector3.one * sc;
                if (m.Spin) m.Rt.localEulerAngles = new Vector3(0f, 0f, _time * 120f + m.Phase * 180f);
            }
        }
    }
}
