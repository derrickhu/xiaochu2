using System;
using System.Collections.Generic;

namespace PetTower.Core
{
    /// <summary>
    /// 异步资源加载优先级（严格 FIFO，高优永不被低优或屏外请求插队）：
    /// - Immediate：当前屏内首帧可见立绘/头像/图标（最高优，占满全并发通道）
    /// - Normal：即将进入视野的前瞻资产（如打开关卡弹框期间预热编队页）
    /// - Prewarm：首页空闲静默预热（仅在 Immediate & Normal 空闲时使用受限并发槽）
    /// </summary>
    public enum AssetLoadPriority
    {
        Immediate = 0,
        Normal = 1,
        Prewarm = 2,
    }

    public struct ScheduledDownload
    {
        public string Key;
        public AssetLoadPriority Priority;
        public bool BattleScoped;
        public int Epoch;
    }

    public struct PendingDecodeItem
    {
        public string Key;
        public byte[] RawBytes;
        public AssetLoadPriority Priority;
        public bool BattleScoped;
        public int Epoch;
    }

    /// <summary>
    /// 纯 C# 异步图片调度与解码优先级引擎（无 UnityEngine 依赖，可在 Headless NUnit 100% 确定性单测）：
    /// 1. 3 级严格 FIFO 下载队列（Immediate -> Normal -> Prewarm），彻底根除旧版 AddFirst LIFO 导致屏内卡片饥饿倒序加载；
    /// 2. O(1) 优先级动态提升（已排在 Prewarm/Normal 的贴图一旦进入当前视口，立即提权至 Immediate 队列，且不重复发起下载）；
    /// 3. Prewarm 并发隔离（高优队非空时不抢占并发槽，空闲时最多占用 MaxConcurrentPrewarm 槽）；
    /// 4. 场景切换代际裁剪（BeginSceneEpoch 立刻清理已销毁/失活旧页面的排队请求，并将遗留请求降级，新页面 0ms 独享全部带宽）；
    /// 5. 3 级优先级解码队列（下载与纹理解码完全解耦，保证首屏可见图优先解码且单帧严格受预算约束）。
    /// </summary>
    public sealed class AssetLoadScheduler
    {
        private struct QueueEntry
        {
            public AssetLoadPriority Tier;
            public LinkedListNode<ScheduledDownload> Node;
        }

        private struct DecodeEntry
        {
            public AssetLoadPriority Tier;
            public LinkedListNode<PendingDecodeItem> Node;
        }

        public int MaxConcurrentTotal { get; }
        public int MaxConcurrentPrewarm { get; }
        public int CurrentEpoch { get; private set; } = 1;
        public bool PausePrewarm { get; set; }

        private readonly LinkedList<ScheduledDownload> _immediateQueue = new LinkedList<ScheduledDownload>();
        private readonly LinkedList<ScheduledDownload> _normalQueue = new LinkedList<ScheduledDownload>();
        private readonly LinkedList<ScheduledDownload> _prewarmQueue = new LinkedList<ScheduledDownload>();
        private readonly Dictionary<string, QueueEntry> _queuedNodes = new Dictionary<string, QueueEntry>(StringComparer.Ordinal);
        private readonly Dictionary<string, ScheduledDownload> _activeDownloads = new Dictionary<string, ScheduledDownload>(StringComparer.Ordinal);
        private int _activePrewarmCount;

        private readonly LinkedList<PendingDecodeItem> _immediateDecodes = new LinkedList<PendingDecodeItem>();
        private readonly LinkedList<PendingDecodeItem> _normalDecodes = new LinkedList<PendingDecodeItem>();
        private readonly LinkedList<PendingDecodeItem> _prewarmDecodes = new LinkedList<PendingDecodeItem>();
        private readonly Dictionary<string, DecodeEntry> _decodeNodes = new Dictionary<string, DecodeEntry>(StringComparer.Ordinal);

        public AssetLoadScheduler(int maxConcurrentTotal = 8, int maxConcurrentPrewarm = 3)
        {
            MaxConcurrentTotal = Math.Max(1, maxConcurrentTotal);
            MaxConcurrentPrewarm = Math.Max(1, Math.Min(maxConcurrentPrewarm, MaxConcurrentTotal));
        }

        public int QueuedCount => _queuedNodes.Count;
        public int ActiveDownloadCount => _activeDownloads.Count;
        public int ActivePrewarmCount => _activePrewarmCount;
        public int PendingDecodeCount => _decodeNodes.Count;
        public bool HasRunnableDecode =>
            _immediateDecodes.Count > 0 || _normalDecodes.Count > 0 || (!PausePrewarm && _prewarmDecodes.Count > 0);

