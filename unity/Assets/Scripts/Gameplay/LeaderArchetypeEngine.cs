using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 六大规则型流派队长技（PAD 级机制驱动，真正改变每一手转珠策略）：
    ///   1. RainbowChase  多色追打流（消 3/4 色触发高倍 + 固定追打真伤克制不灭根性）
    ///   2. ComboFury     极连狂暴流（5/7/9 连阶梯暴涨）
    ///   3. MonoFirework  纯色花火流（5+ 大消 / 横排齐鸣高倍 + 额外强化珠掉落）
    ///   4. ShapeMaster   阵形宗师流（4连/L字/十字/九宫触发高倍 + 减伤护体 + 强化珠掉落）
    ///   5. HeartBastion  心盾铁壁流（消心/心十字高倍爆发 + 高额减伤 + 强回复）
    ///   6. GrandBoard7x6 乾坤大盘流（直接将棋盘扩展至 7×6=42 格 + 基础高倍！）
    /// </summary>
    public enum LeaderArchetypeKind
    {
        ComboFury = 0,
        RainbowChase = 1,
        MonoFirework = 2,
        ShapeMaster = 3,
        HeartBastion = 4,
        GrandBoard7x6 = 5,
    }

    public sealed class LeaderArchetypeProfile
    {
        public LeaderArchetypeKind Kind;
        public string Title;
        public string ShortBadge;
        public string RuleSummary;
        public string PetId;
        public string PetName;
        public string Element;
        public int Rarity;
        public double BaseMult;
        public double TriggerMult;
        public double PeakMult;
        public double ExtraDamageReduction;
        public int TrueDamageFollowUpBase;
        public double EnhancedOrbDropBonus;
        public bool Enables7x6Board;
        public int TriggerBonusCombo;
        public int PeakBonusCombo;
    }

    public readonly struct MultiplierChip
    {
        public readonly string Kind;  // "combo" | "main" | "co" | "shape" | "star" | "mass" | "fua" | "gate"
        public readonly string Label;

        public MultiplierChip(string kind, string label)
        {
            Kind = kind;
            Label = label;
        }
    }

    public sealed class DualLeaderTurnVerdict
    {
        public double MainLeaderMult = 1.0;
        public double CoLeaderMult = 1.0;
        public double CombinedLeaderMult = 1.0;
        public bool MainTriggered;
        public bool CoTriggered;
        public double ExtraDamageReduction;
        public int AutoFollowUpTrueDamage;
        public int BonusCombo;
        public string MainTag = "";
        public string CoTag = "";
    }

    /// <summary>
    /// 双队长流派协同与 UR 副属性双打点纯逻辑引擎（零副作用，100% 确定性单测覆盖）。
    /// - 槽位 0 = 主队长，助战宠（或队尾压阵宠）= 副队长，两套流派规则乘算叠加！
    /// - UR（稀有度 >= 4）灵宠自带副属性双打点：消除副属性珠时自动追加 35% 攻击力副属性连击。
    /// </summary>
    public static class LeaderArchetypeEngine
    {
        public const double SubElementStrikeRatio = 0.35;
        public const double BaseEnhancedOrbDropRate = 0.16;
        public const double EnhancedOrbBonusPerOrb = 0.20;
        public const double PoisonBaseSelfDmgPct = 0.06;
        public const double PoisonExtraPerOrbPct = 0.02;

        public static string SubElementOf(PetDef pet)
        {
            if (pet == null || pet.Rarity < 4 || string.IsNullOrEmpty(pet.Element)) return null;
            // 五行相生副属性循环，确保每只 UR 拥有明确且互补的第二输出属性
            switch (pet.Element)
            {
                case "metal": return "water";
                case "water": return "wood";
                case "wood": return "fire";
                case "fire": return "earth";
                case "earth": return "metal";
                default: return null;
            }
        }

        public static LeaderArchetypeProfile ResolveProfile(PetDef pet)
        {
            if (pet == null) return null;
            var kind = InferArchetype(pet);
            // 按稀有度清晰拉升流派倍率上限（R -> SR -> SSR -> UR 真实质变）
            double rScale = pet.Rarity >= 4 ? 1.00 : (pet.Rarity == 3 ? 0.86 : (pet.Rarity == 2 ? 0.74 : 0.64));

            var p = new LeaderArchetypeProfile
            {
                Kind = kind,
                PetId = pet.Id,
                PetName = pet.Name,
                Element = pet.Element,
                Rarity = pet.Rarity,
            };

            switch (kind)
            {
                case LeaderArchetypeKind.RainbowChase:
                    p.Title = "五行追打";
                    p.ShortBadge = "多色";
                    p.BaseMult = Formulas.Round3(1.15);
                    p.TriggerMult = Formulas.Round3(1.0 + 1.15 * rScale); // UR: 2.15x (3色)
                    p.PeakMult = Formulas.Round3(1.0 + 2.10 * rScale);    // UR: 3.10x (4+色)
                    p.TrueDamageFollowUpBase = (int)Math.Round(450 * rScale);
                    p.TriggerBonusCombo = pet.Rarity >= 3 ? 1 : 0;
                    p.PeakBonusCombo = pet.Rarity >= 4 ? 2 : (pet.Rarity >= 3 ? 1 : 0);
                    p.RuleSummary = p.PeakBonusCombo > 0
                        ? $"首消3/4色 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · +{p.PeakBonusCombo}C追打"
                        : $"首消3/4色 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} + 真伤追打";
                    break;

                case LeaderArchetypeKind.ComboFury:
                    p.Title = "极连破霄";
                    p.ShortBadge = "极连";
                    p.BaseMult = Formulas.Round3(1.15);
                    p.TriggerMult = Formulas.Round3(1.0 + 1.00 * rScale); // UR: 2.00x (5+连)
                    p.PeakMult = Formulas.Round3(1.0 + 2.25 * rScale);    // UR: 3.25x (8+连)
                    p.TriggerBonusCombo = pet.Rarity >= 3 ? 1 : 0;
                    p.PeakBonusCombo = pet.Rarity >= 4 ? 2 : (pet.Rarity >= 3 ? 1 : 0);
                    p.RuleSummary = p.PeakBonusCombo > 0
                        ? $"5/8连击 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · 最高+{p.PeakBonusCombo}C"
                        : $"5/8连击 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0}";
                    break;

                case LeaderArchetypeKind.MonoFirework:
                    p.Title = "纯色花火";
                    p.ShortBadge = "花火";
                    p.BaseMult = Formulas.Round3(1.20);
                    p.TriggerMult = Formulas.Round3(1.0 + 1.25 * rScale); // UR: 2.25x (5+珠大消)
                    p.PeakMult = Formulas.Round3(1.0 + 2.15 * rScale);    // UR: 3.15x (横排/九宫)
                    p.EnhancedOrbDropBonus = 0.14;
                    p.TriggerBonusCombo = pet.Rarity >= 3 ? 1 : 0;
                    p.PeakBonusCombo = pet.Rarity >= 4 ? 2 : (pet.Rarity >= 3 ? 1 : 0);
                    p.RuleSummary = p.PeakBonusCombo > 0
                        ? $"5连/横排 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · +{p.PeakBonusCombo}C灵耀"
                        : $"5连/横排 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · 灵耀珠率升";
                    break;

                case LeaderArchetypeKind.ShapeMaster:
                    p.Title = "阵形宗师";
                    p.ShortBadge = "阵形";
                    p.BaseMult = Formulas.Round3(1.15);
                    p.TriggerMult = Formulas.Round3(1.0 + 1.35 * rScale); // UR: 2.35x (4连/L字)
                    p.PeakMult = Formulas.Round3(1.0 + 2.35 * rScale);    // UR: 3.35x (十字/九宫)
                    p.ExtraDamageReduction = 0.15;
                    p.EnhancedOrbDropBonus = 0.10;
                    p.TriggerBonusCombo = pet.Rarity >= 3 ? 1 : 0;
                    p.PeakBonusCombo = pet.Rarity >= 4 ? 2 : (pet.Rarity >= 3 ? 1 : 0);
                    p.RuleSummary = p.PeakBonusCombo > 0
                        ? $"4连/十字 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · +{p.PeakBonusCombo}C减伤"
                        : $"4连/十字 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · 减伤15%";
                    break;

                case LeaderArchetypeKind.HeartBastion:
                    p.Title = "心盾铁壁";
                    p.ShortBadge = "心盾";
                    p.BaseMult = Formulas.Round3(1.20);
                    p.TriggerMult = Formulas.Round3(1.0 + 1.05 * rScale); // UR: 2.05x (消心)
                    p.PeakMult = Formulas.Round3(1.0 + 1.95 * rScale);    // UR: 2.95x (心十字)
                    p.ExtraDamageReduction = 0.22;
                    p.TriggerBonusCombo = 0;
                    p.PeakBonusCombo = pet.Rarity >= 4 ? 2 : (pet.Rarity >= 3 ? 1 : 0);
                    p.RuleSummary = p.PeakBonusCombo > 0
                        ? $"消心/心十字 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · +{p.PeakBonusCombo}C减伤"
                        : $"消心/心十字 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0} · 减伤22%";
                    break;

                case LeaderArchetypeKind.GrandBoard7x6:
                    p.Title = "天元大盘";
                    p.ShortBadge = "7×6";
                    p.BaseMult = Formulas.Round3(1.0 + 0.55 * rScale);    // UR: 1.55x
                    p.TriggerMult = Formulas.Round3(1.0 + 0.95 * rScale); // UR: 1.95x (6+连)
                    p.PeakMult = Formulas.Round3(1.0 + 1.45 * rScale);    // UR: 2.45x (9+连)
                    p.Enables7x6Board = true;
                    p.EnhancedOrbDropBonus = 0.10;
                    p.RuleSummary = $"盘面扩至7×6！6/9连 ×{p.TriggerMult:0.0}/×{p.PeakMult:0.0}";
                    break;
            }

            return p;
        }

        private static LeaderArchetypeKind InferArchetype(PetDef pet)
        {
            string lsKind = pet.LeaderSkill?.Effect?.Kind ?? "";
            // 显式为旗舰 UR/SSR 灵宠锚定六大流派标志身份（保留初始五小强走经典 6×5 盘面，零干扰新手引导）
            if (pet.Id == "pet_010" || pet.Id == "pet_013" || pet.Id == "pet_018" || pet.Id == "pet_029")
            {
                return LeaderArchetypeKind.GrandBoard7x6;
            }
            if (pet.Id == "pet_022" || pet.Id == "pet_058" || pet.Id == "pet_025")
            {
                return LeaderArchetypeKind.RainbowChase;
            }
            if (pet.Id == "pet_008")
            {
                return LeaderArchetypeKind.MonoFirework;
            }
            if (pet.Id == "pet_002")
            {
                return LeaderArchetypeKind.ComboFury;
            }

            switch (lsKind)
            {
                case "elementSpread":
                    return LeaderArchetypeKind.RainbowChase;
                case "comboBonus":
                case "comboStep":
                    return LeaderArchetypeKind.ComboFury;
                case "bigMatch":
                    return pet.Rarity >= 3 ? LeaderArchetypeKind.ShapeMaster : LeaderArchetypeKind.MonoFirework;
                case "monoElement":
                case "elementDamage":
                    return LeaderArchetypeKind.MonoFirework;
                case "damageReduction":
                case "healBonus":
                case "regen":
                case "startShield":
                    return LeaderArchetypeKind.HeartBastion;
                case "hpHigh":
                case "hpLow":
                    return LeaderArchetypeKind.ShapeMaster;
                default:
                    if (pet.Role == "healer" || pet.Role == "tank") return LeaderArchetypeKind.HeartBastion;
                    if (pet.Role == "support") return LeaderArchetypeKind.RainbowChase;
                    return LeaderArchetypeKind.ComboFury;
            }
        }

        /// <summary>生成玩家一秒看懂的通俗中文总倍率拆解文案（无内部术语，单行上限 4 项杜绝拥挤折行）。</summary>
        public static string FormatPlainBreakdown(
            double comboTotalMult,
            DualLeaderTurnVerdict leaderVerdict,
            MatchShapeKind bestShape,
            double bestShapeMult,
            int totalEnhancedOrbs,
            int rowCount,
            int gateElementNeed = 0,
            int gateElementHave = 0)
        {
            var parts = new List<string>(5);
            if (comboTotalMult > 1.01)
            {
                parts.Add($"连击×{comboTotalMult:0.##}");
            }
            if (leaderVerdict != null)
            {
                bool hasMain = leaderVerdict.MainLeaderMult > 1.01;
                bool hasCo = leaderVerdict.CoLeaderMult > 1.01;
                if (hasMain && hasCo)
                {
                    parts.Add($"双队长×{leaderVerdict.CombinedLeaderMult:0.##}");
                }
                else if (hasMain)
                {
                    parts.Add($"主队长×{leaderVerdict.MainLeaderMult:0.##}");
                }
                else if (hasCo)
                {
                    parts.Add($"副队长×{leaderVerdict.CoLeaderMult:0.##}");
                }
            }
            if (bestShape != MatchShapeKind.Normal && bestShapeMult > 1.01)
            {
                string sName = bestShape switch
                {
                    MatchShapeKind.VdpBox3x3 => "九宫",
                    MatchShapeKind.Cross5 => "十字",
                    MatchShapeKind.LShape => "L字",
                    MatchShapeKind.Tpa4 => "4连",
                    MatchShapeKind.RowFull => "横排",
                    _ => "阵形",
                };
                parts.Add($"{sName}×{bestShapeMult:0.##}");
            }
            else if (rowCount > 0)
            {
                parts.Add($"横排×{1.0 + rowCount * Formulas.RowFullElementBonusPerRow:0.##}");
            }
            if (totalEnhancedOrbs > 0 && parts.Count < 4)
            {
                int bonusPct = totalEnhancedOrbs * (int)Math.Round(EnhancedOrbBonusPerOrb * 100.0);
                parts.Add($"灵耀+{bonusPct}%");
            }
            if (leaderVerdict != null && leaderVerdict.AutoFollowUpTrueDamage > 0 && parts.Count < 4)
            {
                parts.Add($"追打+{leaderVerdict.AutoFollowUpTrueDamage}");
            }
            if (gateElementNeed > 0 && parts.Count < 4)
            {
                string state = gateElementHave >= gateElementNeed ? "破盾" : $"{gateElementHave}/{gateElementNeed}";
                parts.Add($"五行{state}");
            }
            return parts.Count > 0 ? string.Join(" · ", parts) : "基础消除";
        }

        /// <summary>生成最多 4 枚彩色分项胶囊数据（用于 AAA 翼冠总倍率计下方的分色直读胶囊，替代单调文本行）。</summary>
        public static List<MultiplierChip> BuildMultiplierChips(
            double comboTotalMult,
            DualLeaderTurnVerdict leaderVerdict,
            LeaderArchetypeProfile mainProfile,
            LeaderArchetypeProfile coProfile,
            MatchShapeKind bestShape,
            double bestShapeMult,
            int totalEnhancedOrbs,
            int rowCount,
            int gateElementNeed = 0,
            int gateElementHave = 0,
            bool hasMassAttack = false)
        {
            var chips = new List<MultiplierChip>(4);
            if (leaderVerdict != null && leaderVerdict.MainLeaderMult > 1.01)
            {
                string badge = mainProfile != null ? mainProfile.ShortBadge : "主";
                chips.Add(new MultiplierChip("main", $"主·{badge}×{leaderVerdict.MainLeaderMult:0.#}"));
            }
            if (leaderVerdict != null && leaderVerdict.CoLeaderMult > 1.01)
            {
                string badge = coProfile != null ? coProfile.ShortBadge : "副";
                chips.Add(new MultiplierChip("co", $"副·{badge}×{leaderVerdict.CoLeaderMult:0.#}"));
            }
            if (bestShape != MatchShapeKind.Normal && bestShapeMult > 1.01 && chips.Count < 4)
            {
                string sName = bestShape switch
                {
                    MatchShapeKind.VdpBox3x3 => "九宫",
                    MatchShapeKind.Cross5 => "十字",
                    MatchShapeKind.LShape => "L字",
                    MatchShapeKind.Tpa4 => "4连",
                    MatchShapeKind.RowFull => "横排",
                    _ => "阵形",
                };
                chips.Add(new MultiplierChip("shape", $"{sName}×{bestShapeMult:0.##}"));
            }
            else if (rowCount > 0 && chips.Count < 4)
            {
                chips.Add(new MultiplierChip("shape", $"横排×{1.0 + rowCount * Formulas.RowFullElementBonusPerRow:0.##}"));
            }
            if (totalEnhancedOrbs > 0 && chips.Count < 4)
            {
                int bonusPct = totalEnhancedOrbs * (int)Math.Round(EnhancedOrbBonusPerOrb * 100.0);
                chips.Add(new MultiplierChip("star", $"灵耀+{bonusPct}%"));
            }
            if (hasMassAttack)
            {
                if (chips.Count < 4)
                {
                    chips.Add(new MultiplierChip("mass", "群体齐射"));
                }
                else
                {
                    int replaceIdx = chips.FindIndex(c => c.Kind == "combo");
                    if (replaceIdx >= 0) chips[replaceIdx] = new MultiplierChip("mass", "群体齐射");
                }
            }
            if (comboTotalMult > 1.01 && chips.Count < 4)
            {
                chips.Add(new MultiplierChip("combo", $"连击×{comboTotalMult:0.#}"));
            }
            if (leaderVerdict != null && leaderVerdict.AutoFollowUpTrueDamage > 0 && chips.Count < 4)
            {
                chips.Add(new MultiplierChip("fua", $"追打+{leaderVerdict.AutoFollowUpTrueDamage}"));
            }
            if (gateElementNeed > 0 && chips.Count < 4)
            {
                string state = gateElementHave >= gateElementNeed ? "破盾" : $"{gateElementHave}/{gateElementNeed}";
                chips.Add(new MultiplierChip("gate", $"五行{state}"));
            }
            return chips;
        }

        /// <summary>估算当前主队长 × 副队长的理论最高协同倍率（用于编队页双队长协同总览）。</summary>
        public static double EstimateDualLeaderPeakMultiplier(LeaderArchetypeProfile main, LeaderArchetypeProfile co)
        {
            double m = main != null ? main.PeakMult : 1.0;
            double cRaw = co != null ? co.PeakMult : 1.0;
            double cEff = co != null ? Formulas.Round3(1.0 + (cRaw - 1.0) * 0.85) : 1.0;
            return Formulas.Round3(m * cEff);
        }

        /// <summary>PAD 风格大数字紧凑格式化（千位逗号，十万以上自动转「万」确保永不溢框）。</summary>
        public static string FormatPadAttackPower(int atk)
        {
            if (atk <= 0) return "";
            if (atk >= 100000000) return $"{atk / 100000000.0:0.##}亿";
            if (atk >= 100000) return $"{atk / 10000.0:0.#}万";
            return atk.ToString("N0");
        }

        public static DualLeaderTurnVerdict EvaluateTurn(
            LeaderArchetypeProfile main,
            LeaderArchetypeProfile co,
            IReadOnlyList<MatchGroup> groups,
            int totalCombo,
            int firstElementCount,
            bool heartMatched,
            bool heartCross,
            bool anySpecialShape,
            bool hasCrossOrVdp,
            bool hasBigMatch5Plus,
            bool hasRowOrVdp)
        {
            var verdict = new DualLeaderTurnVerdict();

            if (main != null)
            {
                EvaluateSingle(main, totalCombo, firstElementCount, heartMatched, heartCross,
                    anySpecialShape, hasCrossOrVdp, hasBigMatch5Plus, hasRowOrVdp,
                    out double mMult, out bool mTrig, out double mDr, out int mFua, out int mAddC);
                verdict.MainLeaderMult = mMult;
                verdict.MainTriggered = mTrig;
                verdict.ExtraDamageReduction += mDr;
                verdict.AutoFollowUpTrueDamage += mFua;
                verdict.BonusCombo += mAddC;
                verdict.MainTag = main.Title;
            }

            if (co != null)
            {
                EvaluateSingle(co, totalCombo, firstElementCount, heartMatched, heartCross,
                    anySpecialShape, hasCrossOrVdp, hasBigMatch5Plus, hasRowOrVdp,
                    out double cMult, out bool cTrig, out double cDr, out int cFua, out int cAddC);
                // 副队长按 85% 协同系数乘算，既保持 PAD 级双队长乘算核爆（最高 ~10× 队长倍率），又防止数值崩坏
                double effCoMult = Formulas.Round3(1.0 + (cMult - 1.0) * 0.85);
                verdict.CoLeaderMult = effCoMult;
                verdict.CoTriggered = cTrig;
                verdict.ExtraDamageReduction += cDr * 0.65;
                verdict.AutoFollowUpTrueDamage += cFua;
                verdict.BonusCombo += cAddC;
                verdict.CoTag = co.Title;
            }

            verdict.BonusCombo = Math.Min(4, verdict.BonusCombo);
            verdict.CombinedLeaderMult = Formulas.Round3(verdict.MainLeaderMult * verdict.CoLeaderMult);
            verdict.ExtraDamageReduction = Math.Min(0.45, Formulas.Round3(verdict.ExtraDamageReduction));
            return verdict;
        }

        private static void EvaluateSingle(
            LeaderArchetypeProfile p,
            int totalCombo,
            int firstElementCount,
            bool heartMatched,
            bool heartCross,
            bool anySpecialShape,
            bool hasCrossOrVdp,
            bool hasBigMatch5Plus,
            bool hasRowOrVdp,
            out double mult,
            out bool triggered,
            out double extraDr,
            out int followUpTrueDmg,
            out int bonusCombo)
        {
            mult = p.BaseMult;
            triggered = false;
            extraDr = 0.0;
            followUpTrueDmg = 0;
            bonusCombo = 0;

            switch (p.Kind)
            {
                case LeaderArchetypeKind.RainbowChase:
                    if (firstElementCount >= 4)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                        followUpTrueDmg = p.TrueDamageFollowUpBase * 2;
                        bonusCombo = p.PeakBonusCombo;
                    }
                    else if (firstElementCount >= 3)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                        followUpTrueDmg = p.TrueDamageFollowUpBase;
                        bonusCombo = p.TriggerBonusCombo;
                    }
                    break;

                case LeaderArchetypeKind.ComboFury:
                    if (totalCombo >= 8)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                        bonusCombo = p.PeakBonusCombo;
                    }
                    else if (totalCombo >= 5)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                        bonusCombo = p.TriggerBonusCombo;
                    }
                    break;

                case LeaderArchetypeKind.MonoFirework:
                    if (hasRowOrVdp)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                        bonusCombo = p.PeakBonusCombo;
                    }
                    else if (hasBigMatch5Plus)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                        bonusCombo = p.TriggerBonusCombo;
                    }
                    break;

                case LeaderArchetypeKind.ShapeMaster:
                    if (hasCrossOrVdp)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                        extraDr = p.ExtraDamageReduction;
                        bonusCombo = p.PeakBonusCombo;
                    }
                    else if (anySpecialShape)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                        extraDr = p.ExtraDamageReduction * 0.6;
                        bonusCombo = p.TriggerBonusCombo;
                    }
                    break;

                case LeaderArchetypeKind.HeartBastion:
                    if (heartCross)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                        extraDr = p.ExtraDamageReduction;
                        bonusCombo = p.PeakBonusCombo;
                    }
                    else if (heartMatched)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                        extraDr = p.ExtraDamageReduction * 0.7;
                        bonusCombo = p.TriggerBonusCombo;
                    }
                    break;

                case LeaderArchetypeKind.GrandBoard7x6:
                    if (totalCombo >= 9)
                    {
                        mult = p.PeakMult;
                        triggered = true;
                    }
                    else if (totalCombo >= 6)
                    {
                        mult = p.TriggerMult;
                        triggered = true;
                    }
                    break;
            }
        }
    }
}
