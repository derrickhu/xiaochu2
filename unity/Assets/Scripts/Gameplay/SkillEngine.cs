using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class SkillCaster
    {
        public string Kind; // "pet" | "enemy"
        public double Atk;
        public string Element;
        public int? PetIndex;
        public PetDef PetDef;
        public double CritRate;
        public double CritDamage;
    }

    public sealed class SkillRuntimeEnemy
    {
        public int Hp;
        public int MaxHp;
        public int Atk;
        public int Def;
        public string Element;
    }

    public sealed class SkillRuntimeContext
    {
        public SkillRuntimeEnemy Enemy;
        public int HeroHp;
        public int HeroMaxHp;
        public int TeamRcvTotal;
        public int TeamAtkTotal;
        public double TeamDamageBuffMult;
        public double EnemyDamageReduction;
        public double TeamHealBonus;
        public bool EnemyEnraged;
        public bool EnemyResolute;
        public bool EnemyUndying;
        public int TeamSize;
        public ResistQuota TeamResists;
        public int LastCombo;
        public Func<double> Rng;
    }

    public sealed class SkillDamageEvent
    {
        public string Target; // "enemy" | "hero"
        public int Amount;
        public string Element;
        public string Vfx;
    }

    public sealed class SkillHealEvent
    {
        public string Target; // "team" | "enemy"
        public int Amount;
        public string Vfx;
    }

    public sealed class SkillStatusEvent
    {
        public string Target; // "team" | "enemy"
        public string Status;
        public double Value;
        public int? Turns;
        public string Stack;
        public string Vfx;
        public string Element;
    }

    public sealed class SkillBoardRequest
    {
        public string Type; // convertOrbs | boardWash | sealRandom | unsealAll | unshroudAll | sealElement
        public string To;
        public string From;
        public string Element;
        public int Count;
        public int HeartCount;
        public string Shape;
        public List<string> Colors;
        public bool UnlockBoard;
        public bool UnshroudBoard;
        public string Vfx;
    }

    public sealed class SkillTransformEvent
    {
        public int PetIndex;
        public double AtkMult;
        public int CdOverride;
        public string TransformTitle;
        public string TransformSkillId;
    }

    public sealed class SkillResult
    {
        public SkillDef Skill;
        public SkillCaster Caster;
        public string Action;
        public List<SkillDamageEvent> DamageEvents = new List<SkillDamageEvent>();
        public List<SkillHealEvent> HealEvents = new List<SkillHealEvent>();
        public List<SkillStatusEvent> StatusEvents = new List<SkillStatusEvent>();
        public List<SkillBoardRequest> BoardRequests = new List<SkillBoardRequest>();
        public SkillTransformEvent TransformEvent;
        public bool TransformTriggered;
        public bool IsAssistSkillCast;
        public int TeamCdDelta;
        public bool CleanseTeam;
        public int EnemyAttackDelay;
        public bool ImmuneControl;
        public bool EnemyDead;
        public int TotalDamage;
        public int TotalHeal;
    }

    /// <summary>
    /// 技能执行引擎（1:1 对齐 src/game/battle/SkillEngine.ts，支持全部 30+ 技能效果）。
    /// </summary>
    public static class SkillEngine
    {
        public static SkillDef SkillForPet(PetDef pet, int star = 1, int level = 1, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int tier = db.GetStarProfile(star).SkillTier;
            double masteryMult = Formulas.MasteryEffectMult(Formulas.SkillMasteryRank(level, db), db);
            var baseSkill = db.GetSkill(pet.SkillId);
            return ApplyPetSkillModifiers(baseSkill, pet, tier, masteryMult, db);
        }

        public static SkillDef SkillForEnemy(string skillId, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            return db.GetSkill(skillId);
        }

        public static SkillDef ApplyPetSkillModifiers(SkillDef skill, PetDef pet, int skillTier, double masteryMult, BalanceDatabase db)
        {
            if (skill == null) return null;
            var bonus = db.Root.SkillTiers.Bonus.TryGetValue(skillTier.ToString(), out var tb)
                ? tb
                : new SkillTierBonusDef();
            SkillStarOverrideDef ov = null;
            if (db.Root.SkillTiers.StarOverrides != null
                && db.Root.SkillTiers.StarOverrides.TryGetValue(skill.Id, out var byTier)
                && byTier != null)
            {
                byTier.TryGetValue(skillTier.ToString(), out ov);
            }

            int cd = skill.Cd + bonus.CdDelta + (ov?.CdDelta ?? 0);
            double effectMult = ov?.EffectMult ?? (1.0 + bonus.EffectPct);
            effectMult *= db.GetRaritySkillPower(pet.Rarity);
            effectMult *= masteryMult;

            int convertBonus = 0;
            if (pet.SkillTraits != null)
            {
                for (int i = 0; i < pet.SkillTraits.Count; i++)
                {
                    var t = pet.SkillTraits[i];
                    if (t.Type != "skillModifier" || t.SkillId != skill.Id) continue;
                    cd += t.CdDelta ?? 0;
                    effectMult *= 1.0 + (t.EffectPctBonus ?? 0.0);
                    convertBonus += t.ConvertCountBonus ?? 0;
                }
            }

            var clonedEffects = new List<SkillEffectDef>(skill.Effects.Count);
            for (int i = 0; i < skill.Effects.Count; i++)
            {
                var eff = skill.Effects[i].Clone();
                if (eff.Kind == "damage" || eff.Kind == "multiHit" || eff.Kind == "dot")
                    eff.Multiplier *= effectMult;
                else if (eff.Kind == "heal" || eff.Kind == "shield")
                    eff.Pct *= effectMult;
                else if (eff.Kind == "convertOrbs")
                    eff.Count += convertBonus;
                else if (eff.Kind == "gravity")
                    eff.Pct = Math.Min(0.5, eff.Pct * effectMult);
                else if (eff.Kind == "elementDamageBuff" && eff.Mult.HasValue)
                    eff.Mult = 1.0 + (eff.Mult.Value - 1.0) * effectMult;
                clonedEffects.Add(eff);
            }

            return new SkillDef
            {
                Id = skill.Id,
                Name = skill.Name,
                Desc = ov?.Desc ?? skill.Desc,
                Category = skill.Category,
                Cd = Math.Max(1, cd),
                Owner = skill.Owner,
                Trigger = skill.Trigger,
                Target = skill.Target,
                Vfx = skill.Vfx,
                Effects = clonedEffects,
                Tags = skill.Tags,
                BasePower = skill.BasePower,
            };
        }

        public static SkillResult RunChargedAttack(SkillDef skill, SkillCaster caster, double multiplier, string releaseVfx)
        {
            int amount = (int)Math.Floor(caster.Atk * multiplier);
            var res = new SkillResult
            {
                Skill = skill,
                Caster = caster,
                Action = "chargedAttack",
            };
            res.DamageEvents.Add(new SkillDamageEvent
            {
                Target = "hero",
                Amount = amount,
                Element = caster.Element,
                Vfx = releaseVfx,
            });
            return res;
        }

        public static SkillResult RunSkill(SkillDef skill, SkillCaster caster, SkillRuntimeContext ctx, BalanceDatabase db = null)
        {
            if (skill == null) return null;
            db = db ?? BalanceDatabase.Instance;
            string vfx = string.IsNullOrEmpty(skill.Vfx) ? "petProjectile" : skill.Vfx;
            var res = new SkillResult
            {
                Skill = skill,
                Caster = caster,
                Action = InferAction(skill),
            };

            for (int i = 0; i < skill.Effects.Count; i++)
            {
                if (!RunEffect(skill.Effects[i], vfx, caster, ctx, res, db))
                    return null;
            }
            return res;
        }

        private static bool RunEffect(SkillEffectDef e, string vfx, SkillCaster caster, SkillRuntimeContext ctx, SkillResult res, BalanceDatabase db)
        {
            switch (e.Kind)
            {
                case "damage":
                {
                    int amt = ResolveHitAmount(e, caster, ctx, db);
                    res.DamageEvents.Add(new SkillDamageEvent
                    {
                        Target = caster.Kind == "enemy" ? "hero" : "enemy",
                        Amount = amt,
                        Element = string.IsNullOrEmpty(e.Element) ? caster.Element : e.Element,
                        Vfx = vfx,
                    });
                    return true;
                }
                case "multiHit":
                {
                    string target = caster.Kind == "enemy" ? "hero" : "enemy";
                    string el = string.IsNullOrEmpty(e.Element) ? caster.Element : e.Element;
                    for (int h = 0; h < e.Hits; h++)
                    {
                        res.DamageEvents.Add(new SkillDamageEvent
                        {
                            Target = target,
                            Amount = ResolveHitAmount(e, caster, ctx, db),
                            Element = el,
                            Vfx = vfx,
                        });
                    }
                    return true;
                }
                case "dot":
                {
                    double comboFactor = caster.Kind == "pet" ? Formulas.SkillComboFactor(ctx.LastCombo, db) : 1.0;
                    int perTurn = Math.Max(1, (int)Math.Floor(DamageSourceValue(e.Source, caster, ctx) * e.Multiplier * comboFactor));
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = caster.Kind == "enemy" ? "team" : "enemy",
                        Status = "dot",
                        Value = perTurn,
                        Turns = e.Turns,
                        Stack = "replace",
                        Vfx = vfx,
                    });
                    return true;
                }
                case "stun":
                    if (ctx.EnemyResolute) { res.ImmuneControl = true; return true; }
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "stun", Value = 1, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "defenseBreak":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "enemyDefenseBreak", Value = e.Pct, Turns = e.Turns, Stack = "max", Vfx = vfx });
                    return true;
                case "heal":
                {
                    if (e.OnlyIfDamaged && ctx.Enemy.Hp >= ctx.Enemy.MaxHp) return false;
                    double baseVal = e.Source == "teamMaxHp" ? ctx.HeroMaxHp
                        : (e.Source == "teamRcv" ? ctx.TeamRcvTotal : ctx.Enemy.MaxHp);
                    string target = e.Source == "enemyMaxHp" ? "enemy" : "team";
                    double healMult = target == "team" ? 1.0 + Math.Max(0.0, ctx.TeamHealBonus) : 1.0;
                    res.HealEvents.Add(new SkillHealEvent { Target = target, Amount = (int)Math.Floor(baseVal * e.Pct * healMult), Vfx = vfx });
                    return true;
                }
                case "shield":
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "team", Status = "shield", Value = Math.Floor(ctx.HeroMaxHp * e.Pct),
                        Stack = string.IsNullOrEmpty(e.Stack) ? "max" : e.Stack, Vfx = vfx,
                    });
                    return true;
                case "status":
                    if (e.Status == "teamDamageBuff")
                    {
                        res.StatusEvents.Add(new SkillStatusEvent
                        {
                            Target = "team", Status = "teamDamageBuff", Value = e.Mult ?? 1.0,
                            Turns = e.Turns, Stack = string.IsNullOrEmpty(e.Stack) ? "replace" : e.Stack, Vfx = vfx,
                        });
                    }
                    else
                    {
                        res.StatusEvents.Add(new SkillStatusEvent
                        {
                            Target = "enemy", Status = "enemyDamageReduction", Value = e.Reduction ?? 0.0,
                            Turns = e.Turns, Stack = string.IsNullOrEmpty(e.Stack) ? "ignoreIfPresent" : e.Stack, Vfx = vfx,
                        });
                    }
                    return true;
                case "convertOrbs":
                    res.BoardRequests.Add(new SkillBoardRequest
                    {
                        Type = "convertOrbs",
                        To = e.To,
                        From = e.From,
                        Element = e.Element,
                        Count = e.Count,
                        HeartCount = e.HeartCount,
                        Shape = string.IsNullOrEmpty(e.Shape) ? "random" : e.Shape,
                        UnlockBoard = e.UnlockBoard,
                        UnshroudBoard = e.UnshroudBoard,
                        Vfx = vfx,
                    });
                    return true;
                case "boardWash":
                    res.BoardRequests.Add(new SkillBoardRequest
                    {
                        Type = "boardWash",
                        Colors = e.Colors != null ? new List<string>(e.Colors) : new List<string>(),
                        UnlockBoard = e.UnlockBoard,
                        UnshroudBoard = e.UnshroudBoard,
                        Vfx = vfx,
                    });
                    return true;
                case "comboAdd":
                {
                    int add = e.Amount > 0 ? e.Amount : (e.Count > 0 ? e.Count : 1);
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "team",
                        Status = "comboAdd",
                        Value = add,
                        Turns = Math.Max(1, e.Turns),
                        Stack = "max",
                        Vfx = vfx,
                    });
                    return true;
                }
                case "pierceVoid":
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "team",
                        Status = "pierceVoid",
                        Value = 1,
                        Turns = Math.Max(1, e.Turns),
                        Stack = "max",
                        Vfx = vfx,
                    });
                    return true;
                case "pierceAbsorb":
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "team",
                        Status = "pierceAbsorb",
                        Value = 1,
                        Turns = Math.Max(1, e.Turns),
                        Stack = "max",
                        Vfx = vfx,
                    });
                    return true;
                case "ctwFreeArrange":
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "team",
                        Status = "ctwFreeArrange",
                        Value = e.Seconds > 0.5 ? e.Seconds : 6.0,
                        Turns = Math.Max(1, e.Turns),
                        Stack = "max",
                        Vfx = vfx,
                    });
                    return true;
                case "transform":
                    res.TransformEvent = new SkillTransformEvent
                    {
                        PetIndex = caster.PetIndex ?? -1,
                        AtkMult = e.AtkMult > 1.0 ? e.AtkMult : 1.35,
                        CdOverride = e.CdOverride > 0 ? e.CdOverride : 2,
                        TransformTitle = string.IsNullOrEmpty(e.TransformTitle) ? "觉醒真身" : e.TransformTitle,
                        TransformSkillId = e.TransformSkillId,
                    };
                    return true;
                case "charge":
                    res.StatusEvents.Add(new SkillStatusEvent
                    {
                        Target = "enemy", Status = "charge", Value = e.Multiplier,
                        Stack = "replace", Vfx = string.IsNullOrEmpty(e.ReleaseVfx) ? "enemyAttack" : e.ReleaseVfx,
                    });
                    return true;
                case "gravity":
                    res.DamageEvents.Add(new SkillDamageEvent { Target = "enemy", Amount = Math.Max(1, (int)Math.Floor(ctx.Enemy.Hp * e.Pct)), Vfx = vfx });
                    return true;
                case "haste":
                    res.TeamCdDelta += e.Amount;
                    return true;
                case "purify":
                    if (e.UnsealBoard) res.BoardRequests.Add(new SkillBoardRequest { Type = "unsealAll", Vfx = vfx });
                    if (e.UnshroudBoard) res.BoardRequests.Add(new SkillBoardRequest { Type = "unshroudAll", Vfx = vfx });
                    if (e.CleanseTeam) res.CleanseTeam = true;
                    return true;
                case "delayEnemyAttack":
                    if (ctx.EnemyResolute) { res.ImmuneControl = true; return true; }
                    res.EnemyAttackDelay += e.Turns;
                    return true;
                case "extraDragTime":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "extraDragTime", Value = e.Seconds, Turns = e.Turns, Stack = "max", Vfx = vfx });
                    return true;
                case "guaranteedCrit":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "guaranteedCrit", Value = 1, Turns = e.Turns, Stack = "max", Vfx = vfx });
                    return true;
                case "elementDamageBuff":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "elementDamageBuff", Value = e.Mult ?? 1.0, Turns = e.Turns, Stack = "replace", Element = e.Element, Vfx = vfx });
                    return true;
                case "sealOrbs":
                {
                    int cnt = Formulas.ApplyResist(e.Count, ctx.TeamResists?.Get("sealOrbs") ?? 0.0);
                    if (cnt <= 0) return false;
                    res.BoardRequests.Add(new SkillBoardRequest { Type = "sealRandom", Count = cnt, Vfx = vfx });
                    return true;
                }
                case "timeSqueeze":
                {
                    int turns = Formulas.ApplyResist(e.Turns, ctx.TeamResists?.Get("timeSqueeze") ?? 0.0);
                    if (turns <= 0) return false;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "timeSqueeze", Value = e.Seconds, Turns = turns, Stack = "max", Vfx = vfx });
                    return true;
                }
                case "healBlock":
                {
                    int turns = Formulas.ApplyResist(e.Turns, ctx.TeamResists?.Get("healBlock") ?? 0.0);
                    if (turns <= 0) return false;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "healBlock", Value = e.Mult ?? 0.5, Turns = turns, Stack = "replace", Vfx = vfx });
                    return true;
                }
                case "enrage":
                    if (ctx.EnemyEnraged || ctx.Enemy.Hp > ctx.Enemy.MaxHp * e.Threshold) return false;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "enrage", Value = e.AtkMult, Stack = "ignoreIfPresent", Vfx = vfx });
                    return true;
                case "atkDebuff":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "atkDebuff", Value = e.Mult ?? 0.6, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "elementAbsorb":
                {
                    string el = string.IsNullOrEmpty(e.Element) ? db.CounterElementOf(ctx.Enemy.Element) : e.Element;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "elementAbsorb", Value = e.Mult ?? 0.2, Turns = e.Turns, Stack = "replace", Element = el, Vfx = vfx });
                    return true;
                }
                case "counterAttack":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "counterStrike", Value = e.Multiplier, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "elementGate":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "elementGate", Value = e.Need, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "comboGate":
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "comboGate", Value = e.Need, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "damageVoid":
                {
                    int threshold = Math.Max(1, (int)Math.Floor(ctx.Enemy.MaxHp * e.ThresholdPct));
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "damageVoid", Value = threshold, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                }
                case "damageAbsorb":
                {
                    double pct = e.ThresholdPct > 0 ? e.ThresholdPct : 0.18;
                    int threshold = Math.Max(1, (int)Math.Floor(ctx.Enemy.MaxHp * pct));
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "damageAbsorb", Value = threshold, Turns = Math.Max(1, e.Turns), Stack = "replace", Vfx = vfx });
                    return true;
                }
                case "undying":
                    if (ctx.EnemyUndying || ctx.Enemy.Hp <= ctx.Enemy.MaxHp * e.HpThresholdPct) return false;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "undying", Value = e.HpThresholdPct, Stack = "ignoreIfPresent", Vfx = vfx });
                    return true;
                case "counterSeal":
                    res.BoardRequests.Add(new SkillBoardRequest { Type = "sealElement", Element = db.CounterElementOf(ctx.Enemy.Element), Vfx = vfx });
                    return true;
                case "resolve":
                    if (ctx.EnemyResolute) return false;
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "enemy", Status = "resolve", Value = 1, Turns = e.Turns, Stack = "replace", Vfx = vfx });
                    return true;
                case "skillSeal":
                {
                    if (ctx.TeamSize <= 0) return false;
                    int turns = Formulas.ApplyResist(e.Turns, ctx.TeamResists?.Get("skillSeal") ?? 0.0);
                    if (turns <= 0) return false;
                    double r = ctx.Rng != null ? ctx.Rng() : 0.0;
                    int petIndex = Math.Min(ctx.TeamSize - 1, (int)Math.Floor(r * ctx.TeamSize));
                    res.StatusEvents.Add(new SkillStatusEvent { Target = "team", Status = "skillSeal", Value = petIndex, Turns = turns, Stack = "replace", Vfx = vfx });
                    return true;
                }
                default:
                    return true;
            }
        }

        private static int ResolveHitAmount(SkillEffectDef e, SkillCaster caster, SkillRuntimeContext ctx, BalanceDatabase db)
        {
            double raw = DamageSourceValue(e.Source, caster, ctx) * e.Multiplier;
            double critFactor = caster.Kind == "pet" ? Formulas.ExpectedCritFactor(caster.CritRate, caster.CritDamage, db) : 1.0;
            double comboFactor = caster.Kind == "pet" ? Formulas.SkillComboFactor(ctx.LastCombo, db) : 1.0;
            double counterMult = (caster.Kind != "pet" || e.Source == "teamAtk" || e.ApplyCounter == false)
                ? 1.0
                : Formulas.SkillElementMultiplier(string.IsNullOrEmpty(e.Element) ? caster.Element : e.Element, ctx.Enemy.Element, db);
            double defMult = e.ApplyDefense == false ? 1.0 : (1.0 - Formulas.DefenseReduction(ctx.Enemy.Def, db));
            double buffMult = e.ApplyDmgBuff == false ? 1.0 : ctx.TeamDamageBuffMult;
            double redMult = e.ApplyEnemyReduction == false ? 1.0 : (1.0 - ctx.EnemyDamageReduction);
            return Math.Max(1, (int)Math.Floor(raw * critFactor * comboFactor * counterMult * defMult * buffMult * redMult));
        }

        private static double DamageSourceValue(string source, SkillCaster caster, SkillRuntimeContext ctx)
        {
            if (source == "teamAtk") return ctx.TeamAtkTotal;
            if (source == "enemyAtk") return ctx.Enemy.Atk;
            return caster.Atk;
        }

        private static string InferAction(SkillDef skill)
        {
            if (skill.Effects == null || skill.Effects.Count == 0) return "dmgBoost";
            var e = skill.Effects[0];
            switch (e.Kind)
            {
                case "damage": return e.Source == "teamAtk" ? "teamAttack" : "instantDmg";
                case "heal": return e.Source == "enemyMaxHp" ? "heal" : "healPct";
                case "status": return e.Status == "teamDamageBuff" ? "dmgBoost" : "enemyShield";
                case "delayEnemyAttack": return "delayAttack";
                case "extraDragTime": return "extraTime";
                case "guaranteedCrit": return "critBoost";
                case "elementDamageBuff": return "elementBuff";
                case "counterAttack": return "counterStrike";
                case "boardWash": return "boardWash";
                case "comboAdd": return "comboAdd";
                case "pierceVoid": return "pierceVoid";
                case "pierceAbsorb": return "pierceAbsorb";
                case "ctwFreeArrange": return "ctwFreeArrange";
                case "transform": return "transform";
                default: return e.Kind;
            }
        }
    }
}
