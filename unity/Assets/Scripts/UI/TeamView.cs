using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 编队五槽位交互器：
    /// - 拖拽立绘交换站位（含拖入中央位晋升队长 / 下拖至候选区快速下阵）
    /// - 短按：常规态下阵；「点选替换态」直接把待替换灵宠换到本槽位
    /// - 长按 >= 0.44s 不动弹出技能预览气泡（一旦开始拖拽立即取消长按）
    /// </summary>
    public sealed class TeamSlotInteractor : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public int TeamIndex;
        public string PetId;
        public Action<int> OnTapSlot;
        public Action<string, Vector2> OnLongPressPet;
        public Action<int, PointerEventData> OnBeginSlotDrag;
        public Action<PointerEventData> OnSlotDrag;
        public Action<int, PointerEventData> OnEndSlotDrag;

        private bool _down;
        private bool _dragging;
        private bool _longFired;
        private float _downTime;
        private Vector2 _downPos;

        private void Update()
        {
            if (_down && !_dragging && !_longFired && !string.IsNullOrEmpty(PetId))
            {
                if (Time.unscaledTime - _downTime >= 0.44f)
                {
                    _longFired = true;
                    OnLongPressPet?.Invoke(PetId, _downPos);
                }
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _down = true;
            _dragging = false;
            _longFired = false;
            _downTime = Time.unscaledTime;
            _downPos = eventData.position;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(PetId)) return;
            _dragging = true;
            _down = false;
            OnBeginSlotDrag?.Invoke(TeamIndex, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_dragging) OnSlotDrag?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            _dragging = false;
            OnEndSlotDrag?.Invoke(TeamIndex, eventData);
        }

        public void OnPointerUp(PointerEventData eventData) => _down = false;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_dragging || _longFired) return;
            float cancelPx = Mathf.Max(18f, Screen.width * 0.028f);
            if (Vector2.Distance(_downPos, eventData.position) > cancelPx) return;
            OnTapSlot?.Invoke(TeamIndex);
        }
    }

    /// <summary>
    /// 候选灵宠格统一手势仲裁器（对标《宋江别慌张》LineupDrag 丝滑手感并深度强化）：
    /// - 快速上下滑动（< 0.15s 且位移越过阈值）→ 无缝透传父级 ScrollRect，百宠列表 60fps 零卡滞滚动；
    /// - 轻按停顿 0.15s → 立刻丝滑抬起高清立绘拖影并锁定滚动，可直拖到上方任意 5 个台座上阵/替换/换队长；
    /// - 轻点（< 0.15s 无滑动）→ 未满直上 / 已上直下 / 满员自动进入点选替换态，双通道零门槛。
    /// </summary>
    public sealed class TeamPoolCardInteractor : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler,
        IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private const float HoldToDragSec = 0.15f;

        private TeamView _view;
        private ScrollRect _scroll;
        private string _petId;
        private Vector3 _baseScale = Vector3.one;

        private bool _pressing;
        private bool _draggingPet;
        private bool _passedToScroll;
        private int _pointerId = -1;
        private float _downTime;
        private Vector2 _downPos;
        private Vector2 _curPos;
        private Camera _pressCamera;

        public void Init(TeamView view, string petId, ScrollRect scroll)
        {
            _view = view;
            _petId = petId;
            _scroll = scroll;
            _baseScale = transform.localScale;
        }

        private ScrollRect ResolveScroll()
        {
            if (_scroll == null) _scroll = GetComponentInParent<ScrollRect>();
            return _scroll;
        }

        private float ScrollThresholdPx()
        {
            // 按屏宽 3.2% 自适应防高 DPI 拇指微抖误判，同时保证桌面鼠标与真机灵敏跟手
            return Mathf.Max(22f, Screen.width * 0.032f);
        }

        private bool IsInsideCard(Vector2 screenPos, Camera cam)
        {
            return RectTransformUtility.RectangleContainsScreenPoint((RectTransform)transform, screenPos, cam);
        }

        private bool TryReadLivePointer(out Vector2 pos)
        {
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.fingerId == _pointerId)
                    {
                        pos = t.position;
                        return true;
                    }
                }
            }
            if (Input.GetMouseButton(0))
            {
                pos = (Vector2)Input.mousePosition;
                return true;
            }
            pos = _curPos;
            return false;
        }

        private void Update()
        {
            if (_draggingPet && _view != null)
            {
                if (TryReadLivePointer(out var dragLive))
                {
                    _curPos = dragLive;
                    _view.UpdatePetDrag(dragLive, _pressCamera);
                }
                return;
            }
            if (!_pressing || _passedToScroll || _view == null) return;
            if (TryReadLivePointer(out var live)) _curPos = live;

            float elapsed = Time.unscaledTime - _downTime;
            float dist = Vector2.Distance(_curPos, _downPos);
            if (dist >= ScrollThresholdPx() || !IsInsideCard(_curPos, _pressCamera))
            {
                // 已滑出按压微抖区：交由 OnDrag 处理滚动，不再触发原地抬起
                return;
            }

            // 0.06s~0.15s 细腻按压蓄力回弹微感，0.15s 到达瞬间立刻抬起拖影
            if (elapsed >= 0.06f && elapsed < HoldToDragSec)
            {
                float k = (elapsed - 0.06f) / (HoldToDragSec - 0.06f);
                transform.localScale = _baseScale * Mathf.Lerp(0.955f, 1.035f, k);
            }
            else if (elapsed >= HoldToDragSec)
            {
                StartPetDrag(_curPos, _pressCamera);
            }
        }

        public void OnPointerDown(PointerEventData e)
        {
            _pressing = true;
            _draggingPet = false;
            _passedToScroll = false;
            _pointerId = e.pointerId;
            _downTime = Time.unscaledTime;
            _downPos = _curPos = e.position;
            _pressCamera = e.pressEventCamera;
            transform.localScale = _baseScale * 0.955f;

            var sr = ResolveScroll();
            if (sr != null) sr.StopMovement();
        }

        public void OnPointerExit(PointerEventData e)
        {
            if (_draggingPet || _passedToScroll) return;
            // 不立即清空 _pressing，保证轻微越边后仍能无缝移交 ScrollRect
        }

        public void OnInitializePotentialDrag(PointerEventData e)
        {
            var sr = ResolveScroll();
            if (!_draggingPet && !_passedToScroll && sr != null)
            {
                sr.OnInitializePotentialDrag(e);
            }
        }

        public void OnBeginDrag(PointerEventData e)
        {
            _curPos = e.position;
            _pressCamera = e.pressEventCamera;
            if (_draggingPet || _passedToScroll || _view == null) return;

            float elapsed = Time.unscaledTime - _downTime;
            if (_pressing && elapsed >= HoldToDragSec && IsInsideCard(e.position, _pressCamera))
            {
                StartPetDrag(e.position, _pressCamera);
                return;
            }
            if (Vector2.Distance(e.position, _downPos) >= ScrollThresholdPx() || !IsInsideCard(e.position, _pressCamera))
            {
                HandToScroll(e);
            }
        }

        public void OnDrag(PointerEventData e)
        {
            _curPos = e.position;
            _pressCamera = e.pressEventCamera;
            if (_draggingPet)
            {
                _view?.UpdatePetDrag(e.position, e.pressEventCamera);
                return;
            }
            if (_passedToScroll)
            {
                var sr = ResolveScroll();
                if (sr != null) sr.OnDrag(e);
                return;
            }
            if (Vector2.Distance(e.position, _downPos) >= ScrollThresholdPx() || !IsInsideCard(e.position, _pressCamera))
            {
                HandToScroll(e);
            }
        }

        public void OnEndDrag(PointerEventData e)
        {
            if (_draggingPet)
            {
                _draggingPet = false;
                _pressing = false;
                transform.localScale = _baseScale;
                _view?.FinishPetDrag(e.position, e.pressEventCamera);
                return;
            }
            if (_passedToScroll)
            {
                var sr = ResolveScroll();
                if (sr != null) sr.OnEndDrag(e);
                _passedToScroll = false;
            }
        }

        public void OnPointerUp(PointerEventData e)
        {
            transform.localScale = _baseScale;
            if (_passedToScroll)
            {
                // 保持 _passedToScroll 直到随后同帧触发的 OnEndDrag 调用 sr.OnEndDrag(e)，确保滚动惯性与边界回弹完整生效
                _pressing = false;
                return;
            }
            bool wasPressing = _pressing;
            bool wasDragging = _draggingPet;
            _pressing = false;
            _draggingPet = false;

            if (wasDragging)
            {
                _view?.FinishPetDrag(e.position, e.pressEventCamera);
                return;
            }
            if (wasPressing && Vector2.Distance(e.position, _downPos) < ScrollThresholdPx())
            {
                _view?.OnTapCandidatePet(_petId);
            }
        }

        private void HandToScroll(PointerEventData e)
        {
            if (_passedToScroll) return;
            _passedToScroll = true;
            _pressing = false;
            transform.localScale = _baseScale;
            var sr = ResolveScroll();
            if (sr == null) return;
            sr.OnBeginDrag(e);
            sr.OnDrag(e);
        }

        private void StartPetDrag(Vector2 screenPos, Camera cam)
        {
            if (_draggingPet || _passedToScroll || _view == null) return;
            _draggingPet = true;
            _pressing = false;
            transform.localScale = _baseScale;
            _view.BeginPoolPetDrag(_petId, (RectTransform)transform, screenPos, cam);
        }

        private void OnDisable()
        {
            transform.localScale = _baseScale;
            if (_draggingPet)
            {
                _draggingPet = false;
                _view?.CancelPetDrag();
            }
            _pressing = false;
            _passedToScroll = false;
        }

        private void OnDestroy()
        {
            if (_draggingPet)
            {
                _draggingPet = false;
                _view?.CancelPetDrag();
            }
        }
    }

    /// <summary>
    /// 战前编队场景（全屏青玉通透构图 + 对标《宋江别慌张》业界顶级丝滑拖拽替换体验）：
    /// - 全屏等比 Cover 背景（scene_pet_pool.jpg），开放通透构图
    /// - 顶栏返回玉佩 + 「出战编队」名匾 + 下方关卡短名副标题
    /// - 单行半透敌情条（属性珠 + 无框圆敌人头像 + 敌名 + 血攻 + 克制/抵抗 + 波次翻页）
    /// - 开放式五槽透视舞台：中路队长金座略高、两侧石座浅下垂（dy=[12,6,0,6,12]）；队长技浮泡支持拖拽实时预览新队长技；
    /// - 业界顶级双通道换宠：
    ///   1) 下方候选池任意灵宠按住 0.15s 即丝滑抬起全身立绘拖影（下方列表压暗聚焦上方 5 台座），
    ///      阻尼跟手 + 速度微倾 + 磁吸落点高亮 + 双向替换胶囊徽章 + 落座弹性光波，直拖直换零跳滚；
    ///   2) 上方 5 台座支持互换站位 / 拖入中路晋升队长 / 下拖至候选区丝滑下阵；
    ///   3) 满员 5 只时轻点下方未上阵灵宠自动进入「点选替换态」，点击任意上方槽位一键替换！
    /// </summary>
    public sealed class TeamView : MonoBehaviour
    {
        private sealed class StageSlotVisual
        {
            public int TeamIdx;
            public bool IsLeader;
            public RectTransform SlotRt;
            public Image PedestalImg;
            public Image BodyImg;
            public RectTransform BodyHitRt;
            public float BodyBaseY;
            public Vector3 BaseScale = Vector3.one;
            public Image AuraImg;
            public RectTransform BadgeRt;
            public Image BadgeBg;
            public Image BadgeIcon;
            public Text BadgeTxt;
            public float CurScale = 1f;
            public float CurBodyAlpha = 1f;
            public float CurBodyDropY;
        }

        private IAppRouter _router;
        private string _stageId;
        private BattleLaunchContext _ctx;
        private int _waveIdx;
        private string _filterElement = "all";

        // 局部刷新宿主（换宠时保留候选池滚动位置，不整页销毁跳顶）
        private RectTransform _rootRt;
        private RectTransform _intelHost;
        private RectTransform _deckBarHost;
        private RectTransform _stageHost;
        private RectTransform _summaryHost;
        private RectTransform _poolHost;
        private RectTransform _ctaHost;
        private RectTransform _dragLayer;
        private RectTransform _skillBubbleLayer;
        private ScrollRect _poolScroll;

        // 从编队进入灵宠详情再返回时一次性恢复筛选与候选池滚动位置
        private static bool _hasPendingReturnScroll;
        private static string _pendingReturnFilter;
        private static float _pendingReturnScrollY;

        // 队伍属性总览条缓存引用（拖拽悬停 / 下拖时 0 GC 实时预览 +Δ/-Δ 与五行覆盖）
        private Text _summaryHpTxt;
        private Text _summaryAtkTxt;
        private Text _summaryRcvTxt;
        private readonly Dictionary<string, Image> _summaryCovOrbs = new Dictionary<string, Image>();
        private int _baseSummaryHp;
        private int _baseSummaryAtk;
        private int _baseSummaryRcv;
        private readonly HashSet<string> _baseSummaryCovered = new HashSet<string>();

        // 顶部队长技浮泡引用（拖拽悬停中央队长位时实时预览新队长技）
        private Image _leaderPlaqueBg;
        private Text _leaderPlaqueTitle;
        private Text _leaderPlaqueDesc;
        private string _defaultLeaderTitle = "";
        private string _defaultLeaderDesc = "";
        private string _previewedLeaderPetId;

        private readonly Dictionary<string, RectTransform> _poolCardRoots = new Dictionary<string, RectTransform>();
        private readonly Dictionary<string, GameObject> _poolVeils = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, GameObject> _poolDraggingMarks = new Dictionary<string, GameObject>();
        private readonly Dictionary<string, GameObject> _poolSelectedMarks = new Dictionary<string, GameObject>();
        private readonly Dictionary<int, StageSlotVisual> _stageSlots = new Dictionary<int, StageSlotVisual>();

        // ── 当前短按展开「灵宠战术决策卡」的灵宠 ID ──
        private string _inspectedPetId;

        // ── 统一丝滑拖拽引擎状态 ──
        private bool _dragActive;
        private string _dragPetId;
        private int _dragFromStageIdx = -1; // -1 = 来自下方候选池；0..4 = 来自上方出战位（仅台上拖下才激活下阵区）
        private int _dragSelfStageIdx = -1; // 当前被拖灵宠在编队中的自身槽位（即使从池中起手也能屏蔽自身槽位）
        private int _dragHoverSlot = -1;
        private bool _dragHoverRemoveZone;
        private float _dragTime;
        private Vector2 _dragStartLocal;
        private Vector2 _dragTargetLocal;
        private Vector2 _dragVisualLocal;
        private float _dragTiltDeg;
        private RectTransform _dragGhostRt;
        private CanvasGroup _dragGhostCg;
        private CanvasGroup _dragDimCg;
        private RectTransform _dragRemovePillRt;
        private CanvasGroup _dragRemovePillCg;
        private Coroutine _cancelAnimCo;

        // ── 满员轻点「点选替换态」 ──
        private string _tapReplacePetId;

        // ── 落座弹性欢庆动效 ──
        private int _landingSlotIdx = -1;
        private float _landingTimer;
        private Image _landingRingImg;

        private Coroutine _poolBuildCo;

        private void OnDisable()
        {
            CancelPetDrag();
            CancelTapReplaceMode();
            ClosePetDecisionSheet();
            StopCancelAnim();
        }

        private void OnDestroy()
        {
            StopPoolBuild();
            StopCancelAnim();
        }

        private void StopPoolBuild()
        {
            if (_poolBuildCo != null)
            {
                StopCoroutine(_poolBuildCo);
                _poolBuildCo = null;
            }
        }

        private void StopCancelAnim()
        {
            if (_cancelAnimCo != null)
            {
                StopCoroutine(_cancelAnimCo);
                _cancelAnimCo = null;
            }
        }

        public void Init(IAppRouter router, string stageId, BattleLaunchContext customBattle = null)
        {
            _router = router;
            _stageId = stageId;
            _ctx = customBattle ?? new BattleLaunchContext { Mode = "mainline", StageId = stageId };
            _waveIdx = 0;
            float? returnScrollY = null;
            if (_hasPendingReturnScroll)
            {
                _hasPendingReturnScroll = false;
                _filterElement = string.IsNullOrEmpty(_pendingReturnFilter) ? "all" : _pendingReturnFilter;
                returnScrollY = _pendingReturnScrollY;
            }
            else
            {
                _filterElement = "all";
            }
            BuildFullScene(preserveScroll: false, explicitRestoreY: returnScrollY);
            // 战场底图与后续波次敌人改在编队首屏全部入队后以 Prewarm 低优静默预热，绝不抢占编队立绘首屏带宽！
            var preStage = BalanceDatabase.Instance?.GetStage(_stageId);
            if (preStage != null) AssetLoader.PrewarmBattleStageAssets(preStage, AssetLoadPriority.Prewarm);
            // 若玩家刚进首页即极速点进编队，利用编队停留的黄金窗口无感补齐战斗 Shader / VFX / SDF 预热，确保点「开始战斗」零卡顿！
            StartCoroutine(PrewarmBattleReadyRoutine());
        }

        private IEnumerator PrewarmBattleReadyRoutine()
        {
            // 避让编队页首帧与第 1 帧（候选池续建与首屏立绘解码）
            yield return null;
            yield return null;
            if (this == null || !gameObject.activeInHierarchy) yield break;
            yield return StartCoroutine(UiSprites.PrewarmSceneShellRoutine());
            if (this == null || !gameObject.activeInHierarchy) yield break;
            yield return StartCoroutine(BattleMaterials.PrewarmAllRoutine(PortraitViewport.SceneLayer));
            if (this == null || !gameObject.activeInHierarchy) yield break;
            yield return StartCoroutine(FxUberPlayer.PrewarmResourcesRoutine());
        }

        public void Refresh() => BuildFullScene(preserveScroll: true);

        private void BuildFullScene(bool preserveScroll = true, float? explicitRestoreY = null)
        {
            float? restorePoolScrollY = explicitRestoreY ?? (preserveScroll ? UiKit.CaptureScrollY(_poolScroll) : null);
            _poolScroll = null;
            StopPoolBuild();
            StopCancelAnim();
            ResetDragStateImmediate();
            _tapReplacePetId = null;
            _inspectedPetId = null;

            _rootRt = (RectTransform)transform;
            UiKit.Stretch(_rootRt);
            UiKit.ClearChildren(_rootRt);
            _poolCardRoots.Clear();
            _poolVeils.Clear();
            _poolDraggingMarks.Clear();
            _poolSelectedMarks.Clear();
            _stageSlots.Clear();

            var db = BalanceDatabase.Instance;
            var stage = db.GetStage(_stageId) ?? (db.Root.Stages.Count > 0 ? db.Root.Stages[0] : null);
            if (stage == null) return;

            float topSafe = PortraitViewport.TopSafeInsetDesign;
            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            float screenH = PortraitViewport.TallScreen
                ? Mathf.Max(PortraitViewport.DesignH, PortraitViewport.DesignW * Screen.height / Mathf.Max(1f, Screen.width))
                : PortraitViewport.DesignH;

            // 1. 全屏等比 T0 翠竹仙庭莲台背景（1:1 复刻概念图）
            UiKit.CreateCoverBackground("Bg", _rootRt, "subpackages/pkg-scene/images/bg/scene_pet_pool.jpg");

            // 2. 2026 T0 轻奢无厚框顶栏：雕玉返回钮 + 暗玉鎏金细边「出战编队」标题胶囊 + 流金玻璃「一键配队」微钮
            float headerCenterY = topSafe + 66f;
            var topScrim = UiKit.CreateImage("HeaderScrim", _rootRt, UiTheme.Hex(0x07151C, 0.34f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerCenterY + 100f);

            UiKit.CreateBackButton(_rootRt, GoBack, headerCenterY);

            var headerPlaque = UiKit.CreateT0Panel("HeaderPlaque", _rootRt, UiKit.TeamPillObsidianGlassPath, raycast: false, targetW: 412f, targetH: 76f);
            UiKit.AddShadow(headerPlaque, new Color(0.01f, 0.05f, 0.07f, 0.54f), 0f, -6f);
            var hprt = UiKit.AnchorTop((RectTransform)headerPlaque.transform, headerCenterY - 38f, 412f, 76f);
            var hpLeftDia = UiKit.CreateText("DiaL", hprt, "◆", 30, UiTheme.Hex(0xFFE08C, 0.85f), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTopLeft((RectTransform)hpLeftDia.transform, 24f, 18f, 36f, 40f);
            var hpRightDia = UiKit.CreateText("DiaR", hprt, "◆", 30, UiTheme.Hex(0xFFE08C, 0.85f), TextAnchor.MiddleCenter, false, false);
            UiKit.AnchorTopRight((RectTransform)hpRightDia.transform, 24f, 18f, 36f, 40f);
            var hpTxt = UiKit.CreateText("Title", hprt, "出战编队", 40, UiTheme.Hex(0xFFF9E8), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorCenter((RectTransform)hpTxt.transform, 0f, 1f, 290f, 54f);
            UiKit.AddOutline(hpTxt, UiTheme.Hex(0x071C18, 0.96f), 2.2f);
            UiKit.AddShadow(hpTxt, new Color(0.01f, 0.06f, 0.06f, 0.56f), 0f, -2f);

            var autoTeamImg = UiKit.CreateT0Panel(
                "AutoTeamPresetBtn",
                _rootRt,
                UiKit.TeamPillGoldGlassPath,
                raycast: true,
                targetW: 188f,
                targetH: 62f);
            UiKit.AddShadow(autoTeamImg, new Color(0.02f, 0.06f, 0.08f, 0.48f), 0f, -4f);
            var atRt = UiKit.AnchorTopRight((RectTransform)autoTeamImg.transform, 20f, headerCenterY - 31f, 188f, 62f);
            var atTxt = UiKit.CreateText("L", atRt, "一键配队", 30, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)atTxt.transform, 10, 0, 10, 0);
            UiKit.AddOutline(atTxt, UiTheme.Hex(0x4A2606, 0.96f), 2.0f);
            var autoTeamBtn = autoTeamImg.gameObject.AddComponent<Button>();
            autoTeamBtn.targetGraphic = autoTeamImg;
            autoTeamBtn.transition = Selectable.Transition.None;
            autoTeamImg.gameObject.AddComponent<PressScaleFeedback>();
            autoTeamBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.76f);
                OpenTeamPresetSheet();
            });

            // 3. 极简通透 1:1 空间划分：
            //    - 顶中悬浮真美术雕花翠玉「波次敌属性珠横条」（点击展开完整敌情/5队切换/双队长协同/总属性战术卷轴！）
            //    - 上半紧凑翠竹白玉莲台（5 只巨幅灵宠稳立莲台上方并各带清晰五行属性微牌 + 队长悬空金冠！）
            //    - 下半青绿宣纸雕花灵宠托盘（4 列手绘品质卡框 + 底部压边翠玉「确认出战」主钮）
            float intelTop = headerCenterY + 62f;
            const float intelH = 72f;
            _intelHost = UiKit.CreateRect("IntelHost", _rootRt);
            UiKit.AnchorTop(_intelHost, intelTop, 1080f, intelH);

            _deckBarHost = null;
            _summaryHost = null;

            float trayTop = Mathf.Clamp(Mathf.Round(screenH * 0.448f), 886f, 1036f);
            float stageTop = intelTop + intelH + 4f;
            float stageH = Mathf.Max(480f, trayTop - stageTop);
            _stageHost = UiKit.CreateRect("StageHost", _rootRt);
            UiKit.AnchorTop(_stageHost, stageTop, 1080f, stageH);

            float trayBot = botSafe + 54f;
            _poolHost = UiKit.CreateRect("PoolHost", _rootRt);
            UiKit.Stretch(_poolHost, 0f, trayBot, 0f, trayTop);

            float ctaHostH = 120f + botSafe;
            _ctaHost = UiKit.CreateRect("CtaHost", _rootRt);
            UiKit.AnchorBottom(_ctaHost, 0f, 1080f, ctaHostH);

            // 拖拽浮层与战术决策/战术详情弹窗层
            _dragLayer = UiKit.CreateRect("DragLayer", _rootRt);
            UiKit.Stretch(_dragLayer);

            _skillBubbleLayer = UiKit.CreateRect("SkillBubbleLayer", _rootRt);
            UiKit.Stretch(_skillBubbleLayer);
            _skillBubbleLayer.gameObject.SetActive(false);

            RebuildEnemyIntel(stage);
            RebuildStage();
            // GameBootstrap.ReplaceActiveView 已推进本场景加载代际，禁止此处二次 BeginSceneLoadEpoch 误将敌方与 5 宠舞台立绘降级！
            RebuildCandidatePool(preserveScroll: false, explicitRestoreY: restorePoolScrollY, resetLoadEpoch: false);
            RebuildCta(stage);

            if (_ctx.Mode == "mainline")
            {
                var pd = PlayerData.Instance;
                var els = new List<string>();
                for (int i = 0; i < pd.Team.Count; i++)
                {
                    var p = db.GetPet(pd.Team[i]);
                    if (p != null) els.Add(p.Element);
                }
                GuideOverlays.TryShowTeamOrbCoach(_rootRt, stage, els);
            }
        }

        private void RefreshAfterTeamMutation(int landedSlotIdx = -1)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var stage = db.GetStage(_stageId) ?? (db.Root.Stages.Count > 0 ? db.Root.Stages[0] : null);
            if (stage != null) RebuildEnemyIntel(stage);
            RebuildStage();
            // 就地切换候选格绿罩（按需惰性创建），不重建 ScrollRect 保持滚动位置零抖动
            foreach (var kv in _poolCardRoots)
            {
                bool inTeam = pd.IsInTeam(kv.Key);
                if (inTeam)
                {
                    var veilGo = EnsurePoolVeil(kv.Key);
                    if (veilGo != null && !veilGo.activeSelf) veilGo.SetActive(true);
                }
                else if (_poolVeils.TryGetValue(kv.Key, out var veilGo) && veilGo != null && veilGo.activeSelf)
                {
                    veilGo.SetActive(false);
                }
            }
            ClearAllPoolDraggingMarks();
            if (stage != null) RebuildCta(stage);

            if (landedSlotIdx >= 0)
            {
                TriggerSlotLandingJuice(landedSlotIdx);
            }
        }

        private GameObject EnsurePoolVeil(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return null;
            if (_poolVeils.TryGetValue(petId, out var existing) && existing != null) return existing;
            if (!_poolCardRoots.TryGetValue(petId, out var crt) || crt == null) return null;
            var veil = UiKit.CreateRoundedPanel("Veil", crt, new Color(0.03f, 0.12f, 0.11f, 0.42f), UiTheme.Hex(0x5EF2C2), 15, 2.8f, raycast: false);
            var vrt = UiKit.Stretch((RectTransform)veil.transform);
            // 垫在品级纹章、克制牌、星级、等级与右下职业/属性双圆徽之下，仅柔和压暗立绘底面并点亮翠玉细边，确保 Lv 与徽章始终锐利鲜明！
            var rimTf = crt.Find("GlassRarityRim");
            if (rimTf != null) veil.transform.SetSiblingIndex(rimTf.GetSiblingIndex() + 1);
            var tagPill = UiKit.CreatePill("DeployedPill", vrt, UiTheme.Hex(0x0A2D28, 0.96f), UiTheme.Hex(0x64F5C6, 0.96f), 1.8f, raycast: false);
            var trt = UiKit.AnchorBottom((RectTransform)tagPill.transform, 84f, 124f, 36f);
            var tagTxt = UiKit.CreateText("T", trt, "已上阵", 30, UiTheme.Hex(0xB8FFEA), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tagTxt.transform, 6, 0, 6, 0);
            UiKit.AddOutline(tagTxt, UiTheme.Hex(0x041B16, 0.96f), 1.6f);
            veil.gameObject.SetActive(false);
            _poolVeils[petId] = veil.gameObject;
            return veil.gameObject;
        }

        private GameObject EnsurePoolSelectedMark(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return null;
            if (_poolSelectedMarks.TryGetValue(petId, out var existing) && existing != null) return existing;
            if (!_poolCardRoots.TryGetValue(petId, out var crt) || crt == null) return null;
            var selMark = UiKit.CreateRoundedPanel("SelectedMark", crt, new Color(1f, 0.90f, 0.52f, 0.12f), UiTheme.Hex(0xFFE88C), 15, 3.0f, raycast: false);
            UiKit.Stretch((RectTransform)selMark.transform);
            selMark.gameObject.SetActive(false);
            _poolSelectedMarks[petId] = selMark.gameObject;
            return selMark.gameObject;
        }

        private GameObject EnsurePoolDraggingMark(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return null;
            if (_poolDraggingMarks.TryGetValue(petId, out var existing) && existing != null) return existing;
            if (!_poolCardRoots.TryGetValue(petId, out var crt) || crt == null) return null;
            var dragMark = UiKit.CreateRoundedPanel("DragMark", crt, new Color(0.04f, 0.09f, 0.13f, 0.52f), UiTheme.Hex(0xFFE07A), 15, 3.0f, raycast: false);
            UiKit.Stretch((RectTransform)dragMark.transform);
            dragMark.gameObject.SetActive(false);
            _poolDraggingMarks[petId] = dragMark.gameObject;
            return dragMark.gameObject;
        }

        private void ClearAllPoolDraggingMarks()
        {
            foreach (var kv in _poolDraggingMarks)
            {
                if (kv.Value != null) kv.Value.SetActive(false);
            }
        }

        private void SetSelectedPoolMark(string petId)
        {
            foreach (var kv in _poolSelectedMarks)
            {
                if (kv.Value != null) kv.Value.SetActive(!string.IsNullOrEmpty(petId) && kv.Key == petId);
            }
            if (!string.IsNullOrEmpty(petId))
            {
                var mark = EnsurePoolSelectedMark(petId);
                if (mark != null) mark.SetActive(true);
            }
        }

        private EnemyDef ResolveCurrentWaveEnemy()
        {
            var db = BalanceDatabase.Instance;
            var stage = db?.GetStage(_stageId) ?? (db != null && db.Root.Stages.Count > 0 ? db.Root.Stages[0] : null);
            if (stage == null || stage.Waves == null || stage.Waves.Count == 0) return null;
            int idx = Mathf.Clamp(_waveIdx, 0, stage.Waves.Count - 1);
            return stage.Waves[idx]?.Def;
        }

        private void OnWaveSwitched(StageDef stage)
        {
            RebuildEnemyIntel(stage);
            RebuildStage();
            RebuildCandidatePool(preserveScroll: true, resetLoadEpoch: false);
            if (!string.IsNullOrEmpty(_inspectedPetId)) OpenPetDecisionSheet(_inspectedPetId);
        }

        // ═══════════ 1. 顶部极简青玉半透敌属性珠胶囊（1:1 复刻概念图 · 点击展开完整战术卷轴！） ═══════════

        private void RebuildEnemyIntel(StageDef stage)
        {
            if (_intelHost == null || stage == null) return;
            UiKit.ClearChildren(_intelHost);
            var db = BalanceDatabase.Instance;
            int totalWaves = Mathf.Max(1, stage.Waves.Count);
            _waveIdx = Mathf.Clamp(_waveIdx, 0, totalWaves - 1);

            // 收集全部波次敌属性珠 + 全关推荐克制属性珠
            var waveEls = new List<string>();
            var recEls = new List<string>();
            for (int w = 0; w < totalWaves; w++)
            {
                string el = stage.Waves[w]?.Def?.Element;
                if (string.IsNullOrEmpty(el)) continue;
                waveEls.Add(el);
                string ctr = db.CounterElementOf(el);
                if (!string.IsNullOrEmpty(ctr) && !recEls.Contains(ctr)) recEls.Add(ctr);
            }

            string shortStage = _ctx.Mode == "tower"
                ? $"{_ctx.TowerFloor}层"
                : (_ctx.Mode == "descent"
                    ? "魔神"
                    : (_ctx.Mode == "realm"
                        ? "秘境"
                        : $"{stage.Chapter}-{stage.Index}"));

            int showWaves = Math.Min(waveEls.Count, 3);
            int showRecs = Math.Min(recEls.Count, 2);
            float pillW = Mathf.Clamp(300f + showWaves * 42f + showRecs * 42f, 512f, 676f);
            const float pillH = 62f;

            // 2026 T0 暗玉流光玻璃胶囊（鎏金纤细高光边，清透高级无厚框！）
            var pill = UiKit.CreateT0Panel("EnemyIntelOrbPill", _intelHost, UiKit.TeamPillObsidianGlassPath, raycast: true, targetW: pillW, targetH: pillH);
            UiKit.AddShadow(pill, new Color(0.01f, 0.06f, 0.08f, 0.48f), 0f, -4f);
            var prt = UiKit.AnchorTop((RectTransform)pill.transform, 4f, pillW, pillH);

            var btn = pill.gameObject.AddComponent<Button>();
            btn.targetGraphic = pill;
            btn.transition = Selectable.Transition.None;
            pill.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.76f);
                ShowBattleTacticsModal(stage);
            });

            // 左：简洁关卡编号
            float cursorX = 24f;
            var stTxt = UiKit.CreateText("StageShort", prt, shortStage, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)stTxt.transform, cursorX, 10f, 82f, 42f);
            UiKit.AddOutline(stTxt, UiTheme.Hex(0x061918, 0.94f), 1.8f);
            cursorX += 84f;

            // 中左：波次敌方属性珠圆排
            for (int i = 0; i < showWaves; i++)
            {
                var orb = UiKit.CreateSpriteImage($"WOrb_{i}", prt, AssetLoader.OrbImagePath(waveEls[i]), preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)orb.transform, cursorX, 12f, 38f, 38f);
                cursorX += 42f;
            }

            // 中右：克制推荐属性珠（翠玉亮环）
            if (showRecs > 0)
            {
                cursorX += 4f;
                var arrowTxt = UiKit.CreateText("CtrArrow", prt, "克", 30, UiTheme.Hex(0x98FFE0), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTopLeft((RectTransform)arrowTxt.transform, cursorX, 10f, 36f, 42f);
                UiKit.AddOutline(arrowTxt, UiTheme.Hex(0x061918, 0.94f), 1.8f);
                cursorX += 38f;
                for (int i = 0; i < showRecs; i++)
                {
                    var glow = UiKit.CreateImage($"RecGlow_{i}", prt, new Color(0.38f, 0.96f, 0.74f, 0.48f));
                    glow.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorTopLeft((RectTransform)glow.transform, cursorX - 6f, 6f, 50f, 50f);
                    var rOrb = UiKit.CreateSpriteImage($"RecOrb_{i}", prt, AssetLoader.OrbImagePath(recEls[i]), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)rOrb.transform, cursorX, 12f, 38f, 38f);
                    cursorX += 42f;
                }
            }

            // 右：战术详情入口提示
            var moreTxt = UiKit.CreateText("TacticsCue", prt, "战术 ›", 30, UiTheme.Hex(0xF0FFF8), TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)moreTxt.transform, 24f, 10f, 102f, 42f);
            UiKit.AddOutline(moreTxt, UiTheme.Hex(0x061918, 0.94f), 1.8f);
        }

        /// <summary>编队完整战术卷轴弹窗（点击顶中敌属性珠胶囊展开：全波次敌情 + 5 套自建编队切换 + 双队长流派乘算 + 队伍总属性，主屏零杂乱、战术零缺失！）。</summary>
        private void ShowBattleTacticsModal(StageDef stage)
        {
            if (_skillBubbleLayer == null || stage == null) return;
            CancelPetDrag();
            CancelTapReplaceMode();
            _inspectedPetId = null;
            SetSelectedPoolMark(null);

            UiKit.ClearChildren(_skillBubbleLayer);
            _skillBubbleLayer.gameObject.SetActive(true);

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            int totalWaves = Mathf.Max(1, stage.Waves.Count);
            _waveIdx = Mathf.Clamp(_waveIdx, 0, totalWaves - 1);
            var enemy = stage.Waves[_waveIdx].Def;
            var stats = Formulas.EnemyStatsForStage(enemy, stage, db);
            string counterEl = db.CounterElementOf(enemy.Element);
            string resistEl = db.ResistedElementOf(enemy.Element);

            var mask = UiKit.CreateImage("TacticsMask", _skillBubbleLayer, UiTheme.Hex(0x051014, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = ClosePetDecisionSheet;

            const float modalW = 980f;
            const float modalH = 1120f;
            var scroll = UiKit.CreateT0Panel("TacticsScroll", _skillBubbleLayer, UiKit.TeamRosterGlassDockPath, raycast: true, targetW: modalW, targetH: modalH);
            UiKit.AddShadow(scroll, new Color(0f, 0.04f, 0.06f, 0.66f), 0f, -14f);
            var brt = UiKit.AnchorCenter((RectTransform)scroll.transform, 0f, 0f, modalW, modalH);

            var modalTitle = UiKit.CreateText("TacticsPlaque", brt, "战前战术总览", 40, UiTheme.Hex(0xFFF6D6), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)modalTitle.transform, 28f, 520f, 54f);
            UiKit.AddOutline(modalTitle, UiTheme.Hex(0x07181C, 0.96f), 2.0f);

            var closeB = UiKit.CreateCloseButton(brt, ClosePetDecisionSheet);
            UiKit.AnchorTopRight((RectTransform)closeB.transform, 18f, 16f, 80f, 80f);

            const float padX = 44f;
            float innerW = modalW - padX * 2f; // 892
            float curY = 96f;

            // 1. 全关波次与推荐克制摘要
            var recNames = new List<string>();
            for (int w = 0; w < totalWaves; w++)
            {
                string el = stage.Waves[w]?.Def?.Element;
                if (string.IsNullOrEmpty(el)) continue;
                string ctrName = BalanceDatabase.ElementName(db.CounterElementOf(el));
                if (!string.IsNullOrEmpty(ctrName) && !recNames.Contains(ctrName)) recNames.Add(ctrName);
            }
            string stageTitle = !string.IsNullOrEmpty(stage.DisplayLabel) ? stage.DisplayLabel : $"{stage.Chapter}-{stage.Index} {stage.Name}";
            string recSummary = recNames.Count > 0
                ? $"{stageTitle} · {totalWaves}波 · 全关推荐克制：{string.Join("/", recNames)}"
                : stageTitle;
            var recTxt = UiKit.CreateText("RecSummary", brt, recSummary, 30, UiTheme.Hex(0xB8F5E6), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)recTxt.transform, curY, innerW, 42f);
            curY += 52f;

            // 2. 当前波次敌情详情卡 + 多波次切换胶囊（WaveTab_）
            var enemyCard = UiKit.CreateRoundedPanel("EnemyIntel", brt, UiTheme.Hex(0x0D242E, 0.94f), UiTheme.Hex(0x52888E, 0.66f), 18, 1.8f, raycast: false);
            var ecrt = UiKit.AnchorTop((RectTransform)enemyCard.transform, curY, innerW, 156f);

            var elOrb = UiKit.CreateSpriteImage("ElOrb", ecrt, AssetLoader.OrbImagePath(enemy.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)elOrb.transform, 22f, 22f, 44f, 44f);

            var maskGo = new GameObject("AvMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(ecrt, false);
            maskGo.GetComponent<Image>().sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 96);
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.AnchorTopLeft((RectTransform)maskGo.transform, 74f, 16f, 68f, 68f);
            var eArt = UiKit.CreateSpriteImage("Art", maskGo.transform, AssetLoader.EnemyImagePath(enemy.Id, enemy.Image), preserveAspect: true);
            UiKit.Stretch((RectTransform)eArt.transform);

            string eName = enemy.Name ?? "妖兽";
            var nm = UiKit.CreateText("Name", ecrt, eName, 32, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 152f, 18f, 280f, 44f);

            var statLine = UiKit.CreateText("StatLine", ecrt, $"血 {stats.Hp}   攻 {stats.Atk}   克制:{BalanceDatabase.ElementName(counterEl)}   抵抗:{BalanceDatabase.ElementName(resistEl)}", 30, UiTheme.Hex(0xBCEEE4), TextAnchor.MiddleLeft, false, false);
            UiKit.AnchorBottomLeft((RectTransform)statLine.transform, 24f, 20f, innerW - 48f, 42f);

            if (totalWaves >= 2)
            {
                int showTabs = Math.Min(totalWaves, 4);
                float tabW = 92f;
                float tabGap = 8f;
                for (int w = 0; w < showTabs; w++)
                {
                    int wIdx = w;
                    bool isCur = wIdx == _waveIdx;
                    string wEl = stage.Waves[wIdx]?.Def?.Element ?? enemy.Element;
                    var wp = UiKit.CreatePill($"WaveTab_{wIdx}", ecrt,
                        isCur ? UiTheme.Hex(0x164C44, 0.98f) : UiTheme.Hex(0x0D202A, 0.90f),
                        isCur ? UiTheme.Hex(0xFFE078, 0.98f) : UiTheme.Hex(0x527882, 0.72f),
                        isCur ? 2.2f : 1.4f, raycast: true);
                    float rightOff = 20f + (showTabs - 1 - wIdx) * (tabW + tabGap);
                    var wprt = UiKit.AnchorTopRight((RectTransform)wp.transform, rightOff, 18f, tabW, 56f);
                    var wLbl = UiKit.CreateText("WLbl", wprt, $"{wIdx + 1}波", 30, isCur ? UiTheme.Hex(0xFFF6D2) : UiTheme.Hex(0xBDD4D8), TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)wLbl.transform, 8f, 8f, 48f, 40f);
                    var wOrb = UiKit.CreateSpriteImage("WOrb", wprt, AssetLoader.OrbImagePath(wEl), preserveAspect: true);
                    UiKit.AnchorTopRight((RectTransform)wOrb.transform, 6f, 12f, 30f, 30f);

                    var wBtn = wp.gameObject.AddComponent<Button>();
                    wBtn.targetGraphic = wp;
                    wBtn.transition = Selectable.Transition.None;
                    wp.gameObject.AddComponent<PressScaleFeedback>();
                    wBtn.onClick.AddListener(() =>
                    {
                        if (_waveIdx == wIdx) return;
                        _waveIdx = wIdx;
                        OnWaveSwitched(stage);
                        ShowBattleTacticsModal(stage);
                    });
                }
            }
            curY += 174f;

            // 3. 五套自建编队快速切换（RebuildDeckSwitcher）
            var deckHdr = UiKit.CreateText("DeckHdr", brt, "◆  五套快捷编队（含独立灵印记忆）", 30, UiTheme.Hex(0xF6DE9A), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)deckHdr.transform, padX, curY, innerW, 40f);
            curY += 46f;

            _deckBarHost = UiKit.CreateRect("DeckBarHost", brt);
            UiKit.AnchorTop(_deckBarHost, curY, innerW, 64f);
            RebuildDeckSwitcher();
            curY += 80f;

            // 4. 双队长流派乘算卡
            var team = pd.Team;
            if (team.Count > 0)
            {
                var mainDef = db.GetPet(team[0]);
                var assist = pd.ActiveFriendAssist;
                PetDef coDef = null;
                bool coFromAssist = false;
                if (assist != null && assist.IsValid(db))
                {
                    coDef = db.GetPet(assist.PetId);
                    coFromAssist = coDef != null;
                }
                else if (team.Count >= 2)
                {
                    coDef = db.GetPet(team[team.Count - 1]);
                }
                var mainProf = LeaderArchetypeEngine.ResolveProfile(mainDef);
                var coProf = LeaderArchetypeEngine.ResolveProfile(coDef);
                BuildDualLeaderPlaqueCopy(mainProf, coProf, coFromAssist, out _defaultLeaderTitle, out _defaultLeaderDesc);

                var leaderBox = UiKit.CreateRoundedPanel("LeaderPlaque", brt, UiTheme.Hex(0x0D242E, 0.94f), UiTheme.Hex(0xD8B464, 0.62f), 18, 1.8f, raycast: false);
                var lbrt = UiKit.AnchorTop((RectTransform)leaderBox.transform, curY, innerW, 122f);
                var lTitle = UiKit.CreateText("R1", lbrt, _defaultLeaderTitle, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)lTitle.transform, 16f, innerW - 36f, 42f);
                FitSingleLineWidth(lTitle, innerW - 36f);
                var lDesc = UiKit.CreateText("R2", lbrt, _defaultLeaderDesc, 30, UiTheme.Hex(0x98F8DA), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lDesc.transform, 16f, innerW - 36f, 42f);
                FitSingleLineWidth(lDesc, innerW - 36f);
                curY += 140f;
            }

            // 5. 队伍总属性 + 五行覆盖
            _summaryHost = UiKit.CreateRect("SummaryHost", brt);
            UiKit.AnchorTop(_summaryHost, curY, innerW, 92f);
            RebuildSummary();

            // 底部 2026 翡翠流光玻璃关闭钮
            var okBtn = UiKit.CreateGlassJadeCtaButton("CloseTacticsBtn", brt, "知道了", null, ClosePetDecisionSheet, targetW: 360f, targetH: 86f, withSheen: false);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 42f, 360f, 86f);
        }

        // ═══════════ 1B. 五套自建编队槽位切换条（在战术卷轴中呈现，零主屏杂乱！） ═══════════

        private void RebuildDeckSwitcher()
        {
            if (_deckBarHost == null) return;
            UiKit.ClearChildren(_deckBarHost);
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            int activeIdx = pd.ActiveTeamDeckIndex;

            const int count = PlayerData.TeamDeckCount;
            float hostW = _deckBarHost.sizeDelta.x > 100f ? _deckBarHost.sizeDelta.x : 876f;
            const float gap = 10f;
            float btnW = Mathf.Floor((hostW - gap * (count - 1)) / count);
            float totalW = count * btnW + (count - 1) * gap;
            float startX = (hostW - totalW) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                int deckIdx = i;
                bool active = deckIdx == activeIdx;
                var deck = pd.GetTeamDeck(deckIdx);
                string leadId = deck != null && deck.Team != null && deck.Team.Count > 0 ? deck.Team[0] : null;
                var leadPet = !string.IsNullOrEmpty(leadId) ? db.GetPet(leadId) : null;

                Color bg = active ? UiTheme.Hex(0x164E48, 0.98f) : UiTheme.Hex(0x0A1C24, 0.88f);
                Color border = active ? UiTheme.Hex(0xFFE078, 0.98f) : UiTheme.Hex(0x527A82, 0.62f);
                var pill = UiKit.CreatePill($"DeckSlot_{i}", _deckBarHost, bg, border, active ? 2.4f : 1.6f);
                var prt = UiKit.AnchorTopLeft((RectTransform)pill.transform, startX + i * (btnW + gap), 4f, btnW, 56f);

                if (leadPet != null)
                {
                    var orb = UiKit.CreateSpriteImage("Orb", prt, AssetLoader.OrbImagePath(leadPet.Element), preserveAspect: true);
                    orb.color = active ? Color.white : new Color(0.86f, 0.90f, 0.92f, 0.82f);
                    UiKit.AnchorCenter((RectTransform)orb.transform, -48f, 0f, 28f, 28f);
                }

                string label = pd.GetTeamDeckName(deckIdx);
                var txt = UiKit.CreateText("Lbl", prt, label, 30,
                    active ? UiTheme.Hex(0xFFF6D2) : UiTheme.Hex(0xB8D2D4),
                    TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorCenter((RectTransform)txt.transform, leadPet != null ? 14f : 0f, 0f, btnW - 44f, 44f);
                if (active) UiKit.AddOutline(txt, UiTheme.Hex(0x082220), 1.6f);

                pill.raycastTarget = true;
                var btn = pill.gameObject.AddComponent<Button>();
                btn.targetGraphic = pill;
                btn.transition = Selectable.Transition.None;
                pill.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (deckIdx == pd.ActiveTeamDeckIndex) return;
                    CancelTapReplaceMode();
                    if (pd.SwitchTeamDeck(deckIdx))
                    {
                        AudioManager.PlayTeamEquip();
                        PlatformService.VibrateShort("light");
                        int assistCnt = pd.SnapshotPetAssistsForBattle().Count;
                        string sub = assistCnt > 0 ? $" · 已恢复 {assistCnt} 枚灵印" : "";
                        UiKit.ShowToast($"已切换至【{pd.GetTeamDeckName(deckIdx)}】{sub}");
                        ClosePetDecisionSheet();
                        RefreshAfterTeamMutation();
                    }
                });
            }
        }

        // ═══════════ 2. 开放式翠竹莲台 5 宠巨幅半月阵（1:1 复刻概念图：直立玉莲、零黑字铭牌、队长金冠！） ═══════════

        private void RebuildStage()
        {
            UiKit.ClearChildren(_stageHost);
            _stageSlots.Clear();
            _leaderPlaqueBg = null;
            _leaderPlaqueTitle = null;
            _leaderPlaqueDesc = null;
            _previewedLeaderPetId = null;

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var team = pd.Team;
            float stageH = _stageHost.sizeDelta.y > 100f ? _stageHost.sizeDelta.y : 720f;

            // 1:1 复刻概念图：5 只巨幅灵宠上移稳立于白玉金环莲台中心半月阵，每只脚前清晰佩戴雕花五行属性徽章（克制时金翠流光！）
            // 绘制顺序：后排左/右 [1, 2] -> 前侧翼左/右 [3, 4] -> 中路前锋主队长 [0]
            float backY = Mathf.Round(stageH * 0.365f);
            float flankY = Mathf.Round(stageH * 0.215f);
            float leaderY = Mathf.Round(stageH * 0.128f);

            var slotDefs = new (int teamIdx, float x, float yFromBottom, float targetVisualH, float hitW, bool isLeader)[]
            {
                (1, -184f, backY,   240f, 152f, false),
                (2,  184f, backY,   240f, 152f, false),
                (3, -348f, flankY,  254f, 152f, false),
                (4,  348f, flankY,  254f, 152f, false),
                (0,    0f, leaderY, 280f, 172f, true),
            };
            string curWaveEnemyEl = ResolveCurrentWaveEnemy()?.Element;

            int coLeaderSlotIdx = pd.ActiveFriendAssist == null && team.Count >= 2 ? team.Count - 1 : -1;
            var mainCrownSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_main.png");
            var coCrownSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/badge_crown_co.png");

            for (int k = 0; k < slotDefs.Length; k++)
            {
                var sd = slotDefs[k];
                bool filled = sd.teamIdx < team.Count;
                string petId = filled ? team[sd.teamIdx] : null;
                var pet = filled ? db.GetPet(petId) : null;

                var slot = UiKit.CreateRect($"Slot_{sd.teamIdx}", _stageHost);
                UiKit.AnchorBottom(slot, sd.yFromBottom, sd.hitW, sd.targetVisualH + 74f, sd.x);

                // 拖拽/替换高亮柔光底层（常态隐藏，拖拽时 0ms 零 GC 激活）
                var auraImg = UiKit.CreateImage("DragAura", slot, new Color(1f, 0.88f, 0.50f, 0f), raycast: false);
                auraImg.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorBottom((RectTransform)auraImg.transform, -28f, sd.targetVisualH + 56f, sd.targetVisualH + 56f);
                auraImg.gameObject.SetActive(false);

                var vis = new StageSlotVisual
                {
                    TeamIdx = sd.teamIdx,
                    IsLeader = sd.isLeader,
                    SlotRt = slot,
                    PedestalImg = null,
                    AuraImg = auraImg,
                    BaseScale = Vector3.one,
                    CurScale = 1f,
                    CurBodyAlpha = 1f,
                };

                if (filled && pet != null)
                {
                    int star = pd.PetStar(pet.Id);
                    string skin = pd.EffectiveSkinOf(pet.Id);
                    string showcasePath = AssetLoader.PetShowcasePath(pet.Id, star, skin);
                    LivingRigCatalog.ResolveShowcaseVerticalBounds(pet.Id, skin, showcasePath, out float vMin, out float vMax);
                    float visibleSpan = Mathf.Clamp(vMax - vMin, 0.48f, 0.96f);
                    float artSz = Mathf.Clamp(sd.targetVisualH / visibleSpan, sd.targetVisualH * 1.04f, sd.isLeader ? 420f : 370f);
                    float footOffset = Mathf.Clamp(vMin, 0f, 0.32f) * artSz;
                    float bodyY = 10f - footOffset;

                    // 柔和莲台接地影 + 五行光晕（脚底稳踏白玉莲花台，克制时泛出灵光！）
                    var stageVerdict = TeamDecisionHelper.EvaluateCounter(pet.Element, curWaveEnemyEl, db);
                    Color elGlowCol = UiTheme.ElementColor(pet.Element);
                    var elFootAura = UiKit.CreateImage("ElemFootAura", slot, new Color(elGlowCol.r, elGlowCol.g, elGlowCol.b, stageVerdict.IsCounter ? 0.42f : 0.24f), raycast: false);
                    elFootAura.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorBottom((RectTransform)elFootAura.transform, -14f, sd.targetVisualH * 0.78f, 52f);

                    var pedShadow = UiKit.CreateImage("PedShadow", slot, new Color(0.03f, 0.11f, 0.11f, 0.44f), raycast: false);
                    pedShadow.sprite = UiSprites.GroundShadowOval();
                    UiKit.AnchorBottom((RectTransform)pedShadow.transform, 2f, sd.targetVisualH * 0.62f, 28f);

                    // 脚前轻奢玻璃五行属性徽章（纤细鎏金/暗玉玻璃胶囊，坐落于 y=-30 脚底正前方，零压身、零老气厚框！）
                    string elCn = BalanceDatabase.ElementName(pet.Element);
                    string elemBadgeLabel = stageVerdict.IsCounter ? $"{elCn}·克" : elCn;
                    float ebW = stageVerdict.IsCounter ? 152f : 108f;
                    const float ebH = 42f;
                    var ebBg = UiKit.CreateT0Panel(
                        "StageElemBadge",
                        slot,
                        stageVerdict.IsCounter ? UiKit.TeamPillGoldGlassPath : UiKit.TeamPillObsidianGlassPath,
                        raycast: false,
                        targetW: ebW,
                        targetH: ebH);
                    UiKit.AddShadow(ebBg, new Color(0.01f, 0.06f, 0.08f, 0.50f), 0f, -3f);
                    var ebrt = UiKit.AnchorBottom((RectTransform)ebBg.transform, -30f, ebW, ebH);

                    var ebOrb = UiKit.CreateSpriteImage("Orb", ebrt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true, raycast: false);
                    UiKit.AnchorTopLeft((RectTransform)ebOrb.transform, 10f, 5f, 32f, 32f);
                    var ebTxt = UiKit.CreateText(
                        "El",
                        ebrt,
                        elemBadgeLabel,
                        30,
                        stageVerdict.IsCounter ? UiTheme.Hex(0xFFFDF4) : UiTheme.Hex(0xEEFFF8),
                        TextAnchor.MiddleLeft,
                        false,
                        true);
                    UiKit.AnchorTopLeft((RectTransform)ebTxt.transform, 46f, 1f, ebW - 52f, 40f);
                    UiKit.AddOutline(ebTxt, stageVerdict.IsCounter ? UiTheme.Hex(0x4A2606, 0.96f) : UiTheme.Hex(0x06201A, 0.96f), 1.8f);

                    // 精确无重叠触摸区（宽 hitW，高 targetVisualH*0.86），立绘 Body 按视觉等高归一化居中放大无裁切展示！
                    var hit = UiKit.CreateImage("PetHit", slot, new Color(0, 0, 0, 0), raycast: true);
                    var hrt = UiKit.AnchorBottom((RectTransform)hit.transform, 8f, sd.hitW, sd.targetVisualH * 0.86f);

                    var stageCachedAv = AssetLoader.TryGetCachedSprite(AssetLoader.PetAvatarPath(pet.Id, star, skin));
                    var body = UiKit.CreateSpriteImage(
                        "Body",
                        hrt,
                        showcasePath,
                        preserveAspect: true,
                        placeholderSprite: stageCachedAv,
                        fadeInSec: 0.12f,
                        priority: AssetLoadPriority.Immediate);
                    var bodyRt = (RectTransform)body.transform;
                    bodyRt.anchorMin = bodyRt.anchorMax = new Vector2(0.5f, 0f);
                    bodyRt.pivot = new Vector2(0.5f, 0f);
                    bodyRt.sizeDelta = new Vector2(artSz, artSz);
                    bodyRt.anchoredPosition = new Vector2(0f, bodyY - 8f);
                    vis.BodyImg = body;
                    vis.BodyHitRt = hrt;
                    vis.BodyBaseY = 8f;

                    var inter = hit.gameObject.AddComponent<TeamSlotInteractor>();
                    inter.TeamIndex = sd.teamIdx;
                    inter.PetId = pet.Id;
                    inter.OnTapSlot = OnTapStageSlot;
                    inter.OnLongPressPet = (pid, _) => OpenPetDecisionSheet(pid);
                    inter.OnBeginSlotDrag = HandleBeginStageDrag;
                    inter.OnSlotDrag = HandleStageDrag;
                    inter.OnEndSlotDrag = HandleEndStageDrag;

                    // 1:1 复刻概念图：中路主队长头顶悬空发光金色皇冠（零厚重文字条！）
                    var slotArch = LeaderArchetypeEngine.ResolveProfile(pet);
                    bool slot7x6 = slotArch != null && slotArch.Enables7x6Board;
                    float visualHeadY = Mathf.Clamp(10f + (vMax - vMin) * artSz, sd.targetVisualH * 0.85f, sd.targetVisualH + 22f);

                    if (sd.isLeader)
                    {
                        var crownGlow = UiKit.CreateImage("CrownGlow", slot, new Color(1f, 0.88f, 0.42f, 0.52f), raycast: false);
                        crownGlow.sprite = UiSprites.SoftRadialAura();
                        UiKit.AnchorBottom((RectTransform)crownGlow.transform, visualHeadY - 12f, 118f, 100f);

                        if (mainCrownSp != null)
                        {
                            var crownIc = UiKit.CreateImage("LeaderCrown", slot, Color.white, raycast: false);
                            crownIc.sprite = mainCrownSp;
                            crownIc.preserveAspect = true;
                            UiKit.AnchorBottom((RectTransform)crownIc.transform, visualHeadY + 4f, 68f, 58f);
                        }
                        if (slot7x6)
                        {
                            var pill76 = UiKit.CreateT0Panel("LeaderRibbon", slot, UiKit.TeamPillObsidianGlassPath, raycast: false, tint: new Color(0.68f, 0.96f, 1f, 1f), targetW: 196f, targetH: 42f);
                            var rrt = UiKit.AnchorBottom((RectTransform)pill76.transform, visualHeadY + 62f, 196f, 42f);
                            var rTxt = UiKit.CreateText("L", rrt, "主队长·7×6", 30, UiTheme.Hex(0xEAFBFF), TextAnchor.MiddleCenter, false, true);
                            UiKit.Stretch((RectTransform)rTxt.transform, 10, 0, 10, 0);
                            UiKit.AddOutline(rTxt, UiTheme.Hex(0x062030, 0.95f), 1.8f);
                        }
                    }
                    else if (sd.teamIdx == coLeaderSlotIdx && slot7x6)
                    {
                        var coPill = UiKit.CreateT0Panel("CoLeaderRibbon", slot, UiKit.TeamPillObsidianGlassPath, raycast: false, tint: new Color(0.68f, 0.96f, 1f, 1f), targetW: 198f, targetH: 42f);
                        var rrt = UiKit.AnchorBottom((RectTransform)coPill.transform, visualHeadY + 6f, 198f, 42f);
                        if (coCrownSp != null)
                        {
                            var crIc = UiKit.CreateImage("CrownIc", rrt, Color.white);
                            crIc.sprite = coCrownSp;
                            crIc.preserveAspect = true;
                            UiKit.AnchorTopLeft((RectTransform)crIc.transform, 12f, 8f, 28f, 28f);
                        }
                        var rTxt = UiKit.CreateText("L", rrt, "副队长·7×6", 30, UiTheme.Hex(0xEAFBFF), TextAnchor.MiddleCenter, false, true);
                        UiKit.Stretch((RectTransform)rTxt.transform, coCrownSp != null ? 36f : 10f, 0, 10, 0);
                        UiKit.AddOutline(rTxt, UiTheme.Hex(0x062030, 0.95f), 1.8f);
                    }
                }
                else
                {
                    var emptyRing = UiKit.CreateImage("EmptyRing", slot, new Color(0.75f, 0.95f, 0.88f, 0.36f), raycast: false);
                    emptyRing.sprite = UiSprites.SoftRadialAura();
                    UiKit.AnchorBottom((RectTransform)emptyRing.transform, 2f, 148f, 46f);

                    var emptyHit = UiKit.CreateImage("EmptyHit", slot, new Color(0, 0, 0, 0), raycast: true);
                    var ehrt = UiKit.AnchorBottom((RectTransform)emptyHit.transform, 18f, 140f, 140f);
                    var plus = UiKit.CreateText("Plus", ehrt, "+", 64, new Color(1f, 0.96f, 0.88f, 0.82f), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)plus.transform);
                    UiKit.AddOutline(plus, UiTheme.Hex(0x102826, 0.90f), 2.4f);
                    var b = emptyHit.gameObject.AddComponent<Button>();
                    b.targetGraphic = emptyHit;
                    b.transition = Selectable.Transition.None;
                    int capIdx = sd.teamIdx;
                    b.onClick.AddListener(() => OnTapEmptyStageSlot(capIdx));
                }

                // 拖拽 / 点选替换状态指示徽章（常态隐藏；拖拽时浮现于灵宠肩部）
                var badgeBg = UiKit.CreateImage("SwapBadge", slot, Color.white, raycast: false);
                badgeBg.sprite = UiSprites.Pill(UiTheme.Hex(0x0E222C, 0.94f), UiTheme.ChampagneGold, 2.2f);
                badgeBg.type = Image.Type.Sliced;
                var brt = UiKit.AnchorBottom((RectTransform)badgeBg.transform, sd.targetVisualH * 0.72f, 58f, 52f);
                var bIcon = UiKit.CreateImage("SwapIc", brt, Color.white, raycast: false);
                bIcon.sprite = UiSprites.SwapArrowsIcon();
                bIcon.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)bIcon.transform, 0f, 0f, 34f, 34f);
                var bTxt = UiKit.CreateText("SwapTxt", brt, "", 30, UiTheme.Hex(0x0A2418), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bTxt.transform, 8, 2, 8, 2);
                bTxt.gameObject.SetActive(false);
                badgeBg.gameObject.SetActive(false);

                vis.BadgeRt = brt;
                vis.BadgeBg = badgeBg;
                vis.BadgeIcon = bIcon;
                vis.BadgeTxt = bTxt;

                _stageSlots[sd.teamIdx] = vis;
            }
        }

        // ═══════════ 2.5 业界顶级统一丝滑拖拽替换引擎（候选池↔台座 + 台座↔台座 + 下拖下阵） ═══════════

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

            // 1) 落座弹性光波动画
            if (_landingSlotIdx >= 0 && _landingTimer > 0f)
            {
                _landingTimer = Mathf.Max(0f, _landingTimer - dt);
                float p = 1f - (_landingTimer / 0.30f);
                if (_stageSlots.TryGetValue(_landingSlotIdx, out var sv) && sv.BodyHitRt != null)
                {
                    float s = p < 0.45f
                        ? Mathf.Lerp(0.82f, 1.11f, EaseOutCubic(p / 0.45f))
                        : Mathf.Lerp(1.11f, 1.00f, EaseOutCubic((p - 0.45f) / 0.55f));
                    sv.BodyHitRt.localScale = Vector3.one * s;
                }
                if (_landingRingImg != null)
                {
                    float rp = Mathf.Clamp01(p * 1.15f);
                    _landingRingImg.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.62f, 1.48f, EaseOutCubic(rp));
                    _landingRingImg.color = new Color(0.56f, 0.98f, 0.80f, (1f - rp) * 0.85f);
                }
                if (_landingTimer <= 0f)
                {
                    if (_stageSlots.TryGetValue(_landingSlotIdx, out var svEnd) && svEnd.BodyHitRt != null)
                        svEnd.BodyHitRt.localScale = Vector3.one;
                    if (_landingRingImg != null)
                    {
                        Destroy(_landingRingImg.gameObject);
                        _landingRingImg = null;
                    }
                    _landingSlotIdx = -1;
                }
            }

            // 2) 拖拽进行中 / 点选替换态：每帧 60fps 阻尼跟手、速度微倾、台座呼吸光效（零 GC）
            bool inGuideVisual = _dragActive || !string.IsNullOrEmpty(_tapReplacePetId);
            if (!inGuideVisual) return;

            _dragTime += dt;
            if (_dragDimCg != null && _dragDimCg.alpha < 1f)
            {
                _dragDimCg.alpha = Mathf.MoveTowards(_dragDimCg.alpha, 1f, dt * 8.5f);
            }

            if (_dragActive && _dragGhostRt != null)
            {
                float followK = 1f - Mathf.Exp(-32f * dt);
                Vector2 prev = _dragVisualLocal;
                _dragVisualLocal = Vector2.Lerp(_dragVisualLocal, _dragTargetLocal, followK);
                _dragGhostRt.anchoredPosition = _dragVisualLocal;

                float vx = dt > 0.0001f ? (_dragVisualLocal.x - prev.x) / dt : 0f;
                float wantTilt = Mathf.Clamp(-vx * 0.0065f, -8.5f, 8.5f);
                _dragTiltDeg = Mathf.Lerp(_dragTiltDeg, wantTilt, 1f - Mathf.Exp(-18f * dt));
                _dragGhostRt.localRotation = Quaternion.Euler(0f, 0f, _dragTiltDeg);

                // 0.16s 弹性起手抬起缩放
                float liftT = Mathf.Clamp01(_dragTime / 0.16f);
                float liftScale = liftT < 0.6f
                    ? Mathf.Lerp(0.76f, 1.11f, EaseOutCubic(liftT / 0.6f))
                    : Mathf.Lerp(1.11f, 1.03f, EaseOutCubic((liftT - 0.6f) / 0.4f));
                if (_dragHoverRemoveZone) liftScale *= 0.90f;
                _dragGhostRt.localScale = Vector3.one * liftScale;
            }

            if (_dragRemovePillCg != null)
            {
                float targetA = _dragActive && _dragFromStageIdx >= 0 && _dragHoverRemoveZone ? 1f : 0f;
                _dragRemovePillCg.alpha = Mathf.MoveTowards(_dragRemovePillCg.alpha, targetA, dt * 10f);
                if (_dragRemovePillRt != null)
                {
                    float bob = Mathf.Sin(_dragTime * 7f) * 4f;
                    _dragRemovePillRt.anchoredPosition = new Vector2(0f, -26f + bob);
                }
            }

            // 5 个台座呼吸光圈 + 弹性放大 + 原宠优雅让位
            float lerpK = 1f - Mathf.Exp(-18f * dt);
            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.SlotRt == null) continue;
                bool isSource = _dragActive && _dragSelfStageIdx == sv.TeamIdx;
                bool isHot = _dragActive && _dragHoverSlot == sv.TeamIdx;

                float wantScale = isHot ? 1.09f : (isSource ? 0.97f : 1.02f);
                sv.CurScale = Mathf.Lerp(sv.CurScale, wantScale, lerpK);
                sv.SlotRt.localScale = sv.BaseScale * sv.CurScale;

                if (sv.AuraImg != null && sv.AuraImg.gameObject.activeSelf)
                {
                    float pulse = 0.5f + 0.5f * Mathf.Sin(_dragTime * 5.2f + sv.TeamIdx * 0.7f);
                    if (isHot)
                    {
                        sv.AuraImg.color = new Color(0.42f, 0.96f, 0.76f, 0.64f + 0.22f * pulse);
                        sv.AuraImg.rectTransform.localScale = Vector3.one * (1.08f + 0.08f * pulse);
                    }
                    else if (!isSource)
                    {
                        sv.AuraImg.color = new Color(1.00f, 0.87f, 0.48f, 0.28f + 0.18f * pulse);
                        sv.AuraImg.rectTransform.localScale = Vector3.one * (0.96f + 0.05f * pulse);
                    }
                    else
                    {
                        sv.AuraImg.color = new Color(1f, 0.9f, 0.6f, 0.12f);
                    }
                }

                if (sv.BodyImg != null)
                {
                    float wantAlpha = isSource ? 0.28f : (isHot ? 0.44f : 1f);
                    sv.CurBodyAlpha = Mathf.Lerp(sv.CurBodyAlpha, wantAlpha, lerpK);
                    sv.BodyImg.color = isHot
                        ? new Color(0.88f, 1f, 0.94f, sv.CurBodyAlpha)
                        : new Color(1f, 1f, 1f, sv.CurBodyAlpha);
                }

                if (sv.BodyHitRt != null)
                {
                    float wantDrop = isHot ? -12f : 0f;
                    sv.CurBodyDropY = Mathf.Lerp(sv.CurBodyDropY, wantDrop, lerpK);
                    var ap = sv.BodyHitRt.anchoredPosition;
                    ap.y = sv.BodyBaseY + sv.CurBodyDropY;
                    sv.BodyHitRt.anchoredPosition = ap;
                }
            }
        }

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Mathf.Clamp01(t);
            return 1f - inv * inv * inv;
        }

        private static int FindPetTeamIndex(IReadOnlyList<string> team, string petId)
        {
            if (team == null || string.IsNullOrEmpty(petId)) return -1;
            for (int i = 0; i < team.Count; i++)
            {
                if (team[i] == petId) return i;
            }
            return -1;
        }

        /// <summary>由候选灵宠格长按 0.15s 触发：丝滑抬起全身立绘，聚焦上方 5 台座。</summary>
        public void BeginPoolPetDrag(string petId, RectTransform sourceCellRt, Vector2 screenPos, Camera cam)
        {
            if (string.IsNullOrEmpty(petId)) return;
            CancelTapReplaceMode();
            BeginUnifiedDrag(petId, fromStageIdx: -1, sourceCellRt, screenPos, cam);
        }

        private void HandleBeginStageDrag(int teamIdx, PointerEventData eventData)
        {
            var pd = PlayerData.Instance;
            if (teamIdx < 0 || teamIdx >= pd.Team.Count) return;
            CancelTapReplaceMode();
            string petId = pd.Team[teamIdx];
            RectTransform srcRt = _stageSlots.TryGetValue(teamIdx, out var sv) ? sv.BodyHitRt : null;
            BeginUnifiedDrag(petId, fromStageIdx: teamIdx, srcRt, eventData.position, eventData.pressEventCamera);
        }

        private void HandleStageDrag(PointerEventData eventData)
        {
            UpdatePetDrag(eventData.position, eventData.pressEventCamera);
        }

        private void HandleEndStageDrag(int teamIdx, PointerEventData eventData)
        {
            FinishPetDrag(eventData.position, eventData.pressEventCamera);
        }

        private void BeginUnifiedDrag(string petId, int fromStageIdx, RectTransform sourceRt, Vector2 screenPos, Camera cam)
        {
            StopCancelAnim();
            ClosePetDecisionSheet();

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var pet = db.GetPet(petId);
            if (pet == null) return;

            _dragActive = true;
            _dragPetId = petId;
            _dragFromStageIdx = fromStageIdx;
            _dragSelfStageIdx = fromStageIdx >= 0 ? fromStageIdx : FindPetTeamIndex(pd.Team, petId);
            _dragHoverSlot = -1;
            _dragHoverRemoveZone = false;
            _dragTime = 0f;
            _dragTiltDeg = 0f;

            AudioManager.PlayUiClick(0.68f);
            PlatformService.VibrateShort("light");

            // 原候选格显示「拖拽中」暗态标记（按需惰性创建）
            ClearAllPoolDraggingMarks();
            if (fromStageIdx < 0)
            {
                var mark = EnsurePoolDraggingMark(petId);
                if (mark != null) mark.SetActive(true);
            }

            // 1) 构建拖拽浮层：下方暗幕（只盖属性总览条以下候选区，上方 5 台座与属性总览全亮！）+ 悬浮立绘拖影
            UiKit.ClearChildren(_dragLayer);
            BuildDimBelowStage(interactiveCancel: false, replacePetId: null, showRemovePill: fromStageIdx >= 0);

            int star = pd.PetStar(petId);
            int lv = pd.PetLevel(petId);
            string skin = pd.EffectiveSkinOf(petId);
            Color elCol = UiTheme.ElementColor(pet.Element);

            var ghost = UiKit.CreateRect("DragGhost", _dragLayer);
            ghost.sizeDelta = new Vector2(236f, 260f);
            _dragGhostCg = ghost.gameObject.AddComponent<CanvasGroup>();
            _dragGhostCg.blocksRaycasts = false;
            _dragGhostRt = ghost;

            // 脚底接地阴影 + 元素柔光灵韵
            var sh = UiKit.CreateImage("Shadow", ghost, new Color(1f, 1f, 1f, 0.52f), raycast: false);
            sh.sprite = UiSprites.GroundShadowOval();
            UiKit.AnchorCenter((RectTransform)sh.transform, 0f, -86f, 156f, 44f);

            var aura = UiKit.CreateImage("Aura", ghost, new Color(elCol.r, elCol.g, elCol.b, 0.34f), raycast: false);
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)aura.transform, 0f, 8f, 250f, 250f);

            // 高清全身立绘：若全身立绘尚未在缓存中，0ms 先用已热缓存的头像保底并高优异步升级，彻底零白块零闪烁
            string showcasePath = AssetLoader.PetShowcasePath(petId, star, skin);
            string avatarPath = AssetLoader.PetAvatarPath(petId, star, skin);
            var artImg = UiKit.CreateImage("Art", ghost, Color.white, raycast: false);
            artImg.preserveAspect = true;
            UiKit.AnchorCenter((RectTransform)artImg.transform, 0f, 16f, 218f, 218f);

            var syncShowcase = AssetLoader.LoadSpriteSync(showcasePath);
            if (syncShowcase != null)
            {
                artImg.sprite = syncShowcase;
            }
            else
            {
                var syncAv = AssetLoader.LoadSpriteSync(avatarPath);
                artImg.sprite = syncAv != null ? syncAv : UiSprites.TransparentSprite;
                AssetLoader.LoadSpriteAsync(showcasePath, sp =>
                {
                    if (artImg != null && sp != null) artImg.sprite = sp;
                }, battleScoped: false, highPriority: true);
            }

            // 脚下精致鎏金名牌（属性珠 + 名称 + 等级）
            var namePill = UiKit.CreatePill("NamePill", ghost, UiTheme.Hex(0x0E222C, 0.94f), UiTheme.ChampagneGold, 2.2f, raycast: false);
            var nrt = UiKit.AnchorCenter((RectTransform)namePill.transform, 0f, -104f, 234f, 48f);
            var orb = UiKit.CreateSpriteImage("Orb", nrt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 10f, 7f, 34f, 34f);
            string dispName = pet.Name ?? "";
            if (dispName.Length > 4) dispName = dispName.Substring(0, 4);
            var nTxt = UiKit.CreateText("Nm", nrt, $"{dispName} Lv.{lv}", 30, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nTxt.transform, 48f, 4f, 178f, 40f);

            // 坐标初始化（指尖上方 +56px 避开拇指遮挡）
            Vector2 local = ScreenToDragLayer(screenPos, cam);
            _dragStartLocal = sourceRt != null ? WorldToDragLayer(sourceRt.position, cam) : local;
            _dragTargetLocal = local + new Vector2(0f, 56f);
            _dragVisualLocal = Vector2.Lerp(_dragStartLocal, _dragTargetLocal, 0.55f);
            _dragGhostRt.anchoredPosition = _dragVisualLocal;
            _dragGhostRt.localScale = Vector3.one * 0.78f;

            // 2) 点亮上方 5 个台座光环与双向替换徽章
            ActivateStageDropIndicators(forPetId: petId, selfStageIdx: _dragSelfStageIdx, hoveredSlot: -1);

            // 3) 立即做一次首帧命中评估
            UpdatePetDrag(screenPos, cam);
        }

        public void UpdatePetDrag(Vector2 screenPos, Camera cam)
        {
            if (!_dragActive || _dragGhostRt == null) return;
            Vector2 local = ScreenToDragLayer(screenPos, cam);
            _dragTargetLocal = local + new Vector2(0f, 56f);

            int best = FindBestStageDropSlot(screenPos, cam);
            bool inRemove = _dragFromStageIdx >= 0 && best < 0 && IsInPoolRemoveZone(screenPos, cam);

            if (best != _dragHoverSlot || inRemove != _dragHoverRemoveZone)
            {
                bool slotChanged = best != _dragHoverSlot;
                _dragHoverSlot = best;
                _dragHoverRemoveZone = inRemove;

                if (slotChanged && best >= 0)
                {
                    AudioManager.PlayUiClick(0.32f);
                    PlatformService.VibrateShort("light");
                }
                RefreshStageDropBadges(_dragPetId, _dragSelfStageIdx, _dragHoverSlot);
                int coSlotPreview = PlayerData.Instance.ActiveFriendAssist == null && PlayerData.Instance.Team.Count >= 2
                    ? PlayerData.Instance.Team.Count - 1 : -1;
                bool previewLeader = _dragHoverSlot == 0 || (_dragHoverSlot >= 0 && _dragHoverSlot == coSlotPreview);
                UpdateLeaderSkillLivePreview(previewLeader ? _dragPetId : null);
                UpdateSummaryLivePreview();
            }
        }

        public void FinishPetDrag(Vector2 screenPos, Camera cam)
        {
            if (!_dragActive) return;

            string petId = _dragPetId;
            int fromStage = _dragFromStageIdx;
            int targetSlot = FindBestStageDropSlot(screenPos, cam);
            bool dropToRemove = fromStage >= 0 && targetSlot < 0 && IsInPoolRemoveZone(screenPos, cam);

            _dragActive = false;
            _dragPetId = null;
            _dragFromStageIdx = -1;
            _dragSelfStageIdx = -1;
            _dragHoverSlot = -1;
            _dragHoverRemoveZone = false;
            UpdateLeaderSkillLivePreview(null);
            ApplySummaryPreview(null);
            DeactivateStageDropIndicators();
            ClearAllPoolDraggingMarks();

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // 情况 A：从上方台座拖回下方候选池 → 丝滑下阵
            if (dropToRemove)
            {
                UiKit.ClearChildren(_dragLayer);
                ResetDragVisualRefs();
                if (pd.RemoveFromTeam(petId))
                {
                    AudioManager.PlayUiBack(0.75f);
                    PlatformService.VibrateShort("light");
                    var pet = db.GetPet(petId);
                    if (pet != null) UiKit.ShowToast($"已卸下 · {pet.Name}");
                    RefreshAfterTeamMutation();
                }
                else
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("队伍至少保留 1 只灵宠");
                    RebuildStage();
                }
                return;
            }

            // 情况 B：落到上方 5 个台座之一 → 原位替换 / 上阵 / 互换站位 / 晋升队长
            if (targetSlot >= 0)
            {
                var res = pd.PlacePetAtTeamSlot(petId, targetSlot);
                UiKit.ClearChildren(_dragLayer);
                ResetDragVisualRefs();

                if (res.Changed)
                {
                    AudioManager.PlayTeamEquip();
                    PlatformService.VibrateShort("light");
                    var pet = db.GetPet(petId);
                    if (pet != null) AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.TeamEquip);
                    string pName = pet?.Name ?? "灵宠";
                    if (res.LeaderChanged)
                    {
                        var leader = pd.Team.Count > 0 ? db.GetPet(pd.Team[0]) : pet;
                        UiKit.ShowToast($"更换队长 · {leader?.Name ?? pName}");
                    }
                    else if (res.Kind == PlayerData.TeamPlaceKind.Replaced)
                    {
                        UiKit.ShowToast($"替换上阵 · {pName}");
                    }
                    else if (res.Kind == PlayerData.TeamPlaceKind.Added)
                    {
                        UiKit.ShowToast($"上阵成功 · {pName}");
                    }
                    else if (res.Kind == PlayerData.TeamPlaceKind.Swapped)
                    {
                        UiKit.ShowToast($"调整站位 · {pName}");
                    }
                    RefreshAfterTeamMutation(res.TargetSlot);
                    return;
                }
            }

            // 情况 C：松手在空白处 → 丝滑弹性回弹淡出，绝不生硬闪烁
            StartCancelSpringBack();
        }

        public void CancelPetDrag()
        {
            if (!_dragActive) return;
            _dragActive = false;
            _dragPetId = null;
            _dragFromStageIdx = -1;
            _dragSelfStageIdx = -1;
            _dragHoverSlot = -1;
            _dragHoverRemoveZone = false;
            UpdateLeaderSkillLivePreview(null);
            ApplySummaryPreview(null);
            DeactivateStageDropIndicators();
            ClearAllPoolDraggingMarks();
            ResetDragVisualRefs();
            if (_dragLayer != null) UiKit.ClearChildren(_dragLayer);
        }

        private void ResetDragStateImmediate()
        {
            _dragActive = false;
            _dragPetId = null;
            _dragFromStageIdx = -1;
            _dragSelfStageIdx = -1;
            _dragHoverSlot = -1;
            _dragHoverRemoveZone = false;
            _landingSlotIdx = -1;
            _landingTimer = 0f;
            ResetDragVisualRefs();
        }

        private void ResetDragVisualRefs()
        {
            _dragGhostRt = null;
            _dragGhostCg = null;
            _dragDimCg = null;
            _dragRemovePillRt = null;
            _dragRemovePillCg = null;
        }

        private void StartCancelSpringBack()
        {
            StopCancelAnim();
            if (_dragGhostRt == null)
            {
                if (_dragLayer != null) UiKit.ClearChildren(_dragLayer);
                ResetDragVisualRefs();
                return;
            }
            _cancelAnimCo = StartCoroutine(CancelSpringBackRoutine());
        }

        private IEnumerator CancelSpringBackRoutine()
        {
            const float dur = 0.14f;
            float t = 0f;
            Vector2 fromPos = _dragGhostRt != null ? _dragGhostRt.anchoredPosition : Vector2.zero;
            Vector3 fromScale = _dragGhostRt != null ? _dragGhostRt.localScale : Vector3.one;
            float dimStart = _dragDimCg != null ? _dragDimCg.alpha : 0f;

            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = EaseOutCubic(t / dur);
                if (_dragGhostRt != null)
                {
                    _dragGhostRt.anchoredPosition = Vector2.Lerp(fromPos, _dragStartLocal, k);
                    _dragGhostRt.localScale = Vector3.Lerp(fromScale, Vector3.one * 0.68f, k);
                    _dragGhostRt.localRotation = Quaternion.Lerp(_dragGhostRt.localRotation, Quaternion.identity, k);
                }
                if (_dragGhostCg != null) _dragGhostCg.alpha = 1f - k;
                if (_dragDimCg != null) _dragDimCg.alpha = dimStart * (1f - k);
                yield return null;
            }

            if (_dragLayer != null) UiKit.ClearChildren(_dragLayer);
            ResetDragVisualRefs();
            _cancelAnimCo = null;
        }

        /// <summary>在 _dragLayer 中只压暗队伍属性总览条下方候选区，上方敌情 + 5 个台座 + 属性总览全亮通透。</summary>
        private void BuildDimBelowStage(bool interactiveCancel, string replacePetId, bool showRemovePill)
        {
            var anchorHost = _summaryHost != null ? _summaryHost : _stageHost;
            if (_dragLayer == null || anchorHost == null) return;

            var corners = new Vector3[4];
            anchorHost.GetWorldCorners(corners); // 0=左下, 1=左上, 2=右上, 3=右下
            Vector2 belowTopLocal = WorldToDragLayer(corners[0], null);
            float bottomEdge = _dragLayer.rect.yMin;
            float dimH = Mathf.Max(0f, (belowTopLocal.y - 2f) - bottomEdge);

            var dimHolder = UiKit.CreateRect("DimBelowStage", _dragLayer);
            dimHolder.anchorMin = new Vector2(0f, 0f);
            dimHolder.anchorMax = new Vector2(1f, 0f);
            dimHolder.pivot = new Vector2(0.5f, 0f);
            dimHolder.sizeDelta = new Vector2(0f, dimH);
            dimHolder.anchoredPosition = Vector2.zero;
            _dragDimCg = dimHolder.gameObject.AddComponent<CanvasGroup>();
            _dragDimCg.alpha = 0f;
            _dragDimCg.blocksRaycasts = interactiveCancel;

            // 顶部 44px 柔羽化边缘（pivot=(0.5,1) 贴齐 dimHolder 顶边 y=0 后纵向翻转，向上平滑渐隐，零断层）
            var feather = UiKit.CreateImage("DimFeather", dimHolder, UiTheme.Hex(0x061018, 0.66f), raycast: false);
            feather.sprite = UiSprites.TopDownFadeGradient();
            var frt = UiKit.AnchorTop((RectTransform)feather.transform, 0f, PortraitViewport.DesignW + 40f, 44f);
            frt.localScale = new Vector3(1f, -1f, 1f);

            var body = UiKit.CreateImage("DimFill", dimHolder, UiTheme.Hex(0x061018, 0.66f), raycast: interactiveCancel);
            UiKit.Stretch((RectTransform)body.transform);
            if (interactiveCancel)
            {
                body.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = CancelTapReplaceMode;
            }

            if (!string.IsNullOrEmpty(replacePetId))
            {
                var db = BalanceDatabase.Instance;
                var pd = PlayerData.Instance;
                var rp = db.GetPet(replacePetId);
                if (rp != null)
                {
                    int lv = pd.PetLevel(replacePetId);
                    int star = pd.PetStar(replacePetId);
                    string skin = pd.EffectiveSkinOf(replacePetId);
                    var verdict = TeamDecisionHelper.EvaluateCounter(rp.Element, ResolveCurrentWaveEnemy()?.Element, db);

                    var card = UiKit.CreateRoundedPanel("ReplaceIncomingCard", dimHolder, UiTheme.Hex(0x0E2430, 0.97f), UiTheme.ChampagneGold, 22, 2.6f, raycast: true);
                    var cr = UiKit.AnchorTop((RectTransform)card.transform, 24f, 960f, 124f);

                    var av = UiKit.CreateSpriteImage("Av", cr, AssetLoader.PetAvatarPath(rp.Id, star, skin), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)av.transform, 18f, 14f, 96f, 96f);

                    var orb = UiKit.CreateSpriteImage("Orb", cr, AssetLoader.OrbImagePath(rp.Element), preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)orb.transform, 124f, 20f, 32f, 32f);

                    var title = UiKit.CreateText("Title", cr, $"点击上方台座替换为「{rp.Name}」Lv.{lv}", 32, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)title.transform, 164f, 14f, 570f, 42f);

                    string sub = verdict.IsCounter
                        ? $"{verdict.DetailLabel} · 替换后立刻生效"
                        : $"主动技：{SkillEngine.SkillForPet(rp, star, lv, db)?.Name ?? "专属技能"} · 可按住直拖";
                    var subTxt = UiKit.CreateText("Sub", cr, sub, 30, verdict.IsCounter ? UiTheme.Hex(0x88F5D0) : UiTheme.Hex(0xC6DCE2), TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)subTxt.transform, 124f, 64f, 610f, 40f);

                    var cancelPill = UiKit.CreateButton("CancelTapReplace", cr, "取消替换", UiTheme.Hex(0x28404E, 0.98f), UiTheme.Hex(0xF6EFE0), 30,
                        CancelTapReplaceMode, cornerRadius: 24, addLabelOutline: false);
                    UiKit.AnchorTopRight((RectTransform)cancelPill.transform, 18f, 28f, 186f, 68f);
                }
            }

            if (showRemovePill)
            {
                var rem = UiKit.CreatePill("RemoveZonePill", dimHolder, UiTheme.Hex(0x8E2924, 0.96f), UiTheme.Hex(0xFFB89E), 2.4f, raycast: false);
                _dragRemovePillRt = UiKit.AnchorTop((RectTransform)rem.transform, 26f, 420f, 64f);
                _dragRemovePillCg = rem.gameObject.AddComponent<CanvasGroup>();
                _dragRemovePillCg.alpha = 0f;
                _dragRemovePillCg.blocksRaycasts = false;
                var rTxt = UiKit.CreateText("RemTxt", _dragRemovePillRt, "↓ 松手卸下灵宠", 30, UiTheme.Hex(0xFFF5EA), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)rTxt.transform, 14, 4, 14, 4);
            }
        }

        private void ActivateStageDropIndicators(string forPetId, int selfStageIdx, int hoveredSlot)
        {
            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.AuraImg != null) sv.AuraImg.gameObject.SetActive(true);
                if (sv.BadgeRt != null) sv.BadgeRt.gameObject.SetActive(selfStageIdx != sv.TeamIdx);
            }
            RefreshStageDropBadges(forPetId, selfStageIdx, hoveredSlot);
        }

        private void RefreshStageDropBadges(string forPetId, int selfStageIdx, int hoveredSlot)
        {
            var pd = PlayerData.Instance;
            int teamCount = pd.Team.Count;
            bool petAlreadyInTeam = !string.IsNullOrEmpty(forPetId) && pd.IsInTeam(forPetId);

            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.BadgeRt == null || sv.BadgeBg == null) continue;

                bool isSelf = selfStageIdx == sv.TeamIdx;
                sv.BadgeRt.gameObject.SetActive(!isSelf);
                if (isSelf) continue;

                bool isHot = hoveredSlot == sv.TeamIdx;
                bool isEmpty = sv.TeamIdx >= teamCount;

                if (isHot)
                {
                    string lbl;
                    if (isEmpty) lbl = petAlreadyInTeam ? "换位" : "上阵";
                    else if (sv.IsLeader) lbl = petAlreadyInTeam ? "升队长" : "换队长";
                    else lbl = petAlreadyInTeam ? "换位" : "替换";

                    sv.BadgeBg.sprite = UiSprites.Pill(UiTheme.Hex(0x28B87E, 0.98f), UiTheme.Hex(0xE8FFF2), 2.6f);
                    sv.BadgeRt.sizeDelta = new Vector2(126f, 48f);
                    if (sv.BadgeIcon != null) sv.BadgeIcon.gameObject.SetActive(false);
                    if (sv.BadgeTxt != null)
                    {
                        sv.BadgeTxt.gameObject.SetActive(true);
                        sv.BadgeTxt.text = lbl;
                        sv.BadgeTxt.color = UiTheme.Hex(0xFFFFFF);
                    }
                }
                else if (isEmpty)
                {
                    sv.BadgeBg.sprite = UiSprites.Pill(UiTheme.Hex(0x165A46, 0.92f), UiTheme.Hex(0x7CECC4), 2.2f);
                    sv.BadgeRt.sizeDelta = new Vector2(94f, 44f);
                    if (sv.BadgeIcon != null) sv.BadgeIcon.gameObject.SetActive(false);
                    if (sv.BadgeTxt != null)
                    {
                        sv.BadgeTxt.gameObject.SetActive(true);
                        sv.BadgeTxt.text = "+ 上阵";
                        sv.BadgeTxt.color = UiTheme.Hex(0xD8FFF0);
                    }
                }
                else
                {
                    sv.BadgeBg.sprite = UiSprites.Pill(UiTheme.Hex(0x0E222C, 0.92f), UiTheme.ChampagneGold, 2.2f);
                    sv.BadgeRt.sizeDelta = new Vector2(56f, 52f);
                    if (sv.BadgeIcon != null)
                    {
                        sv.BadgeIcon.gameObject.SetActive(true);
                        sv.BadgeIcon.color = UiTheme.Hex(0xFFEBC0);
                    }
                    if (sv.BadgeTxt != null) sv.BadgeTxt.gameObject.SetActive(false);
                }
            }
        }

        private void DeactivateStageDropIndicators()
        {
            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.SlotRt != null) sv.SlotRt.localScale = sv.BaseScale;
                sv.CurScale = 1f;
                sv.CurBodyAlpha = 1f;
                sv.CurBodyDropY = 0f;
                if (sv.AuraImg != null) sv.AuraImg.gameObject.SetActive(false);
                if (sv.BadgeRt != null) sv.BadgeRt.gameObject.SetActive(false);
                if (sv.BodyImg != null) sv.BodyImg.color = Color.white;
                if (sv.BodyHitRt != null)
                {
                    var ap = sv.BodyHitRt.anchoredPosition;
                    ap.y = sv.BodyBaseY;
                    sv.BodyHitRt.anchoredPosition = ap;
                }
            }
        }

        private static void BuildDualLeaderPlaqueCopy(
            LeaderArchetypeProfile main,
            LeaderArchetypeProfile co,
            bool coFromAssist,
            out string title,
            out string desc)
        {
            double peak = LeaderArchetypeEngine.EstimateDualLeaderPeakMultiplier(main, co);
            bool has7x6 = (main?.Enables7x6Board ?? false) || (co?.Enables7x6Board ?? false);
            string mainName = main != null ? main.Title : "未设";
            string coName = co != null ? co.Title : "未设";
            string who7x6 = null;
            if ((main?.Enables7x6Board ?? false) && (co?.Enables7x6Board ?? false))
                who7x6 = main.PetName == co.PetName ? main.PetName : $"{main.PetName}/{co.PetName}";
            else if (main?.Enables7x6Board ?? false)
                who7x6 = main.PetName;
            else if (co?.Enables7x6Board ?? false)
                who7x6 = co.PetName;
            string suffix = has7x6
                ? (!string.IsNullOrEmpty(who7x6) ? $" · 最高×{peak:0.#} · 7×6大盘({who7x6})" : $" · 最高×{peak:0.#} · 7×6大盘")
                : $" · 最高×{peak:0.#}";
            title = co != null
                ? $"双队长：主【{mainName}】× 副【{coName}】{suffix}"
                : $"主队长：【{mainName}】{suffix}";

            string mRule = main != null ? $"主(中路)：{main.ShortBadge} ×{main.TriggerMult:0.#}/×{main.PeakMult:0.#}" : "";
            string cPos = coFromAssist ? "副(助战)" : "副(右翼)";
            string cRule = co != null ? $"{cPos}：{co.ShortBadge} ×{co.TriggerMult:0.#}/×{co.PeakMult:0.#}" : "拖宠至最右台座开启副队长乘算";
            desc = string.IsNullOrEmpty(mRule) ? cRule : $"{mRule}   |   {cRule}";
        }

        private static void FitSingleLineWidth(Text t, float maxW)
        {
            if (t == null) return;
            float pw = t.preferredWidth;
            float sc = pw > maxW && pw > 1f ? Mathf.Clamp(maxW / pw, 0.78f, 1f) : 1f;
            t.rectTransform.localScale = Vector3.one * sc;
        }

        private void UpdateLeaderSkillLivePreview(string candidatePetId)
        {
            if (_leaderPlaqueTitle == null || _leaderPlaqueDesc == null || _leaderPlaqueBg == null) return;
            if (candidatePetId == _previewedLeaderPetId) return;
            _previewedLeaderPetId = candidatePetId;

            if (string.IsNullOrEmpty(candidatePetId))
            {
                _leaderPlaqueBg.color = Color.white;
                _leaderPlaqueTitle.text = _defaultLeaderTitle;
                _leaderPlaqueTitle.color = UiTheme.PlaqueGoldText;
                _leaderPlaqueDesc.text = _defaultLeaderDesc;
                FitSingleLineWidth(_leaderPlaqueTitle, 968f);
                FitSingleLineWidth(_leaderPlaqueDesc, 968f);
                return;
            }

            var pet = BalanceDatabase.Instance.GetPet(candidatePetId);
            if (pet == null) return;
            var candProf = LeaderArchetypeEngine.ResolveProfile(pet);

            _leaderPlaqueBg.color = new Color(0.84f, 1.00f, 0.94f, 1f);
            string slotLabel = _dragHoverSlot == 0 ? "主队长" : "副队长";
            _leaderPlaqueTitle.text = $"★ 预览{slotLabel} · 【{candProf.Title}】({pet.Name})";
            _leaderPlaqueTitle.color = UiTheme.Hex(0xFFE996);
            _leaderPlaqueDesc.text = candProf.RuleSummary;
            FitSingleLineWidth(_leaderPlaqueTitle, 968f);
            FitSingleLineWidth(_leaderPlaqueDesc, 968f);
        }

        /// <summary>两级磁吸命中判定：先精确命中台座框，再在舞台带内吸附至最近台座，彻底告别差几像素拖不中的挫败感。</summary>
        private int FindBestStageDropSlot(Vector2 screenPos, Camera cam)
        {
            // 1) 优先精确命中台座矩形
            int bestExact = -1;
            float bestExactDist = float.MaxValue;
            Vector2 localInStage;
            bool hasStageLocal = RectTransformUtility.ScreenPointToLocalPointInRectangle(_stageHost, screenPos, cam, out localInStage);

            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.SlotRt == null || sv.TeamIdx == _dragSelfStageIdx) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(sv.SlotRt, screenPos, cam))
                {
                    Vector2 c = WorldToDragLayer(sv.SlotRt.position, cam);
                    Vector2 p = ScreenToDragLayer(screenPos, cam);
                    float d = Vector2.SqrMagnitude(c - p);
                    if (d < bestExactDist)
                    {
                        bestExactDist = d;
                        bestExact = sv.TeamIdx;
                    }
                }
            }
            if (bestExact >= 0) return bestExact;

            // 2) 磁吸宽容带：手指落在舞台区纵向上下 ±64px 内时，水平吸附最近台座
            if (!hasStageLocal) return -1;
            var r = _stageHost.rect;
            if (localInStage.y < r.yMin - 64f || localInStage.y > r.yMax + 72f) return -1;

            int bestNear = -1;
            float bestDist = 175f;
            Vector2 pointerLocal = ScreenToDragLayer(screenPos, cam);
            foreach (var kv in _stageSlots)
            {
                var sv = kv.Value;
                if (sv.SlotRt == null || sv.TeamIdx == _dragSelfStageIdx) continue;
                Vector2 slotCenter = WorldToDragLayer(sv.SlotRt.position, cam);
                float dx = Mathf.Abs(slotCenter.x - pointerLocal.x);
                if (dx < bestDist)
                {
                    bestDist = dx;
                    bestNear = sv.TeamIdx;
                }
            }
            return bestNear;
        }

        private bool IsInPoolRemoveZone(Vector2 screenPos, Camera cam)
        {
            if (_poolHost == null) return false;
            return RectTransformUtility.RectangleContainsScreenPoint(_poolHost, screenPos, cam);
        }

        private Vector2 ScreenToDragLayer(Vector2 screenPos, Camera cam)
        {
            if (_dragLayer == null) return Vector2.zero;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayer, screenPos, cam, out var local);
            return local;
        }

        private Vector2 WorldToDragLayer(Vector3 worldPos, Camera cam)
        {
            Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, worldPos);
            return ScreenToDragLayer(sp, cam);
        }

        private void TriggerSlotLandingJuice(int slotIdx)
        {
            if (_landingRingImg != null)
            {
                Destroy(_landingRingImg.gameObject);
                _landingRingImg = null;
            }
            if (!_stageSlots.TryGetValue(slotIdx, out var sv) || sv.SlotRt == null) return;

            _landingSlotIdx = slotIdx;
            _landingTimer = 0.30f;

            var ring = UiKit.CreateImage("LandingHalo", sv.SlotRt, new Color(0.56f, 0.98f, 0.80f, 0.85f), raycast: false);
            ring.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorBottom((RectTransform)ring.transform, 10f, 224f, 224f);
            ring.transform.SetAsFirstSibling();
            _landingRingImg = ring;
        }

        // ═══════════ 2.6 短按「灵宠战术决策卡」+ 满员「点选替换态」 ═══════════

        /// <summary>
        /// 短按任意灵宠（上方台座或下方候选池）即刻弹出「灵宠战术决策卡」：
        /// 保留上方敌情条 + 5 槽站台 + 属性总览全亮，先看清克制/三维/主动技/队长技再一键决策。
        /// </summary>
        public void OpenPetDecisionSheet(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return;
            CancelPetDrag();
            CancelTapReplaceMode();

            _inspectedPetId = petId;
            SetSelectedPoolMark(petId);
            AudioManager.PlayUiClick(0.68f);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var anchorHost = _summaryHost != null ? _summaryHost : _stageHost;

            TeamPetDecisionSheet.Show(
                _skillBubbleLayer,
                anchorHost,
                petId,
                ResolveCurrentWaveEnemy(),
                new TeamPetDecisionSheet.Callbacks
                {
                    OnClose = ClosePetDecisionSheet,
                    OnDeploy = pid =>
                    {
                        ClosePetDecisionSheet();
                        int nextIdx = pd.Team.Count;
                        if (pd.AddToTeam(pid))
                        {
                            AudioManager.PlayTeamEquip();
                            PlatformService.VibrateShort("light");
                            var p = db.GetPet(pid);
                            if (p != null)
                            {
                                AudioManager.PlayPetVoice(p.Id, p.Name, p.Element, PetVoiceContext.TeamEquip);
                                UiKit.ShowToast($"上阵成功 · {p.Name}");
                            }
                            RefreshAfterTeamMutation(nextIdx);
                        }
                    },
                    OnBeginReplace = pid =>
                    {
                        ClosePetDecisionSheet();
                        BeginTapReplaceMode(pid);
                    },
                    OnSetLeader = pid =>
                    {
                        ClosePetDecisionSheet();
                        pd.SetLeader(pid);
                        AudioManager.PlayTeamEquip();
                        PlatformService.VibrateShort("light");
                        var p = db.GetPet(pid);
                        if (p != null) UiKit.ShowToast($"已设为主队长 · {p.Name}");
                        RefreshAfterTeamMutation(0);
                    },
                    OnSetCoLeader = pid =>
                    {
                        ClosePetDecisionSheet();
                        if (pd.SetCoLeader(pid))
                        {
                            AudioManager.PlayTeamEquip();
                            PlatformService.VibrateShort("light");
                            var p = db.GetPet(pid);
                            if (p != null) UiKit.ShowToast($"已设为副队长 · {p.Name}");
                            RefreshAfterTeamMutation(pd.Team.Count - 1);
                        }
                    },
                    OnRemove = pid =>
                    {
                        if (!pd.RemoveFromTeam(pid))
                        {
                            AudioManager.PlayErrorDenied();
                            UiKit.ShowToast("队伍至少保留 1 只灵宠");
                            return;
                        }
                        ClosePetDecisionSheet();
                        AudioManager.PlayUiBack(0.75f);
                        PlatformService.VibrateShort("light");
                        var p = db.GetPet(pid);
                        if (p != null) UiKit.ShowToast($"已卸下 · {p.Name}");
                        RefreshAfterTeamMutation();
                    },
                    OnOpenDetail = pid =>
                    {
                        ClosePetDecisionSheet();
                        string backStage = _stageId;
                        var backCtx = _ctx;
                        string curFilter = _filterElement;
                        float curScrollY = UiKit.CaptureScrollY(_poolScroll) ?? 0f;
                        _router?.OpenPetDetail(pid, () =>
                        {
                            _hasPendingReturnScroll = true;
                            _pendingReturnFilter = curFilter;
                            _pendingReturnScrollY = curScrollY;
                            _router?.OpenTeam(backStage, backCtx);
                        }, preview: false);
                    },
                });
        }

        public void ClosePetDecisionSheet()
        {
            _inspectedPetId = null;
            _deckBarHost = null;
            _summaryHost = null;
            SetSelectedPoolMark(null);
            if (_skillBubbleLayer != null)
            {
                UiKit.ClearChildren(_skillBubbleLayer);
                _skillBubbleLayer.gameObject.SetActive(false);
            }
        }

        public void OpenTeamPresetSheet()
        {
            if (_skillBubbleLayer == null) return;
            CancelPetDrag();
            CancelTapReplaceMode();
            _inspectedPetId = null;
            SetSelectedPoolMark(null);
            TeamPresetSheet.Show(
                _skillBubbleLayer,
                ResolveCurrentWaveEnemy()?.Element,
                onApply: preset =>
                {
                    if (preset == null || !preset.Available) return;
                    if (PlayerData.Instance.ApplyTeamPreset(preset.PetIds))
                    {
                        AudioManager.PlayTeamEquip();
                        PlatformService.VibrateShort("medium");
                        ClosePetDecisionSheet();
                        RefreshAfterTeamMutation(0);
                        UiKit.ShowToast($"已切换【{preset.Title}】流派阵型！");
                    }
                },
                onClose: ClosePetDecisionSheet);
        }

        private void BeginTapReplaceMode(string petId)
        {
            CancelPetDrag();
            ClosePetDecisionSheet();
            var pet = BalanceDatabase.Instance.GetPet(petId);
            if (pet == null) return;

            _tapReplacePetId = petId;
            _dragTime = 0f;
            AudioManager.PlayUiClick(0.72f);
            PlatformService.VibrateShort("light");

            ClearAllPoolDraggingMarks();
            var dragMark = EnsurePoolDraggingMark(petId);
            if (dragMark != null) dragMark.SetActive(true);

            UiKit.ClearChildren(_dragLayer);
            BuildDimBelowStage(
                interactiveCancel: true,
                replacePetId: petId,
                showRemovePill: false);
            ActivateStageDropIndicators(forPetId: petId, selfStageIdx: -1, hoveredSlot: -1);
        }

        private void CancelTapReplaceMode()
        {
            if (string.IsNullOrEmpty(_tapReplacePetId)) return;
            _tapReplacePetId = null;
            DeactivateStageDropIndicators();
            ClearAllPoolDraggingMarks();
            ResetDragVisualRefs();
            if (_dragLayer != null) UiKit.ClearChildren(_dragLayer);
        }

        public void OnTapCandidatePet(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return;
            if (!string.IsNullOrEmpty(_tapReplacePetId))
            {
                if (_tapReplacePetId == petId)
                {
                    CancelTapReplaceMode();
                    return;
                }
                CancelTapReplaceMode();
            }
            // 短按先亮出「灵宠战术决策卡」（克制/三维/主动技/队长技+一键上阵/替换/设队长/详情），熟手仍可按住 0.15s 直接拖拽秒换
            OpenPetDecisionSheet(petId);
        }

        private void OnTapStageSlot(int teamIdx)
        {
            var pd = PlayerData.Instance;
            if (teamIdx < 0 || teamIdx >= pd.Team.Count) return;

            // 点选替换态：直接将选中的灵宠换到本台座
            if (!string.IsNullOrEmpty(_tapReplacePetId))
            {
                string incoming = _tapReplacePetId;
                CancelTapReplaceMode();
                var res = pd.PlacePetAtTeamSlot(incoming, teamIdx);
                if (res.Changed)
                {
                    AudioManager.PlayTeamEquip();
                    PlatformService.VibrateShort("light");
                    var pet = BalanceDatabase.Instance.GetPet(incoming);
                    if (pet != null) AudioManager.PlayPetVoice(pet.Id, pet.Name, pet.Element, PetVoiceContext.TeamEquip);
                    UiKit.ShowToast(res.LeaderChanged ? $"更换队长 · {pet?.Name}" : $"替换上阵 · {pet?.Name}");
                    RefreshAfterTeamMutation(res.TargetSlot);
                }
                return;
            }

            // 常规态轻点台上灵宠：同样展开「灵宠战术决策卡」（看技能/数值后再决定设队长、进详情或卸下，彻底防误触）
            OpenPetDecisionSheet(pd.Team[teamIdx]);
        }

        private void OnTapEmptyStageSlot(int teamIdx)
        {
            if (!string.IsNullOrEmpty(_tapReplacePetId))
            {
                string incoming = _tapReplacePetId;
                CancelTapReplaceMode();
                var res = PlayerData.Instance.PlacePetAtTeamSlot(incoming, teamIdx);
                if (res.Changed)
                {
                    AudioManager.PlayTeamEquip();
                    PlatformService.VibrateShort("light");
                    RefreshAfterTeamMutation(res.TargetSlot);
                }
                return;
            }
            UiKit.ShowToast("轻点下方灵宠查看技能上阵，或按住直接拖拽");
        }

        // ═══════════ 3. 半透队伍属性总览条（按 STAT_UI 分色 + 「五行」覆盖珠 + 拖拽实时 +Δ/-Δ 预演） ═══════════

        private void RebuildSummary()
        {
            if (_summaryHost == null) return;
            UiKit.ClearChildren(_summaryHost);
            _summaryCovOrbs.Clear();
            _baseSummaryCovered.Clear();

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var specs = new List<TeamMemberSpec>();
            var effMembers = CatchupLiveOpsService.BuildEffectiveBattleMembers(
                pd.Team,
                id => (pd.PetLevel(id), pd.PetStar(id)),
                pd.ActiveFriendAssist,
                _ctx != null && _ctx.Mode == "tower",
                db);
            for (int i = 0; i < effMembers.Count; i++)
            {
                var em = effMembers[i];
                if (em.Def == null) continue;
                specs.Add(new TeamMemberSpec { Def = em.Def, Level = em.Level, Star = em.Star });
                _baseSummaryCovered.Add(em.Def.Element);
            }

            _baseSummaryHp = specs.Count > 0 ? Formulas.TeamMaxHp(specs, db) : 0;
            _baseSummaryAtk = specs.Count > 0 ? Formulas.TeamAtk(specs, db) : 0;
            _baseSummaryRcv = specs.Count > 0 ? Formulas.TeamRcv(specs, db) : 0;

            float barW = _summaryHost.sizeDelta.x > 100f ? _summaryHost.sizeDelta.x : 892f;
            var bar = UiKit.CreateRoundedPanel("SummaryStrip", _summaryHost, UiTheme.Hex(0x0D242E, 0.94f), UiTheme.Hex(0x52888E, 0.66f), 18, 1.8f, raycast: false);
            var srt = UiKit.AnchorTop((RectTransform)bar.transform, 0f, barW, 84f);

            var stats = new (string icon, int val, Color col, float x)[]
            {
                ("images/ui/icon/stat_hp.png", _baseSummaryHp, UiTheme.Hex(0x7CE0FF), 22f),
                ("images/ui/icon/stat_atk.png", _baseSummaryAtk, UiTheme.Hex(0xFFA07A), 206f),
                ("images/ui/icon/stat_rcv.png", _baseSummaryRcv, UiTheme.Hex(0x80F6C4), 390f),
            };
            for (int i = 0; i < stats.Length; i++)
            {
                var ic = UiKit.CreateSpriteImage($"Ic_{i}", srt, stats[i].icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, stats[i].x, 22f, 38f, 38f);
                var v = UiKit.CreateText($"V_{i}", srt, stats[i].val.ToString(), 31, stats[i].col, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)v.transform, stats[i].x + 42f, 18f, 138f, 48f);
                if (i == 0) _summaryHpTxt = v;
                else if (i == 1) _summaryAtkTxt = v;
                else _summaryRcvTxt = v;
            }

            var wxLbl = UiKit.CreateText("WxLbl", srt, "五行", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)wxLbl.transform, 246f, 20f, 68f, 44f);

            string[] els = { "metal", "wood", "water", "fire", "earth" };
            for (int i = 0; i < els.Length; i++)
            {
                bool has = _baseSummaryCovered.Contains(els[i]);
                var orb = UiKit.CreateSpriteImage($"Cov_{els[i]}", srt, AssetLoader.OrbImagePath(els[i]), preserveAspect: true);
                orb.color = has ? Color.white : new Color(0.55f, 0.52f, 0.48f, 0.26f);
                UiKit.AnchorTopRight((RectTransform)orb.transform, 20f + (4 - i) * 44f, 22f, 38f, 38f);
                _summaryCovOrbs[els[i]] = orb;
            }
        }

        private void UpdateSummaryLivePreview()
        {
            if (!_dragActive || string.IsNullOrEmpty(_dragPetId))
            {
                ApplySummaryPreview(null);
                return;
            }
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            if (_dragHoverSlot >= 0)
            {
                var snap = TeamDecisionHelper.SimulatePlaceAtSlot(
                    pd.Team, _dragPetId, _dragHoverSlot, db.Root.Defaults.TeamSize, pd.PetLevel, pd.PetStar, db);
                ApplySummaryPreview(snap.Changed ? snap : null);
                return;
            }
            if (_dragFromStageIdx >= 0 && _dragHoverRemoveZone)
            {
                var snap = TeamDecisionHelper.SimulateRemove(pd.Team, _dragPetId, pd.PetLevel, pd.PetStar, db);
                ApplySummaryPreview(snap.Changed ? snap : null);
                return;
            }
            ApplySummaryPreview(null);
        }

        private void ApplySummaryPreview(TeamPreviewSnapshot snap)
        {
            void PaintStat(Text txt, int baseVal, int previewVal, int delta, Color normalCol)
            {
                if (txt == null) return;
                if (snap == null || delta == 0)
                {
                    txt.text = (snap != null ? previewVal : baseVal).ToString();
                    txt.fontSize = 32;
                    txt.color = normalCol;
                    return;
                }
                txt.text = $"{previewVal} {TeamDecisionHelper.FormatSignedDelta(delta)}";
                txt.fontSize = 30;
                txt.color = delta > 0 ? UiTheme.Hex(0x68F5BE) : UiTheme.Hex(0xFF8A72);
            }

            PaintStat(_summaryHpTxt, _baseSummaryHp, snap?.Hp ?? _baseSummaryHp, snap?.DeltaHp ?? 0, UiTheme.Hex(0x78CEF8));
            PaintStat(_summaryAtkTxt, _baseSummaryAtk, snap?.Atk ?? _baseSummaryAtk, snap?.DeltaAtk ?? 0, UiTheme.Hex(0xFF9874));
            PaintStat(_summaryRcvTxt, _baseSummaryRcv, snap?.Rcv ?? _baseSummaryRcv, snap?.DeltaRcv ?? 0, UiTheme.Hex(0x78F0BC));

            var covSet = snap != null ? snap.CoveredElements : _baseSummaryCovered;
            foreach (var kv in _summaryCovOrbs)
            {
                if (kv.Value == null) continue;
                bool has = covSet != null && covSet.Contains(kv.Key);
                kv.Value.color = has ? Color.white : new Color(0.55f, 0.52f, 0.48f, 0.26f);
            }
        }

        // ═══════════ 4. 候选灵宠区（6 属性筛选 + 5 列方格 + 零冲突顺滑滚 & 长按即拖直换） ═══════════

        private void RebuildCandidatePool(bool preserveScroll = false, float? explicitRestoreY = null, bool resetLoadEpoch = true)
        {
            float? restoreScrollY = explicitRestoreY ?? (preserveScroll ? UiKit.CaptureScrollY(_poolScroll) : null);
            StopPoolBuild();
            CancelPetDrag();
            CancelTapReplaceMode();
            UiKit.ClearChildren(_poolHost);
            _poolCardRoots.Clear();
            _poolVeils.Clear();
            _poolDraggingMarks.Clear();
            _poolSelectedMarks.Clear();
            _poolScroll = null;
            if (resetLoadEpoch)
            {
                AssetLoader.BeginSceneLoadEpoch();
            }

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var waveEnemy = ResolveCurrentWaveEnemy();
            string counterEl = waveEnemy != null ? db.CounterElementOf(waveEnemy.Element) : null;

            // 2026 T0 暗玉流光玻璃灵宠陈列舱（与抽卡暗玉升星横舱 / 决策卡 100% 同源，彻底淘汰米黄老气纸板托盘！）
            var rosterTray = UiKit.CreateT0Panel("RosterTray", _poolHost, UiKit.TeamRosterGlassDockPath, raycast: false, targetW: 1036f, targetH: 920f);
            UiKit.AddShadow(rosterTray, new Color(0.01f, 0.04f, 0.06f, 0.56f), 0f, -8f);
            UiKit.Stretch((RectTransform)rosterTray.transform, 22f, 0f, 22f, 0f);

            var assist = pd.ActiveFriendAssist;
            var assistDef = assist != null ? db.GetPet(assist.PetId) : null;
            float filterTopY = 22f;
            float scrollTopY = 90f;

            if (assist != null && assistDef != null)
            {
                var aBar = UiKit.CreateRoundedPanel("AssistActiveBar", _poolHost,
                    UiTheme.Hex(0x10343A, 0.96f), UiTheme.Hex(0x7CE6D0), 16, 2.0f);
                var abRt = UiKit.AnchorTop((RectTransform)aBar.transform, 22f, 948f, 58f);
                string aLabel = $"副队长(助战)：{assist.OwnerName}·{assistDef.Name} Lv.{assist.Level}★{assist.Star}";
                var aTxt = UiKit.CreateText("ATxt", abRt, aLabel, 30, UiTheme.Hex(0xE2FCF6), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)aTxt.transform, 16f, 7f, 804f, 44f);

                var unequipBtn = UiKit.CreateButton("UnequipAssistBtn", abRt, "卸下",
                    UiTheme.Hex(0x284C58), UiTheme.Hex(0xFFF6E0), 30, () =>
                    {
                        AudioManager.PlaySfx("ui_click", 0.72f);
                        pd.ClearFriendAssist();
                        UiKit.ShowToast("已卸下仙友助战灵宠（不消耗今日助战次数）");
                        RebuildStage();
                        RebuildCandidatePool(preserveScroll: true);
                    }, cornerRadius: 14, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)unequipBtn.transform, 4f, 1f, 114f, 56f);

                filterTopY = 86f;
                scrollTopY = 154f;
            }

            // 6 属性轻奢玻璃胶囊筛选钮（高度 56px 单手拇指舒适触控，激活鎏金玻璃 / 克制翡翠微光 / 暗玉玻璃）
            var filters = new (string key, string label)[]
            {
                ("all", "全部"), ("metal", "金"), ("wood", "木"), ("fire", "火"), ("water", "水"), ("earth", "土"),
            };
            const float chipW = 148f;
            const float chipH = 56f;
            const float chipGap = 10f;
            float totalFilterW = filters.Length * chipW + (filters.Length - 1) * chipGap; // 938
            float startX = (PortraitViewport.DesignW - totalFilterW) * 0.5f;

            for (int i = 0; i < filters.Length; i++)
            {
                string key = filters[i].key;
                bool active = _filterElement == key;
                bool isCounterFilter = !string.IsNullOrEmpty(counterEl) && key == counterEl;
                Color tint = active
                    ? Color.white
                    : (isCounterFilter ? new Color(0.76f, 1.00f, 0.92f, 1f) : new Color(0.84f, 0.90f, 0.92f, 0.92f));
                var pill = UiKit.CreateT0Panel(
                    $"F_{key}",
                    _poolHost,
                    active ? UiKit.TeamPillGoldGlassPath : UiKit.TeamPillObsidianGlassPath,
                    raycast: true,
                    tint: tint,
                    targetW: chipW,
                    targetH: chipH);
                var prt = UiKit.AnchorTopLeft((RectTransform)pill.transform, startX + i * (chipW + chipGap), filterTopY, chipW, chipH);
                var btn = pill.gameObject.AddComponent<Button>();
                btn.targetGraphic = pill;
                btn.transition = Selectable.Transition.None;
                pill.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_filterElement == key) return;
                    AudioManager.PlayUiTab();
                    _filterElement = key;
                    RebuildCandidatePool(preserveScroll: false);
                });
                string chipLabel = isCounterFilter ? $"{filters[i].label}·克" : filters[i].label;
                Color txtCol = active
                    ? UiTheme.Hex(0xFFFDF6)
                    : (isCounterFilter ? UiTheme.Hex(0x8EFFE0) : UiTheme.Hex(0xDDEEEB));
                var t = UiKit.CreateText("L", prt, chipLabel, 30, txtCol, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)t.transform, 6, 0, 6, 0);
                UiKit.AddOutline(t, active ? UiTheme.Hex(0x4A2606, 0.96f) : UiTheme.Hex(0x05181C, 0.94f), 1.8f);
            }

            // 4 列 2026 T0 无厚框流光琉璃卡（224×244，精准对齐 448×488 2×超采画布，零厚框、零等级压边！）
            const int cols = 4;
            const float cellW = 224f;
            const float cellH = 244f;
            const float gapX = 16f;
            const float gapY = 16f;
            const float padTop = 8f;
            const float padBottom = 42f;

            var owned = pd.OwnedPetIds;
            var list = new List<PetDef>();
            for (int i = 0; i < owned.Count; i++)
            {
                var p = db.GetPet(owned[i]);
                if (p == null) continue;
                if (_filterElement != "all" && p.Element != _filterElement) continue;
                list.Add(p);
            }
            list.Sort((a, b) =>
            {
                int sA = pd.PetStar(a.Id), sB = pd.PetStar(b.Id);
                if (sA != sB) return sB.CompareTo(sA);
                int lA = pd.PetLevel(a.Id), lB = pd.PetLevel(b.Id);
                if (lA != lB) return lB.CompareTo(lA);
                if (a.Rarity != b.Rarity) return b.Rarity.CompareTo(a.Rarity);
                return string.CompareOrdinal(a.Id, b.Id);
            });

            int rows = list.Count > 0 ? (list.Count + cols - 1) / cols : 1;
            float contentH = list.Count > 0
                ? padTop + rows * cellH + Math.Max(0, rows - 1) * gapY + padBottom
                : 140f;
            float viewportW = PortraitViewport.DesignW - 92f;
            float gridW = cols * cellW + (cols - 1) * gapX; // 944
            float startGridX = Mathf.Max(0f, (viewportW - gridW) * 0.5f);

            // 底部留白 68f 避开压在青瓷托盘底框正中的「确认出战」雕花主钮，确保零遮挡零点击冲突！
            var (sr, _, contentRt) = UiKit.CreateManualScrollView(
                "PoolScroll",
                _poolHost,
                left: 46f,
                bottom: 68f,
                right: 46f,
                top: scrollTopY,
                contentHeight: contentH);
            _poolScroll = sr;

            float targetY = restoreScrollY ?? 0f;
            float estViewH = sr.viewport != null && sr.viewport.rect.height > 100f
                ? sr.viewport.rect.height
                : 720f;
            var (syncStart, syncEnd) = UiKit.ComputeVisibleGridRange(
                targetY, estViewH, padTop, cellH, gapY, cols, list.Count, minSyncCount: 8);
            for (int i = syncStart; i < syncEnd; i++)
            {
                BuildCandidateCellAt(contentRt, list[i], i, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db, isImmediateVisible: true);
            }

            if (restoreScrollY.HasValue)
            {
                UiKit.RestoreVerticalScrollY(sr, restoreScrollY.Value);
            }

            if (syncStart > 0 || syncEnd < list.Count)
            {
                int lookaheadStart = syncEnd;
                int lookaheadEnd = Math.Min(list.Count, lookaheadStart + 8);
                if (lookaheadEnd > lookaheadStart)
                {
                    var nextRowPaths = new List<string>(lookaheadEnd - lookaheadStart);
                    for (int k = lookaheadStart; k < lookaheadEnd; k++)
                    {
                        var lp = list[k];
                        nextRowPaths.Add(AssetLoader.PetShowcasePath(lp.Id, pd.PetStar(lp.Id), pd.EffectiveSkinOf(lp.Id)));
                    }
                    AssetLoader.PrewarmSprites(nextRowPaths, battleScoped: false, priority: AssetLoadPriority.Prewarm);
                }

                _poolBuildCo = StartCoroutine(BuildRemainingPoolRoutine(
                    contentRt, list, syncStart, syncEnd, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db));
            }
        }

        private IEnumerator BuildRemainingPoolRoutine(
            RectTransform contentRt,
            List<PetDef> list,
            int skipStart,
            int skipEnd,
            int cols,
            float startGridX,
            float padTop,
            float cellW,
            float cellH,
            float gapX,
            float gapY,
            PlayerData pd,
            BalanceDatabase db)
        {
            const int perFrame = 4;
            int builtInFrame = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (i >= skipStart && i < skipEnd) continue;
                if (builtInFrame == 0)
                {
                    yield return null;
                    if (this == null || contentRt == null || !gameObject.activeInHierarchy) yield break;
                }
                BuildCandidateCellAt(contentRt, list[i], i, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db, isImmediateVisible: false);
                builtInFrame++;
                if (builtInFrame >= perFrame) builtInFrame = 0;
            }
            _poolBuildCo = null;
        }

        private void BuildCandidateCellAt(
            RectTransform contentRt,
            PetDef p,
            int index,
            int cols,
            float startGridX,
            float padTop,
            float cellW,
            float cellH,
            float gapX,
            float gapY,
            PlayerData pd,
            BalanceDatabase db,
            bool isImmediateVisible)
        {
            int row = index / cols;
            int col = index % cols;
            float cx = startGridX + col * (cellW + gapX);
            float cy = padTop + row * (cellH + gapY);

            bool inTeam = pd.IsInTeam(p.Id);
            int star = pd.PetStar(p.Id);
            int lv = pd.PetLevel(p.Id);
            string skin = pd.EffectiveSkinOf(p.Id);
            var verdict = TeamDecisionHelper.EvaluateCounter(p.Element, ResolveCurrentWaveEnemy()?.Element, db);

            var cell = UiKit.CreateImage($"Cand_{p.Id}", contentRt, new Color(0f, 0f, 0f, 0f), raycast: true);
            var crt = UiKit.AnchorTopLeft((RectTransform)cell.transform, cx, cy, cellW, cellH);

            // 1. 满幅无厚框四阶仙侠意境琉璃底（与抽卡页同源，圆角抗锯齿 + 底部柔和暗玉信息幕一体烘焙！）
            var cardBg = UiKit.CreateSpriteImage("GlassBg", crt, UiKit.TeamGlassCardBgPath(p.Rarity), preserveAspect: false, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)cardBg.transform);

            // 2. 满幅居中高清全身立绘（168×160 落于上方主视野，脚底干净停在星级暗玉幕之上，彻底告别老气厚框挤压！）
            string showcasePath = AssetLoader.PetShowcasePath(p.Id, star, skin);
            Sprite cachedAvatarPh = AssetLoader.TryGetCachedSprite(AssetLoader.PetAvatarPath(p.Id, star, skin));
            Image av = isImmediateVisible
                ? UiKit.CreateSpriteImage("Av", crt, showcasePath, preserveAspect: true, placeholderSprite: cachedAvatarPh, fadeInSec: 0.12f, priority: AssetLoadPriority.Immediate)
                : UiKit.CreateLazySpriteImage("Av", crt, _poolScroll, showcasePath, preserveAspect: true, placeholderSprite: cachedAvatarPh, marginPx: 460f, fadeInSec: 0.12f);
            UiKit.AnchorTop((RectTransform)av.transform, 10f, 168f, 160f);

            // 3. 2026 T0 无厚框流光琉璃细边（2.4–3.2px 极细金属流光 + >97.5% 通透视野，UR/SSR 附带斜向扫光！）
            UiKit.MountGlassFoilRarityCardFrame(crt, p.Rarity, enableSheen: true);

            // 4. 清爽零重叠信息排布（所有徽章与文字均内收 >= 10px，距 3px 细边留足 7–11px 呼吸留白，绝不压框！）
            // 左上：稀有度纹章（46px 清晰内收，零碰边）
            var rb = UiKit.CreateRarityBadge(crt, p.Rarity, 46f);
            UiKit.AnchorTopLeft(rb, 9f, 9f, rb.sizeDelta.x, rb.sizeDelta.y);
            var rbImg = rb.GetComponent<Image>();
            if (rbImg != null) UiKit.AddShadow(rbImg, new Color(0.02f, 0.04f, 0.06f, 0.56f), 0f, -2f);

            // 右上：仅亮出高价值战术微牌（本关「克制」流金微胶囊 / 7×6 天青微胶囊），普通卡留白通透不堆杂字！
            var candArch = LeaderArchetypeEngine.ResolveProfile(p);
            bool is7x6 = candArch != null && candArch.Enables7x6Board;
            if (verdict.IsCounter)
            {
                var ctrPill = UiKit.CreateT0Panel("CounterTag", crt, UiKit.TeamPillGoldGlassPath, raycast: false, targetW: 84f, targetH: 36f);
                var ctrRt = UiKit.AnchorTopRight((RectTransform)ctrPill.transform, 9f, 9f, 84f, 36f);
                var ctrTxt = UiKit.CreateText("T", ctrRt, "克制", 30, UiTheme.Hex(0xFFFDF4), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)ctrTxt.transform, 6, 0, 6, 0);
                UiKit.AddOutline(ctrTxt, UiTheme.Hex(0x4A2204, 0.96f), 1.8f);
            }
            if (is7x6)
            {
                var b76 = UiKit.CreateT0Panel("Grand7x6Tag", crt, UiKit.TeamPillObsidianGlassPath, raycast: false, tint: new Color(0.62f, 0.94f, 1.00f, 1f), targetW: 82f, targetH: 36f);
                var b76Rt = UiKit.AnchorTopRight((RectTransform)b76.transform, 9f, verdict.IsCounter ? 49f : 9f, 82f, 36f);
                var b76Txt = UiKit.CreateText("T", b76Rt, "7×6", 30, UiTheme.Hex(0xECFCFF), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)b76Txt.transform, 6, 0, 6, 0);
                UiKit.AddOutline(b76Txt, UiTheme.Hex(0x062030, 0.96f), 1.8f);
            }

            // 底部暗玉信息带（双行分明、绝对零碰撞）：
            // 上排居中（y=48）：5 枚紧凑金星严格水平居中
            var stars = UiKit.CreateStarRow(crt, star, 5, starSize: 20f, gap: 4f, darkBg: true);
            UiKit.AnchorBottom(stars, 48f, stars.sizeDelta.x, stars.sizeDelta.y);

            // 下排左（left=14, bottom=10）：清晰 Lv.XX，距 3px 细边留足 11px 水平 / 7px 底部安全留白，绝不压边！
            var lvTxt = UiKit.CreateText("Lv", crt, $"Lv.{lv}", 30, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)lvTxt.transform, 14f, 10f, 102f, 34f);
            UiKit.AddOutline(lvTxt, UiTheme.Hex(0x071216, 0.96f), 2.0f);

            // 下排右并排双圆徽（安全内收 12px 避开 3px 细边）：雕金职业圆徽 + 五行属性宝石珠，与 Lv 留足 22px 呼吸间距！
            var roleIc = UiKit.CreateRoleIcon(crt, p.Role, size: 34f);
            UiKit.AnchorBottomRight(roleIc, 52f, 11f, 34f, 34f);

            if (verdict.IsCounter)
            {
                var ctrHalo = UiKit.CreateImage("CounterHalo", crt, new Color(0.36f, 0.98f, 0.74f, 0.72f), raycast: false);
                ctrHalo.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorBottomRight((RectTransform)ctrHalo.transform, 4f, 2f, 52f, 52f);
            }
            var orb = UiKit.CreateSpriteImage("Orb", crt, AssetLoader.OrbImagePath(p.Element), preserveAspect: true);
            UiKit.AnchorBottomRight((RectTransform)orb.transform, 12f, 10f, 36f, 36f);

            _poolCardRoots[p.Id] = crt;

            if (inTeam)
            {
                var veil = EnsurePoolVeil(p.Id);
                if (veil != null) veil.SetActive(true);
            }
            if (!string.IsNullOrEmpty(_inspectedPetId) && _inspectedPetId == p.Id)
            {
                var selMark = EnsurePoolSelectedMark(p.Id);
                if (selMark != null) selMark.SetActive(true);
            }

            var inter = cell.gameObject.AddComponent<TeamPoolCardInteractor>();
            inter.Init(this, p.Id, _poolScroll);
        }

        private void RebuildCta(StageDef stage)
        {
            UiKit.ClearChildren(_ctaHost);
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            bool isTower = _ctx.Mode == "tower";
            bool isRealm = _ctx.Mode == "realm";
            bool isDescent = _ctx.Mode == "descent";
            int stamCost = isDescent ? 0 : StaminaService.StageStaminaCost(stage, isTower, isRealm, db);
            string subLine = stamCost > 0 ? $"体力 {stamCost}" : (isDescent ? "魔神降临 · 零体力" : null);
            if (_ctx.Mode == "mainline") subLine = MainlineEntry.CostLabel(stamCost);

            bool canStart = pd.Team.Count > 0;
            // 2026 T0 翡翠流光玻璃主钮（500×98，纤细鎏金高光边 + 扫光，与抽卡页确定钮 100% 统一！）
            var startBtn = UiKit.CreateGlassJadeCtaButton(
                "StartBattleBtn",
                _ctaHost,
                "确认出战",
                subLine,
                () => TryStartBattle(stage, stamCost, isTower, isRealm),
                targetW: 500f,
                targetH: 98f,
                withSheen: canStart);
            startBtn.interactable = canStart;
            if (!canStart && startBtn.targetGraphic is Image sImg) sImg.color = new Color(0.74f, 0.76f, 0.76f, 0.70f);
            UiKit.AnchorBottom((RectTransform)startBtn.transform, 12f + PortraitViewport.BottomSafeInsetDesign, 500f, 98f);
        }

        private void TryStartBattle(StageDef stage, int stamCost, bool isTower, bool isRealm)
        {
            CancelPetDrag();
            CancelTapReplaceMode();
            ClosePetDecisionSheet();
            var pd = PlayerData.Instance;
            if (pd.Team.Count == 0) { UiKit.ShowToast("至少上阵 1 只灵宠"); return; }
            if (_ctx.Mode == "mainline")
            {
                MainlineEntry.Open(_router, stage, editTeam: false);
                return;
            }
            if (isTower && pd.Raw.Tower.RunEnded)
            {
                UiKit.ShowToast("本轮登塔已中断，请回通天塔重置后再挑战");
                _router.OpenTower();
                return;
            }
            if (isRealm && pd.RealmRunsLeft <= 0)
            {
                UiKit.ShowToast("今日秘境次数已用完");
                _router.OpenSecretRealm();
                return;
            }
            if (stamCost > 0 && !pd.HasStamina(stamCost))
            {
                _router.OpenOverlay(OverlayKind.Stamina, stamCost.ToString());
                return;
            }
            _ctx.StageId = stage.Id;
            _router.OpenBattle(_ctx);
        }

        private void GoBack()
        {
            CancelPetDrag();
            CancelTapReplaceMode();
            ClosePetDecisionSheet();
            if (_ctx.Mode == "tower") _router.OpenTower();
            else if (_ctx.Mode == "realm") _router.OpenSecretRealm();
            else if (_ctx.Mode == "descent")
            {
                _router.OpenHome();
                _router.OpenOverlay(OverlayKind.DemonDescent, _ctx.DescentBossId);
            }
            else _router.OpenHome();
        }
    }
}
