using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 4B 确定性单测：
    /// 1. 一键流派智能配队引擎（本关克制 / 五行追打 / 天元7×6 / 极连爆发）与 PlayerData.ApplyTeamPreset 安全落盘；
    /// 2. 首领终极波开场先制机关（仅第 3 章起与通天塔生效，零干扰第 1~2 章）与敌情「破局攻略」生成；
    /// 3. TeamPresetSheet 全员采用 4× 立体雕金按钮、零平色方框与零裸加 CanvasGroup。
    /// </summary>
    public sealed class Phase4BRegressionTests
    {
        private BalanceDatabase _db;
        private string _scriptsRoot;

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
                    break;
                }
            }
            if (_db == null) throw new FileNotFoundException("balance.json not found");

            string[] scriptRoots =
            {
                Path.GetFullPath("Assets/Scripts"),
                Path.GetFullPath("unity/Assets/Scripts"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", "Scripts")),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Assets", "Scripts")),
            };
            foreach (var r in scriptRoots)
            {
                if (Directory.Exists(r))
                {
                    _scriptsRoot = r;
                    break;
                }
            }
        }

        [Test]
        public void TeamPresetEngine_BuildsAllFourArchetypePresets_WithCounterRainbow7x6AndBurst()
        {
            // 1. 含 7×6 触发宠（pet_010 厚土娘娘, pet_013 雷纹玉蝉）与五行追打宠（pet_022 归墟玄鲸）的完整阵容
            var ownedRich = new List<string>
            {
                "pet_001", "pet_002", "pet_003", "pet_005", "pet_007", "pet_008",
                "pet_009", "pet_010", "pet_013", "pet_022",
            };
            var presets = TeamDecisionHelper.BuildAllPresets(ownedRich, "wood", _ => 30, _ => 4, _db);
            Assert.AreEqual(4, presets.Count, "应生成全部 4 套流派预设方案");

            var counter = presets.Find(p => p.StyleKey == "counter");
            var rainbow = presets.Find(p => p.StyleKey == "rainbow");
            var board7x6 = presets.Find(p => p.StyleKey == "board7x6");
            var burst = presets.Find(p => p.StyleKey == "burst");
            Assert.IsNotNull(counter);
            Assert.IsNotNull(rainbow);
            Assert.IsNotNull(board7x6);
            Assert.IsNotNull(burst);

            // 克制方案：对木系敌人应优先选入多只金系主力
            Assert.IsTrue(counter.Available);
            Assert.AreEqual(5, counter.PetIds.Count);
            int metalCount = 0;
            for (int i = 0; i < counter.PetIds.Count; i++)
                if (_db.GetPet(counter.PetIds[i]).Element == "metal") metalCount++;
            Assert.Greater(metalCount, 0, "对木系敌方「本关克制」应优先编入金系主力");

            // 五行追打方案：至少覆盖 4 种不同属性且双队长峰值 > 2.2
            Assert.IsTrue(rainbow.Available);
            var rainbowEls = new HashSet<string>();
            for (int i = 0; i < rainbow.PetIds.Count; i++) rainbowEls.Add(_db.GetPet(rainbow.PetIds[i]).Element);
            Assert.IsTrue(rainbowEls.Count >= 4, "「五行追打」方案应覆盖至少 4 种五行属性");
            Assert.Greater(rainbow.DualLeaderPeak, 2.2);

            // 天元 7×6 方案：确实激活 7×6 棋盘
            Assert.IsTrue(board7x6.Available);
            Assert.IsTrue(board7x6.Enables7x6);
            var ctrl76 = new BattleController("stage_1_5", board7x6.PetIds, () => 0.99, _ => (30, 4), _db);
            Assert.IsTrue(ctrl76.Use7x6Board, "一键应用天元7×6预设后进入战斗必须确实开启 7×6 盘面");

            // 2. 无 7×6 宠的新手阵容：天元 7×6 明确标记 Available=false 并附带获取提示
            var starterOnly = new List<string> { "pet_001", "pet_003", "pet_005", "pet_007", "pet_009" };
            var starterPresets = TeamDecisionHelper.BuildAllPresets(starterOnly, "wood", _ => 10, _ => 1, _db);
            var starter7x6 = starterPresets.Find(p => p.StyleKey == "board7x6");
            Assert.IsNotNull(starter7x6);
            Assert.IsFalse(starter7x6.Available, "未拥有 7×6 宠时天元7×6方案应标记未解锁");
            Assert.IsFalse(string.IsNullOrEmpty(starter7x6.UnavailableHint));

            // 3. PlayerData.ApplyTeamPreset 过滤未拥有与重复项并精确落盘
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            var dirtyInput = new List<string> { pd.Team[2], pd.Team[2], "not_owned_999", pd.Team[0], pd.Team[1] };
            Assert.IsTrue(pd.ApplyTeamPreset(dirtyInput));
            Assert.AreEqual(3, pd.Team.Count);
            Assert.AreEqual(dirtyInput[0], pd.Team[0]);
            Assert.IsFalse(pd.IsInTeam("not_owned_999"));
        }

        [Test]
        public void BossPreemptiveAndTacticalCounterGuide_Chapter3PlusOnly_AndDeterministicTips()
        {
            // 1. 第 2 章首领（stage_2_8）保持经典纯净，不触发第 3 章起先制机关
            var ch2Boss = new BattleController("stage_2_8", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            while (ch2Boss.HasNextWave()) ch2Boss.NextWave();
            Assert.IsTrue(ch2Boss.ResolveWaveBossPreemptive() == null, "第 1~2 章首领不触发高难开场先制");

            // 2. 第 3 章首领终极波（找首个 Chapter >= 3 的 Boss 关）必须触发确定性先制机关
            StageDef ch3BossStage = null;
            for (int i = 0; i < _db.Root.Stages.Count; i++)
            {
                var st = _db.Root.Stages[i];
                if (st.EffectiveChapter >= 3 && st.IsBoss) { ch3BossStage = st; break; }
            }
            Assert.IsNotNull(ch3BossStage, "数据表应存在第 3 章及以上首领关");

            var ch3Boss = new BattleController(ch3BossStage.Id, _db.Root.Defaults.Team, () => 0.99, _ => (35, 4), _db);
            while (ch3Boss.HasNextWave()) ch3Boss.NextWave();
            var pre = ch3Boss.ResolveWaveBossPreemptive();
            Assert.IsNotNull(pre, "第 3 章及以上首领终极波应触发首领先制机关");
            Assert.IsFalse(string.IsNullOrEmpty(pre.Title));
            Assert.IsFalse(string.IsNullOrEmpty(pre.CounterTip));
            Assert.IsTrue(pre.ShroudCount > 0 || pre.SealCount > 0 || pre.RouletteCount > 0 || pre.PoisonCount > 0 || pre.GrantUndying);

            // 3. 敌情「破局攻略」：挂不灭 + 伤害无效时给出对应直斩/九宫贯通解法；多怪波次给出锁敌/群体齐射解法
            ch3Boss.Statuses.Add(new StatusInstance { Id = "enemy_undying", Kind = "undying", Owner = "enemy", Value = 0.5, Stack = "ignoreIfPresent" });
            ch3Boss.Statuses.Add(new StatusInstance { Id = "enemy_void", Kind = "damageVoid", Owner = "enemy", Value = 5000, Stack = "ignoreIfPresent" });
            var bossTips = ch3Boss.BuildTacticalCounterTips();
            Assert.IsTrue(bossTips.Exists(t => t.Contains("五行追打")), "存在不灭根性时破局攻略应提示五行追打");
            Assert.IsTrue(bossTips.Exists(t => t.Contains("九宫格")), "存在伤害无效时破局攻略应提示九宫格贯通");

            var multiCtrl = new BattleController("stage_3_1", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            var multiTips = multiCtrl.BuildTacticalCounterTips();
            Assert.IsTrue(multiTips.Exists(t => t.Contains("愈灵") && t.Contains("群体齐射")),
                "第 3 章多怪波次破局攻略应提示锁杀愈灵与 5+消群体齐射");
        }

        [Test]
        public void TeamPresetSheet_UsesSculptedActionButtons_AndNoFlatButtons()
        {
            Assert.IsNotNull(_scriptsRoot);
            string sheetSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "TeamPresetSheet.cs"));
            string teamSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "TeamView.cs"));

            Assert.IsFalse(sheetSrc.Contains("UiKit.CreateButton("), "TeamPresetSheet 严禁使用平色 CreateButton，必须统一采用 4× 立体雕金 CreateActionButton");
            Assert.IsTrue(sheetSrc.Contains("UiKit.CreateActionButton("));
            Assert.IsFalse(sheetSrc.Contains("AddComponent<CanvasGroup>()"), "TeamPresetSheet 严禁裸调 AddComponent<CanvasGroup>()");
            Assert.IsTrue(teamSrc.Contains("AutoTeamPresetBtn") && teamSrc.Contains("OpenTeamPresetSheet"),
                "TeamView 顶栏必须接入一键配队入口按钮");
        }
    }
}
