using System;

namespace PetTower.Data
{
    /// <summary>
    /// 体力惰性恢复服务（1:1 对齐 src/game/staminaService.ts）。
    /// </summary>
    public static class StaminaService
    {
        public static StaminaStateData EmptyStaminaState(BalanceDatabase db = null, long? nowMs = null)
        {
            db = db ?? BalanceDatabase.Instance;
            long ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            return new StaminaStateData
            {
                Value = StaminaCap(1, db),
                LastRegenMs = ts,
            };
        }

        public static int StaminaCap(int clearedChapters, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            var s = db.Root.Economy.Stamina;
            return s.BaseMax + s.PerChapterBonus * Math.Max(0, clearedChapters - 1);
        }

        public static bool SettleStamina(StaminaStateData st, int cap, BalanceDatabase db = null, long? nowMs = null, double regenScale = 1.0)
        {
            db = db ?? BalanceDatabase.Instance;
            long ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long stepMs = Math.Max(1000L, (long)Math.Round(db.Root.Economy.Stamina.RegenSeconds * 1000.0 * Math.Max(0.1, regenScale)));

            if (st.LastRegenMs <= 0 || st.LastRegenMs > ts)
            {
                st.LastRegenMs = ts;
                return true;
            }
            if (st.Value >= cap)
            {
                st.LastRegenMs = ts;
                return false;
            }
            long elapsed = ts - st.LastRegenMs;
            long gained = elapsed / stepMs;
            if (gained <= 0) return false;
            st.Value = (int)Math.Min(cap, st.Value + gained);
            st.LastRegenMs = st.Value >= cap ? ts : st.LastRegenMs + gained * stepMs;
            return true;
        }

        public static long MsToNextPoint(StaminaStateData st, int cap, BalanceDatabase db = null, long? nowMs = null, double regenScale = 1.0)
        {
            if (st.Value >= cap) return 0;
            db = db ?? BalanceDatabase.Instance;
            long ts = nowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long stepMs = Math.Max(1000L, (long)Math.Round(db.Root.Economy.Stamina.RegenSeconds * 1000.0 * Math.Max(0.1, regenScale)));
            long elapsed = Math.Max(0L, ts - st.LastRegenMs);
            return Math.Max(0L, stepMs - (elapsed % stepMs));
        }

        public static long MsToFull(StaminaStateData st, int cap, BalanceDatabase db = null, long? nowMs = null, double regenScale = 1.0)
        {
            if (st.Value >= cap) return 0;
            db = db ?? BalanceDatabase.Instance;
            long stepMs = Math.Max(1000L, (long)Math.Round(db.Root.Economy.Stamina.RegenSeconds * 1000.0 * Math.Max(0.1, regenScale)));
            int missing = Math.Max(0, cap - st.Value);
            long first = MsToNextPoint(st, cap, db, nowMs, regenScale);
            return first + Math.Max(0, missing - 1) * stepMs;
        }

        public static int StageStaminaCost(StageDef stage, bool isTower = false, bool isRealm = false, BalanceDatabase db = null)
        {
            if (isTower) return 0;
            db = db ?? BalanceDatabase.Instance;
            if (isRealm) return db.GetStageType("dailyResource").StaminaCost;
            if (stage == null) return 0;
            if (stage.Chapter <= db.Root.Economy.Stamina.FreeChapters) return 0;
            return db.GetStageType(stage.Type).StaminaCost;
        }

        public static string FormatCountdown(long ms)
        {
            long total = Math.Max(0L, (long)Math.Ceiling(ms / 1000.0));
            long h = total / 3600;
            long m = (total % 3600) / 60;
            long s = total % 60;
            if (h > 0) return $"{h} 小时 {m} 分";
            return $"{m}:{s:D2}";
        }
    }

    /// <summary>日循环日期计算与跨日重置（对齐 src/game/dailyReset.ts）。</summary>
    public static class DailyReset
    {
        public static string LocalDateKey(DateTime? dt = null)
        {
            var d = dt ?? DateTime.Now;
            return $"{d.Year:D4}-{d.Month:D2}-{d.Day:D2}";
        }

        public static bool EnsureDailyFresh(SaveData data, string today = null)
        {
            today = today ?? LocalDateKey();
            bool changed = false;
            if (data.Daily.Date != today)
            {
                data.Daily.Date = today;
                data.Daily.RealmRuns = 0;
                data.Daily.QuestProgress.Clear();
                data.Daily.QuestClaimed.Clear();
                data.Daily.AdUsage.Clear();
                data.Daily.FirstWinDate = "";
                changed = true;
            }
            if (data.Tower.ResetDate != today)
            {
                data.Tower.ResetDate = today;
                data.Tower.ResetsUsed = 0;
                changed = true;
            }
            if (data.Tower.CoinDate != today)
            {
                data.Tower.CoinDate = today;
                data.Tower.CoinBaseToday = 0;
                data.Tower.ExchangeUsed.Clear();
                changed = true;
            }
            return changed;
        }
    }
}
