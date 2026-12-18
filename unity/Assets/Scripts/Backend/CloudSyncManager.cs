using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using Newtonsoft.Json.Linq;
using PetTower.Core;
using UnityEngine;

namespace PetTower.Backend
{
    public enum CloudAuthorityState
    {
        Disabled,
        Unknown,
        ConfirmedRemote,
        CacheOnly,
    }

    public sealed class CloudStartupSyncResult
    {
        public string Status; // disabled | confirmed | remote-applied | cache-only
        public string Reason;
    }

    /// <summary>
    /// 云存档同步状态机（对齐 src/managers/CloudSyncManager.ts + minigame-save-liveops 零丢档红线）：
    /// - 启动序：Prewarm -> AwaitStartupSync -> SetAnalyticsUserId -> PlayerData.Load
    /// - 启动超时不封死延迟完成路径：拉云滞后完成时自动以 startup-late 落盘并通知 OnUserIdResolved + OnCloudImported
    /// - 账号切换先清本地再拉云（仅真实异号切换触发；现网同号升级不误清）
    /// - 云端空档而本地有档时保留本地、对齐远端 updatedAt 基线并标脏待上行，绝不以空档清空本地也不陷入 409 死循环
    /// - 409 STALE_UPDATE 下行覆盖本地（先轮转本地备份槽；远端空包时仅对齐基线）
    /// - 连续失败 5 次进入 60s 周期重试，永不永久断同步
    /// </summary>
    public sealed class CloudSyncManager
    {
        public static readonly CloudSyncManager Instance = new CloudSyncManager();

        public event Action<string> OnUserIdResolved;

        private Task _startupTask;
        private bool _prewarmStarted;
        private bool _startupTimedOut;
        private bool _cloudReady;
        private bool _initDone;
        private bool _syncing;
        private bool _syncPending;
        private bool _syncDisabled;
        private int _syncFailCount;
        private CloudAuthorityState _authorityState = CloudAuthorityState.Unknown;
        private bool _lastStartupRemoteApplied;
        private Coroutine _debounceCoroutine;
        private Coroutine _retryCoroutine;
        private bool _subscribed;
        private bool _wiping;
        private int _wipeEpoch;

        public bool Enabled => BackendService.Instance.Available;
        public bool Ready => _cloudReady;
        public string UserId => BackendService.Instance.UserId;
        public CloudAuthorityState AuthorityState => _authorityState;

        public string StatusSummary
        {
            get
            {
                if (!Enabled) return "本地模式";
                if (_syncing) return "云端同步中...";
                switch (_authorityState)
                {
                    case CloudAuthorityState.ConfirmedRemote: return "已连接云端";
                    case CloudAuthorityState.CacheOnly: return "离线双槽保护";
                    case CloudAuthorityState.Disabled: return "本地模式";
                    default: return "连接中...";
                }
            }
        }

        private CloudSyncManager()
        {
            EnsureSubscribed();
        }

        public void EnsureSubscribed()
        {
            if (_subscribed) return;
            _subscribed = true;
            PersistService.Instance.OnDirtyChanged += OnLocalDirty;
        }

        public void ResetForTest()
        {
            _startupTask = null;
            _prewarmStarted = false;
            _startupTimedOut = false;
            _cloudReady = false;
            _initDone = false;
            _syncing = false;
            _syncPending = false;
            _syncDisabled = false;
            _syncFailCount = 0;
            _authorityState = Enabled ? CloudAuthorityState.Unknown : CloudAuthorityState.Disabled;
            _lastStartupRemoteApplied = false;
            _debounceCoroutine = null;
            _retryCoroutine = null;
            _subscribed = false;
            _wiping = false;
            _wipeEpoch = 0;
            OnUserIdResolved = null;
            EnsureSubscribed();
        }

        private void OnLocalDirty(List<string> changedKeys)
        {
            if (changedKeys != null && changedKeys.Count > 0)
            {
                ScheduleSync($"dirty:{changedKeys.Count}");
            }
        }

        public void Prewarm()
        {
            EnsureSubscribed();
            if (!Enabled) return;
            if (!_prewarmStarted)
            {
                _prewarmStarted = true;
                _startupTask = InitializeAsync();
            }
        }

