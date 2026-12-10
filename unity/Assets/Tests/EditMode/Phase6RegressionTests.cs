using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    public sealed class Phase6RegressionTests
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
                    break;
                }
            }
            if (_db == null) throw new FileNotFoundException("balance.json not found");
        }

        [Test]
        public void SmartCopyLineup_MapsExactOwnedAndSameElementSubstitutesWithoutDuplicates()
        {
            // Target pro lineup: fire UR (pet_008), water UR (pet_006), wood UR (pet_018), metal UR (pet_013), earth SSR (pet_010)
            var target = new[] { "pet_008", "pet_006", "pet_018", "pet_013", "pet_010" };
            // Player owns pet_006 (water exact) + pet_007 (fire sub), pet_003 (wood sub), pet_001 (metal sub), pet_009 (earth sub)
            var owned = new[] { "pet_001", "pet_003", "pet_005", "pet_006", "pet_007", "pet_009" };

            var plan = TeamDecisionHelper.BuildSmartCopyLineup(target, owned, _ => 20, _ => 2, _db);
            Assert.AreEqual(5, plan.PetIds.Count);
            Assert.AreEqual(1, plan.ExactMatchCount, "Should preserve exact match pet_006");
            Assert.AreEqual(4, plan.SubstitutedCount, "Should substitute the 4 missing elements with same-element pets");
            Assert.AreEqual(0, plan.FallbackCount);
            Assert.AreEqual("pet_007", plan.PetIds[0], "Slot 0 fire UR substituted by owned fire pet_007");
            Assert.AreEqual("pet_006", plan.PetIds[1], "Slot 1 water UR kept exact");
            Assert.AreEqual("pet_003", plan.PetIds[2], "Slot 2 wood UR substituted by owned wood pet_003");
            Assert.AreEqual("pet_001", plan.PetIds[3], "Slot 3 metal UR substituted by owned metal pet_001");
            Assert.AreEqual("pet_009", plan.PetIds[4], "Slot 4 earth SSR substituted by owned earth pet_009");

            var uniq = new HashSet<string>(plan.PetIds);
            Assert.AreEqual(5, uniq.Count, "Copied lineup must never duplicate pets");
            Assert.IsFalse(string.IsNullOrEmpty(plan.Summary));
        }

        [Test]
        public void DemonDescent_SpeedboardBenchmarksAndPracticeSandbox_AreValid()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();

            foreach (var boss in DemonDescentService.Bosses)
            {
                var recs = DemonDescentService.BuildSpeedboardBenchmarks(boss.Id);
                Assert.AreEqual(3, recs.Length, $"Boss {boss.Id} must have 3 speedboard records");
                for (int i = 0; i < recs.Length; i++)
                {
                    Assert.AreEqual(5, recs[i].TeamPetIds.Length);
                    Assert.IsTrue(recs[i].Turns >= 3 && recs[i].Turns <= 6);
                    for (int k = 0; k < recs[i].TeamPetIds.Length; k++)
                        Assert.IsTrue(_db.GetPet(recs[i].TeamPetIds[k]) != null, $"Invalid pet {recs[i].TeamPetIds[k]}");
                }
            }

            var practiceStage = DemonDescentService.BuildAndRegisterPracticeStage(_db);
            Assert.AreEqual(DemonDescentService.PracticeStageId, practiceStage.Id);
            Assert.AreEqual(1, practiceStage.Waves.Count);

            var ctrl = new BattleController(practiceStage.Id, pd.Team, null, _ => (20, 2), _db);
            int maxHp = ctrl.Enemy.MaxHp;
            Assert.IsTrue(maxHp >= 100000, "Practice dummy must have generous HP pool");
            ctrl.Enemy.Hp = 10;
            ctrl.ResetEnemyHpForPractice();
            Assert.AreEqual(maxHp, ctrl.Enemy.Hp, "ResetEnemyHpForPractice must restore dummy to full HP");
        }

        [Test]
        public void CombatPreferences_TogglesScaleBurstAndResolveAllOrbKanji()
        {
            CombatPreferences.ResetForTest();
            Assert.IsFalse(CombatPreferences.OrbColorblindLabels);
            Assert.IsFalse(CombatPreferences.LowFxMode);
            Assert.AreEqual(16, CombatPreferences.ScaleBurstCount(16));

            CombatPreferences.SetOrbColorblindLabels(true);
            CombatPreferences.SetLowFxMode(true);
            Assert.IsTrue(CombatPreferences.OrbColorblindLabels);
            Assert.IsTrue(CombatPreferences.LowFxMode);
            int lowBurst = CombatPreferences.ScaleBurstCount(16);
            Assert.IsTrue(lowBurst >= 2 && lowBurst < 10, "LowFxMode must noticeably trim burst particle count");

            string[] orbs = { "metal", "wood", "water", "fire", "earth", "heart", "poison" };
            for (int i = 0; i < orbs.Length; i++)
            {
                Assert.AreEqual(1, CombatPreferences.OrbShortKanji(orbs[i]).Length, $"Orb {orbs[i]} must map to 1-char kanji");
            }
            CombatPreferences.ResetForTest();
        }
    }
}
