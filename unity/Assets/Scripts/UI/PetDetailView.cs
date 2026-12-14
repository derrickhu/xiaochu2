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

    /// <summary>灵宠开放式展台柔和呼吸悬浮动画 + 升级弹跳反馈（零 GC 帧驱动）。</summary>
    public sealed class PetShowcaseBob : MonoBehaviour
    {
        public float Amplitude = 6f;
        public float Speed = 2.1f;
        private RectTransform _rt;
        private Vector2 _basePos;
        private float _t;
        private float _hopT;

        private void Awake()
        {
            _rt = (RectTransform)transform;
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
            float bobY = Mathf.Sin(_t) * Amplitude;
            float hopY = 0f;
            if (_hopT > 0f)
            {
                _hopT = Mathf.Max(0f, _hopT - dt * 4.4f);
                float u = 1f - _hopT; // 0 -> 1
                hopY = Mathf.Sin(u * Mathf.PI) * 24f;
                float stretch = Mathf.Sin(u * Mathf.PI) * 0.085f;
                _rt.localScale = new Vector3(1f - stretch * 0.45f, 1f + stretch, 1f);
                if (_hopT <= 0.001f) _rt.localScale = Vector3.one;
            }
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
        private const float MarginX = 38f;
        private const float InnerW = PortraitViewport.DesignW - MarginX * 2f; // 1004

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
        private RectTransform _expFillRt;
        private Image _expFillImg;
        private const float ExpBarW = 390f;
        private const float ExpBarH = 16f;
        private Text _powTxt;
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
            BuildScene(preserveScroll: false);
        }

        public void Refresh() => BuildScene(preserveScroll: true);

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
            _expFillRt = null;
            _expFillImg = null;
            _powTxt = null;
            _lvBtnImg = null;
            _lvBtnTitle = null;
            _lvBtnSub = null;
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

            string equippedSkinId = readOnly ? null : pd.EquippedSkinOf(pet.Id);
            var equippedSkin = !string.IsNullOrEmpty(equippedSkinId) ? db.GetSkin(equippedSkinId) : null;
            bool skinOn = equippedSkin != null;

            // 1. 全屏等比 Style A 云巅白玉莲台背景（穿限定皮肤时叠加柔和月夜紫靛氛围）
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_pet_detail.jpg");
            if (skinOn)
            {
                var moonVeil = UiKit.CreateImage("SkinAtmosphere", root, UiTheme.Hex(0x0D1434, 0.34f));
                UiKit.Stretch((RectTransform)moonVeil.transform);
            }

            // 2. 顶栏丝滑羽化墨青幕 + 青玉返回钮 + 居中墨玉鎏金名匾 + 右上出战/上阵快捷钮
            float headerY = topSafe + 68f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x0A1B23, 0.56f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 130f);

            UiKit.CreateBackButton(root, () =>
            {
                PlayerData.Instance.FlushDeferredSave();
                if (_onBack != null) _onBack();
                else _router.OpenCodex();
            }, headerY);

            var plaque = UiKit.CreateNamePlaque("PetPlaque", root, pet.Name, plate: "scene", width: 480f, height: 102f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 51f, 480f, 102f);

            if (!readOnly)
            {
                bool inTeam = pd.IsInTeam(pet.Id);
                Color teamFill = inTeam ? UiTheme.Hex(0x164C40, 0.94f) : UiTheme.Hex(0x10242C, 0.94f);
                Color teamRim = inTeam ? UiTheme.Hex(0x76E4C4) : UiTheme.ChampagneGold;
                Color teamTxtCol = inTeam ? UiTheme.Hex(0xA6F7DE) : UiTheme.PlaqueGoldText;
                var teamPill = UiKit.CreatePill("TeamBtn", root, teamFill, teamRim, 2.4f, raycast: true);
                var tbrt = UiKit.AnchorTopRight((RectTransform)teamPill.transform, 24f, headerY - 30f, 162f, 60f);
                var tbl = UiKit.CreateText("L", tbrt, inTeam ? "下阵" : "上阵", 30, teamTxtCol, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)tbl.transform);
                var tb = teamPill.gameObject.AddComponent<Button>();
                tb.targetGraphic = teamPill;
                tb.transition = Selectable.Transition.None;
                teamPill.gameObject.AddComponent<PressScaleFeedback>();
                tb.onClick.AddListener(() => OnToggleTeam(pet.Id, inTeam));
            }

            // 3. 开放式杂志灵台主舞台（彻底告别旧框与白椭圆，让灵宠伫立于白玉莲台之上！）
            float stageTop = topSafe + 132f;
            float stageEndY = BuildOpenHeroShowcase(root, pet, readOnly, lv, star, maxLv, equippedSkin, stageTop, db, pd);

            // 4. 底部操作坞高度
            float dockH = readOnly ? 86f : 196f;
            float dockTotalH = dockH + botSafe;
            float sheetTop = stageEndY + 14f;
            float sheetBottom = dockTotalH + 14f;

            // 5. 杂志式深墨青玉滚动档案卡（3 列属性卡 + 精工技能分卡，保位不回顶）
            BuildEditorialInfoSheet(root, pet, lv, star, maxLv, readOnly, sheetTop, sheetBottom, db, restoreScrollY);

            // 6. 底部深墨青玉养成操作坞（或预览条）
            if (readOnly)
            {
                var hintBar = UiKit.CreateRoundedPanel("PreviewBar", root, UiTheme.Hex(0x0D1F27, 0.94f), UiTheme.ChampagneGold, 20, 2.2f);
                var hrt = UiKit.AnchorBottom((RectTransform)hintBar.transform, 16f + botSafe, InnerW, 64f);
                var hint = UiKit.CreateText("PreviewHint", hrt, "◆  章节通关奖励预览 · ★1 初始形态  ◆", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)hint.transform, 16, 4, 16, 4);
            }
            else
            {
                BuildActionDock(root, pet, lv, star, maxLv, dockH, pd);
            }

            // 7. 独立升级光效/属性飘字浮层（升级刷新不销毁，确保爆星与 +属性 丝滑完整播完）
            _fxOverlayRt = UiKit.CreateRect("UpgradeFxOverlay", root);
            UiKit.Stretch(_fxOverlayRt);

            // 8. 全屏立绘/外观鉴赏浮层
            _fullscreenRoot = UiKit.CreateRect("FullscreenPreview", root);
            UiKit.Stretch(_fullscreenRoot);
            _fullscreenRoot.gameObject.SetActive(false);

            // 记录当前被动与主动技里程碑，仅跨里程碑时才需重建技能卡片
            _lastMasteryRank = Formulas.SkillMasteryRank(lv, db);
            _lastUnlockedPassiveCount = CountUnlockedPassives(pet, lv, star, db);
        }

        private float BuildOpenHeroShowcase(
            RectTransform root,
            PetDef pet,
            bool readOnly,
            int lv,
            int star,
            int maxLv,
            PetSkinDef equippedSkin,
            float topY,
            BalanceDatabase db,
            PlayerData pd)
        {
            bool skinOn = equippedSkin != null;
            var ownedList = pd.OwnedPetIds;
            bool canBrowse = !readOnly && ownedList.Count > 1 && ownedList.Contains(pet.Id);
            var skins = db.GetSkinsOfPet(pet.Id);
            bool showSkins = !readOnly && skins.Count > 0;

            const float stageH = 428f;
            var stageArea = UiKit.CreateRect("OpenShowcaseStage", root);
            UiKit.AnchorTop(stageArea, topY, PortraitViewport.DesignW, stageH);

            // 全幅透明手势层（左右滑切宠 + 轻点看全屏高清鉴赏）
            var hitImg = UiKit.CreateImage("HeroGestureHit", stageArea, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)hitImg.transform);
            var swipe = hitImg.gameObject.AddComponent<PetDetailSwipeArea>();
            swipe.OnTap = () =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                if (skinOn) ShowSkinFullscreen(equippedSkin, pet);
                else ShowBaseFullscreen(pet, star);
            };
            if (canBrowse) swipe.OnSwipeDelta = SwitchPetByDelta;

            // 中央纯高斯五行灵韵（无硬环圈边！）
            Color elCol = UiTheme.ElementColor(pet.Element);
            _showcaseAuraBaseColor = new Color(elCol.r, elCol.g, elCol.b, 0.34f);
            var aura = UiKit.CreateImage("PetAura", stageArea, _showcaseAuraBaseColor);
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)aura.transform, 0f, 18f, 540f, 440f);
            _showcaseAuraImg = aura;

            // 五行专属实机灵宠舞台背景法阵 + 8 枚环绕手绘微粒（火烬升腾 / 雪片飘旋 / 翠叶翻飞 / 雷星电闪 / 岩晶悬浮，严守立绘后层零遮挡！）
            PetElementShowcaseFx.Attach(stageArea, pet.Element, backdropSize: 416f, backdropOffset: new Vector2(0f, 14f), moteSpreadX: 215f, moteSpreadY: 146f, moteCount: 8);

            // 脚下柔和接地影（贴合白玉莲台，杜绝悬浮感）
            var footShadow = UiKit.CreateImage("FootShadow", stageArea, new Color(0.04f, 0.12f, 0.14f, 0.32f));
            footShadow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorBottom((RectTransform)footShadow.transform, 14f, 300f, 68f);

            // 巨幅自由站立全身灵宠立绘 + 柔和呼吸悬浮动画
            string bodyPath = AssetLoader.PetShowcasePath(pet.Id, star, equippedSkin?.Id);
            var bodyImg = UiKit.CreateSpriteImage("ShowcaseArt", stageArea, bodyPath, preserveAspect: true);
            UiKit.AnchorBottom((RectTransform)bodyImg.transform, 28f, 404f, 386f);
            _showcaseArtImg = bodyImg;
            _showcaseBob = bodyImg.gameObject.AddComponent<PetShowcaseBob>();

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

            // ── 左侧杂志浮空徽章列（位于 BackBtn 流苏下方 y >= 54，绝不碰撞返回钮） ──
            float leftColY = 54f;
            var elRing = UiKit.CreateImage("ElMedallion", stageArea, Color.white);
            elRing.sprite = UiSprites.Circle(new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.90f), UiTheme.ChampagneGold, 3.0f, 96);
            var elRt = UiKit.AnchorTopLeft((RectTransform)elRing.transform, 28f, leftColY, 92f, 92f);
            var orb = UiKit.CreateSpriteImage("ElOrb", elRt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.Stretch((RectTransform)orb.transform, 10, 10, 10, 10);

            // 品质 · 定位精工印章
            var roleDef = db.GetRole(pet.Role);
            Color rarCol = UiTheme.RarityColor(pet.Rarity);
            var rarPill = UiKit.CreatePill("RarityRolePill", stageArea, UiTheme.Hex(0x0E222A, 0.92f), rarCol, 2.2f);
            var rprt = UiKit.AnchorTopLeft((RectTransform)rarPill.transform, 24f, leftColY + 104f, 198f, 48f);
            string rHex = ColorUtility.ToHtmlStringRGB(Color.Lerp(rarCol, Color.white, 0.25f));
            var rarTxt = UiKit.CreateText("RT", rprt,
                $"<color=#{rHex}>{UiTheme.RarityCode(pet.Rarity)}</color> · {roleDef?.Name ?? pet.Role}",
                30, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, false, true);
            rarTxt.supportRichText = true;
            UiKit.Stretch((RectTransform)rarTxt.transform, 8, 2, 8, 2);

            // 综合战力徽章（直观呈现养成成长价值）
            int hp = Formulas.PetHp(pet, lv, star, db);
            int atk = Formulas.PetAtk(pet, lv, star, db);
            int rcv = Formulas.PetRcv(pet, lv, star, db);
            int power = Formulas.PetPowerRating(atk, hp, rcv);
            var powPill = UiKit.CreatePill("PowerPill", stageArea, UiTheme.Hex(0x0E222A, 0.92f), UiTheme.ChampagneGold, 2.0f);
            var pwrt = UiKit.AnchorTopLeft((RectTransform)powPill.transform, 24f, leftColY + 162f, 198f, 48f);
            var powTxt = UiKit.CreateText("PT", pwrt, $"战力 {power}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)powTxt.transform, 8, 2, 8, 2);
            _powTxt = powTxt;

            // 若该灵宠拥有「天元大盘 7×6」流派队长技，在立绘左侧显式浮现天青鎏金大盘徽章（让玩家一眼识别 7×6 触发源）
            var showcaseArch = LeaderArchetypeEngine.ResolveProfile(pet);
            if (showcaseArch != null && showcaseArch.Enables7x6Board)
            {
                var g76Pill = UiKit.CreatePill("Grand7x6Pill", stageArea, UiTheme.Hex(0x0B405E, 0.96f), UiTheme.Hex(0x7CE8FF), 2.2f);
                var g76Rt = UiKit.AnchorTopLeft((RectTransform)g76Pill.transform, 24f, leftColY + 216f, 198f, 46f);
                var g76Txt = UiKit.CreateText("GT", g76Rt, "★ 7×6大盘", 30, UiTheme.Hex(0xE8FCFF), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)g76Txt.transform, 6, 2, 6, 2);
            }

            // ── 右侧紧凑精工外观竖列（替代原 186px 巨幅横条，释放整屏通透度！） ──
            if (showSkins)
            {
                BuildRightSkinColumn(stageArea, pet, star, skins, pd, 38f);
            }
            else if (skinOn)
            {
                var limTag = UiKit.CreatePill("LimTag", stageArea, UiTheme.Hex(0xA83226, 0.94f), UiTheme.ChampagneGold, 2.0f);
                var ltrt = UiKit.AnchorTopRight((RectTransform)limTag.transform, 24f, 52f, 232f, 48f);
                var ltt = UiKit.CreateText("LT", ltrt, $"限定 · {equippedSkin.Name}", 30, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)ltt.transform, 8, 2, 8, 2);
            }

            // 左右墨玉鎏金切宠圆徽（置于台座下侧，绝不撞左右浮空列，更贴近单手拇指区！）
            if (canBrowse)
            {
                float arrowY = stageH - 104f;
                float rightInset = (showSkins && skins.Count >= 2) ? 124f : 18f;
                CreateStageArrow(stageArea, "PrevArrow", "images/ui/icon/nav_arrow_left.png", true, arrowY, 18f, () => SwitchPetByDelta(-1));
                CreateStageArrow(stageArea, "NextArrow", "images/ui/icon/nav_arrow_right.png", false, arrowY, rightInset, () => SwitchPetByDelta(1));
            }

            // ── 底座墨玉鎏金身份带（等级 + 翠玉经验条 + 五星 + 页码提示） ──
            float ribbonTop = topY + stageH + 2f;
            const float ribbonH = 104f;
            var ribbon = UiKit.CreateRoundedPanel(
                "PedestalRibbon",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.94f),
                UiTheme.ChampagneGold,
                24,
                2.6f);
            var rrt = UiKit.AnchorTop((RectTransform)ribbon.transform, ribbonTop, InnerW, ribbonH);

            // 左：等级 + 翠玉经验条（常驻 ExpFill 节点以便零销毁原位平滑更新宽度）
            var lvTxt = UiKit.CreateText("LvTxt", rrt, $"Lv.{lv} / {maxLv}", 36, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)lvTxt.transform, 28f, 12f, 290f, 42f);
            _lvTxt = lvTxt;

            var lvCost = readOnly ? null : pd.LevelUpCost(pet.Id);
            float expRatio = lvCost.HasValue && lvCost.Value > 0
                ? Mathf.Clamp01((float)pd.Exp / lvCost.Value)
                : (lv >= maxLv ? 1f : 0f);
            var expTrack = UiKit.CreatePill("ExpTrack", rrt, UiTheme.Hex(0x07141A, 0.96f), UiTheme.Hex(0x467672, 0.85f), 1.4f);
            var etrt = UiKit.AnchorBottomLeft((RectTransform)expTrack.transform, 28f, 18f, ExpBarW, ExpBarH);
            var expFill = UiKit.CreatePill("ExpFill", etrt, UiTheme.Hex(0x3EC498), Color.clear, 0f);
            UiEnergyBar.UpgradeFillToLiquidCrystal(expFill, out _);
            var efrt = (RectTransform)expFill.transform;
            efrt.anchorMin = efrt.anchorMax = new Vector2(0f, 0.5f);
            efrt.pivot = new Vector2(0f, 0.5f);
            efrt.anchoredPosition = Vector2.zero;
            efrt.sizeDelta = new Vector2(expRatio > 0.005f ? Mathf.Max(ExpBarH, ExpBarW * expRatio) : 0f, ExpBarH);
            expFill.enabled = expRatio > 0.005f;
            _expFillRt = efrt;
            _expFillImg = expFill;

            // 右：五星（暗墨玉底启用高可见暗星槽）+ 页码指示
            var stars = UiKit.CreateStarRow(rrt, star, db.Root.Growth.MaxPetStar, starSize: 42f, gap: 6f, darkBg: true);
            UiKit.AnchorTopRight(stars, 28f, 10f, stars.sizeDelta.x, stars.sizeDelta.y);

            string subLine = canBrowse
                ? $"{ownedList.IndexOf(pet.Id) + 1}/{ownedList.Count} · 滑切 / 轻点鉴赏"
                : "轻点灵宠立绘全屏鉴赏";
            var hintTxt = UiKit.CreateText("SwipeHint", rrt, subLine, 30, UiTheme.Hex(0xA8C8C4), TextAnchor.MiddleRight, false, false);
            UiKit.AnchorBottomRight((RectTransform)hintTxt.transform, 28f, 12f, 490f, 36f);

            return ribbonTop + ribbonH;
        }

        private void BuildRightSkinColumn(RectTransform stageArea, PetDef pet, int star, List<PetSkinDef> skins, PlayerData pd, float topY)
        {
            string equippedId = pd.EquippedSkinOf(pet.Id);
            float cell = skins.Count >= 2 ? 84f : 90f;
            float step = skins.Count >= 2 ? 120f : 128f;

            // 最多同列展示 2 枚（原貌 + 限定皮肤），确保绝对不碰下方切宠箭头
            BuildCompactSkinTile(stageArea, 26f, topY, cell, "原貌", AssetLoader.PetBaseAvatarPath(pet.Id, star),
                selected: string.IsNullOrEmpty(equippedId), owned: true, isSkin: false, () =>
                {
                    if (string.IsNullOrEmpty(equippedId)) return;
                    string prevSkin = equippedId;
                    pd.EquipSkin(pet.Id, null);
                    Backend.AnalyticsService.Instance.TrackSkinEquip(prevSkin, pet.Id, false);
                    AudioManager.PlaySfx("ui_click", 0.75f);
                    UiKit.ShowToast("已换回原貌");
                    BuildScene();
                });

            int maxShow = Math.Min(skins.Count, 2);
            for (int i = 0; i < maxShow; i++)
            {
                var sk = skins[i];
                bool skOwned = pd.IsSkinOwned(sk.Id);
                bool skSelected = equippedId == sk.Id;
                var capSk = sk;
                string label = skSelected ? "穿戴中" : (skOwned ? sk.Name : "限定外观");
                if (label.Length > 4) label = label.Substring(0, 4);
                BuildCompactSkinTile(stageArea, 26f, topY + (i + 1) * step, cell, label, AssetLoader.PetAvatarPath(pet.Id, 1, sk.Id),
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
        }

        private static void BuildCompactSkinTile(
            RectTransform stageArea,
            float rightMargin,
            float topY,
            float size,
            string label,
            string avatarPath,
            bool selected,
            bool owned,
            bool isSkin,
            Action onClick)
        {
            var frame = UiKit.CreateRoundedPanel(
                $"SkinTile_{label}",
                stageArea,
                isSkin ? UiTheme.Hex(0x131D3D, 0.94f) : UiTheme.Hex(0x10242C, 0.92f),
                selected ? UiTheme.Hex(0xF8DC84) : UiTheme.ChampagneGold,
                18,
                selected ? 3.4f : 2.0f,
                raycast: true);
            var trt = UiKit.AnchorTopRight((RectTransform)frame.transform, rightMargin, topY, size, size);

            var av = UiKit.CreateSpriteImage("Av", trt, avatarPath, preserveAspect: true);
            UiKit.Stretch((RectTransform)av.transform, 6, 6, 6, 6);

            if (isSkin && !owned)
            {
                var dim = UiKit.CreateRoundedPanel("Dim", trt, UiTheme.Hex(0x080E22, 0.54f), Color.clear, 16, 0f);
                UiKit.Stretch((RectTransform)dim.transform);
                var lk = UiKit.CreateImage("Lock", trt, Color.white);
                lk.sprite = UiSprites.PadlockIcon();
                UiKit.AnchorTop((RectTransform)lk.transform, 10f, 28f, 28f);

                var getPill = UiKit.CreatePill("Get", trt, UiTheme.Hex(0xC94C38), UiTheme.Hex(0xF8E2A6), 1.6f);
                var gprt = UiKit.AnchorBottom((RectTransform)getPill.transform, 4f, size - 6f, 32f);
                var gt = UiKit.CreateText("T", gprt, "获取", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)gt.transform);
            }
            else if (selected)
            {
                var dot = UiKit.CreatePill("On", trt, UiTheme.Hex(0x1D7860), UiTheme.Hex(0x98F2D6), 1.5f);
                var drt = UiKit.AnchorTopRight((RectTransform)dot.transform, 3f, 3f, 30f, 30f);
                var dt = UiKit.CreateText("T", drt, "✓", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)dt.transform);
            }

            var btn = frame.gameObject.AddComponent<Button>();
            btn.targetGraphic = frame;
            btn.transition = Selectable.Transition.None;
            frame.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            var nm = UiKit.CreateText("Nm", stageArea, label, 30,
                selected ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTopRight((RectTransform)nm.transform, Mathf.Max(8f, rightMargin - 16f), topY + size + 2f, size + 36f, 34f);
            UiKit.AddOutline(nm, UiTheme.Hex(0x091920, 0.94f), 1.6f);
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

        // ═══════════ 杂志式深墨青玉图鉴档案卡（三列属性卡 + 精工技能分卡） ═══════════

        private void BuildEditorialInfoSheet(
            RectTransform root,
            PetDef pet,
            int lv,
            int star,
            int maxLv,
            bool readOnly,
            float topY,
            float bottomReserve,
            BalanceDatabase db,
            float? restoreScrollY = null)
        {
            var sheetFrame = UiKit.CreateRoundedPanel(
                "InfoSheet",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.94f),
                UiTheme.ChampagneGold,
                28,
                2.6f);
            var srt = UiKit.Stretch((RectTransform)sheetFrame.transform, MarginX, bottomReserve, MarginX, topY);

            const float padX = 24f;
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "SheetScroll",
                srt,
                left: 6f,
                bottom: 8f,
                right: 6f,
                top: 8f,
                spacing: 16f,
                padding: new RectOffset((int)padX, (int)padX, 16, 36));
            _infoScroll = sr;

            float contentInnerW = InnerW - 12f - padX * 2f; // 944

            // ── 1. ◆ 灵宠属性（3 列精工杂志数值卡 + 下级成长预览 + 彩光条） ──
            AddEditorialHeader(contentRt, "灵宠属性");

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

            var statRow = UiKit.CreateRect("StatCardRow", contentRt);
            const float statCardH = 142f;
            UiKit.SetLayoutHeight(statRow, statCardH);

            var statCards = new (string icon, string label, int val, int delta, float ratio, Color accent)[]
            {
                ("images/ui/icon/stat_hp.png", "生命", hp, dHp, hpVis, UiTheme.Hex(0x4FAEE6)),
                ("images/ui/icon/stat_atk.png", "攻击", atk, dAtk, atkVis, UiTheme.Hex(0xF0784C)),
                ("images/ui/icon/stat_rcv.png", "回复", rcv, dRcv, rcvVis, UiTheme.Hex(0x44CC96)),
            };

            const float cardGap = 16f;
            float statCardW = Mathf.Floor((contentInnerW - cardGap * 2f) / 3f); // 304
            _statBarW = statCardW - 36f;
            for (int i = 0; i < statCards.Length; i++)
            {
                var sc = statCards[i];
                var box = UiKit.CreateRoundedPanel(
                    $"StatCard_{i}",
                    statRow,
                    UiTheme.Hex(0x08161D, 0.96f),
                    new Color(sc.accent.r, sc.accent.g, sc.accent.b, 0.58f),
                    18,
                    1.8f);
                var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, i * (statCardW + cardGap), 0f, statCardW, statCardH);
                _statCardRts[i] = brt;

                // 顶行：大图标 + 名称 + 下级增量（常驻 Delta 以便满级/升级时原位显隐）
                var ic = UiKit.CreateSpriteImage("Ic", brt, sc.icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, 14f, 44f, 44f);

                var lb = UiKit.CreateText("Lb", brt, sc.label, 30, UiTheme.Hex(0xC8DED9), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)lb.transform, 64f, 16f, 96f, 38f);

                var dl = UiKit.CreateText("Delta", brt, sc.delta > 0 ? $"+{sc.delta}" : "", 30, UiTheme.Hex(0x7EF2CC), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)dl.transform, 14f, 16f, 120f, 38f);
                dl.gameObject.SetActive(sc.delta > 0);
                _statDeltaTxts[i] = dl;

                // 中行：醒目大号数值
                var valTxt = UiKit.CreateText("Val", brt, sc.val.ToString(), 42, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)valTxt.transform, 18f, 60f, statCardW - 36f, 48f);
                _statValTxts[i] = valTxt;

                // 底行：丝滑彩光成长条
                float bw = _statBarW;
                const float bh = 10f;
                var trk = UiKit.CreatePill("Trk", brt, UiTheme.Hex(0x132832), Color.clear, 0f);
                var trt = UiKit.AnchorBottom((RectTransform)trk.transform, 14f, bw, bh);
                var fl = UiKit.CreatePill("Fl", trt, sc.accent, Color.clear, 0f);
                var frt = (RectTransform)fl.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(Mathf.Max(bh, bw * sc.ratio), bh);
                _statFillRts[i] = frt;
            }

            // ── 2. ◆ 灵宠绝技（精工暗玉分卡） ──
            AddEditorialHeader(contentRt, "灵宠绝技");

            const float skillIconSz = 88f;
            const float cardPad = 18f;
            float innerCardW = contentInnerW - cardPad * 2f;
            float textX = cardPad + skillIconSz + 18f;
            float textW = contentInnerW - textX - cardPad;

            // 2a. 主动技精工卡
            var scaledSkill = SkillEngine.SkillForPet(pet, star, lv, db);
            int masteryRank = Formulas.SkillMasteryRank(lv, db);
            if (scaledSkill != null)
            {
                string nextHint = ResolveNextMasteryHint(lv, db);
                float descH = UiKit.EstimateWrappedTextHeight(scaledSkill.Desc ?? "", 27, textW);
                float hintH = string.IsNullOrEmpty(nextHint) ? 0f : 42f;
                float cardH = Mathf.Max(skillIconSz + cardPad * 2f, cardPad + 50f + descH + hintH + cardPad + 8f);

                var skCard = UiKit.CreateRoundedPanel(
                    "ActiveSkillCard",
                    contentRt,
                    UiTheme.Hex(0x091820, 0.96f),
                    new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.68f),
                    20,
                    2.0f);
                UiKit.SetLayoutHeight(skCard, cardH);
                var scrt = (RectTransform)skCard.transform;

                var skIcon = UiKit.CreateSkillCircleIcon(scrt, AssetLoader.SkillIconPath(scaledSkill.Id), skillIconSz, locked: false, UiTheme.ChampagneGold, scaledSkill.Name);
                UiKit.AnchorTopLeft(skIcon, cardPad, cardPad, skillIconSz, skillIconSz);

                var activeTag = CreateSkillTag(scrt, "主动", UiTheme.Hex(0xC94C38), UiTheme.Hex(0xFFF6EA));
                UiKit.AnchorTopLeft(activeTag, textX, cardPad, activeTag.sizeDelta.x, activeTag.sizeDelta.y);

                var lvTag = CreateSkillTag(scrt, $"技Lv.{masteryRank}", UiTheme.Hex(0x9E6B18), UiTheme.Hex(0xFFF8E0));
                UiKit.AnchorTopLeft(lvTag, textX + activeTag.sizeDelta.x + 8f, cardPad, lvTag.sizeDelta.x, lvTag.sizeDelta.y);

                float nmX = textX + activeTag.sizeDelta.x + lvTag.sizeDelta.x + 16f;
                var skName = UiKit.CreateText("Nm", scrt, scaledSkill.Name, 34, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skName.transform, nmX, cardPad, Mathf.Max(140f, contentInnerW - nmX - 144f), 42f);

                var cdPill = UiKit.CreatePill("CdPill", scrt, UiTheme.Hex(0x16323B), UiTheme.ChampagneGold, 1.6f);
                var cdRt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, cardPad, cardPad, 114f, 40f);
                var cdTxt = UiKit.CreateText("Cd", cdRt, $"CD {scaledSkill.Cd}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)cdTxt.transform);

                var desc = UiKit.CreateText("Desc", scrt, scaledSkill.Desc ?? "", 31, UiTheme.Hex(0xE2EEEC), TextAnchor.UpperLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)desc.transform, textX, cardPad + 52f, textW, descH + 8f);

                if (!string.IsNullOrEmpty(nextHint))
                {
                    var h = UiKit.CreateText("Hint", scrt, nextHint, 30, UiTheme.Hex(0xD8C288), TextAnchor.UpperLeft, false, false);
                    UiKit.AnchorTopLeft((RectTransform)h.transform, textX, cardPad + 52f + descH + 8f, textW, 38f);
                }
            }

            // 2b. 被动技精工分卡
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
                    pr.unlocked ? UiTheme.Hex(0xF0F9FC) : UiTheme.Hex(0xB8C6CA));
                float tagW = pTag.sizeDelta.x;
                float bodyW = Mathf.Max(180f, textW - tagW - 14f);
                float bodyH = UiKit.EstimateWrappedTextHeight(fullText, 27, bodyW);
                float pCardH = Mathf.Max(82f + cardPad * 2f, bodyH + cardPad * 2f + 10f);

                var pCard = UiKit.CreateRoundedPanel(
                    $"PassiveCard_{i}",
                    contentRt,
                    pr.unlocked ? UiTheme.Hex(0x0A1A22, 0.94f) : UiTheme.Hex(0x0B161C, 0.78f),
                    pr.unlocked ? new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.42f) : UiTheme.Hex(0x3A5058, 0.55f),
                    18,
                    1.6f);
                UiKit.SetLayoutHeight(pCard, pCardH);
                var pcrt = (RectTransform)pCard.transform;
                pTag.SetParent(pcrt, false);

                var pIcon = UiKit.CreateSkillCircleIcon(pcrt, AssetLoader.PassiveIconPath(pr.name), 82f, locked: !pr.unlocked,
                    pr.unlocked ? UiTheme.JadeAccent : UiTheme.Hex(0x647880), "被");
                UiKit.AnchorTopLeft(pIcon, cardPad + 2f, (pCardH - 82f) * 0.5f, 82f, 82f);

                UiKit.AnchorTopLeft(pTag, textX, (pCardH - pTag.sizeDelta.y) * 0.5f, tagW, pTag.sizeDelta.y);

                Color bodyCol = pr.unlocked ? UiTheme.Hex(0xDCECE8) : (nearUnlock ? UiTheme.PlaqueGoldText : UiTheme.Hex(0x98B0B6));
                var body = UiKit.CreateText("Body", pcrt, fullText, 31, bodyCol, TextAnchor.MiddleLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)body.transform, textX + tagW + 14f, cardPad * 0.5f, bodyW, pCardH - cardPad);
            }

            // 2c. 双队长流派精工卡（显式呈现六大流派规则、7×6 天元大盘触发说明与 UR 副属性）
            var detailArch = LeaderArchetypeEngine.ResolveProfile(pet);
            string detailSubEl = LeaderArchetypeEngine.SubElementOf(pet);
            if (detailArch != null || pet.LeaderSkill != null)
            {
                bool is7x6 = detailArch != null && detailArch.Enables7x6Board;
                string archHead = detailArch != null
                    ? $"【{detailArch.Title}】{detailArch.RuleSummary}"
                    : (string.IsNullOrEmpty(pet.LeaderSkill.Text) ? pet.LeaderSkill.Name : $"{pet.LeaderSkill.Name}：{pet.LeaderSkill.Text}");
                string extraNote = is7x6
                    ? "\n◆ 主队长或副队长上阵即触发 7×6 大盘（换下恢复 6×5）"
                    : (!string.IsNullOrEmpty(detailSubEl)
                        ? $"\n◆ UR 副属性【{BalanceDatabase.ElementName(detailSubEl)}】追加 {(int)Math.Round(LeaderArchetypeEngine.SubElementStrikeRatio * 100.0)}% 双打点 · 5连速充"
                        : "\n◆ 站主队长(中路)或副队长(右翼/助战)双倍率乘算");
                string leaderText = archHead + extraNote;

                var lTag = CreateSkillTag(contentRt, is7x6 ? "7×6" : "队长",
                    is7x6 ? UiTheme.Hex(0x105D84) : UiTheme.Hex(0xA87620),
                    is7x6 ? UiTheme.Hex(0xE8FCFF) : UiTheme.Hex(0xFFF8E0));
                float tagW = lTag.sizeDelta.x;
                float bodyW = Mathf.Max(180f, textW - tagW - 14f);
                float bodyH = UiKit.EstimateWrappedTextHeight(leaderText, 31, bodyW);
                float lCardH = Mathf.Max(88f + cardPad * 2f, bodyH + cardPad * 2f + 16f);

                var lCard = UiKit.CreateRoundedPanel(
                    "LeaderSkillCard",
                    contentRt,
                    is7x6 ? UiTheme.Hex(0x0B2434, 0.96f) : UiTheme.Hex(0x132226, 0.95f),
                    is7x6 ? UiTheme.Hex(0x7AE8FF, 0.88f) : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.65f),
                    18,
                    2.0f);
                UiKit.SetLayoutHeight(lCard, lCardH);
                var lcrt = (RectTransform)lCard.transform;
                lTag.SetParent(lcrt, false);

                var lIcon = UiKit.CreateSkillCircleIcon(lcrt, null, 82f, locked: false,
                    is7x6 ? UiTheme.Hex(0x7AE8FF) : UiTheme.ChampagneGold, is7x6 ? "盘" : "长");
                UiKit.AnchorTopLeft(lIcon, cardPad + 2f, (lCardH - 82f) * 0.5f, 82f, 82f);
                UiKit.AnchorTopLeft(lTag, textX, (lCardH - lTag.sizeDelta.y) * 0.5f, tagW, lTag.sizeDelta.y);

                var body = UiKit.CreateText("Body", lcrt, leaderText, 30, is7x6 ? UiTheme.Hex(0xD8F8FF) : UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
                body.lineSpacing = 1.18f;
                UiKit.AnchorTopLeft((RectTransform)body.transform, textX + tagW + 14f, cardPad * 0.5f, bodyW, lCardH - cardPad);
            }

            // ── 3. ◆ 独立觉醒徽章（打破 4 职业模板，每只灵宠拥有 2~4 枚专属机制觉醒） ──
            var pd = PlayerData.Instance;
            string equippedAssistId = !readOnly ? pd.GetPetAssist(pet.Id) : null;
            PetDef assistPetDef = !string.IsNullOrEmpty(equippedAssistId) ? db.GetPet(equippedAssistId) : null;
            PetAssistCombatBonus assistBonus = assistPetDef != null
                ? PetAwakeningEngine.ComputeAssistBonus(pet, assistPetDef, pd.PetLevel(assistPetDef.Id), pd.PetStar(assistPetDef.Id), db)
                : null;

            AddEditorialHeader(contentRt, "独立觉醒");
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

                const float aCardH = 92f;
                var aCard = UiKit.CreateRoundedPanel(
                    $"AwkCard_{i}",
                    contentRt,
                    active ? UiTheme.Hex(0x0B1E28, 0.95f) : UiTheme.Hex(0x0A151B, 0.78f),
                    active ? new Color(acc.r, acc.g, acc.b, 0.72f) : UiTheme.Hex(0x3B5058, 0.55f),
                    18,
                    1.8f);
                UiKit.SetLayoutHeight(aCard, aCardH);
                var acrt = (RectTransform)aCard.transform;

                var badgeCircle = UiKit.CreateImage("Badge", acrt, Color.white);
                badgeCircle.sprite = UiSprites.Circle(
                    active ? new Color(acc.r * 0.28f, acc.g * 0.28f, acc.b * 0.28f, 0.98f) : UiTheme.Hex(0x162228, 0.92f),
                    active ? acc : UiTheme.Hex(0x526870),
                    2.2f, 64);
                var bcRt = UiKit.AnchorTopLeft((RectTransform)badgeCircle.transform, 18f, (aCardH - 64f) * 0.5f, 64f, 64f);
                var gTxt = UiKit.CreateText("G", bcRt, meta.Glyph, 32, active ? acc : UiTheme.Hex(0x8CA2AA), TextAnchor.MiddleCenter, true, true);
                UiKit.Stretch((RectTransform)gTxt.transform);

                var stPill = UiKit.CreatePill("State", acrt,
                    slot.FromAssist ? UiTheme.Hex(0x4C2268, 0.96f) : (active ? UiTheme.Hex(0x164638, 0.96f) : UiTheme.Hex(0x28363E, 0.92f)),
                    slot.FromAssist ? UiTheme.Hex(0xE89EFF) : (active ? UiTheme.Hex(0x70F0C4) : UiTheme.Hex(0x6E8690)),
                    1.4f);
                var spRt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 16f, (aCardH - 40f) * 0.5f, 146f, 40f);
                var stTxt = UiKit.CreateText("ST", spRt, tagStr, 30,
                    slot.FromAssist ? UiTheme.Hex(0xFCE8FF) : (active ? UiTheme.Hex(0xDCFFF2) : UiTheme.Hex(0xB4C8CE)),
                    TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)stTxt.transform, 6, 0, 6, 0);

                var lineTxt = UiKit.CreateText("Line", acrt, $"{meta.ShortName} · {meta.Summary}", 30,
                    active ? UiTheme.Hex(0xECF6F4) : UiTheme.Hex(0x98B0B6), TextAnchor.MiddleLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)lineTxt.transform, 98f, 8f, contentInnerW - 274f, aCardH - 16f);
            }

            // ── 4. ◆ 灵印附灵（1 格轻量化武器化，零消耗盘活闲置仓管宠） ──
            if (!readOnly)
            {
                AddEditorialHeader(contentRt, "灵印附灵");
                if (assistBonus != null)
                {
                    var inhMeta = PetAwakeningEngine.GetMeta(assistBonus.InheritedAwakening);
                    string elTag = assistBonus.SameElement ? "同属共鸣 +20%攻" : "跨属传承 +15%攻";
                    string skName = assistBonus.AssistSkill != null ? assistBonus.AssistSkill.Name : "灵印技";
                    string detailLine = $"{assistBonus.AssistDef.Name}（Lv.{assistBonus.AssistLevel} ★{assistBonus.AssistStar}）· {elTag}\n"
                        + $"属性 +{assistBonus.BonusAtk}攻 / +{assistBonus.BonusHp}血 / +{assistBonus.BonusRcv}回 · 继承[{inhMeta.ShortName}] · 二段技[{skName}]";
                    const float assistCardH = 210f;
                    var asCard = UiKit.CreateRoundedPanel("AssistCard", contentRt, UiTheme.Hex(0x16122A, 0.96f), UiTheme.Hex(0xD89EFF, 0.88f), 20, 2.2f);
                    UiKit.SetLayoutHeight(asCard, assistCardH);
                    var asRt = (RectTransform)asCard.transform;

                    var av = UiKit.CreateSpriteImage("AssistAv", asRt, AssetLoader.PetAvatarPath(assistBonus.AssistPetId, assistBonus.AssistStar), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)av.transform, 18f, 18f, 92f, 92f);

                    var infoT = UiKit.CreateText("Info", asRt, detailLine, 30, UiTheme.Hex(0xF6EAFF), TextAnchor.UpperLeft, false, false);
                    infoT.lineSpacing = 1.15f;
                    UiKit.AnchorTopLeft((RectTransform)infoT.transform, 126f, 16f, contentInnerW - 144f, 118f);

                    var swapBtn = UiKit.CreateWarmGoldCtaButton("SwapAssistBtn", asRt, "更换灵印", 250f, 56f, () => ShowAssistPickerModal(pet, db), fontSize: 30);
                    UiKit.AnchorBottomLeft((RectTransform)swapBtn.transform, 126f, 16f, 250f, 56f);

                    var rmBtn = UiKit.CreateButton("RemoveAssistBtn", asRt, "卸下灵印", UiTheme.Hex(0x3B2028, 0.95f), UiTheme.Hex(0xFFD6DC), 30, () =>
                    {
                        AudioManager.PlayUiClick();
                        pd.UnequipPetAssist(pet.Id);
                        UiKit.ShowToast("已卸下灵印附灵");
                        BuildScene();
                    }, cornerRadius: 18);
                    UiKit.AnchorBottomLeft((RectTransform)rmBtn.transform, 396f, 16f, 200f, 56f);
                }
                else
                {
                    const float emptyH = 152f;
                    var emptyCard = UiKit.CreateRoundedPanel("AssistEmptyCard", contentRt, UiTheme.Hex(0x0A1822, 0.94f), UiTheme.Hex(0x6E92A4, 0.72f), 20, 1.8f);
                    UiKit.SetLayoutHeight(emptyCard, emptyH);
                    var ecRt = (RectTransform)emptyCard.transform;

                    var tip = UiKit.CreateText("Tip", ecRt, "可挂载 1 只闲置灵宠：传承 15~20% 属性 + 继承第 1 枚觉醒 + 充能满后解锁二段技！",
                        30, UiTheme.Hex(0xD2E6E2), TextAnchor.UpperLeft, false, false);
                    UiKit.AnchorTopLeft((RectTransform)tip.transform, 20f, 14f, contentInnerW - 40f, 68f);

                    var pickBtn = UiKit.CreateWarmGoldCtaButton("PickAssistBtn", ecRt, "挂载闲置灵宠（零消耗）", 410f, 54f, () => ShowAssistPickerModal(pet, db), fontSize: 30);
                    UiKit.AnchorBottomLeft((RectTransform)pickBtn.transform, 20f, 14f, 410f, 54f);
                }

                // ── 化境潜觉印记（Lv.99 & ★5 解锁 3 战略槽位）──
                bool imprintUnlocked = pd.IsPetImprintUnlocked(pet.Id);
                var petImprints = pd.GetPetImprints(pet.Id);
                int eqImprintCnt = pd.CountPetEquippedImprints(pet.Id);
                AddEditorialHeader(contentRt, $"化境潜觉印记（{eqImprintCnt}/{EndgameImprintService.MaxSlotsPerPet}）· 化境玄晶 {pd.ImprintEssence}");
                if (!imprintUnlocked)
                {
                    var lockCard = UiKit.CreateRoundedPanel("ImprintLockCard", contentRt, UiTheme.Hex(0x0B1922, 0.94f), UiTheme.Hex(0x6E92A4, 0.72f), 20, 1.8f);
                    UiKit.SetLayoutHeight(lockCard, 126f);
                    var lrt = (RectTransform)lockCard.transform;
                    var lTxt = UiKit.CreateText("ImprintLockTxt", lrt,
                        $"Lv.{EndgameImprintService.UnlockLevel} 且 ★{EndgameImprintService.UnlockStar} 解锁 3 枚战略潜觉槽（破防 / 克制 / 7连增伤 / 队血 / 充能 / 延时）\n"
                        + "「化境玄晶」产自：17-24章精英 · 全章梦魇首领 · 魔神降临 · 通天塔60F+ · 五行试炼塔",
                        30, UiTheme.Hex(0xC2DCD6), TextAnchor.MiddleLeft, false, false);
                    lTxt.lineSpacing = 1.15f;
                    UiKit.Stretch((RectTransform)lTxt.transform, 20f, 10f, 20f, 10f);
                }
                else
                {
                    var impCard = UiKit.CreateRoundedPanel("ImprintCard", contentRt, UiTheme.Hex(0x111E28, 0.96f), UiTheme.Hex(0xF5B951, 0.85f), 20, 2.2f);
                    UiKit.SetLayoutHeight(impCard, 168f);
                    var irt = (RectTransform)impCard.transform;

                    float slotGap = 14f;
                    float slotW = (contentInnerW - 32f - slotGap * 2f) / 3f;
                    for (int s = 0; s < EndgameImprintService.MaxSlotsPerPet; s++)
                    {
                        var def = EndgameImprintService.Get(petImprints[s]);
                        int capSlot = s;
                        Color sFill = def != null ? UiTheme.Hex(0x1C3238, 0.96f) : UiTheme.Hex(0x0B161E, 0.94f);
                        Color sBorder = def != null ? UiTheme.Hex(def.AccentHex, 0.92f) : UiTheme.Hex(0x527482, 0.72f);
                        var slotObj = UiKit.CreateRoundedPanel($"ImprintSlot_{s}", irt, sFill, sBorder, 16, 2f, raycast: true);
                        var slotRt = UiKit.AnchorTopLeft((RectTransform)slotObj.transform, 16f + s * (slotW + slotGap), 16f, slotW, 136f);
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

        private static void AddEditorialHeader(RectTransform parent, string label)
        {
            var row = UiKit.CreateRect($"Hdr_{label}", parent);
            UiKit.SetLayoutHeight(row, 44f);

            var dia = UiKit.CreateImage("Dia", row, UiTheme.ChampagneGold);
            dia.sprite = UiKit.WhiteSprite;
            var drt = UiKit.AnchorTopLeft((RectTransform)dia.transform, 4f, 14f, 14f, 14f);
            drt.localEulerAngles = new Vector3(0f, 0f, 45f);

            var t = UiKit.CreateText("T", row, label, 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)t.transform, 28f, 2f, 220f, 38f);

            var line = UiKit.CreateImage("Line", row, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.30f));
            line.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTopLeft((RectTransform)line.transform, 182f, 21f, 746f, 2f);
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

        private void BuildActionDock(RectTransform root, PetDef pet, int lv, int star, int maxLv, float dockH, PlayerData pd)
        {
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            var dock = UiKit.CreateRoundedPanel("ActionDock", root, UiTheme.Hex(0x0B1B23, 0.96f), Color.clear, 0, 0f);
            var drt = UiKit.AnchorBottom((RectTransform)dock.transform, 0f, PortraitViewport.DesignW + 8f, dockH + botSafe);

            // 顶部鎏金分界线
            var topLine = UiKit.CreateImage("DockGoldLine", drt, new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.80f));
            topLine.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTop((RectTransform)topLine.transform, 0f, PortraitViewport.DesignW, 3f);

            const float gap = 24f;
            float btnW = Mathf.Floor((InnerW - gap) * 0.5f); // 490
            const float btnH = 132f;
            float btnY = botSafe + (dockH - btnH) * 0.5f;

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

            var starBtn = UiKit.CreateActionButton("StarUpBtn", drt, starCost.HasValue ? "升星" : "已满星", starSub,
                btnW, btnH, canStar ? "gold" : "cream", () =>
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
                    PlatformService.VibrateShort("medium");
                    UiKit.ShowToast($"{pet.Name} 升至 ★{pd.PetStar(pet.Id)}！");
                    BuildScene();
                    if (_fxOverlayRt != null) SceneFx.SpawnElementalBurst(_fxOverlayRt, new Vector2(0f, 340f), pet.Element, 18);
                }, enabled: canStar, fontSize: 40, playDefaultClick: false);
            var starBtnRt = UiKit.AnchorBottom((RectTransform)starBtn.transform, btnY, btnW, btnH, -(btnW * 0.5f + gap * 0.5f));
            if (canStar)
            {
                var readyPill = UiKit.CreatePill("CanStarBadge", starBtnRt, UiTheme.Hex(0xD84339), UiTheme.Hex(0xFFE699), 2f);
                var rprt = UiKit.AnchorTopRight((RectTransform)readyPill.transform, 12f, -12f, 126f, 40f);
                var rpt = UiKit.CreateText("T", rprt, "可升星", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)rpt.transform);
            }

            var lvCost = pd.LevelUpCost(pet.Id);
            bool canLv = pd.CanLevelUp(pet.Id);
            string lvSub = lvCost.HasValue ? $"经验 {pd.Exp}/{lvCost.Value}" : "已满级";
            // 升级按钮接管为 PetUpgradeHoldHandler（按下即升、长按加速连升、原位零销毁刷新、防抖存盘！）
            var lvBtn = UiKit.CreateActionButton("LevelUpBtn", drt, lvCost.HasValue ? "升级" : "已满级", lvSub,
                btnW, btnH, "success", null, enabled: canLv, fontSize: 40, playDefaultClick: false);
            UiKit.AnchorBottom((RectTransform)lvBtn.transform, btnY, btnW, btnH, btnW * 0.5f + gap * 0.5f);
            // 移除通用 PressScaleFeedback，由 PetUpgradeHoldHandler 统一驱动缩放与按下/长按逻辑
            var oldPress = lvBtn.GetComponent<PressScaleFeedback>();
            if (oldPress != null) Destroy(oldPress);
            _lvBtnImg = lvBtn.targetGraphic as Image;
            var titleTf = lvBtn.transform.Find("Title");
            if (titleTf != null) _lvBtnTitle = titleTf.GetComponent<Text>();
            var subTf = lvBtn.transform.Find("Sub");
            if (subTf != null) _lvBtnSub = subTf.GetComponent<Text>();
            var hold = lvBtn.gameObject.AddComponent<PressScaleHoldUpgrade>();
            hold.OnUpgradeStep = isHoldTick => TryPerformLevelUp(isHoldTick);
            hold.OnHoldEnded = () => { _saveDebounceTimer = Mathf.Min(_saveDebounceTimer > 0f ? _saveDebounceTimer : 0.25f, 0.25f); };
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
            if (_lvTxt != null) _lvTxt.text = $"Lv.{lv} / {maxLv}";

            var lvCost = pd.LevelUpCost(pet.Id);
            float expRatio = lvCost.HasValue && lvCost.Value > 0
                ? Mathf.Clamp01((float)pd.Exp / lvCost.Value)
                : (lv >= maxLv ? 1f : 0f);
            if (_expFillRt != null && _expFillImg != null)
            {
                bool showFill = expRatio > 0.005f;
                _expFillImg.enabled = showFill;
                _expFillRt.sizeDelta = new Vector2(showFill ? Mathf.Max(ExpBarH, ExpBarW * expRatio) : 0f, ExpBarH);
            }

            if (_powTxt != null)
            {
                int power = Formulas.PetPowerRating(atk, hp, rcv);
                _powTxt.text = $"战力 {power}";
            }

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

            const float bh = 10f;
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
                    _statFillRts[i].sizeDelta = new Vector2(Mathf.Max(bh, _statBarW * ratios[i]), bh);
                }
            }

            // 原位刷新升级按钮文案与可用态外观
            bool canLv = pd.CanLevelUp(pet.Id);
            if (_lvBtnImg != null)
            {
                _lvBtnImg.color = canLv ? Color.white : new Color(0.86f, 0.83f, 0.78f, 0.62f);
            }
            if (_lvBtnTitle != null)
            {
                _lvBtnTitle.text = lvCost.HasValue ? "升级" : "已满级";
                _lvBtnTitle.color = canLv ? UiTheme.Hex(0xFFFBF0) : UiTheme.Hex(0x637276);
            }
            if (_lvBtnSub != null)
            {
                _lvBtnSub.text = lvCost.HasValue ? $"经验 {pd.Exp}/{lvCost.Value}" : "已满级";
                _lvBtnSub.color = canLv ? UiTheme.Hex(0xFBEAC0) : UiTheme.Hex(0x738286);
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