        /// <summary>
        /// 按本地是否已有存档计算首屏等待云同步预算：
        /// - 全新设备/买量首启（无本地档）：最多等 1.8s 即直入 1-1，彻底消除 4~7s 首屏黑等折损；后台 _startupTask 继续静默拿 OpenID 与云档，
        ///   _initDone 在回包前保持 false 严防覆盖老号，老号换机滞后回包自动触发 startup-late 无缝导入。
        /// - 已有本地档设备：上限 2.6s（本地档已可直接启动，迟到云档仍无缝合并）。
        /// </summary>
        public static int ResolveStartupSyncBudgetMs(bool hasLocalSave)
        {
            return hasLocalSave ? 2600 : 1800;
        }

        public async Task<CloudStartupSyncResult> AwaitStartupSyncAsync(int timeoutMs = CloudConfig.StartupTimeoutMs)
        {
            if (!Enabled)
            {
                _authorityState = CloudAuthorityState.Disabled;
                return new CloudStartupSyncResult { Status = "disabled", Reason = "backend-disabled" };
            }
            Prewarm();
            if (_startupTask == null)
            {
                return new CloudStartupSyncResult { Status = "disabled", Reason = "startup-missing" };
            }

            if (timeoutMs > 0)
            {
                var delayTask = WaitTimeoutAsync(timeoutMs);
                var finished = await Task.WhenAny(_startupTask, delayTask);
                if (finished != _startupTask)
                {
                    // 不置 CacheOnly：后台 _startupTask 仍在拉云，期间 _initDone=false 会自然阻断提前上行，
                    // 待滞后拉回后自动以 startup-late 应用并绑定经分 UID（与 src/managers/CloudSyncManager.ts:78-80 一致）。
                    _startupTimedOut = true;
                    return new CloudStartupSyncResult { Status = "cache-only", Reason = "startup-timeout" };
                }
            }
            else
            {
                await _startupTask;
            }

            if (_authorityState == CloudAuthorityState.CacheOnly)
            {
                return new CloudStartupSyncResult { Status = "cache-only", Reason = "startup-pull-failed" };
            }

            return new CloudStartupSyncResult
            {
                Status = _lastStartupRemoteApplied ? "remote-applied" : "confirmed",
                Reason = _lastStartupRemoteApplied ? "remote-imported" : "cloud-confirmed",
            };
        }

        public void ScheduleSync(string reason = "debounce")
        {
            if (!Enabled || _wiping) return;
            Prewarm();
            if (_authorityState == CloudAuthorityState.CacheOnly || !_initDone)
            {
                _syncPending = true;
                return;
            }
            if (!_cloudReady || _syncDisabled) return;

            int delayMs = _syncFailCount > 0
                ? (int)Math.Min(CloudConfig.BaseDelayMs * Math.Pow(2, _syncFailCount - 1), CloudConfig.MaxBackoffMs)
                : CloudConfig.DebounceMs;

            if (Application.isPlaying)
            {
                GameCoroutineRunner.Stop(_debounceCoroutine);
                _debounceCoroutine = GameCoroutineRunner.Delay(delayMs / 1000f, () =>
                {
                    _debounceCoroutine = null;
                    _ = SyncToCloudAsync(reason, false);
                });
            }
        }

        public async Task FlushNowAsync(string reason = "manual")
        {
            if (!Enabled) return;
            Prewarm();
            if (_startupTask != null)
            {
                try { await _startupTask; } catch { /* already handled */ }
            }
            if (_authorityState == CloudAuthorityState.CacheOnly || !_cloudReady) return;
            if (Application.isPlaying && _debounceCoroutine != null)
            {
                GameCoroutineRunner.Stop(_debounceCoroutine);
                _debounceCoroutine = null;
            }
            await SyncToCloudAsync(reason, true);
        }

