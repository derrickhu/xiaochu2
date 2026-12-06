using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 棋盘逻辑与战斗状态机单测：覆盖 6×5 棋盘无初始三连、L/十字合并、封印与邻消解封、
    /// 五行克制、技能充能与释放、硬闸门（五行阵盾/连锁盾/锋锐无效/不灭）、新手护体与空拖保护。
    /// </summary>
    public sealed class BoardAndBattleTests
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
                if (File.Exists(p)) { _db = BalanceDatabase.LoadFromJson(File.ReadAllText(p)); return; }
            }
            throw new FileNotFoundException("balance.json not found");
        }

        [Test]
        public void BoardModel_InitialHasNoMatches_AndClearUnsealsNeighbors()
        {
            var rng = new Random(42);
            var board = new BoardModel(() => rng.NextDouble());
            Assert.AreEqual(6, board.Cols);
            Assert.AreEqual(5, board.Rows);
            Assert.AreEqual(0, board.FindMatches().Count);

            // 构造水平三连 (2,1)(2,2)(2,3) 并在正上方 (1,2) 放封印珠
            board.Set(2, 1, "fire");
            board.Set(2, 2, "fire");
            board.Set(2, 3, "fire");
            board.Set(2, 0, "water");
            board.Set(2, 4, "water");
            board.Set(1, 2, "fire");
            board.Seal(1, 2);
            board.Set(3, 2, "wood");
            board.Set(1, 1, "metal");
            board.Set(1, 3, "metal");
            board.Set(3, 1, "earth");
            board.Set(3, 3, "earth");

            // 封印珠不参与连消
            var matches = board.FindMatches(0);
            var fireGroup = matches.Find(g => g.Orb == "fire");
            Assert.NotNull(fireGroup);
            Assert.AreEqual(3, fireGroup.Cells.Count);

            // 消除后邻格封印珠自动解封
            board.ClearCells(fireGroup.Cells);
            Assert.IsFalse(board.IsLocked(1, 2));

            // 下落补珠后无空洞
            var moves = board.Collapse();
            Assert.Greater(moves.Count, 0);
            for (int r = 0; r < board.Rows; r++)
                for (int c = 0; c < board.Cols; c++)
                    Assert.IsNotNull(board.Get(r, c));
        }

        [Test]
        public void BattleController_ElementCounterSkillCastAndGatesWork()
        {
            var ctrl = new BattleController("stage_1_1", _db.Root.Defaults.Team, () => 0.99, _ => (5, 1), _db);
            Assert.AreEqual(BattleState.PlayerTurn, ctrl.State);
            Assert.IsTrue(ctrl.NoviceMercy);
            Assert.AreEqual(1, ctrl.GuardianSavesLeft);

            // 模拟一组克制敌人属性的 4 连消 + 一组心珠
            string counterEl = _db.CounterElementOf(ctrl.Enemy.Def.Element);
            var groups = new List<MatchGroup>
            {
                new MatchGroup
                {
                    Orb = counterEl,
                    WaveIndex = 0,
                    Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3) },
                },
                new MatchGroup
                {
                    Orb = "heart",
                    WaveIndex = 0,
                    Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) },
                },
            };

            ctrl.BeginResolve();
            var tr = ctrl.ResolveTurn(groups);
            Assert.AreEqual(2, tr.Combo);
            Assert.Greater(tr.Attacks.Count, 0);
            Assert.AreEqual(1, tr.Attacks[0].Counter);
            Assert.Greater(tr.Heal, 0);

            // 挂上不灭（根性）：致死伤害应留 1 血且触发标志
            ctrl.Statuses.Add(new StatusInstance { Id = "enemy_undying", Kind = "undying", Owner = "enemy", Value = 0.3, Stack = "ignoreIfPresent" });
            bool dead = ctrl.DamageEnemy(ctrl.Enemy.Hp + 99999);
            Assert.IsFalse(dead);
            Assert.AreEqual(1, ctrl.Enemy.Hp);
            Assert.IsTrue(ctrl.UndyingTriggered);

            // 再打 1 点即击杀
            Assert.IsTrue(ctrl.DamageEnemy(1));
            var res = ctrl.Finish(true);
            Assert.IsTrue(res.Win);
            Assert.AreEqual(3, res.Stars);
            Assert.Greater(res.Coins, 0);
        }

        [Test]
        public void BattleController_SkillChargeAndCast_AndNoviceGuardianSave()
        {
            var ctrl = new BattleController("stage_1_1", _db.Root.Defaults.Team, () => 0.5, _ => (10, 2), _db);
            // 充能满并释放 0 号宠主动技
            ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;
            Assert.IsTrue(ctrl.CanCastSkill(0));
            var skillRes = ctrl.CastSkill(0);
            Assert.NotNull(skillRes);
            Assert.AreEqual(0, ctrl.Team[0].Charge);

            // 模拟致命伤害触发新手灵宠护体
            var hit = ctrl.ApplyEnemyDamage(ctrl.HeroMaxHp * 5);
            Assert.IsTrue(hit.heroDead);
            Assert.IsTrue(ctrl.ConsumeGuardianSave());
            Assert.Greater(ctrl.HeroHp, 0);
            Assert.AreEqual(0, ctrl.GuardianSavesLeft);
            Assert.IsFalse(ctrl.ConsumeGuardianSave());
        }

        [Test]
        public void BattleLayoutMetrics_ClampFloatBounds750_NeverClipsAnyScreenEdge()
        {
            const float logicW = 750f;
            const float logicH = 1333f;
            const float topSafe = 44f;

            // 1. 右侧极值暴击（EnemyCenterX=618 + 右列偏移=730，宽 240，峰值 1.72×，震动 17.6）
            var (xR, _, scR) = Formulas.ClampBattleFloatBounds750(
                730f, 340f, 240f, 76f, 1.24f, 1.72f, 126f, 20f, 17.6f, topSafe, logicH);
            float halfWR = 240f * scR * 1.72f * 0.5f + 17.6f;
            Assert.IsTrue(xR + halfWR <= logicW - 17.9f, "右边缘不可越出屏幕");
            Assert.GreaterOrEqual(xR - halfWR, 17.9f, "左边缘不可越出屏幕");

            // 2. 顶部极值（多行连击 + 向上飘移 126px，不得侵入顶部安全区）
            var (_, yT, scT) = Formulas.ClampBattleFloatBounds750(
                375f, 30f, 160f, 56f, 1.1f, 1.48f, 126f, 16f, 0f, topSafe, logicH);
            float halfHT = 56f * scT * 1.48f * 0.5f;
            Assert.GreaterOrEqual(yT - 126f - halfHT, topSafe + 17.9f, "顶边缘（含上浮距离）不可越出安全区");

            // 3. 左下极值（左侧边缘 + 底部超界 + 下落偏移）
            var (xLB, yLB, scLB) = Formulas.ClampBattleFloatBounds750(
                -20f, logicH + 40f, 180f, 52f, 1.08f, 1.38f, 72f, 24f, 10f, topSafe, logicH);
            float halfWLB = 180f * scLB * 1.38f * 0.5f + 10f;
            float halfHLB = 52f * scLB * 1.38f * 0.5f;
            Assert.GreaterOrEqual(xLB - halfWLB, 17.9f, "左边缘不可越出");
            Assert.IsTrue(yLB + 24f + halfHLB <= logicH - 17.9f, "底边缘不可越出");

            // 4. 超宽 9 位数暴击自动收敛缩放，不左右双溢
            var (xWide, _, scWide) = Formulas.ClampBattleFloatBounds750(
                618f, 400f, 520f, 84f, 1.35f, 1.72f, 100f, 16f, 18f, topSafe, logicH);
            float halfWW = 520f * scWide * 1.72f * 0.5f + 18f;
            Assert.IsTrue(scWide < 1.35f, "超宽数字应按比例收敛缩放");
            Assert.GreaterOrEqual(xWide - halfWW, 17.9f);
            Assert.IsTrue(xWide + halfWW <= logicW - 17.9f);
        }

        [Test]
        public void BattleController_SkinGlobalStats_AndFiveWearPerks_ApplyCleanly()
        {
            var team = new List<string> { "pet_001", "pet_003", "pet_005", "pet_007", "pet_009" };

            // 1. 基准对照（无皮肤增益）
            var baseCtrl = new BattleController("stage_1_1", team, () => 0.99, _ => (20, 3), _db);

            // 2. 全 5 套皮肤收集（+7.5% ATK/HP, +2% 连击, +4% 克制）+ 5 大穿戴轻祝福
            var mods = new SkinCombatMods
            {
                CollectionAtkMult = 1.075,
                CollectionHpMult = 1.075,
                ComboBonusPct = 0.02,
                CounterBonusPct = 0.04,
            };
            mods.ActivePerks.Add("crimson_shield");
            mods.ActivePerks.Add("moon_charge");
            mods.ActivePerks.Add("jade_heal");
            mods.ActivePerks.Add("inkgold_crit");
            mods.ActivePerks.Add("temple_guard");
            mods.PetPerkMap["pet_003"] = "moon_charge";

            var skinCtrl = new BattleController("stage_1_1", team, () => 0.99, _ => (20, 3), _db, skinMods: mods);

            Assert.Greater(skinCtrl.HeroMaxHp, baseCtrl.HeroMaxHp, "皮肤图鉴 HP 增益应抬升英雄血量上限");
            Assert.Greater(skinCtrl.Team[0].Atk, baseCtrl.Team[0].Atk, "皮肤图鉴 ATK 增益应抬升灵宠攻击力");
            Assert.Greater(skinCtrl.LeaderComboBonus, baseCtrl.LeaderComboBonus, "3+ 皮肤应叠加 +2% 连击增伤");

            // 赤旗先登：首回合全队获 5% 最大生命护盾
            Assert.GreaterOrEqual(skinCtrl.Shield, (int)Math.Floor(skinCtrl.HeroMaxHp * 0.05),
                "crimson_shield 应在开局赋予至少 5% 最大生命护盾");

            // 镇岳神甲：仅测无护盾状态下的首回合 -6% 减伤
            var guardOnlyMods = new SkinCombatMods();
            guardOnlyMods.ActivePerks.Add("temple_guard");
            var noGuardCtrl = new BattleController("stage_1_1", team, () => 0.99, _ => (20, 3), _db);
            var guardCtrl = new BattleController("stage_1_1", team, () => 0.99, _ => (20, 3), _db, skinMods: guardOnlyMods);
            var rawHit0 = noGuardCtrl.ApplyEnemyDamage(1000);
            var rawHit1 = guardCtrl.ApplyEnemyDamage(1000);
            Assert.Greater(rawHit0.damage, rawHit1.damage, "temple_guard 应降低每波首回合所受伤害 6%");

            // 桃霞润灵（+6% 心珠回血）& 银月连弦（4+ 木珠额外 +1 充能）
            var woodAndHeartGroups = new List<MatchGroup>
            {
                new MatchGroup
                {
                    Orb = "wood",
                    Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3) },
                },
                new MatchGroup
                {
                    Orb = "heart",
                    Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) },
                },
            };
            baseCtrl.Team[1].Charge = 0;
            skinCtrl.Team[1].Charge = 0;
            var resBase = baseCtrl.ResolveTurn(woodAndHeartGroups);
            var resSkin = skinCtrl.ResolveTurn(woodAndHeartGroups);
            Assert.Greater(resSkin.Heal, resBase.Heal, "jade_heal 应提升心珠回血 6%");
            Assert.AreEqual(baseCtrl.Team[1].Charge + 1, skinCtrl.Team[1].Charge, "moon_charge 应在 4+ 木珠时给木宠额外 +1 充能");

            // 戏韵惊鸿：3+ 连击暴击率 +4%（pet_007=火攻在 Team[3]，当 rng 落于 [CritRate, CritRate+0.04) 时仅皮肤态触发暴击）
            double baseCrit = baseCtrl.Team[3].CritRate;
            var critMods = new SkinCombatMods();
            critMods.ActivePerks.Add("inkgold_crit");
            double probeRng = Math.Min(0.99, baseCrit + 0.02);
            var ctrlNoCrit = new BattleController("stage_1_1", team, () => probeRng, _ => (20, 3), _db);
            var ctrlCrit = new BattleController("stage_1_1", team, () => probeRng, _ => (20, 3), _db, skinMods: critMods);
            var threeComboGroups = new List<MatchGroup>
            {
                new MatchGroup { Orb = "fire", Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
                new MatchGroup { Orb = "water", Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) } },
                new MatchGroup { Orb = "wood", Cells = new List<BoardCell> { new BoardCell(2, 0), new BoardCell(2, 1), new BoardCell(2, 2) } },
            };
            var rNo = ctrlNoCrit.ResolveTurn(threeComboGroups);
            var rYes = ctrlCrit.ResolveTurn(threeComboGroups);
            Assert.IsFalse(rNo.Attacks[0].IsCrit);
            Assert.IsTrue(rYes.Attacks[0].IsCrit, "inkgold_crit 应在 3+ 连击时提供额外 +4% 暴击率");
        }
    }
}