        public static string NormalizePath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            return p.Replace('\\', '/').TrimStart('/');
        }

        /// <summary>
        /// 构造稳定的可持久化缓存 CDN URL：
        /// - 严禁拼接每次发版都会变化的 Application.version（旧版导致每次小版本更新微信/抖音闪存缓存 100% 穿透失效！）
        /// - 仅对灵宠/敌人图包附稳定内容版本号 petArtRev（仅当图包内容真正更新时递增），确保跨版本秒命中本地闪存！
        /// </summary>
        public static string BuildCdnUrl(string cdnBaseUrl, string cdnPrefix, string logicalPath, string petArtRev, string bgmRev = null)
        {
            if (string.IsNullOrEmpty(logicalPath)) return "";
            if (logicalPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || logicalPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return logicalPath;
            }
            string norm = NormalizePath(logicalPath);
            string baseClean = string.IsNullOrEmpty(cdnBaseUrl) ? "" : cdnBaseUrl.TrimEnd('/');
            string prefixClean = string.IsNullOrEmpty(cdnPrefix) ? "" : cdnPrefix.Trim('/');
            string url = string.IsNullOrEmpty(prefixClean)
                ? $"{baseClean}/{norm}"
                : $"{baseClean}/{prefixClean}/{norm}";
            if (!string.IsNullOrEmpty(bgmRev)
                && norm.StartsWith("subpackages/pkg-audio/bgm/", StringComparison.Ordinal))
            {
                url += $"?v={bgmRev}";
            }
            else if (!string.IsNullOrEmpty(petArtRev)
                && (norm.StartsWith("subpackages/pkg-enemy", StringComparison.Ordinal)
                    || norm.StartsWith("subpackages/pkg-pet/", StringComparison.Ordinal)
                    || norm.StartsWith("subpackages/pkg-anim/", StringComparison.Ordinal)
                    || norm.EndsWith("/scene_pet_detail.jpg", StringComparison.Ordinal)
                    || norm.EndsWith("/scene_pet_pool.jpg", StringComparison.Ordinal)))
            {
                url += $"?v={petArtRev}";
            }
            return url;
        }

        public bool IsTracked(string key) =>
            !string.IsNullOrEmpty(key)
            && (_queuedNodes.ContainsKey(key) || _activeDownloads.ContainsKey(key) || _decodeNodes.ContainsKey(key));

        /// <summary>
        /// 入队或提权。返回 true 表示新入队（此前未在排队/下载/待解码）；返回 false 表示已在流水线中（必要时已就地提权）。
        /// </summary>
        public bool EnqueueOrPromote(string key, AssetLoadPriority priority, bool battleScoped)
        {
            if (string.IsNullOrEmpty(key)) return false;

            // 1. 已在下载中：若新请求优先级更高则更新跟踪元信息（下载完成回包时直接进入更高优解码队列）
            if (_activeDownloads.TryGetValue(key, out var active))
            {
                if (priority < active.Priority) active.Priority = priority;
                if (!battleScoped) active.BattleScoped = false;
                if (priority <= AssetLoadPriority.Normal) active.Epoch = CurrentEpoch;
                _activeDownloads[key] = active;
                return false;
            }

            // 2. 已下载完等待分帧解码：若新请求优先级更高则 O(1) 提权至对应解码队列
            if (_decodeNodes.TryGetValue(key, out var decEntry))
            {
                var item = decEntry.Node.Value;
                bool changed = false;
                if (!battleScoped && item.BattleScoped) { item.BattleScoped = false; changed = true; }
                if (priority <= AssetLoadPriority.Normal && item.Epoch < CurrentEpoch) { item.Epoch = CurrentEpoch; changed = true; }
                if (priority < decEntry.Tier)
                {
                    GetDecodeQueue(decEntry.Tier).Remove(decEntry.Node);
                    item.Priority = priority;
                    var moved = GetDecodeQueue(priority).AddLast(item);
                    _decodeNodes[key] = new DecodeEntry { Tier = priority, Node = moved };
                }
                else if (changed)
                {
                    decEntry.Node.Value = item;
                }
                return false;
            }

            // 3. 已在等待下载队列：若优先级更高或同级跨代刷新，移动到目标队列尾部（保证同优先级严格 FIFO）
            if (_queuedNodes.TryGetValue(key, out var qEntry))
            {
                var item = qEntry.Node.Value;
                bool mergedBattle = item.BattleScoped && battleScoped;
                bool promoteTier = priority < qEntry.Tier;
                bool refreshEpoch = priority <= AssetLoadPriority.Normal && item.Epoch < CurrentEpoch;
                if (promoteTier || refreshEpoch)
                {
                    GetDownloadQueue(qEntry.Tier).Remove(qEntry.Node);
                    var targetTier = promoteTier ? priority : qEntry.Tier;
                    item.Priority = targetTier;
                    item.BattleScoped = mergedBattle;
                    if (targetTier <= AssetLoadPriority.Normal) item.Epoch = CurrentEpoch;
                    var moved = GetDownloadQueue(targetTier).AddLast(item);
                    _queuedNodes[key] = new QueueEntry { Tier = targetTier, Node = moved };
                }
                else if (mergedBattle != item.BattleScoped)
                {
                    item.BattleScoped = mergedBattle;
                    qEntry.Node.Value = item;
                }
                return false;
            }

            // 4. 全新请求：严格 AddLast 保证 FIFO 视觉顺序（屏幕从上到下、从左到右依次出现！）
            var req = new ScheduledDownload
            {
                Key = key,
                Priority = priority,
                BattleScoped = battleScoped,
                Epoch = CurrentEpoch,
            };
            var node = GetDownloadQueue(priority).AddLast(req);
            _queuedNodes[key] = new QueueEntry { Tier = priority, Node = node };
            return true;
        }

