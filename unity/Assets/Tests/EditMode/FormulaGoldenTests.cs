using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 黄金数值校验测试：直接读取由 TS 线上源码导出的 formula_vectors.json，
    /// 逐条比对 C# 公式输出与 TS 线上公式输出，确保 100% 数值零偏差。
    /// </summary>
    public sealed class FormulaGoldenTests
    {
        private BalanceDatabase _db;
        private JObject _vectors;

        [OneTimeSetUp]
        public void SetUp()
        {
            string dataDir = ResolveDataDir();
            _db = BalanceDatabase.LoadFromJson(File.ReadAllText(Path.Combine(dataDir, "balance.json")));
            _vectors = JObject.Parse(File.ReadAllText(ResolveVectorsPath(dataDir)));
        }

        private static string ResolveVectorsPath(string dataDir)
        {
            string[] candidates =
            {
                Path.GetFullPath("Assets/Tests/EditMode/formula_vectors.json"),
                Path.GetFullPath("unity/Assets/Tests/EditMode/formula_vectors.json"),
                Path.Combine(dataDir, "formula_vectors.json"),
            };
            foreach (var c in candidates)
            {
                if (File.Exists(c)) return c;
            }
            throw new FileNotFoundException("Cannot locate formula_vectors.json for FormulaGoldenTests");
        }

        private static string ResolveDataDir()
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "Data"),
                Path.GetFullPath("Assets/Resources/Data"),
                Path.GetFullPath("unity/Assets/Resources/Data"),
            };
            foreach (var c in candidates)
            {
                if (File.Exists(Path.Combine(c, "balance.json"))) return c;
            }
            throw new FileNotFoundException("Cannot locate balance.json for FormulaGoldenTests");
        }

        [Test]
        public void PetStats_MatchTypeScriptVectorsExactly()
        {
            var arr = (JArray)_vectors["petStatVectors"];
            Assert.Greater(arr.Count, 20);
            foreach (JObject v in arr)
            {
                string petId = v["petId"].Value<string>();
                int level = v["level"].Value<int>();
                int star = v["star"].Value<int>();
                var pet = _db.GetPet(petId);
                Assert.NotNull(pet, $"missing pet {petId}");

                Assert.AreEqual(v["atk"].Value<int>(), Formulas.PetAtk(pet, level, star, _db), $"atk mismatch {petId} L{level} S{star}");
                Assert.AreEqual(v["hp"].Value<int>(), Formulas.PetHp(pet, level, star, _db), $"hp mismatch {petId} L{level} S{star}");
                Assert.AreEqual(v["rcv"].Value<int>(), Formulas.PetRcv(pet, level, star, _db), $"rcv mismatch {petId} L{level} S{star}");
                Assert.AreEqual(v["expToNext"].Value<int>(), Formulas.PetExpToNext(level, _db), $"exp mismatch L{level}");
            }
        }

        [Test]
        public void TeamAggregates_MatchTypeScriptVectorsExactly()
        {
            var arr = (JArray)_vectors["teamVectors"];
            foreach (JObject tv in arr)
            {
                string label = tv["label"].Value<string>();
                var members = new List<TeamMemberSpec>();
                foreach (JObject m in (JArray)tv["members"])
                {
                    members.Add(new TeamMemberSpec
                    {
                        Def = _db.GetPet(m["petId"].Value<string>()),
                        Level = m["level"].Value<int>(),
                        Star = m["star"].Value<int>(),
                    });
                }

                Assert.AreEqual(tv["teamMaxHp"].Value<int>(), Formulas.TeamMaxHp(members, _db), $"{label} teamMaxHp");
                Assert.AreEqual(tv["teamAtk"].Value<int>(), Formulas.TeamAtk(members, _db), $"{label} teamAtk");
                Assert.AreEqual(tv["teamRcv"].Value<int>(), Formulas.TeamRcv(members, _db), $"{label} teamRcv");
                Assert.AreEqual(tv["leaderComboBonus"].Value<double>(), Formulas.LeaderComboBonus(members), 1e-6, $"{label} leaderComboBonus");

                var perAtk = (JArray)tv["perMemberAtk"];
                var perHp = (JArray)tv["perMemberHp"];
                var perRcv = (JArray)tv["perMemberRcv"];
                for (int i = 0; i < members.Count; i++)
                {
                    Assert.AreEqual(perAtk[i].Value<int>(), Formulas.PetAtkInTeam(members, members[i], _db), $"{label} member[{i}] atk");
                    Assert.AreEqual(perHp[i].Value<int>(), Formulas.PetHpInTeam(members, members[i], _db), $"{label} member[{i}] hp");
                    Assert.AreEqual(perRcv[i].Value<int>(), Formulas.PetRcvInTeam(members, members[i], _db), $"{label} member[{i}] rcv");
                }

                var fx = Formulas.TeamEffectAggregate(members, _db);
                var expFx = (JObject)tv["effects"];
                Assert.AreEqual(expFx["damageReduction"].Value<double>(), fx.DamageReduction, 1e-6, $"{label} DR");
                Assert.AreEqual(expFx["healBonus"].Value<double>(), fx.HealBonus, 1e-6, $"{label} healBonus");
                Assert.AreEqual(expFx["teamDamageMult"].Value<double>(), fx.TeamDamageMult, 1e-6, $"{label} teamDamageMult");
                Assert.AreEqual(expFx["startShieldPct"].Value<double>(), fx.StartShieldPct, 1e-6, $"{label} startShieldPct");
                Assert.AreEqual(expFx["regenPct"].Value<double>(), fx.RegenPct, 1e-6, $"{label} regenPct");
            }
        }

        [Test]
        public void ComboDamageAndHeal_MatchTypeScriptVectorsExactly()
        {
            foreach (JObject c in (JArray)_vectors["comboVectors"])
            {
                int combo = c["combo"].Value<int>();
                Assert.AreEqual(c["mult"].Value<double>(), Formulas.ComboMultiplier(combo, 0, _db), 1e-6);
                Assert.AreEqual(c["multWithBonus"].Value<double>(), Formulas.ComboMultiplier(combo, 0.0285, _db), 1e-6);
                Assert.AreEqual(c["skillFactor"].Value<double>(), Formulas.SkillComboFactor(combo, _db), 1e-6);
            }

            foreach (JObject d in (JArray)_vectors["damageVectors"])
            {
                var inp = (JObject)d["input"];
                var di = new DamageInput
                {
                    Atk = inp["atk"].Value<double>(),
                    MatchCount = inp["matchCount"].Value<int>(),
                    Combo = inp["combo"].Value<int>(),
                    AttackerElement = inp["attackerElement"].Value<string>(),
                    DefenderElement = inp["defenderElement"].Value<string>(),
                    DefenderDef = inp["defenderDef"].Value<double>(),
                    IsCrit = inp["isCrit"].Value<bool>(),
                    CritDamage = inp["critDamage"].Value<double>(),
                    BuffMult = inp["buffMult"].Value<double>(),
                    ComboBonus = inp["comboBonus"].Value<double>(),
                };
                Assert.AreEqual(d["expectedDamage"].Value<int>(), Formulas.CalcDamage(di, _db));
                Assert.AreEqual(d["matchMult"].Value<double>(), Formulas.MatchCountMultiplier(di.MatchCount, _db), 1e-6);
                Assert.AreEqual(d["elementMult"].Value<double>(), Formulas.ElementMultiplier(di.AttackerElement, di.DefenderElement, _db), 1e-6);
                Assert.AreEqual(d["skillElementMult"].Value<double>(), Formulas.SkillElementMultiplier(di.AttackerElement, di.DefenderElement, _db), 1e-6);
                Assert.AreEqual(d["defReduction"].Value<double>(), Formulas.DefenseReduction(di.DefenderDef, _db), 1e-6);
            }

            foreach (JObject h in (JArray)_vectors["healVectors"])
            {
                int actual = Formulas.CalcHeal(
                    h["teamRcvTotal"].Value<double>(),
                    h["heartCount"].Value<int>(),
                    h["combo"].Value<int>(),
                    h["healBonus"].Value<double>(),
                    _db);
                Assert.AreEqual(h["expectedHeal"].Value<int>(), actual);
            }
        }

        [Test]
        public void StageEnemyStatsRewardsAndEconomy_MatchTypeScriptVectorsExactly()
        {
            foreach (JObject sv in (JArray)_vectors["stageVectors"])
            {
                var st = _db.GetStage(sv["stageId"].Value<string>());
                Assert.NotNull(st);
                var (s2, s3) = Formulas.StarTurnThresholds(st.StarTurnLimit);
                Assert.AreEqual(sv["thresholds"]["star2"].Value<int>(), s2);
                Assert.AreEqual(sv["thresholds"]["star3"].Value<int>(), s3);
                Assert.AreEqual(sv["starsAt3Turns"].Value<int>(), Formulas.StarsFromTurns(3, st.StarTurnLimit));
                Assert.AreEqual(sv["starsAtLimit"].Value<int>(), Formulas.StarsFromTurns(st.StarTurnLimit, st.StarTurnLimit));
                Assert.AreEqual(sv["starsOverLimit"].Value<int>(), Formulas.StarsFromTurns(st.StarTurnLimit + 2, st.StarTurnLimit));

                var w0 = Formulas.EnemyStatsForStage(st.Waves[0].Def, st, _db);
                Assert.AreEqual(sv["wave0Stats"]["hp"].Value<int>(), w0.Hp, $"{st.Id} wave0 hp");
                Assert.AreEqual(sv["wave0Stats"]["atk"].Value<int>(), w0.Atk, $"{st.Id} wave0 atk");
                Assert.AreEqual(sv["wave0Stats"]["def"].Value<int>(), w0.Def, $"{st.Id} wave0 def");

                var wl = Formulas.EnemyStatsForStage(st.Waves[st.Waves.Count - 1].Def, st, _db);
                Assert.AreEqual(sv["lastWaveStats"]["hp"].Value<int>(), wl.Hp, $"{st.Id} lastWave hp");
                Assert.AreEqual(sv["lastWaveStats"]["atk"].Value<int>(), wl.Atk, $"{st.Id} lastWave atk");
                Assert.AreEqual(sv["lastWaveStats"]["def"].Value<int>(), wl.Def, $"{st.Id} lastWave def");

                Assert.AreEqual(sv["coins3Star"].Value<int>(), Formulas.StageCoinReward(st.Chapter, 3, st.Type, _db));
                var drops = Formulas.StageDrops(st.DropTableId, st.Chapter, 3, st.Type, _db);
                Assert.AreEqual(sv["drops3Star"]["exp"].Value<int>(), drops.Exp);
                Assert.AreEqual(sv["drops3Star"]["universal"].Value<int>(), drops.Universal);
            }

            var econ = (JObject)_vectors["economyVectors"];
            foreach (JObject rp in (JArray)econ["recruitPrices"])
            {
                Assert.AreEqual(rp["price"].Value<int>(), Formulas.RecruitPrice(rp["count"].Value<int>(), _db));
            }
            foreach (JObject su in (JArray)econ["starUpCosts"])
            {
                int? expected = su["cost"].Type == JTokenType.Null ? (int?)null : su["cost"].Value<int>();
                Assert.AreEqual(expected, Formulas.StarUpShardCost(su["star"].Value<int>(), _db));
            }
        }
    }
}