        /// <summary>
        /// GM 一键清档专用远端彻底清除：
        /// 绕过 CacheOnly / 退避熔断，先置竞态熔断世代号（阻断任何在途同步回写旧档），
        /// 直接鉴权后调 POST /save/wipe 删除云端主存档与通天塔排行榜文档，
        /// 若旧服务端尚未部署 /save/wipe（404），自动回退 force=true 强制覆写空新档。
        /// </summary>
        public async Task<GmRemoteWipeOutcome> WipeRemoteAndLocalAsync()
        {
            _wipeEpoch++;
            _wiping = true;
            if (Application.isPlaying)
            {
                if (_debounceCoroutine != null)
                {
                    GameCoroutineRunner.Stop(_debounceCoroutine);
                    _debounceCoroutine = null;
                }
                StopRetryLoop();
            }
            _syncPending = false;
            _syncDisabled = false;
            _syncFailCount = 0;

            try
            {
                if (!Enabled)
                {
                    PersistService.Instance.SetPendingForceWipe(false);
                    return new GmRemoteWipeOutcome { Available = false, Success = false };
                }

                if (_startupTask != null && !_startupTask.IsCompleted)
                {
                    try { await _startupTask; } catch { /* ignore */ }
                }

                var token = await BackendService.Instance.EnsureTokenAsync(refreshIdentity: false);
                if (token == null || string.IsNullOrEmpty(token.UserId))
                {
                    return new GmRemoteWipeOutcome { Available = true, Success = false, Error = "未获取到有效登录身份" };
                }

                await ExecuteRemoteWipeCallAsync();
                return new GmRemoteWipeOutcome { Available = true, Success = true };
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CloudSync] GM 远端清档失败: {ex.Message}");
                return new GmRemoteWipeOutcome { Available = true, Success = false, Error = ex.Message };
            }
            finally
            {
                _wiping = false;
            }
        }

        private async Task ExecuteRemoteWipeCallAsync()
        {
            try
            {
                await BackendService.Instance.WipeSaveAsync();
                _cloudReady = true;
                _initDone = true;
                _authorityState = CloudAuthorityState.ConfirmedRemote;
                PersistService.Instance.SetPendingForceWipe(false);
                PersistService.Instance.ResetCloudBaselineClean();
            }
            catch (BackendException bex) when (bex.Status == 404 || bex.Code == "NOT_FOUND")
            {
                var snap = PersistService.Instance.ExportCloudSnapshot();
                long nowTs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var res = await BackendService.Instance.PushSaveAsync(new BackendPushPayload
                {
                    SchemaVersion = snap.SchemaVersion,
                    UpdatedAt = Math.Max(nowTs, snap.UpdatedAt),
                    BaseRemoteUpdatedAt = 0,
                    ClientFingerprint = PlatformService.GetClientFingerprint(),
                    Payload = snap.Payload,
                    Force = true,
                });
                _cloudReady = true;
                _initDone = true;
                _authorityState = CloudAuthorityState.ConfirmedRemote;
                long syncedAt = res != null && res.UpdatedAt > 0 ? res.UpdatedAt : nowTs;
                PersistService.Instance.SetPendingForceWipe(false);
                PersistService.Instance.MarkCloudSynced(syncedAt);
            }
        }

