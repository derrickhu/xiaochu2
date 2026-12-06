using System;
using System.Collections.Generic;
using System.Text;
using Gp.PublishSdk;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PetTower.Core;
using UnityEngine;

namespace PetTower.Backend
{
    public sealed class CloudSyncMeta
    {
        [JsonProperty("updatedAt")] public long UpdatedAt;
        [JsonProperty("dirty")] public bool Dirty;
        [JsonProperty("lastSyncAt")] public long LastSyncAt;
        [JsonProperty("remoteUpdatedAt")] public long RemoteUpdatedAt;
    }

    public sealed class PersistSnapshot
    {
        public int SchemaVersion;
        public long UpdatedAt;
        public long BaseRemoteUpdatedAt;
        public Dictionary<string, string> Payload;
        public List<string> PayloadKeys;
        public int SizeBytes;
    }

    public sealed class CloudImportInfo
    {
        public string Reason;
        public long UpdatedAt;
        public List<string> ChangedKeys;
        public List<string> PayloadKeys;
    }

    /// <summary>
    /// 持久化与云同步元数据层（对齐 src/core/PersistService.ts，并叠加主备双槽防坏档保护）。
    /// </summary>
    public sealed class PersistService
    {
        public static readonly PersistService Instance = new PersistService();

        public event Action<List<string>> OnDirtyChanged;
        public event Action<CloudImportInfo> OnCloudImported;

        private int _dirtyTrackingSuspended;

        public void ResetForTest()
        {
            _dirtyTrackingSuspended = 0;
            OnDirtyChanged = null;
            OnCloudImported = null;
        }

