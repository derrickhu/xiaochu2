using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class LatentImprintDef
    {
        public string Id;
        public string Name;
        public string ShortTag;
        public string Desc;
        public int AccentHex;
        public double DefIgnorePct;
        public double CounterBonusPct;
        public double HighComboBonusPct;
        public double TeamHpBonusPct;
        public double StartChargeBonusPct;
        public double DragTimeAddSec;
    }

    public sealed class TeamImprintSummary
    {
        public double TeamHpBonusPct;
        public double StartChargeBonusPct;
        public double DragTimeAddSec;
        public int TotalEquippedSlots;
    }

    /// <summary>
    /// 灵宠 Lv.99 & ★5 满级后的第二纵深：「化境潜觉印记」（对标 PAD Latent Awakening）。
    /// - 每只满级满星灵宠解锁 3 枚战略潜觉槽位，不无脑堆白板，专攻高难破防 / 克制增伤 / 高连击 / 抗核爆 / 速启 / 延时；
    /// - 专属材料「化境玄晶」仅产出于 17-24 章精英、全章 Boss 梦魇、魔神降临 T1-T3、通天塔 60F+、每周公平杯与五行试炼塔，打通全终局闭环。
    /// </summary>
    public static class EndgameImprintService
    {
        public const int UnlockLevel = 99;
        public const int UnlockStar = 5;
        public const int MaxSlotsPerPet = 3;
        public const int CraftEssenceCost = 25;
        public const int CraftCoinCost = 5000;

        public const double MaxPersonalDefIgnorePct = 0.70;
        public const double MaxTeamHpBonusPct = 0.45;
        public const double MaxStartChargeBonusPct = 0.50;
        public const double MaxDragTimeAddSec = 4.0;
        public const int HighComboImprintThreshold = 7;

        public static readonly LatentImprintDef[] Catalog =
        {
            new LatentImprintDef
            {
                Id = "imprint_pierce",
                Name = "破甲玄印",
                ShortTag = "破防22%",
                Desc = "自身攻击无视敌方 22% 防御（高章/高塔高防怪破局核心）",
                AccentHex = 0xF5B951,
                DefIgnorePct = 0.22,
            },
            new LatentImprintDef
            {
                Id = "imprint_counter",
                Name = "克制灵印",
                ShortTag = "克制+12%",
                Desc = "触发五行克制时，自身伤害额外 +12%（放大针对性换队收益）",
                AccentHex = 0xFF7B54,
                CounterBonusPct = 0.12,
            },
            new LatentImprintDef
            {
                Id = "imprint_surge",
                Name = "连击天印",
                ShortTag = "7连+10%",
                Desc = "单回合达成 ≥7 连击时，自身伤害额外 +10%（奖励转珠手法）",
                AccentHex = 0xE677FF,
                HighComboBonusPct = 0.10,
            },
            new LatentImprintDef
            {
                Id = "imprint_bulwark",
                Name = "磐石护印",
                ShortTag = "队血+5%",
                Desc = "全队最大生命额外 +5%（全队上限 +45%，扛住梦魇/百层核爆）",
                AccentHex = 0x56D69C,
                TeamHpBonusPct = 0.05,
            },
            new LatentImprintDef
            {
                Id = "imprint_haste",
                Name = "疾灵充印",
                ShortTag = "开局+12%充",
                Desc = "全队开局初始技能充能 +12%（全队上限 +50%，首回合速启技能）",
                AccentHex = 0x5EC8F8,
                StartChargeBonusPct = 0.12,
            },
            new LatentImprintDef
            {
                Id = "imprint_time",
                Name = "御时延印",
                ShortTag = "转珠+0.8s",
                Desc = "每回合转珠操作时间 +0.8 秒（全队上限 +4.0 秒，克制缩时 Boss）",
                AccentHex = 0x8CE8D8,
                DragTimeAddSec = 0.8,
            },
        };

        private static readonly Dictionary<string, LatentImprintDef> ById = BuildLookup();

        private static Dictionary<string, LatentImprintDef> BuildLookup()
        {
            var map = new Dictionary<string, LatentImprintDef>(StringComparer.Ordinal);
            for (int i = 0; i < Catalog.Length; i++) map[Catalog[i].Id] = Catalog[i];
            return map;
        }

        public static LatentImprintDef Get(string imprintId)
        {
            if (string.IsNullOrEmpty(imprintId)) return null;
            return ById.TryGetValue(imprintId, out var def) ? def : null;
        }

        public static bool IsPetEligible(int level, int star) => level >= UnlockLevel && star >= UnlockStar;

        public static TeamImprintSummary AggregateTeam(IReadOnlyList<TeamPetUnit> team)
        {
            var sum = new TeamImprintSummary();
            if (team == null) return sum;
            for (int i = 0; i < team.Count; i++)
            {
                var unit = team[i];
                if (unit == null || unit.Imprints == null || !IsPetEligible(unit.Level, unit.Star)) continue;
                int limit = Math.Min(MaxSlotsPerPet, unit.Imprints.Count);
                for (int s = 0; s < limit; s++)
                {
                    var def = Get(unit.Imprints[s]);
                    if (def == null) continue;
                    sum.TotalEquippedSlots++;
                    sum.TeamHpBonusPct += def.TeamHpBonusPct;
                    sum.StartChargeBonusPct += def.StartChargeBonusPct;
                    sum.DragTimeAddSec += def.DragTimeAddSec;
                }
            }
            sum.TeamHpBonusPct = Math.Min(MaxTeamHpBonusPct, sum.TeamHpBonusPct);
            sum.StartChargeBonusPct = Math.Min(MaxStartChargeBonusPct, sum.StartChargeBonusPct);
            sum.DragTimeAddSec = Math.Min(MaxDragTimeAddSec, sum.DragTimeAddSec);
            return sum;
        }

        public static (double dmgMult, double defIgnorePct) EvaluatePersonalStrike(
            IReadOnlyList<string> imprints,
            int counterRel,
            int effCombo)
        {
            if (imprints == null || imprints.Count == 0) return (1.0, 0.0);
            double defIgnore = 0.0;
            double counterAdd = 0.0;
            double surgeAdd = 0.0;
            int limit = Math.Min(MaxSlotsPerPet, imprints.Count);
            for (int i = 0; i < limit; i++)
            {
                var def = Get(imprints[i]);
                if (def == null) continue;
                defIgnore += def.DefIgnorePct;
                if (counterRel > 0) counterAdd += def.CounterBonusPct;
                if (effCombo >= HighComboImprintThreshold) surgeAdd += def.HighComboBonusPct;
            }
            double dmgMult = (1.0 + counterAdd) * (1.0 + surgeAdd);
            return (dmgMult, Math.Min(MaxPersonalDefIgnorePct, defIgnore));
        }

        /// <summary>计算单只宠物已装备潜觉印记带来的战力评分系数（用于战力榜客观体现终局养成投入）。</summary>
        public static double PetPowerBonusRatio(IReadOnlyList<string> imprints, int level, int star)
        {
            if (!IsPetEligible(level, star) || imprints == null) return 0.0;
            int valid = 0;
            int limit = Math.Min(MaxSlotsPerPet, imprints.Count);
            for (int i = 0; i < limit; i++)
            {
                if (Get(imprints[i]) != null) valid++;
            }
            return valid * 0.045;
        }

        // ════════════ 全终局玩法「化境玄晶」统一产出表 ════════════

        /// <summary>主线精英与全章 Boss 梦魇关化境玄晶产出（普通关不产，确保终局玩法独占驱动力）。</summary>
        public static int ComputeEliteStageEssence(StageDef stage, bool firstClear)
        {
            if (stage == null) return 0;
            bool isElite = string.Equals(stage.Type, "elite", StringComparison.Ordinal)
                || (!string.IsNullOrEmpty(stage.Id) && stage.Id.EndsWith("_elite", StringComparison.Ordinal));
            if (!isElite) return 0;

            if (stage.IsBoss)
            {
                // 全 24 章 Boss 梦魇关：高价值独占产出
                if (stage.Chapter >= 17) return firstClear ? 45 : 8;
                if (stage.Chapter >= 9) return firstClear ? 30 : 5;
                return firstClear ? 20 : 3;
            }
            // 第 17-24 章高阶精英小关
            if (stage.Chapter >= 17) return firstClear ? 25 : 4;
            return 0;
        }

        /// <summary>魔神降临 T1/T2/T3 化境玄晶产出（拉高魔神降临对满级老玩家的核心吸引力）。</summary>
        public static int ComputeDescentEssence(int tier, bool firstClear)
        {
            switch (tier)
            {
                case 3: return firstClear ? 90 : 20;
                case 2: return firstClear ? 50 : 12;
                default: return firstClear ? 25 : 6;
            }
        }

        /// <summary>通天塔 60 层及以上每 10 层里程碑额外化境玄晶。</summary>
        public static int ComputeTowerMilestoneEssence(int floor)
        {
            if (floor < 60 || floor % 10 != 0) return 0;
            return (floor / 10) * 4;
        }

        /// <summary>每周公平杯各分数档位额外化境玄晶。</summary>
        public static int ComputeWeeklyCupTierEssence(int tierIndex)
        {
            switch (tierIndex)
            {
                case 0: return 15;
                case 1: return 25;
                case 2: return 35;
                default: return 45;
            }
        }
    }
}
