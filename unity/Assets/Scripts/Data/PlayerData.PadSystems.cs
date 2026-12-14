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
            SyncCurrentTeamToActiveDeck();
            Save();
            return true;
        }

        public bool UnequipPetAssist(string hostPetId)
        {
            if (string.IsNullOrEmpty(hostPetId)) return false;
            var map = EnsurePetAssists();
            if (!map.Remove(hostPetId)) return false;
            SyncCurrentTeamToActiveDeck();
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
                int cupEssence = EndgameImprintService.ComputeWeeklyCupTierEssence(tier.TierIndex);
                if (cupEssence > 0)
                {
                    _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + cupEssence;
                    outcome.GrantedEssence += cupEssence;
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

        // ════════════ 3. 五套自建编队槽位（Deck 1~5，独立保存 5 宠 + 5 枚灵印附灵快照） ════════════

        public const int TeamDeckCount = 5;
        private static readonly string[] DefaultDeckNames = { "一队", "二队", "三队", "四队", "五队" };

        private List<SavedTeamDeckData> EnsureTeamDecks()
        {
            EnsureLoaded();
            if (_data.TeamDecks == null) _data.TeamDecks = new List<SavedTeamDeckData>();
            if (_data.ActiveDeckIndex < 0 || _data.ActiveDeckIndex >= TeamDeckCount) _data.ActiveDeckIndex = 0;

            bool freshInit = _data.TeamDecks.Count == 0;
            while (_data.TeamDecks.Count < TeamDeckCount)
            {
                int idx = _data.TeamDecks.Count;
                _data.TeamDecks.Add(new SavedTeamDeckData
                {
                    Name = DefaultDeckNames[idx],
                    Team = new List<string>(),
                    PetAssists = new Dictionary<string, string>(StringComparer.Ordinal),
                });
            }
            for (int i = 0; i < TeamDeckCount; i++)
            {
                var d = _data.TeamDecks[i];
                if (d == null)
                {
                    d = new SavedTeamDeckData { Name = DefaultDeckNames[i] };
                    _data.TeamDecks[i] = d;
                }
                if (string.IsNullOrWhiteSpace(d.Name)) d.Name = DefaultDeckNames[i];
                if (d.Team == null) d.Team = new List<string>();
                if (d.PetAssists == null) d.PetAssists = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            // 老存档无损迁移：首次初始化或当前活跃槽为空时，将现行主队与灵印完整镜像至当前槽位
            var curDeck = _data.TeamDecks[_data.ActiveDeckIndex];
            if ((freshInit || curDeck.Team.Count == 0) && _data.Team != null && _data.Team.Count > 0)
            {
                curDeck.Team = new List<string>(_data.Team);
                curDeck.PetAssists = new Dictionary<string, string>(_data.PetAssists ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            }
            return _data.TeamDecks;
        }

        public int ActiveTeamDeckIndex
        {
            get
            {
                EnsureTeamDecks();
                return _data.ActiveDeckIndex;
            }
        }

        public SavedTeamDeckData GetTeamDeck(int index)
        {
            var decks = EnsureTeamDecks();
            int idx = Math.Max(0, Math.Min(TeamDeckCount - 1, index));
            return decks[idx];
        }

        public string GetTeamDeckName(int index)
        {
            var deck = GetTeamDeck(index);
            int idx = Math.Max(0, Math.Min(TeamDeckCount - 1, index));
            return string.IsNullOrWhiteSpace(deck.Name) ? DefaultDeckNames[idx] : deck.Name;
        }

        /// <summary>同步当前出战队伍与灵印附灵至活跃编队槽（确保每次调阵/一键预设/附灵均自动保鲜）。</summary>
        public void SyncCurrentTeamToActiveDeck()
        {
            var decks = EnsureTeamDecks();
            var deck = decks[_data.ActiveDeckIndex];
            deck.Team = new List<string>(_data.Team ?? new List<string>());
            deck.PetAssists = new Dictionary<string, string>(_data.PetAssists ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        }

        /// <summary>一键切换至第 index (0..4) 套编队，自动保存原槽位并恢复目标槽位的 5 宠与 5 枚灵印附灵。</summary>
        public bool SwitchTeamDeck(int index)
        {
            var decks = EnsureTeamDecks();
            if (index < 0 || index >= TeamDeckCount) return false;
            if (index == _data.ActiveDeckIndex) return true;

            // 先快照保存切出槽位
            SyncCurrentTeamToActiveDeck();

            _data.ActiveDeckIndex = index;
            var target = decks[index];
            var db = BalanceDatabase.Instance;
            int maxSize = Math.Max(1, db?.Root?.Defaults?.TeamSize ?? 5);

            var validTeam = new List<string>(maxSize);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (target.Team != null)
            {
                for (int i = 0; i < target.Team.Count && validTeam.Count < maxSize; i++)
                {
                    string pid = target.Team[i];
                    if (string.IsNullOrEmpty(pid) || !seen.Add(pid)) continue;
                    if (!IsOwned(pid)) continue;
                    if (db != null && db.GetPet(pid) == null) continue;
                    validTeam.Add(pid);
                }
            }

            // 目标槽首次启用尚为空时，以当前队伍为起手基底，绝不出现 0 宠非法空队
            if (validTeam.Count == 0 && _data.Team != null && _data.Team.Count > 0)
            {
                validTeam.AddRange(_data.Team);
                target.Team = new List<string>(validTeam);
                target.PetAssists = new Dictionary<string, string>(_data.PetAssists ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            }
            else
            {
                _data.Team.Clear();
                _data.Team.AddRange(validTeam);
                _data.PetAssists = new Dictionary<string, string>(target.PetAssists ?? new Dictionary<string, string>(), StringComparer.Ordinal);
            }

            SanitizePetAssists();
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.25f);
            return true;
        }

        public bool RenameTeamDeck(int index, string newName)
        {
            var decks = EnsureTeamDecks();
            if (index < 0 || index >= TeamDeckCount || string.IsNullOrWhiteSpace(newName)) return false;
            string clean = newName.Trim();
            if (clean.Length > 8) clean = clean.Substring(0, 8);
            decks[index].Name = clean;
            SaveDeferred(0.25f);
            return true;
        }

        // ════════════ 4. 当期 UP 满配 UR 试玩关首通奖励幂等记录 ════════════

        public bool IsGachaTrialClaimed(string bannerId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(bannerId) || _data.ClaimedTrialBanners == null) return false;
            return _data.ClaimedTrialBanners.Contains(bannerId);
        }

        public (bool firstClear, int grantedTickets, int grantedLingyu) ClaimGachaTrialFirstClear(string bannerId, int rewardTickets = 1, int rewardLingyu = 50)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(bannerId)) return (false, 0, 0);
            if (_data.ClaimedTrialBanners == null) _data.ClaimedTrialBanners = new List<string>();
            if (_data.ClaimedTrialBanners.Contains(bannerId)) return (false, 0, 0);
            _data.ClaimedTrialBanners.Add(bannerId);
            int tk = Math.Max(0, rewardTickets);
            int ly = Math.Max(0, rewardLingyu);
            _data.Tickets += tk;
            _data.Lingyu += ly;
            Save();
            return (true, tk, ly);
        }
    }
}
