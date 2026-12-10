using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public readonly struct PetCounterVerdict
    {
        /// <summary>1 = 克制本关敌方；-1 = 被本关敌方抵抗；0 = 常规。</summary>
        public readonly int Relation;
        public readonly double DamageMult;
        public readonly int DeltaPct;
        public readonly string ShortTag;
        public readonly string DetailLabel;

        public PetCounterVerdict(int relation, double damageMult, int deltaPct, string shortTag, string detailLabel)
        {
            Relation = relation;
            DamageMult = damageMult;
            DeltaPct = deltaPct;
            ShortTag = shortTag;
            DetailLabel = detailLabel;
        }

        public bool IsCounter => Relation > 0;
        public bool IsResisted => Relation < 0;
    }

    public sealed class TeamPreviewSnapshot
    {
        public int Hp;
        public int Atk;
        public int Rcv;
        public int DeltaHp;
        public int DeltaAtk;
        public int DeltaRcv;
        public HashSet<string> CoveredElements = new HashSet<string>();
        public bool LeaderChanged;
        public string PreviewLeaderPetId;
        public bool Changed;
    }

    public sealed class TeamPresetRecommendation
    {
        public string StyleKey;       // "counter" | "rainbow" | "board7x6" | "burst"
        public string Title;
        public string Badge;
        public string Summary;
        public List<string> PetIds = new List<string>();
        public bool Available = true;
        public string UnavailableHint = "";
        public double DualLeaderPeak = 1.0;
        public int TotalPower;
        public bool Enables7x6;
    }

    /// <summary>
    /// 编队决策纯逻辑计算层（零 UI 副作用，100% 确定性单测覆盖）：
    /// - 评估灵宠相对当前敌方波次的五行克制与增减伤百分比
    /// - 拖拽悬停 / 替换前实时预演全队血量/攻击/回复差值（+Δ/-Δ）、五行覆盖变化与队长技切换
    /// </summary>
    public static partial class TeamDecisionHelper
    {
        public static PetCounterVerdict EvaluateCounter(string petElement, string enemyElement, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            if (string.IsNullOrEmpty(petElement) || string.IsNullOrEmpty(enemyElement) || db == null)
            {
                return new PetCounterVerdict(0, 1.0, 0, "", "本关常规属性 · 均衡发挥");
            }

            int rel = Formulas.CounterRelation(petElement, enemyElement, db);
            double mult = Formulas.ElementMultiplier(petElement, enemyElement, db);
            int pct = Formulas.JsRoundInt((mult - 1.0) * 100.0);

            if (rel > 0)
            {
                int absPct = Math.Abs(pct);
                return new PetCounterVerdict(1, mult, absPct, "克制", $"克制本关敌方 · 伤害+{absPct}%");
            }
            if (rel < 0)
            {
                int absPct = Math.Abs(pct);
                return new PetCounterVerdict(-1, mult, -absPct, "抵抗", $"被本关抵抗 · 伤害-{absPct}%");
            }
            return new PetCounterVerdict(0, mult, 0, "", "本关常规属性 · 均衡发挥");
        }

        public static List<TeamMemberSpec> BuildSpecs(
            IReadOnlyList<string> teamIds,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db = null,
            HashSet<string> coveredOut = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var specs = new List<TeamMemberSpec>();
            if (teamIds == null || db == null) return specs;

            for (int i = 0; i < teamIds.Count; i++)
            {
                string pid = teamIds[i];
                if (string.IsNullOrEmpty(pid)) continue;
                var def = db.GetPet(pid);
                if (def == null) continue;
                specs.Add(new TeamMemberSpec
                {
                    Def = def,
                    Level = levelOf != null ? Math.Max(1, levelOf(pid)) : 1,
                    Star = starOf != null ? Math.Max(1, starOf(pid)) : 1,
                });
                coveredOut?.Add(def.Element);
            }
            return specs;
        }

        /// <summary>
        /// 零副作用预演将 petId 放入 targetSlot（与 PlayerData.PlacePetAtTeamSlot 语义 1:1 一致）后的全队属性与差值。
        /// </summary>
        public static TeamPreviewSnapshot SimulatePlaceAtSlot(
            IReadOnlyList<string> currentTeam,
            string petId,
            int targetSlot,
            int maxTeamSize,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var baseTeam = new List<string>();
            if (currentTeam != null)
            {
                for (int i = 0; i < currentTeam.Count; i++) baseTeam.Add(currentTeam[i]);
            }

            var nextTeam = new List<string>(baseTeam);
            bool changed = false;
            bool leaderChanged = false;
            int maxSz = Math.Max(1, maxTeamSize);
            int slot = Math.Max(0, Math.Min(maxSz - 1, targetSlot));

            if (!string.IsNullOrEmpty(petId) && db?.GetPet(petId) != null)
            {
                int existingIdx = nextTeam.IndexOf(petId);
                if (existingIdx >= 0)
                {
                    int clamped = Math.Min(slot, nextTeam.Count - 1);
                    if (clamped != existingIdx)
                    {
                        string other = nextTeam[clamped];
                        nextTeam[clamped] = petId;
                        nextTeam[existingIdx] = other;
                        changed = true;
                        leaderChanged = existingIdx == 0 || clamped == 0;
                    }
                }
                else if (slot < nextTeam.Count)
                {
                    nextTeam[slot] = petId;
                    changed = true;
                    leaderChanged = slot == 0;
                }
                else if (nextTeam.Count < maxSz)
                {
                    nextTeam.Add(petId);
                    changed = true;
                    leaderChanged = nextTeam.Count == 1;
                }
            }

            return BuildDeltaSnapshot(baseTeam, nextTeam, changed, leaderChanged, levelOf, starOf, db);
        }

        /// <summary>零副作用预演将 petId 从编队卸下后的全队属性与差值。</summary>
        public static TeamPreviewSnapshot SimulateRemove(
            IReadOnlyList<string> currentTeam,
            string petId,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var baseTeam = new List<string>();
            if (currentTeam != null)
            {
                for (int i = 0; i < currentTeam.Count; i++) baseTeam.Add(currentTeam[i]);
            }

            var nextTeam = new List<string>(baseTeam);
            bool changed = false;
            bool leaderChanged = false;
            int idx = nextTeam.IndexOf(petId);
            if (idx >= 0 && nextTeam.Count > 1)
            {
                nextTeam.RemoveAt(idx);
                changed = true;
                leaderChanged = idx == 0;
            }

            return BuildDeltaSnapshot(baseTeam, nextTeam, changed, leaderChanged, levelOf, starOf, db);
        }

        public static string FormatSignedDelta(int delta)
        {
            if (delta > 0) return $"+{delta}";
            if (delta < 0) return delta.ToString();
            return "";
        }

        private sealed class ScoredCandidate
        {
            public PetDef Def;
            public int Level;
            public int Star;
            public int Power;
            public int Atk;
            public int CounterRel;
            public LeaderArchetypeProfile Arch;
        }

        /// <summary>
        /// 一键流派智能配队引擎（零副作用，100% 确定性单测）：
        /// 基于玩家已拥有灵宠与当前敌方属性，一次生成 4 套高协同双队长方案：
        /// 1. 本关克制（counter）  2. 五行追打（rainbow）  3. 天元7×6（board7x6）  4. 极连爆发（burst）
        /// 槽位 0 自动落主队长、末槽自动落副队长，直接最大化双队长流派乘算峰值！
        /// </summary>
        public static List<TeamPresetRecommendation> BuildAllPresets(
            IReadOnlyList<string> ownedPetIds,
            string enemyElement,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var results = new List<TeamPresetRecommendation>(4);
            if (db == null) return results;

            int maxSize = Math.Max(1, db.Root?.Defaults?.TeamSize ?? 5);
            var pool = new List<ScoredCandidate>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (ownedPetIds != null)
            {
                for (int i = 0; i < ownedPetIds.Count; i++)
                {
                    string pid = ownedPetIds[i];
                    if (string.IsNullOrEmpty(pid) || !seen.Add(pid)) continue;
                    var def = db.GetPet(pid);
                    if (def == null) continue;
                    int lv = levelOf != null ? Math.Max(1, levelOf(pid)) : 1;
                    int st = starOf != null ? Math.Max(1, starOf(pid)) : 1;
                    int hp = Formulas.PetHp(def, lv, st, db);
                    int atk = Formulas.PetAtk(def, lv, st, db);
                    int rcv = Formulas.PetRcv(def, lv, st, db);
                    int power = Formulas.PetPowerRating(atk, hp, rcv);
                    int rel = string.IsNullOrEmpty(enemyElement) ? 0 : Formulas.CounterRelation(def.Element, enemyElement, db);
                    pool.Add(new ScoredCandidate
                    {
                        Def = def,
                        Level = lv,
                        Star = st,
                        Power = power,
                        Atk = atk,
                        CounterRel = rel,
                        Arch = LeaderArchetypeEngine.ResolveProfile(def),
                    });
                }
            }

            results.Add(BuildCounterPreset(pool, enemyElement, maxSize, db));
            results.Add(BuildRainbowPreset(pool, maxSize, db));
            results.Add(Build7x6Preset(pool, maxSize, db));
            results.Add(BuildBurstPreset(pool, maxSize, db));
            return results;
        }

        private static TeamPresetRecommendation BuildCounterPreset(List<ScoredCandidate> pool, string enemyElement, int maxSize, BalanceDatabase db)
        {
            string ctrEl = !string.IsNullOrEmpty(enemyElement) ? db.CounterElementOf(enemyElement) : null;
            string ctrName = !string.IsNullOrEmpty(ctrEl) ? BalanceDatabase.ElementName(ctrEl) : "最优";
            var ranked = new List<ScoredCandidate>(pool);
            ranked.Sort((a, b) =>
            {
                double sa = a.Power * (a.CounterRel > 0 ? 1.55 : (a.CounterRel < 0 ? 0.65 : 1.0));
                double sb = b.Power * (b.CounterRel > 0 ? 1.55 : (b.CounterRel < 0 ? 0.65 : 1.0));
                int cmp = sb.CompareTo(sa);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Def.Id, b.Def.Id);
            });
            var squad = ArrangeMainAndCoLeader(TakeTop(ranked, maxSize), prefer7x6: false);
            return FinalizePreset("counter", "本关克制", "克制",
                !string.IsNullOrEmpty(ctrEl) ? $"优先上阵【{ctrName}】克制主力，兼顾高战力双队长乘算" : "按综合战力与双队长峰值智能组阵",
                squad, available: squad.Count > 0, unavailableHint: "暂无可用灵宠");
        }

        private static TeamPresetRecommendation BuildRainbowPreset(List<ScoredCandidate> pool, int maxSize, BalanceDatabase db)
        {
            var picked = new List<ScoredCandidate>(maxSize);
            var usedIds = new HashSet<string>(StringComparer.Ordinal);
            var usedEls = new HashSet<string>(StringComparer.Ordinal);

            // 1. 优先锁定最强五行追打流主队长
            ScoredCandidate bestRainbow = null;
            for (int i = 0; i < pool.Count; i++)
            {
                var c = pool[i];
                if (c.Arch?.Kind != LeaderArchetypeKind.RainbowChase) continue;
                if (bestRainbow == null || c.Power > bestRainbow.Power) bestRainbow = c;
            }
            if (bestRainbow != null)
            {
                picked.Add(bestRainbow);
                usedIds.Add(bestRainbow.Def.Id);
                usedEls.Add(bestRainbow.Def.Element);
            }

            // 2. 按战力降序优先补齐不同属性，确保首消轻松凑齐 4~5 色触发追打真伤
            var byPower = new List<ScoredCandidate>(pool);
            byPower.Sort((a, b) => b.Power != a.Power ? b.Power.CompareTo(a.Power) : string.CompareOrdinal(a.Def.Id, b.Def.Id));
            for (int i = 0; i < byPower.Count && picked.Count < maxSize; i++)
            {
                var c = byPower[i];
                if (usedIds.Contains(c.Def.Id) || usedEls.Contains(c.Def.Element)) continue;
                picked.Add(c);
                usedIds.Add(c.Def.Id);
                usedEls.Add(c.Def.Element);
            }
            for (int i = 0; i < byPower.Count && picked.Count < maxSize; i++)
            {
                var c = byPower[i];
                if (usedIds.Contains(c.Def.Id)) continue;
                picked.Add(c);
                usedIds.Add(c.Def.Id);
            }

            var squad = ArrangeMainAndCoLeader(picked, prefer7x6: false, preferKind: LeaderArchetypeKind.RainbowChase);
            return FinalizePreset("rainbow", "五行追打", "多色",
                $"覆盖 {usedEls.Count} 系属性，首消 3/4 色稳触发真伤追打破不灭根性",
                squad, available: squad.Count > 0, unavailableHint: "暂无可用灵宠");
        }

        private static TeamPresetRecommendation Build7x6Preset(List<ScoredCandidate> pool, int maxSize, BalanceDatabase db)
        {
            ScoredCandidate best7x6 = null;
            for (int i = 0; i < pool.Count; i++)
            {
                var c = pool[i];
                if (c.Arch == null || !c.Arch.Enables7x6Board) continue;
                if (best7x6 == null || c.Power > best7x6.Power) best7x6 = c;
            }
            if (best7x6 == null)
            {
                return new TeamPresetRecommendation
                {
                    StyleKey = "board7x6",
                    Title = "天元 7×6",
                    Badge = "7×6",
                    Summary = "盘面扩至 7×6=42 格，高连击与全屏爆发天花板",
                    Available = false,
                    UnavailableHint = "拥有厚土娘娘/雷纹玉蝉/混沌骨狐/星轮机关兽后解锁",
                };
            }

            var picked = new List<ScoredCandidate>(maxSize) { best7x6 };
            var byPower = new List<ScoredCandidate>(pool);
            byPower.Sort((a, b) => b.Power != a.Power ? b.Power.CompareTo(a.Power) : string.CompareOrdinal(a.Def.Id, b.Def.Id));
            for (int i = 0; i < byPower.Count && picked.Count < maxSize; i++)
            {
                if (byPower[i].Def.Id == best7x6.Def.Id) continue;
                picked.Add(byPower[i]);
            }

            var squad = ArrangeMainAndCoLeader(picked, prefer7x6: true);
            return FinalizePreset("board7x6", "天元 7×6", "7×6",
                $"由【{best7x6.Def.Name}】开启 7×6=42 格大盘，轻松冲 8~10+ 连击",
                squad, available: true, unavailableHint: "");
        }

        private static TeamPresetRecommendation BuildBurstPreset(List<ScoredCandidate> pool, int maxSize, BalanceDatabase db)
        {
            var ranked = new List<ScoredCandidate>(pool);
            ranked.Sort((a, b) =>
            {
                double ma = a.Atk * (a.Arch != null ? a.Arch.PeakMult : 1.0) * (a.Def.Rarity >= 4 ? 1.25 : 1.0);
                double mb = b.Atk * (b.Arch != null ? b.Arch.PeakMult : 1.0) * (b.Def.Rarity >= 4 ? 1.25 : 1.0);
                int cmp = mb.CompareTo(ma);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Def.Id, b.Def.Id);
            });
            var squad = ArrangeMainAndCoLeader(TakeTop(ranked, maxSize), prefer7x6: false);
            return FinalizePreset("burst", "极连爆发", "爆发",
                "高攻主力配高倍双队长，UR 副属性 + 5连速充极限爆发",
                squad, available: squad.Count > 0, unavailableHint: "暂无可用灵宠");
        }

        private static List<ScoredCandidate> TakeTop(List<ScoredCandidate> sorted, int maxSize)
        {
            int n = Math.Min(maxSize, sorted.Count);
            var list = new List<ScoredCandidate>(n);
            for (int i = 0; i < n; i++) list.Add(sorted[i]);
            return list;
        }

        /// <summary>将最适合做主队长与副队长的 2 只宠分别落位到槽位 0 与末槽，确保双队长乘算最大化。</summary>
        private static List<ScoredCandidate> ArrangeMainAndCoLeader(
            List<ScoredCandidate> picked,
            bool prefer7x6,
            LeaderArchetypeKind? preferKind = null)
        {
            if (picked == null || picked.Count <= 1) return picked ?? new List<ScoredCandidate>();

            double LeaderScore(ScoredCandidate c, bool forCo)
            {
                double peak = c.Arch != null ? c.Arch.PeakMult : 1.0;
                double bonus = 1.0;
                if (preferKind.HasValue && c.Arch != null && c.Arch.Kind == preferKind.Value) bonus += 1.4;
                if (prefer7x6 && c.Arch != null && c.Arch.Enables7x6Board) bonus += forCo ? 2.5 : 1.8;
                return peak * bonus + c.Def.Rarity * 0.12 + c.Power * 1e-6;
            }

            // 选主队长（槽位 0）
            int mainIdx = 0;
            double bestMain = double.NegativeInfinity;
            for (int i = 0; i < picked.Count; i++)
            {
                double s = LeaderScore(picked[i], forCo: false);
                if (s > bestMain) { bestMain = s; mainIdx = i; }
            }
            var main = picked[mainIdx];

            // 选副队长（末槽）
            int coIdx = -1;
            double bestCo = double.NegativeInfinity;
            for (int i = 0; i < picked.Count; i++)
            {
                if (i == mainIdx) continue;
                bool need7x6Here = prefer7x6 && !(main.Arch?.Enables7x6Board ?? false);
                double s = LeaderScore(picked[i], forCo: need7x6Here);
                if (need7x6Here && (picked[i].Arch?.Enables7x6Board ?? false)) s += 50.0;
                if (s > bestCo) { bestCo = s; coIdx = i; }
            }

            var arranged = new List<ScoredCandidate>(picked.Count) { main };
            for (int i = 0; i < picked.Count; i++)
            {
                if (i == mainIdx || i == coIdx) continue;
                arranged.Add(picked[i]);
            }
            if (coIdx >= 0) arranged.Add(picked[coIdx]);
            return arranged;
        }

        private static TeamPresetRecommendation FinalizePreset(
            string key,
            string title,
            string badge,
            string summary,
            List<ScoredCandidate> squad,
            bool available,
            string unavailableHint)
        {
            var rec = new TeamPresetRecommendation
            {
                StyleKey = key,
                Title = title,
                Badge = badge,
                Summary = summary,
                Available = available,
                UnavailableHint = unavailableHint,
            };
            int powerSum = 0;
            for (int i = 0; i < squad.Count; i++)
            {
                rec.PetIds.Add(squad[i].Def.Id);
                powerSum += squad[i].Power;
            }
            rec.TotalPower = powerSum;
            var mainProf = squad.Count > 0 ? squad[0].Arch : null;
            var coProf = squad.Count >= 2 ? squad[squad.Count - 1].Arch : null;
            rec.DualLeaderPeak = LeaderArchetypeEngine.EstimateDualLeaderPeakMultiplier(mainProf, coProf);
            rec.Enables7x6 = (mainProf?.Enables7x6Board ?? false) || (coProf?.Enables7x6Board ?? false);
            return rec;
        }
    }

    public sealed class LineupCopyPlan
    {
        public List<string> PetIds = new List<string>();
        public int ExactMatchCount;
        public int SubstitutedCount;
        public int FallbackCount;
        public string Summary;
    }

    public static partial class TeamDecisionHelper
    {
        /// <summary>
        /// 排行榜 / 魔神降临极速榜「一键抄作业」智能映射引擎：
        /// 逐槽位复刻目标阵容（保留主队长槽 0 与副队长末槽结构）：
        /// 1. 已拥有原宠 -> 直接原位落阵；
        /// 2. 未拥有原宠 -> 自动挑选玩家池内战力最高的同系未上阵灵宠替代；
        /// 3. 同系池不足 -> 按战力补齐剩余空位，确保一键套用始终成阵可用。
        /// </summary>
        public static LineupCopyPlan BuildSmartCopyLineup(
            IReadOnlyList<string> targetTeamIds,
            IReadOnlyList<string> ownedPetIds,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db)
        {
            var plan = new LineupCopyPlan();
            if (db == null || ownedPetIds == null || ownedPetIds.Count == 0)
            {
                plan.Summary = "暂无可上阵灵宠";
                return plan;
            }

            var ownedSet = new HashSet<string>(StringComparer.Ordinal);
            var ownedScored = new List<(PetDef def, int power)>(ownedPetIds.Count);
            for (int i = 0; i < ownedPetIds.Count; i++)
            {
                string id = ownedPetIds[i];
                if (string.IsNullOrEmpty(id) || !ownedSet.Add(id)) continue;
                var def = db.GetPet(id);
                if (def == null) continue;
                int lv = Math.Max(1, levelOf != null ? levelOf(id) : 1);
                int st = Math.Max(1, starOf != null ? starOf(id) : 1);
                int hp = Formulas.PetHp(def, lv, st, db);
                int atk = Formulas.PetAtk(def, lv, st, db);
                int rcv = Formulas.PetRcv(def, lv, st, db);
                ownedScored.Add((def, Formulas.PetPowerRating(atk, hp, rcv)));
            }
            ownedScored.Sort((a, b) =>
            {
                int c = b.power.CompareTo(a.power);
                return c != 0 ? c : string.Compare(a.def.Id, b.def.Id, StringComparison.Ordinal);
            });

            int maxSlots = Math.Min(5, ownedScored.Count);
            var used = new HashSet<string>(StringComparer.Ordinal);
            var chosen = new List<string>(maxSlots);

            if (targetTeamIds != null)
            {
                int lim = Math.Min(5, targetTeamIds.Count);
                // Pass 1: 优先锁定原宠精确匹配（防止被前槽同系替代抢走后槽本命原宠）
                var slotMap = new string[lim];
                for (int i = 0; i < lim; i++)
                {
                    string tid = targetTeamIds[i];
                    if (!string.IsNullOrEmpty(tid) && ownedSet.Contains(tid) && used.Add(tid))
                    {
                        slotMap[i] = tid;
                        plan.ExactMatchCount++;
                    }
                }
                // Pass 2: 未命中槽位按同系最高战力智能替代
                for (int i = 0; i < lim; i++)
                {
                    if (!string.IsNullOrEmpty(slotMap[i])) continue;
                    var tDef = db.GetPet(targetTeamIds[i]);
                    string wantEl = tDef?.Element;
                    if (!string.IsNullOrEmpty(wantEl))
                    {
                        for (int k = 0; k < ownedScored.Count; k++)
                        {
                            if (ownedScored[k].def.Element == wantEl && used.Add(ownedScored[k].def.Id))
                            {
                                slotMap[i] = ownedScored[k].def.Id;
                                plan.SubstitutedCount++;
                                break;
                            }
                        }
                    }
                }
                for (int i = 0; i < lim; i++)
                {
                    if (!string.IsNullOrEmpty(slotMap[i]) && chosen.Count < maxSlots)
                        chosen.Add(slotMap[i]);
                }
            }

            // Pass 3: 若仍有空位，按战力最高补齐
            for (int k = 0; k < ownedScored.Count && chosen.Count < maxSlots; k++)
            {
                if (used.Add(ownedScored[k].def.Id))
                {
                    chosen.Add(ownedScored[k].def.Id);
                    plan.FallbackCount++;
                }
            }

            plan.PetIds = chosen;
            if (plan.SubstitutedCount > 0 || plan.FallbackCount > 0)
            {
                int alt = plan.SubstitutedCount + plan.FallbackCount;
                plan.Summary = plan.ExactMatchCount > 0
                    ? $"原宠 {plan.ExactMatchCount} 只 · 智能替代 {alt} 只"
                    : $"智能同系替代成阵（{chosen.Count} 只）";
            }
            else
            {
                plan.Summary = $"完整原样复刻（{plan.ExactMatchCount} 只）";
            }
            return plan;
        }
    }

    public static partial class TeamDecisionHelper
    {
        private static TeamPreviewSnapshot BuildDeltaSnapshot(
            List<string> baseTeam,
            List<string> nextTeam,
            bool changed,
            bool leaderChanged,
            Func<string, int> levelOf,
            Func<string, int> starOf,
            BalanceDatabase db)
        {
            var baseSpecs = BuildSpecs(baseTeam, levelOf, starOf, db);
            int baseHp = baseSpecs.Count > 0 ? Formulas.TeamMaxHp(baseSpecs, db) : 0;
            int baseAtk = baseSpecs.Count > 0 ? Formulas.TeamAtk(baseSpecs, db) : 0;
            int baseRcv = baseSpecs.Count > 0 ? Formulas.TeamRcv(baseSpecs, db) : 0;

            var covered = new HashSet<string>();
            var nextSpecs = BuildSpecs(nextTeam, levelOf, starOf, db, covered);
            int nextHp = nextSpecs.Count > 0 ? Formulas.TeamMaxHp(nextSpecs, db) : 0;
            int nextAtk = nextSpecs.Count > 0 ? Formulas.TeamAtk(nextSpecs, db) : 0;
            int nextRcv = nextSpecs.Count > 0 ? Formulas.TeamRcv(nextSpecs, db) : 0;

            return new TeamPreviewSnapshot
            {
                Hp = nextHp,
                Atk = nextAtk,
                Rcv = nextRcv,
                DeltaHp = nextHp - baseHp,
                DeltaAtk = nextAtk - baseAtk,
                DeltaRcv = nextRcv - baseRcv,
                CoveredElements = covered,
                LeaderChanged = leaderChanged,
                PreviewLeaderPetId = nextTeam.Count > 0 ? nextTeam[0] : null,
                Changed = changed,
            };
        }
    }
}
