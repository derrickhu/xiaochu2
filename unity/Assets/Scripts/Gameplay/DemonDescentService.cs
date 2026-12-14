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
        public int GrantedEssence;
        public int BestTurns;
    }

    /// <summary>
    /// 限时「魔神降临」高难首领副本服务：
    /// - 6 位全五行觉醒 UR 魔神首领（玄冰龙皇 / 焚天魔将 / 混沌骨狐 / 锋芒剑姬 / 后土神麒 / 归墟玄鲸），各配 3 档难度（初阶 / 绝狱 / 天元，共 18 场深度首领战）
    /// - 专属首领开场先制机关组合，强制联动「一键流派配队」、独立觉醒与 PAD 形状破局（十字破暗 / L字破封 / 九宫格贯通 / 破吸收 / 五行追打）
    /// - 首通必得限定 UR 灵宠本体碎片 + 大额灵玉，限回合内通关授予「极速认证」战绩印记；零体力门槛、仅胜利消耗每日奖励次数（3 次/日）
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
            new DemonDescentBossDef
            {
                Id = "descent_blade",
                Name = "锋芒剑姬·降临",
                Subtitle = "庚金剑域 · 无伤贯通",
                Element = "metal",
                RewardPetId = "pet_002",
                BossSpritePath = "subpackages/pkg-enemy/images/enemy/pet_002_awakened.png",
                BossMobId = "descent_boss_blade",
                Wave1MobId = "enemy_scorpion_metal",
                Wave2MobId = "enemy_scorpion_king_metal",
                PreemptiveTitleT1 = "剑气封脉",
                PreemptiveTitleT2 = "万刃绝界",
                CounterSummary = "火系克制 ×1.75 · 3×3 九宫格贯通或破无伤技能一击破甲",
                RecommendStyle = "推荐：贯通破盾 / 火系强攻",
                AccentHex = 0xF5D26A,
            },
            new DemonDescentBossDef
            {
                Id = "descent_qilin",
                Name = "后土神麒·降临",
                Subtitle = "坤元圣岳 · 吸伤壁垒",
                Element = "earth",
                RewardPetId = "pet_100",
                BossSpritePath = "subpackages/pkg-enemy-cr/images/enemy/pet_100_awakened.png",
                BossMobId = "descent_boss_qilin",
                Wave1MobId = "enemy_golem_earth",
                Wave2MobId = "enemy_wuxing_golem_earth",
                PreemptiveTitleT1 = "厚土岩壁",
                PreemptiveTitleT2 = "坤元吸伤",
                CounterSummary = "金系克制 ×1.75 · 破吸收技能 + 十字破暗击穿圣岳护盾",
                RecommendStyle = "推荐：破吸收连携 / 本关克制",
                AccentHex = 0xE5A85C,
            },
            new DemonDescentBossDef
            {
                Id = "descent_abyss",
                Name = "归墟玄鲸·降临",
                Subtitle = "归墟漩涡 · 缩秒吸能",
                Element = "water",
                RewardPetId = "pet_022",
                BossSpritePath = "subpackages/pkg-enemy-cr/images/enemy/pet_022_awakened.png",
                BossMobId = "descent_boss_abyss",
                Wave1MobId = "enemy_toad_water",
                Wave2MobId = "enemy_serpent_king_water",
                PreemptiveTitleT1 = "沧溟暗潮",
                PreemptiveTitleT2 = "归墟漩涡",
                CounterSummary = "木系克制 ×1.75 · 延秒觉醒抵御缩秒 + 破吸收冲高连斩杀",
                RecommendStyle = "推荐：延秒极连 / 破吸收爆发",
                AccentHex = 0x4CE2F8,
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
            new DemonDescentTierDef
            {
                Tier = 3,
                Name = "降临·天元",
                UnlockChapter = 10,
                FirstClearShards = 30,
                FirstClearLingyu = 360,
                RepeatCoins = 880,
                RepeatExp = 720,
                RepeatUniversal = 14,
                SpeedTurnLimit = 9,
                Difficulty = 1.56,
                MinScaleChapter = 14,
                MaxScaleChapter = 24,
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
            if (pd != null && pd.IsDescentFirstCleared(bossId, tier - 1)) return true;
            return cleared >= t.UnlockChapter;
        }

        public static int ResolveScaleChapter(int tier, int clearedChapters)
        {
            var t = GetTier(tier);
            int bonus = tier >= 3 ? 2 : (tier >= 2 ? 1 : 0);
            return Math.Max(t.MinScaleChapter, Math.Min(t.MaxScaleChapter, clearedChapters + bonus));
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
                    Label = tDef.Tier >= 3 ? "天元暴走" : (tDef.Tier >= 2 ? "绝狱暴走" : "魔神觉醒"),
                    AtkMult = tDef.Tier >= 3 ? 1.28 : (tDef.Tier >= 2 ? 1.25 : 1.15),
                    AddSkillIds = boss.Element == "fire"
                        ? new List<string> { "enemy_seal_orbs_heavy" }
                        : (boss.Element == "wood"
                            ? new List<string> { "enemy_time_squeeze_heavy" }
                            : (boss.Element == "metal"
                                ? new List<string> { "enemy_blade_charge" }
                                : (boss.Element == "earth"
                                    ? new List<string> { "enemy_golem_guard_heavy" }
                                    : new List<string> { "enemy_combo_gate" }))),
                },
            };

            var bossDef = new EnemyDef
            {
                Id = $"{boss.BossMobId}_t{tDef.Tier}",
                Name = boss.Name,
                Element = boss.Element,
                BaseHp = tDef.Tier >= 3 ? 4200 : (tDef.Tier >= 2 ? 2980 : 2320),
                BaseAtk = tDef.Tier >= 3 ? 340 : (tDef.Tier >= 2 ? 320 : 255),
                BaseDef = tDef.Tier >= 3 ? 82 : (tDef.Tier >= 2 ? 78 : 54),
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
                        ? new List<string> { "enemy_damage_absorb", "enemy_combo_gate", "enemy_seal_orbs" }
                        : new List<string> { "enemy_serpent_heal", "enemy_combo_gate_light" };
                case "descent_demon":
                    return tier >= 2
                        ? new List<string> { "enemy_seal_orbs_heavy", "enemy_undying", "enemy_lion_charge" }
                        : new List<string> { "enemy_seal_orbs", "enemy_blade_charge" };
                case "descent_blade":
                    return tier >= 2
                        ? new List<string> { "enemy_damage_void", "enemy_counter_strike", "enemy_charge_heavy" }
                        : new List<string> { "enemy_damage_void", "enemy_blade_charge" };
                case "descent_qilin":
                    return tier >= 2
                        ? new List<string> { "enemy_damage_absorb", "enemy_golem_guard_heavy", "enemy_combo_gate_boss" }
                        : new List<string> { "enemy_golem_guard", "enemy_combo_gate_light" };
                case "descent_abyss":
                    return tier >= 2
                        ? new List<string> { "enemy_element_absorb", "enemy_time_squeeze_heavy", "enemy_heal_block_heavy" }
                        : new List<string> { "enemy_time_squeeze", "enemy_serpent_heal" };
                default: // descent_fox
                    return tier >= 2
                        ? new List<string> { "enemy_element_gate_boss", "enemy_poison_team_heavy", "enemy_seal_orbs" }
                        : new List<string> { "enemy_element_gate", "enemy_poison_team" };
            }
        }

        public static BossPreemptiveSpec ResolveDescentBossPreemptive(string stageId)
        {
            if (!TryParseStageId(stageId, out string bossId, out int tier)) return null;
            bool apex = tier >= 3;
            bool hard = tier >= 2;
            switch (bossId)
            {
                case "descent_dragon":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元极寒" : (hard ? "极寒轮封" : "沧澜轮转"),
                        RouletteCount = apex ? 3 : (hard ? 2 : 1),
                        SealCount = apex ? 3 : (hard ? 2 : 1),
                        CounterTip = apex
                            ? "天元三轮封阵：先 L 字破封再借轮盘拉高连击，半血破吸收斩杀！"
                            : "借轮盘变色凑高连，L字消破除冰封！",
                    };
                case "descent_demon":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元焚天" : (hard ? "焚天不灭" : "炎锁金身"),
                        SealCount = apex ? 4 : (hard ? 3 : 2),
                        GrantUndying = true,
                        PoisonCount = apex ? 3 : (hard ? 2 : 0),
                        CounterTip = apex
                            ? "天元焚界：L字破封 + 五行追打直斩不灭，备好清毒与破吸收！"
                            : "L字破封 + 五行追打直斩 1 血不灭！",
                    };
                case "descent_fox":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元妖幕" : (hard ? "混沌妖幕" : "幽暗结界"),
                        ShroudCount = apex ? 4 : (hard ? 3 : 2),
                        SealCount = apex ? 3 : (hard ? 2 : 1),
                        RouletteCount = apex ? 2 : (hard ? 1 : 0),
                        CounterTip = apex
                            ? "天元迷阵：十字一键驱散暗幕，搭配天元 7×6 稳打高连破界！"
                            : "十字消一键驱散暗黑，L字消破除封印！",
                    };
                case "descent_blade":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元剑域" : (hard ? "万刃绝界" : "剑气封脉"),
                        SealCount = apex ? 3 : (hard ? 2 : 1),
                        RouletteCount = apex ? 2 : (hard ? 1 : 0),
                        CounterTip = apex
                            ? "天元剑阵：3×3 九宫格贯通或主动破无伤直穿剑盾，注意半血反击！"
                            : "3×3 九宫格贯通或主动破无伤直穿剑域盾！",
                    };
                case "descent_qilin":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元圣岳" : (hard ? "坤元吸伤" : "厚土岩壁"),
                        SealCount = apex ? 3 : (hard ? 2 : 1),
                        ShroudCount = apex ? 3 : (hard ? 2 : 1),
                        CounterTip = apex
                            ? "天元重岳：主动破吸收 + 4连/九宫格破甲击穿圣岳高防！"
                            : "开启破吸收技能 + 十字驱暗冲破厚土壁垒！",
                    };
                case "descent_abyss":
                    return new BossPreemptiveSpec
                    {
                        Title = apex ? "天元归墟" : (hard ? "归墟漩涡" : "沧溟暗潮"),
                        RouletteCount = apex ? 3 : (hard ? 2 : 1),
                        PoisonCount = apex ? 3 : (hard ? 2 : 1),
                        CounterTip = apex
                            ? "天元漩涡：延秒觉醒抗缩秒 + 破属性吸收连携爆发一击定胜！"
                            : "携带延秒觉醒抵御缩秒，破吸收一击斩杀！",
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
                case "descent_blade":
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "离火剑尊",
                            ArchetypeTag = "火系贯通 · 3×3 秒穿无伤",
                            Turns = 4,
                            MaxCombo = 12,
                            TeamPetIds = new[] { "pet_008", "pet_026", "pet_002", "pet_013", "pet_058" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "破甲玄师",
                            ArchetypeTag = "双贯通联攻 · 稳破反击",
                            Turns = 5,
                            MaxCombo = 10,
                            TeamPetIds = new[] { "pet_002", "pet_008", "pet_007", "pet_010", "pet_022" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "赤铜行者",
                            ArchetypeTag = "亲民火土 · 稳定 6 回合",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_007", "pet_009", "pet_001", "pet_003", "pet_005" },
                        },
                    };
                case "descent_qilin":
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "太白金仙",
                            ArchetypeTag = "金系破吸收 · 极连穿甲",
                            Turns = 4,
                            MaxCombo = 13,
                            TeamPetIds = new[] { "pet_002", "pet_030", "pet_013", "pet_100", "pet_022" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "玄铁御灵",
                            ArchetypeTag = "五行追打 · 十字驱暗",
                            Turns = 5,
                            MaxCombo = 11,
                            TeamPetIds = new[] { "pet_100", "pet_002", "pet_018", "pet_006", "pet_008" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "落霞剑客",
                            ArchetypeTag = "亲民金木 · 稳破厚土",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_001", "pet_003", "pet_005", "pet_007", "pet_009" },
                        },
                    };
                case "descent_abyss":
                    return new[]
                    {
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "榜首 · 4回合",
                            PlayerName = "沧海木尊",
                            ArchetypeTag = "木系延秒 · 7×6 破吸",
                            Turns = 4,
                            MaxCombo = 14,
                            TeamPetIds = new[] { "pet_018", "pet_058", "pet_022", "pet_013", "pet_030" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "次席 · 5回合",
                            PlayerName = "青藤星使",
                            ArchetypeTag = "高连轮盘 · 破吸收爆发",
                            Turns = 5,
                            MaxCombo = 11,
                            TeamPetIds = new[] { "pet_058", "pet_003", "pet_022", "pet_006", "pet_100" },
                        },
                        new DemonDescentSpeedRecord
                        {
                            RankLabel = "探花 · 6回合",
                            PlayerName = "碧波初修",
                            ArchetypeTag = "亲民木水 · 稳渡漩涡",
                            Turns = 6,
                            MaxCombo = 8,
                            TeamPetIds = new[] { "pet_003", "pet_005", "pet_009", "pet_001", "pet_007" },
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
