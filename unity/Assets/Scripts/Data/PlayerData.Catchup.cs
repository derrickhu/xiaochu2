using System;
using PetTower.Gameplay;

namespace PetTower.Data
{
    public enum RankScopeKind
    {
        Cohort = 0,
        Weekly = 1,
        Global = 2,
        Tier = 3,
    }

    /// <summary>
    /// 玩家老服新客追赶、7 日追赶目标、周冲榜宝箱与仙友助战状态扩展（partial 拆分防热点冲突）。
    /// </summary>
    public sealed partial class PlayerData
    {
        public bool IsCatchupActive => CatchupLiveOpsService.IsCatchupActive(Raw);
        public int CatchupDaysLeft => CatchupLiveOpsService.DaysLeft(Raw);
        public int CatchupRemainingStages => CatchupLiveOpsService.StagesToGraduate(Raw);
        public double CatchupRewardMultiplier => CatchupLiveOpsService.RewardMultiplier(Raw);
        public double EffectiveStaminaRegenScale => CatchupLiveOpsService.StaminaRegenScale(Raw);

        public int EffectiveStaminaRegenSeconds
        {
            get
            {
                int baseSec = BalanceDatabase.Instance.Root.Economy.Stamina.RegenSeconds;
                return Math.Max(1, (int)Math.Round(baseSec * EffectiveStaminaRegenScale));
            }
        }

        public int EffectiveDailyRealmCap
        {
            get
            {
                int baseCap = BalanceDatabase.Instance.Root.SecretRealm?.Config?.DailyRuns ?? 3;
                return baseCap + CatchupLiveOpsService.BonusDailyRealmRunsFor(Raw);
            }
        }

        public bool ShouldShowCatchupHomeEntry => CatchupLiveOpsService.ShouldShowHomeEntry(this);
        public bool HasCatchupBadge => CatchupLiveOpsService.HasAnyCatchupBadge(this);
        public bool CanClaimCatchupGraduation => CatchupLiveOpsService.CanClaimGraduationReward(Raw);

        /// <summary>领取第 idx 项（0..6）7 日新秀追赶目标奖励（严格幂等）。</summary>
        public RankRewardBundle ClaimCatchupGoal(int goalIdx)
        {
            var res = new RankRewardBundle();
            EnsureLoaded();
            var prog = CatchupLiveOpsService.EvaluateGoal(this, goalIdx);
            if (prog == null || !prog.CanClaim) return res;

            var st = CatchupLiveOpsService.EnsureState(_data);
            st.GoalClaimedMask |= (1 << goalIdx);
            var def = prog.Def;
            _data.Coins += def.Coins;
            _data.Exp += def.Exp;
            _data.Lingyu += def.Lingyu;
            _data.Tickets += def.Tickets;
            _data.UniversalShards += def.UniversalShards;

            res.Coins = def.Coins;
            res.Exp = def.Exp;
            res.Lingyu = def.Lingyu;
            res.Tickets = def.Tickets;
            res.UniversalShards = def.UniversalShards;
            res.ClaimedCount = 1;
            Save();
            return res;
        }

        /// <summary>领取新秀期毕业贺礼（满 48 关或满 14 天触发，仅限领取一次）。</summary>
        public RankRewardBundle ClaimCatchupGraduation()
        {
            var res = new RankRewardBundle();
            EnsureLoaded();
            if (!CatchupLiveOpsService.CanClaimGraduationReward(_data)) return res;

            var st = CatchupLiveOpsService.EnsureState(_data);
            st.Graduated = true;
            st.GraduationClaimed = true;
            _data.Lingyu += CatchupLiveOpsService.GraduationRewardLingyu;
            _data.Tickets += CatchupLiveOpsService.GraduationRewardTickets;
            _data.Coins += CatchupLiveOpsService.GraduationRewardCoins;

            res.Lingyu = CatchupLiveOpsService.GraduationRewardLingyu;
            res.Tickets = CatchupLiveOpsService.GraduationRewardTickets;
            res.Coins = CatchupLiveOpsService.GraduationRewardCoins;
            res.ClaimedCount = 1;
            Save();
            return res;
        }

        /// <summary>每周 20 人冲榜参与/冲刺宝箱（每周限领 1 次，幂等落盘）。</summary>
        public bool HasClaimedWeeklyRankChest(string weekKey = null)
        {
            EnsureLoaded();
            string wk = string.IsNullOrEmpty(weekKey) ? CatchupLiveOpsService.CurrentBeijingWeekKey() : weekKey;
            var st = CatchupLiveOpsService.EnsureState(_data);
            return string.Equals(st.WeeklyRewardClaimedWeek, wk, StringComparison.Ordinal);
        }

