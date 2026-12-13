using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 「打着打着棋盘出现空洞/灵珠消失」P0 竞态 Bug 专项回归测试：
    /// 复现高连击快节拍（6+连 0.20s + 0.0528s &lt; 两段消除协程 0.267s+）或低帧抖动下，
    /// 慢半拍的 PlayClearGroupRoutine 在 PlayFallRoutine.SyncAllSprites() 之后误将新落珠设为 enabled=false 的竞态。
    /// </summary>
    public sealed class BoardClearRaceGuardTests
    {
        private static string ResolveUnityAssetsDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string c1 = Path.Combine(dir.FullName, "unity", "Assets");
                    if (Directory.Exists(c1)) return c1;
                    string c2 = Path.Combine(dir.FullName, "Assets");
                    if (Directory.Exists(c2)) return c2;
                }
            }
            Assert.IsTrue(false, "无法定位 unity/Assets 目录");
            return string.Empty;
        }

        [Test]
        public void BoardVisualGenGuard_StaleClearCoroutineFromArchGroup_CannotCorruptPostFallSprites()
        {
            var guard = new BoardVisualGenGuard();
            guard.Reset(5, 6);

            // 精确复现线上 6-1 截图中的 8 珠「П形」连通消除组：(2,1..4) + (3..4,1) + (3..4,4)
            var archGroup = new List<BoardCell>
            {
                new BoardCell(2, 1), new BoardCell(2, 2), new BoardCell(2, 3), new BoardCell(2, 4),
                new BoardCell(3, 1), new BoardCell(4, 1),
                new BoardCell(3, 4), new BoardCell(4, 4),
            };

            int staleGen = guard.BeginClear(archGroup);
            Assert.IsTrue(guard.HasActiveClearAnimations);
            Assert.AreEqual(1, guard.ActiveClearCount);
            Assert.IsTrue(guard.IsCurrent(staleGen));
            foreach (var c in archGroup)
            {
                Assert.IsTrue(guard.IsCellClearing(c.R, c.C), $"消除中的格 ({c.R},{c.C}) 应受保护不被中途复活");
            }
            Assert.IsFalse(guard.IsCellClearing(0, 0));

            // 模拟 PlayFallRoutine 开头调用 SyncAllSprites() 推进视觉代次
            int fallGen = guard.AdvanceGeneration();
            Assert.Greater(fallGen, staleGen);
            Assert.IsFalse(guard.HasActiveClearAnimations);
            Assert.AreEqual(0, guard.ActiveClearCount);
            Assert.IsFalse(guard.IsCurrent(staleGen), "旧代次消除协程必须立刻失效，严禁再把新落珠设为 enabled=false");

            // 新落珠阶段所有格的消除遮罩必须已清空，保证新珠全部可见
            foreach (var c in archGroup)
            {
                Assert.IsFalse(guard.IsCellClearing(c.R, c.C));
            }

            // 下一波又开启新消除，同时上一波的旧协程终于触发 finally -> EndClear(staleGen)
            int nextWaveGen = guard.BeginClear(new[] { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) });
            Assert.AreEqual(1, guard.ActiveClearCount);

            guard.EndClear(staleGen);
            Assert.AreEqual(1, guard.ActiveClearCount, "旧代次协程 finally 不得误扣新代次的活跃计数");
            Assert.IsTrue(guard.IsCurrent(nextWaveGen));

            guard.EndClear(nextWaveGen);
            Assert.AreEqual(0, guard.ActiveClearCount);
            Assert.IsFalse(guard.HasActiveClearAnimations);
        }

        [Test]
        public void BoardModel_ArchClearAndMultiWaveCascades_NeverLeavesEmptyCellAfterCollapse()
        {
            var dims = new[] { (5, 6), (6, 7) };
            for (int d = 0; d < dims.Length; d++)
            {
                int rows = dims[d].Item1;
                int cols = dims[d].Item2;
                for (int seed = 1; seed <= 120; seed++)
                {
                    var rng = new Random(seed * 7919 + rows * 31 + cols);
                    var board = new BoardModel(rng: () => rng.NextDouble(), cols: cols, rows: rows, enhancedSpawnRate: 0.25);

                    // 强制清除 П形 8 格 + 多波连消，校验每次 Collapse 后 100% 满珠零空洞
                    var arch = new List<BoardCell>
                    {
                        new BoardCell(2, 1), new BoardCell(2, 2), new BoardCell(2, 3), new BoardCell(2, 4),
                        new BoardCell(3, 1), new BoardCell(4, 1),
                        new BoardCell(3, 4), new BoardCell(4, 4),
                    };
                    board.ClearCells(arch);
                    var moves = board.Collapse();
                    Assert.GreaterOrEqual(moves.Count, arch.Count);
                    AssertAllCellsPopulated(board, $"seed={seed} {rows}x{cols} initial arch collapse");

                    int wave = 0;
                    while (wave < 12)
                    {
                        var groups = board.FindMatches(wave);
                        if (groups.Count == 0) break;
                        var cleared = new List<BoardCell>();
                        for (int i = 0; i < groups.Count; i++) cleared.AddRange(groups[i].Cells);
                        board.ClearCells(cleared);
                        board.Collapse();
                        AssertAllCellsPopulated(board, $"seed={seed} {rows}x{cols} cascade wave={wave}");
                        wave++;
                    }
                }
            }
        }

        private static void AssertAllCellsPopulated(BoardModel board, string context)
        {
            for (int r = 0; r < board.Rows; r++)
            {
                for (int c = 0; c < board.Cols; c++)
                {
                    string orb = board.Get(r, c);
                    Assert.IsFalse(string.IsNullOrEmpty(orb), $"[{context}] 棋盘 ({r},{c}) 出现空洞 null/empty");
                }
            }
        }

        [Test]
        public void BattleBoardViewAndBattleView_EnforceClearGenerationGuardAndSyncBarriers()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string boardViewSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "Battle", "BattleBoardView.cs"));
            string battleViewSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "BattleView.cs"));

            // 1. BattleBoardView 必须使用 BoardVisualGenGuard，并在 SyncAllSprites / PlayClearGroupRoutine / PlayFallRoutine / PlayConvertRoutine 闭环
            Assert.IsTrue(boardViewSrc.Contains("BoardVisualGenGuard _visualGen"), "缺少 BoardVisualGenGuard _visualGen");
            Assert.IsTrue(boardViewSrc.Contains("_visualGen.AdvanceGeneration()"), "SyncAllSprites 未推进代次");
            Assert.IsTrue(boardViewSrc.Contains("_visualGen.BeginClear(cells)"), "PlayClearGroupRoutine 未登记清除代次");
            Assert.IsTrue(boardViewSrc.Contains("_visualGen.EndClear(gen)"), "PlayClearGroupRoutine 未在 finally 释放代次计数");
            Assert.IsTrue(boardViewSrc.Contains("if (!_visualGen.IsCurrent(gen)) yield break;"), "缺少跨波次旧协程立刻中止守卫");
            Assert.IsTrue(boardViewSrc.Contains("if (_visualGen.IsCellClearing(r, c))"), "ApplyCellVisual 未屏蔽消除中格子的中途复活");

            // PlayFallRoutine 首尾均需调用 SyncAllSprites()（入口失效旧协程，出口兜底所有新珠满可见）
            int fallIdx = boardViewSrc.IndexOf("public IEnumerator PlayFallRoutine", StringComparison.Ordinal);
            Assert.Greater(fallIdx, 0);
            int convertIdx = boardViewSrc.IndexOf("public IEnumerator PlayConvertRoutine", fallIdx, StringComparison.Ordinal);
            Assert.Greater(convertIdx, fallIdx);
            string fallBody = boardViewSrc.Substring(fallIdx, convertIdx - fallIdx);
            int firstSync = fallBody.IndexOf("SyncAllSprites();", StringComparison.Ordinal);
            int lastSync = fallBody.LastIndexOf("SyncAllSprites();", StringComparison.Ordinal);
            Assert.Greater(firstSync, 0);
            Assert.Greater(lastSync, firstSync, "PlayFallRoutine 收尾必须再次 SyncAllSprites() 作为纵深视觉不变量");

            // 2. BattleView 清盘前必须等待 HasActiveClearAnimations 屏障，且正常玩家回合开始前必须 SyncAllSprites()
            Assert.IsTrue(battleViewSrc.Contains("_boardView.HasActiveClearAnimations"), "BattleView 清盘前未等待消除协程屏障");
            Assert.IsTrue(battleViewSrc.Contains("_boardView?.SyncAllSprites();"), "BattleView 玩家回合开始前未兜底同步棋盘可见性");
        }
    }
}
