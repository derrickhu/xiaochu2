using System;
using System.IO;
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
    }
}
