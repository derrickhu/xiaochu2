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
    public sealed class BoardPointerSurface : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IEndDragHandler, ICancelHandler
    {
        public Action<Vector2> OnDown;
        public Action<Vector2> OnMove;
        public Action OnUp;

        public void OnPointerDown(PointerEventData eventData) => OnDown?.Invoke(eventData.position);
        public void OnDrag(PointerEventData eventData) => OnMove?.Invoke(eventData.position);
        public void OnPointerUp(PointerEventData eventData) => OnUp?.Invoke();
        public void OnEndDrag(PointerEventData eventData) => OnUp?.Invoke();
        public void OnCancel(BaseEventData eventData) => OnUp?.Invoke();
        private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) OnUp?.Invoke(); }
        private void OnDisable() => OnUp?.Invoke();
    }

    /// <summary>
    /// 1:1 复刻 src/game/board/BoardView.ts + boardBackground.ts + boardDragMath.ts + boardAnimations.ts：
    /// - 厚奶油雕花外框（battle_board_panel.png，pad=24）+ 暖米色棋盘格（#F5ECD8 / #E8D5B0，非紫灰石砖）
    /// - 队伍未上场属性珠压暗至 alpha=0.42（心珠恒亮）；封印珠淡蓝染色 + battle_orb_seal.png
    /// - 正交 4 向迟滞换珠（SWAP_HYSTERESIS_FRAC = 0.16，2 帧逻辑冷却，被换邻珠 4 帧 EaseOutQuad 平滑滑位）
    /// - 拎起跟手浮珠 1.15x 放大（钳制在棋盘内）+ 底层珠 alpha=0.35 + pickUp/rolling/dragEnd 原版变调音效
    /// - 逐组消除动画（0.32s：先弹大 1.25x 再缩隐）+ 距离缩放 EaseOutBounce 重力回弹下落（0.34s）+ 转珠缩翻弹动画
    /// </summary>
    public sealed class BattleBoardView
    {
        // 新版深墨青玉棋盘格：与上方操控台浑然一体，让 6 色灵珠如琉璃宝石般跳脱！
        private static readonly Color TileA = UiTheme.Hex(0x1E3A44);
        private static readonly Color TileB = UiTheme.Hex(0x162C35);
        private static readonly Color TileBorder = UiTheme.Hex(0xD9B66B, 0.16f);
        private static readonly Color SealedTint = UiTheme.Hex(0xB8D4FF, 0.88f);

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
        private Image[,] _orbImgs;
        private RectTransform[,] _orbRts;
        private Image[,] _sealImgs;
        private Coroutine[,] _slideTweens;

        private Image _dragFloatImg;
        private RectTransform _dragFloatRt;

        // Drag state (exact mirror of BoardView.ts)
        private bool _dragging;
        private bool _hasSwapped;
        private int _dragR;
        private int _dragC;
        private float _dragTimer;
        private float _dragLimit = 12f;
        private float _swapLockUntil;

        public RectTransform BoardAreaRt => _boardRootRt;
        public bool Dragging => _dragging;
        public float DragTimeLeft => _dragging && _dragLimit > 0.01f
            ? Mathf.Clamp01(1f - _dragTimer / _dragLimit)
            : 1f;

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
            float cell = BattleLayoutMetrics.BoardCellSize;
            float boardW = cols * cell;
            float boardH = rows * cell;
            float pad = BattleLayoutMetrics.BoardFramePad;

            _boardRootRt = UiKit.CreateRect("BoardRoot", parent);
            _L.SetBox(_boardRootRt, _L.BoardX, _L.BoardY, boardW, boardH);

            // 1. 厚奶油雕花外框（向外扩 pad=24，贴齐棋盘内区）
            var frameImg = UiKit.CreateSpriteImage("BoardFrame", _boardRootRt,
                "subpackages/pkg-battle/images/ui/battle/battle_board_panel.png", preserveAspect: false, sliced: true);
            var frt = (RectTransform)frameImg.transform;
            frt.anchorMin = new Vector2(0f, 1f);
            frt.anchorMax = new Vector2(0f, 1f);
            frt.pivot = new Vector2(0f, 1f);
            frt.anchoredPosition = new Vector2(-_L.Px(pad), _L.Px(pad));
            frt.sizeDelta = new Vector2(_L.Px(boardW + pad * 2f), _L.Px(boardH + pad * 2f));

            // 2. 暖米色棋盘格内区（圆角裁切 + #F5ECD8 / #E8D5B0 交替 + 浅金格线）
            _gridRt = UiKit.CreateRect("BoardGrid", _boardRootRt);
            UiKit.Stretch(_gridRt);
            _gridRt.gameObject.AddComponent<RectMask2D>();

            var tilesLayer = UiKit.CreateRect("TilesLayer", _gridRt);
            UiKit.Stretch(tilesLayer);
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    bool isA = (r + c) % 2 == 0;
                    var tile = UiKit.CreateImage($"Tile_{r}_{c}", tilesLayer, isA ? TileA : TileB);
                    var trt = (RectTransform)tile.transform;
                    trt.anchorMin = trt.anchorMax = new Vector2(0f, 1f);
                    trt.pivot = new Vector2(0f, 1f);
                    trt.anchoredPosition = new Vector2(_L.Px(c * cell), -_L.Px(r * cell));
                    trt.sizeDelta = new Vector2(_L.Px(cell), _L.Px(cell));

                    // 极淡内边框（0.35 alpha）
                    var bdr = UiKit.CreateImage("Line", trt, Color.white);
                    bdr.sprite = UiSprites.RoundedPanel(Color.clear, TileBorder, 2, 1.2f);
                    bdr.type = Image.Type.Sliced;
                    UiKit.Stretch((RectTransform)bdr.transform);
                }
            }

            // 3. 珠子层
            _orbsLayerRt = UiKit.CreateRect("OrbsLayer", _boardRootRt);
            UiKit.Stretch(_orbsLayerRt);

            _orbImgs = new Image[rows, cols];
            _orbRts = new RectTransform[rows, cols];
            _sealImgs = new Image[rows, cols];
            _slideTweens = new Coroutine[rows, cols];

            var sealSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_orb_seal.png");
            float orbSzPx = _L.Px(cell * 0.92f);
            float sealSzPx = _L.Px(cell * 0.96f);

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
                    ort.sizeDelta = new Vector2(orbSzPx, orbSzPx);
                    _orbImgs[r, c] = img;
                    _orbRts[r, c] = ort;

                    var seal = UiKit.CreateImage($"Seal_{r}_{c}", ort, Color.white);
                    seal.sprite = sealSp;
                    seal.preserveAspect = true;
                    UiKit.AnchorCenter((RectTransform)seal.transform, 0f, 0f, sealSzPx, sealSzPx);
                    seal.gameObject.SetActive(false);
                    _sealImgs[r, c] = seal;
                }
            }

            // 4. 拎起跟手浮珠（1.15x 放大，始终在最顶）
            _dragFloatImg = UiKit.CreateImage("DragFloatOrb", _boardRootRt, Color.white);
            _dragFloatImg.preserveAspect = true;
            _dragFloatRt = (RectTransform)_dragFloatImg.transform;
            _dragFloatRt.anchorMin = _dragFloatRt.anchorMax = new Vector2(0f, 1f);
            _dragFloatRt.pivot = new Vector2(0.5f, 0.5f);
            float floatSzPx = _L.Px(cell * 0.92f * 1.15f);
            _dragFloatRt.sizeDelta = new Vector2(floatSzPx, floatSzPx);
            _dragFloatImg.gameObject.SetActive(false);

            // 5. 透明触摸接收面（稍向外扩 12px 边缘容错）
            var surfaceImg = UiKit.CreateImage("BoardTouchSurface", _boardRootRt, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)surfaceImg.transform, -12, -12, -12, -12);
            var surface = surfaceImg.gameObject.AddComponent<BoardPointerSurface>();
            surface.OnDown = HandlePointerDown;
            surface.OnMove = HandlePointerMove;
            surface.OnUp = HandlePointerUp;

            SyncAllSprites();
        }

        public Vector2 WorldPos750Of(BoardCell cell)
        {
            float csz = BattleLayoutMetrics.BoardCellSize;
            return new Vector2(
                _L.BoardX + cell.C * csz + csz * 0.5f,
                _L.BoardY + cell.R * csz + csz * 0.5f);
        }

        private Vector2 CellLocalPos(int r, int c)
        {
            float csz = BattleLayoutMetrics.BoardCellSize;
            return new Vector2(_L.Px(c * csz + csz * 0.5f), -_L.Px(r * csz + csz * 0.5f));
        }

        public void SyncAllSprites()
        {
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

        private void ApplyCellVisual(int r, int c)
        {
            string orb = _board.Get(r, c);
            var img = _orbImgs[r, c];
            var seal = _sealImgs[r, c];
            if (string.IsNullOrEmpty(orb))
            {
                img.enabled = false;
                seal.gameObject.SetActive(false);
                return;
            }
            img.enabled = true;
            var sp = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(orb));
            img.sprite = sp;

            bool locked = _board.IsLocked(r, c);
            bool active = _isOrbActive == null || _isOrbActive(orb);
            bool isDraggedCell = _dragging && r == _dragR && c == _dragC;

            if (isDraggedCell)
            {
                img.color = new Color(1f, 1f, 1f, 0.35f);
            }
            else if (locked)
            {
                img.color = SealedTint;
            }
            else if (!active)
            {
                img.color = new Color(1f, 1f, 1f, 0.42f);
            }
            else
            {
                img.color = sp != null ? Color.white : UiTheme.ElementColor(orb);
            }
            seal.gameObject.SetActive(locked);
        }

        public void Update(float dt)
        {
            if (!_dragging || !_hasSwapped) return;
            _dragTimer += dt;
            if (_dragTimer >= _dragLimit)
            {
                EndDrag();
            }
        }

        public void CancelDrag()
        {
            if (!_dragging) return;
            _dragging = false;
            _hasSwapped = false;
            _dragFloatImg.gameObject.SetActive(false);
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

            float csz = BattleLayoutMetrics.BoardCellSize;
            int col = Mathf.Clamp(Mathf.FloorToInt(x750 / csz), 0, _board.Cols - 1);
            int row = Mathf.Clamp(Mathf.FloorToInt(y750 / csz), 0, _board.Rows - 1);
            if (_board.IsLocked(row, col))
            {
                AudioManager.PlaySfx("error_denied", 0.7f);
                PlatformService.VibrateShort("light");
                return;
            }
            string orb = _board.Get(row, col);
            if (string.IsNullOrEmpty(orb)) return;

            _dragging = true;
            _hasSwapped = false;
            _dragR = row;
            _dragC = col;
            _dragTimer = 0f;
            _dragLimit = Mathf.Max(1f, _dragTimeLimit != null ? _dragTimeLimit() : 12f);
            _swapLockUntil = 0f;

            AudioManager.PlayPickUp();
            PlatformService.VibrateShort("light");
            _onDragStart?.Invoke();

            _dragFloatImg.sprite = AssetLoader.LoadSpriteSync(AssetLoader.OrbImagePath(orb));
            _dragFloatImg.color = Color.white;
            UpdateFloatOrbPos(x750, y750);
            _dragFloatImg.gameObject.SetActive(true);
            ApplyCellVisual(row, col);
        }

        private void HandlePointerMove(Vector2 screenPos)
        {
            if (!_dragging) return;
            ScreenToBoardLocal750(screenPos, out float x750, out float y750);
            UpdateFloatOrbPos(x750, y750);

            if (Time.unscaledTime < _swapLockUntil) return;

            // 1:1 复刻 boardDragMath.ts pickOrthoSwapTarget（迟滞阈值 16%）
            if (!PickOrthoSwapTarget(_dragR, _dragC, x750, y750, out int tr, out int tc)) return;
            if (_board.IsLocked(tr, tc)) return;

            int oldR = _dragR;
            int oldC = _dragC;
            _board.Swap(oldR, oldC, tr, tc);
            _dragR = tr;
            _dragC = tc;
            _hasSwapped = true;
            _swapLockUntil = Time.unscaledTime + BattleLayoutMetrics.AnimOrbSwapLogicLock;

            AudioManager.PlaySwap();

            // 刷新两格贴图，并让被换到 (oldR, oldC) 的邻珠从 (tr, tc) 4 帧平滑滑位
            ApplyCellVisual(oldR, oldC);
            ApplyCellVisual(tr, tc);
            _orbRts[tr, tc].anchoredPosition = CellLocalPos(tr, tc);
            StartNeighborSlide(oldR, oldC, CellLocalPos(tr, tc), CellLocalPos(oldR, oldC));
        }

        private void HandlePointerUp()
        {
            if (!_dragging) return;
            EndDrag();
        }

        private void EndDrag()
        {
            if (!_dragging) return;
            bool didMove = _hasSwapped;
            _dragging = false;
            _hasSwapped = false;
            _dragFloatImg.gameObject.SetActive(false);
            AudioManager.PlayDragEnd();
            ApplyCellVisual(_dragR, _dragC);
            _onDragEnd?.Invoke(didMove);
        }

        private void UpdateFloatOrbPos(float x750, float y750)
        {
            float half = BattleLayoutMetrics.BoardCellSize * 0.5f;
            float cx = Mathf.Clamp(x750, half, _L.BoardW - half);
            float cy = Mathf.Clamp(y750, half, _L.BoardH - half);
            _dragFloatRt.anchoredPosition = new Vector2(_L.Px(cx), -_L.Px(cy));
        }

        private bool PickOrthoSwapTarget(int curR, int curC, float x750, float y750, out int tr, out int tc)
        {
            tr = curR;
            tc = curC;
            float cell = BattleLayoutMetrics.BoardCellSize;
            float centerX = (curC + 0.5f) * cell;
            float centerY = (curR + 0.5f) * cell;
            float dx = x750 - centerX;
            float dy = y750 - centerY;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            // 对齐 src/game/board/boardDragMath.ts：0.58 * cell 欧氏阈值 + 封印邻格自动回退次轴未封印格
            if (dist < cell * 0.58f) return false;

            bool horizFirst = Mathf.Abs(dx) >= Mathf.Abs(dy);
            int pR = horizFirst ? curR : curR + (dy > 0 ? 1 : -1);
            int pC = horizFirst ? curC + (dx > 0 ? 1 : -1) : curC;
            if (pR >= 0 && pR < _board.Rows && pC >= 0 && pC < _board.Cols && !_board.IsLocked(pR, pC))
            {
                tr = pR;
                tc = pC;
                return true;
            }

            float secDisp = horizFirst ? Mathf.Abs(dy) : Mathf.Abs(dx);
            if (secDisp >= cell * 0.38f)
            {
                int sR = horizFirst ? curR + (dy > 0 ? 1 : -1) : curR;
                int sC = horizFirst ? curC : curC + (dx > 0 ? 1 : -1);
                if (sR >= 0 && sR < _board.Rows && sC >= 0 && sC < _board.Cols && !_board.IsLocked(sR, sC))
                {
                    tr = sR;
                    tc = sC;
                    return true;
                }
            }
            return false;
        }

        private void StartNeighborSlide(int r, int c, Vector2 fromPos, Vector2 toPos)
        {
            StopSlideTween(r, c);
            _slideTweens[r, c] = _host.StartCoroutine(SlideOrbRoutine(r, c, fromPos, toPos));
        }

        private void StopSlideTween(int r, int c)
        {
            if (_slideTweens != null && _slideTweens[r, c] != null)
            {
                _host.StopCoroutine(_slideTweens[r, c]);
                _slideTweens[r, c] = null;
            }
        }

        private IEnumerator SlideOrbRoutine(int r, int c, Vector2 fromPos, Vector2 toPos)
        {
            var rt = _orbRts[r, c];
            float dur = BattleLayoutMetrics.AnimOrbSwapVisual;
            float t = 0f;
            rt.anchoredPosition = fromPos;
            while (t < dur && rt != null)
            {
                t += Time.deltaTime;
                rt.anchoredPosition = Vector2.Lerp(fromPos, toPos, BattleEasings.OutQuad(t / dur));
                yield return null;
            }
            if (rt != null) rt.anchoredPosition = toPos;
            _slideTweens[r, c] = null;
        }

        // ════════════ 1:1 消除 / 重力回弹 / 转珠动画（boardAnimations.ts） ════════════

        /// <summary>单组消除动画（0.32s：前 30% 弹大至 1.25x，后 70% 缩至 0.01 并淡出）。</summary>
        public IEnumerator PlayClearGroupRoutine(IReadOnlyList<BoardCell> cells)
        {
            if (cells == null || cells.Count == 0) yield break;
            float dur = BattleLayoutMetrics.AnimOrbClear;
            float popDur = dur * 0.30f;
            float shrinkDur = dur * 0.70f;

            // Phase 1: 1.0 -> 1.25 (OutQuad)
            float t = 0f;
            while (t < popDur)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(1f, 1.25f, BattleEasings.OutQuad(t / popDur));
                for (int i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    _orbRts[cell.R, cell.C].localScale = Vector3.one * s;
                }
                yield return null;
            }

            // Phase 2: 1.25 -> 0.01 & alpha 1 -> 0 (InQuad)
            t = 0f;
            while (t < shrinkDur)
            {
                t += Time.deltaTime;
                float u = BattleEasings.InQuad(t / shrinkDur);
                float s = Mathf.Lerp(1.25f, 0.01f, u);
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
                yield return null;
            }

            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                _orbImgs[cell.R, cell.C].enabled = false;
                _orbRts[cell.R, cell.C].localScale = Vector3.one;
            }
        }

        /// <summary>重力下落补珠动画（距离缩放时长 + EaseOutBounce 落地回弹，1:1 对齐 playBoardFall）。</summary>
        public IEnumerator PlayFallRoutine(List<FallMove> moves)
        {
            SyncAllSprites();
            if (moves == null || moves.Count == 0) yield break;

            int n = moves.Count;
            var starts = new Vector2[n];
            var ends = new Vector2[n];
            var durs = new float[n];
            float maxDur = 0f;

            for (int i = 0; i < n; i++)
            {
                var m = moves[i];
                int startR = m.FromRow.HasValue ? m.FromRow.Value : -m.SpawnAbove;
                float dist = Mathf.Max(1f, m.ToRow - startR);
                float d = BattleLayoutMetrics.AnimOrbFall * (0.5f + 0.5f * Mathf.Min(dist / 3f, 1f));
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
                    _orbRts[m.ToRow, m.Col].anchoredPosition = Vector2.LerpUnclamped(starts[i], ends[i], BattleEasings.OutBounce(u));
                }
                yield return null;
            }

            for (int i = 0; i < n; i++)
            {
                var m = moves[i];
                _orbRts[m.ToRow, m.Col].anchoredPosition = ends[i];
            }
        }

        /// <summary>技能转珠翻面动画（先缩至 0.1x 换珠再 EaseOutBack 弹回 1.0x）。</summary>
        public IEnumerator PlayConvertRoutine(List<BoardCell> cells, string toOrb)
        {
            if (cells == null || cells.Count == 0) yield break;
            float t = 0f;
            const float shrinkDur = 0.11f;
            while (t < shrinkDur)
            {
                t += Time.deltaTime;
                float s = Mathf.Lerp(1f, 0.1f, BattleEasings.InQuad(t / shrinkDur));
                for (int i = 0; i < cells.Count; i++)
                    _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one * s;
                yield return null;
            }

            for (int i = 0; i < cells.Count; i++) ApplyCellVisual(cells[i].R, cells[i].C);

            t = 0f;
            const float popDur = 0.18f;
            while (t < popDur)
            {
                t += Time.deltaTime;
                float s = Mathf.LerpUnclamped(0.1f, 1f, BattleEasings.OutBack(t / popDur));
                for (int i = 0; i < cells.Count; i++)
                    _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one * s;
                yield return null;
            }

            for (int i = 0; i < cells.Count; i++)
                _orbRts[cells[i].R, cells[i].C].localScale = Vector3.one;
        }
    }
}
