using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// v2.33 对标 2026 智龙迷城（PAD）六大技能生态 + 10 大旗舰 UR 灵魂重做 + 5 只短冷循环 SSR + 队长加连 确定性回归单测。
    /// 兼容 Headless NUnit 零 Unity 依赖直跑与 Unity EditMode。
    /// </summary>
    public sealed class PadSkillEcosystemTests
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
        public void BoardWash_2Color_3Color_6Color_GuaranteesMinimum3Each_AndUnlocksBoard()
        {
            var rng = new Random(2026);
            var board = new BoardModel(() => rng.NextDouble(), cols: 6, rows: 5);
            board.Seal(0, 0);
            board.Seal(2, 3);
            board.SetShrouded(1, 1, true);

            // 1. 2-color firework wash (earth + heart) with unlock & unshroud
            var touched2 = board.BoardWash(new[] { "earth", "heart" }, unlockFirst: true, unshroudFirst: true);
            Assert.AreEqual(30, touched2.Count, "解锁后 6×5 全盘 30 格应全部参与洗阵");
            Assert.IsFalse(board.HasLocked(), "unlockFirst 必须先解除全部封印珠");
            Assert.IsFalse(board.HasShrouded(), "unshroudFirst 必须先驱散暗幕");
            var cnt2 = CountColors(board);
            Assert.AreEqual(2, cnt2.Count, "二色阵盘面应且仅应包含 2 种颜色");
            Assert.IsTrue(cnt2["earth"] >= 10 && cnt2["heart"] >= 10, "二色阵必须均衡分配，避免单色断珠");

            // 2. 3-color tricolor wash on 7x6 board
            var board7x6 = new BoardModel(() => rng.NextDouble(), cols: 7, rows: 6);
            var touched3 = board7x6.BoardWash(new[] { "water", "wood", "heart" }, unlockFirst: true);
            Assert.AreEqual(42, touched3.Count);
            var cnt3 = CountColors(board7x6);
            Assert.AreEqual(3, cnt3.Count);
            Assert.IsTrue(cnt3["water"] >= 12 && cnt3["wood"] >= 12 && cnt3["heart"] >= 12, "7×6 三色阵各色应均衡 >=12");

            // 3. 6-color rainbow wash guarantees >=3 of every color
            var touched6 = board.BoardWash(new[] { "metal", "wood", "water", "fire", "earth", "heart" }, unlockFirst: true);
            Assert.AreEqual(30, touched6.Count);
            var cnt6 = CountColors(board);
            Assert.AreEqual(6, cnt6.Count, "六色阵必须涵盖全部五行+心");
            foreach (var kv in cnt6)
            {
                Assert.IsTrue(kv.Value >= 3, $"六色阵颜色 {kv.Key} 不得少于 3 颗，实际={kv.Value}");
            }
        }

        [Test]
        public void FixedShapeGenerators_Vdp3x3_Cross5_BottomRow_Dual_ProduceExactShapes()
        {
            var rng = new Random(777);

            // 1. VDP 3x3 solid metal box -> FindMatches must classify VdpBox3x3
            var bVdp = new BoardModel(() => rng.NextDouble(), cols: 6, rows: 5);
            var vdpCells = bVdp.ConvertVdp3x3("metal", unlockFirst: true);
            Assert.AreEqual(9, vdpCells.Count);
            var vdpMatches = bVdp.FindMatches(0);
            Assert.IsTrue(vdpMatches.Exists(g => g.Orb == "metal" && g.Shape == MatchShapeKind.VdpBox3x3),
                "ConvertVdp3x3 必须直接产出可识别的九宫格 3×3 消除组");

            // 2. Pure 5-orb Heart Cross5 + 5 earth orbs -> FindMatches must classify Cross5 for heart
            var bCross = new BoardModel(() => rng.NextDouble(), cols: 6, rows: 5);
            bCross.ConvertShapeCross5("heart", fillerOrb: "earth", extraCount: 5, extraOrb: "earth", unlockFirst: true);
            var crossMatches = bCross.FindMatches(0);
            Assert.IsTrue(crossMatches.Exists(g => g.Orb == "heart" && g.Shape == MatchShapeKind.Cross5 && g.Cells.Count == 5),
                "ConvertShapeCross5 必须生成精准 5 珠十字心（无外围同色黏连）");

            // 3. Bottom Row Fire + 3 Hearts in upper rows -> FindMatches must classify RowFull for fire
            var bRow = new BoardModel(() => rng.NextDouble(), cols: 6, rows: 5);
            FillUniform(bRow, "water");
            bRow.ConvertBottomRow("fire", extraHeartCount: 3, unlockFirst: true);
            for (int c = 0; c < 6; c++) Assert.AreEqual("fire", bRow.Get(4, c), "最底行全部 6 格必须为火珠");
            int upperHearts = 0;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 6; c++)
                    if (bRow.Get(r, c) == "heart") upperHearts++;
            Assert.AreEqual(3, upperHearts, "上方安全区应精准生成 3 颗心珠且不覆盖底排");
            var rowMatches = bRow.FindMatches(0);
            Assert.IsTrue(rowMatches.Exists(g => g.Orb == "fire" && g.Shape == MatchShapeKind.RowFull),
                "最底整排火珠必须触发 RowFull 横排判定");

            // 4. Dual non-clobbering generator (5 fire + 3 heart)
            var bDual = new BoardModel(() => rng.NextDouble(), cols: 6, rows: 5);
            FillUniform(bDual, "wood");
            bDual.ConvertDual("fire", count: 5, heartCount: 3, unlockFirst: true);
            var cntDual = CountColors(bDual);
            Assert.AreEqual(5, cntDual["fire"], "双色生成应精准产出 5 颗火珠");
            Assert.AreEqual(3, cntDual["heart"], "双色生成应精准产出 3 颗心珠且零互踩");
        }

        [Test]
        public void ComboAdd_ActiveAndLeader_BreaksComboGate_AndSurgesMultiplier()
        {
            // Team: pet_006 (玄冰龙皇, ShapeMaster +2C peak, skill=+3C) + starters
            var team = new List<string> { "pet_006", "pet_002", "pet_008", "pet_013", "pet_001" };
            var ctrl = new BattleController("stage_1_5", team, () => 0.99, _ => (30, 4), _db);

            // Apply enemy comboGate requiring 6 combos
            ctrl.Statuses.Add(new StatusInstance
            {
                Id = "enemy_comboGate",
                Kind = "comboGate",
                Owner = "enemy",
                Value = 6,
                TurnsLeft = 3,
                Stack = "replace",
            });

            var threeGroups = new List<MatchGroup>
            {
                new MatchGroup { Orb = "water", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
                new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(1, 0), new BoardCell(1, 1), new BoardCell(1, 2) } },
                new MatchGroup { Orb = "fire", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(2, 0), new BoardCell(2, 1), new BoardCell(2, 2) } },
            };

            // Without active +3C, 3 matches fail 6-combo gate
            ctrl.BeginResolve();
            var blocked = ctrl.ResolveTurn(threeGroups);
            Assert.IsTrue(blocked.GateUnmet.Count > 0, "未开加连时 3 连应被 6 连盾拦截");

            // Cast pet_006 active skill -> adds +3C buff!
            ctrl.BeginPlayerTurn();
            ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;
            var castRes = ctrl.CastSkill(0);
            Assert.IsTrue(castRes.StatusEvents.Exists(e => e.Status == "comboAdd" && (int)e.Value == 3),
                "玄冰龙皇主动技应附加 +3 连击状态");
            Assert.AreEqual(3, ctrl.Statuses.BonusComboFromBuffs());

            // Live preview reflects +3C immediately
            var prev = ctrl.EstimateLiveMultiplierPreview(threeGroups);
            Assert.IsTrue(prev.BonusCombo >= 3, "实时倍率预览应同步计入主动 +3 连击");
            Assert.IsTrue(prev.Combo >= 6, "3 消 + 3 加连应实时显示 >=6 连");

            // ResolveTurn now breaks the 6-combo gate cleanly!
            ctrl.BeginResolve();
            var broken = ctrl.ResolveTurn(threeGroups);
            Assert.AreEqual(0, broken.GateUnmet.Count, "开 +3 连后 3+3=6 连必须成功击穿 6 连盾");
            Assert.IsTrue(broken.AnyGateBroken, "击穿连击盾必须标记 AnyGateBroken");
            Assert.IsTrue(broken.Combo >= 6);
            Assert.Greater(broken.ComboMul, blocked.ComboMul, "加连后的连击倍率必须显著高于加连前");
        }

        [Test]
        public void ActivePierce_VoidAndAbsorb_BypassEnemyGates()
        {
            var team = new List<string> { "pet_002", "pet_006", "pet_008", "pet_013", "pet_022" };
            var ctrl = new BattleController("stage_5_8", team, () => 0.99, _ => (40, 4), _db);

            // Give enemy both metal elementAbsorb (0.2x) AND very low damageVoid threshold (50)
            ctrl.Statuses.Add(new StatusInstance
            {
                Id = "enemy_elementAbsorb",
                Kind = "elementAbsorb",
                Owner = "enemy",
                Element = "metal",
                Value = 0.2,
                TurnsLeft = 3,
                Stack = "replace",
            });
            ctrl.Statuses.Add(new StatusInstance
            {
                Id = "enemy_damageVoid",
                Kind = "damageVoid",
                Owner = "enemy",
                Value = 50,
                TurnsLeft = 3,
                Stack = "replace",
            });

            var metal3 = new List<MatchGroup>
            {
                new MatchGroup { Orb = "metal", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
            };

            // Baseline without pierce: voided & absorbed!
            ctrl.BeginResolve();
            var baseline = ctrl.ResolveTurn(metal3);
            Assert.IsTrue(baseline.Attacks.Count > 0);
            Assert.IsTrue(baseline.Attacks[0].Voided, "未开贯通时 3 珠金属攻击超阈值应被伤害无效盾吞没");

            // Cast pet_002 (锋芒剑姬: 4 hits + pierceVoid + pierceAbsorb + 4 metal orbs)
            ctrl.BeginPlayerTurn();
            ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;
            var castRes = ctrl.CastSkill(0);
            Assert.IsTrue(ctrl.Statuses.HasPierceVoid(), "锋芒剑姬应付与贯通伤害无效状态");
            Assert.IsTrue(ctrl.Statuses.HasPierceAbsorb(), "锋芒剑姬应付与破除属性吸收状态");
            Assert.AreEqual(1.0, ctrl.Statuses.ElementAbsorbMult("metal"), 1e-6, "破除吸收生效时金属吸收倍率应还原为 1.0");

            // Now 3-orb metal attack pierces BOTH absorb and void!
            ctrl.BeginResolve();
            var pierced = ctrl.ResolveTurn(metal3);
            Assert.IsTrue(pierced.PiercedVoidBySkill, "主动贯通必须标记 PiercedVoidBySkill");
            Assert.IsTrue(pierced.PiercedAbsorbBySkill, "破除吸收必须标记 PiercedAbsorbBySkill");
            Assert.IsTrue(pierced.AnyGateBroken);
            Assert.IsFalse(pierced.Attacks[0].Voided, "主动贯通后不再被伤害无效盾吞没");
            Assert.IsTrue(pierced.Attacks[0].Pierced);
            Assert.Greater(pierced.Attacks[0].Damage, baseline.Attacks[0].Damage * 3, "双贯通后实伤应大幅压制被吸收/无效前的残伤");
        }

        [Test]
        public void TransformAwakening_Pet026_UpgradesAtk_LowersCdTo2_AndSwapsAwakenedSkillOnce()
        {
            var team = new List<string> { "pet_026", "pet_002", "pet_006", "pet_008", "pet_013" };
            var ctrl = new BattleController("stage_10_8", team, () => 0.99, _ => (45, 4), _db);

            var demon = ctrl.Team[0];
            Assert.IsFalse(demon.IsTransformed);
            Assert.AreEqual("pet_skyfall_gravity", demon.Skill.Id);
            int atkBefore = demon.Atk;
            int chargeMaxBefore = demon.ChargeMax;

            // First cast triggers Gravity + Fire Meteor (2 hits) + Transform into 天魔真身!
            demon.Charge = demon.ChargeMax;
            var firstRes = ctrl.CastSkill(0);
            Assert.IsTrue(firstRes.TransformTriggered, "天外魔君首次放技必须触发觉醒变身");
            Assert.AreEqual("pet_skyfall_gravity", firstRes.Skill.Id, "首次释放返回的 Skill 应仍为初始技能以便播双段重力陨星特效");
            Assert.AreEqual(2, firstRes.DamageEvents.Count, "初始技能必须保留 2 段（重力 + 火陨）对齐 SkillMultiHitVfxTests");
            Assert.IsTrue(demon.IsTransformed);
            Assert.AreEqual("天魔真身", demon.TransformTitle);
            Assert.Greater(demon.Atk, (int)(atkBefore * 1.30), "变身后攻击力应永久提升至 ~1.35x");
            Assert.AreEqual("pet_skyfall_awakened", demon.Skill.Id, "变身后主动技应切换为觉醒 2 回合业火循环技");
            Assert.AreEqual(Formulas.ChargeMaxForCd(2, _db), demon.ChargeMax, "变身后充能上限应骤降至 2 回合循环档");
            Assert.IsTrue(demon.ChargeMax < chargeMaxBefore);

            // Second cast executes awakened loop skill and does NOT re-transform
            int atkAfterFirst = demon.Atk;
            demon.Charge = demon.ChargeMax;
            var secondRes = ctrl.CastSkill(0);
            Assert.IsFalse(secondRes.TransformTriggered, "变身每场仅触发一次");
            Assert.AreEqual("pet_skyfall_awakened", secondRes.Skill.Id);
            Assert.AreEqual(atkAfterFirst, demon.Atk, "重复释放觉醒技不得无限叠乘攻击力");
            Assert.IsTrue(secondRes.BoardRequests.Exists(b => b.Type == "convertOrbs" && b.Shape == "dual" && b.Count == 5 && b.HeartCount == 3),
                "觉醒技应产出 5 火 + 3 心原子双色转珠");
            Assert.IsTrue(secondRes.StatusEvents.Exists(s => s.Status == "comboAdd" && (int)s.Value == 2),
                "觉醒技应附加 +2 连击");
        }

        [Test]
        public void CtwFreeArrange_Pet018_ArmsAndConsumesCleanlyOnTurnResolve()
        {
            var team = new List<string> { "pet_018", "pet_002", "pet_006", "pet_008", "pet_013" };
            var ctrl = new BattleController("stage_3_5", team, () => 0.99, _ => (30, 4), _db);

            // Give team a debuff to verify cleanse
            ctrl.Statuses.Add(new StatusInstance { Id = "team_healBlock", Kind = "healBlock", Owner = "team", Value = 0.5, TurnsLeft = 2 });
            ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;

            var castRes = ctrl.CastSkill(0);
            Assert.Greater(ctrl.Statuses.CtwFreeArrangeSeconds(), 5.0, "混沌骨狐应开启 7 秒定格布阵状态");
            Assert.IsTrue(castRes.BoardRequests.Exists(b => b.Type == "unsealAll"));
            Assert.IsTrue(castRes.BoardRequests.Exists(b => b.Type == "unshroudAll"));
            Assert.IsTrue(ctrl.Statuses.Get("team", "healBlock") == null, "混沌骨狐应净化我方禁疗异常");

            // Resolving a turn cleanly consumes CTW state
            ctrl.BeginResolve();
            ctrl.ResolveTurn(new[]
            {
                new MatchGroup { Orb = "wood", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
            });
            Assert.AreEqual(0.0, ctrl.Statuses.CtwFreeArrangeSeconds(), 1e-6, "定格布阵在回合结算后应干净消耗");
        }

        [Test]
        public void All10FlagshipURs_And5SystemLoopSSRs_ExecuteCleanly_AndHaveLocalizedStatuses()
        {
            string[] urIds =
            {
                "pet_002", "pet_006", "pet_008", "pet_013", "pet_018",
                "pet_022", "pet_026", "pet_030", "pet_058", "pet_100",
            };
            string[] loopSsrIds = { "pet_011", "pet_023", "pet_025", "pet_056", "pet_029" };

            int shortCdLoopCount = 0;
            var allIds = new List<string>(urIds);
            allIds.AddRange(loopSsrIds);

            for (int i = 0; i < allIds.Count; i++)
            {
                string pid = allIds[i];
                var team = new List<string> { pid, "pet_001", "pet_003", "pet_005", "pet_007" };
                var ctrl = new BattleController("stage_8_8", team, () => 0.5, _ => (40, 4), _db);
                var unit = ctrl.Team[0];
                if (unit.Skill.Cd <= 3) shortCdLoopCount++;

                unit.Charge = unit.ChargeMax;
                var res = ctrl.CastSkill(0);
                Assert.IsNotNull(res, $"灵宠 {pid} 技能执行返回空");
                var plan = SkillVfxChoreography.Resolve(res.Skill, res, unit.Def.Element);
                Assert.IsNotNull(plan, $"灵宠 {pid} VFX 编排不可为空");
            }

            Assert.IsTrue(shortCdLoopCount >= 4, $"应至少拥有 4 只 2~3 回合短冷循环灵宠，实际={shortCdLoopCount}");

            // Verify LeaderArchetypeEngine +Combo on UR non-7x6 leaders & 0 on 7x6
            var pMono = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_008"));
            var p7x6 = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_013"));
            Assert.AreEqual(1, pMono.PeakBonusCombo, "UR 纯色花火队长满条件应提供 +1C（双 UR 上限 +2C 杜绝连击通胀）");
            Assert.AreEqual(0, p7x6.PeakBonusCombo, "7×6 天元大盘队长自身保持 0 加连，鼓励与加连队长互补配队");

            // Verify BattleHudView.DescribeStatusStructured covers all 4 new status kinds in Chinese
            string hudPath = Path.Combine(ResolveUnityAssetsDir(), "Scripts", "UI", "Battle", "BattleHudView.cs");
            string hudSrc = File.ReadAllText(hudPath);
            int idx = hudSrc.IndexOf("public static (string glyph, string title, string detail, string turnsTag, Color col) DescribeStatusStructured(", StringComparison.Ordinal);
            Assert.Greater(idx, 0);
            string section = hudSrc.Substring(idx, Math.Min(5600, hudSrc.Length - idx));
            string[] newKinds = { "comboAdd", "pierceVoid", "pierceAbsorb", "ctwFreeArrange" };
            for (int i = 0; i < newKinds.Length; i++)
            {
                Assert.IsTrue(section.Contains($"case \"{newKinds[i]}\":"),
                    $"BattleHudView.DescribeStatusStructured 必须将新状态 {newKinds[i]} 完整汉化并在 5600 字符安全窗口内");
            }
        }

        private static Dictionary<string, int> CountColors(BoardModel b)
        {
            var dict = new Dictionary<string, int>();
            for (int r = 0; r < b.Rows; r++)
                for (int c = 0; c < b.Cols; c++)
                {
                    string orb = b.Get(r, c);
                    dict[orb] = dict.TryGetValue(orb, out int cur) ? cur + 1 : 1;
                }
            return dict;
        }

        private static void FillUniform(BoardModel b, string orb)
        {
            for (int r = 0; r < b.Rows; r++)
                for (int c = 0; c < b.Cols; c++)
                    b.Set(r, c, orb);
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
