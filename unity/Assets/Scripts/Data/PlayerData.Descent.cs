using System;
using System.Collections.Generic;
using PetTower.Gameplay;

namespace PetTower.Data
{
    /// <summary>
    /// 限时「魔神降临」进度、首通限定 UR 碎片与极速通关战绩持久化扩展（partial 拆分防热点冲突）。
    /// </summary>
    public sealed partial class PlayerData
    {
        private DescentStateData EnsureDescentState()
        {
            EnsureLoaded();
            if (_data.Descent == null) _data.Descent = new DescentStateData();
            if (_data.Descent.FirstClearedKeys == null) _data.Descent.FirstClearedKeys = new List<string>();
            if (_data.Descent.BestTurns == null) _data.Descent.BestTurns = new Dictionary<string, int>();
            if (_data.Descent.SpeedMedals == null) _data.Descent.SpeedMedals = new List<string>();

            string today = DailyReset.LocalDateKey();
            if (!string.Equals(_data.Descent.Date, today, StringComparison.Ordinal))
            {
                _data.Descent.Date = today;
                _data.Descent.DailyWins = 0;
            }
            return _data.Descent;
        }

        public int DescentDailyWins
        {
            get => EnsureDescentState().DailyWins;
        }

        public int DescentRunsLeft => Math.Max(0, DemonDescentService.DailyRewardCap - DescentDailyWins);

        public bool IsDescentFirstCleared(string bossId, int tier)
        {
            var st = EnsureDescentState();
            return st.FirstClearedKeys.Contains(DemonDescentService.EntryKey(bossId, tier));
        }

        public int BestDescentTurns(string bossId, int tier)
        {
            var st = EnsureDescentState();
            string key = DemonDescentService.EntryKey(bossId, tier);
            return st.BestTurns.TryGetValue(key, out int best) ? best : 0;
        }

        public bool HasDescentSpeedMedal(string bossId, int tier)
        {
            var st = EnsureDescentState();
            return st.SpeedMedals.Contains(DemonDescentService.EntryKey(bossId, tier));
        }

        public bool HasAnyDescentBadge
        {
            get
            {
                if (ClearedChapterCount < 1) return false;
                for (int i = 0; i < DemonDescentService.Bosses.Length; i++)
                {
                    var b = DemonDescentService.Bosses[i];
                    for (int t = 0; t < DemonDescentService.Tiers.Length; t++)
                    {
                        int tierNum = DemonDescentService.Tiers[t].Tier;
                        if (DemonDescentService.IsTierUnlocked(this, b.Id, tierNum) && !IsDescentFirstCleared(b.Id, tierNum))
                            return true;
                    }
                }
                return false;
            }
        }

        /// <summary>
        /// 结算魔神降临通关：
        /// - 首通必发限定 UR 灵宠本体碎片 + 大额灵玉（严格幂等，不可重复刷首通）
        /// - 重复通关按每日余次发放灵宠币 / 经验 / 通用碎片
        /// - 刷新最佳回合数并在 ≤ SpeedTurnLimit 时永久点亮「极速认证」印记
        /// </summary>
        public DemonDescentClearOutcome RecordDescentClear(string bossId, int tier, int turnsUsed)
        {
            var st = EnsureDescentState();
            var boss = DemonDescentService.GetBoss(bossId);
            var tDef = DemonDescentService.GetTier(tier);
            string key = DemonDescentService.EntryKey(boss.Id, tDef.Tier);
            int cleanTurns = Math.Max(1, turnsUsed);

            bool firstClear = !st.FirstClearedKeys.Contains(key);
            var outcome = new DemonDescentClearOutcome
            {
                FirstClear = firstClear,
                RewardPetId = boss.RewardPetId,
            };

            if (firstClear)
            {
                st.FirstClearedKeys.Add(key);
                outcome.GrantedShards = tDef.FirstClearShards;
                outcome.GrantedLingyu = tDef.FirstClearLingyu;
                if (outcome.GrantedShards > 0 && !string.IsNullOrEmpty(boss.RewardPetId))
                    AddPetShards(boss.RewardPetId, outcome.GrantedShards);
                if (outcome.GrantedLingyu > 0)
                    _data.Lingyu += outcome.GrantedLingyu;
                int firstEssence = EndgameImprintService.ComputeDescentEssence(tDef.Tier, firstClear: true);
                if (firstEssence > 0)
                {
                    outcome.GrantedEssence += firstEssence;
                    _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + firstEssence;
                }
            }

            if (st.DailyWins < DemonDescentService.DailyRewardCap)
            {
                st.DailyWins++;
                outcome.GrantedCoins = tDef.RepeatCoins;
                outcome.GrantedExp = tDef.RepeatExp;
                outcome.GrantedUniversal = tDef.RepeatUniversal;
                _data.Coins += outcome.GrantedCoins;
                _data.Exp += outcome.GrantedExp;
                _data.UniversalShards += outcome.GrantedUniversal;
                if (!firstClear)
                {
                    int repEssence = EndgameImprintService.ComputeDescentEssence(tDef.Tier, firstClear: false);
                    if (repEssence > 0)
                    {
                        outcome.GrantedEssence += repEssence;
                        _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + repEssence;
                    }
                }
            }

            bool hasPrevBest = st.BestTurns.TryGetValue(key, out int prevBest) && prevBest > 0;
            if (!hasPrevBest || cleanTurns < prevBest)
            {
                st.BestTurns[key] = cleanTurns;
                outcome.NewBestTurns = true;
                outcome.BestTurns = cleanTurns;
            }
            else
            {
                outcome.BestTurns = prevBest;
            }

            if (cleanTurns <= tDef.SpeedTurnLimit)
            {
                outcome.SpeedMedalEarned = true;
                if (!st.SpeedMedals.Contains(key))
                {
                    st.SpeedMedals.Add(key);
                    outcome.NewSpeedMedal = true;
                }
            }

            Save();
            return outcome;
        }
    }
}
