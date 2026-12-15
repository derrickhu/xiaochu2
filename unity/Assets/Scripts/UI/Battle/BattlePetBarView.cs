using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>单个宠物槽位手势监听（区分点击弹出技能气泡 vs 向上滑动 ≥40px 释放主动技）。</summary>
    public sealed class PetSlotPointerHandler : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IPointerExitHandler
    {
        public int PetIndex;
        public Action<int, Vector2> OnDown;
        public Action<int, Vector2> OnDragMove;
        public Action<int, Vector2> OnUp;

        private bool _pressed;

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressed = true;
            OnDown?.Invoke(PetIndex, eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_pressed) return;
            OnDragMove?.Invoke(PetIndex, eventData.position);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pressed) return;
            _pressed = false;
            OnUp?.Invoke(PetIndex, eventData.position);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            // 允许手指滑出卡片外继续上滑施法，不在 Exit 中断
        }
    }

    /// <summary>
    /// 1:1 复刻 src/scenes/battle/BattlePetBar.ts + PetSkillReadyFx.ts + PetSkillPreviewBubble.ts：
    /// - 奶油雕花底板（battle_pet_panel.png），英雄血条压在底板顶部形成连体
    /// - 宠物槽位抬升在英雄血条之上：圆角背托 + 底对齐头像 + 1.12x 五行框 + 左上缺口内嵌真实棋盘属性珠（orb_{el}.png）
    ///   + 右下描边 Lv.X + 框内底部 9px 平滑充能条（满充变亮金 #FFD76A）+ 框下五星行（battle_pet_star.png）
    /// - 就绪动效：加法柔光 + 双层亮环 + 12 颗上升软光点（battle_skill_ready_mote.png）+ 头顶呼吸弹跳双箭头（battle_skill_ready_arrow.png）
    /// - 上滑施法（≥40 设计像素，拖拽时槽位跟手上提并放大 1.1x）+ 点按弹出双线奶油天蓝技能说明气泡（支持点击气泡释放或上滑释放）
    /// </summary>
    public sealed class BattlePetBarView
    {
        private const float FrameOrbCx = 46f / 256f;
        private const float FrameOrbCy = 46f / 256f;
        private const float FrameOrbDiam = 76f / 256f;
        private const int MoteCount = 12;
        private const float MoteRiseHz = 0.58f;
        private const float ChargeBarH750 = 17f;
        private const float TapSlop750 = 14f;

        private sealed class MoteState
        {
            public RectTransform Rt;
            public Image Img;
            public float Lane;
            public float Phase;
            public float SizeFrac;
            public float Drift;
        }

        private sealed class SlotView
        {
            public int Index;
            public RectTransform RootRt;
            public CanvasGroup CanvasGroup;
            public float BaseX750;
            public float BaseY750;

            public UiEnergyBar ChargeBar;
            public float ChargeDisp;
            public bool WasReady;

            public GameObject SealOverlayGo;

            // PetSkillReadyFx
            public GameObject ReadyFxGo;
            public Image ReadyGlowImg;
            public Image ReadyRingImg;
            public Image ReadyFlashImg;
            public RectTransform ReadyArrowRt;
            public Image ReadyArrowImg;
            public List<MoteState> Motes = new List<MoteState>();
            public float ReadyAnimT;
            public float ReadyFlashT;
            public Color FlashOverrideCol;
            public bool UseFlashOverride;
            public Color ElementColor;
            public Color LiveChargeColor;
            public string Element;
            public bool UseHandPaintedMote;
            public int LastMoteActState = -1;
            public bool ScaleDirty;

            // PAD 级无框消珠实时滚涨真实攻击力跳数（仅消珠/攻击态显隐，底缘无框纯字彻底不挡灵宠面部！）
            public GameObject LvPillGo;
            public GameObject CounterBadgeGo;
            public Text CounterBadgeTxt;
            public GameObject RollingMultGo;
            public RectTransform RollingMultRt;
            public Image RollingMultBg;
            public Text RollingMultTxt;
            public Text DetonationMultTagTxt;
            public float RollingPunchT;
            public float RollRestScale = 1f;
            public int RollFromValue;
            public int RollCurrentValue;
            public int RollTargetValue;
            public float RollAnimT;
            public float RollAnimDur;
            public RectTransform SubElementGemRt;
            public RectTransform LeaderCrownRt;
            public float LeaderCrownPunchT;
            public float PowerSurgePunchT;
            public float CastPopT;
            public bool AuditCastPopActive;
            public Coroutine DashCo;
        }

        private readonly BattleController _ctrl;
        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;
        private readonly Func<bool> _isBusy;
        private readonly Action<int> _onSkillCast;
        public Action<bool> OnBubbleVisibilityChanged;

        private RectTransform _panelRt;
        private RectTransform _slotsLayerRt;
        private RectTransform _previewLayerRt;
        private RectTransform _activeBubbleRt;
        private Coroutine _bubbleAutoDismiss;
        private readonly List<SlotView> _slots = new List<SlotView>();

        // Swipe / Tap tracking
        private int _swipeIdx = -1;
        private Vector2 _swipeStartScreen;
        private float _swipeMaxDistPx;
        private bool _swipeReadyAtStart;
        private float _canvasScale = 1f;

        public BattlePetBarView(
            BattleController ctrl, BattleLayoutMetrics layout, MonoBehaviour host,
            Func<bool> isBusy, Action<int> onSkillCast)
        {
            _ctrl = ctrl;
            _L = layout;
            _host = host;
            _isBusy = isBusy;
            _onSkillCast = onSkillCast;
        }

        private Sprite _cachedMoteSp;
        private Sprite _cachedArrowSp;
        private float _cachedPetSize750;

        public void Build(Transform parent)
        {
            // 1. Style A 青玉暗金紧凑宠物托盘（与下半棋盘底座一体融合，大幅节约竖向空间让给上方 5v1 战场）
            var panelImg = UiKit.CreateRoundedPanel("PetBarPanel", parent,
                UiTheme.Hex(0x182A36, 0.94f), UiTheme.Hex(0xC6A662, 0.46f), 16, 1.5f);
            _panelRt = (RectTransform)panelImg.transform;
            _L.SetCenter(_panelRt, BattleLayoutMetrics.LogicW * 0.5f, _L.PetBarPanelY, _L.PetBarPanelWVal, _L.PetBarPanelH);
            BattleSubCanvas.Attach(_panelRt, interactive: false);

            // 2. 宠物槽位层（独立交互 Sub-Canvas，隔离 5 宠充能与 60 颗就绪微粒，绝不波及棋盘与战区！）
            _slotsLayerRt = UiKit.CreateRect("PetSlotsLayer", parent);
            UiKit.Stretch(_slotsLayerRt);
            BattleSubCanvas.Attach(_slotsLayerRt, interactive: true);

            // 3. 技能预览气泡层（稍后由 RaisePreviewLayer 提到顶栏与名匾之上）
            _previewLayerRt = UiKit.CreateRect("SkillPreviewLayer", parent);
            UiKit.Stretch(_previewLayerRt);

            _slots.Clear();
            int count = _ctrl.Team.Count;
            if (count <= 0) return;

            float petSize = _L.PetSize;
            _cachedPetSize750 = petSize;
            float frameSize = petSize * BattleLayoutMetrics.PetFrameScale;
            float innerW = _L.PetBarPanelWVal - BattleLayoutMetrics.PetBarPanelPadX * 2f;
            float gap = count > 1 ? Mathf.Max(4f, (innerW - count * petSize) / (count - 1)) : 0f;
            float totalW = count * petSize + Mathf.Max(0, count - 1) * gap;
            float startX = (BattleLayoutMetrics.LogicW - totalW) * 0.5f + petSize * 0.5f;
            var pd = PlayerData.Instance;

            _cachedMoteSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_mote.png")
                ?? AssetLoader.TryGetCachedSprite("subpackages/pkg-fx/images/ui/fx/p_spark.png");
            _cachedArrowSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png");
            var addMat = BattleMaterials.Additive;
            int maxStar = Mathf.Clamp(BalanceDatabase.Instance?.Root?.Growth?.MaxPetStar ?? 5, 1, 5);
            float starGap750 = 2f;
            float starSize750 = Mathf.Min(
                BattleLayoutMetrics.PetStarRowH - 1f,
                Mathf.Floor((petSize - (maxStar - 1) * starGap750) / maxStar));
            float starRowW750 = maxStar * starSize750 + Mathf.Max(0, maxStar - 1) * starGap750;

            for (int i = 0; i < count; i++)
            {
                var pet = _ctrl.Team[i];
                float sx750 = startX + i * (petSize + gap);
                float sy750 = _L.PetBarY;
                Color elCol = UiTheme.ElementColor(pet.Def.Element);
                Color fxCol = BattleLayoutMetrics.FxElementColor(pet.Def.Element);

                var slotRoot = UiKit.CreateRect($"PetSlot_{i}", _slotsLayerRt);
                _L.SetCenter(slotRoot, sx750, sy750, petSize, frameSize);
                var cg = slotRoot.gameObject.AddComponent<CanvasGroup>();

                // 触摸热区（涵盖相框、顶部上滑区与底部星排，方便点击与上滑）
                var hit = UiKit.CreateImage("Hit", slotRoot, new Color(0, 0, 0, 0), raycast: true);
                UiKit.Stretch((RectTransform)hit.transform, -4f,
                    -_L.Px(BattleLayoutMetrics.PetFrameStarGap + BattleLayoutMetrics.PetStarRowH + 14f), -4f, -_L.Px(18f));
                var ptr = hit.gameObject.AddComponent<PetSlotPointerHandler>();
                ptr.PetIndex = i;
                ptr.OnDown = HandleSlotDown;
                ptr.OnDragMove = HandleSlotDrag;
                ptr.OnUp = HandleSlotUp;

                // 槽位暖玉宣纸高明度内底（共享单张 WhiteRounded(14) 贴图 + Image.color 染色，消除 5 次独立 CPU SDF 上传！）
                Color cardTint = Color.Lerp(UiTheme.Hex(0xDFEFE7), elCol, 0.16f);
                cardTint.a = 0.98f;
                var innerBg = UiKit.CreateTintedRoundedPanel("SlotBg", slotRoot, cardTint, 14);
                UiKit.AnchorCenter((RectTransform)innerBg.transform, 0f, 0f, _L.Px(petSize), _L.Px(petSize));

                var avatarClip = UiKit.CreateRect("AvatarClip", slotRoot);
                UiKit.AnchorCenter(avatarClip, 0f, 0f, _L.Px(petSize - 4f), _L.Px(petSize - 4f));
                avatarClip.gameObject.AddComponent<RectMask2D>();

                var glowTone = Color.Lerp(elCol, Color.white, 0.84f);
                glowTone.a = 0.78f;
                var auraImg = UiKit.CreateImage("AvatarAura", avatarClip, glowTone);
                auraImg.sprite = UiSprites.SoftGoldHalo();
                UiKit.AnchorCenter((RectTransform)auraImg.transform, 0f, _L.Px(8f), _L.Px(petSize * 1.18f), _L.Px(petSize * 1.18f));

                // 宠物高清头像（支持已穿戴皮肤与 1 局免费试穿皮肤，留出顶部头耳呼吸隙）
                string effSkinId = pd.EffectiveSkinOf(pet.Def.Id);
                var effSkinDef = !string.IsNullOrEmpty(effSkinId) ? BalanceDatabase.Instance.GetSkin(effSkinId) : null;
                bool isTrialSkin = effSkinDef != null && ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, pet.Def.Id);
                float avSz = _L.Px(petSize * 0.95f);
                var avImg = UiKit.CreateSpriteImage("Avatar", avatarClip,
                    AssetLoader.PetAvatarPath(pet.Def.Id, pet.Star, effSkinId), preserveAspect: true);
                var avRt = (RectTransform)avImg.transform;
                avRt.anchorMin = avRt.anchorMax = new Vector2(0.5f, 0.5f);
                avRt.pivot = new Vector2(0.5f, 0f);
                avRt.anchoredPosition = new Vector2(0f, -_L.Px((petSize - 4f) * 0.5f - 6f));
                avRt.sizeDelta = new Vector2(avSz, avSz);

                // 相框原图自带暗底；降低整层不透明度，让头像透出，亮边留给技能就绪态。
                var frameImg = UiKit.CreateSpriteImage("Frame", slotRoot, AssetLoader.PetFramePath(pet.Def.Element), preserveAspect: false);
                frameImg.color = new Color(1f, 1f, 1f, effSkinDef == null ? 0.62f : 0.46f);
                float framePx = _L.Px(frameSize);
                UiKit.AnchorCenter((RectTransform)frameImg.transform, 0f, 0f, framePx, framePx);
                if (effSkinDef != null)
                {
                    var sm = ShopLiveOpsService.ResolveSkinMeta(effSkinDef);
                    var skinFrame = UiKit.CreateSpriteImage("SkinThemeFrame", slotRoot,
                        $"images/ui/shop/battle_skin_frame_{sm.ThemeKey}.png", preserveAspect: false, raycast: false, sliced: true);
                    skinFrame.color = new Color(1f, 1f, 1f, 0.72f);
                    UiKit.AnchorCenter((RectTransform)skinFrame.transform, 0f, 0f, framePx * 1.03f, framePx * 1.03f);

                    Color badgeFill = sm.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0x8E1C1E, 0.96f)
                        : (sm.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x1E3D76, 0.96f)
                        : (sm.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x186058, 0.96f) : UiTheme.Hex(0x1B1D26, 0.96f)));
                    Color badgeRim = sm.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0xB8E8FF) : UiTheme.Hex(0xFFE082);
                    var perkPill = UiKit.CreatePill("SkinPerkTag", slotRoot, badgeFill, badgeRim, 1.6f);
                    var pprt = (RectTransform)perkPill.transform;
                    pprt.anchorMin = pprt.anchorMax = new Vector2(0.5f, 0.5f);
                    pprt.pivot = new Vector2(1f, 1f);
                    pprt.anchoredPosition = new Vector2(_L.Px(petSize * 0.5f - 1f), _L.Px(petSize * 0.5f - 2f));
                    pprt.sizeDelta = new Vector2(_L.Px(48f), _L.Px(26f));
                    var pt = UiKit.CreateText("T", pprt, isTrialSkin ? "试穿" : sm.PerkShortTag, _L.FontPx(21f),
                        UiTheme.Hex(0xFFF6D4), TextAnchor.MiddleCenter, bold: true);
                    pt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.Stretch((RectTransform)pt.transform, 2, 0, 2, 0);
                    UiKit.AddOutline(pt, UiTheme.Hex(0x091218), 1.4f);
                }
                else if (pet.IsAssist || pet.IsResonated)
                {
                    Color badgeFill = pet.IsAssist ? UiTheme.Hex(0x145E6C, 0.96f) : UiTheme.Hex(0x1C6A50, 0.96f);
                    Color badgeRim = pet.IsAssist ? UiTheme.Hex(0x9EF2FF) : UiTheme.Hex(0xA4F4D8);
                    var modePill = UiKit.CreatePill(pet.IsAssist ? "AssistTag" : "ResonanceTag", slotRoot, badgeFill, badgeRim, 1.6f);
                    var mprt = (RectTransform)modePill.transform;
                    mprt.anchorMin = mprt.anchorMax = new Vector2(0.5f, 0.5f);
                    mprt.pivot = new Vector2(1f, 1f);
                    mprt.anchoredPosition = new Vector2(_L.Px(petSize * 0.5f - 1f), _L.Px(petSize * 0.5f - 2f));
                    mprt.sizeDelta = new Vector2(_L.Px(48f), _L.Px(26f));
                    var mt = UiKit.CreateText("T", mprt, pet.IsAssist ? "助战" : "共鸣", _L.FontPx(21f),
                        UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, bold: true);
                    mt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.Stretch((RectTransform)mt.transform, 2, 0, 2, 0);
                    UiKit.AddOutline(mt, UiTheme.Hex(0x08161C), 1.4f);
                }

                // ★ 原版关键细节：把棋盘同源属性珠嵌进相框左上角抠除的圆槽中！
                float orbDiamPx = framePx * FrameOrbDiam;
                float orbX = -framePx * 0.5f + framePx * FrameOrbCx;
                float orbY = framePx * 0.5f - framePx * FrameOrbCy;
                var cornerOrb = UiKit.CreateSpriteImage("CornerOrb", slotRoot, AssetLoader.OrbImagePath(pet.Def.Element), preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)cornerOrb.transform, orbX, orbY, orbDiamPx, orbDiamPx);

                // 主队长(0号位金冠) / 副队长(尾位/助战青冠) 精致皇冠徽标（嵌于左上角珠右侧上沿，零碰撞 ReadyArrow/SkinTag/HeroBar！）
                RectTransform leaderCrownRt = null;
                bool isMainLeaderSlot = i == 0;
                bool isCoLeaderSlot = i == _ctrl.CoLeaderSlotIndex && i > 0;
                if (isMainLeaderSlot || isCoLeaderSlot)
                {
                    string crownPath = isMainLeaderSlot
                        ? "subpackages/pkg-battle/images/ui/battle/badge_crown_main.png"
                        : "subpackages/pkg-battle/images/ui/battle/badge_crown_co.png";
                    var crownImg = UiKit.CreateSpriteImage(isMainLeaderSlot ? "MainLeaderCrown" : "CoLeaderCrown",
                        slotRoot, crownPath, preserveAspect: true);
                    leaderCrownRt = UiKit.AnchorCenter((RectTransform)crownImg.transform,
                        orbX + orbDiamPx * 0.86f, orbY + _L.Px(3f), _L.Px(24f), _L.Px(24f));
                }

                // 实时对敌克制/抵抗微箭标（紧贴左上角属性珠下方左框沿，无笨重方盒、零挡灵宠面部，一眼指导本回合消珠与换队策略！）
                var ctrMist = UiKit.CreateImage("CounterBadge", slotRoot, UiTheme.Hex(0x061218, 0.56f));
                ctrMist.sprite = UiSprites.SoftGoldHalo();
                var ctrRt = UiKit.AnchorCenter((RectTransform)ctrMist.transform, orbX, _L.Px(6f), _L.Px(26f), _L.Px(24f));
                var ctrTxt = UiKit.CreateText("Arrow", ctrRt, "", _L.FontPx(21f),
                    UiTheme.Hex(0xFFE65A), TextAnchor.MiddleCenter, bold: true);
                ctrTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Stretch((RectTransform)ctrTxt.transform);
                UiKit.AddOutline(ctrTxt, UiTheme.Hex(0x081810), 2.2f);
                ctrMist.gameObject.SetActive(false);

                // UR 灵宠副属性双打点晶珠徽记（嵌于左下角充能条上方、与右下 LvPill 水平对称，一眼看清 UR 双属性出击！）
                RectTransform subGemRt = null;
                if (!string.IsNullOrEmpty(pet.SubElement))
                {
                    float subGem750 = 26f;
                    var subRing = UiKit.CreateImage("SubElementGem", slotRoot, Color.white);
                    subRing.sprite = UiSprites.Circle(UiTheme.Hex(0x101B24, 0.96f), UiTheme.Hex(0xFFE07A, 0.98f), 2.0f, 40);
                    subGemRt = UiKit.AnchorCenter((RectTransform)subRing.transform,
                        -_L.Px(petSize * 0.5f - 18f),
                        -_L.Px(petSize * 0.5f - ChargeBarH750 - 17f),
                        _L.Px(subGem750), _L.Px(subGem750));
                    var subOrb = UiKit.CreateSpriteImage("Orb", subGemRt, AssetLoader.OrbImagePath(pet.SubElement), preserveAspect: true);
                    UiKit.AnchorCenter((RectTransform)subOrb.transform, 0f, 0f, _L.Px(subGem750 - 5f), _L.Px(subGem750 - 5f));
                }

                // 顶级 AAA 五层液态晶玉充能条（4× 鎏金凹槽 + 4段晶体刻度 + 曲面玻璃高光 + 斜向流动圣光 + 尖端灵能火星，满充跃升流金！）
                float barW750 = petSize - 6f;
                float barWpx = _L.Px(barW750);
                float barHpx = _L.Px(ChargeBarH750);
                float initRatio = Mathf.Clamp01((float)pet.Charge / Mathf.Max(1, pet.ChargeMax));
                Color chargeCol = Color.Lerp(elCol, fxCol, 0.35f);
                var chargeBar = UiEnergyBar.Create(
                    "ChargeEnergyBar",
                    slotRoot,
                    barWpx,
                    barHpx,
                    chargeCol,
                    initRatio,
                    dragStyle: false,
                    segmentCount: 4,
                    showSheen: true,
                    showTipSpark: true);
                UiKit.AnchorCenter(chargeBar.RectTransform, 0f, -_L.Px(petSize * 0.5f - ChargeBarH750 * 0.5f - 2f), barWpx, barHpx);

                // 框内右下角（充能条正上方）清晰高对比 Lv.X 胶囊（1080p ≥26px 字号底线）
                var lvPill = UiKit.CreatePill("LvPill", slotRoot, UiTheme.Hex(0x0B1922, 0.94f), UiTheme.Hex(0xE5C170, 0.42f), 1f);
                var lvPillRt = (RectTransform)lvPill.transform;
                lvPillRt.anchorMin = lvPillRt.anchorMax = new Vector2(0.5f, 0.5f);
                lvPillRt.pivot = new Vector2(1f, 0f);
                lvPillRt.anchoredPosition = new Vector2(_L.Px(petSize * 0.5f - 4f), -_L.Px(petSize * 0.5f - ChargeBarH750 - 4f));
                lvPillRt.sizeDelta = new Vector2(_L.Px(68f), _L.Px(26f));

                var lvTxt = UiKit.CreateText("LvText", lvPillRt, $"Lv.{pet.Level}", _L.FontPx(21f),
                    UiTheme.Hex(0xFFF3CF), TextAnchor.MiddleCenter, bold: true);
                lvTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.Stretch((RectTransform)lvTxt.transform, 2, 0, 2, 0);
                UiKit.AddOutline(lvTxt, UiTheme.Hex(0x071016), 1.6f);

                // 相框下方清晰五星托盘（共享单张 WhitePill 贴图，0 额外 CPU SDF）
                int starCount = Mathf.Clamp(pet.Star, 1, maxStar);
                float starY750 = -(frameSize * 0.5f + BattleLayoutMetrics.PetFrameStarGap + BattleLayoutMetrics.PetStarRowH * 0.5f);
                var starTray = UiKit.CreateTintedPill("StarTray", slotRoot, UiTheme.Hex(0x0D1B24, 0.90f));
                var starTrayRt = UiKit.AnchorCenter((RectTransform)starTray.transform, 0f, _L.Px(starY750),
                    _L.Px(starRowW750 + 8f), _L.Px(BattleLayoutMetrics.PetStarRowH));
                var starRow = UiKit.CreateStarRow(starTrayRt, starCount, maxStar, _L.Px(starSize750), _L.Px(starGap750), darkBg: true);
                UiKit.AnchorCenter(starRow, 0f, 0f, starRow.sizeDelta.x, starRow.sizeDelta.y);

                // 蓄能/增伤闪光片（复用共享 WhiteRounded(18)，首帧默认隐身）
                var flashImg = UiKit.CreateTintedRoundedPanel("ReadyFlash", slotRoot, new Color(fxCol.r, fxCol.g, fxCol.b, 0f), 18);
                if (addMat != null) flashImg.material = addMat;
                UiKit.AnchorCenter((RectTransform)flashImg.transform, 0f, 0f, _L.Px(petSize), _L.Px(petSize));
                flashImg.gameObject.SetActive(false);

                // 首帧跳过 SealOverlay / SkillReadyFx(含 12 颗微粒 + 2 层 SDF 光环) / RollingMultPill / DetonationMultTag，
                // 削减 ~80 个首帧不可见 GO 与 10 次 CPU SDF 纹理生成；由第 1~5 帧每帧静默预热 1 槽或首次就绪/滚伤按需即时构建！
                var sv = new SlotView
                {
                    Index = i,
                    RootRt = slotRoot,
                    CanvasGroup = cg,
                    BaseX750 = sx750,
                    BaseY750 = sy750,
                    ChargeBar = chargeBar,
                    ChargeDisp = initRatio,
                    WasReady = _ctrl.CanCastSkill(i),
                    ReadyFlashImg = flashImg,
                    ElementColor = fxCol,
                    LiveChargeColor = Color.Lerp(UiTheme.ElementColor(pet.Def.Element), fxCol, 0.35f),
                    Element = ElementalVfxCatalog.NormalizeElement(pet.Def.Element),
                    LvPillGo = lvPill.gameObject,
                    CounterBadgeGo = ctrMist.gameObject,
                    CounterBadgeTxt = ctrTxt,
                    SubElementGemRt = subGemRt,
                    LeaderCrownRt = leaderCrownRt,
                };
                _slots.Add(sv);
                if (sv.WasReady) EnsureSlotReadyFxBuilt(sv);
            }
            RefreshEnemyCounterIndicators();
        }

        /// <summary>进局内第 1~5 帧每帧静默预热 1 个灵宠槽的就绪动效与滚伤面板，首帧 0 开销且首回合就绪 0 顿挫。</summary>
        public void WarmDeferredSlotStep(int slotIdx)
        {
            if (slotIdx < 0 || slotIdx >= _slots.Count) return;
            var sv = _slots[slotIdx];
            EnsureSlotReadyFxBuilt(sv);
            EnsureSlotRollingBuilt(sv);
        }

        private void EnsureSlotSealBuilt(SlotView sv)
        {
            if (sv == null || sv.SealOverlayGo != null || sv.RootRt == null) return;
            float petSize = _cachedPetSize750 > 1f ? _cachedPetSize750 : _L.PetSize;
            var sealBg = UiKit.CreateRoundedPanel("SealOverlay", sv.RootRt, new Color(0.14f, 0.08f, 0.22f, 0.62f), UiTheme.Hex(0xC06CF0), 16, 2.5f);
            UiKit.AnchorCenter((RectTransform)sealBg.transform, 0f, 0f, _L.Px(petSize), _L.Px(petSize));
            var sealTxt = UiKit.CreateText("SealTxt", sealBg.transform, "封", _L.FontPx(34f), UiTheme.Hex(0xE0B0FF), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)sealTxt.transform);
            UiKit.AddOutline(sealTxt, Color.black, 2f);
            sealBg.gameObject.SetActive(false);
            sv.SealOverlayGo = sealBg.gameObject;
        }

        private void EnsureSlotReadyFxBuilt(SlotView sv)
        {
            if (sv == null || sv.ReadyFxGo != null || sv.RootRt == null) return;
            float petSize = _cachedPetSize750 > 1f ? _cachedPetSize750 : _L.PetSize;
            var addMat = BattleMaterials.Additive;
            if (_cachedMoteSp == null)
            {
                _cachedMoteSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_mote.png")
                    ?? AssetLoader.LoadSpriteSync("subpackages/pkg-fx/images/ui/fx/p_spark.png");
            }
            if (_cachedArrowSp == null)
            {
                _cachedArrowSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png");
            }
            Color fxCol = sv.ElementColor;

            var readyGo = new GameObject("SkillReadyFx", typeof(RectTransform));
            readyGo.transform.SetParent(sv.RootRt, false);
            var readyRt = (RectTransform)readyGo.transform;
            UiKit.AnchorCenter(readyRt, 0f, 0f, _L.Px(petSize), _L.Px(petSize));

            // 共享纯白可染色中空圆角光环（5 属性共用单张贴图，消除 5 次独立 CPU SDF 上传！）
            var glowImg = UiKit.CreateImage("ReadyGlow", readyRt, new Color(fxCol.r, fxCol.g, fxCol.b, 0.45f));
            glowImg.sprite = UiSprites.WhiteRoundedBorder(22, 9f);
            glowImg.type = Image.Type.Sliced;
            if (addMat != null) glowImg.material = addMat;
            UiKit.AnchorCenter((RectTransform)glowImg.transform, 0f, 0f, _L.Px(petSize + 10f), _L.Px(petSize + 10f));

            var ringImg = UiKit.CreateImage("ReadyRing", readyRt, Color.white);
            ringImg.sprite = UiSprites.RoundedPanel(Color.clear, fxCol, 18, 4f, Color.Lerp(fxCol, Color.white, 0.4f), 4f);
            ringImg.type = Image.Type.Sliced;
            UiKit.AnchorCenter((RectTransform)ringImg.transform, 0f, 0f, _L.Px(petSize + 4f), _L.Px(petSize + 4f));

            var elMoteSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.MoteSpritePath(sv.Element));
            bool useHandPaintedMote = elMoteSp != null;
            sv.UseHandPaintedMote = useHandPaintedMote;
            sv.Motes.Clear();
            for (int m = 0; m < MoteCount; m++)
            {
                var mImg = UiKit.CreateImage($"Mote_{m}", readyRt, useHandPaintedMote ? Color.white : fxCol);
                mImg.sprite = useHandPaintedMote ? elMoteSp : (_cachedMoteSp != null ? _cachedMoteSp : UiSprites.WhiteCircle(24));
                mImg.preserveAspect = true;
                if (!useHandPaintedMote && addMat != null) mImg.material = addMat;
                var mRt = UiKit.AnchorCenter((RectTransform)mImg.transform, 0f, 0f, _L.Px(18f), _L.Px(18f));
                sv.Motes.Add(new MoteState
                {
                    Rt = mRt,
                    Img = mImg,
                    Lane = 0.08f + (m / (float)(MoteCount - 1)) * 0.84f,
                    Phase = (m * 0.37f) % 1f,
                    SizeFrac = (useHandPaintedMote ? 0.165f : 0.11f) * (0.86f + (m % 3) * 0.11f),
                    Drift = m * 1.3f,
                });
            }

            float arrowSzPx = _L.Px(petSize * 0.25f);
            var arrowImg = UiKit.CreateImage("ReadyArrow", readyRt, fxCol);
            arrowImg.sprite = _cachedArrowSp;
            arrowImg.preserveAspect = true;
            var arrowRt = UiKit.AnchorCenter((RectTransform)arrowImg.transform, 0f, _L.Px(petSize * 0.5f - petSize * 0.14f), arrowSzPx, arrowSzPx);
            readyGo.SetActive(false);

            sv.ReadyFxGo = readyGo;
            sv.ReadyGlowImg = glowImg;
            sv.ReadyRingImg = ringImg;
            sv.ReadyArrowRt = arrowRt;
            sv.ReadyArrowImg = arrowImg;
        }

        private void EnsureSlotRollingBuilt(SlotView sv)
        {
            if (sv == null || sv.RollingMultGo != null || sv.RootRt == null) return;
            float petSize = _cachedPetSize750 > 1f ? _cachedPetSize750 : _L.PetSize;
            // PAD 级无框放大版滚涨攻击力：30px 粗描边锐利数字 + 轻羽暗雾，五槽统一等高不挤扁，手机端一眼看清每只灵宠的伤害暴涨！
            float rollY = -_L.Px(petSize * 0.5f - ChargeBarH750 - 20f);
            var rollBg = UiKit.CreateImage("RollingMultPill", sv.RootRt, UiTheme.Hex(0x061016, 0.72f));
            rollBg.sprite = UiSprites.SoftGoldHalo();
            var rollRt = UiKit.AnchorCenter((RectTransform)rollBg.transform,
                0f, rollY, _L.Px(petSize + 14f), _L.Px(46f));
            var rollTxt = UiKit.CreateText("Val", rollRt, "", _L.FontPx(30f),
                UiTheme.Hex(0xFFF3B8), TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
            rollTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)rollTxt.transform, _L.Px(2f), 0, _L.Px(2f), 0);
            UiKit.AddOutline(rollTxt, UiTheme.Hex(0x0B0806), 3.2f);
            UiKit.AddShadow(rollTxt, new Color(0f, 0f, 0f, 0.85f), 0f, -2.8f);
            rollBg.gameObject.SetActive(false);

            // PAD 级「队长核爆瞬间」卡槽顶沿悬浮无框倍率 / MVP 标（25px 粗描边，出手命中后即隐不挡头像！）
            var detMultTxt = UiKit.CreateText("DetonationMultTag", sv.RootRt, "", _L.FontPx(25f),
                UiTheme.Hex(0xFFE978), TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
            detMultTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AddOutline(detMultTxt, UiTheme.Hex(0x180902), 2.8f);
            UiKit.AddShadow(detMultTxt, new Color(0f, 0f, 0f, 0.82f), 0f, -2.2f);
            UiKit.AnchorCenter((RectTransform)detMultTxt.transform, 0f, _L.Px(petSize * 0.44f), _L.Px(petSize), _L.Px(30f));
            detMultTxt.gameObject.SetActive(false);

            sv.RollingMultGo = rollBg.gameObject;
            sv.RollingMultRt = rollRt;
            sv.RollingMultBg = rollBg;
            sv.RollingMultTxt = rollTxt;
            sv.DetonationMultTagTxt = detMultTxt;
        }

        /// <summary>
        /// 按当前锁定敌人属性实时刷新 5 宠卡槽左上珠下沿的「▲克制 / ▼抵抗」极简无框微箭标：
        /// 切波次或点击切换多目标锁敌时毫秒级同步，让玩家 0 秒看懂本回合优先消哪色珠、以及本套编队是否克制敌方！
        /// </summary>
        public void RefreshEnemyCounterIndicators()
        {
            string enemyEl = _ctrl?.Enemy?.Def?.Element;
            var db = BalanceDatabase.Instance;
            for (int i = 0; i < _slots.Count && i < _ctrl.Team.Count; i++)
            {
                var sv = _slots[i];
                if (sv.CounterBadgeGo == null || sv.CounterBadgeTxt == null) continue;
                if (string.IsNullOrEmpty(enemyEl))
                {
                    sv.CounterBadgeGo.SetActive(false);
                    continue;
                }
                var pet = _ctrl.Team[i];
                int mainRel = Formulas.CounterRelation(pet.Def.Element, enemyEl, db);
                int subRel = !string.IsNullOrEmpty(pet.SubElement)
                    ? Formulas.CounterRelation(pet.SubElement, enemyEl, db)
                    : 0;
                int rel = (mainRel > 0 || subRel > 0) ? 1 : (mainRel < 0 ? -1 : 0);
                if (rel > 0)
                {
                    sv.CounterBadgeTxt.text = "▲";
                    sv.CounterBadgeTxt.color = UiTheme.Hex(0xFFE864);
                    sv.CounterBadgeGo.SetActive(true);
                }
                else if (rel < 0)
                {
                    sv.CounterBadgeTxt.text = "▼";
                    sv.CounterBadgeTxt.color = UiTheme.Hex(0x9AC0E2);
                    sv.CounterBadgeGo.SetActive(true);
                }
                else
                {
                    sv.CounterBadgeGo.SetActive(false);
                }
            }
        }

        public void RaiseSlotsLayer(Transform parent)
        {
            if (_slotsLayerRt != null)
            {
                _slotsLayerRt.SetParent(parent, false);
                _slotsLayerRt.SetAsLastSibling();
            }
        }

        public void RaisePreviewLayer(Transform parent)
        {
            if (_previewLayerRt != null)
            {
                _previewLayerRt.SetParent(parent, false);
                _previewLayerRt.SetAsLastSibling();
            }
        }

        public Vector2 SlotPos750(int petIndex)
        {
            if (petIndex < 0 || petIndex >= _slots.Count) return new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.PetBarY);
            return new Vector2(_slots[petIndex].BaseX750, _slots[petIndex].BaseY750);
        }

        /// <summary>
        /// PAD 级宠栏实时滚涨真实攻击力跳数（如「2,480 → 18,900 → 68,400 / 12.4万」），
        /// 同步按倍率热度切换四档鎏金神威色带 + OutBack 弹跳反馈！
        /// </summary>
        public void SetPetRollingAttack(int petIndex, int estAtk, double mult)
        {
            if (petIndex < 0 || petIndex >= _slots.Count || estAtk <= 0) return;
            var sv = _slots[petIndex];
            EnsureSlotRollingBuilt(sv);
            if (sv.RollingMultGo == null || sv.RollingMultTxt == null) return;

            bool mythic = mult >= 16.0;
            bool blazing = mult >= 7.0;
            bool radiant = mult >= 3.0;
            Color elBright = Color.Lerp(sv.ElementColor, Color.white, 0.42f);
            Color txtCol = mythic ? UiTheme.Hex(0xFFF2A4)
                : (blazing ? UiTheme.Hex(0xFFE870)
                : (radiant ? Color.Lerp(elBright, UiTheme.Hex(0xFFF4B0), 0.55f) : elBright));

            float restSc = mythic ? 1.14f : (blazing ? 1.09f : (radiant ? 1.04f : 1.00f));
            ApplyPetPlaqueVisual(sv, UiTheme.Hex(0x061016, 0.72f), txtCol, txtCol, estAtk,
                restSc * 1.18f, 0.22f, rollDurSec: 0.18f, restScale: restSc);
        }

        private void ApplyPetPlaqueVisual(
            SlotView sv, Color mistCol, Color rimCol, Color txtCol,
            int targetValue, float peakScale, float punchSec, float rollDurSec = 0f, bool snapImmediate = false, float restScale = 1f)
        {
            if (sv.LvPillGo != null && sv.LvPillGo.activeSelf) sv.LvPillGo.SetActive(false);
            if (sv.SubElementGemRt != null && sv.SubElementGemRt.gameObject.activeSelf) sv.SubElementGemRt.gameObject.SetActive(false);
            if (sv.CounterBadgeGo != null && sv.CounterBadgeGo.activeSelf) sv.CounterBadgeGo.SetActive(false);
            if (sv.RollingMultBg != null)
            {
                sv.RollingMultBg.color = new Color(
                    Mathf.Lerp(0.03f, rimCol.r * 0.16f, 0.38f),
                    Mathf.Lerp(0.06f, rimCol.g * 0.16f, 0.38f),
                    Mathf.Lerp(0.09f, rimCol.b * 0.16f, 0.38f),
                    0.74f);
            }
            sv.RollingMultTxt.color = txtCol;
            sv.RollRestScale = Mathf.Clamp(restScale, 0.96f, 1.18f);

            int safeTarget = Math.Max(1, targetValue);
            bool wasActive = sv.RollingMultGo.activeSelf && sv.RollCurrentValue > 0;
            if (snapImmediate || rollDurSec <= 0.01f)
            {
                sv.RollFromValue = safeTarget;
                sv.RollCurrentValue = safeTarget;
                sv.RollTargetValue = safeTarget;
                sv.RollAnimT = 0f;
                sv.RollAnimDur = 0f;
            }
            else
            {
                int startVal = wasActive ? sv.RollCurrentValue : Math.Max(1, Mathf.RoundToInt(safeTarget * 0.42f));
                if (startVal == safeTarget)
                {
                    sv.RollFromValue = safeTarget;
                    sv.RollCurrentValue = safeTarget;
                    sv.RollTargetValue = safeTarget;
                    sv.RollAnimT = 0f;
                    sv.RollAnimDur = 0f;
                }
                else
                {
                    sv.RollFromValue = startVal;
                    sv.RollCurrentValue = startVal;
                    sv.RollTargetValue = safeTarget;
                    sv.RollAnimT = 0f;
                    sv.RollAnimDur = rollDurSec;
                }
            }

            ApplyRollingTextFit(sv, LeaderArchetypeEngine.FormatPadAttackPower(sv.RollCurrentValue));
            sv.RollingMultRt.sizeDelta = new Vector2(_L.Px(_L.PetSize + 14f), _L.Px(48f));
            sv.RollingMultGo.SetActive(true);
            sv.RollingPunchT = punchSec;
            sv.RollingMultRt.localScale = Vector3.one * peakScale;
        }

        private void ApplyRollingTextFit(SlotView sv, string labelText)
        {
            if (sv.RollingMultTxt == null) return;
            sv.RollingMultTxt.text = labelText;
            float maxTextPx = _L.Px(_L.PetSize + 8f);
            float prefW = sv.RollingMultTxt.preferredWidth;
            // 统一离散两档缩放（1.0 / 0.82），保证五宠卡槽字号完全整齐划一，绝不因字符宽差导致参差不齐！
            float fitScale = (prefW > maxTextPx && prefW > 1f) ? Mathf.Min(0.82f, Mathf.Max(0.74f, maxTextPx / prefW)) : 1f;
            sv.RollingMultTxt.rectTransform.localScale = Vector3.one * fitScale;
        }

        /// <summary>
        /// PAD 级「队长倍率核爆」同步灌注：在消珠结束、首宠出招前，把最终倍率与真实主攻伤害以里程表滚涨方式炸入每张灵宠卡槽！
        /// </summary>
        public void TriggerPetBarDetonation(int petIndex, double totalDisplayMult, int damage, int counter, bool isCrit, bool voided, bool absorbed)
        {
            if (petIndex < 0 || petIndex >= _slots.Count || damage <= 0) return;
            SetPetLockedStrike(petIndex, damage, counter, isCrit, voided, absorbed, rollDurSec: 0.28f);
            var sv = _slots[petIndex];
            sv.PowerSurgePunchT = 0.26f;
            sv.ReadyFlashT = Mathf.Max(sv.ReadyFlashT, 0.30f);
            sv.FlashOverrideCol = counter > 0 ? UiTheme.Hex(0xFFE46A) : sv.ElementColor;
            sv.UseFlashOverride = true;
            if (sv.RollingMultRt != null)
            {
                sv.RollingPunchT = 0.26f;
                sv.RollingMultRt.localScale = Vector3.one * 1.26f;
            }
            if (sv.DetonationMultTagTxt != null && totalDisplayMult >= 1.5 && !voided && !absorbed)
            {
                string mStr = totalDisplayMult >= 100.0 ? $"×{totalDisplayMult:0}" : (totalDisplayMult >= 10.0 ? $"×{totalDisplayMult:0.#}" : $"×{totalDisplayMult:0.##}");
                sv.DetonationMultTagTxt.text = mStr;
                sv.DetonationMultTagTxt.color = totalDisplayMult >= 18.0 ? UiTheme.Hex(0xF8CCFF)
                    : (totalDisplayMult >= 8.0 ? UiTheme.Hex(0xFFCC58) : UiTheme.Hex(0xFFE978));
                sv.DetonationMultTagTxt.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// 结算后开火前锁定该宠真实出伤数字到卡槽（与随后打在怪物身上的数字 100% 对齐），
        /// 按语义着色边框（克制金 / 抵抗蓝灰 / 无效银 / 吸收翠绿），一眼看懂「谁准备打多少」。
        /// </summary>
        public void SetPetLockedStrike(int petIndex, int damage, int counter, bool isCrit, bool voided, bool absorbed, float rollDurSec = 0.16f)
        {
            if (petIndex < 0 || petIndex >= _slots.Count || damage <= 0) return;
            var sv = _slots[petIndex];
            EnsureSlotRollingBuilt(sv);
            if (sv.RollingMultGo == null || sv.RollingMultTxt == null) return;

            Color fillCol, rimCol, txtCol;
            if (absorbed)
            {
                fillCol = UiTheme.Hex(0x0E3A26, 0.96f); rimCol = UiTheme.Hex(0x6CFFB4); txtCol = UiTheme.Hex(0xC8FFE4);
            }
            else if (voided)
            {
                fillCol = UiTheme.Hex(0x1C2530, 0.96f); rimCol = UiTheme.Hex(0xA6BDD0); txtCol = UiTheme.Hex(0xDCE8F2);
            }
            else if (counter > 0)
            {
                fillCol = UiTheme.Hex(0x522C08, 0.96f); rimCol = UiTheme.Hex(0xFFE066); txtCol = UiTheme.Hex(0xFFF3B0);
            }
            else if (counter < 0)
            {
                fillCol = UiTheme.Hex(0x1A2636, 0.94f); rimCol = UiTheme.Hex(0x7DA2C2); txtCol = UiTheme.Hex(0xC2D8EC);
            }
            else
            {
                fillCol = UiTheme.Hex(0x132630, 0.95f);
                rimCol = Color.Lerp(sv.ElementColor, Color.white, 0.35f);
                txtCol = UiTheme.Hex(0xF5FBFF);
            }

            float restSc = (isCrit && !voided) ? 1.14f : (counter > 0 && !voided ? 1.09f : 1.02f);
            ApplyPetPlaqueVisual(sv, fillCol, rimCol, txtCol, damage, restSc * 1.18f, 0.22f, rollDurSec: rollDurSec, restScale: restSc);
        }

        /// <summary>该灵宠轮到本拍出手瞬间点亮卡槽聚光灯（其余卡槽柔暗衬托 + 出手宠前推高亮），将卡槽与战场出手宠锁成唯一视觉焦点！</summary>
        public void PulseActiveAttackerSlot(int petIndex, string element, bool isCrit)
        {
            if (petIndex < 0 || petIndex >= _slots.Count) return;
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].CanvasGroup != null)
                {
                    _slots[i].CanvasGroup.alpha = (i == petIndex) ? 1f : 0.68f;
                }
            }
            var sv = _slots[petIndex];
            sv.PowerSurgePunchT = 0.28f;
            sv.ReadyFlashT = Mathf.Max(sv.ReadyFlashT, isCrit ? 0.36f : 0.28f);
            sv.FlashOverrideCol = isCrit ? UiTheme.Hex(0xFFE066) : BattleLayoutMetrics.FxElementColor(element);
            sv.UseFlashOverride = true;
            if (sv.RootRt != null) sv.RootRt.SetAsLastSibling();
            if (sv.RollingMultGo != null && sv.RollingMultGo.activeSelf && sv.RollingMultRt != null)
            {
                sv.RollingPunchT = 0.26f;
                sv.RollingMultRt.localScale = Vector3.one * (sv.RollRestScale * (isCrit ? 1.24f : 1.16f));
            }
        }

        /// <summary>恢复五张灵宠卡槽全亮度（全员出手完毕或进入 MVP / 敌方回合时调用）。</summary>
        public void ClearAttackSpotlight()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].CanvasGroup != null) _slots[i].CanvasGroup.alpha = 1f;
            }
        }

        /// <summary>命中落地当帧同步确认该宠累计已出实伤（主攻+副属无缝滚涨累加，暴击亮金边），与怪物头顶飘字 100% 数值一致。</summary>
        public void ConfirmPetStrikeLanded(int petIndex, int cumulativeDamage, bool anyCrit, int counter, bool voided, bool absorbed)
        {
            if (petIndex < 0 || petIndex >= _slots.Count || cumulativeDamage <= 0) return;
            var sv = _slots[petIndex];
            EnsureSlotRollingBuilt(sv);
            if (sv.RollingMultGo == null || sv.RollingMultTxt == null) return;

            Color fillCol, rimCol, txtCol;
            if (absorbed)
            {
                fillCol = UiTheme.Hex(0x0E3A26, 0.96f); rimCol = UiTheme.Hex(0x6CFFB4); txtCol = UiTheme.Hex(0xC8FFE4);
            }
            else if (voided)
            {
                fillCol = UiTheme.Hex(0x1C2530, 0.96f); rimCol = UiTheme.Hex(0xA6BDD0); txtCol = UiTheme.Hex(0xDCE8F2);
            }
            else if (anyCrit)
            {
                fillCol = UiTheme.Hex(0x661614, 0.97f); rimCol = UiTheme.Hex(0xFFE26A); txtCol = UiTheme.Hex(0xFFF6C2);
            }
            else if (counter > 0)
            {
                fillCol = UiTheme.Hex(0x522C08, 0.96f); rimCol = UiTheme.Hex(0xFFE066); txtCol = UiTheme.Hex(0xFFF3B0);
            }
            else if (counter < 0)
            {
                fillCol = UiTheme.Hex(0x1A2636, 0.94f); rimCol = UiTheme.Hex(0x7DA2C2); txtCol = UiTheme.Hex(0xC2D8EC);
            }
            else
            {
                fillCol = UiTheme.Hex(0x132630, 0.96f);
                rimCol = Color.Lerp(sv.ElementColor, Color.white, 0.42f);
                txtCol = UiTheme.Hex(0xFFFFFF);
            }

            if (sv.DetonationMultTagTxt != null) sv.DetonationMultTagTxt.gameObject.SetActive(false);
            bool grew = sv.RollingMultGo.activeSelf && cumulativeDamage > sv.RollCurrentValue;
            float restSc = (anyCrit && !voided) ? 1.15f : (counter > 0 && !voided ? 1.10f : 1.03f);
            ApplyPetPlaqueVisual(sv, fillCol, rimCol, txtCol, cumulativeDamage, restSc * (anyCrit ? 1.22f : 1.15f), 0.24f,
                rollDurSec: grew ? 0.16f : 0f, snapImmediate: !grew, restScale: restSc);
        }

        /// <summary>回合总伤展示期：恢复全员亮度并为本回合最高输出的 MVP 灵宠卡槽点亮轻量鎏金微标与金芒脉冲。</summary>
        public void HighlightTurnMvpSlot(int petIndex)
        {
            ClearAttackSpotlight();
            if (petIndex < 0 || petIndex >= _slots.Count) return;
            var sv = _slots[petIndex];
            if (sv.RollingMultGo == null || !sv.RollingMultGo.activeSelf) return;
            sv.PowerSurgePunchT = 0.24f;
            sv.ReadyFlashT = Mathf.Max(sv.ReadyFlashT, 0.30f);
            sv.FlashOverrideCol = UiTheme.Hex(0xFFE066);
            sv.UseFlashOverride = true;
            if (sv.DetonationMultTagTxt != null)
            {
                sv.DetonationMultTagTxt.text = "MVP";
                sv.DetonationMultTagTxt.color = UiTheme.Hex(0xFFE878);
                sv.DetonationMultTagTxt.gameObject.SetActive(true);
            }
        }

        public void SetPetRollingMultiplier(int petIndex, double mult, string shapeHint = null)
        {
            if (petIndex < 0 || petIndex >= _slots.Count || mult <= 0.01) return;
            int petAtk = petIndex < _ctrl.Team.Count ? _ctrl.Team[petIndex].Atk : 200;
            SetPetRollingAttack(petIndex, Mathf.Max(1, Mathf.RoundToInt((float)(petAtk * mult))), mult);
        }

        /// <summary>双队长规则触发时，让主队长金冠 / 副队长青冠同步弹跳闪耀，直连顶部翼冠总倍率计！</summary>
        public void PulseLeaderCrowns(bool mainTriggered, bool coTriggered)
        {
            if (mainTriggered && _slots.Count > 0 && _slots[0].LeaderCrownRt != null)
            {
                _slots[0].LeaderCrownPunchT = 0.28f;
                _slots[0].LeaderCrownRt.localScale = Vector3.one * 1.42f;
            }
            int coIdx = _ctrl.CoLeaderSlotIndex;
            if (coTriggered && coIdx > 0 && coIdx < _slots.Count && _slots[coIdx].LeaderCrownRt != null)
            {
                _slots[coIdx].LeaderCrownPunchT = 0.28f;
                _slots[coIdx].LeaderCrownRt.localScale = Vector3.one * 1.42f;
            }
        }

        /// <summary>棋盘灵耀增伤珠同色元素彗星飞入对应灵宠槽瞬间的蓄能同色闪爆弹跳！</summary>
        public void PulseEnhancedPowerImpact(int petIndex, string orbElement = null)
        {
            if (petIndex < 0 || petIndex >= _slots.Count) return;
            var sv = _slots[petIndex];
            sv.PowerSurgePunchT = 0.24f;
            sv.ReadyFlashT = Mathf.Max(sv.ReadyFlashT, 0.28f);
            if (!string.IsNullOrEmpty(orbElement))
            {
                sv.FlashOverrideCol = UiTheme.Hex(ElementalVfxCatalog.EnhancedOrbRingOf(orbElement).SurgeGlowHex);
                sv.UseFlashOverride = true;
            }
            if (sv.RollingMultGo != null && sv.RollingMultGo.activeSelf && sv.RollingMultRt != null)
            {
                sv.RollingPunchT = 0.20f;
                sv.RollingMultRt.localScale = Vector3.one * 1.16f;
            }
        }

        /// <summary>
        /// 业界顶级零横幅「原位卡槽跃起爆发」（对标《PAD》×《蔚蓝档案》）：
        /// 点击/上滑施法瞬间，对应灵宠槽位物理跃升 +30px、放大 1.22× 并冲至最顶层叠加属性闪爆，
        /// 让视线全程锁死在战场与棋盘上，零停顿直连技能生效！
        /// </summary>
        public void PlaySkillCastPop(int petIndex, Color elColor)
        {
            if (petIndex < 0 || petIndex >= _slots.Count) return;
            var sv = _slots[petIndex];
            sv.CastPopT = 0.42f;
            sv.ReadyFlashT = Mathf.Max(sv.ReadyFlashT, 0.36f);
            sv.FlashOverrideCol = elColor;
            sv.UseFlashOverride = true;
            if (sv.RootRt != null) sv.RootRt.SetAsLastSibling();
        }

        /// <summary>供 Unity GPU 双分辨率巡检定格「非 UR 零横幅原位施法」卡槽跃升巅峰态。</summary>
        public void SetAuditSkillCastPop(int petIndex, Color elColor)
        {
            ClearAuditSkillCastPop();
            if (petIndex < 0 || petIndex >= _slots.Count) return;
            var sv = _slots[petIndex];
            sv.AuditCastPopActive = true;
            if (sv.RootRt != null)
            {
                sv.RootRt.SetAsLastSibling();
                sv.RootRt.anchoredPosition = _L.Pos(sv.BaseX750, sv.BaseY750 - 26f);
                sv.RootRt.localScale = Vector3.one * 1.18f;
                sv.ScaleDirty = true;
            }
            if (sv.ReadyFlashImg != null)
            {
                sv.ReadyFlashImg.gameObject.SetActive(true);
                sv.ReadyFlashImg.color = new Color(elColor.r, elColor.g, elColor.b, 0.85f);
                sv.ReadyFlashImg.rectTransform.localScale = Vector3.one * 1.12f;
            }
        }

        public void ClearAuditSkillCastPop()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var sv = _slots[i];
                if (!sv.AuditCastPopActive) continue;
                sv.AuditCastPopActive = false;
                if (sv.RootRt != null)
                {
                    sv.RootRt.anchoredPosition = _L.Pos(sv.BaseX750, sv.BaseY750);
                    sv.RootRt.localScale = Vector3.one;
                    sv.ScaleDirty = false;
                }
                if (sv.ReadyFlashImg != null) sv.ReadyFlashImg.gameObject.SetActive(false);
            }
        }

        public void ClearAllRollingMultipliers()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                var sv = _slots[i];
                if (sv.RollingMultGo != null) sv.RollingMultGo.SetActive(false);
                if (sv.DetonationMultTagTxt != null) sv.DetonationMultTagTxt.gameObject.SetActive(false);
                if (sv.LvPillGo != null && !sv.LvPillGo.activeSelf) sv.LvPillGo.SetActive(true);
                if (sv.SubElementGemRt != null && !sv.SubElementGemRt.gameObject.activeSelf) sv.SubElementGemRt.gameObject.SetActive(true);
                sv.RollingPunchT = 0f;
                sv.RollRestScale = 1f;
                sv.RollFromValue = 0;
                sv.RollCurrentValue = 0;
                sv.RollTargetValue = 0;
                sv.RollAnimT = 0f;
                sv.RollAnimDur = 0f;
                if (sv.CanvasGroup != null) sv.CanvasGroup.alpha = 1f;
            }
            RefreshEnemyCounterIndicators();
        }

        public void RefreshSkills()
        {
            int? sealedIdx = _ctrl.SealedPetIndex;
            for (int i = 0; i < _slots.Count && i < _ctrl.Team.Count; i++)
            {
                var sv = _slots[i];
                bool isSealed = sealedIdx.HasValue && sealedIdx.Value == i;
                if (isSealed) EnsureSlotSealBuilt(sv);
                if (sv.SealOverlayGo != null && sv.SealOverlayGo.activeSelf != isSealed)
                {
                    sv.SealOverlayGo.SetActive(isSealed);
                }
                bool ready = _ctrl.CanCastSkill(i);
                if (ready && !sv.WasReady)
                {
                    sv.ReadyFlashT = 0.28f;
                }
                sv.WasReady = ready;
            }
        }

        public void Update(float dt)
        {
            if (PortraitViewport.Canvas != null) _canvasScale = Mathf.Max(0.01f, PortraitViewport.Canvas.scaleFactor);
            bool busy = _isBusy();
            float petPx = _L.Px(_L.PetSize);
            float halfPx = petPx * 0.5f;
            float arrowBaseY = halfPx - petPx * 0.14f;

            for (int i = 0; i < _slots.Count && i < _ctrl.Team.Count; i++)
            {
                var sv = _slots[i];
                var pet = _ctrl.Team[i];
                float targetRatio = Mathf.Clamp01((float)pet.Charge / Mathf.Max(1, pet.ChargeMax));
                sv.ChargeDisp += (targetRatio - sv.ChargeDisp) * Mathf.Min(1f, dt * 7f);
                if (Mathf.Abs(targetRatio - sv.ChargeDisp) < 0.002f) sv.ChargeDisp = targetRatio;

                bool full = targetRatio >= 0.999f;
                bool assistReady = pet.IsAssistSkillReady;
                if (sv.ChargeBar != null)
                {
                    Color barCol = assistReady ? UiTheme.Hex(0xE88CFF) : sv.LiveChargeColor;
                    sv.ChargeBar.SetState(sv.ChargeDisp, barCol, full);
                }

                bool canAct = !busy && _ctrl.CanCastSkill(i);
                bool isSwipingThis = _swipeIdx == i && _swipeReadyAtStart;
                bool showReady = full && _ctrl.SealedPetIndex != i && !isSwipingThis;

                if (sv.RollAnimDur > 0.001f && sv.RollingMultGo != null && sv.RollingMultGo.activeSelf)
                {
                    sv.RollAnimT += dt;
                    float ru = Mathf.Clamp01(sv.RollAnimT / sv.RollAnimDur);
                    float eased = BattleEasings.OutCubic(ru);
                    int nextVal = ru >= 1f
                        ? sv.RollTargetValue
                        : Mathf.RoundToInt(Mathf.Lerp(sv.RollFromValue, sv.RollTargetValue, eased));
                    if (nextVal != sv.RollCurrentValue)
                    {
                        sv.RollCurrentValue = nextVal;
                        ApplyRollingTextFit(sv, LeaderArchetypeEngine.FormatPadAttackPower(nextVal));
                    }
                    if (ru >= 1f) sv.RollAnimDur = 0f;
                }

                if (sv.RollingPunchT > 0f && sv.RollingMultRt != null)
                {
                    sv.RollingPunchT = Mathf.Max(0f, sv.RollingPunchT - dt);
                    float u = 1f - sv.RollingPunchT / 0.24f;
                    float sc = Mathf.LerpUnclamped(sv.RollRestScale * 1.24f, sv.RollRestScale, BattleEasings.OutBack(u));
                    sv.RollingMultRt.localScale = Vector3.one * sc;
                }
                if (sv.LeaderCrownPunchT > 0f && sv.LeaderCrownRt != null)
                {
                    sv.LeaderCrownPunchT = Mathf.Max(0f, sv.LeaderCrownPunchT - dt);
                    float u = 1f - sv.LeaderCrownPunchT / 0.28f;
                    sv.LeaderCrownRt.localScale = Vector3.one * Mathf.LerpUnclamped(1.42f, 1f, BattleEasings.OutBack(u));
                }
                if (sv.CastPopT > 0f && !sv.AuditCastPopActive)
                {
                    sv.CastPopT = Mathf.Max(0f, sv.CastPopT - dt);
                    if (!isSwipingThis && sv.RootRt != null)
                    {
                        float p = 1f - sv.CastPopT / 0.42f;
                        float liftFrac = p < 0.28f
                            ? BattleEasings.OutCubic(p / 0.28f)
                            : (1f - BattleEasings.OutCubic((p - 0.28f) / 0.72f));
                        float lift750 = 30f * liftFrac;
                        float sc = 1f + 0.22f * liftFrac;
                        sv.RootRt.anchoredPosition = _L.Pos(sv.BaseX750, sv.BaseY750 - lift750);
                        sv.RootRt.localScale = Vector3.one * sc;
                        sv.ScaleDirty = true;
                        if (sv.CastPopT <= 0f)
                        {
                            sv.RootRt.anchoredPosition = _L.Pos(sv.BaseX750, sv.BaseY750);
                            sv.RootRt.localScale = Vector3.one;
                            sv.ScaleDirty = false;
                        }
                    }
                }
                else if (sv.PowerSurgePunchT > 0f && !sv.AuditCastPopActive)
                {
                    sv.PowerSurgePunchT = Mathf.Max(0f, sv.PowerSurgePunchT - dt);
                    if (!isSwipingThis && sv.RootRt != null)
                    {
                        float u = 1f - sv.PowerSurgePunchT / 0.24f;
                        sv.RootRt.localScale = Vector3.one * Mathf.LerpUnclamped(1.13f, 1f, BattleEasings.OutBack(u));
                        sv.ScaleDirty = true;
                    }
                }

                if (sv.ReadyFlashT > 0f && sv.ReadyFlashImg != null)
                {
                    sv.ReadyFlashT = Mathf.Max(0f, sv.ReadyFlashT - dt);
                    float rfP = sv.ReadyFlashT / 0.28f;
                    if (!sv.ReadyFlashImg.gameObject.activeSelf) sv.ReadyFlashImg.gameObject.SetActive(true);
                    var fc = sv.UseFlashOverride ? sv.FlashOverrideCol : sv.ElementColor;
                    fc.a = rfP * 0.78f;
                    sv.ReadyFlashImg.color = fc;
                    sv.ReadyFlashImg.rectTransform.localScale = Vector3.one * (0.88f + (1f - rfP) * 0.24f);
                    if (sv.ReadyFlashT <= 0f) sv.UseFlashOverride = false;
                }
                else if (sv.ReadyFlashImg != null && sv.ReadyFlashImg.gameObject.activeSelf)
                {
                    sv.ReadyFlashImg.gameObject.SetActive(false);
                    sv.UseFlashOverride = false;
                }

                if (showReady) EnsureSlotReadyFxBuilt(sv);
                if (sv.ReadyFxGo != null && sv.ReadyFxGo.activeSelf != showReady) sv.ReadyFxGo.SetActive(showReady);
                if (!showReady || sv.ReadyFxGo == null)
                {
                    if (!isSwipingThis && !sv.AuditCastPopActive && sv.CastPopT <= 0f && sv.PowerSurgePunchT <= 0f && sv.ScaleDirty)
                    {
                        sv.RootRt.localScale = Vector3.one;
                        sv.ScaleDirty = false;
                    }
                    continue;
                }

                sv.ReadyAnimT += dt;
                float t = sv.ReadyAnimT * 5.2f;
                float pulse = 0.5f + 0.5f * Mathf.Sin(t * 1.15f);

                var gc = sv.ElementColor;
                gc.a = canAct ? (0.48f + pulse * 0.26f) : 0.25f;
                sv.ReadyGlowImg.color = gc;

                var rc = Color.white;
                rc.a = canAct ? (0.80f + pulse * 0.20f) : 0.45f;
                sv.ReadyRingImg.color = rc;

                float bounce = _L.Px(canAct ? Mathf.Sin(t * 1.6f) * 3.5f : Mathf.Sin(t) * 1.5f);
                sv.ReadyArrowRt.anchoredPosition = new Vector2(0f, arrowBaseY + bounce);
                float breathe = canAct ? 1f + pulse * 0.10f : 1f;
                sv.ReadyArrowRt.localScale = Vector3.one * breathe;
                var ac = sv.ElementColor;
                ac.a = canAct ? (0.96f + pulse * 0.04f) : 0.70f;
                sv.ReadyArrowImg.color = ac;

                float riseHz = canAct ? MoteRiseHz : MoteRiseHz * 0.45f;
                bool isIceFall = sv.Element == "water";
                bool isWoodFlutter = sv.Element == "wood";
                bool isMetalTwinkle = sv.Element == "metal";
                int actState = canAct ? 1 : 0;
                bool updateMoteSize = sv.LastMoteActState != actState;
                if (updateMoteSize) sv.LastMoteActState = actState;

                for (int m = 0; m < sv.Motes.Count; m++)
                {
                    var mote = sv.Motes[m];
                    float phase = (sv.ReadyAnimT * riseHz + mote.Phase) % 1f;
                    float swayAmp = isWoodFlutter ? 0.085f : (isIceFall ? 0.055f : 0.038f);
                    float px = -halfPx + petPx * mote.Lane + Mathf.Sin(phase * Mathf.PI * 2f + mote.Drift) * petPx * swayAmp;
                    float py = isIceFall ? (halfPx - phase * petPx) : (-halfPx + phase * petPx);
                    float fade = phase < 0.12f ? phase / 0.12f : (phase > 0.76f ? Mathf.Max(0f, (1f - phase) / 0.24f) : 1f);
                    if (isMetalTwinkle)
                    {
                        fade *= 0.62f + 0.38f * Mathf.Abs(Mathf.Sin(sv.ReadyAnimT * 9f + m * 1.7f));
                    }
                    mote.Rt.anchoredPosition = new Vector2(px, py);
                    // 仅当可施法态翻转时写入 sizeDelta，消灭 60 颗微粒每帧 3600 次/秒 Layout 标脏！
                    if (updateMoteSize)
                    {
                        float sz = petPx * mote.SizeFrac * (canAct ? 1f : 0.88f);
                        mote.Rt.sizeDelta = new Vector2(sz, sz);
                    }
                    if (sv.UseHandPaintedMote)
                    {
                        float spin = isWoodFlutter ? 140f : (isIceFall ? 86f : (sv.Element == "earth" ? 45f : (isMetalTwinkle ? 60f : 18f)));
                        mote.Rt.localEulerAngles = new Vector3(0f, 0f, (m % 2 == 0 ? 1f : -1f) * sv.ReadyAnimT * spin + m * 37f);
                        mote.Img.color = new Color(1f, 1f, 1f, fade * (canAct ? 0.90f : 0.46f));
                    }
                    else
                    {
                        var mc = sv.ElementColor;
                        mc.a = fade * (canAct ? 0.72f : 0.34f);
                        mote.Img.color = mc;
                    }
                }

                if (canAct && !isSwipingThis)
                {
                    sv.RootRt.localScale = Vector3.one * (1f + pulse * 0.02f);
                    sv.ScaleDirty = true;
                }
            }
        }

        // ════════════ 上滑施法 & 点按技能预览气泡 ════════════

        private void HandleSlotDown(int index, Vector2 screenPos)
        {
            if (index < 0 || index >= _slots.Count) return;
            DismissPreviewBubble();
            _swipeIdx = index;
            _swipeStartScreen = screenPos;
            _swipeMaxDistPx = 0f;
            _swipeReadyAtStart = !_isBusy() && _ctrl.CanCastSkill(index);
        }

        private void HandleSlotDrag(int index, Vector2 screenPos)
        {
            if (_swipeIdx != index) return;
            Vector2 delta = screenPos - _swipeStartScreen;
            float dist750 = delta.magnitude / (_canvasScale * _L.Scale);
            if (dist750 > _swipeMaxDistPx) _swipeMaxDistPx = dist750;

            if (!_swipeReadyAtStart) return;
            // Unity 屏幕坐标 Y 向上，向上滑 = delta.y > 0
            float up750 = Mathf.Max(0f, delta.y / (_canvasScale * _L.Scale));
            var sv = _slots[index];

            // 1:1 对齐原版 PetBar：滑过阈值立刻释放，不必等松手
            if (up750 >= BattleLayoutMetrics.SkillSwipeThreshold)
            {
                _swipeIdx = -1;
                _swipeReadyAtStart = false;
                _host.StartCoroutine(SnapSlotBackRoutine(sv, 0.14f));
                if (!_isBusy() && _ctrl.CanCastSkill(index))
                {
                    PlatformService.VibrateShort("medium");
                    _onSkillCast?.Invoke(index);
                }
                return;
            }

            float lift750 = Mathf.Min(BattleLayoutMetrics.SkillSwipeThreshold * 0.65f, up750 * 0.45f);
            sv.RootRt.anchoredPosition = _L.Pos(sv.BaseX750, sv.BaseY750 - lift750);
            float scaleBoost = 1f + Mathf.Min(0.10f, (up750 / BattleLayoutMetrics.SkillSwipeThreshold) * 0.10f);
            sv.RootRt.localScale = Vector3.one * scaleBoost;
        }

        private void HandleSlotUp(int index, Vector2 screenPos)
        {
            if (_swipeIdx != index) return;
            Vector2 delta = screenPos - _swipeStartScreen;
            float up750 = delta.y / (_canvasScale * _L.Scale);
            float maxDist = Mathf.Max(_swipeMaxDistPx, delta.magnitude / (_canvasScale * _L.Scale));
            bool wasReady = _swipeReadyAtStart;
            _swipeIdx = -1;
            _swipeReadyAtStart = false;

            var sv = _slots[index];
            _host.StartCoroutine(SnapSlotBackRoutine(sv, 0.14f));

            if (wasReady && up750 >= BattleLayoutMetrics.SkillSwipeThreshold)
            {
                if (!_isBusy() && _ctrl.CanCastSkill(index))
                {
                    _onSkillCast?.Invoke(index);
                }
                return;
            }

            if (maxDist <= TapSlop750)
            {
                ShowSkillPreviewBubble(index);
            }
        }

        private IEnumerator SnapSlotBackRoutine(SlotView sv, float dur)
        {
            if (sv == null || sv.RootRt == null) yield break;
            Vector2 fromPos = sv.RootRt.anchoredPosition;
            Vector2 toPos = _L.Pos(sv.BaseX750, sv.BaseY750);
            Vector3 fromScale = sv.RootRt.localScale;
            float t = 0f;
            while (t < dur && sv.RootRt != null)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutQuad(t / dur);
                sv.RootRt.anchoredPosition = Vector2.Lerp(fromPos, toPos, u);
                sv.RootRt.localScale = Vector3.Lerp(fromScale, Vector3.one, u);
                yield return null;
            }
            if (sv.RootRt != null)
            {
                sv.RootRt.anchoredPosition = toPos;
                sv.RootRt.localScale = Vector3.one;
            }
        }

        public void DismissPreviewBubble()
        {
            if (_bubbleAutoDismiss != null)
            {
                _host.StopCoroutine(_bubbleAutoDismiss);
                _bubbleAutoDismiss = null;
            }
            if (_activeBubbleRt != null)
            {
                UnityEngine.Object.Destroy(_activeBubbleRt.gameObject);
                _activeBubbleRt = null;
                OnBubbleVisibilityChanged?.Invoke(false);
            }
        }

        private void ShowSkillPreviewBubble(int petIndex)
        {
            if (_previewLayerRt == null || petIndex < 0 || petIndex >= _ctrl.Team.Count) return;
            DismissPreviewBubble();
            AudioManager.PlaySfx("ui_click", 0.6f);

            var sv = _slots[petIndex];
            var pet = _ctrl.Team[petIndex];
            var skill = pet.Skill;
            bool ready = !_isBusy() && _ctrl.CanCastSkill(petIndex);
            Color elCol = UiTheme.ElementColor(pet.Def.Element);
            Color fxCol = sv.ElementColor;

            bool hasDmgFactors = TryInspectDirectDamageSkill(skill, out string dmgEl, out bool dmgCountered);
            string leaderTitle = null;
            string leaderDesc = null;
            Color leaderAccent = UiTheme.Hex(0xF5D26E);
            if (petIndex == 0 && _ctrl.MainLeaderArchetype != null)
            {
                leaderTitle = $"主队长 · 【{_ctrl.MainLeaderArchetype.Title}】";
                leaderDesc = _ctrl.MainLeaderArchetype.RuleSummary;
                leaderAccent = UiTheme.Hex(0xFFD868);
            }
            else if (petIndex == _ctrl.CoLeaderSlotIndex && _ctrl.CoLeaderArchetype != null)
            {
                leaderTitle = $"副队长 · 【{_ctrl.CoLeaderArchetype.Title}】";
                leaderDesc = _ctrl.CoLeaderArchetype.RuleSummary;
                leaderAccent = UiTheme.Hex(0x74DCFF);
            }
            else if (!string.IsNullOrEmpty(pet.SubElement))
            {
                leaderTitle = $"UR 副属性 · 【{BalanceDatabase.ElementName(pet.SubElement)}】";
                leaderDesc = $"消{BalanceDatabase.ElementName(pet.SubElement)}珠追加 {(int)Math.Round(LeaderArchetypeEngine.SubElementStrikeRatio * 100.0)}% 双打点攻击";
                leaderAccent = UiTheme.Hex(0xE09EFF);
            }

            // 顶级 AAA 墨玉鎏金全自动排版浮窗（100% 零硬编码 Y 重叠 + 4× 雕金箭头精准指向当前灵宠）
            float panelW750 = 460f;
            float panelWpx = _L.Px(panelW750);
            float padX = _L.Px(22f);
            float padTop = _L.Px(20f);
            float padBot = _L.Px(20f);
            float innerWpx = panelWpx - padX * 2f;

            var wrap = UiKit.CreateRect("SkillBubble", _previewLayerRt);
            UiKit.Stretch(wrap);
            _activeBubbleRt = wrap;
            OnBubbleVisibilityChanged?.Invoke(true);

            // 全屏透明点触外部关闭层（点气泡外空白处即刻优雅收起，不误触下方敌人详情）
            var dismissHit = UiKit.CreateImage("BubbleDismissBackdrop", wrap, new Color(0f, 0f, 0f, 0f), raycast: true);
            UiKit.Stretch((RectTransform)dismissHit.transform);
            dismissHit.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = DismissPreviewBubble;

            Color glowTint = new Color(fxCol.r, fxCol.g, fxCol.b, 0.24f);
            var panel = UiTooltipKit.CreateFrame(
                "SkillBubbleFrame",
                wrap,
                TooltipTheme.Obsidian,
                raycast: true,
                headerGlowTint: glowTint,
                headerGlowH: _L.Px(104f),
                animateEntrance: true);
            var panelRt = (RectTransform)panel.transform;
            panelRt.sizeDelta = new Vector2(panelWpx, _L.Px(260f));

            var stack = UiKit.CreateRect("ContentStack", panelRt);
            UiKit.Stretch(stack);
            UiTooltipKit.AttachVerticalStack(
                stack,
                new RectOffset(Mathf.RoundToInt(padX), Mathf.RoundToInt(padX), Mathf.RoundToInt(padTop), Mathf.RoundToInt(padBot)),
                spacing: _L.Px(11f),
                addContentSizeFitter: true);

            // 1. 顶部身份行：雕金圆技能徽 + 技能名（五行亮色）+ 充能上限胶囊
            float hdrH = _L.Px(54f);
            var hdrRow = UiKit.CreateRect("HeaderRow", stack);
            var hdrLe = hdrRow.gameObject.AddComponent<LayoutElement>();
            hdrLe.minHeight = hdrH;
            hdrLe.preferredHeight = hdrH;
            hdrLe.flexibleWidth = 1f;

            float icSz = _L.Px(52f);
            var iconRing = UiKit.CreateImage("IconRing", hdrRow, Color.white);
            iconRing.sprite = UiSprites.Circle(UiTheme.Hex(0x0B1A22, 0.96f), UiTheme.ChampagneGold, 2.2f, 64);
            var icRt = UiKit.AnchorTopLeft((RectTransform)iconRing.transform, 0f, _L.Px(1f), icSz, icSz);
            var iconImg = UiKit.CreateSpriteImage("SkillIcon", icRt, AssetLoader.SkillIconPath(skill.Id), preserveAspect: true);
            UiKit.Stretch((RectTransform)iconImg.transform, 4f, 4f, 4f, 4f);

            var costPill = UiKit.CreatePill("Cost", hdrRow, UiTheme.Hex(0x3D280C, 0.96f), UiTheme.Hex(0xECC66E, 0.94f), 1.8f);
            var cRt = (RectTransform)costPill.transform;
            var costTxt = UiKit.CreateText("T", cRt, $"充能 {pet.ChargeMax}", _L.FontPx(21f), UiTheme.Hex(0xFFF3C4), TextAnchor.MiddleCenter, bold: true);
            costTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            float costW = Mathf.Max(_L.Px(108f), costTxt.preferredWidth + _L.Px(22f));
            UiKit.AnchorTopRight(cRt, 0f, _L.Px(9f), costW, _L.Px(36f));
            UiKit.Stretch((RectTransform)costTxt.transform, _L.Px(8f), 0f, _L.Px(8f), 0f);

            bool assistCastReady = pet.IsAssistSkillReady;
            var activePreviewSkill = assistCastReady ? pet.AssistBonus.AssistSkill : skill;
            string headerSkillTitle = assistCastReady
                ? $"【灵印二段】{activePreviewSkill.Name}"
                : (pet.IsTransformed && !string.IsNullOrEmpty(pet.TransformTitle)
                    ? $"【{pet.TransformTitle}】{skill.Name}"
                    : skill.Name);
            var titleTxt = UiKit.CreateText("Title", hdrRow, headerSkillTitle, _L.FontPx(26.5f),
                assistCastReady ? UiTheme.Hex(0xF6C2FF) : BubbleTitleColor(pet.Def.Element), TextAnchor.MiddleLeft, bold: true);
            titleTxt.resizeTextForBestFit = true;
            titleTxt.resizeTextMinSize = Mathf.Max(20, _L.FontPx(21f));
            titleTxt.resizeTextMaxSize = _L.FontPx(26.5f);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x071218, 0.90f), 1.4f);
            UiKit.Stretch((RectTransform)titleTxt.transform, icSz + _L.Px(12f), 0f, costW + _L.Px(10f), 0f);

            // 2. 实时液态晶玉充能条 + 状态/一键释放交互钮
            float ratio = Mathf.Clamp01((float)pet.Charge / Mathf.Max(1, pet.ChargeMax));
            int pct = Mathf.FloorToInt(ratio * 100f);

            var barHost = UiKit.CreateRect("ChargeBarRow", stack);
            float barRowH = _L.Px(20f);
            var barLe = barHost.gameObject.AddComponent<LayoutElement>();
            barLe.minHeight = barRowH;
            barLe.preferredHeight = barRowH;
            barLe.flexibleWidth = 1f;
            var previewBar = UiEnergyBar.Create(
                "PreviewChargeBar",
                barHost,
                innerWpx,
                barRowH,
                Color.Lerp(elCol, fxCol, 0.35f),
                ratio,
                dragStyle: false,
                segmentCount: 4,
                showSheen: true,
                showTipSpark: true);
            UiKit.Stretch(previewBar.RectTransform);

            string statusStr = assistCastReady
                ? $"◆ 灵印二段技就绪 · 释放【{pet.AssistBonus.AssistDef.Name}】技 ◆"
                : (ready
                    ? (pet.AssistBonus != null && pet.AssistChargeMax > pet.ChargeMax
                        ? $"◆ 主技就绪 · 续充 {pet.Charge}/{pet.AssistChargeMax} 可放灵印技 ◆"
                        : "◆ 充能完成 · 上滑或点此释放 ◆")
                    : (pet.Def.Rarity >= 4
                        ? $"充能 {pct}% · 消【{BalanceDatabase.ElementName(pet.Def.Element)}】/5连速充"
                        : $"充能 {pct}% · 消【{BalanceDatabase.ElementName(pet.Def.Element)}】珠加速"));
            var statusBtn = UiKit.CreateButton(
                "StatusPill",
                stack,
                statusStr,
                ready ? UiTheme.Hex(0x1E7E60, 0.98f) : UiTheme.Hex(0x132833, 0.94f),
                ready ? UiTheme.Hex(0xFFFDF2) : UiTheme.Hex(0xD8ECE8),
                _L.FontPx(21f),
                () =>
                {
                    if (ready && !_isBusy() && _ctrl.CanCastSkill(petIndex))
                    {
                        DismissPreviewBubble();
                        _onSkillCast?.Invoke(petIndex);
                    }
                    else
                    {
                        DismissPreviewBubble();
                    }
                },
                plateSpritePath: ready ? "images/ui/button/plate_success.png" : null,
                addLabelOutline: ready,
                cornerRadius: 20);
            var stLe = statusBtn.gameObject.AddComponent<LayoutElement>();
            stLe.minHeight = _L.Px(46f);
            stLe.preferredHeight = _L.Px(46f);
            stLe.flexibleWidth = 1f;

            // 3. 乘区语义微胶囊行（仅直伤技能显示：连锁加成 + 克制倍率）
            if (hasDmgFactors)
            {
                double comboF = Formulas.SkillComboFactor(_ctrl.LastCombo);
                string comboLabel = _ctrl.LastCombo > 0 ? $"连锁 {_ctrl.LastCombo}  ×{comboF:0.00}" : "连锁 —  ×1.00";
                Color comboBg = comboF > 1.001 ? UiTheme.Hex(0x134232, 0.95f) : (comboF < 0.999 ? UiTheme.Hex(0x4A201D, 0.95f) : UiTheme.Hex(0x152934, 0.94f));
                Color comboRim = comboF > 1.001 ? UiTheme.Hex(0x64F0C2) : (comboF < 0.999 ? UiTheme.Hex(0xF08A78) : UiTheme.Hex(0x6E8E9A, 0.72f));
                Color comboFg = comboF > 1.001 ? UiTheme.Hex(0xDCFFF2) : (comboF < 0.999 ? UiTheme.Hex(0xFFDCD6) : UiTheme.Hex(0xDCEAE8));

                string ctrLabel;
                Color ctrBg, ctrRim, ctrFg;
                if (dmgCountered)
                {
                    double ctrF = Formulas.SkillElementMultiplier(string.IsNullOrEmpty(dmgEl) ? pet.Def.Element : dmgEl, _ctrl.Enemy.Def.Element);
                    string tag = ctrF > 1.001 ? "属性克制" : (ctrF < 0.999 ? "被敌抵抗" : "平属交锋");
                    ctrLabel = $"{tag}  ×{ctrF:0.00}";
                    ctrBg = ctrF > 1.001 ? UiTheme.Hex(0x134232, 0.95f) : (ctrF < 0.999 ? UiTheme.Hex(0x4A201D, 0.95f) : UiTheme.Hex(0x152934, 0.94f));
                    ctrRim = ctrF > 1.001 ? UiTheme.Hex(0x64F0C2) : (ctrF < 0.999 ? UiTheme.Hex(0xF08A78) : UiTheme.Hex(0x6E8E9A, 0.72f));
                    ctrFg = ctrF > 1.001 ? UiTheme.Hex(0xDCFFF2) : (ctrF < 0.999 ? UiTheme.Hex(0xFFDCD6) : UiTheme.Hex(0xDCEAE8));
                }
                else
                {
                    ctrLabel = "无视克制";
                    ctrBg = UiTheme.Hex(0x152934, 0.94f);
                    ctrRim = UiTheme.Hex(0x6E8E9A, 0.72f);
                    ctrFg = UiTheme.Hex(0xDCEAE8);
                }

                var factorRow = UiKit.CreateRect("FactorRow", stack);
                float fRowH = _L.Px(36f);
                var fLe = factorRow.gameObject.AddComponent<LayoutElement>();
                fLe.minHeight = fRowH;
                fLe.preferredHeight = fRowH;
                fLe.flexibleWidth = 1f;
                var hlg = factorRow.gameObject.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = _L.Px(10f);
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;

                var p1 = UiKit.CreatePill("FactorCombo", factorRow, comboBg, comboRim, 1.6f);
                var t1 = UiKit.CreateText("T", p1.transform, comboLabel, _L.FontPx(21f), comboFg, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)t1.transform, _L.Px(8f), 0f, _L.Px(8f), 0f);

                var p2 = UiKit.CreatePill("FactorCounter", factorRow, ctrBg, ctrRim, 1.6f);
                var t2 = UiKit.CreateText("T", p2.transform, ctrLabel, _L.FontPx(21f), ctrFg, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)t2.transform, _L.Px(8f), 0f, _L.Px(8f), 0f);
            }

            // 4. 鎏金菱花分隔线
            UiTooltipKit.CreateFiligreeDivider(stack, height: _L.Px(14f));

            // 5. 内凹技能说明子卡（精准测高，多行中文绝不重叠截断！）
            var descCard = UiTooltipKit.CreateSubCard("SkillDescCard", stack, TooltipTheme.Obsidian, leftAccentColor: fxCol);
            var descCardRt = (RectTransform)descCard.transform;
            float descPadL = _L.Px(22f);
            float descPadR = _L.Px(16f);
            float descPadV = _L.Px(12f);
            float descAvailW = innerWpx - descPadL - descPadR;
            var descTxt = UiKit.CreateText("Desc", descCardRt, skill.Desc ?? "", _L.FontPx(21.5f),
                UiTheme.Hex(0xF6F2E8), TextAnchor.UpperLeft, bold: false);
            descTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
            descTxt.verticalOverflow = VerticalWrapMode.Overflow;
            descTxt.lineSpacing = 1.22f;
            float descH = UiTooltipKit.MeasureWrappedHeight(descTxt, descAvailW, minHeight: _L.Px(38f), padY: _L.Px(6f));
            var descLe = descCard.gameObject.AddComponent<LayoutElement>();
            descLe.minHeight = descH + descPadV * 2f;
            descLe.preferredHeight = descH + descPadV * 2f;
            descLe.flexibleWidth = 1f;
            UiKit.Stretch((RectTransform)descTxt.transform, descPadL, descPadV, descPadR, descPadV);

            // 6. 局内双队长流派 / UR 副属性尊贵子卡（自然折行，绝不横向挤压变扁！）
            if (!string.IsNullOrEmpty(leaderTitle))
            {
                var ldCard = UiTooltipKit.CreateSubCard("LeaderRuleStrip", stack, TooltipTheme.Obsidian, leftAccentColor: leaderAccent);
                var ldCardRt = (RectTransform)ldCard.transform;
                float ldPadL = _L.Px(22f);
                float ldPadR = _L.Px(14f);
                float ldPadV = _L.Px(10f);
                float ldAvailW = innerWpx - ldPadL - ldPadR;

                var ldTitleTxt = UiKit.CreateText("LdTitle", ldCardRt, leaderTitle, _L.FontPx(21f),
                    leaderAccent, TextAnchor.MiddleLeft, bold: true);
                float ldTitleH = _L.Px(28f);
                UiKit.AnchorTopLeft((RectTransform)ldTitleTxt.transform, ldPadL, ldPadV, ldAvailW, ldTitleH);

                var ldBodyTxt = UiKit.CreateText("LdDesc", ldCardRt, leaderDesc ?? "", _L.FontPx(21f),
                    UiTheme.Hex(0xE8F4F0), TextAnchor.UpperLeft, bold: false);
                ldBodyTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
                ldBodyTxt.verticalOverflow = VerticalWrapMode.Overflow;
                ldBodyTxt.lineSpacing = 1.18f;
                float ldBodyH = UiTooltipKit.MeasureWrappedHeight(ldBodyTxt, ldAvailW, minHeight: _L.Px(28f), padY: _L.Px(4f));
                UiKit.AnchorTopLeft((RectTransform)ldBodyTxt.transform, ldPadL, ldPadV + ldTitleH + _L.Px(3f), ldAvailW, ldBodyH);

                float ldTotalH = ldPadV * 2f + ldTitleH + _L.Px(3f) + ldBodyH;
                var ldLe = ldCard.gameObject.AddComponent<LayoutElement>();
                ldLe.minHeight = ldTotalH;
                ldLe.preferredHeight = ldTotalH;
                ldLe.flexibleWidth = 1f;
            }

            // 立即强制重建布局获得精准高度，随后贴合锚点并智能防越界 + 挂接 4× 雕金箭头！
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(stack);
            float measuredHpx = Mathf.Max(_L.Px(210f), LayoutUtility.GetPreferredHeight(stack));
            float panelH750 = measuredHpx / _L.Scale;

            panelRt.sizeDelta = new Vector2(panelWpx, measuredHpx);
            UiKit.ApplySmartNineSlice(panel, measuredHpx, panelWpx);

            float anchorX750 = Mathf.Clamp(sv.BaseX750, 14f + panelW750 * 0.5f, BattleLayoutMetrics.LogicW - 14f - panelW750 * 0.5f);
            float baseTop750 = Mathf.Min(sv.BaseY750 - _L.PetSize * 0.5f, _L.HeroBarY);
            float arrowH750 = 18f;
            float anchorY750 = baseTop750 - arrowH750 - 2f - panelH750 * 0.5f;
            // 保护顶部顶栏与敌方血条不被超长气泡顶出屏幕
            float minCenterY750 = _L.HeaderY + 56f + panelH750 * 0.5f;
            if (anchorY750 < minCenterY750) anchorY750 = minCenterY750;

            _L.SetCenter(panelRt, anchorX750, anchorY750, panelW750, panelH750);

            // 底部 4× 鎏金指向三角（严格对准当前点击宠物的横向中心！）
            var arrow = UiTooltipKit.CreatePointerArrow(panelRt, TooltipTheme.Obsidian, pointUp: false, width: _L.Px(40f), height: _L.Px(22f));
            float arrowOff750 = Mathf.Clamp(sv.BaseX750 - anchorX750, -(panelW750 * 0.40f), panelW750 * 0.40f);
            var arrowRt = (RectTransform)arrow.transform;
            arrowRt.anchorMin = arrowRt.anchorMax = new Vector2(0.5f, 0f);
            arrowRt.pivot = new Vector2(0.5f, 1f);
            arrowRt.anchoredPosition = new Vector2(_L.Px(arrowOff750), _L.Px(9f));

            _bubbleAutoDismiss = _host.StartCoroutine(AutoDismissBubbleRoutine(4.5f));
        }

        private static bool TryInspectDirectDamageSkill(SkillDef skill, out string element, out bool countered)
        {
            element = null;
            countered = false;
            if (skill?.Effects == null) return false;
            for (int i = 0; i < skill.Effects.Count; i++)
            {
                var ef = skill.Effects[i];
                if (ef.Kind != "damage" && ef.Kind != "multiHit" && ef.Kind != "dot") continue;
                bool teamWide = ef.Source == "teamAtk";
                element = ef.Kind == "dot" ? null : ef.Element;
                countered = !teamWide && ef.Kind != "dot" && (!ef.ApplyCounter.HasValue || ef.ApplyCounter.Value);
                return true;
            }
            return false;
        }

        private IEnumerator AutoDismissBubbleRoutine(float sec)
        {
            yield return new WaitForSeconds(sec);
            DismissPreviewBubble();
        }

        private static Color BubbleTitleColor(string element)
        {
            switch (element)
            {
                case "metal": return UiTheme.Hex(0xFFE484);
                case "wood": return UiTheme.Hex(0x84F5C0);
                case "water": return UiTheme.Hex(0x88DCFF);
                case "fire": return UiTheme.Hex(0xFFA282);
                default: return UiTheme.Hex(0xF5D29A);
            }
        }

        // ════════════ 攻击冲刺 / 受击后撤 / 增益跃起 ════════════

        public IEnumerator DashAttackRoutine(int petIndex, float animSpeed = 1f)
        {
            if (petIndex < 0 || petIndex >= _slots.Count) yield break;
            var sv = _slots[petIndex];
            if (sv.DashCo != null && _host != null)
            {
                _host.StopCoroutine(sv.DashCo);
                sv.DashCo = null;
            }
            sv.DashCo = _host.StartCoroutine(DashAttackCoreRoutine(sv, animSpeed));
            yield return sv.DashCo;
        }

        private IEnumerator DashAttackCoreRoutine(SlotView sv, float animSpeed)
        {
            Vector2 basePos = _L.Pos(sv.BaseX750, sv.BaseY750);
            Vector2 dashPos = _L.Pos(sv.BaseX750, sv.BaseY750 - 34f);
            float dashDur = CombatCadenceMath.ScaleDur(BattleLayoutMetrics.AnimPetDash, animSpeed, 0.06f);
            float holdDur = CombatCadenceMath.ScaleDur(0.06f, animSpeed, 0.02f);
            float retDur = CombatCadenceMath.ScaleDur(BattleLayoutMetrics.AnimPetReturn, animSpeed, 0.07f);
            float t = 0f;
            while (t < dashDur && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.Lerp(basePos, dashPos, BattleEasings.OutQuad(Mathf.Clamp01(t / dashDur)));
                yield return null;
            }
            if (sv.RootRt != null) sv.RootRt.anchoredPosition = dashPos;
            yield return new WaitForSeconds(holdDur);
            t = 0f;
            while (t < retDur && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.Lerp(dashPos, basePos, BattleEasings.InQuad(Mathf.Clamp01(t / retDur)));
                yield return null;
            }
            if (sv.RootRt != null) sv.RootRt.anchoredPosition = basePos;
            sv.DashCo = null;
        }

        public void Recoil(bool heavy)
        {
            float drop750 = heavy ? 18f : 12f;
            for (int i = 0; i < _slots.Count; i++)
            {
                _host.StartCoroutine(RecoilSlotRoutine(_slots[i], drop750));
            }
        }

        private IEnumerator RecoilSlotRoutine(SlotView sv, float drop750)
        {
            Vector2 basePos = _L.Pos(sv.BaseX750, sv.BaseY750);
            Vector2 downPos = _L.Pos(sv.BaseX750, sv.BaseY750 + drop750);
            float t = 0f;
            while (t < 0.08f && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.Lerp(basePos, downPos, BattleEasings.OutQuad(t / 0.08f));
                yield return null;
            }
            t = 0f;
            while (t < 0.22f && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.LerpUnclamped(downPos, basePos, BattleEasings.OutBack(t / 0.22f));
                yield return null;
            }
            if (sv.RootRt != null) sv.RootRt.anchoredPosition = basePos;
        }

        public void Flourish()
        {
            for (int i = 0; i < _slots.Count; i++)
            {
                _host.StartCoroutine(FlourishSlotRoutine(_slots[i], i * 0.04f));
            }
        }

        private IEnumerator FlourishSlotRoutine(SlotView sv, float delaySec)
        {
            if (delaySec > 0f) yield return new WaitForSeconds(delaySec);
            Vector2 basePos = _L.Pos(sv.BaseX750, sv.BaseY750);
            Vector2 hopPos = _L.Pos(sv.BaseX750, sv.BaseY750 - 20f);
            float t = 0f;
            while (t < 0.14f && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.Lerp(basePos, hopPos, BattleEasings.OutQuad(t / 0.14f));
                yield return null;
            }
            t = 0f;
            while (t < 0.18f && sv.RootRt != null)
            {
                t += Time.deltaTime;
                sv.RootRt.anchoredPosition = Vector2.Lerp(hopPos, basePos, BattleEasings.InQuad(t / 0.18f));
                yield return null;
            }
            if (sv.RootRt != null) sv.RootRt.anchoredPosition = basePos;
        }
    }
}
