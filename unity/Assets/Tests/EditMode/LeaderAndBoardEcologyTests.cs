using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 2A 顶级转珠生态与双队长引擎确定性单测：
    /// 覆盖 6 大流派双队长协同、7×6 乾坤大盘、UR 副属性双打点（35% 追加打击）、
    /// 多色追打真伤破不灭根性、强化+珠（+20%/颗）、毒珠反噬自伤、暗黑盖布（触摸揭露 + 十字全盘驱散）、
    /// 轮盘旋转珠（自动切色 + 跳过抓起与封印格）、总倍率通俗中文拆解与 PAD 宠栏实伤滚涨单调性。
    /// </summary>
    public sealed class LeaderAndBoardEcologyTests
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

        [Test]
        public void LeaderArchetypeEngine_ResolvesAllSixArchetypes_AndDualLeaderSynergy()
        {
            var pCombo = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_002"));      // UR 锋芒剑姬 -> 极连破霄
            var pRainbow = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_022"));    // UR 归墟玄鲸 -> 五行追打
            var pMono = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_008"));       // UR 焚天魔将 -> 纯色花火
            var pShape = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_006"));      // UR 玄冰龙皇 -> 阵形宗师
            var pHeart = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_009"));      // R  磐石守卫 -> 心盾铁壁
            var p7x6 = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_013"));        // UR 雷纹玉蝉 -> 乾坤大盘 7×6

            Assert.AreEqual(LeaderArchetypeKind.ComboFury, pCombo.Kind);
            Assert.AreEqual(LeaderArchetypeKind.RainbowChase, pRainbow.Kind);
            Assert.AreEqual(LeaderArchetypeKind.MonoFirework, pMono.Kind);
            Assert.AreEqual(LeaderArchetypeKind.ShapeMaster, pShape.Kind);
            Assert.AreEqual(LeaderArchetypeKind.HeartBastion, pHeart.Kind);
            Assert.AreEqual(LeaderArchetypeKind.GrandBoard7x6, p7x6.Kind);
            Assert.IsTrue(p7x6.Enables7x6Board);
            Assert.IsFalse(pCombo.Enables7x6Board);

            // 双队长乘算：主队长 RainbowChase (4色) × 副队长 ShapeMaster (十字)
            var verdict = LeaderArchetypeEngine.EvaluateTurn(
                pRainbow, pShape, null,
                totalCombo: 8, firstElementCount: 4,
                heartMatched: true, heartCross: false,
                anySpecialShape: true, hasCrossOrVdp: true,
                hasBigMatch5Plus: true, hasRowOrVdp: false);

            Assert.IsTrue(verdict.MainTriggered);
            Assert.IsTrue(verdict.CoTriggered);
            Assert.Greater(verdict.CombinedLeaderMult, 2.3, "UR 双队长巅峰触发应提供显著协同乘算 (>2.3×)");
            Assert.IsTrue(verdict.CombinedLeaderMult <= 3.5, $"UR 双队长乘算({verdict.CombinedLeaderMult:0.##}×)应控制在合理区间防止连乘核爆");
            Assert.Greater(verdict.AutoFollowUpTrueDamage, 0, "多色追打流应产出固定真伤追击");
            Assert.Greater(verdict.ExtraDamageReduction, 0.0, "阵形宗师副队长应提供额外阵形减伤");
        }

        [Test]
        public void BattleController_7x6GrandBoard_URSubElement_AndAutoFuaKillsUndying()
        {
            // 队首放 UR 归墟玄鲸(五行追打 + 水/副木)，队尾放 UR 雷纹玉蝉(7×6 乾坤大盘 + 金/副水)
            var urTeam = new List<string> { "pet_022", "pet_002", "pet_006", "pet_008", "pet_013" };
            var ctrl = new BattleController("stage_1_5", urTeam, () => 0.99, _ => (30, 4), _db);

            Assert.IsTrue(ctrl.Use7x6Board, "含乾坤大盘队长时棋盘必须扩至 7×6");
            Assert.AreEqual(7, ctrl.BoardCols);
            Assert.AreEqual(6, ctrl.BoardRows);
            Assert.AreEqual("wood", ctrl.Team[0].SubElement, "水系 UR 应拥有木系副属性");
            Assert.AreEqual("water", ctrl.Team[4].SubElement, "金系 UR 应拥有水系副属性");
            Assert.Greater(ctrl.EnhancedOrbSpawnRate, LeaderArchetypeEngine.BaseEnhancedOrbDropRate);

            // 消除 4 色触发五行追打 + UR 副属性双打点
            var groups = new List<MatchGroup>
            {
                new MatchGroup { Orb = "water", WaveIndex = 0, EnhancedCount = 2, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
                new MatchGroup { Orb = "wood", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) } },
                new MatchGroup { Orb = "fire", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(2, 0), new BoardCell(2, 1), new BoardCell(2, 2) } },
                new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(3, 0), new BoardCell(3, 1), new BoardCell(3, 2) } },
            };

            ctrl.BeginResolve();
            var tr = ctrl.ResolveTurn(groups);
            Assert.Greater(tr.AutoFollowUpTrueDamage, 0, "4 色触发多色追打流应产出固定追打真伤");
            Assert.IsTrue(tr.Attacks.Exists(a => a.IsSubElement), "UR 灵宠应在消除副属性珠时追加副属性打击事件");
            Assert.Greater(tr.DisplayTotalMultiplier, 2.5, "总倍率展示应清晰体现连击 × 双队长乘算");
            Assert.IsTrue(tr.DisplayMultiplierBreakdown.Contains("双队长"), "拆解文案应通俗清晰标明双队长");
            Assert.IsFalse(tr.DisplayMultiplierBreakdown.Contains("狂澜"), "拆解文案严禁残留晦涩术语");

            // 挂不灭根性：常规攻击打残至 1 血后，固定追打真伤必须直接斩杀！
            ctrl.Statuses.Add(new StatusInstance { Id = "enemy_undying", Kind = "undying", Owner = "enemy", Value = 0.5, Stack = "ignoreIfPresent" });
            bool killedByNormal = ctrl.ApplyPetAttack(ctrl.Enemy.Hp + 999999);
            Assert.IsFalse(killedByNormal);
            Assert.AreEqual(1, ctrl.Enemy.Hp);

            bool killedByFua = ctrl.ApplyAutoFollowUpTrueDamage(tr.AutoFollowUpTrueDamage);
            Assert.IsTrue(killedByFua, "五行追打流真伤追击必须直接终结 1 血不灭残血");
            Assert.AreEqual(0, ctrl.Enemy.Hp);
        }

        [Test]
        public void BoardModel_7x6_Enhanced_Poison_Shroud_AndRouletteEcologyWork()
        {
            var rng = new Random(12345);
            var board = new BoardModel(() => rng.NextDouble(), cols: 7, rows: 6, enhancedSpawnRate: 0.35);
            Assert.AreEqual(7, board.Cols);
            Assert.AreEqual(6, board.Rows);
            Assert.AreEqual(0, board.FindMatches(0).Count, "7×6 初始棋盘必须零初始三连");

            // 验证自然掉落率 enhancedSpawnRate=0.35 在 7×6=42 格上实际产出强化+珠
            int initialEnh = 0;
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 7; c++)
                    if (board.IsEnhanced(r, c)) initialEnh++;
            Assert.Greater(initialEnh, 0, "enhancedSpawnRate>0 应在初始 7×6 盘面上自然产出强化+珠");

            // 1. 7 格满横排在 7×6 上判定为 RowFull，精确验证强化+珠计数
            string[] cycle = { "water", "wood", "earth", "heart" };
            for (int r = 0; r < 6; r++)
                for (int c = 0; c < 7; c++)
                {
                    board.Set(r, c, cycle[(r * 2 + c) % cycle.Length]);
                    board.SetEnhanced(r, c, false);
                }
            for (int c = 0; c < 7; c++) board.Set(5, c, "fire");
            board.SetEnhanced(5, 0, true);
            board.SetEnhanced(5, 1, true);
            var mRow7 = board.FindMatches(0);
            Assert.AreEqual(1, mRow7.Count);
            Assert.AreEqual(MatchShapeKind.RowFull, mRow7[0].Shape);
            Assert.AreEqual(2, mRow7[0].EnhancedCount, "应精确统计该组消除内含的强化+珠数");

            // 2. 暗黑盖布：触摸交换立即揭露 + 十字破暗全盘驱散
            board.SetShrouded(0, 0, true);
            board.SetShrouded(0, 1, true);
            board.SetShrouded(3, 6, true);
            Assert.IsTrue(board.IsShrouded(0, 0));
            board.Swap(0, 0, 0, 1);
            Assert.IsFalse(board.IsShrouded(0, 0), "交换过的暗黑盖布格应立刻揭露");
            Assert.IsFalse(board.IsShrouded(0, 1));
            Assert.IsTrue(board.IsShrouded(3, 6));
            var unshrouded = board.UnshroudAll();
            Assert.AreEqual(1, unshrouded.Count);
            Assert.IsFalse(board.HasShrouded());

            // 3. 轮盘旋转珠：自动按序切色，但跳过正抓起格与封印格
            board.Set(2, 2, "metal");
            board.SetRoulette(2, 2, true);
            board.Set(2, 3, "wood");
            board.SetRoulette(2, 3, true);
            board.Seal(2, 3);
            var changed = board.TickRoulette(excludeR: -1, excludeC: -1);
            Assert.AreEqual(1, changed.Count, "轮盘切色必须跳过被封印格");
            Assert.AreEqual("wood", board.Get(2, 2), "metal 轮盘下一步应切为 wood");
            Assert.AreEqual("wood", board.Get(2, 3), "封印格颜色保持冻结");

            // 排除抓起格 (2,2)
            var skipped = board.TickRoulette(excludeR: 2, excludeC: 2);
            Assert.AreEqual(0, skipped.Count, "被玩家抓起的轮盘珠在抓取期间应暂停变色");

            // 4. 毒珠生成与反噬结算
            var ctrl = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);
            int hpBefore = ctrl.HeroHp;
            var poisonGroup = new MatchGroup
            {
                Orb = "poison",
                WaveIndex = 0,
                Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3) },
            };
            ctrl.BeginResolve();
            var trPoison = ctrl.ResolveTurn(new[] { poisonGroup });
            Assert.AreEqual(0, trPoison.Attacks.Count, "毒珠不得触发己方宠物攻击");
            Assert.Greater(trPoison.PoisonSelfDamage, 0, "消除 4 颗毒珠应计算反噬自伤");
            var pHit = ctrl.ApplyPoisonSelfDamage(trPoison.PoisonSelfDamage);
            Assert.AreEqual(hpBefore - pHit.damage, ctrl.HeroHp);
        }

        [Test]
        public void BattleController_EnhancedOrbsBoostDamage_AndPetRollingAtkMonotonic()
        {
            var ctrlPlain = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);
            var ctrlEnh = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);

            var plainFire = new MatchGroup { Orb = "fire", WaveIndex = 0, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } };
            var enhFire = new MatchGroup { Orb = "fire", WaveIndex = 0, EnhancedCount = 3, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } };

            ctrlPlain.BeginResolve();
            var rPlain = ctrlPlain.ResolveTurn(new[] { plainFire });
            ctrlEnh.BeginResolve();
            var rEnh = ctrlEnh.ResolveTurn(new[] { enhFire });

            Assert.Greater(rEnh.Attacks[0].Damage, (int)(rPlain.Attacks[0].Damage * 1.25), "3 颗强化+珠应带来 +30% 真实增伤");

            // PAD 宠栏实伤滚涨必须随连击递增严格单调上升
            var g1 = new List<MatchGroup> { plainFire };
            var g2 = new List<MatchGroup> { plainFire, new MatchGroup { Orb = "water", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) } } };
            var g3 = new List<MatchGroup>(g2) { enhFire };

            var (atk1, _) = ctrlPlain.EstimatePetRollingAttack(3, g1, 1); // pet_007 火宠在槽位 3
            var (atk2, _) = ctrlPlain.EstimatePetRollingAttack(3, g2, 2);
            var (atk3, _) = ctrlPlain.EstimatePetRollingAttack(3, g3, 3);
            Assert.Greater(atk1, 0);
            Assert.Greater(atk2, atk1, "连击增加时宠栏实时攻击力必须跃升");
            Assert.Greater(atk3, atk2, "再消一组强化火珠时宠栏实时攻击力必须二次暴涨");
            Assert.AreEqual("12.4万", LeaderArchetypeEngine.FormatPadAttackPower(124000));
            Assert.AreEqual("68,400", LeaderArchetypeEngine.FormatPadAttackPower(68400));
        }

        [Test]
        public void MultiplierChips_DualLeaderPeak_SetCoLeader_AndThreeStarSweep_AllDeterministic()
        {
            // 1. 翼冠倍率微胶囊结构校验：主/副队长双筹码 + 形状筹码 + 「灵耀+40%」（绝不出现旧「+珠」迷惑文案）
            var mainProfile = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_002")); // 极连流
            var coProfile = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_004"));   // 心盾流
            var verdict = new DualLeaderTurnVerdict
            {
                MainTriggered = true,
                CoTriggered = true,
                MainLeaderMult = 2.2,
                CoLeaderMult = 1.8,
                CombinedLeaderMult = 3.96,
            };
            var chips = LeaderArchetypeEngine.BuildMultiplierChips(
                comboTotalMult: 2.5,
                leaderVerdict: verdict,
                mainProfile: mainProfile,
                coProfile: coProfile,
                bestShape: MatchShapeKind.Cross5,
                bestShapeMult: 1.65,
                totalEnhancedOrbs: 2,
                rowCount: 0);

            Assert.AreEqual(4, chips.Count, "最多展示 4 枚精简分色筹码");
            Assert.AreEqual("main", chips[0].Kind);
            Assert.IsTrue(chips[0].Label.StartsWith("主·"), "主队长筹码应明确标注主前缀");
            Assert.AreEqual("co", chips[1].Kind);
            Assert.IsTrue(chips[1].Label.StartsWith("副·"), "副队长筹码应明确标注副前缀");
            Assert.AreEqual("shape", chips[2].Kind);
            Assert.AreEqual("star", chips[3].Kind);
            Assert.AreEqual("灵耀+20%", chips[3].Label, "灵耀珠筹码必须使用「灵耀+XX%」清晰表达");
            for (int i = 0; i < chips.Count; i++)
            {
                Assert.IsFalse(chips[i].Label.Contains("+珠"), "严禁保留令玩家费解的旧「+珠」字样");
            }

            double peak = LeaderArchetypeEngine.EstimateDualLeaderPeakMultiplier(mainProfile, coProfile);
            Assert.Greater(peak, 2.0, "主副双队长流派乘算峰值倍率应大于 2.0x");

            // 2. PlayerData.SetCoLeader：将任意已拥有灵宠设为末槽副队长且不改动 0 号主队长
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            string mainBefore = pd.Team[0];
            string midPet = pd.Team[2];
            Assert.IsTrue(pd.SetCoLeader(midPet));
            Assert.AreEqual(mainBefore, pd.Team[0], "设为副队长不得改动主队长槽位");
            Assert.AreEqual(midPet, pd.Team[pd.Team.Count - 1], "目标灵宠应进入末槽（副队长位）");

            // 3. PlayerData.SweepStage：未三星拦截、体力不足拦截、三星满体精确发奖并扣体力
            var stage = _db.GetStage("stage_1_1");
            Assert.IsNotNull(stage);
            var blockedStar = pd.SweepStage(stage);
            Assert.IsFalse(blockedStar.Success);
            Assert.AreEqual("not_3_star", blockedStar.FailReason, "未达 3 星严禁扫荡");

            pd.Raw.Stars[stage.Id] = 3;
            pd.Raw.Stamina.Value = 0;
            var blockedStam = pd.SweepStage(stage);
            Assert.IsFalse(blockedStam.Success);
            Assert.AreEqual("no_stamina", blockedStam.FailReason, "体力不足严禁扫荡");

            pd.Raw.Stamina.Value = 80;
            int coinsBefore = pd.Coins;
            int expBefore = pd.Exp;
            int stamBefore = pd.Stamina;
            var okSweep = pd.SweepStage(stage);
            Assert.IsTrue(okSweep.Success, "3 星且体力充足应成功一键扫荡");
            Assert.Greater(okSweep.StaminaCost, 0);
            Assert.AreEqual(stamBefore - okSweep.StaminaCost, pd.Stamina, "扫荡应精确扣除对应关卡体力");
            Assert.Greater(okSweep.Coins, 0);
            Assert.Greater(okSweep.Exp, 0);
            Assert.AreEqual(coinsBefore + okSweep.Coins, pd.Coins);
            Assert.AreEqual(expBefore + okSweep.Exp, pd.Exp);
        }

        [Test]
        public void MultiTargetWave_LockTarget_MassAttackAoE_AndEnhancedChargeSynergy()
        {
            // 1. 第 3 章普通双波关（stage_3_1）Wave 0 应编排 3 怪错峰战术阵列；首领关（stage_2_8）保持单首领
            var squadCtrl = new BattleController("stage_3_1", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            Assert.IsTrue(squadCtrl.IsMultiEnemyWave, "第 2 章起普通关第 1 波应启用多目标战术阵列");
            Assert.AreEqual(3, squadCtrl.Enemies.Count, "3-1 第 1 波应生成 3 只错峰倒计时敌怪");
            Assert.AreEqual(1, squadCtrl.Enemies[1].AttackCountdown, "急袭侧翼怪应以 1 回合紧迫倒计时制造锁敌决策张力");

            var bossCtrl = new BattleController("stage_2_8", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            Assert.IsFalse(bossCtrl.IsMultiEnemyWave, "首领关应保持单体首领聚焦体验");
            Assert.AreEqual(1, bossCtrl.Enemies.Count);

            // 2. 点击切换锁敌至 1 号急袭怪，单体 3 消仅打击被锁定目标且击杀后自动换靶
            Assert.IsTrue(squadCtrl.SelectTargetEnemy(1));
            Assert.AreEqual(1, squadCtrl.TargetEnemyIndex);
            int hp0Before = squadCtrl.Enemies[0].Hp;
            int hp2Before = squadCtrl.Enemies[2].Hp;
            var singleHits = squadCtrl.ApplyPetAttackWithTargets(squadCtrl.Enemies[1].Hp + 50, isMassAttack: false);
            Assert.AreEqual(1, singleHits.Count, "单体攻击应仅命中锁定的 1 只敌怪");
            Assert.AreEqual(1, singleHits[0].EnemyIndex);
            Assert.IsTrue(singleHits[0].Killed);
            Assert.AreEqual(hp0Before, squadCtrl.Enemies[0].Hp, "未锁定目标不受单体伤害");
            Assert.AreEqual(hp2Before, squadCtrl.Enemies[2].Hp);
            Assert.IsTrue(squadCtrl.TargetEnemyIndex != 1, "锁定目标阵亡后应自动切靶至其余存活怪");

            // 3. 5+ 消全体群攻：ResolveTurn 标记 IsMassAttack=true，命中全部剩余存活敌怪！
            var fiveFire = new MatchGroup
            {
                Orb = "fire",
                WaveIndex = 0,
                EnhancedCount = 2,
                Cells = new List<BoardCell>
                {
                    new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3), new BoardCell(0, 4)
                },
            };
            squadCtrl.BeginResolve();
            var tr = squadCtrl.ResolveTurn(new[] { fiveFire });
            Assert.Greater(tr.Attacks.Count, 0);
            Assert.IsTrue(tr.Attacks[0].IsMassAttack, "5 颗及以上消除必须激活全体群攻标记");

            int aliveBeforeMass = squadCtrl.AliveEnemyCount;
            Assert.AreEqual(2, aliveBeforeMass);
            var aoeHits = squadCtrl.ApplyPetAttackWithTargets(50, isMassAttack: true);
            Assert.AreEqual(2, aoeHits.Count, "全体群攻必须同时命中场上全部 2 只存活敌怪");

            // 4. 灵耀增伤珠充能协同加速：含 2 颗同色灵耀珠的消除应比普通珠多 +6 充能
            var cPlain = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);
            var cEnh = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (20, 3), _db);
            var gPlain = new MatchGroup { Orb = "fire", WaveIndex = 0, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } };
            var gEnh = new MatchGroup { Orb = "fire", WaveIndex = 0, EnhancedCount = 2, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } };
            cPlain.BeginResolve();
            cPlain.ResolveTurn(new[] { gPlain });
            cEnh.BeginResolve();
            cEnh.ResolveTurn(new[] { gEnh });
            // pet_007 (fire) is at slot 3 in default team
            Assert.AreEqual(cPlain.Team[3].Charge + 6, cEnh.Team[3].Charge, "2 颗同色灵耀珠应额外带来 +6 技能充能加速");
        }
    }
}