        public bool IsCloudSyncKey(string key)
        {
            var list = CloudConfig.CloudSyncAllowlist;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == key) return true;
            }
            return false;
        }

        public string ReadRaw(string key)
        {
            return PlatformService.GetStorageSync(key);
        }

        /// <summary>读取主存档 JSON；委托 com.gp.publish-sdk 的 LocalDualSlotStore 实现主槽损坏自动回退 save_v2_bak。</summary>
        public string ReadSaveRawWithBackupFallback()
        {
            return LocalDualSlotStore.ReadWithBackupFallback(
                BackendService.SharedStorage,
                CloudConfig.SaveKey,
                CloudConfig.SaveBackupKey,
                IsValidJsonObject);
        }

        public void WriteRaw(string key, string value, bool markDirty = true)
        {
            // 主存档写入前委托 LocalDualSlotStore 将上一份校验通过的快照轮转到备份槽（不入云同步白名单）
            if (key == CloudConfig.SaveKey)
            {
                LocalDualSlotStore.WriteWithBackupRotation(
                    BackendService.SharedStorage,
                    CloudConfig.SaveKey,
                    CloudConfig.SaveBackupKey,
                    value,
                    IsValidJsonObject);
            }
            else
            {
                PlatformService.SetStorageSync(key, value);
            }
            if (markDirty)
            {
                NotifyDataChanged(new List<string> { key });
            }
        }

        public void Remove(string key, bool markDirty = true)
        {
            if (key == CloudConfig.SaveKey)
            {
                LocalDualSlotStore.RemoveBoth(BackendService.SharedStorage, CloudConfig.SaveKey, CloudConfig.SaveBackupKey);
            }
            else
            {
                PlatformService.RemoveStorageSync(key);
            }
            if (markDirty)
            {
                NotifyDataChanged(new List<string> { key });
            }
        }

        public void WithSuppressedDirtyTracking(Action action)
        {
            _dirtyTrackingSuspended++;
            try
            {
                action?.Invoke();
            }
            finally
            {
                _dirtyTrackingSuspended = Math.Max(0, _dirtyTrackingSuspended - 1);
            }
        }

        public CloudSyncMeta GetCloudSyncMeta()
        {
            string raw = ReadRaw(CloudConfig.CloudMetaKey);
            if (!string.IsNullOrWhiteSpace(raw))
            {
                try
                {
                    var parsed = JsonConvert.DeserializeObject<CloudSyncMeta>(raw);
                    if (parsed != null) return parsed;
                }
                catch { /* fall back */ }
            }
            return new CloudSyncMeta();
        }

        public bool IsCloudDirty() => GetCloudSyncMeta().Dirty;

        public CloudSyncMeta TouchCloudMeta(long? updatedAt = null)
        {
            var prev = GetCloudSyncMeta();
            var next = new CloudSyncMeta
            {
                UpdatedAt = updatedAt ?? NowMs(),
                Dirty = true,
                LastSyncAt = prev.LastSyncAt,
                RemoteUpdatedAt = prev.RemoteUpdatedAt,
            };
            WriteMeta(next);
            return next;
        }

        public void SetRemoteBaseline(long remoteUpdatedAt)
        {
            var prev = GetCloudSyncMeta();
            WriteMeta(new CloudSyncMeta
            {
                UpdatedAt = prev.UpdatedAt,
                Dirty = prev.Dirty,
                LastSyncAt = NowMs(),
                RemoteUpdatedAt = Math.Max(0L, remoteUpdatedAt),
            });
        }

        public void MarkCloudSynced(long updatedAt)
        {
            var prev = GetCloudSyncMeta();
            WriteMeta(new CloudSyncMeta
            {
                UpdatedAt = updatedAt > 0 ? updatedAt : prev.UpdatedAt,
                Dirty = false,
                LastSyncAt = NowMs(),
                RemoteUpdatedAt = updatedAt > 0 ? updatedAt : prev.RemoteUpdatedAt,
            });
        }

        public bool HasAnyLocalCloudData()
        {
            var allowlist = CloudConfig.CloudSyncAllowlist;
            for (int i = 0; i < allowlist.Length; i++)
            {
                if (ReadRaw(allowlist[i]) != null) return true;
            }
            return false;
        }

        /// <summary>宿主换号：清掉上一号本地档与云同步基线且不标 dirty。</summary>
        public void ClearLocalForAccountSwitch()
        {
            WithSuppressedDirtyTracking(() =>
            {
                var allowlist = CloudConfig.CloudSyncAllowlist;
                for (int i = 0; i < allowlist.Length; i++)
                {
                    PlatformService.RemoveStorageSync(allowlist[i]);
                }
                PlatformService.RemoveStorageSync(CloudConfig.SaveBackupKey);
                PlatformService.RemoveStorageSync(CloudConfig.LegacySaveKey);
                WriteMeta(new CloudSyncMeta());
            });
        }

        /// <summary>GM 一键彻底清档：清除主槽、备份槽、历史迁移键、云元数据及本地排行榜缓存。</summary>
        public void ClearAllLocalForGmWipe()
        {
            WithSuppressedDirtyTracking(() =>
            {
                LocalDualSlotStore.RemoveBoth(BackendService.SharedStorage, CloudConfig.SaveKey, CloudConfig.SaveBackupKey);
                var allowlist = CloudConfig.CloudSyncAllowlist;
                for (int i = 0; i < allowlist.Length; i++)
                {
                    PlatformService.RemoveStorageSync(allowlist[i]);
                }
                PlatformService.RemoveStorageSync(CloudConfig.LegacySaveKey);
                for (int i = 0; i < CloudConfig.DevLegacySaveKeys.Length; i++)
                {
                    PlatformService.RemoveStorageSync(CloudConfig.DevLegacySaveKeys[i]);
                }
                PlatformService.RemoveStorageSync(CloudConfig.RankListCacheKey);
                PlatformService.RemoveStorageSync(CloudConfig.RankSnapKey);
                PlatformService.RemoveStorageSync(CloudConfig.RankEntrySeenKey);
                PlatformService.RemoveStorageSync(CloudConfig.SubscribeAskDayKey);
                PlatformService.RemoveStorageSync(CloudConfig.CloudMetaKey);
                PlatformService.RemoveStorageSync(CloudConfig.PendingForceWipeKey);
            });
        }

        /// <summary>持久化「待远端强清」标记：防止断网/弱网 GM 清档后重启冷启动拉回旧云档（幽灵复活）。</summary>
        public bool IsPendingForceWipe()
        {
            return string.Equals(PlatformService.GetStorageSync(CloudConfig.PendingForceWipeKey), "1", StringComparison.Ordinal);
        }

        public void SetPendingForceWipe(bool pending)
        {
            WithSuppressedDirtyTracking(() =>
            {
                if (pending) PlatformService.SetStorageSync(CloudConfig.PendingForceWipeKey, "1");
                else PlatformService.RemoveStorageSync(CloudConfig.PendingForceWipeKey);
            });
        }

        /// <summary>云端档案已被彻底删除后，将同步元数据基线归零且标净。</summary>
        public void ResetCloudBaselineClean()
        {
            WriteMeta(new CloudSyncMeta
            {
                UpdatedAt = 0,
                Dirty = false,
                LastSyncAt = NowMs(),
                RemoteUpdatedAt = 0,
            });
        }

        public PersistSnapshot ExportCloudSnapshot()
        {
            var meta = GetCloudSyncMeta();
            var payload = new Dictionary<string, string>();
            var payloadKeys = new List<string>();
            int sizeBytes = 0;
            var allowlist = CloudConfig.CloudSyncAllowlist;
            for (int i = 0; i < allowlist.Length; i++)
            {
                string key = allowlist[i];
                string raw = key == CloudConfig.SaveKey ? ReadSaveRawWithBackupFallback() : ReadRaw(key);
                if (raw == null) continue;
                payload[key] = raw;
                payloadKeys.Add(key);
                sizeBytes += Encoding.UTF8.GetByteCount(raw);
            }
            return new PersistSnapshot
            {
                SchemaVersion = CloudConfig.CloudSyncSchemaVersion,
                UpdatedAt = meta.UpdatedAt,
                BaseRemoteUpdatedAt = meta.RemoteUpdatedAt,
                Payload = payload,
                PayloadKeys = payloadKeys,
                SizeBytes = sizeBytes,
            };
        }

        public void ImportCloudSnapshot(Dictionary<string, string> payload, long updatedAt, string reason = "manual")
        {
            payload = payload ?? new Dictionary<string, string>();
            // 保留 updatedAt == 0（与 src/core/PersistService.ts:201 一致），不伪造非零远端基线
            long effectiveTs = updatedAt >= 0 ? updatedAt : 0L;
            var changedKeys = new List<string>();
            var allowlist = CloudConfig.CloudSyncAllowlist;

            WithSuppressedDirtyTracking(() =>
            {
                for (int i = 0; i < allowlist.Length; i++)
                {
                    string key = allowlist[i];
                    if (payload.TryGetValue(key, out string raw))
                    {
                        if (string.IsNullOrWhiteSpace(raw))
                        {
                            // 防误删：空值不清空已有合法本地主档（仅换号 ClearLocalForAccountSwitch 可清）
                            continue;
                        }
                        if (key == CloudConfig.SaveKey && !IsValidJsonObject(raw))
                        {
                            Debug.LogWarning($"[Persist] 远端 {key} 不是合法 JSON 对象，拒绝覆盖本地存档");
                            continue;
                        }
                        string prev = ReadRaw(key);
                        if (prev != raw)
                        {
                            changedKeys.Add(key);
                            // 覆盖本地主档前先将上一份合法本地档轮转到备份槽，确保极端情况下零丢失
                            if (key == CloudConfig.SaveKey && !string.IsNullOrWhiteSpace(prev) && IsValidJsonObject(prev))
                            {
                                PlatformService.SetStorageSync(CloudConfig.SaveBackupKey, prev);
                            }
                            PlatformService.SetStorageSync(key, raw);
                        }
                    }
                    // 防丢档：若远端 payload 未包含主存档键，绝不删除本地已有存档
                }
                WriteMeta(new CloudSyncMeta
                {
                    UpdatedAt = effectiveTs,
                    Dirty = false,
                    LastSyncAt = NowMs(),
                    RemoteUpdatedAt = effectiveTs,
                });
            });

            var info = new CloudImportInfo
            {
                Reason = reason,
                UpdatedAt = effectiveTs,
                ChangedKeys = changedKeys,
                PayloadKeys = new List<string>(payload.Keys),
            };
            OnCloudImported?.Invoke(info);
        }

        private void NotifyDataChanged(List<string> changedKeys)
        {
            if (_dirtyTrackingSuspended > 0) return;
            var syncKeys = new List<string>();
            for (int i = 0; i < changedKeys.Count; i++)
            {
                if (IsCloudSyncKey(changedKeys[i])) syncKeys.Add(changedKeys[i]);
            }
            if (syncKeys.Count == 0) return;

            var prev = GetCloudSyncMeta();
            WriteMeta(new CloudSyncMeta
            {
                UpdatedAt = NowMs(),
                Dirty = true,
                LastSyncAt = prev.LastSyncAt,
                RemoteUpdatedAt = prev.RemoteUpdatedAt,
            });
            OnDirtyChanged?.Invoke(syncKeys);
        }

        private void WriteMeta(CloudSyncMeta meta)
        {
            WithSuppressedDirtyTracking(() =>
            {
                PlatformService.SetStorageSync(CloudConfig.CloudMetaKey, JsonConvert.SerializeObject(meta));
            });
        }

        private static bool IsValidJsonObject(string raw)
        {
            try
            {
                JObject.Parse(raw);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    }
}
