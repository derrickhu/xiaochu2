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
        public int ThornCount;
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
        private readonly bool[,] _thorn;
        private readonly bool[,] _cloud;
        private readonly Func<double> _rng;
        private readonly string[] _spawnPool;
        public int CloudTurnsLeft { get; private set; }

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
            _thorn = new bool[Rows, Cols];
            _cloud = new bool[Rows, Cols];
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
            if (orb == "poison")
            {
                _enhanced[r, c] = false;
                _thorn[r, c] = false;
            }
        }
        public bool InBounds(int r, int c) => r >= 0 && r < Rows && c >= 0 && c < Cols;

        /// <summary>1-1 第 1 笔 L 型拐弯转珠光轨（右 1 格 → 上 1 格，2 步直出 2 连击破除消消乐单换惯性）。</summary>
        public static readonly BoardCell[] Stage1Step1Waypoints =
        {
            new BoardCell(2, 1),
            new BoardCell(2, 2),
            new BoardCell(1, 2),
        };

        /// <summary>1-1 第 1 笔聚光亮格（路径格 + 实时成消的火纵三连 & 金横三连）。</summary>
        public static readonly BoardCell[] Stage1Step1SpotlightCells =
        {
            new BoardCell(1, 1), new BoardCell(2, 1), new BoardCell(3, 1),
            new BoardCell(2, 2), new BoardCell(1, 2), new BoardCell(1, 3), new BoardCell(1, 4),
        };

        /// <summary>1-1 第 2 笔 4 格阶梯转珠光轨（右→下→右→下，每跨 1 格实时亮起 1 组三连，直出 4 连核爆收尾！）。</summary>
        public static readonly BoardCell[] Stage1Step2Waypoints =
        {
            new BoardCell(1, 1),
            new BoardCell(1, 2),
            new BoardCell(2, 2),
            new BoardCell(2, 3),
            new BoardCell(3, 3),
        };

        /// <summary>1-1 第 2 笔聚光亮格（4 步路径 + 火/水/木/金 4 组三连全部高亮）。</summary>
        public static readonly BoardCell[] Stage1Step2SpotlightCells =
        {
            new BoardCell(0, 1), new BoardCell(1, 1), new BoardCell(2, 1),
            new BoardCell(1, 2), new BoardCell(1, 3), new BoardCell(1, 4),
            new BoardCell(2, 2), new BoardCell(3, 2), new BoardCell(4, 2),
            new BoardCell(2, 3), new BoardCell(3, 3), new BoardCell(3, 4), new BoardCell(3, 5),
        };

        /// <summary>
        /// 1-1 第 1 笔确定性教学盘（标准 6×5、4 色清爽、0 初始消、0 增伤珠）：
        /// 按住 (2,1) 金珠沿 L 型拖 2 格 (2,1)→(2,2)→(1,2)：
        /// - 跨第 1 格：背后瞬间亮起火纵三连 (1,1)(2,1)(3,1)（1 连！）
        /// - 拐弯跨第 2 格：指尖落定金横三连 (1,2)(1,3)(1,4)（2 连 + 金克木 1.75×！）
        /// </summary>
        public bool ApplyStage1TutorialLayout()
        {
            if (Rows != 5 || Cols != 6) return false;
            string[,] layout =
            {
                { "wood",  "water", "fire",  "wood",  "water", "fire"  },
                { "water", "fire",  "water", "metal", "metal", "wood"  },
                { "wood",  "metal", "fire",  "wood",  "water", "fire"  },
                { "water", "fire",  "wood",  "fire",  "wood",  "water" },
                { "wood",  "water", "fire",  "water", "fire",  "wood"  },
            };
            return ApplyCleanFixedLayout(layout);
        }

        /// <summary>
        /// 1-1 第 2 笔「4 连核爆」大师教学盘（标准 6×5、4 色清爽、0 初始消、0 增伤珠）：
        /// 按住 (1,1) 金珠沿阶梯拖 4 格 (1,1)→(1,2)→(2,2)→(2,3)→(3,3)：
        /// 第 1 步亮火 3 连 → 第 2 步亮水 3 连 → 第 3 步亮木 3 连 → 第 4 步亮金 3 连（保底 4 连 FEVER 斩杀！）
        /// </summary>
        public bool ApplyStage1TutorialStep2Layout()
        {
            if (Rows != 5 || Cols != 6) return false;
            string[,] layout =
            {
                { "wood",  "fire",  "metal", "wood",  "fire",  "water" },
                { "water", "metal", "fire",  "water", "water", "wood"  },
                { "metal", "fire",  "water", "wood",  "fire",  "metal" },
                { "fire",  "wood",  "wood",  "water", "metal", "metal" },
                { "water", "metal", "wood",  "fire",  "water", "wood"  },
            };
            return ApplyCleanFixedLayout(layout);
        }

        private bool ApplyCleanFixedLayout(string[,] layout)
        {
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    _grid[r, c] = layout[r, c];
                    _locked[r, c] = false;
                    _enhanced[r, c] = false;
                    _shrouded[r, c] = false;
                    _roulette[r, c] = false;
                    _thorn[r, c] = false;
                    _cloud[r, c] = false;
                }
            }
            return true;
        }

        public string[,] CaptureGridSnapshot()
        {
            var snap = new string[Rows, Cols];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    snap[r, c] = _grid[r, c];
            return snap;
        }

        public void RestoreGridSnapshot(string[,] snap)
        {
            if (snap == null || snap.GetLength(0) != Rows || snap.GetLength(1) != Cols) return;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    _grid[r, c] = snap[r, c];
        }
        public bool IsLocked(int r, int c) => InBounds(r, c) && _locked[r, c];
        public bool IsEnhanced(int r, int c) => InBounds(r, c) && _enhanced[r, c];
        public bool IsShrouded(int r, int c) => InBounds(r, c) && _shrouded[r, c];
        public bool IsRoulette(int r, int c) => InBounds(r, c) && _roulette[r, c];
        public bool IsThorn(int r, int c) => InBounds(r, c) && _thorn[r, c];
        public bool IsClouded(int r, int c) => InBounds(r, c) && _cloud[r, c];

        public void SetThorn(int r, int c, bool val)
        {
            if (InBounds(r, c) && !string.IsNullOrEmpty(_grid[r, c]) && _grid[r, c] != "poison" && !_locked[r, c])
                _thorn[r, c] = val;
        }

        public bool HasThorn()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_thorn[r, c]) return true;
            return false;
        }

        public int ThornCount()
        {
            int n = 0;
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_thorn[r, c]) n++;
            return n;
        }

        public bool HasCloud()
        {
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_cloud[r, c]) return true;
            return false;
        }

        public List<BoardCell> CloudCells()
        {
            var list = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (_cloud[r, c]) list.Add(new BoardCell(r, c));
            return list;
        }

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

            bool tt = _thorn[r1, c1];
            _thorn[r1, c1] = _thorn[r2, c2];
            _thorn[r2, c2] = tt;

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
                        if (_thorn[cur.R, cur.C]) group.ThornCount++;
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
                _thorn[cell.R, cell.C] = false;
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

        /// <summary>在盘面生成荆棘灵珠（拖拽经过扣 4% 血、成功消除则反哺 +12% 珠威）。</summary>
        public List<BoardCell> SpawnThorn(int count)
        {
            var candidates = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                    if (!string.IsNullOrEmpty(_grid[r, c]) && _grid[r, c] != "poison" && !_locked[r, c] && !_thorn[r, c])
                        candidates.Add(new BoardCell(r, c));
            int n = Math.Min(count, candidates.Count);
            var picked = new List<BoardCell>(n);
            for (int i = 0; i < n; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i]; candidates[i] = candidates[j]; candidates[j] = tmp;
                _thorn[candidates[i].R, candidates[i].C] = true;
                picked.Add(candidates[i]);
            }
            return picked;
        }

        /// <summary>生成指定位置仙雾云团遮蔽（固定落于坐标格，可拖珠穿行，L字或十字消可提前驱散）。</summary>
        public List<BoardCell> ApplyCloudPatch(int topR, int leftC, int height = 2, int width = 2, int turns = 2)
        {
            int h = Math.Max(1, Math.Min(height, Rows));
            int w = Math.Max(1, Math.Min(width, Cols));
            int r0 = Math.Max(0, Math.Min(Rows - h, topR));
            int c0 = Math.Max(0, Math.Min(Cols - w, leftC));
            var cells = new List<BoardCell>(h * w);
            for (int r = r0; r < r0 + h; r++)
            {
                for (int c = c0; c < c0 + w; c++)
                {
                    _cloud[r, c] = true;
                    cells.Add(new BoardCell(r, c));
                }
            }
            CloudTurnsLeft = Math.Max(CloudTurnsLeft, Math.Max(1, turns));
            return cells;
        }

        public List<BoardCell> ApplyRandomCloud2x2(int turns = 2)
        {
            int maxR = Math.Max(0, Rows - 2);
            int maxC = Math.Max(0, Cols - 2);
            int r0 = maxR > 0 ? Math.Min(maxR, (int)Math.Floor(_rng() * (maxR + 1))) : 0;
            int c0 = maxC > 0 ? Math.Min(maxC, (int)Math.Floor(_rng() * (maxC + 1))) : 0;
            return ApplyCloudPatch(r0, c0, 2, 2, turns);
        }

        public List<BoardCell> ClearCloud()
        {
            var cleared = new List<BoardCell>();
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (_cloud[r, c])
                    {
                        _cloud[r, c] = false;
                        cleared.Add(new BoardCell(r, c));
                    }
                }
            }
            CloudTurnsLeft = 0;
            return cleared;
        }

        /// <summary>回合结束推进仙雾剩余回合，归零时自动消散并返回 true。</summary>
        public bool TickCloudTurn()
        {
            if (CloudTurnsLeft <= 0) return false;
            CloudTurnsLeft--;
            if (CloudTurnsLeft <= 0)
            {
                ClearCloud();
                return true;
            }
            return false;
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
                        _thorn[writeRow, c] = _thorn[r, c];
                        _grid[r, c] = null;
                        _locked[r, c] = false;
                        _enhanced[r, c] = false;
                        _shrouded[r, c] = false;
                        _thorn[r, c] = false;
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
                    _thorn[r, c] = false;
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

        /// <summary>
        /// PAD 级全盘洗珠阵（二色花火 / 三色阵 / 四色阵 / 六色均衡阵）：
        /// 保证每种目标色至少分配 3 颗（盘面可用格充足时），杜绝单色断珠事故；支持前置解锁/破暗。
        /// </summary>
        public List<BoardCell> BoardWash(IReadOnlyList<string> colors, bool unlockFirst = false, bool unshroudFirst = false)
        {
            if (unlockFirst) UnsealAll();
            if (unshroudFirst) UnshroudAll();

            var palette = new List<string>();
            if (colors != null)
            {
                for (int i = 0; i < colors.Count; i++)
                {
                    string c = colors[i];
                    if (!string.IsNullOrEmpty(c) && !palette.Contains(c)) palette.Add(c);
                }
            }
            var touched = new List<BoardCell>();
            if (palette.Count == 0) return touched;

            var unlocked = new List<BoardCell>(Rows * Cols);
            for (int r = 0; r < Rows; r++)
            {
                for (int c = 0; c < Cols; c++)
                {
                    if (!_locked[r, c]) unlocked.Add(new BoardCell(r, c));
                }
            }
            if (unlocked.Count == 0) return touched;

            // Fisher-Yates 洗牌可用格位
            for (int i = 0; i < unlocked.Count; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (unlocked.Count - i));
                if (j >= unlocked.Count) j = unlocked.Count - 1;
                var tmp = unlocked[i];
                unlocked[i] = unlocked[j];
                unlocked[j] = tmp;
            }

            int pCount = palette.Count;
            int minQuota = unlocked.Count >= pCount * 3 ? 3 : Math.Max(1, unlocked.Count / pCount);
            int startOff = (int)Math.Floor(_rng() * pCount);
            if (startOff < 0 || startOff >= pCount) startOff = 0;

            int cursor = 0;
            for (int pi = 0; pi < pCount; pi++)
            {
                string color = palette[pi];
                for (int k = 0; k < minQuota && cursor < unlocked.Count; k++, cursor++)
                {
                    var cell = unlocked[cursor];
                    _grid[cell.R, cell.C] = color;
                    touched.Add(cell);
                }
            }
            for (; cursor < unlocked.Count; cursor++)
            {
                var cell = unlocked[cursor];
                string color = palette[(cursor + startOff) % pCount];
                _grid[cell.R, cell.C] = color;
                touched.Add(cell);
            }
            return touched;
        }

        /// <summary>生成最底一整排目标色珠（6/7 颗横排花火），并可在上方安全区额外生成不互踩的心珠。</summary>
        public List<BoardCell> ConvertBottomRow(string to, int extraHeartCount = 0, bool unlockFirst = false)
        {
            if (unlockFirst) UnsealAll();
            var touched = new List<BoardCell>();
            if (string.IsNullOrEmpty(to)) return touched;

            int bottomR = Rows - 1;
            for (int c = 0; c < Cols; c++)
            {
                if (_locked[bottomR, c]) continue;
                _grid[bottomR, c] = to;
                touched.Add(new BoardCell(bottomR, c));
            }

            if (extraHeartCount > 0 && Rows >= 2)
            {
                var primary = new List<BoardCell>();
                var fallback = new List<BoardCell>();
                for (int r = 0; r < bottomR; r++)
                {
                    for (int c = 0; c < Cols; c++)
                    {
                        if (_locked[r, c]) continue;
                        string orb = _grid[r, c];
                        if (string.IsNullOrEmpty(orb) || orb == "heart") continue;
                        if (orb != to) primary.Add(new BoardCell(r, c));
                        else fallback.Add(new BoardCell(r, c));
                    }
                }
                PickAndConvert(primary, "heart", extraHeartCount, touched, out int placed);
                if (placed < extraHeartCount)
                {
                    PickAndConvert(fallback, "heart", extraHeartCount - placed, touched, out _);
                }
            }
            return touched;
        }

        /// <summary>定向生成标准 3×3 九宫格（9 颗同色贯通方块），直接满足 VDP 伤害无效贯通条件。</summary>
        public List<BoardCell> ConvertVdp3x3(string to, bool unlockFirst = false)
        {
            if (unlockFirst) UnsealAll();
            var touched = new List<BoardCell>();
            if (string.IsNullOrEmpty(to) || Rows < 3 || Cols < 3) return touched;

            int bestR = 1;
            int bestC = Math.Max(0, (Cols - 3) / 2);
            int bestScore = int.MinValue;
            int midR = Math.Max(0, (Rows - 3) / 2);
            int midC = Math.Max(0, (Cols - 3) / 2);

            for (int r0 = 0; r0 <= Rows - 3; r0++)
            {
                for (int c0 = 0; c0 <= Cols - 3; c0++)
                {
                    int unlockedCnt = 0;
                    int diffCnt = 0;
                    for (int dr = 0; dr < 3; dr++)
                    {
                        for (int dc = 0; dc < 3; dc++)
                        {
                            if (_locked[r0 + dr, c0 + dc]) continue;
                            unlockedCnt++;
                            if (_grid[r0 + dr, c0 + dc] != to) diffCnt++;
                        }
                    }
                    int centerDist = Math.Abs(r0 - midR) + Math.Abs(c0 - midC);
                    int score = unlockedCnt * 100 + diffCnt * 4 - centerDist * 3;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestR = r0;
                        bestC = c0;
                    }
                }
            }

            for (int dr = 0; dr < 3; dr++)
            {
                for (int dc = 0; dc < 3; dc++)
                {
                    int r = bestR + dr;
                    int c = bestC + dc;
                    if (_locked[r, c]) continue;
                    _grid[r, c] = to;
                    touched.Add(new BoardCell(r, c));
                }
            }
            return touched;
        }

        /// <summary>
        /// 定向生成精准 5 颗「+」十字珠（并自动隔开外围紧邻同色珠防止黏连变形，确保 100% 触发 Cross5 心十字/十字破暗），
        /// 可同步在安全区生成不互踩的指定属性攻击珠。
        /// </summary>
        public List<BoardCell> ConvertShapeCross5(string to, string fillerOrb = null, int extraCount = 0, string extraOrb = null, bool unlockFirst = false)
        {
            if (unlockFirst) UnsealAll();
            var touched = new List<BoardCell>();
            if (string.IsNullOrEmpty(to) || Rows < 3 || Cols < 3) return touched;

            string safeFiller = !string.IsNullOrEmpty(fillerOrb) && fillerOrb != to
                ? fillerOrb
                : (to == "earth" ? "water" : "earth");

            int bestCr = Rows / 2;
            int bestCc = Cols / 2;
            int bestUnlocked = -1;
            for (int cr = 1; cr <= Rows - 2; cr++)
            {
                for (int cc = 1; cc <= Cols - 2; cc++)
                {
                    int u = 0;
                    if (!_locked[cr, cc]) u++;
                    if (!_locked[cr - 1, cc]) u++;
                    if (!_locked[cr + 1, cc]) u++;
                    if (!_locked[cr, cc - 1]) u++;
                    if (!_locked[cr, cc + 1]) u++;
                    int centerDist = Math.Abs(cr - Rows / 2) + Math.Abs(cc - Cols / 2);
                    int score = u * 100 - centerDist * 4;
                    if (score > bestUnlocked)
                    {
                        bestUnlocked = score;
                        bestCr = cr;
                        bestCc = cc;
                    }
                }
            }

            var crossSet = new HashSet<int>();
            int[,] offsets = { { 0, 0 }, { -1, 0 }, { 1, 0 }, { 0, -1 }, { 0, 1 } };
            for (int i = 0; i < 5; i++)
            {
                int r = bestCr + offsets[i, 0];
                int c = bestCc + offsets[i, 1];
                crossSet.Add((r << 8) ^ c);
                if (!_locked[r, c])
                {
                    _grid[r, c] = to;
                    touched.Add(new BoardCell(r, c));
                }
            }

            // 隔离十字尖端与四斜角的外围同色珠，防止 BFS 合并成 6+ 珠失去纯正 Cross5 判定
            int[,] guardOffsets = {
                { -2, 0 }, { 2, 0 }, { 0, -2 }, { 0, 2 },
                { -1, -1 }, { -1, 1 }, { 1, -1 }, { 1, 1 },
            };
            var guardSet = new HashSet<int>();
            for (int i = 0; i < 8; i++)
            {
                int gr = bestCr + guardOffsets[i, 0];
                int gc = bestCc + guardOffsets[i, 1];
                if (!InBounds(gr, gc)) continue;
                guardSet.Add((gr << 8) ^ gc);
                if (!_locked[gr, gc] && _grid[gr, gc] == to)
                {
                    _grid[gr, gc] = safeFiller;
                    touched.Add(new BoardCell(gr, gc));
                }
            }

            if (extraCount > 0 && !string.IsNullOrEmpty(extraOrb) && extraOrb != to)
            {
                var candidates = new List<BoardCell>();
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Cols; c++)
                    {
                        if (_locked[r, c]) continue;
                        int key = (r << 8) ^ c;
                        if (crossSet.Contains(key)) continue;
                        if (_grid[r, c] == extraOrb || _grid[r, c] == to) continue;
                        candidates.Add(new BoardCell(r, c));
                    }
                }
                PickAndConvert(candidates, extraOrb, extraCount, touched, out _);
            }
            return touched;
        }

        /// <summary>原子化双色生成（例如 5 火 + 3 心），严格保证两批转珠零互踩。</summary>
        public List<BoardCell> ConvertDual(string to, int count, int heartCount, bool unlockFirst = false)
        {
            if (unlockFirst) UnsealAll();
            var touched = new List<BoardCell>();
            var reserved = new HashSet<int>();

            if (!string.IsNullOrEmpty(to) && count > 0)
            {
                var cands = new List<BoardCell>();
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Cols; c++)
                    {
                        if (_locked[r, c]) continue;
                        string orb = _grid[r, c];
                        if (string.IsNullOrEmpty(orb) || orb == to) continue;
                        if (heartCount > 0 && orb == "heart") continue; // 优先不覆盖既有心珠
                        cands.Add(new BoardCell(r, c));
                    }
                }
                PickAndConvert(cands, to, count, touched, out int placed, reserved);
                if (placed < count)
                {
                    var fb = new List<BoardCell>();
                    for (int r = 0; r < Rows; r++)
                        for (int c = 0; c < Cols; c++)
                            if (!_locked[r, c] && !reserved.Contains((r << 8) ^ c) && _grid[r, c] != to)
                                fb.Add(new BoardCell(r, c));
                    PickAndConvert(fb, to, count - placed, touched, out _, reserved);
                }
            }

            if (heartCount > 0 && to != "heart")
            {
                var hCands = new List<BoardCell>();
                for (int r = 0; r < Rows; r++)
                {
                    for (int c = 0; c < Cols; c++)
                    {
                        if (_locked[r, c] || reserved.Contains((r << 8) ^ c)) continue;
                        string orb = _grid[r, c];
                        if (string.IsNullOrEmpty(orb) || orb == "heart" || orb == to) continue;
                        hCands.Add(new BoardCell(r, c));
                    }
                }
                PickAndConvert(hCands, "heart", heartCount, touched, out int hPlaced, reserved);
                if (hPlaced < heartCount)
                {
                    var fb = new List<BoardCell>();
                    for (int r = 0; r < Rows; r++)
                        for (int c = 0; c < Cols; c++)
                            if (!_locked[r, c] && !reserved.Contains((r << 8) ^ c) && _grid[r, c] != "heart")
                                fb.Add(new BoardCell(r, c));
                    PickAndConvert(fb, "heart", heartCount - hPlaced, touched, out _, reserved);
                }
            }
            return touched;
        }

        private void PickAndConvert(List<BoardCell> candidates, string to, int count, List<BoardCell> touched, out int placed, HashSet<int> reserved = null)
        {
            placed = Math.Min(count, candidates.Count);
            for (int i = 0; i < placed; i++)
            {
                int j = i + (int)Math.Floor(_rng() * (candidates.Count - i));
                if (j >= candidates.Count) j = candidates.Count - 1;
                var tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
                var cell = candidates[i];
                _grid[cell.R, cell.C] = to;
                touched.Add(cell);
                reserved?.Add((cell.R << 8) ^ cell.C);
            }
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

    /// <summary>
    /// 棋盘消除/补珠/转珠视觉协程代次守卫（纯 C# 确定性状态机，零 GC）：
    /// 解决高连击快速节拍或低帧抖动时，上一波未收尾的 PlayClearGroupRoutine 在 PlayFallRoutine.SyncAllSprites()
    /// 之后才执行 img.enabled = false 从而把新落下的灵珠误隐藏成「黑洞空缺」的竞态 Bug；
    /// 同时屏蔽同波次中途 RefreshOrbStates() 把已消除格错误复原的闪烁。
    /// </summary>
    public sealed class BoardVisualGenGuard
    {
        private bool[,] _clearingMask;
        private int _rows;
        private int _cols;
        private int _activeClearCount;

        public int Generation { get; private set; }
        public int ActiveClearCount => _activeClearCount;
        public bool HasActiveClearAnimations => _activeClearCount > 0;

        public void Reset(int rows, int cols)
        {
            _rows = Math.Max(1, rows);
            _cols = Math.Max(1, cols);
            if (_clearingMask == null || _clearingMask.GetLength(0) != _rows || _clearingMask.GetLength(1) != _cols)
            {
                _clearingMask = new bool[_rows, _cols];
            }
            AdvanceGeneration();
        }

        /// <summary>推进视觉代次：立刻失效所有旧代次未收尾的消除/转珠协程，并清空消除遮罩。</summary>
        public int AdvanceGeneration()
        {
            Generation++;
            _activeClearCount = 0;
            if (_clearingMask != null)
            {
                Array.Clear(_clearingMask, 0, _clearingMask.Length);
            }
            return Generation;
        }

        public int BeginClear(IReadOnlyList<BoardCell> cells)
        {
            int gen = Generation;
            _activeClearCount++;
            if (_clearingMask != null && cells != null)
            {
                for (int i = 0; i < cells.Count; i++)
                {
                    var cell = cells[i];
                    if (cell.R >= 0 && cell.R < _rows && cell.C >= 0 && cell.C < _cols)
                    {
                        _clearingMask[cell.R, cell.C] = true;
                    }
                }
            }
            return gen;
        }

        public void EndClear(int gen)
        {
            if (gen == Generation && _activeClearCount > 0)
            {
                _activeClearCount--;
            }
        }

        public bool IsCurrent(int gen) => gen == Generation;

        public bool IsCellClearing(int r, int c)
        {
            if (_clearingMask == null || r < 0 || r >= _rows || c < 0 || c >= _cols) return false;
            return _clearingMask[r, c];
        }
    }
}
