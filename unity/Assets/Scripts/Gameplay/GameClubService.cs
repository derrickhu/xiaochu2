using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public enum ClubMetric
    {
        Join,
        TotalLikes,
        TotalComments,
        DayLikes,
        DayComments,
        DayPosts,
    }

    public enum ClubRewardKind
    {
        Lingyu,
        Tickets,
        Coins,
        Exp,
        Stamina,
        UniversalShards,
    }

    public sealed class ClubRewardItem
    {
        public ClubRewardKind Kind;
        public int Count;

        public ClubRewardItem(ClubRewardKind kind, int count)
        {
            Kind = kind;
            Count = count;
        }

        public string DisplayName
        {
            get
            {
                switch (Kind)
                {
                    case ClubRewardKind.Lingyu: return "灵玉";
                    case ClubRewardKind.Tickets: return "召唤券";
                    case ClubRewardKind.Coins: return "灵宠币";
                    case ClubRewardKind.Exp: return "经验";
                    case ClubRewardKind.Stamina: return "体力";
                    case ClubRewardKind.UniversalShards: return "万能碎片";
                    default: return "奖励";
                }
            }
        }

        public string IconPath
        {
            get
            {
                switch (Kind)
                {
                    case ClubRewardKind.Lingyu: return "images/ui/icon/currency_lingyu.png";
                    case ClubRewardKind.Tickets: return "images/ui/icon/currency_ticket.png";
                    case ClubRewardKind.Coins: return "images/ui/icon/currency_coin.png";
                    case ClubRewardKind.Exp: return "images/ui/icon/currency_exp.png";
                    case ClubRewardKind.Stamina: return "images/ui/icon/currency_stamina.png";
                    case ClubRewardKind.UniversalShards: return "images/ui/icon/currency_shard.png";
                    default: return "images/ui/icon/currency_lingyu.png";
                }
            }
        }
    }

    public sealed class ClubTaskDef
    {
        public int Id;
        public string Name;
        public ClubMetric Metric;
        public int Need;
        public bool Daily;
        public int PreId;
        public ClubRewardItem[] Rewards;
    }

    public enum ClubWxErrKind
    {
        None,
        PrivacyNotDeclared,
        PrivacyNotAgreed,
        ScopeDenied,
        Other,
    }

    /// <summary>
    /// 微信游戏圈标准福利任务与错误分类引擎（1:1 对齐工作室 code_2 标准闭环）：
    /// - 全部 10 项任务严格对齐 wx.getGameClubData 官方可查字段（type 1 入圈 / 4 当日点赞 / 5 当日评论 / 6 当日发帖）；
    /// - 初始开放入圈、累计点赞1次、累计评论1次；后续档位与每日日常均由前置任务链式解锁；
    /// - 完整区分微信后台隐私未声明（errno 112）、用户未同意隐私（errno 104）、scope.gameClubData 拒权与网络错误。
    /// </summary>
    public static class GameClubService
    {
        public static readonly ClubTaskDef[] Tasks =
        {
            new ClubTaskDef
            {
                Id = 0, Name = "加入微信游戏圈", Metric = ClubMetric.Join, Need = 1, Daily = false, PreId = -1,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Lingyu, 180),
                    new ClubRewardItem(ClubRewardKind.Tickets, 2),
                    new ClubRewardItem(ClubRewardKind.Coins, 1500),
                },
            },
            new ClubTaskDef
            {
                Id = 1, Name = "累计点赞帖子 1 次", Metric = ClubMetric.TotalLikes, Need = 1, Daily = false, PreId = -1,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Tickets, 1),
                    new ClubRewardItem(ClubRewardKind.Exp, 600),
                    new ClubRewardItem(ClubRewardKind.Stamina, 20),
                },
            },
            new ClubTaskDef
            {
                Id = 2, Name = "累计评论帖子 1 次", Metric = ClubMetric.TotalComments, Need = 1, Daily = false, PreId = -1,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Tickets, 1),
                    new ClubRewardItem(ClubRewardKind.Coins, 1200),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 3),
                },
            },
            new ClubTaskDef
            {
                Id = 3, Name = "累计点赞帖子 3 次", Metric = ClubMetric.TotalLikes, Need = 3, Daily = false, PreId = 1,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Lingyu, 100),
                    new ClubRewardItem(ClubRewardKind.Exp, 1000),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 3),
                },
            },
            new ClubTaskDef
            {
                Id = 4, Name = "累计点赞帖子 5 次", Metric = ClubMetric.TotalLikes, Need = 5, Daily = false, PreId = 3,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Tickets, 2),
                    new ClubRewardItem(ClubRewardKind.Lingyu, 150),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 5),
                },
            },
            new ClubTaskDef
            {
                Id = 5, Name = "累计评论帖子 3 次", Metric = ClubMetric.TotalComments, Need = 3, Daily = false, PreId = 2,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Lingyu, 120),
                    new ClubRewardItem(ClubRewardKind.Coins, 2000),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 4),
                },
            },
            new ClubTaskDef
            {
                Id = 6, Name = "累计评论帖子 5 次", Metric = ClubMetric.TotalComments, Need = 5, Daily = false, PreId = 5,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Tickets, 3),
                    new ClubRewardItem(ClubRewardKind.Lingyu, 200),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 8),
                },
            },
            new ClubTaskDef
            {
                Id = 7, Name = "今日点赞帖子 1 次", Metric = ClubMetric.DayLikes, Need = 1, Daily = true, PreId = 0,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Stamina, 20),
                    new ClubRewardItem(ClubRewardKind.Lingyu, 30),
                    new ClubRewardItem(ClubRewardKind.Exp, 300),
                },
            },
            new ClubTaskDef
            {
                Id = 8, Name = "今日评论帖子 1 次", Metric = ClubMetric.DayComments, Need = 1, Daily = true, PreId = 0,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Stamina, 20),
                    new ClubRewardItem(ClubRewardKind.Lingyu, 40),
                    new ClubRewardItem(ClubRewardKind.Coins, 600),
                },
            },
            new ClubTaskDef
            {
                Id = 9, Name = "今日发表帖子 1 次", Metric = ClubMetric.DayPosts, Need = 1, Daily = true, PreId = 0,
                Rewards = new[]
                {
                    new ClubRewardItem(ClubRewardKind.Tickets, 1),
                    new ClubRewardItem(ClubRewardKind.Lingyu, 60),
                    new ClubRewardItem(ClubRewardKind.UniversalShards, 2),
                },
            },
        };

        public static GameClubStateData EnsureState(SaveData save)
        {
            if (save == null) return new GameClubStateData();
            if (save.GameClub == null) save.GameClub = new GameClubStateData();
            return save.GameClub;
        }

        public static void EnsureDay(SaveData save, string todayKey)
        {
            var gc = EnsureState(save);
            string day = string.IsNullOrEmpty(todayKey) ? DailyReset.LocalDateKey() : todayKey;
            if (gc.SyncDate == day) return;
            gc.SyncDate = day;
            gc.DayLikes = 0;
            gc.DayComments = 0;
            gc.DayPosts = 0;
            gc.DailyClaimedMask = 0;
        }

        public static bool SyncData(SaveData save, string todayKey, bool joined, int dayLikes, int dayComments, int dayPosts)
        {
            var gc = EnsureState(save);
            EnsureDay(save, todayKey);
            bool changed = false;
            if ((joined || dayLikes > 0 || dayComments > 0 || dayPosts > 0) && !gc.Joined)
            {
                gc.Joined = true;
                changed = true;
            }
            if (dayLikes > gc.DayLikes)
            {
                gc.TotalLikes += dayLikes - gc.DayLikes;
                gc.DayLikes = dayLikes;
                changed = true;
            }
            if (dayComments > gc.DayComments)
            {
                gc.TotalComments += dayComments - gc.DayComments;
                gc.DayComments = dayComments;
                changed = true;
            }
            if (dayPosts > gc.DayPosts)
            {
                gc.TotalPosts += dayPosts - gc.DayPosts;
                gc.DayPosts = dayPosts;
                changed = true;
            }
            return changed;
        }

        /// <summary>仅限编辑器与微信开发者工具调试验收：模拟一次游戏圈真实数据返回（加圈 + 当日点赞/评论/发帖各 +1）。</summary>
        public static void SimulateStep(SaveData save, string todayKey)
        {
            var gc = EnsureState(save);
            EnsureDay(save, todayKey);
            SyncData(save, todayKey, true, gc.DayLikes + 1, gc.DayComments + 1, gc.DayPosts + 1);
        }

        public static bool IsOnceTaken(SaveData save, int id)
        {
            var gc = EnsureState(save);
            return (gc.OnceClaimedMask & (1 << id)) != 0;
        }

        public static bool IsTaskTaken(SaveData save, string todayKey, int idx)
        {
            if (idx < 0 || idx >= Tasks.Length) return false;
            EnsureDay(save, todayKey);
            var gc = EnsureState(save);
            var t = Tasks[idx];
            return t.Daily ? (gc.DailyClaimedMask & (1 << t.Id)) != 0 : IsOnceTaken(save, t.Id);
        }

        public static bool IsTaskUnlocked(SaveData save, int idx)
        {
            if (idx < 0 || idx >= Tasks.Length) return false;
            var t = Tasks[idx];
            return t.PreId < 0 || IsOnceTaken(save, t.PreId);
        }

        public static int GetTaskValue(SaveData save, string todayKey, int idx)
        {
            if (idx < 0 || idx >= Tasks.Length) return 0;
            EnsureDay(save, todayKey);
            var gc = EnsureState(save);
            switch (Tasks[idx].Metric)
            {
                case ClubMetric.Join: return gc.Joined ? 1 : 0;
                case ClubMetric.TotalLikes: return gc.TotalLikes;
                case ClubMetric.TotalComments: return gc.TotalComments;
                case ClubMetric.DayLikes: return gc.DayLikes;
                case ClubMetric.DayComments: return gc.DayComments;
                case ClubMetric.DayPosts: return gc.DayPosts;
                default: return 0;
            }
        }

        public static bool CanClaimTask(SaveData save, string todayKey, int idx)
        {
            return idx >= 0
                && idx < Tasks.Length
                && IsTaskUnlocked(save, idx)
                && !IsTaskTaken(save, todayKey, idx)
                && GetTaskValue(save, todayKey, idx) >= Tasks[idx].Need;
        }

        public static List<ClubRewardItem> ClaimTask(SaveData save, string todayKey, int idx)
        {
            if (!CanClaimTask(save, todayKey, idx)) return null;
            var gc = EnsureState(save);
            var t = Tasks[idx];
            if (t.Daily) gc.DailyClaimedMask |= 1 << t.Id;
            else gc.OnceClaimedMask |= 1 << t.Id;

            var got = new List<ClubRewardItem>(t.Rewards.Length);
            for (int i = 0; i < t.Rewards.Length; i++)
            {
                var r = t.Rewards[i];
                ApplyReward(save, r);
                got.Add(r);
            }
            return got;
        }

        private static void ApplyReward(SaveData save, ClubRewardItem r)
        {
            if (save == null || r == null || r.Count <= 0) return;
            switch (r.Kind)
            {
                case ClubRewardKind.Lingyu:
                    save.Lingyu += r.Count;
                    break;
                case ClubRewardKind.Tickets:
                    save.Tickets += r.Count;
                    break;
                case ClubRewardKind.Coins:
                    save.Coins += r.Count;
                    break;
                case ClubRewardKind.Exp:
                    save.Exp += r.Count;
                    break;
                case ClubRewardKind.Stamina:
                    if (save.Stamina == null) save.Stamina = new StaminaStateData();
                    save.Stamina.Value += r.Count;
                    break;
                case ClubRewardKind.UniversalShards:
                    save.UniversalShards += r.Count;
                    break;
            }
        }

        public static int ClaimableCount(SaveData save, string todayKey)
        {
            EnsureDay(save, todayKey);
            int n = 0;
            for (int i = 0; i < Tasks.Length; i++)
            {
                if (CanClaimTask(save, todayKey, i)) n++;
            }
            return n;
        }

        public static bool HasBadge(SaveData save, string todayKey)
        {
            var gc = EnsureState(save);
            return ClaimableCount(save, todayKey) > 0 || (!gc.Joined && !gc.Seen);
        }

        // ═══════════ 微信游戏圈错误分类器（1:1 复刻 code_2：严格区分 errno 112 / errno 104 / scope 拒权） ═══════════

        public static ClubWxErrKind ClassifyWxError(string errMsg)
        {
            if (string.IsNullOrEmpty(errMsg)) return ClubWxErrKind.None;
            if (HasErrCode(errMsg, "112")
                || ContainsCI(errMsg, "privacy agreement")
                || ContainsCI(errMsg, "not declared in the privacy")
                || ContainsCI(errMsg, "no privacy api permission")
                || ContainsCI(errMsg, "announce your privacy usage"))
            {
                return ClubWxErrKind.PrivacyNotDeclared;
            }

            if (HasErrCode(errMsg, "104")
                || ContainsCI(errMsg, "privacy permission is not authorized")
                || (ContainsCI(errMsg, "privacy")
                    && (ContainsCI(errMsg, "not authorized") || ContainsCI(errMsg, "disagree")
                        || ContainsCI(errMsg, "deny") || ContainsCI(errMsg, "denied")
                        || ContainsCI(errMsg, "cancel"))))
            {
                return ClubWxErrKind.PrivacyNotAgreed;
            }

            if (ContainsCI(errMsg, "auth deny")
                || ContainsCI(errMsg, "auth denied")
                || ContainsCI(errMsg, "authorize:fail")
                || ContainsCI(errMsg, "scope.gameClubData"))
            {
                return ClubWxErrKind.ScopeDenied;
            }

            return ClubWxErrKind.Other;
        }

        public static string FormatWxUserError(ClubWxErrKind kind, string rawErr)
        {
            switch (kind)
            {
                case ClubWxErrKind.PrivacyNotDeclared:
                    return "微信后台隐私保护指引未声明游戏圈信息或审核未生效";
                case ClubWxErrKind.PrivacyNotAgreed:
                    return "请先同意微信隐私保护指引后再领奖";
                case ClubWxErrKind.ScopeDenied:
                    return "请在微信设置中打开游戏圈数据权限后领奖";
                default:
                    string brief = ShortWxErr(rawErr);
                    return string.IsNullOrEmpty(brief)
                        ? "获取游戏圈数据失败，请稍后重试"
                        : $"获取游戏圈数据失败（{brief}）";
            }
        }

        public static string ShortWxErr(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text.Replace("\r", " ").Replace("\n", " ").Trim();
            int colon = s.IndexOf(":fail", StringComparison.OrdinalIgnoreCase);
            if (colon >= 0 && colon + 5 < s.Length)
                s = s.Substring(colon + 5).Trim();
            if (s.Length > 42) s = s.Substring(0, 42) + "…";
            return s;
        }

        private static bool ContainsCI(string src, string sub)
        {
            return !string.IsNullOrEmpty(src)
                && !string.IsNullOrEmpty(sub)
                && src.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasErrCode(string src, string code)
        {
            if (string.IsNullOrEmpty(src) || string.IsNullOrEmpty(code)) return false;
            int idx = 0;
            while ((idx = src.IndexOf(code, idx, StringComparison.Ordinal)) >= 0)
            {
                bool leftOk = idx == 0 || !char.IsDigit(src[idx - 1]);
                int end = idx + code.Length;
                bool rightOk = end >= src.Length || !char.IsDigit(src[end]);
                if (leftOk && rightOk) return true;
                idx = end;
            }
            return false;
        }
    }
}
