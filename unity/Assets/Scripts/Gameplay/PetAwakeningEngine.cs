using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 10 大 PAD 级个宠独立觉醒徽章（打破 4 职业模板同质化，每一只灵宠都有不可替代的构筑价值）：
    ///   - 团队向：先驱(开局速充)、横排(同色整行增伤)、抗封(免技能封印)、抗毒(毒珠减伤)、延时(转珠延秒)、灵耀(强化珠率与增伤)
    ///   - 个人爆发向：七连(7+连击爆发)、九宫(3×3九宫核爆)、四连(4连增伤破甲)、十字(5珠十字核爆)
    /// </summary>
    public enum PetAwakeningKind
    {
        SkillBoost = 0,     // 先驱：开局全队技能充能 +15%
        Combo7Enhance = 1,  // 七连：达 7+ 连击时，本宠伤害 ×1.45
        VdpKiller = 2,      // 九宫：消除 3×3 九宫格时，本宠伤害 ×1.55
        TpaStrike = 3,      // 四连：消除 4 珠连消时，本宠伤害 ×1.35 且额外无视防御 +20%
        CrossMaster = 4,    // 十字：消除 5 珠十字时，本宠伤害 ×1.50
        RowBoost = 5,       // 横排：全队同属性横排消除伤害 +15%
        BindResist = 6,     // 抗封：全队技能封印抗性 +25%
        PoisonResist = 7,   // 抗毒：全队毒珠自伤减免 25%
        ExtendTime = 8,     // 延时：全队转珠时间 +0.8 秒
        EnhancedDrop = 9,   // 灵耀：全队灵耀珠掉落率 +6%，本宠消灵耀珠伤害额外 +10%
    }

    public readonly struct PetAwakeningSlot
    {
        public readonly PetAwakeningKind Kind;
        public readonly int UnlockStar;
        public readonly bool Unlocked;
        public readonly bool FromAssist;

        public PetAwakeningSlot(PetAwakeningKind kind, int unlockStar, bool unlocked, bool fromAssist = false)
        {
            Kind = kind;
            UnlockStar = unlockStar;
            Unlocked = unlocked;
            FromAssist = fromAssist;
        }
    }

    public readonly struct PetAwakeningMeta
    {
        public readonly PetAwakeningKind Kind;
        public readonly string ShortName;
        public readonly string Glyph;
        public readonly string Summary;
        public readonly int AccentHex;

        public PetAwakeningMeta(PetAwakeningKind kind, string shortName, string glyph, string summary, int accentHex)
        {
            Kind = kind;
            ShortName = shortName;
            Glyph = glyph;
            Summary = summary;
            AccentHex = accentHex;
        }
    }

    public sealed class PetAssistCombatBonus
    {
        public string AssistPetId;
        public PetDef AssistDef;
        public int AssistLevel;
        public int AssistStar;
        public bool SameElement;
        public int BonusAtk;
        public int BonusHp;
        public int BonusRcv;
        public PetAwakeningKind InheritedAwakening;
        public SkillDef AssistSkill;
        public int AssistExtraChargeMax;
    }

    public sealed class TeamAwakeningAggregate
    {
        public int SkillBoostCount;
        public int BindResistCount;
        public int PoisonResistCount;
        public int ExtendTimeCount;
        public int EnhancedDropCount;
        public readonly Dictionary<string, int> RowBoostByElement = new Dictionary<string, int>(StringComparer.Ordinal);

        public double InitialChargeBonusPct => Math.Min(0.65, SkillBoostCount * 0.15);
        public double SkillSealResistAdd => Math.Min(1.0, BindResistCount * 0.25);
        public double PoisonDamageReducePct => Math.Min(0.80, PoisonResistCount * 0.25);
        public double DragTimeAddSec => Math.Min(4.0, ExtendTimeCount * 0.8);
        public double EnhancedDropRateAdd => Math.Min(0.24, EnhancedDropCount * 0.06);

        public double RowBonusForElement(string element)
        {
            if (string.IsNullOrEmpty(element)) return 0.0;
            return RowBoostByElement.TryGetValue(element, out int cnt) ? Math.Min(1.20, cnt * 0.15) : 0.0;
        }
    }

    /// <summary>
    /// 个宠独立觉醒徽章 + 轻量化 1 格「灵印附灵」纯逻辑引擎（零副作用、零外部资产依赖、100% 确定性覆盖全 100 只灵宠）。
    /// </summary>
    public static class PetAwakeningEngine
    {
        public const double SameElementAtkPct = 0.20;
        public const double SameElementHpRcvPct = 0.16;
        public const double CrossElementAtkPct = 0.15;
        public const double CrossElementHpRcvPct = 0.12;

        private static readonly PetAwakeningMeta[] MetaTable =
        {
            new PetAwakeningMeta(PetAwakeningKind.SkillBoost,    "先驱", "驱", "开局全队技能初始充能 +15%",               0xFFE066),
            new PetAwakeningMeta(PetAwakeningKind.Combo7Enhance, "七连", "七", "达 7+ 连击时，本宠攻击伤害 ×1.45",        0xFF8C5A),
            new PetAwakeningMeta(PetAwakeningKind.VdpKiller,     "九宫", "宫", "消除 3×3 九宫格时，本宠伤害 ×1.55",      0xE68CFF),
            new PetAwakeningMeta(PetAwakeningKind.TpaStrike,     "四连", "四", "4 珠连消时本宠伤害 ×1.35 并破甲 +20%",   0x6EE2FF),
            new PetAwakeningMeta(PetAwakeningKind.CrossMaster,   "十字", "十", "消除 5 珠十字时，本宠伤害 ×1.50",        0xFFD452),
            new PetAwakeningMeta(PetAwakeningKind.RowBoost,      "横排", "排", "全队同属性满横排消除伤害 +15%",          0xFF7A66),
            new PetAwakeningMeta(PetAwakeningKind.BindResist,    "抗封", "抗", "全队技能封印抗性 +25%（4枚免疫）",       0x6CE8C4),
            new PetAwakeningMeta(PetAwakeningKind.PoisonResist,  "抗毒", "净", "全队毒珠反噬自伤减免 25%",              0x8AF08A),
            new PetAwakeningMeta(PetAwakeningKind.ExtendTime,    "延时", "时", "全队拖珠思考时间 +0.8 秒",              0x7CE8FF),
            new PetAwakeningMeta(PetAwakeningKind.EnhancedDrop,  "灵耀", "耀", "灵耀珠掉落 +6% 且消灵耀珠额外 +10% 伤害", 0xFFF08A),
        };

        // 10 大旗舰 UR + 核心中盘 SSR 专属手打觉醒组合（确保每只招牌宠拥有鲜明构筑标签）
        private static readonly Dictionary<string, PetAwakeningKind[]> SignatureAwakenings =
            new Dictionary<string, PetAwakeningKind[]>(StringComparer.Ordinal)
            {
                // 10 Flagship URs (4 slots each)
                ["pet_002"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.Combo7Enhance, PetAwakeningKind.Combo7Enhance, PetAwakeningKind.TpaStrike },
                ["pet_006"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.VdpKiller,     PetAwakeningKind.Combo7Enhance, PetAwakeningKind.EnhancedDrop },
                ["pet_008"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.RowBoost,      PetAwakeningKind.RowBoost,      PetAwakeningKind.EnhancedDrop },
                ["pet_013"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.VdpKiller,     PetAwakeningKind.VdpKiller,     PetAwakeningKind.ExtendTime },
                ["pet_018"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.BindResist,    PetAwakeningKind.PoisonResist,  PetAwakeningKind.ExtendTime },
                ["pet_022"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.Combo7Enhance, PetAwakeningKind.TpaStrike,     PetAwakeningKind.ExtendTime },
                ["pet_026"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.SkillBoost,    PetAwakeningKind.Combo7Enhance, PetAwakeningKind.VdpKiller },
                ["pet_030"] = new[] { PetAwakeningKind.CrossMaster, PetAwakeningKind.CrossMaster,  PetAwakeningKind.BindResist,    PetAwakeningKind.PoisonResist },
                ["pet_058"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.BindResist,    PetAwakeningKind.ExtendTime,    PetAwakeningKind.EnhancedDrop },
                ["pet_100"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.RowBoost,      PetAwakeningKind.Combo7Enhance, PetAwakeningKind.PoisonResist },

                // 5 Mid-Game Loop / Pierce SSRs (3 slots each)
                ["pet_011"] = new[] { PetAwakeningKind.BindResist, PetAwakeningKind.TpaStrike,     PetAwakeningKind.SkillBoost },
                ["pet_023"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.Combo7Enhance, PetAwakeningKind.EnhancedDrop },
                ["pet_025"] = new[] { PetAwakeningKind.SkillBoost, PetAwakeningKind.RowBoost,      PetAwakeningKind.Combo7Enhance },
                ["pet_056"] = new[] { PetAwakeningKind.ExtendTime, PetAwakeningKind.PoisonResist,  PetAwakeningKind.SkillBoost },
                ["pet_029"] = new[] { PetAwakeningKind.VdpKiller,  PetAwakeningKind.BindResist,    PetAwakeningKind.ExtendTime },
            };

        public static PetAwakeningMeta GetMeta(PetAwakeningKind kind)
        {
            int idx = (int)kind;
            return idx >= 0 && idx < MetaTable.Length ? MetaTable[idx] : MetaTable[0];
        }

        /// <summary>返回指定灵宠的 2~4 枚独立觉醒槽及当前星级下的解锁状态（UR 4 槽，SR/SSR 3 槽，R 2 槽）。</summary>
        public static List<PetAwakeningSlot> ResolveSlots(PetDef pet, int star, PetAwakeningKind? inheritedAssistKind = null)
        {
            var list = new List<PetAwakeningSlot>(5);
            if (pet == null) return list;

            PetAwakeningKind[] kinds = ResolveBaseKinds(pet);
            int curStar = Math.Max(1, star);
            for (int i = 0; i < kinds.Length; i++)
            {
                // UR 前 2 槽 1 星即解锁，第 3 槽 2 星，第 4 槽 3 星；其他品质第 1 槽 1 星、第 2 槽 2 星、第 3 槽 3 星
                int reqStar = pet.Rarity >= 4
                    ? (i <= 1 ? 1 : i)
                    : (i + 1);
                list.Add(new PetAwakeningSlot(kinds[i], reqStar, curStar >= reqStar, fromAssist: false));
            }
            if (inheritedAssistKind.HasValue)
            {
                list.Add(new PetAwakeningSlot(inheritedAssistKind.Value, 1, unlocked: true, fromAssist: true));
            }
            return list;
        }

        /// <summary>返回灵宠被挂载为「灵印附灵」时传承给宿主的核心第 1 枚觉醒徽章。</summary>
        public static PetAwakeningKind PrimaryAssistAwakening(PetDef assistPet)
        {
            if (assistPet == null) return PetAwakeningKind.ExtendTime;
            var kinds = ResolveBaseKinds(assistPet);
            return kinds.Length > 0 ? kinds[0] : PetAwakeningKind.ExtendTime;
        }

        private static PetAwakeningKind[] ResolveBaseKinds(PetDef pet)
        {
            if (SignatureAwakenings.TryGetValue(pet.Id, out var sig)) return sig;

            var arch = LeaderArchetypeEngine.ResolveProfile(pet);
            int slotCount = pet.Rarity >= 4 ? 4 : (pet.Rarity >= 2 ? 3 : 2);
            var arr = new PetAwakeningKind[slotCount];

            // 槽位 1：按定位/流派赋予核心身份觉醒
            if (pet.Role == "healer") arr[0] = PetAwakeningKind.ExtendTime;
            else if (pet.Role == "tank") arr[0] = PetAwakeningKind.BindResist;
            else if (pet.Role == "support") arr[0] = PetAwakeningKind.SkillBoost;
            else
            {
                switch (arch?.Kind)
                {
                    case LeaderArchetypeKind.MonoFirework: arr[0] = PetAwakeningKind.RowBoost; break;
                    case LeaderArchetypeKind.ShapeMaster:  arr[0] = PetAwakeningKind.VdpKiller; break;
                    case LeaderArchetypeKind.HeartBastion: arr[0] = PetAwakeningKind.CrossMaster; break;
                    case LeaderArchetypeKind.RainbowChase: arr[0] = PetAwakeningKind.TpaStrike; break;
                    default:                               arr[0] = PetAwakeningKind.Combo7Enhance; break;
                }
            }

            // 槽位 2：按五行赋予差异化功能/爆发觉醒
            if (slotCount >= 2)
            {
                switch (pet.Element)
                {
                    case "metal": arr[1] = PetAwakeningKind.TpaStrike; break;
                    case "wood":  arr[1] = PetAwakeningKind.PoisonResist; break;
                    case "water": arr[1] = PetAwakeningKind.EnhancedDrop; break;
                    case "fire":  arr[1] = PetAwakeningKind.RowBoost; break;
                    default:      arr[1] = PetAwakeningKind.CrossMaster; break;
                }
            }

            // 槽位 3（SR+）：补齐构筑策略向觉醒（先驱 / 延时 / 九宫 / 抗封）
            if (slotCount >= 3)
            {
                if (pet.Role == "attacker") arr[2] = pet.Rarity >= 3 ? PetAwakeningKind.SkillBoost : PetAwakeningKind.EnhancedDrop;
                else if (pet.Role == "tank") arr[2] = PetAwakeningKind.PoisonResist;
                else if (pet.Role == "healer") arr[2] = PetAwakeningKind.BindResist;
                else arr[2] = PetAwakeningKind.ExtendTime;
            }

            // 槽位 4（UR）：额外爆发或先驱
            if (slotCount >= 4)
            {
                arr[3] = pet.Role == "attacker" ? PetAwakeningKind.Combo7Enhance : PetAwakeningKind.SkillBoost;
            }
            return arr;
        }

        /// <summary>计算 1 格「灵印附灵」带来的完整战力加成（属性传承 + 同属增益 + 继承第 1 觉醒 + 二段灵印技能）。</summary>
        public static PetAssistCombatBonus ComputeAssistBonus(
            PetDef hostPet,
            PetDef assistPet,
            int assistLevel,
            int assistStar,
            BalanceDatabase db = null)
        {
            if (hostPet == null || assistPet == null || hostPet.Id == assistPet.Id) return null;
            db = db ?? BalanceDatabase.Instance;
            int lv = Math.Max(1, assistLevel);
            int st = Math.Max(1, assistStar);
            bool sameEl = string.Equals(hostPet.Element, assistPet.Element, StringComparison.Ordinal);

            int aAtk = Formulas.PetAtk(assistPet, lv, st, db);
            int aHp = Formulas.PetHp(assistPet, lv, st, db);
            int aRcv = Formulas.PetRcv(assistPet, lv, st, db);

            double atkPct = sameEl ? SameElementAtkPct : CrossElementAtkPct;
            double hpRcvPct = sameEl ? SameElementHpRcvPct : CrossElementHpRcvPct;
            var assistSkill = SkillEngine.SkillForPet(assistPet, st, lv, db);
            int extraCharge = assistSkill != null ? Formulas.ChargeMaxForCd(assistSkill.Cd, db) : 0;

            return new PetAssistCombatBonus
            {
                AssistPetId = assistPet.Id,
                AssistDef = assistPet,
                AssistLevel = lv,
                AssistStar = st,
                SameElement = sameEl,
                BonusAtk = Math.Max(1, (int)Math.Round(aAtk * atkPct)),
                BonusHp = Math.Max(1, (int)Math.Round(aHp * hpRcvPct)),
                BonusRcv = Math.Max(1, (int)Math.Round(aRcv * hpRcvPct)),
                InheritedAwakening = PrimaryAssistAwakening(assistPet),
                AssistSkill = assistSkill,
                AssistExtraChargeMax = extraCharge,
            };
        }

        /// <summary>汇总全队（含每槽附灵继承）的团队型觉醒增益。</summary>
        public static TeamAwakeningAggregate AggregateTeam(IReadOnlyList<TeamPetUnit> team)
        {
            var agg = new TeamAwakeningAggregate();
            if (team == null) return agg;
            for (int i = 0; i < team.Count; i++)
            {
                var u = team[i];
                if (u?.Awakenings == null) continue;
                for (int k = 0; k < u.Awakenings.Count; k++)
                {
                    var slot = u.Awakenings[k];
                    if (!slot.Unlocked) continue;
                    switch (slot.Kind)
                    {
                        case PetAwakeningKind.SkillBoost:
                            agg.SkillBoostCount++;
                            break;
                        case PetAwakeningKind.BindResist:
                            agg.BindResistCount++;
                            break;
                        case PetAwakeningKind.PoisonResist:
                            agg.PoisonResistCount++;
                            break;
                        case PetAwakeningKind.ExtendTime:
                            agg.ExtendTimeCount++;
                            break;
                        case PetAwakeningKind.EnhancedDrop:
                            agg.EnhancedDropCount++;
                            break;
                        case PetAwakeningKind.RowBoost:
                        {
                            string el = u.Def?.Element;
                            if (!string.IsNullOrEmpty(el))
                            {
                                agg.RowBoostByElement[el] = agg.RowBoostByElement.TryGetValue(el, out int c) ? c + 1 : 1;
                            }
                            break;
                        }
                    }
                }
            }
            return agg;
        }

        /// <summary>计算单只灵宠在当组消除下的个人觉醒伤害乘区（7C / 九宫 / 四连 / 十字 / 灵耀强化）与额外破甲率。</summary>
        public static (double dmgMult, double extraDefIgnore) EvaluatePersonalStrikeBonus(
            TeamPetUnit pet,
            MatchGroup group,
            int totalCombo)
        {
            if (pet?.Awakenings == null || group == null) return (1.0, 0.0);
            double mult = 1.0;
            double defIgnore = 0.0;
            for (int i = 0; i < pet.Awakenings.Count; i++)
            {
                var slot = pet.Awakenings[i];
                if (!slot.Unlocked) continue;
                switch (slot.Kind)
                {
                    case PetAwakeningKind.Combo7Enhance:
                        if (totalCombo >= 7) mult *= 1.45;
                        break;
                    case PetAwakeningKind.VdpKiller:
                        if (group.Shape == MatchShapeKind.VdpBox3x3) mult *= 1.55;
                        break;
                    case PetAwakeningKind.TpaStrike:
                        if (group.Shape == MatchShapeKind.Tpa4)
                        {
                            mult *= 1.35;
                            defIgnore += 0.20;
                        }
                        break;
                    case PetAwakeningKind.CrossMaster:
                        if (group.Shape == MatchShapeKind.Cross5) mult *= 1.50;
                        break;
                    case PetAwakeningKind.EnhancedDrop:
                        if (group.EnhancedCount > 0) mult *= 1.10;
                        break;
                }
            }
            return (Math.Min(6.5, mult), Math.Min(0.60, defIgnore));
        }
    }
}
