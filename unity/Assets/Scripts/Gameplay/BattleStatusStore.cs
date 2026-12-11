using System;
using System.Collections.Generic;

namespace PetTower.Gameplay
{
    public sealed class StatusInstance
    {
        public string Id;
        public string Kind;
        public string Owner; // "team" | "enemy"
        public double Value;
        public int? TurnsLeft;
        public string SourceSkillId;
        public string Stack; // "replace" | "max" | "add" | "ignoreIfPresent"
        public string Element;

        public StatusInstance Clone() => (StatusInstance)MemberwiseClone();
    }

    public sealed class DotTick
    {
        public string Owner;
        public int Amount;
    }

    /// <summary>
    /// 战斗状态系统（1:1 对齐 src/game/battle/BattleStatus.ts）。
    /// </summary>
    public sealed class BattleStatusStore
    {
        private static readonly HashSet<string> TeamDebuffKinds = new HashSet<string>
        {
            "dot", "timeSqueeze", "healBlock", "skillSeal", "atkDebuff",
        };

        private readonly List<StatusInstance> _statuses = new List<StatusInstance>();
        public IReadOnlyList<StatusInstance> All => _statuses;

        public void Add(StatusInstance next)
        {
            int idx = _statuses.FindIndex(s => s.Owner == next.Owner && s.Kind == next.Kind);
            if (idx < 0)
            {
                _statuses.Add(next.Clone());
                return;
            }
            var cur = _statuses[idx];
            switch (next.Stack)
            {
                case "ignoreIfPresent":
                    return;
                case "add":
                    cur.Value += next.Value;
                    cur.TurnsLeft = next.TurnsLeft ?? cur.TurnsLeft;
                    cur.SourceSkillId = next.SourceSkillId;
                    return;
                case "max":
                    cur.Value = Math.Max(cur.Value, next.Value);
                    cur.TurnsLeft = next.TurnsLeft ?? cur.TurnsLeft;
                    cur.SourceSkillId = next.SourceSkillId;
                    return;
                default:
                    _statuses[idx] = next.Clone();
                    return;
            }
        }

        public StatusInstance Get(string owner, string kind)
        {
            for (int i = 0; i < _statuses.Count; i++)
            {
                if (_statuses[i].Owner == owner && _statuses[i].Kind == kind) return _statuses[i];
            }
            return null;
        }

        public void Remove(string owner, string kind)
        {
            _statuses.RemoveAll(s => s.Owner == owner && s.Kind == kind);
        }

        public void ClearOwner(string owner)
        {
            _statuses.RemoveAll(s => s.Owner == owner);
        }

        public int ConsumeShield(int raw)
        {
            var shield = Get("team", "shield");
            if (shield == null) return 0;
            int absorbed = (int)Math.Min(shield.Value, raw);
            shield.Value -= absorbed;
            if (shield.Value <= 0) Remove("team", "shield");
            return absorbed;
        }

        public bool IsStunned(string owner) => Get(owner, "stun") != null;
        public double DefenseBreakPct(string owner) => Get(owner, "enemyDefenseBreak")?.Value ?? 0.0;

        public double DragTimeDelta()
        {
            double extra = Get("team", "extraDragTime")?.Value ?? 0.0;
            double squeeze = Get("team", "timeSqueeze")?.Value ?? 0.0;
            return extra - squeeze;
        }

        public bool HasGuaranteedCrit() => Get("team", "guaranteedCrit") != null;

        public double ElementBuffMult(string element)
        {
            var s = Get("team", "elementDamageBuff");
            return s != null && s.Element == element ? s.Value : 1.0;
        }

        public double HeartHealMult() => Get("team", "healBlock")?.Value ?? 1.0;
        public double CrossGuardReduction() => Get("team", "crossGuard")?.Value ?? 0.0;
        public double LeaderGuardReduction() => Get("team", "leaderGuard")?.Value ?? 0.0;

        public int? SealedPetIndex()
        {
            var s = Get("team", "skillSeal");
            return s != null ? (int?)((int)s.Value) : null;
        }

        public double TeamAtkDebuffMult() => Get("team", "atkDebuff")?.Value ?? 1.0;
        public bool IsResolute() => Get("enemy", "resolve") != null;

        public double ElementAbsorbMult(string element)
        {
            if (HasPierceAbsorb()) return 1.0;
            var s = Get("enemy", "elementAbsorb");
            return s != null && s.Element == element ? s.Value : 1.0;
        }

        public bool HasEnemyElementAbsorbFor(string element)
        {
            var s = Get("enemy", "elementAbsorb");
            return s != null && s.Element == element;
        }

        public int BonusComboFromBuffs()
        {
            var s = Get("team", "comboAdd");
            return s != null ? Math.Max(0, (int)Math.Floor(s.Value)) : 0;
        }

        public bool HasPierceVoid() => Get("team", "pierceVoid") != null;
        public bool HasPierceAbsorb() => Get("team", "pierceAbsorb") != null;
        public int DamageAbsorbThreshold() => (int)(Get("enemy", "damageAbsorb")?.Value ?? 0);

        public double CtwFreeArrangeSeconds()
        {
            var s = Get("team", "ctwFreeArrange");
            return s != null ? Math.Max(0.0, s.Value) : 0.0;
        }

        public bool ConsumeCtwFreeArrange()
        {
            if (Get("team", "ctwFreeArrange") == null) return false;
            Remove("team", "ctwFreeArrange");
            return true;
        }

        public double CounterStrikeMult() => Get("enemy", "counterStrike")?.Value ?? 0.0;

        public GateSnapshot GetGateSnapshot()
        {
            return new GateSnapshot
            {
                ElementNeed = (int)(Get("enemy", "elementGate")?.Value ?? 0),
                ComboNeed = (int)(Get("enemy", "comboGate")?.Value ?? 0),
                VoidThreshold = (int)(Get("enemy", "damageVoid")?.Value ?? 0),
            };
        }

        public bool HasActiveGate()
        {
            var g = GetGateSnapshot();
            return g.ElementNeed > 0 || g.ComboNeed > 0 || g.VoidThreshold > 0 || DamageAbsorbThreshold() > 0;
        }

        public double UndyingThreshold() => Get("enemy", "undying")?.Value ?? 0.0;

        public bool ConsumeUndying()
        {
            if (Get("enemy", "undying") == null) return false;
            Remove("enemy", "undying");
            return true;
        }

        public List<StatusInstance> CleanseTeamDebuffs()
        {
            var removed = new List<StatusInstance>();
            for (int i = _statuses.Count - 1; i >= 0; i--)
            {
                var s = _statuses[i];
                if (s.Owner == "team" && TeamDebuffKinds.Contains(s.Kind))
                {
                    removed.Add(s);
                    _statuses.RemoveAt(i);
                }
            }
            return removed;
        }

        public List<DotTick> TickTurnEnd()
        {
            var ticks = new List<DotTick>();
            for (int i = 0; i < _statuses.Count; i++)
            {
                var s = _statuses[i];
                if (s.Kind == "dot" && s.Value > 0)
                {
                    ticks.Add(new DotTick { Owner = s.Owner, Amount = (int)Math.Floor(s.Value) });
                }
            }
            for (int i = _statuses.Count - 1; i >= 0; i--)
            {
                var s = _statuses[i];
                if (!s.TurnsLeft.HasValue) continue;
                s.TurnsLeft = s.TurnsLeft.Value - 1;
                if (s.TurnsLeft.Value <= 0) _statuses.RemoveAt(i);
            }
            return ticks;
        }
    }
}
