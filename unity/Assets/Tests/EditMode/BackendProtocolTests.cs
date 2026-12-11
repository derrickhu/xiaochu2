using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Gp.PublishSdk;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;

namespace PetTower.Tests
{
    /// <summary>
    /// 后端协议、publish_sdk 登录与云同步零丢档安全测试：
    /// 验证 publish-auth 统一登录（复用 game_key="petTower"）、老玩家现网升级不误清档、
    /// 多端命名空间隔离、换号清本地、空云档基线对齐（防清档也防 409 死循环）、
    /// 409 STALE_UPDATE 下行覆盖、主备双域容灾、主备槽防坏档与经分信封格式。
    /// </summary>
    public sealed class BackendProtocolTests
    {
        private sealed class MockHost : IPlatformHost
        {
            public MinigamePlatform Platform { get; set; } = MinigamePlatform.WeChat;
            public bool CanUseBackend { get; set; } = true;
            public bool IsDevtools { get; set; } = false;
            public bool IsMinigame { get; set; } = true;
            public bool IsHarmonyOS { get; set; } = false;
            public string MockLoginCode { get; set; } = "wx_code_123";
            public Func<string> LoginCodeProvider { get; set; }
            public int LoginCodeCalls { get; private set; }
            public Dictionary<string, string> Storage { get; } = new Dictionary<string, string>();
            public List<(string url, string body, Dictionary<string, string> headers)> Requests { get; } = new List<(string, string, Dictionary<string, string>)>();
            public Func<string, string, Dictionary<string, string>, HttpResponseData> Handler { get; set; }

