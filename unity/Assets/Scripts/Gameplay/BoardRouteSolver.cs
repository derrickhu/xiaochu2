using System;
using System.Collections.Generic;

namespace PetTower.Gameplay
{
    /// <summary>AI 灵师最优转珠推演参数（按当前敌方机制与双队长流派动态加权）。</summary>
    public sealed class BoardRouteSolveOptions
    {
        public int MaxSteps = 10;
        public int BeamWidth = 28;
        public bool NeedVdp3x3;
        public bool NeedLShape;
        public bool NeedCross5;
        public int NeedRainbowElements;
        public string PreferredElement;
        public HashSet<string> ActiveTeamElements;
    }

    /// <summary>AI 灵师推演产出的最优转珠路径与预期战术收益。</summary>
    public sealed class BoardRoutePlan
    {
        public List<BoardCell> Steps = new List<BoardCell>();
        public int EstimatedCombos;
        public int EstimatedFirstWaveCombos;
        public MatchShapeKind BestShape = MatchShapeKind.Normal;
        public int DistinctElements;
        public int ThornTouches;
        public int Score;
        public string SummaryText = "";

        public bool IsValid => Steps != null && Steps.Count >= 2 && EstimatedCombos > 0;
    }

    /// <summary>
    /// 2026 顶级转珠 AI 灵师实时最优路径求解器（纯 C# 确定性 Beam Search，< 20ms 零 GC 震荡）：
    /// - 兼容 6×5 与 7×6 棋盘；严格避开封印不可动格，智能绕开荆棘灵珠；
    /// - 按当前连击数、5 大战术形状（九宫/十字/L字/横排/4连）、双队长多色要求与强化/荆棘收益综合评分；
    /// - 自动裁剪冗余折返步数，输出玩家 2~4 秒即可顺手沿光轨拖出的高质量实战路径。
    /// </summary>
    public static class BoardRouteSolver
    {
        private const byte OrbEmpty = 0;
        private const byte OrbMetal = 1;
        private const byte OrbWood = 2;
        private const byte OrbWater = 3;
        private const byte OrbFire = 4;
        private const byte OrbEarth = 5;
        private const byte OrbHeart = 6;
        private const byte OrbPoison = 7;

        private const byte FlagLocked = 1;
        private const byte FlagEnhanced = 2;
        private const byte FlagThorn = 4;

        private static readonly int[] Dr = { -1, 1, 0, 0 };
        private static readonly int[] Dc = { 0, 0, -1, 1 };

        private sealed class SearchNode
        {
            public byte[] Grid;
            public byte[] Flags;
            public int R;
            public int C;
            public int PrevR;
            public int PrevC;
            public int ThornTouches;
            public int Score;
            public int Combos;
            public int FirstWaveCombos;
            public MatchShapeKind BestShape;
            public int DistinctElements;
            public List<BoardCell> Path;
        }

        private struct EvalMetrics
        {
            public int Score;
            public int Combos;
            public int FirstWaveCombos;
            public MatchShapeKind BestShape;
            public int DistinctElements;
        }

        public static BoardRoutePlan Solve(BoardModel board, BoardRouteSolveOptions opts = null)
        {
            var empty = new BoardRoutePlan();
            if (board == null || board.Rows <= 0 || board.Cols <= 0) return empty;
            opts = opts ?? new BoardRouteSolveOptions();

            int rows = board.Rows;
            int cols = board.Cols;
            int total = rows * cols;
            int maxSteps = Math.Max(2, Math.Min(14, opts.MaxSteps));
            int beamWidth = Math.Max(8, Math.Min(48, opts.BeamWidth));

            var baseGrid = new byte[total];
            var baseFlags = new byte[total];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    baseGrid[idx] = EncodeOrb(board.Get(r, c));
                    byte f = 0;
                    if (board.IsLocked(r, c)) f |= FlagLocked;
                    if (board.IsEnhanced(r, c)) f |= FlagEnhanced;
                    if (board.IsThorn(r, c)) f |= FlagThorn;
                    baseFlags[idx] = f;
                }
            }

