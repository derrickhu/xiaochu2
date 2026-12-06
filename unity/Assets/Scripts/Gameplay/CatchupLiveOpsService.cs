using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class AssistPetSpec
    {
        public string PetId = "";
        public int Level = 1;
        public int Star = 1;
        public string OwnerName = "";
        public string OwnerId = "";

        public bool IsValid(BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            return !string.IsNullOrEmpty(PetId) && db != null && db.PetMap.ContainsKey(PetId);
        }
    }

    public sealed class EffectiveBattleMember
    {
        public PetDef Def;
        public int Level;
        public int Star;
        public bool IsAssist;
        public bool IsResonated;
    }

    public sealed class CatchupGoalDef
    {
        public int Index;
        public string Id;
        public string DayTag;
        public string Title;
        public string Desc;
        public int Target;
        public int Coins;
        public int Exp;
        public int Lingyu;
        public int Tickets;
        public int UniversalShards;
    }

    public sealed class CatchupGoalProgress
    {
        public CatchupGoalDef Def;
        public int Current;
        public int Target;
        public bool Reached;
        public bool Claimed;
        public bool CanClaim => Reached && !Claimed;
    }

    public enum LineupCopyMatchKind
    {
        Owned,
        ElementSubstitute,
        Missing,
    }

    public sealed class LineupCopyMatch
    {
        public LineupCopyMatchKind Kind;
        public string SubstitutePetName = "";
    }

    /// <summary>
    /// 老服新客追赶、7 日新秀目标、每周冲榜宝箱与仙友助战核心逻辑服务（纯确定性、零 UI 依赖）：
    /// 1. 萌新灵气追赶 Buff（注册 <=14 天且普通关 <48 关）：主线/秘境币与经验 +60%、体力恢复提速 25%、每日免费秘境 +1；
    /// 2. 毕业封顶（通关第 6 章满 48 关或满 14 天自动毕业），发放一次性毕业贺礼且绝不扰动后期平衡；
    /// 3. 7 日新秀追赶目标（引导 5 宠成型，幂等位掩码落盘）；
    /// 4. 仙友助战（每日免费 2 次 + 视频加借 2 次），局内临时生效大佬真面板且零污染永久编队/图鉴。
    /// </summary>
    public static class CatchupLiveOpsService
    {
        public const int MaxAccountAgeDays = 14;
        public const int GraduateNormalStages = 48;
        public const double RewardBonusMult = 1.60;
        public const double StaminaRegenTimeScale = 0.80; // 1 / 0.80 = 1.25x 恢复速度 (+25%)
        public const int BonusDailyRealmRuns = 1;

        public const int MaxFreeAssistsPerDay = 2;
        public const int MaxAdAssistsPerDay = 2;
        public const string AssistAdPlacementId = "assist_extra_borrow";

        public const int GraduationRewardLingyu = 200;
        public const int GraduationRewardTickets = 3;
        public const int GraduationRewardCoins = 5000;

        public const int WeeklyChestLingyu = 120;
        public const int WeeklyChestTickets = 2;
        public const int WeeklyChestCoins = 3000;

        private const long DayMs = 24L * 3600L * 1000L;

        /// <summary>远程热更应急止血总闸（true 时立即停用追赶倍率）。</summary>
        public static bool KillSwitch = false;

        /// <summary>单元测试确定性时钟覆写（正式环境为 null）。</summary>
        public static long? OverrideNowMs = null;

        public static long NowMs() => OverrideNowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static readonly CatchupGoalDef[] NewbieGoals =
        {
            new CatchupGoalDef
            {
                Index = 0, Id = "catchup_d1_stage3", DayTag = "第1步", Title = "初试锋芒",
                Desc = "主线通关 3 关，熟悉五行克制", Target = 3, Coins = 1500, Exp = 1000,
            },
            new CatchupGoalDef
            {
                Index = 1, Id = "catchup_d2_lv10", DayTag = "第2步", Title = "灵宠淬炼",
                Desc = "将任意灵宠升级至 10 级", Target = 10, Coins = 2000, Exp = 1800,
            },
            new CatchupGoalDef
            {
                Index = 2, Id = "catchup_d3_codex6", DayTag = "第3步", Title = "广结灵契",
                Desc = "图鉴累计拥有 6 只灵宠", Target = 6, Lingyu = 80, Tickets = 1,
            },
            new CatchupGoalDef
            {
                Index = 3, Id = "catchup_d4_ch2", DayTag = "第4步", Title = "踏破二章",
                Desc = "主线累计通关 16 关", Target = 16, Lingyu = 120, UniversalShards = 8,
            },
            new CatchupGoalDef
            {
                Index = 4, Id = "catchup_d5_realm", DayTag = "第5步", Title = "探秘五行",
                Desc = "挑战五行秘境或主线达 24 关", Target = 1, Lingyu = 150, Exp = 3000,
            },
            new CatchupGoalDef
            {
                Index = 5, Id = "catchup_d6_tower5", DayTag = "第6步", Title = "初登仙塔",
                Desc = "通天塔攀登至第 5 层", Target = 5, Lingyu = 180, Tickets = 2,
            },
            new CatchupGoalDef
            {
                Index = 6, Id = "catchup_d7_power", DayTag = "第7步", Title = "五宠齐聚",
                Desc = "出战编队总战力达到 3500", Target = 3500, Lingyu = 300, Tickets = 5, UniversalShards = 15,
            },
        };

        public static string BeijingTodayKey(long? nowMs = null)
        {
            long ts = nowMs ?? NowMs();
            var bj = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToOffset(TimeSpan.FromHours(8));
            return bj.ToString("yyyy-MM-dd");
        }

        /// <summary>北京时间 ISO 周键（与后端 rank.js currentWeekKey 1:1 对齐）。</summary>
        public static string CurrentBeijingWeekKey(long? nowMs = null)
        {
            long ts = nowMs ?? NowMs();
            var bj = DateTimeOffset.FromUnixTimeMilliseconds(ts).ToOffset(TimeSpan.FromHours(8));
            int dayNum = bj.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)bj.DayOfWeek;
            var thursday = new DateTime(bj.Year, bj.Month, bj.Day, 0, 0, 0, DateTimeKind.Utc).AddDays(4 - dayNum);
            var yearStart = new DateTime(thursday.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            int weekNo = (int)Math.Ceiling((((thursday - yearStart).TotalDays) + 1.0) / 7.0);
            return $"{thursday.Year}-W{weekNo:D2}";
        }

        public static CatchupStateData EnsureState(SaveData raw, long? nowMs = null)
        {
            if (raw == null) return new CatchupStateData();
            long ts = nowMs ?? NowMs();
            if (raw.Catchup == null)
            {
                raw.Catchup = new CatchupStateData { FirstSeenMs = ts };
            }
            if (raw.Catchup.FirstSeenMs <= 0)
            {
                raw.Catchup.FirstSeenMs = ts;
            }
            string today = BeijingTodayKey(ts);
            if (!string.Equals(raw.Catchup.AssistDate, today, StringComparison.Ordinal))
            {
                raw.Catchup.AssistDate = today;
                raw.Catchup.AssistFreeUsed = 0;
                raw.Catchup.AssistAdUsed = 0;
            }
            return raw.Catchup;
        }

        public static int CountNormalStagesCleared(SaveData raw, BalanceDatabase db = null)
        {
            if (raw?.Stars == null) return 0;
            string suffix = (db ?? BalanceDatabase.Instance)?.Root?.EliteMode?.IdSuffix ?? "_elite";
            int count = 0;
            foreach (var kv in raw.Stars)
            {
                if (kv.Value > 0 && !string.IsNullOrEmpty(kv.Key) && !kv.Key.EndsWith(suffix, StringComparison.Ordinal))
                    count++;
            }
            return count;
        }

        public static bool IsCatchupActive(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
        {
            if (KillSwitch || raw == null) return false;
            long ts = nowMs ?? NowMs();
            var st = EnsureState(raw, ts);
            if (st.Graduated) return false;
            long ageMs = Math.Max(0L, ts - st.FirstSeenMs);
            if (ageMs >= MaxAccountAgeDays * DayMs) return false;
            return CountNormalStagesCleared(raw, db) < GraduateNormalStages;
        }

        public static int DaysLeft(SaveData raw, long? nowMs = null)
        {
            if (raw == null) return 0;
            long ts = nowMs ?? NowMs();
            var st = EnsureState(raw, ts);
            if (st.Graduated) return 0;
            long endMs = st.FirstSeenMs + MaxAccountAgeDays * DayMs;
            if (ts >= endMs) return 0;
            return Math.Min(MaxAccountAgeDays, Math.Max(1, (int)Math.Ceiling((endMs - ts) / (double)DayMs)));
        }

        public static int StagesToGraduate(SaveData raw, BalanceDatabase db = null)
        {
            return Math.Max(0, GraduateNormalStages - CountNormalStagesCleared(raw, db));
        }

        /// <summary>检测是否达到毕业条件（满 48 关或满 14 天），达到则落盘标记 Graduated = true。</summary>
        public static bool CheckAndMarkGraduation(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
        {
            if (raw == null) return false;
            long ts = nowMs ?? NowMs();
            var st = EnsureState(raw, ts);
            if (st.Graduated) return false;
            bool stageReached = CountNormalStagesCleared(raw, db) >= GraduateNormalStages;
            bool ageExpired = Math.Max(0L, ts - st.FirstSeenMs) >= MaxAccountAgeDays * DayMs;
            if (stageReached || ageExpired)
            {
                st.Graduated = true;
                return true;
            }
            return false;
        }

        public static bool CanClaimGraduationReward(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
        {
            if (raw == null) return false;
            CheckAndMarkGraduation(raw, nowMs, db);
            var st = EnsureState(raw, nowMs);
            return st.Graduated && !st.GraduationClaimed;
        }

        public static double RewardMultiplier(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
            => IsCatchupActive(raw, nowMs, db) ? RewardBonusMult : 1.0;

        public static double StaminaRegenScale(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
            => IsCatchupActive(raw, nowMs, db) ? StaminaRegenTimeScale : 1.0;

        public static int BonusDailyRealmRunsFor(SaveData raw, long? nowMs = null, BalanceDatabase db = null)
            => IsCatchupActive(raw, nowMs, db) ? BonusDailyRealmRuns : 0;

        // ── 7 日新秀追赶目标评估 ──

        public static CatchupGoalProgress EvaluateGoal(PlayerData pd, int goalIdx)
        {
            if (pd == null || goalIdx < 0 || goalIdx >= NewbieGoals.Length) return null;
            var def = NewbieGoals[goalIdx];
            var raw = pd.Raw;
            var st = EnsureState(raw);
            int cur = 0;
            switch (goalIdx)
            {
                case 0:
                    cur = pd.NormalStagesClearedCount();
                    break;
                case 1:
                    foreach (var kv in raw.OwnedPets)
                        if (kv.Value != null && kv.Value.Level > cur) cur = kv.Value.Level;
                    break;
                case 2:
                    cur = pd.CodexCount;
                    break;
                case 3:
                    cur = pd.NormalStagesClearedCount();
                    break;
                case 4:
                    cur = (raw.Daily.RealmRuns > 0 || pd.NormalStagesClearedCount() >= 24) ? 1 : 0;
                    break;
                case 5:
                    cur = Math.Max(raw.Tower.BestFloor, raw.Tower.RunReachedFloor);
                    break;
                case 6:
                    cur = pd.CurrentTeamPower();
                    break;
            }
            bool claimed = (st.GoalClaimedMask & (1 << goalIdx)) != 0;
            return new CatchupGoalProgress
            {
                Def = def,
                Current = cur,
                Target = def.Target,
                Reached = cur >= def.Target,
                Claimed = claimed,
            };
        }

        public static List<CatchupGoalProgress> EvaluateAllGoals(PlayerData pd)
        {
            var list = new List<CatchupGoalProgress>(NewbieGoals.Length);
            for (int i = 0; i < NewbieGoals.Length; i++)
                list.Add(EvaluateGoal(pd, i));
            return list;
        }

        public static int CountClaimableGoals(PlayerData pd)
        {
            if (pd == null) return 0;
            int cnt = 0;
            for (int i = 0; i < NewbieGoals.Length; i++)
            {
                var p = EvaluateGoal(pd, i);
                if (p != null && p.CanClaim) cnt++;
            }
            return cnt;
        }

        public static bool HasAnyCatchupBadge(PlayerData pd, long? nowMs = null)
        {
            if (pd == null) return false;
            return CountClaimableGoals(pd) > 0 || CanClaimGraduationReward(pd.Raw, nowMs);
        }

        /// <summary>主城「新秀加速」入口仅在新秀期内或仍有未领追赶/毕业奖励时显示，毕业领完自动隐藏还老玩家洁净主页。</summary>
        public static bool ShouldShowHomeEntry(PlayerData pd, long? nowMs = null)
        {
            if (pd == null) return false;
            if (IsCatchupActive(pd.Raw, nowMs)) return true;
            if (HasAnyCatchupBadge(pd, nowMs)) return true;
            return false;
        }

        // ── 仙友助战 & 抄作业智能对照 ──

        public static int FreeAssistsRemaining(SaveData raw, long? nowMs = null)
        {
            var st = EnsureState(raw, nowMs);
            return Math.Max(0, MaxFreeAssistsPerDay - st.AssistFreeUsed);
        }

        public static int AdAssistsRemaining(SaveData raw, long? nowMs = null)
        {
            var st = EnsureState(raw, nowMs);
            return Math.Max(0, MaxAdAssistsPerDay - st.AssistAdUsed);
        }

        public static int TotalAssistsRemaining(SaveData raw, long? nowMs = null)
            => FreeAssistsRemaining(raw, nowMs) + AdAssistsRemaining(raw, nowMs);

        public static AssistPetSpec GetActiveAssist(SaveData raw, BalanceDatabase db = null)
        {
            if (raw?.Catchup == null || string.IsNullOrEmpty(raw.Catchup.ActiveAssistPetId)) return null;
            var spec = new AssistPetSpec
            {
                PetId = raw.Catchup.ActiveAssistPetId,
                Level = Math.Max(1, raw.Catchup.ActiveAssistLevel),
                Star = Math.Max(1, raw.Catchup.ActiveAssistStar),
                OwnerName = raw.Catchup.ActiveAssistOwnerName ?? "",
                OwnerId = raw.Catchup.ActiveAssistOwnerId ?? "",
            };
            return spec.IsValid(db) ? spec : null;
        }

        /// <summary>
        /// 生成单局战斗实际出战队列（融合仙友助战 + 通天塔灵力共鸣保底 Lv.30 ★2），绝不改写玩家永久 Team 或 OwnedPets！
        /// </summary>
        public static List<EffectiveBattleMember> BuildEffectiveBattleMembers(
            IReadOnlyList<string> teamIds,
            Func<string, (int level, int star)> levelStarOf,
            AssistPetSpec assist,
            bool isTower,
            BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var result = new List<EffectiveBattleMember>(5);
            var ids = teamIds != null && teamIds.Count > 0 ? teamIds : db.Root.Defaults.Team;
            int maxTeam = Math.Max(1, db.Root.Defaults.TeamSize);

            for (int i = 0; i < ids.Count && result.Count < maxTeam; i++)
            {
                var def = db.GetPet(ids[i]);
                if (def == null) continue;
                var ls = levelStarOf != null
                    ? levelStarOf(def.Id)
                    : (db.Root.Defaults.InitialPetLevel, db.Root.Defaults.InitialPetStar);
                result.Add(new EffectiveBattleMember
                {
                    Def = def,
                    Level = Math.Max(1, ls.Item1),
                    Star = Math.Max(1, ls.Item2),
                    IsAssist = false,
                    IsResonated = false,
                });
            }

            if (assist != null && assist.IsValid(db))
            {
                var assistDef = db.GetPet(assist.PetId);
                if (assistDef != null)
                {
                    var assistMember = new EffectiveBattleMember
                    {
                        Def = assistDef,
                        Level = Math.Max(1, assist.Level),
                        Star = Math.Max(1, assist.Star),
                        IsAssist = true,
                        IsResonated = false,
                    };

                    int dupIdx = -1;
                    for (int i = 0; i < result.Count; i++)
                    {
                        if (result[i].Def.Id == assistDef.Id) { dupIdx = i; break; }
                    }

                    if (dupIdx >= 0)
                    {
                        // 同种灵宠取更高练度，避免队内重复同宠
                        if (assistMember.Level > result[dupIdx].Level || assistMember.Star > result[dupIdx].Star)
                        {
                            result[dupIdx] = assistMember;
                        }
                    }
                    else if (result.Count < maxTeam)
                    {
                        result.Add(assistMember);
                    }
                    else if (result.Count > 0)
                    {
                        // 满编 5 宠时保留队长位(0)，临时替换末位(4)
                        result[result.Count - 1] = assistMember;
                    }
                }
            }

            if (isTower)
            {
                for (int i = 0; i < result.Count; i++)
                {
                    var m = result[i];
                    var (effLv, effStar) = SeasonService.ApplyResonance(m.Level, m.Star, isTower: true, out bool resonated);
                    m.Level = effLv;
                    m.Star = effStar;
                    m.IsResonated = resonated;
                }
            }

            return result;
        }

        /// <summary>抄作业智能对照：比对大佬阵容每只灵宠，标记「已拥有」或「同系可替」。</summary>
        public static LineupCopyMatch EvaluateCopyMatch(PlayerData pd, string petId, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            if (pd == null || string.IsNullOrEmpty(petId))
                return new LineupCopyMatch { Kind = LineupCopyMatchKind.Missing };
            if (pd.IsOwned(petId))
                return new LineupCopyMatch { Kind = LineupCopyMatchKind.Owned };

            var target = db.GetPet(petId);
            if (target == null)
                return new LineupCopyMatch { Kind = LineupCopyMatchKind.Missing };

            PetDef bestSub = null;
            int bestScore = -1;
            var owned = pd.OwnedPetIds;
            for (int i = 0; i < owned.Count; i++)
            {
                var p = db.GetPet(owned[i]);
                if (p == null || p.Element != target.Element) continue;
                int sc = pd.PetStar(p.Id) * 1000 + pd.PetLevel(p.Id) * 10 + p.Rarity;
                if (sc > bestScore)
                {
                    bestScore = sc;
                    bestSub = p;
                }
            }
            if (bestSub != null)
            {
                return new LineupCopyMatch
                {
                    Kind = LineupCopyMatchKind.ElementSubstitute,
                    SubstitutePetName = bestSub.Name ?? "",
                };
            }
            return new LineupCopyMatch { Kind = LineupCopyMatchKind.Missing };
        }
    }
}
