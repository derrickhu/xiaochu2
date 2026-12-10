using System;
using Newtonsoft.Json;

namespace PetTower.Core
{
    /// <summary>
    /// 局内操作与性能偏好设置（持久化至账号隔离存储）：
    /// - OrbColorblindLabels：灵珠高对比五行文字色标（金/木/水/火/土/心/毒），提升色觉辅助与强光辨识度；
    /// - LowFxMode：特效省电流畅档位，精简次级爆发粒子密度与拖尾密度，确保中低端机稳锁 60fps 与低发热。
    /// </summary>
    public static class CombatPreferences
    {
        private sealed class PrefsDto
        {
            [JsonProperty("orbColorblindLabels")] public bool OrbColorblindLabels;
            [JsonProperty("lowFxMode")] public bool LowFxMode;
        }

        private static bool _loaded;
        private static bool _orbColorblindLabels;
        private static bool _lowFxMode;

        public static event Action OnChanged;

        private static string StorageKey => PlatformService.ScopedStorageKey("combat_prefs");

        public static bool OrbColorblindLabels
        {
            get { EnsureLoaded(); return _orbColorblindLabels; }
        }

        public static bool LowFxMode
        {
            get { EnsureLoaded(); return _lowFxMode; }
        }

        public static void SetOrbColorblindLabels(bool enabled)
        {
            EnsureLoaded();
            if (_orbColorblindLabels == enabled) return;
            _orbColorblindLabels = enabled;
            Save();
            OnChanged?.Invoke();
        }

        public static void SetLowFxMode(bool enabled)
        {
            EnsureLoaded();
            if (_lowFxMode == enabled) return;
            _lowFxMode = enabled;
            Save();
            OnChanged?.Invoke();
        }

        public static void ResetForTest()
        {
            _loaded = true;
            _orbColorblindLabels = false;
            _lowFxMode = false;
        }

        public static int ScaleBurstCount(int rawCount)
        {
            if (rawCount <= 1) return rawCount;
            if (!LowFxMode) return rawCount;
            return Math.Max(2, (int)Math.Round(rawCount * 0.35));
        }

        public static string OrbShortKanji(string orb)
        {
            switch (orb)
            {
                case "metal": return "金";
                case "wood": return "木";
                case "water": return "水";
                case "fire": return "火";
                case "earth": return "土";
                case "heart": return "心";
                case "poison": return "毒";
                default: return "";
            }
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            string raw = PlatformService.GetStorageSync(StorageKey);
            if (string.IsNullOrEmpty(raw)) return;
            try
            {
                var dto = JsonConvert.DeserializeObject<PrefsDto>(raw);
                if (dto != null)
                {
                    _orbColorblindLabels = dto.OrbColorblindLabels;
                    _lowFxMode = dto.LowFxMode;
                }
            }
            catch { /* ignore corrupted prefs */ }
        }

        private static void Save()
        {
            var dto = new PrefsDto
            {
                OrbColorblindLabels = _orbColorblindLabels,
                LowFxMode = _lowFxMode,
            };
            PlatformService.SetStorageSync(StorageKey, JsonConvert.SerializeObject(dto));
        }
    }
}
