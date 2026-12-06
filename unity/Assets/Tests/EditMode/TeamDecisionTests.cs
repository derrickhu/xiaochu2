using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    public sealed class TeamDecisionTests
    {
        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));
        }

        [Test]
        public void EvaluateCounter_MatchesElementTableAndExactPercentages()
        {
            var db = BalanceDatabase.Instance;
            string woodEnemy = "wood";
            string counterEl = db.CounterElementOf(woodEnemy);
            string resistEl = db.ResistedElementOf(woodEnemy);

            var c = TeamDecisionHelper.EvaluateCounter(counterEl, woodEnemy, db);
            Assert.IsTrue(c.IsCounter);
            Assert.AreEqual(1, c.Relation);
            Assert.Greater(c.DeltaPct, 0);
            Assert.AreEqual("克制", c.ShortTag);
            Assert.IsTrue(c.DetailLabel.Contains($"+{c.DeltaPct}%"), $"Unexpected label: {c.DetailLabel}");

            var r = TeamDecisionHelper.EvaluateCounter(resistEl, woodEnemy, db);
            Assert.IsTrue(r.IsResisted);
            Assert.AreEqual(-1, r.Relation);
            Assert.IsTrue(r.DeltaPct < 0);
            Assert.AreEqual("抵抗", r.ShortTag);
            Assert.IsTrue(r.DetailLabel.Contains($"{r.DeltaPct}%"), $"Unexpected label: {r.DetailLabel}");

            var n = TeamDecisionHelper.EvaluateCounter(woodEnemy, woodEnemy, db);
            Assert.AreEqual(0, n.Relation);
            Assert.AreEqual("", n.ShortTag);
        }

        [Test]
        public void SimulatePlaceAtSlot_ComputesExactStatDeltaCoverageAndLeaderChange_WithoutMutatingTeam()
        {
            var db = BalanceDatabase.Instance;
            var allPets = db.Root.Pets;

            var baseTeam = allPets.Take(5).Select(p => p.Id).ToList();
            var replacement = allPets.Skip(5).First(p => p.Rarity >= 4);

            var levels = new Dictionary<string, int> { [replacement.Id] = 30 };
            var stars = new Dictionary<string, int> { [replacement.Id] = 4 };
            int LevelOf(string id) => levels.TryGetValue(id, out var lv) ? lv : 1;
            int StarOf(string id) => stars.TryGetValue(id, out var st) ? st : 1;

            var snap = TeamDecisionHelper.SimulatePlaceAtSlot(
                baseTeam, replacement.Id, targetSlot: 0, maxTeamSize: 5,
                LevelOf, StarOf, db);

            Assert.IsTrue(snap.Changed);
            Assert.IsTrue(snap.LeaderChanged);
            Assert.AreEqual(replacement.Id, snap.PreviewLeaderPetId);
            Assert.IsTrue(snap.CoveredElements.Contains(replacement.Element));

            // 精确核对增量公式且不篡改原 baseTeam
            Assert.AreEqual(allPets[0].Id, baseTeam[0], "SimulatePlaceAtSlot must be pure and never mutate input team");
            var beforeSpecs = TeamDecisionHelper.BuildSpecs(baseTeam, LevelOf, StarOf, db);
            int beforeHp = Formulas.TeamMaxHp(beforeSpecs, db);
            int beforeAtk = Formulas.TeamAtk(beforeSpecs, db);
            int beforeRcv = Formulas.TeamRcv(beforeSpecs, db);
            Assert.AreEqual(snap.Hp - beforeHp, snap.DeltaHp);
            Assert.AreEqual(snap.Atk - beforeAtk, snap.DeltaAtk);
            Assert.AreEqual(snap.Rcv - beforeRcv, snap.DeltaRcv);
            Assert.Greater(snap.DeltaHp + snap.DeltaAtk, 0);

            // 队内互换槽位：三维不变，仅换队长标记变化
            var swapSnap = TeamDecisionHelper.SimulatePlaceAtSlot(
                baseTeam, baseTeam[2], targetSlot: 0, maxTeamSize: 5,
                LevelOf, StarOf, db);
            Assert.IsTrue(swapSnap.Changed);
            Assert.IsTrue(swapSnap.LeaderChanged);
            Assert.AreEqual(0, swapSnap.DeltaHp);
            Assert.AreEqual(0, swapSnap.DeltaAtk);
            Assert.AreEqual(0, swapSnap.DeltaRcv);
            Assert.AreEqual(baseTeam[2], swapSnap.PreviewLeaderPetId);
        }

        [Test]
        public void SimulateRemove_PreventsLastPetRemovalAndComputesNegativeDelta()
        {
            var db = BalanceDatabase.Instance;
            var twoPets = db.Root.Pets.Take(2).Select(p => p.Id).ToList();
            int LevelOf(string _) => 10;
            int StarOf(string _) => 2;

            var rem = TeamDecisionHelper.SimulateRemove(twoPets, twoPets[1], LevelOf, StarOf, db);
            Assert.IsTrue(rem.Changed);
            Assert.IsFalse(rem.LeaderChanged);
            Assert.IsTrue(rem.DeltaHp < 0);
            Assert.IsTrue(rem.DeltaAtk < 0);
            Assert.AreEqual(TeamDecisionHelper.FormatSignedDelta(rem.DeltaHp), rem.DeltaHp.ToString());

            var single = new[] { twoPets[0] };
            var blocked = TeamDecisionHelper.SimulateRemove(single, twoPets[0], LevelOf, StarOf, db);
            Assert.IsFalse(blocked.Changed);
            Assert.AreEqual(0, blocked.DeltaHp);
        }
    }
}
