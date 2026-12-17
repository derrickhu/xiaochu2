using System;
using System.Collections.Generic;
using PetTower.Backend;
using PetTower.Data;
using UnityEngine;

namespace PetTower.Gameplay
{
    public sealed class GachaPullOutcome
    {
        public string PetId;
        public int Rarity;
        public bool Duplicate;
        public int Shards;
        public int Universal;
        public bool Pity;
        public bool UrPity;
        public bool Featured;
    }

    public readonly struct GachaPullCostBreakdown
    {
        public readonly bool CanAfford;
        public readonly int TicketsUsed;
        public readonly int LingyuUsed;

        public GachaPullCostBreakdown(bool canAfford, int ticketsUsed, int lingyuUsed)
        {
            CanAfford = canAfford;
            TicketsUsed = ticketsUsed;
            LingyuUsed = lingyuUsed;
        }
    }

    /// <summary>
    /// 抽卡服务（统一单抽口径：1 张召唤券 = 1 抽 = 100 灵玉；10 张召唤券 = 1 次十连，支持券+灵玉混扣）：
    /// - 动态按 gachaRate 归一抽取
    /// - 独立双保底：50 抽 SSR+ 硬保底（gachaSinceHigh）+ 100 抽 UR 天井（gachaSinceUr）
    /// - 十连至少一只 SR+（tenPullFloorRarity = 2）
    /// - UP 池按 featuredTierShare 反解权重
    /// - 重复宠自动转本体碎片 + SSR/UR 额外通用碎片
    /// </summary>
    public static class GachaService
    {
        public const int TicketsPerPull = 1;
        public const int TicketsPerTenPull = 10;

        /// <summary>
        /// 统一召唤费用解算（1 张召唤券 = 1 抽 = singleCost 灵玉）：
        /// - 单抽：优先扣 1 张召唤券，不足则扣 singleCost 灵玉；
        /// - 十连：优先扣满 10 张召唤券；持有 1~9 张时自动支持「全扣召唤券 + 剩余灵玉补差」，杜绝 7/10 张卡手。
        /// </summary>
        public static GachaPullCostBreakdown ResolvePullCost(int count, int tickets, int lingyu, int singleCost, int tenCost)
        {
            int safeTickets = Math.Max(0, tickets);
            int safeLingyu = Math.Max(0, lingyu);
            int sCost = Math.Max(1, singleCost);
            int tCost = Math.Max(1, tenCost);

            if (count == 10)
            {
                if (safeTickets >= TicketsPerTenPull)
                    return new GachaPullCostBreakdown(true, TicketsPerTenPull, 0);
                if (safeTickets > 0)
                {
                    int remainPulls = TicketsPerTenPull - safeTickets;
                    int needLingyu = Math.Min(tCost, remainPulls * sCost);
                    return new GachaPullCostBreakdown(safeLingyu >= needLingyu, safeTickets, needLingyu);
                }
                return new GachaPullCostBreakdown(safeLingyu >= tCost, 0, tCost);
            }

            if (safeTickets >= TicketsPerPull)
                return new GachaPullCostBreakdown(true, TicketsPerPull, 0);
            return new GachaPullCostBreakdown(safeLingyu >= sCost, 0, sCost);
        }

        /// <summary>
        /// 账号首抽（1-1 首通赠券）精选高爆发直伤 SSR 池：
        /// 100% 触发九霄天雷逆袭劈落 + 全身特写 + 专属语音，且进 1-2 开大立即可见高额直伤（杜绝抽到纯治疗或第 1 章免费宠 pet_017）。
        /// </summary>
        public static readonly string[] FirstSummonCuratedSsrPool = { "pet_043", "pet_011", "pet_055", "pet_070" };

        private static PetDef PickCuratedFirstSummonPet(System.Random rng, List<PetDef> pool, BalanceDatabase db, PlayerData pd)
        {
            var cands = new List<PetDef>(FirstSummonCuratedSsrPool.Length);
            for (int i = 0; i < FirstSummonCuratedSsrPool.Length; i++)
            {
                var p = db.GetPet(FirstSummonCuratedSsrPool[i]);
                if (p == null) continue;
                bool inPool = false;
                for (int j = 0; j < pool.Count; j++) { if (pool[j].Id == p.Id) { inPool = true; break; } }
                if (inPool && !pd.IsOwned(p.Id)) cands.Add(p);
            }
            if (cands.Count > 0) return cands[rng.Next(cands.Count)];
            return null;
        }

        public static List<GachaPullOutcome> Pull(int count, bool free = false, System.Random rng = null, string elementFilter = null)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var g = db.Root.Economy.Gacha;
            var banner = db.Root.GachaBanner;
            rng = rng ?? new System.Random();

            if (!free)
            {
                var cost = ResolvePullCost(count, pd.Tickets, pd.Lingyu, g.SingleCost, g.TenCost);
                if (!cost.CanAfford) return null;
                if (cost.TicketsUsed > 0 && !pd.SpendTickets(cost.TicketsUsed)) return null;
                if (cost.LingyuUsed > 0 && !pd.SpendLingyu(cost.LingyuUsed))
                {
                    if (cost.TicketsUsed > 0) pd.AddTickets(cost.TicketsUsed);
                    return null;
                }
            }

            var pool = new List<PetDef>();
            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                var p = db.Root.Pets[i];
                if (string.IsNullOrEmpty(elementFilter) || p.Element == elementFilter) pool.Add(p);
            }
            if (pool.Count == 0) pool.AddRange(db.Root.Pets);

            var raw = pd.Raw;
            var outcomes = new List<GachaPullOutcome>(count);
            var seenInBatch = new HashSet<string>();

            for (int i = 0; i < count; i++)
            {
                bool isFirstAccountPull = !pd.IsTutorialDone("firstSummonGuarantee");
                bool isLastOfTen = count == 10 && i == 9;
                bool hasFloor = false;
                for (int k = 0; k < outcomes.Count; k++)
                {
                    if (outcomes[k].Rarity >= g.TenPullFloorRarity) { hasFloor = true; break; }
                }
                int minRarity = isFirstAccountPull
                    ? 3
                    : (isLastOfTen && !hasFloor ? g.TenPullFloorRarity : 1);

                bool urPity = raw.GachaSinceUr + 1 >= g.PityUr;
                bool ssrPity = raw.GachaSinceHigh + 1 >= g.PitySsr;
                int floor = urPity ? 4 : (ssrPity ? 3 : minRarity);

                int rarity = isFirstAccountPull && !urPity ? 3 : RollRarity(rng, floor, db);
                if (rarity >= 3) raw.GachaSinceHigh = 0; else raw.GachaSinceHigh++;
                if (rarity >= 4) raw.GachaSinceUr = 0; else raw.GachaSinceUr++;

                PetDef pet = (isFirstAccountPull && rarity == 3)
                    ? (PickCuratedFirstSummonPet(rng, pool, db, pd) ?? PickPetOfRarity(rng, rarity, pool, banner))
                    : PickPetOfRarity(rng, rarity, pool, banner);
                if (isFirstAccountPull)
                {
                    pd.MarkTutorialDone("firstSummonGuarantee");
                    if (pet != null) pd.SetFirstSummonPetId(pet.Id);
                    Backend.AnalyticsService.Instance.TrackTutorialStep("first_summon_done", new Dictionary<string, object>
                    {
                        ["pet_id"] = pet?.Id ?? "",
                        ["rarity"] = pet?.Rarity ?? rarity,
                    });
                }
                bool duplicate = pd.IsOwned(pet.Id) || seenInBatch.Contains(pet.Id);
                seenInBatch.Add(pet.Id);

                int shards = 0;
                int universal = 0;
                if (duplicate)
                {
                    shards = g.DuplicateShards != null && g.DuplicateShards.TryGetValue(pet.Rarity.ToString(), out int s) ? s : 5;
                    universal = g.DuplicateUniversal != null && g.DuplicateUniversal.TryGetValue(pet.Rarity.ToString(), out int u) ? u : 0;
                    pd.AddPetShards(pet.Id, shards);
                    if (universal > 0) pd.AddUniversalShards(universal);
                }
                else
                {
                    pd.UnlockPet(pet.Id);
                }

                bool featured = IsFeatured(pet.Id, banner);
                outcomes.Add(new GachaPullOutcome
                {
                    PetId = pet.Id,
                    Rarity = pet.Rarity,
                    Duplicate = duplicate,
                    Shards = shards,
                    Universal = universal,
                    Pity = ssrPity,
                    UrPity = urPity,
                    Featured = featured,
                });
            }

