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
    /// 1:1 复刻 src/scenes/battle/BattleHud.ts + BattleStatusIcons.ts + EnemyStunHalo.ts：
    /// - 全屏背景底部奶油柔化（无黑底栏）
    /// - 顶栏自动宽关卡匾 + 下挂三星回合胶囊（绿/琥珀/锈红三档 + 脉冲）
    /// - 大体量敌人立绘（420~480/750w）+ 白色受击闪白 Shader + 轻微呼吸 + 侧挂克制/抵抗真实珠标胶囊 + 右侧圆形倒计时徽章
    /// - 敌人名匾叠在立绘下沿 + 敌人血条（12.8% 内缩 + 延迟损血白条 + Boss 阶段线）
    /// - 英雄血条与宠物栏连体（14.5% 内缩 + 延迟损血白条 + 右端盾标）
    /// - 持续状态方标/深底胶囊 + 硬闸门常驻提示条 + 眩晕头顶旋转星环
    /// - 转珠倒计时条（叠在棋盘框顶边，仅拖珠时亮起，左暖橙右亮黄 + 顶部高光 + 时钟）
    /// </summary>
    public sealed class BattleHudView
    {
        private readonly BattleController _ctrl;
        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;
        private readonly bool _showStarTurnHud;

        // Stage header & 3-star turn pill
        private RectTransform _stageBannerRt;
        private Image _stageBannerImg;
        private Text _stageTitleText;
        private RectTransform _starTurnChipRt;
        private Image _starTurnPillImg;
        private RectTransform _starTurnStarsRt;
        private Text _starTurnPrefix;
        private Text _starTurnValue;
        private int _lastStarTurnFilled = -1;
        private int _lastStarTurnNumber;
        private int _lastStarTurnPaceRank = -1;

        // Enemy name plaque (built on top layer with stage header)
        private RectTransform _enemyNameBgRt;
        private Image _enemyNameBgImg;
        private Text _enemyNameText;

        // Enemy area
        private RectTransform _enemyContainerRt;
        private RectTransform _enemyShadowRt;
        private Image _enemySpriteImg;
        private RectTransform _enemySpriteRt;
        private Material _enemyFlashMat;
        private RectTransform _enemyElementRowRt;
        private RectTransform _enemyTacticalStripRt;
        private bool _suppressTacticalStrip;
        private Image _enemyTacticalMistImg;
        private Text _enemyWeakLbl;
        private Image _enemyWeakOrbImg;
        private Text _enemyWeakArrow;
        private Text _enemyResistLbl;
        private Image _enemyResistOrbImg;
        private Text _enemyResistArrow;
        private Text _enemyTacticalSep;
        private RectTransform _enemyCdBadgeRt;
        private Text _enemyCdText;
        private RectTransform _enemyHitZoneRt;
        public Action OnEnemyTargetChanged;

        // Enemy HP bar (with white lag bar + emerald heal band/wave + top sheen + phase ticks)
        private RectTransform _enemyHpTrackRt;
        private RectTransform _enemyHpWhiteRt;
        private RectTransform _enemyHpHealBandRt;
        private RectTransform _enemyHpMainRt;
        private Image _enemyHpMainImg;
        private RectTransform _enemyHpHealWaveRt;
        private Image _enemyHpHealWaveImg;
        private RectTransform _enemyHpSheenRt;
        private RectTransform _enemyPhaseTickRoot;
        private Text _enemyHpText;
        private float _enemyHpInnerW;
        private float _enemyHpBarLeft750;
        private float _enemyHpBarWidth750;
        private float _enemyHealWaveT = -1f;

        // Hero HP bar (with white lag bar + emerald heal preview/wave + cyan shield bar + heal-block badge)
        private RectTransform _heroHpTrackRt;
        private RectTransform _heroHpWhiteRt;
        private RectTransform _heroHpHealBandRt;
        private RectTransform _heroHpMainRt;
        private Image _heroHpMainImg;
        private RectTransform _heroHpShieldBandRt;
        private RectTransform _heroHpHealWaveRt;
        private Image _heroHpHealWaveImg;
        private Image _heroHpGlowImg;
        private RectTransform _heroHpSheenRt;
        private Text _heroHpText;
        private float _heroHpInnerW;
        private float _heroHpBarLeft750;
        private float _heroHpBarWidth750;
        private float _heroHealWaveT = -1f;
        private RectTransform _shieldBadgeRt;
        private Text _shieldText;
        private RectTransform _heroHealBlockRt;

        // Status icons & gate bar & stun halo
        private RectTransform _enemyStatusRowRt;
        private RectTransform _teamStatusRowRt;
        private RectTransform _gateBarWrapRt;
        private Text _gateBarText;
        private RectTransform _routeBannerRt;
        private Text _routeBannerText;
        private RectTransform _stunHaloRt;
        public bool IsGateBarVisible => _gateBarWrapRt != null && _gateBarWrapRt.gameObject.activeSelf;
        private readonly List<RectTransform> _stunStars = new List<RectTransform>();
        private readonly Dictionary<string, RectTransform> _statusIconMap = new Dictionary<string, RectTransform>();
        private List<GateUnmet> _shortfall = new List<GateUnmet>();

        // Drag timer bar & Dead-Center Unified PAD Combo × Multiplier Showcase (3D Sculpted Bitmap Combo + Giant Rolling Multiplier, Zero Heavy Frames)
        private RectTransform _dragBarRootRt;
        private UiEnergyBar _dragEnergyBar;
        private RectTransform _dragClockRt;
        private RectTransform _livePreviewRt;
        private CanvasGroup _livePreviewCg;
        private Image _liveSoftMistImg;
        private Image _livePreviewGlowImg;
        private Image _livePadRaysImg;
        private RectTransform _livePadRaysRt;
        private Image _liveShockRingImg;
        private RectTransform _liveShockRingRt;
        private RectTransform _liveComboBitmapRowRt;
        private RectTransform _liveMultBitmapRowRt;
        private Image _liveComboMilestoneImg;
        private RectTransform _liveComboMilestoneRt;
        private bool _padComboVisualsBuilt;
        private int _lastBitmapCombo = -1;
        private string _lastBitmapMultKey;
        private float _comboRowTiltT;
        private float _comboRowTiltDir = 1f;
        private Image _liveHairlineImg;
        private Text _livePreviewText;
        private Text _livePreviewSubText;
        private Text _liveBreakdownText;
        private RectTransform _liveBreakdownRt;
        private float _masterMultPunchT;
        private float _masterMultPeakScale = 1.18f;
        private float _masterMultShockT;
        private Color _masterMultShockCol = new Color(1f, 0.85f, 0.35f, 1f);
        private float _masterMultFadeT;
        private float _masterMultFadeDur;
        private float _masterMultBaseAlpha = 1f;
        private double _displayedMultVal;
        private double _targetMultVal;

        // HP animation state (shown fast, white delayed)
        private EnemyUnit _trackedEnemyUnit;
        private bool _enemyHealBandAllowed;
        private float _enemyShown = 1f;
        private float _enemyWhite = 1f;
        private float _enemyTarget = 1f;
        private float _enemyWhiteDelayLeft;
        private float _lastEnemyBarShown = -1f;
        private float _lastEnemyBarWhite = -1f;
        private float _lastEnemyBarTarget = -1f;

        private float _heroShown = 1f;
        private float _heroWhite = 1f;
        private float _heroTarget = 1f;
        private float _heroWhiteDelayLeft;
        private float _lastHeroBarShown = -1f;
        private float _lastHeroBarWhite = -1f;
        private float _lastHeroBarTarget = -1f;

        private float _lastDragBarRatio = -1f;
        private int _lastMultCombo = -1;
        private double _lastMultTotal = -1.0;
        private bool _lastMultLive;
        private string _lastMultBreakdown;
        private int _lastMultChipCount = -1;
        private string _lastMultFirstChipLabel;

        // Idle & flash timers
        private float _idleTime;
        private float _enemyFlashLeft;
        private float _enemyFlashTotal;
        private float _enemyBaseSpriteH = 420f;
        private bool _enemyAnimLock;

        // Enemy Detail modal
        private RectTransform _enemyDetailLayer;

        // Style A 5v1 活态骨骼舞台（挂载后接管右侧怪物立绘/受击/出招/死亡/入场，传统单图静默隐藏防双绘）
        private BattleArenaStageView _arenaStage;

        public void AttachArenaStage(BattleArenaStageView stage)
        {
            _arenaStage = stage;
            if (_arenaStage != null && _enemyContainerRt != null)
            {
                _enemyContainerRt.gameObject.SetActive(false);
            }
        }

        public BattleHudView(BattleController ctrl, BattleLayoutMetrics layout, MonoBehaviour host, bool showStarTurnHud = true)
        {
            _ctrl = ctrl;
            _L = layout;
            _host = host;
            _showStarTurnHud = showStarTurnHud;
        }

        public void Dispose()
        {
            if (_enemyFlashMat != null)
            {
                UnityEngine.Object.Destroy(_enemyFlashMat);
                _enemyFlashMat = null;
            }
        }

        // ════════════ 构建（严格按 BattleScene.ts z 序调用） ════════════

        public void BuildBackgroundWash(Transform parent)
        {
            // 顶部极轻暗青渐隐底托，保证对称顶栏与居中血条在任意高亮仙景上清晰锐利
            var topScrim = UiKit.CreateImage("TopHeaderScrim", parent, Color.white);
            topScrim.sprite = BattleMaterials.VerticalFadeSprite(UiTheme.Hex(0x0B161C), 0.58f, 0f);
            _L.SetBox((RectTransform)topScrim.transform, 0f, 0f, BattleLayoutMetrics.LogicW, _L.SpriteZoneTop + 18f);

            // Style A 深青玉暗金操控台底座（满屏宽 750px 承载血条/灵宠栏/6x5棋盘，与上方近景演武舞台清晰分界）
            float deckTop = _L.ArenaBottom;
            var deckBg = UiKit.CreateImage("ControlDeckBg", parent, UiTheme.Hex(0x101D26, 0.99f));
            _L.SetBox((RectTransform)deckBg.transform, 0f, deckTop, BattleLayoutMetrics.LogicW, Mathf.Max(60f, _L.LogicH - deckTop));

            var deckGrad = UiKit.CreateImage("ControlDeckGrad", parent, Color.white);
            deckGrad.sprite = BattleMaterials.VerticalFadeSprite(UiTheme.Hex(0x091117), 0f, 0.65f);
            _L.SetBox((RectTransform)deckGrad.transform, 0f, deckTop, BattleLayoutMetrics.LogicW, Mathf.Max(60f, _L.LogicH - deckTop));

            // 战区底沿鎏金分隔饰线
            var trim = UiKit.CreateImage("ArenaGoldTrim", parent, UiTheme.Hex(0xE2BF74, 0.95f));
            _L.SetBox((RectTransform)trim.transform, 0f, deckTop, BattleLayoutMetrics.LogicW, 3.5f);
        }

        public void BuildEnemyArea(Transform parent, Action onTapEnemyDetail)
        {
            // 1. 大体量敌人立绘容器 + 脚底柔化接地投影（让怪物自然立在战场中不飘浮、不被名匾血条遮挡）
            _enemyContainerRt = UiKit.CreateRect("EnemyContainer", parent);
            _L.SetCenter(_enemyContainerRt, _L.EnemyCenterX, _L.EnemyCenterY, 10f, 10f);

            var shadowImg = UiKit.CreateImage("EnemyShadow", _enemyContainerRt, new Color(1f, 1f, 1f, 0.50f));
            shadowImg.sprite = UiSprites.GroundShadowOval();
            _enemyShadowRt = (RectTransform)shadowImg.transform;
            UiKit.AnchorCenter(_enemyShadowRt, 0f, -_L.Px(88f), _L.Px(220f), _L.Px(34f));

            _enemySpriteImg = UiKit.CreateImage("EnemySprite", _enemyContainerRt, Color.white);
            _enemySpriteImg.preserveAspect = true;
            _enemyFlashMat = BattleMaterials.CreateFlashMaterialInstance();
            if (_enemyFlashMat != null) _enemySpriteImg.material = _enemyFlashMat;
            _enemySpriteRt = (RectTransform)_enemySpriteImg.transform;
            UiKit.AnchorCenter(_enemySpriteRt, 0f, 0f, _L.Px(260f), _L.Px(260f));

            // 2. 顶部居中对称敌方血条（100% 纯净显示敌属性珠 + 敌名 + 血量，右侧零倒计时遮挡！）
            float ebw = _L.EnemyHpBarWidthVal;
            float ebh = _L.EnemyHpBarHeightVal;
            float barX = _L.EnemyHpCenterX - ebw * 0.5f;
            _enemyHpBarLeft750 = barX;
            _enemyHpBarWidth750 = ebw;
            BuildHpBar(
                parent, "EnemyHp", barX, _L.EnemyHpBarY, ebw, ebh, isEnemy: true,
                out _enemyHpTrackRt, out _enemyHpWhiteRt, out _enemyHpHealBandRt, out _enemyHpMainRt, out _enemyHpMainImg,
                out _enemyHpHealWaveRt, out _enemyHpHealWaveImg, out _, out _,
                out _enemyHpSheenRt, out _enemyPhaseTickRoot, out _enemyHpText, out _enemyHpInnerW);

            // 3. 敌方血条左端内嵌一枚洁净敌属性珠
            _enemyElementRowRt = UiKit.CreateRect("EnemyElementRow", parent);
            _L.SetCenter(_enemyElementRowRt, _enemyHpBarLeft750 + 24f, _L.EnemyHpBarY + ebh * 0.5f, 30f, 30f);

            // 4. PAD 风格血条下方右侧「无框敌情微行」：将 弱点珠↑ / 抵抗珠↓ 与 攻击倒计时 彻底移出血条本体，
            //    采用极轻羽化暗雾 + 无框纯字与真实属性珠，零黑框厚重感、零血条冲突、点击直达怪物详情！
            _enemyTacticalStripRt = UiKit.CreateRect("EnemyTacticalStrip", parent);
            _enemyTacticalStripRt.anchorMin = new Vector2(0f, 1f);
            _enemyTacticalStripRt.anchorMax = new Vector2(0f, 1f);
            _enemyTacticalStripRt.pivot = new Vector2(1f, 0.5f);
            _enemyTacticalStripRt.anchoredPosition = _L.Pos(Mathf.Min(BattleLayoutMetrics.LogicW - 22f, _enemyHpBarLeft750 + _enemyHpBarWidth750 + 26f), _L.SpriteZoneTop + 18f);
            _enemyTacticalStripRt.sizeDelta = new Vector2(_L.Px(250f), _L.Px(32f));

            _enemyTacticalMistImg = UiKit.CreateImage("TacticalMist", _enemyTacticalStripRt, UiTheme.Hex(0x07141C, 0.42f), raycast: false);
            _enemyTacticalMistImg.sprite = UiSprites.SoftGoldHalo();
            UiKit.Stretch((RectTransform)_enemyTacticalMistImg.transform, -_L.Px(14f), -_L.Px(4f), -_L.Px(10f), -_L.Px(4f));

            _enemyWeakLbl = UiKit.CreateText("WeakLbl", _enemyTacticalStripRt, "弱", _L.FontPx(21f),
                UiTheme.Hex(0xFFF0A8), TextAnchor.MiddleCenter, bold: true);
            _enemyWeakLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyWeakLbl, UiTheme.Hex(0x0A1218), 2.0f);

            _enemyWeakOrbImg = UiKit.CreateImage("WeakOrb", _enemyTacticalStripRt, Color.white);
            _enemyWeakOrbImg.preserveAspect = true;

            _enemyWeakArrow = UiKit.CreateText("WeakArrow", _enemyTacticalStripRt, "↑", _L.FontPx(21f),
                UiTheme.Hex(0x78FFA8), TextAnchor.MiddleCenter, bold: true);
            _enemyWeakArrow.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyWeakArrow, UiTheme.Hex(0x071C10), 2.0f);

            _enemyResistLbl = UiKit.CreateText("ResistLbl", _enemyTacticalStripRt, "抗", _L.FontPx(21f),
                UiTheme.Hex(0xCBDCE6), TextAnchor.MiddleCenter, bold: true);
            _enemyResistLbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyResistLbl, UiTheme.Hex(0x0A1218), 2.0f);

            _enemyResistOrbImg = UiKit.CreateImage("ResistOrb", _enemyTacticalStripRt, Color.white);
            _enemyResistOrbImg.preserveAspect = true;

            _enemyResistArrow = UiKit.CreateText("ResistArrow", _enemyTacticalStripRt, "↓", _L.FontPx(21f),
                UiTheme.Hex(0x90B8DC), TextAnchor.MiddleCenter, bold: true);
            _enemyResistArrow.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyResistArrow, UiTheme.Hex(0x0A1218), 2.0f);

            _enemyTacticalSep = UiKit.CreateText("TacticalSep", _enemyTacticalStripRt, "·", _L.FontPx(21f),
                UiTheme.Hex(0xE8CE82), TextAnchor.MiddleCenter, bold: true);
            _enemyTacticalSep.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyTacticalSep, UiTheme.Hex(0x0A1218), 1.8f);

            _enemyCdBadgeRt = UiKit.CreateRect("EnemyCdBadge", _enemyTacticalStripRt);
            _enemyCdText = UiKit.CreateText("CdText", _enemyCdBadgeRt, "", _L.FontPx(21f),
                UiTheme.Hex(0xFFF0B8), TextAnchor.MiddleCenter, bold: true);
            _enemyCdText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)_enemyCdText.transform);
            UiKit.AddOutline(_enemyCdText, UiTheme.Hex(0x160B06), 2.2f);
            UiKit.AddShadow(_enemyCdText, new Color(0f, 0f, 0f, 0.72f), 0f, -1.8f);

            // 5. 透明点怪看详情热区（单怪波次覆右半场；多目标波次自动缩至顶部敌方血条以释放下方每只怪的点击锁敌！）
            var hitImg = UiKit.CreateImage("EnemyHitZone", parent, new Color(0, 0, 0, 0), raycast: true);
            _enemyHitZoneRt = (RectTransform)hitImg.transform;
            SyncEnemyHitZoneBounds();
            var hitBtn = hitImg.gameObject.AddComponent<Button>();
            hitBtn.transition = Selectable.Transition.None;
            hitImg.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.99f;
            hitBtn.onClick.AddListener(() => onTapEnemyDetail?.Invoke());
            if (_arenaStage != null && _enemyContainerRt != null) _enemyContainerRt.gameObject.SetActive(false);
        }

        public void SyncEnemyHitZoneBounds()
        {
            if (_enemyHitZoneRt == null) return;
            if (_ctrl != null && _ctrl.IsMultiEnemyWave)
            {
                // 多目标波次：点击顶部敌方血条查锁敌详情（精准避开下方天机指路钮），场内点击直达各怪切换锁敌！
                _L.SetBox(_enemyHitZoneRt, _enemyHpBarLeft750, _L.EnemyHpBarY - 6f,
                    _enemyHpBarWidth750, _L.EnemyHpBarHeightVal + 12f);
            }
            else
            {
                _L.SetBox(_enemyHitZoneRt, BattleLayoutMetrics.LogicW * 0.58f, _L.SpriteZoneTop,
                    BattleLayoutMetrics.LogicW * 0.42f, Mathf.Max(40f, _L.SpriteZoneBottom - _L.SpriteZoneTop));
            }
        }

        /// <summary>多目标波次切换锁定目标后，立即同步顶部血条/名匾/弱点抵抗/倒计时与热区范围。</summary>
        public void RefreshEnemyTargetSwitch()
        {
            _trackedEnemyUnit = _ctrl?.Enemy;
            _enemyHealBandAllowed = false;
            SyncEnemyHitZoneBounds();
            RefreshEnemyNamePlaque();
            if (_ctrl?.Enemy?.Def != null) RefreshEnemyElementTags(_ctrl.Enemy.Def.Element);
            RefreshEnemyCd();
            RefreshEnemyHp(snap: true);
            RefreshStatusIcons();
        }

        public void BuildHeroBar(Transform parent)
        {
            float bw = _L.HeroHpBarWidthVal;
            float bh = _L.HeroHpBarHeightVal;
            float barX = (BattleLayoutMetrics.LogicW - bw) * 0.5f;
            _heroHpBarLeft750 = barX;
            _heroHpBarWidth750 = bw;

            BuildHpBar(
                parent, "HeroHp", barX, _L.HeroBarY, bw, bh, isEnemy: false,
                out _heroHpTrackRt, out _heroHpWhiteRt, out _heroHpHealBandRt, out _heroHpMainRt, out _heroHpMainImg,
                out _heroHpHealWaveRt, out _heroHpHealWaveImg, out _heroHpShieldBandRt, out _heroHpGlowImg,
                out _heroHpSheenRt, out _, out _heroHpText, out _heroHpInnerW);

            // 禁疗醒目碎心标（仅中 healBlock 时在血条左端亮起脉冲，一眼读懂不可回血）
            var hbImg = UiKit.CreateSpriteImage("HeroHealBlockIcon", parent, "images/fx/status/fx_status_heal_block.png", preserveAspect: true);
            _heroHealBlockRt = (RectTransform)hbImg.transform;
            _L.SetCenter(_heroHealBlockRt, barX + 68f, _L.HeroBarY + bh * 0.5f, 38f, 38f);
            _heroHealBlockRt.gameObject.SetActive(false);

            // 盾标：紧凑水平青蓝鎏金胶囊，左放护盾图标、右放单行不折行 +数值，叠于血条右端（零图文重叠、零折行溢出！）
            float insetX = Mathf.Max(36f, bw * 0.145f);
            float fillRight = barX + bw - insetX;
            const float shPillW = 124f;
            const float shPillH = 34f;
            var shPill = UiKit.CreatePill("ShieldBadge", parent, UiTheme.Hex(0x0E3A54, 0.96f), UiTheme.Hex(0x88EEFF, 0.98f), 2.2f);
            _shieldBadgeRt = (RectTransform)shPill.transform;
            _L.SetCenter(_shieldBadgeRt, fillRight - shPillW * 0.5f - 4f, _L.HeroBarY + bh * 0.5f, shPillW, shPillH);
            var shImg = UiKit.CreateSpriteImage("Icon", _shieldBadgeRt,
                "subpackages/pkg-battle/images/ui/battle/battle_shield_badge.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)shImg.transform, _L.Px(8f), _L.Px(4f), _L.Px(26f), _L.Px(26f));
            _shieldText = UiKit.CreateText("Txt", _shieldBadgeRt, "+0", _L.FontPx(21f),
                UiTheme.Hex(0xE8FBFF), TextAnchor.MiddleLeft, bold: true);
            _shieldText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)_shieldText.transform, _L.Px(38f), 0f, _L.Px(6f), 0f);
            UiKit.AddOutline(_shieldText, UiTheme.Hex(0x0A2438), 1.6f);
            _shieldBadgeRt.gameObject.SetActive(false);
        }

        public void BuildStatusAndHalo(Transform parent)
        {
            _enemyStatusRowRt = UiKit.CreateRect("EnemyStatusRow", parent);
            _L.SetCenter(_enemyStatusRowRt, _L.EnemyStatusIconX, _L.EnemyStatusIconY, 224f, 48f);

            var gateCard = UiTooltipKit.CreateSubCard("GateBarPlate", parent, TooltipTheme.Obsidian, leftAccentColor: UiTheme.Hex(0xFF8C5A));
            _gateBarWrapRt = (RectTransform)gateCard.transform;
            _L.SetBox(_gateBarWrapRt, 36f, _L.EnemyStatusIconY + 26f, BattleLayoutMetrics.LogicW - 72f, 52f);
            _gateBarText = UiKit.CreateText("GateBar", _gateBarWrapRt, "", _L.FontPx(21f),
                UiTheme.Hex(0xFFE9B0), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)_gateBarText.transform, _L.Px(18f), _L.Px(4f), _L.Px(14f), _L.Px(4f));
            UiKit.AddOutline(_gateBarText, UiTheme.Hex(0x160C06), 1.6f);
            _gateBarWrapRt.gameObject.SetActive(false);

            // 居中短幅，给右下多目标敌人的血量、攻击倒计时留出空间。
            var routePill = UiKit.CreatePill("RouteGuideBanner", parent,
                UiTheme.Hex(0x092428, 0.94f), UiTheme.Hex(0xB2D3C1, 0.52f), 1.5f);
            _routeBannerRt = (RectTransform)routePill.transform;
            _L.SetCenter(_routeBannerRt, BattleLayoutMetrics.LogicW * 0.5f, _L.ArenaBottom - 30f, 424f, 46f);
            _routeBannerText = UiKit.CreateText("RouteTxt", _routeBannerRt, "", _L.FontPx(21f),
                UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)_routeBannerText.transform, _L.Px(16f), _L.Px(2f), _L.Px(16f), _L.Px(2f));
            UiKit.AddOutline(_routeBannerText, UiTheme.Hex(0x061518), 1.8f);
            _routeBannerRt.gameObject.SetActive(false);

            _teamStatusRowRt = UiKit.CreateRect("TeamStatusRow", parent);
            _L.SetBox(_teamStatusRowRt, BattleLayoutMetrics.BoardMarginX + 8f, _L.TeamStatusIconY - 15f,
                BattleLayoutMetrics.LogicW - 60f, 34f);

            // 眩晕旋转星环
            _stunHaloRt = UiKit.CreateRect("EnemyStunHalo", parent);
            _L.SetCenter(_stunHaloRt, _L.EnemyCenterX, _L.EnemyCenterY - 120f, 160f, 44f);
            _stunStars.Clear();
            var starSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_pet_star.png");
            for (int i = 0; i < 3; i++)
            {
                var st = UiKit.CreateImage($"StunStar_{i}", _stunHaloRt, UiTheme.Hex(0xFFE066));
                st.sprite = starSp != null ? starSp : UiSprites.Circle(UiTheme.Hex(0xFFE066), Color.white, 1f, 32);
                st.preserveAspect = true;
                var srt = UiKit.AnchorCenter((RectTransform)st.transform, 0f, 0f, _L.Px(26f), _L.Px(26f));
                _stunStars.Add(srt);
            }
            _stunHaloRt.gameObject.SetActive(false);
        }

        /// <summary>将血条数字和盾标抬到宠物槽层（含就绪箭头）之上，保证数字永远清晰。</summary>
        public void RaiseHpReadouts(Transform parent)
        {
            if (_enemyHpText != null) { _enemyHpText.transform.SetParent(parent, true); _enemyHpText.transform.SetAsLastSibling(); }
            if (_enemyElementRowRt != null) { _enemyElementRowRt.transform.SetParent(parent, true); _enemyElementRowRt.transform.SetAsLastSibling(); }
            if (_enemyTacticalStripRt != null) { _enemyTacticalStripRt.transform.SetParent(parent, true); _enemyTacticalStripRt.transform.SetAsLastSibling(); }
            if (_heroHpText != null) { _heroHpText.transform.SetParent(parent, true); _heroHpText.transform.SetAsLastSibling(); }
            if (_shieldBadgeRt != null) { _shieldBadgeRt.transform.SetParent(parent, true); _shieldBadgeRt.transform.SetAsLastSibling(); }
            if (_heroHealBlockRt != null) { _heroHealBlockRt.transform.SetParent(parent, true); _heroHealBlockRt.transform.SetAsLastSibling(); }
        }

        public void BuildDragBar(Transform parent)
        {
            float pad = BattleLayoutMetrics.BoardFramePad;
            float barH = Mathf.Max(22f, BattleLayoutMetrics.DragBarHeight + 6f);
            float inset = BattleLayoutMetrics.DragBarInset;
            float barW = _L.BoardW - inset * 2f;
            float barX = _L.BoardX + inset;
            float barY = _L.BoardY - pad + Mathf.Round((pad - barH) * 0.5f);

            _dragBarRootRt = UiKit.CreateRect("DragBarRoot", parent);
            _L.SetBox(_dragBarRootRt, barX, barY, barW, barH);
            BattleSubCanvas.Attach(_dragBarRootRt, interactive: false);

            // 顶级 AAA 4× 雕金转珠倒计时灵能条（液态晶玉渐变 + 斜向流动圣光 + 燃烧火星尖端）
            _dragEnergyBar = UiEnergyBar.Create(
                "DragEnergyBar",
                _dragBarRootRt,
                _L.Px(barW),
                _L.Px(barH),
                UiTheme.Hex(0xF5BE4F),
                initialRatio: 1f,
                dragStyle: true,
                segmentCount: 0,
                showSheen: true,
                showTipSpark: true);
            UiKit.Stretch(_dragEnergyBar.RectTransform);

            var clockImg = UiKit.CreateSpriteImage("DragClock", _dragBarRootRt,
                "subpackages/pkg-battle/images/ui/battle/battle_drag_clock.png", preserveAspect: true);
            _dragClockRt = (RectTransform)clockImg.transform;
            _dragClockRt.anchorMin = new Vector2(0f, 0.5f);
            _dragClockRt.anchorMax = new Vector2(0f, 0.5f);
            _dragClockRt.pivot = new Vector2(0.5f, 0.5f);
            _dragClockRt.anchoredPosition = new Vector2(_L.Px(4f), 0f);
            float csz = _L.Px(Mathf.Max(36f, BattleLayoutMetrics.DragClockSize + 4f));
            _dragClockRt.sizeDelta = new Vector2(csz, csz);

            _dragBarRootRt.gameObject.SetActive(false);

            // 顶级 PAD 智龙迷城级「屏幕正中心统一连击 × 巨型总倍率」爆发台（真·居中 X=375、垂直居中战区中央，零重框、零双连击冲突！）：
            // 上排 3D 立体烘焙位图「N 连击」+ 旋转放射圣光 + 里程碑印章，正中 72px 巨幅雕金滚涨总倍率，出招瞬间丝滑淡隐让出干净舞台！
            float multCenterX = MasterMultCenterX750;
            float multCenterY = MasterMultCenterY750;
            _livePreviewRt = UiKit.CreateRect("MasterMultGroup", parent);
            _L.SetCenter(_livePreviewRt, multCenterX, multCenterY, 420f, 256f);
            _livePreviewCg = _livePreviewRt.gameObject.AddComponent<CanvasGroup>();
            _livePreviewCg.alpha = 1f;
            BattleSubCanvas.Attach(_livePreviewRt, interactive: false);

            // 1. 极轻羽化暗墨底雾（零硬边、零框线，在任意明亮战场砖面上柔和托起高对比字效）
            _liveSoftMistImg = UiKit.CreateImage("MultSoftMist", _livePreviewRt, UiTheme.Hex(0x07131A, 0.44f));
            _liveSoftMistImg.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)_liveSoftMistImg.transform, 0f, _L.Px(6f), _L.Px(410f), _L.Px(224f));

            // 2. 动态四档神威柔光（Additive，随倍率阶梯焕发淡翠/暖金/炽金/紫金光辉）
            _livePreviewGlowImg = UiKit.CreateImage("MultTierAura", _livePreviewRt, UiTheme.Hex(0xFFD65E, 0.40f));
            _livePreviewGlowImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _livePreviewGlowImg.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)_livePreviewGlowImg.transform, 0f, _L.Px(10f), _L.Px(386f), _L.Px(204f));

            // 2B. 爆倍瞬间扩散光环（仅连击跃迁/核爆拍瞬间一闪而散）
            _liveShockRingImg = UiKit.CreateImage("MultShockRing", _livePreviewRt, new Color(1f, 0.88f, 0.42f, 0f));
            _liveShockRingImg.sprite = BattleMaterials.ThinRingSprite();
            if (BattleMaterials.Additive != null) _liveShockRingImg.material = BattleMaterials.Additive;
            _liveShockRingRt = UiKit.AnchorCenter((RectTransform)_liveShockRingImg.transform, 0f, _L.Px(10f), _L.Px(300f), _L.Px(156f));
            _liveShockRingImg.gameObject.SetActive(false);

            // 3. 顶部连击标（拖珠预览期显示轻盈「预览 N连」，真实消除爆发期自动升级为 3D 立体铁黑棱角位图「N连击」！）
            _livePreviewSubText = UiKit.CreateText("ComboTag", _livePreviewRt, "", _L.FontPx(30f),
                UiTheme.Hex(0xFFF7E2), TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
            _livePreviewSubText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)_livePreviewSubText.transform, 0f, _L.Px(56f), _L.Px(260f), _L.Px(38f));
            UiKit.AddOutline(_livePreviewSubText, UiTheme.Hex(0x0B0E12), 2.6f);
            UiKit.AddShadow(_livePreviewSubText, new Color(0f, 0f, 0f, 0.72f), 0f, -2.4f);

            // 4. 视觉绝对主角：巨幅无框雕金大倍率（拖珠预览用文字，真实消除态升级为同款铁黑棱角位图大整数+紧凑小数位！）
            _livePreviewText = UiKit.CreateText("HeroMult", _livePreviewRt, "", _L.FontPx(72f),
                UiTheme.Hex(0xFFEC72), TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
            _livePreviewText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)_livePreviewText.transform, 0f, -_L.Px(14f), _L.Px(350f), _L.Px(88f));
            UiKit.AddOutline(_livePreviewText, UiTheme.Hex(0x180902), 4.4f);
            UiKit.AddShadow(_livePreviewText, new Color(0f, 0f, 0f, 0.86f), 0f, -4.0f);

            // 5. 极细流金分隔微光丝（无重框，仅 2px 渐隐金线轻托单行关键来源）
            _liveHairlineImg = UiKit.CreateImage("MultHairline", _livePreviewRt, UiTheme.Hex(0xFFE484, 0.56f));
            _liveHairlineImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _liveHairlineImg.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)_liveHairlineImg.transform, 0f, -_L.Px(64f), _L.Px(220f), _L.Px(4f));

            // 6. 极简单行核心来源（最多 2 个短标签，严控字数告别杂乱公式墙！）
            _liveBreakdownText = UiKit.CreateText("MultBreakdownTxt", _livePreviewRt, "", _L.FontPx(22f),
                UiTheme.Hex(0xFFF6E0), TextAnchor.MiddleCenter, bold: true);
            _liveBreakdownText.supportRichText = true;
            _liveBreakdownText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _liveBreakdownText.verticalOverflow = VerticalWrapMode.Overflow;
            _liveBreakdownRt = UiKit.AnchorCenter((RectTransform)_liveBreakdownText.transform, 0f, -_L.Px(80f), _L.Px(280f), _L.Px(32f));
            UiKit.AddOutline(_liveBreakdownText, UiTheme.Hex(0x091118), 2.2f);
            UiKit.AddShadow(_liveBreakdownText, new Color(0f, 0f, 0f, 0.72f), 0f, -1.8f);

            _livePreviewRt.gameObject.SetActive(false);
        }

        public void BuildStageHeader(Transform parent)
        {
            // 1. 顶部居中一体化青玉鎏金顶栏（单行整合关卡名+波次+三星回合，端正对称！）
            _stageBannerImg = UiKit.CreatePill("StageBanner", parent,
                UiTheme.Hex(0x14262E, 0.88f), UiTheme.Hex(0xDFBC74, 0.94f), 2.2f);
            _stageBannerRt = (RectTransform)_stageBannerImg.transform;
            _L.SetCenter(_stageBannerRt, BattleLayoutMetrics.LogicW * 0.5f, _L.HeaderY, BattleLayoutMetrics.StageBannerW, BattleLayoutMetrics.StageBannerH);

            _stageTitleText = UiKit.CreateText("StageTitle", parent, "", _L.FontPx(23.3f),
                UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleLeft, useTitleFont: false, bold: true);
            _stageTitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_stageTitleText, UiTheme.Hex(0x0D181E), 1.6f);
            _L.SetCenter((RectTransform)_stageTitleText.transform, BattleLayoutMetrics.LogicW * 0.5f - 82f, _L.HeaderY, 316f, 44f);

            // 2. 三星回合清爽内嵌于顶栏右侧（去除嵌套绿框双层盒，与顶栏浑然一体！）
            _starTurnChipRt = UiKit.CreateRect("StarTurnChip", parent);
            _L.SetCenter(_starTurnChipRt, BattleLayoutMetrics.LogicW * 0.5f + 162f, _L.HeaderY, 168f, 34f);

            _starTurnPillImg = UiKit.CreateImage("PillBg", _starTurnChipRt, new Color(0f, 0f, 0f, 0f));
            _starTurnPillImg.sprite = UiSprites.TransparentSprite;
            UiKit.Stretch((RectTransform)_starTurnPillImg.transform);

            _starTurnStarsRt = UiKit.CreateRect("Stars", _starTurnChipRt);
            _starTurnPrefix = UiKit.CreateText("Prefix", _starTurnChipRt, "", _L.FontPx(21f),
                UiTheme.Hex(0xE8FFF0), TextAnchor.MiddleCenter, bold: true);
            _starTurnPrefix.horizontalOverflow = HorizontalWrapMode.Overflow;

            _starTurnValue = UiKit.CreateText("Value", _starTurnChipRt, "0/5", _L.FontPx(21f),
                UiTheme.Hex(0xF2FFF4), TextAnchor.MiddleCenter, bold: true);
            _starTurnValue.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_starTurnValue, UiTheme.Hex(0x0E2418), 1.4f);

            // 3. 敌人名内嵌在居中加厚血条左端（与居中数字留足呼吸距）
            _enemyNameBgImg = UiKit.CreatePill("EnemyNameBg", parent, new Color(0, 0, 0, 0), Color.clear, 0f);
            _enemyNameBgRt = (RectTransform)_enemyNameBgImg.transform;
            _enemyNameBgRt.gameObject.SetActive(false);

            _enemyNameText = UiKit.CreateText("EnemyNameText", parent, "", _L.FontPx(21.6f),
                UiTheme.Hex(0xFFF1C6), TextAnchor.MiddleLeft, bold: true);
            _enemyNameText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(_enemyNameText, UiTheme.Hex(0x2B100A), 1.9f);
            _L.SetCenter((RectTransform)_enemyNameText.transform, _L.EnemyHpCenterX - _L.EnemyHpBarWidthVal * 0.5f + 132f, _L.EnemyNameY, 212f, BattleLayoutMetrics.EnemyNamePlaqueH);
        }

        public void SetEnemyDetailLayer(RectTransform layer) => _enemyDetailLayer = layer;

        public void SetEnemyHitZoneInteractive(bool interactive)
        {
            if (_enemyHitZoneRt != null) _enemyHitZoneRt.gameObject.SetActive(interactive);
        }

        // ════════════ 血条构造与每帧补间 ════════════

        private void BuildHpBar(
            Transform parent, string name, float x750, float y750, float bw750, float bh750, bool isEnemy,
            out RectTransform trackRt, out RectTransform whiteRt, out RectTransform healBandRt, out RectTransform mainRt,
            out Image mainImg, out RectTransform healWaveRt, out Image healWaveImg, out RectTransform shieldBandRt,
            out Image glowImg, out RectTransform sheenRt, out RectTransform phaseRoot,
            out Text hpText, out float innerWUnity)
        {
            var wrap = UiKit.CreateRect(name + "Wrap", parent);
            _L.SetBox(wrap, x750, y750, bw750, bh750);

            // 治疗外框柔翠光晕层（仅加血瞬间亮起呼吸，平时透明零开销）
            glowImg = UiKit.CreateRoundedPanel("HealGlow", wrap, new Color(0.32f, 1f, 0.62f, 0f), new Color(0.55f, 1f, 0.78f, 0f), isEnemy ? 16 : 24, 5f);
            var grt = (RectTransform)glowImg.transform;
            UiKit.Stretch(grt, -6f, -6f, -6f, -6f);
            glowImg.gameObject.SetActive(false);

            // 九宫格血条框左右雕花菱钻端头紧贴内槽，内槽加厚饱满（1080p 下内槽高 >= 46px！）
            float insetX750 = Mathf.Min(bw750 * 0.14f, bh750 * (isEnemy ? 0.68f : 0.72f));
            float insetY750 = Mathf.Max(5.5f, bh750 * 0.135f);
            float iw750 = bw750 - insetX750 * 2f;
            float ih750 = bh750 - insetY750 * 2f;
            innerWUnity = _L.Px(iw750);
            float innerHUnity = _L.Px(ih750);

            // 内槽底色（带 RectMask2D 保证任何进度条填充绝不越出装饰框中空区）
            var trackImg = UiKit.CreateRoundedPanel("Track", wrap,
                isEnemy ? UiTheme.Hex(0x6B2E2A, 0.72f) : UiTheme.Hex(0x2F4A2A, 0.72f),
                Color.clear, isEnemy ? 12 : 20, 0f);
            trackRt = (RectTransform)trackImg.transform;
            trackRt.anchorMin = new Vector2(0f, 1f);
            trackRt.anchorMax = new Vector2(0f, 1f);
            trackRt.pivot = new Vector2(0f, 1f);
            trackRt.anchoredPosition = new Vector2(_L.Px(insetX750), -_L.Px(insetY750));
            trackRt.sizeDelta = new Vector2(innerWUnity, innerHUnity);
            trackRt.gameObject.AddComponent<RectMask2D>();

            // 损血延迟白条（#F5E0D3）
            var whiteImg = UiKit.CreateRoundedPanel("WhiteLag", trackRt, UiTheme.Hex(0xF5E0D3), Color.clear, isEnemy ? 10 : 18, 0f);
            whiteRt = (RectTransform)whiteImg.transform;
            whiteRt.anchorMin = new Vector2(0f, 0.5f);
            whiteRt.anchorMax = new Vector2(0f, 0.5f);
            whiteRt.pivot = new Vector2(0f, 0.5f);
            whiteRt.anchoredPosition = Vector2.zero;
            whiteRt.sizeDelta = new Vector2(innerWUnity, innerHUnity);

            // 治疗亮翠涌升预告带（血量上升瞬间先跳至新目标位，让玩家肉眼清晰看见绿色增量推高主血条！）
            var healBandImg = UiKit.CreateRoundedPanel("HealSurgeBand", trackRt, UiTheme.Hex(0x88FFBA), Color.clear, isEnemy ? 10 : 18, 0f);
            healBandRt = (RectTransform)healBandImg.transform;
            healBandRt.anchorMin = new Vector2(0f, 0.5f);
            healBandRt.anchorMax = new Vector2(0f, 0.5f);
            healBandRt.pivot = new Vector2(0f, 0.5f);
            healBandRt.anchoredPosition = Vector2.zero;
            healBandRt.sizeDelta = new Vector2(0f, innerHUnity);
            healBandRt.gameObject.SetActive(false);

            // 主血量填充条（4× 液态晶玉纵深质感 + 曲面釉面玻璃高光，兼顾高对比数字可读性）
            Color mainCol = isEnemy ? UiTheme.Hex(0xE24E43) : UiTheme.Hex(0x46BE58);
            mainImg = UiKit.CreateRoundedPanel("MainFill", trackRt, mainCol, Color.clear, isEnemy ? 10 : 18, 0f);
            mainImg.color = mainCol;
            mainImg.sprite = UiSprites.RoundedPanel(Color.white, Color.clear, isEnemy ? 10 : 18, 0f);
            mainImg.type = Image.Type.Sliced;
            UiEnergyBar.UpgradeFillToLiquidCrystal(mainImg, out _);
            mainRt = (RectTransform)mainImg.transform;
            mainRt.anchorMin = new Vector2(0f, 0.5f);
            mainRt.anchorMax = new Vector2(0f, 0.5f);
            mainRt.pivot = new Vector2(0f, 0.5f);
            mainRt.anchoredPosition = Vector2.zero;
            mainRt.sizeDelta = new Vector2(innerWUnity, innerHUnity);

            // 护盾能量覆层条（仅英雄血条有盾时沿右端亮起青蓝琉璃护盾能量段）
            if (!isEnemy)
            {
                var shBandImg = UiKit.CreateRoundedPanel("ShieldOverlayBand", trackRt, UiTheme.Hex(0x56D8FF, 0.86f), UiTheme.Hex(0xD8FAFF, 0.92f), 14, 2f);
                shieldBandRt = (RectTransform)shBandImg.transform;
                shieldBandRt.anchorMin = new Vector2(1f, 0.5f);
                shieldBandRt.anchorMax = new Vector2(1f, 0.5f);
                shieldBandRt.pivot = new Vector2(1f, 0.5f);
                shieldBandRt.anchoredPosition = Vector2.zero;
                shieldBandRt.sizeDelta = new Vector2(0f, innerHUnity);
                shieldBandRt.gameObject.SetActive(false);
            }
            else
            {
                shieldBandRt = null;
            }

            // 治疗流光横扫光带（加血时沿血条自左向右流过一层翡翠白光浪！）
            healWaveImg = UiKit.CreateImage("HealSweepWave", trackRt, new Color(0.84f, 1f, 0.90f, 0.85f));
            healWaveImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) healWaveImg.material = BattleMaterials.Additive;
            healWaveRt = (RectTransform)healWaveImg.transform;
            healWaveRt.anchorMin = new Vector2(0f, 0.5f);
            healWaveRt.anchorMax = new Vector2(0f, 0.5f);
            healWaveRt.pivot = new Vector2(0.5f, 0.5f);
            healWaveRt.sizeDelta = new Vector2(_L.Px(120f), innerHUnity * 1.45f);
            healWaveRt.gameObject.SetActive(false);

            // 顶部高光条（控制透明度防止把数字冲白）
            var sheen = UiKit.CreateImage("TopSheen", trackRt, new Color(1f, 1f, 1f, 0.20f));
            sheen.sprite = UiSprites.Pill(Color.white, Color.clear, 0f);
            sheen.type = Image.Type.Sliced;
            sheenRt = (RectTransform)sheen.transform;
            sheenRt.anchorMin = new Vector2(0f, 1f);
            sheenRt.anchorMax = new Vector2(0f, 1f);
            sheenRt.pivot = new Vector2(0f, 1f);
            sheenRt.anchoredPosition = new Vector2(3f, -2f);
            sheenRt.sizeDelta = new Vector2(Mathf.Max(0f, innerWUnity - 6f), Mathf.Max(4f, innerHUnity * 0.34f));

            // Boss 阶段刻线层
            phaseRoot = isEnemy ? UiKit.CreateRect("PhaseTicks", trackRt) : null;
            if (phaseRoot != null) UiKit.Stretch(phaseRoot);

            // 装饰金框贴图（九宫格切边保护左右雕花端头不拉伸）
            string framePath = isEnemy
                ? "subpackages/pkg-battle/images/ui/battle/battle_hp_frame_enemy.png"
                : "subpackages/pkg-battle/images/ui/battle/battle_hp_frame_hero.png";
            var frameImg = UiKit.CreateSpriteImage("Frame", wrap, framePath, preserveAspect: false, sliced: true);
            UiKit.Stretch((RectTransform)frameImg.transform);
            UiKit.ApplySmartNineSlice(frameImg, _L.Px(bh750), _L.Px(bw750));

            // HP 文本（与加厚血条高度保持充足上下呼吸留白，清晰醒目绝不贴边）
            float hpFont750 = Mathf.Clamp(bh750 * 0.50f, 21.2f, 23.0f);
            hpText = UiKit.CreateText(name + "Text", parent, "", _L.FontPx(hpFont750), Color.white, TextAnchor.MiddleCenter, bold: true);
            _L.SetCenter((RectTransform)hpText.transform, x750 + bw750 * 0.5f, y750 + bh750 * 0.5f, bw750, bh750);
            UiKit.AddOutline(hpText, isEnemy ? UiTheme.Hex(0x3D140A) : UiTheme.Hex(0x102D0E), 2.2f);
            UiKit.AddShadow(hpText, new Color(0f, 0f, 0f, 0.55f), 0f, -1.5f);
        }

        public void Update(float dt)
        {
            _idleTime += dt;

            // 敌人轻微呼吸（仅传统单图且容器可见时更新，Style A 活体舞台挂载隐藏后零每帧写操作）
            if (!_enemyAnimLock && _enemySpriteRt != null && _enemyContainerRt != null && _enemyContainerRt.gameObject.activeSelf)
            {
                float breath = Mathf.Sin(_idleTime * 2.5f);
                _enemySpriteRt.localScale = new Vector3(1f - breath * 0.01f, 1f + breath * 0.016f, 1f);
                _enemySpriteRt.anchoredPosition = new Vector2(0f, breath * _L.Px(3.5f));
            }

            // 敌人纯白受击闪白衰减
            if (_enemyFlashLeft > 0f)
            {
                _enemyFlashLeft = Mathf.Max(0f, _enemyFlashLeft - dt);
                float amt = _enemyFlashTotal > 0f ? (_enemyFlashLeft / _enemyFlashTotal) * 0.92f : 0f;
                if (_enemyFlashMat != null) _enemyFlashMat.SetFloat("_FlashAmount", amt);
            }

            // 眩晕星环公转
            if (_stunHaloRt != null && _stunHaloRt.gameObject.activeSelf)
            {
                for (int i = 0; i < _stunStars.Count; i++)
                {
                    float ang = _idleTime * 3.8f + i * (Mathf.PI * 2f / 3f);
                    _stunStars[i].anchoredPosition = new Vector2(Mathf.Cos(ang) * _L.Px(58f), Mathf.Sin(ang) * _L.Px(16f));
                    float sc = 0.78f + 0.28f * (0.5f + 0.5f * Mathf.Sin(ang));
                    _stunStars[i].localScale = Vector3.one * sc;
                }
            }

            // 血条快速跟随 + 损血白条延迟收缩 + 脏标门控（静帧零 sizeDelta / color 写入！）
            StepHpDisplay(ref _enemyShown, ref _enemyWhite, _enemyTarget, ref _enemyWhiteDelayLeft, dt);
            StepHpDisplay(ref _heroShown, ref _heroWhite, _heroTarget, ref _heroWhiteDelayLeft, dt);
            if (Mathf.Abs(_enemyShown - _lastEnemyBarShown) > 0.0002f
                || Mathf.Abs(_enemyWhite - _lastEnemyBarWhite) > 0.0002f
                || Mathf.Abs(_enemyTarget - _lastEnemyBarTarget) > 0.0002f)
            {
                _lastEnemyBarShown = _enemyShown;
                _lastEnemyBarWhite = _enemyWhite;
                _lastEnemyBarTarget = _enemyTarget;
                ApplyHpBarVisuals(_enemyHpWhiteRt, _enemyHpHealBandRt, _enemyHpMainRt, _enemyHpMainImg, _enemyHpSheenRt, _enemyHpInnerW, _enemyShown, _enemyWhite, _enemyTarget, true);
            }
            if (Mathf.Abs(_heroShown - _lastHeroBarShown) > 0.0002f
                || Mathf.Abs(_heroWhite - _lastHeroBarWhite) > 0.0002f
                || Mathf.Abs(_heroTarget - _lastHeroBarTarget) > 0.0002f)
            {
                _lastHeroBarShown = _heroShown;
                _lastHeroBarWhite = _heroWhite;
                _lastHeroBarTarget = _heroTarget;
                ApplyHpBarVisuals(_heroHpWhiteRt, _heroHpHealBandRt, _heroHpMainRt, _heroHpMainImg, _heroHpSheenRt, _heroHpInnerW, _heroShown, _heroWhite, _heroTarget, false);
            }

            StepHealWave(ref _heroHealWaveT, _heroHpHealWaveRt, _heroHpHealWaveImg, _heroHpGlowImg, _heroHpInnerW, _heroTarget, dt);
            StepHealWave(ref _enemyHealWaveT, _enemyHpHealWaveRt, _enemyHpHealWaveImg, null, _enemyHpInnerW, _enemyTarget, dt);

            if (_heroHealBlockRt != null && _heroHealBlockRt.gameObject.activeSelf)
            {
                float sc = 1f + 0.08f * Mathf.Sin(_idleTime * 5.2f);
                _heroHealBlockRt.localScale = Vector3.one * sc;
            }

            float baseTierScale = _targetMultVal >= 18.0 ? 1.12f : (_targetMultVal >= 8.0 ? 1.06f : (_targetMultVal >= 3.0 ? 1.00f : 0.94f));
            if (_masterMultPunchT > 0f && _livePreviewRt != null)
            {
                _masterMultPunchT = Mathf.Max(0f, _masterMultPunchT - dt);
                float u = 1f - _masterMultPunchT / 0.28f;
                float sc = Mathf.LerpUnclamped(_masterMultPeakScale, baseTierScale, BattleEasings.OutBack(u));
                _livePreviewRt.localScale = Vector3.one * sc;
            }

            // PAD 级总倍率顺滑飙升跳数（视觉滚涨直冲目标倍率，同步驱动铁黑棱角立体位图倍率！）
            if (_livePreviewRt != null && _livePreviewRt.gameObject.activeSelf && _livePreviewText != null && _targetMultVal > 0.01)
            {
                if (Math.Abs(_displayedMultVal - _targetMultVal) > 0.02)
                {
                    double step = Math.Max(0.25, Math.Abs(_targetMultVal - _displayedMultVal) * Math.Min(1.0, dt * 16.0));
                    _displayedMultVal = _displayedMultVal < _targetMultVal
                        ? Math.Min(_targetMultVal, _displayedMultVal + step)
                        : Math.Max(_targetMultVal, _displayedMultVal - step);
                    string formatted = FormatCrestMultiplier(_displayedMultVal);
                    _livePreviewText.text = formatted;
                    if (_liveMultBitmapRowRt != null && _liveMultBitmapRowRt.gameObject.activeSelf)
                    {
                        UpdatePadMultiplierBitmapRow(formatted, _lastMultCombo > 0 ? _lastMultCombo : 1, _displayedMultVal);
                    }
                }
            }

            // 冲击光环扩散动画
            if (_masterMultShockT > 0f && _liveShockRingImg != null && _liveShockRingRt != null)
            {
                _masterMultShockT = Mathf.Max(0f, _masterMultShockT - dt);
                float p = 1f - _masterMultShockT / 0.28f;
                float sc = Mathf.Lerp(0.65f, 1.56f, BattleEasings.OutCubic(p));
                _liveShockRingRt.localScale = Vector3.one * sc;
                var c = _masterMultShockCol;
                c.a = Mathf.Pow(1f - p, 1.4f) * 0.82f;
                _liveShockRingImg.color = c;
                if (_masterMultShockT <= 0f) _liveShockRingImg.gameObject.SetActive(false);
            }

            // PAD 正中旋转圣光与 3D 立体连击字倾斜弹砸动画
            if (_livePreviewRt != null && _livePreviewRt.gameObject.activeSelf)
            {
                if (_livePadRaysRt != null && _livePadRaysRt.gameObject.activeSelf)
                {
                    _livePadRaysRt.Rotate(0f, 0f, 28f * dt);
                }
                if (_comboRowTiltT > 0f && _liveComboBitmapRowRt != null)
                {
                    _comboRowTiltT = Mathf.Max(0f, _comboRowTiltT - dt);
                    float u = 1f - (_comboRowTiltT / 0.24f);
                    float tiltDeg = Mathf.Lerp(-4.5f + _comboRowTiltDir * 6.5f, -4.5f, BattleEasings.OutCubic(u));
                    float popSc = u < 0.35f
                        ? Mathf.Lerp(1.38f, 0.95f, u / 0.35f)
                        : Mathf.Lerp(0.95f, 1.0f, BattleEasings.OutBack((u - 0.35f) / 0.65f));
                    _liveComboBitmapRowRt.localEulerAngles = new Vector3(0f, 0f, tiltDeg);
                    _liveComboBitmapRowRt.localScale = Vector3.one * popSc;
                }
            }

            // 灵宠开始出招时丝滑淡隐，彻底让出 100% 干净战区舞台！
            if (_masterMultFadeT > 0f && _livePreviewCg != null && _livePreviewRt != null)
            {
                _masterMultFadeT = Mathf.Max(0f, _masterMultFadeT - dt);
                float ratio = _masterMultFadeDur > 0.001f ? (_masterMultFadeT / _masterMultFadeDur) : 0f;
                _livePreviewCg.alpha = _masterMultBaseAlpha * ratio;
                if (_masterMultFadeT <= 0f)
                {
                    HideMasterMultiplier();
                }
            }
        }

        private float MasterMultCenterX750 => BattleLayoutMetrics.LogicW * 0.5f;
        private float MasterMultCenterY750 => Mathf.Lerp(_L.EnemyAreaTop, _L.HeroBarY, 0.49f);

        private static string FormatCrestMultiplier(double v) =>
            v >= 100.0 ? $"×{v:0}" : (v >= 10.0 ? $"×{v:0.#}" : $"×{v:0.##}");

        /// <summary>出招阶段启动瞬间的丝滑淡隐：让出 100% 干净对决舞台，绝不长时间遮挡灵宠出招动作！</summary>
        public void FadeOutMasterMultiplier(float durationSec = 0.14f)
        {
            if (_livePreviewRt == null || !_livePreviewRt.gameObject.activeSelf) return;
            if (durationSec <= 0.01f || _livePreviewCg == null)
            {
                HideMasterMultiplier();
                return;
            }
            _masterMultBaseAlpha = _livePreviewCg.alpha;
            _masterMultFadeDur = durationSec;
            _masterMultFadeT = durationSec;
        }

        /// <summary>PAD 级「队长倍率核爆」仪式瞬间：消珠完毕开火前，无框倍率急速滚涨冲顶弹跳 + 圣光冲击波！</summary>
        public void TriggerMultiplierDetonation(double finalMult, int combo)
        {
            if (_livePreviewRt == null || !_livePreviewRt.gameObject.activeSelf) return;
            _masterMultFadeT = 0f;
            if (_livePreviewCg != null) _livePreviewCg.alpha = 1f;
            _targetMultVal = finalMult;
            // 若当前已显示值与最终倍率相近，做短促 60%→100% 冲顶滚跳，增强“倍率核爆”视觉张力
            if (_displayedMultVal <= 0.01 || _displayedMultVal > finalMult)
            {
                _displayedMultVal = Math.Max(1.0, finalMult * 0.58);
            }
            string detMultText = FormatCrestMultiplier(_displayedMultVal);
            if (_livePreviewText != null) _livePreviewText.text = detMultText;
            if (_livePreviewSubText != null && combo > 0) _livePreviewSubText.text = $"{combo} 连击";
            if (combo > 0)
            {
                EnsurePadComboVisualsBuilt();
                UpdatePadComboBitmapRow(combo, punch: true);
                bool hasMultBmp = UpdatePadMultiplierBitmapRow(detMultText, combo, finalMult);
                if (_liveComboBitmapRowRt != null) _liveComboBitmapRowRt.gameObject.SetActive(true);
                if (_liveMultBitmapRowRt != null) _liveMultBitmapRowRt.gameObject.SetActive(hasMultBmp);
                if (_livePreviewText != null) _livePreviewText.gameObject.SetActive(!hasMultBmp);
                if (_livePreviewSubText != null) _livePreviewSubText.gameObject.SetActive(false);
                if (_livePadRaysImg != null) _livePadRaysImg.gameObject.SetActive(true);
            }

            _masterMultPunchT = 0.28f;
            _masterMultPeakScale = finalMult >= 18.0 ? 1.38f : (finalMult >= 8.0 ? 1.30f : 1.22f);
            _livePreviewRt.localScale = Vector3.one * _masterMultPeakScale;

            _masterMultShockCol = finalMult >= 18.0 ? UiTheme.Hex(0xEE98FF) : (finalMult >= 8.0 ? UiTheme.Hex(0xFFAE46) : UiTheme.Hex(0xFFE46A));
            _masterMultShockT = 0.34f;
            if (_liveShockRingImg != null)
            {
                _liveShockRingImg.gameObject.SetActive(true);
                _liveShockRingRt.localScale = Vector3.one * 0.65f;
                _liveShockRingImg.color = new Color(_masterMultShockCol.r, _masterMultShockCol.g, _masterMultShockCol.b, 0.85f);
            }
        }

        private static void StepHealWave(ref float waveT, RectTransform waveRt, Image waveImg, Image glowImg, float innerW, float targetRatio, float dt)
        {
            if (waveT < 0f) return;
            const float dur = 0.58f;
            waveT += dt;
            float u = Mathf.Clamp01(waveT / dur);
            if (waveRt != null && waveImg != null)
            {
                waveRt.gameObject.SetActive(true);
                float maxX = Mathf.Max(innerW * 0.25f, innerW * Mathf.Clamp01(targetRatio));
                waveRt.anchoredPosition = new Vector2(Mathf.Lerp(-40f, maxX + 36f, BattleEasings.OutQuad(u)), 0f);
                float a = Mathf.Sin(u * Mathf.PI) * 0.92f;
                waveImg.color = new Color(0.84f, 1f, 0.90f, a);
            }
            if (glowImg != null)
            {
                glowImg.gameObject.SetActive(true);
                float ga = Mathf.Sin(u * Mathf.PI) * 0.56f;
                glowImg.color = new Color(0.42f, 1f, 0.72f, ga);
            }
            if (u >= 1f)
            {
                waveT = -1f;
                if (waveRt != null) waveRt.gameObject.SetActive(false);
                if (glowImg != null) glowImg.gameObject.SetActive(false);
            }
        }

        private static void StepHpDisplay(ref float shown, ref float white, float target, ref float delayLeft, float dt)
        {
            if (Mathf.Abs(shown - target) > 0.0005f)
            {
                // 血量上涨时稍放缓补间（~0.38s），让玩家清晰看见亮翠预告带推升绿血条！
                bool rising = target > shown;
                float speed = rising
                    ? 1f / 0.36f
                    : 1f / Mathf.Max(0.05f, BattleLayoutMetrics.AnimHpTween);
                shown = Mathf.MoveTowards(shown, target, dt * speed * Mathf.Max(rising ? 0.22f : 0.55f, Mathf.Abs(shown - target) * (rising ? 2.1f : 3.2f)));
                if (Mathf.Abs(shown - target) < 0.001f) shown = target;
            }
            if (target >= white)
            {
                white = target;
                delayLeft = 0f;
            }
            else if (delayLeft > 0f)
            {
                delayLeft = Mathf.Max(0f, delayLeft - dt);
            }
            else if (white > target)
            {
                float speed = 1f / Mathf.Max(0.08f, BattleLayoutMetrics.AnimHpWhiteTween);
                white = Mathf.MoveTowards(white, target, dt * speed * Mathf.Max(0.25f, (white - target) * 2.0f));
                if (white - target < 0.001f) white = target;
            }
        }

        private void ApplyHpBarVisuals(
            RectTransform whiteRt, RectTransform healBandRt, RectTransform mainRt, Image mainImg, RectTransform sheenRt,
            float innerW, float shown, float white, float target, bool isEnemy)
        {
            if (mainRt == null) return;
            float wWhite = white > 0.001f ? Mathf.Clamp(innerW * white, _L.Px(10f), innerW) : 0f;
            float wMain = shown > 0.001f ? Mathf.Clamp(innerW * shown, _L.Px(10f), innerW) : 0f;
            float wTarget = target > 0.001f ? Mathf.Clamp(innerW * target, _L.Px(10f), innerW) : 0f;

            bool showWhite = wWhite > 0.5f && white > shown + 0.002f;
            if (whiteRt.gameObject.activeSelf != showWhite) whiteRt.gameObject.SetActive(showWhite);
            if (showWhite) whiteRt.sizeDelta = new Vector2(wWhite, whiteRt.sizeDelta.y);

            if (healBandRt != null)
            {
                bool allowBand = !isEnemy || _enemyHealBandAllowed;
                bool showHealBand = allowBand && target > shown + 0.003f;
                if (healBandRt.gameObject.activeSelf != showHealBand) healBandRt.gameObject.SetActive(showHealBand);
                if (showHealBand)
                {
                    healBandRt.sizeDelta = new Vector2(wTarget, healBandRt.sizeDelta.y);
                }
            }

            bool showMain = wMain > 0.5f;
            if (mainRt.gameObject.activeSelf != showMain) mainRt.gameObject.SetActive(showMain);
            mainRt.sizeDelta = new Vector2(wMain, mainRt.sizeDelta.y);
            mainImg.color = isEnemy
                ? (shown > 0.3f ? UiTheme.Hex(0xE24E43) : UiTheme.Hex(0xB83227))
                : (shown > 0.3f ? UiTheme.Hex(0x46BE58) : UiTheme.Hex(0xE24E43));

            bool showSheen = wMain > 10f;
            if (sheenRt.gameObject.activeSelf != showSheen) sheenRt.gameObject.SetActive(showSheen);
            if (showSheen) sheenRt.sizeDelta = new Vector2(Mathf.Max(0f, wMain - 6f), sheenRt.sizeDelta.y);
        }

        public void SetDragBar(bool active, float leftRatio, bool ctwMode = false)
        {
            if (_dragBarRootRt == null) return;
            if (_dragBarRootRt.gameObject.activeSelf != active) _dragBarRootRt.gameObject.SetActive(active);
            if (!active)
            {
                _lastDragBarRatio = -1f;
                return;
            }

            float r = Mathf.Clamp01(leftRatio);
            bool low = r <= 0.25f;
            if (!low && !ctwMode && Mathf.Abs(r - _lastDragBarRatio) < 0.001f) return;
            _lastDragBarRatio = r;
            if (_dragEnergyBar != null)
            {
                Color col = low
                    ? UiTheme.Hex(0xF05B42)
                    : (ctwMode
                        ? Color.Lerp(UiTheme.Hex(0xFFAE42), UiTheme.Hex(0xFFF08A), 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f))
                        : Color.Lerp(UiTheme.Hex(0xEC9B3B), UiTheme.Hex(0xF8D466), Mathf.Clamp01((r - 0.25f) / 0.75f)));
                _dragEnergyBar.SetState(r, col, isFull: ctwMode && r > 0.99f);
            }
            if (_dragClockRt != null)
            {
                float pulse = (low || ctwMode) ? (1f + 0.08f * Mathf.Sin(Time.unscaledTime * (low ? 14f : 8f))) : 1f;
                _dragClockRt.localScale = Vector3.one * pulse;
            }
        }

        public void UpdateLiveDragPreview(IReadOnlyList<MatchGroup> groups)
        {
            if (groups == null || groups.Count == 0)
            {
                HideMasterMultiplier();
                return;
            }
            var prev = _ctrl.EstimateLiveMultiplierPreview(groups);
            ShowMasterMultiplier(prev.Combo, prev.TotalMultiplier, prev.Breakdown, isLiveDrag: true, punch: false, chips: prev.Chips);
        }

        /// <summary>
        /// PAD 级无框轻盈悬浮总倍率字效（稳居开阔中上对决走廊，零重框、零胶囊堆砌、零遮宠！四档神威字色：苍翠 &lt;3× → 暖金 3..8× → 炽金 8..18× → 紫金 18×+）。
        /// </summary>
        public void ShowMasterMultiplier(
            int combo,
            double totalMult,
            string breakdown,
            bool isLiveDrag,
            bool punch = true,
            IReadOnlyList<MultiplierChip> chips = null)
        {
            if (_livePreviewRt == null || _livePreviewText == null) return;
            if (combo <= 0 || totalMult <= 0.01)
            {
                HideMasterMultiplier();
                return;
            }

            _masterMultFadeT = 0f;
            int incomingChipCount = chips != null ? Mathf.Min(chips.Count, 4) : 0;
            string firstChipLbl = incomingChipCount > 0 ? chips[0].Label : null;
            if (!punch
                && _livePreviewRt.gameObject.activeSelf
                && combo == _lastMultCombo
                && Math.Abs(totalMult - _lastMultTotal) < 0.005
                && isLiveDrag == _lastMultLive
                && incomingChipCount == _lastMultChipCount
                && string.Equals(firstChipLbl, _lastMultFirstChipLabel, StringComparison.Ordinal)
                && string.Equals(breakdown, _lastMultBreakdown, StringComparison.Ordinal))
            {
                if (_livePreviewCg != null) _livePreviewCg.alpha = isLiveDrag ? 0.88f : 1f;
                return;
            }
            _lastMultCombo = combo;
            _lastMultTotal = totalMult;
            _lastMultLive = isLiveDrag;
            _lastMultChipCount = incomingChipCount;
            _lastMultFirstChipLabel = firstChipLbl;
            _lastMultBreakdown = breakdown;

            _livePreviewSubText.text = isLiveDrag ? $"预览 {combo}连" : $"{combo} 连击";
            _targetMultVal = totalMult;
            if (!punch || _displayedMultVal <= 0.01 || isLiveDrag)
            {
                _displayedMultVal = totalMult;
            }
            string multStr = FormatCrestMultiplier(_displayedMultVal);
            _livePreviewText.text = multStr;

            // PAD 级正中 3D 铁黑棱角立体位图「N连击」+ 同款大整数紧凑尾数立体倍率 + 旋转放射圣光
            bool showSculptedPadCombo = !isLiveDrag && combo >= 1;
            bool showMultBitmap = false;
            if (showSculptedPadCombo)
            {
                EnsurePadComboVisualsBuilt();
                UpdatePadComboBitmapRow(combo, punch);
                showMultBitmap = UpdatePadMultiplierBitmapRow(multStr, combo, totalMult);
            }
            if (_liveComboBitmapRowRt != null) _liveComboBitmapRowRt.gameObject.SetActive(showSculptedPadCombo);
            if (_liveMultBitmapRowRt != null) _liveMultBitmapRowRt.gameObject.SetActive(showSculptedPadCombo && showMultBitmap);
            if (_livePreviewText != null) _livePreviewText.gameObject.SetActive(!(showSculptedPadCombo && showMultBitmap));
            if (_livePreviewSubText != null) _livePreviewSubText.gameObject.SetActive(!showSculptedPadCombo);
            if (_livePadRaysImg != null)
            {
                _livePadRaysImg.gameObject.SetActive(showSculptedPadCombo && (combo >= 3 || totalMult >= 3.0));
            }
            if (_liveComboMilestoneImg != null && !showSculptedPadCombo)
            {
                _liveComboMilestoneImg.gameObject.SetActive(false);
            }

            Color auraCol, mainTxtCol, comboTxtCol, hairlineCol;
            if (totalMult >= 18.0)
            {
                auraCol = UiTheme.Hex(0xE084FF, 0.44f);
                mainTxtCol = UiTheme.Hex(0xFFF0A2);
                comboTxtCol = UiTheme.Hex(0xF6D6FF);
                hairlineCol = UiTheme.Hex(0xE89EFF, 0.65f);
            }
            else if (totalMult >= 8.0)
            {
                auraCol = UiTheme.Hex(0xFF9C3A, 0.38f);
                mainTxtCol = UiTheme.Hex(0xFFE45E);
                comboTxtCol = UiTheme.Hex(0xFFF3CE);
                hairlineCol = UiTheme.Hex(0xFFD25A, 0.62f);
            }
            else if (totalMult >= 3.0)
            {
                auraCol = UiTheme.Hex(0xFFD65E, 0.30f);
                mainTxtCol = UiTheme.Hex(0xFFF08A);
                comboTxtCol = UiTheme.Hex(0xFFF6DC);
                hairlineCol = UiTheme.Hex(0xFFE27A, 0.54f);
            }
            else
            {
                auraCol = UiTheme.Hex(0x6AF0C8, 0.24f);
                mainTxtCol = UiTheme.Hex(0xECFFF7);
                comboTxtCol = UiTheme.Hex(0xCCF5E6);
                hairlineCol = UiTheme.Hex(0x7EF4D0, 0.46f);
            }

            _livePreviewText.color = mainTxtCol;
            _livePreviewSubText.color = comboTxtCol;
            if (_livePreviewGlowImg != null) _livePreviewGlowImg.color = auraCol;
            if (_livePadRaysImg != null && _livePadRaysImg.gameObject.activeSelf)
            {
                _livePadRaysImg.color = new Color(auraCol.r, auraCol.g, auraCol.b, totalMult >= 8.0 ? 0.56f : 0.40f);
            }
            if (_liveHairlineImg != null) _liveHairlineImg.color = hairlineCol;
            if (_livePreviewCg != null) _livePreviewCg.alpha = isLiveDrag ? 0.88f : 1f;

            // 极简单行核心来源（最多 2 枚短标签，严控字数保持大倍率视觉主次分明！）
            string richSummary = totalMult >= 2.0 ? BuildBorderlessBreakdownSummary(chips, breakdown, isLiveDrag, out _) : string.Empty;
            bool hasSummary = !string.IsNullOrEmpty(richSummary);
            if (_liveHairlineImg != null) _liveHairlineImg.gameObject.SetActive(hasSummary);
            if (_liveBreakdownText != null && _liveBreakdownRt != null)
            {
                _liveBreakdownText.gameObject.SetActive(hasSummary);
                if (hasSummary)
                {
                    _liveBreakdownText.text = richSummary;
                    float prefW = _liveBreakdownText.preferredWidth;
                    float maxSafePx = _L.Px(256f);
                    float fit = prefW > maxSafePx && prefW > 1f ? Mathf.Clamp(maxSafePx / prefW, 0.78f, 0.96f) : 0.96f;
                    _liveBreakdownRt.localScale = Vector3.one * fit;
                    _liveBreakdownRt.anchoredPosition = new Vector2(0f, -_L.Px(showSculptedPadCombo ? 80f : 64f));
                }
            }

            float tierBaseSc = totalMult >= 18.0 ? 1.12f : (totalMult >= 8.0 ? 1.06f : (totalMult >= 3.0 ? 1.00f : 0.94f));
            _livePreviewRt.gameObject.SetActive(true);
            if (punch)
            {
                _masterMultPunchT = 0.24f;
                _masterMultPeakScale = tierBaseSc * (totalMult >= 8.0 ? 1.20f : 1.13f);
                _livePreviewRt.localScale = Vector3.one * _masterMultPeakScale;
                if (combo >= 3 || totalMult >= 3.0)
                {
                    _masterMultShockCol = auraCol;
                    _masterMultShockT = 0.30f;
                    if (_liveShockRingImg != null)
                    {
                        _liveShockRingImg.gameObject.SetActive(true);
                        _liveShockRingRt.localScale = Vector3.one * 0.65f;
                    }
                }
            }
            else if (_masterMultPunchT <= 0f)
            {
                _livePreviewRt.localScale = Vector3.one * tierBaseSc;
            }
        }

        private static string BuildBorderlessBreakdownSummary(
            IReadOnlyList<MultiplierChip> chips, string breakdown, bool isLiveDrag, out int lineCount)
        {
            var items = new List<string>(2);
            if (chips != null && chips.Count > 0)
            {
                int cap = isLiveDrag ? 1 : Mathf.Min(chips.Count, 2);
                for (int i = 0; i < cap; i++)
                {
                    string lbl = chips[i].Label;
                    if (string.IsNullOrEmpty(lbl)) continue;
                    string hex = BreakdownHexForKind(chips[i].Kind);
                    items.Add($"<color=#{hex}>{lbl}</color>");
                }
            }
            else if (!string.IsNullOrEmpty(breakdown))
            {
                string[] parts = breakdown.Split(new[] { " · " }, StringSplitOptions.RemoveEmptyEntries);
                int cap = isLiveDrag ? 1 : Mathf.Min(parts.Length, 2);
                for (int i = 0; i < cap; i++)
                {
                    string pt = parts[i];
                    string kind = pt.Contains("主") ? "main"
                        : (pt.Contains("副") ? "co"
                        : (pt.Contains("灵耀") || pt.Contains("+珠") ? "star"
                        : (pt.Contains("连击") ? "combo" : "shape")));
                    items.Add($"<color=#{BreakdownHexForKind(kind)}>{pt}</color>");
                }
            }

            if (items.Count == 0)
            {
                lineCount = 0;
                return string.Empty;
            }
            lineCount = 1;
            return string.Join(" · ", items);
        }

        private static string BreakdownHexForKind(string kind)
        {
            switch (kind)
            {
                case "main": return "FFE88A";
                case "co": return "92ECFF";
                case "shape": return "FFC078";
                case "star": return "FFF49A";
                case "mass": return "FFA872";
                case "fua": return "EEB0FF";
                default: return "D4FFF0";
            }
        }

        /// <summary>返回中上走廊无框总倍率字效的 750 逻辑坐标中心（供棋盘增伤珠元素彗星直飞锁敌命中）。</summary>
        public Vector2 GetMasterMultCenter750() => new Vector2(MasterMultCenterX750, MasterMultCenterY750);

        /// <summary>棋盘灵耀增伤同色彗星飞入总倍率字效瞬间的受能爆发弹跳与对应元素圣光炽亮。</summary>
        public void PulseStarSurgeImpact(string orbElement = null)
        {
            if (_livePreviewRt == null || !_livePreviewRt.gameObject.activeSelf) return;
            _masterMultPunchT = 0.22f;
            _masterMultPeakScale = 1.22f;
            _livePreviewRt.localScale = Vector3.one * 1.22f;
            if (_livePreviewGlowImg != null)
            {
                Color col = !string.IsNullOrEmpty(orbElement)
                    ? UiTheme.Hex(ElementalVfxCatalog.EnhancedOrbRingOf(orbElement).SurgeGlowHex, 0.62f)
                    : UiTheme.Hex(0xFFE678, 0.58f);
                _livePreviewGlowImg.color = col;
            }
        }

        private static string PadComboStyleFor(int combo)
        {
            if (combo >= 12) return "mythic";
            if (combo >= 9) return "violet";
            if (combo >= 7) return "blood";
            if (combo >= 5) return "amber";
            if (combo >= 3) return "ice";
            return "gold";
        }

        private static string PadMilestoneKeyFor(int combo)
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

        private static string PadMultStyleFor(int combo, double totalMult)
        {
            if (combo >= 12) return "mythic";
            if (combo >= 9 || totalMult >= 28.0) return "violet";
            if (combo >= 7) return "blood";
            if (combo >= 5 || totalMult >= 8.0) return "gold";
            if (combo >= 3) return "ice";
            return "gold";
        }

        private void EnsurePadComboVisualsBuilt()
        {
            if (_padComboVisualsBuilt || _livePreviewRt == null) return;
            _padComboVisualsBuilt = true;

            var raysSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png");
            if (raysSp != null)
            {
                _livePadRaysImg = UiKit.CreateImage("MultPadRays", _livePreviewRt, UiTheme.Hex(0xFFE07A, 0.48f));
                _livePadRaysImg.sprite = raysSp;
                _livePadRaysImg.preserveAspect = true;
                if (BattleMaterials.Additive != null) _livePadRaysImg.material = BattleMaterials.Additive;
                // 原图 512×512 正方形，保持 1:1 等比旋转零拉伸！
                _livePadRaysRt = UiKit.AnchorCenter((RectTransform)_livePadRaysImg.transform, 0f, _L.Px(14f), _L.Px(384f), _L.Px(384f));
                // 放到柔暗底雾与光晕层之间，绝不盖住文字
                _livePadRaysRt.SetSiblingIndex(1);
                _livePadRaysImg.gameObject.SetActive(false);
            }

            _liveComboBitmapRowRt = UiKit.CreateRect("ComboBitmapRow", _livePreviewRt);
            UiKit.AnchorCenter(_liveComboBitmapRowRt, 0f, _L.Px(48f), _L.Px(410f), _L.Px(116f));
            _liveComboBitmapRowRt.localEulerAngles = new Vector3(0f, 0f, -4.5f);
            _liveComboBitmapRowRt.gameObject.SetActive(false);

            _liveMultBitmapRowRt = UiKit.CreateRect("MultBitmapRow", _livePreviewRt);
            UiKit.AnchorCenter(_liveMultBitmapRowRt, 0f, -_L.Px(24f), _L.Px(390f), _L.Px(96f));
            _liveMultBitmapRowRt.localEulerAngles = new Vector3(0f, 0f, -2.0f);
            _liveMultBitmapRowRt.gameObject.SetActive(false);

            _liveComboMilestoneImg = UiKit.CreateImage("ComboMilestoneSeal", _livePreviewRt, Color.white);
            _liveComboMilestoneImg.preserveAspect = true;
            _liveComboMilestoneRt = UiKit.AnchorCenter((RectTransform)_liveComboMilestoneImg.transform, 0f, _L.Px(112f), _L.Px(168f), _L.Px(54f));
            _liveComboMilestoneRt.localEulerAngles = new Vector3(0f, 0f, -2.5f);
            _liveComboMilestoneImg.gameObject.SetActive(false);
        }

        private void UpdatePadComboBitmapRow(int combo, bool punch)
        {
            if (_liveComboBitmapRowRt == null) return;
            if (combo != _lastBitmapCombo)
            {
                _lastBitmapCombo = combo;
                UiKit.ClearChildren(_liveComboBitmapRowRt);
                string style = PadComboStyleFor(combo);
                string s = combo.ToString();
                // 对标《智龙迷城》方案 A 巨幅铁黑棱角体量（放大 ~1.6× 真正压住全场第一视觉焦点！）
                float digitH750 = combo >= 12 ? 106f : (combo >= 9 ? 102f : (combo >= 6 ? 98f : (combo >= 3 ? 92f : 86f)));
                float labelH750 = digitH750 * 0.78f;
                float digitOv750 = digitH750 * 0.22f;
                // 紧致负字距让黑描边无缝融合为整块街机贴纸轮廓！
                float unitOv750 = labelH750 * 0.22f;

                var digitSps = new List<Sprite>(s.Length);
                var digitWs = new List<float>(s.Length);
                float numW750 = 0f;
                for (int i = 0; i < s.Length; i++)
                {
                    var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{style}_{s[i]}.png");
                    float asp = sp != null && sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 0.68f;
                    float w = digitH750 * asp;
                    digitSps.Add(sp);
                    digitWs.Add(w);
                    numW750 += (i == 0) ? w : (w - digitOv750);
                }

                var lblSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_label_{style}.png");
                float lblAsp = lblSp != null && lblSp.rect.height > 1f ? lblSp.rect.width / lblSp.rect.height : 1.59f;
                float lblW750 = lblSp != null ? labelH750 * lblAsp : 0f;
                float totalW750 = numW750 + (lblSp != null ? (lblW750 - unitOv750) : 0f);

                float cursorX = -totalW750 * 0.5f;
                for (int i = 0; i < digitSps.Count; i++)
                {
                    float w = digitWs[i];
                    var img = UiKit.CreateImage($"CD_{i}", _liveComboBitmapRowRt, Color.white);
                    img.sprite = digitSps[i];
                    img.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cursorX + w * 0.5f), 0f, _L.Px(w), _L.Px(digitH750));
                    cursorX += w - digitOv750;
                }
                if (lblSp != null)
                {
                    cursorX += digitOv750 - unitOv750;
                    var lblImg = UiKit.CreateImage("ComboSuffix", _liveComboBitmapRowRt, Color.white);
                    lblImg.sprite = lblSp;
                    lblImg.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)lblImg.transform, _L.Px(cursorX + lblW750 * 0.5f), -_L.Px(digitH750 * 0.06f), _L.Px(lblW750), _L.Px(labelH750));
                }

                // 里程碑印章（3/6/9/12/15/18 连）稳挂于巨幅连击行正上方，凌厉电光压场
                if (_liveComboMilestoneImg != null && _liveComboMilestoneRt != null)
                {
                    string msKey = PadMilestoneKeyFor(combo);
                    if (!string.IsNullOrEmpty(msKey))
                    {
                        var msSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_ms_{msKey}.png");
                        if (msSp != null)
                        {
                            float msH = 52f;
                            float msAsp = msSp.rect.height > 1f ? msSp.rect.width / msSp.rect.height : 1.90f;
                            _liveComboMilestoneImg.sprite = msSp;
                            _liveComboMilestoneRt.sizeDelta = new Vector2(_L.Px(msH * msAsp), _L.Px(msH));
                            _liveComboMilestoneRt.anchoredPosition = new Vector2(0f, _L.Px(112f));
                            _liveComboMilestoneImg.gameObject.SetActive(true);
                        }
                        else
                        {
                            _liveComboMilestoneImg.gameObject.SetActive(false);
                        }
                    }
                    else
                    {
                        _liveComboMilestoneImg.gameObject.SetActive(false);
                    }
                }
            }

            if (punch)
            {
                _comboRowTiltDir = (combo % 2 == 0) ? -1f : 1f;
                _comboRowTiltT = 0.24f;
                _liveComboBitmapRowRt.localScale = Vector3.one * 1.38f;
                _liveComboBitmapRowRt.localEulerAngles = new Vector3(0f, 0f, -4.5f + _comboRowTiltDir * 6.5f);
            }
            else if (_comboRowTiltT <= 0f)
            {
                _liveComboBitmapRowRt.localScale = Vector3.one;
                _liveComboBitmapRowRt.localEulerAngles = new Vector3(0f, 0f, -4.5f);
            }
        }

        /// <summary>
        /// 渲染同源铁黑棱角立体位图总倍率（× + 巨幅整数 + 基线对齐紧凑小数位，与方案 A 效果图 1:1 对齐！）。
        /// </summary>
        private bool UpdatePadMultiplierBitmapRow(string multStr, int combo, double totalMult)
        {
            if (_liveMultBitmapRowRt == null || string.IsNullOrEmpty(multStr)) return false;
            string style = PadMultStyleFor(combo, totalMult);
            string cacheKey = $"{style}:{multStr}";
            if (string.Equals(cacheKey, _lastBitmapMultKey, StringComparison.Ordinal)) return true;

            string raw = multStr.StartsWith("×", StringComparison.Ordinal) || multStr.StartsWith("x", StringComparison.OrdinalIgnoreCase)
                ? multStr.Substring(1)
                : multStr;
            int dotIdx = raw.IndexOf('.');
            string intPart = dotIdx >= 0 ? raw.Substring(0, dotIdx) : raw;
            string decPart = dotIdx >= 0 ? raw.Substring(dotIdx + 1) : string.Empty;

            var xSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_sym_{style}_x.png");
            if (xSp == null) return false;
            Sprite dotSp = !string.IsNullOrEmpty(decPart)
                ? AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_sym_{style}_dot.png")
                : null;
            if (!string.IsNullOrEmpty(decPart) && dotSp == null) return false;

            float intH = totalMult >= 18.0 ? 82f : 76f;
            float xH = intH * 0.72f;
            float dotH = intH * 0.38f;
            float decH = intH * 0.68f;

            var glyphs = new List<(Sprite sp, float h, float dy, float ovFrac)>(raw.Length + 2);
            glyphs.Add((xSp, xH, intH * 0.04f, 0f));

            for (int i = 0; i < intPart.Length; i++)
            {
                char ch = intPart[i];
                if (ch < '0' || ch > '9') return false;
                var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{style}_{ch}.png");
                if (sp == null) return false;
                glyphs.Add((sp, intH, 0f, i == 0 ? 0.25f : 0.22f));
            }
            if (!string.IsNullOrEmpty(decPart))
            {
                glyphs.Add((dotSp, dotH, -intH * 0.26f, 0.28f));
                for (int i = 0; i < decPart.Length; i++)
                {
                    char ch = decPart[i];
                    if (ch < '0' || ch > '9') return false;
                    var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{style}_{ch}.png");
                    if (sp == null) return false;
                    glyphs.Add((sp, decH, -intH * 0.14f, i == 0 ? 0.26f : 0.22f));
                }
            }

            _lastBitmapMultKey = cacheKey;
            UiKit.ClearChildren(_liveMultBitmapRowRt);

            float totalW = 0f;
            var widths = new float[glyphs.Count];
            var overlaps = new float[glyphs.Count];
            for (int i = 0; i < glyphs.Count; i++)
            {
                var g = glyphs[i];
                float asp = g.sp.rect.height > 1f ? g.sp.rect.width / g.sp.rect.height : 0.70f;
                widths[i] = g.h * asp;
                overlaps[i] = i > 0 ? Mathf.Min(glyphs[i - 1].h, g.h) * g.ovFrac : 0f;
                totalW += widths[i] - overlaps[i];
            }

            float cursorX = -totalW * 0.5f;
            for (int i = 0; i < glyphs.Count; i++)
            {
                var g = glyphs[i];
                cursorX -= overlaps[i];
                var img = UiKit.CreateImage($"MG_{i}", _liveMultBitmapRowRt, Color.white);
                img.sprite = g.sp;
                img.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cursorX + widths[i] * 0.5f), _L.Px(g.dy), _L.Px(widths[i]), _L.Px(g.h));
                cursorX += widths[i];
            }
            return true;
        }

        public void HideMasterMultiplier()
        {
            _masterMultPunchT = 0f;
            _masterMultShockT = 0f;
            _masterMultFadeT = 0f;
            _comboRowTiltT = 0f;
            _displayedMultVal = 0.0;
            _targetMultVal = 0.0;
            _lastMultCombo = -1;
            _lastMultTotal = -1.0;
            _lastBitmapCombo = -1;
            _lastBitmapMultKey = null;
            if (_liveMultBitmapRowRt != null) _liveMultBitmapRowRt.gameObject.SetActive(false);
            if (_liveShockRingImg != null) _liveShockRingImg.gameObject.SetActive(false);
            if (_livePadRaysImg != null) _livePadRaysImg.gameObject.SetActive(false);
            if (_liveComboMilestoneImg != null) _liveComboMilestoneImg.gameObject.SetActive(false);
            if (_livePreviewCg != null) _livePreviewCg.alpha = 1f;
            if (_livePreviewRt != null)
            {
                _livePreviewRt.localScale = Vector3.one;
                if (_livePreviewRt.gameObject.activeSelf) _livePreviewRt.gameObject.SetActive(false);
            }
        }

        // ════════════ 数据刷新 ════════════

        public void RefreshStageHeader()
        {
            var st = _ctrl.Stage;
            string title = !string.IsNullOrEmpty(st.DisplayLabel)
                ? st.DisplayLabel
                : $"{st.Chapter}-{st.Index} {st.Name}";
            if (_ctrl.TotalWaves > 1) title += $" · {_ctrl.WaveIndex + 1}/{_ctrl.TotalWaves}波";

            if (_stageTitleText != null)
            {
                _stageTitleText.text = title;
                bool hasStar = _showStarTurnHud && _ctrl.Stage.StarTurnLimit > 0;
                float bannerW = BattleLayoutMetrics.StageBannerW;
                _L.SetCenter(_stageBannerRt, BattleLayoutMetrics.LogicW * 0.5f, _L.HeaderY, bannerW, BattleLayoutMetrics.StageBannerH);
                if (hasStar)
                {
                    _stageTitleText.alignment = TextAnchor.MiddleLeft;
                    _L.SetCenter((RectTransform)_stageTitleText.transform, BattleLayoutMetrics.LogicW * 0.5f - 66f, _L.HeaderY, 324f, 40f);
                }
                else
                {
                    _stageTitleText.alignment = TextAnchor.MiddleCenter;
                    _L.SetCenter((RectTransform)_stageTitleText.transform, BattleLayoutMetrics.LogicW * 0.5f, _L.HeaderY, 440f, 40f);
                }
                float textW750 = _stageTitleText.preferredWidth / _L.Scale;
                float maxW = hasStar ? 316f : 440f;
                float tScale = textW750 > maxW && textW750 > 1f ? maxW / textW750 : 1f;
                _stageTitleText.rectTransform.localScale = Vector3.one * tScale;
            }

            RefreshStarTurnChip();
            RefreshEnemyNamePlaque();
        }

        private void RefreshStarTurnChip()
        {
            if (_starTurnChipRt == null) return;
            int limit = _ctrl.Stage.StarTurnLimit;
            bool show = _showStarTurnHud && limit > 0;
            _starTurnChipRt.gameObject.SetActive(show);
            if (!show) return;

            int turn = Mathf.Max(0, _ctrl.TurnsUsed);
            var (star2, star3) = Formulas.StarTurnThresholds(limit);
            int filled = Formulas.StarsFromTurns(Mathf.Max(1, turn), limit);
            int paceRank = turn <= star3 ? 0 : (turn <= star2 ? 1 : 2);

            Color bg, rim, inner, textCol, mutedCol;
            if (paceRank == 0)
            {
                bg = UiTheme.Hex(0x18422C, 0.96f); rim = UiTheme.Hex(0x8EE4A4, 0.95f); inner = UiTheme.Hex(0xA8F0B8, 0.4f);
                textCol = UiTheme.Hex(0xF2FFF4); mutedCol = UiTheme.Hex(0xE8FFF0);
            }
            else if (paceRank == 1)
            {
                bg = UiTheme.Hex(0x5C3A12, 0.96f); rim = UiTheme.Hex(0xFFC46A, 0.95f); inner = UiTheme.Hex(0xFFDCA0, 0.4f);
                textCol = UiTheme.Hex(0xFFF4E4); mutedCol = UiTheme.Hex(0xFFF0D4);
            }
            else
            {
                bg = UiTheme.Hex(0x5A241C, 0.96f); rim = UiTheme.Hex(0xF09078, 0.95f); inner = UiTheme.Hex(0xF8B0A0, 0.4f);
                textCol = UiTheme.Hex(0xFFECE8); mutedCol = UiTheme.Hex(0xFFE6E0);
            }

            // 保持顶栏清透一体化，不再在青玉顶栏内硬套一层程序化亮绿矩形盒
            _starTurnPillImg.color = new Color(0f, 0f, 0f, 0f);
            _starTurnPrefix.color = mutedCol;
            _starTurnValue.color = textCol;
            _starTurnValue.text = $"{turn}/{star3}";

            if (_lastStarTurnFilled != filled)
            {
                _lastStarTurnFilled = filled;
                UiKit.ClearChildren(_starTurnStarsRt);
                var row = UiKit.CreateStarRow(_starTurnStarsRt, filled, 3, _L.Px(BattleLayoutMetrics.StageTurnStarSize), _L.Px(1.5f));
                UiKit.AnchorCenter(row, 0f, 0f, row.sizeDelta.x, row.sizeDelta.y);
            }

            float starW750 = 3f * BattleLayoutMetrics.StageTurnStarSize + 3f;
            float valW750 = _starTurnValue.preferredWidth / _L.Scale;
            float padX = BattleLayoutMetrics.StageTurnPillPadX;
            float innerW750 = starW750 + 6f + valW750;
            float pillW750 = innerW750 + padX * 2f;
            float pillH750 = BattleLayoutMetrics.StageTurnPillH;
            float pillCx = BattleLayoutMetrics.LogicW * 0.5f + BattleLayoutMetrics.StageBannerW * 0.5f - pillW750 * 0.5f - 10f;
            _L.SetCenter(_starTurnChipRt, pillCx, _L.HeaderY, pillW750, pillH750);

            float cursor = -pillW750 * 0.5f + padX;
            UiKit.AnchorCenter(_starTurnStarsRt, _L.Px(cursor + starW750 * 0.5f), 0f, _L.Px(starW750), _L.Px(pillH750));
            cursor += starW750 + 6f;
            _starTurnPrefix.gameObject.SetActive(false);
            UiKit.AnchorCenter((RectTransform)_starTurnValue.transform, _L.Px(cursor + valW750 * 0.5f), 0f, _L.Px(valW750 + 8f), _L.Px(pillH750));

            if (_lastStarTurnNumber > 0 && turn != _lastStarTurnNumber)
            {
                bool worsened = _lastStarTurnPaceRank >= 0 && paceRank > _lastStarTurnPaceRank;
                _host.StartCoroutine(PulseScaleRoutine(_starTurnChipRt, worsened ? 1.14f : 1.07f, 0.08f, 0.16f));
            }
            _lastStarTurnNumber = turn;
            _lastStarTurnPaceRank = paceRank;
        }

        private void RefreshEnemyNamePlaque()
        {
            if (_enemyNameText == null) return;
            var def = _ctrl.Enemy.Def;
            string tier = BattleLayoutMetrics.EnemyTierOf(def);
            string tag = tier == "boss" ? "首领·" : (tier == "miniBoss" ? "守关·" : (tier == "elite" ? "精英·" : ""));
            _enemyNameText.text = $"{tag}{def.Name}".Replace('・', '·');
            float leftEdge = _L.EnemyHpCenterX - _L.EnemyHpBarWidthVal * 0.5f + 44f;
            _L.SetCenter((RectTransform)_enemyNameText.transform, leftEdge + 88f, _L.EnemyNameY, 176f, BattleLayoutMetrics.EnemyNamePlaqueH);
            float tw = _enemyNameText.preferredWidth / _L.Scale;
            float sc = tw > 168f ? 168f / tw : 1f;
            _enemyNameText.rectTransform.localScale = Vector3.one * sc;

            _L.EnemyStatusIconX = _L.EnemyHpCenterX - _L.EnemyHpBarWidthVal * 0.5f + 16f;
            _L.EnemyStatusIconY = _L.SpriteZoneTop + 14f;
            if (_enemyStatusRowRt != null)
            {
                _L.SetBox(_enemyStatusRowRt, _L.EnemyStatusIconX, _L.EnemyStatusIconY - 12f, 260f, 34f);
            }
            if (_gateBarWrapRt != null)
            {
                _L.SetBox(_gateBarWrapRt, 36f, _L.SpriteZoneTop + 38f, BattleLayoutMetrics.LogicW - 72f, 52f);
            }
        }

        public void RefreshEnemy(bool switchWave)
        {
            var enemy = _ctrl.Enemy;
            var def = enemy.Def;
            string tier = BattleLayoutMetrics.EnemyTierOf(def);
            float zoneH = Mathf.Max(40f, _L.SpriteZoneBottom - _L.SpriteZoneTop);

            if (_arenaStage != null)
            {
                if (_enemyContainerRt != null) _enemyContainerRt.gameObject.SetActive(false);
                _arenaStage.RefreshEnemyRig(switchWave);
                _enemyBaseSpriteH = _arenaStage.EnemyRig != null ? _arenaStage.EnemyRig.DisplayHeight750 : 240f;
                SyncEnemySideHudPos();
            }
            else
            {
                string enemyPath = AssetLoader.EnemyImagePath(def.Id, def.Image);
                var sp = AssetLoader.LoadSpriteSync(enemyPath, battleScoped: true);
                if (sp != null) ApplyEnemySprite(sp, tier, zoneH);
                else
                {
                    if (_enemySpriteImg != null) _enemySpriteImg.sprite = UiSprites.TransparentSprite;
                    ApplyEnemyDisplayHeight(Mathf.Min(BattleLayoutMetrics.EnemyTargetHeight(tier), zoneH));
                    AssetLoader.LoadSpriteAsync(enemyPath, loaded =>
                    {
                        if (loaded != null && _enemySpriteImg != null)
                        {
                            ApplyEnemySprite(loaded, tier, zoneH);
                            var fader = _enemySpriteImg.GetComponent<UiKit.AsyncSpriteFade>() ?? _enemySpriteImg.gameObject.AddComponent<UiKit.AsyncSpriteFade>();
                            fader.BeginFade(_enemySpriteImg, 1f, 0.16f);
                        }
                    }, battleScoped: true);
                }

                if (!switchWave && _enemyContainerRt != null)
                {
                    var cg = _enemyContainerRt.GetComponent<CanvasGroup>();
                    if (cg != null) cg.alpha = 1f;
                    _enemyContainerRt.localScale = Vector3.one;
                }
            }

            _trackedEnemyUnit = enemy;
            _enemyHealBandAllowed = false;
            float ratio = enemy.MaxHp > 0 ? (float)enemy.Hp / enemy.MaxHp : 0f;
            _enemyTarget = ratio;
            _enemyShown = ratio;
            _enemyWhite = ratio;
            _enemyWhiteDelayLeft = 0f;

            RefreshEnemyPhaseTicks();
            RefreshEnemyElementTags(def.Element);
            RefreshStageHeader();
            RefreshEnemyHp(snap: true);
            RefreshEnemyCd();
            RefreshStatusIcons();
        }

        private void ApplyEnemySprite(Sprite sp, string tier, float zoneH)
        {
            _enemySpriteImg.sprite = sp;
            _enemySpriteImg.color = Color.white;
            float texW = Mathf.Max(1f, sp.rect.width);
            float texH = Mathf.Max(1f, sp.rect.height);
            // 严控立绘高度在 [SpriteZoneTop, SpriteZoneBottom] 纯净舞台内（留 8px 上下呼吸边距），绝不越界压名匾或血条
            float availH = Mathf.Max(120f, zoneH - 8f);
            float targetH = Mathf.Min(BattleLayoutMetrics.EnemyTargetHeight(tier), availH);
            float maxW = Mathf.Min(BattleLayoutMetrics.EnemyMaxWidth(tier), 420f);
            float s = targetH / texH;
            if (texW * s > maxW) s = maxW / texW;
            if (texH * s > availH) s = availH / texH;
            float dispW = texW * s;
            float dispH = texH * s;
            _enemySpriteRt.sizeDelta = new Vector2(_L.Px(dispW), _L.Px(dispH));
            if (_enemyShadowRt != null)
            {
                float sw = Mathf.Clamp(dispW * 0.72f, 130f, 290f);
                float sh = Mathf.Clamp(sw * 0.17f, 22f, 44f);
                UiKit.AnchorCenter(_enemyShadowRt, 0f, -_L.Px(dispH * 0.46f), _L.Px(sw), _L.Px(sh));
            }
            ApplyEnemyDisplayHeight(dispH);
        }

        private void ApplyEnemyDisplayHeight(float dispH)
        {
            _enemyBaseSpriteH = Mathf.Max(120f, dispH);
            float zoneH = Mathf.Max(120f, _L.SpriteZoneBottom - _L.SpriteZoneTop);
            // 宽屏/长屏下脚底平稳落于名匾正上方舞台（偏下 60% 黄金重心），标准屏垂直居中
            float extra = Mathf.Max(0f, zoneH - _enemyBaseSpriteH);
            _L.EnemyCenterY = _L.SpriteZoneTop + extra * 0.62f + _enemyBaseSpriteH * 0.5f;
            if (_enemyContainerRt != null)
            {
                _L.SetCenter(_enemyContainerRt, _L.EnemyCenterX, _L.EnemyCenterY, 10f, 10f);
            }
            SyncEnemySideHudPos();
        }

        private void SyncEnemySideHudPos()
        {
            if (_arenaStage != null)
            {
                // 怪物属性微珠内嵌于敌方血条左端，倒计时内嵌右端——怪物头顶上方 100% 清爽无任何悬浮程序化盒！
                _L.EnemyTagX = _enemyHpBarLeft750 + 24f;
                _L.EnemyTagY = _L.EnemyHpBarY + _L.EnemyHpBarHeightVal * 0.5f;
                _L.EnemyCdX = _L.EnemyHpCenterX + _L.EnemyHpBarWidthVal * 0.5f - 52f;
                _L.EnemyCdY = _L.EnemyHpBarY + _L.EnemyHpBarHeightVal * 0.5f;
            }
            else
            {
                float y = _L.EnemyCenterY;
                _L.EnemyTagY = y;
                _L.EnemyCdY = y;
            }
            if (_enemyElementRowRt != null) _L.SetCenter(_enemyElementRowRt, _L.EnemyTagX, _L.EnemyTagY, 28f, 28f);
            if (_enemyCdBadgeRt != null) _L.SetCenter(_enemyCdBadgeRt, _L.EnemyCdX, _L.EnemyCdY, 96f, 32f);
            if (_stunHaloRt != null) _L.SetCenter(_stunHaloRt, _L.EnemyCenterX, _L.EnemyCenterY - _enemyBaseSpriteH * 0.44f, 150f, 40f);
        }

        private void RefreshEnemyPhaseTicks()
        {
            if (_enemyPhaseTickRoot == null) return;
            UiKit.ClearChildren(_enemyPhaseTickRoot);
            var phases = _ctrl.Enemy.Def.Phases;
            float curRatio = _ctrl.Enemy.MaxHp > 0 ? (float)_ctrl.Enemy.Hp / _ctrl.Enemy.MaxHp : 0f;
            bool drew50Lock = false;
            if (_ctrl.BossSuperResolveArmed)
            {
                drew50Lock = true;
                var lockLine = UiKit.CreateImage("SuperResolve50Line", _enemyPhaseTickRoot, UiTheme.Hex(0xFFE066, 0.98f));
                var lrt = (RectTransform)lockLine.transform;
                lrt.anchorMin = new Vector2(0f, 0f);
                lrt.anchorMax = new Vector2(0f, 1f);
                lrt.pivot = new Vector2(0.5f, 0.5f);
                lrt.anchoredPosition = new Vector2(_enemyHpInnerW * 0.5f, 0f);
                lrt.sizeDelta = new Vector2(_L.Px(5f), 0f);

                var diamond = UiKit.CreateImage("SuperResolve50Gem", _enemyPhaseTickRoot, UiTheme.Hex(0xFFF3B0));
                diamond.sprite = UiSprites.Circle(UiTheme.Hex(0xFFF099), UiTheme.Hex(0x7A3C00), 2.0f, 40);
                var drt = (RectTransform)diamond.transform;
                drt.anchorMin = new Vector2(0f, 0.5f);
                drt.anchorMax = new Vector2(0f, 0.5f);
                drt.pivot = new Vector2(0.5f, 0.5f);
                drt.anchoredPosition = new Vector2(_enemyHpInnerW * 0.5f, 0f);
                float gSz = _L.Px(14f);
                drt.sizeDelta = new Vector2(gSz, gSz);
            }
            if (phases == null || phases.Count == 0) return;
            for (int i = 0; i < phases.Count; i++)
            {
                float m = (float)phases[i].HpThreshold;
                if (m <= 0.01f || m >= 0.99f) continue;
                if (drew50Lock && Mathf.Abs(m - 0.50f) < 0.03f) continue;
                bool passed = curRatio <= m;
                var tick = UiKit.CreateImage($"PhaseTick_{i}", _enemyPhaseTickRoot,
                    passed ? UiTheme.Hex(0x6B5320, 0.55f) : UiTheme.Hex(0xFFD451, 0.95f));
                var trt = (RectTransform)tick.transform;
                trt.anchorMin = new Vector2(0f, 0f);
                trt.anchorMax = new Vector2(0f, 1f);
                trt.pivot = new Vector2(0.5f, 0.5f);
                trt.anchoredPosition = new Vector2(_enemyHpInnerW * m, 0f);
                trt.sizeDelta = new Vector2(_L.Px(3f), 0f);
            }
        }

        public void ShowRouteGuideBanner(string summaryText)
        {
            if (_routeBannerRt == null || _routeBannerText == null) return;
            if (string.IsNullOrEmpty(summaryText))
            {
                _routeBannerRt.gameObject.SetActive(false);
                return;
            }
            _routeBannerText.text = summaryText;
            _routeBannerRt.gameObject.SetActive(true);
            _routeBannerRt.SetAsLastSibling();
        }

        public void HideRouteGuideBanner()
        {
            if (_routeBannerRt != null) _routeBannerRt.gameObject.SetActive(false);
        }

        private void RefreshEnemyElementTags(string element)
        {
            if (_enemyElementRowRt != null)
            {
                UiKit.ClearChildren(_enemyElementRowRt);
                float orbSz = _L.Px(26f);
                _enemyElementRowRt.sizeDelta = new Vector2(orbSz, orbSz);
                var orb = UiKit.CreateSpriteImage("EnemyElOrb", _enemyElementRowRt, AssetLoader.OrbImagePath(element), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)orb.transform, 0f, 0f, orbSz, orbSz);
            }

            // 同步更新血条下方无框敌情微行的「弱点珠↑ / 抵抗珠↓」，零记忆成本读懂五行克制！
            var db = BalanceDatabase.Instance;
            string weakEl = db.CounterElementOf(element);
            string resistEl = db.ResistedElementOf(element);
            if (_enemyWeakOrbImg != null)
            {
                var wsp = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(weakEl));
                _enemyWeakOrbImg.sprite = wsp;
                _enemyWeakOrbImg.gameObject.SetActive(wsp != null);
            }
            if (_enemyResistOrbImg != null)
            {
                var rsp = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(resistEl));
                _enemyResistOrbImg.sprite = rsp;
                _enemyResistOrbImg.gameObject.SetActive(rsp != null);
            }
            LayoutEnemyTacticalStrip();
            OnEnemyTargetChanged?.Invoke();
        }

        public void SetEnemyTacticalStripSuppressed(bool suppressed)
        {
            if (_suppressTacticalStrip == suppressed) return;
            _suppressTacticalStrip = suppressed;
            LayoutEnemyTacticalStrip();
        }

        private void LayoutEnemyTacticalStrip()
        {
            if (_enemyTacticalStripRt == null) return;
            var enemy = _ctrl?.Enemy;
            bool alive = !_suppressTacticalStrip && enemy != null && enemy.Hp > 0;
            _enemyTacticalStripRt.gameObject.SetActive(alive);
            if (!alive) return;

            float rowH = _L.Px(30f);
            float orbSz = _L.Px(24f);
            float gTight = _L.Px(2f);
            float gGroup = _L.Px(10f);
            float gSep = _L.Px(5f);

            float wWeakLbl = _enemyWeakLbl != null ? _enemyWeakLbl.preferredWidth : 0f;
            float wWeakArr = _enemyWeakArrow != null ? _enemyWeakArrow.preferredWidth : 0f;
            float wResLbl = _enemyResistLbl != null ? _enemyResistLbl.preferredWidth : 0f;
            float wResArr = _enemyResistArrow != null ? _enemyResistArrow.preferredWidth : 0f;
            float wSep = _enemyTacticalSep != null ? _enemyTacticalSep.preferredWidth : 0f;
            bool showCd = _enemyCdBadgeRt != null && _enemyCdBadgeRt.gameObject.activeSelf && _enemyCdText != null && !string.IsNullOrEmpty(_enemyCdText.text);
            float wCd = showCd ? _enemyCdText.preferredWidth : 0f;

            if (_enemyTacticalSep != null) _enemyTacticalSep.gameObject.SetActive(showCd);

            float totalW = wWeakLbl + gTight + orbSz + gTight + wWeakArr
                + gGroup
                + wResLbl + gTight + orbSz + gTight + wResArr
                + (showCd ? (gSep + wSep + gSep + wCd) : 0f);

            float stripW = Mathf.Max(_L.Px(150f), totalW + _L.Px(8f));
            _enemyTacticalStripRt.sizeDelta = new Vector2(stripW, rowH);

            // 从右向左贴齐布局（pivot = (1, 0.5)，因此 x=0 即右缘，负 X 向左排布，绝不越出右屏边界！）
            float cursorX = -_L.Px(4f);
            if (showCd)
            {
                PlaceStripChild(_enemyCdBadgeRt, cursorX - wCd * 0.5f, wCd + _L.Px(4f), rowH);
                cursorX -= wCd + gSep;
                if (_enemyTacticalSep != null)
                {
                    PlaceStripChild((RectTransform)_enemyTacticalSep.transform, cursorX - wSep * 0.5f, wSep + _L.Px(2f), rowH);
                    cursorX -= wSep + gSep;
                }
            }
            if (_enemyResistArrow != null)
            {
                PlaceStripChild((RectTransform)_enemyResistArrow.transform, cursorX - wResArr * 0.5f, wResArr + _L.Px(2f), rowH);
                cursorX -= wResArr + gTight;
            }
            if (_enemyResistOrbImg != null)
            {
                PlaceStripChild((RectTransform)_enemyResistOrbImg.transform, cursorX - orbSz * 0.5f, orbSz, orbSz);
                cursorX -= orbSz + gTight;
            }
            if (_enemyResistLbl != null)
            {
                PlaceStripChild((RectTransform)_enemyResistLbl.transform, cursorX - wResLbl * 0.5f, wResLbl + _L.Px(2f), rowH);
                cursorX -= wResLbl + gGroup;
            }
            if (_enemyWeakArrow != null)
            {
                PlaceStripChild((RectTransform)_enemyWeakArrow.transform, cursorX - wWeakArr * 0.5f, wWeakArr + _L.Px(2f), rowH);
                cursorX -= wWeakArr + gTight;
            }
            if (_enemyWeakOrbImg != null)
            {
                PlaceStripChild((RectTransform)_enemyWeakOrbImg.transform, cursorX - orbSz * 0.5f, orbSz, orbSz);
                cursorX -= orbSz + gTight;
            }
            if (_enemyWeakLbl != null)
            {
                PlaceStripChild((RectTransform)_enemyWeakLbl.transform, cursorX - wWeakLbl * 0.5f, wWeakLbl + _L.Px(2f), rowH);
            }
        }

        private static void PlaceStripChild(RectTransform rt, float xFromRightEdge, float w, float h)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(1f, 0.5f);
            rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(xFromRightEdge, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>多目标波次中当技能击杀原目标瞬间，先将顶部血条清晰清零至 0，再由调用方切换至下一目标，杜绝残血怪突然涨回满血的错觉。</summary>
        public void ShowEnemyKilledZeroHp(EnemyUnit killedEnemy)
        {
            if (killedEnemy == null) return;
            _trackedEnemyUnit = killedEnemy;
            _enemyHealBandAllowed = false;
            if (_enemyHpText != null) _enemyHpText.text = $"0 / {killedEnemy.MaxHp}";
            if (0f < _enemyWhite && _enemyWhiteDelayLeft <= 0f) _enemyWhiteDelayLeft = BattleLayoutMetrics.AnimHpWhiteDelay;
            _enemyTarget = 0f;
        }

        public void RefreshEnemyHp(bool snap = false)
        {
            var enemy = _ctrl.Enemy;
            // 纵深兜底：一旦顶部血条绑定的敌怪对象已切换（例如多目标击杀自动切目标），强制瞬切并同步名匾，绝不允许跨怪播放「绿条涨血」补间！
            bool switchedEnemy = _trackedEnemyUnit != null && !ReferenceEquals(_trackedEnemyUnit, enemy);
            if (switchedEnemy)
            {
                _trackedEnemyUnit = enemy;
                _enemyHealBandAllowed = false;
                snap = true;
                RefreshEnemyNamePlaque();
                if (enemy?.Def != null) RefreshEnemyElementTags(enemy.Def.Element);
                RefreshEnemyCd();
            }
            else if (_trackedEnemyUnit == null)
            {
                _trackedEnemyUnit = enemy;
            }

            float ratio = enemy.MaxHp > 0 ? Mathf.Clamp01((float)enemy.Hp / enemy.MaxHp) : 0f;
            if (_enemyHpText != null) _enemyHpText.text = $"{enemy.Hp} / {enemy.MaxHp}";
            if (snap)
            {
                _enemyHealBandAllowed = false;
                _enemyTarget = _enemyShown = _enemyWhite = ratio;
                _enemyWhiteDelayLeft = 0f;
            }
            else
            {
                if (ratio <= _enemyShown + 0.001f) _enemyHealBandAllowed = false;
                // 每次新扣血都刷新白条停留计时器，让「打一下掉一块、再打一下再掉一块」的累计阶梯白条清晰可见！
                bool tookNewChunk = ratio < _enemyTarget - 0.0005f;
                if (tookNewChunk || (ratio < _enemyWhite && _enemyWhiteDelayLeft <= 0f))
                {
                    _enemyWhiteDelayLeft = BattleLayoutMetrics.AnimHpWhiteDelay;
                }
                if (tookNewChunk && _enemyHpText != null && _host != null)
                {
                    _host.StartCoroutine(PulseScaleRoutine(_enemyHpText.rectTransform, 1.12f, 0.04f, 0.12f));
                }
                _enemyTarget = ratio;
            }
            RefreshEnemyPhaseTicks();
        }

        public void RefreshEnemyCd()
        {
            if (_enemyCdBadgeRt == null || _enemyCdText == null) return;
            var enemy = _ctrl.Enemy;
            if (enemy.Hp <= 0)
            {
                _enemyCdBadgeRt.gameObject.SetActive(false);
                LayoutEnemyTacticalStrip();
                return;
            }
            string label;
            bool urgent = false;
            if (enemy.Charging != null)
            {
                label = $"蓄力×{enemy.Charging.Mult:0.#}";
                urgent = true;
                _enemyCdText.color = UiTheme.Hex(0xFF8C64);
                _host.StartCoroutine(PulseScaleRoutine(_enemyCdBadgeRt, 1.16f, 0.08f, BattleLayoutMetrics.AnimChargeWarn));
            }
            else
            {
                int nextSkillTurns = NextEnemySkillTurns();
                if (enemy.AttackCountdown > 1) label = $"{enemy.AttackCountdown}回合攻";
                else if (nextSkillTurns == 0) { label = "将放技"; urgent = true; }
                else if (nextSkillTurns > 0) label = $"{nextSkillTurns}回技";
                else { label = "每回攻"; urgent = true; }
                _enemyCdText.color = urgent ? UiTheme.Hex(0xFFAE68) : UiTheme.Hex(0xFFF0B8);
            }
            if (enemy.DmgReduction > 0.001) label += $" 减{Math.Round(enemy.DmgReduction * 100)}%";
            _enemyCdBadgeRt.gameObject.SetActive(true);
            _enemyCdText.text = label;
            LayoutEnemyTacticalStrip();
        }

        private int NextEnemySkillTurns()
        {
            var e = _ctrl.Enemy;
            if (e.SkillCds == null || e.SkillCds.Count == 0 || e.SkillIds == null) return -1;
            int minCd = int.MaxValue;
            int count = Math.Min(e.SkillCds.Count, e.SkillIds.Count);
            for (int i = 0; i < count; i++)
            {
                int cd = e.SkillCds[i];
                if (cd <= 0 && !_ctrl.CanEnemySkillFire(e.SkillIds[i])) continue;
                if (cd < minCd) minCd = cd;
            }
            return minCd == int.MaxValue ? -1 : Mathf.Max(0, minCd);
        }

        public void RefreshHeroHp(bool snap = false)
        {
            float ratio = _ctrl.HeroMaxHp > 0 ? Mathf.Clamp01((float)_ctrl.HeroHp / _ctrl.HeroMaxHp) : 0f;
            RefreshHeroHpText();
            if (snap)
            {
                _heroTarget = _heroShown = _heroWhite = ratio;
                _heroWhiteDelayLeft = 0f;
            }
            else
            {
                if (ratio < _heroWhite && _heroWhiteDelayLeft <= 0f) _heroWhiteDelayLeft = BattleLayoutMetrics.AnimHpWhiteDelay;
                _heroTarget = ratio;
            }
        }

        public void SnapHpBarsToModel()
        {
            RefreshEnemyHp(snap: true);
            RefreshHeroHp(snap: true);
            ApplyHpBarVisuals(_enemyHpWhiteRt, _enemyHpHealBandRt, _enemyHpMainRt, _enemyHpMainImg, _enemyHpSheenRt, _enemyHpInnerW, _enemyShown, _enemyWhite, _enemyTarget, true);
            ApplyHpBarVisuals(_heroHpWhiteRt, _heroHpHealBandRt, _heroHpMainRt, _heroHpMainImg, _heroHpSheenRt, _heroHpInnerW, _heroShown, _heroWhite, _heroTarget, false);
        }

        /// <summary>返回当前英雄血条填充末端在 750 设计坐标下的位置（供心珠导流直飞血条）。</summary>
        public Vector2 GetHeroHpFillEdge750()
        {
            float insetX = Mathf.Min(_heroHpBarWidth750 * 0.14f, _L.HeroHpBarHeightVal * 0.72f);
            float innerW750 = Mathf.Max(60f, _heroHpBarWidth750 - insetX * 2f);
            float ratio = _ctrl.HeroMaxHp > 0 ? Mathf.Clamp01((float)_ctrl.HeroHp / _ctrl.HeroMaxHp) : 0f;
            float x = _heroHpBarLeft750 + insetX + innerW750 * Mathf.Clamp(ratio, 0.10f, 0.96f);
            float y = _L.HeroBarY + _L.HeroHpBarHeightVal * 0.5f;
            return new Vector2(x, y);
        }

        /// <summary>在英雄血条上触发完整翠玉回血视觉：预告涨血带 + 流光横扫 + 血条外晕 + 翠绿数字跳动 + 沿血条上升「+」十字圣光。</summary>
        public void PlayHeroHealFx(int healedAmount, BattleFxController fx)
        {
            float oldRatio = _heroShown;
            RefreshHeroHp(snap: false);
            float newRatio = _heroTarget;

            _heroHealWaveT = 0f;
            if (_heroHpText != null)
            {
                _host.StartCoroutine(PulseScaleRoutine(_heroHpText.rectTransform, 1.24f, 0.06f, 0.30f));
                _host.StartCoroutine(FlashTextColorRoutine(_heroHpText, UiTheme.Hex(0x98FFBE), 0.42f));
            }
            if (fx != null)
            {
                float insetX = Mathf.Min(_heroHpBarWidth750 * 0.14f, _L.HeroHpBarHeightVal * 0.72f);
                float innerW750 = Mathf.Max(60f, _heroHpBarWidth750 - insetX * 2f);
                float startX = _heroHpBarLeft750 + insetX + innerW750 * Mathf.Clamp01(oldRatio);
                float endX = _heroHpBarLeft750 + insetX + innerW750 * Mathf.Clamp01(Mathf.Max(newRatio, oldRatio + 0.12f));
                fx.SpawnHpBarHealBurst(startX, endX, _L.HeroBarY + _L.HeroHpBarHeightVal * 0.5f, healedAmount, isHero: true);
            }
        }

        /// <summary>在敌方血条上触发同类翠玉回血涌升特效，保持敌我治疗视觉语言统一。</summary>
        public void PlayEnemyHealFx(int healedAmount, BattleFxController fx)
        {
            float oldRatio = _enemyShown;
            _enemyHealBandAllowed = healedAmount > 0;
            RefreshEnemyHp(snap: false);
            float newRatio = _enemyTarget;

            _enemyHealWaveT = 0f;
            if (_enemyHpText != null)
            {
                _host.StartCoroutine(PulseScaleRoutine(_enemyHpText.rectTransform, 1.20f, 0.06f, 0.28f));
                _host.StartCoroutine(FlashTextColorRoutine(_enemyHpText, UiTheme.Hex(0x98FFBE), 0.38f));
            }
            if (fx != null)
            {
                float insetX = Mathf.Min(_enemyHpBarWidth750 * 0.14f, _L.EnemyHpBarHeightVal * 0.68f);
                float innerW750 = Mathf.Max(60f, _enemyHpBarWidth750 - insetX * 2f);
                float startX = _enemyHpBarLeft750 + insetX + innerW750 * Mathf.Clamp01(oldRatio);
                float endX = _enemyHpBarLeft750 + insetX + innerW750 * Mathf.Clamp01(Mathf.Max(newRatio, oldRatio + 0.12f));
                fx.SpawnHpBarHealBurst(startX, endX, _L.EnemyHpBarY + _L.EnemyHpBarHeightVal * 0.5f, healedAmount, isHero: false);
            }
        }

        private void RefreshHeroHpText()
        {
            if (_heroHpText != null) _heroHpText.text = $"{_ctrl.HeroHp} / {_ctrl.HeroMaxHp}";
            int sh = _ctrl.Shield;
            if (_shieldBadgeRt != null)
            {
                _shieldBadgeRt.gameObject.SetActive(sh > 0);
                if (sh > 0 && _shieldText != null)
                {
                    _shieldText.text = $"+{sh}";
                    float tw750 = _shieldText.preferredWidth / _L.Scale;
                    float dynW = Mathf.Clamp(40f + tw750 + 12f, 104f, 168f);
                    float insetX = Mathf.Max(36f, _heroHpBarWidth750 * 0.145f);
                    float fillRight = _heroHpBarLeft750 + _heroHpBarWidth750 - insetX;
                    _L.SetCenter(_shieldBadgeRt, fillRight - dynW * 0.5f - 4f, _L.HeroBarY + _L.HeroHpBarHeightVal * 0.5f, dynW, 34f);
                }
            }
            if (_heroHpShieldBandRt != null)
            {
                bool showSh = sh > 0 && _ctrl.HeroMaxHp > 0;
                _heroHpShieldBandRt.gameObject.SetActive(showSh);
                if (showSh)
                {
                    float shRatio = Mathf.Clamp((float)sh / _ctrl.HeroMaxHp, 0.08f, 1.0f);
                    _heroHpShieldBandRt.sizeDelta = new Vector2(_heroHpInnerW * shRatio, _heroHpShieldBandRt.sizeDelta.y);
                }
            }
        }

        public void SetGateShortfall(List<GateUnmet> unmet)
        {
            _shortfall = unmet ?? new List<GateUnmet>();
            RefreshStatusIcons();
        }

        public void RefreshStatusIcons()
        {
            if (_enemyStatusRowRt == null || _teamStatusRowRt == null) return;
            UiKit.ClearChildren(_enemyStatusRowRt);
            UiKit.ClearChildren(_teamStatusRowRt);
            _statusIconMap.Clear();

            var statuses = _ctrl.Statuses.All;
            float eCursor = 0f;
            float tCursor = 0f;

            // Milestone 8: 首领二阶段晶体护盾 / 破盾易伤徽标优先置于敌方状态行最左侧
            if (_ctrl.BossCrystalShields > 0)
            {
                var shRt = CreateEnemyStatusBadge(_enemyStatusRowRt, "盾", UiTheme.Hex(0x70ECFF), debuff: false, turns: _ctrl.BossCrystalShields);
                shRt.anchoredPosition = new Vector2(eCursor + shRt.sizeDelta.x * 0.5f, 0f);
                eCursor += shRt.sizeDelta.x + _L.Px(8f);
                _statusIconMap["enemy:crystalShield"] = shRt;
            }
            else if (_ctrl.BossShieldExposed)
            {
                var expRt = CreateEnemyStatusBadge(_enemyStatusRowRt, "脆", UiTheme.Hex(0xFF9D5C), debuff: true, turns: 1);
                expRt.anchoredPosition = new Vector2(eCursor + expRt.sizeDelta.x * 0.5f, 0f);
                eCursor += expRt.sizeDelta.x + _L.Px(8f);
                _statusIconMap["enemy:shieldExposed"] = expRt;
            }
            var gateLines = new List<string>();
            for (int i = 0; i < _shortfall.Count; i++)
            {
                var u = _shortfall[i];
                gateLines.Add(u.Kind == "elementGate"
                    ? $"五行阵盾未破！首消需 {u.Need} 种属性（本次 {u.Actual}）"
                    : $"连锁盾未破！首消需 {u.Need} 连（本次 {u.Actual}）");
            }

            // 先排增益再排减益
            var teamList = new List<StatusInstance>();
            for (int i = 0; i < statuses.Count; i++)
            {
                var s = statuses[i];
                if (s.Owner == "enemy")
                {
                    if (TryEnemyIconStyle(s.Kind, out string glyph, out Color col, out bool debuff))
                    {
                        var rt = CreateEnemyStatusBadge(_enemyStatusRowRt, glyph, col, debuff, s.TurnsLeft);
                        rt.anchoredPosition = new Vector2(eCursor + rt.sizeDelta.x * 0.5f, 0f);
                        eCursor += rt.sizeDelta.x + _L.Px(8f);
                        _statusIconMap[$"enemy:{s.Kind}"] = rt;
                    }
                    string gateTxt = GateConditionText(s);
                    if (!string.IsNullOrEmpty(gateTxt)) gateLines.Add(gateTxt);
                }
                else if (s.Owner == "team" && s.Kind != "shield")
                {
                    teamList.Add(s);
                }
            }

            teamList.Sort((a, b) => IsTeamDebuff(a.Kind).CompareTo(IsTeamDebuff(b.Kind)));
            for (int i = 0; i < teamList.Count; i++)
            {
                var s = teamList[i];
                if (!TryTeamPillStyle(s, out string glyph, out string text, out Color col, out bool debuff)) continue;
                var rt = CreateTeamStatusPill(_teamStatusRowRt, glyph, text, col, debuff, s.TurnsLeft);
                rt.anchoredPosition = new Vector2(tCursor + rt.sizeDelta.x * 0.5f, 0f);
                tCursor += rt.sizeDelta.x + _L.Px(8f);
                _statusIconMap[$"team:{s.Kind}"] = rt;
            }

            if (_gateBarWrapRt != null && _gateBarText != null)
            {
                bool hasGate = gateLines.Count > 0;
                _gateBarWrapRt.gameObject.SetActive(hasGate);
                if (hasGate)
                {
                    _gateBarText.text = string.Join("\n", gateLines);
                    float gateH750 = Mathf.Clamp(34f + gateLines.Count * 26f, 48f, 108f);
                    _L.SetBox(_gateBarWrapRt, 36f, _L.SpriteZoneTop + 4f, BattleLayoutMetrics.LogicW - 72f, gateH750);
                }
            }
            if (_stunHaloRt != null)
            {
                // 有 Style A 舞台时，眩晕星环与漫画螺旋由舞台内怪物头顶显性表情统一承接，避免重复双绘
                _stunHaloRt.gameObject.SetActive(_arenaStage == null && _ctrl.Enemy.Hp > 0 && _ctrl.Statuses.IsStunned("enemy"));
            }
            if (_heroHealBlockRt != null)
            {
                _heroHealBlockRt.gameObject.SetActive(_ctrl.Statuses.Get("team", "healBlock") != null);
            }
            _arenaStage?.SyncStatuses(_ctrl.Statuses, _ctrl.Enemy, _ctrl.HeroMaxHp);
        }

        private RectTransform CreateEnemyStatusBadge(Transform parent, string glyph, Color color, bool debuff, int? turns)
        {
            float sz = _L.Px(50f);
            var bg = UiKit.CreateRoundedPanel("EStat", parent, UiTheme.Hex(0x1A120C, 0.94f),
                debuff ? UiTheme.Hex(0xE070FF) : color, 12, 2.6f);
            var rt = (RectTransform)bg.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(sz, sz);

            var gTxt = UiKit.CreateText("G", rt, glyph, _L.FontPx(24.8f), color, TextAnchor.UpperLeft, bold: true);
            UiKit.Stretch((RectTransform)gTxt.transform, 8, 12, 12, 4);
            UiKit.AddOutline(gTxt, UiTheme.Hex(0x1A120C), 1.5f);

            if (turns.HasValue)
            {
                var tTxt = UiKit.CreateText("T", rt, turns.Value.ToString(), _L.FontPx(21f),
                    UiTheme.Hex(0xFFF6E0), TextAnchor.LowerRight, bold: true);
                UiKit.Stretch((RectTransform)tTxt.transform, 10, 2, 6, 8);
                UiKit.AddOutline(tTxt, UiTheme.Hex(0x1A120C), 1.5f);
            }
            return rt;
        }

        private RectTransform CreateTeamStatusPill(Transform parent, string glyph, string text, Color color, bool debuff, int? turns)
        {
            float h = _L.Px(38f);
            float padL = _L.Px(8f);
            float padR = _L.Px(10f);
            float gap = _L.Px(6f);

            Color fillCol = debuff ? UiTheme.Hex(0x2A1230, 0.94f) : UiTheme.Hex(0x11262E, 0.94f);
            Color rimCol = debuff ? UiTheme.Hex(0xE07CFF, 0.95f) : UiTheme.Hex(0xE6C272, 0.95f);
            var bg = UiKit.CreatePill("TStat", parent, fillCol, rimCol, 2.0f);
            var rt = (RectTransform)bg.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            // 左端语义圆徽（单字图标）
            float badgeSz = _L.Px(26f);
            var gBadge = UiKit.CreateImage("GlyphCircle", rt, Color.white);
            gBadge.sprite = UiSprites.Circle(debuff ? UiTheme.Hex(0x6B288A, 0.96f) : UiTheme.Hex(0x284C3C, 0.96f),
                debuff ? UiTheme.Hex(0xE89EFF) : color, 1.4f, 40);
            var gRt = (RectTransform)gBadge.transform;
            gRt.anchorMin = gRt.anchorMax = new Vector2(0f, 0.5f);
            gRt.pivot = new Vector2(0f, 0.5f);
            gRt.anchoredPosition = new Vector2(padL, 0f);
            gRt.sizeDelta = new Vector2(badgeSz, badgeSz);
            var gTxt = UiKit.CreateText("G", gRt, glyph, _L.FontPx(21f), debuff ? UiTheme.Hex(0xFFE4FF) : color, TextAnchor.MiddleCenter, bold: true);
            gTxt.resizeTextForBestFit = true;
            gTxt.resizeTextMinSize = 20;
            gTxt.resizeTextMaxSize = _L.FontPx(21f);
            UiKit.Stretch((RectTransform)gTxt.transform);

            // 中部效果文案
            var lbl = UiKit.CreateText("Lbl", rt, text, _L.FontPx(21f),
                debuff ? UiTheme.Hex(0xFFDDFD) : UiTheme.Hex(0xFFF6DF), TextAnchor.MiddleLeft, bold: true);
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(lbl, UiTheme.Hex(0x0B1418), 1.4f);
            float lblW = lbl.preferredWidth;
            var lrt = (RectTransform)lbl.transform;
            lrt.anchorMin = lrt.anchorMax = new Vector2(0f, 0.5f);
            lrt.pivot = new Vector2(0f, 0.5f);
            lrt.anchoredPosition = new Vector2(padL + badgeSz + gap, 0f);
            lrt.sizeDelta = new Vector2(lblW + 4f, h);

            float totalW = padL + badgeSz + gap + lblW + padR;

            // 右端独立回合微胶囊（彻底告别「伤害×1.45 2」数字黏连！）
            if (turns.HasValue)
            {
                var turnPill = UiKit.CreatePill("TurnChip", rt,
                    debuff ? UiTheme.Hex(0x4D1B63, 0.96f) : UiTheme.Hex(0x2D4E42, 0.96f),
                    debuff ? UiTheme.Hex(0xE09EFF, 0.85f) : UiTheme.Hex(0x98F0CC, 0.85f), 1.2f);
                var trt = (RectTransform)turnPill.transform;
                var tTxt = UiKit.CreateText("T", trt, $"{turns.Value}回", _L.FontPx(21f),
                    debuff ? UiTheme.Hex(0xFFE6FF) : UiTheme.Hex(0xDCFFF2), TextAnchor.MiddleCenter, bold: true);
                tTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                float chipW = Mathf.Max(_L.Px(46f), tTxt.preferredWidth + _L.Px(14f));
                trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
                trt.pivot = new Vector2(0f, 0.5f);
                trt.anchoredPosition = new Vector2(padL + badgeSz + gap + lblW + gap, 0f);
                trt.sizeDelta = new Vector2(chipW, _L.Px(26f));
                UiKit.Stretch((RectTransform)tTxt.transform, _L.Px(4f), 0f, _L.Px(4f), 0f);
                totalW = padL + badgeSz + gap + lblW + gap + chipW + _L.Px(8f);
            }

            rt.sizeDelta = new Vector2(totalW, h);
            return rt;
        }

        private static bool TryEnemyIconStyle(string kind, out string glyph, out Color col, out bool debuff)
        {
            debuff = false;
            switch (kind)
            {
                case "dot": glyph = "灼"; col = UiTheme.Hex(0xFF7A5C); debuff = true; return true;
                case "stun": glyph = "晕"; col = UiTheme.Hex(0xFFD54F); debuff = true; return true;
                case "enemyDefenseBreak": glyph = "破"; col = UiTheme.Hex(0xFF8A65); debuff = true; return true;
                case "enemyDamageReduction": glyph = "减"; col = UiTheme.Hex(0xB0C4DE); return true;
                case "charge": glyph = "蓄"; col = UiTheme.Hex(0xFF5252); return true;
                case "enrage": glyph = "暴"; col = UiTheme.Hex(0xFF2D2D); return true;
                case "resolve": glyph = "凝"; col = UiTheme.Hex(0xB0BEC5); return true;
                case "elementAbsorb": glyph = "吸"; col = UiTheme.Hex(0x7AD3FF); return true;
                case "counterStrike": glyph = "反"; col = UiTheme.Hex(0xFF8A65); return true;
                case "elementGate": glyph = "阵"; col = UiTheme.Hex(0x7AD3FF); return true;
                case "comboGate": glyph = "锁"; col = UiTheme.Hex(0x9AE6A0); return true;
                case "damageVoid": glyph = "钝"; col = UiTheme.Hex(0xFFB74D); return true;
                case "damageAbsorb": glyph = "噬"; col = UiTheme.Hex(0xFF72C6); return true;
                case "undying": glyph = "灭"; col = UiTheme.Hex(0xFF8A80); return true;
                default: glyph = ""; col = Color.white; return false;
            }
        }

        private static bool IsTeamDebuff(string kind) =>
            kind == "dot" || kind == "timeSqueeze" || kind == "healBlock" || kind == "skillSeal" || kind == "atkDebuff";

        private static bool TryTeamPillStyle(StatusInstance s, out string glyph, out string label, out Color col, out bool debuff)
        {
            debuff = IsTeamDebuff(s.Kind);
            switch (s.Kind)
            {
                case "teamDamageBuff": glyph = "伤"; label = $"伤害×{s.Value:0.##}"; col = UiTheme.Hex(0xFFD76A); return true;
                case "crossGuard": glyph = "盾"; label = "十字铁壁"; col = UiTheme.Hex(0x6EE7B7); return true;
                case "leaderGuard": glyph = "阵"; label = $"减伤{Mathf.RoundToInt((float)(s.Value * 100.0))}%"; col = UiTheme.Hex(0x7EE8FF); return true;
                case "guaranteedCrit": glyph = "暴"; label = "必暴击"; col = UiTheme.Hex(0xFFE14D); return true;
                case "elementDamageBuff": glyph = "强"; label = $"{BalanceDatabase.ElementName(s.Element)}×{s.Value:0.##}"; col = UiTheme.Hex(0x8FD4FF); return true;
                case "extraDragTime": glyph = "时"; label = $"时限+{s.Value:0.#}秒"; col = UiTheme.Hex(0x6FD86A); return true;
                case "comboAdd": glyph = "连"; label = $"+{(int)s.Value}连击"; col = UiTheme.Hex(0xFFE066); return true;
                case "pierceVoid": glyph = "贯"; label = "贯通无效"; col = UiTheme.Hex(0xFF9EFF); return true;
                case "pierceAbsorb": glyph = "破"; label = "破除吸收"; col = UiTheme.Hex(0x64F0FF); return true;
                case "ctwFreeArrange": glyph = "定"; label = $"定格{s.Value:0.#}秒"; col = UiTheme.Hex(0xFFE880); return true;
                case "dot": glyph = "毒"; label = "中毒"; col = UiTheme.Hex(0xC06CF0); return true;
                case "timeSqueeze": glyph = "缩"; label = $"时限-{s.Value:0.#}秒"; col = UiTheme.Hex(0xC06CF0); return true;
                case "healBlock": glyph = "禁"; label = "禁疗"; col = UiTheme.Hex(0xC06CF0); return true;
                case "skillSeal": glyph = "封"; label = "封技"; col = UiTheme.Hex(0xC06CF0); return true;
                case "atkDebuff": glyph = "弱"; label = $"伤害×{s.Value:0.##}"; col = UiTheme.Hex(0xC06CF0); return true;
                default: glyph = ""; label = ""; col = Color.white; return false;
            }
        }

        private static string GateConditionText(StatusInstance s)
        {
            string left = s.TurnsLeft.HasValue ? $" · 剩 {s.TurnsLeft.Value} 回合" : "";
            switch (s.Kind)
            {
                case "elementGate": return $"五行阵盾：首消需 {(int)s.Value} 种属性{left}";
                case "comboGate": return $"连锁盾：首消需 {(int)s.Value} 连{left}";
                case "damageVoid": return $"锋锐无效：大伤害被吞，用 5 连及以上穿透{left}";
                case "damageAbsorb": return $"伤害吸收：单击超 {(int)s.Value} 反哺回血，用【破除吸收】技能击穿{left}";
                case "undying": return "不灭：一次致死会留 1 血，备好持续伤害补刀";
                default: return null;
            }
        }

        // ════════════ 受击 / 攻击 / 波次 / 死亡演出 ════════════

        public void FlashEnemyWhite(float duration = BattleLayoutMetrics.AnimEnemyWhiteFlash)
        {
            _enemyFlashTotal = Mathf.Max(0.02f, duration);
            _enemyFlashLeft = _enemyFlashTotal;
            if (_enemyFlashMat != null) _enemyFlashMat.SetFloat("_FlashAmount", 0.92f);
        }

        /// <summary>
        /// 四阶受击层次演出（0=抵抗轻擦 / 1=普攻利落 / 2=克制或高连强击 / 3=暴击核爆）：
        /// 明确拉开抵抗、普攻、克制、暴击的受击冲击环、星芒爆裂、顿帧、击退与震屏层级！
        /// </summary>
        public void PlayEnemyHit(BattleFxController fx, string element, int damage, bool forceStrong = false, int impactTier = -1)
        {
            int tier = impactTier >= 0
                ? Mathf.Clamp(impactTier, 0, 3)
                : ((forceStrong || damage >= _ctrl.Enemy.MaxHp * 0.15f) ? 2 : 1);
            bool strong = tier >= 2;
            Vector2 hitPos = _arenaStage != null ? _arenaStage.GetEnemyImpactPos750() : new Vector2(_L.EnemyCenterX, _L.EnemyCenterY);
            if (_arenaStage != null)
            {
                _arenaStage.TriggerEnemyHit(element, strong, fx, impactTier: tier);
            }
            else
            {
                FlashEnemyWhite(tier >= 3 ? BattleLayoutMetrics.AnimEnemyWhiteFlash * 1.25f : BattleLayoutMetrics.AnimEnemyWhiteFlash);
                _host.StartCoroutine(EnemyHitRecoilRoutine());
            }

            Color elCol = UiTheme.ElementColor(element);
            int sparkCount = tier == 0 ? 5 : (tier == 1 ? 10 : (tier == 2 ? 16 : 22));
            float sparkSpeed = tier == 0 ? 280f : (tier == 1 ? 400f : (tier == 2 ? 490f : 560f));
            float sparkSize = tier == 0 ? 12f : (tier == 1 ? 15f : (tier == 2 ? 17f : 19f));
            fx.Burst(
                hitPos.x + UnityEngine.Random.Range(-16f, 16f),
                hitPos.y + UnityEngine.Random.Range(-14f, 14f),
                tier == 0 ? Color.Lerp(elCol, UiTheme.Hex(0x90A8BC), 0.55f) : elCol,
                count: sparkCount, speed: sparkSpeed, size: sparkSize, life: tier >= 2 ? 0.44f : 0.34f);

            if (tier >= 2)
            {
                fx.SpawnImpactHierarchyVfx(hitPos, element, tier);
            }
            if (tier >= 3)
            {
                fx.Flash(Color.Lerp(elCol, UiTheme.Hex(0xFFE480), 0.55f), 0.14f, 0.16f);
                fx.ShakeMedium();
            }
            else if (tier == 2)
            {
                fx.ShakeLight();
            }
        }

        private IEnumerator EnemyHitRecoilRoutine()
        {
            if (_enemyContainerRt == null) yield break;
            Vector2 basePos = _L.Pos(_L.EnemyCenterX, _L.EnemyCenterY);
            Vector2 peak = basePos + new Vector2(_L.Px(18f), 0f);
            float half = BattleLayoutMetrics.AnimEnemyHitFlash * 0.5f;
            float t = 0f;
            while (t < half && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                _enemyContainerRt.anchoredPosition = Vector2.Lerp(basePos, peak, BattleEasings.OutQuad(t / half));
                yield return null;
            }
            t = 0f;
            float back = BattleLayoutMetrics.AnimEnemyHitFlash;
            while (t < back && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                _enemyContainerRt.anchoredPosition = Vector2.Lerp(peak, basePos, BattleEasings.OutQuad(t / back));
                yield return null;
            }
            if (_enemyContainerRt != null) _enemyContainerRt.anchoredPosition = basePos;
        }

        public IEnumerator PlaySkillImpactRoutine(BattleFxController fx, bool heavy)
        {
            if (heavy) fx.ShakeHeavy();
            if (_enemyContainerRt == null) yield break;
            float punchScale = heavy ? 1.12f : 1.06f;
            float punchIn = heavy ? 0.08f : 0.06f;
            float hold = heavy ? 0.08f : 0.04f;
            float settle = heavy ? 0.18f : 0.14f;
            _enemyAnimLock = true;
            float t = 0f;
            while (t < punchIn && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(1f, punchScale, BattleEasings.OutQuad(t / punchIn));
                _enemyContainerRt.localScale = Vector3.one * s;
                yield return null;
            }
            yield return new WaitForSeconds(hold);
            t = 0f;
            while (t < settle && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float s = Mathf.LerpUnclamped(punchScale, 1f, BattleEasings.OutBack(t / settle));
                _enemyContainerRt.localScale = Vector3.one * s;
                yield return null;
            }
            if (_enemyContainerRt != null) _enemyContainerRt.localScale = Vector3.one;
            _enemyAnimLock = false;
        }

        public IEnumerator PlayEnemyDeathRoutine(BattleFxController fx)
        {
            fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, Color.white, count: 12, speed: 520f, size: 20f, life: 0.55f);
            fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.ElementColor(_ctrl.Enemy.Def.Element), count: 10, speed: 380f, size: 15f, life: 0.5f);
            fx.ShakeMedium();
            if (_arenaStage != null)
            {
                yield return _arenaStage.PlayEnemyDeathRoutine(BattleLayoutMetrics.AnimEnemyDeath);
                yield break;
            }
            if (_enemyContainerRt == null) yield break;
            _enemyAnimLock = true;
            FlashEnemyWhite(0.16f);

            var cg = _enemyContainerRt.GetComponent<CanvasGroup>() ?? _enemyContainerRt.gameObject.AddComponent<CanvasGroup>();
            float t = 0f;
            float dur = BattleLayoutMetrics.AnimEnemyDeath;
            while (t < dur && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                _enemyContainerRt.localScale = Vector3.one * Mathf.Lerp(1f, 0.7f, BattleEasings.InCubic(u));
                cg.alpha = 1f - BattleEasings.InQuad(u);
                yield return null;
            }
            if (_enemyContainerRt != null)
            {
                cg.alpha = 0f;
                _enemyContainerRt.localScale = Vector3.one * 0.7f;
            }
            _enemyAnimLock = false;
        }

        public IEnumerator PlayWaveEnterRoutine()
        {
            if (_arenaStage != null)
            {
                RefreshEnemy(switchWave: true);
                yield return _arenaStage.PlayEnemyWaveEnterRoutine(BattleLayoutMetrics.AnimWaveEnter);
                yield break;
            }
            RefreshEnemy(switchWave: true);
            if (_enemyContainerRt == null) yield break;
            _enemyAnimLock = true;
            var cg = _enemyContainerRt.GetComponent<CanvasGroup>() ?? _enemyContainerRt.gameObject.AddComponent<CanvasGroup>();
            Vector2 endPos = _L.Pos(_L.EnemyCenterX, _L.EnemyCenterY);
            Vector2 startPos = endPos + new Vector2(_L.Px(160f), 0f);
            cg.alpha = 0f;
            _enemyContainerRt.localScale = Vector3.one;
            _enemyContainerRt.anchoredPosition = startPos;

            float t = 0f;
            float dur = BattleLayoutMetrics.AnimWaveEnter;
            while (t < dur && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutQuad(t / dur);
                cg.alpha = u;
                _enemyContainerRt.anchoredPosition = Vector2.Lerp(startPos, endPos, u);
                yield return null;
            }
            if (_enemyContainerRt != null)
            {
                cg.alpha = 1f;
                _enemyContainerRt.anchoredPosition = endPos;
                _enemyContainerRt.localScale = Vector3.one;
            }
            _enemyAnimLock = false;
        }

        public IEnumerator PlayEnemyAttackTelegraphRoutine(BattleFxController fx, bool heavy)
        {
            string label = heavy ? "蓄力攻击！" : "敌人攻击！";
            Color col = heavy ? UiTheme.Hex(0xFF3B30) : UiTheme.Hex(0xFF6B3D);
            fx.SpawnFloat(label, _L.EnemyCenterX, _L.EnemyCenterY - 72f, col, heavy ? 1.55f : 1.4f);
            fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, col, heavy ? 16 : 12,
                heavy ? 260f : 220f, heavy ? 15f : 13f, BattleLayoutMetrics.AnimEnemyAttackTelegraph * 0.85f,
                gravity: -220f, additive: true);
            yield return new WaitForSeconds(BattleLayoutMetrics.AnimEnemyAttackTelegraph);
        }

        public IEnumerator PlayEnemyAttackRoutine(BattleFxController fx, bool heavy, Action onHeroHit, bool hitShield = false)
        {
            if (_arenaStage != null)
            {
                bool hitTriggered = false;
                yield return _arenaStage.PlayEnemyAttackRoutine(heavy, () =>
                {
                    if (!hitTriggered)
                    {
                        hitTriggered = true;
                        _host.StartCoroutine(FireEnemyBoltAndHitRoutine(fx, heavy, onHeroHit, hitShield));
                    }
                }, hitShield);
                if (!hitTriggered) onHeroHit?.Invoke();
                yield break;
            }
            if (_enemyContainerRt == null)
            {
                onHeroHit?.Invoke();
                yield break;
            }
            _enemyAnimLock = true;
            Vector2 basePos = _L.Pos(_L.EnemyCenterX, _L.EnemyCenterY);
            float lungeY750 = heavy ? 28f : 20f;
            Vector2 lungePos = basePos + new Vector2(0f, -_L.Px(lungeY750));
            float peakScale = heavy ? 1.16f : 1.10f;
            float windup = heavy ? 0.16f : 0.12f;

            float t = 0f;
            while (t < windup && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / windup);
                _enemyContainerRt.localScale = Vector3.one * Mathf.Lerp(1f, peakScale, BattleEasings.OutQuad(u));
                _enemyContainerRt.anchoredPosition = Vector2.Lerp(basePos, lungePos, BattleEasings.InQuad(u));
                yield return null;
            }

            yield return fx.FireEnemyBoltRoutine(
                _L.EnemyCenterX, _L.EnemyCenterY + lungeY750,
                BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY,
                heavy, heavy ? BattleLayoutMetrics.AnimEnemyProjectileHeavy : BattleLayoutMetrics.AnimEnemyProjectile);

            _host.StartCoroutine(EnemyAttackRecoverRoutine(lungePos, basePos, peakScale));
            onHeroHit?.Invoke();
        }

        private IEnumerator EnemyAttackRecoverRoutine(Vector2 fromPos, Vector2 toPos, float fromScale)
        {
            float t = 0f;
            const float dur = 0.16f;
            while (t < dur && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                _enemyContainerRt.localScale = Vector3.one * Mathf.Lerp(fromScale, 1f, BattleEasings.OutQuad(u));
                _enemyContainerRt.anchoredPosition = Vector2.LerpUnclamped(fromPos, toPos, BattleEasings.OutBack(u));
                yield return null;
            }
            if (_enemyContainerRt != null)
            {
                _enemyContainerRt.localScale = Vector3.one;
                _enemyContainerRt.anchoredPosition = toPos;
            }
            _enemyAnimLock = false;
        }

        private IEnumerator FireEnemyBoltAndHitRoutine(BattleFxController fx, bool heavy, Action onHeroHit, bool hitShield)
        {
            Vector2 impactPt = hitShield && _arenaStage != null
                ? _arenaStage.GetTeamShieldImpactPos750()
                : new Vector2(210f, _L.SpriteZoneBottom - 54f);
            yield return fx.FireEnemyBoltRoutine(
                _L.EnemyCenterX - 30f, _L.EnemyCenterY + 12f,
                impactPt.x, impactPt.y,
                heavy, heavy ? BattleLayoutMetrics.AnimEnemyProjectileHeavy * 0.72f : BattleLayoutMetrics.AnimEnemyProjectile * 0.72f);
            onHeroHit?.Invoke();
        }

        public IEnumerator PlayEnemyGravityCrushRoutine(BattleFxController fx)
        {
            fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY - 60f, UiTheme.Hex(0x9575CD), 16, 300f, 15f, 0.5f, gravity: 500f);
            if (_arenaStage != null)
            {
                yield return _arenaStage.PlayEnemySquashRoutine();
                yield break;
            }
            if (_enemyContainerRt == null) yield break;
            _enemyAnimLock = true;
            float t = 0f;
            while (t < 0.16f && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutQuad(t / 0.16f);
                _enemyContainerRt.localScale = new Vector3(Mathf.Lerp(1f, 1.08f, u), Mathf.Lerp(1f, 0.78f, u), 1f);
                yield return null;
            }
            t = 0f;
            while (t < 0.22f && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutBack(t / 0.22f);
                _enemyContainerRt.localScale = new Vector3(Mathf.LerpUnclamped(1.08f, 1f, u), Mathf.LerpUnclamped(0.78f, 1f, u), 1f);
                yield return null;
            }
            if (_enemyContainerRt != null) _enemyContainerRt.localScale = Vector3.one;
            _enemyAnimLock = false;
        }

        public IEnumerator PlayEnemyPulseRoutine(float peakScale, float halfDur)
        {
            if (_arenaStage != null)
            {
                yield return _arenaStage.PlayEnemyPulseRoutine(peakScale, halfDur);
                yield break;
            }
            if (_enemyContainerRt == null) yield break;
            _enemyAnimLock = true;
            float t = 0f;
            while (t < halfDur && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                _enemyContainerRt.localScale = Vector3.one * Mathf.Lerp(1f, peakScale, BattleEasings.OutQuad(t / halfDur));
                yield return null;
            }
            t = 0f;
            while (t < halfDur && _enemyContainerRt != null)
            {
                t += Time.deltaTime;
                _enemyContainerRt.localScale = Vector3.one * Mathf.Lerp(peakScale, 1f, BattleEasings.InQuad(t / halfDur));
                yield return null;
            }
            if (_enemyContainerRt != null) _enemyContainerRt.localScale = Vector3.one;
            _enemyAnimLock = false;
        }

        public void PulseHeroHpText(bool heavy)
        {
            if (_heroHpText == null) return;
            _host.StartCoroutine(PulseScaleRoutine(_heroHpText.rectTransform, heavy ? 1.38f : 1.22f, 0.04f, 0.28f));
        }

        public void FlashHeroHpBar(bool damage)
        {
            if (_heroHpText == null) return;
            _host.StartCoroutine(FlashTextColorRoutine(_heroHpText, damage ? UiTheme.Hex(0xFF5252) : UiTheme.Hex(0x4AA8E8), 0.28f));
        }

        public void PulseStunSkip()
        {
            if (_stunHaloRt != null && _stunHaloRt.gameObject.activeSelf)
                _host.StartCoroutine(PulseScaleRoutine(_stunHaloRt, 1.32f, 0.08f, 0.26f));
        }

        public void PulseEnemyDotTint()
        {
            if (_arenaStage != null)
            {
                _arenaStage.TriggerEnemyDotTint(UiTheme.Hex(0xFF9E7D));
                return;
            }
            if (_enemySpriteImg == null) return;
            _host.StartCoroutine(FlashEnemyTintRoutine(UiTheme.Hex(0xFF9E7D), 0.28f));
        }

        private IEnumerator FlashEnemyTintRoutine(Color tint, float dur)
        {
            if (_enemySpriteImg == null) yield break;
            _enemySpriteImg.color = tint;
            float t = 0f;
            while (t < dur && _enemySpriteImg != null)
            {
                t += Time.deltaTime;
                _enemySpriteImg.color = Color.Lerp(tint, Color.white, Mathf.Clamp01(t / dur));
                yield return null;
            }
            if (_enemySpriteImg != null) _enemySpriteImg.color = Color.white;
        }

        public void ShowEnemyDetailModal()
        {
            if (_enemyDetailLayer == null) return;
            UiKit.ClearChildren(_enemyDetailLayer);
            _enemyDetailLayer.gameObject.SetActive(true);
            AudioManager.PlaySfx("ui_click", 0.6f);

            var enemy = _ctrl.Enemy;
            var def = enemy.Def;
            var db = BalanceDatabase.Instance;
            string weakEl = db.CounterElementOf(def.Element);
            string resistEl = db.ResistedElementOf(def.Element);
            string weakName = BalanceDatabase.ElementName(weakEl);
            string resistName = BalanceDatabase.ElementName(resistEl);
            string elName = BalanceDatabase.ElementName(def.Element);
            Color elCol = UiTheme.ElementColor(def.Element);
            Color fxCol = BattleLayoutMetrics.FxElementColor(def.Element);
            string tier = BattleLayoutMetrics.EnemyTierOf(def);

            // 1. 深幕背景点击关闭（聚焦敌情卡，零 BUTTON_NO_FEEDBACK 警告）
            var scrim = UiKit.CreateImage("DetailScrim", _enemyDetailLayer, new Color(0.03f, 0.07f, 0.10f, 0.68f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);
            scrim.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = CloseEnemyDetail;

            // 2. 顶级 AAA 4× 墨玉鎏金敌情侦察卡（全自动动态测量高度，零重叠、零错乱、零大片死白！）
            const float cardW = 964f;
            const float padLR = 34f;
            const float innerW = cardW - padLR * 2f; // 896f

            var card = UiTooltipKit.CreateFrame(
                "DetailCard",
                _enemyDetailLayer,
                TooltipTheme.Obsidian,
                raycast: true,
                headerGlowTint: new Color(fxCol.r, fxCol.g, fxCol.b, 0.28f),
                headerGlowH: 196f,
                animateEntrance: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 12f, cardW, 920f);

            // 右上角鎏金矢量关闭钮
            var closeX = UiKit.CreateCloseButton(crt, CloseEnemyDetail);
            var clrt = UiKit.AnchorTopRight((RectTransform)closeX.transform, 14f, 14f, 76f, 76f);
            foreach (var img in clrt.GetComponentsInChildren<Image>(true))
            {
                if (img.gameObject.name.StartsWith("Arm")) img.color = UiTheme.PlaqueGoldText;
            }

            // 顶层自动垂直流容器（严格顺序堆叠 Header -> 3栏指标 -> 克制/预告 -> 分隔线 -> 滚动情报区 -> 底钮）
            float y = 28f;

            // ── A. 顶部身份栏：怪物立绘玉匣 + 阶位/波次双胶囊 + 粗体敌名 ──
            const float hdrH = 126f;
            var hdrRow = UiKit.CreateRect("HeaderBand", crt);
            UiKit.AnchorTop(hdrRow, y, innerW, hdrH);

            var avFrame = UiTooltipKit.CreateSubCard("EnemyPortraitFrame", hdrRow, TooltipTheme.Obsidian);
            var avRt = UiKit.AnchorTopLeft((RectTransform)avFrame.transform, 0f, 0f, 124f, 124f);
            var avAura = UiKit.CreateImage("Aura", avRt, new Color(fxCol.r, fxCol.g, fxCol.b, 0.34f));
            avAura.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)avAura.transform, 0f, 0f, 114f, 114f);
            var enemyImg = UiKit.CreateSpriteImage("EnemyPortrait", avRt, AssetLoader.EnemyImagePath(def.Id, def.Image), preserveAspect: true);
            UiKit.Stretch((RectTransform)enemyImg.transform, 10f, 10f, 10f, 10f);

            // 左上角真实五行属性珠
            var elBadge = UiKit.CreateImage("ElRing", avRt, Color.white);
            elBadge.sprite = UiSprites.Circle(UiTheme.Hex(0x0A1820, 0.96f), UiTheme.ChampagneGold, 1.8f, 44);
            var ebRt = UiKit.AnchorTopLeft((RectTransform)elBadge.transform, -6f, -6f, 42f, 42f);
            var orb = UiKit.CreateSpriteImage("ElOrb", ebRt, AssetLoader.OrbImagePath(def.Element), preserveAspect: true);
            UiKit.Stretch((RectTransform)orb.transform, 4f, 4f, 4f, 4f);

            // 身份右侧：Row1 阶位胶囊 + 属性波次胶囊；Row2 大号敌名
            string tierLbl = tier == "boss" ? "首领妖王" : (tier == "miniBoss" ? "守关强敌" : (tier == "elite" ? "精英魔灵" : "灵域杂兵"));
            Color tierBg = tier == "boss" ? UiTheme.Hex(0x5E1A18, 0.96f)
                : (tier == "miniBoss" ? UiTheme.Hex(0x52310E, 0.96f)
                : (tier == "elite" ? UiTheme.Hex(0x164638, 0.96f) : UiTheme.Hex(0x1A303B, 0.95f)));
            Color tierRim = tier == "boss" ? UiTheme.Hex(0xFF9E78)
                : (tier == "miniBoss" ? UiTheme.Hex(0xFFD670)
                : (tier == "elite" ? UiTheme.Hex(0x74F2C8) : UiTheme.Hex(0x98B8C2)));
            Color tierFg = tier == "boss" ? UiTheme.Hex(0xFFE6DC)
                : (tier == "miniBoss" ? UiTheme.Hex(0xFFF3C8)
                : (tier == "elite" ? UiTheme.Hex(0xDCFFF2) : UiTheme.Hex(0xDCEAEF)));

            float infoX = 144f;
            var tierPill = UiKit.CreatePill("TierBadge", hdrRow, tierBg, tierRim, 1.8f);
            var tpt = UiKit.CreateText("T", tierPill.transform, tierLbl, 30, tierFg, TextAnchor.MiddleCenter, bold: true);
            tpt.horizontalOverflow = HorizontalWrapMode.Overflow;
            float tierW = Mathf.Max(148f, tpt.preferredWidth + 28f);
            UiKit.AnchorTopLeft((RectTransform)tierPill.transform, infoX, 6f, tierW, 44f);
            UiKit.Stretch((RectTransform)tpt.transform, 10f, 0f, 10f, 0f);

            var wavePill = UiKit.CreatePill("WaveBadge", hdrRow, UiTheme.Hex(0x122934, 0.95f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.72f), 1.6f);
            string waveStr = $"{elName}属性 · 第 {_ctrl.WaveIndex + 1}/{_ctrl.TotalWaves} 波";
            var wpt = UiKit.CreateText("T", wavePill.transform, waveStr, 30, UiTheme.Hex(0xE8F4F0), TextAnchor.MiddleCenter, bold: true);
            wpt.horizontalOverflow = HorizontalWrapMode.Overflow;
            float waveW = Mathf.Max(220f, wpt.preferredWidth + 28f);
            UiKit.AnchorTopLeft((RectTransform)wavePill.transform, infoX + tierW + 12f, 6f, waveW, 44f);
            UiKit.Stretch((RectTransform)wpt.transform, 10f, 0f, 10f, 0f);

            string cleanName = (def.Name ?? "妖兽").Replace('・', '·');
            var title = UiKit.CreateText("Title", hdrRow, cleanName, 44, UiTheme.Hex(0xFFF7E2), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            title.resizeTextForBestFit = true;
            title.resizeTextMinSize = 30;
            title.resizeTextMaxSize = 44;
            UiKit.AddOutline(title, UiTheme.Hex(0x071218, 0.92f), 1.8f);
            UiKit.AnchorTopLeft((RectTransform)title.transform, infoX, 60f, innerW - infoX - 64f, 58f);

            y += hdrH + 18f;

            // ── B. 三栏图标驱动核心属性仪表盘（HP / ATK / DEF，零折行碰撞！） ──
            int baseDef = enemy.DefVal;
            double defBreakPct = _ctrl.EnemyDefBreakPct();
            int effDef = _ctrl.EnemyDefEffective();
            bool isDefBroken = defBreakPct > 0.001;
            int hpPct = enemy.MaxHp > 0 ? Mathf.CeilToInt((float)enemy.Hp / enemy.MaxHp * 100f) : 0;

            const float statRowH = 124f;
            var statRow = UiKit.CreateRect("MetricDashboard", crt);
            UiKit.AnchorTop(statRow, y, innerW, statRowH);
            var statHlg = statRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            statHlg.spacing = 14f;
            statHlg.childControlWidth = true;
            statHlg.childControlHeight = true;
            statHlg.childForceExpandWidth = true;
            statHlg.childForceExpandHeight = true;

            UiTooltipKit.CreateMetricTile(
                statRow, "MetricHp", "生命", $"{enemy.Hp} / {enemy.MaxHp}",
                hpPct <= 30 ? UiTheme.Hex(0xFF8A78) : UiTheme.Hex(0x88E2FF),
                "images/ui/icon/stat_hp.png", TooltipTheme.Obsidian,
                subText: $"剩余 {hpPct}%", subColor: UiTheme.Hex(0x9BC4CC), height: statRowH);

            string atkSub = enemy.Charging != null
                ? $"蓄力 ×{enemy.Charging.Mult:0.#}"
                : $"每 {enemy.AttackInterval} 回合出手";
            UiTooltipKit.CreateMetricTile(
                statRow, "MetricAtk", "攻击", enemy.Atk.ToString(),
                UiTheme.Hex(0xFFA078),
                "images/ui/icon/stat_atk.png", TooltipTheme.Obsidian,
                subText: atkSub, subColor: enemy.Charging != null ? UiTheme.Hex(0xFF9E66) : UiTheme.Hex(0x9BC4CC), height: statRowH);

            string defSub = isDefBroken
                ? $"原{baseDef} 破防-{Math.Round(defBreakPct * 100)}%"
                : "正常护甲";
            UiTooltipKit.CreateMetricTile(
                statRow, "MetricDef", "防御", effDef.ToString(),
                isDefBroken ? UiTheme.Hex(0xFF987A) : UiTheme.Hex(0x9CF4D4),
                "subpackages/pkg-battle/images/ui/battle/battle_shield_badge.png", TooltipTheme.Obsidian,
                subText: defSub, subColor: isDefBroken ? UiTheme.Hex(0xFF9E84) : UiTheme.Hex(0x9BC4CC), height: statRowH);

            y += statRowH + 16f;

            // ── C. 真实属性珠克制/抵抗双胶囊（告别「|」纯文本拼接！） ──
            double ctrMul = db.Root.Combat.CounterMultiplier;
            double resMul = db.Root.Combat.CounteredMultiplier;
            const float chipRowH = 50f;
            var matchRow = UiKit.CreateRect("ElementMatchupRow", crt);
            UiKit.AnchorTop(matchRow, y, innerW, chipRowH);
            var mhlg = matchRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            mhlg.spacing = 14f;
            mhlg.childAlignment = TextAnchor.MiddleLeft;
            mhlg.childControlWidth = false;
            mhlg.childControlHeight = false;
            mhlg.childForceExpandWidth = false;
            mhlg.childForceExpandHeight = false;

            UiTooltipKit.CreateElementOrbChip(
                matchRow, "WeakChip", "弱点克制", weakEl, $"{weakName} ×{ctrMul:0.##}",
                UiTheme.Hex(0x133E30, 0.96f), UiTheme.Hex(0x6AF0C2, 0.95f), UiTheme.Hex(0xE0FFF4),
                height: chipRowH, fontSize: 30);
            UiTooltipKit.CreateElementOrbChip(
                matchRow, "ResistChip", "属性抵抗", resistEl, $"{resistName} ×{resMul:0.##}",
                UiTheme.Hex(0x2A1B2E, 0.95f), UiTheme.Hex(0xC998A6, 0.86f), UiTheme.Hex(0xF2DCE4),
                height: chipRowH, fontSize: 30);

            y += chipRowH + 14f;

            // ── D. 下步行动战术预告条（根据蓄力/放技/延迟自动染语义强调色，动态测高绝不重叠！） ──
            var nextSk = _ctrl.NextSkillCountdown();
            string rhythm;
            Color rhythmAccent;
            Color rhythmTextCol;
            if (enemy.Charging != null)
            {
                rhythm = $"蓄力警戒：下回合发动重击（伤害 ×{enemy.Charging.Mult:0.#}），建议开启护盾或控场！";
                rhythmAccent = UiTheme.Hex(0xFF6B52);
                rhythmTextCol = UiTheme.Hex(0xFFE0D4);
            }
            else if (enemy.AttackCountdown > 1)
            {
                rhythm = $"行动推迟：敌方将在 {enemy.AttackCountdown} 回合后出手，抓紧输出或蓄能。";
                rhythmAccent = UiTheme.Hex(0x6AF0C6);
                rhythmTextCol = UiTheme.Hex(0xDCFFF2);
            }
            else if (nextSk.HasValue)
            {
                rhythm = nextSk.Value.turns <= 0
                    ? $"技能预警：下回合即将施放【{nextSk.Value.name}】！"
                    : $"技能节奏：{nextSk.Value.turns} 回合后将施放【{nextSk.Value.name}】";
                rhythmAccent = nextSk.Value.turns <= 0 ? UiTheme.Hex(0xFF9E52) : UiTheme.Hex(0xFFD668);
                rhythmTextCol = UiTheme.Hex(0xFFF3D4);
            }
            else
            {
                rhythm = $"常规节奏：每 {enemy.AttackInterval} 回合发动普通攻击。";
                rhythmAccent = UiTheme.Hex(0x74DCFF);
                rhythmTextCol = UiTheme.Hex(0xE4F4FA);
            }

            var rhythmCard = UiTooltipKit.CreateSubCard("RhythmBanner", crt, TooltipTheme.Obsidian, leftAccentColor: rhythmAccent);
            var rbrt = (RectTransform)rhythmCard.transform;
            var rhythmTxt = UiKit.CreateText("Rhythm", rbrt, rhythm, 30, rhythmTextCol, TextAnchor.MiddleLeft, bold: true);
            rhythmTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            rhythmTxt.verticalOverflow = VerticalWrapMode.Overflow;
            rhythmTxt.lineSpacing = 1.18f;
            float rhythmH = Mathf.Max(58f, UiTooltipKit.MeasureWrappedHeight(rhythmTxt, innerW - 44f, minHeight: 36f, padY: 10f) + 18f);
            UiKit.AnchorTop(rbrt, y, innerW, rhythmH);
            UiKit.Stretch((RectTransform)rhythmTxt.transform, 24f, 8f, 18f, 8f);

            y += rhythmH + 14f;

            // ── E. 鎏金菱花分隔线 ──
            var divRt = UiTooltipKit.CreateFiligreeDivider(crt, height: 18f, fixedWidth: innerW);
            UiKit.AnchorTop(divRt, y, innerW, 18f);
            y += 28f;

            // ── F. 构建可滚动情报内容并精准估算所需高度（彻底消灭 60% 空心大白！） ──
            var skillIds = enemy.SkillIds != null && enemy.SkillIds.Count > 0 ? enemy.SkillIds : def.SkillIds;
            int validSkillCount = 0;
            if (skillIds != null)
            {
                for (int i = 0; i < skillIds.Count; i++)
                    if (SkillEngine.SkillForEnemy(skillIds[i], db) != null) validSkillCount++;
            }

            var enemyStatusItems = new List<(string glyph, string title, string detail, string turnsTag, Color col)>();
            var teamStatusItems = new List<(string glyph, string title, string detail, string turnsTag, Color col)>();
            var allStatuses = _ctrl.Statuses.All;
            for (int i = 0; i < allStatuses.Count; i++)
            {
                var st = allStatuses[i];
                var item = DescribeStatusStructured(st, baseDef, effDef, defBreakPct);
                if (st.Owner == "enemy") enemyStatusItems.Add(item);
                else if (st.Owner == "team") teamStatusItems.Add(item);
            }
            if (enemy.DmgReduction > 0.001 && !enemyStatusItems.Exists(x => x.title.Contains("减伤")))
            {
                enemyStatusItems.Add(("减", "护体减伤", $"所受伤害降低 {Math.Round(enemy.DmgReduction * 100)}%",
                    enemy.DmgReductionTurns > 0 ? $"剩 {enemy.DmgReductionTurns} 回" : "常驻", UiTheme.Hex(0xA6D4F8)));
            }
            if (enemy.Charging != null && !enemyStatusItems.Exists(x => x.title.Contains("蓄力")))
            {
                enemyStatusItems.Add(("蓄", "蓄力重击", $"下回合发动 ×{enemy.Charging.Mult:0.#} 威力重击", "下回合", UiTheme.Hex(0xFF7A66)));
            }

            // 先建滚动盒容器，填完后再按真实内容高紧贴收口弹窗总高度（上限 1260px 自动开启流畅滚屏）
            const float footerReserveH = 128f;
            float maxBodyH = Mathf.Max(260f, 1260f - y - footerReserveH);
            var bodyBox = UiTooltipKit.CreateSubCard("BodyBox", crt, TooltipTheme.Obsidian);
            var brt = UiKit.AnchorTop((RectTransform)bodyBox.transform, y, innerW, maxBodyH);
            var (detailSr, _, content) = UiKit.CreateVerticalScrollView("DetailScroll", brt, 0f, 0f, 0f, 0f, spacing: 14f,
                padding: new RectOffset(20, 20, 18, 22));
            float contentInnerW = innerW - 40f;

            // 0) 战术破局攻略（存在不灭/无效/阵盾/多怪/先制机关时自动高亮破局解法）
            var tacticalTips = _ctrl.BuildTacticalCounterTips();
            if (tacticalTips != null && tacticalTips.Count > 0)
            {
                UiTooltipKit.AddSectionHeader(content, "破局攻略", TooltipTheme.Obsidian, UiTheme.Hex(0x6AF2C8), $"{tacticalTips.Count} 条");
                for (int i = 0; i < tacticalTips.Count; i++)
                {
                    AddDetailHintCard(content, contentInnerW, tacticalTips[i]);
                }
            }

            // 1) 技能列表
            UiTooltipKit.AddSectionHeader(content, "技能列表", TooltipTheme.Obsidian, UiTheme.PlaqueGoldText,
                validSkillCount > 0 ? $"{validSkillCount} 项" : "普攻型");
            if (validSkillCount > 0)
            {
                for (int i = 0; i < skillIds.Count; i++)
                {
                    string sid = skillIds[i];
                    var sk = SkillEngine.SkillForEnemy(sid, db);
                    if (sk == null) continue;
                    int cdLeft = (enemy.SkillCds != null && i < enemy.SkillCds.Count) ? enemy.SkillCds[i] : 0;
                    bool canFire = _ctrl.CanEnemySkillFire(sid);
                    string cdTag;
                    Color cdBg, cdRim, cdFg;
                    if (sk.Cd <= 0)
                    {
                        cdTag = "被动 / 即时";
                        cdBg = UiTheme.Hex(0x163846, 0.96f); cdRim = UiTheme.Hex(0x74DCFF, 0.85f); cdFg = UiTheme.Hex(0xDCF6FF);
                    }
                    else if (cdLeft <= 0 && canFire)
                    {
                        cdTag = "蓄势待发";
                        cdBg = UiTheme.Hex(0x5E1F18, 0.96f); cdRim = UiTheme.Hex(0xFF9870, 0.96f); cdFg = UiTheme.Hex(0xFFE6DC);
                    }
                    else
                    {
                        cdTag = cdLeft > 0 ? $"冷却 {sk.Cd} · 剩 {cdLeft} 回" : $"冷却 {sk.Cd} 回";
                        cdBg = UiTheme.Hex(0x16303B, 0.96f); cdRim = UiTheme.Hex(0x98B8C2, 0.78f); cdFg = UiTheme.Hex(0xE0F0F4);
                    }
                    string gateNote = canFire ? null : "当前未达触发条件（如血量阈值或阶段限制）";
                    AddEnemySkillCard(content, contentInnerW, sid, sk.Name, sk.Desc, cdTag, cdBg, cdRim, cdFg, gateNote);
                }
            }
            else
            {
                AddDetailHintCard(content, contentInnerW, "该敌人无特殊主动技，专注高连击与属性克制即可快速击破！");
            }

            // 2) 敌方当前状态
            if (enemyStatusItems.Count > 0)
            {
                UiTooltipKit.AddSectionHeader(content, "敌方状态", TooltipTheme.Obsidian, UiTheme.Hex(0xFF927A), $"{enemyStatusItems.Count} 项");
                for (int i = 0; i < enemyStatusItems.Count; i++)
                {
                    var it = enemyStatusItems[i];
                    AddStatusChipCard(content, contentInnerW, it.glyph, it.title, it.detail, it.turnsTag, it.col);
                }
            }

            // 3) 己方当前状态
            if (teamStatusItems.Count > 0)
            {
                UiTooltipKit.AddSectionHeader(content, "己方状态", TooltipTheme.Obsidian, UiTheme.Hex(0x78E8FF), $"{teamStatusItems.Count} 项");
                for (int i = 0; i < teamStatusItems.Count; i++)
                {
                    var it = teamStatusItems[i];
                    AddStatusChipCard(content, contentInnerW, it.glyph, it.title, it.detail, it.turnsTag, it.col);
                }
            }

            // 实测内容高度 -> 动态紧贴收口 BodyBox 与 DetailCard 总高度，彻底消灭大片空洞！
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(content);
            float naturalContentH = LayoutUtility.GetPreferredHeight(content);
            float finalBodyH = Mathf.Clamp(naturalContentH + 14f, 220f, maxBodyH);
            float finalCardH = Mathf.Clamp(y + finalBodyH + footerReserveH, 740f, 1280f);

            crt.sizeDelta = new Vector2(cardW, finalCardH);
            UiKit.ApplySmartNineSlice(card, finalCardH, cardW);
            UiKit.AnchorTop(brt, y, innerW, finalBodyH);
            UiKit.FinalizeScrollLayout(detailSr, snapToTop: true);

            // 底部鎏金确认按钮
            var closeBtn = UiKit.CreateButton("CloseBtn", crt, "知道了", UiTheme.Gold, UiTheme.TextInverse, 34, CloseEnemyDetail,
                "images/ui/button/plate_gold.png", useTitleFont: true);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 28f, 332f, 84f);
        }

        private static void AddDetailHintCard(RectTransform parent, float availWidth, string text)
        {
            var card = UiTooltipKit.CreateSubCard("EmptySkillHint", parent, TooltipTheme.Obsidian, leftAccentColor: UiTheme.Hex(0x6AF0C6));
            var rt = (RectTransform)card.transform;
            var txt = UiKit.CreateText("T", rt, text, 30, UiTheme.Hex(0xDCEEE8), TextAnchor.MiddleLeft, bold: false);
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.lineSpacing = 1.20f;
            float h = Mathf.Max(68f, UiTooltipKit.MeasureWrappedHeight(txt, availWidth - 46f, minHeight: 38f, padY: 10f) + 22f);
            var le = card.gameObject.AddComponent<LayoutElement>();
            le.minHeight = h;
            le.preferredHeight = h;
            le.flexibleWidth = 1f;
            UiKit.Stretch((RectTransform)txt.transform, 24f, 10f, 18f, 10f);
        }

        private static void AddEnemySkillCard(
            RectTransform parent,
            float availWidth,
            string skillId,
            string name,
            string descText,
            string cdTag,
            Color cdBg,
            Color cdRim,
            Color cdFg,
            string gateNote)
        {
            var box = UiTooltipKit.CreateSubCard("Sk_" + skillId, parent, TooltipTheme.Obsidian, leftAccentColor: UiTheme.Hex(0xE8AE52));
            var rt = (RectTransform)box.transform;

            // 左侧圆形技能雕徽
            const float iconSz = 78f;
            const float leftPad = 24f;
            const float textLeft = leftPad + iconSz + 16f;
            const float rightPad = 18f;
            float textW = Mathf.Max(200f, availWidth - textLeft - rightPad);

            var iconBg = UiKit.CreateImage("IconBg", rt, Color.white);
            iconBg.sprite = UiSprites.Circle(UiTheme.Hex(0x1A3440, 0.98f), UiTheme.ChampagneGold, 2.6f, 72);
            UiKit.AnchorTopLeft((RectTransform)iconBg.transform, leftPad, 20f, iconSz, iconSz);
            var skSp = AssetLoader.LoadSpriteSync(AssetLoader.SkillIconPath(skillId));
            if (skSp != null)
            {
                var ic = UiKit.CreateImage("Ic", iconBg.transform, Color.white);
                ic.sprite = skSp;
                ic.preserveAspect = true;
                UiKit.Stretch((RectTransform)ic.transform, 6, 6, 6, 6);
            }
            else
            {
                var glyph = UiKit.CreateText("G", iconBg.transform, string.IsNullOrEmpty(name) ? "技" : name.Substring(0, 1),
                    36, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.Stretch((RectTransform)glyph.transform);
            }

            // 顶部：技能名 + 右侧冷却状态胶囊（零碰撞！）
            var cdPill = UiKit.CreatePill("CdPill", rt, cdBg, cdRim, 1.6f);
            var cdTxt = UiKit.CreateText("T", cdPill.transform, cdTag, 30, cdFg, TextAnchor.MiddleCenter, bold: true);
            cdTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            float cdW = Mathf.Max(164f, cdTxt.preferredWidth + 26f);
            UiKit.AnchorTopRight((RectTransform)cdPill.transform, rightPad, 14f, cdW, 42f);
            UiKit.Stretch((RectTransform)cdTxt.transform, 10f, 0f, 10f, 0f);

            var nm = UiKit.CreateText("Name", rt, name ?? "敌方技能", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, bold: true);
            nm.resizeTextForBestFit = true;
            nm.resizeTextMinSize = 26;
            nm.resizeTextMaxSize = 32;
            UiKit.AnchorTopLeft((RectTransform)nm.transform, textLeft, 14f, Mathf.Max(140f, textW - cdW - 12f), 42f);

            // 中部：技能正文（精准测高）
            var desc = UiKit.CreateText("Desc", rt, descText ?? "", 30, UiTheme.Hex(0xEDF4F2), TextAnchor.UpperLeft, bold: false);
            desc.horizontalOverflow = HorizontalWrapMode.Wrap;
            desc.verticalOverflow = VerticalWrapMode.Overflow;
            desc.lineSpacing = 1.22f;
            float descH = UiTooltipKit.MeasureWrappedHeight(desc, textW, minHeight: 38f, padY: 6f);
            UiKit.AnchorTopLeft((RectTransform)desc.transform, textLeft, 64f, textW, descH);

            float totalH = 64f + descH + 16f;
            if (!string.IsNullOrEmpty(gateNote))
            {
                var gn = UiKit.CreateText("GateNote", rt, "注：" + gateNote, 30, UiTheme.Hex(0xE8B478), TextAnchor.UpperLeft, bold: false);
                gn.horizontalOverflow = HorizontalWrapMode.Wrap;
                gn.verticalOverflow = VerticalWrapMode.Overflow;
                float gnH = UiTooltipKit.MeasureWrappedHeight(gn, textW, minHeight: 36f, padY: 4f);
                UiKit.AnchorTopLeft((RectTransform)gn.transform, textLeft, 64f + descH + 4f, textW, gnH);
                totalH = 64f + descH + 4f + gnH + 16f;
            }

            totalH = Mathf.Max(120f, totalH);
            var le = box.gameObject.AddComponent<LayoutElement>();
            le.minHeight = totalH;
            le.preferredHeight = totalH;
            le.flexibleWidth = 1f;
        }

        private static void AddStatusChipCard(
            RectTransform parent,
            float availWidth,
            string glyph,
            string title,
            string detail,
            string turnsTag,
            Color accentCol)
        {
            var box = UiTooltipKit.CreateSubCard("St_" + title, parent, TooltipTheme.Obsidian, leftAccentColor: accentCol);
            var rt = (RectTransform)box.transform;

            const float leftPad = 24f;
            const float badgeSz = 54f;
            const float rightPad = 16f;

            var badge = UiKit.CreateImage("Badge", rt, Color.white);
            badge.sprite = UiSprites.Circle(new Color(accentCol.r * 0.25f, accentCol.g * 0.25f, accentCol.b * 0.25f, 0.96f), accentCol, 2.2f, 56);
            UiKit.AnchorTopLeft((RectTransform)badge.transform, leftPad, 16f, badgeSz, badgeSz);
            var gTxt = UiKit.CreateText("G", badge.transform, glyph, 30, Color.Lerp(accentCol, Color.white, 0.25f), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)gTxt.transform);

            float turnW = 0f;
            if (!string.IsNullOrEmpty(turnsTag))
            {
                var tp = UiKit.CreatePill("Turns", rt, new Color(accentCol.r * 0.22f, accentCol.g * 0.22f, accentCol.b * 0.22f, 0.94f), accentCol, 1.5f);
                var tt = UiKit.CreateText("T", tp.transform, turnsTag, 30, Color.Lerp(accentCol, Color.white, 0.45f), TextAnchor.MiddleCenter, bold: true);
                tt.horizontalOverflow = HorizontalWrapMode.Overflow;
                turnW = Mathf.Max(124f, tt.preferredWidth + 26f);
                UiKit.AnchorTopRight((RectTransform)tp.transform, rightPad, 14f, turnW, 40f);
                UiKit.Stretch((RectTransform)tt.transform, 10f, 0f, 10f, 0f);
            }

            float textLeft = leftPad + badgeSz + 14f;
            float titleW = Mathf.Max(160f, availWidth - textLeft - rightPad - (turnW > 0f ? turnW + 10f : 0f));
            float detailW = Mathf.Max(180f, availWidth - textLeft - rightPad);

            var nm = UiKit.CreateText("Title", rt, title, 31, Color.Lerp(accentCol, Color.white, 0.35f), TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, textLeft, 14f, titleW, 40f);

            var dt = UiKit.CreateText("Detail", rt, detail, 30, UiTheme.Hex(0xDCECE8), TextAnchor.UpperLeft, bold: false);
            dt.horizontalOverflow = HorizontalWrapMode.Wrap;
            dt.verticalOverflow = VerticalWrapMode.Overflow;
            dt.lineSpacing = 1.18f;
            float detailH = UiTooltipKit.MeasureWrappedHeight(dt, detailW, minHeight: 34f, padY: 4f);
            UiKit.AnchorTopLeft((RectTransform)dt.transform, textLeft, 54f, detailW, detailH);

            float totalH = Mathf.Max(88f, 54f + detailH + 14f);
            var le = box.gameObject.AddComponent<LayoutElement>();
            le.minHeight = totalH;
            le.preferredHeight = totalH;
            le.flexibleWidth = 1f;
        }

        /// <summary>将所有局内状态（含 crossGuard / leaderGuard）完整翻译为中文结构化信息，杜绝任何英文原始 ID 泄漏！</summary>
        public static (string glyph, string title, string detail, string turnsTag, Color col) DescribeStatusStructured(
            StatusInstance s, int baseDef, int effDef, double defBreakPct)
        {
            string turns = s.TurnsLeft.HasValue ? $"剩 {s.TurnsLeft.Value} 回" : "本波常驻";
            switch (s.Kind)
            {
                case "shield": return ("盾", "灵能护盾", $"可吸收 {(int)s.Value} 点伤害", turns, UiTheme.Hex(0x6EE2FF));
                case "crossGuard": return ("壁", "十字铁壁", $"触发十字消珠减伤护佑（减伤 {Mathf.RoundToInt((float)(s.Value > 0.001 ? s.Value * 100.0 : 35.0))}%）", turns, UiTheme.Hex(0x64F0C2));
                case "leaderGuard": return ("阵", "队长护佑", $"触发队长条件获得全队减伤 {Mathf.RoundToInt((float)(s.Value * 100.0))}%", turns, UiTheme.Hex(0x7CE8FF));
                case "teamDamageBuff": return ("伤", "全队增伤", $"全队输出伤害提升至 ×{s.Value:0.##}", turns, UiTheme.Hex(0xFFD866));
                case "enemyDamageReduction": return ("减", "护体减伤", $"所受伤害降低 {Math.Round(s.Value * 100)}%", turns, UiTheme.Hex(0xA6D4F8));
                case "charge": return ("蓄", "蓄力重击", $"下回合发动 ×{s.Value:0.#} 威力重击", turns, UiTheme.Hex(0xFF725E));
                case "dot": return (s.Owner == "enemy" ? "灼" : "毒", s.Owner == "enemy" ? "烈焰灼烧" : "剧毒侵蚀", $"每回合造成 {(int)s.Value} 点持续伤害", turns, UiTheme.Hex(0xFF8C66));
                case "stun": return ("晕", "眩晕控制", "跳过下一次行动回合", turns, UiTheme.Hex(0xFFE066));
                case "enemyDefenseBreak": return ("破", "破甲弱防", $"防御降低 {Math.Round(defBreakPct * 100)}%（当前 {effDef} / 原 {baseDef}）", turns, UiTheme.Hex(0xFF9470));
                case "extraDragTime": return ("时", "转珠延时", $"本回合拖珠思考时间 +{s.Value:0.#} 秒", turns, UiTheme.Hex(0x74EC92));
                case "guaranteedCrit": return ("暴", "必中暴击", "下轮攻击必定触发暴击", turns, UiTheme.Hex(0xFFE464));
                case "elementDamageBuff": return ("强", $"{BalanceDatabase.ElementName(s.Element)}系强化", $"{BalanceDatabase.ElementName(s.Element)}属性伤害提升至 ×{s.Value:0.##}", turns, UiTheme.Hex(0x88DAFF));
                case "timeSqueeze": return ("缩", "时限压制", $"拖珠时间缩短 -{s.Value:0.#} 秒", turns, UiTheme.Hex(0xDA8AFF));
                case "healBlock": return ("禁", "禁疗诅咒", $"心珠回复效果衰减至 ×{s.Value:0.##}", turns, UiTheme.Hex(0xDA8AFF));
                case "skillSeal": return ("封", "封印灵技", $"槽位 {(int)s.Value + 1} 灵宠暂时无法释放主动技", turns, UiTheme.Hex(0xDA8AFF));
                case "atkDebuff": return ("弱", "攻击衰弱", $"造成伤害降低至 ×{s.Value:0.##}", turns, UiTheme.Hex(0xDA8AFF));
                case "enrage": return ("狂", "狂暴激怒", "敌方攻击力大幅提升", turns, UiTheme.Hex(0xFF6058));
                case "resolve": return ("凝", "凝意免控", "免疫眩晕与行动推迟控制", turns, UiTheme.Hex(0xB8D0DA));
                case "elementAbsorb": return ("吸", $"{BalanceDatabase.ElementName(s.Element)}属吸收", $"受到{BalanceDatabase.ElementName(s.Element)}属性攻击将转化为回复", turns, UiTheme.Hex(0x78D8FF));
                case "counterStrike": return ("反", "荆棘反击", "每次受到攻击后立刻发动反击", turns, UiTheme.Hex(0xFF9468));
                case "elementGate": return ("阵", "五行阵盾", $"首消需同时消除 {(int)s.Value} 种属性珠方可破盾", turns, UiTheme.Hex(0x78D8FF));
                case "comboGate": return ("锁", "连锁秘盾", $"首消需达到 {(int)s.Value} 连击以上方可造成伤害", turns, UiTheme.Hex(0x9AE6A0));
                case "damageVoid": return ("钝", "锋锐无效", $"单次伤害超过 {(int)s.Value} 归零，5 连及以上穿透", turns, UiTheme.Hex(0xFFC266));
                case "undying": return ("灭", "不灭执念", "承受致死伤害时保留 1 点生命，需补刀或灼烧斩杀", turns, UiTheme.Hex(0xFF8C84));
                case "comboAdd": return ("连", "连击加算", $"本回合消除结算额外 +{(int)s.Value} 连击", turns, UiTheme.Hex(0xFFE066));
                case "pierceVoid": return ("贯", "贯通无效", "全队攻击无视敌人伤害无效盾", turns, UiTheme.Hex(0xFF9EFF));
                case "pierceAbsorb": return ("破", "破除吸收", "全队攻击无视敌人属性吸收", turns, UiTheme.Hex(0x64F0FF));
                case "ctwFreeArrange": return ("定", "定格布阵", $"开启 {s.Value:0.#} 秒定格时间，可反复挪动多颗灵珠", turns, UiTheme.Hex(0xFFE680));
                case "damageAbsorb": return ("噬", "伤害吸收", $"单次伤害超过 {(int)s.Value} 将反哺敌方回血，需用破除吸收技能击穿", turns, UiTheme.Hex(0xFF72C6));
                default: return ("态", "战斗状态", "特殊战斗效果生效中", turns, UiTheme.Hex(0xA6D0D8));
            }
        }

        private static string FormatStatusLine(StatusInstance s, int baseDef, int effDef, double defBreakPct)
        {
            var d = DescribeStatusStructured(s, baseDef, effDef, defBreakPct);
            return $"{d.title} · {d.detail}（{d.turnsTag}）";
        }

        public void CloseEnemyDetail()
        {
            if (_enemyDetailLayer == null) return;
            UiKit.ClearChildren(_enemyDetailLayer);
            _enemyDetailLayer.gameObject.SetActive(false);
        }

        private static IEnumerator PulseScaleRoutine(RectTransform rt, float peak, float upDur, float downDur)
        {
            if (rt == null) yield break;
            float t = 0f;
            while (t < upDur && rt != null)
            {
                t += Time.deltaTime;
                rt.localScale = Vector3.one * Mathf.Lerp(1f, peak, BattleEasings.OutQuad(t / upDur));
                yield return null;
            }
            t = 0f;
            while (t < downDur && rt != null)
            {
                t += Time.deltaTime;
                rt.localScale = Vector3.one * Mathf.LerpUnclamped(peak, 1f, BattleEasings.OutBack(t / downDur));
                yield return null;
            }
            if (rt != null) rt.localScale = Vector3.one;
        }

        private static IEnumerator FlashTextColorRoutine(Text txt, Color flashCol, float dur)
        {
            if (txt == null) yield break;
            txt.color = flashCol;
            yield return new WaitForSeconds(dur);
            if (txt != null) txt.color = Color.white;
        }
    }
}
