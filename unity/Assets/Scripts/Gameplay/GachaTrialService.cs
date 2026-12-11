using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 当期 UP 满配 UR「0 体力免费试玩关」（Gacha Trial Stage）：
    /// - 玩家无需拥有即可驾驶满级（Lv.40）满星（5★）满 4 觉醒的当期 UP 旗舰 UR + 契合流派五灵宠开战；
    /// - 开局全队主动技能 100% 满充能，首回合即可直接触发全盘洗板 / 破盾 / 0.8s 战吼大招特写；
    /// - 零体力消耗，每期卡池首次通关奖励 1 张召唤券 + 50 灵玉（幂等防刷），打完直达召唤坛！
    /// </summary>
    public static class GachaTrialService
    {
        public const int TrialPetLevel = 40;
        public const int TrialPetStar = 5;
        public const int FirstClearRewardTickets = 1;
        public const int FirstClearRewardLingyu = 50;

        public static string ResolveActiveBannerId(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var banner = db?.Root?.GachaBanner;
            if (banner != null && !string.IsNullOrEmpty(banner.Id)) return banner.Id;
            return "banner_default";
        }

        public static string ResolveFeaturedUrId(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var banner = db?.Root?.GachaBanner;
            if (banner != null && !string.IsNullOrEmpty(banner.FeaturedUr) && db.GetPet(banner.FeaturedUr) != null)
            {
                return banner.FeaturedUr;
            }
            return "pet_058";
        }

        public static string StageIdFor(string featuredUrId) => $"gacha_trial_{featuredUrId}";

        public static bool IsTrialStageId(string stageId) =>
            !string.IsNullOrEmpty(stageId) && stageId.StartsWith("gacha_trial_", StringComparison.Ordinal);

        /// <summary>构建当期 UP 满配五灵宠体验阵：主队长必为本期 UP UR，优先编入本期 UP SSR 并补齐高协同旗舰队友。</summary>
        public static List<string> BuildTrialShowcaseTeam(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var result = new List<string>(5);
            var seen = new HashSet<string>(StringComparer.Ordinal);

            void TryAdd(string pid)
            {
                if (result.Count >= 5 || string.IsNullOrEmpty(pid) || !seen.Add(pid)) return;
                if (db != null && db.GetPet(pid) == null) return;
                result.Add(pid);
            }

            string featuredUr = ResolveFeaturedUrId(db);
            TryAdd(featuredUr);

            var banner = db?.Root?.GachaBanner;
            if (banner?.FeaturedSsr != null)
            {
                for (int i = 0; i < banner.FeaturedSsr.Count; i++) TryAdd(banner.FeaturedSsr[i]);
            }

            // 补足高爽感旗舰队友（覆盖短冷循环 / 7×6 / 洗板 / 追打，体验最佳流派手感）
            string[] synergyFallbacks = { "pet_018", "pet_013", "pet_022", "pet_008", "pet_002", "pet_006", "pet_100" };
            for (int i = 0; i < synergyFallbacks.Length; i++) TryAdd(synergyFallbacks[i]);

            return result;
        }

        /// <summary>按当期 UP UR 属性动态生成「×1.75 绝对克制 2 波演示体验关」，突出展示其核心绝技与 0.8s 战吼特写。</summary>
        public static StageDef BuildAndRegisterTrialStage(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            string urId = ResolveFeaturedUrId(db);
            var urPet = db.GetPet(urId);
            string urName = urPet?.Name ?? "当期限定 UR";
            string urEl = urPet?.Element ?? "wood";

            // 选出被当期 UP UR 克制的敌方属性，让玩家直观体验 ×1.75 克制爆屏爽感
            string weakEnemyEl = ResolveCounteredEnemyElement(urEl);
            (string wave1Mob, string bossMob, string bossTitle, string bossImg, List<string> bossSkills) = ResolveShowcaseEnemies(weakEnemyEl);

            var waves = new List<ResolvedWaveDef>(2);
            var m1 = db.GetMob(wave1Mob) ?? (db.Root.Mobs.Count > 0 ? db.Root.Mobs[0] : null);
            if (m1 != null) waves.Add(new ResolvedWaveDef { Def = m1 });

            var bossTemplate = db.GetMob(bossMob);
            string resolvedBossImg = !string.IsNullOrEmpty(bossTemplate?.Image) ? bossTemplate.Image : bossImg;
            var bossDef = new EnemyDef
            {
                Id = $"trial_boss_{urId}",
                Name = bossTitle,
                Element = weakEnemyEl,
                BaseHp = 2250,
                BaseAtk = 145,
                BaseDef = 32,
                AttackInterval = 2,
                DisplayTier = "boss",
                SkillIds = bossSkills,
                Image = resolvedBossImg,
                CreatureId = bossTemplate?.CreatureId,
                Tier = "tier1",
            };
            waves.Add(new ResolvedWaveDef { Def = bossDef });

            string stId = StageIdFor(urId);
            var stage = new StageDef
            {
                Id = stId,
                Chapter = 4,
                Index = 1,
                Name = $"{urName} · 满配试玩",
                Element = weakEnemyEl,
                Type = "trial",
                DropTableId = "normal",
                Difficulty = 0.85,
                IsBoss = true,
                StarTurnLimit = 6,
                Mechanics = new List<string> { "开局满充能 · 零体力体验" },
                HintTags = new List<string>(),
                HintText = $"直接释放【{urName}】绝技洗盘爆发，首通即领 1 召唤券 + 50 灵玉！",
                DisplayLabel = $"{urName} · 满配体验关",
                Waves = waves,
            };
            db.RegisterExtraStage(stage);
            return stage;
        }

        private static string ResolveCounteredEnemyElement(string attackerElement)
        {
            switch (attackerElement)
            {
                case "metal": return "wood";
                case "wood": return "earth";
                case "earth": return "water";
                case "water": return "fire";
                case "fire": return "metal";
                default: return "water";
            }
        }

        private static (string wave1, string bossMob, string bossName, string bossImg, List<string> skills) ResolveShowcaseEnemies(string enemyEl)
        {
            switch (enemyEl)
            {
                case "wood":
                    return ("enemy_bind_slime_wood", "enemy_wuxing_tyrant_wood", "青藤试炼古兽",
                        "subpackages/pkg-enemy/images/enemy/enemy_wuxing_tyrant_wood.png",
                        new List<string> { "enemy_poison_team", "enemy_combo_gate_light" });
                case "earth":
                    return ("enemy_golem_earth", "enemy_wuxing_golem_earth", "玄岩试炼巨像",
                        "subpackages/pkg-enemy/images/enemy/enemy_golem_bulwark_earth.png",
                        new List<string> { "enemy_golem_guard", "enemy_seal_orbs" });
                case "water":
                    return ("enemy_serpent_water", "enemy_serpent_king_water", "沧澜试炼妖王",
                        "subpackages/pkg-enemy/images/enemy/enemy_serpent_king_water.png",
                        new List<string> { "enemy_serpent_heal", "enemy_combo_gate_light" });
                case "fire":
                    return ("enemy_wither_bat_fire", "enemy_bat_king_fire", "赤炎试炼魔魁",
                        "subpackages/pkg-enemy/images/enemy/enemy_bat_king_fire.png",
                        new List<string> { "enemy_seal_orbs", "enemy_blade_charge" });
                default: // metal
                    return ("enemy_scorpion_metal", "enemy_scorpion_king_metal", "庚金试炼战甲",
                        "subpackages/pkg-enemy/images/enemy/enemy_scorpion_king_metal.png",
                        new List<string> { "enemy_blade_charge", "enemy_golem_guard" });
            }
        }
    }
}
