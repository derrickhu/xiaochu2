using System;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public sealed class SeasonInfo
    {
        public int SeasonNumber;
        public int ThemeIndex;
        public string Name;
        public string BoostedElement;
        public string BoostedElementName;
        public int DaysLeft;
        public long StartsAtMs;
        public long EndsAtMs;
        public int ResonanceMinLevel;
        public int ResonanceMinStar;
        public double BoostedElementDmgBonus;
        public string AffixSummary;
    }

    /// <summary>
    /// 14 天主题赛季轮换 & 通天塔灵力共鸣保底服务（零人工值守、确定性北京时间周期）：
    /// - 每 14 天轮换一次五行主题赛季，当季主题元素在通天塔战斗获得 +15% 伤害加成；
    /// - 通天塔战斗中启用「灵力共鸣保底 Lv.30 ★2」：低于 Lv.30 或 ★2 的出战灵宠在局内临时共鸣抬升至保底练度，
    ///   绝不削弱高于保底的老玩家高练度灵宠，且绝不改写永久存档。
    /// </summary>
    public static class SeasonService
    {
        public const int CycleDays = 14;
        public const int ResonanceMinLevel = 30;
        public const int ResonanceMinStar = 2;
        public const double BoostedElementDmgBonus = 0.15;

        private const long DayMs = 24L * 3600L * 1000L;
        private const long CycleMs = CycleDays * DayMs;

        // 北京时间 2026-11-30 00:00:00+08:00（周一零点固定纪元）
        public static readonly long EpochMs =
            new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();

        private static readonly (string Name, string Element, string ElementName)[] Themes =
        {
            ("烈焰破甲季", "fire",  "火"),
            ("青木涌泉季", "wood",  "木"),
            ("锐金连击季", "metal", "金"),
            ("玄土御守季", "earth", "土"),
        };

        public static long? OverrideNowMs;

        public static long NowMs() => OverrideNowMs ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static SeasonInfo GetCurrentSeason(long? nowMs = null)
        {
            long ts = nowMs ?? NowMs();
            long elapsed = ts - EpochMs;
            long cycleIdx = elapsed >= 0
                ? elapsed / CycleMs
                : -(((-elapsed) + CycleMs - 1) / CycleMs);
            int themeIdx = (int)(((cycleIdx % Themes.Length) + Themes.Length) % Themes.Length);
            var th = Themes[themeIdx];

            long startMs = EpochMs + cycleIdx * CycleMs;
            long endMs = startMs + CycleMs;
            long remainMs = Math.Max(0L, endMs - ts);
            int daysLeft = Math.Max(1, (int)Math.Ceiling(remainMs / (double)DayMs));
            int seasonNum = (int)Math.Max(1L, cycleIdx + 1L);

            return new SeasonInfo
            {
                SeasonNumber = seasonNum,
                ThemeIndex = themeIdx,
                Name = th.Name,
                BoostedElement = th.Element,
                BoostedElementName = th.ElementName,
                DaysLeft = daysLeft,
                StartsAtMs = startMs,
                EndsAtMs = endMs,
                ResonanceMinLevel = ResonanceMinLevel,
                ResonanceMinStar = ResonanceMinStar,
                BoostedElementDmgBonus = BoostedElementDmgBonus,
                AffixSummary = $"{th.ElementName}系伤害+{Math.Round(BoostedElementDmgBonus * 100)}% · 共鸣保底Lv.{ResonanceMinLevel}★{ResonanceMinStar}",
            };
        }

        /// <summary>
        /// 应用通天塔灵力共鸣保底：仅抬升低于保底的灵宠，绝不削弱高练度老灵宠。
        /// </summary>
        public static (int level, int star) ApplyResonance(int level, int star, bool isTower, out bool resonated)
        {
            int safeLv = Math.Max(1, level);
            int safeStar = Math.Max(1, star);
            if (!isTower)
            {
                resonated = false;
                return (safeLv, safeStar);
            }
            int effLv = Math.Max(safeLv, ResonanceMinLevel);
            int effStar = Math.Max(safeStar, ResonanceMinStar);
            resonated = effLv > safeLv || effStar > safeStar;
            return (effLv, effStar);
        }

        public static double ElementDamageMultiplier(string element, bool isTower, long? nowMs = null)
        {
            if (!isTower || string.IsNullOrEmpty(element)) return 1.0;
            var info = GetCurrentSeason(nowMs);
            return string.Equals(info.BoostedElement, element, StringComparison.OrdinalIgnoreCase)
                ? (1.0 + BoostedElementDmgBonus)
                : 1.0;
        }
    }
}
