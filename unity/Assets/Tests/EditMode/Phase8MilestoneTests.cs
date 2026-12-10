using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 8 确定性回归测试：
    /// 1) AI 灵师最优转珠路径求解器（6×5 & 7×6，严守封印不可动、绕开荆棘、命中战术形状与速度预算）；
    /// 2) 荆棘灵珠与 2×2 仙雾云团盘面物理（交换随珠、下落保留、消除清棘、回合衰减与驱散）；
    /// 3) 首领 50% 超根性锁血二阶段 + 2 层可击碎晶体护盾 + 破盾 +35% 易伤闭环；
    /// 4) 荆棘拖拽扣血 4% 保底 1 血与三星关卡批量连扫事务计算。
    /// </summary>
    public sealed class Phase8MilestoneTests
    {
        private BalanceDatabase _db;

        [OneTimeSetUp]
        public void Init()
        {
            _db = BalanceDatabase.Instance;
        }

        [Test]
        public void BoardRouteSolver_FindsValidHighComboRoute_On6x5And7x6_RespectingLockedCells()
        {
            var rng = new Random(20261211);
            foreach (var (cols, rows) in new[] { (6, 5), (7, 6) })
            {
                var board = new BoardModel(() => rng.NextDouble(), cols: cols, rows: rows);
                board.Seal(0, 0);
                board.Seal(rows - 1, cols - 1);

                var sw = Stopwatch.StartNew();
                var plan = BoardRouteSolver.Solve(board, new BoardRouteSolveOptions
                {
                    MaxSteps = 9,
                    BeamWidth = 28,
                    NeedRainbowElements = 3,
                    PreferredElement = "fire",
                });
                sw.Stop();

                Assert.IsNotNull(plan);
                Assert.IsTrue(plan.IsValid, $"应在 {cols}×{rows} 盘面找到有效路径");
                Assert.GreaterOrEqual(plan.EstimatedCombos, 2, $"{cols}×{rows} 盘面应至少找到 2+ 连");
                Assert.IsTrue(sw.ElapsedMilliseconds < 450, $"{cols}×{rows} 求解应在极速预算内完成（实际 {sw.ElapsedMilliseconds}ms）");
                Assert.IsFalse(string.IsNullOrEmpty(plan.SummaryText));

                // 验证每一步都在界内、严格相邻且绝不触碰封印格
                for (int i = 0; i < plan.Steps.Count; i++)
                {
                    var st = plan.Steps[i];
                    Assert.IsTrue(board.InBounds(st.R, st.C), "步骤越界");
                    Assert.IsFalse(board.IsLocked(st.R, st.C), "路径不得经过封印格");
                    if (i > 0)
                    {
                        var prev = plan.Steps[i - 1];
                        int manhattan = Math.Abs(st.R - prev.R) + Math.Abs(st.C - prev.C);
                        Assert.AreEqual(1, manhattan, "每步必须为相邻正交换珠");
                    }
                }

                // 在真实 BoardModel 上回放路径，验证确实触发了消除
                for (int i = 0; i < plan.Steps.Count - 1; i++)
                {
                    board.Swap(plan.Steps[i].R, plan.Steps[i].C, plan.Steps[i + 1].R, plan.Steps[i + 1].C);
                }
                var actualMatches = board.FindMatches(0);
                Assert.GreaterOrEqual(actualMatches.Count, 1, "回放 AI 路径必须在真实棋盘上形成消除");
            }
        }

        [Test]
        public void BoardRouteSolver_AvoidsThornCellsWhenSafeAlternativeExists()
        {
            var board = new BoardModel(() => 0.5, cols: 6, rows: 5);
            // 构造整盘无三连底盘（交替棋盘格）
            string[] cycle = { "metal", "wood", "water", "fire", "earth", "heart" };
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 6; c++)
                    board.Set(r, c, cycle[(r * 2 + c) % cycle.Length]);

            // 左上安全区：仅需 1 步即可形成火珠 3 连（无荆棘）
            board.Set(0, 0, "fire");
            board.Set(0, 1, "fire");
            board.Set(0, 2, "water");
            board.Set(1, 2, "fire");

            // 右下危险区：同样 1 步可形成木珠 3 连，但目标格带荆棘
            board.Set(4, 3, "wood");
            board.Set(4, 4, "wood");
            board.Set(4, 5, "metal");
            board.Set(3, 5, "wood");
            board.SetThorn(4, 5, true);
            board.SetThorn(3, 5, true);

            var plan = BoardRouteSolver.Solve(board, new BoardRouteSolveOptions { MaxSteps = 2, BeamWidth = 20 });
            Assert.IsTrue(plan.IsValid);
            Assert.AreEqual(0, plan.ThornTouches, "存在零触棘高分路径时应优先避开荆棘");
        }

        [Test]
        public void BoardModel_ThornAndCloudHazards_SwapCollapseClearAndTickAccurately()
        {
            var board = new BoardModel(() => 0.3, cols: 6, rows: 5);
            string[] cycle = { "metal", "wood", "water", "fire", "earth", "heart" };
            for (int r = 0; r < 5; r++)
                for (int c = 0; c < 6; c++)
                    board.Set(r, c, cycle[(r * 2 + c) % cycle.Length]);

            // 1. 荆棘随珠交换，不随坐标固定
            board.SetThorn(2, 2, true);
            Assert.IsTrue(board.IsThorn(2, 2));
            board.Swap(2, 2, 2, 3);
            Assert.IsFalse(board.IsThorn(2, 2));
            Assert.IsTrue(board.IsThorn(2, 3));

            // 2. 消除含荆棘珠组记录 ThornCount 并在 ClearCells 后清零
            board.Set(4, 0, "fire");
            board.Set(4, 1, "fire");
            board.Set(4, 2, "fire");
            board.SetThorn(4, 1, true);
            var matches = board.FindMatches(0);
            Assert.AreEqual(1, matches.Count);
            Assert.AreEqual(1, matches[0].ThornCount);
            board.ClearCells(matches[0].Cells);
            Assert.IsFalse(board.IsThorn(4, 1));

            // 3. 2×2 仙雾云团固定于坐标、回合倒计时归零自动消散，且可提前 ClearCloud 驱散
            var cloud = board.ApplyCloudPatch(1, 2, 2, 2, turns: 2);
            Assert.AreEqual(4, cloud.Count);
            Assert.IsTrue(board.HasCloud());
            Assert.IsTrue(board.IsClouded(1, 2));
            Assert.IsTrue(board.IsClouded(2, 3));
            Assert.IsFalse(board.TickCloudTurn());
            Assert.AreEqual(1, board.CloudTurnsLeft);
            Assert.IsTrue(board.TickCloudTurn());
            Assert.IsFalse(board.HasCloud());

            board.ApplyCloudPatch(0, 0, 2, 2, turns: 3);
            Assert.AreEqual(4, board.ClearCloud().Count);
            Assert.IsFalse(board.HasCloud());
        }

        [Test]
        public void BattleController_Boss50PctSuperResolve_ClampsOnceGrantsCrystalShields_AndShattersIntoExposed()
        {
            var team = _db.Root.Defaults.Team;
            var ctrl = new BattleController("stage_3_8", team, () => 0.99, _ => (40, 4), _db);
            // 推进到终极首领波
            while (ctrl.HasNextWave()) ctrl.NextWave();

            Assert.IsTrue(ctrl.Stage.IsBoss, "stage_3_8 应为首领关");
            Assert.IsTrue(ctrl.BossSuperResolveArmed, "第 3 章起首领终波开场应武装 50% 超根性锁血");
            Assert.AreEqual(0, ctrl.BossCrystalShields);

            int maxHp = ctrl.Enemy.MaxHp;
            int expectedLockHp = (int)Math.Ceiling(maxHp * 0.50);

            // 超额巨伤一击直接压穿半血 -> 应被精准锁在 50% 血线，触发二阶段并展开 2 层晶盾
            bool killed = ctrl.DamageEnemy(maxHp * 3);
            Assert.IsFalse(killed, "首次跨过 50% 血线不得直接击杀");
            Assert.AreEqual(expectedLockHp, ctrl.Enemy.Hp, "首次压穿半血应精准锁血至 50%");
            Assert.IsFalse(ctrl.BossSuperResolveArmed);
            Assert.IsTrue(ctrl.BossPhase2Triggered);
            Assert.IsTrue(ctrl.BossPhase2JustTriggered);
            Assert.AreEqual(2, ctrl.BossCrystalShields, "进入二阶段应展开 2 层晶盾");

            // 构造 5 连消除破 1 层晶盾，再构造 8 连一次性碎尽剩余晶盾并进入 +35% 破盾易伤
            var fiveCombo = new List<MatchGroup>();
            string[] orbs = { "metal", "wood", "water", "fire", "earth" };
            for (int i = 0; i < 5; i++)
            {
                fiveCombo.Add(new MatchGroup
                {
                    Orb = orbs[i],
                    WaveIndex = 0,
                    Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) },
                });
            }
            ctrl.ResolveTurn(fiveCombo);
            Assert.AreEqual(1, ctrl.BossShieldBrokenThisTurn);
            Assert.AreEqual(1, ctrl.BossCrystalShields);
            Assert.IsFalse(ctrl.BossShieldExposed);

            ctrl.ResolveTurn(fiveCombo);
            Assert.AreEqual(1, ctrl.BossShieldBrokenThisTurn);
            Assert.AreEqual(0, ctrl.BossCrystalShields);
            Assert.IsTrue(ctrl.BossShieldFullyShattered);
            Assert.IsTrue(ctrl.BossShieldExposed, "晶盾全部击碎后应获得 +35% 破盾易伤");

            // 锁血仅生效一次，后续致命伤可正常斩杀首领
            bool killedSecond = ctrl.DamageEnemy(ctrl.Enemy.Hp + 9999);
            Assert.IsTrue(killedSecond, "二阶段锁血解除后应可正常击杀首领");
            Assert.AreEqual(0, ctrl.Enemy.Hp);
        }

        [Test]
        public void BattleController_ThornDragDamage_PricksFourPctAndFloorsAtOneHp()
        {
            var ctrl = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);
            int before = ctrl.HeroHp;
            int lost = ctrl.ApplyThornDragDamage();
            int expected = Math.Max(1, (int)Math.Floor(ctrl.HeroMaxHp * 0.04));
            Assert.AreEqual(expected, lost);
            Assert.AreEqual(before - lost, ctrl.HeroHp);

            // 极端残血连续触碰荆棘绝不拖拽暴毙，保底 1 血
            ctrl.SetCarryHeroHp(2);
            int lostEdge = ctrl.ApplyThornDragDamage();
            Assert.AreEqual(1, lostEdge);
            Assert.AreEqual(1, ctrl.HeroHp);
            Assert.AreEqual(0, ctrl.ApplyThornDragDamage());
            Assert.AreEqual(1, ctrl.HeroHp);
        }

        [Test]
        public void PlayerData_SweepStageBatch_Enforces3StarAggregatesRewardsAndCapsToAffordableStamina()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();

            var stage = _db.GetStage("stage_2_1");
            Assert.IsNotNull(stage);

            // 未达 3 星不可扫荡
            var deny = pd.SweepStageBatch(stage, 3);
            Assert.IsFalse(deny.Success);
            Assert.AreEqual("not_3_star", deny.FailReason);

            // 设为 3 星通关 + 仅够扫 2 次的体力（stage_2_1 每场体力按配置，确保自动截断至可负担次数）
            pd.RecordClear(stage.Id, 3, 0);
            int perCost = Math.Max(
                StaminaService.StageStaminaCost(stage, false, false, _db),
                Math.Max(1, _db.GetStageType(stage.Type).StaminaCost));
            pd.Raw.Stamina.Value = perCost * 2 + 1;
            int coinsBefore = pd.Coins;
            int expBefore = pd.Exp;

            var batch = pd.SweepStageBatch(stage, 5);
            Assert.IsTrue(batch.Success);
            Assert.AreEqual(2, batch.SweepCount, "体力仅够 2 次时应自动连扫 2 次而非报错或负体力");
            Assert.AreEqual(perCost * 2, batch.StaminaCost);
            Assert.AreEqual(1, pd.Stamina);
            Assert.Greater(batch.Coins, 0);
            Assert.Greater(batch.Exp, 0);
            Assert.AreEqual(coinsBefore + batch.Coins, pd.Coins);
            Assert.AreEqual(expBefore + batch.Exp, pd.Exp);
        }
    }
}
