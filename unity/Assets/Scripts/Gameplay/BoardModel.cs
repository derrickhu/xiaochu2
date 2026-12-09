using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public readonly struct BoardCell : IEquatable<BoardCell>
    {
        public readonly int R;
        public readonly int C;

        public BoardCell(int r, int c)
        {
            R = r;
            C = c;
        }

        public bool Equals(BoardCell other) => R == other.R && C == other.C;
        public override bool Equals(object obj) => obj is BoardCell other && Equals(other);
        public override int GetHashCode() => (R << 8) ^ C;
    }

    public enum MatchShapeKind
    {
        Normal = 0,
        /// <summary>4 连直线（双体破甲：伤害 ×1.30 + 无视 40% 防御）。</summary>
        Tpa4 = 1,
        /// <summary>5 颗 3×3 拐角 L 字（破封圣印：伤害 ×1.40 + 隔空解除全盘最多 3 颗封印珠）。</summary>
        LShape = 2,
        /// <summary>5 颗正十字 +（攻击珠 ×1.65 核爆；心珠 ×1.35 回复 + 1 回合 35% 十字铁壁减伤）。</summary>
        Cross5 = 3,
        /// <summary>包含 3×3 实心九宫格（伤害 ×2.10 + 100% 强制无视无效盾 + 穿透 50% 敌方减伤与防御）。</summary>
        VdpBox3x3 = 4,
        /// <summary>包含完整 6 颗横向整排（本回合该属性全队每满 1 排额外 +25% 增伤）。</summary>
        RowFull = 5,
    }

    public sealed class MatchGroup
    {
        public string Orb;
        public List<BoardCell> Cells = new List<BoardCell>();
        public int WaveIndex;
        public MatchShapeKind Shape = MatchShapeKind.Normal;
        public int FullRowCount;
        public int EnhancedCount;
    }

    public sealed class FallMove
    {
        public int Col;
        public int ToRow;
        public string Orb;
        public int? FromRow;
        public int SpawnAbove;
    }

    /// <summary>
    /// 6×5 棋盘纯逻辑模型（1:1 对齐 src/game/board/BoardModel.ts）：
    /// 初始无三连生成、封印珠（不可拖/不可消/邻格消除解锁）、行列 3+ 连与 BFS 同色连通合并、重力下落补珠、转珠技能。
    /// </summary>
    public sealed class BoardModel
    {
        public int Cols { get; }
        public int Rows { get; }
        public double EnhancedSpawnRate { get; set; }

        private readonly string[,] _grid;
        private readonly bool[,] _locked;
        private readonly bool[,] _enhanced;
        private readonly bool[,] _shrouded;
        private readonly bool[,] _roulette;
        private readonly Func<double> _rng;
        private readonly string[] _spawnPool;

        private static readonly string[] RouletteCycle = { "metal", "wood", "water", "fire", "earth", "heart" };
        private static readonly int[] Dr = { 0, 0, 1, -1 };
        private static readonly int[] Dc = { 1, -1, 0, 0 };

        public BoardModel(Func<double> rng = null, IList<string> spawnPool = null, int? cols = null, int? rows = null, double enhancedSpawnRate = 0.0)
        {
            var combat = BalanceDatabase.Instance.Root.Combat;
            Cols = cols ?? combat.BoardCols;
            Rows = rows ?? combat.BoardRows;
            EnhancedSpawnRate = Math.Max(0.0, Math.Min(0.85, enhancedSpawnRate));
            _rng = rng ?? DefaultRng;

            if (spawnPool != null && spawnPool.Count >= 3)
            {
                _spawnPool = new string[spawnPool.Count];
                for (int i = 0; i < spawnPool.Count; i++) _spawnPool[i] = spawnPool[i];
            }
            else
            {
                _spawnPool = combat.OrbTypes.ToArray();
            }

            _grid = new string[Rows, Cols];
            _locked = new bool[Rows, Cols];
            _enhanced = new bool[Rows, Cols];
            _shrouded = new bool[Rows, Cols];
            _roulette = new bool[Rows, Cols];
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    _grid[r, c] = RandomOrb();
                    _locked[r, c] = false;
                    _enhanced[r, c] = RollEnhanced(_grid[r, c]);
                }
            }
            RemoveInitialMatches();
        }

        private bool RollEnhanced(string orb) =>
            EnhancedSpawnRate > 0.0 && !string.IsNullOrEmpty(orb) && orb != "poison" && _rng() < EnhancedSpawnRate;

        private static readonly System.Random SharedRand = new System.Random();
        private static double DefaultRng() => SharedRand.NextDouble();

        public string Get(int r, int c) => _grid[r, c];
        public void Set(int r, int c, string orb)
        {
            _grid[r, c] = orb;
            if (orb == "poison") _enhanced[r, c] = false;
        }
        public bool InBounds(int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols;
        public bool IsLocked(int r, int c) => InBounds(r, c) && _locked[r, c];
        public bool IsEnhanced(int r, int c) => InBounds(r, c) && _enhanced[r, c];
        public bool IsShrouded(int r, int c) => InBounds(r, c) && _shrouded[r, c];
        public bool IsRoulette(int r, int c) => InBounds(r, c) && _roulette[r, c];

        public void SetEnhanced(int r, int c, bool val)
        {
            if (InBounds(r, c) && _grid[r, c] != "poison") _enhanced[r, c] = val;
        }

        public void SetShrouded(int r, int c, bool val)
        {
            if (InBounds(r, c) && !string.IsNullOrEmpty(_grid[r, c])) _shrouded[r, c] = val;
        }

        public void RevealShroud(int r, int c)
        {
            if (InBounds(r, c)) _shrouded[r, c] = false;
        }

        public void SetRoulette(int r, int c, bool val)
        {
            if (InBounds(r, c)) _roulette[r, c] = val;
        }

        public bool HasShrouded()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_shrouded[r, c]) return true;
            return false;
        }

        public bool HasRoulette()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_roulette[r, c]) return true;
            return false;
        }

        public void Swap(int r1, int c1, int r2, int c2)
        {
            string tmp = _grid[r1, c1];
            _grid[r1, c1] = _grid[r2, c2];
            _grid[r2, c2] = tmp;

            bool lt = _locked[r1, c1];
            _locked[r1, c1] = _locked[r2, c2];
            _locked[r2, c2] = lt;

            bool et = _enhanced[r1, c1];
            _enhanced[r1, c1] = _enhanced[r2, c2];
            _enhanced[r2, c2] = et;

            // 触碰换过的暗黑盖布珠立刻揭露真身（PAD 经典「摸黑解盲」体验）
            _shrouded[r1, c1] = false;
            _shrouded[r2, c2] = false;
        }

        public bool HasLocked()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_locked[r, c]) return true;
            return false;
        }

        public List<BoardCell> LockedCells()
        {
            var list = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_locked[r, c]) list.Add(new BoardCell(r, c));
            return list;
        }

        public void Seal(int r, int c)
        {
            if (InBounds(r, c) && !string.IsNullOrEmpty(_grid[r, c])) _locked[r, c] = true;
        }

        public List<BoardCell> SealRandom(int count)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (!string.IsNullOrEmpty(_grid[r, c]) && !_locked[r, c])
                        candidates.Add(new BoardCell(r, c));

            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
                _locked[candidates[i].R, candidates[i].C] = true;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public List<BoardCell> SealColumns(int count)
        {
            var sealedList = new List<BoardCell>();
            for (int i = 0; i < count; i++)
            {
                int bestCol = -1;
                int bestFree = 0;
                for (int c = 0; c < Cols; c++)
                {
                    int free = 0;
                    for (int r = 0; r < Rows; r++)
                        if (!string.IsNullOrEmpty(_grid[r, c]) && !_locked[r, c]) free++;
                    if (free > bestFree) { bestFree = free; bestCol = c; }
                }
                if (bestCol < 0) break;
                for (int r = 0; r < Rows; r++)
                {
                    if (string.IsNullOrEmpty(_grid[r, bestCol]) || _locked[r, bestCol]) continue;
                    _locked[r, bestCol] = true;
                    sealedList.Add(new BoardCell(r, bestCol));
                }
            }
            return sealedList;
        }

        public List<BoardCell> SealByOrb(string orb)
        {
            var sealedList = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (_grid[r, c] != orb || _locked[r, c]) continue;
                    _locked[r, c] = true;
                    sealedList.Add(new BoardCell(r, c));
                }
            }
            return sealedList;
        }

        public List<BoardCell> UnsealAll()
        {
            var cells = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (_locked[r, c])
                    {
                        _locked[r, c] = false;
                        cells.Add(new BoardCell(r, c));
                    }
                }
            }
            return cells;
        }

        private string MatchColor(int r, int c) => _locked[r, c] ? null : _grid[r, c];

        public List<MatchGroup> FindMatches(int waveIndex = 0)
        {
            var marked = new bool[Rows, Cols];

            // 横向 3+ 连
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c <= Cols - 3; c++)
                {
                    string a = MatchColor(r, c);
                    if (a != null && a == MatchColor(r, c + 1) && a == MatchColor(r, c + 2))
                    {
                        int end = c + 2;
                        while (end + 1 < Cols && MatchColor(r, end + 1) == a) end++;
                        for (int cc = c; cc <= end; cc++) marked[r, cc] = true;
                        c = end;
                    }
                }
            }

            // 纵向 3+ 连
            for (int c = 0; c < Cols; c++)
            {
                for (int r = 0; r <= Rows - 3; r++)
                {
                    string a = MatchColor(r, c);
                    if (a != null && a == MatchColor(r + 1, c) && a == MatchColor(r + 2, c))
                    {
                        int end = r + 2;
                        while (end + 1 < Rows && MatchColor(end + 1, c) == a) end++;
                        for (int rr = r; rr <= end; rr++) marked[rr, c] = true;
                        r = end;
                    }
                }
            }

            // 相邻同色标记珠 BFS 合并为组（十字/L/T 形算一组）
            var visited = new bool[Rows, Cols];
            var groups = new List<MatchGroup>();
            var queue = new Queue<BoardCell>();

            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (!marked[r, c] || visited[r, c]) continue;
                    string orb = _grid[r, c];
                    var group = new MatchGroup { Orb = orb, WaveIndex = waveIndex };
                    queue.Clear();
                    queue.Enqueue(new BoardCell(r, c));
                    visited[r, c] = true;
                    while (queue.Count > 0)
                    {
                        var cur = queue.Dequeue();
                        group.Cells.Add(cur);
                        if (_enhanced[cur.R, cur.C]) group.EnhancedCount++;
                        for (int d = 0; d < 4; d++)
                        {
                            int nr = cur.R + Dr[d];
                            int nc = cur.C + Dc[d];
                            if (InBounds(nr, nc) && !visited[nr, nc] && marked[nr, nc] && _grid[nr, nc] == orb)
                            {
                                visited[nr, nc] = true;
                                queue.Enqueue(new BoardCell(nr, nc));
                            }
                        }
                    }
                    ClassifyMatchShape(group, Cols);
                    groups.Add(group);
                }
            }
            return groups;
        }

        /// <summary>
        /// 识别消除连通组的五大顶级转珠战术形状（优先级：九宫 3×3 > 十字 + > 5 珠 L 字 > 横排整行 > 4 连破甲）。
        /// </summary>
        public static void ClassifyMatchShape(MatchGroup group, int boardCols = 6)
        {
            if (group == null || group.Cells == null || group.Cells.Count < 4)
            {
                if (group != null)
                {
                    group.Shape = MatchShapeKind.Normal;
                    group.FullRowCount = 0;
                }
                return;
            }

            var cells = group.Cells;
            int n = cells.Count;
            int minR = int.MaxValue, maxR = int.MinValue;
            int minC = int.MaxValue, maxC = int.MinValue;
            var set = new HashSet<int>();
            var rowCounts = new Dictionary<int, int>();

            for (int i = 0; i < n; i++)
            {
                int r = cells[i].R;
                int c = cells[i].C;
                if (r < minR) minR = r;
                if (r > maxR) maxR = r;
                if (c < minC) minC = c;
                if (c > maxC) maxC = c;
                int key = (r << 8) ^ c;
                if (set.Add(key))
                {
                    rowCounts[r] = rowCounts.TryGetValue(r, out int rc) ? rc + 1 : 1;
                }
            }

            int fullRows = 0;
            if (boardCols >= 5)
            {
                foreach (var kv in rowCounts)
                {
                    if (kv.Value >= boardCols) fullRows++;
                }
            }
            group.FullRowCount = fullRows;

            // 1. 3×3 九宫贯通（包含完整 3×3 实心块，≥9 颗）
            if (n >= 9 && (maxR - minR) >= 2 && (maxC - minC) >= 2)
            {
                for (int r0 = minR; r0 <= maxR - 2; r0++)
                {
                    for (int c0 = minC; c0 <= maxC - 2; c0++)
                    {
                        bool solid = true;
                        for (int dr = 0; dr < 3 && solid; dr++)
                        {
                            for (int dc = 0; dc < 3; dc++)
                            {
                                if (!set.Contains(((r0 + dr) << 8) ^ (c0 + dc)))
                                {
                                    solid = false;
                                    break;
                                }
                            }
                        }
                        if (solid)
                        {
                            group.Shape = MatchShapeKind.VdpBox3x3;
                            return;
                        }
                    }
                }
            }

            // 2. 精准 5 珠十字（+）与精准 5 珠拐角 L 字
            if (n == 5 && (maxR - minR) == 2 && (maxC - minC) == 2)
            {
                int cr = minR + 1;
                int cc = minC + 1;
                if (set.Contains((cr << 8) ^ cc)
                    && set.Contains(((cr - 1) << 8) ^ cc)
                    && set.Contains(((cr + 1) << 8) ^ cc)
                    && set.Contains((cr << 8) ^ (cc - 1))
                    && set.Contains((cr << 8) ^ (cc + 1)))
                {
                    group.Shape = MatchShapeKind.Cross5;
                    return;
                }

                // L 字：3×3 框内恰好 1 条满 3 格边（底或顶）+ 1 条满 3 格边（左或右）交于四角顶点
                int[] cornerRows = { minR, maxR };
                int[] cornerCols = { minC, maxC };
                for (int ri = 0; ri < 2; ri++)
                {
                    int vr = cornerRows[ri];
                    bool fullH = set.Contains((vr << 8) ^ minC)
                        && set.Contains((vr << 8) ^ (minC + 1))
                        && set.Contains((vr << 8) ^ maxC);
                    if (!fullH) continue;
                    for (int ci = 0; ci < 2; ci++)
                    {
                        int vc = cornerCols[ci];
                        bool fullV = set.Contains((minR << 8) ^ vc)
                            && set.Contains(((minR + 1) << 8) ^ vc)
                            && set.Contains((maxR << 8) ^ vc);
                        if (fullV)
                        {
                            group.Shape = MatchShapeKind.LShape;
                            return;
                        }
                    }
                }
            }

            // 3. 横排齐鸣（整行 6 颗同色）
            if (fullRows > 0)
            {
                group.Shape = MatchShapeKind.RowFull;
                return;
            }

            // 4. 4 连破甲（恰好 4 颗单行或单列直线）
            if (n == 4 && (minR == maxR || minC == maxC))
            {
                group.Shape = MatchShapeKind.Tpa4;
                return;
            }

            group.Shape = MatchShapeKind.Normal;
        }

        /// <summary>隔空随机解除全盘最多 count 颗封印珠（L 字破封专属效果）。</summary>
        public List<BoardCell> UnsealRandom(int count)
        {
            var picked = new List<BoardCell>();
            if (count <= 0) return picked;
            var locked = LockedCells();
            int n = Math.Min(count, locked.Count);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (locked.Count - i));
                if (j >= locked.Count) j = locked.Count - 1;
                var tmp = locked[i];
                locked[i] = locked[j];
                locked[j] = tmp;
                _locked[locked[i].R, locked[i].C] = false;
                picked.Add(locked[i]);
            }
            return picked;
        }

        public void ClearCells(IList<BoardCell> cells)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                _grid[cell.R, cell.C] = null;
                _locked[cell.R, cell.C] = false;
                _enhanced[cell.R, cell.C] = false;
                _shrouded[cell.R, cell.C] = false;
            }
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                for (int d = 0; d < 4; d++)
                {
                    int nr = cell.R + Dr[d];
                    int nc = cell.C + Dc[d];
                    if (InBounds(nr, nc) && _locked[nr, nc]) _locked[nr, nc] = false;
                }
            }
        }

        public List<BoardCell> UnshroudAll()
        {
            var cleared = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (_shrouded[r, c])
                    {
                        _shrouded[r, c] = false;
                        cleared.Add(new BoardCell(r, c));
                    }
                }
            }
            return cleared;
        }

        public List<BoardCell> ShroudRandom(int count)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (!string.IsNullOrEmpty(_grid[r, c]) && !_shrouded[r, c] && !_locked[r, c])
                        candidates.Add(new BoardCell(r, c));
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i]; candidates[i] = candidates[j]; candidates[j] = tmp;
                _shrouded[candidates[i].R, candidates[i].C] = true;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public List<BoardCell> SpawnPoison(int count)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (!string.IsNullOrEmpty(_grid[r, c]) && _grid[r, c] != "poison" && !_locked[r, c])
                        candidates.Add(new BoardCell(r, c));
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i]; candidates[i] = candidates[j]; candidates[j] = tmp;
                _grid[candidates[i].R, candidates[i].C] = "poison";
                _enhanced[candidates[i].R, candidates[i].C] = false;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public List<BoardCell> EnhanceRandom(int count, string elementFilter = null)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    string orb = _grid[r, c];
                    if (string.IsNullOrEmpty(orb) || orb == "poison" || _enhanced[r, c]) continue;
                    if (!string.IsNullOrEmpty(elementFilter) && orb != elementFilter) continue;
                    candidates.Add(new BoardCell(r, c));
                }
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i]; candidates[i] = candidates[j]; candidates[j] = tmp;
                _enhanced[candidates[i].R, candidates[i].C] = true;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public List<BoardCell> AddRouletteRandom(int count)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (!_roulette[r, c] && !_locked[r, c])
                        candidates.Add(new BoardCell(r, c));
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i]; candidates[i] = candidates[j]; candidates[j] = tmp;
                _roulette[candidates[i].R, candidates[i].C] = true;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public void ClearRoulette()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    _roulette[r, c] = false;
        }

        /// <summary>推进全部轮盘变色珠格（跳过玩家手中正拎起的格位与封印格）。</summary>
        public List<BoardCell> TickRoulette(int? excludeR = null, int? excludeC = null)
        {
            var changed = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (!_roulette[r, c] || _locked[r, c]) continue;
                    if (excludeR.HasValue && excludeC.HasValue && r == excludeR.Value && c == excludeC.Value) continue;
                    string cur = _grid[r, c];
                    int idx = Array.IndexOf(RouletteCycle, cur);
                    string next = RouletteCycle[(idx + 1) % RouletteCycle.Length];
                    _grid[r, c] = next;
                    changed.Add(new BoardCell(r, c));
                }
            }
            return changed;
        }

        public List<FallMove> Collapse()
        {
            var moves = new List<FallMove>();
            for (int c = 0; c < Cols; c++)
            {
                int writeRow = Rows - 1;
                for (int r = Rows - 1; r >= 0; r--)
                {
                    string orb = _grid[r, c];
                    if (orb == null) continue;
                    if (r != writeRow)
                    {
                        _grid[writeRow, c] = orb;
                        _locked[writeRow, c] = _locked[r, c];
                        _enhanced[writeRow, c] = _enhanced[r, c];
                        _shrouded[writeRow, c] = _shrouded[r, c];
                        _grid[r, c] = null;
                        _locked[r, c] = false;
                        _enhanced[r, c] = false;
                        _shrouded[r, c] = false;
                        moves.Add(new FallMove { Col = c, ToRow = writeRow, Orb = orb, FromRow = r, SpawnAbove = 0 });
                    }
                    writeRow--;
                }
                int spawnAbove = 1;
                for (int r = writeRow; r >= 0; r--)
                {
                    string orb = RandomOrb();
                    _grid[r, c] = orb;
                    _locked[r, c] = false;
                    _enhanced[r, c] = RollEnhanced(orb);
                    _shrouded[r, c] = false;
                    moves.Add(new FallMove { Col = c, ToRow = r, Orb = orb, FromRow = null, SpawnAbove = spawnAbove });
                    spawnAbove++;
                }
            }
            return moves;
        }

        public List<BoardCell> ConvertRandom(string to, int count, string from = null)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    string orb = _grid[r, c];
                    if (string.IsNullOrEmpty(orb) || orb == to || _locked[r, c]) continue;
                    if (!string.IsNullOrEmpty(from) && orb != from) continue;
                    candidates.Add(new BoardCell(r, c));
                }
            }
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
                _grid[candidates[i].R, candidates[i].C] = to;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        public List<BoardCell> ConvertRow(string to) => ConvertLine(true, to);
        public List<BoardCell> ConvertCol(string to) => ConvertLine(false, to);

        public List<BoardCell> ConvertCross(string to)
        {
            var rowCells = ConvertLine(true, to);
            var colCells = ConvertLine(false, to);
            var seen = new HashSet<int>();
            var merged = new List<BoardCell>(rowCells.Count + colCells.Count);
            for (int i = 0; i < rowCells.Count; i++)
            {
                seen.Add(rowCells[i].R * Cols + rowCells[i].C);
                merged.Add(rowCells[i]);
            }
            for (int i = 0; i < colCells.Count; i++)
            {
                if (seen.Add(colCells[i].R * Cols + colCells[i].C)) merged.Add(colCells[i]);
            }
            return merged;
        }

        private List<BoardCell> ConvertLine(bool isRow, string to)
        {
            int span = isRow ? Rows : Cols;
            int cross = isRow ? Cols : Rows;
            int bestLine = -1;
            int bestCount = -1;
            for (int line = 0; line < span; line++)
            {
                int cnt = 0;
                for (int i = 0; i < cross; i++)
                {
                    int r = isRow ? line : i;
                    int c = isRow ? i : line;
                    string orb = _grid[r, c];
                    if (!string.IsNullOrEmpty(orb) && orb != to && !_locked[r, c]) cnt++;
                }
                if (cnt > bestCount) { bestCount = cnt; bestLine = line; }
            }
            var picked = new List<BoardCell>();
            if (bestLine < 0 || bestCount <= 0) return picked;
            for (int i = 0; i < cross; i++)
            {
                int r = isRow ? bestLine : i;
                int c = isRow ? i : bestLine;
                string orb = _grid[r, c];
                if (!string.IsNullOrEmpty(orb) && orb != to && !_locked[r, c])
                {
                    _grid[r, c] = to;
                    picked.Add(new BoardCell(r, c));
                }
            }
            return picked;
        }

        private string RandomOrb()
        {
            int idx = (int)Math.Floor(_rng() * _spawnPool.Length);
            if (idx < 0) idx = 0;
            if (idx >= _spawnPool.Length) idx = _spawnPool.Length - 1;
            return _spawnPool[idx];
        }

        private void RemoveInitialMatches()
        {
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    int guard = 0;
                    while (FormsMatchAt(r, c) && guard < 20)
                    {
                        _grid[r, c] = RandomOrb();
                        guard++;
                    }
                }
            }
        }

        private bool FormsMatchAt(int r, int c)
        {
            string orb = _grid[r, c];
            if (orb == null) return false;
            if (c >= 2 && _grid[r, c - 1] == orb && _grid[r, c - 2] == orb) return true;
            if (r >= 2 && _grid[r - 1, c] == orb && _grid[r - 2, c] == orb) return true;
            return false;
        }
    }
}
