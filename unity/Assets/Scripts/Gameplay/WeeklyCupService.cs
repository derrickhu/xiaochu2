using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class WeeklyCupDef
    {
        public string WeekKey;
        public int WeekNumber;
        public string Title;
        public string Subtitle;
        public bool IsFixedTeam;
        public string StageId;
        public string[] FixedTeamIds;
        public int FixedPetLevel;
        public int FixedPetStar;
        public string RuleHighlight;
    }

    public readonly struct WeeklyCupTierDef
    {
        public readonly int TierIndex; // 0..3 (Bronze, Silver, Gold, Crown)
        public readonly string Name;
        public readonly int MinScore;
        public readonly int RewardLingyu;
        public readonly int RewardTickets;
        public readonly bool GrantsCrown;

        public WeeklyCupTierDef(int tierIndex, string name, int minScore, int rewardLingyu, int rewardTickets, bool grantsCrown)
        {
            TierIndex = tierIndex;
            Name = name;
            MinScore = minScore;
            RewardLingyu = rewardLingyu;
            RewardTickets = rewardTickets;
            GrantsCrown = grantsCrown;
        }
    }

    public sealed class WeeklyCupScoreBreakdown
    {
        public double AvgCombo;
        public int TurnsUsed;
        public int ElapsedSeconds;
        public int MaxTurnDamage;
        public int SpecialShapeCount;
        public int ComboScore;
        public int SpeedScore;
        public int BurstScore;
        public int StyleScore;
        public int TotalScore;
        public int AchievedTierIndex; // -1 if below bronze, else 0..3
        public string TierLabel;
        public string EstimatedPercentileLabel;
    }

    public sealed class WeeklyCupRunOutcome
    {
        public string WeekKey;
        public WeeklyCupScoreBreakdown Score;
        public bool NewWeeklyBest;
        public int BestScore;
        public int GrantedLingyu;
        public int GrantedTickets;
        public int GrantedEssence;
        public bool CrownEarnedThisRun;
        public int TotalCrowns;
        public List<string> NewlyClaimedTiers = new List<string>();
    }

    /// <summary>
    /// PAD 正统「每周公平杯赛」(Weekly Ranking Cup) 引擎：
    /// - 单数周：固定满配 UR 范例队（零氪与大佬 100% 同一起跑线，纯拼转珠连击、速度与战术形状）；
    /// - 双数周：自由竞速天元杯（检验觉醒徽章 + 灵印附灵 + 短冷循环构筑深度）；
    /// - 四维透明评分（平均连击 + 极速通关 + 单回爆发上限封顶 + 战术阵形加分），达王冠线永久 +1 皇冠印记。
    /// </summary>
    public static class WeeklyCupService
    {
        public const string CupStagePrefix = "weekly_cup_";

        public static readonly WeeklyCupTierDef[] Tiers =
        {
            new WeeklyCupTierDef(0, "青铜杯",  45000,  80, 0, grantsCrown: false),
            new WeeklyCupTierDef(1, "白银杯",  70000, 120, 1, grantsCrown: false),
            new WeeklyCupTierDef(2, "黄金杯",  95000, 180, 2, grantsCrown: false),
            new WeeklyCupTierDef(3, "王冠认证", 120000, 300, 3, grantsCrown: true),
        };

        public static string CurrentWeekKey(long? nowMs = null)
        {
            var dt = nowMs.HasValue
                ? DateTimeOffset.FromUnixTimeMilliseconds(nowMs.Value).ToOffset(TimeSpan.FromHours(8))
                : DateTimeOffset.Now;
            // 周一为每周起点，算出确定性周序号
            int daysSinceEpoch = (int)Math.Floor((dt.DateTime - new DateTime(2026, 1, 5)).TotalDays);
            int weekNum = Math.Max(1, (daysSinceEpoch >= 0 ? daysSinceEpoch / 7 : (daysSinceEpoch - 6) / 7) + 1);
            return $"2026W{weekNum:D2}";
        }

        public static WeeklyCupDef GetCurrentCup(long? nowMs = null)
        {
            string key = CurrentWeekKey(nowMs);
            int weekNum = 1;
            int wIdx = key.IndexOf('W');
            if (wIdx >= 0 && int.TryParse(key.Substring(wIdx + 1), out int parsed)) weekNum = parsed;

            bool fixedMode = (weekNum % 2) == 1;
            if (fixedMode)
            {
                return new WeeklyCupDef
                {
                    WeekKey = key,
                    WeekNumber = weekNum,
                    Title = $"第{weekNum}期 · 公平杯",
                    Subtitle = "固定满配五神阵 · 零门槛纯拼转珠技术",
                    IsFixedTeam = true,
                    StageId = $"{CupStagePrefix}{key}",
                    FixedTeamIds = new[] { "pet_006", "pet_002", "pet_008", "pet_018", "pet_022" },
                    FixedPetLevel = 50,
                    FixedPetStar = 4,
                    RuleHighlight = "全服统一五只 4 星 UR（三色阵/双贯通/3CD花火/定格布阵/六色阵），零体力无限冲分！",
                };
            }
            return new WeeklyCupDef
            {
                WeekKey = key,
                WeekNumber = weekNum,
                Title = $"第{weekNum}期 · 天元杯",
                Subtitle = "自由构筑竞速 · 觉醒与灵印极限对决",
                IsFixedTeam = false,
                StageId = $"{CupStagePrefix}{key}",
                FixedTeamIds = null,
                FixedPetLevel = 0,
                FixedPetStar = 0,
                RuleHighlight = "携自有阵容、独立觉醒徽章与灵印附灵出战，冲击 120,000 分永久王冠！",
            };
        }

        public static bool IsCupStageId(string stageId) =>
            !string.IsNullOrEmpty(stageId) && stageId.StartsWith(CupStagePrefix, StringComparison.Ordinal);

        /// <summary>构建并注册当期 4 波竞速杯赛关卡（约 90~120 秒极速爽感节奏，终波带 50% 超根性考验）。</summary>
        public static StageDef BuildAndRegisterCupStage(WeeklyCupDef cup, int playerClearedChapters = 6, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            cup = cup ?? GetCurrentCup();
            int scaleChapter = cup.IsFixedTeam ? 8 : Math.Max(4, Math.Min(12, Math.Max(4, playerClearedChapters)));

            var waves = new List<ResolvedWaveDef>(4);
            void AddMob(string mobId, string fallbackElement)
            {
                var m = db.GetMob(mobId);
                if (m != null)
                {
                    waves.Add(new ResolvedWaveDef { Def = m });
                    return;
                }
                waves.Add(new ResolvedWaveDef
                {
                    Def = new EnemyDef
                    {
                        Id = $"cup_mob_{waves.Count}_{fallbackElement}",
                        Name = "演武灵傀",
                        Element = fallbackElement,
                        BaseHp = 1200,
                        BaseAtk = 180,
                        BaseDef = 30,
                        AttackInterval = 2,
                        DisplayTier = "elite",
                        SkillIds = new List<string>(),
                    },
                });
            }

            AddMob("enemy_serpent_water", "water");
            AddMob("enemy_wither_bat_fire", "fire");
            AddMob("enemy_bind_slime_wood", "wood");

            var bossDef = new EnemyDef
            {
                Id = $"cup_boss_{cup.WeekKey}",
                Name = cup.IsFixedTeam ? "天元演武龙皇" : "绝巅试炼魔神",
                Element = cup.IsFixedTeam ? "fire" : "metal",
                BaseHp = cup.IsFixedTeam ? 2450 : 2680,
                BaseAtk = 230,
                BaseDef = 52,
                AttackInterval = 2,
                DisplayTier = "boss",
                SkillIds = new List<string> { "enemy_combo_gate_light", "enemy_seal_orbs" },
                Image = cup.IsFixedTeam
                    ? "subpackages/pkg-enemy/images/enemy/pet_008_awakened.png"
                    : "subpackages/pkg-enemy/images/enemy/pet_006_awakened.png",
                CreatureId = cup.IsFixedTeam ? "pet_008" : "pet_006",
                Tier = "tier2",
            };
            waves.Add(new ResolvedWaveDef { Def = bossDef });

            var stage = new StageDef
            {
                Id = cup.StageId,
                Chapter = scaleChapter,
                Index = cup.WeekNumber,
                Name = cup.Title,
                Element = bossDef.Element,
                Type = "weeklyCup",
                DropTableId = "boss",
                Difficulty = cup.IsFixedTeam ? 1.05 : 1.12,
                IsBoss = true,
                StarTurnLimit = 8,
                Mechanics = new List<string> { cup.Subtitle },
                HintTags = new List<string>(),
                HintText = cup.RuleHighlight,
                DisplayLabel = cup.Title,
                Waves = waves,
            };
            db.RegisterExtraStage(stage);
            return stage;
        }

        /// <summary>PAD 四维公平计分器（平均连击 + 速度 + 封顶单回爆发 + 阵形技巧）。</summary>
        public static WeeklyCupScoreBreakdown ComputeScore(
            int totalCombos,
            int turnsUsed,
            int elapsedSeconds,
            int maxTurnDamage,
            int specialShapeCount)
        {
            int cleanTurns = Math.Max(1, turnsUsed);
            int cleanSec = Math.Max(5, elapsedSeconds);
            double avgCombo = (double)Math.Max(1, totalCombos) / cleanTurns;

            int comboScore = (int)Math.Round(avgCombo * 5000.0);
            int timeBonus = Math.Max(0, (180 - cleanSec) * 280);
            int turnBonus = Math.Max(0, (12 - cleanTurns) * 2400);
            int speedScore = timeBonus + turnBonus;
            int burstScore = Math.Min(25000, Math.Max(0, (int)Math.Round(maxTurnDamage / 40.0)));
            int styleScore = Math.Min(24000, Math.Max(0, specialShapeCount) * 4000);
            int total = comboScore + speedScore + burstScore + styleScore;

            int tierIdx = -1;
            string tierLbl = "参与完赛";
            for (int i = Tiers.Length - 1; i >= 0; i--)
            {
                if (total >= Tiers[i].MinScore)
                {
                    tierIdx = Tiers[i].TierIndex;
                    tierLbl = Tiers[i].Name;
                    break;
                }
            }

            string pctLbl = total >= 120000 ? "预计前 3% · 王冠殿堂"
                : (total >= 95000 ? "预计前 10% · 黄金精锐"
                : (total >= 70000 ? "预计前 25% · 白银强手"
                : (total >= 45000 ? "预计前 50% · 青铜新锐" : "继续冲击青铜线 45,000")));

            return new WeeklyCupScoreBreakdown
            {
                AvgCombo = Math.Round(avgCombo, 2),
                TurnsUsed = cleanTurns,
                ElapsedSeconds = cleanSec,
                MaxTurnDamage = Math.Max(0, maxTurnDamage),
                SpecialShapeCount = Math.Max(0, specialShapeCount),
                ComboScore = comboScore,
                SpeedScore = speedScore,
                BurstScore = burstScore,
                StyleScore = styleScore,
                TotalScore = total,
                AchievedTierIndex = tierIdx,
                TierLabel = tierLbl,
                EstimatedPercentileLabel = pctLbl,
            };
        }
    }
}
