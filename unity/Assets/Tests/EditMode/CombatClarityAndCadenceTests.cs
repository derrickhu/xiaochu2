using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 业界顶级战斗清晰度与打击流畅度回归单测（纯逻辑 + 源码门禁）：
    /// 1) 同属合击「一宠一拍」：多组同色消珠合并为每宠 1 次清晰打击，严格左→右主属性先出、UR 副属性随后追击，零交错乱射；
    /// 2) 合并后完整保留群体、3×3 九宫格贯通、强化珠累计、数值总和平衡；
    /// 3) 消珠滚涨预期实伤 EstimatePetRollingAttack 与 ResolveTurn 真实非暴击出伤严格对齐（含克制/抵抗/敌防/减伤）；
    /// 4) Staccato 阶梯出招节拍保证单宠命中不糊屏、总时长更利落，且连击递增微加速；
    /// 5) 单敌受击飘字严格锚定右半场怪物本体区，绝不飞越左侧遮盖己方灵宠；
    /// 6) 源码门禁守卫 0ms 受击同步、抵抗/无效盾/贯通破盾语义徽标、卡槽锁定与高光联结、血条阶梯白条刷新。
    /// </summary>
    public sealed class CombatClarityAndCadenceTests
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

        private static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int depth = 0; depth < 12 && dir != null; depth++)
            {
                if (File.Exists(Path.Combine(dir.FullName, "unity", "Assets", "Scripts", "UI", "BattleView.cs")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            string cwd = Directory.GetCurrentDirectory();
            if (File.Exists(Path.Combine(cwd, "unity", "Assets", "Scripts", "UI", "BattleView.cs"))) return cwd;
            if (File.Exists(Path.Combine(cwd, "Assets", "Scripts", "UI", "BattleView.cs"))) return Directory.GetParent(cwd)?.FullName ?? cwd;
            throw new DirectoryNotFoundException("xiaochu2 repo root not found");
        }

        private static MatchGroup MakeGroup(string orb, int cells, int wave = 0, int enhanced = 0, MatchShapeKind shape = MatchShapeKind.Normal)
        {
            var list = new List<BoardCell>(cells);
            for (int i = 0; i < cells; i++) list.Add(new BoardCell(i / 6, i % 6));
            return new MatchGroup
            {
                Orb = orb,
                WaveIndex = wave,
                EnhancedCount = enhanced,
                Shape = shape,
                Cells = list,
            };
        }

        [Test]
        public void ResolveTurn_ConsolidatesSameElementGroups_LeftToRightMainThenSub()
        {
            // 取 5 只含 UR 副属性的强力队伍
            var teamIds = new List<string> { "pet_002", "pet_004", "pet_007", "pet_008", "pet_010" };
            var ctrl = new BattleController("stage_1_5", teamIds, () => 0.99, _ => (30, 5), _db);

            // 同一回合内消出 2 组火 + 2 组金 + 1 组木 + 1 组心（共 6 连）
            var groups = new List<MatchGroup>
            {
                MakeGroup("fire", 3, wave: 0),
                MakeGroup("metal", 3, wave: 0),
                MakeGroup("fire", 4, wave: 1, enhanced: 2),
                MakeGroup("wood", 3, wave: 1),
                MakeGroup("metal", 3, wave: 2, enhanced: 1),
                MakeGroup("heart", 3, wave: 2),
            };

            ctrl.BeginResolve();
            var res = ctrl.ResolveTurn(groups);

            Assert.Greater(res.Attacks.Count, 0, "多色 6 连必须产出灵宠攻击事件");

            var seenKeys = new HashSet<string>();
            bool enteredSubPass = false;
            int lastMainPetIdx = -1;
            int lastSubPetIdx = -1;
            bool foundMultiGroupConsolidated = false;

            for (int i = 0; i < res.Attacks.Count; i++)
            {
                var atk = res.Attacks[i];
                string key = $"{atk.PetIndex}:{(atk.IsSubElement ? "sub" : "main")}";
                Assert.IsTrue(seenKeys.Add(key), $"灵宠 {key} 在同一回合重复触发多次零散出招，破坏一宠一拍清晰度！");

                if (!atk.IsSubElement)
                {
                    Assert.IsFalse(enteredSubPass, "主属性出招必须在所有 UR 副属性追击之前完成！");
                    Assert.Greater(atk.PetIndex, lastMainPetIdx, "主属性出招必须严格按槽位从左到右升序排列！");
                    lastMainPetIdx = atk.PetIndex;
                }
                else
                {
                    enteredSubPass = true;
                    Assert.Greater(atk.PetIndex, lastSubPetIdx, "UR 副属性追击必须严格按槽位从左到右升序排列！");
                    lastSubPetIdx = atk.PetIndex;
                }

                if ((atk.Element == "fire" || atk.Element == "metal") && !atk.IsSubElement)
                {
                    Assert.AreEqual(2, atk.MatchGroupCount, $"同属 2 组 {atk.Element} 必须合击为 1 次出招并记录 MatchGroupCount=2");
                    Assert.GreaterOrEqual(atk.OrbCountTotal, 6);
                    foundMultiGroupConsolidated = true;
                }
            }

            Assert.IsTrue(foundMultiGroupConsolidated, "应存在合并了 2 组同色珠的灵宠合击事件");

            // 数值平衡守恒验证：2 组火的合击伤害应约等于单组同连击火伤的 2 倍（零削弱/零膨胀）
            var ctrlOne = new BattleController("stage_1_5", teamIds, () => 0.99, _ => (30, 5), _db);
            var ctrlTwo = new BattleController("stage_1_5", teamIds, () => 0.99, _ => (30, 5), _db);
            ctrlOne.BeginResolve();
            var rOne = ctrlOne.ResolveTurn(new[] { MakeGroup("fire", 3), MakeGroup("water", 3) });
            ctrlTwo.BeginResolve();
            var rTwo = ctrlTwo.ResolveTurn(new[] { MakeGroup("fire", 3), MakeGroup("fire", 3) });

            int fireOne = 0, fireTwo = 0;
            for (int i = 0; i < rOne.Attacks.Count; i++)
                if (rOne.Attacks[i].Element == "fire" && !rOne.Attacks[i].IsSubElement) fireOne += rOne.Attacks[i].Damage;
            for (int i = 0; i < rTwo.Attacks.Count; i++)
                if (rTwo.Attacks[i].Element == "fire" && !rTwo.Attacks[i].IsSubElement) fireTwo += rTwo.Attacks[i].Damage;

            Assert.Greater(fireOne, 0);
            double ratio = (double)fireTwo / fireOne;
            Assert.IsTrue(ratio >= 1.95 && ratio <= 2.05,
                $"同 2 连下双组火合击应保持约 2.0× 数值守恒，实测倍率={ratio:F3} ({fireTwo}/{fireOne})");
        }

        [Test]
        public void ResolveTurn_ConsolidatedStrikePreservesVdpPierceMassAndEnhancedOrbs()
        {
            var ctrl = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (35, 5), _db);
            // 给敌人挂一个极低的伤害无效盾，验证「普通 3 珠 + 3×3 九宫格」合击时仍可正确触发九宫格贯通与全体标记
            ctrl.Statuses.Add(new StatusInstance
            {
                Id = "test_void",
                Kind = "damageVoid",
                Owner = "enemy",
                Value = 50,
                TurnsLeft = 3,
                Stack = "max",
            });

            var gPlain = MakeGroup("fire", 3, wave: 0, enhanced: 1, shape: MatchShapeKind.Normal);
            var gVdp = MakeGroup("fire", 9, wave: 0, enhanced: 2, shape: MatchShapeKind.VdpBox3x3);

            ctrl.BeginResolve();
            var res = ctrl.ResolveTurn(new[] { gPlain, gVdp });

            PetAttackEvent fireMain = null;
            for (int i = 0; i < res.Attacks.Count; i++)
            {
                if (res.Attacks[i].Element == "fire" && !res.Attacks[i].IsSubElement)
                {
                    Assert.IsTrue(fireMain == null, "同宠主属性合击只允许产出 1 条事件");
                    fireMain = res.Attacks[i];
                }
            }
            Assert.IsNotNull(fireMain);
            Assert.AreEqual(2, fireMain.MatchGroupCount);
            Assert.AreEqual(12, fireMain.OrbCountTotal);
            Assert.AreEqual(3, fireMain.EnhancedOrbs);
            Assert.IsTrue(fireMain.IsMassAttack, "含九宫格的合击必须保留全体群攻标记");
            Assert.AreEqual(MatchShapeKind.VdpBox3x3, fireMain.Shape);
            Assert.IsTrue(fireMain.Pierced, "含九宫格的合击必须穿透伤害无效盾");
            Assert.IsFalse(fireMain.Voided, "贯通后不得被标记为 Voided");
            Assert.Greater(fireMain.Damage, 200, "九宫格贯通后实伤不得被 50 点无效盾截断");
        }

        [Test]
        public void EstimatePetRollingAttack_HonestyMatchesActualResolvePreCritDamage()
        {
            // 用非暴击 RNG 校验消珠滚涨实伤预估与真实 ResolveTurn 出伤的一致性（同时覆盖克制/抵抗/中性属性）
            var ctrl = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            var groups = new List<MatchGroup>
            {
                MakeGroup("metal", 3, wave: 0, enhanced: 1),
                MakeGroup("wood", 4, wave: 0),
                MakeGroup("water", 3, wave: 1),
                MakeGroup("fire", 3, wave: 1, enhanced: 2),
                MakeGroup("earth", 3, wave: 1),
            };

            // 先读取消珠末拍的实时预期（尚未 ResolveTurn）
            var estimates = new Dictionary<int, int>();
            for (int pi = 0; pi < ctrl.Team.Count; pi++)
            {
                var (est, _) = ctrl.EstimatePetRollingAttack(pi, groups, groups.Count);
                estimates[pi] = est;
            }

            ctrl.BeginResolve();
            var res = ctrl.ResolveTurn(groups);

            // 按宠汇总实际非暴击出伤（主+副）
            var actualByPet = new Dictionary<int, int>();
            for (int i = 0; i < res.Attacks.Count; i++)
            {
                var a = res.Attacks[i];
                if (!actualByPet.ContainsKey(a.PetIndex)) actualByPet[a.PetIndex] = 0;
                actualByPet[a.PetIndex] += a.Damage;
            }

            Assert.Greater(actualByPet.Count, 0);
            foreach (var kv in actualByPet)
            {
                int est = estimates[kv.Key];
                int act = kv.Value;
                Assert.Greater(est, 0, $"Pet {kv.Key} 滚涨预估不得为 0");
                double relErr = Math.Abs(est - act) / (double)Math.Max(1, act);
                Assert.IsTrue(relErr <= 0.03,
                    $"Pet {kv.Key} 消珠滚涨预期 ({est}) 必须诚实逼近真实非暴击出伤 ({act})，当前偏差 {relErr:P1} 超过 3%！");
            }
        }

        [Test]
        public void CombatCadenceMath_PreventsOverlapPileup_AcceleratesCombos_AndScalesWithSpeed()
        {
            // 1. 消珠连击递增微加速（告别越连越慢的泥泞感）
            float c1 = CombatCadenceMath.ComboBeatSec(1);
            float c4 = CombatCadenceMath.ComboBeatSec(4);
            float c8 = CombatCadenceMath.ComboBeatSec(8);
            Assert.Greater(c1, c4, "4 连节奏应比 1 连更明快");
            Assert.Greater(c4, c8, "8 连节奏应比 4 连更丝滑紧凑");
            Assert.GreaterOrEqual(c8, 0.20f, "高连节奏下限不得低于 0.20s，避免肉眼跟不上");

            // 2. 1× 速真·一宠一拍舒缓清晰节拍：相邻主攻接拍间隔显著大于起手命中时长，且命中后留足 >= 0.30s 阅读拍（彻底告别数字一闪而逝）
            var p4 = CombatCadenceMath.ComputePacing(totalAttacks: 4, combo: 6, animSpeed: 1f);
            Assert.GreaterOrEqual(p4.MainStaggerSec, p4.LaunchToImpactSec + 0.25f,
                $"4 宠接拍间隔 ({p4.MainStaggerSec:F3}s) 必须显著大于起手命中 ({p4.LaunchToImpactSec:F3}s)，确保 1× 速每击独立清晰可读！");
            Assert.GreaterOrEqual(CombatCadenceMath.PostImpactReadBeatSec, 0.30f,
                "1× 速主攻命中落地后的阅读呼吸拍须 >= 0.30s，确保玩家能看清谁打的与扣了多少血");
            Assert.GreaterOrEqual(CombatCadenceMath.SubPostImpactReadBeatSec, 0.24f,
                "1× 速 UR 副属性追击命中后的阅读拍须 >= 0.24s，杜绝副属与主攻同时乱弹");
            Assert.GreaterOrEqual(CombatCadenceMath.LeaderDetonationHoldSec, 0.65f,
                "1× 速总倍率核爆与卡槽灌注定格须 >= 0.65s，留足人眼聚焦正中 PAD 连击倍率与宠栏灌注的时间");

            // 3. 1× 速清晰可读时长区间：4 宠完整逐拍打完落在 [2.20s, 3.00s]（一刀看清谁打的、掉多少血，再出下一刀）
            float span4At1x = CombatCadenceMath.EstimateVolleyImpactSpanSec(4, 0, combo: 6, animSpeed: 1f);
            Assert.IsTrue(span4At1x <= 3.00f && span4At1x >= 2.20f,
                $"4 宠 1× 速总打击时长应落在 [2.20s, 3.00s] 清晰阅读区间，实测={span4At1x:F3}s");

            // 4. 1.85× (2×UI) 倍速全局等比生效，刷图明快不拖沓（<= 1.65s）
            float span4AtFast = CombatCadenceMath.EstimateVolleyImpactSpanSec(4, 0, combo: 6, animSpeed: 1.85f);
            Assert.IsTrue(Math.Abs(span4AtFast - span4At1x / 1.85f) < 0.01f && span4AtFast <= 1.65f,
                $"1.85× 倍速应全局等比缩短出招总耗时并保持刷图明快: 1x={span4At1x:F3}s, fast={span4AtFast:F3}s");
            Assert.Greater(CombatCadenceMath.ComputeHitStopSec(true, 1, 1f), CombatCadenceMath.ComputeHitStopSec(false, 0, 1f),
                "暴击/克制顿帧应强于普通命中");

            // 5. 主→副切换与副→副追击有清晰层次
            float mainToMain = CombatCadenceMath.ComputeNextStrikeDelaySec(false, false, 5, 6, 1f);
            float mainToSub = CombatCadenceMath.ComputeNextStrikeDelaySec(false, true, 5, 6, 1f);
            float subToSub = CombatCadenceMath.ComputeNextStrikeDelaySec(true, true, 5, 6, 1f);
            Assert.Greater(mainToSub, subToSub, "主攻转副属追击应有轻微顿挫区分层次，副属间则轻快连点");
            Assert.Greater(mainToMain, subToSub, "主攻拍距应大于副属轻快追击拍距");
        }

        [Test]
        public void CombatFloatLayoutSolver_SingleEnemyHitsStayAnchoredOnMonsterHalf()
        {
            // 单体怪物在 X=618（右半场），我方灵宠在 X=110..300（左半场）
            // 前 5 只主攻灵宠的伤害落点必须牢牢锚定在怪物受击半区（X >= 420），绝不漂到己方灵宠头上！
            for (int i = 0; i < 5; i++)
            {
                CombatFloatLayoutSolver.ComputeEnemyHitDesiredSlot(
                    618f, 328f, i, 5, skill: false, isMultiEnemy: false,
                    out float dx, out float dy, out float arcDx);
                Assert.GreaterOrEqual(dx, 420f,
                    $"单敌第 {i} 拍伤害期望 X={dx:F1} 飘入左侧己方灵宠站位区（应 >= 420 紧贴怪物）！");
                Assert.GreaterOrEqual(dx + arcDx, 400f,
                    $"单敌第 {i} 拍伤害弧线终点 X={dx + arcDx:F1} 越入己方灵宠站位区！");
            }
        }

        [Test]
        public void SourceGuards_CombatClarityInvariantsStayIntact()
        {
            string root = FindRepoRoot();
            string fxSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleFxController.cs"));
            string bvSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/BattleView.cs"));
            string hudSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleHudView.cs"));
            string petBarSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattlePetBarView.cs"));
            string stageSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleArenaStageView.cs"));
            string teamSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/TeamView.cs"));

            Assert.IsTrue(fxSrc.Contains("float delayFrames = 0f;"), "BattleFxController 受击飘字必须 0ms 同帧爆发，禁止人为延迟");
            Assert.IsTrue(fxSrc.Contains("\"抵抗\"") && fxSrc.Contains("\"无效盾\"") && fxSrc.Contains("\"贯通破盾!\""),
                "BattleFxController 必须具备完整的抵抗/无效盾/贯通破盾语义徽标");
            Assert.IsTrue(fxSrc.Contains("ClearTurnTotalOnlyAndSoftFadeHits"),
                "ShowTurnTotalDamage 必须自然淡出单段飘字，禁止粗暴瞬删最后一只宠的伤害数字");
            Assert.IsTrue(fxSrc.Contains("LaunchMultiplierInfusionPulses") && fxSrc.Contains("NudgePreviousSingleEnemyHitsUpward")
                && fxSrc.Contains("leadingElementOrb") && fxSrc.Contains("OdometerTarget")
                && fxSrc.Contains("PetAttrRing") && fxSrc.Contains("PlayMassAttackSweepVfx") && fxSrc.Contains("\"全体群攻\""),
                "BattleFxController 必须具备倍率光脉灌注、单敌聚焦防叠、灵宠圆形头像归属徽章、5+珠全体群攻清扫特效与总伤里程表滚跳");

            Assert.IsTrue(bvSrc.Contains("TriggerPetBarDetonation") && bvSrc.Contains("PulseActiveAttackerSlot")
                && bvSrc.Contains("ConfirmPetStrikeLanded") && bvSrc.Contains("HighlightTurnMvpSlot")
                && bvSrc.Contains("LaunchMultiplierInfusionPulses"),
                "BattleView 必须完整串联「PAD 爆倍光脉灌注 → 出手聚光灯 → 命中闸门实伤确认 → MVP 聚焦」的灵宠卡槽因果链");
            Assert.IsTrue(bvSrc.Contains("SpawnBoardComboStamp") && bvSrc.Contains("SetAttackFocusDim")
                && bvSrc.Contains("TriggerMultiplierDetonation") && bvSrc.Contains("FadeOutMasterMultiplier")
                && bvSrc.Contains("SetFxBurstOnly(true)") && bvSrc.Contains("PlayMassSecondaryHitsRoutine")
                && bvSrc.Contains("SubPostImpactReadBeatSec"),
                "BattleView 必须完整接入 PAD 原位 3D 连击落印、正中统一爆发、群攻涟漪分化与主/副全段命中闸门");
            Assert.IsTrue(bvSrc.Contains("CombatCadenceMath.ComputeNextStrikeDelaySec"),
                "BattleView 必须由 CombatCadenceMath 驱动一宠一拍阶梯出手节拍");
            Assert.IsTrue(bvSrc.Contains("OnEnemyTargetChanged") && bvSrc.Contains("RefreshEnemyCounterIndicators"),
                "BattleView 必须将敌方波次/锁敌切换实时同步至五宠栏克制箭标");

            Assert.IsTrue(hudSrc.Contains("bool tookNewChunk"),
                "BattleHudView 每次连击新扣血必须刷新阶梯白条停留计时器");
            Assert.IsTrue(hudSrc.Contains("MasterMultCenterX750 => BattleLayoutMetrics.LogicW * 0.5f")
                && hudSrc.Contains("MasterMultCenterY750 => Mathf.Lerp(_L.EnemyAreaTop, _L.HeroBarY, 0.49f)")
                && hudSrc.Contains("UpdatePadComboBitmapRow")
                && hudSrc.Contains("FadeOutMasterMultiplier")
                && hudSrc.Contains("TriggerMultiplierDetonation"),
                "BattleHudView 必须将统一 PAD 3D 立体连击与巨型总倍率精准锚定在战区正中心（X=375、垂直居中），并支持爆倍与出招丝滑淡隐");
            Assert.IsFalse(hudSrc.Contains("battle_mult_crest.png") || hudSrc.Contains("battle_mult_chip.png"),
                "BattleHudView 禁止再使用厚重页游实心边框底图遮挡己方灵宠主视觉");
            Assert.IsTrue(hudSrc.Contains("EnemyTacticalStrip") && hudSrc.Contains("LayoutEnemyTacticalStrip")
                && hudSrc.Contains("WeakOrb") && hudSrc.Contains("ResistOrb"),
                "BattleHudView 必须将弱点/抵抗与回合倒计时物理移出主血条至血条下方右侧无框微行，杜绝回合数压血条与策略信息缺失");
            Assert.IsTrue(petBarSrc.Contains("LvPillGo") && !petBarSrc.Contains("battle_mult_chip.png")
                && petBarSrc.Contains("RefreshEnemyCounterIndicators"),
                "BattlePetBarView 必须采用 PAD 无框下沿纯字滚数并实时亮起 ▲/▼ 对敌克制箭标");
            Assert.IsTrue(stageSrc.Contains("MiniElOrb"),
                "BattleArenaStageView 多怪脚底小血条必须内嵌每只怪的自身属性珠并与倒计时分行排布防冲突");
            Assert.IsTrue(teamSrc.Contains("WaveTab_") && teamSrc.Contains("全关推荐克制："),
                "TeamView 必须展示全波次敌属性切换胶囊与全关推荐克制总览");

            // 验证 PAD 重力脆落曲线边界与单次轻磕质感
            Assert.AreEqual(0f, CombatCadenceMath.PadGravityLand(0f));
            Assert.AreEqual(1f, CombatCadenceMath.PadGravityLand(1f));
            Assert.IsTrue(CombatCadenceMath.PadGravityLand(0.80f) > 0.99f, "PadGravityLand 应在 u=0.80 利落触底");
            Assert.IsTrue(CombatCadenceMath.PadGravityLand(0.90f) < 0.96f && CombatCadenceMath.PadGravityLand(0.90f) > 0.90f,
                "PadGravityLand 触底后应做单次 ~6.5% 脆爽回稳，绝非橡胶三连弹");
        }
    }
}
