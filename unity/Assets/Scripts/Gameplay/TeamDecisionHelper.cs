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

    /// <summary>
    /// 编队决策纯逻辑计算层（零 UI 副作用，100% 确定性单测覆盖）：
    /// - 评估灵宠相对当前敌方波次的五行克制与增减伤百分比
    /// - 拖拽悬停 / 替换前实时预演全队血量/攻击/回复差值（+Δ/-Δ）、五行覆盖变化与队长技切换
    /// </summary>
    public static class TeamDecisionHelper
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
