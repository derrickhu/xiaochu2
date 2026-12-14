using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class ElementTowerDef
    {
        public string Element;
        public string Name;
        public string Subtitle;
        public int AccentHex;
        public string EnemyElement;
        public string[] MobPool;
        public string[] GuardPool;
    }

    public readonly struct ElementTowerReward
    {
        public readonly int Essence;
        public readonly int Lingyu;
        public readonly int Coins;
        public readonly int Exp;
        public readonly bool IsGuardFloor;

        public ElementTowerReward(int essence, int lingyu, int coins, int exp, bool isGuardFloor)
        {
            Essence = essence;
            Lingyu = lingyu;
            Coins = coins;
            Exp = exp;
            IsGuardFloor = isGuardFloor;
        }
    }

    /// <summary>
    /// 「五行试炼塔（单色属性塔）」：金/木/水/火/土 5 座独立高难试炼塔 × 30 层 = 150 关零体力长线挑战。
    /// - 强制单色配队（全员须为对应属性灵宠），把养成纵深从 5 只主力扩展至 25 只五系精锐；
    /// - 首通直出「化境玄晶」+ 灵玉 + 经验，完美联动方案 B 经验曲线与 Lv99 化境潜觉印记。
    /// </summary>
    public static class ElementTowerService
    {
        public const int MaxFloorPerElement = 30;
        public const int TotalFloors = MaxFloorPerElement * 5;
        public const int UnlockClearedChapters = 8;

        public static readonly ElementTowerDef[] Towers =
        {
            new ElementTowerDef
            {
                Element = "metal",
                Name = "金炼试炼塔",
                Subtitle = "仅限金系灵宠出战 · 破甲斩木",
                AccentHex = 0xF4C554,
                EnemyElement = "wood",
                MobPool = new[] { "enemy_vine_wolf_wood", "enemy_bind_slime_wood", "enemy_ward_slime_wood" },
                GuardPool = new[] { "enemy_grit_golem_earth", "enemy_wuxing_golem_earth", "enemy_blunt_scorpion_metal" },
            },
            new ElementTowerDef
            {
                Element = "wood",
                Name = "木灵试炼塔",
                Subtitle = "仅限木系灵宠出战 · 缚土长生",
                AccentHex = 0x67E39F,
                EnemyElement = "earth",
                MobPool = new[] { "enemy_stone_toad_earth", "enemy_seal_toad_earth", "enemy_iron_turtle_earth" },
                GuardPool = new[] { "enemy_grit_golem_earth", "enemy_wuxing_golem_earth", "enemy_chain_serpent_water" },
            },
            new ElementTowerDef
            {
                Element = "water",
                Name = "水渊试炼塔",
                Subtitle = "仅限水系灵宠出战 · 镇火伏澜",
                AccentHex = 0x5CC8FA,
                EnemyElement = "fire",
                MobPool = new[] { "enemy_ember_bat_fire", "enemy_flare_bat_fire", "enemy_lava_golem_fire" },
                GuardPool = new[] { "enemy_chain_serpent_water", "enemy_blunt_scorpion_metal", "enemy_wuxing_golem_earth" },
            },
            new ElementTowerDef
            {
                Element = "fire",
                Name = "火煌试炼塔",
                Subtitle = "仅限火系灵宠出战 · 焚金碎铁",
                AccentHex = 0xFF7A5A,
                EnemyElement = "metal",
                MobPool = new[] { "enemy_bronze_puppet_metal", "enemy_blade_scorpion_metal", "enemy_gatelord_metal" },
                GuardPool = new[] { "enemy_blunt_scorpion_metal", "enemy_grit_golem_earth", "enemy_wuxing_golem_earth" },
            },
            new ElementTowerDef
            {
                Element = "earth",
                Name = "土岳试炼塔",
                Subtitle = "仅限土系灵宠出战 · 筑堤镇渊",
                AccentHex = 0xDDA864,
                EnemyElement = "water",
                MobPool = new[] { "enemy_serpent_water", "enemy_chain_serpent_water", "enemy_sealward_toad_water" },
                GuardPool = new[] { "enemy_chain_serpent_water", "enemy_grit_golem_earth", "enemy_wuxing_golem_earth" },
            },
        };

        private static readonly string[] RotatingAffixPool =
        {
            "orb_sealed", "orb_rock", "gate_combo", "gate_damage_void", "rule_no_heal",
        };

        public static ElementTowerDef GetTower(string element)
        {
            for (int i = 0; i < Towers.Length; i++)
            {
                if (string.Equals(Towers[i].Element, element, StringComparison.Ordinal)) return Towers[i];
            }
            return Towers[0];
        }

        public static bool IsUnlocked(PlayerData pd) => pd != null && pd.ClearedChapterCount >= UnlockClearedChapters;

        public static bool IsGuardFloor(int floor) => floor > 0 && floor % 5 == 0;

        /// <summary>校验出战阵容是否满足单色试炼塔规则（至少 1 宠且全员必须为目标属性）。</summary>
        public static (bool valid, string reason, int matchedCount, int totalCount) ValidateMonoElementTeam(
            IReadOnlyList<string> teamIds,
            string requiredElement,
            BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            if (teamIds == null || teamIds.Count == 0)
                return (false, "当前编队为空，请先编入对应属性灵宠", 0, 0);

            int matched = 0;
            int total = 0;
            for (int i = 0; i < teamIds.Count; i++)
            {
                var def = db.GetPet(teamIds[i]);
                if (def == null) continue;
                total++;
                if (string.Equals(def.Element, requiredElement, StringComparison.Ordinal)) matched++;
            }
            if (total == 0)
                return (false, "未找到有效出战灵宠", 0, 0);
            if (matched != total)
            {
                string elName = BalanceDatabase.ElementName(requiredElement);
                return (false, $"本塔仅限全员【{elName}系】灵宠出战（当前 {matched}/{total} 符合）", matched, total);
            }
            return (true, "", matched, total);
        }

        /// <summary>从玩家已拥有灵宠中自动精选指定属性战力最强的至多 5 只组成单色精锐队。</summary>
        public static List<string> AutoPickMonoElementTeam(PlayerData pd, string element, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var candidates = new List<string>();
            if (pd == null) return candidates;
            var owned = pd.OwnedPetIds;
            for (int i = 0; i < owned.Count; i++)
            {
                var def = db.GetPet(owned[i]);
                if (def != null && string.Equals(def.Element, element, StringComparison.Ordinal))
                    candidates.Add(def.Id);
            }
            candidates.Sort((a, b) =>
            {
                int starCmp = pd.PetStar(b).CompareTo(pd.PetStar(a));
                if (starCmp != 0) return starCmp;
                int lvCmp = pd.PetLevel(b).CompareTo(pd.PetLevel(a));
                if (lvCmp != 0) return lvCmp;
                int rarCmp = (db.GetPet(b)?.Rarity ?? 1).CompareTo(db.GetPet(a)?.Rarity ?? 1);
                if (rarCmp != 0) return rarCmp;
                return string.CompareOrdinal(a, b);
            });
            if (candidates.Count > 5) candidates.RemoveRange(5, candidates.Count - 5);
            return candidates;
        }

        /// <summary>
        /// 五行试炼塔 1~30 层等效章节：
        /// F1 = Ch10 → F10 = Ch16（中后期入门）→ F20 = Ch21（进阶单色）→ F30 = Ch26（Lv99+潜觉终局试炼）。
        /// </summary>
        public static double EffectiveChapterForFloor(int floor)
        {
            int f = Math.Max(1, Math.Min(MaxFloorPerElement, floor));
            if (f <= 10) return 10.0 + (f - 1) * (6.0 / 9.0);
            if (f <= 20) return 16.0 + (f - 10) * 0.5;
            return 21.0 + (f - 20) * 0.5;
        }

        public static ElementTowerReward FloorFirstClearReward(int floor)
        {
            int f = Math.Max(1, Math.Min(MaxFloorPerElement, floor));
            bool guard = IsGuardFloor(f);
            int essence = guard ? 30 : 8;
            int lingyu = guard ? 60 : 25;
            int coins = guard ? 3500 + f * 120 : 1200 + f * 60;
            int exp = guard ? 12000 + f * 600 : 4500 + f * 250;
            return new ElementTowerReward(essence, lingyu, coins, exp, guard);
        }

        public static string StageIdFor(string element, int floor) => $"eltower_{element}_f{Math.Max(1, floor)}";

        public static bool TryParseStageId(string stageId, out string element, out int floor)
        {
            element = "";
            floor = 0;
            if (string.IsNullOrEmpty(stageId) || !stageId.StartsWith("eltower_", StringComparison.Ordinal)) return false;
            int idx = stageId.IndexOf("_f", 8, StringComparison.Ordinal);
            if (idx <= 8) return false;
            element = stageId.Substring(8, idx - 8);
            return int.TryParse(stageId.Substring(idx + 2), out floor) && floor > 0;
        }

        public static StageDef BuildAndRegisterFloorStage(string element, int floor, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int f = Math.Max(1, Math.Min(MaxFloorPerElement, floor));
            var tDef = GetTower(element);
            bool guard = IsGuardFloor(f);
            double effCh = EffectiveChapterForFloor(f);

            var waves = new List<ResolvedWaveDef>();
            for (int w = 0; w < 2; w++)
            {
                string mobId = tDef.MobPool[(f + w) % tDef.MobPool.Length];
                var mob = db.GetMob(mobId) ?? db.GetMob("enemy_wuxing_golem_earth");
                if (mob != null) waves.Add(new ResolvedWaveDef { Def = mob });
            }
            string finalId = guard
                ? tDef.GuardPool[(f / 5 - 1) % tDef.GuardPool.Length]
                : tDef.MobPool[(f + 2) % tDef.MobPool.Length];
            var finalMob = db.GetMob(finalId) ?? db.GetMob("enemy_grit_golem_earth");
            if (finalMob != null) waves.Add(new ResolvedWaveDef { Def = finalMob });

            var mechs = new List<string>();
            if (f >= 6)
            {
                mechs.Add(RotatingAffixPool[(f - 6) % RotatingAffixPool.Length]);
            }
            if (guard && f >= 15)
            {
                string sec = RotatingAffixPool[(f / 5 + 2) % RotatingAffixPool.Length];
                if (!mechs.Contains(sec)) mechs.Add(sec);
            }

            double diff = (guard ? 1.52 : 1.28) + (f - 1) * 0.012;
            double hpMult = guard ? (1.25 + f * 0.015) : (1.10 + f * 0.012);

            var st = new StageDef
            {
                Id = StageIdFor(tDef.Element, f),
                Chapter = Math.Max(1, (int)Math.Floor(effCh)),
                ChapterFloat = effCh,
                EnemyHpMult = hpMult,
                Index = f,
                Name = $"{tDef.Name} 第{f}层",
                Element = tDef.EnemyElement,
                Type = guard ? "boss" : "elite",
                DropTableId = db.Root.Tower?.Config?.DropTableId ?? "dt_ch16_boss",
                Difficulty = diff,
                IsBoss = guard,
                StarTurnLimit = guard ? 18 : 14,
                Mechanics = mechs,
                HintTags = new List<string> { $"限{BalanceDatabase.ElementName(tDef.Element)}系", guard ? "守卫层" : "单色试炼" },
                HintText = $"{tDef.Subtitle} · 首通必得「化境玄晶」",
                DisplayLabel = $"{tDef.Name} 第{f}层",
                Waves = waves,
            };
            db.RegisterExtraStage(st);
            return st;
        }
    }
}
