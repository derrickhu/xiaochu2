using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Data;

namespace PetTower.Tests
{
    /// <summary>
    /// v1~v10 存档完全兼容测试：验证旧生物 ID 迁移、v5 Boss 关星数迁移、
    /// 老玩家教学豁免与功能解锁通告隔离、皮肤广告补发、以及未知扩展字段无损往返。
    /// </summary>
    public sealed class SaveCompatibilityTests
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
        public void LegacyV3AndV5Save_MigratesIdsStarsAndTutorialWithoutLosingData()
        {
            string legacyJson = @"{
                ""version"": 4,
                ""coins"": 1234,
                ""lingyu"": 560,
                ""exp"": 9900,
                ""stars"": { ""stage_1_1"": 3, ""stage_1_5"": 2, ""stage_1_4"": 3 },
                ""team"": [""pet_metal_003"", ""cr_zhulong"", ""pet_005""],
                ""ownedPets"": {
                    ""pet_metal_003"": { ""level"": 22, ""star"": 2, ""shards"": 15 },
                    ""cr_zhulong"": { ""level"": 18, ""star"": 3, ""shards"": 40 },
                    ""pet_005"": { ""level"": 10, ""star"": 1, ""shards"": 0 }
                },
                ""pendingShards"": { ""cr_golden_crane"": 12 }
            }";

            var save = SaveMigration.ParseJson(legacyJson, _db, 1700000000000L);
            Assert.AreEqual(SaveData.CurrentVersion, save.Version);
            Assert.AreEqual(1234, save.Coins);
            Assert.AreEqual(560, save.Lingyu);

            // 旧生物 ID -> pet_XXX
            Assert.IsTrue(save.OwnedPets.ContainsKey("pet_001"));
            Assert.IsTrue(save.OwnedPets.ContainsKey("pet_025"));
            Assert.AreEqual(22, save.OwnedPets["pet_001"].Level);
            Assert.AreEqual(3, save.OwnedPets["pet_025"].Star);
            Assert.AreEqual(12, save.PendingShards["pet_011"]);
            CollectionAssert.AreEqual(new[] { "pet_001", "pet_025", "pet_005" }, save.Team);

            // v5 以前 stage_1_5 -> stage_1_8
            Assert.AreEqual(2, save.Stars["stage_1_8"]);
            Assert.IsFalse(save.Stars.ContainsKey("stage_1_5"));

