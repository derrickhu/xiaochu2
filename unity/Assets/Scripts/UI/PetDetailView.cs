using System;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>灵宠详情页水平滑切 + 轻点看大图手势处理器。</summary>
    public sealed class PetDetailSwipeArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Action<int> OnSwipeDelta;
        public Action OnTap;
        private Vector2 _downPos;
        private bool _dragged;

        public void OnPointerDown(PointerEventData eventData)
        {
            _downPos = eventData.position;
            _dragged = false;
        }

        public void OnBeginDrag(PointerEventData eventData) => _dragged = true;
        public void OnDrag(PointerEventData eventData) => _dragged = true;

        public void OnEndDrag(PointerEventData eventData)
        {
            Vector2 delta = eventData.position - _downPos;
            if (Mathf.Abs(delta.x) >= 64f && Mathf.Abs(delta.x) > Mathf.Abs(delta.y) * 1.15f)
            {
                OnSwipeDelta?.Invoke(delta.x < 0f ? 1 : -1);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_dragged && Vector2.Distance(_downPos, eventData.position) < 22f)
            {
                OnTap?.Invoke();
            }
        }
    }

    /// <summary>灵宠开放式展台接地呼吸动画 + 升级弹跳反馈（脚底稳立玉台不浮空，零 GC 帧驱动）。</summary>
    public sealed class PetShowcaseBob : MonoBehaviour
    {
        public float Amplitude = 0f;
        public float Speed = 2.0f;
        private RectTransform _rt;
        private Vector2 _basePos;
        private float _t;
        private float _hopT;

        private void Awake()
        {
            _rt = (RectTransform)transform;
            _basePos = _rt.anchoredPosition;
        }

        public void SyncBasePosition()
        {
            if (_rt == null) _rt = (RectTransform)transform;
            _basePos = _rt.anchoredPosition;
        }

        public void TriggerLevelUpHop()
        {
            _hopT = 1f;
        }

        private void Update()
        {
            if (_rt == null) return;
            float dt = Time.unscaledDeltaTime;
            _t += dt * Speed;
            float breathe = Mathf.Sin(_t) * 0.014f;
            float hopY = 0f;
            if (_hopT > 0f)
            {
                _hopT = Mathf.Max(0f, _hopT - dt * 4.4f);
                float u = 1f - _hopT; // 0 -> 1
                hopY = Mathf.Sin(u * Mathf.PI) * 24f;
                float stretch = Mathf.Sin(u * Mathf.PI) * 0.085f;
                _rt.localScale = new Vector3(1f - stretch * 0.45f, 1f + stretch, 1f);
            }
            else
            {
                _rt.localScale = new Vector3(1f - breathe * 0.45f, 1f + breathe, 1f);
            }
            float bobY = Amplitude > 0.01f ? Mathf.Sin(_t) * Amplitude : 0f;
            _rt.anchoredPosition = new Vector2(_basePos.x, _basePos.y + bobY + hopY);
        }
    }

    /// <summary>
    /// 灵宠升级按钮丝滑连点/长按驱动器：
    /// - 按下即响应首级（零抬手延迟），按住 >= 0.30s 自动加速连升（0.13s -> 0.068s/级）
    /// - 抬手或离界立即结束连升并通知防抖落盘，绝不与 Unity Button.onClick 重复触发
    /// </summary>
    public sealed class PressScaleHoldUpgrade : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Func<bool, bool> OnUpgradeStep; // arg: isHoldTick -> return true if succeeded
        public Action OnHoldEnded;

        private bool _holding;
        private float _holdElapsed;
        private float _nextTickAt;
        private int _holdCount;
        private Vector3 _baseScale = Vector3.one;

        private void Awake() => _baseScale = transform.localScale;

        public void OnPointerDown(PointerEventData eventData)
        {
            _holding = true;
            _holdElapsed = 0f;
            _holdCount = 0;
            _nextTickAt = 0.30f;
            transform.localScale = _baseScale * 0.94f;
            bool ok = OnUpgradeStep != null && OnUpgradeStep(false);
            if (!ok) _holding = false;
        }

        public void OnPointerUp(PointerEventData eventData) => StopHold();
        public void OnPointerExit(PointerEventData eventData) => StopHold();
        private void OnDisable() => StopHold();

        private void StopHold()
        {
            if (_holding)
            {
                _holding = false;
                OnHoldEnded?.Invoke();
            }
            transform.localScale = _baseScale;
        }

        private void Update()
        {
            if (!_holding) return;
            _holdElapsed += Time.unscaledDeltaTime;
            if (_holdElapsed < _nextTickAt) return;
            _holdCount++;
            float interval = Mathf.Max(0.068f, 0.13f - _holdCount * 0.008f);
            _nextTickAt = _holdElapsed + interval;
            bool ok = OnUpgradeStep != null && OnUpgradeStep(true);
            if (!ok)
            {
                StopHold();
            }
        }
    }

    /// <summary>
    /// 灵宠详情页（v2.3.0 业界顶流杂志式开放鉴赏重构 · 青玉鎏金体系）：
    /// - 全屏开放云巅白玉莲台背景（scene_pet_detail.jpg），彻底废除压抑的旧米黄框与像素白椭圆
    /// - 顶栏羽化墨青幕 + 青玉返回钮 + 居中墨玉鎏金名匾 + 右上「出战中/上阵/下阵」快捷胶囊
    /// - 开放式灵台主舞台：396px 全身灵宠伴柔和呼吸悬浮与纯高斯五行灵韵伫立云巅白玉莲台；
    ///   左浮「五行玉徽 / 品质定位印 / 战力值」，右浮紧凑「原貌/限定外观」精工竖列，两侧墨玉鎏金切宠圆徽；
    ///   脚下墨玉鎏金底座带收纳「等级 + 翠玉经验条 + 五星 + 页码」
    /// - 下半杂志式深墨青玉图鉴档案卡：三列精工属性卡（大字数值 + 下级增量预览 + 彩光条）+ 精工分卡式技能区（主动 / 被动 / 队长）
    /// - 底部深墨青玉操作坞：真缎面香槟金「升星」主钮（可升星红金角标）+ 青玉翡翠「升级」主钮
    /// </summary>
    public sealed class PetDetailView : MonoBehaviour
    {
        private const float MarginX = 32f;
        private const float InnerW = PortraitViewport.DesignW - MarginX * 2f; // 1016

        private IAppRouter _router;
        private string _petId;
        private Action _onBack;
        private bool _preview;
        private RectTransform _fullscreenRoot;
        private bool _skinAdBusy;
        private ScrollRect _infoScroll;

        // ── 零销毁原位升级刷新缓存引用（彻底消灭连点卡顿！） ──
        private RectTransform _fxOverlayRt;
        private PetShowcaseBob _showcaseBob;
        private Image _showcaseArtImg;
        private Image _showcaseAuraImg;
        private Color _showcaseAuraBaseColor;
        private Text _lvTxt;
        private Text _powTxt;
        private string _roleDisplayName;
        private readonly Text[] _statValTxts = new Text[3];
        private readonly Text[] _statDeltaTxts = new Text[3];
        private readonly RectTransform[] _statFillRts = new RectTransform[3];
        private readonly RectTransform[] _statCardRts = new RectTransform[3];
        private float _statBarW;
        private Image _lvBtnImg;
        private Text _lvBtnTitle;
        private Text _lvBtnSub;
        private int _lastMasteryRank;
        private int _lastUnlockedPassiveCount;

        // 连升动效与防抖存盘状态
        private int _upgradeStreak;
        private float _streakResetTimer;
        private float _saveDebounceTimer;
        private float _auraFlashT;
        private float _statPulseT;
        private int _holdHapticCounter;

        private sealed class UpgradePopItem
        {
            public RectTransform Rt;
            public Text Txt;
            public Vector2 StartPos;
            public float T;
            public float Dur;
            public Color BaseCol;
        }
        private readonly List<UpgradePopItem> _upgradePops = new List<UpgradePopItem>(12);

        // 1-2 首通战后黄金第 4 拍：一次性「升级新宠 → 直入 1-3」快捷体验状态
        private static string _pendingQuickBattleStageId;
        private static string _pendingQuickBattleLabel;
        private string _quickBattleStageId;
        private string _quickBattleLabel;
        private bool _upgradedInQuickFlow;
        private GameObject _upgradeGuideHandGo;
        private GameObject _starBtnGo;
        private GameObject _quickBattleCtaGo;
        private RectTransform _quickUpgradeBannerRt;
        private Text _quickUpgradeBannerLbl;

        public static void ArmPostUpgradeQuickBattle(string stageId, string stageLabel)
        {
            _pendingQuickBattleStageId = stageId;
            _pendingQuickBattleLabel = stageLabel;
        }

        private void OnDisable() => PlayerData.Instance.FlushDeferredSave();
        private void OnDestroy() => PlayerData.Instance.FlushDeferredSave();

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            if (_saveDebounceTimer > 0f)
            {
                _saveDebounceTimer -= dt;
                if (_saveDebounceTimer <= 0f)
                {
                    PlayerData.Instance.FlushDeferredSave();
                }
            }

            if (_streakResetTimer > 0f)
            {
                _streakResetTimer -= dt;
                if (_streakResetTimer <= 0f) _upgradeStreak = 0;
            }

            if (_auraFlashT > 0f && _showcaseAuraImg != null)
            {
                _auraFlashT = Mathf.Max(0f, _auraFlashT - dt * 3.2f);
                float glow = _auraFlashT * _auraFlashT;
                Color c = Color.Lerp(_showcaseAuraBaseColor, new Color(1f, 0.92f, 0.56f, 0.85f), glow);
                _showcaseAuraImg.color = c;
                _showcaseAuraImg.rectTransform.localScale = Vector3.one * (1f + glow * 0.24f);
            }

            if (_statPulseT > 0f)
            {
                _statPulseT = Mathf.Max(0f, _statPulseT - dt * 5.2f);
                float sc = 1f + Mathf.Sin(_statPulseT * Mathf.PI) * 0.14f;
                if (_lvTxt != null) _lvTxt.rectTransform.localScale = Vector3.one * sc;
                if (_powTxt != null) _powTxt.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(_statPulseT * Mathf.PI) * 0.10f);
                for (int i = 0; i < 3; i++)
                {
                    if (_statValTxts[i] != null) _statValTxts[i].rectTransform.localScale = Vector3.one * sc;
                }
            }

            for (int i = _upgradePops.Count - 1; i >= 0; i--)
            {
                var p = _upgradePops[i];
                if (p.Rt == null || p.Txt == null)
                {
                    _upgradePops.RemoveAt(i);
                    continue;
                }
                p.T += dt;
                float u = Mathf.Clamp01(p.T / p.Dur);
                float ease = 1f - (1f - u) * (1f - u);
                p.Rt.anchoredPosition = p.StartPos + new Vector2(0f, ease * 62f);
                float a = u < 0.6f ? 1f : Mathf.Clamp01(1f - (u - 0.6f) / 0.4f);
                var c = p.BaseCol;
                c.a = a;
                p.Txt.color = c;
                if (p.T >= p.Dur)
                {
                    Destroy(p.Rt.gameObject);
                    _upgradePops.RemoveAt(i);
                }
            }
        }

        public void Init(IAppRouter router, string petId, Action onBack = null, bool preview = false)
        {
            _router = router;
            _petId = petId;
            _onBack = onBack;
            _preview = preview;
            _quickBattleStageId = _pendingQuickBattleStageId;
            _quickBattleLabel = _pendingQuickBattleLabel;
            _pendingQuickBattleStageId = null;
            _pendingQuickBattleLabel = null;
            _upgradedInQuickFlow = false;
            BuildScene(preserveScroll: false);
            var pet = BalanceDatabase.Instance.GetPet(_petId);
            if (pet != null) AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.DetailInspect, volScale: 0.72f);
        }

        public void Refresh() => BuildScene(preserveScroll: true);

        /// <summary>供自动化验收驱动直达主动技能升级详情弹窗，校验多阶精通与 ★1~★5 升阶排版与对比度。</summary>
        public void OpenActiveSkillDetailForAudit()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(_petId);
            if (pet == null) return;
            bool owned = pd.IsOwned(pet.Id);
            bool readOnly = _preview || !owned;
            int lv = readOnly ? db.Root.Defaults.InitialPetLevel : pd.PetLevel(pet.Id);
            int star = readOnly ? db.Root.Defaults.InitialPetStar : pd.PetStar(pet.Id);
            var scaledSkill = SkillEngine.SkillForPet(pet, star, lv, db);
            if (scaledSkill != null) ShowSkillUpgradeModal(pet, scaledSkill, lv, star, db);
        }

        /// <summary>供自动化验收驱动直达灵宠完整档案弹窗（校验灵印附灵/化境潜觉/独立觉醒零文字出框与按钮间距）。</summary>
        public void OpenFullProfileForAudit()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(_petId);
            if (pet == null) return;
            bool owned = pd.IsOwned(pet.Id);
            bool readOnly = _preview || !owned;
            int lv = readOnly ? db.Root.Defaults.InitialPetLevel : pd.PetLevel(pet.Id);
            int star = readOnly ? db.Root.Defaults.InitialPetStar : pd.PetStar(pet.Id);
            ShowFullProfileModal(pet, lv, star, readOnly, db, restoreScrollY: 960f);
        }

        private void BuildScene(bool preserveScroll = true)
        {
            float? restoreScrollY = preserveScroll ? UiKit.CaptureScrollY(_infoScroll) : null;
            _infoScroll = null;

            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);
            _upgradePops.Clear();
            _showcaseBob = null;
            _showcaseArtImg = null;
            _showcaseAuraImg = null;
            _lvTxt = null;
            _powTxt = null;
            _lvBtnImg = null;
            _lvBtnTitle = null;
            _lvBtnSub = null;
            _quickUpgradeBannerRt = null;
            _quickUpgradeBannerLbl = null;
            for (int i = 0; i < 3; i++) { _statValTxts[i] = null; _statDeltaTxts[i] = null; _statFillRts[i] = null; _statCardRts[i] = null; }

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(_petId);
            if (pet == null)
            {
                var back = UiKit.CreateButton("BackFallback", root, "返回灵宠", UiTheme.Gold, Color.white, 30, () => _router.OpenCodex());
                UiKit.AnchorCenter((RectTransform)back.transform, 0f, 0f, 320f, 92f);
                return;
            }

            bool owned = pd.IsOwned(pet.Id);
            bool readOnly = _preview || !owned;
            int lv = readOnly ? db.Root.Defaults.InitialPetLevel : pd.PetLevel(pet.Id);
            int star = readOnly ? db.Root.Defaults.InitialPetStar : pd.PetStar(pet.Id);
            int maxLv = db.GetStarProfile(star).MaxLevel;
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            float screenH = PortraitViewport.TallScreen
                ? Mathf.Max(PortraitViewport.DesignH, PortraitViewport.DesignW * Screen.height / Mathf.Max(1f, Screen.width))
                : PortraitViewport.DesignH;
            _roleDisplayName = db.GetRole(pet.Role)?.Name ?? pet.Role;

            string equippedSkinId = readOnly ? null : pd.EquippedSkinOf(pet.Id);
            var equippedSkin = !string.IsNullOrEmpty(equippedSkinId) ? db.GetSkin(equippedSkinId) : null;
            bool skinOn = equippedSkin != null;

            // 1. 全屏等比 T0 仙山玉台圣境背景（穿限定皮肤时叠加柔和月夜紫靛氛围）
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_pet_detail.jpg");
            if (skinOn)
            {
                var moonVeil = UiKit.CreateImage("SkinAtmosphere", root, UiTheme.Hex(0x0D1434, 0.30f));
                UiKit.Stretch((RectTransform)moonVeil.transform);
            }

            // 2. 轻盈顶栏：青玉返回钮 + 居中 T0 浮雕祥云翠玉拱匾「灵宠详情」（1:1 复刻概念稿！）+ 右上立体雕花「上阵/下阵」微钮（全量真美术贴图，零程序胶囊！）
            float headerY = topSafe + 66f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x0A1B23, 0.30f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 100f);

            UiKit.CreateBackButton(root, () =>
            {
                PlayerData.Instance.FlushDeferredSave();
                if (_onBack != null) _onBack();
                else _router.OpenCodex();
            }, headerY);

            var headerPlaque = UiKit.CreateSpriteImage("PetPlaque", root, UiKit.T0HeaderPlaqueJadePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.AddShadow(headerPlaque, new Color(0.02f, 0.08f, 0.09f, 0.50f), 0f, -6f);
            var hprt = UiKit.AnchorTop((RectTransform)headerPlaque.transform, headerY - 66f, 520f, 132f);
            var hpTxt = UiKit.CreateText("Title", hprt, "灵宠详情", 42, UiTheme.Hex(0xFFF9E6), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorCenter((RectTransform)hpTxt.transform, 0f, 4f, 340f, 56f);
            UiKit.AddOutline(hpTxt, UiTheme.Hex(0x09241E, 0.96f), 2.4f);
            UiKit.AddShadow(hpTxt, new Color(0.02f, 0.08f, 0.07f, 0.56f), 0f, -2.5f);

            if (!readOnly)
            {
                bool inTeam = pd.IsInTeam(pet.Id);
                var teamBtnImg = UiKit.CreateT0Panel(
                    "TeamBtn",
                    root,
                    inTeam ? UiKit.T0MiniBtnJadePath : UiKit.T0MiniBtnGoldPath,
                    raycast: true,
                    targetW: 176f,
                    targetH: 60f);
                UiKit.AddShadow(teamBtnImg, new Color(0.02f, 0.08f, 0.09f, 0.48f), 0f, -4f);
                var tbrt = UiKit.AnchorTopRight((RectTransform)teamBtnImg.transform, 20f, headerY - 30f, 176f, 60f);
                var tbl = UiKit.CreateText("L", tbrt, inTeam ? "下阵" : "上阵", 30, inTeam ? UiTheme.Hex(0xF0FFF8) : UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tbl.transform);
                UiKit.AddOutline(tbl, inTeam ? UiTheme.Hex(0x08261E, 0.96f) : UiTheme.Hex(0x4A2606, 0.96f), 2.0f);
                var tb = teamBtnImg.gameObject.AddComponent<Button>();
                tb.targetGraphic = teamBtnImg;
                tb.transition = Selectable.Transition.None;
                teamBtnImg.gameObject.AddComponent<PressScaleFeedback>();
                tb.onClick.AddListener(() => OnToggleTeam(pet.Id, inTeam));
            }

            // 3. 精准 1:1 比例划分：上半 56% 开放仙山玉台巨幅立绘圣境 + 下半全宽雕花青玉卷轴（外框与内卡净留白分层、零压框！）
            float scrollBot = 16f + botSafe;
            float scrollH = Mathf.Clamp(Mathf.Round(screenH * 0.436f), 844f, 934f);
            float scrollTop = screenH - scrollBot - scrollH;

            // 上半巨幅开放灵台（灵宠稳站金环莲台正中央 + 右侧烈焰品级大徽章与三圆外观栏 + 玉台前缘尖角鎏金名牌与悬空五星）
            BuildOpenHeroShowcase(root, pet, readOnly, lv, star, maxLv, equippedSkin, topSafe + 108f, scrollTop, db, pd);

            // 下半 T0 青玉鎏金雕花卷轴（完全 1:1 复刻概念图三行精工排版：暖玉三列属性 + 双并排玄翠技能方卡 + 卷内升星/升级双钮）
            BuildJadeScrollCard(root, pet, lv, star, maxLv, readOnly, scrollTop, scrollBot, scrollH, db, pd);

            // 1-2 首通后极速升级单行常驻指引框（置顶栏下方晴空区，零遮挡立绘与按钮）
            if (!string.IsNullOrEmpty(_quickBattleStageId) && owned && !readOnly)
            {
                string nextLbl = string.IsNullOrEmpty(_quickBattleLabel) ? "下一关" : _quickBattleLabel;
                string guideTxt = _upgradedInQuickFlow
                    ? $"战力大涨！点左下<color=#A82814>「挑战 {nextLbl}」</color>"
                    : "连点右下<color=#A82814>「升级」</color>，提升灵宠战力！";
                var (bRt, bLbl) = GuideOverlays.ShowPersistentTaskBanner(
                    root, guideTxt, anchorTop: true, topOffset: headerY + 76f, maxWidth: 660f);
                _quickUpgradeBannerRt = bRt;
                _quickUpgradeBannerLbl = bLbl;
            }

            // 独立升级光效/属性飘字浮层（升级刷新不销毁，确保爆星与 +属性 丝滑完整播完）
            _fxOverlayRt = UiKit.CreateRect("UpgradeFxOverlay", root);
            UiKit.Stretch(_fxOverlayRt);

            // 全屏立绘/技能升级/完整档案弹窗浮层
            _fullscreenRoot = UiKit.CreateRect("FullscreenPreview", root);
            UiKit.Stretch(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(false);

            // 记录当前被动与主动技里程碑，仅跨里程碑时才需重建技能卡片
            _lastMasteryRank = Formulas.SkillMasteryRank(lv, db);
            _lastUnlockedPassiveCount = CountUnlockedPassives(pet, lv, star, db);

            if (restoreScrollY.HasValue && restoreScrollY.Value > 1f)
            {
                ShowFullProfileModal(pet, lv, star, readOnly, db, restoreScrollY);
            }
        }

        private void BuildOpenHeroShowcase(
            RectTransform root,
            PetDef pet,
            bool readOnly,
            int lv,
            int star,
            int maxLv,
            PetSkinDef equippedSkin,
            float topY,
            float scrollTop,
            BalanceDatabase db,
            PlayerData pd)
        {
            bool skinOn = equippedSkin != null;
            var ownedList = pd.OwnedPetIds;
            bool canBrowse = !readOnly && ownedList.Count > 1 && ownedList.Contains(pet.Id);
            var skins = db.GetSkinsOfPet(pet.Id);

            float stageH = Mathf.Max(640f, scrollTop - topY);
            var stageArea = UiKit.CreateRect("OpenShowcaseStage", root);
            UiKit.AnchorTop(stageArea, topY, PortraitViewport.DesignW, stageH);

            // 全幅透明手势层（左右滑切宠 + 轻点看全屏高清鉴赏）
            var hitImg = UiKit.CreateImage("HeroGestureHit", stageArea, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)hitImg.transform);
            var swipe = hitImg.gameObject.AddComponent<PetDetailSwipeArea>();
            swipe.OnTap = () =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.DetailInspect, volScale: 0.86f);
                if (skinOn) ShowSkinFullscreen(equippedSkin, pet);
                else ShowBaseFullscreen(pet, star);
            };
            if (canBrowse) swipe.OnSwipeDelta = SwitchPetByDelta;

            // ── 中央五行灵韵与微粒（居于立绘后层，绝不遮挡山门瀑布与古松！） ──
            Color elCol = UiTheme.ElementColor(pet.Element);
            _showcaseAuraBaseColor = new Color(elCol.r, elCol.g, elCol.b, 0.28f);
            var aura = UiKit.CreateImage("PetAura", stageArea, _showcaseAuraBaseColor);
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorBottom((RectTransform)aura.transform, 210f, 580f, 520f);
            _showcaseAuraImg = aura;

            PetElementShowcaseFx.Attach(stageArea, pet.Element, backdropSize: 470f, backdropOffset: new Vector2(0f, 36f), moteSpreadX: 250f, moteSpreadY: 180f, moteCount: 8);

            // 脚下柔和接地影（精准落于仙山金环莲台正圆盘中央！脚前清晰露出整圈发光符文与石台前沿，绝不站到台边悬崖！）
            const float bannerBot = 8f;
            const float bannerH = 132f;
            const float petFootBaseY = 228f;
            var footShadow = UiKit.CreateImage("FootShadow", stageArea, new Color(0.02f, 0.10f, 0.11f, 0.46f));
            footShadow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorBottom((RectTransform)footShadow.transform, petFootBaseY - 22f, 356f, 64f);

            // ── 莲台前缘 T0 尖角六边翡翠鎏金英雄名牌 + 无底托 5 枚立体金星轻悬上沿（1:1 复刻概念稿，零丑陋黑胶囊！） ──
            int hp = Formulas.PetHp(pet, lv, star, db);
            int atk = Formulas.PetAtk(pet, lv, star, db);
            int rcv = Formulas.PetRcv(pet, lv, star, db);
            int power = Formulas.PetPowerRating(atk, hp, rcv);

            const float bannerW = 684f;
            var banner = UiKit.CreateT0Panel("PetNameBanner", stageArea, UiKit.T0HeroNamePlaquePath, raycast: false, targetW: bannerW, targetH: bannerH);
            UiKit.AddShadow(banner, new Color(0.02f, 0.08f, 0.09f, 0.58f), 0f, -8f);
            var bnRt = UiKit.AnchorBottom((RectTransform)banner.transform, bannerBot, bannerW, bannerH);

            // 5 枚立体金星直接轻悬于名牌上金边正中（彻底删除丑陋程序黑底胶囊，每星自带深暖投影清晰出挑！）
            var stars = UiKit.CreateStarRow(stageArea, star, db.Root.Growth.MaxPetStar, starSize: 42f, gap: 6f, darkBg: true);
            UiKit.AnchorBottom(stars, bannerBot + bannerH - 18f, stars.sizeDelta.x, stars.sizeDelta.y);
            for (int si = 0; si < stars.childCount; si++)
            {
                var stImg = stars.GetChild(si).GetComponent<Image>();
                if (stImg != null) UiKit.AddShadow(stImg, new Color(0.04f, 0.10f, 0.08f, 0.72f), 0f, -3f);
            }

            // 名牌内部宽幅高清晰排版（避开左右 108px 尖角翠钻装饰耳）
            var nameRow = UiKit.CreateRect("NameRow", bnRt);
            UiKit.AnchorTop(nameRow, 22f, bannerW - 216f, 48f);
            var nameTxt = UiKit.CreateText("PetNameTxt", nameRow, pet.Name, 40, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)nameTxt.transform, 40, 0, 40, 0);
            UiKit.AddOutline(nameTxt, UiTheme.Hex(0x09241E, 0.98f), 2.6f);
            UiKit.AddShadow(nameTxt, new Color(0.02f, 0.08f, 0.07f, 0.62f), 0f, -2.5f);

            float nameSideOff = Mathf.Min(194f, pet.Name.Length * 22f + 30f);
            var miniOrb = UiKit.CreateSpriteImage("MiniOrb", nameRow, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)miniOrb.transform, -nameSideOff, 0f, 36f, 36f);

            var miniRole = UiKit.CreateRoleIcon(nameRow, pet.Role, size: 36f);
            UiKit.AnchorCenter(miniRole, nameSideOff, 0f, 36f, 36f);

            var metaTxt = UiKit.CreateText("LvTxt", bnRt, $"Lv.{lv}/{maxLv} · {_roleDisplayName} · 战力 {power}", 30, UiTheme.Hex(0xE4FFF4), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)metaTxt.transform, 18f, bannerW - 208f, 38f);
            UiKit.AddOutline(metaTxt, UiTheme.Hex(0x07201A, 0.94f), 1.8f);
            _lvTxt = metaTxt;
            _powTxt = null;

            // 巨幅视觉等高归一化全身灵宠立绘（稳踏金环圆盘中心 y=228f，按实测不透明跨度补偿留白，与概念稿银刃灵狐 1:1 主角比例对齐！）
            string bodyPath = AssetLoader.PetShowcasePath(pet.Id, star, equippedSkin?.Id);
            LivingRigCatalog.ResolveShowcaseVerticalBounds(pet.Id, equippedSkin?.Id, bodyPath, out float vMin, out float vMax);
            float visibleSpan = Mathf.Clamp(vMax - vMin, 0.46f, 0.96f);
            float targetVisualH = Mathf.Clamp(stageH * 0.56f, 476f, 592f);
            float artSz = Mathf.Clamp(targetVisualH / visibleSpan, 536f, 770f);
            float artW = Mathf.Round(artSz * 0.84f);
            float footOffset = Mathf.Clamp(vMin, 0f, 0.32f) * artSz;
            float artBottomY = petFootBaseY - footOffset;
            var bodyImg = UiKit.CreateSpriteImage("ShowcaseArt", stageArea, bodyPath, preserveAspect: true);
            var bodyRt = (RectTransform)bodyImg.transform;
            bodyRt.anchorMin = bodyRt.anchorMax = new Vector2(0.5f, 0f);
            bodyRt.pivot = new Vector2(0.5f, 0f);
            bodyRt.sizeDelta = new Vector2(artW, artSz);
            bodyRt.anchoredPosition = new Vector2(0f, artBottomY);
            _showcaseArtImg = bodyImg;
            _showcaseBob = bodyImg.gameObject.AddComponent<PetShowcaseBob>();
            _showcaseBob.SyncBasePosition();

            // 静默预热左右相邻两只灵宠的立绘，左右滑切零闪烁直出
            if (canBrowse)
            {
                int curIdx = ownedList.IndexOf(pet.Id);
                if (curIdx >= 0)
                {
                    string prevId = ownedList[(curIdx - 1 + ownedList.Count) % ownedList.Count];
                    string nextId = ownedList[(curIdx + 1) % ownedList.Count];
                    AssetLoader.PrewarmSprites(new[]
                    {
                        AssetLoader.PetShowcasePath(prevId, pd.PetStar(prevId), pd.EquippedSkinOf(prevId)),
                        AssetLoader.PetShowcasePath(nextId, pd.PetStar(nextId), pd.EquippedSkinOf(nextId)),
                    }, battleScoped: false, highPriority: false);
                }
            }

            // ── 7×6 天元大盘专属雕花微牌（真美术贴图，置于左上返回钮玉穗下方，零程序胶囊！） ──
            var showcaseArch = LeaderArchetypeEngine.ResolveProfile(pet);
            if (showcaseArch != null && showcaseArch.Enables7x6Board)
            {
                var g76Pill = UiKit.CreateT0Panel("Grand7x6Pill", stageArea, UiKit.T0MiniBtnJadePath, raycast: false, tint: new Color(0.76f, 0.94f, 1.00f, 1f), targetW: 214f, targetH: 54f);
                UiKit.AddShadow(g76Pill, new Color(0.02f, 0.08f, 0.12f, 0.48f), 0f, -4f);
                var g76Rt = UiKit.AnchorTopLeft((RectTransform)g76Pill.transform, 20f, 94f, 214f, 54f);
                var g76Txt = UiKit.CreateText("GT", g76Rt, "★ 7×6大盘", 30, UiTheme.Hex(0xECFCFF), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)g76Txt.transform, 10, 2, 10, 2);
                UiKit.AddOutline(g76Txt, UiTheme.Hex(0x062030, 0.95f), 1.8f);
            }

            // ── 右侧巨幅浮雕鎏金品级大徽章（1:1 复刻概念稿显眼 UR/SSR/SR/R 烈焰翼纹徽章）+ 恒定三圆雕花外观列（原貌 + 2D典藏皮肤 + 3D至尊形态预留位！） ──
            float crestAlpha = pet.Rarity >= 3 ? 0.58f : 0.42f;
            var rarGlow = UiKit.CreateImage("RarCrestGlow", stageArea, new Color(UiTheme.RarityColor(pet.Rarity).r, UiTheme.RarityColor(pet.Rarity).g, UiTheme.RarityColor(pet.Rarity).b, crestAlpha));
            rarGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopRight((RectTransform)rarGlow.transform, -14f, -8f, 232f, 208f);

            const float crestH = 162f;
            var rarCrest = UiKit.CreateRarityBadge(stageArea, pet.Rarity, crestH);
            float crestW = Mathf.Clamp(rarCrest.sizeDelta.x, 152f, 184f);
            UiKit.AnchorTopRight(rarCrest, 12f, 12f, crestW, crestH);
            UiKit.AddShadow(rarCrest.GetComponent<Image>(), new Color(0.06f, 0.03f, 0.01f, 0.48f), 0f, -6f);

            // 垂直居中正对大徽章轴线排布 3 枚雕花圆框外观徽章（全 100 宠统一展示：已有皮肤直切，暂未推出则展示「典藏外观」「3D至尊」尊享筹备槽！）
            float crestCenterRight = 12f + crestW * 0.5f;
            BuildRightSkinColumn(stageArea, pet, star, skins, readOnly, pd, 192f, crestCenterRight);

            // 左右轻巧切宠箭头（居于莲台两侧偏下，绝不遮挡立绘、古松或右侧三圆外观列！）
            if (canBrowse)
            {
                float arrowBottomY = 176f;
                CreateStageArrow(stageArea, "PrevArrow", "images/ui/icon/nav_arrow_left.png", true, stageH - arrowBottomY - 84f, 16f, () => SwitchPetByDelta(-1));
                CreateStageArrow(stageArea, "NextArrow", "images/ui/icon/nav_arrow_right.png", false, stageH - arrowBottomY - 84f, 16f, () => SwitchPetByDelta(1));
            }
        }

        private void BuildRightSkinColumn(
            RectTransform stageArea,
            PetDef pet,
            int star,
            List<PetSkinDef> skins,
            bool readOnly,
            PlayerData pd,
            float topY,
            float columnCenterRight)
        {
            string equippedId = readOnly ? null : pd.EquippedSkinOf(pet.Id);
            const float sz = 108f;
            const float step = 126f;
            float rightMargin = Mathf.Max(20f, columnCenterRight - sz * 0.5f);

            // 第 1 枚：原貌外观（手绘雕金圆框 + 选中时暖金仙晕）
            BuildCircularSkinMedallion(stageArea, rightMargin, topY, sz, "Origin", AssetLoader.PetBaseAvatarPath(pet.Id, star),
                selected: string.IsNullOrEmpty(equippedId), owned: true, isSkin: false, () =>
                {
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    if (readOnly || string.IsNullOrEmpty(equippedId))
                    {
                        AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.DetailInspect, volScale: 0.80f);
                        return;
                    }
                    string prevSkin = equippedId;
                    pd.EquipSkin(pet.Id, null);
                    Backend.AnalyticsService.Instance.TrackSkinEquip(prevSkin, pet.Id, false);
                    UiKit.ShowToast("已换回原貌");
                    BuildScene();
                });

            // 第 2 枚：已上线第 1 款限定皮肤，或「2D 典藏外观 · 筹备中」手绘青绿仙裳圆徽
            if (skins != null && skins.Count >= 1)
            {
                var sk = skins[0];
                bool skOwned = !readOnly && pd.IsSkinOwned(sk.Id);
                bool skSelected = !readOnly && equippedId == sk.Id;
                var capSk = sk;
                BuildCircularSkinMedallion(stageArea, rightMargin, topY + step, sz, sk.Id, AssetLoader.PetAvatarPath(pet.Id, 1, sk.Id),
                    selected: skSelected, owned: skOwned, isSkin: true, () =>
                    {
                        if (!skOwned)
                        {
                            ShowSkinFullscreen(capSk, pet);
                            return;
                        }
                        if (skSelected) return;
                        pd.EquipSkin(pet.Id, capSk.Id);
                        Backend.AnalyticsService.Instance.TrackSkinEquip(capSk.Id, pet.Id, true);
                        AudioManager.PlaySfx("ui_click", 0.8f);
                        UiKit.ShowToast($"已穿上 · {capSk.Name}");
                        BuildScene();
                    });
            }
            else
            {
                BuildFutureSkinMedallion(stageArea, rightMargin, topY + step, sz, "Future2D", UiKit.T0SkinSlot2dFuturePath,
                    auraColor: new Color(0.96f, 0.84f, 0.46f, 0.34f), showPadlock: true,
                    () => ShowUpcomingAppearanceModal(pet, is3D: false, readOnly: readOnly));
            }

            // 第 3 枚：已上线第 2 款限定皮肤，或「3D 至尊外观 · 敬请期待」星仪晶莲圆徽
            if (skins != null && skins.Count >= 2)
            {
                var sk = skins[1];
                bool skOwned = !readOnly && pd.IsSkinOwned(sk.Id);
                bool skSelected = !readOnly && equippedId == sk.Id;
                var capSk = sk;
                BuildCircularSkinMedallion(stageArea, rightMargin, topY + step * 2f, sz, sk.Id, AssetLoader.PetAvatarPath(pet.Id, 1, sk.Id),
                    selected: skSelected, owned: skOwned, isSkin: true, () =>
                    {
                        if (!skOwned)
                        {
                            ShowSkinFullscreen(capSk, pet);
                            return;
                        }
                        if (skSelected) return;
                        pd.EquipSkin(pet.Id, capSk.Id);
                        Backend.AnalyticsService.Instance.TrackSkinEquip(capSk.Id, pet.Id, true);
                        AudioManager.PlaySfx("ui_click", 0.8f);
                        UiKit.ShowToast($"已穿上 · {capSk.Name}");
                        BuildScene();
                    });
            }
            else
            {
                BuildFutureSkinMedallion(stageArea, rightMargin, topY + step * 2f, sz, "Future3D", UiKit.T0SkinSlot3dFuturePath,
                    auraColor: new Color(0.50f, 0.88f, 1.00f, 0.42f), showPadlock: false,
                    () => ShowUpcomingAppearanceModal(pet, is3D: true, readOnly: readOnly));
            }
        }

        private static void BuildCircularSkinMedallion(
            RectTransform stageArea,
            float rightMargin,
            float topY,
            float size,
            string key,
            string avatarPath,
            bool selected,
            bool owned,
            bool isSkin,
            Action onClick)
        {
            var holder = UiKit.CreateRect($"SkinRing_{key}", stageArea);
            var hrt = UiKit.AnchorTopRight(holder, rightMargin, topY, size, size);

            if (selected)
            {
                var halo = UiKit.CreateImage("Halo", hrt, new Color(1f, 0.88f, 0.45f, 0.82f), raycast: false);
                halo.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 0f, size + 52f, size + 52f);
            }

            var bgDisc = UiKit.CreateImage("BgDisc", hrt, Color.white, raycast: true);
            bgDisc.sprite = UiSprites.Circle(
                isSkin ? UiTheme.Hex(0x142238, 0.96f) : UiTheme.Hex(0x0E282C, 0.96f),
                Color.clear,
                0f,
                96);
            UiKit.Stretch((RectTransform)bgDisc.transform, 7, 7, 7, 7);

            var maskGo = new GameObject("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(hrt, false);
            var maskImg = maskGo.GetComponent<Image>();
            maskImg.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 96);
            maskImg.raycastTarget = false;
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.Stretch((RectTransform)maskGo.transform, 10, 10, 10, 10);

            var av = UiKit.CreateSpriteImage("Av", maskGo.transform, avatarPath, preserveAspect: true);
            UiKit.Stretch((RectTransform)av.transform);

            if (isSkin && !owned)
            {
                var dim = UiKit.CreateImage("Dim", maskGo.transform, UiTheme.Hex(0x081022, 0.46f));
                UiKit.Stretch((RectTransform)dim.transform);
            }

            // 手绘 T0 雕花鎏金/青玉圆环压边（1:1 复刻概念稿圆框精工珠宝质感！）
            var ringFrame = UiKit.CreateSpriteImage(
                "RingFrame",
                hrt,
                selected ? UiKit.T0SkinRingActivePath : UiKit.T0SkinRingIdlePath,
                preserveAspect: true,
                raycast: false,
                fadeInSec: 0f,
                priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)ringFrame.transform, -3, -3, -3, -3);

            if (isSkin && !owned)
            {
                var lk = UiKit.CreateImage("Lock", hrt, Color.white);
                lk.sprite = UiSprites.PadlockIcon();
                UiKit.AnchorBottomRight((RectTransform)lk.transform, 2f, 2f, 30f, 30f);
            }

            var btn = bgDisc.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgDisc;
            btn.transition = Selectable.Transition.None;
            hrt.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        private static void BuildFutureSkinMedallion(
            RectTransform stageArea,
            float rightMargin,
            float topY,
            float size,
            string key,
            string spritePath,
            Color auraColor,
            bool showPadlock,
            Action onClick)
        {
            var holder = UiKit.CreateRect($"SkinRing_{key}", stageArea);
            var hrt = UiKit.AnchorTopRight(holder, rightMargin, topY, size, size);

            var halo = UiKit.CreateImage("Halo", hrt, auraColor, raycast: false);
            halo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 0f, size + 36f, size + 36f);

            var med = UiKit.CreateSpriteImage("Medallion", hrt, spritePath, preserveAspect: true, raycast: true, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)med.transform, -2, -2, -2, -2);

            if (showPadlock)
            {
                var lk = UiKit.CreateImage("Lock", hrt, new Color(1f, 0.96f, 0.84f, 0.92f), raycast: false);
                lk.sprite = UiSprites.PadlockIcon();
                UiKit.AnchorBottomRight((RectTransform)lk.transform, 2f, 2f, 28f, 28f);
            }

            var btn = med.gameObject.AddComponent<Button>();
            btn.targetGraphic = med;
            btn.transition = Selectable.Transition.None;
            hrt.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                onClick?.Invoke();
            });
        }

        private void ShowUpcomingAppearanceModal(PetDef pet, bool is3D, bool readOnly)
        {
            if (_fullscreenRoot == null || pet == null) return;
            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);

            void CloseModal()
            {
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            }

            var mask = UiKit.CreateImage("UpcomingSkinMask", _fullscreenRoot, UiTheme.Hex(0x051014, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            var maskBtn = mask.gameObject.AddComponent<Button>();
            maskBtn.targetGraphic = mask;
            maskBtn.transition = Selectable.Transition.None;
            maskBtn.onClick.AddListener(CloseModal);

            const float modalW = 880f;
            const float modalH = 720f;
            var box = UiKit.CreateT0Panel("UpcomingSkinScroll", _fullscreenRoot, UiKit.T0ScrollJadePath, raycast: true, targetW: modalW, targetH: modalH);
            UiKit.AddShadow(box, new Color(0f, 0.05f, 0.06f, 0.56f), 0f, -12f);
            var brt = UiKit.AnchorCenter((RectTransform)box.transform, 0f, 0f, modalW, modalH);

            var plaque = UiKit.CreateNamePlaque("UpcomingPlaque", brt, is3D ? "3D 至尊外观" : "典藏外观筹备", plate: "modal", width: 520f, height: 112f, fontSize: 40);
            UiKit.AnchorTop(plaque, -40f, 520f, 112f);

            var closeB = UiKit.CreateCloseButton(brt, CloseModal);
            UiKit.AnchorTopRight((RectTransform)closeB.transform, 14f, 6f, 84f, 84f);

            var aura = UiKit.CreateImage("MedAura", brt, is3D ? new Color(0.48f, 0.86f, 1f, 0.44f) : new Color(0.98f, 0.84f, 0.42f, 0.40f));
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)aura.transform, 90f, 260f, 260f);

            var med = UiKit.CreateSpriteImage("MedArt", brt, is3D ? UiKit.T0SkinSlot3dFuturePath : UiKit.T0SkinSlot2dFuturePath, preserveAspect: true, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.AnchorTop((RectTransform)med.transform, 122f, 196f, 196f);

            var card = UiKit.CreateT0Panel("DescCard", brt, UiKit.T0InlayJadePath, raycast: false, targetW: modalW - 116f, targetH: 184f);
            var crt = UiKit.AnchorTop((RectTransform)card.transform, 344f, modalW - 116f, 184f);

            string titleLine = is3D
                ? $"「{pet.Name}」次世代 3D 至尊形态即将开启"
                : $"「{pet.Name}」限定典藏皮肤正在精工绘制";
            string subLine = is3D
                ? "全 3D 精模灵动待机 · 全景鉴赏 · 顶级奥义演出"
                : "上线后解锁全新立绘、专属粒子特效与语音演艺";
            var titleTxt = UiKit.CreateText("T", crt, titleLine, 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)titleTxt.transform, 32f, modalW - 160f, 48f);
            var subTxt = UiKit.CreateText("S", crt, subLine, 30, UiTheme.Hex(0xE2F4EE), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorBottom((RectTransform)subTxt.transform, 34f, modalW - 160f, 48f);

            if (!readOnly && _router != null)
            {
                var shopBtn = UiKit.CreateT0SculptedButton("GoSkinShopBtn", brt, "逛逛霓裳华阁", null, isGold: true, () =>
                {
                    CloseModal();
                    _router.OpenShop("skin", () => _router.OpenPetDetail(pet.Id, _onBack, _preview));
                }, targetW: 340f, targetH: 88f, withSheen: true);
                UiKit.AnchorBottomLeft((RectTransform)shopBtn.transform, 78f, 54f, 340f, 88f);

                var okBtn = UiKit.CreateT0SculptedButton("OkUpcomingBtn", brt, "知道了", null, isGold: false, CloseModal, targetW: 320f, targetH: 88f, withSheen: false);
                UiKit.AnchorBottomRight((RectTransform)okBtn.transform, 78f, 54f, 320f, 88f);
            }
            else
            {
                var okBtn = UiKit.CreateT0SculptedButton("OkUpcomingBtn", brt, "知道了", null, isGold: false, CloseModal, targetW: 340f, targetH: 88f, withSheen: false);
                UiKit.AnchorBottom((RectTransform)okBtn.transform, 54f, 340f, 88f);
            }
        }

        private static void CreateStageArrow(RectTransform parent, string name, string iconPath, bool isLeft, float topY, float edgeInset, Action onClick)
        {
            var hit = UiKit.CreateImage(name, parent, new Color(0, 0, 0, 0), raycast: true);
            RectTransform rt = isLeft
                ? UiKit.AnchorTopLeft((RectTransform)hit.transform, edgeInset, topY, 92f, 92f)
                : UiKit.AnchorTopRight((RectTransform)hit.transform, edgeInset, topY, 92f, 92f);
            var ic = UiKit.CreateSpriteImage("Ic", rt, iconPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 0f, 76f, 76f);
            var b = hit.gameObject.AddComponent<Button>();
            b.targetGraphic = hit;
            b.transition = Selectable.Transition.None;
            hit.gameObject.AddComponent<PressScaleFeedback>();
            b.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                onClick?.Invoke();
            });
        }

        // ═══════════ T0 青玉鎏金雕花卷轴（1:1 复刻概念图：暖玉三列属性 + 双并排玄翠技能方卡 + 卷内升星/升级主钮） ═══════════

        private void BuildJadeScrollCard(
            RectTransform root,
            PetDef pet,
            int lv,
            int star,
            int maxLv,
            bool readOnly,
            float scrollTop,
            float scrollBot,
            float scrollH,
            BalanceDatabase db,
            PlayerData pd)
        {
            // 全宽大气 T0 青玉鎏金卷轴（1064px 宽，实测左右玉边宽 61px，内边距严格取 94px 留足 33px 净宣纸留白彻底杜绝内卡压外框！）
            const float scrollW = 1064f;
            var sheetFrame = UiKit.CreateT0Panel("InfoSheet", root, UiKit.T0ScrollJadePath, raycast: false, targetW: scrollW, targetH: scrollH);
            UiKit.AddShadow(sheetFrame, new Color(0.02f, 0.08f, 0.09f, 0.52f), 0f, -8f);
            var srt = UiKit.AnchorBottom((RectTransform)sheetFrame.transform, scrollBot, scrollW, scrollH);

            // 严格遵守工作室《零程序绘与外框留白分层法则》：内边距 > 玉轴边幅(61px) + 33px 净宣纸，露出四角卷云与立体投影分层！
            const float padX = 94f;
            float innerW = scrollW - padX * 2f; // 876
            float topRollerInset = 82f;
            float botRollerInset = 76f;
            float usableH = scrollH - topRollerInset - botRollerInset;

            // ── 第 1 行：3 列暖玉宣纸雕花属性牌（生命 / 攻击 / 回复）—— 100% 真实雕刻凹槽 + 晶透光泽进度条，严禁代码画条！ ──
            int hp = Formulas.PetHp(pet, lv, star, db);
            int atk = Formulas.PetAtk(pet, lv, star, db);
            int rcv = Formulas.PetRcv(pet, lv, star, db);
            bool hasNextLv = !readOnly && lv < maxLv;
            int dHp = hasNextLv ? Formulas.PetHp(pet, lv + 1, star, db) - hp : 0;
            int dAtk = hasNextLv ? Formulas.PetAtk(pet, lv + 1, star, db) - atk : 0;
            int dRcv = hasNextLv ? Formulas.PetRcv(pet, lv + 1, star, db) - rcv : 0;

            int maxStar = db.Root.Growth.MaxPetStar;
            int maxStarLv = db.GetStarProfile(maxStar).MaxLevel;
            float hpVis = Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)hp / Mathf.Max(1, Formulas.PetHp(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f);
            float atkVis = Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)atk / Mathf.Max(1, Formulas.PetAtk(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f);
            float rcvVis = Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)rcv / Mathf.Max(1, Formulas.PetRcv(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f);

            const float statCardH = 168f;
            const float cardGap = 18f;
            float statCardW = Mathf.Floor((innerW - cardGap * 2f) / 3f); // 280
            _statBarW = statCardW - 50f; // 230

            var statRow = UiKit.CreateRect("StatCardRow", srt);
            UiKit.AnchorTop(statRow, topRollerInset, innerW, statCardH);

            var statCards = new (string icon, string label, int val, int delta, float ratio, string barFillPath)[]
            {
                ("images/ui/icon/stat_hp.png", "生命", hp, dHp, hpVis, UiKit.T0StatBarHpPath),
                ("images/ui/icon/stat_atk.png", "攻击", atk, dAtk, atkVis, UiKit.T0StatBarAtkPath),
                ("images/ui/icon/stat_rcv.png", "回复", rcv, dRcv, rcvVis, UiKit.T0StatBarRcvPath),
            };

            for (int i = 0; i < statCards.Length; i++)
            {
                var sc = statCards[i];
                var box = UiKit.CreateT0Panel($"StatCard_{i}", statRow, UiKit.T0TabletIvoryPath, raycast: false, targetW: statCardW, targetH: statCardH);
                UiKit.AddShadow(box, new Color(0.20f, 0.14f, 0.05f, 0.34f), 0f, -6f);
                var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, i * (statCardW + cardGap), 0f, statCardW, statCardH);
                _statCardRts[i] = brt;

                var ic = UiKit.CreateSpriteImage("Ic", brt, sc.icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, 20f, 18f, 38f, 38f);

                var lb = UiKit.CreateText("Lb", brt, sc.label, 30, UiTheme.Hex(0x2A4640), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)lb.transform, 60f, 18f, 84f, 38f);

                var dl = UiKit.CreateText("Delta", brt, sc.delta > 0 ? $"+{sc.delta}" : "", 30, UiTheme.Hex(0x0E754E), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)dl.transform, 18f, 18f, 114f, 38f);
                dl.gameObject.SetActive(sc.delta > 0);
                _statDeltaTxts[i] = dl;

                var valTxt = UiKit.CreateText("Val", brt, sc.val.ToString(), 44, UiTheme.Hex(0x2B1A0E), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)valTxt.transform, 24f, 60f, statCardW - 48f, 52f);
                _statValTxts[i] = valTxt;

                // 100% 真实美术凹槽底框 + 晶透高光填充条（彻底消灭程序画 CreatePill 扁平色条！）
                float bw = _statBarW;
                const float troughH = 24f;
                const float fillH = 18f;
                var trk = UiKit.CreateT0Panel("Trk", brt, UiKit.T0StatBarTroughPath, raycast: false, targetW: bw, targetH: troughH);
                var trt = UiKit.AnchorBottom((RectTransform)trk.transform, 20f, bw, troughH);

                var fl = UiKit.CreateT0Panel("Fl", trt, sc.barFillPath, raycast: false, targetW: Mathf.Max(26f, (bw - 6f) * sc.ratio), targetH: fillH);
                var frt = (RectTransform)fl.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = new Vector2(3f, 0f);
                frt.sizeDelta = new Vector2(Mathf.Max(26f, (bw - 6f) * sc.ratio), fillH);
                _statFillRts[i] = frt;
            }

            // ── 第 2 行：左右并排两张 T0 深玄翠雕花技能方卡（带独立投影分层与真美术微钮！） ──
            const float ctaH = 122f;
            const float rowGap = 20f;
            float skillRowTop = topRollerInset + statCardH + rowGap;
            float skillRowH = Mathf.Clamp(usableH - statCardH - ctaH - rowGap * 2f, 316f, 434f);
            const float skillGap = 20f;
            float skillCardW = Mathf.Floor((innerW - skillGap) * 0.5f); // 428

            var skillRow = UiKit.CreateRect("SkillPairRow", srt);
            UiKit.AnchorTop(skillRow, skillRowTop, innerW, skillRowH);

            // 2a. 左方卡：主动技能（点击展开完整「技能升级详情」弹窗：技Lv.1~5 + ★1~★5 成长曲线！）
            var scaledSkill = SkillEngine.SkillForPet(pet, star, lv, db);
            int masteryRank = Formulas.SkillMasteryRank(lv, db);
            BuildSquareSkillCard(
                skillRow,
                "ActiveSkillCard",
                x: 0f,
                w: skillCardW,
                h: skillRowH,
                iconPath: scaledSkill != null ? AssetLoader.SkillIconPath(scaledSkill.Id) : null,
                fallbackGlyph: "主",
                ringColor: UiTheme.ChampagneGold,
                title: scaledSkill != null ? $"主动 · {TrimShortTitle(scaledSkill.Name, 5)}" : "主动绝技",
                subLine: scaledSkill != null ? $"技Lv.{masteryRank} · 冷却{scaledSkill.Cd}回合" : "暂未习得",
                cueText: "升级详情 ›",
                cueIsGold: true,
                onClick: scaledSkill != null
                    ? (Action)(() =>
                    {
                        AudioManager.PlaySfx("ui_click", 0.76f);
                        ShowSkillUpgradeModal(pet, scaledSkill, lv, star, db);
                    })
                    : null);

            // 2b. 右方卡：被动 / 完整档案（点击展开「灵宠完整档案」弹窗：全被动 + 双队长流派/7×6 + 独立觉醒 + 灵印附灵 + 化境潜觉！）
            var passives = BuildPassiveDisplayList(pet, lv, star, db);
            string passiveTitle = "被动 · 灵佑";
            string passiveSub = "点击查看全部绝技";
            string passiveIcon = null;
            if (passives.Count > 0)
            {
                var p0 = passives[0];
                passiveTitle = $"被动 · {TrimShortTitle(p0.name, 5)}";
                passiveIcon = AssetLoader.PassiveIconPath(p0.name);
                passiveSub = CondensePassiveSubLine(p0.desc);
            }
            BuildSquareSkillCard(
                skillRow,
                "PassiveProfileCard",
                x: skillCardW + skillGap,
                w: skillCardW,
                h: skillRowH,
                iconPath: passiveIcon,
                fallbackGlyph: "被",
                ringColor: UiTheme.Hex(0x7AEAC4),
                title: passiveTitle,
                subLine: passiveSub,
                cueText: "完整档案 ›",
                cueIsGold: false,
                onClick: () =>
                {
                    AudioManager.PlaySfx("ui_click", 0.76f);
                    ShowFullProfileModal(pet, lv, star, readOnly, db, restoreScrollY: null);
                });

            // ── 第 3 行：卷轴内底缘鎏金「升星」+ 翠玉「升级」双主钮（1:1 复刻概念图卷内双钮，净宣纸托底层次分明！） ──
            if (readOnly)
            {
                var hintBar = UiKit.CreateT0Panel("PreviewBar", srt, UiKit.T0TabletIvoryPath, raycast: false, targetW: innerW, targetH: 88f);
                UiKit.AddShadow(hintBar, new Color(0.20f, 0.14f, 0.05f, 0.30f), 0f, -5f);
                var hrt = UiKit.AnchorBottom((RectTransform)hintBar.transform, botRollerInset + 14f, innerW, 88f);
                var hint = UiKit.CreateText("PreviewHint", hrt, "◆  章节通关奖励预览 · ★1 初始形态  ◆", 31, UiTheme.Hex(0x2B1A0E), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)hint.transform, 16, 4, 16, 4);
            }
            else
            {
                BuildScrollCtaRow(srt, pet, lv, star, maxLv, innerW, ctaH, botRollerInset, pd);
            }
        }

        private static void BuildSquareSkillCard(
            RectTransform parent,
            string name,
            float x,
            float w,
            float h,
            string iconPath,
            string fallbackGlyph,
            Color ringColor,
            string title,
            string subLine,
            string cueText,
            bool cueIsGold,
            Action onClick)
        {
            var card = UiKit.CreateT0Panel(name, parent, UiKit.T0InlayJadePath, raycast: onClick != null, targetW: w, targetH: h);
            UiKit.AddShadow(card, new Color(0.18f, 0.12f, 0.04f, 0.36f), 0f, -6f);
            var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, x, 0f, w, h);

            if (onClick != null)
            {
                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                card.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.975f;
                btn.onClick.AddListener(() => onClick());
            }

            float extraH = Mathf.Max(0f, h - 328f);
            float iconTop = 22f + extraH * 0.20f;
            const float iconSz = 110f;

            // 居中圆形灵技光环 + 手绘雕金莲环圆框图标（1:1 复刻概念图方卡顶中发光圆徽！）
            var icGlow = UiKit.CreateImage("IconGlow", crt, new Color(ringColor.r, ringColor.g, ringColor.b, 0.30f));
            icGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)icGlow.transform, iconTop - 16f, iconSz + 48f, iconSz + 48f);

            var skIcon = UiKit.CreateSkillCircleIcon(crt, iconPath, iconSz, locked: false, ringColor, fallbackGlyph);
            UiKit.AnchorTop(skIcon, iconTop, iconSz, iconSz);
            var bezel = UiKit.CreateSpriteImage("GoldBezel", skIcon, UiKit.T0SkinRingActivePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)bezel.transform, -5, -5, -5, -5);

            // 手绘鎏金菱纹细分隔线（1:1 复刻概念图）
            float divY = iconTop + iconSz + 14f + extraH * 0.12f;
            var div = UiKit.CreateSpriteImage("GoldDiv", crt, "images/ui/tier0/tooltip_divider_gold.png", preserveAspect: false);
            div.color = new Color(1f, 0.96f, 0.84f, 0.92f);
            UiKit.AnchorTop((RectTransform)div.transform, divY, w - 76f, 16f);

            // 居中亮金标题 + 单行清爽参数副文
            float titleY = divY + 18f + extraH * 0.10f;
            var tTitle = UiKit.CreateText("Title", crt, title, 32, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)tTitle.transform, titleY, w - 34f, 42f);
            UiKit.AddOutline(tTitle, UiTheme.Hex(0x08221D, 0.92f), 1.6f);

            var tSub = UiKit.CreateText("Sub", crt, subLine, 30, UiTheme.Hex(0xD8F4EC), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTop((RectTransform)tSub.transform, titleY + 44f, w - 34f, 40f);

            // 底部立体浮雕 9-Slice 真美术微钮（彻底取代程序 CreatePill 胶囊！）
            var cue = UiKit.CreateT0Panel("Cue", crt, cueIsGold ? UiKit.T0MiniBtnGoldPath : UiKit.T0MiniBtnJadePath, raycast: false, targetW: 214f, targetH: 50f);
            var cueRt = UiKit.AnchorBottom((RectTransform)cue.transform, 18f + extraH * 0.12f, 214f, 50f);
            var cueT = UiKit.CreateText("T", cueRt, cueText, 30, cueIsGold ? UiTheme.Hex(0xFFFDF2) : UiTheme.Hex(0xECFFF8), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)cueT.transform, 10, 0, 10, 0);
            UiKit.AddOutline(cueT, cueIsGold ? UiTheme.Hex(0x4A2606, 0.95f) : UiTheme.Hex(0x07261E, 0.95f), 1.8f);
        }

        private static string TrimShortTitle(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length > maxChars ? s.Substring(0, maxChars) : s;
        }

        private static string CondensePassiveSubLine(string desc)
        {
            if (string.IsNullOrEmpty(desc)) return "点击查看详情";
            string s = desc
                .Replace("常驻：", "")
                .Replace("每回合：", "每回")
                .Replace("开局：", "开局")
                .Replace("最大生命 ", "血");
            if (s.Length > 12) s = s.Substring(0, 11) + "…";
            return s;
        }

        /// <summary>灵宠完整档案弹窗（点击右侧被动/档案卡展开：全量被动 + 双队长流派/7×6 + 独立觉醒 + 灵印附灵 + 化境潜觉，零信息丢失且保滚动位置！）。</summary>
        private void ShowFullProfileModal(
            PetDef pet,
            int lv,
            int star,
            bool readOnly,
            BalanceDatabase db,
            float? restoreScrollY = null)
        {
            if (_fullscreenRoot == null || pet == null) return;
            var pd = PlayerData.Instance;

            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);
            _infoScroll = null;

            void CloseProfileModal()
            {
                _infoScroll = null;
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            }

            var mask = UiKit.CreateImage("ProfileMask", _fullscreenRoot, UiTheme.Hex(0x051014, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            var maskBtn = mask.gameObject.AddComponent<Button>();
            maskBtn.targetGraphic = mask;
            maskBtn.transition = Selectable.Transition.None;
            maskBtn.onClick.AddListener(CloseProfileModal);

            const float modalW = 972f;
            const float modalH = 1420f;
            var scrollBox = UiKit.CreateT0Panel("FullProfileScroll", _fullscreenRoot, UiKit.T0ScrollJadePath, raycast: true, targetW: modalW, targetH: modalH);
            UiKit.AddShadow(scrollBox, new Color(0f, 0.05f, 0.06f, 0.56f), 0f, -12f);
            var brt = UiKit.AnchorCenter((RectTransform)scrollBox.transform, 0f, 0f, modalW, modalH);

            var plaque = UiKit.CreateNamePlaque("ProfileModalPlaque", brt, $"{pet.Name} · 档案", plate: "modal", width: 560f, height: 120f, fontSize: 42);
            UiKit.AnchorTop(plaque, -42f, 560f, 120f);

            var closeB = UiKit.CreateCloseButton(brt, CloseProfileModal);
            UiKit.AnchorTopRight((RectTransform)closeB.transform, 14f, 6f, 84f, 84f);

            const float insetX = 48f;
            const float padX = 12f;
            float contentInnerW = modalW - insetX * 2f - padX * 2f; // 852
            const float skillIconSz = 80f;
            const float cardPad = 22f;
            float textX = cardPad + skillIconSz + 16f;
            float textW = contentInnerW - textX - cardPad;

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "ProfileArchiveScroll",
                brt,
                left: insetX,
                bottom: 154f,
                right: insetX,
                top: 94f,
                spacing: 14f,
                padding: new RectOffset((int)padX, (int)padX, 6, 20));
            _infoScroll = sr;

            // 1. 全部被动绝技
            AddEditorialHeader(contentRt, "被动绝技", contentInnerW);
            var passives = BuildPassiveDisplayList(pet, lv, star, db);
            for (int i = 0; i < passives.Count; i++)
            {
                var pr = passives[i];
                bool nearUnlock = !pr.unlocked && pr.reqLevel > 0 && (pr.reqLevel - lv) <= 5;
                string fullText = pr.unlocked
                    ? $"{pr.name}：{pr.desc}"
                    : $"[{pr.unlockHint}] {pr.name}：{pr.desc}";

                var pTag = CreateSkillTag(contentRt, "被动",
                    pr.unlocked ? UiTheme.Hex(0x286C8C) : UiTheme.Hex(0x3B4D54),
                    pr.unlocked ? UiTheme.Hex(0xF0F9FC) : UiTheme.Hex(0xC2D2D6));
                float tagW = pTag.sizeDelta.x;
                float bodyW = Mathf.Max(180f, textW - tagW - 14f);
                float bodyH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(fullText, 30, bodyW) * 1.20f);
                float pCardH = Mathf.Max(84f + cardPad * 2f, bodyH + cardPad * 2f + 18f);

                var pCard = UiKit.CreateT0Panel(
                    $"PassiveCard_{i}",
                    contentRt,
                    UiKit.T0InlayJadePath,
                    raycast: false,
                    tint: pr.unlocked ? Color.white : new Color(0.76f, 0.80f, 0.82f, 0.90f),
                    targetW: contentInnerW,
                    targetH: pCardH);
                UiKit.SetLayoutHeight(pCard, pCardH);
                var pcrt = (RectTransform)pCard.transform;
                pTag.SetParent(pcrt, false);

                var pIcon = UiKit.CreateSkillCircleIcon(pcrt, AssetLoader.PassiveIconPath(pr.name), skillIconSz, locked: !pr.unlocked,
                    pr.unlocked ? UiTheme.JadeAccent : UiTheme.Hex(0x789096), "被");
                UiKit.AnchorTopLeft(pIcon, cardPad, (pCardH - skillIconSz) * 0.5f, skillIconSz, skillIconSz);
                UiKit.AnchorTopLeft(pTag, textX, (pCardH - pTag.sizeDelta.y) * 0.5f, tagW, pTag.sizeDelta.y);

                Color bodyCol = pr.unlocked ? UiTheme.Hex(0xE8F6F2) : (nearUnlock ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xBFD4D6));
                var body = UiKit.CreateText("Body", pcrt, fullText, 30, bodyCol, TextAnchor.MiddleLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)body.transform, textX + tagW + 14f, cardPad * 0.5f, bodyW, pCardH - cardPad);
            }

            // 2. 双队长流派与 7×6 大盘
            var detailArch = LeaderArchetypeEngine.ResolveProfile(pet);
            string detailSubEl = LeaderArchetypeEngine.SubElementOf(pet);
            if (detailArch != null || pet.LeaderSkill != null)
            {
                AddEditorialHeader(contentRt, "双队长流派", contentInnerW);
                bool is7x6 = detailArch != null && detailArch.Enables7x6Board;
                string archHead = detailArch != null
                    ? $"【{detailArch.Title}】{detailArch.RuleSummary}"
                    : (string.IsNullOrEmpty(pet.LeaderSkill.Text) ? pet.LeaderSkill.Name : $"{pet.LeaderSkill.Name}：{pet.LeaderSkill.Text}");
                string extraNote = is7x6
                    ? "\n◆主/副队长上阵即触发 7×6 大盘（换下恢复 6×5）"
                    : (!string.IsNullOrEmpty(detailSubEl)
                        ? $"\n◆UR副属【{BalanceDatabase.ElementName(detailSubEl)}】追加 {(int)Math.Round(LeaderArchetypeEngine.SubElementStrikeRatio * 100.0)}% 双打点"
                        : "\n◆站主队长(中路)或副队长(右翼)双倍率乘算");
                string leaderText = archHead + extraNote;

                var lTag = CreateSkillTag(contentRt, is7x6 ? "7×6" : "队长",
                    is7x6 ? UiTheme.Hex(0x105D84) : UiTheme.Hex(0xA87620),
                    is7x6 ? UiTheme.Hex(0xE8FCFF) : UiTheme.Hex(0xFFF8E0));
                float tagW = lTag.sizeDelta.x;
                float bodyW = Mathf.Max(180f, textW - tagW - 14f);
                float bodyH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(leaderText, 30, bodyW) * 1.24f);
                float lCardH = Mathf.Max(96f + cardPad * 2f, bodyH + cardPad * 2f + 26f);

                var lCard = UiKit.CreateT0Panel(
                    "LeaderSkillCard",
                    contentRt,
                    UiKit.T0InlayJadePath,
                    raycast: false,
                    tint: is7x6 ? new Color(0.84f, 0.96f, 1.00f, 1f) : Color.white,
                    targetW: contentInnerW,
                    targetH: lCardH);
                UiKit.SetLayoutHeight(lCard, lCardH);
                var lcrt = (RectTransform)lCard.transform;
                lTag.SetParent(lcrt, false);

                var lIcon = UiKit.CreateSkillCircleIcon(lcrt, null, skillIconSz, locked: false,
                    is7x6 ? UiTheme.Hex(0x7AE8FF) : UiTheme.ChampagneGold, is7x6 ? "盘" : "长");
                UiKit.AnchorTopLeft(lIcon, cardPad, (lCardH - skillIconSz) * 0.5f, skillIconSz, skillIconSz);
                UiKit.AnchorTopLeft(lTag, textX, (lCardH - lTag.sizeDelta.y) * 0.5f, tagW, lTag.sizeDelta.y);

                var body = UiKit.CreateText("Body", lcrt, leaderText, 30, is7x6 ? UiTheme.Hex(0xDCF8FF) : UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                body.lineSpacing = 1.18f;
                UiKit.AnchorTopLeft((RectTransform)body.transform, textX + tagW + 14f, cardPad * 0.5f, bodyW, lCardH - cardPad);
            }

            // 3. 独立觉醒徽章
            string equippedAssistId = !readOnly ? pd.GetPetAssist(pet.Id) : null;
            PetDef assistPetDef = !string.IsNullOrEmpty(equippedAssistId) ? db.GetPet(equippedAssistId) : null;
            PetAssistCombatBonus assistBonus = assistPetDef != null
                ? PetAwakeningEngine.ComputeAssistBonus(pet, assistPetDef, pd.PetLevel(assistPetDef.Id), pd.PetStar(assistPetDef.Id), db)
                : null;

            AddEditorialHeader(contentRt, "独立觉醒", contentInnerW);
            var awkSlots = PetAwakeningEngine.ResolveSlots(
                pet, star,
                assistBonus != null ? (PetAwakeningKind?)assistBonus.InheritedAwakening : null);
            for (int i = 0; i < awkSlots.Count; i++)
            {
                var slot = awkSlots[i];
                var meta = PetAwakeningEngine.GetMeta(slot.Kind);
                Color acc = UiTheme.Hex(meta.AccentHex);
                bool active = slot.Unlocked;
                string tagStr = slot.FromAssist ? "灵印继承" : (active ? "已激活" : $"★{slot.UnlockStar}解锁");

                string awkStr = $"{meta.ShortName} · {meta.Summary}";
                float awkW = contentInnerW - 284f;
                float awkTextH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(awkStr, 30, awkW) * 1.16f);
                float aCardH = Mathf.Max(112f, awkTextH + 42f);
                var aCard = UiKit.CreateT0Panel(
                    $"AwkCard_{i}",
                    contentRt,
                    UiKit.T0InlayJadePath,
                    raycast: false,
                    tint: active ? Color.white : new Color(0.76f, 0.80f, 0.82f, 0.90f),
                    targetW: contentInnerW,
                    targetH: aCardH);
                UiKit.SetLayoutHeight(aCard, aCardH);
                var acrt = (RectTransform)aCard.transform;

                var badgeCircle = UiKit.CreateImage("Badge", acrt, Color.white);
                badgeCircle.sprite = UiSprites.Circle(
                    active ? new Color(acc.r * 0.28f, acc.g * 0.28f, acc.b * 0.28f, 0.98f) : UiTheme.Hex(0x162228, 0.92f),
                    active ? acc : UiTheme.Hex(0x6E8690),
                    2.2f, 64);
                var bcRt = UiKit.AnchorTopLeft((RectTransform)badgeCircle.transform, 22f, (aCardH - 62f) * 0.5f, 62f, 62f);
                var gTxt = UiKit.CreateText("G", bcRt, meta.Glyph, 32, active ? acc : UiTheme.Hex(0x9BB4BC), TextAnchor.MiddleCenter, true, true);
                UiKit.Stretch((RectTransform)gTxt.transform);

                var stPill = UiKit.CreatePill("State", acrt,
                    slot.FromAssist ? UiTheme.Hex(0x4C2268, 0.96f) : (active ? UiTheme.Hex(0x144B3A, 0.96f) : UiTheme.Hex(0x283A40, 0.94f)),
                    slot.FromAssist ? UiTheme.Hex(0xE89EFF) : (active ? UiTheme.Hex(0x70F0C4) : UiTheme.Hex(0x829AA4)),
                    1.4f);
                var spRt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 20f, (aCardH - 40f) * 0.5f, 146f, 40f);
                var stTxt = UiKit.CreateText("ST", spRt, tagStr, 30,
                    slot.FromAssist ? UiTheme.Hex(0xFCE8FF) : (active ? UiTheme.Hex(0xDCFFF2) : UiTheme.Hex(0xC6D8DC)),
                    TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)stTxt.transform, 6, 0, 6, 0);

                var lineTxt = UiKit.CreateText("Line", acrt, awkStr, 30,
                    active ? UiTheme.Hex(0xF0FAF6) : UiTheme.Hex(0xBFD4D6), TextAnchor.MiddleLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)lineTxt.transform, 98f, 16f, awkW, aCardH - 32f);
            }

            // 4. 灵印附灵 & 化境潜觉印记（全部动态测高 + 充裕留白，彻底杜绝文字顶破/压出玄翠边框！）
            if (!readOnly)
            {
                AddEditorialHeader(contentRt, "灵印附灵", contentInnerW);
                if (assistBonus != null)
                {
                    var inhMeta = PetAwakeningEngine.GetMeta(assistBonus.InheritedAwakening);
                    string elTag = assistBonus.SameElement ? "同属共鸣 +20%攻" : "跨属传承 +15%攻";
                    string skName = assistBonus.AssistSkill != null ? assistBonus.AssistSkill.Name : "灵印技";
                    string detailLine = $"{assistBonus.AssistDef.Name}（Lv.{assistBonus.AssistLevel} ★{assistBonus.AssistStar}）· {elTag}\n"
                        + $"属性 +{assistBonus.BonusAtk}攻 / +{assistBonus.BonusHp}血 / +{assistBonus.BonusRcv}回 · 继承[{inhMeta.ShortName}] · 二段技[{skName}]";
                    float infoW = contentInnerW - 156f;
                    float infoH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(detailLine, 30, infoW) * 1.22f);
                    float assistCardH = Mathf.Max(238f, 28f + Mathf.Max(96f, infoH) + 22f + 58f + 26f);
                    var asCard = UiKit.CreateT0Panel("AssistCard", contentRt, UiKit.T0InlayJadePath, raycast: false, targetW: contentInnerW, targetH: assistCardH);
                    UiKit.SetLayoutHeight(asCard, assistCardH);
                    var asRt = (RectTransform)asCard.transform;

                    var av = UiKit.CreateSpriteImage("AssistAv", asRt, AssetLoader.PetAvatarPath(assistBonus.AssistPetId, assistBonus.AssistStar), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)av.transform, 24f, 26f, 92f, 92f);

                    var infoT = UiKit.CreateText("Info", asRt, detailLine, 30, UiTheme.Hex(0xF6F2FF), TextAnchor.UpperLeft, false, false);
                    infoT.lineSpacing = 1.16f;
                    UiKit.AnchorTopLeft((RectTransform)infoT.transform, 130f, 26f, infoW, infoH + 10f);

                    var swapBtn = UiKit.CreateWarmGoldCtaButton("SwapAssistBtn", asRt, "更换灵印", 240f, 58f, () => ShowAssistPickerModal(pet, db), fontSize: 30);
                    UiKit.AnchorBottomLeft((RectTransform)swapBtn.transform, 130f, 26f, 240f, 58f);

                    var rmBtn = UiKit.CreateButton("RemoveAssistBtn", asRt, "卸下灵印", UiTheme.Hex(0x3B2028, 0.95f), UiTheme.Hex(0xFFD6DC), 30, () =>
                    {
                        AudioManager.PlayUiClick();
                        pd.UnequipPetAssist(pet.Id);
                        UiKit.ShowToast("已卸下灵印附灵");
                        BuildScene();
                    }, cornerRadius: 18);
                    UiKit.AnchorBottomLeft((RectTransform)rmBtn.transform, 390f, 26f, 200f, 58f);
                }
                else
                {
                    const string tipStr = "可挂载 1 只闲置灵宠：传承 15~20% 属性 + 继承第 1 枚觉醒 + 充能满后解锁二段技！";
                    float tipW = contentInnerW - 56f;
                    float tipH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(tipStr, 30, tipW) * 1.22f);
                    float emptyH = Mathf.Max(212f, 28f + tipH + 22f + 58f + 26f);
                    var emptyCard = UiKit.CreateT0Panel("AssistEmptyCard", contentRt, UiKit.T0InlayJadePath, raycast: false, targetW: contentInnerW, targetH: emptyH);
                    UiKit.SetLayoutHeight(emptyCard, emptyH);
                    var ecRt = (RectTransform)emptyCard.transform;

                    var tip = UiKit.CreateText("Tip", ecRt, tipStr, 30, UiTheme.Hex(0xE2F2EE), TextAnchor.UpperLeft, false, false);
                    tip.lineSpacing = 1.15f;
                    UiKit.AnchorTopLeft((RectTransform)tip.transform, 28f, 28f, tipW, tipH + 10f);

                    var pickBtn = UiKit.CreateWarmGoldCtaButton("PickAssistBtn", ecRt, "挂载闲置灵宠（零消耗）", 416f, 58f, () => ShowAssistPickerModal(pet, db), fontSize: 30);
                    UiKit.AnchorBottomLeft((RectTransform)pickBtn.transform, 28f, 26f, 416f, 58f);
                }

                bool imprintUnlocked = pd.IsPetImprintUnlocked(pet.Id);
                var petImprints = pd.GetPetImprints(pet.Id);
                int eqImprintCnt = pd.CountPetEquippedImprints(pet.Id);
                AddEditorialHeader(contentRt, $"化境潜觉印记（{eqImprintCnt}/{EndgameImprintService.MaxSlotsPerPet}）· 玄晶 {pd.ImprintEssence}", contentInnerW);
                if (!imprintUnlocked)
                {
                    string lockText =
                        $"Lv.{EndgameImprintService.UnlockLevel} 且 ★{EndgameImprintService.UnlockStar} 解锁 3 枚战略潜觉槽（破防 / 克制 / 7连增伤 / 队血 / 充能 / 延时）\n"
                        + "「化境玄晶」产自：17-24章精英 · 全章梦魇首领 · 魔神降临 · 通天塔60F+ · 五行试炼塔";
                    float lockTextW = contentInnerW - 56f;
                    float lockTextH = Mathf.Ceil(UiKit.EstimateWrappedTextHeight(lockText, 30, lockTextW) * 1.26f);
                    float lockH = Mathf.Max(228f, lockTextH + 60f);
                    var lockCard = UiKit.CreateT0Panel("ImprintLockCard", contentRt, UiKit.T0InlayJadePath, raycast: false, targetW: contentInnerW, targetH: lockH);
                    UiKit.SetLayoutHeight(lockCard, lockH);
                    var lrt = (RectTransform)lockCard.transform;
                    var lTxt = UiKit.CreateText("ImprintLockTxt", lrt, lockText, 30, UiTheme.Hex(0xD8ECE6), TextAnchor.UpperLeft, false, false);
                    lTxt.lineSpacing = 1.18f;
                    UiKit.AnchorTopLeft((RectTransform)lTxt.transform, 28f, 30f, lockTextW, lockH - 56f);
                }
                else
                {
                    const float impH = 182f;
                    var impCard = UiKit.CreateT0Panel("ImprintCard", contentRt, UiKit.T0InlayJadePath, raycast: false, targetW: contentInnerW, targetH: impH);
                    UiKit.SetLayoutHeight(impCard, impH);
                    var irt = (RectTransform)impCard.transform;

                    float slotGap = 14f;
                    float slotW = (contentInnerW - 44f - slotGap * 2f) / 3f;
                    for (int s = 0; s < EndgameImprintService.MaxSlotsPerPet; s++)
                    {
                        var def = EndgameImprintService.Get(petImprints[s]);
                        int capSlot = s;
                        Color sFill = def != null ? UiTheme.Hex(0x1C3238, 0.96f) : UiTheme.Hex(0x0B161E, 0.94f);
                        Color sBorder = def != null ? UiTheme.Hex(def.AccentHex, 0.92f) : UiTheme.Hex(0x527482, 0.72f);
                        var slotObj = UiKit.CreateRoundedPanel($"ImprintSlot_{s}", irt, sFill, sBorder, 16, 2f, raycast: true);
                        var slotRt = UiKit.AnchorTopLeft((RectTransform)slotObj.transform, 22f + s * (slotW + slotGap), 22f, slotW, 138f);
                        var slotBtn = slotObj.gameObject.AddComponent<Button>();
                        slotBtn.targetGraphic = slotObj;
                        slotBtn.transition = Selectable.Transition.None;
                        slotObj.gameObject.AddComponent<PressScaleFeedback>();
                        slotBtn.onClick.AddListener(() => ShowImprintPickerModal(pet, capSlot));

                        var sTitle = UiKit.CreateText("ST", slotRt, def != null ? def.Name : $"潜觉槽 {s + 1}", 30,
                            def != null ? UiTheme.Hex(def.AccentHex) : UiTheme.Hex(0xAFC8CE), TextAnchor.MiddleCenter, false, true);
                        UiKit.AnchorTop((RectTransform)sTitle.transform, 14f, slotW - 12f, 44f);
                        var sSub = UiKit.CreateText("SS", slotRt, def != null ? def.ShortTag : "点击铭刻 ›", 30,
                            def != null ? UiTheme.Hex(0xF6F0DC) : UiTheme.Hex(0x88A8B2), TextAnchor.MiddleCenter, false, false);
                        UiKit.AnchorBottom((RectTransform)sSub.transform, 16f, slotW - 12f, 44f);
                    }
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: !restoreScrollY.HasValue, restoreContentY: restoreScrollY);

            var okBtn = UiKit.CreateT0SculptedButton("CloseProfileModalBtn", brt, "关闭档案", null, isGold: false, CloseProfileModal, targetW: 360f, targetH: 88f, withSheen: false);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 46f, 360f, 88f);
        }

        /// <summary>主动技能升级与升星成长详情弹窗（点击技能卡弹出：完整展示等级技能精通阶梯 + ★1~★5 技能数值与 CD 成长曲线）。</summary>
        private void ShowSkillUpgradeModal(PetDef pet, SkillDef curSkill, int lv, int star, BalanceDatabase db)
        {
            if (_fullscreenRoot == null || pet == null || curSkill == null) return;

            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);

            void CloseSkillModal()
            {
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            }

            var mask = UiKit.CreateImage("SkillDetailMask", _fullscreenRoot, UiTheme.Hex(0x051014, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            var maskBtn = mask.gameObject.AddComponent<Button>();
            maskBtn.targetGraphic = mask;
            maskBtn.transition = Selectable.Transition.None;
            maskBtn.onClick.AddListener(CloseSkillModal);

            const float modalW = 964f;
            const float modalH = 1360f;
            var scrollBox = UiKit.CreateT0Panel("SkillUpgradeScroll", _fullscreenRoot, UiKit.T0ScrollJadePath, raycast: true, targetW: modalW, targetH: modalH);
            UiKit.AddShadow(scrollBox, new Color(0f, 0.05f, 0.06f, 0.56f), 0f, -12f);
            var brt = UiKit.AnchorCenter((RectTransform)scrollBox.transform, 0f, 0f, modalW, modalH);

            var plaque = UiKit.CreateNamePlaque("SkillModalPlaque", brt, "技能升级详情", plate: "modal", width: 560f, height: 124f, fontSize: 44);
            UiKit.AnchorTop(plaque, -44f, 560f, 124f);

            var closeB = UiKit.CreateCloseButton(brt, CloseSkillModal);
            UiKit.AnchorTopRight((RectTransform)closeB.transform, 14f, 6f, 84f, 84f);

            const float insetX = 48f;
            const float padX = 12f;
            float innerW = modalW - insetX * 2f - padX * 2f; // 844

            var (sr, _, listRt) = UiKit.CreateVerticalScrollView(
                "SkillDetailList",
                brt,
                left: insetX,
                bottom: 158f,
                right: insetX,
                top: 96f,
                spacing: 14f,
                padding: new RectOffset((int)padX, (int)padX, 6, 18));

            int curMastery = Formulas.SkillMasteryRank(lv, db);

            // 1. 当前技能总览玄翠雕花卡
            float curDescW = innerW - 144f;
            float curDescH = UiKit.EstimateWrappedTextHeight(curSkill.Desc ?? "", 30, curDescW);
            float heroH = Mathf.Max(148f, 80f + curDescH + 26f);
            var heroCard = UiKit.CreateT0Panel("SkillHeroCard", listRt, UiKit.T0InlayJadePath, raycast: false, targetW: innerW, targetH: heroH);
            UiKit.SetLayoutHeight(heroCard, heroH);
            var hrt = (RectTransform)heroCard.transform;

            var skIcon = UiKit.CreateSkillCircleIcon(hrt, AssetLoader.SkillIconPath(curSkill.Id), 84f, locked: false, UiTheme.ChampagneGold, curSkill.Name);
            UiKit.AnchorTopLeft(skIcon, 24f, 24f, 84f, 84f);

            var hName = UiKit.CreateText("Name", hrt, $"{curSkill.Name}  ·  技Lv.{curMastery}  ★{star}", 33, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hName.transform, 124f, 22f, innerW - 266f, 44f);

            var hCd = UiKit.CreatePill("CdPill", hrt, UiTheme.Hex(0x0E2B26, 0.96f), UiTheme.ChampagneGold, 1.8f);
            var hCdRt = UiKit.AnchorTopRight((RectTransform)hCd.transform, 24f, 24f, 114f, 40f);
            var hCdTxt = UiKit.CreateText("T", hCdRt, $"CD {curSkill.Cd}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)hCdTxt.transform);

            var hDesc = UiKit.CreateText("Desc", hrt, curSkill.Desc ?? "", 30, UiTheme.Hex(0xE8F6F2), TextAnchor.UpperLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)hDesc.transform, 124f, 74f, curDescW, curDescH + 8f);

            // 2. 等级技能精通阶梯（升级自动提升主动技威力）
            AddEditorialHeader(listRt, "等级技能精通（升级强化威力）", innerW);

            var milestones = db.Root.Passives?.SkillMasteryMilestones;
            var masteryRows = new List<(int rank, int reqLv, double effPct)>();
            bool hasRank1 = milestones != null && milestones.Count > 0 && milestones[0] != null && milestones[0].Rank <= 1;
            if (!hasRank1) masteryRows.Add((1, 1, 0.0));
            if (milestones != null)
            {
                for (int i = 0; i < milestones.Count; i++)
                {
                    var m = milestones[i];
                    if (m != null) masteryRows.Add((m.Rank, m.Requirement != null ? m.Requirement.Level : 1, m.EffectPct));
                }
            }

            for (int i = 0; i < masteryRows.Count; i++)
            {
                var mr = masteryRows[i];
                bool isCurrent = mr.rank == curMastery;
                bool unlocked = lv >= mr.reqLv;
                const float rowH = 82f;
                var rowBg = UiKit.CreateT0Panel(
                    $"MasteryRow_{mr.rank}",
                    listRt,
                    isCurrent ? UiKit.T0InlayJadePath : UiKit.T0TabletIvoryPath,
                    raycast: false,
                    targetW: innerW,
                    targetH: rowH);
                UiKit.SetLayoutHeight(rowBg, rowH);
                var rrt = (RectTransform)rowBg.transform;

                Color mainCol = isCurrent ? UiTheme.Hex(0xFFF9EA) : (unlocked ? UiTheme.Hex(0x223B35) : UiTheme.Hex(0x52645E));
                Color accCol = isCurrent ? UiTheme.Hex(0xFFE79A) : (unlocked ? UiTheme.Hex(0x0E754E) : UiTheme.Hex(0x6E5D46));

                string bonusStr = mr.effPct > 0.001 ? $"主动技效果 +{Math.Round(mr.effPct * 100)}%" : "初始基础效果";
                var rTitle = UiKit.CreateText("L", rrt, $"技Lv.{mr.rank}（Lv.{mr.reqLv}）", 30, mainCol, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)rTitle.transform, 28f, 18f, 260f, 46f);

                var rBonus = UiKit.CreateText("B", rrt, bonusStr, 30, accCol, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)rBonus.transform, 294f, 18f, 356f, 46f);

                string stLabel = isCurrent ? "当前生效" : (unlocked ? "已达成" : $"差 {mr.reqLv - lv} 级");
                var stPill = UiKit.CreatePill("St", rrt,
                    isCurrent ? UiTheme.Hex(0xA6721A) : (unlocked ? UiTheme.Hex(0x1E6B52) : UiTheme.Hex(0x6A6254)),
                    isCurrent ? UiTheme.Hex(0xFFE9A8) : Color.clear,
                    isCurrent ? 1.6f : 0f);
                var stRt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 24f, 21f, 148f, 40f);
                var stTxt = UiKit.CreateText("T", stRt, stLabel, 30, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)stTxt.transform, 6, 0, 6, 0);
            }

            // 3. 星级升阶技能成长预览（★1 → ★5 实时推演完整描述与 CD 缩减）
            AddEditorialHeader(listRt, "星级升阶强化（★1 → ★5 预览）", innerW);
            int maxStar = Math.Max(1, db.Root.Growth.MaxPetStar);
            int prevCd = -1;
            for (int s = 1; s <= maxStar; s++)
            {
                var sSkill = SkillEngine.SkillForPet(pet, s, lv, db);
                if (sSkill == null) continue;
                bool isCurStar = s == star;
                bool unlocked = star >= s;
                bool cdDropped = prevCd > 0 && sSkill.Cd < prevCd;
                prevCd = sSkill.Cd;

                float dW = innerW - 56f;
                float dH = UiKit.EstimateWrappedTextHeight(sSkill.Desc ?? "", 30, dW);
                float sRowH = Mathf.Max(128f, 68f + dH + 22f);
                var sCard = UiKit.CreateT0Panel(
                    $"StarSkillRow_{s}",
                    listRt,
                    isCurStar ? UiKit.T0InlayJadePath : UiKit.T0TabletIvoryPath,
                    raycast: false,
                    targetW: innerW,
                    targetH: sRowH);
                UiKit.SetLayoutHeight(sCard, sRowH);
                var srt = (RectTransform)sCard.transform;

                Color hdrCol = isCurStar ? UiTheme.Hex(0xFFE79A) : (unlocked ? UiTheme.Hex(0x2B1A0E) : UiTheme.Hex(0x5A5044));
                Color bodyCol = isCurStar ? UiTheme.Hex(0xECF8F4) : (unlocked ? UiTheme.Hex(0x243C36) : UiTheme.Hex(0x52625C));

                string cdStr = cdDropped ? $"CD {sSkill.Cd}（缩短！）" : $"CD {sSkill.Cd}";
                var sHdr = UiKit.CreateText("H", srt, $"★{s} 形态  ·  {cdStr}", 31, hdrCol, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)sHdr.transform, 28f, 18f, innerW - 220f, 42f);

                string stLbl = isCurStar ? "当前星级" : (unlocked ? "已达成" : $"升至 ★{s}");
                var stPill = UiKit.CreatePill("St", srt,
                    isCurStar ? UiTheme.Hex(0xA6721A) : (unlocked ? UiTheme.Hex(0x1E6B52) : UiTheme.Hex(0x6A6254)),
                    isCurStar ? UiTheme.Hex(0xFFE9A8) : Color.clear,
                    isCurStar ? 1.6f : 0f);
                var stRt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 24f, 18f, 148f, 40f);
                var stTxt = UiKit.CreateText("T", stRt, stLbl, 30, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)stTxt.transform, 6, 0, 6, 0);

                var sDesc = UiKit.CreateText("D", srt, sSkill.Desc ?? "", 30, bodyCol, TextAnchor.UpperLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)sDesc.transform, 28f, 66f, dW, dH + 8f);
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);

            // 底部雕花青玉关闭主钮
            var okBtn = UiKit.CreateT0SculptedButton("CloseSkillDetailBtn", brt, "知道了", null, isGold: false, CloseSkillModal, targetW: 360f, targetH: 88f, withSheen: false);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 48f, 360f, 88f);
        }

        private void ShowImprintPickerModal(PetDef hostPet, int slotIdx)
        {
            if (_fullscreenRoot == null) return;
            var pd = PlayerData.Instance;
            var curList = pd.GetPetImprints(hostPet.Id);
            string curId = slotIdx < curList.Count ? curList[slotIdx] : "";

            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);

            void CloseImprintModal()
            {
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            }

            var mask = UiKit.CreateImage("ImprintMask", _fullscreenRoot, UiTheme.Hex(0x061016, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            var maskBtn = mask.gameObject.AddComponent<Button>();
            maskBtn.targetGraphic = mask;
            maskBtn.transition = Selectable.Transition.None;
            maskBtn.onClick.AddListener(CloseImprintModal);

            var box = UiKit.CreateRoundedPanel("ImprintPickerBox", _fullscreenRoot, UiTheme.Hex(0x0C1D26, 0.98f), UiTheme.ChampagneGold, 28, 3f);
            var brt = UiKit.AnchorCenter((RectTransform)box.transform, 0f, 0f, 960f, 1320f);

            var title = UiKit.CreateText("Title", brt, $"{hostPet.Name} · 潜觉槽 {slotIdx + 1}", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)title.transform, 30f, 24f, 640f, 52f);
            var costBar = UiKit.CreateText("CostBar", brt,
                $"铭刻消耗：化境玄晶 {EndgameImprintService.CraftEssenceCost}（持有 {pd.ImprintEssence}）· 灵宠币 {EndgameImprintService.CraftCoinCost:N0}",
                30, UiTheme.Hex(0xCBE8E0), TextAnchor.MiddleLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)costBar.transform, 30f, 80f, 860f, 40f);
            var closeB = UiKit.CreateCloseButton(brt, CloseImprintModal);
            UiKit.AnchorTopRight((RectTransform)closeB.transform, 18f, 18f, 82f, 82f);

            var (sr, _, listRt) = UiKit.CreateVerticalScrollView("ImprintList", brt, 24f, 134f, 24f, 136f, spacing: 14f, padding: new RectOffset(4, 4, 4, 16));
            for (int i = 0; i < EndgameImprintService.Catalog.Length; i++)
            {
                var def = EndgameImprintService.Catalog[i];
                bool isEquipped = string.Equals(curId, def.Id, StringComparison.Ordinal);
                var row = UiKit.CreateRoundedPanel($"ImpRow_{def.Id}", listRt,
                    isEquipped ? UiTheme.Hex(0x1B322C, 0.96f) : UiTheme.Hex(0x09161E, 0.94f),
                    isEquipped ? UiTheme.Hex(def.AccentHex) : UiTheme.Hex(0x466876), 18, 2f);
                UiKit.SetLayoutHeight(row, 146f);
                var rrt = (RectTransform)row.transform;

                var t1 = UiKit.CreateText("T1", rrt, $"{def.Name}  [{def.ShortTag}]", 32, UiTheme.Hex(def.AccentHex), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)t1.transform, 22f, 14f, 620f, 44f);
                var t2 = UiKit.CreateText("T2", rrt, def.Desc, 30, UiTheme.Hex(0xD8ECE8), TextAnchor.UpperLeft, false, false);
                t2.lineSpacing = 1.12f;
                UiKit.AnchorTopLeft((RectTransform)t2.transform, 22f, 62f, 640f, 74f);

                string capId = def.Id;
                var eqBtn = UiKit.CreateWarmGoldCtaButton("EquipImpBtn", rrt, isEquipped ? "已铭刻" : "铭刻", 190f, 68f, () =>
                {
                    var (ok, reason) = pd.EquipPetImprint(hostPet.Id, slotIdx, capId);
                    if (!ok)
                    {
                        AudioManager.PlayErrorDenied();
                        string msg = reason == "no_essence"
                            ? $"化境玄晶不足（需 {EndgameImprintService.CraftEssenceCost}，可刷魔神/五行塔/高章精英）"
                            : (reason == "no_coins" ? $"灵宠币不足（需 {EndgameImprintService.CraftCoinCost:N0}）" : "当前槽位已铭刻该印记");
                        UiKit.ShowToast(msg);
                        return;
                    }
                    AudioManager.PlayUiClick();
                    UiKit.ShowToast($"成功铭刻【{def.Name}】！");
                    CloseImprintModal();
                    BuildScene();
                }, fontSize: 30);
                UiKit.AnchorTopRight((RectTransform)eqBtn.transform, 20f, 39f, 190f, 68f);
            }
            UiKit.FinalizeScrollLayout(sr);

            if (!string.IsNullOrEmpty(curId))
            {
                var clrBtn = UiKit.CreateButton("ClearImpBtn", brt, "卸下当前潜觉印记", UiTheme.Hex(0x3B2028, 0.96f), UiTheme.Hex(0xFFD6DC), 30, () =>
                {
                    AudioManager.PlayUiClick();
                    pd.ClearPetImprint(hostPet.Id, slotIdx);
                    UiKit.ShowToast("已卸下该槽位潜觉印记");
                    CloseImprintModal();
                    BuildScene();
                }, cornerRadius: 20);
                UiKit.AnchorBottom((RectTransform)clrBtn.transform, 28f, 440f, 76f);
            }
            else
            {
                var tipB = UiKit.CreateText("ImpFooter", brt, "点击任意印记即可为本槽位铭刻（重铸将覆盖旧印记）", 30, UiTheme.Hex(0x9BC4BE), TextAnchor.MiddleCenter, false, false);
                UiKit.AnchorBottom((RectTransform)tipB.transform, 36f, 880f, 48f);
            }
        }

        private void ShowAssistPickerModal(PetDef hostPet, BalanceDatabase db)
        {
            if (_fullscreenRoot == null) return;
            var pd = PlayerData.Instance;
            var eligible = pd.ListEligibleAssistPetIds(hostPet.Id, db);

            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);

            var mask = UiKit.CreateImage("AssistMask", _fullscreenRoot, UiTheme.Hex(0x061016, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<Button>().onClick.AddListener(() =>
            {
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            });

            var box = UiKit.CreateRoundedPanel("AssistPickerBox", _fullscreenRoot, UiTheme.Hex(0x0C1D26, 0.98f), UiTheme.ChampagneGold, 28, 3f);
            var brt = UiKit.AnchorCenter((RectTransform)box.transform, 0f, 0f, 940f, 1260f);

            var hdr = UiKit.CreateText("Hdr", brt, $"为【{hostPet.Name}】选择灵印附灵", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, true, true);
            UiKit.AnchorTop((RectTransform)hdr.transform, 26f, 860f, 52f);

            var sub = UiKit.CreateText("Sub", brt, "同属性附灵享 +20% 攻击传承 · 自动继承附灵宠第 1 觉醒与二段技", 30, UiTheme.Hex(0xB8DCD6), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTop((RectTransform)sub.transform, 82f, 880f, 44f);

            var (sr, _, listRt) = UiKit.CreateVerticalScrollView("AssistList", brt, 24f, 112f, 24f, 138f, spacing: 14f, padding: new RectOffset(4, 4, 4, 16));
            if (eligible.Count == 0)
            {
                var noneTxt = UiKit.CreateText("None", listRt, "暂无闲置灵宠可附灵（出战主力不可作为灵印），去召唤或通关获取更多灵宠吧！", 32, UiTheme.Hex(0xDCECE8), TextAnchor.MiddleCenter, false, false);
                UiKit.SetLayoutHeight(noneTxt, 140f);
            }
            else
            {
                string curAid = pd.GetPetAssist(hostPet.Id);
                for (int i = 0; i < eligible.Count; i++)
                {
                    string aid = eligible[i];
                    var aDef = db.GetPet(aid);
                    if (aDef == null) continue;
                    var bonus = PetAwakeningEngine.ComputeAssistBonus(hostPet, aDef, pd.PetLevel(aid), pd.PetStar(aid), db);
                    if (bonus == null) continue;
                    var inh = PetAwakeningEngine.GetMeta(bonus.InheritedAwakening);
                    bool selected = string.Equals(curAid, aid, StringComparison.Ordinal);

                    var row = UiKit.CreateRoundedPanel($"AssistRow_{aid}", listRt,
                        selected ? UiTheme.Hex(0x201838, 0.96f) : UiTheme.Hex(0x09161E, 0.94f),
                        selected ? UiTheme.Hex(0xE89EFF) : (bonus.SameElement ? UiTheme.ChampagneGold : UiTheme.Hex(0x466876)),
                        18, 2f);
                    UiKit.SetLayoutHeight(row, 132f);
                    var rrt = (RectTransform)row.transform;

                    var av = UiKit.CreateSpriteImage("Av", rrt, AssetLoader.PetAvatarPath(aid, bonus.AssistStar), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)av.transform, 14f, 20f, 92f, 92f);

                    string sameStr = bonus.SameElement ? "同属+20%" : "跨属+15%";
                    string line1 = $"{aDef.Name}  Lv.{bonus.AssistLevel} ★{bonus.AssistStar}  [{sameStr}]";
                    string line2 = $"+{bonus.BonusAtk}攻 +{bonus.BonusHp}血 · 觉醒[{inh.ShortName}] · 二段[{bonus.AssistSkill?.Name ?? "灵技"}]";
                    var t1 = UiKit.CreateText("T1", rrt, line1, 31, UiTheme.Hex(0xFFF6E0), TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)t1.transform, 120f, 18f, 540f, 44f);
                    var t2 = UiKit.CreateText("T2", rrt, line2, 30, UiTheme.Hex(0xB8E2DC), TextAnchor.MiddleLeft, false, false);
                    UiKit.AnchorTopLeft((RectTransform)t2.transform, 120f, 66f, 540f, 48f);

                    string capAid = aid;
                    var eqBtn = UiKit.CreateWarmGoldCtaButton("EqBtn", rrt, selected ? "已挂载" : "挂载", 174f, 62f, () =>
                    {
                        AudioManager.PlayUiClick();
                        pd.EquipPetAssist(hostPet.Id, capAid);
                        UiKit.ClearChildren(_fullscreenRoot);
                        _fullscreenRoot.gameObject.SetActive(false);
                        UiKit.ShowToast($"已挂载灵印 · {aDef.Name}");
                        BuildScene();
                    }, fontSize: 30);
                    UiKit.AnchorTopRight((RectTransform)eqBtn.transform, 16f, 35f, 174f, 62f);
                }
            }
            UiKit.FinalizeScrollLayout(sr, snapToTop: true);

            var closeBtn = UiKit.CreateButton("ClosePicker", brt, "关闭", UiTheme.Hex(0x203A44), UiTheme.Hex(0xECF8F4), 34, () =>
            {
                AudioManager.PlayUiClick();
                UiKit.ClearChildren(_fullscreenRoot);
                _fullscreenRoot.gameObject.SetActive(false);
            }, cornerRadius: 22);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 24f, 340f, 70f);
        }

        private static void AddEditorialHeader(RectTransform parent, string label, float rowW = 892f)
        {
            var row = UiKit.CreateRect($"Hdr_{label}", parent);
            UiKit.SetLayoutHeight(row, 44f);

            var dia = UiKit.CreateImage("Dia", row, UiTheme.Hex(0xB6832C));
            dia.sprite = UiKit.WhiteSprite;
            var drt = UiKit.AnchorTopLeft((RectTransform)dia.transform, 4f, 15f, 14f, 14f);
            drt.localEulerAngles = new Vector3(0f, 0f, 45f);

            float estW = 0f;
            for (int i = 0; i < label.Length; i++) estW += label[i] <= 0x7F ? 19f : 33f;
            float titleW = Mathf.Clamp(estW + 18f, 148f, rowW - 34f);

            var t = UiKit.CreateText("T", row, label, 32, UiTheme.Hex(0x163D36), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 28f, 2f, titleW, 40f);

            float lineX = 28f + titleW + 10f;
            float lineW = rowW - lineX - 4f;
            if (lineW >= 48f)
            {
                var line = UiKit.CreateImage("Line", row, UiTheme.Hex(0xB6832C, 0.44f));
                line.sprite = UiKit.WhiteSprite;
                UiKit.AnchorTopLeft((RectTransform)line.transform, lineX, 21f, lineW, 2.5f);
            }
        }

        private static RectTransform CreateSkillTag(Transform parent, string label, Color bg, Color textColor)
        {
            float w = Mathf.Max(84f, label.Length * 22f + 28f);
            const float h = 42f;
            var pill = UiKit.CreatePill($"Tag_{label}", parent, bg, Color.clear, 0f);
            var rt = (RectTransform)pill.transform;
            rt.sizeDelta = new Vector2(w, h);
            var t = UiKit.CreateText("T", rt, label, 30, textColor, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)t.transform);
            return rt;
        }

        private void BuildScrollCtaRow(RectTransform scrollRt, PetDef pet, int lv, int star, int maxLv, float innerW, float btnH, float botY, PlayerData pd)
        {
            const float gap = 20f;
            float btnW = Mathf.Floor((innerW - gap) * 0.5f); // 442

            var starCost = pd.StarUpCost(pet.Id);
            int ownShards = pd.PetShards(pet.Id);
            bool canStar = pd.CanStarUp(pet.Id, allowUniversal: true);
            string starSub;
            if (!starCost.HasValue)
            {
                starSub = "已满星";
            }
            else
            {
                int shortfall = Math.Max(0, starCost.Value - ownShards);
                int rate = pd.UniversalExchangeRate(pet.Id);
                starSub = shortfall > 0 && pd.UniversalShards > 0
                    ? $"碎片 {ownShards}/{starCost.Value} · 通用补 {shortfall * rate}"
                    : $"碎片 {ownShards}/{starCost.Value}";
            }

            var starBtn = UiKit.CreateT0SculptedButton(
                "StarUpBtn",
                scrollRt,
                starCost.HasValue ? "升星" : "已满星",
                starSub,
                isGold: true,
                () =>
                {
                    pd.FlushDeferredSave();
                    if (!starCost.HasValue) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("已满星"); return; }
                    if (!pd.StarUp(pet.Id, allowUniversal: true))
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast("碎片不足");
                        return;
                    }
                    AudioManager.PlayPetStarUp();
                    AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.GachaReveal);
                    PlatformService.VibrateShort("medium");
                    UiKit.ShowToast($"{pet.Name} 升至 ★{pd.PetStar(pet.Id)}！");
                    BuildScene();
                    if (_fxOverlayRt != null) SceneFx.SpawnElementalBurst(_fxOverlayRt, new Vector2(0f, 340f), pet.Element, 18);
                },
                targetW: btnW,
                targetH: btnH,
                withSheen: canStar);
            starBtn.interactable = canStar;
            if (!canStar && starBtn.targetGraphic is Image sImg) sImg.color = new Color(0.76f, 0.74f, 0.70f, 0.74f);
            var starBtnRt = UiKit.AnchorBottom((RectTransform)starBtn.transform, botY, btnW, btnH, -(btnW * 0.5f + gap * 0.5f));
            _starBtnGo = starBtn.gameObject;
            if (canStar)
            {
                var readyPill = UiKit.CreateT0Panel("CanStarBadge", starBtnRt, UiKit.T0MiniBtnGoldPath, raycast: false, tint: UiTheme.Hex(0xF05E4E), targetW: 138f, targetH: 46f);
                var rprt = UiKit.AnchorTopRight((RectTransform)readyPill.transform, 10f, -12f, 138f, 46f);
                var rpt = UiKit.CreateText("T", rprt, "可升星", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)rpt.transform);
                UiKit.AddOutline(rpt, UiTheme.Hex(0x521008, 0.96f), 1.8f);
            }

            var lvCost = pd.LevelUpCost(pet.Id);
            bool canLv = pd.CanLevelUp(pet.Id);
            string lvSub = lvCost.HasValue ? $"经验 {pd.Exp}/{lvCost.Value}" : "已满级";
            // 升级按钮接管为 PressScaleHoldUpgrade（按下即升、长按加速连升、原位零销毁刷新、防抖存盘！）
            var lvBtn = UiKit.CreateT0SculptedButton(
                "LevelUpBtn",
                scrollRt,
                lvCost.HasValue ? "升级" : "已满级",
                lvSub,
                isGold: false,
                null,
                targetW: btnW,
                targetH: btnH,
                withSheen: canLv);
            lvBtn.interactable = canLv;
            UiKit.AnchorBottom((RectTransform)lvBtn.transform, botY, btnW, btnH, btnW * 0.5f + gap * 0.5f);
            var oldPress = lvBtn.GetComponent<PressScaleFeedback>();
            if (oldPress != null) Destroy(oldPress);
            _lvBtnImg = lvBtn.targetGraphic as Image;
            if (_lvBtnImg != null && !canLv) _lvBtnImg.color = new Color(0.76f, 0.78f, 0.78f, 0.72f);
            var titleTf = lvBtn.transform.Find("Label");
            if (titleTf != null) _lvBtnTitle = titleTf.GetComponent<Text>();
            var subTf = lvBtn.transform.Find("SubLabel");
            if (subTf != null) _lvBtnSub = subTf.GetComponent<Text>();
            var hold = lvBtn.gameObject.AddComponent<PressScaleHoldUpgrade>();
            hold.OnUpgradeStep = isHoldTick => TryPerformLevelUp(isHoldTick);
            hold.OnHoldEnded = () => { _saveDebounceTimer = Mathf.Min(_saveDebounceTimer > 0f ? _saveDebounceTimer : 0.25f, 0.25f); };

            // 1-2 首通后极速养成引导：翠袖玉手直指「升级」按钮；连升后在左下原位替换出暖金「挑战 1-3 ›」，零遮挡名牌且大拇指 0 移动！
            _upgradeGuideHandGo = null;
            _quickBattleCtaGo = null;
            if (!string.IsNullOrEmpty(_quickBattleStageId))
            {
                if (canLv && !_upgradedInQuickFlow)
                {
                    var lvRt = (RectTransform)lvBtn.transform;
                    var handRt = GuideOverlays.CreateSculptedPointerHand(lvRt, new Vector2(148f, -14f), size: 102f, anchorBottom: false, animateTap: true);
                    _upgradeGuideHandGo = handRt != null ? handRt.gameObject : null;
                }

                string qbLabel = string.IsNullOrEmpty(_quickBattleLabel) ? "挑战下一关 ›" : $"挑战 {_quickBattleLabel} ›";
                var qbBtn = UiKit.CreateT0SculptedButton(
                    "QuickNextBattleCta",
                    scrollRt,
                    qbLabel,
                    "战力暴涨 · 去开战",
                    isGold: true,
                    () =>
                    {
                        PlayerData.Instance.FlushDeferredSave();
                        AudioManager.PlayUiClick(0.9f);
                        string targetStage = _quickBattleStageId;
                        _quickBattleStageId = null;
                        _router?.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = targetStage });
                    },
                    targetW: btnW,
                    targetH: btnH,
                    withSheen: true);
                var qbRt = UiKit.AnchorBottom((RectTransform)qbBtn.transform, botY, btnW, btnH, -(btnW * 0.5f + gap * 0.5f));
                GuideOverlays.CreateSculptedPointerHand(qbRt, new Vector2(148f, -14f), size: 102f, anchorBottom: false, animateTap: true);
                _quickBattleCtaGo = qbBtn.gameObject;
                _quickBattleCtaGo.SetActive(_upgradedInQuickFlow);
                if (_upgradedInQuickFlow && _starBtnGo != null) _starBtnGo.SetActive(false);
            }
        }

        private bool TryPerformLevelUp(bool isHoldTick)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(_petId);
            if (pet == null) return false;

            var lvCost = pd.LevelUpCost(pet.Id);
            if (!lvCost.HasValue)
            {
                if (!isHoldTick) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("已满级"); }
                return false;
            }
            if (pd.Exp < lvCost.Value)
            {
                if (!isHoldTick) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("经验不足"); }
                return false;
            }

            int prevLv = pd.PetLevel(pet.Id);
            int star = pd.PetStar(pet.Id);
            int prevHp = Formulas.PetHp(pet, prevLv, star, db);
            int prevAtk = Formulas.PetAtk(pet, prevLv, star, db);
            int prevRcv = Formulas.PetRcv(pet, prevLv, star, db);

            if (!pd.LevelUp(pet.Id, deferSave: true))
            {
                if (!isHoldTick) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("经验不足"); }
                return false;
            }
            pd.ReportQuest("petLevelUp", 1, 0, deferSave: true);
            _saveDebounceTimer = 0.35f;

            int newLv = pd.PetLevel(pet.Id);
            AudioManager.PlayPetLevelUp(_upgradeStreak);
            _upgradeStreak = Mathf.Min(7, _upgradeStreak + 1);
            _streakResetTimer = 0.78f;

            // 长按连升每 2 级触发一次轻震动，避免高频跨桥阻塞微信真机主线程
            if (!isHoldTick || (++_holdHapticCounter & 1) == 0)
            {
                PlatformService.VibrateShort("light");
            }

            int newHp = Formulas.PetHp(pet, newLv, star, db);
            int newAtk = Formulas.PetAtk(pet, newLv, star, db);
            int newRcv = Formulas.PetRcv(pet, newLv, star, db);

            // 视觉爽感：立绘轻盈弹跳 + 灵台金光脉动 + 爆星 + 属性增量飘字（绝不被销毁！）
            _showcaseBob?.TriggerLevelUpHop();
            _auraFlashT = 1f;
            _statPulseT = 1f;
            if (_fxOverlayRt != null)
            {
                SceneFx.SpawnElementalBurst(_fxOverlayRt, new Vector2(0f, 340f), pet.Element, isHoldTick ? 7 : 12);
                SpawnUpgradeStatPop(newHp - prevHp, newAtk - prevAtk, newRcv - prevRcv, newLv);
            }

            if (!pd.IsTutorialDone("firstPetUpgrade"))
            {
                pd.MarkTutorialDone("firstPetUpgrade");
                Backend.AnalyticsService.Instance.TrackTutorialStep("first_pet_upgraded", new Dictionary<string, object>
                {
                    ["pet_id"] = pet.Id,
                    ["new_level"] = newLv,
                });
            }

            if (!string.IsNullOrEmpty(_quickBattleStageId))
            {
                bool readyToContinue = newLv >= 4 || !pd.CanLevelUp(pet.Id);
                if (!_upgradedInQuickFlow && readyToContinue)
                {
                    _upgradedInQuickFlow = true;
                    if (_upgradeGuideHandGo != null) _upgradeGuideHandGo.SetActive(false);
                    if (_starBtnGo != null) _starBtnGo.SetActive(false);
                    if (_quickBattleCtaGo != null) _quickBattleCtaGo.SetActive(true);
                    if (_quickUpgradeBannerRt != null && _quickUpgradeBannerLbl != null)
                    {
                        GuideOverlays.UpdateCompactTaskBannerText(
                            _quickUpgradeBannerRt, _quickUpgradeBannerLbl,
                            $"战力大涨！点左下<color=#A82814>「挑战 {_quickBattleLabel ?? "下一关"}」</color>", maxWidth: 660f);
                    }
                }
                else if (_upgradedInQuickFlow && _quickBattleCtaGo != null && !_quickBattleCtaGo.activeSelf)
                {
                    if (_starBtnGo != null) _starBtnGo.SetActive(false);
                    _quickBattleCtaGo.SetActive(true);
                }
            }

            // 原位零销毁刷新所有数值/进度条/按钮态（< 0.3ms，彻底根治卡顿！）
            RefreshAfterLevelUpInPlace(pet, newLv, star, newHp, newAtk, newRcv, db, pd);

            // 仅在真正跨越主动技精通或解锁新被动里程碑时，增量提示并重排技能档案卡
            int newMastery = Formulas.SkillMasteryRank(newLv, db);
            int newPassiveCnt = CountUnlockedPassives(pet, newLv, star, db);
            if (newMastery > _lastMasteryRank || newPassiveCnt > _lastUnlockedPassiveCount)
            {
                string milestoneMsg = newPassiveCnt > _lastUnlockedPassiveCount
                    ? $"{pet.Name} Lv.{newLv} · 解锁新被动绝技！"
                    : $"{pet.Name} Lv.{newLv} · 主动技晋升 技Lv.{newMastery}！";
                _lastMasteryRank = newMastery;
                _lastUnlockedPassiveCount = newPassiveCnt;
                pd.FlushDeferredSave();
                UiKit.ShowToast(milestoneMsg);
                BuildScene();
                return false; // 里程碑弹窗停止长按连升，让玩家欣赏解锁结果
            }
            return true;
        }

        private void RefreshAfterLevelUpInPlace(PetDef pet, int lv, int star, int hp, int atk, int rcv, BalanceDatabase db, PlayerData pd)
        {
            int maxLv = db.GetStarProfile(star).MaxLevel;
            int power = Formulas.PetPowerRating(atk, hp, rcv);
            if (_lvTxt != null) _lvTxt.text = $"Lv.{lv}/{maxLv} · {_roleDisplayName} · 战力 {power}";
            if (_powTxt != null) _powTxt.text = $"战力 {power}";

            var lvCost = pd.LevelUpCost(pet.Id);

            bool hasNextLv = lv < maxLv;
            int[] vals = { hp, atk, rcv };
            int[] deltas =
            {
                hasNextLv ? Formulas.PetHp(pet, lv + 1, star, db) - hp : 0,
                hasNextLv ? Formulas.PetAtk(pet, lv + 1, star, db) - atk : 0,
                hasNextLv ? Formulas.PetRcv(pet, lv + 1, star, db) - rcv : 0,
            };
            int maxStar = db.Root.Growth.MaxPetStar;
            int maxStarLv = db.GetStarProfile(maxStar).MaxLevel;
            float[] ratios =
            {
                Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)hp / Mathf.Max(1, Formulas.PetHp(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f),
                Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)atk / Mathf.Max(1, Formulas.PetAtk(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f),
                Mathf.Clamp(Mathf.Pow(Mathf.Clamp01((float)rcv / Mathf.Max(1, Formulas.PetRcv(pet, maxStarLv, maxStar, db))), 0.55f), 0.18f, 1f),
            };

            const float fillH = 18f;
            for (int i = 0; i < 3; i++)
            {
                if (_statValTxts[i] != null) _statValTxts[i].text = vals[i].ToString();
                if (_statDeltaTxts[i] != null)
                {
                    bool showDelta = deltas[i] > 0;
                    _statDeltaTxts[i].gameObject.SetActive(showDelta);
                    if (showDelta) _statDeltaTxts[i].text = $"+{deltas[i]}";
                }
                if (_statFillRts[i] != null)
                {
                    _statFillRts[i].sizeDelta = new Vector2(Mathf.Max(26f, (_statBarW - 6f) * ratios[i]), fillH);
                }
            }

            // 原位刷新升级按钮文案与可用态外观
            bool canLv = pd.CanLevelUp(pet.Id);
            if (_lvBtnImg != null)
            {
                _lvBtnImg.color = canLv ? Color.white : new Color(0.76f, 0.78f, 0.78f, 0.72f);
            }
            if (_lvBtnTitle != null)
            {
                _lvBtnTitle.text = lvCost.HasValue ? "升级" : "已满级";
                _lvBtnTitle.color = canLv ? UiTheme.Hex(0xFFFDF2) : UiTheme.Hex(0xD8E2E0);
            }
            if (_lvBtnSub != null)
            {
                _lvBtnSub.text = lvCost.HasValue ? $"经验 {pd.Exp}/{lvCost.Value}" : "已满级";
                _lvBtnSub.color = canLv ? UiTheme.Hex(0xD8FFF0) : UiTheme.Hex(0xB8CAC8);
            }
        }

        private void SpawnUpgradeStatPop(int dHp, int dAtk, int dRcv, int newLv)
        {
            if (_fxOverlayRt == null) return;
            // 控制同时在屏飘字数 <= 6，高速连升也不拥挤不掉帧
            while (_upgradePops.Count >= 6)
            {
                if (_upgradePops[0].Rt != null) Destroy(_upgradePops[0].Rt.gameObject);
                _upgradePops.RemoveAt(0);
            }
            string summary = $"Lv.{newLv}  生命+{dHp}  攻击+{dAtk}  回复+{dRcv}";
            var txt = UiKit.CreateText("UpPop", _fxOverlayRt, summary, 30, UiTheme.Hex(0xA4FFE0), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AddOutline(txt, UiTheme.Hex(0x092420, 0.96f), 2.2f);
            float jitterX = ((_upgradeStreak % 3) - 1) * 18f;
            var rt = UiKit.AnchorCenter((RectTransform)txt.transform, jitterX, 245f, 760f, 44f);
            _upgradePops.Add(new UpgradePopItem
            {
                Rt = rt,
                Txt = txt,
                StartPos = rt.anchoredPosition,
                T = 0f,
                Dur = 0.72f,
                BaseCol = UiTheme.Hex(0xA4FFE0),
            });
        }

        private static int CountUnlockedPassives(PetDef pet, int lv, int star, BalanceDatabase db)
        {
            var list = BuildPassiveDisplayList(pet, lv, star, db);
            int c = 0;
            for (int i = 0; i < list.Count; i++) if (list[i].unlocked) c++;
            return c;
        }

        // ═══════════ 切宠 / 编队 / 全屏外观鉴赏 ═══════════

        private void SwitchPetByDelta(int delta)
        {
            PlayerData.Instance.FlushDeferredSave();
            var owned = PlayerData.Instance.OwnedPetIds;
            if (owned.Count <= 1) return;
            int idx = owned.IndexOf(_petId);
            if (idx < 0) idx = 0;
            _petId = owned[(idx + delta + owned.Count) % owned.Count];
            AudioManager.PlayUiTab();
            BuildScene(preserveScroll: false);
            var switchedPet = BalanceDatabase.Instance.GetPet(_petId);
            if (switchedPet != null) AudioManager.PlayPetVoice(switchedPet.Id, switchedPet.Name, switchedPet.Element, PetVoiceContext.DetailInspect);
        }

        private void OnToggleTeam(string petId, bool inTeam)
        {
            PlayerData.Instance.FlushDeferredSave();
            var pd = PlayerData.Instance;
            if (inTeam)
            {
                if (!pd.RemoveFromTeam(petId))
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("至少保留 1 只灵宠");
                    return;
                }
                AudioManager.PlayUiBack(0.76f);
            }
            else
            {
                if (!pd.AddToTeam(petId))
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast($"队伍已满 {BalanceDatabase.Instance.Root.Defaults.TeamSize} 只");
                    return;
                }
                AudioManager.PlayTeamEquip();
            }
            BuildScene();
        }

        private void ShowBaseFullscreen(PetDef pet, int star)
        {
            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);
            float topSafe = PortraitViewport.TopSafeInsetDesign;

            var dim = UiKit.CreateButton("Dim", _fullscreenRoot, "", UiTheme.Hex(0x07131A, 0.94f), Color.white, 30, CloseFullscreen);
            UiKit.Stretch((RectTransform)dim.transform);

            float top = topSafe + 42f;
            var title = UiKit.CreateText("Title", _fullscreenRoot, pet.Name, 56, UiTheme.Hex(0xFFF8E6), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, top, 820f, 70f);
            var sub = UiKit.CreateText("Sub", _fullscreenRoot, "原貌高清鉴赏", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, top + 76f, 820f, 38f);

            var closeBtn = UiKit.CreateCloseButton(_fullscreenRoot, CloseFullscreen);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 28f, top + 6f, 88f, 88f);
            foreach (var img in closeBtn.GetComponentsInChildren<Image>())
            {
                if (img.gameObject != closeBtn.gameObject) img.color = UiTheme.Hex(0xFFF8E6);
            }

            float stageTop = top + 132f;
            float stageH = Mathf.Clamp(PortraitViewport.DesignH - stageTop - 250f, 680f, 1260f);
            var aura = UiKit.CreateImage("FullAura", _fullscreenRoot, new Color(UiTheme.ElementColor(pet.Element).r, UiTheme.ElementColor(pet.Element).g, UiTheme.ElementColor(pet.Element).b, 0.30f));
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)aura.transform, stageTop + 40f, 860f, stageH * 0.82f);

            var fullFxStage = UiKit.CreateRect("FullElementStage", _fullscreenRoot);
            UiKit.AnchorTop(fullFxStage, stageTop + 20f, 920f, stageH * 0.88f);
            PetElementShowcaseFx.Attach(fullFxStage, pet.Element, backdropSize: 700f, backdropOffset: Vector2.zero, moteSpreadX: 340f, moteSpreadY: stageH * 0.36f, moteCount: 12);

            Image art;
            if (_showcaseArtImg != null && _showcaseArtImg.sprite != null)
            {
                // 直接复用详情主舞台已解码的高清 Sprite，点立绘看大图 0.1ms 零闪烁直出！
                art = UiKit.CreateImage("Art", _fullscreenRoot, Color.white);
                art.sprite = _showcaseArtImg.sprite;
                art.preserveAspect = true;
            }
            else
            {
                art = UiKit.CreateSpriteImage("Art", _fullscreenRoot, AssetLoader.PetShowcasePath(pet.Id, star, null), preserveAspect: true);
            }
            UiKit.AnchorTop((RectTransform)art.transform, stageTop + 20f, 840f, stageH * 0.88f);

            var share = UiKit.CreateActionButton("Share", _fullscreenRoot, "分享给好友", null, 420f, 96f, "gold", () =>
            {
                Backend.AnalyticsService.Instance.TrackPetShare(pet.Id, "base");
                PlatformService.ShareAppMessage($"我的灵宠 · {pet.Name}", null, $"from=share&source=pet_{pet.Id}");
                UiKit.ShowToast("已发起分享");
            }, fontSize: 34);
            UiKit.AnchorBottom((RectTransform)share.transform, 108f, 420f, 96f);

            var note = UiKit.CreateText("Note", _fullscreenRoot, "轻触暗区关闭", 30, UiTheme.Hex(0xA6C6C2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)note.transform, 40f, 820f, 40f);
        }

        private void ShowSkinFullscreen(PetSkinDef sk, PetDef pet)
        {
            UiKit.ClearChildren(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(true);
            var pd = PlayerData.Instance;
            int adCost = Math.Max(1, BalanceDatabase.Instance.Root.Defaults.SkinAdCost);
            bool owned = pd.IsSkinOwned(sk.Id);
            int adDone = pd.SkinAdWatchedCount(sk.Id);
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            Backend.AnalyticsService.Instance.TrackSkinPreview(sk.Id, sk.PetId, owned, "pet_detail");

            var dim = UiKit.CreateButton("Dim", _fullscreenRoot, "", UiTheme.Hex(0x0B0F2A, 0.94f), Color.white, 30, CloseFullscreen);
            UiKit.Stretch((RectTransform)dim.transform);

            float top = topSafe + 42f;
            var title = UiKit.CreateText("Title", _fullscreenRoot, sk.Name, 56, UiTheme.Hex(0xFFF8E6), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, top, 820f, 70f);
            UiKit.AddOutline(title, UiTheme.Hex(0x2F3768), 3f);

            var sub = UiKit.CreateText("Sub", _fullscreenRoot, $"{pet.Name} · 限定外观", 30, UiTheme.Hex(0xBCD0FF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, top + 76f, 820f, 38f);

            var closeBtn = UiKit.CreateCloseButton(_fullscreenRoot, CloseFullscreen);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 28f, top + 6f, 88f, 88f);
            foreach (var img in closeBtn.GetComponentsInChildren<Image>())
            {
                if (img.gameObject != closeBtn.gameObject) img.color = UiTheme.Hex(0xFFF8E6);
            }

            float stageTop = top + 132f;
            float stageH = Mathf.Clamp(PortraitViewport.DesignH - stageTop - 274f, 680f, 1260f);
            var (stageRoot, artRoot) = UiKit.CreateMoonStage(_fullscreenRoot, 892f, stageH, radius: 40, rich: true);
            UiKit.AnchorTop(stageRoot, stageTop, 892f, stageH);

            PetElementShowcaseFx.Attach(artRoot, pet.Element, backdropSize: 660f, backdropOffset: new Vector2(0f, -12f), moteSpreadX: 330f, moteSpreadY: stageH * 0.34f, moteCount: 12);

            var art = UiKit.CreateSpriteImage("Art", artRoot, AssetLoader.PetShowcasePath(sk.PetId, 1, sk.Id), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)art.transform, 0f, -12f, 800f, stageH * 0.88f);

            if (owned)
            {
                var share = UiKit.CreateActionButton("Share", _fullscreenRoot, "分享给好友", null, 420f, 96f, "gold", () =>
                {
                    Backend.AnalyticsService.Instance.TrackPetShare(pet.Id, $"skin_{sk.Id}");
                    PlatformService.ShareAppMessage($"我的{pet.Name}穿上了「{sk.Name}」", null, $"from=share&source=skin_{sk.Id}");
                    UiKit.ShowToast("已发起分享");
                }, fontSize: 34);
                UiKit.AnchorBottom((RectTransform)share.transform, 112f, 420f, 96f);
            }
            else
            {
                var lyBtn = UiKit.CreateActionButton("PayLy", _fullscreenRoot, $"灵玉 {sk.PriceLingyu}", null, 340f, 98f, "gold", () =>
                {
                    string r = pd.BuySkinWithLingyu(sk.Id);
                    if (r != "ok")
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast(r == "poor" ? $"灵玉不足，还差 {Math.Max(0, sk.PriceLingyu - pd.Lingyu)}" : "现在不能兑换");
                        return;
                    }
                    Backend.AnalyticsService.Instance.TrackSkinBuy(sk.Id, sk.PriceLingyu, "lingyu", sk.PetId);
                    AudioManager.PlaySfx("shop_purchase", 0.85f);
                    UiKit.ShowToast($"获得外观 · {sk.Name}，已穿上");
                    CloseFullscreen();
                    BuildScene();
                }, fontSize: 34);
                UiKit.AnchorBottom((RectTransform)lyBtn.transform, 112f, 340f, 98f, -186f);

                var adBtn = UiKit.CreateActionButton("PayAd", _fullscreenRoot, $"▶ 广告 {adDone}/{adCost}", null, 340f, 98f, "success", async () =>
                {
                    if (_skinAdBusy) return;
                    _skinAdBusy = true;
                    try
                    {
                        var extra = new Dictionary<string, object> { ["skin_id"] = sk.Id, ["pet_id"] = sk.PetId };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("skin_unlock", extra);
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { UiKit.ShowToast("广告未看完"); return; }
                        string r = pd.NoteSkinAdWatch(sk.Id);
                        if (r == "progress")
                        {
                            int done = pd.SkinAdWatchedCount(sk.Id);
                            UiKit.ShowToast($"已看 {done}/{adCost}，再看 {adCost - done} 次就获得");
                            ShowSkinFullscreen(sk, pet);
                        }
                        else if (r == "owned")
                        {
                            Backend.AnalyticsService.Instance.TrackSkinBuy(sk.Id, 0, "ad", sk.PetId);
                            AudioManager.PlaySfx("shop_purchase", 0.85f);
                            UiKit.ShowToast($"获得外观 · {sk.Name}，已穿上");
                            CloseFullscreen();
                            BuildScene();
                        }
                    }
                    finally
                    {
                        _skinAdBusy = false;
                    }
                }, fontSize: 34);
                UiKit.AnchorBottom((RectTransform)adBtn.transform, 112f, 340f, 98f, 186f);
            }

            string noteStr = owned ? "发给好友看看" : $"{sk.PriceLingyu} 灵玉，或看 {adCost} 次广告";
            var note = UiKit.CreateText("Note", _fullscreenRoot, noteStr, 30, UiTheme.Hex(0xBCD0FF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)note.transform, 40f, 880f, 44f);
        }

        private void CloseFullscreen()
        {
            if (_fullscreenRoot != null) _fullscreenRoot.gameObject.SetActive(false);
        }

        // ═══════════ 能力解析辅助 ═══════════

        private static string ResolveNextMasteryHint(int lv, BalanceDatabase db)
        {
            var list = db.Root.Passives?.SkillMasteryMilestones;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                int reqLv = m?.Requirement != null ? m.Requirement.Level : 0;
                if (reqLv > 0 && lv < reqLv)
                {
                    return $"Lv.{reqLv} 解锁 技Lv.{m.Rank}（效果 +{Math.Round(m.EffectPct * 100)}%）";
                }
            }
            return null;
        }

        private static List<(string name, string desc, bool unlocked, string unlockHint, int reqLevel)> BuildPassiveDisplayList(
            PetDef pet, int lv, int star, BalanceDatabase db)
        {
            var list = new List<(string, string, bool, string, int)>();
            var passives = db.Root.Passives;
            if (passives == null) return list;

            double pPow = db.GetRarityPassivePower(pet.Rarity);
            double aPow = db.GetRarityAttribPower(pet.Rarity);

            if (passives.RoleL0 != null && passives.RoleL0.TryGetValue(pet.Role, out var l0))
            {
                bool unl = lv >= passives.PassiveL0UnlockLevel;
                list.Add((l0.Name, DescribePassiveEffect(l0.Effect, pPow, aPow, db), unl, $"Lv.{passives.PassiveL0UnlockLevel} 解锁", passives.PassiveL0UnlockLevel));
            }

            int slots = pet.Rarity <= 2 ? 1 : (pet.Rarity == 3 ? 2 : 3);
            if (passives.RoleLadder != null && passives.RoleLadder.TryGetValue(pet.Role, out var ladder))
            {
                for (int i = 0; i < Math.Min(slots, ladder.Count); i++)
                {
                    int reqLv = passives.PassiveLadderUnlockLevels != null && i < passives.PassiveLadderUnlockLevels.Count
                        ? passives.PassiveLadderUnlockLevels[i] : (15 + i * 15);
                    bool unl = lv >= reqLv;
                    list.Add((ladder[i].Name, DescribePassiveEffect(ladder[i].Effect, pPow, aPow, db), unl, $"Lv.{reqLv} 解锁", reqLv));
                }
            }

            if (passives.RoleStarEffects != null && passives.RoleStarEffects.TryGetValue(pet.Role, out var starLayers))
            {
                for (int i = 0; i < starLayers.Count; i++)
                {
                    var sl = starLayers[i];
                    bool unl = star >= sl.Star;
                    double val = sl.Base * aPow;
                    string desc = $"{AttribLabel(sl.Attrib)} +{Math.Round(val * 1000.0) / 10.0:0.#}%";
                    list.Add((sl.Name, desc, unl, $"★{sl.Star} 解锁", 0));
                }
            }

            return list;
        }

        private static string DescribePassiveEffect(PassiveLayerEffectDef fx, double pPow, double aPow, BalanceDatabase db)
        {
            if (fx == null) return "";
            double v = fx.Base * (fx.Kind == "attrib" || fx.Kind == "critRate" || fx.Kind == "critDamage" || fx.Kind == "damageReduction" || fx.Kind == "healBonus" ? aPow : pPow);
            string pctStr = $"{Math.Round(v * 1000.0) / 10.0:0.#}%";
            switch (fx.Kind)
            {
                case "statSelf":
                case "statBonus":
                    return $"常驻：自身{StatLabel(fx.Stat)} +{pctStr}";
                case "statTeam":
                case "teamStatBonus":
                    return $"常驻：全队{StatLabel(fx.Stat)} +{pctStr}";
                case "teamDamageBonus":
                    return $"常驻：全队增伤 +{pctStr}";
                case "regen":
                case "regenPct":
                    return $"每回合：回复全队最大生命 {pctStr}";
                case "startShield":
                case "startShieldPct":
                    return $"开局：获得最大生命 {pctStr} 的护盾";
                case "aura":
                case "teamAura":
                    string cond = !string.IsNullOrEmpty(fx.RequireElement)
                        ? $"队中{BalanceDatabase.ElementName(fx.RequireElement)}系"
                        : (!string.IsNullOrEmpty(fx.RequireRole) ? $"队中{db.GetRole(fx.RequireRole)?.Name ?? fx.RequireRole}" : "队中");
                    return $"{cond}满 {fx.Count} 只：全队{StatLabel(fx.Stat)} +{pctStr}";
                default:
                    return $"{AttribLabel(fx.Kind)} +{pctStr}";
            }
        }

        private static string StatLabel(string s) => s == "hp" ? "生命" : (s == "rcv" ? "回复" : "攻击");

        private static string AttribLabel(string a)
        {
            switch (a)
            {
                case "critRate": return "暴击率";
                case "critDamage": return "暴击伤害";
                case "damageReduction": return "全队减伤";
                case "healBonus": return "心珠回复强化";
                case "teamDamageBonus": return "全队增伤";
                default: return a ?? "属性";
            }
        }
    }

    /// <summary>
    /// 灵宠详情/鉴赏界面零 GC 五行专属实时特效舞台：
    /// - 后层按五行展示专属手绘元素背景光阵（炎漩涡 / 寒冰环 / 翠玉莲阵 / 金雷剑环 / 岩石古印），带呼吸旋转
    /// - 环绕立绘两侧按五行物理规律持续飘动专属手绘微粒（火烬升腾 / 六角雪片旋转飘落 / 翠竹叶轻舞 / 雷星电闪 / 岩晶悬浮）
    /// - 全程 raycastTarget = false 且位于立绘后层，100% 零遮挡、零 GC、零点击拦截
    /// </summary>
    internal sealed class PetElementShowcaseFx : MonoBehaviour
    {
        private struct MoteSlot
        {
            public RectTransform Rt;
            public Image Img;
            public float BaseX;
            public float Phase;
            public float Speed;
            public float AmpX;
            public float SpinDeg;
            public float BaseSize;
        }

        private RectTransform _backdropRt;
        private Image _backdropImg;
        private float _backdropSpinDeg;
        private float _backdropBaseAlpha;
        private string _element;
        private float _spreadY;
        private float _t;
        private MoteSlot[] _motes;

        public static PetElementShowcaseFx Attach(
            RectTransform stageParent,
            string element,
            float backdropSize,
            Vector2 backdropOffset,
            float moteSpreadX,
            float moteSpreadY,
            int moteCount = 8)
        {
            if (stageParent == null) return null;
            string el = ElementalVfxCatalog.NormalizeElement(element);
            var layer = UiKit.CreateRect("ElementShowcaseFx", stageParent);
            UiKit.Stretch(layer);

            var comp = layer.gameObject.AddComponent<PetElementShowcaseFx>();
            comp._element = el;
            comp._spreadY = Mathf.Max(80f, moteSpreadY);

            // 1. 元素专属手绘后景法阵/光环（AlphaBlend 原色饱和度，绝不发白泛灰）
            var backSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.ShowcaseBackdropSpritePath(el));
            if (backSp != null)
            {
                float backAlpha = el == "water" ? 0.58f : (el == "fire" ? 0.54f : (el == "metal" ? 0.54f : (el == "wood" ? 0.52f : 0.50f)));
                var backImg = UiKit.CreateImage("ElementBackdrop", layer, new Color(1f, 1f, 1f, backAlpha));
                backImg.sprite = backSp;
                backImg.preserveAspect = true;
                backImg.raycastTarget = false;
                var brt = UiKit.AnchorCenter((RectTransform)backImg.transform, backdropOffset.x, backdropOffset.y, backdropSize, backdropSize);
                comp._backdropRt = brt;
                comp._backdropImg = backImg;
                comp._backdropBaseAlpha = backAlpha;
                comp._backdropSpinDeg = el == "fire" ? 18f : (el == "water" ? -12f : (el == "metal" ? 26f : (el == "wood" ? 10f : -6f)));
            }

            // 2. 环绕立绘左右两翼的元素专属手绘微粒（首帧即均匀分布呈现，动静皆有极高区分度！）
            var moteSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.MoteSpritePath(el));
            if (moteSp != null && moteCount > 0)
            {
                var phys = ElementalVfxCatalog.ParticlePhysicsOf(el);
                comp._motes = new MoteSlot[moteCount];
                for (int i = 0; i < moteCount; i++)
                {
                    float side = (i % 2 == 0) ? -1f : 1f;
                    int lane = i / 2;
                    int lanes = Mathf.Max(1, (moteCount + 1) / 2);
                    float laneFrac = lanes > 1 ? lane / (float)(lanes - 1) : 0.5f;
                    float baseX = side * Mathf.Lerp(moteSpreadX * 0.62f, moteSpreadX, (i * 0.37f) % 1f);
                    float phase = (laneFrac + (i % 2) * 0.24f) % 1f;
                    float sz = Mathf.Lerp(24f, 34f, (i * 0.53f) % 1f) * phys.SizeMul;

                    var mImg = UiKit.CreateImage($"ElMote_{i}", layer, new Color(1f, 1f, 1f, 0.86f));
                    mImg.sprite = moteSp;
                    mImg.preserveAspect = true;
                    mImg.raycastTarget = false;
                    var mrt = UiKit.AnchorCenter((RectTransform)mImg.transform, baseX, 0f, sz, sz);
                    comp._motes[i] = new MoteSlot
                    {
                        Rt = mrt,
                        Img = mImg,
                        BaseX = baseX,
                        Phase = phase,
                        Speed = Mathf.Lerp(0.16f, 0.28f, (i * 0.41f) % 1f) * phys.SpeedMul,
                        AmpX = el == "wood" ? 24f : (el == "water" ? 16f : (el == "fire" ? 12f : 9f)),
                        SpinDeg = side * (el == "wood" ? 95f : (el == "water" ? 62f : (el == "earth" ? 32f : (el == "metal" ? 44f : 18f)))),
                        BaseSize = sz,
                    };
                }
                comp.ApplyFrame(0f);
            }
            return comp;
        }

        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            ApplyFrame(_t);
        }

        private void ApplyFrame(float t)
        {
            if (_backdropRt != null && _backdropImg != null)
            {
                _backdropRt.localEulerAngles = new Vector3(0f, 0f, t * _backdropSpinDeg);
                float pulse = 1f + 0.035f * Mathf.Sin(t * 2.1f);
                _backdropRt.localScale = new Vector3(pulse, pulse, 1f);
                var bc = _backdropImg.color;
                bc.a = _backdropBaseAlpha * (0.90f + 0.10f * Mathf.Sin(t * 2.6f));
                _backdropImg.color = bc;
            }

            if (_motes == null) return;
            bool falling = _element == "water";
            bool twinkle = _element == "metal";
            bool bobbing = _element == "earth";

            for (int i = 0; i < _motes.Length; i++)
            {
                var m = _motes[i];
                if (m.Rt == null || m.Img == null) continue;
                float u = (m.Phase + t * m.Speed) % 1f;
                float y;
                float x;
                float alpha;
                float scale = 1f;

                if (bobbing)
                {
                    // 土系岩晶：稳重悬浮上下缓震
                    float baseY = Mathf.Lerp(-_spreadY * 0.78f, _spreadY * 0.78f, m.Phase);
                    y = baseY + Mathf.Sin(t * 1.9f + m.Phase * 6.28f) * 18f;
                    x = m.BaseX + Mathf.Cos(t * 1.1f + m.Phase * 6.28f) * m.AmpX;
                    alpha = 0.76f + 0.16f * Mathf.Sin(t * 2.2f + i);
                }
                else
                {
                    // 火/木/金升腾或飘浮，水/冰雪花旋落
                    y = falling
                        ? Mathf.Lerp(_spreadY, -_spreadY, u)
                        : Mathf.Lerp(-_spreadY, _spreadY, u);
                    x = m.BaseX + Mathf.Sin(t * 2.3f + m.Phase * 6.28f) * m.AmpX;
                    float edgeFade = u < 0.12f ? (u / 0.12f) : (u > 0.84f ? (1f - u) / 0.16f : 1f);
                    if (twinkle)
                    {
                        float snap = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(t * 5.2f + i * 1.7f));
                        alpha = Mathf.Clamp01(edgeFade * snap * 0.94f);
                        scale = 0.82f + 0.34f * snap;
                    }
                    else
                    {
                        alpha = Mathf.Clamp01(edgeFade * 0.88f);
                        scale = _element == "fire" ? Mathf.Lerp(1.12f, 0.76f, u) : (0.90f + 0.14f * Mathf.Sin(t * 3.0f + i));
                    }
                }

                m.Rt.anchoredPosition = new Vector2(x, y);
                m.Rt.localScale = new Vector3(scale, scale, 1f);
                m.Rt.localEulerAngles = new Vector3(0f, 0f, t * m.SpinDeg + i * 47f);
                var c = m.Img.color;
                c.a = alpha;
                m.Img.color = c;
            }
        }
    }
}