        public bool TryDequeueNextDownload(out ScheduledDownload item, out bool countedAsPrewarm)
        {
            item = default;
            countedAsPrewarm = false;
            if (_activeDownloads.Count >= MaxConcurrentTotal) return false;

            if (_immediateQueue.Count > 0)
            {
                item = PopFrontDownload(_immediateQueue);
                _activeDownloads[item.Key] = item;
                return true;
            }
            if (_normalQueue.Count > 0)
            {
                item = PopFrontDownload(_normalQueue);
                _activeDownloads[item.Key] = item;
                return true;
            }
            if (!PausePrewarm && _prewarmQueue.Count > 0 && _activePrewarmCount < MaxConcurrentPrewarm)
            {
                item = PopFrontDownload(_prewarmQueue);
                _activeDownloads[item.Key] = item;
                _activePrewarmCount++;
                countedAsPrewarm = true;
                return true;
            }
            return false;
        }

        public void CompleteDownload(string key, bool countedAsPrewarm, out ScheduledDownload latestMeta)
        {
            if (!_activeDownloads.TryGetValue(key, out latestMeta))
            {
                latestMeta = new ScheduledDownload { Key = key, Priority = AssetLoadPriority.Normal, Epoch = CurrentEpoch };
            }
            else
            {
                _activeDownloads.Remove(key);
            }
            if (countedAsPrewarm && _activePrewarmCount > 0)
            {
                _activePrewarmCount--;
            }
        }

        public void EnqueueDecode(string key, byte[] rawBytes, AssetLoadPriority priority, bool battleScoped, int epoch)
        {
            if (string.IsNullOrEmpty(key) || rawBytes == null || rawBytes.Length == 0) return;
            if (_decodeNodes.ContainsKey(key)) return;
            var item = new PendingDecodeItem
            {
                Key = key,
                RawBytes = rawBytes,
                Priority = priority,
                BattleScoped = battleScoped,
                Epoch = epoch,
            };
            var node = GetDecodeQueue(priority).AddLast(item);
            _decodeNodes[key] = new DecodeEntry { Tier = priority, Node = node };
        }

        public bool TryDequeueNextDecode(out PendingDecodeItem item)
        {
            if (_immediateDecodes.Count > 0)
            {
                item = PopFrontDecode(_immediateDecodes);
                return true;
            }
            if (_normalDecodes.Count > 0)
            {
                item = PopFrontDecode(_normalDecodes);
                return true;
            }
            if (!PausePrewarm && _prewarmDecodes.Count > 0)
            {
                item = PopFrontDecode(_prewarmDecodes);
                return true;
            }
            item = default;
            return false;
        }

