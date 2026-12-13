using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace PetTower.Backend
{
    [Serializable]
    public sealed class MatrixCrossPromoRule
    {
        public int rule_id;
        public string target_game_key;
        public string target_app_id;
        public string slot;
        public string title;
        public string subtitle;
        public string badge_text;
        public string gift_code;
        public string creative_id;
        public string campaign_id;
        public string utm_query;
        public int weight = 100;
        public int min_cleared_stage = 1;
    }

    [Serializable]
    internal sealed class MatrixRulesResponse
    {
        public bool ok = false;
        public MatrixCrossPromoRule[] rules = null;
    }

    /// <summary>
    /// 工作室 15 游矩阵远端热更互推服务（灵宠消消塔 2 · petTower）：
    /// - 直连已加微信白名单的 CloudBase HTTP 域：CloudConfig.MatrixRulesEndpoint；
    /// - 仅在微信小游戏运行态启用（抖音/快手/TapTap/华为与编辑器默认静默不展示，严防跨渠道违规）；
    /// - 严格非阻塞：5 分钟内存缓存、6 秒超时、弱网/空列表静默降级不展示，绝不打扰未过首关门槛的新手玩家。
    /// </summary>
    public static class MatrixCrossPromoService
    {
        public const string Endpoint = CloudConfig.MatrixRulesEndpoint;
        public const float CacheTtlSec = 300f;
        public const int RequestTimeoutSec = 6;

        private static readonly List<MatrixCrossPromoRule> Rules = new List<MatrixCrossPromoRule>();
        private static readonly HashSet<string> ExposedKeys = new HashSet<string>(StringComparer.Ordinal);
        private static float _lastFetchedAt = -999f;
        private static bool _inflight;

        public static event Action Updated;

        public static bool IsSupportedRuntime => PlatformService.Platform == MinigamePlatform.WeChat;
        public static int CachedRuleCount => Rules.Count;

        public static void ResetForTest()
        {
            Rules.Clear();
            ExposedKeys.Clear();
            _lastFetchedAt = -999f;
            _inflight = false;
            Updated = null;
        }

        public static void Refresh(bool force = false)
        {
            if (!IsSupportedRuntime || !PlatformService.CanUseBackend || !Application.isPlaying)
                return;
            if (_inflight) return;
            if (!force && _lastFetchedAt > 0f && Time.realtimeSinceStartup - _lastFetchedAt < CacheTtlSec)
                return;
            _inflight = true;
            if (GameCoroutineRunner.Run(FetchRoutine()) == null)
            {
                _inflight = false;
            }
        }

        private static IEnumerator FetchRoutine()
        {
            try
            {
                using (var req = new UnityWebRequest(Endpoint, "GET"))
                {
                    req.downloadHandler = new DownloadHandlerBuffer();
                    req.timeout = RequestTimeoutSec;
                    yield return req.SendWebRequest();

                    if (req.result != UnityWebRequest.Result.Success
                        || (req.responseCode > 0 && req.responseCode >= 400))
                    {
                        yield break;
                    }

                    string text = req.downloadHandler != null ? req.downloadHandler.text : null;
                    if (ApplyRulesJson(text))
                    {
                        _lastFetchedAt = Time.realtimeSinceStartup;
                        Updated?.Invoke();
                    }
                }
            }
            finally
            {
                _inflight = false;
            }
        }

        /// <summary>解析远端互推规则 JSON（过滤无效项与自推项，按权重降序排列）；异常静默返回 false。</summary>
        public static bool ApplyRulesJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;

            MatrixRulesResponse parsed;
            try
            {
                parsed = JsonConvert.DeserializeObject<MatrixRulesResponse>(json);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MatrixCrossPromo] parse error: " + ex.Message);
                return false;
            }

            if (parsed == null) return false;

            Rules.Clear();
            if (parsed.rules != null)
            {
                for (int i = 0; i < parsed.rules.Length; i++)
                {
                    var r = parsed.rules[i];
                    if (r == null) continue;
                    string appId = (r.target_app_id ?? "").Trim();
                    string gameKey = (r.target_game_key ?? "").Trim();
                    if (string.IsNullOrEmpty(appId) || string.IsNullOrEmpty(gameKey))
                        continue;
                    if (string.Equals(gameKey, CloudConfig.BaseGameKey, StringComparison.OrdinalIgnoreCase))
                        continue;
                    r.target_app_id = appId;
                    r.target_game_key = gameKey;
                    Rules.Add(r);
                }
                Rules.Sort((a, b) => b.weight.CompareTo(a.weight));
            }
            return true;
        }

        /// <summary>计算玩家真实通关进度（取主线普通关通关数与通天塔历史最高层之较大值）。</summary>
        public static int GetClearedStageProgress(PlayerData pd)
        {
            if (pd == null) return 0;
            int normalCleared = pd.NormalStagesClearedCount();
            int towerBest = pd.Raw?.Tower != null ? pd.Raw.Tower.BestFloor : 0;
            return Math.Max(normalCleared, towerBest);
        }

        /// <summary>根据玩家当前通关进度选出权重最高的一条生效互推规则（非微信端、未过首关门槛或中台关闭则返回 null）。</summary>
        public static MatrixCrossPromoRule PickActive(PlayerData pd)
        {
            if (!IsSupportedRuntime || pd == null || Rules.Count == 0) return null;
            int cleared = GetClearedStageProgress(pd);
            for (int i = 0; i < Rules.Count; i++)
            {
                var r = Rules[i];
                int gate = Math.Max(0, r.min_cleared_stage);
                if (cleared >= gate)
                    return r;
            }
            return null;
        }

        public static string BuildTargetPath(MatrixCrossPromoRule rule)
        {
            if (rule == null) return "";
            string raw = (rule.utm_query ?? "").Trim();
            if (string.IsNullOrEmpty(raw))
            {
                string slot = string.IsNullOrEmpty(rule.slot) ? "lobby_float" : rule.slot;
                return $"?utm_source=studio_matrix&utm_medium={slot}&from_game={CloudConfig.BaseGameKey}";
            }
            return raw.StartsWith("?", StringComparison.Ordinal) ? raw : "?" + raw;
        }

        public static void MarkExposed(MatrixCrossPromoRule rule)
        {
            if (rule == null) return;
            string key = (rule.target_game_key ?? "") + ":" + (rule.creative_id ?? "") + ":" + (rule.slot ?? "");
            if (!ExposedKeys.Add(key)) return;
            AnalyticsService.Instance.TrackCrossPromoExpose(rule.target_game_key, rule.slot, rule.creative_id);
        }

        public static void TriggerJump(MatrixCrossPromoRule rule, Action<bool, string> onDone = null)
        {
            if (rule == null) return;
            AnalyticsService.Instance.TrackCrossPromoClick(rule.target_game_key, rule.slot, rule.creative_id, "jump");

            string giftCode = (rule.gift_code ?? "").Trim();
            if (!string.IsNullOrEmpty(giftCode))
            {
                PlatformService.CopyToClipboard(giftCode);
            }

            string path = BuildTargetPath(rule);
            PlatformService.NavigateToMiniProgram(rule.target_app_id, path, onDone);
        }
    }
}
