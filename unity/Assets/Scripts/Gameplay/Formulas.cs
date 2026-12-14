using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class TeamMemberSpec
    {
        public PetDef Def;
        public int Level;
        public int Star;
    }

    public sealed class EnemyStatsResult
    {
        public int Hp;
        public int Atk;
        public int Def;
    }

    public sealed class CombatAttribBlock
    {
        public double CritRate;
        public double CritDamage;
        public double DamageReduction;
        public double HealBonus;
        public double TeamDamageBonus;
    }

    public sealed class TeamEffectBundle
    {
        public double DamageReduction;
        public double HealBonus;
        public double TeamDamageMult;
        public double StartShieldPct;
        public double RegenPct;
    }

    public sealed class LeaderTurnMods
    {
        public string ElementMultElement;
        public double ElementMultValue = 1.0;
        public int ComboStepThreshold;
        public double ComboStepMult = 1.0;
        public int BigMatchCount;
        public double BigMatchMult = 1.0;
        public string HpCondMode; // "high" | "low" | null
        public double HpCondThreshold;
        public double HpCondMult = 1.0;
    }

    public sealed class BondEntry
    {
        public string Tag;
        public int Count;
        public double Bonus;
    }

    public sealed class BondSummary
    {
        public List<BondEntry> Active = new List<BondEntry>();
        public double DamageBonus;
    }

    public sealed class ResistQuota
    {
        public double SealOrbs;
        public double HealBlock;
        public double TimeSqueeze;
        public double SkillSeal;

        public double Get(string kind)
        {
            switch (kind)
            {
                case "sealOrbs": return SealOrbs;
                case "healBlock": return HealBlock;
                case "timeSqueeze": return TimeSqueeze;
                case "skillSeal": return SkillSeal;
                default: return 0.0;
            }
        }
    }

    public sealed class DamageInput
    {
        public double Atk;
        public int MatchCount;
        public int Combo;
        public string AttackerElement;
        public string DefenderElement;
        public double DefenderDef;
        public bool IsCrit;
        public double CritDamage;
        public double BuffMult = 1.0;
        public double ComboBonus;
    }

    public sealed class GateSnapshot
    {
        public int ElementNeed;
        public int ComboNeed;
        public int VoidThreshold;
    }

    public sealed class GateUnmet
    {
        public string Kind; // elementGate | comboGate
        public int Need;
        public int Actual;
    }

    public sealed class GateVerdict
    {
        public double TurnMult = 1.0;
        public List<GateUnmet> Unmet = new List<GateUnmet>();
    }

    public sealed class VoidOutcome
    {
        public int Damage;
        public bool Voided;
        public bool Pierced;
    }

    public sealed class CompPenalty
    {
        public double EnemyAtkMult = 1.0;
        public double EnemyReduction = 0.0;
    }

    public sealed class StageDropsResult
    {
        public int Exp;
        public int Universal;
    }

    public sealed class ResolvedMechanics
    {
        public int SealOrbs;
        public int SealColumns;
        public bool NoHeartHeal;
        public bool CompPenalty;
        public HashSet<string> BannedElements = new HashSet<string>();
        public List<string> Hints = new List<string>();
        public List<string> CounterTags = new List<string>();
    }

    /// <summary>
    /// 全量纯函数公式层（1:1 对齐 src/formulas/* 与 balance 派生纯函数）。
    /// 所有舍入均用 JsRound(Math.Floor(v + 0.5)) 与 Math.Floor，确保与 TS 零误差。
    /// </summary>
    public static class Formulas
    {
        public static double JsRound(double v) => Math.Floor(v + 0.5);
        public static int JsRoundInt(double v) => (int)Math.Floor(v + 0.5);
        public static double Round3(double v) => JsRound(v * 1000.0) / 1000.0;
        public static double Round4(double v) => JsRound(v * 10000.0) / 10000.0;
        private static double Clamp01(double v) => Math.Max(0.0, Math.Min(1.0, v));

        // ═══════════ 伤害与回复公式 (src/formulas/damage.ts) ═══════════

        public static double ComboMultiplier(int combo, double bonusPerCombo = 0.0, BalanceDatabase db = null)
        {
            if (combo <= 1) return 1.0;
            db = db ?? BalanceDatabase.Instance;
            double mult = 1.0;
            var tiers = db.Root.Combat.ComboTiers;
            for (int i = 0; i < tiers.Count; i++)
            {
                var tier = tiers[i];
                if (combo < tier.From) break;
                int upper = Math.Min(combo, tier.To);
                mult += (upper - tier.From + 1) * tier.PerCombo;
            }
            mult += (combo - 1) * Math.Max(0.0, bonusPerCombo);
            return Round4(mult);
        }

        public static double MatchCountMultiplier(int matchCount, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var table = db.Root.Combat.MatchCountMultiplier;
            if (matchCount >= 5) return table.TryGetValue("5", out var v5) ? v5 : 1.5;
            return table.TryGetValue(matchCount.ToString(), out var v) ? v : 1.0;
        }

        // ═══════════ Milestone 1 顶级转珠机制：高连狂澜 + 五大战术形状 ═══════════

        public const double HeartCrossHealMultiplier = 1.25;
        public const double HeartCrossDamageReduction = 0.25;
        public const double RowFullElementBonusPerRow = 0.25;
        public const int LShapeExtraUnsealCount = 3;

        /// <summary>
        /// 高连狂澜倍增（1~5 连保持 1.00× 兼容前期基线；6~14+ 连按克制阶梯平稳奖励技巧，封顶 1.35× 杜绝 10 连秒杀失衡）。
        /// </summary>
        public static double HighComboSurgeMultiplier(int combo)
        {
            if (combo <= 5) return 1.0;
            switch (combo)
            {
                case 6: return 1.04;
                case 7: return 1.09;
                case 8: return 1.15;
                case 9: return 1.21;
                case 10: return 1.26;
                default: return Math.Min(1.35, Round4(1.26 + (combo - 10) * 0.025));
            }
        }

        public static double MatchShapeDamageMultiplier(MatchShapeKind shape)
        {
            switch (shape)
            {
                case MatchShapeKind.Tpa4: return 1.15;
                case MatchShapeKind.LShape: return 1.20;
                case MatchShapeKind.Cross5: return 1.30;
                case MatchShapeKind.VdpBox3x3: return 1.45;
                default: return 1.0;
            }
        }

        public static double MatchShapeDefIgnorePct(MatchShapeKind shape)
        {
            switch (shape)
            {
                case MatchShapeKind.Tpa4: return 0.40;
                case MatchShapeKind.VdpBox3x3: return 0.50;
                default: return 0.0;
            }
        }

        public static double MatchShapeEnemyDrIgnorePct(MatchShapeKind shape)
        {
            return shape == MatchShapeKind.VdpBox3x3 ? 0.50 : 0.0;
        }

        public static string MatchShapeShortLabel(MatchShapeKind shape, string orb = null)
        {
            switch (shape)
            {
                case MatchShapeKind.Tpa4: return "4连破甲";
                case MatchShapeKind.LShape: return "L字破封";
                case MatchShapeKind.Cross5: return orb == "heart" ? "十字铁壁" : "十字爆发";
                case MatchShapeKind.VdpBox3x3: return "九宫贯通";
                case MatchShapeKind.RowFull: return "横排齐鸣";
                default: return "";
            }
        }

        public static double ElementMultiplier(string attacker, string defender, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var counters = db.Root.Combat.ElementCounters;
            if (attacker != null && counters.TryGetValue(attacker, out var beats) && beats == defender)
                return db.Root.Combat.CounterMultiplier;
            if (defender != null && counters.TryGetValue(defender, out var beatenBy) && beatenBy == attacker)
                return db.Root.Combat.CounteredMultiplier;
            return 1.0;
        }

        public static double SkillElementMultiplier(string attacker, string defender, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var counters = db.Root.Combat.ElementCounters;
            if (attacker != null && counters.TryGetValue(attacker, out var beats) && beats == defender)
                return db.Root.Combat.SkillCounterMultiplier;
            if (defender != null && counters.TryGetValue(defender, out var beatenBy) && beatenBy == attacker)
                return db.Root.Combat.SkillCounteredMultiplier;
            return 1.0;
        }

        public static int CounterRelation(string attacker, string defender, BalanceDatabase db = null)
        {
            if (string.IsNullOrEmpty(attacker) || attacker == "heart") return 0;
            db = db ?? BalanceDatabase.Instance;
            var counters = db.Root.Combat.ElementCounters;
            if (counters.TryGetValue(attacker, out var beats) && beats == defender) return 1;
            if (defender != null && counters.TryGetValue(defender, out var beatenBy) && beatenBy == attacker) return -1;
            return 0;
        }

        public static double SkillComboFactor(int lastCombo, BalanceDatabase db = null)
        {
            if (lastCombo <= 0) return 1.0;
            db = db ?? BalanceDatabase.Instance;
            var c = db.Root.Combat;
            double factor = ComboMultiplier(lastCombo, 0.0, db) / ComboMultiplier(c.SkillComboBaseline, 0.0, db);
            return Math.Min(c.SkillComboFactorMax, Math.Max(c.SkillComboFactorMin, factor));
        }

        public static double DefenseReduction(double def, BalanceDatabase db = null)
        {
            if (def <= 0.0) return 0.0;
            db = db ?? BalanceDatabase.Instance;
            return def / (def + db.Root.Combat.DefenseScale);
        }

        public static int CalcDamage(DamageInput input, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double dmg = input.Atk
                * MatchCountMultiplier(input.MatchCount, db)
                * ComboMultiplier(input.Combo, input.ComboBonus, db)
                * ElementMultiplier(input.AttackerElement, input.DefenderElement, db)
                * input.BuffMult;
            dmg *= 1.0 - DefenseReduction(input.DefenderDef, db);
            if (input.IsCrit) dmg *= db.Root.Combat.CritBase + input.CritDamage;
            return Math.Max(1, (int)Math.Floor(dmg));
        }

        public static double ExpectedCritFactor(double critRate, double critDamage = 0.0, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double cr = Clamp01(critRate);
            return 1.0 + cr * (db.Root.Combat.CritBase + critDamage - 1.0);
        }

        public static int ApplyDamageReduction(double amount, double damageReduction, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double dr = Math.Max(0.0, Math.Min(db.Root.Combat.DamageReductionCap, damageReduction));
            return Math.Max(0, (int)Math.Floor(amount * (1.0 - dr)));
        }

        public static int CalcHeal(double teamRcvTotal, int heartCount, int combo, double healBonus = 0.0, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double bonus = 1.0 + Math.Max(0.0, healBonus);
            return (int)Math.Floor(
                teamRcvTotal * db.Root.Combat.RcvPerHeartOrb * heartCount * ComboMultiplier(combo, 0.0, db) * bonus);
        }

        // ═══════════ 成长公式 (src/formulas/growth.ts) ═══════════

        private static double GetStatFromBlock(StatBlock block, string stat)
        {
            if (stat == "atk") return block.Atk;
            if (stat == "hp") return block.Hp;
            return block.Rcv;
        }

        private static double? GetNullableStat(NullableStatBlock block, string stat)
        {
            if (block == null) return null;
            if (stat == "atk") return block.Atk;
            if (stat == "hp") return block.Hp;
            return block.Rcv;
        }

        private static double PetBaseStat(PetDef pet, string stat, BalanceDatabase db)
        {
            var profile = db.GetRole(pet.Role);
            double mult = GetNullableStat(pet.StatProfile, stat) ?? 1.0;
            return GetStatFromBlock(profile.Base, stat) * mult;
        }

        private static double PetGrowthRate(PetDef pet, string stat, BalanceDatabase db)
        {
            var profile = db.GetRole(pet.Role);
            return GetNullableStat(pet.GrowthProfile, stat) ?? GetStatFromBlock(profile.Growth, stat);
        }

        private static int PetStat(PetDef pet, string stat, int level, int star, BalanceDatabase db)
        {
            db = db ?? BalanceDatabase.Instance;
            var sp = db.GetStarProfile(star);
            double rarityMult = db.GetRarity(pet.Rarity).StatMult;
            int effLevel = Math.Min(Math.Max(level, 1), sp.MaxLevel);
            double b = PetBaseStat(pet, stat, db) * rarityMult * GetStatFromBlock(sp.BaseMult, stat);
            double g = PetGrowthRate(pet, stat, db) * GetStatFromBlock(sp.GrowthMult, stat);
            return (int)Math.Floor(b * Math.Pow(1.0 + g, effLevel - 1) * SelfStatMultiplier(pet, star, stat, effLevel, db));
        }

        public static int PetAtk(PetDef pet, int level, int star, BalanceDatabase db = null) => PetStat(pet, "atk", level, star, db);
        public static int PetHp(PetDef pet, int level, int star, BalanceDatabase db = null) => PetStat(pet, "hp", level, star, db);
        public static int PetRcv(PetDef pet, int level, int star, BalanceDatabase db = null) => PetStat(pet, "rcv", level, star, db);

        /// <summary>
        /// 宠物升下一级所需经验：支持按等级区间连续分段复利（expGrowthSegments，无台阶跳变）；
        /// 若配置未提供分段则无缝回退至单段 expBase * expGrowth^(level-1)。
        /// </summary>
        public static int PetExpToNext(int level, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var p = db.Root.Growth.Pet;
            if (level <= 1) return (int)Math.Floor(p.ExpBase);
            var segs = p.ExpGrowthSegments;
            if (segs == null || segs.Count == 0)
            {
                return (int)Math.Floor(p.ExpBase * Math.Pow(p.ExpGrowth, level - 1));
            }
            double val = p.ExpBase;
            for (int cur = 1; cur < level; cur++)
            {
                double rate = p.ExpGrowth;
                for (int i = 0; i < segs.Count; i++)
                {
                    rate = segs[i].Growth;
                    if (cur < segs[i].UntilLevel) break;
                }
                val *= rate;
            }
            return (int)Math.Floor(val);
        }

        /// <summary>主线第 17~24 章「天元八域」及 16 章以上高阶副本启用终局攀升斜率：与收敛后伤害乘区 1:1 挂钩，支撑 Lv70->99 长线挑战且控制防御免伤 <=75%。</summary>
        public const double PostCh16SoftCapChapter = 16.0;
        public const double PostCh16GrowthHp = 1.22;
        public const double PostCh16GrowthAtk = 1.155;
        public const double PostCh16GrowthDef = 1.035;
        public const double PostCh16GrowthExp = 1.08;

        public static EnemyStatsResult EnemyStatsForStage(EnemyDef enemy, StageDef stage, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var g = db.Root.Growth.Enemy;
            var grace = db.GetTutorialGrace(stage.Id);
            double ch = stage.EffectiveChapter - 1.0;
            double capSpan = PostCh16SoftCapChapter - 1.0;
            double baseCh = Math.Min(capSpan, ch);
            double overCh = Math.Max(0.0, ch - capSpan);
            double hpMult = Math.Pow(g.ChapterGrowthHp, baseCh) * (overCh > 0.0 ? Math.Pow(PostCh16GrowthHp, overCh) : 1.0);
            double atkMult = Math.Pow(g.ChapterGrowthAtk, baseCh) * (overCh > 0.0 ? Math.Pow(PostCh16GrowthAtk, overCh) : 1.0);
            double defMult = Math.Pow(g.ChapterGrowthDef, baseCh) * (overCh > 0.0 ? Math.Pow(PostCh16GrowthDef, overCh) : 1.0);
            double atkScale = g.AtkScale > 0.0 ? g.AtkScale : 1.0;
            double stageHpMult = stage.EnemyHpMult > 0.0 ? stage.EnemyHpMult : 1.0;
            return new EnemyStatsResult
            {
                Hp = Math.Max(1, (int)Math.Floor(enemy.BaseHp * g.HpScale * hpMult * stage.Difficulty * grace.Hp * stageHpMult)),
                Atk = Math.Max(1, (int)Math.Floor(enemy.BaseAtk * atkScale * atkMult * stage.Difficulty * grace.Atk)),
                Def = (int)Math.Floor(enemy.BaseDef * defMult * stage.Difficulty),
            };
        }

        // ═══════════ 技能成长与充能 (skillGrowth.ts & skillCharge.ts) ═══════════

        public static int SkillMasteryRank(int level, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int rank = 1;
            var list = db.Root.Passives.SkillMasteryMilestones;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Requirement.Kind == "level" && level >= list[i].Requirement.Level)
                    rank = list[i].Rank;
            }
            return rank;
        }

        public static double MasteryEffectMult(int rank, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var list = db.Root.Passives.SkillMasteryMilestones;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Rank == rank) return 1.0 + list[i].EffectPct;
            }
            return 1.0;
        }

        public static int ChargeMaxForCd(int cd, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var sc = db.Root.Combat.SkillCharge;
            return Math.Max(1, (int)JsRound(Math.Max(1, cd) * sc.PerTurnBaseline));
        }

        public static int ChargeForTurns(double turns, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            return (int)JsRound(turns * db.Root.Combat.SkillCharge.PerTurnBaseline);
        }

        public static int HasteChargeGain(int chargeMax, int amount, BalanceDatabase db = null)
        {
            if (amount <= 0 || chargeMax <= 0) return 0;
            db = db ?? BalanceDatabase.Instance;
            return (int)JsRound(chargeMax * db.Root.Combat.SkillCharge.HasteChargePct * amount);
        }

        public static int TurnChargeGain(int sameOrbs, int otherOrbs, BalanceDatabase db = null)
        {
            if (sameOrbs <= 0 && otherOrbs <= 0) return 0;
            db = db ?? BalanceDatabase.Instance;
            var sc = db.Root.Combat.SkillCharge;
            double raw = sc.TurnBase + sameOrbs * sc.SameOrb + otherOrbs * sc.OtherOrb;
            double cap = sc.PerTurnBaseline * sc.TurnCapMult;
            return (int)JsRound(Math.Min(raw, cap));
        }

        public static int StartChargeFor(int chargeMax, int extraTurns = 0, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int start = (int)JsRound(chargeMax * db.Root.Combat.SkillCharge.StartPct) + ChargeForTurns(extraTurns, db);
            return Math.Max(0, Math.Min(chargeMax, start));
        }

        // ═══════════ 被动、羁绊、抗性与队长技 (passiveEffects.ts / passiveCombat.ts / team.ts) ═══════════

        public static int PassiveSlotsForRarity(int rarity)
        {
            if (rarity <= 2) return 1;
            if (rarity == 3) return 2;
            return 3;
        }

        public static CombatAttribBlock ComputePetCombatAttribs(string role, int rarity, int star, int level = int.MaxValue, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var pCfg = db.Root.Passives;
            var l0 = pCfg.RoleL0.TryGetValue(role, out var l0Val) ? l0Val : pCfg.RoleL0["attacker"];
            bool l0Unlocked = level >= pCfg.PassiveL0UnlockLevel;

            double critRate = l0Unlocked && l0.Effect.Kind == "critRate" ? l0.Effect.Base : 0.0;
            double critDamage = l0Unlocked && l0.Effect.Kind == "critDamage" ? l0.Effect.Base : 0.0;
            double dr = l0Unlocked && l0.Effect.Kind == "damageReduction" ? l0.Effect.Base : 0.0;
            double heal = l0Unlocked && l0.Effect.Kind == "healBonus" ? l0.Effect.Base : 0.0;
            double teamDmg = l0Unlocked && l0.Effect.Kind == "teamDamageBonus" ? l0.Effect.Base : 0.0;

            if (pCfg.RoleStarEffects.TryGetValue(role, out var starList))
            {
                for (int i = 0; i < starList.Count; i++)
                {
                    if (star < starList[i].Star) continue;
                    switch (starList[i].Attrib)
                    {
                        case "critRate": critRate += starList[i].Base; break;
                        case "critDamage": critDamage += starList[i].Base; break;
                        case "damageReduction": dr += starList[i].Base; break;
                        case "healBonus": heal += starList[i].Base; break;
                        default: teamDmg += starList[i].Base; break;
                    }
                }
            }

            double power = db.GetRarityAttribPower(rarity);
            return new CombatAttribBlock
            {
                CritRate = Round4(Clamp01(critRate * power)),
                CritDamage = Round4(Math.Max(0.0, critDamage * power)),
                DamageReduction = Round4(Clamp01(dr * power)),
                HealBonus = Round4(Clamp01(heal * power)),
                TeamDamageBonus = Round4(Math.Max(0.0, teamDmg * power)),
            };
        }

        public static double SelfStatMultiplier(PetDef pet, int star, string stat, int level = int.MaxValue, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var pCfg = db.Root.Passives;
            if (!pCfg.RoleLadder.TryGetValue(pet.Role, out var ladder)) return 1.0;
            int slots = Math.Min(PassiveSlotsForRarity(pet.Rarity), ladder.Count);
            double rp = db.GetRarityPassivePower(pet.Rarity);
            double mult = 1.0;
            for (int i = 0; i < slots; i++)
            {
                int reqLv = pCfg.PassiveLadderUnlockLevels[Math.Min(i, pCfg.PassiveLadderUnlockLevels.Count - 1)];
                if (level < reqLv) continue;
                var eff = ladder[i].Effect;
                if (eff.Kind == "statSelf" && eff.Stat == stat)
                {
                    mult *= 1.0 + Round3(eff.Base * rp);
                }
            }
            return mult;
        }

        public static LeaderSkillInfo TeamLeaderSkill(IReadOnlyList<TeamMemberSpec> members)
        {
            return members != null && members.Count > 0 ? members[0].Def.LeaderSkill : null;
        }

        public static double LeaderComboBonus(IReadOnlyList<TeamMemberSpec> members)
        {
            var ls = TeamLeaderSkill(members);
            return ls != null && ls.Effect != null && ls.Effect.Kind == "comboBonus" ? ls.Value : 0.0;
        }

        public static LeaderTurnMods TeamLeaderTurnMods(IReadOnlyList<TeamMemberSpec> members)
        {
            var mods = new LeaderTurnMods();
            var ls = TeamLeaderSkill(members);
            if (ls == null || ls.Effect == null) return mods;
            double mult = 1.0 + ls.Value;
            switch (ls.Effect.Kind)
            {
                case "elementDamage":
                    mods.ElementMultElement = ls.Effect.Element;
                    mods.ElementMultValue = mult;
                    break;
                case "comboStep":
                    mods.ComboStepThreshold = (int)ls.Effect.Threshold;
                    mods.ComboStepMult = mult;
                    break;
                case "bigMatch":
                    mods.BigMatchCount = ls.Effect.MatchCount;
                    mods.BigMatchMult = mult;
                    break;
                case "hpHigh":
                    mods.HpCondMode = "high";
                    mods.HpCondThreshold = ls.Effect.Threshold;
                    mods.HpCondMult = mult;
                    break;
                case "hpLow":
                    mods.HpCondMode = "low";
                    mods.HpCondThreshold = ls.Effect.Threshold;
                    mods.HpCondMult = mult;
                    break;
            }
            return mods;
        }

        public static BondSummary TeamBonds(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var cfg = db.Root.Combat.PetTags;
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < members.Count; i++)
            {
                var tags = members[i].Def.Tags?.BondTags;
                if (tags == null) continue;
                for (int j = 0; j < tags.Count; j++)
                {
                    counts[tags[j]] = (counts.TryGetValue(tags[j], out var c) ? c : 0) + 1;
                }
            }
            var summary = new BondSummary();
            double sum = 0.0;
            foreach (var kv in counts)
            {
                double bonus = kv.Value >= 3 ? cfg.BondTier3 : (kv.Value >= 2 ? cfg.BondTier2 : 0.0);
                if (bonus <= 0.0) continue;
                summary.Active.Add(new BondEntry { Tag = kv.Key, Count = kv.Value, Bonus = bonus });
                sum += bonus;
            }
            summary.Active.Sort((a, b) =>
            {
                int cmp = b.Bonus.CompareTo(a.Bonus);
                return cmp != 0 ? cmp : b.Count.CompareTo(a.Count);
            });
            summary.DamageBonus = Math.Min(cfg.BondBonusCap, Round4(sum));
            return summary;
        }

        public static ResistQuota TeamResists(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double per = db.Root.Combat.PetTags.ResistPerPet;
            var q = new ResistQuota();
            for (int i = 0; i < members.Count; i++)
            {
                string r = members[i].Def.Tags?.Resist;
                switch (r)
                {
                    case "sealOrbs": q.SealOrbs = Math.Min(1.0, q.SealOrbs + per); break;
                    case "healBlock": q.HealBlock = Math.Min(1.0, q.HealBlock + per); break;
                    case "timeSqueeze": q.TimeSqueeze = Math.Min(1.0, q.TimeSqueeze + per); break;
                    case "skillSeal": q.SkillSeal = Math.Min(1.0, q.SkillSeal + per); break;
                }
            }
            return q;
        }

        public static int ApplyResist(int amount, double resist)
        {
            if (resist >= 1.0) return 0;
            if (resist <= 0.0) return amount;
            return Math.Max(1, (int)Math.Ceiling(amount * (1.0 - resist)));
        }

        public static double KillerMult(PetDef pet, string enemyElement, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            return pet.Tags != null && pet.Tags.KillerElement == enemyElement
                ? db.Root.Combat.PetTags.KillerMult
                : 1.0;
        }

        private static int CountTeamElements(IReadOnlyList<TeamMemberSpec> members)
        {
            var set = new HashSet<string>();
            for (int i = 0; i < members.Count; i++) set.Add(members[i].Def.Element);
            return set.Count;
        }

        public static TeamEffectBundle TeamEffectAggregate(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double drSum = 0, healSum = 0, dmgBonusSum = 0, shieldSum = 0, regenSum = 0;

            var leader = TeamLeaderSkill(members);
            if (leader != null && leader.Effect != null)
            {
                switch (leader.Effect.Kind)
                {
                    case "damageReduction": drSum += leader.Value; break;
                    case "healBonus": healSum += leader.Value; break;
                    case "teamDamage": dmgBonusSum += leader.Value; break;
                    case "startShield": shieldSum += leader.Value; break;
                    case "regen": regenSum += leader.Value; break;
                    case "elementSpread":
                        if (CountTeamElements(members) >= leader.Effect.Count) dmgBonusSum += leader.Value;
                        break;
                    case "monoElement":
                        if (CountTeamElements(members) == 1) dmgBonusSum += leader.Value;
                        break;
                }
            }

            var pCfg = db.Root.Passives;
            for (int i = 0; i < members.Count; i++)
            {
                var m = members[i];
                var attribs = ComputePetCombatAttribs(m.Def.Role, m.Def.Rarity, m.Star, m.Level, db);
                drSum += attribs.DamageReduction;
                healSum += attribs.HealBonus;
                dmgBonusSum += attribs.TeamDamageBonus;

                if (pCfg.RoleLadder.TryGetValue(m.Def.Role, out var ladder))
                {
                    int slots = Math.Min(PassiveSlotsForRarity(m.Def.Rarity), ladder.Count);
                    double rp = db.GetRarityPassivePower(m.Def.Rarity);
                    for (int slot = 0; slot < slots; slot++)
                    {
                        int reqLv = pCfg.PassiveLadderUnlockLevels[Math.Min(slot, pCfg.PassiveLadderUnlockLevels.Count - 1)];
                        if (m.Level < reqLv) continue;
                        var eff = ladder[slot].Effect;
                        double v = Round3(eff.Base * rp);
                        if (eff.Kind == "teamDamageBonus") dmgBonusSum += v;
                        else if (eff.Kind == "startShield") shieldSum += v;
                        else if (eff.Kind == "regen") regenSum += v;
                    }
                }
            }

            dmgBonusSum += TeamBonds(members, db).DamageBonus;

            return new TeamEffectBundle
            {
                DamageReduction = Round4(Math.Min(db.Root.Combat.DamageReductionCap, drSum)),
                HealBonus = Round4(Math.Min(db.Root.Combat.HealBonusCap, healSum)),
                TeamDamageMult = Round4(1.0 + Math.Max(0.0, dmgBonusSum)),
                StartShieldPct = Round4(shieldSum),
                RegenPct = Round4(regenSum),
            };
        }

        public static double TeamStatMultiplier(IReadOnlyList<TeamMemberSpec> members, TeamMemberSpec target, string stat, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            double mult = 1.0;
            var leader = TeamLeaderSkill(members);
            if (leader != null && leader.Effect != null && leader.Effect.Kind == "statTeam" && leader.Effect.Stat == stat)
            {
                mult = 1.0 + leader.Value;
            }

            var pCfg = db.Root.Passives;
            for (int i = 0; i < members.Count; i++)
            {
                var src = members[i];
                if (!pCfg.RoleLadder.TryGetValue(src.Def.Role, out var ladder)) continue;
                int slots = Math.Min(PassiveSlotsForRarity(src.Def.Rarity), ladder.Count);
                double rp = db.GetRarityPassivePower(src.Def.Rarity);
                for (int slot = 0; slot < slots; slot++)
                {
                    int reqLv = pCfg.PassiveLadderUnlockLevels[Math.Min(slot, pCfg.PassiveLadderUnlockLevels.Count - 1)];
                    if (src.Level < reqLv) continue;
                    var eff = ladder[slot].Effect;
                    if (eff.Stat != stat) continue;
                    double v = Round3(eff.Base * rp);
                    if (eff.Kind == "statSelf" && ReferenceEquals(src.Def, target.Def))
                    {
                        mult *= 1.0 + v;
                    }
                    else if (eff.Kind == "statTeam")
                    {
                        mult *= 1.0 + v;
                    }
                    else if (eff.Kind == "aura")
                    {
                        int matchCount = 0;
                        for (int k = 0; k < members.Count; k++)
                        {
                            var cand = members[k].Def;
                            if (!string.IsNullOrEmpty(eff.RequireRole) && cand.Role != eff.RequireRole) continue;
                            if (!string.IsNullOrEmpty(eff.RequireElement) && cand.Element != eff.RequireElement) continue;
                            matchCount++;
                        }
                        if (matchCount >= eff.Count) mult *= 1.0 + v;
                    }
                }
            }
            return mult;
        }

        public static int PetAtkInTeam(IReadOnlyList<TeamMemberSpec> members, TeamMemberSpec target, BalanceDatabase db = null)
            => (int)Math.Floor(PetAtk(target.Def, target.Level, target.Star, db) * TeamStatMultiplier(members, target, "atk", db));

        public static int PetHpInTeam(IReadOnlyList<TeamMemberSpec> members, TeamMemberSpec target, BalanceDatabase db = null)
            => (int)Math.Floor(PetHp(target.Def, target.Level, target.Star, db) * TeamStatMultiplier(members, target, "hp", db));

        public static int PetRcvInTeam(IReadOnlyList<TeamMemberSpec> members, TeamMemberSpec target, BalanceDatabase db = null)
            => (int)Math.Floor(PetRcv(target.Def, target.Level, target.Star, db) * TeamStatMultiplier(members, target, "rcv", db));

        public static int TeamMaxHp(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int sum = db.Root.Combat.HeroBaseHp;
            for (int i = 0; i < members.Count; i++) sum += PetHpInTeam(members, members[i], db);
            return sum;
        }

        public static int TeamAtk(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            int sum = 0;
            for (int i = 0; i < members.Count; i++) sum += PetAtkInTeam(members, members[i], db);
            return sum;
        }

        public static int TeamRcv(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            int sum = 0;
            for (int i = 0; i < members.Count; i++) sum += PetRcvInTeam(members, members[i], db);
            return sum;
        }

        public static int PetPowerRating(int atk, int hp, int rcv)
            => JsRoundInt(atk * 2.0 + hp * 0.25 + rcv * 0.8);

        public static int TeamPowerRating(IReadOnlyList<TeamMemberSpec> members, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int atk = TeamAtk(members, db);
            int hp = TeamMaxHp(members, db);
            int rcv = TeamRcv(members, db);
            var fx = TeamEffectAggregate(members, db);
            double dmgBonus = Math.Max(0.0, fx.TeamDamageMult - 1.0);
            return JsRoundInt((atk * 2.0 + hp * 0.25 + rcv * 0.8) * (1.0 + dmgBonus + fx.StartShieldPct * 0.5 + fx.RegenPct * 0.6));
        }

        // ═══════════ 星级与经济公式 (stars.ts & economyOutput.ts) ═══════════

        public static (int star2, int star3) StarTurnThresholds(int starTurnLimit)
        {
            int star2 = starTurnLimit;
            int star3 = Math.Max(1, (int)Math.Ceiling(starTurnLimit * 0.5));
            return (star2, star3);
        }

        public static int StarsFromTurns(int turnsUsed, int starTurnLimit)
        {
            var (star2, star3) = StarTurnThresholds(starTurnLimit);
            if (turnsUsed <= star3) return 3;
            if (turnsUsed <= star2) return 2;
            return 1;
        }

        public static int StageCoinReward(double chapter, int stars, string stageType = "normal", BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var c = db.Root.Economy.Coin;
            double coins = c.StageBase * Math.Pow(c.ChapterGrowth, chapter - 1.0);
            coins *= 1.0 + stars * c.PerStarBonus;
            coins *= db.GetStageType(stageType).CoinMult;
            return (int)Math.Floor(coins);
        }

        public static StageDropsResult StageDrops(string dropTableId, double chapter, int stars, string stageType = "normal", BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var dt = db.GetDropTable(dropTableId);
            if (dt == null) return new StageDropsResult();
            var st = db.GetStageType(stageType);
            var expCfg = db.Root.Economy.Exp;
            double ch = chapter - 1.0;
            double softCapCh = expCfg.PostCh16SoftCapChapter > 0.0 ? expCfg.PostCh16SoftCapChapter : PostCh16SoftCapChapter;
            double postExpGrowth = expCfg.PostCh16ChapterGrowth > 0.0 ? expCfg.PostCh16ChapterGrowth : PostCh16GrowthExp;
            double capSpan = softCapCh - 1.0;
            double baseCh = Math.Min(capSpan, ch);
            double overCh = Math.Max(0.0, ch - capSpan);
            double chapterMult = Math.Pow(expCfg.ChapterGrowth, baseCh) * (overCh > 0.0 ? Math.Pow(postExpGrowth, overCh) : 1.0);
            double starBonus = 1.0 + stars * expCfg.PerStarBonus;
            int exp = (int)Math.Floor(dt.ExpBase * st.ExpMult * chapterMult * starBonus);
            int universal = st.ShardMult > 1.0
                ? (int)Math.Floor(db.Root.Economy.Universal.StageEliteBase * st.ShardMult)
                : 0;
            return new StageDropsResult { Exp = exp, Universal = universal };
        }

        public static int RecruitPrice(int recruitedCount, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var r = db.Root.Economy.Recruit;
            double price = r.BasePrice * Math.Pow(r.PriceGrowth, recruitedCount);
            double cap = r.BasePrice * r.PriceCapMultiplier;
            return (int)Math.Floor(Math.Min(price, cap));
        }

        public static int? StarUpShardCost(int currentStar, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            if (db.Root.Economy.StarUpShards.TryGetValue((currentStar + 1).ToString(), out int cost))
                return cost;
            return null;
        }

        // ═══════════ 硬闸门与关卡机制 (damageGates.ts & stageMechanics.ts) ═══════════

        public static GateVerdict EvaluateTurnGates(GateSnapshot gates, int firstWaveElements, int firstWaveCombo)
        {
            var verdict = new GateVerdict();
            if (gates == null || (gates.ElementNeed <= 0 && gates.ComboNeed <= 0)) return verdict;
            if (gates.ElementNeed > 0 && firstWaveElements < gates.ElementNeed)
            {
                verdict.Unmet.Add(new GateUnmet { Kind = "elementGate", Need = gates.ElementNeed, Actual = firstWaveElements });
            }
            if (gates.ComboNeed > 0 && firstWaveCombo < gates.ComboNeed)
            {
                verdict.Unmet.Add(new GateUnmet { Kind = "comboGate", Need = gates.ComboNeed, Actual = firstWaveCombo });
            }
            if (verdict.Unmet.Count > 0) verdict.TurnMult = 0.0;
            return verdict;
        }

        public static VoidOutcome ApplyDamageVoid(int damage, int matchCount, int threshold, BalanceDatabase db = null)
        {
            if (threshold <= 0) return new VoidOutcome { Damage = damage };
            db = db ?? BalanceDatabase.Instance;
            var cfg = db.Root.Combat.DamageGates;
            if (matchCount >= cfg.VoidPierceMatchCount)
            {
                return new VoidOutcome
                {
                    Damage = (int)Math.Floor(damage * cfg.VoidPierceMult),
                    Pierced = true,
                };
            }
            if (damage > threshold) return new VoidOutcome { Damage = 0, Voided = true };
            return new VoidOutcome { Damage = damage };
        }

        public static CompPenalty EvaluateCompPenalty(int distinctElements, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var t = db.Root.Combat.DamageGates.Tuning.CompPenalty;
            if (distinctElements >= t.WideCount)
                return new CompPenalty { EnemyAtkMult = t.WideAtkMult, EnemyReduction = 0.0 };
            if (distinctElements <= t.NarrowCount)
                return new CompPenalty { EnemyAtkMult = 1.0, EnemyReduction = t.NarrowReduction };
            return new CompPenalty();
        }

        public static ResolvedMechanics ResolveMechanics(IReadOnlyList<string> mechanicIds, BalanceDatabase db = null)
        {
            var res = new ResolvedMechanics();
            if (mechanicIds == null || mechanicIds.Count == 0) return res;
            db = db ?? BalanceDatabase.Instance;
            for (int i = 0; i < mechanicIds.Count; i++)
            {
                if (!db.Root.Mechanics.TryGetValue(mechanicIds[i], out var m)) continue;
                res.SealOrbs += m.SealOrbs;
                res.SealColumns += m.SealColumns;
                if (m.NoHeartHeal) res.NoHeartHeal = true;
                if (m.CompPenalty) res.CompPenalty = true;
                if (!string.IsNullOrEmpty(m.BanElement)) res.BannedElements.Add(m.BanElement);
                if (!string.IsNullOrEmpty(m.UiHint)) res.Hints.Add(m.UiHint);
                if (m.CounterTags != null)
                {
                    for (int j = 0; j < m.CounterTags.Count; j++)
                    {
                        if (!res.CounterTags.Contains(m.CounterTags[j])) res.CounterTags.Add(m.CounterTags[j]);
                    }
                }
            }
            return res;
        }

        /// <summary>
        /// 战斗飘字 / 雕刻数字 / 暴击克制徽章的四边屏幕纯数学夹紧（750 逻辑宽坐标系，零引擎依赖便于 Headless 单测）。
        /// 同时计入峰值弹窗缩放、最大水平抖动幅度、上浮/下落距离与安全区留白；若超长数字峰值宽度超过可用宽则自动收敛 baseScale。
        /// </summary>
        public static (float x750, float y750, float safeBaseScale) ClampBattleFloatBounds750(
            float x750,
            float y750,
            float contentW750,
            float contentH750,
            float baseScale,
            float maxMotionScale,
            float maxRise750,
            float maxDrop750,
            float maxShakeX750,
            float topSafe750,
            float logicH,
            float logicW = 750f,
            float marginX750 = 18f,
            float marginY750 = 18f)
        {
            float safeW = Math.Max(1f, contentW750);
            float safeH = Math.Max(1f, contentH750);
            float motionPeak = Math.Max(1f, maxMotionScale);
            float effBaseScale = Math.Max(0.25f, baseScale);
            float shakePad = Math.Max(0f, maxShakeX750);

            float maxAvailW = Math.Max(64f, logicW - (marginX750 + shakePad) * 2f);
            float peakW = safeW * effBaseScale * motionPeak;
            if (peakW > maxAvailW)
            {
                effBaseScale *= maxAvailW / peakW;
            }

            float peakScale = effBaseScale * motionPeak;
            float halfW = safeW * peakScale * 0.5f + shakePad;
            float halfH = safeH * peakScale * 0.5f;

            float minX = marginX750 + halfW;
            float maxX = logicW - marginX750 - halfW;
            float clampedX = minX <= maxX ? Math.Min(maxX, Math.Max(minX, x750)) : logicW * 0.5f;

            float safeTop = Math.Max(0f, topSafe750);
            float minY = safeTop + marginY750 + halfH + Math.Max(0f, maxRise750);
            float maxY = Math.Max(minY, logicH - marginY750 - halfH - Math.Max(0f, maxDrop750));
            float clampedY = minY <= maxY ? Math.Min(maxY, Math.Max(minY, y750)) : (safeTop + logicH) * 0.5f;

            return (clampedX, clampedY, effBaseScale);
        }
    }
}