        /// <summary>
        /// 切页/刷新列表时推进代际：
        /// - 尚未开始下载的旧代际 Immediate/Normal 请求：若无存活 UI 等待者，直接剪除并返回其 key 列表以便清理回调表；
        /// - 仍有等待者的旧代际 Immediate 请求：降级为 Normal，保证新页面首屏可见图片永远第一时间抢占全部通道；
        /// - 已在待解码队列但无存活 UI 等待者的旧代际 Immediate 解码项：降级至 Prewarm，避免阻塞新页面首帧解码。
        /// </summary>
        public List<string> BeginSceneEpoch(Func<string, bool> hasAliveWaiter)
        {
            CurrentEpoch++;
            var pruned = new List<string>();
            PruneOrDemoteDownloadQueue(_immediateQueue, demoteToNormal: true, hasAliveWaiter, pruned);
            PruneOrDemoteDownloadQueue(_normalQueue, demoteToNormal: false, hasAliveWaiter, pruned);

            // 旧场景待解码但等待者已失活的 Immediate 项降级至 Prewarm（仍会在空闲期入缓存，但不拖慢新页面首屏）
            var node = _immediateDecodes.First;
            while (node != null)
            {
                var next = node.Next;
                var val = node.Value;
                if (val.Epoch < CurrentEpoch && hasAliveWaiter != null && !hasAliveWaiter(val.Key))
                {
                    _immediateDecodes.Remove(node);
                    val.Priority = AssetLoadPriority.Prewarm;
                    var moved = _prewarmDecodes.AddLast(val);
                    _decodeNodes[val.Key] = new DecodeEntry { Tier = AssetLoadPriority.Prewarm, Node = moved };
                }
                node = next;
            }
            return pruned;
        }

        public void Reset()
        {
            _immediateQueue.Clear();
            _normalQueue.Clear();
            _prewarmQueue.Clear();
            _queuedNodes.Clear();
            _activeDownloads.Clear();
            _activePrewarmCount = 0;
            _immediateDecodes.Clear();
            _normalDecodes.Clear();
            _prewarmDecodes.Clear();
            _decodeNodes.Clear();
            CurrentEpoch = 1;
        }

        private void PruneOrDemoteDownloadQueue(
            LinkedList<ScheduledDownload> queue,
            bool demoteToNormal,
            Func<string, bool> hasAliveWaiter,
            List<string> pruned)
        {
            var node = queue.First;
            while (node != null)
            {
                var next = node.Next;
                var val = node.Value;
                if (val.Epoch < CurrentEpoch)
                {
                    bool alive = hasAliveWaiter == null || hasAliveWaiter(val.Key);
                    if (!alive)
                    {
                        queue.Remove(node);
                        _queuedNodes.Remove(val.Key);
                        pruned.Add(val.Key);
                    }
                    else if (demoteToNormal)
                    {
                        queue.Remove(node);
                        val.Priority = AssetLoadPriority.Normal;
                        var moved = _normalQueue.AddLast(val);
                        _queuedNodes[val.Key] = new QueueEntry { Tier = AssetLoadPriority.Normal, Node = moved };
                    }
                }
                node = next;
            }
        }

        /// <summary>
        /// 判定逻辑路径是否 100% 存放于远端 ArtCdn（永不进 Resources/Art 首包）：
        /// 命中后跳过无效 Resources.Load 查找与串行 PrewarmResQueue，直接进入并行 3 级 FIFO CDN 队列。
        /// </summary>
        public static bool IsCdnOnlyLogicalPath(string norm)
        {
            if (string.IsNullOrEmpty(norm)) return false;
            return norm.StartsWith("subpackages/pkg-enemy", StringComparison.Ordinal)
                || norm.StartsWith("subpackages/pkg-pet/", StringComparison.Ordinal)
                || norm.StartsWith("subpackages/pkg-anim/", StringComparison.Ordinal)
                || norm.StartsWith("subpackages/pkg-scene/images/bg/", StringComparison.Ordinal);
        }

        private ScheduledDownload PopFrontDownload(LinkedList<ScheduledDownload> q)
        {
            var first = q.First;
            var item = first.Value;
            q.RemoveFirst();
            _queuedNodes.Remove(item.Key);
            return item;
        }

        private PendingDecodeItem PopFrontDecode(LinkedList<PendingDecodeItem> q)
        {
            var first = q.First;
            var item = first.Value;
            q.RemoveFirst();
            _decodeNodes.Remove(item.Key);
            return item;
        }

        private LinkedList<ScheduledDownload> GetDownloadQueue(AssetLoadPriority p)
        {
            switch (p)
            {
                case AssetLoadPriority.Immediate: return _immediateQueue;
                case AssetLoadPriority.Normal: return _normalQueue;
                default: return _prewarmQueue;
            }
        }

        private LinkedList<PendingDecodeItem> GetDecodeQueue(AssetLoadPriority p)
        {
            switch (p)
            {
                case AssetLoadPriority.Immediate: return _immediateDecodes;
                case AssetLoadPriority.Normal: return _normalDecodes;
                default: return _prewarmDecodes;
            }
        }
    }
}