            // 老玩家豁免所有教学 flag，且已通 1-4 和 1-8 故秘境/通天塔通告标记看过
            Assert.IsTrue(save.Tutorial["dragHint"]);
            Assert.IsTrue(save.Tutorial["realmUnlockNotice"]);
            Assert.IsTrue(save.Tutorial["towerUnlockNotice"]);
        }

        [Test]
        public void VeteranAtStage1_6_ExemptsTeachingButKeepsTowerNoticePending()
        {
            string json = @"{
                ""version"": 7,
                ""stars"": { ""stage_1_1"": 3, ""stage_1_4"": 3, ""stage_1_6"": 2 },
                ""ownedPets"": { ""pet_001"": { ""level"": 8, ""star"": 1, ""shards"": 0 } }
            }";
            var save = SaveMigration.ParseJson(json, _db, 1700000000000L);
            Assert.IsTrue(save.Tutorial["dragHint"]);
            Assert.IsTrue(save.Tutorial["realmUnlockNotice"]);
            Assert.IsFalse(save.Tutorial.ContainsKey("towerUnlockNotice"));
        }

        [Test]
        public void SkinAdWatchedAtThreshold_AutoGrantsAndEquipsSkin()
        {
            string json = @"{
                ""version"": 10,
                ""ownedPets"": { ""pet_001"": { ""level"": 5, ""star"": 1, ""shards"": 0 } },
                ""skinAdWatched"": { ""skin_pet_001_charge"": 2 }
            }";
            var save = SaveMigration.ParseJson(json, _db, 1700000000000L);
            Assert.Contains("skin_pet_001_charge", save.OwnedSkins);
            Assert.AreEqual("skin_pet_001_charge", save.EquippedSkins["pet_001"]);
            Assert.IsFalse(save.SkinAdWatched.ContainsKey("skin_pet_001_charge"));
        }

        [Test]
        public void LiveV10Payload_RoundTripsUnknownFieldsAndTowerBestFloorLosslessly()
        {
            string liveJson = @"{
                ""version"": 10,
                ""coins"": 888,
                ""lingyu"": 420,
                ""stars"": { ""stage_1_1"": 3, ""stage_1_1_elite"": 2, ""tower_f12"": 3, ""realm_fire_t2"": 3 },
                ""tower"": { ""bestFloor"": 27, ""runFloor"": 15, ""coins"": 310, ""futureTowerFlag"": true },
                ""futureLiveFeature"": { ""seasonId"": ""s3"", ""points"": 99 }
            }";

            var parsed = SaveMigration.ParseJson(liveJson, _db, 1700000000000L);
            string serialized = SaveMigration.Serialize(parsed);
            var jo = JObject.Parse(serialized);

            // 后端 rank.js 从 save.tower.bestFloor 读取榜单层数
            Assert.AreEqual(27, jo["tower"]["bestFloor"].Value<int>());
            Assert.AreEqual(310, jo["tower"]["coins"].Value<int>());
            Assert.AreEqual(true, jo["tower"]["futureTowerFlag"].Value<bool>());
            Assert.AreEqual("s3", jo["futureLiveFeature"]["seasonId"].Value<string>());
            Assert.AreEqual(99, jo["futureLiveFeature"]["points"].Value<int>());
            Assert.AreEqual(2, jo["stars"]["stage_1_1_elite"].Value<int>());
            Assert.AreEqual(3, jo["stars"]["tower_f12"].Value<int>());
            Assert.AreEqual(3, jo["stars"]["realm_fire_t2"].Value<int>());
        }

        [Test]
        public void MalformedPetField_DoesNotThrowOrWipeSave_AndPreservesNestedExtras()
        {
            string trickyJson = @"{
                ""version"": 10,
                ""coins"": 4200,
                ""lingyu"": 880,
                ""ownedPets"": {
                    ""pet_001"": { ""level"": null, ""star"": ""bad"", ""shards"": 15, ""futurePetTag"": ""vip"" },
                    ""pet_025"": { ""level"": 38, ""star"": 2, ""shards"": 20 }
                },
                ""stars"": { ""stage_1_1"": 3, ""stage_7_7"": 2 },
                ""team"": [""pet_025"", ""pet_001""]
            }";

            var parsed = SaveMigration.ParseJson(trickyJson, _db, 1700000000000L);
            Assert.AreEqual(4200, parsed.Coins);
            Assert.AreEqual(880, parsed.Lingyu);
            Assert.AreEqual(1, parsed.OwnedPets["pet_001"].Level);
            Assert.AreEqual(1, parsed.OwnedPets["pet_001"].Star);
            Assert.AreEqual(15, parsed.OwnedPets["pet_001"].Shards);
            Assert.AreEqual(38, parsed.OwnedPets["pet_025"].Level);
            Assert.AreEqual(2, parsed.Stars["stage_7_7"]);

            var rt = JObject.Parse(SaveMigration.Serialize(parsed));
            Assert.AreEqual("vip", rt["ownedPets"]["pet_001"]["futurePetTag"].Value<string>());
        }

        [Test]
        public void TutorialOneShotHints_PersistAcrossReloadAndAutoSkipStarOrbForVeterans()
        {
            // 纯新号：看过一次 starOrbHint / preemptive_shroud / preemptive_seal 后，重启反序列化绝不可丢失
            string rookieJson = @"{
                ""version"": 10,
                ""stars"": {},
                ""ownedPets"": { ""pet_001"": { ""level"": 1, ""star"": 1, ""shards"": 0 } },
                ""tutorial"": { ""starOrbHint"": true, ""preemptive_shroud"": true, ""preemptive_seal"": true }
            }";
            var rookie = SaveMigration.ParseJson(rookieJson, _db, 1700000000000L);
            Assert.IsTrue(rookie.Tutorial.TryGetValue("starOrbHint", out bool sDone) && sDone);
            Assert.IsTrue(rookie.Tutorial.TryGetValue("preemptive_shroud", out bool shDone) && shDone);
            Assert.IsTrue(rookie.Tutorial.TryGetValue("preemptive_seal", out bool seDone) && seDone);

            // 老玩家（已有推图星级）：即使旧档未存 starOrbHint，也应自动标记已完成，不再反复弹增伤教学气泡
            string vetJson = @"{
                ""version"": 10,
                ""stars"": { ""stage_1_1"": 3 },
                ""ownedPets"": { ""pet_001"": { ""level"": 12, ""star"": 2, ""shards"": 0 } },
                ""tutorial"": {}
            }";
            var vet = SaveMigration.ParseJson(vetJson, _db, 1700000000000L);
            Assert.IsTrue(vet.Tutorial.TryGetValue("starOrbHint", out bool vetStarDone) && vetStarDone);
            Assert.IsFalse(vet.Tutorial.ContainsKey("preemptive_shroud"),
                "未见过首领先制的早期老玩家不应被误跳过首次破局提示");
        }

        [Test]
        public void AllSaveDataAndOwnedPetTypedFields_RoundTripWithoutLeakingToExtraFields()
        {
            var src = SaveMigration.InitialData(_db, 1700000000000L);
            src.ImprintEssence = 185;
            src.DesktopShortcutClaimed = true;
            src.VideoShareRewardDate = "2026-12-15";
            src.OwnedPets["pet_001"].Level = 99;
            src.OwnedPets["pet_001"].Star = 5;
            src.OwnedPets["pet_001"].Imprints = new List<string> { "imprint_pierce", "", "imprint_surge" };
            src.OwnedPets["pet_002"] = new OwnedPetData { Level = 40, Star = 3, Shards = 12 };
            src.GameClub.Joined = true;
            src.GameClub.OnceClaimedMask = 3;
            src.Descent.Date = "2026-12-15";
            src.Descent.DailyWins = 2;
            src.Descent.FirstClearedKeys.Add("descent_dragon:3");
            src.Descent.BestTurns["descent_dragon:3"] = 6;
            src.Descent.SpeedMedals.Add("descent_dragon:3");
            src.PetAssists["pet_001"] = "pet_002";
            src.WeeklyCup.WeekKey = "2026-W51";
            src.WeeklyCup.BestScore = 9850;
            src.WeeklyCup.Crowns = 2;
            src.WeeklyCup.CrownedWeeks.Add("2026-W50");
            src.ActiveDeckIndex = 1;
            src.TeamDecks.Add(new SavedTeamDeckData
            {
                Name = "火系冲榜队",
                Team = new List<string> { "pet_001", "pet_002" },
                PetAssists = new Dictionary<string, string> { ["pet_001"] = "pet_002" },
            });
            src.ClaimedTrialBanners.Add("banner_ur_2026_12");
            src.ElementTower.BestFloors["fire"] = 14;
            src.ElementTower.BestFloors["water"] = 9;
            src.ElementTower.ClearedTotal = 23;

            string json = SaveMigration.Serialize(src);
            var restored = SaveMigration.ParseJson(json, _db, 1700000000000L);

            Assert.AreEqual(185, restored.ImprintEssence);
            Assert.IsTrue(restored.DesktopShortcutClaimed);
            Assert.AreEqual("2026-12-15", restored.VideoShareRewardDate);
            CollectionAssert.AreEqual(new[] { "imprint_pierce", "", "imprint_surge" }, restored.OwnedPets["pet_001"].Imprints);
            Assert.IsTrue(restored.GameClub.Joined);
            Assert.AreEqual(3, restored.GameClub.OnceClaimedMask);
            Assert.AreEqual(2, restored.Descent.DailyWins);
            Assert.Contains("descent_dragon:3", restored.Descent.FirstClearedKeys);
            Assert.AreEqual(6, restored.Descent.BestTurns["descent_dragon:3"]);
            Assert.Contains("descent_dragon:3", restored.Descent.SpeedMedals);
            Assert.AreEqual("pet_002", restored.PetAssists["pet_001"]);
            Assert.AreEqual(9850, restored.WeeklyCup.BestScore);
            Assert.AreEqual(2, restored.WeeklyCup.Crowns);
            Assert.AreEqual(1, restored.ActiveDeckIndex);
            Assert.AreEqual(1, restored.TeamDecks.Count);
            Assert.AreEqual("火系冲榜队", restored.TeamDecks[0].Name);
            Assert.AreEqual("pet_002", restored.TeamDecks[0].PetAssists["pet_001"]);
            Assert.Contains("banner_ur_2026_12", restored.ClaimedTrialBanners);
            Assert.AreEqual(14, restored.ElementTower.BestFloors["fire"]);
            Assert.AreEqual(9, restored.ElementTower.BestFloors["water"]);
            Assert.AreEqual(23, restored.ElementTower.ClearedTotal);

            // 反射铁律：SaveData 与 OwnedPetData 上所有强类型 [JsonProperty] 字段均须被 SaveMigration 显式解析，
            // 严禁落入 ExtraFields 导致重启后内存值归零或序列化重复键！
            var saveProps = CollectJsonPropertyNames(typeof(SaveData));
            if (restored.ExtraFields != null)
            {
                foreach (var k in restored.ExtraFields.Keys)
                {
                    Assert.IsFalse(saveProps.Contains(k), $"SaveData 字段 '{k}' 漏配在 SaveMigration.ParseObject 中，落入了 ExtraFields！");
                }
            }
            var petProps = CollectJsonPropertyNames(typeof(OwnedPetData));
            foreach (var ow in restored.OwnedPets.Values)
            {
                if (ow.ExtraFields == null) continue;
                foreach (var k in ow.ExtraFields.Keys)
                {
                    Assert.IsFalse(petProps.Contains(k), $"OwnedPetData 字段 '{k}' 漏配在 SaveMigration.MigrateOwnedPets 中，落入了 ExtraFields！");
                }
            }
        }

        private static HashSet<string> CollectJsonPropertyNames(Type type)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var attr = f.GetCustomAttribute<JsonPropertyAttribute>();
                if (attr != null && !string.IsNullOrEmpty(attr.PropertyName)) names.Add(attr.PropertyName);
            }
            foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                var attr = p.GetCustomAttribute<JsonPropertyAttribute>();
                if (attr != null && !string.IsNullOrEmpty(attr.PropertyName)) names.Add(attr.PropertyName);
            }
            return names;
        }
    }
}
