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
        private RectTransform _enemyCdBadgeRt;
        private Text _enemyCdText;
        private RectTransform _enemyHitZoneRt;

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
        private Text _gateBarText;
        private RectTransform _stunHaloRt;
        private readonly List<RectTransform> _stunStars = new List<RectTransform>();
        private readonly Dictionary<string, RectTransform> _statusIconMap = new Dictionary<string, RectTransform>();
        private List<GateUnmet> _shortfall = new List<GateUnmet>();

        private sealed class MultChipView
        {
            public GameObject Go;
            public RectTransform Rt;
            public Image Bg;
            public Image Icon;
            public RectTransform IconRt;
            public Text Label;
            public RectTransform LabelRt;
        }

        // Drag timer bar & AAA Winged Sovereign Multiplier Crest + Color-Coded Chip Ribbon
        private RectTransform _dragBarRootRt;
        private Image _dragTrackImg;
        private RectTransform _dragFillRt;
        private Image _dragFillImg;
        private RectTransform _dragBrightRt;
        private Image _dragBrightImg;
        private RectTransform _dragSheenRt;
        private RectTransform _dragClockRt;
        private float _dragBarInnerW;
        private RectTransform _livePreviewRt;
        private Image _livePreviewBg;
        private RectTransform _liveCrestRt;
        private Image _livePreviewGlowImg;
        private Text _livePreviewText;
        private Text _livePreviewSubText;
        private RectTransform _liveComboTagRt;
        private RectTransform _liveHeroMultRt;
        private readonly MultChipView[] _multChips = new MultChipView[4];
        private Sprite _crownMainSp;
        private Sprite _crownCoSp;
        private Sprite _starSparkSp;
        private float _masterMultPunchT;
        private float _masterMultPeakScale = 1.18f;

        // HP animation state (shown fast, white delayed)
        private float _enemyShown = 1f;
        private float _enemyWhite = 1f;
        private float _enemyTarget = 1f;
        private float _enemyWhiteDelayLeft;

        private float _heroShown = 1f;
        private float _heroWhite = 1f;
        private float _heroTarget = 1f;
        private float _heroWhiteDelayLeft;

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

            // 2. 顶部居中对称敌方血条（558x30，端正平衡，内嵌敌名与右侧倒计时胶囊！）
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

            // 3. 整合在敌方血条右端头的紧凑倒计时胶囊（加厚饱满、26px 清晰易读）
            _enemyCdBadgeRt = UiKit.CreateRect("EnemyCdBadge", parent);
            _L.SetCenter(_enemyCdBadgeRt, _L.EnemyCdX, _L.EnemyCdY, 108f, 38f);
            var cdPill = UiKit.CreatePill("Frame", _enemyCdBadgeRt,
                UiTheme.Hex(0x3A2412, 0.96f), UiTheme.Hex(0xF0C86C, 0.96f), 2.0f);
            UiKit.Stretch((RectTransform)cdPill.transform);
            _enemyCdText = UiKit.CreateText("CdText", _enemyCdBadgeRt, "", _L.FontPx(21f),
                UiTheme.Hex(0xFFE9A8), TextAnchor.MiddleCenter, bold: true);
            _enemyCdText.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)_enemyCdText.transform, _L.Px(4f), 0f, _L.Px(4f), 0f);
            UiKit.AddOutline(_enemyCdText, UiTheme.Hex(0x1E1208), 1.6f);

            // 4. 敌方血条右下方（怪物正上方）横排清晰「弱点 + 抵抗」双胶囊（≥26px 大字，非阻塞穿透直达下方 EnemyHitZone 查详情）
            _enemyElementRowRt = UiKit.CreateRect("EnemyElementRow", parent);
            _L.SetCenter(_enemyElementRowRt, _L.EnemyTagX, _L.EnemyTagY, 272f, 44f);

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
                // 多目标波次：点击顶部敌方血条仍可查锁敌详情，场内点击直达各怪切换锁敌准星！
                _L.SetBox(_enemyHitZoneRt, _enemyHpBarLeft750, _L.EnemyHpBarY - 6f,
                    _enemyHpBarWidth750, _L.EnemyHpBarHeightVal + 18f);
            }
            else
            {
                _L.SetBox(_enemyHitZoneRt, BattleLayoutMetrics.LogicW * 0.48f, _L.SpriteZoneTop,
                    BattleLayoutMetrics.LogicW * 0.52f, Mathf.Max(40f, _L.SpriteZoneBottom - _L.SpriteZoneTop));
            }
        }

        /// <summary>多目标波次切换锁定目标后，立即同步顶部血条/名匾/弱点抵抗/倒计时与热区范围。</summary>
        public void RefreshEnemyTargetSwitch()
        {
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

            _gateBarText = UiKit.CreateText("GateBar", parent, "", _L.FontPx(21f),
                UiTheme.Hex(0xFFE9B0), TextAnchor.UpperCenter, bold: true);
            _L.SetBox((RectTransform)_gateBarText.transform, 24f, _L.EnemyStatusIconY + 30f,
                BattleLayoutMetrics.LogicW - 48f, 64f);
            UiKit.AddOutline(_gateBarText, UiTheme.Hex(0x2B1C10), 2.0f);
            _gateBarText.gameObject.SetActive(false);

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
            if (_enemyCdBadgeRt != null) { _enemyCdBadgeRt.transform.SetParent(parent, true); _enemyCdBadgeRt.transform.SetAsLastSibling(); }
            if (_enemyElementRowRt != null) { _enemyElementRowRt.transform.SetParent(parent, true); _enemyElementRowRt.transform.SetAsLastSibling(); }
            if (_heroHpText != null) { _heroHpText.transform.SetParent(parent, true); _heroHpText.transform.SetAsLastSibling(); }
            if (_shieldBadgeRt != null) { _shieldBadgeRt.transform.SetParent(parent, true); _shieldBadgeRt.transform.SetAsLastSibling(); }
            if (_heroHealBlockRt != null) { _heroHealBlockRt.transform.SetParent(parent, true); _heroHealBlockRt.transform.SetAsLastSibling(); }
        }

        public void BuildDragBar(Transform parent)
        {
            float pad = BattleLayoutMetrics.BoardFramePad;
            float barH = BattleLayoutMetrics.DragBarHeight;
            float inset = BattleLayoutMetrics.DragBarInset;
            float barW = _L.BoardW - inset * 2f;
            float barX = _L.BoardX + inset;
            float barY = _L.BoardY - pad + Mathf.Round((pad - barH) * 0.5f);

            _dragBarRootRt = UiKit.CreateRect("DragBarRoot", parent);
            _L.SetBox(_dragBarRootRt, barX, barY, barW, barH);

            _dragTrackImg = UiKit.CreatePill("Track", _dragBarRootRt,
                UiTheme.Hex(0x5F4B3A), UiTheme.Hex(0x6C5011), 2.5f);
            UiKit.Stretch((RectTransform)_dragTrackImg.transform);

            float innerPad = _L.Px(2.5f);
            _dragBarInnerW = Mathf.Max(8f, _L.Px(barW) - innerPad * 2f);
            float innerH = Mathf.Max(6f, _L.Px(barH) - innerPad * 2f);

            var fillClip = UiKit.CreateRect("FillClip", _dragBarRootRt);
            fillClip.anchorMin = new Vector2(0f, 0.5f);
            fillClip.anchorMax = new Vector2(0f, 0.5f);
            fillClip.pivot = new Vector2(0f, 0.5f);
            fillClip.anchoredPosition = new Vector2(innerPad, 0f);
            fillClip.sizeDelta = new Vector2(_dragBarInnerW, innerH);
            fillClip.gameObject.AddComponent<RectMask2D>();

            _dragFillImg = UiKit.CreatePill("FillBase", fillClip, UiTheme.Hex(0xE3A250), Color.clear, 0f);
            _dragFillRt = (RectTransform)_dragFillImg.transform;
            _dragFillRt.anchorMin = new Vector2(0f, 0.5f);
            _dragFillRt.anchorMax = new Vector2(0f, 0.5f);
            _dragFillRt.pivot = new Vector2(0f, 0.5f);
            _dragFillRt.anchoredPosition = Vector2.zero;
            _dragFillRt.sizeDelta = new Vector2(_dragBarInnerW, innerH);

            _dragBrightImg = UiKit.CreatePill("FillBright", fillClip, UiTheme.Hex(0xF6D16E), Color.clear, 0f);
            _dragBrightRt = (RectTransform)_dragBrightImg.transform;
            _dragBrightRt.anchorMin = new Vector2(0f, 0.5f);
            _dragBrightRt.anchorMax = new Vector2(0f, 0.5f);
            _dragBrightRt.pivot = new Vector2(0f, 0.5f);
            _dragBrightRt.anchoredPosition = new Vector2(_dragBarInnerW * 0.45f, 0f);
            _dragBrightRt.sizeDelta = new Vector2(_dragBarInnerW * 0.55f, innerH);

            var sheen = UiKit.CreateImage("Sheen", fillClip, new Color(1f, 1f, 1f, 0.24f));
            sheen.sprite = UiSprites.Pill(new Color(1f, 1f, 1f, 1f), Color.clear, 0f);
            sheen.type = Image.Type.Sliced;
            _dragSheenRt = (RectTransform)sheen.transform;
            _dragSheenRt.anchorMin = new Vector2(0f, 1f);
            _dragSheenRt.anchorMax = new Vector2(0f, 1f);
            _dragSheenRt.pivot = new Vector2(0f, 1f);
            _dragSheenRt.anchoredPosition = new Vector2(3f, -2f);
            _dragSheenRt.sizeDelta = new Vector2(_dragBarInnerW - 6f, Mathf.Max(4f, innerH * 0.34f));

            var clockImg = UiKit.CreateSpriteImage("DragClock", _dragBarRootRt,
                "subpackages/pkg-battle/images/ui/battle/battle_drag_clock.png", preserveAspect: true);
            _dragClockRt = (RectTransform)clockImg.transform;
            _dragClockRt.anchorMin = new Vector2(0f, 0.5f);
            _dragClockRt.anchorMax = new Vector2(0f, 0.5f);
            _dragClockRt.pivot = new Vector2(0.5f, 0.5f);
            _dragClockRt.anchoredPosition = new Vector2(_L.Px(2f), 0f);
            float csz = _L.Px(BattleLayoutMetrics.DragClockSize);
            _dragClockRt.sizeDelta = new Vector2(csz, csz);

            _dragBarRootRt.gameObject.SetActive(false);

            // 顶级 AAA 翼冠雕金总倍率计（告别平庸矩形框！翼冠纹章 + 49px 雕刻大倍率 + 下挂 4 枚分色皇冠/星耀胶囊）
            _crownMainSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_main.png");
            _crownCoSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_co.png");
            _starSparkSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge.png");
            var crestSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_mult_crest.png");

            _livePreviewRt = UiKit.CreateRect("MasterMultGroup", parent);
            _L.SetCenter(_livePreviewRt, BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY - 86f, 720f, 108f);

            // 1. 翼冠中心柔和光晕（Additive，高倍时随色阶炽亮）
            _livePreviewGlowImg = UiKit.CreateImage("CrestAura", _livePreviewRt, UiTheme.Hex(0xFFD65E, 0.35f));
            _livePreviewGlowImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) _livePreviewGlowImg.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)_livePreviewGlowImg.transform, 0f, _L.Px(18f), _L.Px(460f), _L.Px(96f));

            // 2. 4× 超采样雕金翼冠纹章底图（非矩形！左右金翼收尖）
            _livePreviewBg = UiKit.CreateImage("CrestBg", _livePreviewRt, Color.white);
            _livePreviewBg.sprite = crestSp != null
                ? crestSp
                : UiSprites.Pill(UiTheme.Hex(0x101E28, 0.94f), UiTheme.Hex(0xFFD55A, 0.96f), 2.4f);
            _livePreviewBg.preserveAspect = false;
            _liveCrestRt = UiKit.AnchorCenter((RectTransform)_livePreviewBg.transform, 0f, _L.Px(18f), _L.Px(540f), _L.Px(68f));

            // 3. 翼冠内：左连击标（FontPx 22）+ 右巨型雕金总倍率（FontPx 34 = 49px @ 1080p），成对动态居中零碰撞！
            _livePreviewSubText = UiKit.CreateText("ComboTag", _liveCrestRt, "", _L.FontPx(22f),
                UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleRight, bold: true);
            _livePreviewSubText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _liveComboTagRt = UiKit.AnchorCenter((RectTransform)_livePreviewSubText.transform, -_L.Px(74f), 0f, _L.Px(180f), _L.Px(38f));
            UiKit.AddOutline(_livePreviewSubText, UiTheme.Hex(0x0E0A04), 1.8f);

            _livePreviewText = UiKit.CreateText("HeroMult", _liveCrestRt, "", _L.FontPx(34f),
                UiTheme.Hex(0xFFE866), TextAnchor.MiddleLeft, useTitleFont: true, bold: true);
            _livePreviewText.horizontalOverflow = HorizontalWrapMode.Overflow;
            _liveHeroMultRt = UiKit.AnchorCenter((RectTransform)_livePreviewText.transform, _L.Px(62f), _L.Px(1f), _L.Px(220f), _L.Px(52f));
            UiKit.AddOutline(_livePreviewText, UiTheme.Hex(0x1D0A02), 2.8f);
            UiKit.AddShadow(_livePreviewText, new Color(0f, 0f, 0f, 0.72f), 0f, -2.5f);

            // 4. 下挂 4 枚预分配分色微胶囊（主队长金冠 / 副队长青冠 / 阵形烈焰 / 灵耀金星 / 连击翡翠，零 GC！）
            for (int i = 0; i < _multChips.Length; i++)
            {
                var bg = UiKit.CreatePill($"MultChip_{i}", _livePreviewRt, UiTheme.Hex(0x122630, 0.95f), UiTheme.Hex(0xFFE07A), 2.0f);
                var crt = UiKit.AnchorCenter((RectTransform)bg.transform, 0f, -_L.Px(32f), _L.Px(148f), _L.Px(34f));
                var ic = UiKit.CreateImage("Ic", crt, Color.white);
                ic.preserveAspect = true;
                var icRt = UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, _L.Px(22f), _L.Px(22f));
                ic.gameObject.SetActive(false);

                var lbl = UiKit.CreateText("Lbl", crt, "", _L.FontPx(21f), UiTheme.Hex(0xFFF8E6), TextAnchor.MiddleCenter, bold: true);
                lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
                var lrt = UiKit.AnchorCenter((RectTransform)lbl.transform, 0f, 0f, _L.Px(136f), _L.Px(30f));
                UiKit.AddOutline(lbl, UiTheme.Hex(0x091016), 1.5f);

                bg.gameObject.SetActive(false);
                _multChips[i] = new MultChipView
                {
                    Go = bg.gameObject,
                    Rt = crt,
                    Bg = bg,
                    Icon = ic,
                    IconRt = icRt,
                    Label = lbl,
                    LabelRt = lrt,
                };
            }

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

            // 2. 三星回合微胶囊直接内嵌于顶栏右侧（零垂挂第二行！）
            _starTurnChipRt = UiKit.CreateRect("StarTurnChip", parent);
            _L.SetCenter(_starTurnChipRt, BattleLayoutMetrics.LogicW * 0.5f + 162f, _L.HeaderY, 168f, 34f);

            _starTurnPillImg = UiKit.CreatePill("PillBg", _starTurnChipRt,
                UiTheme.Hex(0x1C4A32, 0.92f), UiTheme.Hex(0x8EE4A4, 0.90f), 1.8f, false, UiTheme.Hex(0xA8F0B8, 0.30f));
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

            // 主血量填充条（绿血条采用饱和翡翠绿 + 深墨描边，显著提升数字可读性）
            Color mainCol = isEnemy ? UiTheme.Hex(0xE24E43) : UiTheme.Hex(0x46BE58);
            mainImg = UiKit.CreateRoundedPanel("MainFill", trackRt, mainCol, Color.clear, isEnemy ? 10 : 18, 0f);
            mainImg.color = mainCol;
            mainImg.sprite = UiSprites.RoundedPanel(Color.white, Color.clear, isEnemy ? 10 : 18, 0f);
            mainImg.type = Image.Type.Sliced;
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

            // 敌人轻微呼吸（演出锁定时跳过）
            if (!_enemyAnimLock && _enemySpriteRt != null)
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

            // 血条快速跟随 + 损血白条延迟收缩 + 治疗涌升光浪驱动
            StepHpDisplay(ref _enemyShown, ref _enemyWhite, _enemyTarget, ref _enemyWhiteDelayLeft, dt);
            StepHpDisplay(ref _heroShown, ref _heroWhite, _heroTarget, ref _heroWhiteDelayLeft, dt);
            ApplyHpBarVisuals(_enemyHpWhiteRt, _enemyHpHealBandRt, _enemyHpMainRt, _enemyHpMainImg, _enemyHpSheenRt, _enemyHpInnerW, _enemyShown, _enemyWhite, _enemyTarget, true);
            ApplyHpBarVisuals(_heroHpWhiteRt, _heroHpHealBandRt, _heroHpMainRt, _heroHpMainImg, _heroHpSheenRt, _heroHpInnerW, _heroShown, _heroWhite, _heroTarget, false);

            StepHealWave(ref _heroHealWaveT, _heroHpHealWaveRt, _heroHpHealWaveImg, _heroHpGlowImg, _heroHpInnerW, _heroTarget, dt);
            StepHealWave(ref _enemyHealWaveT, _enemyHpHealWaveRt, _enemyHpHealWaveImg, null, _enemyHpInnerW, _enemyTarget, dt);

            if (_heroHealBlockRt != null && _heroHealBlockRt.gameObject.activeSelf)
            {
                float sc = 1f + 0.08f * Mathf.Sin(_idleTime * 5.2f);
                _heroHealBlockRt.localScale = Vector3.one * sc;
            }

            if (_masterMultPunchT > 0f && _livePreviewRt != null)
            {
                _masterMultPunchT = Mathf.Max(0f, _masterMultPunchT - dt);
                float u = 1f - _masterMultPunchT / 0.24f;
                float sc = Mathf.LerpUnclamped(_masterMultPeakScale, 1f, BattleEasings.OutBack(u));
                _livePreviewRt.localScale = Vector3.one * sc;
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
                shown = Mathf.MoveTowards(shown, target, dt * speed * Mathf.Max(rising ? 0.22f : 0.35f, Mathf.Abs(shown - target) * (rising ? 2.1f : 2.4f)));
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

            whiteRt.gameObject.SetActive(wWhite > 0.5f && white > shown + 0.002f);
            whiteRt.sizeDelta = new Vector2(wWhite, whiteRt.sizeDelta.y);

            if (healBandRt != null)
            {
                bool showHealBand = target > shown + 0.003f;
                healBandRt.gameObject.SetActive(showHealBand);
                if (showHealBand)
                {
                    healBandRt.sizeDelta = new Vector2(wTarget, healBandRt.sizeDelta.y);
                }
            }

            mainRt.gameObject.SetActive(wMain > 0.5f);
            mainRt.sizeDelta = new Vector2(wMain, mainRt.sizeDelta.y);
            mainImg.color = isEnemy
                ? (shown > 0.3f ? UiTheme.Hex(0xE24E43) : UiTheme.Hex(0xB83227))
                : (shown > 0.3f ? UiTheme.Hex(0x46BE58) : UiTheme.Hex(0xE24E43));

            sheenRt.gameObject.SetActive(wMain > 10f);
            sheenRt.sizeDelta = new Vector2(Mathf.Max(0f, wMain - 6f), sheenRt.sizeDelta.y);
        }

        public void SetDragBar(bool active, float leftRatio)
        {
            if (_dragBarRootRt == null) return;
            _dragBarRootRt.gameObject.SetActive(active);
            if (!active) return;

            float r = Mathf.Clamp01(leftRatio);
            bool low = r <= 0.25f;
            float fillW = Mathf.Max(_L.Px(8f), _dragBarInnerW * r);
            _dragFillRt.sizeDelta = new Vector2(fillW, _dragFillRt.sizeDelta.y);
            _dragFillImg.sprite = UiSprites.Pill(low ? UiTheme.Hex(0xD86A4A) : UiTheme.Hex(0xE3A250), Color.clear, 0f);

            bool showBright = !low && fillW > _L.Px(16f);
            _dragBrightRt.gameObject.SetActive(showBright);
            _dragSheenRt.gameObject.SetActive(showBright);
            if (showBright)
            {
                float brightW = Mathf.Min(fillW, Mathf.Max(_L.Px(12f), fillW * 0.55f));
                _dragBrightRt.anchoredPosition = new Vector2(fillW - brightW, 0f);
                _dragBrightRt.sizeDelta = new Vector2(brightW, _dragBrightRt.sizeDelta.y);
                _dragSheenRt.sizeDelta = new Vector2(Mathf.Max(0f, fillW - 6f), _dragSheenRt.sizeDelta.y);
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
        /// 顶级 AAA 翼冠雕金总倍率计 + 4 枚分色皇冠/星耀微胶囊（四档视觉跃迁：苍翠 &lt;3× → 鎏金 3..8× → 烈焰 8..18× → 紫金神威 18×+）。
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

            string multFmt = totalMult >= 100.0 ? $"×{totalMult:0}" : (totalMult >= 10.0 ? $"×{totalMult:0.#}" : $"×{totalMult:0.##}");
            string comboStr = isLiveDrag ? $"当前 {combo}连" : $"{combo}连击";
            _livePreviewSubText.text = comboStr;
            _livePreviewText.text = multFmt;

            // 四档顶级视觉阶梯色（翼冠染韵 + 中心 Additive 圣光 + 雕金大字阶跃）
            Color crestTint, auraCol, mainTxtCol, comboTxtCol;
            if (totalMult >= 18.0)
            {
                crestTint = UiTheme.Hex(0xF5D2FF);
                auraCol = UiTheme.Hex(0xE88AFF, 0.54f);
                mainTxtCol = UiTheme.Hex(0xFFF098);
                comboTxtCol = UiTheme.Hex(0xF6D2FF);
            }
            else if (totalMult >= 8.0)
            {
                crestTint = UiTheme.Hex(0xFFE0BA);
                auraCol = UiTheme.Hex(0xFF9638, 0.48f);
                mainTxtCol = UiTheme.Hex(0xFFE664);
                comboTxtCol = UiTheme.Hex(0xFFF0CA);
            }
            else if (totalMult >= 3.0)
            {
                crestTint = UiTheme.Hex(0xFFF6D6);
                auraCol = UiTheme.Hex(0xFFD65E, 0.36f);
                mainTxtCol = UiTheme.Hex(0xFFF08A);
                comboTxtCol = UiTheme.Hex(0xFFF5D8);
            }
            else
            {
                crestTint = UiTheme.Hex(0xDDFBF2);
                auraCol = UiTheme.Hex(0x6AF0C8, 0.28f);
                mainTxtCol = UiTheme.Hex(0xE6FFF4);
                comboTxtCol = UiTheme.Hex(0xCCF5E6);
            }

            _livePreviewBg.color = crestTint;
            _livePreviewText.color = mainTxtCol;
            _livePreviewSubText.color = comboTxtCol;
            if (_livePreviewGlowImg != null) _livePreviewGlowImg.color = auraCol;

            // 成对动态测量并居中（ComboTag + 12px 间距 + 巨型 HeroMult）
            float cw = _livePreviewSubText.preferredWidth;
            float mw = _livePreviewText.preferredWidth;
            float gapPx = _L.Px(12f);
            float pairW = cw + gapPx + mw;
            float startX = -pairW * 0.5f;
            if (_liveComboTagRt != null)
            {
                _liveComboTagRt.sizeDelta = new Vector2(cw + _L.Px(6f), _L.Px(38f));
                _liveComboTagRt.anchoredPosition = new Vector2(startX + cw * 0.5f, -_L.Px(1f));
            }
            if (_liveHeroMultRt != null)
            {
                _liveHeroMultRt.sizeDelta = new Vector2(mw + _L.Px(8f), _L.Px(52f));
                _liveHeroMultRt.anchoredPosition = new Vector2(startX + cw + gapPx + mw * 0.5f, _L.Px(2f));
            }
            if (_liveCrestRt != null)
            {
                // 锁定与 1280×216 (5.93:1) 原图严格一致的宽比，零拉伸变形且翼尖挺拔锐利
                float crestW = Mathf.Clamp(pairW + _L.Px(190f), _L.Px(432f), _L.Px(516f));
                _liveCrestRt.sizeDelta = new Vector2(crestW, _L.Px(80f));
            }

            // 下挂分色微胶囊自动横排居中（零重排 GC、自带主/副队长皇冠与灵耀星芒图标！）
            int chipCount = chips != null ? Mathf.Min(chips.Count, _multChips.Length) : 0;
            if (chipCount == 0 && !string.IsNullOrEmpty(breakdown))
            {
                // 兼容仅传字符串拆解的回退路径：按「 · 」拆分渲染为精致胶囊
                string[] parts = breakdown.Split(new[] { " · " }, StringSplitOptions.RemoveEmptyEntries);
                var fallback = new List<MultiplierChip>(Mathf.Min(parts.Length, 4));
                for (int i = 0; i < parts.Length && i < 4; i++)
                {
                    string pt = parts[i];
                    string kind = pt.Contains("主") ? "main"
                        : (pt.Contains("副") ? "co"
                        : (pt.Contains("灵耀") || pt.Contains("+珠") ? "star"
                        : (pt.Contains("连击") ? "combo" : "shape")));
                    fallback.Add(new MultiplierChip(kind, pt));
                }
                chips = fallback;
                chipCount = fallback.Count;
            }

            float chipGap = _L.Px(8f);
            float chipH = _L.Px(34f);
            float totalRowW = 0f;
            float[] widths = new float[chipCount];

            for (int i = 0; i < _multChips.Length; i++)
            {
                var cv = _multChips[i];
                if (cv == null || cv.Go == null) continue;
                if (i >= chipCount)
                {
                    cv.Go.SetActive(false);
                    continue;
                }

                var chip = chips[i];
                ResolveChipVisual(chip.Kind, out Color bgCol, out Color rimCol, out Color txtCol, out Sprite iconSp);
                cv.Bg.sprite = UiSprites.Pill(bgCol, rimCol, 1.8f);
                cv.Label.color = txtCol;
                cv.Label.text = chip.Label;

                bool hasIcon = iconSp != null;
                cv.Icon.gameObject.SetActive(hasIcon);
                if (hasIcon) cv.Icon.sprite = iconSp;

                float txtW = cv.Label.preferredWidth;
                float iconSlot = hasIcon ? _L.Px(26f) : 0f;
                float padX = _L.Px(12f);
                float w = padX * 2f + iconSlot + txtW;
                widths[i] = w;
                totalRowW += w + (i > 0 ? chipGap : 0f);

                cv.Rt.sizeDelta = new Vector2(w, chipH);
                if (hasIcon)
                {
                    cv.IconRt.anchoredPosition = new Vector2(-w * 0.5f + padX + _L.Px(10f), 0f);
                    cv.LabelRt.sizeDelta = new Vector2(txtW + _L.Px(4f), _L.Px(30f));
                    cv.LabelRt.anchoredPosition = new Vector2(-w * 0.5f + padX + iconSlot + txtW * 0.5f, 0f);
                }
                else
                {
                    cv.LabelRt.sizeDelta = new Vector2(txtW + _L.Px(4f), _L.Px(30f));
                    cv.LabelRt.anchoredPosition = Vector2.zero;
                }
                cv.Go.SetActive(true);
            }

            float maxRowW = _L.Px(710f);
            float rowScale = totalRowW > maxRowW && totalRowW > 1f ? Mathf.Clamp(maxRowW / totalRowW, 0.80f, 1f) : 1f;
            float cursorX = -totalRowW * 0.5f * rowScale;
            for (int i = 0; i < chipCount; i++)
            {
                var cv = _multChips[i];
                float sw = widths[i] * rowScale;
                cv.Rt.localScale = Vector3.one * rowScale;
                cv.Rt.anchoredPosition = new Vector2(cursorX + sw * 0.5f, -_L.Px(32f));
                cursorX += sw + chipGap * rowScale;
            }

            _livePreviewRt.gameObject.SetActive(true);
            if (punch)
            {
                _masterMultPunchT = 0.24f;
                _masterMultPeakScale = totalMult >= 8.0 ? 1.18f : 1.12f;
                _livePreviewRt.localScale = Vector3.one * _masterMultPeakScale;
            }
            else if (_masterMultPunchT <= 0f)
            {
                _livePreviewRt.localScale = Vector3.one;
            }
        }

        /// <summary>返回翼冠总倍率计的 750 逻辑坐标中心（供棋盘增伤珠金焰彗星直飞锁敌命中）。</summary>
        public Vector2 GetMasterMultCenter750() => new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY - 86f);

        /// <summary>棋盘灵耀增伤彗星飞入翼冠总倍率计瞬间的受能爆发弹跳与圣光炽亮。</summary>
        public void PulseStarSurgeImpact()
        {
            if (_livePreviewRt == null || !_livePreviewRt.gameObject.activeSelf) return;
            _masterMultPunchT = 0.24f;
            _masterMultPeakScale = 1.24f;
            _livePreviewRt.localScale = Vector3.one * 1.24f;
            if (_livePreviewGlowImg != null)
            {
                _livePreviewGlowImg.color = UiTheme.Hex(0xFFE678, 0.72f);
            }
        }

        private void ResolveChipVisual(string kind, out Color bg, out Color rim, out Color txt, out Sprite icon)
        {
            switch (kind)
            {
                case "main":
                    bg = UiTheme.Hex(0x3B2508, 0.96f); rim = UiTheme.Hex(0xFFD966, 0.98f); txt = UiTheme.Hex(0xFFF3B8); icon = _crownMainSp; return;
                case "co":
                    bg = UiTheme.Hex(0x0D2C42, 0.96f); rim = UiTheme.Hex(0x74DCFF, 0.98f); txt = UiTheme.Hex(0xDCF6FF); icon = _crownCoSp; return;
                case "shape":
                    bg = UiTheme.Hex(0x4A1812, 0.96f); rim = UiTheme.Hex(0xFFA252, 0.98f); txt = UiTheme.Hex(0xFFE8C4); icon = null; return;
                case "star":
                    bg = UiTheme.Hex(0x38280A, 0.96f); rim = UiTheme.Hex(0xFFEE82, 0.98f); txt = UiTheme.Hex(0xFFF8CA); icon = _starSparkSp; return;
                case "fua":
                    bg = UiTheme.Hex(0x36204E, 0.96f); rim = UiTheme.Hex(0xE89EFF, 0.98f); txt = UiTheme.Hex(0xFCE8FF); icon = null; return;
                default:
                    bg = UiTheme.Hex(0x0F322A, 0.96f); rim = UiTheme.Hex(0x6AF0C6, 0.96f); txt = UiTheme.Hex(0xDCFFF2); icon = null; return;
            }
        }

        public void HideMasterMultiplier()
        {
            _masterMultPunchT = 0f;
            if (_livePreviewRt != null)
            {
                _livePreviewRt.localScale = Vector3.one;
                _livePreviewRt.gameObject.SetActive(false);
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

            _starTurnPillImg.sprite = UiSprites.Pill(bg, rim, 2.4f, inner);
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
            float leftEdge = _L.EnemyHpCenterX - _L.EnemyHpBarWidthVal * 0.5f + 36f;
            _L.SetCenter((RectTransform)_enemyNameText.transform, leftEdge + 96f, _L.EnemyNameY, 192f, BattleLayoutMetrics.EnemyNamePlaqueH);
            float tw = _enemyNameText.preferredWidth / _L.Scale;
            float sc = tw > 184f ? 184f / tw : 1f;
            _enemyNameText.rectTransform.localScale = Vector3.one * sc;

            _L.EnemyStatusIconX = _L.EnemyHpCenterX - _L.EnemyHpBarWidthVal * 0.5f + 16f;
            _L.EnemyStatusIconY = _L.SpriteZoneTop + 14f;
            if (_enemyStatusRowRt != null)
            {
                _L.SetBox(_enemyStatusRowRt, _L.EnemyStatusIconX, _L.EnemyStatusIconY - 12f, 260f, 34f);
            }
            if (_gateBarText != null)
            {
                _L.SetBox((RectTransform)_gateBarText.transform, 24f, _L.SpriteZoneTop + 4f, BattleLayoutMetrics.LogicW - 48f, 48f);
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
                // 弱点+抵抗横排双胶囊贴合敌方血条右下方、怪物正上方；倒计时胶囊紧贴敌方血条右端头
                _L.EnemyTagX = 602f;
                _L.EnemyTagY = _L.EnemyAreaTop + 20f;
                _L.EnemyCdX = _L.EnemyHpCenterX + _L.EnemyHpBarWidthVal * 0.5f - 54f;
                _L.EnemyCdY = _L.EnemyHpBarY + _L.EnemyHpBarHeightVal * 0.5f;
            }
            else
            {
                float y = _L.EnemyCenterY;
                _L.EnemyTagY = y;
                _L.EnemyCdY = y;
            }
            if (_enemyElementRowRt != null) _L.SetCenter(_enemyElementRowRt, _L.EnemyTagX, _L.EnemyTagY, 248f, 38f);
            if (_enemyCdBadgeRt != null) _L.SetCenter(_enemyCdBadgeRt, _L.EnemyCdX, _L.EnemyCdY, 98f, 34f);
            if (_stunHaloRt != null) _L.SetCenter(_stunHaloRt, _L.EnemyCenterX, _L.EnemyCenterY - _enemyBaseSpriteH * 0.44f, 150f, 40f);
        }

        private void RefreshEnemyPhaseTicks()
        {
            if (_enemyPhaseTickRoot == null) return;
            UiKit.ClearChildren(_enemyPhaseTickRoot);
            var phases = _ctrl.Enemy.Def.Phases;
            if (phases == null || phases.Count == 0) return;
            float curRatio = _ctrl.Enemy.MaxHp > 0 ? (float)_ctrl.Enemy.Hp / _ctrl.Enemy.MaxHp : 0f;
            for (int i = 0; i < phases.Count; i++)
            {
                float m = (float)phases[i].HpThreshold;
                if (m <= 0.01f || m >= 0.99f) continue;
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

        private void RefreshEnemyElementTags(string element)
        {
            if (_enemyElementRowRt == null) return;
            UiKit.ClearChildren(_enemyElementRowRt);
            var db = BalanceDatabase.Instance;
            string weak = db.CounterElementOf(element);
            string resist = db.ResistedElementOf(element);
            bool weakBanned = _ctrl.BannedElements != null && _ctrl.BannedElements.Contains(weak);

            // 左「弱点」、右「抵抗」横排双胶囊紧落怪物上方，字号达标 ≥22px、带珠托高光（土/火等深色珠也一目了然）
            var weakTag = CreateElementTag(_enemyElementRowRt, weakBanned ? "弱封" : "弱点", weak, isWeak: true, isBanned: weakBanned);
            var resistTag = CreateElementTag(_enemyElementRowRt, "抵抗", resist, isWeak: false, isBanned: false);
            float gap = _L.Px(8f);
            float wWeak = weakTag.sizeDelta.x;
            float wResist = resistTag.sizeDelta.x;
            float totalW = wWeak + gap + wResist;
            float rowW = Mathf.Max(_L.Px(240f), totalW + _L.Px(6f));
            float rowH = Mathf.Max(weakTag.sizeDelta.y, resistTag.sizeDelta.y) + _L.Px(4f);
            _enemyElementRowRt.sizeDelta = new Vector2(rowW, rowH);
            UiKit.AnchorCenter(weakTag, -totalW * 0.5f + wWeak * 0.5f, 0f, wWeak, weakTag.sizeDelta.y);
            UiKit.AnchorCenter(resistTag, totalW * 0.5f - wResist * 0.5f, 0f, wResist, resistTag.sizeDelta.y);
        }

        private RectTransform CreateElementTag(Transform parent, string label, string element, bool isWeak, bool isBanned)
        {
            float orbSz = _L.Px(26f);
            float padX = _L.Px(11f);
            float padY = _L.Px(4f);
            float gap = _L.Px(5f);

            Color bgCol = isBanned
                ? UiTheme.Hex(0x36181C, 0.95f)
                : (isWeak ? UiTheme.Hex(0x132C24, 0.95f) : UiTheme.Hex(0x261B2B, 0.94f));
            Color rimCol = isBanned
                ? UiTheme.Hex(0xF08272, 0.96f)
                : (isWeak ? UiTheme.Hex(0xF5CE68, 0.96f) : UiTheme.Hex(0xC99890, 0.92f));
            Color txtCol = isBanned
                ? UiTheme.Hex(0xFFD6CE, 0.98f)
                : (isWeak ? UiTheme.Hex(0xFFF0AE, 0.98f) : UiTheme.Hex(0xF5E0DC, 0.96f));

            var tag = UiKit.CreatePill("ElTag_" + (isWeak ? "Weak_" : "Resist_") + element, parent,
                bgCol, rimCol, 2.0f);
            var rt = (RectTransform)tag.transform;

            var txt = UiKit.CreateText("Txt", rt, label, _L.FontPx(21f),
                txtCol, TextAnchor.MiddleLeft, bold: true);
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(txt, UiTheme.Hex(0x0B1216), 1.5f);
            float tw = txt.preferredWidth;
            float th = Mathf.Max(txt.preferredHeight, orbSz) + padY * 2f;
            float w = padX + tw + gap + orbSz + padX;
            rt.sizeDelta = new Vector2(w, th);

            var trt = (RectTransform)txt.transform;
            trt.anchorMin = trt.anchorMax = new Vector2(0f, 0.5f);
            trt.pivot = new Vector2(0f, 0.5f);
            trt.anchoredPosition = new Vector2(padX, 0f);
            trt.sizeDelta = new Vector2(tw + 4f, th);

            // 柔和亮底圆托：确保土/火等深色属性珠在深青/深梅底胶囊中依然高对比清透
            var orbBacking = UiKit.CreateImage("OrbBacking", rt, Color.white);
            orbBacking.sprite = UiSprites.Circle(new Color(1f, 0.97f, 0.88f, 0.24f), new Color(1f, 0.95f, 0.82f, 0.45f), 1.2f, 48);
            var obrt = (RectTransform)orbBacking.transform;
            obrt.anchorMin = obrt.anchorMax = new Vector2(0f, 0.5f);
            obrt.pivot = new Vector2(0.5f, 0.5f);
            obrt.anchoredPosition = new Vector2(padX + tw + gap + orbSz * 0.5f, 0f);
            obrt.sizeDelta = new Vector2(orbSz + _L.Px(3f), orbSz + _L.Px(3f));

            var orb = UiKit.CreateSpriteImage("Orb", rt, AssetLoader.OrbImagePath(element), preserveAspect: true);
            var ort = (RectTransform)orb.transform;
            ort.anchorMin = ort.anchorMax = new Vector2(0f, 0.5f);
            ort.pivot = new Vector2(0.5f, 0.5f);
            ort.anchoredPosition = new Vector2(padX + tw + gap + orbSz * 0.5f, 0f);
            ort.sizeDelta = new Vector2(orbSz, orbSz);

            return rt;
        }

        public void RefreshEnemyHp(bool snap = false)
        {
            var enemy = _ctrl.Enemy;
            float ratio = enemy.MaxHp > 0 ? Mathf.Clamp01((float)enemy.Hp / enemy.MaxHp) : 0f;
            if (_enemyHpText != null) _enemyHpText.text = $"{enemy.Hp} / {enemy.MaxHp}";
            if (snap)
            {
                _enemyTarget = _enemyShown = _enemyWhite = ratio;
                _enemyWhiteDelayLeft = 0f;
            }
            else
            {
                if (ratio < _enemyWhite && _enemyWhiteDelayLeft <= 0f) _enemyWhiteDelayLeft = BattleLayoutMetrics.AnimHpWhiteDelay;
                _enemyTarget = ratio;
            }
            RefreshEnemyPhaseTicks();
        }

        public void RefreshEnemyCd()
        {
            if (_enemyCdBadgeRt == null) return;
            var enemy = _ctrl.Enemy;
            if (enemy.Hp <= 0)
            {
                _enemyCdBadgeRt.gameObject.SetActive(false);
                return;
            }
            string label;
            if (enemy.Charging != null)
            {
                label = $"蓄力×{enemy.Charging.Mult:0.#}";
                _enemyCdText.color = UiTheme.Hex(0xFFE0A8);
                _host.StartCoroutine(PulseScaleRoutine(_enemyCdBadgeRt, 1.16f, 0.08f, BattleLayoutMetrics.AnimChargeWarn));
            }
            else
            {
                int nextSkillTurns = NextEnemySkillTurns();
                if (enemy.AttackCountdown > 1) label = $"{enemy.AttackCountdown}回合攻";
                else if (nextSkillTurns == 0) label = "将放技";
                else if (nextSkillTurns > 0) label = $"{nextSkillTurns}回技";
                else label = "每回攻";
                _enemyCdText.color = UiTheme.Hex(0xFFE9A8);
            }
            if (enemy.DmgReduction > 0.001) label += $" 减{Math.Round(enemy.DmgReduction * 100)}%";
            _enemyCdBadgeRt.gameObject.SetActive(true);
            _enemyCdText.text = label;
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

            if (_gateBarText != null)
            {
                _gateBarText.gameObject.SetActive(gateLines.Count > 0);
                if (gateLines.Count > 0) _gateBarText.text = string.Join("\n", gateLines);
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
            float h = _L.Px(36f);
            float padX = _L.Px(12f);
            var bg = UiKit.CreatePill("TStat", parent, UiTheme.Hex(0x1A120C, 0.92f),
                debuff ? UiTheme.Hex(0xE070FF) : UiTheme.Hex(0xFFC84A), 2.4f);
            var rt = (RectTransform)bg.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);

            string full = turns.HasValue ? $"{glyph} {text} {turns.Value}" : $"{glyph} {text}";
            var lbl = UiKit.CreateText("Lbl", rt, full, _L.FontPx(21f),
                debuff ? UiTheme.Hex(0xFFD6FF) : UiTheme.Hex(0xFFF0C8), TextAnchor.MiddleCenter, bold: true);
            lbl.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(lbl, UiTheme.Hex(0x1A120C), 1.4f);
            float w = lbl.preferredWidth + padX * 2.2f;
            rt.sizeDelta = new Vector2(w, h);
            UiKit.Stretch((RectTransform)lbl.transform, padX, 0, padX, 0);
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

        public void PlayEnemyHit(BattleFxController fx, string element, int damage, bool forceStrong = false)
        {
            bool strong = forceStrong || damage >= _ctrl.Enemy.MaxHp * 0.15f;
            Vector2 hitPos = _arenaStage != null ? _arenaStage.GetEnemyImpactPos750() : new Vector2(_L.EnemyCenterX, _L.EnemyCenterY);
            if (_arenaStage != null)
            {
                _arenaStage.TriggerEnemyHit(element, strong, fx);
            }
            else
            {
                FlashEnemyWhite(BattleLayoutMetrics.AnimEnemyWhiteFlash);
                _host.StartCoroutine(EnemyHitRecoilRoutine());
            }
            fx.Burst(
                hitPos.x + UnityEngine.Random.Range(-18f, 18f),
                hitPos.y + UnityEngine.Random.Range(-16f, 16f),
                UiTheme.ElementColor(element), count: strong ? 14 : 10, speed: strong ? 480f : 400f, size: 15f, life: 0.40f);
            if (strong)
            {
                fx.ShakeMedium();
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
            string weakKey = db.CounterElementOf(def.Element);
            string weak = BalanceDatabase.ElementName(weakKey);
            string resist = BalanceDatabase.ElementName(db.ResistedElementOf(def.Element));

            // 预收集技能与状态，动态计算最饱满紧凑的弹窗高度（彻底消灭 45% 底部空白）
            var skillIds = enemy.SkillIds != null && enemy.SkillIds.Count > 0 ? enemy.SkillIds : def.SkillIds;
            int validSkills = 0;
            if (skillIds != null)
            {
                for (int i = 0; i < skillIds.Count; i++)
                    if (SkillEngine.SkillForEnemy(skillIds[i], db) != null) validSkills++;
            }

            int baseDef = enemy.DefVal;
            double defBreakPct = _ctrl.EnemyDefBreakPct();
            int effDef = _ctrl.EnemyDefEffective();

            var enemyLines = new List<string>();
            var teamLines = new List<string>();
            var allStatuses = _ctrl.Statuses.All;
            for (int i = 0; i < allStatuses.Count; i++)
            {
                if (allStatuses[i].Owner == "enemy")
                    enemyLines.Add(FormatStatusLine(allStatuses[i], baseDef, effDef, defBreakPct));
                else if (allStatuses[i].Owner == "team")
                    teamLines.Add(FormatStatusLine(allStatuses[i], 0, 0, 0));
            }
            if (enemy.DmgReduction > 0.001 && !enemyLines.Exists(l => l.StartsWith("减伤")))
            {
                enemyLines.Add($"减伤 {Math.Round(enemy.DmgReduction * 100)}%" + (enemy.DmgReductionTurns > 0 ? $"（剩 {enemy.DmgReductionTurns} 回合）" : ""));
            }
            if (enemy.Charging != null && !enemyLines.Exists(l => l.StartsWith("蓄力")))
            {
                enemyLines.Add($"蓄力中（×{enemy.Charging.Mult:0.#}）");
            }

            float estBodyH = 44f
                + (validSkills > 0 ? validSkills * 168f : 72f)
                + (enemyLines.Count > 0 ? 54f + enemyLines.Count * 58f : 0f)
                + (teamLines.Count > 0 ? 54f + teamLines.Count * 58f : 0f)
                + 48f;
            float bodyH = Mathf.Clamp(estBodyH, 320f, 680f);
            const float cardW = 960f;
            const float innerW = 884f;
            const float heroH = 266f;
            float cardH = 104f + heroH + 18f + bodyH + 146f;

            var scrim = UiKit.CreateButton("DetailScrim", _enemyDetailLayer, "", UiTheme.Hex(0x051016, 0.78f), Color.white, 30, CloseEnemyDetail);
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = UiKit.CreateFlagshipModalFrame("DetailCard", _enemyDetailLayer, "jade", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, cardW, cardH);

            var plaque = UiKit.CreateNamePlaque("DetailPlaque", crt, "敌情详情", plate: "modal", width: 640f, height: 148f, fontSize: 50);
            UiKit.AnchorTop(plaque, -54f, 640f, 148f);

            var closeX = UiKit.CreateCloseButton(crt, CloseEnemyDetail);
            UiKit.AnchorTopRight((RectTransform)closeX.transform, 16f, 16f, 82f, 82f);

            // ── 1. 顶部玄玉鎏金敌将档案展台（实机敌将立绘 + 属性珠 + 三维数值 + 行动节拍 + 克制提示） ──
            var hero = UiKit.CreateFlagshipPanel("EnemyHeroDome", crt, "obsidian");
            var hrt = UiKit.AnchorTop((RectTransform)hero.transform, 104f, innerW, heroH);

            Color elCol = UiTheme.ElementColor(def.Element);
            var pFrame = UiKit.CreateRoundedPanel("PortFrame", hrt, UiTheme.Hex(0x0A1C24, 0.96f), UiTheme.ChampagneGold, 20, 2.4f);
            var pfrt = UiKit.AnchorTopLeft((RectTransform)pFrame.transform, 20f, 20f, 178f, 178f);
            var pAura = UiKit.CreateImage("Aura", pfrt, new Color(elCol.r, elCol.g, elCol.b, 0.44f));
            pAura.sprite = UiSprites.SoftRadialAura();
            UiKit.Stretch((RectTransform)pAura.transform, 4, 4, 4, 4);
            var pArt = UiKit.CreateSpriteImage("Art", pfrt, AssetLoader.EnemyImagePath(def.Id, def.Image), preserveAspect: true);
            UiKit.Stretch((RectTransform)pArt.transform, 10, 12, 10, 10);
            var orb = UiKit.CreateSpriteImage("ElOrb", pfrt, AssetLoader.OrbImagePath(def.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 6f, 6f, 42f, 42f);

            // 敌将名 + 波次胶囊
            var title = UiKit.CreateText("Title", hrt, BattleLayoutMetrics.FormatEnemyBattleName(def), 40,
                UiTheme.Hex(0xFFF9E6), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)title.transform, 218f, 18f, 460f, 50f);
            UiKit.AddOutline(title, UiTheme.Hex(0x061419), 2.2f);

            var wavePill = UiKit.CreatePill("WavePill", hrt, UiTheme.Hex(0x133B46, 0.96f), UiTheme.ChampagneGold, 1.6f);
            var wprt = UiKit.AnchorTopRight((RectTransform)wavePill.transform, 20f, 20f, 178f, 44f);
            var wpTxt = UiKit.CreateText("WT", wprt, $"第 {_ctrl.WaveIndex + 1}/{_ctrl.TotalWaves} 波", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)wpTxt.transform, 6, 0, 6, 0);

            // 三维数值条（HP / ATK / DEF）
            string defStr = defBreakPct > 0.001
                ? $"防 {effDef}(-{Math.Round(defBreakPct * 100)}%)"
                : $"防 {baseDef}";
            var statsPill = UiKit.CreatePill("StatsPill", hrt, UiTheme.Hex(0x091820, 0.92f), UiTheme.Hex(0xD9B66B, 0.58f), 1.6f);
            var sprt = UiKit.AnchorTopLeft((RectTransform)statsPill.transform, 218f, 76f, 646f, 48f);
            var statsTxt = UiKit.CreateText("Stats", sprt,
                $"生命 {enemy.Hp}/{enemy.MaxHp}   ·   攻击 {enemy.Atk}   ·   {defStr}",
                30, UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleLeft, bold: true);
            UiKit.Stretch((RectTransform)statsTxt.transform, 18, 2, 18, 2);

            // 行动节奏预测 + 属性克制/抵抗
            var nextSk = _ctrl.NextSkillCountdown();
            string rhythm;
            if (enemy.Charging != null)
                rhythm = $"蓄力中：下回合重击（×{enemy.Charging.Mult:0.#}）";
            else if (enemy.AttackCountdown > 1)
                rhythm = $"攻击推迟 · {enemy.AttackCountdown} 回合后出手";
            else if (nextSk.HasValue)
                rhythm = nextSk.Value.turns <= 0
                    ? $"下回合放技能 · {nextSk.Value.name}"
                    : $"{nextSk.Value.turns} 回合后放技能 · {nextSk.Value.name}";
            else
                rhythm = $"每 {enemy.AttackInterval} 回合普攻一次";

            var rhythmTxt = UiKit.CreateText("Rhythm", hrt, $"行动：{rhythm}", 30, UiTheme.Hex(0xBCE8DF), TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)rhythmTxt.transform, 218f, 134f, 646f, 40f);

            double ctrMul = db.Root.Combat.CounterMultiplier;
            double resMul = db.Root.Combat.CounteredMultiplier;
            var ctrLine = UiKit.CreateText("CounterInfo", hrt,
                $"{BalanceDatabase.ElementName(def.Element)}属性  |  弱点【{weak}】×{ctrMul:0.##}  ·  抵抗【{resist}】×{resMul:0.##}",
                30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorBottomLeft((RectTransform)ctrLine.transform, 24f, 16f, innerW - 48f, 40f);

            // ── 2. 可滚动内容槽（4× 内凹宣白托盘 + 雕边技能卡 + 中文化敌我状态） ──
            var bodyBox = UiKit.CreateFlagshipPanel("BodyBox", crt, "well");
            var brt = UiKit.AnchorTop((RectTransform)bodyBox.transform, 104f + heroH + 18f, innerW, bodyH);
            var (detailSr, _, content) = UiKit.CreateVerticalScrollView("DetailScroll", brt, 0f, 0f, 0f, 0f, spacing: 12f,
                padding: new RectOffset(22, 22, 16, 18));

            AddDetailSectionHeader(content, "◆ 敌方技能", UiTheme.TextTitle);
            if (validSkills > 0 && skillIds != null)
            {
                for (int i = 0; i < skillIds.Count; i++)
                {
                    string sid = skillIds[i];
                    var sk = SkillEngine.SkillForEnemy(sid, db);
                    if (sk == null) continue;
                    string cdHint = sk.Cd > 0 ? $"冷却 {sk.Cd} 回合" : "被动 / 即时";
                    int cdLeft = (enemy.SkillCds != null && i < enemy.SkillCds.Count) ? enemy.SkillCds[i] : 0;
                    string cdExtra = cdLeft > 0 ? $" · 剩余 {cdLeft}" : "";
                    string gateHint = _ctrl.CanEnemySkillFire(sid) ? "" : " · 当前无法释放";
                    AddEnemySkillRow(content, sid, sk.Name, $"{sk.Desc}\n{cdHint}{cdExtra}{gateHint}");
                }
            }
            else
            {
                AddDetailParagraph(content, "该敌人无特殊技能，专注高连击与属性克制即可快速击破！", UiTheme.TextSub);
            }

            if (enemyLines.Count > 0)
            {
                AddDetailSectionHeader(content, "◆ 敌方当前状态", UiTheme.Hex(0xA62022));
                for (int i = 0; i < enemyLines.Count; i++) AddDetailParagraph(content, "· " + enemyLines[i], UiTheme.Hex(0x7A241E));
            }

            if (teamLines.Count > 0)
            {
                AddDetailSectionHeader(content, "◆ 己方当前状态", UiTheme.Hex(0x185C52));
                for (int i = 0; i < teamLines.Count; i++) AddDetailParagraph(content, "· " + teamLines[i], UiTheme.Hex(0x164A46));
            }
            UiKit.FinalizeScrollLayout(detailSr, snapToTop: true);

            var closeBtn = UiKit.CreateActionButton("CloseBtn", crt, "知道了", null, 360f, 92f, "gold", CloseEnemyDetail, fontSize: 36);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 32f, 360f, 92f);
        }

        private static void AddDetailSectionHeader(RectTransform parent, string text, Color color)
        {
            var go = new GameObject("Sec_" + text, typeof(RectTransform), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = 40f;
            le.flexibleWidth = 1f;
            var t = UiKit.CreateText("T", go.transform, text, 32, color, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)t.transform);
        }

        private static void AddDetailParagraph(RectTransform parent, string text, Color color)
        {
            var box = UiKit.CreateFlagshipPanel("Para", parent, "porcelain");
            var le = box.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 52f;
            le.flexibleWidth = 1f;
            var t = UiKit.CreateText("T", box.transform, text, 30, color, TextAnchor.MiddleLeft, bold: true);
            UiKit.Stretch((RectTransform)t.transform, 18, 4, 18, 4);
        }

        private static void AddEnemySkillRow(RectTransform parent, string skillId, string name, string detail)
        {
            var box = UiKit.CreateFlagshipPanel("Sk_" + skillId, parent, "porcelain");
            var le = box.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = 156f;
            le.flexibleWidth = 1f;
            var rt = (RectTransform)box.transform;

            var iconBg = UiKit.CreateImage("IconBg", rt, Color.white);
            iconBg.sprite = UiSprites.Circle(UiTheme.Hex(0x173A44), UiTheme.ChampagneGold, 2.8f, 72);
            UiKit.AnchorTopLeft((RectTransform)iconBg.transform, 18f, 34f, 86f, 86f);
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
                    40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)glyph.transform);
            }

            var nm = UiKit.CreateText("Name", rt, name, 33, UiTheme.TextTitle, TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 120f, 14f, 680f, 40f);

            var desc = UiKit.CreateText("Desc", rt, detail, 30, UiTheme.TextSub, TextAnchor.UpperLeft);
            UiKit.Stretch((RectTransform)desc.transform, 120f, 12f, 18f, 56f);
        }

        private static string FormatStatusLine(StatusInstance s, int baseDef, int effDef, double defBreakPct)
        {
            string turns = s.TurnsLeft.HasValue ? $"（剩 {s.TurnsLeft.Value} 回合）" : "";
            switch (s.Kind)
            {
                case "shield": return $"护盾 {(int)s.Value}{turns}";
                case "crossGuard":
                    int cgPct = s.Value > 0.001 && s.Value <= 1.0 ? (int)Math.Round(s.Value * 100) : 35;
                    return $"十字铁壁（心珠十字减伤 {cgPct}%）{turns}";
                case "leaderGuard": return $"队长护阵（全队减伤 {Math.Round(s.Value * 100)}%）{turns}";
                case "teamDamageBuff": return $"全队增伤 ×{s.Value:0.##}{turns}";
                case "enemyDamageReduction": return $"减伤 {Math.Round(s.Value * 100)}%{turns}";
                case "charge": return $"蓄力 ×{s.Value:0.#}{turns}";
                case "dot": return $"{(s.Owner == "enemy" ? "灼烧" : "中毒")} {(int)s.Value}/回合{turns}";
                case "stun": return $"眩晕（跳过行动）{turns}";
                case "enemyDefenseBreak": return $"破防 -{Math.Round(defBreakPct * 100)}%（DEF {effDef}/{baseDef}）{turns}";
                case "extraDragTime": return $"转珠延时 +{s.Value:0.#}秒{turns}";
                case "guaranteedCrit": return $"必暴击{turns}";
                case "elementDamageBuff": return $"{BalanceDatabase.ElementName(s.Element)}属性强化 ×{s.Value:0.##}{turns}";
                case "timeSqueeze": return $"时间压缩 -{s.Value:0.#}秒{turns}";
                case "healBlock": return $"禁疗（心珠回复 ×{s.Value:0.##}）{turns}";
                case "skillSeal": return $"封技（槽位 {(int)s.Value + 1} 无法施放）{turns}";
                case "atkDebuff": return $"攻弱（伤害 ×{s.Value:0.##}）{turns}";
                case "enrage": return $"狂暴（攻击提升）{turns}";
                case "resolve": return $"凝意（免疫控制）{turns}";
                case "elementAbsorb": return $"吸收{BalanceDatabase.ElementName(s.Element)}属性{turns}";
                case "counterStrike": return $"反击态（每次出手反击）{turns}";
                case "elementGate": return $"五行阵盾（首消需 {(int)s.Value} 种属性）{turns}";
                case "comboGate": return $"连锁盾（首消需 {(int)s.Value} 连）{turns}";
                case "damageVoid": return $"锋锐无效（超 {(int)s.Value} 归零，5 连穿透）{turns}";
                case "undying": return $"不灭（致死保留 1 血）{turns}";
                default: return $"特殊状态{turns}";
            }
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
