using System;
using System.Collections.Generic;
using PetTower.Gameplay;

namespace PetTower.Data
{
    /// <summary>
    /// 轻量化 1 格「灵印附灵」持久化 + 「每周公平杯赛」战绩与永久王冠持久化（partial 拆分零热点冲突）。
    /// </summary>
    public sealed partial class PlayerData
    {
        // ════════════ 1. 轻量化 1 格「灵印附灵」（盘活仓管宠，零材料税） ════════════

        private Dictionary<string, string> EnsurePetAssists()
        {
            EnsureLoaded();
            if (_data.PetAssists == null) _data.PetAssists = new Dictionary<string, string>();
            return _data.PetAssists;
        }

        /// <summary>清理所有非法或与当前出战 5 宠冲突的附灵挂载（例如附灵宠被换入主力编队时自动卸下）。</summary>
        public void SanitizePetAssists()
        {
            var map = EnsurePetAssists();
            if (map.Count == 0) return;

            var activeTeam = new HashSet<string>(_data.Team ?? new List<string>(), StringComparer.Ordinal);
            var usedAssists = new HashSet<string>(StringComparer.Ordinal);
            var toRemove = new List<string>();

            foreach (var kv in map)
            {
                string host = kv.Key;
                string assist = kv.Value;
                if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(assist)
                    || host == assist
                    || !IsOwned(host) || !IsOwned(assist)
                    || activeTeam.Contains(assist)
                    || !usedAssists.Add(assist))
                {
                    toRemove.Add(host);
                }
            }
            for (int i = 0; i < toRemove.Count; i++) map.Remove(toRemove[i]);
        }

        public string GetPetAssist(string hostPetId)
        {
            if (string.IsNullOrEmpty(hostPetId)) return null;
            SanitizePetAssists();
            var map = EnsurePetAssists();
            return map.TryGetValue(hostPetId, out string aid) && !string.IsNullOrEmpty(aid) ? aid : null;
        }

        public string FindHostOfAssist(string assistPetId)
        {
            if (string.IsNullOrEmpty(assistPetId)) return null;
            SanitizePetAssists();
            var map = EnsurePetAssists();
            foreach (var kv in map)
            {
                if (string.Equals(kv.Value, assistPetId, StringComparison.Ordinal)) return kv.Key;
            }
            return null;
        }

        /// <summary>挂载 1 只闲置已拥有灵宠为灵印（自动从原宿主解绑，严禁挂载当前编队内主力）。</summary>
        public bool EquipPetAssist(string hostPetId, string assistPetId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(hostPetId) || string.IsNullOrEmpty(assistPetId)) return false;
            if (string.Equals(hostPetId, assistPetId, StringComparison.Ordinal)) return false;
            if (!IsOwned(hostPetId) || !IsOwned(assistPetId)) return false;
            if (_data.Team != null && _data.Team.Contains(assistPetId)) return false;

