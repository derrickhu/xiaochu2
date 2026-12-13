using Gp.PublishSdk;
using PetTower.Core;

namespace PetTower.Backend
{
    /// <summary>
    /// 游戏业务云配置：通用主备域名、登录、经分与旁路 GM 路径统一引用 com.gp.publish-sdk 的 PublishSdkConfig，
    /// 严禁在游戏代码内重复硬编码基建域名或端点。
    /// </summary>
    public static class CloudConfig
    {
        public const string BackendBaseUrl = PublishSdkConfig.DefaultCloudBaseOrigin;
        public const string FallbackBaseUrl = PublishSdkConfig.FallbackCloudBaseOrigin;
        public const string BaseGameKey = PlatformService.BaseGameKey; // "petTower"
        public const string PublishAuthBasePath = PublishSdkConfig.PublishAuthBasePath;
        public const string PublishAuthLoginPath = PublishSdkConfig.PublishAuthLoginPath;
        public const string BackendPathPrefix = "/petTower-api";

        public const string LoginPath = BackendPathPrefix + "/login";
        public const string PullPath = BackendPathPrefix + "/save/pull";
        public const string PushPath = BackendPathPrefix + "/save/push";
        public const string WipePath = BackendPathPrefix + "/save/wipe";
        public const string RankTowerPath = BackendPathPrefix + "/rank/tower";
        public const string RankTowerReportPath = BackendPathPrefix + "/rank/tower/report";
        public const string RankListPath = BackendPathPrefix + "/rank/list";
        public const string RankSubmitPath = BackendPathPrefix + "/rank/submit";
        public const string RankLikePath = BackendPathPrefix + "/rank/like";
        public const string RankAssistPath = BackendPathPrefix + "/rank/assist";
        public const string GameClubSessionPath = BackendPathPrefix + "/gameclub/session";
        public const string GameClubSyncPath = BackendPathPrefix + "/gameclub/sync";
        public const string HealthPath = BackendPathPrefix + "/health";

        public const string AnalyticsIngestPath = PublishSdkConfig.AnalyticsIngestPath;
        public const string AnalyticsEndpoint = BackendBaseUrl + AnalyticsIngestPath;

        public const string ManageConfigPath = PublishSdkConfig.ManageConfigPath;
        public const string ManageClaimCodePath = PublishSdkConfig.ManageClaimCodePath;
        public const int ManageTimeoutMs = PublishSdkConfig.DefaultManageTimeoutMs;

        public const string MatrixRulesPath = "/game-analysis/api/client/matrix-rules";
        public const string MatrixRulesEndpoint = BackendBaseUrl + MatrixRulesPath + "?source_game=" + BaseGameKey;

        public const string RankEntrySeenKey = "xc2.rank.entrySeen";
        public const string HostProfileKey = "xc2.rank.hostProfile";
        public const string SubscribeAskDayKey = "subscribe_ask_day";

        public const int BackendRequestTimeoutMs = PublishSdkConfig.DefaultRequestTimeoutMs;
        public const int CloudSyncSchemaVersion = 1;

        public const int StartupTimeoutMs = 6000;
        public const int DebounceMs = 1500;
        public const int BaseDelayMs = 1500;
        public const int MaxBackoffMs = 30000;
        public const int MaxFailCount = 5;
        public const int RetryIntervalMs = 60000;
        public const int LogThreshold = 3;

        public static string TokenKey => PlatformService.ScopedStorageKey("token");
        public static string AnonIdKey => PlatformService.ScopedStorageKey("anon_id");
        public static string SaveKey => PlatformService.ScopedStorageKey("save_v2");
        public static string SaveBackupKey => PlatformService.ScopedStorageKey("save_v2_bak");
        public static string LegacySaveKey => PlatformService.ScopedStorageKey("save_v1");
        public static string CloudMetaKey => PlatformService.ScopedStorageKey("cloud_meta");
        public static string PendingForceWipeKey => PlatformService.ScopedStorageKey("pending_force_wipe");
        public static string RankListCacheKey => PlatformService.ScopedStorageKey("rank_list");
        public static string RankSnapKey => PlatformService.ScopedStorageKey("rank_snap");
        public static string RankBoardCacheKey(string board, string scope = "global")
        {
            string s = string.IsNullOrEmpty(scope) || scope == "global" ? "" : $"_{scope}";
            return PlatformService.ScopedStorageKey($"rank_board_{board}{s}");
        }
        public static string ManageIdentityKey => PlatformService.ScopedStorageKey("manage_identity");

        public static readonly string[] DevLegacySaveKeys = { "xiaochu2_save_v2", "xiaochu2_save_v1" };

        public static string[] CloudSyncAllowlist => new[] { SaveKey };
    }
}
