using System;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;
using Destination = PetTower.Gameplay.MainlineGate.Destination;

namespace PetTower.Tests
{
    public sealed class MainlineEntryTests
    {
        private BalanceDatabase _db;
        private readonly PlayerData _player = new PlayerData();

        [SetUp]
        public void StartFresh()
        {
            string root = Directory.Exists("unity/Assets") ? "unity" : ".";
            _db = BalanceDatabase.LoadFromJson(File.ReadAllText(Path.Combine(root, "Assets/Resources/Data/balance.json")));
            _player.ResetForTest();
            var raw = _player.Raw;
            raw.Stars.Clear();
            raw.Team.Clear();
            raw.Team.Add("pet_001");
            raw.Stamina.Value = 0;
            raw.Stamina.LastRegenMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        private Destination Resolve(StageDef stage, bool editTeam) => MainlineGate.Resolve(_player, stage, editTeam);

        [Test]
        public void FirstClear_UnlocksFreeContinuationOrTeamEdit()
        {
            var first = _db.GetStage("stage_1_1");
            var next = _db.NextMainlineStage(first.Id);
            Assert.AreEqual("stage_1_2", next.Id);
            Assert.AreEqual(Destination.Team, Resolve(first, true));
            Assert.AreEqual(Destination.Locked, Resolve(next, false));
            Assert.AreEqual(Destination.Locked, Resolve(next, true));
            _player.Raw.Stars[first.Id] = 1;
            Assert.AreEqual(next.Id, _player.ResolveHomeDisplay(1).StageId);
            Assert.AreEqual(0, StaminaService.StageStaminaCost(next));
            Assert.AreEqual(Destination.Battle, Resolve(next, false));
            Assert.AreEqual(Destination.Team, Resolve(next, true));
            _player.Raw.Team.Clear();
            Assert.AreEqual(Destination.Team, Resolve(next, false));
        }

        [Test]
        public void ChapterBoundary_RechecksStaminaWithoutSpendingOrBlockingEdits()
        {
            var chapter = _db.GetStagesOfChapter(_db.Root.Economy.Stamina.FreeChapters);
            var boss = chapter[chapter.Count - 1];
            var next = _db.NextMainlineStage(boss.Id);
            int cost = StaminaService.StageStaminaCost(next);
            Assert.Greater(cost, 0);
            Assert.AreEqual(Destination.Locked, Resolve(next, false));
            _player.Raw.Stars[boss.Id] = 3;
            _player.Raw.Stamina.Value = cost - 1;
            Assert.AreEqual(Destination.Stamina, Resolve(next, false));
            Assert.AreEqual(Destination.Team, Resolve(next, true));
            _player.Raw.Stamina.Value = cost;
            Assert.AreEqual(Destination.Battle, Resolve(next, false));
            Assert.AreEqual(cost, _player.Stamina);
        }

        [Test]
        public void LastStageAndElite_NeverUseMainlineShortcut()
        {
            var stages = _db.Root.Stages;
            var last = stages[stages.Count - 1];
            Assert.AreEqual(Destination.Locked, Resolve(_db.NextMainlineStage(last.Id), false));
            var elite = _db.GetOrBuildEliteStage(stages[0]);
            _player.Raw.Stars[stages[0].Id] = 3;
            Assert.AreEqual(Destination.Locked, Resolve(elite, false));
        }
    }
}
