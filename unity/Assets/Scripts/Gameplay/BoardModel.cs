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

    public sealed class MatchGroup
    {
        public string Orb;
        public List<BoardCell> Cells = new List<BoardCell>();
        public int WaveIndex;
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

        private readonly string[,] _grid;
        private readonly bool[,] _locked;
        private readonly Func<double> _rng;
        private readonly string[] _spawnPool;

        private static readonly int[] Dr = { 0, 0, 1, -1 };
        private static readonly int[] Dc = { 1, -1, 0, 0 };

        public BoardModel(Func<double> rng = null, IList<string> spawnPool = null, int? cols = null, int? rows = null)
        {
            var combat = BalanceDatabase.Instance.Root.Combat;
            Cols = cols ?? combat.BoardCols;
            Rows = rows ?? combat.BoardRows;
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
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    _grid[r, c] = RandomOrb();
                    _locked[r, c] = false;
                }
            }
            RemoveInitialMatches();
        }

        private static readonly System.Random SharedRand = new System.Random();
        private static double DefaultRng() => SharedRand.NextDouble();

        public string Get(int r, int c) => _grid[r, c];
        public void Set(int r, int c, string orb) => _grid[r, c] = orb;
        public bool InBounds(int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols;
        public bool IsLocked(int r, int c) => InBounds(r, c) && _locked[r, c];

        public void Swap(int r1, int c1, int r2, int c2)
        {
            string tmp = _grid[r1, c1];
            _grid[r1, c1] = _grid[r2, c2];
            _grid[r2, c2] = tmp;

            bool lt = _locked[r1, c1];
            _locked[r1, c1] = _locked[r2, c2];
            _locked[r2, c2] = lt;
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
                    groups.Add(group);
                }
            }
            return groups;
        }

        public void ClearCells(IList<BoardCell> cells)
        {
            for (int i = 0; i < cells.Count; i++)
            {
                var cell = cells[i];
                _grid[cell.R, cell.C] = null;
                _locked[cell.R, cell.C] = false;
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
                        _grid[r, c] = null;
                        _locked[r, c] = false;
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
