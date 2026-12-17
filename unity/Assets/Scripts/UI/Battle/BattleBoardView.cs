using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 纯 C# 确定性抬手看门狗判定器（可供 Headless NUnit 100% 回归验证）：
    /// 彻底根治微信/抖音小游戏真机 WebGL 快速滑出屏边、iPhone 底部手势栏打断或多指边缘误触导致的 OnPointerUp 丢失卡死问题。
    /// </summary>
    public static class BoardDragReleaseGuard
    {
        public static bool ShouldForceReleaseOnWatchdog(
            bool pointerActive,
            bool startedViaTouch,
            bool trackedTouchFound,
            bool trackedTouchEndedOrCanceled,
            int totalTouchCount,
            bool mouseButton0Down,
            int missingTouchFrames,
            bool isSameDownFrame)
        {
            if (!pointerActive || isSameDownFrame) return false;
            if (startedViaTouch)
            {
                if (trackedTouchFound) return trackedTouchEndedOrCanceled;
                if (totalTouchCount <= 0 && !mouseButton0Down) return true;
                return missingTouchFrames >= 2;
            }
            return !mouseButton0Down && totalTouchCount <= 0;
        }
    }

    public sealed class BoardPointerSurface : MonoBehaviour,
        IPointerDownHandler, IBeginDragHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        public Action<Vector2> OnDown;
        public Action<Vector2> OnMove;
        public Action OnUp;
        public Func<bool> IsDraggingProvider;

        private bool _pointerActive;
        private int _activePointerId = int.MinValue;
        private bool _startedViaTouch;
        private int _downFrame = -1;
        private Vector2 _lastPointerPos;
        private int _missingTouchFrames;

        public void ResetPointerState()
        {
            _pointerActive = false;
            _activePointerId = int.MinValue;
            _startedViaTouch = false;
            _downFrame = -1;
            _missingTouchFrames = 0;
        }

        private static bool TryFindTouch(int fingerId, out Touch found)
        {
            int cnt = Input.touchCount;
            for (int i = 0; i < cnt; i++)
            {
                var t = Input.GetTouch(i);
                if (t.fingerId == fingerId)
                {
                    found = t;
                    return true;
                }
            }
            found = default;
            return false;
        }

        private bool IsTrackedHardwarePointerStillDown()
        {
            if (!_pointerActive) return false;
            if (_startedViaTouch)
            {
                return TryFindTouch(_activePointerId, out var t)
                    && t.phase != TouchPhase.Ended
                    && t.phase != TouchPhase.Canceled;
            }
            return Input.GetMouseButton(0) || Input.touchCount > 0;
        }

        private void ForceRelease()
        {
            bool wasActive = _pointerActive || (IsDraggingProvider != null && IsDraggingProvider());
            ResetPointerState();
            if (wasActive) OnUp?.Invoke();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData == null) return;
            if (_pointerActive)
            {
                // 若旧触点早已离开屏幕（系统丢弃了旧 OnPointerUp），立刻补发抬手收尾；若是真双指误触边缘，忽略副指防止抢珠！
                if (!IsTrackedHardwarePointerStillDown())
                {
                    ForceRelease();
                }
                return;
            }

            _pointerActive = true;
            _activePointerId = eventData.pointerId;
            _downFrame = Time.frameCount;
            _lastPointerPos = eventData.position;
            _missingTouchFrames = 0;
            _startedViaTouch = TryFindTouch(eventData.pointerId, out _);

            OnDown?.Invoke(eventData.position);
            if (IsDraggingProvider != null && !IsDraggingProvider())
            {
                ResetPointerState();
            }
        }

        private void MoveTo(Vector2 position)
        {
            if (_lastPointerPos == position) return;
            _lastPointerPos = position;
            OnMove?.Invoke(position);
        }

        public void OnBeginDrag(PointerEventData eventData) => OnDrag(eventData);

        public void OnDrag(PointerEventData eventData)
        {
            if (!_pointerActive || eventData == null || eventData.pointerId != _activePointerId) return;
            MoveTo(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData) => OnPointerUp(eventData);

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_pointerActive || (eventData != null && eventData.pointerId != _activePointerId)) return;
            // 只消费主指真实落点。失焦、取消和丢触时沿用上一个有效点。
            bool canceled = _startedViaTouch && TryFindTouch(_activePointerId, out var t) && t.phase == TouchPhase.Canceled;
            if (!canceled && eventData != null) MoveTo(eventData.position);
            ForceRelease();
        }

        public void OnCancel(BaseEventData eventData) => ForceRelease();
        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) ForceRelease(); }
        private void OnApplicationPause(bool paused) { if (paused) ForceRelease(); }
        private void OnDisable() => ForceRelease();

        // 置于 LateUpdate：保证同帧内 EventSystem.Update 始终先投递真实 OnDrag / OnPointerUp 终落点，
        // 彻底消除快划抬手帧 Update 抢跑提前 ForceRelease 导致最后一格换珠被吞掉的竞态 Bug！
        private void LateUpdate()
        {
            if (!_pointerActive)
            {
                // 兜底防线：若上层仍处于拖珠态但物理屏幕已无任何手指/鼠标按下，立刻强制结算抬手
                if (IsDraggingProvider != null && IsDraggingProvider()
                    && Input.touchCount == 0 && !Input.GetMouseButton(0))
                {
                    ForceRelease();
                }
                return;
            }

            bool sameDownFrame = Time.frameCount <= _downFrame;
            bool trackedFound = false;
            bool trackedEnded = false;
            Vector2 livePos = _lastPointerPos;

            if (_startedViaTouch)
            {
                trackedFound = TryFindTouch(_activePointerId, out var t);
                if (trackedFound)
                {
                    _missingTouchFrames = 0;
                    trackedEnded = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
                    livePos = t.position;
                    if (t.phase == TouchPhase.Ended) MoveTo(livePos);
                }
                else
                {
                    _missingTouchFrames++;
                }
            }
            else if (Input.GetMouseButton(0))
            {
                livePos = (Vector2)Input.mousePosition;
            }
            else if (Input.GetMouseButtonUp(0))
            {
                MoveTo(Input.mousePosition);
            }

            if (BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                _pointerActive,
                _startedViaTouch,
                trackedFound,
                trackedEnded,
                Input.touchCount,
                Input.GetMouseButton(0),
                _missingTouchFrames,
                sameDownFrame))
            {
                ForceRelease();
                return;
            }

            // 同步驱动跟手位移：即使手指滑出棋盘边缘导致 EventSystem 暂缓 OnDrag，浮珠依然丝滑贴手
            if (!sameDownFrame && (livePos - _lastPointerPos).sqrMagnitude > 1.5f)
            {
                MoveTo(livePos);
            }
        }
    }

    /// <summary>
    /// 墨青棋盘、八向拖珠与消除表现。换位由 BoardDragPath 驱动，邻珠动画不锁输入。
    /// </summary>
    public sealed class BattleBoardView
    {
        // 新版深墨青玉棋盘格：与上方操控台浑然一体，让 6 色灵珠如琉璃宝石般跳脱！
        private static readonly Color TileA = UiTheme.Hex(0x1E3A44);
        private static readonly Color TileB = UiTheme.Hex(0x162C35);
        private static readonly Color TileBorder = UiTheme.Hex(0xD9B66B, 0.16f);
        private static readonly Color SealedTint = UiTheme.Hex(0xB8D4FF, 0.88f);
        // 未上阵属性仍可换位、消除；保留原珠纹样，亮度与满色珠、拖动残影分层。
        private static readonly Color OffTeamTint = new Color(1f, 1f, 1f, 0.74f);

        private readonly BoardModel _board;
        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;
        private readonly Func<bool> _canDrag;
        private readonly Func<string, bool> _isOrbActive;
        private readonly Func<float> _dragTimeLimit;
        private readonly Action _onDragStart;
        private readonly Action<bool> _onDragEnd;

        private RectTransform _boardRootRt;
        private RectTransform _gridRt;
        private RectTransform _orbsLayerRt;
        private RectTransform _previewRingsLayerRt;
        private Image _feverGlowImg;
        private int _feverLevel;
        private float _feverPulseT;
        private float _cellSize750 = BattleLayoutMetrics.BoardCellSize;
        private float _gridW750 = BattleLayoutMetrics.BoardCols * BattleLayoutMetrics.BoardCellSize;
        private float _gridH750 = BattleLayoutMetrics.BoardRows * BattleLayoutMetrics.BoardCellSize;
        private float _gridOffsetX750;
        private float _gridOffsetY750;

        private Image[,] _orbImgs;
        private RectTransform[,] _orbRts;
        private RectTransform _enhancedGlowLayerRt;
        private Image[,] _enhancedGlowImgs;
        private RectTransform[,] _enhancedGlowRts;
        private Image[,] _enhancedAuraImgs;
        private RectTransform[,] _enhancedAuraRts;
        private Image[,] _enhancedImgs;
        private RectTransform[,] _enhancedRts;
        private readonly Dictionary<string, Sprite> _orbSpriteByEl = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _enhancedAuraByEl = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> _enhancedBadgeByEl = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private Sprite _fallbackEnhancedAuraSp;
        private Sprite _fallbackEnhancedBadgeSp;
        private Sprite _sealSp;
        private Sprite _shroudSp;
        private Sprite _rouletteSp;
        private Sprite _ringSp;
        private Sprite _radialGlowSp;
        private Sprite _thornBadgeSp;
        private Sprite _cloudSp;
        private Material _addMat;
        private float _orbSzPx;
        private float _enhGlowSzPx;
        private float _sealSzPx;
        private float _ringSzPx;
        private float _enhAuraSzPx;
        private float _enhSzPx;
        private float _enhOffPx;
        private float _shroudSzPx;
        private float _rouletteSzPx;
        private float _thornRingSzPx;
        private float _thornBadgeSzPx;
        private float _thornOffPx;
        private float _cloudSzPx;
        private RectTransform _trailLayerRt;
        private bool _dragPoolsBuilt;
        private Image[,] _shroudImgs;
        private Image[,] _rouletteImgs;
        private RectTransform[,] _rouletteRts;
        private Image[,] _sealImgs;
        private Image[,] _thornRingImgs;
        private RectTransform[,] _thornBadgeRts;
        private RectTransform _cloudLayerRt;
        private Image[,] _cloudImgs;
        private RectTransform[,] _cloudRts;
        private int _thornVisibleCount;
        private int _cloudVisibleCount;
        private RectTransform _routeGuideLayerRt;
        private CanvasGroup _routeGuideGroup;
        private RectTransform _routeStartBeaconRt;
        private RectTransform _routeEndBeaconRt;
        private bool _routeGuideActive;
        private float _routeGuidePulseT;
        private Text[,] _colorblindLabels;
        private Image[,] _previewRingImgs;
        private RectTransform[,] _previewRingRts;
        private bool[,] _previewMatched;
        private bool[,] _previewSpecial;
        private bool[,] _previewMass;
        private bool[,] _cellEnhancedVisible;
        private bool[,] _cellEnhancedAuraVisible;
        private bool[,] _cellOrbActive;
        private int _enhancedVisibleCount;
        // 零 GC 邻珠平滑滑位状态表（彻底替代每次换珠 StartCoroutine 分配状态机）
        private bool[,] _slideActive;
        private float[,] _slideT;
        private Vector2[,] _slideFrom;
        private Vector2[,] _slideTo;
        private int _activeSlideCount;
        private float _rouletteTickAccum;
        private float _rouletteSpinDeg;
        private const float RouletteTickIntervalSec = 1.20f;

        private sealed class TrailBead
        {
            public Image Img;
            public RectTransform Rt;
            public float Age;
            public float Life;
            public Color BaseCol;
            public float BaseSzPx;
            public bool Active;
        }
        private const int TrailPoolSize = 24;
        private readonly TrailBead[] _trailPool = new TrailBead[TrailPoolSize];
        private int _trailCursor;
        private Vector2 _lastTrailLocal750;
        private float _previewPulseT;

        private sealed class SwapRipple
        {
            public Image Img;
            public RectTransform Rt;
            public float Age;
            public float Life;
            public Color BaseCol;
            public float BaseSzPx;
            public float EndScale;
            public bool Active;
        }
        private const int SwapRipplePoolSize = 10;
        private readonly SwapRipple[] _swapRipplePool = new SwapRipple[SwapRipplePoolSize];
        private int _swapRippleCursor;

        private Image _dragFloatHaloImg;
        private RectTransform _dragFloatHaloRt;
        private Image _dragFloatImg;
        private RectTransform _dragFloatRt;
        private Image _dragFloatEnhancedAuraImg;
        private RectTransform _dragFloatEnhancedAuraRt;
        private Image _dragFloatEnhancedBadgeImg;

        // PAD 级棋盘出招聚光暗幕（攻击期柔暗棋盘让视线 100% 锁死战区与灵宠出招！）+ 原位消除连击印章层
        private Image _attackFocusDimImg;
        private float _attackFocusDimTarget;
        private float _attackFocusDimAlpha;
        private RectTransform _comboStampLayerRt;
        private sealed class BoardComboStampItem
        {
            public RectTransform Rt;
            public CanvasGroup Cg;
            public float Age;
            public float BaseAlpha = 1f;
            public float SettleScale = 1f;
            public float PulseT;
        }
        private readonly List<BoardComboStampItem> _boardComboStamps = new List<BoardComboStampItem>(16);

        // Drag state (8-way PAD-grade diagonal + orthogonal + CTW multi-drag free arrange)
        private BoardPointerSurface _pointerSurface;
        private bool _dragging;
        private bool _hasSwapped;
        private int _dragStepCount;
        private Image _urgencyRimImg;
        private readonly BoardDragPath _dragPath;
        private int _dragR => _dragPath.Row;
        private int _dragC => _dragPath.Col;
        private float _dragTimer;
        private float _dragLimit = 12f;
        private bool _ctwArmed;
        private bool _ctwRunning;
        private bool _ctwMovedAny;
        private float _ctwTimer;
        private float _ctwLimit = 7f;

        // 消除/补珠视觉代次守卫（杜绝慢半拍消除协程在补珠后把新珠误设为 enabled=false）
        private readonly BoardVisualGenGuard _visualGen = new BoardVisualGenGuard();
        public bool HasActiveClearAnimations => _visualGen.HasActiveClearAnimations;

        public Action<IReadOnlyList<MatchGroup>> OnLivePreviewChanged;
        public Action<bool> OnCtwStateChanged;
        public Action<int, int, Vector2> OnThornTouched;
        public Action<int, int> OnDragStepCell;
        public Action<int, int> OnTutorialWrongCellTapped;
        public Func<float> AnimSpeedGetter;
        public bool IsRouteGuideActive => _routeGuideActive;
        public bool DisableDragTimeout { get; set; }
        public int LastDragStepCount => _dragStepCount;
        public BoardCell LastDragOrigin => _lastDragOrigin;
        public BoardCell LastDragEndCell => new BoardCell(_dragR, _dragC);

        private HashSet<int> _tutorialLitCells;
        private BoardCell? _tutorialRestrictStart;
        private BoardCell _lastDragOrigin;

        public void SetTutorialSpotlight(IReadOnlyList<BoardCell> litCells, BoardCell? restrictStartCell = null)
        {
            if (litCells != null && litCells.Count > 0)
            {
                _tutorialLitCells = _tutorialLitCells ?? new HashSet<int>();
                _tutorialLitCells.Clear();
                for (int i = 0; i < litCells.Count; i++)
                    _tutorialLitCells.Add(litCells[i].R * 16 + litCells[i].C);
            }
            else
            {
                _tutorialLitCells?.Clear();
            }
            _tutorialRestrictStart = restrictStartCell;
            RefreshOrbStates();
        }

        public void ClearTutorialSpotlight()
        {
            _tutorialLitCells?.Clear();
            _tutorialRestrictStart = null;
            RefreshOrbStates();
        }

        public RectTransform BoardAreaRt => _boardRootRt;
        public bool CtwActive => _ctwArmed || _ctwRunning;
        public bool CtwRunning => _ctwRunning;
        public bool Dragging => _dragging || _ctwRunning;
        public float DragTimeLeft => _ctwRunning && _ctwLimit > 0.01f
            ? Mathf.Clamp01(1f - _ctwTimer / _ctwLimit)
            : (_ctwArmed
                ? 1f
                : (DisableDragTimeout ? 1f : (_dragging && _dragLimit > 0.01f ? Mathf.Clamp01(1f - _dragTimer / _dragLimit) : 1f)));

        /// <summary>激活 PAD 级「定格布阵」模式：首次拎珠起计时，期间抬手不结算、可反复抓换多颗灵珠，计时归零或点完成按钮一并结算！</summary>
        public void ArmCtwFreeArrange(float seconds)
        {
            _ctwArmed = true;
            _ctwRunning = false;
            _ctwMovedAny = false;
            _ctwTimer = 0f;
            _ctwLimit = Mathf.Max(2f, seconds);
            SetFeverLevel(2);
            OnCtwStateChanged?.Invoke(true);
        }

        public void FinishCtwNow()
        {
            if (!_ctwArmed && !_ctwRunning) return;
            if (_dragging) _dragPath.Finish();
            bool shouldResolve = _ctwMovedAny || _board.FindMatches(0).Count > 0;
            _ctwArmed = false;
            _ctwRunning = false;
            _ctwMovedAny = false;
            _ctwTimer = 0f;
            if (_dragging)
            {
                _dragging = false;
                _hasSwapped = false;
                _pointerSurface?.ResetPointerState();
                _dragFloatImg.gameObject.SetActive(false);
                if (_dragFloatHaloImg != null) _dragFloatHaloImg.gameObject.SetActive(false);
                if (_dragFloatEnhancedAuraImg != null) _dragFloatEnhancedAuraImg.gameObject.SetActive(false);
                if (_dragFloatEnhancedBadgeImg != null) _dragFloatEnhancedBadgeImg.gameObject.SetActive(false);
                ApplyCellVisual(_dragR, _dragC);
            }
            ClearLiveMatchPreview();
            AudioManager.PlayDragEnd();
            OnCtwStateChanged?.Invoke(false);
            _onDragEnd?.Invoke(shouldResolve);
        }

        private float AnimSpeed => AnimSpeedGetter != null ? Mathf.Max(1f, AnimSpeedGetter()) : 1f;

        public Vector2 CellCenterInBoard(int r, int c) => CellLocalPos(r, c);

        public BattleBoardView(
            BoardModel board,
            BattleLayoutMetrics layout,
            MonoBehaviour host,
            Func<bool> canDrag,
            Func<string, bool> isOrbActive,
            Func<float> dragTimeLimit,
            Action onDragStart,
            Action<bool> onDragEnd)
        {
            _board = board;
            _dragPath = new BoardDragPath(board.Rows, board.Cols, board.IsLocked, ApplyDragSwap);
            _L = layout;
            _host = host;
            _canDrag = canDrag;
            _isOrbActive = isOrbActive;
            _dragTimeLimit = dragTimeLimit;
            _onDragStart = onDragStart;
            _onDragEnd = onDragEnd;
        }

        public void Build(Transform parent)
        {
            int rows = _board.Rows;
            int cols = _board.Cols;
            float containerW = _L.BoardW;
            float containerH = _L.BoardH;
            _cellSize750 = Mathf.Min(containerW / Mathf.Max(1, cols), containerH / Mathf.Max(1, rows));
            _gridW750 = cols * _cellSize750;
            _gridH750 = rows * _cellSize750;
            _gridOffsetX750 = (containerW - _gridW750) * 0.5f;
            _gridOffsetY750 = (containerH - _gridH750) * 0.5f;
            float cell = _cellSize750;
            float pad = BattleLayoutMetrics.BoardFramePad;

            _boardRootRt = UiKit.CreateRect("BoardRoot", parent);
            _L.SetBox(_boardRootRt, _L.BoardX, _L.BoardY, containerW, containerH);

            // 1. 厚奶油雕花外框（向外扩 pad，6×5 与 7×6 严丝合缝共用同一 708×590 容器，绝不挤压上方宠物栏与血条！）
            var frameImg = UiKit.CreateSpriteImage("BoardFrame", _boardRootRt,
                "subpackages/pkg-battle/images/ui/battle/battle_board_panel.png", preserveAspect: false, sliced: true);
            var frt = (RectTransform)frameImg.transform;
            frt.anchorMin = new Vector2(0f, 1f);
            frt.anchorMax = new Vector2(0f, 1f);
            frt.pivot = new Vector2(0f, 1f);
            frt.anchoredPosition = new Vector2(-_L.Px(pad), _L.Px(pad));
            frt.sizeDelta = new Vector2(_L.Px(containerW + pad * 2f), _L.Px(containerH + pad * 2f));

            // 1b. Combo Fever 棋盘外框流金神威光晕（4×超采样中空九宫格，仅高连/高倍时呼吸闪耀，平时关闭零开销）
            var feverSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/board_fever_glow.png");
            _feverGlowImg = UiKit.CreateImage("BoardFeverGlow", _boardRootRt, UiTheme.Hex(0xFFD65E, 0.85f));
            _feverGlowImg.sprite = feverSp != null ? feverSp : UiSprites.RoundedPanel(Color.clear, UiTheme.Hex(0xFFD65E), 22, 6f);
            _feverGlowImg.type = Image.Type.Sliced;
            if (BattleMaterials.Additive != null) _feverGlowImg.material = BattleMaterials.Additive;
            var fvrt = (RectTransform)_feverGlowImg.transform;
            fvrt.anchorMin = new Vector2(0f, 1f);
            fvrt.anchorMax = new Vector2(0f, 1f);
            fvrt.pivot = new Vector2(0f, 1f);
            fvrt.anchoredPosition = new Vector2(-_L.Px(pad + 6f), _L.Px(pad + 6f));
            fvrt.sizeDelta = new Vector2(_L.Px(containerW + (pad + 6f) * 2f), _L.Px(containerH + (pad + 6f) * 2f));
            _feverGlowImg.gameObject.SetActive(false);

            // 1c. 末 3 秒暖琥珀→赤红倒计时紧迫脉冲外框（仅在转珠余时 <= 3s 时浮现，眼不离珠即感知倒计时！）
            _urgencyRimImg = UiKit.CreateImage("UrgencyRimGlow", _boardRootRt, new Color(1.00f, 0.56f, 0.16f, 0f));
            _urgencyRimImg.sprite = UiSprites.RoundedPanel(Color.clear, Color.white, 24, 7.5f);
            _urgencyRimImg.type = Image.Type.Sliced;
            var urt = (RectTransform)_urgencyRimImg.transform;
            urt.anchorMin = new Vector2(0f, 1f);
            urt.anchorMax = new Vector2(0f, 1f);
            urt.pivot = new Vector2(0f, 1f);
            urt.anchoredPosition = new Vector2(-_L.Px(pad + 4f), _L.Px(pad + 4f));
            urt.sizeDelta = new Vector2(_L.Px(containerW + (pad + 4f) * 2f), _L.Px(containerH + (pad + 4f) * 2f));
            _urgencyRimImg.gameObject.SetActive(false);

            // 2. 深墨青玉棋盘格内区（静态 Sub-Canvas + 1 DrawCall BoardGridGraphic 替代 60~84 独立 Tile+Line 节点！）
            _gridRt = UiKit.CreateRect("BoardGrid", _boardRootRt);
            UiKit.Stretch(_gridRt);
            BattleSubCanvas.Attach(_gridRt, interactive: false);
            _gridRt.gameObject.AddComponent<RectMask2D>();
            var recessBg = UiKit.CreateImage("BoardRecess", _gridRt, UiTheme.Hex(0x0F2028, 0.96f));
            UiKit.Stretch((RectTransform)recessBg.transform);

            var tilesLayer = UiKit.CreateRect("TilesLayer", _gridRt);
            UiKit.Stretch(tilesLayer);
            var gridGo = new GameObject("BoardGridMesh", typeof(RectTransform), typeof(CanvasRenderer), typeof(BoardGridGraphic));
            gridGo.transform.SetParent(tilesLayer, false);
            UiKit.Stretch((RectTransform)gridGo.transform);
            var gridGraphic = gridGo.GetComponent<BoardGridGraphic>();
            gridGraphic.Configure(
                rows, cols,
                _L.Px(_gridOffsetX750), _L.Px(_gridOffsetY750), _L.Px(cell), Mathf.Max(1f, _L.Px(1.2f)),
                TileA, TileB, TileBorder);

            // 2b. 灵耀增伤珠同色外发光晕层（独立 Sub-Canvas 1 DrawCall 集中合批，位于珠体正下方，100% 呈现对应珠子本色辉光！）
            _enhancedGlowLayerRt = UiKit.CreateRect("EnhancedGlowLayer", _boardRootRt);
            UiKit.Stretch(_enhancedGlowLayerRt);
            BattleSubCanvas.Attach(_enhancedGlowLayerRt, interactive: false);

            // 3. 珠子层（独立 Sub-Canvas 隔离棋盘珠重绘）+ 独立连消高光环层（Additive 环集中合批 1 DrawCall，绝不打断珠子合批！）
            _orbsLayerRt = UiKit.CreateRect("OrbsLayer", _boardRootRt);
            UiKit.Stretch(_orbsLayerRt);
            BattleSubCanvas.Attach(_orbsLayerRt, interactive: false);

            _previewRingsLayerRt = UiKit.CreateRect("PreviewRingsLayer", _boardRootRt);
            UiKit.Stretch(_previewRingsLayerRt);
            BattleSubCanvas.Attach(_previewRingsLayerRt, interactive: false);

            _orbImgs = new Image[rows, cols];
            _orbRts = new RectTransform[rows, cols];
            _enhancedGlowImgs = new Image[rows, cols];
            _enhancedGlowRts = new RectTransform[rows, cols];
            _enhancedAuraImgs = new Image[rows, cols];
            _enhancedAuraRts = new RectTransform[rows, cols];
            _enhancedImgs = new Image[rows, cols];
            _enhancedRts = new RectTransform[rows, cols];
            _shroudImgs = new Image[rows, cols];
            _rouletteImgs = new Image[rows, cols];
            _rouletteRts = new RectTransform[rows, cols];
            _sealImgs = new Image[rows, cols];
            _thornRingImgs = new Image[rows, cols];
            _thornBadgeRts = new RectTransform[rows, cols];
            _cloudImgs = new Image[rows, cols];
            _cloudRts = new RectTransform[rows, cols];
            _thornVisibleCount = 0;
            _cloudVisibleCount = 0;
            _colorblindLabels = new Text[rows, cols];
            _previewRingImgs = new Image[rows, cols];
            _previewRingRts = new RectTransform[rows, cols];
            _previewMatched = new bool[rows, cols];
            _previewSpecial = new bool[rows, cols];
            _previewMass = new bool[rows, cols];
            _cellEnhancedVisible = new bool[rows, cols];
            _cellEnhancedAuraVisible = new bool[rows, cols];
            _cellOrbActive = new bool[rows, cols];
            _enhancedVisibleCount = 0;
            _slideActive = new bool[rows, cols];
            _slideT = new float[rows, cols];
            _slideFrom = new Vector2[rows, cols];
            _slideTo = new Vector2[rows, cols];
            _activeSlideCount = 0;
            _visualGen.Reset(rows, cols);

            _sealSp = null;
            _shroudSp = null;
            _rouletteSp = null;
            _thornBadgeSp = null;
            _cloudSp = null;
            _dragPoolsBuilt = false;
            _fallbackEnhancedAuraSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura.png");
            _fallbackEnhancedBadgeSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge.png");
            _orbSpriteByEl.Clear();
            _enhancedAuraByEl.Clear();
            _enhancedBadgeByEl.Clear();
            for (int ei = 0; ei < ElementalVfxCatalog.AllOrbElements.Length; ei++)
            {
                string el = ElementalVfxCatalog.AllOrbElements[ei];
                var orbSp = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(el));
                if (orbSp != null) _orbSpriteByEl[el] = orbSp;
                var prof = ElementalVfxCatalog.EnhancedOrbRingOf(el);
                var spAura = AssetLoader.LoadSpriteSync(prof.AuraSpritePath) ?? _fallbackEnhancedAuraSp;
                var spBadge = AssetLoader.LoadSpriteSync(prof.BadgeSpritePath) ?? _fallbackEnhancedBadgeSp;
                if (spAura != null) _enhancedAuraByEl[el] = spAura;
                if (spBadge != null) _enhancedBadgeByEl[el] = spBadge;
            }
            var poisonSp = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath("poison"));
            if (poisonSp != null) _orbSpriteByEl["poison"] = poisonSp;
            _ringSp = BattleMaterials.ThinRingSprite();
            _radialGlowSp = UiSprites.SoftRadialAura();
            _addMat = BattleMaterials.Additive;
            _orbSzPx = _L.Px(cell * 0.92f);
            _enhGlowSzPx = _L.Px(cell * 1.38f);
            _sealSzPx = _L.Px(cell * 0.96f);
            _ringSzPx = _L.Px(cell * 1.04f);
            _enhAuraSzPx = _L.Px(cell * 1.08f);
            _enhSzPx = _L.Px(cell * 0.46f);
            _enhOffPx = _L.Px(cell * 0.25f);
            _shroudSzPx = _L.Px(cell * 0.98f);
            _rouletteSzPx = _L.Px(cell * 1.05f);
            _thornRingSzPx = _L.Px(cell * 1.02f);
            _thornBadgeSzPx = _L.Px(cell * 0.40f);
            _thornOffPx = _L.Px(cell * 0.27f);
            _cloudSzPx = _L.Px(cell * 1.10f);

            // 首帧零浪费构盘：仅同步构建 30~42 颗可见主珠；强化环/预览环/轮盘/暗黑/封印/荆棘/色盲标/仙雾云团均按需惰性创建，
            // 首帧 GO 数从 480~622 直降至 ~45，且彻底消除 60~84 个不可见 Text+Outline 排版开销！
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    var img = UiKit.CreateImage($"Orb_{r}_{c}", _orbsLayerRt, Color.white);
                    img.preserveAspect = true;
                    var ort = (RectTransform)img.transform;
                    ort.anchorMin = ort.anchorMax = new Vector2(0f, 1f);
                    ort.pivot = new Vector2(0.5f, 0.5f);
                    ort.anchoredPosition = CellLocalPos(r, c);
                    ort.sizeDelta = new Vector2(_orbSzPx, _orbSzPx);
                    _orbImgs[r, c] = img;
                    _orbRts[r, c] = ort;
                }
            }

            // 3a. 仙雾云团遮蔽层（位于珠层之上、AI 路径指引之下，独立 Sub-Canvas；具体云团节点按需惰性创建）
            _cloudLayerRt = UiKit.CreateRect("CloudHazardLayer", _boardRootRt);
            UiKit.Stretch(_cloudLayerRt);
            BattleSubCanvas.Attach(_cloudLayerRt, interactive: false);

            // 3a2. AI 灵师天机指路流光轨迹层（拖拽期间自动淡至 65% 陪跑跟手，松手后清空）
            _routeGuideLayerRt = UiKit.CreateRect("RouteGuideLayer", _boardRootRt);
            UiKit.Stretch(_routeGuideLayerRt);
            _routeGuideGroup = _routeGuideLayerRt.gameObject.AddComponent<CanvasGroup>();
            _routeGuideGroup.blocksRaycasts = false;
            _routeGuideGroup.interactable = false;
            _routeGuideLayerRt.gameObject.SetActive(false);

            // 3b. 零 GC 灵力拖尾光带池（24 槽）+ 换珠涟漪池（10 槽）+ 跟手浮珠（拖尾/涟漪池延迟到第 1 帧或首拖按需构建）
            _trailLayerRt = UiKit.CreateRect("DragTrailLayer", _boardRootRt);
            UiKit.Stretch(_trailLayerRt);
            BattleSubCanvas.Attach(_trailLayerRt, interactive: false);
            var trailLayer = _trailLayerRt;
            var ringSp = _ringSp;
            var addMat = _addMat;

            // 位置环只标记逻辑落格；跟手珠略向指尖上方偏移，不能用浮珠位置判定交换。
            _dragFloatHaloImg = UiKit.CreateImage("DragFloatHalo", trailLayer, Color.white);
            _dragFloatHaloImg.sprite = ringSp;
            if (addMat != null) _dragFloatHaloImg.material = addMat;
            _dragFloatHaloRt = (RectTransform)_dragFloatHaloImg.transform;
            _dragFloatHaloRt.anchorMin = _dragFloatHaloRt.anchorMax = new Vector2(0f, 1f);
            _dragFloatHaloRt.pivot = new Vector2(0.5f, 0.5f);
            float haloSzPx = _L.Px(cell * 1.06f);
            _dragFloatHaloRt.sizeDelta = new Vector2(haloSzPx, haloSzPx);
            _dragFloatHaloImg.gameObject.SetActive(false);

            _dragFloatImg = UiKit.CreateImage("DragFloatOrb", trailLayer, Color.white);
            _dragFloatImg.preserveAspect = true;
            _dragFloatRt = (RectTransform)_dragFloatImg.transform;
            _dragFloatRt.anchorMin = _dragFloatRt.anchorMax = new Vector2(0f, 1f);
            _dragFloatRt.pivot = new Vector2(0.5f, 0.5f);
            float floatSzPx = _L.Px(cell * 0.92f * 1.15f);
            _dragFloatRt.sizeDelta = new Vector2(floatSzPx, floatSzPx);
            _dragFloatImg.gameObject.SetActive(false);

            // 浮珠自带同色灵耀光圈与宝石徽记：拖拽增伤珠时在指尖持续清晰辨识！
            float dragAuraSzPx = _L.Px(cell * 1.08f * 1.15f);
            float dragBadgeSzPx = _L.Px(cell * 0.46f * 1.15f);
            float dragBadgeOffPx = _L.Px(cell * 0.25f * 1.15f);
            _dragFloatEnhancedAuraImg = UiKit.CreateImage("DragFloatEnhancedAura", _dragFloatRt, new Color(1f, 1f, 1f, 0.95f));
            _dragFloatEnhancedAuraImg.preserveAspect = true;
            _dragFloatEnhancedAuraRt = UiKit.AnchorCenter((RectTransform)_dragFloatEnhancedAuraImg.transform, 0f, 0f, dragAuraSzPx, dragAuraSzPx);
            _dragFloatEnhancedAuraImg.gameObject.SetActive(false);

            _dragFloatEnhancedBadgeImg = UiKit.CreateImage("DragFloatEnhancedBadge", _dragFloatRt, Color.white);
            _dragFloatEnhancedBadgeImg.preserveAspect = true;
            UiKit.AnchorCenter((RectTransform)_dragFloatEnhancedBadgeImg.transform, dragBadgeOffPx, -dragBadgeOffPx, dragBadgeSzPx, dragBadgeSzPx);
            _dragFloatEnhancedBadgeImg.gameObject.SetActive(false);

            // 4B. PAD 级攻击聚光暗幕 + 原位消珠连击印章层（必须挂在 _boardRootRt 顶层、压在 OrbsLayer 之上，否则会被灵珠遮挡！）
            var dimLayerRt = UiKit.CreateRect("AttackFocusDimLayer", _boardRootRt);
            UiKit.Stretch(dimLayerRt);
            BattleSubCanvas.Attach(dimLayerRt, interactive: false);
            _attackFocusDimImg = UiKit.CreateImage("AttackFocusDim", dimLayerRt, new Color(0.03f, 0.06f, 0.10f, 0f));
            UiKit.Stretch((RectTransform)_attackFocusDimImg.transform);
            _attackFocusDimImg.gameObject.SetActive(false);

            _comboStampLayerRt = UiKit.CreateRect("BoardComboStampLayer", _boardRootRt);
            UiKit.Stretch(_comboStampLayerRt);
            BattleSubCanvas.Attach(_comboStampLayerRt, interactive: false);

            // 5. 透明触摸接收面（稍向外扩 12px 边缘容错 + 真机硬件抬手看门狗与单指锁定）
            var surfaceImg = UiKit.CreateImage("BoardTouchSurface", _boardRootRt, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)surfaceImg.transform, -12, -12, -12, -12);
            var surface = surfaceImg.gameObject.AddComponent<BoardPointerSurface>();
            _pointerSurface = surface;
            surface.IsDraggingProvider = () => _dragging;
            surface.OnDown = HandlePointerDown;
            surface.OnMove = HandlePointerMove;
            surface.OnUp = HandlePointerUp;

            SyncAllSprites();
        }

        public Vector2 WorldPos750Of(BoardCell cell)
        {
            float csz = _cellSize750;
            return new Vector2(
                _L.BoardX + _gridOffsetX750 + cell.C * csz + csz * 0.5f,
                _L.BoardY + _gridOffsetY750 + cell.R * csz + csz * 0.5f);
        }

        private Vector2 CellLocalPos(int r, int c)
        {
            float csz = _cellSize750;
            return new Vector2(
                _L.Px(_gridOffsetX750 + c * csz + csz * 0.5f),
                -_L.Px(_gridOffsetY750 + r * csz + csz * 0.5f));
        }

        private Sprite ResolveOrbSprite(string orb)
        {
            if (string.IsNullOrEmpty(orb)) return null;
            if (_orbSpriteByEl.TryGetValue(orb, out var cached) && cached != null) return cached;
            var loaded = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(orb));
            if (loaded != null) _orbSpriteByEl[orb] = loaded;
            return loaded;
        }

        private Sprite ResolveEnhancedAuraSprite(string orb)
        {
            if (!string.IsNullOrEmpty(orb) && _enhancedAuraByEl.TryGetValue(orb, out var sp) && sp != null)
                return sp;
            return _fallbackEnhancedAuraSp;
        }

        private Sprite ResolveEnhancedBadgeSprite(string orb)
        {
            if (!string.IsNullOrEmpty(orb) && _enhancedBadgeByEl.TryGetValue(orb, out var sp) && sp != null)
                return sp;
            return _fallbackEnhancedBadgeSp;
        }

        /// <summary>Combo Fever 棋盘边框神威光晕控制（0 关闭 / 1 鎏金暖涌 / 2 烈焰紫金核爆）。</summary>
        public void SetFeverLevel(int level)
        {
            _feverLevel = Mathf.Clamp(level, 0, 2);
            if (_feverGlowImg == null) return;
            _feverGlowImg.gameObject.SetActive(_feverLevel > 0);
            if (_feverLevel == 1)
            {
                _feverGlowImg.color = UiTheme.Hex(0xFFD65E, 0.72f);
            }
            else if (_feverLevel >= 2)
            {
                _feverGlowImg.color = UiTheme.Hex(0xFF9844, 0.92f);
            }
        }

        public void SyncAllSprites()
        {
            _visualGen.AdvanceGeneration();
            for (int r = 0; r < _board.Rows; r++)
            {
                for (int c = 0; c < _board.Cols; c++)
                {
                    StopSlideTween(r, c);
                    _orbRts[r, c].anchoredPosition = CellLocalPos(r, c);
                    _orbRts[r, c].localScale = Vector3.one;
                    ApplyCellVisual(r, c);
                }
            }
        }

        public void RefreshOrbStates()
        {
            for (int r = 0; r < _board.Rows; r++)
            {
                for (int c = 0; c < _board.Cols; c++)
                {
                    ApplyCellVisual(r, c);
                }
            }
        }

        /// <summary>第 1 帧静默预热拖拽拖尾与换珠涟漪池（首帧不占点击响应时间，首次拖拽前已就绪）。</summary>
        public void WarmDragPools() => EnsureDragPoolsBuilt();

        /// <summary>第 2~3 帧分批预热连消预览环（每批 3~4 行，首拖零实时创建开销）。</summary>
        public void WarmPreviewRingsBatch(int startRow, int rowCount)
        {
            if (_board == null || _previewRingImgs == null || _previewRingsLayerRt == null) return;
            int endRow = Math.Min(_board.Rows, startRow + rowCount);
            int cols = _board.Cols;
            for (int r = Math.Max(0, startRow); r < endRow; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    EnsurePreviewRing(r, c);
                }
            }
        }

        private void EnsureDragPoolsBuilt()
        {
            if (_dragPoolsBuilt || _trailLayerRt == null) return;
            _dragPoolsBuilt = true;
            float cell = _cellSize750;
            var haloSp = _radialGlowSp ?? UiSprites.SoftRadialAura();
            var ringSp = _ringSp ?? BattleMaterials.ThinRingSprite();
            var addMat = _addMat ?? BattleMaterials.Additive;
            float beadSzPx = _L.Px(cell * 0.78f);
            for (int i = 0; i < TrailPoolSize; i++)
            {
                var bImg = UiKit.CreateImage($"Trail_{i}", _trailLayerRt, Color.white);
                bImg.sprite = haloSp;
                if (addMat != null) bImg.material = addMat;
                var brt = (RectTransform)bImg.transform;
                brt.anchorMin = brt.anchorMax = new Vector2(0f, 1f);
                brt.pivot = new Vector2(0.5f, 0.5f);
                brt.sizeDelta = new Vector2(beadSzPx, beadSzPx);
                bImg.gameObject.SetActive(false);
                _trailPool[i] = new TrailBead
                {
                    Img = bImg,
                    Rt = brt,
                    BaseSzPx = beadSzPx,
                    Active = false,
                };
            }
            float rippleSzPx = _L.Px(cell * 0.96f);
            for (int i = 0; i < SwapRipplePoolSize; i++)
            {
                var rImg = UiKit.CreateImage($"SwapRipple_{i}", _trailLayerRt, Color.white);
                rImg.sprite = ringSp;
                if (addMat != null) rImg.material = addMat;
                var rrt = (RectTransform)rImg.transform;
                rrt.anchorMin = rrt.anchorMax = new Vector2(0f, 1f);
                rrt.pivot = new Vector2(0.5f, 0.5f);
                rrt.sizeDelta = new Vector2(rippleSzPx, rippleSzPx);
                rImg.gameObject.SetActive(false);
                _swapRipplePool[i] = new SwapRipple
                {
                    Img = rImg,
                    Rt = rrt,
                    BaseSzPx = rippleSzPx,
                    Active = false,
                };
            }
        }

        private void EnsureEnhancedVisuals(int r, int c)
        {
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return;
            if (_enhancedGlowImgs[r, c] == null && _enhancedGlowLayerRt != null)
            {
                var enhGlow = UiKit.CreateImage($"EnhancedGlow_{r}_{c}", _enhancedGlowLayerRt, Color.clear);
                enhGlow.sprite = _radialGlowSp ?? UiSprites.SoftRadialAura();
                if (_addMat != null) enhGlow.material = _addMat;
                var egrt = (RectTransform)enhGlow.transform;
                egrt.anchorMin = egrt.anchorMax = new Vector2(0f, 1f);
                egrt.pivot = new Vector2(0.5f, 0.5f);
                egrt.anchoredPosition = ort.anchoredPosition;
                egrt.sizeDelta = new Vector2(_enhGlowSzPx, _enhGlowSzPx);
                enhGlow.gameObject.SetActive(false);
                _enhancedGlowImgs[r, c] = enhGlow;
                _enhancedGlowRts[r, c] = egrt;
            }
            if (_enhancedAuraImgs[r, c] == null)
            {
                var enhAura = UiKit.CreateImage($"EnhancedAura_{r}_{c}", ort, new Color(1f, 1f, 1f, 0.86f));
                enhAura.sprite = _fallbackEnhancedAuraSp;
                enhAura.preserveAspect = true;
                var eart = UiKit.AnchorCenter((RectTransform)enhAura.transform, 0f, 0f, _enhAuraSzPx, _enhAuraSzPx);
                enhAura.gameObject.SetActive(false);
                _enhancedAuraImgs[r, c] = enhAura;
                _enhancedAuraRts[r, c] = eart;
            }
            if (_enhancedImgs[r, c] == null)
            {
                var enh = UiKit.CreateImage($"Enhanced_{r}_{c}", ort, Color.white);
                enh.sprite = _fallbackEnhancedBadgeSp;
                enh.preserveAspect = true;
                var ert = UiKit.AnchorCenter((RectTransform)enh.transform, _enhOffPx, -_enhOffPx, _enhSzPx, _enhSzPx);
                enh.gameObject.SetActive(false);
                _enhancedImgs[r, c] = enh;
                _enhancedRts[r, c] = ert;
            }
        }

        private Image EnsurePreviewRing(int r, int c)
        {
            if (_previewRingImgs[r, c] != null) return _previewRingImgs[r, c];
            if (_previewRingsLayerRt == null) return null;
            var pRing = UiKit.CreateImage($"PreviewRing_{r}_{c}", _previewRingsLayerRt, UiTheme.Hex(0xFFE57F, 0.92f));
            pRing.sprite = _ringSp ?? BattleMaterials.ThinRingSprite();
            if (_addMat != null) pRing.material = _addMat;
            var prt = (RectTransform)pRing.transform;
            prt.anchorMin = prt.anchorMax = new Vector2(0f, 1f);
            prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = CellLocalPos(r, c);
            prt.sizeDelta = new Vector2(_ringSzPx, _ringSzPx);
            pRing.gameObject.SetActive(false);
            _previewRingImgs[r, c] = pRing;
            _previewRingRts[r, c] = prt;
            return pRing;
        }

        private Image EnsureSeal(int r, int c)
        {
            if (_sealImgs[r, c] != null) return _sealImgs[r, c];
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return null;
            if (_sealSp == null)
            {
                _sealSp = AssetLoader.LoadSpriteSync("images/fx/t0_board_chain_lock.png")
                    ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_orb_seal.png");
            }
            var seal = UiKit.CreateImage($"Seal_{r}_{c}", ort, Color.white);
            seal.sprite = _sealSp;
            seal.preserveAspect = true;
            UiKit.AnchorCenter((RectTransform)seal.transform, 0f, 0f, _sealSzPx * 1.04f, _sealSzPx * 1.04f);
            seal.gameObject.SetActive(false);
            _sealImgs[r, c] = seal;
            return seal;
        }

        private Image EnsureShroud(int r, int c)
        {
            if (_shroudImgs[r, c] != null) return _shroudImgs[r, c];
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return null;
            if (_shroudSp == null) _shroudSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/orb_blind_shroud.png");
            var shroud = UiKit.CreateImage($"Shroud_{r}_{c}", ort, Color.white);
            shroud.sprite = _shroudSp;
            shroud.preserveAspect = true;
            UiKit.AnchorCenter((RectTransform)shroud.transform, 0f, 0f, _shroudSzPx, _shroudSzPx);
            shroud.gameObject.SetActive(false);
            _shroudImgs[r, c] = shroud;
            return shroud;
        }

        private Image EnsureRoulette(int r, int c)
        {
            if (_rouletteImgs[r, c] != null) return _rouletteImgs[r, c];
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return null;
            if (_rouletteSp == null) _rouletteSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/orb_roulette_ring.png");
            var roul = UiKit.CreateImage($"Roulette_{r}_{c}", ort, Color.white);
            roul.sprite = _rouletteSp != null ? _rouletteSp : (_ringSp ?? BattleMaterials.ThinRingSprite());
            roul.preserveAspect = true;
            var rrt = UiKit.AnchorCenter((RectTransform)roul.transform, 0f, 0f, _rouletteSzPx, _rouletteSzPx);
            roul.gameObject.SetActive(false);
            _rouletteImgs[r, c] = roul;
            _rouletteRts[r, c] = rrt;
            return roul;
        }

        private void EnsureThorn(int r, int c)
        {
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return;
            if (_thornRingImgs[r, c] == null)
            {
                var thornRing = UiKit.CreateImage($"ThornRing_{r}_{c}", ort, UiTheme.Hex(0xFF335C, 0.94f));
                thornRing.sprite = _ringSp ?? BattleMaterials.ThinRingSprite();
                UiKit.AnchorCenter((RectTransform)thornRing.transform, 0f, 0f, _thornRingSzPx, _thornRingSzPx);
                thornRing.gameObject.SetActive(false);
                _thornRingImgs[r, c] = thornRing;
            }
            if (_thornBadgeRts[r, c] == null)
            {
                if (_thornBadgeSp == null)
                    _thornBadgeSp = UiSprites.Circle(UiTheme.Hex(0x6E0B20, 0.96f), UiTheme.Hex(0xFF8AA0), 2.2f, 64);
                var tBadgeImg = UiKit.CreateImage($"ThornBadge_{r}_{c}", ort, Color.white);
                tBadgeImg.sprite = _thornBadgeSp;
                var tbrt = UiKit.AnchorCenter((RectTransform)tBadgeImg.transform, -_thornOffPx, _thornOffPx, _thornBadgeSzPx, _thornBadgeSzPx);
                var tTxt = UiKit.CreateText("K", tbrt, "棘", _L.FontPx(21f), UiTheme.Hex(0xFFF3F6), TextAnchor.MiddleCenter, false, true);
                tTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                tTxt.verticalOverflow = VerticalWrapMode.Overflow;
                UiKit.Stretch((RectTransform)tTxt.transform);
                UiKit.AddOutline(tTxt, UiTheme.Hex(0x28040C, 0.96f), 1.8f);
                tbrt.gameObject.SetActive(false);
                _thornBadgeRts[r, c] = tbrt;
            }
        }

        private Text EnsureColorblindLabel(int r, int c)
        {
            if (_colorblindLabels[r, c] != null) return _colorblindLabels[r, c];
            var ort = _orbRts != null ? _orbRts[r, c] : null;
            if (ort == null) return null;
            var cbTxt = UiKit.CreateText($"Cb_{r}_{c}", ort, "", _L.FontPx(22f), UiTheme.Hex(0xFFFDF2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)cbTxt.transform, 0f, 0f, _orbSzPx * 0.80f, _orbSzPx * 0.80f);
            UiKit.AddOutline(cbTxt, UiTheme.Hex(0x071218, 0.98f), 2.4f);
            cbTxt.gameObject.SetActive(false);
            _colorblindLabels[r, c] = cbTxt;
            return cbTxt;
        }

        private Image EnsureCloud(int r, int c)
        {
            if (_cloudImgs[r, c] != null) return _cloudImgs[r, c];
            if (_cloudLayerRt == null) return null;
            if (_cloudSp == null)
            {
                _cloudSp = AssetLoader.LoadSpriteSync("images/fx/t0_board_ink_mist.png")
                    ?? UiSprites.SoftRadialAura();
            }
            // T0 手绘青墨灵雾云团（半透流转青绿仙雾 + 金纹符箓，彻底替代旧版死白实心方块！）
            var cImg = UiKit.CreateImage($"Cloud_{r}_{c}", _cloudLayerRt, new Color(0.92f, 0.99f, 0.97f, 0.90f));
            cImg.sprite = _cloudSp;
            cImg.preserveAspect = true;
            var crt = (RectTransform)cImg.transform;
            crt.anchorMin = crt.anchorMax = new Vector2(0f, 1f);
            crt.pivot = new Vector2(0.5f, 0.5f);
            crt.anchoredPosition = CellLocalPos(r, c);
            float mistSz = _cloudSzPx * 1.18f;
            crt.sizeDelta = new Vector2(mistSz, mistSz);
            crt.localEulerAngles = new Vector3(0f, 0f, (r * 73f + c * 137f) % 360f);
            cImg.gameObject.SetActive(false);
            _cloudImgs[r, c] = cImg;
            _cloudRts[r, c] = crt;
            return cImg;
        }

        private void ApplyCellVisual(int r, int c)
        {
            string orb = _board.Get(r, c);
            var img = _orbImgs[r, c];
            var seal = _sealImgs != null ? _sealImgs[r, c] : null;
            var enhAura = _enhancedAuraImgs != null ? _enhancedAuraImgs[r, c] : null;
            var enh = _enhancedImgs != null ? _enhancedImgs[r, c] : null;
            var shroud = _shroudImgs != null ? _shroudImgs[r, c] : null;
            var roul = _rouletteImgs != null ? _rouletteImgs[r, c] : null;
            var thornRing = _thornRingImgs != null ? _thornRingImgs[r, c] : null;
            var thornBadge = _thornBadgeRts != null ? _thornBadgeRts[r, c] : null;
            bool clouded = _board.IsClouded(r, c);
            var cloudImg = clouded ? EnsureCloud(r, c) : (_cloudImgs != null ? _cloudImgs[r, c] : null);
            if (cloudImg != null && cloudImg.gameObject.activeSelf != clouded)
            {
                cloudImg.gameObject.SetActive(clouded);
                _cloudVisibleCount = Math.Max(0, _cloudVisibleCount + (clouded ? 1 : -1));
            }
            // 同波次消除缩隐中的格子禁止被 L字/十字 触发的 RefreshOrbStates 中途复活闪烁
            if (_visualGen.IsCellClearing(r, c))
            {
                return;
            }
            if (string.IsNullOrEmpty(orb))
            {
                if (img.enabled) img.enabled = false;
                if (seal != null && seal.gameObject.activeSelf) seal.gameObject.SetActive(false);
                if (_enhancedGlowImgs != null && _enhancedGlowImgs[r, c] != null && _enhancedGlowImgs[r, c].gameObject.activeSelf)
                    _enhancedGlowImgs[r, c].gameObject.SetActive(false);
                if (enhAura != null && enhAura.gameObject.activeSelf) enhAura.gameObject.SetActive(false);
                if (enh != null && enh.gameObject.activeSelf) enh.gameObject.SetActive(false);
                if (shroud != null && shroud.gameObject.activeSelf) shroud.gameObject.SetActive(false);
                if (roul != null && roul.gameObject.activeSelf) roul.gameObject.SetActive(false);
                if (thornRing != null && thornRing.gameObject.activeSelf)
                {
                    thornRing.gameObject.SetActive(false);
                    _thornVisibleCount = Math.Max(0, _thornVisibleCount - 1);
                }
                if (thornBadge != null && thornBadge.gameObject.activeSelf) thornBadge.gameObject.SetActive(false);
                if (_colorblindLabels != null && _colorblindLabels[r, c] != null && _colorblindLabels[r, c].gameObject.activeSelf)
                    _colorblindLabels[r, c].gameObject.SetActive(false);
                UpdateCellEnhancedTracking(r, c, false, false, false);
                return;
            }
            if (!img.enabled) img.enabled = true;
            var sp = ResolveOrbSprite(orb);
            if (img.sprite != sp) img.sprite = sp;

            bool locked = _board.IsLocked(r, c);
            bool enhanced = _board.IsEnhanced(r, c);
            bool shrouded = _board.IsShrouded(r, c);
            bool roulette = _board.IsRoulette(r, c);
            bool active = _isOrbActive == null || _isOrbActive(orb);
            bool isDraggedCell = _dragging && r == _dragR && c == _dragC;

            bool isTutorialDimmed = _tutorialLitCells != null && _tutorialLitCells.Count > 0
                && !isDraggedCell && !_tutorialLitCells.Contains(r * 16 + c);

            Color targetCol;
            if (isDraggedCell) targetCol = new Color(1f, 1f, 1f, 0.35f);
            else if (locked) targetCol = SealedTint;
            else if (isTutorialDimmed) targetCol = new Color(0.48f, 0.52f, 0.56f, 1f);
            else if (!active) targetCol = OffTeamTint;
            else targetCol = sp != null ? Color.white : UiTheme.ElementColor(orb);
            if (img.color != targetCol) img.color = targetCol;

            if (locked) seal = EnsureSeal(r, c);
            if (seal != null && seal.gameObject.activeSelf != locked) seal.gameObject.SetActive(locked);

            bool showEnhanced = enhanced && !shrouded && !isDraggedCell;
            bool showAura = showEnhanced && !roulette;
            if (showEnhanced)
            {
                EnsureEnhancedVisuals(r, c);
                enhAura = _enhancedAuraImgs[r, c];
                enh = _enhancedImgs[r, c];
            }
            var enhGlow = _enhancedGlowImgs != null ? _enhancedGlowImgs[r, c] : null;
            if (enhGlow != null)
            {
                if (showAura)
                {
                    var prof = ElementalVfxCatalog.EnhancedOrbRingOf(orb);
                    Color gc = UiTheme.Hex(prof.SurgeGlowHex, active ? 0.68f : 0.34f);
                    enhGlow.color = gc;
                    if (_enhancedGlowRts != null && _enhancedGlowRts[r, c] != null && _orbRts != null && _orbRts[r, c] != null)
                    {
                        _enhancedGlowRts[r, c].anchoredPosition = _orbRts[r, c].anchoredPosition;
                    }
                }
                if (enhGlow.gameObject.activeSelf != showAura) enhGlow.gameObject.SetActive(showAura);
            }
            if (enhAura != null)
            {
                if (showAura)
                {
                    var elAuraSp = ResolveEnhancedAuraSprite(orb);
                    if (enhAura.sprite != elAuraSp) enhAura.sprite = elAuraSp;
                    // 若队伍该属性未上场，灵环同步适度降明，保持与珠体层级一致
                    enhAura.color = new Color(1f, 1f, 1f, active ? 0.88f : 0.48f);
                }
                if (enhAura.gameObject.activeSelf != showAura) enhAura.gameObject.SetActive(showAura);
            }
            if (enh != null)
            {
                if (showEnhanced)
                {
                    var elBadgeSp = ResolveEnhancedBadgeSprite(orb);
                    if (enh.sprite != elBadgeSp) enh.sprite = elBadgeSp;
                    enh.color = active ? Color.white : new Color(1f, 1f, 1f, 0.56f);
                }
                if (enh.gameObject.activeSelf != showEnhanced) enh.gameObject.SetActive(showEnhanced);
            }
            UpdateCellEnhancedTracking(r, c, showEnhanced, showAura, active);

            bool showShroud = shrouded && !isDraggedCell;
            if (showShroud) shroud = EnsureShroud(r, c);
            if (shroud != null && shroud.gameObject.activeSelf != showShroud) shroud.gameObject.SetActive(showShroud);

            if (roulette) roul = EnsureRoulette(r, c);
            if (roul != null && roul.gameObject.activeSelf != roulette) roul.gameObject.SetActive(roulette);

            bool showThorn = _board.IsThorn(r, c) && !shrouded && !isDraggedCell;
            if (showThorn)
            {
                EnsureThorn(r, c);
                thornRing = _thornRingImgs[r, c];
                thornBadge = _thornBadgeRts[r, c];
            }
            if (thornRing != null && thornRing.gameObject.activeSelf != showThorn)
            {
                thornRing.gameObject.SetActive(showThorn);
                _thornVisibleCount = Math.Max(0, _thornVisibleCount + (showThorn ? 1 : -1));
            }
            if (thornBadge != null && thornBadge.gameObject.activeSelf != showThorn) thornBadge.gameObject.SetActive(showThorn);

            bool showCb = CombatPreferences.OrbColorblindLabels && !shrouded && !isDraggedCell && !string.IsNullOrEmpty(orb);
            var cb = showCb ? EnsureColorblindLabel(r, c) : (_colorblindLabels != null ? _colorblindLabels[r, c] : null);
            if (cb != null)
            {
                if (showCb)
                {
                    string kanji = CombatPreferences.OrbShortKanji(orb);
                    if (cb.text != kanji) cb.text = kanji;
                }
                if (cb.gameObject.activeSelf != showCb) cb.gameObject.SetActive(showCb);
            }
        }

        private void UpdateCellEnhancedTracking(int r, int c, bool showEnhanced, bool showAura, bool active)
        {
            if (_cellEnhancedVisible == null) return;
            bool prev = _cellEnhancedVisible[r, c];
            if (prev != showEnhanced)
            {
                _cellEnhancedVisible[r, c] = showEnhanced;
                _enhancedVisibleCount += showEnhanced ? 1 : -1;
                if (_enhancedVisibleCount < 0) _enhancedVisibleCount = 0;
            }
            _cellEnhancedAuraVisible[r, c] = showAura;
            _cellOrbActive[r, c] = active;
        }

        public void Update(float dt)
        {
            UpdateTrailPool(dt);
            UpdateSwapRipplePool(dt);
            if (_activeSlideCount > 0) UpdateNeighborSlides(dt);
            _feverPulseT += dt;

            if (_feverLevel > 0 && _feverGlowImg != null && _feverGlowImg.gameObject.activeSelf)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(_feverPulseT * (_feverLevel >= 2 ? 7.5f : 4.2f));
                Color c = _feverLevel >= 2
                    ? Color.Lerp(UiTheme.Hex(0xFF9438), UiTheme.Hex(0xF0A6FF), pulse * 0.55f)
                    : UiTheme.Hex(0xFFE066);
                c.a = (_feverLevel >= 2 ? 0.65f : 0.44f) + pulse * 0.32f;
                _feverGlowImg.color = c;
            }

            // 灵耀增伤珠：仅遍历可见增伤珠槽位（盘面无增伤珠时 0 循环开销；免 84 次 C++ activeSelf 查询与 42 次委托调用！）
            if (_enhancedVisibleCount > 0 && _enhancedRts != null)
            {
                int rows = _board.Rows;
                int cols = _board.Cols;
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        if (!_cellEnhancedVisible[r, c] || _enhancedRts[r, c] == null) continue;
                        bool matchedLive = _previewMatched != null && _previewMatched[r, c];
                        float wave = 0.5f + 0.5f * Mathf.Sin(_feverPulseT * (matchedLive ? 8.5f : 3.8f) + r * 1.1f + c * 0.7f);
                        float tw = matchedLive ? (1.02f + 0.16f * wave) : (0.94f + 0.12f * wave);
                        _enhancedRts[r, c].localScale = Vector3.one * tw;

                        if (_cellEnhancedAuraVisible[r, c] && _enhancedAuraImgs != null && _enhancedAuraImgs[r, c] != null)
                        {
                            float auraWave = 0.5f + 0.5f * Mathf.Sin(_feverPulseT * 4.2f + r * 0.9f + c * 1.3f);
                            float rotDeg = -(_feverPulseT * (matchedLive ? 110f : 38f) + (r * 7 + c) * 23f) % 360f;
                            _enhancedAuraRts[r, c].localEulerAngles = new Vector3(0f, 0f, rotDeg);
                            _enhancedAuraRts[r, c].localScale = Vector3.one * (matchedLive ? (1.06f + 0.08f * auraWave) : (0.98f + 0.05f * auraWave));
                            bool cellActive = _cellOrbActive[r, c];
                            float baseAlpha = matchedLive ? 1.0f : (cellActive ? (0.76f + 0.20f * auraWave) : (0.42f + 0.12f * auraWave));
                            // 保持纯白乘法（1,1,1,a），完整呈现六色独立手绘元素灵环本色，杜绝统一偏黄染色！
                            _enhancedAuraImgs[r, c].color = new Color(1f, 1f, 1f, baseAlpha);
                        }
                        if (_cellEnhancedAuraVisible[r, c] && _enhancedGlowImgs != null && _enhancedGlowImgs[r, c] != null)
                        {
                            float gWave = 0.5f + 0.5f * Mathf.Sin(_feverPulseT * (matchedLive ? 8.0f : 3.6f) + r * 0.9f + c * 1.3f);
                            string cellOrb = _board.Get(r, c);
                            bool cellActive = _cellOrbActive[r, c];
                            var prof = ElementalVfxCatalog.EnhancedOrbRingOf(cellOrb);
                            float glowAlpha = matchedLive ? (0.76f + 0.20f * gWave) : (cellActive ? (0.52f + 0.24f * gWave) : (0.24f + 0.10f * gWave));
                            _enhancedGlowImgs[r, c].color = UiTheme.Hex(prof.SurgeGlowHex, glowAlpha);
                            var grt = _enhancedGlowRts[r, c];
                            if (grt != null && _orbRts != null && _orbRts[r, c] != null)
                            {
                                grt.anchoredPosition = _orbRts[r, c].anchoredPosition;
                                float gSc = matchedLive ? (1.08f + 0.12f * gWave) : (0.96f + 0.10f * gWave);
                                grt.localScale = _orbRts[r, c].localScale * gSc;
                            }
                        }
                    }
                }
            }
            if (_dragging && _dragFloatEnhancedAuraRt != null && _dragFloatEnhancedAuraImg.gameObject.activeSelf)
            {
                float dragRot = -(_feverPulseT * 85f) % 360f;
                _dragFloatEnhancedAuraRt.localEulerAngles = new Vector3(0f, 0f, dragRot);
            }

            // 轮盘旋转环平滑自转 & 玩家可操作期间每 1.2s 自动切色（零 GC）
            if (_board.HasRoulette())
            {
                _rouletteSpinDeg = (_rouletteSpinDeg + dt * 95f) % 360f;
                int rows = _board.Rows;
                int cols = _board.Cols;
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < cols; c++)
                    {
                        if (_rouletteRts[r, c] != null && _rouletteImgs[r, c].gameObject.activeSelf)
                        {
                            _rouletteRts[r, c].localRotation = Quaternion.Euler(0f, 0f, -_rouletteSpinDeg);
                        }
                    }
                }
                if (_dragging || (_canDrag != null && _canDrag()))
                {
                    _rouletteTickAccum += dt;
                    if (_rouletteTickAccum >= RouletteTickIntervalSec)
                    {
                        _rouletteTickAccum -= RouletteTickIntervalSec;
                        var changed = _board.TickRoulette(_dragging ? _dragR : -1, _dragging ? _dragC : -1);
                        if (changed.Count > 0)
                        {
                            for (int i = 0; i < changed.Count; i++) ApplyCellVisual(changed[i].R, changed[i].C);
                            if (_dragging || _ctwRunning) RefreshLiveMatchPreview();
                        }
                    }
                }
            }

            if (_cloudVisibleCount > 0 && _cloudRts != null)
            {
                int cRows = _board.Rows;
                int cCols = _board.Cols;
                for (int r = 0; r < cRows; r++)
                {
                    for (int c = 0; c < cCols; c++)
                    {
                        if (_cloudImgs[r, c] != null && _cloudImgs[r, c].gameObject.activeSelf)
                        {
                            float phase = r * 0.9f + c * 1.3f;
                            float bob = Mathf.Sin(_feverPulseT * 1.8f + phase);
                            _cloudRts[r, c].localScale = Vector3.one * (0.98f + 0.055f * bob);
                            float spinDir = ((r + c) & 1) == 0 ? 14f : -12f;
                            _cloudRts[r, c].localEulerAngles = new Vector3(0f, 0f, (r * 73f + c * 137f) + _feverPulseT * spinDir);
                            var cc = _cloudImgs[r, c].color;
                            cc.a = 0.82f + 0.12f * Mathf.Sin(_feverPulseT * 2.2f + phase);
                            _cloudImgs[r, c].color = cc;
                        }
                    }
                }
            }

            if (_routeGuideActive && _routeGuideGroup != null)
            {
                _routeGuidePulseT += dt;
                float baseAlpha = (_dragging || _ctwRunning) ? 0.62f : 0.94f;
                _routeGuideGroup.alpha = baseAlpha + 0.06f * Mathf.Sin(_routeGuidePulseT * 5.2f);
                float beaconSc = 1f + 0.09f * Mathf.Sin(_routeGuidePulseT * 6.0f);
                if (_routeStartBeaconRt != null) _routeStartBeaconRt.localScale = Vector3.one * beaconSc;
                if (_routeEndBeaconRt != null) _routeEndBeaconRt.localScale = Vector3.one * (1f + 0.06f * Mathf.Cos(_routeGuidePulseT * 5.2f));
            }

            // PAD 级出招聚光暗幕平滑过渡 & 原位连击印章弹跳入场
            if (_attackFocusDimImg != null)
            {
                if (Mathf.Abs(_attackFocusDimAlpha - _attackFocusDimTarget) > 0.002f)
                {
                    _attackFocusDimAlpha = Mathf.MoveTowards(_attackFocusDimAlpha, _attackFocusDimTarget, dt * 3.2f);
                    bool showDim = _attackFocusDimAlpha > 0.003f;
                    if (_attackFocusDimImg.gameObject.activeSelf != showDim) _attackFocusDimImg.gameObject.SetActive(showDim);
                    if (showDim) _attackFocusDimImg.color = new Color(0.03f, 0.06f, 0.10f, _attackFocusDimAlpha);
                }
            }
            for (int i = 0; i < _boardComboStamps.Count; i++)
            {
                var st = _boardComboStamps[i];
                if (st.Rt == null) continue;
                st.Age += dt;
                float sc;
                if (st.Age <= 0.20f)
                {
                    float u = Mathf.Clamp01(st.Age / 0.20f);
                    sc = Mathf.LerpUnclamped(0.45f, st.SettleScale, BattleEasings.OutBack(u));
                }
                else if (st.PulseT > 0f)
                {
                    st.PulseT = Mathf.Max(0f, st.PulseT - dt);
                    float pu = Mathf.Sin(Mathf.Clamp01(st.PulseT / 0.14f) * Mathf.PI);
                    sc = st.SettleScale * (1f + 0.11f * pu);
                }
                else
                {
                    sc = st.SettleScale;
                }
                st.Rt.localScale = Vector3.one * sc;
                if (st.Cg != null) st.Cg.alpha = st.BaseAlpha;
            }

            if (_ctwRunning)
            {
                _previewPulseT += dt;
                UpdatePreviewRingPulse();
                _ctwTimer += dt;
                UpdateUrgencyRimPulse(Mathf.Max(0f, _ctwLimit - _ctwTimer), 2.5f);
                if (_ctwTimer >= _ctwLimit)
                {
                    FinishCtwNow();
                }
            }
            else if (_dragging)
            {
                _previewPulseT += dt;
                UpdatePreviewRingPulse();
                if (_hasSwapped && !DisableDragTimeout)
                {
                    _dragTimer += dt;
                    UpdateUrgencyRimPulse(Mathf.Max(0f, _dragLimit - _dragTimer), 3.0f);
                    if (_dragTimer >= _dragLimit)
                    {
                        EndDrag();
                    }
                }
                else
                {
                    UpdateUrgencyRimPulse(99f, 3.0f);
                }
            }
            else
            {
                UpdateUrgencyRimPulse(99f, 3.0f);
            }
        }

        private void UpdateUrgencyRimPulse(float remSec, float warnThresholdSec)
        {
            if (_urgencyRimImg == null) return;
            bool urgent = remSec <= warnThresholdSec;
            if (!urgent)
            {
                if (_urgencyRimImg.gameObject.activeSelf) _urgencyRimImg.gameObject.SetActive(false);
                return;
            }
            if (!_urgencyRimImg.gameObject.activeSelf) _urgencyRimImg.gameObject.SetActive(true);
            float t = 1f - Mathf.Clamp01(remSec / Mathf.Max(0.1f, warnThresholdSec));
            float freq = Mathf.Lerp(7.5f, 16.0f, t);
            float wave = 0.50f + 0.50f * Mathf.Sin(_feverPulseT * freq);
            Color c = Color.Lerp(UiTheme.Hex(0xFFB338), UiTheme.Hex(0xFF3E38), t);
            c.a = Mathf.Lerp(0.28f, 0.82f, t) * (0.45f + 0.55f * wave);
            _urgencyRimImg.color = c;
        }

        public void CancelDrag()
        {
            if (_ctwArmed || _ctwRunning)
            {
                _ctwArmed = false;
                _ctwRunning = false;
                _ctwMovedAny = false;
                _ctwTimer = 0f;
                OnCtwStateChanged?.Invoke(false);
            }
            if (!_dragging) return;
            _dragging = false;
            _hasSwapped = false;
            _pointerSurface?.ResetPointerState();
            _dragFloatImg.gameObject.SetActive(false);
            if (_dragFloatHaloImg != null) _dragFloatHaloImg.gameObject.SetActive(false);
            if (_dragFloatEnhancedAuraImg != null) _dragFloatEnhancedAuraImg.gameObject.SetActive(false);
            if (_dragFloatEnhancedBadgeImg != null) _dragFloatEnhancedBadgeImg.gameObject.SetActive(false);
            ClearLiveMatchPreview();
            RefreshOrbStates();
        }

        // ════════════ 1:1 拖珠手感（boardDragMath.ts + BoardView.ts） ════════════

        private bool ScreenToBoardLocal750(Vector2 screenPos, out float x750, out float y750)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_boardRootRt, screenPos, null, out Vector2 local);
            // _boardRootRt pivot = (0, 1) → local.x in [0, boardW*S], local.y in [-boardH*S, 0]
            x750 = local.x / _L.Scale;
            y750 = -local.y / _L.Scale;
            return x750 >= -18f && x750 <= _L.BoardW + 18f && y750 >= -18f && y750 <= _L.BoardH + 18f;
        }

        private void HandlePointerDown(Vector2 screenPos)
        {
            if (!_canDrag() || _dragging) return;
            if (!ScreenToBoardLocal750(screenPos, out float x750, out float y750)) return;

            float csz = _cellSize750;
            float gx = x750 - _gridOffsetX750;
            float gy = y750 - _gridOffsetY750;
            int col = Mathf.Clamp(Mathf.FloorToInt(gx / csz), 0, _board.Cols - 1);
            int row = Mathf.Clamp(Mathf.FloorToInt(gy / csz), 0, _board.Rows - 1);
            if (_tutorialRestrictStart.HasValue
                && (row != _tutorialRestrictStart.Value.R || col != _tutorialRestrictStart.Value.C))
            {
                AudioManager.PlayUiClick();
                PlatformService.VibrateShort("light");
                OnTutorialWrongCellTapped?.Invoke(row, col);
                return;
            }
            if (_board.IsLocked(row, col))
            {
                AudioManager.PlaySfx("error_denied", 0.7f);
                PlatformService.VibrateShort("light");
                return;
            }
            string orb = _board.Get(row, col);
            if (string.IsNullOrEmpty(orb)) return;

            // 触摸暗黑盖布珠立刻揭露真身（PAD 经典摸黑解盲手感）
            if (_board.IsShrouded(row, col))
            {
                _board.RevealShroud(row, col);
            }

            _dragging = true;
            _hasSwapped = false;
            _dragStepCount = 0;
            _lastDragOrigin = new BoardCell(row, col);
            _dragPath.Begin(row, col, gx / csz, gy / csz);
            _dragTimer = 0f;
            _dragLimit = Mathf.Max(1f, _dragTimeLimit != null ? _dragTimeLimit() : 12f);
            if (_ctwArmed && !_ctwRunning)
            {
                _ctwRunning = true;
                _ctwTimer = 0f;
            }

            AudioManager.PlayPickUp();
            PlatformService.VibrateShort("light");
            _onDragStart?.Invoke();

            _dragFloatImg.sprite = ResolveOrbSprite(orb);
            _dragFloatImg.color = new Color(1f, 1f, 1f, 0.84f);
            bool dragEnhanced = _board.IsEnhanced(row, col);
            if (_dragFloatEnhancedAuraImg != null)
            {
                if (dragEnhanced) _dragFloatEnhancedAuraImg.sprite = ResolveEnhancedAuraSprite(orb);
                _dragFloatEnhancedAuraImg.gameObject.SetActive(dragEnhanced);
            }
            if (_dragFloatEnhancedBadgeImg != null)
            {
                if (dragEnhanced) _dragFloatEnhancedBadgeImg.sprite = ResolveEnhancedBadgeSprite(orb);
                _dragFloatEnhancedBadgeImg.gameObject.SetActive(dragEnhanced);
            }
            if (_dragFloatHaloImg != null)
            {
                _dragFloatHaloImg.color = UiTheme.Hex(0xFFF7CE, 0.96f);
                _dragFloatHaloRt.anchoredPosition = CellLocalPos(row, col);
                _dragFloatHaloImg.gameObject.SetActive(true);
            }
            _lastTrailLocal750 = new Vector2(x750, y750);
            _previewPulseT = 0f;
            UpdateFloatOrbPos(x750, y750);
            _dragFloatImg.gameObject.SetActive(true);
            ApplyCellVisual(row, col);
        }

        private void HandlePointerMove(Vector2 screenPos)
        {
            if (!_dragging) return;
            ScreenToBoardLocal750(screenPos, out float x750, out float y750);
            UpdateFloatOrbPos(x750, y750);

            // PAD 级金翠彗星流光拖尾：既呈现丝滑转珠轨迹，又绝不遮挡已成组的灵珠。
            float dxTrail = x750 - _lastTrailLocal750.x;
            float dyTrail = y750 - _lastTrailLocal750.y;
            float trailThreshSq = CombatPreferences.LowFxMode ? 1400f : 440f;
            if (dxTrail * dxTrail + dyTrail * dyTrail >= trailThreshSq)
            {
                _lastTrailLocal750 = new Vector2(x750, y750);
                SpawnTrailBead(x750, y750, _board.Get(_dragR, _dragC), 0.62f);
            }

            int swaps = _dragPath.Move((x750 - _gridOffsetX750) / _cellSize750, (y750 - _gridOffsetY750) / _cellSize750);
            if (swaps == 0) return;
            // 智龙级五声阶递升换珠清音：每跨一格音高顺滑上扬，极富节奏韵律感！
            AudioManager.PlayBoardStepSwap(_dragStepCount);
            RefreshLiveMatchPreview();
        }

        private void ApplyDragSwap(int oldR, int oldC, SwapTargetResult swap)
        {
            int tr = swap.TargetRow;
            int tc = swap.TargetCol;
            bool touchedThorn = _board.IsThorn(tr, tc);
            _board.Swap(oldR, oldC, tr, tc);
            _hasSwapped = true;
            _dragStepCount++;
            if (_ctwRunning) _ctwMovedAny = true;
            _dragFloatHaloRt.anchoredPosition = CellLocalPos(tr, tc);

            if (touchedThorn)
            {
                SpawnSwapRipple(oldR, oldC, UiTheme.Hex(0xFF335C), life: 0.30f, endScale: 1.44f);
                OnThornTouched?.Invoke(tr, tc, WorldPos750Of(new BoardCell(tr, tc)));
            }
            else if (swap.IsDiagonal)
            {
                PlatformService.VibrateShort("light");
                SpawnSwapRipple(oldR, oldC, UiTheme.Hex(0xB7FFEA), life: 0.14f, endScale: 1.04f);
            }

            // 折返时取消被重新抓取格尚未结束的滑动。
            StopSlideTween(tr, tc);
            ApplyCellVisual(oldR, oldC);
            ApplyCellVisual(tr, tc);
            _orbRts[tr, tc].anchoredPosition = CellLocalPos(tr, tc);
            StartNeighborSlide(oldR, oldC, CellLocalPos(tr, tc), CellLocalPos(oldR, oldC));
            OnDragStepCell?.Invoke(tr, tc);
        }

        private void HandlePointerUp()
        {
            if (!_dragging) return;
            if (_ctwRunning)
            {
                // 定格布阵中：放下当前灵珠但不结束回合，保持实时连击高亮并允许继续抓挪其他灵珠！
                _dragPath.Finish();
                _dragging = false;
                _hasSwapped = false;
                _pointerSurface?.ResetPointerState();
                _dragFloatImg.gameObject.SetActive(false);
                if (_dragFloatHaloImg != null) _dragFloatHaloImg.gameObject.SetActive(false);
                if (_dragFloatEnhancedAuraImg != null) _dragFloatEnhancedAuraImg.gameObject.SetActive(false);
                if (_dragFloatEnhancedBadgeImg != null) _dragFloatEnhancedBadgeImg.gameObject.SetActive(false);
                AudioManager.PlayPickUp();
                ApplyCellVisual(_dragR, _dragC);
                RefreshLiveMatchPreview();
                return;
            }
            EndDrag();
        }

        private void EndDrag()
        {
            if (!_dragging) return;
            if (_dragPath.Finish()) AudioManager.PlaySwap();
            bool didMove = _hasSwapped;
            _dragging = false;
            _hasSwapped = false;
            _pointerSurface?.ResetPointerState();
            _dragFloatImg.gameObject.SetActive(false);
            if (_dragFloatHaloImg != null) _dragFloatHaloImg.gameObject.SetActive(false);
            if (_dragFloatEnhancedAuraImg != null) _dragFloatEnhancedAuraImg.gameObject.SetActive(false);
            if (_dragFloatEnhancedBadgeImg != null) _dragFloatEnhancedBadgeImg.gameObject.SetActive(false);
            ClearLiveMatchPreview();
            if (didMove) ClearRouteGuide();
            AudioManager.PlayDragEnd();
            ApplyCellVisual(_dragR, _dragC);
            _onDragEnd?.Invoke(didMove);
        }

        /// <summary>在棋盘上绘出 AI 灵师天机指路流光轨迹（起点「起」青玉金环 -> 鎏金丝带折线 -> 终点「终」赤金信标）。</summary>
        public void ShowRouteGuide(BoardRoutePlan plan)
        {
            ClearRouteGuide();
            if (_routeGuideLayerRt == null || plan == null || !plan.IsValid) return;

            var steps = plan.Steps;
            var addMat = BattleMaterials.Additive;
            var pillSp = UiSprites.Pill(Color.white, Color.clear, 0f);
            var dotSp = UiSprites.Circle(UiTheme.Hex(0xFFF6D2, 0.96f), UiTheme.Hex(0xE89B24), 2f, 48);
            float ribbonH = _L.Px(14f);
            float coreH = _L.Px(6f);

            // 1. 鎏金光带段 + 中途转向节点
            for (int i = 0; i < steps.Count - 1; i++)
            {
                Vector2 p0 = CellLocalPos(steps[i].R, steps[i].C);
                Vector2 p1 = CellLocalPos(steps[i + 1].R, steps[i + 1].C);
                Vector2 delta = p1 - p0;
                float dist = delta.magnitude;
                if (dist < 1f) continue;
                float ang = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
                Vector2 mid = (p0 + p1) * 0.5f;

                var outer = UiKit.CreateImage($"RouteSegOuter_{i}", _routeGuideLayerRt, UiTheme.Hex(0xFFD24C, 0.88f));
                outer.sprite = pillSp;
                outer.type = Image.Type.Sliced;
                if (addMat != null) outer.material = addMat;
                var ort = (RectTransform)outer.transform;
                ort.anchorMin = ort.anchorMax = new Vector2(0f, 1f);
                ort.pivot = new Vector2(0.5f, 0.5f);
                ort.anchoredPosition = mid;
                ort.sizeDelta = new Vector2(dist + ribbonH * 0.7f, ribbonH);
                ort.localRotation = Quaternion.Euler(0f, 0f, ang);

                var core = UiKit.CreateImage($"RouteSegCore_{i}", _routeGuideLayerRt, UiTheme.Hex(0xFFFDF0, 0.96f));
                core.sprite = pillSp;
                core.type = Image.Type.Sliced;
                var crt = (RectTransform)core.transform;
                crt.anchorMin = crt.anchorMax = new Vector2(0f, 1f);
                crt.pivot = new Vector2(0.5f, 0.5f);
                crt.anchoredPosition = mid;
                crt.sizeDelta = new Vector2(dist + coreH * 0.5f, coreH);
                crt.localRotation = Quaternion.Euler(0f, 0f, ang);

                if (i > 0)
                {
                    var nodeImg = UiKit.CreateImage($"RouteNode_{i}", _routeGuideLayerRt, Color.white);
                    nodeImg.sprite = dotSp;
                    var nrt = (RectTransform)nodeImg.transform;
                    nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 1f);
                    nrt.pivot = new Vector2(0.5f, 0.5f);
                    nrt.anchoredPosition = p0;
                    float dotSz = _L.Px(18f);
                    nrt.sizeDelta = new Vector2(dotSz, dotSz);
                }
            }

            // 2. 起点「起」青玉鎏金信标
            Vector2 startPos = CellLocalPos(steps[0].R, steps[0].C);
            float beaconSz = _L.Px(Mathf.Min(_cellSize750 * 0.54f, 54f));
            var startBg = UiKit.CreateImage("RouteStartBeacon", _routeGuideLayerRt, Color.white);
            startBg.sprite = UiSprites.Circle(UiTheme.Hex(0x0E5E4F, 0.96f), UiTheme.Hex(0xFFE07A), 3.0f, 72);
            _routeStartBeaconRt = (RectTransform)startBg.transform;
            _routeStartBeaconRt.anchorMin = _routeStartBeaconRt.anchorMax = new Vector2(0f, 1f);
            _routeStartBeaconRt.pivot = new Vector2(0.5f, 0.5f);
            _routeStartBeaconRt.anchoredPosition = startPos;
            _routeStartBeaconRt.sizeDelta = new Vector2(beaconSz, beaconSz);
            var stTxt = UiKit.CreateText("T", _routeStartBeaconRt, "起", _L.FontPx(22f), UiTheme.Hex(0xFFFDF0), TextAnchor.MiddleCenter, false, true);
            stTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            stTxt.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)stTxt.transform);
            UiKit.AddOutline(stTxt, UiTheme.Hex(0x07241E, 0.96f), 2.0f);

            // 3. 终点「终」赤金信标
            Vector2 endPos = CellLocalPos(steps[steps.Count - 1].R, steps[steps.Count - 1].C);
            var endBg = UiKit.CreateImage("RouteEndBeacon", _routeGuideLayerRt, Color.white);
            endBg.sprite = UiSprites.Circle(UiTheme.Hex(0x9E261A, 0.96f), UiTheme.Hex(0xFFE28A), 3.0f, 72);
            _routeEndBeaconRt = (RectTransform)endBg.transform;
            _routeEndBeaconRt.anchorMin = _routeEndBeaconRt.anchorMax = new Vector2(0f, 1f);
            _routeEndBeaconRt.pivot = new Vector2(0.5f, 0.5f);
            _routeEndBeaconRt.anchoredPosition = endPos;
            _routeEndBeaconRt.sizeDelta = new Vector2(beaconSz, beaconSz);
            var enTxt = UiKit.CreateText("T", _routeEndBeaconRt, "终", _L.FontPx(22f), UiTheme.Hex(0xFFFDF0), TextAnchor.MiddleCenter, false, true);
            enTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            enTxt.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)enTxt.transform);
            UiKit.AddOutline(enTxt, UiTheme.Hex(0x2B0906, 0.96f), 2.0f);

            _routeGuideActive = true;
            _routeGuidePulseT = 0f;
            _routeGuideGroup.alpha = 0.96f;
            _routeGuideLayerRt.gameObject.SetActive(true);
        }

        public void ClearRouteGuide()
        {
            _routeGuideActive = false;
            _routeStartBeaconRt = null;
            _routeEndBeaconRt = null;
            if (_routeGuideLayerRt != null)
            {
                UiKit.ClearChildren(_routeGuideLayerRt);
                _routeGuideLayerRt.gameObject.SetActive(false);
            }
        }

        /// <summary>首领释放先制机关时，在被影响棋格绽放醒目战术光环，瞬间引导玩家视线定位破局目标。</summary>
        public void PulseHazardCells(bool highlightShroud, bool highlightSeal, bool highlightRoulette)
        {
            if (_board == null) return;
            int rows = _board.Rows;
            int cols = _board.Cols;
            int emitted = 0;
            for (int r = 0; r < rows && emitted < SwapRipplePoolSize; r++)
            {
                for (int c = 0; c < cols && emitted < SwapRipplePoolSize; c++)
                {
                    if (highlightShroud && _board.IsShrouded(r, c))
                    {
                        SpawnSwapRipple(r, c, UiTheme.Hex(0xE084FF), life: 0.56f, endScale: 1.52f);
                        emitted++;
                    }
                    else if (highlightSeal && _board.IsLocked(r, c))
                    {
                        SpawnSwapRipple(r, c, UiTheme.Hex(0x7CE8FF), life: 0.56f, endScale: 1.52f);
                        emitted++;
                    }
                    else if (highlightRoulette && _board.IsRoulette(r, c))
                    {
                        SpawnSwapRipple(r, c, UiTheme.Hex(0xFFE066), life: 0.56f, endScale: 1.52f);
                        emitted++;
                    }
                }
            }
        }

        private void SpawnSwapRipple(int r, int c, Color col, float life, float endScale)
        {
            EnsureDragPoolsBuilt();
            var rip = _swapRipplePool[_swapRippleCursor];
            _swapRippleCursor = (_swapRippleCursor + 1) % SwapRipplePoolSize;
            if (rip == null || rip.Img == null) return;
            rip.BaseCol = new Color(col.r, col.g, col.b, 0.88f);
            rip.Age = 0f;
            rip.Life = life;
            rip.EndScale = endScale;
            rip.Active = true;
            rip.Rt.anchoredPosition = CellLocalPos(r, c);
            rip.Rt.sizeDelta = new Vector2(rip.BaseSzPx, rip.BaseSzPx);
            rip.Rt.localScale = Vector3.one * 0.72f;
            rip.Img.color = rip.BaseCol;
            rip.Img.gameObject.SetActive(true);
        }

        private void UpdateSwapRipplePool(float dt)
        {
            for (int i = 0; i < SwapRipplePoolSize; i++)
            {
                var rip = _swapRipplePool[i];
                if (rip == null || !rip.Active) continue;
                rip.Age += dt;
                if (rip.Age >= rip.Life)
                {
                    rip.Active = false;
                    if (rip.Img != null) rip.Img.gameObject.SetActive(false);
                    continue;
                }
                float u = rip.Age / rip.Life;
                float a = (1f - u) * rip.BaseCol.a;
                rip.Img.color = new Color(rip.BaseCol.r, rip.BaseCol.g, rip.BaseCol.b, a);
                rip.Rt.localScale = Vector3.one * Mathf.Lerp(0.72f, rip.EndScale, BattleEasings.OutQuad(u));
            }
        }

        private void SpawnTrailBead(float localX750, float localY750, string orb, float scaleMult)
        {
            EnsureDragPoolsBuilt();
            var bead = _trailPool[_trailCursor];
            _trailCursor = (_trailCursor + 1) % TrailPoolSize;
            if (bead == null || bead.Img == null) return;
            Color c = BattleLayoutMetrics.FxElementColor(orb);
            Color cometCol = Color.Lerp(c, UiTheme.Hex(0xFFF09A), 0.46f);
            bead.BaseCol = new Color(cometCol.r, cometCol.g, cometCol.b, 0.90f);
            bead.Age = 0f;
            bead.Life = 0.34f;
            bead.Active = true;
            float clampedX = Mathf.Clamp(localX750, 12f, _L.BoardW - 12f);
            float clampedY = Mathf.Clamp(localY750, 12f, _L.BoardH - 12f);
            bead.Rt.anchoredPosition = new Vector2(_L.Px(clampedX), -_L.Px(clampedY));
            float sz = bead.BaseSzPx * scaleMult;
            bead.Rt.sizeDelta = new Vector2(sz, sz);
            bead.Rt.localScale = Vector3.one;
            bead.Img.color = bead.BaseCol;
            bead.Img.gameObject.SetActive(true);
        }

        private void UpdateTrailPool(float dt)
        {
            for (int i = 0; i < TrailPoolSize; i++)
            {
                var b = _trailPool[i];
                if (b == null || !b.Active) continue;
                b.Age += dt;
                if (b.Age >= b.Life)
                {
                    b.Active = false;
                    if (b.Img != null) b.Img.gameObject.SetActive(false);
                    continue;
                }
                float u = b.Age / b.Life;
                float a = (1f - u) * (1f - u) * b.BaseCol.a;
                b.Img.color = new Color(b.BaseCol.r, b.BaseCol.g, b.BaseCol.b, a);
                b.Rt.localScale = Vector3.one * Mathf.Lerp(1f, 0.35f, u);
            }
        }

        private void RefreshLiveMatchPreview()
        {
            int rows = _board.Rows;
            int cols = _board.Cols;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    _previewMatched[r, c] = false;
                    _previewSpecial[r, c] = false;
                    _previewMass[r, c] = false;
                }
            }

            var preview = _board.FindMatches(0);
            for (int i = 0; i < preview.Count; i++)
            {
                var g = preview[i];
                bool isSpecial = g.Shape != MatchShapeKind.Normal;
                bool isMass = g.Orb != "heart" && g.Orb != "poison"
                    && (g.Cells.Count >= 5 || g.Shape == MatchShapeKind.RowFull
                        || g.Shape == MatchShapeKind.Cross5 || g.Shape == MatchShapeKind.VdpBox3x3);
                Color ringCol = isSpecial
                    ? (g.Shape == MatchShapeKind.VdpBox3x3 ? UiTheme.Hex(0xFF80FF, 0.96f)
                        : (g.Shape == MatchShapeKind.Cross5 ? UiTheme.Hex(0xFFE866, 0.96f)
                        : UiTheme.Hex(0x7CF4FF, 0.94f)))
                    : (isMass ? UiTheme.Hex(0xFFE566, 0.96f) : BattleLayoutMetrics.FxElementColor(g.Orb));
                ringCol.a = (isSpecial || isMass) ? 0.96f : 0.78f;

                for (int k = 0; k < g.Cells.Count; k++)
                {
                    var cell = g.Cells[k];
                    _previewMatched[cell.R, cell.C] = true;
                    _previewSpecial[cell.R, cell.C] = isSpecial;
                    _previewMass[cell.R, cell.C] = isMass;
                    var pRingImg = EnsurePreviewRing(cell.R, cell.C);
                    if (pRingImg != null)
                    {
                        pRingImg.color = ringCol;
                        pRingImg.gameObject.SetActive(true);
                    }
                }
            }

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!_previewMatched[r, c])
                    {
                        if (_previewRingImgs[r, c] != null && _previewRingImgs[r, c].gameObject.activeSelf)
                            _previewRingImgs[r, c].gameObject.SetActive(false);
                        if (_orbRts[r, c] != null) _orbRts[r, c].localScale = Vector3.one;
                    }
                }
            }

            OnLivePreviewChanged?.Invoke(preview);
        }

        private void UpdatePreviewRingPulse()
        {
            if (_previewRingRts == null) return;
            float wave = 0.5f + 0.5f * Mathf.Sin(_previewPulseT * 11f);
            float normRingSc = 0.98f + 0.08f * wave;
            float specRingSc = 1.02f + 0.12f * wave;
            float massRingSc = 1.05f + 0.15f * wave;
            float orbLift = 1.03f + 0.03f * wave;
            int rows = _board.Rows;
            int cols = _board.Cols;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!_previewMatched[r, c]) continue;
                    bool sp = _previewSpecial[r, c];
                    bool ms = _previewMass != null && _previewMass[r, c];
                    float ringSc = ms ? massRingSc : (sp ? specRingSc : normRingSc);
                    if (_previewRingRts[r, c] != null)
                    {
                        _previewRingRts[r, c].localScale = Vector3.one * ringSc;
                    }
                    if (!(r == _dragR && c == _dragC))
                    {
                        _orbRts[r, c].localScale = Vector3.one * (ms ? orbLift + 0.04f : (sp ? orbLift + 0.02f : orbLift));
                    }
                }
            }
        }

        private void ClearLiveMatchPreview()
        {
            if (_previewRingImgs == null) return;
            int rows = _board.Rows;
            int cols = _board.Cols;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    _previewMatched[r, c] = false;
                    _previewSpecial[r, c] = false;
                    if (_previewMass != null) _previewMass[r, c] = false;
                    if (_previewRingImgs[r, c] != null) _previewRingImgs[r, c].gameObject.SetActive(false);
                    if (_orbRts[r, c] != null) _orbRts[r, c].localScale = Vector3.one;
                }
            }
            OnLivePreviewChanged?.Invoke(null);
        }

        private void UpdateFloatOrbPos(float x750, float y750)
        {
            float half = _cellSize750 * 0.5f;
            float cx = Mathf.Clamp(x750, _gridOffsetX750 + half, _gridOffsetX750 + _gridW750 - half);
            // 温和 0.14 格上浮（取代旧 0.35 格过大偏移）：既避免指尖遮珠，又保证视觉越线位置与真实换珠边界手眼合一
            float cy = Mathf.Clamp(y750 - _cellSize750 * 0.14f, _gridOffsetY750 + half, _gridOffsetY750 + _gridH750 - half);
            var pos = new Vector2(_L.Px(cx), -_L.Px(cy));
            _dragFloatRt.anchoredPosition = pos;
        }

        private void StartNeighborSlide(int r, int c, Vector2 fromPos, Vector2 toPos)
        {
            if (_slideActive == null || _orbRts == null) return;
            if (!_slideActive[r, c])
            {
                _slideActive[r, c] = true;
                _activeSlideCount++;
            }
            _slideT[r, c] = 0f;
            _slideFrom[r, c] = fromPos;
            _slideTo[r, c] = toPos;
            if (_orbRts[r, c] != null) _orbRts[r, c].anchoredPosition = fromPos;
        }

        private void StopSlideTween(int r, int c)
        {
            if (_slideActive != null && _slideActive[r, c])
            {
                _slideActive[r, c] = false;
                _activeSlideCount = Mathf.Max(0, _activeSlideCount - 1);
            }
        }

        private void UpdateNeighborSlides(float dt)
        {
            if (_slideActive == null || _orbRts == null) return;
            float dur = Mathf.Max(0.01f, BattleLayoutMetrics.AnimOrbSwapVisual);
            int rows = _board.Rows;
            int cols = _board.Cols;
            int remaining = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    if (!_slideActive[r, c]) continue;
                    var rt = _orbRts[r, c];
                    float t = _slideT[r, c] + dt;
                    if (t >= dur || rt == null)
                    {
                        if (rt != null) rt.anchoredPosition = _slideTo[r, c];
                        _slideActive[r, c] = false;
                    }
                    else
                    {
                        _slideT[r, c] = t;
                        rt.anchoredPosition = Vector2.Lerp(_slideFrom[r, c], _slideTo[r, c], BattleEasings.OutQuad(t / dur));
                        remaining++;
                    }
                }
            }
            _activeSlideCount = remaining;
        }

        // ════════════ 1:1 消除 / 重力回弹 / 转珠动画（boardAnimations.ts） ════════════

        /// <summary>单组消除动画（0.32s/speed：前 30% 弹大至 1.25x，后 70% 缩至 0.01 并淡出）。</summary>
        /// <summary>PAD 级攻击聚光暗幕：消珠结束进入灵宠出招时柔暗棋盘（~42%），将视线 100% 聚焦到上方灵宠与怪物受击！</summary>
        public void SetAttackFocusDim(bool active)
        {
            _attackFocusDimTarget = active ? 0.42f : 0f;
            if (active && _attackFocusDimImg != null && !_attackFocusDimImg.gameObject.activeSelf)
            {
                _attackFocusDimImg.gameObject.SetActive(true);
            }
        }

        private static string BoardComboBitmapStyleFor(int comboNum)
        {
            if (comboNum >= 12) return "mythic";
            if (comboNum >= 9) return "violet";
            if (comboNum >= 7) return "blood";
            if (comboNum >= 5) return "amber";
            if (comboNum >= 3) return "ice";
            return "gold";
        }

        /// <summary>
        /// 1:1 智龙迷城方案 A 核心多巴胺机制：每消一组珠，在消除格中心原地弹印硬核铁黑棱角位图「N连」+ 同款大整数紧凑尾数立体倍率（「×1.25 / ×1.65」），
        /// 整波天降连续在棋盘上点亮「1连 → 2连 → 4连 → 6连 → 12+虹光」并触发全盘印章同步跃动！
        /// </summary>
        public void SpawnBoardComboStamp(IReadOnlyList<BoardCell> cells, int comboNum, string orbElement, double localMult = 1.0)
        {
            if (_comboStampLayerRt == null || cells == null || cells.Count == 0 || comboNum <= 0) return;

            // 先触发盘面已有连击印章同步轻跳并收束体量，突出最新一组爆发的压场张力！
            for (int i = 0; i < _boardComboStamps.Count; i++)
            {
                var prev = _boardComboStamps[i];
                if (prev.Rt == null) continue;
                prev.SettleScale = 1.0f;
                prev.PulseT = 0.14f;
            }

            Vector2 localSum = Vector2.zero;
            for (int i = 0; i < cells.Count; i++)
            {
                localSum += CellLocalPos(cells[i].R, cells[i].C);
            }
            Vector2 centerLocal = localSum / cells.Count;

            float padPx = _L.Px(82f);
            float maxX = _L.Px(_gridW750) - padPx;
            float minY = -(_L.Px(_gridH750) - _L.Px(58f));
            centerLocal.x = Mathf.Clamp(centerLocal.x, padPx, Mathf.Max(padPx, maxX));
            centerLocal.y = Mathf.Clamp(centerLocal.y, Mathf.Min(-_L.Px(54f), minY), -_L.Px(54f));

            var rootRt = UiKit.CreateRect($"BoardCombo_{comboNum}", _comboStampLayerRt);
            rootRt.anchorMin = rootRt.anchorMax = new Vector2(0f, 1f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.anchoredPosition = centerLocal;
            bool showSub = localMult > 1.04;
            rootRt.sizeDelta = new Vector2(_L.Px(220f), _L.Px(showSub ? 108f : 72f));
            rootRt.localScale = Vector3.one * 0.45f;
            rootRt.localEulerAngles = new Vector3(0f, 0f, (comboNum % 2 == 0 ? -1f : 1f) * 4.0f);
            var cg = rootRt.gameObject.AddComponent<CanvasGroup>();
            cg.alpha = 1f;

            Color elBright = string.IsNullOrEmpty(orbElement)
                ? UiTheme.Hex(0xFFF6D6)
                : Color.Lerp(BattleLayoutMetrics.FxElementColor(orbElement), Color.white, 0.26f);
            Color mainCol = comboNum >= 10 ? Color.Lerp(elBright, UiTheme.Hex(0xF8CCFF), 0.45f)
                : (comboNum >= 7 ? Color.Lerp(elBright, UiTheme.Hex(0xFFE678), 0.35f) : elBright);
            Color strokeCol = comboNum >= 10 ? UiTheme.Hex(0x220836) : UiTheme.Hex(0x0A0806);

            // 柔和属性柔晕托底（无方框，让硬核铁黑棱角连击字在暗棋盘上光彩照人）
            var auraImg = UiKit.CreateImage("ComboGlow", rootRt, new Color(elBright.r, elBright.g, elBright.b, comboNum >= 5 ? 0.44f : 0.34f));
            auraImg.sprite = UiSprites.SoftGoldHalo();
            if (BattleMaterials.Additive != null) auraImg.material = BattleMaterials.Additive;
            UiKit.AnchorCenter((RectTransform)auraImg.transform, 0f, showSub ? _L.Px(6f) : 0f, _L.Px(216f), _L.Px(116f));

            // 铁黑棱角烘焙位图数字 + 同源烘焙位图「连」字（整体放大 ~1.45×，紧致融合厚黑描边！）
            string numStr = comboNum.ToString();
            string bmpStyle = BoardComboBitmapStyleFor(comboNum);
            float digitH750 = comboNum >= 9 ? 66f : (comboNum >= 5 ? 62f : (comboNum >= 3 ? 56f : 52f));
            float unitH750 = digitH750 * 0.76f;
            float digitOv750 = digitH750 * 0.22f;
            float unitOv750 = unitH750 * 0.22f;

            var digitSps = new List<Sprite>(numStr.Length);
            var digitWs = new List<float>(numStr.Length);
            float numW750 = 0f;
            bool allBmpLoaded = true;
            for (int i = 0; i < numStr.Length; i++)
            {
                var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{bmpStyle}_{numStr[i]}.png");
                if (sp == null) { allBmpLoaded = false; break; }
                float asp = sp.rect.height > 1f ? sp.rect.width / sp.rect.height : 0.68f;
                float gw = digitH750 * asp;
                digitSps.Add(sp);
                digitWs.Add(gw);
                numW750 += (i == 0) ? gw : (gw - digitOv750);
            }
            var unitSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_unit_{bmpStyle}.png");

            float mainRowY750 = showSub ? 20f : 0f;
            if (allBmpLoaded && digitSps.Count > 0)
            {
                float unitW750 = unitSp != null
                    ? unitH750 * (unitSp.rect.height > 1f ? unitSp.rect.width / unitSp.rect.height : 0.96f)
                    : 34f;
                float totalRowW = numW750 + (unitW750 - unitOv750);
                float cursorX = -totalRowW * 0.5f;
                for (int i = 0; i < digitSps.Count; i++)
                {
                    float gw = digitWs[i];
                    var dImg = UiKit.CreateImage($"BD_{i}", rootRt, Color.white);
                    dImg.sprite = digitSps[i];
                    dImg.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)dImg.transform, _L.Px(cursorX + gw * 0.5f), _L.Px(mainRowY750), _L.Px(gw), _L.Px(digitH750));
                    cursorX += gw - digitOv750;
                }
                cursorX += digitOv750 - unitOv750;
                if (unitSp != null)
                {
                    var uImg = UiKit.CreateImage("ComboUnitBmp", rootRt, Color.white);
                    uImg.sprite = unitSp;
                    uImg.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)uImg.transform, _L.Px(cursorX + unitW750 * 0.5f), _L.Px(mainRowY750 - digitH750 * 0.05f), _L.Px(unitW750), _L.Px(unitH750));
                }
                else
                {
                    var suffixTxt = UiKit.CreateText("ComboUnit", rootRt, "连", _L.FontPx(30f),
                        mainCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
                    suffixTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.AddOutline(suffixTxt, strokeCol, 2.8f);
                    UiKit.AddShadow(suffixTxt, new Color(0f, 0f, 0f, 0.82f), 0f, -2.4f);
                    UiKit.AnchorCenter((RectTransform)suffixTxt.transform, _L.Px(cursorX + unitW750 * 0.5f), _L.Px(mainRowY750 - 2f), _L.Px(unitW750 + 8f), _L.Px(38f));
                }
            }
            else
            {
                var mainTxt = UiKit.CreateText("ComboLbl", rootRt, $"{comboNum}连", _L.FontPx(30f),
                    mainCol, TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
                mainTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                UiKit.AddOutline(mainTxt, strokeCol, 2.8f);
                UiKit.AddShadow(mainTxt, new Color(0f, 0f, 0f, 0.80f), 0f, -2.4f);
                UiKit.AnchorCenter((RectTransform)mainTxt.transform, 0f, _L.Px(mainRowY750), _L.Px(144f), _L.Px(38f));
            }

            if (showSub)
            {
                string mulStr = localMult >= 10.0 ? $"{localMult:0.#}" : $"{localMult:0.00}";
                if (!TryBuildBoardMultBitmapRow(rootRt, mulStr, bmpStyle, comboNum >= 5 ? 44f : 38f, -22f))
                {
                    var subTxt = UiKit.CreateText("SubMul", rootRt, $"×{mulStr}", _L.FontPx(22f),
                        UiTheme.Hex(0xFFE870), TextAnchor.MiddleCenter, useTitleFont: true, bold: true);
                    subTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
                    UiKit.AddOutline(subTxt, UiTheme.Hex(0x160A02), 2.5f);
                    UiKit.AddShadow(subTxt, new Color(0f, 0f, 0f, 0.76f), 0f, -1.8f);
                    UiKit.AnchorCenter((RectTransform)subTxt.transform, 0f, -_L.Px(22f), _L.Px(136f), _L.Px(30f));
                }
            }

            float settleSc = comboNum >= 5 ? 1.12f : 1.04f;
            _boardComboStamps.Add(new BoardComboStampItem { Rt = rootRt, Cg = cg, Age = 0f, BaseAlpha = 1f, SettleScale = settleSc, PulseT = 0f });
        }

        private bool TryBuildBoardMultBitmapRow(RectTransform parent, string numText, string style, float intH750, float y750)
        {
            if (parent == null || string.IsNullOrEmpty(numText)) return false;
            var xSp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_sym_{style}_x.png");
            if (xSp == null) return false;
            int dotIdx = numText.IndexOf('.');
            string intPart = dotIdx >= 0 ? numText.Substring(0, dotIdx) : numText;
            string decPart = dotIdx >= 0 ? numText.Substring(dotIdx + 1) : string.Empty;
            Sprite dotSp = !string.IsNullOrEmpty(decPart)
                ? AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_sym_{style}_dot.png")
                : null;
            if (!string.IsNullOrEmpty(decPart) && dotSp == null) return false;

            float xH = intH750 * 0.72f;
            float dotH = intH750 * 0.40f;
            float decH = intH750 * 0.70f;

            var glyphs = new List<(Sprite sp, float h, float dy, float ovFrac)>(numText.Length + 2);
            glyphs.Add((xSp, xH, intH750 * 0.04f, 0f));
            for (int i = 0; i < intPart.Length; i++)
            {
                char ch = intPart[i];
                if (ch < '0' || ch > '9') return false;
                var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{style}_{ch}.png");
                if (sp == null) return false;
                glyphs.Add((sp, intH750, 0f, i == 0 ? 0.25f : 0.22f));
            }
            if (!string.IsNullOrEmpty(decPart))
            {
                glyphs.Add((dotSp, dotH, -intH750 * 0.24f, 0.28f));
                for (int i = 0; i < decPart.Length; i++)
                {
                    char ch = decPart[i];
                    if (ch < '0' || ch > '9') return false;
                    var sp = AssetLoader.LoadSpriteSync($"subpackages/pkg-battle/images/ui/battle/combo/combo_digit_{style}_{ch}.png");
                    if (sp == null) return false;
                    glyphs.Add((sp, decH, -intH750 * 0.13f, i == 0 ? 0.26f : 0.22f));
                }
            }

            var rowRt = UiKit.CreateRect("SubMulBmpRow", parent);
            UiKit.AnchorCenter(rowRt, 0f, _L.Px(y750), _L.Px(210f), _L.Px(intH750 + 8f));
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
                var img = UiKit.CreateImage($"BM_{i}", rowRt, Color.white);
                img.sprite = g.sp;
                img.preserveAspect = true;
                UiKit.AnchorCenter((RectTransform)img.transform, _L.Px(cursorX + widths[i] * 0.5f), _L.Px(g.dy), _L.Px(widths[i]), _L.Px(g.h));
                cursorX += widths[i];
            }
            return true;
        }

        /// <summary>供双分辨率审美巡检展示真实 PAD 风格原位属性色消珠连击印章（模拟消珠瞬间空出 3 组消除槽位并原位落印，零遮珠！）。</summary>
        public void SpawnAuditBoardComboStampsShowcase()
        {
            ClearBoardComboStamps();
            if (_comboStampLayerRt == null || _board == null) return;
            int rows = _board.Rows;
            int cols = _board.Cols;
            if (rows < 5 || cols < 6) return;

            var c1 = new[] { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) };
            var c2 = new[] { new BoardCell(2, 3), new BoardCell(2, 4), new BoardCell(2, 5) };
            var c3 = new[] { new BoardCell(3, 0), new BoardCell(3, 1), new BoardCell(3, 2) };
            var allCleared = new List<BoardCell>(9);
            allCleared.AddRange(c1);
            allCleared.AddRange(c2);
            allCleared.AddRange(c3);
            _board.ClearCells(allCleared);
            SyncAllSprites();

            SpawnBoardComboStamp(c1, 2, "water", 1.25);
            SpawnBoardComboStamp(c2, 4, "wood", 1.50);
            SpawnBoardComboStamp(c3, 6, "fire", 1.65);
            for (int i = 0; i < _boardComboStamps.Count; i++)
            {
                _boardComboStamps[i].Age = 0.25f;
                _boardComboStamps[i].PulseT = 0f;
                if (_boardComboStamps[i].Rt != null) _boardComboStamps[i].Rt.localScale = Vector3.one * _boardComboStamps[i].SettleScale;
            }
        }

        /// <summary>天降进入下一波时将上一波原位印章轻度降透，突出新落印的连击爆发！</summary>
        public void DimPreviousBoardComboStamps()
        {
            for (int i = 0; i < _boardComboStamps.Count; i++)
            {
                _boardComboStamps[i].BaseAlpha = Mathf.Min(_boardComboStamps[i].BaseAlpha, 0.58f);
            }
        }

        public void ClearBoardComboStamps()
        {
            for (int i = 0; i < _boardComboStamps.Count; i++)
            {
                if (_boardComboStamps[i].Rt != null)
                {
                    UnityEngine.Object.Destroy(_boardComboStamps[i].Rt.gameObject);
                }
            }
            _boardComboStamps.Clear();
        }

        public IEnumerator PlayClearGroupRoutine(IReadOnlyList<BoardCell> cells)
        {
            if (cells == null || cells.Count == 0) yield break;
            int gen = _visualGen.BeginClear(cells);
            try
            {
                float dur = Mathf.Max(0.04f, BattleLayoutMetrics.AnimOrbClear / AnimSpeed);
                float popDur = dur * 0.26f;
                float shrinkDur = Mathf.Max(0.01f, dur - popDur);

                // 单一连续计时器：前 26% 干脆弹大 1.0 -> 1.24，后 74% 利落缩散 1.24 -> 0.01 & alpha 1 -> 0；
                // 消除两段 while 重置 t=0 累计的帧过冲，并在每帧校验 _visualGen 代次，杜绝跨波次误藏新珠！
                float elapsed = 0f;
                while (elapsed < dur)
                {
                    if (!_visualGen.IsCurrent(gen)) yield break;
                    elapsed += Time.deltaTime;
                    if (elapsed < popDur)
                    {
                        float s = Mathf.Lerp(1f, 1.24f, BattleEasings.OutQuad(Mathf.Clamp01(elapsed / popDur)));
                        for (int i = 0; i < cells.Count; i++)
                        {
                            var cell = cells[i];
                            _orbRts[cell.R, cell.C].localScale = Vector3.one * s;
                        }
                    }
                    else
                    {
                        float u = BattleEasings.InQuad(Mathf.Clamp01((elapsed - popDur) / shrinkDur));
                        float s = Mathf.Lerp(1.24f, 0.01f, u);
                        float a = 1f - u;
                        for (int i = 0; i < cells.Count; i++)
                        {
                            var cell = cells[i];
                            _orbRts[cell.R, cell.C].localScale = Vector3.one * s;
                            var img = _orbImgs[cell.R, cell.C];
                            var col = img.color;
                            col.a = a;
                            img.color = col;
                        }
                    }
                    yield return null;
                }

                if (!_visualGen.IsCurrent(gen)) yield break;

                for (int i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    _orbImgs[cell.R, cell.C].enabled = false;
                    _orbRts[cell.R, cell.C].localScale = Vector3.one;
                    if (_enhancedGlowImgs != null && _enhancedGlowImgs[cell.R, cell.C] != null) _enhancedGlowImgs[cell.R, cell.C].gameObject.SetActive(false);
                    if (_enhancedAuraImgs != null && _enhancedAuraImgs[cell.R, cell.C] != null) _enhancedAuraImgs[cell.R, cell.C].gameObject.SetActive(false);
                    if (_enhancedImgs != null && _enhancedImgs[cell.R, cell.C] != null) _enhancedImgs[cell.R, cell.C].gameObject.SetActive(false);
                    UpdateCellEnhancedTracking(cell.R, cell.C, false, false, false);
                    if (_shroudImgs != null && _shroudImgs[cell.R, cell.C] != null) _shroudImgs[cell.R, cell.C].gameObject.SetActive(false);
                    if (_sealImgs != null && _sealImgs[cell.R, cell.C] != null) _sealImgs[cell.R, cell.C].gameObject.SetActive(false);
                }
            }
            finally
            {
                _visualGen.EndClear(gen);
            }
        }

        /// <summary>PAD 级重力脆落补珠动画（重力直落 + 单次 6.5% 玉珠轻磕回稳，彻底取代橡胶球 3 连弹跳）。</summary>
        public IEnumerator PlayFallRoutine(List<FallMove> moves)
        {
            SyncAllSprites();
            if (moves == null || moves.Count == 0) yield break;

            int n = moves.Count;
            var starts = new Vector2[n];
            var ends = new Vector2[n];
            var durs = new float[n];
            float maxDur = 0f;

            float spd = AnimSpeed;
            for (int i = 0; i < n; i++)
            {
                var m = moves[i];
                int startR = m.FromRow.HasValue ? m.FromRow.Value : -m.SpawnAbove;
                float dist = Mathf.Max(1f, m.ToRow - startR);
                float d = (BattleLayoutMetrics.AnimOrbFall * (0.48f + 0.44f * Mathf.Min(dist / 3f, 1f))) / spd;
                starts[i] = CellLocalPos(startR, m.Col);
                ends[i] = CellLocalPos(m.ToRow, m.Col);
                durs[i] = d;
                if (d > maxDur) maxDur = d;
                _orbRts[m.ToRow, m.Col].anchoredPosition = starts[i];
            }

            float elapsed = 0f;
            while (elapsed < maxDur)
            {
                elapsed += Time.deltaTime;
                for (int i = 0; i < n; i++)
                {
                    var m = moves[i];
                    float u = Mathf.Clamp01(elapsed / durs[i]);
                    _orbRts[m.ToRow, m.Col].anchoredPosition = Vector2.LerpUnclamped(starts[i], ends[i], CombatCadenceMath.PadGravityLand(u));
                }
                yield return null;
            }

            // 落盘收尾强制全格对齐（纵深兜底：确保 100% 非空灵珠可见、满缩放、满不透明且灵耀背光归位）
            SyncAllSprites();
        }

        /// <summary>技能转珠翻面动画（先缩至 0.1x 换珠再 EaseOutBack 弹回 1.0x）。</summary>
        public IEnumerator PlayConvertRoutine(List<BoardCell> cells, string toOrb)
        {
            if (cells == null || cells.Count == 0) yield break;
            int gen = _visualGen.Generation;
            float t = 0f;
            float shrinkDur = 0.11f / AnimSpeed;
            while (t < shrinkDur)
            {
                if (!_visualGen.IsCurrent(gen)) yield break;
                t += Time.deltaTime;
                float s = Mathf.Lerp(1f, 0.1f, BattleEasings.InQuad(Mathf.Clamp01(t / shrinkDur)));
                for (int i = 0; i < cells.Count; i++)
                    _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one * s;
                yield return null;
            }

            if (!_visualGen.IsCurrent(gen)) yield break;
            for (int i = 0; i < cells.Count; i++) ApplyCellVisual(cells[i].R, cells[i].C);

            t = 0f;
            float popDur = 0.18f / AnimSpeed;
            while (t < popDur)
            {
                if (!_visualGen.IsCurrent(gen)) yield break;
                t += Time.deltaTime;
                float s = Mathf.LerpUnclamped(0.1f, 1f, BattleEasings.OutBack(Mathf.Clamp01(t / popDur)));
                for (int i = 0; i < cells.Count; i++)
                    _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one * s;
                yield return null;
            }

            if (!_visualGen.IsCurrent(gen)) yield break;
            for (int i = 0; i < cells.Count; i++)
                _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one;
        }
    }
}
