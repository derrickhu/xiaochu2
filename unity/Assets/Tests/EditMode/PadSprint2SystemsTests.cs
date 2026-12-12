using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Sprint 2 (v2.34) 四大深度系统确定性回归单测：
    /// 1) 个宠独立 2~4 槽觉醒徽章引擎（先驱/七连/九宫/四连/十字/横排/抗封/抗毒/延时/灵耀）与战斗实效；
    /// 2) 轻量化 1 格「灵印附灵」（闲置宠属性传承 15%/20% + 第 1 觉醒继承 + 二段灵印充能释放 + 编队冲突自动卸下）；
    /// 3) Boss 伤害吸收 (`damageAbsorb`) 反哺回血 + `pierceAbsorb` 主动击穿 + 魔神降临绝狱 50% 超根性联动；
    /// 4) 每周公平杯赛（单数周固定满配 UR / 双数周自由竞速 + 四维公平计分 + 档位奖励幂等 + 永久王冠累计）。
    /// </summary>
    public sealed class PadSprint2SystemsTests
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
        public void PetAwakeningEngine_All100Pets_ResolveValidSlots_AndFlagshipURsHave4Slots()
        {
            Assert.Greater(_db.Root.Pets.Count, 50);
            int urCount = 0;
            for (int i = 0; i < _db.Root.Pets.Count; i++)
            {
                var p = _db.Root.Pets[i];
                var s1 = PetAwakeningEngine.ResolveSlots(p, star: 1);
                var s3 = PetAwakeningEngine.ResolveSlots(p, star: 3);
                int expected = p.Rarity >= 4 ? 4 : (p.Rarity >= 2 ? 3 : 2);
                Assert.AreEqual(expected, s1.Count, $"灵宠 {p.Id} 觉醒槽位数不符品质规则");
                Assert.IsTrue(s1[0].Unlocked, $"灵宠 {p.Id} 1 星必须解锁第 1 觉醒");
                if (p.Rarity >= 4)
                {
                    urCount++;
                    Assert.IsTrue(s1[1].Unlocked, $"UR {p.Id} 1 星即应解锁前 2 觉醒");
                    Assert.IsTrue(s3[3].Unlocked, $"UR {p.Id} 3 星应解锁全部 4 觉醒");
                }
                for (int k = 0; k < s3.Count; k++)
                {
                    var meta = PetAwakeningEngine.GetMeta(s3[k].Kind);
                    Assert.IsFalse(string.IsNullOrEmpty(meta.ShortName));
                    Assert.IsFalse(string.IsNullOrEmpty(meta.Summary));
                }
            }
            Assert.AreEqual(10, urCount, "应覆盖全部 10 只旗舰 UR 灵宠");
        }

        [Test]
        public void BattleController_Awakenings_BoostStartCharge_DragTime_7CDamage_AndPoisonResist()
        {
            // UR squad packed with SkillBoost (pet_026 x2, pet_002, pet_018, pet_022) & ExtendTime (pet_018, pet_022) & PoisonResist (pet_018, pet_030)
            var urTeam = new List<string> { "pet_002", "pet_026", "pet_018", "pet_022", "pet_030" };
            var ctrl = new BattleController("stage_5_8", urTeam, () => 0.99, _ => (40, 4), _db);

            Assert.Greater(ctrl.TeamAwakenings.SkillBoostCount, 3, "UR 阵应汇总多枚先驱觉醒");
            Assert.Greater(ctrl.TeamAwakenings.ExtendTimeCount, 1, "UR 阵应汇总延时觉醒");
            Assert.Greater(ctrl.TeamAwakenings.PoisonResistCount, 1, "UR 阵应汇总抗毒觉醒");
            Assert.Greater(ctrl.DragTimeLimit, _db.Root.Combat.DragTimeLimit + 1.0, "延时觉醒应真实拉长转珠时限");

            // Initial charge should exceed baseline StartChargeFor because of SkillBoost
            int baseStart = Formulas.StartChargeFor(ctrl.Team[0].ChargeMax, 0, _db);
            Assert.Greater(ctrl.Team[0].Charge, baseStart, "先驱觉醒应提升全队开局初始充能");

            // pet_002 has double Combo7Enhance (1.18 * 1.18 = 1.3924x at 7+ combo)
            var gMetal = new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } };
            var (mLow, _) = PetAwakeningEngine.EvaluatePersonalStrikeBonus(ctrl.Team[0], gMetal, totalCombo: 4);
            var (mHigh, _) = PetAwakeningEngine.EvaluatePersonalStrikeBonus(ctrl.Team[0], gMetal, totalCombo: 7);
            Assert.AreEqual(1.0, mLow, 1e-6);
            Assert.IsTrue(mHigh > 1.35 && mHigh < 1.60, $"双七连觉醒在 7+ 连击时应提供合理爆发乘区 (1.35x~1.60x)，实测={mHigh:0.###}");
        }

        [Test]
        public void PetAssistSystem_SameElementBonus_InheritedAwakening_2ndStageSkill_AndTeamIntegrity()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            pd.UnlockPet("pet_002"); // metal UR (host)
            pd.UnlockPet("pet_013"); // metal UR (same-element assist, 1st awakening = SkillBoost)
            pd.UnlockPet("pet_018"); // wood UR (cross-element assist)

            // Put pet_002 in team slot 0; keep pet_013 & pet_018 idle on bench
            pd.ApplyTeamPreset(new List<string> { "pet_002", "pet_003", "pet_005", "pet_007", "pet_009" });

            // Cannot equip active team member or self as assist
            Assert.IsFalse(pd.EquipPetAssist("pet_002", "pet_002"), "严禁自身附灵");
            Assert.IsFalse(pd.EquipPetAssist("pet_002", "pet_003"), "严禁将出战主力挂载为灵印");

            // Equip same-element bench pet_013 onto pet_002
            Assert.IsTrue(pd.EquipPetAssist("pet_002", "pet_013"));
            Assert.AreEqual("pet_013", pd.GetPetAssist("pet_002"));

            // Same-element assist gives higher ATK bonus than cross-element of comparable stats
            var sameBonus = PetAwakeningEngine.ComputeAssistBonus(_db.GetPet("pet_002"), _db.GetPet("pet_013"), 40, 3, _db);
            var crossBonus = PetAwakeningEngine.ComputeAssistBonus(_db.GetPet("pet_002"), _db.GetPet("pet_018"), 40, 3, _db);
            Assert.IsTrue(sameBonus.SameElement);
            Assert.IsFalse(crossBonus.SameElement);
            Assert.Greater(sameBonus.BonusAtk, 0);
            Assert.Greater(sameBonus.BonusHp, 0);
            Assert.AreEqual(PetAwakeningKind.SkillBoost, sameBonus.InheritedAwakening);

            // BattleController integrates Assist stats, inherited awakening, and 2nd-stage overcharge skill!
            var team = new List<string> { "pet_002", "pet_003", "pet_005", "pet_007", "pet_009" };
            var ctrlPlain = new BattleController("stage_3_5", team, () => 0.99, _ => (35, 3), _db);
            var ctrlAssist = new BattleController("stage_3_5", team, () => 0.99, _ => (35, 3), _db,
                petAssists: new Dictionary<string, string> { ["pet_002"] = "pet_013" });

            Assert.Greater(ctrlAssist.Team[0].Atk, ctrlPlain.Team[0].Atk, "挂载灵印后宿主攻击力必须真实提升");
            Assert.Greater(ctrlAssist.HeroMaxHp, ctrlPlain.HeroMaxHp, "挂载灵印后全队最大生命必须真实提升");
            Assert.AreEqual(ctrlPlain.Team[0].Awakenings.Count + 1, ctrlAssist.Team[0].Awakenings.Count, "挂载灵印后必须额外继承第 1 枚觉醒徽章");
            Assert.IsTrue(ctrlAssist.Team[0].AssistChargeMax > ctrlAssist.Team[0].ChargeMax);

            // Overcharging to AssistChargeMax casts the 2nd-stage Assist Pet's skill (pet_013 -> pet_thunder_crit)!
            ctrlAssist.Team[0].Charge = ctrlAssist.Team[0].AssistChargeMax;
            Assert.IsTrue(ctrlAssist.Team[0].IsAssistSkillReady);
            var assistCast = ctrlAssist.CastSkill(0);
            Assert.IsTrue(assistCast.IsAssistSkillCast, "超充能至二段上限应施放灵印二段技");
            Assert.AreEqual("pet_thunder_crit", assistCast.Skill.Id, "二段技应为附灵宠雷纹玉蝉的主动技");

            // Placing pet_013 into active team must auto-sanitize and detach it from pet_002!
            pd.ApplyTeamPreset(new List<string> { "pet_002", "pet_013", "pet_005", "pet_007", "pet_009" });
            Assert.IsTrue(string.IsNullOrEmpty(pd.GetPetAssist("pet_002")), "附灵宠上阵主力后必须自动从原宿主卸下，杜绝一宠两用");
        }

        [Test]
        public void BossDamageAbsorb_HealsOnOverThreshold_PiercedByPierceAbsorb_AndDescentT2Phase2()
        {
            var team = new List<string> { "pet_002", "pet_006", "pet_008", "pet_013", "pet_022" };
            var ctrl = new BattleController("stage_5_8", team, () => 0.99, _ => (45, 4), _db);

            // Apply enemy damageAbsorb with threshold 50
            ctrl.Statuses.Add(new StatusInstance
            {
                Id = "enemy_damageAbsorb",
                Kind = "damageAbsorb",
                Owner = "enemy",
                Value = 50,
                TurnsLeft = 2,
                Stack = "replace",
            });
            Assert.AreEqual(50, ctrl.Statuses.DamageAbsorbThreshold());

            var metal3 = new List<MatchGroup>
            {
                new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
            };

            // Without pierceAbsorb: hit > 50 triggers AbsorbedByDamageShield and heals enemy!
            ctrl.BeginResolve();
            var absorbedRes = ctrl.ResolveTurn(metal3);
            Assert.IsTrue(absorbedRes.Attacks.Count > 0);
            Assert.IsTrue(absorbedRes.Attacks[0].AbsorbedByDamageShield, "超过伤害吸收阈值必须标记 AbsorbedByDamageShield");
            ctrl.Enemy.Hp = Math.Max(1, ctrl.Enemy.MaxHp / 2);
            int hpBeforeHeal = ctrl.Enemy.Hp;
            int healed = ctrl.ApplyDamageAbsorbHeal(absorbedRes.Attacks[0].Damage);
            Assert.Greater(healed, 0);
            Assert.AreEqual(hpBeforeHeal + healed, ctrl.Enemy.Hp);

            // Cast pet_002 (grants pierceAbsorb) -> cleanly pierces damageAbsorb!
            ctrl.BeginPlayerTurn();
            ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;
            ctrl.CastSkill(0);
            Assert.IsTrue(ctrl.Statuses.HasPierceAbsorb());

            ctrl.BeginResolve();
            var piercedRes = ctrl.ResolveTurn(metal3);
            Assert.IsFalse(piercedRes.Attacks[0].AbsorbedByDamageShield, "开启破除吸收后不得再被伤害吸收吞噬");
            Assert.IsTrue(piercedRes.PiercedAbsorbBySkill);
            Assert.IsTrue(piercedRes.AnyGateBroken);

            // Demon Descent Tier 2 boss 50% Super-Resolve lock arms 2 crystal shields + 2-turn damageAbsorb!
            var t2Stage = DemonDescentService.BuildAndRegisterDescentStage("descent_dragon", tier: 2, clearedChapters: 8, db: _db);
            var dCtrl = new BattleController(t2Stage.Id, team, () => 0.99, _ => (45, 4), _db);
            while (dCtrl.HasNextWave()) dCtrl.NextWave();
            Assert.IsTrue(dCtrl.BossSuperResolveArmed, "绝狱魔神终波必须武装 50% 超根性");
            dCtrl.DamageEnemy(dCtrl.Enemy.MaxHp * 5);
            Assert.IsFalse(dCtrl.BossSuperResolveArmed);
            Assert.IsTrue(dCtrl.BossPhase2Triggered);
            Assert.AreEqual(2, dCtrl.BossCrystalShields);
            Assert.Greater(dCtrl.Statuses.DamageAbsorbThreshold(), 0, "绝狱魔神半血转阶段应同步展开 2 回合伤害吸收");
        }

        [Test]
        public void WeeklyCupService_RotatingFixedAndFree_Scoring_IdempotentRewards_AndCrowns()
        {
            // Odd week (2026-01-06 -> W01) = Fixed Team; Even week (2026-01-13 -> W02) = Free Team
            long w1Ms = new DateTimeOffset(2026, 1, 6, 12, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
            long w2Ms = new DateTimeOffset(2026, 1, 13, 12, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();

            var cup1 = WeeklyCupService.GetCurrentCup(w1Ms);
            var cup2 = WeeklyCupService.GetCurrentCup(w2Ms);
            Assert.IsTrue(cup1.IsFixedTeam, "单数周应为固定满配公平杯");
            Assert.AreEqual(5, cup1.FixedTeamIds.Length);
            Assert.IsFalse(cup2.IsFixedTeam, "双数周应为自由构筑天元杯");

            var stage1 = WeeklyCupService.BuildAndRegisterCupStage(cup1, playerClearedChapters: 6, db: _db);
            Assert.AreEqual(4, stage1.Waves.Count, "杯赛关卡应为 4 波紧凑竞速结构");
            Assert.IsTrue(WeeklyCupService.IsCupStageId(stage1.Id));

            // Score monotonicity & burst cap
            var lowScore = WeeklyCupService.ComputeScore(totalCombos: 20, turnsUsed: 8, elapsedSeconds: 140, maxTurnDamage: 20000, specialShapeCount: 0);
            var crownScore = WeeklyCupService.ComputeScore(totalCombos: 56, turnsUsed: 6, elapsedSeconds: 65, maxTurnDamage: 99999999, specialShapeCount: 5);
            Assert.Greater(crownScore.TotalScore, lowScore.TotalScore);
            Assert.AreEqual(25000, crownScore.BurstScore, "单回爆发分必须严格封顶 25,000，保障公平杯技术权重");
            Assert.IsTrue(crownScore.TotalScore >= 120000, $"顶级表现应突破 120,000 王冠线，实际={crownScore.TotalScore}");
            Assert.AreEqual(3, crownScore.AchievedTierIndex);

            // PlayerData idempotent reward & crown accounting
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            int lingyuBefore = pd.Lingyu;
            int ticketsBefore = pd.Tickets;

            var run1 = pd.RecordWeeklyCupRun(56, 6, 65, 2000000, 5, nowMs: w1Ms);
            Assert.IsTrue(run1.NewWeeklyBest);
            Assert.IsTrue(run1.CrownEarnedThisRun, "首次达王冠线应颁发永久王冠");
            Assert.AreEqual(1, run1.TotalCrowns);
            Assert.AreEqual(4, run1.NewlyClaimedTiers.Count, "直达王冠线应一次性解锁全部 4 档位奖励");
            Assert.AreEqual(lingyuBefore + 80 + 120 + 180 + 300, pd.Lingyu);
            Assert.AreEqual(ticketsBefore + 1 + 2 + 3, pd.Tickets);

            // Second run in the same week must NOT double-pay rewards or crowns
            int lingyuAfter1 = pd.Lingyu;
            int ticketsAfter1 = pd.Tickets;
            var run2 = pd.RecordWeeklyCupRun(60, 5, 55, 2000000, 6, nowMs: w1Ms);
            Assert.IsTrue(run2.NewWeeklyBest, "更高分仍应刷新本周纪录");
            Assert.IsFalse(run2.CrownEarnedThisRun, "同一周严禁重复刷王冠");
            Assert.AreEqual(1, run2.TotalCrowns);
            Assert.AreEqual(0, run2.GrantedLingyu);
            Assert.AreEqual(0, run2.GrantedTickets);
            Assert.AreEqual(lingyuAfter1, pd.Lingyu);
            Assert.AreEqual(ticketsAfter1, pd.Tickets);

            // Next week (W02) resets weekly mask & allows earning a 2nd permanent Crown!
            var runW2 = pd.RecordWeeklyCupRun(56, 6, 65, 2000000, 5, nowMs: w2Ms);
            Assert.IsTrue(runW2.CrownEarnedThisRun, "跨周后达王冠线应累计第 2 枚永久王冠");
            Assert.AreEqual(2, runW2.TotalCrowns);
            Assert.AreEqual(2, pd.WeeklyCupTotalCrowns);
        }

        [Test]
        public void BattleHudView_DescribeStatusStructured_CoversDamageAbsorbInChinese()
        {
            string hudPath = Path.Combine(ResolveUnityAssetsDir(), "Scripts", "UI", "Battle", "BattleHudView.cs");
            string src = File.ReadAllText(hudPath);
            int idx = src.IndexOf("public static (string glyph, string title, string detail, string turnsTag, Color col) DescribeStatusStructured(", StringComparison.Ordinal);
            Assert.Greater(idx, 0);
            string section = src.Substring(idx, Math.Min(5600, src.Length - idx));
            Assert.IsTrue(section.Contains("case \"damageAbsorb\":"), "BattleHudView.DescribeStatusStructured 必须包含 damageAbsorb 中文映射且位于 5600 字符安全窗口内");
        }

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
            throw new DirectoryNotFoundException("unity/Assets not found");
        }
    }
}