            pd.Save();
            pd.ReportQuest("gachaPull", count);
            return outcomes;
        }

        public static bool IsFeatured(string petId, GachaBannerDef banner)
        {
            if (banner == null || string.IsNullOrEmpty(petId)) return false;
            if (banner.FeaturedUr == petId) return true;
            return banner.FeaturedSsr != null && banner.FeaturedSsr.Contains(petId);
        }

        private static int RollRarity(System.Random rng, int minRarity, BalanceDatabase db)
        {
            var tiers = new List<(int tier, double rate)>();
            double total = 0;
            foreach (var kv in db.Root.Rarities.Profiles)
            {
                if (kv.Value.Tier < minRarity || kv.Value.GachaRate <= 0) continue;
                tiers.Add((kv.Value.Tier, kv.Value.GachaRate));
                total += kv.Value.GachaRate;
            }
            if (tiers.Count == 0 || total <= 0) return Math.Max(1, minRarity);
            double r = rng.NextDouble() * total;
            for (int i = 0; i < tiers.Count; i++)
            {
                r -= tiers[i].rate;
                if (r <= 0) return tiers[i].tier;
            }
            return tiers[tiers.Count - 1].tier;
        }

        private static PetDef PickPetOfRarity(System.Random rng, int rarity, List<PetDef> pool, GachaBannerDef banner)
        {
            var cands = new List<PetDef>();
            for (int i = 0; i < pool.Count; i++) if (pool[i].Rarity == rarity) cands.Add(pool[i]);
            if (cands.Count == 0) return pool[0];

            int n = cands.Count;
            int k = 0;
            for (int i = 0; i < n; i++) if (IsFeatured(cands[i].Id, banner)) k++;
            double share = banner != null ? Math.Min(0.95, Math.Max(0.0, banner.FeaturedTierShare)) : 0.0;
            double upWeight = (k > 0 && k < n && share > 0) ? (share * (n - k)) / (k * (1.0 - share)) : 1.0;

            double total = 0;
            var weights = new double[n];
            for (int i = 0; i < n; i++)
            {
                weights[i] = IsFeatured(cands[i].Id, banner) ? upWeight : 1.0;
                total += weights[i];
            }
            double roll = rng.NextDouble() * total;
            for (int i = 0; i < n; i++)
            {
                roll -= weights[i];
                if (roll <= 0) return cands[i];
            }
            return cands[n - 1];
        }
    }

    /// <summary>
    /// 五行秘境服务（1:1 对齐 src/balance/secretRealm.ts）。
    /// </summary>
    public static class SecretRealmService
    {
        public static bool IsOpenToday(RealmDef realm, DateTime? now = null)
        {
            if (realm == null) return false;
            var dt = now ?? DateTime.Now;
            int dow = (int)dt.DayOfWeek; // 0=Sun, 6=Sat
            var cfg = BalanceDatabase.Instance.Root.SecretRealm?.Config;
            if (cfg?.WeekendDays != null && cfg.WeekendDays.Contains(dow)) return true;
            switch (dow)
            {
                case 1: return realm.Element == "metal";
                case 2: return realm.Element == "wood";
                case 3: return realm.Element == "water";
                case 4: return realm.Element == "fire";
                case 5: return realm.Element == "earth";
                default: return true;
            }
        }

        public static RealmTierDef ResolveTier(int tier, int clearedChapters)
        {
            var sr = BalanceDatabase.Instance.Root.SecretRealm;
            RealmTierDef baseTier = sr.Tiers[0];
            for (int i = 0; i < sr.Tiers.Count; i++) if (sr.Tiers[i].Tier == tier) { baseTier = sr.Tiers[i]; break; }
            if (!baseTier.DynamicScale) return baseTier;

            // Tier 4「绝境」：独立后期高难动态缩放区间（第 14 章 ~ 终章第 24 章），奖励与难度严格高于 3 阶高阶封顶
            if (baseTier.Tier >= 4)
            {
                int minScale4 = Math.Max(baseTier.ScaleChapter, sr.Config.HighScaleMin);
                int maxScale4 = Math.Max(minScale4 + 1, BalanceDatabase.Instance.Root.Meta.ChapterCount);
                int scale4 = Math.Max(minScale4, Math.Min(maxScale4, clearedChapters));
                double t4 = (double)(scale4 - minScale4) / Math.Max(1, maxScale4 - minScale4);
                const double maxLingyu4 = 76.0;
                const double maxCoins4 = 1880.0;
                const double maxDiff4 = 1.56;
                const double maxTurn4 = 20.0;

                return new RealmTierDef
                {
                    Tier = baseTier.Tier,
                    Name = baseTier.Name,
                    UnlockChapter = baseTier.UnlockChapter,
                    ScaleChapter = scale4,
                    DynamicScale = true,
                    Lingyu = Formulas.JsRoundInt(baseTier.Lingyu + (maxLingyu4 - baseTier.Lingyu) * t4),
                    Coins = Formulas.JsRoundInt(baseTier.Coins + (maxCoins4 - baseTier.Coins) * t4),
                    Difficulty = Formulas.JsRoundInt((baseTier.Difficulty + (maxDiff4 - baseTier.Difficulty) * t4) * 100.0) / 100.0,
                    StarTurnLimit = Formulas.JsRoundInt(baseTier.StarTurnLimit + (maxTurn4 - baseTier.StarTurnLimit) * t4),
                };
            }

            // Tier 3「高阶」保持原第 8~16 章基准区间（向下 100% 兼容 16 章封顶奖励 48 灵玉 / 1100 币）
            int minScale = sr.Config.HighScaleMin;
            int maxScale = Math.Max(minScale + 1, Math.Min(16, BalanceDatabase.Instance.Root.Meta.ChapterCount));
            int scale = Math.Max(minScale, Math.Min(maxScale, clearedChapters));
            double t = (double)(scale - minScale) / Math.Max(1, maxScale - minScale);
            var maxR = sr.Config.HighScaleMaxReward;

            return new RealmTierDef
            {
                Tier = baseTier.Tier,
                Name = baseTier.Name,
                UnlockChapter = baseTier.UnlockChapter,
                ScaleChapter = scale,
                DynamicScale = true,
                Lingyu = Formulas.JsRoundInt(baseTier.Lingyu + (maxR.Lingyu - baseTier.Lingyu) * t),
                Coins = Formulas.JsRoundInt(baseTier.Coins + (maxR.Coins - baseTier.Coins) * t),
                Difficulty = Formulas.JsRoundInt((baseTier.Difficulty + (maxR.Difficulty - baseTier.Difficulty) * t) * 100.0) / 100.0,
                StarTurnLimit = Formulas.JsRoundInt(baseTier.StarTurnLimit + (maxR.StarTurnLimit - baseTier.StarTurnLimit) * t),
            };
        }

        public static StageDef BuildAndRegisterRealmStage(RealmDef realm, int tier)
        {
            var db = BalanceDatabase.Instance;
            var t = ResolveTier(tier, PlayerData.Instance.ClearedChapterCount);
            var waves = new List<ResolvedWaveDef>();
            for (int i = 0; i < realm.WaveMobs.Count; i++)
            {
                var mob = db.GetMob(realm.WaveMobs[i]);
                if (mob != null) waves.Add(new ResolvedWaveDef { Def = mob });
            }
            string id = $"{realm.Id}_t{t.Tier}";
            var st = new StageDef
            {
                Id = id,
                Chapter = t.ScaleChapter,
                Index = t.Tier,
                Name = $"{realm.Name}·{t.Name}",
                Element = realm.Element,
                Type = "dailyResource",
                DropTableId = db.Root.SecretRealm.Config.DropTableId,
                Difficulty = t.Difficulty,
                IsBoss = false,
                StarTurnLimit = t.StarTurnLimit,
                Mechanics = new List<string>(),
                HintTags = new List<string>(),
                HintText = realm.Hint,
                DisplayLabel = $"{realm.Name}·{t.Name}",
                Waves = waves,
            };
            db.RegisterExtraStage(st);
            return st;
        }
    }

    public sealed class TowerLegacyFx
    {
        public int PickCount = 3;
        public int RerollsPerRun;
        public double TierBoost = 1.0;
        public int StartBlesses;
        public int CheckpointEvery = 5;
        public int BonusFreeResets;
        public double HealPctBonus;
        public double CoinMult = 1.0;
    }

    /// <summary>
    /// 1:1 对齐 src/balance/towerBless.ts TowerRunModifiers。
    /// BattleController 构造时一次性吃入全部 24 条灵机修正。
    /// </summary>
    public sealed class TowerRunModifiers
    {
        public const int ComboMasterThreshold = 10;
        public const double LastStandHpPct = 0.3;
        public const int BigMatchCount = 5;
        public const double HunterHpPct = 0.7;
        public const double ReaperHpPct = 0.3;
        public const int RevengeMaxStack = 3;

        public double AtkMult = 1.0;
        public double HpMult = 1.0;
        public double HealBonusAdd;
        public double CritRateAdd;
        public double CritDamageAdd;
        public double DragTimeAdd;
        public double DamageReductionAdd;
        public double EnemyDefBreak;
        public int SkillCdReduce;
        public Dictionary<string, double> ElementMult = new Dictionary<string, double>();
        public double ComboMasterMult = 1.0;
        public bool FirstMatchCrit;
        public double LastStandMult = 1.0;
        public double KillHealPct;
        public int FloorStartCdReduce;
        public double ThunderTrueDamagePct;
        public double HeartFirePerOrb;
        public double RevengePerStack;
        public double HunterMult = 1.0;
        public double ReaperMult = 1.0;

        public double ElementMultOf(string el) =>
            !string.IsNullOrEmpty(el) && ElementMult.TryGetValue(el, out double m) ? m : 1.0;

        public static TowerRunModifiers Empty() => new TowerRunModifiers();
    }

    /// <summary>1:1 对齐 src/balance/towerAffix.ts TowerAffix。</summary>
    public sealed class TowerAffix
    {
        public string Id;
        public string Name;
        public string Summary;
        public string Hint;
        public List<string> Mechanics = new List<string>();
        public string ExtraMob;
    }

    public sealed class TowerCoinSettlement
    {
        public int Total;
        public int Base;
        public int Breakthrough;
        public int Guard;
    }

    public sealed class TowerEventDelta
    {
        public string Tone; // "gain" | "loss" | "neutral"
        public string Label;
    }

    public sealed class TowerEventOutcome
    {
        public string EventId;
        public string Title;
        public string Flavor;
        public List<TowerEventDelta> Deltas = new List<TowerEventDelta>();
        public double HpPct;
        public bool NextMustFight = true;

        public string SummaryText()
        {
            var sb = new System.Text.StringBuilder();
            if (!string.IsNullOrEmpty(Title)) sb.Append(Title).Append("：");
            if (!string.IsNullOrEmpty(Flavor)) sb.Append(Flavor);
            for (int i = 0; i < Deltas.Count; i++)
            {
                if (sb.Length > 0) sb.Append(" ");
                sb.Append(Deltas[i].Label);
            }
            return sb.ToString();
        }
    }

    /// <summary>
    /// 通天塔服务（1:1 对齐 src/balance/tower.ts + towerPath.ts + towerBless.ts + towerAffix.ts + towerLegacy.ts + towerEventResolve.ts）。
    /// </summary>
    public static class TowerService
    {
        private static readonly string[] TowerMobs =
        {
            "enemy_golem_earth", "enemy_serpent_water", "enemy_scorpion_metal", "enemy_toad_water",
            "enemy_thorn_scorpion_metal", "enemy_wither_bat_fire", "enemy_golem_bulwark_earth",
            "enemy_blunt_scorpion_metal", "enemy_sealward_toad_water", "enemy_devour_serpent_water",
        };
        private static readonly string[] TowerGuards =
        {
            "enemy_bamboo_tyrant_wood", "enemy_crystal_boss_earth", "enemy_thunderlord_boss_wood",
            "enemy_scorpion_king_metal", "enemy_bat_king_fire", "enemy_serpent_king_water",
            "enemy_crystal_warden_earth",
        };
        private static readonly string[] Elements = { "metal", "wood", "water", "fire", "earth" };

        private static readonly string[] LightAffixes = { "seal", "rock", "banColor" };
        private static readonly string[] MidAffixes = { "noHeart", "lockedCol", "gateElement", "gateCombo" };
        private static readonly string[] HeavyAffixes = { "void", "undying", "compPenalty", "noHeart" };
        private static readonly string[] BattleEarlyAffixes = { "seal", "rock" };
        private static readonly string[] BattleSafeAffixes = { "seal", "rock", "banColor", "lockedCol", "noHeart" };

        // ═══════════ 1:1 灵机聚合（towerBless.ts） ═══════════

        public static TowerRunModifiers AggregateBlessModifiers(Dictionary<string, int> owned = null)
        {
            var map = owned ?? PlayerData.Instance.Raw.Tower.RunBlesses;
            var mod = TowerRunModifiers.Empty();
            if (map == null || map.Count == 0) return mod;

            var db = BalanceDatabase.Instance;
            foreach (var kv in map)
            {
                var def = db.GetTowerBless(kv.Key);
                if (def == null) continue;
                int s = Math.Min(def.MaxStacks, Math.Max(0, kv.Value));
                if (s <= 0) continue;

                if (!string.IsNullOrEmpty(def.Element))
                {
                    double cur = mod.ElementMult.TryGetValue(def.Element, out double prev) ? prev : 1.0;
                    mod.ElementMult[def.Element] = cur * (1.0 + 0.15 * s);
                    continue;
                }

                switch (kv.Key)
                {
                    case "bless_atk": mod.AtkMult *= 1.0 + 0.08 * s; break;
                    case "bless_hp": mod.HpMult *= 1.0 + 0.12 * s; break;
                    case "bless_heal": mod.HealBonusAdd += 0.25 * s; break;
                    case "bless_crit_rate": mod.CritRateAdd += 0.08 * s; break;
                    case "bless_crit_dmg": mod.CritDamageAdd += 0.25 * s; break;
                    case "bless_drag_time": mod.DragTimeAdd += 2.0 * s; break;
                    case "bless_dr": mod.DamageReductionAdd += 0.08 * s; break;
                    case "bless_def_break": mod.EnemyDefBreak += 0.20 * s; break;
                    case "bless_cd": mod.SkillCdReduce += s; break;
                    case "bless_combo_master": mod.ComboMasterMult *= 1.0 + 0.20 * s; break;
                    case "bless_first_crit": mod.FirstMatchCrit = true; break;
                    case "bless_last_stand": mod.LastStandMult *= 1.0 + 0.30 * s; break;
                    case "bless_ember": mod.KillHealPct += 0.03 * s; break;
                    case "bless_rush": mod.FloorStartCdReduce += 2 * s; break;
                    case "bless_thunder": mod.ThunderTrueDamagePct += 0.30 * s; break;
                    case "bless_heart_fire": mod.HeartFirePerOrb += 0.04 * s; break;
                    case "bless_revenge": mod.RevengePerStack += 0.12 * s; break;
                    case "bless_hunter": mod.HunterMult *= 1.0 + 0.15 * s; break;
                    case "bless_reaper": mod.ReaperMult *= 1.0 + 0.25 * s; break;
                }
            }

            mod.EnemyDefBreak = Math.Min(0.8, mod.EnemyDefBreak);
            return mod;
        }

        // ═══════════ 1:1 本层试炼（towerAffix.ts） ═══════════

        public static TowerAffix ResolveTowerAffix(int floor, string pathKind)
        {
            if (floor <= 0) return null;
            string p = string.IsNullOrEmpty(pathKind) ? "battle" : pathKind;
            if (p == "event" || p == "rest") return null;

            string[] pool;
            int salt;
            if (p == "battle")
            {
                if (floor < 8) return null;
                pool = floor < 20 ? BattleEarlyAffixes : BattleSafeAffixes;
                salt = 1;
            }
            else if (p == "elite")
            {
                pool = floor >= 40 ? HeavyAffixes : (floor >= 20 ? MidAffixes : LightAffixes);
                salt = 3;
            }
            else // guard
            {
                pool = floor >= 40 ? HeavyAffixes : (floor >= 20 ? MidAffixes : LightAffixes);
                salt = 5;
            }

            int idx = Math.Abs(floor * 17 + salt * 13) % pool.Length;
            return BuildAffix(pool[idx], floor);
        }

        public static string TowerAffixSummary(int floor, string pathKind, string fallback)
        {
            var affix = ResolveTowerAffix(floor, pathKind);
            if (affix == null) return fallback;
            if (pathKind == "elite") return $"试炼：{affix.Name} · 多一波";
            if (pathKind == "guard") return $"试炼：{affix.Name}";
            return $"本层：{affix.Name}";
        }

        private static TowerAffix BuildAffix(string id, int floor)
        {
            string el = Elements[(floor - 1 + Elements.Length) % Elements.Length];
            string elName = BalanceDatabase.ElementName(el);
            switch (id)
            {
                case "seal":
                    return new TowerAffix { Id = id, Name = "封印珠", Summary = "盘面会出现封印珠", Hint = "盘面有封印珠：消除相邻珠解封", Mechanics = new List<string> { "orb_sealed" } };
                case "rock":
                    return new TowerAffix { Id = id, Name = "顽石", Summary = "盘面顽石更密", Hint = "顽石封印较多：优先清理周边解封", Mechanics = new List<string> { "orb_rock" } };
                case "lockedCol":
                    return new TowerAffix { Id = id, Name = "锁列", Summary = "开局锁死一整列", Hint = "盘面有一整列被锁：先从两侧消除拆封", Mechanics = new List<string> { "orb_locked_col" } };
                case "banColor":
                    return new TowerAffix { Id = id, Name = $"封{elName}", Summary = $"本层封{elName}珠失效", Hint = $"本层封{elName}珠失效：换属性输出", Mechanics = new List<string> { $"rule_ban_{el}" } };
                case "noHeart":
                    return new TowerAffix { Id = id, Name = "禁心", Summary = "心珠不回血", Hint = "本层禁心：心珠不回血，靠护盾与速杀", Mechanics = new List<string> { "rule_no_heal" } };
                case "gateElement":
                    return new TowerAffix { Id = id, Name = "五行阵盾", Summary = "敌人会开五行阵盾", Hint = "敌人有五行阵盾：首消要打出多种属性", Mechanics = new List<string> { "gate_element" }, ExtraMob = "enemy_wuxing_golem_earth" };
                case "gateCombo":
                    return new TowerAffix { Id = id, Name = "连锁盾", Summary = "敌人会开连锁盾", Hint = "敌人有连锁盾：首消要铺够连数", Mechanics = new List<string> { "gate_combo" }, ExtraMob = "enemy_chain_serpent_water" };
                case "void":
                    return new TowerAffix { Id = id, Name = "锋锐无效", Summary = "大伤害会被无效", Hint = "敌人无效化大伤害：用 5 连及以上穿透", Mechanics = new List<string> { "gate_damage_void" }, ExtraMob = "enemy_blunt_scorpion_metal" };
                case "undying":
                    return new TowerAffix { Id = id, Name = "不灭", Summary = "敌人会留 1 血一次", Hint = "敌人有不灭：会留 1 血一次，备好补刀", Mechanics = new List<string> { "gate_undying" }, ExtraMob = "enemy_grit_golem_earth" };
                case "compPenalty":
                    return new TowerAffix { Id = id, Name = "同源相斥", Summary = "属性太多或太少都吃亏", Hint = "本层同源相斥：精简到约三色，别五色齐堆", Mechanics = new List<string> { "rule_comp_penalty" } };
                default:
                    return null;
            }
        }

        // ═══════════ 1:1 传承树（towerLegacy.ts） ═══════════

        public static TowerLegacyFx AggregateLegacy()
        {
            var raw = PlayerData.Instance.Raw.Tower;
            var db = BalanceDatabase.Instance;
            var cfg = db.Root.Tower.Config;
            var fx = new TowerLegacyFx { CheckpointEvery = cfg.CheckpointEvery };
            if (raw.Legacy == null) return fx;
            foreach (var kv in raw.Legacy)
            {
                var node = db.GetTowerLegacy(kv.Key);
                if (node == null || node.Costs == null) continue;
                int lv = Math.Min(node.Costs.Count, Math.Max(0, kv.Value));
                if (lv <= 0) continue;
                switch (kv.Key)
                {
                    case "legacy_pick_wide": fx.PickCount = 4; break;
                    case "legacy_reroll": fx.RerollsPerRun = lv; break;
                    case "legacy_insight": fx.TierBoost = 1.0 + 0.35 * lv; break;
                    case "legacy_start_bless": fx.StartBlesses = lv; break;
                    case "legacy_checkpoint": fx.CheckpointEvery = Math.Max(2, cfg.CheckpointEvery - lv); break;
                    case "legacy_second_wind": fx.BonusFreeResets = 1; break;
                    case "legacy_regen": fx.HealPctBonus = 0.005 * lv; break;
                    case "legacy_coin": fx.CoinMult = 1.0 + 0.10 * lv; break;
                }
            }
            return fx;
        }

        // ═══════════ 1:1 印记与直登曲线（tower.ts） ═══════════

        public static bool IsMilestoneFloor(int floor)
        {
            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);
            return floor > 0 && floor % every == 0;
        }

        public static int TowerFloorBand(int floor)
        {
            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);
            return Math.Max(0, (Math.Max(1, floor) - 1) / every);
        }

        public static int TowerCoinsPerFloor(int floor) =>
            BalanceDatabase.Instance.Root.Tower.Coin.PerFloor + TowerFloorBand(floor);

        public static int TowerCoinsForRange(int fromExclusive, int toInclusive)
        {
            int from = Math.Max(0, fromExclusive);
            int to = toInclusive;
            if (to <= from) return 0;
            int sum = 0;
            for (int f = from + 1; f <= to; f++) sum += TowerCoinsPerFloor(f);
            return sum;
        }

        public static int TowerBreakthroughCoins(int fromExclusive, int toInclusive)
        {
            int from = Math.Max(0, fromExclusive);
            int to = toInclusive;
            if (to <= from) return 0;
            int baseBreak = BalanceDatabase.Instance.Root.Tower.Coin.PerBreakthrough;
            int sum = 0;
            for (int f = from + 1; f <= to; f++) sum += baseBreak + TowerFloorBand(f);
            return sum;
        }

        public static int TowerGuardFirstClearCoins(int floor) =>
            BalanceDatabase.Instance.Root.Tower.Coin.PerGuardFirstClear + 10 * TowerFloorBand(floor);

        public static int TowerScaledFlatCoins(int baseCoins, int floor)
        {
            if (baseCoins <= 0) return 0;
            return (int)Math.Floor(baseCoins * (1.0 + 0.25 * TowerFloorBand(floor)));
        }

        public static int TowerDailyBaseCap(int bestFloor)
        {
            var coin = BalanceDatabase.Instance.Root.Tower.Coin;
            return Math.Max(coin.DailyBaseCapFloor, bestFloor * coin.DailyBaseCapMult);
        }

        public static int TowerCoinBaseLeft()
        {
            var pd = PlayerData.Instance;
            if (DailyReset.EnsureDailyFresh(pd.Raw)) pd.Save();
            var t = pd.Raw.Tower;
            return Math.Max(0, TowerDailyBaseCap(t.BestFloor) - t.CoinBaseToday);
        }

        public static RewardBundleDef TowerMilestoneReward(int floor)
        {
            var db = BalanceDatabase.Instance;
            int every = Math.Max(1, db.Root.Tower.Config.MilestoneEvery);
            int tier = Math.Max(1, floor / every);
            return new RewardBundleDef
            {
                Lingyu = 40 + 20 * tier,
                Shards = 8 + 4 * tier,
                Universal = db.Root.Economy.Universal.TowerMilestone + 4 * (tier - 1),
            };
        }

        public static int CheckpointFloorOf(int floor, int? everyOverride = null)
        {
            int step = Math.Max(1, everyOverride ?? AggregateLegacy().CheckpointEvery);
            return (Math.Max(0, floor - 1) / step) * step + 1;
        }

        public static double TowerHealPctFor(int floor)
        {
            var cfg = BalanceDatabase.Instance.Root.Tower.Config;
            if (IsMilestoneFloor(floor)) return cfg.HealPctPerGuard;
            return cfg.HealPctPerFloor + Math.Max(0.0, AggregateLegacy().HealPctBonus);
        }

        /// <summary>通天塔 50 层后攻击维持软收敛，100 层后进入「天尊阶」双词缀与加速血攻攀升，确保满配大佬 100~200 层持续具备挑战压力。</summary>
        public const int SoftCapFloor = 50;
        public const int SovereignFloor = 100;
        public const double PostSoftCapFloorsPerChapter = 14.0;
        public const double PostSoftCapDifficultyGrowth = 1.010;
        public const double SovereignDifficultyGrowth = 1.016;
        public const int HighFloorHpStart = 25;
        public const double MidTowerHpGrowthPerFloor = 1.020;
        public const double HighTowerHpGrowthPerFloor = 1.028;
        public const double SovereignTowerHpGrowthPerFloor = 1.042;

        private static readonly string[] SovereignSecondAffixes =
        {
            "seal", "rock", "gateCombo", "void", "noHeart",
        };

        public static double TowerHighFloorHpMult(int floor)
        {
            if (floor <= HighFloorHpStart) return 1.0;
            if (floor <= SoftCapFloor)
                return Math.Pow(MidTowerHpGrowthPerFloor, floor - HighFloorHpStart);
            double atCap = Math.Pow(MidTowerHpGrowthPerFloor, SoftCapFloor - HighFloorHpStart);
            if (floor <= SovereignFloor)
                return atCap * Math.Pow(HighTowerHpGrowthPerFloor, floor - SoftCapFloor);
            double atSov = atCap * Math.Pow(HighTowerHpGrowthPerFloor, SovereignFloor - SoftCapFloor);
            return atSov * Math.Pow(SovereignTowerHpGrowthPerFloor, floor - SovereignFloor);
        }

        public static double TowerChapterFloat(int floor)
        {
            int fpc = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.FloorsPerChapter);
            if (floor <= SoftCapFloor)
                return 1.0 + (double)(floor - 1) / fpc;
            double atCap = 1.0 + (double)(SoftCapFloor - 1) / fpc;
            return atCap + (double)(floor - SoftCapFloor) / PostSoftCapFloorsPerChapter;
        }

        public static double TowerBaseDifficulty(int floor)
        {
            var cfg = BalanceDatabase.Instance.Root.Tower.Config;
            if (floor <= SoftCapFloor)
                return cfg.DifficultyBase * Math.Pow(cfg.DifficultyGrowth, floor);
            double atCap = cfg.DifficultyBase * Math.Pow(cfg.DifficultyGrowth, SoftCapFloor);
            if (floor <= SovereignFloor)
                return atCap * Math.Pow(PostSoftCapDifficultyGrowth, floor - SoftCapFloor);
            double atSov = atCap * Math.Pow(PostSoftCapDifficultyGrowth, SovereignFloor - SoftCapFloor);
            return atSov * Math.Pow(SovereignDifficultyGrowth, floor - SovereignFloor);
        }

        public static double TowerEquivalentChapter(int floor)
        {
            var db = BalanceDatabase.Instance;
            double g = db.Root.Growth.Enemy.ChapterGrowthHp;
            double baseDiff = TowerBaseDifficulty(floor);
            double scale = Math.Pow(g, TowerChapterFloat(floor) - 1.0) * baseDiff * TowerHighFloorHpMult(floor);
            return 1.0 + Math.Log(scale) / Math.Log(g);
        }

        public static int TowerEntryFloor(int clearedChapters)
        {
            if (clearedChapters < 2) return 1;
            int target = clearedChapters - 1;
            int floor = 1;
            while (floor < 300 && TowerEquivalentChapter(floor + 1) <= target) floor++;
            return floor;
        }

        public static int? TowerSkipTarget()
        {
            var pd = PlayerData.Instance;
            int target = TowerEntryFloor(pd.ClearedChapterCount);
            int gap = target - pd.Raw.Tower.RunFloor;
            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);
            return gap >= every ? target : (int?)null;
        }

        public static int? TowerSkipToEntryFloor(System.Random rng = null)
        {
            var targetOpt = TowerSkipTarget();
            if (!targetOpt.HasValue) return null;
            int target = targetOpt.Value;
            rng = rng ?? new System.Random();

            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var lfx = AggregateLegacy();
            int every = Math.Max(1, BalanceDatabase.Instance.Root.Tower.Config.MilestoneEvery);

            t.RunFloor = target;
            t.RunHpPct = 1.0;
            t.RunCharges.Clear();
            t.RunEnded = false;
            t.RunBlesses.Clear();
            t.RunPaths.Clear();
            t.RunPathsFloor = 0;
            t.RunPathKind = "";
            t.RunRerollsLeft = lfx.RerollsPerRun;
            t.RunReachedFloor = target - 1;
            if (target - 1 > t.BestFloor) t.BestFloor = target - 1;
            for (int f = every; f < target; f += every)
            {
                if (!t.ClaimedMilestones.Contains(f)) t.ClaimedMilestones.Add(f);
            }

            int compensate = Math.Max(0, target - 1) + lfx.StartBlesses;
            var picks = RollBlessChoicesFromOwned(new Dictionary<string, int>(), compensate, false, 1.0, rng);
            for (int i = 0; i < picks.Count; i++) GrantBlessInternal(t, picks[i].Id);

            pd.Save();
            _ = RankCloudService.Instance.ReportIfDirtyAsync(t.BestFloor);
            return target;
        }

        public static int ResetsLeftToday(out bool nextIsFree)
        {
            var pd = PlayerData.Instance;
            if (DailyReset.EnsureDailyFresh(pd.Raw)) pd.Save();
            var t = pd.Raw.Tower;
            var cfg = BalanceDatabase.Instance.Root.Tower.Config;
            var lfx = AggregateLegacy();
            int freeCount = cfg.FreeResets + lfx.BonusFreeResets;
            int totalCap = cfg.DailyResets + lfx.BonusFreeResets;
            nextIsFree = t.ResetsUsed < freeCount;
            return Math.Max(0, totalCap - t.ResetsUsed);
        }

        public static List<string> EnsureFloorPaths(System.Random rng = null)
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            if (t.RunPaths != null && t.RunPaths.Count > 0 && t.RunPathsFloor == t.RunFloor)
                return t.RunPaths;

            rng = rng ?? new System.Random();
            var cfg = BalanceDatabase.Instance.Root.Tower;
            int floor = Math.Max(1, t.RunFloor);
            var paths = new List<string>();
            if (floor % cfg.Config.MilestoneEvery == 0)
            {
                paths.Add("guard");
            }
            else if (floor < cfg.BranchFromFloor)
            {
                paths.Add("battle");
            }
            else if (t.RunPathKind == "event" || t.RunPathKind == "rest")
            {
                if (rng.NextDouble() < 0.55) { paths.Add("battle"); paths.Add("elite"); }
                else { paths.Add("elite"); paths.Add("battle"); }
            }
            else
            {
                paths.Add("battle");
                if (rng.NextDouble() < 0.62) paths.Add("elite");
                double skip = rng.NextDouble();
                if (skip < 0.22) paths.Add("event");
                else if (skip < 0.34) paths.Add("rest");
                if (paths.Count == 1) paths.Add("elite");
                if (paths.Count > 3) paths.RemoveRange(3, paths.Count - 3);
            }
            t.RunPaths = paths;
            t.RunPathsFloor = floor;
            t.RunPathKind = "";
            pd.Save();
            return paths;
        }

        public static void ChooseTowerPath(string pathKind)
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            t.RunPathKind = string.IsNullOrEmpty(pathKind) ? "battle" : pathKind;
            t.RunPathsFloor = t.RunFloor;
            pd.Save();
        }

        public static StageDef BuildAndRegisterTowerStage(int floor, string pathKind)
        {
            var db = BalanceDatabase.Instance;
            var cfg = db.Root.Tower;
            bool milestone = IsMilestoneFloor(floor);
            string kind = string.IsNullOrEmpty(pathKind) ? (milestone ? "guard" : "battle") : pathKind;
            TowerFloorKindDef kindDef = cfg.FloorKinds != null && cfg.FloorKinds.TryGetValue(kind, out var kd)
                ? kd
                : new TowerFloorKindDef { Kind = kind, DifficultyMult = 1.0 };

            int extraWaves = Math.Max(0, kindDef.ExtraWaves);
            int wavesCount = cfg.Config.WavesPerFloor + extraWaves;
            var waves = new List<ResolvedWaveDef>();
            for (int i = 0; i < wavesCount; i++)
            {
                var m = db.GetMob(TowerMobs[(floor - 1 + i) % TowerMobs.Length]);
                if (m != null) waves.Add(new ResolvedWaveDef { Def = m });
            }
            if (milestone)
            {
                int gi = ((floor / cfg.Config.MilestoneEvery) - 1) % TowerGuards.Length;
                var guard = db.GetMob(TowerGuards[Math.Max(0, gi)]);
                if (guard != null) waves.Add(new ResolvedWaveDef { Def = guard });
            }

            var affix = ResolveTowerAffix(floor, kind);
            if (affix != null && !string.IsNullOrEmpty(affix.ExtraMob))
            {
                var carrierMob = db.GetMob(affix.ExtraMob);
                if (carrierMob != null)
                {
                    var carrier = new ResolvedWaveDef { Def = carrierMob };
                    if (milestone && waves.Count > 0)
                    {
                        var boss = waves[waves.Count - 1];
                        waves[waves.Count - 1] = carrier;
                        waves.Add(boss);
                    }
                    else if (extraWaves > 0 && waves.Count > 0)
                    {
                        waves[waves.Count - 1] = carrier;
                    }
                    else
                    {
                        waves.Add(carrier);
                    }
                }
            }

            double baseDiff = TowerBaseDifficulty(floor);
            double diff = (milestone ? baseDiff * cfg.Config.MilestoneDifficultyMult : baseDiff) * Math.Max(0.1, kindDef.DifficultyMult);
            double chapterFloat = TowerChapterFloat(floor);

            var mechs = affix != null ? new List<string>(affix.Mechanics) : new List<string>();
            var hintTags = affix != null ? new List<string> { affix.Name } : new List<string>();
            string hintText = affix != null ? affix.Hint : "";
            // 100 层之后进入「天尊阶」双词缀挑战：确保 100F+ 含守卫层在内至少叠加 2 枚不重复高难词缀，逼出针对性配队与潜觉印记
            if (floor > SovereignFloor)
            {
                int startIdx = (floor - SovereignFloor - 1) % SovereignSecondAffixes.Length;
                int targetCount = Math.Max(2, mechs.Count + 1);
                for (int step = 0; step < SovereignSecondAffixes.Length && mechs.Count < targetCount; step++)
                {
                    string secId = SovereignSecondAffixes[(startIdx + step) % SovereignSecondAffixes.Length];
                    var secAffix = BuildAffix(secId, floor);
                    if (secAffix == null || secAffix.Mechanics == null) continue;
                    bool added = false;
                    for (int m = 0; m < secAffix.Mechanics.Count; m++)
                    {
                        if (!mechs.Contains(secAffix.Mechanics[m]))
                        {
                            mechs.Add(secAffix.Mechanics[m]);
                            added = true;
                        }
                    }
                    if (added)
                    {
                        hintTags.Add($"天尊·{secAffix.Name}");
                        hintText = string.IsNullOrEmpty(hintText) ? secAffix.Hint : $"{hintText}；天尊副词缀：{secAffix.Hint}";
                    }
                }
            }

            var st = new StageDef
            {
                Id = $"tower_f{floor}",
                Chapter = Math.Max(1, (int)Math.Floor(chapterFloat)),
                ChapterFloat = chapterFloat,
                EnemyHpMult = TowerHighFloorHpMult(floor),
                Index = floor,
                Name = $"通天塔 第 {floor} 层",
                Element = Elements[(floor - 1) % Elements.Length],
                Type = milestone ? "boss" : "elite",
                DropTableId = cfg.Config.DropTableId,
                Difficulty = diff,
                IsBoss = milestone,
                StarTurnLimit = cfg.Config.StarTurnLimit,
                Mechanics = mechs,
                HintTags = hintTags,
                HintText = hintText,
                DisplayLabel = $"通天塔 第 {floor} 层",
                Waves = waves,
            };
            db.RegisterExtraStage(st);
            return st;
        }

        public static List<TowerBlessDef> RollBlessChoices(bool richBless, System.Random rng = null, int? countOverride = null)
        {
            var lfx = AggregateLegacy();
            return RollBlessChoicesFromOwned(
                PlayerData.Instance.Raw.Tower.RunBlesses,
                countOverride ?? lfx.PickCount,
                richBless,
                lfx.TierBoost,
                rng ?? new System.Random());
        }

        private static List<TowerBlessDef> RollBlessChoicesFromOwned(
            Dictionary<string, int> owned,
            int count,
            bool richBless,
            double tierBoost,
            System.Random rng)
        {
            var db = BalanceDatabase.Instance;
            var cfg = db.Root.Tower;
            var candidates = new List<TowerBlessDef>();
            for (int i = 0; i < cfg.Blesses.Count; i++)
            {
                var b = cfg.Blesses[i];
                int cur = owned != null && owned.TryGetValue(b.Id, out int s) ? s : 0;
                if (cur < b.MaxStacks) candidates.Add(b);
            }

            var picked = new List<TowerBlessDef>();
            int want = Math.Min(Math.Max(0, count), candidates.Count);
            double tb = Math.Max(1.0, tierBoost);
            for (int p = 0; p < want; p++)
            {
                double total = 0;
                var w = new double[candidates.Count];
                for (int i = 0; i < candidates.Count; i++)
                {
                    string tier = candidates[i].Tier ?? "common";
                    double baseW = cfg.BlessTierWeight != null && cfg.BlessTierWeight.TryGetValue(tier, out double bw) ? bw : 50;
                    if (richBless && cfg.BlessGuardTierBoost != null && cfg.BlessGuardTierBoost.TryGetValue(tier, out double gb))
                        baseW *= gb;
                    if (tier != "common") baseW *= tb;
                    w[i] = baseW;
                    total += baseW;
                }
                double roll = rng.NextDouble() * total;
                int chosen = candidates.Count - 1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    roll -= w[i];
                    if (roll <= 0) { chosen = i; break; }
                }
                picked.Add(candidates[chosen]);
                candidates.RemoveAt(chosen);
            }
            return picked;
        }

        private static bool GrantBlessInternal(TowerStateData t, string blessId)
        {
            var def = BalanceDatabase.Instance.GetTowerBless(blessId);
            if (def == null) return false;
            int cur = t.RunBlesses.TryGetValue(blessId, out int s) ? s : 0;
            if (cur >= def.MaxStacks) return false;
            t.RunBlesses[blessId] = cur + 1;
            return true;
        }

        public static bool PickBless(string blessId)
        {
            var pd = PlayerData.Instance;
            if (!GrantBlessInternal(pd.Raw.Tower, blessId)) return false;
            pd.Save();
            return true;
        }

        public static bool ConsumeReroll()
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            if (t.RunRerollsLeft <= 0) return false;
            t.RunRerollsLeft--;
            pd.Save();
            return true;
        }

        public static TowerCoinSettlement SettleTowerCoins(int floor, bool guardFirstClear = false, int bonus = 0)
        {
            var pd = PlayerData.Instance;
            if (DailyReset.EnsureDailyFresh(pd.Raw)) pd.Save();
            var t = pd.Raw.Tower;
            int prevBest = t.BestFloor;
            double mult = AggregateLegacy().CoinMult;

            int baseAmt = 0;
            if (floor > t.RunReachedFloor)
            {
                int want = TowerCoinsForRange(t.RunReachedFloor, floor);
                int left = TowerCoinBaseLeft();
                baseAmt = Math.Min(want, left);
                t.RunReachedFloor = floor;
                t.CoinBaseToday += baseAmt;
            }

            int breakthrough = floor > prevBest ? TowerBreakthroughCoins(prevBest, floor) : 0;
            int guard = (guardFirstClear ? TowerGuardFirstClearCoins(floor) : 0) + Math.Max(0, bonus);
            int total = (int)Math.Floor((baseAmt + breakthrough + guard) * mult);
            if (total > 0) t.Coins += total;
            pd.Save();

            return new TowerCoinSettlement
            {
                Total = total,
                Base = baseAmt,
                Breakthrough = breakthrough,
                Guard = guard,
            };
        }

        public static (int coinsGained, int milestoneLingyu, bool newRecord) CompleteTowerFloor(
            int clearedFloor,
            string pathKind,
            double remainingHpPct,
            Dictionary<string, int> skillCharges = null)
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var cfg = BalanceDatabase.Instance.Root.Tower;
            bool milestone = IsMilestoneFloor(clearedFloor);
            string kind = string.IsNullOrEmpty(pathKind) ? (milestone ? "guard" : "battle") : pathKind;

            // 1. 先结算印记（必须在更新 BestFloor 和 ClaimedMilestones 之前！）
            bool guardFirst = milestone && !t.ClaimedMilestones.Contains(clearedFloor);
            int rawKindBonus = cfg.FloorKinds != null && cfg.FloorKinds.TryGetValue(kind, out var kd) ? kd.CoinBonus : 0;
            int scaledBonus = TowerScaledFlatCoins(rawKindBonus, clearedFloor);
            var settled = SettleTowerCoins(clearedFloor, guardFirst, scaledBonus);

            // 2. 推进层数与续战血量/技能充能（1:1 对齐 battleContextSettle.ts + PlayerData.ts）
            bool newRecord = clearedFloor > t.BestFloor;
            if (newRecord) t.BestFloor = clearedFloor;
            double healPct = TowerHealPctFor(clearedFloor);
            double carry = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, remainingHpPct + healPct));
            t.RunHpPct = carry;
            t.RunCharges = skillCharges != null ? new Dictionary<string, int>(skillCharges) : new Dictionary<string, int>();
            t.RunPathKind = kind;
            t.RunFloor = clearedFloor + 1;
            t.RunPaths.Clear();
            t.RunPathsFloor = 0;

            // 3. 守关里程碑首领（每 10 层一次）
            int milestoneLingyu = 0;
            if (milestone && !t.ClaimedMilestones.Contains(clearedFloor))
            {
                t.ClaimedMilestones.Add(clearedFloor);
                var reward = TowerMilestoneReward(clearedFloor);
                milestoneLingyu = reward.Lingyu;
                int essenceBonus = EndgameImprintService.ComputeTowerMilestoneEssence(clearedFloor);
                if (essenceBonus > 0) pd.AddImprintEssence(essenceBonus, deferSave: true);
                pd.GrantRewardBundle(reward);
            }
            else
            {
                pd.Save();
            }

            pd.ReportQuest("towerFloor", 1);
            if (newRecord)
            {
                _ = RankCloudService.Instance.ReportIfDirtyAsync(t.BestFloor);
                Core.PlatformService.ReportDouyinImRank(t.BestFloor);
            }
            return (settled.Total, milestoneLingyu, newRecord);
        }

        public static bool ClaimMilestoneManual(int floor)
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            if (!IsMilestoneFloor(floor) || t.BestFloor < floor || t.ClaimedMilestones.Contains(floor)) return false;
            t.ClaimedMilestones.Add(floor);
            int essenceBonus = EndgameImprintService.ComputeTowerMilestoneEssence(floor);
            if (essenceBonus > 0) pd.AddImprintEssence(essenceBonus, deferSave: true);
            pd.GrantRewardBundle(TowerMilestoneReward(floor));
            return true;
        }

        public static TowerEventDef RollWeightedEvent(System.Random rng = null)
        {
            rng = rng ?? new System.Random();
            var events = BalanceDatabase.Instance.Root.Tower.Events;
            double total = 0;
            for (int i = 0; i < events.Count; i++) total += Math.Max(1, events[i].Weight);
            double roll = rng.NextDouble() * total;
            for (int i = 0; i < events.Count; i++)
            {
                roll -= Math.Max(1, events[i].Weight);
                if (roll <= 0) return events[i];
            }
            return events[events.Count - 1];
        }

        public static TowerEventOutcome ResolveNonCombatPathDetailed(string pathKind, System.Random rng = null)
        {
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var cfg = BalanceDatabase.Instance.Root.Tower;
            rng = rng ?? new System.Random();
            int floor = Math.Max(1, t.RunFloor);
            var outcome = new TowerEventOutcome { NextMustFight = true };

            if (pathKind == "rest")
            {
                double before = t.RunHpPct;
                double after = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, before + cfg.RestHealPct));
                t.RunHpPct = after;
                outcome.Title = "静室调息";
                outcome.Flavor = "静室调息，养伤片刻。";
                outcome.Deltas.Add(new TowerEventDelta
                {
                    Tone = "gain",
                    Label = $"生命 +{Formulas.JsRoundInt((after - before) * 100)}% · 现为 {Formulas.JsRoundInt(after * 100)}%",
                });
            }
            else
            {
                var ev = RollWeightedEvent(rng);
                outcome.EventId = ev.Id;
                outcome.Title = ev.Name;
                outcome.Flavor = ev.Text;
                var fx = ev.Effect;
                switch (fx.Kind)
                {
                    case "heal":
                    {
                        double before = t.RunHpPct;
                        double after = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, before + fx.Pct));
                        t.RunHpPct = after;
                        outcome.Deltas.Add(new TowerEventDelta
                        {
                            Tone = "gain",
                            Label = $"生命 +{Formulas.JsRoundInt((after - before) * 100)}% · 现为 {Formulas.JsRoundInt(after * 100)}%",
                        });
                        break;
                    }
                    case "trade":
                    {
                        t.RunHpPct = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, t.RunHpPct - fx.HpCost));
                        outcome.Deltas.Add(new TowerEventDelta { Tone = "loss", Label = $"生命 −{Formulas.JsRoundInt(fx.HpCost * 100)}%" });
                        var got = RollBlessChoices(false, rng, Math.Max(1, fx.Count));
                        if (got.Count == 0) outcome.Deltas.Add(new TowerEventDelta { Tone = "neutral", Label = "机缘已尽，无所得" });
                        else
                        {
                            for (int i = 0; i < got.Count; i++)
                            {
                                GrantBlessInternal(t, got[i].Id);
                                outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"机缘 · {got[i].Name}" });
                            }
                        }
                        break;
                    }
                    case "gamble":
                    {
                        if (rng.NextDouble() < fx.WinChance)
                        {
                            var got = RollBlessChoices(false, rng, 1);
                            if (got.Count > 0)
                            {
                                GrantBlessInternal(t, got[0].Id);
                                outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"试炼得手 · {got[0].Name}" });
                            }
                            else
                            {
                                outcome.Deltas.Add(new TowerEventDelta { Tone = "neutral", Label = "试炼得手，但机缘已尽" });
                            }
                        }
                        else
                        {
                            t.RunHpPct = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, t.RunHpPct - fx.HpCost));
                            outcome.Deltas.Add(new TowerEventDelta { Tone = "loss", Label = $"试炼失手 · 生命 −{Formulas.JsRoundInt(fx.HpCost * 100)}%" });
                        }
                        break;
                    }
                    case "hurt":
                    {
                        t.RunHpPct = Math.Min(1.0, Math.Max(cfg.Config.MinCarryHpPct, t.RunHpPct - fx.Pct));
                        outcome.Deltas.Add(new TowerEventDelta { Tone = "loss", Label = $"生命 −{Formulas.JsRoundInt(fx.Pct * 100)}%" });
                        if (fx.Coins > 0)
                        {
                            int gotCoins = TowerScaledFlatCoins(fx.Coins, floor);
                            t.Coins += gotCoins;
                            outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"登塔印记 +{gotCoins}" });
                        }
                        break;
                    }
                    case "coins":
                    {
                        int gotCoins = TowerScaledFlatCoins(fx.Amount, floor);
                        t.Coins += gotCoins;
                        outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"登塔印记 +{gotCoins}" });
                        break;
                    }
                    case "reforge":
                    {
                        var ownedIds = new List<string>();
                        foreach (var kv in t.RunBlesses) if (kv.Value > 0) ownedIds.Add(kv.Key);
                        if (ownedIds.Count == 0)
                        {
                            outcome.Deltas.Add(new TowerEventDelta { Tone = "neutral", Label = "身无机缘可淬，炉火自熄" });
                            int gotCoins = TowerScaledFlatCoins(6, floor);
                            if (gotCoins > 0)
                            {
                                t.Coins += gotCoins;
                                outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"登塔印记 +{gotCoins}" });
                            }
                        }
                        else
                        {
                            string dropId = ownedIds[Math.Min(ownedIds.Count - 1, (int)Math.Floor(rng.NextDouble() * ownedIds.Count))];
                            t.RunBlesses[dropId] -= 1;
                            if (t.RunBlesses[dropId] <= 0) t.RunBlesses.Remove(dropId);
                            var dropDef = BalanceDatabase.Instance.GetTowerBless(dropId);
                            outcome.Deltas.Add(new TowerEventDelta { Tone = "loss", Label = $"舍去 {dropDef?.Name ?? dropId}" });

                            var got = RollBlessChoices(false, rng, Math.Max(1, fx.Count));
                            if (got.Count == 0) outcome.Deltas.Add(new TowerEventDelta { Tone = "neutral", Label = "重铸无果" });
                            else
                            {
                                for (int i = 0; i < got.Count; i++)
                                {
                                    GrantBlessInternal(t, got[i].Id);
                                    outcome.Deltas.Add(new TowerEventDelta { Tone = "gain", Label = $"重铸 · {got[i].Name}" });
                                }
                            }
                        }
                        break;
                    }
                }
            }

            // 非战斗层共同收尾（towerEventResolve.ts advanceAfterNonCombat）
            SettleTowerCoins(floor);
            bool newRecord = floor > t.BestFloor;
            if (newRecord) t.BestFloor = floor;
            t.RunPathKind = pathKind;
            t.RunFloor = floor + 1;
            t.RunPaths.Clear();
            t.RunPathsFloor = 0;
            outcome.HpPct = t.RunHpPct;
            pd.Save();
            pd.ReportQuest("towerFloor", 1);
            if (newRecord) _ = RankCloudService.Instance.ReportIfDirtyAsync(t.BestFloor);
            return outcome;
        }

        public static string ResolveNonCombatPath(string pathKind, System.Random rng = null) =>
            ResolveNonCombatPathDetailed(pathKind, rng).SummaryText();

        /// <summary>1:1 对齐 PlayerData.ts towerEndRun：战败封盘，不免费重置。</summary>
        public static void FailTowerFloor()
        {
            var pd = PlayerData.Instance;
            pd.Raw.Tower.RunEnded = true;
            pd.Save();
        }

        /// <summary>1:1 对齐 PlayerData.ts towerReset：回到存档点满血起步 + 随机补发机缘。</summary>
        public static bool ResetTowerRun(bool usedAd = false, System.Random rng = null)
        {
            if (ResetsLeftToday(out bool nextIsFree) <= 0) return false;
            if (!nextIsFree && !usedAd) return false;
            rng = rng ?? new System.Random();
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            var lfx = AggregateLegacy();

            t.ResetsUsed++;
            t.RunFloor = CheckpointFloorOf(t.RunFloor, lfx.CheckpointEvery);
            t.RunHpPct = 1.0;
            t.RunCharges.Clear();
            t.RunEnded = false;
            t.RunBlesses.Clear();
            t.RunReachedFloor = 0;
            t.RunRerollsLeft = lfx.RerollsPerRun;
            t.RunPaths.Clear();
            t.RunPathsFloor = 0;
            t.RunPathKind = "";

            int compensate = Math.Max(0, t.RunFloor - 1) + lfx.StartBlesses;
            var picks = RollBlessChoicesFromOwned(new Dictionary<string, int>(), compensate, false, 1.0, rng);
            for (int i = 0; i < picks.Count; i++) GrantBlessInternal(t, picks[i].Id);

            pd.Save();
            return true;
        }

        public static bool UpgradeLegacyNode(string nodeId)
        {
            var node = BalanceDatabase.Instance.GetTowerLegacy(nodeId);
            if (node == null) return false;
            var pd = PlayerData.Instance;
            var t = pd.Raw.Tower;
            int lv = t.Legacy.TryGetValue(nodeId, out int cur) ? cur : 0;
            if (lv >= node.Costs.Count) return false;
            int cost = node.Costs[lv];
            if (t.Coins < cost) return false;
            t.Coins -= cost;
            t.Legacy[nodeId] = lv + 1;
            int rerolls = AggregateLegacy().RerollsPerRun;
            if (t.RunRerollsLeft < rerolls) t.RunRerollsLeft = rerolls;
            pd.Save();
            return true;
        }
    }
}
