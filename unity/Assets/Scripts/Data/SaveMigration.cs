using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PetTower.Data
{
    /// <summary>
    /// v1~v10 存档解析、清洗与向后兼容迁移（1:1 对齐 src/game/playerSave.ts 与 tutorialFlags.ts）。
    /// </summary>
    public static class SaveMigration
    {
        private static readonly Regex CurrentPetIdRegex = new Regex(@"^pet_\d+$", RegexOptions.Compiled);
        private static readonly Regex TowerStageRegex = new Regex(@"^tower_f\d+$", RegexOptions.Compiled);
        private static readonly Regex RealmStageRegex = new Regex(@"^realm_(metal|wood|water|fire|earth)_t\d+$", RegexOptions.Compiled);

        private static readonly Regex ValidTutorialFlagRegex = new Regex(@"^[a-zA-Z0-9_]{1,48}$", RegexOptions.Compiled);

        public static readonly string[] AllTeachingFlags =
        {
            "homeStart", "dragHint", "comboHint", "counterHint", "teamOrb", "starOrbHint",
        };

        public static SaveData InitialData(BalanceDatabase db = null, long? nowMs = null)
        {
            db = db ?? BalanceDatabase.Instance;
            long ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var team = new List<string>(db.Root.Defaults.Team);
            var owned = InitialOwned(db);
            return new SaveData
            {
                Version = SaveData.CurrentVersion,
                Coins = 0,
                Lingyu = db.Root.Economy.Gacha.StarterLingyu,
                Tickets = 0,
                GachaSinceHigh = 0,
                GachaSinceUr = 0,
                UniversalShards = 0,
                Exp = 0,
                Stars = new Dictionary<string, int>(),
                Team = team,
                OwnedPets = owned,
                PendingShards = new Dictionary<string, int>(),
                RecruitedCount = 0,
                CodexRewarded = team.Count,
                SidebarRewardDate = "",
                Daily = new DailyStateData(),
                Checkin = new CheckinStateData(),
                Tower = new TowerStateData(),
                Stamina = StaminaService.EmptyStaminaState(db, ts),
                Tutorial = new Dictionary<string, bool>(),
                HomeChapter = 0,
                HomeStageId = "",
                OwnedSkins = new List<string>(),
                EquippedSkins = new Dictionary<string, string>(),
                SkinAdWatched = new Dictionary<string, int>(),
                Catchup = new CatchupStateData { FirstSeenMs = ts },
            };
        }

        public static Dictionary<string, OwnedPetData> InitialOwned(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var owned = new Dictionary<string, OwnedPetData>();
            foreach (var id in db.Root.Defaults.Team)
            {
                owned[id] = new OwnedPetData
                {
                    Level = db.Root.Defaults.InitialPetLevel,
                    Star = db.Root.Defaults.InitialPetStar,
                    Shards = 0,
                };
            }
            return owned;
        }

        public static string MigrateCreatureId(string id, BalanceDatabase db = null)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (CurrentPetIdRegex.IsMatch(id)) return id;
            db = db ?? BalanceDatabase.Instance;
            if (db.Root.Defaults.CreatureIdMigration != null
                && db.Root.Defaults.CreatureIdMigration.TryGetValue(id, out var mapped))
            {
                return mapped;
            }
            return null;
        }

        public static SaveData ParseJson(string rawJson, BalanceDatabase db = null, long? nowMs = null)
        {
            if (string.IsNullOrWhiteSpace(rawJson)) return InitialData(db, nowMs);
            var jo = JObject.Parse(rawJson);
            return ParseObject(jo, db, nowMs);
        }

        public static SaveData MigrateLegacyJson(string rawJson, BalanceDatabase db = null, long? nowMs = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var legacy = JObject.Parse(rawJson);
            var owned = InitialOwned(db);
            var teamToken = legacy["team"] as JArray;
            var migratedTeam = new JArray();
            if (teamToken != null)
            {
                foreach (var item in teamToken)
                {
                    if (item.Type != JTokenType.String) continue;
                    string rawId = item.Value<string>();
                    migratedTeam.Add(rawId);
                    string mapped = MigrateCreatureId(rawId, db);
                    if (!string.IsNullOrEmpty(mapped) && db.PetMap.ContainsKey(mapped) && !owned.ContainsKey(mapped))
                    {
                        owned[mapped] = new OwnedPetData
                        {
                            Level = db.Root.Defaults.InitialPetLevel,
                            Star = db.Root.Defaults.InitialPetStar,
                            Shards = 0,
                        };
                    }
                }
            }

            var wrapped = new JObject
            {
                ["version"] = 0,
                ["coins"] = legacy["coins"] ?? 0,
                ["stars"] = legacy["stars"] ?? new JObject(),
                ["ownedPets"] = JToken.FromObject(owned),
                ["team"] = migratedTeam,
            };
            return ParseObject(wrapped, db, nowMs);
        }

        public static SaveData ParseObject(JObject jo, BalanceDatabase db = null, long? nowMs = null)
        {
            db = db ?? BalanceDatabase.Instance;
            long ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

            int fromVersion = ReadInt(jo["version"], 0);
            var owned = SanitizeOwned(MigrateOwnedPets(jo["ownedPets"] as JObject, db), db);
            int ownedCount = owned.Count;
            var stars = MigrateStageStars(jo["stars"] as JObject, fromVersion, db);
            bool veteran = stars.Count > 0;

            var team = SanitizeTeam(MigrateTeam(jo["team"] as JArray, db), owned, db);
            var pendingShards = SanitizeShardLedger(MigratePendingShards(jo["pendingShards"] as JObject, db), owned, db);

            int defaultTeamCount = db.Root.Defaults.Team.Count;
            int rawCodex = jo["codexRewarded"] != null && IsNumber(jo["codexRewarded"])
                ? ReadInt(jo["codexRewarded"], ownedCount)
                : ownedCount;
            int codexRewarded = ownedCount >= defaultTeamCount ? Math.Max(rawCodex, defaultTeamCount) : rawCodex;

            int recruitedCount = jo["recruitedCount"] != null && IsNumber(jo["recruitedCount"])
                ? ReadInt(jo["recruitedCount"], 0)
                : CountNonInitial(owned, db);

            var save = new SaveData
            {
                Version = SaveData.CurrentVersion,
                Coins = ReadInt(jo["coins"], 0),
                Lingyu = jo["lingyu"] != null && IsNumber(jo["lingyu"])
                    ? ReadInt(jo["lingyu"], 0)
                    : db.Root.Economy.Gacha.StarterLingyu,
                Tickets = ReadInt(jo["tickets"], 0),
                GachaSinceHigh = ReadInt(jo["gachaSinceHigh"], 0),
                GachaSinceUr = Math.Max(0, ReadInt(jo["gachaSinceUr"], 0)),
                UniversalShards = Math.Max(0, ReadInt(jo["universalShards"], 0)),
                ImprintEssence = Math.Max(0, ReadInt(jo["imprintEssence"], 0)),
                Exp = ReadInt(jo["exp"], 0),
                Stars = stars,
                OwnedPets = owned,
                PendingShards = pendingShards,
                Team = team,
                RecruitedCount = recruitedCount,
                CodexRewarded = codexRewarded,
                SidebarRewardDate = ReadString(jo["sidebarRewardDate"], ""),
                DesktopShortcutClaimed = ReadBool(jo["desktopShortcutClaimed"]),
                VideoShareRewardDate = ReadString(jo["videoShareRewardDate"], ""),
                Daily = SanitizeDaily(jo["daily"] as JObject),
                Checkin = SanitizeCheckin(jo["checkin"] as JObject),
                Tower = SanitizeTower(jo["tower"] as JObject),
                Stamina = SanitizeStamina(jo["stamina"] as JObject, db, ts),
                Tutorial = SanitizeTutorial(jo["tutorial"] as JObject, veteran, stars, db),
                HomeChapter = Math.Max(0, ReadInt(jo["homeChapter"], 0)),
                HomeStageId = ReadString(jo["homeStageId"], ""),
                GameClub = SanitizeGameClub(jo["gameClub"] as JObject),
                Rank = SanitizeRank(jo["rank"] as JObject),
                ShopOps = SanitizeShopOps(jo["shopOps"] as JObject),
                Catchup = SanitizeCatchup(jo["catchup"] as JObject, stars, db, ts),
                Descent = SanitizeDescent(jo["descent"] as JObject),
                PetAssists = SanitizePetAssists(jo["petAssists"] as JObject, owned, db),
                WeeklyCup = SanitizeWeeklyCup(jo["weeklyCup"] as JObject),
                ActiveDeckIndex = Math.Max(0, ReadInt(jo["activeDeckIndex"], 0)),
                TeamDecks = SanitizeTeamDecks(jo["teamDecks"] as JArray, owned, db),
                ClaimedTrialBanners = SanitizeUniqueStringList(jo["claimedTrialBanners"] as JArray),
                ElementTower = SanitizeElementTower(jo["elementTower"] as JObject),
            };

            SanitizePetSkins(jo["ownedSkins"] as JArray, jo["equippedSkins"] as JObject, jo["skinAdWatched"] as JObject, owned, save, db);

            // 无损保留任何未知顶层扩展字段，避免跨端往返丢数据
            var known = new HashSet<string>
            {
                "version", "coins", "lingyu", "tickets", "gachaSinceHigh", "gachaSinceUr",
                "universalShards", "imprintEssence", "exp", "stars", "team", "ownedPets", "pendingShards",
                "recruitedCount", "codexRewarded", "sidebarRewardDate", "desktopShortcutClaimed", "videoShareRewardDate",
                "daily", "checkin", "tower", "stamina", "tutorial", "homeChapter", "homeStageId",
                "ownedSkins", "equippedSkins", "skinAdWatched", "discovered", "gameClub", "rank", "shopOps", "catchup",
                "descent", "petAssists", "weeklyCup", "activeDeckIndex", "teamDecks", "claimedTrialBanners", "elementTower",
            };
            foreach (var prop in jo.Properties())
            {
                if (!known.Contains(prop.Name))
                {
                    if (save.ExtraFields == null) save.ExtraFields = new Dictionary<string, JToken>();
                    save.ExtraFields[prop.Name] = prop.Value.DeepClone();
                }
            }

            return save;
        }

        public static string Serialize(SaveData save)
        {
            return JsonConvert.SerializeObject(save, Formatting.None);
        }

        private static Dictionary<string, OwnedPetData> MigrateOwnedPets(JObject raw, BalanceDatabase db)
        {
            var result = new Dictionary<string, OwnedPetData>();
            if (raw == null) return null;
            int defLv = db.Root.Defaults.InitialPetLevel;
            int defStar = db.Root.Defaults.InitialPetStar;
            foreach (var prop in raw.Properties())
            {
                if (!(prop.Value is JObject petObj)) continue;
                string mapped = MigrateCreatureId(prop.Name, db);
                if (string.IsNullOrEmpty(mapped)) continue;
                var extras = new Dictionary<string, JToken>();
                PreserveExtras(petObj, extras, "level", "star", "shards", "imprints");
                var imprints = ReadPetImprints(petObj["imprints"] as JArray);
                var candidate = new OwnedPetData
                {
                    Level = ReadInt(petObj["level"], defLv),
                    Star = ReadInt(petObj["star"], defStar),
                    Shards = Math.Max(0, ReadInt(petObj["shards"], 0)),
                    Imprints = imprints,
                    ExtraFields = extras.Count > 0 ? extras : null,
                };
                if (result.TryGetValue(mapped, out var prev))
                {
                    prev.Star = Math.Max(prev.Star, candidate.Star);
                    prev.Level = Math.Max(prev.Level, candidate.Level);
                    prev.Shards = Math.Max(prev.Shards, candidate.Shards);
                    if ((prev.Imprints == null || prev.Imprints.Count == 0) && candidate.Imprints != null && candidate.Imprints.Count > 0)
                    {
                        prev.Imprints = candidate.Imprints;
                    }
                    if (candidate.ExtraFields != null)
                    {
                        if (prev.ExtraFields == null) prev.ExtraFields = new Dictionary<string, JToken>();
                        foreach (var kv in candidate.ExtraFields) prev.ExtraFields[kv.Key] = kv.Value;
                    }
                }
                else
                {
                    result[mapped] = candidate;
                }
            }
            return result;
        }

        private static Dictionary<string, OwnedPetData> SanitizeOwned(Dictionary<string, OwnedPetData> migrated, BalanceDatabase db)
        {
            if (migrated == null) return InitialOwned(db);
            var outMap = new Dictionary<string, OwnedPetData>();
            foreach (var kv in migrated)
            {
                if (!db.PetMap.ContainsKey(kv.Key) || kv.Value == null) continue;
                int star = ClampInt(kv.Value.Star, 1, db.Root.Growth.MaxPetStar, db.Root.Defaults.InitialPetStar);
                int maxLv = db.GetStarProfile(star).MaxLevel;
                outMap[kv.Key] = new OwnedPetData
                {
                    Star = star,
                    Level = ClampInt(kv.Value.Level, 1, maxLv, db.Root.Defaults.InitialPetLevel),
                    Shards = Math.Max(0, kv.Value.Shards),
                    Imprints = kv.Value.Imprints,
                    ExtraFields = kv.Value.ExtraFields,
                };
            }
            return outMap.Count > 0 ? outMap : InitialOwned(db);
        }

        private static Dictionary<string, int> MigratePendingShards(JObject raw, BalanceDatabase db)
        {
            var map = new Dictionary<string, int>();
            if (raw == null) return map;
            foreach (var prop in raw.Properties())
            {
                string mapped = MigrateCreatureId(prop.Name, db);
                if (string.IsNullOrEmpty(mapped)) continue;
                int n = ReadInt(prop.Value, 0);
                if (n > 0) map[mapped] = (map.TryGetValue(mapped, out var prev) ? prev : 0) + n;
            }
            return map;
        }

        private static Dictionary<string, int> SanitizeShardLedger(
            Dictionary<string, int> ledger,
            Dictionary<string, OwnedPetData> owned,
            BalanceDatabase db)
        {
            var outMap = new Dictionary<string, int>();
            foreach (var kv in ledger)
            {
                if (!db.PetMap.ContainsKey(kv.Key) || owned.ContainsKey(kv.Key)) continue;
                if (kv.Value > 0) outMap[kv.Key] = kv.Value;
            }
            return outMap;
        }

        private static List<string> MigrateTeam(JArray raw, BalanceDatabase db)
        {
            if (raw == null) return null;
            var list = new List<string>();
            foreach (var tok in raw)
            {
                if (tok.Type != JTokenType.String) continue;
                string mapped = MigrateCreatureId(tok.Value<string>(), db);
                if (!string.IsNullOrEmpty(mapped)) list.Add(mapped);
            }
            return list;
        }

        private static List<string> SanitizeTeam(List<string> raw, Dictionary<string, OwnedPetData> owned, BalanceDatabase db)
        {
            int maxSize = db.Root.Defaults.TeamSize;
            if (raw != null)
            {
                var seen = new HashSet<string>();
                var valid = new List<string>();
                foreach (var id in raw)
                {
                    if (seen.Add(id) && owned.ContainsKey(id))
                    {
                        valid.Add(id);
                        if (valid.Count >= maxSize) break;
                    }
                }
                if (valid.Count > 0) return valid;
            }

            var fallback = new List<string>();
            foreach (var id in db.Root.Defaults.Team)
            {
                if (owned.ContainsKey(id))
                {
                    fallback.Add(id);
                    if (fallback.Count >= maxSize) break;
                }
            }
            if (fallback.Count > 0) return fallback;

            foreach (var id in owned.Keys)
            {
                fallback.Add(id);
                if (fallback.Count >= maxSize) break;
            }
            return fallback;
        }

        private static Dictionary<string, int> MigrateStageStars(JObject raw, int fromVersion, BalanceDatabase db)
        {
            var outMap = new Dictionary<string, int>();
            if (raw == null) return outMap;
            foreach (var prop in raw.Properties())
            {
                string id = prop.Name;
                string mapped = id;
                if (fromVersion < 5 && db.Root.Defaults.StageStarMigration != null
                    && db.Root.Defaults.StageStarMigration.TryGetValue(id, out var m))
                {
                    mapped = m;
                }
                if (!IsPersistableStarStageId(mapped, db)) continue;
                int stars = ReadInt(prop.Value, 0);
                int prev = outMap.TryGetValue(mapped, out var p) ? p : 0;
                outMap[mapped] = Math.Max(prev, stars);
            }
            return outMap;
        }

        private static bool IsPersistableStarStageId(string id, BalanceDatabase db)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (db.MainlineStageIds.Contains(id) || db.StageMap.ContainsKey(id)) return true;
            if (id.EndsWith("_elite", StringComparison.Ordinal))
            {
                string baseId = id.Substring(0, id.Length - "_elite".Length);
                if (db.MainlineStageIds.Contains(baseId)) return true;
            }
            if (TowerStageRegex.IsMatch(id)) return true;
            if (RealmStageRegex.IsMatch(id)) return true;
            return false;
        }

        private static void SanitizePetSkins(
            JArray ownedRaw,
            JObject equippedRaw,
            JObject adRaw,
            Dictionary<string, OwnedPetData> ownedPets,
            SaveData target,
            BalanceDatabase db)
        {
            var ownedSkins = new List<string>();
            var ownedSet = new HashSet<string>();
            if (ownedRaw != null)
            {
                foreach (var tok in ownedRaw)
                {
                    if (tok.Type != JTokenType.String) continue;
                    string id = tok.Value<string>();
                    if (db.GetSkin(id) != null && ownedSet.Add(id)) ownedSkins.Add(id);
                }
            }

            var equippedSkins = new Dictionary<string, string>();
            if (equippedRaw != null)
            {
                foreach (var prop in equippedRaw.Properties())
                {
                    if (prop.Value.Type != JTokenType.String) continue;
                    string skinId = prop.Value.Value<string>();
                    if (!ownedSet.Contains(skinId)) continue;
                    var skin = db.GetSkin(skinId);
                    if (skin == null || skin.PetId != prop.Name || !ownedPets.ContainsKey(prop.Name)) continue;
                    equippedSkins[prop.Name] = skinId;
                }
            }

            int adCost = db.Root.Defaults.SkinAdCost > 0 ? db.Root.Defaults.SkinAdCost : 2;
            var skinAdWatched = new Dictionary<string, int>();
            if (adRaw != null)
            {
                foreach (var prop in adRaw.Properties())
                {
                    var skin = db.GetSkin(prop.Name);
                    if (skin == null || ownedSet.Contains(prop.Name) || !ownedPets.ContainsKey(skin.PetId)) continue;
                    int count = ReadInt(prop.Value, 0);
                    if (count <= 0) continue;
                    if (count >= adCost)
                    {
                        ownedSkins.Add(prop.Name);
                        ownedSet.Add(prop.Name);
                        equippedSkins[skin.PetId] = prop.Name;
                        continue;
                    }
                    skinAdWatched[prop.Name] = count;
                }
            }

            target.OwnedSkins = ownedSkins;
            target.EquippedSkins = equippedSkins;
            target.SkinAdWatched = skinAdWatched;
        }

        private static Dictionary<string, bool> SanitizeTutorial(
            JObject raw,
            bool veteran,
            Dictionary<string, int> stars,
            BalanceDatabase db)
        {
            var validFlags = new HashSet<string>(AllTeachingFlags);
            if (db.Root.Defaults.FeatureGates != null)
            {
                foreach (var gate in db.Root.Defaults.FeatureGates.Values)
                {
                    if (!string.IsNullOrEmpty(gate.NoticeFlag)) validFlags.Add(gate.NoticeFlag);
                }
            }

            var outMap = new Dictionary<string, bool>();
            if (raw != null)
            {
                foreach (var prop in raw.Properties())
                {
                    // 保留所有合法命名的一次性教学/机制提示标记（含 starOrbHint、preemptive_shroud、preemptive_seal 及未来新增提示），
                    // 彻底避免每次重启/云档重载时把已看过的教学标记洗掉导致反复弹窗。
                    if (prop.Value.Type == JTokenType.Boolean && prop.Value.Value<bool>()
                        && (validFlags.Contains(prop.Name) || ValidTutorialFlagRegex.IsMatch(prop.Name)))
                    {
                        outMap[prop.Name] = true;
                    }
                }
            }

            if (veteran)
            {
                foreach (var flag in AllTeachingFlags) outMap[flag] = true;
            }

            if (db.Root.Defaults.FeatureGates != null)
            {
                foreach (var gate in db.Root.Defaults.FeatureGates.Values)
                {
                    if (stars.TryGetValue(gate.RequiresStageId, out int s) && s > 0 && validFlags.Contains(gate.NoticeFlag))
                    {
                        outMap[gate.NoticeFlag] = true;
                    }
                }
            }

            return outMap;
        }

        private static StaminaStateData SanitizeStamina(JObject raw, BalanceDatabase db, long nowMs)
        {
            var s = StaminaService.EmptyStaminaState(db, nowMs);
            if (raw == null) return s;
            if (raw["value"] != null && IsNumber(raw["value"]))
            {
                s.Value = Math.Max(0, ReadInt(raw["value"], s.Value));
            }
            if (raw["lastRegenMs"] != null && IsNumber(raw["lastRegenMs"]))
            {
                long ms = ReadLong(raw["lastRegenMs"], 0);
                if (ms > 0) s.LastRegenMs = ms;
            }
            PreserveExtras(raw, s.ExtraFields ?? (s.ExtraFields = new Dictionary<string, JToken>()), "value", "lastRegenMs");
            if (s.ExtraFields.Count == 0) s.ExtraFields = null;
            return s;
        }

        private static DailyStateData SanitizeDaily(JObject raw)
        {
            var d = new DailyStateData();
            if (raw == null) return d;
            d.Date = ReadString(raw["date"], "");
            d.FirstWinDate = ReadString(raw["firstWinDate"], "");
            d.RealmRuns = Math.Max(0, ReadInt(raw["realmRuns"], 0));
            if (raw["questProgress"] is JObject qp)
            {
                foreach (var p in qp.Properties())
                {
                    int n = ReadInt(p.Value, 0);
                    if (n > 0) d.QuestProgress[p.Name] = n;
                }
            }
            if (raw["questClaimed"] is JArray qc)
            {
                var seen = new HashSet<string>();
                foreach (var tok in qc)
                {
                    if (tok.Type == JTokenType.String && seen.Add(tok.Value<string>()))
                        d.QuestClaimed.Add(tok.Value<string>());
                }
            }
            if (raw["adUsage"] is JObject au)
            {
                foreach (var p in au.Properties())
                {
                    int n = ReadInt(p.Value, 0);
                    if (n > 0) d.AdUsage[p.Name] = n;
                }
            }
            PreserveExtras(raw, d.ExtraFields ?? (d.ExtraFields = new Dictionary<string, JToken>()),
                "date", "realmRuns", "questProgress", "questClaimed", "firstWinDate", "adUsage");
            if (d.ExtraFields.Count == 0) d.ExtraFields = null;
            return d;
        }

        private static CheckinStateData SanitizeCheckin(JObject raw)
        {
            var c = new CheckinStateData();
            if (raw == null) return c;
            c.LastDate = ReadString(raw["lastDate"], "");
            c.Streak = Math.Max(0, ReadInt(raw["streak"], 0));
            c.TotalDays = Math.Max(0, ReadInt(raw["totalDays"], 0));
            PreserveExtras(raw, c.ExtraFields ?? (c.ExtraFields = new Dictionary<string, JToken>()),
                "lastDate", "streak", "totalDays");
            if (c.ExtraFields.Count == 0) c.ExtraFields = null;
            return c;
        }

        private static TowerStateData SanitizeTower(JObject raw)
        {
            var t = new TowerStateData();
            if (raw == null) return t;
            t.BestFloor = Math.Max(0, ReadInt(raw["bestFloor"], 0));
            t.RunFloor = Math.Max(1, ReadInt(raw["runFloor"], 1));
            double hpPct = ReadDouble(raw["runHpPct"], 1.0);
            t.RunHpPct = Math.Min(1.0, Math.Max(0.0, double.IsNaN(hpPct) || double.IsInfinity(hpPct) ? 1.0 : hpPct));
            t.RunEnded = raw["runEnded"]?.Type == JTokenType.Boolean && raw["runEnded"].Value<bool>();
            ReadNonNegIntMap(raw["runCharges"] as JObject, t.RunCharges, allowZero: true);
            t.ResetDate = ReadString(raw["resetDate"], "");
            t.ResetsUsed = Math.Max(0, ReadInt(raw["resetsUsed"], 0));
            if (raw["claimedMilestones"] is JArray cm)
            {
                var seen = new HashSet<int>();
                foreach (var tok in cm)
                {
                    int n = ReadInt(tok, 0);
                    if (n > 0 && seen.Add(n)) t.ClaimedMilestones.Add(n);
                }
            }
            ReadNonNegIntMap(raw["runBlesses"] as JObject, t.RunBlesses, allowZero: false);
            t.RunReachedFloor = Math.Max(0, ReadInt(raw["runReachedFloor"], 0));
            t.Coins = Math.Max(0, ReadInt(raw["coins"], 0));
            t.CoinDate = ReadString(raw["coinDate"], "");
            t.CoinBaseToday = Math.Max(0, ReadInt(raw["coinBaseToday"], 0));
            ReadNonNegIntMap(raw["legacy"] as JObject, t.Legacy, allowZero: false);
            t.RunRerollsLeft = Math.Max(0, ReadInt(raw["runRerollsLeft"], 0));
            ReadNonNegIntMap(raw["exchangeUsed"] as JObject, t.ExchangeUsed, allowZero: false);
            if (raw["runPaths"] is JArray rp)
            {
                foreach (var tok in rp)
                {
                    if (tok.Type == JTokenType.String) t.RunPaths.Add(tok.Value<string>());
                }
            }
            t.RunPathsFloor = Math.Max(0, ReadInt(raw["runPathsFloor"], 0));
            t.RunPathKind = ReadString(raw["runPathKind"], "");
            PreserveExtras(raw, t.ExtraFields ?? (t.ExtraFields = new Dictionary<string, JToken>()),
                "bestFloor", "runFloor", "runHpPct", "runCharges", "runEnded", "resetDate",
                "resetsUsed", "claimedMilestones", "runBlesses", "runReachedFloor", "coins",
                "coinDate", "coinBaseToday", "legacy", "runRerollsLeft", "exchangeUsed",
                "runPaths", "runPathsFloor", "runPathKind");
            if (t.ExtraFields.Count == 0) t.ExtraFields = null;
            return t;
        }

        private static RankStateData SanitizeRank(JObject raw)
        {
            var r = new RankStateData();
            if (raw == null) return r;
            r.LikeDate = ReadString(raw["likeDate"], "");
            r.DailyLikes = Math.Max(0, ReadInt(raw["dailyLikes"], 0));
            if (raw["likedIds"] is JArray arr)
            {
                var seen = new HashSet<string>();
                foreach (var tok in arr)
                {
                    if (tok.Type != JTokenType.String) continue;
                    string id = tok.Value<string>();
                    if (!string.IsNullOrEmpty(id) && seen.Add(id)) r.LikedIds.Add(id);
                }
            }
            r.TowerMask = Math.Max(0, ReadInt(raw["towerMask"], 0));
            r.StageMask = Math.Max(0, ReadInt(raw["stageMask"], 0));
            r.PowerMask = Math.Max(0, ReadInt(raw["powerMask"], 0));
            r.CodexMask = Math.Max(0, ReadInt(raw["codexMask"], 0));
            PreserveExtras(raw, r.ExtraFields ?? (r.ExtraFields = new Dictionary<string, JToken>()),
                "likeDate", "dailyLikes", "likedIds", "towerMask", "stageMask", "powerMask", "codexMask");
            if (r.ExtraFields.Count == 0) r.ExtraFields = null;
            return r;
        }

        private static ShopLiveOpsData SanitizeShopOps(JObject raw)
        {
            var s = new ShopLiveOpsData();
            if (raw == null) return s;
            s.SkinMilestoneMask = Math.Max(0, ReadInt(raw["skinMilestoneMask"], 0));
            s.SkinTrialId = ReadString(raw["skinTrialId"], "");
            s.SkinTrialUses = Math.Max(0, ReadInt(raw["skinTrialUses"], 0));
            ReadUniqueStringList(raw["trialClaimedSkins"] as JArray, s.TrialClaimedSkins);
            s.DailyDate = ReadString(raw["dailyDate"], "");
            s.DailyFreeClaimed = raw["dailyFreeClaimed"] != null && raw["dailyFreeClaimed"].Type == JTokenType.Boolean && raw["dailyFreeClaimed"].Value<bool>();
            s.DailyAdBundleCount = Math.Max(0, ReadInt(raw["dailyAdBundleCount"], 0));
            s.DailyDealClaimed = raw["dailyDealClaimed"] != null && raw["dailyDealClaimed"].Type == JTokenType.Boolean && raw["dailyDealClaimed"].Value<bool>();
            s.WeeklyKey = ReadString(raw["weeklyKey"], "");
            s.WeeklyTenPullClaimed = raw["weeklyTenPullClaimed"] != null && raw["weeklyTenPullClaimed"].Type == JTokenType.Boolean && raw["weeklyTenPullClaimed"].Value<bool>();
            s.WeeklyElementBoxCount = Math.Max(0, ReadInt(raw["weeklyElementBoxCount"], 0));
            s.WeeklyTowerBoxClaimed = raw["weeklyTowerBoxClaimed"] != null && raw["weeklyTowerBoxClaimed"].Type == JTokenType.Boolean && raw["weeklyTowerBoxClaimed"].Value<bool>();
            s.NewbieOfferStartMs = Math.Max(0L, ReadLong(raw["newbieOfferStartMs"], 0L));
            s.NewbieOfferClaimed = raw["newbieOfferClaimed"] != null && raw["newbieOfferClaimed"].Type == JTokenType.Boolean && raw["newbieOfferClaimed"].Value<bool>();
            s.NewbieTier2Claimed = raw["newbieTier2Claimed"] != null && raw["newbieTier2Claimed"].Type == JTokenType.Boolean && raw["newbieTier2Claimed"].Value<bool>();
            s.NewbieSelectedSkin = ReadString(raw["newbieSelectedSkin"], "");
            s.LastPopupDate = ReadString(raw["lastPopupDate"], "");
            s.PopupCountToday = Math.Max(0, ReadInt(raw["popupCountToday"], 0));
            if (raw["triggerCooldowns"] is JObject cdObj)
            {
                foreach (var p in cdObj.Properties())
                {
                    if (IsNumber(p.Value)) s.TriggerCooldowns[p.Name] = Math.Max(0L, ReadLong(p.Value, 0L));
                }
            }
            s.ConsecutiveFailStage = ReadString(raw["consecutiveFailStage"], "");
            s.ConsecutiveFailCount = Math.Max(0, ReadInt(raw["consecutiveFailCount"], 0));
            ReadUniqueStringList(raw["offerClaimedIds"] as JArray, s.OfferClaimedIds);
            s.VaultOfferId = ReadString(raw["vaultOfferId"], "");
            s.VaultOfferExpireMs = Math.Max(0L, ReadLong(raw["vaultOfferExpireMs"], 0L));
            PreserveExtras(raw, s.ExtraFields ?? (s.ExtraFields = new Dictionary<string, JToken>()),
                "skinMilestoneMask", "skinTrialId", "skinTrialUses", "trialClaimedSkins",
                "dailyDate", "dailyFreeClaimed", "dailyAdBundleCount", "dailyDealClaimed",
                "weeklyKey", "weeklyTenPullClaimed", "weeklyElementBoxCount", "weeklyTowerBoxClaimed",
                "newbieOfferStartMs", "newbieOfferClaimed", "newbieTier2Claimed", "newbieSelectedSkin",
                "lastPopupDate", "popupCountToday", "triggerCooldowns",
                "consecutiveFailStage", "consecutiveFailCount", "offerClaimedIds",
                "vaultOfferId", "vaultOfferExpireMs");
            if (s.ExtraFields.Count == 0) s.ExtraFields = null;
            return s;
        }

        private static CatchupStateData SanitizeCatchup(JObject raw, Dictionary<string, int> stars, BalanceDatabase db, long nowMs)
        {
            var c = new CatchupStateData();
            int normalCleared = 0;
            if (stars != null)
            {
                string eliteSuffix = db?.Root?.EliteMode?.IdSuffix ?? "_elite";
                foreach (var kv in stars)
                {
                    if (kv.Value > 0 && !string.IsNullOrEmpty(kv.Key) && !kv.Key.EndsWith(eliteSuffix, StringComparison.Ordinal))
                        normalCleared++;
                }
            }

            if (raw == null)
            {
                if (normalCleared >= 48)
                {
                    // 老服既有满六章老玩家：直接视作已毕业，不打扰主页、不注入追赶膨胀
                    c.FirstSeenMs = Math.Max(1L, nowMs - 15L * 24 * 3600 * 1000L);
                    c.Graduated = true;
                    c.GraduationClaimed = true;
                }
                else
                {
                    c.FirstSeenMs = nowMs;
                }
                return c;
            }

            long firstSeen = ReadLong(raw["firstSeenMs"], 0L);
            c.FirstSeenMs = firstSeen > 0 ? firstSeen : nowMs;
            c.CohortId = Math.Max(0, ReadInt(raw["cohortId"], 0));
            c.Graduated = raw["graduated"] != null && raw["graduated"].Type == JTokenType.Boolean && raw["graduated"].Value<bool>();
            c.GraduationClaimed = raw["graduationClaimed"] != null && raw["graduationClaimed"].Type == JTokenType.Boolean && raw["graduationClaimed"].Value<bool>();
            c.GoalClaimedMask = Math.Max(0, ReadInt(raw["goalClaimedMask"], 0));
            c.WeeklyRewardClaimedWeek = ReadString(raw["weeklyRewardClaimedWeek"], "");
            c.AssistDate = ReadString(raw["assistDate"], "");
            c.AssistFreeUsed = Math.Max(0, ReadInt(raw["assistFreeUsed"], 0));
            c.AssistAdUsed = Math.Max(0, ReadInt(raw["assistAdUsed"], 0));
            string assistPetId = ReadString(raw["activeAssistPetId"], "");
            if (!string.IsNullOrEmpty(assistPetId) && db != null && db.PetMap.ContainsKey(assistPetId))
            {
                c.ActiveAssistPetId = assistPetId;
                c.ActiveAssistLevel = Math.Max(1, Math.Min(200, ReadInt(raw["activeAssistLevel"], 1)));
                c.ActiveAssistStar = Math.Max(1, Math.Min(10, ReadInt(raw["activeAssistStar"], 1)));
                c.ActiveAssistOwnerName = ReadString(raw["activeAssistOwnerName"], "");
                c.ActiveAssistOwnerId = ReadString(raw["activeAssistOwnerId"], "");
            }
            PreserveExtras(raw, c.ExtraFields ?? (c.ExtraFields = new Dictionary<string, JToken>()),
                "firstSeenMs", "cohortId", "graduated", "graduationClaimed", "goalClaimedMask",
                "weeklyRewardClaimedWeek", "assistDate", "assistFreeUsed", "assistAdUsed",
                "activeAssistPetId", "activeAssistLevel", "activeAssistStar",
                "activeAssistOwnerName", "activeAssistOwnerId");
            if (c.ExtraFields.Count == 0) c.ExtraFields = null;
            return c;
        }

        private static List<string> ReadPetImprints(JArray arr)
        {
            if (arr == null || arr.Count == 0) return null;
            var list = new List<string>(Math.Min(arr.Count, 3));
            bool anyNonEmpty = false;
            for (int i = 0; i < arr.Count && i < 3; i++)
            {
                string id = arr[i]?.Type == JTokenType.String ? (arr[i].Value<string>() ?? "") : "";
                if (!string.IsNullOrEmpty(id)) anyNonEmpty = true;
                list.Add(id);
            }
            return anyNonEmpty ? list : null;
        }

        private static GameClubStateData SanitizeGameClub(JObject raw)
        {
            var g = new GameClubStateData();
            if (raw == null) return g;
            g.SyncDate = ReadString(raw["syncDate"], "");
            g.Joined = ReadBool(raw["joined"]);
            g.Seen = ReadBool(raw["seen"]);
            g.DayLikes = Math.Max(0, ReadInt(raw["dayLikes"], 0));
            g.DayComments = Math.Max(0, ReadInt(raw["dayComments"], 0));
            g.DayPosts = Math.Max(0, ReadInt(raw["dayPosts"], 0));
            g.TotalLikes = Math.Max(0, ReadInt(raw["totalLikes"], 0));
            g.TotalComments = Math.Max(0, ReadInt(raw["totalComments"], 0));
            g.TotalPosts = Math.Max(0, ReadInt(raw["totalPosts"], 0));
            g.OnceClaimedMask = Math.Max(0, ReadInt(raw["onceClaimedMask"], 0));
            g.DailyClaimedMask = Math.Max(0, ReadInt(raw["dailyClaimedMask"], 0));
            PreserveExtras(raw, g.ExtraFields ?? (g.ExtraFields = new Dictionary<string, JToken>()),
                "syncDate", "joined", "seen", "dayLikes", "dayComments", "dayPosts",
                "totalLikes", "totalComments", "totalPosts", "onceClaimedMask", "dailyClaimedMask");
            if (g.ExtraFields.Count == 0) g.ExtraFields = null;
            return g;
        }

        private static DescentStateData SanitizeDescent(JObject raw)
        {
            var d = new DescentStateData();
            if (raw == null) return d;
            d.Date = ReadString(raw["date"], "");
            d.DailyWins = Math.Max(0, ReadInt(raw["dailyWins"], 0));
            ReadUniqueStringList(raw["firstClearedKeys"] as JArray, d.FirstClearedKeys);
            ReadNonNegIntMap(raw["bestTurns"] as JObject, d.BestTurns, allowZero: false);
            ReadUniqueStringList(raw["speedMedals"] as JArray, d.SpeedMedals);
            PreserveExtras(raw, d.ExtraFields ?? (d.ExtraFields = new Dictionary<string, JToken>()),
                "date", "dailyWins", "firstClearedKeys", "bestTurns", "speedMedals");
            if (d.ExtraFields.Count == 0) d.ExtraFields = null;
            return d;
        }

        private static Dictionary<string, string> SanitizePetAssists(
            JObject raw,
            Dictionary<string, OwnedPetData> owned,
            BalanceDatabase db)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            if (raw == null) return map;
            var usedAssists = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in raw.Properties())
            {
                if (p.Value?.Type != JTokenType.String) continue;
                string hostId = MigrateCreatureId(p.Name, db);
                string assistId = MigrateCreatureId(p.Value.Value<string>(), db);
                if (string.IsNullOrEmpty(hostId) || string.IsNullOrEmpty(assistId) || hostId == assistId) continue;
                if (!owned.ContainsKey(hostId) || !owned.ContainsKey(assistId)) continue;
                if (!usedAssists.Add(assistId)) continue;
                map[hostId] = assistId;
            }
            return map;
        }

        private static WeeklyCupStateData SanitizeWeeklyCup(JObject raw)
        {
            var w = new WeeklyCupStateData();
            if (raw == null) return w;
            w.WeekKey = ReadString(raw["weekKey"], "");
            w.BestScore = Math.Max(0, ReadInt(raw["bestScore"], 0));
            w.ClaimedMask = Math.Max(0, ReadInt(raw["claimedMask"], 0));
            w.Runs = Math.Max(0, ReadInt(raw["runs"], 0));
            w.Crowns = Math.Max(0, ReadInt(raw["crowns"], 0));
            ReadUniqueStringList(raw["crownedWeeks"] as JArray, w.CrownedWeeks);
            PreserveExtras(raw, w.ExtraFields ?? (w.ExtraFields = new Dictionary<string, JToken>()),
                "weekKey", "bestScore", "claimedMask", "runs", "crowns", "crownedWeeks");
            if (w.ExtraFields.Count == 0) w.ExtraFields = null;
            return w;
        }

        private static List<SavedTeamDeckData> SanitizeTeamDecks(
            JArray raw,
            Dictionary<string, OwnedPetData> owned,
            BalanceDatabase db)
        {
            var list = new List<SavedTeamDeckData>();
            if (raw == null) return list;
            foreach (var tok in raw)
            {
                if (!(tok is JObject obj)) continue;
                var deck = new SavedTeamDeckData
                {
                    Name = ReadString(obj["name"], ""),
                    Team = new List<string>(),
                    PetAssists = SanitizePetAssists(obj["petAssists"] as JObject, owned, db),
                };
                var seen = new HashSet<string>(StringComparer.Ordinal);
                if (obj["team"] is JArray tArr)
                {
                    foreach (var t in tArr)
                    {
                        if (t.Type != JTokenType.String) continue;
                        string mapped = MigrateCreatureId(t.Value<string>(), db);
                        if (!string.IsNullOrEmpty(mapped) && owned.ContainsKey(mapped) && seen.Add(mapped))
                        {
                            deck.Team.Add(mapped);
                            if (deck.Team.Count >= db.Root.Defaults.TeamSize) break;
                        }
                    }
                }
                PreserveExtras(obj, deck.ExtraFields ?? (deck.ExtraFields = new Dictionary<string, JToken>()),
                    "name", "team", "petAssists");
                if (deck.ExtraFields.Count == 0) deck.ExtraFields = null;
                list.Add(deck);
            }
            return list;
        }

        private static ElementTowerStateData SanitizeElementTower(JObject raw)
        {
            var et = new ElementTowerStateData();
            if (raw == null) return et;
            if (raw["bestFloors"] is JObject bf)
            {
                foreach (var p in bf.Properties())
                {
                    if (!IsNumber(p.Value)) continue;
                    int fl = Math.Max(0, Math.Min(30, ReadInt(p.Value, 0)));
                    if (fl > 0) et.BestFloors[p.Name] = fl;
                }
            }
            int sum = 0;
            foreach (var kv in et.BestFloors) sum += kv.Value;
            et.ClearedTotal = Math.Max(sum, Math.Max(0, ReadInt(raw["clearedTotal"], 0)));
            PreserveExtras(raw, et.ExtraFields ?? (et.ExtraFields = new Dictionary<string, JToken>()),
                "bestFloors", "clearedTotal");
            if (et.ExtraFields.Count == 0) et.ExtraFields = null;
            return et;
        }

        private static List<string> SanitizeUniqueStringList(JArray arr)
        {
            var list = new List<string>();
            ReadUniqueStringList(arr, list);
            return list;
        }

        private static bool ReadBool(JToken tok) =>
            tok != null && tok.Type == JTokenType.Boolean && tok.Value<bool>();

        private static void ReadUniqueStringList(JArray arr, List<string> dst)
        {
            if (arr == null || dst == null) return;
            var seen = new HashSet<string>(dst);
            foreach (var tok in arr)
            {
                if (tok.Type != JTokenType.String) continue;
                string v = tok.Value<string>();
                if (!string.IsNullOrEmpty(v) && seen.Add(v)) dst.Add(v);
            }
        }

        private static void ReadNonNegIntMap(JObject src, Dictionary<string, int> dst, bool allowZero)
        {
            if (src == null) return;
            foreach (var p in src.Properties())
            {
                if (!IsNumber(p.Value)) continue;
                int n = ReadInt(p.Value, -1);
                if (allowZero ? n >= 0 : n > 0) dst[p.Name] = n;
            }
        }

        private static int CountNonInitial(Dictionary<string, OwnedPetData> owned, BalanceDatabase db)
        {
            var defaults = new HashSet<string>(db.Root.Defaults.Team);
            int c = 0;
            foreach (var id in owned.Keys)
            {
                if (!defaults.Contains(id)) c++;
            }
            return c;
        }

        private static void PreserveExtras(JObject src, Dictionary<string, JToken> dst, params string[] knownKeys)
        {
            var known = new HashSet<string>(knownKeys);
            foreach (var prop in src.Properties())
            {
                if (!known.Contains(prop.Name)) dst[prop.Name] = prop.Value.DeepClone();
            }
        }

        private static bool IsNumber(JToken tok) =>
            tok != null && (tok.Type == JTokenType.Integer || tok.Type == JTokenType.Float);

        private static int ReadInt(JToken tok, int fallback)
        {
            if (!IsNumber(tok)) return fallback;
            double d = tok.Value<double>();
            return double.IsNaN(d) || double.IsInfinity(d) ? fallback : (int)Math.Floor(d);
        }

        private static long ReadLong(JToken tok, long fallback)
        {
            if (!IsNumber(tok)) return fallback;
            double d = tok.Value<double>();
            return double.IsNaN(d) || double.IsInfinity(d) ? fallback : (long)Math.Floor(d);
        }

        private static double ReadDouble(JToken tok, double fallback)
        {
            return IsNumber(tok) ? tok.Value<double>() : fallback;
        }

        private static string ReadString(JToken tok, string fallback)
        {
            return tok != null && tok.Type == JTokenType.String ? tok.Value<string>() : fallback;
        }

        private static int ClampInt(int v, int min, int max, int fallback)
        {
            if (v < min || v > max) return Math.Min(max, Math.Max(min, v == 0 ? fallback : v));
            return v;
        }
    }
}
