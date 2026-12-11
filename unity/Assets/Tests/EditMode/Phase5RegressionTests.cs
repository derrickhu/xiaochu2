using System;
using System.IO;
using NUnit.Framework;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    public sealed class Phase5RegressionTests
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
        public void DemonDescent_AllBossesAndTiers_BuildValidStagesAndPreemptives()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();

            Assert.AreEqual(6, DemonDescentService.Bosses.Length);
            Assert.AreEqual(2, DemonDescentService.Tiers.Length);

            foreach (var boss in DemonDescentService.Bosses)
            {
                var rewardPet = _db.GetPet(boss.RewardPetId);
                Assert.IsTrue(rewardPet != null, $"Reward pet {boss.RewardPetId} must exist");
                Assert.IsTrue(rewardPet.Rarity >= 4, $"Descent boss {boss.Id} must reward a UR pet");
                Assert.IsFalse(string.IsNullOrEmpty(boss.BossSpritePath));

                foreach (var tier in DemonDescentService.Tiers)
                {
                    var stage = DemonDescentService.BuildAndRegisterDescentStage(boss.Id, tier.Tier, clearedChapters: 5, db: _db);
                    Assert.IsTrue(stage != null);
                    Assert.IsTrue(stage.IsBoss);
                    Assert.AreEqual(3, stage.Waves.Count, $"Descent {boss.Id} t{tier.Tier} must have 3 waves");
                    Assert.IsTrue(DemonDescentService.IsDescentStageId(stage.Id));
                    Assert.IsTrue(DemonDescentService.TryParseStageId(stage.Id, out string parsedBoss, out int parsedTier));
                    Assert.AreEqual(boss.Id, parsedBoss);
                    Assert.AreEqual(tier.Tier, parsedTier);

                    var pre = DemonDescentService.ResolveDescentBossPreemptive(stage.Id);
                    Assert.IsTrue(pre != null && !string.IsNullOrEmpty(pre.Title) && !string.IsNullOrEmpty(pre.CounterTip));

                    var ctrl = new BattleController(stage.Id, pd.Team, null, id => (20, 3), _db);
                    ctrl.NextWave();
                    ctrl.NextWave();
                    var wavePre = ctrl.ResolveWaveBossPreemptive();
                    Assert.IsTrue(wavePre != null);
                    Assert.AreEqual(pre.Title, wavePre.Title);
                    ctrl.ApplyBossPreemptiveStatus(wavePre);
                    var tips = ctrl.BuildTacticalCounterTips();
                    Assert.IsTrue(tips.Count > 0, "Descent boss must surface tactical counter tips");
                }
            }
        }

        [Test]
        public void DemonDescent_RecordClear_FirstClearIdempotent_SpeedMedalAndBestTurns()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            int lingyuBefore = pd.Lingyu;
            int shardsBefore = pd.PetShards("pet_008");

            Assert.IsFalse(pd.IsDescentFirstCleared("descent_demon", 1));
            Assert.AreEqual(0, pd.BestDescentTurns("descent_demon", 1));
            Assert.IsFalse(pd.HasDescentSpeedMedal("descent_demon", 1));
            Assert.AreEqual(DemonDescentService.DailyRewardCap, pd.DescentRunsLeft);

            // First clear in 8 turns -> first-clear UR shards + Lingyu, best turns = 8, no speed medal yet (limit = 6)
            var out1 = pd.RecordDescentClear("descent_demon", 1, turnsUsed: 8);
            Assert.IsTrue(out1.FirstClear);
            Assert.IsTrue(out1.NewBestTurns);
            Assert.IsFalse(out1.SpeedMedalEarned);
            Assert.AreEqual(15, out1.GrantedShards);
            Assert.AreEqual(150, out1.GrantedLingyu);
            Assert.AreEqual(lingyuBefore + 150, pd.Lingyu);
            Assert.AreEqual(shardsBefore + 15, pd.PetShards("pet_008"));
            Assert.AreEqual(8, pd.BestDescentTurns("descent_demon", 1));
            Assert.AreEqual(DemonDescentService.DailyRewardCap - 1, pd.DescentRunsLeft);

            // Second clear in 5 turns -> NO duplicate first-clear shards/Lingyu, updates best turns to 5, awards Speed Medal!
            var out2 = pd.RecordDescentClear("descent_demon", 1, turnsUsed: 5);
            Assert.IsFalse(out2.FirstClear);
            Assert.AreEqual(0, out2.GrantedShards);
            Assert.AreEqual(0, out2.GrantedLingyu);
            Assert.IsTrue(out2.NewBestTurns);
            Assert.IsTrue(out2.SpeedMedalEarned);
            Assert.IsTrue(out2.NewSpeedMedal);
            Assert.AreEqual(5, pd.BestDescentTurns("descent_demon", 1));
            Assert.IsTrue(pd.HasDescentSpeedMedal("descent_demon", 1));
            Assert.AreEqual(lingyuBefore + 150, pd.Lingyu);
            Assert.AreEqual(shardsBefore + 15, pd.PetShards("pet_008"));

            // Clearing tier 1 unlocks tier 2 even at low chapter count
            Assert.IsTrue(DemonDescentService.IsTierUnlocked(pd, "descent_demon", 2));
        }

        [Test]
        public void AudioManager_ComboPitchEscalatesSmoothlyAbove12_AndModalUsesSculptedButtons()
        {
            Assert.AreEqual(1.0f, AudioManager.ComputeComboPitch(1));
            Assert.AreEqual(1.0f, AudioManager.ComputeComboPitch(12));
            float p13 = AudioManager.ComputeComboPitch(13);
            float p16 = AudioManager.ComputeComboPitch(16);
            float p25 = AudioManager.ComputeComboPitch(25);
            Assert.IsTrue(p13 > 1.0f && p16 > p13 && p25 <= 1.30f, "Combo pitch > 12 must rise smoothly and cap safely at 1.30x");

            Assert.IsFalse(string.IsNullOrEmpty(_scriptsRoot), "Scripts root must be found");
            string modalPath = Path.Combine(_scriptsRoot, "UI", "DemonDescentModal.cs");
            Assert.IsTrue(File.Exists(modalPath), "DemonDescentModal.cs must exist");
            string src = File.ReadAllText(modalPath);
            Assert.IsTrue(src.Contains("UiKit.CreateActionButton"), "DemonDescentModal must use 4x sculpted UiKit.CreateActionButton plates");
            Assert.IsFalse(src.Contains("AddComponent<CanvasGroup>"), "DemonDescentModal must never call raw AddComponent<CanvasGroup>()");
        }
    }
}