        private async Task InitializeAsync()
        {
            try
            {
                var token = await BackendService.Instance.EnsureTokenAsync(refreshIdentity: true);
                _cloudReady = !string.IsNullOrEmpty(token.UserId);
                if (!_cloudReady)
                {
                    EnterCacheOnly("no-user-id");
                    return;
                }
                OnUserIdResolved?.Invoke(token.UserId);
                if (token.IdentityChanged)
                {
                    PersistService.Instance.ClearLocalForAccountSwitch();
                    Debug.LogWarning($"[CloudSync] 账号切换 {token.PreviousUserId} -> {token.UserId}，已清本地存档");
                }
                await PullFromCloudOnStartupAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CloudSync] init failed, using local cache: {ex.Message}");
                EnterCacheOnly("init-failed");
            }
            finally
            {
                _initDone = true;
                if (_syncPending && _cloudReady && _authorityState == CloudAuthorityState.ConfirmedRemote)
                {
                    _syncPending = false;
                    ScheduleSync("pending-after-init");
                }
            }
        }

        private async Task PullFromCloudOnStartupAsync()
        {
            int epoch = _wipeEpoch;
            if (PersistService.Instance.IsPendingForceWipe())
            {
                // 上一次 GM 清档时远端未成功落库：冷启动优先补发远端彻底清档，严禁把旧云档拉回导致幽灵复活
                try
                {
                    await ExecuteRemoteWipeCallAsync();
                    if (epoch != _wipeEpoch) return;
                    _lastStartupRemoteApplied = false;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[CloudSync] startup deferred force-wipe failed, keeping clean local save: {ex.Message}");
                    EnterCacheOnly("pending-force-wipe-failed");
                }
                return;
            }

            BackendPullResult remote;
            try
            {
                remote = await BackendService.Instance.PullSaveAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[CloudSync] startup pull failed, keeping local cache: {ex.Message}");
                EnterCacheOnly("startup-pull-failed");
                return;
            }
            if (_wiping || epoch != _wipeEpoch) return;

            var localSnapshot = PersistService.Instance.ExportCloudSnapshot();
            var localMeta = PersistService.Instance.GetCloudSyncMeta();
            bool hasLocalData = localSnapshot.PayloadKeys.Count > 0;
            bool hasRemotePayload = remote != null && remote.Exists && remote.Payload != null && remote.Payload.Count > 0;
            long remoteUpdatedAt = remote != null ? Math.Max(0L, remote.UpdatedAt) : 0L;

            if (!hasRemotePayload)
            {
                // 安全红线：云端空档时保留本地档，先对齐远端 updatedAt 基线再标脏待上行，防清档也防 409 死循环
                if (remoteUpdatedAt > 0)
                {
                    PersistService.Instance.SetRemoteBaseline(remoteUpdatedAt);
                }
                ConfirmRemoteBaseline(remoteUpdatedAt, remote != null && remote.Exists ? "startup-empty-remote-doc" : "startup-no-remote-doc");
                if (hasLocalData)
                {
                    long nextLocalTs = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), remoteUpdatedAt + 1L);
                    PersistService.Instance.TouchCloudMeta(nextLocalTs);
                    _syncPending = true;
                }
                _lastStartupRemoteApplied = false;
                return;
            }

            bool hasKnownBaseline = localMeta.RemoteUpdatedAt > 0;
            bool shouldApplyRemote = !hasLocalData || !hasKnownBaseline || remoteUpdatedAt > localMeta.RemoteUpdatedAt;
            if (shouldApplyRemote)
            {
                string importReason = _startupTimedOut ? "startup-late" : "startup";
                PersistService.Instance.ImportCloudSnapshot(remote.Payload, remoteUpdatedAt, importReason);
                ConfirmRemoteBaseline(remoteUpdatedAt, "startup-remote-imported");
                _lastStartupRemoteApplied = true;
                return;
            }

            ConfirmRemoteBaseline(remoteUpdatedAt, "startup-remote-confirmed");
            if (PersistService.Instance.IsCloudDirty())
            {
                _syncPending = true;
            }
        }

        public async Task SyncToCloudAsync(string reason, bool force = false)
        {
            if (_wiping || !_cloudReady || (!force && _syncDisabled) || _authorityState == CloudAuthorityState.CacheOnly)
            {
                return;
            }
            if (_syncing)
            {
                _syncPending = true;
                return;
            }
            int epoch = _wipeEpoch;
            _syncing = true;
            try
            {
                var snapshot = PersistService.Instance.ExportCloudSnapshot();
                if (!PersistService.Instance.IsCloudDirty() || snapshot.PayloadKeys.Count == 0)
                {
                    return;
                }
                if (snapshot.UpdatedAt <= 0 || snapshot.UpdatedAt < snapshot.BaseRemoteUpdatedAt)
                {
                    long bumped = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), snapshot.BaseRemoteUpdatedAt + 1L);
                    PersistService.Instance.TouchCloudMeta(bumped);
                    snapshot = PersistService.Instance.ExportCloudSnapshot();
                }

                var lastRankSnap = RankCloudService.Instance.ReadLastSnapshot();
                BackendRankProfile rankProfile = lastRankSnap != null
                    && (!string.IsNullOrEmpty(lastRankSnap.Name) || !string.IsNullOrEmpty(lastRankSnap.AvatarUrl))
                    ? new BackendRankProfile { Name = lastRankSnap.Name, AvatarUrl = lastRankSnap.AvatarUrl }
                    : null;

                try
                {
                    var res = await BackendService.Instance.PushSaveAsync(new BackendPushPayload
                    {
                        SchemaVersion = snapshot.SchemaVersion,
                        UpdatedAt = snapshot.UpdatedAt,
                        BaseRemoteUpdatedAt = snapshot.BaseRemoteUpdatedAt,
                        ClientFingerprint = PlatformService.GetClientFingerprint(),
                        Payload = snapshot.Payload,
                        RankProfile = rankProfile,
                    });
                    if (_wiping || epoch != _wipeEpoch) return;
                    long syncedAt = res != null && res.UpdatedAt > 0 ? res.UpdatedAt : snapshot.UpdatedAt;
                    PersistService.Instance.MarkCloudSynced(syncedAt);
                    ConfirmRemoteBaseline(syncedAt, $"push-ok:{reason}");
                    _syncFailCount = 0;
                    _syncDisabled = false;
                    StopRetryLoop();
                }
                catch (BackendException bex) when (bex.Code == "STALE_UPDATE" && bex.Data != null)
                {
                    if (_wiping || epoch != _wipeEpoch) return;
                    var remoteObj = bex.Data["remote"] as JObject;
                    var remotePayload = remoteObj?["payload"]?.ToObject<Dictionary<string, string>>();
                    long remoteTs = remoteObj?["updatedAt"]?.Value<long>() ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    if (remotePayload != null && remotePayload.Count > 0)
                    {
                        PersistService.Instance.ImportCloudSnapshot(remotePayload, remoteTs, "stale-update");
                        ConfirmRemoteBaseline(remoteTs, "stale-update");
                    }
                    else
                    {
                        // 远端旧文档为空 payload：对齐基线并推进本地 updatedAt，下一次 push 正常落库
                        PersistService.Instance.SetRemoteBaseline(remoteTs);
                        long nextTs = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), remoteTs + 1L);
                        PersistService.Instance.TouchCloudMeta(nextTs);
                        ConfirmRemoteBaseline(remoteTs, "stale-update-empty-remote");
                        _syncPending = true;
                    }
                    _syncFailCount = 0;
                    _syncDisabled = false;
                    StopRetryLoop();
                    return;
                }
            }
            catch (Exception ex)
            {
                _syncFailCount++;
                if (_syncFailCount <= CloudConfig.LogThreshold)
                {
                    Debug.LogWarning($"[CloudSync] push failed ({_syncFailCount}/{CloudConfig.MaxFailCount}): {ex.Message}");
                }
                if (_syncFailCount >= CloudConfig.MaxFailCount)
                {
                    _syncDisabled = true;
                    StartRetryLoop();
                }
                else if (PersistService.Instance.IsCloudDirty())
                {
                    ScheduleSync($"retry-after-fail:{reason}");
                }
            }
            finally
            {
                _syncing = false;
                if (!_wiping && epoch == _wipeEpoch && _syncPending && !_syncDisabled && _authorityState == CloudAuthorityState.ConfirmedRemote)
                {
                    _syncPending = false;
                    ScheduleSync("pending-resume");
                }
            }
        }

        private void StartRetryLoop()
        {
            if (!Application.isPlaying || _retryCoroutine != null) return;
            _retryCoroutine = GameCoroutineRunner.Run(RetryLoopRoutine());
        }

        private void StopRetryLoop()
        {
            if (_retryCoroutine != null)
            {
                GameCoroutineRunner.Stop(_retryCoroutine);
                _retryCoroutine = null;
            }
        }

        private System.Collections.IEnumerator RetryLoopRoutine()
        {
            float waitSec = Math.Max(5f, CloudConfig.RetryIntervalMs / 1000f);
            while (_syncDisabled)
            {
                yield return new WaitForSecondsRealtime(waitSec);
                if (!_syncing && PersistService.Instance.IsCloudDirty() && _authorityState == CloudAuthorityState.ConfirmedRemote)
                {
                    _ = SyncToCloudAsync("retry-interval", true);
                }
            }
            _retryCoroutine = null;
        }

        private void EnterCacheOnly(string reason)
        {
            if (_authorityState == CloudAuthorityState.CacheOnly) return;
            _authorityState = CloudAuthorityState.CacheOnly;
            Debug.LogWarning($"[CloudSync] cacheOnly reason={reason}");
        }

        private void ConfirmRemoteBaseline(long remoteUpdatedAt, string reason)
        {
            _authorityState = CloudAuthorityState.ConfirmedRemote;
            Debug.Log($"[CloudSync] remote baseline confirmed reason={reason}, remoteUpdatedAt={remoteUpdatedAt}");
        }

        private static Task WaitTimeoutAsync(int timeoutMs)
        {
            if (Application.isPlaying)
            {
                var tcs = new TaskCompletionSource<bool>();
                GameCoroutineRunner.Delay(timeoutMs / 1000f, () => tcs.TrySetResult(true));
                return tcs.Task;
            }
            return Task.Delay(timeoutMs);
        }
    }
}
