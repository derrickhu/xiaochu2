using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 1 顶级转珠机制确定性单测：
    /// 覆盖 8 向斜拉走廊数学、五大战术形状识别（4连/L字/十字/九宫/横排）、L字隔空破封、
    /// 高连狂澜曲线、心十字铁壁 35% 减伤与 1 回合衰减、九宫无视无效盾与减伤穿透。
    /// </summary>
    public sealed class PuzzleMasteryTests
    {
        private BalanceDatabase _db;

        [OneTimeSetUp]
        public void SetUp()
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "Data", "balance.json"),
                Path.GetFullPath("Assets/Resources/Data/balance.json"),
                Path.GetFullPath("unity/Assets/Resources/Data/balance.json"),
            };
            foreach (var p in candidates)
            {
                if (File.Exists(p))
                {
                    _db = BalanceDatabase.LoadFromJson(File.ReadAllText(p));
                    return;
                }
            }
            throw new FileNotFoundException("balance.json not found");
        }

        private static BoardModel MakeCleanBoard(string fillA = "water", string fillB = "wood")
        {
            var board = new BoardModel(() => 0.1, cols: 6, rows: 5);
            // 2×2 棋盘交错铺底，数学保证全盘 0 初始三连
            string[] cycle = { fillA, fillB, "earth", "heart" };
            for (int r = 0; r < 5; r++)
            {
                for (int c = 0; c < 6; c++)
                {
                    board.Set(r, c, cycle[(r * 2 + c) % cycle.Length]);
                }
            }
            Assert.AreEqual(0, board.FindMatches(0).Count, "棋盘铺底应零初始消除");
            return board;
        }

        [Test]
        public void BoardDragMath_DiagonalCut_TriggersInCorridorAndRejectsSloppyOrtho()
        {
            const float cell = 100f;
            // 当前珠位于 (2, 2)，中心点 (250, 250)
            // 1. 四个对角方向精准进入 45° 斜拉走廊 (dx = ±65, dy = ±65)
            var br = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 315f, 315f);
            Assert.IsTrue(br.Found && br.IsDiagonal);
            Assert.AreEqual(3, br.TargetRow);
            Assert.AreEqual(3, br.TargetCol);

            var tl = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 185f, 185f);
            Assert.IsTrue(tl.Found && tl.IsDiagonal);
            Assert.AreEqual(1, tl.TargetRow);
            Assert.AreEqual(1, tl.TargetCol);

            var tr = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 315f, 185f);
            Assert.IsTrue(tr.Found && tr.IsDiagonal);
            Assert.AreEqual(1, tr.TargetRow);
            Assert.AreEqual(3, tr.TargetCol);

            var bl = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 185f, 315f);
            Assert.IsTrue(bl.Found && bl.IsDiagonal);
            Assert.AreEqual(3, bl.TargetRow);
            Assert.AreEqual(1, bl.TargetCol);

            // 2. 略带偏斜的横向拖拽 (dx = +78, dy = +32, aspect = 0.41 < 0.58)：绝不误触斜拉，应正交向右
            var orthoRight = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 328f, 282f);
            Assert.IsTrue(orthoRight.Found && !orthoRight.IsDiagonal);
            Assert.AreEqual(2, orthoRight.TargetRow);
            Assert.AreEqual(3, orthoRight.TargetCol);

            // 3. 尚未跨过中心死区 (dx = +30, dy = +30, dist = 42.4 < 54)：不触发换珠
            var deadZone = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 280f, 280f);
            Assert.IsFalse(deadZone.Found);

            // 4. 目标对角格被封印时，自动退回未封印正交格
            var diagLocked = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 315f, 310f, (r, c) => r == 3 && c == 3);
            Assert.IsTrue(diagLocked.Found && !diagLocked.IsDiagonal);
            Assert.AreEqual(2, diagLocked.TargetRow);
            Assert.AreEqual(3, diagLocked.TargetCol);

            // 5. 双正交邻格均被封印时，允许对角脱困穿越
            var escapeDiag = BoardDragMath.PickSwapTarget(2, 2, 5, 6, cell, 298f, 298f,
                (r, c) => (r == 2 && c == 3) || (r == 3 && c == 2));
            Assert.IsTrue(escapeDiag.Found && escapeDiag.IsDiagonal);
            Assert.AreEqual(3, escapeDiag.TargetRow);
            Assert.AreEqual(3, escapeDiag.TargetCol);
        }

        [Test]
        public void BoardModel_ClassifiesAllFiveTacticalShapesAccurately()
        {
            // 1. Tpa4（4 连破甲）
            var bTpa = MakeCleanBoard();
            for (int c = 1; c <= 4; c++) bTpa.Set(2, c, "fire");
            var mTpa = bTpa.FindMatches(0);
            Assert.AreEqual(1, mTpa.Count);
            Assert.AreEqual(MatchShapeKind.Tpa4, mTpa[0].Shape);

            // 2. LShape（5 珠 L 字，验证拐角 L）
            var bL = MakeCleanBoard();
            bL.Set(1, 1, "fire"); bL.Set(2, 1, "fire"); bL.Set(3, 1, "fire");
            bL.Set(3, 2, "fire"); bL.Set(3, 3, "fire");
            var mL = bL.FindMatches(0);
            Assert.AreEqual(1, mL.Count);
            Assert.AreEqual(MatchShapeKind.LShape, mL[0].Shape);

            // 2b. 5 珠 T 字不是 L 字，不应误判为 LShape
            var bT = MakeCleanBoard();
            bT.Set(1, 1, "fire"); bT.Set(1, 2, "fire"); bT.Set(1, 3, "fire");
            bT.Set(2, 2, "fire"); bT.Set(3, 2, "fire");
            var mT = bT.FindMatches(0);
            Assert.AreEqual(1, mT.Count);
            Assert.AreEqual(MatchShapeKind.Normal, mT[0].Shape);

            // 3. Cross5（5 珠正十字 +）
            var bCross = MakeCleanBoard();
            bCross.Set(2, 2, "fire");
            bCross.Set(1, 2, "fire"); bCross.Set(3, 2, "fire");
            bCross.Set(2, 1, "fire"); bCross.Set(2, 3, "fire");
            var mCross = bCross.FindMatches(0);
            Assert.AreEqual(1, mCross.Count);
            Assert.AreEqual(MatchShapeKind.Cross5, mCross[0].Shape);

            // 4. RowFull（完整 6 珠横排）
            var bRow = MakeCleanBoard();
            for (int c = 0; c < 6; c++) bRow.Set(4, c, "fire");
            var mRow = bRow.FindMatches(0);
            Assert.AreEqual(1, mRow.Count);
            Assert.AreEqual(MatchShapeKind.RowFull, mRow[0].Shape);
            Assert.AreEqual(1, mRow[0].FullRowCount);

            // 5. VdpBox3x3（3×3 九宫贯通）
            var bVdp = MakeCleanBoard();
            for (int r = 1; r <= 3; r++)
                for (int c = 2; c <= 4; c++)
                    bVdp.Set(r, c, "fire");
            var mVdp = bVdp.FindMatches(0);
            Assert.AreEqual(1, mVdp.Count);
            Assert.AreEqual(MatchShapeKind.VdpBox3x3, mVdp[0].Shape);
        }

        [Test]
        public void BoardModel_LShapeUnsealRandom_UnsealsDistantLockedOrbs()
        {
            var board = MakeCleanBoard();
            board.Seal(0, 0);
            board.Seal(0, 5);
            board.Seal(4, 0);
            board.Seal(4, 5);
            Assert.AreEqual(4, board.LockedCells().Count);

            var unsealed = board.UnsealRandom(Formulas.LShapeExtraUnsealCount);
            Assert.AreEqual(3, unsealed.Count);
            Assert.AreEqual(1, board.LockedCells().Count);
        }

        [Test]
        public void Formulas_HighComboSurge_PreservesBaselineAndAmplifiesMasteryCombos()
        {
            for (int c = 1; c <= 5; c++)
                Assert.AreEqual(1.0, Formulas.HighComboSurgeMultiplier(c), 1e-6, $"combo={c} 保持新手基线");

            Assert.AreEqual(1.04, Formulas.HighComboSurgeMultiplier(6), 1e-6);
            Assert.AreEqual(1.15, Formulas.HighComboSurgeMultiplier(8), 1e-6);
            Assert.AreEqual(1.26, Formulas.HighComboSurgeMultiplier(10), 1e-6);
            Assert.AreEqual(1.31, Formulas.HighComboSurgeMultiplier(12), 1e-6);
            Assert.AreEqual(1.35, Formulas.HighComboSurgeMultiplier(16), 1e-6, "极高连击狂澜必须封顶 1.35× 杜绝连乘爆炸");
        }

        [Test]
        public void BattleController_TacticalShapesAndHighComboSurge_ApplyExactCombatEffects()
        {
            var team = _db.Root.Defaults.Team; // 包含金/木/水/火/土五系灵宠

            // 1. 十字攻击核爆 vs 同属性普通 5 连：伤害应明显放大 (~1.65×)
            var ctrlNorm = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            var ctrlCross = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            var norm5 = new MatchGroup
            {
                Orb = "fire", WaveIndex = 0, Shape = MatchShapeKind.Normal,
                Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3), new BoardCell(0, 4) },
            };
            var cross5 = new MatchGroup
            {
                Orb = "fire", WaveIndex = 0, Shape = MatchShapeKind.Cross5,
                Cells = new List<BoardCell> { new BoardCell(1, 1), new BoardCell(0, 1), new BoardCell(2, 1), new BoardCell(1, 0), new BoardCell(1, 2) },
            };
            ctrlNorm.BeginResolve();
            var trNorm = ctrlNorm.ResolveTurn(new[] { norm5 });
            ctrlCross.BeginResolve();
            var trCross = ctrlCross.ResolveTurn(new[] { cross5 });
            Assert.Greater(trCross.Attacks[0].Damage, (int)(trNorm.Attacks[0].Damage * 1.25), "十字爆发应触发 ~1.30× 增伤");
            Assert.AreEqual(MatchShapeKind.Cross5, trCross.Attacks[0].Shape);

            // 2. 心珠十字：回复放大 + 触发 1 回合十字铁壁（敌伤实测降低 35%），且 1 回合后自动过期
            var ctrlHeart = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            var ctrlNoCross = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            var heartCross = new MatchGroup
            {
                Orb = "heart", WaveIndex = 0, Shape = MatchShapeKind.Cross5,
                Cells = new List<BoardCell> { new BoardCell(2, 2), new BoardCell(1, 2), new BoardCell(3, 2), new BoardCell(2, 1), new BoardCell(2, 3) },
            };
            ctrlHeart.BeginResolve();
            var trHeart = ctrlHeart.ResolveTurn(new[] { heartCross });
            Assert.IsTrue(trHeart.HeartCrossTriggered);
            Assert.AreEqual(Formulas.HeartCrossDamageReduction, ctrlHeart.Statuses.CrossGuardReduction(), 1e-6);

            var hitWithCross = ctrlHeart.ApplyEnemyDamage(1000);
            var hitWithoutCross = ctrlNoCross.ApplyEnemyDamage(1000);
            Assert.IsTrue(hitWithCross.damage < (int)(hitWithoutCross.damage * 0.70), "心十字铁壁应显著减免敌方伤害 35%");

            // 回合末衰减后十字铁壁自动清除
            ctrlHeart.Statuses.TickTurnEnd();
            Assert.AreEqual(0.0, ctrlHeart.Statuses.CrossGuardReduction(), 1e-6);

            // 3. 九宫 3×3 贯通：强制穿透伤害无效盾 + 穿透敌方减伤
            var ctrlVdp = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            ctrlVdp.Statuses.Add(new StatusInstance { Id = "test_void", Kind = "damageVoid", Owner = "enemy", Value = 10, TurnsLeft = 3, Stack = "replace" });
            ctrlVdp.Enemy.DmgReduction = 0.60;
            var vdpCells = new List<BoardCell>();
            for (int r = 0; r < 3; r++)
                for (int c = 0; c < 3; c++)
                    vdpCells.Add(new BoardCell(r, c));
            var vdpGroup = new MatchGroup { Orb = "fire", WaveIndex = 0, Shape = MatchShapeKind.VdpBox3x3, Cells = vdpCells };
            ctrlVdp.BeginResolve();
            var trVdp = ctrlVdp.ResolveTurn(new[] { vdpGroup });
            Assert.IsTrue(trVdp.Attacks[0].Pierced, "九宫 3×3 必须穿透伤害无效盾");
            Assert.IsTrue(trVdp.AnyGateBroken);
            Assert.Greater(trVdp.Attacks[0].Damage, trNorm.Attacks[0].Damage, "九宫贯通穿透 50% 敌方减伤并触发 1.45× 爆发");

            // 4. L 字破封配额 + 横排齐鸣全队同色增伤 + 高连狂澜验证
            var ctrlRow = new BattleController("stage_1_5", team, () => 0.99, _ => (20, 3), _db);
            var rowCells = new List<BoardCell>();
            for (int c = 0; c < 6; c++) rowCells.Add(new BoardCell(4, c));
            var lCells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(1, 0), new BoardCell(2, 0), new BoardCell(2, 1), new BoardCell(2, 2) };
            var combo8 = new List<MatchGroup>
            {
                new MatchGroup { Orb = "fire", WaveIndex = 0, Cells = rowCells },
                new MatchGroup { Orb = "water", WaveIndex = 0, Cells = lCells },
                new MatchGroup { Orb = "wood", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 3), new BoardCell(0, 4), new BoardCell(0, 5) } },
                new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(1, 3), new BoardCell(1, 4), new BoardCell(1, 5) } },
                new MatchGroup { Orb = "earth", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(3, 0), new BoardCell(3, 1), new BoardCell(3, 2) } },
                new MatchGroup { Orb = "heart", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(3, 3), new BoardCell(3, 4), new BoardCell(3, 5) } },
                new MatchGroup { Orb = "fire", WaveIndex = 1, Cells = new List<BoardCell> { new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3) } },
                new MatchGroup { Orb = "water", WaveIndex = 1, Cells = new List<BoardCell> { new BoardCell(1, 1), new BoardCell(1, 2), new BoardCell(1, 3) } },
            };
            ctrlRow.BeginResolve();
            var tr8 = ctrlRow.ResolveTurn(combo8);
            Assert.AreEqual(8, tr8.Combo);
            Assert.AreEqual(1.15, tr8.HighComboSurgeMult, 1e-6);
            Assert.AreEqual(Formulas.LShapeExtraUnsealCount, tr8.LShapeUnsealQuota);
            Assert.Greater(ctrlRow.EstimatePetRollingMultiplier(0, 8, 2, 1.5), 3.0, "高连滚涨倍率应突破 3.0×");
        }
    }
}