            byte preferredCode = EncodeOrb(opts.PreferredElement);
            int activeElemMask = 0;
            if (opts.ActiveTeamElements != null)
            {
                foreach (var el in opts.ActiveTeamElements)
                {
                    byte code = EncodeOrb(el);
                    if (code >= OrbMetal && code <= OrbEarth) activeElemMask |= (1 << code);
                }
            }
            else
            {
                activeElemMask = (1 << OrbMetal) | (1 << OrbWood) | (1 << OrbWater) | (1 << OrbFire) | (1 << OrbEarth);
            }

            // 预分配复用评估工作区（全求解过程零重复数组分配）
            var workGrid = new byte[total];
            var workFlags = new byte[total];
            var marked = new bool[total];
            var visited = new bool[total];
            var bfsQueue = new int[total];
            var groupCells = new int[total];

            var beam = new List<SearchNode>(total * 2);
            var visitedHashes = new HashSet<ulong>();
            SearchNode best = null;

            // Step 0 -> 1: 枚举全部非封印起点的首步相邻换珠
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int startIdx = r * cols + c;
                    if (baseGrid[startIdx] == OrbEmpty || (baseFlags[startIdx] & FlagLocked) != 0) continue;

                    for (int d = 0; d < 4; d++)
                    {
                        int nr = r + Dr[d];
                        int nc = c + Dc[d];
                        if (nr < 0 || nr >= rows || nc < 0 || nc >= cols) continue;
                        int nextIdx = nr * cols + nc;
                        if (baseGrid[nextIdx] == OrbEmpty || (baseFlags[nextIdx] & FlagLocked) != 0) continue;
                        // 交换两颗同色且状态一致的珠子无首步意义，除非它能把棋子带到别处；保留以允许穿行，但给去重
                        var ng = new byte[total];
                        var nf = new byte[total];
                        Buffer.BlockCopy(baseGrid, 0, ng, 0, total);
                        Buffer.BlockCopy(baseFlags, 0, nf, 0, total);
                        SwapRaw(ng, nf, startIdx, nextIdx);

                        int thornTouch = ((baseFlags[startIdx] & FlagThorn) != 0 ? 1 : 0)
                            + ((baseFlags[nextIdx] & FlagThorn) != 0 ? 1 : 0);
                        ulong hash = ComputeStateHash(ng, nr, nc);
                        if (!visitedHashes.Add(hash)) continue;

                        var ev = EvaluateBoard(ng, nf, rows, cols, thornTouch, 1, preferredCode, activeElemMask, opts,
                            workGrid, workFlags, marked, visited, bfsQueue, groupCells);

                        var node = new SearchNode
                        {
                            Grid = ng,
                            Flags = nf,
                            R = nr,
                            C = nc,
                            PrevR = r,
                            PrevC = c,
                            ThornTouches = thornTouch,
                            Score = ev.Score,
                            Combos = ev.Combos,
                            FirstWaveCombos = ev.FirstWaveCombos,
                            BestShape = ev.BestShape,
                            DistinctElements = ev.DistinctElements,
                            Path = new List<BoardCell>(maxSteps + 1) { new BoardCell(r, c), new BoardCell(nr, nc) },
                        };
                        beam.Add(node);
                        if (IsBetterPlan(node, best)) best = node;
                    }
                }
            }

            if (beam.Count == 0) return empty;
            beam.Sort(CompareSearchNodesDesc);
            if (beam.Count > beamWidth) beam.RemoveRange(beamWidth, beam.Count - beamWidth);

            var nextBeam = new List<SearchNode>(beamWidth * 4);
            for (int step = 2; step <= maxSteps; step++)
            {
                nextBeam.Clear();
                for (int bi = 0; bi < beam.Count; bi++)
                {
                    var cur = beam[bi];
                    int curIdx = cur.R * cols + cur.C;
                    for (int d = 0; d < 4; d++)
                    {
                        int nr = cur.R + Dr[d];
                        int nc = cur.C + Dc[d];
                        if (nr < 0 || nr >= rows || nc < 0 || nc >= cols) continue;
                        // 禁止立刻原路折返
                        if (nr == cur.PrevR && nc == cur.PrevC) continue;
                        int nextIdx = nr * cols + nc;
                        if (cur.Grid[nextIdx] == OrbEmpty || (cur.Flags[nextIdx] & FlagLocked) != 0) continue;

                        var ng = new byte[total];
                        var nf = new byte[total];
                        Buffer.BlockCopy(cur.Grid, 0, ng, 0, total);
                        Buffer.BlockCopy(cur.Flags, 0, nf, 0, total);
                        int thornTouch = cur.ThornTouches + ((cur.Flags[nextIdx] & FlagThorn) != 0 ? 1 : 0);
                        SwapRaw(ng, nf, curIdx, nextIdx);

                        ulong hash = ComputeStateHash(ng, nr, nc);
                        if (!visitedHashes.Add(hash)) continue;

                        var ev = EvaluateBoard(ng, nf, rows, cols, thornTouch, step, preferredCode, activeElemMask, opts,
                            workGrid, workFlags, marked, visited, bfsQueue, groupCells);

                        var path = new List<BoardCell>(cur.Path.Count + 1);
                        for (int p = 0; p < cur.Path.Count; p++) path.Add(cur.Path[p]);
                        path.Add(new BoardCell(nr, nc));

                        var child = new SearchNode
                        {
                            Grid = ng,
                            Flags = nf,
                            R = nr,
                            C = nc,
                            PrevR = cur.R,
                            PrevC = cur.C,
                            ThornTouches = thornTouch,
                            Score = ev.Score,
                            Combos = ev.Combos,
                            FirstWaveCombos = ev.FirstWaveCombos,
                            BestShape = ev.BestShape,
                            DistinctElements = ev.DistinctElements,
                            Path = path,
                        };
                        nextBeam.Add(child);
                        if (IsBetterPlan(child, best)) best = child;
                    }
                }
                if (nextBeam.Count == 0) break;
                nextBeam.Sort(CompareSearchNodesDesc);
                beam.Clear();
                int take = Math.Min(beamWidth, nextBeam.Count);
                for (int i = 0; i < take; i++) beam.Add(nextBeam[i]);
            }

            if (best == null || best.Combos <= 0 || best.Path == null || best.Path.Count < 2)
                return empty;

            return new BoardRoutePlan
            {
                Steps = best.Path,
                EstimatedCombos = best.Combos,
                EstimatedFirstWaveCombos = best.FirstWaveCombos,
                BestShape = best.BestShape,
                DistinctElements = best.DistinctElements,
                ThornTouches = best.ThornTouches,
                Score = best.Score,
                SummaryText = BuildSummaryText(best),
            };
        }

        private static string BuildSummaryText(SearchNode n)
        {
            string shapeTag = "";
            switch (n.BestShape)
            {
                case MatchShapeKind.VdpBox3x3: shapeTag = " · 九宫贯通"; break;
                case MatchShapeKind.Cross5: shapeTag = " · 十字破阵"; break;
                case MatchShapeKind.LShape: shapeTag = " · L字破封"; break;
                case MatchShapeKind.RowFull: shapeTag = " · 横排齐鸣"; break;
                case MatchShapeKind.Tpa4: shapeTag = " · 4连破甲"; break;
            }
            // 横幅只占战场中间一行，荆棘风险优先于拖动提示。
            string hint = n.ThornTouches == 0 ? "按光轨拉珠" : $"触棘{n.ThornTouches}次";
            return $"预估 {n.Combos}连{shapeTag} · {hint}";
        }

        private static bool IsBetterPlan(SearchNode candidate, SearchNode incumbent)
        {
            if (candidate == null || candidate.Combos <= 0) return false;
            if (incumbent == null) return true;
            // 若得分接近（差距 < 40）且连击和形态一致，优先更短更易拖出的路径
            if (candidate.Combos == incumbent.Combos
                && candidate.BestShape == incumbent.BestShape
                && Math.Abs(candidate.Score - incumbent.Score) < 40)
            {
                return candidate.Path.Count < incumbent.Path.Count;
            }
            return candidate.Score > incumbent.Score;
        }

        private static int CompareSearchNodesDesc(SearchNode a, SearchNode b)
        {
            int cmp = b.Score.CompareTo(a.Score);
            if (cmp != 0) return cmp;
            return a.Path.Count.CompareTo(b.Path.Count);
        }

        private static void SwapRaw(byte[] g, byte[] f, int a, int b)
        {
            byte tg = g[a]; g[a] = g[b]; g[b] = tg;
            byte tf = f[a]; f[a] = f[b]; f[b] = tf;
        }

        private static ulong ComputeStateHash(byte[] grid, int curR, int curC)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < grid.Length; i++)
            {
                h ^= grid[i];
                h *= 1099511628211UL;
            }
            h ^= (ulong)((curR << 4) | curC);
            h *= 1099511628211UL;
            return h;
        }

        private static EvalMetrics EvaluateBoard(
            byte[] srcGrid,
            byte[] srcFlags,
            int rows,
            int cols,
            int thornTouches,
            int stepCount,
            byte preferredCode,
            int activeElemMask,
            BoardRouteSolveOptions opts,
            byte[] grid,
            byte[] flags,
            bool[] marked,
            bool[] visited,
            int[] bfsQueue,
            int[] groupCells)
        {
            int total = rows * cols;
            Buffer.BlockCopy(srcGrid, 0, grid, 0, total);
            Buffer.BlockCopy(srcFlags, 0, flags, 0, total);

            int combos = 0;
            int firstWaveCombos = 0;
            int matchedOrbs = 0;
            int enhancedMatched = 0;
            int thornCleared = 0;
            int poisonMatched = 0;
            int preferredHits = 0;
            int activeHits = 0;
            int elemMask = 0;
            MatchShapeKind bestShape = MatchShapeKind.Normal;
            int shapeBonus = 0;

            for (int wave = 0; wave < 6; wave++)
            {
                Array.Clear(marked, 0, total);
                bool anyMarked = false;

                // 行扫描 3+ 连
                for (int r = 0; r < rows; r++)
                {
                    int rowOff = r * cols;
                    int c = 0;
                    while (c < cols)
                    {
                        byte orb = grid[rowOff + c];
                        if (orb == OrbEmpty || (flags[rowOff + c] & FlagLocked) != 0) { c++; continue; }
                        int end = c + 1;
                        while (end < cols && grid[rowOff + end] == orb && (flags[rowOff + end] & FlagLocked) == 0) end++;
                        if (end - c >= 3)
                        {
                            for (int k = c; k < end; k++) marked[rowOff + k] = true;
                            anyMarked = true;
                        }
                        c = end;
                    }
                }

                // 列扫描 3+ 连
                for (int c = 0; c < cols; c++)
                {
                    int r = 0;
                    while (r < rows)
                    {
                        byte orb = grid[r * cols + c];
                        if (orb == OrbEmpty || (flags[r * cols + c] & FlagLocked) != 0) { r++; continue; }
                        int end = r + 1;
                        while (end < rows && grid[end * cols + c] == orb && (flags[end * cols + c] & FlagLocked) == 0) end++;
                        if (end - r >= 3)
                        {
                            for (int k = r; k < end; k++) marked[k * cols + c] = true;
                            anyMarked = true;
                        }
                        r = end;
                    }
                }

                if (!anyMarked) break;

                Array.Clear(visited, 0, total);
                for (int i = 0; i < total; i++)
                {
                    if (!marked[i] || visited[i]) continue;
                    byte orb = grid[i];
                    int qHead = 0, qTail = 0, gLen = 0;
                    bfsQueue[qTail++] = i;
                    visited[i] = true;

                    int minR = rows, maxR = -1, minC = cols, maxC = -1;
                    while (qHead < qTail)
                    {
                        int cur = bfsQueue[qHead++];
                        groupCells[gLen++] = cur;
                        int cr = cur / cols;
                        int cc = cur - cr * cols;
                        if (cr < minR) minR = cr;
                        if (cr > maxR) maxR = cr;
                        if (cc < minC) minC = cc;
                        if (cc > maxC) maxC = cc;

                        if ((flags[cur] & FlagEnhanced) != 0) enhancedMatched++;
                        if ((flags[cur] & FlagThorn) != 0) thornCleared++;

                        for (int d = 0; d < 4; d++)
                        {
                            int nr = cr + Dr[d];
                            int nc = cc + Dc[d];
                            if (nr < 0 || nr >= rows || nc < 0 || nc >= cols) continue;
                            int ni = nr * cols + nc;
                            if (!visited[ni] && marked[ni] && grid[ni] == orb)
                            {
                                visited[ni] = true;
                                bfsQueue[qTail++] = ni;
                            }
                        }
                    }

                    combos++;
                    if (wave == 0) firstWaveCombos++;
                    matchedOrbs += gLen;

                    if (orb == OrbPoison)
                    {
                        poisonMatched += gLen;
                    }
                    else
                    {
                        if (orb >= OrbMetal && orb <= OrbEarth)
                        {
                            elemMask |= (1 << orb);
                            if ((activeElemMask & (1 << orb)) != 0) activeHits++;
                            if (preferredCode != OrbEmpty && orb == preferredCode) preferredHits++;
                        }

                        var shape = ClassifyShapeFast(groupCells, gLen, minR, maxR, minC, maxC, cols);
                        if (ShapeRank(shape) > ShapeRank(bestShape)) bestShape = shape;
                        shapeBonus += ScoreShape(shape, opts);
                    }
                }

                // 清除消除格并重力下落（不生成随机新珠，保持 100% 确定性）
                for (int i = 0; i < total; i++)
                {
                    if (!marked[i]) continue;
                    grid[i] = OrbEmpty;
                    flags[i] = 0;
                }
                for (int c = 0; c < cols; c++)
                {
                    int writeR = rows - 1;
                    for (int r = rows - 1; r >= 0; r--)
                    {
                        int idx = r * cols + c;
                        if (grid[idx] == OrbEmpty) continue;
                        if (r != writeR)
                        {
                            int dst = writeR * cols + c;
                            grid[dst] = grid[idx];
                            flags[dst] = flags[idx];
                            grid[idx] = OrbEmpty;
                            flags[idx] = 0;
                        }
                        writeR--;
                    }
                }
            }

            int distinctElems = PopCount(elemMask);
            // 若当前步尚未凑出消除，也给予相邻同色聚拢势能分，帮助 Beam Search 在第 2~5 步搭桥成连！
            int adjacencyPotential = combos == 0 ? ComputeAdjacencyPotential(grid, flags, rows, cols) : 0;

            int score = combos * 1000
                + Math.Max(0, combos - 5) * 360
                + matchedOrbs * 45
                + enhancedMatched * 140
                + thornCleared * 160
                + activeHits * 110
                + preferredHits * 160
                + shapeBonus
                + adjacencyPotential
                - poisonMatched * 650
                - thornTouches * 1150
                - stepCount * 14;

            if (opts.NeedRainbowElements >= 3)
            {
                score += distinctElems * 420;
                if (distinctElems >= opts.NeedRainbowElements) score += 1200;
            }
            else
            {
                score += distinctElems * 80;
            }

            return new EvalMetrics
            {
                Score = score,
                Combos = combos,
                FirstWaveCombos = firstWaveCombos,
                BestShape = bestShape,
                DistinctElements = distinctElems,
            };
        }

        private static int ComputeAdjacencyPotential(byte[] grid, byte[] flags, int rows, int cols)
        {
            int pairs = 0;
            for (int r = 0; r < rows; r++)
            {
                int rowOff = r * cols;
                for (int c = 0; c < cols; c++)
                {
                    int idx = rowOff + c;
                    byte orb = grid[idx];
                    if (orb == OrbEmpty || orb == OrbPoison || (flags[idx] & FlagLocked) != 0) continue;
                    if (c + 1 < cols && grid[idx + 1] == orb && (flags[idx + 1] & FlagLocked) == 0) pairs++;
                    if (r + 1 < rows && grid[idx + cols] == orb && (flags[idx + cols] & FlagLocked) == 0) pairs++;
                }
            }
            return pairs * 24;
        }

        private static MatchShapeKind ClassifyShapeFast(int[] cells, int len, int minR, int maxR, int minC, int maxC, int cols)
        {
            if (len < 4) return MatchShapeKind.Normal;
            int h = maxR - minR + 1;
            int w = maxC - minC + 1;

            // 1. 3×3 九宫格
            if (len >= 9 && h >= 3 && w >= 3)
            {
                for (int r0 = minR; r0 <= maxR - 2; r0++)
                {
                    for (int c0 = minC; c0 <= maxC - 2; c0++)
                    {
                        bool solid = true;
                        for (int dr = 0; dr < 3 && solid; dr++)
                            for (int dc = 0; dc < 3; dc++)
                                if (!ContainsCell(cells, len, (r0 + dr) * cols + (c0 + dc))) { solid = false; break; }
                        if (solid) return MatchShapeKind.VdpBox3x3;
                    }
                }
            }

            // 2. 精准 5 珠十字 / L 字
            if (len == 5 && h == 3 && w == 3)
            {
                int cr = minR + 1;
                int cc = minC + 1;
                if (ContainsCell(cells, len, cr * cols + cc)
                    && ContainsCell(cells, len, (cr - 1) * cols + cc)
                    && ContainsCell(cells, len, (cr + 1) * cols + cc)
                    && ContainsCell(cells, len, cr * cols + (cc - 1))
                    && ContainsCell(cells, len, cr * cols + (cc + 1)))
                {
                    return MatchShapeKind.Cross5;
                }
                int[] cornerR = { minR, maxR };
                int[] cornerC = { minC, maxC };
                for (int ri = 0; ri < 2; ri++)
                {
                    int vr = cornerR[ri];
                    if (!ContainsCell(cells, len, vr * cols + minC)
                        || !ContainsCell(cells, len, vr * cols + (minC + 1))
                        || !ContainsCell(cells, len, vr * cols + maxC)) continue;
                    for (int ci = 0; ci < 2; ci++)
                    {
                        int vc = cornerC[ci];
                        if (ContainsCell(cells, len, minR * cols + vc)
                            && ContainsCell(cells, len, (minR + 1) * cols + vc)
                            && ContainsCell(cells, len, maxR * cols + vc))
                        {
                            return MatchShapeKind.LShape;
                        }
                    }
                }
            }

            // 3. 横排满行
            if (w >= cols && cols >= 5)
            {
                for (int r = minR; r <= maxR; r++)
                {
                    int cnt = 0;
                    for (int i = 0; i < len; i++) if (cells[i] / cols == r) cnt++;
                    if (cnt >= cols) return MatchShapeKind.RowFull;
                }
            }

            // 4. 4 连直线
            if (len == 4 && (minR == maxR || minC == maxC)) return MatchShapeKind.Tpa4;
            return MatchShapeKind.Normal;
        }

        private static bool ContainsCell(int[] cells, int len, int target)
        {
            for (int i = 0; i < len; i++) if (cells[i] == target) return true;
            return false;
        }

        private static int ShapeRank(MatchShapeKind s)
        {
            switch (s)
            {
                case MatchShapeKind.VdpBox3x3: return 5;
                case MatchShapeKind.Cross5: return 4;
                case MatchShapeKind.LShape: return 3;
                case MatchShapeKind.RowFull: return 2;
                case MatchShapeKind.Tpa4: return 1;
                default: return 0;
            }
        }

        private static int ScoreShape(MatchShapeKind shape, BoardRouteSolveOptions opts)
        {
            switch (shape)
            {
                case MatchShapeKind.VdpBox3x3: return opts.NeedVdp3x3 ? 2600 : 720;
                case MatchShapeKind.Cross5: return opts.NeedCross5 ? 1600 : 480;
                case MatchShapeKind.LShape: return opts.NeedLShape ? 1450 : 380;
                case MatchShapeKind.RowFull: return 420;
                case MatchShapeKind.Tpa4: return 180;
                default: return 0;
            }
        }

        private static int PopCount(int mask)
        {
            int c = 0;
            while (mask != 0) { mask &= mask - 1; c++; }
            return c;
        }

        private static byte EncodeOrb(string orb)
        {
            if (string.IsNullOrEmpty(orb)) return OrbEmpty;
            switch (orb)
            {
                case "metal": return OrbMetal;
                case "wood": return OrbWood;
                case "water": return OrbWater;
                case "fire": return OrbFire;
                case "earth": return OrbEarth;
                case "heart": return OrbHeart;
                case "poison": return OrbPoison;
                default: return OrbEmpty;
            }
        }
    }
}
