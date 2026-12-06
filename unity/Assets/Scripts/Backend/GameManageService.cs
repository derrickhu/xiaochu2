using System;
using System.Threading.Tasks;
using Gp.PublishSdk;
using PetTower.Core;

namespace PetTower.Backend
{
    /// <summary>
    /// 灵宠消消塔 2 旁路游戏管理薄适配层：
    /// 全部协议（远程 GM 白名单、8 位短码、6 位认领码、fail-closed 与 TTL 节流）均委托统一包 com.gp.publish-sdk 的 GameManageClient。
    /// </summary>
    public sealed class GameManageService
    {
        public static readonly GameManageService Instance = new GameManageService();

        private readonly GameManageClient _client = new GameManageClient();
        private bool _wired;

        public GameManageClient Client => _client;
        public bool RemoteGmEnabled => _client.RemoteGmEnabled;
        public string RemoteScope => _client.RemoteScope;
        public string RemoteMatchedBy => _client.RemoteMatchedBy;
        public string RemoteRole => _client.RemoteRole;
        public string RemoteLabel => _client.RemoteLabel;
        public bool LastSyncOk => _client.LastSyncOk;
        public bool GmAllowed => _client.GmAllowed;
        public string GmSourceSummary => _client.GmSourceSummary;
        public string UserId => _client.UserId;
        public string OpenId => _client.OpenId;
        public string UnionId => _client.UnionId;
        public string PlayerCode => _client.PlayerCode;
        public bool UnionReady => _client.UnionReady;

        public event Action GmChanged
        {
            add => _client.GmChanged += value;
            remove => _client.GmChanged -= value;
        }

        public event Action IdentityChanged
        {
            add => _client.IdentityChanged += value;
            remove => _client.IdentityChanged -= value;
        }

        public void Init()
        {
            EnsureConfigured();
            if (_wired) return;
            _wired = true;
            CloudSyncManager.Instance.OnUserIdResolved += _client.OnAccountResolved;
            if (!string.IsNullOrEmpty(_client.UserId))
            {
                _ = _client.RefreshAsync(false);
            }
        }

        public void ResetForTest()
        {
            _wired = false;
            _client.ResetForTest();
        }

        public string ResolveNeutralPlayerId()
        {
            EnsureConfigured();
            return _client.ResolveNeutralPlayerId("本地旅人");
        }

        public void EnsureReady() => EnsureConfigured();

        public bool HasPermission(string perm)
        {
            EnsureConfigured();
            return _client.HasPermission(perm);
        }

        public void OnForeground()
        {
            EnsureConfigured();
            _client.OnForeground();
        }

        public Task<bool> RefreshAsync(bool force = false)
        {
            EnsureConfigured();
            return _client.RefreshAsync(force);
        }

        public Task<ClaimCodeResult> RequestClaimCodeAsync()
        {
            EnsureConfigured();
            return _client.RequestClaimCodeAsync();
        }

        public void ApplyRemote(bool enabled, string scope, string role, string label, string[] permissions, string matchedBy = "openid")
        {
            EnsureConfigured();
            _client.ApplyRemote(enabled, scope, role, label, permissions, matchedBy);
        }

        public void ClearRemote()
        {
            EnsureConfigured();
            _client.ClearRemote();
        }

        private void EnsureConfigured()
        {
            if (_client.IsInitialized) return;
            _client.Configure(new GameManageOptions
            {
                GameKey = CloudConfig.BaseGameKey,
                IdentityCacheKey = CloudConfig.ManageIdentityKey,
                HttpClient = BackendService.Instance.HttpClient,
                Storage = BackendService.SharedStorage,
                IsDevtoolsProvider = () => PlatformService.IsDevtools,
                IsWeChatProvider = () => PlatformService.Platform == MinigamePlatform.WeChat,
                PlatformNameProvider = () => PlatformService.AnalyticsPlatformName,
                UserIdProvider = () => BackendService.Instance.UserId,
                OpenIdProvider = () => BackendService.Instance.OpenId,
                UnionIdProvider = () => BackendService.Instance.UnionId,
                DeviceInfoProvider = ConvertDeviceInfo,
                EnsureIdentityAsync = refreshIdentity => BackendService.Instance.EnsureTokenAsync(refreshIdentity),
                ConfigTimeoutMs = CloudConfig.ManageTimeoutMs,
                ClaimTimeoutMs = CloudConfig.BackendRequestTimeoutMs,
            });
        }

        private static PublishDeviceInfo ConvertDeviceInfo()
        {
            var d = PlatformService.GetDeviceInfo();
            return new PublishDeviceInfo
            {
                Brand = d.Brand,
                Model = d.Model,
                System = d.System,
                SdkVersion = d.SdkVersion,
                ScreenWidth = d.ScreenWidth,
                ScreenHeight = d.ScreenHeight,
                Network = d.Network,
            };
        }
    }
}