        public RankRewardBundle ClaimWeeklyRankChest(string weekKey = null, int myWeeklyDelta = 0)
        {
            var res = new RankRewardBundle();
            EnsureLoaded();
            string wk = string.IsNullOrEmpty(weekKey) ? CatchupLiveOpsService.CurrentBeijingWeekKey() : weekKey;
            if (HasClaimedWeeklyRankChest(wk)) return res;
            if (myWeeklyDelta <= 0 && NormalStagesClearedCount() <= 0 && _data.Tower.BestFloor <= 0) return res;

            var st = CatchupLiveOpsService.EnsureState(_data);
            st.WeeklyRewardClaimedWeek = wk;
            _data.Lingyu += CatchupLiveOpsService.WeeklyChestLingyu;
            _data.Tickets += CatchupLiveOpsService.WeeklyChestTickets;
            _data.Coins += CatchupLiveOpsService.WeeklyChestCoins;

            res.Lingyu = CatchupLiveOpsService.WeeklyChestLingyu;
            res.Tickets = CatchupLiveOpsService.WeeklyChestTickets;
            res.Coins = CatchupLiveOpsService.WeeklyChestCoins;
            res.ClaimedCount = 1;
            Save();
            return res;
        }

        // ── 仙友助战挂载、卸下与开战核销（绝不污染永久 Team / OwnedPets）──

        public AssistPetSpec ActiveFriendAssist => CatchupLiveOpsService.GetActiveAssist(Raw);
        public int FreeAssistsRemaining => CatchupLiveOpsService.FreeAssistsRemaining(Raw);
        public int AdAssistsRemaining => CatchupLiveOpsService.AdAssistsRemaining(Raw);
        public int TotalAssistsRemaining => CatchupLiveOpsService.TotalAssistsRemaining(Raw);

        public bool ArmFriendAssist(AssistPetSpec spec)
        {
            EnsureLoaded();
            if (spec == null || !spec.IsValid()) return false;
            var st = CatchupLiveOpsService.EnsureState(_data);
            st.ActiveAssistPetId = spec.PetId;
            st.ActiveAssistLevel = Math.Max(1, spec.Level);
            st.ActiveAssistStar = Math.Max(1, spec.Star);
            st.ActiveAssistOwnerName = spec.OwnerName ?? "";
            st.ActiveAssistOwnerId = spec.OwnerId ?? "";
            Save();
            return true;
        }

        public void ClearFriendAssist()
        {
            EnsureLoaded();
            var st = CatchupLiveOpsService.EnsureState(_data);
            if (string.IsNullOrEmpty(st.ActiveAssistPetId)) return;
            st.ActiveAssistPetId = "";
            st.ActiveAssistLevel = 0;
            st.ActiveAssistStar = 0;
            st.ActiveAssistOwnerName = "";
            st.ActiveAssistOwnerId = "";
            Save();
        }

        /// <summary>
        /// 开战瞬间核销已挂载的仙友助战（返回本次局内生效的助战快照，并立即清零存档挂载位与记账当日次数）。
        /// 保证玩家退出编队不扣次数、开战后不污染永久编队且无法退战白嫖无限次。
        /// </summary>
        public AssistPetSpec ConsumeActiveAssistForBattle(bool viaAdIfNoFree = false)
        {
            EnsureLoaded();
            var spec = CatchupLiveOpsService.GetActiveAssist(_data);
            if (spec == null) return null;

            var st = CatchupLiveOpsService.EnsureState(_data);
            bool hasFree = st.AssistFreeUsed < CatchupLiveOpsService.MaxFreeAssistsPerDay;
            bool hasAd = viaAdIfNoFree && st.AssistAdUsed < CatchupLiveOpsService.MaxAdAssistsPerDay;
            if (!hasFree && !hasAd)
            {
                ClearFriendAssist();
                return null;
            }

            if (hasFree) st.AssistFreeUsed++;
            else st.AssistAdUsed++;

            st.ActiveAssistPetId = "";
            st.ActiveAssistLevel = 0;
            st.ActiveAssistStar = 0;
            st.ActiveAssistOwnerName = "";
            st.ActiveAssistOwnerId = "";
            Save();
            return spec;
        }

        /// <summary>看激励视频解锁并立即挂载一次仙友助战（每日上限 2 次）。</summary>
        public bool ConsumeAdAssistQuotaAndArm(AssistPetSpec spec)
        {
            EnsureLoaded();
            if (spec == null || !spec.IsValid()) return false;
            var st = CatchupLiveOpsService.EnsureState(_data);
            if (st.AssistFreeUsed < CatchupLiveOpsService.MaxFreeAssistsPerDay)
                return ArmFriendAssist(spec);
            if (st.AssistAdUsed >= CatchupLiveOpsService.MaxAdAssistsPerDay) return false;
            st.AssistAdUsed++;
            if (st.AssistFreeUsed > 0) st.AssistFreeUsed--;
            st.ActiveAssistPetId = spec.PetId;
            st.ActiveAssistLevel = Math.Max(1, spec.Level);
            st.ActiveAssistStar = Math.Max(1, spec.Star);
            st.ActiveAssistOwnerName = spec.OwnerName ?? "";
            st.ActiveAssistOwnerId = spec.OwnerId ?? "";
            Save();
            return true;
        }

        public void SyncServerCohortId(int cohortId)
        {
            if (cohortId <= 0) return;
            EnsureLoaded();
            var st = CatchupLiveOpsService.EnsureState(_data);
            if (st.CohortId == cohortId) return;
            st.CohortId = cohortId;
            SaveDeferred(0.5f);
        }
    }
}