            public string GetStorageSync(string key) => Storage.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => Storage[key] = value;
            public void RemoveStorageSync(string key) => Storage.Remove(key);
            public Task<string> LoginCodeAsync()
            {
                LoginCodeCalls++;
                return Task.FromResult(LoginCodeProvider != null ? LoginCodeProvider() : MockLoginCode);
            }
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);

            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
            {
                Requests.Add((url, jsonBody, headers));
                if (Handler != null) return Task.FromResult(Handler(url, jsonBody, headers));
                return Task.FromResult(new HttpResponseData { StatusCode = 500, RawText = "{\"ok\":false}" });
            }

            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData { Brand = "Apple", Model = "iPhone", System = "iOS 18", ScreenWidth = 1170, ScreenHeight = 2532 };
            public string GetClientFingerprint() => "wechat|iPhone|iOS";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string title, string timelineTitle, string imagePath, string query) { }
            public void ShareAppMessage(string title, string imagePath, string query) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => Platform == MinigamePlatform.Douyin || Platform == MinigamePlatform.Kuaishou;
            public bool IsLaunchedFromSidebar() => false;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) { }
            public bool IsDesktopShortcutAvailable() => false;
            public bool IsDesktopShortcutAdded() => false;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail) { }
            public bool IsRecorderSupported() => false;
            public HostRecorderState GetRecorderState() => new HostRecorderState();
            public void StartVideoRecording(int maxDurationSec = 120) { }
            public void StopVideoRecording() { }
            public void RecordVideoHighlightClip() { }
            public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail) { }
            public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
            public INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) { }
            public void CopyToClipboard(string text, Action onDone = null, Action onFail = null) => onDone?.Invoke();
            public void HideLoadingPage() { }
        }

        private MockHost _host;
        private BalanceDatabase _db;

        [SetUp]
        public void SetUp()
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "Data", "balance.json"),
                Path.GetFullPath("Assets/Resources/Data/balance.json"),
                Path.GetFullPath("unity/Assets/Resources/Data/balance.json"),
            };
            foreach (var p in candidates)
            {
                if (File.Exists(p)) { _db = BalanceDatabase.LoadFromJson(File.ReadAllText(p)); break; }
            }

            _host = new MockHost();
            PlatformService.Host = _host;
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            WxPrivacyGate.ResetForTest();
            PersistService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            RankCloudService.Instance.ResetForTest();
            AnalyticsService.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
        }

        private static HttpResponseData MakePublishAuthReply(string userId, string openId, string platform, string token, long expiresAt, string unionId = "oU_test_01")
        {
            var resp = new JObject
            {
                ["ok"] = true,
                ["schema_version"] = 1,
                ["game_key"] = "petTower",
                ["platform"] = platform,
                ["user_id"] = userId,
                ["open_id"] = openId,
                ["union_id"] = unionId,
                ["union_ready"] = !string.IsNullOrEmpty(unionId),
                ["token"] = token,
                ["expires_at"] = expiresAt,
                ["ttl_sec"] = 604800,
                ["server_time"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            };
            return new HttpResponseData { StatusCode = 200, RawText = resp.ToString() };
        }

        [Test]
        public void MultiPlatformStorageScoping_MatchesLiveContract()
        {
            Assert.AreEqual("petTower_save_v2", PlatformService.ScopedStorageKey("save_v2", MinigamePlatform.WeChat));
            Assert.AreEqual("petTower_tt_save_v2", PlatformService.ScopedStorageKey("save_v2", MinigamePlatform.Douyin));
            Assert.AreEqual("petTower_tap_save_v2", PlatformService.ScopedStorageKey("save_v2", MinigamePlatform.TapTap));
            Assert.AreEqual("petTower_hw_save_v2", PlatformService.ScopedStorageKey("save_v2", MinigamePlatform.Huawei));
            Assert.AreEqual("petTower_ks_save_v2", PlatformService.ScopedStorageKey("save_v2", MinigamePlatform.Kuaishou));
            Assert.AreEqual("wx", PlatformService.ToBackendPlatformCode(MinigamePlatform.WeChat));
            Assert.AreEqual("dy", PlatformService.ToBackendPlatformCode(MinigamePlatform.Douyin));
            Assert.AreEqual("petTower", CloudConfig.BaseGameKey);
        }

        [Test]
        public void PublishSdkLogin_ReusesPetTowerGameKey_AndPreservesExistingLiveCloudSave()
        {
            // 模拟现网老微信玩家本地已有旧版 PixiJS 留下的 token（同 openid）与未同步本地存档
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            _host.Storage[CloudConfig.TokenKey] = $"{{\"token\":\"legacy_pixi_tok\",\"userId\":\"wx:oLivePlayer1\",\"platform\":\"wx\",\"expiresAt\":{futureExp}}}";
            _host.Storage[CloudConfig.SaveKey] = "{\"version\":10,\"coins\":616,\"tower\":{\"bestFloor\":16}}";

            string remoteSave = "{\"version\":10,\"coins\":616,\"lingyu\":45,\"tower\":{\"bestFloor\":16,\"coins\":320},\"stars\":{\"stage_7_7\":2}}";
            bool hitPublishAuth = false;
            bool hitLegacyLogin = false;

            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith("/publish-auth/v1/auth/login"))
                {
                    hitPublishAuth = true;
                    var req = JObject.Parse(body);
                    Assert.AreEqual("petTower", req["game_key"].Value<string>());
                    Assert.AreEqual("wechat", req["platform"].Value<string>());
                    Assert.AreEqual("wx_code_123", req["code"].Value<string>());
                    return MakePublishAuthReply("wx:oLivePlayer1", "oLivePlayer1", "wechat", "pub_jwt_wx_1", futureExp, "oU_live_888");
                }
                if (url.EndsWith("/petTower-api/login"))
                {
                    hitLegacyLogin = true;
                    return new HttpResponseData { StatusCode = 500 };
                }
                if (url.EndsWith("/petTower-api/save/pull"))
                {
                    Assert.AreEqual("Bearer pub_jwt_wx_1", headers["authorization"]);
                    var payload = new JObject { [CloudConfig.SaveKey] = remoteSave };
                    var resp = new JObject
                    {
                        ["ok"] = true,
                        ["data"] = new JObject
                        {
                            ["userId"] = "wx:oLivePlayer1",
                            ["platform"] = "wx",
                            ["exists"] = true,
                            ["schemaVersion"] = 1,
                            ["updatedAt"] = 1796403178383L,
                            ["payload"] = payload,
                            ["payloadKeys"] = new JArray(CloudConfig.SaveKey),
                        },
                    };
                    return new HttpResponseData { StatusCode = 200, RawText = resp.ToString() };
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            var res = CloudSyncManager.Instance.AwaitStartupSyncAsync(5000).GetAwaiter().GetResult();
            Assert.IsTrue(hitPublishAuth, "WeChat must login via publish-auth");
            Assert.IsFalse(hitLegacyLogin, "WeChat must not call legacy /petTower-api/login");
            Assert.AreEqual("remote-applied", res.Status);
            Assert.AreEqual("wx:oLivePlayer1", BackendService.Instance.UserId);
            Assert.AreEqual("oLivePlayer1", BackendService.Instance.OpenId);
            Assert.AreEqual("oU_live_888", BackendService.Instance.UnionId);
            Assert.AreEqual("publish-auth", BackendService.Instance.AuthSource);
            Assert.AreEqual("wx:oLivePlayer1", PublishAuthClient.UserId);

            PlayerData.Instance.Load();
            Assert.AreEqual(616, PlayerData.Instance.Coins);
            Assert.AreEqual(45, PlayerData.Instance.Lingyu);
            Assert.AreEqual(16, PlayerData.Instance.Raw.Tower.BestFloor);
            Assert.AreEqual(320, PlayerData.Instance.Raw.Tower.Coins);
            Assert.AreEqual(2, PlayerData.Instance.StarsOf("stage_7_7"));
        }

        [Test]
        public void PublishSdkLogin_DualDomainFallback_SwitchesOnStatusZero()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            _host.Platform = MinigamePlatform.Douyin;
            _host.MockLoginCode = "dy_code_999";

            _host.Handler = (url, body, headers) =>
            {
                if (url.StartsWith(CloudConfig.BackendBaseUrl))
                {
                    return new HttpResponseData { StatusCode = 0, Error = "network_blocked" };
                }
                if (url == CloudConfig.FallbackBaseUrl + CloudConfig.PublishAuthLoginPath)
                {
                    var req = JObject.Parse(body);
                    Assert.AreEqual("petTower", req["game_key"].Value<string>());
                    Assert.AreEqual("douyin", req["platform"].Value<string>());
                    return MakePublishAuthReply("dy:oDy999", "oDy999", "douyin", "pub_jwt_dy", futureExp);
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            var tok = BackendService.Instance.EnsureTokenAsync(refreshIdentity: true).GetAwaiter().GetResult();
            Assert.AreEqual("dy:oDy999", tok.UserId);
            Assert.AreEqual("dy", tok.Platform);
            Assert.AreEqual(CloudConfig.FallbackBaseUrl, BackendService.Instance.ActiveBaseUrl);
        }

        [Test]
        public void StartupSync_RemotePullAndAccountSwitch_WorksEndToEnd()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            _host.Storage[CloudConfig.TokenKey] = $"{{\"token\":\"old_tok\",\"userId\":\"wx:old_user\",\"platform\":\"wx\",\"expiresAt\":{futureExp}}}";
            _host.Storage[CloudConfig.SaveKey] = "{\"version\":10,\"coins\":9999}";

            string remoteSave = "{\"version\":10,\"coins\":321,\"tower\":{\"bestFloor\":18}}";
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith("/publish-auth/v1/auth/login"))
                {
                    return MakePublishAuthReply("wx:new_user", "new_user", "wechat", "new_tok", futureExp);
                }
                if (url.EndsWith("/petTower-api/save/pull"))
                {
                    Assert.AreEqual("Bearer new_tok", headers["authorization"]);
                    var payload = new JObject { [CloudConfig.SaveKey] = remoteSave };
                    var resp = new JObject
                    {
                        ["ok"] = true,
                        ["data"] = new JObject
                        {
                            ["userId"] = "wx:new_user",
                            ["platform"] = "wx",
                            ["exists"] = true,
                            ["schemaVersion"] = 1,
                            ["updatedAt"] = 1700000123456L,
                            ["payload"] = payload,
                            ["payloadKeys"] = new JArray(CloudConfig.SaveKey),
                        },
                    };
                    return new HttpResponseData { StatusCode = 200, RawText = resp.ToString() };
                }
                return new HttpResponseData { StatusCode = 404, RawText = "{\"ok\":false}" };
            };

            var res = CloudSyncManager.Instance.AwaitStartupSyncAsync(5000).GetAwaiter().GetResult();
            Assert.AreEqual("remote-applied", res.Status);
            Assert.AreEqual("wx:new_user", CloudSyncManager.Instance.UserId);

            PlayerData.Instance.Load();
            Assert.AreEqual(321, PlayerData.Instance.Coins);
            Assert.AreEqual(18, PlayerData.Instance.Raw.Tower.BestFloor);
        }

        [Test]
        public void EmptyRemoteDocWithTimestamp_AlignsBaselineAndPushesLocalWithout409Loop()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            _host.Storage[CloudConfig.SaveKey] = "{\"version\":10,\"coins\":777}";
            bool pushed = false;
            long sentBaseRemote = -1;

            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith("/publish-auth/v1/auth/login"))
                {
                    return MakePublishAuthReply("wx:u1", "u1", "wechat", "tok1", futureExp);
                }
                if (url.EndsWith("/petTower-api/save/pull"))
                {
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"userId\":\"wx:u1\",\"platform\":\"wx\",\"exists\":true,\"schemaVersion\":1,\"updatedAt\":1700000500000,\"payload\":{},\"payloadKeys\":[]}}",
                    };
                }
                if (url.EndsWith("/petTower-api/save/push"))
                {
                    pushed = true;
                    var req = JObject.Parse(body);
                    sentBaseRemote = req["baseRemoteUpdatedAt"].Value<long>();
                    Assert.AreEqual(1, req["schemaVersion"].Value<int>());
                    Assert.IsTrue(req["payload"][CloudConfig.SaveKey].Value<string>().Contains("\"coins\":777"));
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"userId\":\"wx:u1\",\"updatedAt\":1700000999000,\"savedAt\":1700000999000,\"mode\":\"update\",\"sizeBytes\":30}}",
                    };
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            var res = CloudSyncManager.Instance.AwaitStartupSyncAsync(5000).GetAwaiter().GetResult();
            Assert.AreEqual("confirmed", res.Status);
            Assert.IsTrue(PersistService.Instance.IsCloudDirty());
            PlayerData.Instance.Load();
            Assert.AreEqual(777, PlayerData.Instance.Coins);

            CloudSyncManager.Instance.FlushNowAsync("test-push").GetAwaiter().GetResult();
            Assert.IsTrue(pushed);
            Assert.AreEqual(1700000500000L, sentBaseRemote, "baseRemoteUpdatedAt must align to empty remote doc timestamp to avoid 409 loop");
            Assert.IsFalse(PersistService.Instance.IsCloudDirty());
        }

        [Test]
        public void Push409StaleUpdate_ImportsRemoteRotatesBackupAndNotifiesReload()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            string remoteNewer = "{\"version\":10,\"coins\":5555}";

            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith("/publish-auth/v1/auth/login"))
                {
                    return MakePublishAuthReply("wx:u2", "u2", "wechat", "tok", futureExp);
                }
                if (url.EndsWith("/petTower-api/save/pull"))
                {
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"userId\":\"wx:u2\",\"platform\":\"wx\",\"exists\":false,\"schemaVersion\":0,\"updatedAt\":0,\"payload\":{},\"payloadKeys\":[]}}",
                    };
                }
                if (url.EndsWith("/petTower-api/save/push"))
                {
                    var resp = new JObject
                    {
                        ["ok"] = false,
                        ["code"] = "STALE_UPDATE",
                        ["error"] = "stale",
                        ["data"] = new JObject
                        {
                            ["remote"] = new JObject
                            {
                                ["schemaVersion"] = 1,
                                ["updatedAt"] = 1700009999999L,
                                ["payload"] = new JObject { [CloudConfig.SaveKey] = remoteNewer },
                                ["payloadKeys"] = new JArray(CloudConfig.SaveKey),
                            },
                        },
                    };
                    return new HttpResponseData { StatusCode = 409, RawText = resp.ToString() };
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            CloudSyncManager.Instance.AwaitStartupSyncAsync(5000).GetAwaiter().GetResult();
            PlayerData.Instance.Load();
            PlayerData.Instance.AddCoins(10);

            bool imported = false;
            PersistService.Instance.OnCloudImported += info => { imported = info.Reason == "stale-update"; };
            CloudSyncManager.Instance.FlushNowAsync("test-stale").GetAwaiter().GetResult();

            Assert.IsTrue(imported);
            Assert.IsTrue(_host.Storage[CloudConfig.SaveBackupKey].Contains("\"coins\":10"), "Previous valid local save must rotate to backup slot before remote overwrite");
            PlayerData.Instance.ReloadFromStorage("stale-update");
            Assert.AreEqual(5555, PlayerData.Instance.Coins);
        }

        [Test]
        public void CorruptedPrimarySave_FallsBackToBackupSlot()
        {
            PersistService.Instance.WriteRaw(CloudConfig.SaveKey, "{\"version\":10,\"coins\":650}");
            PersistService.Instance.WriteRaw(CloudConfig.SaveKey, "{\"version\":10,\"coins\":700}");
            _host.Storage[CloudConfig.SaveKey] = "{broken json";

            string recovered = PersistService.Instance.ReadSaveRawWithBackupFallback();
            Assert.IsNotNull(recovered);
            Assert.IsTrue(recovered.Contains("650"));

            PlayerData.Instance.Load();
            Assert.AreEqual(650, PlayerData.Instance.Coins);
        }

        [Test]
        public void AnalyticsEnvelope_MatchesExactAnalyticsIngestWireProtocol()
        {
            JObject captured = null;
            string capturedUrl = null;
            _host.Handler = (url, body, headers) =>
            {
                capturedUrl = url;
                captured = JObject.Parse(body);
                return new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true}" };
            };

            AnalyticsService.Instance.Init("0.1.0");
            AnalyticsService.Instance.SetUserId("wx:player_99", trackLogin: true, flushImmediately: false);
            AnalyticsService.Instance.TrackSessionStart("main_boot", "confirmed");
            AnalyticsService.Instance.TrackLevelClear("stage_1_1", "青苔林边", 32000, 4, 3);
            bool ok = AnalyticsService.Instance.FlushAsync("test").GetAwaiter().GetResult();

            Assert.IsTrue(ok);
            Assert.AreEqual(CloudConfig.AnalyticsEndpoint, capturedUrl);
            var batch = (JArray)captured["batch"];
            Assert.AreEqual(3, batch.Count);
            Assert.AreEqual("petTower", batch[0]["game_key"].Value<string>());
            Assert.AreEqual("wechat", batch[0]["platform"].Value<string>());
            Assert.AreEqual("wx:player_99", batch[0]["user_id"].Value<string>());
            Assert.AreEqual("login", batch[0]["event_name"].Value<string>());
            Assert.AreEqual("session_start", batch[1]["event_name"].Value<string>());
            Assert.AreEqual(true, batch[1]["params"]["with_user_id"].Value<bool>());
            Assert.AreEqual("level_clear", batch[2]["event_name"].Value<string>());
            Assert.AreEqual(1, batch[2]["params"]["level_id"].Value<int>());
            Assert.AreEqual(3, batch[2]["params"]["stars"].Value<int>());
        }

        [Test]
        public void GameManage_RemoteGmWhitelist_FailClosedAndDualGateIsolation()
        {
            _host.IsDevtools = false;
            long farFuture = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 86400_000L;
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                    return MakePublishAuthReply("wx:gm_tester_01", "gm_tester_01", "wechat", "tok_gm", farFuture, "oU_global_99");
                if (url.EndsWith(CloudConfig.ManageConfigPath))
                {
                    var req = JObject.Parse(body);
                    Assert.AreEqual("petTower", req["game_key"].Value<string>());
                    Assert.AreEqual("oU_global_99", req["union_id"].Value<string>());
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"ttl_sec\":300,\"identity\":{\"user_id\":\"wx:gm_tester_01\",\"open_id\":\"gm_tester_01\",\"union_id\":\"oU_global_99\",\"player_code\":\"K7M3-9P2A\"},\"gm\":{\"enabled\":true,\"scope\":\"global\",\"matched_by\":\"unionid\",\"role\":\"super_gm\",\"label\":\"QA\",\"permissions\":[\"*\"]}}",
                    };
                }
                return new HttpResponseData { StatusCode = 500, RawText = "{\"ok\":false}" };
            };

            Assert.IsFalse(PlatformService.IsGmAllowed, "Real device must default fail-closed before remote sync");
            BackendService.Instance.EnsureTokenAsync().GetAwaiter().GetResult();
            bool ok = GameManageService.Instance.RefreshAsync(force: true).GetAwaiter().GetResult();

            Assert.IsTrue(ok);
            Assert.IsTrue(PlatformService.IsGmAllowed, "Remote whitelist must enable GM on real device");
            Assert.IsFalse(PlatformService.IsDevtools, "Remote GM must NOT elevate IsDevtools (ad mock stays closed)");
            Assert.AreEqual("K7M3-9P2A", GameManageService.Instance.PlayerCode);
            Assert.IsTrue(GameManageService.Instance.GmSourceSummary.Contains("UnionID"));

            // ClearRemote / fail-closed verification
            GameManageService.Instance.ClearRemote();
            Assert.IsFalse(PlatformService.IsGmAllowed);
        }

        [Test]
        public void GameManage_RequestClaimCode_RefreshesMissingUnionIdAndReturns6DigitCode()
        {
            _host.IsDevtools = false;
            long farFuture = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 86400_000L;
            // Seed a legacy cached token with empty UnionId (typical upgraded player)
            _host.Storage[CloudConfig.TokenKey] = "{\"token\":\"old_tok\",\"userId\":\"wx:old_openid_7\",\"openId\":\"old_openid_7\",\"unionId\":\"\",\"platform\":\"wx\",\"gameKey\":\"petTower\",\"authSource\":\"legacy\",\"expiresAt\":" + farFuture + "}";

            int publishLoginCalls = 0;
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                {
                    publishLoginCalls++;
                    return MakePublishAuthReply("wx:old_openid_7", "old_openid_7", "wechat", "tok_fresh", farFuture, "oU_refreshed_77");
                }
                if (url.EndsWith(CloudConfig.ManageClaimCodePath))
                {
                    var req = JObject.Parse(body);
                    Assert.AreEqual("oU_refreshed_77", req["union_id"].Value<string>());
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"claim_code\":\"482917\",\"expires_in_sec\":300,\"identity\":{\"user_id\":\"wx:old_openid_7\",\"open_id\":\"old_openid_7\",\"union_id\":\"oU_refreshed_77\",\"player_code\":\"P9X4-2W8Q\"}}",
                    };
                }
                return new HttpResponseData { StatusCode = 404, RawText = "{\"ok\":false}" };
            };

            BackendService.Instance.EnsureTokenAsync().GetAwaiter().GetResult();
            Assert.AreEqual("", BackendService.Instance.UnionId);

            var claim = GameManageService.Instance.RequestClaimCodeAsync().GetAwaiter().GetResult();
            Assert.IsTrue(claim.Ok);
            Assert.AreEqual(1, publishLoginCalls, "5-tap claim code must refresh empty UnionId via main publish-auth login");
            Assert.AreEqual("482917", claim.ClaimCode);
            Assert.AreEqual("P9X4-2W8Q", claim.PlayerCode);
            Assert.AreEqual("oU_refreshed_77", claim.UnionId);
        }

        [Test]
        public void AppVersionInfo_UnifiesBuildVersionAndWeChatEnvTag()
        {
            AppVersionInfo.ResetForTest();
            WxPlatformBridge.ResetForTest();
            string expected = string.IsNullOrEmpty(UnityEngine.Application.version) ? "1.0.0" : UnityEngine.Application.version.Trim().TrimStart('v', 'V');
            Assert.AreEqual(expected, AppVersionInfo.BuildVersion);
            Assert.AreEqual("v" + expected, AppVersionInfo.ShortDisplay);
            Assert.IsTrue(AppVersionInfo.FormatFooter("灵宠消消塔2").StartsWith("灵宠消消塔2 v" + expected));
            Assert.IsTrue(AppVersionInfo.DiagnosticSummary.StartsWith("v" + expected + " ["));
        }

        [Test]
        public void GmWipeSaveAsync_WipesLocalDualSlotsAndRemoteCloudAndStaysFreshOnReload()
        {
            _host.IsDevtools = false;
            _host.Storage[CloudConfig.SaveKey] = "{\"version\":10,\"coins\":9999,\"stars\":{\"stage_1_1\":3},\"tower\":{\"bestFloor\":18}}";
            _host.Storage[CloudConfig.SaveBackupKey] = "{\"version\":10,\"coins\":8888,\"stars\":{\"stage_1_1\":3}}";
            _host.Storage[CloudConfig.RankSnapKey] = "{\"floor\":18}";
            _host.Storage[CloudConfig.RankListCacheKey] = "{\"items\":[]}";
            _host.Storage[CloudConfig.RankEntrySeenKey] = "1";

            // 1. 无 GM 权限时拒绝清档（fail-closed）
            var denied = PlayerData.Instance.GmWipeSaveAsync().GetAwaiter().GetResult();
            Assert.IsFalse(denied.Ok);
            Assert.IsTrue(denied.PermissionDenied);
            Assert.IsTrue(_host.Storage.ContainsKey(CloudConfig.SaveBackupKey));

            // 2. 授予 GM 权限并模拟云端已有高进度存档，验证清档彻底删除本地双槽+缓存+远端文档
            _host.IsDevtools = true;
            bool remoteDeleted = false;
            long farFuture = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 86400_000L;
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                    return MakePublishAuthReply("wx:gm_wipe_1", "gm_wipe_1", "wechat", "tok_wipe", farFuture);
                if (url.EndsWith(CloudConfig.WipePath))
                {
                    remoteDeleted = true;
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"wiped\":true,\"deletedSaveDocs\":1,\"removedRank\":true}}",
                    };
                }
                if (url.EndsWith(CloudConfig.PullPath))
                {
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = remoteDeleted
                            ? "{\"ok\":true,\"data\":{\"userId\":\"wx:gm_wipe_1\",\"platform\":\"wx\",\"exists\":false,\"schemaVersion\":0,\"updatedAt\":0,\"payload\":{},\"payloadKeys\":[]}}"
                            : "{\"ok\":true,\"data\":{\"userId\":\"wx:gm_wipe_1\",\"platform\":\"wx\",\"exists\":true,\"schemaVersion\":1,\"updatedAt\":9999999999999,\"payload\":{\"petTower_save_v2\":\"{\\\"coins\\\":9999}\"},\"payloadKeys\":[\"petTower_save_v2\"]}}",
                    };
                }
                return new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" };
            };

            bool reloaded = false;
            var res = PlayerData.Instance.GmWipeSaveAsync(() => reloaded = true).GetAwaiter().GetResult();
            Assert.IsTrue(res.Ok);
            Assert.IsTrue(res.LocalCleared);
            Assert.IsTrue(res.RemoteWiped);
            Assert.IsTrue(remoteDeleted);
            Assert.IsTrue(reloaded);
            Assert.IsFalse(_host.Storage.ContainsKey(CloudConfig.SaveBackupKey), "Backup slot must be removed, not rotated with old save");
            Assert.IsFalse(_host.Storage.ContainsKey(CloudConfig.RankSnapKey));
            Assert.IsFalse(_host.Storage.ContainsKey(CloudConfig.RankListCacheKey));
            Assert.AreEqual(0, PlayerData.Instance.Coins);
            Assert.AreEqual(0, PlayerData.Instance.Raw.Stars.Count);

            // 3. 模拟重启冷启动拉云：绝不回档旧数据
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            var startup = CloudSyncManager.Instance.AwaitStartupSyncAsync().GetAwaiter().GetResult();
            Assert.AreEqual("confirmed", startup.Status);
            PlayerData.Instance.Load();
            Assert.AreEqual(0, PlayerData.Instance.Coins);
            Assert.AreEqual(0, PlayerData.Instance.Raw.Stars.Count);
        }

        [Test]
        public void GmWipeSaveAsync_OfflineFailurePersistsPendingForceWipeAndPreventsGhostResurrectionOnRestart()
        {
            _host.IsDevtools = true;
            _host.Storage[CloudConfig.SaveKey] = "{\"version\":10,\"coins\":7777,\"stars\":{\"stage_1_1\":3}}";
            _host.Storage[CloudConfig.SaveBackupKey] = "{\"version\":10,\"coins\":6666,\"stars\":{\"stage_1_1\":3}}";

            bool allowWipe = false;
            int wipeCalls = 0;
            int pullCalls = 0;
            long farFuture = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 86400_000L;
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                    return MakePublishAuthReply("wx:gm_wipe_off", "gm_wipe_off", "wechat", "tok_off", farFuture);
                if (url.EndsWith(CloudConfig.WipePath))
                {
                    wipeCalls++;
                    if (!allowWipe)
                        return new HttpResponseData { StatusCode = 0, RawText = "", Error = "network_offline" };
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"wiped\":true,\"deletedSaveDocs\":1,\"removedRank\":true}}",
                    };
                }
                if (url.EndsWith(CloudConfig.PullPath))
                {
                    pullCalls++;
                    return new HttpResponseData
                    {
                        StatusCode = 200,
                        RawText = "{\"ok\":true,\"data\":{\"userId\":\"wx:gm_wipe_off\",\"platform\":\"wx\",\"exists\":true,\"schemaVersion\":1,\"updatedAt\":9999999999999,\"payload\":{\"petTower_save_v2\":\"{\\\"coins\\\":7777,\\\"stars\\\":{\\\"stage_1_1\\\":3}}\"},\"payloadKeys\":[\"petTower_save_v2\"]}}",
                    };
                }
                return new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" };
            };

            // 1. 断网清档：本地立清并持久化 PendingForceWipe，远端失败返回 Ok=false
            var failRes = PlayerData.Instance.GmWipeSaveAsync().GetAwaiter().GetResult();
            Assert.IsFalse(failRes.Ok);
            Assert.IsTrue(failRes.LocalCleared);
            Assert.IsFalse(failRes.RemoteWiped);
            Assert.IsTrue(PersistService.Instance.IsPendingForceWipe(), "断网清档必须持久化 PendingForceWipe 防幽灵复活");
            Assert.AreEqual(0, PlayerData.Instance.Coins);

            // 2. 模拟弱网重启：仍断网时绝不拉取旧云档覆盖本地新档
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            var offlineBoot = CloudSyncManager.Instance.AwaitStartupSyncAsync().GetAwaiter().GetResult();
            Assert.AreEqual("cache-only", offlineBoot.Status);
            Assert.AreEqual(0, pullCalls, "存在 PendingForceWipe 时严禁拉取旧云档");
            PlayerData.Instance.Load();
            Assert.AreEqual(0, PlayerData.Instance.Coins);

            // 3. 模拟恢复联网重启：冷启动自动补发远端 /save/wipe 并清除标记，彻底消灭旧档幽灵复活
            allowWipe = true;
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            var onlineBoot = CloudSyncManager.Instance.AwaitStartupSyncAsync().GetAwaiter().GetResult();
            Assert.AreEqual("confirmed", onlineBoot.Status);
            Assert.GreaterOrEqual(wipeCalls, 3);
            Assert.AreEqual(0, pullCalls, "待清档补发完成前不得拉旧云档");
            Assert.IsFalse(PersistService.Instance.IsPendingForceWipe());
            PlayerData.Instance.Load();
            Assert.AreEqual(0, PlayerData.Instance.Coins);
            Assert.AreEqual(0, PlayerData.Instance.Raw.Stars.Count);
        }

        [Test]
        public void PublishSdkLogin_RetriesOnceWhenFirstLoginCodeIsEmpty()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            int codeAttempt = 0;
            _host.LoginCodeProvider = () => ++codeAttempt == 1 ? "" : "wx_code_retry_ok";
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                {
                    var req = JObject.Parse(body);
                    Assert.AreEqual("wx_code_retry_ok", req["code"].Value<string>());
                    return MakePublishAuthReply("wx:oRetryCode", "oRetryCode", "wechat", "tok_retry_code", futureExp);
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            var tok = BackendService.Instance.EnsureTokenAsync(refreshIdentity: true).GetAwaiter().GetResult();
            Assert.AreEqual(2, _host.LoginCodeCalls, "空 code 时应自动重试一次 WX.Login");
            Assert.AreEqual("wx:oRetryCode", tok.UserId);
            Assert.AreEqual("tok_retry_code", tok.Token);
        }

        [Test]
        public void PublishSdkLogin_RetriesOnceOnTransient5xx_AndRecovers()
        {
            long futureExp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 3600_000L;
            int authAttempts = 0;
            _host.Handler = (url, body, headers) =>
            {
                if (url.EndsWith(CloudConfig.PublishAuthLoginPath))
                {
                    authAttempts++;
                    if (authAttempts == 1)
                    {
                        return new HttpResponseData { StatusCode = 502, RawText = "{\"ok\":false,\"code\":\"BAD_GATEWAY\",\"error\":\"transient\"}" };
                    }
                    return MakePublishAuthReply("wx:oRetry5xx", "oRetry5xx", "wechat", "tok_retry_5xx", futureExp);
                }
                return new HttpResponseData { StatusCode = 404 };
            };

            var tok = BackendService.Instance.EnsureTokenAsync(refreshIdentity: true).GetAwaiter().GetResult();
            Assert.AreEqual(2, authAttempts, "瞬态 5xx 应自动重试一次 publish-auth 登录");
            Assert.AreEqual("wx:oRetry5xx", tok.UserId);
            Assert.AreEqual("tok_retry_5xx", tok.Token);
        }
    }
}
