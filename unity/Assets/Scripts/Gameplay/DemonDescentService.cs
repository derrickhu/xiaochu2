using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class DemonDescentBossDef
    {
        public string Id;
        public string Name;
        public string Subtitle;
        public string Element;
        public string RewardPetId;
        public string BossSpritePath;
        public string BossMobId;
        public string Wave1MobId;
        public string Wave2MobId;
        public string PreemptiveTitleT1;
        public string PreemptiveTitleT2;
        public string CounterSummary;
        public string RecommendStyle;
        public int AccentHex;
    }

    public sealed class DemonDescentTierDef
    {
        public int Tier;
        public string Name;
        public int UnlockChapter;
        public int FirstClearShards;
        public int FirstClearLingyu;
        public int RepeatCoins;
        public int RepeatExp;
        public int RepeatUniversal;
        public int SpeedTurnLimit;
        public double Difficulty;
        public int MinScaleChapter;
        public int MaxScaleChapter;
    }

    public sealed class DemonDescentClearOutcome
    {
        public bool FirstClear;
        public bool NewBestTurns;
        public bool SpeedMedalEarned;
        public bool NewSpeedMedal;
        public string RewardPetId;
        public int GrantedShards;
        public int GrantedLingyu;
        public int GrantedCoins;
        public int GrantedExp;
        public int GrantedUniversal;
        public int BestTurns;
    }

    /// <summary>
    /// 限时「魔神降临」高难首领副本服务：
    /// - 3 位觉醒 UR 魔神首领（玄冰龙皇 / 焚天魔将 / 混沌骨狐），各配 2 档难度（初阶 / 绝狱）
    /// - 专属首领开场先制机关组合，强制联动「一键流派配队」与 PAD 形状破局（十字破暗 / L字破封 / 五行追打破不灭 / 轮盘高连）
    /// - 首通必得限定 UR 灵宠本体碎片 + 大额灵玉，6 回合内通关授予「极速认证」战绩印记；零体力门槛、仅胜利消耗每日奖励次数（3 次/日）
    /// </summary>
    public static class DemonDescentService
    {
        public const int DailyRewardCap = 3;

        public static readonly DemonDescentBossDef[] Bosses =
        {
            new DemonDescentBossDef
            {
                Id = "descent_dragon",
                Name = "玄冰龙皇·降临",
                Subtitle = "沧澜极寒 · 轮盘封阵",
                Element = "water",
                RewardPetId = "pet_006",
                BossSpritePath = "subpackages/pkg-enemy/images/enemy/pet_006_awakened.png",
                BossMobId = "descent_boss_dragon",
                Wave1MobId = "enemy_serpent_water",
                Wave2MobId = "enemy_chain_serpent_water",
                PreemptiveTitleT1 = "沧澜轮转",
                PreemptiveTitleT2 = "极寒轮封",
                CounterSummary = "木系克制 ×1.75 · 借轮盘变色凑高连 + L字破封",
                RecommendStyle = "推荐：本关克制 / 极连爆发",
                AccentHex = 0x5CCEFF,
            },
            new DemonDescentBossDef
            {
                Id = "descent_demon",
                Name = "焚天魔将·降临",
                Subtitle = "赤焰炼狱 · 封珠不灭",
                Element = "fire",
                RewardPetId = "pet_008",
                BossSpritePath = "subpackages/pkg-enemy/images/enemy/pet_008_awakened.png",
                BossMobId = "descent_boss_demon",
                Wave1MobId = "enemy_wither_bat_fire",
                Wave2MobId = "enemy_bat_king_fire",
                PreemptiveTitleT1 = "炎锁金身",
                PreemptiveTitleT2 = "焚天不灭",
                CounterSummary = "水系克制 ×1.75 · L字破封 + 五行追打直斩不灭",
                RecommendStyle = "推荐：五行追打 / 本关克制",
                AccentHex = 0xFF7B48,
            },
            new DemonDescentBossDef
            {
                Id = "descent_fox",
                Name = "混沌骨狐·降临",
                Subtitle = "幽冥妖雾 · 暗幕侵袭",
                Element = "wood",
                RewardPetId = "pet_018",
                BossSpritePath = "subpackages/pkg-enemy-cr/images/enemy/pet_018_awakened.png",
                BossMobId = "descent_boss_fox",
                Wave1MobId = "enemy_bind_slime_wood",
                Wave2MobId = "enemy_wuxing_tyrant_wood",
                PreemptiveTitleT1 = "幽暗结界",
                PreemptiveTitleT2 = "混沌妖幕",
                CounterSummary = "火系克制 ×1.75 · 十字一键破暗 + 天元7×6高连",
                RecommendStyle = "推荐：天元 7×6 / 本关克制",
                AccentHex = 0x6EF0A4,
            },
        };

        public static readonly DemonDescentTierDef[] Tiers =
        {
            new DemonDescentTierDef
            {
                Tier = 1,
                Name = "降临·初阶",
                UnlockChapter = 1,
                FirstClearShards = 15,
                FirstClearLingyu = 150,
                RepeatCoins = 320,
                RepeatExp = 240,
                RepeatUniversal = 4,
                SpeedTurnLimit = 6,
                Difficulty = 1.08,
                MinScaleChapter = 3,
                MaxScaleChapter = 10,
            },
            new DemonDescentTierDef
            {
                Tier = 2,
                Name = "降临·绝狱",
                UnlockChapter = 4,
                FirstClearShards = 20,
                FirstClearLingyu = 220,
                RepeatCoins = 520,
                RepeatExp = 400,
                RepeatUniversal = 8,
                SpeedTurnLimit = 6,
                Difficulty = 1.32,
                MinScaleChapter = 6,
                MaxScaleChapter = 16,
            },
        };

        public static string EntryKey(string bossId, int tier) => $"{bossId}_t{Math.Max(1, tier)}";

        public static DemonDescentBossDef GetBoss(string bossId)
        {
            if (string.IsNullOrEmpty(bossId)) return Bosses[0];
            for (int i = 0; i < Bosses.Length; i++)
                if (string.Equals(Bosses[i].Id, bossId, StringComparison.Ordinal)) return Bosses[i];
            return Bosses[0];
        }

        public static DemonDescentTierDef GetTier(int tier)
        {
            for (int i = 0; i < Tiers.Length; i++)
                if (Tiers[i].Tier == tier) return Tiers[i];
            return Tiers[0];
        }

        public static bool IsTierUnlocked(PlayerData pd, string bossId, int tier)
        {
            var t = GetTier(tier);
            int cleared = pd != null ? pd.ClearedChapterCount : 0;
            if (tier <= 1) return cleared >= t.UnlockChapter;
            if (pd != null && pd.IsDescentFirstCleared(bossId, 1)) return true;
            return cleared >= t.UnlockChapter;
        }

        public static int ResolveScaleChapter(int tier, int clearedChapters)
        {
            var t = GetTier(tier);
            return Math.Max(t.MinScaleChapter, Math.Min(t.MaxScaleChapter, Math.Max(t.MinScaleChapter, clearedChapters + (tier >= 2 ? 1 : 0))));
        }

        public static bool IsDescentStageId(string stageId) =>
            !string.IsNullOrEmpty(stageId) && stageId.StartsWith("descent_", StringComparison.Ordinal);

        public static bool TryParseStageId(string stageId, out string bossId, out int tier)
        {
            bossId = null;
            tier = 1;
            if (!IsDescentStageId(stageId)) return false;
            int idx = stageId.LastIndexOf("_t", StringComparison.Ordinal);
            if (idx <= 0) return false;
            bossId = stageId.Substring(0, idx);
            if (!int.TryParse(stageId.Substring(idx + 2), out tier)) tier = 1;
            return true;
        }

        public static StageDef BuildAndRegisterDescentStage(string bossId, int tier, int clearedChapters, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var boss = GetBoss(bossId);
            var tDef = GetTier(tier);
            int scaleCh = ResolveScaleChapter(tDef.Tier, clearedChapters);

            var waves = new List<ResolvedWaveDef>(3);
            var m1 = db.GetMob(boss.Wave1MobId);
            if (m1 != null) waves.Add(new ResolvedWaveDef { Def = m1 });
            var m2 = db.GetMob(boss.Wave2MobId);
            if (m2 != null) waves.Add(new ResolvedWaveDef { Def = m2 });

            var bossSkillIds = BuildBossSkillIds(boss.Id, tDef.Tier);
            var bossPhases = new List<EnemyPhaseDef>
            {
                new EnemyPhaseDef
                {
                    HpThreshold = 0.45,
                    Label = tDef.Tier >= 2 ? "绝狱暴走" : "魔神觉醒",
                    AtkMult = tDef.Tier >= 2 ? 1.25 : 1.15,
                    AddSkillIds = boss.Element == "fire"
                        ? new List<string> { "enemy_seal_orbs_heavy" }
                        : (boss.Element == "wood" ? new List<string> { "enemy_time_squeeze_heavy" } : new List<string> { "enemy_combo_gate" }),
                },
            };

            var bossDef = new EnemyDef
            {
                Id = $"{boss.BossMobId}_t{tDef.Tier}",
                Name = boss.Name,
                Element = boss.Element,
                BaseHp = tDef.Tier >= 2 ? 2980 : 2320,
                BaseAtk = tDef.Tier >= 2 ? 320 : 255,
                BaseDef = tDef.Tier >= 2 ? 78 : 54,
                AttackInterval = 1,
                DisplayTier = "boss",
                SkillIds = bossSkillIds,
                Image = boss.BossSpritePath,
                CreatureId = boss.RewardPetId,
                Tier = "tier2",
                Phases = bossPhases,
            };
            waves.Add(new ResolvedWaveDef { Def = bossDef });

            string id = EntryKey(boss.Id, tDef.Tier);
            var stage = new StageDef
            {
                Id = id,
                Chapter = scaleCh,
                Index = tDef.Tier,
                Name = $"{boss.Name}·{tDef.Name}",
                Element = boss.Element,
                Type = "demonDescent",
                DropTableId = db.Root.SecretRealm?.Config?.DropTableId ?? "boss",
                Difficulty = tDef.Difficulty,
                IsBoss = true,
                StarTurnLimit = tDef.SpeedTurnLimit,
                Mechanics = new List<string> { boss.Subtitle },
                HintTags = new List<string>(),
                HintText = boss.CounterSummary,
                DisplayLabel = $"{boss.Name}·{tDef.Name}",
                Waves = waves,
            };
            db.RegisterExtraStage(stage);
            return stage;
        }

        private static List<string> BuildBossSkillIds(string bossId, int tier)
        {
            switch (bossId)
            {
                case "descent_dragon":
                    return tier >= 2
                        ? new List<string> { "enemy_serpent_heal_heavy", "enemy_combo_gate", "enemy_seal_orbs" }
                        : new List<string> { "enemy_serpent_heal", "enemy_combo_gate_light" };
                case "descent_demon":
                    return tier >= 2
                        ? new List<string> { "enemy_seal_orbs_heavy", "enemy_undying", "enemy_lion_charge" }
                        : new List<string> { "enemy_seal_orbs", "enemy_blade_charge" };
                default: // descent_fox
                    return tier >= 2
                        ? new List<string> { "enemy_element_gate_boss", "enemy_poison_team_heavy", "enemy_seal_orbs" }
                        : new List<string> { "enemy_element_gate", "enemy_poison_team" };
            }
        }

        public static BossPreemptiveSpec ResolveDescentBossPreemptive(string stageId)
        {
            if (!TryParseStageId(stageId, out string bossId, out int tier)) return null;
            bool hard = tier >= 2;
            switch (bossId)
            {
                case "descent_dragon":
                    return new BossPreemptiveSpec
                    {
                        Title = hard ? "极寒轮封" : "沧澜轮转",
                        RouletteCount = hard ? 2 : 1,
                        SealCount = hard ? 2 : 1,
                        CounterTip = "借轮盘变色凑高连，L字消破除冰封！",
                    };
                case "descent_demon":
                    return new BossPreemptiveSpec
                    {
                        Title = hard ? "焚天不灭" : "炎锁金身",
                        SealCount = hard ? 3 : 2,
                        GrantUndying = true,
                        PoisonCount = hard ? 2 : 0,
                        CounterTip = "L字破封 + 五行追打直斩 1 血不灭！",
                    };
                case "descent_fox":
                    return new BossPreemptiveSpec
                    {
                        Title = hard ? "混沌妖幕" : "幽暗结界",
                        ShroudCount = hard ? 3 : 2,
                        SealCount = hard ? 2 : 1,
                        RouletteCount = hard ? 1 : 0,
                        CounterTip = "十字消一键驱散暗黑，L字消破除封印！",
                    };
                default:
                    return null;
            }
        }

        public sealed class DemonDescentSpeedRecord
        {
            public string RankLabel;
            public string PlayerName;
            public string ArchetypeTag;
            public int Turns;
            public int MaxCombo;
            public string[] TeamPetIds;
        }

        /// <summary>返回指定魔神首领的 3 套顶级极速通关参考战报（支持一键智能复刻抄作业）。</summary>
        public static DemonDescentSpeedRecord[] BuildSpeedboardBenchmarks(string bossId)
        {
            switch (bossId)
            {
                case "descent_dragon":
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "青云剑仙",
                            ArchetypeTag = "木系克制 · 天元 7×6",
                            Turns = 4,
                            MaxCombo = 12,
                            TeamPetIds = new[] { "pet_018", "pet_003", "pet_058", "pet_004", "pet_013" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "苍冥御灵",
                            ArchetypeTag = "五行追打 · 轮盘高连",
                            Turns = 5,
                            MaxCombo = 10,
                            TeamPetIds = new[] { "pet_022", "pet_003", "pet_008", "pet_010", "pet_002" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "玉露初修",
                            ArchetypeTag = "亲民克制 · 稳定 6 回合",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_003", "pet_001", "pet_005", "pet_007", "pet_009" },
                        },
                    };
                case "descent_demon":
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "归墟玄君",
                            ArchetypeTag = "水系克制 · 追打斩不灭",
                            Turns = 4,
                            MaxCombo = 13,
                            TeamPetIds = new[] { "pet_022", "pet_006", "pet_005", "pet_010", "pet_013" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "冰华圣手",
                            ArchetypeTag = "双水爆发 · L字破封",
                            Turns = 5,
                            MaxCombo = 11,
                            TeamPetIds = new[] { "pet_006", "pet_005", "pet_022", "pet_002", "pet_018" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "听雪旅人",
                            ArchetypeTag = "亲民水木 · 稳破不灭",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_005", "pet_001", "pet_003", "pet_007", "pet_009" },
                        },
                    };
                default: // descent_fox
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "赤霄炎皇",
                            ArchetypeTag = "火系克制 · 十字破暗",
                            Turns = 4,
                            MaxCombo = 12,
                            TeamPetIds = new[] { "pet_008", "pet_026", "pet_007", "pet_013", "pet_022" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "焚天战神",
                            ArchetypeTag = "天元 7×6 · 极连清场",
                            Turns = 5,
                            MaxCombo = 11,
                            TeamPetIds = new[] { "pet_013", "pet_008", "pet_007", "pet_002", "pet_010" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "炽羽新秀",
                            ArchetypeTag = "亲民火阵 · 十字驱暗",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_007", "pet_001", "pet_003", "pet_005", "pet_009" },
                        },
                    };
            }
        }

        public const string PracticeStageId = "practice_sandbox";

        /// <summary>构建零消耗、无限回合的「演武练手沙盒」关卡（木人桩 0 伤害、低血自动回满，专供练习 7×6 / 6×5 高连与斜拉）。</summary>
        public static StageDef BuildAndRegisterPracticeStage(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var dummyDef = new EnemyDef
            {
                Id = "practice_dummy_earth",
                Name = "演武木人桩",
                Element = "earth",
                BaseHp = 888888,
                BaseAtk = 1,
                BaseDef = 10,
                AttackInterval = 9,
                DisplayTier = "elite",
                SkillIds = new List<string>(),
                Image = "subpackages/pkg-enemy/images/enemy/enemy_golem_earth.png",
            };
            var stage = new StageDef
            {
                Id = PracticeStageId,
                Chapter = 1,
                Index = 1,
                Name = "演武练手沙盒",
                Element = "earth",
                Type = "practice",
                DropTableId = "normal",
                Difficulty = 1.0,
                IsBoss = false,
                StarTurnLimit = 99,
                Mechanics = new List<string>(),
                HintTags = new List<string>(),
                HintText = "零消耗无限回合练手，自由磨练斜拉、十字消与 10+ 连击！",
                DisplayLabel = "自由练手沙盒 · 无限回合",
                Waves = new List<ResolvedWaveDef> { new ResolvedWaveDef { Def = dummyDef } },
            };
            db.RegisterExtraStage(stage);
            return stage;
        }
    }
}
