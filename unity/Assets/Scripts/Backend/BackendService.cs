using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PetTower.Core;
using UnityEngine;

namespace PetTower.Backend
{
    public sealed class BackendPullResult
    {
        [JsonProperty("userId")] public string UserId;
        [JsonProperty("platform")] public string Platform;
        [JsonProperty("exists")] public bool Exists;
        [JsonProperty("schemaVersion")] public int SchemaVersion;
        [JsonProperty("updatedAt")] public long UpdatedAt;
        [JsonProperty("payload")] public Dictionary<string, string> Payload;
        [JsonProperty("payloadKeys")] public List<string> PayloadKeys;
        [JsonProperty("clientFingerprint")] public string ClientFingerprint;
    }

    public sealed class BackendRankProfile
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("avatarUrl")] public string AvatarUrl;
    }

    public sealed class BackendPushPayload
    {
        [JsonProperty("schemaVersion")] public int SchemaVersion;
        [JsonProperty("updatedAt")] public long UpdatedAt;
        [JsonProperty("baseRemoteUpdatedAt")] public long BaseRemoteUpdatedAt;
        [JsonProperty("clientFingerprint")] public string ClientFingerprint;
        [JsonProperty("payload")] public Dictionary<string, string> Payload;
        [JsonProperty("rankProfile", NullValueHandling = NullValueHandling.Ignore)] public BackendRankProfile RankProfile;
        [JsonProperty("force", DefaultValueHandling = DefaultValueHandling.Ignore)] public bool Force;
    }

    public sealed class BackendPushResult
    {
        [JsonProperty("userId")] public string UserId;
        [JsonProperty("updatedAt")] public long UpdatedAt;
        [JsonProperty("savedAt")] public long SavedAt;
        [JsonProperty("mode")] public string Mode;
        [JsonProperty("sizeBytes")] public int SizeBytes;
    }

    public sealed class BackendWipeResult
    {
        [JsonProperty("wiped")] public bool Wiped;
        [JsonProperty("userId")] public string UserId;
        [JsonProperty("platform")] public string Platform;
        [JsonProperty("deletedSaveDocs")] public int DeletedSaveDocs;
        [JsonProperty("removedRank")] public bool RemovedRank;
        [JsonProperty("wipedAt")] public long WipedAt;
    }

    public sealed class BackendTowerRankRow
    {
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("name")] public string Name;
        [JsonProperty("floor")] public int Floor;
        [JsonProperty("avatarUrl")] public string AvatarUrl;
        [JsonProperty("isSelf")] public bool IsSelf;
    }

    public sealed class BackendTowerRankListResult
    {
        [JsonProperty("items")] public List<BackendTowerRankRow> Items;
        [JsonProperty("self")] public BackendTowerRankRow Self;
    }

    public sealed class BackendMultiRankRow
    {
        [JsonProperty("userId")] public string UserId = "";
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("name")] public string Name = "";
        [JsonProperty("avatarUrl")] public string AvatarUrl = "";
        [JsonProperty("towerFloor")] public int TowerFloor;
        [JsonProperty("stageCleared")] public int StageCleared;
        [JsonProperty("stageStars")] public int StageStars;
        [JsonProperty("maxStageLabel")] public string MaxStageLabel = "";
        [JsonProperty("power")] public int Power;
        [JsonProperty("codexCount")] public int CodexCount;
        [JsonProperty("codexStars")] public int CodexStars;
        [JsonProperty("leaderPetId")] public string LeaderPetId = "";
        [JsonProperty("teamIds")] public List<string> TeamIds = new List<string>();
        [JsonProperty("teamLevels")] public List<int> TeamLevels = new List<int>();
        [JsonProperty("teamStars")] public List<int> TeamStars = new List<int>();
        [JsonProperty("likes")] public int Likes;
        [JsonProperty("assistCount")] public int AssistCount;
        [JsonProperty("cohortId")] public int CohortId;
        [JsonProperty("divisionTier")] public int DivisionTier;
        [JsonProperty("weeklyDelta")] public int WeeklyDelta;
        [JsonProperty("isSelf")] public bool IsSelf;
    }

    public sealed class BackendMultiRankListResult
    {
        [JsonProperty("board")] public string Board = "tower";
        [JsonProperty("scope")] public string Scope = "global";
        [JsonProperty("top")] public List<BackendMultiRankRow> Top = new List<BackendMultiRankRow>();
        [JsonProperty("self")] public BackendMultiRankRow Self;
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("total")] public int Total;
        [JsonProperty("myLikes")] public int MyLikes;
        [JsonProperty("likedToday")] public List<string> LikedToday = new List<string>();
        [JsonProperty("assistedToday")] public List<string> AssistedToday = new List<string>();
        [JsonProperty("myTier")] public int MyTier;
        [JsonProperty("viewTier")] public int ViewTier;
        [JsonProperty("divisionName")] public string DivisionName = "";
        [JsonProperty("myDivisionName")] public string MyDivisionName = "";
        [JsonProperty("nextTierPower")] public int NextTierPower;
        [JsonProperty("tierMinPower")] public int TierMinPower;
        [JsonProperty("tierMaxPower")] public int TierMaxPower;
        [JsonProperty("cohortId")] public int CohortId;
        [JsonProperty("cohortDaysLeft")] public int CohortDaysLeft;
        [JsonProperty("isLegacyAccount")] public bool IsLegacyAccount;
        [JsonProperty("weekKey")] public string WeekKey = "";
        [JsonProperty("weeklyTier")] public int WeeklyTier;
        [JsonProperty("weeklyBracket")] public int WeeklyBracket;
        [JsonProperty("weekEndsAtMs")] public long WeekEndsAtMs;
    }

    public sealed class BackendAssistPetSnapshot
    {
        [JsonProperty("petId")] public string PetId = "";
        [JsonProperty("level")] public int Level = 1;
        [JsonProperty("star")] public int Star = 1;
        [JsonProperty("ownerId")] public string OwnerId = "";
        [JsonProperty("ownerName")] public string OwnerName = "";
    }

    public sealed class BackendRankAssistResult
    {
        [JsonProperty("ok")] public bool Ok;
        [JsonProperty("assistCount")] public int AssistCount;
        [JsonProperty("usedToday")] public int UsedToday;
        [JsonProperty("maxDaily")] public int MaxDaily;
        [JsonProperty("remainingToday")] public int RemainingToday;
        [JsonProperty("selfBlocked")] public bool SelfBlocked;
        [JsonProperty("limitReached")] public bool LimitReached;
        [JsonProperty("skipped")] public string Skipped = "";
        [JsonProperty("petSnapshot")] public BackendAssistPetSnapshot PetSnapshot;
    }

    public sealed class BackendRankLikeResult
    {
        [JsonProperty("ok")] public bool Ok;
        [JsonProperty("likes")] public int Likes;
        [JsonProperty("alreadyLiked")] public bool AlreadyLiked;
        [JsonProperty("selfBlocked")] public bool SelfBlocked;
        [JsonProperty("skipped")] public string Skipped = "";
    }

    public sealed class BackendGameClubSyncResult
    {
        [JsonProperty("joined")] public bool Joined;
        [JsonProperty("joinTime")] public long JoinTime;
        [JsonProperty("dayLikes")] public int DayLikes;
        [JsonProperty("dayComments")] public int DayComments;
        [JsonProperty("dayPosts")] public int DayPosts;
        [JsonProperty("dataCount")] public int DataCount;
    }

    public sealed class StoredToken
    {
        [JsonProperty("token")] public string Token;
        [JsonProperty("userId")] public string UserId;
        [JsonProperty("openId")] public string OpenId;
        [JsonProperty("unionId")] public string UnionId;
        [JsonProperty("platform")] public string Platform;
        [JsonProperty("gameKey")] public string GameKey;
        [JsonProperty("authSource")] public string AuthSource;
        [JsonProperty("expiresAt")] public long ExpiresAt;
    }

    public sealed class EnsureTokenResult
    {
        public string Token;
        public string UserId;
        public string OpenId;
        public string UnionId;
        public string Platform;
        public string AuthSource;
        public long ExpiresAt;
        public string PreviousUserId;
        public bool IdentityChanged;
    }

    public sealed class BackendException : Exception
    {
        public int Status { get; }
        public string Code { get; }
        public new JToken Data { get; }

        public BackendException(int status, string code, string message, JToken data = null)
            : base(message)
        {
            Status = status;
            Code = code;
            Data = data;
        }
    }

    /// <summary>
    /// 统一发行登录（publish_sdk / publish-auth）+ 线上 petTower-api 云存档与云榜客户端：
    /// 1. 微信 / 抖音 / 快手 / 匿名走新 publish_sdk（POST /publish-auth/v1/auth/login，复用原 game_key = "petTower"），
    ///    拿到同一 user_id（wx:&lt;openid&gt; / dy:&lt;openid&gt; / ks:&lt;openid&gt;）+ union_id + JWT，精准命中旧版线上云存档；
    /// 2. TapTap / 华为暂沿用 /petTower-api/login（待 publish-auth 扩展对应渠道），五端全兼容；
    /// 3. 主备双域容灾（*.service.tcloudbase.com -&gt; 仅 status==0 回退 *.ap-shanghai.app.tcloudbase.com）；
    /// 4. 换号检测同时读取旧版 petTower_token，保证现网老玩家原地升级至 Unity 版时不触发误清档。
    /// </summary>
    public sealed class BackendService
    {
        public static readonly BackendService Instance = new BackendService();

        private StoredToken _stored;
        private Task<StoredToken> _loginInflight;
        private readonly CloudBaseHttpClient _http = new CloudBaseHttpClient(
            CloudConfig.BackendBaseUrl,
            CloudConfig.FallbackBaseUrl,
            new PlatformHttpTransportBridge());
        private bool _publishSdkInited;

        private sealed class PlatformStorageBridge : IPublishStorage
        {
            public static readonly PlatformStorageBridge Shared = new PlatformStorageBridge();
            public string GetString(string key) => PlatformService.GetStorageSync(key);
            public void SetString(string key, string value) => PlatformService.SetStorageSync(key, value);
            public void Remove(string key) => PlatformService.RemoveStorageSync(key);
        }

        private sealed class PlatformHttpTransportBridge : IPublishHttpTransport
        {
            public async Task<PublishHttpResponse> PostJsonAsync(
                string url,
                string jsonBody,
                Dictionary<string, string> headers = null,
                int timeoutMs = PublishSdkConfig.DefaultRequestTimeoutMs)
            {
                var resp = await PlatformService.PostJsonAsync(url, jsonBody, headers, timeoutMs);
                return new PublishHttpResponse
                {
                    StatusCode = resp != null ? resp.StatusCode : 0,
                    RawText = resp != null ? resp.RawText : "",
                    Error = resp != null ? resp.Error : "null_response",
                };
            }
        }

        public CloudBaseHttpClient HttpClient => _http;
        public static IPublishStorage SharedStorage => PlatformStorageBridge.Shared;
        public bool Available => PlatformService.CanUseBackend;
        public string UserId => _stored?.UserId ?? "";
        public string OpenId => _stored?.OpenId ?? "";
        public string UnionId => _stored?.UnionId ?? "";
        public bool UnionReady => !string.IsNullOrEmpty(UnionId);
        public string AuthSource => _stored?.AuthSource ?? "";
        public string ActiveBaseUrl => _http.ActiveOrigin;

        public void InitPublishSdk()
        {
            if (_publishSdkInited) return;
            _publishSdkInited = true;
            PublishAuthClient.Init(
                CloudConfig.BaseGameKey,
                CloudConfig.BackendBaseUrl + CloudConfig.PublishAuthBasePath,
                Math.Max(3, CloudConfig.BackendRequestTimeoutMs / 1000),
                PlatformStorageBridge.Shared);
        }

        public void ResetForTest()
        {
            _stored = null;
            _loginInflight = null;
            _http.ResetActiveOrigin();
            _publishSdkInited = false;
            PublishAuthClient.ResetForTest();
        }

        public async Task<EnsureTokenResult> EnsureTokenAsync(bool refreshIdentity = false)
        {
            InitPublishSdk();
            string previousUserId = ResolvePreviousUserId();

            if (refreshIdentity)
            {
                return await RefreshIdentityAsync(previousUserId);
            }

            long now = NowMs();
            if (_stored != null && _stored.ExpiresAt - now > 60000L)
            {
                if (IsTokenForCurrentPlatform(_stored))
                {
                    return WithIdentityFlags(_stored, previousUserId);
                }
                Debug.LogWarning($"[Backend] 缓存 token 平台不匹配({_stored.Platform}->{ExpectedPlatform()})，重新登录");
                ClearToken();
            }

            var cached = LoadTokenFromStorage();
            if (cached != null && cached.ExpiresAt - now > 60000L)
            {
                if (IsTokenForCurrentPlatform(cached))
                {
                    _stored = cached;
                    SyncPublishSession(cached, persist: false);
                    LogIdentity("cache", cached);
                    return WithIdentityFlags(cached, previousUserId);
                }
                Debug.LogWarning($"[Backend] 本地 token 平台不匹配({cached.Platform}->{ExpectedPlatform()})，重新登录");
                ClearToken();
            }

            var fresh = await LoginSharedAsync();
            return WithIdentityFlags(fresh, previousUserId);
        }

        public Task<BackendPullResult> PullSaveAsync()
        {
            return CallWithAuthAsync<BackendPullResult>(CloudConfig.PullPath, new JObject());
        }

        public Task<BackendPushResult> PushSaveAsync(BackendPushPayload snapshot)
        {
            return CallWithAuthAsync<BackendPushResult>(CloudConfig.PushPath, snapshot);
        }

        public Task<BackendWipeResult> WipeSaveAsync()
        {
            return CallWithAuthAsync<BackendWipeResult>(CloudConfig.WipePath, new JObject());
        }

        public Task<BackendTowerRankListResult> ListTowerRankAsync(int limit = 10)
        {
            return CallWithAuthAsync<BackendTowerRankListResult>(
                CloudConfig.RankTowerPath,
                new JObject { ["limit"] = Math.Max(1, Math.Min(10, limit)) });
        }

        public Task<JObject> ReportTowerRankAsync(int floor, string name = "", string avatarUrl = "")
        {
            return CallWithAuthAsync<JObject>(
                CloudConfig.RankTowerReportPath,
                new JObject
                {
                    ["floor"] = floor,
                    ["name"] = name ?? "",
                    ["avatarUrl"] = avatarUrl ?? "",
                });
        }

        public Task<BackendMultiRankListResult> ListMultiRankAsync(
            string board,
            int limit = 50,
            string scope = "global",
            int tier = 0,
            int myPower = 0)
        {
            var body = new JObject
            {
                ["board"] = string.IsNullOrEmpty(board) ? "tower" : board,
                ["scope"] = string.IsNullOrEmpty(scope) ? "global" : scope,
                ["limit"] = Math.Max(1, Math.Min(50, limit)),
            };
            if (tier >= 1 && tier <= 4) body["tier"] = tier;
            if (myPower > 0) body["myPower"] = myPower;
            return CallWithAuthAsync<BackendMultiRankListResult>(CloudConfig.RankListPath, body);
        }

        public Task<JObject> SubmitMultiRankAsync(JObject payload)
        {
            return CallWithAuthAsync<JObject>(CloudConfig.RankSubmitPath, payload ?? new JObject());
        }

        public Task<BackendRankLikeResult> LikeRankTargetAsync(string targetUserId)
        {
            return CallWithAuthAsync<BackendRankLikeResult>(
                CloudConfig.RankLikePath,
                new JObject { ["targetId"] = targetUserId ?? "" });
        }

        public Task<BackendRankAssistResult> AssistRankTargetAsync(string targetUserId)
        {
            return CallWithAuthAsync<BackendRankAssistResult>(
                CloudConfig.RankAssistPath,
                new JObject { ["targetId"] = targetUserId ?? "" });
        }

        public Task<JObject> SyncGameClubSessionAsync(string wxCode)
        {
            return CallWithAuthAsync<JObject>(
                CloudConfig.GameClubSessionPath,
                new JObject { ["code"] = wxCode ?? "" });
        }

        public Task<BackendGameClubSyncResult> SyncGameClubDataAsync(string encryptedData, string iv)
        {
            return CallWithAuthAsync<BackendGameClubSyncResult>(
                CloudConfig.GameClubSyncPath,
                new JObject
                {
                    ["encryptedData"] = encryptedData ?? "",
                    ["iv"] = iv ?? "",
                });
        }

        public void ClearToken()
        {
            _stored = null;
            PlatformService.RemoveStorageSync(CloudConfig.TokenKey);
            PublishAuthClient.ClearSession();
        }

        public async Task<HttpResponseData> PostWithFallbackAsync(
            string path,
            string jsonBody,
            Dictionary<string, string> headers,
            int timeoutMs)
        {
            var resp = await _http.PostPathAsync(path, jsonBody, headers, timeoutMs);
            return new HttpResponseData
            {
                StatusCode = resp != null ? resp.StatusCode : 0,
                RawText = resp != null ? resp.RawText : "",
                Error = resp != null ? resp.Error : "null_response",
            };
        }

        private string ResolvePreviousUserId()
        {
            if (!string.IsNullOrEmpty(_stored?.UserId)) return _stored.UserId;
            var fromStorage = LoadTokenFromStorage();
            if (!string.IsNullOrEmpty(fromStorage?.UserId)) return fromStorage.UserId;
            if (!string.IsNullOrEmpty(PublishAuthClient.UserId)) return PublishAuthClient.UserId;
            return "";
        }

        private async Task<EnsureTokenResult> RefreshIdentityAsync(string previousUserId)
        {
            try
            {
                var fresh = await LoginSharedAsync();
                var res = WithIdentityFlags(fresh, previousUserId);
                if (res.IdentityChanged)
                {
                    Debug.LogWarning($"[Backend] 宿主账号变更 {previousUserId} -> {fresh.UserId}");
                }
                return res;
            }
            catch (Exception ex)
            {
                var cached = _stored ?? LoadTokenFromStorage();
                if (cached != null && cached.ExpiresAt - NowMs() > 60000L && IsTokenForCurrentPlatform(cached))
                {
                    _stored = cached;
                    SyncPublishSession(cached, persist: false);
                    Debug.LogWarning($"[Backend] 刷新身份失败，沿用本地 token: {ex.Message}");
                    return WithIdentityFlags(cached, previousUserId);
                }
                throw;
            }
        }

        private Task<StoredToken> LoginSharedAsync()
        {
            if (_loginInflight != null && !_loginInflight.IsCompleted) return _loginInflight;
            var task = LoginInternalAsync();
            _loginInflight = task.IsCompleted ? null : task;
            return task;
        }

        private async Task<StoredToken> LoginInternalAsync()
        {
            try
            {
                string backendPlatform = ExpectedPlatform();
                StoredToken stored;
                if (UsesPublishAuth(backendPlatform))
                {
                    try
                    {
                        stored = await LoginViaPublishAuthAsync(backendPlatform);
                    }
                    catch (BackendException ex) when (backendPlatform == "ks" && (ex.Code == "MISSING_GAME_CREDENTIAL" || ex.Status >= 500))
                    {
                        Debug.LogWarning($"[Backend] publish-auth ks unavailable ({ex.Code}), fallback to /petTower-api/login");
                        stored = await LoginViaLegacyApiAsync(backendPlatform);
                    }
                }
                else
                {
                    stored = await LoginViaLegacyApiAsync(backendPlatform);
                }

                _stored = stored;
                PlatformService.SetStorageSync(CloudConfig.TokenKey, JsonConvert.SerializeObject(stored));
                SyncPublishSession(stored, persist: Application.isPlaying);
                LogIdentity("login", stored);
                return stored;
            }
            finally
            {
                _loginInflight = null;
            }
        }

        /// <summary>是否走新 publish_sdk（publish-auth）统一登录主路径。</summary>
        public static bool UsesPublishAuth(string backendPlatform)
        {
            return backendPlatform == "wx"
                || backendPlatform == "dy"
                || backendPlatform == "ks"
                || backendPlatform == "anon";
        }

        public static string ToPublishAuthPlatform(string backendPlatform)
        {
            switch (backendPlatform)
            {
                case "wx": return "wechat";
                case "dy": return "douyin";
                case "ks": return "kuaishou";
                default: return "anon";
            }
        }

        public static string NormalizeBackendPlatform(string rawPlatform, string userId = "")
        {
            string p = (rawPlatform ?? "").Trim().ToLowerInvariant();
            switch (p)
            {
                case "wx":
                case "weixin":
                case "wechat":
                    return "wx";
                case "dy":
                case "tt":
                case "toutiao":
                case "douyin":
                    return "dy";
                case "ks":
                case "kuaishou":
                    return "ks";
                case "tap":
                case "taptap":
                    return "tap";
                case "hw":
                case "huawei":
                    return "hw";
                case "anon":
                case "local":
                case "h5":
                    return "anon";
            }
            if (!string.IsNullOrEmpty(userId) && userId.Contains(":"))
            {
                return NormalizeBackendPlatform(userId.Split(':')[0], "");
            }
            return "anon";
        }

        private async Task<StoredToken> LoginViaPublishAuthAsync(string backendPlatform)
        {
            const int maxAttempts = 2;
            BackendException lastEx = null;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                var body = new JObject
                {
                    ["game_key"] = CloudConfig.BaseGameKey,
                    ["platform"] = ToPublishAuthPlatform(backendPlatform),
                };

                if (backendPlatform == "wx" || backendPlatform == "dy" || backendPlatform == "ks")
                {
                    string code = await PlatformService.LoginCodeAsync();
                    if (string.IsNullOrEmpty(code) && attempt < maxAttempts)
                    {
                        Debug.LogWarning($"[Backend] {backendPlatform} LoginCodeAsync returned empty on attempt {attempt}, retrying...");
                        await DelayMsAsync(350);
                        continue;
                    }
                    if (string.IsNullOrEmpty(code))
                    {
                        string errCode = backendPlatform == "wx" ? "NO_WX_CODE"
                            : backendPlatform == "dy" ? "NO_TT_CODE"
                            : "NO_KS_CODE";
                        throw new BackendException(0, errCode, $"{backendPlatform} login did not return code");
                    }
                    body["code"] = code;
                }
                else
                {
                    body["anon_id"] = GetOrCreateAnonId();
                }

                var resp = await RequestAsync(CloudConfig.PublishAuthLoginPath, body, null);
                var env = TryParseEnvelope(resp.RawText);

                if (resp.StatusCode == 200
                    && env != null
                    && env["ok"]?.Value<bool>() == true
                    && !string.IsNullOrEmpty(env["token"]?.Value<string>())
                    && !string.IsNullOrEmpty(env["user_id"]?.Value<string>()))
                {
                    string userId = env["user_id"].Value<string>();
                    string openId = env["open_id"]?.Value<string>() ?? ExtractOpenIdFromUserId(userId);
                    string unionId = env["union_id"]?.Value<string>() ?? "";
                    string normPlatform = NormalizeBackendPlatform(env["platform"]?.Value<string>(), userId);

                    return new StoredToken
                    {
                        Token = env["token"].Value<string>(),
                        UserId = userId,
                        OpenId = openId,
                        UnionId = unionId,
                        Platform = normPlatform,
                        GameKey = env["game_key"]?.Value<string>() ?? CloudConfig.BaseGameKey,
                        AuthSource = "publish-auth",
                        ExpiresAt = env["expires_at"]?.Value<long>() ?? (NowMs() + 7L * 24 * 3600 * 1000),
                    };
                }

                string codeStr = env?["code"]?.Value<string>() ?? "PUBLISH_LOGIN_FAIL";
                string msg = env?["error"]?.Value<string>() ?? $"publish-auth login failed (status={resp.StatusCode} err={resp.Error})";
                lastEx = new BackendException(resp.StatusCode, codeStr, msg, env);

                bool transient = resp.StatusCode == 0 || resp.StatusCode >= 500 || resp.StatusCode == 429;
                if (transient && attempt < maxAttempts)
                {
                    Debug.LogWarning($"[Backend] publish-auth transient error (status={resp.StatusCode}, code={codeStr}), retrying attempt {attempt + 1}...");
                    await DelayMsAsync(400);
                    continue;
                }
                throw lastEx;
            }

            throw lastEx ?? new BackendException(0, "PUBLISH_LOGIN_FAIL", "publish-auth login exhausted retries");
        }

        private static Task DelayMsAsync(int ms)
        {
            if (ms <= 0) return Task.CompletedTask;
            if (Application.isPlaying)
            {
                var tcs = new TaskCompletionSource<bool>();
                GameCoroutineRunner.Delay(ms / 1000f, () => tcs.TrySetResult(true));
                return tcs.Task;
            }
            return Task.CompletedTask;
        }

        private async Task<StoredToken> LoginViaLegacyApiAsync(string backendPlatform)
        {
            JObject body;
            if (backendPlatform == "tap" || backendPlatform == "ks")
            {
                string code = await PlatformService.LoginCodeAsync();
                if (string.IsNullOrEmpty(code))
                {
                    throw new BackendException(0, backendPlatform == "tap" ? "NO_TAP_CODE" : "NO_KS_CODE", $"{backendPlatform} login did not return code");
                }
                body = new JObject { ["platform"] = backendPlatform, ["code"] = code };
            }
            else if (backendPlatform == "hw")
            {
                var hw = await PlatformService.LoginHuaweiAccountAsync();
                if (hw != null && !string.IsNullOrEmpty(hw.PlayerId))
                {
                    body = new JObject { ["platform"] = "hw", ["playerId"] = hw.PlayerId };
                    if (!string.IsNullOrEmpty(hw.DisplayName))
                    {
                        RankCloudService.SaveHostProfile(hw.DisplayName, "");
                    }
                }
                else
                {
                    body = new JObject { ["platform"] = "hw", ["anonId"] = GetOrCreateAnonId() };
                }
            }
            else
            {
                body = new JObject { ["platform"] = backendPlatform, ["anonId"] = GetOrCreateAnonId() };
            }

            var resp = await RequestAsync(CloudConfig.LoginPath, body, null);
            var env = TryParseEnvelope(resp.RawText);
            var data = env?["data"] as JObject;

            if (resp.StatusCode != 200 || env == null || env["ok"]?.Value<bool>() != true || string.IsNullOrEmpty(data?["token"]?.Value<string>()))
            {
                string code = env?["code"]?.Value<string>() ?? "LOGIN_FAIL";
                string msg = env?["error"]?.Value<string>() ?? $"login failed (status={resp.StatusCode} err={resp.Error})";
                throw new BackendException(resp.StatusCode, code, msg, env?["data"]);
            }

            string userId = data["userId"]?.Value<string>() ?? "";
            return new StoredToken
            {
                Token = data["token"].Value<string>(),
                UserId = userId,
                OpenId = ExtractOpenIdFromUserId(userId),
                UnionId = "",
                Platform = NormalizeBackendPlatform(data["platform"]?.Value<string>(), userId),
                GameKey = data["baseGameKey"]?.Value<string>() ?? CloudConfig.BaseGameKey,
                AuthSource = "legacy",
                ExpiresAt = data["expiresAt"]?.Value<long>() ?? 0L,
            };
        }

        private string GetOrCreateAnonId()
        {
            string existing = PlatformService.GetStorageSync(CloudConfig.AnonIdKey);
            if (!string.IsNullOrEmpty(existing)) return existing;
            string id = $"anon_{NowMs():x}_{Guid.NewGuid().ToString("N").Substring(0, 8)}";
            PlatformService.SetStorageSync(CloudConfig.AnonIdKey, id);
            return id;
        }

        private async Task<T> CallWithAuthAsync<T>(string path, object body)
        {
            var token = await EnsureTokenAsync();
            var resp = await RequestAsync(path, body, token.Token);
            if (resp.StatusCode == 401)
            {
                ClearToken();
                var retryToken = await EnsureTokenAsync(refreshIdentity: true);
                var retryResp = await RequestAsync(path, body, retryToken.Token);
                return Unwrap<T>(retryResp);
            }
            return Unwrap<T>(resp);
        }

        private static T Unwrap<T>(HttpResponseData resp)
        {
            var env = TryParseEnvelope(resp.RawText);
            if (resp.StatusCode == 200 && env != null && env["ok"]?.Value<bool>() == true)
            {
                var data = env["data"];
                if (data == null || data.Type == JTokenType.Null) return default;
                return data.ToObject<T>();
            }
            string code = env?["code"]?.Value<string>() ?? $"HTTP_{resp.StatusCode}";
            string msg = env?["error"]?.Value<string>() ?? $"request failed status={resp.StatusCode} {resp.Error}";
            throw new BackendException(resp.StatusCode, code, msg, env?["data"]);
        }

        private Task<HttpResponseData> RequestAsync(string path, object body, string token)
        {
            var headers = new Dictionary<string, string>
            {
                ["content-type"] = "application/json",
            };
            if (!string.IsNullOrEmpty(token))
            {
                headers["authorization"] = $"Bearer {token}";
            }
            string json = body == null ? "{}" : JsonConvert.SerializeObject(body);
            return PostWithFallbackAsync(path, json, headers, CloudConfig.BackendRequestTimeoutMs);
        }

        private static JObject TryParseEnvelope(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            try
            {
                return JObject.Parse(raw);
            }
            catch
            {
                return null;
            }
        }

        private static string ExpectedPlatform() => PlatformService.BackendPlatformCode;

        private static bool IsTokenForCurrentPlatform(StoredToken stored)
        {
            string expected = ExpectedPlatform();
            string actual = NormalizeBackendPlatform(stored.Platform, stored.UserId);
            return actual == expected;
        }

        public static bool IsHuaweiAnonUpgrade(string previousUserId, string nextUserId)
        {
            return !string.IsNullOrEmpty(previousUserId)
                && !string.IsNullOrEmpty(nextUserId)
                && previousUserId.StartsWith("hw:anon_", StringComparison.Ordinal)
                && nextUserId.StartsWith("hw:", StringComparison.Ordinal)
                && !nextUserId.StartsWith("hw:anon_", StringComparison.Ordinal);
        }

        private static EnsureTokenResult WithIdentityFlags(StoredToken stored, string previousUserId)
        {
            bool changed = !string.IsNullOrEmpty(previousUserId)
                && !string.IsNullOrEmpty(stored.UserId)
                && !string.Equals(previousUserId, stored.UserId, StringComparison.Ordinal)
                && !IsHuaweiAnonUpgrade(previousUserId, stored.UserId);
            return new EnsureTokenResult
            {
                Token = stored.Token,
                UserId = stored.UserId,
                OpenId = stored.OpenId ?? ExtractOpenIdFromUserId(stored.UserId),
                UnionId = stored.UnionId ?? "",
                Platform = stored.Platform,
                AuthSource = stored.AuthSource ?? "",
                ExpiresAt = stored.ExpiresAt,
                PreviousUserId = previousUserId ?? "",
                IdentityChanged = changed,
            };
        }

        private static void SyncPublishSession(StoredToken stored, bool persist)
        {
            if (stored == null || string.IsNullOrEmpty(stored.UserId)) return;
            PublishAuthClient.SyncSession(new PublishSession
            {
                gameKey = string.IsNullOrEmpty(stored.GameKey) ? CloudConfig.BaseGameKey : stored.GameKey,
                platform = stored.Platform == "tap" || stored.Platform == "hw" ? stored.Platform : ToPublishAuthPlatform(stored.Platform),
                userId = stored.UserId,
                openId = string.IsNullOrEmpty(stored.OpenId) ? ExtractOpenIdFromUserId(stored.UserId) : stored.OpenId,
                unionId = stored.UnionId ?? "",
                unionReady = !string.IsNullOrEmpty(stored.UnionId),
                token = stored.Token ?? "",
                expiresAt = stored.ExpiresAt,
            }, persist);
        }

        private static void LogIdentity(string source, StoredToken s)
        {
            if (s == null || string.IsNullOrEmpty(s.UserId)) return;
            PublishAuthClient.LogIdentity(source, s.Platform, s.OpenId, s.UserId, s.UnionId);
        }

        private static string ExtractOpenIdFromUserId(string userId)
        {
            if (string.IsNullOrEmpty(userId)) return "";
            int idx = userId.IndexOf(':');
            return idx >= 0 && idx + 1 < userId.Length ? userId.Substring(idx + 1) : userId;
        }

        private static StoredToken LoadTokenFromStorage()
        {
            string raw = PlatformService.GetStorageSync(CloudConfig.TokenKey);
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var parsed = JsonConvert.DeserializeObject<StoredToken>(raw);
                if (parsed == null || string.IsNullOrEmpty(parsed.Token)) return null;
                if (string.IsNullOrEmpty(parsed.OpenId)) parsed.OpenId = ExtractOpenIdFromUserId(parsed.UserId);
                parsed.Platform = NormalizeBackendPlatform(parsed.Platform, parsed.UserId);
                return parsed;
            }
            catch
            {
                return null;
            }
        }

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}