            var map = EnsurePetAssists();
            // 若该附灵宠已挂在其他灵宠身上，自动平滑改挂过来
            string prevHost = FindHostOfAssist(assistPetId);
            if (!string.IsNullOrEmpty(prevHost)) map.Remove(prevHost);
            map[hostPetId] = assistPetId;
            Save();
            return true;
        }

        public bool UnequipPetAssist(string hostPetId)
        {
            if (string.IsNullOrEmpty(hostPetId)) return false;
            var map = EnsurePetAssists();
            if (!map.Remove(hostPetId)) return false;
            Save();
            return true;
        }

        /// <summary>列出可为指定宿主挂载的全部闲置灵宠（按同属优先 → 稀有度 → 等级排序）。</summary>
        public List<string> ListEligibleAssistPetIds(string hostPetId, BalanceDatabase db = null)
        {
            EnsureLoaded();
            db = db ?? BalanceDatabase.Instance;
            SanitizePetAssists();
            var activeTeam = new HashSet<string>(_data.Team ?? new List<string>(), StringComparer.Ordinal);
            var hostDef = db.GetPet(hostPetId);
            string hostEl = hostDef?.Element ?? "";

            var list = new List<string>();
            foreach (string pid in OwnedPetIds)
            {
                if (pid == hostPetId || activeTeam.Contains(pid)) continue;
                list.Add(pid);
            }
            list.Sort((a, b) =>
            {
                var pa = db.GetPet(a);
                var pb = db.GetPet(b);
                bool sameA = pa != null && pa.Element == hostEl;
                bool sameB = pb != null && pb.Element == hostEl;
                if (sameA != sameB) return sameB.CompareTo(sameA);
                int rA = pa?.Rarity ?? 0;
                int rB = pb?.Rarity ?? 0;
                if (rA != rB) return rB.CompareTo(rA);
                return PetLevel(b).CompareTo(PetLevel(a));
            });
            return list;
        }

        /// <summary>构建当前编队对应的灵印附灵快照（供 BattleController 开战装配，零污染非编队槽位）。</summary>
        public Dictionary<string, string> SnapshotPetAssistsForBattle()
        {
            SanitizePetAssists();
            var map = EnsurePetAssists();
            return new Dictionary<string, string>(map, StringComparer.Ordinal);
        }

        // ════════════ 2. 每周公平杯赛（Weekly Fair Ranking Cup & Permanent Crowns） ════════════

        private WeeklyCupStateData EnsureWeeklyCupState(long? nowMs = null)
        {
            EnsureLoaded();
            if (_data.WeeklyCup == null) _data.WeeklyCup = new WeeklyCupStateData();
            if (_data.WeeklyCup.CrownedWeeks == null) _data.WeeklyCup.CrownedWeeks = new List<string>();

            string weekKey = WeeklyCupService.CurrentWeekKey(nowMs);
            if (!string.Equals(_data.WeeklyCup.WeekKey, weekKey, StringComparison.Ordinal))
            {
                _data.WeeklyCup.WeekKey = weekKey;
                _data.WeeklyCup.BestScore = 0;
                _data.WeeklyCup.ClaimedMask = 0;
                _data.WeeklyCup.Runs = 0;
            }
            return _data.WeeklyCup;
        }

        public int WeeklyCupBestScore(long? nowMs = null) => EnsureWeeklyCupState(nowMs).BestScore;
        public int WeeklyCupClaimedMask(long? nowMs = null) => EnsureWeeklyCupState(nowMs).ClaimedMask;
        public int WeeklyCupTotalCrowns => EnsureWeeklyCupState().Crowns;

        /// <summary>结算一场每周公平杯赛：刷新本周最高分、幂等发放达标档位奖励、首次达王冠线永久王冠 +1。</summary>
        public WeeklyCupRunOutcome RecordWeeklyCupRun(
            int totalCombos,
            int turnsUsed,
            int elapsedSeconds,
            int maxTurnDamage,
            int specialShapeCount,
            long? nowMs = null)
        {
            var st = EnsureWeeklyCupState(nowMs);
            var score = WeeklyCupService.ComputeScore(totalCombos, turnsUsed, elapsedSeconds, maxTurnDamage, specialShapeCount);
            st.Runs++;

            bool isNewBest = score.TotalScore > st.BestScore;
            if (isNewBest) st.BestScore = score.TotalScore;

            var outcome = new WeeklyCupRunOutcome
            {
                WeekKey = st.WeekKey,
                Score = score,
                NewWeeklyBest = isNewBest,
                BestScore = st.BestScore,
            };

            for (int i = 0; i < WeeklyCupService.Tiers.Length; i++)
            {
                var tier = WeeklyCupService.Tiers[i];
                int bit = 1 << tier.TierIndex;
                if (score.TotalScore < tier.MinScore || (st.ClaimedMask & bit) != 0) continue;

                st.ClaimedMask |= bit;
                outcome.NewlyClaimedTiers.Add(tier.Name);
                if (tier.RewardLingyu > 0)
                {
                    _data.Lingyu += tier.RewardLingyu;
                    outcome.GrantedLingyu += tier.RewardLingyu;
                }
                if (tier.RewardTickets > 0)
                {
                    _data.Tickets += tier.RewardTickets;
                    outcome.GrantedTickets += tier.RewardTickets;
                }
                if (tier.GrantsCrown && !st.CrownedWeeks.Contains(st.WeekKey))
                {
                    st.CrownedWeeks.Add(st.WeekKey);
                    st.Crowns++;
                    outcome.CrownEarnedThisRun = true;
                }
            }

            outcome.TotalCrowns = st.Crowns;
            Save();
            return outcome;
        }
    }
}
